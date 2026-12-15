using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MistEra.Duels;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Goal = MistEra.Duels.DuelDecks.Goal;
using Requirement = MistEra.Duels.DuelDecks.Requirement;
using Position = MistEra.Duels.DuelDecks.Position;

static class EndboardChecks
{
    const int Monster = 62962630, Spell = 44362883;

    static void CheckEditorLayout()
    {
        var prefab = UnityEngine.Resources.Load<UnityEngine.GameObject>("Duel/DuelGoals");
        Assert.IsNotNull(prefab);
        var root = prefab.transform;
        Assert.IsNull(root.Find("GoalSide"));
        var final = (UnityEngine.RectTransform)root.Find("GoalFinal");
        var route = (UnityEngine.RectTransform)root.Find("GoalRoute");
        Assert.LessOrEqual(final.anchorMax.x, route.anchorMin.x);
        foreach (var panel in new[] { final, route })
        {
            Assert.IsTrue(panel.gameObject.activeSelf);
            Assert.IsNotNull(panel.GetComponent<UnityEngine.UI.RawImage>());
            foreach (string suffix in new[] { "OppBack", "OppFront", "Shared", "Front", "Back" })
            {
                var row = panel.Find(panel.name + suffix);
                Assert.IsNotNull(row, suffix);
                Assert.IsNotNull(row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>(), suffix);
            }
        }
        Assert.IsNotNull(root.Find("GoalTargets").GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        var deck = (UnityEngine.RectTransform)root.Find("GoalCardsPane");
        var generated = (UnityEngine.RectTransform)root.Find("GoalChildrenPane");
        Assert.GreaterOrEqual(deck.anchorMin.y, generated.anchorMax.y);
        foreach (var pane in new[] { deck, generated })
        {
            // Both the project and uGUI define UnityEngine.UI.ScrollRect.
            var scroll = pane.GetComponents<UnityEngine.Component>().Single(c =>
                c != null && c.GetType().FullName == "UnityEngine.UI.ScrollRect");
            var content = (UnityEngine.RectTransform)scroll.GetType().GetProperty("content").GetValue(scroll);
            Assert.AreSame(pane, content.parent);
            Assert.IsNotNull(content.GetComponent<UnityEngine.UI.GridLayoutGroup>());
        }
    }

    internal static void Run(DeckCatalog catalog)
    {
        CheckEditorLayout();
        var draft = new DuelDecks.Draft();
        Assert.IsTrue(draft.Add(catalog.AllCards.Single(c => c.id == Monster)));
        Assert.IsTrue(draft.Add(catalog.AllCards.Single(c => c.id == Spell)));
        Assert.IsNull(JObject.Parse(draft.Json())["goals"]);
        Assert.IsEmpty(DuelDecks.ReadGoals(draft.Json()));
        var target = new Goal { Name = "Exact", Requirements =
        {
            new Requirement { CardId = Monster, Zone = CardZone.Monster, Column = 3, Position = Position.Attack },
            new Requirement { CardId = Spell, Zone = CardZone.BackRow, Column = 4, Position = Position.FaceDown }
        }};
        var held = new Goal { Name = "Keep", Requirements =
        {
            new Requirement { CardId = Spell, Zone = CardZone.Hand },
            new Requirement { CardId = Monster, Zone = CardZone.Deck }
        }};
        draft.Goals.Add(target);
        draft.Goals.Add(held);
        string json = draft.Json();
        Assert.AreEqual(json, catalog.Preview(json).Json());
        var db = catalog.FromJson(json);
        Assert.AreEqual(json, new DuelDecks.Draft(db, json).Json());
        var loaded = DuelDecks.ReadGoals(json);
        var copy = loaded[0].Copy();
        copy.Requirements[0].Column = 2;
        Assert.AreEqual(3, loaded[0].Requirements[0].Column);
        Assert.AreEqual(2, copy.Requirements[0].Column);
        CheckZones(db);
        CheckMaterials();
        CheckBothFields(catalog);

        var opening = new[] { Monster, Spell };
        var capped = JObject.Parse(json);
        capped["goals"][0]["maxSummons"] = 0;
        var zero = DuelDecks.ReadGoals(capped.ToString())[0];
        Assert.IsEmpty(Search(catalog, draft, opening, zero));
        capped["goals"][0]["maxSummons"] = 1;
        var one = DuelDecks.ReadGoals(capped.ToString())[0];
        one.Alternatives.Add(one.CopyBoard(true));
        var variants = Search(catalog, draft, opening, one);
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, variants.Cast<object>()
            .Select(h => (int)Field(h, "layout")).Distinct().ToArray());
        foreach (var hint in variants)
        {
            Assert.AreEqual(1, Field(hint, "summons"));
            Assert.AreEqual(2, Field(hint, "actions"), "Setting a spell is an action but not a summon.");
            Assert.AreEqual(2, ((IList)Field(hint, "field")).Count);
        }
        capped["goals"][0]["maxSummons"] = -1;
        Assert.Throws<Newtonsoft.Json.JsonSerializationException>(() => DuelDecks.ReadGoals(capped.ToString()));
        var options = target.Copy();
        options.Requirements[0].Column = 6;
        options.Alternatives.Add(target.CopyBoard(true));
        var alternative = Search(catalog, draft, opening, options);
        Assert.IsNotEmpty(alternative);
        foreach (var hint in alternative)
        {
            Assert.AreEqual(2, Field(hint, "layout"));
            var selected = (Goal)Field(hint, "goal");
            Assert.IsEmpty(selected.Alternatives);
            Assert.AreEqual(1, selected.Requirements[0].Column);
            Assert.AreEqual(0, selected.Requirements[1].Column);
        }
        var hints = Search(catalog, draft, opening, target);
        Assert.That(hints.Count, Is.InRange(1, 3));
        foreach (var hint in hints)
        {
            var moves = (List<EraDuelSave.Move>)Field(hint, "moves");
            Assert.AreEqual(2, moves.Count);
            Assert.AreEqual(moves.Count, ((IList)Field(hint, "beforeMoves")).Count);
            CollectionAssert.AreEqual(new[] { 3 }, moves.Single(m => m.kind == EraDuelSave.Kind.Normal).columns);
            CollectionAssert.AreEqual(new[] { 4 }, moves.Single(m => m.kind == EraDuelSave.Kind.Set).columns);
        }
        Assert.IsEmpty(Search(catalog, draft, new[] { Spell }, target));
        var satisfied = Search(catalog, draft, new[] { Spell }, held);
        Assert.AreEqual(1, satisfied.Count);
        Assert.IsEmpty((IList)Field(satisfied[0], "moves"));
        var mixed = new Goal { Requirements = { new Requirement { CardId = Monster, Zone = CardZone.Hand } } };
        mixed.Alternatives.Add(target.CopyBoard());
        var legacy = Search(catalog, draft, opening, mixed);
        CollectionAssert.AreEquivalent(new[] { 1, 2 }, legacy.Cast<object>()
            .Select(h => (int)Field(h, "layout")).Distinct().ToArray());
        Assert.IsNotEmpty(Search(catalog, draft, opening, null));
        Assert.Catch<OperationCanceledException>(() =>
            Search(catalog, draft, opening, target, new CancellationToken(true)));
    }

