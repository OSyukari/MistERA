using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

/// <summary>
/// Plan_RpgMakerAnimConvert.md A7: the scan report. Fixed template AnimReport_Template.html with the data injected as JSON (same pattern as
/// ImageReport); layout and filters live in the template only.
/// </summary>
public static class RpgmAnimReport
{
    public const string TemplatePath = "Assets/Editor/RpgMakerImport/AnimReport_Template.html";
    public const string FolderTemplatePath = "Assets/Editor/RpgMakerImport/FolderReport_Template.html";
    public const string ReportName = "_rpgmaker_anim.html";
    public const string ThumbsDirName = "_rpgmaker_thumbs";
    const string DataPlaceholder = "/*__REPORT_DATA__*/null";
    const double MsPerTick = 1000.0 / 60.0;
    const int MaxThumbWidth = 480;

    /// <summary>
    /// templateFile: absolute path of the template. outputFolder: where exported .webp files live (empty = none); sequences whose file
    /// exists there get a preview link relative to the report. When cwebpPath is provided (or falls back to PNG), generates cached
    /// first-frame thumbnails in _rpgmaker_thumbs/ for non-built sequences. Throws when the template is missing or has no data slot.
    /// </summary>
    public static void Write(string reportPath, string templateFile, RpgmScanResult scan, string outputFolder,
        string cwebpPath = null, CancellationToken ct = default)
    {
        if (!File.Exists(templateFile)) throw new FileNotFoundException("Report template not found: " + templateFile);
        var template = File.ReadAllText(templateFile, Encoding.UTF8);
        if (template.IndexOf(DataPlaceholder, StringComparison.Ordinal) < 0)
            throw new InvalidOperationException($"Report template has no {DataPlaceholder} slot: {templateFile}");
        var reportDir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        Directory.CreateDirectory(reportDir);
        var thumbs = GenerateThumbnails(scan, reportDir, cwebpPath, ct);
        // "</" would end the inline <script> early
        var json = BuildJson(scan, reportDir, string.IsNullOrEmpty(outputFolder) ? null : Path.GetFullPath(outputFolder), thumbs).Replace("</", "<\\/");
        File.WriteAllText(reportPath, template.Replace(DataPlaceholder, json), new UTF8Encoding(false));
    }

