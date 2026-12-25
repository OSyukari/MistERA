using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MistEra.Duels.Ocg
{
    // Beam search over one player's own decisions for the rest of the turn. Shared by the Medium bot (OcgTurnSearch)
    // and the combo calculator (OcgComboCalculator).
    // Runs on a private copy of the duel rebuilt from a save, so it can run on a worker thread. Each line ends at a
    // prompt with at least two options worth weighing; trivial prompts are answered on the way (and recorded), the
    // opponent passes optional chains, Stage.Ask answers its bot default. The best `Width` non-terminal lines of each
    // depth are expanded further; duplicate board + prompt states are merged.
    // Material and other multi-card choices are part of the action that asks for them: one action gives one line per
    // set tried, so the beam compares finished actions and never half-made selections.
    public sealed class OcgBeamSearch : IDisposable
    {
        public int Width = 16;
        public int MaxDepth = 60;
        public int NodeBudget = 6000;
        public int MaxPromptsPerStep = 300;
        public int MaxVariants = 4;            // card sets tried per action; 1 = only the cheapest materials
        public int MaxVariantsKept = 3;         // of those, how many may enter the next depth
        public IReadOnlyList<OcgGoal> Goals;

        public struct Step
        {
            public byte[] Prompt;
            public OcgReply Reply;
            public int Turn, Phase;
        }

        // One action after its parent line, and the position it leads to.
        public sealed class Line
        {
            public Line Parent;
            public int RootOption = -1;         // index into RootOptions
            public List<Step> Steps;            // replies from Parent's position to this one
            public byte[] Prompt;               // null when terminal
            public double HintAccum;
            public double Score;
            public OcgScoreBreakdown Breakdown;
            public OcgGoalEvaluation Goal;
            public ulong BoardFp;
            public ulong BoardKey;              // same cards on the field and in hand
            public bool Terminal;              // the turn or the duel is over
            internal ulong Pending;             // replies since the last settled position
            internal OcgDuel.State State;       // only while the line is in the frontier (the root keeps its own)
        }

        public sealed class RootOption
        {
            public OcgReply Reply;
            public double ImmediateScore = double.MinValue, BestScore = double.MinValue;
            public OcgScoreBreakdown BestBreakdown;
        }

        public Line Root { get; private set; }
        public Line Best { get; private set; }                          // highest score, first found on ties
        public readonly List<Line> Boards = new List<Line>();           // best line per distinct board
        public readonly List<RootOption> RootOptions = new List<RootOption>();
        public int Nodes { get; private set; }
        public bool Truncated { get; private set; }
        public OcgDuel Duel => host.Duel;
        public int Me { get; private set; }

        enum Stop { Dead, Choice, Done }

        struct Variant
        {
            public OcgDuel.State State;
            public byte[] Prompt;               // null: the action itself
            public OcgReply Reply;
            public List<Step> Steps;
            public int Rank;                    // distance from the cheapest choice at every prompt so far
            public ulong Picked;                // cards picked so far, in any order
        }

        readonly OcgDuelHost host;
        readonly IList<uint> announceCodes;
        readonly int turn;
        readonly OcgBoard board = new OcgBoard();
        readonly OcgPrompt prompt = new OcgPrompt();
        readonly OcgPrompt preview = new OcgPrompt();
        readonly HashSet<ulong> seen = new HashSet<ulong>();
        readonly Dictionary<ulong, int> boardIndex = new Dictionary<ulong, int>();
        readonly List<OcgReply> choices = new List<OcgReply>();
        readonly List<Variant> variants = new List<Variant>();
        readonly List<OcgDuel.State> variantStates = new List<OcgDuel.State>();
        readonly HashSet<ulong> variantKeys = new HashSet<ulong>();

        OcgBeamSearch(OcgDuelHost host, IList<uint> announceCodes)
        {
            this.host = host;
            this.announceCodes = announceCodes;
            Me = host.Prompt.Player;
            turn = host.Duel.Turn;
        }

        // Null when the save cannot be rebuilt or has no prompt to search from.
        public static OcgBeamSearch Open(OcgDuelSave state, IList<uint> announceCodes, bool maskHidden = true)
        {
            var host = OcgDuelHost.Restore(state);
            if (host.RestoreFailed || !host.HasPrompt) { host.Dispose(); return null; }
            // Fog of war: the copy only holds what the player can know.
            if (maskHidden) host.Duel.MaskHidden(host.Prompt.Player, state.seed ^ (uint)(state.replies.Count * 2654435761u));
            return new OcgBeamSearch(host, announceCodes);
        }

        public void Dispose() => host.Dispose();

        public void Run(Stopwatch clock, long timeLimitMs)
        {
            Root = new Line { Prompt = (byte[])host.PromptBytes.Clone(), Steps = new List<Step>(), State = Duel.SaveState() };
            Evaluate(Root);
            seen.Add(Root.BoardFp ^ Hash(Root.Prompt));
            var frontier = new List<Line> { Root };
            var children = new List<(Line line, int action, double rank)>();
            var kept = new Dictionary<int, int>();
            var lines = new List<Line>();
            Line unsettled = null;

            for (int depth = 0; depth < MaxDepth && frontier.Count > 0; depth++)
            {
                children.Clear();
                int action = 0;
                foreach (var node in frontier)
                {
                    prompt.Parse(node.Prompt, 0);
                    var options = OcgPlanner.Options(prompt, 0);
                    if (options.Count == 0) OcgPlanner.CardSetOptions(prompt, Goals, announceCodes, options, Math.Max(1, MaxVariants));
                    if (options.Count == 0) options.Add(OcgSimpleBot.Choose(prompt, 0, 0, announceCodes));
                    for (int i = 0; i < options.Count; i++, action++)
                    {
                        if (Nodes >= NodeBudget || clock.ElapsedMilliseconds > timeLimitMs) { Truncated = true; break; }
                        double hint = OcgGoalEvaluator.ActionHintBonus(prompt, options[i], Goals);
                        double hintAccum = hint < 0 ? node.HintAccum + hint : Math.Min(220.0, node.HintAccum + hint);
                        double bias = (depth < 3 ? OcgPlanner.SearchExpansionBias(prompt, options[i]) : 0.0) + (hint < 0 ? hint : hint * 0.4);
                        if (depth == 0) RootOptions.Add(new RootOption { Reply = options[i] });
                        Expand(node, options[i], depth == 0 ? i : node.RootOption, hintAccum, clock, timeLimitMs, lines);
                        foreach (var line in lines)
                        {
                            if (depth == 0) RootOptions[i].ImmediateScore = Math.Max(RootOptions[i].ImmediateScore, line.Score);
                            // Until an effect resolves, its targets and choices show nowhere on the board or in the next
                            // prompt: without them all targets would pass for the same position.
                            line.Pending = Settled(line) ? 0 : ReplyKey(node.Pending, line.Steps);
                            if (!seen.Add(line.BoardFp ^ line.Pending ^ (line.Prompt != null ? Hash(line.Prompt) : 0x9e3779b97f4a7c15UL))) continue;
                            if (!line.Terminal) children.Add((line, action, line.Score + bias));
                            // In the middle of a chain costs are paid and gains are pending: not a result to plan for.
                            if (!Settled(line))
                            {
                                if (unsettled == null || line.Score > unsettled.Score) unsettled = line;
                                continue;
                            }
                            Improve(line);
                            if (Best == null || line.Score > Best.Score) Best = line;
                            if (!boardIndex.TryGetValue(line.BoardKey, out int index))
                            {
                                boardIndex[line.BoardKey] = Boards.Count;
                                Boards.Add(line);
                            }
                            else if (line.Score > Boards[index].Score) Boards[index] = line;
                        }
                    }
                    if (Truncated) break;
                }
                if (Truncated || children.Count == 0) break;

                children.Sort((a, b) => b.rank.CompareTo(a.rank));
                var next = new List<Line>();
                kept.Clear();
                for (int i = 0; i < children.Count && next.Count < Width; i++)
                {
                    var (line, from, _) = children[i];
                    kept.TryGetValue(from, out int siblings);
                    if (siblings >= MaxVariantsKept) continue;
                    if (!Reach(line)) continue;
                    kept[from] = siblings + 1;
                    line.State = Duel.SaveState();
                    next.Add(line);
                }
                // Old frontier states are no longer needed (Reach replays from the nearest state left).
                foreach (var node in frontier)
                {
                    if (node == Root) continue;
                    Duel.FreeState(node.State);
                    node.State = null;
                }
                frontier = next;
            }
            // Nothing settled within the budget: better an unfinished line than none.
            if (Best == null && unsettled != null)
            {
                Best = unsettled;
                Boards.Add(unsettled);
                Improve(unsettled);
            }
        }

        bool Settled(Line line)
        {
            if (line.Terminal) return true;
            byte id = line.Prompt[0];
            return id == OcgMsg.SelectIdleCmd || id == OcgMsg.SelectBattleCmd;
        }

        // Records the line's score for the root option it started with.
        public void Improve(Line line)
        {
            if (line.RootOption < 0) return;
            var root = RootOptions[line.RootOption];
            if (line.Score <= root.BestScore) return;
            root.BestScore = line.Score;
            root.BestBreakdown = line.Breakdown;
        }

        // Plays the opponent's next turn against the line's board and adds what its disruptions are worth to the score.
        // Null when there is nothing to probe (the duel is decided).
        public OcgDisruptionReport Probe(Line line, int maxSteps)
        {
            if (Math.Abs(line.Score) >= 1e6 || !Reach(line)) return null;
            var report = OcgDisruptionProbe.Evaluate(Duel, Me, line.Prompt, announceCodes, maxSteps);
            line.Score += report.ScoreBonus;
            line.Breakdown.DisruptionBonus = report.ScoreBonus;
            line.Breakdown.EffectiveDisruption = report.EffectiveDisruption;
            line.Breakdown.DisruptionSources = report.DistinctSources;
            line.Breakdown.Total = line.Score;
            return report;
        }

        // Brings the duel to the line's position, replaying from the nearest saved state (the core is deterministic).
        public bool Reach(Line line)
        {
            if (line.State != null) { Duel.LoadState(line.State); return true; }
            if (!Reach(line.Parent)) return false;
            return Play(line.Steps[0].Prompt, line.Steps[0].Reply, null, line.Steps, false, out _, out _, out _) == Stop.Done;
        }

        // Every reply from the root to the line's position.
        public static List<Step> Path(Line line)
        {
            var legs = new List<Line>();
            for (var n = line; n.Parent != null; n = n.Parent) legs.Add(n);
            var steps = new List<Step>();
            for (int i = legs.Count - 1; i >= 0; i--) steps.AddRange(legs[i].Steps);
            return steps;
        }

        // Plays one option of `node` to the next real decision: one line per card set tried, cheapest sets first.
        void Expand(Line node, OcgReply option, int rootOption, double hintAccum, Stopwatch clock, long timeLimitMs, List<Line> lines)
        {
            lines.Clear();
            variants.Clear();
            variantKeys.Clear();
            variants.Add(new Variant { State = node.State, Reply = option, Steps = new List<Step>() });
            int tried = 0;
            while (variants.Count > 0 && tried < MaxVariants)
            {
                if (tried > 0 && (Nodes >= NodeBudget || clock.ElapsedMilliseconds > timeLimitMs)) break;
                int pick = 0;
                for (int i = 1; i < variants.Count; i++) if (variants[i].Rank < variants[pick].Rank) pick = i;
                var v = variants[pick];
                variants.RemoveAt(pick);
                Duel.LoadState(v.State);
                var asked = v.Prompt ?? node.Prompt;
                bool isChoice = v.Prompt != null;
                while (true)
                {
                    var stop = Play(asked, v.Reply, v.Steps, null, isChoice, out var last, out bool terminal, out double decided);
                    if (stop == Stop.Choice)
                    {
                        // `choices` holds the alternatives, cheapest first. The same cards picked in another order
                        // lead to the same place.
                        if (!variantKeys.Add((ChoiceKey(preview) + v.Picked * 31) ^ (ulong)v.Steps.Count)) break;
                        var state = Duel.SaveState();
                        variantStates.Add(state);
                        for (int i = 1; i < choices.Count; i++)
                            variants.Add(new Variant { State = state, Prompt = last, Reply = choices[i], Steps = new List<Step>(v.Steps), Rank = v.Rank + i,
                                Picked = v.Picked + PickKey(preview, choices[i]) });
                        v.Picked += PickKey(preview, choices[0]);
                        v.Reply = choices[0];
                        asked = last;
                        isChoice = true;
                        continue;
                    }
                    Nodes++;
                    tried++;
                    if (stop == Stop.Dead) break;
                    var line = new Line { Parent = node, RootOption = rootOption, Steps = v.Steps, Prompt = last, HintAccum = hintAccum, Terminal = terminal };
                    if (decided != 0.0)
                    {
                        line.Score = decided;
                        line.Breakdown = new OcgScoreBreakdown { Total = decided, WinLoss = decided };
                        line.BoardFp = line.BoardKey = decided > 0 ? 1UL : 2UL;
                    }
                    else Evaluate(line);
                    lines.Add(line);
                    break;
                }
            }
            for (int i = 0; i < variantStates.Count; i++) Duel.FreeState(variantStates[i]);
            variantStates.Clear();
        }

        void Evaluate(Line line)
        {
            line.Breakdown = OcgPlanner.EvaluateBoard(Duel, Me, board, Goals, line.HintAccum, out line.Goal);
            line.Score = line.Breakdown.Total;
            line.BoardFp = board.Fingerprint();
            line.BoardKey = UnorderedKey();
        }

        // Boards with the same cards on the field and in hand are one result, whatever their columns or Graveyards:
        // otherwise the shortlist for the disruption probe fills up with copies of the same board.
        ulong UnorderedKey()
        {
            ulong key = 0;
            for (int p = 0; p < 2; p++)
            {
                var side = board.Players[p];
                ulong sum = 0;
                foreach (var c in side.MZone) if (c != null) sum += CardKey(c);
                foreach (var c in side.SZone) if (c != null) sum += CardKey(c);
                foreach (var c in side.Hand) sum += CardKey(c);
                key = (key ^ sum) * 1099511628211UL;
            }
            return key;
        }

        static ulong CardKey(OcgCardInfo c)
        {
            return Mix(new OcgCardRef { Code = c.Code, Controller = (byte)(c.FaceUp ? 1 : 0), Location = c.Location, Sequence = (byte)c.Overlay.Count });
        }

        // Answers `asked` with the reply and plays on until the player faces a real decision, the turn changes, or the
        // duel ends. Own replies are appended to `steps`, except those the core rejected.
        // With `script`, the player's replies are taken from it instead and play stops when it runs out.
        Stop Play(byte[] asked, OcgReply reply, List<Step> steps, List<Step> script, bool retryable,
            out byte[] last, out bool terminal, out double decided)
        {
            var duel = Duel;
            terminal = false;
            decided = 0.0;
            int scripted = 1;
            steps?.Add(new Step { Prompt = asked, Reply = reply, Turn = duel.Turn, Phase = duel.Phase });
            duel.Respond(reply);
            last = retryable ? asked : null;
            bool mine = true;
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
                    if (len <= 0) return Stop.Dead;
                    byte id = b[o];
                    if (id == OcgMsg.Win)
                    {
                        int winner = b[o + 1];
                        last = null;
                        terminal = true;
                        if (winner <= 1) decided = winner == Me ? 1e7 : -1e7;
                        return Stop.Done;
                    }
                    if (id == OcgMsg.Retry)
                    {
                        hasPrompt = true;
                        retries++;
                        if (mine && steps != null && steps.Count > 0) steps.RemoveAt(steps.Count - 1);
                    }
                    else if (OcgMsg.IsPrompt(id))
                    {
                        last = new byte[len];
                        Array.Copy(b, o, last, 0, len);
                        hasPrompt = true;
                        retries = 0;
                    }
                    o += len;
                }
                if (duel.Ended || (hasPrompt && last != null && duel.Turn != turn))
                {
                    last = null;
                    terminal = true;
                    return Stop.Done;
                }
                if (!hasPrompt) continue;
                if (last == null || retries > 50) return Stop.Dead;      // the option itself was rejected
                preview.Parse(last, 0);
                mine = preview.Player == Me;
                OcgReply r;
                if (mine && script != null)
                {
                    if (scripted >= script.Count) return Stop.Done;
                    r = script[scripted++].Reply;
                }
                else if (mine)
                {
                    var options = OcgPlanner.Options(preview, 0);
                    if (retries == 0)
                    {
                        if (options.Count >= 2) return Stop.Done;
                        if (options.Count == 0 && MaxVariants > 1)
                        {
                            OcgPlanner.CardSetOptions(preview, Goals, announceCodes, choices, MaxVariants);
                            if (choices.Count >= 2) return Stop.Choice;
                        }
                    }
                    r = options.Count == 1 && retries == 0 ? options[0] : OcgPlanner.ChooseSmartFallback(preview, retries, 0, announceCodes, Goals);
                    steps?.Add(new Step { Prompt = last, Reply = r, Turn = duel.Turn, Phase = duel.Phase });
                }
                else if (preview.Kind == OcgPromptKind.StageAsk) r = preview.Choose(preview.BotDefault);
                else if (preview.Kind == OcgPromptKind.SelectChain && !AnyForced(preview)) r = preview.Pass();
                // The opponent ends their turn with what they have. Playing it out at random would throw their cards
                // away and make every response look unnecessary.
                else if (preview.Kind == OcgPromptKind.IdleCommand || preview.Kind == OcgPromptKind.BattleCommand)
                    r = OcgSimpleBot.Passive(preview, retries, announceCodes);
                else r = OcgSimpleBot.Choose(preview, retries, 0, announceCodes);
                duel.Respond(r);
            }
            return Stop.Dead;
        }

        static bool AnyForced(OcgPrompt p)
        {
            foreach (var a in p.Activatable) if (a.Forced) return true;
            return false;
        }

        // Identifies a selection prompt regardless of the order cards are listed or were picked in.
        static ulong ChoiceKey(OcgPrompt p)
        {
            ulong open = 0, picked = 0;
            foreach (var c in p.Cards) open += Mix(c.Card);
            foreach (var c in p.Selected) picked += Mix(c.Card);
            return (open * 31 + picked) * 31 + (ulong)((int)p.Kind * 65536 + p.Min * 256 + p.Max);
        }

        static ulong PickKey(OcgPrompt p, OcgReply reply)
        {
            if (!reply.IsBytes) return 0;
            int must = p.Kind == OcgPromptKind.SelectSum ? p.Selected.Count : 0;
            ulong key = 0;
            for (int i = 1 + must; i < reply.Bytes.Length; i++)
                if (reply.Bytes[i] < p.Cards.Count) key += Mix(p.Cards[reply.Bytes[i]].Card);
            return key;
        }

        static ulong ReplyKey(ulong key, List<Step> steps)
        {
            foreach (var step in steps)
            {
                key = (key ^ (step.Reply.IsBytes ? Hash(step.Reply.Bytes) : (ulong)(uint)step.Reply.Value + 1)) * 1099511628211UL;
                key ^= key >> 29;
            }
            return key;
        }

        static ulong Mix(OcgCardRef c)
        {
            ulong h = ((ulong)c.Code << 32) | (uint)(c.Controller | (c.Location << 8) | (c.Sequence << 16));
            h = (h ^ (h >> 31)) * 0x9e3779b97f4a7c15UL;
            return h ^ (h >> 29);
        }

        static ulong Hash(byte[] bytes)
        {
            ulong h = 14695981039346656037UL;
            foreach (byte x in bytes) { h ^= x; h *= 1099511628211UL; }
            return h;
        }
    }
}
