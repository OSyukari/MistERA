using System.IO;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class EraCatalogChecks
{
    public static void Run()
    {
        var catalog = DuelCatalog.Current;
        var translations = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(
            Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_Duel.json")))["Dictionary"]["Entries"];
        foreach (var card in catalog.AllCards.Where(c => c.tags?.Contains("E.R.A") == true))
            foreach (var effect in card.abilities)
                Assert.IsNotEmpty((string)translations["zh-cn"]["duel_" + effect.id.Replace(' ','_')],
                    card.name + " · " + effect.id);
        CardsDB Load(string deck) => catalog.FromJson(
            File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, deck + ".json")));

        foreach (var (module, count) in new[] { ("EraGoblin", 13), ("EraDogmarra", 15), ("EraMachines", 19) })
        {
            var deck = Load(module);
            Assert.AreEqual(40, deck.data.Where(c => c.recipe == null).Sum(c => c.copies), module);
            Assert.AreEqual(15, deck.data.Where(c => c.recipe != null).Sum(c => c.copies), module);
            var members = deck.data.Where(c => catalog.Module(c.id) == module && c.type != "Token").ToArray();
            Assert.AreEqual(count, members.Length, module);
            foreach (var card in members)
            {
                Assert.Greater(card.copies, 0, card.name);
                Assert.IsFalse(string.IsNullOrWhiteSpace(card.desc), card.name);
                CollectionAssert.Contains(card.tags, "E.R.A");
            }
        }

        foreach (var deckName in new[] { "EraAlive", "EraCrysisters", "EraSexPatron", "EraIndecenturion", "EraShadDOLL" })
        {
            var deck = Load(deckName);
            Assert.AreEqual(40, deck.data.Where(c => c.recipe == null).Sum(c => c.copies), deckName);
            Assert.AreEqual(15, deck.data.Where(c => c.recipe != null).Sum(c => c.copies), deckName);
        }

        var legacy = Load("EvilTwin");
        var era = legacy.data.Where(c => c.tags?.Contains("E.R.A") == true).ToArray();
        Assert.AreEqual(276, era.Length);
        Assert.IsTrue(era.All(c => c.copies == 0));
        CollectionAssert.AreEquivalent(new[] { 159773, 179776, 139907, 139911, 159647, 666, 159793, 179530, 139614, 199700, 179680, 139714 },
            era.Where(c => c.type == "Token").Select(c => c.id));
        CollectionAssert.AreEquivalent(Enumerable.Range(79840, 9),
            era.Where(c => catalog.Module(c.id) == "EraMindControl").Select(c => c.id));

        // The two Kama tokens share a display name but only one has linked identities.
        var db = CardsDB.LoadJson(legacy.ToJson());
        CardsDB.CardInfo Card(int id) => db.GetDefinition(id);
        Assert.AreEqual(Card(159773).name, Card(179776).name);
        CollectionAssert.AreEqual(new[] { 1880, 1881, 1888 }, Card(159773).eraLinks);
        Assert.IsNull(Card(179776).eraLinks);
        CollectionAssert.AreEqual(new[] { 1880, 1884 }, Card(59775).eraLinks);
        foreach (int id in new[] { 39773, 59773, 59774 })
            CollectionAssert.AreEqual(new[] { 1883 }, Card(id).eraLinks);
        foreach (int id in new[] { 39770, 39771, 39772 })
            Assert.IsTrue(Card(id).specialOnly && Card(id).recipe == null, Card(id).name);
        Assert.IsNull(Card(39771).eraGender);
        Assert.IsTrue(Card(39773).tuner);
        Assert.AreEqual(3, Card(59651).linkRating);
        Assert.IsTrue(Card(59651).recipe.Matches(new[] { Card(59650), Card(39650), Card(39651) }));
        Assert.IsFalse(Card(59651).recipe.Matches(new[] { Card(39652), Card(39650), Card(39651) }));
        Assert.IsTrue(Card(59775).recipe.Matches(new[] { Card(39776), Card(39774) }));
        Assert.IsTrue(Card(59773).recipe.Matches(new[] { Card(39773), Card(39774) }));
        Assert.IsFalse(Card(59773).recipe.Matches(new[] { Card(39773), Card(39770) }));
        Assert.IsTrue(Card(39907).recipe.Matches(new[] { Card(39901), Card(39903), Card(39904) }));
        Assert.IsFalse(Card(39907).recipe.Matches(new[] { Card(39906), Card(39903), Card(39904) }));
        // EraBranded + Branded/Despia/Dogmatika/Tri-Brigade recipes & metadata
        Assert.IsTrue(Card(59740).recipe.Matches(new[] { Card(62962630), Card(39630) }));
        Assert.IsTrue(Card(59740).recipe.Matches(new[] { Card(45005708), Card(60303688), Card(69680031) }));
        Assert.IsFalse(Card(59740).recipe.Matches(new[] { Card(62962630), Card(95679145) }));
        Assert.IsTrue(Card(6855503).recipe.Matches(new[] { Card(62962630), Card(60303688) }));
        Assert.IsTrue(Card(18666161).recipe.Matches(new[] { Card(99456344), Card(60303688), Card(68468459) }));
        Assert.IsTrue(Card(26847978).recipe.Matches(new[] { Card(56196385), Card(39633) }));
        CollectionAssert.Contains(Card(79778).generatedCards, 68468459);
    }
}
