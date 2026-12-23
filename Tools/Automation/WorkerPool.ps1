# One setting shared by all callers. Adapter and publisher allow Worker01..03.
[ValidateRange(1,3)][int]$workerCount = 3

function Assert-PlainPath([string]$Path) {
    while ($Path) {
        $item = Get-Item -Force -LiteralPath $Path -ErrorAction SilentlyContinue
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing linked path $Path"
        }
        $Path = Split-Path -Parent $Path
    }
}

function Open-RunnerLock([string]$Path, [IO.FileShare]$Share) {
    Assert-PlainPath $Path
    try { [IO.File]::Open($Path, 'OpenOrCreate', 'ReadWrite', $Share) }
    catch [IO.IOException] {
        # Only a Windows sharing violation means another runner owns the file.
        if (($_.Exception.HResult -band 65535) -ne 32) { throw }
    }
}

function Get-EditorInventory {
    foreach ($instance in Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction Stop) {
        $process = Get-Process -Id $instance.ProcessId -ErrorAction SilentlyContinue
        if (!$process -or $process.HasExited) { continue }
        if (!$instance.CommandLine) { throw "Unverified Editor PID $($instance.ProcessId)" }
        $line = $instance.CommandLine.Replace('/','\').Replace('"','')
        $poolProject = $null
        if ($line -match ('(?:^|\s)-projectPath\s+(' + [regex]::Escape($root) + '\\Worker0[1-3]\\Project)\\?(?:\s|$)')) {
            $poolProject = $Matches[1]
        }
        [pscustomobject]@{ Process=$process; Line=$line; PoolProject=$poolProject }
    }
}

function Enter-WorkerPool([bool]$Exclusive, [int]$WaitSeconds) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $share = if ($Exclusive) { 'None' } else { 'ReadWrite' }
    $announced = $false
    while ($true) {
        $gate = Open-RunnerLock "$root\.runner.lock" $share
        $slot = $null
        $leased = $false
        try {
            if ($gate) {
                $inventory = @(Get-EditorInventory)
                $busy = @($inventory | Where-Object PoolProject)
                for ($i=1; $i -le $workerCount; $i++) {
                    $name = 'Worker{0:D2}' -f $i
                    $dir = "$root\$name"
                    # A killed runner may leave a live batch Editor behind.
                    if ($Exclusive -and $busy.Count) { break }
                    if ($inventory | Where-Object { $_.Line.Contains("$dir\Project", [StringComparison]::OrdinalIgnoreCase) }) { continue }
                    Assert-PlainPath $dir
                    [void][IO.Directory]::CreateDirectory($dir)
                    $slot = Open-RunnerLock "$dir\.runner.lock" None
                    if (!$slot) { continue }
                    $leased = $true
                    return [pscustomobject]@{ Name=$name; Directory=$dir; Gate=$gate; Lock=$slot
                        Editors=@($inventory | Where-Object { !$_.PoolProject } | ForEach-Object Process) }
                }
            }
        } finally {
            if (!$leased) {
                if ($slot) { $slot.Dispose() }
                if ($gate) { $gate.Dispose() }
            }
        }
        $remaining = $WaitSeconds * 1000 - $timer.ElapsedMilliseconds
        if ($remaining -le 0) { throw "Unity worker queue timeout after $WaitSeconds seconds" }
        if (!$announced) { Write-Host 'Waiting for an available Unity worker'; $announced = $true }
        Start-Sleep -Milliseconds ([math]::Min(1500L,$remaining))
    }
}
