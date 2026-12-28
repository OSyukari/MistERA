using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;

public static class CardWorkshopChecks
{
    // Raye and her alternate art come from the installed Sky Striker definitions.
    const int Card = 26077387, Alternate = 26077388;

    public static void Run()
    {
        var home = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        var path = Path.Combine(home, "Mods", "OcgScripts", "Presets", "CardPacks", "rules.json");
        var rules = JsonConvert.DeserializeObject<CardPacks.Definitions>(File.ReadAllText(path));
        CardPacks Packs(params string[] rarities)
        {
            if (rarities.Length == 0) return new CardPacks(new[] { rules });
            var product = new CardPacks.Product
            {
                name = "Workshop test", id = "sample",
                printings = rarities.Select(r => new CardPacks.Printing
                {
                    id = r, number = "test-" + r, cardId = r == "rare" ? Alternate : Card, rarity = r
                }).ToArray()
            };
            return new CardPacks(new[] { rules, new CardPacks.Definitions { products = new[] { product } } });
        }

        var packs = Packs("common", "rare", "super", "ultra", "ultimate", "secret", "prismaticsecret");
        var catalog = DuelCatalog.Current;
        CheckDeckCrafting(packs, catalog);
        var card = catalog.AllCards.Single(c => c.id == Card);
        var mixed = JsonConvert.DeserializeObject<CardCollection>(
            "{'copies':{'26077387':4},'printings':{'common':1,'rare':1,'ultra':1,'prismaticsecret':1}}");
        var slots = new DeckPrintings(mixed, catalog, packs);
        Assert.AreEqual((false, "PSE"), slots.Next(card));
        Assert.AreEqual((false, "UR"), slots.Next(card));
        Assert.AreEqual((false, "R"), slots.Next(card), "Alternate printings share the same supply");
        Assert.AreEqual((false, "N"), slots.Next(card));
        Assert.IsTrue(slots.Next(card).missing);
        Assert.AreEqual(4, mixed.Count(Card), "Showing a deck must never spend copies");
        Assert.AreEqual((false, "PSE"), new DeckPrintings(mixed, catalog, packs).Next(card));
        Assert.IsTrue(new DeckPrintings(new CardCollection(), catalog, packs).Next(card).missing);
        CheckReusedView();
        var inventory = JsonConvert.DeserializeObject<CardCollection>(
            "{'copies':{'26077387':10},'printings':{'common':3,'rare':3,'secret':4},'spirits':['era_duel_2000']}");
        var shop = new CardWorkshop(packs, catalog, inventory);
        Assert.Zero(inventory.Points);
        Assert.IsEmpty(shop.Options(DeckCatalog.PlayerCardId));
        Assert.IsEmpty(shop.Options(0));
        var options = shop.Options(Alternate);
        Assert.IsTrue(options.All(o => o.cardId == Card && o.productName == "Workshop test"));
        CollectionAssert.AreEqual(new[] { 50, 150, 500, 1500, 0, 0, 0 }, options.Select(o => o.craft));
        CollectionAssert.AreEqual(new[] { 10, 30, 100, 300, 600, 1000, 3000 }, options.Select(o => o.refund));
        Assert.IsNull(shop.Quote(options[0], 1, true));
        Assert.IsNull(shop.Quote(options[0], -1, false));
        Assert.IsNull(shop.Quote(options[0], 0, false));
        Assert.IsNull(shop.Quote(options[0], 4, false));
        Assert.IsNull(shop.Quote(options[0], int.MaxValue, true));
        var stale = shop.Quote(options[1], 1, false);
        var bulk = shop.Surplus();
        Assert.AreEqual(120, bulk.delta);
        Assert.AreEqual(2, bulk.items.Count);
        Assert.IsFalse(new CardWorkshop(packs, catalog, new CardCollection()).Commit(bulk));
        Assert.IsTrue(shop.Commit(bulk));
        Assert.IsFalse(shop.Commit(bulk));
        Assert.IsFalse(shop.Commit(stale));
        Assert.IsNull(shop.Quote(options[1], 1, false));
        Assert.IsNull(shop.Surplus());
        Assert.AreEqual(4, inventory.Count(Card));
        Assert.AreEqual(4, inventory.Count("secret"));
        Assert.Zero(inventory.Count("rare"));
        Assert.IsTrue(shop.Commit(shop.Quote(shop.Options(Card)[5], 4, false)));
        Assert.Zero(inventory.Count(Card));
        Assert.IsTrue(inventory.HasSpirit("era_duel_2000"));
        Assert.AreEqual(4120, inventory.Points);
        Assert.IsNull(shop.Quote(shop.Options(Card)[5], 1, true));
        Assert.IsTrue(shop.Commit(shop.Quote(shop.Options(Card)[1], 3, true)));
        Assert.IsTrue(shop.Commit(shop.Quote(shop.Options(Card)[0], 2, true)));
        Assert.IsTrue(shop.Commit(shop.Surplus()));
        Assert.AreEqual(3, inventory.Count(Card));
        Assert.AreEqual(3, inventory.Count("rare"));
        Assert.Zero(inventory.Count("common"));
        Assert.AreEqual(3590, inventory.Points);

        // Cards with no pack or only premium editions are craftable before discovery.
        var fresh = JsonConvert.DeserializeObject<CardCollection>("{'Points':500}");
        var fallback = new CardWorkshop(Packs(), catalog, fresh);
        var sr = fallback.Options(Card).Single();
        Assert.AreEqual("SR", sr.tier);
        Assert.AreEqual(sr.printingId, new CardWorkshop(Packs("secret"), catalog, fresh)
            .Options(Card).Single(o => o.craft > 0).printingId);
        Assert.IsTrue(fallback.Commit(fallback.Quote(sr, 1, true)));
        Assert.IsFalse(fresh.HasSpirit("era_duel_2000"));
        var restored = JsonConvert.DeserializeObject<CardCollection>(JsonConvert.SerializeObject(fresh));
        Assert.Zero(restored.Points);
        Assert.AreEqual(1, restored.Count(Card));
        Assert.AreEqual(1, restored.Count(sr.printingId));
        var updated = new CardWorkshop(packs, catalog, restored);
        var old = updated.Options(Card).Single(o => o.printingId == sr.printingId);
        Assert.Zero(old.craft);
        Assert.IsTrue(updated.Commit(updated.Quote(old, 1, false)));
        Assert.AreEqual(100, restored.Points);
        Assert.Zero(restored.Count(Card));
        Assert.IsTrue(new DeckPrintings(restored, catalog, packs).Next(card).missing);

        var full = JsonConvert.DeserializeObject<CardCollection>(
            "{'Points':2147483647,'copies':{'26077387':4},'printings':{'common':4}}");
        var overflow = new CardWorkshop(packs, catalog, full);
        Assert.IsNull(overflow.Surplus());
        Assert.IsNull(overflow.Quote(overflow.Options(Card)[0], 1, false));
        Assert.AreEqual(4, full.Count(Card));
    }

