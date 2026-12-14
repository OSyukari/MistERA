using MistEra.Duels;
using NUnit.Framework;

public static class OCGTacticsChecks
{
    private const int Talent = 25311006, Thrust = 35269904, Appointer = 43262273;
    private const int Droplet = 24299458, Crown = 98829635, Vision = 20508881;
    private const int Fallen = 30271097, Albion = 87746184, Ecclesia = 78397661;
    private const int Ash = 14558128, Upstart = 70368879, Raye = 26077387;

    public static void Run(CardsDB db)
    {
        var game = new DuelState(db);
        int talent = game.Add(Talent, 0, CardZone.Hand);
        int thrust = game.Add(Thrust, 0, CardZone.Hand);
        int bait = game.Add(Upstart, 0, CardZone.Hand);
        int ash = game.Add(Ash, 1, CardZone.Hand);
        int hidden = game.Add(Upstart, 1, CardZone.Hand);
        int enemy = game.Add(Raye, 1, CardZone.Monster);
        int search = game.Add(Upstart, 0, CardZone.Deck);
        game.Add(Upstart, 0, CardZone.Deck);
        Assert.IsFalse(game.TryActivate(0, talent, 0));
        Assert.IsFalse(game.TryActivate(0, thrust, 0));
        Assert.IsTrue(game.TryActivate(0, bait, 0));
        Assert.IsTrue(game.TryActivate(1, ash, 0, ash));
        Assert.IsTrue(game.ResolveTop());
        Assert.IsTrue(game.ResolveTop());
        var control = game.Fork();
        Assert.IsTrue(control.TryActivate(0, talent, 1));
        Assert.IsTrue(control.ResolveTop(enemy));
        Assert.AreEqual(0, control.Controller(enemy));
        control.BeginPhase(Phase.End);
        Assert.AreEqual(1, control.Controller(enemy));
        Assert.IsTrue(game.TryActivate(0, talent, 2));
        Assert.AreEqual(0, game.VisibleId(0, hidden));
        Assert.IsFalse(game.ResolveTop());
        Assert.AreEqual(Upstart, game.ChoiceId(0, hidden));
        Assert.IsTrue(game.ResolveTop(hidden));
        Assert.AreEqual(CardZone.Deck, game.Zone(hidden));
        Assert.IsTrue(game.TryActivate(0, thrust, 0));
        var take = game.Fork();
        Assert.IsTrue(take.ResolveTop(search, true));
        Assert.AreEqual(CardZone.Hand, take.Zone(search));
        Assert.IsTrue(game.ResolveTop(search, false));
        Assert.AreEqual(CardZone.BackRow, game.Zone(search));
        Assert.IsFalse(game.TryActivate(0, search, 0));

        game = new DuelState(db);
        int appointer = game.Add(Appointer, 0, CardZone.BackRow, false);
        hidden = game.Add(Ash, 1, CardZone.Hand);
        Assert.IsFalse(game.TryActivate(0, appointer, 0));
        int own = game.Add(Upstart, 0, CardZone.Hand);
        Assert.IsTrue(game.TryActivate(0, appointer, 0));
        Assert.AreEqual(6000, game.Life(0));
        Assert.AreEqual(Upstart, game.VisibleId(1, own));
        Assert.IsTrue(game.ResolveTop(hidden));
        game.BeginPhase(Phase.End);
        Assert.AreEqual(CardZone.Banished, game.Zone(hidden));
        game.BeginPhase(Phase.Main, true);
        game.BeginPhase(Phase.End);
        Assert.AreEqual(CardZone.Hand, game.Zone(hidden));

        game = new DuelState(db);
        int droplet = game.Add(Droplet, 0, CardZone.Hand);
        int first = game.Add(Raye, 1, CardZone.Monster);
        int second = game.Add(Raye, 1, CardZone.Monster);
        int a = game.Add(Upstart, 0, CardZone.Hand);
        int b = game.Add(Ash, 0, CardZone.Hand);
        Assert.IsFalse(game.TryActivate(0, droplet, 0, costs: new[] { a, a }));
        Assert.IsTrue(game.TryActivate(0, droplet, 0, costs: new[] { a, b }));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(b));
        Assert.IsFalse(game.ResolveTop(materials: new[] { first, first }));
        Assert.AreEqual(1500, game.VisibleAttack(1, first));
        Assert.IsTrue(game.ResolveTop(materials: new[] { first, second }));
        Assert.AreEqual(750, game.VisibleAttack(1, second));
        game.BeginPhase(Phase.Main, true);
        Assert.AreEqual(1500, game.VisibleAttack(1, first));

        game = new DuelState(db);
        int vision = game.Add(Vision, 0, CardZone.Hand);
        int normal = game.Add(Upstart, 0, CardZone.Deck);
        game.Add(Ash, 0, CardZone.Deck);
        var discardAll = game.Fork();
        Assert.IsTrue(discardAll.TryActivate(0, vision, 0));
        Assert.IsTrue(discardAll.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, discardAll.Zone(normal));
        int quick = game.Add(Crown, 0, CardZone.Hand);
        Assert.IsTrue(game.TryActivate(0, vision, 0));
        Assert.IsFalse(game.ResolveTop(normal));
        Assert.IsTrue(game.ResolveTop(quick));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(quick));
        Assert.AreEqual(CardZone.Hand, game.Zone(normal));

        game = new DuelState(db);
        int fallen = game.Add(Fallen, 0, CardZone.Hand);
        int branded = game.Add(Fallen, 0, CardZone.Deck);
        int albion = game.Add(Albion, 0, CardZone.ExtraDeck);
        int ecclesia = game.Add(Ecclesia, 0, CardZone.Graveyard);
        int monster = game.Add(Raye, 0, CardZone.Monster);
        int crown = game.Add(Crown, 0, CardZone.Hand);
        var protectedGame = game.Fork();
        Assert.IsTrue(protectedGame.TryActivate(0, fallen, 0, albion, monster));
        Assert.IsTrue(protectedGame.TryActivate(0, crown, 0));
        Assert.IsTrue(protectedGame.ResolveTop(monster));
        Assert.IsTrue(protectedGame.ResolveTop());
        protectedGame.BeginPhase(Phase.Battle);
        Assert.IsFalse(protectedGame.DeclareAttack(monster));
        Assert.AreEqual(CardZone.Monster, protectedGame.Zone(monster));
        Assert.IsTrue(game.TryActivate(0, fallen, 0, albion, monster));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, game.Zone(monster));
        var recycle = game.Fork();
        enemy = recycle.Add(Raye, 1, CardZone.Monster);
        Assert.IsTrue(recycle.TryActivate(0, ecclesia, 1, target: albion, secondTarget: enemy));
        Assert.IsTrue(recycle.ResolveTop());
        Assert.AreEqual(CardZone.ExtraDeck, recycle.Zone(albion));
        Assert.AreEqual(CardZone.ExtraDeck, recycle.Zone(ecclesia));
        Assert.AreEqual(CardZone.Deck, recycle.Zone(enemy));
        game.BeginPhase(Phase.End);
        Assert.IsTrue(game.TryActivate(0, albion, 1));
        Assert.IsTrue(game.ResolveTop(branded, true));
        Assert.AreEqual(CardZone.Hand, game.Zone(branded));
    }
}
