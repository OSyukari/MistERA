using System.IO;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class OCGStapleChecks
{
    private const int Ki = 36326160, Lil = 73810864, Goods = 35726888, Veiler = 97268402,
        Ogre = 59438930, Gamma = 38814750, Driver = 49036338, Droll = 94145021;

    public static void Run()
    {
        var db = DuelCatalog.Current
            .FromJson("{\"main\":[],\"extra\":[]}");
        CheckGoods(db);
        CheckDroll(db);
        foreach (int response in new[] { Veiler, Ogre, Gamma }) CheckResponse(db, response);
    }

    private static void CheckGoods(CardsDB db)
    {
        var duel = new DuelState(db);
        int spell = duel.Add(Goods, 0, CardZone.Hand);
        int extra = duel.Add(Goods, 0, CardZone.Hand);
        int monster = duel.Add(Driver, 0, CardZone.Deck);
        int ogre = duel.Add(Ogre, 1, CardZone.Hand);
        Assert.IsFalse(duel.TryActivate(0, spell, 0));
        int target = duel.Add(10045474, 0, CardZone.Deck);
        duel.Add(61976639, 0, CardZone.Deck);
        Assert.IsTrue(duel.TrySet(0, spell));
        Assert.IsTrue(duel.TryActivate(0, spell, 0));
        Assert.IsFalse(duel.TryActivate(1, ogre, 0, ogre));
        Assert.IsFalse(duel.ResolveTop(monster));
        Assert.IsTrue(duel.PendingChoice);
        Assert.IsTrue(duel.ResolveTop(target));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(target));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(spell));
        Assert.IsFalse(duel.TryActivate(0, extra, 0));
    }

    private static void CheckDroll(CardsDB db)
    {
        var duel = new DuelState(db);
        int bird = duel.Add(Droll, 1, CardZone.Hand);
        int password = duel.Add(61976639, 0, CardZone.Hand);
        int snitch = duel.Add(37582948, 0, CardZone.Deck);
        int live = duel.Add(Ki, 0, CardZone.Deck);
        Assert.IsFalse(duel.TryActivate(1, bird, 0, bird));
        Assert.IsTrue(duel.TryActivate(0, password, 0));
        Assert.IsTrue(duel.ResolveTop(snitch));
        Assert.IsTrue(duel.TryActivate(1, bird, 0, bird));
        Assert.IsTrue(duel.ResolveTop());
        var locked = duel.Fork();
        Assert.IsTrue(locked.TryActivate(0, snitch, 0));
        Assert.IsTrue(locked.ResolveTop());
        Assert.AreEqual(CardZone.Deck, locked.Zone(live));
        duel.BeginPhase(Phase.Main, true);
        duel.BeginPhase(Phase.Main, true);
        Assert.IsTrue(duel.TryActivate(0, snitch, 0));
        Assert.IsTrue(duel.ResolveTop(live));
        Assert.AreEqual(CardZone.Hand, duel.Zone(live));
    }

    private static void CheckResponse(CardsDB db, int response)
    {
        var duel = new DuelState(db);
        int source = duel.Add(Ki, 0, CardZone.Hand);
        int partner = duel.Add(Lil, 0, CardZone.Deck);
        int reply = duel.Add(response, 1, CardZone.Hand);
        int driver = duel.Add(Driver, 1, CardZone.Deck);
        Assert.IsTrue(duel.TryNormalSummon(0, source));
        Assert.IsTrue(duel.TryActivate(0, source, 0));
        if (response == Veiler)
            Assert.IsTrue(duel.TryActivate(1, reply, 0, reply, source));
        else if (response == Ogre)
            Assert.IsTrue(duel.TryActivate(1, reply, 0, reply));
        else
        {
            Assert.IsTrue(duel.TryActivate(1, reply, 0));
            Assert.IsFalse(duel.ResolveTop());
            Assert.IsTrue(duel.PendingChoice);
        }
        Assert.IsTrue(duel.ResolveTop(response == Gamma ? driver : -1));
        Assert.AreEqual(response == Gamma, duel.TopActivationNegated);
        Assert.IsTrue(duel.ResolveTop(partner));
        Assert.AreEqual(response == Ogre ? CardZone.Monster : CardZone.Deck, duel.Zone(partner));
        Assert.AreEqual(response == Veiler ? CardZone.Monster : CardZone.Graveyard, duel.Zone(source));
        if (response != Gamma) return;
        Assert.AreEqual(CardZone.Monster, duel.Zone(driver));
        Assert.AreEqual(CardZone.Monster, duel.Zone(reply));
        var end = duel.Fork();
        end.BeginPhase(Phase.End);
        Assert.AreEqual(CardZone.Banished, end.Zone(driver));
        Assert.AreEqual(CardZone.Banished, end.Zone(reply));
        Assert.AreEqual(CardZone.Monster, duel.Zone(reply));
    }
}
