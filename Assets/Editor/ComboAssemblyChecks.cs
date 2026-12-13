using System;
using System.Collections.Generic;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

// The library only receives the discovery results. These IDs select test inputs
// and assertions, never a recovery policy or a list of actions to recommend.
public static class ComboAssemblyChecks
{
    private const int Ki = 36326160, Ash = 14558128, Crimson = 28803166, Engraver = 60764609,
        Chamber = 80801743, Sunny = 93672138;

    public static void Run(DeckAnalysis graph, DeckAnalysis.ComboReport deep,
        Action<DuelState> setup, Func<DuelState, bool> play)
    {
        Assert.IsNotNull(deep.best);
        var library = graph.CompileComponents(deep);
        Assert.Greater(library.Count, 0);
        bool reusable = false;
        foreach (var part in library.Components)
            reusable |= part.length > 1 && part.products.Count > 0 && part.consumed.Count > 0;
        Assert.IsTrue(reusable);

        DeckAnalysis.ComboLine Assemble(DuelState input, string scenario)
        {
            var original = input.Fork();
            var report = library.Assemble(input, setup, play);
            AssertSame(original, input, scenario + " changed its input");
            Assert.IsNotNull(report.best, scenario);
            var line = report.best;
            Assert.IsFalse(report.budgetReached);
            Assert.IsFalse(line.board.incomplete);
            var replay = original.Fork();
            var trace = new List<string>();
            foreach (var move in line.plays)
            {
                var piece = graph[move.cardId];
                var label = move.kind == DeckAnalysis.PlayKind.Activate ?
                    piece.abilities[move.activation.abilityIndex].definition.id : move.kind.ToString();
                trace.Add(label + " " + piece.card.name +
                    (move.activation.costId > 0 ? " paying " + graph[move.activation.costId].card.name : ""));
                if (move.kind == DeckAnalysis.PlayKind.Activate && move.cardId == Engraver &&
                    move.activation.abilityIndex == 2)
                    Assert.AreEqual(CardZone.Graveyard, replay.Zone(move.source),
                        "Engraver cannot revive until an actual copy has entered the graveyard.");
                Assert.IsTrue(move.Replay(replay), $"{scenario} invalid continuation at {move.cardId}");
            }
            AssertSame(line.position, replay, scenario + " replay");
            Debug.Log($"RECOVERY {scenario} " + string.Join(" > ", trace));
            var end = replay.Fork();
            end.BeginPhase(Phase.End);
            var field = new List<string>();
            for (int i = 0; i < end.Count; i++)
                if (end.Controller(i) == 0 && (end.Zone(i) == CardZone.Monster || end.Zone(i) == CardZone.BackRow))
                    field.Add(graph[end.VisibleId(0, i)].card.name);
            Debug.Log($"ASSEMBLY {scenario} components={library.Count} moves={line.plays.Count} " +
                $"disruptions={line.interruptions} attack={line.attack} branches={report.branches} " +
                $"budget={report.budgetReached} incomplete={line.board.incomplete} field={string.Join(", ", field)}");
            return line;
        }

        var fresh = Assemble(graph.Opening(new[] { Ki }), "fresh");
        Assert.IsTrue(LongComboChecks.Matches(fresh.position));
        Assert.IsTrue(Has(fresh.position, Chamber, CardZone.BackRow));
        Assert.GreaterOrEqual(fresh.interruptions, 2);

        var stopped = Interrupt(graph, deep.best, Crimson);
        Assert.IsTrue(Has(stopped, Crimson, CardZone.Monster));
        Assert.IsFalse(Has(stopped, Engraver, CardZone.Graveyard));
        var recovered = Assemble(stopped, "Ash on Crimson Tears");
        Assert.GreaterOrEqual(recovered.interruptions, 2);
        Assert.GreaterOrEqual(recovered.attack, 6300);
        Assert.IsTrue(Has(recovered.position, Chamber, CardZone.BackRow));
        Assert.Greater(recovered.plays.Count, 0);
        Assert.IsTrue(Has(recovered.position, Sunny, CardZone.Monster) || recovered.interruptions > 0,
            "The continuation must reach Sunny or demonstrate another disruption.");

        // A previously selected line becomes impossible once its partner effect is spent.
        // No second Normal Summon or fresh copy of that activation can be granted.
        var early = Interrupt(graph, deep.best, Ki);
        var alternate = Assemble(early, "Ash on Ki-sikil");
        Assert.GreaterOrEqual(alternate.interruptions, 2);
        Assert.IsTrue(LongComboChecks.Matches(alternate.position));
        foreach (var move in alternate.plays)
        {
            Assert.AreNotEqual(DeckAnalysis.PlayKind.Normal, move.kind);
            Assert.IsFalse(move.kind == DeckAnalysis.PlayKind.Activate && move.cardId == Ki);
        }
        var empty = Assemble(graph.Opening(Array.Empty<int>()), "empty hand");
        Assert.AreEqual(0, empty.plays.Count);
        Assert.AreEqual(0, empty.interruptions);
        var hidden = graph.Opening(new[] { Ki });
        int hiddenSlot = -1;
        for (int i = 0; i < hidden.Count; i++)
            if (hidden.Zone(i) == CardZone.Hand) hiddenSlot = i;
        Assert.AreEqual(0, library.Assemble(hidden, unseen: new[] { hiddenSlot }).best.plays.Count);
        Assert.Throws<ArgumentException>(() => library.Assemble(hidden, unseen: new[] { -1 }));

        var token = graph.Opening(Array.Empty<int>());
        token.Add(27204312, 0, CardZone.Monster);
        Assert.AreEqual(1, library.Assemble(token, depth: 0).best.field);

        var watched = graph.Opening(new[] { Ki });
        int watcher = watched.Add(23434538, 1, CardZone.Hand);
        int opponentDraw = watched.Add(Ash, 1, CardZone.Deck);
        Assert.IsTrue(watched.TryActivate(1, watcher, 0, watcher));
        Assert.IsTrue(watched.ResolveTop());
        var observed = library.Assemble(watched, depth: 2);
        Assert.IsTrue(observed.lines.Exists(x => x.position.Zone(opponentDraw) == CardZone.Hand));
        foreach (var candidate in observed.lines) Assert.AreEqual(0, candidate.draws);

        // Replan after every real resolution, including draws. Never pass the
        // unexecuted suffix of the previous prediction back into the planner.
        var live = stopped.Fork();
        int decisions = 0;
        while (true)
        {
            var decision = library.ChooseNext(live, setup, play);
            if (decision == null) break;
            Assert.Less(++decisions, 40, "Replanning loop");
            Assert.IsTrue(decision.Replay(live));
        }
        Assert.Positive(decisions);
        var proof = graph.EvaluateBoard(live, setup, play, null, 2048);
        Debug.Log($"REPLAN decisions={decisions} disruptions={proof.evidence.Count}");
        Assert.GreaterOrEqual(proof.evidence.Count, 2);
        var otherOrder = graph.Opening(new[] { Ki }, seed: 1234);
        otherOrder.Add(Ash, 1, CardZone.Hand);
        var first = library.ChooseNext(otherOrder, setup, play);
        Assert.AreEqual(fresh.plays[0].cardId, first.cardId);
        Assert.AreEqual(fresh.plays[0].kind, first.kind);
    }

