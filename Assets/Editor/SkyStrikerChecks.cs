using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class SkyStrikerChecks
{
    private const int Raye = 26077387, Roze = 37351133, Kagari = 63288573,
        Engage = 63166095, Gate = 34433770, Anchor = 98338152, Zero = 76072561;

    public static void Run(CardsDB db)
    {
        Assert.AreEqual(40, db.data.Where(c => c.recipe == null).Sum(c => c.copies));
        Assert.AreEqual(15, db.data.Where(c => c.recipe != null).Sum(c => c.copies));
        Assert.AreEqual(29, db.data.Count(c => c.copies > 0));
        var s = new DuelState(db);
        int raye = s.Add(Raye, 0, CardZone.Monster);
        int kagari = s.Add(Kagari, 0, CardZone.ExtraDeck);
        int engage = s.Add(Engage, 0, CardZone.Hand);
        int anchor = s.Add(Anchor, 0, CardZone.Deck);
        int draw = s.Add(Roze, 0, CardZone.Deck);
        for (int i = 0; i < 3; i++) s.Add(70368879, 0, CardZone.Graveyard);
        Assert.IsFalse(s.TryActivate(0, engage, 0));
        Assert.IsTrue(s.TryActivate(0, raye, 0, raye));
        Assert.IsTrue(s.ResolveTop(kagari));
        Assert.GreaterOrEqual(s.MonsterPosition(kagari), 5);
        Assert.AreEqual(1800, s.VisibleAttack(0, kagari));
        Assert.IsTrue(s.TryActivate(0, engage, 0));
        Assert.IsFalse(s.ResolveTop(anchor));
        Assert.IsTrue(s.MaySkip);
        var declined = s.Fork();
        Assert.IsTrue(declined.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Deck, declined.Zone(draw));
        Assert.IsTrue(s.ResolveTop(accept: true));
        Assert.AreEqual(CardZone.Hand, s.Zone(draw));
        Assert.AreEqual(1900, s.VisibleAttack(0, kagari));

        s = new DuelState(db);
        int gate = s.Add(Gate, 0, CardZone.Hand);
        int a = s.Add(Raye, 0, CardZone.Graveyard);
        int b = s.Add(Roze, 0, CardZone.Graveyard);
        int c = s.Add(Anchor, 0, CardZone.Graveyard);
        int d = s.Add(Engage, 0, CardZone.Graveyard);
        int enemy = s.Add(Raye, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, gate, 0, targets: new[] { a, a, c, d }));
        Assert.IsFalse(s.TryActivate(0, gate, 0, targets: new[] { a, b }));
        int[] selected = { a, b, c, d };
        var offers = new System.Collections.Generic.List<Activation>();
        s.CollectActivations(0, offers);
        var group = offers.Single(x => x.targets?.Length == 4);
        Assert.IsTrue(s.Fork().TryActivate(0, group));
        Assert.IsTrue(s.TryActivate(0, gate, 0, targets: selected));
        selected[0] = enemy;
        Assert.IsFalse(s.ResolveTop());
        Assert.AreEqual(CardZone.Deck, s.Zone(a));
        Assert.IsTrue(s.ResolveTop(enemy));
        Assert.AreEqual(CardZone.Hand, s.Zone(enemy));

        s = new DuelState(db);
        int zero = s.Add(Zero, 0, CardZone.Monster);
        raye = s.Add(Raye, 0, CardZone.Deck);
        int roze = s.Add(Roze, 0, CardZone.Graveyard);
        kagari = s.Add(Kagari, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TrySummon(0, kagari, new[] { zero }));
        Assert.IsTrue(s.TryActivate(0, zero, 1, zero));
        Assert.IsTrue(s.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Monster, s.Zone(raye));
        Assert.AreEqual(CardZone.Monster, s.Zone(roze));
        Assert.IsTrue(s.TrySummon(0, kagari, new[] { raye }));

        s = new DuelState(db);
        int linkage = s.Add(9726840, 0, CardZone.Hand);
        int back = s.Add(Anchor, 0, CardZone.BackRow, false);
        raye = s.Add(Raye, 0, CardZone.Monster);
        kagari = s.Add(Kagari, 0, CardZone.ExtraDeck);
        int shizuku = s.Add(90673288, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TrySummon(0, kagari, new[] { raye }));
        Assert.IsTrue(s.TryActivate(0, linkage, 0));
        Assert.IsFalse(s.ResolveTop(back));
        Assert.AreEqual(CardZone.BackRow, s.Zone(back));
        Assert.IsFalse(s.ResolveTop(kagari));
        Assert.IsTrue(s.ResolveTop(shizuku));
        Assert.GreaterOrEqual(s.MonsterPosition(shizuku), 5);

        s = new DuelState(db);
        zero = s.Add(Zero, 0, CardZone.Monster);
        s.Add(Raye, 0, CardZone.Deck);
        s.Add(Roze, 0, CardZone.Deck);
        int amatsu = s.Add(25072579, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, zero, 1, zero));
        Assert.IsTrue(s.TryActivate(1, amatsu, 0), "Use the ATK before Zero paid its tribute");
        Assert.IsTrue(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop(amatsu));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(amatsu));

        s = new DuelState(db);
        int setBaronne = s.Add(84815190, 0, CardZone.Monster, false);
        int faceUp = s.Add(Raye, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, setBaronne, 0, target: faceUp));
    }
}
