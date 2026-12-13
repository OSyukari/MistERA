using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

// Only the local diagnostic host observes the search. Targets never influence
// legal actions, component matching, frontier retention or board evaluation.
internal sealed class Diagnostics
{
    private const int Depth = 23, ProbeBudget = 2048, DisplayLimit = 12;
    private readonly Scenario scenario;
    private readonly ComboLine[] witnesses;
    private readonly List<ComboLine> examples = new();
    private readonly List<ComboLine> attackers = new();
    private bool live;
    private readonly HashSet<string> shapes = new();
    private ComboLine pass, complete;
    private bool opportunities;
    private readonly List<Activation> pending = new();
    private readonly List<ComboLine> alternatives = new();
    private readonly HashSet<string> outcomes = new();
    private ComboLine removal;
    private ComboLine clearedGoal;
    private int removalStep = int.MaxValue;
    private int extraOffers;

    private bool UsefulTrigger(DuelState state, Activation offer)
    {
        var ability = scenario.Graph[state.VisibleId(0, offer.source)].abilities[offer.abilityIndex];
        return ability.definition.timing == Timing.Trigger &&
            ((ability.roles & PieceRole.Draw) != 0 || ((ability.roles & PieceRole.Remove) != 0 &&
                offer.target >= 0 && state.Controller(offer.target) == 1));
    }

    internal bool IncludeTrigger(DuelState state, ComboPlay move)
    {
        if (!opportunities || (!scenario.RevealedDraws.Contains(move.source) &&
            (move.kind != PlayKind.Activate || !UsefulTrigger(state, move.activation)))) return false;
        extraOffers++;
        return true;
    }

    // A learned chain can carry up to 64 priority points. Give one expiring
    // offer a chance to compete with it, then require an actual gain.
    internal void Consider(ComboLine parent, ComboLine line)
    {
        if (!opportunities) return;
        var state = line.position.AnonymousFork(line.unknown);
        line.firstGain = parent.firstGain;
        if (line.firstGain == 0 && (line.draws > parent.draws || Program.Removed(parent.position, state).Length > 0))
            line.firstGain = line.plays.Count;
        int value = line.firstGain > 0 ? 80 - line.firstGain : 0;
        state.CollectActivations(0, pending);
        foreach (var offer in pending)
        {
            if (line.IsUnseenDraw(offer.source)) continue;
            if (UsefulTrigger(state, offer))
            {
                value = Math.Max(value, 64);
                break;
            }
        }
        line.priority += value;
    }
    private int filtered, rejected, incomplete;
    private readonly List<string> unknownActions = new(), rejectedActions = new();

    private Diagnostics(Scenario scenario)
    {
        this.scenario = scenario;
        witnesses = new ComboLine[scenario.Targets.Length];
    }

    private string Label(ComboPlay move)
    {
        var piece = scenario.Graph[move.cardId];
        string action = move.kind == PlayKind.Activate
            ? piece.abilities[move.activation.abilityIndex].definition.id : move.kind.ToString();
        return $"{piece.card.name} ({action})";
    }

    private void Example(List<string> list, ComboPlay move)
    {
        if (list.Count >= 3) return;
        string text = Label(move);
        if (!list.Contains(text)) list.Add(text);
    }

    internal void Filtered(ComboPlay move)
    {
        filtered++;
        Example(unknownActions, move);
    }

    internal void Rejected(ComboPlay move)
    {
        rejected++;
        Example(rejectedActions, move);
    }

    internal void Evaluated(ComboLine line, DuelState main, DuelState end)
    {
        if (line.plays.Count == 0) pass ??= line;
        if (line.board.incomplete) incomplete++;
        if (live && main.Turn > 1 && !main.InSecondMain)
        {
            // A board with no defense can still win in battle. Reserve the
            // strongest attack formations before the control shortlist fills.
            // Only replayed combat can earn damage or lethal in the final policy.
            int power = Program.AttackPotential(scenario.State,main);
            if (power > 0)
            {
                line.attackPotential = power;
                int index = attackers.FindIndex(l => l.shape == line.shape);
                if (index < 0 || attackers[index].attackPotential < power)
                {
                    if (index >= 0) attackers.RemoveAt(index);
                    attackers.Add(line);
                    attackers.Sort((a,b) => b.attackPotential.CompareTo(a.attackPotential));
                    if (attackers.Count > 4) attackers.RemoveAt(4);
                }
            }
        }
        var hits = scenario.Check(main, end, line.unknown.ToArray());
        for (int i = 0; i < hits.Length; i++)
            if (hits[i]) witnesses[i] ??= line;
        if (hits.Length > 0 && hits.All(x => x))
        {
            complete ??= line;
            if (Program.Removed(scenario.State, end).Length > 0 &&
                (clearedGoal == null || line.interruptions > clearedGoal.interruptions ||
                 line.interruptions == clearedGoal.interruptions && line.hand > clearedGoal.hand))
                clearedGoal = line;
            string retained = string.Join(",", Enumerable.Range(0, main.Count)
                .Where(i => main.Controller(i) == 0 && main.Zone(i) == CardZone.Hand)
                .Select(i => main.VisibleId(0, i)).Order());
            if (outcomes.Count < 6 && outcomes.Add($"{retained}/{line.draws}/{line.interruptions}/{line.field}/{line.firstGain}"))
                alternatives.Add(line);
        }
        if (line.plays.Count < removalStep && Program.Removed(scenario.State, main).Length > 0)
        {
            removal = line;
            removalStep = line.plays.Count;
        }

        // Keep representatives outside the ranked report, including deeper
        // alternatives, without retaining a full duel state for every branch.
        if (shapes.Add(BoardKey(end)))
        {
            if (examples.Count == DisplayLimit) examples.RemoveAt(0);
            examples.Add(line);
        }
    }

