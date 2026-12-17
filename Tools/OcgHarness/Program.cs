using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

unsafe static class Core
{
    const string Dll = "ocgcore";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate IntPtr ScriptReader(IntPtr name, int* len);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint CardReader(uint code, CardData* data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint MessageHandler(IntPtr pduel, uint type);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_script_reader(ScriptReader f);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_card_reader(CardReader f);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_message_handler(MessageHandler f);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr create_duel(uint seed);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void start_duel(IntPtr pduel, uint options);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void end_duel(IntPtr pduel);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_player_info(IntPtr pduel, int p, int lp, int start, int draw);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void new_card(IntPtr pduel, uint code, byte owner, byte player, byte loc, byte seq, byte pos);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int preload_script(IntPtr pduel, string name);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern uint process(IntPtr pduel);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int get_message(IntPtr pduel, byte* buf);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void get_log_message(IntPtr pduel, byte* buf);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_responsei(IntPtr pduel, int v);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void set_responseb(IntPtr pduel, byte* buf);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr get_core_build_id();

    // arena build only
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int snapshot_size(IntPtr pduel);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void snapshot_save(IntPtr pduel, byte* buf);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void snapshot_load(IntPtr pduel, byte* buf);
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct CardData
{
    public uint code, alias;
    public fixed ushort setcode[16];
    public uint type, level, attribute, race;
    public int attack, defense;
    public uint lscale, rscale, link_marker, rule_code;
}

unsafe static class Host
{
    struct Row { public uint code, alias, type, level, attribute, race; public ulong setcode; public int atk, def; }

    static readonly Dictionary<uint, Row> cards = new();
    public static readonly List<uint> AllCodes = new();
    static string scriptDir = "";
    [ThreadStatic] static IntPtr scriptBuf;
    public static int ScriptLoads;
    public static int CoreErrors;
    public static bool QuietLog;
    static readonly Core.ScriptReader sr = ReadScript;   // keep delegates alive
    static readonly Core.CardReader cr = ReadCard;
    static readonly Core.MessageHandler mh = OnMessage;
    static readonly Dictionary<string, byte[]> scriptCache = new();
    static readonly Dictionary<string, byte[]> virtualScripts = new();
    public static int Notifies;
    public static string LastNotify = "";

    // Generated script served by name (e.g. a DuelCtx table built from game state).
    public static void SetVirtualScript(string name, string text)
    {
        lock (scriptCache) virtualScripts[name] = System.Text.Encoding.UTF8.GetBytes(text);
    }

    public static void Init(string root)
    {
        scriptDir = Path.Combine(root, "ygopro-scripts");
        using (var br = new BinaryReader(File.OpenRead(Path.Combine(root, "cards.bin"))))
        {
            int count = br.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                var r = new Row { code = br.ReadUInt32(), alias = br.ReadUInt32(), setcode = br.ReadUInt64(), type = br.ReadUInt32(),
                    level = br.ReadUInt32(), attribute = br.ReadUInt32(), race = br.ReadUInt32(), atk = br.ReadInt32(), def = br.ReadInt32() };
                cards[r.code] = r;
                AllCodes.Add(r.code);
            }
        }
        Core.set_script_reader(sr);
        Core.set_card_reader(cr);
        Core.set_message_handler(mh);
    }

    public static bool HasCard(uint code) => cards.ContainsKey(code);

    static IntPtr ReadScript(IntPtr namePtr, int* len)
    {
        string name = Marshal.PtrToStringAnsi(namePtr)!;
        byte[]? bytes;
        lock (scriptCache)
        {
            if (virtualScripts.TryGetValue(name, out bytes)) { }
            else if (!scriptCache.TryGetValue(name, out bytes))
            {
                string path = name.StartsWith("./script/") ? Path.Combine(scriptDir, name.Substring(9)) : name;
                bytes = File.Exists(path) ? File.ReadAllBytes(path) : null;
                scriptCache[name] = bytes!;
            }
        }
        if (bytes == null) return IntPtr.Zero;
        if (scriptBuf == IntPtr.Zero) scriptBuf = Marshal.AllocHGlobal(0x100000);
        Marshal.Copy(bytes, 0, scriptBuf, bytes.Length);
        *len = bytes.Length;
        Interlocked.Increment(ref ScriptLoads);
        return scriptBuf;
    }

    static uint ReadCard(uint code, CardData* d)
    {
        *d = default;
        if (!cards.TryGetValue(code, out var r)) return 0;
        d->code = r.code;
        d->alias = r.alias;
        if (r.alias != 0 && Math.Abs((long)r.code - r.alias) > 20) { d->rule_code = r.alias; d->alias = 0; }
        ulong sc = r.setcode; int n = 0;
        while (sc != 0 && n < 16) { if ((sc & 0xffff) != 0) d->setcode[n++] = (ushort)(sc & 0xffff); sc >>= 16; }
        d->type = r.type;
        d->level = r.level & 0xff;
        d->lscale = (r.level >> 24) & 0xff;
        d->rscale = (r.level >> 16) & 0xff;
        d->attribute = r.attribute;
        d->race = r.race;
        d->attack = r.atk;
        d->defense = r.def;
        if ((r.type & 0x4000000) != 0) { d->link_marker = (uint)r.def; d->defense = 0; }
        return 0;
    }

    static uint OnMessage(IntPtr pduel, uint type)
    {
        byte* buf = stackalloc byte[256];
        Core.get_log_message(pduel, buf);
        string text = Marshal.PtrToStringAnsi((IntPtr)buf) ?? "";
        if (type == 2 && text.StartsWith("stage:"))      // Stage.Notify (Debug.Message)
        {
            Interlocked.Increment(ref Notifies);
            LastNotify = text;
            return 0;
        }
        Interlocked.Increment(ref CoreErrors);
        if (!QuietLog) Console.WriteLine($"  [core log {type}] {text}");
        return 0;
    }

    public static (List<uint> main, List<uint> extra) LoadYdk(string path)
    {
        var main = new List<uint>(); var extra = new List<uint>(); List<uint>? cur = null;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.StartsWith("#main")) cur = main;
            else if (line.StartsWith("#extra")) cur = extra;
            else if (line.StartsWith("!side")) cur = null;
            else if (cur != null && uint.TryParse(line, out var code) && HasCard(code)) cur.Add(code);
        }
        return (main, extra);
    }
}

