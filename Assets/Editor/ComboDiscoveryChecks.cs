using System;
using System.Collections.Generic;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class ComboDiscoveryChecks
{
    private const int Ki = 36326160, Lil = 73810864, Frost = 54257392, EvilLil = 36609519,
        Requiem = 2463794, Trap = 10045474, Ash = 14558128;

    private static void Setup(DuelState state)
    {
        state.Add(Lil, 1, CardZone.Monster);
        state.Add(Frost, 1, CardZone.Hand);
    }

    private static bool Extend(DuelState state) => state.TryActivate(1, state.Count - 1, 0);

    private static bool Controls(DuelState state, int id)
    {
        for (int i = 0; i < state.Count; i++)
            if (state.Zone(i) == CardZone.Monster && state.VisibleId(0, i) == id) return true;
        return false;
    }

    private static string Describe(CardsDB db, DeckAnalysis.ComboLine line)
    {
        var board = new List<string>();
        var actions = new List<string>();
        var state = line.position.Fork();
        state.BeginPhase(Phase.End);
        for (int i = 0; i < state.Count; i++)
            if (state.Zone(i) == CardZone.Monster || state.Zone(i) == CardZone.BackRow)
                board.Add(db.GetDefinition(state.VisibleId(0, i)).name);
        foreach (var step in line.plays)
        {
            var card = db.GetDefinition(step.cardId);
            actions.Add((step.kind == DeckAnalysis.PlayKind.Activate ?
                card.abilities[step.activation.abilityIndex].id : step.kind.ToString()) + " " + card.name);
        }
        return $"disruptions={line.interruptions} atk={line.attack} hand={line.hand} draws={line.draws} field={string.Join(", ", board)} | "
            + string.Join(" > ", actions);
    }

    public static void Run(CardsDB db)
    {
        var graph = new DeckAnalysis(db);
        var hand = new[] { Ki };
        LongComboChecks.Run(db);
        var deep = graph.Discover(hand, Setup, Extend);
        Debug.Log($"DEEP_STATS explored={deep.branches} evaluated={deep.evaluated} pruned={deep.pruned} budget={deep.budgetReached}");
        Debug.Log("DEEP_BEST " + Describe(db, deep.best));
        var match = deep.best;
        foreach (var line in deep.lines)
            Debug.Log($"DEEP_OPTION sources={line.board.provenSources.Count} protected={line.protection} reference={LongComboChecks.Matches(line.position)} " + Describe(db, line).Split('|')[0]);
        Assert.IsTrue(LongComboChecks.Matches(match.position), "Rank the benchmark board first from only Ki-sikil.");
        Assert.GreaterOrEqual(match.interruptions, 2);
        Assert.IsFalse(match.board.incomplete);
        var original = graph.Opening(hand);
        var copies = new List<int>();
        foreach (var card in db.data)
            for (int i = 0; i < card.copies; i++) copies.Add(card.id);
        string Name(int slot) => slot < 0 ? "-" : match.IsUnseenDraw(slot) ? "draw" : db.GetDefinition(copies[slot]).name;
        foreach (var m in match.plays)
        {
            var detail = new List<string>();
            if (m.materials != null) foreach (int slot in m.materials) detail.Add(Name(slot));
            if (m.kind == DeckAnalysis.PlayKind.Activate)
            {
                detail.Add("cost=" + Name(m.activation.cost));
                detail.Add("target=" + Name(m.activation.target));
                if (match.IsUnseenDraw(m.activation.cost)) Assert.AreEqual(0, m.activation.costId);
            }
            foreach (var decision in m.choices)
            {
                if (decision.slot >= 0) detail.Add(Name(decision.slot));
                if (decision.group != null) foreach (int slot in decision.group) detail.Add(Name(slot));
            }
            Assert.IsTrue(m.Replay(original), "Replay failed on " + m.cardId);
            Debug.Log($"TRACE_PLAY {m.kind} {Name(m.source)} zone={original.MonsterPosition(m.source)} | {string.Join(", ", detail)}");
        }
        Assert.IsTrue(LongComboChecks.Matches(original));
        Assert.GreaterOrEqual(match.attack, 8900);
        Assert.AreEqual(CardZone.BackRow, original.Zone(copies.IndexOf(80801743)), "Keep the free set from the discard.");
        Assert.GreaterOrEqual(match.hand, 1);
        ComboAssemblyChecks.Run(graph, deep, Setup, Extend);
        DeckCatalogChecks.Run(db, graph, deep);
        Assert.Throws<ArgumentException>(() => graph.Opening(new[] { Ki, Ki, Ki, Ki }));
        Assert.Throws<ArgumentException>(() => graph.Opening(new[] { Requiem }));
        var shortRun = graph.Discover(hand, Setup, Extend, depth: 4);
        var result = graph.Discover(hand, Setup, Extend, depth: 11, width: 40, retain: 48);
        Debug.Log($"COMBO_STATS explored={result.branches} evaluated={result.evaluated} pruned={result.pruned} budget={result.budgetReached}");
        Debug.Log("COMBO_SHORT " + Describe(db, shortRun.best));
        Debug.Log("COMBO_BEST " + Describe(db, result.best));
        int printed = 0;
        bool extended = false;
        foreach (var line in result.lines)
        {
            if (printed++ < 6) Debug.Log("COMBO_LINE " + Describe(db, line));
            if (line.draws > 0 && Controls(line.position, Requiem) && Controls(line.position, EvilLil) &&
                line.board.removals > 0)
            {
                if (!extended) Debug.Log("COMBO_EXTENDED " + Describe(db, line));
                extended = true;
            }

            var replay = graph.Opening(hand);
            foreach (var move in line.plays)
            {
                Assert.IsFalse(line.IsUnseenDraw(move.source));
                Assert.IsTrue(move.Replay(replay), "Replay " + move.cardId);
            }
            for (int i = 0; i < replay.Count; i++)
            {
                Assert.AreEqual(line.position.Zone(i), replay.Zone(i));
                Assert.AreEqual(line.position.VisibleId(0, i), replay.VisibleId(0, i));
            }
        }
        Assert.IsTrue(extended, "The engine-supported draw line should be found without a scripted route.");
        Assert.GreaterOrEqual(result.best.interruptions, 1);
        Assert.GreaterOrEqual(result.best.interruptions, shortRun.best.interruptions);
        Assert.IsTrue(graph.Discover(hand, Setup, Extend, budget: 1).budgetReached);
        var nothing = graph.Discover(Array.Empty<int>(), Setup, Extend);
        Assert.AreEqual(0, nothing.best.plays.Count);
        Assert.AreEqual(0, nothing.best.interruptions);

        // Sequential interactions must spend real copies against distinct enemy cards.
        var traps = graph.Discover(new[] { Trap, Trap }, Setup, Extend, depth: 2);
        Assert.AreEqual(2, traps.best.board.silences);
        Assert.AreNotEqual(traps.best.board.evidence[0].source, traps.best.board.evidence[1].source);
        Assert.AreNotEqual(traps.best.board.evidence[0].affected, traps.best.board.evidence[1].affected);
        var single = graph.Discover(new[] { Trap, Trap }, Setup, null, depth: 2);
        Assert.AreEqual(1, single.best.board.silences);

        var response = graph.Opening(new[] { Ash });
        Action<DuelState> starter = s => { s.Add(Lil, 1, CardZone.Deck); s.Add(Ki, 1, CardZone.Hand); };
        bool Play(DuelState s) => s.TryNormalSummon(1, s.Count - 1) && s.TryActivate(1, s.Count - 1, 0);
        var answer = graph.EvaluateBoard(response, starter, Play, null);
        Assert.AreEqual(1, answer.negations);
        int ash = answer.evidence[0].source;
        Assert.AreEqual(0, graph.EvaluateBoard(response, starter, Play, new[] { ash }).negations);
        Assert.AreEqual(CardZone.Hand, response.Zone(ash));
        Assert.AreEqual(1, response.Turn);
        var anonymous = new DuelState(db);
        anonymous.Add(4731783, 0, CardZone.Monster);
        int discard = anonymous.Add(Ash, 0, CardZone.Hand);
        var defense = graph.EvaluateBoard(anonymous, Setup, null, new[] { discard });
        Assert.AreEqual(1, defense.removals);
        Assert.AreEqual(0, defense.evidence[0].activation.costId);
        Assert.AreEqual(discard, defense.evidence[0].activation.cost);
        Assert.AreEqual(Ash, anonymous.VisibleId(0, discard));
        CheckCutoffs();
        var opening = new[] { Ki, 61976639, Trap, Ash, 23434538 };
        var multi = graph.Discover(opening, Setup, Extend, depth: 12, width: 24, budget: 4800);
        Debug.Log("COMBO_FIVE " + Describe(db, multi.best));
        Assert.GreaterOrEqual(multi.best.interruptions, 2);
        var played = graph.Opening(opening);
        foreach (var step in multi.best.plays) Assert.IsTrue(step.Replay(played));
    }

    private static void CheckCutoffs()
    {
        var db = CardsDB.LoadJson(@"{""data"":[
            {""id"":11,""copies"":1,""name"":""Post"",""type"":""Spell Card"",""abilities"":[
                {""id"":""exchange"",""from"":""Hand"",""play"":true,""dispose"":true,
                 ""steps"":[{""$type"":""Draw""},{""$type"":""Move"",""use"":""Choose"",
                    ""choice"":{""zone"":""Hand""},""to"":""Graveyard"",""reason"":""Discard""}]}]},
            {""id"":12,""copies"":1,""name"":""Spring"",""type"":""Effect Monster"",""abilities"":[
                {""id"":""drop"",""from"":""Hand"",""cost"":{""zone"":""Hand"",""self"":true},
                 ""payAs"":""Discard"",""payTo"":""Graveyard"",""steps"":[{""$type"":""Life"",""amount"":50}]},
                {""id"":""bounce"",""from"":""Graveyard"",""timing"":""Trigger"",""on"":""Discarded"",
                 ""eventSelf"":true,""mandatory"":true,
                 ""steps"":[{""$type"":""Move"",""to"":""Monster"",""reason"":""Summon""}]}]}
        ]}");
        var planner = new DeckAnalysis(db);
        var draw = planner.Discover(new[] { 11 }, null, null);
        Assert.AreEqual(1, draw.lines.Count, "No known card can pay the resolution discard");
        Assert.AreEqual(0, draw.best.plays.Count);
        var shortLine = planner.Discover(new[] { 12 }, null, null, depth: 1);
        Assert.AreEqual(1, shortLine.lines.Count, "Cannot stop before a mandatory trigger");
        var complete = planner.Discover(new[] { 12 }, null, null, depth: 2);
        Assert.IsTrue(complete.lines.Exists(x => x.plays.Count == 2 && Controls(x.position, 12)));
    }
}
