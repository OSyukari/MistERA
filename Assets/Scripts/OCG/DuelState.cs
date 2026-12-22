using System;
using System.Collections.Generic;

namespace MistEra.Duels
{
    // Authoritative position. A planner can fork it, while a player sees only VisibleId.
    public sealed partial class DuelState
    {
        private struct Copy
        {
            internal CardsDB.CardInfo card;
            internal int owner, player, revision, parent, revealed;
            internal CardZone zone;
            internal bool up;
            internal int originalAttack, originalDefense, movedAt, setTurn;
            internal int sentTurn, setLock, crownedTurn, reducedTurn, reducedAttack, returnHandTurn;
            internal int position;
            internal bool banishOnLeave;
            internal int summonedTurn, attackBlockedRevision;
            internal int paidForName;
            internal bool defending, battleProof;
            internal int entered, changed;
#if DUEL_DIAGNOSTICS
            internal bool stopAttack;
            internal int attackLimit, battleDraw;
#endif
            internal bool special, proper, extraMaterial, procedure;
            internal bool summonedFromExtra;
            internal CardQuery setTurnRequirement;
            internal bool setTurnFree;
            internal CardQuery activateRequirement;
            internal int centralAttackTurn;
            internal bool usedFaceUp;
            internal int revivalTurn;
            internal int synchroShieldTurn;
            internal int extraBattleAttackTurn;
            internal int searchTurn, searchPlayer;
            internal int activatedTurn, replacement, replacementRevision, replacementTurn;
            internal bool continuousTrap;
            internal int summonMaterialCount, materialLevels, normalMaterials;
            internal int preventAttackTurn, preventDirectTurn;
            internal int mirrorCooldown, mirrorTrigger, handMaterials;
            internal int tunerTurn, tbLock;
            internal bool continuousSpell;
            internal bool dogmarraFemale, eraNoMaterial, seedSack, eraTimeStopped, eraNaked;
            internal string eraGenderOverride;
            internal int eraCounters, endBanishTurn;
            internal int hostageTurn, copiedName;
            internal CardsDB.CardInfo eraOriginal;
            internal int eraActorId;
            internal sbyte sensoryOwner;
            internal MachineState machine;
            internal BlueArchiveCardState ba;
        }

        // A branch usually changes only a few slots. Each state owns its index,
        // while unchanged copies can be read by any number of parallel branches.
        // The indexer keeps the copy-out / replace-on-write semantics of List<Copy>.
        private sealed class CardSlots
        {
            private sealed class Snapshot
            {
                internal readonly Copy value;
                internal Snapshot(in Copy value) => this.value = value;
            }

            private Snapshot[] slots;
            private int version;
            internal int Count { get; private set; }

            internal CardSlots() => slots = Array.Empty<Snapshot>();

            internal CardSlots(CardSlots source)
            {
                Count = source.Count;
                slots = new Snapshot[Count];
                Array.Copy(source.slots, slots, Count);
            }

            internal void Add(in Copy value)
            {
                if (Count == slots.Length) Array.Resize(ref slots, Math.Max(4, Count * 2));
                slots[Count++] = new Snapshot(value);
                version++;
            }

            internal ref readonly Copy Read(int slot)
            {
                if ((uint)slot >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(slot));
                return ref slots[slot].value;
            }

            internal Copy this[int slot]
            {
                get => Read(slot);
                set
                {
                    if ((uint)slot >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(slot));
                    slots[slot] = new Snapshot(value);
                    version++;
                }
            }

            internal bool Exists(Predicate<Copy> predicate)
            {
                for (int i = 0; i < Count; i++)
                    if (predicate(slots[i].value)) return true;
                return false;
            }

            public Enumerator GetEnumerator() => new Enumerator(this);
            public struct Enumerator
            {
                private readonly CardSlots source;
                private readonly int version;
                private int index;

                internal Enumerator(CardSlots source)
                {
                    this.source = source;
                    version = source.version;
                    index = -1;
                }

                public Copy Current => source.slots[index].value;
                public bool MoveNext()
                {
                    if (version != source.version) throw new InvalidOperationException("Card collection was modified.");
                    return ++index < source.Count;
                }
            }
        }

        private struct Modifier
        {
            internal int slot, source, amount, expires;
            internal ModifyAction action;
        }
        private struct Occurrence
        {
            internal int slot, player, revision;
            internal DuelEvent kind;
            internal CardZone to;
            internal CardZone from;
            internal int amount, stamp, batch, summonGroup;
            internal bool wasSet;
            internal bool wasFaceUp, drawn;
            // A face-up monster leaving the field: its race (when changed) and attribute (when changed) there.
            internal string fieldRace;
            internal CardAttribute? fieldAttribute;
            internal bool lostDestroyedHost;
            internal int previousPosition, effectPlayer;
            internal int effectId;
            internal bool battle;
            internal bool synchroMaterial, fusionMaterial;
            internal bool normalTrapEffect, handCostLabrynth, cost;
        }
        private readonly CardsDB catalog;
        private int moveBatch;
        private int summonGroupStamp;
        private readonly CardSlots cards;
        internal bool OpeningProjection { get; private set; }
        private readonly List<int> deck;
        private readonly List<Modifier> modifiers;
        private readonly List<Occurrence> events;
        private readonly int[] life;
        public int ActivePlayer { get; private set; }
        internal void SetFirstSeat(int seat)
        {
            if ((uint)seat > 1) throw new ArgumentOutOfRangeException(nameof(seat));
            ActivePlayer = seat;
        }
        internal bool FaceUp(int slot) => cards.Read(slot).up;
        public Phase CurrentPhase { get; private set; } = Phase.Main;
        public int Turn { get; private set; } = 1;
        private int extraKindsUsed;
        public int Count => cards.Count;
        public bool Finished => (life[0] == 0 || life[1] == 0) && !darkDuelContinued;
        public bool DarkDuel => darkDuel;
        public bool DarkDuelContinued => darkDuelContinued;
        public bool CanContinueDarkDuel => darkDuel && !darkDuelContinued && life[1] <= 0 && life[0] > 0;
        public void ContinueDarkDuel() { if (CanContinueDarkDuel) darkDuelContinued = true; }
        public void EndDarkDuel() { if (darkDuelContinued) darkDuelContinued = false; }
        public int DuelistCounters(int player) => (uint)player < 2u ? duelistCounters[player] : 0;
        public int Life(int player) => life[player];
        public CardZone Zone(int slot) => cards.Read(slot).zone;
        public int Controller(int slot) => cards.Read(slot).player;
        public int Owner(int slot) => cards.Read(slot).owner;
        public int AttachedTo(int slot) => cards.Read(slot).parent;
        private bool Has(int slot) => (uint)slot < (uint)cards.Count;
        private static bool Field(CardZone zone) => zone == CardZone.Monster || zone == CardZone.BackRow;
        private static bool Public(CardZone zone) => Field(zone) || zone == CardZone.Graveyard ||
            zone == CardZone.Banished || zone == CardZone.Attached;

        public DuelState(CardsDB catalog, int firstLife = 8000, int secondLife = 8000)
        {
            if (firstLife <= 0 || secondLife <= 0) throw new ArgumentOutOfRangeException();
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            life = new[] { firstLife, secondLife };
            cards = new CardSlots();
            deck = new List<int>();
            events = new List<Occurrence>();
            modifiers = new List<Modifier>();
            drawMarkPresent = DrawMarkNeeded(catalog);
        }

        // Only a catalog with an "added except by drawing" ability pays for marking draws.
        private static CardsDB drawMarkCatalog;
        private static bool drawMarkPresent;
        // True while a card with a race-changing aura has entered this duel.
        private bool raceChangePresent;
        // The last race-changing aura whose source left the field, and the move batch it left in.
        private int departedRaceBatch = -1, departedRacePlayer;
        private CardAura departedRaceAura;
        private static bool DrawMarkNeeded(CardsDB source)
        {
            if (source?.data == null || ReferenceEquals(source, drawMarkCatalog)) return drawMarkPresent;
            bool needed = false;
            foreach (var card in source.data)
            {
                if (card.abilities == null) continue;
                foreach (var ability in card.abilities)
                    if (ability != null && ability.eventNotDrawn) { needed = true; break; }
                if (needed) break;
            }
            drawMarkCatalog = source;
            drawMarkPresent = needed;
            return needed;
        }

        partial void CopyResolutionTiming(DuelState other);

