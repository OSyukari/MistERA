using System.Collections.Generic;
using MistEra.Duels;
using NUnit.Framework;

public static class BrandedSupportChecks
{
    const int Albaz = 68468459, Mirrorjade = 44146295, Aluber = 62962630, Cartesia = 95515789,
        Sword = 81767888, Token = 81767889, Bond = 62022479, Comedy = 90179822, Judgment = 93595154,
        Expulsion = 1041278, Light = 72554664, Baronne = 84815190;

    public static void Run(CardsDB db)
    {
        Tokens(db);
        Split(db);
        Recover(db);
        Negate(db);
        AttackThreshold(db);
        ReturnAndRevive(db);
        SearchOptions(db);
        ContinuousCards(db);
        DespiaMaterials(db);
        DespiaBattle(db);
        BanishedMaterials(db);
    }

    static void BanishedMaterials(CardsDB db)
    {
        var s = new DuelState(db);
        int red = s.Add(82738008, 0, CardZone.Hand);
        int ad = s.Add(81555617, 0, CardZone.Graveyard);
        int drama = s.Add(99456344, 0, CardZone.Hand);
        int jester = s.Add(Aluber, 0, CardZone.Graveyard);
        int masque = s.Add(6855503, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TryActivate(0, red, 0, target: ad));
        var illegal = s.Fork();
        Assert.IsFalse(illegal.ResolveTop(masque, materials: new[] { ad, jester }));
        Assert.AreEqual(CardZone.Graveyard, illegal.Zone(jester));
        Assert.IsTrue(s.ResolveTop(masque, materials: new[] { ad, drama }));
        Assert.AreEqual(CardZone.Banished, s.Zone(ad));
        Assert.AreEqual(CardZone.Banished, s.Zone(drama));
        var self = s.Fork();
        Assert.IsTrue(self.TryActivate(0, drama, 1) && self.ResolveTop());
        Assert.AreEqual(CardZone.Monster, self.Zone(drama));
        Assert.IsFalse(s.TryActivate(0, ad, 1, target: ad));
        Assert.IsTrue(s.TryActivate(0, ad, 1, target: jester) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(jester));
    }

