using System.Collections.Generic;
using MistEra.Duels;
using NUnit.Framework;

public static class DuelEquipmentChecks
{
    private const int Desirae = 82135803, Lacrima = 46640168, Agnumday = 32991300,
        Sequence = 49867899, Requiem = 2463794, Imperm = 10045474, Knight = 29301450,
        Engraver = 60764609;

    public static void FieldZone(CardsDB db)
    {
        const int frontier = 56787189, desert = 60884672;
        var state = new DuelState(db);
        int theirs = state.Add(desert, 1, CardZone.BackRow);
        int first = state.Add(frontier, 0, CardZone.Hand);
        int next = state.Add(desert, 0, CardZone.Hand);
        int spare = state.Add(Imperm, 0, CardZone.Hand);
        for (int column = 0; column < 5; column++)
            Assert.AreEqual(column, state.Column(state.Add(Imperm, 0, CardZone.BackRow, false)));
        Assert.IsFalse(state.TrySet(0, spare));
        Assert.IsTrue(state.TrySet(0, first));
        Assert.AreEqual(DuelState.FieldColumn, state.Column(first));
        Assert.AreEqual(0, state.VisibleId(1, first));
        Assert.IsFalse(state.PlaceColumn(first, 0));
        var replaceSet = state.Fork();
        Assert.IsTrue(replaceSet.TrySet(0, next));
        Assert.AreEqual(CardZone.Graveyard, replaceSet.Zone(first));
        Assert.AreEqual(DuelState.FieldColumn, replaceSet.Column(next));
        Assert.IsTrue(state.TryActivate(0, first, 0) && state.ResolveTop());
        Assert.AreEqual(frontier, state.VisibleId(1, first));
        Assert.IsTrue(state.TryActivate(0, next, 0));
        Assert.AreEqual(CardZone.Graveyard, state.Zone(first));
        Assert.AreEqual(DuelState.FieldColumn, state.Column(next));
        Assert.IsTrue(state.ResolveTop());
        Assert.AreEqual(CardZone.BackRow, state.Zone(theirs));
        Assert.IsFalse(state.TrySet(0, spare));
    }

    public static void Run(CardsDB db)
    {
        ReviveAndEquip(db);
        LinkRatingAndProtection(db);
        SharedColumn(db);
        PairedReturn(db);
        InterruptedRemoval(db);
        DirectRestriction(db);
    }

    // Find activations through the same query used by the planner. No ability
    // indices are tied to the ordering of the JSON definitions.
    private static bool Activate<T>(DuelState game, CardsDB db, int source, int target = -1, int second = -1)
        where T : DuelAction
    {
        int player = game.Controller(source);
        var offers = new List<Activation>();
        game.CollectActivations(player, offers);
        foreach (var offer in offers)
        {
            if (offer.source != source || offer.target != target || offer.secondTarget != second) continue;
            var ability = db.GetDefinition(game.VisibleId(player, source)).abilities[offer.abilityIndex];
            if (!ability.steps.Exists(action => action is T)) continue;
            return game.TryActivate(player, source, offer.abilityIndex, offer.cost, target, second);
        }
        return false;
    }

    private static void ReviveAndEquip(CardsDB db)
    {
        var game = new DuelState(db);
        int reviver = game.Add(Agnumday, 0, CardZone.Monster);
        int monster = game.Add(Engraver, 0, CardZone.Graveyard);
        int equip = game.Add(Requiem, 0, CardZone.Graveyard);
        Assert.IsTrue(Activate<EquipAction>(game, db, reviver, monster));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Monster, game.Zone(monster));
        Assert.AreEqual(CardZone.BackRow, game.Zone(reviver));
        Assert.AreEqual(monster, game.EquippedTo(reviver));
        Assert.IsTrue(game.Pierces(monster));
        Assert.AreEqual(1800 + 3 * 600, game.VisibleAttack(0, monster));

