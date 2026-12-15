#if UNITY_EDITOR || DUEL_BRIDGE
using System;
using System.IO;
using System.Linq;

namespace MistEra.Duels
{

internal static class OpponentTurnChecks
{
    const int Sunny = 93672138, Ki = 9205574, Lil = 36609519, Ash = 14558128;
    const int Caesar = 79559912, Lacrima = 46640168, Engraver = 60764609, Requiem = 2463794;

    internal static void Check(CardsDB deck)
    {
        CheckTwins(deck);
        CheckCombined(deck);
        CheckDetach(deck, 8000, hasPayment: true);
        CheckDetach(deck, 1200, hasPayment: true);
        CheckDetach(deck, 1200, hasPayment: false);
    }

    static void CheckCombined(CardsDB deck)
    {
        const int abao = 4731783;
        var s = new DuelState(deck);
        int engraver = s.Add(Engraver, 0, CardZone.Monster);
        int lacrima = s.Add(Lacrima, 0, CardZone.Monster);
        int caesar = s.Add(Caesar, 0, CardZone.ExtraDeck);
        int ki = s.Add(Ki, 0, CardZone.Monster);
        int lil = s.Add(Lil, 0, CardZone.Monster);
        int sunny = s.Add(Sunny, 0, CardZone.ExtraDeck);
        if (!s.TrySummon(0, caesar, new[] { engraver, lacrima }) || !s.TrySummon(0, sunny, new[] { ki, lil }))
            throw new InvalidDataException("Could not prepare the combined field.");
        s.Add(abao, 0, CardZone.Monster);
        s.Add(Ash, 0, CardZone.Deck);
        var evaluator = new EraBoardEvaluation(deck, s);
        var plan = EraDuelHost.OpponentTurnPlanner.Search(evaluator, s);
        int draw = plan.steps.FindIndex(step => step.results.Contains("Draw Any card"));
        int discard = plan.steps.FindIndex(step => step.action == "Activate" && step.card == abao &&
            step.payments.SequenceEqual(new[] { 0 }));
        if (!plan.replayed || plan.disruption != 3.5 || plan.damage != 1200 || draw < 0 || discard <= draw ||
            plan.steps.Count(step => step.action == "Activate" && step.card == Caesar) != 2 ||
            plan.steps.Any(step => step.card == Sunny && step.effect != "pair"))
            throw new InvalidDataException($"Expected two negates, two destructions and burn on one replay. Got {plan.disruption} and {plan.damage}.");
        var limited = EraDuelHost.OpponentTurnPlanner.Search(evaluator, s, 1);
        if (!limited.partial || !limited.replayed || limited.steps.Count != 0 || limited.disruption != 0)
            throw new InvalidDataException("A pending chain was credited or a bounded probe reported full coverage.");
    }

    static void CheckTwins(CardsDB deck)
    {
        var state = new DuelState(deck);
        int ki = state.Add(Ki, 0, CardZone.Monster);
        int lil = state.Add(Lil, 0, CardZone.Monster);
        int sunny = state.Add(Sunny, 0, CardZone.ExtraDeck);
        int top = state.Add(Ash, 0, CardZone.Deck);
        if (!state.TrySummon(0, sunny, new[] { ki, lil }))
            throw new InvalidDataException("Could not prepare Sunny with both revivable Twins.");

        var plan = EraDuelHost.OpponentTurnPlanner.Search(new EraBoardEvaluation(deck, state), state);
        int Activation(int card, string effect) => plan.steps.FindIndex(s =>
            !s.opponent && s.action == "Activate" && s.card == card && s.effect == effect);
        int pair = Activation(Sunny, "pair"), draw = Activation(Ki, "draw"), pop = Activation(Lil, "destroy");
        if (!plan.replayed || plan.disruption <= 0 || pair < 0 || draw <= pair || pop <= pair ||
            !plan.steps.Skip(pair + 1).Take(Math.Min(draw, pop) - pair - 1).Any(s => !s.opponent && s.action == "Accept"))
            throw new InvalidDataException("Sunny must revive a pair that demonstrates both draw and removal.");

        // Both simultaneous triggers belong on the same chain, in either legal order.
        int first = Math.Min(draw, pop), last = Math.Max(draw, pop);
        var resolved = plan.steps.Skip(last + 1).Where(s => !s.opponent && s.action == "Resolve" &&
            (s.card == Ki || s.card == Lil)).Select(s => s.card).ToArray();
        if (plan.steps.Skip(first + 1).Take(last - first - 1).Any(s => s.action == "Resolve") ||
            !resolved.SequenceEqual(new[] { plan.steps[last].card, plan.steps[first].card }))
            throw new InvalidDataException("Twin triggers did not resolve on one chain in reverse order.");
        if (plan.steps.Any(s => s.card == Ash) ||
            plan.steps.Count(s => s.results?.Contains("Draw Any card") == true) != 1)
            throw new InvalidDataException("The projected draw must remain anonymous and unavailable as Ash.");
        if (state.Zone(sunny) != CardZone.Monster || state.Zone(top) != CardZone.Deck ||
            state.Zone(ki) != CardZone.Graveyard || state.Zone(lil) != CardZone.Graveyard || state.ActivePlayer != 0)
            throw new InvalidDataException("The opponent-turn probe changed the original Sunny board.");
    }

