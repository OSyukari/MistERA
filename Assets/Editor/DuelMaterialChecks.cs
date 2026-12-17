using MistEra.Duels;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using static MistEra.Duels.CardZone;
using Newtonsoft.Json;
using NUnit.Framework;
using Card = CardsDB.CardInfo;

public static class DuelMaterialChecks
{
    public static void CheckGeneratedMaterials(CardsDB db)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var move = typeof(DuelState).GetMethod("Move", flags);
        bool Move(DuelState s, int card, CardZone zone, int parent = -1,
            bool byEffect = false, bool procedure = false) =>
            (bool)move.Invoke(s, new object[] { card, zone, zone == Monster ? MoveReason.Summon : MoveReason.Move,
                -1, parent, procedure, false, -1, byEffect, false, false, false, -1, false, null });
        var board = new DuelState(db);
        int host = board.Add(59791, 0, Monster);
        int other = board.Add(59794, 0, Monster);
        int victim = board.Add(59792, 1, Monster);
        int real = board.Add(59790, 0, Monster);
        Assert.IsTrue(Move(board, real, Attached, host));
        Assert.IsFalse(board.AddMaterialTokens(victim, 1));
        Assert.IsFalse(board.AddMaterialTokens(host, 0));
        int first = board.Count, second = first + 1;
        Assert.IsTrue(board.AddMaterialTokens(host, 2));
        Assert.IsTrue(board.IsMaterialToken(first));
        Assert.AreEqual(host, board.AttachedTo(first));
        Assert.AreEqual(board.VisibleId(0, first), board.VisibleId(1, first));
        Assert.AreNotEqual(0, board.VisibleId(1, first));
        Assert.IsNull(board.VisibleAttack(0, first));
        Assert.IsNull(board.VisibleDefense(1, first));
        Assert.IsFalse(Move(board, first, Attached, victim));
        Assert.IsFalse(Move(board, first, Hand));
        Assert.IsTrue(Move(board, first, Attached, other));
        Assert.AreEqual(other, board.AttachedTo(first));
        Assert.IsTrue(Move(board, first, Attached, host));
        var rankUp = board.Fork();
        int overlay = rankUp.Add(64626565, 0, ExtraDeck);
        Assert.IsTrue(rankUp.TrySummon(0, overlay, new[] { host }));
        foreach (int slot in new[] { first, second, real, host }) Assert.AreEqual(overlay, rankUp.AttachedTo(slot));
        Assert.IsTrue(Move(rankUp, overlay, Graveyard));
        Assert.AreEqual(None, rankUp.Zone(first));
        Assert.AreEqual(None, rankUp.Zone(second));
        Assert.AreEqual(Graveyard, rankUp.Zone(real));

        var costAllowed = typeof(DuelState).GetMethod("CostAllowed", flags);
        var cost = new DuelAbility
        {
            cost = new CardQuery { zone = Attached, attachedToSelf = true },
            payTo = Graveyard, steps = new List<DuelAction> { new LifeAction() }
        };
        bool Allowed(int slot) => (bool)costAllowed.Invoke(board, new object[] { cost, 0, host, slot });
        Assert.IsTrue(Allowed(real));
        Assert.IsFalse(Allowed(first), "Explicitly sending a card to the GY is not detachment");
        cost.detach = 1;
        Assert.IsTrue(Allowed(first));
        cost.cost.filter = new CardFilter { monster = true };
        Assert.IsTrue(Allowed(real));
        Assert.IsFalse(Allowed(first));
        cost.cost.filter = new CardFilter { eraGender = "Genderless" };
        Assert.IsFalse(Allowed(first));

