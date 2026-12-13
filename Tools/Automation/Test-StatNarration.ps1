#requires -Version 7.5
# Use after LoadStart and FirstMinute in a fresh session. Never publish a synthetic setup.
param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId)
$ErrorActionPreference = 'Stop'
$send = "$PSScriptRoot\Send-MistEra.ps1"
$cases = @(
    @('one',99,100,'精力+1'),
    @('half',99.5,100,'精力+0.5'),
    @('hundredth',99.99,100,'精力+0.01'),
    @('recover',98,100,'精力+2 耐力+2 HP+2 MP+2'),
    @('full',100,100,''),
    @('spend',10,5,'精力-5 耐力-5'),
    @('floor',2,0,'精力-2 耐力-2'),
    @('empty',0,0,'')
)
$time = [datetime]'1980-08-01T07:01:00'
foreach ($case in $cases) {
    $mode,$start,$end,$line = $case
    $before = (& $send $RunId statsetup $mode -Raw).state
    if ($before.time -cne $time.ToString('O') -or $before.player -cne 'John' -or
        [math]::Abs($before.energy - $start) -gt .0001 -or $before.event -or !$before.ready) {
        throw "Unexpected initial state for $mode"
    }
    $plan = Get-Content "$PSScriptRoot\Scenarios\FirstMinute.json" -Raw | ConvertFrom-Json -AsHashtable -DateKind String
    $plan[0].equals.time = $before.time
    $plan[0].equals.energy = $before.energy
    $time = $time.AddMinutes(1)
    $expected = $plan[4]
    $expected.equals.time = $time.ToString('O')
    $expected.equals.energy = $end
    $expected.checkEnergy = $end - $start
    if ($mode -in 'recover','full') {
        $gap = if ($mode -eq 'recover') { 2 } else { 0 }
        foreach ($key in 'hp','mp','stamina') {
            $max = $before[@{hp='maxHP';mp='maxMP';stamina='maxStamina'}[$key]]
            if ($before[$key] -ne ($max - $gap)) { throw "Unexpected $key for $mode" }
            $expected.equals[$key] = $max
        }
    }
    if ($mode -in 'spend','floor','empty') {
        if ($before.stamina -ne $start) { throw 'Unexpected stamina' }
        $expected.equals.stamina = $end
    }
    if ($line) { $expected.exactText = "[什么都不做] John什么都没做 John: $line 经过1分钟" }
    Write-Host "Testing $mode"
    & "$PSScriptRoot\Invoke-Scenario.ps1" -RunId $RunId -Steps $plan
}
