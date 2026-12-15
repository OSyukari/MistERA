using System.Collections.Generic;
using MistEra.Duels;
using NUnit.Framework;
using Z = MistEra.Duels.CardZone;

public static class DogmaSupportChecks
{
    public static void Run(CardsDB db)
    {
        RitualSelection(db);
        PairedTargets(db);
        OpposingChoices(db);
        ExtraDeckEvents(db);
        GroupTargets(db);
        AttackDeclaration(db);
        IncredibleEcclesia(db);
        RecoverAfterFusion(db);
        QuemAndCartesia(db);
        BystialAluber(db);
        SynchroEcclesia(db);
    }

    private static void IncredibleEcclesia(CardsDB db)
    {
        var s = new DuelState(db);
        int source = s.Add(55273560, 0, Z.Hand);
        s.Add(33296432, 0, Z.Monster);
        s.Add(96891787, 1, Z.Monster);
        Assert.IsFalse(s.TryActivate(0, source, 0), "Equal monster counts do not qualify.");
        s.Add(96891787, 1, Z.Monster, false);
        Assert.IsTrue(s.TryActivate(0, source, 0));
        Assert.AreEqual(0, s.ChainCount, "The summon does not start a chain.");
        Assert.AreEqual(Z.Monster, s.Zone(source));
        int alias = s.Add(45005708, 0, Z.Deck);
        Assert.IsFalse(s.TryActivate(0, source, 1), "Aluber has its own name in the Deck.");
        int hand = s.Add(82489470, 0, Z.Hand);
        int deck = s.Add(68468459, 0, Z.Deck);
        Assert.IsTrue(s.TryActivate(0, source, 1));
        Assert.AreEqual(Z.Graveyard, s.Zone(source));
        Assert.IsFalse(s.ResolveTop(alias));
        Assert.IsTrue(s.Fork().ResolveTop(deck));
        Assert.IsTrue(s.ResolveTop(hand));
        Assert.AreEqual(Z.Monster, s.Zone(hand));
    }

    private static void RecoverAfterFusion(CardsDB db)
    {
        var s = new DuelState(db);
        int ecclesia = s.Add(55273560, 0, Z.Graveyard);
        int cartesia = s.Add(95515789, 0, Z.Graveyard);
        var old = s.Fork();
        old.Add(87746184, 0, Z.Graveyard);
        old.BeginPhase(Phase.End);
        Assert.IsFalse(old.TryActivate(0, ecclesia, 2));
        Assert.IsFalse(old.TryActivate(0, cartesia, 2));
        int nadir = s.Add(1984618, 0, Z.Hand);
        int fusion = s.Add(87746184, 0, Z.ExtraDeck);
        int maximus = s.Add(95679145, 0, Z.Deck);
        Assert.IsTrue(s.TryActivate(0, nadir, 0));
        Assert.IsFalse(s.ResolveTop(fusion));
        Assert.IsTrue(s.ResolveTop(maximus));
        Assert.IsTrue(s.TryActivate(0, maximus, 0, cost: fusion));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(Z.Banished, s.Zone(fusion));
        s.BeginPhase(Phase.End);
        Assert.IsTrue(s.Fork().TryActivate(0, ecclesia, 2));
        Assert.IsTrue(s.TryActivate(0, cartesia, 2));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(Z.Hand, s.Zone(cartesia));
    }

    private static void QuemAndCartesia(CardsDB db)
    {
        var s = new DuelState(db);
        int quem = s.Add(45883110, 0, Z.Hand);
        s.Add(36637374, 0, Z.Deck);
        Assert.IsTrue(s.TryNormalSummon(0, quem));
        Assert.IsFalse(s.TryActivate(0, quem, 0), "A Branded card must explicitly mention Albaz.");
        int named = s.Add(95515789, 0, Z.Deck);
        Assert.IsTrue(s.TryActivate(0, quem, 0));
        Assert.IsTrue(s.ResolveTop(named));
        Assert.AreEqual(Z.Graveyard, s.Zone(named));

        s = new DuelState(db);
        int hand = s.Add(95515789, 0, Z.Hand);
        int albaz = s.Add(68468459, 0, Z.Monster, false);
        Assert.IsFalse(s.TryActivate(0, hand, 0));
        s.Add(45005708, 0, Z.Graveyard);
        Assert.IsTrue(s.TryActivate(0, hand, 0));
        Assert.IsTrue(s.ResolveTop());
        int result = s.Add(87746184, 0, Z.ExtraDeck);
        Assert.IsTrue(s.TryActivate(0, hand, 1));
        Assert.IsTrue(s.ResolveTop(result, materials: new[] { hand, albaz }));
        Assert.AreEqual(Z.Monster, s.Zone(result));
    }

