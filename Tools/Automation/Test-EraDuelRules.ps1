#Requires -Version 7.2
# Read-only, no ERA installation required.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path "$PSScriptRoot/../..").ProviderPath
. "$root/Tools/EraDuelRules.ps1"
# HAN_KOJO_AUTO_SELECT starts at profile 7, then replaces only on a strict win.
$examples = @(
    @{'24'=1;'12'=-1}, @{'13'=1;'24'=1}, @{'11'=-1;'14'=-1},
    @{'10'=1;'13'=1;'191'=4}, @{'62'=1}, @{'117'=1;'10'=1},
    @{'30'=1}, @{'12'=1}, @{'24'=-1}, @{'14'=1}, @{'22'=1}, @{'91'=1}
)
for ($i = 0; $i -lt $examples.Count; $i++) {
    if ((Get-EraGenericProfile $examples[$i]) -ne ($i + 1)) { throw "Wrong profile for example $i" }
}
if ((Get-EraGenericProfile @{'2'=1}) -ne 7 -or (Get-EraGenericProfile @{'2'=2}) -or
    (Get-EraGenericProfile @{'192'=15;'14'=1}) -ne 15 -or (Get-EraGenericProfile @{'24'=1}) -ne 1) {
    throw 'Default, exclusion, explicit profile or tie ordering changed'
}
$catalog = Get-EraTraitCatalog $root
$config = Get-Content "$root/Tools/Templates/EraDuelCharacterRules.json" -Raw | ConvertFrom-Json -AsHashtable
$report = [Collections.Generic.List[string]]::new()
$def = @{baseID='era_duel_2000'; race='humanRace_human'; Template=@{Appearance='Female'; personalityID='personality_default'}}
$ctx = New-EraContext $def 2000 @{race='Warrior'} @{talent=@{'13'=1;'100'=0;'121'=0}}
function Get-Fixture { Invoke-EraRules $ctx $config $catalog $report }
if (!(Test-EraCondition $ctx @{all=@(@{number=2000; cardRace='Warrior'},@{talent=@{'121'=@{exists=$true;lte=0}}});not=@{flag=@{'420'=@{exists=$true}}}})) {
    throw 'Combined condition failed'
}
$a = Get-Fixture
if ($a.Height -lt 150 -or $a.Height -gt 169 -or $a.traits_body_sex[0] -notin 'trait_Size_B_C','trait_Size_B_D' -or
    $a.traits[0] -ne 'trait_SelfEsteem_high' -or $a.initialInventory.Count -ne 6) { throw 'Explicit zero, traits or outfit failed' }
