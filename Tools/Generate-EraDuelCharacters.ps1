#Requires -Version 7.2
<#
.SYNOPSIS
Editor tool: generate the duel characters for the character art installed by Import-EraOCGArt.ps1.
.DESCRIPTION
Reads Mods/Assetpacks/_EraOCGArt/eraocg_<n> (or legacy Mods/EraOCGArt/Assetpacks/eraocg_<n>) and writes game data:
character definitions in Data/FactionDefs/Others_nsfw/EraDuel, "eraCharacter" in card JSON and
names in era_duel_generated_loc.json. Not for players: the art import is the player-facing part.

For ERA monsters and official counterparts, use authored eraLinks, compatible JP 連動ID slots,
then the ERA number. Prefer primary appearances when selecting the fallback template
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
art gets no empty handler. Ordinary numbered portraits and card-art fallbacks are emitted as explicit
image addresses. Rerun -RefreshPortraitsOnly after installing, replacing or removing those images.

Cards name their character with "eraCharacter" (the character's baseID); characters never claim cards.
Normal generation refreshes existing Portrait blocks and applies character rules to new definitions.
Use -RefreshTemplatesOnly to regenerate owned Template fields independently of portraits, cards and names.
Use -RefreshTemplates for the Editor's combined refresh and normal generation in one plan.
See Docs/EraDuelGeneration.md for authoring, override and refresh behavior.
Every change is built and validated before anything is written. Run with -WhatIf to preview.
.PARAMETER Source
Optional eraOCG2 installation root for Japanese names and conditional rules. Required for template refresh.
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
    [string]$CharacterRules = (Join-Path $PSScriptRoot 'Templates/EraDuelCharacterRules.json'),
    [switch]$RefreshPortraitsOnly,
    [switch]$RefreshTemplatesOnly,
    [switch]$RefreshTemplates,
    [switch]$EditorOutput
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($EditorOutput) {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $PSStyle.OutputRendering = 'PlainText'
}
if (([int]$RefreshPortraitsOnly.IsPresent + [int]$RefreshTemplatesOnly.IsPresent + [int]$RefreshTemplates.IsPresent) -gt 1) {
    throw 'Choose one refresh mode.'
}
$refreshExisting = $RefreshTemplatesOnly -or $RefreshTemplates
. "$PSScriptRoot/EraDuelRules.ps1"
. "$PSScriptRoot/EraDuelCsv.ps1"

$root = (Resolve-Path -LiteralPath $GameRoot).ProviderPath
$packs = Join-Path $root 'Mods/Assetpacks/_EraOCGArt'
if (![IO.Directory]::Exists($packs)) {
    $legacyPacks = Join-Path $root 'Mods/EraOCGArt/Assetpacks'
    if ([IO.Directory]::Exists($legacyPacks)) { $packs = $legacyPacks }
}
if (!$RefreshTemplatesOnly -and ![IO.Directory]::Exists($packs)) { throw "No character art at $packs. Import EraOCG art first." }
if (![IO.File]::Exists($Template)) { throw "Missing character template $Template" }
$characterTemplate = [IO.File]::ReadAllText($Template) | ConvertFrom-Json -AsHashtable
$csvRoot = if (![string]::IsNullOrWhiteSpace($Source) -and [IO.Directory]::Exists((Join-Path $Source 'CSV'))) { Join-Path $Source 'CSV' } else { $null }
if (!$csvRoot -and $refreshExisting) { throw "Template refresh requires the ERA CSV directory under '$Source'." }
if (!$csvRoot) { Write-Output "No eraOCG2 CSV folder under '$Source': skipping Japanese names and source-dependent rules." }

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
# Character links are source metadata. Keep hand-authored links and character assignments authoritative.
$sourceLinks = @{}
if (!$RefreshPortraitsOnly -and !$RefreshTemplatesOnly) {
    . "$PSScriptRoot/EraDuelLinks.ps1"
    $sourceLinks = Get-EraDuelLinkIndex -Source $Source
    if (!$sourceLinks.Count) { Write-Warning 'No static JP character links available. Keeping catalog mappings.' }
}
$allCards = [Collections.Generic.List[hashtable]]::new()
$named = @{}
$attached = @{}
$sourceUpdates = 0
$diagnostics = [Collections.Generic.List[string]]::new()
# ERA cards have priority for shared portrait templates. Within a group prefer the primary card.
foreach ($definitions in @($definitionDirs) + @($allCardDirs | Where-Object { $_ -notin $definitionDirs })) {
    $isEra = $definitionDirs -contains $definitions
    foreach ($file in Get-ChildItem -LiteralPath $definitions -File -Filter '*.json' | Sort-Object Name) {
        $catalog = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json -AsHashtable
        if (!$catalog.ContainsKey('Cards') -or !$catalog.Cards.ContainsKey('modules')) { continue }
        foreach ($module in $catalog.Cards.modules.Values) {
            foreach ($card in $module.data) {
                $id = [int]$card.id
                $number = [int]$card['eraocgId']
                if ($number -le 0 -and $isEra) { $number = $id }
                $monster = [string]$card['type'] -match 'Monster|^Token$'
                $owner = [string]$card['eraCharacter']
                $manual = @($card['eraLinks'] | Where-Object { $_ -gt 0 })
                $saved = @($card['eraSourceLinks'] | Where-Object { $_ -gt 0 })
                $inferred = $saved
                $entry = @{ Card = $card; File = $file.FullName; Fields = [ordered]@{} }
                if ($monster -and $sourceLinks.ContainsKey($number)) {
                    $jp = @($sourceLinks[$number])
                    $primary = Get-Character $jp[0]
                    if ($manual.Count -and (Get-Character $manual[0]) -ne $primary) {
                        $diagnostics.Add("card $id keeps eraLinks [$($manual -join ',')] over JP [$($jp -join ',')]")
                    } elseif ($owner -match '^era_duel_(\d+)$' -and (Get-Character ([int]$Matches[1])) -ne $primary) {
                        $diagnostics.Add("card $id keeps $owner over JP [$($jp -join ',')]")
                    } elseif ($jp.Count -gt 1 -or $jp[0] -ne $number -or $saved.Count) {
                        if (($jp -join ',') -ne ($manual -join ',') -and ($jp -join ',') -ne ($saved -join ',')) {
                            $inferred = $jp
                            $entry.Fields['eraSourceLinks'] = [int[]]$jp
                            $sourceUpdates++
                        }
                    }
                } elseif ($saved.Count -and $sourceLinks.Count) {
                    $diagnostics.Add("card $id has no static JP link for $number, keeping its saved source links")
                }
                # Re-import may retain source metadata even when a numeric assignment overrides it.
                if ($inferred.Count -and $owner -match '^era_duel_(\d+)$' -and [int]$Matches[1] -ne $inferred[0]) {
                    $inferred = @()
                }
                $entry.SourceSlots = $inferred
                $links = if ($manual.Count) { $manual } else { $inferred }
                if ($manual.Count -and $inferred.Count -and $manual[0] -eq $inferred[0]) {
                    $links = @($manual) + @($inferred | Where-Object { $_ -notin $manual })
                }
                $links = @($links | Where-Object { $_ -gt 0 })
                $entry.Identity = if ($links.Count) { [int]$links[0] } else { $id }
                $entry.Primary = Get-Character $(if ($links.Count) { $links[0] } else { $number })
                $allCards.Add($entry)
                if ($owner) {
                    if ($attached.ContainsKey($entry.Identity) -and $attached[$entry.Identity] -ne $owner) {
                        $diagnostics.Add("identity $($entry.Identity) names both $($attached[$entry.Identity]) and $owner on card $id")
                    } else { $attached[$entry.Identity] = $owner }
                    if ($entry.Primary -gt 0) {
                        if ($named.ContainsKey($entry.Primary) -and $named[$entry.Primary] -ne $owner) {
                            $diagnostics.Add("character $($entry.Primary) has conflicting assignment $owner on card $id")
                        } else { $named[$entry.Primary] = $owner }
                    }
                }
                if (!$monster -or $entry.Primary -le 0) { continue }
                if (!$links.Count) { $links = @($number) }
                foreach ($link in $links) {
                    $key = Get-Character $link
                    if (!$characterCards.ContainsKey($key) -or
                        ($characterCards[$key].Primary -ne $key -and $entry.Primary -eq $key)) {
                        $characterCards[$key] = $entry
                    }
                    Add-CharacterCardId $key $id
                }
            }
        }
    }
}

$eraDuel = Join-Path $root 'Data/FactionDefs/Others_nsfw/EraDuel'
$generatedLoc = Join-Path $eraDuel 'era_duel_generated_loc.json'
$imageExts = @('.webp', '.png', '.jpg', '.jpeg')

if (!$RefreshPortraitsOnly) {
    $config = [IO.File]::ReadAllText($CharacterRules) | ConvertFrom-Json -AsHashtable
    if (!$config.rules.Count) { throw 'Expected at least one character rule.' }
    if (!$config.Contains('overrides')) { $config['overrides'] = @{} }
    $ruleIds = @{}
    foreach ($rule in $config.rules) {
        if (!$rule.id -or $rule.id -eq 'override' -or $ruleIds.ContainsKey($rule.id)) {
            throw "Missing, reserved or duplicate character rule ID '$($rule.id)'"
        }
        $ruleIds[$rule.id] = $true
        if ($rule.when -isnot [Collections.IDictionary] -or $rule.apply -isnot [Collections.IDictionary]) {
            throw "Rule $($rule.id) requires when and apply objects."
        }
    }
    $traitCatalog = Get-EraTraitCatalog $root
    $report = [Collections.Generic.List[string]]::new()
    $baselinePath = Join-Path $root 'Tools/Templates/EraDuelGenerated.json'
    $baselineText = if ([IO.File]::Exists($baselinePath)) { [IO.File]::ReadAllText($baselinePath) } else { '{}' }
    $baseline = $baselineText | ConvertFrom-Json -AsHashtable
    $sheets = @{}
    if ($refreshExisting) {
        $files = @(Get-ChildItem -LiteralPath $eraDuel -File | Where-Object Name -Match '^era_duel_(\d+|(human|dragon|android|magician)_(Male|Female))\.json$' | Sort-Object Name)
        $numbers = @(foreach ($file in $files) { if ($file.BaseName -match '^era_duel_(\d+)$') { [int]$Matches[1] } })
        if ($RefreshTemplates) { $numbers += @($characterCards.Keys) }
    } else { $numbers = @($characterCards.Keys) }
    if ($csvRoot) { $sheets = Read-EraDuelSheets -CsvRoot $csvRoot -Numbers $numbers }
    if ($refreshExisting -and !$sheets.Count) { throw "No ERA character sheets found under '$csvRoot'. No templates written." }
}

# A definition as file text, 4-space indented.
function Format-Definition($definition) {
    return ((($definition | ConvertTo-Json -Depth 20) -split '\r?\n') | ForEach-Object {
        ('    ' * (($_.Length - $_.TrimStart(' ').Length) / 2)) + $_.TrimStart(' ')
    }) -join "`n"
}

function Update-EraCharacterTemplate($Definition, $Number, $Card, $Sheet) {
    $context = New-EraContext $Definition $Number $Card $Sheet
    $desired = Invoke-EraRules $context $config $traitCatalog $report
    if ($null -ne $Number -and $Sheet -and !$desired.Contains('personalityID')) {
        $profile = Get-EraGenericProfile $Sheet.talent
        if ($profile) { $desired.personalityID = "personality_era_generic_$profile" }
    }
    Merge-EraTemplate $Definition $desired $baseline $report
}

$changes = [ordered]@{}
if ($refreshExisting) {
    $observed = @{}
    foreach ($file in $files) {
        $raw = [IO.File]::ReadAllText($file.FullName)
        $def = $raw | ConvertFrom-Json -AsHashtable
        if ($def.baseID -cne $file.BaseName) { throw "Unexpected baseID in $file" }
        $number = $card = $sheet = $null
        if ($def.baseID -match '^era_duel_(\d+)$') {
            $number = [int]$Matches[1]
            $sheet = $sheets[$number]
            if ($characterCards.ContainsKey($number)) { $card = $characterCards[$number].Card }
            if (!$sheet) {
                Write-Warning "Missing ERA sheet $number; refreshing with non-CSV defaults."
            } else {
                foreach ($key in $sheet.talent.Keys) { $observed[$key]++ }
            }
        }
        $before = ConvertTo-Json -InputObject $def.Template -Depth 20 -Compress
        Update-EraCharacterTemplate $def $number $card $sheet
        if ($before -cne (ConvertTo-Json -InputObject $def.Template -Depth 20 -Compress)) {
            $text = Format-Definition $def
            $null = $text | ConvertFrom-Json -AsHashtable
            $changes[$file.FullName] = $text
        }
    }
}
if ($RefreshTemplatesOnly) {
    $updated = Format-EraBaseline $baseline
    if ($updated -cne $baselineText.Replace("`r`n","`n")) { $changes[$baselinePath] = $updated }
    $report
    $used = @(Get-EraTalentKeys $config.rules.when)
    $used += '2','10','11','12','13','14','20','21','22','23','24','26','27','28','29','30','37','62','86','90','91','117','191','192'
    Write-Output "Unmapped talent IDs (sheets): $(($observed.Keys | Sort-Object { [int]$_ } | Where-Object { $_ -notin $used } | ForEach-Object { 'T' + $_ + '(' + $observed[$_] + ')' }) -join ', ')"
    Write-Output "Checked $($files.Count) templates. Files to update including baseline: $($changes.Count)"
    if ($changes.Count -and $PSCmdlet.ShouldProcess($eraDuel, "Refresh $($changes.Count) files including ownership baseline")) {
        foreach ($path in $changes.Keys) { [IO.File]::WriteAllText($path,$changes[$path]) }
        if ($EditorOutput) { Write-Output 'MISTERA_CHANGED=1' }
    } elseif ($EditorOutput) { Write-Output 'MISTERA_CHANGED=0' }
    return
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

. "$PSScriptRoot/EraDuelImages.ps1"
$imageIndex = New-EraImageIndex $imageKeys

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
            # Expand only after the template's skip rules and still selection have run.
            foreach ($handler in $kept) {
                if (!$handler.Contains('Variants') -or !([string]$handler['$type']).StartsWith('PortraitManager+CharaPortrait_Image,')) { continue }
                foreach ($variant in $handler.Variants) {
                    if (!$variant.Contains('PortraitVariantData')) { continue }
                    $variant.PortraitVariantData = @(foreach ($entry in $variant.PortraitVariantData) {
                        Find-EraImage $imageIndex $entry -ExpandVariant
                    })
                }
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


# An existing definition's text with its Portrait block replaced by the template's (the Portrait block belongs to the
# template; the rest of the definition is kept), or $null when it is already the same. Validated before any write.
function Get-RefreshedDefinition([string]$path, $portrait) {
    # Build on any pending template changes so a portrait refresh cannot undo them.
    $raw = $changes[$path] ?? [IO.File]::ReadAllText($path)
    $definition = $raw | ConvertFrom-Json -AsHashtable
    $before = ConvertTo-Json -InputObject $definition['Portrait'] -Depth 20 -Compress
    if ($null -eq $portrait -or $portrait.Count -eq 0) { $definition.Remove('Portrait') } else { $definition['Portrait'] = $portrait }
    if ($before -ceq (ConvertTo-Json -InputObject $definition['Portrait'] -Depth 20 -Compress)) { return $null }
    $text = Format-Definition $definition
    try { $null = $text | ConvertFrom-Json } catch { throw "Refreshing $path would produce invalid JSON: $_" }
    return $text
}

# Apply only the planned fields and preserve other content, including hand-formatted effects.
function Set-EraCardMetadata([string]$raw, $entry) {
    $cardId = [int]$entry.Card.id
    $anchors = [regex]::Matches($raw, '"id"\s*:\s*' + $cardId + '\s*,')
    if ($anchors.Count -ne 1) { throw "Expected one card ID $cardId in $($entry.File)" }
    $start = $anchors[0].Index + $anchors[0].Length
    $line = $raw.LastIndexOf("`n", $anchors[0].Index) + 1
    $indent = [regex]::Match($raw.Substring($line), '^[ \t]*').Value
    $nl = if ($raw.Contains("`r`n")) { "`r`n" } else { "`n" }
    $insert = ''
    foreach ($pair in $entry.Fields.GetEnumerator()) {
        $value = ConvertTo-Json -InputObject $pair.Value -Compress
        if ($entry.Card.Contains($pair.Key)) {
            $pattern = [regex]::new('"' + $pair.Key + '"\s*:\s*(?:\[[\s\d,]*\]|"[^"]*"|null)')
            $m = $pattern.Match($raw, $start)
            if (!$m.Success -or $raw.Substring($start, $m.Index - $start) -match '"id"\s*:\s*\d+') {
                throw "Cannot safely update $($pair.Key) on card $cardId in $($entry.File)"
            }
            $raw = $raw.Remove($m.Index, $m.Length).Insert($m.Index, ('"' + $pair.Key + '": ' + $value))
        } else {
            $insert += $nl + $indent + '"' + $pair.Key + '": ' + $value + ','
        }
    }
    return $raw.Insert($start, $insert)
}

$charDefs = [Collections.Generic.List[hashtable]]::new()
$defPatches = [Collections.Generic.List[hashtable]]::new()
$cardLinks = [Collections.Generic.List[hashtable]]::new()
$newNames = @{ 'zh-cn' = [ordered]@{}; 'en-us' = [ordered]@{}; 'ja-jp' = [ordered]@{} }
$charactersSkipped = [Collections.Generic.List[string]]::new()
$unaccounted = [Collections.Generic.List[string]]::new()

$characterOf = @{}
$charactersWithArt = 0

foreach ($pair in $characterCards.GetEnumerator()) {
    $n = $pair.Key
    $card = $pair.Value.Card

    $folder = Join-Path $packs "eraocg_$n"
    if (![IO.Directory]::Exists($folder)) { continue }
    $icon = $null
    foreach ($ext in $imageExts) {
        if ([IO.File]::Exists((Join-Path $folder "eraocg_${n}_icon$ext"))) { $icon = "eraocg_$n/eraocg_${n}_icon$ext"; break }
    }
    $hasArt = (Test-HasUfufuArt $n) -or ($null -ne $icon)
    if ($hasArt) { $charactersWithArt++ }

    $assigned = $named.ContainsKey($n)
    $existingId = if ($assigned) { $named[$n] } else { "era_duel_$n" }
    $existingPath = Join-Path $eraDuel "$existingId.json"
    $exists = [IO.File]::Exists($existingPath)
    $recover = $assigned -and (Test-EraDefinitionRecovery $n $existingId $exists $hasArt $RefreshPortraitsOnly.IsPresent)
    if ($exists) {
        $portrait = (New-Definition $n $icon $null).Portrait
        $text = Get-RefreshedDefinition $existingPath $portrait
        if ($null -ne $text) { $defPatches.Add(@{ Path = $existingPath; Text = $text }) }
        foreach ($file in $script:lastUnaccounted) { $unaccounted.Add($file) }
    } elseif ($assigned -and !$recover) {
        $charactersSkipped.Add("$n (portrait not added: $existingId is not defined in EraDuel)")
    }

    if ($RefreshPortraitsOnly) { continue }
    if ($assigned -and !$recover) { $characterOf[$n] = $existingId; continue }
    if (!$hasArt -and !$exists) { continue }
    $baseId = "era_duel_$n"
    $definitionPath = $existingPath
    # Names for every unattached era_duel_<n>; only keys missing from the loc file are added, which also completes an interrupted run.
    $nameKey = "era_duel_${n}_name"
    $cardId = [int]$card.id
    foreach ($language in @('zh-cn', 'en-us')) {
        if ($cardNames[$language].ContainsKey($cardId)) { $newNames[$language][$nameKey] = $cardNames[$language][$cardId] }
    }
    $jaName = if ($sheets.ContainsKey($n)) { $sheets[$n].name }
    if ($jaName) { $newNames['ja-jp'][$nameKey] = $jaName }
    if ($exists) {
        # Generated before cards named their characters: attach the card to the existing definition.

        $characterOf[$n] = $baseId
        continue
    }
    $templateId = Get-TemplateId $card
    if ($null -eq $templateId) {
        $charactersSkipped.Add("$n (card $($card.id) has no gender, so the duel creates no character)")
        continue
    }
    $fallbackPath = Join-Path $eraDuel "$templateId.json"
    $fallback = ($changes[$fallbackPath] ?? [IO.File]::ReadAllText($fallbackPath)) | ConvertFrom-Json -AsHashtable
    $definition = New-Definition $n $icon $fallback
    # Strip inherited generated defaults before applying the numbered character's rules.
    $inherited = $baseline[$templateId] ?? @{}
    $baseline[$baseId] = $inherited
    Update-EraCharacterTemplate $definition $n $card $sheets[$n]
    foreach ($file in $script:lastUnaccounted) { $unaccounted.Add($file) }
    $json = Format-Definition $definition
    $null = $json | ConvertFrom-Json
    $hasPortrait = $definition.Contains('Portrait') -and ($definition.Portrait.Contains('portraitPriorityList') -or $definition.Portrait.Contains('useGlobalHandler'))
    $charDefs.Add(@{ Path = $definitionPath; Json = $json; Portrait = $hasPortrait })
    if ($recover) { Write-Output "  Missing assigned definition planned for generation: $baseId" }

    $characterOf[$n] = $baseId
}

$templatePaths = @($changes.Keys)
# Attach only the primary character. Secondary numbers get their own definition, never
# a second eraCharacter property on the same card. Linked cards (eraLinks / eraSourceLinks)
# inherit from the canonical card that declares eraCharacter for that character/identity.
# Plan each file before any writes.
if (!$RefreshPortraitsOnly) {
    $missing = [Collections.Generic.SortedSet[int]]::new()
    foreach ($entry in $allCards) {
        $card = $entry.Card
        $n = $entry.Primary
        if ($n -le 0 -or $card.id -le 0) { continue }
        foreach ($slot in $entry.SourceSlots) {
            $key = Get-Character $slot
            if (!$characterOf.ContainsKey($key)) { [void]$missing.Add($key) }
        }
        if (!$characterOf.ContainsKey($n)) { continue }
        if ($card['eraCharacter']) { continue }
        if ($attached.ContainsKey($entry.Identity) -and $attached[$entry.Identity] -ne $characterOf[$n]) {
            $diagnostics.Add("card $($card.id) already shares identity with $($attached[$entry.Identity]), skipping $($characterOf[$n])")
            continue
        }
        $hasLinks = (@($card['eraLinks'] | Where-Object { $_ -gt 0 }).Count -gt 0) -or ($entry.SourceSlots.Count -gt 0)
        if ($hasLinks -and ($attached.ContainsKey($entry.Identity) -or $named.ContainsKey($n))) {
            continue
        }
        $entry.Fields['eraCharacter'] = $characterOf[$n]
        $attached[$entry.Identity] = $characterOf[$n]
        $named[$n] = $characterOf[$n]
        $cardLinks.Add(@{ Path = $entry.File; Id = [int]$card.id; BaseId = $characterOf[$n] })
    }
    if ($missing.Count) { $diagnostics.Add("No generated character for source links: $($missing -join ', ')") }
    foreach ($group in $allCards | Where-Object { $_.Fields.Count } | Group-Object File) {
        $raw = [IO.File]::ReadAllText($group.Name)
        foreach ($entry in $group.Group) { $raw = Set-EraCardMetadata $raw $entry }
        $null = ConvertFrom-Json -InputObject $raw -AsHashtable
        $changes[$group.Name] = $raw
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

if ($RefreshTemplates) {
    Write-Output "Checked $($files.Count) existing templates. Templates to update: $($templatePaths.Count)"
    foreach ($path in $templatePaths) { Write-Output "  $([IO.Path]::GetFileName($path))" }
}
if (!$RefreshPortraitsOnly) {
    if ($EditorOutput) { $report | Where-Object { $_ -match 'preserved custom| replaces ' } }
    else { $report }
}
Write-Output "Characters needed by ERAOCG cards: $($characterCards.Count) (with UFUFU or FACE art: $charactersWithArt)"
Write-Output "Character definitions to generate: $($charDefs.Count) ($(@($charDefs | Where-Object { $_.Portrait }).Count) with portraits) | cards to attach: $($cardLinks.Count) | names to add: $addedNames"
Write-Output "Existing definitions whose Portrait block is refreshed from the template: $($defPatches.Count)"
foreach ($item in $defPatches) { Write-Output "  $([IO.Path]::GetFileName($item.Path))" }
foreach ($line in $charactersSkipped) { Write-Output "  Not generated: $line" }
Write-Output "Source link updates: $sourceUpdates"
foreach ($link in $cardLinks) { Write-Output "  card $($link.Id) -> $($link.BaseId) ($([IO.Path]::GetFileName($link.Path)))" }
foreach ($line in $diagnostics) { Write-Warning $line }
if ($unaccounted.Count) {
    Write-Output "UNHANDLED assets (installed, read by no handler of the character): $($unaccounted.Count)"
    foreach ($group in $unaccounted | Group-Object { $m = [regex]::Match([IO.Path]::GetFileName($_), '^\d+_(?<c>.+?)(?:[ _]?\(?\d+\)?)?\.\w+$'); if ($m.Success) { $m.Groups['c'].Value.ToUpperInvariant() } else { [IO.Path]::GetFileName($_) } } | Sort-Object Count -Descending) {
        Write-Output ("  {0,-12} {1,4} files: {2}" -f $group.Name, $group.Count, (($group.Group | Select-Object -First 4) -join ', ') + $(if ($group.Count -gt 4) { ' ...' } else { '' }))
    }
}

foreach ($item in $defPatches) { $changes[$item.Path] = $item.Text }
if ($RefreshTemplates -or $charDefs.Count) {
    $updated = Format-EraBaseline $baseline
    if ($updated -cne $baselineText.Replace("`r`n","`n")) { $changes[$baselinePath] = $updated }
}
if ($charDefs.Count -eq 0 -and $cardLinks.Count -eq 0 -and $changes.Count -eq 0 -and $addedNames -eq 0) {
    Write-Output "Duel characters are already up to date."
    if ($EditorOutput) { Write-Output 'MISTERA_CHANGED=0' }
    return
}

if ($PSCmdlet.ShouldProcess($eraDuel, "Generate $($charDefs.Count) characters, refresh $($changes.Count) files, attach $($cardLinks.Count) cards to their characters, add $addedNames names")) {
    foreach ($item in $charDefs) {
        [IO.File]::WriteAllText($item.Path, $item.Json, [Text.UTF8Encoding]::new($false))
        Write-Output "Generated $($item.Path)"
    }
    foreach ($path in $changes.Keys) { [IO.File]::WriteAllText($path,$changes[$path]) }
    if ($defPatches.Count) { Write-Output "Refreshed the Portrait block of $($defPatches.Count) definitions" }

    if ($cardLinks.Count) { Write-Output "Attached $($cardLinks.Count) cards to their characters" }
    if ($addedNames -gt 0) {
        [IO.File]::WriteAllText($generatedLoc, ($locObject | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
        Write-Output "Added $addedNames names to $generatedLoc"
    }
    if ($EditorOutput) { Write-Output 'MISTERA_CHANGED=1' }
} elseif ($EditorOutput) { Write-Output 'MISTERA_CHANGED=0' }
