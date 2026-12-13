using System.Text;

/// <summary>A previewed Move / Move back to root / Rename / Restore names run, executed on Confirm.</summary>
sealed class PendingRun
{
    public string action;
    public readonly List<(ImageReportFolder folder, ImageAnalysisResult analysis, ImageMovePlan plan)> plans = new();
    public readonly List<(ImageReportFolder folder, ImageNameRestoreResult preview)> restores = new();
}

/// <summary>
/// The work folders of the root and the pipeline steps on them - the standalone counterpart of the Unity window's Mods section
/// (ImageClassifierWindow: RefreshMods, StartModsTag, RunModsAnalyze, PreviewModsClassify, ExecuteModsPlans, RestoreModsNames,
/// WriteModsReport), plus Move back to root. Runs off the UI thread; progress(status, fraction or null) reports.
/// </summary>
sealed class Workspace(Settings settings)
{
    const int PlanRowsShown = 300;

    public List<ImageReportFolder> Folders { get; private set; } = new();
    public readonly Dictionary<string, int> ImageCounts = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Verified { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    public string VerifiedError { get; private set; }
    /// <summary>One line per folder of the last run.</summary>
    public readonly List<string> Log = new();
    public string Provider { get; private set; }

    public string Root => Path.GetFullPath(settings.root.Trim());
    public string ReportPath => Path.Combine(Root, ImageWorkFolders.ReportFileName);
    string RulesPath => settings.rulesPath.Trim();

    // ---------------------------------------------------------------- folders

    /// <summary>Finds the work folders again and re-reads their caches, image counts and the verified folders (no analysis).</summary>
    public void Refresh()
    {
        var folders = new List<ImageReportFolder>();
        ImageCounts.Clear();
        Verified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        VerifiedError = null;
        if (string.IsNullOrWhiteSpace(settings.root) || !Directory.Exists(Root)) { Folders = folders; return; }
        var root = Root;
        var rulesHash = ImageReport.RulesHash(RulesPath);
        var paths = ImageWorkFolders.PackRoots(root).Count > 0 ? ImageWorkFolders.Find(root) : ImageWorkFolders.FindUnder(root);
        foreach (var path in paths)
        {
            var f = ImageReport.Describe(path, NameOf(root, path), rulesHash);
            folders.Add(f);
            ImageCounts[f.name] = ImageTagTask.ScanImages(path).Count;
        }
        Folders = folders;
        Verified = ImageWorkFolders.LoadVerifiedFolders(root, out var error);
        VerifiedError = error;
    }

    /// <summary>The root-relative name (ImageWorkFolders.DisplayName); the root's own name when the root itself is the work folder.</summary>
    static string NameOf(string root, string path)
    {
        var name = ImageWorkFolders.DisplayName(root, path);
        return name == "." ? Path.GetFileName(root.TrimEnd('\\', '/')) : name;
    }

    public ImageReportFolder Find(string name)
    {
        foreach (var f in Folders) if (string.Equals(f.name, name, StringComparison.OrdinalIgnoreCase)) return f;
        return null;
    }

    public List<ImageReportFolder> Selected()
    {
        var unselected = new HashSet<string>(settings.unselected, StringComparer.OrdinalIgnoreCase);
        var list = new List<ImageReportFolder>();
        foreach (var f in Folders) if (!unselected.Contains(f.name)) list.Add(f);
        return list;
    }

    /// <summary>Ticks exactly the folder (or the folders under a parent path) - the Unity window's per-folder Exe button.</summary>
    public void SelectOnly(string relativePath)
    {
        var path = relativePath.Replace('\\', '/').Trim('/');
        settings.unselected.Clear();
        foreach (var f in Folders)
            if (!string.Equals(f.name, path, StringComparison.OrdinalIgnoreCase) && !f.name.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase))
                settings.unselected.Add(f.name);
    }

    /// <summary>ImageClassifierWindow.ApplyReportSelection: ticks exactly the work folders the report page's Save selection listed.</summary>
    public string ApplyReportSelection()
    {
        var sel = ImageWorkFolders.LoadDatabaseField(Root, ImageWorkFolders.SelectionField, out var error);
        if (error != null) return ImageWorkFolders.DatabaseFileName + " unreadable: " + error;
        if (sel == null) return $"No selection in {ImageWorkFolders.DatabaseFileName} - select images in the report and press Save selection there first.";
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (sel["folders"] is Newtonsoft.Json.Linq.JArray folders)
            foreach (var token in folders) wanted.Add((string)token);
        int matched = 0;
        settings.unselected.Clear();
        foreach (var f in Folders)
        {
            if (wanted.Remove(f.name)) matched++;
            else settings.unselected.Add(f.name);
        }
        int images = sel["images"] is Newtonsoft.Json.Linq.JArray list ? list.Count : 0;
        var status = $"Report selection (saved {(string)sel["saved"] ?? "?"}): {images} images in {matched} folders selected.";
        if (wanted.Count > 0) status += $" {wanted.Count} folder(s) no longer exist: {string.Join(", ", wanted)}.";
        return status;
    }

