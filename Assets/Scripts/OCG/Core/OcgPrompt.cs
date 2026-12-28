using System;
using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    public enum OcgPromptKind
    {
        None, BattleCommand, IdleCommand, EffectYesNo, YesNo, Option, SelectCard, SelectTribute, SelectUnselect,
        SelectChain, SelectPlace, SelectDisfield, SelectPosition, SelectCounter, SelectSum, SortCard,
        RockPaperScissors, AnnounceRace, AnnounceAttribute, AnnounceCard, AnnounceNumber,
        StageAsk    // Mist Era: Stage.Ask — Count options, Values = params, StageId, BotDefault
    }

    // Mist Era: Stage.Notify message (MSG_STAGE_NOTIFY).
    public static class OcgStage
    {
        // Reads the notify message at offset. Player is 2 (PLAYER_NONE) when the script gave none.
        public static string ReadNotify(byte[] b, int offset, out int player, List<int> values)
        {
            string id = ReadWireNotify(b, offset, out player, values);
            // The public card state is gender + status. Owner metadata belongs to the live host.
            if (values != null && (id == "era:cards" || id == "era:cards+"))
                for (int i = 3; i < values.Count; i += 5) values[i] &= 0xffffff;
            return id;
        }

        internal static string ReadWireNotify(byte[] b, int offset, out int player, List<int> values)
        {
            int o = offset + 1;
            player = b[o++];
            int len = b[o] | (b[o + 1] << 8);
            string id = System.Text.Encoding.UTF8.GetString(b, o + 2, len);
            o += 2 + len;
            int n = b[o++];
            values?.Clear();
            for (int i = 0; i < n; i++, o += 4) values?.Add(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
            return id;
        }
    }

    public struct OcgCardRef
    {
        public uint Code;
        public byte Controller, Location, Sequence, Position;   // Position: card position, or material index when Location has Overlay
    }

    // One selectable entry. Param: release param (tribute), sum param (sum), counters held (counter).
    public struct OcgPromptCard
    {
        public OcgCardRef Card;
        public int Param;
    }

    public struct OcgActivation
    {
        public OcgCardRef Card;
        public uint Description;
        public bool FieldOnly;      // EFFECT_FLAG_FIELD_ONLY (code high bit in idle / battle prompts)
        public bool Forced;         // chain prompts: must be chained
        public byte DescKind;       // chain prompts: 0, EDESC_OPERATION or EDESC_RESET
        public bool DirectAttack;   // attackers only
    }

    public struct OcgPlace
    {
        public byte Player, Location, Sequence;
    }

    // Answer for the core: either an int (set_responsei) or bytes (set_responseb).
    public struct OcgReply
    {
        public bool IsBytes;
        public int Value;
        public byte[] Bytes;

        public static OcgReply Int(int v) => new OcgReply { Value = v };
        public static OcgReply Of(byte[] b) => new OcgReply { IsBytes = true, Bytes = b };
    }

    // A prompt (select / announce message) parsed into typed lists, with reply builders. Reuse one instance:
    // Parse() clears it. Indices passed to the builders refer to the lists of this prompt.
    public sealed class OcgPrompt
    {
        public OcgPromptKind Kind;
        public int Player;

        // Idle / battle commands
        public readonly List<OcgCardRef> Summonable = new List<OcgCardRef>();
        public readonly List<OcgCardRef> SpSummonable = new List<OcgCardRef>();
        public readonly List<OcgCardRef> Repositionable = new List<OcgCardRef>();
        public readonly List<OcgCardRef> MSettable = new List<OcgCardRef>();
        public readonly List<OcgCardRef> SSettable = new List<OcgCardRef>();
        public readonly List<OcgActivation> Activatable = new List<OcgActivation>();   // also chain options
        public readonly List<OcgActivation> Attackers = new List<OcgActivation>();
        public bool CanBattlePhase, CanMain2, CanEndPhase, CanShuffle;

        // Yes/no, options, announces
        public OcgCardRef Card;                                     // effect yes/no, position: the card asked about
        public uint Description;
        public readonly List<uint> Values = new List<uint>();       // option descriptions, announce numbers / card opcodes

        // Card selection
        public bool Cancelable, Finishable;
        public int Min, Max;
        public readonly List<OcgPromptCard> Cards = new List<OcgPromptCard>();      // selectable
        public readonly List<OcgPromptCard> Selected = new List<OcgPromptCard>();   // select/unselect: already picked; sum: must-select
        public int SpecialCount;                                    // chain: spe_count
        public uint HintTiming, OpponentHintTiming;

        // Place / position / counters / sum / announce
        public int Count;                                           // places to pick, counters to remove, items to announce
        public uint Mask;                                           // place: blocked zones; announce: available races / attributes; position: allowed
        public int CounterType;
        public int SumTarget;
        public bool SumExact;                                       // true: exact sum (with min/max count); false: at least

        // Stage.Ask
        public string StageId;
        public int BotDefault;                                      // answer used during bot previews

        public static bool IsPrompt(byte id) => OcgMsg.IsPrompt(id);

        public bool Parse(byte[] b, int offset)
        {
            Clear();
            byte id = b[offset];
            int o = offset + 1, n;
            switch (id)
            {
                case OcgMsg.SelectBattleCmd:
                    Kind = OcgPromptKind.BattleCommand; Player = b[o++];
                    n = b[o++]; for (int i = 0; i < n; i++, o += 11) Activatable.Add(ReadActivation(b, o));
                    n = b[o++];
                    for (int i = 0; i < n; i++, o += 8)
                        Attackers.Add(new OcgActivation { Card = Ref(U32(b, o), b[o + 4], b[o + 5], b[o + 6], 0), DirectAttack = b[o + 7] != 0 });
                    CanMain2 = b[o] != 0; CanEndPhase = b[o + 1] != 0;
                    return true;
                case OcgMsg.SelectIdleCmd:
                    Kind = OcgPromptKind.IdleCommand; Player = b[o++];
                    o = ReadRefs7(b, o, Summonable); o = ReadRefs7(b, o, SpSummonable); o = ReadRefs7(b, o, Repositionable);
                    o = ReadRefs7(b, o, MSettable); o = ReadRefs7(b, o, SSettable);
                    n = b[o++]; for (int i = 0; i < n; i++, o += 11) Activatable.Add(ReadActivation(b, o));
                    CanBattlePhase = b[o] != 0; CanEndPhase = b[o + 1] != 0; CanShuffle = b[o + 2] != 0;
                    return true;
                case OcgMsg.SelectEffectYn:
                    Kind = OcgPromptKind.EffectYesNo; Player = b[o++];
                    Card = InfoRef(U32(b, o), U32(b, o + 4)); Description = U32(b, o + 8);
                    return true;
                case OcgMsg.SelectYesNo:
                    Kind = OcgPromptKind.YesNo; Player = b[o++]; Description = U32(b, o);
                    return true;
                case OcgMsg.SelectOption:
                    Kind = OcgPromptKind.Option; Player = b[o++];
                    n = b[o++]; for (int i = 0; i < n; i++, o += 4) Values.Add(U32(b, o));
                    return true;
                case OcgMsg.SelectCard:
                    Kind = OcgPromptKind.SelectCard; Player = b[o++];
                    Cancelable = b[o++] != 0; Min = b[o++]; Max = b[o++];
                    n = b[o++]; for (int i = 0; i < n; i++, o += 8) Cards.Add(new OcgPromptCard { Card = InfoRef(U32(b, o), U32(b, o + 4)) });
                    return true;
                case OcgMsg.SelectTribute:
                    Kind = OcgPromptKind.SelectTribute; Player = b[o++];
                    Cancelable = b[o++] != 0; Min = b[o++]; Max = b[o++];
                    n = b[o++];
                    for (int i = 0; i < n; i++, o += 8)
                        Cards.Add(new OcgPromptCard { Card = Ref(U32(b, o), b[o + 4], b[o + 5], b[o + 6], 0), Param = b[o + 7] });
                    return true;
                case OcgMsg.SelectUnselectCard:
                    Kind = OcgPromptKind.SelectUnselect; Player = b[o++];
                    Finishable = b[o++] != 0; Cancelable = b[o++] != 0; Min = b[o++]; Max = b[o++];
                    n = b[o++]; for (int i = 0; i < n; i++, o += 8) Cards.Add(new OcgPromptCard { Card = InfoRef(U32(b, o), U32(b, o + 4)) });
                    n = b[o++]; for (int i = 0; i < n; i++, o += 8) Selected.Add(new OcgPromptCard { Card = InfoRef(U32(b, o), U32(b, o + 4)) });
                    return true;
                case OcgMsg.SelectChain:
                    Kind = OcgPromptKind.SelectChain; Player = b[o++];
                    n = b[o++]; SpecialCount = b[o++]; HintTiming = U32(b, o); OpponentHintTiming = U32(b, o + 4); o += 8;
                    for (int i = 0; i < n; i++, o += 14)
                        Activatable.Add(new OcgActivation
                        {
                            DescKind = b[o], Forced = b[o + 1] != 0, Card = InfoRef(U32(b, o + 2), U32(b, o + 6)), Description = U32(b, o + 10)
                        });
                    return true;
                case OcgMsg.SelectPlace:
                case OcgMsg.SelectDisfield:
                    Kind = id == OcgMsg.SelectPlace ? OcgPromptKind.SelectPlace : OcgPromptKind.SelectDisfield;
                    Player = b[o++]; Count = b[o++]; Mask = U32(b, o);
                    return true;
                case OcgMsg.SelectPosition:
                    Kind = OcgPromptKind.SelectPosition; Player = b[o++];
                    Card = new OcgCardRef { Code = U32(b, o) }; Mask = b[o + 4];
                    return true;
                case OcgMsg.SelectCounter:
                    Kind = OcgPromptKind.SelectCounter; Player = b[o++];
                    CounterType = b[o] | (b[o + 1] << 8); Count = b[o + 2] | (b[o + 3] << 8); o += 4;
                    n = b[o++];
                    for (int i = 0; i < n; i++, o += 9)
                        Cards.Add(new OcgPromptCard { Card = Ref(U32(b, o), b[o + 4], b[o + 5], b[o + 6], 0), Param = b[o + 7] | (b[o + 8] << 8) });
                    return true;
                case OcgMsg.SelectSum:
                    Kind = OcgPromptKind.SelectSum;
                    SumExact = b[o++] == 0; Player = b[o++]; SumTarget = (int)U32(b, o); Min = b[o + 4]; Max = b[o + 5]; o += 6;
                    n = b[o++]; for (int i = 0; i < n; i++, o += 11) Selected.Add(ReadSumCard(b, o));
                    n = b[o++]; for (int i = 0; i < n; i++, o += 11) Cards.Add(ReadSumCard(b, o));
                    return true;
                case OcgMsg.SortCard:
                    Kind = OcgPromptKind.SortCard; Player = b[o++];
                    n = b[o++];
                    for (int i = 0; i < n; i++, o += 7) Cards.Add(new OcgPromptCard { Card = Ref(U32(b, o), b[o + 4], b[o + 5], b[o + 6], 0) });
                    return true;
                case OcgMsg.RockPaperScissors:
                    Kind = OcgPromptKind.RockPaperScissors; Player = b[o];
                    return true;
                case OcgMsg.AnnounceRace:
                case OcgMsg.AnnounceAttrib:
                    Kind = id == OcgMsg.AnnounceRace ? OcgPromptKind.AnnounceRace : OcgPromptKind.AnnounceAttribute;
                    Player = b[o++]; Count = b[o++]; Mask = U32(b, o);
                    return true;
                case OcgMsg.AnnounceCard:
                case OcgMsg.AnnounceNumber:
                    Kind = id == OcgMsg.AnnounceCard ? OcgPromptKind.AnnounceCard : OcgPromptKind.AnnounceNumber;
                    Player = b[o++];
                    n = b[o++]; for (int i = 0; i < n; i++, o += 4) Values.Add(U32(b, o));
                    return true;
                case OcgMsg.StageAsk:
                {
                    Kind = OcgPromptKind.StageAsk; Player = b[o++];
                    int len = b[o] | (b[o + 1] << 8);
                    StageId = System.Text.Encoding.UTF8.GetString(b, o + 2, len);
                    o += 2 + len;
                    Count = b[o++];
                    n = b[o++]; for (int i = 0; i < n; i++, o += 4) Values.Add(U32(b, o));
                    BotDefault = (int)U32(b, o);
                    return true;
                }
            }
            return false;
        }

        // ---- Reply builders ----

        // Idle command: summon / special summon / reposition / set monster / set spell-trap / activate / phases.
        public OcgReply Summon(int i) => OcgReply.Int(i << 16);
        public OcgReply SpSummon(int i) => OcgReply.Int((i << 16) | 1);
        public OcgReply Reposition(int i) => OcgReply.Int((i << 16) | 2);
        public OcgReply SetMonster(int i) => OcgReply.Int((i << 16) | 3);
        public OcgReply SetSpellTrap(int i) => OcgReply.Int((i << 16) | 4);
        public OcgReply BattlePhase() => OcgReply.Int(6);
        public OcgReply Shuffle() => OcgReply.Int(8);

        // Idle and battle command.
        public OcgReply Activate(int i) => OcgReply.Int(Kind == OcgPromptKind.BattleCommand ? i << 16 : (i << 16) | 5);
        public OcgReply EndPhase() => OcgReply.Int(Kind == OcgPromptKind.BattleCommand ? 3 : 7);

        // Battle command.
        public OcgReply Attack(int i) => OcgReply.Int((i << 16) | 1);
        public OcgReply Main2() => OcgReply.Int(2);

        // Effect yes/no, yes/no.
        public OcgReply Yes() => OcgReply.Int(1);
        public OcgReply No() => OcgReply.Int(0);

        // Option / announce number: index into Values. Stage.Ask: option index (0 .. Count-1). Chain: index into Activatable.
        public OcgReply Choose(int i) => OcgReply.Int(i);
        public OcgReply Chain(int i) => OcgReply.Int(i);

        // Cancel a cancelable selection, finish a select/unselect, pass on a chain.
        public OcgReply Cancel() => OcgReply.Int(-1);
        public OcgReply Finish() => OcgReply.Int(-1);
        public OcgReply Pass() => OcgReply.Int(-1);

        // Select card / tribute / sum: indices into Cards. Sum replies carry placeholders for the must-select cards.
        public OcgReply Select(IList<int> indices)
        {
            int must = Kind == OcgPromptKind.SelectSum ? Selected.Count : 0;
            var b = new byte[1 + must + indices.Count];
            b[0] = (byte)(must + indices.Count);
            for (int i = 0; i < indices.Count; i++) b[1 + must + i] = (byte)indices[i];
            return OcgReply.Of(b);
        }

        // Select/unselect: pick one card; index into Cards, or Cards.Count + index into Selected to unselect.
        public OcgReply Pick(int i) => OcgReply.Of(new[] { (byte)1, (byte)i });

        // Place / disfield. AvailablePlaces lists the zones the core allows (Mask bits are blocked zones,
        // relative to Player: bits 0-15 own field, 16-31 opponent's).
        public void AvailablePlaces(List<OcgPlace> into)
        {
            into.Clear();
            for (int bit = 0; bit < 32; bit++)
            {
                if ((Mask & (1u << bit)) != 0) continue;
                int local = bit & 15;
                into.Add(new OcgPlace
                {
                    Player = (byte)(bit >= 16 ? 1 - Player : Player),
                    Location = local >= 8 ? OcgLocation.SZone : OcgLocation.MZone,
                    Sequence = (byte)(local & 7)
                });
            }
        }

        public OcgReply Place(IList<OcgPlace> places)
        {
            var b = new byte[places.Count * 3];
            for (int i = 0; i < places.Count; i++)
            {
                b[i * 3] = places[i].Player; b[i * 3 + 1] = places[i].Location; b[i * 3 + 2] = places[i].Sequence;
            }
            return OcgReply.Of(b);
        }

        // Position: one bit of Mask (OcgPosition).
        public OcgReply Position(int position) => OcgReply.Int(position);

        // Counters: how many to remove from each entry of Cards (sum must equal Count).
        public OcgReply RemoveCounters(IList<int> perCard)
        {
            var b = new byte[perCard.Count * 2];
            for (int i = 0; i < perCard.Count; i++) { b[i * 2] = (byte)perCard[i]; b[i * 2 + 1] = (byte)(perCard[i] >> 8); }
            return OcgReply.Of(b);
        }

        // Sort: new order as indices into Cards, or keep the default order.
        public OcgReply Sort(IList<int> order)
        {
            var b = new byte[order.Count];
            for (int i = 0; i < order.Count; i++) b[i] = (byte)order[i];
            return OcgReply.Of(b);
        }
        public OcgReply SortDefault() => OcgReply.Of(new byte[] { 0xff });

        // Rock-paper-scissors: 1 rock, 2 paper, 3 scissors (core values).
        public OcgReply Hand(int choice) => OcgReply.Int(choice);

        // Announce race / attribute: bit mask with Count bits from Mask. Announce card: a card code.
        public OcgReply Announce(uint value) => OcgReply.Int((int)value);

        // ---- Sum selection rules (field::select_with_sum_limit) ----

        // True when Selected (must-select) plus Cards[chosen] satisfy the sum: exact sum with Min..Max picks, or
        // "at least" with no redundant card.
        public bool SumSatisfied(IList<int> chosen)
        {
            var ps = new List<int>(Selected.Count + chosen.Count);
            foreach (var m in Selected) ps.Add(m.Param);
            foreach (var c in chosen) ps.Add(Cards[c].Param);
            if (SumExact) return chosen.Count >= Min && chosen.Count <= Max && SumCheck(ps, 0, SumTarget, 0xffff);
            int sum = 0, mx = 0, mn = int.MaxValue;
            foreach (var v in ps)
            {
                int o1 = v & 0xffff, o2 = (v >> 16) & 0xffff;
                int ms = (o2 != 0 && o2 < o1) ? o2 : o1;
                sum += ms; mx += Math.Max(o1, o2); if (ms < mn) mn = ms;
            }
            return mx >= SumTarget && sum - mn < SumTarget;
        }

        // Depth-first search for a satisfying pick in Cards order (deterministic). Empty when none exists.
        public bool TryFindSum(List<int> into)
        {
            into.Clear();
            sumBudget = 20000;   // the search is exponential in the worst case; give up rather than stall
            return FindSum(0, into);
        }

        int sumBudget;

        bool FindSum(int start, List<int> chosen)
        {
            if (--sumBudget < 0) return false;
            if (chosen.Count > 0 && SumSatisfied(chosen)) return true;
            if (chosen.Count >= (SumExact ? Max : Cards.Count)) return false;
            for (int i = start; i < Cards.Count; i++)
            {
                chosen.Add(i);
                if (FindSum(i + 1, chosen)) return true;
                chosen.RemoveAt(chosen.Count - 1);
            }
            return false;
        }

        // Up to `max` satisfying picks that differ in card codes, in Cards order (the first one is TryFindSum's).
        public void FindSums(List<int[]> into, int max)
        {
            into.Clear();
            sumBudget = 5000;
            FindSums(0, new List<int>(), into, new HashSet<ulong>(), max);
        }

        void FindSums(int start, List<int> chosen, List<int[]> into, HashSet<ulong> seen, int max)
        {
            if (into.Count >= max || --sumBudget < 0) return;
            if (chosen.Count > 0 && SumSatisfied(chosen))
            {
                ulong key = 0;
                foreach (int c in chosen) key += (Cards[c].Card.Code + ((ulong)Cards[c].Card.Location << 32)) * 0x9e3779b97f4a7c15UL;
                if (seen.Add(key)) into.Add(chosen.ToArray());
                return;
            }
            if (chosen.Count >= (SumExact ? Max : Cards.Count)) return;
            for (int i = start; i < Cards.Count; i++)
            {
                chosen.Add(i);
                FindSums(i + 1, chosen, into, seen, max);
                chosen.RemoveAt(chosen.Count - 1);
            }
        }

        static bool SumCheck(List<int> ps, int idx, int acc, int opmin)
        {
            if (acc == 0 || idx == ps.Count) return false;
            int o1 = ps[idx] & 0xffff, o2 = (ps[idx] >> 16) & 0xffff;
            if (idx == ps.Count - 1) return (acc == o1 && acc + opmin > o1) || (o2 != 0 && acc == o2 && acc + opmin > o2);
            return (acc > o1 && SumCheck(ps, idx + 1, acc - o1, Math.Min(o1, opmin)))
                || (o2 > 0 && acc > o2 && SumCheck(ps, idx + 1, acc - o2, Math.Min(o2, opmin)));
        }

        // ---- parsing helpers ----

        void Clear()
        {
            Kind = OcgPromptKind.None; Player = 0;
            Summonable.Clear(); SpSummonable.Clear(); Repositionable.Clear(); MSettable.Clear(); SSettable.Clear();
            Activatable.Clear(); Attackers.Clear(); Values.Clear(); Cards.Clear(); Selected.Clear();
            CanBattlePhase = CanMain2 = CanEndPhase = CanShuffle = Cancelable = Finishable = SumExact = false;
            Card = default; Description = 0; Min = Max = SpecialCount = Count = CounterType = SumTarget = 0;
            HintTiming = OpponentHintTiming = Mask = 0;
            StageId = null; BotDefault = 0;
        }

        static int ReadRefs7(byte[] b, int o, List<OcgCardRef> into)
        {
            int n = b[o++];
            for (int i = 0; i < n; i++, o += 7) into.Add(Ref(U32(b, o), b[o + 4], b[o + 5], b[o + 6], 0));
            return o;
        }

        static OcgActivation ReadActivation(byte[] b, int o)
        {
            uint code = U32(b, o);
            return new OcgActivation
            {
                Card = Ref(code & 0x7fffffff, b[o + 4], b[o + 5], b[o + 6], 0),
                FieldOnly = (code & 0x80000000) != 0,
                Description = U32(b, o + 7)
            };
        }

        static OcgPromptCard ReadSumCard(byte[] b, int o)
            => new OcgPromptCard { Card = Ref(U32(b, o), b[o + 4], b[o + 5], b[o + 6], 0), Param = (int)U32(b, o + 7) };

        static OcgCardRef Ref(uint code, byte controller, byte location, byte sequence, byte position)
            => new OcgCardRef { Code = code, Controller = controller, Location = location, Sequence = sequence, Position = position };

        // Info location: controller | location << 8 | sequence << 16 | position (or material index) << 24.
        static OcgCardRef InfoRef(uint code, uint info)
            => Ref(code, (byte)info, (byte)(info >> 8), (byte)(info >> 16), (byte)(info >> 24));

        static uint U32(byte[] b, int o) => (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
    }
}
