using System;
using System.IO;
using MistEra.Duels;

internal sealed partial class Program
{
    private static void CheckCombat()
    {
        var db = DeckCatalog.Load(Path.Combine(Scripts, "Cards")).FromJson(
            File.ReadAllText(Path.Combine(Scripts, "Decks", "EvilTwin.json")));
        void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Combat check failed: " + message);
        }
        DuelState Game(params Scenario.Entry[] entries)
        {
            var state = new DuelState(db);
            state.LoadScenario(entries, 2, false, 137);
            state.BeginPhase(Phase.Battle);
            return state;
        }

        const int Ash = 14558128, Ki = 36326160, Lil = 73810864, Channel = 35487920;
        var striker = new Scenario.Entry(Ash, CardZone.Monster, Stance: "Attack", Atk: 3000);
        var guard = new Scenario.Entry(Ash, CardZone.Monster, Player: 1, Stance: "Defense", Def: 2000);
        var first = new DuelState(db);
        first.LoadScenario([striker], 1, false, 137);
        first.BeginPhase(Phase.Battle);
        Require(!first.Fight(0, -1, out _, out _), "first-turn attack");
        var defense = Game(striker with { Stance = "Defense" });
        Require(!defense.Fight(0, -1, out _, out _), "attack in defense");
        var blocked = Game(striker);
        blocked.BlockDirect(0);
        Require(!blocked.Fight(0, -1, out _, out _), "ignored direct-attack restriction");

        var wall = Game(striker, guard with { Def = 4000, ProtectedBattle = true });
        Require(!wall.Fight(0, -1, out _, out _), "attacked through defender");
        Require(wall.Fight(0, 1, out _, out var verified) && verified && wall.Life(0) == 7000 &&
            wall.Zone(0) == CardZone.Monster && wall.Zone(1) == CardZone.Monster,
            "losing against defense must only damage the attacking player");
        var protectedWall = Game(striker, guard with { ProtectedBattle = true });
        Require(protectedWall.Fight(0, 1, out _, out _) && protectedWall.Zone(1) == CardZone.Monster &&
            protectedWall.Life(1) == 8000, "protected defender");
        var clear = Game(striker, guard);
        Require(clear.Fight(0, 1, out _, out _) && clear.Zone(1) == CardZone.Graveyard &&
            clear.Life(1) == 8000 && !clear.Fight(0, -1, out _, out _), "ordinary attack against defense");
        var equal = Game(striker, guard with { Stance = "Attack", Atk = 3000 });
        Require(equal.Fight(0, 1, out _, out _) && equal.Zone(0) == CardZone.Graveyard &&
            equal.Zone(1) == CardZone.Graveyard && equal.Life(1) == 8000, "equal ATK");
        var zero = Game(striker with { Atk = 0 }, guard with { Stance = "Attack", Atk = 0 });
        Require(zero.Fight(0, 1, out _, out _) && zero.Zone(0) == CardZone.Monster &&
            zero.Zone(1) == CardZone.Monster, "zero ATK tie");
        var loss = Game(striker, guard with { Stance = "Attack", Atk = 3500 });
        Require(loss.Fight(0, 1, out _, out _) && loss.Zone(0) == CardZone.Graveyard &&
            loss.Life(0) == 7500, "weaker attacker");

        var combo = Game(striker with { Attacks = 2, BattleDraw = 1 }, guard with { Stance = "Attack", Atk = 1200 });
        Require(combo.Fight(0, 1, out _, out verified) && verified && combo.Life(1) == 6200 &&
            combo.Zone(1) == CardZone.Graveyard, "first attack calculation");
        var fork = combo.Fork();
        Require(fork.Fight(0, -1, out _, out verified) && verified && fork.Life(1) == 3200 &&
            !fork.Fight(0, -1, out _, out _) && combo.Life(1) == 6200, "multi-attack history on fork");
        int drawn = 0;
        for (int i = 0; i < fork.Count; i++) if (fork.Zone(i) == CardZone.Hand) drawn++;
        Require(drawn == 1, "battle draw should resolve once");

        var stopped = Game(striker with { Attacks = 2 }, new Scenario.Entry(37582948, CardZone.BackRow, 1, StopAttack: true));
        Require(stopped.Fight(0, -1, out _, out _) && stopped.Life(1) == 8000 &&
            stopped.Fight(0, -1, out _, out _) && stopped.Life(1) == 5000 &&
            !stopped.Fight(0, -1, out _, out _), "negated attack must consume a declaration");
        var channel = Game(striker, new Scenario.Entry(Ki, CardZone.Monster, 1), new Scenario.Entry(Lil, CardZone.Monster, 1));
        channel.Add(Channel, 1, CardZone.BackRow);
        Require(channel.Fight(0, 1, out _, out _) && channel.Zone(1) == CardZone.Graveyard &&
            channel.Life(1) == 8500 && channel.Life(0) == 7500 && channel.ChainCount == 0,
            "attack tax, opposing gain or tribute to stop attack");

        var piercing = new DuelState(db);
        piercing.LoadScenario([new Scenario.Entry(32991300, CardZone.Monster, Special: true, Proper: true),
            new Scenario.Entry(60764609, CardZone.Graveyard), guard], 2, false, 137);
        int previous = piercing.Revision(1);
        Require(piercing.TryActivate(0, 0, 0, target: 1) && piercing.ResolveTop() && piercing.Pierces(1) &&
            piercing.ChooseAttack(1, previous),
            "Agnumday equip");
        piercing.BeginPhase(Phase.Battle);
        int excess = piercing.Attack(1) - piercing.Defense(2);
        Require(excess > 0 && piercing.Fight(1, 2, out _, out _) && piercing.Life(1) == 8000 - excess,
            "piercing damage");

        var unknown = Game(striker with { Atk = 8000 }, new Scenario.Entry(Ash, CardZone.Hand, 1));
        Require(unknown.Fight(0, -1, out _, out verified) && !verified && unknown.Life(1) == 0,
            "assumed lethal through an unknown hand");
        var set = Game(striker, new Scenario.Entry(80801743, CardZone.BackRow, 1, Set: true));
        Require(set.Fight(0, -1, out _, out verified) && !verified, "assumed a set card was harmless");
        var lethal = Game(striker with { Atk = 8000 });
        Require(lethal.Fight(0, -1, out _, out verified) && verified && lethal.Finished && lethal.Life(1) == 0,
            "open field lethal");
        Console.WriteLine("Passed battle position, damage, protection, interruption, draw and uncertainty checks.");
    }
}
