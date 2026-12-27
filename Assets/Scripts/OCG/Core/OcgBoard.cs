using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    // One card as reported by query_field_card (card::get_infos). Location fields come from QUERY_POSITION.
    // This is the host's full view: hiding face-down / opponent-hand information is up to the reader.
    public class OcgCardInfo
    {
        public uint Flags;                       // QUERY_* fields the core actually wrote
        public uint Code;                        // printed code
        public byte Controller, Location, Sequence, Position;
        public uint CurrentCode;                 // name after code-changing effects (QUERY_ALIAS)
        public uint ArtOrigin, ArtHost;          // stored identity and optional per-instance variant set
        public uint Type, Level, Rank, Attribute, Race;
        public int Attack, Defense, BaseAttack, BaseDefense;
        public uint Reason;
        public bool HasEquipTarget;
        public uint EquipTarget;                 // info location: controller | location << 8 | sequence << 16 | position << 24
        public readonly List<uint> Targets = new List<uint>();      // continuous targets, info locations
        public readonly List<uint> Overlay = new List<uint>();      // Xyz material codes
        public readonly List<uint> Counters = new List<uint>();     // counter type | count << 16
        public int Owner;
        public const uint StatusDisabled = 0x0001, StatusProcComplete = 0x0008, StatusForbidden = 0x4000000;

        public uint Status;                      // STATUS_DISABLED | STATUS_FORBIDDEN | STATUS_PROC_COMPLETE subset
        public uint LeftScale, RightScale, Link, LinkMarker;

        public bool FaceUp => (Position & (OcgPosition.FaceUpAttack | OcgPosition.FaceUpDefense)) != 0;
        public bool Attacking => (Position & (OcgPosition.FaceUpAttack | OcgPosition.FaceDownAttack)) != 0;
        public bool Disabled => (Status & StatusDisabled) != 0;
        public bool Forbidden => (Status & StatusForbidden) != 0;

        internal void Reset()
        {
            Flags = 0;
            Code = 0;
            Controller = Location = Sequence = Position = 0;
            CurrentCode = 0;
            ArtOrigin = ArtHost = 0;
            Type = Level = Rank = Attribute = Race = 0;
            Attack = Defense = BaseAttack = BaseDefense = 0;
            Reason = 0;
            HasEquipTarget = false;
            EquipTarget = 0;
            Targets.Clear();
            Overlay.Clear();
            Counters.Clear();
            Owner = 0;
            Status = 0;
            LeftScale = RightScale = Link = LinkMarker = 0;
        }
    }

    // Inspection only. A duelist is never a selectable field slot, even when their
    // printed monster also happens to be on the field.
    public sealed class OcgDuelistInfo : OcgCardInfo
    {
        public int Gender, HypnosisStage, CountdownTurns;
        public readonly List<int> PlayerEffects = new List<int>();
    }

    public sealed class OcgCardHints
    {
        // Era.Doremi.IDOL_BITS order. The group bit supersedes both individual fans.
        static readonly string[] FanKeys = {
            "fan_39830", "fan_39831", "fan_39832", "fan_39833", "fan_39834",
            "fan_39835", "fan_39836", "fan_59884", "fan_59885", "fan_59886"
        };

        public static IEnumerable<string> FanStatusKeys(uint description)
        {
            if ((description & 0xfffff800u) != 0xe0f90000u) yield break;
            if ((description & 0x400) != 0)
            {
                yield return "fan_all";
                yield break;
            }
            for (int i = 0; i < FanKeys.Length; i++)
                if ((description & (1u << i)) != 0) yield return FanKeys[i];
        }

        public readonly List<uint> Descriptions = new List<uint>();
        public int Turn;
        public uint CardCode, Race, Attribute, Number;
        public bool HasNumber;

        public bool IsEmpty => Descriptions.Count == 0 && Turn == 0 && CardCode == 0 && Race == 0 && Attribute == 0 && !HasNumber;

        public void ClearFieldHints()
        {
            Turn = 0;
            CardCode = 0;
            Race = 0;
            Attribute = 0;
            Number = 0;
            HasNumber = false;
        }
    }

    public struct OcgChainLink
    {
        public uint Code, InfoLocation, Description;
        public byte Controller, Location, Sequence;
    }

    public sealed class OcgPlayerBoard
    {
        public int LP;
        public readonly OcgCardInfo[] MZone = new OcgCardInfo[7];   // 5 main + 2 Extra Monster Zones; null = empty
        public readonly OcgCardInfo[] SZone = new OcgCardInfo[8];   // 5 + Field Zone (5) + Pendulum (6, 7); null = empty
        public readonly List<OcgCardInfo> Hand = new List<OcgCardInfo>();
        public readonly List<OcgCardInfo> Grave = new List<OcgCardInfo>();
        public readonly List<OcgCardInfo> Removed = new List<OcgCardInfo>();
        public readonly List<OcgCardInfo> Extra = new List<OcgCardInfo>();
        public readonly List<OcgCardInfo> Deck = new List<OcgCardInfo>();   // filled only when the deck is read
        public int DeckCount, HandCount, GraveCount, RemovedCount, ExtraCount, ExtraFaceUpCount;
    }

    // Snapshot of the visible duel state, read through the core's query API. Reuse one instance: Read() recycles
    // its card objects instead of allocating new ones.
    public sealed class OcgBoard
    {
        public const uint QueryCode = 0x1, QueryPosition = 0x2, QueryAlias = 0x4, QueryType = 0x8, QueryLevel = 0x10,
            QueryRank = 0x20, QueryAttribute = 0x40, QueryRace = 0x80, QueryAttack = 0x100, QueryDefense = 0x200,
            QueryBaseAttack = 0x400, QueryBaseDefense = 0x800, QueryReason = 0x1000, QueryReasonCard = 0x2000,
            QueryEquipCard = 0x4000, QueryTargetCard = 0x8000, QueryOverlayCard = 0x10000, QueryCounters = 0x20000,
            QueryOwner = 0x40000, QueryStatus = 0x80000, QueryLScale = 0x200000, QueryRScale = 0x400000, QueryLink = 0x800000;

        // Everything except QUERY_REASON_CARD.
        public const uint QueryEraArt = 0x1000000;
        public const uint FullQuery = (0xEFFFFF & ~QueryReasonCard) | QueryEraArt;
        // Deck reads only need identity and order.
        public const uint DeckQuery = QueryCode | QueryPosition;

        const int LenEmpty = 4;

        public readonly OcgPlayerBoard[] Players = { new OcgPlayerBoard(), new OcgPlayerBoard() };
        public readonly List<OcgChainLink> Chain = new List<OcgChainLink>();
        public int DuelRule;
        public int Turn, TurnPlayer, Phase;     // tracked by OcgDuel from NEW_TURN / NEW_PHASE

        readonly Stack<OcgCardInfo> pool = new Stack<OcgCardInfo>();
        byte[] buffer = new byte[0x10000];

        public void Read(OcgDuel duel, bool includeDeck = false)
        {
            Release();
            Turn = duel.Turn;
            TurnPlayer = duel.TurnPlayer;
            Phase = duel.Phase;
            ReadFieldInfo(duel);
            for (int p = 0; p < 2; p++)
            {
                var pb = Players[p];
                ReadSlots(duel, p, OcgLocation.MZone, pb.MZone);
                ReadSlots(duel, p, OcgLocation.SZone, pb.SZone);
                ReadList(duel, p, OcgLocation.Hand, FullQuery, pb.Hand);
                ReadList(duel, p, OcgLocation.Grave, FullQuery, pb.Grave);
                ReadList(duel, p, OcgLocation.Removed, FullQuery, pb.Removed);
                ReadList(duel, p, OcgLocation.Extra, FullQuery, pb.Extra);
                if (includeDeck) ReadList(duel, p, OcgLocation.Deck, DeckQuery, pb.Deck);
            }
        }

        // FNV-1a over turn, phase, LP and every card's code, location and position in every zone, including deck
        // order. Used to check that a replayed duel arrived at the saved state. Read(includeDeck: true) first.
        public ulong Fingerprint()
        {
            ulong h = 14695981039346656037UL;
            Mix(ref h, (uint)Turn); Mix(ref h, (uint)TurnPlayer); Mix(ref h, (uint)Phase);
            for (int p = 0; p < 2; p++)
            {
                var pb = Players[p];
                Mix(ref h, (uint)pb.LP);
                foreach (var c in pb.MZone) MixCard(ref h, c);
                foreach (var c in pb.SZone) MixCard(ref h, c);
                foreach (var c in pb.Hand) MixCard(ref h, c);
                foreach (var c in pb.Grave) MixCard(ref h, c);
                foreach (var c in pb.Removed) MixCard(ref h, c);
                foreach (var c in pb.Extra) MixCard(ref h, c);
                foreach (var c in pb.Deck) MixCard(ref h, c);
                Mix(ref h, (uint)pb.DeckCount);
            }
            foreach (var link in Chain) { Mix(ref h, link.Code); Mix(ref h, link.InfoLocation); }
            return h;
        }

        static void MixCard(ref ulong h, OcgCardInfo c)
        {
            if (c == null) { Mix(ref h, 0); return; }
            Mix(ref h, c.Code);
            Mix(ref h, (uint)(c.Controller | (c.Location << 8) | (c.Sequence << 16) | (c.Position << 24)));
            foreach (var o in c.Overlay) Mix(ref h, o);
            foreach (var k in c.Counters) Mix(ref h, k);
        }

        static void Mix(ref ulong h, uint v)
        {
            for (int i = 0; i < 4; i++) { h ^= (byte)(v >> (i * 8)); h *= 1099511628211UL; }
        }

        void Release()
        {
            Chain.Clear();
            for (int p = 0; p < 2; p++)
            {
                var pb = Players[p];
                for (int i = 0; i < pb.MZone.Length; i++) { if (pb.MZone[i] != null) pool.Push(pb.MZone[i]); pb.MZone[i] = null; }
                for (int i = 0; i < pb.SZone.Length; i++) { if (pb.SZone[i] != null) pool.Push(pb.SZone[i]); pb.SZone[i] = null; }
                ReleaseList(pb.Hand); ReleaseList(pb.Grave); ReleaseList(pb.Removed); ReleaseList(pb.Extra); ReleaseList(pb.Deck);
            }
        }

        void ReleaseList(List<OcgCardInfo> list)
        {
            foreach (var c in list) pool.Push(c);
            list.Clear();
        }

        OcgCardInfo Take()
        {
            var c = pool.Count > 0 ? pool.Pop() : new OcgCardInfo();
            c.Reset();
            return c;
        }

        // query_field_info layout = MSG_RELOAD_FIELD: id, rule, per player { lp, 7 mzone slots (present, position,
        // overlay count), 8 szone slots (present, position), deck/hand/grave/removed/extra/extra face-up counts },
        // chain count, chain links.
        void ReadFieldInfo(OcgDuel duel)
        {
            duel.QueryFieldInfo(buffer);
            var b = buffer;
            int o = 1;
            DuelRule = b[o++];
            for (int p = 0; p < 2; p++)
            {
                var pb = Players[p];
                pb.LP = I32(b, o); o += 4;
                for (int k = 0; k < 7; k++) o += b[o] != 0 ? 3 : 1;
                for (int k = 0; k < 8; k++) o += b[o] != 0 ? 2 : 1;
                pb.DeckCount = b[o++]; pb.HandCount = b[o++]; pb.GraveCount = b[o++];
                pb.RemovedCount = b[o++]; pb.ExtraCount = b[o++]; pb.ExtraFaceUpCount = b[o++];
            }
            int n = b[o++];
            for (int i = 0; i < n; i++)
            {
                Chain.Add(new OcgChainLink
                {
                    Code = U32(b, o), InfoLocation = U32(b, o + 4), Controller = b[o + 8], Location = b[o + 9],
                    Sequence = b[o + 10], Description = U32(b, o + 11)
                });
                o += 15;
            }
        }

        void ReadSlots(OcgDuel duel, int player, byte location, OcgCardInfo[] slots)
        {
            int len = Query(duel, player, location, FullQuery);
            int o = 0;
            for (int i = 0; i < slots.Length && o < len; i++)
            {
                int blockLen = I32(buffer, o);
                if (blockLen > LenEmpty) slots[i] = ParseCard(buffer, o);
                o += blockLen;
            }
        }

        void ReadList(OcgDuel duel, int player, byte location, uint flags, List<OcgCardInfo> list)
        {
            int len = Query(duel, player, location, flags);
            int o = 0;
            while (o < len)
            {
                int blockLen = I32(buffer, o);
                if (blockLen > LenEmpty) list.Add(ParseCard(buffer, o));
                o += blockLen;
            }
        }

        int Query(OcgDuel duel, int player, byte location, uint flags)
        {
            // A card block is at most ~1 KB (targets/materials/counters); grow before a zone could overflow.
            int count = OcgNative.query_field_count(duel.Handle, (byte)player, location);
            int need = 1024 * (count + 8);
            if (buffer.Length < need) buffer = new byte[need];
            return duel.QueryFieldCard(player, location, flags, buffer);
        }

        // Block: int32 length, uint32 flags written, then fields in QUERY_* bit order.
        OcgCardInfo ParseCard(byte[] b, int start)
        {
            var c = Take();
            uint f = U32(b, start + 4);
            int o = start + 8;
            c.Flags = f;
            if ((f & QueryCode) != 0) { c.Code = U32(b, o); o += 4; }
            if ((f & QueryPosition) != 0) { c.Controller = b[o]; c.Location = b[o + 1]; c.Sequence = b[o + 2]; c.Position = b[o + 3]; o += 4; }
            if ((f & QueryAlias) != 0) { c.CurrentCode = U32(b, o); o += 4; }
            if ((f & QueryType) != 0) { c.Type = U32(b, o); o += 4; }
            if ((f & QueryLevel) != 0) { c.Level = U32(b, o); o += 4; }
            if ((f & QueryRank) != 0) { c.Rank = U32(b, o); o += 4; }
            if ((f & QueryAttribute) != 0) { c.Attribute = U32(b, o); o += 4; }
            if ((f & QueryRace) != 0) { c.Race = U32(b, o); o += 4; }
            if ((f & QueryAttack) != 0) { c.Attack = I32(b, o); o += 4; }
            if ((f & QueryDefense) != 0) { c.Defense = I32(b, o); o += 4; }
            if ((f & QueryBaseAttack) != 0) { c.BaseAttack = I32(b, o); o += 4; }
            if ((f & QueryBaseDefense) != 0) { c.BaseDefense = I32(b, o); o += 4; }
            if ((f & QueryReason) != 0) { c.Reason = U32(b, o); o += 4; }
            if ((f & QueryReasonCard) != 0) o += 4;
            c.HasEquipTarget = (f & QueryEquipCard) != 0;
            if (c.HasEquipTarget) { c.EquipTarget = U32(b, o); o += 4; }
            if ((f & QueryTargetCard) != 0) { int n = I32(b, o); o += 4; for (int i = 0; i < n; i++, o += 4) c.Targets.Add(U32(b, o)); }
            if ((f & QueryOverlayCard) != 0) { int n = I32(b, o); o += 4; for (int i = 0; i < n; i++, o += 4) c.Overlay.Add(U32(b, o)); }
            if ((f & QueryCounters) != 0) { int n = I32(b, o); o += 4; for (int i = 0; i < n; i++, o += 4) c.Counters.Add(U32(b, o)); }
            if ((f & QueryOwner) != 0) { c.Owner = I32(b, o); o += 4; }
            if ((f & QueryStatus) != 0) { c.Status = U32(b, o); o += 4; }
            if ((f & QueryLScale) != 0) { c.LeftScale = U32(b, o); o += 4; }
            if ((f & QueryRScale) != 0) { c.RightScale = U32(b, o); o += 4; }
            if ((f & QueryLink) != 0) { c.Link = U32(b, o); c.LinkMarker = U32(b, o + 4); o += 8; }
            // Older plugins echo unknown query bits without writing a payload.
            if ((f & QueryEraArt) != 0 && o + 8 <= start + I32(b, start))
            {
                c.ArtOrigin = U32(b, o);
                c.ArtHost = U32(b, o + 4);
            }
            return c;
        }

        static int I32(byte[] b, int o) => b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
        static uint U32(byte[] b, int o) => (uint)I32(b, o);
    }
}
