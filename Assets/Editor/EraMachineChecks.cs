using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;
using static MistEra.Duels.CardZone;

public static class EraMachineChecks
{
    public static void Run()
    {
        var deck = EraDuelHost.LoadDeck("EraMachines");
        var db = CardsDB.LoadJson(deck.ToJson());
        Assert.AreEqual(3, db.GetDefinition(39901).abilities.Count);
        Assert.AreEqual(4, db.GetDefinition(99666).abilities.Count);
        for (int id = 79840; id <= 79848; id++) Assert.AreEqual(2, db.GetDefinition(id).abilities.Count);
        Golem(db);
        Contact(db);
        Counters(db);
        Costs(db);
        Control(db);
        Castle(db);
        Generate(db);
    }

    private static void Golem(CardsDB db)
    {
        var game = new DuelState(db);
        int golem = game.Add(39902, 0, Hand);
        int rival = game.Add(39903, 1, Graveyard);
        int male = game.Add(39650, 1, Graveyard);
        Assert.IsFalse(game.TryActivate(0, golem, 0));
        game.Add(39650, 1, Monster);
        Assert.IsTrue(game.TryActivate(0, golem, 0));
        Assert.IsFalse(game.ResolveTop(male));
        Assert.AreEqual(Graveyard, game.Zone(male));
        Assert.IsTrue(game.ResolveTop(rival));
        Assert.AreEqual(Banished, game.Zone(rival));
        Assert.AreEqual(Monster, game.Zone(golem));
        int other = game.Add(39905, 1, Graveyard);
        var fork = game.Fork();
        Assert.IsTrue(fork.TryActivate(0, golem, 2, other));
        Assert.AreEqual(Banished, fork.Zone(other));
        Assert.IsTrue(fork.ResolveTop());
        Assert.AreEqual(1, fork.MachineCounters(golem));
        Assert.AreEqual(0, game.MachineCounters(golem));
        Assert.AreEqual(game.VisibleAttack(0, golem).Value + 500, fork.VisibleAttack(0, golem));
    }

