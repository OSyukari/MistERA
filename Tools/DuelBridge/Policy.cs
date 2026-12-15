using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

// Compare only replay evidence. Both policies use the exact same candidate set.
internal sealed partial class Program
{
    private record Policy(string name, int[] rank, string[][] reasons);

    private static PlayerOutlook Evidence(Candidate line)
    {
        var end = line.steps[^1].state;
        return new PlayerOutlook {
            lethal = line.lethal, unverified = end.life.Contains(0), met = line.met,
            targeted = line.satisfied.Length != 0, actions = line.actions,
            cleared = line.cleared, responses = line.responses, firstRemoval = line.firstRemoval,
            fastCards = line.fastCards, hand = line.hand.Length, turn = line.steps[0].state.turn,
            field = end.cards.Count(t => t.player == 0 && t.zone is "Monster" or "BackRow"),
            life = end.life[0], exposed = line.exposed, recycled = line.recycled,
            damage = line.damage, firstDraw = line.draws.FirstOrDefault()
        };
    }

    private static (int order, string reason) Compare(Candidate a, Candidate b, bool concise) =>
        PlayerOutlook.Compare(Evidence(a), Evidence(b), concise);

    private static IComparer<Candidate> Preference(bool concise) =>
        Comparer<Candidate>.Create((a, b) => Compare(a, b, concise).order);

    internal static Outlook EvaluateLive(DeckAnalysis graph, DuelState initial, DuelState end, BoardResult board,
        int firstDraw) => Outlook.EvaluateLive(graph, initial, end, board, firstDraw);

    internal static (int order, string reason) CompareOutlook(Outlook a, Outlook b, bool breakTies = true)
        => Outlook.CompareOutlook(a, b, breakTies);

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