// One duel driven by a random legal player for both seats.
unsafe sealed class Playout
{
    const byte LOC_DECK = 0x01, LOC_MZONE = 0x04, LOC_SZONE = 0x08, LOC_EXTRA = 0x40;
    public IntPtr P;
    readonly Random rng;
    public ulong Hash = 14695981039346656037UL;       // FNV-1a over every message byte
    public int Responses, Retries, Turns, Messages;
    public int StageAsks, RecoverHits, RecoverWatch;
    public int Wins, WinIntercepts, FirstInterceptTurn = -1;
    public bool Ended, Aborted;
    public string AbortReason = "";
    public readonly List<byte[]> ResponseLog = new();
    byte[]? forced;                                     // replay mode: responses to feed instead of choosing
    int forcedPos;
    readonly byte* buf;
    readonly byte* resp;
    byte[] lastSelect = Array.Empty<byte>();
    public byte[] LastSelect { get => lastSelect; set => lastSelect = value; }

    public Playout(IntPtr p, int seed, byte* buf, byte* resp) { P = p; rng = new Random(seed); this.buf = buf; this.resp = resp; }

    public static IntPtr NewDeckDuel(uint seed, (List<uint> main, List<uint> extra) d0, (List<uint> main, List<uint> extra) d1, int lp = 8000)
    {
        IntPtr p = Core.create_duel(seed);
        Core.set_player_info(p, 0, lp, 5, 1);
        Core.set_player_info(p, 1, lp, 5, 1);
        var r = new Random((int)seed);
        AddDeck(p, 0, d0, r);
        AddDeck(p, 1, d1, r);
        Core.start_duel(p, 5u << 16);
        return p;
    }

    static void AddDeck(IntPtr p, byte player, (List<uint> main, List<uint> extra) d, Random r)
    {
        var main = new List<uint>(d.main);
        for (int i = main.Count - 1; i > 0; i--) { int j = r.Next(i + 1); (main[i], main[j]) = (main[j], main[i]); }
        foreach (var c in main) Core.new_card(p, c, player, player, LOC_DECK, 0, 0x8);
        foreach (var c in d.extra) Core.new_card(p, c, player, player, LOC_EXTRA, 0, 0x8);
    }

    public void SetReplay(List<byte[]> log, int from) { replayLog = log; forcedPos = from; }
    List<byte[]>? replayLog;

    // Runs until the duel ends, maxResponses is reached, or (stopAt >= 0) Responses == stopAt.
    public void Run(int maxResponses, int maxTurns, int stopAt = -1)
    {
        while (!Ended && !Aborted)
        {
            if (stopAt >= 0 && Responses == stopAt) return;
            uint res = Core.process(P);
            int len = (int)(res & 0x0fffffff);
            bool waiting = false;
            if (len > 0)
            {
                Core.get_message(P, buf);
                for (int i = 0; i < len; i++) { Hash ^= buf[i]; Hash *= 1099511628211UL; }
                waiting = Parse(len);
            }
            uint flags = res & 0xf0000000;
            if ((flags & 0x20000000) != 0) { Ended = true; return; }
            if (waiting || (flags & 0x10000000) != 0)
            {
                if (lastSelect.Length == 0) { Abort("waiting without select"); return; }
                Respond();
                if (Responses >= maxResponses) { Abort("response cap"); return; }
                if (Turns > maxTurns) { Abort("turn cap"); return; }
            }
        }
    }

