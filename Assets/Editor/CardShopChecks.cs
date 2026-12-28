using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Counter = MistEra.Duels.CardShop.Counter;
using Newtonsoft.Json;
using NUnit.Framework;

public static class CardShopChecks
{
    public static void Run()
    {
        CheckCounterBindings();
        CheckStructureDeck();
        CardPacks.Product Make(int i) => new CardPacks.Product
        {
            id = "set" + i, price = i == 1 ? 300 : 200,
            printings = new[]
            {
                new CardPacks.Printing { id = "print" + i, cardId = i, rarity = i == 1 ? "foil" : "plain" }
            }
        };
        var packs = new CardPacks(new[] { new CardPacks.Definitions
        {
            tiers = new[]
            {
                new CardPacks.Tier { id = "N", rarities = new[] { "plain" }, spiritPercent = 0, buy = 50, sell = 10 },
                new CardPacks.Tier { id = "PSE", rarities = new[] { "foil" }, spiritPercent = 100, buy = 15000, sell = 3000 }
            },
            templates = new Dictionary<string, CardPacks.Slot[]>
            {
                ["standard"] = new[] { new CardPacks.Slot { count = 5, weights = new Dictionary<string,int> { ["N"] = 1 } } }
            },
            products = Enumerable.Range(1, 18).Select(Make).ToArray()
        }});
        var rng = new Random(42);
        var shops = new Dictionary<string, CardShop.Stock>();
        int Resolve(int i) => i <= 2 ? i : 0;
        CardShop.Stock Visit(int day) => CardShop.DailyStock(shops, "shop", day, packs, Resolve, rng);
        var stock = Visit(12);
        Assert.AreEqual(2, stock.offers.Count);
        Assert.AreSame(stock, Visit(12));
        var other = CardShop.DailyStock(shops, "other", 12, packs, i => i, rng);
        Assert.AreEqual(12, other.offers.Select(o => o.productId).Distinct().Count());
        Assert.IsTrue(other.offers.All(o => o.remaining >= 10 && o.remaining <= 30));

        int funds = 0;
        bool Charge(int amount)
        {
            if (amount > funds) return false;
            funds -= amount;
            return true;
        }
        var collection = new CardCollection();
        var basket = new Dictionary<string,int> { ["set2"] = 8, ["set1"] = 8 };
        bool Buy(out CardShop.Receipt receipt) => CardShop.Checkout(stock, 12, packs, Resolve, collection,
            basket, id => "spirit" + id, Charge, rng, out receipt);
        int before = stock.offers.Sum(o => o.remaining);
        Assert.IsFalse(Buy(out var rejected));
        Assert.IsNull(rejected);
        Assert.AreEqual(0, collection.Count(1));
        Assert.IsFalse(collection.HasSpirit("spirit1"));
        funds = 10000;
        basket["set1"] = 31;
        Assert.IsFalse(Buy(out _));
        basket["set1"] = -1;
        Assert.IsFalse(Buy(out _));
        basket["set1"] = 8;
        Assert.IsFalse(CardShop.Checkout(stock, 13, packs, Resolve, collection, basket,
            id => null, Charge, rng, out _));
        Assert.IsFalse(CardShop.Checkout(stock, 12, packs, id => 0, collection, basket,
            id => null, Charge, rng, out _));
        Assert.AreEqual(before, stock.offers.Sum(o => o.remaining));
        Assert.AreEqual(10000, funds);
        Assert.IsTrue(Buy(out var first));
        Assert.AreEqual(6000, funds);
        Assert.AreEqual(before - 16, stock.offers.Sum(o => o.remaining));
        Assert.AreEqual(80, first.cardCount);
        Assert.AreEqual(2, first.cards.Count);
        Assert.AreEqual(1, first.cards[0].pull.CardId);
        Assert.IsTrue(first.cards.All(r => r.previous == 0 && r.quantity == 40 && r.firstCard));
        CollectionAssert.AreEqual(new[] { "spirit1" }, first.spirits);
        Assert.IsFalse(new CardCollection().HasSpirit("spirit1"));

        var save = new scr_System_CampaignManager_Serializable { CardShopStock = shops };
        shops = JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(
            JsonConvert.SerializeObject(save)).CardShopStock;
        collection = JsonConvert.DeserializeObject<CardCollection>(JsonConvert.SerializeObject(collection));
        stock = Visit(12);
        Assert.AreEqual(before - 16, stock.offers.Sum(o => o.remaining));
        Assert.AreEqual(40, collection.Count("print1"));
        Assert.AreEqual(40, collection.Count(2));
        Assert.IsTrue(collection.HasSpirit("spirit1"));
        basket["set1"] = 1;
        basket["set2"] = 0;
        Assert.IsTrue(Buy(out var second));
        Assert.IsEmpty(second.spirits);
        Assert.IsFalse(second.cards.Single().firstCard);
        Assert.AreEqual(40, second.cards[0].previous);
        Assert.AreEqual(45, collection.Count(1));
        Assert.AreEqual(45, collection.Count("print1"));
        Assert.AreEqual(40, collection.Count("print2"));
        Assert.AreNotSame(stock, Visit(13));

        var shop = Visit(13);
        var newOwner = new CardCollection();
        CardShop.Prepare(shop, Counter.Requests, packs, Resolve, newOwner, rng);
        Assert.IsNull(shop.requests, "An empty inventory must not consume today's buyback offers.");
        CardShop.Prepare(shop, Counter.Singles, packs, Resolve, newOwner, rng);
        Assert.AreEqual(2, shop.singles.Count);
        Assert.AreEqual(15000, shop.singles.Single(o => o.cardId == 1).price);
        var order = new Dictionary<string, int> { ["print1"] = 1 };
        bool Trade(Counter section, Func<int,bool> pay) => CardShop.Checkout(shop, 13, packs, Resolve, newOwner,
            order, _ => throw new Exception("Singles cannot awaken spirits."), pay, rng, out _, section);
        Assert.IsFalse(Trade(Counter.Singles, _ => false));
        Assert.AreEqual(0, newOwner.Count(1));
        Assert.IsTrue(Trade(Counter.Singles, price => price == 15000));
        Assert.IsFalse(Trade(Counter.Singles, _ => true));
        CardShop.Prepare(shop, Counter.Requests, packs, Resolve, newOwner, rng);
        Assert.AreEqual(3000, shop.requests.Single().price);
        Assert.IsFalse(Trade(Counter.Requests, _ => false));
        Assert.AreEqual(1, newOwner.Count("print1"));
        Assert.IsFalse(CardShop.Checkout(shop, 13, packs, Resolve, new CardCollection(), order,
            _ => null, _ => throw new Exception("Cannot pay for a nonexistent copy."), rng, out _, Counter.Requests));
        Assert.IsTrue(Trade(Counter.Requests, price => price == 3000));
        Assert.AreEqual(0, newOwner.Count(1));
        Assert.AreEqual(0, newOwner.Count("print1"));
        shop = JsonConvert.DeserializeObject<CardShop.Stock>(JsonConvert.SerializeObject(shop));
        CardShop.Prepare(shop, Counter.Requests, packs, Resolve, collection, rng);
        Assert.AreEqual(0, shop.requests.Single().remaining);
        Assert.IsFalse(Trade(Counter.Requests, _ => true));
    }

