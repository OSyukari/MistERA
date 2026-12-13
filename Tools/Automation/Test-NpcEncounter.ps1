#requires -Version 7.5
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$RunId,
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9_-]{1,58}$')][string]$Prefix,
    [Parameter(Mandatory)][ValidateSet('Create','Accept','Refuse','Forced')][string]$Case
)
$ErrorActionPreference = 'Stop'
$send = "$PSScriptRoot/Send-MistEra.ps1"
$plan = "$PSScriptRoot/Invoke-Scenario.ps1"
$fixture = if ($Case -eq 'Create') { 'start01' } else { $Prefix + $Case }
Get-FileHash -LiteralPath "E:\UnityProjects\MistEra_workspace\Fixtures\Scenario-$fixture.json"
& $plan $RunId -Steps @(
    @{op='expect';option=0;name='TEXT_LINKBTN';enabled=$true}
    @{op='load';arg=$fixture}
    @{op='state';equals=@{ready=$true;event=$false;pending=$false;player='John';time='1980-08-01T07:00:00.0000000'}}
)
if ($Case -eq 'Create') {
    $setup = & $send $RunId npcfixtures $Prefix -Raw
    if ($setup.state.errors) { throw 'Error creating NPC fixtures' }
    foreach ($suffix in 'Accept','Refuse','Forced') {
        Get-FileHash -LiteralPath "E:\UnityProjects\MistEra_workspace\Fixtures\Scenario-$Prefix$suffix.json"
    }
    return
}
$before = (& $send $RunId encounter -Raw).encounter
$actor = @($before | Where-Object { $_.name -eq 'Alex' })
$dog = @($before | Where-Object { $_.base -eq 'creature_animal_dog_template_1' })
if ($actor.Count -ne 1 -or $dog.Count -ne 1 -or $actor[0].id -eq 0 -or
    $actor[0].duration -ne 5 -or $actor[0].actors.Count -ne 1 -or $dog[0].job -ne 'Job_CharaCOM') {
    throw 'Expected a solo NPC scene and a pending approach'
}
& $plan $RunId -Steps @(
    @{op='expect';validator='ButtonValidator_validateCOM';text='[什么都不做]';tooltip='耗时 1 分钟';enabled=$true}
    @{op='click';validator='ButtonValidator_validateCOM';text='[什么都不做]';tooltip='耗时 1 分钟';enabled=$true}
    @{op='advanceLogs'}
    @{op='state';equals=@{ready=$true;event=$false;pending=$false;updating=$false;time='1980-08-01T07:01:00.0000000'}}
)
$after = (& $send $RunId encounter -Raw).encounter
$after | ConvertTo-Json -Compress
$scene = $after | Where-Object { $_.id -eq $actor[0].id }
$animal = $after | Where-Object { $_.id -eq $dog[0].id }
if (!$scene -or !$animal -or $scene.actors -notcontains $actor[0].id) { throw 'Missing participant' }
if ($Case -eq 'Refuse') {
    if ($scene.actors.Count -ne 1 -or $scene.duration -ne 4 -or $null -ne $animal.duration -or
        $animal.refusedBy -notcontains $scene.id) {
        throw 'Refusal did not preserve solo scene'
    }
} elseif ($scene.actors.Count -ne 2 -or $scene.actors -notcontains $animal.id -or
    $scene.duration -ne 150 -or $animal.duration -ne 150 -or
    (($scene.forcedBy -contains $animal.id) -ne ($Case -eq 'Forced'))) {
    throw 'Incorrect join, roles or timer'
}
Write-Host "Passed NPC $Case"
