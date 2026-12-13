using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

internal sealed partial class Program
{
    private sealed record Segment(string token, List<Step> steps, string pending, string[] choices, string[] notes);
    private sealed class Playback(Scenario start, string mode)
    {
        internal Scenario current = start;
        internal readonly string modeName = mode;
        internal int actions;
        internal ComboLine plan;
        internal Candidate preview;
        internal int index;
        internal List<Reaction> options;
        internal bool open;
    }
    private static readonly Dictionary<string, Playback> paused = new();

    private static Segment StartBot(Scenario scenario, string mode)
    {
        if (mode is not ("manual" or "automatic" or "passive")) throw new ArgumentException("Unknown response mode.");
        return ContinueBot(new Playback(scenario, mode), -1);
    }

    private static Segment Advance(string token, int choice)
    {
        if (token == null || !paused.TryGetValue(token, out var bot))
            throw new ArgumentException("Playback expired. Restart from the setup.");
        if (choice < -1 || choice >= (bot.options?.Count ?? 0)) throw new ArgumentException("Invalid response.");
        paused.Remove(token);
        return ContinueBot(bot, choice);
    }

    // Return a chunk at each new information boundary. Only a server-owned
    // checkpoint can resume, and an interruption discards the entire suffix.
    private static Segment ContinueBot(Playback bot, int choice)
    {
        DuelState.OptionalAttackStops = bot.modeName != "automatic";
        try { return PlaySegment(bot, choice); }
        finally { DuelState.OptionalAttackStops = false; }
    }

    // Channel has two mutually exclusive End Phase recovery options. Prefer
    // a hand recovery when legal, then recycling an Extra Deck monster.
    private static List<Reaction> Recovery(DuelState state, int player)
    {
        var offers = new List<Activation>();
        var results = new List<Reaction>();
        state.CollectActivations(player, offers);
        foreach (var a in offers)
        {
            var effect = state.ReactionAbility(a);
            if (effect.phase != Phase.End || a.target < 0) continue;
            var next = state.Fork();
            if (!next.TryActivate(player, a.source, a.abilityIndex, a.cost, a.target, a.secondTarget) ||
                !next.ResolveTop() || next.PendingChoice || next.ChainCount != 0) continue;
            string label = state.BoardName(state.VisibleId(player, a.source)) + " · " + effect.id +
                " → " + state.BoardName(state.VisibleId(player, a.target));
            results.Add(new Reaction(label, next, next.Zone(a.target) switch {
                CardZone.Hand => 3, CardZone.ExtraDeck => 2, _ => 1 }));
        }
        return results.OrderByDescending(r => r.priority).ToList();
    }

    private static Segment PlaySegment(Playback bot, int choice)
    {
        var steps = new List<Step>();
        var notes = new List<string>();
        Segment Pause(string pending)
        {
            string token = Guid.NewGuid().ToString("N");
            if (paused.Count >= 8) paused.Remove(paused.Keys.First());
            paused.Add(token, bot);
            return new Segment(token, steps, pending, bot.options?.Select(o => o.label).ToArray() ?? [], notes.ToArray());
        }
        var scenario = bot.current;
        var state = scenario.State;
        if (state.CurrentPhase == Phase.End)
        {
            if (choice >= 0)
            {
                var response = bot.options[choice];
                steps.Add(new Step("Opponent responds", response.label, Snapshot(response.state, [])));
            }
            return new Segment(null, steps, null, [], []);
        }
        if (bot.plan == null)
        {
            var report = Search(scenario, true);
            if (report.lines.Count == 0) throw new InvalidOperationException("No replayable route from this position.");
            bot.plan = history.Last().lines[0];
            bot.preview = report.lines[0];
            bot.index = 0;
            if (bot.plan.plays.FirstOrDefault()?.turnAction?.Kind is TurnKind.Battle or TurnKind.SecondMain)
                bot.open = true;
        }
        bool Trigger(int index)
        {
            if (index >= bot.plan.plays.Count) return false;
            var p = bot.plan.plays[index];
            var m = p.turnAction?.Summon ?? p;
            return m.kind == PlayKind.Activate &&
                scenario.Graph[m.cardId].abilities[m.activation.abilityIndex].definition.timing == Timing.Trigger;
        }
        while (!state.Finished && bot.actions < 80)
        {
            bool open = bot.open && !Trigger(bot.index);
            bot.open = false;
            var move = open || bot.index == bot.plan.plays.Count ? null : bot.plan.plays[bot.index];
            var proposed = move == null ? null : bot.preview.steps[bot.index + 1];
            Reaction response = null;
            if (bot.options != null)
            {
                if (choice >= 0) response = bot.options[choice];
                bot.options = null;
            }
            else if (bot.modeName != "passive" && (move != null || open || bot.index == 0))
            {
                var options = Reactions(state, move, notes, !Trigger(bot.index + 1));
                if (options.Count > 0 && bot.modeName == "manual")
                {
                    bot.current = scenario.After(state, scenario.Description, scenario.RevealedDraws);
                    bot.options = options;
                    bot.open = open;
                    return Pause(proposed?.label ?? (open ? "Open response window" : "Enter End Phase"));
                }
                response = options.FirstOrDefault(r => r.priority > 0);
            }
            if (open && response == null && bot.index < bot.plan.plays.Count) continue;
            var before = state;
            state = response?.state ?? before.Fork();
            if (response == null && move == null)
            {
                state.BeginPhase(Phase.End);
                steps.Add(new Step("End Phase", "", Snapshot(state, [])));
                if (Recovery(state, 0).FirstOrDefault() is Reaction own)
                {
                    state = own.state;
                    steps.Add(new Step("End Phase recovery", own.label, Snapshot(state, [])));
                }
                if (bot.modeName != "passive" && Recovery(state, 1) is { Count: > 0 } recoveries)
                {
                    if (bot.modeName == "manual")
                    {
                        bot.options = recoveries;
                        bot.current = scenario.After(state, "End Phase", scenario.RevealedDraws);
                        return Pause("End Phase recovery");
                    }
                    steps.Add(new Step("Opponent responds", recoveries[0].label, Snapshot(recoveries[0].state, [])));
                }
                break;
            }
            if (response == null && !move.Replay(state))
                throw new InvalidOperationException("Playback diverged. Restart from the setup.");
            bot.actions++;
            if (move != null) bot.index++;
            var drawn = Drawn(before, state, move?.turnAction?.Summon ?? move ?? new ComboPlay());
            bool replan = !state.Finished && (response != null || drawn.Length > 0 ||
                Removed(before, state).Length > 0 || move?.turnAction?.Kind == TurnKind.Attack);
            var detail = new List<string>();
            if (response == null && proposed != null) detail.Add(proposed.detail);
            if (response != null) detail.Add("Opponent · " + response.label);
            foreach (int i in drawn) detail.Add("Drew " + state.BoardName(state.VisibleId(0, i)));
            if (replan) detail.Add("Replanning");
            steps.Add(new Step(proposed?.label ?? "Opponent responds", string.Join(" · ", detail), Snapshot(state, [])));
            if (replan)
            {
                bot.current = scenario.After(state, "Resolved action " + bot.actions, scenario.RevealedDraws.Union(drawn).ToArray());
                bot.plan = null;
                bot.preview = null;
                bot.open = response != null;
                return Pause("Replanning");
            }
        }
        if (!state.Finished && state.CurrentPhase != Phase.End) notes.Add("Stopped at the 80-action safety limit.");
        return new Segment(null, steps, null, [], notes.ToArray());
    }

