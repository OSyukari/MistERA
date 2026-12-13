using System.Collections.Generic;
using System.IO;
using MistEra.Duels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class CardDefinitionTests
{
    private static string Read(string file) =>
        File.ReadAllText(Path.Combine(Application.dataPath, "Scripts", file));

    [Test]
    public void CardCatalogRoundTripAndTargetSelection()
    {
        DuelResponseChecks.Run();
        DuelMaterialChecks.Run();
        DuelStateChecks.Run();
        var live = CardsDB.LoadJson(Read("LiveTwin.json"));
        DuelEquipmentChecks.Run(live);
        DuelWatchChecks.Run(live);
        LiveTwinChecks.Run(CardsDB.LoadJson(live.ToJson()));
        DeckAnalysisChecks.Run(live);
        ComboDiscoveryChecks.Run(live);
        var legacy = CardsDB.LoadJson(Read("cardsData.json"));
        Assert.AreEqual(23, legacy.data.Count);
        Assert.AreEqual("Albion the Branded Dragon", legacy.GetDefinition(87746184).name);
        var copy = CardsDB.LoadJson(legacy.ToJson());
        foreach (var card in legacy.data)
        {
            var other = copy.GetDefinition(card.id);
            Assert.AreEqual(card.desc, other.desc);
            Assert.IsEmpty(other.effects);
            Assert.IsTrue(JToken.DeepEquals(card.card_sets, other.card_sets));
            if (card.type == "Spell Card") Assert.AreEqual(CardAttribute.None, other.attribute);
        }

        string example = Read("CardExamples.json");
        var first = CardsDB.LoadJson(example);
        string saved = first.ToJson();
        StringAssert.DoesNotContain("Assembly-CSharp", saved);
        StringAssert.DoesNotContain("CandidateIds", saved);
        var db = CardsDB.LoadJson(saved);
        var effects = db.GetDefinition(900001).effects;
        Assert.IsInstanceOf<MoveCards>(effects[0]);
        Assert.IsInstanceOf<MoveSelf>(effects[1]);
        CollectionAssert.AreEqual(new[] { 900002 }, effects[0].CandidateIds);
        CollectionAssert.AreEqual(new[] { 900001 }, effects[1].CandidateIds);
        var position = new CardPosition(db);
        int source = position.Add(900001, CardZone.Graveyard);
        int twin = position.Add(900001, CardZone.Graveyard);
        int target = position.Add(900002, CardZone.Deck);
        int otherCopy = position.Add(900002, CardZone.Hand);
        int unrelated = position.Add(900003, CardZone.Deck);
        Assert.IsFalse(first.GetDefinition(900001).effects[0].CanSelect(position, source, target));
        var slots = new List<int> { -1 };
        effects[0].CollectTargets(position, source, slots);
        CollectionAssert.AreEqual(new[] { target }, slots);
        Assert.IsFalse(effects[0].CanSelect(position, otherCopy, target));
        Assert.IsFalse(effects[0].TryApply(position, source, new[] { unrelated }));
        Assert.IsTrue(effects[0].TryApply(position, source, slots));
        Assert.AreEqual(CardZone.Hand, position.Zone(target));
        Assert.IsFalse(effects[0].TryApply(position, source, slots));
        Assert.IsFalse(effects[1].TryApply(position, source, new[] { twin }));
        Assert.IsTrue(effects[1].TryApply(position, source, new[] { source }));
        Assert.AreEqual(CardZone.Graveyard, position.Zone(twin));
        Assert.AreEqual(CardZone.Hand, position.Zone(source));

        var pairJson = JObject.Parse(example);
        pairJson["data"][0]["effects"][0]["count"] = 2;
        var pairs = CardsDB.LoadJson(pairJson.ToString());
        var pair = pairs.GetDefinition(900001).effects[0];
        var state = new CardPosition(pairs);
        int origin = state.Add(900001, CardZone.Monster);
        int a = state.Add(900002, CardZone.Deck);
        int b = state.Add(900002, CardZone.Deck);
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a }));
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a, a }));
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a, -1 }));
        Assert.AreEqual(CardZone.Deck, state.Zone(a));
        Assert.IsTrue(pair.TryApply(state, origin, new[] { a, b }));
        Assert.AreEqual(CardZone.Hand, state.Zone(a));
        Assert.AreEqual(CardZone.Hand, state.Zone(b));

        foreach (string invalid in new[] {
            example.Replace("MoveSelf", "UnknownEffect"),
            example.Replace("MoveCards", "System.IO.FileInfo, mscorlib"),
            example.Replace("MoveSelf", "MoveSelf, Assembly-CSharp"),
            example.Replace("900003", "900002"),
            example.Replace("900003", "900003.25"),
            example.Replace("\"gather\"", "123"),
            example.Replace("\"filter\":", "\"count\": 1.5, \"filter\":"),
            example.Replace("\"filter\":", "\"count\": null, \"filter\":"),
            example.Replace("\"filter\":", "\"excludeSelf\": 1, \"filter\":"),
            example.Replace("\"maxLevel\": 3", "\"cardId\": 900002.1"),
            example.Replace("return", "gather"),
            example.Replace("maxLevel", "unknownField"),
            example.Replace("maxLevel", "cardId"),
            example.Replace("Graveyard", "NoZone"),
            example.Replace("Graveyard", "Attached"),
            example.Replace("Graveyard", "Deck, Hand"),
            example.Replace("WIND", "WATER, FIRE"),
            example.Replace("Graveyard", "Hand"),
            example.Replace("\"maxLevel\": 3", "\"minLevel\": 4, \"maxLevel\": 3"),
            example.Replace("\"filter\":", "\"count\": 0, \"filter\":")
        })
            Assert.Catch<JsonException>(() => CardsDB.LoadJson(invalid), invalid);
    }
}
