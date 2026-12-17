# Matches MistERA OCG cards (Data/Cards/OCG) that lack eraGender against the
# upstream eraOCG2 gender scan (Docs/ERAOCG_CardGender.md).
# Match key: attribute + race + level + atk + def (+ type family for disambiguation).
# Outputs a JSON report listing Unique / Ambiguous / Unmatched cards.
param(
    [string]$DocPath = "Docs/ERAOCG_CardGender.md",
    [string]$CardsDir = "Data/Cards/OCG",
    [string]$OutPath = "Tools/Automation/MatchOcgEraGender_report.json"
)

$ErrorActionPreference = "Stop"

$raceMap = @{
    "戦士族" = "Warrior"; "魔法使い族" = "Spellcaster"; "天使族" = "Fairy"
    "悪魔族" = "Fiend"; "アンデット族" = "Zombie"; "機械族" = "Machine"
    "岩石族" = "Rock"; "恐竜族" = "Dinosaur"; "魚族" = "Fish"
    "海竜族" = "Sea Serpent"; "爬虫類族" = "Reptile"; "獣族" = "Beast"
    "獣戦士族" = "Beast-Warrior"; "鳥獣族" = "Winged Beast"; "昆虫族" = "Insect"
    "植物族" = "Plant"; "ドラゴン族" = "Dragon"; "雷族" = "Thunder"
    "炎族" = "Pyro"; "水族" = "Aqua"; "サイバー族" = "Cyberse"
    "サイキック族" = "Psychic"; "幻竜族" = "Wyrm"; "創造神族" = "Creator God"
    "幻神獣族" = "Divine-Beast"
}
$attrMap = @{
    "闇属性" = "DARK"; "光属性" = "LIGHT"; "地属性" = "EARTH"
    "水属性" = "WATER"; "炎属性" = "FIRE"; "風属性" = "WIND"; "神属性" = "DIVINE"
}
$genderMap = @{
    "牝性" = "Female"; "雌性" = "Female"; "雄性" = "Male"; "牡性" = "Male"
    "無性" = "Genderless"; "ふたなり" = "Futanari"
}
$typeFamily = @{
    "通常モン" = "Normal"; "効果モン" = "Effect"; "融合" = "Fusion"
    "儀式" = "Ritual"; "シンクロ" = "Synchro"; "エクシーズ" = "Xyz"
    "リンク" = "Link"; "トゥーン" = "Toon"; "スピリット" = "Spirit"
    "ユニオン" = "Union"; "双子" = "Gemini"; "ペナ" = "Pendulum"
}

$docFull = Join-Path $PSScriptRoot/../../ $DocPath
$lines = Get-Content $docFull -Encoding UTF8

$upstream = @()
foreach ($line in $lines) {
    if ($line -notmatch '^\|\s*(\d+)\s*\|([^|]*)\|([^|]*)\|([^|]*)\|([^|]*)\|([^|]*)\|([^|]*)\|\s*(-?\d+)\s*\|\s*(-?\d+)\s*\|') { continue }
    $upId = $Matches[1].Trim()
    $name = $Matches[2].Trim()
    $genderRaw = $Matches[3].Trim()
    $kind = $Matches[4].Trim()
    $attrRaw = $Matches[5].Trim()
    $raceRaw = $Matches[6].Trim()
    $levelRaw = $Matches[7].Trim()
    $atk = [int]$Matches[8]
    $def = [int]$Matches[9]

    $gender = $null
    foreach ($k in $genderMap.Keys) { if ($genderRaw -eq $k) { $gender = $genderMap[$k]; break } }
    $attr = if ($attrMap.ContainsKey($attrRaw)) { $attrMap[$attrRaw] } else { $null }
    $race = if ($raceMap.ContainsKey($raceRaw)) { $raceMap[$raceRaw] } else { $null }
    $lvl = $null
    if ($levelRaw -match '\d+') { $lvl = [int]($Matches[0]) }

    if (-not $gender) { continue }   # dynamic or anomalous rows handled separately
    if (-not $attr -or -not $race -or $null -eq $lvl) { continue }

    $family = $null
    foreach ($k in $typeFamily.Keys) { if ($kind -like "*$k*") { $family = $typeFamily[$k]; break } }

    $upstream += [pscustomobject]@{
        UpId = $upId; Name = $name; Gender = $gender; Family = $family
        Attribute = $attr; Race = $race; Level = $lvl; Atk = $atk; Def = $def
    }
}

# Index upstream rows by match key
$index = @{}
foreach ($u in $upstream) {
    $key = "$($u.Attribute)|$($u.Race)|$($u.Level)|$($u.Atk)|$($u.Def)"
    if (-not $index.ContainsKey($key)) { $index[$key] = New-Object System.Collections.Generic.List[object] }
    $index[$key].Add($u)
}

$cardsFull = Join-Path $PSScriptRoot/../../ $CardsDir
$report = [ordered]@{ unique = @(); ambiguous = @(); unmatched = @(); counts = @{} }
$total = 0; $haveGender = 0

Get-ChildItem $cardsFull -Filter *.json | ForEach-Object {
    $file = $_
    $json = Get-Content $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($modName in $json.Cards.modules.PSObject.Properties.Name) {
        foreach ($card in $json.Cards.modules.$modName.data) {
            if ($card.type -notlike "*Monster*") { continue }
            $total++
            if ($card.PSObject.Properties.Name -contains "eraGender") { $haveGender++; continue }
            if ($null -eq $card.atk -or $null -eq $card.def -or $null -eq $card.level) {
                $report.unmatched += [pscustomobject]@{ id = $card.id; name = $card.name; file = $file.Name; reason = "missing stats" }
                continue
            }
            $key = "$($card.attribute)|$($card.race)|$($card.level)|$($card.atk)|$($card.def)"
            if (-not $index.ContainsKey($key)) {
                $report.unmatched += [pscustomobject]@{ id = $card.id; name = $card.name; file = $file.Name; reason = "no upstream row" }
                continue
            }
            $cands = $index[$key]
            if ($cands.Count -eq 1) {
                $c = $cands[0]
                $report.unique += [pscustomobject]@{ id = $card.id; name = $card.name; file = $file.Name
                    gender = $c.Gender; upId = $c.UpId; upName = $c.Name; upFamily = $c.Family
                    cardType = $card.type }
            } else {
                $genders = ($cands | ForEach-Object { "$($_.UpId):$($_.Name):$($_.Gender)" }) -join "; "
                $report.ambiguous += [pscustomobject]@{ id = $card.id; name = $card.name; file = $file.Name
                    candidates = $genders; cardType = $card.type }
            }
        }
    }
}

$report.counts = [ordered]@{ totalMonsters = $total; alreadyHaveGender = $haveGender
    unique = $report.unique.Count; ambiguous = $report.ambiguous.Count; unmatched = $report.unmatched.Count }
$outFull = Join-Path $PSScriptRoot/../../ $OutPath
$report | ConvertTo-Json -Depth 5 | Set-Content $outFull -Encoding UTF8
Write-Host "Upstream rows indexed: $($upstream.Count) (unique keys: $($index.Count))"
$report.counts | Format-List
