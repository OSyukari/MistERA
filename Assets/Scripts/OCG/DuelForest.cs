using System.Collections.Generic;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        private int forestLock;
        internal bool IsTuner(int slot) => cards[slot].card.tuner || cards[slot].tunerTurn == Turn;

        private bool ActiveId(int player, int id, CardZone zone = CardZone.Monster)
        {
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.player == player && c.zone == zone && c.up && c.card.id == id &&
                    !HasChange(i, Change.Silence) && !ColumnMuted(i)) return true;
            }
            return false;
        }

        private bool MalissLink(int slot) => Has(slot) && Zone(slot) == CardZone.Monster &&
            cards[slot].up && cards[slot].card.linkRating > 0 && cards[slot].card.tags?.Contains("Maliss") == true;

        private bool PointsToMonster(int link)
        {
            for (int i = 0; i < Count; i++)
                if (PointsAt(link, i)) return true;
            return false;
        }

        private bool CrypterProtected(Link link) => cards[link.source].card.id == 21848500 &&
            link.ability.id == "banish" && StillHere(link.source, link.sourceVersion) && PointsToMonster(link.source);

        private bool HasMalissLink(int player)
        {
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && MalissLink(i)) return true;
            return false;
        }

        private bool UndergroundBlocks(int player, int defender) =>
            !MalissLink(defender) && ActiveId(player, 68337209, CardZone.BackRow) && HasMalissLink(player);

        private int BaseAttack(int slot) => AuraSwapStats(slot) ? cards[slot].originalDefense : AuraBaseAttack(slot);

        private bool TbExtra(int player, int slot)
        {
            if (!MalissExtra(slot) || !CanSpecial(player, cards[slot].card, CardZone.ExtraDeck) ||
                Placement(player, true, true) < 0) return false;
            int count = 0;
            foreach (var c in cards)
                if (c.player != player && Field(c.zone) && ++count == 3) return true;
            return false;
        }

        private bool MalissExtra(int slot) => cards[slot].card.linkRating > 0 && cards[slot].card.tags?.Contains("Maliss") == true;

        private int ForestColumns(int player)
        {
            int free = 0;
            for (int i = 0; i < 5; i++) if (ColumnFree(player, i) && ++free == 2) break;
            return free;
        }

        private bool ForestAvailable(int player, int source, DuelAbility a)
        {
            if (!(a.steps[0] is RuleAction rule)) return true;
            if (rule.kind == RuleKind.Poplar) return ForestColumns(player) == 2;
            if (rule.kind == RuleKind.Silvera)
            {
                foreach (var c in cards)
                    if (c.player != player && c.zone == CardZone.Monster && c.up &&
                        c.card.linkRating == 0 && c.card.type != "Token") return true;
                return false;
            }
            return true;
        }

        private bool ForestRule(RuleKind kind, int player, int source)
        {
            var link = chain[chain.Count - 1];
            switch (kind)
            {
                case RuleKind.ForestLock:
                    forestLock |= 1 << player;
                    return true;
                case RuleKind.Gwc:
                    Adjust(player, BaseAttack(link.firstPick));
                    return true;
                case RuleKind.GrantTuner:
                    if (!StillHere(link.target, link.targetVersion) || !cards[link.target].up) return false;
                    var target = cards[link.target];
                    target.tunerTurn = Turn;
                    cards[link.target] = target;
                    return true;
                case RuleKind.Poplar:
                    if (link.firstPick == link.secondTarget) return PlaceForest(link.secondTarget, link.secondVersion);
                    bool placed = PlaceForest(link.target, link.targetVersion);
                    return PlaceForest(link.secondTarget, link.secondVersion) || placed;
                case RuleKind.Silvera:
                    for (int i = 0; i < Count; i++)
                    {
                        var c = cards[i];
                        if (c.player == player || c.zone != CardZone.Monster || !c.up ||
                            c.card.linkRating > 0 || c.card.type == "Token" || ImmuneToActivation(i, source)) continue;
                        c.up = false;
                        c.defending = true;
                        c.tunerTurn = c.tbLock = c.revealed = 0;
                        c.reducedTurn = c.crownedTurn = c.extraBattleAttackTurn = c.synchroShieldTurn = 0;
                        c.banishOnLeave = false;
                        c.usedFaceUp = false;
                        cards[i] = c;
                        EquipmentMoved(i, CardZone.Monster);
                        for (int m = modifiers.Count - 1; m >= 0; m--)
                            if (modifiers[m].slot == i || modifiers[m].source == i &&
                                modifiers[m].action.duration == Duration.WhileSource) modifiers.RemoveAt(m);
                    }
                    return true;
                case RuleKind.Binder:
                    bool moved = false;
                    for (int i = 0; i < link.targets.Length; i++)
                        if (StillHere(link.targets[i], link.versions[i]))
                            moved |= Move(link.targets[i], CardZone.Banished, MoveReason.Banish);
                    return moved;
            }
            return false;
        }

        private bool PlaceForest(int slot, int revision)
        {
            if (!StillHere(slot, revision) || !HasBackRowSpace(Controller(slot)) ||
                !Move(slot, CardZone.BackRow, MoveReason.Move)) return false;
            var c = cards[slot];
            c.continuousSpell = true;
            cards[slot] = c;
            return true;
        }

        private bool VengeancePair(int player, int source, DuelAbility a, IReadOnlyList<int> costs) =>
            costs != null && costs.Count == 2 && CostAllowed(a, player, source, costs[0]) &&
            CostAllowed(a, player, source, costs[1]) && cards[costs[0]].card.type == "Spell Card" &&
            cards[costs[1]].card.type == "Trap Card";

        private bool BinderSlot(DuelAbility a, int player, int source, int slot) =>
            Matches(a.target, player, source, slot, true) && CanMove(slot, CardZone.Banished, MoveReason.Banish);

        private bool ForestOffers(int player, int source, int index, DuelAbility a, List<Activation> offers)
        {
            if (cards[source].card.id == 23151193 && a.id == "summon")
            {
                for (int i = 0; i < Count; i++)
                    if (cards[i].card.type == "Spell Card" && CostAllowed(a, player, source, i))
                        for (int j = 0; j < Count; j++)
                            if (cards[j].card.type == "Trap Card" && CostAllowed(a, player, source, j))
                                offers.Add(new Activation(source, index, -1, -1, 0, costs: new[] { i, j }));
                return true;
            }
            if (!(a.steps[0] is RuleAction { kind: RuleKind.Binder })) return false;
            for (int i = 0; i < Count; i++)
            {
                if (!BinderSlot(a, player, source, i)) continue;
                offers.Add(new Activation(source, index, -1, i, 0));
                for (int j = i + 1; j < Count; j++)
                {
                    if (!BinderSlot(a, player, source, j)) continue;
                    offers.Add(new Activation(source, index, -1, -1, 0, targets: new[] { i, j }));
                    for (int k = j + 1; k < Count; k++)
                        if (BinderSlot(a, player, source, k))
                            offers.Add(new Activation(source, index, -1, -1, 0, targets: new[] { i, j, k }));
                }
            }
            return true;
        }

        private bool BinderTargets(DuelAbility a, int player, int source, ref int target, ref IReadOnlyList<int> targets,
            out int[] selected, out int[] versions)
        {
            selected = versions = null;
            if (targets != null && target != -1) return false;
            targets ??= new[] { target };
            if (targets.Count < 1 || targets.Count > 3) return false;
            selected = new int[targets.Count];
            versions = new int[targets.Count];
            for (int i = 0; i < targets.Count; i++)
            {
                if (!BinderSlot(a, player, source, targets[i])) return false;
                for (int j = 0; j < i; j++) if (targets[j] == targets[i]) return false;
                selected[i] = targets[i];
                versions[i] = cards[targets[i]].revision;
            }
            target = selected[0];
            targets = null;
            return true;
        }

        private bool Spoils(int player, int source, int slot) => Has(slot) && slot != source &&
            Controller(slot) == player && (Zone(slot) == CardZone.Hand || Field(Zone(slot))) &&
            cards[slot].card.tags?.Contains("SinfulSpoils") == true && CanMove(slot, CardZone.Graveyard, MoveReason.Move);

        private bool HallowedCandidate(int player, int source, int summon)
        {
            int needed = cards[summon].card.level / 4;
            if (needed < 1 || !CanSpecial(player, cards[summon].card, CardZone.ExtraDeck)) return false;
            bool room = Placement(player, true, false) >= 0;
            for (int i = 0; i < Count; i++)
                if (Spoils(player, source, i))
                {
                    room |= Zone(i) == CardZone.Monster;
                    if (--needed <= 0 && room) return true;
                }
            return false;
        }

        internal bool PendingHallowed => PendingChoice && cards[chain[chain.Count - 1].source].card.id == 94845588 &&
            PendingAction is ZoneAction { fromExtra: true };

        internal IEnumerable<int[]> HallowedGroups(int summon)
        {
            var link = chain[chain.Count - 1];
            int[] selected = new int[cards[summon].card.level / 4];
            return Select(0, 0);
            IEnumerable<int[]> Select(int start, int count)
            {
                if (count == selected.Length)
                {
                    if (Placement(link.player, true, false, selected) >= 0) yield return (int[])selected.Clone();
                    yield break;
                }
                for (int i = start; i < Count; i++)
                    if (Spoils(link.player, link.source, i))
                    {
                        selected[count] = i;
                        foreach (var group in Select(i + 1, count + 1)) yield return group;
                    }
            }
        }

        private bool Hallowed(Link link, int summon, IReadOnlyList<int> group)
        {
            if (group == null || group.Count != cards[summon].card.level / 4) return false;
            for (int i = 0; i < group.Count; i++)
            {
                if (!Spoils(link.player, link.source, group[i])) return false;
                for (int j = 0; j < i; j++) if (group[j] == group[i]) return false;
            }
            if (Placement(link.player, true, false, group) < 0) return false;
            bool sent = false;
            for (int i = 0; i < group.Count; i++)
                sent |= Move(group[i], CardZone.Graveyard, MoveReason.Move) && Zone(group[i]) == CardZone.Graveyard;
            if (sent) Move(summon, CardZone.Monster, MoveReason.Summon, procedure: true, byEffectFromExtra: true);
            return true;
        }
    }
}
