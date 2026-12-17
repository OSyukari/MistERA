# Inserts "eraGender" into MistERA OCG card definitions (Data/Cards/OCG).
# Sources: Tools/Automation/MatchOcgEraGender_verify.json (decision=exact)
# plus a small manual-verification set (upstream ERB filename confirms identity).
# Anchor: the unique '"id": <id>,' line of each card object; eraGender is
# inserted directly after it. Idempotent: an existing eraGender inside the
# same object header is checked (and corrected) instead of duplicated.
$ErrorActionPreference = "Stop"
$root = Join-Path $PSScriptRoot "..\.."

$verify = Get-Content (Join-Path $root "Tools/Automation/MatchOcgEraGender_verify.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$assignments = @{}
foreach ($v in $verify | Where-Object { $_.decision -eq "exact" }) { $assignments["$($v.id)"] = @{ gender = $v.gender; upId = $v.upId; upName = $v.upName } }

# Manual: identity confirmed by upstream ERB filename (official JP name), not カ名 column
$manual = @{
    "51522296" = @{ gender = "Male";   upId = "50150"; upName = "凶導の白き天底（ドラグマのアルバ・ゾア）" }
    "81497285" = @{ gender = "Female"; upId = "12110"; upName = "迷宮城の白銀姫（レディ・オブ・ザ・ラビュリンス）" }
    "53971455" = @{ gender = "Female"; upId = "41881"; upName = "赫聖の妖騎士（デスピアン・ルルワリリス）" }
}
foreach ($k in $manual.Keys) { $assignments[$k] = $manual[$k] }

# Load card file map from the match report (id -> file)
$report = Get-Content (Join-Path $root "Tools/Automation/MatchOcgEraGender_report.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$fileMap = @{}
foreach ($m in $report.unique + $report.ambiguous) { $fileMap["$($m.id)"] = $m.file }

$byFile = @{}
foreach ($id in $assignments.Keys) {
    if (-not $fileMap.ContainsKey($id)) { throw "No file known for card $id" }
    if (-not $byFile.ContainsKey($fileMap[$id])) { $byFile[$fileMap[$id]] = New-Object System.Collections.Generic.List[object] }
    $byFile[$fileMap[$id]].Add([pscustomobject]@{ Id = $id; A = $assignments[$id] })
}

function Find-ObjectEnd([string]$raw, [int]$anchorEnd) {
    $nextId = [regex]::Match($raw.Substring($anchorEnd), '\n\s+"id": \d+,')
    $abil = $raw.IndexOf('"abilities"', $anchorEnd)
    $ref = $raw.IndexOf('"references"', $anchorEnd)
    $recipe = $raw.IndexOf('"recipe"', $anchorEnd)
    $cands = @()
    if ($nextId.Success) { $cands += $anchorEnd + $nextId.Index }
    foreach ($m in @($abil, $ref, $recipe)) { if ($m -ge 0) { $cands += $m } }
    if ($cands.Count -eq 0) { return $raw.Length }
    return ($cands | Measure-Object -Minimum).Minimum
}

$inserted = 0
foreach ($fileName in $byFile.Keys) {
    $path = Join-Path (Join-Path $root "Data/Cards/OCG") $fileName
    for ($attempt = 1; $attempt -le 5; $attempt++) {
        try {
            $raw = Get-Content $path -Raw -Encoding UTF8
            foreach ($item in $byFile[$fileName]) {
                $anchor = '"id": ' + $item.Id + ','
                $count = ([regex]::Matches($raw, [regex]::Escape($anchor))).Count
                if ($count -ne 1) { throw "Anchor for $($item.Id) in $fileName matched $count times" }
                $idx = $raw.IndexOf($anchor)
                $indentEnd = $raw.LastIndexOf("`n", $idx)
                $indent = $raw.Substring($indentEnd + 1, $idx - $indentEnd - 1)
                $objEnd = Find-ObjectEnd $raw ($idx + $anchor.Length)
                $region = $raw.Substring($idx, $objEnd - $idx)
                $existing = [regex]::Match($region, '"eraGender":\s*"(\w+)"')
                if ($existing.Success) {
                    if ($existing.Groups[1].Value -ne $item.A.gender) {
                        $regionNew = $region.Remove($existing.Index, $existing.Length).Insert($existing.Index, '"eraGender": "' + $item.A.gender + '"')
                        $raw = $raw.Remove($idx, $region.Length).Insert($idx, $regionNew)
                    }
                    continue
                }
                $lineEnd = $raw.IndexOf("`n", $idx)
                $newLine = "${indent}`"eraGender`": `"$($item.A.gender)`",`n"
                $raw = $raw.Substring(0, $lineEnd + 1) + $newLine + $raw.Substring($lineEnd + 1)
                $inserted++
            }
            Set-Content -Path $path -Value $raw -Encoding UTF8 -NoNewline
            break
        } catch {
            if ($attempt -eq 5) { throw }
            if ($_.Exception.Message -notmatch "another process") { throw }
            Write-Host "$fileName locked, retrying ($attempt/5)..."
            Start-Sleep -Seconds 5
        }
    }
}
Write-Host "Inserted eraGender into $inserted cards across $($byFile.Count) files"
