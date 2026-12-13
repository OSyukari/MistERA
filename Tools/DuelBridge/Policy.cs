using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

// Compare only replay evidence. Both policies use the exact same candidate set.
internal sealed partial class Program
{
    private record Policy(string name, int[] rank, string[][] reasons);

    private static IEnumerable<(string name, int score)> Criteria(Candidate line, bool concise)
    {
        yield return ("verified lethal", line.lethal ? 1 : 0);
        if (line.lethal)
        {
            yield return ("earlier lethal", -line.actions);
            yield break;
        }
        yield return ("avoiding an unverified finish", line.steps[^1].state.life.Contains(0) ? -1 : 0);
        yield return ("completing the preset goals", line.met ? 1 : 0);
        yield return ("opposing cards cleared plus proven responses", line.cleared + line.responses);
        yield return ("opposing cards still cleared at End Phase", line.cleared);
        if (concise) yield return ("fewer actions", -line.actions);
        yield return ("earlier opposing removal", line.firstRemoval == 0 ? int.MinValue : -line.firstRemoval);
        yield return ("distinct fast or response cards kept in hand", line.fastCards);
        if (line.satisfied.Length == 0)
            yield return ("cards retained in hand and on the field", line.hand.Length +
                line.steps[^1].state.cards.Count(t => t.player == 0 && t.zone is "Monster" or "BackRow"));
        yield return ("cards kept in hand", line.hand.Length);
        if (line.steps[0].state.turn >= 2)
        {
            yield return ("remaining LP", line.steps[^1].state.life[0]);
            yield return ("fewer exposed monsters", -line.exposed);
            yield return ("resource recycling", line.recycled);
            yield return ("battle damage", line.damage);
        }
        yield return ("earlier first draw", line.draws.Length == 0 ? int.MinValue : -line.draws[0]);
        if (!concise) yield return ("fewer actions", -line.actions);
    }

    private static (int order, string reason) Compare(Candidate a, Candidate b, bool concise)
    {
        foreach (var (left, right) in Criteria(a, concise).Zip(Criteria(b, concise)))
            if (left.score != right.score)
                return (right.score.CompareTo(left.score), left.name);
        return (0, null);
    }

    private static IComparer<Candidate> Preference(bool concise) =>
        Comparer<Candidate>.Create((a, b) => Compare(a, b, concise).order);

    // Shared by search retention and replay. Control and removal come from
    // one legal response path. Other paths can compete for the same payment.
    internal readonly record struct Outlook(int damage, int threats, int control, int removal,
        int protectedControl, bool followUp, int repeatNegations, bool incomplete, int gained,
        int spent, int responseDraws, int responseHandDelta, int flexibility, int extraTargets, int sources,
        int firstDraw, int extraSpent, int disruptionUnits)
    {
        // A use is a legal activation. Its target count is descriptive only.
        public int uses => control + removal;
        public double disruptionValue => (double)disruptionUnits / BoardResult.FullUse;
        public int netCards => gained - spent + responseHandDelta;
        // For equal sources and uses, count retained cards after payments. A fresh draw
        // spent on a later cost is already reflected in the net change.
        public int resourceValue => 2 * netCards + protectedControl + flexibility + (followUp ? 1 : 0);
    }

    internal static Outlook EvaluateLive(DeckAnalysis graph, DuelState initial, DuelState end, BoardResult board,
        int firstDraw)
    {
        int threats = 0;
        foreach (int slot in Removed(initial,end))
        {
            int id = initial.VisibleId(0,slot);
            if (id == 0 || initial.MutedForBoard(slot)) continue;
            var card = initial.ScenarioCard(slot);
            if (card.abilities.Any(a => a.from == initial.Zone(slot) || a.alternateFrom == initial.Zone(slot)) ||
                initial.Zone(slot) == CardZone.Monster && initial.VisibleAttack(0,slot) > 0) threats++;
        }
        // A single legal recovery/extension opportunity is a fallback tie-break.
        // Do not add mutually exclusive options or assume an unknown draw.
        bool followUp = false;
        if (!end.Finished)
        {
            var future = end.Fork();
            future.BeginPhase(Phase.Main,true);
            future.BeginPhase(Phase.End);
            future.BeginPhase(Phase.Main,true);
            var offers = new List<Activation>();
            future.CollectActivations(0,offers);
            foreach (var a in offers)
            {
                int id = future.VisibleId(0,a.source);
                if (id == 0 || !graph.Pieces.Any(p => p.card.id == id)) continue;
                var ability = graph[id].abilities[a.abilityIndex];
                if ((ability.roles & (PieceRole.Summon | PieceRole.Recover | PieceRole.Draw | PieceRole.Search)) == 0) continue;
                followUp = true;
                break;
            }
        }
        int gained = 0, spent = 0, extraSpent = 0;
        for (int i = 0; i < end.Count; i++)
        {
            if (i < initial.Count && initial.Controller(i) == 0 && initial.Zone(i) == CardZone.ExtraDeck &&
                end.Zone(i) is CardZone.Graveyard or CardZone.Banished) extraSpent++;
            bool held = i < initial.Count && initial.Controller(i) == 0 && initial.Zone(i) == CardZone.Hand;
            bool retained = end.Controller(i) == 0 && end.Zone(i) == CardZone.Hand;
            if (retained && !held) gained++;
            if (held && !retained) spent++;
        }
        return new Outlook(initial.Turn > 1 ? initial.Life(1) - end.Life(1) : 0, threats,
            board.control, board.removals, board.protectedControl, followUp, board.repeatNegations, board.incomplete,
            gained,spent,board.responseDraws,board.responseHandDelta,board.flexibleUses,board.extraTargets,
            board.disruptionSources,firstDraw,extraSpent,board.disruptionUnits);
    }

