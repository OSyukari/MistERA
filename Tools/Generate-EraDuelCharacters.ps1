#Requires -Version 7.0
<#
.SYNOPSIS
Editor tool: generate the duel characters for the character art installed by Import-EraOCGArt.ps1.
.DESCRIPTION
Reads Mods/Assetpacks/_EraOCGArt/eraocg_<n> (or legacy Mods/EraOCGArt/Assetpacks/eraocg_<n>) and writes game data:
character definitions in Data/FactionDefs/Others_nsfw/EraDuel, "eraCharacter" in card JSON and
names in era_duel_generated_loc.json. Not for players: the art import is the player-facing part.

Characters the duel needs: each ERAOCG monster with a gender or character links (EraDuelRoster.Assignments)
stands for its eraLinks numbers, else its own ID. The first card per number decides the fallback template
(era_duel_<race>_<gender>). A character is made when eraocg_<n> has UFUFU art (BODY/NUDE portrait or
sex/outfit folder) or FACE icon art (eraocg_<n>_icon.<ext>); card-art-only (_DUEL) characters do not get a character.
When BODY art is absent, the template falls back to EraCards/<n>, then _DuelArt Cards/<cardId>, then FACE icon.

Definitions come from Tools/Templates/EraDuelCharacter.json. A string that is exactly "{{name}}" becomes that value
(any JSON type); "{{name}}" inside a longer string is replaced by its text. Values:
  number, folder (eraocg_<n>), baseID (era_duel_<n>), nameKey (era_duel_<n>_name),
  race, raceTemplate, Template (from the fallback template), icon (eraocg_<n>/eraocg_<n>_icon.<ext>)
A value that is missing (no icon, say) removes the property or list item that uses it.
An image handler in Portrait.portraitPriorityList whose images are all missing is removed, resolved the way
the game does (exact address, else folder, else regex over image addresses), so a character without DUEL
art gets no empty handler.

