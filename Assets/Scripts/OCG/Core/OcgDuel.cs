using System;
using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    // One ocgcore duel. Not thread-safe: drive each duel from one thread at a time (different duels may run on
    // different threads in parallel).
    public sealed class OcgDuel : IDisposable
    {
        public const int MasterRule2020 = 5;

        public IntPtr Handle { get; private set; }

        // Messages produced by the last Process() call: Buffer[0 .. Length).
        public byte[] Buffer { get; private set; } = new byte[4096];
        public int Length { get; private set; }
        public bool Waiting { get; private set; }
        public bool Ended { get; private set; }

        // Tracked from NEW_TURN / NEW_PHASE (the query API does not report them).
        public int Turn { get; private set; }
        public int TurnPlayer { get; private set; }
        public int Phase { get; private set; }

        // Era.Get(key, player, code): live values come from EraSource. Every value read is appended to EraLog in read
        // order; a saved duel stores EraLog with its replay log and feeds it back through ReplayEra, so a rebuilt duel
        // sees the same values even if the game state changed since.
        public Func<string, int, uint, int> EraSource;
        internal OcgLibrary.CardRow[] DuelistRows;
        public readonly List<int> EraLog = new List<int>();
        List<int> eraReplay;

        readonly byte[] response = new byte[OcgNative.ResponseSize];

        OcgDuel(IntPtr handle)
        {
            Handle = handle;
            OcgLibrary.Register(this);
        }

        public static OcgDuel Create(uint seed) => new OcgDuel(OcgNative.create_duel(seed));

        public void ReplayEra(List<int> values) { eraReplay = values; }

        internal int ReadEra(string key, int player, uint code)
        {
            int value;
            if (eraReplay != null && EraLog.Count < eraReplay.Count) value = eraReplay[EraLog.Count];
            else value = EraSource != null ? EraSource(key, player, code) : 0;
            EraLog.Add(value);
            return value;
        }

        public void SetPlayer(int player, int lp, int startHand, int drawCount)
            => OcgNative.set_player_info(Handle, player, lp, startHand, drawCount);

        public void AddCard(uint code, int owner, int player, byte location, int sequence, byte position)
        {
            using var scope = new OcgLibrary.CardScope(DuelistRows);
            OcgNative.new_card(Handle, code, (byte)owner, (byte)player, location, (byte)sequence, position);
        }

        // Deck cards in list order (index 0 ends up at the bottom; the core draws from the end).
        public void AddDeck(int player, uint[] main, uint[] extra)
        {
            foreach (var code in main) AddCard(code, player, player, OcgLocation.Deck, 0, OcgPosition.FaceDownDefense);
            if (extra != null)
                foreach (var code in extra) AddCard(code, player, player, OcgLocation.Extra, 0, OcgPosition.FaceDownDefense);
        }

        public void Start(int rule = MasterRule2020, uint options = 0)
        {
            using var scope = new OcgLibrary.CardScope(DuelistRows);
            OcgNative.start_duel(Handle, ((uint)rule << 16) | (options & 0xffff));
        }

        // Loads a script into this duel's Lua state (puzzle setup, stage scripts, generated DuelCtx). Safe mid-duel.
        public bool LoadScript(string name)
        {
            using var scope = new OcgLibrary.CardScope(DuelistRows);
            return OcgNative.preload_script(Handle, name) != 0;
        }

        // Runs until the core produces messages, waits for a response, or ends.
        public void Process()
        {
            using var scope = new OcgLibrary.CardScope(DuelistRows);
            uint result = OcgNative.process(Handle);
            int len = (int)(result & OcgNative.ProcessorBufferLen);
            if (len > Buffer.Length) Buffer = new byte[Math.Max(len, Buffer.Length * 2)];
            Length = len > 0 ? OcgNative.get_message(Handle, Buffer) : 0;
            Waiting = (result & OcgNative.ProcessorWaiting) != 0;
            Ended = (result & OcgNative.ProcessorEnd) != 0;
            TrackTurn();
        }

        void TrackTurn()
        {
            var b = Buffer;
            int o = 0;
            while (o < Length)
            {
                int len = OcgMsg.Length(b, o);
                if (len <= 0) return;
                if (b[o] == OcgMsg.NewTurn) { Turn++; TurnPlayer = b[o + 1]; }
                else if (b[o] == OcgMsg.NewPhase) Phase = b[o + 1] | (b[o + 2] << 8);
                o += len;
            }
        }

        public void Respond(int value) => OcgNative.set_responsei(Handle, value);

        public void Respond(OcgReply reply)
        {
            if (reply.IsBytes) Respond(reply.Bytes, reply.Bytes.Length);
            else Respond(reply.Value);
        }

        public void Respond(byte[] bytes, int count)
        {
            Array.Clear(response, 0, response.Length);
            Array.Copy(bytes, response, Math.Min(count, response.Length));
            OcgNative.set_responseb(Handle, response);
        }

        // Full duel state. Restore only into the same duel (the snapshot holds absolute addresses).
        // Layout: the core's arena bytes (their length is the first 8 bytes, arena_state.top), then a 16-byte
        // trailer with the C#-side turn / turn player / phase / EraLog length. The core ignores bytes past its own length.
        const int TrailerSize = 16;

        public int SnapshotSize => OcgNative.snapshot_size(Handle) + TrailerSize;

        public byte[] SaveSnapshot(byte[] reuse = null)
        {
            int size = OcgNative.snapshot_size(Handle);
            byte[] buf = reuse != null && reuse.Length >= size + TrailerSize ? reuse : new byte[size + TrailerSize];
            OcgNative.snapshot_save(Handle, buf);
            WriteInt(buf, size, Turn);
            WriteInt(buf, size + 4, TurnPlayer);
            WriteInt(buf, size + 8, Phase);
            WriteInt(buf, size + 12, EraLog.Count);
            return buf;
        }

        public void LoadSnapshot(byte[] snapshot)
        {
            OcgNative.snapshot_load(Handle, snapshot);
            int size = (int)BitConverter.ToInt64(snapshot, 0);
            Turn = BitConverter.ToInt32(snapshot, size);
            TurnPlayer = BitConverter.ToInt32(snapshot, size + 4);
            Phase = BitConverter.ToInt32(snapshot, size + 8);
            int eraCount = BitConverter.ToInt32(snapshot, size + 12);
            if (EraLog.Count > eraCount) EraLog.RemoveRange(eraCount, EraLog.Count - eraCount);
            Length = 0;     // Waiting / Ended refresh on the next Process()
        }

        // Like a snapshot, for searches that save and load often: states share their unchanged memory pages inside
        // the core, so both only cost what differs. Valid for this duel only, until freed or the duel is disposed.
        public sealed class State
        {
            internal IntPtr Handle;
            internal byte[] Bytes;          // full snapshot instead, with an ocgcore.dll older than state_save
            internal int Turn, TurnPlayer, Phase, EraCount;
        }

        static bool statesMissing;

        public State SaveState()
        {
            var s = new State { Turn = Turn, TurnPlayer = TurnPlayer, Phase = Phase, EraCount = EraLog.Count };
            if (!statesMissing)
            {
                try { s.Handle = OcgNative.state_save(Handle); return s; }
                catch (EntryPointNotFoundException) { statesMissing = true; }
            }
            s.Bytes = SaveSnapshot();
            return s;
        }

        public void LoadState(State s)
        {
            if (s.Bytes != null) { LoadSnapshot(s.Bytes); return; }
            OcgNative.state_load(Handle, s.Handle);
            Turn = s.Turn;
            TurnPlayer = s.TurnPlayer;
            Phase = s.Phase;
            if (EraLog.Count > s.EraCount) EraLog.RemoveRange(s.EraCount, EraLog.Count - s.EraCount);
            Length = 0;     // Waiting / Ended refresh on the next Process()
        }

        public void FreeState(State s)
        {
            if (s.Handle != IntPtr.Zero && Handle != IntPtr.Zero) OcgNative.state_free(Handle, s.Handle);
            s.Handle = IntPtr.Zero;
            s.Bytes = null;
        }

        static void WriteInt(byte[] b, int o, int v)
        {
            b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24);
        }

        // Fog of war for bot searches: replaces what `viewer` (core player) cannot know with placeholders, shuffles
        // viewer's deck, reseeds the RNG. Only on a search copy or inside a snapshot that is restored afterwards.
        public void MaskHidden(int viewer, uint seed) => OcgNative.mask_hidden(Handle, (byte)viewer, seed);

        public int QueryFieldInfo(byte[] buf) => OcgNative.query_field_info(Handle, buf);

        public int QueryFieldCard(int player, byte location, uint flags, byte[] buf)
        {
            using var scope = new OcgLibrary.CardScope(DuelistRows);
            return OcgNative.query_field_card(Handle, (byte)player, location, flags, buf, 0);
        }

        public void Dispose()
        {
            if (Handle == IntPtr.Zero) return;
            OcgLibrary.Unregister(Handle);
            OcgNative.end_duel(Handle);
            Handle = IntPtr.Zero;
        }
    }
}
