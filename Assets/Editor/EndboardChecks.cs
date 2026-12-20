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
using UnityEngine.EventSystems;
using Goal = MistEra.Duels.DuelDecks.Goal;
using Requirement = MistEra.Duels.DuelDecks.Requirement;
using Position = MistEra.Duels.DuelDecks.Position;

static class EndboardChecks
{
    const int Monster = 62962630, Spell = 44362883;

    static void CheckEditorLayout()
    {
        const string path = "Assets/Scenes/GameLoop/Duel/Board/DuelGoals.prefab";
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(path);
        Assert.IsNotNull(prefab, path);
        var root = prefab.transform;
        Assert.IsNull(root.Find("GoalSide"));
        var left = (UnityEngine.RectTransform)root.Find("GoalLeftColumn");
        var board = (UnityEngine.RectTransform)root.Find("GoalBoardColumn");
        var right = (UnityEngine.RectTransform)root.Find("GoalDeckColumn");
        Assert.LessOrEqual(left.anchorMax.x, board.anchorMin.x);
        Assert.LessOrEqual(board.anchorMax.x, right.anchorMin.x);
        var final = (UnityEngine.RectTransform)board.Find("GoalFinal");
        Assert.IsNull(root.Find("GoalRoute"));
        var hints = (UnityEngine.RectTransform)left.Find("GoalHintsPane");
        var summons = (UnityEngine.RectTransform)left.Find("GoalSummons");
        Assert.LessOrEqual(hints.anchorMax.y, summons.anchorMin.y);
        Assert.IsNotNull(left.Find("GoalModify"));
        Assert.IsTrue(hints.gameObject.activeSelf);
        Assert.IsNotNull(left.Find("GoalHintsTitle/GoalHintsTitleLabel"));
        var list = hints.Find("GoalHints");
        Assert.IsNotNull(list.GetComponent<UnityEngine.UI.VerticalLayoutGroup>());
        Assert.IsNotNull(list.Find("GoalHintsHelpLabel"));
        var hintScroll = hints.GetComponents<UnityEngine.Component>().Single(c =>
            c != null && c.GetType().FullName == "UnityEngine.UI.ScrollRect");
        Assert.AreSame(list, hintScroll.GetType().GetProperty("content").GetValue(hintScroll));
        Assert.IsTrue(final.gameObject.activeSelf);
        Assert.IsNotNull(final.GetComponent<UnityEngine.UI.RawImage>());
        foreach (string suffix in new[] { "OppBack", "OppFront", "Shared", "Front", "Back" })
        {
            var row = final.Find(final.name + suffix);
            Assert.IsNotNull(row, suffix);
            Assert.IsNotNull(row.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>(), suffix);
        }
        var folders = (UnityEngine.RectTransform)board.Find("GoalTargets");
        Assert.LessOrEqual(final.anchorMax.x, folders.anchorMin.x);
        Assert.IsNotNull(folders.GetComponent<UnityEngine.UI.VerticalLayoutGroup>());
        var deck = (UnityEngine.RectTransform)right.Find("GoalCardsPane");
        var generated = (UnityEngine.RectTransform)right.Find("GoalChildrenPane");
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

    internal static void CheckActiveGoals(DeckCatalog catalog)
    {
        CheckEditorLayout();
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var expand = typeof(Goal).GetMethod("SearchBoards", flags);
        List<Goal> Boards(params Goal[] goals) => (List<Goal>)expand.Invoke(null, new object[] { goals });
        var emz = new Goal { Name = "Link", Requirements =
        {
            new Requirement { CardId = Monster, Zone = CardZone.Monster, Column = 5 },
            new Requirement { CardId = Spell, Zone = CardZone.BackRow, Column = 1 }
        }};
        Assert.IsTrue(emz.Active && emz.Mirror);
        var orientations = Boards(emz);
        CollectionAssert.AreEquivalent(new[] { 5, 6 }, orientations.Select(b => b.Requirements[0].Column));
        Assert.AreEqual(3, orientations.Single(b => b.Requirements[0].Column == 6).Requirements[1].Column);
        Assert.AreEqual(1, emz.Requirements[1].Column);
        var legacy = DuelDecks.ReadGoals(@"{""goals"":[{""name"":""Legacy"",""requirements"":
            [{""cardId"":62962630,""zone"":""Monster"",""column"":5}]}]}").Single();
        Assert.IsTrue(legacy.Active);
        Assert.IsFalse(legacy.Mirror);
        Assert.AreEqual(1, Boards(legacy).Count);
        legacy.Alternatives.Add(legacy.CopyBoard(true));
        Assert.AreEqual(2, Boards(legacy).Count);
        legacy.Active = false;
        Assert.IsEmpty(Boards(legacy));