    void Abort(string why) { Aborted = true; AbortReason = why; }

    // returns true when a select message was found (core is waiting)
    bool Parse(int len)
    {
        int o = 0;
        bool sel = false;
        while (o < len)
        {
            int start = o;
            byte id = buf[o++];
            Messages++;
            int n, m;
            switch (id)
            {
                case 1: sel = true; Retries++; lastSelectIsRetry = true; break;    // RETRY: answer the last select again
                case 2: o += 6; break;                                                // HINT
                case 5: o += 2; Ended = true; Wins++; break;                          // WIN
                case 181: o += 2; WinIntercepts++; if (FirstInterceptTurn < 0) FirstInterceptTurn = Turns; break;   // Mist Era: MSG_WIN_INTERCEPTED
                case 10: o += 1; n = buf[o++]; o += n * 11; m = buf[o++]; o += m * 8 + 2; sel = true; break;
                case 11: o += 1; for (int k = 0; k < 5; k++) { n = buf[o++]; o += n * 7; } n = buf[o++]; o += n * 11 + 3; sel = true; break;
                case 12: o += 13; sel = true; break;
                case 13: o += 5; sel = true; break;
                case 14: o += 1; n = buf[o++]; o += n * 4; sel = true; break;
                case 15: case 20: o += 4; n = buf[o++]; o += n * 8; sel = true; break;
                case 26: o += 5; n = buf[o++]; o += n * 8; n = buf[o++]; o += n * 8; sel = true; break;
                case 16: o += 1; n = buf[o++]; o += 9 + n * 14; sel = true; break;
                case 18: case 24: case 19: o += 6; sel = true; break;
                case 22: o += 5; n = buf[o++]; o += n * 9; sel = true; break;
                case 23: o += 8; n = buf[o++]; o += n * 11; n = buf[o++]; o += n * 11; sel = true; break;
                case 25: o += 1; n = buf[o++]; o += n * 7; sel = true; break;
                case 30: case 42: o += 1; n = buf[o++]; o += n * 7; break;
                case 31: o += 2; n = buf[o++]; o += n * 7; break;
                case 32: o += 1; break;
                case 33: case 39: o += 1; n = buf[o++]; o += n * 4; break;
                case 35: o += 1; break;
                case 37: break;
                case 38: o += 6; break;
                case 36: o += 1; n = buf[o++]; o += n * 8; break;
                case 40: o += 1; Turns++; break;
                case 41: o += 2; break;
                case 50: o += 16; break;
                case 53: o += 9; break;
                case 54: o += 8; break;
                case 55: o += 16; break;
                case 56: o += 4; break;
                case 60: case 62: case 64: o += 8; break;
                case 61: case 63: case 65: break;
                case 70: o += 16; break;
                case 71: case 72: case 73: case 75: case 76: o += 1; break;
                case 74: break;
                case 81: o += 1; n = buf[o++]; o += n * 4; break;
                case 83: n = buf[o++]; o += n * 4; break;
                case 90: o += 1; n = buf[o++]; o += n * 4; break;
                case 92: if (RecoverWatch != 0 && I32(buf + o + 1) == RecoverWatch) RecoverHits++; o += 5; break;
                case 91: case 94: case 100: o += 5; break;
                case 93: case 96: case 97: o += 8; break;
                case 101: case 102: o += 7; break;
                case 110: o += 8; break;
                case 111: o += 26; break;
                case 112: case 113: case 114: break;
                case 120: o += 8; break;
                case 130: case 131: o += 1; n = buf[o++]; o += n; break;
                case 132: o += 1; sel = true; break;
                case 133: o += 1; break;
                case 140: case 141: o += 6; sel = true; break;
                case 142: case 143: o += 1; n = buf[o++]; o += n * 4; sel = true; break;
                case 160: o += 9; break;
                case 165: o += 6; break;
                case 170: o += 4; break;
                case 163: case 164: n = buf[o] | (buf[o + 1] << 8); o += 2 + n + 1; break;
                case 162:
                    o += 1;
                    for (int p = 0; p < 2; p++)
                    {
                        o += 4;
                        for (int k = 0; k < 7; k++) o += buf[o] != 0 ? 3 : 1;
                        for (int k = 0; k < 8; k++) o += buf[o] != 0 ? 2 : 1;
                        o += 6;
                    }
                    n = buf[o++]; o += n * 15;
                    break;
                default:
                    Abort($"unknown message {id} at {start}/{len}");
                    return false;
            }
            if (sel && id != 1)
            {
                lastSelect = new byte[o - start];
                Marshal.Copy((IntPtr)(buf + start), lastSelect, 0, lastSelect.Length);
                lastSelectIsRetry = false;
            }
        }
        if (o != len) Abort($"parse overrun {o}/{len}");
        return sel;
    }
    bool lastSelectIsRetry;

