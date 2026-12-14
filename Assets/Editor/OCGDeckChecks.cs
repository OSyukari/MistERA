using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

public static class OCGDeckChecks
{
    public static void Run(DeckCatalog catalog, CardsDB db)
    {
        Check("Elfnote", new[] { 90875418, 62368221, 99753860, 36270527, 36709484, 82833574, 37279096, 71599345, 65424481, 5559570, 31822037, 4063756, 60344723 });
        Check("RaiseMoon", new[] { 75934716, 74212164, 11333460, 10611873, 47605577, 47828069, 46983930, 72978038, 9362643, 73090586, 9484285, 23956724 });
        Check("SkyStriker", new int[0]);
        CheckTribute();

        void Check(string name, int[] pending)
        {
            string path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, name + ".ydk");
            string[] rows = File.ReadAllLines(path);
            Assert.AreEqual("#main", rows[1]);
            Assert.AreEqual("#extra", rows[42]);
            Assert.AreEqual("!side", rows[58]);
            Assert.AreEqual(74, rows.Length);
            var all = rows.Where(r => !r.StartsWith("#") && !r.StartsWith("!")).Select(int.Parse).ToArray();
            Assert.IsTrue(all.All(id => id > 0) && all.GroupBy(id => id).All(g => g.Count() <= 3));
            var known = db.data.ToDictionary(c => c.id);
            var absent = all.Take(55).Distinct().Where(id => !known.ContainsKey(id)).ToArray();
            CollectionAssert.AreEquivalent(pending, absent, name);
            for (int i = 0; i < 55; i++)
                if (known.TryGetValue(all[i], out var card))
                    Assert.AreEqual(i >= 40, card.recipe != null, card.name);
            if (pending.Length == 0) return;
            var error = Assert.Throws<JsonSerializationException>(() => catalog.FromYdk(File.ReadAllText(path)));
            Assert.AreEqual("Unknown card IDs " + string.Join(", ", pending.OrderBy(id => id)), error.Message);
        }
    }

    private static void CheckTribute()
    {
        var fixture = CardsDB.LoadJson(@"{""data"":[
            {""id"":1,""name"":""Source"",""type"":""Spell Card"",""abilities"":[
                {""id"":""tribute"",""from"":""BackRow"",""cost"":{""zone"":""Hand"",""also"":[""Monster""]},
                 ""payTo"":""Graveyard"",""payAs"":""Tribute"",""steps"":[{""$type"":""Life"",""amount"":100}]}]},
            {""id"":2,""name"":""Material"",""type"":""Normal Monster""}
        ]}");
        var s = new DuelState(fixture);
        int source = s.Add(1, 0, CardZone.BackRow);
        int spell = s.Add(1, 0, CardZone.Hand);
        int monster = s.Add(2, 0, CardZone.Hand);
        Assert.IsFalse(s.TryActivate(0, source, 0, spell));
        Assert.IsTrue(s.TryActivate(0, source, 0, monster));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(monster));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(8100, s.Life(0));
    }
}
