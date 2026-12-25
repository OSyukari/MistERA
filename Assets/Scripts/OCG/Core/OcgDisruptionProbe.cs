using System;
using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    public sealed class OcgDisruptionEvent
    {
        public uint CardCode;
        public byte Location;
        public uint Description;
        public bool Negated;
        public bool RemovedOpponentCard;
        public int Removed;
        public int Returned;            // removed, but back before the turn ended
        public double Weight;
    }

    public sealed class OcgDisruptionReport
    {
        public double EffectiveDisruption;
        public int DistinctSources;
        public int Negates;
        public int Removals;
        public int IncomingDamage;
        public double Idle;             // value of interruptions on our board that never became usable
        public double ScoreBonus;
        public readonly List<OcgDisruptionEvent> Events = new List<OcgDisruptionEvent>();
    }

    // Evaluates a candidate endboard by playing a standardized opponent turn on it: a draw spell, a monster that Summons
    // another from the Deck, spell / trap removal, attacks. Our side answers with every interruption that has something
    // to hit. Only results count: what was negated and what left the opponent's side. Interruptions of our board that
    // never got a legal window (missing Link arrows, no monster to Summon...) lose the value the board score gave them.
    // Always restores the duel before returning.
    public static class OcgDisruptionProbe
    {
        // Standard universal OCG probe cards (only injected if supported by the loaded card/script library).
        const uint ProbeUpstartGoblin = 70368879;   // Normal Spell: draw from Deck (tests S/T negates, Ash, Droll)
        const uint ProbeKisikil = 36326160;         // Lv2: Normal Summon triggers SS from Deck (tests Photon Lord, Veiler, Ash, Fuwalos, Quick removals)
        const uint ProbeLilla = 32061192;           // Deck target for Ki-sikil
        const uint ProbeMst = 5318639;              // Quick-Play Spell: S/T destruction (tests S/T negates & backrow pressure)

        public const double DisruptionScoreScale = 90.0;
        public const double RemoveWeight = 0.7;
        const double UseWeight = 0.1, NegateWeight = 1.0, ReturnWeight = 0.3;
        const double HandShare = 0.25;      // hand traps already count for being in the hand
        const int MaxRemoved = 3;

        const ulong Negate = 0x10000000 | 0x8000, Disable = 0x4000, Removes = 0x1 | 0x4 | 0x8 | 0x10 | 0x20 | 0x2000, Summons = 0x200;
        const uint ReasonEffect = 0x40;

        sealed class Turn
        {
            public OcgDuel Duel;
            public int Me, Opp;
            public IList<uint> Codes;
            public readonly OcgBoard Board = new OcgBoard();
            public readonly OcgDisruptionReport Report = new OcgDisruptionReport();
            public readonly Dictionary<ulong, int> Uses = new Dictionary<ulong, int>();
            public readonly HashSet<uint> Offered = new HashSet<uint>();
            public readonly Dictionary<uint, OcgDisruptionEvent> Banished = new Dictionary<uint, OcgDisruptionEvent>();
            public int Mode, Modes = 1;                 // option to take when an effect offers a choice; most options seen
            public OcgDisruptionEvent Last;           // takes the credit for what happens next
        }

        public static OcgDisruptionReport Evaluate(OcgDuel duel, int me, byte[] initialPrompt = null, IList<uint> announceCodes = null, int maxSteps = 180)
        {
            if (duel == null || duel.Ended) return new OcgDisruptionReport();
            var best = Play(duel, me, 0, initialPrompt, announceCodes, maxSteps, out int modes);
            // Effects that offer a choice: the turn is played once per option, the best one counts.
            for (int mode = 1; mode < modes && mode < 3; mode++)
            {
                var other = Play(duel, me, mode, initialPrompt, announceCodes, maxSteps, out _);
                if (other.ScoreBonus > best.ScoreBonus) best = other;
            }
            return best;
        }

        static OcgDisruptionReport Play(OcgDuel duel, int me, int mode, byte[] initialPrompt, IList<uint> announceCodes, int maxSteps, out int modes)
        {
            var t = new Turn { Duel = duel, Me = me, Opp = 1 - me, Codes = announceCodes, Mode = mode };
            modes = 1;
            var saved = duel.SaveState();
            try
            {
                var prompt = new OcgPrompt();
                t.Board.Read(duel);
                int lp = t.Board.Players[me].LP;
                // If EndPhase already transitioned to the opponent's turn, probe THIS turn instead of skipping it!
                int oppTurn = duel.TurnPlayer == t.Opp ? duel.Turn : duel.Turn + 1;
                var promised = Promised(t);

                Inject(duel, t.Opp, ProbeLilla, OcgLocation.Deck);
                Inject(duel, t.Opp, ProbeUpstartGoblin, OcgLocation.Hand);
                Inject(duel, t.Opp, ProbeKisikil, OcgLocation.Hand);
                Inject(duel, t.Opp, ProbeMst, OcgLocation.Hand);

                byte[] last = initialPrompt;
                bool pending = last != null && last.Length > 0;
                int retries = 0;
                for (int step = 0; step < maxSteps; step++)
                {
                    if (!pending)
                    {
                        duel.Process();
                        byte[] b = duel.Buffer;
                        int o = 0;
                        while (o < duel.Length)
                        {
                            int len = OcgMsg.Length(b, o);
                            if (len <= 0) break;
                            byte id = b[o];
                            if (id == OcgMsg.Win)
                            {
                                if (b[o + 1] == me) t.Report.EffectiveDisruption += 3.0;
                                else if (b[o + 1] == t.Opp) t.Report.IncomingDamage = lp;
                                return Finish(t, promised);
                            }
                            if (duel.Turn == oppTurn) Credit(t, b, o, id);
                            if (id == OcgMsg.Retry) { pending = last != null; retries++; }
                            else if (OcgMsg.IsPrompt(id))
                            {
                                last = new byte[len];
                                Array.Copy(b, o, last, 0, len);
                                pending = true;
                                retries = 0;
                            }
                            o += len;
                        }
                        if (duel.Ended || duel.Turn > oppTurn || retries > 20) break;
                        if (!pending) continue;
                    }
                    pending = false;
                    prompt.Parse(last, 0);
                    OcgReply reply;
                    if (duel.Turn == oppTurn) reply = prompt.Player == me ? Defend(t, prompt, retries) : Attack(prompt, retries, announceCodes);
                    // Reach the opponent's turn first: end ours, nobody responds.
                    else if (prompt.Player == me) reply = PassOwnTurn(prompt, retries, announceCodes);
                    else if (prompt.Kind == OcgPromptKind.SelectChain && !AnyForced(prompt)) reply = prompt.Pass();
                    else reply = OcgSimpleBot.Choose(prompt, retries, 0, announceCodes);
                    duel.Respond(reply);
                }
                t.Board.Read(duel);
                t.Report.IncomingDamage = Math.Max(0, lp - t.Board.Players[me].LP);
                return Finish(t, promised);
            }
            finally
            {
                modes = t.Modes;
                duel.LoadState(saved);
                duel.FreeState(saved);
            }
        }

        static void Inject(OcgDuel duel, int player, uint code, byte location)
        {
            if (OcgDuelHost.Supports(code))
                duel.AddCard(code, player, player, location, 0, location == OcgLocation.Deck ? OcgPosition.FaceDownDefense : OcgPosition.FaceUpAttack);
        }

        // The interruptions the board score has counted on, by card.
        static Dictionary<uint, double> Promised(Turn t)
        {
            var promised = new Dictionary<uint, double>();
            var p = t.Board.Players[t.Me];
            for (int zone = 0; zone < 2; zone++)
            {
                var cards = zone == 0 ? p.MZone : p.SZone;
                for (int i = 0; i < cards.Length; i++)
                {
                    if (cards[i] == null) continue;
                    double now = OcgThreat.Of(t.Duel, t.Me, cards[i], i, t.Me).Now;
                    if (now >= 15) promised[cards[i].Code] = promised.TryGetValue(cards[i].Code, out double had) ? had + now : now;
                }
            }
            return promised;
        }

        static OcgDisruptionReport Finish(Turn t, Dictionary<uint, double> promised)
        {
            var r = t.Report;
            foreach (var pair in promised) if (!t.Offered.Contains(pair.Key)) r.Idle += pair.Value;
            foreach (var e in r.Events)
            {
                e.RemovedOpponentCard = e.Removed > 0;
                // A negated card that is destroyed as well is one result, not two.
                double weight = UseWeight + (e.Negated ? NegateWeight : 0) + RemoveWeight * Math.Min(e.Negated ? e.Removed - 1 : e.Removed, MaxRemoved)
                    + ReturnWeight * Math.Min(e.Returned, MaxRemoved);
                e.Weight = Math.Max(UseWeight, weight) * (e.Location == OcgLocation.Hand ? HandShare : 1.0);
                r.EffectiveDisruption += e.Weight;
                if (e.Negated) r.Negates++;
                r.Removals += e.Removed;
            }
            r.DistinctSources = t.Uses.Count;
            r.ScoreBonus = r.EffectiveDisruption * DisruptionScoreScale - r.IncomingDamage * 0.025 - r.Idle;
            return r;
        }

        // Books results to the last card we used.
        static void Credit(Turn t, byte[] b, int o, byte id)
        {
            if (t.Last == null) return;
            if (id == OcgMsg.ChainNegated || id == OcgMsg.ChainDisabled) { t.Last.Negated = true; return; }
            if (id != OcgMsg.Move) return;
            // Move: code, from (controller, location, sequence, position), to (the same), reason.
            uint code = BitConverter.ToUInt32(b, o + 1);
            if (b[o + 6] == OcgLocation.Removed && b[o + 9] == t.Opp && b[o + 10] == OcgLocation.MZone && t.Banished.TryGetValue(code, out var by))
            {
                // Banished only for a while (S:P Little Knight's escape).
                by.Removed--;
                by.Returned++;
                t.Banished.Remove(code);
                return;
            }
            if (b[o + 5] != t.Opp || (b[o + 6] & (OcgLocation.MZone | OcgLocation.SZone | OcgLocation.Hand)) == 0) return;
            uint reason = BitConverter.ToUInt32(b, o + 13);
            bool stays = b[o + 9] == t.Opp && (b[o + 10] & (OcgLocation.MZone | OcgLocation.SZone)) != 0;
            if ((reason & ReasonEffect) == 0 || stays) return;
            t.Last.Removed++;
            if (b[o + 10] == OcgLocation.Removed) t.Banished[code] = t.Last;
        }

        static OcgReply PassOwnTurn(OcgPrompt p, int retries, IList<uint> codes)
        {
            if (retries > 0) return OcgSimpleBot.Choose(p, retries, OcgSimpleBot.ActionsPerTurn, codes);
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                    if (p.CanEndPhase) return p.EndPhase();
                    break;
                case OcgPromptKind.BattleCommand:
                    if (p.CanEndPhase) return p.EndPhase();
                    if (p.CanMain2) return p.Main2();
                    break;
                case OcgPromptKind.SelectChain:
                    if (!AnyForced(p)) return p.Pass();
                    break;
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    return p.No();
                case OcgPromptKind.StageAsk:
                    return p.Choose(p.BotDefault);
            }
            return OcgSimpleBot.Choose(p, retries, OcgSimpleBot.ActionsPerTurn, codes);
        }

        // The opponent: probe spells and Ki-sikil first, then whatever else it can do, then battle.
        static OcgReply Attack(OcgPrompt p, int retries, IList<uint> codes)
        {
            if (retries > 0) return OcgSimpleBot.Choose(p, retries, 0, codes);
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                    for (int i = 0; i < p.Summonable.Count; i++)
                        if (p.Summonable[i].Code == ProbeKisikil) return p.Summon(i);
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        uint c = p.Activatable[i].Card.Code;
                        if (c == ProbeUpstartGoblin || c == ProbeMst) return p.Activate(i);
                    }
                    if (p.SpSummonable.Count > 0) return p.SpSummon(0);
                    if (p.Summonable.Count > 0) return p.Summon(0);
                    if (p.Activatable.Count > 0) return p.Activate(0);
                    if (p.CanBattlePhase) return p.BattlePhase();
                    if (p.CanEndPhase) return p.EndPhase();
                    break;
                case OcgPromptKind.BattleCommand:
                    if (p.Attackers.Count > 0) return p.Attack(0);
                    if (p.CanEndPhase) return p.EndPhase();
                    if (p.CanMain2) return p.Main2();
                    break;
                case OcgPromptKind.SelectChain:
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == ProbeKisikil || p.Activatable[i].Forced) return p.Chain(i);
                    return p.Pass();
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    return p.Yes();
                case OcgPromptKind.StageAsk:
                    return p.Choose(p.BotDefault);
            }
            return OcgSimpleBot.Choose(p, retries, 0, codes);
        }

        // Our side: the interruption with the most to gain right now; each card twice at most.
        static OcgReply Defend(Turn t, OcgPrompt p, int retries)
        {
            if (retries > 0) return OcgSimpleBot.Choose(p, retries, 0, t.Codes);
            if (p.Kind == OcgPromptKind.SelectChain && p.Activatable.Count > 0)
            {
                bool forced = AnyForced(p);
                t.Board.Read(t.Duel);
                var opp = t.Board.Players[t.Opp];
                int monsters = 0, others = 0;
                foreach (var c in opp.MZone) if (c != null) monsters++;
                foreach (var c in opp.SZone) if (c != null) others++;
                var chain = t.Board.Chain;
                bool theirs = chain.Count > 0 && chain[chain.Count - 1].Controller == t.Opp;
                int best = -1;
                double bestGain = 0;
                for (int i = 0; i < p.Activatable.Count; i++)
                {
                    var a = p.Activatable[i];
                    t.Offered.Add(a.Card.Code);
                    if (forced && !a.Forced) continue;
                    t.Uses.TryGetValue(Key(a.Card), out int uses);
                    if (uses >= 2 && !a.Forced) continue;
                    double gain = a.Forced ? 0.5 : 0;
                    if (OcgInspection.Option(t.Duel, i, t.Me, out var e))
                    {
                        if ((e.Category & Negate) != 0 && theirs) gain = 4;
                        else if ((e.Category & Disable) != 0 && (theirs || monsters > 0)) gain = 3;
                        else if ((e.Category & Removes) != 0 && monsters + others > 0) gain = monsters > 0 ? 2.5 : 1;
                        else if ((e.Category & Summons) != 0 && monsters > 0) gain = 2;
                        else if (e.Category == 0 && monsters > 0) gain = 1.5;       // offers a choice
                    }
                    else gain = theirs || monsters > 0 ? 1 : gain;      // plugin without inspection
                    if (gain > bestGain) { bestGain = gain; best = i; }
                }
                if (best < 0) return forced ? OcgSimpleBot.Choose(p, retries, 0, t.Codes) : p.Pass();
                Use(t, p.Activatable[best].Card, p.Activatable[best].Description);
                return p.Chain(best);
            }
            if (p.Kind == OcgPromptKind.EffectYesNo)
            {
                t.Offered.Add(p.Card.Code);
                t.Uses.TryGetValue(Key(p.Card), out int uses);
                if (uses >= 2) return p.No();
                Use(t, p.Card, p.Description);
                return p.Yes();
            }
            if (p.Kind == OcgPromptKind.StageAsk) return p.Choose(p.BotDefault);
            if (p.Kind == OcgPromptKind.Option && p.Values.Count > 1)
            {
                t.Modes = Math.Max(t.Modes, p.Values.Count);
                return p.Choose(Math.Min(t.Mode, p.Values.Count - 1));
            }
            if (p.Kind == OcgPromptKind.SelectCard && p.Min == 1 && p.Max == 1 && p.Cards.Count > 0)
            {
                // Hit the opponent; bring out what interrupts most.
                int best = 0;
                double bestValue = double.MinValue;
                for (int i = 0; i < p.Cards.Count; i++)
                {
                    var c = p.Cards[i].Card;
                    // From the Extra Deck or Graveyard something comes out; from hand or field something is given up.
                    double value = c.Controller == t.Opp ? 1000
                        : c.Location == OcgLocation.Extra || c.Location == OcgLocation.Grave ? OcgPlanner.StaticDisruptionValue(c.Code)
                        : -OcgPlanner.MaterialKeepCost(c.Code, null);
                    if (value > bestValue) { bestValue = value; best = i; }
                }
                return p.Select(new[] { best });
            }
            return OcgSimpleBot.Choose(p, retries, 0, t.Codes);
        }

        static ulong Key(OcgCardRef c) => ((ulong)c.Location << 32) | c.Code;

        static void Use(Turn t, OcgCardRef card, uint description)
        {
            t.Uses.TryGetValue(Key(card), out int uses);
            t.Uses[Key(card)] = uses + 1;
            t.Last = new OcgDisruptionEvent { CardCode = card.Code, Location = card.Location, Description = description };
            t.Report.Events.Add(t.Last);
        }

        static bool AnyForced(OcgPrompt p)
        {
            foreach (var a in p.Activatable) if (a.Forced) return true;
            return false;
        }
    }
}