$ctx.talent.Remove('121')
if ((Get-Fixture).Contains('traits_body_sex')) { throw 'Missing talent became zero' }
$sizes = @{
    '-3' = 'none'
    '-2' = 'AAA','AA'
    '-1' = 'A','B'
    '0' = 'C','D'
    '1' = 'E','F','G'
    '2' = 'H'
    '3' = 'I'
    '4' = 'J'
    '5' = 'J'
    '6' = 'J'
}
foreach ($tier in -3..6) {
    $ctx.talent['121'] = $tier
    $actual = (Get-Fixture).traits_body_sex
    $expected = $sizes["$tier"] | ForEach-Object { "trait_Size_B_$_" }
    if ($actual.Count -ne 1 -or $actual[0] -cnotin $expected) { throw "Wrong size for talent 121 = $tier ($actual)" }
}
$ctx.talent['121'] = 1
$ctx.flag['420'] = 16700
$b = Get-Fixture
if ($b.Height -ne 167 -or $b.traits_body_sex[0] -notin 'trait_Size_B_E','trait_Size_B_F','trait_Size_B_G') { throw 'Height precedence or size mapping failed' }
$ctx.flag.Clear()
$ctx.talent['121'] = 0
if (($a | ConvertTo-Json -Depth 10) -cne ((Get-Fixture) | ConvertTo-Json -Depth 10)) { throw 'Unstable generation' }
$contextMale = New-EraContext @{baseID='era_duel_human_Male';race='humanRace_human';Template=@{Appearance='Male'}} $null $null $null
$male = Invoke-EraRules $contextMale $config $catalog $report
if ($male.Count -ne 2 -or $male.initialInventory.Count -ne 5 -or 'clothing_inner_pants' -notin $male.initialInventory.ID) { throw 'Male fallback failed' }
$fallback = @{baseID='era_duel_human_Male';Template=@{Appearance='Male'}}
Merge-EraTemplate $fallback $male @{} $report
if ($fallback.Template.Weight -notin (47..58)) { throw 'Weight must use the 162 cm fallback' }
foreach ($height in 17,50,100,130,163,200,350) {
    $body = @{Height=$height}
    $kg = Get-EraWeight $body $a.Weight
    $factor = ($height / 100.0) * ($height / 100.0)
    if ($height -lt 100) { $factor *= $height / 100.0 }
    if ($height -gt 200) { $factor *= $height / 200.0 }
    if ($kg -lt [Math]::Max(1.0,[Math]::Round(18*$factor)) -or $kg -gt [Math]::Max(1.0,[Math]::Round(22*$factor,[MidpointRounding]::AwayFromZero)) -or
        $kg -ne (Get-EraWeight $body $a.Weight)) { throw "Bad repeatable weight at $height cm" }
}
$tie = @{seed='giant';percent=13;fromHeight=@{indexTenths=@(192,192);normalHeightCm=@(100,200)}}
if ((Get-EraWeight @{Height=250} $tie) -ne 170) { throw '169.5 kg must round to 170' }
$weightDef = @{baseID='era_duel_2000';Template=@{Height=200}}
$ownership = @{}
Merge-EraTemplate $weightDef $a $ownership $report
$normal = $weightDef.Template.Weight
if ($normal -notin (72..88)) { throw 'Did not use hand-edited height' }
foreach ($build in 'muscular','slender') {
    $weightDef.Template.traits_body = @("trait_BodyType_$build")
    Merge-EraTemplate $weightDef $a $ownership $report
    $delta = $weightDef.Template.Weight - $normal
    if (($build -eq 'muscular' -and $delta -notin (7..18)) -or ($build -eq 'slender' -and $delta -notin (-9..-3))) { throw "Wrong modifier for $build" }
}
foreach ($tier in 1..5) {
    $ctx.talent['120'] = $tier
    Merge-EraTemplate $weightDef (Get-Fixture) $ownership $report
    if ([Math]::Abs($weightDef.Template.Weight - $normal * (1 + $tier / 10.0)) -gt 1.25) { throw "Wrong heavier build tier $tier" }
}
$ctx.talent.Remove('120')
$config.overrides['2000'] = @{set=@{Weight=77}}
Merge-EraTemplate $weightDef (Get-Fixture) $ownership $report
if ($weightDef.Template.Weight -ne 77) { throw 'Explicit weight ignored' }
$weightDef.Template.Weight = 64
Merge-EraTemplate $weightDef $a $ownership $report
if ($weightDef.Template.Weight -ne 64) { throw 'Manual weight overwritten' }
$config.overrides['2000'] = [ordered]@{
    set=@{Height=174;personalityID='fixture'}
    setTrait=@{trait_SelfEsteem='trait_SelfEsteem_low'}
    removeInventory=@('clothing_inner_skirt')
    addInventory=@(@{ID='clothing_inner_pants'})
    removeTrait=@('trait_SelfEsteem_low')
    addTrait=@('trait_SelfEsteem_high')
}
$c = Get-Fixture
if ($c.Height -ne 174 -or $c.traits.Count -ne 1 -or $c.traits[0] -ne 'trait_SelfEsteem_high' -or
    'clothing_inner_skirt' -in $c.initialInventory.ID -or 'clothing_inner_pants' -notin $c.initialInventory.ID) { throw 'Override failed' }
