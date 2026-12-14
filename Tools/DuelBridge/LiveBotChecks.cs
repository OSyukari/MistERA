using System;
using System.Linq;
using System.Text.Json;
using MistEra.Duels;

internal sealed partial class Program
{
    private static void CheckDamageBot(CardsDB db)
    {
        static void Require(bool ok, string problem)
        {
            if (!ok) throw new InvalidOperationException("Damage Step bot · " + problem);
        }

        static LiveMove Pick(LiveBot bot, DuelState s, int player, int source)
        {
            var offers = Legal(s, player, false).Where(m => m.source == source && m.kind == "activate").ToList();
            Require(offers.Count > 0, $"no effect from slot {source} during {s.CurrentDamageStep}");
            if (!offers.Any(m => s.ReactionAbility(m.play.activation).mandatory))
                offers.Add(new LiveMove("pass", "Pass"));
            var baseline = s.Fork();
            int index = bot.Choose(null, s, player, offers);
            Require(s.MatchesCheckpoint(baseline), "evaluating an offer changed the live battle");
            return offers[index];
        }

        const int Azalea = 98462037, Hayate = 8491308, Raye = 26077387, Patron = 12375297,
            Terminus = 25661743, Engage = 63166095, Baronne = 84815190, CrystalWing = 50954680;
        var s = new DuelState(db);
        int azalea = s.Add(Azalea, 0, CardZone.Monster);
        int foe = s.Add(Baronne, 1, CardZone.Monster);
        s.Add(Engage, 0, CardZone.Graveyard);
        s.BeginPhase(Phase.Battle);
        Require(s.DeclareAttack(azalea, foe) && s.AdvanceDamageStep(), "Azalea declaration");
        var remove = Pick(new LiveBot(), s, 0, azalea);
        Require(remove.kind == "activate" && remove.apply(s) && s.ResolveTop() &&
            s.Zone(foe) == CardZone.Graveyard, "passed over Azalea's removal before losing a battle");

        s = new DuelState(db, 8000, 500);
        azalea = s.Add(Azalea, 0, CardZone.Monster);
        foe = s.Add(Patron, 1, CardZone.Monster);
        s.Add(Engage, 0, CardZone.Graveyard);
        s.BeginPhase(Phase.Battle);
        Require(s.DeclareAttack(azalea, foe) && s.AdvanceDamageStep(), "lethal declaration");
        Require(Pick(new LiveBot(), s, 0, azalea).kind == "pass", "interrupted lethal damage with removal");

        s = new DuelState(db);
        int patron = s.Add(Patron, 1, CardZone.Monster);
        int portal = s.Add(Terminus, 1, CardZone.Graveyard);
        foe = s.Add(Baronne, 0, CardZone.Monster);
        s.BeginPhase(Phase.Battle);
        Require(s.DeclareAttack(foe, patron) && s.AdvanceDamageStep(), "Terminus declaration");
        var intercept = Pick(new LiveBot(), s, 1, portal);
        Require(intercept.kind == "activate" && intercept.apply(s) && s.ResolveTop() &&
            s.Zone(foe) == CardZone.Banished, "missed a defensive Terminus activation");

        s = new DuelState(db);
        int hayate = s.Add(Hayate, 1, CardZone.Monster);
        s.Add(Engage, 1, CardZone.Deck);
        int raye = s.Add(Raye, 1, CardZone.Deck);
        s.BeginPhase(Phase.Battle, true);
        Require(s.DeclareAttack(hayate) && s.AdvanceDamageStep() && s.AdvanceDamageStep() &&
            s.AdvanceDamageStep() && s.AdvanceDamageStep() &&
            s.CurrentDamageStep == DamageStep.AfterCalculation, "Hayate calculation");
        var bot = new LiveBot();
        var send = Pick(bot, s, 1, hayate);
        Require(send.kind == "activate" && send.apply(s) && !s.ResolveTop() && s.PendingChoice,
            "missed Hayate's Graveyard setup");
        var choices = Legal(s, 1, false);
        var choice = choices[bot.Choose(null, s, 1, choices)];
        Require(choice.source == raye && choice.apply(s) && s.Zone(raye) == CardZone.Graveyard,
            "did not keep Hayate's chosen follow-up");

        s = new DuelState(db);
        int wing = s.Add(CrystalWing, 0, CardZone.Monster);
        foe = s.Add(Baronne, 1, CardZone.Monster);
        s.BeginPhase(Phase.Battle);
        Require(s.DeclareAttack(wing, foe) && s.AdvanceDamageStep() && s.AdvanceDamageStep() &&
            s.AdvanceDamageStep() && s.CurrentDamageStep == DamageStep.Calculation, "Crystal Wing calculation");
        var boost = Pick(new LiveBot(), s, 0, wing);
        Require(boost.kind == "activate" && boost.apply(s) && s.ResolveTop() &&
            s.VisibleAttack(0, wing) == 6000, "missed mandatory Crystal Wing activation");
    }

