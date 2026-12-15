using System;
using System.Collections.Generic;
using System.Text;

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        // A route has no physical slot numbers. Duplicate copies and alternative materials
        // are bound by the engine at the moment an action is considered.
        public sealed class Component
        {
            public int sourceId { get; internal set; }
            public PieceRole roles { get; internal set; }
            public IReadOnlyList<(int id, CardZone zone)> products { get; internal set; }
            public IReadOnlyList<(int id, CardZone zone)> consumed { get; internal set; }
            public int length => steps.Length;
            internal string[] steps;
            internal readonly List<Component> next = new List<Component>();
        }

        internal readonly struct ComponentMatch
        {
            internal readonly Component part;
            internal readonly int offset, matched;
            internal ComponentMatch(Component part, int offset, int matched)
            {
                this.part = part;
                this.offset = offset;
                this.matched = matched;
            }
        }

        public ComponentLibrary CompileComponents(params ComboReport[] discoveries)
        {
            if (discoveries == null || discoveries.Length == 0) throw new ArgumentException(nameof(discoveries));
            var result = new ComponentLibrary(this);
            foreach (var report in discoveries)
            {
                if (report == null || report.owner != this || report.origin == null)
                    throw new ArgumentException("Use discovery reports from this deck analysis.");
                foreach (var line in report.lines) result.Add(report.origin, line);
                foreach (var line in report.depthLeaders) result.Add(report.origin, line);
            }
            return result;
        }

        public sealed partial class ComponentLibrary
        {
            private readonly DeckAnalysis graph;
            private readonly Dictionary<string, Component> parts = new Dictionary<string, Component>();
            private readonly Dictionary<string, List<ComponentMatch>> entries = new Dictionary<string, List<ComponentMatch>>();
            private readonly HashSet<(PlayKind,int,int)> actions = new HashSet<(PlayKind,int,int)>();
            public int Count => parts.Count;
            public IEnumerable<Component> Components => parts.Values;

            internal ComponentLibrary(DeckAnalysis graph) { this.graph = graph; }

            private static (PlayKind,int,int) Key(ComboPlay move) =>
                (move.kind, move.cardId, move.activation.abilityIndex);

            internal bool Allows(ComboPlay move)
            {
                if (actions.Contains(Key(move))) return true;
                if (move.kind != PlayKind.Activate) return false;
                var ability = graph[move.cardId].abilities[move.activation.abilityIndex].definition;
                // A newly searched extender may have no learned sequence of its
                // own. Its legal summon can reconnect two known components.
                return ability.mandatory || ability.inherent;
            }

            private bool portablePatterns;
            private static string Pattern(DuelState before, ComboPlay move, bool portable = false)
            {
                var key = new StringBuilder();
                int viewer = before.ActivePlayer;
                key.Append((int)move.kind).Append('/').Append(move.cardId).Append('/').Append((int)before.Zone(move.source));
                void Card(int slot)
                {
                    if (slot < 0) key.Append(":-");
                    else key.Append(':').Append(before.VisibleId(viewer, slot)).Append('@').Append((int)before.Zone(slot));
                }
                void Group(int[] slots)
                {
                    if (slots == null) return;
                    var ids = new int[slots.Length];
                    for (int i = 0; i < slots.Length; i++)
                        ids[i] = slots[i] < before.Count ? before.VisibleId(viewer, slots[i]) : 0;
                    Array.Sort(ids);
                    foreach (int id in ids) key.Append('+').Append(id);
                }
                if (move.kind == PlayKind.Activate)
                {
                    var a = move.activation;
                    key.Append('/').Append(a.abilityIndex).Append('/').Append(a.costId);
                    Card(a.target);
                    Card(a.secondTarget);
                    if (portable && (a.costs != null || a.targets != null))
                    {
                        // Preserve group boundaries with anonymous separators.
                        // ReadSteps includes every positive ID in the hash set.
                        key.Append("+0");
                        Group(a.costs);
                        key.Append("+0");
                        Group(a.targets);
                    }
                }
                Group(move.materials);
                foreach (var d in move.choices)
                {
                    key.Append(d.accept ? '>' : '<').Append(d.selectedId);
                    Group(d.group);
                }
                return key.ToString();
            }

            // A projected route may diverge when replayed without placement
            // decisions. Keep only its verifiable prefix and never bind a hidden draw.
            private bool Portable(DuelState s, ComboLine line, ComboPlay move)
            {
                bool Known(int slot) => (uint)slot < s.Count && !line.IsUnseenDraw(slot);
                bool GroupKnown(int[] slots)
                {
                    if (slots != null)
                        foreach (int slot in slots)
                            if (!Known(slot) || s.VisibleId(s.ActivePlayer, slot) == 0) return false;
                    return true;
                }
                if (move.kind == PlayKind.Position || !Known(move.source) ||
                    s.VisibleId(s.ActivePlayer, move.source) != move.cardId ||
                    !graph.pieces.TryGetValue(move.cardId, out var piece) || !GroupKnown(move.materials)) return false;
                if (move.kind == PlayKind.Activate)
                {
                    var a = move.activation;
                    if ((uint)a.abilityIndex >= piece.abilities.Count ||
                        a.target >= 0 && !Known(a.target) || a.secondTarget >= 0 && !Known(a.secondTarget) ||
                        a.cost >= 0 && (!Known(a.cost) || s.EraCard(a.cost).id == 0) ||
                        !GroupKnown(a.costs) || !GroupKnown(a.targets)) return false;
                }
                foreach (var d in move.choices)
                    if (d.slot >= 0 && (line.IsUnseenDraw(d.slot) || d.slot < s.Count && s.EraCard(d.slot).id == 0) ||
                        !GroupKnown(d.group)) return false;
                return true;
            }

            internal void Add(DuelState opening, ComboLine line, bool learning = false)
            {
                var s = opening.Fork();
                int player = opening.ActivePlayer;
                Component previous = null;
                int start = 0;
                while (start < line.plays.Count)
                {
                    // Keep a summon and its immediate follow-ups together. A fresh
                    // summon starts a new piece. Effects can also be entry points.
                    int end = start + 1;
                    while (end < line.plays.Count && end - start < 4 &&
                           line.plays[end].kind == PlayKind.Activate) end++;
                    var steps = new string[end - start];
                    var before = s.Fork();
                    PieceRole roles = PieceRole.None;
                    for (int i = start; i < end; i++)
                    {
                        var move = line.plays[i];
                        // Position changes and placement-specific continuations
                        // cannot be represented by the portable module format.
                        if (learning && !Portable(s, line, move)) return;
                        steps[i - start] = Pattern(s, move, learning);
                        var piece = graph[move.cardId];
                        roles |= move.kind == PlayKind.Activate ? piece.abilities[move.activation.abilityIndex].roles : piece.roles;
                        if (!move.Replay(s))
                        {
                            if (learning) return;
                            throw new InvalidOperationException("Discovery replay diverged.");
                        }
                    }
                    for (int i = start; i < end; i++) actions.Add(Key(line.plays[i]));
                    string key = string.Join("|", steps);
                    if (!parts.TryGetValue(key, out var part))
                    {
                        var produced = new List<(int, CardZone)>();
                        var spent = new List<(int, CardZone)>();
                        for (int i = 0; i < s.Count; i++)
                        {
                            if (s.Controller(i) != player || line.IsUnseenDraw(i) ||
                                i < before.Count && s.Zone(i) == before.Zone(i)) continue;
                            int oldId = i < before.Count ? before.VisibleId(player, i) : 0, id = s.VisibleId(player, i);
                            if (oldId != 0) spent.Add((oldId, before.Zone(i)));
                            if (id != 0) produced.Add((id, s.Zone(i)));
                        }
                        part = new Component { steps = steps, sourceId = line.plays[start].cardId,
                            roles = roles, products = produced.AsReadOnly(), consumed = spent.AsReadOnly() };
                        parts.Add(key, part);
                        for (int i = 0; i < steps.Length; i++)
                        {
                            if (!entries.TryGetValue(steps[i], out var list))
                                entries.Add(steps[i], list = new List<ComponentMatch>());
                            list.Add(new ComponentMatch(part, i, 1));
                        }
                    }
                    if (previous != null && !previous.next.Contains(part)) previous.next.Add(part);
                    previous = part;
                    start = end;
                }
            }

            // Matching only biases retention. Actual endboards are compared by the
            // defense probe, even when a new combination has no recorded successor.
            internal void Advance(ComboLine parent, ComboLine line)
            {
                var move = line.plays[line.plays.Count - 1];
                line.progress = Match(parent.position, move, parent.progress, out int priority);
                line.priority += priority;
            }

            internal List<ComponentMatch> Match(DuelState before, ComboPlay move, List<ComponentMatch> previous,
                out int priority)
            {
                priority = 0;
                if (!entries.TryGetValue(Pattern(before, move, portablePatterns), out var starts)) return null;
                int best = 0;
                var progress = new List<ComponentMatch>(starts.Count);
                foreach (var match in starts)
                {
                    int length = 1;
                    if (previous != null)
                        foreach (var prev in previous)
                        {
                            bool follows = match.offset > 0 ?
                                prev.part == match.part && prev.offset + 1 == match.offset :
                                prev.offset + 1 == prev.part.length && prev.part.next.Contains(match.part);
                            if (follows) length = Math.Max(length, prev.matched + 1);
                        }
                    progress.Add(new ComponentMatch(match.part, match.offset, length));
                    best = Math.Max(best, length);
                }
                priority = 8 * Math.Min(8, best);
                return progress;
            }

            // Only return the next action from a sampled position. Reconsider after
            // each real resolution rather than exposing a predicted private draw.
            public ComboPlay ChooseNext(DuelState state, Action<DuelState> setup = null,
                Func<DuelState, bool> play = null, uint seed = 137)
            {
                if (state == null) throw new ArgumentNullException(nameof(state));
                var sample = state.PlanningSample(seed);
                var result = Assemble(sample, setup, play);
                var best = result.best;
                return best == null || best.plays.Count == 0 ? null : best.plays[0];
            }

            // Trusted scenario API. The given order is retained for exact replay.
            public ComboReport Assemble(DuelState state, Action<DuelState> setup = null,
                Func<DuelState, bool> play = null, int depth = 23, int width = 12,
                int budget = 4500, int defenseBudget = 2048, int retain = 12, IReadOnlyList<int> unseen = null)
            {
                if (state == null || !state.UsesCatalog(graph.catalog) || state.ActivePlayer != 0 ||
                    state.CurrentPhase != Phase.Main || state.ChainCount != 0 || state.Finished || state.PendingChoice)
                    throw new ArgumentException("Expected this deck's open player-zero Main Phase.");
                if (depth < 0 || width < 1 || budget < 1 || defenseBudget < 1 || retain < 1)
                    throw new ArgumentOutOfRangeException();
                return new ComboSearch(graph, setup, play, budget, defenseBudget, retain)
                    .Run(state.Fork(), depth, width, this, unseen);
            }
        }

        private sealed partial class ComboSearch
        {
            private ComponentLibrary components;
            private bool paymentFocus, hasPaymentAlternative;
        }
    }

    public sealed partial class DuelState
    {
        internal bool HasPaymentTrigger(int slot)
        {
            if (!Has(slot)) return false;
            var abilities = cards[slot].card.abilities;
            for (int i = 0; i < abilities.Count; i++)
                if (abilities[i].timing == Timing.Trigger && abilities[i].cost == null &&
                    Available(ActivePlayer, slot, i, out _, out _)) return true;
            return false;
        }

        internal DuelState PlanningSample(uint seed)
        {
            var sample = Fork();
            sample.deck.Sort();
            sample.ShuffleOpening(seed);
            sample.Shuffle(1);
            for (int i = 0; i < Count; i++)
                if (Controller(i) == 1 && VisibleId(0, i) == 0 &&
                    (Zone(i) == CardZone.Hand || Zone(i) == CardZone.Deck))
                    sample.IgnoreBoardDraw(1, i);
            return sample;
        }
    }
}
