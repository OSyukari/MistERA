using System;
using System.Linq;
using MistEra.Duels;

internal sealed partial class Program
{
    private static void CheckOcgChoices(CardsDB db)
    {
        var s = new DuelState(db);
        int raye = s.Add(26077387, 0, CardZone.Monster);
        int ace = s.Add(63288573, 0, CardZone.ExtraDeck);
        if (!s.TryActivate(0, raye, 0, raye) || !s.ResolveTop(ace) ||
            !LivePositions(s, ace).Select(m => m.position).Order().SequenceEqual(new[] { 5, 6 }))
            throw new InvalidOperationException("Raye must deploy into a shared monster zone.");

        s = new DuelState(db);
        int droplet = s.Add(24299458, 0, CardZone.Hand);
        s.Add(26077387, 0, CardZone.Hand);
        s.Add(37351133, 0, CardZone.Hand);
        s.Add(26077387, 1, CardZone.Monster);
        s.Add(37351133, 1, CardZone.Monster);
        var pair = Legal(s, 0, true).First(m => m.source == droplet && m.play?.activation.costs?.Length == 2);
        if (!pair.apply(s) || s.ResolveTop() || !s.PendingChoice || !LiveChoices(s, 0).Single().apply(s) || s.PendingChoice)
            throw new InvalidOperationException("Droplet must resolve with two distinct selections.");
    }

    private static void CheckDamageFlow(CardsDB db)
    {
        static LivePoint Step(LivePoint point, string kind) =>
            point.After(point.Offers().Single(m => m.kind == kind), false);

        var s = new DuelState(db);
        int azalea = s.Add(98462037, 0, CardZone.Monster);
        int spell = s.Add(63166095, 0, CardZone.Graveyard);
        int target = s.Add(26077387, 1, CardZone.Monster);
        s.BeginPhase(Phase.Main, true);
        s.BeginPhase(Phase.Battle, true);
        var start = Step(Step(new LivePoint(s), "attack"), "damage");
        var optional = start.Offers();
        if (start.TimingPass(optional) < 0 || !start.TimingAuto(optional))
            throw new InvalidOperationException("Auto must show Azalea's Damage Step trigger.");
        var passed = Step(Step(start, "pass"), "damage");
        var used = Step(Step(Step(start, "activate"), "resolve"), "damage");
        if (start.state.CurrentDamageStep != DamageStep.Start || start.state.Zone(spell) != CardZone.Graveyard ||
            !passed.Settled || passed.state.Zone(azalea) != CardZone.Graveyard ||
            passed.state.Zone(target) != CardZone.Graveyard || !used.Settled ||
            used.state.Zone(azalea) != CardZone.Monster || used.state.Zone(spell) != CardZone.Banished ||
            used.state.Zone(target) != CardZone.Graveyard || used.Offers().Any(m => m.kind == "attack"))
            throw new InvalidOperationException("Live Azalea branches must finish independently.");

        s = new DuelState(db);
        s.Add(8491308, 0, CardZone.Monster);
        int send = s.Add(63166095, 0, CardZone.Deck);
        s.BeginPhase(Phase.Main, true);
        s.BeginPhase(Phase.Battle, true);
        var after = Step(Step(new LivePoint(s), "attack"), "damage");
        var done = Step(Step(Step(Step(after, "activate"), "resolve"), "choice"), "damage");
        if (after.state.CurrentDamageStep != DamageStep.AfterCalculation || after.state.Life(1) != 6500 ||
            !done.Settled || done.state.Life(1) != 6500 || done.state.Zone(send) != CardZone.Graveyard)
            throw new InvalidOperationException("Live Hayate must resume after selection without repeating damage.");
    }

