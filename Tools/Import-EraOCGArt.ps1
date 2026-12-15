#Requires -Version 7.0
<#
.SYNOPSIS
Build the standalone EraOCGArt mod from locally supplied eraOCG2 card images.
.DESCRIPTION
Imports ERAOCG card art from <Source>/resources/DUEL (or directly from <Source>)
for all cards defined under Data/Cards/ERAOCG_nsfw/*.json into Mods/EraOCGArt.
Run with -WhatIf to preview counts before importing. Existing images are kept.
.PARAMETER Source
Path to an eraOCG2 installation root (containing resources/DUEL) or directly to a DUEL image folder.
Defaults to $env:ERAOCG_HOME or D:\Era Repository\[本体]eraOCG2.
.PARAMETER GameRoot
MistERA folder containing Data/Cards and Mods. Defaults to the parent of Tools.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$Source = $(if (![string]::IsNullOrWhiteSpace($env:ERAOCG_HOME)) { $env:ERAOCG_HOME } else { 'D:\Era Repository\[本体]eraOCG2' }),
    [string]$GameRoot = (Split-Path -Parent $PSScriptRoot)
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Source) -or ![IO.Directory]::Exists($Source)) {
    throw "Set ERAOCG_HOME or pass -Source with a valid path to eraOCG2 or its resources/DUEL folder. Checked: $Source"
}
$sourceRoot = (Resolve-Path -LiteralPath $Source).ProviderPath
$art = $sourceRoot
if ([IO.Directory]::Exists((Join-Path $art 'resources/DUEL'))) {
    $art = Join-Path $art 'resources/DUEL'
}
if (![IO.Directory]::Exists($art)) { throw "Expected a folder at $art" }

$root = (Resolve-Path -LiteralPath $GameRoot).ProviderPath
$definitions = Join-Path $root 'Data/Cards/ERAOCG_nsfw'
if (![IO.Directory]::Exists($definitions)) { throw "Missing ERAOCG card definitions at $definitions" }

$ids = [Collections.Generic.SortedSet[int]]::new()
foreach ($file in Get-ChildItem -LiteralPath $definitions -File -Filter '*.json') {
    $catalog = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json -AsHashtable
    if (!$catalog.ContainsKey('Cards') -or !$catalog.Cards.ContainsKey('modules')) { continue }
    foreach ($module in $catalog.Cards.modules.Values) {
        foreach ($card in $module.data) {
            $id = [int]$card.id
            if ($id -le 0 -or !$ids.Add($id)) { throw "Invalid or duplicate card ID $id in $file" }
        }
    }
}
if ($ids.Count -eq 0) { throw "No ERAOCG card definitions in $definitions" }

$mods = Join-Path $root 'Mods'
$mod = Join-Path $mods 'EraOCGArt'
$packs = Join-Path $mod 'Assetpacks'
$cards = Join-Path $packs 'Cards'
$about = Join-Path $mod 'About'
$manifest = Join-Path $about 'About.json'
$modId = 'mist.duel.eraocg.art'

foreach ($path in @($mods, $mod, $about, $manifest, $packs, $cards)) {
    if ((Test-Path -LiteralPath $path) -and
        ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Refusing to write through a linked path at $path"
    }
}
if ([IO.File]::Exists($manifest)) {
    $metadata = [IO.File]::ReadAllText($manifest) | ConvertFrom-Json -AsHashtable
    if ($metadata.ModID -cne $modId) { throw "Another mod already uses $mod" }
} elseif ([IO.Directory]::Exists($mod) -and (Get-ChildItem -LiteralPath $mod -Force)) {
    throw "Existing folder $mod has no About/About.json. Check its contents before importing."
}

$exts = @('png', 'jpg', 'webp')
$toCopy = [Collections.Generic.List[hashtable]]::new()
$existing = 0
$missing = 0

foreach ($id in $ids) {
    $already = $false
    foreach ($ext in $exts) {
        if ([IO.File]::Exists((Join-Path $cards "$id.$ext"))) { $already = $true; break }
    }
    if ($already) {
        $existing++
        continue
    }
    $picked = $null
    $pickedExt = $null
    foreach ($stem in @("${id}_DUEL", "$id")) {
        foreach ($ext in $exts) {
            $candidate = [IO.FileInfo]::new((Join-Path $art "$stem.$ext"))
            if ($candidate.Exists -and $candidate.Length -gt 0 -and !($candidate.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                $picked = $candidate
                $pickedExt = $ext
                break
            }
        }
        if ($null -ne $picked) { break }
    }
    if ($null -ne $picked) {
        $toCopy.Add(@{ Src = $picked.FullName; Dst = (Join-Path $cards "$id.$pickedExt") })
    } else {
        $missing++
    }
}

Write-Output "ERAOCG catalog cards: $($ids.Count)"
Write-Output "Existing in Mods/EraOCGArt: $existing"
Write-Output "Ready to import: $($toCopy.Count)"
Write-Output "Missing art in source: $missing"

if ($toCopy.Count -eq 0 -and [IO.File]::Exists($manifest)) {
    Write-Output "Mods/EraOCGArt is already up to date."
    return
}

if ($PSCmdlet.ShouldProcess($mod, "Create/update EraOCGArt mod and import $($toCopy.Count) images")) {
    [IO.Directory]::CreateDirectory($cards) | Out-Null
    [IO.Directory]::CreateDirectory($about) | Out-Null

    if (![IO.File]::Exists($manifest)) {
        $aboutObj = [ordered]@{
            ModID = $modId
            version = '1.0'
            name = 'mod_eraocg_art_name'
            description = 'mod_eraocg_art_desc'
            Dictionary = [ordered]@{
                Entries = [ordered]@{
                    'zh-cn' = [ordered]@{
                        mod_eraocg_art_name = 'ERAOCG 卡图'
                        mod_eraocg_art_desc = '为 ERAOCG 决斗卡牌提供独立导入的本地卡图资源。'
                    }
                    'en-us' = [ordered]@{
                        mod_eraocg_art_name = 'ERAOCG Card Art'
                        mod_eraocg_art_desc = 'Standalone locally imported card artwork for ERAOCG duel cards.'
                    }
                }
            }
        }
        $json = $aboutObj | ConvertTo-Json -Depth 6
        [IO.File]::WriteAllText($manifest, $json, [Text.UTF8Encoding]::new($false))
    }

    $copied = 0
    foreach ($item in $toCopy) {
        [IO.File]::Copy($item.Src, $item.Dst, $false)
        $copied++
    }
    Write-Output "Imported $copied ERAOCG card images into $cards"
}
