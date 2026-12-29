#requires -Version 7.2
# The caller holds the same exclusive lock until its Unity process has exited.
[CmdletBinding()]
param([switch]$Inspect, [IO.FileStream]$RunnerLock, [switch]$InspectionCore, [switch]$DuelPortraits, [switch]$DuelPortraitLibrary, [switch]$HikariPortraits, [Parameter(Mandatory)][ValidateSet("Worker01","Worker02","Worker03")][string]$Worker)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$source = [IO.Path]::GetFullPath("$PSScriptRoot\..\..")
$poolRoot = 'E:\UnityProjects\MistEra_workspace'
$workspace = "$poolRoot\$Worker"
$project = "$workspace\Project"
$owner = "$workspace\.sync-owner"
$manifest = "$workspace\.sync-sha256.json"
$template = 'Docs\TextAuthoring\Templates\kojo\response.json'

function Assert-PlainPath([string]$Path) {
    if ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) {
        throw "Refusing linked path: $Path"
    }
}

function Get-ContentHash([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
    finally { $stream.Dispose() }
}

function Get-SourceFiles([string]$Relative) {
    $path = "$source\$Relative"
    Assert-PlainPath $path
    foreach ($entry in [IO.DirectoryInfo]::new($path).EnumerateFileSystemInfos()) {
        $key = "$Relative\$($entry.Name)"
        if ($entry.Name -match 'forbidCopy|^\.git$' -or
            $key -match '^Assets\\(_Recovery|LLM)(\.meta)?$') { continue }
        Assert-PlainPath $entry.FullName
        if ($entry -is [IO.DirectoryInfo]) {
            Get-SourceFiles $key
        } elseif (($key -like 'Data\*' -and $entry.Extension -in '.json','.png','.webp','.jpg','.jpeg') -or
                  ($DuelPortraitLibrary -and $key -like 'Mods\Assetpacks\*' -and $entry.Extension -in '.png','.webp','.jpg','.jpeg') -or
                  ($HikariPortraits -and $key -like 'Mods\Risu_xlsksh3\Assetpacks\inoue_hikari\*' -and $entry.Extension -in '.png','.webp','.jpg','.jpeg') -or
                  ($key -like 'Mods\OcgScripts\*' -and $entry.Extension -in '.json','.lua','.ydk') -or
                  ($key -like 'Mods\OcgScriptsEra\*' -and $entry.Extension -in '.json','.lua','.ydk') -or
                  ($key -like 'FontAssets\*' -and $entry.Extension -in '.ttf','.otf','.json') -or
                  ($key -like 'Presets\Decks\*' -and $key -notlike 'Presets\Decks\Custom\*' -and $entry.Extension -in '.json','.ydk') -or
                  $key -eq 'Presets\Default Chara.json' -or ($key -notmatch '^(Data|FontAssets|Presets|Mods)\\')) {
            $key
        }
    }
}

function Assert-PlainTree([string]$Root) {
    Assert-PlainPath $Root
    foreach ($entry in [IO.DirectoryInfo]::new($Root).EnumerateFileSystemInfos()) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing linked destination: $($entry.FullName)"
        }
        if ($entry -is [IO.DirectoryInfo]) { Assert-PlainTree $entry.FullName }
    }
}

function Get-InputPath([string]$Key) {
    if ($InspectionCore -and $Key -eq 'Assets\Plugins\x86_64\ocgcore.dll') {
        Assert-PlainPath "$poolRoot\OcgInspectionBuild"
        Assert-PlainPath "$poolRoot\OcgInspectionBuild\ocgcore.dll"
        return "$poolRoot\OcgInspectionBuild\ocgcore.dll"
    }
    return "$source\$Key"
}

function Copy-VerifiedInput([string]$Key, [string]$Hash) {
    $target = "$project\$Key"
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    $temp = "$workspace\$([guid]::NewGuid()).tmp"
    [IO.File]::Copy((Get-InputPath $Key), $temp)
    try {
        if ((Get-ContentHash $temp) -ne $Hash) { throw "Input changed while copying $Key" }
        # Replace the directory entry instead of writing through a possible hard link.
        [IO.File]::Move($temp, $target, $true)
    } finally {
        if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
    }
}

