using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class DeckAnalysisChecks
{
    private const int Requiem = 2463794, Crimson = 28803166, Paradise = 99989863,
        Desirae = 82135803, Deal = 6636319, Lil = 73810864, Frost = 54257392;

    public static void Run(CardsDB db)
    {
        var graph = new DeckAnalysis(db);
        Assert.AreEqual(35, graph.Count);
        Assert.IsTrue(graph[Deal].roles.HasFlag(PieceRole.SendAsCost));
        Assert.IsTrue(graph[Crimson].roles.HasFlag(PieceRole.Send));
        Assert.IsTrue(graph[Desirae].roles.HasFlag(PieceRole.Remove));
        Assert.IsTrue(graph[Desirae].roles.HasFlag(PieceRole.Silence));
        Assert.IsTrue(graph[79559912].roles.HasFlag(PieceRole.Negate));
        Assert.IsFalse(graph[79559912].roles.HasFlag(PieceRole.Search));
        Assert.IsTrue(graph[79559912].missingTargets.HasFlag(PieceRole.Search));
        Assert.IsTrue(graph[29301450].roles.HasFlag(PieceRole.TemporaryRemoval));
        Assert.IsFalse(graph[Requiem].roles.HasFlag(PieceRole.Remove));
        CollectionAssert.Contains(graph[Deal].materialFor, Requiem);
        foreach (var piece in graph.Pieces)
            Debug.Log("DECK_ROLE " + piece.card.id + " | " + piece.card.name + " | " + piece.roles);

        var opponent = new DuelState(db);
        opponent.Add(Lil, 1, CardZone.Monster);
        int extension = opponent.Add(Frost, 1, CardZone.Hand);
        opponent.BeginPhase(Phase.Main, true);
        int tested = 0, indirectCount = 0;
        foreach (var trial in graph.ProbeMonsters(opponent, g => g.TryActivate(1, extension, 0)))
        {
            tested++;
            Assert.IsFalse(trial.proof.budgetReached || trial.proof.unsupportedChoice, trial.piece.card.name);
            if (!trial.proof.Found) continue;
            Debug.Log("DECK_TRIAL " + trial.piece.card.name + " | " + trial.proof.steps.Count);
            if (trial.proof.steps.Count > 1) indirectCount++;
        }
        Assert.AreEqual(28, tested);
        Assert.GreaterOrEqual(indirectCount, 1);
        Assert.AreEqual(2, opponent.Count);
        Assert.AreEqual(CardZone.Hand, opponent.Zone(extension));

        // Every other copy remains in its printed deck. No graveyard payment is supplied.
        var game = new DuelState(db);
        int source = -1;
        foreach (var card in db.data)
            for (int i = 0; i < card.copies; i++)
            {
                if (card.id == Requiem) source = game.Add(card.id, 0, CardZone.Monster);
                else game.Add(card.id, 0, card.recipe == null ? CardZone.Deck : CardZone.ExtraDeck);
            }
        int normal = game.Add(Lil, 1, CardZone.Hand);
        int extender = game.Add(Frost, 1, CardZone.Hand);
        game.BeginPhase(Phase.Main, true);
        Assert.IsTrue(game.TryNormalSummon(1, normal));

        bool Extend(DuelState branch) => branch.TryActivate(1, extender, 0);
        var noEvent = graph.FindRemoval(game, 0, source);
        Assert.IsFalse(noEvent.Found);
        Assert.IsFalse(noEvent.budgetReached);
        Assert.IsFalse(graph.FindRemoval(game, 0, source, Extend, maxActivations: 3).Found);
        var tiny = graph.FindRemoval(game, 0, source, Extend, maxBranches: 1);
        Assert.IsTrue(tiny.budgetReached);
        Assert.IsFalse(tiny.Found);

        var proof = graph.FindRemoval(game, 0, source, Extend);
        Assert.IsTrue(proof.Found, "Full deck should produce removal after a later Special Summon.");
        CollectionAssert.AreEqual(new[] { Requiem, Crimson, Paradise, Desirae },
            proof.steps.ConvertAll(s => s.ability.source.id));
        Assert.IsTrue(proof.steps[2].afterOpponentAction);
        Assert.AreEqual(source, proof.steps[3].activation.cost);
        Assert.AreEqual(CardZone.ExtraDeck, proof.outcome.Zone(source));
        Assert.AreEqual(1, proof.outcome.Owner(proof.removedSlot));
        Assert.AreEqual(CardZone.Graveyard, proof.outcome.Zone(proof.removedSlot));
        Assert.AreEqual(CardZone.Monster, game.Zone(source));
        Assert.AreEqual(CardZone.Hand, game.Zone(extender));
        Assert.AreEqual(0, game.ChainCount);
        foreach (var s in proof.steps)
            Debug.Log($"DECK_PROOF {s.ability.source.name} | {s.ability.definition.id} | wait={s.afterOpponentAction} | cost={s.activation.costId}");

        // Remove each downstream piece separately.
        foreach (int missing in new[] { Crimson, Paradise, Desirae })
        {
            var reduced = CardsDB.LoadJson(db.ToJson());
            reduced.GetDefinition(missing).copies = 0;
            var reducedGraph = new DeckAnalysis(reduced);
            var g = new DuelState(reduced);
            int start = g.Add(Requiem, 0, CardZone.Monster);
            foreach (var piece in reducedGraph.Pieces)
                if (piece.card.id != Requiem)
                    for (int i = 0; i < piece.card.copies; i++)
                        g.Add(piece.card.id, 0, piece.card.recipe == null ? CardZone.Deck : CardZone.ExtraDeck);
            g.Add(Lil, 1, CardZone.Monster);
            int x = g.Add(Frost, 1, CardZone.Hand);
            g.BeginPhase(Phase.Main, true);
            var blocked = reducedGraph.FindRemoval(g, 0, start, b => b.TryActivate(1, x, 0));
            Assert.IsFalse(blocked.Found, missing.ToString());
            Assert.IsFalse(blocked.budgetReached);
        }

        var response = new DuelState(db);
        int knight = response.Add(29301450, 0, CardZone.Monster);
        response.Add(Lil, 1, CardZone.Monster);
        int hand = response.Add(23434538, 1, CardZone.Hand);
        response.BeginPhase(Phase.Main, true);
        var evasion = graph.FindRemoval(response, 0, knight, b => b.TryActivate(1, hand, 0, hand));
        Assert.IsTrue(evasion.Found);
        Assert.AreEqual(CardZone.Banished, evasion.outcome.Zone(evasion.removedSlot));
        Assert.AreEqual(1, evasion.outcome.ChainCount);
        Assert.AreEqual(CardZone.Hand, response.Zone(hand));

        // Different IDs and a payment-triggered follow-up. Only the chosen cost can supply the event.
        var custom = CardsDB.LoadJson(@"{
          ""data"":[
            {""id"":1,""name"":""Bell"",""type"":""Effect Monster"",""copies"":1,""abilities"":[
              {""id"":""ring"",""timing"":""Fast"",""from"":""Monster"",""cost"":{""zone"":""Hand""},
               ""payAs"":""Discard"",""payTo"":""Graveyard"",""steps"":[{""$type"":""Life"",""amount"":50}]}]},
            {""id"":2,""name"":""Echo"",""type"":""Effect Monster"",""copies"":1,""abilities"":[
              {""id"":""return"",""from"":""Graveyard"",""timing"":""Trigger"",""on"":""Discarded"",
               ""eventSelf"":true,""target"":{""zone"":""Monster"",""side"":""Opponent""},
               ""steps"":[{""$type"":""Move"",""use"":""Target"",""to"":""Hand""}]}]}
          ]}");
        var example = new DuelState(custom);
        int bell = example.Add(1, 0, CardZone.Monster);
        example.Add(2, 0, CardZone.Hand);
        int enemy = example.Add(1, 1, CardZone.Monster);
        example.BeginPhase(Phase.Main, true);
        var indirect = new DeckAnalysis(custom).FindRemoval(example, 0, bell);
        Assert.IsTrue(indirect.Found);
        Assert.AreEqual(2, indirect.steps.Count);
        Assert.AreEqual(CardZone.Hand, indirect.outcome.Zone(enemy));
    }
}
