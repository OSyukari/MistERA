using System.IO;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class ElfnoteChecks
{
    private const int Patron = 12375297, Lucina = 13597785, Tinia = 59581480, Fortuna = 85976588,
        Regina = 56651978, Strelitzia = 42302563, Welcome = 64491754, Rhapsodia = 24092792,
        Medius = 97556336;

    public static void Run()
    {
        var db = DuelCatalog.Current
            .FromJson("{\"main\":[],\"extra\":[]}");
        var s = new DuelState(db);
        int lucina = s.Add(Lucina, 0, CardZone.Hand);
        int tinia = s.Add(Tinia, 0, CardZone.Deck);
        int patron = s.Add(Patron, 0, CardZone.Hand);
        int synchro = s.Add(Strelitzia, 0, CardZone.ExtraDeck);
        int welcome = s.Add(Welcome, 0, CardZone.Deck);
        Assert.IsTrue(s.TryActivate(0, lucina, 0));
        Assert.AreEqual(2, s.MonsterPosition(lucina));
        Assert.IsTrue(s.TryActivate(0, lucina, 1) && s.ResolveTop(tinia));
        Assert.IsFalse(s.TryActivate(0, tinia, 0), "Center occupied");
        Assert.IsTrue(s.TryNormalSummon(0, patron));
        Assert.IsTrue(s.TrySummon(0, synchro, new[] { patron, lucina }, 2));
        Assert.AreEqual(3000, s.VisibleAttack(0, synchro));
        Assert.IsTrue(s.TryActivate(0, patron, 1) && s.ResolveTop(welcome));
        Assert.IsTrue(s.TryActivate(0, synchro, 0));
        Assert.IsFalse(s.ResolveTop(tinia));
        var fork = s.Fork();
        Assert.IsTrue(s.ResolveTop(accept: true) && fork.ResolveTop(accept: false));
        Assert.AreEqual(3, s.Level(tinia));
        Assert.AreEqual(6, fork.Level(tinia));
        int secret = s.Add(Medius, 1, CardZone.Hand);
        s.BeginPhase(Phase.Main, true);
        Assert.AreEqual(6, s.Level(tinia));
        Assert.IsTrue(s.TryActivate(0, tinia, 2) && !s.ResolveTop() && s.ResolveTop(accept: true));
        Assert.AreEqual(2, s.MonsterPosition(tinia));
        Assert.AreEqual(0, s.VisibleAttack(0, synchro));
        Assert.AreEqual(CardZone.Banished, s.Zone(secret));
        s.BeginPhase(Phase.End);
        Assert.AreEqual(CardZone.Hand, s.Zone(secret));

        s = new DuelState(db);
        int regina = s.Add(Regina, 0, CardZone.Hand);
        int fortuna = s.Add(Fortuna, 0, CardZone.Hand);
        int trap = s.Add(Rhapsodia, 0, CardZone.Deck);
        patron = s.Add(Patron, 0, CardZone.Deck);
        synchro = s.Add(Strelitzia, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TryActivate(0, fortuna, 0) && s.TryActivate(0, fortuna, 1) && s.ResolveTop(trap));
        Assert.IsFalse(s.TryActivate(0, regina, 0, regina));
        Assert.IsTrue(s.TryActivate(0, regina, 0, fortuna) && s.ResolveTop(position: 2));
        Assert.IsTrue(s.TryActivate(0, regina, 1) && s.ResolveTop(patron));
        Assert.IsTrue(s.TrySummon(0, synchro, new[] { patron, regina }));
        Assert.IsTrue(s.TryActivate(0, regina, 2) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, trap, 1, regina, fortuna) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(fortuna));

        s = new DuelState(db);
        int medius = s.Add(Medius, 0, CardZone.Hand);
        patron = s.Add(Patron, 0, CardZone.Deck);
        Assert.IsTrue(s.TryNormalSummon(0, medius) && s.TryActivate(0, medius, 0));
        Assert.IsFalse(s.ResolveTop(patron));
        fork = s.Fork();
        Assert.IsTrue(s.ResolveTop(accept: true) && fork.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Monster, s.Zone(patron));
        Assert.AreEqual(CardZone.Hand, fork.Zone(patron));

        s = new DuelState(db);
        welcome = s.Add(Welcome, 0, CardZone.Hand);
        patron = s.Add(Patron, 0, CardZone.Hand);
        lucina = s.Add(Lucina, 0, CardZone.Deck);
        Assert.IsTrue(s.TryActivate(0, welcome, 0) && s.ResolveTop());
        Assert.IsFalse(s.TryActivate(0, welcome, 1, patron), "Both FIRE");
        Assert.AreEqual(CardZone.Hand, s.Zone(patron));
        tinia = s.Add(Tinia, 0, CardZone.Deck);
        Assert.IsTrue(s.TryActivate(0, welcome, 1, patron) && s.ResolveTop(tinia));
        Assert.AreEqual(CardZone.Monster, s.Zone(tinia));
        Assert.IsFalse(s.TryActivate(0, patron, 1), "Not Synchro material");

        CheckPatrons(db);
        CheckLinks(db);
    }

    private static void CheckPatrons(CardsDB db)
    {
        const int vidoliumId = 70488851, terminusId = 25661743;
        var s = new DuelState(db);
        int vidolium = s.Add(vidoliumId, 0, CardZone.Hand);
        int fusion = s.Add(66532962, 0, CardZone.Graveyard);
        int synchro = s.Add(Strelitzia, 0, CardZone.Graveyard);
        int xyz = s.Add(79559912, 0, CardZone.Graveyard);
        int spell = s.Add(terminusId, 0, CardZone.Deck);
        int other = s.Add(Tinia, 1, CardZone.Graveyard);
        Assert.IsTrue(s.TryActivate(0, vidolium, 0) && s.ResolveTop());
        Assert.IsFalse(s.PlaceColumn(vidolium, 2));
        Assert.IsTrue(s.TryActivate(0, vidolium, 2) && s.ResolveTop());
        Assert.AreEqual(CardZone.ExtraDeck, s.Zone(vidolium));
        Assert.AreEqual(vidoliumId, s.VisibleId(1, vidolium));
        Assert.IsTrue(s.TryActivate(0, vidolium, 3) && s.ResolveTop(spell));
        Assert.IsFalse(s.TrySummon(0, vidolium, new[] { fusion, synchro, synchro }));
        Assert.IsTrue(s.TrySummon(0, vidolium, new[] { fusion, synchro, xyz }));
        Assert.AreEqual(10000, s.VisibleAttack(1, vidolium));
        Assert.IsTrue(s.TryActivate(0, vidolium, 4) && s.ResolveTop());
        Assert.AreEqual(CardZone.Banished, s.Zone(other));
        Assert.AreEqual(0, s.VisibleId(0, other));

        s = new DuelState(db);
        spell = s.Add(terminusId, 0, CardZone.Hand);
        int patron = s.Add(Patron, 0, CardZone.Deck);
        int medius = s.Add(Medius, 0, CardZone.Deck);
        int attacker = s.Add(Patron, 0, CardZone.Monster);
        int ally = s.Add(Tinia, 0, CardZone.Monster);
        int opponent = s.Add(Fortuna, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, spell, 0) && !s.ResolveTop(patron) && s.ResolveTop(medius));
        Assert.AreEqual(CardZone.Hand, s.Zone(medius));
        s.BeginPhase(Phase.Battle);
        Assert.IsFalse(s.DeclareAttack(ally, opponent));
        Assert.IsTrue(s.DeclareAttack(attacker, opponent));
        Assert.IsFalse(s.TryActivate(0, spell, 1));
        Assert.IsTrue(s.AdvanceDamageStep());
        Assert.IsTrue(s.TryActivate(0, spell, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.Banished, s.Zone(opponent));
        Assert.AreEqual(0, s.VisibleId(0, opponent));
    }

    private static void CheckLinks(CardsDB db)
    {
        var s = new DuelState(db);
        int a = s.Add(Lucina, 0, CardZone.Monster);
        int b = s.Add(Tinia, 0, CardZone.Monster);
        int c = s.Add(Medius, 0, CardZone.Monster);
        int puzzle = s.Add(84271823, 0, CardZone.ExtraDeck);
        int chorozo = s.Add(66532962, 0, CardZone.ExtraDeck);
        int foe = s.Add(Fortuna, 1, CardZone.Monster);
        Assert.IsFalse(s.TrySummon(0, puzzle, new[] { a, b }));
        Assert.IsTrue(s.TrySummon(0, puzzle, new[] { a, c }, 5));
        var level = s.Fork();
        int regina = level.Add(Regina, 0, CardZone.Hand);
        Assert.IsTrue(level.TryActivate(0, regina, 0, b) && level.ResolveTop(position: 1));
        Assert.IsFalse(level.TryActivate(0, puzzle, 5), "Cannot declare the current Level");
        Assert.IsTrue(level.TryActivate(0, puzzle, 2) && level.ResolveTop());
        Assert.AreEqual(3, level.Level(regina));
        level.BeginPhase(Phase.Main, true);
        Assert.AreEqual(6, level.Level(regina));
        Assert.IsTrue(s.TryActivate(0, puzzle, 8, target: b, secondTarget: foe));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(foe));
        int caster = s.Add(Lucina, 0, CardZone.Hand);
        Assert.IsFalse(s.TrySummon(0, chorozo, new[] { puzzle, caster }));
        Assert.IsTrue(s.TryActivate(0, caster, 0));
        Assert.IsTrue(s.TrySummon(0, chorozo, new[] { puzzle, caster }));
        foe = s.Add(Fortuna, 1, CardZone.Monster);
        s.BeginPhase(Phase.Battle, true);
        Assert.IsTrue(s.DeclareAttack(foe, chorozo));
        Assert.IsTrue(s.TryActivate(0, chorozo, 0, target: foe) && !s.ResolveTop() && s.ResolveTop(accept: true));
        Assert.AreEqual(3200, s.VisibleAttack(0, chorozo));
        Assert.AreEqual(CardZone.Hand, s.Zone(foe));

        s = new DuelState(db);
        a = s.Add(Medius, 0, CardZone.Monster);
        b = s.Add(Tinia, 0, CardZone.Monster);
        c = s.Add(Fortuna, 0, CardZone.Monster);
        int stag = s.Add(72336818, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TrySummon(0, stag, new[] { a, c }, 5));
        Assert.IsTrue(s.Pierces(b));
        Assert.IsTrue(s.Pierces(stag));

        s = new DuelState(db);
        int pure = s.Add(Medius, 0, CardZone.Graveyard);
        int hand = s.Add(Tinia, 0, CardZone.Hand);
        for (int i = 0; i < 5; i++) s.Add(Lucina, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, pure, 1));
        Assert.IsFalse(s.ResolveTop(hand));
        Assert.AreEqual(CardZone.Hand, s.Zone(hand));
        Assert.IsTrue(s.ResolveTop(2));
        Assert.AreEqual(CardZone.Monster, s.Zone(pure));
    }
}
