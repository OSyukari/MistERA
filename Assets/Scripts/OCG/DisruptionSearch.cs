using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using static MistEra.Duels.DeckAnalysis;
using Hint = MistEra.Duels.EraDuelHost.ComboHint;
using Route = MistEra.Duels.EraDuelHost.ComboProjection.Route;

namespace MistEra.Duels
{

// One instance per search. Only finished positions compete for a display
// slot. Intermediate material and activation histories stay in the search tree.
internal sealed class DisruptionSearch
{
    internal readonly EraBoardEvaluation evaluator;
    internal readonly string preset;
    internal readonly bool phased;
    readonly int opponent, initialLife;
    internal bool Damage => preset == "damage";
    internal bool Advantage => preset == "efficiency";
    double estimatedPeak;
    ComboLine peakCandidate;
    readonly Dictionary<string, List<ComboLine>> candidates = new(StringComparer.Ordinal);
    readonly HashSet<IReadOnlyList<ComboPlay>> observed = new();

    internal DisruptionSearch(CardsDB deck, DuelState root, string preset, bool phased = false, bool calculator = false)
    {
        this.preset = preset;
        this.phased = phased;
        opponent = 1 - root.ActivePlayer;
        initialLife = root.Life(opponent);
        evaluator = new EraBoardEvaluation(deck, root, calculator: calculator);
    }

    internal static string DirectoryFor(string root, string mode, int turn)
    {
        var folder = mode switch {
            "standard" => root,
            "disruption" => Path.Combine(root, "MaxDisruption"),
            "efficiency" => Path.Combine(root, "Efficiency"),
            "damage" => Path.Combine(root, "MaxDamage"),
            _ => throw new ArgumentException("Unknown search preset.")
        };
        return turn == 1 ? folder : Path.Combine(folder, "Turn2");
    }

    internal static List<OpeningMemory.Winner> Shared(string root, string current, CardsDB deck,
        CancellationToken token, string identity)
    {
        var result = new List<OpeningMemory.Winner>();
        var seen = new HashSet<(string hand, string field)>();
        foreach (string mode in new[] { "standard", "disruption", "damage", "efficiency" })
            for (int turn = 1; turn <= 2; turn++)
            {
                var path = DirectoryFor(root, mode, turn);
                if (path == current || !Directory.Exists(path)) continue;
                foreach (var w in OpeningMemory.Load(path, deck, token, identity).winners)
                    if (seen.Add((w.hand, w.board))) result.Add(w);
            }
        return result;
    }

    // Attack is only a search estimate. Final ranks use the replayed LP delta.
    internal int Dealt(DuelState state) => initialLife - state.Life(opponent);
    int Estimate(ComboLine line) => Dealt(line.position) +
        (line.position.Turn > 1 && !line.position.EraSecondMain ? line.attack : 0);

    static int Compare(double left, int guard, int options, int count,
        double right, int otherGuard, int otherOptions, int otherCount)
    {
        int order = right.CompareTo(left);
        if (order == 0) order = otherGuard.CompareTo(guard);
        if (order == 0) order = otherOptions.CompareTo(options);
        if (order == 0) order = count.CompareTo(otherCount);
        return order;
    }

    internal int CompareLines(ComboLine a, ComboLine b)
    {
        if (a.position.Finished != b.position.Finished) return a.position.Finished ? -1 : 1;
        if (Damage)
        {
            int difference = Estimate(b).CompareTo(Estimate(a));
            if (difference != 0) return difference;
        }
        var x = a.board.preview ?? a.board;
        var y = b.board.preview ?? b.board;
        if (Advantage && x.disruptionUnits == y.disruptionUnits)
        {
            int retained = (b.hand + b.field + y.responseHandDelta).CompareTo(a.hand + a.field + x.responseHandDelta);
            if (retained != 0) return retained;
        }
        int order = Compare(x.disruptionUnits, x.protectedControl, x.flexibleUses, a.plays.Count,
            y.disruptionUnits, y.protectedControl, y.flexibleUses, b.plays.Count);
        return order != 0 ? order : a.order.CompareTo(b.order);
    }