    public void ReloadVerified()
    {
        Verified = ImageWorkFolders.LoadVerifiedFolders(Root, out var error);
        VerifiedError = error;
    }

    public void SetVerified(IEnumerable<string> names, bool on)
    {
        foreach (var name in names)
            if (on) Verified.Add(name);
            else Verified.Remove(name);
        ImageWorkFolders.SaveVerifiedFolders(Root, Verified);
    }

    // ---------------------------------------------------------------- 1. tag, 2. analyze

    public async Task TagAsync(List<ImageReportFolder> targets, bool force, Action<string, float?> progress, CancellationToken ct)
    {
        Log.Clear();
        string model = ModelName;
        using var tagger = new WdTagger(settings.modelsFolder.Trim());
        for (int i = 0; i < targets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var f = targets[i];
            string prefix = $"Tagging folder {i + 1}/{targets.Count}: {f.name} - ";
            if (ImageTagTask.ScanImages(f.path).Count == 0) { Log.Add($"{f.name}: no images, skipped"); continue; }
            var p = new ImageTagProgress();
            try
            {
                await ImageTagTask.RunAsync(f.path, force, p,
                    () => progress(prefix + p.status + (tagger.Provider != null ? $" [{tagger.Provider}]" : ""), p.toTag > 0 ? p.Fraction : null),
                    ct, RulesPath, model, settings.threshold, settings.characterThreshold, Math.Max(1, settings.batchSize), 1, () => new SharedTagger(tagger));
                Log.Add($"{f.name}: {p.total} images, tagged {p.tagged}, up to date {p.skipped}" + (p.failed > 0 ? $", failed {p.failed}" : ""));
                for (int k = 0; k < p.failures.Count && k < 5; k++) Log.Add("    " + p.failures[k]);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e) { Log.Add($"{f.name}: error - {e.Message}"); }
        }
        Provider = tagger.Provider;
    }

    /// <summary>RunModsAnalyze: analyzes each tagged target (writes _image_analysis.jsonl, creates the category folders).</summary>
    public void Analyze(List<ImageReportFolder> targets, Action<string, float?> progress, CancellationToken ct, bool clearLog = true)
    {
        if (clearLog) Log.Clear();
        var vocabularies = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        for (int i = 0; i < targets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var f = targets[i];
            progress($"Analyzing {f.name} ({i + 1}/{targets.Count})", i / (float)targets.Count);
            if (!File.Exists(Path.Combine(f.path, ImageTagStore.FileName))) { Log.Add($"{f.name}: not tagged (run Tag)"); continue; }
            try
            {
                var a = AnalyzeFolder(f.path, vocabularies);
                Log.Add($"{f.name}: {a.results.Count} images - confident {a.Count(ClassificationStatus.Confident)}, low {a.Count(ClassificationStatus.LowConfidence)}, " +
                        $"unmatched {a.Count(ClassificationStatus.Unmatched)}" + (a.untagged > 0 ? $", not tagged {a.untagged}" : ""));
            }
            catch (Exception e) { Log.Add($"{f.name}: error - {e.Message}"); }
        }
    }

    /// <summary>Tagged folders with a missing or out-of-date analysis ("Analyze all outdated", whatever is ticked).</summary>
    public List<ImageReportFolder> Outdated()
    {
        var list = new List<ImageReportFolder>();
        foreach (var f in Folders) if (f.hasTagFile && (f.cache == null || f.stale != null)) list.Add(f);
        return list;
    }

