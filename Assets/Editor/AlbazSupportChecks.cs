using System.Collections.Generic;
using MistEra.Duels;
using Newtonsoft.Json;
using System.Reflection;
using NUnit.Framework;
using Z = MistEra.Duels.CardZone;

public static class AlbazSupportChecks
{
    public static void Run(CardsDB db)
    {
        const int albaz = 68468459, white = 73819701, lenatus = 3410461, brigrand = 34848821,
            sprind = 1906812, system = 93053159, champions = 74405783, golden = 82489470;

        Assert.AreEqual(albaz, db.GetDefinition(white).alias);
        Assert.IsTrue(db.GetDefinition(champions).recipe.Matches(new[] { db.GetDefinition(golden), db.GetDefinition(albaz) }));
        Assert.IsFalse(db.GetDefinition(champions).recipe.Matches(new[] { db.GetDefinition(white), db.GetDefinition(albaz) }));
        Assert.IsFalse(db.GetDefinition(brigrand).recipe.Matches(new[] { db.GetDefinition(albaz), db.GetDefinition(lenatus) }));
        Assert.IsTrue(db.GetDefinition(brigrand).recipe.Matches(new[] { db.GetDefinition(white), db.GetDefinition(sprind) }));

        var duel = new DuelState(db);
        int dragon = duel.Add(albaz, 0, Z.Monster);
        int hidden = duel.Add(white, 1, Z.Monster, false);
        int visible = duel.Add(white, 1, Z.Monster);
        int contact = duel.Add(lenatus, 0, Z.ExtraDeck);
        Assert.IsFalse(duel.TrySummon(0, contact, new[] { dragon, hidden }));
        Assert.IsTrue(duel.TrySummon(0, contact, new[] { dragon, visible }));
        Assert.AreEqual(Z.Graveyard, duel.Zone(visible));
        Assert.AreEqual(Z.Monster, duel.Zone(hidden));

        duel = new DuelState(db);
        int w = duel.Add(white, 0, Z.Hand);
        int extra = duel.Add(sprind, 0, Z.ExtraDeck);
        int unrelated = duel.Add(84815190, 0, Z.ExtraDeck);
        int ecclesia = duel.Add(60303688, 0, Z.Deck);
        Assert.IsFalse(duel.TryActivate(0, w, 0, unrelated));
        Assert.IsTrue(duel.TryActivate(0, w, 0, extra));
        Assert.AreEqual(Z.Graveyard, duel.Zone(extra));
        Assert.IsTrue(duel.ResolveTop());
        Assert.IsTrue(duel.TryActivate(0, w, 1) && duel.ResolveTop(ecclesia));
        Assert.AreEqual(Z.Monster, duel.Zone(ecclesia));

        duel = new DuelState(db);
        int attacker = duel.Add(system, 0, Z.Monster);
        int victim = duel.Add(albaz, 1, Z.Monster);
        int cost = duel.Add(sprind, 0, Z.ExtraDeck);
        duel.Add(champions, 1, Z.ExtraDeck);
        duel.BeginPhase(Phase.Battle);
        var choices = new List<int>();
        duel.CollectAttackCosts(attacker, choices);
        CollectionAssert.AreEqual(new[] { cost }, choices);
        Assert.IsFalse(duel.DeclareAttack(attacker, victim));
        Assert.AreEqual(Z.ExtraDeck, duel.Zone(cost));
        Assert.IsTrue(duel.DeclareAttack(attacker, victim, cost));
        Assert.AreEqual(Z.Graveyard, duel.Zone(cost));

        duel = new DuelState(db);
        int mover = duel.Add(sprind, 0, Z.Monster);
        int outside = duel.Add(white, 1, Z.Monster);
        int inside = duel.Add(albaz, 1, Z.Monster);
        Assert.IsTrue(duel.TryActivate(0, mover, 0));
        Assert.AreEqual(0, duel.MonsterPosition(mover), "Movement waits until resolution.");
        Assert.IsFalse(duel.ResolveTop());
        Assert.AreEqual(1, duel.MonsterPosition(mover));
        Assert.IsTrue(duel.MaySkip);
        Assert.IsTrue(duel.ResolveTop(accept: true));
        Assert.AreEqual(1, duel.MonsterPosition(mover));
        Assert.AreEqual(Z.Graveyard, duel.Zone(inside));
        Assert.AreEqual(Z.Monster, duel.Zone(outside));
        Assert.IsFalse(duel.TryActivate(0, mover, 0));

        duel = new DuelState(db);
        int bird = duel.Add(51409648, 0, Z.Graveyard);
        int fallen = duel.Add(albaz, 0, Z.Graveyard);
        duel.BeginPhase(Phase.Main, true);
        Assert.IsTrue(duel.TryActivate(0, bird, 1, target: fallen));
        Assert.AreEqual(Z.Graveyard, duel.Zone(bird), "Banishment happens at resolution.");
        Assert.IsFalse(duel.ResolveTop(bird), "Rindbrumm was never properly summoned.");
        Assert.IsTrue(duel.ResolveTop(fallen));
        Assert.AreEqual(Z.Banished, duel.Zone(bird));
        Assert.AreEqual(Z.Monster, duel.Zone(fallen));

        duel = new DuelState(db);
        fallen = duel.Add(albaz, 0, Z.Hand);
        int discard = duel.Add(white, 0, Z.Hand);
        int baronne = duel.Add(84815190, 1, Z.Monster);
        int titan = duel.Add(41373230, 0, Z.ExtraDeck);
        Assert.IsTrue(duel.TryNormalSummon(0, fallen));
        Assert.IsTrue(duel.TryActivate(0, fallen, 0, discard));
        Assert.IsTrue(duel.ResolveTop(titan, materials: new[] { fallen, baronne }));
        Assert.AreEqual(3900, duel.VisibleAttack(0, titan));

        // Albion may banish a field copy of Albaz plus six differently named
        // monsters in the GY, one of which may also be Albaz.
        duel = new DuelState(db);
        int spell = duel.Add(44362883, 0, Z.Hand);
        int first = duel.Add(albaz, 0, Z.Monster);
        int second = duel.Add(albaz, 0, Z.Deck);
        int light = duel.Add(95515789, 0, Z.Deck);
        int albion = duel.Add(87746184, 0, Z.ExtraDeck);
        int result = duel.Add(system, 0, Z.ExtraDeck);
        int sameName = duel.Add(white, 0, Z.Graveyard);
        int a = duel.Add(golden, 0, Z.Graveyard);
        int b = duel.Add(sprind, 0, Z.Graveyard);
        int c = duel.Add(champions, 0, Z.Graveyard);
        int d = duel.Add(brigrand, 0, Z.Graveyard);
        int frontier = duel.Add(56787189, 1, Z.BackRow);
        duel.Add(albaz, 1, Z.Hand);
        duel.Add(albaz, 1, Z.Deck);
        Assert.IsTrue(duel.TryActivate(0, spell, 0));
        Assert.IsTrue(duel.ResolveTop(albion, materials: new[] { second, light }));
        var response = duel.Fork();
        Assert.IsTrue(response.Fork().TryActivate(1, frontier, 2));
        Assert.IsTrue(response.TryActivate(1, frontier, 1));
        Assert.IsFalse(response.TryActivate(1, frontier, 2), "One New Frontier mode per summon.");
        Assert.IsTrue(duel.TryActivate(0, albion, 0));
        Assert.IsFalse(duel.ResolveTop(result, materials: new[] { first, second, sameName, light, a, b, c }));
        Assert.AreEqual(Z.Monster, duel.Zone(first));
        Assert.IsTrue(duel.ResolveTop(result, materials: new[] { second, light, a, b, c, d, first }));
        Assert.AreEqual(Z.Monster, duel.Zone(result));
        CheckLargeFusion(db);
        CheckShuffle(db);
    }