    void SetI(int v)
    {
        var b = BitConverter.GetBytes(v);
        ResponseLog.Add(b);
        Core.set_responsei(P, v);
    }
    void SetB(byte[] b)
    {
        ResponseLog.Add(b);
        for (int i = 0; i < 256; i++) resp[i] = i < b.Length ? b[i] : (byte)0;
        Core.set_responseb(P, resp);
    }

    void Respond()
    {
        Responses++;
        if (replayLog != null)
        {
            if (forcedPos >= replayLog.Count) { Abort("replay exhausted"); return; }
            var b = replayLog[forcedPos++];
            ResponseLog.Add(b);
            for (int i = 0; i < 256; i++) resp[i] = i < b.Length ? b[i] : (byte)0;
            Core.set_responseb(P, resp);       // set_responseb also covers int responses (little endian ivalue[0])
            return;
        }
        if (Retries > 400) { Abort("retry storm"); return; }
        fixed (byte* s = lastSelect) Choose(s);
    }

    int R(int n) => rng.Next(n);
    static int I32(byte* p) => p[0] | (p[1] << 8) | (p[2] << 16) | (p[3] << 24);
    static int U16(byte* p) => p[0] | (p[1] << 8);

    void Choose(byte* s)
    {
        byte id = s[0];
        byte player = s[1];
        int o = 2, n;
        switch (id)
        {
            case 10:
            {   // battle command
                var opts = new List<int>();
                n = s[o++]; for (int i = 0; i < n; i++) opts.Add((i << 16) | 0); o += n * 11;
                int a = s[o++]; for (int i = 0; i < a; i++) opts.Add((i << 16) | 1); o += a * 8;
                bool m2 = s[o] != 0, ep = s[o + 1] != 0;
                if (opts.Count == 0 || R(4) == 0) { if (m2 && R(2) == 0) { SetI(2); return; } if (ep) { SetI(3); return; } if (m2) { SetI(2); return; } }
                SetI(opts.Count > 0 ? opts[R(opts.Count)] : 3);
                return;
            }
            case 11:
            {   // idle command
                var opts = new List<int>();
                for (int t = 0; t < 5; t++) { n = s[o++]; for (int i = 0; i < n; i++) if (t != 2 || R(4) == 0) opts.Add((i << 16) | t); o += n * 7; }
                n = s[o++]; for (int i = 0; i < n; i++) opts.Add((i << 16) | 5); o += n * 11;
                bool bp = s[o] != 0, ep = s[o + 1] != 0;
                if (opts.Count == 0 || R(6) == 0) { if (bp && R(2) == 0) { SetI(6); return; } if (ep) { SetI(7); return; } }
                if (opts.Count == 0) { SetI(bp ? 6 : 7); return; }
                SetI(opts[R(opts.Count)]);
                return;
            }
            case 12: case 13: SetI(R(2)); return;
            case 14:
                if ((uint)I32(s + o + 1) >= 0xE0000000u) StageAsks++;    // Stage.Ask prototype: reserved description range
                SetI(R(s[o]));
                return;
            case 15:
            {
                int min = s[o + 1], max = s[o + 2]; n = s[o + 3];
                int k = min + R(Math.Max(1, max - min + 1)); if (k > n) k = n;
                SetB(PickIndices(n, k));
                return;
            }
            case 20:
            {   // tribute: release params must reach min
                int min = s[o + 1], max = s[o + 2]; n = s[o + 3]; byte* it = s + o + 4;
                var order = Shuffled(n); var pick = new List<byte>(); int sum = 0;
                foreach (var i in order) { if (sum >= min || pick.Count >= max) break; pick.Add((byte)i); sum += it[i * 8 + 7]; }
                var b = new byte[pick.Count + 1]; b[0] = (byte)pick.Count; for (int i = 0; i < pick.Count; i++) b[i + 1] = pick[i];
                SetB(b);
                return;
            }
            case 26:
            {   // select / unselect
                bool finish = s[o] != 0, cancel = s[o + 1] != 0; n = s[o + 4];
                if ((finish || cancel) && (n == 0 || R(3) == 0)) { SetI(-1); return; }
                if (n > 0) { SetB(new byte[] { 1, (byte)R(n) }); return; }
                int u = s[o + 5 + n * 8];
                SetB(new byte[] { 1, (byte)(n + R(Math.Max(1, u))) });
                return;
            }
            case 16:
            {   // chain
                n = s[o]; byte* it = s + o + 10;
                var forcedIdx = new List<int>();
                for (int i = 0; i < n; i++) if (it[i * 14 + 1] != 0) forcedIdx.Add(i);
                if (forcedIdx.Count > 0) { SetI(forcedIdx[R(forcedIdx.Count)]); return; }
                SetI(n > 0 && R(2) == 0 ? R(n) : -1);
                return;
            }
            case 18: case 24:
            {   // place
                int count = s[o]; uint flag = (uint)I32(s + o + 1);
                var b = new List<byte>(); uint used = flag;
                for (int c = 0; c < Math.Max(1, count); c++)
                {
                    var free = new List<int>();
                    for (int bit = 0; bit < 32; bit++) if ((used & (1u << bit)) == 0) free.Add(bit);
                    if (free.Count == 0) break;
                    int fb = free[R(free.Count)]; used |= 1u << fb;
                    int local = fb % 16;
                    b.Add((byte)(fb >= 16 ? 1 - player : player));
                    b.Add(local >= 8 ? LOC_SZONE : LOC_MZONE);
                    b.Add((byte)(local % 8));
                }
                SetB(b.ToArray());
                return;
            }
            case 19:
            {
                int pos = s[o + 4]; var bits = new List<int>();
                for (int bit = 0; bit < 4; bit++) if ((pos & (1 << bit)) != 0) bits.Add(1 << bit);
                SetI(bits[R(bits.Count)]);
                return;
            }
            case 22:
            {   // counters: distribute count over cards
                int count = U16(s + o + 2); n = s[o + 4]; byte* it = s + o + 5;
                var take = new ushort[n]; int left = count;
                for (int guard = 0; left > 0 && guard < 1000; guard++)
                {
                    int i = R(n); if (take[i] < U16(it + i * 9 + 7)) { take[i]++; left--; }
                }
                var b = new byte[n * 2]; for (int i = 0; i < n; i++) { b[i * 2] = (byte)take[i]; b[i * 2 + 1] = (byte)(take[i] >> 8); }
                SetB(b);
                return;
            }
            case 23: ChooseSum(s); return;
            case 25: SetB(new byte[] { 0xff }); return;
            case 132: SetI(1 + R(3)); return;
            case 140: case 141:
            {
                int count = s[o]; uint avail = (uint)I32(s + o + 1); var bits = new List<int>();
                for (int bit = 0; bit < 32; bit++) if ((avail & (1u << bit)) != 0) bits.Add(bit);
                uint v = 0; foreach (var i in Shuffled(bits.Count)) { if (count-- <= 0) break; v |= 1u << bits[i]; }
                SetI((int)v);
                return;
            }
            case 142: SetI((int)Host.AllCodes[R(Host.AllCodes.Count)]); return;    // retried until a code passes the filter
            case 143: SetI(R(s[o])); return;
            default: Abort($"no responder for {id}"); return;
        }
    }