    internal static (int order, string reason) CompareOutlook(Outlook a, Outlook b, bool breakTies = true)
    {
        if (a.damage != b.damage) return (b.damage.CompareTo(a.damage), "opposing LP lost to combat and effects");
        if (a.threats != b.threats) return (b.threats.CompareTo(a.threats), "visible threats removed");
        if (a.disruptionUnits != b.disruptionUnits)
            return (b.disruptionUnits.CompareTo(a.disruptionUnits), "effective disruption after coverage, repeats and shared copies");
        if (a.sources != b.sources) return (b.sources.CompareTo(a.sources), "distinct disruption sources");
        if (a.firstDraw != b.firstDraw)
            return ((a.firstDraw == 0 ? int.MaxValue : a.firstDraw).CompareTo(
                b.firstDraw == 0 ? int.MaxValue : b.firstDraw), "earlier own-turn draw");
        if (a.resourceValue != b.resourceValue)
            return (b.resourceValue.CompareTo(a.resourceValue), "resources, flexibility and protected uses");
        if (a.extraSpent != b.extraSpent)
            return (a.extraSpent.CompareTo(b.extraSpent), "fewer Extra Deck cards spent");
        int primaryA = a.control - a.repeatNegations, primaryB = b.control - b.repeatNegations;
        if (breakTies && primaryA != primaryB) return (primaryB.CompareTo(primaryA), "primary negations and silences");
        return (0,null);
    }

    private static (int order, string reason) CompareRoutes(Candidate a, Candidate b)
    {
        if (a.lethal != b.lethal) return (a.lethal ? -1 : 1, "verified lethal");
        bool keepA = a.incumbent || a.shorterEquivalent;
        bool reconsider = keepA != (b.incumbent || b.shorterEquivalent);
        if (a.lethal && !reconsider) return (a.actions.CompareTo(b.actions), "earlier lethal");
        bool lossA = a.steps[^1].state.life[0] == 0, lossB = b.steps[^1].state.life[0] == 0;
        if (lossA != lossB) return (lossA ? 1 : -1, "avoiding own defeat");
        var strategic = CompareOutlook(a.outlook,b.outlook,!reconsider);
        if (reconsider && (a.lethal || strategic.order == 0))
            return (keepA ? -1 : 1,"keep the verified route on equal outcomes");
        if (strategic.order != 0) return strategic;
        if (a.steps[0].state.turn > 1 && a.exposed != b.exposed)
            return (a.exposed.CompareTo(b.exposed), "fewer exposed monsters");
        return (a.actions.CompareTo(b.actions), "shorter route");
    }

    private static Policy Rank(List<Candidate> lines, bool concise, bool live = false)
    {
        string Verdict(int i, int j)
        {
            var (order, reason) = live ? CompareRoutes(lines[i], lines[j]) : Compare(lines[i], lines[j], concise);
            return order == 0 ? "These lines tie on the measured criteria." :
                $"Line {(order < 0 ? i : j) + 1:00} wins on {reason}.";
        }
        var indices = Enumerable.Range(0, lines.Count).ToArray();
        return new Policy(live ? "Verified combo routes" : concise ? "Fewer actions" : "Early effects & resources",
            live ? indices : indices.OrderBy(i => lines[i], Preference(concise)).ToArray(),
            indices.Select(i => indices.Select(j => Verdict(i, j)).ToArray()).ToArray());
    }
}
