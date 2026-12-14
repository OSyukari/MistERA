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
            internal bool defending, battleProof;
            internal int entered, changed;
#if DUEL_DIAGNOSTICS
            internal bool stopAttack;
            internal int attackLimit, battleDraw;
#endif
            internal bool special, proper, extraMaterial, procedure;
            internal bool usedFaceUp;
            internal int revivalTurn;
            internal int synchroShieldTurn;
            internal int extraBattleAttackTurn;
            internal int searchTurn, searchPlayer;
            internal int activatedTurn, replacement, replacementRevision, replacementTurn;
            internal bool continuousTrap;
            internal int mirrorCooldown, mirrorTrigger, handMaterials;
            internal int tunerTurn, tbLock;
            internal bool continuousSpell;
            internal bool dogmarraFemale, eraNoMaterial;
            internal int eraCounters;
            internal int hostageTurn, copiedName;
            internal CardsDB.CardInfo eraOriginal;
            internal MachineState machine;
        }
        private struct Modifier
        {
            internal int slot, source;
            internal ModifyAction action;
        }
        private struct Occurrence
        {
            internal int slot, player, revision;
            internal DuelEvent kind;
            internal CardZone to;
            internal CardZone from;
            internal int amount, stamp, batch;
            internal bool wasSet;
            internal int previousPosition, effectPlayer;
            internal int effectId;
            internal bool battle;
            internal bool synchroMaterial, fusionMaterial;
        }
        private readonly CardsDB catalog;
        private int moveBatch;
        private readonly List<Copy> cards;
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
        internal bool FaceUp(int slot) => cards[slot].up;
        public Phase CurrentPhase { get; private set; } = Phase.Main;
        public int Turn { get; private set; } = 1;
        public int Count => cards.Count;
        public bool Finished => life[0] == 0 || life[1] == 0;
        public int Life(int player) => life[player];
        public CardZone Zone(int slot) => cards[slot].zone;
        public int Controller(int slot) => cards[slot].player;
        public int Owner(int slot) => cards[slot].owner;
        public int AttachedTo(int slot) => cards[slot].parent;
        private bool Has(int slot) => (uint)slot < (uint)cards.Count;
        private static bool Field(CardZone zone) => zone == CardZone.Monster || zone == CardZone.BackRow;
        private static bool Public(CardZone zone) => Field(zone) || zone == CardZone.Graveyard ||
            zone == CardZone.Banished || zone == CardZone.Attached;

        public DuelState(CardsDB catalog, int firstLife = 8000, int secondLife = 8000)
        {
            if (firstLife <= 0 || secondLife <= 0) throw new ArgumentOutOfRangeException();
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            life = new[] { firstLife, secondLife };
            cards = new List<Copy>();
            deck = new List<int>();
            events = new List<Occurrence>();
            modifiers = new List<Modifier>();
        }

        private DuelState(DuelState other)
        {
            catalog = other.catalog;
            eraGenders = other.eraGenders;
            hasEra = other.hasEra;
            eraSeats = other.eraSeats;
            goblinBattleEnd = other.goblinBattleEnd;
            machineDamageMask = other.machineDamageMask;
            life = (int[])other.life.Clone();
            cards = new List<Copy>(other.cards);
            deck = new List<int>(other.deck);
            events = new List<Occurrence>(other.events);
            modifiers = new List<Modifier>(other.modifiers);
            ActivePlayer = other.ActivePlayer;
            CurrentPhase = other.CurrentPhase;
            Turn = other.Turn;
#if DUEL_DIAGNOSTICS
            InSecondMain = other.InSecondMain;
#endif
            chain.AddRange(other.chain);
            triggerWindow.AddRange(other.triggerWindow);
            used.UnionWith(other.used);
            resolving = other.resolving;
            cleanup.AddRange(other.cleanup);
            PendingChoice = other.PendingChoice;
            stamp = other.stamp;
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
            forestLock = other.forestLock;
            openingVictim = other.openingVictim;
            openingDecided = other.openingDecided;
            openingProtected = other.openingProtected;
            castleProtected = other.castleProtected;
            interruptedChoice = other.interruptedChoice;
            interruptedAccept = other.interruptedAccept;
            secondMain = other.secondMain;
            xyzBattled = other.xyzBattled;
            boostedXyz = other.boostedXyz;
            monsterActions = other.monsterActions;
            mainMonsterActions = other.mainMonsterActions;
        }
        public DuelState Fork() => new DuelState(this);

        // Scenario setup. The earliest Deck insertion is the next draw.
        public int Add(int id, int owner, CardZone zone, bool faceUp = true)
        {
            if ((uint)owner > 1 || zone <= CardZone.None || zone >= CardZone.Attached || chain.Count != 0)
                throw new ArgumentOutOfRangeException();
            int slot = Count;
            int position = zone == CardZone.Monster ? Placement(owner, false, false) : -1;
            if (zone == CardZone.Monster && position < 0) throw new InvalidOperationException("No free monster zone.");
            cards.Add(new Copy { card = catalog.GetDefinition(id), player = owner, owner = owner, position = position,
                zone = zone, parent = -1, up = faceUp && (Public(zone) || id == Vidolium && zone == CardZone.ExtraDeck),
                originalAttack = catalog.GetDefinition(id).atk, originalDefense = catalog.GetDefinition(id).def,
                proper = zone == CardZone.Monster && catalog.GetDefinition(id).recipe != null });
            EquipmentAdded(slot);
            hasEra |= cards[slot].card.tags?.Contains("E.R.A") == true;
            if (zone == CardZone.Deck) deck.Add(slot);
            return slot;
        }

        public int VisibleId(int viewer, int slot)
        {
            if ((uint)viewer > 1) throw new ArgumentOutOfRangeException(nameof(viewer));
            var c = cards[slot];
            return c.up || (c.player == viewer && c.zone != CardZone.Deck) || DogmarraInspection(viewer, c) ||
                (c.revealed & (1 << viewer)) != 0 ? c.card.id : 0;
        }

        internal bool Reveal(int slot)
        {
            var c = cards[slot];
            c.revealed = 3;
            cards[slot] = c;
            return true;
        }

        internal bool Adjust(int player, int amount)
        {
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
                Move(slot, CardZone.Hand, MoveReason.Move);
                count--;
            }
            return true;
        }

        private int Value(int slot, Change change, int value)
        {
            foreach (var mod in modifiers)
                if (mod.slot == slot && mod.action.change == change)
                    value += change == Change.Attack || change == Change.Defense || change == Change.Level ? mod.action.amount : 1;
            return Math.Max(0, EquipmentValue(slot, change, value) + StrikerModifier(slot, change) +
                XyzBonus(slot, change) + (hasEra ? DogmarraModifier(slot, change) : 0));
        }
        internal int Attack(int slot) => CalculationGain(slot) + (cards[slot].reducedTurn == Turn ?
            cards[slot].reducedAttack : Value(slot, Change.Attack,
                BaseAttack(slot) + PatronBonus(slot) + (hasEra ? MachineAttack(slot) : 0) +
                AuraAttackBonus(slot)));
        internal int Defense(int slot) => Value(slot, Change.Defense,
            AuraSwapStats(slot) ? cards[slot].originalAttack : cards[slot].originalDefense);
        public int? VisibleAttack(int viewer, int slot) => VisibleId(viewer, slot) == 0 ? (int?)null : Attack(slot);
        public int? VisibleDefense(int viewer, int slot) => VisibleId(viewer, slot) == 0 ? (int?)null : Defense(slot);
        private bool HasChange(int slot, Change change) => Value(slot, change, 0) > 0;
        internal bool Modify(int slot, int source, ModifyAction action)
        {
            if (resolving && ImmuneToActivation(slot, source)) return false;
            if (!Field(Zone(slot)) || !cards[slot].up ||
                (action.duration == Duration.WhileSource && (!Field(Zone(source)) || !cards[source].up))) return false;
            modifiers.Add(new Modifier { slot = slot, source = source, action = action });
            return true;
        }

        private bool CanMove(int slot, CardZone to, MoveReason reason, bool battle = false)
            => Has(slot) && Zone(slot) != to && ZoneAction.Valid(Zone(slot), to, reason) &&
                !(reason == MoveReason.Tribute && Zone(slot) == CardZone.Hand && !cards[slot].card.type.Contains("Monster")) &&
                !(Crowned(slot) && (reason == MoveReason.Destroy || reason == MoveReason.Tribute)) &&
                !(deckToHandBlocked && Zone(slot) == CardZone.Deck && to == CardZone.Hand) &&
                !(reason == MoveReason.Destroy && (HasChange(slot, Change.ProtectDestruction) ||
                    !battle && HasAura(slot, AuraKind.ProtectEffectDestroy))) &&
                !(to == CardZone.Banished && HasChange(slot, Change.PreventBanish));

        partial void ChooseArrival(int slot, CardZone from, MoveReason reason, bool byEffectFromExtra);

        internal bool Move(int slot, CardZone to, MoveReason reason, int player = -1, int parent = -1,
            bool procedure = false, bool extraMaterial = false, int position = -1, bool byEffectFromExtra = false,
            bool battle = false, bool synchroMaterial = false, bool fusionMaterial = false, int summonedBy = -1)
        {
            if (to == CardZone.Attached ? !Has(parent) : !CanMove(slot, to, reason, battle)) return false;
            if (resolving && chain.Count > 0 && ImmuneToActivation(slot, chain[chain.Count - 1].source)) return false;
            if (reason == MoveReason.Destroy && cards[slot].replacement != 0 && ReplaceDestruction(slot)) return false;
            if (reason == MoveReason.Destroy && !battle && OpeningReplaces(slot)) return false;
            if (reason == MoveReason.Destroy && MachineProtected(slot, battle)) return false;
            if (reason == MoveReason.Destroy && GoblinShield(slot)) return false;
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
            int summoner = summonedBy >= 0 ? summonedBy : c.card.type == "Token" ? c.owner : player < 0 ? oldPlayer : player;
            if (reason == MoveReason.Summon && !CanSpecial(summoner, c.card, from)) return false;
            if (reason == MoveReason.Summon && !procedure && !byEffectFromExtra && c.card.recipe != null && !c.proper) return false;
            int previousPosition = c.position;
            if (c.card.type == "Token" && Field(from) && !Field(to)) to = CardZone.None;
            if (c.card.recipe != null && (to == CardZone.Deck || to == CardZone.Hand)) to = CardZone.ExtraDeck;
            if (to == from) return false;
            if (to == CardZone.Monster)
            {
                if (position < 0) position = Placement(player < 0 ? oldPlayer : player,
                    procedure || byEffectFromExtra && from == CardZone.ExtraDeck, c.card.linkRating > 0);
                if (position < 0) return false;
            }
            BrandedLeaving(ref c, slot, to, reason, battle);
            c.tunerTurn = c.tbLock = c.handMaterials = 0;
            c.continuousSpell = false;
            c.dogmarraFemale = c.eraNoMaterial = false;
            c.eraCounters = 0;
            c.copiedName = 0;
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
            c.summonedTurn = c.special ? Turn : 0;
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
            if (procedure) c.proper = true;
            if (to == CardZone.ExtraDeck || to == CardZone.Attached) c.proper = false;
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
                previousPosition = previousPosition, battle = battle, synchroMaterial = synchroMaterial,
                fusionMaterial = fusionMaterial,
                effectPlayer = resolving && chain.Count > 0 ? chain[chain.Count - 1].player : -1,
                effectId = resolving && chain.Count > 0 ? cards[chain[chain.Count - 1].source].card.id : 0,
                player = reason == MoveReason.Summon ? summoner : oldPlayer,
                to = to, kind = reason == MoveReason.Destroy ? DuelEvent.Destroyed :
                    reason == MoveReason.Discard ? DuelEvent.Discarded :
                    reason == MoveReason.Summon ? DuelEvent.Special :
                    reason == MoveReason.Normal ? DuelEvent.Summoned :
                    to == CardZone.Hand && from == CardZone.Deck ? DuelEvent.Added : DuelEvent.Moved });
            EquipmentMoved(slot, from);
            if (c.card.id == Vidolium && to == CardZone.BackRow && columns[slot] != 0)
                columns[slot] = 4;
            ChooseArrival(slot, from, reason, byEffectFromExtra);
            WatchMove(slot, from, reason, summoner);
            if (hasEra && to == CardZone.Monster) GoblinPositions(slot);
            if (to != CardZone.Monster)
                for (int i = 0; i < Count; i++)
                    if (cards[i].parent == slot) Move(i, CardZone.Graveyard, MoveReason.Move);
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
                normalUsed = false;
                patronAttackOnly = patronBoost = 0;
                forestLock = 0;
                specialUsed.Clear();
                procedureUsed.Clear();
                for (int i = restrictions.Count - 1; i >= 0; i--)
                {
                    var restriction = restrictions[i];
                    if (!restriction.rule.whileSource || !StillHere(restriction.source, restriction.revision))
                        restrictions.RemoveAt(i);
                }
                modifiers.RemoveAll(m => m.action.duration == Duration.Turn);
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
            if (hasEra && phase == Phase.End) DogmarraEnd();
        }

        private FusionAction PendingFusionAction => PendingChoice && chain.Count > 0
            && chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step] is FusionAction f ? f : null;

        private bool MaterialValid(int player, int summon, int slot, MaterialRecipe recipe, bool recycle = false,
            bool banish = false, bool useDeck = false, bool recycleFieldBanished = false)
        {
            if (recipe.kind == MaterialKind.Fusion && Has(slot) && cards[slot].card.id == 38811586) return false;
            if (Has(slot) && (cards[slot].eraNoMaterial || cards[slot].machine.noMaterialTurn == Turn)) return false;
            if (Has(slot) && MachineFusionMaterial(player, summon, slot, recipe, out bool valid)) return valid;
            if (DogmarraFusion(out int source)) return DogmarraMaterial(slot, source, recipe);
            if (AlbazResolving(out int albaz)) return AlbazMaterial(player, albaz, slot, recipe);
            if (!Has(slot) || slot == summon || Controller(slot) != player || Crowned(slot)) return false;
            if (recipe.contact && chain.Count == 0)
                return Field(Zone(slot)) && !cards[slot].banishOnLeave && cards[slot].card.id != Vidolium &&
                    recipe.Accepts(cards[slot].card);
            if (banish)
                return (Zone(slot) == CardZone.Hand || Zone(slot) == CardZone.Monster || Zone(slot) == CardZone.Graveyard) &&
                    cards[slot].card.type != "Token" && CanMove(slot, CardZone.Banished, MoveReason.Banish) &&
                    !ImmuneToActivation(slot, chain.Count == 0 ? -1 : chain[chain.Count - 1].source) &&
                    recipe.Accepts(cards[slot].card, Level(slot));
            if (recycleFieldBanished)
                return ((Zone(slot) == CardZone.Monster && cards[slot].up) || Zone(slot) == CardZone.Graveyard ||
                    (Zone(slot) == CardZone.Banished && cards[slot].up)) &&
                    cards[slot].card.type != "Token" && recipe.Accepts(cards[slot].card, Level(slot));
            return
                (recycle ? Zone(slot) == CardZone.Graveyard : (Zone(slot) == CardZone.Monster && cards[slot].up) ||
                    (recipe.kind == MaterialKind.Fusion && (Zone(slot) == CardZone.Hand ||
                        (useDeck && Zone(slot) == CardZone.Deck)))) &&
                recipe.Accepts(cards[slot].card, Level(slot), IsTuner(slot));
        }

        private bool HasFusionGroup(int player, int summon, bool recycle, bool synchro = false, bool banish = false,
            bool link = false, bool useDeck = false, bool recycleFieldBanished = false)
        {
            var recipe = cards[summon].card.recipe;
            if (recipe?.kind != (link ? MaterialKind.Link : synchro ? MaterialKind.Synchro : MaterialKind.Fusion) || recipe.min > Count ||
                !CanSpecial(player, cards[summon].card, CardZone.ExtraDeck)) return false;
            var group = new List<CardsDB.CardInfo>(recipe.min);
            var slots = new List<int>(recipe.min);
            bool Search(int start)
            {
                if (!recipe.CheckOutsideHand(this, slots)) return false;
                if (group.Count >= recipe.min && recipe.Matches(group, this, slots) && Placement(player, true, link, slots) >= 0) return true;
                if (group.Count >= recipe.max || Count - start + group.Count < recipe.min) return false;
                for (int i = start; i < Count; i++)
                {
                    if (!MaterialValid(player, summon, i, recipe, recycle, banish, useDeck, recycleFieldBanished)) continue;
                    group.Add(cards[i].card);
                    slots.Add(i);
                    if (Search(i + 1)) return true;
                    group.RemoveAt(group.Count - 1);
                    slots.RemoveAt(slots.Count - 1);
                }
                return false;
            }
            return Search(0);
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
            bool recycle = fusion != null && fusion.recycleGrave;
            bool banish = fusion != null && fusion.banishMaterials;
            bool useDeck = fusion != null && fusion.useDeck;
            bool recycleFB = fusion != null && fusion.recycleFieldBanished;
            for (int i = 0; i < Count; i++)
                if (chain.Count == 0 && CanOverlay(player, summon, i) ||
                    MaterialValid(player, summon, i, cards[summon].card.recipe, recycle, banish, useDeck, recycleFB))
                    result.Add(i);
        }

        private bool CanStartSummon(int player, int summon) => !Finished && chain.Count == 0 &&
            ActivePlayer == player && CurrentPhase == Phase.Main && Has(summon) && Controller(summon) == player &&
            Zone(summon) == CardZone.ExtraDeck && cards[summon].card.recipe != null &&
            cards[summon].card.id != 59650 && cards[summon].card.id != 59652 &&
            (cards[summon].card.recipe.kind != MaterialKind.Fusion || cards[summon].card.recipe.contact ||
                MachineFusion(summon)) &&
            CanSpecial(player, cards[summon].card, CardZone.ExtraDeck) &&
            (cards[summon].card.id == 59655 || !procedureUsed.Contains((player, cards[summon].card.id)));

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
            if (slots == null || cards[summon].card.id == 59650 || cards[summon].card.id == 59652) return false;
            var recipe = cards[summon].card.recipe;
            if (slots.Count < recipe.min || slots.Count > recipe.max) return false;
            var selection = new List<CardsDB.CardInfo>(slots.Count);
            bool extra = false;
            bool touchedDeck = recycle || recycleFieldBanished;
            int handCount = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!MaterialValid(player, summon, slots[i], recipe, recycle, banish, useDeck, recycleFieldBanished)) return false;
                extra |= cards[slots[i]].card.recipe != null;
                if (Zone(slots[i]) == CardZone.Deck) touchedDeck = true;
                if (Zone(slots[i]) == CardZone.Hand) handCount++;
                for (int j = 0; j < i; j++) if (slots[i] == slots[j]) return false;
                selection.Add(cards[slots[i]].card);
            }
            if (!recipe.Matches(selection, this, slots)) return false;
            int destination = Placement(player, true, recipe.kind == MaterialKind.Link, slots, position);
            if (destination < 0) return false;
            if (!resolving) events.Clear();
            bool toDeck = recycle || recycleFieldBanished;
            moveBatch++;
            for (int i = 0; i < slots.Count; i++)
                Move(slots[i], banish ? CardZone.Banished : toDeck ? CardZone.Deck : recipe.MaterialDestination,
                    banish ? MoveReason.Banish : MoveReason.Move, -1,
                    recipe.MaterialDestination == CardZone.Attached ? summon : -1,
                    synchroMaterial: recipe.kind == MaterialKind.Synchro,
                    fusionMaterial: recipe.kind == MaterialKind.Fusion);
            if (touchedDeck) Shuffle(player);
            moveBatch++;
            if (!Move(summon, CardZone.Monster, MoveReason.Summon, procedure: true, extraMaterial: extra,
                position: destination)) return false;
            var summoned = cards[summon];
            summoned.handMaterials = handCount;
            cards[summon] = summoned;
            return true;
        }

        internal bool MoveWithOptions(int slot, CardZone to, MoveReason reason, int controller,
            bool fromExtra, bool revealToOpponent, bool banishOnLeave, bool faceDown)
        {
            if (!Move(slot, to, reason, controller, byEffectFromExtra: fromExtra)) return false;
            if (revealToOpponent && !Reveal(slot)) return false;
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
            for (int i = 0; i < Count; i++)
                if (Matches(query, player, source, i, false))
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
                var c = cards[i];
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

        private bool AuraApplies(int src, int slot, CardAura aura)
        {
            var s = cards[src];
            if (s.zone != aura.sourceZone || !s.up) return false;
            if (aura.sourceZone == CardZone.BackRow ? !ActiveEquipment(src) :
                HasChange(src, Change.Silence) || ColumnMuted(src) || Doomed(src)) return false;
            if (aura.requireSourcePoints && !PointsToMonster(src)) return false;
            if (aura.minDistinctBanished > 0 && !HasDistinctBanished(s.player, aura.minDistinctBanished, aura.banishedFilter)) return false;

            var t = cards[slot];
            if (t.zone != CardZone.Monster || !t.up) return false;
            if (aura.targetSide == Side.Mine && t.player != s.player) return false;
            if (aura.targetSide == Side.Opponent && t.player == s.player) return false;
            if (aura.targetCenter && MonsterPosition(slot) != 2) return false;
            if (aura.targetPointer && !PointsAt(slot, src)) return false;
            if (aura.targetNonNormalNonLink && (t.card.linkRating > 0 || t.card.type == "Normal Monster" || t.card.type == "Token")) return false;
            if (aura.targetFilter != null && !aura.targetFilter.Matches(t.card)) return false;
            if (aura.targetAnyOf != null && aura.targetAnyOf.Count > 0)
            {
                bool matched = false;
                for (int k = 0; k < aura.targetAnyOf.Count; k++)
                    if (aura.targetAnyOf[k].Matches(t.card)) { matched = true; break; }
                if (!matched) return false;
            }
            return true;
        }

        private bool HasAura(int slot, AuraKind kind, int sourcePlayer = -1)
        {
            if (!Has(slot) || Zone(slot) != CardZone.Monster || !cards[slot].up) return false;
            for (int i = 0; i < Count; i++)
            {
                if (sourcePlayer >= 0 && Controller(i) != sourcePlayer) continue;
                var auras = cards[i].card.auras;
                if (auras == null) continue;
                for (int a = 0; a < auras.Count; a++)
                    if (auras[a].kind == kind && AuraApplies(i, slot, auras[a])) return true;
            }
            return false;
        }

        private bool AuraSwapStats(int slot) => HasAura(slot, AuraKind.SwapStats);

        private int AuraBaseAttack(int slot)
        {
            var auras = cards[slot].card.auras;
            if (auras != null)
                for (int a = 0; a < auras.Count; a++)
                    if (auras[a].kind == AuraKind.CenterBaseAttack && AuraApplies(slot, slot, auras[a]))
                        return auras[a].amount;
            return cards[slot].originalAttack;
        }

        private int AuraAttackBonus(int slot)
        {
            if (!Has(slot) || Zone(slot) != CardZone.Monster || !cards[slot].up) return 0;
            int total = 0;
            int seenNonStackId = 0;
            for (int i = 0; i < Count; i++)
            {
                var auras = cards[i].card.auras;
                if (auras == null) continue;
                for (int a = 0; a < auras.Count; a++)
                {
                    var aura = auras[a];
                    if (aura.kind != AuraKind.AttackBonus) continue;
                    if (!aura.stack && cards[i].card.id == seenNonStackId) continue;
                    if (!AuraApplies(i, slot, aura)) continue;
                    total += aura.amount;
                    if (!aura.stack) seenNonStackId = cards[i].card.id;
                }
            }
            return total;
        }
    }
}