        private DuelState(DuelState other)
        {
            catalog = other.catalog;
            eraGenders = other.eraGenders;
            eraGenderStrings = other.eraGenderStrings;
            hasEra = other.hasEra;
            eraSeats = other.eraSeats;
            duelistValid = other.duelistValid != null ? (bool[])other.duelistValid.Clone() : null;
            duelistCardIds = other.duelistCardIds != null ? (int[])other.duelistCardIds.Clone() : null;
            duelistCounters[0] = other.duelistCounters[0];
            duelistCounters[1] = other.duelistCounters[1];
            darkDuel = other.darkDuel;
            darkDuelContinued = other.darkDuelContinued;
            allFutanariDuel = other.allFutanariDuel;
            handMonsterLockMask = other.handMonsterLockMask;
            climaxCountdown0 = other.climaxCountdown0;
            climaxCountdown1 = other.climaxCountdown1;
            lastClimaxCount = other.lastClimaxCount;
            lastClimaxParts = other.lastClimaxParts;
            lastClimaxStrength = other.lastClimaxStrength;
            goblinBattleEnd = other.goblinBattleEnd;
            machineDamageMask = other.machineDamageMask;
            life = (int[])other.life.Clone();
            cards = new CardSlots(other.cards);
            OpeningProjection = other.OpeningProjection;
            deck = new List<int>(other.deck);
            events = new List<Occurrence>(other.events);
            modifiers = new List<Modifier>(other.modifiers);
            ActivePlayer = other.ActivePlayer;
            CurrentPhase = other.CurrentPhase;
            Turn = other.Turn;
            extraKindsUsed = other.extraKindsUsed;
#if DUEL_DIAGNOSTICS
            InSecondMain = other.InSecondMain;
#endif
            chain.AddRange(other.chain);
            triggerWindow.AddRange(other.triggerWindow);
            used.UnionWith(other.used);
            materialRedirectionPresent = other.materialRedirectionPresent;
            raceChangePresent = other.raceChangePresent;
            departedRaceBatch = other.departedRaceBatch;
            departedRacePlayer = other.departedRacePlayer;
            departedRaceAura = other.departedRaceAura;
            negateZeroStatPresent = other.negateZeroStatPresent;
            activationCostPresent = other.activationCostPresent;
            negateAuraPresent = other.negateAuraPresent;
            resolving = other.resolving;
            cleanup.AddRange(other.cleanup);
            PendingChoice = other.PendingChoice;
            stamp = other.stamp;
            CopyResolutionTiming(other);
            normalUsed = other.normalUsed;
            randomState = other.randomState;
            restrictions.AddRange(other.restrictions);
            specialUsed.UnionWith(other.specialUsed);
            procedureUsed.UnionWith(other.procedureUsed);
            CopyEquipment(other);
            patronAttackOnly = other.patronAttackOnly;
            patronBoost = other.patronBoost;
            if (other.strikerReturns != null) strikerReturns = new List<StrikerReturn>(other.strikerReturns);
            CopyWatch(other);
            CurrentDamageStep = other.CurrentDamageStep;
            battleResult = other.battleResult;
            moveBatch = other.moveBatch;
            summonGroupStamp = other.summonGroupStamp;
            forestLock = other.forestLock;
            triLinkLock = other.triLinkLock;
            dogmaLock = other.dogmaLock;
            dogmaPresent = other.dogmaPresent;
            openingVictim = other.openingVictim;
            openingDecided = other.openingDecided;
            openingProtected = other.openingProtected;
            substituteProtected = other.substituteProtected;
            castleProtected = other.castleProtected;
            detachDecided = other.detachDecided;
            detachProtected = other.detachProtected;
            kingdomProtected = other.kingdomProtected;
            kingdomPayment = other.kingdomPayment;
            bookmarkProtected = other.bookmarkProtected;
            interruptedChoice = other.interruptedChoice;
            interruptedAccept = other.interruptedAccept;
            secondMain = other.secondMain;
            xyzBattled = other.xyzBattled;
            boostedXyz = other.boostedXyz;
            monsterActions = other.monsterActions;
            mainMonsterActions = other.mainMonsterActions;
            CopyLabrynth(other);
            CopyBlueArchive(other);
            CopySchedule(other);
        }
        public DuelState Fork()
        {
#if UNITY_EDITOR
            using var sample = ComboProfile.Track(ComboProfile.Stage.Fork);
#endif
            return new DuelState(this);
        }

        // Scenario setup. The earliest Deck insertion is the next draw.
        public int Add(int id, int owner, CardZone zone, bool faceUp = true)
        {
            if ((uint)owner > 1 || zone <= CardZone.None || zone >= CardZone.Attached || chain.Count != 0)
                throw new ArgumentOutOfRangeException();
            int slot = Count;
            int position = zone == CardZone.Monster ? Placement(owner, false, false) : -1;
            if (zone == CardZone.BackRow && catalog.GetDefinition(id).race == "Field" && FieldSpellAt(owner) >= 0)
                throw new InvalidOperationException("The Field Zone is already occupied.");
            if (zone == CardZone.Monster && position < 0) throw new InvalidOperationException("No free monster zone.");
            cards.Add(new Copy { card = catalog.GetDefinition(id), player = owner, owner = owner, position = position,
                zone = zone, parent = -1, up = faceUp && (Public(zone) || id == Vidolium && zone == CardZone.ExtraDeck),
                originalAttack = catalog.GetDefinition(id).atk, originalDefense = catalog.GetDefinition(id).def,
                proper = zone == CardZone.Monster && catalog.GetDefinition(id).recipe != null });
            EquipmentAdded(slot);
            dogmaPresent |= DogmaCard(slot);
            if (cards[slot].card.auras != null)
                foreach (var aura in cards[slot].card.auras)
                {
                    materialRedirectionPresent |= aura.kind == AuraKind.BanishOpponentMaterials;
                    negateZeroStatPresent |= aura.kind == AuraKind.NegateZeroStatEffect;
                    activationCostPresent |= aura.kind == AuraKind.ActivationLifeCost;
                    negateAuraPresent |= aura.kind == AuraKind.NegateEffects;
                    raceChangePresent |= aura.kind == AuraKind.ChangeRace;
                }
            hasEra |= cards[slot].card.tags?.Contains("E.R.A") == true;
            if (zone == CardZone.Deck) deck.Add(slot);
            return slot;
        }

        public int VisibleId(int viewer, int slot)
        {
            if ((uint)viewer > 1) throw new ArgumentOutOfRangeException(nameof(viewer));
            ref readonly var c = ref cards.Read(slot);
            if (c.zone == CardZone.None && c.card == materialToken) return 0;
            return c.up || (c.player == viewer && c.zone != CardZone.Deck) || DogmarraInspection(viewer, c) ||
                (c.revealed & (1 << viewer)) != 0 ? c.card.id : 0;
        }

        internal bool Reveal(int slot)
        {
            var c = cards[slot];
            c.revealed = 3;
            cards[slot] = c;
            if (c.zone == CardZone.Hand) MarkHandArrival(slot, false, null);
            return true;
        }

        internal bool Adjust(int player, int amount)
        {
            if (LabrynthPreventsDamage(player, amount)) return true;
            life[player] = (int)Math.Max(0L, Math.Min(int.MaxValue, (long)life[player] + amount));
            return true;
        }

        internal bool Draw(int player, int count)
        {
            if (deckToHandBlocked) return false;
            int available = 0;
            foreach (int slot in deck) if (Controller(slot) == player) available++;
            if (available < count) return false;
            for (int i = 0; count > 0; )
            {
                int slot = deck[i];
                if (Controller(slot) != player) { i++; continue; }
                if (Move(slot, CardZone.Hand, MoveReason.Move))
                {
                    MarkHandArrival(slot, true, null);
                    if (drawMarkPresent)
                        for (int e = events.Count - 1; e >= 0; e--)
                            if (events[e].slot == slot && events[e].stamp == cards[slot].movedAt)
                            {
                                var arrival = events[e];
                                arrival.drawn = true;
                                events[e] = arrival;
                                break;
                            }
                }
                count--;
            }
            return true;
        }