if ($source -ne 'E:\UnityProjects\MistEra') { throw "Unexpected source $source" }
foreach ($path in @('E:\UnityProjects', $source, $poolRoot, $workspace, "$source\Tools", $PSScriptRoot,
    "$source\Docs", "$source\Docs\TextAuthoring", "$source\Docs\TextAuthoring\Templates",
    "$source\Docs\TextAuthoring\Templates\kojo", "$source\$template")) {
    Assert-PlainPath $path
}
if (!$Inspect) {
    if (!$RunnerLock -or !$RunnerLock.CanWrite -or $RunnerLock.Name -ne "$workspace\.runner.lock") {
        throw 'Invoke through the runner with its exclusive workspace lock.'
    }
    Assert-PlainPath $RunnerLock.Name
}
if ([IO.File]::Exists($owner)) {
    Assert-PlainPath $owner
    if ([IO.File]::ReadAllText($owner) -cne $source) { throw 'Workspace owner mismatch.' }
} elseif (Test-Path -LiteralPath $project) {
    throw "Refusing existing unowned project at $project"
}
if (Test-Path -LiteralPath $project) {
    Assert-PlainTree $project
    $unityLock = "$project\Temp\UnityLockfile"
    if ([IO.File]::Exists($unityLock)) {
        # A crashed batch job may leave an unlocked file behind.
        [IO.File]::Open($unityLock, 'Open', 'Read', 'None').Dispose()
    }
}
if (Test-Path -LiteralPath "$source\Assets\Editor\MistEraAutomation") {
    throw 'Reserved workspace adapter directory conflicts with source.'
}
$previous = @{}
if ([IO.File]::Exists($manifest)) {
    Assert-PlainPath $manifest
    $previous = [IO.File]::ReadAllText($manifest) | ConvertFrom-Json -AsHashtable
}
$inputs = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
$changed = [Collections.Generic.List[string]]::new()
$stale = [Collections.Generic.List[string]]::new()
$files = @('Assets','Packages','ProjectSettings','Data','FontAssets','Presets','Mods\OcgScripts','Mods\OcgScriptsEra' | Where-Object { Test-Path -LiteralPath "$source\$_" } | ForEach-Object { Get-SourceFiles $_ })
if ($HikariPortraits) {
    foreach ($relative in 'Mods','Mods\Assetpacks','Mods\Risu_xlsksh3','Mods\Risu_xlsksh3\About','Mods\Risu_xlsksh3\Assetpacks') {
        Assert-PlainPath "$source\$relative"
    }
    foreach ($relative in 'Mods\Assetpacks\Image_Generation_Config.json','Mods\Risu_xlsksh3\About\About.json') {
        Assert-PlainPath "$source\$relative"
        $files += $relative
    }
    $files += @(Get-SourceFiles 'Mods\Risu_xlsksh3\Assetpacks\inoue_hikari')
} elseif ($DuelPortraitLibrary) {
    # Exercise the real portrait rules and both address spaces used by the generated variants.
    Assert-PlainPath "$source\Mods"
    Assert-PlainPath "$source\Mods\Assetpacks"
    $config = 'Mods\Assetpacks\Image_Generation_Config.json'
    Assert-PlainPath "$source\$config"
    $files += $config
    $files += @(Get-SourceFiles 'Mods\Assetpacks\_EraOCGArt')
    $files += @(Get-SourceFiles 'Mods\Assetpacks\_DuelArt')
} elseif ($DuelPortraits) {
    # Opt in to the normal Raye portrait and the duel loading screen's card back.
    $path = 'Mods'
    foreach ($part in 'Assetpacks','_EraOCGArt','eraocg_2000','eraocg_2000_portrait','2000_body_1.webp') {
        $path = Join-Path $path $part
        Assert-PlainPath "$source\$path"
    }
    $files += $path
    $path = 'Mods'
    foreach ($part in 'Assetpacks','_DuelArt','Cards','Frames','Back.png') {
        $path = Join-Path $path $part
        if (!(Test-Path -LiteralPath "$source\$path")) { break }
        Assert-PlainPath "$source\$path"
    }
    if ([IO.File]::Exists("$source\$path")) { $files += $path }
}
foreach ($key in ($files + $template)) {
    $hash = Get-ContentHash (Get-InputPath $key)
    $inputs.Add($key, $hash)
    $target = "$project\$key"
    if (![IO.File]::Exists($target) -or (Get-ContentHash $target) -ne $hash) {
        $changed.Add($key)
    }
}
foreach ($folder in 'Assets','Packages','Data') {
    $dir = "$project\$folder"
    if (![IO.Directory]::Exists($dir)) { continue }
    foreach ($file in [IO.Directory]::EnumerateFiles($dir,'*',[IO.SearchOption]::AllDirectories)) {
        $key = [IO.Path]::GetRelativePath($project,$file)
        if ($key -cmatch '^Assets\\Editor\\MistEraAutomation\\(AutomationEntry|Fixture|UiProbe|PlaySession|LogProbe|RenderProbe)\.cs$') { continue }
        if ($key -match '\.(cs|dll|exe|asmdef|asmref|rsp|json)$' -and
            !$previous.ContainsKey($key) -and !$inputs.ContainsKey($key)) {
            throw "Unexpected workspace input: $key"
        }
    }
}
foreach ($key in $previous.Keys) {
    if ($inputs.ContainsKey($key)) { continue }
    $target = "$project\$key"
    if ($key -notmatch '^(Assets|Packages|ProjectSettings|Data|FontAssets|Presets|Mods)\\' -or
        $key -match '[:/]' -or [IO.Path]::GetFullPath($target) -cne $target) {
        throw "Unsafe manifest key: $key"
    }
    if ([IO.File]::Exists($target)) {
        if ((Get-ContentHash $target) -ne $previous[$key]) { throw "Modified obsolete input: $key" }
        $stale.Add($key)
    }
}
function Save-InputManifest($Map) {
    $temp = "$workspace\$([guid]::NewGuid()).tmp"
    [IO.File]::WriteAllText($temp, ($Map | ConvertTo-Json -Compress))
    [IO.File]::Move($temp, $manifest, $true)
}
if (!$Inspect) {
    if (![IO.File]::Exists($owner)) { [IO.File]::WriteAllText($owner, $source) }
    # Retain stale entries until deletion succeeds, and journal new inputs before copying.
    foreach ($key in $inputs.Keys) { $previous[$key] = $inputs[$key] }
    Save-InputManifest $previous
    foreach ($key in $changed) { Copy-VerifiedInput $key $inputs[$key] }
    foreach ($key in $stale) { [IO.File]::Delete("$project\$key") }
    Save-InputManifest $inputs
}
[pscustomobject]@{
    Project = $project
    Snapshot = if (!$Inspect) { Get-ContentHash $manifest }
    Inspect = [bool]$Inspect
    Files = $inputs.Count
    Changed = $changed.Count
    Obsolete = $stale.Count
}
