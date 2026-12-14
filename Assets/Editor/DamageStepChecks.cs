using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class DamageStepChecks
{
    private const int Raye = 26077387, Hayate = 8491308, Azalea = 98462037, Kagari = 63288573,
        Baronne = 84815190, Ash = 14558128, Ogre = 59438930, Droplet = 24299458,
        Engage = 63166095, Patron = 12375297, Terminus = 25661743;

    public static void Run(CardsDB db)
    {
        CheckBattleTriggers(db);
        CheckInterruption(db);
        CheckTerminus(db);
        CheckCombatModifiers(db);
        CheckHiddenDefender(db);
        CheckMandatoryEffects(db);
        CheckDirectAttack(db);
    }

    private static void Advance(DuelState game, DamageStep next)
    {
        Assert.IsTrue(game.AdvanceDamageStep(), "Cannot advance to " + next);
        Assert.AreEqual(next, game.CurrentDamageStep);
    }

    private static void CheckBattleTriggers(CardsDB db)
    {
        var game = new DuelState(db);
        int attacker = game.Add(Hayate, 0, CardZone.Monster);
        int raye = game.Add(Raye, 0, CardZone.Graveyard);
        int send = game.Add(Engage, 0, CardZone.Deck);
        int defender = game.Add(Baronne, 1, CardZone.Monster);
        int ash = game.Add(Ash, 1, CardZone.Hand);
        game.BeginPhase(Phase.Battle);
        Assert.IsFalse(game.AdvanceDamageStep());
        Assert.IsTrue(game.DeclareAttack(attacker, defender));
        Assert.AreEqual(DamageStep.None, game.CurrentDamageStep);
        Advance(game, DamageStep.Start);
        Advance(game, DamageStep.BeforeCalculation);
        Advance(game, DamageStep.Calculation);
        Assert.AreEqual(8000, game.Life(0));
        Assert.IsFalse(game.TryActivate(0, attacker, 0));
        Advance(game, DamageStep.AfterCalculation);
        Assert.AreEqual(6500, game.Life(0));
        Assert.AreEqual(CardZone.Monster, game.Zone(attacker));
        Assert.IsFalse(game.TryActivate(0, raye, 1));
        Assert.IsTrue(game.TryActivate(0, attacker, 0), "Hayate battled even though it lost");
        Assert.IsFalse(game.TryActivate(1, ash, 0, ash), "An effect negate cannot respond here");
        Assert.AreEqual(CardZone.Hand, game.Zone(ash));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.PendingChoice);
        Assert.IsFalse(game.AdvanceDamageStep());
        var branch = game.Fork();
        Assert.IsTrue(branch.ResolveTop(send));
        Assert.AreEqual(CardZone.Graveyard, branch.Zone(send));
        Advance(branch, DamageStep.End);
        Assert.AreEqual(CardZone.Graveyard, branch.Zone(attacker));
        Assert.IsTrue(branch.TryActivate(0, raye, 1), "Raye triggers on the destruction at the end");
        Assert.IsTrue(branch.ResolveTop());
        Assert.AreEqual(CardZone.Monster, branch.Zone(raye));
        Advance(branch, DamageStep.None);
        Assert.AreEqual(6500, branch.Life(0), "Resuming the chain must not charge damage twice");
        Assert.IsFalse(branch.AdvanceDamageStep());
        Assert.AreEqual(DamageStep.AfterCalculation, game.CurrentDamageStep);
        Assert.IsTrue(game.PendingChoice);
        Assert.AreEqual(CardZone.Deck, game.Zone(send));
        Assert.AreEqual(CardZone.Monster, game.Zone(attacker));
    }

    private static void CheckInterruption(CardsDB db)
    {
        var game = new DuelState(db);
        int azalea = game.Add(Azalea, 0, CardZone.Monster);
        int spell = game.Add(Engage, 0, CardZone.Graveyard);
        int defender = game.Add(Baronne, 1, CardZone.Monster);
        int ogre = game.Add(Ogre, 1, CardZone.Hand);
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.DeclareAttack(azalea, defender));
        Assert.IsFalse(game.TryActivate(0, azalea, 1, spell));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(spell));
        Advance(game, DamageStep.Start);
        var passed = game.Fork();
        Advance(passed, DamageStep.BeforeCalculation);
        Assert.IsFalse(passed.TryActivate(0, azalea, 1, spell));
        Assert.IsTrue(game.TryActivate(0, azalea, 1, spell));
        Assert.IsFalse(game.AdvanceDamageStep(), "An unresolved chain blocks advancement");
        Assert.IsFalse(game.TryActivate(1, ogre, 0, ogre));
        var negated = game.Fork();
        Assert.IsTrue(negated.TryActivate(1, defender, 1), "Baronne negates the activation");
        Assert.IsTrue(negated.ResolveTop());
        Assert.IsTrue(negated.TopActivationNegated);
        Assert.IsTrue(negated.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, negated.Zone(azalea));
        Assert.AreEqual(CardZone.Monster, negated.Zone(defender));
        Advance(negated, DamageStep.None);
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, game.Zone(defender));
        Assert.AreEqual(CardZone.Banished, game.Zone(spell));
        Advance(game, DamageStep.None);
        Assert.AreEqual(8000, game.Life(1));
        Assert.IsFalse(game.DeclareAttack(azalea), "The interrupted attack still spent its declaration");
    }

    private static void CheckTerminus(CardsDB db)
    {
        var game = new DuelState(db);
        int attacker = game.Add(Raye, 0, CardZone.Monster);
        int defender = game.Add(Patron, 1, CardZone.Monster);
        int spell = game.Add(Terminus, 1, CardZone.Graveyard);
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.DeclareAttack(attacker, defender));
        Assert.IsFalse(game.TryActivate(1, spell, 1));
        Advance(game, DamageStep.Start);
        Assert.IsTrue(game.TryActivate(1, spell, 1));
        Assert.AreEqual(CardZone.Banished, game.Zone(spell));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Banished, game.Zone(attacker));
        Assert.AreEqual(0, game.VisibleId(1, attacker));
        Advance(game, DamageStep.None);
        Assert.AreEqual(8000, game.Life(1));
    }

    private static void CheckCombatModifiers(CardsDB db)
    {
        var game = new DuelState(db);
        int attacker = game.Add(Raye, 0, CardZone.Monster);
        game.Add(Kagari, 0, CardZone.ExtraDeck);
        int spell = game.Add(Droplet, 0, CardZone.Hand);
        int cost = game.Add(Engage, 0, CardZone.Hand);
        int defender = game.Add(Hayate, 1, CardZone.Monster);
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.DeclareAttack(attacker, defender));
        Assert.IsTrue(game.Fork().TryActivate(0, attacker, 0, attacker));
        Advance(game, DamageStep.Start);
        var offers = new List<Activation>();
        game.CollectActivations(0, offers);
        Assert.IsFalse(offers.Any(x => x.source == attacker));
        Assert.IsTrue(offers.Any(x => x.source == spell && x.cost == cost));
        Assert.IsFalse(game.TryActivate(0, attacker, 0, attacker));
        Advance(game, DamageStep.BeforeCalculation);
        var late = game.Fork();
        Advance(late, DamageStep.Calculation);
        Assert.IsFalse(late.TryActivate(0, spell, 0, cost));
        Assert.AreEqual(CardZone.Hand, late.Zone(cost));
        Advance(late, DamageStep.AfterCalculation);
        Assert.AreEqual(CardZone.Monster, late.Zone(attacker));
        Assert.AreEqual(CardZone.Monster, late.Zone(defender));
        Advance(late, DamageStep.End);
        Assert.AreEqual(CardZone.Graveyard, late.Zone(attacker));
        Assert.AreEqual(CardZone.Graveyard, late.Zone(defender));
        Assert.IsTrue(game.TryActivate(0, spell, 0, cost));
        Assert.IsTrue(game.ResolveTop(defender));
        Assert.AreEqual(750, game.VisibleAttack(0, defender));
        Advance(game, DamageStep.Calculation);
        Advance(game, DamageStep.AfterCalculation);
        Assert.AreEqual(7250, game.Life(1));
        Advance(game, DamageStep.End);
        Assert.AreEqual(CardZone.Monster, game.Zone(attacker));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(defender));
    }

    private static void CheckHiddenDefender(CardsDB db)
    {
        var game = new DuelState(db);
        int attacker = game.Add(Raye, 0, CardZone.Monster);
        int defender = game.Add(Ash, 1, CardZone.Monster, false);
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.DeclareAttack(attacker, defender));
        Advance(game, DamageStep.Start);
        Assert.AreEqual(0, game.VisibleId(0, defender));
        Advance(game, DamageStep.BeforeCalculation);
        Assert.AreEqual(Ash, game.VisibleId(0, defender));
        Advance(game, DamageStep.Calculation);
        Advance(game, DamageStep.AfterCalculation);
        Assert.AreEqual(7700, game.Life(0));
        Advance(game, DamageStep.End);
        Assert.AreEqual(CardZone.Monster, game.Zone(attacker));
        Assert.AreEqual(CardZone.Monster, game.Zone(defender));
    }

    private static void CheckMandatoryEffects(CardsDB db)
    {
        var game = new DuelState(db);
        int wing = game.Add(50954680, 0, CardZone.Monster);
        int defender = game.Add(Baronne, 1, CardZone.Monster);
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.DeclareAttack(wing, defender));
        Advance(game, DamageStep.Start);
        Advance(game, DamageStep.BeforeCalculation);
        Assert.IsFalse(game.TryActivate(0, wing, 1));
        Advance(game, DamageStep.Calculation);
        Assert.IsFalse(game.AdvanceDamageStep(), "Mandatory ATK gain cannot be passed");
        Assert.IsTrue(game.TryActivate(0, wing, 1));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(6000, game.VisibleAttack(0, wing));
        Advance(game, DamageStep.AfterCalculation);
        Assert.AreEqual(5000, game.Life(1));
        Assert.AreEqual(3000, game.VisibleAttack(0, wing));
        Advance(game, DamageStep.End);
        Assert.AreEqual(CardZone.Graveyard, game.Zone(defender));

        game = new DuelState(db);
        int berserker = game.Add(5041348, 0, CardZone.Monster);
        defender = game.Add(Raye, 1, CardZone.Monster);
        int remaining = game.Add(Patron, 1, CardZone.Monster);
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.DeclareAttack(berserker, defender));
        Advance(game, DamageStep.Start);
        Advance(game, DamageStep.BeforeCalculation);
        Advance(game, DamageStep.Calculation);
        Advance(game, DamageStep.AfterCalculation);
        Assert.IsFalse(game.TryActivate(0, berserker, 1));
        Advance(game, DamageStep.End);
        Assert.IsTrue(game.TryActivate(0, berserker, 1));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(4500, game.VisibleAttack(0, berserker));
        Assert.IsFalse(game.DeclareAttack(berserker, remaining));
        Advance(game, DamageStep.None);
        Assert.IsTrue(game.DeclareAttack(berserker, remaining));
    }

    private static void CheckDirectAttack(CardsDB db)
    {
        var game = new DuelState(db, 8000, 1500);
        int azalea = game.Add(Azalea, 0, CardZone.Monster);
        int spell = game.Add(Engage, 0, CardZone.Graveyard);
        game.BeginPhase(Phase.Battle);
        Assert.IsTrue(game.DeclareAttack(azalea));
        Advance(game, DamageStep.Start);
        Assert.IsFalse(game.TryActivate(0, azalea, 1, spell));
        Advance(game, DamageStep.BeforeCalculation);
        Advance(game, DamageStep.Calculation);
        Advance(game, DamageStep.None);
        Assert.IsTrue(game.Finished);
        Assert.AreEqual(0, game.Life(1));
        Assert.IsFalse(game.AdvanceDamageStep());
    }
}