    void ChooseSum(byte* s)
    {
        int mode = s[1]; int acc = I32(s + 3); int min = s[7], max = s[8];
        int mc = s[9]; byte* must = s + 10; int sc = s[10 + mc * 11]; byte* it = s + 11 + mc * 11;
        var mp = new List<int>(); for (int i = 0; i < mc; i++) mp.Add(I32(must + i * 11 + 7));
        var sp = new int[sc]; for (int i = 0; i < sc; i++) sp[i] = I32(it + i * 11 + 7);
        for (int attempt = 0; attempt < 200; attempt++)
        {
            var order = Shuffled(sc); var pick = new List<int>();
            foreach (var i in order)
            {
                if (pick.Count >= (mode == 0 ? max : 255)) break;
                pick.Add(i);
                var all = new List<int>(mp); foreach (var q in pick) all.Add(sp[q]);
                bool ok = mode == 0 ? pick.Count >= min && SumExact(all, acc) : SumAtLeast(all, acc);
                if (ok)
                {
                    var b = new byte[1 + mc + pick.Count]; b[0] = (byte)(mc + pick.Count);
                    for (int k = 0; k < pick.Count; k++) b[1 + mc + k] = (byte)pick[k];
                    SetB(b);
                    return;
                }
            }
        }
        SetB(new byte[] { 0 });   // let the core retry / reject
    }

    static void Params(int p, out int o1, out int o2) { o1 = p & 0xffff; o2 = (p >> 16) & 0xffff; }
    static bool SumExact(List<int> ps, int acc) => Check1(ps, 0, acc, 0xffff);
    static bool Check1(List<int> ps, int idx, int acc, int opmin)
    {
        if (acc == 0 || idx == ps.Count) return false;
        Params(ps[idx], out int o1, out int o2);
        if (idx == ps.Count - 1) return (acc == o1 && acc + opmin > o1) || (o2 != 0 && acc == o2 && acc + opmin > o2);
        return (acc > o1 && Check1(ps, idx + 1, acc - o1, Math.Min(o1, opmin))) || (o2 > 0 && acc > o2 && Check1(ps, idx + 1, acc - o2, Math.Min(o2, opmin)));
    }
    static bool SumAtLeast(List<int> ps, int acc)
    {
        int sum = 0, mx = 0, mn = int.MaxValue;
        foreach (var p in ps) { Params(p, out int o1, out int o2); int ms = (o2 != 0 && o2 < o1) ? o2 : o1; sum += ms; mx += Math.Max(o1, o2); if (ms < mn) mn = ms; }
        return mx >= acc && sum - mn < acc;
    }