    private static void Contact(CardsDB db)
    {
        var game = new DuelState(db);
        int fusion = game.Add(39908, 0, ExtraDeck);
        int machine = game.Add(39903, 0, Monster);
        int other = game.Add(39905, 0, Monster);
        Assert.IsFalse(game.TrySummon(0, fusion, new[] { machine, machine }));
        Assert.IsFalse(game.TrySummon(0, fusion, new[] { machine, other }, defense: false));
        Assert.IsTrue(game.TrySummon(0, fusion, new[] { machine, other }));
        Assert.AreEqual(Graveyard, game.Zone(machine));
        Assert.AreEqual(Graveyard, game.Zone(other));
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.DeclareAttack(fusion));
    }

    private static void Counters(CardsDB db)
    {
        var game = new DuelState(db);
        int trap = game.Add(99666, 0, BackRow);
        int machine = game.Add(39902, 0, Monster);
        int victim = game.Add(39650, 1, Monster);
        for (int i = 0; i < 3; i++)
        {
            if (i != 0) game.BeginPhase(Phase.Main, true);
            Assert.IsTrue(game.TryActivate(0, trap, 0, target: victim));
            Assert.IsTrue(game.ResolveTop());
            Assert.IsFalse(game.TryActivate(0, trap, 0, target: victim));
        }
        Assert.AreEqual(3, game.MachineCounters(victim));
        Assert.AreEqual(1, game.MachineCounters(machine));
    }

    private static void Costs(CardsDB db)
    {
        var game = new DuelState(db);
        int spell = game.Add(79894, 0, Hand);
        int discard = game.Add(39903, 0, Hand);
        int mine = game.Add(39904, 0, Monster);
        int theirs = game.Add(39650, 1, Monster);
        int fusion = game.Add(39909, 0, ExtraDeck);
        Assert.IsFalse(game.TryActivate(0, spell, 0, costs: new[] { discard, mine, mine }));
        Assert.AreEqual(Hand, game.Zone(discard));
        var offers = new List<Activation>();
        game.CollectActivations(0, offers);
        var offer = offers.Single(x => x.source == spell);
        CollectionAssert.AreEqual(new[] { discard, mine, theirs }, offer.costs);
        Assert.IsTrue(game.TryActivate(0, offer));
        Assert.AreEqual(Graveyard, game.Zone(theirs));
        Assert.IsTrue(game.ResolveTop(fusion));
        Assert.AreEqual(Monster, game.Zone(fusion));
    }

    private static void Control(CardsDB db)
    {
        var game = new DuelState(db);
        int spell = game.Add(79840, 0, Hand);
        int draw = game.Add(39903, 1, Deck);
        Assert.IsTrue(game.TryActivate(0, spell, 0));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(7500, game.Life(0));
        Assert.AreEqual(Hand, game.Zone(draw));
        int held = game.Add(79848, 0, Hand);
        game.Add(79848, 0, Hand);
        game.BeginPhase(Phase.End);
        Assert.IsTrue(game.TryActivate(0, held, 1));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(7300, game.Life(0));
    }

    private static void Castle(CardsDB db)
    {
        var game = new DuelState(db);
        int castle = game.Add(79893, 0, Hand);
        int fuel = game.Add(39903, 0, Graveyard);
        int defender = game.Add(39903, 0, Monster);
        int attacker = game.Add(39901, 1, Monster);
        Assert.IsTrue(game.TryActivate(0, castle, 0));
        Assert.IsTrue(game.ResolveTop(fuel));
        Assert.AreEqual(4, game.MachineCounters(castle));
        game.BeginPhase(Phase.Battle, true);
        Assert.IsTrue(game.DeclareAttack(attacker, defender));
        for (int i = 0; i < 4; i++) Assert.IsTrue(game.AdvanceDamageStep());
        Assert.IsFalse(game.AdvanceDamageStep());
        Assert.IsTrue(game.PendingChoice);
        Assert.AreEqual(0, game.ChoosingPlayer);
        var decline = game.Fork();
        Assert.IsTrue(decline.ResolveTop(accept: false));
        Assert.AreEqual(Graveyard, decline.Zone(defender));
        Assert.IsTrue(game.ResolveTop(castle));
        Assert.AreEqual(Monster, game.Zone(defender));
        Assert.AreEqual(3, game.MachineCounters(castle));
    }

    private static void Generate(CardsDB db)
    {
        var game = new DuelState(db, 8000, 1000);
        int stage = game.Add(39913, 0, Monster);
        int trap = game.Add(99665, 0, BackRow);
        Assert.IsFalse(game.TryActivate(0, stage, 1), "No character bound to the opposing seat");
        typeof(DuelState).GetMethod("BindEra", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(game, new object[] { new Dictionary<int, bool>(), null, "Male", "Female" });
        Assert.IsTrue(game.TryActivate(0, stage, 1));
        Assert.IsTrue(game.ResolveTop());
        int avatar = game.Count - 1;
        Assert.AreEqual(-2, game.VisibleId(1, avatar));
        Assert.AreEqual(1, game.Controller(avatar));
        Assert.AreEqual(0, game.VisibleAttack(1, avatar));
        Assert.AreEqual(0, game.VisibleDefense(1, avatar));
        game.BeginPhase(Phase.End);
        Assert.IsTrue(game.TryActivate(0, trap, 3));
        var fork = game.Fork();
        Assert.IsTrue(game.ResolveTop());
        Assert.IsTrue(fork.ResolveTop());
        int generated = game.Count - 1;
        Assert.AreEqual(Hand, game.Zone(generated));
        Assert.AreEqual(0, game.VisibleId(0, generated));
        Assert.That(game.VisibleId(1, generated), Is.InRange(79840, 79848));
        Assert.AreEqual(game.VisibleId(1, generated), fork.VisibleId(1, generated));
    }
}