    static void CheckDetach(CardsDB deck, int life, bool hasPayment)
    {
        var state = new DuelState(deck, secondLife: life);
        int engraver = state.Add(Engraver, 0, CardZone.Monster);
        int lacrima = state.Add(Lacrima, 0, CardZone.Monster);
        int caesar = state.Add(Caesar, 0, CardZone.ExtraDeck);
        // Force Lacrima as the only detach. Engraver can pay for its trigger
        // only in the graveyard, and Lacrima cannot return itself.
        if (!state.TrySummon(0, caesar, new[] { engraver, lacrima }) ||
            !state.Move(engraver, hasPayment ? CardZone.Graveyard : CardZone.Banished, MoveReason.Move))
            throw new InvalidDataException("Could not prepare Caesar's single remaining payment.");

        var plan = EraDuelHost.OpponentTurnPlanner.Search(new EraBoardEvaluation(deck, state), state);
        int response = plan.steps.FindIndex(s => !s.opponent && s.action == "Activate" && s.card == Caesar);
        int opposing = plan.steps.FindIndex(s => s.opponent && s.action == "Activate" && s.card == Requiem);
        int resolved = plan.steps.FindIndex(s => s.opponent && s.action == "Resolve" && s.card == Requiem);
        if (!plan.replayed || opposing < 0 || response <= opposing || resolved <= response ||
            plan.steps.Count(s => !s.opponent && s.card == Caesar && s.action == "Activate") != 1)
            throw new InvalidDataException("Caesar must respond once to Requiem and resolve the chain.");
        var burns = plan.steps.FindAll(s => !s.opponent && s.action == "Activate" && s.card == Lacrima && s.effect == "burn");
        int expected = hasPayment ? 1200 : 0;
        if (burns.Count != (hasPayment ? 1 : 0) || hasPayment && plan.steps.IndexOf(burns[0]) <= resolved ||
            plan.damage != expected || plan.steps.Sum(s => s.damage) != expected || plan.lethal != (life == expected))
            throw new InvalidDataException($"Incorrect post-chain Lacrima burn with {life} LP and payment={hasPayment}.");
        if (state.Life(1) != life || state.AttachedTo(lacrima) != caesar || state.ChainCount != 0)
            throw new InvalidDataException("The opponent-turn probe spent a live material or changed LP.");

        if (hasPayment) return;
        if (!state.Move(lacrima, CardZone.Banished, MoveReason.Move))
            throw new InvalidDataException("Could not remove the last material.");
        var empty = EraDuelHost.OpponentTurnPlanner.Search(new EraBoardEvaluation(deck, state), state);
        if (empty.steps.Any(s => !s.opponent && s.action == "Activate" && s.card == Caesar) ||
            empty.damage != 0 || empty.disruption != 0 || empty.lethal)
            throw new InvalidDataException("An empty Caesar provided an unpaid response.");
    }
}
}
#endif