    private static void CheckShuffle(CardsDB db)
    {
        var duel = new DuelState(db);
        int cartesia = duel.Add(95515789, 0, Z.Monster);
        int albaz = duel.Add(68468459, 0, Z.Hand);
        int other = duel.Add(62962630, 0, Z.Hand);
        int dragon = duel.Add(76666602, 0, Z.ExtraDeck);
        int banished = duel.Add(1906812, 1, Z.Banished);
        Assert.IsTrue(duel.TryActivate(0, cartesia, 1));
        Assert.IsTrue(duel.ResolveTop(dragon, materials: new[] { albaz, cartesia, other }));
        Assert.IsTrue(duel.TryActivate(0, dragon, 0));
        Assert.IsFalse(duel.ResolveTop(albaz));
        Assert.AreEqual(Z.Graveyard, duel.Zone(albaz));
        Assert.IsTrue(duel.MaySkip);
        var one = duel.Fork();
        Assert.IsTrue(one.ResolveTop(accept: false));
        Assert.AreEqual(Z.Deck, one.Zone(albaz));
        Assert.AreEqual(Z.Banished, one.Zone(banished));
        Assert.IsFalse(duel.ResolveTop(albaz));
        Assert.IsTrue(duel.ResolveTop(banished));
        Assert.AreEqual(Z.Deck, duel.Zone(albaz));
        Assert.AreEqual(Z.ExtraDeck, duel.Zone(banished));
    }

