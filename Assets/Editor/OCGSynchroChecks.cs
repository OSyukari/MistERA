using System.IO;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class OCGSynchroChecks
{
    public static void Run()
    {
        var db = DuelCatalog.Current
            .FromJson("{\"main\":[],\"extra\":[]}");
        var duel = new DuelState(db);
        int baronne = duel.Add(84815190, 0, CardZone.Monster);
        int stardust = duel.Add(44508094, 1, CardZone.Monster);
        Assert.IsTrue(duel.TryActivate(0, baronne, 0, target: stardust));
        Assert.IsTrue(duel.TryActivate(1, stardust, 0, stardust));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(stardust));
        var negated = duel.Fork();
        Assert.IsTrue(negated.TryActivate(0, baronne, 1));
        Assert.IsTrue(negated.ResolveTop() && negated.ResolveTop() && negated.ResolveTop());
        negated.BeginPhase(Phase.End);
        Assert.IsFalse(negated.TryActivate(1, stardust, 1));
        negated.BeginPhase(Phase.Main, true);
        int goods = negated.Add(35726888, 1, CardZone.Hand);
        negated.Add(10045474, 1, CardZone.Deck);
        Assert.IsTrue(negated.TryActivate(1, goods, 0));
        Assert.IsFalse(negated.TryActivate(0, baronne, 1), "Once while face-up spans turns");
        Assert.IsTrue(duel.ResolveTop() && duel.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(baronne));
        duel.BeginPhase(Phase.End);
        Assert.IsTrue(duel.TryActivate(1, stardust, 1) && duel.ResolveTop());
        Assert.AreEqual(CardZone.Monster, duel.Zone(stardust));

        duel = new DuelState(db);
        int accel = duel.Add(30983281, 0, CardZone.ExtraDeck);
        int driver = duel.Add(49036338, 0, CardZone.Monster);
        int gamma = duel.Add(38814750, 0, CardZone.Monster);
        stardust = duel.Add(44508094, 0, CardZone.ExtraDeck);
        baronne = duel.Add(84815190, 0, CardZone.ExtraDeck);
        int veiler = duel.Add(97268402, 1, CardZone.Hand);
        Assert.IsTrue(duel.TrySummon(0, accel, new[] { driver, gamma }));
        Assert.IsFalse(duel.TryActivate(0, accel, 1, accel), "No follow-up Synchro yet");
        Assert.IsTrue(duel.TryActivate(0, accel, 0) && duel.ResolveTop(gamma));
        Assert.IsTrue(duel.TryActivate(0, accel, 1, accel));
        Assert.IsFalse(duel.ResolveTop(stardust));
        Assert.IsTrue(duel.PendingChoice);
        Assert.IsTrue(duel.ResolveTop(baronne, materials: new[] { gamma, stardust }));
        Assert.IsTrue(duel.TryActivate(1, veiler, 0, veiler, baronne) && duel.ResolveTop());
        Assert.IsTrue(duel.TryActivate(0, baronne, 0, target: baronne) && duel.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(baronne), "Accel shield blocks opposing effects only");

        duel = new DuelState(db);
        int packbit = duel.Add(72444406, 0, CardZone.Monster);
        int discard = duel.Add(97268402, 0, CardZone.Hand);
        baronne = duel.Add(84815190, 0, CardZone.Monster);
        Assert.IsTrue(duel.TryActivate(0, baronne, 0, target: packbit) && duel.ResolveTop());
        Assert.IsTrue(duel.TryActivate(0, packbit, 1, target: packbit) && duel.ResolveTop(discard));
        Assert.AreEqual(CardZone.BackRow, duel.Zone(packbit));
        Assert.IsTrue(duel.TryActivate(0, packbit, 2) && duel.ResolveTop(packbit));
        Assert.AreEqual(CardZone.Monster, duel.Zone(packbit));
        CheckOverlays(db);
        CheckShuffle(db);
    }

    private static void CheckShuffle(CardsDB db)
    {
        var duel = new DuelState(db);
        int omega = duel.Add(6195332, 0, CardZone.ExtraDeck);
        int first = duel.Add(42302563, 0, CardZone.Monster);
        int second = duel.Add(42302563, 0, CardZone.Monster);
        int third = duel.Add(42302563, 0, CardZone.Monster);
        int a = duel.Add(49036338, 1, CardZone.Monster);
        int b = duel.Add(97268402, 1, CardZone.Monster);
        Assert.IsTrue(duel.TrySummon(0, omega, new[] { first, second, third }));
        Assert.IsFalse(duel.TryActivate(0, omega, 0, costs: new[] { first, second }, targets: new[] { a, a }));
        Assert.AreEqual(omega, duel.AttachedTo(first));
        var offers = new System.Collections.Generic.List<Activation>();
        duel.CollectActivations(0, offers);
        var pair = offers.Find(o => o.source == omega && o.targets?.Length == 2);
        Assert.IsNotNull(pair.costs);
        Assert.IsTrue(duel.TryActivate(0, pair) && duel.ResolveTop());
        Assert.AreEqual(CardZone.Deck, duel.Zone(a));
        Assert.AreEqual(CardZone.Deck, duel.Zone(b));
        Assert.AreEqual(omega, duel.AttachedTo(third));
    }

    private static void CheckOverlays(CardsDB db)
    {
        var duel = new DuelState(db);
        int first = duel.Add(44508094, 0, CardZone.Monster);
        int second = duel.Add(5041348, 0, CardZone.Monster);
        int iris = duel.Add(64626565, 0, CardZone.ExtraDeck);
        int howling = duel.Add(28331069, 0, CardZone.ExtraDeck);
        int zeus = duel.Add(90448279, 0, CardZone.ExtraDeck);
        int baronne = duel.Add(84815190, 0, CardZone.Monster);
        Assert.IsTrue(duel.TrySummon(0, iris, new[] { first, second }));
        Assert.IsTrue(duel.TryActivate(0, iris, 0) && duel.ResolveTop());
        var protectedCopy = duel.Fork();
        Assert.IsTrue(protectedCopy.TryActivate(0, baronne, 0, target: iris));
        Assert.IsTrue(protectedCopy.ChooseDestructionReplacement(0, iris, first));
        Assert.IsTrue(protectedCopy.ResolveTop());
        Assert.AreEqual(CardZone.Monster, protectedCopy.Zone(iris));
        Assert.AreEqual(CardZone.Graveyard, protectedCopy.Zone(first));
        Assert.IsTrue(duel.TrySummon(0, howling, new[] { iris }, defense: false));
        Assert.AreEqual(howling, duel.AttachedTo(first));
        Assert.IsFalse(duel.TrySummon(0, zeus, new[] { howling }));
        duel.BeginPhase(Phase.Battle);
        Assert.AreEqual(5300, duel.VisibleAttack(0, howling));
        Assert.IsTrue(duel.DeclareAttack(howling));
        do Assert.IsTrue(duel.AdvanceDamageStep()); while (duel.CurrentDamageStep != DamageStep.None);
        Assert.AreEqual(2700, duel.Life(1));
        duel.BeginPhase(Phase.Main);
        Assert.IsTrue(duel.TrySummon(0, zeus, new[] { howling }));
        Assert.AreEqual(zeus, duel.AttachedTo(first));
        Assert.IsFalse(duel.TryActivate(0, zeus, 0, costs: new[] { first, first }));
        Assert.IsTrue(duel.TryActivate(0, zeus, 0, costs: new[] { first, iris }));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(first));
        Assert.IsTrue(duel.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(baronne));
        Assert.AreEqual(zeus, duel.AttachedTo(second));
        Assert.AreEqual(zeus, duel.AttachedTo(howling));
    }
}
