using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public class RpgmExportOptions
{
    public bool PingPongOnly;
    public bool IncludeDiskOnly;
    /// <summary>When non-null, only buildable sequences whose Key is in this set are exported as animated WebP.</summary>
    public HashSet<string> SelectedKeys;
    /// <summary>Optional buildable sequences to extract as normal PNG images (decrypted/unpacked) alongside WebP exports.</summary>
    public HashSet<string> PngKeys;
    /// <summary>Output folder for animated WebP files (and manifest).</summary>
    public string OutputFolder;
    /// <summary>Output folder for normal PNG exports; defaults to OutputFolder when null/empty.</summary>
    public string PngOutputFolder;
    /// <summary>When true, normal PNG exports are written flat into PngOutputFolder instead of keeping original subfolders.</summary>
    public bool FlattenOutput;
    /// <summary>Absolute paths.</summary>
    public string Img2Webp, Cwebp;
    /// <summary>Work folder for decrypted frames; deleted afterwards.</summary>
    public string TempRoot;
    public float Quality = 90f;
    public int Method = 4;
    public bool Overwrite;
}

/// <summary>Shared between the export worker and the window; counters are only written by the worker.</summary>
public class RpgmExportProgress
{
    public volatile int Total, Done, Written, Skipped, Failed;
    public volatile string Current = "";
    readonly List<string> log = new List<string>();

    public void AddLog(string line)
    {
        lock (log) log.Add(line);
    }

    public List<string> LogSnapshot()
    {
        lock (log) return new List<string>(log);
    }
}

/// <summary>
/// Plan_RpgMakerAnimConvert.md A5-A6: per sequence, decrypts the frames into a temp folder (strips sliced with cwebp -crop), encodes them
/// with img2webp from an argument file, moves the result to &lt;output&gt;/&lt;picture subfolder&gt;/&lt;name&gt;.webp and records it in
/// &lt;output&gt;/_rpgmaker_anim.json. Touches no Unity API.
/// </summary>
public static class RpgmAnimExporter
{
    public const string ManifestName = "_rpgmaker_anim.json";
    const double MsPerTick = 1000.0 / 60.0;
    /// <summary>Below CreateProcess's 32767 limit, leaving room for the exe path.</summary>
    const int MaxCommandLine = 32000;

