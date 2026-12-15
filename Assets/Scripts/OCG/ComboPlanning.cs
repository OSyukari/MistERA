using System;
using System.Collections.Generic;
using System.Threading;

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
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