Cards name their character with "eraCharacter" (the character's baseID); characters never claim cards.
An existing definition in EraDuel keeps its content. Without a portraitPriorityList it receives the template's
(inserted as text); without a Portrait block it receives the template's Portrait block. Otherwise a definition is
generated, the card is attached to it ("eraCharacter": "era_duel_<n>" is written into the card's JSON) and its
names go to era_duel_generated_loc.json (only missing keys). Existing files are never overwritten.
Every change is built and validated before anything is written. Run with -WhatIf to preview.
.PARAMETER Source
Optional eraOCG2 installation root. Its CSV character sheets give the ja-jp names; without it ja-jp names are skipped.
Defaults to $env:ERAOCG_HOME or D:\Era Repository\[本体]eraOCG2.
.PARAMETER GameRoot
MistERA folder containing Data and Mods. Defaults to the parent of Tools.
.PARAMETER Template
Character definition template. Defaults to Tools/Templates/EraDuelCharacter.json.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$Source = $(if (![string]::IsNullOrWhiteSpace($env:ERAOCG_HOME)) { $env:ERAOCG_HOME } else { 'D:\Era Repository\[本体]eraOCG2' }),
    [string]$GameRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$Template = (Join-Path $PSScriptRoot 'Templates/EraDuelCharacter.json'),
    [string]$RulesPath = (Join-Path $PSScriptRoot 'Templates/EraOCGArtRules.json'),
    [switch]$RefreshPortraitsOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path -LiteralPath $GameRoot).ProviderPath
$packs = Join-Path $root 'Mods/Assetpacks/_EraOCGArt'
if (![IO.Directory]::Exists($packs)) {
    $legacyPacks = Join-Path $root 'Mods/EraOCGArt/Assetpacks'
    if ([IO.Directory]::Exists($legacyPacks)) { $packs = $legacyPacks }
}
if (![IO.Directory]::Exists($packs)) { throw "No character art at $packs. Import EraOCG art first." }
if (![IO.File]::Exists($Template)) { throw "Missing character template $Template" }
$characterTemplate = [IO.File]::ReadAllText($Template) | ConvertFrom-Json -AsHashtable
$csvRoot = if (![string]::IsNullOrWhiteSpace($Source) -and [IO.Directory]::Exists((Join-Path $Source 'CSV'))) { Join-Path $Source 'CSV' } else { $null }
if ($null -eq $csvRoot) { Write-Output "No eraOCG2 CSV folder under '$Source': ja-jp names are skipped." }

$cardRoots = @(
    (Join-Path $root 'Data/Cards'),
    (Join-Path $root 'Mods/OcgScripts/Cards'),
    (Join-Path $root 'Mods/OcgScriptsEra/Cards')
) | Where-Object { [IO.Directory]::Exists($_) }
$allCardDirs = @(foreach ($cardRoot in $cardRoots) {
    Get-ChildItem -LiteralPath $cardRoot -Directory | Where-Object { $_.Name -ne 'Localization' } | ForEach-Object { $_.FullName }
})
$definitionDirs = @(foreach ($cardRoot in $cardRoots) {
    Get-ChildItem -LiteralPath $cardRoot -Directory -Filter 'ERAOCG*' | ForEach-Object { $_.FullName }
})
if ($definitionDirs.Count -eq 0) { throw "Missing ERAOCG card definitions under Data/Cards or Mods/OcgScripts*/Cards" }

# eraOCG numbers that are the same character: Templates/EraOCGArtRules.json "aliases" (shared with Import-EraOCGArt.ps1).
if (![IO.File]::Exists($RulesPath)) { throw "Missing import rules $RulesPath" }
$aliasOf = @{}
$rulesJson = [IO.File]::ReadAllText($RulesPath) | ConvertFrom-Json -AsHashtable
if ($rulesJson.ContainsKey('aliases')) { foreach ($pair in $rulesJson.aliases.GetEnumerator()) { $aliasOf[[int]$pair.Key] = [int]$pair.Value } }
function Get-Character([int]$number) { if ($aliasOf.ContainsKey($number)) { return $aliasOf[$number] } else { return $number } }

$characterCards = [Collections.Generic.SortedDictionary[int, object]]::new()
$characterCardIds = @{}
function Add-CharacterCardId([int]$key, [int]$cardId) {
    if ($cardId -le 0) { return }
    if (!$characterCardIds.ContainsKey($key)) { $characterCardIds[$key] = [Collections.Generic.SortedSet[int]]::new() }
    [void]$characterCardIds[$key].Add($cardId)
}
foreach ($definitions in $definitionDirs) {
    foreach ($file in Get-ChildItem -LiteralPath $definitions -File -Filter '*.json') {
        $catalog = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json -AsHashtable
        if (!$catalog.ContainsKey('Cards') -or !$catalog.Cards.ContainsKey('modules')) { continue }
        foreach ($module in $catalog.Cards.modules.Values) {
            foreach ($card in $module.data) {
                $type = if ($card.ContainsKey('type')) { [string]$card.type } else { '' }
                if ($type -ne 'Token' -and !$type.Contains('Monster')) { continue }
                $links = @(if ($card.ContainsKey('eraLinks') -and $null -ne $card.eraLinks) { $card.eraLinks | ForEach-Object { [int]$_ } })
                $gender = if ($card.ContainsKey('eraGender')) { [string]$card.eraGender } else { '' }
                if ([string]::IsNullOrEmpty($gender) -and $links.Count -eq 0) { continue }
                if ($links.Count -eq 0) { $links = @([int]$card.id) }
                foreach ($key in $links) {
                    $key = Get-Character $key
                    if (!$characterCards.ContainsKey($key)) { $characterCards[$key] = @{ Card = $card; File = $file.FullName } }
                    Add-CharacterCardId $key ([int]$card.id)
                }
            }
        }
    }
}
# Every monster with an eraocgId (OCG cards included) stands for that eraOCG character, gender or not.
foreach ($definitions in $allCardDirs) {
    foreach ($file in Get-ChildItem -LiteralPath $definitions -File -Filter '*.json') {
        $catalog = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json -AsHashtable
        if (!$catalog.ContainsKey('Cards') -or !$catalog.Cards.ContainsKey('modules')) { continue }
        foreach ($module in $catalog.Cards.modules.Values) {
            foreach ($card in $module.data) {
                $type = if ($card.ContainsKey('type')) { [string]$card.type } else { '' }
                if ($type -ne 'Token' -and !$type.Contains('Monster')) { continue }
                if (!$card.ContainsKey('eraocgId') -or [int]$card.eraocgId -le 0) { continue }
                $key = Get-Character ([int]$card.eraocgId)
                if (!$characterCards.ContainsKey($key)) { $characterCards[$key] = @{ Card = $card; File = $file.FullName } }
                Add-CharacterCardId $key ([int]$card.id)
            }
        }
    }
}

$eraDuel = Join-Path $root 'Data/FactionDefs/Others_nsfw/EraDuel'
$generatedLoc = Join-Path $eraDuel 'era_duel_generated_loc.json'
$imageExts = @('.webp', '.png', '.jpg', '.jpeg')

# Same rule as EraDuelActors.Configure: a card's identity is its first eraLinks number, else its own ID.
function Get-Identity($card) {
    if ($card.ContainsKey('eraLinks') -and $null -ne $card.eraLinks -and @($card.eraLinks).Count -gt 0) { return [int]$card.eraLinks[0] }
    return [int]$card.id
}

# Characters the cards already name, by identity. Every definition folder counts, OCG included.
$attached = @{}
$named = @{}
$allCards = [Collections.Generic.List[hashtable]]::new()
foreach ($definitions in $allCardDirs) {
    foreach ($file in Get-ChildItem -LiteralPath $definitions -File -Filter '*.json') {
        $catalog = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json -AsHashtable
        if (!$catalog.ContainsKey('Cards') -or !$catalog.Cards.ContainsKey('modules')) { continue }
        foreach ($module in $catalog.Cards.modules.Values) {
            foreach ($card in $module.data) {
                $allCards.Add(@{ Card = $card; File = $file.FullName })
                if ($card.ContainsKey('eraCharacter') -and ![string]::IsNullOrWhiteSpace([string]$card.eraCharacter)) {
                    $attached[(Get-Identity $card)] = [string]$card.eraCharacter
                    # By eraOCG character number: an ERAOCG card's identity is one, any card's eraocgId is one.
                    if ($definitionDirs -contains $definitions) { $named[(Get-Character (Get-Identity $card))] = [string]$card.eraCharacter }
                    elseif ($card.ContainsKey('eraocgId') -and [int]$card.eraocgId -gt 0) {
                        $key = Get-Character ([int]$card.eraocgId)
                        if (!$named.ContainsKey($key)) { $named[$key] = [string]$card.eraCharacter }
                    }
                }
            }
        }
    }
}

$cardNames = @{ 'zh-cn' = @{}; 'en-us' = @{} }
foreach ($definitions in $allCardDirs) {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $definitions 'Localization') -File -Filter '*.json' -ErrorAction SilentlyContinue) {
        $entries = ([IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json -AsHashtable).Dictionary.Entries
        foreach ($language in @('zh-cn', 'en-us')) {
            if (!$entries.ContainsKey($language)) { continue }
            foreach ($pair in $entries[$language].GetEnumerator()) {
                if ($pair.Key -match '^duel_card_(\d+)$') { $cardNames[$language][[int]$Matches[1]] = $pair.Value }
            }
        }
    }
}

