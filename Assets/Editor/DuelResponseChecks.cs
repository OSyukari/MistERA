using System.IO;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class DuelResponseChecks
{
    // Native reference captured with MDPro3 via Engine.projected_game, seed 137.
    // P0 set 4178474, hand 46986414. P1 face-up 89631139, plus an optional set response.
    // Pass until main, activate 4178474, discard 46986414, target 89631139.
    // These original examples model the observed branches only, including their costs.
    private const int Seed = 920001, Sentinel = 920002, Branch = 920003;
    private const int Copper = 920004, Mirror = 920005, Retreat = 920006, Gust = 920007;

    public static void Run()
    {
        var db = CardsDB.LoadJson(File.ReadAllText(Path.Combine(Application.dataPath,
            "Scripts", "DuelResponseExamples.json")));
        var incomplete = new DuelState(db);
        int source = incomplete.Add(Branch, 0, CardZone.BackRow, false);
        int monster = incomplete.Add(Sentinel, 1, CardZone.Monster);
        Assert.IsFalse(incomplete.TryActivate(0, source, 0, -1, monster));
        Assert.AreEqual(0, incomplete.ChainCount);

        incomplete = new DuelState(db);
        source = incomplete.Add(Branch, 0, CardZone.BackRow, false);
        int cost = incomplete.Add(Seed, 0, CardZone.Hand);
        Assert.IsFalse(incomplete.TryActivate(0, source, 0, cost));
        Assert.AreEqual(CardZone.Hand, incomplete.Zone(cost));
        Assert.AreEqual(0, incomplete.VisibleId(1, source));
        Assert.AreEqual(0, incomplete.ChainCount);

        Check(db, 0, 8000, 8000, CardZone.Graveyard);
        Check(db, Copper, 8000, 7000, CardZone.Monster); // 3819470
        Check(db, Copper, 999, 999, CardZone.Graveyard);
        Check(db, Copper, 1000, 0, CardZone.Monster);
        Check(db, Copper, 1001, 1, CardZone.Monster);
        Check(db, Mirror, 8000, 4000, CardZone.Monster); // 41420027
        Check(db, Retreat, 8000, 8000, CardZone.Hand); // 94192409 returns the target
        Check(db, Gust, 8000, 8000, CardZone.Graveyard); // 5318639 destroys the source
    }

    private static void Check(CardsDB db, int response, int life, int remaining, CardZone destination)
    {
        string scenario = $"response {response}, starting life {life}";
        var duel = new DuelState(db, 8000, life);
        int source = duel.Add(Branch, 0, CardZone.BackRow, false);
        int cost = duel.Add(Seed, 0, CardZone.Hand);
        int monster = duel.Add(Sentinel, 1, CardZone.Monster);
        int reply = response == 0 ? -1 : duel.Add(response, 1, CardZone.BackRow, false);
        Assert.IsTrue(duel.TryActivate(0, source, 0, cost, monster), scenario);
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(cost), scenario);
        Assert.AreEqual(CardZone.Monster, duel.Zone(monster), scenario);
        Assert.AreEqual(1, duel.ChainCount, scenario);
        if (response != 0)
        {
            int target = response == Retreat ? monster : response == Gust ? source : -1;
            bool accepted = duel.TryActivate(1, reply, 0, -1, target);
            Assert.AreEqual(life >= 1000, accepted, scenario);
            Assert.AreEqual(remaining, duel.Life(1), scenario);
            Assert.AreEqual(remaining == 0, duel.Finished, scenario);
            if (duel.Finished)
            {
                // Native win message 05 00 01 arrived immediately on payment, before resolution.
                Assert.AreEqual(CardZone.Monster, duel.Zone(monster), scenario);
                Assert.AreEqual(CardZone.BackRow, duel.Zone(source), scenario);
                return;
            }
            if (accepted)
            {
                Assert.AreEqual(2, duel.ChainCount, scenario);
                Assert.IsTrue(duel.ResolveTop(), scenario);
                bool negated = response == Copper || response == Mirror;
                Assert.AreEqual(negated, duel.TopActivationNegated, scenario);
                Assert.AreEqual(response == Retreat ? CardZone.Hand : CardZone.Monster,
                    duel.Zone(monster), scenario);
                Assert.AreEqual(negated || response == Gust ? CardZone.Graveyard : CardZone.BackRow,
                    duel.Zone(source), scenario);
            }
            else Assert.AreEqual(0, duel.VisibleId(0, reply), scenario);
        }
        Assert.AreEqual(1, duel.ChainCount, scenario);
        Assert.IsTrue(duel.ResolveTop(), scenario);
        Assert.AreEqual(0, duel.ChainCount, scenario);
        Assert.AreEqual(destination, duel.Zone(monster), scenario);
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(cost), scenario);
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(source), scenario);
        if (reply >= 0)
            Assert.AreEqual(life < 1000 ? CardZone.BackRow : CardZone.Graveyard, duel.Zone(reply), scenario);
    }
}