    List<int> Shuffled(int n) { var l = new List<int>(n); for (int i = 0; i < n; i++) l.Add(i); for (int i = n - 1; i > 0; i--) { int j = R(i + 1); (l[i], l[j]) = (l[j], l[i]); } return l; }
    byte[] PickIndices(int n, int k) { var l = Shuffled(n); var b = new byte[k + 1]; b[0] = (byte)k; for (int i = 0; i < k; i++) b[i + 1] = (byte)l[i]; return b; }
}

unsafe static class Program
{
    static void Main(string[] args)
    {
        string root = args[0];
        string mode = args.Length > 1 ? args[1] : "playout";
        Host.Init(root);
        byte* buf = (byte*)Marshal.AllocHGlobal(0x100000);
        byte* resp = (byte*)Marshal.AllocHGlobal(256);

        var deckFiles = Directory.GetFiles(@"D:\Game\MDPro3\Data\Windbot\Decks", "*.ydk");
        Array.Sort(deckFiles, StringComparer.Ordinal);
        var decks = new List<(List<uint>, List<uint>)>();
        foreach (var f in deckFiles) { var d = Host.LoadYdk(f); if (d.main.Count >= 40) decks.Add(d); }
        Console.WriteLine($"core build id: {Marshal.PtrToStringAnsi(Core.get_core_build_id())}   decks usable: {decks.Count}/{deckFiles.Length}");

        if (mode == "playout") RunPlayouts(decks, buf, resp, int.Parse(args.Length > 2 ? args[2] : "100"));
        if (mode == "snapshot") RunSnapshot(decks, buf, resp, int.Parse(args.Length > 2 ? args[2] : "50"));
        if (mode == "threads") RunThreads(decks, int.Parse(args.Length > 2 ? args[2] : "40"));
        if (mode == "stage") RunStage(decks, buf, resp, int.Parse(args.Length > 2 ? args[2] : "50"));
        if (mode == "wins") RunWins(decks, buf, resp, int.Parse(args.Length > 2 ? args[2] : "60"));
    }

    // Win interception: dark duel (wins reported, play continues) and boss revival (one revive, then normal rules).
    // 2000 LP so random play reaches wins quickly.
    static void RunWins(List<(List<uint>, List<uint>)> decks, byte* buf, byte* resp, int count)
    {
        Host.QuietLog = false;
        Host.SetVirtualScript("dark.lua", "Duel.SetWinIntercept(true)");
        string revival = Path.Combine(AppContext.BaseDirectory, "stages", "boss_revival_test.lua");
        int darkDuels = 0, darkIntercepted = 0, darkWins = 0, darkIntercepts = 0, turnsAfter = 0;
        int revDuels = 0, revived = 0, revEndedByWin = 0;
        for (int i = 0; i < count; i++)
        {
            var d0 = decks[(i * 7) % decks.Count]; var d1 = decks[(i * 13 + 5) % decks.Count];

            IntPtr p = Playout.NewDeckDuel((uint)(1000 + i), d0, d1, 2000);
            Core.preload_script(p, "dark.lua");
            var po = new Playout(p, i, buf, resp);
            po.Run(6000, 30);
            darkDuels++; darkWins += po.Wins; darkIntercepts += po.WinIntercepts;
            if (po.WinIntercepts > 0) { darkIntercepted++; turnsAfter += po.Turns - po.FirstInterceptTurn; }
            Core.end_duel(p);

            p = Playout.NewDeckDuel((uint)(1000 + i), d0, d1, 2000);
            Core.preload_script(p, revival);
            int before = Host.Notifies;
            po = new Playout(p, i, buf, resp);
            po.Run(6000, 30);
            revDuels++;
            if (Host.Notifies > before) revived++;
            if (po.Wins > 0) revEndedByWin++;
            Core.end_duel(p);
        }
        Console.WriteLine($"dark duel: {darkDuels} duels, {darkIntercepted} reached a win state, MSG_WIN emitted: {darkWins}, intercepts: {darkIntercepts}, avg turns played after first intercept: {(darkIntercepted > 0 ? turnsAfter / (double)darkIntercepted : 0):F1}");
        Console.WriteLine($"boss revival: {revDuels} duels, boss revived in {revived}, duels then ended by a normal win: {revEndedByWin}   core errors: {Host.CoreErrors}");
    }