# eraOCG character sheets: "番号,<n>", "名前,<full name>", "呼び名,<short name>".
function Get-EraName([int]$number) {
    if ($null -eq $csvRoot) { return $null }
    $sheet = Get-ChildItem -LiteralPath $csvRoot -Recurse -File -Filter "Chara$number*.csv" |
        Where-Object { $_.Name -match "^Chara$number(\D|$)" } | Select-Object -First 1
    if ($null -eq $sheet) { return $null }
    $full = $null; $short = $null
    foreach ($line in [IO.File]::ReadAllLines($sheet.FullName)) {
        $fields = $line.TrimStart([char]0xFEFF).Split(',')
        if ($fields.Count -lt 2) { continue }
        if ($fields[0] -eq '名前' -and !$full) { $full = $fields[1].Trim() }
        if ($fields[0] -eq '呼び名' -and !$short) { $short = $fields[1].Trim() }
    }
    if ($short) { return $short } else { return $full }
}

# Same choice as EraDuelActors.TemplateId for a character without its own definition.
function Get-TemplateId($card) {
    $gender = if ($card.ContainsKey('eraGender')) { [string]$card.eraGender } else { '' }
    # A card without a gender still gets its character (user decision): the female template for now.
    $suffix = if ($gender -eq 'Male') { 'Male' } else { 'Female' }
    $race = if ($card.ContainsKey('race')) { [string]$card.race } else { '' }
    switch ($race) {
        'Machine' { return "era_duel_android_$suffix" }
        'Dragon' { return "era_duel_dragon_$suffix" }
        'Spellcaster' { return "era_duel_magician_$suffix" }
        default { return "era_duel_human_$suffix" }
    }
}

# Installed image addresses, registered like scr_System_Serializer.BuildAddressables: name, dir/name, parent/dir/name.
$imageKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$imageRoots = [Collections.Generic.List[string]]::new()
$imageRoots.Add($packs)
$duelArtCards = Join-Path $root 'Mods/Assetpacks/_DuelArt/Cards'
if (![IO.Directory]::Exists($duelArtCards)) {
    $legacyDuelArtCards = Join-Path $root 'Mods/DuelArt/Assetpacks/Cards'
    if ([IO.Directory]::Exists($legacyDuelArtCards)) { $duelArtCards = $legacyDuelArtCards }
}
if ([IO.Directory]::Exists($duelArtCards)) { $imageRoots.Add($duelArtCards) }
foreach ($imgRoot in $imageRoots) {
    foreach ($file in [IO.DirectoryInfo]::new($imgRoot).EnumerateFiles('*', [IO.SearchOption]::AllDirectories)) {
        if ($file.Extension.ToLowerInvariant() -notin $imageExts) { continue }
        $imageKeys.Add($file.Name) | Out-Null
        $imageKeys.Add("$($file.Directory.Name)/$($file.Name)") | Out-Null
        if ($null -ne $file.Directory.Parent) { $imageKeys.Add("$($file.Directory.Parent.Name)/$($file.Directory.Name)/$($file.Name)") | Out-Null }
    }
}

