param(
    [string]$OutFile = 'Docs/ERAOCG_CardGender.md'
)
$ErrorActionPreference = 'Stop'

$root = 'D:\Era Repository\[本体]eraOCG2\ERB\10.デュエル関連\02.CARDS'

function Read-ErbText([string]$path) {
    $bytes = [System.IO.File]::ReadAllBytes($path)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        return [Text.Encoding]::UTF8.GetString($bytes, 3, $bytes.Length - 3)
    }
    # Detect: try strict UTF-8 decode; fall back to Shift-JIS (932)
    try {
        $strict = [Text.Encoding]::GetEncoding('utf-8', [Text.EncoderFallback]::ExceptionFallback, [Text.DecoderFallback]::ExceptionFallback)
        return $strict.GetString($bytes)
    } catch {
        return [Text.Encoding]::GetEncoding(932).GetString($bytes)
    }
}

$files = Get-ChildItem -LiteralPath $root -Recurse -Filter *.ERB
Write-Output ("Scanning " + $files.Count + " ERB files under 02.CARDS ...")

$results = New-Object System.Collections.Generic.List[object]
$genderValues = @{}

foreach ($f in $files) {
    $text = Read-ErbText $f.FullName

    # Collect name lines from @CARDNAME_<id>
    $names = @{}
    $nameMatches = [regex]::Matches($text, '@CARDNAME_(\d+)')
    foreach ($nm in $nameMatches) {
        $id = $nm.Groups[1].Value
        # take the function body until next @
        $start = $nm.Index
        $nextAt = $text.IndexOf("`n@", $start + 1)
        $body = if ($nextAt -gt 0) { $text.Substring($start, $nextAt - $start) } else { $text.Substring($start) }
        $m = [regex]::Match($body, 'CASE\s+"名前"[\s\S]*?RESULTS\s*=\s*(.+)')
        if ($m.Success) { $names[$id] = $m.Groups[1].Value.Trim() }
    }

    # Collect gender from @CARD_<id> bodies
    $cardMatches = [regex]::Matches($text, '@CARD_(\d+)\(')
    foreach ($cm in $cardMatches) {
        $id = $cm.Groups[1].Value
        $start = $cm.Index
        $nextAt = $text.IndexOf("`n@", $start + 1)
        $body = if ($nextAt -gt 0) { $text.Substring($start, $nextAt - $start) } else { $text.Substring($start) }
        $gm = [regex]::Match($body, 'CASE\s+"性別"\s*\r?\n\s*RETURN\s+(.+)')
        if (-not $gm.Success) {
            # nested CASE between 性別 and RETURN is legitimate; retry non-greedy across lines
            $gm = [regex]::Match($body, 'CASE\s+"性別"[\s\S]*?RETURN\s+([^\r\n]+)')
            if (-not $gm.Success) { continue }
        }
        $gender = ($gm.Groups[1].Value -split ';')[0].Trim()
        $genderValues[$gender] = 1 + [int]$genderValues[$gender]

        $stats = @{}
        foreach ($k in @('種類','属性','種族','レベル','攻撃力','守備力')) {
            $sm = [regex]::Match($body, ('CASE\s+"' + $k + '"[\s\S]*?RETURN\s+(.+)'))
            if ($sm.Success) { $stats[$k] = $sm.Groups[1].Value.Trim() }
        }
        $results.Add([pscustomobject]@{
            Id      = $id
            Name    = if ($names.ContainsKey($id)) { $names[$id] } else { '(名前未定義)' }
            Gender  = $gender
            Kind    = if ($stats['種類']) { $stats['種類'] } else { '' }
            Attr    = if ($stats['属性']) { $stats['属性'] } else { '' }
            Race    = if ($stats['種族']) { $stats['種族'] } else { '' }
            Level   = if ($stats['レベル']) { $stats['レベル'] } else { '' }
            Atk     = if ($stats['攻撃力']) { $stats['攻撃力'] } else { '' }
            Def     = if ($stats['守備力']) { $stats['守備力'] } else { '' }
            File    = $f.FullName.Substring($root.Length + 1)
        })
    }
}

Write-Output ("Cards with 性別 definition: " + $results.Count)
Write-Output "Gender value distribution:"
$genderValues.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { Write-Output ("  {0} : {1}" -f $_.Key, $_.Value) }
$dupes = $results | Group-Object Id | Where-Object Count -gt 1
if ($dupes) { Write-Output ("Duplicate ids: " + ($dupes.Count)) }

$sorted = $results | Sort-Object { [int]$_.Id }
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('# eraOCG2 上游卡牌性别扫描 (02.CARDS 全量)')
$lines.Add('')
$lines.Add('来源: `D:\Era Repository\[本体]eraOCG2\ERB\10.デュエル関連\02.CARDS`（全部 .ERB，含 ERA 卡与普通/故事卡）')
$lines.Add('')
$lines.Add('性别取值来自各卡 `@CARD_<id>` 函数的 `CASE "性別" RETURN ...` 定义。')
$lines.Add('')
$lines.Add(('扫描文件数: ' + $files.Count + '；带性别定义的卡: ' + $results.Count))
$lines.Add('')
$lines.Add('性别映射：牝性=Female(♀)，雄性=Male(♂)，無性=Genderless，ふたなり=Futanari；动态=运行时取决于决斗者性别（如 TALENT:MASTER:性別）。')
$lines.Add('')
$known = @('牝性','雄性','無性','ふたなり')
$invalid = @($sorted | Where-Object { $_.Gender -notin $known -and $_.Gender -notmatch 'TALENT|RESULT|%' })
$valid = @($sorted | Where-Object { $_.Gender -in $known -or $_.Gender -match 'TALENT|RESULT|%' })

function Format-Rows([object[]]$rows) {
    foreach ($r in $rows) {
        $g = if ($r.Gender -notmatch '牝性|雄性|無性|ふたなり') { $r.Gender + '（动态）' } else { $r.Gender }
        $cells = @($r.Id, $r.Name, $g, $r.Kind, $r.Attr, $r.Race, $r.Level, $r.Atk, $r.Def, $r.File)
        $lines.Add('| ' + ($cells -join ' | ') + ' |')
    }
}

$lines.Add('## 有效性别定义 (' + @($valid).Count + ' 张)')
$lines.Add('')
$lines.Add('| 上游ID | 卡名 | 性别 | 種類 | 属性 | 種族 | 等级 | 攻 | 守 | 文件 |')
$lines.Add('|---|---|---|---|---|---|---|---|---|---|')
Format-Rows $valid
$lines.Add('')
$lines.Add('## 上游异常/无法解析的性别值 (' + @($invalid).Count + ' 张，供参考，不可直接采用)')
$lines.Add('')
if (@($invalid).Count -gt 0) {
    $lines.Add('| 上游ID | 卡名 | 性别原文 | 文件 |')
    $lines.Add('|---|---|---|---|')
    foreach ($r in $invalid) {
        $lines.Add(('| ' + (@($r.Id, $r.Name, $r.Gender, $r.File) -join ' | ') + ' |'))
    }
}
$dir = Split-Path $OutFile -Parent
if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
[System.IO.File]::WriteAllLines((Join-Path (Get-Location) $OutFile), $lines, (New-Object Text.UTF8Encoding($false)))
Write-Output ("Written: " + $OutFile + " (" + $results.Count + " rows)")
