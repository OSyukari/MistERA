#Requires -Version 7.2
# Compare against the original scan, including custom paths outside the fast paths.
param([switch]$Installed)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot/../EraDuelImages.ps1"
if (!(Test-EraDefinitionRecovery 1820 'era_duel_1820' $false $true $false)) {
    throw 'An explicit card assignment blocked generation of its missing numbered definition.'
}
foreach ($id in 'Campaign1_Char_Ako', 'era_duel_1821', 'ERA_DUEL_1820') {
    if (Test-EraDefinitionRecovery 1820 $id $false $true $false) { throw "Would replace assignment $id" }
}
if ((Test-EraDefinitionRecovery 1820 'era_duel_1820' $true $true $false) -or
    (Test-EraDefinitionRecovery 1820 'era_duel_1820' $false $false $false) -or
    (Test-EraDefinitionRecovery 1820 'era_duel_1820' $false $true $true)) {
    throw 'Recovery must require a missing file, eligible art and normal generation.'
}
Write-Output 'Missing numbered definition recovery checks passed.'
function Find-ByScan([string]$entry) {
    if (!$entry) { return $null }
    if ($keys.Contains($entry)) { return $entry }
    $result = [Collections.Generic.List[string]]::new()
    foreach ($key in $keys) { if ($key.Contains($entry.TrimEnd('/') + '/')) { $result.Add($key) } }
    if (!$result.Count) {
        try { $pattern = [regex]::new("^(?:$entry)$", 'IgnoreCase, CultureInvariant') } catch { return $null }
        foreach ($key in $keys) { if ($pattern.IsMatch($key)) { $result.Add($key) } }
    }
    if (!$result.Count) { return $null }
    $result.Sort([StringComparer]::OrdinalIgnoreCase)
    return $result[0]
}

$keys = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($key in 'Cards/111.jpg','Cards/11.png','EraCards/12_2.webp','EraCards/1.jpg','eraocg_12_portrait/12_body_2.webp',
    'eraocg_12_portrait/12_body_1.png','eraocg_12_portrait/12_nude_aroused_3.jpg','custom/ABC/02.png','ABC/01.jpg','A/x.jpg') {
    [void]$keys.Add($key)
}
$imageIndex = New-EraImageIndex $keys
foreach ($ref in 'Cards/(11|111)[.](webp|png|jpg)','Cards/(1)[.](webp|png|jpg)','EraCards/(1|12)(_[0-9]+)?[.](webp|png|jpg)',
    'eraocg_12_portrait/12_body_[0-9]+[.](webp|png|jpg)','eraocg_12_portrait/12_(body|nude)(_aroused)?_[0-9]+[.](webp|png|jpg|jpeg)',
    'eraocg_12_portrait/12_nude_aroused_[0-9]+[.](webp|png|jpg)','eraocg_14_portrait/14_body_[0-9]+[.](webp|png|jpg)',
    'ABC','abc','BC/','custom/ABC','CARDS/11.PNG','Cards/11[.]png|A/x[.]jpg','[','no-match','') {
    $expected = Find-ByScan $ref
    $actual = Resolve-FirstImageRef $ref
    $count = $imageIndex.cache.Count
    if ($expected -cne $actual -or (Test-ImageRef $ref) -ne ($null -ne $expected) -or $imageIndex.cache.Count -ne $count) {
        throw "Lookup mismatch for $ref. Expected '$expected', got '$actual'"
    }
}
if (!$imageIndex.cache.ContainsKey('no-match') -or !$imageIndex.cache.ContainsKey('ABC')) { throw 'Cache missed a result' }
function Assert-VariantImages([string]$entry, [string[]]$expected) {
    $actual = @(Find-EraImage $imageIndex $entry -ExpandVariant)
    if ($actual.Count -ne $expected.Count -or ($actual -join ',') -cne ($expected -join ',')) {
        throw "Variant mismatch for $entry. Expected '$expected', got '$actual'"
    }
}
Assert-VariantImages 'eraocg_12_portrait/12_body_[0-9]+[.](webp|png|jpg)' @(
    'eraocg_12_portrait/12_body_1.png','eraocg_12_portrait/12_body_2.webp')
Assert-VariantImages 'eraocg_12_portrait/12_nude_[0-9]+[.](webp|png|jpg)' @()
Assert-VariantImages 'EraCards/(12|1|12)(_[0-9]+)?[.](webp|png|jpg)' @('EraCards/1.jpg','EraCards/12_2.webp')
Assert-VariantImages 'Cards/(11)[.](webp|png|jpg)' @('Cards/11.png')
foreach ($literal in 'ABC','A/x.jpg','custom/ABC/.*[.]png') { Assert-VariantImages $literal @($literal) }
Write-Output 'Image index and cache checks passed.'
if ($Installed) {
    # Preview real data, then simulate pending template and portrait changes in memory.
    $lines = . "$PSScriptRoot/../Generate-EraDuelCharacters.ps1" -RefreshTemplates -EditorOutput -WhatIf
    if ($lines -notcontains 'MISTERA_CHANGED=0') { throw 'Missing preview result marker' }
    # Exercise a new character after all card catalogs have been scanned.
    $fallback = Get-Content (Join-Path $eraDuel 'era_duel_human_Female.json') -Raw | ConvertFrom-Json -AsHashtable
    $fresh = New-Definition 2000 $null $fallback
    $body = $fresh.Portrait.portraitPriorityList[-1]
    if ($body.Variants[0].PortraitVariantData -isnot [array] -or
        $body.Variants[0].PortraitVariantData[0] -cne 'eraocg_2000_portrait/2000_body_1.webp' -or
        $body.portrait_path -cne $body.Variants[0].PortraitVariantData[0]) {
        throw 'Generated ordinary portrait lost its explicit variant list or fixed still'
    }
    $baseline[$fresh.baseID] = $baseline[$fallback.baseID]
    Update-EraCharacterTemplate $fresh 2000 $characterCards[2000].Card $sheets[2000]
    if ('trait_SelfEsteem_high' -notin $fresh.Template.traits -or $fresh.Template.initialInventory.Count -ne 6) {
        throw 'New character lost generated traits or clothing after card scan'
    }
    $path = Join-Path $eraDuel 'era_duel_2000.json'
    $fixture = [IO.File]::ReadAllText($path) | ConvertFrom-Json -AsHashtable
    $fixture.Template.Height = 175
    $fixture.Template['customField'] = 'kept'
    $changes[$path] = Format-Definition $fixture
    $portrait = @{globalHandlerIcon='fixture.png'}
    $combined = Get-RefreshedDefinition $path $portrait | ConvertFrom-Json -AsHashtable
    if ($combined.Template.Height -ne 175 -or $combined.Template.customField -ne 'kept' -or
        $combined.Portrait.globalHandlerIcon -ne 'fixture.png') { throw 'Overlapping refresh dropped a change' }
    Write-Output 'Combined template and portrait refresh passed.'
}
