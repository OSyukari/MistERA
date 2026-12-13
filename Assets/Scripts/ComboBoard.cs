using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        public sealed class BoardEvidence
        {
            public readonly int source, abilityIndex, affected;
            public readonly PieceRole kind;
            public readonly Activation activation;
            public readonly RemovalResult route;
            internal readonly int[] targets;
            internal readonly int draws;
            internal readonly bool flexible;
            internal int provider, committedCopies, firstUnits;

            internal BoardEvidence(Activation activation, int affected, PieceRole kind, RemovalResult route = null,
                int[] targets = null, int draws = 0, bool flexible = false)
            {
                this.activation = activation;
                source = activation.source;
                abilityIndex = activation.abilityIndex;
                this.affected = affected;
                this.kind = kind;
                this.route = route;
                this.targets = targets;
                this.draws = draws;
                this.flexible = flexible;
            }
        }

        public sealed class BoardResult
        {
            public int removals, negations, silences, branches;
            // Each live evidence entry represents one use, even for a group.
            // Keep the latter separate from interactions actually seen in the probe.
            internal int control, protectedControl, repeatNegations, disruptionSources;
            // Fixed point keeps halves, thirds and tenths exact for up to three copies.
            internal const int FullUse = 300, SummonNegate = 210, RepeatUse = 90;
            internal int disruptionUnits;
            internal int responseDraws, flexibleUses, responseHandDelta, extraTargets;
            // Successful alternatives may compete for costs. Use variety only to break ties.
            public readonly HashSet<int> provenSources = new HashSet<int>();
            internal int effectKinds;
            internal PieceRole demonstrated;
            public bool incomplete;
            public readonly List<BoardEvidence> evidence = new List<BoardEvidence>();
        }

        // Compare lines in the same scenario. The callbacks must act only on their
        // fork. Live probes can test independent responses in successive windows.
        public BoardResult EvaluateBoard(DuelState main, Action<DuelState> setup, Func<DuelState, bool> play,
            IReadOnlyCollection<int> unknown, int budget = 256, bool live = false)
        {
            if (main == null || !main.UsesCatalog(catalog) || main.ChainCount != 0 ||
                main.Finished || main.CurrentPhase != Phase.Main)
                throw new ArgumentException("Expected a live open main phase from this catalog.", nameof(main));
            if (budget < 1) throw new ArgumentOutOfRangeException(nameof(budget));
            var state = main.Fork();
            int player = state.ActivePlayer;
            if (unknown != null)
                foreach (int slot in unknown) state.IgnoreBoardDraw(player, slot);
            state.BeginPhase(Phase.End);
            state.BeginPhase(Phase.Main, true);
            setup?.Invoke(state);
            if (state.ActivePlayer == player || state.CurrentPhase != Phase.Main || state.ChainCount != 0)
                throw new ArgumentException("Setup must leave an open opposing main phase.", nameof(setup));
            var search = new BoardProbe(this, player, play, budget, live ? state : null);
            search.Visit(state, false);
            return search.result;
        }

        private sealed class BoardProbe
        {
            internal readonly BoardResult result = new BoardResult();
            private readonly DeckAnalysis analysis;
            private readonly int player, budget;
            private readonly Func<DuelState, bool> play;
            private readonly DuelState liveBoard;
            private readonly List<BoardEvidence> path = new List<BoardEvidence>();
#if DUEL_DIAGNOSTICS
            private int revivalDraws;
#endif

            internal BoardProbe(DeckAnalysis analysis, int player, Func<DuelState, bool> play, int budget,
                DuelState liveBoard)
            {
                this.analysis = analysis;
                this.player = player;
                this.play = play;
                this.budget = budget;
                this.liveBoard = liveBoard;
            }

            private bool Spend()
            {
                if (result.branches >= budget) { result.incomplete = true; return false; }
                result.branches++;
                return true;
            }

            private bool AlreadyAffected(int slot)
            {
                foreach (var step in path)
                    if (step.affected == slot || step.targets != null && Array.IndexOf(step.targets,slot) >= 0) return true;
                return false;
            }

            private void AddEvidence(BoardEvidence evidence)
            {
                result.provenSources.Add(evidence.source);
                if ((result.demonstrated & evidence.kind) == 0)
                {
                    result.demonstrated |= evidence.kind;
                    result.effectKinds++;
                }
                if (liveBoard != null)
                {
                    var activation = Provider(evidence);
                    evidence.provider = activation.source;
                    (evidence.firstUnits,evidence.committedCopies) =
                        liveBoard.DisruptionWeight(activation,evidence.kind == PieceRole.Negate);
                }
                path.Add(evidence);
            }

            private void Continue(DuelState state, bool played, BoardEvidence evidence)
            {
                if (AlreadyAffected(evidence.affected)) return;
                AddEvidence(evidence);
                ContinuePath(state, played);
                path.RemoveAt(path.Count - 1);
            }

            private Activation Provider(BoardEvidence item)
            {
                // An enabler can spend a card already providing another use.
                // A revived monster, however, depends on its revival source.
                if (item.route == null) return item.activation;
                var steps = item.route.steps;
                var last = steps[steps.Count - 1].activation;
                return last.source < liveBoard.Count && Field(liveBoard.Zone(last.source)) ? last : item.activation;
            }

            private bool PreferLivePath(DuelState state)
            {
                int control = 0, protection = 0, reserves = 0;
                int draws = 0, flexible = 0, extraTargets = 0;
#if DUEL_DIAGNOSTICS
                draws = revivalDraws;
#endif
                // Count physical cards on this payable path only. provenSources
                // includes incompatible branches, and reserves share their host.
                int sources = 0, units = 0;
                for (int index = 0; index < path.Count; index++)
                {
                    var item = path[index];
                    int source = item.provider;
                    // Credit the strongest first use regardless of activation order.
                    int priorBest = 0;
                    for (int i = 0; i < index; i++)
                        if (path[i].provider == source)
                            priorBest = Math.Max(priorBest,path[i].firstUnits / path[i].committedCopies);
                    int first = item.firstUnits / item.committedCopies;
                    int repeat = BoardResult.RepeatUse / item.committedCopies;
                    if (priorBest == 0) { sources++; units += first; }
                    else units += repeat + Math.Max(0,first - priorBest);
                    draws += item.draws;
                    if (item.flexible) flexible++;
                    if (item.targets != null) extraTargets += item.targets.Length - 1;
                    int extra = 0;
                    if (item.kind == PieceRole.Negate)
                    {
                        // Recheck remaining costs on this exact branch after other plays.
                        extra = state.RemainingDetachCosts(player, item.activation);
                        reserves += extra;
                        units += extra * repeat;
                        control += 1 + extra;
                    }
                    else if (item.kind == PieceRole.Silence) control++;
                    if (source < liveBoard.Count && Field(liveBoard.Zone(source)) &&
                        liveBoard.ProtectedFromTargeting(source)) protection += 1 + extra;
                }
                if (units < result.disruptionUnits ||
                    units == result.disruptionUnits && sources < result.disruptionSources) return false;
                int handDelta = 0;
                for (int i = 0; i < state.Count; i++)
                {
                    if (state.Controller(i) == player && state.Zone(i) == CardZone.Hand) handDelta++;
                    if (i < liveBoard.Count && liveBoard.Controller(i) == player && liveBoard.Zone(i) == CardZone.Hand) handDelta--;
                }
                // Compare compatible payments before optional modes and coverage.
                if (units == result.disruptionUnits && sources == result.disruptionSources)
                {
                    int value = 2 * handDelta + flexible + protection;
                    int prior = 2 * result.responseHandDelta + result.flexibleUses + result.protectedControl;
                    int primary = control - reserves, priorPrimary = result.control - result.repeatNegations;
                    if (value < prior || value == prior && (primary < priorPrimary ||
                        primary == priorPrimary && extraTargets <= result.extraTargets)) return false;
                }
                result.disruptionUnits = units;
                result.disruptionSources = sources;
                result.responseDraws = draws;
                result.responseHandDelta = handDelta;
                result.flexibleUses = flexible;
                result.extraTargets = extraTargets;
                result.control = control;
                result.protectedControl = protection;
                result.repeatNegations = reserves;
                return true;
            }

            private void ContinuePath(DuelState state, bool played)
            {
                if (liveBoard == null ? path.Count > result.evidence.Count : PreferLivePath(state))
                {
                    result.evidence.Clear();
                    result.evidence.AddRange(path);
                    result.removals = result.negations = result.silences = 0;
                    foreach (var item in path)
                    {
                        if (item.kind == PieceRole.Negate) result.negations++;
                        else if (item.kind == PieceRole.Silence) result.silences++;
                        else result.removals++;
                    }
                }
                if (state.ChainCount == 0 && !state.Finished) Visit(state, played);
            }

            private bool PlayOnce(DuelState state)
            {
                int turn = state.Turn;
                return play(state) && state.ActivePlayer != player && state.Turn == turn &&
                    !state.Finished && !state.PendingChoice && state.ChainCount <= 1;
            }

            internal void Visit(DuelState state, bool played)
            {
                if (state.Finished) return;
                bool canWait = !played && play != null;
                // Check immediate responses before a large removal search can
                // exhaust the budget. Keep the unplayed state for removal routes.
                if (liveBoard != null && canWait && Spend())
                {
                    var attempt = state.Fork();
                    if (PlayOnce(attempt)) Visit(attempt, true);
                }
                if (liveBoard != null && played && play != null && state.ChainCount == 0 &&
                    path.Count > 0 && path[path.Count-1].kind == PieceRole.Negate && HasOtherNegator(state) && Spend())
                {
                    var again = state.Fork();
                    if (PlayOnce(again) && again.ChainCount == 1 && !AlreadyAffected(again.BoardChainSource))
                        Visit(again,true);
                }
                if (state.ChainCount == 0)
                {
                    for (int slot = 0; slot < state.Count; slot++)
                    {
                        if (state.Controller(slot) != player || state.Zone(slot) == CardZone.None ||
                            !analysis.pieces.TryGetValue(state.VisibleId(player, slot), out var piece)) continue;
                        bool candidate = false;
                        foreach (var ability in piece.abilities)
                        {
                            var a = ability.definition;
                            if (ability.removalDistance <= 0 || a.ownTurn || a.timing == Timing.Main ||
                                a.from != state.Zone(slot) && a.alternateFrom != state.Zone(slot)) continue;
                            candidate = true;
                            break;
                        }
                        if (!candidate) continue;
                        if (result.branches >= budget) { result.incomplete = true; return; }
                        var proof = analysis.FindRemoval(state, player, slot,
                            canWait ? (Func<DuelState, bool>)PlayOnce : null, maxActivations: 5, maxBranches: budget - result.branches,
                            preferOpposingField: liveBoard != null);
                        result.branches += proof.branches;
                        result.incomplete |= proof.budgetReached || proof.unsupportedChoice;
                        if (!proof.Found) continue;
                        bool consumed = played;
                        foreach (var step in proof.steps) consumed |= step.afterOpponentAction;
                        var last = proof.steps[proof.steps.Count - 1];
                        var kind = last.ability.roles.HasFlag(PieceRole.TemporaryRemoval) ?
                            PieceRole.TemporaryRemoval : PieceRole.Remove;
                        int draws = 0;
                        bool flexible = false;
#if DUEL_DIAGNOSTICS
                        if (liveBoard != null && !AlreadyAffected(proof.removedSlot))
                            (draws,flexible) = analysis.ProbeResourceRemoval(state,player,proof);
#endif
                        Continue(proof.outcome, consumed, new BoardEvidence(proof.steps[0].activation,
                            proof.removedSlot, kind, proof, draws:draws, flexible:flexible));
                    }
                }

                // A negate that also destroys its source still affects one card.
                var offers = new List<Activation>();
                state.CollectActivations(player, offers);
#if DUEL_DIAGNOSTICS
                // A draw-only revival has no removal witness. Try it from the
                // current branch so later costs can spend the anonymous draw.
                if (liveBoard != null && revivalDraws == 0 && state.ChainCount == 0 &&
                    result.branches < budget && analysis.ProbeRevivalDraw(state,player,offers,out var drawn) && Spend())
                {
                    revivalDraws = 1;
                    ContinuePath(drawn,played);
                    revivalDraws = 0;
                }
#endif
                foreach (var offer in offers)
                {
                    if (!analysis.pieces.TryGetValue(state.VisibleId(player, offer.source), out var piece)) continue;
                    var ability = piece.abilities[offer.abilityIndex];
                    if ((ability.roles & (PieceRole.Negate | PieceRole.Silence)) == 0) continue;
                    if (liveBoard != null && UsedNegator(offer.source,offer.abilityIndex)) continue;
                    if (!Spend()) return;
                    var branch = state.Fork();
                    if (!branch.TryActivate(player, offer.source, offer.abilityIndex, offer.cost,
                        offer.target, offer.secondTarget)) continue;
                    if (branch.ResolveTop())
                    {
                        CheckEffect(state, branch, played, offer);
                        continue;
                    }
                    if (branch.PendingAction is SilenceGroupAction)
                    {
                        var choices = new List<int>();
                        branch.CollectChoices(player, choices);
                        if (liveBoard != null)
                        {
                            for (int i = choices.Count - 1; i >= 0; i--)
                                if (branch.Controller(choices[i]) == player || AlreadyAffected(choices[i]))
                                    choices.RemoveAt(i);
                            int capacity = Math.Min(branch.BoardGroupCapacity, choices.Count);
                            for (int size = capacity; size > 0; size--)
                                if (!TryGroups(state, branch, played, offer, choices, new int[size], 0, 0)) return;
                            continue;
                        }
                        foreach (int target in choices)
                        {
                            if (branch.Controller(target) == player || AlreadyAffected(target)) continue;
                            if (!Spend()) return;
                            var single = branch.Fork();
                            if (single.ResolveTop(materials: new[] { target })) CheckEffect(state, single, played, offer);
                        }
                    }
                    else if (branch.MaySkip && branch.ResolveTop(accept: false))
                        CheckEffect(state, branch, played, offer);
                    else result.incomplete = true;
                }

                if (liveBoard != null || !canWait || !Spend()) return;
                var later = state.Fork();
                if (PlayOnce(later)) Visit(later, true);
            }

            private bool UsedNegator(int slot,int ability)
            {
                foreach (var item in path)
                    if (item.kind == PieceRole.Negate && item.source == slot && item.abilityIndex == ability) return true;
                return false;
            }

            private bool HasOtherNegator(DuelState state)
            {
                for (int i = 0; i < state.Count; i++)
                {
                    if (state.Controller(i) != player || !analysis.pieces.TryGetValue(state.VisibleId(player,i),out var piece)) continue;
                    foreach (var ability in piece.abilities)
                        if ((ability.roles & PieceRole.Negate) != 0 &&
                            (ability.definition.from == state.Zone(i) || ability.definition.alternateFrom == state.Zone(i)) &&
                            !UsedNegator(i,ability.index)) return true;
                }
                return false;
            }

            // Resolve each group atomically. The same once-per-turn activation
            // cannot be reused to demonstrate independent single-target probes.
            private bool TryGroups(DuelState before, DuelState pending, bool played, Activation offer,
                List<int> choices, int[] group, int index, int start)
            {
                if (index == group.Length)
                {
                    if (!Spend()) return false;
                    var after = pending.Fork();
                    if (after.ResolveTop(materials: group)) CheckEffect(before, after, played, offer);
                    return true;
                }
                for (int i = start; i <= choices.Count - (group.Length - index); i++)
                {
                    group[index] = choices[i];
                    if (!TryGroups(before, pending, played, offer, choices, group, index + 1, i + 1)) return false;
                }
                return true;
            }

            private void CheckEffect(DuelState before, DuelState after, bool played, Activation offer)
            {
                if (before.ChainCount != after.ChainCount) return;
                if (before.ChainCount > 0 && !before.TopActivationNegated && !before.TopEffectNegated &&
                    (after.TopActivationNegated || after.TopEffectNegated))
                {
                    // Only a negated opposing link is safe to finish without
                    // choosing any of the opponent's targets or hidden cards.
                    if (liveBoard != null && after.ChainCount == 1 && !after.Finished) after.ResolveTop();
                    Continue(after, played, new BoardEvidence(offer, before.BoardChainSource, PieceRole.Negate));
                    return;
                }
                List<int> targets = null;
                for (int i = 0; i < before.Count; i++)
                {
                    if (before.Controller(i) == player || !Field(before.Zone(i)) || !Field(after.Zone(i)) ||
                        before.MutedForBoard(i) || !after.MutedForBoard(i) || AlreadyAffected(i)) continue;
                    if (liveBoard == null)
                    {
                        Continue(after, played, new BoardEvidence(offer, i, PieceRole.Silence));
                        return;
                    }
                    if (targets == null) targets = new List<int>();
                    targets.Add(i);
                }
                if (targets != null)
                    Continue(after,played,new BoardEvidence(offer,targets[0],PieceRole.Silence,targets:targets.ToArray()));
            }
        }
    }

    public sealed partial class DuelState
    {
        internal int BoardChainSource => chain[chain.Count - 1].source;
        internal int BoardGroupCapacity => EquippedRating(BoardChainSource);

        internal (int units,int copies) DisruptionWeight(Activation activation, bool negate)
        {
            var slot = activation.source;
            var card = cards[slot].card;
            var effect = card.abilities[activation.abilityIndex];
            int units = negate && effect.response == ResponseKind.SpecialSummon
                ? DeckAnalysis.BoardResult.SummonNegate : DeckAnalysis.BoardResult.FullUse;
            int copies = 1;
            if (card.recipe != null && (effect.limit == Limit.NameTurn || effect.limit == Limit.NameChain))
            {
                // Count physical slots on the original board before simulated
                // responses. Reviving a copy never commits a second slot.
                for (int i = 0; i < Count; i++)
                    if (i != slot && Owner(i) == Owner(slot) && Zone(i) != CardZone.ExtraDeck &&
                        Zone(i) != CardZone.None && cards[i].card.id == card.id) copies++;
            }
            return (units,copies);
        }

        internal int RemainingDetachCosts(int player, Activation activation)
        {
            int source = activation.source;
            if (Finished || Zone(source) != CardZone.Monster || !cards[source].up ||
                Controller(source) != player || MutedForBoard(source))
                return 0;
            var effect = cards[source].card.abilities[activation.abilityIndex];
            // A second response is only potential capacity. If payment also
            // relies on other conditions we cannot project, omit that reserve.
            if (effect.limit != Limit.None || effect.cost == null || !effect.cost.attachedToSelf ||
                effect.cost.zone != CardZone.Attached || effect.activationGroup != null ||
                effect.requires != null || effect.requiresAlso != null || effect.absent != null ||
                effect.target != null || effect.priorTag != null || effect.requireEquip ||
                effect.payLife != 0 || effect.payHalf || effect.dispose || effect.selfBanish) return 0;
            int count = 0;
            for (int i = 0; i < Count; i++)
                if (AttachedTo(i) == source && CostAllowed(effect, player, source, i)) count++;
            return count;
        }

        internal bool MutedForBoard(int slot) => HasChange(slot, Change.Silence) || ColumnMuted(slot);

        // Keep an anonymous hand cost available, with no name or effects on the evaluation fork.
        internal void IgnoreBoardDraw(int player, int slot)
        {
            if (!Has(slot) || Controller(slot) != player) return;
            var copy = cards[slot];
            copy.card = AnonymousCard;
            cards[slot] = copy;
        }
    }
}
