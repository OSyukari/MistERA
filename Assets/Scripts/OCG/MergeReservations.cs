using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    internal sealed class MergeParents
    {
        internal Card first, second;
        static readonly ConditionalWeakTable<Card, MergeParents> parents = new();
        internal static void Track(Card card, Card first, Card second) =>
            parents.Add(card, new MergeParents { first = first, second = second });
        internal static bool TryGet(Card card, out MergeParents pair) => parents.TryGetValue(card, out pair);
        internal static bool IsMerge(int id) => CustomCards.TryGetInstance(id, out var instance) && instance.merge != null;
    }

    public sealed partial class CardCollection
    {
        internal sealed class Reservation
        {
            public CardInstance recipe;
            public string first, second, tier;
            public int primary, secondary;
            internal bool Matches(CardInstance other) => recipe.uuid == other.uuid &&
                recipe.baseCardId == other.baseCardId && recipe.merge.Key == other.merge.Key;
        }

        [JsonProperty] readonly List<Reservation> reservations = new();
        internal IReadOnlyList<Reservation> Reservations => reservations;

        int MergeCount(int id)
        {
            if (reservations.Count == 0 || !CustomCards.TryGetInstance(id, out var instance) || instance.merge == null) return 0;
            int n = 0;
            foreach (var r in reservations) if (r.Matches(instance)) n++;
            return n;
        }

        internal int Reserved(int id)
        {
            int n = 0;
            foreach (var r in reservations)
            {
                if (r.primary == id) n++;
                if (r.secondary == id) n++;
            }
            return n;
        }

        internal string MergedTier(int code, int offset, CardPacks packs)
        {
            if (CustomCards.TryGetInstance(code, out var instance))
                for (int i = packs.Tiers.Count - 1; i >= 0; --i)
                    foreach (var r in reservations)
                        if (r.tier == packs.Tiers[i].id && r.Matches(instance) && offset-- == 0) return r.tier;
            return null;
        }

        void ChangeMaterial(int id, string printing, int delta)
        {
            int left = Count(printing) + delta;
            if (left == 0) printings.Remove(printing);
            else printings[printing] = left;
            int total = Count(id) + delta;
            if (total == 0) copies.Remove(id);
            else copies[id] = total;
        }

        internal bool Reserve(DeckCatalog catalog, CardInstance recipe, CardWorkshop.Option a, CardWorkshop.Option b)
        {
            if (recipe?.merge == null || a == null || b == null || a.cardId == b.cardId ||
                a.printingId == b.printingId || a.cardId != recipe.baseCardId || b.cardId != recipe.merge.secondaryId ||
                a.revision != Revision || b.revision != Revision || Count(a.printingId) < 1 || Count(b.printingId) < 1 ||
                Count(a.cardId) < 1 || Count(b.cardId) < 1) return false;
            var view = catalog.Variant(recipe);
            if (!CustomCards.TryGetInstance(view.id, out var frozen)) return false;
            reservations.Add(new Reservation { recipe = frozen, primary = a.cardId, secondary = b.cardId,
                first = a.printingId, second = b.printingId, tier = a.tier });
            ChangeMaterial(a.cardId, a.printingId, -1);
            ChangeMaterial(b.cardId, b.printingId, -1);
            Revision++;
            return true;
        }

        // Releasing never depends on a still-installed definition or script.
        internal bool Release(Reservation item)
        {
            if (item == null || Count(item.first) == int.MaxValue || Count(item.second) == int.MaxValue ||
                Count(item.primary) == int.MaxValue || Count(item.secondary) == int.MaxValue ||
                !reservations.Remove(item)) return false;
            ChangeMaterial(item.primary, item.first, 1);
            ChangeMaterial(item.secondary, item.second, 1);
            Revision++;
            return true;
        }
    }
}
