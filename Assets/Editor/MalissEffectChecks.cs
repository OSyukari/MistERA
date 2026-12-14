using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class MalissEffectChecks
{
    private const int Dormouse = 32061192, Rabbit = 69272449, Cat = 96676583, Hare = 20938824,
        Binder = 95454996, Ransom = 68059897, Crypter = 21848500, Underground = 68337209,
        Gwc = 20726052, Mtp = 94722358, Tb = 57111661, Baronne = 84815190, Sting = 80208225;

    public static void Run(CardsDB db)
    {
        CheckProtection(db);
        CheckCombat(db);
        CheckUnderground(db);
        CheckGwc(db);
        CheckTb(db);
        CheckBinder(db);
        CheckCrypter(db);
    }

    private static void CheckProtection(CardsDB db)
    {
        var s = new DuelState(db);
        int baronne = s.Add(Baronne, 0, CardZone.Monster);
        int link = s.Add(Binder, 1, CardZone.Monster);
        int mouse = s.Add(Dormouse, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, baronne, 0, target: link));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(link), "Dormouse protects the Link pointing to it");
        Assert.AreEqual(CardZone.Monster, s.Zone(mouse));

        s = new DuelState(db);
        baronne = s.Add(Baronne, 0, CardZone.Monster);
        link = s.Add(Binder, 1, CardZone.Monster);
        int hare = s.Add(Hare, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, baronne, 0, target: link));
        Assert.IsTrue(s.TryActivate(0, baronne, 0, target: hare));
        Assert.IsTrue(s.ResolveTop());
        s.BeginPhase(Phase.Main, true);
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TryActivate(0, baronne, 0, target: link));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(link));
    }

    private static void CheckCombat(CardsDB db)
    {
        var s = new DuelState(db);
        int link = s.Add(Binder, 0, CardZone.Monster);
        s.Add(Rabbit, 0, CardZone.Monster);
        int enemy = s.Add(Baronne, 1, CardZone.Monster);
        Battle(s, link, enemy);
        Assert.AreEqual(8000, s.Life(0));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(link), "Rabbit prevents damage only");

        s = new DuelState(db);
        link = s.Add(Binder, 0, CardZone.Monster);
        s.Add(Cat, 0, CardZone.Monster);
        enemy = s.Add(Dormouse, 1, CardZone.Monster);
        Battle(s, link, enemy);
        Assert.AreEqual(CardZone.Banished, s.Zone(enemy));
        Assert.AreEqual(6600, s.Life(1));

        s = new DuelState(db);
        s.Add(Ransom, 0, CardZone.Monster);
        enemy = s.Add(Baronne, 1, CardZone.Monster);
        Assert.AreEqual(3000, s.VisibleAttack(0, enemy));
        int adjacent = s.Add(Dormouse, 0, CardZone.Monster);
        Assert.AreEqual(2400, s.VisibleAttack(0, enemy));
        Assert.AreEqual(3000, s.VisibleDefense(0, enemy));
        Assert.AreEqual(900, s.VisibleAttack(0, adjacent));
    }

    private static void Battle(DuelState s, int attacker, int defender)
    {
        s.BeginPhase(Phase.Battle);
        Assert.IsTrue(s.DeclareAttack(attacker, defender));
        for (int i = 0; i < 6; i++) Assert.IsTrue(s.AdvanceDamageStep());
        Assert.AreEqual(DamageStep.None, s.CurrentDamageStep);
    }

    private static void CheckUnderground(CardsDB db)
    {
        var s = new DuelState(db);
        s.Add(Underground, 1, CardZone.BackRow);
        int link = s.Add(Binder, 1, CardZone.Monster);
        int pawn = s.Add(Hare, 1, CardZone.Monster);
        int attacker = s.Add(Baronne, 0, CardZone.Monster);
        s.Add(Gwc, 1, CardZone.Banished);
        s.Add(Gwc, 1, CardZone.Banished);
        s.Add(Mtp, 1, CardZone.Banished);
        Assert.AreEqual(2300, s.VisibleAttack(0, link), "Count distinct Trap names");
        var battle = s.Fork();
        battle.BeginPhase(Phase.Battle);
        Assert.IsFalse(battle.DeclareAttack(attacker, pawn), "Attack restriction is independent of the boost");
        Assert.IsTrue(battle.DeclareAttack(attacker, link));
        s.Add(Tb, 1, CardZone.Banished);
        Assert.AreEqual(5300, s.VisibleAttack(0, link));
        Assert.AreEqual(600, s.VisibleAttack(0, pawn));
    }

    private static void CheckGwc(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Gwc, 0, CardZone.BackRow, false);
        int mouse = s.Add(Dormouse, 0, CardZone.Graveyard);
        s.Add(Binder, 0, CardZone.Monster);
        var swapped = s.Fork();
        swapped.Add(Ransom, 1, CardZone.Monster);
        swapped.Add(Hare, 1, CardZone.Monster);
        Assert.IsTrue(swapped.TryActivate(0, trap, 0));
        Assert.IsFalse(swapped.ResolveTop(mouse));
        Assert.IsTrue(swapped.ResolveTop(accept: true));
        Assert.AreEqual(8300, swapped.Life(0));
        Assert.IsTrue(s.TryActivate(0, trap, 0));
        Assert.IsFalse(s.ResolveTop(mouse));
        Assert.AreEqual(CardZone.Monster, s.Zone(mouse));
        Assert.IsTrue(s.PendingChoice);
        var decline = s.Fork();
        Assert.IsTrue(decline.ResolveTop(accept: false));
        Assert.AreEqual(8000, decline.Life(0));
        Assert.IsTrue(s.ResolveTop(accept: true));
        Assert.AreEqual(8900, s.Life(0));
    }

    private static void CheckTb(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Tb, 0, CardZone.BackRow, false);
        int ace = s.Add(Binder, 0, CardZone.ExtraDeck);
        s.Add(Mtp, 0, CardZone.Deck);
        int opponent = s.Add(Hare, 1, CardZone.Monster);
        s.Add(Gwc, 1, CardZone.BackRow, false);
        Assert.IsFalse(s.TryActivate(0, trap, 0));
        s.Add(Tb, 1, CardZone.BackRow, false);
        Assert.IsTrue(s.TryActivate(0, trap, 0));
        Assert.IsTrue(s.ResolveTop(ace));
        Assert.GreaterOrEqual(s.MonsterPosition(ace), 5);
        Assert.IsFalse(s.TryActivate(0, ace, 1), "Cannot activate while locked");
        s.BeginPhase(Phase.Battle);
        Assert.IsFalse(s.DeclareAttack(ace, opponent));
        s.BeginPhase(Phase.Main, true);
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.Fork().TryActivate(0, ace, 1));
        s.BeginPhase(Phase.Battle);
        Assert.IsTrue(s.DeclareAttack(ace, opponent));

        s = new DuelState(db);
        trap = s.Add(Tb, 0, CardZone.BackRow, false);
        int pawn = s.Add(Dormouse, 0, CardZone.Deck);
        s.Add(Rabbit, 0, CardZone.Deck);
        Assert.IsTrue(s.TryActivate(0, trap, 0));
        Assert.IsTrue(s.ResolveTop(pawn));
        Assert.IsFalse(s.TryActivate(0, pawn, 0));
    }

    private static void CheckBinder(CardsDB db)
    {
        var s = new DuelState(db);
        int link = s.Add(Binder, 0, CardZone.ExtraDeck);
        int a = s.Add(Cat, 0, CardZone.Monster);
        int b = s.Add(Hare, 0, CardZone.Monster);
        int c = s.Add(Rabbit, 0, CardZone.Monster);
        int d = s.Add(Gwc, 1, CardZone.Graveyard);
        int reply = s.Add(Sting, 1, CardZone.BackRow, false);
        Assert.IsTrue(s.TrySummon(0, link, new[] { a, b, c }));
        Assert.IsFalse(s.TryActivate(0, link, 0, targets: new[] { a, b, c, d }));
        Assert.IsFalse(s.TryActivate(0, link, 0, targets: new[] { a, a }));
        Assert.IsTrue(s.Fork().TryActivate(0, link, 0, target: d));
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        var triple = offers.Single(o => o.source == link && o.targets != null &&
            o.targets.SequenceEqual(new[] { a, b, d }));
        Assert.IsTrue(s.TryActivate(0, triple));
        Assert.IsTrue(s.TryActivate(1, reply, 0, target: a));
        Assert.IsTrue(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Banished, s.Zone(a));
        Assert.AreEqual(CardZone.Banished, s.Zone(b));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(c));
        Assert.AreEqual(CardZone.Banished, s.Zone(d));
    }

    private static void CheckCrypter(CardsDB db)
    {
        var s = new DuelState(db);
        int link = s.Add(Crypter, 0, CardZone.ExtraDeck);
        int pawn = s.Add(Rabbit, 0, CardZone.Monster);
        int a = s.Add(Cat, 0, CardZone.Monster);
        int b = s.Add(Hare, 0, CardZone.Monster);
        int c = s.Add(Rabbit, 0, CardZone.Monster);
        int recycle = s.Add(Gwc, 0, CardZone.Banished);
        int reply = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(0, link, new[] { a, b, c }, position: 5));
        Assert.AreEqual(0, s.MonsterPosition(pawn));
        Assert.IsTrue(s.TryActivate(0, link, 0, target: recycle));
        if (s.TryActivate(1, reply, 1))
        {
            Assert.IsTrue(s.ResolveTop());
            Assert.IsFalse(s.TopActivationNegated);
        }
        Assert.IsTrue(s.ResolveTop(reply));
        Assert.AreEqual(CardZone.Banished, s.Zone(reply));
        Assert.AreEqual(CardZone.Monster, s.Zone(link));
    }
}
