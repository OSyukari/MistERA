#requires -Version 7.5
[CmdletBinding(DefaultParameterSetName='File')]
param(
    [Parameter(Mandatory,Position=0)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId,
    [Parameter(Mandatory,Position=1,ParameterSetName='File')][string]$Plan,
    [Parameter(Mandatory,ParameterSetName='Inline')][System.Collections.IDictionary[]]$Steps,
    [switch]$Render,
    [ValidatePattern('^(\d+x\d+)?$')][string]$Resolution = ''
)
$ErrorActionPreference='Stop'
if ($Plan) { $steps = @(Get-Content -LiteralPath $Plan -Raw | ConvertFrom-Json -AsHashtable -DateKind String) }
if (!$steps.Count -or $steps[-1].op -notin 'expect','state','snapshot') { throw 'End the plan with an observation' }
$send = "$PSScriptRoot\Send-MistEra.ps1"
$dir = "E:\UnityProjects\MistEra_workspace\Runs\$RunId"
$results = [Collections.Generic.List[object]]::new()
function Save-Frame($Record) {
    $shot = & $send $RunId screenshot $Resolution -Raw
    $Record.images += $shot.image
    $Record.frames += @{request=$shot.requestId; image=$shot.image; width=$shot.imageWidth; height=$shot.imageHeight;
        uiWidth=$shot.ui.width; uiHeight=$shot.ui.height}
}
function Read-Transcript($Record) {
    $trace = & $send $RunId transcript -Raw
    $Record.traceIds += $trace.requestId
    $Record.messages += @($trace.messages | Where-Object { $_.seq -gt $cursor.lines })
    $Record.queue += @($trace.queue | Where-Object { $_.seq -gt $cursor.queued })
    $cursor.lines = $trace.messages.Count
    $cursor.queued = $trace.queue.Count
    if ($trace.state.errors) { throw 'Unity error while collecting log evidence' }
    if ($trace.state.event -and !$Record.step.event -and !$Record.step.opensEvent) { throw 'Unexpected event after step' }
}
function Read-Control($node,$step) {
    if ($node.clickable -and $node.hit -and
        (!$step.Contains('option') -or $node.optionId -eq $step.option) -and
        (!$step.name -or $node.name -ceq $step.name) -and
        (!$step.validationFile -or (($node.text -split '\r?\n')[0].Trim() -ceq $candidate.file)) -and
        (!$step.validator -or $node.validator -ceq $step.validator) -and
        (!$step.text -or $node.text -ceq $step.text) -and
        (!$step.tooltipPattern -or $node.tooltip -cmatch $step.tooltipPattern) -and
        (!$step.tooltip -or ([string]$node.tooltip).Contains($step.tooltip))) { $node }
    foreach ($child in $node.children) { Read-Control $child $step }
}
$last = $null
$candidate = $null
$baseline = & $send $RunId transcript -Raw
$cursor = @{lines=$baseline.messages.Count;queued=$baseline.queue.Count}
try {
    foreach ($step in $steps) {
        $deadline = [datetime]::UtcNow.AddSeconds(60)
        $record = [ordered]@{step=$step;pass=$false;messages=@();queue=@();traceIds=@();images=@();frames=@();clicks=@()}
        $results.Add($record)
        if ($step.op -eq 'state' -and !$step.equals.Count) { throw 'Missing state assertions' }
        if ($step.validationFile -and !$candidate) { throw 'No validation export in this plan' }
        if ($step.op -in 'load','capture','menu','browsercopy','validation') {
            $check = & $send $RunId state -Raw
            if ($check.state.event -or $check.state.updating -or $check.state.pending -or $check.state.errors) { throw 'Unsafe setup state' }
        }
        do {
            $op = $step.op
            $select = $op -in 'click','hover','expect','advanceLogs'
            $response = if ($select) { & $send $RunId snapshot -Raw } else { & $send $RunId $op $step.arg -Raw }
            $state = $response.state
            $record.state = $state
            if ($op -eq 'validation') {
                $candidate = $record.validation = $response.validation
                $record.exportRequest = $response.requestId
            }
            if ($state.errors) { throw "Unity logged $($state.errors) errors" }
            if ($state.event -and $step.event -ne $true) { throw 'Unexpected event. Inspect a snapshot before responding.' }
            if ($op -eq 'advanceLogs') {
                Read-Transcript $record
                if ($state.ready -and !$state.animating -and !$state.pending -and !$state.updating -and $state.view -eq 'View_Room') { break }
                if ($state.view -eq 'View_Logs' -and !$state.updating -and !$state.waiting) {
                    $logs = @($response.ui.roots | ForEach-Object { Read-Control $_ @{name='Logs view'} })
                    if ($logs.Count -ne 1) { throw 'Expected one log control' }
                    if ($Render) { Save-Frame $record }
                    $clicked = & $send $RunId click $logs[0].id -Raw
                    $record.clicks += $clicked.requestId
                    if ($clicked.state.errors -or $clicked.state.event) { throw 'Interrupted while advancing logs' }
                }
                if ([datetime]::UtcNow -ge $deadline) { throw 'Log timeout' }
                Start-Sleep -Milliseconds 400
                continue
            }
            if ($select) {
                $found = @($response.ui.roots | ForEach-Object { Read-Control $_ $step })
                if ($found.Count -gt 1) { throw "Ambiguous UI selector $($step|ConvertTo-Json -Compress)" }
                if ($found.Count -eq 1) {
                    $button = $found[0]
                    $record.path = $button.path
                    $record.tooltip = $button.tooltip
                    $record.label = $button.text
                    if ($step.validationFile -and (!$button.interactable -or $button.tooltip)) {
                        throw 'Validation file is disabled or has a compatibility warning'
                    }
                    if ($step.Contains('enabled') -and $button.interactable -ne $step.enabled) { throw 'Wrong enabled state' }
                    if ($op -ne 'expect') {
                        if ($step.event -and !$state.event) { throw 'Expected a live event' }
                        if ($Render -and $op -eq 'click') { Save-Frame $record }
                        $action = & $send $RunId $op $button.id -Raw
                        if ($op -eq 'click') { $record.clicks += $action.requestId }
                        $record.before = $state
                        $state = $record.state = $action.state
                        if ($state.errors -or ($state.event -and !$step.opensEvent -and !$step.event)) { throw 'Unexpected click result' }
                    }
                    break
                }
            } elseif ($op -eq 'state') {
                $match=$true
                foreach ($key in $step.equals.Keys) {
                    if (!$state.Contains($key) -or $state[$key] -cne $step.equals[$key]) { $match=$false }
                }
                if ($match) { break }
            } else { break }
            if ([datetime]::UtcNow -ge $deadline) { throw 'Expected UI or state did not appear' }
            Start-Sleep -Milliseconds 500
        } while ($true)
        $delta = @{}
        if ($last) {
            foreach ($key in $state.Keys) {
                if (($last[$key]|ConvertTo-Json -Compress) -cne ($state[$key]|ConvertTo-Json -Compress)) {
                    $delta[$key] = @($last[$key],$state[$key])
                }
            }
        }
        $record.changes = $delta
        $last = $state
        Start-Sleep -Milliseconds 350
        Read-Transcript $record
        if ($step.narration -or $step.exactText) {
            $trace = & $send $RunId transcript -Raw
            $record.narration = & "$PSScriptRoot\Test-Narration.ps1" -Trace $trace -From $baseline.messages.Count -Expected $step.narration -AtPrompt:([bool]$step.event) -Options $step.options -ExactText $step.exactText
            if (!$record.narration.pass) { throw ($record.narration.errors -join ', ') }
            foreach ($warning in $record.narration.review) { Write-Warning $warning }
        }
        if ($step.elapsedMinutes) {
            $elapsed = ([datetime]$state.time - [datetime]$baseline.state.time).TotalMinutes
            if ($elapsed -ne $step.elapsedMinutes) { throw "Unexpected elapsed time $elapsed" }
            $record.elapsedMinutes = $elapsed
        }
        if ($step.Contains('checkEnergy')) {
            $record.energyDelta = $state.energy - $baseline.state.energy
            if ($null -eq $state.energy -or $null -eq $baseline.state.energy) { throw 'Missing player energy observation' }
            $record.energyReview = if ([math]::Abs($record.energyDelta - $step.checkEnergy) -gt .001) {
                "Narrated change $($step.checkEnergy), observed net change $($record.energyDelta). Check caps and other effects."
            } else { 'Matches' }
            if ($record.energyReview -ne 'Matches') { throw $record.energyReview }
        }
        $record.pass=$true
        Write-Host "Passed $($results.Count) $op $($record.path)"
    }
} catch {
    if ($results.Count) {
        $results[-1].failure = $_.Exception.Message
        try { if ($Render) { Save-Frame $results[-1] }; Read-Transcript $results[-1] }
        catch { $results[-1].evidenceError = $_.Exception.Message }
    }
    throw
} finally {
    $report = "$dir\scenario-$([guid]::NewGuid().ToString('N')).json"
    $results | ConvertTo-Json -Depth 15 -AsArray | Set-Content $report
    Write-Host $report
}