    static void CheckStructureDeck()
    {
        var root = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Mods", "OcgScripts", "Presets");
        var packs = CardPacks.Load(new[] { Path.Combine(root, "CardPacks") });
        const string id = "SD37-JP";
        var product = packs.GetProduct(id);
        var draft = DuelCatalog.Current.Preview(File.ReadAllText(Path.Combine(root, "Decks", "OCG", product.deckPreset)));
        Assert.IsTrue(draft.Legal);
        Assert.AreEqual(40, draft.Main);
        Assert.AreEqual(4, draft.Extra);
        var rng = new Random(88);
        var owner = new CardCollection();
        var pool = packs.Available(id, DuelCatalog.Current);
        Assert.AreEqual(49, pool.Size, "All SD37 cards must be implemented.");
        Assert.AreEqual(54, pool.PrintingCount);
        Assert.IsFalse(packs.Available(id, n => n == 102380 ? 0 : n).CanOpen);
        foreach (var p in pool.Printings)
        {
            Assert.IsTrue(OcgDuelHost.Supports((uint)p.CardId));
            Assert.AreEqual(p.Printing.bonus ? p.Printing.upgrade ? 0.2 : 0.8 : 1, pool.Chance(p), 1e-10);
        }
        for (int i = 0; i < 20; ++i)
        {
            var result = pool.Open(rng);
            Assert.AreEqual(49, result.Select(p => p.CardId).Distinct().Count());
            Assert.AreEqual(1, result.Count(p => p.Printing.rarity == "secret"));
            Assert.AreEqual(5, result.Count(pool.RollsSpirit));
            foreach (var p in result) Assert.AreEqual(p.Printing.bonus ? 0 : 1, draft.Count(p.CardId));
        }
        var shop = new CardShop.Stock { day = 99 };
        CardShop.Prepare(shop, Counter.Decks, packs, n => n, owner, rng);
        var order = new Dictionary<string, int> { [id] = 1 };
        int rolls = 0;
        Assert.IsTrue(CardShop.Checkout(shop, 99, packs, n => n, owner, order,
            _ => { rolls++; return null; }, price => price == 1320, rng, out var receipt, Counter.Decks));
        Assert.AreEqual(5, rolls);
        Assert.AreEqual(49, receipt.cardCount);
        Assert.AreEqual(1, owner.Count(102380));
    }