# Same order as PortraitVariant.RebuildImagePaths: exact address, else folder, else anchored regex.
function Test-ImageRef([string]$entry) {
    if ([string]::IsNullOrEmpty($entry)) { return $false }
    if ($imageKeys.Contains($entry)) { return $true }
    $folder = $entry.TrimEnd('/') + '/'
    foreach ($key in $imageKeys) { if ($key.Contains($folder)) { return $true } }
    try { $regex = [regex]::new("^(?:$entry)$", 'IgnoreCase, CultureInvariant') } catch { return $false }
    foreach ($key in $imageKeys) { if ($regex.IsMatch($key)) { return $true } }
    return $false
}

# First matching image address for an entry (exact address, else folder, else anchored regex), sorted deterministically.
function Resolve-FirstImageRef([string]$entry) {
    if ([string]::IsNullOrEmpty($entry)) { return $null }
    if ($imageKeys.Contains($entry)) { return $entry }
    $folder = $entry.TrimEnd('/') + '/'
    $matches = [Collections.Generic.List[string]]::new()
    foreach ($key in $imageKeys) { if ($key.Contains($folder)) { $matches.Add($key) } }
    if ($matches.Count -eq 0) {
        try { $regex = [regex]::new("^(?:$entry)$", 'IgnoreCase, CultureInvariant') } catch { return $null }
        foreach ($key in $imageKeys) { if ($regex.IsMatch($key)) { $matches.Add($key) } }
    }
    if ($matches.Count -eq 0) { return $null }
    $matches.Sort([StringComparer]::OrdinalIgnoreCase)
    return $matches[0]
}

function Test-HandlerHasImages($handler) {
    $type = if ($handler.Contains('$type')) { [string]$handler['$type'] } else { '' }
    if (!$type.StartsWith('PortraitManager+CharaPortrait_Image,')) { return $true }
    if ($handler.Contains('portrait_path') -and (Test-ImageRef ([string]$handler.portrait_path))) { return $true }
    if ($handler.Contains('random_portrait_folder') -and (Test-ImageRef ([string]$handler.random_portrait_folder))) { return $true }
    if ($handler.Contains('Variants')) {
        foreach ($variant in $handler.Variants) {
            if (!$variant.Contains('PortraitVariantData')) { continue }
            foreach ($entry in $variant.PortraitVariantData) { if (Test-ImageRef ([string]$entry)) { return $true } }
        }
    }
    return $false
}

# Fills the template. $null drops the property or list item.
function Expand-Template($node, [hashtable]$values) {
    if ($node -is [Collections.IDictionary]) {
        $result = [ordered]@{}
        foreach ($key in $node.Keys) {
            $value = Expand-Template $node[$key] $values
            if ($null -ne $value) { $result[$key] = $value }
        }
        return $result
    }
    if ($node -is [Collections.IList]) {
        $result = [Collections.Generic.List[object]]::new()
        foreach ($item in $node) {
            $value = Expand-Template $item $values
            if ($null -ne $value) { $result.Add($value) }
        }
        return , $result.ToArray()
    }
    if ($node -is [string]) {
        $whole = [regex]::Match($node, '^\{\{(\w+)\}\}$')
        if ($whole.Success) { return $values[$whole.Groups[1].Value] }
        $missing = $false
        $text = [regex]::Replace($node, '\{\{(\w+)\}\}', {
            param($m)
            $value = $values[$m.Groups[1].Value]
            if ($null -eq $value) { $script:missing = $true; return '' }
            return [string]$value
        })
        if ($script:missing) { $script:missing = $false; return $null }
        return $text
    }
    return $node
}
$script:missing = $false

