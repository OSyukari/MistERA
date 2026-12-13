#requires -Version 7.5
# Compare two completed FirstMinute series. Deltas are right minus left.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('\A[a-f0-9]{32}\z')][string]$Left,
    [Parameter(Mandatory)][ValidatePattern('\A[a-f0-9]{32}\z')][string]$Right,
    [switch]$AllowSourceChange
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Left -eq $Right) { throw 'Two distinct run IDs required' }
$root = 'E:\UnityProjects\MistEra_workspace'

function Read-BurstRun([string]$Id) {
    $run = "$root\Runs\$Id"
    $report = Get-Content -LiteralPath "$root\Reports\$Id.json" -Raw | ConvertFrom-Json -DateKind String
    if ($run -ne $report.run -or 'Session' -cne $report.action -or 'Passed' -cne $report.status -or
        $report.changedRoots -isnot [array] -or $report.changedRoots.Count -or
        $report.exitedEditors -isnot [array] -or $report.exitedEditors.Count -or
        $report.version -isnot [string] -or $report.revision -isnot [string] -or
        !$report.version -or !$report.revision) { throw "Unverified session $Id" }

    $data = Get-Content -LiteralPath "$run\burst.json" -Raw | ConvertFrom-Json -DateKind String
    if ($Id -ne $data.runId -or $data.warmups -isnot [long] -or $data.warmups -ne 3 -or $data.samples -isnot [array] -or
        $data.samples.Count -ne 13) { throw "Incomplete burst series $Id" }
    foreach ($field in 'fixtureHash','protocolHash','inputsHash') {
        if ($data.$field -isnot [string] -or $data.$field -notmatch '\A[a-f0-9]{64}\z') { throw "Invalid $field in $Id" }
    }
    $start = [datetime]::new(1980,8,1,7,0,0)
    for ($i = 1; $i -le 13; $i++) {
        $row = $data.samples[$i-1]
        foreach ($field in 'index','steps','npc','slices','ticks','frequency','allocations','calibration','gc') {
            $value = $row.$field
            if (($value -isnot [long] -and $value -isnot [int]) -or $value -lt 0) {
                throw "Invalid $field in $Id sample $i"
            }
        }
        if ($row.index -ne $i -or $start.AddMinutes($i).ToString('O') -cne $row.time -or
            'John' -cne $row.player -or $row.energy.GetType() -notin [long],[double] -or
            $row.maxEnergy.GetType() -notin [long],[double] -or $row.energy -ne 100 -or $row.maxEnergy -ne 100 -or
            $row.narration -isnot [string] -or [string]::IsNullOrWhiteSpace($row.narration) -or
            $row.steps -ne 1 -or $row.npc -ne 1 -or !$row.slices -or !$row.ticks -or
            !$row.allocations -or $row.calibration -ne 1 -or !$row.frequency -or $row.frequency -ne $data.samples[0].frequency) {
            throw "Unexpected workload or measurement in $Id sample $i"
        }
    }
    [pscustomobject]@{ series=$data; version=$report.version; revision=$report.revision }
}

function Get-Distribution([double[]]$Values) {
    [array]::Sort($Values)
    # Ten measured commands. The nearest-rank 95th percentile is the maximum.
    [pscustomobject]@{ min=$Values[0]; median=($Values[4]+$Values[5])/2; p95=$Values[9]; max=$Values[9] }
}

function Measure-BurstSeries($Series) {
    $rows = $Series.samples[3..12]
    [pscustomobject]@{
        runId = $Series.runId
        inputsHash = $Series.inputsHash
        milliseconds = Get-Distribution ($rows | ForEach-Object { 1000.0 * $_.ticks / $_.frequency })
        allocations = Get-Distribution $rows.allocations
        gc = ($rows | Measure-Object gc -Sum).Sum
        steps = ($rows | Measure-Object steps -Sum).Sum
        npc = ($rows | Measure-Object npc -Sum).Sum
        slices = ($rows | Measure-Object slices -Sum).Sum
    }
}

$a = Read-BurstRun $Left
$b = Read-BurstRun $Right
if ($a.version -cne $b.version -or $a.revision -cne $b.revision -or
    $a.series.samples[0].frequency -ne $b.series.samples[0].frequency -or
    $a.series.fixtureHash -ne $b.series.fixtureHash -or $a.series.protocolHash -ne $b.series.protocolHash) {
    throw 'Different Unity, timer, fixture or protocol'
}
$changed = $a.series.inputsHash -ne $b.series.inputsHash
if ($changed -and !$AllowSourceChange) { throw 'Inputs differ. Review changes before using -AllowSourceChange.' }
for ($i = 0; $i -lt 13; $i++) {
    if ($a.series.samples[$i].narration -cne $b.series.samples[$i].narration) {
        throw "Narration differs at sample $($i+1)"
    }
}
$first = Measure-BurstSeries $a.series
$second = Measure-BurstSeries $b.series
[pscustomobject]@{
    version=$a.version; revision=$a.revision; fixtureHash=$a.series.fixtureHash; protocolHash=$a.series.protocolHash
    inputsChanged=$changed; warmups=3; measured=10; left=$first; right=$second
    rightMinusLeft=[pscustomobject]@{
        medianMs=$second.milliseconds.median-$first.milliseconds.median
        p95Ms=$second.milliseconds.p95-$first.milliseconds.p95
        medianAllocations=$second.allocations.median-$first.allocations.median
        p95Allocations=$second.allocations.p95-$first.allocations.p95
        gc=$second.gc-$first.gc
        slices=$second.slices-$first.slices
    }
}
