using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MistEra.Editor
{
    public static class DuelArtImporterMenu
    {
        private const string PrefOcgSource = "MistEra.OCG.ImportSource.MDPro3";
        private const string PrefEraSource = "MistEra.OCG.ImportSource.EraOCG";

        [MenuItem("Tools/OCG/Import OCG Card Art (DuelArt)", priority = 100)]
        public static void ImportOcgArt()
        {
            RunImporter(
                title: "Import OCG Card Art (DuelArt)",
                scriptRelPath: "Tools/Import-DuelArt.ps1",
                prefKey: PrefOcgSource,
                envVar: "MDPRO3_HOME",
                defaultDir: @"D:\Game\MDPro3",
                alwaysPickFolder: false);
        }

        [MenuItem("Tools/OCG/Import OCG Card Art (Choose Folder)...", priority = 101)]
        public static void ImportOcgArtPickFolder()
        {
            RunImporter(
                title: "Import OCG Card Art (DuelArt)",
                scriptRelPath: "Tools/Import-DuelArt.ps1",
                prefKey: PrefOcgSource,
                envVar: "MDPRO3_HOME",
                defaultDir: @"D:\Game\MDPro3",
                alwaysPickFolder: true);
        }

        [MenuItem("Tools/OCG/Import ERAOCG Card Art (EraOCGArt)", priority = 110)]
        public static void ImportEraOcgArt()
        {
            RunImporter(
                title: "Import ERAOCG Card Art (EraOCGArt)",
                scriptRelPath: "Tools/Import-EraOCGArt.ps1",
                prefKey: PrefEraSource,
                envVar: "ERAOCG_HOME",
                defaultDir: @"D:\Era Repository\[本体]eraOCG2",
                alwaysPickFolder: false);
        }

        [MenuItem("Tools/OCG/Import ERAOCG Card Art (Choose Folder)...", priority = 111)]
        public static void ImportEraOcgArtPickFolder()
        {
            RunImporter(
                title: "Import ERAOCG Card Art (EraOCGArt)",
                scriptRelPath: "Tools/Import-EraOCGArt.ps1",
                prefKey: PrefEraSource,
                envVar: "ERAOCG_HOME",
                defaultDir: @"D:\Era Repository\[本体]eraOCG2",
                alwaysPickFolder: true);
        }

        // Editor only: character definitions for the art EraOCGArt installed. The eraOCG2 folder gives the ja-jp names.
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
                busyText: "Generating duel characters from the installed art...");
        }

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
                    Arguments = $"-NoProfile -File \"{scriptPath}\" -Source \"{source}\" -GameRoot \"{projectRoot}\"",
                    WorkingDirectory = projectRoot,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                {
                    EditorUtility.DisplayDialog(title, "Failed to launch PowerShell 7 (pwsh).", "OK");
                    return;
                }
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (!string.IsNullOrWhiteSpace(stdout)) Debug.Log($"[{title}]\n{stdout.Trim()}");
                if (!string.IsNullOrWhiteSpace(stderr)) Debug.LogWarning($"[{title}]\n{stderr.Trim()}");

                if (proc.ExitCode == 0)
                {
                    AssetDatabase.Refresh();
                    EditorUtility.DisplayDialog(title, $"Import complete!\n\n{stdout.Trim()}", "OK");
                }
                else
                {
                    EditorUtility.DisplayDialog(title, $"Import failed (exit code {proc.ExitCode}):\n\n{stderr.Trim()}\n{stdout.Trim()}", "OK");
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
