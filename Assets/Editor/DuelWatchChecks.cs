using System.Collections.Generic;
using MistEra.Duels;
using NUnit.Framework;

public static class DuelWatchChecks
{
    private const int Maxx = 23434538, Purulia = 84192580, Fuwalos = 42141493, Nibiru = 27204311;
    private const int Ki = 36326160, Lil = 73810864, Deal = 6636319, Requiem = 2463794, Lacrima = 28803166;

    public static void Run(CardsDB db)
    {
        // Local MDPro3 projected_game seed 137, P1 activates from hand, P0 summons.
        // Native hand draws for Normal Summon 43096270 vs Requiem into Lacrima from Deck.
        // Ki substitutes for the ordinary normal summon in this deck.
        Observe(db, Maxx, false, true);
        Observe(db, Purulia, true, false);
        Observe(db, Fuwalos, false, true);
        CheckLimits(db);
        CheckPassives(db);
        CheckExchange(db);
        CheckToken(db);
        CheckResponse(db);
        CheckGroupedSummon(db);
    }

    private static void Observe(CardsDB db, int handTrap, bool normalDraw, bool deckDraw)
    {
        var game = new DuelState(db);
        int effect = game.Add(handTrap, 1, CardZone.Hand);
        int draw = game.Add(Ki, 1, CardZone.Deck);
        int normal = game.Add(Ki, 0, CardZone.Hand);
        int link = game.Add(Requiem, 0, CardZone.Monster);
        int lacrima = game.Add(Lacrima, 0, CardZone.Deck);
        Assert.IsTrue(game.TryActivate(1, effect, 0, effect), handTrap.ToString());
        Assert.IsTrue(game.ResolveTop());
        var branch = game.Fork();
        Assert.IsTrue(game.TryNormalSummon(0, normal));
        Assert.AreEqual(normalDraw ? CardZone.Hand : CardZone.Deck, game.Zone(draw));
        Assert.IsTrue(branch.TryActivate(0, link, 0, link));
        Assert.IsTrue(branch.ResolveTop(lacrima));
        Assert.AreEqual(CardZone.Monster, branch.Zone(lacrima));
        Assert.AreEqual(deckDraw ? CardZone.Hand : CardZone.Deck, branch.Zone(draw));
        Assert.AreEqual(1, branch.SummonCount(0));
    }

    private static void CheckLimits(CardsDB db)
    {
        var game = new DuelState(db);
        int first = game.Add(Fuwalos, 0, CardZone.Hand);
        int second = game.Add(Purulia, 0, CardZone.Hand);
        int third = game.Add(Fuwalos, 0, CardZone.Hand);
        for (int i = 0; i < 8; i++) game.Add(Ki, 0, CardZone.Hand);
        Assert.IsTrue(game.TryActivate(0, first, 0, first));
        Assert.IsTrue(game.ResolveTop());
        Assert.IsTrue(game.TryActivate(0, second, 0, second));
        Assert.IsTrue(game.ResolveTop());
        Assert.IsFalse(game.TryActivate(0, third, 0, third));
        var copy = game.Fork();
        game.BeginPhase(Phase.End);
        copy.BeginPhase(Phase.End);
        int hand = 0;
        for (int i = 0; i < game.Count; i++)
        {
            Assert.AreEqual(game.Zone(i), copy.Zone(i));
            if (game.Zone(i) == CardZone.Hand) hand++;
        }
        Assert.AreEqual(6, hand);
    }

    private static void CheckPassives(CardsDB db)
    {
        // Native 37582948 watched 43096270's normal summon. LP messages 92,91
        // for 200 each appeared only when 6636319 was present.
        var alone = new DuelState(db);
        alone.Add(37582948, 1, CardZone.BackRow);
        int lone = alone.Add(Ki, 0, CardZone.Hand);
        Assert.IsTrue(alone.TryNormalSummon(0, lone));
        Assert.AreEqual(8000, alone.Life(0));
        Assert.AreEqual(8000, alone.Life(1));
        var game = new DuelState(db);
        int attacker = game.Add(Ki, 0, CardZone.Hand);
        game.Add(37582948, 1, CardZone.BackRow);
        game.Add(Deal, 1, CardZone.Monster);
        game.Add(Ki, 1, CardZone.Monster);
        int defender = game.Add(Lil, 1, CardZone.Monster);
        Assert.IsTrue(game.TryNormalSummon(0, attacker));
        Assert.AreEqual(7800, game.Life(0));
        Assert.AreEqual(8200, game.Life(1));
        game.BeginPhase(Phase.Battle);
        Assert.IsFalse(game.DeclareAttack(attacker));
        Assert.IsTrue(game.DeclareAttack(attacker, defender));
        Assert.AreEqual(7300, game.Life(0));
        Assert.AreEqual(8700, game.Life(1));
        Assert.IsTrue(game.ApplyBattleDamage(0, 300));
        Assert.AreEqual(7000, game.Life(0));
        Assert.IsFalse(game.DeclareAttack(attacker, defender));
    }