    internal static void CheckLiveBot()
    {
        CheckDamageBot(TwinDeck());
        static void Require(bool ok, string problem)
        {
            if (!ok) throw new InvalidOperationException("Live bot · " + problem);
        }

        // Different decks deliberately force the second bot to use its own
        // analysis. Its partner is in its own deck and the first seat has Ash.
        var scenario = Scenario.Mirror("""
            {"name":"Second seat","seed":137,"turn":1,"phase":"MP1","active":0,"players":[
              {"life":6000,"cards":[{"id":14558128,"zone":"Hand"}]},
              {"life":7300,"cards":[{"id":36326160,"zone":"Hand"},{"id":73810864,"zone":"Deck"},
                {"id":9205574,"zone":"ExtraDeck"}]}]}
            """, Scripts);
        var state = scenario.State.Fork();
        state.BeginPhase(Phase.Main, true);
        var baseline = state.Fork();
        var actor = new LiveBot();
        var opponent = new LiveBot();
        var point = new LivePoint(state);
        LiveMove Pick(LiveBot bot)
        {
            var moves = point.Offers();
            Require(point.actor >= 0 && moves.Count > 0, "expected a live decision");
            int pick = bot.Choose(scenario, point.state, point.actor, moves);
            Require(bot.LastReason is { strategy.Length: > 0, reason.Length: > 0, rule.Length: > 0 },
                "missing explanation for " + moves[pick].kind);
            return moves[pick];
        }
        var normal = Pick(actor);
        Require(normal.kind == "normal" && normal.source == 1 && state.MatchesCheckpoint(baseline),
            "seat two failed to select its own starter or mutated its input");
        Require(actor.LastReason.rule == "search" && actor.LastReason.evaluation.HasValue,
            "opening search lost its policy evidence");
        var lines = actor.LastReason.evaluation.Value.GetProperty("lines");
        Require(lines.GetArrayLength() > 0 && lines[0].GetProperty("rank").GetInt32() == 1 &&
            lines.EnumerateArray().All(l => l.GetProperty("comparison").GetString().Length > 0),
            "missing ranked comparison");
        point = point.After(normal, false);
        var activate = Pick(actor);
        Require(activate.kind == "activate" && activate.source == 1, "missing summon trigger");
        Require(!actor.LastReason.reason.Contains("projected zone was unavailable"),
            "on-field trigger incorrectly described as a placement");
        Require(actor.LastReason.rule == "continuation" && actor.LastReason.evaluation == null,
            "cached trigger should identify the continuation without replaying the search");
        var projected = new DuelState(point.state, TwinDeck());
        Require(projected.ActivePlayer == 0 && projected.Life(0) == 7300 && projected.Life(1) == 6000 &&
            projected.VisibleId(0,0) == 0 && projected.VisibleId(1,0) == 14558128 &&
            projected.SummonCount(0) == 1 && projected.MonsterPosition(1) == 4 - normal.position,
            "rotation changed copy identity, visibility, LP, counters or columns");
        point = point.After(activate, false);
        var ash = Pick(opponent);
        Require(ash.kind == "activate" && ash.source == 0, "first-seat response did not interrupt seat two");
        Require(opponent.LastReason.rule == "response" && opponent.LastReason.replan != null &&
            opponent.LastReason.evaluation.Value.GetProperty("score").GetInt32() == 100 &&
            opponent.LastReason.evaluation.Value.GetProperty("options").EnumerateArray()
                .Any(o => o.GetProperty("source").GetInt32() == ash.source && o.GetProperty("score").GetInt32() == 100),
            "Ash negation did not explain its winning response score and route reset");
        var interrupted = point.After(ash, false);
        Require(interrupted.state.ChainCount == 2 && point.state.ChainCount == 1,
            "response should create a new link and preserve prior state");

        // Pass instead and verify the active seat can finish the planner's
        // selected search without exposing the opponent's hand to discovery.
        point = point.After(point.Offers().Single(m => m.kind == "pass"), false);
        point = point.After(point.Offers().Single(m => m.kind == "resolve"), false);
        var partner = Pick(actor);
        Require(partner.kind == "choice" && partner.pick?.slot == 2, "second-seat partner choice");
        Require(actor.LastReason.rule == "planned-choice","planned partner should follow the selected route");
        point = point.After(partner, false);
        var position = Pick(actor);
        Require(position.kind == "position" && position.source == 2, "second-seat battle position");
        Require(actor.LastReason.rule == "position","missing stance heuristic");
        var fallback = new LiveBot();
        var attacks = point.Offers().Where(m => m.stance == "Attack").ToList();
        Require(attacks.Count > 0 && fallback.Choose(scenario,point.state,point.actor,attacks) == 0 &&
            fallback.LastReason.rule == "fallback", "missing stance must disclose first-option fallback");
        point = point.After(position, false);
        Require(point.state.Controller(2) == 1 && point.state.Zone(2) == CardZone.Monster &&
            point.state.VisibleId(1, 0) == 0 && state.MatchesCheckpoint(baseline),
            "second-seat replay damaged the original position");
        Console.WriteLine("Passed live bot seat rotation, response and choice checks.");
        CheckLiveControl();
        CheckRouteAuthority();
    }

