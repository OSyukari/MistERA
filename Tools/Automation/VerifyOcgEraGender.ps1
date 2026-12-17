# Verifies OCG eraGender matches by JP name via the ygocdb API.
# For each MistERA OCG monster card proposed by MatchOcgEraGender.ps1 (unique/ambiguous),
# fetch ygocdb jp_name and compare against candidate upstream JP names.
# Consensus candidates with identical gender still require a name match to confirm.
param(
    [string]$ReportPath = "Tools/Automation/MatchOcgEraGender_report.json",
    [string]$OutPath = "Tools/Automation/MatchOcgEraGender_verify.json"
)
$ErrorActionPreference = "Stop"

function Normalize-Jp([string]$s) {
    $chars = $s.ToCharArray()
    for ($i = 0; $i -lt $chars.Length; $i++) {
        $c = [int]$chars[$i]
        if ($c -ge 0xFF01 -and $c -le 0xFF5E) { $chars[$i] = [char]($c - 0xFEE0) }
    }
    $s = -join $chars
    $s = $s -replace '[\s・－―ー‐−=/＝／☆★○●×✙\.\.\．"，"''()（）～~:：!！?？]', ''
    return $s.ToLowerInvariant()
}

$root = Join-Path $PSScriptRoot "..\.."
$report = Get-Content (Join-Path $root $ReportPath) -Raw -Encoding UTF8 | ConvertFrom-Json

$proposed = @()
foreach ($m in $report.unique) { $proposed += [pscustomobject]@{ id = $m.id; name = $m.name; cands = @([pscustomobject]@{ upId = $m.upId; upName = $m.upName; gender = $m.gender }) } }
foreach ($m in $report.ambiguous) {
    $cands = @()
    foreach ($c in $m.candidates -split '; ') {
        $p = $c -split ':', 2
        if ($p.Count -lt 3) { $p = $c -split ':' }
        $g = ($p[-1] -split ':')[-1]
        # format upId:Name:Gender (Name may contain ':')
        $idx = $c.IndexOf(':')
        $idx2 = $c.LastIndexOf(':')
        $cands += [pscustomobject]@{ upId = $c.Substring(0, $idx); upName = $c.Substring($idx + 1, $idx2 - $idx - 1); gender = $c.Substring($idx2 + 1) }
    }
    $proposed += [pscustomobject]@{ id = $m.id; name = $m.name; cands = $cands }
}

# name lookup cache from prior runs
$cachePath = Join-Path $PSScriptRoot "YgoCdbNameCache.json"
$cache = @{}
if (Test-Path $cachePath) { $cache = Get-Content $cachePath -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable }

$results = @()
$i = 0
foreach ($p in $proposed) {
    $i++
    if (-not $cache.ContainsKey("$($p.id)")) {
        $ok = $false
        for ($try = 1; $try -le 3; $try++) {
            try {
                $resp = Invoke-RestMethod -Uri "https://ygocdb.com/api/v0/card/$($p.id)" -TimeoutSec 20
                $cache["$($p.id)"] = @{ jp = $resp.text.jp_name; en = $resp.text.en_name; sc = $resp.text.sc_name }
                $ok = $true
                break
            } catch { Start-Sleep -Seconds (3 * $try) }
        }
        if (-not $ok) { $cache["$($p.id)"] = @{ jp = $null; en = $null; sc = $null } }
        Start-Sleep -Milliseconds 300
    }
    $jp = $cache["$($p.id)"].jp
    if (-not $jp) {
        $results += [pscustomobject]@{ id = $p.id; name = $p.name; jp = $null; decision = "noJpName"; gender = $null; upId = $null; upName = $null }
        continue
    }
    $jpN = Normalize-Jp $jp
    # exact-normalized match first
    $exact = @($p.cands | Where-Object { (Normalize-Jp $_.upName) -eq $jpN })
    if ($exact.Count -ge 1) {
        $genders = ($exact | ForEach-Object { $_.gender } | Sort-Object -Unique)
        $results += [pscustomobject]@{ id = $p.id; name = $p.name; jp = $jp; decision = "exact"; gender = ($genders -join "/")
            upId = (($exact | ForEach-Object { $_.upId }) -join ","); upName = (($exact | ForEach-Object { $_.upName }) -join ",") }
        continue
    }
    # containment match
    $fuzzy = @($p.cands | Where-Object { $n = Normalize-Jp $_.upName; ($n.Length -ge 3 -and ($jpN.Contains($n) -or $n.Contains($jpN))) })
    if ($fuzzy.Count -ge 1) {
        $genders = ($fuzzy | ForEach-Object { $_.gender } | Sort-Object -Unique)
        $results += [pscustomobject]@{ id = $p.id; name = $p.name; jp = $jp; decision = "fuzzy"; gender = ($genders -join "/")
            upId = (($fuzzy | ForEach-Object { $_.upId }) -join ","); upName = (($fuzzy | ForEach-Object { $_.upName }) -join ",") }
        continue
    }
    # closest candidate for manual review
    $best = $null; $bestScore = -1
    foreach ($c in $p.cands) {
        $n = Normalize-Jp $c.upName
        $min = [Math]::Min($n.Length, $jpN.Length)
        $same = 0
        for ($k = 0; $k -lt $min; $k++) { if ($n[$k] -eq $jpN[$k]) { $same++ } }
        if ($min -gt 0 -and $same / $min -gt $bestScore) { $bestScore = $same / $min; $best = $c }
    }
    $results += [pscustomobject]@{ id = $p.id; name = $p.name; jp = $jp; decision = "noMatch"; gender = $null
        upId = $best.upId; upName = "$($best.upName) ($([Math]::Round($bestScore * 100))%)" }
}

$cache | ConvertTo-Json -Depth 4 | Set-Content $cachePath -Encoding UTF8
$out = Join-Path $root $OutPath
$results | ConvertTo-Json -Depth 4 | Set-Content $out -Encoding UTF8
$byDecision = $results | Group-Object decision | ForEach-Object { "$($_.Name)=$($_.Count)" }
Write-Host ("Decisions: " + ($byDecision -join ", "))
