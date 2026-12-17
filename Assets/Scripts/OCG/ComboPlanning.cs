using System;
using System.Collections.Generic;
using System.Threading;

namespace MistEra.Duels
{
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
    public sealed partial class DuelState
    {
        // A cheap prerequisite check, not a substitute for a legal activation.
        internal bool GoalEffectReady(int source, int player, DuelAbility effect)
        {
            var zone = Zone(source);
            return (zone == effect.from || zone == effect.alternateFrom) &&
                (effect.limit == Limit.None || !used.Contains(Key(source, player, effect)));
        }
    }
#endif

    public sealed partial class DeckAnalysis
    {
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
        // Compile once per search and reuse across depths, phases and passes.
        // Only the beam sees this estimate. Exact goals still require Matches
        // and the normal placement, offer and replay checks.
        internal sealed class GoalGuide
        {
            sealed class Target
            {
                readonly DuelDecks.Requirement requirement;
                readonly HashSet<int> materials = new();
                readonly Dictionary<int, List<DuelAbility>> enablers = new();
                readonly bool graveMaterials;

                internal Target(DeckAnalysis graph, DuelDecks.Requirement requirement)
                {
                    this.requirement = requirement;
                    int id = requirement.CardId;
                    var kind = graph.pieces.TryGetValue(id, out var target)
                        ? target.card.recipe?.kind ?? MaterialKind.None : MaterialKind.None;
                    foreach (var piece in graph.Pieces)
                    {
                        if (piece.materialFor.Contains(id)) materials.Add(piece.card.id);
                        foreach (var node in piece.abilities)
                        {
                            var effect = node.definition;
                            foreach (var step in effect.steps)
                            {
                                // A summon effect can unlock an Extra Deck target
                                // even before we have every required material.
                                if (step is FusionAction fusion &&
                                    kind == (fusion.synchro ? MaterialKind.Synchro : MaterialKind.Fusion) &&
                                    Includes(fusion.choice, id))
                                {
                                    graveMaterials |= fusion.recycleGrave;
                                    if (!enablers.TryGetValue(piece.card.id, out var list))
                                        enablers.Add(piece.card.id, list = new List<DuelAbility>());
                                    list.Add(effect);
                                }
                            }
                        }
                    }
                }

                static bool Includes(CardQuery query, int id)
                {
                    foreach (int candidate in query.CandidateIds)
                        if (candidate == id) return true;
                    return false;
                }

                internal int Score(DuelState state, int player)
                {
                    int direct = 0, support = 0, matched = 0;
                    bool canSummon = false;
                    for (int slot = 0; slot < state.Count; slot++)
                    {
                        if (state.Controller(slot) != player) continue;
                        var zone = state.Zone(slot);
                        if (zone == CardZone.Deck || zone == CardZone.ExtraDeck) continue;
                        int id = state.VisibleId(player, slot);
                        if (id <= 0) continue;
                        if (id == requirement.CardId)
                        {
                            if (requirement.Accepts(state, player, slot))
                            {
                                if (++matched == requirement.Count) return 24;
                                continue;
                            }
                            if (zone == requirement.Zone) direct = 5;
                            else if (zone == CardZone.Hand || zone == CardZone.Monster)
                                direct = Math.Max(direct, 2);
                        }
                        if (support < 6 && (zone == CardZone.Monster && state.FaceUp(slot) ||
                            graveMaterials && zone == CardZone.Graveyard) && materials.Contains(id))
                            support += 2;
                        if (!canSummon && enablers.TryGetValue(id, out var effects))
                            foreach (var effect in effects)
                                if (state.GoalEffectReady(slot, player, effect)) canSummon = true;
                    }
                    int setup = direct + support + (canSummon ? 4 : 0);
                    return (24 * matched + setup) / Math.Max(1, requirement.Count);
                }
            }

            // Each branch carries one index into this search's immutable activation
            // histories. Siblings share the same prefix. Repeating a hint never
            // adds another bonus, and there is no fixed limit on hint count.
            readonly List<(int parent, int hint)> history = new() { default };
            readonly Dictionary<(int parent, int hint), int> transitions = new();
            readonly List<(int card, DuelAbility effect, int target)> hints = new();
            readonly List<(List<Target> targets, List<int> hints, int? maximum, int id)> layouts = new();
            readonly List<Activation> offers = new();
            internal bool HasHints => hints.Count != 0;

