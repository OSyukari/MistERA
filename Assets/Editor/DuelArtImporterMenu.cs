using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MistEra.Editor
{
    public static class DuelArtImporterMenu
    {
        private const string PrefEraSource = "MistEra.OCG.ImportSource.EraOCG";

        // Editor only. The eraOCG2 folder supplies names and character template values.
        [MenuItem("Tools/OCG/Generate ERAOCG Duel Characters (from EraOCGArt)", priority = 112)]
        public static void GenerateEraDuelCharacters()
        {
            RunImporter(
                title: "Generate ERAOCG Duel Characters",
                scriptRelPath: "Tools/Generate-EraDuelCharacters.ps1",
                prefKey: PrefEraSource,
                envVar: "ERAOCG_HOME",
                defaultDir: @"D:\Era Repository\[本体]eraOCG2",
                alwaysPickFolder: false,
                busyText: "Generating duel characters and refreshing templates...");
        }

        private static string PlainText(string value) =>
            Regex.Replace(value, @"\x1B\[[0-?]*[ -/]*[@-~]|\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)", "").Trim();

        private static void RunImporter(string title, string scriptRelPath, string prefKey,
            string envVar, string defaultDir, bool alwaysPickFolder, string busyText = null)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string scriptPath = Path.Combine(projectRoot, scriptRelPath);
            if (!File.Exists(scriptPath))
            {
                EditorUtility.DisplayDialog(title, $"Importer script not found:\n{scriptPath}", "OK");
                return;
            }

            string source = EditorPrefs.GetString(prefKey, string.Empty);
            if (string.IsNullOrWhiteSpace(source) || !Directory.Exists(source))
                source = Environment.GetEnvironmentVariable(envVar);
            if (string.IsNullOrWhiteSpace(source) || !Directory.Exists(source))
                source = Directory.Exists(defaultDir) ? defaultDir : string.Empty;

            if (alwaysPickFolder || string.IsNullOrWhiteSpace(source) || !Directory.Exists(source))
            {
                string initial = !string.IsNullOrWhiteSpace(source) && Directory.Exists(source) ? source : "";
                string picked = EditorUtility.OpenFolderPanel($"Select source folder for {title}", initial, "");
                if (string.IsNullOrWhiteSpace(picked)) return;
                source = picked;
            }

            EditorPrefs.SetString(prefKey, source);

            try
            {
                EditorUtility.DisplayProgressBar(title, busyText ?? $"Importing card art from {source}...", 0.35f);
                var psi = new ProcessStartInfo
                {
                    FileName = "pwsh",
                    Arguments = $"-NoProfile -File \"{scriptPath}\" -Source \"{source}\" -GameRoot \"{projectRoot}\" -RefreshTemplates -EditorOutput",
                    WorkingDirectory = projectRoot,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                {
                    EditorUtility.DisplayDialog(title, "Failed to launch PowerShell 7 (pwsh).", "OK");
                    return;
                }
                // Drain both pipes concurrently. A warning burst can otherwise block the writer.
                var output = proc.StandardOutput.ReadToEndAsync();
                var error = proc.StandardError.ReadToEndAsync();
                proc.WaitForExit();
                string stdout = PlainText(output.GetAwaiter().GetResult());
                string stderr = PlainText(error.GetAwaiter().GetResult());
                var marker = new Regex(@"^MISTERA_CHANGED=([01])(?:\r?\n|\z)", RegexOptions.Multiline);
                var flags = marker.Matches(stdout);
                stdout = marker.Replace(stdout, "").Trim();

                if (stdout.Length != 0) Debug.Log($"[{title}]\n{stdout}");
                if (stderr.Length != 0) Debug.LogWarning($"[{title}]\n{stderr}");

                if (proc.ExitCode == 0)
                {
                    if (flags.Count != 1) throw new InvalidDataException("Generator did not report a unique change status.");
                    bool changed = flags[0].Groups[1].Value == "1";
                    if (changed) AssetDatabase.Refresh();
                    string summary = changed ? "Generation complete." : "Duel characters are up to date.";
                    EditorUtility.DisplayDialog(title, $"{summary}\n\n{stdout}", "OK");
                }
                else
                {
                    EditorUtility.DisplayDialog(title, $"Import failed (exit code {proc.ExitCode}):\n\n{stderr}\n{stdout}", "OK");
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[{title}] {ex}");
                EditorUtility.DisplayDialog(title, $"Error running importer:\n{ex.Message}", "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
