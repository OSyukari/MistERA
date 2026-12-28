using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MistEra.Duels
{
    // Product membership stays independent of the playable catalog. Build a pool on demand
    // so a missing script or disabled mod never permanently removes a printing.
    public sealed class CardPacks
    {
        public sealed class Tier
        {
            public string id;
            public string[] rarities;
            public int buy, sell, dismantle, spiritPercent;
            public int? craft;
        }

        public sealed class Printing
        {
            public string id, source, number, rarity;
            public int cardId;
            // A structure deck's bonus pack has one regular and one upgraded printing
            // for each collector number. One bonus slot per pack receives the upgrade.
            public bool bonus, upgrade;
        }

        public sealed class Product
        {
            public string id, name, ja, prefix, date, deckPreset;
            public int price = 200;
            public string template = "standard";
            public Printing[] printings;
        }

        public sealed class Slot
        {
            public int count;
            public Dictionary<string, int> weights;
        }

        public sealed class Definitions
        {
            public string fallbackCraftTier;
            public Dictionary<string, int> pricesByPrefix;
            public Tier[] tiers;
            public Dictionary<string, Slot[]> templates;
            public Product[] products;
        }

        public readonly struct Pull
        {
            public readonly Printing Printing;
            public readonly Tier Tier;
            public readonly int CardId;
            internal Pull(Printing printing, Tier tier, int cardId)
            {
                Printing = printing;
                Tier = tier;
                CardId = cardId;
            }
        }

        readonly Dictionary<string, Product> products = new(StringComparer.Ordinal);
        readonly Dictionary<string, Printing> byPrinting = new(StringComparer.Ordinal);
        readonly List<Printing> printings = new();
        readonly Dictionary<int, List<Product>> byCard = new();
        readonly Dictionary<string, int> ranks = new(StringComparer.Ordinal);
        readonly Dictionary<string, Slot[]> templates = new(StringComparer.Ordinal);
        readonly Tier[] tiers;

        internal IReadOnlyList<Tier> Tiers => tiers;
        internal Tier FallbackCraftTier { get; }
        public IEnumerable<Product> Products => products.Values;
        internal IReadOnlyList<Printing> Printings => printings;
        internal Printing GetPrinting(string id) => id != null && byPrinting.TryGetValue(id, out var p) ? p : null;
        public Product GetProduct(string id) => id != null && products.TryGetValue(id, out var value) ? value : null;
        public int Rank(string rarity) => ranks[rarity];
        public Tier Rarity(string rarity) => tiers[ranks[rarity]];
        public IReadOnlyList<Product> Containing(int cardId) =>
            byCard.TryGetValue(cardId, out var list) ? list : Array.Empty<Product>();

        public static CardPacks LoadInstalled()
        {
            var mods = scr_System_Serializer.current?.Mods;
            if (mods == null) return Load(TournamentDecks.ResolveDirectories("CardPacks"));
            var dirs = new List<string>();
            foreach (var mod in mods)
            {
                if (mod == null || !mod.enabled || string.IsNullOrEmpty(mod.presetsPath)) continue;
                var path = Path.Combine(mod.presetsPath, "CardPacks");
                if (Directory.Exists(path)) dirs.Add(path);
            }
            return Load(dirs);
        }

        public static CardPacks Load(IEnumerable<string> directories)
        {
            var definitions = new List<Definitions>();
            var settings = new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error };
            foreach (var dir in directories)
            {
                var files = Directory.GetFiles(dir, "*.json");
                Array.Sort(files, StringComparer.Ordinal);
                foreach (var file in files)
                {
                    using var stream = File.OpenText(file);
                    using var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None };
                    var data = JObject.Load(reader, settings).ToObject<Definitions>();
                    if (reader.Read() || (data.tiers == null && data.templates == null && data.products == null &&
                        data.pricesByPrefix == null && data.fallbackCraftTier == null))
                        throw new InvalidDataException("Invalid card pack file " + file);
                    definitions.Add(data);
                }
            }
            return new CardPacks(definitions);
        }

        public CardPacks(IEnumerable<Definitions> definitions)
        {
            var names = new HashSet<string>();
            var allTiers = new List<Tier>();
            var prices = new Dictionary<string, int>();
            string fallback = null;
            foreach (var data in definitions)
            {
                if (data.fallbackCraftTier != null)
                {
                    if (fallback != null) throw new InvalidDataException("Duplicate fallback crafting tier.");
                    fallback = data.fallbackCraftTier;
                }
                if (data.pricesByPrefix != null)
                    foreach (var entry in data.pricesByPrefix)
                        if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value <= 0 || !prices.TryAdd(entry.Key, entry.Value))
                            throw new InvalidDataException("Invalid or repeated pack price " + entry.Key);
                foreach (var tier in data.tiers ?? Array.Empty<Tier>())
                {
                    if (tier == null || string.IsNullOrWhiteSpace(tier.id) || !names.Add(tier.id) ||
                        tier.spiritPercent < 0 || tier.spiritPercent > 100 || tier.buy < 0 || tier.sell < 0 ||
                        tier.dismantle < 0 || tier.craft <= 0 || tier.rarities == null || tier.rarities.Length == 0)
                        throw new InvalidDataException("Invalid card rarity tier " + tier?.id);
                    foreach (var rarity in tier.rarities)
                        if (string.IsNullOrWhiteSpace(rarity) || !ranks.TryAdd(rarity, allTiers.Count))
                            throw new InvalidDataException("Invalid or repeated printing rarity " + rarity);
                    allTiers.Add(tier);
                }
                if (data.templates != null)
                    foreach (var pair in data.templates)
                        if (string.IsNullOrWhiteSpace(pair.Key) || !templates.TryAdd(pair.Key, pair.Value))
                            throw new InvalidDataException("Invalid or repeated pack template " + pair.Key);
                foreach (var product in data.products ?? Array.Empty<Product>())
                    if (product == null || string.IsNullOrWhiteSpace(product.id) || !products.TryAdd(product.id, product))
                        throw new InvalidDataException("Invalid or repeated product " + product?.id);
            }
            tiers = allTiers.ToArray();
            FallbackCraftTier = allTiers.Find(t => t.id == (fallback ?? "SR") && t.craft.HasValue);
            if (fallback != null && FallbackCraftTier == null)
                throw new InvalidDataException("Invalid fallback crafting tier " + fallback);
            foreach (var pair in templates)
            {
                if (pair.Value == null || pair.Value.Length == 0)
                    throw new InvalidDataException("Empty pack template " + pair.Key);
                int count = 0;
                foreach (var slot in pair.Value)
                {
                    if (slot == null || slot.count <= 0 || slot.weights == null || slot.weights.Count == 0)
                        throw new InvalidDataException("Invalid pack slot " + pair.Key);
                    count = checked(count + slot.count);
                    int total = 0;
                    foreach (var weight in slot.weights)
                    {
                        if (!names.Contains(weight.Key) || weight.Value <= 0)
                            throw new InvalidDataException("Invalid weight " + weight.Key);
                        total = checked(total + weight.Value);
                    }
                }
            }
            // Collection balances and grouped receipts use printing IDs across products.
            foreach (var product in products.Values)
            {
                if (product.prefix != null && prices.TryGetValue(product.prefix, out int price)) product.price = price;
                if (product.price <= 0 || product.printings == null || product.printings.Length == 0 ||
                    product.template == null || !templates.ContainsKey(product.template))
                    throw new InvalidDataException("Invalid product or template " + product.id);
                var indexed = new HashSet<int>();
                foreach (var p in product.printings)
                {
                    // A known source UUID can have no official passcode yet. Never draw it as card 0.
                    if (p == null || string.IsNullOrWhiteSpace(p.id) || p.id.StartsWith("workshop:", StringComparison.Ordinal) ||
                        !byPrinting.TryAdd(p.id, p) || p.cardId < 0 ||
                        (p.bonus && (product.deckPreset == null || string.IsNullOrWhiteSpace(p.number))) ||
                        (p.upgrade && !p.bonus) ||
                        (p.cardId == 0 && string.IsNullOrWhiteSpace(p.source)) ||
                        p.rarity == null || !ranks.ContainsKey(p.rarity))
                        throw new InvalidDataException("Invalid printing in " + product.id + " / " + p?.id);
                    if (p.cardId == 0) continue;
                    printings.Add(p);
                    if (!indexed.Add(p.cardId)) continue;
                    if (!byCard.TryGetValue(p.cardId, out var list)) byCard.Add(p.cardId, list = new List<Product>());
                    list.Add(product);
                }
                if (product.deckPreset != null)
                {
                    var pairs = new Dictionary<string, Printing>();
                    int count = 0;
                    foreach (var p in product.printings)
                        if (!p.bonus) count++;
                        else if (!p.upgrade && !pairs.TryAdd(p.number, p))
                            throw new InvalidDataException("Duplicate bonus slot in " + product.id);
                    foreach (var p in product.printings)
                        if (p.upgrade && (!pairs.TryGetValue(p.number, out var basic) ||
                            basic.cardId != p.cardId || !pairs.Remove(p.number)))
                            throw new InvalidDataException("Invalid bonus upgrade in " + product.id);
                    if (count < 40 || count > 75 || pairs.Count != 0 || string.IsNullOrWhiteSpace(product.deckPreset))
                        throw new InvalidDataException("Invalid structure deck " + product.id);
                }
            }
        }

        // Called after OcgLibrary initialization. Both the installed definition and engine support
        // are required. Never use a custom variant or a generated token as pack inventory.
        public Pool Available(string productId, DeckCatalog catalog) =>
            Available(productId, catalog.PlayablePackCard);

        public Pool Available(string productId, Func<int, int> resolvePlayable)
        {
            var product = products[productId];
            if (product.deckPreset != null)
            {
                var pulls = new List<Pull>();
                foreach (var p in product.printings)
                {
                    int id = p.cardId > 0 ? resolvePlayable(p.cardId) : 0;
                    if (id <= 0) return new Pool(Array.Empty<Pull>());
                    pulls.Add(new Pull(p, Rarity(p.rarity), id));
                }
                return new Pool(pulls);
            }
            var buckets = new List<Pull>[tiers.Length];
            foreach (var printing in product.printings)
            {
                if (printing.cardId == 0) continue;
                int id = resolvePlayable(printing.cardId);
                if (id <= 0) continue;
                int rank = ranks[printing.rarity];
                (buckets[rank] ??= new List<Pull>()).Add(new Pull(printing, tiers[rank], id));
            }
            return new Pool(buckets, tiers, templates[product.template]);
        }

        // Snapshot for previews or repeated openings against one roster. Rebuild after a catalog reload.
        public sealed class Pool
        {
            readonly List<Pull>[] buckets;
            readonly List<Pull> guaranteed, bonus;
            readonly Dictionary<string, Pull> upgrades;
            readonly List<(int count, int total, int[] cumulative)> slots = new();
            readonly int size;
            public int PrintingCount { get; }
            public bool CanOpen => PrintingCount > 0;
            public int Size => size;
            public int BonusCount => bonus?.Count ?? 0;
            public bool RollsSpirit(Pull pull) => guaranteed == null || pull.Printing.bonus && BonusCount > 0;
            public IEnumerable<Pull> Printings
            {
                get
                {
                    if (guaranteed != null)
                    {
                        foreach (var p in guaranteed) yield return p;
                        foreach (var p in bonus)
                        {
                            yield return p;
                            yield return upgrades[p.Printing.number];
                        }
                        yield break;
                    }
                    foreach (var bucket in buckets)
                        if (bucket != null)
                            foreach (var pull in bucket) yield return pull;
                }
            }

            // Chance of at least one copy of this exact printing in one purchase.
            public double Chance(Pull pull)
            {
                if (guaranteed != null)
                {
                    if (!pull.Printing.bonus || BonusCount == 0) return 1;
                    return pull.Printing.upgrade ? 1d / BonusCount : 1d - 1d / BonusCount;
                }
                int rank = Array.FindIndex(buckets, b => b != null && b[0].Tier == pull.Tier);
                if (rank < 0) return 0;
                double miss = 1;
                foreach (var slot in slots)
                {
                    int weight = slot.cumulative[rank] - (rank == 0 ? 0 : slot.cumulative[rank - 1]);
                    miss *= Math.Pow(1d - weight / (double)slot.total / buckets[rank].Count, slot.count);
                }
                return 1d - miss;
            }

            public IEnumerable<(int count, Tier tier, double probability)> Chances()
            {
                foreach (var slot in slots)
                {
                    int previous = 0;
                    for (int i = 0; i < slot.cumulative.Length; i++)
                    {
                        int current = slot.cumulative[i];
                        if (current > previous)
                            yield return (slot.count, buckets[i][0].Tier, (current - previous) / (double)slot.total);
                        previous = current;
                    }
                }
            }

            internal Pool(IEnumerable<Pull> fixedContents, bool single = false)
            {
                guaranteed = new();
                bonus = new();
                upgrades = new();
                foreach (var p in fixedContents)
                {
                    if (single || !p.Printing.bonus) guaranteed.Add(p);
                    else if (p.Printing.upgrade) upgrades.Add(p.Printing.number, p);
                    else bonus.Add(p);
                }
                size = guaranteed.Count + bonus.Count;
                PrintingCount = size + upgrades.Count;
            }

            internal Pool(List<Pull>[] buckets, Tier[] tiers, Slot[] template)
            {
                this.buckets = buckets;
                int lowest = Array.FindIndex(buckets, b => b != null);
                if (lowest < 0) return;
                foreach (var bucket in buckets) PrintingCount += bucket?.Count ?? 0;
                foreach (var slot in template)
                {
                    var weights = new int[tiers.Length];
                    int fallback = lowest;
                    for (int i = 0; i < tiers.Length; i++)
                    {
                        if (buckets[i] != null) fallback = i;
                        if (slot.weights.TryGetValue(tiers[i].id, out int weight)) weights[fallback] += weight;
                    }
                    for (int i = 1; i < weights.Length; i++) weights[i] += weights[i - 1];
                    slots.Add((slot.count, weights[weights.Length - 1], weights));
                    size += slot.count;
                }
            }

            public Pull[] Open(System.Random random)
            {
                if (!CanOpen) throw new InvalidOperationException("No implemented cards in this product.");
                if (random == null) throw new ArgumentNullException(nameof(random));
                var result = new Pull[size];
                if (guaranteed != null)
                {
                    guaranteed.CopyTo(result);
                    int upgraded = BonusCount == 0 ? -1 : random.Next(BonusCount);
                    for (int i = 0; i < BonusCount; i++)
                        result[guaranteed.Count + i] = i == upgraded ? upgrades[bonus[i].Printing.number] : bonus[i];
                    return result;
                }
                int index = 0;
                foreach (var slot in slots)
                    for (int i = 0; i < slot.count; i++)
                    {
                        int roll = random.Next(slot.total);
                        int rank = 0;
                        while (roll >= slot.cumulative[rank]) rank++;
                        var choices = buckets[rank];
                        result[index++] = choices[random.Next(choices.Count)];
                    }
                return result;
            }
        }
    }
}