        private int Value(int slot, Change change, int value)
        {
            foreach (var mod in modifiers)
                if (mod.slot == slot && mod.action.change == change)
                    value += change == Change.Attack || change == Change.Defense || change == Change.Level ? mod.amount : 1;
            return Math.Max(0, EquipmentValue(slot, change, value) + StrikerModifier(slot, change) +
                XyzBonus(slot, change) + ContinuousAttackBonus(slot, change) +
                (hasEra ? DogmarraModifier(slot, change) + EraBrandedModifier(slot, change) : 0));
        }
        internal int Attack(int slot) => CalculationGain(slot) + (cards.Read(slot).reducedTurn == Turn ?
            cards.Read(slot).reducedAttack : Value(slot, Change.Attack,
                BaseAttack(slot) + PatronBonus(slot) + (hasEra ? MachineAttack(slot) : 0) +
                AuraAttackBonus(slot) + ToonGirlBonus(slot) + LabrynthAttackBonus(slot) + BlueArchiveAttackBonus(slot)));
        internal int Defense(int slot) => Value(slot, Change.Defense,
            (AuraSwapStats(slot) ? cards.Read(slot).originalAttack : cards.Read(slot).originalDefense) + BlueArchiveDefenseBonus(slot) +
            AuraBonus(slot, true));
        public int? VisibleAttack(int viewer, int slot) => VisibleId(viewer, slot) == 0 || IsMaterialToken(slot) ? (int?)null : Attack(slot);
        public int? VisibleDefense(int viewer, int slot) => VisibleId(viewer, slot) == 0 || IsMaterialToken(slot) ? (int?)null : Defense(slot);
        private bool negateAuraPresent, checkingNegateAura;
        private bool HasChange(int slot, Change change) => Value(slot, change, 0) > 0 ||
            change == Change.Silence && negateAuraPresent && !checkingNegateAura && HasNegateAura(slot);

        private bool NegateAuraApplies(int src, int slot, CardAura aura)
        {
            if (!AuraApplies(src, slot, aura)) return false;
            int srcStamp = cards.Read(src).movedAt;
            for (int other = 0; other < Count; other++)
            {
                if (other == src || cards.Read(other).movedAt >= srcStamp) continue;
                var otherAuras = cards.Read(other).card.auras;
                if (otherAuras == null) continue;
                for (int k = 0; k < otherAuras.Count; k++)
                    if (otherAuras[k].kind == AuraKind.NegateEffects && AuraApplies(other, src, otherAuras[k]))
                        return false;
            }
            return true;
        }

        private bool HasNegateAura(int slot)
        {
            if (!Has(slot) || Zone(slot) != CardZone.Monster || !cards.Read(slot).up) return false;
            checkingNegateAura = true;
            try
            {
                for (int i = 0; i < Count; i++)
                {
                    if (i == slot) continue;
                    var auras = cards.Read(i).card.auras;
                    if (auras == null) continue;
                    for (int a = 0; a < auras.Count; a++)
                        if (auras[a].kind == AuraKind.NegateEffects && NegateAuraApplies(i, slot, auras[a]))
                            return true;
                }
                return false;
            }
            finally { checkingNegateAura = false; }
        }
        // Identity changes are rare. The presence flags keep the common path free of lookups.
        private bool attributeChangePresent, nameChangePresent;
        private CardAttribute? CurrentAttribute(int slot)
        {
            if (!attributeChangePresent) return null;
            for (int i = modifiers.Count - 1; i >= 0; i--)
                if (modifiers[i].slot == slot && modifiers[i].action.change == Change.Attribute)
                    return modifiers[i].action.attribute;
            return null;
        }
        private int ChangedName(int slot)
        {
            if (!nameChangePresent) return 0;
            for (int i = modifiers.Count - 1; i >= 0; i--)
                if (modifiers[i].slot == slot && modifiers[i].action.change == Change.Name)
                    return modifiers[i].action.name;
            return 0;
        }
        // Arousal belongs to a board copy. An actor shared by copies never supplies this state.
        public bool IsAroused(int slot)
        {
            if (!Has(slot) || Zone(slot) != CardZone.Monster || !cards.Read(slot).up) return false;
            foreach (var mod in modifiers)
                if (mod.slot == slot && mod.action.change == Change.Arousal) return true;
            var rule = cards.Read(slot).card.supportRules;
            return rule?.aroused == true && ContinuousActive(slot, rule);
        }

        internal bool Modify(int slot, int source, ModifyAction action)
        {
            if (resolving && ImmuneToActivation(slot, source)) return false;
            if (!Field(Zone(slot)) || !cards[slot].up ||
                (action.duration == Duration.WhileSource && (!Field(Zone(source)) || !cards[source].up))) return false;
            if (action.change == Change.Arousal || action.change == Change.ClearArousal)
            {
                if (Zone(slot) != CardZone.Monster) return false;
                // Independent durations can overlap. Clearing applied effects leaves an active passive intact.
                bool removed = false;
                for (int i = modifiers.Count - 1; i >= 0; i--)
                {
                    var mod = modifiers[i];
                    if (mod.slot != slot || mod.action.change != Change.Arousal) continue;
                    if (action.change == Change.Arousal)
                    {
                        if (mod.action.duration == action.duration &&
                            (action.duration != Duration.WhileSource || mod.source == source) &&
                            (action.duration != Duration.ThroughNextTurn || mod.expires == Turn + 1)) return true;
                        continue;
                    }
                    modifiers.RemoveAt(i);
                    removed = true;
                }
                if (action.change == Change.ClearArousal) return removed;
            }
            int amount = action.amount;
            if (action.amountPerLevel != 0) amount += action.amountPerLevel * Level(slot);
            modifiers.Add(new Modifier { slot = slot, source = source, action = action, amount = amount,
                expires = action.duration == Duration.ThroughNextTurn ? Turn + 1 :
                    action.duration == Duration.Turn ? Turn : int.MaxValue });
            attributeChangePresent |= action.change == Change.Attribute;
            nameChangePresent |= action.change == Change.Name;
            return true;
        }

        private bool CanMove(int slot, CardZone to, MoveReason reason, bool battle = false)
            => Has(slot) && Zone(slot) != to && ZoneAction.Valid(Zone(slot), to, reason) &&
                (cards.Read(slot).card != materialToken || Zone(slot) == CardZone.Attached &&
                    reason == MoveReason.Move && to == CardZone.Graveyard) &&
                !(reason == MoveReason.Tribute && Zone(slot) == CardZone.Hand && !cards[slot].card.type.Contains("Monster")) &&
                !(Crowned(slot) && (reason == MoveReason.Destroy || reason == MoveReason.Tribute)) &&
                !(reason == MoveReason.Tribute && cards[slot].card.noTribute && Zone(slot) == CardZone.Monster) &&
                !(deckToHandBlocked && Zone(slot) == CardZone.Deck && to == CardZone.Hand) &&
                !(reason == MoveReason.Destroy && (HasChange(slot, Change.ProtectDestruction) ||
                    BlueArchiveCannotDestroy(slot, battle) ||
                    !battle && HasAura(slot, AuraKind.ProtectEffectDestroy) ||
                    !battle && resolving && chain.Count > 0 && chain[chain.Count - 1].player != cards[slot].player &&
                    HasAura(slot, AuraKind.ProtectOpponentEffectDestroy))) &&
                !(to == CardZone.Banished && HasChange(slot, Change.PreventBanish));

        partial void ChooseArrival(int slot, CardZone from, MoveReason reason, bool byEffectFromExtra,
            bool forcedPosition = false);
        partial void RecordHandArrival(int slot, int owner);
        partial void MarkHandArrival(int slot, bool draw, CardQuery query);

