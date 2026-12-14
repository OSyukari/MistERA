using System;
using System.IO;
using System.Linq;
using MistEra.Duels;

internal sealed partial class Program
{
    private static void CheckTurns()
    {
        CheckLiveStrategy();
        CheckTurnCombat();
    }

    private static void CheckTurnCombat()
    {
        static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException("Turn planning · " + reason);
        }

        static Report Run(string id)
        {
            var scenario = Load(id);
            var initial = scenario.State.Fork();
            var report = Search(scenario);
            Require(initial.MatchesCheckpoint(scenario.State), id + " mutated its checkpoint");
            Require(!report.diagnostics.Any(n => n.Contains("diverged")), id + " replay diverged");
            Require(report.lines.Count > 0, id + " produced no lines");
            foreach (var line in report.lines)
            {
                var phases = line.steps.Select(s => s.state.phase).Distinct().ToArray();
                Require(phases.SequenceEqual(["MP1", "End"]) || phases.SequenceEqual(["MP1", "BP", "MP2", "End"]) ||
                    phases.SequenceEqual(["MP1", "BP"]) && line.steps[^1].state.life.Contains(0),
                    id + " has an inconsistent phase sequence");
                if (line.lethal) Require(line.steps[^1].state.life[1] == 0 && line.steps[^1].state.phase == "BP",
                    id + " claimed lethal without a terminal battle");
            }
            Console.WriteLine($"{id} · {report.lines.Count} lines · {report.lines[0].combat}");
            return report;
        }