$previous = @{}
$config.overrides['2000'] = @{ addTrait = @('trait_Size_B_D','trait_Size_B_E') }
try {
    $null = Get-Fixture
    throw 'Exclusive trait conflict was accepted'
} catch {
    if ($_.Exception.Message -notlike '*conflicting exclusive trait*') { throw }
}
Merge-EraTemplate $def $c $previous $report
if ($def.Template.personalityID -ne 'fixture') { throw 'Inherited default blocked override' }
$def.Template.initialInventory = @(@{ID='custom'})
$def.Template.Remove('traits')
Merge-EraTemplate $def $a $previous $report
if ($def.Template.initialInventory[0].ID -ne 'custom' -or $def.Template.Contains('traits') -or
    $def.Template.Height -ne $a.Height -or $def.Template.personalityID -ne 'personality_default') { throw 'Refresh damaged hand edits or stale defaults' }
$def.Template.Height = 167
Merge-EraTemplate $def $b $previous $report
Merge-EraTemplate $def $a $previous $report
if ($def.Template.Height -ne $a.Height) { throw 'Interrupted update lost ownership' }

$items = @{}
foreach ($path in 'ItemDefs/ArmorDefs.json','ItemDefs/ArmorDefs_nsfw.json','FactionDefs/JP_World/Items/Clothing/Shop_AoyamaMens_mens.json') {
    $itemsData = Get-Content "$root/Data/$path" -Raw | ConvertFrom-Json -AsHashtable
    foreach ($item in $itemsData.Items.list) {
        foreach ($comp in $item.itemComps_Template) {
            if ($comp.compType -eq 'ItemComponent_Equippable') { $items[$item.id] = $comp.comp_Equippable }
        }
    }
}
foreach ($outfit in $a,$male) {
    $slots = @{}
    foreach ($item in $outfit.initialInventory) {
        $equip = $items[$item.ID]
        if (!$equip) { throw "Missing equippable $($item.ID)" }
        foreach ($slot in $equip.equipSlot) {
            $key = "$($equip.equipLayer)/$slot"
            if ($slots[$key] -and $slots[$key] -ne $item.ID) { throw "Conflicting equipment at $key" }
            $slots[$key] = $item.ID
        }
    }
}
$baseline = Get-Content "$root/Tools/Templates/EraDuelGenerated.json" -Raw | ConvertFrom-Json -AsHashtable
$profiles = (Get-Content "$root/Data/Personality/EraDuelProfiles.json" -Raw | ConvertFrom-Json -AsHashtable).Character_Personalities.list
foreach ($number in 1..15) {
    $entry = @($profiles | Where-Object id -eq "personality_era_generic_$number")
    if ($entry.Count -ne 1 -or $entry[0].fallbackID -ne 'personality_default') { throw "Missing generic profile $number or default fallback" }
}
foreach ($id in $baseline.Keys) {
    $file = Get-Content "$root/Data/FactionDefs/Others_nsfw/EraDuel/$id.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($file.Template.personalityID -like 'personality_era_*' -and $file.Template.personalityID -notin $profiles.id) {
        throw "$id references unknown ERA personality $($file.Template.personalityID)"
    }
    if ($id -in 'era_duel_2110','era_duel_6012' -and
        ('trait_Size_B_I' -cnotin $baseline[$id].traits_body_sex -or 'trait_Size_B_I' -cnotin $file.Template.traits_body_sex)) {
        throw "Missing tier 3 size for $id"
    }
    if (!$file.Template.initialInventory.Count) { throw "Missing outfit for $id" }
    if ($file.Template['Weight'] -isnot [long] -or $file.Template.Weight -lt 1) { throw "Invalid weight for $id" }
    foreach ($key in $baseline[$id].Keys) {
        if ((ConvertTo-Json -InputObject $file.Template[$key] -Depth 20) -cne (ConvertTo-Json -InputObject $baseline[$id][$key] -Depth 20)) {
            Write-Output "$id custom $key"
        }
    }
}
Write-Output "ERA rule checks passed. Verified $($baseline.Count) template inventories and weights."
