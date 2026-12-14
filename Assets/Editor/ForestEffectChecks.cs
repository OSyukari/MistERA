using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class ForestEffectChecks
{
    private const int Witch = 4398189, Astellar = 25592142, Elzette = 61980241, Silvy = 98385955,
        Poplar = 5800323, Silvera = 41924516, Moa = 46174776, Saint = 85065943, Vengeance = 23151193,
        Woes = 62995268, Hallowed = 94845588, Spoils = 3496543, Deception = 66328392, Baronne = 84815190;

    public static void Run(CardsDB db)
    {
        var s = new DuelState(db);
        int copy = s.Add(Hallowed, 0, CardZone.Hand);
        s.Add(Hallowed, 0, CardZone.Hand);
        s.Add(46396218, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TryActivate(0, copy, 0), "Hallowed itself is not a Sinful Spoils card");
        s = new DuelState(db);
        int witch = s.Add(Witch, 0, CardZone.Hand);
        int tuner = s.Add(Astellar, 0, CardZone.Monster);
        int other = s.Add(Elzette, 0, CardZone.Monster);
        int poplar = s.Add(Poplar, 0, CardZone.ExtraDeck);
        int search = s.Add(Silvy, 0, CardZone.Deck);
        int hallowed = s.Add(Hallowed, 0, CardZone.Hand);
        s.Add(Deception, 0, CardZone.Hand);
        s.Add(Spoils, 0, CardZone.Hand);
        s.Add(Moa, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TrySummon(0, poplar, new[] { tuner, other }));
        Assert.IsTrue(s.TryActivate(0, witch, 0));
        var decline = s.Fork();
        Assert.IsTrue(decline.ResolveTop(accept: false));
        var dark = decline.Fork();
        int stardust = dark.Add(44508094, 0, CardZone.Monster);
        int pater = dark.Add(27572350, 0, CardZone.ExtraDeck);
        Assert.IsFalse(dark.TrySummon(0, pater, new[] { tuner, stardust }));
        Assert.IsTrue(dark.TryActivate(0, witch, 1, target: tuner) && dark.ResolveTop());
        Assert.IsTrue(dark.TrySummon(0, pater, new[] { tuner, stardust }));
        Assert.IsTrue(decline.TryActivate(0, hallowed, 0));
        Assert.IsTrue(s.ResolveTop(search));
        Assert.IsFalse(s.TryActivate(0, hallowed, 0), "DARK Extra Deck lock after search");
        Assert.IsTrue(s.TryActivate(0, witch, 1, target: tuner) && s.ResolveTop());
        Assert.IsTrue(s.TrySummon(0, poplar, new[] { tuner, other }));
        Assert.IsTrue(s.TryActivate(0, poplar, 0, target: tuner, secondTarget: other) && s.ResolveTop());
        Assert.AreEqual(CardZone.BackRow, s.Zone(tuner));
        Assert.AreEqual(CardZone.BackRow, s.Zone(other));
        Assert.AreNotEqual(s.Column(tuner), s.Column(other));
        int starter = s.Add(Astellar, 0, CardZone.Monster);
        s.Add(Silvy, 0, CardZone.Deck);
        Assert.IsTrue(s.TryActivate(0, starter, 0, cost: other), "Placed monster counts as a Spell");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(other));

        s = new DuelState(db);
        int vengeance = s.Add(Vengeance, 0, CardZone.Hand);
        int spell = s.Add(Spoils, 0, CardZone.Graveyard);
        int trap = s.Add(Woes, 0, CardZone.Hand);
        Assert.IsFalse(s.TryActivate(0, vengeance, 0, cost: spell));
        Assert.IsFalse(s.TryActivate(0, vengeance, 0, costs: new[] { spell, spell }));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(spell));
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        Assert.IsTrue(s.TryActivate(0, offers.Single(x => x.source == vengeance)));
        Assert.AreEqual(CardZone.Banished, s.Zone(spell));
        Assert.AreEqual(CardZone.Banished, s.Zone(trap));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(vengeance));

        s = new DuelState(db);
        hallowed = s.Add(Hallowed, 0, CardZone.Hand);
        int a = s.Add(Deception, 0, CardZone.BackRow);
        int b = s.Add(Spoils, 0, CardZone.Hand);
        int saint = s.Add(Saint, 0, CardZone.ExtraDeck);
        int foe = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, hallowed, 0));
        Assert.IsFalse(s.ResolveTop(saint, materials: new[] { a, a }));
        Assert.AreEqual(CardZone.BackRow, s.Zone(a));
        Assert.IsTrue(s.ResolveTop(saint, materials: new[] { a, b }));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(a));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(b));
        s.BeginPhase(Phase.Main, true);
        Assert.IsFalse(s.TryActivate(1, foe, 0, target: saint));
        Assert.IsFalse(s.TryActivate(1, foe, 0, target: foe));
        s.BeginPhase(Phase.Battle);
        int weak = s.Add(Astellar, 0, CardZone.Monster);
        Assert.IsTrue(s.DeclareAttack(foe, weak));
        for (int i = 0; i < 6; i++) Assert.IsTrue(s.AdvanceDamageStep());
        Assert.AreEqual(5000, s.Life(1));
        Assert.AreEqual(8000, s.Life(0));

        s = new DuelState(db);
        int silvera = s.Add(Silvera, 0, CardZone.ExtraDeck);
        tuner = s.Add(Silvy, 0, CardZone.Monster);
        other = s.Add(Astellar, 0, CardZone.Monster);
        weak = s.Add(Elzette, 1, CardZone.Monster);
        int link = s.Add(8491308, 1, CardZone.Monster);
        int defense = s.VisibleDefense(0, weak).Value;
        Assert.IsTrue(s.TrySummon(0, silvera, new[] { tuner, other }, defense: false));
        Assert.IsTrue(s.TryActivate(0, silvera, 0) && s.ResolveTop());
        Assert.AreEqual(0, s.VisibleId(0, weak));
        Assert.AreEqual(8491308, s.VisibleId(0, link));
        Assert.AreEqual(2400, s.VisibleAttack(0, silvera));
        s.BeginPhase(Phase.Battle);
        Assert.IsTrue(s.DeclareAttack(silvera, weak));
        for (int i = 0; i < 6; i++) Assert.IsTrue(s.AdvanceDamageStep());
        Assert.AreEqual(8000 - 2 * (2400 - defense), s.Life(1));
    }
}
