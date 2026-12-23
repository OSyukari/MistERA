#requires -Version 7.2
# Real Windows sharing semantics in a disposable namespace. Never claim a live worker.
param([guid]$CrashProbe = [guid]::Empty)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot\WorkerPool.ps1"
$probe = if ($CrashProbe -eq [guid]::Empty) { [guid]::NewGuid() } else { $CrashProbe }
$root = "E:\UnityProjects\MistEra_workspace\Runs\$($probe.ToString('N'))"
Assert-PlainPath $root
[void][IO.Directory]::CreateDirectory($root)
$workerCount = 3
$inventoryForTest = @()
function Get-EditorInventory { $inventoryForTest }
if ($CrashProbe -ne [guid]::Empty) {
    $abandoned = Enter-WorkerPool $false 0
    if ($abandoned.Name -ne 'Worker01') { throw 'Unexpected crash probe lease' }
    # Exit this disposable child without running the runner's finally block.
    [Environment]::Exit(47)
}
function Assert-Busy([bool]$Exclusive) {
    try { $unexpected = Enter-WorkerPool $Exclusive 0 }
    catch {
        if ($_.Exception.Message -like 'Unity worker queue timeout*') { return }
        throw
    }
    $unexpected.Lock.Dispose()
    $unexpected.Gate.Dispose()
    throw 'Conflicting lease was granted'
}

$held = @()
try {
    foreach ($name in 'Worker01','Worker02','Worker03') {
        $held += Enter-WorkerPool $false 0
        if ($held[-1].Name -ne $name) { throw "Expected $name" }
        Assert-Busy $true
    }
    Assert-Busy $false
    $held[1].Lock.Dispose()
    $held[1].Gate.Dispose()
    $inventoryForTest = @([pscustomobject]@{ Line="-projectPath $root\Worker02\Project"; PoolProject="$root\Worker02\Project" })
    Assert-Busy $false
    $inventoryForTest = @()
    $held += Enter-WorkerPool $false 0
    if ($held[-1].Name -ne 'Worker02') { throw 'Released slot was not reused' }
} finally {
    foreach ($lease in $held) { $lease.Lock.Dispose(); $lease.Gate.Dispose() }
}
& "$PSHOME\pwsh.exe" -NoProfile -File $PSCommandPath -CrashProbe $probe
if ($LASTEXITCODE -ne 47) { throw 'Crash probe failed to acquire a lease' }
$exclusive = Enter-WorkerPool $true 0
try {
    if ($exclusive.Name -ne 'Worker01') { throw 'Crashed worker remains locked' }
    Assert-Busy $false
    Assert-Busy $true
}
finally { $exclusive.Lock.Dispose(); $exclusive.Gate.Dispose() }
Write-Host "Worker contention, orphan protection, crash recovery, reuse and exclusivity passed in $root"
