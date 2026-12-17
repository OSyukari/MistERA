using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Z = MistEra.Duels.CardZone;

namespace MistEra.Duels
{
    [Serializable]
    public sealed class ContinuousRules
    {
        public int fieldGraveName, fixedName;
        public List<string> nameTags;
        public bool noFusionMaterial, requireProcedure, extraOnly, attackAll, attacksPerMaterial, extraAttackCost;
        public bool battleProof, immune, protectOthers, monsterSourcesOnly, whileProcedure;
        public bool aroused;
        public bool effectOnlyFromExtra;
        public bool detachSelfToPreventDestruction;
        public bool uniqueControl, respondToExtraOnly, immuneToExtraOnSummon;
        public int attackPerMaterialLevel;
        public int attack, attackPerGraveMonster, grantedAttack;
        public CardQuery condition;
        public CardFilter replaceDestruction, grantsTo;
        public bool eventFromExtra, eventOpponentEffect, eventByEffect, eventAdvancedSummon;
        public bool oneTriggerPerChain;
        public bool exceptTurnSent;
        public CardFilter distinctGrave;
        public int minimumNames;
    }

    public enum ZoneEffectKind
    {
        None, Shift, ClearColumn, Blast, Block, Evade, Attach, AttachSelf, Defend, Shuffle, Search, Destroy, SendBothExtra,
        ReviveOneBanishOther
    }

    [Serializable]
    public sealed class ZoneEffectAction : CardAction
    {
        public ZoneEffectKind kind;
        public int column, second, minimumAttached;
        public int upTo = 1;
        public List<int> levels;

        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data, Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (kind == ZoneEffectKind.None || upTo < 1 ||
                kind == ZoneEffectKind.Blast &&
                    (column < 1 || column > 5 || second < 0 || second > 5 || second == column) ||
                (kind == ZoneEffectKind.Attach || kind == ZoneEffectKind.ReviveOneBanishOther) && ability.target == null ||
                (kind == ZoneEffectKind.Attach || kind == ZoneEffectKind.Defend ||
                    kind == ZoneEffectKind.Shuffle || kind == ZoneEffectKind.Search ||
                    kind == ZoneEffectKind.ReviveOneBanishOther) != (use == Use.Choose))
                throw new JsonSerializationException("Invalid zone effect " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ResolveZoneEffect(this, player, slot, source);
    }

    public sealed partial class DuelState
    {
        private int substituteProtected, disabledZones;
        private List<(int, int, int, int)> attackPairs;

        internal int CurrentNameId(int slot)
        {
            ref readonly var c = ref cards.Read(slot);
            if (c.copiedName > 0) return c.copiedName;
            int changed = ChangedName(slot);
            if (changed > 0) return changed;
            if (c.card.id == KingdomId && IsToonWorld(slot)) return WorldId;
            var rule = c.card.supportRules;
            if (rule == null) return c.card.id;
            if (rule.fixedName > 0) return rule.fixedName;
            return rule.fieldGraveName > 0 && (c.zone == Z.Graveyard ||
                Field(c.zone) && c.up && !HasChange(slot, Change.Silence)) ? rule.fieldGraveName : c.card.id;
        }

        internal bool RoleAllowed(MaterialRole role, int slot)
        {
            ref readonly var c = ref cards.Read(slot);
            if (role.specialThisTurn && (!c.special || c.summonedTurn != Turn) ||
                role.requiredZone != Z.None && c.zone != role.requiredZone) return false;
            if (role.equippedMonster && !HasMonsterEquip(slot)) return false;
            if (role.anyOf == null || c.card.supportRules?.nameTags == null || CurrentNameId(slot) != c.card.id) return true;
            foreach (var filter in role.anyOf)
                if (filter.tag == null || !c.card.supportRules.nameTags.Contains(filter.tag)) return true;
            return false;
        }

        private bool ContinuousActive(int slot, ContinuousRules rule) =>
            cards[slot].up && (!rule.whileProcedure || cards[slot].procedure) &&
            !HasChange(slot, Change.Silence) && (rule.condition == null || Exists(rule.condition, Controller(slot), slot));

        private bool PassesTargetShield(int player, int source, int slot)
        {
            if (Zone(slot) != Z.Monster || Controller(slot) == player) return true;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (i == slot || c.zone != Z.Monster || c.player == player || c.card.supportRules?.protectOthers != true)
                    continue;
                if (c.card.supportRules.monsterSourcesOnly && (!Has(source) || Zone(source) == Z.BackRow ||
                    !cards[source].card.type.Contains("Monster"))) continue;
                if (ContinuousActive(i, c.card.supportRules)) return false;
            }
            return true;
        }

