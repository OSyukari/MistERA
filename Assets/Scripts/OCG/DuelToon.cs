using System.Collections.Generic;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        private const int ToonBriefcase = 5832914;

        // A trigger keeps the summon event, not a target. Later links may remove
        // individual monsters before this resolves.
        private bool ReturnSummonedGroup(Link link)
        {
            bool moved = false;
            int shuffled = 0;
            foreach (var e in triggerWindow)
            {
                if (e.summonGroup != link.summonGroup || e.player == link.player ||
                    e.kind is not (DuelEvent.Special or DuelEvent.Summoned) ||
                    !StillHere(e.slot, e.revision) || Zone(e.slot) != CardZone.Monster) continue;
                if (!Move(e.slot, CardZone.Deck, MoveReason.Move)) continue;
                moved = true;
                if (Zone(e.slot) == CardZone.Deck) shuffled |= 1 << Controller(e.slot);
            }
            for (int player = 0; player < 2; player++)
                if ((shuffled & (1 << player)) != 0) Shuffle(player);
            return moved;
        }

        internal bool PageReveal(int last, out int first, out int second)
        {
            first = second = -1;
            if (!PendingChoice || chain.Count == 0 || !Has(last)) return false;
            var link = chain[chain.Count - 1];
            if (cards[link.source].card.id != ToonPageFlip || link.bounces != 2 ||
                !ChoiceAllowed(link, (CardAction)link.ability.steps[link.step], last)) return false;
            first = link.firstPick;
            second = link.pageSecond;
            return true;
        }

        private const int ToonPageFlip = 27699122, ToonTerror = 53094821;

        private static bool ToonProcedure(int id) =>
            id is ToonSoldier or ToonGirl or ToonMermaid or BlueEyesToon;

        private bool ToonTributes(int player, int source, DuelAbility ability, IReadOnlyList<int> group)
        {
            bool dragon = cards[source].card.id == BlueEyesToon;
            if (group == null || group.Count == 0 || (dragon && group.Count != 2)) return false;
            int sum = 0, smallest = int.MaxValue;
            for (int i = 0; i < group.Count; i++)
            {
                int slot = group[i];
                if (!CostAllowed(ability, player, source, slot)) return false;
                for (int j = 0; j < i; j++) if (group[j] == slot) return false;
                int level = Level(slot);
                sum += level;
                if (level < smallest) smallest = level;
            }
            return dragon || sum >= 8 && sum - smallest < 8;
        }

        private void CollectToonTributes(int player, int source, int index, DuelAbility ability, List<Activation> offers)
        {
            var group = new List<int>();
            bool dragon = cards[source].card.id == BlueEyesToon;
            void Search(int start, int sum)
            {
                // Stop once the requirement is met. A redundant tribute is never legal.
                if (dragon ? group.Count == 2 : sum >= 8)
                {
                    if (!ToonTributes(player, source, ability, group)) return;
                    int first = ToonFirstTribute(group);
                    if (TargetAllowed(ability, player, source, -1, first))
                        offers.Add(new Activation(source, index, first, -1, cards[first].card.id, costs: group.ToArray()));
                    return;
                }
                for (int i = start; i < Count; i++)
                {
                    if (!CostAllowed(ability, player, source, i) || !dragon && Level(i) == 0) continue;
                    group.Add(i);
                    Search(i + 1, sum + Level(i));
                    group.RemoveAt(group.Count - 1);
                }
            }
            Search(0, 0);
        }

        // The shared space check needs to see the tribute that frees a main monster zone.
        private int ToonFirstTribute(IReadOnlyList<int> group)
        {
            for (int i = 0; i < group.Count; i++)
                if (Zone(group[i]) == CardZone.Monster && MonsterPosition(group[i]) < 5) return group[i];
            return group[0];
        }

        private bool PageFlipReady(int player, CardQuery query, int source)
        {
            int first = 0, second = 0;
            foreach (int slot in deck)
            {
                if (!Matches(query, player, source, slot, false) || !SpecialCandidate(player, slot)) continue;
                int name = CurrentNameId(slot);
                if (name == first || name == second) continue;
                if (first == 0) first = name;
                else if (second == 0) second = name;
                else return true;
            }
            return false;
        }

        private bool ResolvePageFlip(ref Link link, CardAction action, int choice)
        {
            if (link.bounces == 0 && !PageFlipReady(link.player, action.choice, link.source)) return true;
            if (!Has(choice) || !ChoiceAllowed(link, action, choice)) return false;
            if (link.bounces == 0) { link.firstPick = choice; link.bounces++; return false; }
            if (link.bounces == 1) { link.pageSecond = choice; link.bounces++; return false; }

            // Only expose the three names together. Returning cards must remain hidden after shuffling.
            Reveal(link.firstPick);
            Reveal(link.pageSecond);
            Reveal(choice);
            int selected = RandomIndex(3) switch { 0 => link.firstPick, 1 => link.pageSecond, _ => choice };
            link.previous = Move(selected, CardZone.Monster, MoveReason.Summon);
            Conceal(link.firstPick);
            Conceal(link.pageSecond);
            Conceal(choice);
            Shuffle(link.player);
            return true;

            void Conceal(int slot)
            {
                if (Zone(slot) != CardZone.Deck) return;
                var c = cards[slot];
                c.revealed = 0;
                cards[slot] = c;
            }
        }
    }
}
