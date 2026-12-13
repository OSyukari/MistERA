using System.Collections.Generic;
using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;

public static class DuelStateChecks
{
    private const string Fixture = @"{""data"":[
{""id"":1,""name"":""Root"",""type"":""Effect Monster"",""level"":3,""atk"":800,""abilities"":[
          {""id"":""find"",""from"":""Monster"",""limit"":""NameTurn"",""steps"":[{""$type"":""Move"",""use"":""Choose"",""choice"":{""zone"":""Deck"",""filter"":{""cardId"":2}},""to"":""Hand""},{""$type"":""Draw"",""ifSuccess"":true,""optional"":true}]},
          {""id"":""grow"",""from"":""Monster"",""timing"":""Trigger"",""on"":""Summoned"",""eventSide"":""Mine"",""steps"":[{""$type"":""Modify"",""use"":""EventCard"",""change"":""Attack"",""amount"":400}]},
          {""id"":""ward"",""from"":""Monster"",""target"":{""zone"":""Monster"",""excludeSelf"":true},""steps"":[{""$type"":""Modify"",""use"":""Target"",""change"":""PreventTarget"",""duration"":""WhileSource""}]},
          {""id"":""shield"",""from"":""Monster"",""timing"":""Fast"",""steps"":[{""$type"":""Modify"",""change"":""ProtectDestruction""}]},
          {""id"":""retake"",""from"":""Monster"",""target"":{""zone"":""Graveyard"",""side"":""Opponent""},""steps"":[{""$type"":""Move"",""use"":""Target"",""reason"":""Summon"",""to"":""Monster"",""takeControl"":true}]},
          {""id"":""check"",""from"":""Monster"",""target"":{""zone"":""Hand""},""steps"":[{""$type"":""Reveal"",""use"":""Target""}]},
          {""id"":""fuse"",""from"":""Monster"",""steps"":[{""$type"":""Fusion"",""use"":""Choose"",""choice"":{""zone"":""ExtraDeck""}}]},
          {""id"":""release"",""from"":""Monster"",""cost"":{""zone"":""Monster""},""payTo"":""Graveyard"",""payAs"":""Tribute"",""target"":{""zone"":""Graveyard""},""steps"":[{""$type"":""Move"",""use"":""Target"",""to"":""Hand""}]},
          {""id"":""strike"",""from"":""Monster"",""target"":{""side"":""Opponent"",""zone"":""Monster""},""steps"":[{""$type"":""Move"",""use"":""Target"",""reason"":""Destroy"",""to"":""Graveyard""},{""$type"":""Life"",""ifSuccess"":true,""opponent"":true,""amount"":-500}]},
          {""id"":""block"",""from"":""Monster"",""timing"":""Response"",""steps"":[{""$type"":""Negate""}]},
          {""id"":""recover"",""from"":""Monster"",""cost"":{""zone"":""Monster""},""payTo"":""Graveyard"",""payAs"":""Tribute"",""target"":{""zone"":""Monster""},""steps"":[{""$type"":""Move"",""use"":""Target"",""to"":""Hand""}]}]},
{""id"":2,""name"":""Leaf"",""type"":""Normal Monster"",""level"":3,""atk"":300},
{""id"":3,""name"":""Crown"",""type"":""XYZ Monster"",""level"":3,""recipe"":{""kind"":""Xyz""}},
{""id"":4,""name"":""Bloom"",""type"":""Fusion Monster"",""recipe"":{""kind"":""Fusion""}}]}";

    public static void Run()
    {
        var db = CardsDB.LoadJson(CardsDB.LoadJson(Fixture).ToJson());
        var state = new DuelState(db);
        int root = state.Add(1, 0, CardZone.Monster);
        int second = state.Add(1, 0, CardZone.Monster);
        int leaf = state.Add(2, 0, CardZone.Deck);
        int draw = state.Add(1, 0, CardZone.Deck);
        int hidden = state.Add(2, 1, CardZone.Hand);
        Assert.AreEqual(0, state.VisibleId(0, hidden));
        Assert.AreEqual(0, state.VisibleId(0, leaf));
        var offers = new List<Activation>();
        state.CollectActivations(0, offers);
        Assert.IsTrue(offers.Exists(x => x.source == root && x.abilityIndex == 0));
        Assert.IsFalse(state.TryActivate(0, root, 5, target: hidden));
        Assert.IsTrue(state.TryActivate(0, root, 0));
        Assert.IsFalse(state.ResolveTop());
        var choices = new List<int>();
        state.CollectChoices(1, choices);
        Assert.IsEmpty(choices);
        state.CollectChoices(0, choices);
        CollectionAssert.AreEqual(new[] { leaf }, choices);
        Assert.IsFalse(state.ResolveTop(hidden));
        Assert.IsFalse(state.ResolveTop(leaf));
        Assert.IsTrue(state.MaySkip);
        var branch = state.Fork();
        Assert.IsTrue(branch.ResolveTop(accept: true));
        Assert.AreEqual(CardZone.Hand, branch.Zone(draw));
        Assert.IsTrue(state.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Deck, state.Zone(draw));
        state.Add(2, 0, CardZone.Deck);
        Assert.IsFalse(state.TryActivate(0, second, 0));
        Assert.AreEqual(0, state.VisibleId(1, leaf));
        Assert.IsTrue(state.TryActivate(0, root, 5, target: leaf));
        Assert.IsTrue(state.ResolveTop());
        Assert.AreEqual(2, state.VisibleId(1, leaf));
        Assert.IsTrue(state.TryActivate(0, root, 2, target: second));
        Assert.IsTrue(state.ResolveTop());
        Assert.IsFalse(state.TryActivate(0, second, 10, leaf, second));
        Assert.IsTrue(state.TryActivate(0, second, 10, root, second));
        Assert.IsTrue(state.ResolveTop());
        Assert.AreEqual(CardZone.Hand, state.Zone(second));

        var xyz = new DuelState(db);
        root = xyz.Add(1, 0, CardZone.Monster);
        int a = xyz.Add(2, 0, CardZone.Monster);
        int b = xyz.Add(2, 0, CardZone.Monster);
        int x = xyz.Add(3, 0, CardZone.ExtraDeck);
        Assert.IsFalse(xyz.TrySummon(0, x, new[] { a, a }));
        Assert.IsTrue(xyz.TrySummon(0, x, new[] { a, b }));
        Assert.AreEqual(x, xyz.AttachedTo(a));
        xyz.CollectActivations(0, offers);
        Assert.IsTrue(offers.Exists(o => o.abilityIndex == 7 && o.cost == x && o.target == a));
        Assert.IsTrue(xyz.TryActivate(0, root, 7, x, a));
        Assert.AreEqual(CardZone.Graveyard, xyz.Zone(b));
        Assert.IsTrue(xyz.ResolveTop());
        Assert.AreEqual(CardZone.Hand, xyz.Zone(a));

        var fusion = new DuelState(db);
        root = fusion.Add(1, 0, CardZone.Monster);
        int f = fusion.Add(4, 0, CardZone.ExtraDeck);
        Assert.IsFalse(fusion.TryActivate(0, root, 6));
        a = fusion.Add(2, 0, CardZone.Hand);
        Assert.IsFalse(fusion.TrySummon(0, f, new[] { root, a }));
        Assert.IsTrue(fusion.TryActivate(0, root, 6));
        Assert.IsFalse(fusion.ResolveTop());
        fusion.CollectMaterials(0, f, choices);
        CollectionAssert.AreEquivalent(new[] { root, a }, choices);
        Assert.IsFalse(fusion.ResolveTop(f, materials: new[] { a, a }));
        Assert.IsTrue(fusion.ResolveTop(f, materials: new[] { root, a }));
        Assert.AreEqual(CardZone.Monster, fusion.Zone(f));

        var triggers = new DuelState(db);
        root = triggers.Add(1, 0, CardZone.Monster);
        int rival = triggers.Add(1, 1, CardZone.Monster);
        int borrowed = triggers.Add(2, 1, CardZone.Graveyard);
        Assert.IsTrue(triggers.TryActivate(0, root, 4, target: borrowed));
        Assert.IsTrue(triggers.ResolveTop());
        Assert.AreEqual(0, triggers.Controller(borrowed));
        Assert.AreEqual(1, triggers.Owner(borrowed));
        Assert.IsFalse(triggers.TryActivate(1, rival, 1));
        Assert.IsTrue(triggers.TryActivate(0, root, 1));
        Assert.IsTrue(triggers.ResolveTop());
        Assert.AreEqual(700, triggers.VisibleAttack(0, borrowed));
        Assert.IsTrue(triggers.TryActivate(0, root, 3));
        Assert.IsTrue(triggers.ResolveTop());
        triggers.BeginPhase(Phase.Main, true);
        Assert.AreEqual(300, triggers.VisibleAttack(0, borrowed));
        var negate = triggers.Fork();
        Assert.IsTrue(negate.TryActivate(1, rival, 8, target: borrowed));
        Assert.IsTrue(negate.TryActivate(0, root, 9));
        Assert.IsTrue(negate.ResolveTop());
        Assert.IsTrue(negate.TopEffectNegated);
        Assert.IsFalse(negate.TopActivationNegated);
        Assert.IsTrue(negate.ResolveTop());
        Assert.AreEqual(CardZone.Monster, negate.Zone(borrowed));
        Assert.IsTrue(triggers.TryActivate(1, rival, 8, target: borrowed));
        Assert.IsTrue(triggers.ResolveTop());
        Assert.AreEqual(1, triggers.Controller(borrowed));
        Assert.AreEqual(7500, triggers.Life(0));
        var protection = new DuelState(db);
        root = protection.Add(1, 0, CardZone.Monster);
        rival = protection.Add(1, 1, CardZone.Monster);
        Assert.IsTrue(protection.TryActivate(0, root, 8, target: rival));
        Assert.IsTrue(protection.TryActivate(1, rival, 3));
        Assert.IsTrue(protection.ResolveTop());
        Assert.IsTrue(protection.ResolveTop());
        Assert.AreEqual(CardZone.Monster, protection.Zone(rival));
        Assert.AreEqual(8000, protection.Life(1));
        Assert.Catch<JsonException>(() => CardsDB.LoadJson(Fixture.Replace("Reveal", "NotRegistered")));
    }
}
