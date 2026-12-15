using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Z = MistEra.Duels.CardZone;

namespace MistEra.Duels
{
    public enum DogmaKind
    {
        None, Send, EachSend, OpponentSends, InspectExtra, SendForAttack, GainHalfSentAttack, SendForRevival, SendAtLeastTargetAttack, SendForSearch, SearchBySentAttack,
        SearchFiltered, ForbidExtra, ForbidExtraThroughNextTurn, SendDifferentNames, SendHalfOrReturnExtra, Ritual, Material, RecoverAndBottomDeck, ShareAttack, SetTrap,
        ChooseRecovery, SummonOrRecover, SummonAndBanishTargets, DestroyAttackersAndBurn, DoubleAttackVsAttackPosition, DestroyBattleOpponent, EquipTarget
    }

    public enum RitualRule { None, ExactOrExtra, AtLeast, Field }

    [Serializable]
    public sealed class DogmaAction : CardAction
    {
        public DogmaKind kind;
        public RitualRule rule;
        public int amount, count = 1;
        public CardQuery targets, setCondition;
        public string materialTag;
        public CardFilter filter;
        public int[] requireCards;

        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            targets?.Prepare(data, index);
            setCondition?.Prepare(data, index);
            if (kind == DogmaKind.None || count < 1 || kind == DogmaKind.SummonAndBanishTargets && targets == null ||
                (kind == DogmaKind.Ritual || kind == DogmaKind.Material) && rule == RitualRule.None ||
                (kind == DogmaKind.RecoverAndBottomDeck || kind == DogmaKind.ShareAttack) && ability.secondTarget == null)
                throw new JsonSerializationException("Invalid selection rules in " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => throw new InvalidOperationException("Requires chain selection state");
    }

    public sealed partial class DuelState
    {
        private (int first, int second) dogmaLock;
        private bool dogmaPresent;
        private bool DogmaCard(int slot)
        {
            var card = cards[slot].card;
            if (card.battleProofVsExtra || card.ownEffectOnly || card.ritualProcedure || card.blocksExtraDeck ||
                card.equipment?.levelTag != null || card.auras != null) return true;
            if (card.abilities == null) return false;
            foreach (var ability in card.abilities)
                if (ability.steps[0] is DogmaAction || ability.eventExtraMonster || ability.eventFrom != Z.None ||
                    ability.sameExtraType || ability.differentTargetLevels || ability.eventFaceUp || ability.eventOpponentEffect ||
                    ability.equippedDestroyed || ability.eventSingleSummon || ability.eventSpellSummon ||
                    ability.on == DuelEvent.EffectActivated || ability.battleAgainstSpecial) return true;
            return false;
        }

        private bool DogmaRitual(int slot) => cards.Read(slot).card.ritualProcedure;
        private bool DogmaExtra(int slot) => Has(slot) && cards.Read(slot).card.recipe != null;
        private bool DogmaProtected(int source, int slot) => Has(source) && Zone(source) == Z.Monster &&
            cards[source].summonedFromExtra && HasAura(slot, AuraKind.PreventExtraTarget);
        private bool DogmaImmunity(int slot, int source) => dogmaPresent && DogmaExtra(source) &&
            Controller(source) != Controller(slot) && HasAura(slot, AuraKind.ImmuneOpponentExtraEffects);
        private bool DogmaBattleProof(int slot)
        {
            if (!dogmaPresent) return false;
            int other = slot == attacking ? defending : attacking;
            return cards[slot].card.battleProofVsExtra && Has(other) && cards[other].summonedFromExtra &&
                !HasChange(slot, Change.Silence) || HasAura(slot, AuraKind.BattleProtection);
        }

        private int DogmaEquipValue(int equip, int slot, EquipmentSpec spec)
        {
            if (cards[slot].card.tags?.Contains(spec.levelTag) == true) return Level(slot) * spec.perLevel;
            int amount = 0;
            foreach (var c in cards)
                if (c.player == Controller(equip) && c.zone == Z.Monster && c.up &&
                    c.card.tags?.Contains(spec.levelTag) == true) amount += spec.perControlled;
            return amount;
        }

        private bool DogmaLocked(int player)
        {
            if ((player == 0 ? dogmaLock.first : dogmaLock.second) >= Turn) return true;
            if (!dogmaPresent) return false;
            for (int i = 0; i < Count; i++)
                if (cards.Read(i).card.blocksExtraDeck && Controller(i) == player && Zone(i) == Z.Monster &&
                    FaceUp(i) && !HasChange(i, Change.Silence)) return true;
            return false;
        }

