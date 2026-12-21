#Requires -Version 7.2
# Read-only checks. Supply -Source to also exercise the Japanese installation.
param([string]$Source)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$reader = Join-Path $PSScriptRoot '../EraDuelLinks.ps1'
. $reader

function Assert-EraLinkValues {
    param([hashtable]$Index, [int]$Id, [int[]]$Expected)
    if ($Index[$Id] -isnot [int[]] -or ($Index[$Id] -join ',') -ne ($Expected -join ',')) {
        throw "CARD_$Id expected [$Expected], received [$($Index[$Id])]."
    }
}

$empty = Get-EraDuelLinkIndex
if ($empty -isnot [hashtable] -or $empty.Count) { throw 'No source must return one empty hashtable.' }
if ((Get-EraDuelLinkIndex -Source $reader).Count) { throw 'A file is not an installation.' }
if ((& pwsh -NoProfile -File $reader -Json) -ne '{}' -or $LASTEXITCODE) { throw 'Empty CLI result must be {}.' }

$fixture = @'
; @CARD_500
@CARD_41(参照先)
    CASE "連動ID" ; inline
        RESULT:10 = 99
        RESULT:2 = 33
        ; RESULT:1 = 88
        RESULT:1 = 22
        RETURN 11 ； full-width comment
    CASE "other"
        RETURN 77
ENDSELECT
@CARDNAME_42
CASE "連動ID"
RETURN 40
@CARD_43
CASE "連動ID"
; RETURN 4
RETURN 43
@card_44
case "連動ID"
return 444
[SKIPSTART]
@CARD_45
CASE "連動ID"
RETURN 42
[SKIPEND]
'@
$tier = @{}
Add-EraDuelLinkScript -Index $tier -Text $fixture -Path '[fixture]'
Add-EraDuelLinkScript -Index $tier -Text $fixture -Path '[duplicate]'
Assert-EraLinkValues $tier 41 @(11,22,33,99)
Assert-EraLinkValues $tier 43 @(43)
Assert-EraLinkValues $tier 44 @(444)
if ($tier.Count -ne 3) { throw 'Read an unrelated, commented or disabled definition.' }

foreach ($expression in 'RETURN 19 + RAND:3', 'RETURN 0', 'RETURN RESULT', 'RETURN 2147483648',
        "SIF X`nRETURN 17", "IF X`nRETURN 18`nENDIF", "RESULT:1 = 2`nRESULT:1 = 3`nRETURN 4",
        "RESULT:1 = 1", "RETURN 17`nRETURN 18", '; RETURN 17') {
    $body = '@CARD_81(参照先)', 'CASE "連動ID"', $expression, 'ENDSELECT'
    $invalid = @{}
    Add-EraDuelLinkScript -Index $invalid -Text ($body -join [Environment]::NewLine) -Path '[invalid]'
    if ($invalid[81]) { throw "Accepted invalid or conditional expression $expression." }
}

$original = [Console]::Error
$diagnostics = [IO.StringWriter]::new()
try {
    [Console]::SetError($diagnostics)
    Add-EraDuelLinkScript -Index $tier -Text ($fixture.Replace('RETURN 11', 'RETURN 12')) -Path '[conflict]'
    Add-EraDuelLinkScript -Index $tier -Text $fixture -Path '[later duplicate]'
    if ($tier[41] -or !$diagnostics.ToString().Contains('CARD_41')) { throw 'Conflict must be reported and remain excluded.' }
} finally {
    [Console]::SetError($original)
    $diagnostics.Dispose()
}

if ($Source) {
    $links = Get-EraDuelLinkIndex -Source $Source
    Assert-EraLinkValues $links 39960 @(1815)
    Assert-EraLinkValues $links 59775 @(1880,1884)
    Assert-EraLinkValues $links 159773 @(1880,1881,1888)
    Assert-EraLinkValues $links 59776 @(1882,1888)
    foreach ($id in 51843,59530,59532,59574,3000903) {
        if ($links.ContainsKey($id)) { throw "Expected dynamic or disabled CARD_$id to be omitted." }
    }
    $raw = & pwsh -NoProfile -File $reader -Source $Source -Json
    if ($LASTEXITCODE -or $raw -isnot [string]) { throw 'Expected a single JSON line on stdout.' }
    $json = ConvertFrom-Json -InputObject $raw -AsHashtable
    if ($json.Count -ne $links.Count) { throw 'JSON key count differs from the hashtable.' }
    foreach ($id in $links.Keys) {
        $value = $json[[string]$id]
        if ($id -isnot [int] -or $links[$id] -isnot [int[]] -or $value -isnot [array] -or
            ($value -join ',') -ne ($links[$id] -join ',')) { throw "JSON mismatch on CARD_$id." }
    }
    Write-Output "Verified $($links.Count) static ERA links."
}
Write-Output 'ERA duel link reader checks passed.'
