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

                // Rematch in-place keeps session ID, seat modes, and increments matchNumber
                sessions.Rematch(session.Id, new JObject { ["seed"] = 999, ["firstSeat"] = 0, ["paused"] = true });
                Assert(session.MatchNumber == 2, $"Expected MatchNumber 2 after rematch, got {session.MatchNumber}");
                Assert(session.SeatModes[0] == "agent", "Rematch should preserve seat modes.");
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

        public static int RunBench(CardCatalogService catalog, DeckStore decks, string deck0Key, string deck1Key, int count, uint baseSeed)
        {
            var d0 = decks.Get(deck0Key) ?? throw new ArgumentException("Unknown deck0: " + deck0Key);
            var d1 = decks.Get(deck1Key) ?? throw new ArgumentException("Unknown deck1: " + deck1Key);
            var mains = new[] { d0.ExpandMain(), d1.ExpandMain() };
            var extras = new[] { d0.ExpandExtra(), d1.ExpandExtra() };
            var handtrapIds = new HashSet<uint> { 14558127, 97268402, 59438930, 94145021, 42141493, 23434538, 10045474 };

            int w0 = 0, w1 = 0, draws = 0, errors = 0, htWastedT1 = 0, t1Count = 0;
            double totalT1Monsters = 0, totalT1Extra = 0, totalT1Disrupt = 0;

            for (int g = 0; g < count; g++)
            {
                uint seed = baseSeed + (uint)g;
                int firstSeat = g % 2;
                using var host = new OcgDuelHost(seed, mains, extras, firstSeat, true, true);
                host.Level[0] = OcgBotLevel.Medium;
                host.Level[1] = OcgBotLevel.Medium;
                host.TurnSearch.NodeBudget = 500;
                host.TurnSearch.ProbeShortlist = 4;
                host.PlanTimeMs = 600;
                host.ReplanTimeMs = 350;
                host.SeatGoals[0].AddRange(d0.Goals);
                host.SeatGoals[1].AddRange(d1.Goals);

                host.Step();
                bool recordedT1 = false;
                string t1Summary = "";
                int steps = 0;
                while (!host.Finished && steps++ < 400 && host.Duel.Turn <= 12)
                {
                    if (!recordedT1 && firstSeat == 0 && host.Duel.Turn == 2)
                    {
                        recordedT1 = true;
                        t1Count++;
                        host.Board.Read(host.Duel);
                        var pb0 = host.Board.Players[host.SeatToCore(0)];
                        var mons = new List<string>();
                        int extraCount = 0;
                        foreach (var m in pb0.MZone)
                        {
                            if (m == null) continue;
                            mons.Add($"{catalog.CardName(m.Code, "en-us")}({m.Attack})");
                            if ((m.Type & (0x40 | 0x2000 | 0x800000 | 0x4000000)) != 0) extraCount++;
                            if (handtrapIds.Contains(m.Code)) htWastedT1++;
                        }
                        totalT1Monsters += mons.Count;
                        totalT1Extra += extraCount;
                        var probe = OcgDisruptionProbe.Evaluate(host.Duel, host.SeatToCore(0), host.HasPrompt ? host.PromptBytes : null, null, 120);
                        totalT1Disrupt += probe.EffectiveDisruption;
                        t1Summary = $"T1=[{string.Join(", ", mons)}] disrupt={probe.EffectiveDisruption:F2}";
                    }
                    if (!host.Step()) break;
                }

                if (!string.IsNullOrEmpty(host.Error)) errors++;
                if (host.Finished)
                {
                    if (host.Winner == 0) w0++;
                    else if (host.Winner == 1) w1++;
                    else draws++;
                }
                else draws++;

                Console.WriteLine($"  G{g + 1} (seed={seed}, first=S{firstSeat + 1}): winner={(host.Finished ? (host.Winner == 2 ? "Draw" : "S" + (host.Winner + 1)) : "Cap")} T{host.Duel.Turn} LP={host.Board.Players[host.SeatToCore(0)].LP}/{host.Board.Players[host.SeatToCore(1)].LP} {t1Summary}");
            }

            Console.WriteLine($"BENCH SUMMARY ({d0.Name} vs {d1.Name}, {count} games): W={w0} L={w1} D={draws} Err={errors} | T1 avgMon={(t1Count > 0 ? totalT1Monsters / t1Count : 0):F2} avgExtra={(t1Count > 0 ? totalT1Extra / t1Count : 0):F2} avgDisrupt={(t1Count > 0 ? totalT1Disrupt / t1Count : 0):F2} htWasted={htWastedT1}");
            return errors == 0 ? 0 : 1;
        }

        public static int RunGoalBench(CardCatalogService catalog, DeckStore decks, string deckKey, int count, uint baseSeed)
        {
            var deck = decks.Get(deckKey) ?? throw new ArgumentException("Unknown deck: " + deckKey);
            var main = deck.ExpandMain();
            var extra = deck.ExpandExtra();
            var calc = new OcgComboCalculator();

            int fullHits = 0, halfHits = 0, medHits = 0, photonHits = 0, citHits = 0, infHits = 0, rhapsHits = 0;
            double totalRatio = 0, totalDisrupt = 0;

            for (int i = 0; i < count; i++)
            {
                uint seed = baseSeed + (uint)i;
                var opts = new OcgComboOptions
                {
                    MaxRoutes = 6,
                    Width = 10,
                    MaxDepth = 40,
                    NodeBudget = 1600,
                    TimeLimitMs = 3000,
                    Turn = 1,
                    Seed = seed,
                    Goals = deck.Goals,
                    UseDisruptionProbe = true,
                    ProbeShortlist = 6
                };
                var res = calc.CalculateOpening(main, extra, null, opts);
                var best = res.Routes.FirstOrDefault();
                int matched = best?.Goal?.MatchedCount ?? 0;
                int total = best?.Goal?.TotalCount ?? 0;
                double ratio = total > 0 ? (double)matched / total : 0;
                if (best?.Goal?.Complete == true) fullHits++;
                if (ratio >= 0.5) halfHits++;
                totalRatio += ratio;
                double dis = best?.Disruption?.EffectiveDisruption ?? 0;
                totalDisrupt += dis;

                var monIds = best?.EndBoard?.Monsters[0]?.Select(m => m.Code).ToHashSet() ?? new HashSet<uint>();
                var stIds = best?.EndBoard?.BackRow[0]?.Select(m => m.Code).ToHashSet() ?? new HashSet<uint>();
                if (monIds.Contains(4063756)) medHits++;
                if (monIds.Contains(8165596)) photonHits++;
                if (stIds.Contains(37279096)) citHits++;
                if (monIds.Contains(36270527)) infHits++;
                if (stIds.Contains(24092792)) rhapsHits++;

                string mons = best?.EndBoard?.Monsters[0] != null ? string.Join(", ", best.EndBoard.Monsters[0].Select(m => catalog.CardName(m.Code, "en-us"))) : "";
                string sts = best?.EndBoard?.BackRow[0] != null ? string.Join(", ", best.EndBoard.BackRow[0].Select(m => catalog.CardName(m.Code, "en-us"))) : "";
                Console.WriteLine($"  H{i + 1} (seed={seed}): goal={matched}/{total}{(best?.Goal?.Complete == true ? " FULL" : "")} score={best?.Score:F0} disrupt={dis:F2} | M=[{mons}] ST=[{sts}]");
            }
            Console.WriteLine($"GOAL-BENCH ({deck.Name}, {count} hands): Full={fullHits}/{count} >=50%={halfHits}/{count} AvgGoal={totalRatio / count:P0} AvgDisrupt={totalDisrupt / count:F2} | Med={medHits} Photon={photonHits} Cit={citHits} Inf={infHits} Rhaps={rhapsHits}");
            return 0;
        }

        static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception(message);
        }
    }
}
