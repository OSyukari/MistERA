using System;
using System.IO;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        // An Accept, Decline or Resolve command alone does not identify a prompt.
        // Keep extra opposing links distinct from the projected chain underneath.
        internal bool SameComboContext(DuelState expected)
        {
            if (Turn != expected.Turn || ActivePlayer != expected.ActivePlayer ||
                CurrentPhase != expected.CurrentPhase || secondMain != expected.secondMain ||
                attackLive != expected.attackLive || attackLive && (attacking != expected.attacking ||
                defending != expected.defending || CurrentDamageStep != expected.CurrentDamageStep) ||
                chain.Count < expected.chain.Count || PendingChoice != expected.PendingChoice ||
                openingVictim != expected.openingVictim) return false;
            for (int i = 0; i < expected.chain.Count; i++)
            {
                var actual = chain[i];
                var planned = expected.chain[i];
                if (actual.source != planned.source || actual.player != planned.player ||
                    actual.sourceVersion != planned.sourceVersion || actual.ability != planned.ability ||
                    actual.step != planned.step) return false;
            }
            return true;
        }

        // A card that left play and returned can have the same physical slot and
        // still be a different target. Never substitute a guessed draw for a cost.
        internal bool SameComboCards(DuelState expected, EraDuelSave.Move move)
        {
            bool Same(int slot)
            {
                if (slot < 0) return true;
                if (slot >= expected.Count || slot >= Count) return false;
                var planned = expected.cards[slot];
                var actual = cards[slot];
                // Only opening projections can spend anonymous slots. Activation still validates the cost.
                if (OpeningProjection && ReferenceEquals(expected, this) && actual.card == AnonymousCard &&
                    move.kind == Kind.Accept && slot == move.slot && AnyHandChoice(slot)) return true;
                if (OpeningProjection && ReferenceEquals(expected, this) && actual.card == AnonymousCard &&
                    move.kind == Kind.Activate && (move.target == slot || move.secondTarget == slot ||
                    move.targets != null && Array.IndexOf(move.targets, slot) >= 0))
                {
                    var effect = EraCard(move.slot).abilities[move.abilityIndex];
                    return AnyHandTarget(ActivePlayer, slot, move.secondTarget == slot ? effect.secondTarget : effect.target);
                }
                if (OpeningProjection && ReferenceEquals(expected, this) && actual.card == AnonymousCard && actual.player == ActivePlayer &&
                    actual.zone == CardZone.Hand && move.kind == Kind.Activate &&
                    (move.cost == slot || move.materials != null && Array.IndexOf(move.materials, slot) >= 0))
                {
                    var ability = EraCard(move.slot).abilities[move.abilityIndex];
                    return ability.payAs == MoveReason.Discard && ability.cost?.zone == CardZone.Hand &&
                        ability.cost.filter == null && planned.card == AnonymousCard && planned.revision == actual.revision;
                }
                return actual.revision == planned.revision && actual.zone == planned.zone &&
                    actual.player == planned.player && (planned.card.id != 0
                        ? actual.card.id == planned.card.id
                        : actual.player != ActivePlayer && VisibleId(ActivePlayer, slot) == 0);
            }
            if (!Same(move.slot)) return false;
            if (move.kind == Kind.Attack && !Same(move.target)) return false;
            if (move.kind == Kind.Activate && (!Same(move.cost) || !Same(move.target) ||
                !Same(move.secondTarget))) return false;
            if (move.materials != null)
                foreach (int member in move.materials) if (!Same(member)) return false;
            if (move.targets != null)
                foreach (int target in move.targets) if (!Same(target)) return false;
            return true;
        }
    }