        internal bool Move(int slot, CardZone to, MoveReason reason, int player = -1, int parent = -1,
            bool procedure = false, bool extraMaterial = false, int position = -1, bool byEffectFromExtra = false,
            bool battle = false, bool synchroMaterial = false, bool fusionMaterial = false, int summonedBy = -1,
            bool ruleMove = false, bool? forcedDefense = null, bool cost = false)
        {
            if (to == CardZone.Attached ? !Has(parent) : !CanMove(slot, to, reason, battle)) return false;
            if (cards.Read(slot).card == materialToken) return MoveMaterialToken(slot, to, parent);
            if (!ruleMove && resolving && chain.Count > 0 && ImmuneToActivation(slot, chain[chain.Count - 1].source)) return false;
            if (reason == MoveReason.Destroy && cards[slot].replacement != 0 && ReplaceDestruction(slot)) return false;
            if (reason == MoveReason.Destroy && !battle && OpeningReplaces(slot)) return false;
            if (reason == MoveReason.Destroy && MachineProtected(slot, battle)) return false;
            if (reason == MoveReason.Destroy && GoblinShield(slot)) return false;
            if (reason == MoveReason.Destroy && EraBrandedReplacesDestruction(slot)) return false;
            if (reason == MoveReason.Destroy && BlueArchiveReplacesDestruction(slot)) return false;
            if (to == CardZone.Graveyard && reason == MoveReason.Tribute && resolving && chain.Count > 0 &&
                chain[chain.Count - 1].ability.steps[0] is DogmaAction { kind: DogmaKind.Ritual } &&
                EtudeRedirect(chain[chain.Count - 1].player, slot)) to = CardZone.Banished;
            var c = cards[slot];
            c.crownedTurn = c.reducedTurn = c.setLock = c.returnHandTurn = 0;
            if (battle && reason == MoveReason.Destroy && HasAura(slot == attacking ? defending : attacking, AuraKind.BattleDestroyBanish)
                && !HasChange(slot, Change.PreventBanish)) to = CardZone.Banished;
            if (c.banishOnLeave && !Field(to) && to != CardZone.Attached &&
                !HasChange(slot, Change.PreventBanish)) to = CardZone.Banished;
            c.banishOnLeave = false;
            int oldPlayer = c.player;
            var from = c.zone;
            if (c.card.id == Vidolium)
            {
                if (reason == MoveReason.Summon && !procedure) return false;
                if (Field(from) && to == CardZone.Graveyard) to = CardZone.ExtraDeck;
            }
            bool wasSet = Field(from) && !c.up;
            bool wasFaceUp = Field(from) && c.up;
            // The race and attribute the monster had on the field, read before it leaves.
            bool leavesMonster = wasFaceUp && from == CardZone.Monster && to != CardZone.Monster;
            string fieldRace = leavesMonster && raceChangePresent ? CurrentRace(slot) : null;
            // A race change that left earlier in the same simultaneous move still applied (GetPreviousRaceOnField).
            if (fieldRace != null && fieldRace == c.card.race && departedRaceBatch == moveBatch && departedRaceAura != null &&
                (departedRaceAura.targetSide == Side.Either || (departedRaceAura.targetSide == Side.Mine) == (c.player == departedRacePlayer)))
                fieldRace = departedRaceAura.race;
            CardAttribute? fieldAttribute = leavesMonster ? CurrentAttribute(slot) : null;
            bool leavingWorld = from == CardZone.BackRow && IsToonWorld(slot);
            int summoner = summonedBy >= 0 ? summonedBy : c.card.type == "Token" ? c.owner : player < 0 ? oldPlayer : player;
            if (reason == MoveReason.Summon && (c.card.ownEffectOnly && !procedure && !OwnEffectResolving(slot) ||
                DogmaRitual(slot) && !procedure && !c.proper)) return false;
            if (reason == MoveReason.Summon && !CanSpecial(summoner, c.card, from)) return false;
            if (reason == MoveReason.Summon && from == CardZone.ExtraDeck && !procedure &&
                c.card.supportRules?.requireProcedure == true) return false;
            bool effectOnly = c.card.supportRules?.effectOnlyFromExtra == true;
            if (effectOnly && from == CardZone.ExtraDeck && to == CardZone.Monster &&
                (reason != MoveReason.Summon || !byEffectFromExtra || procedure)) return false;
            if (reason == MoveReason.Summon && !procedure && !byEffectFromExtra && c.card.recipe != null && !c.proper) return false;
            int previousPosition = c.position;
            if (c.card.type == "Token" && Field(from) && !Field(to)) to = CardZone.None;
            if (c.card.recipe != null && (to == CardZone.Deck || to == CardZone.Hand)) to = CardZone.ExtraDeck;
            if (to == from) return false;
            if (to == CardZone.BackRow && IsFieldSpell(slot))
            {
                // Replacing a Field Spell sends it by rule before activation,
                // even when the incoming activation is subsequently negated.
                int old = FieldSpellAt(player < 0 ? oldPlayer : player);
                if (old >= 0 && !Move(old, CardZone.Graveyard, MoveReason.Move, ruleMove: true)) return false;
            }
            if (to == CardZone.Monster)
            {
                if (position < 0) position = Placement(player < 0 ? oldPlayer : player,
                    procedure || byEffectFromExtra && from == CardZone.ExtraDeck, c.card.linkRating > 0);
                if (position < 0) return false;
            }
            if (raceChangePresent && wasFaceUp && c.card.auras != null)
                for (int a = 0; a < c.card.auras.Count; a++)
                    if (c.card.auras[a].kind == AuraKind.ChangeRace && c.card.auras[a].sourceZone == from &&
                        AuraSourceActive(slot, c.card.auras[a]))
                    {
                        departedRaceBatch = moveBatch;
                        departedRaceAura = c.card.auras[a];
                        departedRacePlayer = c.player;
                    }
            if (to == CardZone.Hand) RecordHandArrival(slot, c.owner);
            BrandedLeaving(ref c, slot, to, reason, battle);
            c.summonMaterialCount = 0;
            c.materialLevels = 0;
            c.normalMaterials = 0;
            c.preventAttackTurn = c.preventDirectTurn = 0;
            c.tunerTurn = c.tbLock = c.handMaterials = 0;
            c.continuousSpell = false;
            c.dogmarraFemale = c.eraNoMaterial = c.seedSack = false;
            c.eraTimeStopped = c.eraNaked = false;
            c.eraGenderOverride = null;
            c.eraCounters = c.endBanishTurn = 0;
            c.copiedName = 0;
            c.eraActorId = 0;
            c.sensoryOwner = 0;
            if (c.eraOriginal != null)
            {
                c.card = c.eraOriginal;
                c.eraOriginal = null;
                c.originalAttack = c.card.atk;
                c.originalDefense = c.card.def;
            }
            c.machine = default;
            c.position = position;
            if (c.zone == CardZone.Deck) deck.Remove(slot);
            if (to == CardZone.Deck) deck.Add(slot);
            c.player = Field(to) ? (player < 0 ? c.player : player) : c.owner;
            c.zone = to;
            c.parent = parent;
            c.revision++;
            c.usedFaceUp = false;
            c.sentTurn = to == CardZone.Graveyard ? Turn : 0;
            c.revivalTurn = 0;
            c.synchroShieldTurn = 0;
            c.extraBattleAttackTurn = 0;
            c.continuousTrap = false;
            c.replacement = c.activatedTurn = 0;
            c.revealed = 0;
            c.up = (Public(to) || to == CardZone.ExtraDeck && c.card.id == Vidolium) && reason != MoveReason.Set;
            c.movedAt = ++stamp;
            c.setTurn = reason == MoveReason.Set ? Turn : 0;
            c.procedure = procedure;
            c.extraMaterial = extraMaterial;
            c.special = reason == MoveReason.Summon;
            c.summonedFromExtra = c.special && from == CardZone.ExtraDeck;
            if (c.summonedFromExtra)
                extraKindsUsed |= 1 << (8 * summoner + (int)(c.card.recipe?.kind ?? MaterialKind.None));
            c.setTurnRequirement = null;
            c.setTurnFree = false;
            c.activateRequirement = null;
            c.centralAttackTurn = 0;
            if (ToonProcedure(c.card.id) && to is CardZone.Hand or CardZone.Deck) c.proper = false;
            if (DogmaRitual(slot) && (to == CardZone.Hand || to == CardZone.Deck)) c.proper = false;
            c.summonedTurn = c.special || reason == MoveReason.Normal ? Turn : 0;
            if (to == CardZone.Monster)
            {
                c.entered = Turn;
                c.changed = 0;
#if DUEL_DIAGNOSTICS
                // A temporary return preserves its previous battle position.
                if (reason != MoveReason.Move || from != CardZone.Banished)
                    c.defending = c.special && c.card.linkRating == 0;
#else
                if (reason != MoveReason.Move || from != CardZone.Banished) c.defending = reason == MoveReason.Set;
#endif
            }
            if (procedure || effectOnly && c.summonedFromExtra) c.proper = true;
            if (to == CardZone.ExtraDeck || to == CardZone.Attached && !effectOnly) c.proper = false;
            if (c.special && c.card.onceSpecial) specialUsed.Add((summoner, c.card.id));
            if (procedure && c.card.onceProcedure) procedureUsed.Add((c.player, c.card.id));
            cards[slot] = c;
            for (int i = modifiers.Count - 1; i >= 0; i--)
            {
                var m = modifiers[i];
                if (m.slot == slot || (m.action.duration == Duration.WhileSource && m.source == slot))
                    modifiers.RemoveAt(i);
            }
            events.Add(new Occurrence { slot = slot, revision = c.revision, from = from, stamp = stamp, wasSet = wasSet, batch = moveBatch,
                summonGroup = batchDepth == 0 ? stamp : summonGroupStamp,
                previousPosition = previousPosition, battle = battle, synchroMaterial = synchroMaterial,
                fusionMaterial = fusionMaterial, wasFaceUp = wasFaceUp,
                fieldRace = fieldRace, fieldAttribute = fieldAttribute,
                effectPlayer = !ruleMove && resolving && chain.Count > 0 ? chain[chain.Count - 1].player : -1,
                effectId = !ruleMove && resolving && chain.Count > 0 ? cards[chain[chain.Count - 1].source].card.id : 0,
                normalTrapEffect = !ruleMove && resolving && chain.Count > 0 && IsResolvingNormalTrap(),
                cost = cost,
                player = reason == MoveReason.Summon ? summoner : oldPlayer,
                to = to, kind = reason == MoveReason.Destroy ? DuelEvent.Destroyed :
                    reason == MoveReason.Discard ? DuelEvent.Discarded :
                    reason == MoveReason.Summon ? DuelEvent.Special :
                    reason == MoveReason.Normal ? DuelEvent.Summoned :
                    to == CardZone.Hand && from == CardZone.Deck ? DuelEvent.Added : DuelEvent.Moved });
            EquipmentMoved(slot, from, reason == MoveReason.Destroy);
            if (leavingWorld) ToonWorldLeft(reason == MoveReason.Destroy);
            if (c.card.id == Vidolium && to == CardZone.BackRow && columns[slot] != 0)
                columns[slot] = 4;
            ChooseArrival(slot, from, reason, byEffectFromExtra, forcedDefense.HasValue);
            WatchMove(slot, from, reason, summoner);
            BlueArchiveMove(slot, from, to, reason, battle, extraMaterial);
            if (hasEra && to == CardZone.Monster) GoblinPositions(slot);
            if (forcedDefense.HasValue && to == CardZone.Monster)
            {
                var summoned = cards[slot];
                summoned.defending = forcedDefense.Value;
                cards[slot] = summoned;
            }
            if (to != CardZone.Monster)
                for (int i = 0; i < Count; i++)
                    if (cards.Read(i).parent == slot) Move(i, CardZone.Graveyard, MoveReason.Move);
            return true;
        }

