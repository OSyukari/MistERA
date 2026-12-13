using System.Diagnostics;
using System.Text;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// The whole window is one WebView2: ui/app.html (embedded) holds the folder tree, the pipeline buttons and the preview; the root's
/// _image_database.html - the Unity report template filled by Workspace.WriteReport - shows in its frame, served from the root through
/// a virtual host so its relative image links work. The page asks for native work with chrome.webview messages (OnMessage); the report
/// frame reads and writes its database / override files through the app (OnFrameMessage) instead of a folder picker.
/// </summary>
sealed class MainWindow : Form
{
    const string AppHost = "app.mistera.invalid";
    const string AppUrl = "https://" + AppHost + "/app.html";
    const string FolderHost = "folder.mistera.invalid";
    static readonly string[] ReportFiles = { ImageWorkFolders.DatabaseFileName, ImageWorkFolders.OverrideFileName };

    readonly WebView2 view = new() { Dock = DockStyle.Fill };
    readonly Settings settings = Settings.Load();
    readonly Workspace workspace;
    readonly Stopwatch progressClock = Stopwatch.StartNew();
    CancellationTokenSource operation;
    PendingRun pending;
    LaunchRequest launch;
    bool ready, closeWhenIdle;
    string mappedRoot;
    long lastProgress = -1000;

