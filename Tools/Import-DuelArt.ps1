#Requires -Version 7.0
<#
.SYNOPSIS
Build the optional DuelArt mod from locally supplied card images.
.DESCRIPTION
Imports numbered card art (including alternate prints), MDPro3 animated art
(Video/Art/<print>.mp4), type frames and a card back for the supported catalog.
Local MDPro3 UnityFS textures use Python 3 with Pillow. Loose files work independently.
Run with -WhatIf to see the counts before importing. Existing images are kept.
.PARAMETER Source
An exported image folder or an installation containing Picture/Art.
.PARAMETER GameRoot
MistERA folder containing Data/Cards and Mods. Defaults to the parent of Tools.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$Source = $env:MDPRO3_HOME,
    [string]$GameRoot = (Split-Path -Parent $PSScriptRoot)
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Source)) {
    throw 'Set MDPRO3_HOME or pass -Source with the path to local card images.'
}
$sourceRoot = (Resolve-Path -LiteralPath $Source).ProviderPath
$art = $sourceRoot
if ([IO.Directory]::Exists((Join-Path $art 'Picture/Art'))) {
    $art = Join-Path $art 'Picture/Art'
}
if (![IO.Directory]::Exists($art)) { throw "Expected a folder at $art" }
$root = (Resolve-Path -LiteralPath $GameRoot).ProviderPath
$definitionDirs = @(
    (Join-Path $root 'Data/Cards'),
    (Join-Path $root 'Mods/OcgScripts/Cards'),
    (Join-Path $root 'Mods/OcgScriptsEra/Cards')
) | Where-Object { [IO.Directory]::Exists($_) }
$ids = [Collections.Generic.SortedSet[int]]::new()
# Alternate prints are separate artwork files for the same card definition.
$prints = [Collections.Generic.SortedSet[int]]::new()
foreach ($definitions in $definitionDirs) {
    foreach ($file in Get-ChildItem -LiteralPath $definitions -Recurse -File -Filter '*.json') {
        if ($file.Directory.Name -ieq 'Localization') { continue }
        $catalog = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json -AsHashtable
        if (!$catalog.ContainsKey('Cards') -or !$catalog.Cards.ContainsKey('modules')) { continue }
        foreach ($module in $catalog.Cards.modules.Values) {
            foreach ($card in $module.data) {
                $id = [int]$card.id
                if ($id -le 0 -or !$ids.Add($id)) { throw "Invalid or duplicate card ID $id in $file" }
                [void]$prints.Add($id)
                if ($card.ContainsKey('alternateArt') -and $null -ne $card.alternateArt) {
                    foreach ($print in $card.alternateArt) { if ([int]$print -gt 0) { [void]$prints.Add([int]$print) } }
                }
            }
        }
    }
}
if ($ids.Count -eq 0) { throw "No card definitions found under Data/Cards or Mods/OcgScripts*/Cards" }