    // Use a fixed estimate for each admission decision. The beam's existing
    // sorted lists keep their own stable ordering as the estimate increases.
    int CompareAdmission(ComboLine a, ComboLine b)
    {
        if (Advantage && !a.position.Finished && !b.position.Finished)
        {
            var x = a.board.preview ?? a.board;
            var y = b.board.preview ?? b.board;
            var verdict = CardAdvantage.Compare(estimatedPeak,
                x.disruptionUnits / BoardResult.FullUse, a.hand + a.field + x.responseHandDelta,
                y.disruptionUnits / BoardResult.FullUse, b.hand + b.field + y.responseHandDelta);
            if (verdict.order != 0) return verdict.order;
        }
        return CompareLines(a,b);
    }

    // The shared solver publishes in parent order after merging parallel probes.
    // Reserve replay candidates by response pattern before the physical-board
    // shortlist. A failed replay may still leave another example of the pattern.
    internal void Observe(ComboLine line, DuelState end)
    {
        if (line.plays.Count == 0 || !observed.Add(line.plays)) return;
        var profile = DisruptionProfile.From(line.board, end);
        var score = line.board.preview ?? line.board;
        string signature = line.position.Finished ? "terminal" : profile.incomplete ? "partial/" + observed.Count :
            score.disruptionUnits + "/" + profile.key;
        if (Damage) signature = Estimate(line) + "/" + score.disruptionUnits;
        if (Advantage)
        {
            // Reserve the estimated leader for replay even if every normal
            // shortlist slot goes to a richer board within the tolerance.
            if (!line.position.Finished && (peakCandidate == null || CompareLines(line, peakCandidate) < 0))
            {
                peakCandidate = line;
                estimatedPeak = score.disruptionUnits / BoardResult.FullUse;
            }
            signature += "/" + (line.hand + line.field + score.responseHandDelta);
        }
        if (!candidates.TryGetValue(signature, out var group))
        {
            if (candidates.Count >= 2 * ComboTraining.DisplayLimit)
            {
                var worst = candidates.First();
                foreach (var pair in candidates)
                    if (CompareAdmission(pair.Value[0], worst.Value[0]) > 0) worst = pair;
                if (CompareAdmission(line, worst.Value[0]) >= 0) return;
                candidates.Remove(worst.Key);
            }
            candidates.Add(signature, group = new List<ComboLine>());
        }
        // Bound the number of snapshots retained during discovery, independently
        // of how many routes may be recalled and verified from previous requests.
        if (group.Count == ComboTraining.DisplayLimit && CompareLines(line, group[^1]) >= 0) return;
        line.exampleKey = BoardExamples.Key(end) + "/" + line.hand;
        int same = group.FindIndex(x => x.exampleKey == line.exampleKey);
        if (same >= 0)
        {
            if (CompareLines(line, group[same]) >= 0) return;
            group.RemoveAt(same);
        }
        group.Add(line);
        group.Sort(CompareLines);
        if (group.Count > ComboTraining.DisplayLimit) group.RemoveAt(group.Count - 1);
    }

    internal IEnumerable<ComboLine> Candidates()
    {
        if (peakCandidate != null) yield return peakCandidate;
        foreach (var line in candidates.Values.SelectMany(group => group)
            .OrderBy(line => line, Comparer<ComboLine>.Create(CompareLines)))
            if (line != peakCandidate) yield return line;
    }

    internal static void Rank(List<Route> routes)
    {
        // Freeze the anchor before sorting and before the display cut. Carry
        // it into variations and the New AI column even if the peak is hidden.
        if (routes.Count > 0 && routes[0].analysis.advantageMode)
        {
            var peaks = new Dictionary<(int, int), double>();
            foreach (var route in routes)
            {
                var board = route.analysis;
                if (board.opponentTurn.replayed)
                    peaks[board.Tier] = Math.Max(peaks.GetValueOrDefault(board.Tier), board.opponentTurn.disruption);
            }
            foreach (var route in routes)
                route.analysis.disruptionPeak = peaks.TryGetValue(route.analysis.Tier, out double peak) ? peak : null;
        }
        routes.Sort(CompareRoutes);
    }

    internal static int CompareRoutes(Route a, Route b)
    {
        int order = b.value.LabOutcome.CompareTo(a.value.LabOutcome);
        if (order == 0) order = a.analysis.CompareObjective(b.analysis).order;
        var x = a.analysis.profile;
        var y = b.analysis.profile;
        if (order == 0) order = Compare(a.value.EffectiveDisruption, x.protection, x.flexibility, a.actions,
            b.value.EffectiveDisruption, y.protection, y.flexibility, b.actions);
        if (order == 0) order = a.firstGoal.CompareTo(b.firstGoal);
        return order != 0 ? order : a.order.CompareTo(b.order);
    }

