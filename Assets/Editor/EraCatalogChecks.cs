using System.Collections.Generic;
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

        foreach (var (module, count) in new[] { ("EraGoblin", 13), ("EraDogmarra", 15), ("EraMachines", 19), ("EraASkyStriker", 12), ("EraIndecenturion", 8), ("EraSexPatron", 14), ("EraShadDOLL", 6), ("EraDragonmaid", 11), ("EraArgostars", 5), ("EraWaterKin", 12), ("EraPinzhen", 12) })
        {
            var deck = Load(module);
            int mainCount = deck.data.Where(c => c.recipe == null).Sum(c => c.copies);
            int extraCount = deck.data.Where(c => c.recipe != null).Sum(c => c.copies);
            Assert.Greater(mainCount, 0, module + " main");
            Assert.LessOrEqual(extraCount, 15, module + " extra");
            var members = deck.data.Where(c => catalog.Module(c.id) == module && c.type != "Token").ToArray();
            Assert.AreEqual(count, members.Length, module);
            foreach (var card in members)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(card.desc), card.name);
                CollectionAssert.Contains(card.tags, "E.R.A");
            }
        }

        foreach (var deckName in new[] { "EraAlive", "EraCrysisters" })
        {
            var deck = Load(deckName);
            Assert.Greater(deck.data.Where(c => c.recipe == null).Sum(c => c.copies), 0, deckName);
            Assert.LessOrEqual(deck.data.Where(c => c.recipe != null).Sum(c => c.copies), 15, deckName);
        }

        var legacy = Load("EvilTwin");
        var era = legacy.data.Where(c => c.tags?.Contains("E.R.A") == true).ToArray();
        Assert.AreEqual(349, era.Length);
        Assert.IsTrue(era.All(c => c.copies == 0));
        CollectionAssert.AreEquivalent(new[] { 159773, 179776, 139907, 139911, 159647, 666, 159793, 179530, 139614, 199700, 179680, 139714,
                100050, 100051, 100052, 100053, 100054, 100055, 100056, 100057, 100058, 100059, 100060, 100061, 100062, 100063, 100064, 100065, 100067 },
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
        // Story OCG cards: eraLinks keeps the identity number, eraCharacter names the duelist character.
        var ocgLinks = new Dictionary<int, int[]>
        {
            [60303688] = new[] { 1880 }, [69680031] = new[] { 1881 }, [45883110] = new[] { 1883 },
            [68468459] = new[] { 1884 }, [62962630] = new[] { 1885 }, [48654323] = new[] { 1888 },
            [26847978] = new[] { 1890 }, [56196385] = new[] { 1891 }, [25592142] = new[] { 1930 }
        };
        foreach (var pair in ocgLinks)
        {
            CollectionAssert.AreEqual(pair.Value, Card(pair.Key).eraLinks, Card(pair.Key).name);
            Assert.AreEqual("era_duel_" + pair.Value[0], Card(pair.Key).eraCharacter, Card(pair.Key).name);
        }
        CardsDB.CardInfo Find(int id) => catalog.AllCards.First(c => c.id == id);
        foreach (int id in new[] { 6000, 6001, 6002, 6003, 6004, 6005, 6006, 6008, 6010, 6011, 6012, 6013, 6014,
            6015, 6016, 6017, 6018, 6019, 6020, 6021, 6022, 6025, 6026, 6027, 6028, 6029, 6030, 6031, 6032, 6034 })
            Assert.AreEqual("era_duel_" + id, Find(id).eraCharacter, Find(id).name);
        Assert.AreEqual("Campaign1_Char_Ako", Find(6033).eraCharacter);
        Assert.AreEqual("Campaign1_Char_Yuuka", Find(6007).eraCharacter);
        Assert.IsNull(Find(6033).eraLinks);
    }
}