    /// <summary>What an action would encode: when selectedKeys is non-null, exports those buildable sequences (using ping-pong mode when
    /// pingPongOnly is set and available, else default); otherwise Extract all = buildable detected animations (plus disk-only groups when
    /// includeDiskOnly is on); Ping-pong only = event-referenced sequences with a ping-pong use, in their most-used ping-pong mode.</summary>
    public static List<(RpgmSequence seq, RpgmMode mode)> Select(RpgmScanResult scan, bool pingPongOnly, bool includeDiskOnly = false,
        ICollection<string> selectedKeys = null)
    {
        var jobs = new List<(RpgmSequence, RpgmMode)>();
        if (scan == null) return jobs;
        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            if (!seq.Buildable) continue;
            if (seq.Default?.Sample?.Source == RpgmUseSource.Still) continue; // 1-frame stills are PNG-only
            if (selectedKeys != null)
            {
                if (!selectedKeys.Contains(seq.Key)) continue;
                jobs.Add((seq, pingPongOnly && seq.PingPong != null ? seq.PingPong : seq.Default));
            }
            else if (pingPongOnly)
            {
                if (seq.DiskOnly || seq.PingPong == null) continue;
                jobs.Add((seq, seq.PingPong));
            }
            else
            {
                if (seq.DiskOnly && !includeDiskOnly) continue;
                jobs.Add((seq, seq.Default));
            }
        }
        return jobs;
    }

    public static List<(RpgmSequence seq, RpgmMode mode)> SelectPngs(RpgmScanResult scan, ICollection<string> pngKeys)
    {
        var jobs = new List<(RpgmSequence, RpgmMode)>();
        if (scan == null || pngKeys == null || pngKeys.Count == 0) return jobs;
        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            if (!seq.Buildable || !pngKeys.Contains(seq.Key)) continue;
            jobs.Add((seq, seq.Default));
        }
        return jobs;
    }

    public static void Run(RpgmScanResult scan, RpgmExportOptions opt, RpgmExportProgress progress, CancellationToken ct)
    {
        var jobs = Select(scan, opt.PingPongOnly, opt.IncludeDiskOnly, opt.SelectedKeys);
        var pngJobs = SelectPngs(scan, opt.PngKeys);
        progress.Total = jobs.Count + pngJobs.Count;
        if (jobs.Count > 0)
        {
            Directory.CreateDirectory(opt.OutputFolder);
            Directory.CreateDirectory(opt.TempRoot);
        }
        var pngOutRoot = string.IsNullOrEmpty(opt.PngOutputFolder) ? opt.OutputFolder : opt.PngOutputFolder;
        if (pngJobs.Count > 0) Directory.CreateDirectory(pngOutRoot);

        var manifestPath = Path.Combine(opt.OutputFolder, ManifestName);
        var manifest = jobs.Count > 0 ? LoadManifest(manifestPath) : null;
        var entries = manifest?["sequences"] as JObject;
        if (manifest != null && entries == null) { entries = new JObject(); manifest["sequences"] = entries; }

        try
        {
            for (int i = 0; i < jobs.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var (seq, mode) = jobs[i];
                progress.Current = seq.Key;
                var dest = Path.Combine(opt.OutputFolder, seq.OutputRelPath.Replace('/', Path.DirectorySeparatorChar));

                if (File.Exists(dest) && !opt.Overwrite)
                {
                    seq.Status = "skipped (exists)";
                    progress.Skipped++;
                    progress.Done++;
                    continue;
                }

                var work = Path.Combine(opt.TempRoot, i.ToString("D5"));
                try
                {
                    Encode(scan.Game, mode.Sample, work, dest, opt, ct);
                    seq.Status = "written";
                    progress.Written++;
                    entries[seq.Key] = ManifestEntry(scan.Game, seq, mode);
                }
                catch (OperationCanceledException)
                {
                    seq.Status = "cancelled";
                    throw;
                }
                catch (Exception e)
                {
                    seq.Status = "failed: " + e.Message;
                    progress.Failed++;
                    progress.AddLog($"{seq.Key}: {e.Message}");
                }
                finally
                {
                    TryDeleteDirectory(work);
                }
                progress.Done++;
            }

            var usedPngPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pngJobs.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var (seq, mode) = pngJobs[i];
                progress.Current = seq.Key + " (png)";
                try
                {
                    var (writtenCount, skippedCount) = ExportPngs(scan.Game, mode.Sample, pngOutRoot, opt, usedPngPaths, ct);
                    if (writtenCount > 0)
                    {
                        seq.Status = $"written ({writtenCount} png)";
                        progress.Written++;
                    }
                    else
                    {
                        seq.Status = skippedCount > 0 ? "skipped (exists)" : "written";
                        progress.Skipped++;
                    }
                }
                catch (OperationCanceledException)
                {
                    seq.Status = "cancelled";
                    throw;
                }
                catch (Exception e)
                {
                    seq.Status = "failed: " + e.Message;
                    progress.Failed++;
                    progress.AddLog($"{seq.Key} (png): {e.Message}");
                }
                progress.Done++;
            }
        }
        finally
        {
            if (manifest != null)
            {
                manifest["updated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                File.WriteAllText(manifestPath, manifest.ToString(Formatting.Indented), new UTF8Encoding(false));
            }
            TryDeleteDirectory(opt.TempRoot);
        }
    }

    static (int written, int skipped) ExportPngs(RpgmGame game, RpgmUse use, string outRoot, RpgmExportOptions opt,
        HashSet<string> usedPaths, CancellationToken ct)
    {
        int written = 0, skipped = 0;
        var seenCells = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int c = 0; c < use.Cells.Count; c++)
        {
            ct.ThrowIfCancellationRequested();
            string cell = use.Cells[c];
            if (!seenCells.Add(cell)) continue;
            if (!game.Pictures.TryGetValue(cell, out var sourceFile))
                throw new FileNotFoundException("missing picture: " + cell);

            string rel = opt.FlattenOutput ? FlatPngName(cell) : cell.Replace('\\', '/') + ".png";
            rel = UniqueRelPath(rel, usedPaths);
            string dest = Path.Combine(outRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(dest) && !opt.Overwrite)
            {
                skipped++;
                continue;
            }
            byte[] png = game.ReadPng(sourceFile);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.WriteAllBytes(dest, png);
            written++;
        }
        return (written, skipped);
    }

    static string FlatPngName(string cell)
    {
        int slash = cell.LastIndexOf('/');
        string file = slash >= 0 ? cell.Substring(slash + 1) : cell;
        return (file.Length > 0 ? file : "image") + ".png";
    }

    static string UniqueRelPath(string rel, HashSet<string> used)
    {
        if (used.Add(rel)) return rel;
        string ext = Path.GetExtension(rel);
        string stem = rel.Substring(0, rel.Length - ext.Length);
        for (int i = 2; ; i++)
        {
            string candidate = $"{stem}_{i}{ext}";
            if (used.Add(candidate)) return candidate;
        }
    }

    static void Encode(RpgmGame game, RpgmUse use, string work, string dest, RpgmExportOptions opt, CancellationToken ct)
    {
        Directory.CreateDirectory(work);

        // one file per distinct cell; repeated cells (ping-pong, custom orders) reuse it
        var cellFiles = new string[use.CellCount];
        if (use.IsStrip)
        {
            var source = game.Pictures[use.Cells[0]];
            File.WriteAllBytes(Path.Combine(work, "strip.png"), game.ReadPng(source));
            if (!game.TryReadImageSize(source, out int w, out int h)) throw new InvalidDataException("unreadable strip size");
            int cellW = use.StripVertical ? w : w / use.StripCells;
            int cellH = use.StripVertical ? h / use.StripCells : h;
            if (!File.Exists(opt.Cwebp)) throw new FileNotFoundException("cwebp.exe not found (needed for strip images): " + opt.Cwebp);
            for (int k = 0; k < use.Order.Count; k++)
            {
                int cell = use.Order[k];
                if (cellFiles[cell] != null) continue;
                cellFiles[cell] = $"c{cell:D3}.webp";
                int x = use.StripVertical ? 0 : cell * cellW;
                int y = use.StripVertical ? cell * cellH : 0;
                RunTool(opt.Cwebp, $"-quiet -lossless -exact -crop {x} {y} {cellW} {cellH} strip.png -o {cellFiles[cell]}", work, ct);
            }
        }
        else
        {
            for (int k = 0; k < use.Order.Count; k++)
            {
                int cell = use.Order[k];
                if (cellFiles[cell] != null) continue;
                cellFiles[cell] = $"c{cell:D3}.png";
                File.WriteAllBytes(Path.Combine(work, cellFiles[cell]), game.ReadPng(game.Pictures[use.Cells[cell]]));
            }
        }

        // frame options are sticky. The Windows img2webp can't read an argument file, so short cell names in the working folder keep the
        // command line (32767 chars) good for ~2000 steps
        var args = new StringBuilder(64 + use.Order.Count * 24);
        args.Append("-loop ").Append(use.Loop ? 0 : 1)
            .Append(" -lossy -q ").Append(opt.Quality.ToString("0.##", CultureInfo.InvariantCulture))
            .Append(" -m ").Append(opt.Method);
        // cumulative rounding keeps 1-tick (16.67 ms) sequences from drifting
        int ticks = 0, prevEndMs = 0;
        for (int k = 0; k < use.Order.Count; k++)
        {
            ticks += use.Ticks[k];
            int endMs = (int)Math.Round(ticks * MsPerTick);
            args.Append(" -d ").Append(Math.Max(1, endMs - prevEndMs)).Append(' ').Append(cellFiles[use.Order[k]]);
            prevEndMs = endMs;
        }
        args.Append(" -o out.webp");
        if (args.Length > MaxCommandLine) throw new InvalidOperationException($"{use.Order.Count} steps are too many for one img2webp command line");
        RunTool(opt.Img2Webp, args.ToString(), work, ct);

        var produced = Path.Combine(work, "out.webp");
        if (!File.Exists(produced)) throw new IOException("img2webp produced no file");
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        if (File.Exists(dest)) File.Delete(dest);
        File.Move(produced, dest);
    }

    static void RunTool(string exe, string arguments, string workingDirectory, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe, arguments)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        var output = new StringBuilder();
        using (var p = new Process { StartInfo = psi })
        {
            p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            while (!p.WaitForExit(200))
            {
                if (!ct.IsCancellationRequested) continue;
                try { p.Kill(); } catch (Exception) { /* already exited */ }
                ct.ThrowIfCancellationRequested();
            }
            p.WaitForExit();
            if (p.ExitCode != 0)
            {
                string text;
                lock (output) text = output.ToString().Trim();
                int lastLine = text.LastIndexOf('\n');
                throw new IOException($"{Path.GetFileName(exe)} exit {p.ExitCode}: {(lastLine >= 0 ? text.Substring(lastLine + 1) : text)}");
            }
        }
    }

    static JObject ManifestEntry(RpgmGame game, RpgmSequence seq, RpgmMode mode)
    {
        var use = mode.Sample;
        return new JObject
        {
            ["file"] = seq.OutputRelPath,
            ["source"] = use.Source.ToString(),
            ["cells"] = use.CellCount,
            ["steps"] = use.Order.Count,
            ["durationMs"] = (int)Math.Round(use.TotalTicks * MsPerTick),
            ["loop"] = use.Loop,
            ["pingpong"] = use.PingPong,
            ["uses"] = mode.Count,
            ["otherModes"] = seq.Modes.Count - 1,
            ["game"] = game.InputFolder
        };
    }

    static JObject LoadManifest(string path)
    {
        if (!File.Exists(path)) return new JObject();
        try { return JObject.Parse(File.ReadAllText(path, Encoding.UTF8)); }
        catch (Exception) { return new JObject(); }
    }

    static void TryDeleteDirectory(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception) { /* left for the next run / Unity's Temp cleanup */ }
    }

    // ------------------------------------------------------------------ Mode 1: Raw image extraction (no processing)

    /// <summary>
    /// Extracts every picture from an RPG Maker game (MV/MZ plain or encrypted, VX Ace unpacked or Game.rgss3a) as raw .png
    /// without any re-encoding or animation processing.
    /// </summary>
    public static void ExtractAllImages(RpgmGame game, string outputFolder, bool flatten, bool overwrite,
        RpgmExportProgress progress, CancellationToken ct)
    {
        if (game == null || !game.IsValid) throw new InvalidOperationException(game?.Error ?? "Invalid game.");
        Directory.CreateDirectory(outputFolder);

        var keys = new List<string>(game.Pictures.Keys);
        keys.Sort(StringComparer.OrdinalIgnoreCase);
        progress.Total = keys.Count;

        var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < keys.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            string key = keys[i];
            progress.Current = key;
            try
            {
                string sourceFile = game.Pictures[key];
                string rel = flatten ? FlatPngName(key) : key.Replace('\\', '/') + ".png";
                rel = UniqueRelPath(rel, usedPaths);
                string dest = Path.Combine(outputFolder, rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(dest) && !overwrite)
                {
                    progress.Skipped++;
                }
                else
                {
                    byte[] png = game.ReadPng(sourceFile);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.WriteAllBytes(dest, png);
                    progress.Written++;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)
            {
                progress.Failed++;
                progress.AddLog($"{key}: {e.Message}");
            }
            progress.Done++;
        }
    }

    // ------------------------------------------------------------------ Mode 2: Manual folder -> animated WebP

    public const string WebpSetsFileName = "_webp_sets.json";

    public enum FolderGroupMode { BySubfolder, ByFilenamePrefix }

    /// <summary>One persisted user-defined or agent-verified WebP classification stored in _webp_sets.json.</summary>
    public class WebpSetDef
    {
        public string Name = "";
        public string Prefix = "";
        public bool PingPong;
        /// <summary>Playback speed in frames per second (default 4 = 0.25s/frame; ignored when DelaysMs is provided).</summary>
        public float Fps = 4f;
        /// <summary>Matched or explicit frame paths/stems (when DelaysMs or Source is set, treated as authoritative play order).</summary>
        public readonly List<string> Frames = new List<string>();
        /// <summary>Optional explicit per-step delays in milliseconds, parallel to Frames (e.g. verified from game scripts).</summary>
        public readonly List<int> DelaysMs = new List<int>();
        /// <summary>Optional provenance tag (e.g. "game code (verified)").</summary>
        public string Source = "";
        /// <summary>Optional human/agent note.</summary>
        public string Note = "";
        /// <summary>Last built .webp path relative to output folder (empty if not built yet).</summary>
        public string Output = "";
        public string BuiltAt = "";

        public bool HasExplicitTimeline => DelaysMs.Count > 0 || !string.IsNullOrEmpty(Source);
    }

    public class FolderImage
    {
        public string RelPath;  // '/' separated relative to source root (with .png)
        public string FullPath;
        public string Dir;      // '/' separated subfolder, "" at root
        public string Name;     // filename without .png
    }

    public class FolderSequence
    {
        public string Key;
        public string Prefix = "";
        public bool PingPong;
        /// <summary>When &gt; 0, overrides global ticksPerFrame (1000 / Fps ms per step).</summary>
        public float Fps;
        /// <summary>When non-empty and parallel to Files, uses exact per-step delays in ms and Files as the exact step order.</summary>
        public readonly List<int> DelaysMs = new List<int>();
        public string Source = "";
        public string OutputRelPath;
        public readonly List<string> Files = new List<string>();
        public int Width, Height;
        public string Problem = "";
        public bool Buildable => string.IsNullOrEmpty(Problem) && Files.Count >= 2;
    }

    public static List<WebpSetDef> LoadWebpSets(string outputFolder)
    {
        var list = new List<WebpSetDef>();
        if (string.IsNullOrEmpty(outputFolder)) return list;
        var path = Path.Combine(outputFolder, WebpSetsFileName);
        if (!File.Exists(path)) return list;
        try
        {
            var root = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (root["sets"] is JArray arr)
            {
                foreach (var t in arr)
                {
                    if (!(t is JObject o)) continue;
                    var prefix = ((string)o["prefix"] ?? "").Trim();
                    var name = ((string)o["name"] ?? "").Trim().Replace('\\', '/');
                    if (prefix.Length == 0 && name.Length == 0) continue;
                    if (name.Length == 0) name = prefix;
                    if (prefix.Length == 0) prefix = name;
                    float fps = (float?)o["fps"] ?? 4f;
                    if (fps <= 0f) fps = 4f;
                    var def = new WebpSetDef
                    {
                        Name = name,
                        Prefix = prefix,
                        PingPong = (bool?)o["pingPong"] ?? false,
                        Fps = fps,
                        Source = (string)o["source"] ?? "",
                        Note = (string)o["note"] ?? "",
                        Output = (string)o["output"] ?? "",
                        BuiltAt = (string)o["builtAt"] ?? ""
                    };
                    if (o["frames"] is JArray fr)
                    {
                        foreach (var f in fr) if (f.Type == JTokenType.String) def.Frames.Add((string)f);
                    }
                    if (o["delaysMs"] is JArray dm)
                    {
                        foreach (var d in dm)
                        {
                            int ms = (int?)d ?? 0;
                            if (ms > 0) def.DelaysMs.Add(ms);
                        }
                    }
                    list.Add(def);
                }
            }
        }
        catch (Exception) { }
        return list;
    }

    public static void SaveWebpSets(string outputFolder, List<WebpSetDef> sets, string sourceFolder = null)
    {
        if (string.IsNullOrEmpty(outputFolder)) return;
        Directory.CreateDirectory(outputFolder);
        var arr = new JArray();
        if (sets != null)
        {
            for (int i = 0; i < sets.Count; i++)
            {
                var s = sets[i];
                if (string.IsNullOrWhiteSpace(s.Prefix) && string.IsNullOrWhiteSpace(s.Name)) continue;
                var fr = new JArray();
                for (int f = 0; f < s.Frames.Count; f++) fr.Add(s.Frames[f]);
                var item = new JObject
                {
                    ["name"] = string.IsNullOrWhiteSpace(s.Name) ? s.Prefix : s.Name,
                    ["prefix"] = s.Prefix,
                    ["pingPong"] = s.PingPong,
                    ["fps"] = Math.Round(s.Fps > 0f ? s.Fps : 4f, 2),
                    ["frameCount"] = s.Frames.Count,
                    ["frames"] = fr
                };
                if (s.DelaysMs.Count > 0)
                {
                    var dm = new JArray();
                    for (int d = 0; d < s.DelaysMs.Count; d++) dm.Add(s.DelaysMs[d]);
                    item["delaysMs"] = dm;
                }
                if (!string.IsNullOrEmpty(s.Source)) item["source"] = s.Source;
                if (!string.IsNullOrEmpty(s.Note)) item["note"] = s.Note;
                item["output"] = s.Output ?? "";
                item["builtAt"] = s.BuiltAt ?? "";
                arr.Add(item);
            }
        }
        var root = new JObject
        {
            ["sourceFolder"] = sourceFolder ?? "",
            ["updated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            ["sets"] = arr
        };
        File.WriteAllText(Path.Combine(outputFolder, WebpSetsFileName), root.ToString(Formatting.Indented), new UTF8Encoding(false));
    }

    /// <summary>Lists all plain .png images under rootFolder (skipping _animation/ and _rpgmaker_thumbs/), natural-sorted.</summary>
    public static List<FolderImage> ScanFolderImages(string rootFolder, CancellationToken ct)
    {
        var list = new List<FolderImage>();
        if (string.IsNullOrEmpty(rootFolder) || !Directory.Exists(rootFolder)) return list;
        string fullRoot = Path.GetFullPath(rootFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var file in Directory.EnumerateFiles(fullRoot, "*.png", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            string rel = file.Substring(fullRoot.Length + 1).Replace('\\', '/');
            if (rel.StartsWith("_animation/", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("_rpgmaker_thumbs/", StringComparison.OrdinalIgnoreCase)) continue;
            string noExt = rel.Substring(0, rel.Length - 4);
            int slash = noExt.LastIndexOf('/');
            list.Add(new FolderImage
            {
                RelPath = rel,
                FullPath = file,
                Dir = slash >= 0 ? noExt.Substring(0, slash) : "",
                Name = slash >= 0 ? noExt.Substring(slash + 1) : noExt
            });
        }
        list.Sort((a, b) => NaturalCompare(a.RelPath, b.RelPath));
        return list;
    }

    /// <summary>
    /// Resolves persisted WebpSetDef classifications against scanned folder images. Sets with explicit frames + delaysMs/source
    /// keep their exact ordered timeline; regex sets match longest-pattern-first.
    /// </summary>
    public static List<FolderSequence> ResolveWebpSets(List<FolderImage> images, List<WebpSetDef> sets, bool flatten, CancellationToken ct)
    {
        var result = new List<FolderSequence>();
        if (images == null || sets == null || sets.Count == 0) return result;

        // Lookup tables for explicit frame resolution (relPath, relPath without .png, bare stem)
        var byRel = new Dictionary<string, FolderImage>(StringComparer.OrdinalIgnoreCase);
        var byRelNoExt = new Dictionary<string, FolderImage>(StringComparer.OrdinalIgnoreCase);
        var byStem = new Dictionary<string, FolderImage>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < images.Count; i++)
        {
            var img = images[i];
            byRel[img.RelPath] = img;
            var noExt = img.RelPath.Substring(0, img.RelPath.Length - 4);
            byRelNoExt[noExt] = img;
            if (!byStem.ContainsKey(img.Name)) byStem[img.Name] = img;
        }

        // Compile regexes only for non-explicit sets (longest pattern first so more specific rules win)
        var compiled = new List<(WebpSetDef def, Regex rx, bool hasSlash)>(sets.Count);
        var invalidErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int s = 0; s < sets.Count; s++)
        {
            var def = sets[s];
            if (def.HasExplicitTimeline) continue;
            try
            {
                var rx = new Regex(def.Prefix, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                compiled.Add((def, rx, def.Prefix.IndexOf('/') >= 0));
            }
            catch (ArgumentException e)
            {
                invalidErrors[def.Name] = "invalid regex: " + e.Message;
            }
        }
        compiled.Sort((a, b) => b.def.Prefix.Length.CompareTo(a.def.Prefix.Length));

        var buckets = new Dictionary<string, List<FolderImage>>(StringComparer.OrdinalIgnoreCase);
        if (compiled.Count > 0)
        {
            for (int i = 0; i < images.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var img = images[i];
                string noExt = img.RelPath.Substring(0, img.RelPath.Length - 4);
                for (int s = 0; s < compiled.Count; s++)
                {
                    var c = compiled[s];
                    string target = c.hasSlash ? noExt : img.Name;
                    if (!c.rx.IsMatch(target)) continue;
                    if (!buckets.TryGetValue(c.def.Name, out var list))
                    {
                        list = new List<FolderImage>();
                        buckets[c.def.Name] = list;
                    }
                    list.Add(img);
                    break;
                }
            }
        }

        var usedOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int s = 0; s < sets.Count; s++)
        {
            ct.ThrowIfCancellationRequested();
            var def = sets[s];
            var seq = new FolderSequence
            {
                Key = def.Name,
                Prefix = def.Prefix,
                PingPong = def.PingPong,
                Fps = def.Fps > 0f ? def.Fps : 4f,
                Source = def.Source ?? ""
            };

            if (def.HasExplicitTimeline)
            {
                int missing = 0;
                string firstMissing = null;
                for (int f = 0; f < def.Frames.Count; f++)
                {
                    var raw = (def.Frames[f] ?? "").Trim().Replace('\\', '/');
                    FolderImage found;
                    if (!byRel.TryGetValue(raw, out found)
                        && !byRelNoExt.TryGetValue(raw, out found)
                        && !byStem.TryGetValue(raw.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? raw.Substring(0, raw.Length - 4) : raw, out found))
                    {
                        missing++;
                        if (firstMissing == null) firstMissing = raw;
                        continue;
                    }
                    seq.Files.Add(found.FullPath);
                }
                if (missing > 0)
                    seq.Problem = missing == 1 ? $"missing frame: {firstMissing}" : $"{missing} missing frames, first: {firstMissing}";
                else if (def.DelaysMs.Count == seq.Files.Count && def.DelaysMs.Count > 0)
                    seq.DelaysMs.AddRange(def.DelaysMs);
                else if (def.Frames.Count == 0 && !string.IsNullOrEmpty(def.Note))
                    seq.Problem = def.Note;
            }
            else
            {
                def.Frames.Clear();
                if (invalidErrors.TryGetValue(def.Name, out var rxErr))
                {
                    seq.Problem = rxErr;
                }
                else if (buckets.TryGetValue(def.Name, out var imgs))
                {
                    imgs.Sort((a, b) => NaturalCompare(a.RelPath, b.RelPath));
                    for (int f = 0; f < imgs.Count; f++)
                    {
                        seq.Files.Add(imgs[f].FullPath);
                        def.Frames.Add(imgs[f].RelPath);
                    }
                }
            }
            if (string.IsNullOrEmpty(seq.Problem) && seq.Files.Count < 2)
            {
                seq.Problem = seq.Files.Count == 0 ? "no matching PNG files" : "only 1 matching PNG file";
            }
            else if (string.IsNullOrEmpty(seq.Problem))
            {
                for (int f = 0; f < seq.Files.Count; f++)
                {
                    if (!RpgmGame.TryReadSize(seq.Files[f], out int w, out int h))
                    {
                        seq.Problem = "unreadable PNG: " + Path.GetFileName(seq.Files[f]);
                        break;
                    }
                    if (seq.Width == 0) { seq.Width = w; seq.Height = h; }
                    else if (w != seq.Width || h != seq.Height)
                    {
                        seq.Problem = $"size differs: {Path.GetFileName(seq.Files[f])} is {w}x{h}, first is {seq.Width}x{seq.Height}";
                        break;
                    }
                }
            }

            string stem = def.Name.TrimEnd('_', '-', ' ', '.');
            if (flatten)
            {
                int slash = stem.LastIndexOf('/');
                if (slash >= 0) stem = stem.Substring(slash + 1);
            }
            if (string.IsNullOrEmpty(stem)) stem = "animation";
            seq.OutputRelPath = UniqueRelPath(stem + ".webp", usedOut);
            def.Output = seq.OutputRelPath;
            result.Add(seq);
        }
        return result;
    }

    /// <summary>
    /// Scans a folder of plain .png frames into sequences. Optional customPrefixesText (newline-separated "prefix" or "SetName = prefix")
    /// is matched longest-prefix-first before falling back to groupMode (BySubfolder or ByFilenamePrefix).
    /// </summary>
    public static List<FolderSequence> ScanFolderForWebp(string rootFolder, FolderGroupMode groupMode, bool flatten,
        CancellationToken ct, string customPrefixesText = null)
    {
        var result = new List<FolderSequence>();
        if (string.IsNullOrEmpty(rootFolder) || !Directory.Exists(rootFolder)) return result;

        var customRules = ParseCustomPrefixRules(customPrefixesText);
        string fullRoot = Path.GetFullPath(rootFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(fullRoot, "*.png", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            string rel = file.Substring(fullRoot.Length + 1).Replace('\\', '/');
            if (rel.StartsWith("_animation/", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("_rpgmaker_thumbs/", StringComparison.OrdinalIgnoreCase)) continue;

            string noExt = rel.Substring(0, rel.Length - 4);
            int slash = noExt.LastIndexOf('/');
            string dir = slash >= 0 ? noExt.Substring(0, slash) : "";
            string fileStem = slash >= 0 ? noExt.Substring(slash + 1) : noExt;

            string key = MatchCustomRule(customRules, noExt, dir, fileStem);
            if (key == null)
            {
                if (groupMode == FolderGroupMode.BySubfolder)
                    key = dir.Length > 0 ? dir : Path.GetFileName(fullRoot);
                else
                    key = StripTrailingDigits(noExt);
            }
            if (!groups.TryGetValue(key, out var list))
            {
                list = new List<string>();
                groups[key] = list;
            }
            list.Add(file);
        }

        var keys = new List<string>(groups.Keys);
        keys.Sort(NaturalCompare);
        var usedOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < keys.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var key = keys[i];
            var files = groups[key];
            if (files.Count < 2) continue;
            files.Sort((a, b) => NaturalCompare(Path.GetFileName(a), Path.GetFileName(b)));

            var seq = new FolderSequence { Key = key };
            seq.Files.AddRange(files);
            for (int f = 0; f < files.Count; f++)
            {
                if (!RpgmGame.TryReadSize(files[f], out int w, out int h))
                {
                    seq.Problem = "unreadable PNG: " + Path.GetFileName(files[f]);
                    break;
                }
                if (seq.Width == 0) { seq.Width = w; seq.Height = h; }
                else if (w != seq.Width || h != seq.Height)
                {
                    seq.Problem = $"size differs: {Path.GetFileName(files[f])} is {w}x{h}, first is {seq.Width}x{seq.Height}";
                    break;
                }
            }

            string stem = key.TrimEnd('_', '-', ' ', '.');
            if (flatten)
            {
                int slash = stem.LastIndexOf('/');
                if (slash >= 0) stem = stem.Substring(slash + 1);
            }
            if (string.IsNullOrEmpty(stem)) stem = "animation";
            seq.OutputRelPath = UniqueRelPath(stem + ".webp", usedOut);
            result.Add(seq);
        }
        return result;
    }

    public static void AssembleFolderWebps(List<FolderSequence> sequences, HashSet<string> selectedKeys,
        RpgmDiskOnlyMode playMode, int ticksPerFrame, RpgmExportOptions opt, RpgmExportProgress progress, CancellationToken ct)
    {
        var jobs = new List<FolderSequence>();
        for (int i = 0; i < sequences.Count; i++)
        {
            var s = sequences[i];
            if (!s.Buildable) continue;
            if (selectedKeys != null && !selectedKeys.Contains(s.Key)) continue;
            jobs.Add(s);
        }

        progress.Total = jobs.Count;
        Directory.CreateDirectory(opt.OutputFolder);
        Directory.CreateDirectory(opt.TempRoot);
        int ticks = Math.Max(1, ticksPerFrame);
        bool loop = playMode != RpgmDiskOnlyMode.ForwardOnce;

        try
        {
            for (int i = 0; i < jobs.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var seq = jobs[i];
                progress.Current = seq.Key;
                var dest = Path.Combine(opt.OutputFolder, seq.OutputRelPath.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(dest) && !opt.Overwrite)
                {
                    progress.Skipped++;
                    progress.Done++;
                    continue;
                }

                var work = Path.Combine(opt.TempRoot, "f" + i.ToString("D5"));
                try
                {
                    Directory.CreateDirectory(work);
                    int n = seq.Files.Count;
                    // Deduplicate repeated frames (e.g. explicit ping-pong timelines) so each unique PNG is copied once
                    var uniqueIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    var cellFiles = new List<string>(n);
                    var stepCell = new int[n];
                    for (int c = 0; c < n; c++)
                    {
                        if (!uniqueIdx.TryGetValue(seq.Files[c], out int idx))
                        {
                            idx = cellFiles.Count;
                            uniqueIdx[seq.Files[c]] = idx;
                            string cf = $"c{idx:D4}.png";
                            cellFiles.Add(cf);
                            File.Copy(seq.Files[c], Path.Combine(work, cf), true);
                        }
                        stepCell[c] = idx;
                    }

                    var args = new StringBuilder(64 + n * 24);
                    args.Append("-loop ").Append(loop ? 0 : 1)
                        .Append(" -lossy -q ").Append(opt.Quality.ToString("0.##", CultureInfo.InvariantCulture))
                        .Append(" -m ").Append(opt.Method);

                    if (seq.DelaysMs.Count == n && n > 0)
                    {
                        // Explicit per-step timeline (e.g. verified from game code)
                        for (int k = 0; k < n; k++)
                            args.Append(" -d ").Append(Math.Max(1, seq.DelaysMs[k])).Append(' ').Append(cellFiles[stepCell[k]]);
                    }
                    else
                    {
                        bool usePingPong = seq.Fps > 0f ? seq.PingPong : (playMode == RpgmDiskOnlyMode.PingPongLoop);
                        var order = new List<int>(usePingPong && n > 2 ? n * 2 - 2 : n);
                        for (int c = 0; c < n; c++) order.Add(stepCell[c]);
                        if (usePingPong)
                            for (int c = n - 2; c >= 1; c--) order.Add(stepCell[c]);

                        double msPerStep = seq.Fps > 0f ? 1000.0 / seq.Fps : ticks * MsPerTick;
                        int prevEndMs = 0;
                        for (int k = 0; k < order.Count; k++)
                        {
                            int endMs = (int)Math.Round((k + 1) * msPerStep);
                            args.Append(" -d ").Append(Math.Max(1, endMs - prevEndMs)).Append(' ').Append(cellFiles[order[k]]);
                            prevEndMs = endMs;
                        }
                    }
                    args.Append(" -o out.webp");
                    if (args.Length > MaxCommandLine) throw new InvalidOperationException($"{n} steps exceed img2webp command line limit");
                    RunTool(opt.Img2Webp, args.ToString(), work, ct);

                    var produced = Path.Combine(work, "out.webp");
                    if (!File.Exists(produced)) throw new IOException("img2webp produced no file");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(produced, dest);
                    progress.Written++;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception e)
                {
                    progress.Failed++;
                    progress.AddLog($"{seq.Key}: {e.Message}");
                }
                finally
                {
                    TryDeleteDirectory(work);
                }
                progress.Done++;
            }
        }
        finally
        {
            TryDeleteDirectory(opt.TempRoot);
        }
    }

    static List<(string setName, string prefix, bool hasSlash)> ParseCustomPrefixRules(string text)
    {
        var rules = new List<(string setName, string prefix, bool hasSlash)>();
        if (string.IsNullOrWhiteSpace(text)) return rules;
        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            int eq = line.IndexOf('=');
            string setName, prefix;
            if (eq > 0)
            {
                setName = line.Substring(0, eq).Trim().Replace('\\', '/');
                prefix = line.Substring(eq + 1).Trim().Replace('\\', '/');
            }
            else
            {
                prefix = line.Replace('\\', '/');
                setName = prefix;
            }
            if (prefix.Length == 0 || setName.Length == 0) continue;
            rules.Add((setName, prefix, prefix.IndexOf('/') >= 0));
        }
        // longest prefix first so more specific prefixes win (e.g. "A14-Ani2Multiple" before "A14-Ani2")
        rules.Sort((a, b) => b.prefix.Length.CompareTo(a.prefix.Length));
        return rules;
    }

    static string MatchCustomRule(List<(string setName, string prefix, bool hasSlash)> rules, string relNoExt, string dir, string fileStem)
    {
        for (int i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            if (r.hasSlash)
            {
                if (relNoExt.StartsWith(r.prefix, StringComparison.OrdinalIgnoreCase)) return r.setName;
            }
            else
            {
                if (fileStem.StartsWith(r.prefix, StringComparison.OrdinalIgnoreCase))
                    return dir.Length > 0 ? dir + "/" + r.setName : r.setName;
            }
        }
        return null;
    }

    static string StripTrailingDigits(string s)
    {
        int i = s.Length;
        while (i > 0 && char.IsDigit(s[i - 1])) i--;
        return i > 0 && i < s.Length ? s.Substring(0, i) : s;
    }

    static int NaturalCompare(string a, string b)
    {
        int ia = 0, ib = 0;
        while (ia < a.Length && ib < b.Length)
        {
            if (char.IsDigit(a[ia]) && char.IsDigit(b[ib]))
            {
                int sa = ia, sb = ib;
                while (ia < a.Length && char.IsDigit(a[ia])) ia++;
                while (ib < b.Length && char.IsDigit(b[ib])) ib++;
                string na = a.Substring(sa, ia - sa).TrimStart('0');
                string nb = b.Substring(sb, ib - sb).TrimStart('0');
                int cmp = na.Length != nb.Length ? na.Length.CompareTo(nb.Length) : string.CompareOrdinal(na, nb);
                if (cmp != 0) return cmp;
            }
            else
            {
                char ca = char.ToUpperInvariant(a[ia++]);
                char cb = char.ToUpperInvariant(b[ib++]);
                if (ca != cb) return ca.CompareTo(cb);
            }
        }
        return a.Length.CompareTo(b.Length);
    }
}
