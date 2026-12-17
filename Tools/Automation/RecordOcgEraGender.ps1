# Emits markdown sections recording the OCG eraGender assignments.
# 1) Docs/ERAOCG_CardGender.md - appends an upstream-ID <-> MistERA-ID mapping table.
# 2) Data/Cards/ERAOCG_nsfw/ADAPTATIONS.md - inserts a module section before the <details> manifest.
$ErrorActionPreference = "Stop"
$root = Join-Path $PSScriptRoot "..\.."

$verify = Get-Content (Join-Path $root "Tools/Automation/MatchOcgEraGender_verify.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$report = Get-Content (Join-Path $root "Tools/Automation/MatchOcgEraGender_report.json") -Raw -Encoding UTF8 | ConvertFrom-Json

$rows = @()
foreach ($v in ($verify | Where-Object { $_.decision -eq "exact" })) {
    $rows += [pscustomobject]@{ Id = "$($v.id)"; Name = $v.name; UpId = $v.upId; UpName = $v.upName
        Gender = $v.gender; Basis = "official JP name + stats" }
}
$manual = @(
    [pscustomobject]@{ Id = "51522296"; Name = "Dogmatika Alba Zoa"; UpId = "50150"; UpName = "ドラグマのアルバ・ゾア（凶導の白き天底）"; Gender = "Male"; Basis = "ERB filename 凶導の白き天底 + stats" },
    [pscustomobject]@{ Id = "81497285"; Name = "Lady Labrynth of the Silver Castle"; UpId = "12110"; UpName = "レディ・オブ・ザ・ラビュリンス（迷宮城の白銀姫）"; Gender = "Female"; Basis = "ERB filename 迷宮城の白銀姫 + stats" },
    [pscustomobject]@{ Id = "53971455"; Name = "Despian Luluwalilith"; UpId = "41881"; UpName = "デスピアン・ルルワリリス（赫聖の妖騎士）"; Gender = "Female"; Basis = "ERB filename 赫聖の妖騎士 + stats" }
)
$rows += $manual
$rows = $rows | Sort-Object { [long]$_.Id }

$fileMap = @{}
foreach ($m in $report.unique + $report.ambiguous) { $fileMap["$($m.id)"] = $m.file }

# --- 1) Docs/ERAOCG_CardGender.md mapping section ---
$docPath = Join-Path $root "Docs/ERAOCG_CardGender.md"
$doc = Get-Content $docPath -Raw -Encoding UTF8
if ($doc -notmatch 'MistERA OCG 対照表') {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('## MistERA OCG 対照表 (2026-12-16 eraGender割当済)')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('下記の MistERA OCG カードには本表の上流行別を `eraGender` として反映済み。照合は公式 JP 名（ygocdb `jp_name`）＋属性/種族/レベル/攻/守。 upstream カ名が公式名と異なる case は（）内に公式名を併記。')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('**対応なし（誤一致注意）**: `レッドアイズ・ブラック・ドラコ` 8000 系（`レッドドラコ` サブフォルダ）は eraOCG2 の女性化オリジナル変種であり、本家 `21350_レッドアイズ・ブラック・ドラゴン` 等とは別カード → MistERA `74677422` Red-Eyes Black Dragon / `31733941` Red-Eyes Toon Dragon は割当なし。 `6033 風紀委員会 アコ` はブルアカオリジナル（ stats が一致するだけ）→ MistERA `93860227` Necroquip Princess は割当なし。 `アクセルシンクロ・スターダスト・ドラゴン`(30983281), `白銀の城の狂時計`(2511), `シャドール・リザード`(30328508) は upstream に性別定義なし。')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('| MistERA ID | MistERA カ名 | upstream ID | upstream カ名 | 性別 | ファイル |')
    [void]$sb.AppendLine('|---:|---|---:|---|---|---|')
    foreach ($r in $rows) {
        [void]$sb.AppendLine("| $($r.Id) | $($r.Name) | $($r.UpId) | $($r.UpName) | $($r.Gender) | $($fileMap[$r.Id]) |")
    }
    Set-Content -Path $docPath -Value ($doc + $sb.ToString()) -Encoding UTF8 -NoNewline
    Write-Host "Docs/ERAOCG_CardGender.md: mapping section appended"
} else { Write-Host "Docs/ERAOCG_CardGender.md: section already present" }

# --- 2) ADAPTATIONS.md module section (insert before <details>) ---
$adaPath = Join-Path $root "Data/Cards/ERAOCG_nsfw/ADAPTATIONS.md"
$ada = Get-Content $adaPath -Raw -Encoding UTF8
if ($ada -notmatch 'OCG Card `eraGender` Assignments') {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('---')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('## Module X — OCG Card `eraGender` Assignments (75 Cards, upstream `02.CARDS` 性別)')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('Source: upstream eraOCG2 `ERB\10.デュエル関連\02.CARDS` per-card `CASE "性別"` definitions, full scan in `Docs/ERAOCG_CardGender.md` (4584 valid rows). Matching: attribute/race/level/ATK/DEF + official JP card name (ygocdb `jp_name`).')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('**Rejected look-alikes** (documented so future scans skip them): upstream `8000`/`18000`/`21356`/`48000`/`50752`/`50755` `レッドドラコ` variants are eraOCG2 feminized originals, distinct from the real ungended Red-Eyes family (`21350` etc.) — MistERA `74677422` Red-Eyes Black Dragon and `31733941` Red-Eyes Toon Dragon stay genderless. Upstream `6033 風紀委員会 アコ` is a Blue Archive original sharing Necroquip Princess stats — `93860227` stays genderless. No upstream gender exists for `30983281` Accel Synchro Stardust Dragon, `2511` Labrynth Cooclock, `30328508` Shaddoll Squamata.')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('| MistERA Card (OCG id) | Upstream eraOCG2 Card (upstream id) | Upstream `性別` | MistERA `eraGender` | Verification |')
    [void]$sb.AppendLine('|---|---|---|---|---|')
    foreach ($r in $rows) {
        [void]$sb.AppendLine(('| {0} ({1}) | {2} ({3}) | {4} | {5} | {6} |' -f $r.Name, $r.Id, $r.UpName, $r.UpId, $r.Gender, $r.Gender, $r.Basis))
    }
    [void]$sb.AppendLine()
    $idx = $ada.IndexOf('<details>')
    if ($idx -lt 0) { $ada = $ada + $sb.ToString() }
    else { $ada = $ada.Insert($idx, $sb.ToString()) }
    Set-Content -Path $adaPath -Value $ada -Encoding UTF8 -NoNewline
    Write-Host "ADAPTATIONS.md: module section inserted"
} else { Write-Host "ADAPTATIONS.md: section already present" }
