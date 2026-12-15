using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class DuelTriChecks
{
    private const int Kitt = 56196385, Ferrijit = 26847978, Fuwalos = 42141493,
        Albaz = 68468459, Pentestag = 72336818, Upstart = 70368879;

    public static void Run(CardsDB db)
    {
        Assert.AreEqual(9, db.GetDefinition(Ferrijit).linkMarkers);
        var s = new DuelState(db);
        int kitt = s.Add(Kitt, 0, CardZone.Monster);
        int beast = s.Add(Kitt, 0, CardZone.Graveyard);
        int wing = s.Add(Fuwalos, 0, CardZone.Graveyard);
        int dragon = s.Add(Albaz, 0, CardZone.Graveyard);
        int outsider = s.Add(Albaz, 0, CardZone.Monster);
        int otherLink = s.Add(Pentestag, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TryActivate(0, kitt, 1, costs: new[] { beast, wing }));
        int blossom = s.Add(Ferrijit, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TryActivate(0, kitt, 1, beast));
        Assert.IsFalse(s.TryActivate(0, kitt, 1, costs: new[] { beast, beast }));
        Assert.IsFalse(s.TryActivate(0, kitt, 1, costs: new[] { beast, dragon }));
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        var summon = offers.Single(o => o.source == kitt);
        CollectionAssert.AreEquivalent(new[] { beast, wing }, summon.costs);
        Assert.IsTrue(s.TryActivate(0, summon));
        Assert.AreEqual(CardZone.Banished, s.Zone(beast));
        Assert.AreEqual(CardZone.Banished, s.Zone(wing));
        Assert.IsFalse(s.ResolveTop(otherLink));
        Assert.IsTrue(s.ResolveTop(blossom));
        Assert.AreEqual(CardZone.Monster, s.Zone(blossom));
        Assert.IsFalse(s.Fork().TrySummon(0, otherLink, new[] { outsider, blossom }));
        Assert.IsTrue(s.TrySummon(0, otherLink, new[] { kitt, blossom }));

        var f = new DuelState(db);
        int source = f.Add(Ferrijit, 0, CardZone.Monster);
        int link = f.Add(Pentestag, 0, CardZone.ExtraDeck);
        int albaz = f.Add(Albaz, 0, CardZone.Monster);
        f.Add(Albaz, 0, CardZone.Hand);
        Assert.IsFalse(f.TryActivate(0, source, 0));
        int bird = f.Add(Fuwalos, 0, CardZone.Hand);
        Assert.IsTrue(f.TryActivate(0, source, 0) && f.ResolveTop(bird));
        Assert.AreEqual(CardZone.Monster, f.Zone(bird));
        int[] pair = { source, albaz };
        Assert.IsFalse(f.TrySummon(0, link, pair));
        f.BeginPhase(Phase.Main, true);
        f.BeginPhase(Phase.Main, true);
        Assert.IsTrue(f.TrySummon(0, link, pair));
        Assert.IsFalse(f.TryActivate(0, source, 1), "No card to draw");
        int first = f.Add(Kitt, 0, CardZone.Deck);
        int next = f.Add(Albaz, 0, CardZone.Deck);
        int draw = f.Add(Upstart, 0, CardZone.Hand);
        Assert.IsTrue(f.TryActivate(0, source, 1) && f.ResolveTop(first));
        Assert.AreEqual(CardZone.Deck, f.Zone(first));
        Assert.IsTrue(f.TryActivate(0, draw, 0) && f.ResolveTop());
        Assert.AreEqual(CardZone.Hand, f.Zone(next), "Returned card must be at the bottom");
    }
}