    static void DespiaMaterials(CardsDB db)
    {
        var s = new DuelState(db);
        int theater = s.Add(99543666, 0, CardZone.BackRow);
        int tragedy = s.Add(36577931, 0, CardZone.Hand);
        int drama = s.Add(99456344, 0, CardZone.Hand);
        int masque = s.Add(6855503, 0, CardZone.ExtraDeck);
        int aluber = s.Add(Aluber, 0, CardZone.Deck);
        int king = s.Add(19271881, 1, CardZone.BackRow, false);
        int ice = s.Add(Mirrorjade, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, theater, 1));
        Assert.IsTrue(s.ResolveTop(masque, materials: new[] { tragedy, drama }));
        var search = s.Fork();
        Assert.IsTrue(search.TryActivate(0, tragedy, 0) && search.ResolveTop(aluber));
        Assert.AreEqual(CardZone.Hand, search.Zone(aluber));
        Assert.IsTrue(s.TryActivate(0, drama, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(drama));
        Assert.IsFalse(s.TryActivate(0, drama, 0, target: ice), "Normal effect monsters do not trigger the negate");
        Assert.IsTrue(s.TryActivate(1, king, 0));
        Assert.AreEqual(7400, s.Life(1), "Pay when activating, even before resolution");
        Assert.IsTrue(s.ResolveTop(ice));

        s = new DuelState(db);
        int ad = s.Add(81555617, 0, CardZone.Monster);
        int other = s.Add(Albaz, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, ad, 0) && s.ResolveTop());
        Assert.AreEqual(2300, s.VisibleAttack(0, ad));
        Assert.AreEqual(2200, s.VisibleAttack(0, other));
        s.BeginPhase(Phase.Main, true);
        Assert.AreEqual(2200, s.VisibleAttack(0, other));
        s.BeginPhase(Phase.Main, true);
        Assert.AreEqual(1800, s.VisibleAttack(0, other));
    }

    static void DespiaBattle(CardsDB db)
    {
        var s = new DuelState(db);
        int pro = s.Add(18666161, 0, CardZone.Monster);
        int dragon = s.Add(Mirrorjade, 1, CardZone.Monster);
        int jester = s.Add(Aluber, 1, CardZone.Graveyard);
        s.BeginPhase(Phase.Battle);
        Assert.IsTrue(s.DeclareAttack(pro, dragon));
        for (int step = 0; step < 5; step++) Assert.IsTrue(s.AdvanceDamageStep());
        Assert.AreEqual(DamageStep.End, s.CurrentDamageStep);
        var lost = s.Fork();
        Assert.IsTrue(lost.TryActivate(1, jester, 1, target: pro) && lost.ResolveTop());
        Assert.AreEqual(CardZone.Monster, lost.Zone(jester));
        Assert.IsTrue(s.TryActivate(0, pro, 1) && s.ResolveTop());
        Assert.AreEqual(4800, s.Life(1));
        Assert.IsTrue(s.AdvanceDamageStep());
        Assert.IsFalse(s.TryActivate(0, pro, 0, target: dragon));
        s.BeginPhase(Phase.Main);
        Assert.IsFalse(s.TryActivate(0, pro, 0, target: jester));
        Assert.IsTrue(s.TryActivate(0, pro, 0, target: dragon));
        Assert.IsFalse(s.ResolveTop());
        var banish = s.Fork();
        Assert.IsTrue(banish.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Banished, banish.Zone(dragon));
        Assert.IsTrue(s.ResolveTop(accept: true));
        Assert.AreEqual(CardZone.Monster, s.Zone(dragon));
        Assert.AreEqual(0, s.Controller(dragon));
    }

    static void SearchOptions(CardsDB db)
    {
        var s = new DuelState(db);
        int opening = s.Add(36637374, 0, CardZone.Hand);
        int discard = s.Add(Albaz, 0, CardZone.Hand);
        Assert.IsFalse(s.TryActivate(0, opening, 0));
        int despia = s.Add(Aluber, 0, CardZone.Deck);
        Assert.IsTrue(s.TryActivate(0, opening, 0));
        Assert.IsFalse(s.ResolveTop(discard));
        Assert.IsFalse(s.ResolveTop(despia));
        var add = s.Fork();
        Assert.IsTrue(add.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Hand, add.Zone(despia));
        Assert.IsTrue(s.ResolveTop(accept: true));
        Assert.AreEqual(CardZone.Monster, s.Zone(despia));

        s = new DuelState(db);
        int spirits = s.Add(29948294, 0, CardZone.Hand);
        int reveal = s.Add(Albaz, 0, CardZone.Hand);
        int wrongRace = s.Add(Mirrorjade, 0, CardZone.ExtraDeck);
        int fromDeck = s.Add(Albaz, 0, CardZone.Deck);
        Assert.IsFalse(s.TryActivate(0, spirits, 0));
        int dragon = s.Add(87746184, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TryActivate(0, spirits, 0));
        Assert.IsFalse(s.ResolveTop(reveal));
        Assert.AreEqual(Albaz, s.VisibleId(1, reveal));
        Assert.IsFalse(s.ResolveTop(wrongRace));
        Assert.AreEqual(CardZone.ExtraDeck, s.Zone(wrongRace));
        Assert.IsFalse(s.ResolveTop(dragon));
        Assert.IsFalse(s.ResolveTop(reveal));
        Assert.IsTrue(s.ResolveTop(fromDeck));
        Assert.AreEqual(CardZone.Hand, s.Zone(fromDeck));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(reveal));
    }

    static void ContinuousCards(CardsDB db)
    {
        var s = new DuelState(db);
        int baronne = s.Add(Baronne, 0, CardZone.Monster);
        int bystial = s.Add(33854624, 1, CardZone.Monster);
        int befallen = s.Add(60442460, 1, CardZone.BackRow);
        int light = s.Add(Cartesia, 0, CardZone.Graveyard);
        Assert.IsTrue(s.TryActivate(0, baronne, 0, target: bystial));
        Assert.IsTrue(s.TryActivate(1, befallen, 1, target: light));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Banished, s.Zone(light));
        Assert.IsTrue(s.TopEffectNegated);
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(bystial));

        s = new DuelState(db);
        s.Add(34536828, 1, CardZone.BackRow);
        s.Add(72272462, 1, CardZone.Monster);
        int comedy = s.Add(Comedy, 0, CardZone.Graveyard);
        int tribute = s.Add(Mirrorjade, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, comedy, 1, tribute));
        Assert.IsFalse(s.ResolveTop());
        Assert.AreEqual(1, s.ChoosingPlayer);
        Assert.IsTrue(s.ResolveTop(accept: true));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(comedy));
    }

    static void Tokens(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Sword, 0, CardZone.BackRow, false);
        int one = s.Add(Bond, 0, CardZone.Graveyard);
        int two = s.Add(Judgment, 0, CardZone.Graveyard);
        int invalid = s.Add(Albaz, 0, CardZone.Graveyard);
        Assert.IsFalse(s.TryActivate(0, trap, 0, costs: new[] { one, invalid }));
        Assert.IsFalse(s.TryActivate(0, trap, 0, costs: new[] { one, one }));
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        Assert.IsTrue(offers.Exists(a => a.source == trap && a.costs?.Length == 2));
        int next = s.Count;
        Assert.IsTrue(s.TryActivate(0, trap, 0, costs: new[] { one, two }));
        Assert.AreEqual(CardZone.Banished, s.Zone(two));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(next + 2, s.Count);
        Assert.AreEqual(Token, s.VisibleId(1, next));
        Assert.AreEqual(2500, s.VisibleAttack(0, next + 1));
        Assert.IsFalse(s.TryActivate(0, trap, 1, target: invalid));
    }

    static void Split(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Expulsion, 0, CardZone.BackRow, false);
        int fusion = s.Add(Mirrorjade, 0, CardZone.Monster);
        int ally = s.Add(Cartesia, 0, CardZone.Banished);
        int foe = s.Add(Aluber, 1, CardZone.Graveyard);
        Assert.IsFalse(s.TryActivate(0, trap, 0, fusion, ally, fusion));
        Assert.IsTrue(s.TryActivate(0, trap, 0, fusion, ally, foe));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.MaySkip);
        var split = s.Fork();
        Assert.IsTrue(s.ResolveTop(accept: true));
        Assert.AreEqual(0, s.Controller(foe));
        Assert.AreEqual(CardZone.Monster, s.Zone(ally));
        Assert.IsFalse(split.ResolveTop(accept: false));
        Assert.IsTrue(split.ResolveTop(ally));
        Assert.AreEqual(1, split.Controller(foe));
        Assert.AreEqual(CardZone.Monster, split.Zone(foe));
    }

    static void Recover(CardsDB db)
    {
        var s = new DuelState(db);
        int spell = s.Add(Bond, 0, CardZone.Hand);
        int albaz = s.Add(Albaz, 0, CardZone.Hand);
        int target = s.Add(Baronne, 1, CardZone.Monster);
        int fusion = s.Add(Mirrorjade, 0, CardZone.ExtraDeck);
        int unrelated = s.Add(Judgment, 0, CardZone.Graveyard);
        var fromHand = s.Fork();
        Assert.IsTrue(fromHand.TryActivate(0, spell, 0) && fromHand.ResolveTop(albaz));
        Assert.AreEqual(CardZone.Monster, fromHand.Zone(albaz));
        Assert.IsTrue(s.TryNormalSummon(0, albaz));
        Assert.IsTrue(s.TryActivate(0, albaz, 0, spell) && s.ResolveTop(fusion, materials: new[] { albaz, target }));
        Assert.IsFalse(s.TryActivate(0, spell, 1));
        s.BeginPhase(Phase.End);
        Assert.IsFalse(s.TryActivate(0, unrelated, 1));
        Assert.IsTrue(s.TryActivate(0, spell, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.BackRow, s.Zone(spell));
        Assert.AreEqual(0, s.VisibleId(1, spell));
    }

    static void Negate(CardsDB db)
    {
        var s = new DuelState(db);
        int baronne = s.Add(Baronne, 0, CardZone.Monster);
        int aluber = s.Add(Aluber, 1, CardZone.Monster);
        int comedy = s.Add(Comedy, 1, CardZone.Hand);
        int fusion = s.Add(Mirrorjade, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, baronne, 0, target: aluber));
        Assert.IsTrue(s.TryActivate(1, comedy, 0, comedy));
        Assert.IsTrue(s.ResolveTop());
        Assert.IsTrue(s.TopEffectNegated);
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(aluber));
        Assert.IsFalse(s.TryActivate(1, comedy, 1, fusion));
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TryActivate(1, comedy, 1, fusion) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(comedy));
    }

    static void AttackThreshold(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Judgment, 0, CardZone.BackRow, false);
        int fusion = s.Add(Mirrorjade, 0, CardZone.Monster);
        int lower = s.Add(Albaz, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, trap, 0, target: fusion));
        int equal = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, trap, 0, target: fusion) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(equal));
        Assert.AreEqual(CardZone.Monster, s.Zone(lower));
    }

    static void ReturnAndRevive(CardsDB db)
    {
        var s = new DuelState(db);
        int spell = s.Add(Light, 0, CardZone.Hand);
        int fusion = s.Add(Mirrorjade, 1, CardZone.Graveyard);
        int mine = s.Add(Albaz, 0, CardZone.Graveyard);
        int theirs = s.Add(Aluber, 1, CardZone.Graveyard);
        Assert.IsTrue(s.TryActivate(0, spell, 0, target: fusion));
        Assert.IsFalse(s.ResolveTop(mine));
        Assert.AreEqual(CardZone.ExtraDeck, s.Zone(fusion));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(mine));
        Assert.IsTrue(s.ResolveTop(theirs));
        Assert.AreEqual(CardZone.Monster, s.Zone(mine));
        Assert.AreEqual(CardZone.Monster, s.Zone(theirs));
    }
}