        private bool ActivationWatcher(int player)
        {
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && Zone(i) == Z.Monster && FaceUp(i))
                    foreach (var a in cards.Read(i).card.abilities)
                        if (a.on == DuelEvent.EffectActivated) return true;
            return false;
        }

        private bool DogmaEvent(int source, DuelAbility a, Occurrence e, List<Occurrence> window)
        {
            if (a.eventFrom != Z.None && e.from != a.eventFrom || a.eventExtraMonster && !DogmaExtra(e.slot) ||
                a.eventFaceUp && e.wasSet || a.eventOpponentEffect && e.effectPlayer != 1 - Controller(source) ||
                a.equippedDestroyed && !e.lostDestroyedHost) return false;
            if (a.eventSpellSummon && (e.effectId <= 0 || e.effectPlayer != Controller(source) ||
                catalog.GetDefinition(e.effectId).type != "Spell Card")) return false;
            if (a.eventSingleSummon)
                foreach (var other in window)
                    if (other.batch == e.batch && other.kind == DuelEvent.Special && other.slot != e.slot) return false;
            if (a.battleAgainstSpecial)
            {
                int opponent = source == attacking ? defending : attacking;
                if (!Has(opponent) || !cards[opponent].special) return false;
            }
            return true;
        }

        private int DogmaDeckCount(int player)
        {
            int count = 0;
            foreach (var c in cards) if (c.zone == Z.ExtraDeck && c.player == player) count++;
            return count;
        }

        private bool DogmaAvailable(int player, int source, DuelAbility a)
        {
            if (!(a.steps[0] is DogmaAction action)) return true;
            switch (action.kind)
            {
                case DogmaKind.SummonAndBanishTargets: return Placement(player, false, false) >= 0 &&
                    CanSpecial(player, cards[source].card, Zone(source));
                case DogmaKind.DestroyBattleOpponent:
                    int own = player == ActivePlayer ? attacking : defending;
                    return Has(defending) && BattleParticipant(own) && action.filter.Matches(cards[own].card);
                case DogmaKind.EachSend:
                case DogmaKind.SendForAttack:
                case DogmaKind.SendDifferentNames:
                    return DogmaDeckCount(1 - player) >= action.count;
                default: return true;
            }
        }

        private bool DogmaTarget(int player, int source, int target, DuelAbility a)
        {
            return !a.sameExtraType || DogmaExtra(target);
        }

        private bool DogmaPair(DuelAbility a, int first, int second) =>
            (!a.differentTargetLevels || Level(first) != Level(second)) &&
            (!a.sameExtraType || cards[first].card.recipe?.kind == cards[second].card.recipe?.kind) &&
            (!(a.steps[0] is DogmaAction { kind: DogmaKind.ShareAttack }) || Attack(second) > 0);

        private bool OwnEffectResolving(int slot) => resolving && chain.Count > 0 && chain[chain.Count - 1].source == slot;

        private bool CanBanishTarget(DogmaAction step, int player, int source, int slot) =>
            Matches(step.targets, player, source, slot, true) && CanMove(slot, Z.Banished, MoveReason.Banish);

        private void CollectBanishTargetGroups(int player, int source, int index, List<Activation> offers)
        {
            var step = (DogmaAction)cards[source].card.abilities[index].steps[0];
            var selected = new int[step.count];
            void Select(int start, int depth)
            {
                if (depth == selected.Length)
                {
                    offers.Add(new Activation(source, index, -1, -1, 0, targets: (int[])selected.Clone()));
                    return;
                }
                for (int i = start; i < Count; i++)
                    if (CanBanishTarget(step, player, source, i))
                    {
                        selected[depth] = i;
                        Select(i + 1, depth + 1);
                    }
            }
            Select(0, 0);
        }

        private bool ValidateBanishTargets(int player, int source, DogmaAction step, IReadOnlyList<int> group,
            out int[] selected, out int[] versions)
        {
            selected = versions = null;
            if (group == null || group.Count != step.count) return false;
            selected = new int[group.Count];
            versions = new int[group.Count];
            for (int i = 0; i < group.Count; i++)
            {
                if (!CanBanishTarget(step, player, source, group[i])) return false;
                for (int j = 0; j < i; j++) if (group[j] == group[i]) return false;
                selected[i] = group[i];
                versions[i] = cards[group[i]].revision;
            }
            return true;
        }

        private static int DogmaChooser(Link link) =>
            link.ability.steps[link.step] is DogmaAction { kind: DogmaKind.OpponentSends or DogmaKind.SendHalfOrReturnExtra }
                ? 1 - link.player : link.player;