        var branch = game.Fork();
        Assert.IsTrue(Activate<EquipAction>(branch, db, equip, monster));
        Assert.IsTrue(branch.ResolveTop());
        Assert.AreEqual(1800 + 4 * 600 + 600, branch.VisibleAttack(0, monster));
        Assert.AreEqual(3600, game.VisibleAttack(0, monster));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(equip));
    }

    private static void LinkRatingAndProtection(CardsDB db)
    {
        var game = new DuelState(db);
        int host = game.Add(Desirae, 0, CardZone.Monster);
        int protection = game.Add(Sequence, 0, CardZone.Graveyard);
        int first = game.Add(Lacrima, 1, CardZone.Monster);
        int second = game.Add(Lacrima, 1, CardZone.Monster);
        int trap = game.Add(Imperm, 1, CardZone.BackRow, false);
        Assert.IsFalse(Activate<SilenceGroupAction>(game, db, host));
        Assert.AreEqual(1600, game.VisibleAttack(0, host));
        Assert.IsTrue(Activate<EquipAction>(game, db, protection, host));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(host, game.EquippedTo(protection));
        Assert.IsFalse(Activate<ColumnAction>(game, db, trap, host));
        Assert.IsTrue(Activate<SilenceGroupAction>(game, db, host));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.PendingChoice);
        var choices = new List<int>();
        game.CollectChoices(0, choices);
        CollectionAssert.Contains(choices, first);
        CollectionAssert.Contains(choices, second);
        CollectionAssert.DoesNotContain(choices, trap);
        Assert.IsFalse(game.ResolveTop(materials: new[] { first, first }));
        Assert.IsFalse(game.ResolveTop(materials: new[] { first, second, protection }));
        Assert.AreEqual(1600, game.VisibleAttack(0, host));
        Assert.IsTrue(game.ResolveTop(materials: new[] { first, second }));
        Assert.AreEqual(2800, game.VisibleAttack(0, host));
        game.BeginPhase(Phase.Main, true);
        Assert.AreEqual(1600, game.VisibleAttack(0, host));
    }

    private static void SharedColumn(CardsDB db)
    {
        var game = new DuelState(db);
        int first = game.Add(Imperm, 0, CardZone.BackRow, false);
        int second = game.Add(Imperm, 1, CardZone.BackRow, false);
        int ours = game.Add(Lacrima, 0, CardZone.Monster);
        int theirs = game.Add(Lacrima, 1, CardZone.Monster);
        Assert.IsTrue(game.PlaceColumn(first, 3));
        Assert.IsTrue(game.PlaceColumn(second, 3));
        var otherColumn = game.Fork();
        Assert.IsTrue(otherColumn.PlaceColumn(second, 2));
        foreach (var position in new[] { game, otherColumn })
        {
            Assert.IsTrue(Activate<ColumnAction>(position, db, first, theirs));
            Assert.IsTrue(position.ResolveTop());
            Assert.AreEqual(2400, position.VisibleAttack(0, ours));
            Assert.IsTrue(Activate<ColumnAction>(position, db, second, ours));
            Assert.IsTrue(position.ResolveTop());
        }
        Assert.AreEqual(1800, game.VisibleAttack(0, theirs));
        Assert.AreEqual(2400, otherColumn.VisibleAttack(0, theirs));
    }

    private static void PairedReturn(CardsDB db)
    {
        var game = new DuelState(db);
        int host = game.Add(Engraver, 0, CardZone.Monster);
        int equip = game.Add(Requiem, 0, CardZone.Graveyard);
        int knight = game.Add(Knight, 1, CardZone.Monster);
        int trap = game.Add(Imperm, 0, CardZone.BackRow, false);
        Assert.IsTrue(Activate<EquipAction>(game, db, equip, host));
        Assert.IsTrue(game.ResolveTop());
        Assert.IsTrue(Activate<ColumnAction>(game, db, trap, knight));
        Assert.IsTrue(Activate<TemporaryAction>(game, db, knight, knight, host));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Banished, game.Zone(knight));
        Assert.AreEqual(CardZone.Banished, game.Zone(host));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(equip));
        Assert.AreEqual(-1, game.EquippedTo(equip));
        Assert.IsTrue(game.ResolveTop());
        var branch = game.Fork();
        branch.BeginPhase(Phase.End);
        Assert.AreEqual(CardZone.Monster, branch.Zone(knight));
        Assert.AreEqual(CardZone.Monster, branch.Zone(host));
        Assert.AreEqual(1800, branch.VisibleAttack(0, host));
        Assert.AreEqual(CardZone.Banished, game.Zone(host));
    }

    private static void InterruptedRemoval(CardsDB db)
    {
        // A tribute in response breaks the pair before temporary removal resolves.
        var game = new DuelState(db);
        int tribute = game.Add(Requiem, 0, CardZone.Monster);
        int replacement = game.Add(Engraver, 0, CardZone.Deck);
        int knight = game.Add(Knight, 1, CardZone.Monster);
        int trap = game.Add(Imperm, 0, CardZone.BackRow, false);
        Assert.IsTrue(Activate<ColumnAction>(game, db, trap, knight));
        Assert.IsTrue(Activate<TemporaryAction>(game, db, knight, knight, tribute));
        Assert.IsTrue(Activate<ZoneAction>(game, db, tribute));
        Assert.IsTrue(game.ResolveTop(replacement));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Monster, game.Zone(knight));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(tribute));
        Assert.IsTrue(game.ResolveTop());
    }

    private static void DirectRestriction(CardsDB db)
    {
        var game = new DuelState(db);
        int link = game.Add(Requiem, 0, CardZone.Monster);
        int second = game.Add(Engraver, 0, CardZone.Monster);
        int knight = game.Add(Knight, 0, CardZone.ExtraDeck);
        int enemy = game.Add(Engraver, 1, CardZone.Monster);
        Assert.IsTrue(game.TrySummon(0, knight, new[] { link, second }));
        Assert.IsTrue(Activate<ZoneAction>(game, db, knight, enemy));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Banished, game.Zone(enemy));
        Assert.IsFalse(game.CanAttackDirectly(0));
        Assert.IsTrue(game.CanAttackDirectly(1));
        game.BeginPhase(Phase.Main, true);
        Assert.IsTrue(game.CanAttackDirectly(0));
    }
}