        // Mutually exclusive destinations in a single opening. The zero-summon
        // limit on the second goal must not prohibit the first goal's summon.
        var draft = new DuelDecks.Draft();
        Assert.IsTrue(draft.Add(catalog.AllCards.Single(c => c.id == Monster)));
        Assert.IsTrue(draft.Add(catalog.AllCards.Single(c => c.id == Spell)));
        draft.Goals.Add(new Goal { Name = "Summon", Requirements =
        {
            new Requirement { CardId = Monster, Zone = CardZone.Monster, Position = Position.Attack },
            new Requirement { CardId = Spell, Zone = CardZone.Hand }
        }});
        draft.Goals.Add(new Goal { Name = "Set", Requirements =
        {
            new Requirement { CardId = Monster, Zone = CardZone.Hand },
            new Requirement { CardId = Spell, Zone = CardZone.BackRow, Position = Position.FaceDown }
        }});
        draft.Goals.Add(legacy);
        var data = JObject.Parse(draft.Json());
        data["goals"][0]["maxSummons"] = 1;
        data["goals"][1]["maxSummons"] = 0;
        var loaded = catalog.Preview(data.ToString());
        var goals = DuelDecks.ReadGoals(loaded.Json());
        Assert.IsTrue(goals[0].Mirror);
        Assert.IsFalse(goals[2].Copy().Active);
        Assert.IsFalse(goals[2].Copy().Mirror);
        Assert.AreEqual(1, goals[2].Alternatives.Count);
        var search = typeof(EraDuelHost).GetMethod("CalculatePhasedEndboardsOpeningAsync", flags);
        int Index(object hint) => (int)Field(hint, "endboardIndex");
        List<object> Read(Task task)
        {
            task.GetAwaiter().GetResult();
            return ((IList)task.GetType().GetProperty("Result").GetValue(task)).Cast<object>().ToList();
        }
        List<object> Results(string preset = "standard", int turn = 1) =>
            Read((Task)search.Invoke(null, new object[] { catalog, loaded, new[] { Monster, Spell },
                goals, CancellationToken.None, null, null, null, true, preset, turn }));
        goals[0].Active = goals[1].Active = false;
        var unrestricted = Results();
        Assert.IsNotEmpty(unrestricted);
        foreach (var result in unrestricted)
        {
            Assert.IsNull(Field(result, "goal"));
            Assert.AreEqual(-1, Index(result));
        }
        // With only the zero-summon endboard enabled, the regular summon must survive.
        bool Attack(object hint) => (int)Field(hint, "power") > 0 && (int)Field(hint, "hand") == 1;
        Assert.IsTrue(unrestricted.Any(Attack));
        goals[1].Active = true;
        var mixed = Results();
        Assert.AreEqual(1, mixed.Count(h => Index(h) == 1));
        Assert.IsTrue(mixed.Any(h => Index(h) == -1 && Attack(h)));

        // Equivalent named boards both get a slot, multiple layouts of one board get
        // just one, and the regular duplicate disappears. Skip a disabled index.
        goals[0].Active = true;
        var twin = goals[0].Copy();
        twin.Name = "Twin";
        twin.Alternatives.Add(twin.CopyBoard());
        goals.Add(twin);
        var impossible = new Goal { Name = "Missing", Requirements =
        {
            new Requirement { CardId = Spell, Zone = CardZone.Hand, Count = 2 }
        }};
        goals.Add(impossible);
        var results = Results();
        CollectionAssert.AreEquivalent(new[] { 0, 1, 3 }, results.Select(Index).Where(i => i >= 0));
        Assert.IsFalse(results.Any(h => Index(h) == -1 && Attack(h)));
        foreach (var result in results.Where(h => Index(h) >= 0))
        {
            var goal = (Goal)Field(result, "goal");
            Assert.AreEqual(goals[Index(result)].Name, goal.Name);
            int limit = goal.Name == "Set" ? 0 : 1;
            Assert.AreEqual(limit, Field(goal, "MaxSummons"));
            Assert.AreEqual(limit, Field(result, "summons"));
        }

