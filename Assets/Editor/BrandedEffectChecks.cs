using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class BrandedEffectChecks
{
    private const int Albaz = 68468459, Mirrorjade = 44146295, Sanctifire = 38811586,
        Albion = 87746184, Baronne = 84815190, Cartesia = 95515789, Magnamhut = 33854624,
        Opening = 36637374, Retribution = 17751597, Lost = 18973184, Quaeritis = 72272462;

    public static void Run(CardsDB db)
    {
        CheckAlbazAndMirrorjade(db);
        CheckOpening(db);
        CheckLost(db);
        CheckSanctifire(db);
        CheckTribute(db);
        CheckQuaeritis(db);
        CheckMagnamhut(db);
        CheckOrigins(db);
        CheckRetribution(db);
    }

    private static void CheckAlbazAndMirrorjade(CardsDB db)
    {
        var s = new DuelState(db);
        int albaz = s.Add(Albaz, 0, CardZone.Hand);
        int discard = s.Add(Cartesia, 0, CardZone.Hand);
        int own = s.Add(Baronne, 0, CardZone.Monster);
        int ice = s.Add(Mirrorjade, 0, CardZone.ExtraDeck);
        int hidden = s.Add(Baronne, 1, CardZone.Monster, false);
        Assert.IsTrue(s.TryNormalSummon(0, albaz));
        Assert.IsFalse(s.TryActivate(0, albaz, 0, discard));
        Assert.AreEqual(CardZone.Hand, s.Zone(discard));
        var alternate = s.Fork();
        int aluber = alternate.Add(62962630, 1, CardZone.Monster);
        alternate.Add(41373230, 0, CardZone.ExtraDeck);
        Assert.IsFalse(alternate.TryActivate(0, albaz, 0, discard), "Titaniklad needs at least 2500 ATK");
        int despia = alternate.Add(Quaeritis, 0, CardZone.ExtraDeck);
        Assert.IsTrue(alternate.TryActivate(0, albaz, 0, discard));
        Assert.IsTrue(alternate.ResolveTop(despia, materials: new[] { albaz, aluber }));
        int foe = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, albaz, 0, discard));
        Assert.IsFalse(s.ResolveTop());
        var groups = new List<SummonOffer>();
        s.CollectSummons(0, groups);
        CollectionAssert.AreEquivalent(new[] { albaz, foe }, groups.Single(g => g.slot == ice).materials);
        Assert.IsFalse(s.ResolveTop(ice, materials: new[] { albaz, own }));
        Assert.IsFalse(s.ResolveTop(ice, materials: new[] { albaz, hidden }));
        Assert.IsTrue(s.ResolveTop(ice, materials: new[] { albaz, foe }));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(foe));

        int first = s.Add(Albion, 0, CardZone.ExtraDeck);
        int second = s.Add(Albion, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TryActivate(0, ice, 0, first) && s.ResolveTop(hidden));
        s.BeginPhase(Phase.Main, true);
        Assert.IsFalse(s.TryActivate(0, ice, 0, second), "Mirrorjade must skip the following turn");
        var later = s.Fork();
        later.BeginPhase(Phase.Main, true);
        Assert.IsTrue(later.TryActivate(0, ice, 0, second));

        int attacker = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(1, attacker, 0, target: ice) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, ice, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(attacker));
        int newcomer = s.Add(Albaz, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, ice, 2));
        s.BeginPhase(Phase.End);
        var protectedField = s.Fork();
        int fusion = protectedField.Add(Albion, 1, CardZone.Monster);
        int another = protectedField.Add(Quaeritis, 1, CardZone.Monster);
        int opening = protectedField.Add(Opening, 1, CardZone.Graveyard);
        Assert.IsTrue(protectedField.TryActivate(0, ice, 2));
        Assert.IsFalse(protectedField.ResolveTop());
        Assert.AreEqual(1, protectedField.ChoosingPlayer);
        Assert.IsTrue(protectedField.ResolveTop(opening));
        Assert.AreEqual(CardZone.Banished, protectedField.Zone(opening));
        Assert.AreEqual(CardZone.Monster, protectedField.Zone(fusion));
        Assert.AreEqual(CardZone.Monster, protectedField.Zone(another));
        Assert.AreEqual(CardZone.Graveyard, protectedField.Zone(newcomer));
        Assert.IsTrue(s.TryActivate(0, ice, 2) && s.ResolveTop());
        Assert.IsFalse(s.TryActivate(0, ice, 2));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(attacker));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(newcomer));
        Assert.AreEqual(CardZone.Monster, s.Zone(own));
    }

    private static void CheckOpening(CardsDB db)
    {
        var s = new DuelState(db);
        int opening = s.Add(Opening, 1, CardZone.Graveyard);
        int victim = s.Add(Albion, 1, CardZone.Monster);
        int foe = s.Add(Baronne, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, foe, 0, target: victim));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.PendingChoice);
        Assert.AreEqual(1, s.ChoosingPlayer);
        var decline = s.Fork();
        Assert.IsTrue(decline.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Graveyard, decline.Zone(victim));
        Assert.AreEqual(CardZone.Graveyard, decline.Zone(opening));
        Assert.IsTrue(s.ResolveTop(opening));
        Assert.AreEqual(CardZone.Monster, s.Zone(victim));
        Assert.AreEqual(CardZone.Banished, s.Zone(opening));
    }

    private static void CheckLost(CardsDB db)
    {
        var s = new DuelState(db);
        int lost = s.Add(Lost, 0, CardZone.Hand);
        int spell = s.Add(44362883, 0, CardZone.Hand);
        int albaz = s.Add(Albaz, 0, CardZone.Deck);
        int cartesia = s.Add(Cartesia, 0, CardZone.Deck);
        int extra = s.Add(Albion, 0, CardZone.ExtraDeck);
        int find = s.Add(Albaz, 0, CardZone.Deck);
        int baronne = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, lost, 1) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, spell, 0));
        Assert.IsFalse(s.TryActivate(1, baronne, 1));
        Assert.IsTrue(s.ResolveTop(extra, materials: new[] { albaz, cartesia }));
        Assert.IsTrue(s.TryActivate(0, lost, 0));
        Assert.IsFalse(s.TryActivate(1, baronne, 1));
        Assert.IsTrue(s.ResolveTop(find));
        Assert.AreEqual(CardZone.Hand, s.Zone(find));
        int monster = s.Add(Quaeritis, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, monster, 1));
        Assert.IsTrue(s.TryActivate(1, baronne, 1), "Protection ends with the summon window");
    }

    private static void CheckSanctifire(CardsDB db)
    {
        var s = new DuelState(db);
        int dragon = s.Add(Sanctifire, 0, CardZone.Monster);
        int a = s.Add(Albaz, 0, CardZone.Graveyard);
        int b = s.Add(Cartesia, 1, CardZone.Graveyard);
        int bystial = s.Add(Magnamhut, 1, CardZone.Hand);
        s.BeginPhase(Phase.Main, true);
        Assert.IsFalse(s.TryActivate(0, dragon, 0, target: a));
        Assert.IsTrue(s.TryActivate(0, dragon, 0, target: a, secondTarget: b));
        var interrupted = s.Fork();
        Assert.IsTrue(interrupted.TryActivate(1, bystial, 0, target: a));
        Assert.IsTrue(interrupted.ResolveTop() && interrupted.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, interrupted.Zone(b));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop(b));
        Assert.AreEqual(CardZone.Monster, s.Zone(a));
        Assert.AreEqual(CardZone.Monster, s.Zone(b));
        Assert.AreEqual(1, s.Controller(a));
        Assert.AreEqual(0, s.Controller(b));
        Assert.AreEqual(0, s.Owner(a));
    }

    private static void CheckTribute(CardsDB db)
    {
        var s = new DuelState(db);
        int dragon = s.Add(Sanctifire, 0, CardZone.Monster);
        int ally = s.Add(Baronne, 0, CardZone.Monster);
        int center = s.Add(Albaz, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, ally, 0, target: dragon) && s.ResolveTop());
        s.Add(Albaz, 1, CardZone.Monster);
        s.Add(Albaz, 1, CardZone.Monster);
        int opposite = s.Add(Albaz, 1, CardZone.Monster);
        int first = s.Add(63288573, 0, CardZone.ExtraDeck);
        int second = s.Add(63288573, 1, CardZone.ExtraDeck);
        int raye = s.Add(26077387, 0, CardZone.Monster);
        int other = s.Add(26077387, 1, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(0, first, new[] { raye }, 5));
        Assert.IsFalse(s.TryActivate(0, dragon, 1));
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TrySummon(1, second, new[] { other }, 6));
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TryActivate(0, dragon, 1) && s.ResolveTop());
        foreach (int slot in new[] { center, opposite, first, second })
            Assert.AreEqual(CardZone.Graveyard, s.Zone(slot));
        Assert.AreEqual(CardZone.Monster, s.Zone(ally));
        Assert.AreEqual(CardZone.Monster, s.Zone(dragon));
    }

    private static void CheckQuaeritis(CardsDB db)
    {
        var s = new DuelState(db);
        int q = s.Add(Quaeritis, 0, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, q, 1));
        int foe = s.Add(Baronne, 1, CardZone.Monster);
        int ally = s.Add(Albaz, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, q, 1) && s.ResolveTop());
        Assert.AreEqual(0, s.VisibleAttack(0, foe));
        Assert.AreEqual(0, s.VisibleAttack(0, ally));
        Assert.AreEqual(2500, s.VisibleAttack(0, q));
        s.BeginPhase(Phase.Battle, true);
        Assert.AreEqual(3000, s.VisibleAttack(0, foe));
        Assert.IsFalse(s.TryActivate(0, q, 1));
    }

    private static void CheckMagnamhut(CardsDB db)
    {
        var s = new DuelState(db);
        int dragon = s.Add(Magnamhut, 0, CardZone.Hand);
        int target = s.Add(Cartesia, 1, CardZone.Graveyard);
        int find = s.Add(Albaz, 0, CardZone.Deck);
        int destroy = s.Add(Baronne, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, dragon, 0, target: target) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, dragon, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.Deck, s.Zone(find));
        Assert.IsTrue(s.TryActivate(0, destroy, 0, target: dragon) && s.ResolveTop());
        s.BeginPhase(Phase.End);
        Assert.IsTrue(s.TryActivate(0, dragon, 2));
        Assert.IsFalse(s.ResolveTop(dragon));
        Assert.IsTrue(s.ResolveTop(find));
        Assert.AreEqual(CardZone.Hand, s.Zone(find));
        Assert.IsFalse(s.TryActivate(0, dragon, 2));

        // A scheduled search belongs to its activator even after a borrowed
        // Magnamhut leaves the field for its owner's graveyard.
        s = new DuelState(db);
        int sanctifire = s.Add(Sanctifire, 0, CardZone.Monster);
        dragon = s.Add(Magnamhut, 1, CardZone.Graveyard);
        target = s.Add(Cartesia, 0, CardZone.Graveyard);
        destroy = s.Add(Baronne, 1, CardZone.Monster);
        find = s.Add(Albaz, 0, CardZone.Deck);
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TryActivate(0, sanctifire, 0, target: dragon, secondTarget: target));
        Assert.IsTrue(s.ResolveTop(dragon));
        Assert.IsTrue(s.TryActivate(0, dragon, 1) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(1, destroy, 0, target: dragon) && s.ResolveTop());
        Assert.AreEqual(1, s.Controller(dragon));
        s.BeginPhase(Phase.End);
        Assert.IsFalse(s.TryActivate(1, dragon, 2));
        Assert.IsTrue(s.TryActivate(0, dragon, 2) && s.ResolveTop(find));
        Assert.AreEqual(CardZone.Hand, s.Zone(find));
    }

    private static void CheckOrigins(CardsDB db)
    {
        foreach (var origin in new[] { CardZone.Hand, CardZone.Graveyard })
        {
            var state = new DuelState(db);
            int source = state.Add(25451383, 0, origin);
            int cost = state.Add(Albaz, 0, CardZone.Deck);
            int draw = state.Add(Cartesia, 0, CardZone.Deck);
            Assert.IsTrue(state.TryActivate(0, source, 0, cost) && state.ResolveTop());
            Assert.AreEqual(CardZone.Deck, state.Zone(source));
            Assert.AreEqual(origin == CardZone.Hand ? CardZone.Hand : CardZone.Deck, state.Zone(draw));
        }
        var s = new DuelState(db);
        int dragon = s.Add(Magnamhut, 1, CardZone.Hand);
        int target = s.Add(Albaz, 0, CardZone.Graveyard);
        int dusk = s.Add(24915933, 0, CardZone.Graveyard);
        int ecclesia = s.Add(60303688, 0, CardZone.Deck);
        int despia = s.Add(Quaeritis, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TryActivate(1, dragon, 0, target: target));
        s.Add(Cartesia, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(1, dragon, 0, target: target) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, dusk, 1));
        Assert.IsTrue(s.Fork().ResolveTop(despia));
        Assert.IsTrue(s.ResolveTop(ecclesia));
        Assert.AreEqual(CardZone.Monster, s.Zone(ecclesia));
    }

    private static void CheckRetribution(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Retribution, 1, CardZone.BackRow, false);
        int first = s.Add(Albion, 1, CardZone.Graveyard);
        s.Add(24915933, 1, CardZone.Graveyard);
        int source = s.Add(Magnamhut, 0, CardZone.Hand);
        int target = s.Add(Albaz, 0, CardZone.Graveyard);
        var missing = s.Fork();
        Assert.IsTrue(missing.TryActivate(0, source, 0, target: target));
        Assert.IsFalse(missing.TryActivate(1, trap, 0));
        int other = s.Add(Mirrorjade, 1, CardZone.Graveyard);
        int field = s.Add(Albion, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, source, 0, target: target));
        Assert.IsTrue(s.TryActivate(1, trap, 0));
        var solo = s.Fork();
        Assert.IsTrue(solo.ResolveTop(field));
        Assert.IsTrue(solo.TopActivationNegated);
        Assert.AreEqual(CardZone.ExtraDeck, solo.Zone(field));
        Assert.IsFalse(s.ResolveTop(first));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(first));
        Assert.IsFalse(s.ResolveTop(first));
        Assert.IsTrue(s.ResolveTop(other));
        Assert.AreEqual(CardZone.ExtraDeck, s.Zone(first));
        Assert.AreEqual(CardZone.ExtraDeck, s.Zone(other));
        Assert.IsTrue(s.TopActivationNegated);
        Assert.AreEqual(CardZone.Graveyard, s.Zone(source));
    }
}