    internal static string GroupKey(Route route) => LayoutKey(route, route.layout);

    static string LayoutKey(Route route, int layout)
    {
        var profile = route.analysis.profile;
        if (route.analysis.damageMode)
            return layout + "/" + route.value.LabOutcome + "/" + route.analysis.damage + "/" +
                route.analysis.opponentLife + "/" + route.value.EffectiveDisruption + "/" + route.analysis.opponentTurn?.damage +
                (route.analysis.opponentTurn?.phased == true ? "/" + profile.key : "");
        // An incomplete probe cannot establish that two routes are equivalent.
        if (profile.incomplete) return "partial/" + route.order;
        return layout + "/" + route.value.LabOutcome + "/" + route.value.EffectiveDisruption + "/" + profile.key;
    }

    internal static List<Hint> Group(List<Route> routes, Func<Route, Hint> describe, OpeningStudy study,
        CancellationToken token, DisruptionSearch objective, Func<Route, bool> compatible = null,
        EraDuelHost.ComboProjection.CalculatorPass calculator = null, bool perEndboard = false)
    {
        if (objective.phased)
        {
            // Reserve space for distinct fields, including set cards that are
            // invisible to an immediate damage or disruption estimate.
            Rank(routes);
            const int limit = 24;
            var seen = new HashSet<(string, string, int)>();
            var fields = routes.Where(r => seen.Add((string.Join(",", r.analysis.zones.spells),
                string.Join(",", r.analysis.zones.monsters), r.analysis.damage)));
            // Reserve a replay for every solved endboard, even when several
            // saved rows deliberately request exactly the same position.
            var shortlist = perEndboard
                ? routes.GroupBy(r => r.goal.SearchIndex).Select(g => g.First()).ToList()
                : fields.Take(limit).ToList();
            if (perEndboard && shortlist.Count < limit) shortlist = shortlist.Concat(fields).Distinct().Take(limit).ToList();
            if (shortlist.Count < limit) shortlist = shortlist.Concat(routes).Distinct().Take(limit).ToList();
            routes.Clear();
            foreach (var route in shortlist)
            {
                token.ThrowIfCancellationRequested();
                if (compatible != null && !compatible(route)) continue;
                route.analysis = new BoardRanking(objective.evaluator, route, route.order,
                    route.state.ActivePlayer, objective.preset, phased: true, token: token);
                if (route.analysis.opponentTurn.completed) routes.Add(route);
            }
        }
        Rank(routes);
        Hint Describe(Route route)
        {
            var hint = describe(route);
            hint.lab = route.analysis;
            hint.damage = route.analysis.damage;
            if (calculator != null && !route.analysis.profile.incomplete && route.analysis.opponentTurn?.partial != true)
                hint.similarityKey = LayoutKey(route, 0);
            return hint;
        }
        var results = new List<Hint>();
        var groups = new Dictionary<string, Hint>(StringComparer.Ordinal);
        var selected = perEndboard ? new HashSet<int>() : null;
        foreach (var route in routes)
        {
            if (perEndboard && !selected.Add(route.goal.SearchIndex)) continue;
            var key = GroupKey(route);
            if (!groups.TryGetValue(key, out var leader))
            {
                if (results.Count == (calculator?.regularLimit ?? ComboTraining.DisplayLimit)) continue;
                leader = Describe(route);
                leader.lab.variations = new List<Hint>();
                groups.Add(key, leader);
                results.Add(leader);
                // Cache a verified representative, so a single family of minor
                // variations cannot consume the deck's entire route budget.
                // Combat and Main 2 commands are regenerated by the rules engine.
                // Only persist the corresponding verified Main 1 opening prefix.
                var opening = route;
                while (opening != null && opening.witness == null) opening = opening.previous;
                if (study != null && opening != null)
                    study.Remember(study.hand, BoardExamples.Key(EraBoardEvaluation.ProjectEnd(opening.state)), opening.witness);
            }
            else
            {
                var variation = Describe(route);
                leader.lab.variations.Add(variation);
            }
        }
        return results;
    }
}
}