            // A learned component filter may know neither the suggested
            // activation nor the summons that bring its source/target into play.
            internal bool Suggests(DuelState state, int player, ComboPlay move)
            {
                foreach (var hint in hints)
                {
                    if (move.kind == PlayKind.Activate)
                    {
                        if (move.cardId == hint.card &&
                            state.EraCard(move.source).abilities[move.activation.abilityIndex].id == hint.effect.id &&
                            Targets(state, player, move.activation, hint.target)) return true;
                    }
                    else if (move.cardId == hint.card || move.cardId == hint.target) return true;
                }
                return false;
            }

            internal GoalGuide(DeckAnalysis graph, DuelDecks.Goal target, IReadOnlyList<DuelDecks.Goal> guidance)
                : this(graph, DuelDecks.Goal.SearchBoards(target == null ? guidance : new[] { target }), target != null)
            { }

            internal GoalGuide(DeckAnalysis graph, IReadOnlyList<DuelDecks.Goal> boards, bool targeted)
            {
                for (int i = 0; i < boards.Count; i++)
                {
                    var layout = boards[i];
                    // Match the route numbering in ComboProjection. General practice considers all layouts.
                    int id = targeted && boards.Count > 1 ? i + 1 : 0;
                    var targets = new List<Target>();
                    foreach (var item in layout.Requirements)
                        if (!item.Opponent) targets.Add(new Target(graph, item));
                    var actions = new List<int>();
                    foreach (var hint in layout.Hints)
                    {
                        if (hint == null || !graph.pieces.TryGetValue(hint.CardId, out var piece)) continue;
                        foreach (var node in piece.abilities)
                        {
                            if (node.definition.id != hint.EffectId) continue;
                            var key = (hint.CardId, node.definition, hint.TargetId);
                            int index = hints.IndexOf(key);
                            if (index < 0) { index = hints.Count; hints.Add(key); }
                            if (!actions.Contains(index)) actions.Add(index);
                            break;
                        }
                    }
                    if (targets.Count != 0 || actions.Count != 0) layouts.Add((targets, actions, layout.MaxSummons, id));
                }
            }

            bool Played(int cursor, int index)
            {
                for (; cursor != 0; cursor = history[cursor].parent)
                    if (history[cursor].hint == index) return true;
                return false;
            }

            static bool Targets(DuelState state, int player, Activation offer, int id)
            {
                if (id == 0) return true;
                if (Known(offer.target) || Known(offer.secondTarget)) return true;
                if (offer.targets != null)
                    foreach (int slot in offer.targets) if (Known(slot)) return true;
                return false;
                bool Known(int slot) => (uint)slot < (uint)state.Count && state.VisibleId(player, slot) == id;
            }

            // Capture names on the masked position before paying or moving cards.
            // The history reaches a child only if its simulated play succeeds.
            internal int Advance(int cursor, DuelState before, int player, Activation offer)
            {
                int source = offer.source;
                if ((uint)source >= (uint)before.Count) return cursor;
                int card = before.VisibleId(player, source);
                if (card <= 0) return cursor;
                var abilities = before.EraCard(source).abilities;
                if ((uint)offer.abilityIndex >= (uint)abilities.Count) return cursor;
                for (int i = 0; i < hints.Count; i++)
                {
                    var hint = hints[i];
                    if (card != hint.card || abilities[offer.abilityIndex].id != hint.effect.id ||
                        !Targets(before, player, offer, hint.target) || Played(cursor, i)) continue;
                    var key = (cursor, i);
                    if (!transitions.TryGetValue(key, out int next))
                    {
                        next = history.Count;
                        transitions.Add(key, next);
                        history.Add(key);
                    }
                    cursor = next;
                }
                return cursor;
            }

