using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;

namespace MistEra.Duels
{
    public static class DeckProbability
    {
        public sealed class Category
        {
            public string Name = "";
            public int Min = 1;
            public int Max = int.MaxValue;
            public readonly List<int> CardIds = new List<int>();
        }

        public readonly struct Result
        {
            public readonly double Joint;
            public readonly double[] Rates;

            internal Result(double joint, double[] rates)
            {
                Joint = joint;
                Rates = rates;
            }
        }

        // A group contains all physical copies with exactly the same category membership.
        sealed class Group
        {
            internal readonly int[] Members;
            internal int Copies;
            internal Group(List<int> members) => Members = members.ToArray();
        }

        // Capture on the UI thread. The worker never reads a live draft or Unity object.
        public sealed class Snapshot
        {
            readonly int population, hand;
            readonly int[] min, max, matching;
            readonly Group[] groups;

            public Snapshot(DuelDecks.Draft draft)
            {
                population = draft.Main;
                hand = Math.Min(population, Math.Max(0, draft.HandSize));
                int count = draft.Categories.Count;
                min = new int[count];
                max = new int[count];
                matching = new int[count];
                var memberships = new Dictionary<int, List<int>>();
                for (int i = 0; i < count; i++)
                {
                    var category = draft.Categories[i];
                    min[i] = Math.Max(0, category.Min);
                    max[i] = Math.Min(hand, category.Max);
                    foreach (int id in category.CardIds)
                    {
                        int copies = draft.MainCopies(id);
                        if (copies == 0) continue;
                        if (!memberships.TryGetValue(id, out var members))
                            memberships.Add(id, members = new List<int>());
                        if (members.Count > 0 && members[members.Count - 1] == i) continue;
                        members.Add(i);
                        matching[i] += copies;
                    }
                }
                var grouped = new Dictionary<string, Group>();
                foreach (var entry in memberships)
                {
                    string key = string.Join(",", entry.Value);
                    if (!grouped.TryGetValue(key, out var group))
                        grouped.Add(key, group = new Group(entry.Value));
                    group.Copies += draft.MainCopies(entry.Key);
                }
                groups = grouped.Values.ToArray();
            }

            public Result Calculate(CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rates = new double[min.Length];
                if (rates.Length == 0) return new Result(1, rates);
                // Enumerate the smaller side of a draw, using symmetry when most cards are drawn.
                int sample = Math.Min(hand, population - hand);
                var total = Choices(population, sample, cancellationToken)[sample];
                long minimum = 0;
                bool possible = true;
                for (int i = 0; i < rates.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    minimum += min[i];
                    if (min[i] > max[i] || min[i] > matching[i]) { possible = false; continue; }
                    var hits = Choices(matching[i], sample, cancellationToken);
                    var misses = Choices(population - matching[i], sample, cancellationToken);
                    BigInteger valid = 0;
                    for (int j = Math.Max(0, sample - misses.Length + 1); j < hits.Length; j++)
                    {
                        int drawn = sample == hand ? j : matching[i] - j;
                        if (drawn >= min[i] && drawn <= max[i]) valid += hits[j] * misses[sample - j];
                    }
                    rates[i] = Rate(valid, total);
                }
                if (!possible || minimum > hand) return new Result(0, rates);
                if (rates.Length == 1) return new Result(rates[0], rates);

                // Independent components can be convolved by draw count alone. Keep overlapping
                // memberships together so a hand with multiple assignments still contributes once.
                var ways = new BigInteger[] { 1 };
                int unmatched = population;
                foreach (var component in Components())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int copies = component.Sum(g => g.Copies);
                    unmatched -= copies;
                    var counts = CountComponent(component, copies, sample, cancellationToken);
                    var next = new BigInteger[Math.Min(sample + 1, ways.Length + counts.Length - 1)];
                    for (int i = 0; i < ways.Length; i++)
                    {
                        if (ways[i].IsZero) continue;
                        cancellationToken.ThrowIfCancellationRequested();
                        for (int j = 0; j < counts.Length && i + j <= sample; j++)
                            next[i + j] += ways[i] * counts[j];
                    }
                    ways = next;
                }
                var others = Choices(unmatched, sample, cancellationToken);
                BigInteger successes = 0;
                for (int i = Math.Max(0, sample - others.Length + 1); i < ways.Length; i++)
                    successes += ways[i] * others[sample - i];
                return new Result(Rate(successes, total), rates);
            }

            IEnumerable<List<Group>> Components()
            {
                var byCategory = new List<Group>[min.Length];
                foreach (var group in groups)
                    foreach (int index in group.Members)
                        (byCategory[index] ??= new List<Group>()).Add(group);
                var seen = new HashSet<Group>();
                foreach (var group in groups)
                {
                    if (!seen.Add(group)) continue;
                    var connected = new List<Group> { group };
                    for (int i = 0; i < connected.Count; i++)
                        foreach (int index in connected[i].Members)
                        {
                            if (byCategory[index] == null) continue;
                            foreach (var other in byCategory[index])
                                if (seen.Add(other)) connected.Add(other);
                            byCategory[index] = null;
                        }
                    yield return connected;
                }
            }

