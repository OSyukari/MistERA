using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum Tactic { None, Control, ReturnHand, Thrust, Branded, Appoint, VisionDiscard, Typhoon, Droplet, Crown, Recycle }

    [Serializable]
    public sealed class TacticsAction : CardAction
    {
        public Tactic kind;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data, Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (kind == Tactic.None || (kind == Tactic.Recycle ? use != Use.Source || ability.secondTarget == null :
                use != Use.Choose) || kind == Tactic.Droplet && ability.cost == null)
                throw new JsonSerializationException("Invalid tactical effect in " + ability.id);
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => throw new InvalidOperationException("Tactics choices are resolved on the chain.");
    }

    public sealed partial class DuelState
    {
        private int monsterActions, mainMonsterActions;
        private bool Crowned(int slot) => Has(slot) && cards[slot].crownedTurn == Turn;
        private bool ImmuneToActivation(int slot, int source) => Has(slot) && Zone(slot) == CardZone.Monster &&
            slot != source && Has(source) && !baBypassImmunity &&
            (DogmaImmunity(slot, source) ||
             ContinuousImmunity(slot, source) || Crowned(slot) || SynchroImmune(slot, source) || VidoliumImmune(slot, source) ||
             BlueArchiveImmune(slot, source));

        private int OriginalType(int slot) => cards[slot].card.type switch
        {
            "Spell Card" => 2, "Trap Card" => 4, _ => 1
        };

        private void TacticsPhase(bool nextTurn)
        {
            if (nextTurn) monsterActions = mainMonsterActions = 0;
            if (CurrentPhase != Phase.End && !nextTurn) return;
            for (int i = 0; i < Count; i++)
            {
                int due = cards[i].returnHandTurn;
                if (due > 0 && (due < Turn || due == Turn && CurrentPhase == Phase.End))
                    Move(i, CardZone.Hand, MoveReason.Move);
            }
        }

        private bool TacticsAvailable(DuelAbility a, int player, int source)
        {
            int opponent = 1 << (1 - player);
            if (cards[source].setLock == Turn ||
                a.opponentMainMonster && (mainMonsterActions & opponent) == 0 ||
                a.opponentMonster && (monsterActions & opponent) == 0 ||
                a.destroyedBy != 0 && !HasBackRowSpace(player)) return false;
            if (a.revealHandCost)
                foreach (var c in cards)
                    if (c.zone == CardZone.Hand && c.player == player && (c.up || c.card == AnonymousCard)) return false;
            if (a.steps[0] is TemporaryAction { use: Use.Source } && a.steps.Count > 1 &&
                a.steps[1] is ZoneAction { reason: MoveReason.Summon, use: Use.Choose } summon)
            {
                if (!CanTemporarilyBanish(source) || cards[source].position >= 5 && Placement(player, false, false) < 0)
                    return false;
                for (int i = 0; i < Count; i++)
                    if (Matches(summon.choice, player, source, i, false) && EligibleSpecialSummon(player, i))
                        return true;
                return false;
            }
            return true;
        }

        private void TacticsPaid(int player, int source, DuelAbility a)
        {
            if (a.revealHandCost)
                for (int i = 0; i < Count; i++)
                    if (Zone(i) == CardZone.Hand && Controller(i) == player) Reveal(i);
            if (a.inherent || OriginalType(source) != 1 || Zone(source) == CardZone.BackRow) return;
            monsterActions |= 1 << player;
            if (CurrentPhase == Phase.Main) mainMonsterActions |= 1 << player;
        }

        private bool DropletCosts(DuelAbility a, int player, int source, IReadOnlyList<int> costs, out int blocked)
        {
            blocked = 0;
            if (!(a.steps[0] is TacticsAction { kind: Tactic.Droplet } action) || costs.Count == 0) return false;
            int eligible = 0;
            for (int i = 0; i < Count; i++) if (Matches(action.choice, player, source, i, false)) eligible++;
            if (costs.Count > eligible) return false;
            for (int i = 0; i < costs.Count; i++)
            {
                if (!CostAllowed(a, player, source, costs[i])) return false;
                for (int j = 0; j < i; j++) if (costs[i] == costs[j]) return false;
                blocked |= OriginalType(costs[i]);
            }
            return true;
        }

        private bool CanTakeSearch(Link link, Tactic kind)
        {
            if (deckToHandBlocked) return false;
            if (kind == Tactic.Branded) return true;
            foreach (var c in cards) if (c.player != link.player && c.zone == CardZone.Monster) return true;
            return false;
        }

        internal int PendingDropletCount => PendingAction is TacticsAction { kind: Tactic.Droplet }
            ? chain[chain.Count - 1].paidCount : 0;

        internal bool PendingSearchChoice
        {
            get
            {
                if (!(PendingAction is TacticsAction { kind: Tactic.Thrust or Tactic.Branded } action)) return false;
                var link = chain[chain.Count - 1];
                return CanTakeSearch(link, action.kind) && CanSetSearch(link);
            }
        }

        private bool CanSetSearch(Link link)
        {
            int needed = Zone(link.source) == CardZone.Hand && !resolving ? 2 : 1;
            int free = 5;
            foreach (var c in cards) if (c.zone == CardZone.BackRow && c.player == link.player) free--;
            return free >= needed;
        }

        private bool TacticsChoice(Link link, TacticsAction action, int slot)
        {
            if (!Has(slot) || cards[slot].card == AnonymousCard) return false;
            var c = cards[slot];
            if (action.kind == Tactic.ReturnHand || action.kind == Tactic.Appoint)
                return c.zone == CardZone.Hand && c.player != link.player &&
                    (action.kind != Tactic.Appoint || CanMove(slot, CardZone.Banished, MoveReason.Banish));
            if (!Matches(action.choice, link.player, link.source, slot, false)) return false;
            switch (action.kind)
            {
                case Tactic.Thrust:
                case Tactic.Branded: return CanSetSearch(link) || CanTakeSearch(link, action.kind);
                case Tactic.Control: return Placement(link.player, false, false) >= 0;
                case Tactic.Crown: return !Crowned(slot);
                case Tactic.Typhoon: return c.card.id == 5318639 && (c.zone != CardZone.Deck || !deckToHandBlocked);
                case Tactic.VisionDiscard: return c.card.race == "Quick-Play" || c.card.tags?.Contains("Radiant Typhoon") == true;
                default: return true;
            }
        }

        // A group choice is validated in full before any modifiers are applied.
        private bool ResolveTactics(ref Link link, TacticsAction a, int choice, bool? accept, IReadOnlyList<int> group)
        {
            int player = link.player;
            if (a.kind == Tactic.Recycle)
            {
                if (!StillHere(link.source, link.sourceVersion) || !StillHere(link.target, link.targetVersion) ||
                    !StillHere(link.secondTarget, link.secondVersion)) return true;
                int owner = Owner(link.secondTarget);
                Move(link.source, CardZone.Deck, MoveReason.Move);
                Move(link.target, CardZone.Deck, MoveReason.Move);
                if (Move(link.secondTarget, CardZone.Deck, MoveReason.Move) && Zone(link.secondTarget) == CardZone.Deck)
                    Shuffle(owner);
                return true;
            }
            int available = 0;
            for (int i = 0; i < Count; i++) if (TacticsChoice(link, a, i)) available++;
            if (available == 0)
            {
                if (a.kind == Tactic.VisionDiscard)
                    for (int i = 0; i < Count; i++)
                        if (Controller(i) == player && Zone(i) == CardZone.Hand)
                            Move(i, CardZone.Graveyard, MoveReason.Discard);
                return true;
            }
            if (a.kind == Tactic.Droplet)
            {
                if (available < link.paidCount) return true;
                if ((group?.Count ?? 1) != link.paidCount) return false;
                for (int i = 0; i < link.paidCount; i++)
                {
                    int slot = group?[i] ?? choice;
                    if (!TacticsChoice(link, a, slot)) return false;
                    for (int j = 0; j < i; j++) if (group[j] == slot) return false;
                }
                for (int i = 0; i < link.paidCount; i++) Disable(group?[i] ?? choice, link.source, false);
                return true;
            }
            if (!TacticsChoice(link, a, choice)) return false;
            switch (a.kind)
            {
                case Tactic.Thrust:
                case Tactic.Branded:
                    bool take = CanTakeSearch(link, a.kind), set = CanSetSearch(link);
                    if (take && set && accept == null) return false;
                    if (take && (!set || accept == true))
                    {
                        Move(choice, CardZone.Hand, MoveReason.Move);
                        Reveal(choice);
                    }
                    else if (Move(choice, CardZone.BackRow, MoveReason.Set) && a.kind == Tactic.Thrust)
                    {
                        var c = cards[choice];
                        c.setLock = Turn;
                        cards[choice] = c;
                    }
                    Shuffle(player);
                    break;
                case Tactic.ReturnHand:
                    Move(choice, CardZone.Deck, MoveReason.Move);
                    Shuffle(1 - player);
                    break;
                case Tactic.Control:
                    if (!ImmuneToActivation(choice, link.source)) TakeUntilEnd(choice, player);
                    break;
                case Tactic.Appoint:
                    if (Move(choice, CardZone.Banished, MoveReason.Banish))
                    {
                        var c = cards[choice];
                        c.returnHandTurn = Turn + (ActivePlayer == player ? 1 : CurrentPhase == Phase.End ? 2 : 0);
                        cards[choice] = c;
                    }
                    break;
                case Tactic.VisionDiscard:
                    Move(choice, CardZone.Graveyard, MoveReason.Discard);
                    break;
                case Tactic.Typhoon:
                    bool searched = Zone(choice) == CardZone.Deck;
                    Move(choice, CardZone.Hand, MoveReason.Move);
                    Reveal(choice);
                    if (searched) Shuffle(player);
                    break;
                case Tactic.Crown: Disable(choice, link.source, true); break;
            }
            return true;
        }

        private static readonly ModifyAction negateUntilEnd = new ModifyAction { change = Change.Silence };
        private void Disable(int slot, int source, bool crown)
        {
            int attack = Attack(slot);
            if (ImmuneToActivation(slot, source) || !Modify(slot, source, negateUntilEnd)) return;
            var c = cards[slot];
            if (crown) c.crownedTurn = Turn;
            else
            {
                c.reducedTurn = Turn;
                c.reducedAttack = attack / 2 + attack % 2;
            }
            cards[slot] = c;
            for (int i = 0; i < chain.Count - 1; i++)
            {
                var pending = chain[i];
                if (pending.source != slot || pending.sourceVersion != c.revision) continue;
                pending.effectNegated = true;
                chain[i] = pending;
            }
        }
    }
}