            int Readiness(DuelState state, int player, int index)
            {
                var hint = hints[index];
                bool sourceReady = false, targetReady = false;
                for (int slot = 0; slot < state.Count; slot++)
                {
                    int id = state.VisibleId(player, slot);
                    if (id <= 0) continue;
                    if (id == hint.target && (Potential(hint.effect.target, slot) ||
                        Potential(hint.effect.secondTarget, slot))) targetReady = true;
                    if (id != hint.card || state.Controller(slot) != player ||
                        !state.GoalEffectReady(slot, player, hint.effect)) continue;
                    sourceReady = true;
                    state.CollectOffers(player, offers, slot, slot + 1);
                    foreach (var offer in offers)
                        if (state.EraCard(slot).abilities[offer.abilityIndex].id == hint.effect.id &&
                            Targets(state, player, offer, hint.target)) return 14;
                }
                return (sourceReady ? 5 : 0) + (targetReady ? 4 : 0);

                bool Potential(CardQuery query, int slot) => query != null &&
                    query.Includes(state.Zone(slot)) && (!query.faceUp || state.FaceUp(slot)) &&
                    (query.side == Side.Either || (query.side == Side.Mine) == (state.Controller(slot) == player));
            }

            internal int Score(DuelState state, int player) => ScoreWithHistory(state, player, 0);

            internal int ScoreWithHistory(DuelState state, int player, int cursor,
                List<EraDuelHost.ComboProjection.Route> routes = null)
            {
                int best = 0;
                foreach (var layout in layouts)
                {
                    if (state.SummonCount(player) > layout.maximum) continue;
                    if (layout.id != 0 && routes != null)
                    {
                        int i = 0;
                        while (i < routes.Count && routes[i].layout != layout.id) i++;
                        if (i == routes.Count) continue;
                    }
                    int score = 0;
                    foreach (var target in layout.targets) score += target.Score(state, player);
                    foreach (int index in layout.hints)
                        score += Played(cursor, index) ? 18 : Readiness(state, player, index);
                    best = Math.Max(best, score);
                }
                return best;
            }
        }
#endif

        // The game supplies its journal and placement rules. Search, pruning,
        // component matching and opponent probes stay in the same ComboSearch.
        internal sealed class BoardExamples
        {
            readonly HashSet<string> shapes = new HashSet<string>();
            readonly List<ComboLine> examples = new List<ComboLine>();
            internal int Count => shapes.Count;

            internal void Observe(ComboLine line, DuelState end)
            {
                if (!shapes.Add(Key(end))) return;
                if (examples.Count == ComboTraining.DisplayLimit) examples.RemoveAt(0);
                examples.Add(line);
            }

            // The ranked report is small. Reserve room for deeper fields seen
            // along the way before sorting the verified choices for display.
            internal IEnumerable<ComboLine> Candidates(List<ComboLine> ranked)
            {
                int split = Math.Min(8, ranked.Count);
                for (int i = 0; i < split; i++) yield return ranked[i];
                for (int i = examples.Count - 1; i >= 0; i--) yield return examples[i];
                for (int i = split; i < ranked.Count; i++) yield return ranked[i];
            }

            internal static string Key(DuelState end)
            {
                int p = end.ActivePlayer;
                var cards = new List<string>();
                for (int i = 0; i < end.Count; i++)
                {
                    var zone = end.Zone(i);
                    if (zone != CardZone.Monster && zone != CardZone.BackRow && zone != CardZone.Attached) continue;
                    int host = zone == CardZone.Attached ? end.AttachedTo(i) : end.EquippedTo(i);
                    int column = zone == CardZone.BackRow ? end.Column(i) : end.MonsterPosition(i);
                    bool down = zone != CardZone.Attached && !end.FaceUp(i);
                    cards.Add($"{end.Controller(i)}/{zone}/{column}/{end.VisibleId(p, i)}/{down}/" +
                        $"{end.VisibleAttack(p, i)}/{(host < 0 ? 0 : end.VisibleId(p, host))}");
                }
                cards.Sort(StringComparer.Ordinal);
                return string.Join(",", cards);
            }
        }

