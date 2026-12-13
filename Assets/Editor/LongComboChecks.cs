using System;
using System.Collections.Generic;
using MistEra.Duels;
using NUnit.Framework;

// User-supplied twenty-action reference. Discovery sees only the opening hand.
public static class LongComboChecks
{
    private const int Ki = 36326160, Lil = 73810864, Sweet = 82699999, Frost = 54257392,
        Deal = 6636319, Requiem = 2463794, Crimson = 28803166, Engraver = 60764609,
        EvilLil = 36609519, EvilKi = 9205574, Sunny = 93672138, Sequence = 49867899,
        Desirae = 82135803, Bao = 4731783;

    private static int Find(DuelState game, int id, CardZone zone)
    {
        for (int i = 0; i < game.Count; i++)
            if (game.Controller(i) == 0 && game.Zone(i) == zone && game.VisibleId(0, i) == id) return i;
        return -1;
    }

    private static int Summon(DuelState game, int id, params int[] materials)
    {
        var options = new List<SummonOffer>();
        game.CollectSummons(0, options);
        foreach (var o in options)
        {
            if (game.VisibleId(0, o.slot) != id || o.materials.Length != materials.Length ||
                !Array.TrueForAll(materials, slot => Array.IndexOf(o.materials, slot) >= 0)) continue;
            bool ok = game.PendingChoice ? game.ResolveTop(o.slot, materials: o.materials) :
                o.normal ? game.TryNormalSummon(0, o.slot, o.materials) : game.TrySummon(0, o.slot, o.materials);
            Assert.IsTrue(ok, "Offered summon failed for " + id);
            Assert.AreEqual(CardZone.Monster, game.Zone(o.slot));
            return o.slot;
        }
        Assert.Fail("Expected summon and material group for " + id);
        return -1;
    }

    private static int Choose(DuelState game, int id, bool finishes = true)
    {
        var slots = new List<int>();
        game.CollectChoices(0, slots);
        int selected = slots.FindIndex(slot => game.ChoiceId(0, slot) == id);
        Assert.GreaterOrEqual(selected, 0, "Expected choice " + id);
        Assert.AreEqual(finishes, game.ResolveTop(slots[selected]), "Choice " + id);
        return slots[selected];
    }

    private static void Activate(DuelState game, int source, int index, int cost = -1, int target = -1)
    {
        var offers = new List<Activation>();
        game.CollectActivations(0, offers);
        Assert.IsTrue(offers.Exists(x => x.source == source && x.abilityIndex == index &&
            x.cost == cost && x.target == target), $"Missing activation at slot {source}, ability {index}");
        Assert.IsTrue(game.TryActivate(0, source, index, cost, target));
    }

    private static bool Split(DuelState game, int sunny, int evilKi, int evilLil)
    {
        return game.TryActivate(0, sunny, 0, sunny) && !game.ResolveTop(evilKi) &&
            game.PendingChoice && game.Zone(evilKi) == CardZone.Monster &&
            game.ResolveTop(evilLil) && game.Zone(evilLil) == CardZone.Monster;
    }

    // Check the outcome of an independently found line, including the delayed return
    // and the actual ability to revive both Link monsters. Never modify the candidate.
    public static bool Matches(DuelState main)
    {
        if (main.ChainCount != 0 || main.Finished || main.ActivePlayer != 0 || main.CurrentPhase != Phase.Main)
            return false;
        var game = main.Fork();
        game.BeginPhase(Phase.End);
        int desirae = Find(game, Desirae, CardZone.Monster);
        int sequence = Find(game, Sequence, CardZone.BackRow);
        int sunny = Find(game, Sunny, CardZone.Monster);
        int evilKi = Find(game, EvilKi, CardZone.Graveyard);
        int evilLil = Find(game, EvilLil, CardZone.Graveyard);
        if (Find(game, Bao, CardZone.Monster) < 0 || desirae < 0 || sequence < 0 ||
            game.EquippedTo(sequence) != desirae || sunny < 0 || evilKi < 0 || evilLil < 0) return false;
        game.BeginPhase(Phase.Main, true);
        return game.Fork().TryActivate(0, desirae, 0) && Split(game, sunny, evilKi, evilLil);
    }

