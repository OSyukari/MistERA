#if !DUEL_BRIDGE
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MistEra.Duels
{
    public sealed partial class EraDuelHost
    {
        internal static Task<OpeningProgress> ReadOpeningProgressAsync(DeckCatalog catalog, DuelDecks.Draft draft,
            CancellationToken token, string identity, bool unsaved, string preset, int turn)
            => InspectOpeningAsync(catalog, draft, draft.Json(), token, identity, unsaved, preset, turn, null);

        static Task<OpeningProgress> InspectOpeningAsync(DeckCatalog catalog, DuelDecks.Draft draft, string json,
            CancellationToken token, string identity, bool unsaved, string preset, int turn,
            Action<CardsDB, OpeningMemory> inspect)
        {
            string directory = PlayerKnowledge(_ => { });
            if (string.IsNullOrEmpty(directory)) return Task.FromResult(new OpeningProgress());
            if (preset != "standard") directory = Path.Combine(directory, "Phased");
            string path = DisruptionSearch.DirectoryFor(directory, preset, turn);
            return Task.Run(() =>
            {
                var deck = catalog.FromDraftJson(json);
                openingWriter.Wait(token);
                try
                {
                    var memory = OpeningMemory.Load(path, deck, token, identity);
                    if (unsaved && editing.TryGetValue(draft, out var modes) && modes.TryGetValue(path, out var versions))
                        RestoreDraft(memory, versions);
                    inspect?.Invoke(deck, memory);
                    var stats = new OpeningStudy(memory, null).Progress(!unsaved);
                    stats.previousPercent = stats.percent;
                    stats.newExplored = 0;
                    stats.limited = memory.limited;
                    return stats;
                }
                finally { openingWriter.Release(); }
            }, token);
        }

        // Capture a single deck version. Re-enter Unity's context between batches for
        // the accelerator, releasing the writer and saving each completed batch.
        internal static async Task<OpeningProgress> LearnDeckAsync(DeckCatalog catalog, DuelDecks.Draft draft,
            CancellationToken token, string identity, bool unsaved, string preset, int turn,
            Action<OpeningProgress> coverage)
        {
            token.ThrowIfCancellationRequested();
            string json = draft.Json();
            int size = Math.Min(draft.HandSize, draft.Main);
            if (size <= 0) throw new InvalidOperationException("No opening hand.");
            OpeningPlan plan = null;
            int[] next = null;
            var latest = await InspectOpeningAsync(catalog, draft, json, token, identity, unsaved, preset, turn,
                (deck, memory) =>
                {
                    var pool = new List<int>();
                    foreach (var card in deck.data)
                        if (card.recipe == null)
                            for (int i = 0; i < card.copies; i++) pool.Add(card.id);
                    plan = new OpeningPlan(pool.ToArray(), size);
                    plan.Resume(memory);
                    next = plan.Next(token);
                });
            if (plan == null) throw new InvalidOperationException("Opening knowledge unavailable.");
            if (next == null) latest.limited = plan.stalled;
            var deferred = new Dictionary<int[], int>();
            while (next != null)
            {
                token.ThrowIfCancellationRequested();
                var hand = next;
                deferred.TryGetValue(hand, out int skip);
                deferred.Remove(hand);
                next = null;
                await SearchOpeningAsync(catalog, draft, json, hand, null, token, _ => { },
                    identity, coverage, unsaved, preset, turn, preset != "standard", (study, stats) =>
                    {
                        latest = stats;
                        if (!unsaved && !stats.saved) return;
                        if (study.unfinished && stats.newExplored > 0) plan.Requeue(hand);
                        else if (study.unfinished && study.morePending)
                        {
                            // No nodes changed, so this hand's pending order is
                            // stable across compaction and the next reload.
                            deferred.Add(hand, study.deferred);
                            plan.Requeue(hand);
                        }
                        else if (study.unfinished) plan.stalled = true;
                        plan.frontierSize = study.memory.nodes.Count;
                        next = plan.Next(token);
                        // An old search-limit flag or winner eviction does not
                        // mean this traversal failed to finish its openings.
                        if (next == null) stats.limited = plan.stalled;
                    }, skip);
            }
            token.ThrowIfCancellationRequested();
            return latest;
        }

        // Alternate unseen legal multisets and unfinished hands. Random draws
        // give broad coverage early. Ordered enumeration proves exhaustion even
        // when only one rare hand remains. Neither uses the game's random stream.
        sealed class OpeningPlan
        {
            readonly int[] pool, indices;
            readonly Random random = new Random();
            readonly HashSet<string> seen = new HashSet<string>();
            readonly Queue<int[]> pending = new Queue<int[]>();
            bool resume = true, exhausted;
            internal bool stalled;
            internal int frontierSize;

            internal OpeningPlan(int[] pool, int size)
            {
                if (size <= 0 || size > pool.Length) throw new ArgumentOutOfRangeException(nameof(size));
                this.pool = pool;
                Array.Sort(pool);
                indices = new int[size];
                for (int i = 0; i < size; i++) indices[i] = i;
            }

            internal void Resume(OpeningMemory memory)
            {
                seen.UnionWith(memory.completedHands);
                frontierSize = memory.nodes.Count;
                var queued = new HashSet<string>();
                foreach (var node in memory.nodes)
                {
                    if (node.parent < 0) seen.Add(node.hand);
                    if (node.done) continue;
                    var root = node;
                    while (root.parent >= 0) root = memory.nodes[root.parent];
                    if (!queued.Add(root.hand)) continue;
                    var ids = root.hand.Split(',');
                    if (ids.Length != indices.Length) continue;
                    var hand = new int[ids.Length];
                    int start = 0;
                    bool valid = true;
                    for (int i = 0; i < ids.Length; i++)
                    {
                        if (!int.TryParse(ids[i], out hand[i]) || hand[i] <= 0 ||
                            (start = Array.IndexOf(pool, hand[i], start)) < 0) { valid = false; break; }
                        start++;
                    }
                    if (valid) Requeue(hand);
                }
            }

            internal void Requeue(int[] hand) => pending.Enqueue(hand);

            internal int[] Next(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                // Round-robin a bounded set of hands. Drain a large legacy
                // frontier before adding more roots, leaving room for DFS.
                if (pending.Count != 0 && (resume || pending.Count >= 12 ||
                    frontierSize >= OpeningStudy.Capacity / 2))
                {
                    resume = false;
                    return pending.Dequeue();
                }
                resume = true;
                if (frontierSize >= OpeningMemory.MaxNodes)
                {
                    stalled = true;
                    return null;
                }
                if (!exhausted)
                {
                    var hand = new int[indices.Length];
                    var draw = (int[])pool.Clone();
                    for (int attempt = 0; attempt < 8; attempt++)
                    {
                        for (int i = 0; i < hand.Length; i++)
                        {
                            int j = random.Next(i, draw.Length);
                            (draw[i], draw[j]) = (draw[j], draw[i]);
                            hand[i] = draw[i];
                        }
                        Array.Sort(hand);
                        if (seen.Add(string.Join(",", hand))) return hand;
                    }
                    while (!exhausted)
                    {
                        token.ThrowIfCancellationRequested();
                        for (int i = 0; i < indices.Length; i++) hand[i] = pool[indices[i]];
                        exhausted = !Advance();
                        if (seen.Add(string.Join(",", hand))) return hand;
                    }
                }
                return pending.Count == 0 ? null : pending.Dequeue();
            }

            bool Advance()
            {
                for (int i = indices.Length - 1; i >= 0; i--)
                {
                    int j = indices[i] + 1;
                    while (j < pool.Length && pool[j] == pool[indices[i]]) j++;
                    if (pool.Length - j < indices.Length - i) continue;
                    for (; i < indices.Length; i++) indices[i] = j++;
                    return true;
                }
                return false;
            }
        }
    }
}
#endif
