using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    // "Play what it can, then pass" (no planning). Used for the CPU seat until the real bot exists and for dark
    // duels. Deterministic: candidates are tried in a fixed priority order; `attempt` counts the core's rejections
    // of this prompt, so each retry takes the next candidate.
    public static class OcgSimpleBot
    {
        // Main actions per turn for the simple bot and the Easy planner. Medium (turn search) is not capped by this;
        // the host's repeated-board check (OcgDuelHost.Looping) guards every level against loops.
        public const int ActionsPerTurn = 24;

        // Takes no optional action: ends each phase and declines optional effects. Forced choices (discards,
        // mandatory triggers) and rejected replies fall back to Choose with no action budget left.
        public static OcgReply Passive(OcgPrompt p, int attempt, IList<uint> announceCodes)
        {
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                case OcgPromptKind.BattleCommand:
                    if (attempt == 0 && p.CanEndPhase) return p.EndPhase();
                    break;
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    return attempt % 2 == 0 ? p.No() : p.Yes();
            }
            return Choose(p, attempt, ActionsPerTurn, announceCodes);
        }

        public static OcgReply Choose(OcgPrompt p, int attempt, int actionsThisTurn, IList<uint> announceCodes)
        {
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                {
                    var c = new List<OcgReply>();
                    if (actionsThisTurn < ActionsPerTurn)
                    {
                        for (int i = 0; i < p.SpSummonable.Count; i++) c.Add(p.SpSummon(i));
                        for (int i = 0; i < p.Summonable.Count; i++) c.Add(p.Summon(i));
                        for (int i = 0; i < p.Activatable.Count; i++) c.Add(p.Activate(i));
                        for (int i = 0; i < p.SSettable.Count; i++) c.Add(p.SetSpellTrap(i));
                        if (p.Summonable.Count == 0) for (int i = 0; i < p.MSettable.Count; i++) c.Add(p.SetMonster(i));
                    }
                    if (p.CanBattlePhase) c.Add(p.BattlePhase());
                    if (p.CanEndPhase) c.Add(p.EndPhase());
                    return Pick(c, attempt, p.EndPhase());
                }
                case OcgPromptKind.BattleCommand:
                {
                    var c = new List<OcgReply>();
                    for (int i = 0; i < p.Attackers.Count; i++) c.Add(p.Attack(i));
                    if (p.CanMain2) c.Add(p.Main2());
                    if (p.CanEndPhase) c.Add(p.EndPhase());
                    return Pick(c, attempt, p.EndPhase());
                }
                case OcgPromptKind.SelectChain:
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Forced) return p.Chain(i);
                    return p.Pass();
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    return attempt % 2 == 0 ? p.Yes() : p.No();
                case OcgPromptKind.Option:
                case OcgPromptKind.AnnounceNumber:
                    return p.Choose(Wrap(attempt, p.Values.Count));
                case OcgPromptKind.StageAsk:
                    return p.Choose(attempt == 0 ? p.BotDefault : Wrap(attempt, p.Count));
                case OcgPromptKind.SelectCard:
                {
                    int k = p.Min > 0 ? p.Min : (p.Max > 0 && p.Cards.Count > 0 ? 1 : 0);
                    return p.Select(Rotated(p.Cards.Count, k, attempt));
                }
                case OcgPromptKind.SelectTribute:
                {
                    var order = Rotated(p.Cards.Count, p.Cards.Count, attempt);
                    var pick = new List<int>();
                    int sum = 0;
                    foreach (int i in order)
                    {
                        if (sum >= p.Min || pick.Count >= p.Max) break;
                        pick.Add(i);
                        sum += p.Cards[i].Param;
                    }
                    return p.Select(pick);
                }
                case OcgPromptKind.SelectUnselect:
                    if (p.Finishable || (p.Cancelable && p.Cards.Count == 0)) return p.Finish();
                    if (p.Cards.Count > 0) return p.Pick(Wrap(attempt, p.Cards.Count));
                    return p.Pick(p.Cards.Count + Wrap(attempt, p.Selected.Count));
                case OcgPromptKind.SelectPlace:
                case OcgPromptKind.SelectDisfield:
                {
                    var free = new List<OcgPlace>();
                    p.AvailablePlaces(free);
                    // Own zones first for placing, opponent zones first for disabling.
                    var own = new List<OcgPlace>();
                    var other = new List<OcgPlace>();
                    foreach (var z in free) (z.Player == p.Player ? own : other).Add(z);
                    var ordered = p.Kind == OcgPromptKind.SelectPlace ? own : other;
                    ordered.AddRange(p.Kind == OcgPromptKind.SelectPlace ? other : own);
                    var chosen = new List<OcgPlace>();
                    int need = p.Count > 0 ? p.Count : 1;
                    for (int i = 0; i < ordered.Count && chosen.Count < need; i++)
                        chosen.Add(ordered[(i + attempt) % ordered.Count]);
                    return p.Place(chosen);
                }
                case OcgPromptKind.SelectPosition:
                {
                    var bits = new List<int>();
                    foreach (int pos in new[] { OcgPosition.FaceUpAttack, OcgPosition.FaceUpDefense, OcgPosition.FaceDownDefense, OcgPosition.FaceDownAttack })
                        if ((p.Mask & pos) != 0) bits.Add(pos);
                    return p.Position(bits.Count > 0 ? bits[Wrap(attempt, bits.Count)] : OcgPosition.FaceUpAttack);
                }
                case OcgPromptKind.SelectCounter:
                {
                    var take = new int[p.Cards.Count];
                    int left = p.Count;
                    for (int i = 0; i < take.Length && left > 0; i++)
                    {
                        int n = p.Cards[i].Param < left ? p.Cards[i].Param : left;
                        take[i] = n;
                        left -= n;
                    }
                    return p.RemoveCounters(take);
                }
                case OcgPromptKind.SelectSum:
                {
                    var pick = new List<int>();
                    p.TryFindSum(pick);
                    return p.Select(pick);
                }
                case OcgPromptKind.SortCard:
                    return p.SortDefault();
                case OcgPromptKind.RockPaperScissors:
                    return p.Hand(1 + attempt % 3);
                case OcgPromptKind.AnnounceRace:
                case OcgPromptKind.AnnounceAttribute:
                {
                    uint v = 0;
                    int count = p.Count, seen = 0;
                    for (int bit = 0; bit < 32 && count > 0; bit++)
                        if ((p.Mask & (1u << bit)) != 0 && seen++ >= attempt % 32) { v |= 1u << bit; count--; }
                    if (v == 0)
                        for (int bit = 0; bit < 32 && count > 0; bit++)
                            if ((p.Mask & (1u << bit)) != 0) { v |= 1u << bit; count--; }
                    return p.Announce(v);
                }
                case OcgPromptKind.AnnounceCard:
                    // The core checks the code against the prompt's filter; walk the known codes until one passes.
                    return p.Announce(announceCodes != null && announceCodes.Count > 0 ? announceCodes[Wrap(attempt, announceCodes.Count)] : 0u);
            }
            return p.Pass();
        }

        static OcgReply Pick(List<OcgReply> candidates, int attempt, OcgReply fallback)
            => candidates.Count == 0 ? fallback : candidates[attempt % candidates.Count];

        static int Wrap(int attempt, int count) => count <= 0 ? 0 : attempt % count;

        // k indices starting at `attempt` (wrapping), so retries try a different set.
        static List<int> Rotated(int n, int k, int attempt)
        {
            var list = new List<int>(k);
            for (int i = 0; i < k && i < n; i++) list.Add((i + attempt) % n);
            return list;
        }
    }
}