    string ModelName
    {
        get
        {
            var model = settings.model.Trim();
            return model.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase) ? model[..^5] : model;
        }
    }

    /// <summary>AnalyzeWorkFolder: with the vocabulary of the model its tag file was made with.</summary>
    ImageAnalysisResult AnalyzeFolder(string path, Dictionary<string, HashSet<string>> vocabularies)
    {
        var model = ImageTagStore.Load(path).Header?.model ?? ModelName;
        if (!vocabularies.TryGetValue(model, out var vocabulary))
            vocabularies[model] = vocabulary = ImageRuleLinter.LoadVocabulary(settings.modelsFolder.Trim(), model);
        return ImageAnalysis.Run(path, RulesPath, vocabulary, !settings.reclassifySorted);
    }

    // ---------------------------------------------------------------- 3. move, 3.5 back to root, 4. rename, 4.5 restore names

    /// <summary>Builds the preview of a run; nothing changes on disk except the analyses Move / Rename make (as in Unity).</summary>
    public PendingRun Preview(string action, List<ImageReportFolder> targets, Action<string, float?> progress, CancellationToken ct)
    {
        Log.Clear();
        var run = new PendingRun { action = action };
        var vocabularies = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var rules = action == "unmove" || action == "restore" ? ImageRulesJsonLoader.Load(RulesPath) : null;
        for (int i = 0; i < targets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var f = targets[i];
            progress($"Planning {f.name} ({i + 1}/{targets.Count})", i / (float)targets.Count);
            if (!f.hasTagFile) { Log.Add($"{f.name}: not tagged (run Tag)"); continue; }
            try
            {
                switch (action)
                {
                    case "move":
                    case "rename":
                        var step = action == "move" ? ImageClassifyStep.Move : ImageClassifyStep.Rename;
                        var a = AnalyzeFolder(f.path, vocabularies);
                        bool includeLow = settings.lowConfidenceMode == 0 ? ImageClassifyMover.NextPassIncludesLowConfidence(f.path, step) : settings.lowConfidenceMode == 2;
                        run.plans.Add((f, a, ImageClassifyMover.BuildPlan(a, includeLow, step)));
                        break;
                    case "unmove":
                        run.plans.Add((f, null, ImageClassifyMover.PlanMoveToRoot(f.path, rules)));
                        break;
                    case "restore":
                        run.restores.Add((f, ImageClassifyMover.PreviewRestoreOriginalNames(f.path, rules)));
                        break;
                }
            }
            catch (Exception e) { Log.Add($"{f.name}: error - {e.Message}"); }
        }
        return run;
    }

    /// <summary>The preview as the page shows it: { action, total, folders: [{ name, summary }], rows: [{ folder, from, to, low }], more }.</summary>
    public static object Describe(PendingRun run)
    {
        var folders = new List<object>();
        var rows = new List<object>();
        int total = 0, more = 0;
        foreach (var (f, _, p) in run.plans)
        {
            total += p.moves.Count;
            folders.Add(new { name = f.name, count = p.moves.Count, summary = run.action == "unmove" ? UnmoveSummary(p) : PlanSummary(p) });
            foreach (var m in p.moves)
                if (rows.Count < PlanRowsShown) rows.Add(new { folder = f.name, from = m.from, to = m.to, low = m.status == nameof(ClassificationStatus.LowConfidence) });
                else more++;
            foreach (var s in p.skipped)
                if (rows.Count < PlanRowsShown) rows.Add(new { folder = f.name, from = s, to = (string)null, low = false });
        }
        foreach (var (f, r) in run.restores)
        {
            total += r.moves.Count;
            folders.Add(new { name = f.name, count = r.moves.Count,
                summary = $"{r.moves.Count} to restore · {r.alreadyOriginal} already original" + (r.skipped.Count > 0 ? $" · {r.skipped.Count} skipped" : "") });
            foreach (var m in r.moves)
                if (rows.Count < PlanRowsShown) rows.Add(new { folder = f.name, from = m.from, to = m.to, low = false });
                else more++;
            foreach (var s in r.skipped)
                if (rows.Count < PlanRowsShown) rows.Add(new { folder = f.name, from = s, to = (string)null, low = false });
        }
        return new { action = run.action, total, folders, rows, more };
    }

    /// <summary>ImageClassifierWindow.PlanSummary, with the pass line DrawModsPlan shows before it.</summary>
    static string PlanSummary(ImageMovePlan p) =>
        $"pass {p.passNumber}, {(p.includeLowConfidence ? "with low confidence" : "confident only")}: " +
        $"{p.moves.Count} images {(p.step == ImageClassifyStep.Rename ? "renamed" : "move")} · " +
        $"{p.alreadyInPlace} {(p.step == ImageClassifyStep.Rename ? "already named" : "already in place")} · " +
        (p.step == ImageClassifyStep.Rename ? $"{p.notInCategoryFolder} not in a category folder (left alone) · " : "") +
        $"{p.lowConfidenceHeldBack} low confidence held back · {p.lowConfidenceNeverMoved} low confidence never moved · {p.unmatched} unmatched stay" +
        (p.keptOut > 0 ? $" · {p.keptOut} moved out by you stay" : "");

    static string UnmoveSummary(ImageMovePlan p) =>
        $"{p.moves.Count} back to the work folder" + (p.skipped.Count > 0 ? $" · {p.skipped.Count} skipped (name taken)" : "") +
        " · hand-sorted images stay";

    /// <summary>ExecuteModsPlans / RestoreModsNames / Move back to root: runs the confirmed preview, then analyzes the touched folders again.</summary>
    public void Execute(PendingRun run, Action<string, float?> progress)
    {
        Log.Clear();
        var rules = ImageRulesJsonLoader.Load(RulesPath);
        var vocabularies = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (f, a, p) in run.plans)
        {
            if (p.moves.Count == 0) continue;
            var name = f.name;
            try
            {
                void Step(int i, int n) => progress($"{name}: moving {i + 1}/{n}", n == 0 ? 1 : i / (float)n);
                var pass = run.action == "unmove"
                    ? ImageClassifyMover.MoveToRoot(p, rules, ImageClassifyMover.FileSystemMove, settings.deleteEmptyFolders, Step)
                    : ImageClassifyMover.Execute(p, a.rules, ImageClassifyMover.FileSystemMove, settings.deleteEmptyFolders, Step);
                int failed = 0;
                foreach (var m in pass.moves) if (m.error != null) failed++;
                Log.Add($"{name}: {(run.action == "rename" ? "renamed" : "moved")} {pass.moves.Count - failed}" + (failed > 0 ? $", {failed} failed (images stayed)" : ""));
                foreach (var m in pass.moves) if (m.error != null) Log.Add($"    {m.from}: {m.error}");
            }
            catch (Exception e) { Log.Add($"{name}: error - {e.Message}"); }
            // the cache must describe the new file places
            try { AnalyzeFolder(f.path, vocabularies); }
            catch (Exception e) { Log.Add($"{name}: moved, but the analysis could not be rewritten - {e.Message}"); }
        }
        foreach (var (f, r) in run.restores)
        {
            if (r.moves.Count == 0) continue;
            var name = f.name;
            try
            {
                var result = ImageClassifyMover.RestoreOriginalNames(f.path, rules, ImageClassifyMover.FileSystemMove,
                    (i, n) => progress($"{name}: renaming {i + 1}/{n}", n == 0 ? 1 : i / (float)n));
                Log.Add($"{name}: restored {result.restored}, skipped {result.skipped.Count}, failed {result.failures.Count}");
                foreach (var failure in result.failures) Log.Add("    " + failure);
            }
            catch (Exception e) { Log.Add($"{name}: error - {e.Message}"); }
            // only folders analyzed before: their category folders already exist, so this changes no folder structure
            if (f.cache != null)
            {
                try { AnalyzeFolder(f.path, vocabularies); }
                catch (Exception e) { Log.Add($"{name}: restored, but the analysis could not be rewritten - {e.Message}"); }
            }
        }
    }

    // ---------------------------------------------------------------- report

    /// <summary>WriteModsReport: re-reads every folder and writes &lt;root&gt;/_image_database.html with the Mods report's features
    /// (selection, overrides, verified folders, portrait handler and character pairing views).</summary>
    public void WriteReport()
    {
        Refresh();
        ImageRules rules = null;
        try { rules = ImageRulesJsonLoader.Load(RulesPath); }
        catch (Exception) { /* the report still renders; unused rules and bold tags are left out */ }
        var root = Root;
        var title = string.Equals(Path.GetFileName(root.TrimEnd('\\', '/')), "Mods", StringComparison.OrdinalIgnoreCase) ? "Mods asset packs" : Path.GetFileName(root);
        var json = ImageReport.BuildReportJson(root, title, Folders, rules, RulesPath, DateTime.Now, ImageWorkFolders.DatabaseFileName,
            settings.masterListPath.Trim(), settings.characterDbPath.Trim());
        File.WriteAllText(ReportPath, ReadResource("DatabaseReport_Template.html").Replace(ImageReport.DataPlaceholder, json), new UTF8Encoding(false));
    }

    public static string ReadResource(string name)
    {
        using var stream = typeof(Workspace).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The embedded {name} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