    /// <summary>
    /// Writes the interactive thumbnail gallery HTML report for Mode 2 (Folder 2nd-pass scan): all PNGs in a wrapping thumbnail grid
    /// with click-to-classify WebP prefix modal, 0.25s cycling previews, and persisted savedSets from _webp_sets.json.
    /// </summary>
    public static void WriteFolderGalleryReport(string reportPath, string templateFile, string sourceFolder, string outputFolder,
        List<RpgmAnimExporter.FolderImage> images, List<RpgmAnimExporter.WebpSetDef> savedSets)
    {
        if (!File.Exists(templateFile)) throw new FileNotFoundException("Folder report template not found: " + templateFile);
        var template = File.ReadAllText(templateFile, Encoding.UTF8);
        if (template.IndexOf(DataPlaceholder, StringComparison.Ordinal) < 0)
            throw new InvalidOperationException($"Report template has no {DataPlaceholder} slot: {templateFile}");
        var reportDir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        Directory.CreateDirectory(reportDir);
        var fullOut = string.IsNullOrEmpty(outputFolder) ? null : Path.GetFullPath(outputFolder);

        var sw = new StringWriter(new StringBuilder(1 << 16));
        using (var w = new JsonTextWriter(sw) { Formatting = Formatting.None })
        {
            w.WriteStartObject();
            Prop(w, "generated", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            Prop(w, "sourceFolder", sourceFolder);
            Prop(w, "outputFolder", outputFolder ?? "");

            w.WritePropertyName("images");
            w.WriteStartArray();
            if (images != null)
            {
                for (int i = 0; i < images.Count; i++)
                {
                    var img = images[i];
                    w.WriteStartObject();
                    Prop(w, "rel", img.RelPath);
                    Prop(w, "url", RelativeUrl(reportDir, img.FullPath));
                    Prop(w, "dir", img.Dir);
                    Prop(w, "name", img.Name);
                    w.WriteEndObject();
                }
            }
            w.WriteEndArray();

            w.WritePropertyName("savedSets");
            w.WriteStartArray();
            if (savedSets != null)
            {
                for (int i = 0; i < savedSets.Count; i++)
                {
                    var s = savedSets[i];
                    var preview = PreviewUrlForRelPath(s.Output, reportDir, fullOut);
                    w.WriteStartObject();
                    Prop(w, "name", s.Name);
                    Prop(w, "prefix", s.Prefix);
                    w.WritePropertyName("pingPong"); w.WriteValue(s.PingPong);
                    w.WritePropertyName("fps"); w.WriteValue(Math.Round(s.Fps > 0f ? s.Fps : 4f, 2));
                    if (s.HasExplicitTimeline)
                    {
                        Strings(w, "frames", s.Frames);
                        w.WritePropertyName("delaysMs");
                        w.WriteStartArray();
                        for (int d = 0; d < s.DelaysMs.Count; d++) w.WriteValue(s.DelaysMs[d]);
                        w.WriteEndArray();
                    }
                    Prop(w, "source", s.Source ?? "");
                    Prop(w, "note", s.Note ?? "");
                    Prop(w, "output", s.Output ?? "");
                    Prop(w, "preview", preview);
                    w.WritePropertyName("built"); w.WriteValue(!string.IsNullOrEmpty(preview));
                    w.WriteEndObject();
                }
            }
            w.WriteEndArray();

            w.WriteEndObject();
        }

        var json = sw.ToString().Replace("</", "<\\/");
        File.WriteAllText(reportPath, template.Replace(DataPlaceholder, json), new UTF8Encoding(false));
    }

    static string RelativeUrl(string fromDir, string targetFile)
    {
        var relative = Path.GetRelativePath(fromDir, targetFile).Replace('\\', '/');
        var parts = relative.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] != ".." && parts[i] != ".") parts[i] = Uri.EscapeDataString(parts[i]);
        }
        return string.Join("/", parts);
    }

    /// <summary>
    /// Writes the HTML report for Mode 2 (Folder 2nd-pass scan) using the same template: each identified image set gets a 1st-frame
    /// thumbnail, hover-to-play preview when built, and its full list of member image files in the expandable detail row.
    /// </summary>
    public static void WriteFolderReport(string reportPath, string templateFile, string sourceFolder,
        RpgmAnimExporter.FolderGroupMode groupMode, RpgmDiskOnlyMode playMode, int ticksPerFrame,
        List<RpgmAnimExporter.FolderSequence> sequences, string outputFolder, string cwebpPath = null, CancellationToken ct = default)
    {
        if (!File.Exists(templateFile)) throw new FileNotFoundException("Report template not found: " + templateFile);
        var template = File.ReadAllText(templateFile, Encoding.UTF8);
        if (template.IndexOf(DataPlaceholder, StringComparison.Ordinal) < 0)
            throw new InvalidOperationException($"Report template has no {DataPlaceholder} slot: {templateFile}");
        var reportDir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        Directory.CreateDirectory(reportDir);
        var thumbs = GenerateFolderThumbnails(sequences, reportDir, cwebpPath, ct);
        var fullOut = string.IsNullOrEmpty(outputFolder) ? null : Path.GetFullPath(outputFolder);
        var json = BuildFolderJson(sourceFolder, groupMode, playMode, Math.Max(1, ticksPerFrame), sequences, reportDir, fullOut, thumbs)
            .Replace("</", "<\\/");
        File.WriteAllText(reportPath, template.Replace(DataPlaceholder, json), new UTF8Encoding(false));
    }

    static Dictionary<string, string> GenerateFolderThumbnails(List<RpgmAnimExporter.FolderSequence> sequences,
        string reportDir, string cwebpPath, CancellationToken ct)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (sequences == null || sequences.Count == 0) return result;

        bool useCwebp = !string.IsNullOrEmpty(cwebpPath) && File.Exists(cwebpPath);
        string thumbsDir = Path.Combine(reportDir, ThumbsDirName);
        var pending = new List<(string key, string sourceFile, string destPath, string relUrl)>();

        for (int i = 0; i < sequences.Count; i++)
        {
            var seq = sequences[i];
            if (seq.Files.Count == 0) continue;
            string src = seq.Files[0];
            string hash = ShortHash(src);
            string fileName = hash + (useCwebp ? ".webp" : ".png");
            string destPath = Path.Combine(thumbsDir, fileName);
            string relUrl = ThumbsDirName + "/" + fileName;
            if (File.Exists(destPath)) result[seq.Key] = relUrl;
            else pending.Add((seq.Key, src, destPath, relUrl));
        }

        if (pending.Count == 0) return result;
        Directory.CreateDirectory(thumbsDir);

        var written = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var parallelOpts = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount), CancellationToken = ct };
        Parallel.ForEach(pending, parallelOpts, job =>
        {
            try
            {
                if (!useCwebp)
                {
                    File.Copy(job.sourceFile, job.destPath, true);
                    written[job.key] = job.relUrl;
                    return;
                }
                var args = new StringBuilder("-quiet -q 75 -m 0");
                if (RpgmGame.TryReadSize(job.sourceFile, out int w, out _) && w > MaxThumbWidth)
                    args.Append($" -resize {MaxThumbWidth} 0");
                args.Append($" \"{job.sourceFile}\" -o \"{job.destPath}\"");
                if (RunCwebp(cwebpPath, args.ToString()) && File.Exists(job.destPath))
                    written[job.key] = job.relUrl;
            }
            catch (Exception) { }
        });

        foreach (var kv in written) result[kv.Key] = kv.Value;
        return result;
    }

    static string BuildFolderJson(string sourceFolder, RpgmAnimExporter.FolderGroupMode groupMode, RpgmDiskOnlyMode playMode,
        int ticks, List<RpgmAnimExporter.FolderSequence> sequences, string reportDir, string outputFolder, Dictionary<string, string> thumbs)
    {
        string fullSrc = string.IsNullOrEmpty(sourceFolder) ? "" : Path.GetFullPath(sourceFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        int totalFiles = 0, buildable = 0, notBuildable = 0;
        for (int i = 0; i < sequences.Count; i++)
        {
            totalFiles += sequences[i].Files.Count;
            if (sequences[i].Buildable) buildable++; else notBuildable++;
        }
        bool isPingPong = playMode == RpgmDiskOnlyMode.PingPongLoop;
        bool isLoop = playMode != RpgmDiskOnlyMode.ForwardOnce;

        var sw = new StringWriter(new StringBuilder(1 << 16));
        using (var w = new JsonTextWriter(sw) { Formatting = Formatting.None })
        {
            w.WriteStartObject();
            Prop(w, "generated", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));

            w.WritePropertyName("game");
            w.WriteStartObject();
            Prop(w, "folder", sourceFolder);
            Prop(w, "root", sourceFolder);
            Prop(w, "engine", $"Folder scan ({groupMode})");
            Prop(w, "error", "");
            Prop(w, "keySource", "plain PNG");
            Count(w, "pictures", totalFiles);
            Count(w, "loopImages", 0);
            Count(w, "encrypted", 0);
            Prop(w, "plugin", "");
            w.WritePropertyName("returnToFirstCell"); w.WriteValue(false);
            Prop(w, "loopPlugin", "");
            Count(w, "loopEntries", 0);
            w.WriteEndObject();

            w.WritePropertyName("counts");
            w.WriteStartObject();
            Count(w, "lists", sequences.Count);
            Count(w, "paUses", 0);
            Count(w, "flipbookUses", 0);
            Count(w, "loopUses", 0);
            Count(w, "loopDefs", 0);
            Count(w, "mpsUses", 0);
            Count(w, "mpsDefs", 0);
            Count(w, "initOverwritten", 0);
            Count(w, "diskSkipped", 0);
            Count(w, "buildable", buildable);
            Count(w, "notBuildable", notBuildable);
            Count(w, "pingpong", isPingPong ? buildable : 0);
            Count(w, "forwardLoop", (!isPingPong && isLoop) ? buildable : 0);
            Count(w, "once", !isLoop ? buildable : 0);
            Count(w, "diskOnly", 0);
            Count(w, "multiMode", 0);
            Count(w, "pingpongBuildable", isPingPong ? buildable : 0);
            w.WriteEndObject();

            w.WritePropertyName("sequences");
            w.WriteStartArray();
            for (int i = 0; i < sequences.Count; i++)
            {
                var seq = sequences[i];
                int n = seq.Files.Count;
                int steps = isPingPong && n > 2 ? n * 2 - 2 : n;
                var relFiles = new List<string>(n);
                for (int f = 0; f < n; f++)
                {
                    var fp = seq.Files[f];
                    relFiles.Add(fullSrc.Length > 0 && fp.StartsWith(fullSrc, StringComparison.OrdinalIgnoreCase) && fp.Length > fullSrc.Length + 1
                        ? fp.Substring(fullSrc.Length + 1).Replace('\\', '/')
                        : Path.GetFileName(fp));
                }

                w.WriteStartObject();
                Prop(w, "key", seq.Key);
                Prop(w, "output", seq.OutputRelPath);
                Prop(w, "preview", PreviewUrlForRelPath(seq.OutputRelPath, reportDir, outputFolder));
                Prop(w, "thumb", thumbs != null && thumbs.TryGetValue(seq.Key, out var t) ? t : "");
                Prop(w, "size", seq.Width > 0 ? $"{seq.Width}x{seq.Height}" : "");
                w.WritePropertyName("diskOnly"); w.WriteValue(false);
                w.WritePropertyName("buildable"); w.WriteValue(seq.Buildable);
                Strings(w, "problems", string.IsNullOrEmpty(seq.Problem) ? new List<string>() : new List<string> { seq.Problem });
                Prop(w, "status", "");

                w.WritePropertyName("modes");
                w.WriteStartArray();
                w.WriteStartObject();
                Count(w, "count", n);
                Prop(w, "source", groupMode.ToString());
                w.WritePropertyName("loop"); w.WriteValue(isLoop);
                w.WritePropertyName("pingpong"); w.WriteValue(isPingPong && n > 2);
                Prop(w, "strip", "");
                Count(w, "cells", n);
                Count(w, "steps", steps);
                Prop(w, "ticks", ticks.ToString());
                Count(w, "ms", (int)Math.Round(steps * ticks * MsPerTick));
                Count(w, "fade", 0);
                Prop(w, "order", n <= 12 ? $"0..{n - 1}" : $"0..{n - 1} ({n} frames)");
                Strings(w, "locations", relFiles);
                w.WritePropertyName("isDefault"); w.WriteValue(true);
                w.WritePropertyName("isPingPong"); w.WriteValue(isPingPong && n > 2);
                w.WriteEndObject();
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();

            Strings(w, "unresolved", new List<string>());
            Strings(w, "runtimeNames", new List<string>());
            Strings(w, "notes", new List<string>());
            w.WriteEndObject();
        }
        return sw.ToString();
    }

    static string PreviewUrlForRelPath(string outputRelPath, string reportDir, string outputFolder)
    {
        if (outputFolder == null || string.IsNullOrEmpty(outputRelPath)) return "";
        var file = Path.Combine(outputFolder, outputRelPath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(file)) return "";
        var relative = Path.GetRelativePath(reportDir, file).Replace('\\', '/');
        var parts = relative.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] != ".." && parts[i] != ".") parts[i] = Uri.EscapeDataString(parts[i]);
        }
        return string.Join("/", parts);
    }

    static Dictionary<string, string> GenerateThumbnails(RpgmScanResult scan, string reportDir, string cwebpPath, CancellationToken ct)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var game = scan?.Game;
        if (game == null || !game.IsValid || scan.Sequences.Count == 0) return result;

        bool useCwebp = !string.IsNullOrEmpty(cwebpPath) && File.Exists(cwebpPath);
        string thumbsDir = Path.Combine(reportDir, ThumbsDirName);
        var pending = new List<(string key, string sourceFile, RpgmUse use, int firstCell, string destPath, string relUrl)>();

        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            var use = seq.Default?.Sample;
            if (use == null || use.Cells.Count == 0) continue;
            int firstCell = use.Order.Count > 0 ? use.Order[0] : 0;
            string cellName = use.IsStrip ? use.Cells[0] : (firstCell < use.Cells.Count ? use.Cells[firstCell] : use.Cells[0]);
            if (!game.Pictures.TryGetValue(cellName, out var sourceFile)) continue;

            string spec = use.IsStrip ? $"{sourceFile}|S{use.StripCells}{(use.StripVertical ? 'V' : 'H')}:{firstCell}" : sourceFile;
            string hash = ShortHash(spec);
            string fileName = hash + (useCwebp ? ".webp" : ".png");
            string destPath = Path.Combine(thumbsDir, fileName);
            string relUrl = ThumbsDirName + "/" + fileName;

            if (File.Exists(destPath))
            {
                result[seq.Key] = relUrl;
            }
            else
            {
                pending.Add((seq.Key, sourceFile, use, firstCell, destPath, relUrl));
            }
        }

        if (pending.Count == 0) return result;
        Directory.CreateDirectory(thumbsDir);

        var written = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var parallelOpts = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount), CancellationToken = ct };
        Parallel.ForEach(pending, parallelOpts, job =>
        {
            try
            {
                byte[] png = game.ReadPng(job.sourceFile);
                if (!useCwebp)
                {
                    File.WriteAllBytes(job.destPath, png);
                    written[job.key] = job.relUrl;
                    return;
                }

                string tmpPng = job.destPath + ".tmp.png";
                try
                {
                    File.WriteAllBytes(tmpPng, png);
                    var args = new StringBuilder("-quiet -q 75 -m 0");
                    int cellW = 0;
                    if (game.TryReadImageSize(job.sourceFile, out int w, out int h))
                    {
                        if (job.use.IsStrip && job.use.StripCells > 0)
                        {
                            cellW = job.use.StripVertical ? w : w / job.use.StripCells;
                            int cellH = job.use.StripVertical ? h / job.use.StripCells : h;
                            if (cellW > 0 && cellH > 0)
                            {
                                int x = job.use.StripVertical ? 0 : job.firstCell * cellW;
                                int y = job.use.StripVertical ? job.firstCell * cellH : 0;
                                args.Append($" -crop {x} {y} {cellW} {cellH}");
                            }
                        }
                        else
                        {
                            cellW = w;
                        }
                    }
                    if (cellW > MaxThumbWidth) args.Append($" -resize {MaxThumbWidth} 0");
                    args.Append($" \"{tmpPng}\" -o \"{job.destPath}\"");
                    if (RunCwebp(cwebpPath, args.ToString()) && File.Exists(job.destPath))
                        written[job.key] = job.relUrl;
                }
                finally
                {
                    try { if (File.Exists(tmpPng)) File.Delete(tmpPng); } catch (Exception) { }
                }
            }
            catch (Exception) { /* thumbnail is best-effort; skip bad files */ }
        });

        foreach (var kv in written) result[kv.Key] = kv.Value;
        return result;
    }

    static bool RunCwebp(string exe, string arguments)
    {
        var psi = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (var p = Process.Start(psi))
        {
            if (p == null) return false;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode == 0;
        }
    }

    static string ShortHash(string text)
    {
        using (var sha = SHA256.Create())
        {
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
            var sb = new StringBuilder(16);
            for (int i = 0; i < 8; i++) sb.Append(bytes[i].ToString("x2"));
            return sb.ToString();
        }
    }

    /// <summary>
    /// window.REPORT shape: { generated, game: { folder, root, engine, error, keySource, pictures, loopImages, encrypted, plugin,
    ///   returnToFirstCell, loopPlugin, loopEntries },
    ///   counts: {...}, sequences: [{ key, output, preview (URL relative to the report when the .webp exists, else ""), thumb (first-frame
    ///   still thumbnail URL relative to the report, or ""), size, diskOnly,
    ///   buildable, problems, status,
    ///   modes: [{ count, source, loop, pingpong, strip, cells, steps, ticks, ms, fade, order, locations, isDefault, isPingPong }] }],
    ///   unresolved, runtimeNames, notes }
    /// </summary>
    static string BuildJson(RpgmScanResult scan, string reportDir, string outputFolder, Dictionary<string, string> thumbs)
    {
        var game = scan.Game;
        var sw = new StringWriter(new StringBuilder(1 << 18));
        using (var w = new JsonTextWriter(sw) { Formatting = Formatting.None })
        {
            w.WriteStartObject();
            w.WritePropertyName("generated"); w.WriteValue(scan.Scanned.ToString("yyyy-MM-dd HH:mm"));

            w.WritePropertyName("game");
            w.WriteStartObject();
            Prop(w, "folder", game.InputFolder);
            Prop(w, "root", game.Root);
            Prop(w, "engine", game.EngineLabel);
            Prop(w, "error", game.Error);
            Prop(w, "keySource", game.KeySource);
            w.WritePropertyName("pictures"); w.WriteValue(game.Pictures.Count - game.LoopAnimationImageCount);
            w.WritePropertyName("loopImages"); w.WriteValue(game.LoopAnimationImageCount);
            w.WritePropertyName("encrypted"); w.WriteValue(game.EncryptedPictureCount);
            Prop(w, "plugin", game.PictureAnimationPlugin);
            w.WritePropertyName("returnToFirstCell"); w.WriteValue(game.ReturnToFirstCell);
            Prop(w, "loopPlugin", game.LoopAnimationPlugin);
            w.WritePropertyName("loopEntries"); w.WriteValue(game.LoopAnimations.Count);
            w.WriteEndObject();

            w.WritePropertyName("counts");
            w.WriteStartObject();
            Count(w, "lists", scan.ListsScanned);
            Count(w, "paUses", scan.PictureAnimationUses);
            Count(w, "flipbookUses", scan.FlipbookUses);
            Count(w, "loopUses", scan.LoopAnimationUses);
            Count(w, "loopDefs", scan.LoopAnimationDefsUsed);
            Count(w, "mpsUses", scan.MenuPictureSpriteUses);
            Count(w, "mpsDefs", scan.MenuPictureSpriteDefsUsed);
            Count(w, "initOverwritten", scan.InitOverwritten);
            Count(w, "diskSkipped", scan.DiskGroupsSkipped);
            Count(w, "buildable", scan.Buildable);
            Count(w, "notBuildable", scan.NotBuildable);
            Count(w, "pingpong", scan.DefaultPingPong);
            Count(w, "forwardLoop", scan.DefaultForwardLoop);
            Count(w, "once", scan.DefaultOnce);
            Count(w, "diskOnly", scan.DiskOnly);
            Count(w, "multiMode", scan.MultiMode);
            Count(w, "pingpongBuildable", scan.PingPongBuildable);
            w.WriteEndObject();

            w.WritePropertyName("sequences");
            w.WriteStartArray();
            for (int i = 0; i < scan.Sequences.Count; i++) WriteSequence(w, scan.Sequences[i], reportDir, outputFolder, thumbs);
            w.WriteEndArray();

            Strings(w, "unresolved", scan.Unresolved);
            Strings(w, "runtimeNames", scan.RuntimeNames);
            Strings(w, "notes", scan.Notes);
            w.WriteEndObject();
        }
        return sw.ToString();
    }

    static void WriteSequence(JsonTextWriter w, RpgmSequence seq, string reportDir, string outputFolder, Dictionary<string, string> thumbs)
    {
        w.WriteStartObject();
        Prop(w, "key", seq.Key);
        Prop(w, "output", seq.OutputRelPath);
        Prop(w, "preview", PreviewUrl(seq, reportDir, outputFolder));
        Prop(w, "thumb", thumbs != null && thumbs.TryGetValue(seq.Key, out var t) ? t : "");
        Prop(w, "size", seq.Width > 0 ? $"{seq.Width}x{seq.Height}" : "");
        w.WritePropertyName("diskOnly"); w.WriteValue(seq.DiskOnly);
        w.WritePropertyName("buildable"); w.WriteValue(seq.Buildable);
        Strings(w, "problems", seq.Problems);
        Prop(w, "status", seq.Status);

        w.WritePropertyName("modes");
        w.WriteStartArray();
        for (int i = 0; i < seq.Modes.Count; i++)
        {
            var mode = seq.Modes[i];
            var use = mode.Sample;
            w.WriteStartObject();
            w.WritePropertyName("count"); w.WriteValue(mode.Count);
            Prop(w, "source", use.Source.ToString());
            w.WritePropertyName("loop"); w.WriteValue(use.Loop);
            w.WritePropertyName("pingpong"); w.WriteValue(use.PingPong);
            Prop(w, "strip", use.IsStrip ? (use.StripVertical ? "vertical" : "horizontal") : "");
            w.WritePropertyName("cells"); w.WriteValue(use.CellCount);
            w.WritePropertyName("steps"); w.WriteValue(use.Order.Count);
            Prop(w, "ticks", TicksSummary(use.Ticks));
            w.WritePropertyName("ms"); w.WriteValue((int)Math.Round(use.TotalTicks * MsPerTick));
            w.WritePropertyName("fade"); w.WriteValue(use.Fade);
            Prop(w, "order", OrderSummary(use.Order));
            Strings(w, "locations", mode.Locations);
            w.WritePropertyName("isDefault"); w.WriteValue(mode == seq.Default);
            w.WritePropertyName("isPingPong"); w.WriteValue(mode == seq.PingPong);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>The exported .webp as a URL relative to the report (each segment escaped); "" when it has not been built.</summary>
    static string PreviewUrl(RpgmSequence seq, string reportDir, string outputFolder)
    {
        if (outputFolder == null || string.IsNullOrEmpty(seq.OutputRelPath)) return "";
        var file = Path.Combine(outputFolder, seq.OutputRelPath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(file)) return "";
        var relative = Path.GetRelativePath(reportDir, file).Replace('\\', '/');
        var parts = relative.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] != ".." && parts[i] != ".") parts[i] = Uri.EscapeDataString(parts[i]);
        }
        return string.Join("/", parts);
    }

    static string TicksSummary(List<int> ticks)
    {
        if (ticks.Count == 0) return "";
        int min = ticks[0], max = ticks[0];
        for (int i = 1; i < ticks.Count; i++)
        {
            if (ticks[i] < min) min = ticks[i];
            if (ticks[i] > max) max = ticks[i];
        }
        return min == max ? min.ToString() : $"{min}-{max}";
    }

    static string OrderSummary(List<int> order)
    {
        var sb = new StringBuilder(order.Count * 3);
        for (int i = 0; i < order.Count; i++)
        {
            if (i > 0) sb.Append(',');
            if (sb.Length > 160) { sb.Append('…'); break; }
            sb.Append(order[i]);
        }
        return sb.ToString();
    }

    static void Prop(JsonTextWriter w, string name, string value)
    {
        w.WritePropertyName(name);
        w.WriteValue(value ?? "");
    }

    static void Count(JsonTextWriter w, string name, int value)
    {
        w.WritePropertyName(name);
        w.WriteValue(value);
    }

    static void Strings(JsonTextWriter w, string name, List<string> values)
    {
        w.WritePropertyName(name);
        w.WriteStartArray();
        for (int i = 0; i < values.Count; i++) w.WriteValue(values[i]);
        w.WriteEndArray();
    }
}
