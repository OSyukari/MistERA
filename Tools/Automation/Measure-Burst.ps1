#requires -Version 7.5
# Called under the Session runner lock. Use a new process and fixture copy per series.
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId,
    [Parameter(Mandatory)][datetime]$Deadline, [Parameter(Mandatory)][IO.FileStream]$RunnerLock,
    [ValidatePattern('\A[A-Za-z0-9_-]{1,64}\z')][string]$FixtureId = 'start01')
$ErrorActionPreference = 'Stop'
# Scenario selectors intentionally omit optional keys.
Set-StrictMode -Off
$root = 'E:\UnityProjects\MistEra_workspace'
$dir = "$root\Runs\$RunId"
if (!$RunnerLock.CanWrite -or $RunnerLock.Name -ne "$root\.runner.lock") { throw 'Use the Session runner' }
$send = "$PSScriptRoot\Send-MistEra.ps1"
$scenario = "$PSScriptRoot\Invoke-Scenario.ps1"
$plan = "$PSScriptRoot\Scenarios\FirstMinute.json"
function Get-Digest([string[]]$Values) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($Values -join '|'))))
}
function Get-Protocol {
    $paths = @($PSCommandPath,$scenario,$plan,$send,"$PSScriptRoot\Test-Narration.ps1",
        "$PSScriptRoot\Invoke-MistEra.ps1","$PSScriptRoot\Sync-MistEra.ps1","$PSScriptRoot\WorkerPool.ps1")
    $paths += (Get-ChildItem "$PSScriptRoot\Editor\*.template" | Sort-Object Name).FullName
    Get-Digest (Get-FileHash -LiteralPath $paths).Hash
}
try {
    $protocol = Get-Protocol
    $worker = (Get-Content "$dir\ready.json" -Raw | ConvertFrom-Json).worker
    $sync = Get-Content "$dir\Sync.json" -Raw | ConvertFrom-Json
    if ($worker -cnotmatch '\AWorker0[1-3]\z' -or $sync.Project -cne "$root\$worker\Project") {
        throw 'Benchmark worker mismatch'
    }
    $manifest = "$root\$worker\.sync-sha256.json"
    if ((Get-FileHash $manifest).Hash -cne $sync.Snapshot) { throw 'Benchmark inputs changed' }
    $inputs = Get-Content $manifest -Raw | ConvertFrom-Json -AsHashtable
    $identity = Get-Digest @($inputs.Keys | Sort-Object | ForEach-Object { "$_=$($inputs[$_])" })
    $start = [datetime]'1980-08-01T07:00:00'
    $fixture = (Get-FileHash "$root\Fixtures\Scenario-$FixtureId.json").Hash
    $setup = @(
        @{op='expect';option=0;name='TEXT_LINKBTN';enabled=$true}
        @{op='load';arg=$FixtureId}
        @{op='state';equals=@{ready=$true;time=$start.ToString('O');player='John';energy=100;maxEnergy=100;view='View_Room'}}
    )
    $setup | ConvertTo-Json -Depth 6 | Out-File "$dir\setup.json" -NoClobber
    & $scenario $RunId "$dir\setup.json"
    $copy = @(Get-ChildItem "$dir\Scenario-$FixtureId-*.json")
    if ($copy.Count -ne 1 -or (Get-FileHash $copy[0].FullName).Hash -cne $fixture) { throw 'Fixture mismatch' }
    $null = & $send $RunId burst -Raw
    $samples = foreach ($i in 1..13) {
        if ([datetime]::UtcNow -ge $Deadline) { throw 'Benchmark deadline exceeded' }
        $steps = Get-Content $plan -Raw | ConvertFrom-Json -DateKind String
        $steps[0].equals.time = $start.AddMinutes($i-1).ToString('O')
        $steps[4].equals.time = $start.AddMinutes($i).ToString('O')
        $steps | ConvertTo-Json -Depth 8 | Out-File "$dir\minute-$i.json" -NoClobber
        $prior = @(Get-ChildItem "$dir\scenario-*.json").Name
        $null = & $scenario $RunId "$dir\minute-$i.json"
        $report = @(Get-ChildItem "$dir\scenario-*.json" | Where-Object Name -NotIn $prior)
        if ($report.Count -ne 1) { throw 'Ambiguous scenario evidence' }
        $rows = Get-Content $report[0].FullName -Raw | ConvertFrom-Json -DateKind String
        $result = & $send $RunId burst -Raw
        $s = $result.state
        $b = $result.burst
        if ($rows.Count -ne 6 -or !$rows[4].narration.pass -or !$rows[3].clicks.Count -or
            $s.time -cne $steps[4].equals.time -or $s.energy -ne 100 -or $s.maxEnergy -ne 100 -or
            $s.player -cne 'John' -or $s.errors -or !$s.ready -or $s.pending -or $s.event -or
            $b.steps -ne 1 -or $b.npc -ne 1 -or $b.slices -lt 1 -or $b.ticks -le 0 -or
            $b.calibration -ne 1 -or $b.allocations -le 0) {
            throw "Unexpected benchmark workload at command $i"
        }
        Write-Host "Command $i at $($s.time) took $($b.ticks) ticks, $($b.allocations) allocations"
        $b + @{index=$i;time=$s.time;energy=$s.energy;maxEnergy=$s.maxEnergy;player=$s.player
            narration=$rows[4].narration.displayed;scenario=$report[0].Name;request=$result.requestId}
    }
    if ($protocol -cne (Get-Protocol)) { throw 'Protocol changed during run' }
    @{runId=$RunId;fixtureHash=$fixture;protocolHash=$protocol;inputsHash=$identity;warmups=3;samples=$samples} |
        ConvertTo-Json -Depth 6 | Out-File "$dir\burst.json" -NoClobber
} finally {
    $null = & $send $RunId stop -Raw
}