        private bool ValidTribute(int player, int summon, int slot, DogmaAction step)
        {
            if (slot == summon || Controller(slot) != player || Level(slot) <= 0) return false;
            var card = cards[slot].card;
            if (!card.type.Contains("Monster") && card.type != "Token") return false;
            bool fusionOrSynchro = card.recipe?.kind == MaterialKind.Fusion || card.recipe?.kind == MaterialKind.Synchro;
            switch (Zone(slot))
            {
                case Z.ExtraDeck:
                    return step.rule == RitualRule.ExactOrExtra && Level(slot) == Level(summon) &&
                        CanMove(slot, Z.Graveyard, MoveReason.Move);
                case Z.Graveyard:
                    return step.rule == RitualRule.AtLeast && fusionOrSynchro && CanMove(slot, Z.Banished, MoveReason.Banish);
                case Z.Hand: return step.rule != RitualRule.Field && CanMove(slot, Z.Graveyard, MoveReason.Tribute);
                case Z.Monster:
                    return (step.rule != RitualRule.Field || fusionOrSynchro || card.type == "Ritual Monster" ||
                        card.tags?.Contains(step.materialTag) == true) && CanMove(slot, Z.Graveyard, MoveReason.Tribute);
                default: return false;
            }
        }

        // Only offer a material if a complete legal group remains possible.
        private bool RitualGroup(int player, int summon, DogmaAction step, int[] chosen, int add)
        {
            int required = Level(summon);
            var selected = new List<int>();
            int sum = 0, minimum = int.MaxValue;
            if (chosen != null)
                foreach (int slot in chosen)
                {
                    if (slot == add) return false;
                    selected.Add(slot);
                    sum += Level(slot);
                    minimum = Math.Min(minimum, Level(slot));
                }
            if (add >= 0)
            {
                if (!ValidTribute(player, summon, add, step) || Zone(add) == Z.ExtraDeck && sum != 0) return false;
                selected.Add(add);
                sum += Level(add);
                minimum = Math.Min(minimum, Level(add));
            }
            bool CanFinish(int start, int total, int smallest)
            {
                if (total >= required)
                    return (total == required || step.rule == RitualRule.AtLeast && total - smallest < required)
                        && Placement(player, false, false, selected) >= 0;
                for (int i = start; i < Count; i++)
                {
                    if (selected.Contains(i) || !ValidTribute(player, summon, i, step) ||
                        Zone(i) == Z.ExtraDeck && total != 0) continue;
                    selected.Add(i);
                    if (CanFinish(i + 1, total + Level(i), Math.Min(smallest, Level(i)))) return true;
                    selected.RemoveAt(selected.Count - 1);
                }
                return false;
            }
            return CanFinish(0, sum, minimum);
        }

        private bool ResolveRitual(Link link)
        {
            int summon = link.firstPick;
            int position = Placement(link.player, false, false, link.targets);
            if (position < 0) return false;
            foreach (int material in link.targets)
            {
                var zone = Zone(material);
                if (zone == Z.Graveyard ? !Move(material, Z.Banished, MoveReason.Banish) :
                    !Move(material, Z.Graveyard, zone == Z.ExtraDeck ? MoveReason.Move : MoveReason.Tribute))
                    return false;
            }
            bool search = Zone(summon) == Z.Deck;
            bool summoned = Move(summon, Z.Monster, MoveReason.Summon, procedure: true, position: position);
            if (search) Shuffle(link.player);
            return summoned;
        }