#if !DUEL_BRIDGE
    public sealed partial class EraDuelHost
    {
        // Only committed commands are persistent. A restored session never
        // resumes automation, even when the same deck and seat are active.
        internal ComboHint RunningCombo { get; private set; }
        internal int ComboStepIndex { get; private set; }
        internal string ComboStatus { get; private set; }
        internal string ComboReason { get; private set; }
        int comboMove;

        internal bool StartCombo(ComboHint hint)
        {
            if (RunningCombo != null || !CanCalculateCombo || hint == null || hint.host != this ||
                hint.revision != Save.moves.Count || hint.player != Viewer || hint.moves.Count == 0 ||
                hint.steps.Count == 0 || hint.moves.Count != hint.beforeMoves.Count) return false;
            RunningCombo = hint;
            comboMove = ComboStepIndex = 0;
            ComboStatus = "running";
            ComboReason = null;
            Changed?.Invoke();
            return true;
        }

        internal void LeaveCombo()
        {
            if (RunningCombo != null) EndCombo("stopped");
        }

        internal void StopCombo()
        {
            if (RunningCombo == null) return;
            EndCombo("stopped");
            Changed?.Invoke();
        }

        void EndCombo(string status, string reason = null)
        {
            RunningCombo = null;
            ComboStatus = status;
            ComboReason = reason;
        }

        bool InterruptCombo(string reason)
        {
            EndCombo("interrupted", reason);
            Changed?.Invoke();
            return false;
        }

        // Called just before the ordinary Changed notification. A human action
        // takes over, but passes, opponent choices and extra links do not consume
        // the next operation in the route.
        void ComboCommitted(Move move, int actor, bool planned)
        {
            var hint = RunningCombo;
            if (hint == null)
            {
                if (actor == state.ActivePlayer && move.kind != Kind.Review) EndCombo(null);
                return;
            }
            if (planned)
            {
                comboMove++;
                if (comboMove == hint.moves.Count)
                {
                    if (state.PendingChoice || state.ChainCount != 0 || state.EraBattle)
                        EndCombo("interrupted", "reasonDecision");
                    else if (!hint.TargetMatches(state)) EndCombo("interrupted", "reasonTarget");
                    else EndCombo("completed");
                    return;
                }
                if (hint.moves[comboMove].kind != Kind.Resolve && hint.moves[comboMove].kind != Kind.Damage)
                    ComboStepIndex = Math.Min(ComboStepIndex + 1, hint.steps.Count - 1);
            }
            else if (actor == hint.player && move.kind != Kind.Review && move.kind != Kind.Resolve)
            {
                EndCombo("interrupted", "reasonChanged");
                return;
            }
            if (Finished || state.ActivePlayer != hint.player)
                EndCombo("interrupted", "reasonChanged");
            else
                ComboStatus = (state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? state.ActivePlayer)
                    == hint.player ? "running" : "waiting";
        }

        // One journaled command per tick. Practice priority and private choices
        // still run through StepBot, which the phone schedules independently.
        internal bool StepCombo()
        {
            var hint = RunningCombo;
            if (hint == null || Busy) return false;
            if (Finished || state.ActivePlayer != hint.player) return InterruptCombo("reasonChanged");
            int actor = state.PendingChoice ? state.ChoosingPlayer : inspectingSeat ?? state.ActivePlayer;
            if (actor != hint.player) return false;
            BoardOptions(out var offers);
            if (Save.practice && automaticMove.kind != Kind.Invalid) return false;
            var expected = hint.beforeMoves[comboMove];
            var planned = hint.moves[comboMove];
            Move match = default, review = default, resolve = default;
            bool response = false;
            foreach (var offer in offers)
            {
                if (offer.kind == Kind.Invalid) continue;
                if (offer.kind == Kind.Review) review = offer;
                if (offer.kind == Kind.Resolve) resolve = offer;
                if (offer.kind == Kind.Activate) response = true;
                if (planned.MatchesOffer(offer)) match = offer;
            }
            if (!Save.practice && review.kind == Kind.Review &&
                (offers.Count == 1 || OtherSeatCanRespond(actor)))
            {
                Commit(review);
                return true;
            }
            if (!state.SameComboContext(expected))
                return InterruptCombo(state.PendingChoice ? "reasonDecision" : "reasonChanged");
            if (state.ChainCount > expected.ChainCount)
            {
                // Resolve opposing responses only when the player has no
                // counter or placement decision to make.
                if (state.BoardLink(state.ChainCount - 1).player == actor || response ||
                    resolve.kind == Kind.Invalid || BoardPlacements(resolve).Length != 0)
                    return InterruptCombo("reasonDecision");
                Commit(resolve);
                return true;
            }
            if ((state.TopActivationNegated && !expected.TopActivationNegated) ||
                (state.TopEffectNegated && !expected.TopEffectNegated))
                return InterruptCombo("reasonNegated");
            if (match.kind == Kind.Invalid || !state.SameComboCards(expected, planned))
                return InterruptCombo(state.PendingChoice ? "reasonDecision" : "reasonChanged");

            if (!PrepareComboMove(ref match, planned, hint)) return InterruptCombo("reasonChanged");
            Commit(match, planned: true);
            return true;
        }

        // Both seats use the current offer. A projected group can have its own
        // order, and a free destination can become occupied during a response.
        bool PrepareComboMove(ref Move match, Move planned, ComboHint hint)
        {
            if (match.kind == Kind.Accept && match.slot < 0 && planned.materials != null)
                match.materials = (int[])planned.materials.Clone();
            var preferred = planned.columns ?? (planned.column.HasValue ? new[] { planned.column.Value } : null);
            if (preferred != null)
            {
                if (preferred.Length == 0 || !CanChoosePlacement(match)) return false;
                foreach (int column in preferred)
                    if (column < 0 || column > 6) return false;
                if (hint.HasTarget)
                {
                    // Replay from a fresh command so later placements see any
                    // changed links or occupied zones from the earlier ones.
                    if (!TryPlanPlacement(state, hint.player, hint.goal, ref match, out _, preferred) ||
                        match.columns?.Length != preferred.Length) return false;
                }
                else match.columns = (int[])preferred.Clone();
            }
            return CheckComboMove(match, hint.player, hint.HasTarget, hint.goal?.MaxSummons);
        }

        bool CanPlayComboMove(Move match, int actor, bool targeted) =>
            CheckComboMove(match, actor, targeted, null);

        bool CheckComboMove(Move match, int actor, bool targeted, int? maxSummons)
        {
            try
            {
                bool supplied = match.columns != null || match.column.HasValue;
                if (supplied && !CanChoosePlacement(match)) return false;
                var pick = supplied || targeted && CanChoosePlacement(match)
                    ? NewPlacement(match, actor) : null;
                var projected = state.Fork();
                Play(projected, match, actor, pick);
                if (projected.SummonCount(actor) > maxSummons) return false;
                return pick == null || pick.steps.Count == pick.Index && (!supplied || pick.Index != 0);
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is InvalidOperationException)
            {
                return false;
            }
        }
    }
#endif
}
