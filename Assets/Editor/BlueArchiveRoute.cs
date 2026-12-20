using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

// Replay a fixed five-card opener through normal core prompts. A/N/S/B activate, Normal
// Summon, Special Summon or Set. T takes an optional trigger, P selects card IDs, Y accepts
// a yes/no choice and E ends the turn. A colon selects the aux.Stringid effect index.
internal sealed class BlueArchiveRoute
{
    readonly Queue<string> steps;
    readonly List<string> trace = new List<string>();
    readonly List<string> errors = new List<string>();
    readonly List<uint> picks = new List<uint>();

    BlueArchiveRoute(string route)
    {
        steps = new Queue<string>(route.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static OcgBoard Check(string school, int goal, int[] hand, string route, string followUp = null)
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        string mod = Path.Combine(root, "Mods", "OcgScriptsEra");
        string file = "BlueArchive" + school + ".json";
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        foreach (string cardFile in new[] {
            Path.Combine(mod, "Cards", "ERAOCG_original", file),
            Path.Combine(mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json"),
            Path.Combine(root, "Mods", "OcgScripts", "Cards", "OCG", "SkyStriker.json") })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(cardFile));
        string json = File.ReadAllText(Path.Combine(mod, "Presets", "Decks", "Original", file));
        var preset = JObject.Parse(json);
        var main = OcgBlueArchiveChecks.Expand(preset["main"]);
        var extra = OcgBlueArchiveChecks.Expand(preset["extra"]);
        var top = hand.Select(i => (uint)i).ToArray();
        Assert.AreEqual(5, top.Length);
        var test = new BlueArchiveRoute(route);
        OcgLibrary.ScriptError += test.Error;
        try
        {
            using var host = new OcgDuelHost(6201, new[] { main, main }, new[] { extra, extra },
                0, false, false, topCards: new[] { top, top });
            host.Advance();
            CollectionAssert.AreEquivalent(top, host.Board.Players[0].Hand.Select(c => c.Code));
            test.Play(host, DuelDecks.ReadGoals(json)[goal]);
            if (followUp != null)
            {
                foreach (string step in followUp.Split(' ')) test.steps.Enqueue(step);
                test.Play(host, new DuelDecks.Goal());
            }
            return host.Board;
        }
        finally { OcgLibrary.ScriptError -= test.Error; }
    }

    void Error(IntPtr duel, string text) => errors.Add(text);

    void Play(OcgDuelHost host, DuelDecks.Goal goal)
    {
        for (int n = 0; n < 300; n++)
        {
            var p = host.Prompt;
            string step = steps.Count > 0 ? steps.Peek() : "-";
            trace.Add($"{step} {p.Kind} {p.Card.Code} [{string.Join(",", p.Cards.Select(c => c.Card.Code).Distinct())}] " +
                string.Join(",", p.Activatable.Select(a => $"{a.Card.Code}:{a.Description % 16}")));
            if (host.Finished || host.Retries != 0 || errors.Count != 0)
                Assert.Fail(host.Error + string.Join("\n", errors) + Context());
            if (p.Kind == OcgPromptKind.IdleCommand && steps.Count == 0)
            {
                Assert.IsEmpty(picks, Context());
                foreach (var req in goal.Requirements)
                {
                    var board = host.Board.Players[req.Opponent ? 1 : 0];
                    var zone = Cards(board, req.Zone).Where(c => c != null).ToList();
                    int count = zone.Count(c => c.Code == req.CardId &&
                        (req.Column < 0 || req.Column == c.Sequence) && Matches(c, req.Position));
                    Assert.GreaterOrEqual(count, req.Count, $"{goal.Name} expected {req.CardId} in {req.Zone}, got " +
                        string.Join(",", zone.Select(c => c.Code)) + Context());
                }
                return;
            }
            host.Reply(Respond(p, step));
        }
        Assert.Fail("Route did not settle" + Context());
    }

    string Context() => "\n" + string.Join("\n", trace.Skip(Math.Max(0, trace.Count - 10)));

    static IEnumerable<OcgCardInfo> Cards(OcgPlayerBoard b, CardZone zone) => zone switch
    {
        CardZone.Hand => b.Hand,
        CardZone.Monster => b.MZone,
        CardZone.BackRow => b.SZone,
        CardZone.Graveyard => b.Grave,
        CardZone.Banished => b.Removed,
        CardZone.ExtraDeck => b.Extra,
        _ => throw new ArgumentOutOfRangeException(nameof(zone))
    };

    static bool Matches(OcgCardInfo c, DuelDecks.Position pos) => pos switch
    {
        DuelDecks.Position.Any => true,
        DuelDecks.Position.FaceDown => !c.FaceUp,
        DuelDecks.Position.FaceUp => c.FaceUp,
        DuelDecks.Position.Attack => c.FaceUp && c.Attacking,
        DuelDecks.Position.Defense => c.FaceUp && !c.Attacking,
        _ => false
    };

    OcgReply Respond(OcgPrompt p, string step)
    {
        char op = step[0];
        var parts = step.Substring(1).Split(':');
        uint.TryParse(parts[0], out uint id);
        bool Match(OcgActivation a) => a.Card.Code == id &&
            (parts.Length == 1 || a.Description == id * 16 + uint.Parse(parts[1]));
        switch (p.Kind)
        {
            case OcgPromptKind.IdleCommand:
                Assert.IsEmpty(picks, Context());
                steps.Dequeue();
                if (op == 'E' && p.CanEndPhase) return p.EndPhase();
                int i = op switch
                {
                    'A' => p.Activatable.FindIndex(Match),
                    'N' => p.Summonable.FindIndex(c => c.Code == id),
                    'S' => p.SpSummonable.FindIndex(c => c.Code == id),
                    'B' => p.SSettable.FindIndex(c => c.Code == id),
                    _ => -1
                };
                Assert.GreaterOrEqual(i, 0, "Unavailable " + step + " specials " +
                    string.Join(",", p.SpSummonable.Select(c => c.Code)) + Context());
                return op == 'A' ? p.Activate(i) : op == 'S' ? p.SpSummon(i) :
                    op == 'N' ? p.Summon(i) : p.SetSpellTrap(i);
            case OcgPromptKind.SelectChain:
                int chain = op == 'T' ? p.Activatable.FindIndex(Match) : -1;
                if (chain >= 0) { steps.Dequeue(); return p.Chain(chain); }
                return OcgSimpleBot.Choose(p, 0, 0, null);
            case OcgPromptKind.EffectYesNo:
            case OcgPromptKind.YesNo:
                if (op == 'Y' || op == 'T' && p.Card.Code == id)
                {
                    steps.Dequeue();
                    return p.Yes();
                }
                if (step == "NONE") steps.Dequeue();
                return p.No();
            case OcgPromptKind.SelectUnselect:
            case OcgPromptKind.SelectSum:
            case OcgPromptKind.SelectCard:
                if (picks.Count == 0 && op == 'P')
                {
                    picks.AddRange(parts[0].Split(',').Select(uint.Parse));
                    steps.Dequeue();
                }
                var selected = new List<int>();
                foreach (uint code in picks.ToArray())
                {
                    int index = Enumerable.Range(0, p.Cards.Count)
                        .Where(k => p.Cards[k].Card.Code == code && !selected.Contains(k))
                        .DefaultIfEmpty(-1).First();
                    if (index < 0) continue;
                    picks.Remove(code);
                    if (p.Kind == OcgPromptKind.SelectUnselect) return p.Pick(index);
                    selected.Add(index);
                    if (selected.Count == p.Max) break;
                }
                if (selected.Count > 0) return p.Select(selected);
                break;
        }
        return OcgSimpleBot.Choose(p, 0, 0, null);
    }
}