        private bool DogmaChoice(Link link, DogmaAction step, int slot)
        {
            if (!Has(slot)) return false;
            int player = link.player;
            if (link.targets != null && Array.IndexOf(link.targets, slot) >= 0) return false;
            var card = cards[slot].card;
            if (step.requiresField != null && !Exists(step.requiresField, player, link.source)) return false;
            if (step.requireCards != null)
                foreach (int id in step.requireCards)
                    if (!ActiveId(player, id) && !ActiveId(1 - player, id)) return false;
            switch (step.kind)
            {
                case DogmaKind.OpponentSends:
                case DogmaKind.InspectExtra:
                    return Zone(slot) == Z.ExtraDeck && SideMatches(step.choice.side, player, Controller(slot));
                case DogmaKind.SendHalfOrReturnExtra:
                    if (Controller(slot) == player) return false;
                    if (Zone(slot) == Z.Monster)
                        return link.bounces == 0 && FaceUp(slot) && DogmaExtra(slot);
                    return (Zone(slot) == Z.ExtraDeck || Zone(slot) == Z.Hand) &&
                        (link.bounces > 0 || DogmaDeckCount(1 - player) >= 2);
                case DogmaKind.RecoverAndBottomDeck:
                case DogmaKind.ShareAttack:
                    return (slot == link.target || slot == link.secondTarget) &&
                        StillHere(link.target, link.targetVersion) && StillHere(link.secondTarget, link.secondVersion) &&
                        (step.kind != DogmaKind.ShareAttack || FaceUp(slot) &&
                            Attack(slot == link.target ? link.secondTarget : link.target) > 0);
                case DogmaKind.Material:
                    return RitualGroup(player, link.firstPick, step, link.targets, slot);
            }
            if (!Matches(step.choice, player, link.source, slot, false)) return false;
            switch (step.kind)
            {
                case DogmaKind.Ritual: return CanSpecial(player, card, Zone(slot)) &&
                    RitualGroup(player, slot, step, null, -1);
                case DogmaKind.SendDifferentNames:
                    if (link.firstPick >= 0) return card.name != cards[link.firstPick].card.name;
                    for (int j = 0; j < Count; j++)
                        if (Controller(j) == player && Zone(j) == Z.ExtraDeck && cards[j].card.name != card.name) return true;
                    return false;
                case DogmaKind.EachSend: return DogmaDeckCount(1 - player) != 0;
                case DogmaKind.SendForRevival:
                case DogmaKind.SendAtLeastTargetAttack:
                    return StillHere(link.target, link.targetVersion) && FaceUp(link.target) &&
                        (Zone(slot) == Z.ExtraDeck || card.type.Contains("Monster") && step.filter.Matches(card)) &&
                        card.atk >= Attack(link.target);
                case DogmaKind.SendForSearch:
                    var search = (DogmaAction)link.ability.steps[link.step + 1];
                    for (int i = 0; i < Count; i++)
                        if (cards[i].card.atk <= card.atk && Matches(search.choice, player, link.source, i, false) &&
                            CanMove(i, Z.Hand, MoveReason.Move)) return true;
                    return false;
                case DogmaKind.SearchBySentAttack: return card.atk <= link.eventAmount && CanMove(slot, Z.Hand, MoveReason.Move);
                case DogmaKind.SearchFiltered: return (step.filter == null || card.type == "Ritual Monster" ||
                    step.filter.Matches(card)) && CanMove(slot, Z.Hand, MoveReason.Move);
                case DogmaKind.SetTrap: return HasBackRowSpace(player);
                default: return true;
            }
        }

        private static void AppendDogma(ref Link link, int slot)
        {
            int size = link.targets?.Length ?? 0;
            // A fork shares previously selected arrays. Never mutate an existing selection.
            Array.Resize(ref link.targets, size + 1);
            link.targets[size] = slot;
        }

        private bool SendDogmaGroup(ref Link link, int slot, int count)
        {
            AppendDogma(ref link, slot);
            link.firstPick = slot;
            link.previous = true;
            if (link.targets.Length < count) return false;
            foreach (int target in link.targets)
                link.previous &= Move(target, Z.Graveyard, MoveReason.Move);
            link.targets = null;
            link.firstPick = -1;
            return true;
        }

