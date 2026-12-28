using System;
using System.IO;
using System.Linq;
using System.Reflection;
using MistEra.Duels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class CollectionIntegrationChecks
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(DeckCatalog catalog)
    {
        var a = catalog.AllCards.Single(x => x.id == 34541940);
        var b = catalog.AllCards.Single(x => x.id == 96891787);
        Assert.IsTrue(MonsterMerge.TryCreate(a, b, out var recipe, out var reason), reason);
        var cards = new CardCollection();
        var packs = CardPacks.LoadInstalled();
        var shop = new CardWorkshop(packs, catalog, cards);
        string first = shop.Options(a.id).First().printingId;
        string second = shop.Options(b.id).First().printingId;
        JsonConvert.PopulateObject(new JObject
        {
            ["copies"] = new JObject { [a.id.ToString()] = 1, [b.id.ToString()] = 1 },
            ["printings"] = new JObject { [first] = 1, [second] = 1 }
        }.ToString(), cards);
        var args = new object[] { catalog, recipe, shop.Options(a.id).First(), shop.Options(b.id).First() };
        var reserve = typeof(CardCollection).GetMethod("Reserve", Hidden);
        Assert.AreEqual(true, reserve.Invoke(cards, args));
        Assert.AreEqual(false, reserve.Invoke(cards, args));
        Assert.AreEqual(0, cards.Count(first) + cards.Count(second));
        var card = (CardsDB.CardInfo)typeof(DeckCatalog).GetMethod("Variant", Hidden).Invoke(catalog, new object[] { recipe });
        var draft = new DuelDecks.Draft();
        Assert.IsTrue(draft.Add(card));
        Assert.IsTrue(draft.AddSide(a));
        Assert.IsTrue(draft.AddSide(a));
        Assert.IsFalse(draft.Add(a));
        Assert.IsTrue(draft.Add(b));
        Assert.IsTrue(draft.Add(b));
        Assert.IsFalse(draft.AddSide(b));
        var snapshot = catalog.Preview(draft.Json());
        Assert.AreEqual(1, snapshot.Count(card.id));
        Assert.IsTrue(new CardWorkshop(packs, catalog, new CardCollection()).QuoteMissing(snapshot).unavailable.Any());
        var restored = JsonConvert.DeserializeObject<CardCollection>(JsonConvert.SerializeObject(cards));
        Assert.AreEqual(1, restored.Count(card.id));
        var list = (System.Collections.IList)typeof(CardCollection).GetProperty("Reservations", Hidden).GetValue(restored);
        var release = typeof(CardCollection).GetMethod("Release", Hidden);
        var token = new[] { list[0] };
        Assert.AreEqual(true, release.Invoke(restored, token));
        Assert.AreEqual(false, release.Invoke(restored, token));
        Assert.AreEqual(1, restored.Count(first));
        Assert.AreEqual(1, restored.Count(second));
        Assert.AreEqual(0, restored.Count(card.id));
        Tournament(catalog);
    }

    static void Tournament(DeckCatalog catalog)
    {
        Assert.AreEqual(15, ShopTournament.NextSaturday(10, 0));
        Assert.AreEqual(22, ShopTournament.NextSaturday(16, 6));
        var deck = catalog.Preview(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "SkyStriker.json")));
        var json = JObject.Parse(deck.Json());
        var main = (JArray)json["main"];
        if (!(json["side"] is JArray side) || side.Count == 0)
        {
            int id = catalog.AllCards.First(c => c.id == 34541940 || c.id == 96891787).id;
            json["side"] = new JArray(new JObject { ["id"] = id, ["copies"] = 1 });
        }
        int outgoing = (int)main[0]["id"];
        int incoming = (int)json["side"][0]["id"];
        var entry = new ShopTournament { saturday = 15, owner = 42, registered = json.ToString(),
            current = json.ToString(), opponents = new TournamentDecks.Entry[3] };
        Assert.IsFalse(entry.Ready(14, 42));
        Assert.IsFalse(entry.Ready(15, 41));
        Assert.IsTrue(entry.Ready(15, 42));
        Assert.IsFalse(entry.Swap(catalog, outgoing, incoming));
        entry.playing = true;
        Assert.AreEqual(0, entry.Resolve(0));
        Assert.IsTrue(entry.Swap(catalog, outgoing, incoming));
        Assert.AreNotEqual(entry.registered, entry.current);
        Assert.AreEqual(deck.Main, entry.Snapshot(catalog).main);
        entry = JsonConvert.DeserializeObject<ShopTournament>(JsonConvert.SerializeObject(entry));
        Assert.AreEqual(1, entry.wins);
        var loss = JsonConvert.DeserializeObject<ShopTournament>(JsonConvert.SerializeObject(entry));
        loss.playing = true;
        Assert.AreEqual(500, loss.Resolve(1));
        Assert.AreEqual(0, loss.Resolve(1));
        entry.playing = true;
        Assert.AreEqual(0, entry.Resolve(2));
        Assert.AreEqual(1, entry.wins);
        entry.playing = true;
        Assert.AreEqual(0, entry.Resolve(0));
        entry.playing = true;
        Assert.AreEqual(3000, entry.Resolve(0));
        Assert.AreEqual(0, entry.Resolve(0));
        Assert.IsFalse(entry.Ready(15, 42));
    }
}