    static void CheckCounterBindings()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/System.unity");
        try
        {
            var campaign = scene.GetRootGameObjects().SelectMany(g =>
                g.GetComponentsInChildren<scr_System_CampaignManager>(true)).Single();
            var menu = campaign.prefab_CardShop;
            var workshop = campaign.prefab_CardWorkshop;
            Assert.IsNotNull(workshop);
            Assert.IsTrue(UnityEditor.PrefabUtility.IsPartOfPrefabAsset(workshop));
            var builder = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(
                "Assets/Scenes/GameLoop/Duel/Canvas_DeckBuilder.prefab").GetComponent<scr_Menu_DeckBuilder>().editorSection;
            var row = workshop.offerTemplate;
            foreach (var field in new UnityEngine.Object[]
            {
                workshop.heading, workshop.notice, workshop.summary, workshop.exit, workshop.submit,
                workshop.offers, workshop.offers.content, workshop.offers.viewport, row, row.craft,
                row.decrease, row.increase, row.quantity, row.details, row.dismantle,
                builder.inventoryRow, builder.ownershipFilterButton, builder.workshopButton, builder.craftMissingButton
            }) Assert.IsNotNull(field, "Missing workshop or deck inventory binding");
            Assert.AreEqual(builder.inventoryRow, builder.craftMissingButton.transform.parent);
            Assert.AreNotEqual(builder.workshopButton.optionID, builder.craftMissingButton.optionID);
            Assert.IsTrue(workshop.offers.vertical);
            Assert.IsFalse(workshop.GetComponentsInChildren<UnityEngine.Component>(true).Any(c => c == null));
            Assert.IsNotNull(menu, "Missing shop canvas on campaign manager");
            Assert.IsTrue(UnityEditor.PrefabUtility.IsPartOfPrefabAsset(menu));
            foreach (var field in new UnityEngine.Object[]
            {
                menu.heading, menu.notice, menu.summary, menu.exit, menu.submit, menu.offers,
                menu.packTab, menu.singleTab, menu.requestTab, menu.deckTab,
                menu.results, menu.offerTemplate, menu.tileTemplate, menu.inspector, menu.preview,
                menu.description, menu.offers.viewport, menu.offers.content, menu.results.viewport,
                menu.results.content, menu.offerTemplate.inspect, menu.offerTemplate.decrease,
                menu.offerTemplate.increase, menu.offerTemplate.quantity, menu.offerTemplate.details,
                menu.offerTemplate.bulk, menu.tileTemplate.inspect, menu.tileTemplate.thumbnail,
                menu.preview.View, menu.preview.Palette
            }) Assert.IsNotNull(field);
            Assert.AreNotSame(menu.offers.content, menu.results.content);
            Assert.IsTrue(menu.offers.vertical && menu.results.vertical);
            Assert.IsFalse(menu.GetComponentsInChildren<UnityEngine.Component>(true).Any(c => c == null),
                "Missing component on the pack counter");
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
    }
}
