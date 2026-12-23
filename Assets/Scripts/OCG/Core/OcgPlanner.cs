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

        byte[] snapshot, masked;
        readonly OcgPrompt preview = new OcgPrompt();
        readonly OcgBoard board = new OcgBoard();

        public OcgReply Choose(OcgDuel duel, OcgPrompt prompt, int retries, int actionsThisTurn, IList<uint> announceCodes)
        {
            var simple = OcgSimpleBot.Choose(prompt, retries, actionsThisTurn, announceCodes);
            if (retries > 0) return simple;         // the core rejected a planned reply: walk the simple order
            var options = Options(prompt, actionsThisTurn);
            if (options.Count <= 1) return options.Count == 1 ? options[0] : simple;

            int me = prompt.Player;
            // Previews run on a masked copy of the moment (fog of war); the real state is restored at the end.
            snapshot = duel.SaveSnapshot(snapshot);
            duel.MaskHidden(me, (uint)(duel.Turn * 7919 + options.Count + snapshot.Length));
            masked = duel.SaveSnapshot(masked);
            int best = 0;
            double bestScore = double.MinValue;
            for (int i = 0; i < options.Count && i < MaxOptions; i++)
            {
                duel.LoadSnapshot(masked);
                double score = Simulate(duel, options[i], me, announceCodes);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            duel.LoadSnapshot(snapshot);
            return options[best];
        }

        // Options worth comparing. Prompts with nothing to weigh (zones, sorting, counters...) return none.
        internal static List<OcgReply> Options(OcgPrompt p, int actionsThisTurn)
        {
            var o = new List<OcgReply>();
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                    if (actionsThisTurn < OcgSimpleBot.ActionsPerTurn)
                    {
                        for (int i = 0; i < p.SpSummonable.Count; i++) o.Add(p.SpSummon(i));
                        for (int i = 0; i < p.Summonable.Count; i++) o.Add(p.Summon(i));
                        for (int i = 0; i < p.Activatable.Count; i++) o.Add(p.Activate(i));
                        for (int i = 0; i < p.MSettable.Count; i++) o.Add(p.SetMonster(i));
                        for (int i = 0; i < p.SSettable.Count; i++) o.Add(p.SetSpellTrap(i));
                        for (int i = 0; i < p.Repositionable.Count; i++) o.Add(p.Reposition(i));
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
                    for (int i = 0; i < p.Activatable.Count; i++) if (!forced || p.Activatable[i].Forced) o.Add(p.Chain(i));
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
                    // Single picks (searches, targets): weigh each candidate. Multi-picks use the simple order.
                    if (p.Min == 1 && p.Max == 1)
                        for (int i = 0; i < p.Cards.Count; i++) o.Add(p.Select(new[] { i }));
                    break;
                case OcgPromptKind.StageAsk:
                    o.Add(p.Choose(p.BotDefault));     // events are not planned
                    break;
            }
            return o;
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

        double Score(OcgDuel duel, int me) => Score(duel, me, board);

        // Board score from `me`'s side: LP difference, field presence (ATK-weighted), backrow, hand, Extra Deck plays.
        internal static double Score(OcgDuel duel, int me, OcgBoard board) =>
            EvaluateBoard(duel, me, board, null, 0.0, out _).Total;

        public static OcgScoreBreakdown EvaluateBoard(OcgDuel duel, int me, OcgBoard board,
            IReadOnlyList<OcgGoal> goals, double hintBonus, out OcgGoalEvaluation goalEval)
        {
            goalEval = null;
            board.Read(duel);
            var a = board.Players[me];
            var b = board.Players[1 - me];
            var bd = new OcgScoreBreakdown { HintBonus = hintBonus };
            if (a.LP <= 0 && b.LP > 0) { bd.WinLoss = -1e7; bd.Total = -1e7; return bd; }
            if (b.LP <= 0 && a.LP > 0) { bd.WinLoss = 1e7; bd.Total = 1e7; return bd; }
            bd.LpDiff = (a.LP - b.LP) * 0.05;
            bd.OwnField = Field(a);
            bd.OppField = -Field(b) * 1.1;
            bd.OwnHand = a.HandCount * 12;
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
            bd.Total = bd.LpDiff + bd.OwnField + bd.OppField + bd.OwnHand + bd.OppHand + bd.OwnGrave + bd.GoalBonus + bd.HintBonus;
            return bd;
        }

        static double Field(OcgPlayerBoard p)
        {
            const uint ExtraTypes = 0x40 | 0x2000 | 0x800000 | 0x4000000 | OcgEraCards.TypeHyperdimension;
            double s = 0;
            foreach (var c in p.MZone)
            {
                if (c == null) continue;
                s += 40;
                if (c.FaceUp) s += System.Math.Max(0, c.Attack) / 50.0;
                if ((c.Type & ExtraTypes) != 0) s += 15;
                s += c.Overlay.Count * 4;
            }
            for (int i = 0; i < p.SZone.Length; i++)
                if (p.SZone[i] != null) s += i == 5 ? 25 : 18;
            return s;
        }
    }
}
