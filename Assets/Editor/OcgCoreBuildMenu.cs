using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using Debug = UnityEngine.Debug;

// Tools/OCG/Build Core DLL: runs Tools/OcgCore/build.cmd in the background and deploys ocgcore.dll to
// Assets/Plugins/x86_64. Unity never unloads a native plugin once a duel or test has used it, so a locked DLL is
// marked pending and copied in at the next editor start, before anything can load it.
[InitializeOnLoad]
public static class OcgCoreBuildMenu
{
    static readonly string Root = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
    static readonly string BuildDir = Path.Combine(Root, "Tools", "OcgCore");
    static readonly string BuiltDll = Path.Combine(BuildDir, "build", "ocgcore.dll");
    static readonly string PluginDll = Path.Combine(Root, "Assets", "Plugins", "x86_64", "ocgcore.dll");
    static readonly string PendingMark = Path.Combine(BuildDir, "build", "deploy.pending");

    static Process running;
    static readonly StringBuilder output = new StringBuilder();

    static OcgCoreBuildMenu()
    {
        // Runs on every domain reload; the copy only succeeds before the plugin is loaded (fresh editor start).
        if (File.Exists(PendingMark)) TryDeploy(startup: true);
    }

    [MenuItem("Tools/OCG/Build Core DLL", priority = 200)]
    static void Build()
    {
        if (running != null && !running.HasExited)
        {
            Debug.Log("[ocgcore] A build is already running.");
            return;
        }
        string script = Path.Combine(BuildDir, "build.cmd");
        if (!File.Exists(script))
        {
            Debug.LogError("[ocgcore] Missing " + script);
            return;
        }
        output.Clear();
        var info = new ProcessStartInfo("cmd.exe", "/c \"" + script + "\"")
        {
            WorkingDirectory = BuildDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        running = new Process { StartInfo = info, EnableRaisingEvents = true };
        running.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
        running.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
        running.Start();
        running.BeginOutputReadLine();
        running.BeginErrorReadLine();
        Debug.Log("[ocgcore] Building Tools/OcgCore (about a minute)...");
        EditorApplication.update += Poll;
    }

    [MenuItem("Tools/OCG/Build Core DLL", true)]
    static bool CanBuild() => running == null || running.HasExited;

    static void Poll()
    {
        if (running == null || !running.HasExited) return;
        EditorApplication.update -= Poll;
        string log;
        lock (output) log = output.ToString();
        int exit = running.ExitCode;
        running.Dispose();
        running = null;
        if (exit != 0 || !log.Contains("BUILD_OK"))
        {
            Debug.LogError("[ocgcore] Build failed (exit " + exit + "):\n" + log);
            return;
        }
        string id = ReadBuildId();
        if (log.Contains("DEPLOYED"))
        {
            if (File.Exists(PendingMark)) File.Delete(PendingMark);
            AssetDatabase.Refresh();
            Debug.Log("[ocgcore] Built and deployed core " + id + ".");
        }
        else
        {
            File.WriteAllText(PendingMark, id);
            Debug.LogWarning("[ocgcore] Built core " + id + ", but the editor has the old DLL loaded. " +
                "Restart Unity: the new DLL is copied in at startup.");
        }
    }

    static void TryDeploy(bool startup)
    {
        if (!File.Exists(BuiltDll)) { File.Delete(PendingMark); return; }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PluginDll));
            File.Copy(BuiltDll, PluginDll, true);
            File.Delete(PendingMark);
            Debug.Log("[ocgcore] Deployed pending core " + ReadBuildId() + (startup ? " at editor start." : "."));
            // Refreshing during the domain load is unsafe: wait for the editor to finish loading.
            EditorApplication.delayCall += AssetDatabase.Refresh;
        }
        catch (IOException)
        {
            // Still loaded (a domain reload, not a fresh start): keep the mark for the next start.
        }
    }

    static string ReadBuildId()
    {
        string path = Path.Combine(BuildDir, "build", "build_id.txt");
        return File.Exists(path) ? File.ReadAllText(path).Trim() : "?";
    }
}