# The template filled for character <n>, with image handlers that have no installed image removed.
function New-Definition([int]$number, $icon, $fallback) {
    $cardIds = if ($characterCardIds.ContainsKey($number) -and $characterCardIds[$number].Count -gt 0) {
        @($characterCardIds[$number]) -join '|'
    } else { $null }
    $values = @{
        number = "$number"; folder = "eraocg_$number"
        # The character's eraOCG number and its aliases, as a regex alternation (card art of each: EraCards/<n>).
        numbers = (@($number) + @($aliasOf.Keys | Where-Object { $aliasOf[$_] -eq $number })) -join '|'
        cardIds = $cardIds
        baseID = "era_duel_$number"; nameKey = "era_duel_${number}_name"; icon = $icon
        race = if ($fallback) { $fallback.race } else { $null }
        raceTemplate = if ($fallback) { $fallback.raceTemplate } else { $null }
        Template = if ($fallback) { $fallback.Template } else { $null }
    }
    $definition = Expand-Template $characterTemplate $values
    $script:lastUnaccounted = @(Get-Unaccounted $number $definition)
    if ($definition.Contains('Portrait') -and $definition.Portrait.Contains('portraitPriorityList')) {
        # Template directive "_skipIfImages": [refs] drops the handler when any ref has an installed image (eg. the DUEL
        # fallback when the character has BODY art). Generator-only: the key never reaches the definition.
        $kept = @($definition.Portrait.portraitPriorityList | Where-Object {
            $skip = $false
            if ($_.Contains('_skipIfImages')) {
                foreach ($ref in $_['_skipIfImages']) { if (Test-ImageRef ([string]$ref)) { $skip = $true } }
                $_.Remove('_skipIfImages')
            }
            !$skip -and (Test-HandlerHasImages $_)
        })
        if ($kept.Count -gt 0) {
            # Inject a fixed still (portrait_path) on the last fallback handler so deck edit never regex-scans.
            # Normal gameplay still resolves Variants before portrait_path, so cycling is unchanged.
            $last = $kept[$kept.Count - 1]
            $lastType = if ($last.Contains('$type')) { [string]$last['$type'] } else { '' }
            if ($lastType.StartsWith('PortraitManager+CharaPortrait_Image,') -and
                (!$last.Contains('portrait_path') -or [string]::IsNullOrEmpty([string]$last['portrait_path'])) -and
                $last.Contains('Variants')) {
                $fixed = $null
                foreach ($variant in $last.Variants) {
                    if (!$variant.Contains('PortraitVariantData')) { continue }
                    foreach ($entry in $variant.PortraitVariantData) {
                        $fixed = Resolve-FirstImageRef ([string]$entry)
                        if ($null -ne $fixed) { break }
                    }
                    if ($null -ne $fixed) { break }
                }
                if ($null -ne $fixed) { $last['portrait_path'] = $fixed }
            }
            $definition.Portrait.portraitPriorityList = $kept
        } else { $definition.Portrait.Remove('portraitPriorityList') }
    }
    # Global handler entries (disabled ones too) read their folder from disk: an entry whose folder has no image is dropped.
    if ($definition.Contains('Portrait') -and $definition.Portrait.Contains('useGlobalHandler')) {
        $entries = @(foreach ($entry in $definition.Portrait.useGlobalHandler) {
            if (!(Test-FolderImages ([string]$entry.path))) { continue }
            if ($entry.Contains('fallback') -and !(Test-FolderImages ([string]$entry.fallback))) { $entry.Remove('fallback') }
            $entry
        })
        if ($entries.Count -gt 0) { $definition.Portrait.useGlobalHandler = $entries } else { $definition.Portrait.Remove('useGlobalHandler') }
    }
    return $definition
}

function Test-FolderImages([string]$path) {
    $dir = Join-Path $packs $path
    if ([string]::IsNullOrEmpty($path) -or ![IO.Directory]::Exists($dir)) { return $false }
    foreach ($file in [IO.DirectoryInfo]::new($dir).EnumerateFiles('*', [IO.SearchOption]::AllDirectories)) {
        if ($file.Extension.ToLowerInvariant() -in $imageExts) { return $true }
    }
    return $false
}

# True when eraocg_<n> has UFUFU art (BODY/NUDE portrait or any sex/outfit folder). Icon-only (CHARA/FACE) and
# card-art-only (_DUEL / EraCards) characters return $false and are not generated.
function Test-HasUfufuArt([int]$number) {
    $dir = Join-Path $packs "eraocg_$number"
    if (![IO.Directory]::Exists($dir)) { return $false }
    if (Test-ImageRef "eraocg_${number}_portrait/${number}_(body|nude)(_aroused)?_[0-9]+[.](webp|png|jpg|jpeg)") { return $true }
    foreach ($sub in [IO.DirectoryInfo]::new($dir).EnumerateDirectories()) {
        if ($sub.Name -ieq "eraocg_${number}_portrait" -or $sub.Name -ieq 'source') { continue }
        if (Test-FolderImages "eraocg_$number/$($sub.Name)") { return $true }
    }
    return $false
}

