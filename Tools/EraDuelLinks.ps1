#Requires -Version 7.2
# Dot-source this file for Get-EraDuelLinkIndex, or invoke with -Source <root> -Json.
# Aliases keep dot-sourcing from overwriting the caller's $Source and $Json.
param([Alias('Source')][string]$EraLinkRoot, [Alias('Json')][switch]$EraLinkJson)

function Add-EraDuelLinkScript {
    param([hashtable]$Index, [string]$Text, [string]$Path)

    # One file can define several cards. The function number, not the filename,
    # identifies each one. Record empty definitions too so drafts cannot fill in
    # a missing or conditional link on a released card.
    $text = $Text.TrimStart([char]0xfeff) -replace '(?ims)^[ \t]*\[SKIPSTART\].*?(?:^[ \t]*\[SKIPEND\][^\n]*|\z)', ''
    $text = $text -replace '[;；][^\n]*', ''
    $cards = [regex]::Matches($text, '(?ims)^[ \t]*@CARD_(\d+)\b(.*?)(?=^[ \t]*@|\z)')
    foreach ($card in $cards) {
        $id = 0
        if (![int]::TryParse($card.Groups[1].Value, [ref]$id) -or $id -le 0) { continue }
        $cases = [regex]::Matches($card.Groups[2].Value, '(?ims)^[ \t]*CASE[ \t]+"連動ID"[ \t]*\r?$(.*?)(?=^[ \t]*(?:CASE(?:ELSE)?|ENDSELECT)\b|\z)')
        [int[]]$links = @()
        if ($cases.Count -eq 1) {
            # Accept only an entire straight-line block. A literal RETURN inside
            # IF, or a numeric prefix of an expression, is not a fixed identity.
            $slots = @{}
            $valid = $true
            foreach ($line in $cases[0].Groups[1].Value.Split([char]10)) {
                $line = $line.Trim()
                if (!$line) { continue }
                $slot = 0
                $value = 0
                if ($slots.ContainsKey(0)) { $valid = $false; break }
                if ($line -match '^RESULT\s*:\s*(\d+)\s*=\s*(\d+)$') {
                    if (![int]::TryParse($Matches[1], [ref]$slot) -or $slot -le 0) { $valid = $false; break }
                    $number = $Matches[2]
                } elseif ($line -match '^RETURN\s+(\d+)$') {
                    $number = $Matches[1]
                } else {
                    $valid = $false
                    break
                }
                if (![int]::TryParse($number, [ref]$value) -or $value -le 0 -or $slots.ContainsKey($slot)) {
                    $valid = $false
                    break
                }
                $slots[$slot] = $value
            }
            if ($valid -and $slots.ContainsKey(0)) {
                $links = foreach ($slot in ($slots.Keys | Sort-Object)) { $slots[$slot] }
            }
        }
        if ($Index.ContainsKey($id) -and ($Index[$id] -join ',') -ne ($links -join ',')) {
            if ($null -ne $Index[$id]) {
                [Console]::Error.WriteLine("Conflicting definitions for CARD_$id at $Path. Skipping this ID.")
            }
            $Index[$id] = $null
        } else {
            $Index[$id] = $links
        }
    }
}

function Get-EraDuelLinkIndex {
    param([string]$Source)
    $index = @{}
    if ([string]::IsNullOrWhiteSpace($Source) -or !(Test-Path -LiteralPath $Source -PathType Container)) { return $index }
    $root = (Get-Item -LiteralPath $Source).FullName
    # Never include rejected cards, samples or backups alongside the installation.
    foreach ($folder in '資料/00.開発中', 'ERB') {
        $directory = [IO.Path]::Combine($root, $folder)
        if (![IO.Directory]::Exists($directory)) { continue }
        $tier = @{}
        foreach ($file in [IO.Directory]::EnumerateFiles($directory, '*', [IO.SearchOption]::AllDirectories)) {
            if ([IO.Path]::GetExtension($file) -ne '.erb') { continue }
            $text = [IO.File]::ReadAllText($file)
            if ($text -match '@CARD_\d') { Add-EraDuelLinkScript -Index $tier -Text $text -Path $file }
        }
        foreach ($id in $tier.Keys) {
            if ($tier[$id]) {
                if ($index.ContainsKey($id) -and ($index[$id] -join ',') -ne ($tier[$id] -join ',')) {
                    [Console]::Error.WriteLine("CARD_$id uses its active ERB links over a conflicting development definition.")
                }
                $index[$id] = $tier[$id]
            } else { $index.Remove($id) }
        }
    }
    return $index
}

if ($MyInvocation.InvocationName -ne '.') {
    $ErrorActionPreference = 'Stop'
    $result = Get-EraDuelLinkIndex -Source $EraLinkRoot
    if ($EraLinkJson) {
        $output = [ordered]@{}
        foreach ($id in ($result.Keys | Sort-Object)) { $output[[string]$id] = $result[$id] }
        ConvertTo-Json -InputObject $output -Compress
    } else { $result }
}
