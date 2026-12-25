using System;
using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    // Values cards by what their effects can still do, and when, not by what they are:
    //  Now   - can interfere with the other player's turn: quick effects and set traps that negate, remove or move
    //          cards and still have uses left, and continuous effects that restrict the other player.
    //  Later - only works on its owner's own turn. Of an opponent's card it matters only if we cannot win first.
    // A continuous spell that does neither is worth next to nothing, so nothing is spent on removing it.
    // The same values are used for our own board (what it can do on the opponent's turn) and for theirs.
    public static class OcgThreat
    {
        const uint TypeActivate = 0x10, TypeQuick = 0x100 | 0x400, TypeOwnTurn = 0x40 | 0x80 | 0x200;
        const ulong Negates = 0x4000 | 0x8000 | 0x10000000;                 // disable, disable summon, negate
        const ulong Removes = 0x1 | 0x4 | 0x8 | 0x10 | 0x20 | 0x2000;       // destroy, banish, hand, deck, grave, control
        const ulong Position = 0x1000;

        const double NegateValue = 40, RemoveValue = 30, LockValue = 35, PositionValue = 12, QuickValue = 6, LaterValue = 8, HandTrapValue = 28;
        const double ChoiceValue = 20;      // one of several things (A Bao A Qu: destroy, or revive a monster)
        const double QuickSummonValue = 18;// brings something out on the opponent's turn (Purification Power Patron into S:P)
        const double SecondUse = 0.35;      // further effects of a card that already counts

        public struct Value
        {
            public double Now, Later;
            public bool Wall;               // cannot be destroyed by battle
            public bool Untargetable;       // cannot be attacked, so it does not guard its owner either
            public bool CannotAttack;
        }

        [ThreadStatic] static List<OcgEffectInfo> effects;

        // False with an ocgcore.dll that cannot inspect effects.
        public static bool Available => !OcgInspection.PluginMissing;

        // `player` owns the card, `viewer` is the bot (hidden cards of the other side give an empty value).
        // While the owner is the turn player the value is for the other player's coming turn, when this turn's uses
        // are available again; otherwise it is for the turn being played.
        public static Value Of(OcgDuel duel, int player, OcgCardInfo card, int sequence, int viewer)
        {
            var value = new Value();
            var list = effects ??= new List<OcgEffectInfo>();
            bool onField = card.Location == OcgLocation.MZone || card.Location == OcgLocation.SZone;
            bool set = onField && !card.FaceUp;
            if (!OcgInspection.Card(duel, player, card.Location, sequence, list, viewer)) return value;
            bool renews = duel.TurnPlayer == player;
            double best = 0, rest = 0, later = 0;
            bool fromHand = false;          // a trap that can be activated from the hand
            if (card.Location == OcgLocation.Hand)
                for (int i = 0; i < list.Count; i++) fromHand |= !list[i].Action && list[i].Code == 15;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (!e.Action)
                {
                    // Protection with a condition (against some monsters only) is left to the simulated battle.
                    if (e.Conditional) continue;
                    if (e.Code == 42) value.Wall = true;
                    else if (e.Code == 70) value.Untargetable = true;
                    else if (e.Code == 85 || e.Code == 86) value.CannotAttack = true;
                    continue;
                }
                if (onField && !set && (card.Disabled || card.Forbidden)) continue;
                bool activation = (e.Type & TypeActivate) != 0;
                if (set || fromHand ? !activation : activation || (e.Range != 0 && (e.Range & card.Location) == 0)) continue;
                bool spent = e.Maximum > 0 && e.Used >= e.Maximum;
                bool quick = (e.Type & TypeQuick) != 0 || fromHand ||
                    (set &&(card.Type & (OcgEraCards.TypeTrap | OcgEraCards.TypeQuickPlay)) != 0);
                if (!quick)
                {
                    if ((e.Type & TypeOwnTurn) != 0) later += LaterValue;
                    continue;
                }
                // Adding a card from the Deck is a search, not a return to the hand.
                ulong removes = (e.Category & 0x20000) != 0 ? Removes & ~0x8UL : Removes;
                double worth = (e.Category & Negates) != 0 ? NegateValue : (e.Category & removes) != 0 ? RemoveValue
                    : (e.Category & Position) != 0 ? PositionValue
                    : onField && (e.Category & 0x200) != 0 ? QuickSummonValue
                    // No category: the effect offers a choice and only shows what it does once activated.
                    : onField && !set && e.Category == 0 ? ChoiceValue : QuickValue;
                // Hand traps that tax or lock the opponent (draws for their Summons, no more searches) have no category
                // of their own: a quick effect of a monster in the hand that summons nothing is one.
                if (card.Location == OcgLocation.Hand && (e.Category & 0x200) == 0) worth = Math.Max(worth, HandTrapValue);
                if (spent && (!renews || e.NoTurnReset || e.PerDuel))
                {
                    if (!e.NoTurnReset && !e.PerDuel) later += LaterValue;      // back next turn
                    continue;
                }
                if (worth > best) { rest += best; best = worth; }
                else rest += worth;
            }
            if (onField && !set && OcgInspection.Locks(duel, player, card.Location, sequence, list, viewer))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (!Restricts(list[i].Code)) continue;
                    if (LockValue > best) { rest += best; best = LockValue; }
                    else rest += LockValue;
                    break;
                }
            }
            value.Now = best + Math.Min(rest * SecondUse, 25);
            value.Later = Math.Min(later, 2 * LaterValue);
            return value;
        }

        static readonly System.Collections.Concurrent.ConcurrentDictionary<uint, bool> strikes =
            new System.Collections.Concurrent.ConcurrentDictionary<uint, bool>();

        // True for monsters that remove or negate something once, when they are Summoned (S:P Little Knight). With nothing
        // to hit that effect is wasted, so such a card is worth more in the Extra Deck until there is.
        public static bool StrikesOnArrival(OcgDuel duel, int player, OcgCardInfo card, int sequence)
        {
            if (strikes.TryGetValue(card.Code, out bool known)) return known;
            var list = effects ??= new List<OcgEffectInfo>();
            if (!OcgInspection.Card(duel, player, card.Location, sequence, list, player)) return false;
            bool found = false;
            for (int i = 0; i < list.Count && !found; i++)
            {
                var e = list[i];
                found = e.Action && (e.Type & 0x1) != 0 && (e.Type & (0x80 | 0x200)) != 0 && (e.Code == 1100 || e.Code == 1102) &&
                    (e.Category & (0x1 | 0x4 | 0x2000 | 0x4000)) != 0 && (e.Category & 0x20000) == 0;
            }
            strikes[card.Code] = found;
            return found;
        }

        // Effects that stop the other player from doing something this turn.
        static bool Restricts(uint code)
        {
            switch (code)
            {
                case 2:                                                     // effects are negated
                case 6: case 7:                                             // cannot activate
                case 20: case 22:                                           // cannot Normal / Special Summon
                case 65: case 85: case 86:                                  // cannot add to hand, cannot attack
                case 183: case 185:                                         // no Battle Phase
                    return true;
            }
            return false;
        }

        struct Blocker
        {
            public int Points;
            public bool Attack, Wall;
        }

        // Battle damage the attackers can deal this turn: every guard is beaten by the weakest attacker that can do it,
        // the others attack directly once no guard is left. A guard nothing can beat, or that battle cannot destroy,
        // stops direct attacks: getting rid of it by effect is worth the damage it holds back.
        public static int BattleDamage(OcgPlayerBoard mine, OcgPlayerBoard theirs, Value[] mineValues, Value[] theirValues)
        {
            var attackers = new List<int>();
            var guards = new List<Blocker>();
            for (int i = 0; i < mine.MZone.Length; i++)
            {
                var c = mine.MZone[i];
                if (c != null && c.Position == OcgPosition.FaceUpAttack && c.Attack > 0 && !mineValues[i].CannotAttack) attackers.Add(c.Attack);
            }
            if (attackers.Count == 0) return 0;
            for (int i = 0; i < theirs.MZone.Length; i++)
            {
                var c = theirs.MZone[i];
                if (c == null || theirValues[i].Untargetable) continue;
                bool attack = c.Position == OcgPosition.FaceUpAttack;
                guards.Add(new Blocker { Points = Math.Max(0, attack ? c.Attack : c.Defense), Attack = attack, Wall = theirValues[i].Wall });
            }
            attackers.Sort();
            guards.Sort((x, y) => y.Points.CompareTo(x.Points));
            int damage = 0, soft = int.MaxValue;
            bool open = true;
            for (int g = 0; g < guards.Count; g++)
            {
                var guard = guards[g];
                int with = -1;
                if (!guard.Wall)
                    for (int i = 0; i < attackers.Count && with < 0; i++) if (attackers[i] > guard.Points) with = i;
                if (with < 0)
                {
                    open = false;
                    if (guard.Attack && guard.Points < soft) soft = guard.Points;      // still takes the difference
                    continue;
                }
                if (guard.Attack) damage += attackers[with] - guard.Points;
                attackers.RemoveAt(with);
            }
            for (int i = 0; i < attackers.Count; i++)
                damage += open ? attackers[i] : soft == int.MaxValue ? 0 : Math.Max(0, attackers[i] - soft);
            return damage;
        }
    }
}