        private bool ContinuousImmunity(int slot, int source)
        {
            ref readonly var c = ref cards.Read(slot);
            var rule = c.card.supportRules;
            if (source == slot || rule == null) return false;
            if (rule.immuneToExtraOnSummon && c.procedure && c.summonedTurn == Turn &&
                Zone(source) == Z.Monster && cards[source].summonedFromExtra) return true;
            return rule.immune && ContinuousActive(slot, rule);
        }

        private bool BattleIndestructible(int slot) => (cards[slot].card.supportRules?.battleProof == true &&
            cards[slot].up && !HasChange(slot, Change.Silence)) || BlueArchiveBattleIndestructible(slot);

        private int ContinuousAttackBonus(int slot, Change change)
        {
            if (change != Change.Attack || Zone(slot) != Z.Monster || !cards[slot].up) return 0;
            var rule = cards[slot].card.supportRules;
            int bonus = 0;
            if (rule?.attackPerMaterialLevel > 0 && !HasChange(slot, Change.Silence))
                bonus += rule.attackPerMaterialLevel * cards[slot].materialLevels;
            if (rule != null && (rule.attack != 0 || rule.attackPerGraveMonster != 0) && ContinuousActive(slot, rule))
            {
                bonus += rule.attack;
                if (rule.attackPerGraveMonster != 0)
                    foreach (var c in cards)
                        if (c.player == Controller(slot) && c.zone == Z.Graveyard && c.card.type.Contains("Monster"))
                            bonus += rule.attackPerGraveMonster;
            }
            if (cards[slot].card.recipe?.kind == MaterialKind.Xyz && !HasChange(slot, Change.Silence))
                foreach (var c in cards)
                    if (c.parent == slot && c.card.supportRules?.grantsTo?.Matches(cards[slot].card) == true)
                        bonus += c.card.supportRules.grantedAttack;
            return bonus;
        }

        private bool AllowsSpecialFrom(int player, CardsDB.CardInfo card, Z from, IReadOnlyList<int> leaving = null,
            bool ignoreUnique = false)
        {
            if (from != Z.ExtraDeck && card.supportRules?.extraOnly == true) return false;
            if (card.supportRules?.uniqueControl == true && !ignoreUnique)
                for (int i = 0; i < Count; i++)
                {
                    ref readonly var c = ref cards.Read(i);
                    if (c.zone != Z.Monster || !c.up || c.player != player || c.card.id != card.id) continue;
                    bool departs = false;
                    if (leaving != null)
                        for (int j = 0; j < leaving.Count; j++) departs |= leaving[j] == i;
                    if (!departs) return false;
                }
            return true;
        }

        private bool MatchesSourceTrigger(int source, Occurrence e, int player)
        {
            var rules = cards[source].card.supportRules;
            if (rules == null) return true;
            if (rules.eventOpponentEffect && (e.from != Z.Monster || e.effectPlayer != 1 - player)) return false;
            if (rules.eventByEffect && (e.from != Z.Monster || e.wasSet || e.effectPlayer < 0)) return false;
            if (rules.eventFromExtra && e.from != Z.ExtraDeck) return false;
            if (rules.eventAdvancedSummon && (!Has(e.slot) ||
                cards[e.slot].card.recipe == null && !cards[e.slot].card.type.Contains("Ritual"))) return false;
            return true;
        }

        private bool ZoneEffectAvailable(int player, int source, DuelAbility ability)
        {
            var rules = cards[source].card.supportRules;
            if (rules?.oneTriggerPerChain == true && ability.timing == Timing.Trigger)
                foreach (var pending in chain)
                    if (pending.source == source && pending.sourceVersion == cards[source].revision &&
                        pending.ability.timing == Timing.Trigger) return false;
            if (rules?.respondToExtraOnly == true && ability.timing == Timing.Response &&
                (chain.Count == 0 || cards[chain[chain.Count - 1].source].card.recipe == null)) return false;
            if (rules?.exceptTurnSent == true && Zone(source) == Z.Graveyard && cards[source].sentTurn == Turn) return false;
            if (rules?.distinctGrave != null)
            {
                int count = 0;
                for (int i = 0; i < Count; i++)
                {
                    if (Zone(i) != Z.Graveyard || Controller(i) != player || !rules.distinctGrave.Matches(cards[i].card)) continue;
                    bool repeat = false;
                    for (int j = 0; j < i; j++)
                        if (Zone(j) == Z.Graveyard && Controller(j) == player && CurrentNameId(i) == CurrentNameId(j))
                        { repeat = true; break; }
                    if (!repeat && ++count >= rules.minimumNames) break;
                }
                if (count < rules.minimumNames) return false;
            }
            if (!(ability.steps[0] is ZoneEffectAction a)) return true;
            switch (a.kind)
            {
                case ZoneEffectKind.Shift: return Placement(player, false, false) >= 0;
                case ZoneEffectKind.Evade: return (CurrentPhase == Phase.Main || CurrentPhase == Phase.Battle) &&
                    CanTemporarilyBanish(source);
                case ZoneEffectKind.SendBothExtra: return HasCards(0, Z.ExtraDeck) || HasCards(1, Z.ExtraDeck);
                case ZoneEffectKind.Blast: return BlastZoneLegal(1 - player, a.column) &&
                    (a.second == 0 || BlastZoneLegal(1 - player, a.second));
                default: return true;
            }
        }

