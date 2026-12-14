using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
    public readonly struct Activation
    {
        public readonly int source, abilityIndex, cost, target, secondTarget, costId;
        public readonly int[] costs, targets;
        internal Activation(int slot, int index, int paid, int selected, int paidId, int second = -1,
            int[] costs = null, int[] targets = null)
        {
            this.costs = costs;
            this.targets = targets;
            source = slot; abilityIndex = index; cost = paid; target = selected;
            secondTarget = second;
            costId = paidId;
        }
    }

    public sealed partial class DuelState
    {
        private struct Link
        {
            internal DuelAbility ability;
            internal int player, source, sourceVersion, target, targetVersion, eventCard, eventVersion;
            internal bool activationNegated, effectNegated, previous;
            internal int step;
            internal int secondTarget, secondVersion, exchangeRemaining, eventAmount, firstPick;
            internal int[] targets, versions;
            internal int bounces;
            internal int triggeringAttack;
            internal int paidSlot;
            internal int eraHost, eraHostVersion;
            internal bool wasSet, grouped;
            internal int blockedTypes, paidCount;
        }
        private readonly List<Link> chain = new List<Link>();
        private readonly List<Link> cleanup = new List<Link>();
        private readonly HashSet<(int, int, string, Limit)> used = new HashSet<(int, int, string, Limit)>();
        private bool resolving;
        public int ChainCount => chain.Count;
        public bool TopActivationNegated => chain.Count != 0 && chain[chain.Count - 1].activationNegated;
        public bool TopEffectNegated => chain.Count != 0 && chain[chain.Count - 1].effectNegated;

        private static bool SideMatches(Side side, int player, int other)
            => side == Side.Either || (side == Side.Mine) == (player == other);

        private bool Matches(CardQuery query, int player, int source, int slot, bool targeting)
        {
            if (!Has(slot) || query.excludeSelf && slot == source || query.self && slot != source) return false;
            if (query.filter?.eraGender != null && EraGender(slot) != query.filter.eraGender) return false;
            var c = cards[slot];
            if (query.trapDestination && ((c.zone == CardZone.Graveyard) != (c.player == player) ||
                !HasBackRowSpace(c.owner))) return false;
            if (query.mainMonster && (c.zone != CardZone.Monster || c.position >= 5) ||
                query.maxAttack.HasValue && (!c.up || Attack(slot) > query.maxAttack.Value) ||
                query.differentFromGrave && GraveContains(player, c.card.id)) return false;
            if (c.zone == CardZone.Banished && !c.up && query.filter != null) return false;
            if (c.card == AnonymousCard && (query.filter != null || targeting || c.zone != CardZone.Hand))
                return false;
            if (!query.Includes(c.zone) || !SideMatches(query.side, player,
                    c.zone == CardZone.Attached && Has(c.parent) ? Controller(c.parent) : c.player) ||
                query.faceUpOnField && Field(c.zone) && !c.up ||
                query.center && (MonsterPosition(slot) != 2 || Level(slot) == 0) ||
                query.currentLevelLimit.HasValue && (Level(slot) == 0 || Level(slot) > query.currentLevelLimit) ||
                query.minCurrentLevel.HasValue && Level(slot) < query.minCurrentLevel ||
                query.withSynchro && !HasSynchro(player) ||
                query.faceUp && !c.up || query.equipped && !IsEquip(slot) ||
                query.attachedToSelf && c.parent != source || query.special && !c.special ||
                query.revivable && !SpecialCandidate(player, slot) || query.silenceable && !CanSilence(slot) ||
                targeting && (HasChange(slot, Change.PreventTarget) || !CanTarget(player, slot))) return false;
            if (query.faceDownOr && !c.up && Field(c.zone)) return true;
            // A monster being treated as an Equip Spell has no monster race
            // on the field. The face-down alternative above remains legal.
            if (c.zone == CardZone.BackRow && c.up && !string.IsNullOrEmpty(query.filter?.race))
                return false;
            // A private search may inspect the player's own deck. Never offer private opposing slots.
            if (player != c.player && VisibleId(player, slot) == 0 &&
                (!Field(c.zone) || query.filter != null)) return false;
            if (query.filter?.cardId != null && c.copiedName > 0 && c.copiedName == query.filter.cardId)
                return query.filter.MatchesReferences(c.card);
            if (query.filter?.tag == MachineTag && (c.machine.converted || MachineEquipment(slot)))
                return (!query.filter.monster || c.zone == CardZone.Monster) && query.filter.MatchesReferences(c.card);
            return query.filter == null || query.filter.Matches(c.card, c.continuousSpell, IsTuner(slot));
        }

        private bool EventFor(DuelAbility a, int player, int source, out Occurrence found)
        {
            found = new Occurrence { slot = -1 };
            if (a.on == DuelEvent.None) return true;
            var window = chain.Count == 0 ? events : triggerWindow;
            if (a.on == DuelEvent.MonstersSentTogether) return DracotailSent(window, source, out found);
            for (int i = window.Count - 1; i >= 0; i--)
            {
                var e = window[i];
                if (cards[source].card.id == 39650 && a.id == "Reinforce" && !Field(e.from)) continue;
                if (cards[source].card.id == 39650 && a.id == "Regroup" && e.to != CardZone.Graveyard) continue;
                if (cards[source].card.id == 44482554 && a.id == "revive" && !PanPresent(source, e, window)) continue;
                if (a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Declare } declaration &&
                    (!StillHere(e.slot, e.revision) || !PointsAt(source, e.slot) ||
                    !cards[e.slot].up || Level(e.slot) == 0 || Level(e.slot) == declaration.level)) continue;
                if (a.destroyedBy != 0 && a.destroyedBy != e.effectId) continue;
                if (a.destroyedOther && (e.slot == source || !Field(e.from) || !e.battle && e.effectPlayer != 1 - player))
                    continue;
                if (a.synchroMaterial && !e.synchroMaterial) continue;
                if (a.fusionMaterial && !e.fusionMaterial) continue;
                if (e.to == CardZone.Banished && StillHere(e.slot, e.revision) && !cards[e.slot].up &&
                    (a.eventSelf || a.eventFilter != null)) continue;
                if (a.eventSelf && source != e.slot || !SideMatches(a.eventSide, player, e.player)) continue;
                if (a.eventSelf && !StillHere(source, e.revision) || a.wasSet && !e.wasSet ||
                    a.onFieldBefore && !Field(e.from) || a.alreadyPresent && cards[source].movedAt >= e.stamp) continue;
                if (a.on != e.kind && !(a.on == DuelEvent.Moved && e.slot >= 0 && e.from != e.to) &&
                    !(a.on == DuelEvent.LeftExtraDeck && e.from == CardZone.ExtraDeck) &&
                    !(a.on == DuelEvent.Summoned && e.kind == DuelEvent.Special) &&
                    !(a.on == DuelEvent.SentToGrave && e.to == CardZone.Graveyard) &&
                    !(a.on == DuelEvent.Banished && e.to == CardZone.Banished)) continue;
                if (a.steps[0] is MachineAction && !MachineEvent(source, a, e)) continue;
                if (a.eventFilter != null && !(e.kind == DuelEvent.Attack || e.kind == DuelEvent.BattleDamage ||
                    e.kind == DuelEvent.Battled ?
                    BattleInvolves(a.eventFilter, e) : Has(e.slot) && a.eventFilter.Matches(cards[e.slot].card))) continue;
                if (a.battleDestroyed && !e.battle || a.battleParticipant &&
                    (!BattleParticipant(source) || defending < 0 &&
                        (a.on == DuelEvent.Attack || a.on == DuelEvent.DamageStepStart))) continue;
                if ((a.lostAce || a.lostExtra) && (e.from != CardZone.Monster || a.lostAce && e.wasSet ||
                    !e.battle && e.effectPlayer != 1 - e.player || a.lostExtra && e.previousPosition < 5)) continue;
                found = e;
                return true;
            }
            return false;
        }

        private (int, int, string, Limit) Key(int source, int player, DuelAbility a) =>
            (player, a.limit == Limit.CopyTurn || a.limit == Limit.CopyChain ? source : cards[source].card.id,
                a.sharedLimit ?? a.id, a.limit);

        // The same gate applies to generated offers and direct activation requests.
        // EventFor still requires a matching event in the current trigger window.
        private bool DamageTimingAllows(int source, DuelAbility a)
        {
            if (a.exceptDamageStep || a.timing == Timing.Main) return false;
            if (a.steps[0] is RuleAction { kind: RuleKind.Verre }) return CurrentDamageStep == DamageStep.Calculation;
            if (Zone(source) == CardZone.Monster && Doomed(source) &&
                a.on != DuelEvent.Battled && a.on != DuelEvent.BattleDamage &&
                a.on != DuelEvent.Flipped && a.on != DuelEvent.AfterCalculation) return false;

            if (a.timing == Timing.Trigger)
            {
                switch (a.on)
                {
                    case DuelEvent.MonstersSentTogether: return true;
                    case DuelEvent.DamageStepStart: return CurrentDamageStep == DamageStep.Start;
                    case DuelEvent.BeforeCalculation: return CurrentDamageStep == DamageStep.BeforeCalculation;
                    case DuelEvent.Calculation: return CurrentDamageStep == DamageStep.Calculation;
                    case DuelEvent.BattleDamage:
                    case DuelEvent.Battled:
                    case DuelEvent.Flipped:
                    case DuelEvent.AfterCalculation: return CurrentDamageStep == DamageStep.AfterCalculation;
                    case DuelEvent.DamageStepEnd: return CurrentDamageStep == DamageStep.End;
                    case DuelEvent.Moved: return a.eventSelf || a.lostAce || a.lostExtra;
                    case DuelEvent.Destroyed: return a.eventSelf || a.battleDestroyed ||
                        CurrentDamageStep != DamageStep.Calculation;
                    case DuelEvent.Summoned:
                    case DuelEvent.Special:
                    case DuelEvent.Discarded:
                    case DuelEvent.Banished:
                    case DuelEvent.SentToGrave: return a.eventSelf;
                    default: return false;
                }
            }

            if (a.counter) return true;
            bool early = CurrentDamageStep == DamageStep.Start || CurrentDamageStep == DamageStep.BeforeCalculation;
            foreach (var step in a.steps)
            {
                // Negating an effect alone (e.g. Ash Blossom) does not qualify.
                if (step is NegateAction { activation: true }) return true;
                if (early && (step is ModifyAction { change: Change.Attack or Change.Defense } ||
                    step is TacticsAction { kind: Tactic.Droplet })) return true;
            }
            return false;
        }

        private bool Available(int player, int source, int index, out DuelAbility a, out Occurrence trigger)
        {
            a = null;
            trigger = default;
            if (resolving || PendingOpening || Finished || !Has(source) ||
                (uint)index >= (uint)cards[source].card.abilities.Count) return false;
            var c = cards[source];
            a = c.card.abilities[index];
            if (hasEra && !MachineAvailable(player, source, a)) return false;
            if (c.card.archetype == Dogmarra && !DogmarraAvailable(player, source, a)) return false;
            if (c.card.archetype == GoblinTag && !EraAvailable(player, source, a)) return false;
            if (a.delayedSearch ? c.searchTurn != Turn || c.searchPlayer != player :
                c.player != player || c.tbLock == Turn || c.continuousSpell) return false;
            if (!BrandedAvailable(player, source, a) ||
                !WitchAvailable(a, player, source) || !ForestAvailable(player, source, a)) return false;
            if (CurrentDamageStep != DamageStep.None && !DamageTimingAllows(source, a)) return false;
            if (c.zone == CardZone.Monster && !c.up && !a.delayedSearch) return false;
            if (c.card.id == Vidolium && a.play && !ColumnFree(player, 0) && !ColumnFree(player, 4) ||
                a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Terminus } && !PatronBattle(player)) return false;
            if (chain.Count > 0 && chain[chain.Count - 1].ability.delayedSearch) return false;
            if (a.asTrap && !c.continuousTrap || a.delayedSearch && (c.searchTurn != Turn || chain.Count != 0))
                return false;
            if (a.steps[0] is StrikerAction opener)
            {
                if (opener.kind == StrikerKind.Pair && !CanPair(player, source)) return false;
                if (opener.kind == StrikerKind.Donate && !SpecialCandidate(1 - player, source)) return false;
                if (opener.kind == StrikerKind.Rewrite && (chain.Count == 0 ||
                    chain[chain.Count - 1].triggeringAttack < 2000)) return false;
            }
            if (a.toCenter && Placement(player, false, false, requested: 2) < 0 ||
                a.fromCenter && MonsterPosition(source) != 2 ||
                a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Swap } && !CanSwap(player, source)) return false;
            if (a.play && c.card.race == "Quick-Play" &&
                (c.zone == CardZone.Hand ? ActivePlayer != player : c.setTurn == Turn)) return false;
            if (a.summonedThisTurn && c.summonedTurn != Turn ||
                a.maxSpells.HasValue && SpellCount(player) > a.maxSpells.Value ||
                a.needsFreeExtra && !HasAceDestination(player, source) ||
                a.recyclePairs && !HasRecyclePair(player, source)) return false;
            if (c.zone == CardZone.Banished && !c.up && !a.delayedSearch) return false;
            if (a.banishDeckCost > 0 && !CanBanishForDraw(player, a.banishDeckCost, ((DrawAction)a.steps[0]).count))
                return false;
            if (c.zone == CardZone.None || !a.delayedSearch && a.from != c.zone && a.alternateFrom != c.zone ||
                (a.ownTurn && ActivePlayer != player) ||
                (a.phase != Phase.Any && a.phase != CurrentPhase) || a.payLife > life[player] ||
                (a.limit != Limit.None && used.Contains(Key(source, player, a)))) return false;
            if (a.timing == Timing.Main && (ActivePlayer != player || CurrentPhase != Phase.Main || chain.Count != 0))
                return false;
            if (a.timing == Timing.Trigger && chain.Count != 0 && chain[chain.Count-1].ability.timing != Timing.Trigger) return false;
            if (a.timing == Timing.Response && chain.Count == 0) return false;
            if (!TacticsAvailable(a, player, source) || !Meets(player, source, a)) return false;
            if (chain.Count > 0)
            {
                var top = chain[chain.Count - 1];
                if ((top.blockedTypes & OriginalType(source)) != 0 &&
                    (top.player != player || top.ability.steps[0] is TacticsAction { kind: Tactic.Crown })) return false;
                if (top.ability.counter && !a.counter ||
                    a.respondsToType != null && cards[top.source].card.type != a.respondsToType) return false;
                foreach (var link in chain)
                    if (link.source == source && link.sourceVersion == c.revision &&
                        (a.dispose || link.ability.dispose || link.ability == a && a.timing == Timing.Trigger)) return false;
            }
            if (a.requires != null)
            {
                int needed = a.minimum;
                for (int i = 0; i < Count && needed > 0; i++)
                    if (Matches(a.requires, player, source, i, false)) needed--;
                if (needed > 0) return false;
            }
            return EventFor(a, player, source, out trigger);
        }

        private bool CostAllowed(DuelAbility a, int player, int source, int cost)
            => a.cost == null ? cost == -1 : WitchSubstitute(a, player, source, cost) || Matches(a.cost, player, source, cost, false) &&
                (!(a.steps[0] is EraAction { kind: GoblinEffect.ReturnRope }) ||
                    Has(AttachedTo(cost)) && EraGender(AttachedTo(cost)) == "Female") &&
                (!(a.steps[0] is TacticsAction { kind: Tactic.Droplet }) &&
                    !(a.payTo == CardZone.Graveyard && a.payAs == MoveReason.Move) ||
                    cards[cost].card.type != "Token" && !cards[cost].banishOnLeave &&
                    !(cards[cost].card.id == Vidolium && Field(Zone(cost)))) &&
                (cards[cost].card != AnonymousCard || a.payAs == MoveReason.Discard && a.cost.zone == CardZone.Hand) &&
                CanMove(cost, a.payTo, a.payAs);

        private DuelState Preview(DuelAbility a, int player, int source, int cost)
        {
            if (a.target == null && !(a.steps[0] is CardAction { use: Use.Choose }) &&
                !(a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Call })) return this;
            if (cost < 0 && (cards[source].up || !Field(Zone(source)))) return this;
            var preview = Fork();
            preview.Pay(a, player, source, cost);
            return preview;
        }

        private bool CanBanishForDraw(int player, int cost, int draw)
        {
            // Deck order interleaves both players. Verify all costs before committing any of them.
            foreach (int slot in deck)
            {
                if (Controller(slot) != player) continue;
                if (cost > 0)
                {
                    if (!CanMove(slot, CardZone.Banished, MoveReason.Banish)) return false;
                    cost--;
                }
                else if (--draw == 0) return true;
            }
            return false;
        }

        private void Pay(DuelAbility a, int player, int source, int cost)
        {
            if (a.delayedSearch) return;
            if (a.play && Zone(source) == CardZone.Hand) Move(source, CardZone.BackRow, MoveReason.Move);
            var c = cards[source];
            if (Field(c.zone)) c.up = true;
            if (a.onceFaceUp) c.usedFaceUp = true;
            if (c.zone == CardZone.Monster && !a.inherent) c.activatedTurn = Turn;
            cards[source] = c;
            if (a.selfBanish) Move(source, CardZone.Banished, MoveReason.Banish);
            if (a.selfTribute) Move(source, CardZone.Graveyard, MoveReason.Tribute);
            for (int i = 0, remaining = a.banishDeckCost; remaining > 0;)
            {
                int slot = deck[i];
                if (Controller(slot) != player) { i++; continue; }
                Move(slot, CardZone.Banished, MoveReason.Banish);
                var removed = cards[slot];
                removed.up = false;
                cards[slot] = removed;
                remaining--;
            }
            if (cost >= 0)
            {
                bool searched = Zone(cost) == CardZone.Deck;
                if (!PayWitchSubstitute(a, player, source, cost)) Move(cost, a.payTo, a.payAs);
                if (searched || Zone(cost) == CardZone.Deck) Shuffle(player);
            }
            Adjust(player, -(a.payHalf ? life[player] / 2 : a.payLife));
        }

        private bool TargetAllowed(DuelAbility a, int player, int source, int target, int cost)
        {
            if (a.target == null ? target != -1 : !Matches(a.target, player, source, target, true)) return false;
            if (a.steps[0] is MachineAction { effect: MachineEffect.Trap } && EraGender(target) == null) return false;
            if (a.steps[0] is RuleAction { kind: RuleKind.GrantTuner } && IsTuner(target)) return false;
            if (a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Chorozo } &&
                (!attackLive || target != attacking || !StillHere(attacking, attackRevision))) return false;
            if (a.target?.differentCostAttribute == true && !DifferentAttribute(cost, target) ||
                a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Call } && !SpecialCandidate(player, source)) return false;
            if (a.target != null && a.steps[0] is ZoneAction { use: Use.Source, to: CardZone.ExtraDeck } &&
                a.steps.Count > 1 && a.steps[1] is ZoneAction { use: Use.Target, reason: MoveReason.Summon } &&
                !CanReviveAfterReturn(player, source, target)) return false;
            if (a.target != null && a.steps[0] is ZoneAction {use:Use.Target,reason:MoveReason.Summon} &&
                !SpecialCandidate(player,target)) return false;
            if (a.steps[0] is CardAction first && first.use == Use.Choose && !first.optional && !(first is ExchangeAction))
            {
                var link = new Link { player = player, source = source, ability = a, firstPick = -1, paidSlot = cost,
                    sourceVersion = cards[source].revision, target = target, targetVersion = target < 0 ? -1 : cards[target].revision };
                for (int k = 0; k < Count; k++) if (ChoiceAllowed(link, first, k)) return true;
                return false;
            }
            return true;
        }

        public void CollectActivations(int player, List<Activation> result)
        {
            result.Clear();
            for (int s = 0; s < Count; s++)
            {
                if (Controller(s) != player && (cards[s].searchTurn != Turn || cards[s].searchPlayer != player)) continue;
                for (int k = 0; k < cards[s].card.abilities.Count; k++)
                {
                    if (!Available(player, s, k, out var a, out _)) continue;
                    if (ShaurusShuffle(s, a)) { CollectShaurus(player, s, k, a, result); continue; }
                    if (MachineGroupCost(s, a)) { CollectMachineCosts(player, s, k, a, result); continue; }
                    if (a.steps[0] is DracotailAction) { CollectDracotail(player, s, k, a, result); continue; }
                    if (a.steps[0] is RuleAction { kind: RuleKind.Patronus }) CollectPatronus(a, player, s, k, result);
                    if (ForestOffers(player, s, k, a, result)) continue;
                    if (a.recyclePairs || a.steps[0] is TacticsAction { kind: Tactic.Droplet })
                        CollectGroups(player, s, k, a, result);
                    if (a.detach > 0)
                    {
                        CollectDetachments(player, s, k, a, result);
                        if (a.detach > 1) continue;
                    }
                    for (int cost = a.cost == null ? -1 : 0; cost < (a.cost == null ? 0 : Count); cost++)
                    {
                        if (!CostAllowed(a, player, s, cost)) continue;
                        var paid = Preview(a, player, s, cost);
                        int paidId = cost < 0 ? 0 : cards[cost].card.id;
                        for (int t = a.target == null ? -1 : 0; t < (a.target == null ? 0 : Count); t++)
                        {
                            if (!paid.TargetAllowed(a, player, s, t, cost)) continue;
                            if (a.secondTarget == null) result.Add(new Activation(s, k, cost, t, paidId));
                            else for (int u = 0; u < Count; u++)
                                if (u != t && paid.Matches(a.secondTarget, player, s, u, true) &&
                                    paid.PairLevels(s, t, u))
                                    result.Add(new Activation(s, k, cost, t, paidId, u));
                        }
                    }
                }
            }
        }

        private readonly List<Occurrence> triggerWindow = new List<Occurrence>();
        public bool TryActivate(int player, Activation offer)
            => TryActivate(player, offer.source, offer.abilityIndex, offer.costs == null ? offer.cost : -1,
                offer.targets == null ? offer.target : -1, offer.targets == null ? offer.secondTarget : -1,
                targets: offer.targets, costs: offer.costs);
        public bool TryActivate(int player, int source, int abilityIndex, int cost = -1, int target = -1, int secondTarget = -1,
            IReadOnlyList<int> targets = null, IReadOnlyList<int> costs = null)
        {
            if (!Available(player, source, abilityIndex, out var a, out var trigger)) return false;
            int blocked = a.steps[0] is TacticsAction { kind: Tactic.Crown } ? 1 : 0;
            int[] selected = null, versions = null;
            if (ShaurusShuffle(source, a))
            {
                if (target != -1 || secondTarget != -1 ||
                    !ShaurusTargets(player, source, a, targets, out selected, out versions)) return false;
                target = selected[0];
                secondTarget = selected[2];
                targets = null;
            }
            if (a.steps[0] is DracotailAction && !DracotailTargets(player, source, a, ref target, ref secondTarget,
                targets, out selected, out versions)) return false;
            if (a.steps[0] is RuleAction { kind: RuleKind.Patronus } &&
                !PatronusTargets(a, player, source, ref target, ref targets, out selected, out versions)) return false;
            if (a.steps[0] is RuleAction { kind: RuleKind.Binder } &&
                !BinderTargets(a, player, source, ref target, ref targets, out selected, out versions)) return false;
            if (MachineGroupCost(source, a))
            {
                if (cost != -1 || !MachineCosts(player, source, a, costs)) return false;
                cost = costs[0];
            }
            else if (a.detach != 0)
            {
                if (!OverlayCosts(a, source, player, ref cost, ref target, ref costs, targets,
                    out selected, out versions)) return false;
            }
            else if (cards[source].card.id == 23151193 && a.id == "summon")
            {
                if (cost != -1 || !VengeancePair(player, source, a, costs)) return false;
                cost = costs[0];
            }
            else if (costs != null)
            {
                if (cost != -1 || !DropletCosts(a, player, source, costs, out blocked)) return false;
                cost = costs[0];
            }
            if (!CostAllowed(a, player, source, cost)) return false;
            if (costs == null && a.steps[0] is TacticsAction { kind: Tactic.Droplet }) blocked = OriginalType(cost);
            if (a.recyclePairs && targets != null)
            {
                if (target != -1 || secondTarget != -1) return false;
                foreach (int candidate in targets)
                {
                    if (!Has(candidate)) return false;
                    if (cards[candidate].card.type == "Spell Card") secondTarget = candidate;
                    else target = candidate;
                }
            }
            var paid = Preview(a, player, source, cost);
            if (!paid.TargetAllowed(a, player, source, target, cost) ||
                (a.secondTarget == null ? secondTarget != -1 : secondTarget == target ||
                    !paid.Matches(a.secondTarget, player, source, secondTarget, true) ||
                    !paid.PairLevels(source, target, secondTarget))) return false;
            if (a.recyclePairs)
            {
                targets ??= new[] { target, secondTarget };
                if (!RecycleTargets(player, source, targets, out selected, out versions)) return false;
            }
            else if (targets != null && a.detach == 0 && !(a.steps[0] is DracotailAction)) return false;
            if (chain.Count == 0)
            {
                triggerWindow.Clear();
                if (a.timing == Timing.Trigger) triggerWindow.AddRange(events);
                else foreach (var e in events)
                    if (e.kind == DuelEvent.Added || LostSummon(e)) triggerWindow.Add(e);
                events.Clear();
            }
            if (a.limit != Limit.None) used.Add(Key(source, player, a));
            var c = cards[source];
            int triggeringAttack = c.zone == CardZone.Monster ? Attack(source) : -1;
            WatchPaid(player, a);
            TacticsPaid(player, source, a);
            int eraHost = c.card.id == 39652 ? EquippedTo(source) : -1;
            if (c.card.id == 99651 && a.play) { c.hostageTurn = Turn; cards[source] = c; }
            moveBatch++;
            Pay(a, player, source, cost);
            if (c.card.id == 39901 && a.id == "Discharge") MachineCounter(source, -c.eraCounters);
            if (costs != null)
                for (int k = 1; k < costs.Count; k++)
                    if (c.card.id == 23151193 || c.card.id == 79892) Move(costs[k], CardZone.Banished, MoveReason.Banish);
                    else Move(costs[k], CardZone.Graveyard, MoveReason.Move);
            if (a.inherent) return Move(source, CardZone.Monster, MoveReason.Summon, position: a.toCenter ? 2 : -1);
            chain.Add(new Link { ability = a, player = player, source = source,
                eraHost = eraHost, eraHostVersion = eraHost < 0 ? 0 : cards[eraHost].revision,
                bounces = c.card.id == 39901 ? c.eraCounters : 0,
                paidSlot = cost, triggeringAttack = triggeringAttack,
                wasSet = !c.up && c.zone == CardZone.BackRow, eventAmount = trigger.amount, firstPick = -1,
                targets = selected, versions = versions,
                blockedTypes = blocked, paidCount = costs?.Count ?? 1,
                sourceVersion = a.play ? cards[source].revision : c.revision,
                secondTarget = secondTarget, secondVersion = secondTarget < 0 ? -1 : cards[secondTarget].revision,
                target = target, targetVersion = target < 0 ? -1 : cards[target].revision,
                eventCard = trigger.slot, eventVersion = trigger.revision, previous = true });
            return true;
        }

        internal bool Negate(bool activation, bool destroy, bool permitEndRevival = false, bool gainDestroyedAttack = false)
        {
            if (chain.Count < 2) return false;
            int i = chain.Count - 2;
            var link = chain[i];
            if (activation && LostProtects(link) || CrypterProtected(link)) return false;
            if (activation) link.activationNegated = true;
            else link.effectNegated = true;
            if (activation && link.ability.activationLimit) used.Remove(Key(link.source, link.player, link.ability));
            chain[i] = link;
            bool destroyed = destroy && StillHere(link.source, link.sourceVersion) &&
                Move(link.source, CardZone.Graveyard, MoveReason.Destroy);
            if (permitEndRevival || gainDestroyedAttack && destroyed)
                AfterNegation(chain[i + 1], link.source, permitEndRevival, gainDestroyedAttack && destroyed);
            return true;
        }

        private bool StillHere(int slot, int revision) => Has(slot) && cards[slot].revision == revision;
        private int ResolveSlot(Link link, CardAction action, int selected)
        {
            // These effects apply to the field or the player even after their
            // source has moved as a cost or during an earlier resolution step.
            if (action is ElfnoteAction { kind: ElfnoteKind.Boost or ElfnoteKind.Terminus or
                ElfnoteKind.AttackLock }) return link.source;
            if (action is BrandedAction { kind: BrandedKind.Zero }) return link.source;
            if (action is MachineAction { effect: MachineEffect.Provoke or MachineEffect.Control or
                MachineEffect.Guard or MachineEffect.Penalty or MachineEffect.Avatar }) return link.source;
            if (action is EraAction { kind: GoblinEffect.Transform or GoblinEffect.TakeHand }) return link.source;
            switch (action.use)
            {
                case Use.Source: return StillHere(link.source, link.sourceVersion) ? link.source : -1;
                case Use.Target: return StillHere(link.target, link.targetVersion +
                    (action is EquipAction { revivedTarget: true } ? 1 : 0)) ? link.target : -1;
                case Use.SecondTarget: return StillHere(link.secondTarget, link.secondVersion) ? link.secondTarget : -1;
                case Use.EventCard: return StillHere(link.eventCard, link.eventVersion) ? link.eventCard : -1;
                case Use.All: return link.source;
                default: return ChoiceAllowed(link, action, selected) ? selected : -1;
            }
        }

        private bool PendingFusion(int player, int summon)
        {
            if (!PendingChoice || player != ChoosingPlayer) return false;
            var link = chain[chain.Count - 1];
            if (link.ability.steps[link.step] is StrikerAction { kind: StrikerKind.Link } action)
                return ChoiceAllowed(link, action, summon);
            return link.ability.steps[link.step] is FusionAction fusion && ChoiceAllowed(link, fusion, summon);
        }

        private bool ChoiceAllowed(Link link, CardAction action, int slot)
        {
            if (action is MachineAction machine) return MachineChoice(link, machine, slot);
            if (action is DogmarraAction dogmarra) return DogmarraChoice(link, dogmarra, slot);
            if (action is TacticsAction tactics) return TacticsChoice(link, tactics, slot);
            if (action is BrandedAction branded) return BrandedChoice(link, branded.kind, slot);
            if (!Matches(action.choice, link.player, link.source, slot, false) || cards[slot].card == AnonymousCard)
                return false;
            if (action.choice.differentCostAttribute && !DifferentAttribute(link.paidSlot, slot)) return false;
            if (action is EraAction { kind: GoblinEffect.Boost }) return RoyalMaterial(link.player,slot);
            if (action is EraAction { kind: GoblinEffect.Attach } && cards[slot].eraNoMaterial) return false;
            if (action is EraAction { kind: GoblinEffect.Capture or GoblinEffect.Train }) return GoblinChoice(link.player,slot);
            if (action is FusionAction { includeSource: true }) return AlbazGroup(link, slot);
            if (action is FusionAction && cards[link.source].card.archetype == Dogmarra)
                return DogmarraGroup(link, slot);
            if (cards[link.source].card.id == 57111661 && Zone(slot) == CardZone.ExtraDeck)
                return TbExtra(link.player, slot);
            if (cards[link.source].card.id == 94845588 && action is ZoneAction { fromExtra: true })
                return HallowedCandidate(link.player, link.source, slot);
            if (action is FusionAction f) return HasFusionGroup(link.player, slot, f.recycleGrave, f.synchro,
                f.banishMaterials, useDeck: f.useDeck, recycleFieldBanished: f.recycleFieldBanished);
            if (action is ElfnoteAction { kind: ElfnoteKind.Patron })
                return !deckToHandBlocked || SpecialCandidate(link.player, slot);
            if (action is ZoneAction { to: CardZone.BackRow } && !HasBackRowSpace(link.player)) return false;
            if (action is StrikerAction striker) return StrikerChoice(link, striker.kind, slot);
            if (link.ability.needsFreeExtra && action is ZoneAction && (cards[slot].card.type == "Token" ||
                cards[slot].card.id == Vidolium || cards[slot].banishOnLeave ||
                ExtraDestination(link.player, new[] { slot }) < 0)) return false;
            if (action is ZoneAction { to: CardZone.Deck } && link.ability.steps.Count > 1 &&
                link.ability.steps[1] is ElfnoteAction { kind: ElfnoteKind.Revive })
                return cards[slot].card.type != "Token" && !cards[slot].banishOnLeave &&
                    CanSpecial(link.player, cards[link.source].card, CardZone.Graveyard) &&
                    Placement(link.player, false, false, new[] { slot }) >= 0;
            if (action is LinkWithTargetAction) return LinkPairValid(link, slot);
            if (action is OverlayAction overlay) return OverlayChoiceAllowed(link, overlay.kind, slot);
            if (action is ZoneAction { summonAsSynchro: true })
                return CanStartShieldedSynchro(link.player, slot);
            if (deckToHandBlocked && action is ZoneAction { to: CardZone.Hand } && Zone(slot) == CardZone.Deck)
                return false;
            if (action is ZoneAction { temporaryPair: true } && (slot == link.source ||
                !StillHere(link.source, link.sourceVersion) || !CanSummonPair(link.player, link.source))) return false;
            if (action is ZoneAction { reason: MoveReason.Summon } moveSummon &&
                !(moveSummon.fromExtra && Zone(slot) == CardZone.ExtraDeck
                    ? CanSpecial(link.player, cards[slot].card, CardZone.ExtraDeck) &&
                      Placement(link.player, true, cards[slot].card.linkRating > 0) >= 0
                    : SpecialCandidate(link.player, slot))) return false;
            if (link.ability.pairedSummon && link.firstPick >= 0)
            {
                var tags = action.choice.filter.anyTag;
                foreach (var tag in tags)
                    if (cards[slot].card.tags.Contains(tag) && !cards[link.firstPick].card.tags.Contains(tag)) return true;
                return false;
            }
            return true;
        }

        // Calling ResolveTop closes the response window. False with PendingChoice means supply a decision.
        public bool PendingChoice { get; private set; }
        public bool MaySkip => PendingChoice && (PendingOpening || chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step].optional);
        public int ChoosingPlayer => PendingChoice ? PendingOpening ? Controller(openingVictim) : chain[chain.Count - 1].player : -1;

        private int openingVictim = -1, openingDecided, openingProtected;
        private int interruptedChoice;
        private bool? interruptedAccept;
        private bool probingOpening;
        internal bool PendingOpening => openingVictim >= 0;

        private bool OpeningReplaces(int slot)
        {
            if (!resolving || Zone(slot) != CardZone.Monster || !cards[slot].up) return false;
            int bit = 1 << Controller(slot);
            if ((openingProtected & bit) != 0 && cards[slot].card.recipe?.kind == MaterialKind.Fusion ||
                (castleProtected & bit) != 0 && EraMachine(slot)) return true;
            if (!probingOpening || PendingOpening || (openingDecided & bit) != 0) return false;
            for (int i = 0; i < Count; i++)
                if (DestructionChoice(slot, i)) { openingVictim = slot; break; }
            return false;
        }

        // Probe only the current operation on a fork. Earlier steps and paid costs
        // stay committed. One replacement covers simultaneous destruction.
        private bool PauseForOpening(DuelAction action, Link link, int slot, int choice, bool? accept)
        {
            if (!(action is ZoneAction { reason: MoveReason.Destroy } ||
                action is MachineAction { effect: MachineEffect.Discharge } ||
                action is NegateAction { destroy: true } ||
                action is RuleAction { kind: RuleKind.DestroyFieldSource } ||
                action is BrandedAction { kind: BrandedKind.Retribution } ||
                action is StrikerAction { kind: StrikerKind.DestroyOpponent })) return false;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if ((c.zone != CardZone.Graveyard || c.card.id != BrandedOpening) &&
                    (c.zone != CardZone.BackRow || c.card.id != 79893 || c.eraCounters == 0) ||
                    (openingDecided & (1 << c.player)) != 0) continue;
                var probe = Fork();
                probe.probingOpening = true;
                probe.groupChoice = groupChoice;
                probe.chain[probe.chain.Count - 1] = link;
                probe.HandCardConfirmed = null;
                action.Run(probe, link.player, slot, link.source);
                if (!probe.PendingOpening) return false;
                openingVictim = probe.openingVictim;
                interruptedChoice = choice;
                interruptedAccept = accept;
                return true;
            }
            return false;
        }

        // Inspect a legal choice, including a private deck search, without revealing unrelated copies.
        public int ChoiceId(int player, int slot)
        {
            if (!PendingChoice || player != ChoosingPlayer || !Has(slot)) return 0;
            if (PendingOpening) return DestructionChoice(openingVictim, slot) ? VisibleId(player, slot) : 0;
            var link = chain[chain.Count - 1];
            var step = link.ability.steps[link.step];
            if (step is RuleAction { kind: RuleKind.Poplar })
                return slot == link.target || slot == link.secondTarget ? VisibleId(player, slot) : 0;
            if (step is SilenceGroupAction) return CanSilence(slot) ? VisibleId(player, slot) : 0;
            if (step is RuleAction { kind: RuleKind.Verre }) return VerreSpell(player, slot) ? VisibleId(player, slot) : 0;
            if (!(step is CardAction card) || card.use != Use.Choose || !ChoiceAllowed(link, card, slot)) return 0;
            if (step is EraAction { kind: GoblinEffect.Boost } && Zone(slot)==CardZone.Deck) return 0;
            return step is DogmarraAction || step is MachineAction || step is TacticsAction { kind: Tactic.Appoint or Tactic.ReturnHand } ||
                Controller(slot) == player && Zone(slot) == CardZone.Deck ?
                cards[slot].card.id : VisibleId(player, slot);
        }
        public void CollectChoices(int player, List<int> result)
        {
            result.Clear();
            if (!PendingChoice || player != ChoosingPlayer) return;
            if (PendingOpening)
            {
                for (int j = 0; j < Count; j++) if (DestructionChoice(openingVictim, j)) result.Add(j);
                return;
            }
            var link = chain[chain.Count - 1];
            if (link.ability.steps[link.step] is SilenceGroupAction) CollectSilenceChoices(link.source, result);
            if (link.ability.steps[link.step] is RuleAction { kind: RuleKind.Poplar })
            {
                result.Add(link.target);
                result.Add(link.secondTarget);
            }
            if (link.ability.steps[link.step] is RuleAction { kind: RuleKind.Verre })
                for (int j = 0; j < Count; j++) if (VerreSpell(player, j)) result.Add(j);
            if (link.ability.steps[link.step] is CardAction action && action.use == Use.Choose)
                for (int i = 0; i < Count; i++)
                    if (ChoiceAllowed(link, action, i)) result.Add(i);
        }

        public bool ResolveTop(int choice = -1, bool? accept = null, IReadOnlyList<int> materials = null, int position = -1)
        {
            if (chain.Count == 0 && !PendingOpening || Finished) return false;
            if (PendingOpening)
            {
                int player = ChoosingPlayer;
                if (accept != false && CastleProtects(openingVictim, choice))
                {
                    MachineCounter(choice, -1);
                    castleProtected |= 1 << player;
                }
                else if (accept != false)
                {
                    if (chain.Count == 0 || !OpeningProtects(openingVictim, choice) ||
                        !Move(choice, CardZone.Banished, MoveReason.Banish)) return false;
                    used.Add((player, BrandedOpening, "protect", Limit.NameTurn));
                    openingProtected |= 1 << player;
                }
                openingDecided |= 1 << player;
                openingVictim = -1;
                if (chain.Count == 0)
                {
                    PendingChoice = false;
                    return AdvanceDamageStep();
                }
                choice = interruptedChoice;
                accept = interruptedAccept;
            }
            resolving = true;
            int i = chain.Count - 1;
            var link = chain[i];
            var steps = link.ability.steps;
            PendingChoice = false;
            if (link.activationNegated || link.effectNegated || link.ability.continuous && !StillHere(link.source, link.sourceVersion) ||
                (link.step == 0 && !link.ability.delayedSearch && StillHere(link.source, link.sourceVersion) &&
                (HasChange(link.source, Change.Silence) && !CrypterProtected(link) || ColumnMuted(link.source))))
                link.step = steps.Count;
            while (link.step < steps.Count && !Finished)
            {
                var action = steps[link.step];
                if (action.ifSuccess && !link.previous) { link.step++; continue; }
                moveBatch = stamp + 1;
                if (link.targets != null && ShaurusShuffle(link.source, link.ability))
                {
                    link.previous = ResolveShaurus(link);
                    link.step = steps.Count;
                    continue;
                }
                if (action is DogmarraAction dogmarra)
                {
                    if (!ResolveDogmarra(ref link, dogmarra, choice, accept))
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.step++;
                    choice = -1;
                    accept = null;
                    continue;
                }
                if (action is RuleAction { kind: RuleKind.Gwc } &&
                    (!Has(link.firstPick) || BaseAttack(link.firstPick) == 0 || !HasMalissLink(link.player)))
                { link.step++; continue; }
                if (action is RuleAction { kind: RuleKind.Poplar } && ForestColumns(link.player) == 1 &&
                    StillHere(link.target, link.targetVersion) && StillHere(link.secondTarget, link.secondVersion))
                {
                    if (choice != link.target && choice != link.secondTarget)
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.firstPick = choice;
                }
                if (action is StrikerAction { kind: StrikerKind.Pair })
                {
                    link.previous = ResolveStriker(StrikerKind.Pair, link.player, -1, link.source);
                    link.step++;
                    continue;
                }
                if (action is StrikerAction { kind: StrikerKind.Shark } &&
                    (!StillHere(link.target, link.targetVersion) || !SpecialCandidate(link.player, link.target)))
                { link.step++; continue; }
                if (action is StrikerAction { kind: StrikerKind.Anchor } &&
                    (!StillHere(link.target, link.targetVersion) || Controller(link.target) == link.player ||
                     Placement(link.player, false, false) < 0)) { link.step++; continue; }
                if (action is TacticsAction tactics)
                {
                    if (!ResolveTactics(ref link, tactics, choice, accept, materials))
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.step++;
                    choice = -1;
                    accept = null;
                    materials = null;
                    continue;
                }
                if (action is ElfnoteAction { kind: ElfnoteKind.Destination })
                {
                    bool summon = SpecialCandidate(link.player, link.firstPick);
                    if (summon && !deckToHandBlocked && !accept.HasValue)
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.previous = ResolvePatron(link, summon && (deckToHandBlocked || accept == true), position);
                    link.step++;
                    continue;
                }
                if (action.minGraveSpells.HasValue && SpellCount(link.player) < action.minGraveSpells.Value ||
                    action.maxGraveSpells.HasValue && SpellCount(link.player) > action.maxGraveSpells.Value)
                { link.step++; continue; }
                if (action is StrikerAction { kind: StrikerKind.Recycle })
                {
                    link.bounces = Recycle(ref link) / 3;
                    link.step++;
                    continue;
                }
                if (action is ExchangeAction exchange)
                {
                    if (!ExchangeStep(ref link, exchange, ref choice)) { chain[i]=link; PendingChoice=true; return false; }
                    link.step++;
                    continue;
                }
                if (action is RuleAction { kind: RuleKind.Verre })
                {
                    if (!VerreReady(link.player)) { link.step++; continue; }
                    if (!LegalVerre(link.player, materials)) { chain[i] = link; PendingChoice = true; return false; }
                    groupChoice = materials;
                }
                if (action is SilenceGroupAction)
                {
                    if (!StillHere(link.source, link.sourceVersion) || EquippedRating(link.source) <= 0)
                    { link.step++; continue; }
                    if (!LegalSilence(link.source, materials)) { chain[i]=link; PendingChoice=true; return false; }
                    groupChoice = materials;
                }
                if (action is RuleAction { kind: RuleKind.PairBoost } boost && !HasOtherBoost(link, boost))
                { link.step++; continue; }
                var card = action as CardAction;
                bool choosing = card != null && card.use == Use.Choose;
                if (choosing)
                {
                    bool any = false;
                    for (int k = 0; k < Count && !any; k++) any = ChoiceAllowed(link, card, k);
                    if (!any) { link.previous = false; link.step++; continue; }
                }
                bool skip = action.optional && accept == false;
                int slot = card == null ? -1 : ResolveSlot(link, card, choice);
                if (!skip && ((action.optional && !accept.HasValue && !choosing) || (choosing && slot < 0)))
                {
                    chain[i] = link;
                    PendingChoice = true;
                    return false;
                }
                if (action is ZoneAction { noDirectAttack: true }) BlockDirect(link.player);
                if (link.ability.pairedSummon && link.step == 0) { BeginSummonGroup(); link.grouped = true; }
                if (!skip && slot >= 0 && position >= 0 && cards[link.source].card.tags?.Contains("Elfnote") == true &&
                    action is ZoneAction { reason: MoveReason.Summon, temporaryPair: false, takeControl: false })
                {
                    link.previous = CallElfnote(link.player, slot, position, false);
                }
                else if (!skip && action is OverlayAction { kind: OverlayChoice.Photon } &&
                    SpecialCandidate(link.player, slot) && (accept == true || !StillHere(link.source, link.sourceVersion)))
                {
                    link.previous = Move(slot, CardZone.Monster, MoveReason.Summon);
                    if (link.previous) Shuffle(link.player);
                }
                else if (!skip && slot >= 0 && action is ElfnoteAction { kind: ElfnoteKind.Call or ElfnoteKind.Revive } elf)
                {
                    link.previous = CallElfnote(link.player, slot, position, elf.kind == ElfnoteKind.Revive);
                }
                else if (!skip && action is StrikerAction { kind: StrikerKind.Link })
                {
                    if (!SummonGroup(link.player, slot, materials, position: position))
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.previous = true;
                    materials = null;
                }
                else if (!skip && cards[link.source].card.id == 94845588 && action is ZoneAction { fromExtra: true })
                {
                    if (!Hallowed(link, slot, materials)) { chain[i] = link; PendingChoice = true; return false; }
                    link.previous = true;
                    materials = null;
                }
                else if (!skip && action is FusionAction fusion)
                {
                    if (!SummonGroup(link.player, slot, materials, fusion.recycleGrave, position,
                        fusion.banishMaterials, fusion.useDeck, fusion.recycleFieldBanished))
                    {
                        chain[i] = link;
                        PendingChoice = true;
                        return false;
                    }
                    if (fusion.shield) ShieldSynchro(slot);
                    if (cards[link.source].card.id == 39776 && cards[slot].card.attribute != CardAttribute.LIGHT)
                        DogmarraConvert(slot, link.source);
                    link.previous = true;
                    materials = null;
                }
                else if (!skip && (card == null || slot >= 0) &&
                    (slot < 0 || !ImmuneToActivation(slot, link.source)) &&
                    (!(action is EquipAction || action is ColumnAction) || StillHere(link.source, link.sourceVersion)) &&
                    (!(action is ModifyAction { duration: Duration.WhileSource }) ||
                        StillHere(link.source, link.sourceVersion)))
                {
                    if (PauseForOpening(action, link, slot, choice, accept))
                    { chain[i] = link; PendingChoice = true; return false; }
                    chain[i] = link;
                    link.previous = action.Run(this, link.player, slot, link.source);
                    castleProtected = openingProtected = openingDecided = 0;
                }
                else link.previous = false;
                if (link.ability.needsFreeExtra && action is ZoneAction && link.previous)
                    link.previous = Zone(slot) == CardZone.Graveyard;
                if (link.previous && link.ability.pairedSummon && link.step == 0) link.firstPick = slot;
                if (link.previous && action is ZoneAction { reason: MoveReason.Summon })
                {
                    if (cards[link.source].card.id == 20726052) link.firstPick = slot;
                    if (cards[link.source].card.id == 57111661)
                    {
                        var summoned = cards[slot];
                        summoned.tbLock = Turn;
                        cards[slot] = summoned;
                    }
                }
                if (link.previous && action is ElfnoteAction { kind: ElfnoteKind.Patron }) link.firstPick = slot;
                if (link.previous && action is BrandedAction { kind: BrandedKind.Retribution }) link.firstPick = slot;
                if (link.previous && action is ZoneAction zone && (zone.shuffle || zone.choice?.Includes(CardZone.Deck) == true))
                    Shuffle(link.player);
                groupChoice = null;
                if (choosing || action.optional) { choice = -1; accept = null; }
                if (action is StrikerAction { kind: StrikerKind.Bounce } && link.previous && --link.bounces > 0)
                    continue;
                if (action is MachineAction { effect: MachineEffect.Discharge } && --link.bounces > 0)
                    continue;
                link.step++;
            }
            if (link.grouped) EndSummonGroup();
            WatchSolved(i);
            if (link.ability.eraEvent != null && eraTriggerSink != null && !link.activationNegated && !link.effectNegated)
            {
                int targetSlot = link.target >= 0 ? link.target : link.firstPick >= 0 ? link.firstPick : link.eventCard;
                EmitEraTrigger(cards[link.source].card.id, link.ability.eraEvent, link.player, link.source,
                    targetSlot >= 0 ? new[] { targetSlot } : null);
            }
            chain.RemoveAt(i);
            if (link.ability.dispose) cleanup.Add(link);
            if (chain.Count == 0)
            {
                moveBatch++;
                foreach (var spent in cleanup)
                    if (StillHere(spent.source, spent.sourceVersion))
                        Move(spent.source, CardZone.Graveyard, MoveReason.Move);
                cleanup.Clear();
                used.RemoveWhere(key => key.Item4 == Limit.NameChain || key.Item4 == Limit.CopyChain);
                resolving = false;
                if (goblinBattleEnd == Turn && CurrentPhase == Phase.Battle && !attackLive)
                {
                    goblinBattleEnd = 0;
                    BeginPhase(Phase.Main);
                }
            }
            return true;
        }
    }
}