        // The initial position must distinguish ordinary state from a summon
        // performed this turn. A fresh summon cannot be flipped manually.
        const string header = """{"name":"Turn","description":"Battle checks","deck":"EvilTwin.json","targets":[{"label":"Sunny","card":93672138}],""";
        foreach (string entry in new[]
        {
            """{"id":9205574,"zone":"Monster","proper":true,"special":true,"stance":"Defense"}""",
            """{"id":9205574,"zone":"Monster","proper":true,"special":true,"def":500}""",
            """{"id":36326160,"zone":"Monster","fresh":true,"stance":"Defense"}""",
            """{"id":36326160,"zone":"Hand","stance":"Attack"}""",
            """{"id":36326160,"zone":"Monster","stance":"Sideways"}""",
            """{"id":36326160,"zone":"Monster","attacks":6}""",
            """{"id":36326160,"zone":"Monster","atk":-1}""",
            """{"id":36326160,"zone":"Monster","def":100001}""",
            """{"id":36326160,"zone":"Monster","battleDraw":2}""",
            """{"id":37582948,"player":1,"zone":"BackRow","set":true,"stopAttack":true}"""
        })
        {
            try { Scenario.Parse(header + "\"position\":{\"cards\":[" + entry + "]}}", Scripts); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Unsupported battle position accepted " + entry);
        }

        var first = Scenario.Parse(header + """
            "hand":[36326160],"prefix":[
              {"action":"normal","card":36326160},
              {"action":"partner","card":36326160,"choices":[82699999]},
              {"action":"summon","card":6636319,"materials":[36326160]}]}
            """, Scripts).State;
        int Monster(int id) => Enumerable.Range(0, first.Count).Single(i =>
            first.Zone(i) == CardZone.Monster && first.VisibleId(0, i) == id);
        int sweet = Monster(82699999), deal = Monster(6636319);
        Require(first.InDefense(sweet) && !first.InDefense(deal), "Wrong first-turn Special Summon stance");
        Require(!first.ChangeStance(sweet, false) && !first.ChangeStance(deal, true),
            "Allowed illegal stance change after summoning");
        var normal = Load("ghost").State;
        int starter = Enumerable.Range(0, normal.Count).Single(i =>
            normal.Zone(i) == CardZone.Monster && normal.VisibleId(0, i) == 73810864);
        Require(!normal.InDefense(starter) && !normal.ChangeStance(starter, true), "Illegal Normal Summon stance");

        var wall = Run("wall");
        Require(wall.lines.All(line => !line.lethal && line.damage == 0) &&
            wall.lines[0].steps[^1].state.cards.Any(t => t.player == 0 && t.zone == "Monster" && t.stance == "Defense") &&
            wall.lines[0].steps[^1].state.cards.Any(t => t.player == 1 && t.defense == 4000 && t.protectedBattle),
            "The wall must survive and the best line must remain defensive");
        var open = Run("lethal").lines[0];
        Require(open.lethal && open.damage == 1800 && open.steps.Any(s => s.state.phase == "MP1" &&
            s.state.cards.Any(t => t.zone == "Monster" && t.name == "Fiendsmith Engraver" && t.stance == "Attack")),
            "Engraver must enter in Attack Position for direct lethal");
        var clear = Run("remove-wall").lines[0];
        Require(clear.lethal && clear.firstRemoval > 0 && clear.steps[clear.firstRemoval].state.phase == "MP1" &&
            clear.steps[clear.firstRemoval].state.cards.All(t => t.player != 1 || t.zone != "Monster"),
            "Lethal requires removing the battle-protected defender before combat");
        var reward = Run("battle-draw").lines[0];
        Require(!reward.lethal && reward.met && reward.draws.Any(n => reward.steps[n].state.phase == "BP" &&
            reward.replan.Contains(n)) && reward.steps.Any(s => s.state.phase == "MP2" &&
            s.state.cards.Any(t => t.zone == "Monster" && t.name.Contains("Trouble Sunny"))),
            "Lost the battle draw or MP2 extension");
        var stopped = Run("interrupted");
        Require(stopped.lines.All(l => !l.lethal && l.damage == 0) && stopped.lines.Any(l =>
            l.replan.Any(n => l.steps[n].state.phase == "BP" && l.steps[n].state.life[1] == 3000)),
            "The interrupted attack must preserve LP and permit replanning");
        // A possible response before the removal matters even when there are
        // no blockers or hidden cards left at the moment of declaration.
        var uncertain = Scenario.Parse(header + """
            "budget":96,"position":{"turn":2,"opponentLife":1000,"cards":[
              {"id":73810864,"zone":"Monster"},{"id":36326160,"zone":"Monster"},
              {"id":36326160,"zone":"Monster"},{"id":80801743,"player":1,"zone":"BackRow","set":true}]},
            "prefix":[{"action":"summon","card":36609519,"materials":[73810864,36326160]}]}
            """, Scripts);
        var projected = Search(uncertain);
        Require(projected.lines.All(l => !l.lethal) &&
            projected.lines.Any(l => l.cleared == 1 && l.steps[^1].state.life[1] == 0),
            "Unresolved opposing back row must prevent verified lethal even after projected removal");

        // The first hit opens Treat's real graveyard trigger, allowing a second
        // attacker to get past an otherwise stronger monster.
        var chained = Scenario.Parse(header + """
            "budget":96,"position":{"turn":2,"opponentLife":1500,"cards":[
              {"id":9205574,"zone":"Monster","proper":true,"special":true},
              {"id":27204311,"zone":"Monster","stance":"Attack"},
              {"id":81078880,"zone":"Graveyard"},
              {"id":14558128,"zone":"Monster","player":1,"stance":"Attack","atk":100,"protectedBattle":true},
              {"id":27204311,"zone":"Monster","player":1,"stance":"Attack","atk":3500}]}}
            """, Scripts);
        var pass = Join([], chained.State.Fork(), [], new DeckAnalysis.BoardResult());
        var continuations = WholeTurn(chained, [pass], null, null, new());
        Require(continuations.Any(l => l.position.Life(1) == 0 && l.plays.Any(p =>
            p.turnAction?.Kind == TurnKind.Trigger && p.turnAction.Summon.cardId == 81078880 &&
            p.turnAction.Summon.activation.target == 4)), "Lost a damage trigger between attacks");
    }

