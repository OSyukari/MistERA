using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using MistEra.Updates;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MistEra.Updater;

internal sealed class Handoff
{
    public int schema;
    public string mode, nonce, root, executable, archive, stagedRoot, createdUtc;
    public long parentStartedTicks;
    public GameRelease manifest;
    public bool approved;
}

internal sealed class Change
{
    public string path, source;
    public UpdateFile before, after;
}

internal sealed class Journal
{
    public int schema = 1;
    public string nonce, state;
    public List<Change> changes = new();
    public List<string> notices = new();
}

internal static class Program
{
    private static string logPath;
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr window, string text, string caption, uint type);

    public static int Main(string[] args)
    {
        try
        {
            Run(args);
            return 0;
        }
        catch (Exception ex)
        {
            string message = ex.Message + (logPath == null ? "" : "\nDiagnostic log: " + logPath);
            Console.Error.WriteLine(ex);
            try
            {
                if (logPath != null)
                {
                    NoLinks(logPath);
                    File.AppendAllText(logPath, DateTime.UtcNow.ToString("O") + " " + ex + Environment.NewLine);
                }
            }
            catch { }
            if (OperatingSystem.IsWindows()) MessageBoxW(IntPtr.Zero, message, "MistEra updater", 0x10);
            return 1;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static string Resolve(string root, string relative)
    {
        return UpdateValidation.Resolve(root, relative);
    }

    private static void NoLinks(string path)
    {
        UpdateValidation.NoLinks(path);
    }

    internal static string Hash(string path)
    {
        return UpdateFiles.Hash(path);
    }

    private static bool Matches(string path, UpdateFile file) => File.Exists(path) && new FileInfo(path).Length == file.size && Paths.Equals(Hash(path), file.sha256);
    private static bool SameSize(string path, UpdateFile file) => File.Exists(path) && new FileInfo(path).Length == file.size;
    private static bool SameFile(UpdateFile a, UpdateFile b) => a.size == b.size && Paths.Equals(a.sha256, b.sha256);

    // Progress for the player: the helper runs in its own console window while the game is closed.
    private static void Say(string message)
    {
        Console.WriteLine(message);
        try { if (logPath != null) File.AppendAllText(logPath, DateTime.UtcNow.ToString("O") + " " + message + Environment.NewLine); }
        catch { }
    }

    private static readonly Stopwatch progressClock = Stopwatch.StartNew();
    private static long nextProgress;

    private static void Progress(string stage, int done, int total)
    {
        if (done < total && progressClock.ElapsedMilliseconds < nextProgress) return;
        nextProgress = progressClock.ElapsedMilliseconds + 500;
        Console.WriteLine(stage + " " + done + "/" + total + (total > 0 ? " (" + (done * 100 / total) + "%)" : ""));
    }

    private static void AtomicJson(string path, object value)
    {
        NoLinks(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + ".tmp";
        NoLinks(temporary);
        using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(output, leaveOpen: true))
        {
            writer.Write(JsonConvert.SerializeObject(value, Formatting.Indented));
            writer.Flush();
            output.Flush(true);
        }
        File.Move(temporary, path, true);
    }

    private static Dictionary<string, string> Arguments(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Length; i += 2)
        {
            Require(i + 1 < args.Length && args[i] is "--root" or "--pid" or "--started" or "--ticket" or "--recover" or "--repair", "Invalid helper arguments.");
            Require(result.TryAdd(args[i], args[i + 1]), "Duplicate helper argument.");
        }
        return result;
    }

    internal static Handoff ReadHandoff(string path)
    {
        NoLinks(path);
        Require(new FileInfo(path).Length <= 32 * 1024 * 1024, "Handoff JSON is too large.");
        using var reader = new JsonTextReader(new StringReader(File.ReadAllText(path, new System.Text.UTF8Encoding(false, true))))
            { MaxDepth = 64, DateParseHandling = DateParseHandling.None };
        var json = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error, CommentHandling = CommentHandling.Load });
        Require(!reader.Read(), "Expected a single handoff JSON object.");
        // Approval is an authority boundary: require a real JSON Boolean, never scalar coercion.
        JToken approval = json["approved"];
        Require(approval != null && approval.Type == JTokenType.Boolean, "Handoff approval must be a JSON Boolean.");
        bool approved = approval.Value<bool>();
        json.Remove("approved");
        var ticket = UpdateJson.Parse<Handoff>(json.ToString(Formatting.None));
        ticket.approved = approved;
        return ticket;
    }

    private static void Run(string[] args)
    {
        Require(OperatingSystem.IsWindows(), "This helper requires Windows.");
        try { Console.Title = "MistEra updater"; } catch { }
        // started by hand (the game cannot start after an interrupted update): repair the installation this helper is in
        if (args.Length == 0) { Repair(InstallationOfHelper(), null); return; }
        var options = Arguments(args);
        if (options.TryGetValue("--repair", out string repairRoot))
        {
            Require(options.Count == 1 || (options.Count == 3 && options.ContainsKey("--pid") && options.ContainsKey("--started")),
                "Repair usage: --repair <root> [--pid <game pid> --started <start ticks>].");
            Repair(repairRoot, options);
            return;
        }
        Require(options.ContainsKey("--root") && options.ContainsKey("--ticket"), "--root and --ticket are required.");
        string root = Path.GetFullPath(options["--root"]).TrimEnd(Path.DirectorySeparatorChar);
        Require(Paths.Equals(root, options["--root"]) && Directory.Exists(root), "Installation root must be canonical and exist.");
        NoLinks(root);
        string ticketRelative = options["--ticket"].Replace('\\', '/');
        var segments = ticketRelative.Split('/');
        Require(segments.Length == 4 && segments[0] == ".updates" && segments[1] == "transactions" &&
            Guid.TryParseExact(segments[2], "D", out _) && segments[3] == "handoff.json", "Ticket must be .updates/transactions/<guid>/handoff.json.");
        string ticketPath = Resolve(root, ticketRelative);
        string transaction = Path.GetDirectoryName(ticketPath);
        logPath = Resolve(transaction, "helper.log");
        var ticket = ReadHandoff(ticketPath);
        Require(ticket != null && ticket.schema == 1 && ticket.approved && ticket.mode is "build" or "restart", "Invalid or unapproved handoff.");
        Require(ticket.nonce == segments[2] && Paths.Equals(ticket.root, root), "Foreign handoff identity.");
        Require(DateTimeOffset.TryParse(ticket.createdUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var created) && created <= DateTimeOffset.UtcNow.AddMinutes(5), "Invalid handoff creation time.");
        string executable = Resolve(root, ticket.executable);
        Require(!ticket.executable.Contains('/') && !ticket.executable.Contains('\\') && ticket.executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "Executable must be a root-level .exe.");
        if (options.TryGetValue("--recover", out string recovery))
        {
            Require(options.Count == 3 && recovery == "rollback", "Recovery usage: --recover rollback --root <root> --ticket <ticket>.");
            using var installationLock = UpdateFiles.AcquireLock(root);
            NoGameProcesses(root);
            NoPendingTransactions(root, transaction);
            Rollback(root, transaction, ticket.nonce);
            return;
        }
        Require(options.Count == 4 && options.TryGetValue("--pid", out _) && options.TryGetValue("--started", out _), "Handoff requires --pid and --started.");
        string helper = Path.GetFullPath(Environment.ProcessPath);
        Require(helper.StartsWith(Resolve(transaction, "helper") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "Run the transaction-local helper copy, not UpdateTools directly.");
        Require(long.TryParse(options["--started"], out long started) && started == ticket.parentStartedTicks, "Parent start time does not match ticket.");
        using var parent = Process.GetProcessById(int.Parse(options["--pid"], CultureInfo.InvariantCulture));
        Require(parent.Id != Environment.ProcessId && parent.StartTime.ToUniversalTime().Ticks == started &&
            Paths.Equals(parent.MainModule.FileName, executable), "Parent process identity does not match handoff.");
        Require(DateTimeOffset.UtcNow - created < TimeSpan.FromHours(24), "Handoff expired; prepare it again in-game.");
        Say(ticket.mode == "build" ? "Preparing to install " + ticket.manifest?.version + "..." : "Preparing to restart...");
        // cheap completeness check while the game is still open, so a broken staging fails before the game quits
        ValidatePayload(root, transaction, ticket);
        AtomicJson(Resolve(transaction, "ready.json"), new { nonce = ticket.nonce, pid = Environment.ProcessId });
        Say("Waiting for the game to close...");
        Require(parent.WaitForExit(120000), "The game did not exit within 120 seconds. No files were installed.");
        using (var installationLock = UpdateFiles.AcquireLock(root))
        {
            NoGameProcesses(root);
            NoPendingTransactions(root, transaction);
            ApplyHandoff(root, transaction, ticket);
        }
        Say("Starting the game...");
        var launch = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = root };
        launch.ArgumentList.Add("--update-ack");
        launch.ArgumentList.Add(ticket.nonce);
        using var child = Process.Start(launch);
        Require(child != null, "Installation completed but game relaunch failed. Launch the game manually.");
        // A missing acknowledgement is not evidence that the build is faulty. Never auto-rollback.
        var acknowledgementDeadline = Stopwatch.StartNew();
        string ackPath = Resolve(transaction, "ack.json");
        while (acknowledgementDeadline.Elapsed < TimeSpan.FromSeconds(120) && !child.HasExited)
        {
            if (File.Exists(ackPath))
            {
                var ack = UpdateJson.Read<Acknowledgement>(ackPath);
                Require(ack.nonce == ticket.nonce, "Startup acknowledgement has a foreign nonce.");
                AtomicJson(Resolve(transaction, "acknowledged.json"), new { nonce = ticket.nonce, receivedUtc = DateTime.UtcNow.ToString("O") });
                break;
            }
            Thread.Sleep(500);
        }
        Say("Game launched. Recovery data retained in " + transaction);
    }

    // Called under the installation lock after the game exits. A failure before the journal
    // was published left the live build untouched. The next game boot can retire the staging.
    private static void ApplyHandoff(string root, string transaction, Handoff ticket)
    {
        try
        {
            string payload = ValidatePayload(root, transaction, ticket);
            if (ticket.mode == "build") Install(root, transaction, ticket, payload);
        }
        catch
        {
            try
            {
                if (ticket.mode == "build" && !File.Exists(Resolve(transaction, "build-journal.json")))
                    AtomicJson(Resolve(transaction, "failed-build.json"), new { ticket.nonce });
            }
            catch (Exception ex) { Say("Could not mark failed staging for cleanup: " + ex.Message); }
            throw;
        }
    }

    private sealed class Acknowledgement
    {
        public string nonce = null;
    }

    /// <summary>Installation root of a helper started by hand: the shipped UpdateTools\ copy, or a transaction's own
    /// .updates\transactions\&lt;id&gt;\helper\ copy (for when UpdateTools itself was half replaced).</summary>
    private static string InstallationOfHelper()
    {
        var folder = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(Environment.ProcessPath)));
        if (Paths.Equals(folder.Name, "UpdateTools") && folder.Parent != null) return folder.Parent.FullName;
        var transactions = folder.Parent?.Parent;
        if (Paths.Equals(folder.Name, "helper") && transactions != null && Paths.Equals(transactions.Name, "transactions") &&
            transactions.Parent != null && Paths.Equals(transactions.Parent.Name, ".updates") && transactions.Parent.Parent != null)
            return transactions.Parent.Parent.FullName;
        throw new InvalidOperationException("Run MistEra.Updater.exe from the game's UpdateTools folder.");
    }

    /// <summary>
    /// Finishes game installs left half done (build journal "prepared": power cut, killed helper) from their staged files,
    /// then starts the game. Started by the game when it finds one at startup (with --pid/--started: waits for the game
    /// to exit first), or by hand without arguments when the game cannot start at all.
    /// </summary>
    private static void Repair(string rootArgument, Dictionary<string, string> options)
    {
        string root = Path.GetFullPath(rootArgument).TrimEnd(Path.DirectorySeparatorChar);
        Require(Directory.Exists(root), "Installation root does not exist: " + root);
        NoLinks(root);
        logPath = Resolve(root, ".updates/repair.log");
        bool fromGame = options != null && options.ContainsKey("--pid");
        if (fromGame)
        {
            bool validPid = int.TryParse(options["--pid"], NumberStyles.None, CultureInfo.InvariantCulture, out int pid);
            bool validStart = long.TryParse(options["--started"], NumberStyles.None, CultureInfo.InvariantCulture, out long started);
            Require(validPid && validStart, "Invalid game process identity.");
            Process game = null;
            try { game = Process.GetProcessById(pid); }
            catch (ArgumentException) { }   // already exited
            using (game)
            {
                if (game != null && game.StartTime.ToUniversalTime().Ticks == started)
                {
                    Say("Waiting for the game to close...");
                    Require(game.WaitForExit(120000), "The game did not exit within 120 seconds. Nothing was changed; close it and run UpdateTools\\MistEra.Updater.exe.");
                }
            }
        }
        string repaired = null;
        using (var installationLock = UpdateFiles.AcquireLock(root))
        {
            NoGameProcesses(root);
            string transactions = Resolve(root, ".updates/transactions");
            if (Directory.Exists(transactions))
                foreach (string directory in Directory.EnumerateDirectories(transactions).OrderBy(p => p, StringComparer.Ordinal))
                {
                    NoLinks(directory);
                    string journalPath = Resolve(directory, "build-journal.json");
                    if (!File.Exists(journalPath) || UpdateJson.Read<Journal>(journalPath).state != "prepared") continue;
                    string id = Path.GetFileName(directory);
                    Require(Guid.TryParseExact(id, "D", out _), "Invalid build transaction: " + directory);
                    logPath = Resolve(directory, "helper.log");
                    FinishInstall(root, directory, id);
                    repaired = directory;
                }
        }
        if (repaired == null)
        {
            Say("No interrupted game update was found.");
            if (!fromGame) { MessageBoxW(IntPtr.Zero, "No interrupted game update was found. Nothing was changed.", "MistEra updater", 0x40); return; }
        }
        // the game that started this repair is restarted; by hand, the game is started too (the update is done)
        string executable = repaired != null ? ReadHandoff(Resolve(repaired, "handoff.json")).executable : null;
        if (executable == null)
        {
            string info = Resolve(root, ".updates/installed-build.json");
            executable = UpdateJson.Read<BuildInfo>(File.Exists(info) ? info : Resolve(root, "build-info.json")).executable;
        }
        Require(executable != null && !executable.Contains('/') && !executable.Contains('\\') && executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "Executable must be a root-level .exe.");
        Say("Starting the game...");
        var launch = new ProcessStartInfo(Resolve(root, executable)) { UseShellExecute = false, WorkingDirectory = root };
        if (repaired != null)
        {
            launch.ArgumentList.Add("--update-ack");
            launch.ArgumentList.Add(Path.GetFileName(repaired));
        }
        using var child = Process.Start(launch);
        Require(child != null, "The update is complete but the game could not be started. Launch the game manually.");
    }

    /// <summary>
    /// Completes an install whose journal was written but not committed: every change is applied again from the staged
    /// files (the journal is only written once all backups are durable, and staged sources are copied, never moved).
    /// Targets already holding their new bytes are skipped; a target holding neither its old nor its new bytes stops the
    /// repair (an edit made in between). When a staged source is gone, the previous version is restored instead.
    /// </summary>
    private static void FinishInstall(string root, string transaction, string nonce)
    {
        string path = Resolve(transaction, "build-journal.json");
        var journal = UpdateJson.Read<Journal>(path);
        Require(journal != null && journal.schema == 1 && journal.nonce == nonce && journal.changes != null, "Invalid recovery journal.");
        if (journal.state != "prepared") return;
        Say("Finishing the interrupted game update...");
        bool[] installed = CheckRecoveryTargets(root, journal);
        try
        {
            ResumeInstall(root, transaction, journal, installed);
        }
        catch (Exception ex)
        {
            Say("Could not finish the update: " + ex.Message + " Restoring the previous version.");
            RecoverOrReport(root, transaction, nonce);
        }
    }

    private static void ResumeInstall(string root, string transaction, Journal journal, bool[] installed)
    {
        string nonce = journal.nonce;
        string prefix = Path.GetFullPath(transaction).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        for (int i = 0; i < journal.changes.Count; i++)
        {
            var change = journal.changes[i];
            if (change.after == null || installed[i]) continue;
            // only ever copy from this transaction's own staging
            Require(change.source != null && Path.GetFullPath(change.source).StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "Invalid staged source.");
            NoLinks(change.source);
            Require(Matches(change.source, change.after), "Missing or corrupt staged file: " + change.path);
        }
        for (int i = 0; i < journal.changes.Count; i++)
        {
            Progress("Installing", i + 1, journal.changes.Count);
            var change = journal.changes[i];
            string target = Resolve(root, change.path);
            ClearReplacementTemp(target, nonce);
            if (installed[i]) continue;
            if (change.after == null) { if (File.Exists(target)) File.Delete(target); continue; }
            NoLinks(change.source);
            Replace(change.source, target, nonce);
        }
        journal.state = "committed";
        AtomicJson(Resolve(transaction, "build-journal.json"), journal);
        Say("Installation complete.");
    }

    /// <summary>Recovery checks shared by rollback and repair: safe targets and hashes, and every target holding either
    /// its old or its new bytes. Returns per change whether the target already holds its new state.</summary>
    private static bool[] CheckRecoveryTargets(string root, Journal journal)
    {
        var installed = new bool[journal.changes.Count];
        var seen = new HashSet<string>(Paths);
        for (int i = 0; i < journal.changes.Count; i++)
        {
            var change = journal.changes[i];
            Require(change != null && seen.Add(change.path) && (!Protected(change.path) ||
                (EditableSidecar(change.path) && change.before == null && change.after != null) ||
                change.path is ".updates/installed-build.json" or ".updates/installed-files.json"), "Unsafe recovery target.");
            Resolve(root, change.path);
            Require(change.before != null || change.after != null, "Empty recovery change.");
            foreach (var file in new[] { change.before, change.after }.Where(f => f != null))
                Require(file.path == change.path && file.size >= 0 && file.sha256 != null && file.sha256.Length == 64 && file.sha256.All(Uri.IsHexDigit), "Invalid recovery hashes.");
            string target = Resolve(root, change.path);
            Require(!Directory.Exists(target), "Recovery target is a directory: " + change.path);
            if (File.Exists(target))
            {
                installed[i] = change.after != null && Matches(target, change.after);
                Require(installed[i] || (change.before != null && Matches(target, change.before)), "Recovery blocked by a local edit: " + change.path);
            }
            else installed[i] = change.after == null;
        }
        return installed;
    }

    private static void NoGameProcesses(string root)
    {
        foreach (var process in Process.GetProcesses())
        using (process)
        {
            if (process.Id == Environment.ProcessId) continue;
            string path;
            try { path = process.MainModule?.FileName; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // A player with this executable name must not be silently ignored when access is denied.
                string candidate = Resolve(root, process.ProcessName + ".exe");
                Require(!File.Exists(candidate), "Cannot inspect a potentially running game process: " + process.Id);
                continue;
            }
            if (path == null) continue;
            Require(!Paths.Equals(Path.GetDirectoryName(path), root), "Another process in this installation is running: " + process.Id);
        }
    }

    private static void NoPendingTransactions(string root, string current)
    {
        string transactions = Resolve(root, ".updates/transactions");
        foreach (string directory in Directory.EnumerateDirectories(transactions))
        {
            NoLinks(directory);
            if (Paths.Equals(directory, current)) continue;
            string build = Resolve(directory, "build-journal.json");
            if (File.Exists(build))
            {
                var journal = UpdateJson.Read<Journal>(build);
                Require(journal.schema == 1 && journal.state is "committed" or "rolledBack", "Another build transaction requires recovery: " + directory);
            }
            string mod = Resolve(directory, "journal.json");
            if (File.Exists(mod))
            {
                var journal = UpdateJson.Read<TransactionJournal>(mod);
                Require(journal.schema == 1 && journal.state is "committed" or "rolledBack", "A mod transaction requires recovery: " + directory);
            }
        }
    }

    /// <summary>
    /// Checks the handoff and returns the staged build folder to install (null for a plain restart). The game hashed the
    /// archive against the release manifest and extracted it right after the download (7z checks each file's CRC), so
    /// this only checks the staged tree is complete: listed files at their sizes, nothing unlisted, matching identity.
    /// </summary>
    private static string ValidatePayload(string root, string transaction, Handoff ticket)
    {
        if (ticket.mode == "restart")
        {
            Require(ticket.manifest == null && ticket.archive == null && ticket.stagedRoot == null, "Restart handoff cannot contain installation data.");
            return null;
        }
        Require(ticket.manifest != null, "Build handoff has no manifest.");
        UpdateValidation.ValidateBuild(ticket.manifest);
        Require(Paths.Equals(ticket.manifest.executable, ticket.executable), "Manifest executable differs from the installed game.");
        string installedInfo = Resolve(root, ".updates/installed-build.json");
        BuildInfo installed = UpdateJson.Read<BuildInfo>(File.Exists(installedInfo) ? installedInfo : Resolve(root, "build-info.json"));
        Require(installed.channel == ticket.manifest.channel && installed.platform == ticket.manifest.platform &&
            ticket.manifest.buildNumber > installed.buildNumber, "Build is not newer or belongs to a different platform/channel.");
        string archive = Resolve(root, ticket.archive);
        string staged = Resolve(root, ticket.stagedRoot);
        Require(archive.StartsWith(transaction + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            staged.StartsWith(transaction + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "Build data must be transaction-local.");
        Require(File.Exists(archive) && new FileInfo(archive).Length == ticket.manifest.size, "Archive size mismatch.");
        Require(!File.Exists(Resolve(transaction, "build-journal.json")), "Transaction was already applied; use explicit recovery.");
        Say("Checking the downloaded files...");
        ValidateTree(staged, ticket.manifest);
        return staged;
    }

    // tools = the folder holding 7z.exe/7z.dll and the archive password: this helper's own transaction-local copy of UpdateTools
    internal static void Extract(string tools, string archive, string destination, long archiveSize, string payloadRoot)
    {
        long limit = Math.Min(UpdateValidation.MaximumExpandedSize, Math.Max(1024L * 1024 * 1024, archiveSize > long.MaxValue / 200 ? long.MaxValue : archiveSize * 200));
        long total = SevenZip.Inspect(tools, archive, payloadRoot, default, limit);
        Require(new DriveInfo(Path.GetPathRoot(destination)).AvailableFreeSpace > total + 64L * 1024 * 1024, "Insufficient disk space for extraction.");
        SevenZip.Extract(tools, archive, destination, payloadRoot, default, limit);
    }

    private static Dictionary<string, UpdateFile> Inventory(string root, FileInventory inventory)
    {
        Require(inventory != null && inventory.schema == 1 && inventory.files != null && inventory.files.Count <= 200000, "Invalid file inventory.");
        var files = new Dictionary<string, UpdateFile>(Paths);
        foreach (var item in inventory.files)
        {
            Require(item != null && item.size >= 0 && item.sha256 != null && item.sha256.Length == 64 && item.sha256.All(Uri.IsHexDigit), "Invalid inventory hash or size.");
            Resolve(root, item.path);
            string path = item.path.Replace('\\', '/');
            Require(!Protected(path) && !Paths.Equals(path, "game-files.json") && !path.EndsWith(".incoming", StringComparison.OrdinalIgnoreCase) && !EditableSidecar(path), "Inventory targets a protected path: " + path);
            Require(files.TryAdd(path, item), "Duplicate inventory path.");
        }
        return files;
    }

    private static void ValidateTree(string tree, GameRelease manifest)
    {
        var files = Inventory(tree, UpdateJson.Read<FileInventory>(Resolve(tree, "game-files.json")));
        foreach (var item in files.Values) Require(SameSize(Resolve(tree, item.path), item), "Payload file missing or incomplete: " + item.path);
        foreach (string path in EnumerateSafe(tree))
        {
            string relative = Path.GetRelativePath(tree, path).Replace('\\', '/');
            Require(Paths.Equals(relative, "game-files.json") || files.ContainsKey(relative), "Unlisted payload file: " + relative);
        }
        Require(files.ContainsKey(manifest.executable) && files.ContainsKey("build-info.json"), "Payload lacks executable or build identity.");
        var embedded = UpdateJson.Read<BuildInfo>(Resolve(tree, "build-info.json"));
        Require(embedded.schema == manifest.schema && embedded.buildId == manifest.buildId && embedded.buildNumber == manifest.buildNumber &&
            embedded.version == manifest.version && embedded.platform == manifest.platform && embedded.channel == manifest.channel &&
            embedded.minimumUpdaterProtocol == manifest.minimumUpdaterProtocol && embedded.executable == manifest.executable, "Embedded build identity does not match manifest.");
    }

    private static IEnumerable<string> EnumerateSafe(string root)
    {
        NoLinks(root);
        foreach (string file in Directory.EnumerateFiles(root)) { NoLinks(file); yield return file; }
        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            NoLinks(directory);
            foreach (string file in EnumerateSafe(directory)) yield return file;
        }
    }

    private static bool Editable(string path) => path.StartsWith("Presets/", StringComparison.OrdinalIgnoreCase) || Paths.Equals(path, "Mods/Assetpacks/Image_Generation_Config.json");
    private static bool EditableSidecar(string path)
    {
        int marker = path.LastIndexOf(".incoming", StringComparison.OrdinalIgnoreCase);
        if (marker < 0 || !Editable(path.Substring(0, marker))) return false;
        string suffix = path.Substring(marker + ".incoming".Length);
        if (suffix.Length == 0) return true;
        string[] parts = suffix.Split('.');
        return parts.Length is 2 or 3 && parts[0] == "" && parts[1].Length == 64 && parts[1].All(Uri.IsHexDigit) &&
            (parts.Length == 2 || (parts[2].Length > 0 && parts[2].All(c => c >= '0' && c <= '9')));
    }
    private static bool Protected(string path) => path.StartsWith(".updates/", StringComparison.OrdinalIgnoreCase) || Paths.Equals(path, ".updates") ||
        path.StartsWith("Save/", StringComparison.OrdinalIgnoreCase) || Paths.Equals(path, "Save") ||
        (path.StartsWith("Mods/", StringComparison.OrdinalIgnoreCase) && !Editable(path)) || Paths.Equals(path, "Mods") ||
        path.Split('/').Any(p => Paths.Equals(p, "_generated") || p.EndsWith(".texcache", StringComparison.OrdinalIgnoreCase));

    private static void Install(string root, string transaction, Handoff ticket, string payload)
    {
        string journalPath = Resolve(transaction, "build-journal.json");
        Require(!File.Exists(journalPath), "Transaction already has a journal; use explicit recovery.");
        var incoming = Inventory(payload, UpdateJson.Read<FileInventory>(Resolve(payload, "game-files.json")));
        string receipt = Resolve(root, ".updates/installed-files.json");
        string bootstrap = Resolve(root, "game-files.json");
        var old = File.Exists(receipt) ? Inventory(root, UpdateJson.Read<FileInventory>(receipt)) :
            File.Exists(bootstrap) ? Inventory(root, UpdateJson.Read<FileInventory>(bootstrap)) : new Dictionary<string, UpdateFile>(Paths);
        var merged = new Dictionary<string, UpdateFile>(Paths);
        var journal = new Journal { nonce = ticket.nonce, state = "prepared" };
        var targets = new HashSet<string>(Paths);
        // after: the incoming file's listed size/hash (from game-files.json), so staged sources are not hashed again
        void Add(string path, string source, bool createOnly = false, UpdateFile after = null)
        {
            Require(targets.Add(path), "Conflicting installation targets: " + path);
            string target = Resolve(root, path);
            // Unity needs short absolute paths. The .NET helper can use longer paths, but the
            // temporary name used by both install and rollback must fit a Windows component.
            if (target.Length >= 260)
                throw new PathTooLongException("Path too long for Windows: " + target + ". Move the game to a shorter folder and retry.");
            if (Path.GetFileName(target + "." + ticket.nonce + ".tmp").Length > 255)
                throw new PathTooLongException("File name too long for replacement: " + path + ". A shorter file name is needed in the package.");
            Require(!Directory.Exists(target), "File target is a directory: " + path);
            UpdateFile Describe(string file) => new UpdateFile { path = path, size = new FileInfo(file).Length, sha256 = Hash(file) };
            // the replaced file is hashed once: its backup and rollback are checked against this
            var before = File.Exists(target) ? Describe(target) : null;
            Require(!createOnly || before == null, "Incoming default appeared during preparation: " + path);
            journal.changes.Add(new Change { path = path, source = source, before = before,
                after = source == null ? null : after != null ? new UpdateFile { path = path, size = after.size, sha256 = after.sha256 } : Describe(source) });
        }
        Say("Comparing game files...");
        int compared = 0;
        foreach (var pair in incoming)
        {
            Progress("Comparing", ++compared, incoming.Count);
            string path = pair.Key;
            string target = Resolve(root, path);
            bool editable = Editable(path);
            old.TryGetValue(path, out var prior);
            // Unchanged between builds and still its shipped size: nothing to install, nothing to hash. Edited defaults
            // (Presets, image config) always take the hash path below so a local edit is never overwritten.
            if (!editable && prior != null && SameFile(prior, pair.Value) && SameSize(target, pair.Value)) { merged.Add(path, pair.Value); continue; }
            if (Matches(target, pair.Value)) { merged.Add(path, pair.Value); continue; }
            // Only editable defaults are protected from local edits; any other game file is replaced (and backed up).
            if (editable && File.Exists(target) && (prior == null || !Matches(target, prior)))
            {
                string alternate = path + ".incoming";
                int collision = 0;
                while (File.Exists(Resolve(root, alternate)) || Directory.Exists(Resolve(root, alternate)))
                {
                    if (Matches(Resolve(root, alternate), pair.Value)) break;
                    alternate = path + ".incoming." + pair.Value.sha256.ToLowerInvariant() + (collision == 0 ? "" : "." + collision);
                    collision++;
                }
                // Reusing identical bytes is not proof of ownership. Only newly created sidecars
                // belong to this transaction; keep sidecars out of the game-file receipt/cleanup.
                if (!File.Exists(Resolve(root, alternate))) Add(alternate, Resolve(payload, path), createOnly: true);
                string notice = "Preserved local default; incoming version saved as " + alternate;
                journal.notices.Add(notice);
                Console.WriteLine(notice);
                if (prior != null) merged.Add(path, prior);
                continue;
            }
            Add(path, Resolve(payload, path), after: pair.Value);
            merged.Add(path, pair.Value);
        }
        foreach (var pair in old)
        {
            if (incoming.ContainsKey(pair.Key)) continue;
            string target = Resolve(root, pair.Key);
            if (Matches(target, pair.Value)) Add(pair.Key, null);
            else if (File.Exists(target))
            {
                string notice = "Preserved modified obsolete file: " + pair.Key;
                journal.notices.Add(notice);
                Console.WriteLine(notice);
            }
        }
        string metadata = Resolve(transaction, "metadata");
        Directory.CreateDirectory(metadata);
        AtomicJson(Resolve(metadata, "installed-build.json"), new BuildInfo
        {
            schema = ticket.manifest.schema, buildId = ticket.manifest.buildId, buildNumber = ticket.manifest.buildNumber,
            version = ticket.manifest.version, platform = ticket.manifest.platform, channel = ticket.manifest.channel,
            minimumUpdaterProtocol = ticket.manifest.minimumUpdaterProtocol, executable = ticket.manifest.executable
        });
        AtomicJson(Resolve(metadata, "installed-files.json"), new FileInventory { schema = 1, files = merged.Values.ToList() });
        Add(".updates/installed-build.json", Resolve(metadata, "installed-build.json"));
        Add(".updates/installed-files.json", Resolve(metadata, "installed-files.json"));
        Add("game-files.json", Resolve(payload, "game-files.json"));
        long backupSize = journal.changes.Where(c => c.before != null).Sum(c => c.before.size);
        long copySize = journal.changes.Where(c => c.source != null).Sum(c => new FileInfo(c.source).Length);
        Require(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace > checked(backupSize + copySize + 64L * 1024 * 1024), "Insufficient free space for backups and installation.");
        // All backups are durable before publishing a journal that permits live mutations.
        var backups = journal.changes.Where(c => c.before != null).ToList();
        Say("Backing up " + backups.Count + " files...");
        for (int i = 0; i < backups.Count; i++)
        {
            Progress("Backing up", i + 1, backups.Count);
            var change = backups[i];
            string backup = Resolve(transaction, "backup/" + change.path);
            // A killed helper may have left an incomplete copy here. No journal exists yet,
            // so the live file is still authoritative. Never truncate a possibly linked file.
            if (File.Exists(backup)) File.Delete(backup);
            CopyDurable(Resolve(root, change.path), backup);
            Require(SameSize(backup, change.before), "Backup copy is incomplete: " + change.path);
        }
        AtomicJson(journalPath, journal);
        Say("Installing " + journal.changes.Count + " changes...");
        try
        {
            for (int i = 0; i < journal.changes.Count; i++)
            {
                Progress("Installing", i + 1, journal.changes.Count);
                var change = journal.changes[i];
                string target = Resolve(root, change.path);
                Require(change.before == null ? !File.Exists(target) : SameSize(target, change.before), "Installation target changed during preparation: " + change.path);
                if (change.source == null) File.Delete(target);
                else
                {
                    Require(SameSize(change.source, change.after), "Staged source changed during installation: " + change.path);
                    // installed copies need no per-file flush: a power cut mid-install is recovered from the durable backups
                    Replace(change.source, target, ticket.nonce, durable: false);
                }
            }
            journal.state = "committed";
            AtomicJson(journalPath, journal);
            Say("Installation complete.");
        }
        catch
        {
            RecoverOrReport(root, transaction, ticket.nonce);
            throw;
        }
    }

    private static void CopyDurable(string source, string target, bool durable = true)
    {
        NoLinks(source);
        NoLinks(target);
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        using var input = File.OpenRead(source);
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
        output.Flush(durable);
    }

    private static void ClearReplacementTemp(string target, string nonce)
    {
        string temporary = target + "." + nonce + ".tmp";
        // An older helper may have prepared a journal before discovering an impossible
        // filename. No such temp could exist, and probing it can itself block rollback.
        if (Path.GetFileName(temporary).Length > 255) return;
        NoLinks(temporary);
        if (File.Exists(temporary)) File.Delete(temporary);
    }

    private static void Replace(string source, string target, string nonce, bool durable = true)
    {
        string temporary = target + "." + nonce + ".tmp";
        NoLinks(temporary);
        Require(!File.Exists(temporary), "Replacement temporary file already exists: " + temporary);
        CopyDurable(source, temporary, durable);
        File.Move(temporary, target, true);
    }

    private static void RecoverOrReport(string root, string transaction, string nonce)
    {
        try { Rollback(root, transaction, nonce); }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Rollback failed: " + ex.Message + " Keep " + transaction +
                " for recovery. Close the game and run UpdateTools\\MistEra.Updater.exe to retry repair.", ex);
        }
    }

    private static void Rollback(string root, string transaction, string nonce)
    {
        string path = Resolve(transaction, "build-journal.json");
        var journal = UpdateJson.Read<Journal>(path);
        Require(journal != null && journal.schema == 1 && journal.nonce == nonce && journal.state is "prepared" or "committed" or "rolledBack" && journal.changes != null, "Invalid recovery journal.");
        if (journal.state == "rolledBack") return;
        CheckRecoveryTargets(root, journal);
        foreach (var change in journal.changes)
            if (change.before != null) Require(Matches(Resolve(transaction, "backup/" + change.path), change.before), "Recovery backup is missing or corrupt: " + change.path);
        foreach (var change in journal.changes.AsEnumerable().Reverse())
        {
            string target = Resolve(root, change.path);
            ClearReplacementTemp(target, nonce);
            if (change.before != null && Matches(target, change.before)) continue;
            if (change.before != null) Replace(Resolve(transaction, "backup/" + change.path), target, nonce);
            else if (File.Exists(target)) File.Delete(target);
        }
        journal.state = "rolledBack";
        AtomicJson(path, journal);
        Console.WriteLine("Rollback complete. Recovery data retained in " + transaction);
    }
}