    // Same deck and hand as Tools/DuelBridge/Presets/opening.json. The isolated
    // Editor receives packaged deck presets but does not include the HTML tools.
    internal static void CheckDuelLabOpening(DeckCatalog catalog)
    {
        const int ki = 36326160, chamber = 80801743, bao = 4731783;
        var json = System.IO.File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EvilTwin.json"));
        var draft = catalog.Preview(json);
        var hints = Search(catalog, draft, new[] { ki }, null);
        Assert.IsNotEmpty(hints);
        var outcomes = new HashSet<string>();
        int bestDisruptions = -1;
        var chamberSet = new Goal { Requirements =
        {
            new Requirement { CardId = chamber, Zone = CardZone.BackRow, Position = Position.FaceDown }
        }};
        bool complete = false;
        foreach (var hint in hints)
        {
            var moves = (List<EraDuelSave.Move>)Field(hint, "moves");
            var before = (List<DuelState>)Field(hint, "beforeMoves");
            Assert.IsNotEmpty(moves);
            Assert.AreEqual(before.Count, moves.Count);
            Assert.AreEqual(EraDuelSave.Kind.Normal, moves[0].kind);
            var state = before[0].Fork();
            var slots = Enumerable.Range(0, state.Count).ToArray();
            CollectionAssert.AreEqual(new[] { ki }, slots.Where(i => state.Zone(i) == CardZone.Hand)
                .Select(i => state.VisibleId(0, i)));
            // Track unselected deck-to-hand arrivals independently of the hint.
            // The draw can be the last command, with no further before-state.
            var draws = new HashSet<int>();
            for (int index = 0; index < moves.Count; index++)
            {
                var move = moves[index];
                Replay(state, move);
                draws.RemoveWhere(i => state.Zone(i) != CardZone.Hand);
                foreach (int i in slots)
                    if (before[index].Zone(i) == CardZone.Deck && state.Zone(i) == CardZone.Hand &&
                        !(move.kind == EraDuelSave.Kind.Accept && move.slot == i))
                        draws.Add(i);
            }
            Assert.AreEqual(0, state.ChainCount);
            Assert.IsFalse(state.PendingChoice);
            Assert.AreEqual(state.SummonCount(0), Field(hint, "summons"));
            Assert.AreEqual(slots.Count(i => state.Zone(i) == CardZone.Hand), Field(hint, "hand"));
            bool returns = slots.Any(i => state.Zone(i) == CardZone.Banished && state.VisibleId(0, i) == bao);
            bool matches = returns && draws.Count > 0 && chamberSet.Matches(state, 0) && LongComboChecks.Matches(state);
            state.BeginPhase(Phase.End);
            var field = slots.Where(i => state.Zone(i) == CardZone.Monster || state.Zone(i) == CardZone.BackRow)
                .Select(i => state.VisibleId(0, i)).OrderBy(id => id).ToArray();
            CollectionAssert.AreEquivalent(field, ((IEnumerable<CardsDB.CardInfo>)Field(hint, "field")).Select(c => c.id));
            string outcome = string.Join(",", field);
            outcomes.Add(outcome);
            UnityEngine.Debug.Log($"DUEL_LAB opening field={outcome} actions={Field(hint, "actions")} " +
                $"summons={Field(hint, "summons")} disruptions={Field(hint, "disruptions")} complete={matches}");
            if (matches)
            {
                complete = true;
                bestDisruptions = Math.Max(bestDisruptions, (int)Field(hint, "disruptions"));
            }
        }
        Assert.GreaterOrEqual(outcomes.Count, 2, "One starter must be able to produce different endboards.");
        Assert.IsTrue(complete, "Missing the verified Ki-sikil line with Sunny, equipped Desirae, " +
            "A Bao's return, set Chamber and a retained unknown draw.");
        Assert.GreaterOrEqual(bestDisruptions, 2, "The complete board should demonstrate two compatible disruptions.");
    }

