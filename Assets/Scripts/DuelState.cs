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
            internal int position;
#if DUEL_DIAGNOSTICS
            internal bool defending, battleProof, stopAttack;
            internal int entered, changed, attackLimit, battleDraw;
#endif
            internal bool special, proper, extraMaterial, procedure;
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
            internal int amount, stamp;
            internal bool wasSet;
        }
        private readonly CardsDB catalog;
        private readonly List<Copy> cards;
        private readonly List<int> deck;
        private readonly List<Modifier> modifiers;
        private readonly List<Occurrence> events;
        private readonly int[] life;
        public int ActivePlayer { get; private set; }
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
            CopyWatch(other);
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
                zone = zone, parent = -1, up = faceUp && Public(zone),
                originalAttack = catalog.GetDefinition(id).atk, originalDefense = catalog.GetDefinition(id).def,
                proper = zone == CardZone.Monster && catalog.GetDefinition(id).recipe != null });
            EquipmentAdded(slot);
            if (zone == CardZone.Deck) deck.Add(slot);
            return slot;
        }

        public int VisibleId(int viewer, int slot)
        {
            if ((uint)viewer > 1) throw new ArgumentOutOfRangeException(nameof(viewer));
            var c = cards[slot];
            return c.up || (c.player == viewer && c.zone != CardZone.Deck) ||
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
                    value += change == Change.Attack || change == Change.Defense ? mod.action.amount : 1;
            return Math.Max(0, EquipmentValue(slot, change, value));
        }
        internal int Attack(int slot) => Value(slot, Change.Attack, cards[slot].originalAttack);
        internal int Defense(int slot) => Value(slot, Change.Defense, cards[slot].originalDefense);
        public int? VisibleAttack(int viewer, int slot) => VisibleId(viewer, slot) == 0 ? (int?)null : Attack(slot);
        public int? VisibleDefense(int viewer, int slot) => VisibleId(viewer, slot) == 0 ? (int?)null : Defense(slot);
        private bool HasChange(int slot, Change change) => Value(slot, change, 0) > 0;
        internal bool Modify(int slot, int source, ModifyAction action)
        {
            if (!Field(Zone(slot)) || !cards[slot].up ||
                (action.duration == Duration.WhileSource && (!Field(Zone(source)) || !cards[source].up))) return false;
            modifiers.Add(new Modifier { slot = slot, source = source, action = action });
            return true;
        }

        private bool CanMove(int slot, CardZone to, MoveReason reason)
            => Has(slot) && Zone(slot) != to && ZoneAction.Valid(Zone(slot), to, reason) &&
                !(reason == MoveReason.Destroy && HasChange(slot, Change.ProtectDestruction)) &&
                !(to == CardZone.Banished && HasChange(slot, Change.PreventBanish));

        internal bool Move(int slot, CardZone to, MoveReason reason, int player = -1, int parent = -1,
            bool procedure = false, bool extraMaterial = false, int position = -1)
        {
            if (to == CardZone.Attached ? !Has(parent) : !CanMove(slot, to, reason)) return false;
            var c = cards[slot];
            int oldPlayer = c.player;
            var from = c.zone;
            bool wasSet = Field(from) && !c.up;
            int summoner = c.card.type == "Token" ? c.owner : player < 0 ? oldPlayer : player;
            if (reason == MoveReason.Summon && !CanSpecial(summoner, c.card, from)) return false;
            if (reason == MoveReason.Summon && !procedure && c.card.recipe != null && !c.proper) return false;
            if (c.card.type == "Token" && Field(from) && !Field(to)) to = CardZone.None;
            if (c.card.recipe != null && (to == CardZone.Deck || to == CardZone.Hand)) to = CardZone.ExtraDeck;
            if (to == from) return false;
            if (to == CardZone.Monster)
            {
                if (position < 0) position = Placement(player < 0 ? oldPlayer : player, procedure, c.card.linkRating > 0);
                if (position < 0) return false;
            }
            c.position = position;
            if (c.zone == CardZone.Deck) deck.Remove(slot);
            if (to == CardZone.Deck) deck.Add(slot);
            c.player = Field(to) ? (player < 0 ? c.player : player) : c.owner;
            c.zone = to;
            c.parent = parent;
            c.revision++;
            c.revealed = 0;
            c.up = Public(to) && reason != MoveReason.Set;
            c.movedAt = ++stamp;
            c.setTurn = reason == MoveReason.Set ? Turn : 0;
            c.procedure = procedure;
            c.extraMaterial = extraMaterial;
            c.special = reason == MoveReason.Summon;
#if DUEL_DIAGNOSTICS
            if (to == CardZone.Monster)
            {
                c.entered = Turn;
                c.changed = 0;
                // A temporary return preserves its previous battle position.
                if (reason != MoveReason.Move || from != CardZone.Banished)
                    c.defending = c.special && c.card.linkRating == 0;
            }
#endif
            if (procedure) c.proper = true;
            if (to == CardZone.ExtraDeck || to == CardZone.Attached) c.proper = false;
            if (c.special && c.card.onceSpecial) specialUsed.Add((c.player, c.card.id));
            if (procedure && c.card.onceProcedure) procedureUsed.Add((c.player, c.card.id));
            cards[slot] = c;
            for (int i = modifiers.Count - 1; i >= 0; i--)
            {
                var m = modifiers[i];
                if (m.slot == slot || (m.action.duration == Duration.WhileSource && m.source == slot))
                    modifiers.RemoveAt(i);
            }
            events.Add(new Occurrence { slot = slot, revision = c.revision, from = from, stamp = stamp, wasSet = wasSet,
                player = reason == MoveReason.Summon ? summoner : oldPlayer,
                to = to, kind = reason == MoveReason.Destroy ? DuelEvent.Destroyed :
                    reason == MoveReason.Discard ? DuelEvent.Discarded :
                    reason == MoveReason.Summon ? DuelEvent.Special :
                    reason == MoveReason.Normal ? DuelEvent.Summoned :
                    to == CardZone.Hand && from == CardZone.Deck ? DuelEvent.Added : DuelEvent.Moved });
            EquipmentMoved(slot, from);
            WatchMove(slot, from, reason);
            if (to != CardZone.Monster)
                for (int i = 0; i < Count; i++)
                    if (cards[i].parent == slot) Move(i, CardZone.Graveyard, MoveReason.Move);
            return true;
        }

        public void BeginPhase(Phase phase, bool nextTurn = false)
        {
            if (phase == Phase.Any || chain.Count != 0 || Finished) throw new InvalidOperationException();
            if (nextTurn)
            {
                Turn++;
                ActivePlayer = 1 - ActivePlayer;
                used.Clear();
                normalUsed = false;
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
            CurrentPhase = phase;
            events.Clear();
            events.Add(new Occurrence { slot = -1, player = ActivePlayer, kind = DuelEvent.PhaseStart });
            EquipmentPhase(nextTurn);
            WatchPhase(nextTurn);
        }

        private bool MaterialValid(int player, int summon, int slot, MaterialRecipe recipe, bool recycle = false)
        {
            return Has(slot) && slot != summon && Controller(slot) == player &&
                (recycle ? Zone(slot) == CardZone.Graveyard : (Zone(slot) == CardZone.Monster && cards[slot].up) ||
                    (recipe.kind == MaterialKind.Fusion && Zone(slot) == CardZone.Hand)) &&
                recipe.Accepts(cards[slot].card);
        }

        private bool HasFusionGroup(int player, int summon, bool recycle)
        {
            var recipe = cards[summon].card.recipe;
            if (recipe?.kind != MaterialKind.Fusion || recipe.min > Count ||
                !CanSpecial(player, cards[summon].card, CardZone.ExtraDeck)) return false;
            var group = new List<CardsDB.CardInfo>(recipe.min);
            var slots = new List<int>(recipe.min);
            bool Search(int start)
            {
                if (group.Count >= recipe.min && recipe.Matches(group) && Placement(player, true, false, slots) >= 0) return true;
                if (group.Count >= recipe.max || Count - start + group.Count < recipe.min) return false;
                for (int i = start; i < Count; i++)
                {
                    if (!MaterialValid(player, summon, i, recipe, recycle)) continue;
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
            if (!CanStartSummon(player, summon) && !PendingFusion(player, summon)) return;
            bool recycle = PendingChoice && chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step]
                is FusionAction { recycleGrave: true };
            for (int i = 0; i < Count; i++)
                if (MaterialValid(player, summon, i, cards[summon].card.recipe, recycle)) result.Add(i);
        }

        private bool CanStartSummon(int player, int summon) => !Finished && chain.Count == 0 &&
            ActivePlayer == player && CurrentPhase == Phase.Main && Has(summon) && Controller(summon) == player &&
            Zone(summon) == CardZone.ExtraDeck && cards[summon].card.recipe != null &&
            cards[summon].card.recipe.kind != MaterialKind.Fusion &&
            CanSpecial(player, cards[summon].card, CardZone.ExtraDeck) &&
            !procedureUsed.Contains((player, cards[summon].card.id));

        public bool TrySummon(int player, int summon, IReadOnlyList<int> slots, int position = -1)
        {
            return CanStartSummon(player, summon) && SummonGroup(player, summon, slots, position: position);
        }

        private bool SummonGroup(int player, int summon, IReadOnlyList<int> slots, bool recycle = false, int position = -1)
        {
            if (slots == null) return false;
            var recipe = cards[summon].card.recipe;
            if (slots.Count < recipe.min || slots.Count > recipe.max) return false;
            var selection = new List<CardsDB.CardInfo>(slots.Count);
            bool extra = false;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!MaterialValid(player, summon, slots[i], recipe, recycle)) return false;
                extra |= cards[slots[i]].card.recipe != null;
                for (int j = 0; j < i; j++) if (slots[i] == slots[j]) return false;
                selection.Add(cards[slots[i]].card);
            }
            if (!recipe.Matches(selection)) return false;
            int destination = Placement(player, true, recipe.kind == MaterialKind.Link, slots, position);
            if (destination < 0) return false;
            if (!resolving) events.Clear();
            for (int i = 0; i < slots.Count; i++)
                Move(slots[i], recycle ? CardZone.Deck : recipe.MaterialDestination, MoveReason.Move, -1,
                    recipe.MaterialDestination == CardZone.Attached ? summon : -1);
            if (recycle) Shuffle(player);
            return Move(summon, CardZone.Monster, MoveReason.Summon, procedure: true, extraMaterial: extra,
                position: destination);
        }
    }
}
