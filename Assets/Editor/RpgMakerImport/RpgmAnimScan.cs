using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;

public enum RpgmUseSource { PictureAnimation, Flipbook, DiskOnly, LoopAnimation, MenuPictureSprite, Still }

/// <summary>One way a frame sequence is played, from one event command (or the disk-only default).</summary>
public class RpgmUse
{
    public RpgmUseSource Source;
    public string Location = "";
    /// <summary>Picture names per cell index; a strip has one entry that is sliced into StripCells.</summary>
    public readonly List<string> Cells = new List<string>();
    public int StripCells;
    public bool StripVertical;
    /// <summary>Cell indices in play order (one entry per shown step).</summary>
    public readonly List<int> Order = new List<int>();
    /// <summary>Frames at 60 fps per step, parallel to Order.</summary>
    public readonly List<int> Ticks = new List<int>();
    public bool Loop;
    public bool PingPong;
    /// <summary>PictureAnimation crossfade frames between cells; not reproduced.</summary>
    public int Fade;

    public bool IsStrip => StripCells > 0;
    public int CellCount => IsStrip ? StripCells : Cells.Count;

    public string Signature()
    {
        var sb = new StringBuilder(64 + Order.Count * 6);
        if (IsStrip) sb.Append('S').Append(StripCells).Append(StripVertical ? 'v' : 'h');
        else sb.Append('N').Append(Cells.Count);
        sb.Append('|');
        for (int i = 0; i < Order.Count; i++) sb.Append(Order[i]).Append(',');
        sb.Append('|');
        for (int i = 0; i < Ticks.Count; i++) sb.Append(Ticks[i]).Append(',');
        sb.Append('|').Append(Loop ? 'L' : 'O');
        return sb.ToString();
    }

    public int TotalTicks
    {
        get
        {
            int total = 0;
            for (int i = 0; i < Ticks.Count; i++) total += Ticks[i];
            return total;
        }
    }
}

/// <summary>Identical uses grouped together.</summary>
public class RpgmMode
{
    public string Signature;
    public RpgmUse Sample;
    public int Count;
    public readonly List<string> Locations = new List<string>();
}

/// <summary>A frame sequence (picture name minus trailing digits, or a strip image) and every way the game plays it.</summary>
public class RpgmSequence
{
    public string Key;
    public readonly List<RpgmMode> Modes = new List<RpgmMode>();
    /// <summary>Most-used mode; exported by "Extract all".</summary>
    public RpgmMode Default;
    /// <summary>Most-used ping-pong mode or null; exported by "Ping-pong only".</summary>
    public RpgmMode PingPong;
    public bool DiskOnly;
    /// <summary>Output file relative to the output folder ('/' separated, .webp).</summary>
    public string OutputRelPath;
    public int Width, Height;
    public readonly List<string> Problems = new List<string>();
    /// <summary>Last export result for the report ("", "written", "skipped (exists)", "failed: ...").</summary>
    public string Status = "";

    public bool Buildable => Problems.Count == 0;
}

public class RpgmScanResult
{
    public RpgmGame Game;
    public DateTime Scanned;
    public readonly List<RpgmSequence> Sequences = new List<RpgmSequence>();
    public readonly List<string> Unresolved = new List<string>();
    public readonly List<string> RuntimeNames = new List<string>();
    public readonly List<string> Notes = new List<string>();
    public int ListsScanned;
    public int PictureAnimationUses;
    public int FlipbookUses;
    /// <summary>LL_LoopAnimation playAnimation commands whose id is defined (plus title screen slots).</summary>
    public int LoopAnimationUses;
    /// <summary>LL_LoopAnimation definitions that became (a mode of) a sequence.</summary>
    public int LoopAnimationDefsUsed;
    /// <summary>VX Ace pa_show references whose MenuPictureSprite P[id] is defined.</summary>
    public int MenuPictureSpriteUses;
    /// <summary>VX Ace MenuPictureSprite animation layers that became (a mode of) a sequence.</summary>
    public int MenuPictureSpriteDefsUsed;
    public int InitOverwritten;
    public int DiskGroupsSkipped;

    public int Buildable, NotBuildable, DefaultPingPong, DefaultForwardLoop, DefaultOnce, DiskOnly, MultiMode, PingPongBuildable;
}

/// <summary>
/// Plan_RpgMakerAnimConvert.md A3-A4: walks the event lists the engine loads (CommonEvents.json, Map###.json, Troops.json) for
/// PictureAnimation commands and hand-made Show Picture flipbooks, adds numbered picture groups no event references, then picks the
/// default / ping-pong mode per sequence and checks its frames. Touches no Unity API.
/// </summary>
public static class RpgmAnimScanner
{
    const int MaxListedIssues = 2000;
    const int MaxLocationsPerMode = 20;

    static readonly Regex MapFileName = new Regex(@"^Map\d+$", RegexOptions.CultureInvariant);
    static readonly Regex TrailingDigits = new Regex(@"^(.*?)(\d{1,6})$", RegexOptions.CultureInvariant);
    static readonly Regex Assignment = new Regex(@"^\s*(?:var\s+|let\s+|const\s+)?([A-Za-z_$][\w$]*)\s*=(?!=)\s*(.+?)\s*$", RegexOptions.CultureInvariant);
    static readonly Regex ShowPictureCall = new Regex(@"showPicture\(\s*([^,]+?)\s*,\s*([^,]+?)\s*,", RegexOptions.CultureInvariant);
    static readonly Regex QuotedString = new Regex(@"^([""'])(.*)\1$", RegexOptions.CultureInvariant);

    struct EventList
    {
        public string Location;
        public JArray List;
        /// <summary>Parallel common event / page: the whole list repeats.</summary>
        public bool Parallel;
    }

    class PaInit
    {
        public int Cells, Ticks, Fade;
        public string Direction;
    }