    private static void CheckExchange(CardsDB db)
    {
        var game = new DuelState(db);
        int source = game.Add(4731783, 0, CardZone.Monster);
        game.Add(Ki, 0, CardZone.Graveyard);
        game.Add(Ki, 0, CardZone.Graveyard);
        game.Add(Lacrima, 0, CardZone.Graveyard);
        int top = game.Add(Ki, 0, CardZone.Deck);
        int next = game.Add(Lil, 0, CardZone.Deck);
        game.BeginPhase(Phase.Standby);
        var moves = new List<Activation>();
        game.CollectActivations(0, moves);
        var offer = moves.Find(x => x.source == source);
        Assert.IsTrue(game.TryActivate(0, source, offer.abilityIndex));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.PendingChoice);
        Assert.AreEqual(CardZone.Hand, game.Zone(top));
        Assert.AreEqual(CardZone.Hand, game.Zone(next));
        Assert.IsFalse(game.ResolveTop(next));
        var copy = game.Fork();
        Assert.IsFalse(copy.ResolveTop(next));
        Assert.IsTrue(copy.ResolveTop(top));
        Assert.AreEqual(CardZone.Deck, copy.Zone(top));
        Assert.AreEqual(CardZone.Hand, game.Zone(top));
    }

    private static void CheckToken(CardsDB db)
    {
        var game = new DuelState(db);
        int meteor = game.Add(Nibiru, 1, CardZone.Hand);
        int normal = game.Add(Ki, 0, CardZone.Hand);
        int other = game.Add(Lil, 0, CardZone.Deck);
        int deal = game.Add(Deal, 0, CardZone.ExtraDeck);
        int link = game.Add(Requiem, 0, CardZone.ExtraDeck);
        int lacrima = game.Add(Lacrima, 0, CardZone.Deck);
        Assert.IsTrue(game.TryNormalSummon(0, normal));
        Assert.IsTrue(game.TryActivate(0, normal, 0));
        Assert.IsTrue(game.ResolveTop(other));
        Assert.IsTrue(game.TrySummon(0, deal, new[] { normal }));
        Assert.IsTrue(game.TrySummon(0, link, new[] { deal }));
        Assert.AreEqual(4, game.SummonCount(0));
        Assert.IsFalse(game.TryActivate(1, meteor, 0));
        Assert.IsTrue(game.TryActivate(0, link, 0, link));
        Assert.IsTrue(game.ResolveTop(lacrima));
        Assert.AreEqual(5, game.SummonCount(0));
        int token = game.Count;
        Assert.IsTrue(game.TryActivate(1, meteor, 0));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Monster, game.Zone(meteor));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(lacrima));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(other));
        Assert.AreEqual(0, game.Controller(token));
        Assert.AreEqual(2, game.SummonCount(1));
        Assert.AreEqual(db.GetDefinition(Lil).atk + db.GetDefinition(Lacrima).atk, game.VisibleAttack(0, token));
        Assert.AreEqual(db.GetDefinition(Lil).def + db.GetDefinition(Lacrima).def, game.VisibleDefense(0, token));
    }

    private static void CheckGroupedSummon(CardsDB db)
    {
        // MDPro3 93672138 summons 73810864 and 36326160 together. Two msg62,
        // one msg63, and a single msg90 for the opponent's 23434538.
        var game = new DuelState(db);
        int sunny = game.Add(93672138, 0, CardZone.Monster);
        int first = game.Add(Lil, 0, CardZone.Graveyard);
        int second = game.Add(Ki, 0, CardZone.Graveyard);
        int watcher = game.Add(Maxx, 1, CardZone.Hand);
        int draw = game.Add(Ki, 1, CardZone.Deck);
        int spare = game.Add(Ki, 1, CardZone.Deck);
        Assert.IsTrue(game.TryActivate(1, watcher, 0, watcher));
        Assert.IsTrue(game.ResolveTop());
        Assert.IsTrue(game.TryActivate(0, sunny, 0, sunny));
        Assert.IsFalse(game.ResolveTop(first));
        Assert.IsTrue(game.PendingChoice);
        Assert.AreEqual(CardZone.Deck, game.Zone(draw));
        var copy = game.Fork();
        Assert.IsTrue(copy.ResolveTop(second));
        Assert.AreEqual(CardZone.Monster, copy.Zone(first));
        Assert.AreEqual(CardZone.Monster, copy.Zone(second));
        Assert.AreEqual(2, copy.SummonCount(0));
        Assert.AreEqual(CardZone.Hand, copy.Zone(draw));
        Assert.AreEqual(CardZone.Deck, copy.Zone(spare));
        Assert.IsTrue(game.ResolveTop(accept: false));
        Assert.AreEqual(1, game.SummonCount(0));
        Assert.AreEqual(CardZone.Hand, game.Zone(draw));
    }

    private static void CheckResponse(CardsDB db)
    {
        // Native Deal activation, then 9205573 revives 73810864 with 23434538 chained.
        // One draw after CL2 and one after CL1. Alternate print 9205574 shares the script.
        var game = new DuelState(db);
        int deal = game.Add(Deal, 0, CardZone.Monster);
        int cost = game.Add(Lil, 0, CardZone.Deck);
        int draw = game.Add(Ki, 0, CardZone.Deck);
        int response = game.Add(Maxx, 1, CardZone.Hand);
        int opposingDraw = game.Add(Ki, 1, CardZone.Deck);
        int twin = game.Add(9205574, 0, CardZone.Monster);
        int grave = game.Add(Lil, 0, CardZone.Graveyard);
        Assert.IsTrue(game.TryActivate(0, deal, 0, cost));
        Assert.IsTrue(game.ResolveTop());
        var moves = new List<Activation>();
        game.CollectActivations(0, moves);
        Assert.IsTrue(moves.Exists(x => x.source == twin));
        Assert.IsTrue(game.TryActivate(0, twin, moves.Find(x => x.source == twin).abilityIndex));
        Assert.IsTrue(game.TryActivate(1, response, 0, response));
        Assert.AreEqual(CardZone.Deck, game.Zone(draw));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Hand, game.Zone(draw));
        Assert.AreEqual(CardZone.Deck, game.Zone(opposingDraw));
        Assert.IsTrue(game.ResolveTop(grave));
        Assert.AreEqual(CardZone.Monster, game.Zone(grave));
        Assert.AreEqual(CardZone.Hand, game.Zone(opposingDraw));
    }
}
