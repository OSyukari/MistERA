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
            internal CardZone activatedFrom;
            internal int player, source, sourceVersion, target, targetVersion, eventCard, eventVersion;
            internal bool activationNegated, effectNegated, previous;
            internal int step;
            internal int secondTarget, secondVersion, exchangeRemaining, eventAmount, firstPick;
            internal int[] targets, versions;
            internal int[] shuffleChoices;
            internal int bounces, pageSecond, summonGroup;
            internal int triggeringAttack;
            internal int paidSlot;
            internal int eraHost, eraHostVersion;
            internal bool wasSet, grouped;
            internal int blockedTypes, paidCount;
            internal bool disciplePrompt, discipleChecked, expulsionPrompt, expulsionChecked;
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

        // Location, controller and exclusion of the source are known. A placeholder
        // cannot prove a property of the card, including a negative type test.
        private static bool UnrestrictedCard(CardQuery q) =>
            q != null && q.filter == null && q.alternativeFilter == null && !q.self &&
            !q.faceUp && !q.faceUpOnField && !q.center && !q.differentCostAttribute && !q.withSynchro &&
            !q.canBanish && !q.sameRaceAsFirst && !q.firstChoiceOnly && q.attackOrDefense == null &&
            q.exceptType == null && q.currentLevelLimit == null && q.minCurrentLevel == null &&
            !q.mainMonster && !q.differentFromGrave && !q.trapDestination && !q.summonedFromExtra &&
            !q.extraMonster && !q.includeRitual && q.maxAttack == null && q.minAttack == null &&
            !q.equipped && !q.attachedToSelf && !q.special && !q.faceDownOr && !q.revivable && !q.silenceable;

        internal bool AnyHandTarget(int player, int slot, CardQuery query) =>
            OpeningProjection && Has(slot) && cards[slot].card == AnonymousCard &&
            Controller(slot) == player && Zone(slot) == CardZone.Hand && UnrestrictedCard(query) &&
            query.Includes(CardZone.Hand);

        private bool Matches(CardQuery query, int player, int source, int slot, bool targeting)
        {
            if (!Has(slot) || query.excludeSelf && slot == source || query.self && slot != source) return false;
            if (dogmaPresent && targeting && DogmaProtected(source, slot)) return false;
            if (query.summonedFromExtra && !cards[slot].summonedFromExtra || query.extraMonster &&
                !DogmaExtra(slot) && !(query.includeRitual && cards[slot].card.type == "Ritual Monster")) return false;
            if (query.attackOrDefense.HasValue && query.attackOrDefense != cards[slot].card.atk &&
                query.attackOrDefense != cards[slot].card.def) return false;
            if (query.exceptType == cards[slot].card.type ||
                query.canBanish && !CanMove(slot, CardZone.Banished, MoveReason.Banish)) return false;
            if (!query.Includes(Zone(slot))) return false;
            if (query.filter?.eraGender != null && !CardFilter.MatchesEraGender(query.filter.eraGender, EraGender(slot))) return false;
            ref readonly var c = ref cards.Read(slot);
            if (query.trapDestination && ((c.zone == CardZone.Graveyard) != (c.player == player) ||
                !HasBackRowSpace(c.owner))) return false;
            if (query.mainMonster && (c.zone != CardZone.Monster || c.position >= 5) ||
                query.maxAttack.HasValue && (!c.up || Attack(slot) > query.maxAttack.Value) ||
                query.minAttack.HasValue && (!c.up || Attack(slot) < query.minAttack.Value) ||
                query.differentFromGrave && GraveContains(player, c.card.id)) return false;
            if (c.zone == CardZone.Banished && !c.up && query.filter != null) return false;
            if (c.card == AnonymousCard && (c.zone != CardZone.Hand || !UnrestrictedCard(query) ||
                targeting && !AnyHandTarget(player, slot, query)))
                return false;
            if (!SideMatches(query.side, player,
                    c.zone == CardZone.Attached && Has(c.parent) ? Controller(c.parent) : c.player) ||
                query.faceUpOnField && Field(c.zone) && !c.up ||
                query.center && (MonsterPosition(slot) != 2 || Level(slot) == 0) ||
                query.currentLevelLimit.HasValue && (Level(slot) == 0 || Level(slot) > query.currentLevelLimit) ||
                query.minCurrentLevel.HasValue && Level(slot) < query.minCurrentLevel ||
                query.withSynchro && !HasSynchro(player) ||
                query.faceUp && !c.up || query.equipped && !IsEquip(slot) ||
                query.attachedToSelf && c.parent != source || query.special && !c.special ||
                query.revivable && !SpecialCandidate(player, slot) || query.silenceable && !CanSilence(slot) ||
                targeting && (HasChange(slot, Change.PreventTarget) || !CanTarget(player, slot) ||
                    !PassesTargetShield(player, source, slot))) return false;
            if (query.faceDownOr && !c.up && Field(c.zone)) return true;
            // A monster being treated as an Equip Spell has no monster race
            // on the field. The face-down alternative above remains legal.
            if (c.zone == CardZone.BackRow && c.up && !string.IsNullOrEmpty(query.filter?.race))
                return false;
            // A private search may inspect the player's own deck. Never offer private opposing slots.
            if (player != c.player && VisibleId(player, slot) == 0 &&
                (!Field(c.zone) || query.filter != null)) return false;
            if (query.filter?.tag == MachineTag && (c.machine.converted || MachineEquipment(slot)))
                return (!query.filter.monster || c.zone == CardZone.Monster) && query.filter.MatchesReferences(c.card);
            if (query.filter == null) return true;
            if (c.zone == CardZone.BackRow && query.filter.tag == "ToonWorld") return IsToonWorld(slot);
            if (c.zone == CardZone.Monster && c.up && query.filter.tag == "Toon" && query.filter.monster)
                return IsToonMonster(slot);
            int name = CurrentNameId(slot);
            var inactive = name == c.card.id ? c.card.supportRules?.nameTags : null;
            bool tuner = IsTuner(slot);
            if (query.alternativeZone != CardZone.None)
                return (c.zone == query.alternativeZone ? query.alternativeFilter : query.filter)
                    ?.Matches(c.card, c.continuousSpell, tuner, name, inactive) == true;
            return query.filter.Matches(c.card, c.continuousSpell, tuner, name, inactive) ||
                query.alternativeFilter?.Matches(c.card, c.continuousSpell, tuner, name, inactive) == true;
        }

        private bool EventFor(DuelAbility a, int player, int source, out Occurrence found, int target = -1)
        {
            found = new Occurrence { slot = -1 };
            if (a.on == DuelEvent.None) return true;
            var window = chain.Count == 0 ? events : triggerWindow;
            if (a.on == DuelEvent.MonstersSentTogether) return DracotailSent(window, source, out found);
            for (int i = window.Count - 1; i >= 0; i--)
            {
                var e = window[i];
                if (cards[source].card.id == ToonGeminiElf && a.id == "handRip" && !GeminiDamage(player, ref e))
                    continue;
                if (target >= 0 && (e.slot != target || !StillHere(target, e.revision))) continue;
                if (cards[source].card.id == 39650 && a.id == "Reinforce" && !Field(e.from)) continue;
                if (cards[source].card.id == 39650 && a.id == "Regroup" && e.to != CardZone.Graveyard) continue;
                if (cards[source].card.id == 44482554 && a.id == "revive" && !PanPresent(source, e, window)) continue;
                if (a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Declare } declaration &&
                    (!StillHere(e.slot, e.revision) || !PointsAt(source, e.slot) ||
                    !cards[e.slot].up || Level(e.slot) == 0 || Level(e.slot) == declaration.level)) continue;
                if (a.eventExceptType != null && Has(e.slot) && cards[e.slot].card.type == a.eventExceptType) continue;
                if (a.destroyedBy != 0 && a.destroyedBy != e.effectId) continue;
                if (a.destroyedOther && (e.slot == source || !Field(e.from) || !e.battle && e.effectPlayer != 1 - player))
                    continue;
                if (a.synchroMaterial && !e.synchroMaterial) continue;
                if (a.fusionMaterial && !e.fusionMaterial) continue;
                if (a.eventByEffect && e.effectId == 0 || a.fromHandOrField && e.from != CardZone.Hand && !Field(e.from))
                    continue;
                if (a.destroyedBattleOpponent)
                {
                    if (!BattleParticipant(source) || e.slot != (source == attacking ? defending : attacking)) continue;
                    var defeated = cards[e.slot].card;
                    e.amount = Math.Max(defeated.atk, defeated.def);
                    if (e.amount <= 0) continue;
                }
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
                if (!MatchesSourceTrigger(source, e, player)) continue;
                if (a.eventMonsterEffect && (e.effectId <= 0 ||
                    !catalog.GetDefinition(e.effectId).type.Contains("Monster"))) continue;
                if (a.steps[0] is MachineAction && !MachineEvent(source, a, e)) continue;
                if (dogmaPresent && !DogmaEvent(source, a, e, window)) continue;
                if (a.eventFilter != null && !(!a.eventCardOnly && (e.kind == DuelEvent.Attack ||
                    e.kind == DuelEvent.BattleDamage || e.kind == DuelEvent.Battled) ?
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

        private bool Available(int player, int source, int index, out DuelAbility a, out Occurrence trigger,
            bool capacity = false)
        {
            a = null;
            trigger = default;
            if (resolving || PendingOpening || Finished || !Has(source) ||
                (uint)index >= (uint)cards[source].card.abilities.Count) return false;
            ref readonly var c = ref cards.Read(source);
            a = c.card.abilities[index];
            if (c.zone == CardZone.None || !a.delayedSearch && a.from != c.zone && a.alternateFrom != c.zone)
                return false;
            if (hasEra && !MachineAvailable(player, source, a)) return false;
            if (c.card.archetype == Dogmarra && !DogmarraAvailable(player, source, a)) return false;
            if (hasEra && !EraBrandedAvailable(player, source, a)) return false;
            if (dogmaPresent && !DogmaAvailable(player, source, a)) return false;
            if (c.card.archetype == GoblinTag && !EraAvailable(player, source, a)) return false;
            if (a.delayedSearch ? c.searchTurn != Turn || c.searchPlayer != player :
                c.player != player || c.tbLock == Turn || c.continuousSpell && !(c.seedSack && a.from == CardZone.BackRow)) return false;
            if (!ZoneEffectAvailable(player, source, a) || !BrandedAvailable(player, source, a) ||
                !WitchAvailable(a, player, source) || !ForestAvailable(player, source, a)) return false;
            if (CurrentDamageStep != DamageStep.None && !DamageTimingAllows(source, a)) return false;
            if (c.zone == CardZone.Monster && !c.up && !a.delayedSearch) return false;
            if (c.card.id == ToonSoldier && a.id == "banish" && attackers.Contains((source, c.revision)))
                return false;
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
            if (c.card.id == KingdomId && !CanBanishToonTop(player, 3)) return false;
            if (c.card.id == ToonPageFlip && !PageFlipReady(player, ((CardAction)a.steps[0]).choice, source)) return false;
            if (a.banishDeckCost > 0 && !CanBanishForDraw(player, a.banishDeckCost, ((DrawAction)a.steps[0]).count))
                return false;
            if ((a.ownTurn && ActivePlayer != player) ||
                (a.phase != Phase.Any && a.phase != CurrentPhase) || ActivationLifeCost(player, a) > life[player] ||
                (a.limit != Limit.None && used.Contains(Key(source, player, a)))) return false;
            if ((ActivePlayer != player || CurrentPhase != Phase.Main || chain.Count != 0) &&
                (a.timing == Timing.Main || a.fastRequires != null && !Exists(a.fastRequires, player, source)))
                return false;
            if (a.timing == Timing.Trigger && chain.Count != 0 && chain[chain.Count-1].ability.timing != Timing.Trigger) return false;
            if (!capacity && a.timing == Timing.Response && chain.Count == 0) return false;
            if (a.extraKindThisTurn != MaterialKind.None &&
                ((extraKindsUsed >> (8 * player)) & 255 & ~(1 << (int)a.extraKindThisTurn)) != 0) return false;
            if (a.oncePerNameChain && used.Contains((player, c.card.id, a.id, Limit.NameChain))) return false;
            if (!TacticsAvailable(a, player, source) || !Meets(player, source, a, capacity)) return false;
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
            if (a.requires != null && !(capacity && a.requires.side == Side.Opponent))
            {
                int needed = a.minimum;
                for (int i = 0; i < Count && needed > 0; i++)
                    if (Matches(a.requires, player, source, i, false)) needed--;
                if (needed > 0) return false;
            }
            // A future opponent event is conditional. Own triggers still need a real event.
            return capacity && a.eventSide == Side.Opponent && !a.eventSelf ||
                EventFor(a, player, source, out trigger);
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
            if (cost < 0 && !a.selfTribute && (cards[source].up || !Field(Zone(source)))) return this;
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
            if (a.delayedSearch)
            {
                if (a.steps[0] is BrandedAction { kind: BrandedKind.SummonFromExtraByTurnOrder })
                {
                    var delayed = cards[source];
                    delayed.searchTurn = 0;
                    cards[source] = delayed;
                }
                return;
            }
            int payment = ActivationLifeCost(player, a);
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
                if (a.payTo == CardZone.Graveyard) BrandedPaid(source, cost);
                if (searched || Zone(cost) == CardZone.Deck) Shuffle(player);
            }
            Adjust(player, -payment);
        }

        private bool TargetAllowed(DuelAbility a, int player, int source, int target, int cost, int paidCount = 1)
        {
            if (dogmaPresent && !DogmaTarget(player, source, target, a)) return false;
            if (a.target == null ? target != -1 : !Matches(a.target, player, source, target, true)) return false;
            if (a.targetEventCard && !EventFor(a, player, source, out _, target)) return false;
            if (a.steps[0] is BrandedAction { kind: BrandedKind.DestroyAtLeastTargetAttack } && !JudgmentHits(player, Attack(target), false)) return false;
            if (a.payAs == MoveReason.Tribute && a.steps[0] is ZoneAction { use: Use.Source, reason: MoveReason.Summon } &&
                (!CanSpecial(player, cards[source].card, Zone(source)) ||
                    BrandedSpaces(player) == 0 && (Zone(cost) != CardZone.Monster || MonsterPosition(cost) >= 5))) return false;
            if ((handMonsterLockMask & (1 << player)) != 0 && Zone(source) == CardZone.Hand && cards[source].card.type.Contains("Monster")) return false;
            if (a.steps.Count > 0 && a.steps[0] is GenericEraAction gAction && !CanActivateGenericEra(gAction.effect, player, source)) return false;
            if (a.steps[0] is MachineAction { effect: MachineEffect.Trap } && EraGender(target) == null) return false;
            if (a.steps[0] is RuleAction { kind: RuleKind.GrantTuner } && IsTuner(target)) return false;
            if (a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Chorozo } &&
                (!attackLive || target != attacking || !StillHere(attacking, attackRevision))) return false;
            if (a.target?.differentCostAttribute == true && !DifferentAttribute(cost, target) ||
                a.steps[0] is ElfnoteAction { kind: ElfnoteKind.Call } && !SpecialCandidate(player, source)) return false;
            if (a.target != null && a.steps[0] is ZoneAction { use: Use.Source, requireArrival: true } send &&
                !CanMove(source, send.to, send.reason)) return false;
            if (a.target != null && a.steps[0] is ZoneAction { use: Use.Source, to: CardZone.ExtraDeck or CardZone.Graveyard } &&
                a.steps.Count > 1 && a.steps[1] is ZoneAction { use: Use.Target, reason: MoveReason.Summon } &&
                !CanReviveAfterReturn(player, source, target)) return false;
            if (a.target != null && a.steps[0] is ZoneAction { use: Use.Target, reason: MoveReason.Summon } summon &&
                !SpecialCandidate(player, target) && !(summon.banishInstead && CanMove(target, CardZone.Banished, MoveReason.Banish)))
                return false;
            if (a.target != null && a.steps[0] is ZoneAction { use: Use.Target, reason: MoveReason.Set, to: CardZone.BackRow } &&
                !HasBackRowSpace(player)) return false;
            // Resolution will choose between the pair. Neither target is final until both pass the pair predicate.
            if (a.secondTarget != null && a.steps[0] is DogmaAction { kind: DogmaKind.RecoverAndBottomDeck or DogmaKind.ShareAttack })
                return true;
            if (a.steps[0] is CardAction first && first.use == Use.Choose && !first.optional && !(first is ExchangeAction))
            {
                if (cards[source].card.id == ToonGeminiElf && a.id == "handRip")
                    return GeminiHand(player, discard: false);
                var link = new Link { player = player, source = source, ability = a, firstPick = -1, paidSlot = cost, paidCount = paidCount,
                    sourceVersion = cards[source].revision, target = target, targetVersion = target < 0 ? -1 : cards[target].revision };
                for (int k = 0; k < Count; k++) if (ChoiceAllowed(link, first, k)) return true;
                return false;
            }
            return true;
        }

        public void CollectActivations(int player, List<Activation> result) =>
            CollectOffers(player, result, 0, Count);

        // Removal probes ask about a single source. Enumerating every other
        // activation would also simulate their costs and targets needlessly.
        internal void CollectOffers(int player, List<Activation> result, int start, int end,
            bool mandatoryOnly = false)
        {
            result.Clear();
            for (int s = start; s < end; s++)
            {
                ref readonly var card = ref cards.Read(s);
                if (card.player != player && (card.searchTurn != Turn || card.searchPlayer != player)) continue;
                var abilities = card.card.abilities;
                for (int k = 0; k < abilities.Count; k++)
                {
                    if (mandatoryOnly && !abilities[k].mandatory) continue;
                    if (!Available(player, s, k, out var a, out _)) continue;
                    if (ShaurusShuffle(s, a)) { CollectShaurus(player, s, k, a, result); continue; }
                    if (a.steps[0] is DogmaAction { kind: DogmaKind.SummonAndBanishTargets }) { CollectBanishTargetGroups(player, s, k, result); continue; }
                    if (a.inherent && card.card.id is ToonSoldier or BlueEyesToon)
                    { CollectToonTributes(player, s, k, a, result); continue; }
                    if (MachineGroupCost(s, a)) { CollectMachineCosts(player, s, k, a, result); continue; }
                    if (a.steps[0] is BrandedAction { kind: BrandedKind.TokensPerCost } || card.card.id == TriKitt && a.id == "summon")
                    { CollectBanishGroups(player, s, k, a, result); continue; }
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
                                    paid.PairLevels(s, t, u) && paid.DogmaPair(a, t, u) && paid.ExpulsionPair(a, player, cost, t, u))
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
            if (a.steps[0] is DogmaAction { kind: DogmaKind.SummonAndBanishTargets })
            {
                if (!ValidateBanishTargets(player, source, (DogmaAction)a.steps[0], targets, out selected, out versions)) return false;
                targets = null;
            }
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
            if (a.inherent && cards[source].card.id is ToonSoldier or BlueEyesToon)
            {
                if (costs == null && cost >= 0) costs = new[] { cost };
                else if (cost != -1) return false;
                if (!ToonTributes(player, source, a, costs)) return false;
                cost = ToonFirstTribute(costs);
            }
            else if (MachineGroupCost(source, a))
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
            else if (costs != null && (a.steps[0] is BrandedAction { kind: BrandedKind.TokensPerCost } ||
                cards[source].card.id == TriKitt && a.id == "summon"))
            {
                if (cost != -1 || !ValidBanishGroup(player, source, a, costs)) return false;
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
            if (!paid.TargetAllowed(a, player, source, target, cost, costs?.Count ?? 1) ||
                (a.secondTarget == null ? secondTarget != -1 : secondTarget == target ||
                    !paid.Matches(a.secondTarget, player, source, secondTarget, true) ||
                    !paid.PairLevels(source, target, secondTarget) || !paid.DogmaPair(a, target, secondTarget) ||
                    !paid.ExpulsionPair(a, player, cost, target, secondTarget))) return false;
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
            if (a.oncePerNameChain) used.Add((player, cards[source].card.id, a.id, Limit.NameChain));
            var c = cards[source];
            int triggeringAttack = c.zone == CardZone.Monster ? Attack(source) : -1;
            WatchPaid(player, a);
            TacticsPaid(player, source, a);
            int eraHost = c.card.id == 39652 ? EquippedTo(source) : -1;
            if (c.card.id == 99651 && a.play) { c.hostageTurn = Turn; cards[source] = c; }
            moveBatch++;
            Pay(a, player, source, cost);
            if (a.extraKindThisTurn != MaterialKind.None)
                foreach (var step in a.steps)
                    if (step is RuleAction { kind: RuleKind.Restrict, extraOnly: true } restriction)
                        restrictions.Add((player, source, cards[source].revision, restriction));
            if (c.card.id == 39901 && a.id == "Discharge") MachineCounter(source, -c.eraCounters);
            if (costs != null && a.inherent && c.card.id is ToonSoldier or BlueEyesToon)
            {
                for (int k = 0; k < costs.Count; k++)
                    if (costs[k] != cost) Move(costs[k], CardZone.Graveyard, MoveReason.Tribute);
            }
            else if (costs != null)
                for (int k = 1; k < costs.Count; k++)
                    if (c.card.id == 23151193 || c.card.id == 79892 || c.card.id == TriKitt || a.steps[0] is BrandedAction { kind: BrandedKind.TokensPerCost })
                        Move(costs[k], CardZone.Banished, MoveReason.Banish);
                    else Move(costs[k], CardZone.Graveyard, MoveReason.Move);
            if (a.inherent)
            {
                if (!Move(source, CardZone.Monster, MoveReason.Summon, position: a.toCenter ? 2 : -1)) return false;
                if (ToonProcedure(c.card.id))
                {
                    var summoned = cards[source];
                    summoned.proper = true;
                    cards[source] = summoned;
                }
                return true;
            }
            if (dogmaPresent && CurrentDamageStep == DamageStep.None && ActivationWatcher(1 - player))
                events.Add(new Occurrence { kind = DuelEvent.EffectActivated, slot = source, player = player,
                    revision = cards[source].revision, stamp = ++stamp });
            chain.Add(new Link { ability = a, player = player, source = source, activatedFrom = c.zone,
                eraHost = eraHost, eraHostVersion = eraHost < 0 ? 0 : cards[eraHost].revision,
                bounces = c.card.id == 39901 ? c.eraCounters : 0,
                paidSlot = cost, triggeringAttack = triggeringAttack,
                wasSet = !c.up && c.zone == CardZone.BackRow, eventAmount = trigger.amount, firstPick = -1,
                targets = selected, versions = versions,
                blockedTypes = blocked, paidCount = costs?.Count ?? 1,
                sourceVersion = a.play ? cards[source].revision : c.revision,
                secondTarget = secondTarget, secondVersion = secondTarget < 0 ? -1 : cards[secondTarget].revision,
                target = target, targetVersion = target < 0 ? -1 : cards[target].revision,
                summonGroup = trigger.summonGroup,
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
            if (activation && link.ability.extraKindThisTurn != MaterialKind.None)
                for (int k = restrictions.Count - 1; k >= 0; k--)
                    if (restrictions[k].source == link.source && restrictions[k].revision == link.sourceVersion &&
                        link.ability.steps.Contains(restrictions[k].rule)) restrictions.RemoveAt(k);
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
            if (action is BrandedAction { kind: BrandedKind.Zero or BrandedKind.DestroyAtLeastTargetAttack or BrandedKind.TokensPerCost or BrandedKind.ReturnPairAndSchedule }) return link.source;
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

        internal bool AnyHandChoice(int slot) => PendingChoice && !PendingOpening &&
            PendingAction is ZoneAction action && AnyHandTarget(ChoosingPlayer, slot, action.choice);

        internal bool AnyDiscard(int slot) => AnyHandChoice(slot) &&
            PendingAction is ZoneAction { reason: MoveReason.Discard };

        private bool ChoiceAllowed(Link link, CardAction action, int slot)
        {
            if (action is MachineAction machine) return MachineChoice(link, machine, slot);
            if (action is DogmaAction dogma) return DogmaChoice(link, dogma, slot);
            if (action.requiresField != null && !Exists(action.requiresField, link.player, link.source)) return false;
            if (action is DogmarraAction dogmarra) return DogmarraChoice(link, dogmarra, slot);
            if (action is EraBrandedAction eraBranded) return EraBrandedChoice(link, eraBranded, slot);
            if (action is TacticsAction tactics) return TacticsChoice(link, tactics, slot);
            if (action is ZoneEffectAction support) return ZoneEffectChoice(link, support, slot);
            if (action is BrandedAction branded) return BrandedChoice(link, branded.kind, slot);
            if (!Matches(action.choice, link.player, link.source, slot, false) ||
                cards[slot].card == AnonymousCard && !(action is ZoneAction &&
                    AnyHandTarget(link.player, slot, action.choice)))
                return false;
            if (cards[link.source].card.id == ToonPageFlip &&
                (link.bounces >= 1 && CurrentNameId(slot) == CurrentNameId(link.firstPick) ||
                 link.bounces >= 2 && CurrentNameId(slot) == CurrentNameId(link.pageSecond))) return false;
            if (action.choice.firstChoiceOnly && slot != link.firstPick ||
                action.choice.sameRaceAsFirst && (!Has(link.firstPick) || cards[slot].card.race != cards[link.firstPick].card.race)) return false;
            if (action is RevealAction && link.step + 1 < link.ability.steps.Count &&
                link.ability.steps[link.step + 1] is CardAction { choice: { sameRaceAsFirst: true } } next)
            {
                link.firstPick = slot;
                link.step++;
                for (int i = 0; i < Count; i++) if (ChoiceAllowed(link, next, i)) return true;
                return false;
            }
            if (action.choice.differentCostAttribute && !DifferentAttribute(link.paidSlot, slot)) return false;
            if (action is EraAction { kind: GoblinEffect.Boost }) return RoyalMaterial(link.player,slot);
            if (action is EraAction { kind: GoblinEffect.Attach } && cards[slot].eraNoMaterial) return false;
            if (action is EraAction { kind: GoblinEffect.Capture or GoblinEffect.Train }) return GoblinChoice(link.player,slot);
            if (action is FusionAction { includeSource: true }) return AlbazGroup(link, slot);
            if (action is FusionAction && cards[link.source].card.archetype == Dogmarra)
                return DogmarraGroup(link, slot);
            if (action is FusionAction && cards[link.source].card.id == EraEcclesia && link.ability.id == "equipFusion")
                return EraBrandedFusionGroup(link, slot);
            if (cards[link.source].card.id == 57111661 && Zone(slot) == CardZone.ExtraDeck)
                return TbExtra(link.player, slot);
            if (cards[link.source].card.id == TriKitt && link.ability.id == "summon" &&
                (cards[slot].card.supportRules?.requireProcedure == true ||
                 link.paidCount > 0 && cards[slot].card.linkRating != link.paidCount)) return false;
            if (cards[link.source].card.id == 94845588 && action is ZoneAction { fromExtra: true })
                return HallowedCandidate(link.player, link.source, slot);
            if (action is FusionAction f) return HasFusionGroup(link.player, slot, f.recycleGrave, f.synchro,
                f.banishMaterials, useDeck: f.useDeck, recycleFieldBanished: f.recycleFieldBanished, effect: f);
            if (action is ElfnoteAction { kind: ElfnoteKind.Patron })
                return !deckToHandBlocked || SpecialCandidate(link.player, slot);
            if (action is ZoneAction { to: CardZone.BackRow } && !CanPlaceSpellTrap(link.player, slot)) return false;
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
        public bool MaySkip => PendingChoice && (PendingOpening || PendingDisciple || PendingExpulsion ||
            chain[chain.Count - 1].shuffleChoices != null ||
            chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step].optional);
        public int ChoosingPlayer => PendingChoice ? PendingOpening ? Controller(openingVictim) : BrandedChooser(chain[chain.Count - 1]) : -1;

        private int openingVictim = -1, openingDecided, openingProtected;
        private int interruptedChoice;
        private bool? interruptedAccept;
        private bool probingOpening;
        internal bool PendingOpening => openingVictim >= 0;

        private bool OpeningReplaces(int slot)
        {
            if (!resolving || !Field(Zone(slot))) return false;
            int bit = 1 << Controller(slot);
            if ((substituteProtected & bit) != 0) return true;
            if (slot == bookmarkProtected || (kingdomProtected & bit) != 0 && IsToonMonster(slot)) return true;
            if ((openingProtected & bit) != 0 && cards[slot].card.recipe?.kind == MaterialKind.Fusion ||
                (castleProtected & bit) != 0 && EraMachine(slot)) return true;
            if (!probingOpening || (openingDecided & bit) != 0) return false;
            if (PendingOpening)
            {
                if (kingdomPayment > 0 && Controller(slot) == kingdomProbePlayer && IsToonMonster(slot))
                    kingdomPayment++;
                return false;
            }
            for (int i = 0; i < Count; i++)
                if (DestructionChoice(slot, i))
                {
                    openingVictim = slot;
                    if (IsToonMonster(slot))
                    {
                        kingdomProbePlayer = Controller(slot);
                        kingdomPayment = 1;
                    }
                    break;
                }
            return false;
        }

        // Probe only the current operation on a fork. Earlier steps and paid costs
        // stay committed. One replacement covers simultaneous destruction.
        private bool PauseForOpening(DuelAction action, Link link, int slot, int choice, bool? accept)
        {
            if (!(action is ZoneAction { reason: MoveReason.Destroy } ||
                action is DogmaAction { kind: DogmaKind.DestroyAttackersAndBurn or DogmaKind.DestroyBattleOpponent } ||
                action is GenericEraAction { effect: GenericEraEffect.SubmissiveHoneyPot or
                    GenericEraEffect.SensoryDeprivationTick or GenericEraEffect.LabrynthHoleDrain } ||
                action is ZoneEffectAction { kind: ZoneEffectKind.ClearColumn or ZoneEffectKind.Destroy } ||
                action is MachineAction { effect: MachineEffect.Discharge } ||
                action is NegateAction { destroy: true } ||
                action is RuleAction { kind: RuleKind.DestroyFieldSource } ||
                action is BrandedAction { kind: BrandedKind.Retribution or BrandedKind.DestroyAtLeastTargetAttack or BrandedKind.DestroyZeroBattleOpponent } ||
                action is StrikerAction { kind: StrikerKind.DestroyOpponent })) return false;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if ((c.zone != CardZone.Graveyard || c.card.id != BrandedOpening && c.card.id != BookmarkId) &&
                    (c.zone != CardZone.BackRow || c.card.id != KingdomId || !c.up) &&
                    (c.zone != CardZone.BackRow || c.card.supportRules?.replaceDestruction == null) &&
                    (c.zone != CardZone.BackRow || c.card.id != 79893 || c.eraCounters == 0) ||
                    (openingDecided & (1 << c.player)) != 0) continue;
                var probe = Fork();
                probe.probingOpening = true;
                probe.kingdomPayment = 0;
                probe.groupChoice = groupChoice;
                probe.chain[probe.chain.Count - 1] = link;
                probe.HandCardConfirmed = null;
                if (action is DogmaAction dogma) probe.ResolveDogma(ref link, dogma, choice, accept);
                else action.Run(probe, link.player, slot, link.source);
                if (!probe.PendingOpening) return false;
                kingdomPayment = probe.kingdomPayment;
                if (kingdomPayment > 1)
                {
                    bool available = false;
                    for (int j = 0; j < Count; j++)
                        if (DestructionChoice(probe.openingVictim, j)) { available = true; break; }
                    if (!available) { kingdomPayment = 0; return false; }
                }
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
            if (PendingDisciple || PendingExpulsion) return 0;
            if (PendingOpening) return DestructionChoice(openingVictim, slot) ? cards[slot].card.id : 0;
            var link = chain[chain.Count - 1];
            var step = link.ability.steps[link.step];
            if (step is RuleAction { kind: RuleKind.Poplar })
                return slot == link.target || slot == link.secondTarget ? VisibleId(player, slot) : 0;
            if (step is SilenceGroupAction) return CanSilence(slot) ? VisibleId(player, slot) : 0;
            if (step is RuleAction { kind: RuleKind.Verre }) return VerreSpell(player, slot) ? VisibleId(player, slot) : 0;
            if (!(step is CardAction card) || card.use != Use.Choose || !ChoiceAllowed(link, card, slot)) return 0;
            if (step is EraAction { kind: GoblinEffect.Boost } && Zone(slot)==CardZone.Deck) return 0;
            return step is DogmaAction || step is DogmarraAction || step is EraBrandedAction || step is MachineAction || step is TacticsAction { kind: Tactic.Appoint or Tactic.ReturnHand } ||
                Controller(slot) == player && Zone(slot) == CardZone.Deck ?
                cards[slot].card.id : VisibleId(player, slot);
        }
        public void CollectChoices(int player, List<int> result)
        {
            result.Clear();
            if (!PendingChoice || player != ChoosingPlayer) return;
            if (PendingDisciple || PendingExpulsion) return;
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
                int substitute = SubstituteSource(openingVictim, choice);
                if (accept != false && ToonReplacement(openingVictim, choice))
                {
                    if (!PayToonReplacement(openingVictim, choice)) return false;
                }
                else if (accept != false && substitute >= 0)
                {
                    if (!Move(choice, CardZone.Graveyard, MoveReason.Move)) return false;
                    used.Add((player, substitute, "replaceDestruction", Limit.CopyTurn));
                    substituteProtected |= 1 << player;
                }
                else if (accept != false && CastleProtects(openingVictim, choice))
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
                kingdomPayment = 0;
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
            if (link.disciplePrompt || DiscipleApplies(link))
            {
                if (!link.disciplePrompt || !accept.HasValue)
                {
                    link.disciplePrompt = true;
                    chain[i] = link;
                    PendingChoice = true;
                    return false;
                }
                if (accept.Value)
                {
                    used.Add((1 - link.player, 0, "zeroStatNegate", Limit.NameTurn));
                    link.effectNegated = true;
                }
                link.disciplePrompt = false;
                link.discipleChecked = true;
                chain[i] = link;
                accept = null;
                choice = -1;
            }
            if (link.step == 0 && allFutanariDuel && !link.activationNegated && !link.effectNegated &&
                Has(link.source) && Zone(link.source) == CardZone.Monster && IsEraFutanari(link.source) &&
                NextEraRandom(2) == 0)
                link.effectNegated = true;
            if (link.activationNegated || link.effectNegated || link.ability.continuous && !StillHere(link.source, link.sourceVersion) ||
                (link.step == 0 && !link.ability.delayedSearch && StillHere(link.source, link.sourceVersion) &&
                (HasChange(link.source, Change.Silence) && !CrypterProtected(link) || ColumnMuted(link.source))))
                link.step = steps.Count;
            if (link.step == 0 && link.ability.id == "summon" && cards[link.source].card.id is TriKitt or TriFerrijit)
                triLinkLock |= 1 << link.player;
            while (link.step < steps.Count && !Finished)
            {
                var action = steps[link.step];
                if (cards[link.source].card.id == ToonBriefcase)
                {
                    link.previous = ReturnSummonedGroup(link);
                    link.step++;
                    continue;
                }
                if (cards[link.source].card.id == KingdomId)
                {
                    link.previous = BanishToonTop(link.player, 3);
                    link.step++;
                    continue;
                }
                if (cards[link.source].card.id == ToonPageFlip)
                {
                    if (!ResolvePageFlip(ref link, (CardAction)action, choice))
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.step++;
                    continue;
                }
                // A preceding step may have resolved without a prompt. Material checks
                // read the active link while searching and committing the same summon.
                if (action is FusionAction) chain[i] = link;
                if (action.ifSuccess && !link.previous ||
                    action.activatedFrom != CardZone.None && action.activatedFrom != link.activatedFrom)
                { link.step++; continue; }
                if (link.ability.extraKindThisTurn != MaterialKind.None && action is RuleAction { kind: RuleKind.Restrict, extraOnly: true })
                { link.step++; continue; }
                if (action is BrandedAction { kind: BrandedKind.SplitOrDefend } && !link.expulsionChecked &&
                    ExpulsionValid(link) && ExpulsionBoth(link.ability, link.player, link.paidSlot, link.target, link.secondTarget))
                {
                    bool must = Placement(1 - link.player, false, false) < 0;
                    if (!must && !accept.HasValue)
                    {
                        link.expulsionPrompt = true;
                        chain[i] = link;
                        PendingChoice = true;
                        return false;
                    }
                    link.expulsionPrompt = false;
                    link.expulsionChecked = true;
                    if (must || accept == true)
                    {
                        link.previous = ExpulsionDefense(link);
                        link.step++;
                        continue;
                    }
                    accept = null;
                }
                if (action.requiresField != null && !Exists(action.requiresField, link.player, link.source))
                { link.step++; continue; }
                moveBatch = stamp + 1;
                if (action is ZoneEffectAction { kind: ZoneEffectKind.Shuffle } shuffle)
                {
                    if (!ResolveShuffle(ref link, shuffle, choice, accept))
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.step++;
                    choice = -1;
                    accept = null;
                    continue;
                }
                if (link.targets != null && ShaurusShuffle(link.source, link.ability))
                {
                    link.previous = ResolveShaurus(link);
                    link.step = steps.Count;
                    continue;
                }
                if (action is DogmaAction dogma)
                {
                    if (PauseForOpening(action, link, -1, choice, accept) ||
                        !ResolveDogma(ref link, dogma, choice, accept))
                    { chain[i] = link; PendingChoice = true; return false; }
                    substituteProtected = castleProtected = openingProtected = openingDecided = 0;
                    ClearToonProtection();
                    link.step++;
                    choice = -1;
                    accept = null;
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
                if (action is EraBrandedAction eraBranded)
                {
                    if (!ResolveEraBranded(ref link, eraBranded, choice, accept))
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
                if (action is ElfnoteAction { kind: ElfnoteKind.Destination } ||
                    action is BrandedAction { kind: BrandedKind.SummonDefenseOrAdd or BrandedKind.SummonOrAdd })
                {
                    bool summon = SpecialCandidate(link.player, link.firstPick);
                    if (summon && !deckToHandBlocked && !accept.HasValue)
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.previous = ResolvePatron(link, summon && (deckToHandBlocked || accept == true), position);
                    if (link.previous && action is BrandedAction { kind: BrandedKind.SummonDefenseOrAdd } &&
                        Zone(link.firstPick) == CardZone.Monster)
                    {
                        var summoned = cards[link.firstPick];
                        summoned.defending = true;
                        cards[link.firstPick] = summoned;
                    }
                    accept = null;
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
                if (cards[link.source].card.id == ToonGeminiElf && link.ability.id == "handRip")
                {
                    link.previous = GeminiHand(link.player, discard: true);
                    link.step++;
                    continue;
                }
                bool choosing = card != null && card.use == Use.Choose;
                if (choosing)
                {
                    bool any = false;
                    for (int k = 0; k < Count && !any; k++) any = ChoiceAllowed(link, card, k);
                    if (!any) { link.previous = false; link.step++; continue; }
                }
                bool skip = action.optional && accept == false;
                int slot = card == null ? -1 : ResolveSlot(link, card, choice);
                if (action is ZoneAction { banishInstead: true })
                {
                    bool summon = slot >= 0 && SpecialCandidate(link.player, slot);
                    bool banish = slot >= 0 && CanMove(slot, CardZone.Banished, MoveReason.Banish);
                    if (summon && banish && !accept.HasValue)
                    { chain[i] = link; PendingChoice = true; return false; }
                    link.previous = summon && (!banish || accept == true) ?
                        Move(slot, CardZone.Monster, MoveReason.Summon, link.player) :
                        banish && Move(slot, CardZone.Banished, MoveReason.Banish);
                    link.step++;
                    accept = null;
                    continue;
                }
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
                    substituteProtected = castleProtected = openingProtected = openingDecided = 0;
                    ClearToonProtection();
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
                if (link.previous && action is RevealAction) link.firstPick = slot;
                if (link.previous && action is ElfnoteAction { kind: ElfnoteKind.Patron }) link.firstPick = slot;
                if (link.previous && action is BrandedAction { kind: BrandedKind.Retribution or BrandedKind.ChooseFirstSummon or BrandedKind.SelectFromDeck }) link.firstPick = slot;
                if (link.previous && action is ZoneAction zone && (zone.shuffle || zone.choice?.Includes(CardZone.Deck) == true))
                    Shuffle(link.player);
                if (link.previous && action is ZoneAction { requireArrival: true } moved)
                    link.previous = Zone(slot) == moved.to;
                groupChoice = null;
                if (choosing || action.optional) { choice = -1; accept = null; }
                if (action is StrikerAction { kind: StrikerKind.Bounce } && link.previous && --link.bounces > 0)
                    continue;
                if (action is MachineAction { effect: MachineEffect.Discharge } && --link.bounces > 0)
                    continue;
                link.step++;
            }
            if (link.grouped) EndSummonGroup();
            if (cards[link.source].card.id == ComicHandId && StillHere(link.source, link.sourceVersion) &&
                Zone(link.source) == CardZone.BackRow && !IsEquip(link.source))
                Move(link.source, CardZone.Graveyard, MoveReason.Move, ruleMove: true);
            WatchSolved(i);
            // The restriction follows activation even when only the effect was negated.
            if (!link.activationNegated && link.ability.id == "banish" &&
                StillHere(link.source, link.sourceVersion) && cards[link.source].card.id == ToonSoldier)
            {
                var soldier = cards[link.source];
                soldier.preventAttackTurn = Turn;
                cards[link.source] = soldier;
            }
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