    private static void CheckLargeFusion(CardsDB db)
    {
        var game = new DuelState(db);
        int spell = game.Add(44362883, 0, Z.Hand);
        int albaz = game.Add(68468459, 0, Z.Deck);
        int light = game.Add(95515789, 0, Z.Deck);
        int albion = game.Add(87746184, 0, Z.ExtraDeck);
        int lenatus = game.Add(3410461, 0, Z.ExtraDeck);
        var partners = new List<int>();
        for (int i = 0; i < 24; i++) partners.Add(game.Add(33854624, 0, Z.Graveyard));
        Assert.IsTrue(game.TryActivate(0, spell, 0));
        Assert.IsTrue(game.ResolveTop(albion, materials: new[] { albaz, light }));
        Assert.IsTrue(game.TryActivate(0, albion, 0));
        Assert.IsFalse(game.ResolveTop());
        var offers = new List<SummonOffer>();
        game.CollectSummons(0, offers);
        Assert.AreEqual(1, offers.Count, "Do not enumerate every subset of the Graveyard.");
        Assert.AreEqual(lenatus, offers[0].slot);
        var offer = new EraDuelSave.Move(EraDuelSave.Kind.Accept, offers[0]);
        var picker = new DuelBoardSelection(new[] { offer }, 0, true);
        Assert.Greater(picker.Maximum, 12);
        Assert.IsFalse(picker.Toggle(light));
        for (int i = 15; i > 0; i--) Assert.IsTrue(picker.Toggle(partners[i]));
        Assert.IsEmpty(picker.Matches);
        Assert.IsTrue(picker.Toggle(albaz));
        Assert.AreEqual(1, picker.Matches.Count);
        Assert.IsTrue(picker.Toggle(albaz));
        Assert.IsEmpty(picker.Matches);
        Assert.IsTrue(picker.Toggle(albaz));
        var move = picker.SelectedMove(0);
        move.columns = new[] { 3 };
        Assert.AreEqual(16, move.materials.Length);
        var saved = JsonConvert.DeserializeObject<EraDuelSave.Move>(JsonConvert.SerializeObject(move));
        CollectionAssert.AreEqual(move.materials, saved.materials);
        var validate = typeof(EraDuelSave.Move).GetMethod("MatchesOffer", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsTrue((bool)validate.Invoke(saved, new object[] { offer }));
        var bad = saved;
        bad.materials = new[] { albaz, partners[1], partners[1] };
        Assert.IsFalse((bool)validate.Invoke(bad, new object[] { offer }));
        var replay = game.Fork();
        Assert.IsTrue(replay.ResolveTop(saved.slot, materials: saved.materials, position: saved.columns[0]));
        Assert.AreEqual(3, replay.MonsterPosition(lenatus));
        Assert.AreEqual(Z.Graveyard, replay.Zone(partners[0]));
        foreach (int slot in saved.materials) Assert.AreEqual(Z.Banished, replay.Zone(slot));
    }
}
