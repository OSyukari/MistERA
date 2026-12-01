using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// RPG Maker frame animations → animated WebP (Docs/Assets/Plan_RpgMakerAnimConvert.md part A). Scan detects the game and reports how
/// many sequences can be built (HTML report with first-frame thumbnails); Extract selected / Extract all / Ping-pong only decrypt the
/// frames and encode them with img2webp. Scan and export run on worker threads; the window polls them.
/// </summary>
public class RpgmAnimImportWindow : EditorWindow
{
    bool showSettings;
    bool showPicker = true;
    Vector2 scroll;
    Vector2 listScroll;

    RpgmScanResult scan;
    string scannedFolder;
    Task<(RpgmScanResult scan, string reportPath, string reportError)> scanTask;
    Task exportTask;
    RpgmExportProgress progress;
    string exportTitle = "Extract all";
    CancellationTokenSource cts;
    string lastError;
    string reportPath;

    readonly HashSet<string> selectedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> pngKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> builtKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    List<string> progressLog = new List<string>();
    string filterText = "";
    bool showDiskOnlyInList;
    string pickerStatus;

    // Mode 1 (Extract Images) state
    RpgmGame detectedGame;
    string detectedGameFolder;
    Task<RpgmGame> detectTask;

    // Mode 2 (Folder -> WebP) state
    List<RpgmAnimExporter.FolderImage> folderImages;
    List<RpgmAnimExporter.WebpSetDef> folderWebpSets;
    List<RpgmAnimExporter.FolderSequence> folderSeqs;
    string scannedAssembleFolder;
    string folderReportPath;
    Task<(List<RpgmAnimExporter.FolderImage> images, List<RpgmAnimExporter.WebpSetDef> sets, List<RpgmAnimExporter.FolderSequence> seqs, string reportPath, string reportError)> folderScanTask;
    readonly HashSet<string> folderSelectedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string folderFilter = "";
    string folderPickerStatus;
    bool showCustomPrefixes;
    Vector2 folderListScroll;

    static readonly string[] ModeLabels = { "Extract Images", "Assemble WebP" };
    static readonly string[] AssembleSourceLabels = { "Folder (2nd pass)", "RPG Maker Auto-Scan" };

    [MenuItem("Tools/RPG Maker Animation Import")]
    static void Open()
    {
        var window = GetWindow<RpgmAnimImportWindow>("RPG Maker Animations");
        window.minSize = new Vector2(460, 400);
    }

    bool Busy => scanTask != null || exportTask != null || detectTask != null || folderScanTask != null;

    void OnDisable()
    {
        cts?.Cancel();
    }

