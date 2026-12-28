using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    // Saved with the actual duelist. No character is instantiated by a pack opening.
    public sealed partial class CardCollection
    {
        [JsonProperty] Dictionary<string, int> printings = new();
        [JsonProperty] Dictionary<int, int> copies = new();
        [JsonProperty] HashSet<string> spirits = new();
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] Dictionary<string, int> spiritActors;
        [JsonProperty] public int Points { get; private set; }

        // Quotes live only while the menu is open. Any inventory change invalidates them.
        internal long Revision { get; private set; }
        internal IEnumerable<KeyValuePair<int, int>> Holdings => copies;

        public int Count(int cardId) => copies.TryGetValue(cardId, out int n) ? n : MergeCount(cardId);
        public int Count(string printingId) => printings.TryGetValue(printingId, out int n) ? n : 0;
        public bool HasSpirit(string baseId) => spirits.Contains(baseId);
        internal int SpiritActor(string baseId) =>
            spiritActors != null && spiritActors.TryGetValue(baseId, out int id) ? id : -1;
        internal void RememberSpirit(string baseId, int actorId) =>
            (spiritActors ??= new Dictionary<string, int>())[baseId] = actorId;

        internal void Credit(CardShop.Receipt receipt)
        {
            foreach (var result in receipt.cards)
            {
                printings[result.pull.Printing.id] = result.previous + result.quantity;
                copies[result.pull.CardId] = Count(result.pull.CardId) + result.quantity;
            }
            foreach (string spirit in receipt.spirits) spirits.Add(spirit);
            Revision++;
        }

        internal IEnumerable<string> OwnedPrintings => printings.Keys;

        internal void Sell(CardShop.Receipt receipt)
        {
            foreach (var result in receipt.cards)
            {
                string key = result.pull.Printing.id;
                int cardId = result.pull.CardId;
                if ((printings[key] -= result.quantity) == 0) printings.Remove(key);
                if ((copies[cardId] -= result.quantity) == 0) copies.Remove(cardId);
            }
            Revision++;
        }

        internal void Apply(CardWorkshop.Plan plan)
        {
            foreach (var item in plan.items)
            {
                int change = plan.delta < 0 ? item.quantity : -item.quantity;
                int printing = Count(item.printingId) + change;
                int total = Count(item.cardId) + change;
                if (printing == 0) printings.Remove(item.printingId);
                else printings[item.printingId] = printing;
                if (total == 0) copies.Remove(item.cardId);
                else copies[item.cardId] = total;
            }
            Points += checked((int)plan.delta);
            Revision++;
        }
    }

    public static class CardShop
    {
        public enum Counter { Packs, Singles, Requests, Decks }
        internal const string Currency = "currency_JPY";
        public sealed class Offer
        {
            public string productId;
            public int price, remaining, cardId;
        }

        public sealed class Stock
        {
            public int day;
            public List<Offer> offers = new();
            public List<Offer> singles, requests, decks;
            public List<Offer> Offers(Counter counter) => counter switch
            {
                Counter.Packs => offers,
                Counter.Singles => singles,
                Counter.Requests => requests,
                Counter.Decks => decks,
                _ => null
            };
        }

        public sealed class Result
        {
            public CardPacks.Pull pull;
            public int previous, quantity;
            public bool firstCard;
        }

        public sealed class Receipt
        {
            public int cost, packCount, cardCount;
            public readonly List<Result> cards = new();
            public readonly List<string> spirits = new();
        }

        // Only build a day's selection when a customer first asks for it. A saved
        // day retains sold-out offers and never restocks on menu reopen or reload.
        public static Stock GetStock(string venue, CardPacks packs, DeckCatalog catalog)
        {
            var campaign = scr_System_CampaignManager.current;
            campaign.CardShopStock ??= new();
            return DailyStock(campaign.CardShopStock, venue, scr_System_Time.current.getAbsoluteDay(),
                packs, catalog.PlayablePackCard, new Random());
        }

        public static Stock DailyStock(Dictionary<string, Stock> inventory, string venue, int day,
            CardPacks packs, Func<int, int> resolvePlayable, Random random,
            int selectionSize = 12, int minimum = 10, int maximum = 30)
        {
            if (inventory.TryGetValue(venue, out var existing) && existing.day == day) return existing;
            if (selectionSize < 1 || minimum < 1 || maximum < minimum || maximum == int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(selectionSize));
            var stock = new Stock { day = day };
            var candidates = new List<CardPacks.Product>(packs.Products);
            for (int i = 0; i < candidates.Count && stock.offers.Count < selectionSize; ++i)
            {
                int pick = random.Next(i, candidates.Count);
                var product = candidates[pick];
                candidates[pick] = candidates[i];
                if (product.deckPreset != null || product.price <= 0 || !packs.Available(product.id, resolvePlayable).CanOpen) continue;
                stock.offers.Add(new Offer
                {
                    productId = product.id, price = product.price, remaining = random.Next(minimum, maximum + 1)
                });
            }
            return inventory[venue] = stock;
        }

        // Generate only the requested section. This also upgrades an old save's pack-only
        // stock for the current day without rerolling or replenishing any pack offer.
        public static void Prepare(Stock stock, Counter counter, CardPacks packs, Func<int, int> resolvePlayable,
            CardCollection collection, Random random)
        {
            if (stock.Offers(counter) != null) return;
            if (counter == Counter.Decks)
            {
                stock.decks = new();
                foreach (var product in packs.Products)
                    if (product.deckPreset != null && packs.Available(product.id, resolvePlayable).CanOpen)
                        stock.decks.Add(new Offer { productId = product.id, price = product.price, remaining = 3 });
                return;
            }
            bool selling = counter == Counter.Requests;
            var offers = new List<Offer>();
            var owned = selling ? new List<string>(collection.OwnedPrintings) : null;
            int remaining = owned?.Count ?? packs.Printings.Count;
            var moved = new Dictionary<int, int>();
            // Sample without replacement, including parallel rarities. Do not enumerate
            // every card script when choosing a small daily assortment.
            while (remaining > 0 && offers.Count < 12)
            {
                int index = random.Next(remaining--);
                int pick = moved.TryGetValue(index, out int from) ? from : index;
                moved[index] = moved.TryGetValue(remaining, out int last) ? last : remaining;
                var printing = selling ? RequestPrinting(packs, owned[pick]) : packs.Printings[pick];
                if (printing == null) continue;
                int id = resolvePlayable(printing.cardId);
                var tier = packs.Rarity(printing.rarity);
                int price = selling ? tier.sell : tier.buy;
                if (id <= 0 || price <= 0 || (selling && collection.Count(id) == 0)) continue;
                offers.Add(new Offer { productId = printing.id, price = price, remaining = 1, cardId = id });
            }
            if (!selling) stock.singles = offers;
            else if (offers.Count != 0) stock.requests = offers;
        }

        static CardPacks.Printing RequestPrinting(CardPacks packs, string key)
        {
            if (!key.StartsWith("workshop:", StringComparison.Ordinal)) return packs.GetPrinting(key);
            string[] fields = key.Split(':');
            if (fields.Length != 3 || !int.TryParse(fields[1], out int id) || id <= 0) return null;
            foreach (var tier in packs.Tiers)
                if (tier.id == fields[2])
                    return new CardPacks.Printing { id = key, cardId = id, number = key, rarity = tier.rarities[0] };
            return null;
        }

        internal static CardPacks.Pool Contents(Counter counter, Offer offer, CardPacks packs, Func<int, int> resolve)
        {
            string id = offer.productId;
            if (counter == Counter.Packs || counter == Counter.Decks)
            {
                var product = packs.GetProduct(id);
                if (product == null || (product.deckPreset != null) != (counter == Counter.Decks)) return null;
                return packs.Available(id, resolve);
            }
            var p = counter == Counter.Requests ? RequestPrinting(packs, id) : packs.GetPrinting(id);
            if (p == null || offer.cardId <= 0 || resolve(p.cardId) != offer.cardId) return null;
            return new CardPacks.Pool(new[] { new CardPacks.Pull(p, packs.Rarity(p.rarity), offer.cardId) }, true);
        }

        internal static Manageable Payer(Character_Trainable buyer, string venue)
        {
            var payer = buyer?.FactionManager.GetWorkFactionSourceOrDefault(venue);
            return payer?.isPlayerFaction == true && payer.ID != venue ? payer : null;
        }

        public static int Funds(Character_Trainable buyer, string venue = "jp_otaku_hobbyshop") =>
            Payer(buyer, venue)?.Inventory?.GetItemCount(Currency) ?? 0;

        internal static string Spirit(DeckCatalog catalog, int id)
        {
            var card = catalog.Definition(id);
            if (card.LinkedIdentities()?.Length > 1) return null;
            var key = EraDuelActors.Character(EraDuelActors.Identity(card));
            return !string.IsNullOrEmpty(key) &&
                scr_System_Serializer.current?.MasterList?.Character_Bases?.GetByID(key) != null ? key : null;
        }

        public static bool Buy(string venue, Stock stock, CardPacks packs, DeckCatalog catalog,
            Character_Trainable buyer, Dictionary<string, int> quantities, Character_Trainable clerk,
            out Receipt receipt, Counter counter = Counter.Packs)
        {
            receipt = null;
            var campaign = scr_System_CampaignManager.current;
            if (buyer == null || buyer.isTemporaryActor || campaign?.CardShopStock == null ||
                buyer != campaign.Player || venue != scr_System_CampaignManager.CardShopVenue || !campaign.CanBrowseCardPacks(clerk) ||
                !campaign.CardShopStock.TryGetValue(venue, out var active) || active != stock) return false;
            var payer = Payer(buyer, venue)?.Inventory;
            var seller = campaign.FindFactionByID(venue)?.Inventory;
            if (payer == null || seller == null) return false;
            if (counter == Counter.Requests) (payer, seller) = (seller, payer);

            bool Charge(int amount)
            {
                if (payer.GetItemCount(Currency) < amount ||
                    seller.GetLocalItemCount(Currency) > int.MaxValue - amount) return false;
                int paid = payer.ConsumeStock(Currency, amount);
                if (paid != amount)
                {
                    if (paid > 0) payer.AddItem(WorldManager.Instantiate(Currency, "", paid));
                    return false;
                }
                seller.AddItem(WorldManager.Instantiate(Currency, "", paid));
                return true;
            }

            return Checkout(stock, scr_System_Time.current.getAbsoluteDay(), packs, catalog.PlayablePackCard,
                buyer.CardCollection, quantities, id => Spirit(catalog, id), Charge, new Random(), out receipt, counter);
        }

        // Generate and validate the whole basket before spending. Only plain count
        // changes follow payment. The presentation can redraw the receipt freely.
        public static bool Checkout(Stock stock, int day, CardPacks packs, Func<int, int> resolvePlayable,
            CardCollection collection, Dictionary<string, int> quantities, Func<int, string> spiritFor,
            Func<int, bool> charge, Random random, out Receipt receipt, Counter counter = Counter.Packs)
        {
            receipt = null;
            if (stock == null || stock.day != day || quantities == null || quantities.Count == 0 ||
                stock.Offers(counter) == null) return false;
            bool selling = counter == Counter.Requests;
            var basket = new List<(Offer offer, int count, CardPacks.Pool pool)>();
            long cost = 0, totalPacks = 0;
            foreach (var pair in quantities)
            {
                if (pair.Value == 0) continue;
                var offer = stock.Offers(counter).Find(o => o.productId == pair.Key);
                // A day's advertised price survives config changes until the next restock.
                if (offer == null || pair.Value < 0 || pair.Value > offer.remaining ||
                    offer.price <= 0) return false;
                cost += (long)offer.price * pair.Value;
                totalPacks += pair.Value;
                if (cost > int.MaxValue || totalPacks > int.MaxValue) return false;
                var pool = Contents(counter, offer, packs, resolvePlayable);
                if (pool == null || !pool.CanOpen) return false;
                basket.Add((offer, pair.Value, pool));
            }
            if (cost <= 0) return false;

            var pending = new Receipt { cost = (int)cost, packCount = (int)totalPacks };
            var prints = new Dictionary<string, Result>();
            var added = new Dictionary<int, int>();
            var unlocked = new HashSet<string>();
            var identities = new Dictionary<int, string>();
            foreach (var line in basket)
            {
                for (int i = 0; i < line.count; i++)
                {
                    foreach (var pull in line.pool.Open(random))
                    {
                        int id = pull.CardId;
                        var key = pull.Printing.id;
                        if (!prints.TryGetValue(key, out var result))
                        {
                            result = new Result { pull = pull, previous = collection.Count(key) };
                            prints.Add(key, result);
                            pending.cards.Add(result);
                        }
                        added.TryGetValue(id, out int count);
                        if (result.pull.CardId != id || pending.cardCount == int.MaxValue) return false;
                        if (selling)
                        {
                            if (result.previous <= result.quantity || collection.Count(id) <= count) return false;
                        }
                        else if (result.previous >= int.MaxValue - result.quantity ||
                            collection.Count(id) >= int.MaxValue - count) return false;
                        result.quantity++;
                        pending.cardCount++;
                        added[id] = count + 1;
                        if (!line.pool.RollsSpirit(pull)) continue;
                        if (!identities.TryGetValue(id, out var spirit)) identities.Add(id, spirit = spiritFor(id));
                        if (!string.IsNullOrEmpty(spirit) && !collection.HasSpirit(spirit) &&
                            !unlocked.Contains(spirit) && random.Next(100) < pull.Tier.spiritPercent)
                        {
                            unlocked.Add(spirit);
                            pending.spirits.Add(spirit);
                        }
                    }
                }
            }

            pending.cards.Sort((a, b) =>
            {
                int comparison = packs.Rank(b.pull.Printing.rarity).CompareTo(packs.Rank(a.pull.Printing.rarity));
                return comparison != 0 ? comparison : string.CompareOrdinal(a.pull.Printing.id, b.pull.Printing.id);
            });
            foreach (var result in pending.cards)
                result.firstCard = collection.Count(result.pull.CardId) == 0 && added.Remove(result.pull.CardId);
            if (!charge(pending.cost)) return false;
            foreach (var line in basket) line.offer.remaining -= line.count;
            if (selling) collection.Sell(pending);
            else collection.Credit(pending);
            receipt = pending;
            return true;
        }
    }
}