        internal sealed class Planning
        {
            internal delegate void Project(ComboLine parent, ComboPlay play, Func<bool> spend,
                Action<ComboLine, ComboPlay, DuelState, List<Decision>> complete);
            internal Project project { get; set; }
            internal Action<ComboLine> initialize { get; set; }
            internal Action<ComboLine> depthLeader;
            internal Action<ComboLine, ComboLine> bind { get; set; }
            internal Func<ComboLine, bool> continueLine { get; set; }
            internal Func<DuelState, ComboPlay, bool> requested { get; set; }
            internal BoardExamples examples { get; set; }
            // Scoped to one root and its opponent scenario, across passes only.
            internal System.Collections.Concurrent.ConcurrentDictionary<IReadOnlyList<ComboPlay>, BoardResult> probes;
            internal bool live { get; set; }
            internal bool setSpells { get; set; }
            internal bool availableOnly;
#if UNITY_5_3_OR_NEWER || DUEL_BRIDGE
            internal DisruptionSearch objective;
            internal GoalGuide guidance;
            internal int priorHints;
            internal bool favorResponses;
#endif
            internal int filtered;
        }

#if !DUEL_DIAGNOSTICS
        internal DuelState ForPlanner(DuelState initial) => initial.UsesCatalog(catalog) ? initial : new DuelState(initial, catalog);
#endif
        internal ComboReport Plan(DuelState root, Planning planning, ComponentLibrary library,
            Action<DuelState> setup, Func<DuelState, bool> probe, bool early, int depth,
            int width, int budget, CancellationToken cancellation)
        {
            planning.filtered = 0;
            return new ComboSearch(this, setup, probe, budget, ComboTraining.ProbeBudget,
                ComboTraining.DisplayLimit, cancellation) { planning = planning, early = early, liveRoutes = planning.live }
                .Run(root, depth, width, library);
        }

        internal static int CompareLive(ComboLine a, ComboLine b)
        {
            if (a.position.Finished != b.position.Finished) return a.position.Finished ? -1 : 1;
            int order = Outlook.CompareOutlook(a.outlook, b.outlook).order;
            if (order == 0) order = a.plays.Count.CompareTo(b.plays.Count);
            return order == 0 ? a.order.CompareTo(b.order) : order;
        }

        internal bool EarlyTrigger(DuelState state, ComboPlay move) =>
            move.kind == PlayKind.Activate && UsefulTrigger(state, move.activation);

        bool UsefulTrigger(DuelState state, Activation offer)
        {
            int player = state.ActivePlayer;
            if (!pieces.TryGetValue(state.VisibleId(player, offer.source), out var piece)) return false;
            var ability = piece.abilities[offer.abilityIndex];
            return ability.definition.timing == Timing.Trigger &&
                ((ability.roles & PieceRole.Draw) != 0 || (ability.roles & PieceRole.Remove) != 0 &&
                    offer.target >= 0 && state.Controller(offer.target) != player);
        }

        private sealed partial class ComboSearch
        {
            internal Planning planning;
            readonly List<Activation> pendingOffers = new List<Activation>();

            // Protect an expiring trigger against a learned continuation.
            // Once it resolves, reward the earliest actual gain instead.
            void EarlyPriority(ComboLine parent, ComboLine line)
            {
                var state = line.position.AnonymousFork(line.unknown);
                line.firstGain = parent.firstGain;
                bool Opposing(DuelState s, int i) => s.Controller(i) != player && Field(s.Zone(i));
                if (line.firstGain == 0)
                {
                    if (line.draws > parent.draws) line.firstGain = line.plays.Count;
                    else for (int i = 0; i < parent.position.Count; i++)
                        if (Opposing(parent.position, i) && !Opposing(state, i))
                        {
                            line.firstGain = line.plays.Count;
                            break;
                        }
                }
                int value = line.firstGain > 0 ? 80 - line.firstGain : 0;
                state.CollectActivations(player, pendingOffers);
                foreach (var offer in pendingOffers)
                    if (!line.IsUnseenDraw(offer.source) && graph.UsefulTrigger(state, offer))
                    {
                        value = Math.Max(value, 64);
                        break;
                    }
                line.priority += value;
            }
        }
    }
}