    class Context
    {
        public RpgmGame Game;
        public RpgmScanResult Result;
        public readonly Dictionary<string, RpgmSequence> Sequences = new Dictionary<string, RpgmSequence>(StringComparer.OrdinalIgnoreCase);
        /// <summary>LL_LoopAnimation playAnimation references per animation id (ids are case-sensitive in the plugin).</summary>
        public readonly Dictionary<string, (int count, List<string> locations)> LoopRefs = new Dictionary<string, (int, List<string>)>(StringComparer.Ordinal);
        /// <summary>Images explicitly defined as 1-frame stills (e.g. LL_LoopAnimation single-image entries); excluded from DiskOnly grouping.</summary>
        public readonly HashSet<string> KnownStills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void Add(string key, RpgmUse use) => Add(key, use, 1, null);

        /// <summary>count may be 0 (a definition nothing plays); locations replace use.Location when given.</summary>
        public void Add(string key, RpgmUse use, int count, List<string> locations)
        {
            if (!Sequences.TryGetValue(key, out var seq))
            {
                seq = new RpgmSequence { Key = key, DiskOnly = use.Source == RpgmUseSource.DiskOnly || use.Source == RpgmUseSource.Still };
                Sequences[key] = seq;
            }
            string sig = use.Signature();
            RpgmMode mode = null;
            for (int i = 0; i < seq.Modes.Count; i++)
            {
                if (seq.Modes[i].Signature == sig) { mode = seq.Modes[i]; break; }
            }
            if (mode == null)
            {
                mode = new RpgmMode { Signature = sig, Sample = use };
                seq.Modes.Add(mode);
            }
            mode.Count += count;
            if (locations == null) locations = new List<string> { use.Location };
            foreach (var location in locations)
            {
                if (mode.Locations.Count < MaxLocationsPerMode && !mode.Locations.Contains(location)) mode.Locations.Add(location);
            }
        }

        public void Issue(List<string> list, string text)
        {
            if (list.Count < MaxListedIssues) list.Add(text);
        }
    }

    public static RpgmScanResult Scan(RpgmGame game, RpgmDiskOnlyMode diskMode, int diskTicks, CancellationToken ct, bool includeStills = false)
    {
        var result = new RpgmScanResult { Game = game, Scanned = DateTime.Now };
        if (!game.IsValid) return result;
        var ctx = new Context { Game = game, Result = result };

        if (game.Engine == RpgmEngine.VXAce)
        {
            ScanVxAceMenuPictureSprites(ctx, ct);
        }
        else
        {
            foreach (var ev in EventLists(game.DataFolder, result))
            {
                ct.ThrowIfCancellationRequested();
                result.ListsScanned++;
                ScanPictureAnimation(ev, ctx);
                ScanFlipbooks(ev, ctx);
                if (game.LoopAnimationPlugin != null) ScanLoopAnimationRefs(ev, ctx);
            }
            if (game.LoopAnimationPlugin != null) AddLoopAnimations(ctx);
        }

        AddDiskOnly(ctx, diskMode, Math.Max(1, diskTicks));
        if (includeStills) AddStandaloneStills(ctx, ct);
        ct.ThrowIfCancellationRequested();
        Finish(ctx);
        return result;
    }

    // ------------------------------------------------------------------ event lists

    static JToken LoadJson(string path, RpgmScanResult result)
    {
        try { return JToken.Parse(File.ReadAllText(path, Encoding.UTF8)); }
        catch (Exception e)
        {
            result.Notes.Add($"{Path.GetFileName(path)}: not readable ({e.Message})");
            return null;
        }
    }

    static IEnumerable<EventList> EventLists(string dataFolder, RpgmScanResult result)
    {
        var commonPath = Path.Combine(dataFolder, "CommonEvents.json");
        if (File.Exists(commonPath) && LoadJson(commonPath, result) is JArray commons)
        {
            foreach (var t in commons)
            {
                if (!(t is JObject e) || !(e["list"] is JArray list)) continue;
                yield return new EventList
                {
                    Location = $"CommonEvents #{(int?)e["id"]} {(string)e["name"]}",
                    List = list,
                    Parallel = (int?)e["trigger"] == 2
                };
            }
        }

        var maps = Directory.GetFiles(dataFolder, "Map*.json");
        Array.Sort(maps, StringComparer.OrdinalIgnoreCase);
        foreach (var path in maps)
        {
            var fileName = Path.GetFileNameWithoutExtension(path);
            if (!MapFileName.IsMatch(fileName)) continue; // MapInfos, leftover copies like Map313_2
            if (!(LoadJson(path, result) is JObject map) || !(map["events"] is JArray events)) continue;
            foreach (var t in events)
            {
                if (!(t is JObject ev) || !(ev["pages"] is JArray pages)) continue;
                for (int p = 0; p < pages.Count; p++)
                {
                    if (!(pages[p] is JObject page) || !(page["list"] is JArray list)) continue;
                    yield return new EventList
                    {
                        Location = $"{fileName} ev{(int?)ev["id"]} {(string)ev["name"]} p{p + 1}",
                        List = list,
                        Parallel = (int?)page["trigger"] == 4
                    };
                }
            }
        }

        var troopsPath = Path.Combine(dataFolder, "Troops.json");
        if (File.Exists(troopsPath) && LoadJson(troopsPath, result) is JArray troops)
        {
            foreach (var t in troops)
            {
                if (!(t is JObject troop) || !(troop["pages"] is JArray pages)) continue;
                for (int p = 0; p < pages.Count; p++)
                {
                    if (!(pages[p] is JObject page) || !(page["list"] is JArray list)) continue;
                    yield return new EventList { Location = $"Troops #{(int?)troop["id"]} {(string)troop["name"]} p{p + 1}", List = list };
                }
            }
        }
    }

    static int Code(JToken cmd) => (int?)cmd?["code"] ?? -1;

    // ------------------------------------------------------------------ PictureAnimation (A3a)

