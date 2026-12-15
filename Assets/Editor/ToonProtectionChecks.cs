using MistEra.Duels;
using NUnit.Framework;

public static class ToonProtectionChecks
{
    private const int World = 15259703, Kingdom = 43175858, Bookmark = 91500017,
        Comic = 33453260, Mermaid = 65458948, Harpie = 64116319, Baronne = 84815190;

    public static void Run(CardsDB db)
    {
        CheckBookmark(db);
        CheckKingdom(db);
        CheckGroup(db);
        CheckBattle(db);
        CheckComicHand(db);
    }

    private static void CheckBookmark(CardsDB db)
    {
        var duel = new DuelState(db);
        int world = duel.Add(World, 1, CardZone.BackRow);
        int bookmark = duel.Add(Bookmark, 1, CardZone.Graveyard);
        int other = duel.Add(Bookmark, 0, CardZone.Graveyard);
        int destroyer = duel.Add(Baronne, 0, CardZone.Monster);
        int mermaid = duel.Add(Mermaid, 1, CardZone.Monster);
        int harpie = duel.Add(Harpie, 1, CardZone.Monster);
        Assert.IsTrue(duel.TryActivate(0, destroyer, 0, target: world));
        Assert.IsFalse(duel.ResolveTop());
        Assert.AreEqual(1, duel.ChoosingPlayer);
        Assert.IsFalse(duel.ResolveTop(other));
        var decline = duel.Fork();
        Assert.IsTrue(decline.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Graveyard, decline.Zone(world));
        Assert.AreEqual(CardZone.Graveyard, decline.Zone(mermaid));
        Assert.AreEqual(CardZone.Monster, decline.Zone(harpie));
        Assert.IsTrue(duel.ResolveTop(bookmark));
        Assert.AreEqual(CardZone.Banished, duel.Zone(bookmark));
        Assert.AreEqual(CardZone.BackRow, duel.Zone(world));
        Assert.AreEqual(CardZone.Monster, duel.Zone(mermaid));
    }

    private static void CheckKingdom(CardsDB db)
    {
        var duel = new DuelState(db);
        int kingdom = duel.Add(Kingdom, 0, CardZone.BackRow);
        int destroyer = duel.Add(Baronne, 0, CardZone.Monster);
        int toon = duel.Add(Mermaid, 0, CardZone.Monster);
        var empty = duel.Fork();
        Assert.IsTrue(empty.TryActivate(0, destroyer, 0, target: toon) && empty.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, empty.Zone(toon));
        int opponent = duel.Add(World, 1, CardZone.Deck);
        int top = duel.Add(Harpie, 0, CardZone.Deck);
        int next = duel.Add(World, 0, CardZone.Deck);
        Assert.IsTrue(duel.TryActivate(0, destroyer, 0, target: toon));
        Assert.IsFalse(duel.ResolveTop());
        Assert.AreEqual(Kingdom, duel.ChoiceId(0, kingdom));
        Assert.IsTrue(duel.ResolveTop(kingdom));
        Assert.AreEqual(CardZone.Banished, duel.Zone(top));
        Assert.AreEqual(0, duel.VisibleId(1, top));
        Assert.AreEqual(CardZone.Deck, duel.Zone(next));
        Assert.AreEqual(CardZone.Deck, duel.Zone(opponent));
        Assert.AreEqual(CardZone.Monster, duel.Zone(toon));
    }

