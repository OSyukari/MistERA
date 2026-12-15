using MistEra.Duels;
using NUnit.Framework;

public static class ToonCombatChecks
{
    private const int World = 15259703, Kingdom = 43175858, Raye = 26077387,
        Soldier = 28711704, Girl = 90960358, Mermaid = 65458948, BlueEyes = 53183600,
        Gemini = 42386471, ComicHand = 33453260;

    public static void Run(CardsDB db)
    {
        foreach (int id in new[] { Soldier, 21296502, 64116319, 83629030, 31733941, Gemini, 79875176 })
        {
            var game = new DuelState(db);
            int attacker = game.Add(id, 0, CardZone.Monster);
            int other = game.Add(Raye, 1, CardZone.Monster);
            game.BeginPhase(Phase.Battle);
            Assert.IsFalse(game.DeclareAttack(attacker), id.ToString());
            game.Add(Kingdom, 0, CardZone.BackRow);
            game.Add(Gemini, 1, CardZone.Monster, false);
            CheckDirectDamage(game.Fork(), attacker);
            game.Add(Gemini, 1, CardZone.Monster);
            Assert.IsFalse(game.DeclareAttack(attacker));
            Assert.IsTrue(game.DeclareAttack(attacker, other));
        }
        foreach (int id in new[] { Girl, Mermaid, BlueEyes })
        {
            var game = new DuelState(db);
            int attacker = game.Add(id, 0, CardZone.Monster);
            int other = game.Add(Raye, 1, CardZone.Monster);
            game.BeginPhase(Phase.Battle);
            CheckDirectDamage(game.Fork(), attacker);
            int toon = game.Add(Gemini, 1, CardZone.Monster);
            Assert.IsFalse(game.DeclareAttack(attacker));
            Assert.IsFalse(game.DeclareAttack(attacker, other));
            Assert.AreEqual(8000, game.Life(0));
            Assert.IsTrue(game.DeclareAttack(attacker, toon));
            Assert.AreEqual(id == Girl ? 8000 : 7500, game.Life(0));
        }
        var summoned = new DuelState(db);
        int elf = summoned.Add(Gemini, 0, CardZone.Hand);
        Assert.IsTrue(summoned.TryNormalSummon(0, elf));
        summoned.BeginPhase(Phase.Battle);
        Assert.IsFalse(summoned.DeclareAttack(elf));
        summoned.BeginPhase(Phase.Main, true);
        summoned.BeginPhase(Phase.Battle, true);
        Assert.IsTrue(summoned.DeclareAttack(elf));
        CheckSoldier(db);
        CheckGirl();
        CheckHand(db);
        CheckGemini(db);
    }

    private static void CheckGemini(CardsDB db)
    {
        foreach (int player in new[] { 0, 1 })
        {
            int opponent = 1 - player;
            var game = new DuelState(db);
            int elf = game.Add(Gemini, player, CardZone.Monster);
            int raye = game.Add(Raye, opponent, CardZone.Monster);
            game.BeginPhase(Phase.Battle);
            Assert.IsTrue(player == 0 ? game.DeclareAttack(elf, raye) : game.DeclareAttack(raye, elf));
            for (int step = 0; step < 4; step++) Assert.IsTrue(game.AdvanceDamageStep());
            Assert.IsFalse(game.TryActivate(player, elf, 0), "An empty hand cannot be discarded from");
            int first = game.Add(Mermaid, opponent, CardZone.Hand);
            int second = game.Add(World, opponent, CardZone.Hand);
            Assert.AreEqual(0, game.VisibleId(player, first));
            Assert.AreEqual(0, game.VisibleId(player, second));
            Assert.IsTrue(game.Fork().AdvanceDamageStep(), "Discard is optional");
            Assert.IsTrue(game.TryActivate(player, elf, 0));
            var fork = game.Fork();
            Assert.IsTrue(game.ResolveTop());
            Assert.IsFalse(game.PendingChoice);
            Assert.IsTrue((game.Zone(first) == CardZone.Graveyard) != (game.Zone(second) == CardZone.Graveyard));
            int remaining = game.Zone(first) == CardZone.Hand ? first : second;
            Assert.AreEqual(0, game.VisibleId(player, remaining));
            Assert.IsTrue(fork.ResolveTop(remaining));
            Assert.AreEqual(CardZone.Hand, fork.Zone(remaining), "A supplied slot cannot override the random result");
        }
        var lost = new DuelState(db);
        int loser = lost.Add(Gemini, 0, CardZone.Monster);
        int winner = lost.Add(Soldier, 1, CardZone.Monster);
        lost.Add(World, 1, CardZone.Hand);
        lost.BeginPhase(Phase.Battle);
        Assert.IsTrue(lost.DeclareAttack(loser, winner));
        for (int step = 0; step < 4; step++) Assert.IsTrue(lost.AdvanceDamageStep());
        Assert.IsFalse(lost.TryActivate(0, loser, 0), "Taking damage does not trigger Gemini Elf");
    }

    private static void CheckDirectDamage(DuelState game, int attacker)
    {
        int power = game.VisibleAttack(0, attacker).Value;
        Assert.IsTrue(game.DeclareAttack(attacker));
        for (int step = 0; step < 4; step++) Assert.IsTrue(game.AdvanceDamageStep());
        Assert.AreEqual(8000 - power, game.Life(1));
    }

    private static void CheckSoldier(CardsDB db)
    {
        var game = new DuelState(db);
        int soldier = game.Add(Soldier, 0, CardZone.Monster);
        int target = game.Add(Raye, 1, CardZone.Monster);
        game.Add(World, 0, CardZone.BackRow);
        var attacked = game.Fork();
        Assert.IsTrue(game.TryActivate(0, soldier, 1, target: target));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Banished, game.Zone(target));
        game.BeginPhase(Phase.Battle);
        Assert.IsFalse(game.DeclareAttack(soldier));
        attacked.BeginPhase(Phase.Battle);
        Assert.IsTrue(attacked.DeclareAttack(soldier));
        Assert.IsTrue(attacked.ApplyBattleDamage(1, 3000));
        attacked.BeginPhase(Phase.Main);
        Assert.IsFalse(attacked.TryActivate(0, soldier, 1, target: target));
    }

    private static void CheckGirl()
    {
        // The two named monsters are not yet in the playable catalog.
        var game = new DuelState(CardsDB.LoadJson(@"{""data"":[
            {""id"":90960358,""name"":""Toon Dark Magician Girl"",""type"":""Effect Monster"",""level"":6,""atk"":2000},
            {""id"":46986414,""name"":""Dark Magician"",""type"":""Normal Monster"",""level"":7},
            {""id"":30208479,""name"":""Magician of Black Chaos"",""type"":""Ritual Monster"",""level"":8}]}"));
        int girl = game.Add(Girl, 0, CardZone.Monster);
        game.Add(46986414, 0, CardZone.Graveyard);
        game.Add(30208479, 1, CardZone.Graveyard);
        game.Add(46986414, 1, CardZone.Hand);
        Assert.AreEqual(2600, game.VisibleAttack(0, girl));
    }

    private static void CheckHand(CardsDB db)
    {
        var game = new DuelState(db);
        game.Add(World, 0, CardZone.BackRow);
        int equip = game.Add(ComicHand, 0, CardZone.Hand);
        int stolen = game.Add(Raye, 1, CardZone.Monster);
        game.Add(Raye, 1, CardZone.Monster);
        Assert.IsTrue(game.TryActivate(0, equip, 0, target: stolen));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(stolen, game.EquippedTo(equip));
        game.BeginPhase(Phase.Battle);
        CheckDirectDamage(game, stolen);
    }
}
