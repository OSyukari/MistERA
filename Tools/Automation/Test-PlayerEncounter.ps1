#requires -Version 7.5
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$RunId,
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9_-]{1,64}$')][string]$Fixture,
    [Parameter(Mandatory)][ValidateSet('CreateForced','CreateRefuse','Accept','Refuse','Forced')][string]$Case,
    [switch]$Validation
)
$ErrorActionPreference = 'Stop'
$send = "$PSScriptRoot/Send-MistEra.ps1"
$plan = "$PSScriptRoot/Invoke-Scenario.ps1"
$creating = $Case -like 'Create*'
$source = if ($creating) { 'start01' } else { $Fixture }
Get-FileHash -LiteralPath "E:\UnityProjects\MistEra_workspace\Fixtures\Scenario-$source.json"
$steps = @(@{op='expect';option=0;name='TEXT_LINKBTN';enabled=$true})
if ($Validation) {
    if ($creating) { throw 'Validation requires an existing fixture' }
    $steps += @(
        @{op='validation';arg="${Fixture}:DogJoin"}
        @{op='click';option=1;validator='ButtonValidator_Load'}
        @{op='click';validator='ButtonValidator_LoadSave';validationFile=$true;enabled=$true}
    )
} else { $steps += @{op='load';arg=$source} }
$steps += @{op='state';equals=@{ready=$true;event=$false;pending=$false;time='1980-08-01T07:00:00.0000000'}}
& $plan $RunId -Steps $steps
if ($creating) {
    $mode = if ($Case -eq 'CreateForced') { 'player-forced' } else { 'player-refuse' }
    $setup = & $send $RunId encountersetup $mode -Raw
    if ($setup.state.errors -or !$setup.state.ready) { throw 'Setup failed' }
    & $send $RunId capture $Fixture
    Get-FileHash -LiteralPath "E:\UnityProjects\MistEra_workspace\Fixtures\Scenario-$Fixture.json"
    return
}
$initial = & $send $RunId encounter -Raw
$before = $initial.encounter
$dog = @($before | Where-Object { $_.base -eq 'creature_animal_dog_template_1' })
$player = $before | Where-Object { $_.id -eq 0 }
if ($dog.Count -ne 1 -or $player.duration -ne 5 -or $player.actors.Count -ne 1 -or
    $dog[0].job -ne 'Job_CharaCOM' -or $player.name -ne 'Alex') { throw 'Unexpected setup' }
$refusal = if ($Case -eq 'Refuse') { '[拒绝]' } else { '[拒绝（会失败）]' }
$choice = if ($Case -eq 'Accept') { '[接受]' } else { $refusal }
& $plan $RunId -Steps @(
    @{op='expect';validator='ButtonValidator_validateCOM';text='[什么都不做]';tooltip='耗时 1 分钟';enabled=$true}
    @{op='click';validator='ButtonValidator_validateCOM';text='[什么都不做]';opensEvent=$true}
    @{op='click';name='Logs view';event=$true}
    @{op='expect';validator='Button_OptionBtn';text='[接受]';event=$true;enabled=$true}
    @{op='expect';validator='Button_OptionBtn';text=$refusal;event=$true;enabled=$true}
)
$pending = (& $send $RunId encounter -Raw).encounter | Where-Object { $_.id -eq 0 }
if ($pending.duration -ne 4 -or $pending.actors.Count -ne 1) { throw 'Premature join or wrong timer' }
$cursor = (& $send $RunId transcript -Raw).messages.Count
$steps = @(@{op='click';validator='Button_OptionBtn';text=$choice;event=$true;enabled=$true})
if ($Case -eq 'Forced') {
    $steps += @(
        @{op='click';name='Logs view';event=$true}
        @{op='expect';validator='Button_OptionBtn';text='[进一步亲密（进入本番）]';event=$true;enabled=$true}
        @{op='click';validator='Button_OptionBtn';text='[进一步亲密（进入本番）]';event=$true}
        @{op='expect';validator='Button_OptionBtn';text='[素股（腿间）]';tooltip='耗时';event=$true;enabled=$true}
        @{op='click';validator='Button_OptionBtn';text='[素股（腿间）]';event=$true}
    )
}
$steps += @(
    @{op='advanceLogs'}
    @{op='state';equals=@{ready=$true;event=$false;pending=$false;updating=$false;view='View_Room';errors=0}}
)
& $plan $RunId -Steps $steps
$keys = @{Accept='animal_solo_accepted';Refuse='animal_solo_refused';Forced='animal_solo_interrupted';Unavailable='animal_solo_unavailable'}
$key = $keys[$Case]
$data = Get-Content "$PSScriptRoot/../../Data/Events/Sex/SleepSexEvents.json" -Raw | ConvertFrom-Json -AsHashtable
$lines = @{}
foreach ($name in $keys.Values) {
    $lines[$name] = $data.Dictionary.Entries['zh-cn'][$name].Replace('$self.name$', $player.name).Replace('$doer.name$', $dog[0].name)
}
$rows = @((& $send $RunId transcript -Raw).messages | Select-Object -Skip $cursor)
$outcome = @($rows | Where-Object { $lines.Values -ccontains $_.text })
$nextQuestion = $rows | Where-Object { $_.type -eq 'question' } | Select-Object -First 1
if (!$lines[$key].Trim() -or $outcome.Count -ne 1 -or $outcome[0].text -cne $lines[$key] -or
    ($Case -eq 'Forced' -and (!$nextQuestion -or $nextQuestion.seq -le $outcome[0].seq))) {
    throw "Missing, duplicated or late outcome narration for $key"
}
Write-Host "Displayed $key once after the choice"
$result = & $send $RunId encounter -Raw
$result.encounter | ConvertTo-Json -Compress
$scene = $result.encounter | Where-Object { $_.id -eq 0 }
$animal = $result.encounter | Where-Object { $_.id -eq $dog[0].id }
if (!$scene -or !$animal) { throw 'Missing participant' }
if ($Case -eq 'Accept') {
    if ($scene.duration -ne 150 -or $animal.duration -ne 150 -or $scene.actors.Count -ne 2 -or
        $scene.actors -notcontains $animal.id -or $scene.forcedBy.Count -or $result.state.target -ne $animal.id) {
        throw 'Expected joined sandbox with selected partner'
    }
} elseif ($Case -eq 'Refuse') {
    if ($scene.duration -ne 4 -or $scene.actors.Count -ne 1 -or $null -ne $animal.duration -or
        $animal.refusedBy -notcontains 0) {
        throw 'Refusal did not preserve solo scene'
    }
} else {
    $messages = (& $send $RunId transcript -Raw).messages.text
    if ($null -ne $scene.duration -or $null -ne $animal.duration -or $null -eq $initial.state.energy -or
        $null -eq $result.state.energy -or $result.state.energy -ge $initial.state.energy -or
        ($messages -match '^\[(到此为止|继续)\]$') -or !($messages -match 'Alex:.*经验')) {
        throw 'Expected a mandatory choice and recorded consequences'
    }
}
Write-Host "Passed player $Case"
