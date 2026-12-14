using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Card = CardsDB.CardInfo;
using Move = MistEra.Duels.EraDuelSave.Move;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        // Like Duel Lab's planning sample, keep card slots and known deck
        // composition, but give the search no knowledge of actual draw order.
        internal DuelState CalculatorSample()
        {
            var sample = Fork();
            sample.deck.Sort();
            sample.ShuffleOpening(137);
            sample.Shuffle(1);
            for (int i = 0; i < Count; i++)
                if (Controller(i) != ActivePlayer && VisibleId(ActivePlayer, i) == 0)
                    sample.MaskCalculatorCard(i);
            return sample;
        }

        internal void MaskCalculatorCard(int slot)
        {
            IgnoreBoardDraw(Controller(slot), slot);
            var copy = cards[slot];
            copy.originalAttack = copy.originalDefense = copy.copiedName = 0;
            copy.eraOriginal = null;
            cards[slot] = copy;
        }
    }

    public sealed partial class EraDuelHost
    {
        internal bool CanCalculateCombo => !Busy && !Finished && Viewer == state.ActivePlayer &&
            !state.PendingChoice && state.ChainCount == 0 && !state.EraBattle &&
            (state.CurrentPhase == Phase.Main || state.CurrentPhase == Phase.Battle);

        internal sealed class ComboHint
        {
            internal int hand, damage, power;
            internal readonly List<ComboStep> steps = new List<ComboStep>();
        }

        // Store definition references only. Localization is done on the UI thread.
        internal sealed class ComboStep
        {
            internal string action;
            internal Card card;
            internal int effect;
            internal readonly List<Card> payment = new List<Card>();
            internal readonly List<Card> targets = new List<Card>();
        }

        internal Task<List<ComboHint>> CalculateComboAsync(CancellationToken cancellation)
        {
            if (!CanCalculateCombo) throw new InvalidOperationException("Not an open duel decision.");
            var sample = state.CalculatorSample();
            return Task.Run(() => ComboProjection.Search(sample, cancellation), cancellation);
        }

        // Search the current turn for either seat. The shared offline component
        // library accepts only player-zero opening Main Phase positions.
        static class ComboProjection
        {
            const int Width = 12, Depth = 16, BranchLimit = 1400, Routes = 3;

            sealed class Route
            {
                internal DuelState state;
                internal Route previous;
                internal Move move;
                internal int score, order, first;
                internal bool settled => state.ChainCount == 0 && !state.PendingChoice && !state.EraBattle;
            }

            static int Compare(Route a, Route b) => a.score == b.score ?
                a.order.CompareTo(b.order) : b.score.CompareTo(a.score);

            internal static List<ComboHint> Search(DuelState root, CancellationToken token)
            {
                int player = root.ActivePlayer, branches = 0;
                var frontier = new List<Route> { new Route { state = root } };
                var best = new Dictionary<int, Route>();
                for (int depth = 0; depth < Depth && frontier.Count > 0 && branches < BranchLimit; depth++)
                {
                    var next = new List<Route>();
                    foreach (var parent in frontier)
                    {
                        token.ThrowIfCancellationRequested();
                        int limit = Math.Min(BranchLimit, branches + 48);
                        foreach (var move in Moves(parent.state))
                        {
                            token.ThrowIfCancellationRequested();
                            if (branches >= limit) break;
                            branches++;
                            var fork = parent.state.Fork();
                            try { Execute(fork, move, player); }
                            catch (InvalidDataException) { continue; }
                            // Simulated draws may pay generic costs, but their
                            // names and abilities cannot appear in a projection.
                            for (int i = 0; i < parent.state.Count; i++)
                                if (parent.state.Zone(i) == CardZone.Deck && fork.Zone(i) != CardZone.Deck &&
                                    !Selected(parent.state, player, move, i))
                                    fork.MaskCalculatorCard(i);
                            int first = parent.first;
                            if (first == 0 && move.slot >= 0)
                                first = parent.state.EraCard(move.slot).id;
                            var line = new Route { previous = parent, state = fork, move = move,
                                score = Score(fork, player), order = branches, first = first };
                            if (first != 0 && line.settled && fork.Life(player) > 0 &&
                                (!best.TryGetValue(first, out var prior) || Compare(line, prior) < 0))
                                best[first] = line;
                            if (!fork.Finished) next.Add(line);
                        }
                        if (branches >= BranchLimit) break;
                    }
                    next.Sort(Compare);
                    if (next.Count > Width) next.RemoveRange(Width, next.Count - Width);
                    frontier = next;
                }
                var ranked = new List<Route>(best.Values);
                ranked.Sort(Compare);
                var result = new List<ComboHint>();
                foreach (var route in ranked)
                {
                    if (result.Count == Routes) break;
                    var hint = new ComboHint { damage = root.Life(1-player) - route.state.Life(1-player) };
                    for (int i = 0; i < route.state.Count; i++)
                    {
                        if (route.state.Controller(i) != player) continue;
                        if (route.state.Zone(i) == CardZone.Hand) hint.hand++;
                        if (route.state.Zone(i) == CardZone.Monster && !route.state.EraDefending(i))
                            hint.power += route.state.VisibleAttack(player, i) ?? 0;
                    }
                    for (var point = route; point.previous != null; point = point.previous)
                    {
                        var step = Describe(point.previous.state, point.move);
                        if (step != null) hint.steps.Add(step);
                    }
                    hint.steps.Reverse();
                    result.Add(hint);
                }
                return result;
            }

            static bool Selected(DuelState before, int player, Move move, int slot)
            {
                if (move.kind == Kind.Accept && (move.slot == slot ||
                    move.materials != null && Array.IndexOf(move.materials, slot) >= 0))
                    return before.ChoiceId(player, slot) != 0 || before.BoardGroupVisible(player, slot);
                return move.kind == Kind.Activate && before.Controller(slot) == player &&
                    (move.cost == slot || move.materials != null && Array.IndexOf(move.materials, slot) >= 0);
            }

            static int Score(DuelState s, int p)
            {
                if (s.Finished) return s.Life(p) > 0 ? int.MaxValue : int.MinValue;
                int score = s.Life(p) - s.Life(1-p);
                for (int i = 0; i < s.Count; i++)
                {
                    int sign = s.Controller(i) == p ? 1 : -1;
                    switch (s.Zone(i))
                    {
                        case CardZone.Hand: score += sign * 400; break;
                        case CardZone.Monster: score += sign * (800 + (s.VisibleAttack(p, i) ?? 0) / 3); break;
                        case CardZone.BackRow: score += sign * 450; break;
                    }
                }
                return score;
            }

            static IEnumerable<Move> Moves(DuelState s)
            {
                int p = s.ActivePlayer;
                if (s.PendingChoice)
                {
                    if (s.ChoosingPlayer != p) yield break;
                    bool grouped = false;
                    foreach (var group in s.BoardGroups())
                    {
                        grouped = true;
                        yield return new Move(Kind.Accept, materials: group);
                    }
                    if (!grouped)
                    {
                        var choices = new List<int>();
                        s.CollectChoices(p, choices);
                        if (!s.PendingOpening && s.PendingHallowed)
                        {
                            foreach (int slot in choices)
                                foreach (var group in s.HallowedGroups(slot))
                                    yield return new Move(Kind.Accept, slot, materials: group);
                        }
                        else if (!s.PendingOpening && (s.EraFusionChoice ||
                            s.PendingAction is StrikerAction { kind: StrikerKind.Link }))
                        {
                            var groups = new List<SummonOffer>();
                            s.CollectSummons(p, groups);
                            foreach (var g in groups)
                                if (choices.Contains(g.slot))
                                    yield return new Move(Kind.Accept, g.slot, materials: g.materials);
                        }
                        else foreach (int slot in choices)
                        {
                            yield return new Move(Kind.Accept, slot);
                            if (!s.PendingOpening && s.PendingSearchChoice)
                                yield return new Move(Kind.Accept, slot) { setSearch = true };
                        }
                        if (s.MaySkip && choices.Count == 0) yield return new Move(Kind.Accept);
                    }
                    if (s.MaySkip) yield return new Move(Kind.Decline);
                    yield break;
                }

                var offers = new List<Activation>();
                s.CollectActivations(p, offers);
                bool mandatory = offers.Exists(a => s.EraCard(a.source).abilities[a.abilityIndex].mandatory);
                if (!mandatory)
                {
                    var other = new List<Activation>();
                    s.CollectActivations(1-p, other);
                    if (other.Exists(a => s.EraCard(a.source).abilities[a.abilityIndex].mandatory)) yield break;
                }
                if (!mandatory && s.ChainCount > 0)
                {
                    yield return new Move(Kind.Resolve) { choosePartners = s.BoardZeroReady };
                    yield break;
                }
                foreach (var a in offers)
                {
                    var ability = s.EraCard(a.source).abilities[a.abilityIndex];
                    if (ability.mandatory == mandatory && s.VisibleId(p, a.source) != 0)
                        yield return new Move(a, ability.id);
                }
                if (mandatory) yield break;
                if (s.EraBattle)
                {
                    yield return new Move(Kind.Damage);
                    yield break;
                }
                if (s.CurrentPhase == Phase.Battle)
                {
                    for (int i = 0; i < s.Count; i++)
                    {
                        if (s.Controller(i) != p || s.Zone(i) != CardZone.Monster) continue;
                        yield return new Move(Kind.Attack, i, -1);
                        for (int j = 0; j < s.Count; j++)
                            if (s.Controller(j) != p && s.Zone(j) == CardZone.Monster && s.VisibleId(p, j) != 0)
                                yield return new Move(Kind.Attack, i, j);
                    }
                    if (!s.MachineMustAttack()) yield return new Move(Kind.Phase, target: (int)Phase.Main);
                    yield break;
                }

                var summons = new List<SummonOffer>();
                s.CollectSummons(p, summons);
                foreach (var g in summons)
                    if (s.VisibleId(p, g.slot) != 0)
                        yield return new Move(g.normal ? Kind.Normal : Kind.Summon, g.slot, materials:g.materials);
                if (s.Turn > 1 && !s.EraSecondMain) yield return new Move(Kind.Phase, target:(int)Phase.Battle);
                for (int i = 0; i < s.Count; i++)
                    if (s.Controller(i) == p && s.Zone(i) == CardZone.Hand && s.EraCard(i).type == "Trap Card")
                        yield return new Move(Kind.Set, i);
            }

            static ComboStep Describe(DuelState s, Move move)
            {
                if (move.kind == Kind.Damage || move.kind == Kind.Resolve) return null;
                Card Name(int i) => i >= 0 && (s.VisibleId(s.ActivePlayer, i) != 0 ||
                    s.ChoiceId(s.ActivePlayer, i) != 0 || s.BoardGroupVisible(s.ActivePlayer, i) ||
                    s.Zone(i) == CardZone.Deck && s.Controller(i) == s.ActivePlayer &&
                    move.kind != Kind.Accept) ? s.EraCard(i) : null;
                var step = new ComboStep { card = Name(move.slot) };
                void Add(List<Card> list, int[] group, int individual)
                {
                    if (group != null) foreach (int member in group) list.Add(Name(member));
                    else if (individual >= 0) list.Add(Name(individual));
                }
                switch (move.kind)
                {
                    case Kind.Normal: step.action = "Normal summon"; break;
                    case Kind.Summon: step.action = "Summon"; break;
                    case Kind.Set: step.action = "Set"; break;
                    case Kind.Activate:
                        step.action = "Activate";
                        step.effect = move.abilityIndex + 1;
                        Add(step.payment, move.materials, move.cost);
                        Add(step.targets, move.targets, move.target);
                        if (move.targets == null && move.secondTarget >= 0) step.targets.Add(Name(move.secondTarget));
                        break;
                    case Kind.Accept:
                        step.action = move.setSearch ? "Set" : move.slot >= 0 && step.card == null ?
                            "Top of deck" : "Accept";
                        break;
                    case Kind.Decline: step.action = "Decline"; break;
                    case Kind.Phase: step.action = (Phase)move.target == Phase.Battle ? "Battle" : "Main 2"; break;
                    case Kind.Attack:
                        step.action = move.target < 0 ? "Direct attack" : "Board attack";
                        if (move.target >= 0) step.targets.Add(Name(move.target));
                        break;
                }
                if (move.kind != Kind.Activate) Add(step.targets, move.materials, -1);
                return step;
            }
        }
    }
}