        private bool ZoneEffectChoice(Link link, ZoneEffectAction action, int slot)
        {
            if (!Matches(action.choice, link.player, link.source, slot, false)) return false;
            switch (action.kind)
            {
                case ZoneEffectKind.Search:
                    return (Zone(slot) != Z.Deck || !deckToHandBlocked) &&
                        (action.levels == null || action.levels.Contains(cards[slot].card.level));
                case ZoneEffectKind.Attach: return StillHere(link.target, link.targetVersion) && Zone(link.target) == Z.Monster;
                case ZoneEffectKind.Defend: return cards[slot].card.linkRating == 0 && SpecialCandidate(link.player, slot);
                case ZoneEffectKind.Shuffle:
                    return (link.shuffleChoices == null || Array.IndexOf(link.shuffleChoices, slot) < 0) &&
                        CanMove(slot, Z.Deck, MoveReason.Move);
                case ZoneEffectKind.ReviveOneBanishOther:
                    return (slot == link.source || slot == link.target) &&
                        StillHere(link.source, link.sourceVersion) && StillHere(link.target, link.targetVersion) &&
                        SpecialCandidate(link.player, slot) &&
                        CanMove(slot == link.target ? link.source : link.target, Z.Banished, MoveReason.Banish);
                default: return false;
            }
        }

        // Retain all selections on the chain link until the player finishes.
        // Each affected deck is shuffled once after the simultaneous moves.
        private bool ResolveShuffle(ref Link link, ZoneEffectAction action, int choice, bool? accept)
        {
            if (accept != false && choice >= 0)
            {
                if (!ZoneEffectChoice(link, action, choice)) return false;
                int count = link.shuffleChoices?.Length ?? 0;
                Array.Resize(ref link.shuffleChoices, count + 1);
                link.shuffleChoices[count] = choice;
            }
            if ((link.shuffleChoices?.Length ?? 0) < action.upTo &&
                (accept != false || link.shuffleChoices == null && !action.optional))
                for (int i = 0; i < Count; i++)
                    if (ZoneEffectChoice(link, action, i)) return false;
            link.previous = false;
            if (link.shuffleChoices == null) return true;
            int decks = 0;
            foreach (int slot in link.shuffleChoices)
            {
                if (!Move(slot, Z.Deck, MoveReason.Move)) continue;
                link.previous = true;
                if (Zone(slot) == Z.Deck) decks |= 1 << Owner(slot);
            }
            link.shuffleChoices = null;
            for (int p = 0; p < 2; p++) if ((decks & (1 << p)) != 0) Shuffle(p);
            return true;
        }

        private int DisabledZones(int player) => (disabledZones >> (5 * player)) & 31;

        private bool BlastZoneLegal(int player, int column)
        {
            if ((DisabledZones(player) & (1 << (column - 1))) != 0) return false;
            foreach (var c in cards)
                if (c.zone == Z.Monster && c.player == player && c.position == column - 1) return c.up;
            return true;
        }