        public void BeginPhase(Phase phase, bool nextTurn = false)
        {
            if (phase == Phase.Any || chain.Count != 0 || Finished || CurrentDamageStep != DamageStep.None)
                throw new InvalidOperationException();
            if (nextTurn)
            {
                Turn++;
                machineDamageMask = 0;
                secondMain = xyzBattled = false;
                boostedXyz = 0;
                ActivePlayer = 1 - ActivePlayer;
                used.Clear();
                extraKindsUsed = 0;
                normalUsed = false;
                patronAttackOnly = patronBoost = 0;
                forestLock = 0;
                triLinkLock = 0;
                specialUsed.Clear();
                procedureUsed.Clear();
                materialUses.Clear();
                for (int i = restrictions.Count - 1; i >= 0; i--)
                {
                    var restriction = restrictions[i];
                    if (restriction.expires < Turn && (!restriction.rule.whileSource || !StillHere(restriction.source, restriction.revision)))
                        restrictions.RemoveAt(i);
                }
                for (int i = modifiers.Count - 1; i >= 0; i--)
                    if (modifiers[i].expires < Turn) modifiers.RemoveAt(i);
            }
#if DUEL_DIAGNOSTICS
            if (nextTurn) InSecondMain = false;
            else if (phase == Phase.Main && CurrentPhase == Phase.Battle) InSecondMain = true;
#endif
            if (!nextTurn && phase == Phase.Main && CurrentPhase == Phase.Battle) secondMain = true;
            CurrentPhase = phase;
            ReturnStrikers(nextTurn);
            events.Clear();
            events.Add(new Occurrence { slot = -1, player = ActivePlayer, kind = DuelEvent.PhaseStart });
            EquipmentPhase(nextTurn);
            WatchPhase(nextTurn);
            TacticsPhase(nextTurn);
            LabrynthPhase(nextTurn);
            BlueArchivePhase(phase, nextTurn);
            if (hasEra) EraCrestsTick(phase, nextTurn);
            if (hasEra && phase == Phase.End) { DogmarraEnd(); EraBrandedEnd(); GoblinEnd(); }
            if (hasEra && (phase == Phase.End || phase == Phase.Battle || (phase == Phase.Main && secondMain)))
                EraPhaseReactions(phase);
            RunMaintenance();
            RunScheduled();
        }

        private FusionAction PendingFusionAction => PendingChoice && !PendingDisciple && chain.Count > 0
            && chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step] is FusionAction f ? f : null;

        private bool MaterialValid(int player, int summon, int slot, MaterialRecipe recipe, bool recycle = false,
            bool banish = false, bool useDeck = false, bool recycleFieldBanished = false, FusionAction effect = null)
        {
            if (!BlueArchiveMaterialAllowed(slot)) return false;
            if (!Has(slot)) return false;
            ref readonly var c = ref cards.Read(slot);
            if (c.card.id == CrimsonLubellion && c.zone == CardZone.Monster && c.up && !HasChange(slot, Change.Silence)) return false;
            if (c.eraNoMaterial || c.machine.noMaterialTurn == Turn) return false;
            if (recipe.kind == MaterialKind.Link && !TriMaterialAllowed(player, slot)) return false;
            // During activation checks the first Fusion effect is not on the
            // chain yet. Its material zones still override the contact route.
            if (recipe.contactBothFields && effect == null && chain.Count == 0)
                return c.zone == CardZone.Monster && (c.player == player || c.up) && !c.banishOnLeave &&
                    c.card.type != "Token" && recipe.Accepts(c.card) && !EtudeRedirect(player, slot) &&
                    CanMove(slot, CardZone.Graveyard, MoveReason.Move);
            if (MachineFusionMaterial(player, summon, slot, recipe, out bool valid)) return valid;
            if (DogmarraFusion(out int source)) return DogmarraMaterial(slot, source, recipe);
            if (EraBrandedFusion(out int ebSource)) return EraBrandedFusionMaterial(player, slot, ebSource, recipe);
            if (AlbazResolving(out int albaz)) return AlbazMaterial(player, albaz, slot, recipe);
            if (banish && (effect ?? ResolvingFusion) is { } materialRule)
            {
                if (materialRule.banishBothFields)
                    return c.zone == CardZone.Monster && (c.player == player || c.up) && !Crowned(slot) &&
                        CanMove(slot, CardZone.Banished, MoveReason.Banish) &&
                        !ImmuneToActivation(slot, chain[chain.Count - 1].source) && recipe.Accepts(c.card, Level(slot));
                if (materialRule.handAndFieldOnly && c.zone == CardZone.Graveyard) return false;
                if (materialRule.banishGraveWithName != 0 && c.zone != CardZone.Graveyard)
                    return c.player == player && (c.zone == CardZone.Hand || c.zone == CardZone.Monster) &&
                        !Crowned(slot) && recipe.Accepts(c.card, Level(slot));
            }
            if (slot == summon || c.player != player || Crowned(slot)) return false;
            if (recipe.contact && effect == null && chain.Count == 0)
                return (recipe.contactHand ? (c.zone == CardZone.Hand || Field(c.zone)) && c.card.type != "Token" &&
                        CanMove(slot, CardZone.Graveyard, MoveReason.Move)
                    : recipe.contactOnly
                        ? c.zone == CardZone.Monster && c.card.type != "Token" && CanMove(slot, CardZone.Graveyard, MoveReason.Move)
                        : Field(c.zone)) &&
                    !c.banishOnLeave && c.card.id != Vidolium && recipe.Accepts(c.card);
            if (banish)
                return (c.zone == CardZone.Hand || c.zone == CardZone.Monster || c.zone == CardZone.Graveyard) &&
                    c.card.type != "Token" && CanMove(slot, CardZone.Banished, MoveReason.Banish) &&
                    !ImmuneToActivation(slot, chain.Count == 0 ? -1 : chain[chain.Count - 1].source) &&
                    recipe.Accepts(c.card, Level(slot));
            if (recycleFieldBanished)
                return ((c.zone == CardZone.Monster && c.up) || c.zone == CardZone.Graveyard ||
                    (c.zone == CardZone.Banished && c.up)) &&
                    c.card.type != "Token" && recipe.Accepts(c.card, Level(slot));
            var rule = effect ?? ResolvingFusion;
            return
                (recycle ? c.zone == CardZone.Graveyard : (c.zone == CardZone.Monster &&
                    (c.up || rule?.includeOwnFaceDown == true) && !(rule?.noField == true)) ||
                    (recipe.kind == MaterialKind.Fusion && (c.zone == CardZone.Hand ||
                        (useDeck && c.zone == CardZone.Deck)))) &&
                recipe.Accepts(c.card, Level(slot), IsTuner(slot), MaterialRace(slot), MaterialBaseAttack(slot));
        }