    private static void CheckMaterialShortcut()
    {
        var scenario = Scenario.Parse("""
            {"name":"Link materials","description":"Use original materials directly","deck":"EvilTwin.json",
             "position":{"turn":1,"cards":[
               {"id":46640168,"zone":"Monster","proper":true,"special":true},
               {"id":82699999,"zone":"Monster"},{"id":60764609,"zone":"Monster"},
               {"id":73810864,"zone":"Monster","player":1},
               {"id":29301450,"zone":"ExtraDeck"},{"id":49867899,"zone":"ExtraDeck"}]},
             "targets":[{"label":"Sequence","card":49867899}]}
            """,Scripts);
        var root = scenario.State;
        var original = root.Fork();
        var link = new DeckAnalysis.ComboPlay { kind = DeckAnalysis.PlayKind.Summon,
            cardId = 29301450, source = 4, materials = [0,1] };
        var sequence = new DeckAnalysis.ComboPlay { kind = DeckAnalysis.PlayKind.Summon,
            cardId = 49867899, source = 5, materials = [2,4] };
        var end = root.Fork();
        if (!link.Replay(end)) throw new InvalidOperationException("Could not summon S:P for shortcut check.");
        var useful = end.Fork();
        var banish = Legal(useful,0,false).First(m => m.source == 4 && m.target == 3).play;
        if (!banish.Replay(useful) || !sequence.Replay(useful) || useful.Zone(3) != CardZone.Banished ||
            Shortcuts(scenario,Join([link,banish,sequence],useful,[],new())).Any())
            throw new InvalidOperationException("A productive banish must survive route optimization.");
        if (!sequence.Replay(end) || Shortcuts(scenario,Join([link,sequence],end,[],new())).Count(l =>
            l.plays.Count == 1 && l.position.Zone(4) == CardZone.ExtraDeck && l.position.Zone(5) == CardZone.Monster) < 2 ||
            !root.MatchesCheckpoint(original))
            throw new InvalidOperationException("Missed direct Sequence summon or changed the starting position.");
    }