    private static void CheckLiveControl()
    {
        const int Engraver = 60764609, Lacrima = 46640168, Desirae = 82135803;
        const int Sequence = 49867899, Caesar = 79559912;
        static void Require(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("Live control · " + why);
        }
        var db = TwinDeck();
        var graph = new DeckAnalysis(db);
        DeckAnalysis.BoardResult Probe(DuelState board)
        {
            var original = board.Fork();
            var result = graph.EvaluateBoard(board,LiveSetup,LiveExtend,[],2048,live:true);
            Require(board.MatchesCheckpoint(original),"defense probe modified the actual board");
            return result;
        }
        DuelState Equipped(int hostId)
        {
            var board = new DuelState(db);
            int host = board.Add(hostId,0,CardZone.Monster);
            int equip = board.Add(Sequence,0,CardZone.Graveyard);
            Require(board.TryActivate(0,equip,1,target:host) && board.ResolveTop() &&
                board.ProtectedFromTargeting(host),"prepare a protected host");
            return board;
        }
        var idle = Probe(Equipped(Engraver));
        Require(idle.control == 0 && idle.protectedControl == 0,"protection credited an idle body");
        var protectedHost = Equipped(Desirae);
        var dependent = protectedHost.Fork();
        int sharvara = dependent.Add(41165831,0,CardZone.Hand);
        dependent.Add(Engraver,0,CardZone.Graveyard);
        Require(Probe(dependent) is { control: 1, removals: 1, disruptionSources: 1, protectedControl: 2 },
            "Sharvara and the equipped monster it spends share one disruption source");
        dependent.BeginPhase(Phase.End);
        dependent.BeginPhase(Phase.Main,true);
        var responder = new LiveBot();
        LiveMove Reaction(DuelState position, int source)
        {
            var checkpoint = position.Fork();
            var options = Legal(position,0,false).Where(m => m.source == source).ToList();
            Require(options.Count > 0,"reaction fixture had no legal activation");
            options.Add(new LiveMove("pass","Pass"));
            var selected = options[responder.Choose(null,position,0,options)];
            Require(position.MatchesCheckpoint(checkpoint),"reaction changed the real position");
            return selected;
        }
        Require(Reaction(dependent,sharvara).kind == "pass","spent Desirae without an opposing target");
        int threat = dependent.Add(73810864,1,CardZone.Monster);
        var pending = dependent.Fork();
        int search = pending.Add(37582948,1,CardZone.Hand);
        pending.Add(36326160,1,CardZone.Deck);
        Require(pending.TryActivate(1,search,0) && Reaction(pending,sharvara).kind == "pass",
            "counted an uncertain future trigger through an unresolved link");
        var unpaid = new DuelState(db);
        unpaid.Add(Desirae,1,CardZone.Monster);
        int enabler = unpaid.Add(41165831,1,CardZone.Hand);
        unpaid.Add(73810864,0,CardZone.Monster);
        var unpaidMoves = Legal(unpaid,1,false).Where(m => m.source == enabler).ToList();
        Require(unpaidMoves.Count > 0,"unpaid removal fixture has no enabler");
        unpaidMoves.Add(new LiveMove("pass","Pass"));
        Require(unpaidMoves[responder.Choose(null,unpaid,1,unpaidMoves)].kind == "pass",
            "credited a graveyard removal without a LIGHT Fiend payment");
        var extend = Reaction(dependent,sharvara);
        Require(extend.kind == "activate" && extend.target == 0 && extend.apply(dependent) && dependent.ResolveTop(),
            "missed Sharvara into Desirae removal");
        var send = Reaction(dependent,0);
        Require(send.kind == "activate" && send.target == threat && send.apply(dependent) && dependent.ResolveTop() &&
            dependent.Zone(threat) == CardZone.Graveyard,"live Desirae trigger did not complete the removal");
        var active = Probe(protectedHost);
        Require(active.disruptionUnits == 300 && active.control == 1 && active.protectedControl == 1 && active.silences == 1 &&
            active.evidence.Single().targets.Distinct().Count() == 2,
            "protected Link-2 silence must affect two distinct targets in one activation");
        int requiem = protectedHost.Add(2463794,0,CardZone.Graveyard);
        Require(protectedHost.TryActivate(0,requiem,1,target:0) && protectedHost.ResolveTop(),"second equip");
        var three = Probe(protectedHost);
        Require(three.control == 1 && three.protectedControl == 1 &&
            three.evidence.Single().targets.Distinct().Count() == 3,"three targets are one disruption");

        var sunny = new DuelState(db);
        sunny.Add(93672138,0,CardZone.Monster);
        Require(sunny.ReactionReserve(sunny,0,out _) == 0,"Sunny has no revival partner");
        sunny.Add(36326160,0,CardZone.Deck);
        int ki = sunny.Add(9205574,0,CardZone.Monster);
        int lil = sunny.Add(36609519,0,CardZone.Monster);
        var soloRemoval = sunny.Fork();
        Require(soloRemoval.Move(lil,CardZone.Graveyard,MoveReason.Move) &&
            soloRemoval.ReactionReserve(soloRemoval,0,out _) == 300,
            "Sunny can revive Lil-la alone with Ki-sikil already on the field");
        Require(sunny.Move(ki,CardZone.Graveyard,MoveReason.Move) &&
            sunny.Move(lil,CardZone.Graveyard,MoveReason.Move),"prepare paired revival");
        var pair = Probe(sunny);
        Require(sunny.ReactionReserve(sunny,0,out _) == 300,"missing Sunny's live removal reserve");
        var reservedHand = new DuelState(db);
        reservedHand.Add(4731783,0,CardZone.Monster);
        reservedHand.Add(14558128,0,CardZone.Hand);
        Require(reservedHand.ReactionReserve(reservedHand,0,out _) == 300,"A Bao spent a reserved hand trap twice");
        reservedHand.Add(14558128,0,CardZone.Hand);
        reservedHand.Add(10045474,0,CardZone.Hand);
        Require(reservedHand.ReactionReserve(reservedHand,0,out _) == 600,
            "duplicate Ash or blocked Impermanence inflated the forecast");
        var hidden = new DuelState(db);
        int unknown = hidden.Add(14558128,0,CardZone.Deck);
        var afterDraw = hidden.Fork();
        Require(afterDraw.Move(unknown,CardZone.Hand,MoveReason.Move) &&
            afterDraw.ReactionReserve(hidden,0,out _) == 0 && afterDraw.ReactionReserve(afterDraw,0,out _) == 300,
            "a projected draw must be anonymous until the hand is revealed");
        Require(pair.removals == 1 && pair.responseDraws == 1 && pair.responseHandDelta == 1 &&
            pair.control == 0,"paired revival must prove destruction and draw on the same branch");
        var copies = sunny.Fork();
        int second = copies.Add(93672138,0,CardZone.ExtraDeck);
        copies.Add(93672138,1,CardZone.Graveyard);
        Require(Probe(copies).disruptionUnits == 300,"reserve or opposing Sunny diluted the first copy");
        Require(copies.Move(second,CardZone.Graveyard,MoveReason.Move) &&
            Probe(copies) is { disruptionUnits: 150, removals: 1, responseDraws: 1, responseHandDelta: 1 },
            "a second committed Sunny should dilute removal without losing the draw");
        Require(copies.Move(second,CardZone.Deck,MoveReason.Move) && copies.Zone(second) == CardZone.ExtraDeck &&
            Probe(copies).disruptionUnits == 300,"recycled Sunny still counted as spent");
        var solo = new DuelState(db);
        solo.Add(36609519,0,CardZone.Monster);
        int partner = solo.Add(9205574,0,CardZone.Monster);
        solo.Add(36326160,0,CardZone.Deck);
        Require(solo.Move(partner,CardZone.Graveyard,MoveReason.Move),"prepare draw-only partner");
        var drawOnly = Probe(solo);
        Require(drawOnly.responseDraws == 1 && drawOnly.responseHandDelta == 1 &&
            drawOnly.control == 0 && drawOnly.removals == 0,"revival into a draw is a resource only");

        // Both copies can activate individually, but share the name limit.
        var shared = Scenario.Mirror("""
            {"name":"Shared silence","turn":1,"active":0,"phase":"MP1","seed":137,"players":[
              {"life":8000,"cards":[{"id":14558128,"zone":"Deck"},
                {"id":2463794,"zone":"BackRow","host":2,"proper":true},
                {"id":82135803,"zone":"Monster","special":true,"proper":true},
                {"id":2463794,"zone":"BackRow","host":4,"proper":true},
                {"id":82135803,"zone":"Monster","special":true,"proper":true}]},
              {"life":8000,"cards":[{"id":14558128,"zone":"Deck"}]}]}
            """,Scripts);
        var alternatives = shared.Graph.EvaluateBoard(shared.State,LiveSetup,LiveExtend,[],2048,live:true);
        Require(alternatives.control == 1 && alternatives.disruptionUnits == 150,
            "two Desiraes share one name-limited silence");

        // A Bao A Qu can discard Ash for removal, or Ash can answer the deck
        // summon. The same card cannot finance both lines.
        var discard = new DuelState(db);
        discard.Add(4731783,0,CardZone.Monster);
        discard.Add(36326160,0,CardZone.Hand);
        Require(Probe(discard).removals == 1,"missing the one-card removal route");
        discard.Add(60764609,0,CardZone.Graveyard);
        var flexible = Probe(discard);
        Require(flexible.flexibleUses == 1 && flexible.removals == 1 && flexible.control == 0 &&
            flexible.responseHandDelta == -1,"shared revival adds flexibility, with one use and one payment");
        var competing = new DuelState(db);
        competing.Add(4731783,0,CardZone.Monster);
        competing.Add(14558128,0,CardZone.Hand);
        var reserved = Probe(competing);
        Require(reserved.control == 1 && reserved.removals == 0,
            "discarding the only hand trap cannot retain its negation");

        var xyz = new DuelState(db);
        int engraver = xyz.Add(Engraver,0,CardZone.Monster);
        int lacrima = xyz.Add(Lacrima,0,CardZone.Monster);
        int caesar = xyz.Add(Caesar,0,CardZone.ExtraDeck);
        Require(xyz.TrySummon(0,caesar,[engraver,lacrima]),"prepare two-material Caesar");
        Require(Probe(xyz) is { control: 2, disruptionSources: 1, disruptionUnits: 300 },
            "two Caesar uses share one source and contribute 0.70 plus 0.30");
        DeckAnalysis.BoardResult WithTwinsAndAbao(DuelState board, bool spentSecond)
        {
            board.Add(93672138,0,CardZone.Monster);
            board.Add(93672138,0,spentSecond ? CardZone.Graveyard : CardZone.ExtraDeck);
            board.Add(4731783,0,CardZone.Monster);
            board.Add(36326160,0,CardZone.Deck);
            board.Add(37582948,0,CardZone.Hand);
            int k = board.Add(9205574,0,CardZone.Monster);
            int l = board.Add(36609519,0,CardZone.Monster);
            Require(board.Move(k,CardZone.Graveyard,MoveReason.Move) &&
                board.Move(l,CardZone.Graveyard,MoveReason.Move),"prepare Twins on combined board");
            return Probe(board);
        }
        Require(WithTwinsAndAbao(Equipped(Desirae),false) is
            { control: 1, removals: 2, disruptionSources: 3, responseDraws: 1, disruptionUnits: 900 },
            "equipped Desirae, Sunny and A Bao should yield 3.00");
        Require(WithTwinsAndAbao(xyz.Fork(),true) is
            { control: 2, removals: 2, disruptionSources: 3, responseDraws: 1, disruptionUnits: 750 },
            "two-material Caesar, depleted Sunny and A Bao should yield 2.50");
        var independent = xyz.Fork();
        independent.Add(14558128,0,CardZone.Hand);
        Require(Probe(independent) is { control: 3, disruptionSources: 2 },"two detach uses and one separate hand negation");
        independent.Add(14558128,0,CardZone.Hand);
        Require(Probe(independent) is { control: 3, disruptionSources: 2 },"duplicate hand negations share a name limit");
        Require(xyz.Move(engraver,CardZone.Graveyard,MoveReason.Move) &&
            Probe(xyz) is { control: 1, disruptionUnits: 210 },
            "one remaining material must pay for just one negation");
        Require(xyz.Move(lacrima,CardZone.Graveyard,MoveReason.Move) && Probe(xyz).control == 0,
            "no negation without a detach cost");
        Console.WriteLine("Passed live control, protection, shared limit and material capacity checks.");
    }

