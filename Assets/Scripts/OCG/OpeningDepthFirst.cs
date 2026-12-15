#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Threading;

namespace MistEra.Duels
{
    internal sealed partial class OpeningStudy
    {
        internal int deferred;
        internal bool morePending;

        // Parent indices precede their children. Keep exactly the paths needed
        // to replay outstanding work, including other hands and other draw sizes.
        internal void Compact(CancellationToken token)
        {
            var nodes = memory.nodes;
            var keep = new bool[nodes.Count];
            for (int i = nodes.Count - 1; i >= 0; --i)
            {
                if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
                var node = nodes[i];
                if (!node.done) keep[i] = true;
                if (keep[i] && node.parent >= 0) keep[node.parent] = true;
            }

            int write = 0;
            var remap = new int[nodes.Count];
            for (int i = 0; i < nodes.Count; ++i)
            {
                var node = nodes[i];
                if (!keep[i])
                {
                    if (node.parent < 0) memory.completedHands.Add(node.hand);
                    continue;
                }
                if (node.parent >= 0) node.parent = remap[node.parent];
                else if (node.hand == hand) unfinished = true;
                remap[i] = write;
                nodes[write++] = node;
            }
            memory.retired += nodes.Count - write;
            nodes.RemoveRange(write, nodes.Count - write);
            pending.Clear();
        }
    }

    public sealed partial class DeckAnalysis
    {
#if UNITY_EDITOR
        internal static void CheckDepthFirst(CardsDB deck, OpeningMemory memory)
        {
            var graph = new DeckAnalysis(deck);
            var study = new OpeningStudy(memory, "1", true);
            Slice(graph, graph.Opening(new[] { 1 }), study, 32);
            var progress = study.Progress(true);
            if (progress.explored <= 5572 || progress.newExplored <= 0 || progress.pending <= 0 ||
                progress.explored + progress.pending != 65536 || !study.unfinished)
                throw new InvalidOperationException("Failed to advance a full legacy tree.");

            var traps = CardsDB.LoadJson(@"{""data"":[
                {""id"":1,""name"":""A"",""type"":""Trap Card"",""copies"":1},
                {""id"":2,""name"":""B"",""type"":""Trap Card"",""copies"":1},
                {""id"":3,""name"":""C"",""type"":""Trap Card"",""copies"":1}]}");
            graph = new DeckAnalysis(traps);
            var root = graph.Opening(new[] { 1, 2, 3 });
            var small = OpeningMemory.Load(null, traps, default, "dfs");
            const string key = "1,2,3";
            Slice(graph, root, new OpeningStudy(small, key, true), 5);
            if (!small.nodes.Exists(n => !n.done && n.parent == 0) ||
                !small.nodes.Exists(n => !n.done && n.parent > 0))
                throw new InvalidOperationException("Expected deeper work before finishing the siblings.");
            var invalid = new OpeningMemory.Node { parent = 0, play = new ComboPlay { source = int.MaxValue } };
            small.nodes.Add(invalid);
            var blocked = new OpeningStudy(small, key, true);
            Slice(graph, root, blocked, 1);
            if (!blocked.morePending || blocked.deferred != 1 || blocked.Progress(true).newExplored != 0)
                throw new InvalidOperationException("A stale tail must yield to older siblings.");
            Slice(graph, root, new OpeningStudy(small, key, true) { deferred = blocked.deferred }, 100);
            if (small.nodes.Count != 2 || !small.nodes.Remove(invalid))
                throw new InvalidOperationException("Expected only the stale path and its root.");
            new OpeningStudy(small, key, true).Compact(default);
            var finished = new OpeningStudy(small, key, true);
            if (!finished.resumed || small.nodes.Count != 0 || small.retired < 6 || finished.pending.Count != 0)
                throw new InvalidOperationException("A completed hand must stay closed.");

            static void Slice(DeckAnalysis graph, DuelState root, OpeningStudy study, int budget)
            {
                new ComboSearch(graph, null, null, budget, ComboTraining.ProbeBudget, ComboTraining.DisplayLimit, default)
                    { planning = new Planning { availableOnly = true } }.Continue(root, study);
                study.Compact(default);
            }
        }
#endif

        private sealed partial class ComboSearch
        {
            // One bounded slice. The tail is the top of the stack, including
            // after a save/reload. No DuelState or comparison cache is persisted.
            private ComboReport ContinueDepthFirst(DuelState root, OpeningStudy study)
            {
                player = root.ActivePlayer;
                report.owner = graph;
                report.origin = root;
                var nodes = study.memory.nodes;
                var closed = new LearningEquivalence();
                var path = new Stack<ComboPlay>(ComboTraining.Depth);
                int examined = 0;
                for (int cursor = study.pending.Count - 1 - study.deferred; cursor >= 0 && !report.budgetReached && examined < budget; cursor--)
                {
                    cancellation.ThrowIfCancellationRequested();
                    study.deferred++;
                    study.morePending = cursor > 0;
                    int index = study.pending[cursor];
                    path.Clear();
                    for (int i = index; nodes[i].parent >= 0; i = nodes[i].parent) path.Push(nodes[i].play);
                    var line = new ComboLine { position = root, plays = Array.Empty<ComboPlay>() };
                    foreach (var play in path)
                    {
                        var state = line.position.AnonymousFork(line.unknown).Fork();
                        if ((uint)play.source >= state.Count || !play.Replay(state))
                        {
                            study.memory.limited = true;
                            line = null;
                            break;
                        }
                        line = Child(line, play, state, play.choices);
                    }
                    if (line == null) { examined++; continue; }
                    Measure(line);
                    Visit(line, index);
                }
                return report;

                bool Visit(ComboLine line, int index)
                {
                    cancellation.ThrowIfCancellationRequested();
                    examined++;
                    if (line.plays.Count != 0 && line.board == null) Evaluate(line);
                    var node = index < 0 ? null : nodes[index];
                    if (line.plays.Count == ComboTraining.Depth || closed.Contains(line))
                    {
                        if (node != null) node.done = true;
                        return true;
                    }

                    next.Clear();
                    report.unsupportedPrompt = false;
                    Expand(line);
                    if (report.budgetReached) return false;
                    if (node != null && next.Count > OpeningMemory.MaxNodes - nodes.Count)
                    {
                        study.memory.limited = true;
                        return false;
                    }
                    // Keep a partially supported parent pending. Explore its
                    // supported choices for witnesses without persisting a
                    // partial child list that could duplicate on retry.
                    bool complete = !report.unsupportedPrompt;
                    if (!complete) study.memory.limited = true;
                    bool persist = complete && node != null;
                    if (persist) node.done = true;
                    if (next.Count == 0)
                    {
                        if (complete) closed.Remember(line);
                        return complete;
                    }

                    // Store the best continuation last. Keep even low-ranked
                    // siblings until they have been proved closed or equivalent.
                    next.Sort((a, b) => {
                        int c = (a.priority + a.readiness).CompareTo(b.priority + b.readiness);
                        return c != 0 ? c : b.order.CompareTo(a.order);
                    });
                    var children = next.ToArray();
                    int start = nodes.Count;
                    if (persist)
                        foreach (var child in children)
                            nodes.Add(new OpeningMemory.Node { parent = index, play = child.plays[child.plays.Count - 1] });
                    for (int i = children.Length - 1; i >= 0; i--)
                    {
                        if (report.budgetReached || examined >= budget) return false;
                        if (!Visit(children[i], persist ? start + i : -1)) complete = false;
                    }
                    if (complete) closed.Remember(line);
                    return complete;
                }
            }
        }
    }
}
#endif