    // Mid-duel stage load: after 30 responses push a generated DuelCtx script and the stage script, play on,
    // then check events fired, DuelCtx was read, and snapshot/restore stays byte-identical with the stage loaded.
    static void RunStage(List<(List<uint>, List<uint>)> decks, byte* buf, byte* resp, int count)
    {
        Host.QuietLog = false;
        string stage = Path.Combine(AppContext.BaseDirectory, "stages", "stage_ask_test.lua");
        int loadOk = 0, duels = 0, asks = 0, hits = 0, matched = 0, tested = 0, skipped = 0;
        int notifiesBefore = Host.Notifies;
        for (int i = 0; i < count; i++)
        {
            var d0 = decks[(i * 7) % decks.Count]; var d1 = decks[(i * 13 + 5) % decks.Count];
            IntPtr p = Playout.NewDeckDuel((uint)(1000 + i), d0, d1);
            var po = new Playout(p, i, buf, resp) { RecoverWatch = 62 };
            po.Run(4000, 40, 30);
            if (po.Ended || po.Aborted) { Core.end_duel(p); continue; }
            Host.SetVirtualScript("ctx.lua", "DuelCtx={love=62}");
            int a = Core.preload_script(p, "ctx.lua");
            int b = Core.preload_script(p, stage);
            if (a == 1 && b == 1) loadOk++;
            duels++;

            po.Run(4000, 40, 60);                              // play into the stage, then snapshot
            if (po.Ended || po.Aborted) { asks += po.StageAsks; hits += po.RecoverHits; Core.end_duel(p); continue; }
            var snap = new byte[Core.snapshot_size(p)];
            fixed (byte* sp = snap) Core.snapshot_save(p, sp);
            ulong hashAtSnap = po.Hash; int respAtSnap = po.Responses; int logAtSnap = po.ResponseLog.Count; var sel = po.LastSelect;
            po.Run(4000, 40);
            asks += po.StageAsks; hits += po.RecoverHits;
            if (po.Aborted) { skipped++; Core.end_duel(p); continue; }
            ulong hashA = po.Hash; int respA = po.Responses; var logA = new List<byte[]>(po.ResponseLog);

            fixed (byte* sp = snap) Core.snapshot_load(p, sp);
            new Playout(p, 4242 + i, buf, resp) { LastSelect = sel }.Run(4000, 40);   // divergent branch
            fixed (byte* sp = snap) Core.snapshot_load(p, sp);
            var po2 = new Playout(p, 0, buf, resp) { Hash = hashAtSnap, LastSelect = sel, Responses = respAtSnap };
            po2.SetReplay(logA, logAtSnap);
            po2.Run(4000, 40);
            tested++;
            if (po2.Hash == hashA && po2.Responses == respA) matched++;
            else Console.WriteLine($"  MISMATCH duel {i}: A resp={respA} B resp={po2.Responses} {po2.AbortReason}");
            Core.end_duel(p);
        }
        Console.WriteLine($"stage loaded mid-duel: {loadOk}/{duels}   Stage.Ask prompts: {asks}   Stage.Notify callbacks: {Host.Notifies - notifiesBefore}   recover-by-DuelCtx.love: {hits}");
        Console.WriteLine($"snapshot with stage loaded: {matched}/{tested} byte-identical (skipped {skipped} capped)   core errors: {Host.CoreErrors}");
    }

    static void RunPlayouts(List<(List<uint>, List<uint>)> decks, byte* buf, byte* resp, int count)
    {
        Host.QuietLog = true;
        int ended = 0, aborted = 0; long responses = 0, turns = 0, retries = 0;
        var reasons = new Dictionary<string, int>();
        double createMs = 0, playMs = 0;
        for (int i = 0; i < count; i++)
        {
            var sw = Stopwatch.StartNew();
            var d0 = decks[(i * 7) % decks.Count]; var d1 = decks[(i * 13 + 5) % decks.Count];
            IntPtr p = Playout.NewDeckDuel((uint)(1000 + i), d0, d1);
            createMs += sw.Elapsed.TotalMilliseconds; sw.Restart();
            var po = new Playout(p, i, buf, resp);
            po.Run(4000, 40);
            playMs += sw.Elapsed.TotalMilliseconds;
            if (po.Aborted) { aborted++; reasons[po.AbortReason.Split(' ')[0] + " " + (po.AbortReason.Contains("message") ? po.AbortReason : "")] = reasons.GetValueOrDefault(po.AbortReason.Split(' ')[0] + " " + (po.AbortReason.Contains("message") ? po.AbortReason : "")) + 1; }
            else ended++;
            responses += po.Responses; turns += po.Turns; retries += po.Retries;
            Core.end_duel(p);
        }
        Console.WriteLine($"playouts={count} ended={ended} aborted={aborted} coreErrors={Host.CoreErrors}");
        foreach (var kv in reasons) Console.WriteLine($"  abort: {kv.Key} x{kv.Value}");
        Console.WriteLine($"avg create+decks: {createMs / count:F2} ms   avg playout: {playMs / count:F1} ms   turns/duel: {turns / (double)count:F1}");
        Console.WriteLine($"responses: {responses}  retries: {retries}  => {playMs * 1000 / responses:F1} us per response (process+parse+choose)");
    }