    public MainWindow(LaunchRequest launch)
    {
        this.launch = launch;
        workspace = new Workspace(settings);
        Text = "Mist Era Image Classifier";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 560);
        ClientSize = new Size(1500, 900);
        Controls.Add(view);
        Load += async (_, _) => await InitializeViewAsync();
        FormClosing += (_, e) =>
        {
            if (operation == null) return;
            e.Cancel = true;
            closeWhenIdle = true;
            operation.Cancel();
        };
    }

    async Task InitializeViewAsync()
    {
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.DataDirectory, "WebView2"));
            await view.EnsureCoreWebView2Async(environment);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(this, "This app needs the Microsoft Edge WebView2 Runtime. Install the Evergreen Runtime from " +
                "https://developer.microsoft.com/microsoft-edge/webview2/ and start the app again.", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }

        var core = view.CoreWebView2;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.IsStatusBarEnabled = false;
        core.AddWebResourceRequestedFilter("https://" + AppHost + "/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (!e.Request.Uri.StartsWith(AppUrl, StringComparison.Ordinal)) return;
            e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(Workspace.ReadResource("app.html")), false),
                200, "OK", "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        };
        core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(AppUrl, StringComparison.Ordinal);
        // the report frame may only show the report; an image link opens the file in the system viewer instead
        core.FrameNavigationStarting += (_, e) =>
        {
            if (e.Uri == "about:blank" || IsReportUrl(e.Uri)) return;
            e.Cancel = true;
            OpenRootFile(e.Uri);
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            OpenRootFile(e.Uri);
        };
        core.FrameCreated += (_, e) =>
        {
            var frame = e.Frame;
            frame.WebMessageReceived += (_, m) => OnFrameMessage(frame, m);
        };
        core.WebMessageReceived += (_, e) =>
        {
            if (!e.Source.StartsWith(AppUrl, StringComparison.Ordinal)) return;
            OnMessage(JObject.Parse(e.WebMessageAsJson));
        };
        core.Navigate(AppUrl);
    }

    // ---------------------------------------------------------------- page messages

    async void OnMessage(JObject message)
    {
        switch ((string)message["cmd"])
        {
            case "ready":
                ready = true;
                Post(new { type = "settings", settings });
                SendState(false, "Loading folders...");
                if (launch != null) { var request = launch; launch = null; ApplyLaunch(request); }
                else await RefreshAsync(true);
                break;
            case "settings":
                string root = settings.root;
                ApplySettings(message["settings"]);
                if (!string.Equals(root, settings.root, StringComparison.OrdinalIgnoreCase)) await RefreshAsync(true);
                break;
            case "browse":
                await BrowseAsync((string)message["field"]);
                break;
            case "refresh":
                await RefreshAsync(false);
                break;
            case "select":
                settings.unselected = message["unselected"]?.ToObject<List<string>>() ?? new List<string>();
                SaveSettings();
                break;
            case "verify":
                try { workspace.SetVerified(message["names"].ToObject<List<string>>(), (bool)message["on"]); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { SendState(false, "OK not saved: " + e.Message, error: true); }
                SendFolders();
                break;
            case "selectFromReport":
                var status = workspace.ApplyReportSelection();
                SaveSettings();
                SendFolders();
                SendState(false, status);
                break;
            case "run":
                ApplySettings(message["settings"]);
                await RunAsync((string)message["action"], message["names"]?.ToObject<List<string>>(), message["force"]?.Value<bool>() ?? false);
                break;
            case "confirm":
                await ExecuteAsync();
                break;
            case "discard":
                pending = null;
                Post(new { type = "plan", plan = (object)null });
                SendState(false, "Preview discarded; nothing changed.");
                break;
            case "cancel":
                operation?.Cancel();
                break;
            case "open":
                var f = workspace.Find((string)message["name"]);
                if (f != null && Directory.Exists(f.path)) Process.Start(new ProcessStartInfo(f.path) { UseShellExecute = true });
                break;
        }
    }

    /// <summary>The report frame's file access (template writeReportFile): { cmd: "reportFile", id, name, text | null } reads (text null)
    /// or writes one of the report's own files next to it; answers { type: "reportFile", id, text | error }.</summary>
    void OnFrameMessage(CoreWebView2Frame frame, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith("https://" + FolderHost + "/", StringComparison.Ordinal) || mappedRoot == null) return;
        var message = JObject.Parse(e.WebMessageAsJson);
        if ((string)message["cmd"] != "reportFile") return;
        var id = message["id"];
        string name = (string)message["name"], text = (string)message["text"];
        try
        {
            if (Array.IndexOf(ReportFiles, name) < 0) throw new InvalidOperationException(name + " is not a report file");
            var path = Path.Combine(mappedRoot, name);
            if (text == null)
            {
                frame.PostWebMessageAsJson(JsonConvert.SerializeObject(new { type = "reportFile", id, text = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "" }));
                return;
            }
            File.WriteAllText(path, text, new UTF8Encoding(false));
            frame.PostWebMessageAsJson(JsonConvert.SerializeObject(new { type = "reportFile", id, text = "" }));
            // Save verified in the page changes the OK marks of the tree
            if (name == ImageWorkFolders.DatabaseFileName && operation == null)
            {
                workspace.ReloadVerified();
                SendFolders();
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
        {
            frame.PostWebMessageAsJson(JsonConvert.SerializeObject(new { type = "reportFile", id, error = ex.Message }));
        }
    }

    void ApplySettings(JToken token)
    {
        if (token == null) return;
        JsonConvert.PopulateObject(token.ToString(), settings);
        settings.batchSize = Math.Clamp(settings.batchSize, 1, 256);
        settings.lowConfidenceMode = Math.Clamp(settings.lowConfidenceMode, 0, 2);
        SaveSettings();
    }

    void SaveSettings()
    {
        try { settings.Save(); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
    }

    async Task BrowseAsync(string field)
    {
        string picked = null;
        if (field == "root" || field == "modelsFolder")
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = field == "root" ? settings.root : settings.modelsFolder, ShowNewFolderButton = false };
            if (dialog.ShowDialog(this) == DialogResult.OK) picked = dialog.SelectedPath;
        }
        else if (field == "rulesPath" || field == "masterListPath" || field == "characterDbPath")
        {
            string current = field == "rulesPath" ? settings.rulesPath : field == "masterListPath" ? settings.masterListPath : settings.characterDbPath;
            using var dialog = new OpenFileDialog { FileName = current, Filter = "JSON files (*.json)|*.json" };
            if (dialog.ShowDialog(this) == DialogResult.OK) picked = dialog.FileName;
        }
        if (picked == null) return;
        ApplySettings(new JObject { [field] = picked });
        Post(new { type = "settings", settings });
        if (field == "root") await RefreshAsync(true);
    }

    /// <summary>The Unity window's Exe buttons (also a second launch): the root, and only the given folder (and the folders under it) ticked.</summary>
    public async void ApplyLaunch(LaunchRequest request)
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        if (!ready) { launch = request; return; }
        if (request == null) return;
        if (!string.IsNullOrWhiteSpace(request.root)) settings.root = request.root;
        Post(new { type = "settings", settings });
        await RefreshAsync(true);
        if (!string.IsNullOrWhiteSpace(request.folder))
        {
            workspace.SelectOnly(request.folder);
            SaveSettings();
            SendFolders();
            Post(new { type = "focus", name = request.folder.Replace('\\', '/').Trim('/') });
            SendState(false, $"Ticked {workspace.Selected().Count} folder(s) under {request.folder}.");
        }
    }

    // ---------------------------------------------------------------- runs

    async Task RefreshAsync(bool showReport)
    {
        if (operation != null) return;
        SendState(false, "Loading folders...");
        try { await Task.Run(workspace.Refresh); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { SendState(false, "Folders not read: " + e.Message, error: true); return; }
        SendFolders();
        if (showReport) ShowReport();
        SendState(false, Directory.Exists(workspace.Root) ? $"{workspace.Folders.Count} work folders under {workspace.Root}." : "Choose the Mods folder (Root).");
    }

    async Task RunAsync(string action, List<string> names, bool force)
    {
        if (operation != null) return;
        var targets = new List<ImageReportFolder>();
        if (names != null) foreach (var name in names) { var f = workspace.Find(name); if (f != null) targets.Add(f); }
        else targets = workspace.Selected();
        if (targets.Count == 0 && action != "report" && action != "outdated") { SendState(false, "Tick at least one folder.", error: true); return; }

        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        pending = null;
        Post(new { type = "plan", plan = (object)null });
        var ct = cancellation.Token;
        string status = "";
        bool ok = false, error = false;
        try
        {
            if (!Directory.Exists(workspace.Root)) throw new InvalidOperationException("Choose the Mods folder (Root).");
            if (!File.Exists(settings.rulesPath.Trim())) throw new InvalidOperationException("Choose the rules JSON (Image_Generation_Config.json) under Settings.");
            SendState(true, "Starting...", cancellable: true);
            switch (action)
            {
                case "tag":
                    await Task.Run(() => workspace.TagAsync(targets, force || settings.retag, Progress, ct), ct);
                    // the tag lines stay in the log, the analysis lines follow
                    await Task.Run(() => workspace.Analyze(targets, Progress, ct, clearLog: false), ct);
                    status = $"Tagged and analyzed {targets.Count} folder(s)" + (workspace.Provider != null ? $" [{workspace.Provider}]" : "") + ". Report updated.";
                    break;
                case "analyze":
                    await Task.Run(() => workspace.Analyze(targets, Progress, ct), ct);
                    status = $"Analyzed {targets.Count} folder(s). Report updated.";
                    break;
                case "outdated":
                    await Task.Run(() =>
                    {
                        workspace.Refresh();
                        var outdated = workspace.Outdated();
                        workspace.Analyze(outdated, Progress, ct);
                        status = $"Analyzed {outdated.Count} outdated folder(s). Report updated.";
                    }, ct);
                    break;
                case "report":
                    status = "Report updated.";
                    break;
                case "move":
                case "rename":
                case "unmove":
                case "restore":
                    var run = await Task.Run(() => workspace.Preview(action, targets, Progress, ct), ct);
                    int total = 0;
                    foreach (var p in run.plans) total += p.plan.moves.Count;
                    foreach (var r in run.restores) total += r.preview.moves.Count;
                    pending = total > 0 ? run : null;
                    Post(new { type = "plan", plan = Workspace.Describe(run) });
                    status = total > 0 ? $"Preview: {total} image(s). Nothing changes until you confirm." : "Preview: nothing to do.";
                    if (action == "unmove" || action == "restore") { await Task.Run(workspace.Refresh); ok = true; return; }
                    break;
            }
            SendState(true, "Writing the report...");
            await Task.Run(workspace.WriteReport);
            ShowReport();
            ok = true;
        }
        catch (OperationCanceledException) { status = "Canceled."; }
        catch (Exception e)
        {
            status = "Stopped: " + e.Message;
            error = true;
        }
        finally
        {
            operation = null;
            SendFolders();
            Post(new { type = "log", lines = workspace.Log });
            SendState(false, status, ok: ok, error: error);
            if (closeWhenIdle) BeginInvoke(Close);
        }
    }

    /// <summary>Confirm on the preview: ExecuteModsPlans / RestoreModsNames / Move back to root, then the report.</summary>
    async Task ExecuteAsync()
    {
        if (operation != null || pending == null) return;
        var run = pending;
        pending = null;
        Post(new { type = "plan", plan = (object)null });
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        string status;
        bool ok = false, error = false;
        try
        {
            SendState(true, "Working...");
            await Task.Run(() => workspace.Execute(run, Progress));
            SendState(true, "Writing the report...");
            await Task.Run(workspace.WriteReport);
            ShowReport();
            int folders = run.plans.Count + run.restores.Count;
            status = run.action switch
            {
                "move" => "Moved to category folders",
                "rename" => "Renamed in category folders",
                "unmove" => "Moved back to the work folder root",
                _ => "Restored original names",
            } + $" in {folders} folder(s). Report updated.";
            ok = true;
        }
        catch (Exception e)
        {
            status = "Stopped: " + e.Message;
            error = true;
        }
        finally { operation = null; }
        SendFolders();
        Post(new { type = "log", lines = workspace.Log });
        SendState(false, status, ok: ok, error: error);
        if (closeWhenIdle) BeginInvoke(Close);
    }

    /// <summary>Progress from a worker thread, at most every 100 ms.</summary>
    void Progress(string status, float? fraction)
    {
        long now = progressClock.ElapsedMilliseconds;
        if (now - Interlocked.Read(ref lastProgress) < 100) return;
        Interlocked.Exchange(ref lastProgress, now);
        BeginInvoke(() => SendState(true, status, fraction, cancellable: operation != null && pending == null));
    }

    // ---------------------------------------------------------------- page updates

    void SendState(bool running, string status, float? fraction = null, bool cancellable = false, bool ok = false, bool error = false) =>
        Post(new { type = "state", running, status, fraction, cancellable, ok, error });

    void SendFolders()
    {
        var items = new List<object>();
        foreach (var f in workspace.Folders)
        {
            workspace.ImageCounts.TryGetValue(f.name, out int images);
            items.Add(new { name = f.name, images, tagged = f.hasTagFile, analyzed = f.cache?.analyzed, stale = f.stale });
        }
        Post(new
        {
            type = "folders", root = workspace.Root, items, unselected = settings.unselected,
            verified = new List<string>(workspace.Verified), verifiedError = workspace.VerifiedError,
        });
    }

    void ShowReport()
    {
        var core = view.CoreWebView2;
        if (core == null) return;
        if (!File.Exists(workspace.ReportPath)) { Post(new { type = "report", url = (string)null }); return; }
        if (mappedRoot != null) core.ClearVirtualHostNameToFolderMapping(FolderHost);
        core.SetVirtualHostNameToFolderMapping(FolderHost, workspace.Root, CoreWebView2HostResourceAccessKind.Allow);
        mappedRoot = workspace.Root;
        Post(new { type = "report", url = $"https://{FolderHost}/{ImageWorkFolders.ReportFileName}?t={DateTime.Now.Ticks}" });
    }

    static bool IsReportUrl(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Host == FolderHost && u.AbsolutePath == "/" + ImageWorkFolders.ReportFileName;

    /// <summary>Opens a file under the root (an image link of the report) with its default app.</summary>
    void OpenRootFile(string uri)
    {
        if (mappedRoot == null || !Uri.TryCreate(uri, UriKind.Absolute, out var u) || u.Host != FolderHost) return;
        string path = Path.GetFullPath(Path.Combine(mappedRoot, Uri.UnescapeDataString(u.AbsolutePath.TrimStart('/'))));
        if (!path.StartsWith(mappedRoot.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return;
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    void Post(object message) => view.CoreWebView2?.PostWebMessageAsJson(JsonConvert.SerializeObject(message));
}