    private static DuelState Interrupt(DeckAnalysis graph, DeckAnalysis.ComboLine reference, int id)
    {
        var game = graph.Opening(new[] { Ki });
        int ash = game.Add(Ash, 1, CardZone.Hand);
        foreach (var move in reference.plays)
        {
            if (move.kind != DeckAnalysis.PlayKind.Activate || move.cardId != id ||
                move.activation.abilityIndex != 0)
            {
                Assert.IsTrue(move.Replay(game), $"Could not replay prefix before {id} at {move.cardId}");
                continue;
            }
            var a = move.activation;
            Assert.AreEqual(id, game.VisibleId(0, move.source));
            Assert.IsTrue(game.TryActivate(0, move.source, a.abilityIndex, a.cost, a.target, a.secondTarget));
            Assert.IsTrue(game.TryActivate(1, ash, 0, ash));
            Assert.AreEqual(CardZone.Graveyard, game.Zone(ash));
            Assert.IsTrue(game.ResolveTop());
            Assert.IsTrue(game.TopEffectNegated);
            Assert.IsTrue(game.ResolveTop());
            Assert.AreEqual(0, game.ChainCount);
            Assert.IsFalse(game.TryActivate(0, move.source, a.abilityIndex), "Negated effect already spent");
            return game;
        }
        throw new AssertionException("Missing interruption point " + id);
    }

    private static bool Has(DuelState state, int id, CardZone zone)
    {
        for (int i = 0; i < state.Count; i++)
            if (state.Zone(i) == zone && state.Controller(i) == 0 && state.VisibleId(0, i) == id) return true;
        return false;
    }

    private static void AssertSame(DuelState expected, DuelState actual, string context)
    {
        Assert.AreEqual(expected.Count, actual.Count, context);
        Assert.AreEqual(expected.ChainCount, actual.ChainCount, context);
        Assert.AreEqual(expected.PendingChoice, actual.PendingChoice, context);
        Assert.AreEqual(expected.Turn, actual.Turn, context);
        Assert.AreEqual(expected.ActivePlayer, actual.ActivePlayer, context);
        Assert.AreEqual(expected.CurrentPhase, actual.CurrentPhase, context);
        for (int slot = 0; slot < expected.Count; slot++)
        {
            Assert.AreEqual(expected.Zone(slot), actual.Zone(slot), context);
            Assert.AreEqual(expected.Controller(slot), actual.Controller(slot), context);
            Assert.AreEqual(expected.MonsterPosition(slot), actual.MonsterPosition(slot), context);
            Assert.AreEqual(expected.EquippedTo(slot), actual.EquippedTo(slot), context);
            Assert.AreEqual(expected.AttachedTo(slot), actual.AttachedTo(slot), context);
            for (int player = 0; player < 2; player++)
                Assert.AreEqual(expected.VisibleId(player, slot), actual.VisibleId(player, slot), context);
        }
        for (int player = 0; player < 2; player++)
        {
            Assert.AreEqual(expected.Life(player), actual.Life(player), context);
            var before = new List<Activation>();
            var after = new List<Activation>();
            expected.CollectActivations(player, before);
            actual.CollectActivations(player, after);
            CollectionAssert.AreEqual(before, after, context);
        }
    }
}