    private static void BystialAluber(CardsDB db)
    {
        var s = new DuelState(db);
        int source = s.Add(45005708, 0, Z.Hand);
        int discard = s.Add(95515789, 0, Z.Hand);
        int grave = s.Add(68468459, 1, Z.Graveyard);
        int enemy = s.Add(68468459, 1, Z.Monster);
        int wrong = s.Add(96891787, 1, Z.Monster);
        Assert.IsTrue(s.TryNormalSummon(0, source));
        Assert.IsFalse(s.TryActivate(0, source, 1, discard, wrong));
        Assert.AreEqual(Z.Hand, s.Zone(discard));
        var summon = s.Fork();
        Assert.IsTrue(summon.TryActivate(0, source, 0, discard, grave));
        Assert.AreEqual(Z.Monster, summon.Zone(source));
        Assert.AreEqual(Z.Graveyard, summon.Zone(discard));
        Assert.IsTrue(summon.ResolveTop());
        Assert.AreEqual(Z.Graveyard, summon.Zone(source));
        Assert.AreEqual(Z.Monster, summon.Zone(grave));
        Assert.AreEqual(0, summon.Controller(grave));
        Assert.IsTrue(s.TryActivate(0, source, 1, discard, enemy));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(Z.Graveyard, s.Zone(source));
        Assert.AreEqual(0, s.Controller(enemy));
        s.BeginPhase(Phase.End);
        Assert.AreEqual(1, s.Controller(enemy));
    }

    private static void SynchroEcclesia(CardsDB db)
    {
        var s = new DuelState(db);
        int source = s.Add(78397661, 0, Z.Monster);
        s.Add(25451383, 0, Z.Graveyard);
        Assert.IsFalse(s.TryActivate(0, source, 0), "Level 8 remains outside the level limit even under an alias.");
        int quem = s.Add(45883110, 0, Z.Graveyard);
        Assert.IsTrue(s.TryActivate(0, source, 0));
        Assert.IsTrue(s.ResolveTop(quem));
        Assert.AreEqual(Z.Banished, s.Zone(source));
        Assert.AreEqual(Z.Monster, s.Zone(quem));
        s.BeginPhase(Phase.End);
        Assert.AreEqual(Z.Monster, s.Zone(source));
    }

    private static void AttackDeclaration(CardsDB db)
    {
        var s = new DuelState(db);
        int knight = s.Add(69680031, 0, Z.Monster);
        int other = s.Add(62962630, 0, Z.Monster);
        int defender = s.Add(96891787, 1, Z.Monster);
        s.BeginPhase(Phase.Battle);
        var unrelated = s.Fork();
        Assert.IsTrue(unrelated.DeclareAttack(other, defender));
        Assert.IsFalse(unrelated.TryActivate(0, knight, 1), "The defender's tag cannot qualify the attacker.");
        Assert.IsTrue(s.DeclareAttack(knight, defender));
        Assert.IsTrue(s.TryActivate(0, knight, 1));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(3000, s.VisibleAttack(0, knight));
        Assert.AreEqual(1800, s.VisibleAttack(0, other));
    }

    private static void RitualSelection(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(42158279, 0, Z.BackRow, false);
        int knight = s.Add(40352445, 0, Z.Deck);
        int first = s.Add(33296432, 0, Z.Monster);
        int other = s.Add(62962630, 0, Z.Monster);
        Assert.IsFalse(s.TryActivate(0, trap, 0), "A non-Dogmatika Effect Monster cannot supply the remaining levels.");
        int second = s.Add(96891787, 0, Z.Monster);
        Assert.IsTrue(s.TryActivate(0, trap, 0));
        Assert.IsFalse(s.ResolveTop(knight));
        Assert.IsFalse(s.ResolveTop(other));
        Assert.IsFalse(s.ResolveTop(first));
        var fork = s.Fork();
        Assert.IsFalse(fork.ResolveTop(first), "A single tribute cannot be counted twice.");
        Assert.IsTrue(fork.PendingChoice);
        var legal = new List<int>();
        fork.CollectChoices(0, legal);
        CollectionAssert.AreEqual(new[] { second }, legal);
        Assert.IsTrue(s.ResolveTop(second));
        Assert.AreEqual(Z.Monster, s.Zone(knight));
        Assert.AreEqual(Z.Graveyard, s.Zone(first));
        Assert.AreEqual(Z.Graveyard, s.Zone(second));
        Assert.AreEqual(Z.Monster, fork.Zone(first));
        Assert.AreEqual(Z.Deck, fork.Zone(knight));
    }

