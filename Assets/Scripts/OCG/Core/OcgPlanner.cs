using System;
using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    // One-ply lookahead bot on core snapshots (Docs/OCG/Plan_OcgCoreMigration.md, P4).
    // For each option of a bot prompt: snapshot, apply it, finish the action with the simple policy until the bot's
    // next main decision (idle / battle command) or the turn changes, score the board, restore. The best option wins.
    // Previews ignore events: Stage.Ask answers its bot default, Stage.Notify is dropped, the opponent passes.
    // The real duel is restored to the exact prompt before the reply is sent, so the host and replay log are unaffected.
    public sealed class OcgPlanner
    {
        public int MaxOptions = 24;          // options evaluated per prompt (the rest fall back to the simple order)
        public int MaxPromptsPerPreview = 300;

        public int Previews { get; private set; }   // total previews run (diagnostics)

        readonly OcgPrompt preview = new OcgPrompt();
        readonly OcgBoard board = new OcgBoard();

        public OcgReply Choose(OcgDuel duel, OcgPrompt prompt, int retries, int actionsThisTurn, IList<uint> announceCodes)
        {
            var simple = OcgSimpleBot.Choose(prompt, retries, actionsThisTurn, announceCodes);
            if (retries > 0) return simple;         // the core rejected a planned reply: walk the simple order
            var options = Options(prompt, actionsThisTurn);
            if (options.Count <= 1) return options.Count == 1 ? options[0] : simple;

            int me = prompt.Player;
            ownTurn = duel.TurnPlayer == me;
            // Previews run on a masked copy of the moment (fog of war); the real state is restored at the end.
            var real = duel.SaveState();
            duel.MaskHidden(me, (uint)(duel.Turn * 7919 + options.Count + duel.SnapshotSize));
            var masked = duel.SaveState();
            int best = 0;
            double bestScore = double.MinValue;
            for (int i = 0; i < options.Count && i < MaxOptions; i++)
            {
                duel.LoadState(masked);
                double score = Simulate(duel, options[i], me, announceCodes);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            duel.LoadState(real);
            duel.FreeState(masked);
            duel.FreeState(real);
            return options[best];
        }

        // Options worth comparing. Prompts with nothing to weigh (zones, sorting, counters...) return none.
        // Deduplicates identical (action, card code, location, description) copies to avoid wasting beam width.
        internal static List<OcgReply> Options(OcgPrompt p, int actionsThisTurn)
        {
            var o = new List<OcgReply>();
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                    if (actionsThisTurn < OcgSimpleBot.ActionsPerTurn)
                    {
                        var seen = new HashSet<ulong>();
                        ulong Key(int kind, uint code, byte loc, uint desc = 0) =>
                            ((ulong)(uint)kind << 56) | ((ulong)loc << 48) | ((ulong)(desc & 0xffff) << 32) | code;

                        for (int i = 0; i < p.SpSummonable.Count; i++)
                        {
                            var c = p.SpSummonable[i];
                            if (seen.Add(Key(1, c.Code, c.Location))) o.Add(p.SpSummon(i));
                        }
                        for (int i = 0; i < p.Activatable.Count; i++)
                        {
                            var a = p.Activatable[i];
                            if (seen.Add(Key(5, a.Card.Code, a.Card.Location, a.Description))) o.Add(p.Activate(i));
                        }
                        for (int i = 0; i < p.Summonable.Count; i++)
                        {
                            var c = p.Summonable[i];
                            if (seen.Add(Key(0, c.Code, c.Location))) o.Add(p.Summon(i));
                        }
                        for (int i = 0; i < p.Repositionable.Count; i++)
                        {
                            var c = p.Repositionable[i];
                            if (seen.Add(Key(2, c.Code, c.Location))) o.Add(p.Reposition(i));
                        }
                        for (int i = 0; i < p.SSettable.Count; i++)
                        {
                            var c = p.SSettable[i];
                            if (seen.Add(Key(4, c.Code, c.Location))) o.Add(p.SetSpellTrap(i));
                        }
                        for (int i = 0; i < p.MSettable.Count; i++)
                        {
                            var c = p.MSettable[i];
                            if (seen.Add(Key(3, c.Code, c.Location))) o.Add(p.SetMonster(i));
                        }
                    }
                    if (p.CanBattlePhase) o.Add(p.BattlePhase());
                    if (p.CanEndPhase) o.Add(p.EndPhase());
                    break;
                case OcgPromptKind.BattleCommand:
                    for (int i = 0; i < p.Attackers.Count; i++) o.Add(p.Attack(i));
                    for (int i = 0; i < p.Activatable.Count; i++) o.Add(p.Activate(i));
                    if (p.CanMain2) o.Add(p.Main2());
                    if (p.CanEndPhase) o.Add(p.EndPhase());
                    break;
                case OcgPromptKind.SelectChain:
                {
                    bool forced = false;
                    foreach (var a in p.Activatable) forced |= a.Forced;
                    var seen = new HashSet<ulong>();
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        var a = p.Activatable[i];
                        if (forced && !a.Forced) continue;
                        ulong key = ((ulong)a.Card.Location << 48) | ((ulong)(a.Description & 0xffff) << 32) | a.Card.Code;
                        if (seen.Add(key)) o.Add(p.Chain(i));
                    }
                    if (!forced) o.Add(p.Pass());
                    break;
                }
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    o.Add(p.Yes());
                    o.Add(p.No());
                    break;
                case OcgPromptKind.Option:
                    for (int i = 0; i < p.Values.Count; i++) o.Add(p.Choose(i));
                    break;
                case OcgPromptKind.SelectPosition:
                    foreach (int pos in new[] { OcgPosition.FaceUpAttack, OcgPosition.FaceUpDefense, OcgPosition.FaceDownDefense })
                        if ((p.Mask & pos) != 0) o.Add(p.Position(pos));
                    break;
                case OcgPromptKind.SelectCard:
                    // Single picks (searches, targets): weigh each distinct (card, location) candidate.
                    if (p.Min == 1 && p.Max == 1)
                    {
                        var seen = new HashSet<ulong>();
                        for (int i = 0; i < p.Cards.Count; i++)
                        {
                            var c = p.Cards[i].Card;
                            ulong key = ((ulong)c.Location << 32) | c.Code;
                            if (seen.Add(key)) o.Add(p.Select(new[] { i }));
                        }
                        // Effects that ask for a card on the field first only offer the Graveyard once that is declined.
                        if (p.Cancelable && o.Count > 0) o.Add(p.Cancel());
                    }
                    break;
                case OcgPromptKind.StageAsk:
                    o.Add(p.Choose(p.BotDefault));     // events are not planned
                    break;
            }
            return o;
        }

        // Shallow beam-ordering bonus so combo starters (Activate / SpSummon) are not pruned at depth 1
        // by passive SetMonster / Normal Summon of low-ATK handtraps before reaching depth 2-4.
        // Used for frontier selection only, never added to final endboard evaluation.
        internal static double SearchExpansionBias(OcgPrompt p, OcgReply r)
        {
            if (p == null || p.Kind != OcgPromptKind.IdleCommand || r.IsBytes) return 0.0;
            int cmd = r.Value & 0xffff;
            switch (cmd)
            {
                case 1: return 24.0;  // SpSummon
                case 5: return 22.0;  // Activate effect / Spell
                case 3: return -14.0; // SetMonster
                case 4: return -6.0;  // SetSpellTrap
                default: return 0.0;
            }
        }

        // Applies the reply and plays on with the simple policy (opponent passive) until the bot's next main decision,
        // the turn changes, or the duel ends. Returns the board score for player `me`.
        double Simulate(OcgDuel duel, OcgReply reply, int me, IList<uint> announceCodes)
        {
            Previews++;
            int turn = duel.Turn;
            duel.Respond(reply);
            int prompts = 0, retries = 0;
            byte[] last = null;
            while (prompts < MaxPromptsPerPreview)
            {
                duel.Process();
                byte[] b = duel.Buffer;
                bool hasPrompt = false;
                int o = 0;
                while (o < duel.Length)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) return Score(duel, me);
                    byte id = b[o];
                    if (id == OcgMsg.Win)
                    {
                        int winner = b[o + 1];
                        return winner == me ? 1e7 : winner > 1 ? 0 : -1e7;
                    }
                    if (id == OcgMsg.Retry) { hasPrompt = true; retries++; }
                    else if (OcgMsg.IsPrompt(id))
                    {
                        if (last == null || last.Length != len) last = new byte[len];
                        System.Array.Copy(b, o, last, 0, len);
                        hasPrompt = true;
                        retries = 0;
                    }
                    o += len;
                }
                if (duel.Ended) return Score(duel, me);
                if (!hasPrompt || last == null) continue;
                if (retries > 50) return Score(duel, me);
                preview.Parse(last, 0);
                bool main = preview.Kind == OcgPromptKind.IdleCommand || preview.Kind == OcgPromptKind.BattleCommand;
                if (duel.Turn != turn || (main && preview.Player == me)) return Score(duel, me);
                prompts++;
                OcgReply r;
                if (preview.Kind == OcgPromptKind.StageAsk) r = preview.Choose(retries == 0 ? preview.BotDefault : retries % System.Math.Max(1, preview.Count));
                else if (preview.Player != me && preview.Kind == OcgPromptKind.SelectChain && !AnyForced(preview)) r = preview.Pass();
                // The opponent ends their turn with what they have. Playing it out at random would throw their cards
                // away and make every response look unnecessary.
                else if (preview.Player != me && main) r = OcgSimpleBot.Passive(preview, retries, announceCodes);
                else r = OcgSimpleBot.Choose(preview, retries, 0, announceCodes);
                duel.Respond(r);
            }
            return Score(duel, me);
        }

        static bool AnyForced(OcgPrompt p)
        {
            foreach (var a in p.Activatable) if (a.Forced) return true;
            return false;
        }

        // Board score from `me`'s side: LP difference, field presence (ATK-weighted), backrow, hand, Extra Deck plays.
        double Score(OcgDuel duel, int me) => EvaluateBoard(duel, me, board, null, 0.0, out _, ownTurn).Total;
        bool ownTurn;

        public static OcgScoreBreakdown EvaluateBoard(OcgDuel duel, int me, OcgBoard board,
            IReadOnlyList<OcgGoal> goals, double hintBonus, out OcgGoalEvaluation goalEval, bool ownTurn = false, int attackers = -1)
        {
            // `attackers`: during our Battle Phase, the monster zones (bits) that can still attack.
            // `ownTurn`: the board is the result of our own turn, so hand traps still in hand are part of it. On the
            // opponent's turn they are there to be used.
            goalEval = null;
            board.Read(duel);
            var a = board.Players[me];
            var b = board.Players[1 - me];
            var bd = new OcgScoreBreakdown { HintBonus = hintBonus };
            if (a.LP <= 0 && b.LP > 0) { bd.WinLoss = -1e7; bd.Total = -1e7; return bd; }
            if (b.LP <= 0 && a.LP > 0) { bd.WinLoss = 1e7; bd.Total = 1e7; return bd; }
            bd.LpDiff = (a.LP - b.LP) * 0.05;
            var ownThreat = Threats(duel, a, me, me);
            var oppThreat = Threats(duel, b, 1 - me, me);
            // Attackers on the board count for the damage they can still deal this turn. The first turn has no battle.
            bool winning = false;
            if (duel.TurnPlayer == me && duel.Turn > 1 && (duel.Phase <= 0x4 || attackers >= 0))
            {
                if (attackers >= 0)
                    for (int i = 0; i < a.MZone.Length; i++) ownThreat[i].CannotAttack |= (attackers & (1 << i)) == 0;
                int damage = OcgThreat.BattleDamage(a, b, ownThreat, oppThreat);
                bd.Damage = damage;
                winning = damage >= b.LP;
                bd.Battle = Math.Min(damage, b.LP) * DamageValue + (winning ? 300 : 0);
            }
            bd.OwnField = Field(a, ownThreat) + Away(a);
            bd.OppField = (OcgThreat.Available ? -OpposingField(b, oppThreat, winning) : -Field(b, oppThreat) * 1.45) - (winning ? 0 : Away(b));
            bd.OwnHand = a.HandCount * 12;
            for (int i = 0; i < a.Hand.Count; i++)
            {
                double now = OcgThreat.Of(duel, me, a.Hand[i], i, me).Now;
                if (now < 25) continue;
                bool copy = false;      // usually once per turn: a second copy adds little
                for (int j = 0; j < i && !copy; j++) copy = a.Hand[j].Code == a.Hand[i].Code;
                double worth = !ownTurn ? 8 : copy ? now * 0.2 : now * 0.9;
                bd.OwnHand += worth;
                bd.HandTraps += worth;
            }
            bd.OppHand = -b.HandCount * 4;
            bd.OwnGrave = a.GraveCount * 1.0;
            if (goals != null && goals.Count > 0)
            {
                goalEval = OcgGoalEvaluator.Evaluate(board, me, goals);
                if (goalEval != null)
                {
                    bd.GoalBonus = goalEval.BonusScore;
                    bd.GoalName = goalEval.GoalName;
                    bd.GoalComplete = goalEval.Complete;
                    bd.GoalMatched = goalEval.MatchedCount;
                    bd.GoalTotal = goalEval.TotalCount;
                }
            }
            bd.Total = bd.LpDiff + bd.OwnField + bd.OppField + bd.Battle + bd.OwnHand + bd.OppHand + bd.OwnGrave + bd.GoalBonus + bd.HintBonus;
            return bd;
        }

        static readonly Dictionary<uint, double> staticDisruptCache = new Dictionary<uint, double>();
        static readonly object disruptCacheGate = new object();

        // Cached static disruption value derived from Lua script operations via OcgScriptAnalysis.
        // Ensures negate/banish bosses (e.g. Photon Lord, Medicurius, Victim Sanctuary, S:P) beat pure beatsticks
        // during Phase 1 beam search before Phase 2's OcgDisruptionProbe runs.
        internal static double StaticDisruptionValue(uint code)
        {
            if (code == 0) return 0.0;
            lock (disruptCacheGate)
                if (staticDisruptCache.TryGetValue(code, out double cached)) return cached;

            double val = 0.0;
            var script = OcgLibrary.CardScript(code);
            if (script != null && script.Length > 0)
            {
                var analysis = OcgScriptAnalysis.Analyze(script);
                bool hasNegate = false, hasBanish = false, hasDestroy = false, hasControl = false;
                for (int i = 0; i < analysis.Effects.Count; i++)
                {
                    var ops = analysis.Effects[i].Operations;
                    if (ops == null) continue;
                    for (int j = 0; j < ops.Length; j++)
                    {
                        string op = ops[j];
                        if (op == "negate_activation" || op == "negate_effect" || op == "negate_summon") hasNegate = true;
                        else if (op == "banish") hasBanish = true;
                        else if (op == "destroy") hasDestroy = true;
                        else if (op == "control") hasControl = true;
                    }
                }
                if (hasNegate) val += 28.0;
                if (hasBanish) val += 12.0;
                else if (hasDestroy || hasControl) val += 8.0;
            }
            lock (disruptCacheGate) staticDisruptCache[code] = val;
            return val;
        }

        // Smarter material / non-branching choice: avoids linking/tributing away Extra Deck negates or cards
        // required by active Endboard Goals when non-goal fodder is available.
        internal static OcgReply ChooseSmartFallback(OcgPrompt p, int retries, int actionsThisTurn, IList<uint> announceCodes, IReadOnlyList<OcgGoal> goals)
        {
            if (retries > 0) return OcgSimpleBot.Choose(p, retries, actionsThisTurn, announceCodes);
            if (p.Kind == OcgPromptKind.SelectUnselect && p.Cards.Count > 0)
            {
                if (p.Finishable) return p.Finish();
                int bestIdx = 0;
                double lowestKeep = double.MaxValue;
                for (int i = 0; i < p.Cards.Count; i++)
                {
                    uint code = p.Cards[i].Card.Code;
                    double keep = MaterialKeepCost(code, goals);
                    if (keep < lowestKeep) { lowestKeep = keep; bestIdx = i; }
                }
                return p.Pick(bestIdx);
            }
            if ((p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute) && p.Min > 1 && p.Cards.Count >= p.Min)
            {
                var ranked = new List<(int idx, double keep)>(p.Cards.Count);
                for (int i = 0; i < p.Cards.Count; i++)
                    ranked.Add((i, MaterialKeepCost(p.Cards[i].Card.Code, goals)));
                ranked.Sort((a, b) => a.keep.CompareTo(b.keep));
                var picks = new int[p.Min];
                for (int i = 0; i < p.Min; i++) picks[i] = ranked[i].idx;
                return p.Select(picks);
            }
            if ((p.Kind == OcgPromptKind.SelectPlace || p.Kind == OcgPromptKind.SelectDisfield) && p.Count <= 1)
            {
                var places = new List<OcgPlace>();
                p.AvailablePlaces(places);
                if (places.Count > 0)
                {
                    int bestIdx = 0;
                    int bestScore = int.MinValue;
                    for (int i = 0; i < places.Count; i++)
                    {
                        var pl = places[i];
                        int sc = 0;
                        if (pl.Location == OcgLocation.MZone)
                        {
                            // Prefer EMZ (5/6) when offered (Link Monsters), then Center MMZ (2, critical for Elfnote & EMZ arrows),
                            // then zones under EMZ L (0, 1, 2) so Link-3 Medicurius gets 2-3 linked monsters.
                            if (pl.Sequence == 5) sc += 50;
                            else if (pl.Sequence == 6) sc += 45;
                            else if (pl.Sequence == 2) sc += 35;
                            else if (pl.Sequence == 1) sc += 25;
                            else if (pl.Sequence == 0) sc += 20;
                            else if (pl.Sequence == 3) sc += 15;
                            else sc += 10;
                        }
                        else if (pl.Location == OcgLocation.SZone)
                        {
                            sc += pl.Sequence == 2 ? 15 : 10;
                        }
                        if (sc > bestScore) { bestScore = sc; bestIdx = i; }
                    }
                    return p.Place(new[] { places[bestIdx] });
                }
            }
            return OcgSimpleBot.Choose(p, retries, actionsThisTurn, announceCodes);
        }

        // Card sets worth trying where Options has none: materials, tributes, costs, multi-card picks. The first entry
        // is the one ChooseSmartFallback takes, the rest follow from cheapest to most valuable. Copies of the same card
        // in the same place count once. Fewer than two entries: nothing to choose.
        internal static void CardSetOptions(OcgPrompt p, IReadOnlyList<OcgGoal> goals, IList<uint> announceCodes, List<OcgReply> into, int max)
        {
            into.Clear();
            bool tribute = p.Kind == OcgPromptKind.SelectTribute;
            if (p.Kind != OcgPromptKind.SelectUnselect && p.Kind != OcgPromptKind.SelectCard && p.Kind != OcgPromptKind.SelectSum && !tribute) return;
            if (p.Cards.Count == 0) return;
            var first = ChooseSmartFallback(p, 0, 0, announceCodes, goals);
            into.Add(first);

            if (p.Kind == OcgPromptKind.SelectSum)
            {
                var sets = new List<int[]>();
                p.FindSums(sets, max);
                for (int i = 0; i < sets.Count && into.Count < max; i++)
                {
                    var reply = p.Select(sets[i]);
                    if (!SameBytes(reply.Bytes, first.Bytes)) into.Add(reply);
                }
                return;
            }

            // Distinct cards, cheapest first.
            var cards = new List<(int index, double keep)>();
            var seen = new HashSet<ulong>();
            for (int i = 0; i < p.Cards.Count; i++)
            {
                var c = p.Cards[i].Card;
                if (seen.Add(((ulong)c.Controller << 40) | ((ulong)c.Location << 32) | c.Code)) cards.Add((i, MaterialKeepCost(c.Code, goals)));
            }
            cards.Sort((a, b) => a.keep != b.keep ? a.keep.CompareTo(b.keep) : a.index.CompareTo(b.index));

            if (p.Kind == OcgPromptKind.SelectUnselect)
            {
                int taken = first.IsBytes ? first.Bytes[1] : -1;        // -1: finishing with the cards picked so far
                for (int i = 0; i < cards.Count && into.Count < max; i++)
                    if (cards[i].index != taken) into.Add(p.Pick(cards[i].index));
                return;
            }

            // Swap each other card into the first set; also try the largest set allowed.
            var set = new List<int>();
            for (int i = 0; i < first.Bytes[0]; i++) set.Add(first.Bytes[1 + i]);
            if (!tribute && p.Max > set.Count && p.Cards.Count > set.Count)
            {
                var most = new List<int>(set);
                for (int i = 0; i < cards.Count && most.Count < p.Max; i++) if (!most.Contains(cards[i].index)) most.Add(cards[i].index);
                into.Add(p.Select(most));
            }
            if (set.Count == 0) return;
            int swap = 0;                                              // the most valuable card of the set
            for (int i = 1; i < set.Count; i++)
                if (MaterialKeepCost(p.Cards[set[i]].Card.Code, goals) > MaterialKeepCost(p.Cards[set[swap]].Card.Code, goals)) swap = i;
            var swapped = p.Cards[set[swap]];
            for (int i = 0; i < cards.Count && into.Count < max; i++)
            {
                int index = cards[i].index;
                var c = p.Cards[index];
                if (set.Contains(index) || (tribute && c.Param < swapped.Param)) continue;
                if (c.Card.Code == swapped.Card.Code && c.Card.Location == swapped.Card.Location && c.Card.Controller == swapped.Card.Controller) continue;
                var other = new List<int>(set);
                other[swap] = index;
                into.Add(p.Select(other));
            }
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        internal static double MaterialKeepCost(uint code, IReadOnlyList<OcgGoal> goals)
        {
            double cost = StaticDisruptionValue(code);
            if (OcgLibrary.TryGetCard(code, out var row))
            {
                const uint ExtraTypes = 0x40 | 0x2000 | 0x800000 | 0x4000000 | OcgEraCards.TypeHyperdimension;
                if ((row.type & ExtraTypes) != 0) cost += 25.0;
                cost += System.Math.Max(0, row.atk) / 100.0;
            }
            if (goals != null)
            {
                for (int g = 0; g < goals.Count; g++)
                {
                    var goal = goals[g];
                    if (goal == null || !goal.Active) continue;
                    for (int r = 0; r < goal.Requirements.Count; r++)
                    {
                        var req = goal.Requirements[r];
                        if (!req.Opponent && req.Zone == OcgGoalZone.Monster && req.CardId == (int)code)
                            cost += 60.0;
                    }
                    for (int r = 0; r < goal.Placements.Count; r++)
                        if (!goal.Placements[r].Opponent && goal.Placements[r].Zone == OcgGoalZone.Monster && goal.Placements[r].CardId == (int)code)
                            cost += 60.0;
                    // Stepping stones are there to be used up.
                    for (int h = 0; h < goal.Hints.Count; h++)
                        if (goal.Hints[h].IsMaterial && goal.Hints[h].CardId == (int)code) { cost -= 60.0; break; }
                }
            }
            return cost;
        }

        // Indexed like the zones: monsters 0-6, then spells and traps from 7.
        static OcgThreat.Value[] Threats(OcgDuel duel, OcgPlayerBoard p, int player, int viewer)
        {
            var values = new OcgThreat.Value[p.MZone.Length + p.SZone.Length];
            for (int i = 0; i < p.MZone.Length; i++)
                if (p.MZone[i] != null) values[i] = OcgThreat.Of(duel, player, p.MZone[i], i, viewer);
            for (int i = 0; i < p.SZone.Length; i++)
                if (p.SZone[i] != null) values[p.MZone.Length + i] = OcgThreat.Of(duel, player, p.SZone[i], i, viewer);
            return values;
        }

        // What the opponent's cards can do to us. Effects for their own turn, and attackers, only matter if we do not
        // win this turn. Unknown set cards count as possible traps.
        internal const double DamageValue = 0.045;       // per point of battle damage

        // Cards banished only for a while (A Bao A Qu, S:P Little Knight) are back at the End Phase: they are not lost,
        // and an effect that sends its own monster away like that costs next to nothing.
        static double Away(OcgPlayerBoard p)
        {
            const uint Temporary = 0x4, ExtraTypes = 0x40 | 0x2000 | 0x800000 | 0x4000000;
            double s = 0;
            foreach (var c in p.Removed)
                if ((c.Reason & Temporary) != 0 && (c.Type & 1) != 0)
                    s += 26 + Math.Max(0, c.BaseAttack) / 80.0 + ((c.Type & ExtraTypes) != 0 ? 16 : 0) + StaticDisruptionValue(c.Code);
            return s;
        }

        static double OpposingField(OcgPlayerBoard p, OcgThreat.Value[] threats, bool winning)
        {
            double s = 0;
            for (int i = 0; i < p.MZone.Length; i++)
            {
                var c = p.MZone[i];
                if (c == null) continue;
                s += threats[i].Now * 1.5;
                if (!winning) s += threats[i].Later * 1.5 + (c.FaceUp ? 20 + Math.Max(0, c.Attack) / 35.0 : 12);
            }
            for (int i = 0; i < p.SZone.Length; i++)
            {
                var c = p.SZone[i];
                if (c == null) continue;
                if (!c.FaceUp) { s += 26; continue; }
                var threat = threats[p.MZone.Length + i];
                s += 2 + threat.Now * 1.5;
                if (!winning) s += threat.Later * 1.5;
            }
            return s;
        }

        static double Field(OcgPlayerBoard p, OcgThreat.Value[] threats)
        {
            bool live = OcgThreat.Available;
            const uint ExtraTypes = 0x40 | 0x2000 | 0x800000 | 0x4000000 | OcgEraCards.TypeHyperdimension;
            double s = 0;
            for (int i = 0; i < p.MZone.Length; i++)
            {
                var c = p.MZone[i];
                if (c == null) continue;
                bool isExtra = (c.Type & ExtraTypes) != 0;
                if (!c.FaceUp)
                {
                    // Face-down Set monster is worth less than keeping a card in hand (+12),
                    // preventing the bot from blindly Setting handtraps/bricks face-down on Turn 1.
                    s += 8;
                    continue;
                }
                // Low-level, low-ATK Main Deck monsters (e.g. Lv1-4 handtraps with 0-500 ATK) get reduced body value
                // below hand value (+12) so they stay in hand unless converted into Extra Deck bosses,
                // while high-level combo/disruption monsters (e.g. Lv8 1000 ATK Ars Magnas) keep full value (+38).
                bool lowMainBody = !isExtra && c.Level <= 4 && c.BaseAttack <= 500 && c.Attack <= 500;
                // What the card can do on the opponent's turn counts most, the body itself is material and attack.
                s += lowMainBody ? 10 : live ? 26 : 38;
                s += System.Math.Max(0, c.Attack) / (live ? 80.0 : 50.0);
                if (live) s += threats[i].Now * 1.4 + threats[i].Later * 0.5;
                if (isExtra)
                {
                    s += live ? 16 : 26;
                    if (!live) s += StaticDisruptionValue(c.Code);
                    if ((c.Type & OcgEraCards.TypeLink) != 0 && c.Link >= 2)
                        s += CountLinkedOwnMonsters(p, i, c.LinkMarker) * 10.0;
                }
                else if (!lowMainBody && !live)
                {
                    s += StaticDisruptionValue(c.Code) * 0.5;
                }
                s += c.Overlay.Count * 6;
            }
            var seenST = new HashSet<uint>();
            for (int i = 0; i < p.SZone.Length; i++)
            {
                var c = p.SZone[i];
                if (c == null) continue;
                if (i == 5) { s += 24; continue; }
                // Face-down Normal/Continuous/Equip/Ritual Spells do not disrupt on the opponent's turn;
                // only face-up S/T, Traps, and Quick-Play Spells earn backrow credit.
                // Deduplicate face-up S/T by code so redundant 2nd copies of the same Continuous Spell earn no extra score.
                bool usableSet = (c.Type & (OcgEraCards.TypeTrap | OcgEraCards.TypeQuickPlay)) != 0;
                if (live && (c.FaceUp || usableSet))
                {
                    var threat = threats[p.MZone.Length + i];
                    if (c.FaceUp && !seenST.Add(c.Code)) s += 1;
                    else s += 6 + threat.Now * 1.2 + threat.Later * 0.5;
                    continue;
                }
                if (c.FaceUp)
                {
                    if (seenST.Add(c.Code)) s += 18;
                    else s += 1;
                }
                else if (usableSet) s += 18;
                else s += 2;
            }
            return s;
        }

        // Counts own monsters in zones pointed to by a Link Monster at slot `seq` (0..4 MMZ, 5=EMZ L, 6=EMZ R).
        static int CountLinkedOwnMonsters(OcgPlayerBoard p, int seq, uint markers)
        {
            if (markers == 0) return 0;
            int count = 0;
            if (seq == 5 || seq == 6)
            {
                int center = seq == 5 ? 1 : 3;
                if ((markers & 0x01) != 0 && center - 1 >= 0 && p.MZone[center - 1] != null) count++; // Bottom-Left
                if ((markers & 0x02) != 0 && p.MZone[center] != null) count++;                        // Bottom
                if ((markers & 0x04) != 0 && center + 1 < 5 && p.MZone[center + 1] != null) count++; // Bottom-Right
            }
            else if (seq >= 0 && seq < 5)
            {
                if ((markers & 0x08) != 0 && seq - 1 >= 0 && p.MZone[seq - 1] != null) count++;      // Left
                if ((markers & 0x20) != 0 && seq + 1 < 5 && p.MZone[seq + 1] != null) count++;       // Right
            }
            return count;
        }
    }
}