$mods = Join-Path $root 'Mods'
$mod = Join-Path $mods 'DuelArt'
$packs = Join-Path $mod 'Assetpacks'
$cards = Join-Path $packs 'Cards'
$frames = Join-Path $cards 'Frames'
$about = Join-Path $mod 'About'
$manifest = Join-Path $about 'About.json'
$modId = 'mist.duel.art'
foreach ($path in @($mods, $mod, $about, $manifest, $packs, $cards, $frames)) {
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

# MDPro3 lists every artwork of a card in cards.cdb. The game reads the result from Cards/prints.json,
# so alternate artwork that the catalog does not name is still offered.
$printMap = [ordered]@{}
$cdb = Get-ChildItem -LiteralPath (Join-Path $sourceRoot 'Data/locales') -Recurse -File -Filter 'cards.cdb' -ErrorAction SilentlyContinue |
    Sort-Object Length -Descending | Select-Object -First 1
$printHelper = Join-Path $PSScriptRoot 'Read-DuelPrints.py'
$python = Get-Command python -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if ($cdb -and $python -and [IO.File]::Exists($printHelper)) {
    $lines = @(($ids | ForEach-Object { "$_" }) | & $python.Source -B $printHelper $cdb.FullName)
    if ($LASTEXITCODE -ne 0) {
        Write-Warning 'Could not read alternate artwork from cards.cdb. Only the catalog prints are imported.'
    } else {
        foreach ($line in $lines) {
            $parts = $line.Split(':')
            $group = @($parts[1].Split(',') | ForEach-Object { [int]$_ })
            $printMap["$($parts[0])"] = $group
            foreach ($print in $group) { [void]$prints.Add($print) }
        }
    }
} elseif ($cdb) {
    Write-Warning 'For alternate artwork from cards.cdb, use Python 3 and keep Read-DuelPrints.py beside this importer.'
}

$files = [Collections.Generic.List[IO.FileInfo]]::new()
$existing = 0
foreach ($id in $prints) {
    if ([IO.File]::Exists((Join-Path $cards "$id.jpg")) -or [IO.File]::Exists((Join-Path $cards "$id.png"))) {
        $existing++
        continue
    }
    foreach ($ext in @('jpg', 'png')) {
        $file = [IO.FileInfo]::new((Join-Path $art "$id.$ext"))
        if ($file.Exists -and $file.Length -gt 0 -and !($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            $files.Add($file)
            break
        }
    }
}

# MDPro3 keeps animated illustrations as Video/Art/<print>.mp4 beside Picture/Art.
$videoSource = Join-Path $sourceRoot 'Video/Art'
$videos = [Collections.Generic.List[IO.FileInfo]]::new()
$existingVideos = 0
if ([IO.Directory]::Exists($videoSource)) {
    foreach ($id in $prints) {
        if ([IO.File]::Exists((Join-Path $cards "$id.mp4"))) {
            $existingVideos++
            continue
        }
        $file = [IO.FileInfo]::new((Join-Path $videoSource "$id.mp4"))
        if ($file.Exists -and $file.Length -gt 0 -and !($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            $videos.Add($file)
        }
    }
}

# Loose frames take precedence over the local game's default texture bundle.
# MDPro3 Picture/OverFrame is per-card custom art, not a generic type frame.
$frameNames = [ordered]@{
    Normal = 'card_frame00'
    Effect = 'card_frame01'
    Ritual = 'card_frame02'
    Fusion = 'card_frame03'
    Spell = 'card_frame07'
    Trap = 'card_frame08'
    Token = 'card_frame09'
    Synchro = 'card_frame10'
    Xyz = 'card_frame12'
    Pendulum = 'card_frame14'
    Link = 'card_frame18'
    Back = 'DefaultProtector'
}
$loose = @{}
$requests = [Collections.Generic.List[string]]::new()
$existingFrames = 0
$frameSources = @((Join-Path $sourceRoot 'Frames'), (Join-Path $sourceRoot 'Picture/Frames'), $sourceRoot)
$exts = @('png', 'jpg', 'webp')
:frame foreach ($key in $frameNames.Keys) {
    foreach ($ext in $exts) {
        if ([IO.File]::Exists((Join-Path $frames "$key.$ext"))) {
            $existingFrames++
            continue frame
        }
    }
    foreach ($folder in $frameSources) {
        foreach ($stem in @($key, $frameNames[$key])) {
            foreach ($ext in $exts) {
                $file = [IO.FileInfo]::new((Join-Path $folder "$stem.$ext"))
                if ($file.Exists -and $file.Length -gt 0 -and !($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    $loose["$key.$ext"] = $file.FullName
                    continue frame
                }
            }
        }
    }
    $requests.Add("$($frameNames[$key])=$key")
}

$bundle = [IO.FileInfo]::new((Join-Path $sourceRoot 'MDPro3_Data/StandaloneWindows64/MDPro3/texture_assets_all.bundle'))
$helper = Join-Path $PSScriptRoot 'Read-DuelFrames.py'
$available = @()
if ($requests.Count -and $bundle.Exists -and !($bundle.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    $python = Get-Command python -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($python -and [IO.File]::Exists($helper)) {
        $parameters = @('-B', $helper, $bundle.FullName) + $requests.ToArray()
        $available = @(& $python.Source @parameters)
        if ($LASTEXITCODE -ne 0) {
            $available = @()
            Write-Warning 'Bundle preview failed. Check the MDPro3 version and Python Pillow installation, or supply loose frames.'
        } elseif (!$available.Count) {
            Write-Warning 'No supported frames found in this texture bundle. Supply loose frames to import them.'
        }
    } else {
        Write-Warning 'For bundled frames, use Python 3 with Pillow and keep Read-DuelFrames.py beside this importer.'
    }
}

$missing = $prints.Count - $existing - $files.Count
Write-Host "Catalog $($ids.Count) cards, $($prints.Count) prints | Available to import $($files.Count) | Already installed $existing | Missing $missing"
Write-Host "Animated art | Available to import $($videos.Count) | Already installed $existingVideos"
$frameCount = $loose.Count + $available.Count
Write-Host "Frames and back | Loose $($loose.Count) | Bundled $($available.Count) | Already installed $existingFrames | Missing $($requests.Count - $available.Count)"
# The print list is generated, so a newer cards.cdb replaces it.
$printList = Join-Path $cards 'prints.json'
$printJson = if ($printMap.Count) { $printMap | ConvertTo-Json -Depth 3 -Compress } else { $null }
$printChanged = $null -ne $printJson -and (![IO.File]::Exists($printList) -or [IO.File]::ReadAllText($printList) -cne $printJson)
Write-Host "Alternate artwork | Cards with several prints $($printMap.Count) | Print list $(if ($printChanged) { 'to update' } else { 'up to date' })"
if ($files.Count -eq 0 -and $videos.Count -eq 0 -and $frameCount -eq 0 -and !$printChanged) {
    if ($existing -eq 0 -and $existingFrames -eq 0) { Write-Warning "No matching art or frames in $sourceRoot" }
    return
}
if (!$PSCmdlet.ShouldProcess($mod, "Import $($files.Count) card images, $($videos.Count) animated images and $frameCount frame/back images from $sourceRoot")) { return }

if (![IO.File]::Exists($manifest)) {
    $metadata = [ordered]@{
        ModID = $modId
        version = '1.0'
        name = 'mod_duel_art_name'
        description = 'mod_duel_art_desc'
        Dictionary = @{ Entries = @{
            'zh-cn' = @{
                mod_duel_art_name = '决斗卡图'
                mod_duel_art_desc = '为决斗和卡组编辑器提供本地导入的卡图。'
            }
            'en-us' = @{
                mod_duel_art_name = 'Duel Card Art'
                mod_duel_art_desc = 'Locally imported card art for duels and the deck editor.'
            }
        }}
    }
    [void][IO.Directory]::CreateDirectory($about)
    $writer = [IO.StreamWriter]::new([IO.File]::Open($manifest, [IO.FileMode]::CreateNew))
    try { $writer.WriteLine(($metadata | ConvertTo-Json -Depth 6)) }
    finally { $writer.Dispose() }
}
[void][IO.Directory]::CreateDirectory($cards)
foreach ($file in $files) {
    [IO.File]::Copy($file.FullName, (Join-Path $cards $file.Name), $false)
}
Write-Host "Imported $($files.Count) images into $cards"
foreach ($file in $videos) {
    [IO.File]::Copy($file.FullName, (Join-Path $cards $file.Name), $false)
}
if ($videos.Count) { Write-Host "Imported $($videos.Count) animated images into $cards" }
if ($printChanged) {
    [IO.File]::WriteAllText($printList, $printJson, [Text.UTF8Encoding]::new($false))
    Write-Host "Wrote alternate artwork for $($printMap.Count) cards to $printList"
}
if ($frameCount -gt 0) {
    [void][IO.Directory]::CreateDirectory($frames)
    foreach ($name in $loose.Keys) {
        [IO.File]::Copy($loose[$name], (Join-Path $frames $name), $false)
    }
    if ($available.Count) {
        $imported = @(& $python.Source @parameters --output $frames)
        if ($LASTEXITCODE -ne 0 -or $imported.Count -ne $available.Count) {
            throw 'Bundle frame import was incomplete. Existing art has been retained.'
        }
    }
    Write-Host "Imported $frameCount frames and backs into $frames"
}
