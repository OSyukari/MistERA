#Requires -Version 7.0
param([string]$CsvRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../EraDuelCsv.ps1')

$sheets = @{}
$lines = @(
    "`u{FEFF} 番号,2000；ID"
    '名前,Full Name,'
    '呼び名,Short:Name ；note'
    ';素質,1,99'
    '素質,121,0;note'
    '素質,11,-1'
    '素質,度胸,+1'
    '基礎,0,1500'
    '能力,0,2'
    'フラグ,420,16700'
    '素質,136,;missing'
    '素質,82,1:2'
    '素質,50,2147483648'
    '素質,011,1'
    '能力,unknown,42'
    '素質,104,；missing'
    '素質,83,1:'
    '素質,84,1x:comment'
    '素質,82,1:サド'
    '素質,26,-1；引っ込み思案'
    '能力,4,2：M感覚'
)
Add-EraDuelSheet $sheets 'sample.csv' $lines @{talent=@{'度胸'='10'}} -WarningAction SilentlyContinue -WarningVariable issues
if ($issues.Count -ne 8) { throw 'Expected eight invalid or duplicate row warnings.' }
foreach ($i in 11..18) {
    if ($issues[$i-11] -notlike "sample.csv:$i *") { throw "Missing location for line $i." }
}
$sheet = $sheets[2000]
if ($sheet.fullName -cne 'Full Name' -or $sheet.callName -cne 'Short:Name') { throw 'Lost Kojo search names.' }
if ($sheet.name -cne 'Short:Name' -or $sheet.talent.Count -ne 5 -or !$sheet.talent.ContainsKey('121') -or
    $sheet.talent['121'] -ne 0 -or $sheet.talent['11'] -ne -1 -or $sheet.talent['10'] -ne 1 -or
    $sheet.talent['82'] -ne 1 -or $sheet.talent['26'] -ne -1 -or $sheet.ability['4'] -ne 2 -or
    $sheet.base['0'] -ne 1500 -or $sheet.ability.Count -ne 2 -or $sheet.ability['0'] -ne 2 -or
    $sheet.flag['420'] -ne 16700) { throw 'Incorrect ERA directive values.' }

Add-EraDuelSheet $sheets 'fallback.csv' @('名前,Full Name','番号,1')
Add-EraDuelSheet $sheets 'filtered.csv' @('番号,2') -Numbers ([int[]]@(1,2000))
Add-EraDuelSheet $sheets 'invalid.csv' @('番号,abc') -WarningAction SilentlyContinue -WarningVariable malformed
if ($sheets.Count -ne 2 -or $sheets[1].name -cne 'Full Name' -or $malformed.Count -ne 1) {
    throw 'Unexpected name fallback, filtered sheet or invalid identity.'
}
try {
    Add-EraDuelSheet $sheets 'duplicate.csv' @('番号,1')
    throw 'Accepted duplicate identity.'
} catch {
    if ($_.Exception.Message -notlike 'duplicate.csv:1 Duplicate ERA character 1.*') { throw }
}
if ((Read-EraDuelSheets '').Count) { throw 'Missing source must return an empty index.' }
Write-Output 'ERA CSV parsing checks passed.'

if ($CsvRoot) {
    $roster = Join-Path $PSScriptRoot '../../Data/FactionDefs/Others_nsfw/EraDuel'
    $ids = @(foreach ($file in Get-ChildItem -LiteralPath $roster -File) {
        if ($file.Name -match '^era_duel_([0-9]+)\.json$') { [int]$Matches[1] }
    })
    $index = Read-EraDuelSheets -CsvRoot $CsvRoot -Numbers $ids
    if (!$index.Count) { throw "No ERA character sheets found under $CsvRoot." }
    $missing = @($ids | Where-Object { !$index.ContainsKey($_) })
    foreach ($id in $missing) {
        Write-Warning "No ERA CSV sheet for character $id (uses racial template defaults)."
    }
    if ($index[2000].name -cne 'レイ' -or $index[2000].talent['121'] -ne 0 -or
        $index[2000].talent['11'] -ne -1) { throw 'Unexpected Raye source data.' }
    Write-Output "Matched $($index.Count)/$($ids.Count) generated characters ($($missing.Count) without ERA CSV sheet)."
}
