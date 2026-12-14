using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class DracotailEffectChecks
{
    private const int Arthalion = 33760966, Gulamel = 79755671, Shaurus = 42125140,
        Pan = 44482554, Lukias = 75003700, Mululu = 7375867, Urgula = 70871153,
        Sting = 80208225, Horn = 69932023, Rahu = 32548318, Veiler = 97268402;

    public static void Run(CardsDB db)
    {
        CheckBounce(db);
        CheckSting(db);
        CheckShaurus(db);
        CheckPan(db, true);
        CheckPan(db, false);
        CheckPanDestroyedTogether(db);
        foreach (var fusion in new[] { Arthalion, Gulamel, Shaurus })
            CheckRevival(db, fusion);
    }

    private static void CheckShaurus(CardsDB db)
    {
        var s = new DuelState(db);
        int ace = s.Add(Shaurus, 0, CardZone.Monster);
        int first = s.Add(Lukias, 0, CardZone.Graveyard);
        int opponent = s.Add(Veiler, 1, CardZone.Monster);
        int response = s.Add(Sting, 1, CardZone.BackRow, false);
        int trap = s.Add(Sting, 1, CardZone.BackRow);
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        Assert.IsFalse(offers.Any(o => o.source == ace), "One Dracotail in the graveyard is insufficient");
        Assert.IsFalse(s.TryActivate(0, ace, 0, target: first, secondTarget: opponent));

        int second = s.Add(Rahu, 0, CardZone.Graveyard);
        int spell = s.Add(Rahu, 1, CardZone.BackRow);
        Assert.IsFalse(s.TryActivate(0, ace, 0, target: first, secondTarget: opponent),
            "A two-target command remains invalid even when a legal graveyard pair exists");
        Assert.IsFalse(s.TryActivate(0, ace, 0, targets: new[] { first, opponent }));
        Assert.IsFalse(s.TryActivate(0, ace, 0, targets: new[] { first, first, opponent }));
        Assert.IsFalse(s.TryActivate(0, ace, 0, targets: new[] { first, second, trap }));
        Assert.IsFalse(s.TryActivate(0, ace, 0, targets: new[] { first, second, response }));
        s.CollectActivations(0, offers);
        var groups = offers.Where(o => o.source == ace).ToList();
        Assert.IsTrue(groups.All(o => o.targets?.Length == 3 && o.targets[0] == first && o.targets[1] == second));
        CollectionAssert.AreEquivalent(new[] { ace, opponent, spell }, groups.Select(o => o.targets[2]));

        var interrupted = s.Fork();
        Assert.IsTrue(interrupted.TryActivate(0, groups.Single(o => o.targets[2] == opponent)));
        Assert.IsTrue(interrupted.TryActivate(1, response, 0, target: second));
        Assert.IsTrue(interrupted.ResolveTop());
        Assert.IsTrue(interrupted.ResolveTop());
        Assert.AreEqual(CardZone.Banished, interrupted.Zone(second));
        Assert.AreEqual(CardZone.Graveyard, interrupted.Zone(first));
        Assert.AreEqual(CardZone.Monster, interrupted.Zone(opponent));

        Assert.IsTrue(s.TryActivate(0, groups.Single(o => o.targets[2] == spell)));
        Assert.IsTrue(s.ResolveTop());
        foreach (int slot in new[] { first, second, spell }) Assert.AreEqual(CardZone.Deck, s.Zone(slot));
    }

    private static void CheckBounce(CardsDB db)
    {
        var s = new DuelState(db);
        int spell = s.Add(Rahu, 0, CardZone.Hand);
        int ace = s.Add(Arthalion, 0, CardZone.ExtraDeck);
        int first = s.Add(Mululu, 0, CardZone.Hand);
        int second = s.Add(Lukias, 0, CardZone.Hand);
        int third = s.Add(Pan, 0, CardZone.Hand);
        int deck = s.Add(Urgula, 0, CardZone.Deck);
        int other = s.Add(Lukias, 0, CardZone.Deck);
        int reply = s.Add(Sting, 1, CardZone.BackRow, false);
        Assert.IsTrue(s.TryActivate(0, spell, 0));
        Assert.IsFalse(s.ResolveTop(ace, materials: new[] { deck, other }));
        Assert.AreEqual(CardZone.Deck, s.Zone(deck));
        Assert.IsTrue(s.ResolveTop(ace, materials: new[] { first, second, third, deck }));
        Assert.IsFalse(s.TryActivate(0, ace, 0, targets: new[] { first, second, third, deck }));
        Assert.IsFalse(s.TryActivate(0, ace, 0, targets: new[] { first, first }));
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        var triple = offers.Single(o => o.source == ace && o.targets != null &&
            o.targets.SequenceEqual(new[] { first, second, third }));
        Assert.IsTrue(s.TryActivate(0, triple));
        Assert.IsTrue(s.TryActivate(1, reply, 0, target: first));
        Assert.IsTrue(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Banished, s.Zone(first));
        Assert.AreEqual(CardZone.Hand, s.Zone(second));
        Assert.AreEqual(CardZone.Hand, s.Zone(third));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(deck));
    }

    private static void CheckSting(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Sting, 0, CardZone.BackRow, false);
        int monster = s.Add(Lukias, 1, CardZone.Graveyard);
        int spell = s.Add(Rahu, 1, CardZone.Graveyard);
        int other = s.Add(Horn, 1, CardZone.Graveyard);
        int another = s.Add(Mululu, 1, CardZone.Graveyard);
        int recycle = s.Add(Pan, 0, CardZone.Graveyard);
        int draw = s.Add(Urgula, 0, CardZone.Deck);
        Assert.IsFalse(s.TryActivate(0, trap, 0, targets: new[] { spell, other }));
        Assert.IsFalse(s.TryActivate(0, trap, 0, targets: new[] { monster, another }));
        Assert.IsTrue(s.Fork().TryActivate(0, trap, 0, target: spell));
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        Assert.AreEqual(4, offers.Count(o => o.source == trap && o.targets != null));
        Assert.IsTrue(s.TryActivate(0, trap, 0, target: monster, secondTarget: spell));
        Assert.IsFalse(s.ResolveTop());
        Assert.AreEqual(CardZone.Banished, s.Zone(monster));
        Assert.AreEqual(CardZone.Banished, s.Zone(spell));
        Assert.IsTrue(s.ResolveTop(recycle));
        Assert.AreEqual(CardZone.Deck, s.Zone(recycle));
        Assert.AreEqual(CardZone.Hand, s.Zone(draw));
    }

    private static void CheckPan(CardsDB db, bool faceUp)
    {
        var s = new DuelState(db);
        int pan = s.Add(Pan, 1, CardZone.Graveyard);
        int ally = s.Add(Lukias, 1, CardZone.Graveyard);
        int defender = s.Add(Gulamel, 1, CardZone.Monster, faceUp);
        int attacker = s.Add(84815190, 0, CardZone.Monster);
        var battle = s.Fork();
        battle.BeginPhase(Phase.Battle);
        Assert.IsTrue(battle.DeclareAttack(attacker, defender));
        for (int i = 0; i < 5; i++) Assert.IsTrue(battle.AdvanceDamageStep());
        Assert.AreEqual(CardZone.Graveyard, battle.Zone(defender));
        Assert.IsFalse(battle.TryActivate(1, pan, 1), "Battle destruction cannot trigger Pan");
        Assert.IsTrue(s.TryActivate(0, attacker, 0, target: defender));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(defender));
        Assert.AreEqual(faceUp, s.TryActivate(1, pan, 1));
        if (!faceUp) return;
        Assert.IsFalse(s.ResolveTop());
        Assert.AreEqual(CardZone.Deck, s.Zone(pan));
        var choices = new List<int>();
        s.CollectChoices(1, choices);
        CollectionAssert.AreEqual(new[] { ally }, choices);
        Assert.IsTrue(s.ResolveTop(ally));
        Assert.AreEqual(CardZone.Monster, s.Zone(ally));
    }

    private static void CheckPanDestroyedTogether(CardsDB db)
    {
        var s = new DuelState(db);
        int albaz = s.Add(68468459, 0, CardZone.Hand);
        int discard = s.Add(Lukias, 0, CardZone.Hand);
        int material = s.Add(84815190, 1, CardZone.Monster);
        int mirrorjade = s.Add(44146295, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TryNormalSummon(0, albaz));
        Assert.IsTrue(s.TryActivate(0, albaz, 0, discard));
        Assert.IsTrue(s.ResolveTop(mirrorjade, materials: new[] { albaz, material }));
        s.BeginPhase(Phase.Main, true);
        int baronne = s.Add(84815190, 1, CardZone.Monster);
        int pan = s.Add(Pan, 1, CardZone.Monster);
        int fusion = s.Add(Gulamel, 1, CardZone.Monster);
        s.Add(Lukias, 1, CardZone.Graveyard);
        Assert.IsTrue(s.TryActivate(1, baronne, 0, target: mirrorjade) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, mirrorjade, 1) && s.ResolveTop());
        s.BeginPhase(Phase.End);
        Assert.IsTrue(s.TryActivate(0, mirrorjade, 2) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(pan));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(fusion));
        Assert.IsFalse(s.TryActivate(1, pan, 1), "Pan must be in the GY before the group is destroyed");
    }

    private static void CheckRevival(CardsDB db, int id)
    {
        var s = new DuelState(db);
        int boss = s.Add(id, 0, CardZone.Monster);
        int ally = s.Add(Lukias, 0, CardZone.Monster);
        int pan = s.Add(Pan, 0, CardZone.Hand);
        int spell = s.Add(Rahu, 0, CardZone.Hand);
        int first = s.Add(Mululu, 0, CardZone.Hand);
        int second = s.Add(Urgula, 0, CardZone.Deck);
        int fusion = s.Add(Arthalion, 0, CardZone.ExtraDeck);
        int horn = s.Add(Horn, 0, CardZone.BackRow, false);
        int reply = s.Add(Veiler, 1, CardZone.Hand);
        int next = s.Add(Veiler, 1, CardZone.Hand);
        Assert.IsTrue(s.TryNormalSummon(0, pan, new[] { boss, ally }));
        Assert.IsFalse(s.TryActivate(0, boss, 1), "Cannot count the group containing the boss");

        var split = s.Fork();
        Assert.IsTrue(split.TryActivate(1, reply, 0, reply, pan));
        Assert.IsTrue(split.TryActivate(1, next, 0, next, pan));
        Assert.IsTrue(split.ResolveTop());
        Assert.IsTrue(split.ResolveTop());
        Assert.IsFalse(split.TryActivate(0, boss, 1), "Two different costs are separate groups");

        Assert.IsTrue(s.TryActivate(0, spell, 0));
        Assert.IsTrue(s.ResolveTop(fusion, materials: new[] { first, second }));
        Assert.IsFalse(s.TryActivate(0, fusion, 0, targets: new[] { first, second }));
        Assert.IsTrue(s.TryActivate(0, boss, 1));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(boss));
        Assert.IsTrue(s.TryActivate(0, horn, 0, target: boss));
        Assert.IsTrue(s.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Banished, s.Zone(boss));
    }
}
