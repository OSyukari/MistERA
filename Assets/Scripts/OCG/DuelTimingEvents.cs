using System.Collections.Generic;
using Kind = MistEra.Duels.EraDuelSave.Kind;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        // YGOPro's TIMING_* bits used by the current card scripts. A battle
        // reveal is not a Flip Summon. MistERA has no Flip Summon command.
        private const uint HintDrawPhase = 1u << 0, HintMainEnd = 1u << 2,
            HintBattleStart = 1u << 3, HintBattleEnd = 1u << 4, HintEndPhase = 1u << 5,
            HintSummon = 1u << 6, HintSpecial = 1u << 7, HintDamageStep = 1u << 13,
            HintToHand = 1u << 21;

        // break_effect clears the previous link's hints. Delayed triggers still
        // need the complete event list, so keep a separate movement boundary.
        private int timingBoundary;
        partial void BeginResolutionTiming() => timingBoundary = stamp;
        partial void CopyResolutionTiming(DuelState other) => timingBoundary = other.timingBoundary;

        // Called only for legal offers. A single significant offer makes the
        // entire selection window significant, including its free-chain options.
        internal bool MatchesBoardTiming(int player, int slot, int abilityIndex, Kind last, bool phaseEnd)
        {
            var card = cards.Read(slot).card;
            var ability = card.abilities[abilityIndex];
            if (ability.mandatory) return true;
            if (ability.inherent || ability.timing == Timing.Main) return false;
            if (chain.Count != 0 || !phaseEnd && last == Kind.Attack ||
                ability.timing is Timing.Trigger or Timing.Response || ability.on != DuelEvent.None ||
                DuelTimingHints.IsEventResponse(card.id, ability.id)) return true;

            uint turn = 0, other = 0;
            if (phaseEnd)
            {
                // A request to leave a phase opens a new window. The previous
                // action's summon or hand movement is no longer relevant.
                if (CurrentPhase == Phase.Main) turn = HintMainEnd;
                else if (CurrentPhase == Phase.Battle) turn = HintBattleEnd;
            }
            else
            {
                if (last is Kind.Phase or Kind.NextTurn)
                    turn = CurrentPhase switch
                    {
                        Phase.Draw => HintDrawPhase,
                        Phase.Battle => HintBattleStart,
                        Phase.End => HintEndPhase,
                        _ => 0u
                    };
                if (CurrentDamageStep is DamageStep.Start or DamageStep.BeforeCalculation)
                    turn |= HintDamageStep;

                foreach (var occurrence in events)
                {
                    if (occurrence.stamp <= timingBoundary) continue;
                    uint bit = occurrence.kind switch
                    {
                        DuelEvent.Summoned => HintSummon,
                        DuelEvent.Special => HintSpecial,
                        _ when occurrence.to == CardZone.Hand => HintToHand,
                        _ => 0u
                    };
                    if (occurrence.player == ActivePlayer) turn |= bit;
                    else other |= bit;
                }
            }

            uint mine = player == ActivePlayer ? turn : other;
            uint theirs = player == ActivePlayer ? other : turn;
            if (DuelTimingHints.Matches(card.id, ability.id, mine, theirs)) return true;

            // field::check_cteffect_hint also considers the effects of a set
            // Continuous Trap whose activation itself has no operation. Probe
            // only a hinted candidate and never turn the live card face-up.
            if (!ability.play || !ability.continuous || card.type != "Trap Card" ||
                card.race != "Continuous" || ability.steps[0] is not RuleAction { kind: RuleKind.Remain })
                return false;
            for (int i = 0; i < card.abilities.Count; i++)
            {
                var child = card.abilities[i];
                if (child.play || child.from != CardZone.BackRow ||
                    !DuelTimingHints.Matches(card.id, child.id, mine, theirs)) continue;
                var probe = Fork();
                var copy = probe.cards[slot];
                copy.up = true;
                probe.cards[slot] = copy;
                var offers = new List<Activation>();
                probe.CollectOffers(player, offers, slot, slot + 1);
                foreach (var offer in offers)
                    if (offer.abilityIndex == i) return true;
            }
            return false;
        }
    }
}
