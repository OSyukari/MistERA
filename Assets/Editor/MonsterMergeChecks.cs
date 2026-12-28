using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class MonsterMergeChecks
{
    public static void Run(DeckCatalog catalog)
    {
        CardsDB.CardInfo Card(int code) => catalog.AllCards.Single(c => c.id == code);
        var variant = typeof(DeckCatalog).GetMethod("Variant", BindingFlags.NonPublic | BindingFlags.Instance);
        CardsDB.CardInfo View(CardInstance recipe) =>
            (CardsDB.CardInfo)variant.Invoke(catalog, new object[] { recipe });
        var finmel = Card(34541940);
        var theo = Card(96891787);
        Assert.IsFalse(MonsterMerge.TryCreate(finmel, finmel, out _, out _));
        Assert.IsFalse(MonsterMerge.TryCreate(finmel, Card(63288573), out _, out _));
        Assert.IsTrue(MonsterMerge.TryCreate(finmel, theo, out var instance, out var reason), reason);
        Assert.AreEqual(7, instance.merge.primaryMask);
        Assert.AreEqual(7, instance.merge.secondaryMask);
        instance.merge.secondaryAtk = instance.merge.secondaryRace = true;
        var all = View(instance);
        Assert.AreEqual(finmel.eraCharacter, all.eraCharacter);
        Assert.AreEqual(finmel.level, all.level);
        Assert.AreEqual(theo.atk, all.atk);
        Assert.AreEqual(theo.race, all.race);
        Assert.Contains("Dogmatika", all.tags);
        Assert.Contains("Artmage", all.tags);
        Assert.IsTrue(OcgDuelHost.Supports((uint)all.id));
        Assert.IsTrue(OcgLibrary.TryGetCard((uint)all.id, out var row));
        Assert.AreEqual(theo.atk, row.atk);
        Assert.AreEqual(2u, row.race);
        Assert.AreEqual(7u, row.level);

        var entry = new JObject
        {
            ["id"] = instance.baseCardId, ["copies"] = 1, ["uuid"] = instance.uuid.ToString("D"),
            ["merge"] = JObject.FromObject(instance.merge)
        };
        var portable = new JObject { ["main"] = new JArray(entry), ["extra"] = new JArray() };
        var preview = catalog.Preview(portable.ToString());
        Assert.AreEqual(1, preview.Count(all.id));
        Assert.AreEqual(1, catalog.Preview(preview.Json()).Count(all.id));
        entry["merge"]["version"] = "obsolete";
        Assert.Throws<JsonSerializationException>(() => catalog.Preview(portable.ToString()));
        entry["merge"]["version"] = instance.merge.version;
        entry["merge"]["primaryMask"] = 8;
        Assert.Throws<JsonSerializationException>(() => catalog.Preview(portable.ToString()));

        var snapshot = CustomCards.Snapshot(new[] { new[] { (uint)all.id } }, null);
        var restored = JsonConvert.DeserializeObject<Dictionary<int, CardInstance>>(JsonConvert.SerializeObject(snapshot));
        CustomCards.Restore(restored);
        instance.merge.primaryMask = 1;
        instance.merge.secondaryMask = 4;
        var selected = View(instance);
        Assert.AreNotEqual(all.id, selected.id);
        Assert.AreEqual(7, snapshot[all.id].merge.primaryMask);
        Assert.IsTrue(MonsterMerge.TryCreate(Card(14558127), Card(24079759), out var cost, out reason), reason);
        cost.merge.secondaryMask = 2;
        var paired = View(cost);
        VerifyNative((uint)all.id, (uint)selected.id, (uint)paired.id);
    }

    static void VerifyNative(uint all, uint selected, uint paired)
    {
        using var duel = OcgDuel.Create(192);
        var errors = new List<string>();
        const string probe = "monster_merge_check.lua";
        void OnError(IntPtr handle, string message) { if (handle == duel.Handle) errors.Add(message); }
        OcgLibrary.ScriptError += OnError;
        try
        {
            duel.AddCard(all, 0, 0, 4, 0, 1);
            duel.AddCard(selected, 0, 0, 4, 1, 1);
            duel.AddCard(paired, 0, 0, 4, 2, 1);
            duel.AddCard(34541940, 0, 0, 4, 3, 1);
            duel.AddCard(96891787, 0, 0, 4, 4, 1);
            duel.AddCard(all, 0, 0, 1, 0, 8);
            duel.AddCard(all, 1, 1, 4, 0, 1);
            OcgLibrary.SetVirtualScript(probe, @"
                local c=Duel.GetFieldCard(0,LOCATION_MZONE,0)
                assert(c:IsCode(34541940) and c:IsCode(96891787))
                assert(c:IsSetCard(0x1cd) and c:IsSetCard(0x145))
                assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_DECK,0,1,nil,34541940))
                assert(Duel.IsExistingMatchingCard(Card.IsCode,0,LOCATION_DECK,0,1,nil,96891787))
                assert(Duel.IsExistingMatchingCard(Card.IsSetCard,0,LOCATION_DECK,0,1,nil,0x145))");
            Assert.IsTrue(duel.LoadScript(probe), string.Join("\n", errors));
            Assert.IsEmpty(errors, string.Join("\n", errors));
            var inspect = typeof(OcgInspection).GetMethod("Card", BindingFlags.NonPublic | BindingFlags.Static);
            List<OcgEffectInfo> Effects(int index)
            {
                var result = new List<OcgEffectInfo>();
                Assert.IsTrue((bool)inspect.Invoke(null, new object[] { duel, 0, 4, index, result, 0 }));
                return result;
            }
            var full = Effects(0);
            Assert.IsTrue(full.Any(e => e.Code == 42));
            Assert.IsTrue(full.Any(e => e.Code == 71));
            CollectionAssert.AreEquivalent(new uint[] { 34541940, 34541941, 96891787, 96891788 },
                full.Where(e => e.Maximum != 0).Select(e => e.CountCode));
            var chosen = Effects(1);
            CollectionAssert.AreEquivalent(new uint[] { 34541940, 96891788 },
                chosen.Where(e => e.Maximum != 0).Select(e => e.CountCode));
            var clones = Effects(2);
            Assert.AreEqual(2, clones.Count(e => e.CountCode == 24079760));
            Assert.IsTrue(clones.Any(e => e.CountCode == 14558127 && e.CostLine != 0));
        }
        finally
        {
            OcgLibrary.ScriptError -= OnError;
            OcgLibrary.RemoveVirtualScript(probe);
        }
    }
}
