using System;
using System.IO;
using Route = MistEra.Duels.EraDuelHost.ComboProjection.Route;

namespace MistEra.Duels
{

// Count each physical card once. A draw later discarded, or a hand card
// simply moved to the field, is not a net gain.
internal readonly struct CardAdvantage
{
    public int opening { get; }
    public int hand { get; }
    public int field { get; }
    public int draws { get; }
    internal CardAdvantage(int opening, int hand, int field, int draws)
    {
        this.opening = opening;
        this.hand = hand;
        this.field = field;
        this.draws = draws;
    }
    public override string ToString() => $"{opening}/{hand}/{field}/{draws}";
    public int net => hand + this.field - opening;

    internal static int OpeningHand(Route route, int player)
    {
        while (route.previous != null) route = route.previous;
        int count = 0;
        for (int i = 0; i < route.state.Count; i++)
            if (route.state.Controller(i) == player && route.state.Zone(i) == CardZone.Hand) count++;
        return count;
    }

    internal static CardAdvantage Measure(DuelState state, int player, int opening, int draws)
    {
        var end = EraBoardEvaluation.ProjectEnd(state);
        int hand = 0, field = 0;
        for (int i = 0; i < end.Count; i++)
        {
            if (end.Controller(i) != player) continue;
            if (end.Zone(i) == CardZone.Hand) hand++;
            if (end.Zone(i) is CardZone.Monster or CardZone.BackRow) field++;
        }
        return new CardAdvantage(opening, hand, field, draws);
    }

    // A single reference point keeps comparisons transitive. The 1.0
    // tolerance applies to the strongest verified board in this outcome.
    internal static (int order, string reason) Compare(double peak, double a, int gainA, double b, int gainB)
    {
        // Fractional scores such as 2.7 and 1.7 can differ by one rounding bit.
        const double tolerance = 1.0 + 1e-12;
        bool insideA = peak - a <= tolerance, insideB = peak - b <= tolerance;
        if (insideA != insideB) return (insideB.CompareTo(insideA), "staying within 1 disruption of the best board");
        if (insideA && gainA != gainB) return (gainB.CompareTo(gainA), "net cards after responses");
        if (a != b) return (b.CompareTo(a), "verified disruption");
        return (gainB.CompareTo(gainA), "net cards after responses");
    }

#if UNITY_EDITOR || DUEL_BRIDGE
    internal static void Check(CardsDB deck)
    {
        static bool Ahead(double a, int left, double b, int right) => Compare(3.5, a, left, b, right).order < 0;
        if (!Ahead(3, 2, 3.5, 0) || !Ahead(3.5, 0, 2, 4) || !Ahead(3, 2, 2, 4) ||
            !Ahead(2.5, 1, 3.5, 0) || !Ahead(3.5, 0, 2.499, 9) || !Ahead(3.5, 1, 3, 1) ||
            !Ahead(2, 0, 1.5, 9) || Compare(2.7, 1.7, 2, 2.7, 0).order >= 0)
            throw new InvalidDataException("Card advantage escaped the anchored disruption window.");

        var s = new DuelState(deck);
        s.Add(36326160, 0, CardZone.Hand);
        s.AddAnyCard();
        var root = new Route { state = s.Fork() };
        s.Add(73810864, 1, CardZone.Hand);
        s.Add(60764609, 0, CardZone.Graveyard);
        s.Add(46640168, 0, CardZone.Banished);
        s.Add(93672138, 0, CardZone.Monster);
        s.Add(98567237, 0, CardZone.BackRow);
        int opening = OpeningHand(new Route { previous = root, state = s }, 0);
        if (opening != 2 || Measure(s, 0, opening, 0).net != 2 ||
            !s.Move(1, CardZone.Graveyard, MoveReason.Discard) || Measure(s, 0, opening, 1).net != 1)
            throw new InvalidDataException("Incorrect hand, field or anonymous discard in net cards.");
    }
#endif
}
}