    private static void CheckLiveStrategy()
    {
        CheckMaterialShortcut();
        var one = default(Outlook) with { control = 1, sources = 1, disruptionUnits = 300 };
        var spread = one with { sources = 2, removal = 1, disruptionUnits = 600 };
        var caesar = one with { control = 2, repeatNegations = 1 };
        var broad = spread with { sources = 3, removal = 2, disruptionUnits = 900 };
        var depleted = broad with { control = 2, repeatNegations = 1, disruptionUnits = 750 };
        if (broad.disruptionValue != 3 || depleted.disruptionValue != 2.5 ||
            CompareOutlook(broad,depleted).order >= 0 || CompareOutlook(caesar,one).order != 0 ||
            CompareOutlook(caesar,one,false).order != 0)
            throw new InvalidOperationException("Raw uses overrode effective disruption.");
        var early = one with { firstDraw = 2 };
        if (CompareOutlook(one,one with { extraSpent = 1 }).order >= 0 ||
            CompareOutlook(one with { extraSpent = 1, sources = 2, removal = 1 },one).order >= 0)
            throw new InvalidOperationException("Preserve Extra Deck cards on equivalent boards.");
        if (CompareOutlook(early,one with { firstDraw = 5, responseDraws = 1, responseHandDelta = 1 }).order >= 0 ||
            CompareOutlook(early,one with { gained = 1 }).order >= 0 ||
            CompareOutlook(early,spread).order <= 0 || CompareOutlook(early,caesar).order >= 0)
            throw new InvalidOperationException("Draw timing must follow disruptions and precede future resources.");
        if (CompareOutlook(spread,one with { control = 3, repeatNegations = 2, gained = 4, disruptionUnits = 480 }).order >= 0 ||
            CompareOutlook(spread,caesar).order >= 0)
            throw new InvalidOperationException("Independent interruption sources must outrank repeat uses.");
        if (CompareOutlook(one with { control = 2, disruptionUnits = 390 },one with { gained = 4 }).order >= 0 ||
            CompareOutlook(one with { extraTargets = 2 },one).order != 0 ||
            CompareOutlook(one with { gained = 1 },one).order >= 0 ||
            CompareOutlook(one with { gained = 1, spent = 1 },one).order != 0 ||
            CompareOutlook(one with { removal = 1, control = 0, responseHandDelta = 1 },one).order >= 0)
            throw new InvalidOperationException("Disruption uses, coverage or net resources ranked incorrectly.");
        StartMatch(DefaultMatch(137),["idle","bot"],new Opening(true,"p2",32724635)).CheckControlOpening();
        StartMatch(DefaultMatch(137),["idle","bot"],new Opening(true,"p2",759334737)).CheckControlOpening();
        StartMatch(DefaultMatch(137),["player","player"],new Opening(true,"p2",1299262786)).CheckSummonFork();
        StartMatch(DefaultMatch(137),["idle","bot"],new Opening(true,"p2",1299262786)).CheckControlOpening();
        var game = StartMatch(DefaultMatch(137),["idle","bot"],new Opening(true,"p2",1689873703));
        game.CheckControlOpening();
        StartMatch(DefaultMatch(137),["player","player"],new Opening(true,"p2",1689873703)).CheckCompletedRoute();
        StartMatch(DefaultMatch(137),["idle","bot"],new Opening(true,"p2",1480142188)).CheckControlOpening();
        var burn = Scenario.Parse("""
            {"name":"Effect lethal","description":"Live effect damage","deck":"EvilTwin.json","budget":64,
             "position":{"turn":2,"opponentLife":1200,"cards":[
               {"id":46640168,"zone":"Monster","proper":true,"special":true},
               {"id":60764609,"zone":"Graveyard"}]},
             "targets":[{"label":"Lacrima","card":46640168}]}
            """,Scripts);
        int fusion = Enumerable.Range(0,burn.State.Count).Single(i => burn.State.Zone(i) == CardZone.Monster);
        if (!burn.State.Move(fusion,CardZone.Graveyard,MoveReason.Move))
            throw new InvalidOperationException("Failed to prepare burn trigger.");
        var effect = Search(burn,false,_ => {}).lines[0];
        if (!effect.lethal || effect.damage != 1200 || effect.actions != 1)
            throw new InvalidOperationException("Missed immediate effect lethal. " + effect.summary);
        var lethal = Search(Load("lethal"),false,_ => {}).lines[0];
        if (!lethal.lethal || lethal.damage != 1800)
            throw new InvalidOperationException("Live strategy missed verified lethal.");
        var hidden = Load("lethal");
        hidden.State.Add(36326160,1,CardZone.Hand);
        var uncertain = Search(hidden,false,_ => {}).lines[0];
        if (uncertain.lethal || uncertain.damage != 1800 || !uncertain.combat.Contains("unverified"))
            throw new InvalidOperationException("Hidden opposing cards must preserve projected damage without proving lethal.");
        var damage = Search(Load("battle-draw"),false,_ => {}).lines[0];
        var planned = damage with { incumbent = true, outlook = one with { control = 0, removal = 1 } };
        var shorter = damage with { steps = [damage.steps[0],damage.steps[^1]], outlook = one };
        var equivalent = shorter with { outlook = planned.outlook };
        equivalent.shorterEquivalent = equivalent.ShorterEquivalentOf(planned);
        if (!equivalent.shorterEquivalent || CompareRoutes(equivalent,planned).order >= 0 ||
            shorter.ShorterEquivalentOf(planned))
            throw new InvalidOperationException("Prefer fewer steps to the same verified end state.");
        if (CompareRoutes(planned,shorter).order >= 0 || CompareRoutes(shorter,planned).order <= 0 ||
            CompareRoutes(shorter with { outlook = one with { gained = 1 } },planned).order >= 0)
            throw new InvalidOperationException("A summon switch requires a meaningful improvement.");
        if (damage.damage <= 0 || damage.damage != damage.steps[0].state.life[1] - damage.steps[^1].state.life[1])
            throw new InvalidOperationException("Live damage must reflect replayed opposing LP.");
        Console.WriteLine("Passed live lethal and damage checks.");
    }

    internal sealed partial class LiveBot
    {
        internal static LiveBot WithFixtureRoute(int currentTurn, params DeckAnalysis.ComboPlay[] plays) =>
            new() { turn = currentTurn, route = plays };
    }

