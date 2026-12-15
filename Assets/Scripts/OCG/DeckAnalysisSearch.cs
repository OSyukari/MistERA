using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        public sealed class RemovalStep
        {
            public readonly Ability ability;
            public readonly Activation activation;
            public readonly int[] selections;
            public readonly bool afterOpponentAction;
            internal RemovalStep(Ability ability, Activation activation, List<int> choices, bool wait)
            {
                this.ability = ability;
                this.activation = activation;
                selections = choices.ToArray();
                afterOpponentAction = wait;
            }
        }

        public sealed class RemovalResult
        {
            public readonly List<RemovalStep> steps = new List<RemovalStep>();
            public int branches { get; internal set; }
            public bool budgetReached { get; internal set; }
            public bool unsupportedChoice { get; internal set; }
            public DuelState outcome { get; internal set; }
            public int removedSlot { get; internal set; } = -1;
            public bool Found => outcome != null;
        }

        // Compare end pieces under identical opposing conditions. Keep the tested player
        // empty in the fixture so every branch has exactly the catalog's printed copies.
        public IEnumerable<(Piece piece, RemovalResult proof)> ProbeMonsters(
            DuelState opponentPosition, Func<DuelState, bool> opponentAction = null,
            int maxActivations = 5, int maxBranches = 512)
        {
            if (opponentPosition == null || !opponentPosition.UsesCatalog(catalog) ||
                opponentPosition.ChainCount != 0 || opponentPosition.Finished)
                throw new ArgumentException("Expected an open position from this catalog.");
            int player = 1 - opponentPosition.ActivePlayer;
            for (int i = 0; i < opponentPosition.Count; i++)
                if (opponentPosition.Owner(i) == player || opponentPosition.Controller(i) == player)
                    throw new ArgumentException("Reserve the non-turn player's cards for the probe.");
            foreach (var piece in Pieces)
            {
                if (!piece.card.type.Contains("Monster")) continue;
                var state = opponentPosition.Fork();
                // Do not let a freshly placed piece claim a past event from the fixture.
                state.BeginPhase(state.CurrentPhase);
                int source = state.Add(piece.card.id, player, CardZone.Monster);
                foreach (var other in Pieces)
                    for (int copy = other == piece ? 1 : 0; copy < other.card.copies; copy++)
                        state.Add(other.card.id, player, other.card.recipe == null ? CardZone.Deck : CardZone.ExtraDeck);
                yield return (piece, FindRemoval(state, player, source, opponentAction, maxActivations, maxBranches));
            }
        }

        // Offline probe. The caller provides the exact starting position and optionally one
        // opposing play. Passing on further responses is a scenario assumption, never a guarantee.
        public RemovalResult FindRemoval(DuelState position, int player, int source,
            Func<DuelState, bool> opponentAction = null, int maxActivations = 5, int maxBranches = 512) =>
            FindRemoval(position,player,source,opponentAction,maxActivations,maxBranches,false);

        private RemovalResult FindRemoval(DuelState position, int player, int source,
            Func<DuelState, bool> opponentAction, int maxActivations, int maxBranches, bool preferOpposingField)
        {
            if (position == null) throw new ArgumentNullException(nameof(position));
            if (maxActivations < 1 || maxBranches < 1) throw new ArgumentOutOfRangeException();
            if ((uint)player > 1 || (uint)source >= (uint)position.Count || position.Controller(source) != player ||
                position.ChainCount != 0 || position.ActivePlayer == player || !position.UsesCatalog(catalog))
                throw new ArgumentException("Expected an allied source in an open opponent-turn position from this catalog.");
            var search = new Probe(this, player, opponentAction, maxBranches, preferOpposingField);
            search.TrySource(position, source, null, maxActivations, false);
            search.result.steps.Reverse();
            return search.result;
        }

        private sealed class Probe
        {
            internal readonly RemovalResult result = new RemovalResult();
            private readonly DeckAnalysis analysis;
            private readonly int player, budget;
            private readonly Func<DuelState, bool> opponentAction;

            private readonly bool preferOpposingField;

            internal Probe(DeckAnalysis analysis, int player, Func<DuelState, bool> action, int budget,
                bool preferOpposingField)
            {
                this.analysis = analysis;
                this.player = player;
                opponentAction = action;
                this.budget = budget;
                this.preferOpposingField = preferOpposingField;
            }

            // A first successful witness can consume our own disruption to
            // trigger its removal. Try an opposing field target first.
            private bool Preferred(DuelState state, int slot) =>
                slot >= 0 && state.Controller(slot) != player && Field(state.Zone(slot));

            private bool Spend()
            {
                if (result.branches < budget) { result.branches++; return true; }
                result.budgetReached = true;
                return false;
            }

            internal bool TrySource(DuelState state, int slot, Ability required, int remaining, bool waited)
            {
                if (remaining == 0 || state.Finished || result.budgetReached ||
                    !analysis.pieces.TryGetValue(state.VisibleId(player, slot), out var piece)) return false;
                if (TryOffers(state, slot, piece, required, remaining, waited, false)) return true;
                if (waited || opponentAction == null || !Spend()) return false;
                var later = state.Fork();
                if (!opponentAction(later) || later.PendingChoice || later.Finished ||
                    later.ActivePlayer == player || later.Turn != state.Turn || later.Controller(slot) != player) return false;
                return TryOffers(later, slot, piece, required, remaining, true, true);
            }

            private bool TryOffers(DuelState state, int slot, Piece piece, Ability required, int remaining,
                bool waited, bool justWaited)
            {
                var offers = new List<Activation>();
                state.CollectOffers(player, offers, slot, slot + 1);
                for (int pass = preferOpposingField ? 0 : 1; pass <= 1; pass++)
                foreach (var offer in offers)
                {
                    if (offer.source != slot) continue;
                    if (preferOpposingField && Preferred(state,offer.target) != (pass == 0)) continue;
                    var node = piece.abilities[offer.abilityIndex];
                    if (required != null && required != node || node.removalDistance < 0 ||
                        node.removalDistance > remaining) continue;
                    if (!Spend()) return false;
                    var branch = state.Fork();
                    if (!branch.TryActivate(player, offer))
                        continue;
                    var choices = new List<int>();
                    if (branch.ChainCount > 0 && !branch.ResolveTop() && !branch.PendingChoice) continue;
                    if (!Finish(state, branch, node, offer, choices, remaining, waited)) continue;
                    result.steps.Add(new RemovalStep(node, offer, choices, justWaited));
                    return true;
                }
                return false;
            }

            private bool Finish(DuelState before, DuelState current, Ability node, Activation offer,
                List<int> choices, int remaining, bool waited)
            {
                if (current.PendingChoice)
                {
                    if (current.PendingAction is FusionAction or SilenceGroupAction or StrikerAction { kind: StrikerKind.Link }
                        || current.PendingDropletCount > 1)
                    {
                        result.unsupportedChoice = true;
                        return false;
                    }
                    var slots = new List<int>();
                    current.CollectChoices(player, slots);
                    if (slots.Count == 0 && current.MaySkip) slots.Add(-2); // accept a yes/no prompt
                    if (current.MaySkip) slots.Add(-1);
                    for (int pass = preferOpposingField ? 0 : 1; pass <= 1; pass++)
                    foreach (int selection in slots)
                    {
                        if (preferOpposingField && Preferred(current,selection) != (pass == 0)) continue;
                        if (!Spend()) return false;
                        var next = current.Fork();
                        bool resolved = next.ResolveTop(selection == -2 ? -1 : selection, selection != -1);
                        if (!resolved && !next.PendingChoice) continue;
                        choices.Add(selection);
                        if (Finish(before, next, node, offer, choices, remaining, waited)) return true;
                        choices.RemoveAt(choices.Count - 1);
                    }
                    return false;
                }
                if (current.ChainCount != before.ChainCount) return false;
                for (int i = 0; i < before.Count; i++)
                    if (before.Controller(i) != player && Field(before.Zone(i)) && !Field(current.Zone(i)))
                    {
                        result.outcome = current;
                        result.removedSlot = i;
                        return true;
                    }
                if (remaining <= 1 || current.ChainCount != 0) return false;
                foreach (var edge in node.feeds)
                {
                    if (edge.next.removalDistance < 0 || edge.next.removalDistance >= remaining) continue;
                    int paid = offer.cost;
                    if (edge.step < 0)
                    {
                        if (Follow(paid, edge)) return true;
                        continue;
                    }
                    var action = (CardAction)node.definition.steps[edge.step];
                    switch (action.use)
                    {
                        case Use.Source: if (Follow(offer.source, edge)) return true; break;
                        case Use.Target: if (Follow(offer.target, edge)) return true; break;
                        case Use.SecondTarget: if (Follow(offer.secondTarget, edge)) return true; break;
                        case Use.Choose:
                            foreach (int slot in choices) if (Follow(slot, edge)) return true;
                            break;
                    }
                }
                return false;

                bool Follow(int slot, Feed edge)
                {
                    return (uint)slot < (uint)before.Count && before.Zone(slot) == edge.from && current.Zone(slot) == edge.to &&
                        current.Controller(slot) == player && current.VisibleId(player, slot) == edge.next.source.id &&
                        TrySource(current, slot, edge.next, remaining - 1, waited);
                }
            }
        }
    }

    public sealed partial class DuelState
    {
        internal bool UsesCatalog(CardsDB db) => ReferenceEquals(catalog, db);
        internal DuelAction PendingAction => PendingChoice ?
            chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step] : null;
    }
}