    static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    static string ToolPath(string path) => string.IsNullOrEmpty(path) ? "" : Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(ProjectRoot, path));

    static string TempRoot => Path.Combine(ProjectRoot, "Temp", "RpgMakerImport");

    static string EffectiveOutputFolder()
    {
        if (RpgmAnimSettings.UseAnimationSubfolder)
        {
            var game = RpgmAnimSettings.GameFolder;
            return string.IsNullOrEmpty(game) ? "" : Path.Combine(game, "_animation");
        }
        return RpgmAnimSettings.OutputFolder;
    }

    string ReportPathFor()
    {
        var eff = EffectiveOutputFolder();
        return string.IsNullOrEmpty(eff)
            ? Path.Combine(TempRoot, RpgmAnimReport.ReportName)
            : Path.Combine(eff, RpgmAnimReport.ReportName);
    }

    void Update()
    {
        if (detectTask != null && detectTask.IsCompleted) FinishDetect();
        if (folderScanTask != null && folderScanTask.IsCompleted) FinishFolderScan();
        if (scanTask != null && scanTask.IsCompleted) FinishScan();
        if (exportTask != null)
        {
            if (exportTask.IsCompleted) FinishExport();
            Repaint();
        }
    }

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        using (new EditorGUI.DisabledScope(Busy))
        {
            int curMode = RpgmAnimSettings.ActiveMode;
            int nextMode = GUILayout.Toolbar(curMode, ModeLabels, GUILayout.Height(26));
            if (nextMode != curMode)
            {
                RpgmAnimSettings.ActiveMode = nextMode;
                lastError = null;
                GUIUtility.ExitGUI();
            }
        }
        EditorGUILayout.Space(6);

        if (RpgmAnimSettings.ActiveMode == 0)
        {
            DrawExtractImagesMode();
        }
        else
        {
            using (new EditorGUI.DisabledScope(Busy))
            {
                int curSrc = RpgmAnimSettings.AssembleSource;
                int nextSrc = GUILayout.Toolbar(curSrc, AssembleSourceLabels, EditorStyles.miniButton);
                if (nextSrc != curSrc)
                {
                    RpgmAnimSettings.AssembleSource = nextSrc;
                    lastError = null;
                    GUIUtility.ExitGUI();
                }
            }
            EditorGUILayout.Space(4);
            if (RpgmAnimSettings.AssembleSource == 0)
            {
                DrawFolderAssembleMode();
            }
            else
            {
                DrawPaths();
                EditorGUILayout.Space();
                DrawSettings();
                EditorGUILayout.Space();
                DrawScan();
            }
        }

        DrawProgress();
        if (!string.IsNullOrEmpty(lastError)) EditorGUILayout.HelpBox(lastError, MessageType.Error);
        EditorGUILayout.EndScrollView();
    }

    // ---------------------------------------------------------------- Mode 1: Extract Images (raw, no processing)

    static string ExtractImagesOutputFolder()
    {
        if (RpgmAnimSettings.UseAnimationSubfolder)
        {
            var game = RpgmAnimSettings.GameFolder;
            return string.IsNullOrEmpty(game) ? "" : Path.Combine(game, "_animation");
        }
        return RpgmAnimSettings.OutputFolder;
    }

    void DrawExtractImagesMode()
    {
        EditorGUILayout.HelpBox("Extracts all raw .png images from an RPG Maker game (MV / MZ / VX Ace / Game.rgss3a) with decryption/unpacking only — no animation detection or re-encoding.", MessageType.None);
        using (new EditorGUI.DisabledScope(Busy))
        {
            FolderField(new GUIContent("Game folder", "RPG Maker MV/MZ or VX Ace game folder"),
                RpgmAnimSettings.GameFolder, v => RpgmAnimSettings.GameFolder = v, "Select RPG Maker game folder");
            using (new EditorGUI.DisabledScope(RpgmAnimSettings.UseAnimationSubfolder))
            {
                FolderField(new GUIContent("Output folder", "Where raw extracted .png images are written"),
                    RpgmAnimSettings.UseAnimationSubfolder ? ExtractImagesOutputFolder() : RpgmAnimSettings.OutputFolder,
                    v => RpgmAnimSettings.OutputFolder = v, "Select output folder");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                RpgmAnimSettings.UseAnimationSubfolder = EditorGUILayout.ToggleLeft(
                    new GUIContent("Output to <Game folder>/_animation", "Write extracted images into <Game folder>/_animation/"),
                    RpgmAnimSettings.UseAnimationSubfolder);
                RpgmAnimSettings.FlattenOutput = EditorGUILayout.ToggleLeft(
                    new GUIContent("Flat output (no subfolders)", "Off: keep original subfolders. On: put all PNGs directly in the output folder."),
                    RpgmAnimSettings.FlattenOutput);
            }
            RpgmAnimSettings.Overwrite = EditorGUILayout.Toggle(
                new GUIContent("Overwrite existing", "Off: skip PNGs that already exist"),
                RpgmAnimSettings.Overwrite);
        }

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            bool hasGame = !string.IsNullOrEmpty(RpgmAnimSettings.GameFolder);
            using (new EditorGUI.DisabledScope(Busy || !hasGame))
            {
                if (GUILayout.Button(detectTask != null ? "Detecting…" : "Detect", GUILayout.Width(80), GUILayout.Height(28)))
                {
                    StartDetect();
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("Extract all images", GUILayout.Height(28)))
                {
                    StartExtractAllImages();
                    GUIUtility.ExitGUI();
                }
            }
            var outDir = ExtractImagesOutputFolder();
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(outDir) || !Directory.Exists(outDir)))
            {
                if (GUILayout.Button("Open output", GUILayout.Width(96), GUILayout.Height(28)))
                    EditorUtility.RevealInFinder(outDir);
            }
        }

        if (detectedGame != null && string.Equals(detectedGameFolder, RpgmAnimSettings.GameFolder, StringComparison.OrdinalIgnoreCase))
        {
            EditorGUILayout.Space(4);
            if (!detectedGame.IsValid)
            {
                EditorGUILayout.HelpBox($"✗ {detectedGame.Error}", MessageType.Error);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    $"✓ RPG Maker {detectedGame.EngineLabel} · {detectedGame.Pictures.Count} pictures ({detectedGame.EncryptedPictureCount} encrypted/packed · {detectedGame.KeySource})",
                    MessageType.Info);
            }
        }

        var extractedDir = ExtractImagesOutputFolder();
        if (!Busy && !string.IsNullOrEmpty(extractedDir) && Directory.Exists(extractedDir))
        {
            EditorGUILayout.Space(4);
            if (GUILayout.Button("Send output folder to Assemble WebP →", GUILayout.Height(24)))
            {
                RpgmAnimSettings.AssembleInputFolder = extractedDir;
                RpgmAnimSettings.ActiveMode = 1;
                RpgmAnimSettings.AssembleSource = 0;
                folderSeqs = null;
                GUIUtility.ExitGUI();
            }
        }
    }

    void StartDetect()
    {
        lastError = null;
        string folder = RpgmAnimSettings.GameFolder;
        detectedGameFolder = folder;
        detectTask = Task.Run(() => RpgmGame.Detect(folder));
    }

    void FinishDetect()
    {
        var task = detectTask;
        detectTask = null;
        if (task.Status == TaskStatus.RanToCompletion) detectedGame = task.Result;
        else lastError = "Detect failed: " + task.Exception?.GetBaseException().Message;
        Repaint();
    }

    void StartExtractAllImages()
    {
        lastError = null;
        string gameFolder = RpgmAnimSettings.GameFolder;
        string outFolder = ExtractImagesOutputFolder();
        if (string.IsNullOrEmpty(outFolder)) { lastError = "Pick an output folder first."; return; }
        bool flatten = RpgmAnimSettings.FlattenOutput;
        bool overwrite = RpgmAnimSettings.Overwrite;
        var cachedGame = (detectedGame != null && detectedGame.IsValid
            && string.Equals(detectedGameFolder, gameFolder, StringComparison.OrdinalIgnoreCase)) ? detectedGame : null;

        progress = new RpgmExportProgress();
        progressLog.Clear();
        exportTitle = "Extract all images";
        cts = new CancellationTokenSource();
        var token = cts.Token;
        var p = progress;
        exportTask = Task.Run(() =>
        {
            var g = cachedGame ?? RpgmGame.Detect(gameFolder);
            if (!g.IsValid) throw new InvalidOperationException(g.Error ?? "Invalid game folder.");
            detectedGame = g;
            detectedGameFolder = gameFolder;
            RpgmAnimExporter.ExtractAllImages(g, Path.GetFullPath(outFolder), flatten, overwrite, p, token);
        });
    }

    // ---------------------------------------------------------------- Mode 2: Manual Folder -> WebP (2nd pass)

    static string FolderAssembleOutputFolder()
    {
        if (RpgmAnimSettings.UseAnimationSubfolder)
        {
            var src = RpgmAnimSettings.AssembleInputFolder;
            return string.IsNullOrEmpty(src) ? "" : Path.Combine(src, "_animation");
        }
        return RpgmAnimSettings.OutputFolder;
    }

    void DrawFolderAssembleMode()
    {
        EditorGUILayout.HelpBox("2nd pass: point at a folder of extracted PNG frames, group by subfolder or filename prefix, set timing/quality, and assemble selected animations into animated WebP.", MessageType.None);
        using (new EditorGUI.DisabledScope(Busy))
        {
            FolderField(new GUIContent("Frames folder", "Folder containing extracted .png frames"),
                RpgmAnimSettings.AssembleInputFolder, v => RpgmAnimSettings.AssembleInputFolder = v, "Select frames folder");
            using (new EditorGUI.DisabledScope(RpgmAnimSettings.UseAnimationSubfolder))
            {
                FolderField(new GUIContent("Output folder", "Where assembled .webp files are written"),
                    RpgmAnimSettings.UseAnimationSubfolder ? FolderAssembleOutputFolder() : RpgmAnimSettings.OutputFolder,
                    v => RpgmAnimSettings.OutputFolder = v, "Select output folder");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                RpgmAnimSettings.UseAnimationSubfolder = EditorGUILayout.ToggleLeft(
                    new GUIContent("Output to <Frames folder>/_animation", "Write assembled WebPs into <Frames folder>/_animation/"),
                    RpgmAnimSettings.UseAnimationSubfolder);
                RpgmAnimSettings.FlattenOutput = EditorGUILayout.ToggleLeft(
                    new GUIContent("Flat output (no subfolders)", "Off: keep subfolders. On: write all WebPs directly in output folder."),
                    RpgmAnimSettings.FlattenOutput);
            }

            EditorGUILayout.Space(4);
            RpgmAnimSettings.FolderGroupMode = (int)(RpgmAnimExporter.FolderGroupMode)EditorGUILayout.EnumPopup(
                new GUIContent("Group frames by", "BySubfolder: every folder with 2+ PNGs is one animation. ByFilenamePrefix: group numbered PNGs by shared prefix."),
                (RpgmAnimExporter.FolderGroupMode)RpgmAnimSettings.FolderGroupMode);
            showCustomPrefixes = EditorGUILayout.Foldout(showCustomPrefixes,
                new GUIContent("Custom prefix rules (optional)", "One rule per line: 'prefix' or 'SetName = prefix'. Matched longest-first before automatic grouping; include '/' to match relative path."), true);
            if (showCustomPrefixes)
            {
                EditorGUILayout.LabelField("One per line: prefix  or  SetName = prefix  (# for comments)", EditorStyles.miniLabel);
                RpgmAnimSettings.FolderCustomPrefixes = EditorGUILayout.TextArea(RpgmAnimSettings.FolderCustomPrefixes, GUILayout.MinHeight(56));
            }
            RpgmAnimSettings.DiskOnlyMode = (RpgmDiskOnlyMode)EditorGUILayout.EnumPopup("Play as", RpgmAnimSettings.DiskOnlyMode);
            RpgmAnimSettings.DiskOnlyTicks = EditorGUILayout.IntSlider(
                new GUIContent("Frames per cell", "At 60 fps (1 = 17 ms, 2 = 33 ms, 3 = 50 ms, 4 = 67 ms)"),
                RpgmAnimSettings.DiskOnlyTicks, 1, 30);

            int curPreset = MatchQualityPreset(RpgmAnimSettings.Quality, RpgmAnimSettings.Method);
            int nextPreset = EditorGUILayout.Popup(new GUIContent("Quality preset", "Sets Quality and Method together; tweaking either slider switches to Custom"), curPreset, QualityPresetLabels);
            if (nextPreset != curPreset && nextPreset < QualityPresets.Length)
            {
                RpgmAnimSettings.Quality = QualityPresets[nextPreset].quality;
                RpgmAnimSettings.Method = QualityPresets[nextPreset].method;
            }
            RpgmAnimSettings.Quality = EditorGUILayout.Slider(new GUIContent("Quality", "Lossy WebP quality; alpha stays lossless"), RpgmAnimSettings.Quality, 0f, 100f);
            RpgmAnimSettings.Method = EditorGUILayout.IntSlider(new GUIContent("Method", "Compression effort, 0 = fast, 6 = slowest / smallest"), RpgmAnimSettings.Method, 0, 6);
            RpgmAnimSettings.Overwrite = EditorGUILayout.Toggle(new GUIContent("Overwrite existing", "Off: skip WebPs that already exist"), RpgmAnimSettings.Overwrite);
        }

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            bool hasSrc = !string.IsNullOrEmpty(RpgmAnimSettings.AssembleInputFolder) && Directory.Exists(RpgmAnimSettings.AssembleInputFolder);
            using (new EditorGUI.DisabledScope(Busy || !hasSrc))
            {
                if (GUILayout.Button(folderScanTask != null ? "Scanning…" : "Scan folder", GUILayout.Height(28)))
                {
                    StartFolderScan();
                    GUIUtility.ExitGUI();
                }
            }
            int selCount = CountFolderSelected();
            using (new EditorGUI.DisabledScope(Busy || folderSeqs == null || selCount == 0))
            {
                if (GUILayout.Button($"Assemble WebP ({selCount})", GUILayout.Height(28)))
                {
                    StartFolderAssemble();
                    GUIUtility.ExitGUI();
                }
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(folderReportPath) || !File.Exists(folderReportPath)))
            {
                if (GUILayout.Button("Open report", GUILayout.Width(96), GUILayout.Height(28)))
                    Application.OpenURL(new Uri(folderReportPath).AbsoluteUri);
            }
            var outDir = FolderAssembleOutputFolder();
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(outDir) || !Directory.Exists(outDir)))
            {
                if (GUILayout.Button("Open output", GUILayout.Width(96), GUILayout.Height(28)))
                    EditorUtility.RevealInFinder(outDir);
            }
        }

        if (folderSeqs == null) return;
        if (!string.Equals(scannedAssembleFolder, RpgmAnimSettings.AssembleInputFolder, StringComparison.OrdinalIgnoreCase))
            EditorGUILayout.HelpBox("Frames folder changed since last scan. Scan folder again.", MessageType.Warning);

        int buildable = 0;
        for (int i = 0; i < folderSeqs.Count; i++) if (folderSeqs[i].Buildable) buildable++;
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField($"Images: {(folderImages != null ? folderImages.Count : 0)} · Persisted WebP sets: {folderSeqs.Count} ({buildable} buildable)");

        using (new EditorGUI.DisabledScope(Busy))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Select shown", EditorStyles.miniButtonLeft)) { SelectFolderShown(true); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("Clear shown", EditorStyles.miniButtonMid)) { SelectFolderShown(false); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("None", EditorStyles.miniButtonMid)) { folderSelectedKeys.Clear(); folderPickerStatus = null; GUIUtility.ExitGUI(); }
                if (GUILayout.Button(new GUIContent("Reload JSON", "Reload _webp_sets.json from disk (e.g. after an agent edited it) and refresh the HTML report."), EditorStyles.miniButtonMid))
                {
                    ReloadFolderSetsFromDisk();
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(new GUIContent("Sync from report", "Paste WebP sets copied via 'Copy sets to Unity' in the HTML gallery; saves _webp_sets.json on disk."), EditorStyles.miniButtonRight))
                {
                    SyncFolderSetsFromClipboard();
                    GUIUtility.ExitGUI();
                }
            }
            if (!string.IsNullOrEmpty(folderPickerStatus))
                EditorGUILayout.LabelField(folderPickerStatus, EditorStyles.miniLabel);
            string nextFilter = EditorGUILayout.TextField(folderFilter, EditorStyles.toolbarSearchField);
            if (nextFilter != folderFilter) { folderFilter = nextFilter; GUIUtility.ExitGUI(); }

            string q = (folderFilter ?? "").Trim();
            folderListScroll = EditorGUILayout.BeginScrollView(folderListScroll, EditorStyles.helpBox, GUILayout.Height(210));
            int shown = 0;
            int deleteIndex = -1;
            for (int i = 0; i < folderSeqs.Count; i++)
            {
                var seq = folderSeqs[i];
                if (q.Length > 0 && seq.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                    && (seq.Prefix == null || seq.Prefix.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                shown++;
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!seq.Buildable))
                    {
                        bool isSel = seq.Buildable && folderSelectedKeys.Contains(seq.Key);
                        bool next = EditorGUILayout.ToggleLeft(seq.Key, isSel);
                        if (next != isSel)
                        {
                            if (next) folderSelectedKeys.Add(seq.Key);
                            else folderSelectedKeys.Remove(seq.Key);
                        }
                    }
                    string timing = seq.DelaysMs.Count > 0 ? $"{seq.Files.Count} steps · verified"
                        : $"{seq.Files.Count}f · {seq.Fps:0.#}fps{(seq.PingPong ? " · pp" : "")}";
                    GUILayout.Label(timing, EditorStyles.miniLabel, GUILayout.Width(126));
                    GUILayout.Label(seq.Buildable ? "" : "issue", EditorStyles.miniLabel, GUILayout.Width(36));
                    if (GUILayout.Button(new GUIContent("×", "Delete this persisted classification"), EditorStyles.miniButton, GUILayout.Width(20)))
                        deleteIndex = i;
                }
            }
            if (shown == 0) EditorGUILayout.LabelField("No WebP sets yet. Click 'Open report' to classify images, then 'Sync from report'.", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndScrollView();
            if (deleteIndex >= 0 && folderWebpSets != null && deleteIndex < folderWebpSets.Count)
            {
                folderWebpSets.RemoveAt(deleteIndex);
                PersistAndRefreshFolderSets("Deleted classification.");
                GUIUtility.ExitGUI();
            }
        }
    }

    int CountFolderSelected()
    {
        if (folderSeqs == null || folderSelectedKeys.Count == 0) return 0;
        int n = 0;
        for (int i = 0; i < folderSeqs.Count; i++)
            if (folderSeqs[i].Buildable && folderSelectedKeys.Contains(folderSeqs[i].Key)) n++;
        return n;
    }

    void SelectFolderShown(bool add)
    {
        if (folderSeqs == null) return;
        string q = (folderFilter ?? "").Trim();
        for (int i = 0; i < folderSeqs.Count; i++)
        {
            var seq = folderSeqs[i];
            if (!seq.Buildable) continue;
            if (q.Length > 0 && seq.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (add) folderSelectedKeys.Add(seq.Key);
            else folderSelectedKeys.Remove(seq.Key);
        }
    }

    void ReloadFolderSetsFromDisk()
    {
        if (folderImages == null) { folderPickerStatus = "Scan folder first."; return; }
        var outFolder = FolderAssembleOutputFolder();
        folderWebpSets = RpgmAnimExporter.LoadWebpSets(outFolder);
        folderSeqs = RpgmAnimExporter.ResolveWebpSets(folderImages, folderWebpSets, RpgmAnimSettings.FlattenOutput, CancellationToken.None);
        folderSelectedKeys.Clear();
        for (int i = 0; i < folderSeqs.Count; i++)
            if (folderSeqs[i].Buildable) folderSelectedKeys.Add(folderSeqs[i].Key);
        folderPickerStatus = $"Reloaded {folderWebpSets.Count} sets from _webp_sets.json.";
        WriteFolderReport();
    }

    void SyncFolderSetsFromClipboard()
    {
        if (folderImages == null) { folderPickerStatus = "Scan folder first."; return; }
        var text = (EditorGUIUtility.systemCopyBuffer ?? "").Trim();
        if (text.Length == 0) { folderPickerStatus = "Clipboard is empty. Click 'Copy sets to Unity' in the HTML gallery first."; return; }

        try
        {
            var obj = JObject.Parse(text);
            if (!(obj["webpSets"] is JArray arr))
            {
                folderPickerStatus = "Clipboard JSON has no 'webpSets' array. Use 'Copy sets to Unity' in the HTML gallery.";
                return;
            }
            var newSets = new List<RpgmAnimExporter.WebpSetDef>();
            var prevByPrefix = new Dictionary<string, RpgmAnimExporter.WebpSetDef>(StringComparer.OrdinalIgnoreCase);
            if (folderWebpSets != null)
            {
                for (int i = 0; i < folderWebpSets.Count; i++)
                    if (!prevByPrefix.ContainsKey(folderWebpSets[i].Prefix)) prevByPrefix[folderWebpSets[i].Prefix] = folderWebpSets[i];
            }
            foreach (var t in arr)
            {
                if (!(t is JObject o)) continue;
                var prefix = ((string)o["prefix"] ?? "").Trim();
                var name = ((string)o["name"] ?? "").Trim().Replace('\\', '/');
                if (prefix.Length == 0) continue;
                if (name.Length == 0) name = prefix;
                prevByPrefix.TryGetValue(prefix, out var prev);
                float fps = (float?)o["fps"] ?? 4f;
                if (fps <= 0f) fps = 4f;
                var def = new RpgmAnimExporter.WebpSetDef
                {
                    Name = name,
                    Prefix = prefix,
                    PingPong = (bool?)o["pingPong"] ?? false,
                    Fps = fps,
                    Source = (string)o["source"] ?? "",
                    Note = (string)o["note"] ?? "",
                    Output = prev?.Output ?? "",
                    BuiltAt = prev?.BuiltAt ?? ""
                };
                if (o["frames"] is JArray fr)
                    foreach (var f in fr) if (f.Type == JTokenType.String) def.Frames.Add((string)f);
                if (o["delaysMs"] is JArray dm)
                    foreach (var d in dm) { int ms = (int?)d ?? 0; if (ms > 0) def.DelaysMs.Add(ms); }
                newSets.Add(def);
            }
            folderWebpSets = newSets;
            PersistAndRefreshFolderSets($"Synced & saved {newSets.Count} WebP set{(newSets.Count == 1 ? "" : "s")} to _webp_sets.json.");
        }
        catch (Exception e)
        {
            folderPickerStatus = "Could not parse clipboard JSON: " + e.Message;
        }
    }

    void PersistAndRefreshFolderSets(string statusMessage)
    {
        var outFolder = FolderAssembleOutputFolder();
        folderSeqs = RpgmAnimExporter.ResolveWebpSets(folderImages, folderWebpSets, RpgmAnimSettings.FlattenOutput, CancellationToken.None);
        if (!string.IsNullOrEmpty(outFolder)) RpgmAnimExporter.SaveWebpSets(outFolder, folderWebpSets, scannedAssembleFolder);
        folderSelectedKeys.Clear();
        for (int i = 0; i < folderSeqs.Count; i++)
            if (folderSeqs[i].Buildable) folderSelectedKeys.Add(folderSeqs[i].Key);
        folderPickerStatus = statusMessage;
        WriteFolderReport();
    }

    string FolderReportPathFor()
    {
        var eff = FolderAssembleOutputFolder();
        return string.IsNullOrEmpty(eff)
            ? Path.Combine(TempRoot, RpgmAnimReport.ReportName)
            : Path.Combine(eff, RpgmAnimReport.ReportName);
    }

    void StartFolderScan()
    {
        lastError = null;
        folderPickerStatus = null;
        folderImages = null;
        folderWebpSets = null;
        folderSeqs = null;
        folderSelectedKeys.Clear();
        string src = RpgmAnimSettings.AssembleInputFolder;
        bool flatten = RpgmAnimSettings.FlattenOutput;
        string outFolder = FolderAssembleOutputFolder();
        string outReport = FolderReportPathFor();
        string templateFile = Path.Combine(ProjectRoot, RpgmAnimReport.FolderTemplatePath);
        scannedAssembleFolder = src;
        cts = new CancellationTokenSource();
        var token = cts.Token;
        folderScanTask = Task.Run(() =>
        {
            var images = RpgmAnimExporter.ScanFolderImages(src, token);
            var sets = RpgmAnimExporter.LoadWebpSets(outFolder);
            var seqs = RpgmAnimExporter.ResolveWebpSets(images, sets, flatten, token);
            string repErr = null;
            try { RpgmAnimReport.WriteFolderGalleryReport(outReport, templateFile, src, outFolder, images, sets); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { repErr = "Report not written: " + e.Message; }
            return (images, sets, seqs, outReport, repErr);
        });
    }

    void FinishFolderScan()
    {
        var task = folderScanTask;
        folderScanTask = null;
        if (task.Status != TaskStatus.RanToCompletion)
        {
            var err = task.Exception?.GetBaseException();
            if (!task.IsCanceled && !(err is OperationCanceledException)) lastError = "Folder scan failed: " + err?.Message;
            Repaint();
            return;
        }
        folderImages = task.Result.images;
        folderWebpSets = task.Result.sets;
        folderSeqs = task.Result.seqs;
        folderReportPath = task.Result.reportPath;
        if (!string.IsNullOrEmpty(task.Result.reportError)) lastError = task.Result.reportError;
        for (int i = 0; i < folderSeqs.Count; i++)
            if (folderSeqs[i].Buildable) folderSelectedKeys.Add(folderSeqs[i].Key);
        Repaint();
    }

    void WriteFolderReport()
    {
        if (folderImages == null) return;
        try
        {
            folderReportPath = FolderReportPathFor();
            var outFolder = FolderAssembleOutputFolder();
            if (folderWebpSets != null && !string.IsNullOrEmpty(outFolder))
            {
                var fullOut = Path.GetFullPath(outFolder);
                for (int i = 0; i < folderWebpSets.Count; i++)
                {
                    var s = folderWebpSets[i];
                    if (!string.IsNullOrEmpty(s.Output) && string.IsNullOrEmpty(s.BuiltAt)
                        && File.Exists(Path.Combine(fullOut, s.Output.Replace('/', Path.DirectorySeparatorChar))))
                        s.BuiltAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                }
                RpgmAnimExporter.SaveWebpSets(outFolder, folderWebpSets, scannedAssembleFolder);
            }
            RpgmAnimReport.WriteFolderGalleryReport(folderReportPath, Path.Combine(ProjectRoot, RpgmAnimReport.FolderTemplatePath),
                scannedAssembleFolder, outFolder, folderImages, folderWebpSets);
        }
        catch (Exception e) { lastError = "Report not written: " + e.Message; }
    }

    void StartFolderAssemble()
    {
        lastError = null;
        var outFolder = FolderAssembleOutputFolder();
        if (string.IsNullOrEmpty(outFolder)) { lastError = "Pick an output folder first."; return; }
        var img2webp = ToolPath(RpgmAnimSettings.Img2WebpPath);
        if (!File.Exists(img2webp)) { lastError = "img2webp.exe not found: " + img2webp; return; }

        var opt = new RpgmExportOptions
        {
            OutputFolder = Path.GetFullPath(outFolder),
            Img2Webp = img2webp,
            Cwebp = ToolPath(RpgmAnimSettings.CwebpPath),
            TempRoot = Path.Combine(TempRoot, DateTime.Now.ToString("yyyyMMdd_HHmmss")),
            Quality = RpgmAnimSettings.Quality,
            Method = RpgmAnimSettings.Method,
            Overwrite = RpgmAnimSettings.Overwrite
        };
        var seqs = folderSeqs;
        var sel = new HashSet<string>(folderSelectedKeys, StringComparer.OrdinalIgnoreCase);
        var playMode = RpgmAnimSettings.DiskOnlyMode;
        int ticks = RpgmAnimSettings.DiskOnlyTicks;
        progress = new RpgmExportProgress();
        progressLog.Clear();
        exportTitle = "Assemble WebP";
        cts = new CancellationTokenSource();
        var token = cts.Token;
        var p = progress;
        exportTask = Task.Run(() => RpgmAnimExporter.AssembleFolderWebps(seqs, sel, playMode, ticks, opt, p, token));
    }

    // ---------------------------------------------------------------- paths & settings

    void DrawPaths()
    {
        using (new EditorGUI.DisabledScope(Busy))
        {
            FolderField(new GUIContent("Game folder", "RPG Maker MV/MZ or VX Ace game folder"),
                RpgmAnimSettings.GameFolder, v => RpgmAnimSettings.GameFolder = v, "Select RPG Maker game folder");
            using (new EditorGUI.DisabledScope(RpgmAnimSettings.UseAnimationSubfolder))
            {
                FolderField(new GUIContent("Output folder", "Where exported WebPs, PNGs, report and manifest are written"),
                    RpgmAnimSettings.UseAnimationSubfolder ? EffectiveOutputFolder() : RpgmAnimSettings.OutputFolder,
                    v => RpgmAnimSettings.OutputFolder = v, "Select output folder");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                bool nextSub = EditorGUILayout.ToggleLeft(
                    new GUIContent("Output to <Game folder>/_animation", "On: write output, report and manifest into <Game folder>/_animation/ instead of Output folder."),
                    RpgmAnimSettings.UseAnimationSubfolder);
                bool nextFlat = EditorGUILayout.ToggleLeft(
                    new GUIContent("Flat output (no subfolders)", "Off: keep original subfolders. On: put all exported files directly in the output folder."),
                    RpgmAnimSettings.FlattenOutput);
                if (nextSub != RpgmAnimSettings.UseAnimationSubfolder || nextFlat != RpgmAnimSettings.FlattenOutput)
                {
                    RpgmAnimSettings.UseAnimationSubfolder = nextSub;
                    RpgmAnimSettings.FlattenOutput = nextFlat;
                    if (scan != null)
                    {
                        RpgmAnimScanner.AssignOutputPaths(scan, nextFlat);
                        RefreshBuiltKeys();
                        WriteReport();
                    }
                    GUIUtility.ExitGUI();
                }
            }
        }
    }

    static void FolderField(GUIContent label, string value, Action<string> set, string panelTitle)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            var typed = EditorGUILayout.DelayedTextField(label, value);
            if (typed != value) set(typed);
            if (GUILayout.Button("Browse", GUILayout.Width(64)))
            {
                var picked = EditorUtility.OpenFolderPanel(panelTitle, Directory.Exists(value) ? value : "", "");
                if (!string.IsNullOrEmpty(picked)) set(picked.Replace('/', Path.DirectorySeparatorChar));
                // the modal panel breaks the current layout pass
                GUIUtility.ExitGUI();
            }
        }
    }

    static readonly (string label, float quality, int method)[] QualityPresets =
    {
        ("Fast preview (q75, m1)", 75f, 1),
        ("Compact (q80, m4)", 80f, 4),
        ("Balanced (q90, m4)", 90f, 4),
        ("High quality (q95, m5)", 95f, 5),
        ("Max / Archival (q100, m6)", 100f, 6)
    };
    static readonly string[] QualityPresetLabels =
    {
        "Fast preview (q75, m1)",
        "Compact (q80, m4)",
        "Balanced (q90, m4)",
        "High quality (q95, m5)",
        "Max / Archival (q100, m6)",
        "Custom"
    };

    static int MatchQualityPreset(float quality, int method)
    {
        for (int i = 0; i < QualityPresets.Length; i++)
        {
            if (Mathf.Approximately(quality, QualityPresets[i].quality) && method == QualityPresets[i].method)
                return i;
        }
        return QualityPresets.Length; // Custom
    }

    void DrawSettings()
    {
        showSettings = EditorGUILayout.Foldout(showSettings, "Settings", true);
        if (!showSettings) return;
        using (new EditorGUI.DisabledScope(Busy))
        {
            EditorGUI.indentLevel++;
            RpgmAnimSettings.Img2WebpPath = EditorGUILayout.DelayedTextField(new GUIContent("img2webp.exe", "Relative to the project root or absolute"), RpgmAnimSettings.Img2WebpPath);
            RpgmAnimSettings.CwebpPath = EditorGUILayout.DelayedTextField(new GUIContent("cwebp.exe", "Used for report thumbnails and slicing strip images (vertical / horizontal cell layouts)"), RpgmAnimSettings.CwebpPath);
            int curPreset = MatchQualityPreset(RpgmAnimSettings.Quality, RpgmAnimSettings.Method);
            int nextPreset = EditorGUILayout.Popup(new GUIContent("Quality preset", "Sets Quality and Method together; tweaking either slider switches to Custom"), curPreset, QualityPresetLabels);
            if (nextPreset != curPreset && nextPreset < QualityPresets.Length)
            {
                RpgmAnimSettings.Quality = QualityPresets[nextPreset].quality;
                RpgmAnimSettings.Method = QualityPresets[nextPreset].method;
            }
            RpgmAnimSettings.Quality = EditorGUILayout.Slider(new GUIContent("Quality", "Lossy WebP quality; alpha stays lossless"), RpgmAnimSettings.Quality, 0f, 100f);
            RpgmAnimSettings.Method = EditorGUILayout.IntSlider(new GUIContent("Method", "Compression effort, 0 = fast, 6 = slowest / smallest"), RpgmAnimSettings.Method, 0, 6);
            RpgmAnimSettings.Overwrite = EditorGUILayout.Toggle(new GUIContent("Overwrite existing", "Off: sequences whose .webp already exists are skipped"), RpgmAnimSettings.Overwrite);
            EditorGUILayout.LabelField("Sequences no event/plugin references (disk-only)", EditorStyles.miniBoldLabel);
            RpgmAnimSettings.IncludeDiskOnly = EditorGUILayout.Toggle(
                new GUIContent("Include in Extract all", "Off (default): Extract all exports only animations referenced by events or plugins. On: also guesses animations from unreferenced numbered files (can include numbered stills/CGs)."),
                RpgmAnimSettings.IncludeDiskOnly);
            RpgmAnimSettings.IncludeStills = EditorGUILayout.Toggle(
                new GUIContent("Scan standalone still images", "On: also lists 1-frame pictures not in any animation so you can batch-extract them as normal PNGs (applied on Scan)."),
                RpgmAnimSettings.IncludeStills);
            using (new EditorGUI.DisabledScope(!RpgmAnimSettings.IncludeDiskOnly))
            {
                RpgmAnimSettings.DiskOnlyMode = (RpgmDiskOnlyMode)EditorGUILayout.EnumPopup("Play as (applied on Scan)", RpgmAnimSettings.DiskOnlyMode);
                RpgmAnimSettings.DiskOnlyTicks = EditorGUILayout.IntSlider(new GUIContent("Frames per cell", "At 60 fps (1 = 17 ms, 2 = 33 ms, 3 = 50 ms)"), RpgmAnimSettings.DiskOnlyTicks, 1, 30);
            }
            EditorGUI.indentLevel--;
        }
    }

    // ---------------------------------------------------------------- scan

    void DrawScan()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(Busy || string.IsNullOrEmpty(RpgmAnimSettings.GameFolder)))
            {
                if (GUILayout.Button(scanTask != null ? "Scanning…" : "Scan", GUILayout.Height(24)))
                {
                    StartScan();
                    GUIUtility.ExitGUI();
                }
            }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(reportPath) || !File.Exists(reportPath)))
            {
                if (GUILayout.Button("Open report", GUILayout.Width(100), GUILayout.Height(24))) Application.OpenURL(new Uri(reportPath).AbsoluteUri);
            }
        }

        if (scan == null) return;
        bool stale = !string.Equals(scannedFolder, RpgmAnimSettings.GameFolder, StringComparison.OrdinalIgnoreCase);
        if (stale) EditorGUILayout.HelpBox("The game folder changed since this scan. Scan again.", MessageType.Warning);

        var game = scan.Game;
        EditorGUILayout.Space();
        if (!game.IsValid)
        {
            EditorGUILayout.HelpBox($"✗ {(string.IsNullOrEmpty(game.EngineLabel) ? "" : game.EngineLabel + ": ")}{game.Error}", MessageType.Error);
            return;
        }

        EditorGUILayout.HelpBox($"✓ RPG Maker {game.EngineLabel} detected\n{game.Root}", MessageType.Info);
        EditorGUILayout.LabelField("Pictures", $"{game.Pictures.Count - game.LoopAnimationImageCount} + {game.LoopAnimationImageCount} ll_loopanimation ({game.EncryptedPictureCount} encrypted) · key: {game.KeySource}");
        EditorGUILayout.LabelField("PictureAnimation", game.PictureAnimationPlugin != null
            ? $"{game.PictureAnimationPlugin} · return to first cell: {(game.ReturnToFirstCell ? "yes" : "no")}"
            : "not enabled");
        EditorGUILayout.LabelField("LL_LoopAnimation", game.LoopAnimationPlugin != null
            ? $"{game.LoopAnimations.Count} list entries · {scan.LoopAnimationDefsUsed} animations · {scan.LoopAnimationUses} plays"
            : "not enabled");
        if (game.Engine == RpgmEngine.VXAce || scan.MenuPictureSpriteDefsUsed > 0)
        {
            EditorGUILayout.LabelField("MenuPictureSprite", $"{game.MenuPictureSprites.Count} script defs · {scan.MenuPictureSpriteDefsUsed} animations · {scan.MenuPictureSpriteUses} pa_show refs");
        }
        EditorGUILayout.LabelField("Event lists", $"{scan.ListsScanned} · {scan.PictureAnimationUses} PictureAnimation uses · {scan.FlipbookUses} flipbook uses");
        int detectedBuildable = scan.Buildable - scan.DiskOnly;
        int extractAllCount = RpgmAnimSettings.IncludeDiskOnly ? scan.Buildable : detectedBuildable;
        EditorGUILayout.LabelField("Detected animations", $"{detectedBuildable}  (ping-pong {scan.DefaultPingPong} · forward loop {scan.DefaultForwardLoop} · once {scan.DefaultOnce})");
        EditorGUILayout.LabelField("Unreferenced disk groups", $"{scan.DiskOnly} ({(RpgmAnimSettings.IncludeDiskOnly ? "included in Extract all" : "skipped; enable in Settings")})");
        EditorGUILayout.LabelField("Played several ways", $"{scan.MultiMode} (most-used way exported; see report)");
        if (scan.NotBuildable > 0 || scan.Unresolved.Count > 0 || scan.RuntimeNames.Count > 0)
        {
            EditorGUILayout.LabelField("Issues", $"{scan.NotBuildable} not buildable · {scan.Unresolved.Count} unresolved commands · {scan.RuntimeNames.Count} runtime names");
        }

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            bool canExport = !Busy && !stale;
            int webpCount = CountBuildableIn(selectedKeys, allowStill: false);
            int pngCount = CountBuildableIn(pngKeys, allowStill: true);
            string selLabel = webpCount > 0 && pngCount > 0 ? $"Extract selected ({webpCount} webp, {pngCount} png)"
                : pngCount > 0 ? $"Extract selected ({pngCount} png)"
                : $"Extract selected ({webpCount})";
            using (new EditorGUI.DisabledScope(!canExport || (webpCount == 0 && pngCount == 0)))
            {
                if (GUILayout.Button(selLabel, GUILayout.Height(28))) { StartExport(false, true); GUIUtility.ExitGUI(); }
            }
            using (new EditorGUI.DisabledScope(!canExport || extractAllCount == 0))
            {
                if (GUILayout.Button($"Extract all ({extractAllCount})", GUILayout.Height(28))) { StartExport(false, false); GUIUtility.ExitGUI(); }
            }
            using (new EditorGUI.DisabledScope(!canExport || scan.PingPongBuildable == 0))
            {
                if (GUILayout.Button($"Ping-pong only ({scan.PingPongBuildable})", GUILayout.Height(28))) { StartExport(true, false); GUIUtility.ExitGUI(); }
            }
            var openDir = Directory.Exists(EffectiveOutputFolder()) ? EffectiveOutputFolder()
                : (RpgmAnimSettings.UseAnimationSubfolder ? RpgmAnimSettings.GameFolder : RpgmAnimSettings.OutputFolder);
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(openDir) || !Directory.Exists(openDir)))
            {
                if (GUILayout.Button("Open output", GUILayout.Width(96), GUILayout.Height(28))) EditorUtility.RevealInFinder(openDir);
            }
        }

        DrawPicker();
    }

    void DrawPicker()
    {
        EditorGUILayout.Space();
        int webpCount = CountBuildableIn(selectedKeys, allowStill: false);
        int pngCount = CountBuildableIn(pngKeys, allowStill: true);
        showPicker = EditorGUILayout.Foldout(showPicker, $"Select items ({webpCount} webp · {pngCount} png)", true);
        if (!showPicker) return;

        using (new EditorGUI.DisabledScope(Busy))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Detected → WebP", EditorStyles.miniButtonLeft)) { SelectMatching(s => !s.DiskOnly); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("Shown → WebP", EditorStyles.miniButtonMid)) { MarkShown(asPng: false); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("Shown → PNG", EditorStyles.miniButtonMid)) { MarkShown(asPng: true); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("None", EditorStyles.miniButtonMid)) { selectedKeys.Clear(); pngKeys.Clear(); pickerStatus = null; GUIUtility.ExitGUI(); }
                if (GUILayout.Button(new GUIContent("Paste from report", "Paste WebP/PNG plan copied via 'Copy plan' in the HTML report"), EditorStyles.miniButtonRight))
                {
                    PasteSelectionFromClipboard();
                    GUIUtility.ExitGUI();
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                string nextFilter = EditorGUILayout.TextField(filterText, EditorStyles.toolbarSearchField);
                bool nextShowDisk = GUILayout.Toggle(showDiskOnlyInList, "Disk / stills", EditorStyles.miniButton, GUILayout.Width(82));
                if (nextFilter != filterText || nextShowDisk != showDiskOnlyInList)
                {
                    filterText = nextFilter;
                    showDiskOnlyInList = nextShowDisk;
                    GUIUtility.ExitGUI();
                }
            }

            if (!string.IsNullOrEmpty(pickerStatus))
                EditorGUILayout.LabelField(pickerStatus, EditorStyles.miniLabel);

            string q = (filterText ?? "").Trim();
            listScroll = EditorGUILayout.BeginScrollView(listScroll, EditorStyles.helpBox, GUILayout.Height(210));
            int shown = 0;
            for (int i = 0; i < scan.Sequences.Count; i++)
            {
                var seq = scan.Sequences[i];
                if (!RowVisible(seq, q)) continue;
                shown++;
                bool isWebp = selectedKeys.Contains(seq.Key);
                bool isPng = pngKeys.Contains(seq.Key);
                var d = seq.Default.Sample;
                bool isStill = d.Source == RpgmUseSource.Still;
                string tag = d.Source == RpgmUseSource.LoopAnimation ? "LL"
                    : d.Source == RpgmUseSource.MenuPictureSprite ? "MPS"
                    : d.Source == RpgmUseSource.PictureAnimation ? "PA"
                    : d.Source == RpgmUseSource.Flipbook ? "Flip"
                    : isStill ? "Still" : "Disk";
                bool built = builtKeys.Contains(seq.Key);

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(isStill))
                    {
                        bool nextW = GUILayout.Toggle(isWebp && !isStill, "WebP", EditorStyles.miniButtonLeft, GUILayout.Width(44));
                        if (nextW != (isWebp && !isStill))
                        {
                            if (nextW) { selectedKeys.Add(seq.Key); pngKeys.Remove(seq.Key); }
                            else selectedKeys.Remove(seq.Key);
                        }
                    }
                    bool nextP = GUILayout.Toggle(isPng, "PNG", EditorStyles.miniButtonRight, GUILayout.Width(38));
                    if (nextP != isPng)
                    {
                        if (nextP) { pngKeys.Add(seq.Key); selectedKeys.Remove(seq.Key); }
                        else pngKeys.Remove(seq.Key);
                    }
                    GUILayout.Label(seq.Key, EditorStyles.label);
                    GUILayout.Label($"{tag} · {d.CellCount}f", EditorStyles.miniLabel, GUILayout.Width(72));
                    GUILayout.Label(built ? "built" : "", EditorStyles.miniLabel, GUILayout.Width(32));
                }
                if (!RowVisible(seq, q)) GUIUtility.ExitGUI();
            }
            if (shown == 0) EditorGUILayout.LabelField("No matching buildable items.", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndScrollView();
        }
    }

    bool RowVisible(RpgmSequence seq, string q)
    {
        if (!seq.Buildable) return false;
        if (seq.DiskOnly && !showDiskOnlyInList && !selectedKeys.Contains(seq.Key) && !pngKeys.Contains(seq.Key)) return false;
        if (q.Length > 0 && seq.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
            && (seq.OutputRelPath == null || seq.OutputRelPath.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0))
            return false;
        return true;
    }

    void MarkShown(bool asPng)
    {
        if (scan == null) return;
        string q = (filterText ?? "").Trim();
        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            if (!RowVisible(seq, q)) continue;
            bool isStill = seq.Default?.Sample?.Source == RpgmUseSource.Still;
            if (asPng)
            {
                pngKeys.Add(seq.Key);
                selectedKeys.Remove(seq.Key);
            }
            else if (!isStill)
            {
                selectedKeys.Add(seq.Key);
                pngKeys.Remove(seq.Key);
            }
        }
        pickerStatus = null;
    }

    int CountBuildableIn(HashSet<string> keys, bool allowStill)
    {
        if (scan == null || keys.Count == 0) return 0;
        int n = 0;
        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            if (!seq.Buildable || !keys.Contains(seq.Key)) continue;
            if (!allowStill && seq.Default?.Sample?.Source == RpgmUseSource.Still) continue;
            n++;
        }
        return n;
    }

    void SelectMatching(Func<RpgmSequence, bool> predicate)
    {
        selectedKeys.Clear();
        pngKeys.Clear();
        pickerStatus = null;
        if (scan == null) return;
        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            if (seq.Buildable && seq.Default?.Sample?.Source != RpgmUseSource.Still && predicate(seq)) selectedKeys.Add(seq.Key);
        }
    }

    void PasteSelectionFromClipboard()
    {
        if (scan == null) return;
        var text = EditorGUIUtility.systemCopyBuffer ?? "";
        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var wantedWebp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wantedPng = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Length; i++)
        {
            var t = lines[i].Trim();
            if (t.Length == 0) continue;
            if (t.StartsWith("png:", StringComparison.OrdinalIgnoreCase))
            {
                var k = t.Substring(4).Trim();
                if (k.Length > 0) wantedPng.Add(k);
            }
            else if (t.StartsWith("webp:", StringComparison.OrdinalIgnoreCase))
            {
                var k = t.Substring(5).Trim();
                if (k.Length > 0) wantedWebp.Add(k);
            }
            else
            {
                wantedWebp.Add(t);
            }
        }
        if (wantedWebp.Count == 0 && wantedPng.Count == 0)
        {
            pickerStatus = "Clipboard is empty. Use 'Copy plan' in the HTML report first.";
            return;
        }
        selectedKeys.Clear();
        pngKeys.Clear();
        int matchedW = 0, matchedP = 0;
        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            if (!seq.Buildable) continue;
            bool matchPng = wantedPng.Contains(seq.Key) || (!string.IsNullOrEmpty(seq.OutputRelPath) && wantedPng.Contains(seq.OutputRelPath));
            bool matchWebp = wantedWebp.Contains(seq.Key) || (!string.IsNullOrEmpty(seq.OutputRelPath) && wantedWebp.Contains(seq.OutputRelPath));
            if (matchPng)
            {
                pngKeys.Add(seq.Key);
                matchedP++;
            }
            else if (matchWebp && seq.Default?.Sample?.Source != RpgmUseSource.Still)
            {
                selectedKeys.Add(seq.Key);
                matchedW++;
            }
        }
        pickerStatus = (matchedW + matchedP) > 0
            ? $"Selected {matchedW} WebP, {matchedP} PNG from clipboard."
            : "No matching buildable items found in clipboard.";
    }

    void StartScan()
    {
        lastError = null;
        pickerStatus = null;
        scan = null;
        selectedKeys.Clear();
        pngKeys.Clear();
        string folder = RpgmAnimSettings.GameFolder;
        var mode = RpgmAnimSettings.DiskOnlyMode;
        int ticks = RpgmAnimSettings.DiskOnlyTicks;
        bool includeStills = RpgmAnimSettings.IncludeStills;
        string outReport = ReportPathFor();
        string templateFile = Path.Combine(ProjectRoot, RpgmAnimReport.TemplatePath);
        string outFolder = EffectiveOutputFolder();
        bool flatten = RpgmAnimSettings.FlattenOutput;
        string cwebp = ToolPath(RpgmAnimSettings.CwebpPath);
        cts = new CancellationTokenSource();
        var token = cts.Token;
        scannedFolder = folder;
        scanTask = Task.Run(() =>
        {
            var result = RpgmAnimScanner.Scan(RpgmGame.Detect(folder), mode, ticks, token, includeStills);
            if (flatten) RpgmAnimScanner.AssignOutputPaths(result, true);
            string repErr = null;
            try { RpgmAnimReport.Write(outReport, templateFile, result, outFolder, cwebp, token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { repErr = "Report not written: " + e.Message; }
            return (result, outReport, repErr);
        });
    }

    void FinishScan()
    {
        var task = scanTask;
        scanTask = null;
        if (task.Status != TaskStatus.RanToCompletion)
        {
            var error = task.Exception?.GetBaseException();
            if (!task.IsCanceled && !(error is OperationCanceledException)) lastError = "Scan failed: " + error?.Message;
            Repaint();
            return;
        }
        scan = task.Result.scan;
        reportPath = task.Result.reportPath;
        if (!string.IsNullOrEmpty(task.Result.reportError)) lastError = task.Result.reportError;
        SelectMatching(s => !s.DiskOnly);
        RefreshBuiltKeys();
        Repaint();
    }

    void RefreshBuiltKeys()
    {
        builtKeys.Clear();
        var eff = EffectiveOutputFolder();
        if (scan == null || string.IsNullOrEmpty(eff)) return;
        string outFolder = Path.GetFullPath(eff);
        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            if (string.IsNullOrEmpty(seq.OutputRelPath)) continue;
            if (File.Exists(Path.Combine(outFolder, seq.OutputRelPath.Replace('/', Path.DirectorySeparatorChar))))
                builtKeys.Add(seq.Key);
        }
    }

    void WriteReport()
    {
        if (scan == null) return;
        try
        {
            reportPath = ReportPathFor();
            RpgmAnimReport.Write(reportPath, Path.Combine(ProjectRoot, RpgmAnimReport.TemplatePath), scan, EffectiveOutputFolder(),
                ToolPath(RpgmAnimSettings.CwebpPath));
        }
        catch (Exception e)
        {
            lastError = "Report not written: " + e.Message;
        }
    }

    // ---------------------------------------------------------------- export

    void StartExport(bool pingPongOnly, bool selectedOnly)
    {
        lastError = null;
        var output = EffectiveOutputFolder();
        if (string.IsNullOrEmpty(output))
        {
            lastError = "Pick an output folder first.";
            return;
        }
        bool needsWebp = !selectedOnly || CountBuildableIn(selectedKeys, allowStill: false) > 0;
        var img2webp = ToolPath(RpgmAnimSettings.Img2WebpPath);
        if (needsWebp && !File.Exists(img2webp))
        {
            lastError = "img2webp.exe not found: " + img2webp;
            return;
        }

        var opt = new RpgmExportOptions
        {
            PingPongOnly = pingPongOnly,
            IncludeDiskOnly = RpgmAnimSettings.IncludeDiskOnly,
            SelectedKeys = selectedOnly ? new HashSet<string>(selectedKeys, StringComparer.OrdinalIgnoreCase) : null,
            PngKeys = selectedOnly && pngKeys.Count > 0 ? new HashSet<string>(pngKeys, StringComparer.OrdinalIgnoreCase) : null,
            OutputFolder = Path.GetFullPath(output),
            PngOutputFolder = Path.GetFullPath(output),
            FlattenOutput = RpgmAnimSettings.FlattenOutput,
            Img2Webp = img2webp,
            Cwebp = ToolPath(RpgmAnimSettings.CwebpPath),
            TempRoot = Path.Combine(TempRoot, DateTime.Now.ToString("yyyyMMdd_HHmmss")),
            Quality = RpgmAnimSettings.Quality,
            Method = RpgmAnimSettings.Method,
            Overwrite = RpgmAnimSettings.Overwrite
        };
        for (int i = 0; i < scan.Sequences.Count; i++) scan.Sequences[i].Status = "";
        progress = new RpgmExportProgress();
        progressLog.Clear();
        exportTitle = selectedOnly ? "Extract selected" : (pingPongOnly ? "Ping-pong only" : "Extract all");
        cts = new CancellationTokenSource();
        var token = cts.Token;
        var s = scan;
        var p = progress;
        exportTask = Task.Run(() => RpgmAnimExporter.Run(s, opt, p, token));
    }

    void FinishExport()
    {
        var task = exportTask;
        exportTask = null;
        if (task.IsFaulted && !(task.Exception?.GetBaseException() is OperationCanceledException))
            lastError = "Export stopped: " + task.Exception?.GetBaseException().Message;
        if (RpgmAnimSettings.ActiveMode == 1 && RpgmAnimSettings.AssembleSource == 1)
        {
            RefreshBuiltKeys();
            WriteReport();
        }
        else if (RpgmAnimSettings.ActiveMode == 1 && RpgmAnimSettings.AssembleSource == 0)
        {
            WriteFolderReport();
        }
    }

    void DrawProgress()
    {
        if (progress == null) return;
        if (UnityEngine.Event.current.type == EventType.Layout) progressLog = progress.LogSnapshot();
        EditorGUILayout.Space();
        string title = exportTitle;
        float t = progress.Total > 0 ? (float)progress.Done / progress.Total : 0f;
        var rect = EditorGUILayout.GetControlRect(false, 20);
        string label = exportTask != null
            ? $"{title}: {progress.Done}/{progress.Total} · {progress.Current}"
            : $"{title} finished: {progress.Written} written · {progress.Skipped} skipped · {progress.Failed} failed";
        EditorGUI.ProgressBar(rect, t, label);
        if (exportTask != null && GUILayout.Button("Cancel")) cts?.Cancel();

        if (progressLog.Count > 0)
        {
            int from = Math.Max(0, progressLog.Count - 20);
            var text = string.Join("\n", progressLog.GetRange(from, progressLog.Count - from));
            EditorGUILayout.HelpBox((from > 0 ? $"… {from} earlier failures (see report)\n" : "") + text, MessageType.Warning);
        }
    }
}
