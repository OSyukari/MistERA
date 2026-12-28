using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MistEra.Duels.Ocg
{
    // Passive takes no optional action (the deck builder's test hand opponent). New levels go last: saves store the value.
    public enum OcgBotLevel { Simple, Easy, Medium, Passive }
    public enum OcgResponseMode { Auto = 0, On = 1, Off = 2 }

    // A logged duel event. Seat is the table seat (0 = the human's side), not the core player. Text: Stage.Notify id.
    public struct OcgLogEntry
    {
        public byte Kind;           // OcgMsg id
        public int Seat;            // -1 when not tied to a seat
        public uint Code;           // card involved, 0 when none
        public int Value;           // amount / count / phase / reason
        public string Text;
        public int Turn;
        // Event-time snapshots, already filtered for the human. Controllers here are table seats.
        // A zero location means no card (e.g. a direct attack), a zero code means unknown.
        public OcgCardRef From, To;
        public uint Reason, Description;
        public uint[] Cards;        // visible draw identities, null when the entire draw was private
        public int DefenderValue;   // Battle: opposing ATK/DEF used against Value
        public int Group, Link;     // one-based index of the chain root in Log and chain link number
        public bool Child;
        // One immutable snapshot per public chain link. Keep the larger descriptor
        // out of movement entries and never serialize native effect identities.
        [NonSerialized] internal LinkEffect Effect;
        internal sealed class LinkEffect
        {
            internal readonly OcgEffectInfo Info;
            internal LinkEffect(OcgEffectInfo info) => Info = info;
        }
    }

    // The latest event a trigger can answer. Kind: OcgMsg id; From / To / Position / Reason: Move only; Value: amount or phase.
    public struct OcgEventInfo
    {
        public byte Kind;
        public int Seat;
        public uint Code;
        public byte From, To, Position;
        public uint Reason;
        public int Value;
    }

    // Runs one core duel for the table: processes messages, answers bot seats with OcgSimpleBot, and stops at prompts
    // for human seats. Seats are table seats; the seat that moves first plays as core player 0.
    public sealed class OcgDuelHost : IDisposable
    {
        public readonly OcgDuel Duel;
        public readonly OcgBoard Board = new OcgBoard();
        public readonly OcgPrompt Prompt = new OcgPrompt();
        public readonly List<OcgLogEntry> Log = new List<OcgLogEntry>();
        // The core's trigger yes/no prompt does not say which event raised it, so the board names the latest one
        // (as ygopro's event string does).
        public OcgEventInfo LastEvent;
        OcgEventInfo summoning;
        public readonly List<OcgReply> Replies = new List<OcgReply>();    // every reply sent, in order (replay log)
        public readonly List<OcgDebugOp> DebugOps = new List<OcgDebugOp>();
        public int DebugVersion { get; private set; }
        public readonly bool[] Bot = new bool[2];
        public readonly int FirstSeat;

        public bool Finished { get; private set; }
        public int Winner { get; private set; } = -1;     // seat, 2 = draw, -1 = none yet
        // Record the result immediately, but leave battle triggers and their prompts playable.
        public int FirstWinner { get; private set; } = -1;
        bool inDamageStep, battleVictoryDeferred;
        // HINT_EVENT 40..44 distinguish Damage Step windows even with empty timing masks.
        public uint DamageStepHint { get; private set; }
        public int AttackLogIndex { get; private set; } = -1;
        public bool AttackReplay { get; private set; }
        const byte LpVictory = 1;
        bool nephilimFightBack;
        public bool VictoryPending { get; private set; }
        public int WinReason { get; private set; }
        public string Error { get; private set; }         // set when the duel had to stop (stuck bot, engine error)
        public int Retries { get; private set; }          // core rejections of the current prompt

        public bool HasPrompt { get; private set; }
        public byte[] PromptBytes => promptBytes;     // raw message of the current prompt (do not modify)
        public int PromptSeat => CoreToSeat(Prompt.Player);
        public bool AwaitingHuman => !Finished && !VictoryPending && HasPrompt && !Bot[PromptSeat];

        public event Action Changed;
        public event Action<OcgLogEntry> Logged;
        // Fired on committed moves for Stage.Notify (text, table seat, raw int params). Not invoked during bot previews.
        public event Action<string, int, int[]> StageNotified;

        // Table metadata carried into saves (set by the table that starts the duel).
        public bool Practice;
        // The deck builder's test hand duel: never saved, discarded when its board closes.
        public bool Transient;
        public int OpponentRefId = -1;
        public string OpponentName;
        public string FirstModule, SecondModule;
        public Dictionary<int, string> Art;

        // Restore: the save this host was rebuilt from, and whether the rebuild failed to reach the saved board.
        public OcgDuelSave RestoredFrom { get; private set; }
        public bool RestoreFailed { get; private set; }

        const int MaxRetries = 300;
        readonly List<uint> announceCodes = new List<uint>();
        readonly uint seed;
        readonly uint[][] mains, extras;
        internal int InitialDeckCount(int seat, bool extra) => (extra ? extras : mains)[seat].Length;
        internal IEnumerable<int> InitialDeckCodes(int seat)
        {
            foreach (uint code in mains[seat]) yield return (int)code;
            foreach (uint code in extras[seat]) yield return (int)code;
        }
        // Set only by the live creation path. Restored hosts never replay their journal.
        internal bool OpeningPending;
        readonly int lp, startHand, drawCount;
        // Optional by seat: a starting hand size, and cards placed on top of the shuffled deck (first drawn first).
        readonly int[] startHands;
        readonly uint[][] topCards;
        List<OcgReply> replay;
        int replayPos;
        List<OcgDebugOp> replayDebug;
        int replayDebugPos;
        readonly List<int> notifyValues = new List<int>();
        // Lua emits five integers per participant in chunks before the matching duel event.
        // Keep these private to the synchronous callback, outside history and replay.
        readonly List<int> eventCards = new List<int>();
        internal int[] CopyEventCards() => eventCards.ToArray();
        readonly Dictionary<int, OcgCardHints> cardHints = new Dictionary<int, OcgCardHints>();
        byte[] promptBytes = new byte[0];
        int actionsThisTurn, actionTurn;

        static int HintKey(byte corePlayer, byte location, byte sequence) => (corePlayer << 16) | (location << 8) | sequence;

        public OcgCardHints GetCardHints(int seat, byte location, int sequence)
        {
            if (sequence < 0 || sequence > 255) return null;
            return cardHints.TryGetValue(HintKey((byte)SeatToCore(seat), location, (byte)sequence), out var hints) && !hints.IsEmpty
                ? hints : null;
        }

        // A card can run on the core when its stats exist and it has a script (Normal non-Pendulum monsters need none).
        public static bool Supports(uint code)
        {
            if (!OcgLibrary.TryGetCard(code, out var row)) return false;
            const uint TypeNormal = 0x10, TypePendulum = 0x1000000;
            if ((row.type & TypeNormal) != 0 && (row.type & TypePendulum) == 0) return true;
            // Alternate artworks (alias within 20 of the code) run the original card's script, like the core does.
            uint script = row.alias != 0 && Math.Abs((long)code - row.alias) <= 20 ? row.alias : code;
            return OcgLibrary.ScriptExists(script);
        }

        public static bool Supports(IEnumerable<uint> codes, List<uint> unsupported = null)
        {
            bool all = true;
            foreach (var code in codes)
                if (!Supports(code)) { all = false; unsupported?.Add(code); }
            return all;
        }

        // Card genders for this duel (card code -> OcgEraCards.Gender*), read from the linked characters at duel start
        // (catalog gender when none is linked). Fixed for the duel; card effects change gender on top (era.lua).
        public const int DuelistAvatarSeat0 = 100068, DuelistAvatarSeat1 = 100069;
        public readonly Dictionary<int, int> Genders;
        public readonly Dictionary<int, int> OpponentGenders;
        public readonly Dictionary<int, string> CharacterBaseIds;
        public readonly int[] DuelistCodes;
        public readonly bool[] DuelistHasPenis;
        readonly McDuelistStats[] mcStats;
        readonly int[] lastDuelistStats = new int[2];
        public readonly bool Dark;
        static int genderScriptSerial;

        // These are player flags, independent of counters on any monster with the
        // same code. The last three display IDs keep distinct script-local pools
        // separate without changing the core counter namespace.
        const string DuelistQuery = @"
local g=EraGenderTable and EraGenderTable[code] or 0
local values={g,Duel.GetFlagEffectLabel(p,99631) or 0,Duel.GetFlagEffectLabel(p,79606) or 0}
local function counter(flag,kind)
    local n=Duel.GetFlagEffectLabel(p,flag) or 0
    if n>0 then
        values[#values+1]=kind
        values[#values+1]=n
    end
end
counter(179680,0x1e08)
counter(0x1e02,0x1e02)
counter(0x1e0b,0x1e0b)
counter(79613,0xf101)
counter(79859,0xf102)
counter(39620,0xf103)
for _,id in ipairs({EFFECT_CANNOT_DRAW,EFFECT_REVERSE_DAMAGE,EFFECT_REVERSE_RECOVER,
    EFFECT_SKIP_DP,EFFECT_SKIP_SP,EFFECT_SKIP_M1,EFFECT_SKIP_BP,EFFECT_SKIP_M2,EFFECT_CANNOT_BP,EFFECT_SKIP_TURN}) do
    if Duel.IsPlayerAffectedByEffect(p,id) then
        values[#values+1]=0
        values[#values+1]=id
    end
end
Debug.Message('era_duelist:'..table.concat(values,','))";

        (int replies, int debug, int seat) duelistKey;
        OcgDuelistInfo duelistInfo;

        public OcgDuelistInfo DuelistSnapshot(int seat)
        {
            if ((uint)seat > 1 || !HasPrompt || Finished || VictoryPending || PlanPending || Duel.Handle == IntPtr.Zero) return null;
            var key = (Replies.Count, DebugVersion, seat);
            if (duelistInfo != null && duelistKey == key) return duelistInfo;
            int player = SeatToCore(seat);
            uint code = (uint)DuelistCodes[seat];
            if (code == 0) code = (uint)(seat == 0 ? DuelistAvatarSeat0 : DuelistAvatarSeat1);
            var row = Duel.DuelistRows != null ? Duel.DuelistRows[seat] : default;
            if (row.code != code && !OcgLibrary.TryGetCard(code, out row)) return null;
            int stats = lastDuelistStats[seat];
            int attack = stats == 0 ? row.atk : stats & 0xffff;
            uint level = stats == 0 ? row.level & 0xff : (uint)(stats >> 16) & 0xff;
            bool link = (row.type & OcgEraCards.TypeLink) != 0;
            bool xyz = (row.type & OcgEraCards.TypeXyz) != 0;
            var info = new OcgDuelistInfo {
                Code = code, CurrentCode = code, Controller = (byte)player, Owner = player,
                Position = OcgPosition.FaceUpAttack, Type = row.type, Attribute = row.attribute, Race = row.race,
                Attack = attack, BaseAttack = attack, Defense = link ? 0 : row.def, BaseDefense = link ? 0 : row.def,
                Level = xyz || link ? 0 : level, Rank = xyz ? level : 0, Link = link ? level : 0,
                LinkMarker = link ? (uint)row.def : 0, LeftScale = row.level >> 24, RightScale = (row.level >> 16) & 0xff
            };
            const string prefix = "era_duelist:";
            bool received = false;
            void Read(IntPtr handle, string message)
            {
                if (handle != Duel.Handle || !message.StartsWith(prefix, StringComparison.Ordinal)) return;
                var fields = message.Substring(prefix.Length).Split(',');
                if (fields.Length < 3 || fields.Length % 2 != 1 || !int.TryParse(fields[0], out info.Gender) ||
                    !int.TryParse(fields[1], out info.HypnosisStage) || !int.TryParse(fields[2], out info.CountdownTurns)) return;
                for (int i = 3; i < fields.Length; i += 2)
                {
                    if (!ushort.TryParse(fields[i], out ushort kind) || !ushort.TryParse(fields[i + 1], out ushort value)) return;
                    if (kind == 0) info.PlayerEffects.Add(value);
                    else info.Counters.Add(kind | ((uint)value << 16));
                }
                received = true;
            }
            string name = "era_inspect_" + System.Threading.Interlocked.Increment(ref genderScriptSerial) + ".lua";
            OcgLibrary.SetVirtualScript(name, $"local p,code={player},{code}\n" + DuelistQuery);
            OcgLibrary.Notify += Read;
            try { if (!Duel.LoadScript(name) || !received) return null; }
            finally
            {
                OcgLibrary.Notify -= Read;
                OcgLibrary.RemoveVirtualScript(name);
            }
            duelistKey = key;
            return duelistInfo = info;
        }

        // QUERY_OWNER describes the physical host. A stored character and each
        // Xyz material can belong to different duelists. Read these only for
        // cards that need them, once per prompt, outside the simulation.
        readonly Dictionary<(int seat, byte location, int sequence), int[]> representedOwners = new();
        readonly Dictionary<(int seat, byte location, int sequence), int> copiedGenders = new();
        (int replies, int debug) representedAt;

        public bool TryCopiedGender(int seat, byte location, int sequence, out int gender)
        {
            gender = 0;
            return representedAt == (Replies.Count, DebugVersion) &&
                copiedGenders.TryGetValue((seat, location, sequence), out gender);
        }

        public int[] RepresentedOwners(int seat, byte location, int sequence, int materials)
        {
            if ((uint)seat > 1 || !HasPrompt || Finished || VictoryPending || PlanPending || Duel.Handle == IntPtr.Zero)
                return null;
            if (representedAt != (Replies.Count, DebugVersion))
            {
                representedOwners.Clear();
                copiedGenders.Clear();
                representedAt = (Replies.Count, DebugVersion);
            }
            var key = (seat, location, sequence);
            if (representedOwners.TryGetValue(key, out var owners)) return owners;
            owners = new int[2 + materials];
            Array.Fill(owners, -1);
            const string prefix = "era_owners:";
            void Read(IntPtr handle, string message)
            {
                if (handle != Duel.Handle || !message.StartsWith(prefix, StringComparison.Ordinal)) return;
                var fields = message.Substring(prefix.Length).Split(',');
                if (fields.Length == 2 && fields[0] == "gender" && int.TryParse(fields[1], out int gender))
                {
                    copiedGenders[key] = gender;
                    return;
                }
                if (fields.Length == 2 && int.TryParse(fields[0], out int index) && (uint)index < owners.Length &&
                    int.TryParse(fields[1], out int player) && (uint)player <= 1)
                    owners[index] = CoreToSeat(player);
            }
            string name = "era_owners_" + System.Threading.Interlocked.Increment(ref genderScriptSerial) + ".lua";
            string query = $"local c=Duel.GetFieldCard({SeatToCore(seat)},{location},{sequence})\n" + @"
if not c then return end
local function read(i,x)
    local owner=Era and Era.OriginOwner and Era.OriginOwner(x) or x:GetOwner()
    Debug.Message('era_owners:'..i..','..owner)
end
read(0,c)
if ERA_FLAG_COPIED_GENDER and c:GetFlagEffect(ERA_FLAG_COPIED_GENDER)>0 then
    Debug.Message('era_owners:gender,'..Era.Gender(c))
end
if Era and Era.OriginCode2 and Era.OriginCode2(c)>0 then Debug.Message('era_owners:1,'..Era.OriginOwner2(c)) end
if c:GetOverlayCount()>0 then
    for x in aux.Next(c:GetOverlayGroup()) do read(2+x:GetSequence(),x) end
end";
            OcgLibrary.SetVirtualScript(name, query);
            OcgLibrary.Notify += Read;
            try { if (!Duel.LoadScript(name)) return null; }
            finally
            {
                OcgLibrary.Notify -= Read;
                OcgLibrary.RemoveVirtualScript(name);
            }
            representedOwners[key] = owners;
            return owners;
        }

        // Query the committed core only at a prompt. Debug output is synchronous and
        // does not enqueue a Stage notification or advance the replay stream.
        (int replies, int debug, int seat, byte location, int sequence) touchKey;
        int[] touchRecords;
        int touchOwner = -1;

        public IReadOnlyList<int> TouchSnapshot(int seat, byte location, int sequence, bool refresh = false)
            => TouchSnapshot(seat, location, sequence, out _, refresh);

        public IReadOnlyList<int> TouchSnapshot(int seat, byte location, int sequence, out int ownerSeat, bool refresh = false)
        {
            ownerSeat = -1;
            if ((uint)seat > 1 || !HasPrompt || Finished || VictoryPending || PlanPending || Duel.Handle == IntPtr.Zero) return null;
            var player = Board.Players[SeatToCore(seat)];
            var slots = location == OcgLocation.MZone ? player.MZone :
                location == OcgLocation.SZone ? player.SZone : null;
            if (slots == null || (uint)sequence >= slots.Length || slots[sequence]?.FaceUp != true) return null;
            var key = (Replies.Count, DebugVersion, seat, location, sequence);
            if (!refresh && touchKey == key && touchRecords != null)
            {
                ownerSeat = touchOwner;
                return touchRecords.Length == 0 ? null : touchRecords;
            }

            const string prefix = "era_touch:";
            var records = new List<int>(5);
            bool invalid = false;
            void Read(IntPtr handle, string message)
            {
                if (handle != Duel.Handle || !message.StartsWith(prefix, StringComparison.Ordinal)) return;
                var fields = message.Substring(prefix.Length).Split(',');
                if (fields.Length != 5) { invalid = true; return; }
                foreach (string field in fields)
                {
                    if (!int.TryParse(field, out int value)) { invalid = true; return; }
                    records.Add(value);
                }
            }
            string name = "era_touch_" + System.Threading.Interlocked.Increment(ref genderScriptSerial) + ".lua";
            OcgLibrary.SetVirtualScript(name, $"if Era and Era.TouchSnapshot then local c=Duel.GetFieldCard({SeatToCore(seat)},{location},{sequence}) if c and c:IsFaceup() and c:IsHasEffect(EFFECT_ERA_TOUCH) then Era.TouchSnapshot(c) end end");
            OcgLibrary.Notify += Read;
            try { if (!Duel.LoadScript(name)) return null; }
            finally
            {
                OcgLibrary.Notify -= Read;
                OcgLibrary.RemoveVirtualScript(name);
            }
            if (invalid || (records.Count > 0 && records[0] != 0)) return null;
            touchKey = key;
            touchRecords = records.ToArray();
            ownerSeat = touchOwner = touchRecords.Length > 0 ? RecordOwner(touchRecords[3]) : -1;
            if (touchRecords.Length > 0) touchRecords[3] &= 0xffffff;
            return touchRecords.Length == 0 ? null : touchRecords;
        }

        // mains / extras are indexed by seat. Decks are shuffled here with the seed (the core does not shuffle on start).
        public OcgDuelHost(uint seed, uint[][] mains, uint[][] extras, int firstSeat, bool bot0, bool bot1,
            int lp = 8000, int startHand = 5, int drawCount = 1, Dictionary<int, int> genders = null, bool dark = false,
            int[] duelistCodes = null, int[] startHands = null, uint[][] topCards = null,
            OcgLibrary.CardRow[] duelistRows = null, bool[] duelistHasPenis = null, McDuelistStats[] mcStats = null,
            Dictionary<int, string> characterBaseIds = null, Dictionary<int, int> opponentGenders = null)
        {
            this.startHands = startHands;
            this.topCards = topCards;
            Genders = genders == null ? GenderTable(mains[0].Concat(mains[1]).Concat(extras[0]).Concat(extras[1]), null)
                : new Dictionary<int, int>(genders);
            OpponentGenders = opponentGenders == null ? null : new Dictionary<int, int>(opponentGenders);
            if (genders != null) OcgLibrary.AddGeneratedGenders(Genders, null);
            if (OpponentGenders != null) OcgLibrary.AddGeneratedGenders(OpponentGenders, null);
            CharacterBaseIds = characterBaseIds;
            DuelistCodes = duelistCodes != null && duelistCodes.Length >= 2 ? new[] { duelistCodes[0], duelistCodes[1] } : new int[2];
            DuelistHasPenis = duelistHasPenis?.Length == 2 ? (bool[])duelistHasPenis.Clone() : new bool[2];
            this.mcStats = mcStats?.Length == 2 ? (McDuelistStats[])mcStats.Clone() : new McDuelistStats[2];
            Dark = dark;
            FirstSeat = firstSeat;
            Bot[0] = bot0;
            Bot[1] = bot1;
            this.seed = seed;
            this.mains = mains;
            this.extras = extras;
            this.lp = lp;
            this.startHand = startHand;
            this.drawCount = drawCount;
            Duel = OcgDuel.Create(seed);
            if (duelistRows?.Length == 2)
                Duel.DuelistRows = (OcgLibrary.CardRow[])duelistRows.Clone();
            var rng = new Random((int)seed);
            for (int seat = 0; seat < 2; seat++)
            {
                int player = SeatToCore(seat);
                int hand = startHands != null && seat < startHands.Length ? startHands[seat] : startHand;
                Duel.SetPlayer(player, lp, hand, drawCount);
                var main = (uint[])mains[seat].Clone();
                for (int i = main.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); uint t = main[i]; main[i] = main[j]; main[j] = t; }
                if (topCards != null && seat < topCards.Length && topCards[seat] != null) StackTop(main, topCards[seat]);
                Duel.AddDeck(player, main, extras[seat]);
                foreach (var c in mains[seat]) announceCodes.Add(c);
            }
            Duel.Start();
            LoadGenders();
            if (Dark) LoadDarkMode();
        }

        // Moves one copy of each top card to the end of the shuffled deck, where the core draws first.
        // Codes the deck does not hold are skipped.
        static void StackTop(uint[] main, uint[] top)
        {
            var rest = new List<uint>(main);
            var found = new List<uint>(top.Length);
            foreach (uint code in top)
                if (rest.Remove(code)) found.Add(code);
            for (int i = found.Count - 1; i >= 0; i--) rest.Add(found[i]);
            rest.CopyTo(main);
        }

        void LoadDarkMode()
        {
            const string name = "era_dark_duel_intercept.lua";
            OcgLibrary.SetVirtualScript(name, "Duel.SetWinIntercept(true)");
            Duel.LoadScript(name);
        }

        // Serves the gender table, ERA card table, and global material-event hook to era.lua before the first step.
        void LoadGenders()
        {
            var sb = new System.Text.StringBuilder("EraGenderTable={");
            foreach (var kv in Genders) sb.Append('[').Append(kv.Key).Append("]=").Append(kv.Value).Append(',');
            if (OpponentGenders != null)
            {
                sb.Append("}\nEraOpponentGenderTable={");
                foreach (var kv in OpponentGenders) sb.Append('[').Append(kv.Key).Append("]=").Append(kv.Value).Append(',');
            }
            sb.Append("}\nEraCardTable={");
            OcgLibrary.AppendGeneratedEraCards(sb);
            var seen = new HashSet<uint>();
            for (int seat = 0; seat < 2; seat++)
            {
                seen.UnionWith(mains[seat]);
                seen.UnionWith(extras[seat]);
            }
            foreach (var code in seen)
            {
                int source = OcgLibrary.BaseId((int)code);
                if (source != code && OcgLibrary.IsEraCard(source))
                    sb.Append('[').Append(code).Append("]=true,");
            }
            sb.Append("}\nEraCharacterTable={");
            foreach (var cid in OcgLibrary.AllCharacterCardIds())
                sb.Append('[').Append(cid).Append("]=true,");
            foreach (var code in seen)
                if (OcgLibrary.BaseId((int)code) != code && OcgLibrary.HasCharacter((int)code))
                    sb.Append('[').Append(code).Append("]=true,");
            sb.Append("}\nEraCharacterBaseTable={");
            var baseIds = OcgLibrary.AllCharacterBaseIds();
            if (CharacterBaseIds != null)
                foreach (var kv in CharacterBaseIds)
                    if (!string.IsNullOrEmpty(kv.Value)) baseIds[kv.Key] = kv.Value;
            foreach (var code in seen)
            {
                int source = OcgLibrary.BaseId((int)code);
                if (source != code && !baseIds.ContainsKey((int)code) && baseIds.TryGetValue(source, out var srcBase))
                    baseIds[(int)code] = srcBase;
            }
            foreach (var kv in baseIds)
                sb.Append('[').Append(kv.Key).Append("]=\"").Append(kv.Value.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\",");
            sb.Append("}\nEraDuelistAttack={");
            for (int seat = 0; seat < 2; seat++)
            {
                int code = DuelistCodes[seat];
                if (code <= 0 || !DuelistHasPenis[seat]) continue;
                int attack = Duel.DuelistRows != null && Duel.DuelistRows[seat].code == code
                    ? Duel.DuelistRows[seat].atk
                    : OcgLibrary.TryGetCard((uint)code, out var row) ? row.atk : 0;
                sb.Append('[').Append(SeatToCore(seat)).Append("]=").Append(Math.Max(0, attack)).Append(',');
            }
            sb.Append("}\nEraDuelistCode={[0]=").Append(DuelistCodes[CoreToSeat(0)])
              .Append(",[1]=").Append(DuelistCodes[CoreToSeat(1)])
              .Append("}\nif Era and Era.InstallMaterialEvents then Era.InstallMaterialEvents() end");
            sb.Append("\nEraMasterPlayer=").Append(SeatToCore(0)).Append('\n');
            sb.Append("EraDuelistMaxStamina={}\nEraDuelistTechnique={}\nEraDuelistShapeDamage={}\n");
            for (int seat = 0; seat < 2; seat++)
            {
                var stats = mcStats[seat];
                int p = SeatToCore(seat);
                sb.Append("EraDuelistMaxStamina[").Append(p).Append("]=").Append(stats.maxStamina).Append('\n');
                sb.Append("EraDuelistTechnique[").Append(p).Append("]=").Append(stats.technique).Append('\n');
                sb.Append("EraDuelistShapeDamage[").Append(p).Append("]=")
                    .Append(stats.sizeAttack > 0 ? stats.sizeAttack : stats.technique * 500).Append('\n');
            }
            string name = "era_genders_" + System.Threading.Interlocked.Increment(ref genderScriptSerial) + ".lua";
            OcgLibrary.SetVirtualScript(name, sb.ToString());
            Duel.LoadScript(name);
            OcgLibrary.RemoveVirtualScript(name);
        }

        // Builds a gender table for the given decks: `linked` (card id -> character gender string, e.g. the roster's
        // SnapshotGenderStrings) first, then the catalog gender. Codes with no gender are left out.
        public static Dictionary<int, int> GenderTable(IEnumerable<uint> codes, IDictionary<int, string> linked)
        {
            var table = new Dictionary<int, int>();
            OcgLibrary.AddGeneratedGenders(table, linked);
            foreach (var code in codes)
            {
                int id = (int)code;
                if (table.ContainsKey(id)) continue;
                int source = OcgLibrary.BaseId(id);
                int g = linked != null && (linked.TryGetValue(source, out var s) || linked.TryGetValue(id, out s))
                    ? OcgEraCards.GenderCode(s) : OcgLibrary.CatalogGender(source);
                if (g != OcgEraCards.GenderNone) table[source] = table[id] = g;
            }
            return table;
        }

        // ---- save / restore ----

        public OcgDuelSave CreateSave()
        {
            if (RestoreFailed) return RestoredFrom;     // keep the original until the player restarts
            var board = new OcgBoard();
            board.Read(Duel, true);
            return new OcgDuelSave
            {
                seed = seed, mains = mains, extras = extras, firstSeat = FirstSeat, bots = new[] { Bot[0], Bot[1] },
                levels = new[] { Level[0], Level[1] },
                lp = lp, startHand = startHand, drawCount = drawCount, startHands = startHands, topCards = topCards,
                dark = Dark, genders = new Dictionary<int, int>(Genders),
                opponentGenders = OpponentGenders == null ? null : new Dictionary<int, int>(OpponentGenders),
                characterBaseIds = CharacterBaseIds == null ? null : new Dictionary<int, string>(CharacterBaseIds),
                duelistCodes = new[] { DuelistCodes[0], DuelistCodes[1] },
                duelistRows = Duel.DuelistRows, duelistHasPenis = DuelistHasPenis,
                mcStats = (McDuelistStats[])mcStats.Clone(),
#if UNITY_5_3_OR_NEWER
                variants = CustomCards.Snapshot(mains, extras),
#endif
                replies = new List<OcgReply>(Replies),
                // The save bit means the player still owes a choice, even during a battle trigger.
                firstWinner = FirstWinner, victoryPending = VictoryPending || battleVictoryDeferred,
                nephilimFightBack = nephilimFightBack,
                debugOps = DebugOps.Count > 0 ? new List<OcgDebugOp>(DebugOps) : null,
                eraLog = new List<int>(Duel.EraLog),
                fingerprint = Finished && !nephilimFightBack ? 0 : board.Fingerprint(), coreBuild = OcgNative.BuildId,
                responseMode = ResponseMode,
                practice = Practice, opponentRefId = OpponentRefId, opponentName = OpponentName, firstModule = FirstModule, secondModule = SecondModule, art = Art,
                seatGoalsJson = (SeatGoals[0].Count > 0 || SeatGoals[1].Count > 0)
                    ? new[]
                    {
                        SeatGoals[0].Count > 0 ? OcgGoal.WriteGoals(SeatGoals[0]).ToString(Newtonsoft.Json.Formatting.None) : null,
                        SeatGoals[1].Count > 0 ? OcgGoal.WriteGoals(SeatGoals[1]).ToString(Newtonsoft.Json.Formatting.None) : null
                    }
                    : null
            };
        }

        // Rebuilds the duel by replaying every reply. RestoreFailed is set when the replay errors, is rejected, or
        // ends on a different board than the save recorded.
        public static OcgDuelHost Restore(OcgDuelSave save, Func<string, int, uint, int> eraSource = null)
        {
#if UNITY_5_3_OR_NEWER
            CustomCards.Restore(save.variants);
#endif
            var host = new OcgDuelHost(save.seed, save.mains, save.extras, save.firstSeat, save.bots[0], save.bots[1],
                save.lp, save.startHand, save.drawCount, save.genders, save.dark, save.duelistCodes,
                save.startHands, save.topCards, save.duelistRows, save.duelistHasPenis, save.mcStats,
                save.characterBaseIds, save.opponentGenders) { RestoredFrom = save };
            host.CopyMeta(save);
            host.Duel.EraSource = eraSource;
            host.Duel.ReplayEra(save.eraLog ?? new List<int>());
            host.replay = save.replies ?? new List<OcgReply>();
            host.replayDebug = save.debugOps;
            host.replayDebugPos = 0;
            host.RunToPrompt();
            bool consumed = host.replayPos == host.replay.Count &&
                (host.replayDebug == null || host.replayDebugPos == host.replayDebug.Count);
            host.replay = null;
            host.replayDebug = null;
            bool same = host.Finished ? save.fingerprint == 0 : save.fingerprint == host.FingerprintNow();
            if (save.firstWinner >= 0 && save.firstWinner != host.FirstWinner) same = false;
            if (save.victoryPending && host.FirstWinner < 0) same = false;
            if (host.Error != null || !consumed || !same)
            {
                host.RestoreFailed = true;
                host.Finish(-1, 0, "restore");
            }
            else if (save.nephilimFightBack) host.EndNephilimFight();
            else if (host.battleVictoryDeferred)
            {
                // Older versions offered Continue before the damage step ended.
                if (!save.victoryPending)
                {
                    host.battleVictoryDeferred = false;
                    host.Add(OcgMsg.WinIntercepted, host.FirstWinner, 0, LpVictory);
                }
            }
            else host.VictoryPending = save.victoryPending && !host.Finished;
            host.Refresh();
            return host;
        }

        // A fresh duel from the same config (new seed): the restart after a failed restore.
        public static OcgDuelHost Restart(OcgDuelSave save, uint newSeed)
        {
#if UNITY_5_3_OR_NEWER
            CustomCards.Restore(save.variants);
#endif
            var host = new OcgDuelHost(newSeed, save.mains, save.extras, save.firstSeat, save.bots[0], save.bots[1],
                save.lp, save.startHand, save.drawCount, save.genders, save.dark, save.duelistCodes,
                save.startHands, save.topCards, save.duelistRows, save.duelistHasPenis, save.mcStats,
                save.characterBaseIds, save.opponentGenders);
            host.CopyMeta(save);
            host.Step();
            return host;
        }

        void CopyMeta(OcgDuelSave save)
        {
            if (save.levels != null && save.levels.Length == 2) { Level[0] = save.levels[0]; Level[1] = save.levels[1]; }
            if (save.seatGoalsJson != null)
            {
                for (int s = 0; s < 2 && s < save.seatGoalsJson.Length; s++)
                {
                    SeatGoals[s].Clear();
                    if (string.IsNullOrWhiteSpace(save.seatGoalsJson[s])) continue;
                    try { SeatGoals[s].AddRange(OcgGoal.ParseGoals(Newtonsoft.Json.Linq.JToken.Parse(save.seatGoalsJson[s]))); }
                    catch { }
                }
            }
            Practice = save.practice;
            ResponseMode = save.responseMode switch
            {
                OcgResponseMode.Auto => OcgResponseMode.Auto,
                OcgResponseMode.Off => OcgResponseMode.Off,
                _ => OcgResponseMode.On
            };
            OpponentRefId = save.opponentRefId;
            OpponentName = save.opponentName;
            FirstModule = save.firstModule;
            SecondModule = save.secondModule;
            Art = save.art;
        }

        ulong FingerprintNow()
        {
            var board = new OcgBoard();
            board.Read(Duel, true);
            return board.Fingerprint();
        }

        public int SeatToCore(int seat) => seat ^ FirstSeat;
        public uint DuelistAttribute(int seat)
        {
            uint code = (uint)DuelistCodes[seat];
            if (code == 0) return 0;
            if (Duel.DuelistRows != null && Duel.DuelistRows[seat].code == code)
                return Duel.DuelistRows[seat].attribute;
            return OcgLibrary.TryGetCard(code, out var row) ? row.attribute : 0;
        }

        public int CoreToSeat(int player) => player > 1 ? player : player ^ FirstSeat;

        // era.lua encodes original core owner + 1 in bits 24–25. Zero is a legacy record.
        public int RecordOwner(int packed)
        {
            int owner = ((packed >> 24) & 3) - 1;
            return (uint)owner <= 1 ? CoreToSeat(owner) : -1;
        }

        // Bot strength per seat. Simple: play what it can (dark duels). Easy: one-ply lookahead (OcgPlanner).
        // Medium: turn search (falls back to Easy until it is built).
        public readonly OcgBotLevel[] Level = { OcgBotLevel.Easy, OcgBotLevel.Easy };
        public readonly List<OcgGoal>[] SeatGoals = { new List<OcgGoal>(), new List<OcgGoal>() };
        public readonly OcgPlanner Planner = new OcgPlanner();

        OcgReply BotReply()
        {
            // A board the bot has already reached three times this turn means it is looping (a repeatable effect
            // that changes nothing): treat the turn's action budget as spent so only phase moves remain.
            int actions = Looping ? OcgSimpleBot.ActionsPerTurn : actionsThisTurn;
            switch (Level[PromptSeat])
            {
                case OcgBotLevel.Simple: return OcgSimpleBot.Choose(Prompt, Retries, actions, announceCodes);
                case OcgBotLevel.Passive: return OcgSimpleBot.Passive(Prompt, Retries, announceCodes);
                case OcgBotLevel.Medium: if (!Looping && Retries == 0 && TryPlanned(out var planned)) return planned; break;
            }
            return Planner.Choose(Duel, Prompt, Retries, actions, announceCodes);
        }

        // ---- Medium: turn search ----

        public readonly OcgTurnSearch TurnSearch = new OcgTurnSearch();
        public long PlanTimeMs = 4000;           // background plan (the board waits for it)
        public long ReplanTimeMs = 1000;         // in-line re-plan after the duel left the plan
        public int PlansMade { get; private set; }
        OcgTurnPlan plan;
        int planPos;
        System.Threading.Tasks.Task<OcgTurnPlan> planTask;

        public bool PlanPending => planTask != null && !planTask.IsCompleted;

        int planLog, pendingPlanLog;            // Log.Count when the plan was made

        // A combo is longer than one search can see. At every main decision the bot takes a short second look from
        // where it is now and changes its mind only for something clearly better.
        public long RethinkTimeMs = 1000;
        const double ClearlyBetter = 30;
        int rethoughtAt = -1;                   // Replies.Count at the last look
        bool RethinkDue => plan != null && plan.Score < 1e6 && planPos > 0 && rethoughtAt != Replies.Count &&
            (Prompt.Kind == OcgPromptKind.IdleCommand || Prompt.Kind == OcgPromptKind.BattleCommand);

        void Adopt(OcgTurnPlan made, int log)
        {
            if (made != null) PlansMade++;
            if (PlanMatches() || PlanRemaps(out _, out _))
                if (made == null || made.Score < plan.Score + ClearlyBetter) return;
            plan = made;
            planPos = 0;
            planLog = log;
        }

        // A plan expects the opponent to let everything through. Once they have activated something it is out of date.
        bool PlanStale()
        {
            if (plan == null) return true;
            for (int i = planLog; i < Log.Count; i++)
                if (Log[i].Kind == OcgMsg.Chaining && Log[i].Seat >= 0 && Log[i].Seat != PromptSeat) return true;
            return false;
        }

        bool PlanMatches()
        {
            if (PlanStale() || planPos >= plan.Replies.Count) return false;
            var expected = plan.Prompts[planPos];
            if (expected.Length != promptBytes.Length) return false;
            for (int i = 0; i < expected.Length; i++) if (expected[i] != promptBytes[i]) return false;
            return true;
        }

        // Starts the turn search on a worker thread when a Medium bot is about to act without a matching plan.
        // Boards that pace the bot call this, wait while PlanPending, then Step().
        public void BeginPlanning()
        {
            if (!BotTurn || Level[PromptSeat] != OcgBotLevel.Medium) return;
            if (planTask != null) return;
            bool planned = PlanMatches() || PlanRemaps(out _, out _);
            if (planned ? !RethinkDue : OcgPlanner.Options(Prompt, actionsThisTurn).Count <= 1) return;     // answered without a search
            rethoughtAt = Replies.Count;
            var save = CreateSave();
            var codes = new List<uint>(announceCodes);
            long limit = planned ? RethinkTimeMs : PlanTimeMs;
            var goals = SeatGoals[PromptSeat].Count > 0 ? new List<OcgGoal>(SeatGoals[PromptSeat]) : null;
            var search = new OcgTurnSearch { Width = TurnSearch.Width, NodeBudget = TurnSearch.NodeBudget, MaxDepth = TurnSearch.MaxDepth, MaxVariants = TurnSearch.MaxVariants, Goals = goals };
            pendingPlanLog = Log.Count;
            planTask = System.Threading.Tasks.Task.Run(() => search.Search(save, codes, limit));
        }

        bool TryPlanned(out OcgReply reply)
        {
            reply = default;
            if (planTask != null)
            {
                var task = planTask;
                planTask = null;
                OcgTurnPlan made = null;
                try { made = task.Result; } catch { }
                Adopt(made, pendingPlanLog);
            }
            else if (RethinkDue && (PlanMatches() || PlanRemaps(out _, out _)))
            {
                rethoughtAt = Replies.Count;
                TurnSearch.Goals = SeatGoals[PromptSeat].Count > 0 ? SeatGoals[PromptSeat] : null;
                Adopt(TurnSearch.Search(CreateSave(), announceCodes, RethinkTimeMs), Log.Count);
            }
            if (PlanMatches())
            {
                reply = plan.Replies[planPos++];
                return true;
            }
            // Plans come from a masked copy: hand and card lists there have another order (own deck shuffled). Follow the
            // planned move by what it is; when it is no longer there, the plan is out of date.
            if (PlanRemaps(out reply, out int next))
            {
                planPos = next;
                return true;
            }
            // Do not pay for a full TurnSearch replan on trivial / non-branching prompts (SelectPlace, SelectUnselect, etc.):
            // answer them the way the search does.
            var options = OcgPlanner.Options(Prompt, actionsThisTurn);
            if (options.Count <= 1)
            {
                reply = options.Count == 1 ? options[0]
                    : OcgPlanner.ChooseSmartFallback(Prompt, 0, actionsThisTurn, announceCodes, SeatGoals[PromptSeat]);
                return true;
            }
            TurnSearch.Goals = SeatGoals[PromptSeat].Count > 0 ? SeatGoals[PromptSeat] : null;
            plan = TurnSearch.Search(CreateSave(), announceCodes, ReplanTimeMs);
            planPos = 0;
            planLog = Log.Count;
            if (plan != null) PlansMade++;
            if (!PlanMatches()) return false;
            reply = plan.Replies[planPos++];
            return true;
        }

        readonly OcgPrompt plannedPrompt = new OcgPrompt();

        // The plan's next move, found in the prompt the duel really shows; `next` is the plan position after it.
        // Response windows come and go with the cards in hand: windows the plan does not know are passed, windows it
        // passed that do not open are skipped.
        bool PlanRemaps(out OcgReply reply, out int next)
        {
            reply = default;
            next = planPos;
            if (PlanStale()) return false;
            for (; next < plan.Replies.Count; next++)
            {
                if (TryRemap(plan.Prompts[next], plan.Replies[next], out reply)) { next++; return true; }
                if (plannedPrompt.Kind == Prompt.Kind) return false;
                bool passed = plannedPrompt.Kind == OcgPromptKind.SelectChain && !plan.Replies[next].IsBytes && plan.Replies[next].Value < 0;
                if (!passed) break;
            }
            if (next >= plan.Replies.Count || Prompt.Kind != OcgPromptKind.SelectChain) return false;
            foreach (var a in Prompt.Activatable) if (a.Forced) return false;
            next = planPos;
            reply = Prompt.Pass();
            return true;
        }

        bool TryRemap(byte[] plannedBytes, OcgReply planned, out OcgReply reply)
        {
            reply = default;
            if (!plannedPrompt.Parse(plannedBytes, 0) || plannedPrompt.Kind != Prompt.Kind || plannedPrompt.Player != Prompt.Player) return false;
            int index;
            switch (Prompt.Kind)
            {
                case OcgPromptKind.IdleCommand:
                {
                    index = planned.Value >> 16;
                    int found;
                    switch (planned.Value & 0xffff)
                    {
                        case 0: found = Find(plannedPrompt.Summonable, index, Prompt.Summonable); if (found >= 0) reply = Prompt.Summon(found); return found >= 0;
                        case 1: found = Find(plannedPrompt.SpSummonable, index, Prompt.SpSummonable); if (found >= 0) reply = Prompt.SpSummon(found); return found >= 0;
                        case 2: found = Find(plannedPrompt.Repositionable, index, Prompt.Repositionable); if (found >= 0) reply = Prompt.Reposition(found); return found >= 0;
                        case 3: found = Find(plannedPrompt.MSettable, index, Prompt.MSettable); if (found >= 0) reply = Prompt.SetMonster(found); return found >= 0;
                        case 4: found = Find(plannedPrompt.SSettable, index, Prompt.SSettable); if (found >= 0) reply = Prompt.SetSpellTrap(found); return found >= 0;
                        case 5: found = Find(plannedPrompt.Activatable, index, Prompt.Activatable); if (found >= 0) reply = Prompt.Activate(found); return found >= 0;
                        case 6: reply = planned; return Prompt.CanBattlePhase;
                        case 7: reply = planned; return Prompt.CanEndPhase;
                    }
                    return false;
                }
                case OcgPromptKind.BattleCommand:
                {
                    index = planned.Value >> 16;
                    int found;
                    switch (planned.Value & 0xffff)
                    {
                        case 0: found = Find(plannedPrompt.Activatable, index, Prompt.Activatable); if (found >= 0) reply = Prompt.Activate(found); return found >= 0;
                        case 1: found = Find(plannedPrompt.Attackers, index, Prompt.Attackers); if (found >= 0) reply = Prompt.Attack(found); return found >= 0;
                        case 2: reply = planned; return Prompt.CanMain2;
                        case 3: reply = planned; return Prompt.CanEndPhase;
                    }
                    return false;
                }
                case OcgPromptKind.SelectChain:
                    if (planned.Value < 0)
                    {
                        foreach (var a in Prompt.Activatable) if (a.Forced) return false;
                        reply = Prompt.Pass();
                        return true;
                    }
                    index = Find(plannedPrompt.Activatable, planned.Value, Prompt.Activatable);
                    if (index >= 0) reply = Prompt.Chain(index);
                    return index >= 0;
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    reply = planned;
                    return plannedPrompt.Description == Prompt.Description && plannedPrompt.Card.Code == Prompt.Card.Code;
                case OcgPromptKind.Option:
                    if (plannedPrompt.Values.Count != Prompt.Values.Count) return false;
                    for (int i = 0; i < Prompt.Values.Count; i++) if (plannedPrompt.Values[i] != Prompt.Values[i]) return false;
                    reply = planned;
                    return true;
                case OcgPromptKind.SelectPosition:
                    reply = planned;
                    return plannedPrompt.Card.Code == Prompt.Card.Code && (Prompt.Mask & (uint)planned.Value) != 0;
                case OcgPromptKind.SelectPlace:
                case OcgPromptKind.SelectDisfield:
                    reply = planned;
                    return plannedPrompt.Count == Prompt.Count && PlacesFree(planned);
            }
            return TryRemapPick(plannedBytes, planned, out reply);
        }

        bool PlacesFree(OcgReply planned)
        {
            if (!planned.IsBytes) return false;
            var free = new List<OcgPlace>();
            Prompt.AvailablePlaces(free);
            for (int i = 0; i + 2 < planned.Bytes.Length; i += 3)
            {
                bool found = false;
                foreach (var p in free) found |= p.Player == planned.Bytes[i] && p.Location == planned.Bytes[i + 1] && p.Sequence == planned.Bytes[i + 2];
                if (!found) return false;
            }
            return true;
        }

        static int Find(List<OcgCardRef> planned, int index, List<OcgCardRef> real)
        {
            if ((uint)index >= planned.Count) return -1;
            var wanted = planned[index];
            int found = -1;
            for (int i = 0; i < real.Count; i++)
            {
                if (real[i].Code != wanted.Code || real[i].Location != wanted.Location) continue;
                if (real[i].Sequence == wanted.Sequence) return i;
                if (found < 0) found = i;
            }
            return found;
        }

        static int Find(List<OcgActivation> planned, int index, List<OcgActivation> real)
        {
            if ((uint)index >= planned.Count) return -1;
            var wanted = planned[index];
            int found = -1;
            for (int i = 0; i < real.Count; i++)
            {
                if (real[i].Card.Code != wanted.Card.Code || real[i].Card.Location != wanted.Card.Location || real[i].Description != wanted.Description) continue;
                if (real[i].Card.Sequence == wanted.Card.Sequence) return i;
                if (found < 0) found = i;
            }
            return found;
        }

        bool TryRemapPick(byte[] plannedBytes, OcgReply planned, out OcgReply reply)
        {
            reply = default;
            if (!plannedPrompt.Parse(plannedBytes, 0)) return false;
            var k = Prompt.Kind;
            if (plannedPrompt.Kind != k || (k != OcgPromptKind.SelectCard && k != OcgPromptKind.SelectTribute &&
                k != OcgPromptKind.SelectUnselect && k != OcgPromptKind.SelectSum)) return false;
            bool oneByOne = k == OcgPromptKind.SelectUnselect;
            if (oneByOne && (plannedPrompt.Selected.Count != Prompt.Selected.Count || plannedPrompt.Finishable != Prompt.Finishable)) return false;
            if (!planned.IsBytes)
            {
                if (!oneByOne || !Prompt.Finishable) return false;
                reply = Prompt.Finish();
                return true;
            }
            if (planned.Bytes.Length < 1) return false;
            int must = k == OcgPromptKind.SelectSum ? plannedPrompt.Selected.Count : 0;     // placeholders in the reply
            int count = planned.Bytes[0] - must;
            if (count < 0) return false;
            var picks = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                int index = planned.Bytes[1 + must + i];
                if (index >= plannedPrompt.Cards.Count) return false;
                var wanted = plannedPrompt.Cards[index].Card;
                int found = -1;
                bool samePlace = false;
                for (int j = 0; j < Prompt.Cards.Count && !samePlace; j++)
                {
                    var c = Prompt.Cards[j].Card;
                    if (c.Code != wanted.Code || picks.Contains(j)) continue;
                    samePlace = c.Controller == wanted.Controller && c.Location == wanted.Location;
                    if (found < 0 || samePlace) found = j;
                }
                if (found < 0) return false;
                picks.Add(found);
            }
            reply = oneByOne ? Prompt.Pick(picks[0]) : Prompt.Select(picks);
            return true;
        }

        readonly Dictionary<ulong, int> turnBoards = new Dictionary<ulong, int>();
        readonly OcgBoard loopBoard = new OcgBoard();
        bool Looping;

        // Called at each bot main action: counts how often this exact board was reached this turn.
        void TrackLoop()
        {
            loopBoard.Read(Duel);
            ulong fp = loopBoard.Fingerprint();
            turnBoards.TryGetValue(fp, out int seen);
            turnBoards[fp] = ++seen;
            Looping = seen >= 3;
        }

        // Chain prompts with nothing to activate are passed automatically (YGOPro clients do the same).
        public bool AutoPassEmptyChains = true;

        // Live boards opt into Auto before the first step. Standalone hosts and
        // older saves retain every legal window unless explicitly changed.
        public OcgResponseMode ResponseMode { get; set; } = OcgResponseMode.On;

        public bool TryTimingReply(out OcgReply reply)
        {
            reply = default;
            if (Retries != 0) return false;
            if (Prompt.Kind == OcgPromptKind.SelectChain)
            {
                if (Prompt.Activatable.Count == 0)
                {
                    if (!AutoPassEmptyChains) return false;
                }
                else
                {
                    // spe_count recommends the entire window. It is not a list
                    // boundary: when asking, keep every legal activation.
                    if (ResponseMode != OcgResponseMode.Off &&
                        (ResponseMode != OcgResponseMode.Auto || Prompt.SpecialCount != 0)) return false;
                    foreach (var activation in Prompt.Activatable)
                        if (activation.Forced) return false;
                }
                reply = Prompt.Pass();
                return true;
            }

            // Lua can reuse these descriptions for resolution choices. Only
            // inspection can confirm the parent is a phase/point trigger.
            if (ResponseMode == OcgResponseMode.Off && Prompt.Kind == OcgPromptKind.EffectYesNo &&
                Prompt.Description is 0 or 221 && OcgInspection.Prompt(this, 0, out _, PromptSeat))
            {
                reply = Prompt.No();
                return true;
            }
            return false;
        }

        // The bot owes a main action (idle / battle command). Hosts that pace the bot call Step() after a pause.
        public bool BotTurn => !Finished && !VictoryPending && HasPrompt && Bot[PromptSeat];

        public void ContinueAfterVictory()
        {
            if (!VictoryPending) return;
            VictoryPending = false;
            RunToPrompt();
            Refresh();
        }

        // Runs to the next stop without pacing: every bot action, until a human prompt or the end.
        public void Advance()
        {
            RunToPrompt();
            while (BotTurn) AnswerBot();
            Refresh();
        }

        // Paced play: answers one pending bot main action, runs to the next stop, refreshes Board.
        // Returns true while the bot still owes an action.
        public bool Step()
        {
            if (BotTurn) AnswerBot();
            else RunToPrompt();
            Refresh();
            return BotTurn;
        }

        // Answer the current human prompt and run to the next stop (a bot action stays pending for Step).
        public void Reply(OcgReply reply)
        {
            if (!AwaitingHuman) return;
            Send(reply);
            RunToPrompt();
            Refresh();
        }

        // What the simple bot would answer to the current prompt (for prompts the player UI does not cover yet).
        public OcgReply SuggestReply() => OcgSimpleBot.Choose(Prompt, Retries, actionsThisTurn, announceCodes);

        void AnswerBot()
        {
            if (Prompt.Kind == OcgPromptKind.IdleCommand || Prompt.Kind == OcgPromptKind.BattleCommand) CountAction();
            Send(BotReply());
            RunToPrompt();
        }

        // Processes until a human prompt, a bot main action (idle / battle command) or the end. Bot sub-choices
        // (targets, chains, zones...) and empty human chain prompts are answered on the way.
        void RunToPrompt()
        {
            for (int step = 0; step < 200000 && !Finished; step++)
            {
                if (HasPrompt)
                {
                    if (replay != null)
                    {
                        if (replayDebug != null && replayDebugPos < replayDebug.Count && replayDebug[replayDebugPos].atReply == Replies.Count)
                        {
                            var dop = replayDebug[replayDebugPos++];
                            if (!ExecuteDebugOpRaw(dop)) { Finish(-1, 0, "debug replay"); return; }
                            DebugOps.Add(dop);
                            DebugVersion++;
                            if (OcgNative.debug_refresh_prompt(Duel.Handle) != 0)
                                HasPrompt = false;
                            continue;
                        }
                        // Restoring: every prompt (human, bot, auto-pass) is answered from the saved replies.
                        if (replayPos >= replay.Count) return;
                        Send(replay[replayPos++]);
                        continue;
                    }
                    if (VictoryPending) return;
                    bool bot = Bot[PromptSeat];
                    if (!bot && TryTimingReply(out var timingReply))
                    {
                        Send(timingReply);
                        continue;
                    }
                    if (!bot || Prompt.Kind == OcgPromptKind.IdleCommand || Prompt.Kind == OcgPromptKind.BattleCommand) return;
                    Send(BotReply());
                    continue;
                }
                Duel.Process();
                ReadMessages();
                if (Duel.Ended && !HasPrompt) Finish(-1, 0, null);
            }
        }

        void Refresh()
        {
            // Include the deck: the pile count comes from it, and search prompts pick deck cards by board slot.
            if (!Finished) Board.Read(Duel, true);
            Changed?.Invoke();
        }

        // SELECT_OPTION does not repeat the card picked by SELECT_CARD. Keep only
        // the immediately preceding public GY pick, including during replay.
        uint selectedGraveCode;
        int selectionLogCount, selectionPlayer;
        public uint OptionGraveCode => Prompt.Kind == OcgPromptKind.Option &&
            Prompt.Player == selectionPlayer && Log.Count == selectionLogCount ? selectedGraveCode : 0;

        void TrackOptionSelection(OcgReply reply)
        {
            selectedGraveCode = 0;
            if (Prompt.Kind != OcgPromptKind.SelectCard || !reply.IsBytes ||
                reply.Bytes == null || reply.Bytes.Length != 2 || reply.Bytes[0] != 1 ||
                reply.Bytes[1] >= Prompt.Cards.Count) return;
            var card = Prompt.Cards[reply.Bytes[1]].Card;
            if (card.Location != OcgLocation.Grave || card.Controller != Prompt.Player) return;
            selectedGraveCode = card.Code;
            selectionPlayer = Prompt.Player;
            selectionLogCount = Log.Count;
        }

        void Send(OcgReply reply)
        {
            // Commands are replay boundaries. Record the same live readings during play and
            // consume them in order on replay, even if the characters have since changed.
            if (Duel.DuelistRows != null)
                for (int seat = 0; seat < 2; seat++)
                {
                    var row = Duel.DuelistRows[seat];
                    if (row.code == 0) continue;
                    int tp = SeatToCore(seat);
                    int stats = Duel.ReadEra("duelist_stats", tp, row.code);
                    if (stats == 0 || stats == lastDuelistStats[seat]) continue;
                    int previous = lastDuelistStats[seat];
                    lastDuelistStats[seat] = stats;
                    int attack = stats & 0xffff, level = (stats >> 16) & 0xff, gender = (stats >> 24) & 3;
                    bool eligible = (stats & (1 << 26)) != 0;
                    if (previous == 0 && attack == row.atk && level == row.level &&
                        eligible == DuelistHasPenis[seat] && Genders.TryGetValue((int)row.code, out int initial) && gender == initial)
                        continue;
                    string name = "era_duelist_" + System.Threading.Interlocked.Increment(ref genderScriptSerial) + ".lua";
                    string source = $"if Era and Era.UpdateDuelist then Era.UpdateDuelist({tp},{attack},{level},{gender},{(eligible ? "true" : "false")}) end";
                    OcgLibrary.SetVirtualScript(name, source);
                    try { Duel.LoadScript(name); }
                    finally { OcgLibrary.RemoveVirtualScript(name); }
                }
            TrackOptionSelection(reply);
            Replies.Add(reply);
            Duel.Respond(reply);
            HasPrompt = false;
        }

        void CountAction()
        {
            if (Duel.Turn != actionTurn) { actionTurn = Duel.Turn; actionsThisTurn = 0; turnBoards.Clear(); }
            actionsThisTurn++;
            TrackLoop();
        }

        void ReadMessages()
        {
            byte[] b = Duel.Buffer;
            int o = 0;
            while (o < Duel.Length)
            {
                int len = OcgMsg.Length(b, o);
                if (len <= 0) { Finish(-1, 0, "unknown core message " + b[o]); return; }
                byte id = b[o];
                if (id == OcgMsg.Retry)
                {
                    // The core rejected the last reply and re-asks the same prompt.
                    if (++Retries > MaxRetries) { Finish(-1, 0, "no accepted reply for " + Prompt.Kind); return; }
                    HasPrompt = true;
                    Prompt.Parse(promptBytes, 0);
                }
                else if (OcgMsg.IsPrompt(id))
                {
                    if (id == OcgMsg.SelectBattleCmd) AttackLogIndex = -1;
                    if (promptBytes.Length != len) promptBytes = new byte[len];
                    Array.Copy(b, o, promptBytes, 0, len);
                    Prompt.Parse(promptBytes, 0);
                    Retries = 0;
                    HasPrompt = true;
                }
                else
                {
                    TrackCardHints(b, o, id);
                    TrackEvent(b, o, id);
                    LogMessage(b, o, id);
                }
                o += len;
            }
        }

        void TrackCardHints(byte[] b, int o, byte id)
        {
            switch (id)
            {
                case OcgMsg.CardHint:
                {
                    byte p = b[o + 1], loc = b[o + 2], seq = b[o + 3];
                    byte type = b[o + 5];
                    uint value = U32(b, o + 6);
                    int key = HintKey(p, loc, seq);
                    if (type == OcgCardHintType.DescRemove)
                    {
                        if (cardHints.TryGetValue(key, out var existing))
                        {
                            existing.Descriptions.Remove(value);
                            if (existing.IsEmpty) cardHints.Remove(key);
                        }
                        break;
                    }
                    if (!cardHints.TryGetValue(key, out var hints))
                        cardHints[key] = hints = new OcgCardHints();
                    switch (type)
                    {
                        case OcgCardHintType.DescAdd:
                            if (value != 0 && !hints.Descriptions.Contains(value)) hints.Descriptions.Add(value);
                            break;
                        case OcgCardHintType.Turn: hints.Turn = (int)value; break;
                        case OcgCardHintType.Card: hints.CardCode = value; break;
                        case OcgCardHintType.Race: hints.Race = value; break;
                        case OcgCardHintType.Attribute: hints.Attribute = value; break;
                        case OcgCardHintType.Number: hints.Number = value; hints.HasNumber = true; break;
                    }
                    if (hints.IsEmpty) cardHints.Remove(key);
                    break;
                }
                case OcgMsg.Move:
                {
                    byte fp = b[o + 5], fl = b[o + 6], fs = b[o + 7];
                    byte tp = b[o + 9], tl = b[o + 10], ts = b[o + 11];
                    int fromKey = HintKey(fp, fl, fs);
                    OcgCardHints moved = null;
                    if (cardHints.TryGetValue(fromKey, out moved))
                        cardHints.Remove(fromKey);
                    if (IsListZone(fl))
                        ShiftListZoneHints(fp, fl, fs, -1);
                    if (moved != null)
                    {
                        if (tl == 0 || (tl & OcgLocation.Overlay) != 0) break;
                        if (fl != tl && (fl & OcgLocation.OnField) != 0 && (tl & OcgLocation.OnField) == 0)
                            moved.ClearFieldHints();
                        if (!moved.IsEmpty) cardHints[HintKey(tp, tl, ts)] = moved;
                    }
                    break;
                }
                case OcgMsg.Swap:
                {
                    int k1 = HintKey(b[o + 5], b[o + 6], b[o + 7]);
                    int k2 = HintKey(b[o + 13], b[o + 14], b[o + 15]);
                    bool h1 = cardHints.TryGetValue(k1, out var v1);
                    bool h2 = cardHints.TryGetValue(k2, out var v2);
                    cardHints.Remove(k1);
                    cardHints.Remove(k2);
                    if (h1 && v1 != null && !v1.IsEmpty) cardHints[k2] = v1;
                    if (h2 && v2 != null && !v2.IsEmpty) cardHints[k1] = v2;
                    break;
                }
            }
        }

        static bool IsListZone(byte loc) =>
            loc == OcgLocation.Hand || loc == OcgLocation.Grave || loc == OcgLocation.Removed ||
            loc == OcgLocation.Extra || loc == OcgLocation.Deck;

        void ShiftListZoneHints(byte corePlayer, byte loc, byte removedSeq, int delta)
        {
            if (cardHints.Count == 0) return;
            List<(int oldKey, int newKey, OcgCardHints val)> shifted = null;
            foreach (var kv in cardHints)
            {
                byte p = (byte)(kv.Key >> 16);
                byte l = (byte)((kv.Key >> 8) & 0xff);
                byte s = (byte)(kv.Key & 0xff);
                if (p == corePlayer && l == loc && s > removedSeq)
                {
                    if (shifted == null) shifted = new List<(int, int, OcgCardHints)>(4);
                    shifted.Add((kv.Key, HintKey(p, l, (byte)(s + delta)), kv.Value));
                }
            }
            if (shifted == null) return;
            for (int i = 0; i < shifted.Count; i++) cardHints.Remove(shifted[i].oldKey);
            for (int i = 0; i < shifted.Count; i++) cardHints[shifted[i].newKey] = shifted[i].val;
        }

        void TrackEvent(byte[] b, int o, byte id)
        {
            switch (id)
            {
                case OcgMsg.Summoning:
                case OcgMsg.SpSummoning:
                case OcgMsg.FlipSummoning:
                    summoning = new OcgEventInfo { Seat = CoreToSeat(b[o + 5]), Code = U32(b, o + 1) }; break;
                case OcgMsg.Summoned:
                case OcgMsg.SpSummoned:
                case OcgMsg.FlipSummoned:
                    LastEvent = summoning;
                    LastEvent.Kind = id;
                    break;
                case OcgMsg.Chaining: LastEvent = new OcgEventInfo { Kind = id, Seat = CoreToSeat(b[o + 9]), Code = U32(b, o + 1) }; break;
                case OcgMsg.Move:
                    // Overlay detaches write 0 as the destination; field arrivals are announced by the summon messages.
                    if (b[o + 10] == 0 || (b[o + 10] & OcgLocation.OnField) != 0) break;
                    LastEvent = new OcgEventInfo { Kind = id, Seat = CoreToSeat(b[o + 9]), Code = U32(b, o + 1),
                        From = b[o + 6], To = b[o + 10], Position = b[o + 12], Reason = U32(b, o + 13) };
                    break;
                case OcgMsg.PosChange: LastEvent = new OcgEventInfo { Kind = id, Seat = CoreToSeat(b[o + 5]), Code = U32(b, o + 1) }; break;
                case OcgMsg.Draw: LastEvent = new OcgEventInfo { Kind = id, Seat = CoreToSeat(b[o + 1]), Value = b[o + 2] }; break;
                case OcgMsg.Attack: LastEvent = new OcgEventInfo { Kind = id, Seat = CoreToSeat(b[o + 1]) }; break;
                case OcgMsg.Damage:
                case OcgMsg.Recover:
                    LastEvent = new OcgEventInfo { Kind = id, Seat = CoreToSeat(b[o + 1]), Value = (int)U32(b, o + 2) }; break;
                case OcgMsg.NewPhase: LastEvent = new OcgEventInfo { Kind = id, Seat = -1, Value = b[o + 1] | (b[o + 2] << 8) }; break;
            }
        }

        // A prompt refresh can be many messages after an attack/target. Keep the public state
        // of fixed slots in wire order instead of consulting Board (stale, or already changed).
        readonly OcgCardRef[] historyField = new OcgCardRef[32];
        readonly List<uint>[] historyPiles = new List<uint>[4];
        readonly List<int> historyLinks = new List<int>(4);
        int historyLink;

        static int HistorySlot(OcgCardRef c)
        {
            if (c.Controller > 1 || c.Sequence > 7) return -1;
            int i = c.Controller * 16 + c.Sequence;
            return c.Location == OcgLocation.MZone ? i : c.Location == OcgLocation.SZone ? i + 8 : -1;
        }

        static int HistoryPile(OcgCardRef c)
        {
            if (c.Controller > 1) return -1;
            return c.Location == OcgLocation.Grave ? c.Controller :
                c.Location == OcgLocation.Removed ? c.Controller + 2 : -1;
        }

        // These piles are ordered. Removing an earlier card shifts the sequence of every later target.
        // Leave gaps for unknown cards after a reload or grave/deck exchange.
        void MoveHistoryPile(OcgCardRef from, OcgCardRef to)
        {
            int src = HistoryPile(from), dst = HistoryPile(to);
            if (src >= 0 && historyPiles[src] is List<uint> old && from.Sequence < old.Count)
                old.RemoveAt(from.Sequence);
            if (dst < 0) return;
            var pile = historyPiles[dst] ??= new List<uint>();
            while (pile.Count < to.Sequence) pile.Add(0);
            pile.Insert(to.Sequence, to.Code);
        }

        static bool Known(OcgCardRef c)
        {
            if (c.Location == 0 || c.Location == OcgLocation.Deck) return false;
            if (c.Controller == 0 || c.Location == OcgLocation.Grave || (c.Location & OcgLocation.Overlay) != 0)
                return true;
            // A normal hand move is private. Public draws/reveals have their own explicit messages.
            return c.Location != OcgLocation.Hand && (c.Position & (OcgPosition.FaceUp | 0x80)) != 0;
        }

        OcgCardRef HistoryRef(byte[] b, int i, bool hasPosition = true)
        {
            return new OcgCardRef { Controller = (byte)CoreToSeat(b[i]), Location = b[i + 1],
                Sequence = b[i + 2], Position = hasPosition ? b[i + 3] : (byte)0 };
        }

        OcgCardRef LookupHistoryRef(byte[] b, int i, bool hasPosition = true)
        {
            var c = HistoryRef(b, i, hasPosition);
            int slot = HistorySlot(c);
            if (slot >= 0)
            {
                if (!hasPosition) c.Position = historyField[slot].Position;
                if (Known(c)) c.Code = historyField[slot].Code;
            }
            else
            {
                int pile = HistoryPile(c);
                if (pile >= 0 && historyPiles[pile] is List<uint> cards && c.Sequence < cards.Count && Known(c))
                    c.Code = cards[c.Sequence];
            }
            return c;
        }

        void RememberField(OcgCardRef c, uint code)
        {
            int slot = HistorySlot(c);
            if (slot < 0) return;
            c.Code = Known(c) ? code : 0;
            historyField[slot] = c;
        }

        bool IsDeckInspection(byte[] b, int countAt)
        {
            // These excavations use ConfirmCards even when only the top three
            // or five cards remain, making the payload identical to a full view.
            if (historyLink > 0 && historyLink <= historyLinks.Count &&
                Log[historyLinks[historyLink - 1]].Code is 39752 or 39895 or 79681) return false;
            bool deck = false, hand = false;
            for (int i = 0; i < b[countAt]; i++)
            {
                int location = countAt + 6 + i * 7;
                switch (b[location])
                {
                    case OcgLocation.Extra: return true;
                    case OcgLocation.Hand: hand = true; break;
                    case OcgLocation.Deck:
                        // A top slice never includes the bottom (sequence zero).
                        if (b[location + 1] == 0) return true;
                        deck = true;
                        break;
                }
            }
            return deck && hand;
        }

        void LogMessage(byte[] b, int o, byte id)
        {
            switch (id)
            {
                case OcgMsg.Hint:
                {
                    if (inDamageStep && b[o + 1] == 1)
                    {
                        uint hint = U32(b, o + 3);
                        if (hint >= 40 && hint <= 44) DamageStepHint = hint;
                    }
                    if (b[o + 1] != 11 || b[o + 2] > 1) break; // HINT_ZONE, relative to the selecting player
                    int seat = CoreToSeat(b[o + 2]);
                    uint mask = U32(b, o + 3);
                    for (int bit = 0; mask != 0; ++bit, mask >>= 1)
                    {
                        if ((mask & 1) == 0 || (bit & 15) == 7) continue;
                        var zone = new OcgCardRef { Controller = (byte)(seat ^ (bit >> 4)),
                            Location = (bit & 8) == 0 ? OcgLocation.MZone : OcgLocation.SZone,
                            Sequence = (byte)(bit & 7) };
                        Add(id, seat, 0, 0, to: zone);
                    }
                    break;
                }
                case OcgMsg.ReloadField:
                    AttackLogIndex = -1;
                    DamageStepHint = 0;
                    Array.Clear(historyField, 0, historyField.Length);
                    foreach (var pile in historyPiles) pile?.Clear();
                    historyLinks.Clear();
                    historyLink = 0;
                    break;
                case OcgMsg.NewTurn:
                case OcgMsg.NewPhase:
                    AttackLogIndex = -1;
                    DamageStepHint = 0;
                    historyLinks.Clear();
                    historyLink = 0;
                    if (id == OcgMsg.NewTurn) Add(id, CoreToSeat(b[o + 1]), 0, 0);
                    else Add(id, -1, 0, b[o + 1] | (b[o + 2] << 8));
                    break;
                case OcgMsg.Move:
                case OcgMsg.PosChange:
                {
                    var from = HistoryRef(b, o + 5);
                    var to = id == OcgMsg.Move ? HistoryRef(b, o + 9) : from;
                    if (id == OcgMsg.PosChange) to.Position = b[o + 9];
                    uint code = U32(b, o + 1);
                    if (Known(from)) from.Code = code;
                    if (Known(to)) to.Code = code;
                    RememberField(from, 0);
                    RememberField(to, code);
                    if (id == OcgMsg.Move) MoveHistoryPile(from, to);
                    Add(id, from.Location != 0 ? from.Controller : to.Controller, from.Code != 0 ? from.Code : to.Code, 0,
                        from, to, reason: id == OcgMsg.Move ? U32(b, o + 13) : 0);
                    break;
                }
                case OcgMsg.Swap:
                {
                    var a = HistoryRef(b, o + 5);
                    var z = HistoryRef(b, o + 13);
                    uint first = U32(b, o + 1), second = U32(b, o + 9);
                    if (Known(a)) a.Code = first;
                    if (Known(z)) z.Code = second;
                    Add(id, a.Controller, a.Code, 0, a, z);
                    byte pos = a.Position;
                    a.Position = z.Position;
                    z.Position = pos;
                    RememberField(a, second);
                    RememberField(z, first);
                    break;
                }
                case OcgMsg.Summoning:
                case OcgMsg.SpSummoning:
                case OcgMsg.FlipSummoning:
                case OcgMsg.Set:
                {
                    var to = HistoryRef(b, o + 5);
                    if (Known(to)) to.Code = U32(b, o + 1);
                    RememberField(to, to.Code);
                    var previous = Log.Count > 0 ? Log[Log.Count - 1] : default;
                    var from = previous.Kind == OcgMsg.Move && HistorySlot(previous.To) == HistorySlot(to)
                        ? previous.From : default;
                    Add(id, to.Controller, to.Code, 0, from, to);
                    break;
                }
                case OcgMsg.Chaining:
                {
                    // The handler's current location (+5) can differ from its triggering location (+9).
                    var from = HistoryRef(b, o + 9, false);
                    from.Code = U32(b, o + 1);
                    if (b[o + 6] == from.Location && b[o + 7] == from.Sequence) from.Position = b[o + 8];
                    historyLink = b[o + 16];
                    if (historyLink == 1) historyLinks.Clear();
                    historyLinks.Add(Log.Count);
                    Add(id, from.Controller, from.Code, historyLink, from, description: U32(b, o + 12));
                    break;
                }
                case OcgMsg.ChainSolving:
                case OcgMsg.ChainSolved:
                case OcgMsg.ChainNegated:
                case OcgMsg.ChainDisabled:
                {
                    int n = b[o + 1];
                    if (id == OcgMsg.ChainSolving) historyLink = n;
                    // Negating an earlier link does not change which link is currently resolving.
                    var source = n > 0 && n <= historyLinks.Count ? Log[historyLinks[n - 1]] : new OcgLogEntry { Seat = -1 };
                    Add(id, source.Seat, source.Code, n, source.From, description: source.Description, link: n);
                    break;
                }
                case OcgMsg.ChainEnd:
                    Add(id, -1, 0, 0, link: 0);
                    historyLinks.Clear();
                    historyLink = 0;
                    break;
                case OcgMsg.Draw:
                {
                    byte seat = (byte)CoreToSeat(b[o + 1]);
                    int count = b[o + 2];
                    uint[] cards = null;
                    for (int i = 0; i < count; ++i)
                    {
                        uint code = U32(b, o + 3 + i * 4);
                        if (seat != 0 && (code & 0x80000000) == 0) continue;
                        if (cards == null) cards = new uint[count];
                        cards[i] = code & 0x7fffffff;
                    }
                    Add(id, seat, 0, count, new OcgCardRef { Controller = seat, Location = OcgLocation.Deck },
                        new OcgCardRef { Controller = seat, Location = OcgLocation.Hand }, cards: cards);
                    break;
                }
                case OcgMsg.ConfirmCards:
                case OcgMsg.ConfirmDecktop:
                case OcgMsg.ConfirmExtratop:
                {
                    int countAt = o + (id == OcgMsg.ConfirmCards ? 3 : 2);
                    // Preserve the native message boundary for deck inspection. The individual
                    // history entries still carry only the identities visible to this viewer.
                    int inspection = id == OcgMsg.ConfirmCards && b[countAt] > 1 && !Bot[0] &&
                        CoreToSeat(b[o + 1]) == 0 && IsDeckInspection(b, countAt) ? b[countAt] : 0;
                    for (int i = 0; i < b[countAt]; ++i)
                    {
                        int offset = countAt + 1 + i * 7;
                        var c = HistoryRef(b, offset + 4, false);
                        // ConfirmCards is addressed to the inspecting player. Never reveal the
                        // opponent's private inspection of their own hand, sets or deck.
                        if (id != OcgMsg.ConfirmCards || CoreToSeat(b[o + 1]) == 0 || Known(c))
                            c.Code = U32(b, offset);
                        Add(id, c.Controller, c.Code, i == 0 ? inspection : 0, c);
                    }
                    break;
                }
                case OcgMsg.ShuffleHand:
                {
                    int seat = CoreToSeat(b[o + 1]);
                    uint[] cards = null;
                    if (seat == 0 && !Bot[0])
                    {
                        cards = new uint[b[o + 2]];
                        for (int i = 0; i < cards.Length; i++)
                            cards[i] = U32(b, o + 3 + i * 4) & 0x7fffffff;
                    }
                    Add(id, seat, 0, 0, cards: cards);
                    break;
                }
                case OcgMsg.ShuffleDeck:
                case OcgMsg.ShuffleExtra:
                case OcgMsg.SwapGraveDeck:
                    if (id == OcgMsg.SwapGraveDeck && b[o + 1] < 2) historyPiles[CoreToSeat(b[o + 1])]?.Clear();
                    Add(id, CoreToSeat(b[o + 1]), 0, 0);
                    break;
                case OcgMsg.ShuffleSetCard:
                    for (int i = 0; i < b[o + 2]; ++i) RememberField(HistoryRef(b, o + 3 + i * 4), 0);
                    Add(id, b[o + 2] == 0 ? -1 : CoreToSeat(b[o + 3]), 0, b[o + 2]);
                    break;
                case OcgMsg.ReverseDeck:
                case OcgMsg.AttackDisabled:
                    if (id == OcgMsg.AttackDisabled) AttackLogIndex = -1;
                    Add(id, -1, 0, 0);
                    break;
                case OcgMsg.DamageStepStart:
                case OcgMsg.DamageStepEnd:
                    inDamageStep = id == OcgMsg.DamageStepStart;
                    DamageStepHint = 0;
                    AttackLogIndex = -1;
                    Add(id, -1, 0, 0);
                    if (!inDamageStep && battleVictoryDeferred)
                    {
                        battleVictoryDeferred = false;
                        Add(OcgMsg.WinIntercepted, FirstWinner, 0, LpVictory);
                        VictoryPending = replay == null;
                    }
                    break;
                case OcgMsg.AddCounter:
                case OcgMsg.RemoveCounter:
                {
                    var c = LookupHistoryRef(b, o + 3, false);
                    Add(id, c.Controller, c.Code, b[o + 6] | b[o + 7] << 8, c,
                        description: (uint)(b[o + 1] | b[o + 2] << 8));
                    break;
                }
                case OcgMsg.TossCoin:
                case OcgMsg.TossDice:
                    for (int i = 0; i < b[o + 2]; ++i) Add(id, CoreToSeat(b[o + 1]), 0, b[o + 3 + i]);
                    break;
                case OcgMsg.BecomeTarget:
                case OcgMsg.RandomSelected:
                {
                    int countAt = o + (id == OcgMsg.BecomeTarget ? 1 : 2);
                    for (int i = 0; i < b[countAt]; ++i)
                    {
                        var c = LookupHistoryRef(b, countAt + 1 + 4 * i);
                        Add(id, c.Controller, c.Code, 0, c);
                    }
                    break;
                }
                case OcgMsg.MissedEffect:
                {
                    var c = HistoryRef(b, o + 1);
                    if (Known(c)) c.Code = U32(b, o + 5);
                    Add(id, c.Controller, c.Code, 0, c);
                    break;
                }
                case OcgMsg.Attack:
                case OcgMsg.Battle:
                case OcgMsg.Equip:
                case OcgMsg.CardTarget:
                case OcgMsg.CancelTarget:
                {
                    var from = LookupHistoryRef(b, o + 1);
                    bool battle = id == OcgMsg.Battle;
                    if (id == OcgMsg.Attack)
                    {
                        // A replay sends MSG_ATTACK again without returning to battle commands.
                        AttackReplay = AttackLogIndex >= 0;
                        AttackLogIndex = Log.Count;
                    }
                    var to = LookupHistoryRef(b, o + (battle ? 14 : 5));
                    int defense = (to.Position & OcgPosition.FaceUpDefense) != 0 ? 22 : 18;
                    Add(id, from.Controller, from.Code, battle ? (int)U32(b, o + 5) : 0, from, to,
                        defenderValue: battle && to.Location != 0 ? (int)U32(b, o + defense) : 0);
                    break;
                }
                case OcgMsg.Damage:
                case OcgMsg.Recover:
                case OcgMsg.LpUpdate:
                case OcgMsg.PayLpCost:
                    Add(id, CoreToSeat(b[o + 1]), 0, (int)U32(b, o + 2)); break;
                case OcgMsg.WinIntercepted:
                {
                    if (FirstWinner >= 0) break;
                    int seat = CoreToSeat(b[o + 1]);
                    if (Dark && seat < 2)
                    {
                        FirstWinner = seat;
                        // Card conditions must see the result before the next prompt, including on replay.
                        const string name = "era_dark_duel_victory.lua";
                        OcgLibrary.SetVirtualScript(name, "Duel.EraVictoryRecorded=true");
                        if (!Duel.LoadScript(name)) { Finish(-1, 0, "victory script"); return; }
                        if (inDamageStep && b[o + 2] == LpVictory)
                        {
                            battleVictoryDeferred = true;
                            break;
                        }
                        VictoryPending = replay == null;
                    }
                    Add(id, seat, 0, b[o + 2]);
                    break;
                }
                case OcgMsg.StageNotify:
                {
                    string text = OcgStage.ReadWireNotify(b, o, out int player, notifyValues);
                    if (text == "era:cards" || text == "era:cards+")
                    {
                        if (text == "era:cards") eventCards.Clear();
                        if (replay == null && notifyValues.Count % 5 == 0)
                            eventCards.AddRange(notifyValues);
                        break;
                    }
                    int seat = player > 1 ? -1 : CoreToSeat(player);
                    Add(id, seat, 0, notifyValues.Count > 0 ? notifyValues[0] : 0,
                        description: notifyValues.Count > 1 ? (uint)notifyValues[1] : 0, text: text);
                    try
                    {
                        if (StageNotified != null && replay == null)
                            StageNotified.Invoke(text, seat, notifyValues.Count > 0 ? notifyValues.ToArray() : Array.Empty<int>());
                    }
                    finally { eventCards.Clear(); }
                    break;
                }
                case OcgMsg.Win: Finish(CoreToSeat(b[o + 1]), b[o + 2], null); break;
            }
        }

        void Add(byte kind, int seat, uint code, int value, OcgCardRef from = default, OcgCardRef to = default,
            uint reason = 0, uint description = 0, int link = -1, uint[] cards = null, string text = null, int defenderValue = 0)
        {
            int group = historyLinks.Count == 0 || kind == OcgMsg.Win ? 0 : historyLinks[0] + 1;
            var e = new OcgLogEntry
            {
                Kind = kind, Seat = seat, Code = code, Value = value, Turn = Duel.Turn,
                From = from, To = to, Description = description, Reason = reason, Cards = cards, Text = text,
                Group = group, Child = group != 0 && group <= Log.Count, DefenderValue = defenderValue,
                Link = group == 0 ? 0 : link < 0 ? historyLink : link
            };
            if (kind == OcgMsg.Chaining && !Bot[0] && code != 0 &&
                OcgInspection.Chain(this, historyLink - 1, out var info, 0) && info.Description == description)
                e.Effect = new OcgLogEntry.LinkEffect(info);
            else if ((kind == OcgMsg.ChainSolving || kind == OcgMsg.ChainSolved ||
                kind == OcgMsg.ChainNegated || kind == OcgMsg.ChainDisabled) && link > 0 && link <= historyLinks.Count)
                e.Effect = Log[historyLinks[link - 1]].Effect;
            Log.Add(e);
            Logged?.Invoke(e);
        }

        // MASTER is table seat zero regardless of which player took the first turn.
        public void EndNephilimFight()
        {
            if (Finished) return;
            nephilimFightBack = true;
            Finish(FirstWinner >= 0 ? FirstWinner : 1, 0, null);
            Refresh();
        }

        void Finish(int winner, int reason, string error)
        {
            if (Finished) return;
            Finished = true;
            VictoryPending = false;
            Winner = winner;
            WinReason = reason;
            Error = error;
            HasPrompt = false;
            Add(OcgMsg.Win, winner, 0, reason);
        }

        static uint U32(byte[] b, int o) => (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));

        public void Dispose() => Duel.Dispose();

        // ---- live debug manipulation ----

        bool ExecuteDebugOpRaw(OcgDebugOp op)
        {
            switch (op.kind)
            {
                case OcgDebugOpKind.MoveCard:
                    return OcgNative.debug_move_card(Duel.Handle, op.srcPlayer, op.srcLoc, op.srcSeq,
                        op.dstPlayer, op.dstLoc, op.dstSeq, op.dstPos, op.flags) != 0;
                case OcgDebugOpKind.SetPosition:
                    return OcgNative.debug_set_position(Duel.Handle, op.srcPlayer, op.srcLoc, op.srcSeq, op.dstPos) != 0;
                case OcgDebugOpKind.ResetUses:
                    return OcgNative.debug_reset_uses(Duel.Handle, (byte)op.flags, op.srcPlayer, op.srcLoc, op.srcSeq) != 0;
                case OcgDebugOpKind.SetLP:
                    return OcgNative.debug_set_lp(Duel.Handle, op.srcPlayer, op.value) != 0;
                case OcgDebugOpKind.AddCounter:
                    return OcgNative.debug_add_counter(Duel.Handle, op.srcPlayer, op.srcLoc, op.srcSeq, (ushort)op.flags, op.value) != 0;
                case OcgDebugOpKind.DetachAll:
                    return OcgNative.debug_detach_all(Duel.Handle, op.srcPlayer, op.srcLoc, op.srcSeq) != 0;
                case OcgDebugOpKind.ShuffleDeck:
                    return OcgNative.debug_shuffle_deck(Duel.Handle, op.srcPlayer) != 0;
                default:
                    return false;
            }
        }

        public bool ApplyDebugOp(OcgDebugOp op)
        {
            if (Finished || VictoryPending) return false;
            op.atReply = Replies.Count;
            if (!ExecuteDebugOpRaw(op)) return false;
            DebugOps.Add(op);
            DebugVersion++;
            plan = null;
            planTask = null;
            if (HasPrompt && OcgNative.debug_refresh_prompt(Duel.Handle) != 0)
            {
                HasPrompt = false;
                RunToPrompt();
            }
            Refresh();
            return true;
        }

        public bool DebugMoveCard(int srcSeat, byte srcLoc, int srcSeq, int dstSeat, byte dstLoc, int dstSeq, byte dstPos, bool specialSummon = false)
            => ApplyDebugOp(new OcgDebugOp
            {
                kind = OcgDebugOpKind.MoveCard,
                srcPlayer = (byte)SeatToCore(srcSeat),
                srcLoc = srcLoc,
                srcSeq = (byte)srcSeq,
                dstPlayer = (byte)SeatToCore(dstSeat),
                dstLoc = dstLoc,
                dstSeq = (byte)dstSeq,
                dstPos = dstPos,
                flags = specialSummon ? 1u : 0u
            });

        public bool DebugSetPosition(int seat, byte loc, int seq, byte pos)
            => ApplyDebugOp(new OcgDebugOp
            {
                kind = OcgDebugOpKind.SetPosition,
                srcPlayer = (byte)SeatToCore(seat),
                srcLoc = loc,
                srcSeq = (byte)seq,
                dstPos = pos
            });

        public bool DebugResetCardUses(int seat, byte loc, int seq)
            => ApplyDebugOp(new OcgDebugOp
            {
                kind = OcgDebugOpKind.ResetUses,
                srcPlayer = (byte)SeatToCore(seat),
                srcLoc = loc,
                srcSeq = (byte)seq,
                flags = 0u
            });

        public bool DebugResetPlayerUses(int seat)
            => ApplyDebugOp(new OcgDebugOp
            {
                kind = OcgDebugOpKind.ResetUses,
                srcPlayer = (byte)SeatToCore(seat),
                flags = 1u
            });

        public bool DebugSetLP(int seat, int lp)
            => ApplyDebugOp(new OcgDebugOp
            {
                kind = OcgDebugOpKind.SetLP,
                srcPlayer = (byte)SeatToCore(seat),
                value = lp
            });

        public bool DebugAddCounter(int seat, byte loc, int seq, int delta, ushort counterType = 0)
            => ApplyDebugOp(new OcgDebugOp
            {
                kind = OcgDebugOpKind.AddCounter,
                srcPlayer = (byte)SeatToCore(seat),
                srcLoc = loc,
                srcSeq = (byte)seq,
                flags = counterType,
                value = delta
            });

        public bool DebugDetachAll(int seat, byte loc, int seq)
            => ApplyDebugOp(new OcgDebugOp
            {
                kind = OcgDebugOpKind.DetachAll,
                srcPlayer = (byte)SeatToCore(seat),
                srcLoc = loc,
                srcSeq = (byte)seq
            });

        public bool DebugShuffleDeck(int seat)
            => ApplyDebugOp(new OcgDebugOp
            {
                kind = OcgDebugOpKind.ShuffleDeck,
                srcPlayer = (byte)SeatToCore(seat)
            });

        public bool DebugDraw(int seat)
        {
            int count = Board.Players[SeatToCore(seat)].Deck.Count;
            if (count <= 0) return false;
            return DebugMoveCard(seat, OcgLocation.Deck, count - 1, seat, OcgLocation.Hand, 0, OcgPosition.FaceUp);
        }

        public bool DebugMill(int seat)
        {
            int count = Board.Players[SeatToCore(seat)].Deck.Count;
            if (count <= 0) return false;
            return DebugMoveCard(seat, OcgLocation.Deck, count - 1, seat, OcgLocation.Grave, 0, OcgPosition.FaceUp);
        }
    }
}
