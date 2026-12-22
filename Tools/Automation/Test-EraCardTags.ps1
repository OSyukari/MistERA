#requires -Version 7.5
# Read-only coverage check. Lua effect timing and recipients still need gameplay tests.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../Mods/OcgScriptsEra/Cards'
$document = Join-Path $PSScriptRoot '../../Docs/OCG/ADAPTATIONS.md'
$lines = Get-Content -LiteralPath $document
$fields = 'eraOutfitTags','eraStoredTags','eraEquippedCardTags','eraEquipTargetTags','eraOpponentTags'
$tags = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$cards = @{}
$covered = @{}
$modules = @{}

function Get-EraTableRows([string]$Section) {
    $start = "<!-- era-$Section -->"
    $end = "<!-- /era-$Section -->"
    $first = [Array]::IndexOf($lines, $start)
    $last = [Array]::IndexOf($lines, $end)
    if ($first -lt 0 -or $last -le $first -or $first -ne [Array]::LastIndexOf($lines, $start) -or
        $last -ne [Array]::LastIndexOf($lines, $end)) {
        throw "ADAPTATIONS.md needs one ordered pair of $start and $end"
    }
    $divider = '^\|(?:\s*:?-+:?\s*\|)+$'
    for ($i = $first + 1; $i -lt $last; $i++) {
        $line = $lines[$i].Trim()
        if (!$line.StartsWith('|') -or $line -match $divider -or $lines[$i+1].Trim() -match $divider) { continue }
        if (!$line.EndsWith('|')) { throw "ADAPTATIONS.md line $($i+1) lacks its final |" }
        [pscustomobject]@{ Number = $i+1; Cells = $line.Trim('|').Split('|').Trim() }
    }
}

function Assert-EraTags([string]$Context, $Values) {
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    if ($Values -isnot [array] -or !$Values.Count) { throw "$Context needs a nonempty array of tags" }
    foreach ($tag in $Values) {
        if ($tag -isnot [string] -or !$tags.Contains($tag)) { throw "$Context has unregistered tag '$tag'" }
        if (!$seen.Add($tag)) { throw "$Context repeats tag '$tag'" }
    }
}

function Register-EraReview([string]$Id, [string]$Module, [int]$Line, [hashtable]$Mapping) {
    if (!$cards.ContainsKey($Id)) { throw "ADAPTATIONS.md line $Line lists unknown card '$Id'" }
    if ($covered.ContainsKey($Id)) { throw "Card $Id repeated on lines $($covered[$Id]) and $Line" }
    $card = $cards[$Id]
    if ($Module -cne $card.Module) { throw "Card $Id on line $Line belongs to $($card.Module), not $Module" }
    $covered[$Id] = $Line
    foreach ($field in $fields) {
        $expected = $card.Data[$field]
        if ($card.Data.Contains($field)) { Assert-EraTags "$Module $Id $field" $expected }
        $fromJson = ($expected | Sort-Object -CaseSensitive) -join ','
        $fromTable = ($Mapping[$field] | Sort-Object -CaseSensitive) -join ','
        if ($fromJson -cne $fromTable) {
            throw "ADAPTATIONS.md line $Line differs from $Module card $Id for $field (expected '$($expected -join ',')')"
        }
    }
}

foreach ($folder in 'ERAOCG_nsfw','ERAOCG_original') {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $root $folder) -File -Filter '*.json')
    if (!$files.Count) { throw "No card modules in $folder" }
    foreach ($file in $files) {
        $modules.Add($file.BaseName, $true)
        $json = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -AsHashtable
        $entries = @($json.Cards.modules.Values.data)
        if (!$entries.Count) { throw "No cards in $file" }
        foreach ($card in $entries) {
            $id = [string]$card.id
            if ($id -notmatch '^[1-9][0-9]*$' -or $cards.ContainsKey($id)) { throw "Invalid or duplicate card '$id' in $file" }
            foreach ($key in $card.Keys -match '^era.*Tags$') {
                if ($key -cnotin $fields) { throw "Unknown tag field '$key' on $id in $file" }
            }
            $cards[$id] = @{ Module = $file.BaseName; Data = $card }
        }
    }
}

foreach ($row in Get-EraTableRows 'tags') {
    if ($row.Cells[0] -cnotmatch '^`([A-Za-z][A-Za-z0-9_]*)`$' -or !$tags.Add($Matches[1])) {
        throw "Invalid or duplicate tag on ADAPTATIONS.md line $($row.Number)"
    }
}
if (!$tags.Count) { throw 'ADAPTATIONS.md has an empty tag dictionary' }
foreach ($row in Get-EraTableRows 'mapped') {
    $line = $row.Number
    if ($row.Cells.Count -lt 4 -or $row.Cells[0] -notmatch '^`([0-9]+)`$') { throw "Invalid card on ADAPTATIONS.md line $line" }
    $id = $Matches[1]
    $mapping = @{}
    foreach ($entry in $row.Cells[2] -split '\s*/\s*') {
        if ($row.Cells[2] -ceq 'none' -and $row.Cells[3]) { break }
        $key, $values = $entry -split '\s*=\s*', 2
        if (($key -cnotin $fields -and $key -cne 'dynamic') -or $mapping.ContainsKey($key)) {
            throw "Unknown or duplicate field '$key' on ADAPTATIONS.md line $line"
        }
        $mapping[$key] = @($values -split '\s*,\s*')
        Assert-EraTags "ADAPTATIONS.md line $line $key" $mapping[$key]
    }
    Register-EraReview $id $row.Cells[1] $line $mapping
}
$mapped = $covered.Count
$reviewedModules = @{}
foreach ($row in Get-EraTableRows 'reviewed') {
    if ($row.Cells.Count -ne 2) { throw "Invalid reviewed row on ADAPTATIONS.md line $($row.Number)" }
    if ($reviewedModules.ContainsKey($row.Cells[0])) { throw "Repeated module on ADAPTATIONS.md line $($row.Number)" }
    $reviewedModules[$row.Cells[0]] = $true
    foreach ($id in $row.Cells[1] -split '\s*,\s*') {
        Register-EraReview $id $row.Cells[0] $row.Number @{}
    }
}
$missing = @($cards.Keys | Where-Object { !$covered.ContainsKey($_) } | Sort-Object)
if ($missing.Count) { throw "Missing cards in ADAPTATIONS.md: $($missing -join ', ')" }
"ERA audit passed for $($cards.Count) cards in $($modules.Count) modules ($mapped mapped, $($covered.Count - $mapped) reviewed without tags, $($tags.Count) registered tags)."
