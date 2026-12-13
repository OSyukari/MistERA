# Data regression for OnSleepSexInvitePlayer. Run with PowerShell 7.
$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot '../../Data/Events/Sex/SleepSexEvents.json'
$data = Get-Content -LiteralPath $path -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
$entries = ($data.Events.list | Where-Object ID -CEQ OnSleepSexInvitePlayer).events
$byLabel = @{}
foreach ($entry in $entries) { $byLabel.Add($entry.label, $entry) }

foreach ($mode in 'remote','face') {
    $route = $byLabel.start.options[0].Results
    if ($route[0].Type -cne 'AppendStringEquals' -or ($route[0].arguments -join '/') -cne 'invite_mode/remote') {
        throw 'Expected the remote message check first'
    }
    $jump = if ($mode -eq 'remote') { $route[1] } else { $byLabel.start.options[1].Results[0] }
    $branch = $byLabel[$jump.arguments[1]]
    if ($jump.Type -cne 'JumpToLabel' -or $branch.'$type' -notlike '*EventEntry_Branch,*') {
        throw "Missing inviter gender branch for $mode"
    }
    $expected = @('isMale','isFemale','')
    foreach ($index in 0..2) {
        $option = $branch.options[$index]
        $condition = $option.target_chara_conditions
        if ($option.self_chara_conditions -or ($condition -and $condition.Count -ne 1) -or
            ($condition.inviter.parameters -join '/') -cne $expected[$index]) {
            throw "Wrong inviter condition for $mode option $index"
        }
        $jump = $option.Results[0]
        $prompt = $byLabel[$jump.arguments[1]]
        if ($jump.Type -cne 'JumpToLabel' -or $prompt.'$type' -notlike '*EventEntry_Question,*' -or
            $prompt.question -cnotlike "sleep_invite_player_${mode}_*" -or $prompt.UISpec.portraitRefKey -cne 'inviter' -or
            ($prompt.options | ConvertTo-Json -Depth 20 -Compress) -cne ($byLabel.remote_q.options | ConvertTo-Json -Depth 20 -Compress)) {
            throw "Wrong prompt or choices for $mode option $index"
        }
        foreach ($locale in 'zh-cn','en-us') {
            $line = $data.Dictionary.Entries[$locale][$prompt.question]
            $pattern = if ($locale -eq 'zh-cn') { '他|她' } else { '\b(he|him|his|she|her|hers)\b' }
            $wanted = if ($locale -eq 'zh-cn') { @('他','她','') } else { @('he him','she her','') }
            $words = [regex]::Matches($line.ToLowerInvariant(), $pattern).Value | Select-Object -Unique
            if (!$line.Contains('$inviter.name$') -or !$line.Contains('$invite_room$') -or ($words -join ' ') -cne $wanted[$index]) {
                throw "Unexpected $locale text for $mode option $index — $line"
            }
        }
    }
}
Write-Output 'Passed all 12 invitation text cases and checked choice parity.'