    private static void CheckRouteAuthority()
    {
        static void Require(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("Route authority · " + why);
        }
        // Replay the actual legal offer indices from 182023_bf792d0aa3ed. Verify
        // the last signature so changes to the fixture cannot silently shift the test.
        int[] prefix = [9,0,5,0,0,0,10,6,10,15,1,10,5,5,0,3,0,0,10,0,0,10,11,5,8,5,0,7,0,3,10,0,0,15,31,2,0,10,0,0,0,2,10];
        var game = StartMatch(DefaultMatch(137),["player","player"],new Opening(true,"p2",684594795));
        static JsonElement View(LiveSession s) => JsonSerializer.SerializeToElement(s.View("regression"));
        for (int i = 0; i < prefix.Length; i++)
        {
            if (i == 36)
            {
                var branch = LiveSession.Restore(View(game).GetProperty("save").Deserialize<DuelSave>());
                branch.SetMode(1,"bot");
                branch.Step(-1,null);
                Require(View(branch).GetProperty("log")[37].GetProperty("bot").GetProperty("rule").GetString() == "plan-pass",
                    "an extra Lacrima burn spent combo material during Yama's chain");
            }
            game.Step(View(game).GetProperty("actor").GetInt32() < 0 ? -1 : prefix[i],null);
        }
        Require(View(game).GetProperty("save").Deserialize<DuelSave>().commands[^1].signature ==
            "F0DB83DE06E77D194859FFCA23887F18DB6E32516A221545F04B35EE07D95020","step 43 replay changed");
        game.SetMode(1,"bot");
        game.Step(-1,null);
        var decision = View(game).GetProperty("log")[44].GetProperty("bot");
        var evidence = decision.GetProperty("evaluation");
        var selected = evidence.GetProperty("lines")[0];
        Require(decision.GetProperty("rule").GetString() == "search" &&
            evidence.GetProperty("policy").GetString() == "Verified combo routes" &&
            selected.GetProperty("actions").GetInt32() > 0 && selected.GetProperty("responses").GetInt32() > 0,
            "step 44 passed over a verified defensive route");
        Console.WriteLine("Step 44 selected " + selected.GetProperty("title").GetString());

        var s = new DuelState(TwinDeck());
        int ki = s.Add(36326160,0,CardZone.Hand);
        s.Add(73810864,0,CardZone.Deck);
        int trap = s.Add(10045474,1,CardZone.Hand);
        Require(Legal(s,0,true).First(m => m.kind == "normal").apply(s),"starter");
        var bot = new LiveBot();
        LiveMove React()
        {
            var offers = Legal(s,1,false).Where(m => m.source == trap).ToList();
            Require(offers.Count > 0,"Impermanence unavailable");
            offers.Add(new LiveMove("pass","Pass"));
            return offers[bot.Choose(null,s,1,offers)];
        }
        Require(React().kind == "pass","spent Impermanence without a threat");
        Require(Legal(s,0,false).Single(m => m.source == ki).apply(s) && React().target == ki,
            "missed the active partner effect");
        var pair = new DuelState(TwinDeck());
        int sunny = pair.Add(93672138,1,CardZone.Monster);
        int other = pair.Add(36326160,1,CardZone.Monster);
        int linkKi = pair.Add(9205574,1,CardZone.Monster);
        int linkLil = pair.Add(36609519,1,CardZone.Monster);
        int imperm = pair.Add(10045474,0,CardZone.Hand);
        Require(pair.Move(linkKi,CardZone.Graveyard,MoveReason.Move) &&
            pair.Move(linkLil,CardZone.Graveyard,MoveReason.Move),"prepare Sunny");
        LiveMove PairResponse(DuelState state)
        {
            var offers = Legal(state,1,false).Where(m => m.source == sunny).ToList();
            Require(offers.Count > 0,"Sunny missing");
            offers.Add(new LiveMove("pass","Pass"));
            return offers[bot.Choose(null,state,1,offers)];
        }
        Require(PairResponse(pair).kind == "pass","spent Sunny without a threat");
        var emptyDeck = pair.Fork();
        emptyDeck.Add(73810864,0,CardZone.Monster);
        Require(PairResponse(emptyDeck).kind == "activate" &&
            bot.LastReason.evaluation.Value.GetProperty("winning").GetProperty("hand").GetInt32() == 0,
            "claimed an unavailable draw or discarded a legal removal without a draw");
        var targets = new DuelState(TwinDeck());
        int bao = targets.Add(4731783,1,CardZone.Monster);
        targets.Add(97651498,1,CardZone.Hand);
        targets.Add(36326160,0,CardZone.Monster);
        int large = targets.Add(79559912,0,CardZone.Monster);
        var options = Legal(targets,1,false).Where(m => m.source == bao).ToList();
        options.Add(new LiveMove("pass","Pass"));
        var remove = options[bot.Choose(null,targets,1,options)];
        Require(remove.kind == "activate" &&
            bot.LastReason.evaluation.Value.GetProperty("winning").GetProperty("cards").GetInt32() == 1 &&
            remove.apply(targets) && !targets.ResolveTop() && targets.PendingChoice,
            "missing mandatory Lurrie revival after A Bao's discard");
        var victims = Legal(targets,1,false);
        Require(victims[bot.Choose(null,targets,1,victims)].source == large,
            "equal removal scores should favor the board with less opposing pressure");
        DuelState Target(int slot)
        {
            var copy = pair.Fork();
            Require(Legal(copy,0,true).First(m => m.source == imperm && m.target == slot).apply(copy),"target");
            return copy;
        }
        Require(PairResponse(Target(other)).kind == "pass","spent Sunny on an unrelated threat");
        var threatened = Target(sunny);
        var reply = PairResponse(threatened);
        Require(reply.kind == "activate" && reply.apply(threatened) && !threatened.ResolveTop() &&
            threatened.PendingChoice,"Sunny failed to escape a direct threat");
        foreach (int link in new[] {linkKi,linkLil})
        {
            var offers = Legal(threatened,1,false);
            int pick = bot.Choose(null,threatened,1,offers);
            Require(offers[pick].source == link && bot.LastReason.rule == "response-choice" &&
                offers[pick].apply(threatened),"lost a tactical revival choice");
        }
        Require(threatened.ChainCount == 1 && threatened.Zone(linkKi) == CardZone.Monster &&
            threatened.Zone(linkLil) == CardZone.Monster,"incomplete paired revival");
        StartMatch(DefaultMatch(137),["player","player"],new Opening(true,"p2",1251825213)).CheckSunnyResponse();
        Console.WriteLine("Passed combo authority, paired trigger and tactical timing checks.");
    }

