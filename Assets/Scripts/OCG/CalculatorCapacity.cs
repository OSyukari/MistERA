#if UNITY_5_3_OR_NEWER && !DUEL_BRIDGE
using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        // Conditional uses only. No opponent cards, chain links, attacks or outcomes
        // are generated. TryActivate always uses the stricter live legality gates.
        internal double CalculatorCapacity(int player, List<(int source, int ability, double value)> trace = null)
            => CalculatorCapacity(player, out _, trace);

        internal double CalculatorCapacity(int player, out int uses,
            List<(int source, int ability, double value)> trace = null, bool reservesOnly = false)
        {
            uses = 0;
            trace?.Clear();
            if (Finished || ActivePlayer == player || ChainCount != 0 || CurrentPhase != Phase.Main) return 0;
            List<Activation> candidates = null;
            for (int slot = 0; slot < Count; slot++)
            {
                if (Controller(slot) != player || Zone(slot) is CardZone.None or CardZone.Deck or CardZone.ExtraDeck or CardZone.Attached)
                    continue;
                var abilities = cards[slot].card.abilities;
                for (int i = 0; i < abilities.Count; i++)
                {
                    var a = abilities[i];
                    if (a.from != Zone(slot) && a.alternateFrom != Zone(slot) || a.timing == Timing.Main ||
                        reservesOnly && !AwaitingOpponent(a) ||
                        !ConditionalDisruption(a, out _) || !Available(player, slot, i, out _, out _, capacity: true) ||
                        Field(Zone(slot)) && MutedForBoard(slot)) continue;
                    (candidates ??= new List<Activation>()).Add(new Activation(slot, i, -1, -1, 0));
                }
            }
            if (candidates == null) return 0;

            // Search alternative payments on private forks. A discarded negate,
            // a shared name limit or spent LP cannot fund another interruption.
            int budget = 96, bestCount = 0;
            double bestValue = 0;
            var path = trace == null ? null : new List<(int, int, double)>();
            void Visit(DuelState state, int first, int count, double total)
            {
                for (int i = first; i < candidates.Count && budget > 0; i++)
                {
                    var activation = candidates[i];
                    int slot = activation.source, index = activation.abilityIndex;
                    if (!state.Available(player, slot, index, out var a, out _, capacity: true)) continue;
                    ConditionalDisruption(a, out bool negate);
                    var weight = DisruptionWeight(activation, negate);
                    int start = a.cost == null ? -1 : 0, end = a.cost == null ? 0 : state.Count;
                    for (int cost = start; cost < end && budget > 0; cost++)
                    {
                        if (!state.CostAllowed(a, player, slot, cost)) continue;
                        var paid = state.Preview(a, player, slot, cost);
                        if (!paid.CapacityTargets(player, slot, a, cost)) continue;
                        budget--;
                        int extra = negate ? state.RemainingDetachCosts(player, activation) : 0;
                        int n = Math.Max(1, extra);
                        double value = (extra > 0 ? 2 * (1 - Math.Pow(.5, n)) :
                            (double)weight.units / DeckAnalysis.BoardResult.FullUse) / weight.copies;
                        path?.Add((slot, index, value));
                        if (total + value > bestValue)
                        {
                            bestValue = total + value;
                            bestCount = count + n;
                            if (trace != null) { trace.Clear(); trace.AddRange(path); }
                        }
                        if (i + 1 < candidates.Count && budget > 0)
                        {
                            if (paid == state)
                            {
                                paid = state.Fork();
                                paid.Pay(a, player, slot, cost);
                            }
                            if (a.limit != Limit.None) paid.used.Add(state.Key(slot, player, a));
                            if (a.oncePerNameChain)
                                paid.used.Add((player, state.cards[slot].card.id, a.id, Limit.NameChain));
                            paid.WatchPaid(player, a);
                            if (extra > 1)
                                for (int j = 0; j < paid.Count; j++)
                                    if (paid.AttachedTo(j) == slot && paid.CostAllowed(a, player, slot, j))
                                        paid.Pay(a, player, slot, j);
                            Visit(paid, i + 1, count + n, total + value);
                        }
                        path?.RemoveAt(path.Count - 1);
                        if (extra > 0) break;
                    }
                }
            }
            Visit(this, 0, 0, 0);
            uses = bestCount;
            return bestValue;
        }

        // Final plans resolve field effects (including choices on resolution)
        // against supplied slots. A missing enemy chain or trigger stays conditional.
        private static bool AwaitingOpponent(DuelAbility a) => a.timing == Timing.Response ||
            a.on != DuelEvent.None && a.eventSide == Side.Opponent && !a.eventSelf;

        private bool CapacityTargets(int player, int source, DuelAbility a, int cost)
        {
            if (a.target?.side == Side.Mine)
            {
                bool found = false;
                for (int i = 0; i < Count; i++)
                    if (TargetAllowed(a, player, source, i, cost)) { found = true; break; }
                if (!found) return false;
            }
            else if (a.target == null && a.steps[0] is CardAction { use: Use.Choose, choice: { side: Side.Mine } } &&
                !TargetAllowed(a, player, source, -1, cost)) return false;
            return a.secondTarget?.side != Side.Mine || Exists(a.secondTarget, player, source);
        }

        private static bool ConditionalDisruption(DuelAbility a, out bool negate)
        {
            negate = false;
            bool removal = false;
            foreach (var step in a.steps)
            {
                if (step is NegateAction) { negate = true; return true; }
                if (step is RuleAction { kind: RuleKind.BanishSource or RuleKind.DestroyFieldSource or
                        RuleKind.SendOthers or RuleKind.ClearOthers or RuleKind.SilenceOpponents } ||
                    step is TacticsAction { kind: Tactic.Droplet } || step is SilenceGroupAction ||
                    step is TributeTokenAction || step is LinkWithTargetAction)
                    removal = true;
                if (step is not CardAction card) continue;
                var q = card.use == Use.Target ? a.target : card.use == Use.SecondTarget ? a.secondTarget : card.choice;
                if (step is TemporaryAction { pair: true } && a.secondTarget?.side != Side.Mine) q = a.secondTarget;
                if (q == null || q.side == Side.Mine || !q.Includes(CardZone.Monster) && !q.Includes(CardZone.BackRow)) continue;
                if (step is TemporaryAction || step is ModifyAction { change: Change.Silence } ||
                    step is ZoneAction move && !Field(move.to)) removal = true;
            }
            return removal;
        }