    private static void CheckGroup(CardsDB db)
    {
        var duel = new DuelState(db);
        int albaz = duel.Add(68468459, 0, CardZone.Hand);
        int discard = duel.Add(95515789, 0, CardZone.Hand);
        int fusionMaterial = duel.Add(Baronne, 1, CardZone.Monster);
        int mirrorjade = duel.Add(44146295, 0, CardZone.ExtraDeck);
        Assert.IsTrue(duel.TryNormalSummon(0, albaz) && duel.TryActivate(0, albaz, 0, discard));
        Assert.IsTrue(duel.ResolveTop(mirrorjade, materials: new[] { albaz, fusionMaterial }));
        duel.BeginPhase(Phase.Main, true);
        int destroyer = duel.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(duel.TryActivate(1, destroyer, 0, target: mirrorjade) && duel.ResolveTop());
        Assert.IsTrue(duel.TryActivate(0, mirrorjade, 1) && duel.ResolveTop());
        duel.BeginPhase(Phase.End);
        int kingdom = duel.Add(Kingdom, 1, CardZone.BackRow);
        int mermaid = duel.Add(Mermaid, 1, CardZone.Monster);
        int harpie = duel.Add(Harpie, 1, CardZone.Monster);
        int top = duel.Add(World, 1, CardZone.Deck);
        var shortDeck = duel.Fork();
        Assert.IsTrue(shortDeck.TryActivate(0, mirrorjade, 2) && shortDeck.ResolveTop());
        Assert.AreEqual(CardZone.Deck, shortDeck.Zone(top));
        Assert.AreEqual(CardZone.Graveyard, shortDeck.Zone(mermaid));
        Assert.AreEqual(CardZone.Graveyard, shortDeck.Zone(harpie));
        int next = duel.Add(Bookmark, 1, CardZone.Deck);
        Assert.IsTrue(duel.TryActivate(0, mirrorjade, 2));
        Assert.IsFalse(duel.ResolveTop());
        Assert.IsTrue(duel.ResolveTop(kingdom));
        Assert.AreEqual(CardZone.Banished, duel.Zone(top));
        Assert.AreEqual(CardZone.Banished, duel.Zone(next));
        Assert.AreEqual(CardZone.Monster, duel.Zone(mermaid));
        Assert.AreEqual(CardZone.Monster, duel.Zone(harpie));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(destroyer));
    }

    private static void CheckBattle(CardsDB db)
    {
        var duel = new DuelState(db);
        int attacker = duel.Add(Baronne, 0, CardZone.Monster);
        int kingdom = duel.Add(Kingdom, 1, CardZone.BackRow);
        int defender = duel.Add(Mermaid, 1, CardZone.Monster);
        int top = duel.Add(World, 1, CardZone.Deck);
        Assert.IsFalse(duel.TryActivate(0, attacker, 0, target: defender));
        duel.BeginPhase(Phase.Battle);
        Assert.IsTrue(duel.DeclareAttack(attacker, defender));
        for (int i = 0; i < 4; i++) Assert.IsTrue(duel.AdvanceDamageStep());
        Assert.IsFalse(duel.AdvanceDamageStep());
        Assert.AreEqual(1, duel.ChoosingPlayer);
        var decline = duel.Fork();
        Assert.IsTrue(decline.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Graveyard, decline.Zone(defender));
        Assert.AreEqual(CardZone.Deck, decline.Zone(top));
        Assert.IsTrue(duel.ResolveTop(kingdom));
        Assert.AreEqual(CardZone.Monster, duel.Zone(defender));
        Assert.AreEqual(CardZone.Banished, duel.Zone(top));
        Assert.AreEqual(0, duel.VisibleId(0, top));
    }

    private static void CheckComicHand(CardsDB db)
    {
        var duel = new DuelState(db);
        int source = duel.Add(Comic, 0, CardZone.Hand);
        int host = duel.Add(68468459, 1, CardZone.Monster);
        int destroyer = duel.Add(Baronne, 0, CardZone.Monster);
        Assert.IsFalse(duel.TryActivate(0, source, 0, target: host));
        int world = duel.Add(World, 0, CardZone.BackRow);
        Assert.IsTrue(duel.TryActivate(0, source, 0, target: host) && duel.ResolveTop());
        Assert.AreEqual(host, duel.EquippedTo(source));
        Assert.AreEqual(0, duel.Controller(host));
        Assert.AreEqual(1, duel.Owner(host));
        var otherWorld = duel.Fork();
        otherWorld.Add(World, 1, CardZone.BackRow);
        Assert.IsTrue(otherWorld.TryActivate(0, destroyer, 0, target: world) && otherWorld.ResolveTop());
        Assert.AreEqual(host, otherWorld.EquippedTo(source));
        Assert.IsTrue(duel.TryActivate(0, destroyer, 0, target: world) && duel.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(source));
        Assert.AreEqual(-1, duel.EquippedTo(source));
        Assert.AreEqual(1, duel.Controller(host));
    }
}