        // The base ATK a face-up monster on the field has for material checks (e.g. swapped), or null when printed.
        internal int? MaterialBaseAttack(int slot)
        {
            if (!Has(slot)) return null;
            ref readonly var c = ref cards.Read(slot);
            if (c.zone != CardZone.Monster || !c.up) return null;
            int attack = BaseAttack(slot);
            return attack == c.card.atk ? (int?)null : attack;
        }

        // The race a face-up monster on the field is treated as for material checks, or null when unchanged.
        internal string MaterialRace(int slot)
        {
            if (!raceChangePresent || !Has(slot)) return null;
            ref readonly var c = ref cards.Read(slot);
            if (c.zone != CardZone.Monster || !c.up) return null;
            string race = CurrentRace(slot);
            return race == c.card.race ? null : race;
        }

        private bool HasFusionGroup(int player, int summon, bool recycle, bool synchro = false, bool banish = false,
            bool link = false, bool useDeck = false, bool recycleFieldBanished = false, FusionAction effect = null)
        {
            var recipe = cards[summon].card.recipe;
            if (recipe?.kind != (link ? MaterialKind.Link : synchro ? MaterialKind.Synchro : MaterialKind.Fusion) || recipe.min > Count ||
                !link && !synchro && recipe.contactOnly && (effect != null || ResolvingFusion != null || chain.Count > 0) ||
                !CanSpecial(player, cards[summon].card, CardZone.ExtraDeck) || ProcedureUsed(player, summon)) return false;
            var group = new List<CardsDB.CardInfo>(recipe.min);
            var slots = new List<int>(recipe.min);
            int maximum = effect != null && effect.maxMaterials > 0 ? Math.Min(recipe.max, effect.maxMaterials) : recipe.max;
            if (maximum < recipe.min) return false;
            bool Search(int start)
            {
                if (!recipe.CheckOutsideHand(this, slots)) return false;
                if (group.Count >= recipe.min && MaterialRequirements(effect, slots) && recipe.Matches(group, this, slots) &&
                    Placement(player, true, link, slots) >= 0) return true;
                if (group.Count >= maximum || Count - start + group.Count < recipe.min) return false;
                for (int i = start; i < Count; i++)
                {
                    if (!MaterialValid(player, summon, i, recipe, recycle, banish, useDeck, recycleFieldBanished, effect)) continue;
                    group.Add(cards.Read(i).card);
                    slots.Add(i);
                    if (Search(i + 1)) return true;
                    group.RemoveAt(group.Count - 1);
                    slots.RemoveAt(slots.Count - 1);
                }
                return false;
            }
            return Search(0);
        }

        // A card with onceProcedure may be properly summoned once per turn, whichever procedure is used.
        private bool ProcedureUsed(int player, int summon)
        {
            var card = cards[summon].card;
            return card.supportRules?.effectOnlyFromExtra == true ||
                card.onceProcedure && procedureUsed.Contains((player, card.id));
        }

        public void CollectMaterials(int player, int summon, List<int> result)
        {
            result.Clear();
            if (CanStartVidolium(player, summon))
            {
                for (int i = 0; i < Count; i++) if (VidoliumType(player, i) != 0) result.Add(i);
                return;
            }
            if (!CanStartSummon(player, summon) && !PendingFusion(player, summon)) return;
            if (chain.Count == 0 && MachineFusion(summon))
            {
                for (int i = 0; i < Count; i++)
                    if (MachineContactMaterial(player, summon, i)) result.Add(i);
                return;
            }
            var fusion = PendingFusionAction;
            if (fusion != null && fusion.materialFromTarget)
            {
                var link = chain[chain.Count - 1];
                if (StillHere(link.target, link.targetVersion)) result.Add(link.target);
                return;
            }
            bool recycle = fusion != null && fusion.recycleGrave;
            bool banish = fusion != null && fusion.banishMaterials;
            bool useDeck = fusion != null && fusion.useDeck;
            bool recycleFB = fusion != null && fusion.recycleFieldBanished;
            var recipe = cards.Read(summon).card.recipe;
            for (int i = 0; i < Count; i++)
                if (chain.Count == 0 && CanOverlay(player, summon, i) ||
                    MaterialValid(player, summon, i, recipe, recycle, banish, useDeck, recycleFB))
                    result.Add(i);
        }

        private bool CanStartSummon(int player, int summon)
        {
            if (Finished || chain.Count != 0 || ActivePlayer != player || CurrentPhase != Phase.Main || !Has(summon))
                return false;
            ref readonly var c = ref cards.Read(summon);
            var card = c.card;
            return c.player == player && c.zone == CardZone.ExtraDeck && card.recipe != null &&
                card.supportRules?.effectOnlyFromExtra != true &&
                card.id != 59650 && card.id != 59652 &&
                (card.recipe.kind != MaterialKind.Fusion || card.recipe.contact || MachineFusion(summon)) &&
                CanSpecial(player, card, CardZone.ExtraDeck, ignoreUnique: true) &&
                (card.id == 59655 || !procedureUsed.Contains((player, card.id)));
        }

        public bool TrySummon(int player, int summon, IReadOnlyList<int> slots, int position = -1, bool? defense = null)
        {
            if (defense == true && Has(summon) && cards[summon].card.linkRating > 0) return false;
            if (defense == false && Has(summon) && cards[summon].card.id == 39908) return false;
            if (!TrySummonAt(player, summon, slots, position)) return false;
            if (defense.HasValue)
            {
                var c = cards[summon];
                c.defending = defense.Value;
                cards[summon] = c;
            }
            return true;
        }

        private bool TrySummonAt(int player, int summon, IReadOnlyList<int> slots, int position)
        {
            if (GoblinProcedure(player,summon,slots,position,true)) return true;
            if (TryBlueArchiveProcedure(player, summon, slots, position)) return true;
            if (CanStartSummon(player, summon) && MachineFusion(summon))
                return MachineContact(player, summon, slots, position, true);
            if (CanStartVidolium(player, summon)) return SummonVidolium(player, summon, slots, position);
            if (slots?.Count == 1 && CanStartSummon(player, summon) && CanOverlay(player, summon, slots[0]))
                return OverlaySummon(player, summon, slots, position);
            return CanStartSummon(player, summon) && SummonGroup(player, summon, slots, position: position);
        }

