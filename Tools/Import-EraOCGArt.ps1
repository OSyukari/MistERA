#Requires -Version 7.0
<#
.SYNOPSIS
Build the standalone EraOCGArt mod from locally supplied eraOCG2 images.
.DESCRIPTION
Art only, and independent of the game's card data: imports everything in the eraOCG2 source once. A rerun is only needed
when the source gains art or the import rules change; new cards need none (the game finds an OCG card's ERA art through its
eraocgId). Writes nothing outside Mods/EraOCGArt. Character definitions are made by the editor tool Generate-EraDuelCharacters.ps1.

Card art: every <number>_DUEL image in <Source>/resources/DUEL (or directly in <Source>) goes to
Mods/EraOCGArt/Assetpacks/EraCards/<number>.
eraOCG names card art <number>_DUEL. Every other <number>_DUEL... file, such as
<number>_DUEL_2 or "<number>_DUEL (1)", is an alternate. The game reads them as
EraCards/<id> followed by EraCards/<id>_1, <id>_2 and so on, in natural name order.
Images from an earlier import in Assetpacks/Cards move to EraCards, so ERA art no
longer shares a folder with the OCG art in other mods.

Character art: every eraOCG character's assets go to Assetpacks/eraocg_<n>, placed by the rules in
Templates/EraOCGArtRules.json (-RulesPath). Files no rule covers are kept under the rules' unhandledTo folder and listed as
UNHANDLED. An installed file from an earlier layout moves to its new place instead of being copied again; installed files
no rule produces are listed, never deleted.

Run with -WhatIf to preview counts before importing. Existing images are kept.
.PARAMETER Source
Path to an eraOCG2 installation root (containing resources/DUEL) or directly to a DUEL image folder.
Defaults to $env:ERAOCG_HOME or D:\Era Repository\[本体]eraOCG2.
.PARAMETER GameRoot
MistERA folder containing Mods. Defaults to the parent of Tools.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$Source = $(if (![string]::IsNullOrWhiteSpace($env:ERAOCG_HOME)) { $env:ERAOCG_HOME } else { 'D:\Era Repository\[本体]eraOCG2' }),
    [string]$GameRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$RulesPath = (Join-Path $PSScriptRoot 'Templates/EraOCGArtRules.json')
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

if (![IO.File]::Exists($RulesPath)) { throw "Missing import rules $RulesPath" }
$importRules = [IO.File]::ReadAllText($RulesPath) | ConvertFrom-Json -AsHashtable
# eraOCG numbers that are the same character (rules "aliases"): number -> character number, and character -> its numbers.
$aliasOf = @{}
$numbersOf = @{}
if ($importRules.ContainsKey('aliases')) { foreach ($pair in $importRules.aliases.GetEnumerator()) { $aliasOf[[int]$pair.Key] = [int]$pair.Value } }
function Get-Character([int]$number) { if ($aliasOf.ContainsKey($number)) { return $aliasOf[$number] } else { return $number } }
function Get-SourceNumbers([int]$character) {
    $list = [Collections.Generic.List[int]]::new(); $list.Add($character)
    foreach ($pair in $aliasOf.GetEnumerator()) { if ($pair.Value -eq $character) { $list.Add($pair.Key) } }
    return , $list
}

$mods = Join-Path $root 'Mods'
$mod = Join-Path $mods 'EraOCGArt'
$packs = Join-Path $mod 'Assetpacks'
$legacy = Join-Path $packs 'Cards'
$cards = Join-Path $packs 'EraCards'
$about = Join-Path $mod 'About'
$manifest = Join-Path $about 'About.json'
$modId = 'mist.duel.eraocg.art'

