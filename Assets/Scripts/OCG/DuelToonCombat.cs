namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        private const int ToonSoldier = 28711704, ToonGirl = 90960358, ToonGeminiElf = 42386471,
            ToonMermaid = 65458948, BlueEyesToon = 53183600;

        private bool GeminiDamage(int player, ref Occurrence damage)
        {
            if (damage.kind != DuelEvent.BattleDamage || damage.player == player) return false;
            // BattleDamage normally identifies the attacker for battle-wide triggers.
            // This trigger instead needs the monster that dealt the damage.
            bool counterDamage = CurrentDamageStep == DamageStep.AfterCalculation
                ? battleResult.opposing > battleResult.attack : damage.player == ActivePlayer;
            if (counterDamage)
            {
                damage.slot = defending;
                damage.revision = defendRevision;
            }
            return true;
        }

        private bool GeminiHand(int player, bool discard)
        {
            int selected = -1, seen = 0;
            for (int i = 0; i < Count; i++)
            {
                if (Zone(i) != CardZone.Hand || Controller(i) == player) continue;
                if (!discard) return true;
                // Sample hidden slots uniformly without inspecting or exposing their identities.
                if (RandomIndex(++seen) == 0) selected = i;
            }
            return selected >= 0 && Move(selected, CardZone.Graveyard, MoveReason.Discard);
        }

        private int ToonGirlBonus(int slot)
        {
            ref readonly var c = ref cards.Read(slot);
            if (c.card.id != ToonGirl || c.zone != CardZone.Monster || !c.up ||
                HasChange(slot, Change.Silence)) return 0;
            int bonus = 0;
            for (int i = 0; i < Count; i++)
                if (Zone(i) == CardZone.Graveyard && CurrentNameId(i) is 46986414 or 30208479)
                    bonus += 300;
            return bonus;
        }

        // A direct attack through opposing monsters is a separate permission from
        // the normal direct attack against an empty field.
        private bool ToonAttackAllowed(int attacker, int defender, out bool direct, out int cost)
        {
            direct = false;
            cost = 0;
            ref readonly var c = ref cards.Read(attacker);
            bool classic = false, modern = false;
            switch (c.card.id)
            {
                case ToonMermaid:
                case BlueEyesToon:
                case ToonGirl:
                    classic = !HasChange(attacker, Change.Silence);
                    if (classic && c.card.id != ToonGirl)
                    {
                        if (c.special && c.summonedTurn == Turn) return false;
                        cost = 500;
                    }
                    break;
                case ToonSoldier:
                case 21296502: // Dark Magician
                case 64116319: // Harpie Lady
                case 83629030: // Cyber Dragon
                case 31733941: // Red-Eyes
                case ToonGeminiElf:
                case 79875176: // Cannon Soldier
                    modern = !HasChange(attacker, Change.Silence);
                    if (modern && c.card.id != ToonSoldier && c.summonedTurn == Turn) return false;
                    break;
            }
            if (!classic && defender != -1) return true;
            if (!classic && !(modern && HasToonWorld(c.player)) && !ComicHandHost(attacker)) return true;
            for (int i = 0; i < Count; i++)
                if (Controller(i) != c.player && IsToonMonster(i))
                    return !classic || defender >= 0 && Has(defender) && IsToonMonster(defender);
            direct = true;
            return true;
        }
    }
}
