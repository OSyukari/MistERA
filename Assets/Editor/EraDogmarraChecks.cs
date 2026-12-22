using System.IO;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;
using static MistEra.Duels.CardZone;

public static class EraDogmarraChecks
{
    public static void Run()
    {
        var db = EraDuelHost.LoadDeck("EraDogmarra");
        var copy = CardsDB.LoadJson(db.ToJson());
        Assert.AreEqual(3, copy.GetDefinition(39770).abilities.Count, "Shared-limit triggers must not duplicate on load");
        Ritual(copy);
        Fusion(copy);
        Transfer(copy);
        Tokens(copy);
        Inspection(copy);
        Continuous(copy);
        Discard(copy);
    }

    private static void Ritual(CardsDB db)
    {
        var game = new DuelState(db);
        int rite = game.Add(79775, 0, Hand);
        int angel = game.Add(39771, 0, Graveyard);
        int mine = game.Add(39773, 0, Monster);
        int male = game.Add(39650, 1, Monster);
        Assert.IsFalse(game.TryActivate(0, rite, 0), "Level eight requires two female monsters");
        int theirs = game.Add(39774, 1, Monster);
        Assert.IsTrue(game.TryActivate(0, rite, 0));
        Assert.IsFalse(game.ResolveTop(angel));
        Assert.IsFalse(game.ResolveTop(mine));
        var branch = game.Fork();
        Assert.IsFalse(branch.ResolveTop(mine), "Cannot release a copy twice");
        Assert.IsFalse(branch.ResolveTop(male));
        Assert.AreEqual(Monster, branch.Zone(mine));
        Assert.IsTrue(game.ResolveTop(theirs));
        Assert.AreEqual(Monster, game.Zone(angel));
        Assert.AreEqual(Graveyard, game.Zone(mine));
        Assert.AreEqual(Graveyard, game.Zone(theirs));
        Assert.AreEqual(Graveyard, game.Zone(rite));
        Assert.AreEqual(Graveyard, branch.Zone(angel));
        Assert.IsTrue(game.TryActivate(0, angel, 0));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(BackRow, game.Zone(angel));
        Assert.IsTrue(game.TryActivate(0, angel, 1));
        Assert.IsTrue(game.ResolveTop(theirs));
        Assert.AreEqual(0, game.Owner(theirs));
        Assert.AreEqual(2500, game.VisibleAttack(0, theirs));
    }

    private static void Fusion(CardsDB db)
    {
        var game = new DuelState(db);
        int quem = game.Add(39773, 0, Monster);
        int opposing = game.Add(39774, 1, Monster);
        int wrong = game.Add(39770, 1, Monster);
        int target = game.Add(59773, 0, ExtraDeck);
        Assert.IsTrue(game.TryActivate(0, quem, 1));
        Assert.IsFalse(game.ResolveTop(target, materials: new[] { quem, wrong }));
        Assert.AreEqual(Monster, game.Zone(quem));
        Assert.IsTrue(game.ResolveTop(target, materials: new[] { quem, opposing }));
        Assert.AreEqual(Graveyard, game.Zone(opposing));
        Assert.IsTrue(game.TryActivate(0, target, 0));
        Assert.IsTrue(game.ResolveTop(quem));
        Assert.AreEqual(Hand, game.Zone(quem));
        int before = game.Count;
        Assert.IsTrue(game.TryActivate(0, target, 1));
        Assert.AreEqual(Graveyard, game.Zone(target));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(before + 3, game.Count);
        for (int i = before; i < game.Count; i++)
        {
            Assert.AreEqual(159773, game.VisibleId(0, i));
            Assert.AreEqual(1, game.Controller(i));
        }
    }

