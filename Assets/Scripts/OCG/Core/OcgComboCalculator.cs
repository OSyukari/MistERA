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
        public double OwnHand;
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

    // Multi-route combo calculator and bot diagnostic evaluator on ocgcore snapshots.
    // Pure C#, shared between Unity and Tools/OcgWebLab.
    public sealed class OcgComboCalculator
    {
        sealed class Node
        {
            public byte[] Snapshot;
            public byte[] Prompt;
            public Node Parent;
            public int RootOptionIndex;
            public double HintAccum;
            public List<(byte[] prompt, OcgReply reply, int turn, int phase)> Steps;
            public double Score;
            public OcgScoreBreakdown Breakdown;
            public OcgGoalEvaluation Goal;
            public OcgDisruptionReport Disruption;
            public OcgBoardSummary EndBoard;
            public byte[] EndSnapshot;
            public ulong BoardFp;
            public bool Terminal;
        }

        struct Outcome
        {
            public double Score;
            public OcgScoreBreakdown Breakdown;
            public OcgGoalEvaluation Goal;
            public OcgBoardSummary EndBoard;
            public ulong BoardFp;
            public bool Terminal, Dead;
            public ulong Key;
            public byte[] Prompt;
        }

        readonly OcgBoard board = new OcgBoard();
        readonly OcgPrompt prompt = new OcgPrompt();
        readonly OcgPrompt preview = new OcgPrompt();

        public OcgComboResult CalculateFromSave(OcgDuelSave state, IList<uint> announceCodes, OcgComboOptions options = null)
        {
            options = options ?? new OcgComboOptions();
            var result = new OcgComboResult();
            var clock = Stopwatch.StartNew();
            using (var host = OcgDuelHost.Restore(state))
            {
                if (host.RestoreFailed || !host.HasPrompt)
                {
                    result.Error = host.RestoreFailed ? "Failed to restore duel state." : "No active prompt at checkpoint.";
                    return result;
                }
                var duel = host.Duel;
                int me = host.Prompt.Player;
                int turn = duel.Turn;
                result.Turn = duel.Turn;
                result.Phase = duel.Phase;
                if (options.MaskHidden)
                    duel.MaskHidden(me, state.seed ^ (uint)(state.replies.Count * 2654435761u));

                var rootSnap = duel.SaveSnapshot();
                var rootPrompt = (byte[])host.PromptBytes.Clone();
                result.BaselineBreakdown = OcgPlanner.EvaluateBoard(duel, me, board, options.Goals, 0.0, out _);

                var root = new Node
                {
                    Snapshot = rootSnap,
                    Prompt = rootPrompt,
                    RootOptionIndex = -1,
                    Steps = new List<(byte[], OcgReply, int, int)>(),
                    Score = result.BaselineBreakdown.Total,
                    Breakdown = result.BaselineBreakdown,
                    BoardFp = board.Fingerprint()
                };

                var seen = new HashSet<ulong> { root.BoardFp ^ Hash(rootPrompt) };
                var frontier = new List<Node> { root };
                var bestByBoard = new Dictionary<ulong, Node>();
                var rootCandidates = new List<OcgRootCandidate>();
                int nodes = 0;
                bool truncated = false;
                var optList = new List<OcgReply>();

                for (int depth = 0; depth < options.MaxDepth && frontier.Count > 0; depth++)
                {
                    var children = new List<(Node parent, OcgReply reply, int rootIdx, double hintAcc, double rankScore, Outcome outcome)>();
                    bool outOfBudget = false;
                    for (int fi = 0; fi < frontier.Count; fi++)
                    {
                        var node = frontier[fi];
                        duel.LoadSnapshot(node.Snapshot);
                        prompt.Parse(node.Prompt, 0);
                        optList.Clear();
                        optList.AddRange(OcgPlanner.Options(prompt, 0));
                        if (optList.Count == 0) optList.Add(OcgSimpleBot.Choose(prompt, 0, 0, announceCodes));

                        for (int i = 0; i < optList.Count; i++)
                        {
                            if (nodes >= options.NodeBudget || clock.ElapsedMilliseconds > options.TimeLimitMs)
                            {
                                outOfBudget = true;
                                truncated = true;
                                break;
                            }
                            nodes++;
                            double hintAdd = OcgGoalEvaluator.ActionHintBonus(prompt, optList[i], options.Goals);
                            double hintAcc = hintAdd < 0 ? node.HintAccum + hintAdd : Math.Min(220.0, node.HintAccum + hintAdd);
                            double expandBias = (depth < 3 ? OcgPlanner.SearchExpansionBias(prompt, optList[i]) : 0.0) + (hintAdd < 0 ? hintAdd : hintAdd * 0.4);
                            int rootIdx = depth == 0 ? i : node.RootOptionIndex;

                            duel.LoadSnapshot(node.Snapshot);
                            var r = Advance(duel, optList[i], me, turn, announceCodes, options, hintAcc, null);
                            if (depth == 0)
                            {
                                var step = DescribeStep(prompt, optList[i], duel.Turn, duel.Phase);
                                rootCandidates.Add(new OcgRootCandidate
                                {
                                    OptionIndex = i,
                                    Step = step,
                                    ImmediateScore = r.Dead ? double.MinValue : r.Score,
                                    BestLineScore = r.Dead ? double.MinValue : r.Score,
                                    BestBreakdown = r.Breakdown
                                });
                            }
                            if (r.Dead || !seen.Add(r.Key)) continue;

                            children.Add((node, optList[i], rootIdx, hintAcc, r.Score + expandBias, r));
                        }
                        if (outOfBudget) break;
                    }
                    if (children.Count == 0) break;

                    children.Sort((a, b) => b.rankScore.CompareTo(a.rankScore));
                    var next = new List<Node>();
                    for (int i = 0; i < children.Count; i++)
                    {
                        var (parent, reply, rootIdx, hintAcc, _, outcome) = children[i];
                        if (parent.Snapshot == null) continue;

                        bool keepFrontier = !outcome.Terminal && next.Count < options.Width;
                        bool keepEndboard = !bestByBoard.TryGetValue(outcome.BoardFp, out var existing) || outcome.Score > existing.Score;
                        if (!keepFrontier && !keepEndboard) continue;

                        duel.LoadSnapshot(parent.Snapshot);
                        var steps = new List<(byte[], OcgReply, int, int)> { (parent.Prompt, reply, duel.Turn, duel.Phase) };
                        var replayed = Advance(duel, reply, me, turn, announceCodes, options, hintAcc, steps);
                        if (replayed.Dead) continue;

                        var childNode = new Node
                        {
                            Snapshot = keepFrontier ? duel.SaveSnapshot() : null,
                            EndSnapshot = (keepEndboard && options.UseDisruptionProbe) ? duel.SaveSnapshot() : null,
                            Prompt = replayed.Prompt,
                            Parent = parent,
                            RootOptionIndex = rootIdx,
                            HintAccum = hintAcc,
                            Steps = steps,
                            Score = replayed.Score,
                            Breakdown = replayed.Breakdown,
                            Goal = replayed.Goal,
                            EndBoard = replayed.EndBoard,
                            BoardFp = replayed.BoardFp,
                            Terminal = replayed.Terminal
                        };
                        if (keepFrontier) next.Add(childNode);
                        if (keepEndboard) bestByBoard[replayed.BoardFp] = childNode;

                        if (rootIdx >= 0 && rootIdx < rootCandidates.Count && replayed.Score > rootCandidates[rootIdx].BestLineScore)
                        {
                            rootCandidates[rootIdx].BestLineScore = replayed.Score;
                            rootCandidates[rootIdx].BestBreakdown = replayed.Breakdown;
                        }
                    }

                    foreach (var n in frontier) n.Snapshot = null;
                    frontier = next;
                    if (outOfBudget) break;
                }

                // Rank distinct endboards (shortlist top candidates for opponent-turn disruption probe!)
                var ranked = new List<Node>(bestByBoard.Values);
                ranked.Sort((a, b) => b.Score.CompareTo(a.Score));

                if (options.UseDisruptionProbe && options.ProbeShortlist > 0)
                {
                    int probeCount = Math.Min(ranked.Count, options.ProbeShortlist);
                    for (int i = 0; i < probeCount; i++)
                    {
                        var leaf = ranked[i];
                        if (leaf.EndSnapshot == null || Math.Abs(leaf.Score) >= 1e6) continue;
                        duel.LoadSnapshot(leaf.EndSnapshot);
                        var probe = OcgDisruptionProbe.Evaluate(duel, me, leaf.Prompt, announceCodes);
                        leaf.Disruption = probe;
                        leaf.Score += probe.ScoreBonus;
                        if (leaf.Breakdown != null)
                        {
                            leaf.Breakdown.DisruptionBonus = probe.ScoreBonus;
                            leaf.Breakdown.EffectiveDisruption = probe.EffectiveDisruption;
                            leaf.Breakdown.DisruptionSources = probe.DistinctSources;
                            leaf.Breakdown.Total = leaf.Score;
                        }
                        if (leaf.RootOptionIndex >= 0 && leaf.RootOptionIndex < rootCandidates.Count && leaf.Score > rootCandidates[leaf.RootOptionIndex].BestLineScore)
                        {
                            rootCandidates[leaf.RootOptionIndex].BestLineScore = leaf.Score;
                            rootCandidates[leaf.RootOptionIndex].BestBreakdown = leaf.Breakdown;
                        }
                    }
                    ranked.Sort((a, b) => b.Score.CompareTo(a.Score));
                }

                int maxRoutes = Math.Max(1, options.MaxRoutes);
                for (int i = 0; i < ranked.Count && i < maxRoutes; i++)
                {
                    var leaf = ranked[i];
                    var route = BuildRoute(duel, rootSnap, leaf, me, i + 1);
                    if (route != null) result.Routes.Add(route);
                }

                // Mark root candidate that leads to Rank 1
                if (result.Routes.Count > 0 && ranked.Count > 0)
                {
                    int bestRoot = ranked[0].RootOptionIndex;
                    for (int i = 0; i < rootCandidates.Count; i++)
                    {
                        if (rootCandidates[i].OptionIndex == bestRoot)
                        {
                            rootCandidates[i].ChosenByBot = true;
                            rootCandidates[i].BestRouteRank = 1;
                        }
                    }
                }
                rootCandidates.Sort((a, b) => b.BestLineScore.CompareTo(a.BestLineScore));
                result.RootCandidates.AddRange(rootCandidates);
                result.Nodes = nodes;
                result.Truncated = truncated;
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

        OcgComboRoute BuildRoute(OcgDuel duel, byte[] rootSnap, Node leaf, int me, int rank)
        {
            var legs = new List<Node>();
            for (var n = leaf; n != null && n.Parent != null; n = n.Parent) legs.Add(n);
            legs.Reverse();

            var route = new OcgComboRoute
            {
                Rank = rank,
                Score = leaf.Score,
                Breakdown = leaf.Breakdown,
                Terminal = leaf.Terminal,
                Fingerprint = leaf.BoardFp,
                Goal = leaf.Goal,
                Disruption = leaf.Disruption,
                EndBoard = leaf.EndBoard
            };

            var stepPrompt = new OcgPrompt();
            for (int l = 0; l < legs.Count; l++)
            {
                var steps = legs[l].Steps;
                for (int s = 0; s < steps.Count; s++)
                {
                    var (pBytes, reply, turn, phase) = steps[s];
                    stepPrompt.Parse(pBytes, 0);
                    route.Steps.Add(DescribeStep(stepPrompt, reply, turn, phase));
                }
            }
            return route;
        }

        void AdvanceSilent(OcgDuel duel, int me)
        {
            for (int count = 0; count < 60; count++)
            {
                duel.Process();
                byte[] b = duel.Buffer;
                byte[] last = null;
                int o = 0;
                while (o < duel.Length)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) return;
                    if (b[o] == OcgMsg.Win) return;
                    if (OcgMsg.IsPrompt(b[o]))
                    {
                        last = new byte[len];
                        Array.Copy(b, o, last, 0, len);
                    }
                    o += len;
                }
                if (duel.Ended || last == null) return;
                preview.Parse(last, 0);
                if (preview.Player == me) return;
                if (preview.Kind == OcgPromptKind.StageAsk) duel.Respond(preview.Choose(preview.BotDefault));
                else if (preview.Kind == OcgPromptKind.SelectChain && !AnyForced(preview)) duel.Respond(preview.Pass());
                else duel.Respond(OcgSimpleBot.Choose(preview, 0, 0, null));
            }
        }

        Outcome Advance(OcgDuel duel, OcgReply reply, int me, int turn, IList<uint> announceCodes,
            OcgComboOptions options, double hintAcc, List<(byte[], OcgReply, int, int)> steps)
        {
            duel.Respond(reply);
            byte[] last = null;
            int retries = 0;
            for (int count = 0; count < options.MaxPromptsPerStep; count++)
            {
                duel.Process();
                byte[] b = duel.Buffer;
                bool hasPrompt = false;
                int o = 0;
                while (o < duel.Length)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) return new Outcome { Dead = true };
                    byte id = b[o];
                    if (id == OcgMsg.Win)
                    {
                        int winner = b[o + 1];
                        double ws = winner == me ? 1e7 : winner > 1 ? 0 : -1e7;
                        var bd = new OcgScoreBreakdown { Total = ws, WinLoss = ws };
                        return new Outcome { Terminal = true, Score = ws, Breakdown = bd, BoardFp = winner == me ? 1UL : 2UL, Key = winner == me ? 1UL : 2UL };
                    }
                    if (id == OcgMsg.Retry) { hasPrompt = true; retries++; }
                    else if (OcgMsg.IsPrompt(id))
                    {
                        last = new byte[len];
                        Array.Copy(b, o, last, 0, len);
                        hasPrompt = true;
                        retries = 0;
                    }
                    o += len;
                }
                if (duel.Ended) return Stop(duel, me, null, true, options.Goals, hintAcc);
                if (!hasPrompt || last == null) continue;
                if (retries > 50) return new Outcome { Dead = true };
                if (duel.Turn != turn) return Stop(duel, me, null, true, options.Goals, hintAcc);
                preview.Parse(last, 0);
                OcgReply r;
                if (preview.Player == me)
                {
                    var opts = OcgPlanner.Options(preview, 0);
                    if (opts.Count >= 2 && retries == 0) return Stop(duel, me, last, false, options.Goals, hintAcc);
                    r = opts.Count == 1 && retries == 0 ? opts[0] : OcgPlanner.ChooseSmartFallback(preview, retries, 0, announceCodes, options.Goals);
                    steps?.Add((last, r, duel.Turn, duel.Phase));
                }
                else if (preview.Kind == OcgPromptKind.StageAsk) r = preview.Choose(preview.BotDefault);
                else if (preview.Kind == OcgPromptKind.SelectChain && !AnyForced(preview)) r = preview.Pass();
                else r = OcgSimpleBot.Choose(preview, retries, 0, announceCodes);
                duel.Respond(r);
            }
            return new Outcome { Dead = true };
        }

        Outcome Stop(OcgDuel duel, int me, byte[] stopPrompt, bool terminal, IReadOnlyList<OcgGoal> goals, double hintAcc)
        {
            var bd = OcgPlanner.EvaluateBoard(duel, me, board, goals, hintAcc, out var goalEval);
            ulong fp = board.Fingerprint();
            ulong key = fp ^ (stopPrompt != null ? Hash(stopPrompt) : 0x9e3779b97f4a7c15UL);
            return new Outcome
            {
                Score = bd.Total,
                Breakdown = bd,
                Goal = goalEval,
                EndBoard = OcgBoardSummary.Capture(board, me),
                BoardFp = fp,
                Terminal = terminal,
                Key = key,
                Prompt = stopPrompt
            };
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
                    break;
            }
            return step;
        }

        static bool AnyForced(OcgPrompt p)
        {
            foreach (var a in p.Activatable) if (a.Forced) return true;
            return false;
        }

        static ulong Hash(byte[] data)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < data.Length; i++) h = (h ^ data[i]) * 1099511628211UL;
            return h;
        }
    }
}