    private sealed partial class LiveSession
    {
        internal void CheckSummonFork()
        {
            // Reproduce 193750_49ba0b831bd6 even if the new planner changes the opening.
            int[] prefix = [20,0,1,0,0,0,1,21,2,16,1,0,0,0,1,19,2,16,1,0,1,0,1,1,18,2,16,1,0,2,0,1,0,2,2,1,0,1,
                20,1,10,1,0,0,2,1,13,1,0,1,0,1,0,0,1,27,2,15,1,0,0,0,1,25,1,22,1,0,6,0,1];
            foreach (int action in prefix) Step(point.actor < 0 ? -1 : action,null);
            var sunny = moves[19].play;
            Step(19,null,"D58788CE93D77EA27C6C390BAF2286904FFE7D4FDC7C41C20514F934CEBE85C2");
            Step(1,null);
            var equip = moves[16].play;
            Step(16,null,"73409E82FC1588330AE58E8377C7D503796D2133C71E12777CCA44E3C66A35EC");
            Seek(prefix.Length);
            SetMode(0,"idle");
            SetMode(1,"bot");
            bots[1] = LiveBot.WithFixtureRoute(point.state.Turn,sunny,equip);
            Step(-1,null);
            var lines = commands[^1].trace.decision.evaluation.Value.GetProperty("lines");
            var prior = lines.EnumerateArray().Single(l => l.GetProperty("incumbent").GetBoolean());
            var best = lines[0].GetProperty("outlook");
            if (prior.GetProperty("outlook").GetProperty("sources").GetInt32() != 2 ||
                best.GetProperty("sources").GetInt32() != 3 || best.GetProperty("responseDraws").GetInt32() != 1 ||
                !lines[0].GetProperty("opening").GetString().Contains("A Bao A Qu"))
                throw new InvalidOperationException("Step 72 must switch from Sunny to A Bao A Qu and recover Sunny.");
            CheckControlOpening();
        }

        internal void CheckCompletedRoute()
        {
            // The live opening can now make Sunny before the original step 107.
            // Replay the old route to test that exact post-Caesar decision too.
            int[] prefix = [16,0,6,2,0,0,0,2,11,15,3,6,12,6,2,0,0,0,2,11,20,3,11,7,6,2,0,0,0,2,11,9,3,6,9,6,
                2,0,1,0,0,11,2,0,2,11,14,3,6,9,1,2,0,2,0,1,0,2,2,11,26,12,6,15,6,2,0,0,0,0,6,2,0,0,0,2,11,
                14,2,11,17,2,6,11,6,2,0,12,0,4,11,2,0,0,2,16,9,16,2,0,0,2,21,70,2,16];
            foreach (int action in prefix) Step(point.actor < 0 ? -1 : action,null);
            if (commands[^2].signature != "1F084DB617D888E04E1631181BDBAC0C4700DAA9E81FDEAAA6F7583F56D4367A" ||
                commands[^1].signature != "F0DB83DE06E77D194859FFCA23887F18DB6E32516A221545F04B35EE07D95020")
                throw new InvalidOperationException("Post-Caesar fixture changed.");
            SetMode(0,"idle");
            SetMode(1,"bot");
            bots[1] = LiveBot.WithFixtureRoute(point.state.Turn);
            CheckControlOpening(requireExtension:true);
        }