#if UNITY_EDITOR
        internal static void CheckCalculatorCapacity(CardsDB deck)
        {
            CheckCalculatorTargets(deck);
            const int ash = 14558128, abao = 4731783;
            var s = new DuelState(deck);
            s.Add(abao, 0, CardZone.Monster);
            int first = s.Add(ash, 0, CardZone.Hand);
            s.BeginPhase(Phase.End);
            s.BeginPhase(Phase.Main, true);
            if (s.CalculatorCapacity(0, out int uses) != 1 || uses != 1 || s.TryActivate(0, first, 0, first))
                throw new InvalidOperationException("A shared discard cannot also negate an absent activation.");
            s.Add(ash, 0, CardZone.Hand);
            s.Add(ash, 0, CardZone.Hand);
            if (s.CalculatorCapacity(0, out uses) != 2 || uses != 2 || s.Zone(first) != CardZone.Hand || s.Count != 4)
                throw new InvalidOperationException("Capacity must preserve the board and respect name limits.");
            if (s.CalculatorCapacity(0, out uses, reservesOnly: true) != 1 || uses != 1)
                throw new InvalidOperationException("Resolve destruction on the board. Reserve only the conditional negate.");
            s = new DuelState(deck);
            int engraver = s.Add(60764609, 0, CardZone.Monster);
            int lacrima = s.Add(46640168, 0, CardZone.Monster);
            int caesar = s.Add(79559912, 0, CardZone.ExtraDeck);
            if (!s.TrySummon(0, caesar, new[] { engraver, lacrima })) throw new InvalidOperationException("Caesar setup failed.");
            s.BeginPhase(Phase.End);
            s.BeginPhase(Phase.Main, true);
            if (s.CalculatorCapacity(0, out uses) != 1.5 || uses != 2 || s.AttachedTo(engraver) != caesar)
                throw new InvalidOperationException("Expected two weighted, unspent detach responses.");
        }

        static void CheckCalculatorTargets(CardsDB deck)
        {
            var state = new DuelState(deck) { OpeningProjection = true };
            int source = state.Add(36326160, 0, CardZone.Monster);
            int target = state.Count;
            state.AddAnyCard();
            var query = new CardQuery { zone = CardZone.Hand, side = Side.Mine };
            var effect = new DuelAbility { id = "test", timing = Timing.Main, from = CardZone.Monster,
                target = query, steps = new List<DuelAction> {
                    new ZoneAction { use = Use.Target, to = CardZone.Graveyard, reason = MoveReason.Move } } };
            var copy = state.cards[source];
            copy.card = new CardsDB.CardInfo { id = 36326160, type = "Effect Monster",
                abilities = new List<DuelAbility> { effect } };
            state.cards[source] = copy;
            query.exceptType = "Spell Card";
            if (state.TryActivate(0, source, 0, target: target))
                throw new InvalidOperationException("Unknown card passed a negative type constraint.");
            query.exceptType = null;
            query.filter = new CardFilter { monster = true };
            if (state.TryActivate(0, source, 0, target: target))
                throw new InvalidOperationException("Unknown card passed a monster constraint.");
            query.filter = null;
            if (!state.TryActivate(0, source, 0, target: target) || !state.ResolveTop() ||
                state.Zone(target) != CardZone.Graveyard)
                throw new InvalidOperationException("Unrestricted hand target must resolve normally.");

            var live = new DuelState(deck);
            int known = live.Add(36326160, 1, CardZone.Monster);
            int hidden = live.Add(14558128, 1, CardZone.BackRow, false);
            var masked = live.CalculatorSample();
            var field = new CardQuery { zone = CardZone.BackRow, side = Side.Opponent };
            if (masked.EraCard(known).id != 36326160 || masked.EraCard(hidden).id != 0 ||
                !masked.Matches(field, 0, -1, hidden, true) || live.EraCard(hidden).id != 14558128)
                throw new InvalidOperationException("Hidden field card must remain anonymous and targetable.");
        }
#endif
    }
}
#endif
