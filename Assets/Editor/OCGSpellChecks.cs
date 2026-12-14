using MistEra.Duels;
using NUnit.Framework;

public static class OCGSpellChecks
{
    private const int Upstart = 70368879, Army = 32807846, Desires = 35261759, Ash = 14558128;
    private const int Raye = 26077387;

    public static void Run(CardsDB db)
    {
        var game = new DuelState(db);
        int spell = game.Add(Upstart, 0, CardZone.BackRow, false);
        Assert.IsFalse(game.TryActivate(0, spell, 0));
        int draw = game.Add(Ash, 0, CardZone.Deck);
        int ash = game.Add(Ash, 1, CardZone.Hand);
        Assert.IsTrue(game.TryActivate(0, spell, 0));
        var negated = game.Fork();
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Hand, game.Zone(draw));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(spell));
        Assert.AreEqual(9000, game.Life(1));
        Assert.AreEqual(8000, game.Life(0));
        NegateDraw(negated, ash);
        Assert.AreEqual(8000, negated.Life(1));
        Assert.AreEqual(CardZone.Deck, negated.Zone(draw));

        game = new DuelState(db);
        spell = game.Add(Army, 0, CardZone.Hand);
        int zombie = game.Add(Ash, 0, CardZone.Deck);
        game.Add(Raye, 1, CardZone.Deck);
        Assert.IsFalse(game.TryActivate(0, spell, 0));
        int warrior = game.Add(Raye, 0, CardZone.Deck);
        Assert.IsTrue(game.TryActivate(0, spell, 0));
        Assert.IsFalse(game.ResolveTop(zombie));
        Assert.IsTrue(game.PendingChoice);
        Assert.AreEqual(0, game.ChoiceId(1, warrior));
        Assert.AreEqual(Raye, game.ChoiceId(0, warrior));
        Assert.IsTrue(game.ResolveTop(warrior));
        Assert.AreEqual(CardZone.Hand, game.Zone(warrior));
        Assert.AreEqual(Raye, game.VisibleId(1, warrior));
        Assert.AreEqual(0, game.VisibleId(1, zombie));

        game = new DuelState(db);
        spell = game.Add(Desires, 0, CardZone.Hand);
        int second = game.Add(Desires, 0, CardZone.Hand);
        ash = game.Add(Ash, 1, CardZone.Hand);
        int[] deck = new int[12];
        for (int i = 0; i < 11; i++) deck[i] = game.Add(Upstart, 0, CardZone.Deck);
        int other = game.Add(Ash, 1, CardZone.Deck);
        Assert.IsFalse(game.TryActivate(0, spell, 0));
        Assert.AreEqual(CardZone.Hand, game.Zone(spell));
        Assert.AreEqual(CardZone.Deck, game.Zone(deck[0]));
        deck[11] = game.Add(Army, 0, CardZone.Deck);
        Assert.IsTrue(game.TryActivate(0, spell, 0));
        for (int i = 0; i < 10; i++)
        {
            Assert.AreEqual(CardZone.Banished, game.Zone(deck[i]));
            Assert.AreEqual(0, game.VisibleId(1, deck[i]));
            Assert.AreEqual(Upstart, game.VisibleId(0, deck[i]));
        }
        negated = game.Fork();
        NegateDraw(negated, ash);
        Assert.AreEqual(CardZone.Banished, negated.Zone(deck[0]));
        Assert.AreEqual(CardZone.Deck, negated.Zone(deck[10]));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Deck, game.Zone(other));
        Assert.AreEqual(CardZone.Hand, game.Zone(deck[10]));
        Assert.AreEqual(CardZone.Hand, game.Zone(deck[11]));
        for (int i = 0; i < 12; i++) negated.Add(Upstart, 0, CardZone.Deck);
        Assert.IsFalse(negated.TryActivate(0, second, 0), "Effect negation preserves the activation limit.");
    }

    private static void NegateDraw(DuelState game, int ash)
    {
        Assert.IsTrue(game.TryActivate(1, ash, 0, ash));
        Assert.IsTrue(game.ResolveTop());
        Assert.IsTrue(game.TopEffectNegated);
        Assert.IsTrue(game.ResolveTop());
    }
}