        goals[0].Active = twin.Active = false;
        var damage = Results("damage", 2);
        CollectionAssert.AreEquivalent(new[] { 1 }, damage.Select(Index).Where(i => i >= 0));
        Assert.IsTrue(damage.Any(h => Index(h) == -1 && (int)Field(h, "damage") > 0));
        CollectionAssert.AreEquivalent(Enumerable.Range(1, damage.Count),
            damage.Select(h => (int)Field(Field(h, "lab"), "newRank")));

        // An unreachable endboard must not block live, executable suggestions.
        var deck = catalog.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var other = catalog.FromYdk("#main\n38814750\n38814750\n38814750\n49036338\n49036338");
        var host = new EraDuelHost(deck, other, new EraDuelRoster(), "Fixture", "Fixture", false, false, 0);
        var before = Newtonsoft.Json.JsonConvert.SerializeObject(host.Save);
        var live = typeof(EraDuelHost).GetMethod("CalculatePhasedEndboardsAsync",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var suggestions = Read((Task)live.Invoke(host, new object[] {
            CancellationToken.None, new[] { impossible }, null, "disruption" }));
        Assert.IsTrue(suggestions.Any(h => ((IList)Field(h, "moves")).Count > 0));
        foreach (var hint in suggestions)
        {
            Assert.AreEqual(-1, Index(hint));
            Assert.IsNull(Field(hint, "goal"));
            Assert.AreSame(host, Field(hint, "host"));
            Assert.AreEqual(host.Save.moves.Count, Field(hint, "revision"));
        }
        Assert.AreEqual(before, Newtonsoft.Json.JsonConvert.SerializeObject(host.Save));
    }

