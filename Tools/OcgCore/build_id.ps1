# Prints the core build id: first 16 hex chars of SHA-256 over every source that shapes engine behavior
# (core/*.cpp|h, lua/*.c|h, lua_det.h) plus the compiler flags. Same inputs -> same id, any change -> new id.
# Line endings are normalized so a CRLF/LF checkout difference does not change the id.
param([string]$Flags = "")
$root = $PSScriptRoot
$files = @()
$files += Get-ChildItem "$root\core" -File | Where-Object { $_.Extension -in ".cpp", ".h" }
$files += Get-ChildItem "$root\lua" -File | Where-Object { $_.Extension -in ".c", ".h" }
$files += Get-Item "$root\lua_det.h"
$sha = [System.Security.Cryptography.SHA256]::Create()
$ms = New-Object System.IO.MemoryStream
foreach ($f in ($files | Sort-Object { $_.FullName.Substring($root.Length).ToLowerInvariant() })) {
    $rel = $f.FullName.Substring($root.Length).Replace('\', '/').ToLowerInvariant()
    $text = [System.IO.File]::ReadAllText($f.FullName).Replace("`r`n", "`n")
    $bytes = [System.Text.Encoding]::UTF8.GetBytes("$rel`n$text`n")
    $ms.Write($bytes, 0, $bytes.Length)
}
$fb = [System.Text.Encoding]::UTF8.GetBytes("flags:$Flags")
$ms.Write($fb, 0, $fb.Length)
$hash = $sha.ComputeHash($ms.ToArray())
-join ($hash[0..7] | ForEach-Object { $_.ToString("x2") })