        private void DisableZone(int player, int column, int source)
        {
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.zone != Z.Monster || c.player != player || c.position != column - 1) continue;
                if (c.up && !ImmuneToActivation(i, source))
                {
                    c.preventDirectTurn = Turn;
                    cards[i] = c;
                    Modify(i, source, turnSilence);
                }
                return;
            }
            disabledZones |= 1 << (player * 5 + column - 1);
        }

        private int SubstituteSource(int victim, int payment)
        {
            if (!Has(payment) || Zone(payment) != Z.ExtraDeck || Controller(payment) != Controller(victim) ||
                !CanMove(payment, Z.Graveyard, MoveReason.Move)) return -1;
            int p = Controller(victim);
            for (int i = 0; i < Count; i++)
                if (Controller(i) == p && Zone(i) == Z.BackRow &&
                    cards[i].card.supportRules?.replaceDestruction?.Matches(cards[payment].card) == true &&
                    ActiveEquipment(i) && !used.Contains((p, i, "replaceDestruction", Limit.CopyTurn))) return i;
            return -1;
        }

        public bool RequiresAttackCost(int attacker) => Has(attacker) && cards[attacker].card.supportRules?.extraAttackCost == true &&
            !HasChange(attacker, Change.Silence);

        private bool LegalAttackCost(int attacker, int slot) => Has(slot) && Zone(slot) == Z.ExtraDeck &&
            Controller(slot) == Controller(attacker) && CanMove(slot, Z.Graveyard, MoveReason.Move);

        public void CollectAttackCosts(int attacker, List<int> result)
        {
            result.Clear();
            if (!RequiresAttackCost(attacker)) return;
            for (int i = 0; i < Count; i++) if (LegalAttackCost(attacker, i)) result.Add(i);
        }

        private bool ExtraMonsterAttack(int attacker, int defender)
        {
            var c = cards[attacker];
            // Resolved increases apply to all attacks, including direct attacks. Material
            // changes and negating the monster later do not recalculate this allowance.
            int extra = 0;
            foreach (var mod in modifiers)
                if (mod.slot == attacker && mod.action.change == Change.ExtraAttacks) extra += mod.amount;
            if (extra > 0)
            {
                foreach (var prior in attackers)
                    if (prior.slot == attacker && prior.revision == c.revision) extra--;
                if (extra >= 0) return true;
            }
            if (!Has(defender)) return false;
            var r = c.card.supportRules;
            if (r == null || HasChange(attacker, Change.Silence)) return false;
            if (r.attackAll) return attackPairs == null ||
                !attackPairs.Contains((attacker, c.revision, defender, cards[defender].revision));
            if (!r.attacksPerMaterial) return false;
            int remaining = c.summonMaterialCount;
            foreach (var prior in attackers)
                if (prior.slot == attacker && prior.revision == c.revision) remaining--;
            return remaining > 0;
        }

        internal bool ResolveZoneEffect(ZoneEffectAction action, int player, int slot, int source)
        {
            var link = chain[chain.Count - 1];
            switch (action.kind)
            {
                case ZoneEffectKind.Shift:
                    int destination = Placement(player, false, false);
                    if (destination < 0 || !StillHere(source, link.sourceVersion) ||
                        Controller(source) != player || !FaceUp(source)) return false;
                    // The destination is chosen during resolution, after responses.
                    int original = MonsterPosition(source);
                    ChooseArrival(source, Z.Monster, MoveReason.Move, false);
                    if (MonsterPosition(source) != original) return true;
                    var moving = cards[source];
                    moving.position = destination;
                    cards[source] = moving;
                    return true;
                case ZoneEffectKind.ClearColumn:
                    int column = MonsterPosition(source);
                    moveBatch++;
                    for (int i = 0; i < Count; i++)
                    {
                        if (i == source || !cards[i].up || !Field(Zone(i)) ||
                            Zone(i) == Z.BackRow && cards[i].card.race == "Field") continue;
                        int pos = Zone(i) == Z.BackRow ? Column(i) : MonsterPosition(i);
                        if ((pos == 5 ? 1 : pos == 6 ? 3 : pos) == column)
                            Move(i, Z.Graveyard, MoveReason.Destroy);
                    }
                    return true;
                case ZoneEffectKind.Blast:
                    DisableZone(1 - player, action.column, source);
                    if (action.second > 0) DisableZone(1 - player, action.second, source);
                    return true;
                case ZoneEffectKind.Block:
                    var blocked = cards[slot];
                    blocked.preventAttackTurn = Turn;
                    cards[slot] = blocked;
                    return true;
                case ZoneEffectKind.Evade:
                    bool enough = HasAttachments(slot, action.minimumAttached);
                    return TemporarilyBanish(slot, false) && enough;
                case ZoneEffectKind.Attach:
                    return StillHere(link.target, link.targetVersion) && Move(slot, Z.Attached, MoveReason.Move, parent: link.target);
                case ZoneEffectKind.AttachSelf:
                    return StillHere(source, link.sourceVersion) && Move(source, Z.Attached, MoveReason.Move, parent: slot);
                case ZoneEffectKind.Defend:
                    return Move(slot, Z.Monster, MoveReason.Summon, forcedDefense: true);
                case ZoneEffectKind.Search:
                    bool searched = Zone(slot) == Z.Deck;
                    if (!Move(slot, Z.Hand, MoveReason.Move)) return false;
                    Reveal(slot);
                    if (searched) Shuffle(player);
                    return true;
                case ZoneEffectKind.Destroy: return Move(slot, Z.Graveyard, MoveReason.Destroy);
                case ZoneEffectKind.ReviveOneBanishOther:
                    return Move(slot, Z.Monster, MoveReason.Summon) &&
                        Move(slot == source ? link.target : source, Z.Banished, MoveReason.Banish);
                case ZoneEffectKind.SendBothExtra:
                    moveBatch++;
                    for (int i = 0; i < Count; i++)
                        if (Zone(i) == Z.ExtraDeck) Move(i, Z.Graveyard, MoveReason.Move);
                    return true;
                default: return false;
            }
        }
    }
}
