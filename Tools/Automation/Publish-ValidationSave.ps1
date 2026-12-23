#requires -Version 7.5
# Run without -Deliver to check the reviewed handoff. No existing save is opened.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('\A[a-f0-9]{32}\z')][string]$RunId,
    [Parameter(Mandatory)][ValidatePattern('\A[a-f0-9]{64}\z')][string]$ExpectedHash,
    [switch]$Deliver
)
$ErrorActionPreference = 'Stop'
$root = 'E:\UnityProjects\MistEra_workspace'
$source = [IO.Path]::GetFullPath("$PSScriptRoot\..\..")
if ($source -ne 'E:\UnityProjects\MistEra') { throw 'Unexpected checkout' }
$run = "$root\Runs\$RunId"
$save = "$source\Save"

function Assert-PlainItem([string]$Path) {
    if ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path $Path" }
}
function Read-Evidence([string]$Path) {
    Assert-PlainItem $Path
    Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable -DateKind String
}
function Get-ExistingMetadata {
    # Include autosaves, without reading their contents.
    foreach ($file in [IO.DirectoryInfo]::new($save).EnumerateFiles()) {
        if ($file.Name -ne $name) { "$($file.Name)|$($file.Length)|$($file.LastWriteTimeUtc.Ticks)" }
    }
}
foreach ($dir in 'E:\UnityProjects',$source,$save,$root,"$root\Validation","$root\Fixtures",
    "$root\Reports","$root\Runs",$run,"$root\.runner.lock") { Assert-PlainItem $dir }
$lock = [IO.File]::Open("$root\.runner.lock",'Open','ReadWrite','None')
try {
    . "$PSScriptRoot\WorkerPool.ps1"
    if (Get-EditorInventory | Where-Object PoolProject) { throw 'Automation Editor still running' }
    $report = Read-Evidence "$root\Reports\$RunId.json"
    $session = Read-Evidence "$run\Session.json"
    # Reports predating the pool used the original shared Project directory.
    $project = "$root\Project"
    if ($report.Contains('worker')) {
        $ready = Read-Evidence "$run\ready.json"
        if ($report.worker -isnot [string] -or $report.worker -cnotmatch '\AWorker0[1-3]\z' -or
            $report.worker -cne $ready.worker -or !$session.pid -or $session.pid -ne $ready.pid) {
            throw 'Worker identity does not match the isolated session'
        }
        Assert-PlainItem "$root\$($report.worker)"
        $project = "$root\$($report.worker)\Project"
    }
    Assert-PlainItem $project
    Assert-PlainItem "$project\Save"
    if ($report.run -ne $run -or $report.action -ne 'Session' -or $report.status -ne 'Passed' -or
        $report.changedRoots.Count -or $report.exitedEditors.Count -or
        $session.status -ne 'Passed' -or $session.exitCode -ne 0 -or !$session.Contains('exitCode')) {
        throw 'Clean isolated session required'
    }
    $steps = @(foreach ($file in Get-ChildItem -LiteralPath $run -File -Filter 'scenario-*.json') {
        if ($file.Name -cmatch '^scenario-[0-9a-f]{32}\.json$') { Read-Evidence $file.FullName }
    })
    if (!$steps.Count -or @($steps | Where-Object { $_.pass -ne $true }).Count) { throw 'Missing or failed plans' }
    $exports = @($steps | Where-Object { $_.step.op -eq 'validation' })
    $loads = @($steps | Where-Object { $_.step.validationFile -and $_.step.op -eq 'click' })
    if ($exports.Count -ne 1 -or $loads.Count -ne 1) { throw 'Need one export and one UI load' }
    $candidate = $exports[0].validation
    $name = $candidate.file
    if ($name -cnotmatch '\AValidation_[A-Za-z0-9_-]{1,32}_[a-f0-9]{10}\.json\z' -or
        !$name.EndsWith("_$($RunId.Substring(0,10)).json") -or $candidate.sha256 -ne $ExpectedHash -or
        $candidate.fixture -cnotmatch '\A[a-zA-Z0-9_-]{1,64}\z') { throw 'Unexpected candidate identity' }
    $load = $loads[0]
    if ($load.step.validator -ne 'ButtonValidator_LoadSave' -or ($load.label -split '\r?\n')[0].Trim() -cne $name -or
        $load.tooltip -or $load.clicks.Count -ne 1 -or $load.before.scenes -notcontains 'Menu_Intro') {
        throw 'Missing exact browser selection'
    }
    $later = @($steps | Where-Object { $_.traceIds.Count -and [int]$_.traceIds[0] -gt [int]$load.clicks[0] })
    if (!@($later | Where-Object { $_.step.op -eq 'state' -and $_.state.ready -and $_.state.scenes -contains 'Menu_Game' }).Count -or
        !@($later | Where-Object { $_.step.op -eq 'click' -and $_.clicks.Count }).Count) { throw 'Missing post-load gameplay evidence' }
    $inputs = @("$root\Fixtures\Scenario-$($candidate.fixture).json","$project\Save\$name","$root\Validation\$name")
    foreach ($path in $inputs) {
        Assert-PlainItem $path
        if ((Get-FileHash -LiteralPath $path).Hash -ne $ExpectedHash) { throw 'Fixture or candidate changed' }
    }
    $destination = "$save\$name"
    if (Test-Path -LiteralPath $destination) { throw 'Destination already exists' }
    if ($Deliver) {
        $before = @(Get-ExistingMetadata | Sort-Object)
        # Only publish complete verified bytes. The rename stays on the same volume.
        $temp = "$root\Validation\$([guid]::NewGuid().ToString('N')).tmp"
        [IO.File]::Copy($inputs[-1],$temp,$false)
        if ((Get-FileHash -LiteralPath $temp).Hash -ne $ExpectedHash) { throw 'Copy changed' }
        Assert-PlainItem $save
        [IO.File]::Move($temp,$destination,$false)
        Assert-PlainItem $destination
        if ((Get-FileHash -LiteralPath $destination).Hash -ne $ExpectedHash) { throw 'Delivered hash mismatch' }
        $after = @(Get-ExistingMetadata | Sort-Object)
        if (($before -join "\n") -cne ($after -join "\n")) { throw 'Delivered, but other save metadata changed concurrently' }
    }
    [pscustomobject]@{File=$name; SHA256=$ExpectedHash; Delivered=$Deliver.IsPresent; Run=$RunId}
} finally { $lock.Dispose() }
