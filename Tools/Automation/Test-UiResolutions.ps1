#requires -Version 7.5
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$RunId,
    [string]$Label = 'matrix',
    [string[]]$Resolutions = @('1920x1017', '1280x720', '1600x900', '2560x1440', '1280x1024', '640x480', '2560x1080'),
    [double]$DriftTolerance = 0.03
)
$ErrorActionPreference = 'Stop'
$send = Join-Path $PSScriptRoot 'Send-MistEra.ps1'
$runDir = "E:\UnityProjects\MistEra_workspace\Runs\$RunId"

function Flatten-Nodes($Node, [System.Collections.Generic.List[hashtable]]$Out) {
    $Out.Add($Node)
    foreach ($c in $Node.children) { Flatten-Nodes $c $Out }
}

$captures = [ordered]@{}
foreach ($res in $Resolutions) {
    $r = & $send $RunId resize $res -Raw
    $shot = & $send $RunId screenshot $res -Raw
    $w = [double]$shot.ui.width
    $h = [double]$shot.ui.height
    $nodes = [System.Collections.Generic.List[hashtable]]::new()
    foreach ($root in $shot.ui.roots) { Flatten-Nodes $root $nodes }

    $offscreen = [System.Collections.Generic.List[hashtable]]::new()
    $unhittable = [System.Collections.Generic.List[hashtable]]::new()
    $byPath = @{}
    foreach ($n in $nodes) {
        if ($n.path -match '^/(CurrentTarget|RenderCamera)') { continue }
        $b = $n.bounds
        $x = [double]$b[0]; $y = [double]$b[1]; $bw = [double]$b[2]; $bh = [double]$b[3]
        if ($bw -le 0.5 -or $bh -le 0.5) { continue }
        $byPath[$n.path] = @{
            name = $n.name; path = $n.path; visible = [bool]$n.visible; clickable = [bool]$n.clickable
            hit = [bool]$n.hit; interactable = [bool]$n.interactable
            x = $x; y = $y; bw = $bw; bh = $bh
            nx = $x / $w; ny = $y / $h; nw = $bw / $w; nh = $bh / $h
        }
        $isOut = ($x -lt -1) -or ($y -lt -1) -or (($x + $bw) -gt ($w + 1)) -or (($y + $bh) -gt ($h + 1))
        if ($isOut -and ($n.clickable -or $n.text)) {
            $offscreen.Add(@{ path = $n.path; name = $n.name; bounds = "$($x.ToString('F1')),$($y.ToString('F1')),$($bw.ToString('F1')),$($bh.ToString('F1'))"; clickable = [bool]$n.clickable })
        }
        if ($n.clickable -and $n.interactable -and -not $n.hit -and $n.visible) {
            $unhittable.Add(@{ path = $n.path; name = $n.name; bounds = "$($x.ToString('F1')),$($y.ToString('F1')),$($bw.ToString('F1')),$($bh.ToString('F1'))" })
        }
    }

    $captures[$res] = @{
        requested = $res
        actual = "$($shot.ui.width)x$($shot.ui.height)"
        image = "$runDir\$($shot.image)"
        totalSized = $byPath.Count
        offscreen = $offscreen
        unhittable = $unhittable
        byPath = $byPath
    }
}

$baseKey = $Resolutions[0]
$base = $captures[$baseKey]
$summary = [System.Collections.Generic.List[string]]::new()
$summary.Add("# UI Resolution Matrix ($Label)")
$summary.Add("Baseline: **$baseKey** (actual $($base.actual)), DriftTolerance: $DriftTolerance")
$summary.Add("")
$summary.Add("| Requested | Actual Screen | Image | Off-Screen Controls | Unhittable Clickables | Normalized Drift (vs $baseKey) |")
$summary.Add("| :--- | :--- | :--- | :---: | :---: | :---: |")

$details = [System.Collections.Generic.List[string]]::new()
foreach ($res in $Resolutions) {
    $c = $captures[$res]
    $drifts = [System.Collections.Generic.List[hashtable]]::new()
    if ($res -ne $baseKey) {
        foreach ($p in $base.byPath.Keys) {
            if (-not $c.byPath.ContainsKey($p)) { continue }
            $bn = $base.byPath[$p]; $cn = $c.byPath[$p]
            if (-not ($bn.clickable -or $bn.name -match 'Panel|Marker|btn_|Title|COM')) { continue }
            $dx = [math]::Abs($cn.nx - $bn.nx)
            $dy = [math]::Abs($cn.ny - $bn.ny)
            $dw = [math]::Abs($cn.nw - $bn.nw)
            $dh = [math]::Abs($cn.nh - $bn.nh)
            $maxD = [math]::Max([math]::Max($dx, $dy), [math]::Max($dw, $dh))
            if ($maxD -gt $DriftTolerance) {
                $drifts.Add(@{ path = $p; name = $cn.name; maxDrift = [math]::Round($maxD, 3); base = "($($bn.nx.ToString('F2')),$($bn.ny.ToString('F2')),$($bn.nw.ToString('F2')),$($bn.nh.ToString('F2')))"; cur = "($($cn.nx.ToString('F2')),$($cn.ny.ToString('F2')),$($cn.nw.ToString('F2')),$($cn.nh.ToString('F2')))" })
            }
        }
    }
    $summary.Add("| $res | $($c.actual) | $(Split-Path $c.image -Leaf) | $($c.offscreen.Count) | $($c.unhittable.Count) | $($drifts.Count) |")
    if ($c.offscreen.Count -gt 0 -or $c.unhittable.Count -gt 0 -or $drifts.Count -gt 0) {
        $details.Add("## $res (actual $($c.actual))")
        if ($c.offscreen.Count -gt 0) {
            $details.Add("- **Off-screen:**")
            foreach ($o in ($c.offscreen | Select-Object -First 15)) { $details.Add("  - $($o.name) ($($o.path)) bounds=$($o.bounds) clickable=$($o.clickable)") }
        }
        if ($c.unhittable.Count -gt 0) {
            $details.Add("- **Unhittable clickables:**")
            foreach ($u in ($c.unhittable | Select-Object -First 15)) { $details.Add("  - $($u.name) ($($u.path)) bounds=$($u.bounds)") }
        }
        if ($drifts.Count -gt 0) {
            $details.Add("- **Top normalized drifts vs ${baseKey}:**")
            foreach ($d in ($drifts | Sort-Object { -$_.maxDrift } | Select-Object -First 15)) { $details.Add("  - $($d.name) maxDrift=$($d.maxDrift) base=$($d.base) cur=$($d.cur)") }
        }
        $details.Add("")
    }
}

$outPath = Join-Path $runDir "ui-matrix-$Label.md"
($summary + "" + $details) -join "`n" | Set-Content -Encoding UTF8 $outPath
Write-Host $outPath
Get-Content $outPath | Select-Object -First 60