    static void CheckDeckCrafting(CardPacks packs, DeckCatalog catalog)
    {
        const int kagari = 63288573;
        var draft = catalog.Preview(@"{
            ""main"":[{""id"":26077388,""copies"":2}],
            ""extra"":[{""id"":63288573,""copies"":1}],
            ""side"":[{""id"":26077387,""copies"":1}]
        }");
        CardCollection Inventory(int points) => JsonConvert.DeserializeObject<CardCollection>(
            "{'copies':{'26077387':1},'printings':{'secret':1},'Points':" + points + "}");
        var poor = Inventory(599);
        var shop = new CardWorkshop(packs, catalog, poor);
        var plan = shop.QuoteMissing(draft);
        Assert.AreEqual(-600L, plan.delta);
        Assert.AreEqual(2, plan.items.Count);
        Assert.AreEqual(2, plan.items.Single(o => o.printingId == "common").quantity);
        Assert.AreEqual("SR", plan.items.Single(o => o.cardId == kagari).tier);
        Assert.IsFalse(shop.CanCommit(plan));
        Assert.IsFalse(shop.Commit(plan));
        Assert.AreEqual(599, poor.Points);
        Assert.AreEqual(1, poor.Count(Card));
        Assert.Zero(poor.Count(kagari));

        var exact = Inventory(600);
        shop = new CardWorkshop(packs, catalog, exact);
        plan = shop.QuoteMissing(draft);
        Assert.IsTrue(draft.RemoveSide(Card));
        Assert.IsFalse(shop.Commit(plan), "The draft changed after preview");
        Assert.AreEqual(600, exact.Points);
        Assert.IsTrue(draft.AddSide(catalog.AllCards.Single(c => c.id == Card)));
        string before = draft.Json();
        plan = shop.QuoteMissing(draft);
        Assert.IsTrue(shop.CanCommit(plan));
        Assert.IsTrue(shop.Commit(plan));
        Assert.AreEqual(3, exact.Count(Card));
        Assert.AreEqual(1, exact.Count("secret"));
        Assert.AreEqual(2, exact.Count("common"));
        Assert.AreEqual(1, exact.Count(kagari));
        Assert.Zero(exact.Points);
        Assert.IsFalse(shop.Commit(plan));
        var complete = shop.QuoteMissing(draft);
        Assert.IsEmpty(complete.items);
        Assert.IsFalse(shop.Commit(complete));
        Assert.AreEqual(before, draft.Json());
    }

    static void CheckReusedView()
    {
        var template = UnityEditor.AssetDatabase.LoadAssetAtPath<prefab_DuelCardView>(
            "Assets/Scenes/GameLoop/Duel/Card/DuelCardView.prefab");
        var root = UnityEngine.Object.Instantiate(template);
        try
        {
            var view = root.View;
            var fields = new UnityEditor.SerializedObject(view);
            var opacity = (UnityEngine.CanvasGroup)fields.FindProperty("faceOpacity").objectReferenceValue;
            var shade = (UnityEngine.GameObject)fields.FindProperty("missingShade").objectReferenceValue;
            var badge = (UnityEngine.GameObject)fields.FindProperty("rarityBadge").objectReferenceValue;
            var label = (scr_HoverableText)fields.FindProperty("rarityText").objectReferenceValue;
            view.SetInventory(false, "UR");
            Assert.IsTrue(badge.activeSelf);
            // In EditMode HoverableText queues its caption until Awake.
            Assert.AreEqual("UR", label.replaceText);
            float normal = opacity.alpha;
            view.SetInventory(true, null);
            Assert.IsTrue(shade.activeSelf);
            Assert.IsFalse(badge.activeSelf);
            Assert.Greater(opacity.alpha, 0);
            Assert.Less(opacity.alpha, normal);
            Assert.IsTrue(opacity.blocksRaycasts && opacity.interactable);
            view.SetInventory(false, null);
            Assert.AreEqual(normal, opacity.alpha);
            Assert.IsFalse(shade.activeSelf || badge.activeSelf);
        }
        finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
    }
}