    internal static void CheckNavigation(scr_Menu_DeckBuilder builder, DuelDecks.Draft draft)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(scr_Menu_DuelCanvas);
        void Set(string key, object value) => type.GetField(key, flags).SetValue(builder, value);
        object Call(string key, params object[] args) => type.GetMethod(key, flags).Invoke(builder, args);
        var goals = builder.goalEditorSection;
        var calc = builder.testHandSection.calculator;
        var editor = goals.gameObject;
        void CheckMode(bool editing)
        {
            Assert.AreEqual(editing, editor.activeInHierarchy);
            if (!editing) return;
            Assert.AreEqual(false, goals.presetsPane.gameObject.activeInHierarchy);
            Assert.AreEqual(false, goals.newButton.gameObject.activeInHierarchy);
            Assert.AreEqual(editing, goals.applyButton.gameObject.activeInHierarchy);
            Assert.AreEqual(editing, goals.addHintButton.gameObject.activeInHierarchy);
            Assert.IsTrue(goals.closeButton.gameObject.activeInHierarchy);
            Assert.IsFalse(goals.requirementsPane.gameObject.activeInHierarchy);
        }
        void Click(UnityEngine.GameObject target, bool right = false)
        {
            Assert.IsTrue(target.activeInHierarchy, target.name);
            var pointer = new PointerEventData(null) {
                pointerId = right ? -2 : -1, rawPointerPress = target,
                button = right ? PointerEventData.InputButton.Right : PointerEventData.InputButton.Left
            };
            Assert.IsTrue(ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler), target.name);
        }
        void PressBtn(scr_SelectableText btn, bool right = false)
        {
            Assert.IsNotEmpty(btn.GetCustomTooltip(), btn.name);
            Click(btn.gameObject, right);
        }
        scr_SelectableText RowButton(string id, int index = 0) =>
            calc.linesContent.GetComponentsInChildren<scr_SelectableText>().Where(b => b.name == id).ElementAt(index);
        void PressRow(string id)
        {
            var button = RowButton(id);
            Assert.IsNotEmpty(button.GetCustomTooltip(), id);
            Click(button.gameObject);
        }
        Assert.IsTrue(draft.Add(DuelCatalog.Current.AllCards.Single(c => c.id == Monster)));
        Set("builderPage", Enum.Parse(type.GetField("builderPage", flags).FieldType, "Hand"));
        Call("SelectBuilderPage");
        calc.gameObject.SetActive(true);
        // EditMode does not run the tooltip handler's Start. Card clicks dismiss
        // its popup even when no hover occurred.
        var handler = builder.GetComponent<scr_Canvas_tooltipHandler>();
        var popup = UnityEngine.Object.Instantiate(handler.TextPopup_Prefab_01, builder.transform, false);
        var text = popup.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        Assert.IsNotNull(text);
        typeof(scr_Canvas_tooltipHandler).GetField("m_TextPopup_TMPComponent", flags).SetValue(handler, text);
        popup.gameObject.SetActive(false);
        Set("cardPage", builder.gameObject);
        try
        {
            Call("DrawGoalSelector", calc.goalsRow, false);
            foreach (bool initial in new[] { true, false })
            {
                editor.SetActive(initial);
                goals.presetsPane.gameObject.SetActive(initial);
                PressBtn(calc.selectGoalButton);
                CheckMode(true);
                PressBtn(goals.closeButton, right: true);
                CheckMode(true);
                PressBtn(goals.closeButton);
                CheckMode(false);
                Assert.IsFalse(editor.activeSelf);
                Assert.IsEmpty(draft.Goals);
            }

            PressBtn(calc.selectGoalButton);
            PressBtn(goals.fiveButton);
            var source = goals.cardsContent.GetChild(0).gameObject;
            var column = goals.finalFront.GetChild(1).gameObject;
            Click(source);
            Click(column);
            Click(column);
            PressBtn(goals.addHintButton);
            Assert.IsTrue(goals.requirementsPane.gameObject.activeInHierarchy);
            var effect = goals.requirementsContent.GetComponentsInChildren<scr_SelectableText>().First();
            Assert.IsNotEmpty(effect.GetCustomTooltip());
            Click(effect.gameObject);
            PressBtn(goals.applyButton);
            CheckMode(true);
            var hint = goals.hintsContent.GetComponentsInChildren<scr_SelectableText>().Single();
            Assert.IsNotEmpty(hint.GetCustomTooltip());
            StringAssert.Contains("1", hint.Text.text);
            PressBtn(goals.applyButton);
            CheckMode(true);
            var saved = draft.Goals.Single();
            Assert.IsTrue(saved.Active && saved.Mirror);
            Assert.AreEqual(5, Field(saved, "MaxSummons"));
            Assert.AreEqual(Position.FaceUp, saved.Requirements.Single().Position);
            Assert.AreEqual(0, saved.Requirements.Single().Column);
            Assert.AreEqual("search", saved.Hints.Single().EffectId);
            Click(hint.gameObject, right: true);
            Assert.IsEmpty(goals.hintsContent.GetComponentsInChildren<scr_SelectableText>());
            Assert.AreEqual(1, saved.Hints.Count);
            PressBtn(goals.mirrorBoardButton);
            PressBtn(goals.switchBoardButton);
            var second = (Goal)type.GetProperty("CurrentBoard", flags).GetValue(builder);
            Assert.AreEqual(4, second.Requirements.Single().Column);
            PressBtn(goals.switchBoardButton);
            Click(column, right: true);
            var editing = (Goal)type.GetProperty("CurrentBoard", flags).GetValue(builder);
            Assert.IsEmpty(editing.Requirements);
            Assert.AreEqual(1, saved.Requirements.Count, "Edits after Save must remain separate.");
            Click(goals.targetsRow.GetChild(0).gameObject);
            PressBtn(goals.backToDeckButton);
            PressBtn(goals.closeButton);
            CheckMode(false);
            CollectionAssert.AreEqual(new[] { saved.Name }, ((List<Goal>)Call("SelectedGoals", false)).Select(g => g.Name));
            Assert.AreEqual(ButtonValidator_States.Invalid, RowButton("ResultToggle").Validator.State);
            PressRow("EndboardToggle");
            Assert.IsEmpty((List<Goal>)Call("SelectedGoals", false));
            PressRow("EndboardToggle");
            Assert.IsTrue(saved.Active);

            // Load a pre-redesign endboard with three unrelated layouts. Viewing it
            // must leave the file unchanged. Saving it must retain every layout.
            var legacy = new Goal { Name = "Folders", Mirror = false, Requirements =
            {
                new Requirement { CardId = Monster, Zone = CardZone.Hand, Count = 2 },
                new Requirement { CardId = Spell, Zone = CardZone.Hand },
                new Requirement { CardId = Monster, Zone = CardZone.Graveyard }
            }};
            legacy.Alternatives.Add(saved.CopyBoard());
            legacy.Alternatives.Add(saved.CopyBoard(true));
            draft.Goals.Insert(0, legacy);
            var before = draft.Json();
            Call("InvalidateComboRoutes");
            PressRow("EndboardEdit");
            var hand = goals.targetsRow.GetChild(0).gameObject;
            Click(hand);
            var contents = goals.cardsContent.Cast<UnityEngine.Transform>().Where(t => t.gameObject.activeInHierarchy).ToList();
            Assert.AreEqual(2, contents.Count);
            Click(contents[0].gameObject, right: true);
            var folders = (Goal)type.GetProperty("CurrentBoard", flags).GetValue(builder);
            Assert.AreEqual(1, folders.Requirements.Single(r => r.CardId == Monster && r.Zone == CardZone.Hand).Count);
            Click(hand, right: true);
            Assert.AreEqual(CardZone.Graveyard, folders.Requirements.Single().Zone);
            PressBtn(goals.closeButton);
            Assert.AreEqual(before, draft.Json());
            PressRow("EndboardEdit");
            PressBtn(goals.applyButton);
            PressBtn(goals.applyButton);
            PressBtn(goals.closeButton);
            var reloaded = DuelDecks.ReadGoals(draft.Json());
            Assert.AreEqual(3, reloaded.Count);
            Assert.AreEqual(3, reloaded.Select(g => g.Name).Distinct().Count());
            Assert.AreEqual(3, reloaded[0].Requirements.Count);
            Assert.AreEqual(0, reloaded[0].Alternatives.Single().Requirements.Single().Column);
            Assert.AreEqual(4, reloaded[2].Requirements.Single().Column);
            Assert.AreEqual("search", reloaded[2].Hints.Single().EffectId);
            Assert.AreEqual(3, ((List<Goal>)Call("SelectedGoals", false)).Count);
            PressRow("EndboardEdit");
            PressBtn(goals.deleteButton);
            Assert.AreEqual(3, draft.Goals.Count);
            PressBtn(goals.closeButton);
            PressRow("EndboardEdit");
            PressBtn(goals.deleteButton);
            Assert.AreEqual(3, draft.Goals.Count);
            PressBtn(goals.deleteButton);
            CheckMode(false);
            Assert.AreEqual(2, draft.Goals.Count);
            Assert.AreEqual(saved.Name, draft.Goals[0].Name);
            StringAssert.Contains(saved.Name, RowButton("EndboardToggle").Text.text);

            // The disabled row consumes no solver index. The set route and the
            // ordinary summon should each expose independent, reusable details.
            Assert.IsTrue(draft.Add(DuelCatalog.Current.AllCards.Single(c => c.id == Spell)));
            draft.Goals[0].Active = false;
            draft.Goals[1] = new Goal { Name = "Set", Requirements = {
                new Requirement { CardId = Monster, Zone = CardZone.Hand },
                new Requirement { CardId = Spell, Zone = CardZone.BackRow, Position = Position.FaceDown }
            }};
            draft.Goals.Add(new Goal { Name = "Missing", Requirements = {
                new Requirement { CardId = Spell, Zone = CardZone.Hand, Count = 2 }
            }});
            var search = typeof(EraDuelHost).GetMethod("CalculatePhasedEndboardsOpeningAsync",
                BindingFlags.Static | BindingFlags.NonPublic);
            var task = (Task)search.Invoke(null, new object[] { DuelCatalog.Current, draft, new[] { Monster, Spell },
                Call("SelectedGoals", false), CancellationToken.None, null, null, null, true, "standard", 1 });
            task.GetAwaiter().GetResult();
            var results = task.GetType().GetProperty("Result").GetValue(task);
            Call("DrawCalculation", results, "assumptions");
            Assert.AreEqual(ButtonValidator_States.Invalid, RowButton("ResultToggle").Validator.State);
            Assert.AreEqual(ButtonValidator_States.Invalid, RowButton("ResultToggle", 2).Validator.State);
            var fold = RowButton("ResultToggle", 1);
            Assert.AreEqual(ButtonValidator_States.Valid, fold.Validator.State);
            Assert.IsNotEmpty(fold.GetCustomTooltip());
            var row = fold.transform.parent.parent;
            var steps = row.Find("ResultSteps").gameObject;
            Assert.IsFalse(steps.activeSelf);
            Click(fold.gameObject);
            Assert.IsTrue(steps.activeInHierarchy);
            Assert.IsTrue(row.Find("ResultField").gameObject.activeInHierarchy);
            Assert.IsFalse(RowButton("ResultToggle", 3).transform.parent.parent.Find("ResultSteps").gameObject.activeSelf);
            Call("DrawCalculation", results, "assumptions");
            Assert.IsFalse(steps.activeSelf);
            Assert.IsFalse(row.Find("ResultField").gameObject.activeSelf);
        }
        finally
        {
            Call("ClearCalculator");
            Set("cardPage", null);
        }
    }

    internal static void CheckActionHintText(DeckCatalog catalog)
    {
        var abao = catalog.AllCards.Single(c => c.id == 4731783);
        var dictionary = new Dictionary_Index();
        foreach (string file in new[] { "dictionary_DuelGoals.json", "dictionary_DuelBuilder.json" })
        {
            string path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "..", "Data", "Dictionary_UI", file);
            dictionary.MergeWith(Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(System.IO.File.ReadAllText(path)).Dictionary);
        }
        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            dictionary.cachedLang = lang;
            var formatter = new DuelEffectText(dictionary);
            foreach (var card in catalog.AllCards)
                for (int i = 0; i < card.abilities.Count; i++)
                {
                    if (string.IsNullOrWhiteSpace(card.abilities[i].id)) continue;
                    string source = $"{card.id} / {card.abilities[i].id}";
                    string label = formatter.EffectLabel(card, i), tip = formatter.EffectTooltip(card, i);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(label), source);
                    StringAssert.Contains(label, tip, source);
                    StringAssert.DoesNotContain("duel_effect_", tip, source);
                }
            bool zh = lang == "zh-cn";
            StringAssert.Contains(zh ? "破坏" : "Destroy", formatter.EffectLabel(abao, 0));
            string revive = formatter.EffectTooltip(abao, 1);
            StringAssert.Contains(zh ? "效果 2" : "Effect 2", revive);
            StringAssert.Contains(zh ? "丢弃" : "Discard", revive);
            StringAssert.Contains(zh ? "光/暗" : "LIGHT/DARK", revive);
            StringAssert.Contains(zh ? "结束阶段" : "End Phase", revive);
            StringAssert.DoesNotContain(zh ? "发动对象" : "Activation target", revive);
            StringAssert.Contains(zh ? "准备阶段" : "Standby Phase", formatter.EffectTooltip(abao, 2));
        }
        var branches = new[] { "destroy", "revive", "exchange" }
            .Select(id => abao.abilities.FindIndex(a => a.id == id)).ToArray();
        Assert.IsTrue(branches.All(i => i >= 0));
        Assert.AreEqual(3, branches.Select(i => DuelNames.EffectLabel(abao, i)).Distinct().Count());
        Assert.AreEqual(3, branches.Select(i => DuelNames.EffectTooltip(abao, i)).Distinct().Count());

        // Hold the card, ability ID and index constant so numbering alone cannot pass.
        var move = new ZoneAction { use = Use.Target, to = CardZone.Graveyard, reason = MoveReason.Destroy };
        var effect = new DuelAbility {
            id = "fixture", from = CardZone.Monster,
            target = new CardQuery { zone = CardZone.Monster, side = Side.Opponent },
            steps = new List<DuelAction> { move }
        };
        var fixture = new CardsDB.CardInfo { name = "Fixture", abilities = { effect } };
        string Label() => DuelNames.EffectLabel(fixture, 0);
        string Tip() => DuelNames.EffectTooltip(fixture, 0);
        string destroy = Label(), destroyTip = Tip();
        move.to = CardZone.Banished;
        move.reason = MoveReason.Banish;
        Assert.AreNotEqual(destroy, Label());
        Assert.AreNotEqual(destroyTip, Tip());
        string enemy = Tip();
        effect.target.side = Side.Mine;
        Assert.AreNotEqual(enemy, Tip());
        string free = Tip();
        effect.payLife = 1000;
        Assert.AreNotEqual(free, Tip());
    }

    internal static void Run(DeckCatalog catalog)
    {
        CheckEditorLayout();
        CheckActionHintText(catalog);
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
