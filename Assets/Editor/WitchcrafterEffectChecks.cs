using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class WitchcrafterEffectChecks
{
    private const int Genni = 64756282, Scroll = 19673561, Bystreet = 83289866, Verre = 21522601,
        Creation = 57916305, Holiday = 83301414, Patronus = 94553671, Pittore = 95245544,
        Haine = 84523092, Schmietta = 21744288, Raye = 26077387;

    public static void Run(CardsDB db)
    {
        CheckPittore(db);
        CheckSubstitution(db);
        CheckCopy(db);
        CheckPatronus(db);
        CheckVerre(db);
    }

    private static void CheckPittore(CardsDB db)
    {
        var s = new DuelState(db);
        int source = s.Add(Pittore, 0, CardZone.Graveyard);
        Assert.IsFalse(s.TryActivate(0, source, 1));
        int drawn = s.Add(Raye, 0, CardZone.Deck);
        int held = s.Add(Raye, 0, CardZone.Hand);
        var normal = s.Fork();
        int witch = normal.Add(Genni, 0, CardZone.Hand);
        Assert.IsTrue(normal.TryActivate(0, source, 1));
        Assert.IsFalse(normal.ResolveTop());
        Assert.IsTrue(normal.ResolveTop(witch));
        Assert.AreEqual(CardZone.Graveyard, normal.Zone(witch));
        Assert.AreEqual(CardZone.Hand, normal.Zone(drawn));
        Assert.IsTrue(s.TryActivate(0, source, 1));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Banished, s.Zone(held));
        Assert.AreEqual(CardZone.Banished, s.Zone(drawn));
    }

    private static void CheckSubstitution(CardsDB db)
    {
        foreach (int id in new[] { Scroll, Bystreet })
        {
            var s = new DuelState(db);
            int spell = s.Add(id, 0, CardZone.BackRow);
            int second = s.Add(id, 0, CardZone.BackRow);
            int set = s.Add(id, 0, CardZone.BackRow, false);
            int low = s.Add(Schmietta, 0, CardZone.Monster);
            int summoned = s.Add(Verre, 0, CardZone.Deck);
            s.Add(Haine, 1, CardZone.Monster);
            Assert.IsFalse(s.TryActivate(0, low, 0, set));
            var offers = new List<Activation>();
            s.CollectActivations(0, offers);
            Assert.IsTrue(s.TryActivate(0, offers.Single(m => m.source == low && m.cost == spell)));
            Assert.AreEqual(CardZone.Graveyard, s.Zone(spell));
            Assert.AreEqual(CardZone.Graveyard, s.Zone(low));
            Assert.IsTrue(s.ResolveTop(summoned));
            Assert.IsFalse(s.TryActivate(0, summoned, 0, second));
            s.BeginPhase(Phase.End);
            int place = db.GetDefinition(id).abilities.FindIndex(a => a.id == "place");
            Assert.IsFalse(s.TryActivate(0, spell, place));
            s.BeginPhase(Phase.End, true);
            s.BeginPhase(Phase.End, true);
            Assert.IsTrue(s.TryActivate(0, spell, place));
            Assert.IsTrue(s.ResolveTop());
            Assert.IsFalse(s.TryActivate(0, summoned, 0, spell));
        }
    }

    private static void CheckCopy(CardsDB db)
    {
        var s = new DuelState(db);
        int genni = s.Add(Genni, 0, CardZone.Graveyard);
        int second = s.Add(Genni, 0, CardZone.Graveyard);
        int creation = s.Add(Creation, 0, CardZone.Graveyard);
        int holiday = s.Add(Holiday, 0, CardZone.Graveyard);
        int continuous = s.Add(Bystreet, 0, CardZone.Graveyard);
        int monster = s.Add(Haine, 0, CardZone.Deck);
        int hand = s.Add(Creation, 0, CardZone.Hand);
        int backup = s.Add(Pittore, 0, CardZone.Deck);
        int ash = s.Add(14558128, 1, CardZone.Hand);
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        Assert.IsFalse(offers.Any(m => m.source == genni && (m.target == genni || m.cost == continuous)));
        var targeted = s.Fork();
        Assert.IsTrue(targeted.TryActivate(0, offers.Single(m => m.source == genni && m.cost == holiday && m.target == second)));
        Assert.IsTrue(targeted.ResolveTop());
        Assert.AreEqual(CardZone.Monster, targeted.Zone(second));
        Assert.IsTrue(s.TryActivate(0, offers.Single(m => m.source == genni && m.cost == creation)));
        Assert.AreEqual(CardZone.Banished, s.Zone(genni));
        Assert.AreEqual(CardZone.Banished, s.Zone(creation));
        Assert.IsFalse(s.TryActivate(1, ash, 0, ash), "Genni clears the copied operation information");
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop(monster));
        Assert.AreEqual(CardZone.Hand, s.Zone(monster));
        s.CollectActivations(0, offers);
        Assert.IsFalse(offers.Any(m => m.source == second));
        Assert.IsTrue(s.TryActivate(0, hand, 0));
        Assert.IsTrue(s.Fork().TryActivate(1, ash, 0, ash), "Creation itself still permits Ash");
        Assert.IsTrue(s.ResolveTop(backup));

        var fusion = new DuelState(db);
        int copy = fusion.Add(Genni, 0, CardZone.Graveyard);
        int spell = fusion.Add(35098357, 0, CardZone.Graveyard);
        int vice = fusion.Add(9603252, 0, CardZone.ExtraDeck);
        int first = fusion.Add(Pittore, 0, CardZone.Monster);
        int other = fusion.Add(Haine, 0, CardZone.Hand);
        fusion.CollectActivations(0, offers);
        Assert.IsTrue(fusion.TryActivate(0, offers.Single(m => m.source == copy && m.cost == spell)));
        Assert.IsFalse(fusion.ResolveTop());
        Assert.IsFalse(fusion.ResolveTop(vice, materials: new[] { first, first }));
        Assert.IsTrue(fusion.ResolveTop(vice, materials: new[] { first, other }));
        Assert.AreEqual(CardZone.Monster, fusion.Zone(vice));
    }

    private static void CheckPatronus(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Patronus, 0, CardZone.Graveyard);
        int one = s.Add(Creation, 0, CardZone.Banished);
        int same = s.Add(Creation, 0, CardZone.Banished);
        int two = s.Add(Holiday, 0, CardZone.Banished);
        int hidden = s.Add(Scroll, 0, CardZone.Banished, false);
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        Assert.AreEqual(2, offers.Count(m => m.source == trap && m.targets != null));
        Assert.IsFalse(s.TryActivate(0, trap, 2, targets: new[] { one, same }));
        Assert.IsFalse(s.TryActivate(0, trap, 2, targets: new[] { one, hidden }));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(trap));
        Assert.IsTrue(s.TryActivate(0, offers.Single(m => m.source == trap && m.targets != null && m.targets[0] == one)));
        Assert.AreEqual(CardZone.Banished, s.Zone(trap));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Hand, s.Zone(one));
        Assert.AreEqual(CardZone.Hand, s.Zone(two));
        Assert.AreEqual(CardZone.Banished, s.Zone(same));

        var sent = new DuelState(db);
        int faceUp = sent.Add(Patronus, 0, CardZone.BackRow);
        int target = sent.Add(Holiday, 0, CardZone.Banished);
        int enemy = sent.Add(Haine, 1, CardZone.Monster);
        int spell = sent.Add(Creation, 1, CardZone.Hand);
        Assert.IsTrue(sent.TryActivate(1, enemy, 0, cost: spell, target: faceUp));
        Assert.IsTrue(sent.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, sent.Zone(faceUp));
        Assert.IsFalse(sent.TryActivate(0, faceUp, 2, target: target));
        sent.BeginPhase(Phase.Main, true);
        Assert.IsTrue(sent.TryActivate(0, faceUp, 2, target: target));
        Assert.IsTrue(sent.ResolveTop());
        Assert.AreEqual(CardZone.Hand, sent.Zone(target));
    }

    private static void CheckVerre(CardsDB db)
    {
        var s = new DuelState(db);
        int source = s.Add(Verre, 0, CardZone.Monster);
        int fighter = s.Add(Pittore, 0, CardZone.Monster);
        int opposing = s.Add(Haine, 1, CardZone.Monster);
        int one = s.Add(Creation, 0, CardZone.Hand);
        int same = s.Add(Creation, 0, CardZone.Hand);
        int two = s.Add(Holiday, 0, CardZone.Hand);
        int scroll = s.Add(Scroll, 0, CardZone.Hand);
        int draw = s.Add(Genni, 0, CardZone.Deck);
        Assert.IsTrue(s.TryActivate(0, scroll, 1));
        Assert.IsTrue(s.ResolveTop());
        s.BeginPhase(Phase.Battle);
        Assert.IsTrue(s.DeclareAttack(fighter, opposing));
        Assert.IsTrue(s.AdvanceDamageStep());
        Assert.IsTrue(s.AdvanceDamageStep());
        Assert.IsFalse(s.TryActivate(0, source, 1));
        Assert.IsTrue(s.AdvanceDamageStep());
        Assert.IsTrue(s.TryActivate(0, source, 1));
        Assert.IsFalse(s.ResolveTop());
        var picks = new List<int>();
        s.CollectChoices(0, picks);
        CollectionAssert.AreEquivalent(new[] { one, same, two }, picks);
        var confirmed = new List<int>();
        s.HandCardConfirmed += (viewer, id) =>
        {
            Assert.AreEqual(1, viewer);
            confirmed.Add(id);
        };
        Assert.IsFalse(s.ResolveTop(materials: new[] { one, same }));
        Assert.IsTrue(s.Fork().ResolveTop(materials: new[] { one }));
        Assert.IsEmpty(confirmed);
        Assert.AreEqual(0, s.VisibleId(1, one));
        Assert.IsTrue(s.ResolveTop(materials: new[] { one, two }));
        CollectionAssert.AreEquivalent(new[] { Creation, Holiday }, confirmed);
        Assert.AreEqual(0, s.VisibleId(1, one));
        Assert.AreEqual(0, s.VisibleId(1, two));
        Assert.AreEqual(0, s.VisibleId(1, same));
        Assert.AreEqual(3000, s.VisibleAttack(0, fighter));
        Assert.AreEqual(3500, s.VisibleDefense(0, fighter));
        Assert.IsTrue(s.AdvanceDamageStep());
        Assert.AreEqual(7400, s.Life(1));
        Assert.IsTrue(s.AdvanceDamageStep());
        Assert.IsTrue(s.TryActivate(0, scroll, 2));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Hand, s.Zone(draw));
        Assert.IsTrue(s.AdvanceDamageStep());
        s.BeginPhase(Phase.Main, true);
        Assert.AreEqual(1000, s.VisibleAttack(0, fighter));
        int next = s.Add(Haine, 1, CardZone.Monster);
        s.BeginPhase(Phase.Battle);
        Assert.IsTrue(s.DeclareAttack(next, fighter));
        for (int i = 0; i < 3; i++) Assert.IsTrue(s.AdvanceDamageStep());
        Assert.IsTrue(s.TryActivate(0, source, 1));
        confirmed.Clear();
        Assert.IsTrue(s.ResolveTop(materials: new[] { one, two }));
        CollectionAssert.AreEquivalent(new[] { Creation, Holiday }, confirmed);
        Assert.AreEqual(3000, s.VisibleAttack(0, fighter));
        Assert.AreEqual(0, s.VisibleId(1, two));
    }
}