        internal void CheckControlOpening(bool requireExtension = false)
        {
            bool extended = false, stopped = false;
            bool earlyDraw = false, replannedAfterDraw = false;
            bool refreshedSummon = false;
            while (point.state.Turn == 1 && index < 240)
            {
                Step(-1,null);
                var reason = commands[^1].trace?.decision;
                if (reason?.evaluation is System.Text.Json.JsonElement evaluation &&
                    evaluation.TryGetProperty("lines",out var lines) && lines.GetArrayLength() > 0)
                {
                    if (origin.Seed == 32724635 && index == 20)
                    {
                        var prior = lines.EnumerateArray().Single(l => l.GetProperty("incumbent").GetBoolean());
                        refreshedSummon = !lines[0].GetProperty("incumbent").GetBoolean() &&
                            lines[0].GetProperty("opening").GetString() == prior.GetProperty("opening").GetString() &&
                            lines[0].GetProperty("outlook").GetProperty("firstDraw").GetInt32() == 6 &&
                            prior.GetProperty("outlook").GetProperty("firstDraw").GetInt32() == 0;
                    }
                    if (origin.Seed == 759334737)
                    {
                        // The earlier draw now changes the opening before the old step 15.
                        if (index == 1) earlyDraw = lines[0].GetProperty("outlook").GetProperty("firstDraw").GetInt32() == 9;
                        if (reason.replan?.Contains("Projected draw invalidated") == true) replannedAfterDraw = true;
                    }
                    if (reason.replan?.StartsWith("Completed route.",StringComparison.Ordinal) == true)
                    {
                        var best = lines[0].GetProperty("outlook");
                        var pass = lines.EnumerateArray().Single(l => l.GetProperty("actions").GetInt32() == 0)
                            .GetProperty("outlook");
                        if (reason.rule == "search" && best.GetProperty("uses").GetInt32() == 4 &&
                            best.GetProperty("sources").GetInt32() == 3 &&
                            pass.GetProperty("sources").GetInt32() == 3 && pass.GetProperty("uses").GetInt32() == 4 &&
                            best.GetProperty("responseDraws").GetInt32() == 1 &&
                            best.GetProperty("resourceValue").GetInt32() > pass.GetProperty("resourceValue").GetInt32())
                            extended = true;
                        stopped = reason.rule == "plan-end" && lines[0].GetProperty("actions").GetInt32() == 0;
                        if (stopped && origin.Seed == 1480142188 && best.GetProperty("sources").GetInt32() < 2)
                            throw new InvalidOperationException("Opening passed with fewer than two interruption sources.");
                    }
                    Console.WriteLine($"Seed {origin.Seed} step {index} · {lines[0].GetProperty("title")} · {lines[0].GetProperty("outlook")}");
                    foreach (var alternative in lines.EnumerateArray().Skip(1).Take(5))
                        Console.WriteLine($"  {alternative.GetProperty("outlook").GetProperty("uses")} uses · {alternative.GetProperty("title")}");
                }
            }
            var state = point.state;
            var field = Enumerable.Range(0,state.Count).Where(i => state.Controller(i) == 1 &&
                state.Zone(i) is CardZone.Monster or CardZone.BackRow).ToArray();
            Console.WriteLine($"Seed {origin.Seed} actual field · " + string.Join(" + ",field.Select(i => state.ScenarioCard(i).name)));
            bool HasMonster(int id) => field.Any(i => state.Zone(i) == CardZone.Monster && state.ScenarioCard(i).id == id);
            bool Preserved(int id) => Enumerable.Range(0,state.Count).Any(i => state.Owner(i) == 1 &&
                state.ScenarioCard(i).id == id && state.Zone(i) == CardZone.ExtraDeck);
            bool equippedDesirae = field.Any(i => state.ScenarioCard(i).id == 82135803 && state.ProtectedFromTargeting(i));
            if (origin.Seed == 32724635 && (!refreshedSummon || !HasMonster(4731783) || !equippedDesirae ||
                !HasMonster(93672138) || !Preserved(93672138) || !Preserved(29301450)))
                throw new InvalidOperationException("Expected an earlier draw, A Bao A Qu, equipped Desirae and Sunny with spare Sunny and S:P preserved.");
            if (origin.Seed == 759334737 && (!earlyDraw || !replannedAfterDraw || !HasMonster(93672138) ||
                !HasMonster(4731783) || !HasMonster(79559912)))
                throw new InvalidOperationException("Expected an early draw and replan into Sunny, A Bao A Qu and Caesar.");
            if (origin.Seed == 1299262786 && (!HasMonster(93672138) || !HasMonster(4731783) ||
                !field.Any(i => state.ScenarioCard(i).id == 82135803 && state.ProtectedFromTargeting(i))))
                throw new InvalidOperationException("Expected revived Sunny, returning A Bao A Qu and equipped Desirae.");
            if (origin.Seed == 1689873703 && !requireExtension && (!stopped || !equippedDesirae ||
                !HasMonster(93672138) || !HasMonster(4731783) || !Preserved(93672138)))
                throw new InvalidOperationException("Expected Sunny, equipped Desirae and A Bao with a spare Sunny, then pass.");
            if (origin.Seed == 1689873703 && requireExtension && (!extended || !stopped ||
                !HasMonster(93672138) || !HasMonster(4731783) || !HasMonster(79559912)))
                throw new InvalidOperationException("Expected a verified Sunny extension alongside A Bao A Qu and Caesar, then pass.");
            if (state.Turn != 2 || !field.Any(i =>
                state.ScenarioCard(i).id == 82135803 && state.ProtectedFromTargeting(i) ||
                state.ScenarioCard(i).id == 79559912 && Enumerable.Range(0,state.Count).Any(j => state.AttachedTo(j) == i)))
                throw new InvalidOperationException("Opening missed both equipped Desirae and material-backed Caesar.");
        }
    }
}