        var offers = new List<Activation>();
        board.CollectActivations(0, offers);
        offers.RemoveAll(a => a.source != host || a.costs?.Length != 2);
        Assert.AreEqual(3, offers.Count, "Every pair of the two tokens and the ordinary material is selectable");
        CollectionAssert.AreEquivalent(new[] { first, second }, offers[0].costs);
        var mixed = board.Fork();
        Assert.IsTrue(mixed.TryActivate(0, offers.Find(a => System.Array.IndexOf(a.costs, real) >= 0)));
        Assert.AreEqual(Graveyard, mixed.Zone(real));
        Assert.IsTrue(board.TryActivate(0, offers[0]));
        Assert.AreEqual(DuelEvent.MaterialDetached, typeof(DuelState).GetMethod("EraMoveEvent", flags)
            .Invoke(board, new object[] { host }), "The host registers a detach even when no card reaches the GY");
        Assert.AreEqual(Attached, board.Zone(real));
        foreach (int slot in new[] { first, second })
        {
            Assert.AreEqual(None, board.Zone(slot));
            Assert.IsFalse(board.IsMaterialToken(slot));
            Assert.AreEqual(-1, board.AttachedTo(slot));
            Assert.AreEqual(0, board.VisibleId(0, slot));
            Assert.AreEqual(DuelEvent.None, typeof(DuelState).GetMethod("EraMoveEvent", flags)
                .Invoke(board, new object[] { slot }));
        }
        var planner = (DuelState)typeof(DuelState).GetMethod("CalculatorSampleFor", flags)
            .Invoke(board, new object[] { 1 });
        foreach (var state in new[] { board, planner })
        {
            Assert.IsTrue(state.AddMaterialTokens(host, 2));
            Assert.AreEqual(second + 1, state.Count, "Regeneration reuses spent material slots");
            Assert.AreEqual(host, state.AttachedTo(first));
            Assert.AreEqual(host, state.AttachedTo(second));
        }

        foreach (int id in new[] { 59790, 59793 })
        {
            var summon = new DuelState(db);
            int synchro = summon.Add(id, 0, ExtraDeck);
            int xyz = summon.Add(59791, 0, Monster);
            Assert.IsFalse((bool)typeof(DuelState).GetMethod("CanStartShieldedSynchro", flags)
                .Invoke(summon, new object[] { 0, synchro }));
            Assert.IsFalse(Move(summon, synchro, Monster, procedure: true));
            Assert.IsFalse(Move(summon, synchro, Monster));
            var dumped = summon.Fork();
            Assert.IsTrue(Move(dumped, synchro, Graveyard));
            Assert.IsFalse(Move(dumped, synchro, Monster));
            Assert.IsTrue(Move(summon, synchro, Monster, byEffect: true));
            Assert.IsTrue(Move(summon, synchro, Attached, xyz));
            Assert.IsTrue(Move(summon, synchro, Graveyard));
            summon.BeginPhase(Phase.Main, true);
            Assert.IsTrue(Move(summon, synchro, Monster));
        }
        CheckPresetReplay();
    }

    private static void CheckPresetReplay()
    {
        var path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraIndecenturion.json");
        Assert.IsNotNull(path);
        var json = System.IO.File.ReadAllText(path);
        var deck = DuelCatalog.Current.FromJson(json);
        var setup = new EraDuelHost(deck, deck, new EraDuelRoster(), "EraIndecenturion", "EraIndecenturion",
            firstMetadata: json, secondMetadata: json, ruleset: DuelDecks.Ruleset.NoRules);
        // The seed affects the draw order, not the initial slot identities. Start a reproducible hand.
        var opening = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(setup.Save));
        opening.seed = 137;
        var host = EraDuelHost.Restore(opening);
        var args = new object[] { null };
        typeof(EraDuelHost).GetMethod("BoardOptions", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(host, args);
        var offers = (IReadOnlyList<EraDuelSave.Move>)args[0];
        int index = Enumerable.Range(0, offers.Count).First(i => offers[i].kind == EraDuelSave.Kind.Set ||
            offers[i].kind == EraDuelSave.Kind.Normal || offers[i].kind == EraDuelSave.Kind.Phase);
        host.Options()[index].run();
        Assert.AreEqual(1, host.Save.moves.Count);
        var restored = EraDuelHost.Restore(JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save)));
        Assert.AreEqual(1, restored.Save.moves.Count);
        Assert.AreEqual(host.Status, restored.Status);
        CollectionAssert.AreEqual(host.Board().ToArray(), restored.Board().ToArray());
        CollectionAssert.AreEqual(host.Options().Select(row => row.label).ToArray(),
            restored.Options().Select(row => row.label).ToArray());
    }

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
