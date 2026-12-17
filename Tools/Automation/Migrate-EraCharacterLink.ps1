# Migrates the card <-> duelist character link to card ownership:
#   cards carry "eraCharacter": "<character baseID>"; characters drop "eraOcgId".
# Idempotent. Run from anywhere.
$ErrorActionPreference = "Stop"
$root = Join-Path $PSScriptRoot "..\.."
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Remove-EraOcgId([string]$path) {
    $raw = [IO.File]::ReadAllText($path)
    $new = [regex]::Replace($raw, '(?m)^[ \t]*"eraOcgId"\s*:\s*\d+\s*,\r?\n', '')
    if ($new -ne $raw) { [IO.File]::WriteAllText($path, $new, $utf8); return $true }
    return $false
}

function Add-CardField([string]$path, [int]$cardId, [string]$anchorLine, [string]$fieldLine) {
    $raw = [IO.File]::ReadAllText($path)
    $anchor = '"id": ' + $cardId + ','
    if (([regex]::Matches($raw, [regex]::Escape($anchor))).Count -ne 1) { throw "Anchor $cardId in $path is not unique" }
    $idx = $raw.IndexOf($anchor)
    $next = [regex]::Match($raw.Substring($idx + $anchor.Length), '\n\s+"id": \d+,')
    $objEnd = if ($next.Success) { $idx + $anchor.Length + $next.Index } else { $raw.Length }
    $region = $raw.Substring($idx, $objEnd - $idx)
    if ($region.Contains('"eraCharacter"')) { return $false }
    if (([regex]::Matches($region, [regex]::Escape($anchorLine))).Count -ne 1) { throw "Field anchor '$anchorLine' for $cardId in $path is not unique" }
    $at = $idx + $region.IndexOf($anchorLine, [StringComparison]::Ordinal) + $anchorLine.Length
    $lineStart = $raw.LastIndexOf("`n", $at - $anchorLine.Length) + 1
    $indent = $raw.Substring($lineStart, $at - $anchorLine.Length - $lineStart)
    $lineEnd = $raw.IndexOf("`n", $at)
    [IO.File]::WriteAllText($path, $raw.Substring(0, $lineEnd + 1) + $indent + $fieldLine + "`n" + $raw.Substring($lineEnd + 1), $utf8)
    return $true
}

$changed = 0
foreach ($file in Get-ChildItem (Join-Path $root "Data/FactionDefs") -Recurse -File -Filter *.json) {
    if (Remove-EraOcgId $file.FullName) { $changed++; "eraOcgId removed: $($file.Name)" }
}

# Blue Archive originals: placeholder characters, except the two campaign characters.
$ba = @{
    'Data/Cards/ERAOCG_original/BlueArchiveMillennium.json' = @(6000, 6001, 6002, 6003, 6004, 6005, 6006, 6007, 6008)
    'Data/Cards/ERAOCG_original/BlueArchiveTrinity.json'    = @(6010, 6011, 6012, 6013, 6014, 6015, 6016, 6017, 6018, 6019, 6020, 6021, 6022)
    'Data/Cards/ERAOCG_original/BlueArchiveGehenna.json'    = @(6025, 6026, 6027, 6028, 6029, 6030, 6031, 6032, 6033, 6034)
}
foreach ($rel in $ba.Keys) {
    $path = Join-Path $root $rel
    foreach ($id in $ba[$rel]) {
        $base = switch ($id) { 6033 { 'Campaign1_Char_Ako' } 6007 { 'Campaign1_Char_Yuuka' } default { "era_duel_$id" } }
        if (Add-CardField $path $id ('"id": ' + $id + ',') ('"eraCharacter": "' + $base + '",')) { $changed++ }
    }
}

# Story OCG cards keep eraLinks as their identity number.
$story = @{ 1880 = 60303688; 1881 = 69680031; 1883 = 45883110; 1884 = 68468459; 1885 = 62962630
            1888 = 48654323; 1890 = 26847978; 1891 = 56196385; 1930 = 25592142 }
foreach ($n in $story.Keys) {
    $id = $story[$n]
    $hit = Get-ChildItem (Join-Path $root "Data/Cards/OCG") -File -Filter *.json |
        Where-Object { ([IO.File]::ReadAllText($_.FullName)).Contains('"id": ' + $id + ',') } | Select-Object -First 1
    if (-not $hit) { throw "Card $id not found" }
    $anchorLine = '"eraLinks": [' + $n + '],'
    if (Add-CardField $hit.FullName $id $anchorLine ('"eraCharacter": "era_duel_' + $n + '",')) { $changed++ }
}
"Changed: $changed"