        private bool SummonGroup(int player, int summon, IReadOnlyList<int> slots, bool recycle = false, int position = -1,
            bool banish = false, bool useDeck = false, bool recycleFieldBanished = false)
        {
            if (slots == null || cards[summon].card.id == 59650 || cards[summon].card.id == 59652 ||
                ProcedureUsed(player, summon)) return false;
            var recipe = cards[summon].card.recipe;
            if (slots.Count < recipe.min || slots.Count > recipe.Maximum(Count)) return false;
            var selection = new List<CardsDB.CardInfo>(slots.Count);
            bool extra = false;
            bool touchedDeck = recycle || recycleFieldBanished;
            int handCount = 0, normalCount = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!MaterialValid(player, summon, slots[i], recipe, recycle, banish, useDeck, recycleFieldBanished)) return false;
                extra |= cards[slots[i]].card.recipe != null;
                if (cards[slots[i]].card.type == "Normal Monster") normalCount++;
                if (Zone(slots[i]) == CardZone.Deck) touchedDeck = true;
                if (Zone(slots[i]) == CardZone.Hand) handCount++;
                for (int j = 0; j < i; j++) if (slots[i] == slots[j]) return false;
                selection.Add(cards[slots[i]].card);
            }
            if (!MaterialRequirements(ResolvingFusion, slots) || !recipe.Matches(selection, this, slots) ||
                !BlueArchiveRecipeGroupValid(summon, slots)) return false;
            int destination = Placement(player, true, recipe.kind == MaterialKind.Link, slots, position);
            if (destination < 0 || !resolving && !CanSpecial(player, cards[summon].card, CardZone.ExtraDeck, slots))
                return false;
            if (!resolving) events.Clear();
            int slimeName = 0, slimeActor = 0;
            int summonId = cards[summon].card.id;
            bool slimeFusion = summonId >= 59750 && summonId <= 59753;
            bool machineFusion = summonId is 39907 or 39908 or 39909 or 39911 or 39913;
            if (slimeFusion || machineFusion)
            {
                for (int i = 0; i < slots.Count; i++)
                {
                    if (EraGender(slots[i]) != "Female") continue;
                    bool sameTheme = slimeFusion
                        ? cards[slots[i]].card.tags?.Contains("スライム") == true
                        : EraMachine(slots[i]);
                    if (slimeActor == 0 || !sameTheme)
                    {
                        if (slimeFusion) slimeName = cards[slots[i]].card.id;
                        slimeActor = EraActorId(slots[i]);
                        if (!sameTheme) break;
                    }
                }
            }
            bool toDeck = recycle || recycleFieldBanished;
            moveBatch++;
            for (int i = 0; i < slots.Count; i++)
            {
                bool remove = banish && (ResolvingFusion?.banishGraveWithName == 0 || Zone(slots[i]) == CardZone.Graveyard);
                bool redirect = !remove && !toDeck && recipe.MaterialDestination == CardZone.Graveyard && EtudeRedirect(player, slots[i]);
                Move(slots[i], remove || redirect ? CardZone.Banished : toDeck ? CardZone.Deck : recipe.MaterialDestination,
                    remove ? MoveReason.Banish : MoveReason.Move, -1,
                    recipe.MaterialDestination == CardZone.Attached ? summon : -1,
                    synchroMaterial: recipe.kind == MaterialKind.Synchro,
                    fusionMaterial: recipe.kind == MaterialKind.Fusion && !((recipe.contactBothFields || recipe.contactOnly) && !resolving),
                    cost: !resolving);
            }
            if (touchedDeck) Shuffle(player);
            moveBatch++;
            if (!Move(summon, CardZone.Monster, MoveReason.Summon, procedure: true, extraMaterial: extra,
                position: destination)) return false;
            var summoned = cards[summon];
            summoned.summonMaterialCount = slots.Count;
            if (summoned.card.supportRules?.attackPerMaterialLevel > 0)
                foreach (var material in selection)
                    if (material.recipe?.kind != MaterialKind.Xyz && material.linkRating == 0)
                        summoned.materialLevels += material.level;
            if (recipe.contactBothFields && !resolving) summoned.procedure = false;
            summoned.handMaterials = handCount;
            if (slimeName > 0) summoned.copiedName = slimeName;
            if (slimeActor != 0) summoned.eraActorId = slimeActor;
            if (ResolvingFusion?.noDirectAttack == true) summoned.preventDirectTurn = Turn;
            summoned.normalMaterials = normalCount;
            cards[summon] = summoned;
            RecordSummoned(summon);
            return true;
        }

        // Later steps and scheduled effects refer to the monster this link summoned.
        private void RecordSummoned(int summon)
        {
            if (!resolving || chain.Count == 0) return;
            var link = chain[chain.Count - 1];
            link.summoned = summon; link.summonedVersion = cards[summon].revision;
            chain[chain.Count - 1] = link;
        }

        // The ability target alone is the material. The Fusion may have to list its current name.
        private bool TargetFusion(Link link, int summon)
        {
            if (!(link.ability.steps[link.step] is FusionAction fusion) || !StillHere(link.target, link.targetVersion) ||
                link.target == summon || Controller(link.target) != link.player ||
                !(Zone(link.target) == CardZone.Monster && cards[link.target].up ||
                    fusion.materialTo != CardZone.None && Zone(link.target) == CardZone.Graveyard) ||
                !CanMove(link.target, fusion.materialTo != CardZone.None ? fusion.materialTo : CardZone.Graveyard, MoveReason.Move) ||
                fusion.choiceReferencesTarget && !cards[summon].card.fieldLinks.cards.Contains(CurrentNameId(link.target)) ||
                !CanSpecial(link.player, cards[summon].card, CardZone.ExtraDeck) || ProcedureUsed(link.player, summon) ||
                Placement(link.player, true, false, Zone(link.target) == CardZone.Monster ? new[] { link.target } : null) < 0)
                return false;
            return true;
        }

        private bool SummonFromTarget(Link link, int summon, IReadOnlyList<int> materials, int position = -1)
        {
            if (materials == null || materials.Count != 1 || materials[0] != link.target || !TargetFusion(link, summon)) return false;
            var fusion = (FusionAction)link.ability.steps[link.step];
            int target = link.target;
            int destination = Placement(link.player, true, false,
                Zone(target) == CardZone.Monster ? new[] { target } : null, position);
            if (destination < 0) return false;
            if (!resolving) events.Clear();
            moveBatch++;
            Move(target, fusion.materialTo != CardZone.None ? fusion.materialTo : CardZone.Graveyard, MoveReason.Move, -1,
                fusionMaterial: true);
            if (fusion.materialTo == CardZone.Deck && Zone(target) == CardZone.Deck) Shuffle(link.player);
            moveBatch++;
            if (!Move(summon, CardZone.Monster, MoveReason.Summon, procedure: true, position: destination)) return false;
            var summoned = cards[summon];
            summoned.summonMaterialCount = 1;
            summoned.normalMaterials = cards[target].card.type == "Normal Monster" ? 1 : 0;
            cards[summon] = summoned;
            RecordSummoned(summon);
            return true;
        }

        internal bool MoveWithOptions(int slot, CardZone to, MoveReason reason, int controller,
            bool fromExtra, bool revealToOpponent, bool banishOnLeave, bool faceDown, bool defense = false,
            CardQuery selection = null, bool cost = false)
        {
            if (!Move(slot, to, reason, controller, byEffectFromExtra: fromExtra,
                forcedDefense: defense && to == CardZone.Monster ? true : (bool?)null, cost: cost)) return false;
            if (revealToOpponent && !Reveal(slot)) return false;
            if (to == CardZone.Hand && selection != null) MarkHandArrival(slot, false, selection);
            if (banishOnLeave && Zone(slot) == CardZone.Monster)
            {
                var c = cards[slot];
                c.banishOnLeave = true;
                cards[slot] = c;
            }
            if (faceDown && to == CardZone.Banished && Zone(slot) == CardZone.Banished)
            {
                var c = cards[slot];
                c.up = false;
                cards[slot] = c;
            }
            return true;
        }

        internal bool MoveAllMatching(CardQuery query, int player, int source, CardZone to, MoveReason reason,
            bool takeControl, bool fromExtra, bool banishOnLeave, bool faceDown)
        {
            int controller = takeControl ? player : -1;
            // As GetMatchingGroup then one move: the group is fixed before the first card moves, so an
            // earlier move (e.g. a destroyed Clockwork Night) cannot change which cards are included.
            int count = Count;
            Span<bool> group = count <= 256 ? stackalloc bool[count] : new bool[count];
            for (int i = 0; i < count; i++) group[i] = Matches(query, player, source, i, false);
            for (int i = 0; i < count; i++)
                if (group[i] && query.Includes(Zone(i)))
                    MoveWithOptions(i, to, reason, controller, fromExtra, false, banishOnLeave, faceDown);
            return true;
        }

        internal bool ModifyAllMatching(CardQuery query, int player, int source, ModifyAction action)
        {
            for (int i = 0; i < Count; i++)
                if (Matches(query, player, source, i, false))
                    Modify(i, source, action);
            return true;
        }

        private bool HasDistinctBanished(int player, int needed, CardFilter filter)
        {
            int first = 0, second = 0, count = 0;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player != player || c.zone != CardZone.Banished || !c.up) continue;
                if (filter != null && !filter.Matches(c.card)) continue;
                int id = c.card.id;
                if (id == first || id == second) continue;
                if (++count >= needed) return true;
                if (first == 0) first = id;
                else if (second == 0) second = id;
            }
            return false;
        }

        private static bool FiltersByRace(CardFilter filter, List<CardFilter> anyOf)
        {
            if (filter != null && (filter.race != null || filter.anyRace != null)) return true;
            if (anyOf != null)
                for (int k = 0; k < anyOf.Count; k++)
                    if (anyOf[k] != null && (anyOf[k].race != null || anyOf[k].anyRace != null)) return true;
            return false;
        }

        private bool AuraSourceActive(int src, CardAura aura)
        {
            ref readonly var s = ref cards.Read(src);
            if (s.zone != aura.sourceZone || !s.up || aura.requireProcedure && !s.procedure) return false;
            if (s.card.id == KingdomId && !KingdomActive(src)) return false;
            if (aura.sourceZone == CardZone.BackRow ? !ActiveEquipment(src) :
                HasChange(src, Change.Silence) || ColumnMuted(src) || Doomed(src)) return false;
            if (aura.requireSourcePoints && !PointsToMonster(src)) return false;
            if (aura.requireOwnSetCard && !ControlsFaceDown(s.player)) return false;
            if (aura.minDistinctBanished > 0 && !HasDistinctBanished(s.player, aura.minDistinctBanished, aura.banishedFilter)) return false;
            return true;
        }

        private bool AuraApplies(int src, int slot, CardAura aura)
        {
            if (!AuraSourceActive(src, aura)) return false;
            ref readonly var s = ref cards.Read(src);
            ref readonly var t = ref cards.Read(slot);
            if (t.zone != CardZone.Monster || !t.up) return false;
            if (aura.targetSelf && slot != src) return false;
            if (aura.targetSide == Side.Mine && t.player != s.player) return false;
            if (aura.targetSide == Side.Opponent && t.player == s.player) return false;
            if (aura.targetCenter && MonsterPosition(slot) != 2) return false;
            if (aura.targetPointer && !PointsAt(slot, src)) return false;
            if (aura.targetNonNormalNonLink && (t.card.linkRating > 0 || t.card.type == "Normal Monster" || t.card.type == "Token")) return false;
            // A race-changing aura never carries a filter of its own, so this cannot recurse.
            string race = aura.kind != AuraKind.ChangeRace && raceChangePresent && FiltersByRace(aura.targetFilter, aura.targetAnyOf)
                ? CurrentRace(slot) : null;
            if (aura.targetFilter != null && !aura.targetFilter.Matches(t.card, false, currentRace: race) &&
                !(s.card.id == KingdomId && ComicHandHost(slot))) return false;
            if (aura.targetAnyOf != null && aura.targetAnyOf.Count > 0)
            {
                bool matched = false;
                for (int k = 0; k < aura.targetAnyOf.Count; k++)
                    if (aura.targetAnyOf[k].Matches(t.card, false, currentRace: race)) { matched = true; break; }
                if (!matched) return false;
            }
            return true;
        }

        private bool HasAura(int slot, AuraKind kind, int sourcePlayer = -1)
        {
            if (!Has(slot) || Zone(slot) != CardZone.Monster || !cards.Read(slot).up) return false;
            for (int i = 0; i < Count; i++)
            {
                if (sourcePlayer >= 0 && Controller(i) != sourcePlayer) continue;
                var auras = cards.Read(i).card.auras;
                if (auras == null) continue;
                for (int a = 0; a < auras.Count; a++)
                    if (auras[a].kind == kind && AuraApplies(i, slot, auras[a])) return true;
            }
            return false;
        }

        private bool HasTargetingProtection(int player, int slot)
        {
            if (!Has(slot)) return false;
            for (int i = 0; i < Count; i++)
            {
                var auras = cards.Read(i).card.auras;
                if (auras == null) continue;
                for (int a = 0; a < auras.Count; a++)
                    if (auras[a].kind == AuraKind.PreventOpponentTarget &&
                        (auras[a].bothPlayers || Controller(i) != player) &&
                        AuraApplies(i, slot, auras[a])) return true;
            }
            return false;
        }

        private bool AuraSwapStats(int slot) => HasAura(slot, AuraKind.SwapStats);

        private int AuraBaseAttack(int slot)
        {
            var auras = cards.Read(slot).card.auras;
            if (auras != null)
                for (int a = 0; a < auras.Count; a++)
                    if (auras[a].kind == AuraKind.CenterBaseAttack && AuraApplies(slot, slot, auras[a]))
                        return auras[a].amount;
            return cards.Read(slot).originalAttack;
        }

        private int AuraAttackBonus(int slot) => AuraBonus(slot, false);

        private int AuraBonus(int slot, bool defense)
        {
            if (!Has(slot) || Zone(slot) != CardZone.Monster || !cards.Read(slot).up) return 0;
            int total = 0;
            int seenNonStackId = 0;
            for (int i = 0; i < Count; i++)
            {
                var card = cards.Read(i).card;
                var auras = card.auras;
                if (auras == null) continue;
                for (int a = 0; a < auras.Count; a++)
                {
                    var aura = auras[a];
                    if (aura.kind != AuraKind.AttackBonus || aura.defense != defense) continue;
                    if (!aura.stack && card.id == seenNonStackId) continue;
                    if (!AuraApplies(i, slot, aura)) continue;
                    int amount = aura.graveFilter != null ? 0 : aura.amount;
                    if (aura.graveFilter != null)
                        for (int g = 0; g < Count; g++)
                            if (cards.Read(g).zone == CardZone.Graveyard && cards[g].player == cards[i].player &&
                                aura.graveFilter.Matches(cards[g].card)) amount += aura.amount;
                    total += amount;
                    if (!aura.stack) seenNonStackId = card.id;
                }
            }
            return total;
        }

        // A continuous effect may treat a face-up monster as another race.
        internal string CurrentRace(int slot)
        {
            for (int i = 0; i < Count; i++)
            {
                var auras = cards.Read(i).card.auras;
                if (auras == null) continue;
                for (int a = 0; a < auras.Count; a++)
                    if (auras[a].kind == AuraKind.ChangeRace && AuraApplies(i, slot, auras[a])) return auras[a].race;
            }
            return cards[slot].card.race;
        }

        // ChangePosition(tc, POS_FACEUP_ATTACK) on a Defense Position monster. A face-down monster is
        // flipped face-up, which raises a flip event. Nothing happens to a monster already in Attack Position.
        internal bool ChangeToFaceUpAttack(int slot, int? finalAttack)
        {
            if (!Has(slot) || Zone(slot) != CardZone.Monster) return false;
            var c = cards[slot];
            if (c.up && !c.defending) return false;
            bool flipped = !c.up;
            c.up = true;
            c.defending = false;
            if (finalAttack.HasValue)
            {
                c.reducedAttack = finalAttack.Value;
                c.reducedTurn = Turn;
            }
            cards[slot] = c;
            if (flipped) BattleEvent(DuelEvent.Flipped, slot);
            return true;
        }

        internal bool SummonToken(int player, int token, bool defense)
        {
            var definition = catalog.GetDefinition(token);
            if (!CanSpecial(player, definition, CardZone.None) || Placement(player, false, false) < 0) return false;
            int slot = EraGenerate(definition, player);
            if (!Move(slot, CardZone.Monster, MoveReason.Summon, forcedDefense: defense ? true : (bool?)null)) return false;
            RecordSummoned(slot);
            return true;
        }

        // Destroys the target and every face-up monster the opponent controlled
        // with ATK at most the target's ATK at resolution. Nothing is destroyed
        // when no opposing monster qualifies.
        internal bool DestroyTargetAndWeakerOpponents(int slot, int player, CardFilter targetFilter)
        {
            // As the reference script: the target need not still be controlled by the player. When
            // the opponent now controls it, it is itself one of the opponent's monsters counted.
            if (!Has(slot) || Zone(slot) != CardZone.Monster || !cards[slot].up) return false;
            if (targetFilter != null && !targetFilter.Matches(cards[slot].card, false, currentAttribute: CurrentAttribute(slot),
                    currentRace: raceChangePresent ? CurrentRace(slot) : null)) return false;
            int attack = Attack(slot), found = 0;
            Span<bool> hit = Count <= 256 ? stackalloc bool[Count] : new bool[Count];
            for (int i = 0; i < Count; i++)
                if (Zone(i) == CardZone.Monster && Controller(i) != player && cards[i].up && Attack(i) <= attack)
                {
                    found++;
                    hit[i] = true;
                }
            if (found == 0) return false;
            moveBatch++;
            Move(slot, CardZone.Graveyard, MoveReason.Destroy);
            for (int i = 0; i < hit.Length; i++)
                if (i != slot && hit[i] && Zone(i) == CardZone.Monster)
                    Move(i, CardZone.Graveyard, MoveReason.Destroy);
            return true;
        }
    }
}
