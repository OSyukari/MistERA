#Requires -Version 7.2
# Read-only candidate search. Inspect bodies, indirect calls and conditions before recording a finding.
[CmdletBinding()]
param(
    [Parameter(Mandatory,Position=0)][ValidateRange(1,99999)][int]$Id,
    [switch]$AllReferences,
    [string]$Source = $(if ($env:ERAOCG_HOME) { $env:ERAOCG_HOME } else { 'D:\Era Repository\[本体]eraOCG2' })
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../EraDuelCsv.ps1"
$erb = Join-Path $Source 'ERB'
$duel = Join-Path $erb '10.デュエル関連'
if (!(Test-Path -LiteralPath $duel -PathType Container)) { throw "Missing duel source at $duel" }
$aliases = (Get-Content -Raw "$PSScriptRoot/../Templates/EraOCGArtRules.json" | ConvertFrom-Json -AsHashtable).aliases
$primary = $aliases["$Id"] ?? $Id
$numbers = @($primary; foreach ($alias in $aliases.Keys) { if ($aliases[$alias] -eq $primary) { [int]$alias } })
$sheets = Read-EraDuelSheets (Join-Path $Source 'CSV') $numbers
$names = @($sheets.Values | ForEach-Object { $_.fullName; $_.callName } | Where-Object { $_ } | Sort-Object -Unique)
if (!$names.Count) { Write-Warning "No CSV names for $Id. Name-based search incomplete." }
# Alternate Kojo IDs are selected by EVENT_KOJO.ERB. Include named suffixes, not just event 999.
$ids = ($numbers | ForEach-Object { $_; if ($_ -lt 10000) { $_ + 10000 } } | Sort-Object -Unique) -join '|'
function Find-EraSourceLines($Directory, $Pattern) {
    & rg --no-heading --color never -i -n --iglob '*.erb' --iglob '*.erh' -- $Pattern $Directory |
        ForEach-Object { $_.Substring($erb.Length + 1) }
    if ($LASTEXITCODE -gt 1) { throw "Source search failed in $Directory" }
}
Write-Output "Personal duel handlers for $ids"
Find-EraSourceLines $erb "^\s*@M_KOJO_DUEL_K0*($ids)_"
Write-Output "Duel references for $ids and $($names -join ', ')"
$terms = @("(^|[^0-9])0*($ids)([^0-9]|$)"; foreach ($name in $names) {
    [regex]::Escape($name).Replace('\ ', ' ').Replace('\#', '#')
})
# Numbers can also be attack values and short names can be ordinary words.
# Retain character lookups and exact quoted names by default, with a broad second pass.
$quoted = @($names | ForEach-Object { '"' + [regex]::Escape($_) + '"' }) -join '|'
Find-EraSourceLines $duel ($terms -join '|') | Where-Object {
    $line = ($_ -split ':\d+:', 2)[1].Trim()
    !$line.StartsWith(';') -and ($AllReferences -or
        $line -match 'NO_TO_CHARANUM|CHARANUM_TO_NO|GETCHARA|CHARANO|CALLNAME:|\bNO:|KOJO_|連動ID' -or
        ($quoted -and $line -match $quoted))
}
