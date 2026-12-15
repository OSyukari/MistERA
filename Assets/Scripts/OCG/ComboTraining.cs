using System;
using System.Collections.Generic;
using System.Threading;
using static MistEra.Duels.DeckAnalysis;

namespace MistEra.Duels
{
    // The browser and game both learn from manufactured openings. Neither
    // the live opponent's hand nor the target board is a training input.
    internal sealed class ComboTraining
    {
        internal const int Depth = 23, ProbeBudget = 2048, DisplayLimit = 12, DefaultBudget = 4500;
        const int DiscoveryWidth = 144, DiscoveryBudget = 55000;
        readonly DeckAnalysis graph;
        readonly int primary;
        ComponentLibrary starter;

        internal ComboTraining(DeckAnalysis graph)
        {
            this.graph = graph;
            int best = -1;
            foreach (var piece in graph.Pieces)
            {
                if (piece.card.recipe != null) continue;
                int score = (piece.roles & PieceRole.Search) != 0 ? 1 : 0;
                if (piece.card.level > 0 && piece.card.level <= 4 && piece.abilities.Exists(a =>
                    a.definition.on == DuelEvent.Summoned && (a.roles & PieceRole.Summon) != 0)) score += 2;
                if (score <= best) continue;
                primary = piece.card.id;
                best = score;
            }
        }

        // The starter library can be in use by another search after this
        // returns. Never merge a hand into that published instance.
        internal ComponentLibrary Train(IReadOnlyList<int> hand, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (primary == 0) return new ComponentLibrary(graph);
            starter ??= graph.LearnOpening(new[] { primary }, DiscoveryWidth, DiscoveryBudget, token);
            if (hand.Count == 0) return starter;
            if (starter.Count != 0)
                foreach (int id in hand)
                    if (id == primary) return starter;
            var combined = new ComponentLibrary(graph);
            combined.Merge(starter);
            combined.Merge(graph.LearnOpening(hand, 36, 12000, token));
            return combined;
        }

        internal enum Pass { Learned, Early, Custom, Unfiltered }

        // The callback reports the actual branches and filtered offers of
        // this pass, plus whether the combined target has been reached so far.
        internal static void RunPasses(int budget, bool targeted,
            Func<Pass, int, int, (int branches, int filtered, bool complete)> search)
        {
            var last = search(Pass.Learned, 12, budget);
            if (budget > 1 && (last.branches > 0 || last.filtered > 0))
                last = search(Pass.Early, 24, budget);
            if (!targeted && last.filtered > 0)
                search(Pass.Custom, 24, budget);
            if (targeted && !last.complete)
                search(Pass.Unfiltered, DiscoveryWidth, budget == DefaultBudget ? DiscoveryBudget : budget);
        }
    }

    public sealed partial class DeckAnalysis
    {
        internal ComponentLibrary LearnOpening(IReadOnlyList<int> hand, int width, int budget, CancellationToken token)
        {
            const int lilLa = 73810864, frost = 54257392;
            bool probe = catalog.data.Exists(c => c.id == lilLa) &&
                catalog.data.Exists(c => c.id == frost && c.abilities.Count != 0 && c.abilities[0].id == "extend");
            void Setup(DuelState state)
            {
                state.Add(lilLa, 1, CardZone.Monster);
                state.Add(frost, 1, CardZone.Hand);
            }
            bool Extend(DuelState state) => state.TryActivate(1, state.Count - 1, 0);

            var search = new ComboSearch(this, probe ? Setup : (Action<DuelState>)null,
                probe ? Extend : (Func<DuelState, bool>)null, budget, ComboTraining.ProbeBudget,
                ComboTraining.DisplayLimit, token);
            var report = search.Run(Opening(hand), ComboTraining.Depth, width);
            token.ThrowIfCancellationRequested();
            return CompileComponents(report);
        }
    }
}