            BigInteger[] CountComponent(List<Group> component, int copies, int sample, CancellationToken token)
            {
                var indices = component.SelectMany(g => g.Members).Distinct().ToArray();
                int lower = indices.Sum(i => min[i]);
                int upper = (int)Math.Min(copies, indices.Sum(i => (long)max[i]));
                var counts = new BigInteger[Math.Min(copies, sample) + 1];
                bool omitted = sample != hand;
                int first = Math.Max(sample - (population - copies), omitted ? copies - upper : lower);
                int last = Math.Min(counts.Length - 1, omitted ? copies - lower : upper);
                if (first > last) return counts;
                int n = component.Count;
                if (n == 1)
                {
                    // All copies can serve any category in this component.
                    var binomial = Choices(copies, last, token);
                    Array.Copy(binomial, first, counts, first, last - first + 1);
                    return counts;
                }

                var flow = new Allocation(component, indices, min, max);
                var choices = component.Select(g => Choices(g.Copies, last, token)).ToArray();
                var drawn = new int[n];
                var remaining = new int[n + 1];
                for (int i = n - 1; i >= 0; i--) remaining[i] = remaining[i + 1] + component[i].Copies;
                var used = new int[n + 1];
                var weights = new BigInteger[n + 1];
                weights[0] = 1;
                var next = new int[n];
                // Traverse distinct group counts iteratively. Each leaf represents the product
                // of the groups' binomial coefficients, regardless of how it can be allocated.
                int depth = 0;
                while (depth >= 0)
                {
                    token.ThrowIfCancellationRequested();
                    int k = next[depth]++;
                    if (k >= choices[depth].Length || used[depth] + k > last)
                    {
                        depth--;
                        continue;
                    }
                    drawn[depth] = omitted ? component[depth].Copies - k : k;
                    used[depth + 1] = used[depth] + k;
                    weights[depth + 1] = weights[depth] * choices[depth][k];
                    if (depth + 1 < n)
                    {
                        depth++;
                        next[depth] = Math.Max(0, first - used[depth] - remaining[depth + 1]);
                    }
                    else if (used[n] >= first && flow.Feasible(drawn, (omitted ? copies - used[n] : used[n]) - lower, token))
                        counts[used[n]] += weights[n];
                }
                return counts;
            }
        }

        // Exact integer counting until the final display conversion.
        static BigInteger[] Choices(int n, int limit, CancellationToken token)
        {
            var values = new BigInteger[Math.Min(n, limit) + 1];
            values[0] = 1;
            for (int i = 1; i < values.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                values[i] = values[i - 1] * (n - i + 1) / i;
            }
            return values;
        }

        static double Rate(BigInteger count, BigInteger total)
        {
            if (count == total) return 1;
            if (count.IsZero) return 0;
            if (!double.IsInfinity((double)total)) return (double)count / (double)total;
            return Math.Exp(BigInteger.Log(count) - BigInteger.Log(total));
        }

        // Integral flow from groups to eligible categories. Each minimum goes directly to
        // the sink. The shared overflow route accepts exactly the remaining drawn copies.
        // A complete flow therefore satisfies all minima and never exceeds a maximum.
        sealed class Allocation
        {
            readonly List<int>[] edges;
            readonly List<int> target = new List<int>(), capacity = new List<int>();
            readonly int[] residual, path, queue;
            readonly int sink, overflowEdge;

            public Allocation(List<Group> groups, int[] indices, int[] min, int[] max)
            {
                int overflow = groups.Count + indices.Length + 1;
                sink = overflow + 1;
                edges = new List<int>[sink + 1];
                for (int i = 0; i <= sink; i++) edges[i] = new List<int>();
                for (int i = 0; i < groups.Count; i++) Add(0, i + 1, 0);
                var nodes = new Dictionary<int, int>();
                foreach (int index in indices)
                {
                    int node = groups.Count + nodes.Count + 1;
                    nodes.Add(index, node);
                    Add(node, sink, min[index]);
                    Add(node, overflow, max[index] - min[index]);
                }
                for (int i = 0; i < groups.Count; i++)
                    foreach (int index in groups[i].Members)
                        Add(i + 1, nodes[index], groups[i].Copies);
                overflowEdge = capacity.Count;
                Add(overflow, sink, 0);
                residual = new int[capacity.Count];
                path = new int[edges.Length];
                queue = new int[edges.Length];
            }

            void Add(int from, int to, int limit)
            {
                // Each forward edge and its reverse are consecutive.
                edges[from].Add(target.Count);
                target.Add(to);
                capacity.Add(limit);
                edges[to].Add(target.Count);
                target.Add(from);
                capacity.Add(0);
            }

            internal bool Feasible(int[] drawn, int extra, CancellationToken token)
            {
                capacity.CopyTo(residual);
                int required = 0;
                for (int i = 0; i < drawn.Length; i++)
                {
                    residual[edges[0][i]] = drawn[i];
                    required += drawn[i];
                }
                residual[overflowEdge] = extra;
                while (required > 0)
                {
                    token.ThrowIfCancellationRequested();
                    Array.Fill(path, -1);
                    path[0] = 0;
                    int end = 1;
                    for (int i = 0; i < end && path[sink] < 0; i++)
                        foreach (int edge in edges[queue[i]])
                        {
                            int node = target[edge];
                            if (residual[edge] == 0 || path[node] >= 0) continue;
                            path[node] = edge;
                            queue[end++] = node;
                        }
                    if (path[sink] < 0) return false;
                    int step = required;
                    for (int node = sink; node != 0; node = target[path[node] ^ 1])
                        step = Math.Min(step, residual[path[node]]);
                    for (int node = sink; node != 0; node = target[path[node] ^ 1])
                    {
                        residual[path[node]] -= step;
                        residual[path[node] ^ 1] += step;
                    }
                    required -= step;
                }
                return true;
            }
        }
    }
}