    private sealed partial class LiveSession
    {
        internal void CheckSunnyResponse()
        {
            // Replay 203528_5252ab4fd340 through the last placement before Sunny.
            int[] prefix = [4,1,0,0,1,5,0,1,0,1,0,1,4,3,2,2,0,0,0,2,4,3,2,2,0,1,0,3,3,20,10,6,2,0,4,0,2,4,2,0,2,
                0,0,2,7,3,2,1,0,0,0,2,4,2,5,2,0,7,0,3,3,0,0,4,8,4,1,4,0,0,5,4,3,0,3,0,1,0,6,5,81,4,7,3,12,
                0,1,1,0,15,0,15,1,0,15,1,15,1,0,15,1,15,1,0,12,8,0,8,12,0,4,4,0,0,0,2,5,0,6,0,2,2];
            foreach (int action in prefix) Step(point.actor < 0 ? -1 : action,null);
            if (commands[^1].signature != "60ABA74E649AB14A1C2ADF0549BA3CED98DA44E9740627615638E19A0377F6BF")
                throw new InvalidOperationException("Sunny reaction fixture changed.");
            int Hand() => Enumerable.Range(0,point.state.Count).Count(i =>
                point.state.Controller(i) == 1 && point.state.Zone(i) == CardZone.Hand);
            int hand = Hand();
            SetMode(1,"bot");
            Step(-1,null);
            var forecast = commands[^1].trace.decision.evaluation.Value.GetProperty("winning");
            if (forecast.GetProperty("cleared").GetInt32() != 1 || forecast.GetProperty("hand").GetInt32() != hand+1)
                throw new InvalidOperationException("Sunny did not foresee both removal and draw.");
            while (index < 134) Step(-1,null);
            var s = point.state;
            if (s.Zone(96) != CardZone.Monster || s.Zone(97) != CardZone.Monster || s.Zone(55) != CardZone.Graveyard ||
                s.Zone(5) != CardZone.Graveyard || Hand() != hand+1 || s.ChainCount != 0)
                throw new InvalidOperationException("Sunny failed to recover both links, destroy Lil-la and draw.");
        }
    }
}
