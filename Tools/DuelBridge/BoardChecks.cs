using System;
using System.Linq;
using System.IO;
using System.Text.Json;

internal sealed partial class Program
{
    private static int CheckBoard()
    {
        CheckLiveBot();
        CheckCombat();
        CheckTurns();
        CheckMirror();
        CheckResponses();
        CheckAutoplay();
        CheckLiveRules();
        CheckLiveSession();
        CheckMatches();
        const string start = """{"name":"Check","description":"Position","deck":"EvilTwin.json","targets":[{"label":"Sunny","card":93672138}],""";
        foreach (string invalid in new[] {
            """ "hand":[36326160,36326160,36326160,36326160]}""",
            """ "hand":[],"prefix":[{"action":"normal","card":36326160}]}""",
            """ "position":{"cards":[],"phase":"End"}}""",
            """ "position":{"cards":[],"spentEffects":["invented"]}}""",
            """ "position":{"cards":[{"id":36326160,"zone":"Monster","position":2},{"id":73810864,"zone":"Monster","position":2}]}}"""
        })
        {
            try { Scenario.Parse(start + invalid, Scripts); }
            catch (Exception e) when (e is ArgumentException or InvalidDataException or JsonException) { continue; }
            throw new InvalidOperationException("Accepted invalid preset " + invalid);
        }
        var opposing = Enumerable.Repeat("""{"id":36326160,"zone":"Monster","player":1}""", 3)
            .Concat(Enumerable.Repeat("""{"id":73810864,"zone":"Monster","player":1}""", 2));
        var full = Scenario.Parse(start + "\"position\":{\"cards\":[" + string.Join(",", opposing) + "]}}", Scripts);
        if (!Search(full).lines.Any(l => l.title == "Pass"))
            throw new InvalidOperationException("Full opposing field lost the pass candidate.");
        Console.WriteLine("Rejected invalid presets and verified full opposing field.");
        int failures = 0;
        foreach (string id in new[] { "ghost", "back-row", "opening", "ash-ki", "ash-crimson", "empty", "tiny", "unavailable", "without-yama" })
        {
            try
            {
                void Require(bool test, string reason)
                {
                    if (!test) throw new InvalidOperationException(reason);
                }
                var scenario = Load(id);
                var report = Search(scenario);
                var initial = JsonSerializer.Serialize(Snapshot(scenario.State, scenario.Unseen));
                bool Note(string phrase) => report.diagnostics.Any(n => n.Contains(phrase));
                Require(!Note("diverged"), string.Join(" ", report.diagnostics));
                Require(report.lines.Any(l => l.title == "Pass"), "Pass missing");
                foreach (var line in report.lines)
                {
                    Require(JsonSerializer.Serialize(line.steps[0].state) == initial, "Changed origin");
                    Require(line.steps.Last().state.phase == "End", "Missing End Phase");
                    foreach (var tile in line.steps.SelectMany(s => s.state.cards).Where(t => t.hidden))
                        Require(tile.name == "Unknown" && tile.slot < 0 && tile.attack == null, "Hidden identity leaked");
                }
                var first = report.lines.First();
                Console.WriteLine($"{id} · {report.lines.Count} lines · {first.title} · {first.summary}");
                foreach (var policy in report.policies)
                    Require(policy.rank.Order().SequenceEqual(Enumerable.Range(0, report.lines.Count)), "Changed candidate set");
                if (id == "back-row")
                {
                    Require(first.met && first.cleared == 1 && first.firstRemoval == 1 && first.replan.SequenceEqual([1]),
                        "Did not clear opposing back row at the trigger window");
                    Require(first.removals.Single().Contains("Face-down") && first.steps[0].state.cards.Any(t =>
                        t.zone == "BackRow" && t.player == 1 && t.hidden), "Revealed hidden target before resolution");
                    Require(report.lines.Any(l => l.met && l.cleared == 0), "Lost comparison without removal");
                }
                else if (id is "ghost" or "opening" or "ash-ki" or "ash-crimson")
                {
                    Require(first.met, string.Join(" ", report.diagnostics));
                    Require(first.steps[^2].state.cards.Any(t => t.pending && t.zone == "Banished" &&
                        first.steps.Last().state.cards.Any(f => f.slot == t.slot && f.zone == "Monster")), "No return");
                    if (id == "ghost")
                    {
                        Require(first.steps.Any(step => step.label.Contains("Snitch") && step.detail.Contains("Frost")), "No Snitch into Frost");
                        Require(first.actions <= 18 && first.responses >= 2 && first.hand.Length == 3 &&
                            first.hand.Contains("Unknown") && first.hand.Any(c => c.Contains("Ash Blossom")) &&
                            first.hand.Any(c => c.Contains("Purulia")), "Lost resources on the draw route");
                        int draw = first.draws.Single();
                        Require(draw <= 7 && first.steps[draw].label.Contains("Ki-sikil") &&
                            first.replan.SequenceEqual([draw]), "Missing early draw decision");
                        int shortRoute = report.policies[1].rank[0];
                        var prior = report.lines[shortRoute];
                        Require(prior.met && prior.actions == 17 && prior.draws.Length == 0 && prior.hand.Length == 2 &&
                            prior.responses == 2 && report.policies[0].reasons[0][shortRoute].Contains("cards kept"),
                            "Policy switch did not explain the original route");
                        Require(Compare(first, first with { draws = [draw + 1] }, false).order < 0,
                            "Earlier draw lost with identical resources");
                        var cached = Search(Load(id), true);
                        var saved = history.Single(h => h.token == cached.token);
                        CheckResolve(saved.scenario, saved.lines[0], draw);
                        var replanned = Search(Resolve(saved.scenario, saved.lines[0], draw));
                        Require(replanned.lines.Any(l => l.met) && replanned.lines.All(l => l.steps[0].state.cards
                            .All(c => c.player != 0 || c.zone != "Hand" || !c.hidden)), "Invalid continuation after draw");
                        Require(JsonSerializer.Serialize(report) == JsonSerializer.Serialize(cached with { token = null }), "Nondeterministic search");
                    }
                    if (id == "opening") Require(first.steps.Last().state.cards.Any(c =>
                        c.player == 0 && c.zone == "Hand" && c.hidden), "Missing unseen draw");
                    if (id.StartsWith("ash-"))
                    {
                        Require(Note("limit spent") && Note("Normal Summon already spent"), "History missing");
                        Require(first.demonstrated.Length >= 2, "Insufficient interruption recovery");
                    }
                }
                else
                {
                    Require(report.lines.All(l => !l.met) && Note("Unfiltered") && Note("unknown within search limits"),
                        "Expected bounded comparison");
                    if (id == "tiny") Require(Note("exhausted its branch budget"), "Budget not reported");
                    if (id == "empty") Require(report.lines.Count == 1, "Unexpected action");
                    if (id == "without-yama") Require(Note("Missing from deck") && report.lines.Any(l => l.satisfied[0]),
                        "Missing alternate route");
                }
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"{id} FAILED · {e}");
                failures++;
            }
        }
        return failures == 0 ? 0 : 1;
    }
}
