using System.Collections.Generic;

namespace MistEra.Duels
{
    // One cursor per base card for a single preview or editor draw. Active slots
    // are visited before Side. Never reserve copies or change deck art choices.
    public sealed class DeckPrintings
    {
        readonly CardCollection collection;
        readonly DeckCatalog catalog;
        readonly CardWorkshop workshop;
        readonly CardPacks packs;
        internal string Artwork { get; private set; }
        readonly Dictionary<int, (int used, List<CardWorkshop.Option> editions)> cursors = new();

        public DeckPrintings(CardCollection collection, DeckCatalog catalog, CardPacks packs)
        {
            this.collection = collection;
            this.catalog = catalog;
            this.packs = packs;
            workshop = new CardWorkshop(packs, catalog, collection);
        }

        public (bool missing, string tier) Next(CardsDB.CardInfo card)
        {
            Artwork = null;
            int id = DeckOwnership.CardId(card, catalog);
            if (id == 0) return default;
            cursors.TryGetValue(id, out var cursor);
            if (cursor.used >= collection.Count(id)) return (true, null);
            if (MergeParents.IsMerge(id))
            {
                string tier = collection.MergedTier(id, cursor.used++, packs);
                cursors[id] = cursor;
                return (false, tier);
            }
            cursor.editions ??= workshop.Printings(id);
            int offset = cursor.used++;
            cursors[id] = cursor;
            // Workshop options are ascending by configured rank. Skip entire
            // stacks instead of materializing a row per owned copy.
            for (int i = cursor.editions.Count - 1; i >= 0; i--)
            {
                var option = cursor.editions[i];
                if (offset < option.owned)
                {
                    var print = packs.GetPrinting(option.printingId);
                    if (print != null && catalog.TryResolveAlternateArt(print.cardId, out int original) && original == id)
                        Artwork = DeckCatalog.OcgArtChoice(print.cardId);
                    return (false, option.tier);
                }
                offset -= option.owned;
            }
            // A removed mod can leave a valid copy without a known rarity.
            return default;
        }
    }

    public static class DeckOwnership
    {
        // Temporary bugfix release switch. Re-enable to restore deck DP controls
        // and ownership checks together. Never change saved inventory for this.
        public static bool Enabled => false;

        // Only explicit deck slots consume copies. Generated cards, goals,
        // signatures, art choices and the player's avatar are not purchases.
        static int PrintedId(CardsDB.CardInfo card) =>
            card == null || !DuelDecks.Deckable(card) || card.id == DeckCatalog.PlayerCardId
                ? 0 : MergeParents.IsMerge(card.id) ? card.id : CustomCards.BaseId(card.id);

        internal static int CardId(CardsDB.CardInfo card, DeckCatalog catalog)
        {
            int id = PrintedId(card);
            return id == 0 || MergeParents.IsMerge(id) ? id : catalog.ResolveBaseId(id);
        }

        internal static IEnumerable<(int id, int count)> Slots(DuelDecks.Draft draft)
        {
            foreach (var card in draft.DeckCards)
            {
                int id = PrintedId(card);
                if (id != 0) yield return (id, draft.Count(card.id) + draft.SideCount(card.id));
            }
        }

        internal static Dictionary<int, int> Required(DuelDecks.Draft draft, DeckCatalog catalog) =>
            Sum(Slots(draft), catalog);

        internal static Dictionary<int, int> Required(DuelDecks.Entry entry, DeckCatalog catalog) =>
            Sum(entry.ownershipSlots, catalog);

        static Dictionary<int, int> Sum(IEnumerable<(int id, int count)> slots, DeckCatalog catalog)
        {
            var required = new Dictionary<int, int>();
            foreach (var slot in slots)
            {
                int id = MergeParents.IsMerge(slot.id) ? slot.id : catalog.ResolveBaseId(slot.id);
                required.TryGetValue(id, out int previous);
                required[id] = previous + slot.count;
            }
            return required;
        }

        // Re-evaluate against the current duelist at selection and again at
        // match entry. Presets never reserve, grant or consume inventory.
        public static IEnumerable<(int id, int count)> Missing(DuelDecks.Entry entry, DeckCatalog catalog,
            CardCollection collection, bool practice, int seat)
        {
            return Enabled && !practice && seat == 0 && entry != null
                ? Shortages(entry, catalog, collection)
                : System.Array.Empty<(int, int)>();
        }

        public static IEnumerable<(int id, int count)> Shortages(DuelDecks.Entry entry, DeckCatalog catalog,
            CardCollection collection)
        {
            foreach (var pair in Required(entry, catalog))
            {
                int missing = pair.Value - (collection?.Count(pair.Key) ?? 0);
                if (missing > 0) yield return (pair.Key, missing);
            }
        }
    }
}
