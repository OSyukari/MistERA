#Requires -Version 7.0
# Compile the menu in memory with a minimal Editor surface. The child runs this fixture,
# never the production generator, and exercises both redirected pwsh streams.
param([string]$Source, [string]$GameRoot, [switch]$RefreshTemplates, [switch]$EditorOutput)
$ErrorActionPreference = 'Stop'
if ($GameRoot) {
    if (!$RefreshTemplates -or !$EditorOutput -or !$Source) { throw 'Missing menu arguments.' }
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    [Console]::Error.WriteLine(("x" * 131072) + "`e[31m警告`e[0m")
    [Console]::WriteLine("`e[32m日本語`e[0m")
    switch ($env:MISTERA_MENU_TEST) {
        'fail' { exit 3 }
        'missing' { exit 0 }
        default { [Console]::WriteLine("MISTERA_CHANGED=$env:MISTERA_MENU_TEST") }
    }
    exit 0
}

$assets = [IO.Path]::GetFullPath("$PSScriptRoot/../../Assets")
$menu = [IO.File]::ReadAllText("$assets/Editor/DuelArtImporterMenu.cs")
$script = 'Tools/Generate-EraDuelCharacters.ps1'
if (!$menu.Contains($script)) { throw 'Unexpected generator path.' }
$menu = $menu.Replace($script, 'Tools/Automation/Test-EraDuelMenu.ps1')
$stubs = @'
namespace UnityEngine {
    public static class Application { public static string dataPath; }
    public static class Debug {
        public static string messages;
        public static void Log(string m) => messages += m;
        public static void LogWarning(string m) => messages += m;
        public static void LogError(string m) => messages += m;
    }
}
namespace UnityEditor {
    public class MenuItem : Attribute { public int priority; public MenuItem(string name) {} }
    public static class EditorPrefs {
        public static string GetString(string key, string fallback) => Application.dataPath;
        public static void SetString(string key, string value) {}
    }
    public static class AssetDatabase {
        public static int calls;
        public static void Refresh() => calls++;
    }
    public static class EditorUtility {
        public static string dialog;
        public static void DisplayDialog(string title, string message, string button) => dialog = message;
        public static void DisplayProgressBar(string title, string message, float progress) {}
        public static void ClearProgressBar() {}
        public static string OpenFolderPanel(string title, string initial, string ext) => "";
    }
}
'@
Add-Type -TypeDefinition ($menu + [Environment]::NewLine + $stubs)
[UnityEngine.Application]::dataPath = $assets
$oldMode = $env:MISTERA_MENU_TEST
try {
    foreach ($mode in '0', '1', 'fail', 'missing') {
        $env:MISTERA_MENU_TEST = $mode
        [UnityEditor.AssetDatabase]::calls = 0
        [UnityEngine.Debug]::messages = ''
        [UnityEditor.EditorUtility]::dialog = ''
        [MistEra.Editor.DuelArtImporterMenu]::GenerateEraDuelCharacters()
        $dialog = [UnityEditor.EditorUtility]::dialog
        $logs = [UnityEngine.Debug]::messages
        if ([UnityEditor.AssetDatabase]::calls -ne [int]($mode -eq '1')) { throw "Unexpected refresh count for $mode" }
        if (($dialog + $logs) -match "MISTERA_CHANGED|`e" -or $logs -notmatch '日本語' -or $logs -notmatch '警告') {
            throw "Unexpected encoding or leaked control sequences for $mode"
        }
        $expected = @{ '0' = 'up to date'; '1' = 'Generation complete'; fail = 'exit code 3'; missing = 'unique change status' }
        if ($dialog -notmatch $expected[$mode]) { throw "Unexpected menu dialog for $mode" }
    }
} finally {
    $env:MISTERA_MENU_TEST = $oldMode
}
'Duel menu fixture passed.'