    private static void Transfer(CardsDB db)
    {
        var game = new DuelState(db);
        int facility = game.Add(79777, 0, Hand);
        int recruit = game.Add(39774, 0, Deck);
        int foe = game.Add(39773, 1, Deck);
        int other = game.Add(39650, 1, Deck);
        Assert.IsTrue(game.TryActivate(0, facility, 0));
        Assert.IsFalse(game.ResolveTop(recruit));
        Assert.AreEqual(39773, game.ChoiceId(0, foe));
        Assert.AreEqual(0, game.VisibleId(0, foe));
        Assert.AreEqual(0, game.ChoiceId(0, other));
        Assert.IsTrue(game.ResolveTop(foe));
        Assert.AreEqual(1, game.Controller(foe));
        Assert.IsTrue(game.TryActivate(0, facility, 1, cost: recruit));
        Assert.IsTrue(game.ResolveTop(foe));
        Assert.AreEqual(0, game.Controller(foe));
        Assert.AreEqual(0, game.Owner(foe));
        Assert.AreEqual(Graveyard, game.Zone(recruit));
    }

    private static void Tokens(CardsDB db)
    {
        var game = new DuelState(db);
        int brand = game.Add(79776, 0, Hand);
        int monster = game.Add(39772, 0, Deck);
        Assert.IsTrue(game.TryActivate(0, brand, 0));
        Assert.IsFalse(game.ResolveTop());
        Assert.AreEqual(179776, game.VisibleId(0, game.Count - 1));
        Assert.IsTrue(game.ResolveTop(monster));
        Assert.AreEqual(Hand, game.Zone(monster));
        Assert.AreEqual(Graveyard, game.Zone(brand));
    }

    internal static void Inspection(CardsDB db)
    {
        var game = new DuelState(db);
        int copies = -1;
        System.Action<EraTrigger> observe = hit =>
        {
            if (hit.cardId == 99771 && hit.trigger == "inspect") copies = hit.counters;
        };
        typeof(DuelState).GetMethod("BindEraTriggers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(game, new object[] { observe });
        int trap = game.Add(99771, 0, BackRow, false);
        int foe = game.Add(39774, 1, Graveyard);
        game.Add(39774, 0, Graveyard);
        int hand = game.Add(39770, 1, Hand);
        int deck = game.Add(39771, 1, Deck);
        Assert.IsTrue(game.TryActivate(0, trap, 0));
        Assert.IsFalse(game.ResolveTop(foe));
        Assert.AreEqual(2, copies, "The narration includes the newly captured monster");
        Assert.AreEqual(39770, game.VisibleId(0, hand));
        Assert.AreEqual(0, game.VisibleId(0, deck));
        Assert.IsFalse(game.ResolveTop(accept: true));
        Assert.AreEqual(39771, game.VisibleId(0, deck));
        Assert.IsTrue(game.ResolveTop(accept: true));
        Assert.AreEqual(0, game.VisibleId(0, hand));
        Assert.AreEqual(0, game.VisibleId(0, deck));
        Assert.AreEqual(0, game.Controller(foe));
    }

    private static void Continuous(CardsDB db)
    {
        var game = new DuelState(db);
        int warden = game.Add(59775, 0, Monster);
        int male = game.Add(39650, 1, Monster);
        game.Add(39774, 1, Graveyard);
        game.Add(59774, 0, Monster);
        game.Add(39775, 0, Monster);
        Assert.AreEqual(700, game.VisibleAttack(0, male));
        Assert.AreEqual(0, game.VisibleAttack(0, warden));
        Assert.IsTrue(game.Pierces(warden));
        game.BeginPhase(Phase.Main, true);
        Assert.AreEqual(5000, game.VisibleAttack(0, warden));
    }

    private static void Discard(CardsDB db)
    {
        var game = new DuelState(db);
        int angel = game.Add(39770, 0, Hand);
        int ritual = game.Add(79775, 0, Deck);
        int trap = game.Add(99770, 0, Deck);
        Assert.IsFalse(game.TryNormalSummon(0, angel));
        Assert.IsTrue(game.TryActivate(0, angel, 2, cost: angel));
        Assert.AreEqual(Graveyard, game.Zone(angel));
        Assert.IsFalse(game.ResolveTop(trap));
        Assert.IsTrue(game.ResolveTop(ritual));
        Assert.AreEqual(Hand, game.Zone(ritual));
    }
}
