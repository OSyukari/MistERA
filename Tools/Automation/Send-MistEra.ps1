#requires -Version 7.5
param(
    [Parameter(Mandatory,Position=0)][ValidatePattern('^[0-9a-f]{32}$')][string]$RunId,
    [Parameter(Mandatory,Position=1)][ValidateSet('state','snapshot','transcript','hover','click','rightclick','drag','settext','capture','portraitfixture','load','browsercopy','validation','world','actions','character','resize','screenshot','menu','stop','burst','statsetup','encountersetup','encounter','npcfixtures')][string]$Operation,
    [Parameter(Position=2)][string]$Argument = '',
    [switch]$Raw
)
$ErrorActionPreference = 'Stop'
$dir = "E:\UnityProjects\MistEra_workspace\Runs\$RunId"
foreach ($path in 'E:\UnityProjects','E:\UnityProjects\MistEra_workspace','E:\UnityProjects\MistEra_workspace\Runs',$dir) {
    if ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked run path' }
}
$ready = Get-Content -Raw "$dir\ready.json" | ConvertFrom-Json
if ((Get-Process -Id $ready.pid).ProcessName -ne 'Unity' -or (Test-Path "$dir\Session.json")) { throw 'Session ended' }
$key = '{0:D5}' -f (1+@(Get-ChildItem $dir -Filter '*.request.json').Count)
$tmp = "$dir\$([guid]::NewGuid()).tmp"
[IO.File]::WriteAllText($tmp,(@{op=$Operation.ToLowerInvariant();arg=$Argument}|ConvertTo-Json -Compress))
[IO.File]::Move($tmp,"$dir\$key.request.json")
$limit = [datetime]::UtcNow.AddSeconds(45)
$file = "$dir\$key.result.json"
while (!(Test-Path $file)) {
    if (Test-Path "$dir\Session.json") { throw "Editor exited while awaiting $file" }
    if ([datetime]::UtcNow -gt $limit) { throw "Timed out waiting for $file" }
    Start-Sleep -Milliseconds 100
}
$result = Get-Content -Raw $file | ConvertFrom-Json -AsHashtable -DateKind String
$result['requestId'] = $key
if (!$result.ok) { throw $result.error }
if ($Operation -eq 'screenshot') {
    $limit = [datetime]::UtcNow.AddSeconds(5)
    while (!(Test-Path "$dir\$key.png")) {
        if ([datetime]::UtcNow -gt $limit) { throw 'No screenshot produced by this Editor graphics mode' }
        Start-Sleep -Milliseconds 100
    }
    $bytes = [IO.File]::ReadAllBytes("$dir\$key.png")
    if ($bytes.Length -lt 33 -or [Convert]::ToHexString($bytes,0,8) -ne '89504E470D0A1A0A') { throw 'Invalid PNG' }
    $result.imageWidth = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($bytes,16))
    $result.imageHeight = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($bytes,20))
    if ($Argument -and "$($result.imageWidth)x$($result.imageHeight)" -ne $Argument) { throw 'Unexpected PNG size' }
}
if ($Raw) { return $result }
Write-Host $file
if ($result.image) { Write-Host "$dir\$($result.image) $($result.imageWidth)x$($result.imageHeight)" }
$result.state | ConvertTo-Json -Compress
if ($Operation -eq 'transcript') { foreach ($line in $result.messages) { "$($line.seq) $($line.type) $($line.text)" } }
function Show-Control($Node) {
    if ($Node.clickable -and $Node.hit) {
        $label = ("$($Node.text) $($Node.tooltip)" -replace '\s+',' ').Trim()
        "$($Node.id) $($Node.name) [$($Node.optionId)] "+$label.Substring(0,[math]::Min(85,$label.Length))
    }
    foreach ($child in $Node.children) { Show-Control $child }
}
foreach ($node in $result.ui.roots) { Show-Control $node }