    private static void PairedTargets(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(56588755, 0, Z.BackRow, false);
        int fusion = s.Add(44146295, 1, Z.Banished);
        int synchro = s.Add(84815190, 1, Z.Monster);
        int enemy = s.Add(87746184, 1, Z.Monster);
        Assert.IsFalse(s.TryActivate(0, trap, 0, target: fusion, secondTarget: synchro));
        Assert.IsTrue(s.TryActivate(0, trap, 0, target: fusion, secondTarget: enemy));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(Z.ExtraDeck, s.Zone(fusion));

        s = new DuelState(db);
        trap = s.Add(42158279, 0, Z.Graveyard);
        int adin = s.Add(33296432, 0, Z.Graveyard);
        int theo = s.Add(96891787, 0, Z.Graveyard);
        int law = s.Add(30394645, 0, Z.Graveyard);
        Assert.IsFalse(s.TryActivate(0, trap, 1, target: adin, secondTarget: theo));
        Assert.AreEqual(Z.Graveyard, s.Zone(trap));
        Assert.IsTrue(s.TryActivate(0, trap, 1, target: adin, secondTarget: law));
        Assert.IsTrue(s.ResolveTop(law));
        Assert.AreEqual(Z.Hand, s.Zone(law));
        Assert.AreEqual(Z.Deck, s.Zone(adin));
        Assert.AreEqual(Z.Banished, s.Zone(trap));
    }

    private static void OpposingChoices(CardsDB db)
    {
        var s = new DuelState(db);
        int maximus = s.Add(95679145, 0, Z.Monster);
        int mine = s.Add(44146295, 0, Z.ExtraDeck);
        int copy = s.Add(44146295, 0, Z.ExtraDeck);
        int theirs = s.Add(87746184, 1, Z.ExtraDeck);
        int next = s.Add(87746184, 1, Z.ExtraDeck);
        Assert.IsFalse(s.TryActivate(0, maximus, 1));
        int other = s.Add(84815190, 0, Z.ExtraDeck);
        Assert.IsTrue(s.TryActivate(0, maximus, 1));
        Assert.IsFalse(s.ResolveTop(mine));
        Assert.IsFalse(s.ResolveTop(copy));
        Assert.IsFalse(s.ResolveTop(other));
        Assert.AreEqual(1, s.ChoosingPlayer);
        Assert.AreEqual(0, s.ChoiceId(0, theirs));
        Assert.IsFalse(s.ResolveTop(theirs));
        Assert.IsTrue(s.ResolveTop(next));
        Assert.AreEqual(Z.ExtraDeck, s.Zone(copy));
        Assert.AreEqual(Z.Graveyard, s.Zone(next));
    }

    private static void ExtraDeckEvents(CardsDB db)
    {
        var s = new DuelState(db);
        int summon = s.Add(13694209, 0, Z.Hand);
        int theo = s.Add(96891787, 0, Z.Hand);
        int nadir = s.Add(1984618, 0, Z.Hand);
        int send = s.Add(87746184, 0, Z.ExtraDeck);
        int low = s.Add(33296432, 0, Z.Deck);
        int high = s.Add(22073844, 0, Z.Deck);
        s.Add(84815190, 1, Z.Monster);
        Assert.IsFalse(s.TryActivate(0, theo, 0), "Printed type alone does not establish summon origin.");
        Assert.IsTrue(s.TryActivate(0, nadir, 0));
        Assert.IsFalse(s.ResolveTop(send));
        Assert.IsFalse(s.ResolveTop(high));
        Assert.IsTrue(s.ResolveTop(low));
        Assert.IsTrue(s.TryActivate(0, summon, 0));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(Z.Monster, s.Zone(summon));
    }

    private static void GroupTargets(CardsDB db)
    {
        var s = new DuelState(db);
        int source = s.Add(22073844, 0, Z.Hand);
        int a = s.Add(44146295, 0, Z.Graveyard);
        int b = s.Add(87746184, 0, Z.Graveyard);
        int c = s.Add(44146295, 1, Z.Graveyard);
        int d = s.Add(84815190, 1, Z.Graveyard);
        Assert.IsFalse(s.TryActivate(0, source, 0, targets: new[] { a, a, b, c }));
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        Assert.IsTrue(offers.Exists(x => x.source == source && x.targets?.Length == 4));
        Assert.IsTrue(s.TryActivate(0, source, 0, targets: new[] { a, b, c, d }));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(Z.Monster, s.Zone(source));
        foreach (int slot in new[] { a, b, c, d }) Assert.AreEqual(Z.Banished, s.Zone(slot));
    }
}