# Installed images of eraocg_<n> that no part of the (unpruned) definition reads: not in a useGlobalHandler folder (disabled
# entries count), not matched by a handler's image entries, not the icon. Anything the plan did not account for.
function Get-Unaccounted([int]$number, $definition) {
    $root = Join-Path $packs "eraocg_$number"
    if (![IO.Directory]::Exists($root)) { return }
    $portrait = if ($definition.Contains('Portrait')) { $definition.Portrait } else { @{} }
    $folders = @(if ($portrait.Contains('useGlobalHandler')) { foreach ($e in $portrait.useGlobalHandler) { $e.path; if ($e.Contains('fallback')) { $e.fallback } } })
    $patterns = [Collections.Generic.List[regex]]::new()
    $exact = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($key in @('globalHandlerIcon')) { if ($portrait.Contains($key)) { $exact.Add([string]$portrait[$key]) | Out-Null } }
    if ($portrait.Contains('portraitPriorityList')) {
        foreach ($handler in $portrait.portraitPriorityList) {
            foreach ($key in @('portrait_path', 'icon_path')) { if ($handler.Contains($key)) { $exact.Add([string]$handler[$key]) | Out-Null } }
            if (!$handler.Contains('Variants')) { continue }
            foreach ($variant in $handler.Variants) {
                if (!$variant.Contains('PortraitVariantData')) { continue }
                foreach ($entry in $variant.PortraitVariantData) {
                    $exact.Add([string]$entry) | Out-Null
                    try { $patterns.Add([regex]::new("^(?:$entry)$", 'IgnoreCase, CultureInvariant')) } catch { }
                }
            }
        }
    }
    foreach ($file in [IO.DirectoryInfo]::new($root).EnumerateFiles('*', [IO.SearchOption]::AllDirectories)) {
        if ($file.Extension.ToLowerInvariant() -notin $imageExts) { continue }
        $relative = [IO.Path]::GetRelativePath($packs, $file.FullName).Replace('\', '/')
        if ($folders | Where-Object { $relative.StartsWith("$_/", [StringComparison]::OrdinalIgnoreCase) }) { continue }
        $keys = @($file.Name, "$($file.Directory.Name)/$($file.Name)", "$($file.Directory.Parent.Name)/$($file.Directory.Name)/$($file.Name)")
        if ($keys | Where-Object { $exact.Contains($_) }) { continue }
        $hit = $false
        foreach ($regex in $patterns) { foreach ($key in $keys) { if ($regex.IsMatch($key)) { $hit = $true; break } }; if ($hit) { break } }
        if (!$hit) { $relative }
    }
}
$script:lastUnaccounted = @()

# ConvertTo-Json output re-indented to the file: each 2-space level becomes one $indent, plus $indent for the block itself.
function Format-Indented([string]$json, [string]$indent, [string]$nl) {
    return (($json -split '\r?\n') | ForEach-Object {
        $depth = ($_.Length - $_.TrimStart(' ').Length) / 2
        $indent + ($indent * $depth) + $_.TrimStart(' ')
    }) -join $nl
}

# A definition as file text, 4-space indented.
function Format-Definition($definition) {
    return ((($definition | ConvertTo-Json -Depth 20) -split '\r?\n') | ForEach-Object {
        ('    ' * (($_.Length - $_.TrimStart(' ').Length) / 2)) + $_.TrimStart(' ')
    }) -join "`n"
}

# An existing definition's text with its Portrait block replaced by the template's (the Portrait block belongs to the
# template; the rest of the definition is kept), or $null when it is already the same. Validated before any write.
function Get-RefreshedDefinition([string]$path, $portrait) {
    $raw = [IO.File]::ReadAllText($path)
    $definition = $raw | ConvertFrom-Json -AsHashtable
    if ($null -eq $portrait -or $portrait.Count -eq 0) { $definition.Remove('Portrait') } else { $definition['Portrait'] = $portrait }
    $text = Format-Definition $definition
    if ((ConvertTo-Json -InputObject ($raw | ConvertFrom-Json -AsHashtable) -Depth 20 -Compress) -ceq (ConvertTo-Json -InputObject $definition -Depth 20 -Compress)) { return $null }
    try { $null = $text | ConvertFrom-Json } catch { throw "Refreshing $path would produce invalid JSON: $_" }
    return $text
}

# Writes "eraCharacter" below the card's "id" line, keeping the file's formatting.
function Add-CardCharacter([string]$path, [int]$cardId, [string]$baseId) {
    $raw = [IO.File]::ReadAllText($path)
    $anchor = '"id": ' + $cardId + ','
    $idx = $raw.IndexOf($anchor, [StringComparison]::Ordinal)
    if ($idx -lt 0 -or $raw.IndexOf($anchor, $idx + 1, [StringComparison]::Ordinal) -ge 0) { throw "Card ID $cardId is not unique in $path" }
    $lineStart = $raw.LastIndexOf("`n", $idx) + 1
    $indent = $raw.Substring($lineStart, $idx - $lineStart)
    $lineEnd = $raw.IndexOf("`n", $idx)
    if ($lineEnd -lt 0) { $lineEnd = $raw.Length - 1 }
    $insert = $indent + '"eraCharacter": "' + $baseId + '",' + "`n"
    [IO.File]::WriteAllText($path, $raw.Substring(0, $lineEnd + 1) + $insert + $raw.Substring($lineEnd + 1), [Text.UTF8Encoding]::new($false))
}

$charDefs = [Collections.Generic.List[hashtable]]::new()
$defPatches = [Collections.Generic.List[hashtable]]::new()
$cardLinks = [Collections.Generic.List[hashtable]]::new()
$newNames = @{ 'zh-cn' = [ordered]@{}; 'en-us' = [ordered]@{}; 'ja-jp' = [ordered]@{} }
$charactersSkipped = [Collections.Generic.List[string]]::new()
$unaccounted = [Collections.Generic.List[string]]::new()
$characterOf = @{}
$counterpartLinks = 0
$charactersWithArt = 0

foreach ($pair in $characterCards.GetEnumerator()) {
    $n = $pair.Key
    $card = $pair.Value.Card
    $cardFile = $pair.Value.File
    $folder = Join-Path $packs "eraocg_$n"
    if (![IO.Directory]::Exists($folder)) { continue }
    $icon = $null
    foreach ($ext in $imageExts) {
        if ([IO.File]::Exists((Join-Path $folder "eraocg_${n}_icon$ext"))) { $icon = "eraocg_$n/eraocg_${n}_icon$ext"; break }
    }
    $hasArt = (Test-HasUfufuArt $n) -or ($null -ne $icon)
    if ($hasArt) { $charactersWithArt++ }

    $existingId = if ($named.ContainsKey($n)) { $named[$n] } else { "era_duel_$n" }
    $existingPath = Join-Path $eraDuel "$existingId.json"
    if ([IO.File]::Exists($existingPath)) {
        $portrait = (New-Definition $n $icon $null).Portrait
        $text = Get-RefreshedDefinition $existingPath $portrait
        if ($null -ne $text) { $defPatches.Add(@{ Path = $existingPath; Text = $text }) }
        foreach ($file in $script:lastUnaccounted) { $unaccounted.Add($file) }
    } elseif ($named.ContainsKey($n)) {
        $charactersSkipped.Add("$n (portrait not added: $existingId is not defined in EraDuel)")
    }

    if ($RefreshPortraitsOnly) { continue }
    if ($named.ContainsKey($n)) { $characterOf[$n] = $named[$n]; continue }
    if (!$hasArt -and ![IO.File]::Exists($existingPath)) { continue }
    $baseId = "era_duel_$n"
    $definitionPath = Join-Path $eraDuel "$baseId.json"
    # Names for every unattached era_duel_<n>; only keys missing from the loc file are added, which also completes an interrupted run.
    $nameKey = "era_duel_${n}_name"
    $cardId = [int]$card.id
    foreach ($language in @('zh-cn', 'en-us')) {
        if ($cardNames[$language].ContainsKey($cardId)) { $newNames[$language][$nameKey] = $cardNames[$language][$cardId] }
    }
    $jaName = Get-EraName $n
    if ($jaName) { $newNames['ja-jp'][$nameKey] = $jaName }
    if ([IO.File]::Exists($definitionPath)) {
        # Generated before cards named their characters: attach the card to the existing definition.
        if (!$card.ContainsKey('eraCharacter')) { $cardLinks.Add(@{ Path = $cardFile; Id = [int]$card.id; BaseId = $baseId }) }
        $characterOf[$n] = $baseId
        continue
    }
    $templateId = Get-TemplateId $card
    if ($null -eq $templateId) {
        $charactersSkipped.Add("$n (card $($card.id) has no gender, so the duel creates no character)")
        continue
    }
    $fallback = [IO.File]::ReadAllText((Join-Path $eraDuel "$templateId.json")) | ConvertFrom-Json -AsHashtable
    $definition = New-Definition $n $icon $fallback
    foreach ($file in $script:lastUnaccounted) { $unaccounted.Add($file) }
    $json = Format-Definition $definition
    $null = $json | ConvertFrom-Json
    $hasPortrait = $definition.Contains('Portrait') -and ($definition.Portrait.Contains('portraitPriorityList') -or $definition.Portrait.Contains('useGlobalHandler'))
    $charDefs.Add(@{ Path = $definitionPath; Json = $json; Portrait = $hasPortrait })
    if (!$card.ContainsKey('eraCharacter')) { $cardLinks.Add(@{ Path = $cardFile; Id = [int]$card.id; BaseId = $baseId }) }
    $characterOf[$n] = $baseId
}

# Counterparts: every card whose "eraocgId" is a character's number (an OCG card implemented from that eraOCG card, eg.
# OCG 60303688 -> 1880) names that character too. A card whose own identity (eraLinks) already names another character
# is reported instead: one identity names one character (EraDuelActors.Configure).
$counterpartConflicts = [Collections.Generic.List[string]]::new()
$queued = [Collections.Generic.HashSet[string]]::new()
foreach ($link in $cardLinks) { $queued.Add("$($link.Path)|$($link.Id)") | Out-Null }
if (!$RefreshPortraitsOnly) {
foreach ($entry in $allCards) {
    $card = $entry.Card
    if (!$card.ContainsKey('eraocgId') -or $null -eq $card.eraocgId) { continue }
    $n = Get-Character ([int]$card.eraocgId)
    if (!$characterOf.ContainsKey($n) -or [int]$card.id -le 0) { continue }
    if ($card.ContainsKey('eraCharacter') -and ![string]::IsNullOrWhiteSpace([string]$card.eraCharacter)) { continue }
    if ($queued.Contains("$($entry.File)|$($card.id)")) { continue }
    $identity = Get-Identity $card
    if ($attached.ContainsKey($identity) -and $attached[$identity] -ne $characterOf[$n]) {
        $counterpartConflicts.Add("card $($card.id) (eraocgId $n -> $($characterOf[$n])): its identity $identity already names $($attached[$identity])")
        continue
    }
    $raw = [IO.File]::ReadAllText($entry.File)
    $anchor = '"id": ' + [int]$card.id + ','
    $idx = $raw.IndexOf($anchor, [StringComparison]::Ordinal)
    if ($idx -lt 0 -or $raw.IndexOf($anchor, $idx + 1, [StringComparison]::Ordinal) -ge 0) {
        $counterpartConflicts.Add("card $($card.id): no unique '$anchor' line in $([IO.Path]::GetFileName($entry.File))")
        continue
    }
    $cardLinks.Add(@{ Path = $entry.File; Id = [int]$card.id; BaseId = $characterOf[$n] })
    $queued.Add("$($entry.File)|$($card.id)") | Out-Null
    $counterpartLinks++
}
}

# Generated names keep any edits: only missing keys are added.
$locObject = if ([IO.File]::Exists($generatedLoc)) { [IO.File]::ReadAllText($generatedLoc) | ConvertFrom-Json -AsHashtable } else { [ordered]@{ Dictionary = [ordered]@{ Entries = [ordered]@{} } } }
$locEntries = $locObject.Dictionary.Entries
$addedNames = 0
foreach ($language in @('zh-cn', 'en-us', 'ja-jp')) {
    if (!$locEntries.Contains($language)) { $locEntries[$language] = [ordered]@{} }
    foreach ($pair in $newNames[$language].GetEnumerator()) {
        if (!$locEntries[$language].Contains($pair.Key)) {
            $locEntries[$language][$pair.Key] = $pair.Value
            $addedNames++
        }
    }
}

Write-Output "Characters needed by ERAOCG cards: $($characterCards.Count) (with UFUFU or FACE art: $charactersWithArt)"
Write-Output "Character definitions to generate: $($charDefs.Count) ($(@($charDefs | Where-Object { $_.Portrait }).Count) with portraits) | cards to attach: $($cardLinks.Count) | names to add: $addedNames"
Write-Output "Existing definitions whose Portrait block is refreshed from the template: $($defPatches.Count)"
foreach ($item in $defPatches) { Write-Output "  $([IO.Path]::GetFileName($item.Path))" }
foreach ($line in $charactersSkipped) { Write-Output "  Not generated: $line" }
Write-Output "Counterpart cards (eraocgId = character number) to attach: $counterpartLinks"
foreach ($link in $cardLinks | Select-Object -Last $counterpartLinks) { Write-Output "  card $($link.Id) -> $($link.BaseId) ($([IO.Path]::GetFileName($link.Path)))" }
foreach ($line in $counterpartConflicts) { Write-Output "  Not attached: $line" }
if ($unaccounted.Count) {
    Write-Output "UNHANDLED assets (installed, read by no handler of the character): $($unaccounted.Count)"
    foreach ($group in $unaccounted | Group-Object { $m = [regex]::Match([IO.Path]::GetFileName($_), '^\d+_(?<c>.+?)(?:[ _]?\(?\d+\)?)?\.\w+$'); if ($m.Success) { $m.Groups['c'].Value.ToUpperInvariant() } else { [IO.Path]::GetFileName($_) } } | Sort-Object Count -Descending) {
        Write-Output ("  {0,-12} {1,4} files: {2}" -f $group.Name, $group.Count, (($group.Group | Select-Object -First 4) -join ', ') + $(if ($group.Count -gt 4) { ' ...' } else { '' }))
    }
}

if ($charDefs.Count -eq 0 -and $cardLinks.Count -eq 0 -and $defPatches.Count -eq 0 -and $addedNames -eq 0) {
    Write-Output "Duel characters are already up to date."
    return
}

if ($PSCmdlet.ShouldProcess($eraDuel, "Generate $($charDefs.Count) characters, add the template portrait to $($defPatches.Count) definitions, attach $($cardLinks.Count) cards to their characters, add $addedNames names")) {
    foreach ($item in $charDefs) {
        [IO.File]::WriteAllText($item.Path, $item.Json, [Text.UTF8Encoding]::new($false))
        Write-Output "Generated $($item.Path)"
    }
    foreach ($item in $defPatches) {
        [IO.File]::WriteAllText($item.Path, $item.Text, [Text.UTF8Encoding]::new($false))
    }
    if ($defPatches.Count) { Write-Output "Refreshed the Portrait block of $($defPatches.Count) definitions" }
    foreach ($item in $cardLinks) {
        Add-CardCharacter $item.Path $item.Id $item.BaseId
    }
    if ($cardLinks.Count) { Write-Output "Attached $($cardLinks.Count) cards to their characters" }
    if ($addedNames -gt 0) {
        [IO.File]::WriteAllText($generatedLoc, ($locObject | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
        Write-Output "Added $addedNames names to $generatedLoc"
    }
}
