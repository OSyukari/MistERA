using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

internal sealed partial class Program
{
    internal static void CheckResponses()
    {
        const int Ki = 36326160, Lil = 73810864, Ash = 14558128, Imperm = 10045474, Nibiru = 27204311;
        var db = TwinDeck();
        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Mirror response check failed: " + message);
        }
        var s = new DuelState(db);
        int ki = s.Add(Ki, 0, CardZone.Hand);
        int lil = s.Add(Lil, 0, CardZone.Deck);
        int ash = s.Add(Ash, 1, CardZone.Hand);
        s.Add(Ash, 1, CardZone.Hand);
        int trap = s.Add(Imperm, 1, CardZone.BackRow, false);
        int handTrap = s.Add(Imperm, 1, CardZone.Hand);
        var normal = new ComboPlay { source = ki, cardId = Ki, kind = PlayKind.Normal, materials = [] };
        Require(Reactions(s, normal).Count == 0, "interrupting before the turn-player trigger");
        Require(Reactions(s, normal, skipBotTriggers: true).Single().state.Zone(trap) == CardZone.Graveyard,
            "skipping the trigger should open set Impermanence only");
        Require(normal.Replay(s), "summon Ki-sikil");
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        var partner = new ComboPlay { source = ki, cardId = Ki, kind = PlayKind.Activate,
            activation = offers.Single(a => a.source == ki), choices = [new Decision(lil)] };
        var original = s.Fork();
        var gaps = new List<string>();
        var options = Reactions(s, partner, gaps);
        var blocked = options.Single(r => r.state.Zone(ash) == CardZone.Graveyard);
        Require(options[0] == blocked && blocked.priority > 0 && blocked.state.Zone(lil) == CardZone.Deck &&
            blocked.state.ChainCount == 0 && !blocked.state.PendingChoice, "Ash resolves and clears stale prompts");
        blocked.state.CollectActivations(0, offers);
        Require(!offers.Any(a => a.source == ki), "negation refunded a spent trigger");
        var muted = options.Single(r => r.state.Zone(trap) == CardZone.Graveyard && r.state.Zone(lil) == CardZone.Deck);
        Require(muted.state.MutedForBoard(ki) && muted.state.Zone(handTrap) == CardZone.Hand,
            "set Impermanence must silence the source, with hand activation blocked");
        Require(gaps.Count == 0 && s.MatchesCheckpoint(original) && partner.Replay(s) &&
            s.Zone(lil) == CardZone.Monster && s.Zone(ash) == CardZone.Hand, "pass or fork isolation");

        var removal = new DuelState(db);
        removal.Add(Ki, 0, CardZone.Hand);
        removal.Add(Lil, 0, CardZone.Deck);
        removal.Add(4731783, 1, CardZone.Monster); // A Bao A Qu
        int discard = removal.Add(Ash, 1, CardZone.Hand);
        Require(normal.Replay(removal), "prepare destruction response");
        var destroyed = Reactions(removal, partner, gaps).Single(r => r.label.StartsWith("Chain") &&
            r.state.Zone(ki) == CardZone.Graveyard);
        Require(destroyed.state.Zone(discard) == CardZone.Graveyard && destroyed.state.Zone(lil) == CardZone.Monster &&
            destroyed.priority > 0 && gaps.Count == 0, "paid destruction does not negate a trigger");

        var revive = new DuelState(db);
        int victim = revive.Add(Ki, 0, CardZone.Monster);
        revive.Add(9205574, 1, CardZone.Monster); // Evil Twin Ki-sikil
        int sleeping = revive.Add(36609519, 1, CardZone.Monster);
        Require(revive.Move(sleeping, CardZone.Graveyard, MoveReason.Move), "prepare a legal revival");
        var special = Reactions(revive, null).Single();
        Require(special.state.Zone(sleeping) == CardZone.Monster &&
            Reactions(special.state, null).First().state.Zone(victim) == CardZone.Graveyard,
            "responding revival must open Lil-la's destruction trigger");

