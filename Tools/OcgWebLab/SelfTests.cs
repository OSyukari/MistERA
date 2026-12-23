using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;

namespace OcgWebLab
{
    internal static class SelfTests
    {
        public static int RunAll(CardCatalogService catalog, DeckStore decks, DuelSessionManager sessions)
        {
            int passed = 0, failed = 0;

            void Run(string name, Action test)
            {
                try
                {
                    test();
                    Console.WriteLine($"[PASS] {name}");
                    passed++;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[FAIL] {name}: {ex.Message}");
                    failed++;
                }
            }

            Run("Catalog loads OCG and ERAOCG cards", () =>
            {
                Assert(catalog.Cards.Count > 1000, $"Expected >1000 cards, got {catalog.Cards.Count}");
                Assert(OcgDuelHost.Supports(36326160), "Expected Live☆Twin Ki-sikil (36326160) supported.");
                var eraPlayable = catalog.Cards.Values.Count(c => c.IsEra && c.Supported);
                Assert(eraPlayable > 0, $"Expected playable ERAOCG cards, got {eraPlayable}");
            });

            Run("DeckStore loads OCG and ERAOCG presets with goals", () =>
            {
                var ocg = decks.All.FirstOrDefault(d => d.Category == "OCG" && d.Goals.Count > 0)
                    ?? decks.All.FirstOrDefault(d => d.Category == "OCG");
                Assert(ocg != null, "No OCG deck loaded.");
                var era = decks.All.FirstOrDefault(d => d.Category == "ERAOCG");
                Assert(era != null, "No ERAOCG deck loaded.");

                // Round-trip goals JSON
                var serialized = OcgGoal.WriteGoals(ocg.Goals);
                var reparsed = OcgGoal.ParseGoals(serialized);
                Assert(reparsed.Count == ocg.Goals.Count, "Goal round-trip count mismatch.");
            });

            Run("DuelSession immediate pause, hotswap, agent act, and rewind", () =>
            {
                var ocg = decks.All.FirstOrDefault(d => d.Key.Contains("EvilTwin", StringComparison.OrdinalIgnoreCase))
                    ?? decks.All.First(d => d.Category == "OCG");
                using var session = sessions.Create(new JObject
                {
                    ["deck0"] = ocg.Key,
                    ["deck1"] = ocg.Key,
                    ["mode0"] = "bot:easy",
                    ["mode1"] = "bot:passive",
                    ["firstSeat"] = 0,
                    ["seed"] = 137,
                    ["paused"] = true
                });

                Assert(session.Paused, "Should start paused.");
                int r0 = session.Host.Replies.Count;
                Assert(session.StepOnce(), "Single bot step while paused should advance one action.");
                Assert(session.Host.Replies.Count > r0, "Reply count should increase after StepOnce.");

                // Hotswap seat 0 from bot:easy -> agent
                session.SetSeatMode(0, "agent");
                Assert(!session.Host.Bot[0] && session.SeatModes[0] == "agent", "Seat 0 should be hotswapped to agent.");

                // If seat 0 has prompt, act as agent with comment
                if (session.Host.HasPrompt && session.Host.PromptSeat == 0)
                {
                    var state = session.SerializeState("en-us");
                    var opts = (JArray)state["prompt"]?["options"];
                    if (opts != null && opts.Count > 0)
                    {
                        int before = session.Host.Replies.Count;
                        session.ApplyAction(new JObject
                        {
                            ["optionIndex"] = 0,
                            ["actor"] = "agent",
                            ["comment"] = "SelfTest agent move"
                        }, "en-us");
                        Assert(session.Host.Replies.Count > before, "Agent action did not advance replies.");
                        Assert(session.Notes.Any(n => n.Comment == "SelfTest agent move"), "Agent comment not recorded.");
                    }
                }

                // Rewind back to reply 0
                session.RewindToReply(0);
                Assert(session.Host.Replies.Count == 0, $"Expected 0 replies after rewind, got {session.Host.Replies.Count}");
                Assert(session.Paused, "Rewind should pause immediately.");
            });

            Run("Opening Combo Calculator (OCG EvilTwin + Goals)", () =>
            {
                var ocg = decks.All.FirstOrDefault(d => d.Key.Contains("EvilTwin", StringComparison.OrdinalIgnoreCase))
                    ?? decks.All.First(d => d.Category == "OCG");
                var calc = new OcgComboCalculator();
                var opts = new OcgComboOptions
                {
                    MaxRoutes = 6,
                    Width = 6,
                    NodeBudget = 400,
                    TimeLimitMs = 2000,
                    Turn = 1,
                    Seed = 137,
                    Goals = ocg.Goals
                };
                uint[] hand = ocg.ExpandMain().Take(5).ToArray();
                var res = calc.CalculateOpening(ocg.ExpandMain(), ocg.ExpandExtra(), hand, opts);
                Assert(string.IsNullOrEmpty(res.Error), $"Calculator error: {res.Error}");
                Assert(res.Routes.Count > 0, "Expected at least 1 calculated opening route.");
                Assert(res.RootCandidates.Count > 0, "Expected root candidates for bot-compare.");
            });

            Run("In-Match Combo Calculator & Bot Compare", () =>
            {
                var ocg = decks.All.FirstOrDefault(d => d.Key.Contains("EvilTwin", StringComparison.OrdinalIgnoreCase))
                    ?? decks.All.First(d => d.Category == "OCG");
                using var session = sessions.Create(new JObject
                {
                    ["deck0"] = ocg.Key,
                    ["deck1"] = ocg.Key,
                    ["mode0"] = "agent",
                    ["mode1"] = "bot:passive",
                    ["firstSeat"] = 0,
                    ["seed"] = 137,
                    ["paused"] = true
                });
                var calc = new OcgComboCalculator();
                var res = calc.CalculateFromSave(session.SnapshotSave(), null, new OcgComboOptions
                {
                    MaxRoutes = 6,
                    Width = 6,
                    NodeBudget = 300,
                    TimeLimitMs = 2000,
                    Goals = session.GetSeatGoalsCopy(0)
                });
                Assert(string.IsNullOrEmpty(res.Error), $"In-match calc error: {res.Error}");
                Assert(res.Routes.Count > 0, "Expected in-match routes.");
                Assert(res.RootCandidates.Any(c => c.ChosenByBot), "Expected one root candidate marked ChosenByBot.");
            });

            Run("ERAOCG deck runs cleanly on ocgcore", () =>
            {
                var era = decks.All.FirstOrDefault(d => d.Category == "ERAOCG" &&
                    d.ExpandMain().All(OcgDuelHost.Supports) && d.ExpandExtra().All(OcgDuelHost.Supports));
                Assert(era != null, "No fully-supported ERAOCG preset deck found.");
                using var session = sessions.Create(new JObject
                {
                    ["deck0"] = era.Key,
                    ["deck1"] = era.Key,
                    ["mode0"] = "bot:easy",
                    ["mode1"] = "bot:passive",
                    ["firstSeat"] = 0,
                    ["seed"] = 42,
                    ["paused"] = true
                });
                int steps = 0;
                for (int i = 0; i < 6 && !session.Host.Finished; i++)
                {
                    if (session.StepOnce()) steps++;
                }
                Assert(steps > 0, "ERAOCG duel did not advance any steps.");
                Assert(string.IsNullOrEmpty(session.Host.Error), $"ERAOCG duel error: {session.Host.Error}");
            });

            Console.WriteLine($"SelfTests: {passed} passed, {failed} failed.");
            return failed == 0 ? 0 : 1;
        }

        static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception(message);
        }
    }
}