    static void RunSnapshot(List<(List<uint>, List<uint>)> decks, byte* buf, byte* resp, int count)
    {
        Host.QuietLog = true;
        int matched = 0, tested = 0, skippedAborted = 0; double saveUs = 0, loadUs = 0; long bytes = 0; int ops = 0;
        for (int i = 0; i < count; i++)
        {
            var d0 = decks[(i * 7) % decks.Count]; var d1 = decks[(i * 13 + 5) % decks.Count];
            IntPtr p = Playout.NewDeckDuel((uint)(1000 + i), d0, d1);
            var po = new Playout(p, i, buf, resp);
            int k = 20 + (i % 5) * 15;
            po.Run(4000, 40, k);
            if (po.Ended || po.Aborted) { Core.end_duel(p); continue; }

            int size = Core.snapshot_size(p);
            var snap = new byte[size];
            var sw = Stopwatch.StartNew();
            fixed (byte* sp = snap) Core.snapshot_save(p, sp);
            saveUs += sw.Elapsed.TotalMilliseconds * 1000; bytes += size;
            ulong hashAtSnap = po.Hash; int respAtSnap = po.Responses;
            int logAtSnap = po.ResponseLog.Count;
            var selAtSnap = po.LastSelect;

            po.Run(4000, 40);                                 // continue to the end (A)
            if (po.Aborted) { skippedAborted++; Core.end_duel(p); continue; }   // capped runs end with an unprocessed response
            ulong hashA = po.Hash; int respA = po.Responses;
            var logA = new List<byte[]>(po.ResponseLog);

            sw.Restart();
            fixed (byte* sp = snap) Core.snapshot_load(p, sp);
            loadUs += sw.Elapsed.TotalMilliseconds * 1000; ops++;

            // divergent branch: different random choices from the same point, then restore again
            var pd = new Playout(p, 7777 + i, buf, resp) { LastSelect = selAtSnap };
            pd.Run(4000, 40);
            fixed (byte* sp = snap) Core.snapshot_load(p, sp);

            var po2 = new Playout(p, 999, buf, resp) { Hash = hashAtSnap, LastSelect = selAtSnap };
            po2.Responses = respAtSnap;
            po2.SetReplay(logA, logAtSnap);
            po2.Run(4000, 40);                                // replay the same responses (B)
            tested++;
            bool same = po2.Hash == hashA && po2.Responses == respA;
            if (same) matched++;
            else Console.WriteLine($"  MISMATCH duel {i}: A resp={respA} B resp={po2.Responses} abortB={po2.AbortReason}");
            Core.end_duel(p);
        }
        Console.WriteLine($"snapshot determinism: {matched}/{tested} replays byte-identical after restore (skipped {skippedAborted} capped runs)");
        Console.WriteLine($"snapshot size avg {bytes / Math.Max(1, ops) / 1024} KB   save {saveUs / Math.Max(1, ops):F0} us   restore {loadUs / Math.Max(1, ops):F0} us");
    }

    static void RunThreads(List<(List<uint>, List<uint>)> decks, int count)
    {
        Host.QuietLog = true;
        // sequential reference
        var refHash = new ulong[count];
        RunRange(decks, 0, count, refHash);
        var parHash = new ulong[count];
        var sw = Stopwatch.StartNew();
        var threads = new List<Thread>();
        int workers = 4;
        for (int w = 0; w < workers; w++)
        {
            int ww = w;
            var t = new Thread(() => RunRange(decks, ww, count, parHash, workers), 16 * 1024 * 1024);
            threads.Add(t); t.Start();
        }
        foreach (var t in threads) t.Join();
        double par = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        RunRange(decks, 0, count, new ulong[count]);
        double seq = sw.Elapsed.TotalMilliseconds;
        int same = 0; for (int i = 0; i < count; i++) if (refHash[i] == parHash[i]) same++;
        Console.WriteLine($"threads: {same}/{count} parallel playouts identical to sequential   seq {seq:F0} ms  par({workers}) {par:F0} ms");
    }

    static void RunRange(List<(List<uint>, List<uint>)> decks, int start, int count, ulong[] hashes, int step = 1)
    {
        byte* buf = (byte*)Marshal.AllocHGlobal(0x100000);
        byte* resp = (byte*)Marshal.AllocHGlobal(256);
        for (int i = start; i < count; i += step)
        {
            var d0 = decks[(i * 7) % decks.Count]; var d1 = decks[(i * 13 + 5) % decks.Count];
            IntPtr p = Playout.NewDeckDuel((uint)(1000 + i), d0, d1);
            var po = new Playout(p, i, buf, resp);
            po.Run(4000, 40);
            hashes[i] = po.Hash;
            Core.end_duel(p);
        }
    }
}