foreach ($path in @($mods, $mod, $about, $manifest, $packs, $legacy, $cards)) {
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

function Test-Installed([string]$stem) {
    foreach ($ext in $exts) {
        if ([IO.File]::Exists((Join-Path $cards "$stem.$ext"))) { return $true }
    }
    return $false
}

# Natural order: "_DUEL (2)" before "_DUEL (10)".
function Get-SortKey([string]$suffix) {
    return [regex]::Replace($suffix.ToLowerInvariant(), '\d+', { param($m) $m.Value.PadLeft(10, '0') })
}

# Group source images by eraOCG number. "<n>_DUEL" is the main art. A bare "<n>" is used
# only when there is no "<n>_DUEL".
$pattern = [regex]::new('^(?<id>\d+)(?<suffix>_DUEL.*)?\.(?<ext>png|jpg|webp)$', 'IgnoreCase')
$duelArt = @{}
foreach ($file in [IO.DirectoryInfo]::new($art).EnumerateFiles()) {
    if ($file.Length -le 0 -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { continue }
    $match = $pattern.Match($file.Name)
    if (!$match.Success) { continue }
    $id = [int]$match.Groups['id'].Value
    if (!$duelArt.ContainsKey($id)) { $duelArt[$id] = [Collections.Generic.List[object]]::new() }
    $duelArt[$id].Add([pscustomobject]@{
        File = $file
        Suffix = $match.Groups['suffix'].Value
        Ext = $match.Groups['ext'].Value.ToLowerInvariant()
    })
}

$toCopy = [Collections.Generic.List[hashtable]]::new()
$toMove = [Collections.Generic.List[hashtable]]::new()
$existing = 0
$variants = 0

function Test-Moving([int]$cardId) {
    return [bool]($toMove | Where-Object { $_.Dst -like (Join-Path $cards "$cardId.*") })
}

foreach ($id in $duelArt.Keys) {
    # A previous import stored only the main art in the shared Cards folder.
    if (!(Test-Installed "$id")) {
        foreach ($ext in $exts) {
            $old = [IO.FileInfo]::new((Join-Path $legacy "$id.$ext"))
            if ($old.Exists -and !($old.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                $toMove.Add(@{ Src = $old.FullName; Dst = (Join-Path $cards "$id.$ext") })
                break
            }
        }
    }
}

# Each number's DUEL images in card order: main art first, then alternates. eraOCG2 ships byte-identical copies
# (1880_DUEL, "1880_DUEL (1)"...); only the first of identical files is kept, so no card shows the same art twice.
$duelOrdered = @{}
$duplicates = 0
foreach ($number in $duelArt.Keys) {
    $list = $duelArt[$number]
    $main = $list | Where-Object { $_.Suffix -ieq '_DUEL' } | Select-Object -First 1
    if ($null -eq $main) { $main = $list | Where-Object { $_.Suffix -eq '' } | Select-Object -First 1 }
    $others = @($list | Where-Object { $_ -ne $main } | Sort-Object { Get-SortKey $_.Suffix }, { $_.File.Name })
    $ordered = @()
    if ($null -ne $main) { $ordered += $main }
    $ordered += $others
    if ($ordered.Count -gt 1) {
        $seen = [Collections.Generic.HashSet[string]]::new()
        $ordered = @($ordered | Where-Object { $seen.Add((Get-FileHash -LiteralPath $_.File.FullName -Algorithm SHA256).Hash) })
        $duplicates += $list.Count - $ordered.Count
    }
    $duelOrdered[$number] = $ordered
}

# Every eraOCG number's art goes to EraCards/<number>. ERA cards use it by ID, other cards through their eraocgId.
foreach ($number in $duelOrdered.Keys) {
    $ordered = $duelOrdered[$number]
    for ($n = 0; $n -lt $ordered.Count; $n++) {
        $item = $ordered[$n]
        $stem = if ($n -eq 0) { "$number" } else { "${number}_$n" }
        if ($n -gt 0) { $variants++ }
        if ((Test-Installed $stem) -or ($n -eq 0 -and (Test-Moving $number))) {
            $existing++
            continue
        }
        $toCopy.Add(@{ Src = $item.File.FullName; Dst = (Join-Path $cards "$stem.$($item.Ext)") })
    }
}

Write-Output "eraOCG numbers with card art: $($duelOrdered.Count) (alternate images: $variants, identical source copies skipped: $duplicates)"
Write-Output "Already in Mods/EraOCGArt/Assetpacks/EraCards: $existing"
Write-Output "Moving from the old Assetpacks/Cards folder: $($toMove.Count)"
Write-Output "Ready to import: $($toCopy.Count)"

# ---- Character art ----
# Destinations come from Templates/EraOCGArtRules.json (see its _doc).
$resources = if ([IO.Directory]::Exists((Join-Path $sourceRoot 'resources'))) { Join-Path $sourceRoot 'resources' } else { Split-Path -Parent $art }
$defaultFrom = @($importRules.defaultFrom)
$suffixPattern = '(?<suffix>(?:[ _]?\(?\d+\)?)?)\.(?<ext>webp|png|jpg)$'
$imageExtensions = @('.webp', '.png', '.jpg')

function Expand-RulePath([string]$path, [int]$number) { return $path.Replace('{n}', "$number") }
function Get-FullPath([string]$path) { return [IO.Path]::GetFullPath($path) }

function Get-Images([string]$dir, [bool]$recurse) {
    if (![IO.Directory]::Exists($dir)) { return @() }
    $option = if ($recurse) { [IO.SearchOption]::AllDirectories } else { [IO.SearchOption]::TopDirectoryOnly }
    return @([IO.DirectoryInfo]::new($dir).EnumerateFiles('*', $option) |
        Where-Object { $_.Length -gt 0 -and $_.Extension.ToLowerInvariant() -in $imageExtensions -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
}

$hashes = @{}
function Get-Hash([string]$path) {
    if (!$hashes.ContainsKey($path)) { $hashes[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
    return $hashes[$path]
}

# Every eraOCG character in the source, whether or not a card uses it yet: the default folders' <n> (UFUFU/<n>), the card
# art numbers and the faces. Aliases fold into their character.
$characters = [Collections.Generic.SortedSet[int]]::new()
foreach ($number in $duelOrdered.Keys) { $characters.Add((Get-Character $number)) | Out-Null }
foreach ($pattern in $defaultFrom) {
    $parent = Join-Path $resources (Split-Path -Parent $pattern)
    if (![IO.Directory]::Exists($parent)) { continue }
    foreach ($dir in [IO.DirectoryInfo]::new($parent).EnumerateDirectories()) {
        if ($dir.Name -match '^\d+$') { $characters.Add((Get-Character ([int]$dir.Name))) | Out-Null }
    }
}
foreach ($dir in $importRules.icon.from) {
    foreach ($face in Get-Images (Join-Path $resources $dir) $false) {
        if ($face.Name -match "^(\d+)_$([regex]::Escape([string]$importRules.icon.code))") { $characters.Add((Get-Character ([int]$Matches[1]))) | Out-Null }
    }
}

$charCopies = [Collections.Generic.List[hashtable]]::new()
$unhandled =[Collections.Generic.List[hashtable]]::new()
$stale = [Collections.Generic.List[string]]::new()
$leftovers = [Collections.Generic.List[string]]::new()
$charactersWithArt = 0
$charDuplicates = 0

foreach ($n in $characters) {
    $folder = Join-Path $packs "eraocg_$n"
    # planned: destination -> source file. Each rule's files in natural order, byte-identical files once per destination.
    $planned = [ordered]@{}
    $groups = [ordered]@{}
    # The character's own eraOCG number first, then its aliases (rules "aliases"): their files share its folders and numbering.
    $sourceNumbers = Get-SourceNumbers $n
    $numberPattern = '(?<num>' + (($sourceNumbers | ForEach-Object { "$_" }) -join '|') + ')'
    $defaultDirs = @(foreach ($s in $sourceNumbers) { $defaultFrom | ForEach-Object { Join-Path $resources (Expand-RulePath $_ $s) } })
    $defaultFiles = @($defaultDirs | ForEach-Object { Get-Images $_ $true })
    $matched = [Collections.Generic.HashSet[string]]::new()
    for ($r = 0; $r -lt $importRules.rules.Count; $r++) {
        $rule = $importRules.rules[$r]
        $code = [regex]::Escape([string]$rule.code)
        $files = if ($rule.ContainsKey('from')) {
            @($rule.from | ForEach-Object { $from = $_; $sourceNumbers | ForEach-Object { Join-Path $resources (Expand-RulePath $from $_) } } | Select-Object -Unique | ForEach-Object { Get-Images $_ $false })
        } else { $defaultFiles }
        # "to" may list several destinations: the files are imported into each (eg. INST feeds vaginal and anal).
        $targets = @($rule.to | ForEach-Object { Expand-RulePath ([string]$_) $n })
        foreach ($file in $files) {
            $m = [regex]::Match($file.Name, "^${numberPattern}_$code$suffixPattern", 'IgnoreCase')
            if (!$m.Success -or $matched.Contains($file.FullName)) { continue }
            $matched.Add($file.FullName) | Out-Null
            foreach ($to in $targets) {
                if (!$groups.Contains($to)) { $groups[$to] = [Collections.Generic.List[object]]::new() }
                $groups[$to].Add([pscustomobject]@{ File = $file; Rule = $r; Source = $sourceNumbers.IndexOf([int]$m.Groups['num'].Value); Suffix = $m.Groups['suffix'].Value; Ext = $m.Groups['ext'].Value.ToLowerInvariant() })
            }
        }
    }
    foreach ($to in $groups.Keys) {
        $ordered = @($groups[$to] | Sort-Object Rule, Source, { Get-SortKey $_.Suffix }, { $_.File.Name })
        if ($ordered.Count -gt 1) {
            $seen = [Collections.Generic.HashSet[string]]::new()
            $unique = @($ordered | Where-Object { $seen.Add((Get-Hash $_.File.FullName)) })
            $charDuplicates += $ordered.Count - $unique.Count
            $ordered = $unique
        }
        for ($k = 0; $k -lt $ordered.Count; $k++) {
            $planned[(Get-FullPath (Join-Path $packs "${to}_$($k + 1).$($ordered[$k].Ext)"))] = $ordered[$k].File.FullName
        }
    }

    # Icon: <n>_FACE; other faces are not covered by the rules.
    $icon = $importRules.icon
    $faces = @($icon.from | ForEach-Object { Get-Images (Join-Path $resources $_) $false } | Where-Object { $_.Name -match "^${numberPattern}_$([regex]::Escape([string]$icon.code))" })
    $mainFace = $null
    foreach ($s in $sourceNumbers) { $mainFace = $faces | Where-Object { $_.BaseName -ieq "${s}_$($icon.code)" } | Select-Object -First 1; if ($null -ne $mainFace) { break } }
    if ($null -ne $mainFace) { $planned[(Get-FullPath (Join-Path $packs "$(Expand-RulePath ([string]$icon.to) $n)$($mainFace.Extension.ToLowerInvariant())"))] = $mainFace.FullName }

    # Files no rule covers keep their name under unhandledTo, and are flagged.
    $unhandledRoot = Join-Path $packs (Expand-RulePath ([string]$importRules.unhandledTo) $n)
    foreach ($file in $defaultFiles) {
        if ($matched.Contains($file.FullName)) { continue }
        $base = $defaultDirs | Where-Object { $file.FullName.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) } | Select-Object -First 1
        $planned[(Get-FullPath (Join-Path $unhandledRoot ([IO.Path]::GetRelativePath($base, $file.FullName))))] = $file.FullName
        $unhandled.Add(@{ Number = $n; Name = $file.Name })
    }
    foreach ($face in $faces) {
        if ($face -eq $mainFace) { continue }
        $planned[(Get-FullPath (Join-Path $unhandledRoot (Join-Path $face.Directory.Name $face.Name)))] = $face.FullName
        $unhandled.Add(@{ Number = $n; Name = $face.Name })
    }
    if ($planned.Count -eq 0) { continue }
    $charactersWithArt++

    # An installed file at another path (earlier layout) moves to its new destination instead of being copied again.
    $installed = @(Get-Images $folder $true | Where-Object { !$planned.Contains($_.FullName) })
    $byHash = @{}
    $index = $null
    foreach ($dst in $planned.Keys) {
        if ([IO.File]::Exists($dst)) { continue }
        if ($null -eq $index) {
            $index = @{}
            foreach ($file in $installed) { $h = Get-Hash $file.FullName; if (!$index.ContainsKey($h)) { $index[$h] = [Collections.Generic.List[string]]::new() }; $index[$h].Add($file.FullName) }
        }
        $h = Get-Hash $planned[$dst]
        $old = if ($index.ContainsKey($h)) { $index[$h] | Where-Object { !$byHash.ContainsKey($_) } | Select-Object -First 1 } else { $null }
        if ($null -ne $old) { $byHash[$old] = $true; $charCopies.Add(@{ Src = $old; Dst = $dst; Move = $true }) }
        else { $charCopies.Add(@{ Src = $planned[$dst]; Dst = $dst; Move = $false }) }
    }
    $plannedHashes = $null
    foreach ($file in $installed) {
        if ($byHash.ContainsKey($file.FullName)) { continue }
        # A file byte-identical to planned art is a leftover copy of it (eraOCG2 ships duplicates, eg. 1880_AFTR = 1880_AFTER).
        if ($null -eq $plannedHashes) { $plannedHashes = [Collections.Generic.HashSet[string]]::new(); foreach ($src in $planned.Values) { $plannedHashes.Add((Get-Hash $src)) | Out-Null } }
        if ($plannedHashes.Contains((Get-Hash $file.FullName))) { $leftovers.Add($file.FullName) } else { $stale.Add($file.FullName) }
    }
}

Write-Output "eraOCG characters in the source: $($characters.Count) (with art: $charactersWithArt)"
Write-Output "Character images ready to import: $(@($charCopies | Where-Object { !$_.Move }).Count) | moved from an earlier layout: $(@($charCopies | Where-Object { $_.Move }).Count) | identical copies skipped: $charDuplicates"
if ($leftovers.Count) { Write-Output "Installed duplicates of imported art to remove: $($leftovers.Count)" }
if ($stale.Count) {
    Write-Output "Installed files no rule produces (kept, check them): $($stale.Count)"
    foreach ($path in $stale) { Write-Output "  $([IO.Path]::GetRelativePath($packs, $path))" }
}
if ($unhandled.Count) {
    Write-Output "UNHANDLED asset codes (no rule in $([IO.Path]::GetFileName($RulesPath)); kept under $($importRules.unhandledTo)): $($unhandled.Count) files"
    $byCode = $unhandled | Group-Object { $m = [regex]::Match($_.Name, '^\d+_(?<c>.+?)(?:[ _]?\(?\d+\)?)?\.\w+$'); if ($m.Success) { $m.Groups['c'].Value.ToUpperInvariant() } else { $_.Name } }
    foreach ($group in $byCode | Sort-Object Count -Descending) {
        $numbers = @($group.Group | ForEach-Object { $_.Number } | Select-Object -Unique)
        Write-Output ("  {0,-12} {1,4} files, characters: {2}" -f $group.Name, $group.Count, (($numbers | Select-Object -First 12) -join ' ') + $(if ($numbers.Count -gt 12) { " (+$($numbers.Count - 12))" } else { '' }))
    }
}

if ($toCopy.Count -eq 0 -and $toMove.Count -eq 0 -and $charCopies.Count -eq 0 -and $leftovers.Count -eq 0 -and [IO.File]::Exists($manifest)) {
    Write-Output "Mods/EraOCGArt is already up to date."
    return
}

if ($PSCmdlet.ShouldProcess($mod, "Create/update EraOCGArt mod, move $($toMove.Count) and import $($toCopy.Count) card images and $($charCopies.Count) character images")) {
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

    foreach ($item in $toMove) {
        [IO.File]::Move($item.Src, $item.Dst, $false)
    }
    if ($toMove.Count) { Write-Output "Moved $($toMove.Count) ERAOCG card images into $cards" }
    $copied = 0
    foreach ($item in $toCopy) {
        [IO.File]::Copy($item.Src, $item.Dst, $false)
        $copied++
    }
    Write-Output "Imported $copied ERAOCG card images into $cards"

    foreach ($item in $charCopies) {
        [IO.Directory]::CreateDirectory((Split-Path -Parent $item.Dst)) | Out-Null
        if ($item.Move) { [IO.File]::Move($item.Src, $item.Dst, $false) } else { [IO.File]::Copy($item.Src, $item.Dst, $false) }
    }
    if ($charCopies.Count) { Write-Output "Imported $(@($charCopies | Where-Object { !$_.Move }).Count) and moved $(@($charCopies | Where-Object { $_.Move }).Count) character images in $packs" }
    foreach ($path in $leftovers) { [IO.File]::Delete($path) }
    if ($leftovers.Count) { Write-Output "Removed $($leftovers.Count) duplicates of imported art" }
    # Folders emptied by the moves (earlier layout) are removed.
    foreach ($dir in Get-ChildItem -LiteralPath $packs -Directory -Filter 'eraocg_*' | ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Directory -Recurse } | Sort-Object { $_.FullName.Length } -Descending) {
        if (!(Get-ChildItem -LiteralPath $dir.FullName -Force)) { [IO.Directory]::Delete($dir.FullName) }
    }
}