    private static void CheckArchetypeChoices(CardsDB db)
    {
        var borrowed = new DuelState(db);
        int returned = borrowed.Add(26077387, 1, CardZone.Graveyard);
        borrowed.Add(43262273, 0, CardZone.BackRow, false);
        borrowed.Add(49036338, 0, CardZone.Hand);
        if (!borrowed.Move(returned, CardZone.Monster, MoveReason.Summon, 0) ||
            !borrowed.Move(returned, CardZone.Hand, MoveReason.Move) ||
            !borrowed.PromptOnTiming(0, false, Legal(borrowed, 0, false)))
            throw new InvalidOperationException("Appointer must see the player receiving the returned card.");

        var s = new DuelState(db);
        int opening = s.Add(36637374, 1, CardZone.Graveyard);
        int victim = s.Add(87746184, 1, CardZone.Monster);
        int foe = s.Add(84815190, 0, CardZone.Monster);
        var p = new LivePoint(s);
        p = p.After(p.Offers().Single(m => m.kind == "activate" && m.source == foe && m.target == victim), false);
        for (int i = 0; i < 2 && p.Offers().Any(m => m.kind == "pass"); i++)
            p = p.After(p.Offers().Single(m => m.kind == "pass"), false);
        p = p.After(p.Offers().Single(m => m.kind == "resolve"), false);
        var choices = p.Offers();
        if (p.actor != 1 || choices.Count != 2 || !p.state.PendingOpening)
            throw new InvalidOperationException("Opening must offer protection to the Fusion's controller.");
        var protect = p.After(choices.Single(m => m.pick?.slot == opening), false);
        var decline = p.After(choices.Single(m => m.pick?.accept == false), false);
        if (protect.state.Zone(victim) != CardZone.Monster || protect.state.Zone(opening) != CardZone.Banished ||
            decline.state.Zone(victim) != CardZone.Graveyard || decline.state.Zone(opening) != CardZone.Graveyard)
            throw new InvalidOperationException("Opening must resume the interrupted operation independently.");

        s = new DuelState(db);
        int spell = s.Add(94845588, 0, CardZone.Hand);
        s.Add(66328392, 0, CardZone.Hand);
        s.Add(3496543, 0, CardZone.Hand);
        int boss = s.Add(46174776, 0, CardZone.ExtraDeck);
        if (!s.TryActivate(0, spell, 0) || s.ResolveTop()) throw new InvalidOperationException("Hallowed prompt");
        var select = LiveChoices(s, 0).Single();
        if (select.pick?.group?.Length != 2 || !select.apply(s) || s.Zone(boss) != CardZone.Monster)
            throw new InvalidOperationException("Hallowed needs both cards at resolution.");

        s = new DuelState(db);
        int silvy = s.Add(98385955, 0, CardZone.Monster);
        int astellar = s.Add(25592142, 0, CardZone.Monster);
        int silvera = s.Add(41924516, 0, CardZone.ExtraDeck);
        int hidden = s.Add(26077387, 1, CardZone.Monster);
        if (!s.TrySummon(0, silvera, [silvy, astellar]) || !s.TryActivate(0, silvera, 0) || !s.ResolveTop())
            throw new InvalidOperationException("Silvera flip failed");
        s.BeginPhase(Phase.Main, true);
        if (!Legal(s, 1, true).Single(m => m.kind == "stance" && m.source == hidden).apply(s) ||
            s.VisibleId(0, hidden) != 26077387 || s.InDefense(hidden))
            throw new InvalidOperationException("A surviving face-down monster must be able to Flip Summon.");
    }

    private static void CheckLiveRules()
    {
        const int Ki = 36326160, Lil = 73810864, Ash = 14558128, Imperm = 10045474;
        const int Sequence = 49867899, Engraver = 60764609, Lacrima = 46640168;
        static void Require(bool valid, string detail)
        {
            if (!valid) throw new InvalidOperationException("Live rules · " + detail);
        }
        var db = TwinDeck();
        CheckOcgChoices(db);
        CheckDamageFlow(db);
        CheckArchetypeChoices(db);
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
