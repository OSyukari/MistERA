using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;
using Card = CardsDB.CardInfo;

public static class DuelMaterialChecks
{
    // Native offer matrix captured from the local MDPro3 core with DuelAI's
    // projected_game. Each row uses two face-up monsters in slots 0/1, a
    // single Extra Deck candidate and, only for Fusion, 24094655 in hand.
    // Match the resulting special summon (or spell activation) availability.
    private const string Fixture = @"{""data"":[
        {""id"":1,""name"":""A"",""type"":""Normal Monster"",""level"":4},
        {""id"":2,""name"":""B"",""type"":""Normal Monster"",""level"":4},
        {""id"":3,""name"":""C"",""type"":""Normal Monster"",""level"":3},
        {""id"":4,""name"":""T"",""type"":""Effect Monster"",""level"":4,""tuner"":true},
        {""id"":5,""name"":""D"",""type"":""Effect Monster"",""level"":5},
        {""id"":6,""name"":""L2"",""type"":""Link Monster"",""linkRating"":2,
            ""recipe"":{""kind"":""Link""}},
        {""id"":7,""name"":""L3"",""type"":""Link Monster"",""linkRating"":3,
            ""recipe"":{""kind"":""Link"",""max"":3}},
        {""id"":8,""name"":""S"",""type"":""Synchro Monster"",""level"":8,
            ""recipe"":{""kind"":""Synchro"",""max"":8}},
        {""id"":9,""name"":""X"",""type"":""XYZ Monster"",""level"":4,
            ""recipe"":{""kind"":""Xyz""}},
        {""id"":10,""name"":""F"",""type"":""Fusion Monster"",""level"":7,
            ""recipe"":{""kind"":""Fusion"",""roles"":[
                {""min"":2,""max"":2,""anyOf"":[{""cardId"":5}]}]}},
        {""id"":11,""name"":""Mixed"",""type"":""Fusion Monster"",
            ""recipe"":{""kind"":""Fusion"",""max"":3,""distinctNames"":true,""roles"":[
                {""max"":2,""tuner"":false,""anyOf"":[{""minLevel"":4},{""cardId"":3}]},
                {""anyOf"":[{""cardId"":1}]}]}},
        {""id"":12,""name"":""Spell"",""type"":""Spell Card""}
    ]}";

    public static void Run()
    {
        var db = CardsDB.LoadJson(CardsDB.LoadJson(Fixture).ToJson());
        Card a = db.GetDefinition(1), b = db.GetDefinition(2), c = db.GetDefinition(3),
            t = db.GetDefinition(4), d = db.GetDefinition(5);
        // A=43096270 B=15025844 C=88819587 T=95621257 D=31786629
        Card l2 = db.GetDefinition(6), l3 = db.GetDefinition(7); // 77637979, 67598234
        var synchro = db.GetDefinition(8).recipe; // 44508097
        var xyz = db.GetDefinition(9).recipe; // 12014404
        var fusion = db.GetDefinition(10).recipe; // 54752875
        Assert.IsTrue(synchro.Matches(new[] { t, a }));
        Assert.IsFalse(synchro.Matches(new[] { a, b }));
        Assert.IsFalse(synchro.Matches(new[] { t, t }));
        Assert.IsFalse(synchro.Matches(new[] { t, c }));
        Assert.IsTrue(xyz.Matches(new[] { a, b }));
        Assert.IsFalse(xyz.Matches(new[] { a, c }));
        Assert.IsTrue(l2.recipe.Matches(new[] { l2, a }));
        Assert.IsTrue(l3.recipe.Matches(new[] { l2, a }));
        Assert.IsFalse(l3.recipe.Matches(new[] { a, b }));
        Assert.IsFalse(l3.recipe.Matches(new[] { l3, a }));
        Assert.IsTrue(fusion.Matches(new[] { d, d })); // Two slots can share a definition.
        Assert.IsFalse(fusion.Matches(new[] { a, d }));

        CollectionAssert.AreEqual(new[] { 5 }, fusion.CandidateIds);
        Assert.AreEqual(CardZone.Attached, xyz.MaterialDestination);
        Assert.AreEqual(CardZone.Graveyard, synchro.MaterialDestination);
        Assert.IsFalse(xyz.Accepts(db.GetDefinition(9))); // Rank is not level.
        Assert.IsFalse(l2.recipe.Accepts(db.GetDefinition(12)));
        Assert.IsTrue(l3.recipe.Matches(new[] { a, b, c }));
        var mixed = db.GetDefinition(11).recipe;
        Assert.IsTrue(mixed.Matches(new[] { a, b })); // Broad role must release A.
        Assert.IsTrue(mixed.Matches(new[] { b, a }));
        Assert.IsTrue(mixed.Matches(new[] { a, b, c }));
        Assert.IsFalse(mixed.Matches(new[] { a, a }));
        Assert.IsFalse(mixed.Matches(new[] { a, t }));
        Assert.IsFalse(mixed.Matches(new[] { b, d }));
        Assert.IsFalse(mixed.Accepts(CardsDB.LoadJson(Fixture).GetDefinition(1)));
        foreach (string invalid in new[] {
            Fixture.Replace("\"cardId\":5", "\"cardId\":77"),
            Fixture.Replace("\"linkRating\":2", "\"linkRating\":1"),
            Fixture.Replace("\"min\":2", "\"min\":3"),
            Fixture.Replace("\"tuner\":false", "\"tuner\":1"),
            Fixture.Replace("\"kind\":\"Link\"", "\"kind\":\"Invalid\"")
        })
            Assert.Catch<JsonException>(() => CardsDB.LoadJson(invalid));
    }
}