        private bool ResolveDogma(ref Link link, DogmaAction step, int slot, bool? accept)
        {
            int player = link.player, source = link.source;
            int first = link.firstPick;
            bool available = true;
            if (step.use == Use.Choose)
            {
                available = false;
                for (int j = 0; j < Count && !available; j++) available = DogmaChoice(link, step, j);
                if (!available) { link.previous = false; return true; }
            }
            if (step.optional && accept == false)
            {
                link.previous = step.kind == DogmaKind.SummonOrRecover && Move(first, Z.Hand, MoveReason.Move);
                return true;
            }
            if (step.use == Use.Choose && !DogmaChoice(link, step, slot)) return false;
            if (step.optional && step.use != Use.Choose && !accept.HasValue && SpecialCandidate(player, first)) return false;
            bool valid = StillHere(link.target, link.targetVersion);
            bool present = StillHere(source, link.sourceVersion);
            link.previous = false;
            switch (step.kind)
            {
                case DogmaKind.ForbidExtra:
                case DogmaKind.ForbidExtraThroughNextTurn:
                    int until = Turn + (step.kind == DogmaKind.ForbidExtra ? 0 : ActivePlayer == player ? 2 : 1);
                    if (player == 0) dogmaLock.first = Math.Max(dogmaLock.first, until);
                    else dogmaLock.second = Math.Max(dogmaLock.second, until);
                    break;
                case DogmaKind.SummonAndBanishTargets:
                    if (present && Move(source, Z.Monster, MoveReason.Summon))
                        for (int i = 0; i < link.targets.Length; i++)
                            if (StillHere(link.targets[i], link.versions[i])) Move(link.targets[i], Z.Banished, MoveReason.Banish);
                    break;
                case DogmaKind.DestroyAttackersAndBurn:
                    int damage = 0;
                    for (int i = 0; i < Count; i++)
                        if (Controller(i) != player && Zone(i) == Z.Monster && !cards[i].defending &&
                            Move(i, Z.Graveyard, MoveReason.Destroy) && DogmaExtra(i)) damage += step.amount;
                    if (damage > 0) Adjust(1 - player, -damage);
                    break;
                case DogmaKind.EquipTarget:
                    if (present && valid && FaceUp(link.target)) equipment.Add((source, link.target));
                    else if (present) Move(source, Z.Graveyard, MoveReason.Move);
                    break;
                case DogmaKind.DoubleAttackVsAttackPosition:
                    if (valid && Modify(link.target, source, new ModifyAction { change = Change.Attack,
                        amount = cards[link.target].originalAttack }))
                    {
                        var boosted = cards[link.target];
                        boosted.centralAttackTurn = Turn;
                        cards[link.target] = boosted;
                    }
                    break;
                case DogmaKind.DestroyBattleOpponent:
                    int enemy = player == ActivePlayer ? defending : attacking;
                    if (BattleParticipant(enemy) && Controller(enemy) != player) Move(enemy, Z.Graveyard, MoveReason.Destroy);
                    break;
                case DogmaKind.SetTrap:
                    if (Move(slot, Z.BackRow, MoveReason.Set))
                    {
                        var trap = cards[slot];
                        trap.setTurnRequirement = step.setCondition;
                        cards[slot] = trap;
                        Shuffle(player);
                    }
                    break;
                case DogmaKind.Ritual:
                case DogmaKind.ChooseRecovery:
                    link.firstPick = slot;
                    link.previous = true;
                    break;
                case DogmaKind.SummonOrRecover:
                    link.previous = SpecialCandidate(player, first) ? Move(first, Z.Monster, MoveReason.Summon) :
                        Move(first, Z.Hand, MoveReason.Move);
                    break;
                case DogmaKind.Material:
                    AppendDogma(ref link, slot);
                    link.bounces += Level(slot);
                    // A partial selection is still resolving the same ifSuccess step.
                    // Preserve its prerequisite across the next choice and any fork.
                    link.previous = true;
                    if (link.bounces < Level(first)) return false;
                    link.previous = ResolveRitual(link);
                    break;
                case DogmaKind.ShareAttack:
                    Modify(slot, source, new ModifyAction { change = Change.Attack, duration = Duration.UntilLeaves,
                        amount = Attack(slot == link.target ? link.secondTarget : link.target) });
                    break;
                case DogmaKind.RecoverAndBottomDeck:
                    if (Move(slot, Z.Hand, MoveReason.Move) && Zone(slot) == Z.Hand)
                        Move(slot == link.target ? link.secondTarget : link.target, Z.Deck, MoveReason.Move);
                    break;
                case DogmaKind.SearchBySentAttack:
                case DogmaKind.SearchFiltered:
                    bool search = Zone(slot) == Z.Deck;
                    link.previous = Move(slot, Z.Hand, MoveReason.Move) && Reveal(slot);
                    if (search) Shuffle(player);
                    break;
                case DogmaKind.SendDifferentNames:
                case DogmaKind.OpponentSends:
                    return SendDogmaGroup(ref link, slot, step.count);
                case DogmaKind.SendHalfOrReturnExtra:
                    if (Zone(slot) == Z.Monster)
                    {
                        for (int k = 0; k < Count; k++)
                            if (Controller(k) != player && Zone(k) == Z.Monster && FaceUp(k) && DogmaExtra(k))
                                Move(k, Z.ExtraDeck, MoveReason.Move);
                        break;
                    }
                    if (link.bounces == 0) link.bounces = DogmaDeckCount(1 - player) / 2;
                    return SendDogmaGroup(ref link, slot, link.bounces);
                case DogmaKind.GainHalfSentAttack:
                    if (present && link.eventAmount > 0)
                        Modify(source, source, new ModifyAction { change = Change.Attack, amount = link.eventAmount / 2 });
                    break;
                default:
                    bool deckSend = Zone(slot) == Z.Deck;
                    link.previous = Move(slot, Z.Graveyard, MoveReason.Move) && Zone(slot) == Z.Graveyard;
                    if (link.previous) link.eventAmount += cards[slot].card.atk;
                    if (deckSend) Shuffle(player);
                    break;
            }
            return true;
        }
    }
}
