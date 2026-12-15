namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        private const int WorldId = 15259703;
        private const int KingdomId = 43175858, BookmarkId = 91500017, ComicHandId = 33453260;

        internal bool HasToonWorld(int player)
        {
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && IsToonWorld(i)) return true;
            return false;
        }

        private bool IsToonWorld(int slot) => Zone(slot) == CardZone.BackRow && cards.Read(slot).up &&
            cards.Read(slot).card.tags?.Contains("ToonWorld") == true &&
            (cards.Read(slot).card.id != KingdomId || KingdomActive(slot));

        private bool KingdomActive(int slot)
        {
            if (!ActiveEquipment(slot)) return false;
            foreach (var link in chain)
                if (link.source == slot && link.sourceVersion == cards[slot].revision && link.ability.play)
                    return false;
            return true;
        }

        internal bool IsToonMonster(int slot) => Has(slot) && Zone(slot) == CardZone.Monster &&
            cards.Read(slot).up && (cards.Read(slot).card.tags?.Contains("Toon") == true || ComicHandHost(slot));

        private bool ComicHandHost(int slot)
        {
            foreach (var pair in equipment)
                if (pair.host == slot && cards.Read(pair.equip).card.id == ComicHandId && ActiveEquipment(pair.equip))
                    return true;
            return false;
        }

        private bool EquipComicHand(int source, int target, int player)
        {
            if (!Has(target) || Zone(target) != CardZone.Monster || !cards[target].up ||
                Zone(source) != CardZone.BackRow || !ActiveEquipment(source) ||
                !TransferMonster(target, player)) return false;
            equipment.Add((source, target));
            if (!HasToonWorld(0) && !HasToonWorld(1))
                Move(source, CardZone.Graveyard, MoveReason.Destroy, ruleMove: true);
            return true;
        }

        private void ReleaseComicHand(int host, int player)
        {
            if (Zone(host) == CardZone.Monster && Controller(host) == player && !ComicHandHost(host) &&
                !TransferMonster(host, 1 - player))
                Move(host, CardZone.Graveyard, MoveReason.Move, ruleMove: true);
        }

        private void ToonWorldLeft(bool destroyed)
        {
            bool noWorld = !HasToonWorld(0) && !HasToonWorld(1);
            if (!destroyed && !noWorld) return;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (!c.up) continue;
                if (destroyed && c.zone == CardZone.Monster &&
                    c.card.id is ToonGirl or ToonMermaid or BlueEyesToon or 42386471 or 79875176 &&
                    !HasChange(i, Change.Silence) ||
                    noWorld && c.zone == CardZone.BackRow && c.card.id == ComicHandId &&
                    IsEquip(i) && ActiveEquipment(i))
                    Move(i, CardZone.Graveyard, MoveReason.Destroy, ruleMove: true);
            }
        }

        internal bool CanBanishToonTop(int player, int count)
        {
            foreach (int slot in deck)
            {
                if (Controller(slot) != player) continue;
                if (!CanMove(slot, CardZone.Banished, MoveReason.Banish)) return false;
                if (--count == 0) return true;
            }
            return false;
        }

        internal bool BanishToonTop(int player, int count)
        {
            if (!CanBanishToonTop(player, count)) return false;
            for (int i = 0; count > 0;)
            {
                int slot = deck[i];
                if (Controller(slot) != player) { i++; continue; }
                if (!MoveWithOptions(slot, CardZone.Banished, MoveReason.Banish, -1,
                    false, false, false, true)) return false;
                count--;
            }
            return true;
        }

        // A Kingdom choice covers the entire simultaneous group for its controller.
        // Count on the existing destruction probe before offering the full payment.
        private int kingdomProtected, kingdomPayment, kingdomProbePlayer, bookmarkProtected = -1;

        private void ClearToonProtection()
        {
            kingdomProtected = kingdomPayment = 0;
            bookmarkProtected = -1;
        }

        private bool ToonReplacement(int victim, int source)
        {
            if (!Has(source) || Controller(victim) != Controller(source)) return false;
            switch (cards.Read(source).card.id)
            {
                case KingdomId:
                    return IsToonWorld(source) && IsToonMonster(victim) &&
                        CanBanishToonTop(Controller(source), kingdomPayment > 0 ? kingdomPayment : 1);
                case BookmarkId:
                    return chain.Count != 0 && Zone(source) == CardZone.Graveyard && IsToonWorld(victim) &&
                        CanMove(source, CardZone.Banished, MoveReason.Banish);
                default: return false;
            }
        }

        private bool PayToonReplacement(int victim, int source)
        {
            if (cards[source].card.id == BookmarkId)
            {
                if (!Move(source, CardZone.Banished, MoveReason.Banish)) return false;
                bookmarkProtected = victim;
                return true;
            }
            int player = Controller(source);
            if (!BanishToonTop(player, kingdomPayment > 0 ? kingdomPayment : 1)) return false;
            kingdomProtected |= 1 << player;
            return true;
        }
    }
}
