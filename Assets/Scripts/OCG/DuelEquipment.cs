using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    [Serializable]
    public sealed class EquipmentSpec
    {
        public int attack, attackPerRating, opponentAttack;
        public bool piercing, protectTarget;
        public string levelTag;
        public int perLevel, perControlled;
    }

    [Serializable]
    public sealed class EquipAction : CardAction
    {
        public bool revivedTarget;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (revivedTarget && (use != Use.Target || !ifSuccess))
                throw new JsonSerializationException("Equip after revival requires a successful target step.");
        }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.Equip(source, slot, player);
    }

    [Serializable]
    public sealed class TemporaryAction : CardAction
    {
        public bool pair;
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            if (pair && (use != Use.Target || ability.secondTarget == null))
                throw new JsonSerializationException("Paired temporary removal requires a target.");
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.TemporarilyBanish(slot, pair);
    }

    [Serializable]
    public sealed class ColumnAction : DuelAction
    {
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index) { }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.MuteColumn(source);
    }

    [Serializable]
    public sealed class SilenceGroupAction : DuelAction
    {
        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index) { }
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.SilenceSelected(source);
    }

    public sealed partial class DuelState
    {
        private readonly List<(int equip, int host)> equipment = new List<(int, int)>();
        private readonly List<(int slot, int revision, int player, bool special)> returning =
            new List<(int, int, int, bool)>();
        private readonly List<int> columns = new List<int>();
        private int mutedColumns, directBlocks;
        private static readonly ModifyAction turnSilence = new ModifyAction { change = Change.Silence };

        private void CopyEquipment(DuelState other)
        {
            equipment.AddRange(other.equipment);
            returning.AddRange(other.returning);
            columns.AddRange(other.columns);
            mutedColumns = other.mutedColumns;
            directBlocks = other.directBlocks;
        }

        // Column indices use one shared physical perspective. Opposing cards in the
        // same column share an index regardless of each controller's own ordering.
        public int Column(int slot) => columns[slot];

        // Column five is reserved for the Field Zone, including Set Field Spells.
        public const int FieldColumn = 5;
        private bool IsFieldSpell(int slot) => cards[slot].card.race == "Field" &&
            cards[slot].card.type == "Spell Card";
        private bool CanPlaceSpellTrap(int player, int slot) => IsFieldSpell(slot) || HasBackRowSpace(player);
        private int BackRowColumn(int slot) => Zone(slot) != CardZone.BackRow ? -1 :
            IsFieldSpell(slot) ? FieldColumn : FreeColumn(Controller(slot));
        private int FieldSpellAt(int player)
        {
            for (int i = 0; i < columns.Count; i++)
                if (columns[i] == FieldColumn && Controller(i) == player) return i;
            return -1;
        }

        public bool PlaceColumn(int slot, int column)
        {
            if (ChainCount != 0 || !Has(slot) || Zone(slot) != CardZone.BackRow || IsFieldSpell(slot) ||
                cards[slot].card.id == Vidolium && column != 0 && column != 4 ||
                (uint)column >= 5 || !ColumnFree(Controller(slot), column, slot)) return false;
            columns[slot] = column;
            return true;
        }

        private bool ColumnFree(int player, int column, int except = -1)
        {
            for (int i = 0; i < columns.Count; i++)
                if (i != except && columns[i] == column && Controller(i) == player) return false;
            return true;
        }

        private int FreeColumn(int player)
        {
            for (int i = 0; i < 5; i++)
                if (ColumnFree(player, i)) return i;
            return -1;
        }

        private bool HasBackRowSpace(int player) => FreeColumn(player) >= 0;
        private void EquipmentAdded(int slot)
            => columns.Add(BackRowColumn(slot));

        private void EquipmentMoved(int slot, CardZone from, bool destroyed = false)
        {
            columns[slot] = BackRowColumn(slot);
            if (from == CardZone.BackRow)
            {
                for (int i = equipment.Count - 1; i >= 0; i--)
                    if (equipment[i].equip == slot)
                    {
                        int host = equipment[i].host;
                        equipment.RemoveAt(i);
                        if (cards[slot].card.id == ComicHandId)
                        {
                            ReleaseComicHand(host, Controller(slot));
                            break;
                        }
                    }
            }
            if (from != CardZone.Monster) return;
            for (int i = equipment.Count - 1; i >= 0; i--)
            {
                var binding = equipment[i];
                if (binding.host != slot) continue;
                equipment.RemoveAt(i);
                // Losing the equipped monster is a rule cleanup, not effect destruction.
                int before = events.Count;
                if (Move(binding.equip, CardZone.Graveyard, MoveReason.Move) && destroyed)
                {
                    var occurrence = events[before];
                    occurrence.lostDestroyedHost = true;
                    events[before] = occurrence;
                }
            }
        }

        public int EquippedTo(int slot)
        {
            foreach (var binding in equipment)
                if (binding.equip == slot) return binding.host;
            return -1;
        }

        private bool IsEquip(int slot) => EquippedTo(slot) >= 0;

        internal bool Equip(int source, int target, int player)
        {
            if (Has(source) && cards[source].card.id == ComicHandId)
                return EquipComicHand(source, target, player);
            if (!Has(target) || !Has(source) || source == target || !HasBackRowSpace(player) ||
                Zone(target) != CardZone.Monster || Controller(target) != player || !cards[target].up ||
                (Zone(source) != CardZone.Monster && Zone(source) != CardZone.Graveyard) ||
                Controller(source) != player || !cards[source].up || cards[source].card.equipment == null)
                return false;
            var link = chain[chain.Count - 1];
            if (!StillHere(source, link.sourceVersion) ||
                !Move(source, CardZone.BackRow, MoveReason.Move, player)) return false;
            equipment.Add((source, target));
            return true;
        }

        private int EquippedRating(int slot)
        {
            int result = 0;
            foreach (var binding in equipment)
                if (binding.host == slot && cards[binding.equip].up)
                    result += cards[binding.equip].card.linkRating;
            return result;
        }

        private bool ActiveEquipment(int slot)
            => cards[slot].up && !ColumnMuted(slot) && !HasChange(slot, Change.Silence);

        private int EquipmentValue(int slot, Change change, int value)
        {
            if (cards[slot].card.id == 59651 && (change == Change.Attack || change == Change.Defense) &&
                !HasChange(slot, Change.Silence))
                foreach (var pair in equipment)
                    if (pair.host == slot && cards[pair.equip].card.type.Contains("Monster"))
                        value += change == Change.Attack ? cards[pair.equip].originalAttack : cards[pair.equip].originalDefense;
            if (change != Change.Attack || Zone(slot) != CardZone.Monster) return value;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.zone != CardZone.Monster || !c.up || c.player == Controller(slot) ||
                    c.card.equipment == null || c.card.equipment.opponentAttack == 0) continue;
                if (!HasChange(i, Change.Silence)) value += c.card.equipment.opponentAttack;
            }
            foreach (var binding in equipment)
            {
                if (binding.host != slot || !ActiveEquipment(binding.equip)) continue;
                var effect = cards[binding.equip].card.equipment;
                if (effect == null) continue;
                if (effect.levelTag != null) value += DogmaEquipValue(binding.equip, slot, effect);
                value += effect.attack;
                if (effect.attackPerRating != 0) value += effect.attackPerRating * EquippedRating(slot);
            }
            return value;
        }

        public bool Pierces(int slot)
        {
            if (Has(slot) && ActiveId(Controller(slot), 39775) && EraGender(slot) == "Female") return true;
            if (Has(slot) && HasAura(slot, AuraKind.Piercing)) return true;
            if (Has(slot) && Zone(slot) == CardZone.Monster &&
                CenterEffect(Controller(slot), Pentestag, CardZone.Monster) && Linked(slot)) return true;
            foreach (var binding in equipment)
                if (binding.host == slot && cards[binding.equip].card.equipment?.piercing == true &&
                    ActiveEquipment(binding.equip)) return true;
            return false;
        }

        private bool CanTarget(int player, int slot)
        {
            if (HasAura(slot, AuraKind.PreventOpponentTarget, 1 - player)) return false;
            if (Controller(slot) == player && (Field(Zone(slot)) || Zone(slot) == CardZone.Graveyard ||
                Zone(slot) == CardZone.Banished) && ActiveId(1 - player, 85065943)) return false;
            if (Controller(slot) == player) return true;
            if (GoblinGuarded(slot)) return false;
            if (Zone(slot) == CardZone.Monster && cards[slot].up &&
                (cards[slot].card.id == 38811586 || cards[slot].card.id == 85065943 || cards[slot].card.id == CrimsonLubellion) &&
                !HasChange(slot, Change.Silence)) return false;
            foreach (var binding in equipment)
                if (binding.host == slot && cards[binding.equip].card.equipment?.protectTarget == true &&
                    ActiveEquipment(binding.equip)) return false;
            return true;
        }

        private bool CanSilence(int slot)
        {
            if (!Has(slot) || !Field(Zone(slot)) || !cards[slot].up ||
                HasChange(slot, Change.Silence) || ColumnMuted(slot)) return false;
            if (Zone(slot) == CardZone.BackRow) return true;
            var type = cards[slot].card.type;
            return type != "Normal Monster" && type != "Token";
        }

        private void CollectSilenceChoices(int source, List<int> result)
        {
            result.Clear();
            if (EquippedRating(source) <= 0) return;
            for (int i = 0; i < Count; i++)
                if (CanSilence(i)) result.Add(i);
        }

        private bool LegalSilence(int source, IReadOnlyList<int> slots)
        {
            if (slots == null || slots.Count == 0 || slots.Count > EquippedRating(source)) return false;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!CanSilence(slots[i])) return false;
                for (int j = 0; j < i; j++) if (slots[i] == slots[j]) return false;
            }
            return true;
        }

        internal bool SilenceSelected(int source)
        {
            if (!StillHere(source, chain[chain.Count - 1].sourceVersion) ||
                !LegalSilence(source, groupChoice)) return false;
            for (int i = 0; i < groupChoice.Count; i++)
            {
                int slot = groupChoice[i];
                Modify(slot, source, turnSilence);
                for (int j = 0; j < chain.Count - 1; j++)
                {
                    var earlier = chain[j];
                    if (earlier.source != slot || !StillHere(slot, earlier.sourceVersion)) continue;
                    earlier.effectNegated = true;
                    chain[j] = earlier;
                }
            }
            return true;
        }

        private bool ColumnMuted(int slot)
            => Zone(slot) == CardZone.BackRow && columns[slot] >= 0 && (mutedColumns & (1 << columns[slot])) != 0;

        internal bool MuteColumn(int source)
        {
            var link = chain[chain.Count - 1];
            if (!link.wasSet || !StillHere(source, link.sourceVersion) || Zone(source) != CardZone.BackRow ||
                columns[source] < 0) return false;
            mutedColumns |= 1 << columns[source];
            return true;
        }

        internal void BlockDirect(int player) => directBlocks |= 1 << player;
        public bool CanAttackDirectly(int player) => (uint)player < 2 && (directBlocks & (1 << player)) == 0;

        private bool CanTemporarilyBanish(int slot)
            => Has(slot) && Zone(slot) == CardZone.Monster && CanMove(slot, CardZone.Banished, MoveReason.Banish);

        private void RemoveUntilEnd(int slot)
        {
            int controller = Controller(slot);
            bool special = cards[slot].special;
            if (Move(slot, CardZone.Banished, MoveReason.Banish) && Zone(slot) == CardZone.Banished)
                returning.Add((slot, cards[slot].revision, controller, special));
        }

        internal bool TemporarilyBanish(int slot, bool pair)
        {
            if (!CanTemporarilyBanish(slot)) return false;
            if (pair)
            {
                var link = chain[chain.Count - 1];
                if (slot == link.secondTarget || !StillHere(link.secondTarget, link.secondVersion) ||
                    !CanTemporarilyBanish(link.secondTarget)) return false;
                RemoveUntilEnd(link.secondTarget);
            }
            RemoveUntilEnd(slot);
            return true;
        }

        private void EquipmentPhase(bool nextTurn)
        {
            if (CurrentPhase == Phase.End || nextTurn)
            {
                foreach (var entry in returning)
                {
                    if (!StillHere(entry.slot, entry.revision) || Zone(entry.slot) != CardZone.Banished) continue;
                    if (!Move(entry.slot, CardZone.Monster, MoveReason.Move, entry.player))
                    {
                        Move(entry.slot, CardZone.Graveyard, MoveReason.Move);
                        continue;
                    }
                    var copy = cards[entry.slot];
                    copy.special = entry.special;
                    cards[entry.slot] = copy;
                }
                returning.Clear();
            }
            if (nextTurn) mutedColumns = directBlocks = 0;
        }
    }
}