    private static void CheckAutoplay()
    {
        const string fixture = """
        {"name":"Auto","turn":1,"active":0,"phase":"MP1","seed":137,"players":[
          {"life":8000,"cards":[{"id":36326160,"zone":"Hand"},{"id":73810864,"zone":"Deck"},{"id":9205574,"zone":"ExtraDeck"}]},
          {"life":8000,"cards":[{"id":14558128,"zone":"Hand"}]}]}
        """;
        var setup = Scenario.Mirror(fixture, Scripts);
        var bot = StartBot(setup, "manual");
        int ash = Array.FindIndex(bot.choices, x => x.Contains("Ash Blossom"));
        if (ash < 0) throw new InvalidOperationException("Missing Ash response to partner. " + string.Join(", ", bot.steps.Select(s => s.label)));
        var resolved = Advance(bot.token, ash);
        if (resolved.token == null || !resolved.steps.Last().state.cards.Any(c => c.id == 14558128 && c.zone == "Graveyard"))
            throw new InvalidOperationException("Manual interruption did not resolve.");
        var end = Advance(resolved.token, -1);
        if (end.steps.Last().state.phase != "End" ||
            !StartBot(setup, "automatic").steps.Last().detail.Contains("Ash Blossom") ||
            !StartBot(setup, "passive").steps.Last().state.cards.Any(c => c.id == 73810864 && c.zone != "Deck"))
            throw new InvalidOperationException("Incorrect automatic or passive continuation.");
        const string phaseExit = """
        {"name":"Exit","seed":1,"active":0,"phase":"MP1","turn":2,"players":[
          {"life":8000,"summons":5,"normalUsed":true,"cards":[{"id":36326160,"zone":"Monster","stance":"Attack","atk":2400,"fresh":true}]},
          {"life":8000,"cards":[{"id":27204311,"zone":"Hand"}]}]}
        """;
        var exit = StartBot(Scenario.Mirror(phaseExit, Scripts), "manual");
        if (exit.steps.Count != 0 || !exit.choices.Any(c => c.Contains("Nibiru")))
            throw new InvalidOperationException("Missed Nibiru before Battle Phase.");
        const string recovery = """
        {"name":"Channel","seed":1,"active":0,"phase":"MP1","turn":1,"players":[
          {"life":8000,"cards":[{"id":35487920,"zone":"BackRow"},{"id":73810864,"zone":"Graveyard"}]},
          {"life":8000,"cards":[{"id":35487920,"zone":"BackRow"},{"id":36326160,"zone":"Graveyard"}]}]}
        """;
        var ep = StartBot(Scenario.Mirror(recovery, Scripts), "manual");
        int retrieve = Array.FindIndex(ep.choices, c => c.Contains("retrieve"));
        if (retrieve < 0 || Advance(ep.token, retrieve).steps.Last().state.cards.Count(c => c.zone == "Hand") != 2)
            throw new InvalidOperationException("Missed Channel recovery.");
        Console.WriteLine("Passed mirror setup, interruptions, playback and End Phase recovery checks.");
    }
}
