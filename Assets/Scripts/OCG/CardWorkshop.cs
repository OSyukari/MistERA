using System;
using System.Collections.Generic;
using System.Globalization;

namespace MistEra.Duels
{
    // A workshop is scoped to one open menu, one catalog and one duelist.
    public sealed class CardWorkshop
    {
        public sealed class Option
        {
            public readonly string printingId, productName, number, rarity, tier;
            public readonly int cardId, owned, craft, refund;
            public int quantity { get; private set; }
            internal readonly CardWorkshop owner;
            internal readonly long revision;
            internal readonly int rank;

            internal Option(CardWorkshop owner, int cardId, string printingId, CardPacks.Tier tier,
                CardPacks.Product product = null, CardPacks.Printing printing = null, bool craftable = true)
            {
                this.owner = owner;
                this.cardId = cardId;
                this.printingId = printingId;
                this.tier = tier.id;
                revision = owner.collection.Revision;
                owned = owner.collection.Count(printingId);
                productName = product?.name ?? "";
                number = printing?.number ?? "";
                rarity = printing?.rarity ?? tier.id;
                rank = owner.packs.Rank(tier.rarities[0]);
                craft = craftable ? tier.craft.GetValueOrDefault() : 0;
                refund = tier.dismantle;
            }

            internal Option WithQuantity(int count)
            {
                var item = (Option)MemberwiseClone();
                item.quantity = count;
                return item;
            }
        }

        public sealed class Plan
        {
            public readonly IReadOnlyList<Option> items;
            public readonly long delta;
            internal readonly DuelDecks.Draft draft;
            internal readonly Dictionary<int, int> required;
            public readonly IReadOnlyList<(int id, int quantity)> unavailable;
            internal Plan(List<Option> items, long delta, DuelDecks.Draft draft = null,
                Dictionary<int, int> required = null, List<(int id, int quantity)> unavailable = null)
            {
                this.items = items.AsReadOnly();
                this.delta = delta;
                this.draft = draft;
                this.required = required;
                this.unavailable = unavailable?.AsReadOnly();
            }
        }

        readonly CardPacks packs;
        readonly DeckCatalog catalog;
        readonly CardCollection collection;

        public CardWorkshop(CardPacks packs, DeckCatalog catalog, CardCollection collection)
        {
            this.packs = packs;
            this.catalog = catalog;
            this.collection = collection;
        }

        public List<Option> Options(int canonicalId)
        {
            int id = catalog.PlayablePackCard(CustomCards.BaseId(canonicalId));
            if (id <= 0 || !DuelDecks.Deckable(catalog.Definition(id))) return new List<Option>();
            return Printings(id);
        }

        // Reading owned printings for a deck preview does not require starting the OCG engine.
        internal List<Option> Printings(int id)
        {
            var options = new List<Option>();
            void AddPrintings(int code)
            {
                foreach (var product in packs.Containing(code))
                    foreach (var p in product.printings)
                        if (p.cardId == code)
                            options.Add(new Option(this, id, p.id, packs.Rarity(p.rarity), product, p));
            }

            AddPrintings(id);
            foreach (int code in catalog.Definition(id).alternateArt ?? Array.Empty<int>()) AddPrintings(code);

            // A dedicated workshop printing never changes the contents of real packs.
            // Retain dismantling access if a later pack or rules update supersedes it.
            bool needsFallback = !options.Exists(o => o.craft > 0);
            string prefix = "workshop:" + id.ToString(CultureInfo.InvariantCulture) + ":";
            foreach (var tier in packs.Tiers)
            {
                bool craftable = needsFallback && tier == packs.FallbackCraftTier;
                string key = prefix + tier.id;
                if (craftable || collection.Count(key) > 0)
                    options.Add(new Option(this, id, key, tier, craftable: craftable));
            }
            options.Sort((a, b) => a.rank != b.rank ? a.rank.CompareTo(b.rank) :
                string.CompareOrdinal(a.printingId, b.printingId));
            return options;
        }

        bool Current(Option item) => item != null && item.owner == this && item.revision == collection.Revision;

        public Plan Quote(Option option, int quantity, bool craft)
        {
            if (!Current(option) || quantity <= 0) return null;
            int total = collection.Count(option.cardId);
            if (craft)
            {
                if (option.craft <= 0 || quantity > int.MaxValue - total || quantity > int.MaxValue - option.owned)
                    return null;
            }
            else if (option.refund <= 0 || quantity > option.owned || quantity > total) return null;
            long delta = (craft ? -option.craft : option.refund) * (long)quantity;
            long balance = collection.Points + delta;
            if (balance < 0 || balance > int.MaxValue) return null;
            return new Plan(new List<Option> { option.WithQuantity(quantity) }, (int)delta);
        }

        // A deck quote can exceed the current balance. Keep every missing copy
        // visible for review even if the whole order cannot be filled.
        public Plan QuoteMissing(DuelDecks.Draft draft)
        {
            var required = DeckOwnership.Required(draft, catalog);
            var items = new List<Option>();
            var unavailable = new List<(int, int)>();
            long cost = 0;
            foreach (var pair in required)
            {
                int quantity = pair.Value - collection.Count(pair.Key);
                if (quantity <= 0) continue;
                if (MergeParents.IsMerge(pair.Key))
                {
                    unavailable.Add((pair.Key, quantity));
                    continue;
                }
                Option cheapest = null;
                foreach (var option in Options(pair.Key))
                    if (option.craft > 0 && (cheapest == null || option.craft < cheapest.craft))
                        cheapest = option;
                if (cheapest == null || cheapest.owned > int.MaxValue - quantity)
                {
                    unavailable.Add((pair.Key, quantity));
                    continue;
                }
                cost += (long)cheapest.craft * quantity;
                items.Add(cheapest.WithQuantity(quantity));
            }
            return new Plan(items, -cost, draft, required, unavailable);
        }

        public Plan Surplus()
        {
            var items = new List<Option>();
            long refund = 0;
            foreach (var holding in collection.Holdings)
            {
                if (holding.Value <= 3) continue;
                var options = Options(holding.Key);
                // Count only recognized printings towards the three copies kept.
                // Unavailable mod printings and pack-exclusive foils are never removed.
                long known = 0;
                foreach (var option in options) known += option.owned;
                int excess = (int)Math.Min(known, holding.Value) - 3;
                foreach (var option in options)
                {
                    if (excess <= 0) break;
                    if (option.owned <= 0 || option.craft == 0 || option.refund <= 0) continue;
                    int count = Math.Min(excess, option.owned);
                    refund += (long)count * option.refund;
                    if (refund > int.MaxValue - collection.Points) return null;
                    items.Add(option.WithQuantity(count));
                    excess -= count;
                }
            }
            return items.Count == 0 ? null : new Plan(items, (int)refund);
        }

        public bool CanCommit(Plan plan)
        {
            // All lines are immutable and were quoted against the same revision.
            if (plan == null || plan.items.Count == 0 || !Current(plan.items[0]) ||
                plan.delta < -collection.Points || plan.delta > int.MaxValue - collection.Points) return false;
            if (plan.draft == null) return true;
            if (plan.unavailable.Count != 0) return false;
            var current = DeckOwnership.Required(plan.draft, catalog);
            if (current.Count != plan.required.Count) return false;
            foreach (var pair in current)
                if (!plan.required.TryGetValue(pair.Key, out int count) || count != pair.Value) return false;
            return true;
        }

        public bool Commit(Plan plan)
        {
            if (!CanCommit(plan)) return false;
            collection.Apply(plan);
            return true;
        }
    }
}
