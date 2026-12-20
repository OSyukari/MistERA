using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
#if !DUEL_BRIDGE
using UnityEngine;
using UnityEngine.Rendering;
using Line = MistEra.Duels.DeckAnalysis.ComboLine;
#endif

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        public sealed partial class ComboLine
        {
            // Freeze the scoring inputs here. Probing a free trigger can change
            // field and attack before the GPU returns or CPU fallback runs.
            internal uint weights;
            internal bool DeferWeights(int fieldCount, int handCount, int potential, int material)
            {
                if ((uint)(fieldCount | handCount | potential | material) > byte.MaxValue) return false;
                weights = (uint)fieldCount | (uint)handCount << 8 | (uint)potential << 16 | (uint)material << 24;
                return true;
            }

            internal void ResolveWeights()
            {
                if (weights == 0) return;
                priority += (int)(2 * (weights & 255) + 6 * ((weights >> 8) & 255) +
                    2 * ((weights >> 16) & 255) + 3 * (weights >> 24));
                weights = 0;
            }
        }

        private sealed partial class ComboSearch
        {
            bool deferWeights;
            List<ComboLine> deferred;
            ComboSearch[] workers;
            ParallelOptions Options => new ParallelOptions {
                MaxDegreeOfParallelism = Math.Max(1, Math.Min(Environment.ProcessorCount - 1, 8)),
                CancellationToken = cancellation
            };

            // Workers own all scratch lists. Commit in parent order so the branch
            // budget, immediate trigger scores and stable tie breaks remain serial.
            void ExpandParallel(List<ComboLine> frontier)
            {
                var options = Options;
                // Queue multiple parents per core so expensive branches don't
                // leave all other workers idle at the merge barrier.
                workers ??= new ComboSearch[options.MaxDegreeOfParallelism * 3];
                deferred ??= new List<ComboLine>();
                for (int first = 0; first < frontier.Count && !report.budgetReached;)
                {
                    // Bound speculation by the pass's remaining allowance. A parent
                    // that exhausts its share is replayed at its exact serial offset.
                    int remaining = budget - report.branches;
                    int count = Math.Min(Math.Min(workers.Length, frontier.Count - first), remaining / 32);
                    if (count < 2)
                    {
                        for (; first < frontier.Count && !report.budgetReached; first++) Expand(frontier[first]);
                        return;
                    }
                    int offset = budget - remaining / count;
                    Parallel.For(0, count, options, i =>
                    {
                        var worker = workers[i] ??= new ComboSearch(graph, setup, opponent, budget, defenseBudget,
                            retain, cancellation) {
                            player = player, early = early, components = components, deferred = new List<ComboLine>(),
                            planning = planning == null ? null : new Planning {
                                setSpells = planning.setSpells, availableOnly = planning.availableOnly }
                        };
                        worker.next.Clear();
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
                        if (worker.planning != null)
                        {
                            worker.planning.objective = planning.objective;
                            worker.planning.favorResponses = planning.favorResponses;
                        }
#endif
                        worker.deferred.Clear();
                        worker.sequence = 0;
                        worker.report.branches = offset;
                        worker.deferWeights = deferWeights;
                        worker.report.budgetReached = worker.report.unsupportedPrompt = worker.hasPaymentAlternative = false;
                        worker.paymentFocus = paymentFocus;
                        if (worker.planning != null) worker.planning.filtered = 0;
                        worker.Expand(frontier[first + i]);
                        worker.report.branches -= offset;
                    });
                    for (int i = 0; i < count && !report.budgetReached; i++)
                    {
                        var worker = workers[i];
                        if (worker.report.budgetReached || worker.report.branches > budget - report.branches)
                        {
                            Expand(frontier[first + i]);
                            continue;
                        }
                        report.branches += worker.report.branches;
                        report.unsupportedPrompt |= worker.report.unsupportedPrompt;
                        hasPaymentAlternative |= worker.hasPaymentAlternative;
                        if (planning != null) planning.filtered += worker.planning.filtered;
                        foreach (var line in worker.next) line.order += sequence;
                        sequence += worker.sequence;
                        next.AddRange(worker.next);
                        deferred.AddRange(worker.deferred);
                        worker.next.Clear();
                        worker.deferred.Clear();
                    }
                    first += count;
                }
            }

            bool SelectAccelerated(ComboAcceleration acceleration, int width, List<ComboLine> frontier)
            {
#if !DUEL_BRIDGE
                var ranking = acceleration.Rank(next, width);
#endif
                // Trigger probes don't change priority, readiness or shape. Publish
                // them in insertion order while Unity processes the ranking request.
                if (deferred?.Count > 0)
                {
                    EvaluateParallel(deferred);
                    deferred.Clear();
                }
#if DUEL_BRIDGE
                return false; // Same CPU selection as Unity without compute support.
#else
                bool selected = ranking != null && acceleration.Select(ranking, next, width, frontier);
                if (deferWeights)
                {
                    // CPU sorting consumes every priority. After a successful
                    // dispatch only surviving parents can affect later bonuses.
                    foreach (var line in selected ? frontier : next) line.ResolveWeights();
                    deferWeights = acceleration.GpuEnabled;
                }
                return selected;
#endif
            }

            void EvaluateParallel(List<ComboLine> frontier)
            {
                var ends = new DuelState[frontier.Count];
                Parallel.For(0, frontier.Count, Options, () => new List<Activation>(), (i, _, offers) =>
                {
                    var line = frontier[i];
                    if (line.board == null) ends[i] = Probe(line, offers);
                    return offers;
                }, _ => { });
                for (int i = 0; i < ends.Length; i++)
                    if (ends[i] != null) Publish(frontier[i], ends[i]);
            }
        }
    }

    // Scoped to the synchronous search worker. NPCs, diagnostics and the reference
    // solver don't participate, even when sharing a trained component library.
    internal sealed class ComboAcceleration
    {
        [ThreadStatic] internal static ComboAcceleration Current;
#if UNITY_EDITOR
        internal static int CompletedBatches;
        internal static bool ForceCpu = false;
        internal static long ReadbackTicks;
#endif
#if !DUEL_BRIDGE
        readonly SynchronizationContext main = SynchronizationContext.Current;
#endif
        readonly CancellationToken token;
        readonly Action<int> progress;
#if DUEL_BRIDGE
        internal bool GpuEnabled => false;
#else
        readonly Dictionary<string, int> shapes = new Dictionary<string, int>();
        readonly HashSet<string> selected = new HashSet<string>();
        ComputeShader shader;
        internal bool GpuEnabled => !ReferenceEquals(shader, null);
        Candidate[] input = Array.Empty<Candidate>();
        Pair[] zeros, output;
        ComputeBuffer candidates, winners, ranks;
        bool inFlight, retired;
#endif
        int percent, start, finish;
        int passOffset, passScale = 1;

        internal void BeginCalculatorPass(int index)
        {
            passOffset = index * 100;
            passScale = 2;
        }

        internal static ComputeShader RankShader;

        ComboAcceleration(CancellationToken token, Action<int> progress)
        {
            this.token = token;
            this.progress = progress;
#if !DUEL_BRIDGE
#if UNITY_EDITOR
            if (ForceCpu) return;
#endif
            if (SystemInfo.supportsComputeShaders && SystemInfo.supportsAsyncGPUReadback)
                shader = RankShader != null ? RankShader : Resources.Load<ComputeShader>("Duel/ComboRank");
#endif
        }

        internal static Task<T> Run<T>(Func<T> search, CancellationToken token, Action<int> progress)
        {
            if (progress == null) return Task.Run(search, token);
            return new ComboAcceleration(token, progress).Execute(search);
        }

        async Task<T> Execute<T>(Func<T> search)
        {
            token.ThrowIfCancellationRequested();
            progress(0);
            try
            {
                var result = await Task.Run(() =>
                {
                    Current = this;
                    try { return search(); }
                    finally { Current = null; }
                }, token);
                token.ThrowIfCancellationRequested();
                progress(100);
                return result;
            }
            finally
            {
                // Cancellation can end the worker before its pending readback.
                // Both this continuation and the callback run on Unity's thread.
#if !DUEL_BRIDGE
                retired = true;
                if (!inFlight) ReleaseBuffers();
#endif
            }
        }

        // Search passes may be cached, skipped or terminated early. Reserve the
        // final percentage for projection and successful return on Unity's thread.
        internal void Begin(int from, int to)
        {
            start = from;
            finish = to;
            Report(0, 1);
        }

        internal void Report(int done, int total)
        {
            int value = (passOffset + start + (finish - start) * done / total) / passScale;
            if (value <= percent) return;
            percent = value;
#if DUEL_BRIDGE
            if (!token.IsCancellationRequested) progress(value);
#else
            main.Post(_ => { if (!token.IsCancellationRequested) progress(value); }, null);
#endif
        }

#if !DUEL_BRIDGE
        struct Candidate { internal int priority, readiness, shape; internal uint weights; }
        internal struct Pair { internal int normal, developed; }

        internal Task<Pair[]> Rank(List<Line> lines, int width)
        {
            // Tiny batches cost more to transfer than to sort. Limit the pairwise
            // comparison kernel and keep the full CPU path for unusual score ranges.
            int length = lines.Count;
            if (!GpuEnabled || length < 256 || length > 8192) return null;
            shapes.Clear();
            if (input.Length < length)
                input = new Candidate[Math.Min(8192, Math.Max(length, input.Length * 2))];
            for (int i = 0; i < length; i++)
            {
                var line = lines[i];
                // Each packed byte contributes at most 255 times its weight.
                // Conservative bounds avoid evaluating the score twice.
                const int maxBase = short.MaxValue - byte.MaxValue * (2 + 6 + 2 + 3);
                if (line.priority < short.MinValue || line.priority > maxBase ||
                    (long)line.priority + line.readiness > maxBase) return null;
                if (!shapes.TryGetValue(line.shape, out int shape))
                    shapes.Add(line.shape, shape = shapes.Count);
                input[i] = new Candidate { priority = line.priority, readiness = line.readiness,
                    shape = shape, weights = line.weights };
            }
            // With fewer shapes the original algorithm also considers history keys.
            int count = shapes.Count;
            if (count < width) return null;
            var pending = new TaskCompletionSource<Pair[]>();
            main.Post(_ => Dispatch(length, count, width, pending), null);
            return pending.Task;
        }

        internal bool Select(Task<Pair[]> pending, List<Line> lines, int width, List<Line> frontier)
        {
#if UNITY_EDITOR
            long stamp = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            pending.Wait(token);
#if UNITY_EDITOR
            Interlocked.Add(ref ReadbackTicks, System.Diagnostics.Stopwatch.GetTimestamp() - stamp);
#endif
            var ranks = pending.Result;
            if (ranks == null) { shader = null; return false; }
            selected.Clear();
            for (int i = 0; i < width / 3 && ranks[i].developed != 0; i++)
            {
                int index = ranks[i].developed - 1;
                if ((uint)index >= lines.Count || lines[index].readiness <= 0 ||
                    !selected.Add(lines[index].shape)) return Invalid();
                var line = lines[index];
                frontier.Add(line);
            }
            for (int i = 0; i < width && frontier.Count < width; i++)
            {
                if (ranks[i].normal <= 0 || ranks[i].normal > lines.Count) break;
                var line = lines[ranks[i].normal - 1];
                if (selected.Add(line.shape)) frontier.Add(line);
            }
            if (frontier.Count != width) return Invalid();
#if UNITY_EDITOR
            Interlocked.Increment(ref CompletedBatches);
#endif
            return true;

            bool Invalid()
            {
                frontier.Clear();
                shader = null;
                return false;
            }
        }

        void ReleaseBuffers()
        {
            candidates?.Release();
            winners?.Release();
            ranks?.Release();
            candidates = winners = ranks = null;
        }

        // One batch at a time per search. Reuse staging and device memory between
        // depths. A restarted calculation has a separate set of buffers.
        void Dispatch(int length, int count, int width, TaskCompletionSource<Pair[]> pending)
        {
            void Finish(Pair[] result)
            {
                inFlight = false;
                if (retired) ReleaseBuffers();
                pending.TrySetResult(result);
            }
            if (retired || token.IsCancellationRequested) { pending.TrySetResult(null); return; }
            inFlight = true;
            try
            {
                int select = shader.FindKernel("SelectShapes"), rank = shader.FindKernel("RankShapes");
                if (candidates == null || candidates.count < length)
                {
                    ReleaseBuffers();
                    candidates = new ComputeBuffer(input.Length, 16);
                    winners = new ComputeBuffer(input.Length, 8);
                    zeros = new Pair[input.Length];
                }
                if (ranks == null || ranks.count != width)
                {
                    ranks?.Release();
                    ranks = new ComputeBuffer(width, 8);
                    output = new Pair[width];
                }
                candidates.SetData(input, 0, 0, length);
                winners.SetData(zeros, 0, 0, count);
                ranks.SetData(zeros, 0, 0, width);
                shader.SetInt("Count", length);
                shader.SetInt("Shapes", count);
                shader.SetInt("Width", width);
                shader.SetBuffer(select, "Candidates", candidates);
                shader.SetBuffer(select, "Winners", winners);
                shader.Dispatch(select, (length + 127) / 128, 1, 1);
                shader.SetBuffer(rank, "Winners", winners);
                shader.SetBuffer(rank, "Ranks", ranks);
                shader.Dispatch(rank, (count + 127) / 128, 1, 1);
                AsyncGPUReadback.Request(ranks, request =>
                {
                    Pair[] result = null;
                    try
                    {
                        if (!request.hasError && !token.IsCancellationRequested)
                        {
                            request.GetData<Pair>().CopyTo(output);
                            result = output;
                        }
                    }
                    finally { Finish(result); }
                });
            }
            catch (Exception ex)
            {
                Finish(null);
                Debug.LogWarning("Combo ranking reverted to CPU. " + ex.Message);
            }
        }
#endif
    }
}
