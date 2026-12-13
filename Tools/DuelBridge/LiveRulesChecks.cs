using System;
using System.Linq;
using MistEra.Duels;

internal sealed partial class Program
{
    private static void CheckLiveRules()
    {
        const int Ki = 36326160, Lil = 73810864, Ash = 14558128, Imperm = 10045474;
        const int Sequence = 49867899, Engraver = 60764609, Lacrima = 46640168;
        static void Require(bool valid, string detail)
        {
            if (!valid) throw new InvalidOperationException("Live rules · " + detail);
        }
        var db = TwinDeck();
        foreach (int player in new[] { 0, 1 })
        {
            int other = 1 - player;
            var s = new DuelState(db);
            int ki = s.Add(Ki, player, CardZone.Hand);
            int lil = s.Add(Lil, player, CardZone.Deck);
            int link = s.Add(9205574, player, CardZone.ExtraDeck);
            int ash = s.Add(Ash, other, CardZone.Hand);
            int trap = s.Add(Imperm, player, CardZone.Hand);
            if (player == 1) s.BeginPhase(Phase.Main, true);
            var original = s.Fork();
            var actions = Legal(s, player, true);
            Require(s.MatchesCheckpoint(original) && actions.Count(m => m.kind == "normal") == 5 &&
                actions.Count(m => m.kind == "set") == 5 &&
                !Legal(s, other, true).Any(m => m.kind == "normal"), "open moves and fork isolation");
            Require(actions.Single(m => m.kind == "set" && m.position == 4).apply(s) && s.Column(trap) == 4,
                "set in requested column");
            Require(Legal(s, player, true).Single(m => m.kind == "normal" && m.position == 2).apply(s) &&
                s.MonsterPosition(ki) == 2 && !s.InDefense(ki), "normal position");
            Require(Legal(s, player, false).Single(m => m.source == ki).apply(s) && s.ChainCount == 1 &&
                s.Zone(lil) == CardZone.Deck && DebugMoves(s, ki).Count == 0, "trigger remains pending");
            var answered = s.Fork();
            Require(Legal(answered, other, false).Single(m => m.source == ash).apply(answered) &&
                answered.ChainCount == 2 && answered.Zone(ash) == CardZone.Graveyard &&
                answered.ResolveTop() && answered.ChainCount == 1 && answered.TopEffectNegated &&
                answered.ResolveTop() && answered.Zone(lil) == CardZone.Deck, "chain response, cost and negation");
            Require(!s.ResolveTop() && s.PendingChoice && Legal(s, other, false).Count == 0, "private decision");
            var before = s.Fork();
            Require(Legal(s, player, false).Single(m => m.source == lil).apply(s) && s.ChainCount == 0 &&
                s.InDefense(lil) && LiveArrivals(before, s).SequenceEqual([lil]), "deck summon");
            var arrival = LivePositions(s, lil);
            int revision = s.Revision(lil);
            Require(arrival.Count == 8 && arrival[0].position == s.MonsterPosition(lil) && arrival[0].stance == "Defense" &&
                arrival.All(m => m.position is >= 0 and < 5 and not 2 && m.zone == "Monster") &&
                !s.ArrivalPosition(lil,false,2) && !s.ArrivalPosition(lil,false,6), "exclude occupied and Extra zones");
            Require(arrival.Single(m => m.position == 4 && m.stance == "Attack").apply(s) && !s.InDefense(lil) &&
                s.MonsterPosition(lil) == 4 && s.Revision(lil) == revision &&
                !Legal(s, player, true).Any(m => m.kind == "stance"), "arrival stance only once");
            var summon = Legal(s, player, true).Single(m => m.source == link && m.position == 6);
            var direct = new LivePoint(s).After(summon,false);
            Require(summon.play.materials.SequenceEqual([ki, lil]) && summon.apply(s) &&
                s.MonsterPosition(link) == 6 && !s.InDefense(link) && !direct.Offers().Any(m => m.kind == "position"),
                "link materials and shared zone");
            var arrows = LivePositions(s,link);
            Require(arrows.Count == 2 && arrows[0].position == 6 && arrows[1].position == 5 &&
                arrows.All(m => m.stance == "Attack") && !s.ArrivalPosition(link,true,5), "Link placement is attack only");
            var revived = s.Fork();
            Require(revived.Move(link,CardZone.Graveyard,MoveReason.Move) &&
                revived.Move(link,CardZone.Monster,MoveReason.Summon), "revive proper Link");
            var mainOnly = LivePositions(revived,link);
            Require(mainOnly.Count == 5 && mainOnly.All(m => m.stance == "Attack" && m.position < 5) &&
                mainOnly.Single(m => m.position == 3).apply(revived) && revived.MonsterPosition(link) == 3,
                "revival does not need arrows");
            var usage = DebugMoves(s, ki).Single(m => m.label == "Reset partner");
            Require(usage.apply(s) && DebugMoves(s, ki).Any(m => m.label == "Mark used · partner"),
                "reset name use");
            Require(DebugMoves(s, ki).Single(m => m.label == "Top of deck").apply(s) &&
                s.Draw(player, 1) && s.Zone(ki) == CardZone.Hand && s.SummonCount(player) == 3, "debug draw order");
        }

        var fusion = new DuelState(db);
        int source = fusion.Add(Sequence, 0, CardZone.Monster);
        int boss = fusion.Add(Lacrima, 0, CardZone.ExtraDeck);
        int smith = fusion.Add(Engraver, 0, CardZone.Graveyard);
        int copy = fusion.Add(Engraver, 0, CardZone.Graveyard);
        Require(Legal(fusion, 0, true).Single(m => m.source == source && m.label.Contains("fusion")).apply(fusion) &&
            !fusion.ResolveTop() && fusion.PendingChoice, "fusion prompt");
        var group = Legal(fusion, 0, false).Single();
        Require(group.pick.Value.group.SequenceEqual([smith,copy]) && group.apply(fusion) &&
            fusion.Zone(boss) == CardZone.Monster && fusion.Zone(smith) == CardZone.Deck, "fusion materials");
        var fusionPlaces = LivePositions(fusion,boss);
        Require(fusionPlaces.Count == 12 && fusionPlaces.All(m => m.position != fusion.MonsterPosition(source)) &&
            fusionPlaces.Single(m => m.position == 5 && m.stance == "Defense").apply(fusion) &&
            fusion.MonsterPosition(boss) == 5 && fusion.InDefense(boss), "effect Fusion permits shared and free main zones");

        var tribute = Scenario.Mirror("""
            {"name":"Dual arrival","turn":2,"active":0,"phase":"MP1","seed":137,"players":[
              {"life":8000,"cards":[{"id":27204311,"zone":"Hand"}]},
              {"life":8000,"summons":5,"cards":[{"id":36326160,"zone":"Monster"}]}]}
            """, Scripts);
        var point = new LivePoint(tribute.State);
        point = point.After(point.Offers().Single(m => m.kind == "activate"),false);
        point = point.After(point.Offers().Single(m => m.kind == "resolve"),false);
        var rock = point.Offers();
        Require(point.actor == 0 && rock.Count == 10 && rock[0].source == 0, "Nibiru controller");
        point = point.After(rock.Single(m => m.position == 4 && m.stance == "Attack"),false);
        var token = point.Offers();
        Require(point.actor == 1 && token.Count == 10 && token[0].source == 2, "token controller");
        point = point.After(token.Single(m => m.position == 4 && m.stance == "Defense"),false);
        Require(point.state.MonsterPosition(0) == 4 && point.state.MonsterPosition(2) == 4 &&
            point.state.InDefense(2) && !point.state.InDefense(0), "distinct players can use the same main column");

        var pair = new DuelState(db);
        int sunny = pair.Add(93672138,0,CardZone.Monster);
        int kiLink = pair.Add(9205574,0,CardZone.Monster);
        int lilLink = pair.Add(36609519,0,CardZone.Monster);
        Require(pair.Move(kiLink,CardZone.Graveyard,MoveReason.Move) &&
            pair.Move(lilLink,CardZone.Graveyard,MoveReason.Move),"prepare paired revival");
        var pairPoint = new LivePoint(pair);
        pairPoint = pairPoint.After(pairPoint.Offers().Single(m => m.source == sunny && m.kind == "activate"), false);
        pairPoint = pairPoint.After(pairPoint.Offers().Single(m => m.kind == "resolve"),false);
        var chooseKi = pairPoint.Offers().Single(m => m.source == kiLink);
        var priorPair = pairPoint.After(chooseKi,false,legacy:true);
        Require(priorPair.Offers().Any(m => m.kind == "choice" && m.source == lilLink),
            "legacy Link arrivals leave old decision sequence intact");
        pairPoint = pairPoint.After(chooseKi,false);
        Require(pairPoint.state.PendingChoice && pairPoint.Offers().All(m => m.kind == "position" && m.stance == "Attack"),
            "pair placement before the next pending choice");
        pairPoint = pairPoint.After(pairPoint.Offers().Single(m => m.position == 3),false);
        pairPoint = pairPoint.After(pairPoint.Offers().Single(m => m.source == lilLink),false);
        var secondLink = pairPoint.Offers();
        var placementBot = new LiveBot();
        Require(placementBot.Choose(null,pairPoint.state,0,secondLink) == 0 &&
            placementBot.LastReason.rule == "link-placement", "forced Link stance and first legal zone");
        Require(secondLink.Count == 4 && secondLink.All(m => m.position is >= 0 and < 5 and not 3 && m.stance == "Attack"),
            "second paired placement respects the first selection");
        pairPoint = pairPoint.After(secondLink.Single(m => m.position == 2),false);
        Require(pairPoint.state.MonsterPosition(kiLink) == 3 && pairPoint.state.MonsterPosition(lilLink) == 2 &&
            pairPoint.state.ChainCount == 0 && pairPoint.state.SummonCount(0) == 2,
            "paired Link arrivals resolve once in selected zones");

        var optional = new DuelState(db);
        int snitch = optional.Add(37582948, 0, CardZone.Hand);
        int kept = optional.Add(Ki, 0, CardZone.Deck);
        Require(Legal(optional, 0, true).Single(m => m.kind == "activate" && m.position == 3).apply(optional) &&
            optional.Column(snitch) == 3 && !optional.ResolveTop() && optional.MaySkip &&
            Legal(optional, 0, false).Single(m => m.pick?.accept == false).apply(optional) &&
            optional.Zone(kept) == CardZone.Deck && optional.ChainCount == 0, "optional search declined");

        var exchange = new DuelState(db);
        int bao = exchange.Add(4731783, 0, CardZone.Monster);
        exchange.Add(Ki, 0, CardZone.Graveyard);
        exchange.Add(Engraver, 0, CardZone.Graveyard);
        int first = exchange.Add(Ash, 0, CardZone.Deck);
        int second = exchange.Add(Imperm, 0, CardZone.Deck);
        exchange.BeginPhase(Phase.Standby);
        Require(Legal(exchange, 0, false).Single(m => m.source == bao && m.label.Contains("exchange")).apply(exchange) &&
            !exchange.ResolveTop() && exchange.Zone(first) == CardZone.Hand &&
            Legal(exchange, 0, false).Single(m => m.source == second).apply(exchange) && exchange.PendingChoice &&
            Legal(exchange, 0, false).Single(m => m.source == first).apply(exchange) && exchange.ChainCount == 0 &&
            exchange.Draw(0, 1) && exchange.Zone(second) == CardZone.Hand, "ordered exchange choices");

        var silence = new DuelState(db);
        int desirae = silence.Add(82135803, 1, CardZone.Monster);
        int equip = silence.Add(Sequence, 1, CardZone.Graveyard);
        int a = silence.Add(Ki, 0, CardZone.Monster);
        int b = silence.Add(Lil, 0, CardZone.Monster);
        Require(DebugMoves(silence,equip).Single(m => m.target == desirae && m.position == 0).apply(silence) &&
            Legal(silence, 1, false).Single(m => m.source == desirae).apply(silence) && !silence.ResolveTop() &&
            Legal(silence, 1, false).Single(m => m.pick.Value.group.SequenceEqual([a,b])).apply(silence) &&
            silence.MutedForBoard(a) && silence.MutedForBoard(b), "equipped silence group");

        var battle = new DuelState(db);
        int attacker = battle.Add(Engraver, 1, CardZone.Monster);
        int defender = battle.Add(Ki, 0, CardZone.Monster);
        battle.BeginPhase(Phase.Battle, true);
        int attack = battle.VisibleAttack(1, attacker).Value;
        Require(Legal(battle, 1, true).Single(m => m.kind == "attack" && m.target == defender).apply(battle) &&
            battle.Life(0) == 8500 && battle.Zone(defender) == CardZone.Monster, "declaration before damage");
        var stopped = battle.Fork();
        Require(stopped.NegateAttack() && CompleteAttack(stopped, attacker, defender).Contains("negated") &&
            stopped.Life(0) == 8500 && !Legal(stopped, 1, true).Any(m => m.kind == "attack"), "attack spent on stop");
        CompleteAttack(battle, attacker, defender);
        Require(battle.Life(0) == 8500 - (attack - 500) && battle.Zone(defender) == CardZone.Graveyard,
            "damage once without repeated tax");
        battle.BeginPhase(Phase.Draw, true);
        StartDraw(battle);
        Require(battle.LiveDeckOut && battle.Life(0) > 0, "deck-out independent of LP");
        Console.WriteLine("Passed live moves, choice ownership, material groups, chain response, debug and combat checks.");
    }
}