    // Use the journal executor rather than the planner to verify each command.
    static void Replay(DuelState state, EraDuelSave.Move move)
    {
        var columns = move.columns ?? (move.column.HasValue ? new[] { move.column.Value } : null);
        object placement = null;
        if (columns != null)
        {
            var type = typeof(DuelState).GetNestedType("BoardPlacement", BindingFlags.NonPublic);
            placement = Activator.CreateInstance(type, true);
            type.GetField("requested", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(placement, columns);
        }
        typeof(EraDuelHost).GetMethod("Play", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { state, move, 0, placement });
        if (placement != null) Assert.AreEqual(columns.Length, ((IList)Field(placement, "steps")).Count);
    }

    static void CheckBothFields(DeckCatalog catalog)
    {
        const int meteor = 27204311, token = 27204312;
        var viewer = catalog.FromYdk("#main\n27204311\n27204311\n62962630\n62962630\n62962630");
        var other = catalog.FromYdk("#main\n44362883\n44362883\n62962630\n62962630\n62962630");
        var host = new EraDuelHost(viewer, other, new EraDuelRoster(), "Fixture", "Fixture", true, false, 1);
        var copies = typeof(EraDuelHost).GetMethod("ViewerDeckCopies", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.AreEqual(2, copies.Invoke(host, new object[] { meteor }));
        Assert.AreEqual(0, copies.Invoke(host, new object[] { token }));
        Assert.AreEqual(0, copies.Invoke(host, new object[] { Spell }), "Do not use the opposing deck.");
        Assert.AreEqual(0, copies.Invoke(host, new object[] { int.MaxValue }), "Missing definition.");
        var db = catalog.FromYdk("#main\n27204311\n62962630");
        var game = new DuelState(db);
        int source = game.Add(meteor, 0, CardZone.Hand);
        for (int i = 0; i < 5; i++) game.Add(Monster, 1, CardZone.Monster);
        ((int[])Field(game, "summoned"))[1] = 5;
        Assert.IsTrue(game.TryActivate(0, source, 0));
        var goal = new Goal { Name = "Token", Requirements =
        {
            new Requirement { CardId = meteor, Zone = CardZone.Monster, Column = 4 },
            new Requirement { CardId = token, Zone = CardZone.Monster, Column = -1, Opponent = true }
        }};
        goal.Placements.Add(new Requirement { CardId = token, Zone = CardZone.Monster, Column = 3, Opponent = true });
        goal.Alternatives.Add(goal.CopyBoard(true));
        var mirrored = goal.Alternatives[0];
        Assert.AreEqual(0, mirrored.Requirements[0].Column);
        Assert.AreEqual(-1, mirrored.Requirements[1].Column);
        Assert.AreEqual(1, mirrored.Placements[0].Column);
        Assert.IsTrue(mirrored.Placements[0].Opponent);
        var extra = new Goal { Requirements =
        {
            new Requirement { CardId = Monster, Zone = CardZone.Monster, Column = 5 },
            new Requirement { CardId = Spell, Zone = CardZone.BackRow, Column = 5, Opponent = true }
        }}.CopyBoard(true);
        Assert.AreEqual(6, extra.Requirements[0].Column);
        Assert.AreEqual(5, extra.Requirements[1].Column);
        var draft = new DuelDecks.Draft(db);
        draft.Goals.Add(goal);
        var copy = DuelDecks.ReadGoals(draft.Json()).Single();
        Assert.AreEqual(1, copy.Alternatives.Single().Placements.Single().Column);
        Assert.IsTrue(copy.Alternatives[0].Requirements[1].Opponent);
        Assert.AreEqual(draft.Json(), catalog.Preview(draft.Json()).Json());

        var method = typeof(EraDuelHost).GetMethod("TryPlanPlacement", BindingFlags.Static | BindingFlags.NonPublic);
        DuelState Plan(DuelState before, EraDuelSave.Move move, Goal board, int[] preferred = null)
        {
            object[] args = { before, 0, board, move, null, preferred };
            bool ok = (bool)method.Invoke(null, args);
            return ok ? (DuelState)args[4] : null;
        }
        int generated = game.Count;
        var resolve = new EraDuelSave.Move(EraDuelSave.Kind.Resolve);
        var after = Plan(game, resolve, copy.CopyBoard());
        Assert.NotNull(after);
        Assert.AreEqual(4, after.MonsterPosition(source));
        Assert.AreEqual(1, after.Controller(generated));
        Assert.AreEqual(3, after.MonsterPosition(generated));
        Assert.IsTrue(copy.Matches(after, 0));
        var limited = JObject.Parse(draft.Json());
        limited["goals"][0]["maxSummons"] = 5;
        var five = DuelDecks.ReadGoals(limited.ToString()).Single().Copy();
        Assert.AreEqual(5, (int)JObject.Parse(catalog.Preview(limited.ToString()).Json())["goals"][0]["maxSummons"]);
        var countTest = after.Fork();
        ((int[])Field(countTest, "summoned"))[0] = 5;
        Assert.IsTrue(five.Matches(countTest, 0), "Fifth summon allowed.");
        ((int[])Field(countTest, "summoned"))[0]++;
        Assert.IsFalse(five.Matches(countTest, 0));
        Assert.IsFalse(five.Alternatives[0].CopyBoard(true).Matches(countTest, 0));
        Assert.IsFalse(copy.Matches(after, 1));
        var split = copy.Copy();
        split.Requirements[1].Column = 2;
        split.Alternatives[0].Requirements[1].Column = 3;
        Assert.IsFalse(split.Matches(after, 0), "Never mix requirements across configurations.");
        Assert.IsFalse(split.Matches(Plan(game, resolve, split.Alternatives[0].CopyBoard()), 0),
            "A placement rule cannot satisfy a conflicting final target.");
        var reflected = Plan(game, resolve, mirrored);
        Assert.AreEqual(0, reflected.MonsterPosition(source));
        Assert.AreEqual(1, reflected.MonsterPosition(generated));
        Assert.IsTrue(copy.Matches(reflected, 0));
        var sameField = typeof(EraDuelHost).GetNestedType("ComboProjection", BindingFlags.NonPublic)
            .GetMethod("SameField", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.AreEqual(false, sameField.Invoke(null, new object[] { after, reflected }));
        Assert.AreEqual(true, sameField.Invoke(null, new object[] { after, after.Fork() }));
        Assert.AreEqual(generated, game.Count, "Only the projection may create tokens.");

        var blocked = new DuelState(db);
        blocked.Add(Monster, 0, CardZone.Monster);
        int hand = blocked.Add(Monster, 0, CardZone.Hand);
        var normal = new EraDuelSave.Move(EraDuelSave.Kind.Normal, hand);
        var free = new Goal();
        var rebound = Plan(blocked, normal, free, new[] { 0 });
        Assert.NotNull(rebound);
        Assert.AreNotEqual(0, rebound.MonsterPosition(hand));
        free.Placements.Add(new Requirement { CardId = Monster, Zone = CardZone.Monster, Column = 0 });
        Assert.IsNull(Plan(blocked, normal, free, new[] { 0 }));
        free.Placements[0].Opponent = true;
        Assert.NotNull(Plan(blocked, normal, free, new[] { 0 }), "Opponent rules do not bind our summons.");
    }

    static void CheckZones(CardsDB db)
    {
        var state = new DuelState(db);
        int first = state.Add(Monster, 0, CardZone.Monster);
        state.Add(Monster, 1, CardZone.Monster);
        var goal = new Goal { Requirements =
        {
            new Requirement { CardId = Monster, Zone = CardZone.Monster },
            new Requirement { CardId = Monster, Zone = CardZone.Monster, Column = state.MonsterPosition(first) }
        }};
        Assert.IsFalse(goal.Matches(state, 0));
        state.Add(Monster, 0, CardZone.Monster);
        Assert.IsTrue(goal.Matches(state, 0), "Move the unrestricted match off the required column");
        Assert.IsFalse(goal.Matches(state, 1));
        state.Add(Spell, 0, CardZone.Graveyard);
        goal.Requirements.Add(new Requirement { CardId = Spell, Zone = CardZone.Graveyard, Count = 2 });
        Assert.IsFalse(goal.Matches(state, 0));
        state.Add(Spell, 0, CardZone.Graveyard);
        state.Add(Spell, 0, CardZone.Banished, false);
        var banished = new Requirement { CardId = Spell, Zone = CardZone.Banished, Position = Position.FaceUp };
        goal.Requirements.Add(banished);
        Assert.IsFalse(goal.Matches(state, 0));
        banished.Position = Position.FaceDown;
        Assert.IsTrue(goal.Matches(state, 0));
        goal.Requirements[0].Position = Position.Defense;
        Assert.IsFalse(goal.Matches(state, 0));
    }

    static void CheckMaterials()
    {
        var state = new DuelState(CardsDB.LoadJson(@"{""data"":[
            {""id"":1,""name"":""A"",""type"":""Normal Monster"",""level"":4},
            {""id"":2,""name"":""X"",""type"":""XYZ Monster"",""level"":4,""recipe"":{""kind"":""Xyz""}}
        ]}"));
        int a = state.Add(1, 0, CardZone.Monster);
        int b = state.Add(1, 0, CardZone.Monster);
        int x = state.Add(2, 0, CardZone.ExtraDeck);
        var goal = new Goal { Requirements = { new Requirement { CardId = 2, Zone = CardZone.ExtraDeck } } };
        Assert.IsTrue(goal.Matches(state, 0));
        Assert.IsTrue(state.TrySummon(0, x, new[] { a, b }, defense: true));
        Assert.IsFalse(goal.Matches(state, 0));
        goal.Requirements.Clear();
        goal.Requirements.Add(new Requirement { CardId = 2, Zone = CardZone.Monster, Position = Position.Defense });
        goal.Requirements.Add(new Requirement { CardId = 1, Zone = CardZone.Attached, HostId = 2, Count = 2 });
        Assert.IsTrue(goal.Matches(state, 0));
        goal.Requirements[1].HostId = 1;
        Assert.IsFalse(goal.Matches(state, 0));
    }

    static object Field(object instance, string name) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);

    static IList Search(DeckCatalog catalog, DuelDecks.Draft draft, int[] hand, Goal goal,
        CancellationToken token = default)
    {
        var method = typeof(EraDuelHost).GetMethod("CalculateOpeningAsync", BindingFlags.Static | BindingFlags.NonPublic);
        var task = (Task)method.Invoke(null, new object[] { catalog, draft, hand, goal, token });
        task.GetAwaiter().GetResult();
        return (IList)task.GetType().GetProperty("Result").GetValue(task);
    }
}