    private static string BoardKey(DuelState end)
    {
        var cards = new List<string>();
        for (int i = 0; i < end.Count; i++)
        {
            var zone = end.Zone(i);
            if (zone is not (CardZone.Monster or CardZone.BackRow or CardZone.Attached)) continue;
            int host = zone == CardZone.Attached ? end.AttachedTo(i) : end.EquippedTo(i);
            int column = zone == CardZone.BackRow ? end.Column(i) : end.MonsterPosition(i);
            cards.Add($"{end.Controller(i)}/{zone}/{column}/{end.VisibleId(0, i)}/{end.BoardDown(i)}/" +
                $"{end.VisibleAttack(0, i)}/{(host < 0 ? 0 : end.VisibleId(0, host))}");
        }
        cards.Sort(StringComparer.Ordinal);
        return string.Join(",", cards);
    }

    internal static int CompareLive(ComboLine a, ComboLine b)
    {
        if (a.position.Finished != b.position.Finished) return a.position.Finished ? -1 : 1;
        int order = Program.CompareOutlook(a.outlook,b.outlook).order;
        if (order == 0) order = a.plays.Count.CompareTo(b.plays.Count);
        return order == 0 ? a.order.CompareTo(b.order) : order;
    }

    internal static List<ComboLine> Run(Scenario scenario, ComponentLibrary library, Action<DuelState> setup,
        Func<DuelState, bool> probe, List<string> diagnostics, bool live = false)
    {
        var d = new Diagnostics(scenario) { live = live };
        var reports = new List<ComboReport>();
        var state = scenario.State;
        if (state.ActivePlayer != 0 || state.CurrentPhase != Phase.Main || state.ChainCount != 0 ||
            state.PendingChoice || state.Finished || scenario.Budget < 1)
            throw new ArgumentException("Expected an open player-zero Main Phase and positive branch budget.");
        diagnostics.Add($"Depth {Depth} · Probe budget {ProbeBudget} · {library.Count} learned components");
        if (scenario.MissingCards.Length > 0)
            diagnostics.Add("Missing from deck · " + string.Join(", ", scenario.MissingCards.Select(state.BoardName)));
        diagnostics.AddRange(state.AnonymousFork(scenario.Unseen.ToList()).CheckpointNotes());

        void Search(string name, ComponentLibrary filter, int width, int budget)
        {
            int rejectedBefore = d.rejected, incompleteBefore = d.incomplete;
            d.filtered = 0;
            d.unknownActions.Clear();
            d.outcomes.Clear();
            d.rejectedActions.Clear();
            var report = scenario.Graph.Diagnose(state, setup, probe, filter, d, scenario.Unseen,
                Depth, width, budget, ProbeBudget, DisplayLimit,live);
            reports.Add(report);
            diagnostics.Add($"{name} · Width {width} · {report.branches}/{budget} branches · " +
                $"{report.evaluated} evaluated · {report.pruned} pruned · {d.rejected - rejectedBefore} rejected" +
                (d.rejectedActions.Count == 0 ? "" : " including " + string.Join(", ", d.rejectedActions)));
            if (filter != null && d.filtered > 0)
                diagnostics.Add($"{d.filtered} offers outside learned actions including " + string.Join(", ", d.unknownActions));
            if (report.branches == 0) diagnostics.Add($"{name} found no eligible starting action.");
            if (report.budgetReached) diagnostics.Add($"{name} exhausted its branch budget.");
            if (report.depthReached) diagnostics.Add($"{name} reached the depth limit.");
            if (report.unsupportedPrompt) diagnostics.Add($"{name} encountered an unsupported choice prompt.");
            if (d.incomplete > incompleteBefore)
                diagnostics.Add($"{d.incomplete - incompleteBefore} incomplete defense probes (branch limit or unsupported choice).");
        }

        Search("Components", library, 12, scenario.Budget);
        if (scenario.Budget > 1 && (reports[0].branches > 0 || d.filtered > 0))
        {
            d.opportunities = true;
            Search("Early effects", library, 24, scenario.Budget);
            if (d.extraOffers > 0) diagnostics.Add($"Considered {d.extraOffers} trigger or revealed-card offers outside learned actions.");
            d.opportunities = false;
        }
        bool retry = d.complete == null && d.witnesses.Length > 0;
        if (d.witnesses.Length == 0 && d.filtered > 0)
            Search("Custom position", null, 24, scenario.Budget);
        if (retry)
        {
            diagnostics.Add("Component search missed the combined target. Retrying without the learned-action filter.");
            Search("Unfiltered", null, 144, scenario.Budget == 4500 ? 55000 : scenario.Budget);
        }

        var result = new List<ComboLine>();
        var shown = new HashSet<string>();
        void Add(ComboLine line, bool required = false)
        {
            if (line == null || result.Contains(line)) return;
            var end = line.position.AnonymousFork(line.unknown).Fork();
            if (!end.Finished) end.BeginPhase(Phase.End);
            if (shown.Add(BoardKey(end)) || required) result.Add(line);
        }
        // Prefer an existing ranked witness when available, but never lose a
        // target solely because the deck report omitted it.
        var ranked = reports.SelectMany(r => r.lines).ToList();
        if (live)
        {
            ranked.Sort(CompareLive);
            foreach (var line in ranked.Where(l => l.position.Finished).Take(1)) Add(line,true);
            foreach (var line in d.attackers) Add(line);
            foreach (var line in ranked)
            {
                if (result.Count >= DisplayLimit - 1) break;
                Add(line,line == ranked[0]);
            }
            Add(d.pass,true);
            return result;
        }
        if (d.complete != null)
        {
            foreach (var line in ranked)
            {
                var main = line.position.AnonymousFork(line.unknown);
                var end = main.Fork();
                end.BeginPhase(Phase.End);
                if (!scenario.Check(main, end, line.unknown.ToArray()).All(x => x)) continue;
                d.complete = line;
                break;
            }
        }
        if (retry && d.complete != null)
        {
            var missing = d.complete.plays.FirstOrDefault(move => !library.Allows(move));
            diagnostics.Add(missing != null
                ? "First action on the recovered route excluded by the component filter · " + d.Label(missing)
                : "The component filter permits the recovered route. Search order and limits differ.");
        }
        Add(d.complete, true);
        Add(d.clearedGoal, true);
        Add(d.removal, true);
        foreach (var alternative in d.alternatives.OrderByDescending(l => l.firstGain > 0))
            if (result.Count < DisplayLimit - 1 && (alternative.hand != d.complete.hand ||
                alternative.draws != d.complete.draws || alternative.firstGain > 0))
                Add(alternative, true);
        if (d.complete == null)
            foreach (var witness in d.witnesses) Add(witness, true);
        Add(d.pass, true);
        foreach (var line in ranked.Take(8).Concat(d.examples.AsEnumerable().Reverse()).Concat(ranked.Skip(8)))
        {
            if (result.Count >= DisplayLimit) break;
            Add(line);
        }
        // Keep pass available, without making it the default selection on a miss.
        if (d.pass != d.complete && result.Remove(d.pass)) result.Add(d.pass);
        diagnostics.Add($"{d.shapes.Count} distinct observed fields · {result.Count} lines selected for replay.");
        return result;
    }
}

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        private sealed partial class ComboSearch
        {
            internal Diagnostics observer;
            internal bool liveRoutes;
        }

        internal ComboReport Diagnose(DuelState state, Action<DuelState> setup, Func<DuelState, bool> probe,
            ComponentLibrary filter, Diagnostics observer, int[] unseen, int depth, int width, int budget,
            int probeBudget, int retain, bool live = false)
        {
            if (!state.UsesCatalog(catalog)) throw new ArgumentException("Scenario deck mismatch.");
            return new ComboSearch(this, setup, probe, budget, probeBudget, retain) { observer = observer, liveRoutes = live }
                .Run(state.Fork(), depth, width, filter, unseen);
        }
    }

    public sealed partial class DuelState
    {
        internal IEnumerable<string> CheckpointNotes()
        {
            if (normalUsed) yield return "Normal Summon already spent.";
            if (!Enumerable.Range(0, Count).Any(i => Controller(i) == 0 && Zone(i) == CardZone.Hand))
                yield return "The starting hand is empty.";
            var offers = new List<Activation>();
            CollectActivations(0, offers);
            var seen = new HashSet<string>();
            for (int slot = 0; slot < Count; slot++)
            {
                if (Controller(slot) != 0 || VisibleId(0, slot) == 0) continue;
                var card = cards[slot].card;
                for (int index = 0; index < card.abilities.Count; index++)
                {
                    var a = card.abilities[index];
                    string reason;
                    if (a.limit != Limit.None && used.Contains(Key(slot, 0, a))) reason = "limit spent";
                    else if (!Available(0, slot, index, out _, out _) ||
                        offers.Any(o => o.source == slot && o.abilityIndex == index)) continue;
                    else if (a.cost != null && !Enumerable.Range(0, Count).Any(c => CostAllowed(a, 0, slot, c)))
                        reason = "no legal cost";
                    else reason = "no legal target or choice";
                    string note = $"{card.name} ({a.id}) · {reason}";
                    if (seen.Add(note)) yield return note;
                }
            }
        }
    }
}