        var silence = Scenario.Mirror("""
            {"name":"Silence","turn":2,"active":0,"phase":"MP1","seed":137,"players":[
              {"life":8000,"cards":[{"id":36326160,"zone":"Monster"},{"id":73810864,"zone":"Monster"}]},
              {"life":8000,"cards":[{"id":14558128,"zone":"Deck"},
                {"id":49867899,"zone":"BackRow","host":2,"proper":true},
                {"id":82135803,"zone":"Monster","special":true,"proper":true}]}]}
            """, Scripts).State;
        var groups = Reactions(silence, null, gaps);
        Require(groups.Count(r => r.state.MutedForBoard(0) && r.state.MutedForBoard(1)) == 1 &&
            groups.First().state.MutedForBoard(0) && groups.First().state.MutedForBoard(1) &&
            !silence.MutedForBoard(0) && gaps.Count == 0, "Desirae's group choices must respect equipped rating");

        var rock = new DuelState(db);
        int nib = rock.Add(Nibiru, 1, CardZone.Hand);
        for (int i = 0; i < 4; i++)
            Require(rock.Move(rock.Add(i < 2 ? Ki : Lil, 0, CardZone.Hand),
                CardZone.Monster, MoveReason.Summon), "populate summon history");
        Require(Reactions(rock, null).Count == 0, "early Nibiru");
        int fifth = rock.Add(Ash, 0, CardZone.Hand);
        var drop = new ComboPlay { source = fifth, cardId = Ash, kind = PlayKind.Normal, materials = [] };
        var clear = Reactions(rock, drop).Single();
        Require(clear.priority > 0 && clear.state.Zone(nib) == CardZone.Monster &&
            clear.state.Zone(fifth) == CardZone.Graveyard && clear.state.VisibleId(0, rock.Count) == 27204312 &&
            clear.state.Controller(rock.Count) == 0 && rock.SummonCount(0) == 4,
            "fifth summon, tribute and token");
        Require(drop.Replay(rock) && Reactions(rock, null).Single().state.MatchesCheckpoint(clear.state),
            "open main phase before passing");
        rock.BeginPhase(Phase.Battle);
        Require(Reactions(rock, null).Count == 0, "Nibiru outside the main phase");

        var battle = new DuelState(db);
        battle.LoadScenario([
            new Scenario.Entry(Ash, CardZone.Monster, Stance: "Attack", Atk: 10000),
            new Scenario.Entry(Ki, CardZone.Monster, 1, Stance: "Attack"),
            new Scenario.Entry(Lil, CardZone.Monster, 1, Stance: "Attack")
        ], 2, false, 137);
        battle.Add(35487920, 1, CardZone.BackRow); // Live Twin Channel
        battle.BeginPhase(Phase.Battle);
        bool previous = DuelState.OptionalAttackStops;
        try
        {
            DuelState.OptionalAttackStops = true;
            var pass = battle.Fork();
            bool fought = pass.Fight(0, 1, out string detail, out bool certain, out int damage);
            Require(fought && !certain && pass.Life(1) == 0, "pass on Channel must keep lethal unverified");
            var attack = new TurnAction(TurnKind.Attack, 0, 1, Detail: detail, Verified: certain, Damage: damage).Play();
            var stops = Reactions(battle, attack);
            Require(stops.Count == 2 && stops.All(r => r.label.Contains("Channel") && r.state.Life(1) == 8500 &&
                r.state.Life(0) == 7500 && !r.state.Fork().Fight(0, 1, out _, out _)) &&
                stops.Any(r => r.state.Zone(1) == CardZone.Graveyard && r.state.Zone(2) == CardZone.Monster) &&
                stops.Any(r => r.state.Zone(2) == CardZone.Graveyard && r.state.Zone(1) == CardZone.Monster),
                "manual Channel must select the tribute and pay declaration costs once");
            Require(attack.Replay(battle) && battle.MatchesCheckpoint(pass), "manual pass diverged");
        }
        finally { DuelState.OptionalAttackStops = previous; }
    }
}
