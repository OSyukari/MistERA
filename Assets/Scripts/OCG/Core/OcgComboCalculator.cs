using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MistEra.Duels.Ocg
{
    public sealed class OcgScoreBreakdown
    {
        public double Total;
        public double WinLoss;
        public double LpDiff;
        public double OwnField;
        public double OppField;
        public double Battle;           // score for the damage the board can still deal this turn
        public int Damage;              // that damage
        public double OwnHand;
        public double HandTraps;        // the part of OwnHand for hand traps kept
        public double Reserve;          // Extra Deck monsters saved until their arrival has something to hit
        public double OppHand;
        public double OwnGrave;
        public double GoalBonus;
        public double HintBonus;
        public double DisruptionBonus;
        public double EffectiveDisruption;
        public int DisruptionSources;
        public string GoalName;
        public bool GoalComplete;
        public int GoalMatched;
        public int GoalTotal;
    }

    public sealed class OcgComboOptions
    {
        public int MaxRoutes = 12;
        public int Width = 10;
        public int MaxDepth = 40;
        public int NodeBudget = 2500;
        public int MaxPromptsPerStep = 300;
        public int MaxVariants = 4;            // card sets (materials, costs) tried per action
        public long TimeLimitMs = 4000;
        public bool MaskHidden = true;
        public bool UseDisruptionProbe = true;
        public int ProbeShortlist = 10;
        public int Turn = 1;
        public uint Seed = 137;
        public IReadOnlyList<OcgGoal> Goals;
    }

    public sealed class OcgComboStep
    {
        public int Turn;
        public int Phase;
        public OcgPromptKind PromptKind;
        public string ActionKind = "";
        public uint CardCode;
        public uint Description;
        public string Label = "";
        public OcgReply Reply;
    }

    public sealed class OcgBoardCardSummary
    {
        public uint Code;
        public uint CurrentCode;
        public int Zone;      // OcgLocation
        public int Sequence;
        public byte Position;
        public int Attack;
        public int Defense;
        public List<uint> Overlay;
    }

    public sealed class OcgBoardSummary
    {
        public int Turn;
        public int Phase;
        public int[] LP = new int[2];
        public List<OcgBoardCardSummary>[] Monsters = { new List<OcgBoardCardSummary>(), new List<OcgBoardCardSummary>() };
        public List<OcgBoardCardSummary>[] BackRow = { new List<OcgBoardCardSummary>(), new List<OcgBoardCardSummary>() };
        public List<uint>[] Hand = { new List<uint>(), new List<uint>() };
        public List<uint>[] Grave = { new List<uint>(), new List<uint>() };
        public List<uint>[] Removed = { new List<uint>(), new List<uint>() };

        public static OcgBoardSummary Capture(OcgBoard board, int viewerCorePlayer)
        {
            var s = new OcgBoardSummary { Turn = board.Turn, Phase = board.Phase };
            for (int side = 0; side < 2; side++)
            {
                int cp = side == 0 ? viewerCorePlayer : 1 - viewerCorePlayer;
                var p = board.Players[cp];
                s.LP[side] = p.LP;
                for (int i = 0; i < p.MZone.Length; i++)
                {
                    var c = p.MZone[i];
                    if (c == null) continue;
                    s.Monsters[side].Add(new OcgBoardCardSummary
                    {
                        Code = c.Code,
                        CurrentCode = c.CurrentCode,
                        Zone = OcgLocation.MZone,
                        Sequence = i,
                        Position = c.Position,
                        Attack = c.Attack,
                        Defense = c.Defense,
                        Overlay = c.Overlay.Count > 0 ? new List<uint>(c.Overlay) : null
                    });
                }
                for (int i = 0; i < p.SZone.Length; i++)
                {
                    var c = p.SZone[i];
                    if (c == null) continue;
                    s.BackRow[side].Add(new OcgBoardCardSummary
                    {
                        Code = c.Code,
                        CurrentCode = c.CurrentCode,
                        Zone = OcgLocation.SZone,
                        Sequence = i,
                        Position = c.Position
                    });
                }
                for (int i = 0; i < p.Hand.Count; i++) s.Hand[side].Add(p.Hand[i].Code);
                for (int i = 0; i < p.Grave.Count; i++) s.Grave[side].Add(p.Grave[i].Code);
                for (int i = 0; i < p.Removed.Count; i++) s.Removed[side].Add(p.Removed[i].Code);
            }
            return s;
        }
    }

    public sealed class OcgComboRoute
    {
        public int Rank;
        public double Score;
        public OcgScoreBreakdown Breakdown;
        public bool Terminal;
        public ulong Fingerprint;
        public readonly List<OcgComboStep> Steps = new List<OcgComboStep>();
        public OcgBoardSummary EndBoard;
        public OcgGoalEvaluation Goal;
        public OcgDisruptionReport Disruption;
    }

    public sealed class OcgRootCandidate
    {
        public int OptionIndex;
        public OcgComboStep Step;
        public double ImmediateScore;
        public double BestLineScore;
        public OcgScoreBreakdown BestBreakdown;
        public int BestRouteRank;
        public bool ChosenByBot;
    }

    public sealed class OcgComboResult
    {
        public int Turn;
        public int Phase;
        public int Nodes;
        public long Milliseconds;
        public bool Truncated;
        public string Error;
        public OcgScoreBreakdown BaselineBreakdown;
        public readonly List<OcgComboRoute> Routes = new List<OcgComboRoute>();
        public readonly List<OcgRootCandidate> RootCandidates = new List<OcgRootCandidate>();
    }

    // Multi-route combo calculator and bot diagnostic evaluator: the bot's own search (OcgBeamSearch), reporting the
    // best routes instead of playing one. Pure C#, shared between Unity and Tools/OcgWebLab.
    public sealed class OcgComboCalculator
    {
        public OcgComboResult CalculateFromSave(OcgDuelSave state, IList<uint> announceCodes, OcgComboOptions options = null)
        {
            options = options ?? new OcgComboOptions();
            var result = new OcgComboResult();
            var clock = Stopwatch.StartNew();
            using (var search = OcgBeamSearch.Open(state, announceCodes, options.MaskHidden))
            {
                if (search == null)
                {
                    result.Error = "Failed to restore duel state, or no active prompt at checkpoint.";
                    return result;
                }
                search.Width = options.Width;
                search.MaxDepth = options.MaxDepth;
                search.NodeBudget = options.NodeBudget;
                search.MaxPromptsPerStep = options.MaxPromptsPerStep;
                search.MaxVariants = options.MaxVariants;
                search.Goals = options.Goals;
                result.Turn = search.Duel.Turn;
                result.Phase = search.Duel.Phase;
                search.Run(clock, options.TimeLimitMs);
                result.BaselineBreakdown = search.Root.Breakdown;

                // Rank distinct endboards (shortlist top candidates for opponent-turn disruption probe!)
                var ranked = search.Boards;
                ranked.Sort((a, b) => b.Score.CompareTo(a.Score));
                var reports = new Dictionary<OcgBeamSearch.Line, OcgDisruptionReport>();
                if (options.UseDisruptionProbe && options.ProbeShortlist > 0)
                {
                    for (int i = 0; i < ranked.Count && i < options.ProbeShortlist; i++)
                    {
                        var report = search.Probe(ranked[i], 180);
                        if (report == null) continue;
                        reports[ranked[i]] = report;
                        search.Improve(ranked[i]);
                    }
                    ranked.Sort((a, b) => b.Score.CompareTo(a.Score));
                }

                var board = new OcgBoard();
                var prompt = new OcgPrompt();
                int maxRoutes = Math.Max(1, options.MaxRoutes);
                for (int i = 0; i < ranked.Count && i < maxRoutes; i++)
                {
                    var line = ranked[i];
                    reports.TryGetValue(line, out var report);
                    var route = new OcgComboRoute
                    {
                        Rank = i + 1,
                        Score = line.Score,
                        Breakdown = line.Breakdown,
                        Terminal = line.Terminal,
                        Fingerprint = line.BoardFp,
                        Goal = line.Goal,
                        Disruption = report
                    };
                    if (line.Breakdown.WinLoss == 0.0 && search.Reach(line))
                    {
                        board.Read(search.Duel);
                        route.EndBoard = OcgBoardSummary.Capture(board, search.Me);
                    }
                    foreach (var step in OcgBeamSearch.Path(line))
                    {
                        prompt.Parse(step.Prompt, 0);
                        route.Steps.Add(DescribeStep(prompt, step.Reply, step.Turn, step.Phase));
                    }
                    result.Routes.Add(route);
                }

                prompt.Parse(search.Root.Prompt, 0);
                for (int i = 0; i < search.RootOptions.Count; i++)
                {
                    var option = search.RootOptions[i];
                    bool chosen = ranked.Count > 0 && ranked[0].RootOption == i;
                    result.RootCandidates.Add(new OcgRootCandidate
                    {
                        OptionIndex = i,
                        Step = DescribeStep(prompt, option.Reply, result.Turn, result.Phase),
                        ImmediateScore = option.ImmediateScore,
                        BestLineScore = option.BestScore,
                        BestBreakdown = option.BestBreakdown,
                        ChosenByBot = chosen,
                        BestRouteRank = chosen ? 1 : 0
                    });
                }
                result.RootCandidates.Sort((a, b) => b.BestLineScore.CompareTo(a.BestLineScore));
                result.Nodes = search.Nodes;
                result.Truncated = search.Truncated;
                result.Milliseconds = clock.ElapsedMilliseconds;
                return result;
            }
        }

        public OcgComboResult CalculateOpening(uint[] main, uint[] extra, uint[] openingHand, OcgComboOptions options = null)
        {
            options = options ?? new OcgComboOptions();
            if (main == null || main.Length == 0)
                return new OcgComboResult { Error = "Deck is empty." };

            // Build a passive dummy opponent using the same deck (masked out during search)
            var mains = new[] { main, main };
            var extras = new[] { extra ?? Array.Empty<uint>(), extra ?? Array.Empty<uint>() };
            int firstSeat = options.Turn == 2 ? 1 : 0;
            int handCount = openingHand != null && openingHand.Length > 0 ? openingHand.Length : 5;
            var startHands = new[] { handCount, 5 };
            var topCards = new[] { openingHand ?? Array.Empty<uint>(), Array.Empty<uint>() };

            using (var host = new OcgDuelHost(options.Seed, mains, extras, firstSeat, false, true,
                lp: 8000, startHand: 5, drawCount: 1, startHands: startHands, topCards: topCards))
            {
                host.Level[1] = OcgBotLevel.Passive;
                int guard = 0;
                // If Turn 2, advance passive opponent's Turn 1 until seat 0 gets Main Phase 1 prompt
                while (!host.Finished && !host.AwaitingHuman && guard++ < 200)
                {
                    if (!host.Step()) break;
                }
                if (!host.HasPrompt || host.Finished)
                    return new OcgComboResult { Error = host.Error ?? "Could not reach opening prompt." };

                var save = host.CreateSave();
                return CalculateFromSave(save, null, options);
            }
        }

        public static OcgComboStep DescribeStep(OcgPrompt p, OcgReply r, int turn, int phase)
        {
            var step = new OcgComboStep { Turn = turn, Phase = phase, PromptKind = p.Kind, Reply = r };
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                {
                    int cmd = r.Value & 0xffff, idx = r.Value >> 16;
                    switch (cmd)
                    {
                        case 0: step.ActionKind = "Summon"; if ((uint)idx < p.Summonable.Count) step.CardCode = p.Summonable[idx].Code; step.Label = $"Normal Summon {step.CardCode}"; break;
                        case 1: step.ActionKind = "SpSummon"; if ((uint)idx < p.SpSummonable.Count) step.CardCode = p.SpSummonable[idx].Code; step.Label = $"Special Summon {step.CardCode}"; break;
                        case 2: step.ActionKind = "Reposition"; if ((uint)idx < p.Repositionable.Count) step.CardCode = p.Repositionable[idx].Code; step.Label = $"Change Position {step.CardCode}"; break;
                        case 3: step.ActionKind = "SetMonster"; if ((uint)idx < p.MSettable.Count) step.CardCode = p.MSettable[idx].Code; step.Label = $"Set Monster {step.CardCode}"; break;
                        case 4: step.ActionKind = "SetSpellTrap"; if ((uint)idx < p.SSettable.Count) step.CardCode = p.SSettable[idx].Code; step.Label = $"Set S/T {step.CardCode}"; break;
                        case 5:
                            step.ActionKind = "Activate";
                            if ((uint)idx < p.Activatable.Count) { step.CardCode = p.Activatable[idx].Card.Code; step.Description = p.Activatable[idx].Description; }
                            step.Label = $"Activate {step.CardCode}";
                            break;
                        case 6: step.ActionKind = "BattlePhase"; step.Label = "Enter Battle Phase"; break;
                        case 7: step.ActionKind = "EndPhase"; step.Label = "End Turn"; break;
                        default: step.ActionKind = "Idle"; step.Label = $"Idle #{r.Value}"; break;
                    }
                    break;
                }
                case OcgPromptKind.BattleCommand:
                {
                    int cmd = r.Value & 0xffff, idx = r.Value >> 16;
                    switch (cmd)
                    {
                        case 0:
                            step.ActionKind = "Activate";
                            if ((uint)idx < p.Activatable.Count) { step.CardCode = p.Activatable[idx].Card.Code; step.Description = p.Activatable[idx].Description; }
                            step.Label = $"Activate {step.CardCode}";
                            break;
                        case 1:
                            step.ActionKind = "Attack";
                            if ((uint)idx < p.Attackers.Count) step.CardCode = p.Attackers[idx].Card.Code;
                            step.Label = $"Attack with {step.CardCode}";
                            break;
                        case 2: step.ActionKind = "Main2"; step.Label = "Enter Main Phase 2"; break;
                        case 3: step.ActionKind = "EndPhase"; step.Label = "End Turn"; break;
                    }
                    break;
                }
                case OcgPromptKind.SelectChain:
                    if (r.Value < 0 || r.Value >= p.Activatable.Count) { step.ActionKind = "Pass"; step.Label = "Pass Chain"; }
                    else
                    {
                        step.ActionKind = "Chain";
                        step.CardCode = p.Activatable[r.Value].Card.Code;
                        step.Description = p.Activatable[r.Value].Description;
                        step.Label = $"Chain {step.CardCode}";
                    }
                    break;
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    step.ActionKind = r.Value != 0 ? "Yes" : "No";
                    step.CardCode = p.Card.Code;
                    step.Description = p.Description;
                    step.Label = r.Value != 0 ? $"Yes ({step.CardCode})" : $"No ({step.CardCode})";
                    break;
                case OcgPromptKind.Option:
                    step.ActionKind = "Option";
                    if ((uint)r.Value < p.Values.Count) step.Description = p.Values[r.Value];
                    step.Label = $"Option #{r.Value + 1}";
                    break;
                case OcgPromptKind.SelectCard:
                case OcgPromptKind.SelectTribute:
                case OcgPromptKind.SelectSum:
                    step.ActionKind = "Select";
                    if (r.IsBytes && r.Bytes != null && r.Bytes.Length >= 2)
                    {
                        int idx = r.Bytes[1];
                        if ((uint)idx < p.Cards.Count) step.CardCode = p.Cards[idx].Card.Code;
                        step.Label = $"Select {step.CardCode}" + (r.Bytes[0] > 1 ? $" (+{r.Bytes[0] - 1})" : "");
                    }
                    else step.Label = "Cancel/Pass";
                    break;
                case OcgPromptKind.SelectPosition:
                    step.ActionKind = "Position";
                    step.CardCode = p.Card.Code;
                    step.Label = $"Position {r.Value}";
                    break;
                default:
                    step.ActionKind = p.Kind.ToString();
                    step.Label = p.Kind.ToString();
                    // Materials are picked one by one: name the card.
                    if (p.Kind == OcgPromptKind.SelectUnselect && r.IsBytes && r.Bytes.Length >= 2 && r.Bytes[1] < p.Cards.Count)
                    {
                        step.CardCode = p.Cards[r.Bytes[1]].Card.Code;
                        step.Label = $"Select {step.CardCode}";
                    }
                    break;
            }
            return step;
        }
    }
}
