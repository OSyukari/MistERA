using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MistEra.Duels.Ocg
{
    // A planned sequence of bot replies. Each reply is tied to the exact prompt it answers; execution stops (and the
    // bot plans again) as soon as the real duel shows a different prompt, e.g. after an opponent response.
    public sealed class OcgTurnPlan
    {
        public readonly List<byte[]> Prompts = new List<byte[]>();
        public readonly List<OcgReply> Replies = new List<OcgReply>();
        public double Score;
        public int Nodes;
        public long Milliseconds;
    }

    // Medium bot: beam search over the bot's own decisions for the rest of the turn (P4).
    // Runs on a private copy of the duel rebuilt from a save, so it can run on a worker thread. Each node is a bot
    // prompt with at least two options worth weighing; trivial bot prompts are answered on the way (and recorded),
    // the opponent passes optional chains, Stage.Ask answers its bot default. Children are scored, the best `Width`
    // non-terminal ones are kept (snapshots only for those), duplicate board + prompt states are merged.
    public sealed class OcgTurnSearch
    {
        public int Width = 8;
        public int MaxDepth = 60;
        public int NodeBudget = 3000;
        public int MaxPromptsPerStep = 300;
        public bool UseDisruptionProbe = true;
        public int ProbeShortlist = 6;
        public IReadOnlyList<OcgGoal> Goals;

        sealed class Node
        {
            public byte[] Snapshot;            // only while the node is in the frontier
            public byte[] Prompt;
            public Node Parent;
            public double HintAccum;
            public List<(byte[] prompt, OcgReply reply)> Steps;   // bot replies from Parent's prompt to this one
        }

        struct Outcome
        {
            public double Score;
            public ulong BoardFp;
            public bool Terminal, Dead;
            public ulong Key;
            public byte[] Prompt;
        }

        readonly OcgBoard board = new OcgBoard();
        readonly OcgPrompt prompt = new OcgPrompt();
        readonly OcgPrompt preview = new OcgPrompt();

        public OcgTurnPlan Search(OcgDuelSave state, IList<uint> announceCodes, long timeLimitMs)
        {
            var clock = Stopwatch.StartNew();
            using (var host = OcgDuelHost.Restore(state))
            {
                if (host.RestoreFailed || !host.HasPrompt) return null;
                var duel = host.Duel;
                int me = host.Prompt.Player;
                int turn = duel.Turn;
                // Fog of war: the copy only holds what the bot can know.
                duel.MaskHidden(me, state.seed ^ (uint)(state.replies.Count * 2654435761u));
                var root = new Node { Snapshot = duel.SaveSnapshot(), Prompt = (byte[])host.PromptBytes.Clone(),
                    Steps = new List<(byte[], OcgReply)>() };
                OcgPlanner.Score(duel, me, board);
                var seen = new HashSet<ulong> { board.Fingerprint() ^ Hash(root.Prompt) };
                var frontier = new List<Node> { root };
                Node bestParent = null;
                byte[] bestSnapshot = null;           // bestParent's state, kept alive independently of the frontier
                OcgReply bestReply = default;
                int nodes = 0;
                double bestScore = double.MinValue;
                var candidates = new List<(Node parent, byte[] parentSnap, OcgReply reply, double score, double hintAcc, ulong boardFp)>();
                var seenBoards = new Dictionary<ulong, int>();
                var options = new List<OcgReply>();

                for (int depth = 0; depth < MaxDepth && frontier.Count > 0; depth++)
                {
                    var children = new List<(Node parent, OcgReply reply, double score, double rankScore, double hintAcc)>();
                    bool outOfBudget = false;
                    foreach (var node in frontier)
                    {
                        duel.LoadSnapshot(node.Snapshot);
                        prompt.Parse(node.Prompt, 0);
                        options.Clear();
                        options.AddRange(OcgPlanner.Options(prompt, 0));
                        if (options.Count == 0) options.Add(OcgSimpleBot.Choose(prompt, 0, 0, announceCodes));
                        for (int i = 0; i < options.Count; i++)
                        {
                            if (nodes >= NodeBudget || clock.ElapsedMilliseconds > timeLimitMs) { outOfBudget = true; break; }
                            nodes++;
                            double hintAdd = OcgGoalEvaluator.ActionHintBonus(prompt, options[i], Goals);
                            double hintAcc = hintAdd < 0 ? node.HintAccum + hintAdd : Math.Min(220.0, node.HintAccum + hintAdd);
                            double expandBias = (depth < 3 ? OcgPlanner.SearchExpansionBias(prompt, options[i]) : 0.0) + (hintAdd < 0 ? hintAdd : hintAdd * 0.4);
                            duel.LoadSnapshot(node.Snapshot);
                            var r = Advance(duel, options[i], me, turn, announceCodes, null, hintAcc);
                            if (r.Dead || !seen.Add(r.Key)) continue;
                            if (r.Score > bestScore)
                            {
                                bestScore = r.Score;
                                bestParent = node;
                                bestSnapshot = node.Snapshot;
                                bestReply = options[i];
                            }
                            if (UseDisruptionProbe && Math.Abs(r.Score) < 1e6)
                            {
                                if (!seenBoards.TryGetValue(r.BoardFp, out int idx))
                                {
                                    seenBoards[r.BoardFp] = candidates.Count;
                                    candidates.Add((node, node.Snapshot, options[i], r.Score, hintAcc, r.BoardFp));
                                }
                                else if (r.Score > candidates[idx].score)
                                {
                                    candidates[idx] = (node, node.Snapshot, options[i], r.Score, hintAcc, r.BoardFp);
                                }
                            }
                            if (!r.Terminal) children.Add((node, options[i], r.Score, r.Score + expandBias, hintAcc));
                        }
                        if (outOfBudget) break;
                    }
                    if (outOfBudget || children.Count == 0) break;
                    children.Sort((a, b) => b.rankScore.CompareTo(a.rankScore));
                    var next = new List<Node>();
                    for (int i = 0; i < children.Count && next.Count < Width; i++)
                    {
                        var (parent, reply, _, _, hintAcc) = children[i];
                        if (parent.Snapshot == null) continue;
                        duel.LoadSnapshot(parent.Snapshot);
                        var steps = new List<(byte[], OcgReply)> { (parent.Prompt, reply) };
                        var r = Advance(duel, reply, me, turn, announceCodes, steps, hintAcc);
                        if (r.Dead || r.Terminal) continue;
                        next.Add(new Node { Snapshot = duel.SaveSnapshot(), Prompt = r.Prompt, Parent = parent, HintAccum = hintAcc, Steps = steps });
                    }
                    // Old frontier states are no longer needed (paths stay reachable through Parent).
                    foreach (var node in frontier) node.Snapshot = null;
                    frontier = next;
                }
                if (bestParent == null) return null;

                // Phase 2: Re-rank top distinct candidate endboards using real opponent-turn disruption probe.
                // Only probe when planning from Main Phase IdleCommand (never on mid-chain / Battle / SelectCard replans).
                prompt.Parse(root.Prompt, 0);
                bool isMainIdle = prompt.Kind == OcgPromptKind.IdleCommand;
                if (UseDisruptionProbe && isMainIdle && ProbeShortlist > 0 && candidates.Count > 1 && Math.Abs(bestScore) < 1e6 && clock.ElapsedMilliseconds < timeLimitMs)
                {
                    candidates.Sort((a, b) => b.score.CompareTo(a.score));
                    int limit = Math.Min(candidates.Count, ProbeShortlist);
                    double probedBest = double.MinValue;
                    for (int i = 0; i < limit; i++)
                    {
                        if (clock.ElapsedMilliseconds > timeLimitMs) break;
                        var c = candidates[i];
                        duel.LoadSnapshot(c.parentSnap);
                        var rep = Advance(duel, c.reply, me, turn, announceCodes, null, c.hintAcc);
                        if (rep.Dead) continue;
                        var probe = OcgDisruptionProbe.Evaluate(duel, me, rep.Prompt, announceCodes, 120);
                        double total = rep.Score + probe.ScoreBonus;
                        if (total > probedBest)
                        {
                            probedBest = total;
                            bestScore = total;
                            bestParent = c.parent;
                            bestSnapshot = c.parentSnap;
                            bestReply = c.reply;
                        }
                    }
                }

                // Path: every leg from the root to bestParent, then the best option's leg (replayed to collect its steps).
                var legs = new List<Node>();
                for (var n = bestParent; n != null; n = n.Parent) legs.Add(n);
                legs.Reverse();
                var plan = new OcgTurnPlan { Score = bestScore, Nodes = nodes };
                foreach (var leg in legs)
                    foreach (var (p, r) in leg.Steps) { plan.Prompts.Add(p); plan.Replies.Add(r); }
                duel.LoadSnapshot(bestSnapshot);
                var last = new List<(byte[], OcgReply)> { (bestParent.Prompt, bestReply) };
                Advance(duel, bestReply, me, turn, announceCodes, last, bestParent.HintAccum);
                foreach (var (p, r) in last) { plan.Prompts.Add(p); plan.Replies.Add(r); }
                plan.Milliseconds = clock.ElapsedMilliseconds;
                return plan.Replies.Count > 0 ? plan : null;
            }
        }

        // Applies the reply and plays on until the bot faces a decision with two or more options (a node), the turn
        // changes, or the duel ends. Trivial bot prompts are answered with the simple order and appended to `steps`.
        Outcome Advance(OcgDuel duel, OcgReply reply, int me, int turn, IList<uint> announceCodes,
            List<(byte[], OcgReply)> steps, double hintAcc = 0.0)
        {
            duel.Respond(reply);
            byte[] last = null;
            int retries = 0;
            for (int count = 0; count < MaxPromptsPerStep; count++)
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
                        return new Outcome { Terminal = true, Score = winner == me ? 1e7 : winner > 1 ? 0 : -1e7 };
                    }
                    if (id == OcgMsg.Retry) { hasPrompt = true; retries++; }
                    else if (OcgMsg.IsPrompt(id))
                    {
                        last = new byte[len];
                        System.Array.Copy(b, o, last, 0, len);
                        hasPrompt = true;
                        retries = 0;
                    }
                    o += len;
                }
                if (duel.Ended) return Stop(duel, me, null, true, hintAcc);
                if (!hasPrompt || last == null) continue;
                if (retries > 50) return new Outcome { Dead = true };
                if (duel.Turn != turn) return Stop(duel, me, null, true, hintAcc);
                preview.Parse(last, 0);
                OcgReply r;
                if (preview.Player == me)
                {
                    var options = OcgPlanner.Options(preview, 0);
                    if (options.Count >= 2 && retries == 0) return Stop(duel, me, last, false, hintAcc);
                    r = options.Count == 1 && retries == 0 ? options[0] : OcgPlanner.ChooseSmartFallback(preview, retries, 0, announceCodes, Goals);
                    steps?.Add((last, r));
                }
                else if (preview.Kind == OcgPromptKind.StageAsk) r = preview.Choose(preview.BotDefault);
                else if (preview.Kind == OcgPromptKind.SelectChain && !AnyForced(preview)) r = preview.Pass();
                else r = OcgSimpleBot.Choose(preview, retries, 0, announceCodes);
                duel.Respond(r);
            }
            return new Outcome { Dead = true };
        }

        Outcome Stop(OcgDuel duel, int me, byte[] stopPrompt, bool terminal, double hintAcc)
        {
            double score = OcgPlanner.EvaluateBoard(duel, me, board, Goals, hintAcc, out _).Total;
            ulong fp = board.Fingerprint();
            ulong key = fp ^ (stopPrompt != null ? Hash(stopPrompt) : 0x9e3779b97f4a7c15UL);
            return new Outcome { Score = score, BoardFp = fp, Terminal = terminal, Key = key, Prompt = stopPrompt };
        }

        static bool AnyForced(OcgPrompt p)
        {
            foreach (var a in p.Activatable) if (a.Forced) return true;
            return false;
        }

        static ulong Hash(byte[] bytes)
        {
            ulong h = 1469598103934665603UL;
            foreach (byte x in bytes) { h ^= x; h *= 1099511628211UL; }
            return h;
        }
    }
}