    public static void Run(CardsDB db)
    {
        var game = new DeckAnalysis(db).Opening(new[] { Ki });
        int enemy = game.Add(Lil, 1, CardZone.Hand);
        int extender = game.Add(Frost, 1, CardZone.Hand);

        int ki = Summon(game, Ki);
        Activate(game, ki, 0);
        Assert.IsFalse(game.ResolveTop());
        int lil = Choose(game, Lil);
        int deal = Summon(game, Deal, ki);
        var offers = new List<Activation>();
        game.CollectActivations(0, offers);
        int payment = offers.FindIndex(x => x.source == deal && x.costId == Sweet);
        Assert.GreaterOrEqual(payment, 0);
        Activate(game, deal, 0, offers[payment].cost);
        Assert.IsTrue(game.ResolveTop());
        Assert.GreaterOrEqual(Find(game, Sweet, CardZone.Graveyard), 0);
        int requiem = Summon(game, Requiem, deal);
        Activate(game, requiem, 0, requiem);
        Assert.IsFalse(game.ResolveTop());
        int crimson = Choose(game, Crimson);
        Activate(game, crimson, 0);
        Assert.IsFalse(game.ResolveTop());
        int engraver = Choose(game, Engraver);

        int evilLil = Summon(game, EvilLil, crimson, lil);
        Activate(game, evilLil, 1);
        Assert.IsTrue(game.ResolveTop(ki));
        int evilKi = Summon(game, EvilKi, ki, evilLil);
        Activate(game, evilKi, 1);
        Assert.IsTrue(game.ResolveTop(evilLil));
        int sunny = Summon(game, Sunny, evilLil, evilKi);
        Activate(game, sunny, 0, sunny);
        Assert.IsFalse(game.ResolveTop());
        Assert.AreEqual(evilKi, Choose(game, EvilKi, false));
        Assert.AreEqual(evilLil, Choose(game, EvilLil));
        Activate(game, evilKi, 0);
        Assert.IsTrue(game.ResolveTop());
        int drawn = -1;
        for (int i = 0; i < game.Count; i++)
            if (game.Controller(i) == 0 && game.Zone(i) == CardZone.Hand)
            {
                Assert.AreEqual(-1, drawn);
                drawn = i;
            }
        Assert.GreaterOrEqual(drawn, 0);

        Activate(game, engraver, 2, deal);
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.ExtraDeck, game.Zone(deal));
        int sequence = Summon(game, Sequence, engraver, evilLil);
        Activate(game, sequence, 0);
        Assert.IsFalse(game.ResolveTop());
        int desirae = Summon(game, Desirae, engraver, crimson, requiem);
        Assert.AreEqual(CardZone.ExtraDeck, game.Zone(requiem));
        Assert.AreEqual(CardZone.Deck, game.Zone(crimson));
        Assert.AreEqual(CardZone.Deck, game.Zone(engraver));
        int bao = Summon(game, Bao, sequence, evilKi);
        Activate(game, sequence, 1, target: desirae);
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(desirae, game.EquippedTo(sequence));
        Assert.IsFalse(Matches(game));
        // Any card drawn is sufficient. Its identity is never consulted.
        Activate(game, bao, 1, drawn);
        Assert.AreEqual(CardZone.Graveyard, game.Zone(drawn));
        Assert.IsTrue(game.ResolveTop(sunny));
        Assert.IsTrue(Matches(game));
        Assert.AreEqual(CardZone.Banished, game.Zone(bao));

        game.BeginPhase(Phase.End);
        Assert.AreEqual(CardZone.Monster, game.Zone(bao));
        game.BeginPhase(Phase.Main, true);
        Assert.IsTrue(game.TryNormalSummon(1, enemy));
        Assert.IsTrue(game.TryActivate(1, extender, 0));
        Activate(game, desirae, 0);
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.ResolveTop(materials: new[] { enemy, extender }));
        Assert.IsTrue(Split(game, sunny, evilKi, evilLil));
        Activate(game, evilLil, 0, target: enemy);
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, game.Zone(enemy));
    }
}