    static void ScanPictureAnimation(EventList ev, Context ctx)
    {
        PaInit pending = null;
        var pics = new Dictionary<int, (string name, PaInit init)>();
        var vars = new Dictionary<string, string>(StringComparer.Ordinal);
        var dynamicVars = new Dictionary<string, string>(StringComparer.Ordinal);
        var list = ev.List;

        for (int i = 0; i < list.Count; i++)
        {
            var cmd = list[i];
            int code = Code(cmd);
            var prm = cmd?["parameters"] as JArray;
            switch (code)
            {
                case 356: // MV plugin command (text)
                {
                    var text = prm != null && prm.Count > 0 ? (string)prm[0] : null;
                    if (string.IsNullOrEmpty(text)) break;
                    var tokens = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length == 0) break;
                    switch (tokens[0].ToUpperInvariant())
                    {
                        case "PA_INIT":
                        case "ピクチャのアニメーション準備":
                            pending = ParseInit(Arg(tokens, 1), Arg(tokens, 2), Arg(tokens, 3), Arg(tokens, 4), pending, ev, text, ctx);
                            break;
                        case "PA_START":
                        case "ピクチャのアニメーション開始":
                            Start(Arg(tokens, 1), Arg(tokens, 2), Arg(tokens, 3), false, pics, ev, text, ctx);
                            break;
                        case "PA_START_LOOP":
                        case "ピクチャのループアニメーション開始":
                            Start(Arg(tokens, 1), Arg(tokens, 2), Arg(tokens, 3), true, pics, ev, text, ctx);
                            break;
                    }
                    break;
                }
                case 357: // MZ plugin command
                {
                    if (prm == null || prm.Count < 4 || !RpgmGame.IsPictureAnimationPlugin((string)prm[0])) break;
                    var command = ((string)prm[1] ?? "").ToUpperInvariant();
                    var args = prm[3] as JObject;
                    var text = $"{(string)prm[0]} {command} {args?.ToString(Newtonsoft.Json.Formatting.None)}";
                    if (command == "INIT")
                    {
                        pending = ParseInit((string)args?["cellNumber"], (string)args?["frameNumber"], (string)args?["direction"], (string)args?["fade"],
                            pending, ev, text, ctx);
                    }
                    else if (command == "START" || command == "START_LOOP")
                    {
                        bool loop = command == "START_LOOP" || string.Equals((string)args?["loop"], "true", StringComparison.OrdinalIgnoreCase);
                        Start((string)args?["pictureNumber"], (string)args?["animationType"], (string)args?["customPattern"], loop, pics, ev, text, ctx);
                    }
                    break;
                }
                case 231: // Show Picture: consumes the pending PA_INIT whatever the picture
                {
                    if (prm == null || prm.Count < 2) break;
                    int id = (int?)prm[0] ?? 0;
                    var name = prm[1].Type == JTokenType.String ? (string)prm[1] : "";
                    pics[id] = (name, pending);
                    pending = null;
                    break;
                }
                case 235: // Erase Picture
                {
                    if (prm != null && prm.Count > 0) pics.Remove((int?)prm[0] ?? 0);
                    break;
                }
                case 355: // Script (+ 655 continuation lines)
                {
                    var lines = new List<string>();
                    if (prm != null && prm.Count > 0) lines.Add((string)prm[0] ?? "");
                    while (i + 1 < list.Count && Code(list[i + 1]) == 655)
                    {
                        i++;
                        var p2 = list[i]?["parameters"] as JArray;
                        if (p2 != null && p2.Count > 0) lines.Add((string)p2[0] ?? "");
                    }
                    ScanScript(lines, vars, dynamicVars, pics, ref pending, ev, ctx);
                    break;
                }
            }
        }
    }

    static string Arg(string[] tokens, int index) => index < tokens.Length ? tokens[index] : null;

    static PaInit ParseInit(string cells, string ticks, string direction, string fade, PaInit pending, EventList ev, string text, Context ctx)
    {
        if (pending != null) ctx.Result.InitOverwritten++;
        if (!TryInt(cells, out int c) || !TryInt(ticks, out int t))
        {
            ctx.Issue(ctx.Result.Unresolved, $"{ev.Location}: {text} (non-numeric arguments)");
            return null;
        }
        TryInt(fade, out int f);
        return new PaInit
        {
            Cells = Clamp(c, 1, 999),
            Ticks = Clamp(t, 1, 9999),
            Direction = string.IsNullOrEmpty(direction) ? "縦" : direction,
            Fade = Math.Max(0, f)
        };
    }

    static void Start(string picText, string typeText, string customText, bool loop, Dictionary<int, (string name, PaInit init)> pics,
        EventList ev, string text, Context ctx)
    {
        if (!TryInt(picText, out int pic))
        {
            ctx.Issue(ctx.Result.Unresolved, $"{ev.Location}: {text} (non-numeric picture number)");
            return;
        }
        if (!pics.TryGetValue(pic, out var bound) || bound.init == null)
        {
            ctx.Issue(ctx.Result.Unresolved, $"{ev.Location}: {text} (picture {pic} was not shown after a PA_INIT earlier in this event)");
            return;
        }
        if (string.IsNullOrEmpty(bound.name))
        {
            ctx.Issue(ctx.Result.Unresolved, $"{ev.Location}: {text} (picture {pic} has a runtime-built name)");
            return;
        }
        int type = TryInt(typeText, out int t) ? Clamp(t, 1, 3) : 1;
        var use = BuildPictureAnimationUse(bound.name, bound.init, type, ParseCustom(customText), loop, ctx.Game.ReturnToFirstCell, ev, text, ctx);
        if (use == null) return;
        ctx.Result.PictureAnimationUses++;
        ctx.Add(use.IsStrip ? bound.name : BaseName(bound.name), use);
    }

    static RpgmUse BuildPictureAnimationUse(string name, PaInit init, int type, List<int> custom, bool loop, bool returnToFirstCell,
        EventList ev, string text, Context ctx)
    {
        char dir = NormalizeDirection(init.Direction);
        if (dir == '?')
        {
            ctx.Issue(ctx.Result.Unresolved, $"{ev.Location}: {text} (unknown cell layout '{init.Direction}')");
            return null;
        }
        int n = init.Cells;
        if (n < 2) return null;

        var use = new RpgmUse { Source = RpgmUseSource.PictureAnimation, Location = ev.Location, Loop = loop, Fade = init.Fade };
        if (dir == 'N')
        {
            // cell 0 is the shown picture; cell i replaces the last digits(cells) characters (plugin loadAnimationBitmap)
            int digits = n.ToString().Length;
            if (name.Length <= digits)
            {
                ctx.Issue(ctx.Result.Unresolved, $"{ev.Location}: {text} (picture name '{name}' too short for {n} numbered cells)");
                return null;
            }
            var prefix = name.Substring(0, name.Length - digits);
            use.Cells.Add(name);
            for (int i = 1; i < n; i++) use.Cells.Add(prefix + i.ToString().PadLeft(digits, '0'));
        }
        else
        {
            use.Cells.Add(name);
            use.StripCells = n;
            use.StripVertical = dir == 'V';
        }

        if (type == 3 && custom != null && custom.Count > 0)
        {
            for (int i = 0; i < custom.Count; i++) use.Order.Add(Clamp(custom[i] - 1, 0, n - 1));
        }
        else
        {
            for (int i = 0; i < n; i++) use.Order.Add(i);
            if (type == 2) for (int i = n - 2; i >= 1; i--) use.Order.Add(i);
        }
        // a non-looping animation ends back on the first step when the plugin's 最初のセルに戻る is on
        if (!loop && returnToFirstCell) use.Order.Add(use.Order[0]);
        for (int i = 0; i < use.Order.Count; i++) use.Ticks.Add(init.Ticks);
        use.PingPong = type == 2 || IsPingPongOrder(use.Order);
        return use;
    }

    /// <summary>'N' numbered files, 'V' vertical strip, 'H' horizontal strip, '?' unknown. Includes translated spellings of 連番.</summary>
    static char NormalizeDirection(string direction)
    {
        switch ((direction ?? "").Trim())
        {
            case "連番": case "连番": case "连号": case "連号": case "N": case "n": case "number": return 'N';
            case "縦": case "纵": case "V": case "v": case "vertical": return 'V';
            case "横": case "H": case "h": case "horizon": case "horizontal": return 'H';
            default: return '?';
        }
    }

    static List<int> ParseCustom(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var result = new List<int>();
        var sb = new StringBuilder();
        for (int i = 0; i <= text.Length; i++)
        {
            char c = i < text.Length ? text[i] : ',';
            if (char.IsDigit(c)) { sb.Append(c); continue; }
            if (sb.Length > 0 && int.TryParse(sb.ToString(), out int v)) result.Add(v);
            sb.Clear();
        }
        return result.Count > 0 ? result : null;
    }

    /// <summary>
    /// Script commands: tracks simple literal assignments (name = "…", num = 30) and resolves $gameScreen.showPicture(a, b, …)
    /// through them. A non-literal picture name is reported and leaves the picture unresolvable.
    /// </summary>
    static void ScanScript(List<string> lines, Dictionary<string, string> vars, Dictionary<string, string> dynamicVars,
        Dictionary<int, (string name, PaInit init)> pics, ref PaInit pending, EventList ev, Context ctx)
    {
        for (int l = 0; l < lines.Count; l++)
        {
            var statements = lines[l].Split(';');
            for (int s = 0; s < statements.Length; s++)
            {
                var stmt = statements[s];
                var call = ShowPictureCall.Match(stmt);
                if (call.Success)
                {
                    string picArg = ResolveScriptValue(call.Groups[1].Value, vars);
                    string nameExpr = call.Groups[2].Value;
                    string name = ResolveScriptValue(nameExpr, vars);
                    if (name == null)
                    {
                        dynamicVars.TryGetValue(nameExpr, out var rhs);
                        ctx.Issue(ctx.Result.RuntimeNames, $"{ev.Location}: showPicture name {rhs ?? nameExpr}");
                    }
                    if (TryInt(picArg, out int pic)) pics[pic] = (name, pending);
                    pending = null;
                    continue;
                }
                var assign = Assignment.Match(stmt);
                if (!assign.Success) continue;
                string id = assign.Groups[1].Value;
                string value = assign.Groups[2].Value;
                var quoted = QuotedString.Match(value);
                if (quoted.Success) { vars[id] = quoted.Groups[2].Value; dynamicVars.Remove(id); }
                else if (TryInt(value, out int number)) { vars[id] = number.ToString(); dynamicVars.Remove(id); }
                else { vars.Remove(id); dynamicVars[id] = value; }
            }
        }
    }

    /// <summary>Literal string/number, or a variable assigned a literal earlier in the event; null when not resolvable.</summary>
    static string ResolveScriptValue(string expr, Dictionary<string, string> vars)
    {
        expr = expr.Trim();
        var quoted = QuotedString.Match(expr);
        if (quoted.Success) return quoted.Groups[2].Value;
        if (TryInt(expr, out int number)) return number.ToString();
        return vars.TryGetValue(expr, out var v) ? v : null;
    }

    // ------------------------------------------------------------------ hand-made flipbooks (A3b)

    static void ScanFlipbooks(EventList ev, Context ctx)
    {
        var list = ev.List;
        int count = list.Count;

        // steps inside a Loop block or between a label and a later Jump to Label back to it repeat
        var repeats = new bool[count];
        int depth = 0;
        var labels = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            int code = Code(list[i]);
            if (code == 112) depth++;
            if (depth > 0) repeats[i] = true;
            if (code == 413 && depth > 0) depth--;
            if (code == 118)
            {
                var label = FirstString(list[i]);
                if (label != null && !labels.ContainsKey(label)) labels[label] = i;
            }
        }
        for (int j = 0; j < count; j++)
        {
            if (Code(list[j]) != 119) continue;
            var label = FirstString(list[j]);
            if (label != null && labels.TryGetValue(label, out int start) && start < j)
            {
                for (int k = start; k <= j; k++) repeats[k] = true;
            }
        }

        int runPic = 0, runWidth = 0, runStart = 0;
        string runBase = null;
        var names = new List<string>();
        var indices = new List<int>();
        var ticks = new List<int>();

        void Flush()
        {
            if (runBase != null && indices.Count >= 3) EmitFlipbook(ev, ctx, runBase, names, indices, ticks, ev.Parallel || repeats[runStart]);
            runBase = null;
            names.Clear(); indices.Clear(); ticks.Clear();
        }

        for (int i = 0; i < count; i++)
        {
            var cmd = list[i];
            int code = Code(cmd);
            if (code == 230) // Wait
            {
                if (runBase != null)
                {
                    var prm = cmd["parameters"] as JArray;
                    ticks[ticks.Count - 1] += prm != null && prm.Count > 0 ? Math.Max(0, (int?)prm[0] ?? 0) : 0;
                }
                continue;
            }
            if (code == 0) continue; // end of a block
            if (code == 231)
            {
                var prm = cmd["parameters"] as JArray;
                if (prm != null && prm.Count >= 2 && prm[1].Type == JTokenType.String && SplitDigits((string)prm[1], out var b, out int idx, out int width))
                {
                    int pic = (int?)prm[0] ?? 0;
                    if (runBase == null || pic != runPic || width != runWidth || !string.Equals(b, runBase, StringComparison.OrdinalIgnoreCase))
                    {
                        Flush();
                        runBase = b; runPic = pic; runWidth = width; runStart = i;
                    }
                    names.Add((string)prm[1]);
                    indices.Add(idx);
                    ticks.Add(0);
                    continue;
                }
            }
            Flush();
        }
        Flush();
    }

    static void EmitFlipbook(EventList ev, Context ctx, string baseName, List<string> names, List<int> indices, List<int> ticks, bool loop)
    {
        var distinct = new List<int>();
        for (int i = 0; i < indices.Count; i++) if (!distinct.Contains(indices[i])) distinct.Add(indices[i]);
        if (distinct.Count < 2) return;
        distinct.Sort();

        var use = new RpgmUse { Source = RpgmUseSource.Flipbook, Location = ev.Location, Loop = loop };
        for (int d = 0; d < distinct.Count; d++)
        {
            int at = indices.IndexOf(distinct[d]);
            use.Cells.Add(names[at]);
        }
        for (int i = 0; i < indices.Count; i++)
        {
            use.Order.Add(distinct.IndexOf(indices[i]));
            use.Ticks.Add(Math.Max(1, ticks[i]));
        }
        use.PingPong = IsPingPongOrder(use.Order);
        ctx.Result.FlipbookUses++;
        ctx.Add(baseName, use);
    }

    static string FirstString(JToken cmd)
    {
        var prm = cmd?["parameters"] as JArray;
        return prm != null && prm.Count > 0 && prm[0].Type == JTokenType.String ? (string)prm[0] : null;
    }

    // ------------------------------------------------------------------ LL_LoopAnimation (A3d)

    /// <summary>MZ plugin command LL_LoopAnimation playAnimation { id }: counts references per animation id.</summary>
    static void ScanLoopAnimationRefs(EventList ev, Context ctx)
    {
        foreach (var cmd in ev.List)
        {
            if (Code(cmd) != 357 || !(cmd["parameters"] is JArray prm) || prm.Count < 4) continue;
            if (!RpgmGame.IsLoopAnimationPlugin((string)prm[0])) continue;
            if (!string.Equals((string)prm[1], "playAnimation", StringComparison.OrdinalIgnoreCase)) continue;
            var id = (string)(prm[3] as JObject)?["id"] ?? "";
            AddLoopRef(ctx, id, ev.Location);
        }
    }

    static void AddLoopRef(Context ctx, string id, string location)
    {
        ctx.LoopRefs.TryGetValue(id, out var r);
        var locations = r.locations ?? new List<string>();
        if (locations.Count < MaxLocationsPerMode && !locations.Contains(location)) locations.Add(location);
        ctx.LoopRefs[id] = (r.count + 1, locations);
    }

    /// <summary>
    /// Every LL_LoopAnimation definition with 2+ distinct images becomes a forward loop of its frames at its frame count per image (the
    /// plugin loops forever). Definitions sharing the same images (e.g. "runa_1" at 2 ticks and "runa_1_fast" at 1) are modes of one
    /// sequence keyed by the images' common name; mode counts are the event playAnimation references.
    /// </summary>
    static void AddLoopAnimations(Context ctx)
    {
        var game = ctx.Game;
        var result = ctx.Result;
        foreach (var (slot, id) in game.LoopAnimationTitle) AddLoopRef(ctx, id, $"Title screen (titleAnimations{slot})");

        // the plugin finds the first entry with the id; later duplicates are dead
        var defs = new List<RpgmLoopAnimationDef>();
        var byId = new Dictionary<string, RpgmLoopAnimationDef>(StringComparer.Ordinal);
        var duplicates = new List<string>();
        foreach (var def in game.LoopAnimations)
        {
            if (def.Id.Length == 0 || def.Frames.Count == 0) continue; // separator entries like "◆◆◆"
            if (byId.ContainsKey(def.Id)) { if (!duplicates.Contains(def.Id)) duplicates.Add(def.Id); continue; }
            byId[def.Id] = def;
            defs.Add(def);
        }

        foreach (var kv in ctx.LoopRefs)
        {
            if (byId.ContainsKey(kv.Key)) continue;
            var where = kv.Value.locations.Count > 0 ? kv.Value.locations[0] : "";
            ctx.Issue(result.Unresolved, $"{where}: LL_LoopAnimation playAnimation '{kv.Key}' is not in the plugin's animation list ({kv.Value.count} uses)");
        }

        int stills = 0, withSe = 0;
        foreach (var def in defs)
        {
            var cells = new List<string>();
            var order = new List<int>(def.Frames.Count);
            foreach (var frame in def.Frames)
            {
                var name = RpgmGame.LoopAnimationPrefix + frame;
                int at = -1;
                for (int i = 0; i < cells.Count; i++) if (string.Equals(cells[i], name, StringComparison.OrdinalIgnoreCase)) { at = i; break; }
                if (at < 0) { at = cells.Count; cells.Add(name); }
                order.Add(at);
            }
            if (cells.Count < 2)
            {
                for (int i = 0; i < cells.Count; i++) ctx.KnownStills.Add(cells[i]);
                stills++;
                continue;
            }
            if (def.HasSe) withSe++;

            var use = new RpgmUse { Source = RpgmUseSource.LoopAnimation, Location = $"'{def.Id}'", Loop = true };
            use.Cells.AddRange(cells);
            use.Order.AddRange(order);
            for (int i = 0; i < order.Count; i++) use.Ticks.Add(def.Ticks);
            use.PingPong = IsPingPongOrder(use.Order);

            ctx.LoopRefs.TryGetValue(def.Id, out var refs);
            var locations = new List<string>();
            if (refs.locations != null) foreach (var l in refs.locations) locations.Add($"'{def.Id}' · {l}");
            else locations.Add($"'{def.Id}' (defined, never played)");

            result.LoopAnimationUses += refs.count;
            result.LoopAnimationDefsUsed++;
            ctx.Add(BaseName(cells[0]), use, refs.count, locations);
        }

        if (duplicates.Count > 0) result.Notes.Add($"LL_LoopAnimation: duplicate ids ignored after their first definition (as the plugin does): {string.Join(", ", duplicates)}");
        if (stills > 0) result.Notes.Add($"LL_LoopAnimation: {stills} single-image definitions skipped (stills, not animations)");
        if (withSe > 0) result.Notes.Add($"LL_LoopAnimation: {withSe} animations play per-frame sound effects; sound, tone, hue cycling and overlay images are not reproduced");
    }

    // ------------------------------------------------------------------ VX Ace MenuPictureSprite (A3e)

    static readonly Regex PaShowCall = new Regex(@"\bpa_show\s*\(\s*\d+\s*,\s*(\d+)", RegexOptions.CultureInvariant);

    /// <summary>
    /// Scans VX Ace MenuPictureSprite P[id] definitions (parsed from Scripts/*.rb) and counts pa_show(pic, id, ...) references
    /// across YAML/*.yaml if unpacked YAML exists.
    /// </summary>
    static void ScanVxAceMenuPictureSprites(Context ctx, CancellationToken ct)
    {
        var game = ctx.Game;
        var result = ctx.Result;
        var refs = new Dictionary<int, (int count, List<string> locations)>();

        if (!string.IsNullOrEmpty(game.YamlFolder) && Directory.Exists(game.YamlFolder))
        {
            var yamlFiles = Directory.GetFiles(game.YamlFolder, "*.yaml");
            Array.Sort(yamlFiles, StringComparer.OrdinalIgnoreCase);
            foreach (var file in yamlFiles)
            {
                ct.ThrowIfCancellationRequested();
                var fn = Path.GetFileNameWithoutExtension(file);
                if (!fn.Equals("CommonEvents", StringComparison.OrdinalIgnoreCase)
                    && !fn.Equals("Troops", StringComparison.OrdinalIgnoreCase)
                    && !MapFileName.IsMatch(fn)) continue;
                result.ListsScanned++;
                try
                {
                    using (var sr = new StreamReader(file, Encoding.UTF8))
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            if (line.IndexOf("pa_show", StringComparison.Ordinal) < 0) continue;
                            foreach (Match m in PaShowCall.Matches(line))
                            {
                                if (!int.TryParse(m.Groups[1].Value, out int id)) continue;
                                refs.TryGetValue(id, out var r);
                                var locs = r.locations ?? new List<string>();
                                if (locs.Count < MaxLocationsPerMode && !locs.Contains(fn)) locs.Add(fn);
                                refs[id] = (r.count + 1, locs);
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    result.Notes.Add($"{Path.GetFileName(file)}: not readable ({e.Message})");
                }
            }
        }
        else
        {
            // No YAML/ folder: scan CommonEvents.rvdata2, Troops.rvdata2, Map###.rvdata2 (from Data/ or Game.rgss3a) for ASCII pa_show(pic, id)
            var dataNames = new List<string>();
            if (Directory.Exists(game.DataFolder))
            {
                foreach (var f in Directory.GetFiles(game.DataFolder, "*.rvdata2"))
                    dataNames.Add("Data/" + Path.GetFileName(f));
            }
            if (game.Rgss3Archive != null)
            {
                var seen = new HashSet<string>(dataNames, StringComparer.OrdinalIgnoreCase);
                foreach (var e in game.Rgss3Archive.EntryNames)
                {
                    if (e.StartsWith("Data/", StringComparison.OrdinalIgnoreCase)
                        && e.EndsWith(".rvdata2", StringComparison.OrdinalIgnoreCase)
                        && seen.Add(e))
                        dataNames.Add(e);
                }
            }
            dataNames.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (var rel in dataNames)
            {
                ct.ThrowIfCancellationRequested();
                var fn = Path.GetFileNameWithoutExtension(rel);
                if (!fn.Equals("CommonEvents", StringComparison.OrdinalIgnoreCase)
                    && !fn.Equals("Troops", StringComparison.OrdinalIgnoreCase)
                    && !MapFileName.IsMatch(fn)) continue;
                var bytes = game.ReadVxAceData(rel);
                if (bytes == null) continue;
                result.ListsScanned++;
                var ascii = Encoding.ASCII.GetString(bytes);
                if (ascii.IndexOf("pa_show", StringComparison.Ordinal) < 0) continue;
                foreach (Match m in PaShowCall.Matches(ascii))
                {
                    if (!int.TryParse(m.Groups[1].Value, out int id)) continue;
                    refs.TryGetValue(id, out var r);
                    var locs = r.locations ?? new List<string>();
                    if (locs.Count < MaxLocationsPerMode && !locs.Contains(fn)) locs.Add(fn);
                    refs[id] = (r.count + 1, locs);
                }
            }
        }

        // sort by P[id] ascending so lower/base ids win ties
        var defs = new List<RpgmMenuPictureSpriteDef>(game.MenuPictureSprites);
        defs.Sort((a, b) => a.Id != b.Id ? a.Id.CompareTo(b.Id) : a.LayerIndex.CompareTo(b.LayerIndex));

        foreach (var def in defs)
        {
            ct.ThrowIfCancellationRequested();
            var cells = new List<string>();
            var order = new List<int>(def.Keyframes.Count);
            for (int i = 0; i < def.Keyframes.Count; i++)
            {
                string rawName = def.Keyframes[i].name.Replace('\\', '/');
                string resolved = game.Pictures.ContainsKey(rawName) ? rawName
                    : (game.PicturesByStem.TryGetValue(rawName, out var byStem) ? byStem : rawName);
                int at = -1;
                for (int c = 0; c < cells.Count; c++)
                    if (string.Equals(cells[c], resolved, StringComparison.OrdinalIgnoreCase)) { at = c; break; }
                if (at < 0) { at = cells.Count; cells.Add(resolved); }
                order.Add(at);
            }
            if (cells.Count < 2) continue;

            // @count cycles 0..MaxFrame inclusive (total = MaxFrame + 1 ticks)
            int lastTick = def.Keyframes[def.Keyframes.Count - 1].tick;
            int maxFrame = Math.Max(def.MaxFrame, lastTick);
            var use = new RpgmUse { Source = RpgmUseSource.MenuPictureSprite, Location = $"P[{def.Id}] ({def.ScriptFile})", Loop = true };
            use.Cells.AddRange(cells);
            use.Order.AddRange(order);
            for (int i = 0; i < def.Keyframes.Count; i++)
            {
                int dur = i + 1 < def.Keyframes.Count
                    ? def.Keyframes[i + 1].tick - def.Keyframes[i].tick
                    : (maxFrame + 1 - def.Keyframes[i].tick) + def.Keyframes[0].tick;
                use.Ticks.Add(Math.Max(1, dur));
            }
            use.PingPong = IsPingPongOrder(use.Order);

            refs.TryGetValue(def.Id, out var r);
            var locations = new List<string> { $"P[{def.Id}] ({def.ScriptFile})" };
            if (r.locations != null)
            {
                for (int i = 0; i < r.locations.Count && locations.Count < MaxLocationsPerMode; i++)
                    locations.Add($"pa_show({def.Id}) · {r.locations[i]}");
            }

            result.MenuPictureSpriteUses += r.count;
            result.MenuPictureSpriteDefsUsed++;
            ctx.Add(BaseName(cells[0]), use, Math.Max(1, r.count), locations);
        }
    }

    // ------------------------------------------------------------------ numbered groups on disk (A3c)

    static void AddDiskOnly(Context ctx, RpgmDiskOnlyMode mode, int ticks)
    {
        var groups = new Dictionary<string, SortedDictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        var groupBase = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in ctx.Game.Pictures.Keys)
        {
            if (ctx.KnownStills.Contains(name)) continue;
            if (!SplitDigits(name, out var b, out int idx, out int width)) continue;
            var key = b + "\u0001" + width;
            if (!groups.TryGetValue(key, out var g))
            {
                g = new SortedDictionary<int, string>();
                groups[key] = g;
                groupBase[key] = b;
            }
            g[idx] = name;
        }

        var keys = new List<string>(groups.Keys);
        keys.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var key in keys)
        {
            var b = groupBase[key];
            if (ctx.Sequences.ContainsKey(b)) continue; // referenced by an event (or another digit width already added)
            var g = groups[key];
            if (g.Count < 2) continue;

            var cells = new List<string>(g.Count);
            int expected = -1;
            bool contiguous = true;
            foreach (var kv in g)
            {
                if (expected < 0)
                {
                    if (kv.Key > 1) { contiguous = false; break; }
                    expected = kv.Key;
                }
                if (kv.Key != expected) { contiguous = false; break; }
                cells.Add(kv.Value);
                expected++;
            }
            if (!contiguous) { ctx.Result.DiskGroupsSkipped++; continue; }

            var use = new RpgmUse
            {
                Source = RpgmUseSource.DiskOnly,
                Location = b.StartsWith(RpgmGame.LoopAnimationPrefix, StringComparison.OrdinalIgnoreCase)
                    ? "img/ll_loopanimation (no LL_LoopAnimation definition)"
                    : "img/pictures (no event reference)"
            };
            use.Cells.AddRange(cells);
            int n = cells.Count;
            for (int i = 0; i < n; i++) use.Order.Add(i);
            if (mode == RpgmDiskOnlyMode.PingPongLoop) for (int i = n - 2; i >= 1; i--) use.Order.Add(i);
            for (int i = 0; i < use.Order.Count; i++) use.Ticks.Add(ticks);
            use.Loop = mode != RpgmDiskOnlyMode.ForwardOnce;
            use.PingPong = mode == RpgmDiskOnlyMode.PingPongLoop && n > 2;
            ctx.Add(b, use);
        }
    }

    static void AddStandaloneStills(Context ctx, CancellationToken ct)
    {
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var seq in ctx.Sequences.Values)
        {
            for (int m = 0; m < seq.Modes.Count; m++)
            {
                var cells = seq.Modes[m].Sample.Cells;
                for (int c = 0; c < cells.Count; c++) covered.Add(cells[c]);
            }
        }
        var names = new List<string>(ctx.Game.Pictures.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < names.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var name = names[i];
            if (covered.Contains(name)) continue;
            var use = new RpgmUse { Source = RpgmUseSource.Still, Location = "standalone image", Loop = false };
            use.Cells.Add(name);
            use.Order.Add(0);
            use.Ticks.Add(1);
            ctx.Add(name, use);
        }
    }

    // ------------------------------------------------------------------ mode choice, frame checks, output names (A4, A6)

    static void Finish(Context ctx)
    {
        var result = ctx.Result;
        var keys = new List<string>(ctx.Sequences.Keys);
        keys.Sort(StringComparer.OrdinalIgnoreCase);
        var usedOutputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var key in keys)
        {
            var seq = ctx.Sequences[key];

            // most-used first; ties keep first-seen order
            var ordered = new List<RpgmMode>(seq.Modes);
            seq.Modes.Clear();
            while (ordered.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < ordered.Count; i++) if (ordered[i].Count > ordered[best].Count) best = i;
                seq.Modes.Add(ordered[best]);
                ordered.RemoveAt(best);
            }
            seq.Default = seq.Modes[0];
            PreferLoopAnimationBase(seq);
            for (int i = 0; i < seq.Modes.Count; i++)
            {
                if (seq.Modes[i].Sample.PingPong) { seq.PingPong = seq.Modes[i]; break; }
            }

            CheckFrames(ctx.Game, seq, seq.Default);
            if (seq.PingPong != null && seq.PingPong != seq.Default) CheckFrames(ctx.Game, seq, seq.PingPong);

            seq.OutputRelPath = UniqueOutput(OutputName(key), usedOutputs);
            result.Sequences.Add(seq);

            if (!seq.Buildable) { result.NotBuildable++; continue; }
            result.Buildable++;
            if (seq.Modes.Count > 1) result.MultiMode++;
            if (seq.DiskOnly) { result.DiskOnly++; continue; }
            if (seq.PingPong != null) result.PingPongBuildable++;
            if (seq.Default.Sample.PingPong) result.DefaultPingPong++;
            else if (seq.Default.Sample.Loop) result.DefaultForwardLoop++;
            else result.DefaultOnce++;
        }
    }

    /// <summary>
    /// LL_LoopAnimation speed variants ("runa_4" / "runa_4_fast") are switched within the same scene, so their counts are near-equal
    /// and the most-used one is arbitrary. When one mode's id is a prefix of every other mode's id, that base animation is the default.
    /// </summary>
    static void PreferLoopAnimationBase(RpgmSequence seq)
    {
        if (seq.Modes.Count < 2) return;
        for (int i = 0; i < seq.Modes.Count; i++) if (seq.Modes[i].Sample.Source != RpgmUseSource.LoopAnimation) return;
        for (int i = 0; i < seq.Modes.Count; i++)
        {
            var id = seq.Modes[i].Sample.Location.Trim('\'');
            bool isBase = true;
            for (int j = 0; j < seq.Modes.Count && isBase; j++)
            {
                if (j == i) continue;
                var other = seq.Modes[j].Sample.Location.Trim('\'');
                isBase = other.Length > id.Length && other.StartsWith(id, StringComparison.Ordinal);
            }
            if (!isBase) continue;
            var mode = seq.Modes[i];
            seq.Modes.RemoveAt(i);
            seq.Modes.Insert(0, mode);
            seq.Default = mode;
            return;
        }
    }

    static void CheckFrames(RpgmGame game, RpgmSequence seq, RpgmMode mode)
    {
        var use = mode.Sample;
        int missing = 0;
        string firstMissing = null;
        for (int i = 0; i < use.Cells.Count; i++)
        {
            if (!game.Pictures.TryGetValue(use.Cells[i], out var file))
            {
                missing++;
                if (firstMissing == null) firstMissing = use.Cells[i];
                continue;
            }
            if (!game.TryReadImageSize(file, out int w, out int h))
            {
                AddProblem(seq, $"unreadable image header: {use.Cells[i]}");
                continue;
            }
            if (seq.Width == 0) { seq.Width = w; seq.Height = h; }
            else if (w != seq.Width || h != seq.Height) AddProblem(seq, $"size differs: {use.Cells[i]} is {w}x{h}, first frame {seq.Width}x{seq.Height}");
        }
        if (missing > 0) AddProblem(seq, missing == 1 ? $"missing picture: {firstMissing}" : $"{missing} missing pictures, first: {firstMissing}");
        if (use.IsStrip && seq.Width > 0)
        {
            int cellW = use.StripVertical ? seq.Width : seq.Width / use.StripCells;
            int cellH = use.StripVertical ? seq.Height / use.StripCells : seq.Height;
            if (cellW < 1 || cellH < 1) AddProblem(seq, $"strip {seq.Width}x{seq.Height} too small for {use.StripCells} cells");
            else { seq.Width = cellW; seq.Height = cellH; }
        }
    }

    static void AddProblem(RpgmSequence seq, string text)
    {
        if (!seq.Problems.Contains(text) && seq.Problems.Count < 10) seq.Problems.Add(text);
    }

    /// <summary>Recomputes every sequence's OutputRelPath for either original folder structure (flatten=false) or a flat list (flatten=true).</summary>
    public static void AssignOutputPaths(RpgmScanResult scan, bool flatten)
    {
        if (scan == null) return;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < scan.Sequences.Count; i++)
        {
            var seq = scan.Sequences[i];
            seq.OutputRelPath = UniqueOutput(OutputName(seq.Key, flatten), used);
        }
    }

    static string OutputName(string key, bool flatten = false)
    {
        int slash = key.LastIndexOf('/');
        string dir = slash >= 0 ? key.Substring(0, slash) : "";
        string file = (slash >= 0 ? key.Substring(slash + 1) : key).TrimEnd('_', '-', ' ', '.');
        if (file.Length == 0)
        {
            int parent = dir.LastIndexOf('/');
            file = dir.Length > 0 ? dir.Substring(parent + 1) : "sequence";
        }
        return (!flatten && dir.Length > 0 ? dir + "/" : "") + file + ".webp";
    }

    static string UniqueOutput(string path, HashSet<string> used)
    {
        if (used.Add(path)) return path;
        var stem = path.Substring(0, path.Length - ".webp".Length);
        for (int i = 2; ; i++)
        {
            var candidate = $"{stem}_{i}.webp";
            if (used.Add(candidate)) return candidate;
        }
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Name ending in digits: base = the rest, index = the digits, width = digit count.</summary>
    static bool SplitDigits(string name, out string baseName, out int index, out int width)
    {
        baseName = null; index = 0; width = 0;
        if (string.IsNullOrEmpty(name)) return false;
        var m = TrailingDigits.Match(name);
        if (!m.Success || !int.TryParse(m.Groups[2].Value, out index)) return false;
        baseName = m.Groups[1].Value;
        width = m.Groups[2].Value.Length;
        return true;
    }

    static string BaseName(string name) => SplitDigits(name, out var b, out _, out _) ? b : name;

    /// <summary>Climbs one cell at a time to a peak, then descends one at a time (0,1,2,3,2,1 and the like).</summary>
    public static bool IsPingPongOrder(List<int> order)
    {
        if (order.Count < 3) return false;
        int i = 1;
        while (i < order.Count && order[i] == order[i - 1] + 1) i++;
        if (i < 2 || i >= order.Count) return false;
        int down = 0;
        while (i < order.Count && order[i] == order[i - 1] - 1) { i++; down++; }
        // a non-looping PictureAnimation run may end with one extra return-to-first step
        if (i == order.Count - 1 && order[i] == order[0]) i++;
        return down > 0 && i == order.Count;
    }

    static bool TryInt(string text, out int value)
    {
        value = 0;
        return !string.IsNullOrEmpty(text) && int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
}
