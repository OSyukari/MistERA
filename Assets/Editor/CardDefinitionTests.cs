using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;

public class CardDefinitionTests
{
    private static bool IsAutomationWorker =>
        Application.isBatchMode && Application.companyName == "MistEraAutomation" &&
        Application.productName is "Worker01" or "Worker02" or "Worker03" &&
        string.Equals(Path.GetFullPath(Application.dataPath),
            $@"E:\UnityProjects\MistEra_workspace\{Application.productName}\Project\Assets",
            System.StringComparison.OrdinalIgnoreCase);

    // Pure catalog and rules checks. No deck library, saved presets or planner cache.
    [Test]
    public void OcgTextAndEffects()
    {
        var catalog = DeckCatalog.Load(Path.Combine(Application.dataPath, "..", "Data", "Cards"));
        DuelDeckChecks.CheckAlternatePrintResolution(catalog);
        var db = catalog.FromJson(@"{""main"":[],""extra"":[]}");
        DuelNameChecks.Run();
        DogmaSupportChecks.Run(db);
        DuelTriChecks.Run(db);
        ToonProtectionChecks.Run(db);
        ToonCombatChecks.Run(db);
        CheckToonEffects(db);
        LabrynthChecks.Run(db);
        BlueArchiveChecks.Run(db);
        OcgPackageChecks.Run(db);
        NecroquipChecks.Run(db);
        MachinaChecks.Run(db);
    }

    [Test]
    public void MachinaCards()
    {
        MachinaChecks.Run(DeckCatalog.Load(Path.Combine(Application.dataPath, "..", "Data", "Cards"))
            .FromJson(@"{""main"":[],""extra"":[]}"));
    }

    private static void CheckToonEffects(CardsDB db)
    {
        var duel = new DuelState(db);
        int world = duel.Add(15259703, 0, CardZone.BackRow);
        int dragon = duel.Add(53183600, 0, CardZone.Hand);
        int a = duel.Add(64116319, 0, CardZone.Monster);
        int b = duel.Add(65458948, 0, CardZone.Monster);
        Assert.IsFalse(duel.TryActivate(0, dragon, 0, a));
        Assert.IsFalse(duel.TryActivate(0, dragon, 0, costs: new[] { a, a }));
        Assert.IsTrue(duel.TryActivate(0, dragon, 0, costs: new[] { a, b }));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(b));
        Assert.AreEqual(CardZone.Monster, duel.Zone(dragon));

        duel = new DuelState(db);
        int soldier = duel.Add(28711704, 0, CardZone.Hand);
        a = duel.Add(64116319, 0, CardZone.Hand);
        b = duel.Add(65458948, 0, CardZone.Monster);
        Assert.IsFalse(duel.TryActivate(0, soldier, 0, soldier));
        Assert.IsFalse(duel.TryActivate(0, soldier, 0, a));
        var offers = new List<Activation>();
        duel.CollectActivations(0, offers);
        Assert.IsTrue(duel.TryActivate(0, offers.Single(o => o.source == soldier)));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(a));
        Assert.AreEqual(CardZone.Graveyard, duel.Zone(b));

        duel = new DuelState(db);
        duel.Add(15259703, 0, CardZone.BackRow);
        int page = duel.Add(27699122, 0, CardZone.Hand);
        a = duel.Add(65458948, 0, CardZone.Deck);
        b = duel.Add(64116319, 0, CardZone.Deck);
        int duplicate = duel.Add(64116319, 0, CardZone.Deck);
        Assert.IsFalse(duel.TryActivate(0, page, 0));
        int third = duel.Add(28711704, 0, CardZone.Deck);
        Assert.IsTrue(duel.TryActivate(0, page, 0));
        Assert.IsFalse(duel.ResolveTop(a));
        Assert.IsFalse(duel.ResolveTop(b));
        Assert.Zero(duel.ChoiceId(0, duplicate));
        Assert.IsTrue(duel.ResolveTop(third));
        Assert.AreEqual(1, new[] { a, b, third }.Count(s => duel.Zone(s) == CardZone.Monster));
        Assert.AreEqual(CardZone.Deck, duel.Zone(duplicate));

        duel = new DuelState(db);
        int kingdom = duel.Add(43175858, 0, CardZone.Hand);
        a = duel.Add(65458948, 0, CardZone.Deck);
        b = duel.Add(64116319, 0, CardZone.Deck);
        Assert.IsFalse(duel.TryActivate(0, kingdom, 0));
        third = duel.Add(28711704, 0, CardZone.Deck);
        page = duel.Add(27699122, 0, CardZone.Hand);
        Assert.IsTrue(duel.TryActivate(0, kingdom, 0));
        Assert.IsFalse(duel.TryActivate(0, page, 0), "Kingdom's name is unchanged until resolution");
        Assert.IsTrue(duel.ResolveTop());
        foreach (int slot in new[] { a, b, third })
        {
            Assert.AreEqual(CardZone.Banished, duel.Zone(slot));
            Assert.Zero(duel.VisibleId(1, slot));
        }

        duel = new DuelState(db);
        int trap = duel.Add(5832914, 1, CardZone.BackRow, false);
        duel.Add(64116319, 1, CardZone.Monster);
        int old = duel.Add(64116319, 0, CardZone.Monster);
        int fresh = duel.Add(79875176, 0, CardZone.Hand);
        Assert.IsTrue(duel.TryNormalSummon(0, fresh));
        Assert.IsFalse(duel.TryActivate(1, trap, 0, target: old));
        Assert.IsTrue(duel.TryActivate(1, trap, 0) && duel.ResolveTop());
        Assert.AreEqual(CardZone.Deck, duel.Zone(fresh));
        Assert.AreEqual(CardZone.Monster, duel.Zone(old));

        duel = new DuelState(db);
        duel.Add(15259703, 0, CardZone.BackRow);
        duel.Add(65458948, 0, CardZone.Monster);
        int terror = duel.Add(53094821, 0, CardZone.BackRow, false);
        int justSet = duel.Add(53094821, 0, CardZone.Hand);
        Assert.IsTrue(duel.TrySet(0, justSet));
        int search = duel.Add(89997728, 0, CardZone.Hand);
        duel.Add(64116319, 0, CardZone.Deck);
        Assert.IsTrue(duel.TryActivate(0, search, 0));
        Assert.IsFalse(duel.TryActivate(0, justSet, 0));
        Assert.IsTrue(duel.TryActivate(0, terror, 0) && duel.ResolveTop());
        Assert.IsTrue(duel.TopActivationNegated);

        duel = new DuelState(db);
        duel.Add(15259703, 0, CardZone.BackRow);
        int lady = duel.Add(64116319, 0, CardZone.Hand);
        int back = duel.Add(15259703, 1, CardZone.BackRow);
        Assert.IsTrue(duel.TryActivate(0, lady, 0) && duel.ResolveTop());
        Assert.AreEqual(CardZone.BackRow, duel.Zone(back));

        duel = new DuelState(db);
        duel.Add(15259703, 0, CardZone.BackRow);
        duel.Add(64116319, 1, CardZone.Monster);
        int cyber = duel.Add(83629030, 0, CardZone.Hand);
        Assert.IsTrue(duel.TryActivate(0, cyber, 0));
        Assert.AreEqual(CardZone.Monster, duel.Zone(cyber));

        duel = new DuelState(db);
        int magician = duel.Add(21296502, 0, CardZone.Monster);
        a = duel.Add(64116319, 0, CardZone.Hand);
        b = duel.Add(65458948, 0, CardZone.Hand);
        third = duel.Add(28711704, 0, CardZone.Deck);
        duel.Add(15259703, 0, CardZone.Deck);
        Assert.IsTrue(duel.TryActivate(0, magician, 0, a) && duel.ResolveTop(third));
        Assert.IsFalse(duel.TryActivate(0, magician, 1, b), "Both modes share one use");

        duel = new DuelState(db);
        int bookmark = duel.Add(91500017, 0, CardZone.Hand);
        duel.Add(89997728, 0, CardZone.Deck);
        Assert.IsFalse(duel.TryActivate(0, bookmark, 0));
        int comic = duel.Add(33453260, 0, CardZone.Deck);
        Assert.IsTrue(duel.TryActivate(0, bookmark, 0) && duel.ResolveTop(comic));
        Assert.AreEqual(CardZone.Hand, duel.Zone(comic));
    }

    private sealed class DeckCompositionInput : BaseInput
    {
        public override string compositionString => "ju";
    }

    private static scr_Menu_DeckBuilder CreateCopyScreen(Transform parent)
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scenes/GameLoop/Duel/Canvas_DeckBuilder.prefab");
        var builder = Object.Instantiate(prefab, parent, false).GetComponent<scr_Menu_DeckBuilder>();
        builder.gameObject.SetActive(false);
        builder.PrepareInitialVisibility();
        builder.gameObject.SetActive(true);
        var copyName = builder.infoSection.copyNameInput;
        Assert.AreEqual("NameMenu", copyName.transform.parent.name);
        Assert.AreSame(copyName, copyName.GetComponent<scr_inputFieldLink>().self_inputfield);
        Assert.Zero(copyName.onValueChanged.GetPersistentEventCount());
        Assert.AreEqual("", copyName.text);
        Assert.IsFalse(builder.infoSection.namePaneRoot.gameObject.activeSelf);
        return builder;
    }

    [Test]
    public void CardFaceAndArtwork() => RunDeckScreen((builder, draft) =>
    {
        Assert.IsTrue(LocalizeDictionary.HasKey("deck_builder_gender_Female"));
        EraSaveChecks.CheckArtwork();
        DuelDeckChecks.CheckAceCopies(DuelCatalog.Current);
        var card = DuelCatalog.Current.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe == null);
        for (int i = 0; i < 3; i++)
        {
            Assert.IsTrue(draft.Add(card));
            draft.SetArt(card.id, i, false, "ocg:" + (i + 1));
            Assert.IsTrue(draft.ToggleSignature(card.id, 2 - i, i, false));
        }
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(scr_Menu_DuelCanvas);
        var page = type.GetField("builderPage", flags);
        page.SetValue(builder, System.Enum.Parse(page.FieldType, "Deck"));
        type.GetField("cardPage", flags).SetValue(builder, builder.gameObject);
        type.GetField("showingDeckInfo", flags).SetValue(builder, true);
        type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);
        type.GetMethod("DrawBuilderInfo", flags).Invoke(builder, null);
        var tiles = (System.Collections.IDictionary)type.GetField("boardTiles", flags).GetValue(builder);
        var side = builder.sidebarSection;
        var slots = new[] { side.signatureLeft, side.signatureMiddle, side.signatureRight };
        for (int i = 0; i < slots.Length; i++)
        {
            var tile = tiles[slots[i].gameObject];
            Assert.AreEqual("ocg:" + (3 - i), tile.GetType().GetField("art", flags).GetValue(tile));
        }
        draft.SetArt(card.id, 1, false, "ocg:4");
        type.GetMethod("RefreshArtTiles", flags).Invoke(builder, new object[] { card.id });
        var middle = tiles[side.signatureMiddle.gameObject];
        Assert.AreEqual("ocg:4", middle.GetType().GetField("art", flags).GetValue(middle));
    });

    [Test]
    public void DeckEditorCopyLimitsAndControls()
    {
        new DuelCanvasPrefabChecks().DuelPrefabsHaveCleanScriptsWiredFieldsAndUniqueOptionIds();
        EraSaveChecks.CheckBuilderPages();
        DeckLearningChecks.Run();
        CalculatorFoldTests.RouteDetailsFoldTogetherAndResetOnReuse();
        DuelDeckChecks.Run();
        EraSaveChecks.CheckArtwork();
    }

    [Test]
    public void DeckCopyOverlay()
    {
        EraSaveChecks.CheckCardImageSpritePortrait();
        var prefabChecks = new DuelCanvasPrefabChecks();
        prefabChecks.CatalogCardDragParentsGhostToRootCanvasOutsideNestedCanvasAndMask();
        prefabChecks.UILozengeDrawsFourCornerDiamondMeshAndUsesGraphicColor();
        prefabChecks.DuelCardViewShowsPendulumScalesOnlyInLargeModeForPendulumCards();
        prefabChecks.DuelCardViewLargeVariantInsetsApertureBelowHeaderAndWiresSidebars();
        prefabChecks.DuelCardViewAndDetailsReflectLiveOcgCardState();
        RunDeckScreen();
        DeckBuilderTextSearchAndClearQuery();
    }

    [Test]
    public void DeckFieldShortcuts() => RunDeckScreen(CheckFieldShortcuts);

    private static void CheckFieldShortcuts(scr_Menu_DeckBuilder builder, DuelDecks.Draft draft)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(scr_Menu_DuelCanvas);
        var page = type.GetField("builderPage", flags);
        page.SetValue(builder, System.Enum.Parse(page.FieldType, "Deck"));
        type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);
        type.GetMethod("DrawBuilderCatalog", flags).Invoke(builder, null);
        var f = builder.filtersSection;
        Assert.IsTrue(f.TryGetSection("Series", out var series));
        var buttons = new[] { f.eraButton, f.originalButton, f.gameOriginalButton };
        var keys = new[] { "E.R.A", "MistEraOriginal", "ゲームオリジナル" };
        var fields = DuelCatalog.Current.Fields;
        var catalog = type.GetField("cachedCatalog", flags);
        IEnumerable<int> VisibleIds() => ((List<CardsDB.CardInfo>)catalog.GetValue(builder)).Select(c => c.id);
        var unfiltered = VisibleIds().ToArray();
        Assert.IsNotEmpty(unfiltered);
        void Click(scr_SelectableText button)
        {
            Assert.IsTrue(button.gameObject.activeInHierarchy, button.name);
            Assert.AreEqual(ButtonValidator_States.Valid, button.Validator.State, button.name);
            ExecuteEvents.Execute(button.gameObject,
                new PointerEventData(null) { button = PointerEventData.InputButton.Left },
                ExecuteEvents.pointerClickHandler);
        }
        string Caption(string text) => System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");
        void Check(int selected)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                Assert.IsTrue(buttons[i].gameObject.activeInHierarchy);
                Assert.AreEqual("[" + fields.Label(keys[i]) + "]", Caption(buttons[i].Text.text));
                Assert.AreEqual(i == selected, buttons[i].IsToggled, keys[i]);
            }
            if (selected < 0)
            {
                CollectionAssert.AreEquivalent(unfiltered, VisibleIds());
                return;
            }
            Assert.AreEqual(fields.Label(keys[selected]), f.seriesSelectedLabel.replaceText);
            string key = keys[selected];
            var expected = unfiltered.Where(id => fields.Members(id).Contains(key) ||
                fields.References(id).Contains(key) || fields.Exclusions(id).Contains(key));
            CollectionAssert.AreEquivalent(expected, VisibleIds());
        }
        foreach (bool active in new[] { false, true })
        {
            foreach (var button in buttons) button.gameObject.SetActive(active);
            Click(builder.editorSection.filtersButton);
            Check(-1);
            var input = f.seriesSearchInput.self_inputfield;
            input.text = "no-such-field-987654321";
            Assert.IsTrue(f.seriesEmptyLabel.gameObject.activeInHierarchy);
            for (int i = 0; i < buttons.Length; i++)
            {
                Click(buttons[i]);
                Check(i);
            }
            Click(f.closeFiltersButton);
            Click(builder.editorSection.filtersButton);
            Check(2);
            Assert.IsTrue(f.TryGetSection("Rank", out var rank));
            string rankTitle = rank.titleLabel.replaceText;
            scr_SelectableText RankOption() => rank.optionsContainer.GetComponentsInChildren<scr_SelectableText>()
                .Single(b => Caption(b.Text.text) == "[2]");
            Click(RankOption());
            Assert.AreNotEqual(rankTitle, rank.titleLabel.replaceText);
            Click(RankOption());
            Assert.AreEqual(rankTitle, rank.titleLabel.replaceText);
            Check(2);
            Click(buttons[2]);
            Check(-1);
            input.text = "E.R.A";
            var row = series.optionsContainer.GetComponentsInChildren<scr_SelectableText>()
                .Single(b => b.Text.text == buttons[0].Text.text);
            Click(row);
            Check(0);
            Assert.IsTrue(row.IsToggled);
            Click(series.resetButton);
            Check(-1);
            Assert.AreEqual("", input.text);
            Click(f.closeFiltersButton);
        }
    }

    [Test]
    public void RightClickNavigation() => RunDeckScreen(CheckRightClickNavigation);

    [Test]
    public void EndboardEditor()
    {
        EndboardChecks.CheckActiveGoals(DuelCatalog.Current);
        RunDeckScreen(EndboardChecks.CheckNavigation);
    }

    [Test]
    public void DeckBuilderTextSearchAndClearQuery() => RunDeckScreen((builder, draft) =>
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(scr_Menu_DuelCanvas);
        var ed = builder.editorSection;
        var pageField = type.GetField("builderPage", flags);
        pageField.SetValue(builder, System.Enum.Parse(pageField.FieldType, "Deck"));
        type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);

        scr_SelectableText tempClear = null;
        if (ed.clearQueryButton == null)
        {
            tempClear = Object.Instantiate(ed.clearSearchButton, ed.clearSearchButton.transform.parent);
            tempClear.optionID = 9999;
            ed.clearQueryButton = tempClear;
        }
        try
        {
            type.GetMethod("DrawBuilderCatalog", flags).Invoke(builder, null);
            Assert.AreEqual("搜索卡片", ed.searchSummaryLabel.replaceText);
            Assert.AreEqual("搜索卡名字段与文字……", ((TMPro.TMP_Text)ed.searchBarInput.self_inputfield.placeholder).text);
            Assert.AreEqual(ButtonValidator_States.Invalid, ed.clearQueryButton.Validator.State);

            var catalog = DuelCatalog.Current;
            var matchesName = type.GetMethod("MatchesBuilderText", flags);
            var matchesText = type.GetMethod("MatchesBuilderCardText", flags);
            var searchField = type.GetField("builderSearch", flags);
            var dirtyField = type.GetField("catalogDirty", flags);
            var cachedField = type.GetField("cachedCatalog", flags);
            var searchingField = type.GetField("builderTextSearching", flags);
            var tokenField = type.GetField("builderTextSearchToken", flags);
            var conditionsField = type.GetField("conditions", flags);

            // Find a deckable card with an English description phrase that does not match its name/fields.
            CardsDB.CardInfo target = null;
            string phrase = null;
            foreach (var card in catalog.AllCards)
            {
                if (!DuelDecks.Deckable(card) || string.IsNullOrWhiteSpace(card.desc) || card.desc.Length < 18) continue;
                string candidate = card.desc.Substring(0, System.Math.Min(18, card.desc.Length)).Trim();
                if (candidate.Length < 8) continue;
                searchField.SetValue(builder, candidate);
                if (!(bool)matchesName.Invoke(builder, new object[] { card }) &&
                    (bool)matchesText.Invoke(builder, new object[] { card, candidate }))
                {
                    target = card;
                    phrase = candidate;
                    break;
                }
            }
            Assert.IsNotNull(target, "Expected at least one deckable card with searchable description text.");

            // Run synchronous name/field pass first, then step the async card text search to completion.
            searchField.SetValue(builder, phrase);
            ed.searchBarInput.self_inputfield.SetTextWithoutNotify(phrase);
            dirtyField.SetValue(builder, true);
            type.GetMethod("DrawBuilderCatalog", flags).Invoke(builder, null);
            Assert.AreEqual(ButtonValidator_States.Valid, ed.clearQueryButton.Validator.State);

            var results = (List<CardsDB.CardInfo>)cachedField.GetValue(builder);
            int initialCount = results.Count;
            var initialIds = results.Select(c => c.id).ToArray();
            CollectionAssert.DoesNotContain(initialIds, target.id);

            int token = (int)tokenField.GetValue(builder);
            searchingField.SetValue(builder, true);
            var runText = type.GetMethod("RunBuilderTextSearch", flags);
            var snapshot = type.GetMethod("SnapshotCardFilters", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new[] { conditionsField.GetValue(builder) });
            var enumerator = (System.Collections.IEnumerator)runText.Invoke(builder,
                new object[] { catalog, phrase, null, snapshot, token });
            while (enumerator.MoveNext()) { }

            Assert.IsFalse((bool)searchingField.GetValue(builder));
            CollectionAssert.AreEqual(initialIds, results.Take(initialCount).Select(c => c.id).ToArray());
            CollectionAssert.Contains(results.Skip(initialCount).Select(c => c.id).ToArray(), target.id);
            CollectionAssert.AllItemsAreUnique(results.Select(c => c.id).ToArray());

            // In zh-cn, standard OCG cards without inline card.desc still match English text from LocalCardText when available.
            var albaz = catalog.AllCards.FirstOrDefault(c => c.id == 68468459 && string.IsNullOrEmpty(c.desc));
            string cdbPath = Path.Combine(System.Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3",
                "Data", "locales", "en-US", "cards.cdb");
            if (albaz != null && File.Exists(cdbPath))
            {
                Assert.IsTrue((bool)matchesText.Invoke(builder, new object[] { albaz, "Fusion Summon" }),
                    "Expected standard OCG card to match English card text while UI is zh-cn.");
            }

            // Changing the search text interrupts an in-progress text search.
            int interruptedToken = (int)tokenField.GetValue(builder);
            searchingField.SetValue(builder, true);
            var interrupted = (System.Collections.IEnumerator)runText.Invoke(builder,
                new object[] { catalog, phrase, null, snapshot, interruptedToken });
            type.GetMethod("QueueBuilderSearch", flags).Invoke(builder, new object[] { "other" });
            Assert.IsFalse((bool)searchingField.GetValue(builder));
            Assert.IsFalse(interrupted.MoveNext());

            // Clicking [ X ] clears the input and query while keeping active filters intact.
            var conditions = (System.Collections.IDictionary)conditionsField.GetValue(builder);
            var filterType = conditionsField.FieldType.GetGenericArguments()[0];
            conditions[System.Enum.Parse(filterType, "Attribute")] = new HashSet<string> { "DARK" };
            ed.searchBarInput.self_inputfield.SetTextWithoutNotify(phrase);
            searchField.SetValue(builder, phrase);
            type.GetMethod("BindBuilderClearQueryButton", flags).Invoke(builder, null);
            Assert.AreEqual(ButtonValidator_States.Valid, ed.clearQueryButton.Validator.State);
            ExecuteEvents.Execute(ed.clearQueryButton.gameObject,
                new PointerEventData(null) { button = PointerEventData.InputButton.Left },
                ExecuteEvents.pointerClickHandler);
            Assert.AreEqual("", ed.searchBarInput.self_inputfield.text);
            Assert.AreEqual("", (string)searchField.GetValue(builder));
            Assert.AreEqual(ButtonValidator_States.Invalid, ed.clearQueryButton.Validator.State);
            Assert.AreEqual(1, conditions.Count);
        }
        finally
        {
            if (tempClear != null)
            {
                ed.clearQueryButton = null;
                Object.DestroyImmediate(tempClear.gameObject);
            }
        }
    });

    private static void RunDeckScreen(System.Action<scr_Menu_DeckBuilder, DuelDecks.Draft> check = null)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var host = new GameObject("Deck copy overlay", typeof(Canvas));
        var previousControl = scr_System_CentralControl.current;
        var previousLanguage = LocalizeDictionary.Instance;
        var language = typeof(LocalizeDictionary).GetProperty("Instance");
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var previousCache = cache.GetValue(null);
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            var dictionary = host.AddComponent<LocalizeDictionary>();
            dictionary.Index = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(Path.Combine(
                Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_DuelBuilder.json"))).Dictionary;
            dictionary.Index.MergeWith(JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(Path.Combine(
                Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_DuelGoals.json"))).Dictionary);
            dictionary.Index.cachedLang = "zh-cn";
            language.SetValue(null, dictionary);
            cache.SetValue(null, new Dictionary<string, string>());
            var builder = CreateCopyScreen(host.transform);
            var type = typeof(scr_Menu_DuelCanvas);
            void Set(string key, object value) => type.GetField(key, flags).SetValue(builder, value);
            object Call(string key) => type.GetMethod(key, flags).Invoke(builder, null);
            typeof(scr_Menu_DeckBuilder).GetMethod("Awake", flags).Invoke(builder, null);
            builder.Initialize();
            var draft = new DuelDecks.Draft { Name = "Original" };
            Set("draft", draft);
            if (check != null)
            {
                check(builder, draft);
                return;
            }
            var authored = builder.GetComponentsInChildren<scr_SelectableText>(true);
            var hand = builder.testHandSection;
            var calc = hand.calculator;
            var inf = builder.infoSection;
            Set("builderPage", System.Enum.Parse(type.GetField("builderPage", flags).FieldType, "Hand"));
            Call("SelectBuilderPage");
            calc.gameObject.SetActive(true);
            var draw = type.GetMethod("DrawCalculation", flags);
            var action = calc.actionButton;
            void Draw(object results = null)
            {
                draw.Invoke(builder, new object[] { results, "opening" });
                Assert.IsTrue(action.gameObject.activeInHierarchy);
                Assert.AreEqual(2, calc.headerRow.childCount);
                Assert.AreSame(action.transform, calc.headerRow.GetChild(1));
            }
            Draw();
            var validator = action.Validator;
            Assert.AreEqual(ButtonValidator_States.Invalid, validator.State);
            var run = action.Text.text;
            Set("calculatorReady", true);
            var sample = (List<CardsDB.CardInfo>)type.GetField("sampleHand", flags).GetValue(builder);
            sample.Add(new CardsDB.CardInfo());
            Draw();
            Assert.AreEqual(ButtonValidator_States.Valid, validator.State);
            Assert.AreEqual(run, action.Text.text);
            using (var pending = new CancellationTokenSource())
            {
                Set("calculating", pending);
                Draw();
                Assert.AreSame(validator, action.Validator);
                StringAssert.Contains("0%", action.Text.text);
                Assert.AreEqual(ButtonValidator_States.Invalid, calc.turnButton.Validator.State);
                Set("calculating", null);
            }
            Draw(System.Activator.CreateInstance(draw.GetParameters()[0].ParameterType));
            Assert.AreNotEqual(run, action.Text.text);
            StringAssert.DoesNotContain("0%", action.Text.text);
            Assert.AreEqual(ButtonValidator_States.Valid, calc.turnButton.Validator.State);
            sample.Clear();
            Draw();
            Assert.AreSame(validator, action.Validator);
            Assert.AreEqual(ButtonValidator_States.Invalid, validator.State);
            CollectionAssert.AreEquivalent(authored, builder.GetComponentsInChildren<scr_SelectableText>(true));
            Call("ClearCalculator");
            calc.gameObject.SetActive(false);
            hand.handCalculatorPane.gameObject.SetActive(true);
            var category = new DeckProbability.Category();
            scr_SelectableText pooledCategory = null;
            for (int pass = 0; pass < 2; pass++)
            {
                Call("DrawCategoryList");
                Assert.IsTrue(hand.addCategory.gameObject.activeInHierarchy);
                Assert.IsFalse(hand.removeCategory.gameObject.activeSelf);
                Assert.IsTrue(hand.categoriesTitleLabel.gameObject.activeInHierarchy);
                if (pooledCategory != null) Assert.IsFalse(pooledCategory.gameObject.activeSelf);
                else CollectionAssert.AreEquivalent(authored, builder.GetComponentsInChildren<scr_SelectableText>(true));
                draft.Categories.Add(category);
                Set("selectedCategory", category);
                Call("DrawCategoryList");
                Assert.IsTrue(hand.removeCategory.gameObject.activeInHierarchy);
                Assert.IsNotEmpty(hand.removeCategory.GetCustomTooltip());
                var row = builder.GetComponentsInChildren<scr_SelectableText>(true).Except(authored).Single();
                Assert.AreSame(hand.categoriesListContent, row.transform.parent);
                Assert.IsTrue(row.gameObject.activeInHierarchy);
                if (pass == 0) pooledCategory = row;
                else Assert.AreSame(pooledCategory, row);
                draft.Categories.Clear();
                Set("selectedCategory", null);
            }
            Call("DrawCategoryList");
            Set("builderPage", System.Enum.Parse(type.GetField("builderPage", flags).FieldType, "Deck"));
            inf.copyNameInput.onValueChanged.AddListener(value => Set("builderInput", value));
            var pane = inf.namePaneRoot.gameObject;
            var dialog = (RectTransform)pane.transform.Find("NameDialog");
            Assert.IsTrue(pane.GetComponent<UnityEngine.UI.Image>().raycastTarget);
            Assert.AreEqual(Vector2.zero, ((RectTransform)pane.transform).anchorMin);
            Assert.AreEqual(Vector2.one, ((RectTransform)pane.transform).anchorMax);
            Assert.AreEqual(Vector2.zero, dialog.anchoredPosition);
            Assert.AreEqual(Vector2.one * 0.5f, dialog.anchorMin);
            Assert.AreEqual(dialog.anchorMin, dialog.anchorMax);
            void Click(scr_SelectableText button)
            {
                Assert.IsTrue(button.gameObject.activeInHierarchy, button.name);
                Assert.IsNotEmpty(button.GetCustomTooltip(), button.name);
                button.OnPointerClick(new PointerEventData(null) { pointerId = -1 });
            }
            foreach (bool info in new[] { false, true })
            {
                Set("showingDeckInfo", info);
                Call("SelectBuilderPage");
                Call("OpenCopyName");
                Assert.IsTrue(pane.activeInHierarchy);
                Assert.AreEqual(pane.transform.parent.childCount - 1, pane.transform.GetSiblingIndex());
                Assert.IsTrue(builder.editorSection.editorPageRoot.gameObject.activeInHierarchy);
                Assert.AreEqual(info, inf.infoPaneRoot.gameObject.activeInHierarchy);
                Assert.IsTrue(inf.nameHeaderTitle.gameObject.activeInHierarchy);
                Assert.AreEqual("Original的副本", inf.copyNameInput.text);
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(dialog);
                Bounds BoundsOf(Transform child) => RectTransformUtility.CalculateRelativeRectTransformBounds(dialog, child);
                var input = BoundsOf(inf.copyNameInput.transform);
                var confirm = BoundsOf(inf.confirmNameButton.transform);
                var close = BoundsOf(inf.closeNameButton.transform);
                Assert.Greater(input.size.x, confirm.size.x);
                Assert.Greater(confirm.size.x, 0);
                Assert.Greater(input.size.y, 0);
                Assert.Less(input.max.x, confirm.min.x);
                Assert.AreEqual(input.center.y, confirm.center.y, 0.1f);
                Assert.Greater(close.center.x, confirm.center.x);
                Assert.Greater(close.min.y, input.max.y);
                inf.copyNameInput.text = "  ";
                Click(inf.confirmNameButton);
                Assert.IsTrue(pane.activeSelf);
                Assert.AreEqual("  ", inf.copyNameInput.text);
                Assert.AreEqual(LocalizeDictionary.QueryThenParse("deck_builder_invalid"),
                    inf.nameNoticeLabel.replaceText);
                if (info) Assert.AreEqual(true, Call("GoBackInBuilder"));
                else Click(inf.closeNameButton);
                Assert.IsFalse(pane.activeSelf);
                Assert.AreEqual(info, inf.infoPaneRoot.gameObject.activeInHierarchy);
                Assert.AreEqual("Original", draft.Name);
            }
            if (IsAutomationWorker) CheckCopyPersistence("New");
        }
        finally
        {
            cache.SetValue(null, previousCache);
            language.SetValue(null, previousLanguage);
            scr_System_CentralControl.current = previousControl;
            Object.DestroyImmediate(host);
        }
    }

    private static void CheckRightClickNavigation(scr_Menu_DeckBuilder builder, DuelDecks.Draft draft)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(scr_Menu_DuelCanvas);
        void Set(string key, object value) => type.GetField(key, flags).SetValue(builder, value);
        object Get(string key) => type.GetField(key, flags).GetValue(builder);
        void SetPage(string page)
        {
            Set("builderPage", System.Enum.Parse(type.GetField("builderPage", flags).FieldType, page));
            type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);
        }
        void RightClick(GameObject target)
        {
            var pointer = new PointerEventData(null) {
                pointerId = -2, button = PointerEventData.InputButton.Right, rawPointerPress = target
            };
            Assert.IsTrue(UtilityEX.isClickBelowDragThreshold(pointer));
            Assert.IsTrue(ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler), target.name);
        }
        void CheckButton(scr_SelectableText button)
        {
            var page = Get("builderPage");
            Assert.Greater(button.GetComponents<IPointerClickHandler>().Length, 1, button.name);
            RightClick(button.gameObject);
            Assert.AreSame(draft, Get("draft"), button.name);
            Assert.AreEqual(page, Get("builderPage"), button.name);
        }

        var editor = builder.goalEditorSection.gameObject;
        Set("goalEditor", editor);
        editor.SetActive(false);
        Set("cardFiltersOpen", true);
        SetPage("Deck");
        Assert.IsTrue(builder.filtersSection.overlayRoot.gameObject.activeSelf);
        RightClick(builder.gameObject);
        Assert.IsFalse(builder.filtersSection.overlayRoot.gameObject.activeSelf);
        CheckButton(builder.exitBuilder);
        CheckButton(builder.editorSection.saveDeckButton);
        SetPage("Hand");
        builder.testHandSection.handCalculatorPane.gameObject.SetActive(true);
        CheckButton(builder.testHandSection.addCategory);
        builder.testHandSection.calculator.gameObject.SetActive(true);
        CheckButton(builder.testHandSection.calculator.actionButton);
        editor.SetActive(true);
        CheckButton(builder.goalEditorSection.closeButton);
        Assert.IsTrue(editor.activeSelf);
        editor.SetActive(false);

        var previous = scr_System_SceneManager.current;
        try
        {
            var manager = builder.gameObject.AddComponent<scr_System_SceneManager>();
            scr_System_SceneManager.current = manager;
            var wardrobe = new GameObject("Wardrobe background", typeof(RectTransform), typeof(scr_WardrobeEditor));
            wardrobe.transform.SetParent(builder.transform);
            var stack = new List<RectTransform> { (RectTransform)wardrobe.transform };
            typeof(scr_System_SceneManager).GetField("canvasList", flags).SetValue(manager, stack);
            RightClick(wardrobe);
            Assert.AreEqual(1, stack.Count);
        }
        finally { scr_System_SceneManager.current = previous; }
    }

    [Test]
    public void DeckCopyNameComposition()
    {
        Assert.IsNull(EventSystem.current);
        var canvas = new GameObject("Deck composition test", typeof(Canvas));
        var events = canvas.AddComponent<EventSystem>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        bool manual = EventSystem.current == null;
        try
        {
            if (manual) typeof(EventSystem).GetMethod("OnEnable", flags).Invoke(events, null);
            var module = canvas.AddComponent<StandaloneInputModule>();
            module.inputOverride = canvas.AddComponent<DeckCompositionInput>();
            typeof(EventSystem).GetField("m_CurrentInputModule", flags).SetValue(events, module);
            Assert.AreEqual("ju", EventSystem.current.currentInputModule.input.compositionString);
            var builder = CreateCopyScreen(canvas.transform);
            var field = builder.infoSection.copyNameInput;
            const string name = "淫教导的副本";
            builder.infoSection.SetCopyName(name);
            builder.infoSection.namePaneRoot.gameObject.SetActive(true);
            field.textComponent.ForceMeshUpdate();
            Assert.IsFalse(field.isFocused);
            Assert.AreEqual(name, field.text);
            var party = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Scenes/Assets_Loose/InputButton.prefab"), canvas.transform, false)
                .GetComponent<scr_inputFieldLink>().self_inputfield;
            party.DeactivateInputField();
            party.text = name;
            party.textComponent.ForceMeshUpdate();
            Debug.Log("Party prefab displays " + party.textComponent.GetParsedText() +
                " / copy field displays " + field.textComponent.GetParsedText());
            Assert.AreEqual(name, field.textComponent.GetParsedText().TrimEnd('\u200B'));
            field.OnSelect(new BaseEventData(events));
            Assert.IsFalse(field.readOnly);
            Assert.AreEqual(name, field.text);
        }
        finally
        {
            // The EditMode module never entered PlayMode or acquired a selection.
            typeof(EventSystem).GetField("m_CurrentInputModule", flags).SetValue(events, null);
            if (manual) typeof(EventSystem).GetMethod("OnDisable", flags).Invoke(events, null);
            Object.DestroyImmediate(canvas);
        }
    }

    [Test]
    public void DeckCopyNameBackspace()
    {
        var canvas = new GameObject("Deck name test", typeof(Canvas));
        try
        {
            var builder = CreateCopyScreen(canvas.transform);
            var compact = builder.editorSection.searchBarInput;
            Assert.AreSame(compact.gameObject, compact.self_inputfield.gameObject);
            var field = builder.infoSection.copyNameInput;
            var panel = builder.infoSection.namePaneRoot;
            string changed = null;
            field.onValueChanged.AddListener(value => changed = value);
            var backspace = new UnityEngine.Event { type = EventType.KeyDown, keyCode = KeyCode.Backspace };
            void Prefill(string name)
            {
                builder.infoSection.SetCopyName(name);
                panel.gameObject.SetActive(true);
                Assert.AreEqual(name, changed);
                field.textComponent.ForceMeshUpdate();
                field.stringPosition = name.Length;
            }

            Prefill("淫教导的副本");
            field.ProcessEvent(backspace);
            Assert.AreEqual("淫教导的副", field.text);
            panel.gameObject.SetActive(false);
            Prefill("牌🃏 copy");
            foreach (string expected in new[] { "牌🃏 cop", "牌🃏 co", "牌🃏 c", "牌🃏 ", "牌🃏", "牌", "", "" })
            {
                field.ProcessEvent(backspace);
                Assert.AreEqual(expected, field.text);
                Assert.AreEqual(expected, changed);
            }
            foreach (char c in "New")
                field.ProcessEvent(new UnityEngine.Event { type = EventType.KeyDown, character = c });
            Assert.AreEqual("New", changed);
            if (IsAutomationWorker)
                CheckCopyPersistence(changed);

            Prefill("ABC");
            builder.infoSection.SetCopyName("AB");
            // Simulate a valid string position while the rendered caret is one step ahead.
            field.selectionStringAnchorPosition = field.selectionStringFocusPosition = 2;
            Assert.AreEqual(3, field.caretPosition);
            field.ProcessEvent(backspace);
            Assert.AreEqual("A", field.text);
        }
        finally { Object.DestroyImmediate(canvas); }
    }

    [Test]
    public void DeckPresetPersistence()
    {
        if (!IsAutomationWorker) Assert.Ignore("Requires isolated preset storage.");
        string project = System.Environment.GetEnvironmentVariable("MISTERA_PROJECT");
        Assert.AreEqual(Path.GetFullPath(Path.Combine(project, "Presets", "Decks")),
            Path.GetFullPath(DuelCatalog.PresetRoot));
        RunDeckScreen(CheckPresetPersistence);
    }

    private static void CheckPresetPersistence(scr_Menu_DeckBuilder builder, DuelDecks.Draft draft)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(scr_Menu_DuelCanvas);
        bool ReadOnly(DuelDecks.Entry entry)
        {
            type.GetField("selectedDeck", flags).SetValue(builder, entry);
            return (bool)type.GetProperty("ReadOnlyDeck", flags).GetValue(builder);
        }

        string stem = "EditorPreset" + System.Guid.NewGuid().ToString("N");
        string folder = Path.Combine(DuelCatalog.PresetRoot, stem);
        string path = Path.Combine(folder, stem + ".json");
        string ydk = Path.Combine(folder, stem + ".ydk");
        const string source = "#main\n49036338\n#extra\n!side\n";
        string nested = Path.Combine(folder, "Z");
        string duplicate = Path.Combine(nested, stem + ".json");
        Directory.CreateDirectory(nested);
        try
        {
            File.WriteAllText(path, draft.Json());
            File.WriteAllText(duplicate, draft.Json());
            File.WriteAllText(ydk, source);
            var rows = DuelDecks.List().Where(row => row.fileName == stem).ToList();
            var preset = rows.Single(row => row.key == "Default/" + stem);
            var imported = rows.Single(row => row.key.EndsWith(".ydk"));
            var other = rows.Single(row => row.key.EndsWith(".json"));
            Assert.IsTrue(ReadOnly(imported));
            Assert.Throws<System.InvalidOperationException>(() => DuelDecks.Save(stem, draft, imported));
            Assert.IsFalse(ReadOnly(preset));
            Assert.Throws<System.InvalidOperationException>(() => DuelDecks.Delete(preset));
            Assert.Throws<System.InvalidOperationException>(() => DuelDecks.Rename(preset, stem + "2"));
            var page = type.GetField("builderPage", flags);
            page.SetValue(builder, System.Enum.Parse(page.FieldType, "Deck"));
            type.GetField("showingDeckInfo", flags).SetValue(builder, true);
            type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);
            var draw = type.GetMethod("DrawBuilderDeck", flags);
            draw.Invoke(builder, null);
            var save = builder.editorSection.saveDeckButton;
            var nameInput = builder.infoSection.deckNameInput.inputField;
            var notice = type.GetField("builderNotice", flags);
            foreach (string name in new[] { "First edit", "Edited" })
            {
                Assert.IsTrue(save.gameObject.activeInHierarchy);
                StringAssert.Contains("保存", save.Text.text);
                StringAssert.DoesNotContain("退出", save.Text.text);
                StringAssert.Contains("继续编辑", save.GetCustomTooltip());
                nameInput.text = name;
                Assert.IsNull(notice.GetValue(builder));
                save.OnPointerClick(new PointerEventData(null) { pointerId = -1 });
                Assert.IsNotNull(notice.GetValue(builder));
                Assert.AreEqual(name, (string)JObject.Parse(File.ReadAllText(path))["name"]);
                Assert.AreEqual("Deck", page.GetValue(builder).ToString());
                Assert.AreSame(draft, type.GetField("draft", flags).GetValue(builder));
            }
            var saved = (DuelDecks.Entry)type.GetField("selectedDeck", flags).GetValue(builder);
            Assert.IsFalse(saved.custom);
            Assert.AreEqual(preset.key, saved.key);
            Assert.IsFalse(ReadOnly(saved));
            Assert.AreEqual("Original", (string)JObject.Parse(File.ReadAllText(duplicate))["name"]);
            draft.Name = "Second";
            Assert.AreEqual(other.key, DuelDecks.Save(stem, draft, other).key);
            Assert.AreEqual("Second", (string)JObject.Parse(File.ReadAllText(duplicate))["name"]);
            Assert.Throws<IOException>(() => DuelDecks.Save(stem, draft, preset));
            Assert.AreEqual("Edited", DuelDecks.List().Single(row => row.key == saved.key).customName);
            Assert.AreEqual(source, File.ReadAllText(ydk));
            Assert.IsFalse(File.Exists(Path.Combine(DuelCatalog.PresetRoot, "Custom", stem + ".json")));
            var copy = DuelDecks.Save(stem, DuelCatalog.Current.Preview(imported.json));
            try
            {
                Assert.IsTrue(copy.custom);
                Assert.IsFalse(ReadOnly(copy));
                draw.Invoke(builder, null);
                StringAssert.Contains("保存", save.Text.text);
                StringAssert.DoesNotContain("退出", save.Text.text);
                Assert.AreEqual(1, copy.main);
                Assert.AreEqual(source, File.ReadAllText(ydk));
            }
            finally { DuelDecks.Delete(copy); }
        }
        finally
        {
            File.Delete(path);
            File.Delete(ydk);
            File.Delete(duplicate);
            Directory.Delete(nested);
            Directory.Delete(folder);
        }
    }

    private static void CheckCopyPersistence(string name)
    {
        string project = System.Environment.GetEnvironmentVariable("MISTERA_PROJECT");
        Assert.AreEqual(Path.GetFullPath(Path.Combine(project, "Presets", "Decks")),
            Path.GetFullPath(DuelCatalog.PresetRoot));
        string stem = name + System.Guid.NewGuid().ToString("N");
        string ReadDeck(string file) => File.ReadAllText(Path.Combine(DuelCatalog.PresetRoot, "Custom", file + ".json"));
        var draft = new DuelDecks.Draft { Name = "Original" };
        var original = DuelDecks.Save(stem, draft);
        try
        {
            string before = ReadDeck(stem);
            draft.Name = name;
            string file = DuelDecks.DeriveFileName(stem, new[] { original });
            var copy = DuelDecks.Save(file, draft);
            try
            {
                Assert.AreEqual(name, (string)JObject.Parse(ReadDeck(file))["name"]);
                Assert.AreEqual(before, ReadDeck(stem));
            }
            finally { DuelDecks.Delete(copy); }
        }
        finally { DuelDecks.Delete(original); }
    }

    private static string Read(string file) =>
        File.ReadAllText(Path.Combine(Application.dataPath, "Scripts", file));

    [Test]
    public void CardFieldRegistryAndCustomEffects()
    {
        // The first card queries references made by later cards, including nested choices.
        const string json = @"{'data':[
          {'id':1,'name':'Reader','type':'Effect Monster','abilities':[
            {'id':'search','from':'Monster','steps':[
              {'$type':'Move','use':'Choose','to':'Hand','choice':{'zone':'Deck',
                'filter':{'referencesTag':'Moonlight','spellTrap':true}}}]}],
           'effects':[
            {'$type':'MoveCards','id':'mentions','from':'Deck','to':'Hand','filter':{'referencesCard':2,'spellTrap':true}},
            {'$type':'MoveCards','id':'related','from':'Deck','to':'Hand','filter':{'relatedTag':'Moonlight','spellTrap':true}},
            {'$type':'MoveCards','id':'members','from':'Deck','to':'Hand','filter':{'tag':'Moonlight'}},
            {'$type':'MoveCards','id':'internal','from':'Deck','to':'Hand','filter':{'tag':'Internal'}}]},
          {'id':2,'name':'Moon','type':'Spell Card','tags':['Moonlight','Internal','Unused'],'hiddenTags':['Internal']},
          {'id':3,'name':'Finder','type':'Spell Card','abilities':[
            {'id':'find','from':'Hand','play':true,'steps':[
              {'$type':'Move','use':'Choose','to':'Hand','choice':{'zone':'Deck',
                'filter':{'anyTag':['Moonlight','Absent'],'cardId':2}}}]}]},
          {'id':4,'name':'Exception','type':'Trap Card','effects':[
            {'$type':'MoveCards','id':'except','from':'Deck','to':'Hand','filter':{'withoutTag':'Moonlight'}}]},
          {'id':5,'name':'Declared','type':'Spell Card','references':{'tags':['Moonlight'],'cards':[2],'exclusions':['Absent']}},
          {'id':6,'name':'Flavor','type':'Spell Card','desc':'Moonlight and Moon'},
          {'id':7,'name':'Empty','type':'Effect Monster','abilities':[
            {'id':'draw','from':'Monster','absent':{'zone':'Monster','filter':{'tag':'Moonlight'}},
             'steps':[{'$type':'Draw','count':1}]}]}
        ]}";
        var original = CardsDB.LoadJson(json);
        foreach (var db in new[] { original, CardsDB.LoadJson(original.ToJson()) })
        {
            var fields = db.Fields;
            CollectionAssert.AreEquivalent(new[] { "Moonlight", "Unused", "#2", "Absent" }, fields.Keys);
            CollectionAssert.AreEquivalent(new[] { "Moonlight", "Unused", "#2" }, fields.Members(2));
            CollectionAssert.AreEquivalent(new[] { "Moonlight", "Absent", "#2" }, fields.References(3));
            CollectionAssert.AreEqual(new[] { "Moonlight" }, fields.Exclusions(4));
            Assert.IsFalse(fields.Matches(4, "Moonlight", FieldMode.Reference));
            Assert.IsTrue(fields.Matches(7, "Moonlight", FieldMode.Exclusion));
            Assert.IsFalse(fields.Matches(7, "Moonlight", FieldMode.Reference));
            Assert.IsTrue(fields.Matches(5, "Absent", FieldMode.Exclusion));
            Assert.IsTrue(fields.Diagnostics.Any(message => message.Contains("Absent")));
            Assert.IsTrue(fields.Related(2, 3));
            Assert.IsFalse(fields.Related(2, 6));
            var reader = db.GetDefinition(1);
            CollectionAssert.AreEquivalent(new[] { 3, 5 }, ((ZoneAction)reader.abilities[0].steps[0]).choice.CandidateIds);
            CollectionAssert.AreEquivalent(new[] { 3, 5 }, reader.effects[0].CandidateIds);
            CollectionAssert.AreEquivalent(new[] { 2, 3, 4, 5 }, reader.effects[1].CandidateIds);
            CollectionAssert.AreEqual(new[] { 2 }, reader.effects[2].CandidateIds);
            CollectionAssert.AreEqual(new[] { 2 }, reader.effects[3].CandidateIds);
            var board = new CardPosition(db);
            int source = board.Add(1, CardZone.Monster);
            int member = board.Add(2, CardZone.Deck);
            int reference = board.Add(3, CardZone.Deck);
            Assert.IsFalse(reader.effects[0].TryApply(board, source, new[] { member }));
            Assert.IsTrue(reader.effects[0].TryApply(board, source, new[] { reference }));
            Assert.AreEqual(CardZone.Hand, board.Zone(reference));
            var duel = new DuelState(db);
            int searcher = duel.Add(1, 0, CardZone.Monster);
            int moon = duel.Add(2, 0, CardZone.Deck);
            int finder = duel.Add(3, 0, CardZone.Deck);
            duel.Add(4, 0, CardZone.Deck);
            Assert.IsTrue(duel.TryActivate(0, searcher, 0));
            Assert.IsFalse(duel.ResolveTop());
            var choices = new List<int>();
            duel.CollectChoices(0, choices);
            CollectionAssert.AreEqual(new[] { finder }, choices);
            Assert.IsFalse(duel.ResolveTop(moon));
            Assert.IsTrue(duel.ResolveTop(finder));
            Assert.AreEqual(CardZone.Hand, duel.Zone(finder));
        }
        foreach (string invalid in new[] {
            json.Replace("'referencesTag':'Moonlight'", "'referencesTag':''"),
            json.Replace("'relatedTag':'Moonlight'", "'relatedTag':' '"),
            json.Replace("'referencesCard':2", "'referencesCard':0"),
            json.Replace("'cards':[2]", "'cards':[0]"),
            json.Replace("'tags':['Moonlight']", "'tags':['']")
        })
        {
            Assert.AreNotEqual(json, invalid);
            Assert.Catch<JsonException>(() => CardsDB.LoadJson(invalid));
        }
    }

    [Test]
    public void CardFieldCatalogRelationships()
    {
        const int aluber = 62962630, fusion = 44362883;
        var catalog = DuelCatalog.Current;
        var fields = catalog.Fields;
        var deck = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "SkyStriker.json")));
        CollectionAssert.AreEquivalent(fields.References(64756282), CardsDB.LoadJson(deck.ToJson()).Fields.References(64756282));
        Assert.IsTrue(fields.Matches(aluber, "Despia", FieldMode.Member));
        Assert.IsTrue(fields.Matches(aluber, "Branded", FieldMode.Reference));
        Assert.IsFalse(fields.Matches(aluber, "Branded", FieldMode.Member));
        Assert.IsTrue(fields.Matches(fusion, "Branded", FieldMode.Member));
        Assert.IsTrue(fields.Matches(aluber, "Branded", FieldMode.Related));
        Assert.IsTrue(fields.Related(aluber, fusion));
    }

    [Test]
    public void DuelLabOpeningParity()
    {
        var catalog = DuelCatalog.Current;
        var deck = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EvilTwin.json")));
        const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
        typeof(DuelState).GetMethod("CheckCalculatorCapacity", methods).Invoke(null, new object[] { deck });
        typeof(EraDuelHost).GetNestedType("OpponentTurnPlanner", BindingFlags.NonPublic)
            .GetMethod("CheckAvailable", methods).Invoke(null, new object[] { deck });
        EndboardChecks.CheckDuelLabOpening(DuelCatalog.Current);
    }

    [UnityEngine.TestTools.UnityTest, NUnit.Framework.Timeout(1500000)]
    public System.Collections.IEnumerator ComboGpuParity()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        CheckComboStorage();
        var catalog = DuelCatalog.Current;
        // The training cache is keyed by catalog. Use an independent instance
        // for each solver, then reuse it for the second opening.
        var acceleratedCatalog = DuelCatalog.Current;
        var parallelCatalog = DuelCatalog.Current;
        Assert.AreNotSame(catalog, acceleratedCatalog);
        var draft = catalog.Preview(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EvilTwin.json")));
        var hand = new[] { 36326160 };
        var cpu = typeof(EraDuelHost).GetMethod("CalculateOpeningAsync", flags);
        var accelerated = typeof(EraDuelHost).GetMethod("CalculateOpeningWithProgressAsync", flags);
        var batches = typeof(EraDuelHost).Assembly.GetType("MistEra.Duels.ComboAcceleration", true)
            .GetField("CompletedBatches", flags);
        int Completed() => (int)batches.GetValue(null);
        var forceCpu = batches.DeclaringType.GetField("ForceCpu", flags);
        double WaitMs() => (long)batches.DeclaringType.GetField("ReadbackTicks", flags).GetValue(null)
            * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var main = Thread.CurrentThread.ManagedThreadId;
        bool wrongThread = false;
        var progress = new List<int>();
        void Report(int percent)
        {
            if (Thread.CurrentThread.ManagedThreadId != main) wrongThread = true;
            progress.Add(percent);
        }
        Task Start(CancellationToken token, System.Action<int> report) =>
            (Task)accelerated.Invoke(null, new object[] { acceleratedCatalog, draft, hand, null, token, report });

        int start = Completed();
        Debug.Log($"Combo device {SystemInfo.graphicsDeviceName} compute={SystemInfo.supportsComputeShaders} readback={SystemInfo.supportsAsyncGPUReadback}");
        foreach (string phase in new[] { "cold", "warm" })
        {
            int before = Completed();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var task = (Task)cpu.Invoke(null, new object[] { catalog, draft, hand, null, CancellationToken.None });
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
            Debug.Log($"Combo CPU {phase} {clock.ElapsedMilliseconds} ms");
            Assert.AreEqual(before, Completed(), "The CPU reference unexpectedly used the GPU.");
            var expected = ComboRoutes(task);
            LogOpeningDigest(phase, expected);

            clock.Restart();
            forceCpu.SetValue(null, true);
            try
            {
                task = (Task)accelerated.Invoke(null, new object[] { parallelCatalog, draft, hand, null,
                    CancellationToken.None, (System.Action<int>)Report });
            }
            finally { forceCpu.SetValue(null, false); }
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
            Debug.Log($"Combo parallel CPU {phase} {clock.ElapsedMilliseconds} ms");
            CollectionAssert.AreEqual(expected, ComboRoutes(task), phase + " CPU fallback");
            Assert.AreEqual(before, Completed());
            double wait = WaitMs();
            progress.Clear();
            clock.Restart();
            var profile = typeof(EraDuelHost).Assembly.GetType("MistEra.Duels.ComboProfile", true);
            var reset = profile.GetMethod("Reset", flags);
            reset.Invoke(null, new object[] { true });
            try
            {
                task = Start(CancellationToken.None, Report);
                while (!task.IsCompleted) yield return null;
                task.GetAwaiter().GetResult();
                Debug.Log(profile.GetMethod("Summary", flags).Invoke(null, null));
            }
            finally { reset.Invoke(null, new object[] { false }); }
            Debug.Log($"Combo accelerated {phase} {clock.ElapsedMilliseconds} ms batches={Completed() - before} GPU wait={WaitMs() - wait:F1} ms progress={string.Join(",", progress)}");
            CollectionAssert.AreEqual(expected, ComboRoutes(task), phase);
            Assert.IsFalse(wrongThread);
            Assert.IsTrue(progress.Any(p => p > 0 && p < 100), "No intermediate progress");
            Assert.IsTrue(progress.All(p => p >= 0 && p <= 100));
            CollectionAssert.IsOrdered(progress);
            Assert.AreEqual(100, progress.Last());
        }
        if (SystemInfo.supportsComputeShaders && SystemInfo.supportsAsyncGPUReadback)
            Assert.Greater(Completed(), start, "The accelerated solver used only the CPU.");

        progress.Clear();
        using var stop = new CancellationTokenSource();
        var interrupted = Start(stop.Token, percent =>
        {
            Report(percent);
            if (percent > 0 && percent < 100) stop.Cancel();
        });
        while (!interrupted.IsCompleted) yield return null;
        if (interrupted.IsFaulted) interrupted.GetAwaiter().GetResult();
        Assert.IsTrue(interrupted.IsCanceled);
        Assert.IsFalse(wrongThread);
        CollectionAssert.DoesNotContain(progress, 100);

        // Both the live calculator and a placement-constrained goal must return
        // the original journal without changing the duel being inspected.
        var deck = catalog.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var other = catalog.FromYdk("#main\n38814750\n38814750\n38814750\n49036338\n49036338");
        var host = new EraDuelHost(deck, other, new EraDuelRoster(), "Fixture", "Fixture", false, false, 0);
        var save = JsonConvert.SerializeObject(host.Save);
        var goal = DuelDecks.ReadGoals(@"{""goals"":[{""name"":""Columns"",""maxSummons"":2,
            ""requirements"":[{""cardId"":36326160,""zone"":""Monster"",""column"":4},
                              {""cardId"":73810864,""zone"":""Monster"",""column"":0}]}]}").Single();
        const BindingFlags live = BindingFlags.Instance | BindingFlags.NonPublic;
        foreach (var target in new DuelDecks.Goal[] { null, goal })
        {
            var reference = (Task)typeof(EraDuelHost).GetMethod("CalculateGoalAsync", live)
                .Invoke(host, new object[] { CancellationToken.None, target });
            while (!reference.IsCompleted) yield return null;
            reference.GetAwaiter().GetResult();
            progress.Clear();
            var actual = (Task)typeof(EraDuelHost).GetMethod("CalculateGoalWithProgressAsync", live)
                .Invoke(host, new object[] { CancellationToken.None, target, (System.Action<int>)Report });
            while (!actual.IsCompleted) yield return null;
            actual.GetAwaiter().GetResult();
            CollectionAssert.AreEqual(ComboRoutes(reference), ComboRoutes(actual));
            CollectionAssert.IsOrdered(progress);
            Assert.AreEqual(100, progress.Last());
            Assert.IsFalse(wrongThread);
            Assert.AreEqual(save, JsonConvert.SerializeObject(host.Save));

            progress.Clear();
            var phased = (Task)typeof(EraDuelHost).GetMethod("CalculatePhasedGoalAsync", live)
                .Invoke(host, new object[] { CancellationToken.None, target, (System.Action<int>)Report, "disruption" });
            while (!phased.IsCompleted) yield return null;
            phased.GetAwaiter().GetResult();
            var liveHints = (System.Collections.IList)phased.GetType().GetProperty("Result").GetValue(phased);
            Assert.IsNotEmpty(liveHints);
            foreach (object hint in liveHints)
            {
                Assert.AreSame(host, HintField(hint, "host"));
                Assert.AreEqual(host.Save.moves.Count, HintField(hint, "revision"));
                Assert.IsNotEmpty(CheckPhasedJournal(hint, 1, 0));
                Assert.IsNotEmpty((System.Collections.IList)HintField(hint, "steps"));
            }
            Assert.AreEqual(100, progress.Last());
            Assert.IsFalse(wrongThread);
            Assert.AreEqual(save, JsonConvert.SerializeObject(host.Save));
        }

        // Exercise the player path independently from the fixed-guide parity test.
        var directory = Path.Combine(Application.persistentDataPath, "ComboChecks", System.Guid.NewGuid().ToString("N"));
        var setting = typeof(EraDuelHost).GetField("TestKnowledgeDirectory", flags);
        var filename = Path.Combine(directory, "ComboKnowledge.v1.json");
        setting.SetValue(null, directory);
        try
        {
            foreach (var phase in new[] { "empty", "reloaded", "swap" })
            {
                var fresh = DuelCatalog.Current;
                var input = JObject.Parse(draft.Json());
                if (phase == "swap")
                {
                    // Replace a singleton with a second copy of another card.
                    var singles = ((JArray)input["main"]).OfType<JObject>().Where(c =>
                        (int)c["id"] != hand[0] && (int)c["copies"] == 1).ToArray();
                    singles[0].Remove();
                    singles[1]["copies"] = 2;
                }
                var current = fresh.Preview(input.ToString());
                var graph = new DeckAnalysis(fresh.FromJson(current.Json()));
                int before = LoadKnowledge(directory, graph).Count;
                if (phase == "empty") Assert.Zero(before);
                else Assert.Greater(before, 0);
                progress.Clear();
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var task = (Task)accelerated.Invoke(null, new object[] { fresh, current, hand, null,
                    CancellationToken.None, (System.Action<int>)Report });
                while (!task.IsCompleted) yield return null;
                task.GetAwaiter().GetResult();
                timer.Stop();
                var routes = ComboRoutes(task);
                LogOpeningDigest(phase, routes);
                int count = routes.Length;
                Assert.IsTrue(File.Exists(filename));
                int after = LoadKnowledge(directory, graph).Count;
                Assert.GreaterOrEqual(after, System.Math.Max(1, before));
                CollectionAssert.IsOrdered(progress);
                Assert.AreEqual(100, progress.Last());
                Assert.IsFalse(wrongThread);
                Debug.Log($"Combo player {phase} {timer.ElapsedMilliseconds} ms components={before}->{after} routes={count}");
            }
            var previous = File.ReadAllText(filename);
            using var cancel = new CancellationTokenSource();
            var cancelled = Start(cancel.Token, percent => { if (percent > 0 && percent < 100) cancel.Cancel(); });
            while (!cancelled.IsCompleted) yield return null;
            Assert.IsTrue(cancelled.IsCanceled);
            Assert.AreEqual(previous, File.ReadAllText(filename));
            var liveTask = (Task)typeof(EraDuelHost).GetMethod("CalculateGoalWithProgressAsync", live)
                .Invoke(host, new object[] { CancellationToken.None, goal, (System.Action<int>)Report });
            while (!liveTask.IsCompleted) yield return null;
            liveTask.GetAwaiter().GetResult();
            Assert.IsNotEmpty(ComboRoutes(liveTask));
            Assert.AreEqual(save, JsonConvert.SerializeObject(host.Save));
            setting.SetValue(null, Path.Combine(directory, "AnyCard"));
            var extraDeck = catalog.Preview(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "Branded.json")));
            Assert.IsTrue(extraDeck.Add(catalog.AllCards.Single(c => c.id == 70368879)));
            foreach (var phase in new[] { "placeholder", "draw", "tract" })
            {
                var opening = phase == "tract" ? new[] { 98567237, 0 } :
                    new[] { 44362883, phase == "draw" ? 70368879 : 0 };
                var check = (Task)accelerated.Invoke(null, new object[] { catalog, phase == "tract" ? draft : extraDeck,
                    opening, null, CancellationToken.None, (System.Action<int>)Report });
                while (!check.IsCompleted) yield return null;
                check.GetAwaiter().GetResult();
                LogOpeningDigest(phase, ComboRoutes(check));
            }
            foreach (var frame in CheckPhasedCombos()) yield return frame;
        }
        finally { setting.SetValue(null, null); }
    }

    private static IEnumerable<object> CheckPhasedCombos()
    {
        const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
        var ranking = typeof(EraDuelHost).Assembly.GetType("MistEra.Duels.BoardRanking", true);
        var catalog = DuelCatalog.Current;
        var draft = catalog.Preview(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EvilTwin.json")));
        var deck = catalog.FromJson(draft.Json());
        ranking.GetMethod("Check", methods).Invoke(null, new object[] { deck });

        // Use the same cache-free opening and ordered move digest as Duel Lab.
        var opening = typeof(EraDuelHost).GetMethod("CalculatePhasedOpeningAsync", methods);
        foreach (var preset in new[] { "disruption", "damage" })
        {
            int turn = preset == "damage" ? 2 : 1;
            var task = (Task)opening.Invoke(null, new object[] { catalog, draft, new[] { 36326160, 0 },
                null, CancellationToken.None, null, draft.Name, null, false, preset, turn });
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
            var routes = ComboRoutes(task);
            var hints = (System.Collections.IList)task.GetType().GetProperty("Result").GetValue(task);
            bool attacked = false;
            foreach (object hint in hints)
            {
                var moves = CheckPhasedJournal(hint, turn, 0);
                attacked |= moves.Any(m => m.kind == EraDuelSave.Kind.Attack);
            }
            Assert.AreEqual(turn == 2, attacked, "Unexpected battle availability for turn " + turn);
            LogOpeningDigest($"phased-{preset}-T{turn}", routes);
        }

        // A real opposing monster rules out the direct attack assumed on an
        // empty opening board. The hidden hand must not affect either planner.
        var sample = typeof(DuelState).GetMethod("CalculatorSample", BindingFlags.Instance | BindingFlags.NonPublic);
        var search = typeof(EraDuelHost).GetMethod("SearchPhased", methods);
        var npc = typeof(EraDuelHost).GetMethod("PlanTurn", methods);
        var previous = new Dictionary<int, string>();
        foreach (int life in new[] { 8000, 800 })
        foreach (int hidden in new[] { 14558128, 70368879 })
        {
            var live = new DuelState(deck, life);
            live.BeginPhase(Phase.Main, true);
            int attacker = live.Add(60764609, 1, CardZone.Monster);
            int defender = live.Add(36326160, 0, CardZone.Monster);
            int hand = live.Add(hidden, 0, CardZone.Hand);
            int battleDamage = live.VisibleAttack(1, attacker).Value - live.VisibleAttack(1, defender).Value;
            // Ki-sikil gains its controller 500 LP when the attack is declared.
            Assert.AreEqual(1300, battleDamage);
            DuelState Masked()
            {
                var copy = (DuelState)sample.Invoke(live, null);
                Assert.Zero(copy.VisibleId(0, hand), "Hidden opponent card retained its identity.");
                return copy;
            }
            var battle = Masked();
            battle.BeginPhase(Phase.Battle);
            var hints = (System.Collections.IList)search.Invoke(null,
                new object[] { battle, deck, null, "damage", CancellationToken.None });
            Assert.IsNotEmpty(hints);
            var bot = npc.Invoke(null, new object[] { Masked(), deck, new List<DuelDecks.Goal>() });
            Assert.NotNull(bot);
            var commands = new List<List<EraDuelSave.Move>>();
            foreach (var hint in new[] { hints[0], bot })
            {
                var moves = CheckPhasedJournal(hint, 2, 1);
                commands.Add(moves);
                if (hint == bot && life == 8000)
                {
                    // Both lines provide zero disruption. Attacking allows
                    // the script to trade Engravers and land two direct hits.
                    var defense = moves.Single();
                    Assert.AreEqual(EraDuelSave.Kind.Position, defense.kind);
                    Assert.AreEqual(attacker, defense.slot);
                    int Taken(object line)
                    {
                        var forecast = HintField(HintField(line, "lab"), "opponentTurn");
                        return (int)forecast.GetType().GetProperty("damageTaken").GetValue(forecast);
                    }
                    Assert.AreEqual(0, Taken(bot));
                    Assert.AreEqual(1000, Taken(hints[0]));
                    continue;
                }
                var attack = moves.Single(m => m.kind == EraDuelSave.Kind.Attack);
                Assert.AreEqual(attacker, attack.slot);
                Assert.AreEqual(defender, attack.target);
                var replay = live.Fork();
                if (hint == hints[0]) replay.BeginPhase(Phase.Battle);
                foreach (var move in moves)
                {
                    switch (move.kind)
                    {
                        case EraDuelSave.Kind.Phase: replay.BeginPhase((Phase)move.target); break;
                        case EraDuelSave.Kind.Attack: Assert.IsTrue(replay.DeclareAttack(move.slot, move.target)); break;
                        case EraDuelSave.Kind.Damage: Assert.IsTrue(replay.AdvanceDamageStep()); break;
                        default: Assert.Fail("Unexpected command on the two-monster board: " + move.kind); break;
                    }
                }
                if (life == 8000) Assert.AreEqual(CardZone.Graveyard, replay.Zone(defender));
                Assert.AreEqual(life == 800, replay.Finished);
                Assert.AreEqual(800, live.Life(0) - replay.Life(0));
                Assert.AreEqual(battleDamage, HintField(hint, "damage"));
            }
            var journal = JsonConvert.SerializeObject(commands);
            if (previous.TryGetValue(life, out var prior)) Assert.AreEqual(prior, journal, "A hidden card changed the chosen line.");
            previous[life] = journal;
            Assert.AreEqual(3, battle.Count);
            Assert.AreEqual(CardZone.Monster, battle.Zone(defender));
            Assert.AreEqual(life, battle.Life(0));
            Assert.AreEqual(Phase.Main, live.CurrentPhase);
            Assert.AreEqual(hidden, live.VisibleId(0, hand));
            Assert.AreEqual(CardZone.Monster, live.Zone(defender));
        }
    }

    private static object HintField(object value, string name) =>
        value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value);

    private static List<EraDuelSave.Move> CheckPhasedJournal(object hint, int turn, int player)
    {
        var lab = HintField(hint, "lab");
        Assert.NotNull(lab);
        var forecast = HintField(lab, "opponentTurn");
        Assert.NotNull(forecast);
        foreach (string flag in new[] { "phased", "replayed", "completed" })
            Assert.IsTrue((bool)forecast.GetType().GetProperty(flag).GetValue(forecast), flag);
        var moves = (List<EraDuelSave.Move>)HintField(hint, "moves");
        var states = (List<DuelState>)HintField(hint, "beforeMoves");
        Assert.AreEqual(moves.Count, states.Count);
        Assert.IsTrue(states.All(s => s.Turn == turn && s.ActivePlayer == player && s.Count == states[0].Count));
        Assert.IsFalse(moves.Any(m => m.kind == EraDuelSave.Kind.NextTurn),
            "A forecast command leaked into the playable journal.");
        return moves;
    }

    private static DeckAnalysis.ComponentLibrary LoadKnowledge(string directory, DeckAnalysis graph) =>
        (DeckAnalysis.ComponentLibrary)typeof(EraDuelHost).Assembly.GetType("MistEra.Duels.ComboKnowledge", true)
            .GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { directory, graph, CancellationToken.None });

    private static void CheckComboStorage()
    {
        const string json = @"{""data"":[
            {""id"":1,""name"":""A"",""type"":""Normal Monster"",""level"":4,""atk"":1200,""copies"":1},
            {""id"":2,""name"":""B"",""type"":""Normal Monster"",""level"":4,""atk"":1300,""copies"":1}
        ]}";
        var db = CardsDB.LoadJson(json);
        var root = new DuelState(db);
        int a = root.Add(1, 0, CardZone.Hand), b = root.Add(2, 0, CardZone.Hand);
        var child = root.Fork();
        var sibling = root.Fork();
        Assert.IsTrue(child.TryNormalSummon(0, a));
        var nested = child.Fork();
        nested.Add(2, 0, CardZone.Graveyard);
        Assert.IsTrue(root.TryNormalSummon(0, b));
        Assert.AreEqual(2, child.Count);
        Assert.AreEqual(3, nested.Count);
        Assert.AreEqual(CardZone.Hand, child.Zone(b));
        Assert.AreEqual(CardZone.Monster, nested.Zone(a));
        Assert.AreEqual(CardZone.Hand, sibling.Zone(a));
        Assert.AreEqual(CardZone.Hand, sibling.Zone(b));
        Assert.AreEqual(CardZone.Hand, root.Zone(a));

        // Grouped costs and targets can reference cards without moving them.
        // Their definition IDs must be present even when zone deltas are empty.
        var activation = (Activation)System.Activator.CreateInstance(typeof(Activation),
            BindingFlags.NonPublic | BindingFlags.Instance, null,
            new object[] { a, 0, -1, -1, 0, -1, new[] { a }, new[] { b } }, null);
        var move = new DeckAnalysis.ComboPlay { kind = DeckAnalysis.PlayKind.Activate,
            source = a, cardId = 1, activation = activation };
        var pattern = typeof(DeckAnalysis.ComponentLibrary).GetMethod("Pattern", BindingFlags.NonPublic | BindingFlags.Static);
        StringAssert.EndsWith("+0+1+0+2", (string)pattern.Invoke(null, new object[] { sibling, move, true }));

        var graph = new DeckAnalysis(db);
        var directory = Path.Combine(Application.persistentDataPath, "ComboChecks", System.Guid.NewGuid().ToString("N"));
        var store = typeof(EraDuelHost).Assembly.GetType("MistEra.Duels.ComboKnowledge", true)
            .GetMethod("Store", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (int id in new[] { 1, 2 })
        {
            var learned = graph.CompileComponents(graph.Discover(new[] { id }, null, null, depth: 1));
            Assert.AreEqual(1, learned.Count);
            store.Invoke(null, new object[] { directory, learned, CancellationToken.None });
        }
        var copy = CardsDB.LoadJson(json);
        copy.GetDefinition(1).copies++;
        Assert.AreEqual(2, LoadKnowledge(directory, new DeckAnalysis(copy)).Count);
        var changed = CardsDB.LoadJson(json.Replace("1200", "1250"));
        var retained = LoadKnowledge(directory, new DeckAnalysis(changed));
        Assert.AreEqual(2, retained.Components.Single().sourceId);
        copy.GetDefinition(2).copies = 0;
        Assert.AreEqual(1, LoadKnowledge(directory, new DeckAnalysis(copy)).Components.Single().sourceId);

        var file = Path.Combine(directory, "ComboKnowledge.v1.json");
        var damaged = JArray.Parse(File.ReadAllText(file));
        damaged[0]["parts"][0]["products"] = JArray.Parse("[[-1,-1]]");
        File.WriteAllText(file, damaged.ToString());
        Assert.AreEqual(1, LoadKnowledge(directory, graph).Count);
        var repair = graph.CompileComponents(graph.Discover(new[] { 1 }, null, null, depth: 1));
        store.Invoke(null, new object[] { directory, repair, CancellationToken.None });
        Assert.AreEqual(2, LoadKnowledge(directory, graph).Count);
        File.WriteAllText(file, "[{");
        Assert.Zero(LoadKnowledge(directory, graph).Count);
        store.Invoke(null, new object[] { directory, repair, CancellationToken.None });
        Assert.AreEqual(1, LoadKnowledge(directory, graph).Count);
    }

    private static void LogOpeningDigest(string phase, string[] routes)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", routes));
        Debug.Log("Opening parity " + phase + " " + System.BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", ""));
    }

    private static string[] ComboRoutes(Task task)
    {
        var hints = (System.Collections.IList)task.GetType().GetProperty("Result").GetValue(task);
        Assert.IsNotEmpty(hints);
        return hints.Cast<object>().Select(hint =>
        {
            object ReadField(string name) => hint.GetType()
                .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hint);
            return JsonConvert.SerializeObject(new
            {
                moves = ReadField("moves"),
                field = ((IEnumerable<CardsDB.CardInfo>)ReadField("field")).Select(card => card.id),
                hand = ReadField("hand"), summons = ReadField("summons"), disruptions = ReadField("disruptions"),
                actions = ReadField("actions"), damage = ReadField("damage"), power = ReadField("power"),
                grave = ReadField("grave"), monsters = ReadField("monsters"), layout = ReadField("layout")
            });
        }).ToArray();
    }

    static void CheckPortableMonsters(DeckCatalog catalog)
    {
        const int raye = 26077387;
        var deck = new JObject
        {
            ["main"] = new JArray(new JObject { ["id"] = raye, ["copies"] = 1 },
                Edited("LIGHT", "Dragon"), Edited("WATER", "Machine")),
            ["extra"] = new JArray()
        };
        JObject Edited(string attribute, string race) => new JObject
        {
            ["id"] = raye, ["copies"] = 1, ["uuid"] = System.Guid.NewGuid().ToString("D"),
            ["overrides"] = new JObject { ["attribute"] = attribute, ["race"] = race }
        };
        var draft = catalog.Preview(deck.ToString());
        var json = draft.Json();
        Assert.AreEqual(3, draft.Main);
        var original = catalog.AllCards.Single(c => c.id == raye);
        Assert.IsFalse(draft.CanAdd(original));
        Assert.AreEqual(CardAttribute.DARK, original.attribute);
        Assert.AreEqual("Warrior", original.race);
        var slots = (JArray)JObject.Parse(json)["main"];
        Assert.IsTrue(slots.All(slot => (int)slot["id"] == raye));
        Assert.AreEqual(2, slots.Count(slot => slot["uuid"] != null));
        Assert.AreEqual(json, catalog.Preview(json).Json());
        var cards = catalog.FromJson(json).data.Where(c => c.copies > 0).OrderBy(c => c.attribute).ToArray();
        Assert.AreEqual(3, cards.Length);
        Assert.AreEqual(3, cards.Select(c => c.id).Distinct().Count());
        OcgLibrary.InitializeDefault(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Data"));
        using var duel = OcgDuel.Create(492);
        for (int i = 0; i < cards.Length; ++i)
        {
            Assert.IsTrue(OcgDuelHost.Supports((uint)cards[i].id));
            duel.AddCard((uint)cards[i].id, 0, 0, OcgLocation.MZone, i, OcgPosition.FaceUpAttack);
        }
        var board = new OcgBoard();
        board.Read(duel);
        for (int i = 0; i < cards.Length; ++i)
        {
            var actual = board.Players[0].MZone[i];
            Assert.AreEqual((uint)cards[i].id, actual.Code);
            Assert.AreEqual(1500, actual.Attack);
            Assert.AreEqual(new uint[] { 32, 2, 16 }[i], actual.Attribute);
            Assert.AreNotEqual(0u, actual.Race & new uint[] { 1, 32, 8192 }[i]);
        }
    }

    static void CheckPlayerCard(DeckCatalog catalog)
    {
        var player = catalog.AllCards.Single(c => c.id == DeckCatalog.PlayerCardId);
        Assert.AreEqual("Normal Monster", player.type);
        var draft = new DuelDecks.Draft { Ruleset = DuelDecks.Ruleset.NoRules };
        Assert.IsTrue(draft.Add(player));
        Assert.IsFalse(draft.CanAdd(player));
        var entry = (JObject)JObject.Parse(draft.Json())["main"][0];
        Assert.AreEqual(9990, (int)entry["id"]);
        Assert.AreEqual(2, entry.Count, "Player details must stay out of portable decks.");
        Assert.Throws<JsonSerializationException>(() =>
            catalog.FromJson(@"{""main"":[{""id"":9990,""copies"":1}],""extra"":[],""side"":[{""id"":9990,""copies"":1}]}"));
        var instance = new CardInstance(9990);
        instance.overrides.attribute = "LIGHT";
        instance.overrides.race = "Dragon";
        instance.overrides.atk = 0;
        instance.overrides.def = 9999;
        instance.overrides.level = 12;
        instance.overrides.tuner = true;
        var saved = JObject.FromObject(instance);
        Assert.IsNull(saved["uuid"]);
        var loaded = saved.ToObject<CardInstance>();
        Assert.AreEqual(9990, loaded.baseCardId);
        Assert.AreEqual("Dragon", loaded.overrides.race);
        Assert.AreEqual("LIGHT", loaded.overrides.attribute);
        Assert.AreEqual(0, loaded.overrides.atk);
        Assert.AreEqual(9999, loaded.overrides.def);
        Assert.AreEqual(12, loaded.overrides.level);
        Assert.IsTrue(loaded.overrides.tuner.Value);
        Assert.AreEqual("Warrior", player.race);
    }

    [Test]
    public void PlayerAndPortableCards()
    {
        var tournament = DuelCatalog.Current;
        CheckPlayerCard(tournament);
        CardConflictChecks.Run(copy => RunDeckScreen((builder, draft) =>
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(scr_Menu_DuelCanvas);
            var page = type.GetField("builderPage", flags);
            page.SetValue(builder, System.Enum.Parse(page.FieldType, "Deck"));
            type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);
            var side = builder.sidebarSection;
            side.builderDetailsContent.gameObject.SetActive(true);
            var info = builder.infoSection;
            var usage = CardConflicts.GetUsage(copy.id);
            Assert.IsNotEmpty(usage.Decks);
            Assert.IsTrue(draft.Add(copy));
            void Draw(CardsDB.CardInfo card) =>
                type.GetMethod("DrawCopyActions", flags).Invoke(builder, new object[] { card });
            var original = tournament.AllCards.Single(c => c.id == CustomCards.BaseId(copy.id));
            foreach (bool initial in new[] { false, true })
            {
                side.deleteCopy.gameObject.SetActive(initial);
                Draw(copy);
                Assert.IsTrue(side.deleteCopy.gameObject.activeInHierarchy);
                var hint = side.deleteCopy.GetCustomTooltip();
                StringAssert.Contains("替换为原卡", hint);
                StringAssert.Contains("当前草稿「Original」× 1", hint);
                foreach (var deck in usage.Decks)
                    StringAssert.Contains(deck.name + (deck.copies == 0 ? "（仅引用）" : " × " + deck.copies), hint);
                side.deleteCopy.OnPointerClick(new PointerEventData(null) { pointerId = -1 });
                Assert.IsTrue(info.namePaneRoot.gameObject.activeInHierarchy);
                Assert.IsFalse(info.copyNameInput.gameObject.activeSelf);
                Assert.IsFalse(info.cardStatsRoot.gameObject.activeSelf);
                Assert.IsFalse(info.firstChoice.gameObject.activeSelf);
                StringAssert.Contains("替换为原卡", info.confirmNameButton.GetCustomTooltip());
                info.closeNameButton.OnPointerClick(new PointerEventData(null) { pointerId = -1 });
                Assert.IsFalse(info.namePaneRoot.gameObject.activeSelf);
                Assert.AreEqual(1, draft.Count(copy.id));
                Assert.AreSame(usage, CardConflicts.GetUsage(copy.id));
                Draw(original);
                Assert.IsFalse(side.deleteCopy.gameObject.activeSelf);
                Draw(tournament.AllCards.Single(c => c.id == DeckCatalog.PlayerCardId));
                Assert.IsFalse(side.deleteCopy.gameObject.activeSelf);
            }
            Assert.IsTrue(draft.Remove(copy.id));
            var alternative = new DuelDecks.Goal();
            alternative.Placements.Add(new DuelDecks.Requirement { CardId = copy.id });
            var goal = new DuelDecks.Goal();
            goal.Alternatives.Add(alternative);
            draft.Goals.Add(goal);
            Draw(copy);
            StringAssert.Contains("当前草稿（仅引用）", side.deleteCopy.GetCustomTooltip());
            draft.Goals.Clear();

            // Exercise confirmation with an independent copy in the temporary library.
            // Suppress the campaign redraw on this EditMode host.
            type.GetField("rendering", flags).SetValue(builder, true);
            var extra = CardConflicts.CreateCopy(original.id, new CardOverrides { atk = 2010 });
            Assert.IsTrue(draft.Add(extra));
            draft.SetArt(extra.id, 0, false, "custom-art");
            Draw(original);
            side.addCopy.OnPointerClick(new PointerEventData(null) { pointerId = -1 });
            Assert.AreEqual(1, draft.Count(original.id));
            Draw(extra);
            side.deleteCopy.OnPointerClick(new PointerEventData(null) { pointerId = -1 });
            info.confirmNameButton.OnPointerClick(new PointerEventData(null) { pointerId = -1 });
            Assert.IsFalse(info.namePaneRoot.gameObject.activeSelf);
            Assert.IsNull(CardConflicts.GetUsage(extra.id));
            var merged = (DuelDecks.Draft)type.GetField("draft", flags).GetValue(builder);
            Assert.AreEqual(2, merged.Count(original.id));
            Assert.AreEqual(0, merged.Count(extra.id));
            type.GetMethod("UndoDeckEdit", flags).Invoke(builder, null);
            Assert.AreEqual(1, merged.Count(original.id));
            Assert.AreEqual("custom-art", merged.Art(original.id, 0, false));
        }));
        CheckPortableMonsters(tournament);
        CheckStatRestrictions(tournament);
        RunDeckScreen((builder, _) => CheckSplitCatalog(builder, tournament));
        OcgEraGenericChecks.DuelistMonsterRowsAreLocalAndReplayable();
        OcgEraGenericChecks.PortableMonsterRowsKeepEffectsAndIndependentStats();
        OcgEraGenericChecks.Card79672RequiresAnEligibleDuelistAndUsesTheirAttack();
        new DuelCanvasPrefabChecks().DuelPrefabsHaveCleanScriptsWiredFieldsAndUniqueOptionIds();
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scenes/GameLoop/Duel/Canvas_DeckBuilder.prefab");
        var builder = Object.Instantiate(prefab).GetComponent<scr_Menu_DeckBuilder>();
        try
        {
            var info = builder.infoSection;
            Assert.IsNotNull(builder.resolveCardConflicts);
            Assert.IsNotNull(builder.GetComponentInChildren<initScript_DeckBuilderSidebar>(true).editCard);
            foreach (bool initial in new[] { true, false })
            {
                foreach (var dropdown in new[] { info.firstChoice, info.secondChoice, info.cardTunerChoice })
                {
                    Assert.IsNotNull(dropdown.template);
                    Assert.IsNotNull(dropdown.template.GetComponentInChildren<UnityEngine.UI.Toggle>(true));
                    dropdown.gameObject.SetActive(initial);
                    dropdown.template.gameObject.SetActive(initial);
                }
                info.namePaneRoot.gameObject.SetActive(initial);
                builder.PrepareInitialVisibility();
                Assert.IsFalse(info.namePaneRoot.gameObject.activeSelf);
                Assert.IsFalse(info.firstChoice.template.gameObject.activeSelf);
                Assert.IsFalse(info.secondChoice.template.gameObject.activeSelf);
                Assert.IsFalse(info.cardTunerChoice.template.gameObject.activeSelf);
                foreach (var mode in new[] { 1, 2, 0, 2, 1 })
                {
                    info.ShowChoices(mode != 0, mode == 2);
                    Assert.AreEqual(mode != 0, info.firstChoice.gameObject.activeSelf);
                    Assert.AreEqual(mode != 0, info.secondChoice.gameObject.activeSelf);
                    Assert.AreEqual(mode == 2, info.splitVariants.gameObject.activeSelf);
                    Assert.AreEqual(mode == 0, info.copyNameInput.gameObject.activeSelf);
                    Assert.AreEqual(mode == 1, info.cardStatsRoot.gameObject.activeSelf);
                    Assert.AreEqual(mode == 1, info.cardTunerChoice.gameObject.activeSelf);
                    foreach (var input in new[] { info.cardAtkInput, info.cardDefInput, info.cardLevelInput })
                    {
                        Assert.AreEqual(mode == 1, input.gameObject.activeSelf);
                        Assert.IsNotNull(input.placeholder);
                        Assert.IsNotNull(input.textComponent);
                    }
                }
            }
        }
        finally { Object.DestroyImmediate(builder.gameObject); }
    }

    static void CheckStatRestrictions(DeckCatalog catalog)
    {
        var link = catalog.AllCards.First(c => c.type == "Link Monster");
        var xyz = catalog.AllCards.First(c => c.type == "XYZ Monster");
        void Invalid(int id, string field, JToken value)
        {
            var entry = new JObject { ["id"] = id, ["copies"] = 1, ["uuid"] = System.Guid.NewGuid().ToString(),
                ["overrides"] = new JObject { [field] = value } };
            var deck = new JObject { ["main"] = new JArray(), ["extra"] = new JArray() };
            ((JArray)deck[id == 26077387 ? "main" : "extra"]).Add(entry);
            Assert.Throws<JsonSerializationException>(() => catalog.Preview(deck.ToString()), field);
        }
        foreach (var card in new[] { link, xyz })
        {
            Invalid(card.id, "level", 3);
            Invalid(card.id, "tuner", true);
        }
        Invalid(link.id, "def", 0);
        Invalid(26077387, "level", 0);
        Invalid(26077387, "level", 13);
        Invalid(26077387, "atk", 10000);
        Invalid(26077387, "def", -1);
        Invalid(26077387, "atk", "1500");
        Invalid(26077387, "tuner", 1);
    }

    static void CheckSplitCatalog(scr_Menu_DeckBuilder builder, DeckCatalog catalog)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(scr_Menu_DuelCanvas);
        type.GetField("cardPage", flags).SetValue(builder, builder.gameObject);
        var page = type.GetField("builderPage", flags);
        page.SetValue(builder, System.Enum.Parse(page.FieldType, "Deck"));
        type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);
        var ed = builder.editorSection;
        var custom = ed.customCatalog;
        var regular = ed.regularCatalog;
        Assert.AreSame(ed.catalogContent, custom.parent);
        Assert.AreSame(ed.catalogContent, regular.parent);
        Assert.AreEqual(0, custom.GetSiblingIndex());
        Assert.AreEqual(1, regular.GetSiblingIndex());
        foreach (var rect in new[] { custom, regular })
        {
            Assert.IsNotNull(rect.GetComponent<Canvas>());
            Assert.IsNotNull(rect.GetComponent<UnityEngine.UI.GraphicRaycaster>());
        }
        var player = catalog.AllCards.Single(c => c.id == 9990);
        var original = catalog.AllCards.Single(c => c.id == 26077387);
        var edited = catalog.FromJson(@"{""main"":[{""id"":26077387,""copies"":1,
            ""uuid"":""ccd44a16-74d2-433c-8f22-6aa0c63f0275"",""overrides"":{""race"":""Dragon""}}],""extra"":[]}")
            .data.Single(c => c.copies > 0);
        var filters = (System.Collections.IDictionary)type.GetField("conditions", flags).GetValue(builder);
        filters.Add(System.Enum.Parse(type.GetNestedType("CardFilter", BindingFlags.NonPublic), "Series"),
            new HashSet<string>(catalog.Fields.Members(original.id)));
        Assert.IsTrue((bool)type.GetMethod("MatchesCardFilters", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { edited, catalog, filters }));
        filters.Clear();
        var bind = type.GetMethod("BindBuilderGrid", flags);
        void Bind(params CardsDB.CardInfo[] cards) =>
            bind.Invoke(builder, new object[] { cards.ToList(), true, true });
        // The EditMode host has no screen layout pass. Size the column using the
        // prefab's reference canvas, then lay out its nested viewport.
        var column = (RectTransform)ed.catalogPane.parent.parent;
        var reference = builder.GetComponent<UnityEngine.UI.CanvasScaler>().referenceResolution;
        column.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, reference.x * (column.anchorMax.x - column.anchorMin.x));
        column.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, reference.y);
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(column);
        Assert.Greater(ed.catalogPane.rect.width, 0);
        Assert.Greater(ed.catalogPane.rect.height, 0);
        foreach (bool initial in new[] { false, true })
        {
            custom.gameObject.SetActive(initial);
            regular.gameObject.SetActive(initial);
            Bind(original, edited, player);
            var section = type.GetField("customGrid", flags).GetValue(builder);
            CollectionAssert.AreEqual(new[] { player, edited },
                (List<CardsDB.CardInfo>)section.GetType().GetField("cards", flags).GetValue(section));
            Assert.IsTrue(custom.gameObject.activeInHierarchy && regular.gameObject.activeInHierarchy);
            Assert.AreEqual(custom.rect.height + regular.rect.height, ed.catalogContent.rect.height, 0.1f);
            Assert.AreEqual(-custom.rect.height, regular.anchoredPosition.y, 0.1f);
            Bind(original);
            Assert.IsFalse(custom.gameObject.activeSelf);
            Assert.AreEqual(0, regular.anchoredPosition.y, 0.1f);
            Bind(player);
            Assert.IsFalse(regular.gameObject.activeSelf);
            Assert.AreEqual(custom.rect.height, ed.catalogContent.rect.height, 0.1f);
        }
        Bind(Enumerable.Repeat(edited, 300).Append(original).ToArray());
        Assert.Less(custom.childCount, 300);
        ed.catalogContent.anchoredPosition = Vector2.up * (ed.catalogContent.rect.height - ed.catalogPane.rect.height);
        type.GetMethod("UpdateBuilderGrid", flags).Invoke(builder, null);
        Assert.IsTrue(regular.GetChild(0).gameObject.activeInHierarchy);
        Assert.Less(custom.childCount, 300);
        Bind(player);
        Assert.AreEqual(0, ed.catalogContent.anchoredPosition.y, 0.1f);
        CheckPortraitFrame(custom.GetComponentInChildren<DuelCardView>(true), builder.sidebarSection);
        var open = type.GetMethod("OpenCardEditor", flags);
        var close = type.GetMethod("CloseCopyName", flags);
        var info = builder.infoSection;
        foreach (var monster in new[] { catalog.AllCards.First(c => c.type == "Link Monster"),
            catalog.AllCards.First(c => c.type == "XYZ Monster"), edited, original })
        {
            open.Invoke(builder, new object[] { monster });
            Assert.IsTrue(info.cardAtkInput.interactable);
            Assert.AreEqual(monster.type != "Link Monster", info.cardDefInput.interactable);
            Assert.AreEqual(monster == edited || monster == original, info.cardLevelInput.interactable);
            Assert.AreEqual(info.cardLevelInput.interactable, info.cardTunerChoice.interactable);
            Assert.AreEqual(3, info.cardTunerChoice.options.Count);
            Assert.IsEmpty(info.cardAtkInput.text);
            info.cardAtkInput.SetTextWithoutNotify("1111");
            close.Invoke(builder, null);
        }
    }

    static void CheckPortraitFrame(DuelCardView tile, initScript_DeckBuilderSidebar sidebar)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(DuelCardView);
        var image = new PortraitManager.CharaPortrait_Image
        {
            portrait_offset_x = 24, portrait_offset_y = -200, portrait_offset_size = .9f
        };
        var texture = new Texture2D(96, 192);
        var sprite = Sprite.Create(texture, new Rect(0, 0, 96, 192), Vector2.one * .5f);
        void Check(DuelCardView view, RectTransform picture)
        {
            var frame = ((UnityEngine.UI.Image)type.GetField("art", flags).GetValue(view)).rectTransform;
            Assert.AreEqual(new Vector2(480, 767), frame.rect.size);
            Assert.IsTrue(frame.GetComponent<UnityEngine.UI.RectMask2D>().enabled);
            Assert.IsTrue(picture.IsChildOf(frame));
            Assert.AreEqual(new Vector2(24, -200), picture.anchoredPosition);
            Assert.AreEqual(.9f, picture.localScale.x, .001f);
            var available = ((RectTransform)frame.parent).rect.size;
            var scale = Mathf.Min(available.x / 480, available.y / 767);
            Assert.Greater(scale, 0);
            Assert.AreEqual(scale, frame.localScale.x, .001f);
            Assert.AreEqual(scale, frame.localScale.y, .001f);
        }
        try
        {
            var still = (UnityEngine.UI.Image)type.GetField("portraitStill", flags).GetValue(tile);
            var native = new Vector2(640, 1280);
            type.GetMethod("SetPortraitStill", flags).Invoke(tile, new object[] { sprite, image, native });
            Assert.AreEqual(native, still.rectTransform.sizeDelta);
            Check(tile, still.rectTransform);
            ((RectTransform)tile.transform).sizeDelta *= 2;
            type.GetMethod("OnRectTransformDimensionsChange", flags).Invoke(tile, null);
            Check(tile, still.rectTransform);
            type.GetMethod("SetArt", flags).Invoke(tile, new object[] { sprite, false });
            Assert.IsFalse(still.gameObject.activeSelf);
            Assert.IsFalse(still.transform.parent.GetComponent<UnityEngine.UI.RectMask2D>().enabled);
            Assert.AreEqual(Vector3.one, still.transform.parent.localScale);
            Assert.IsTrue(still.transform.parent.GetComponent<UnityEngine.UI.AspectRatioFitter>().enabled);

            var box = sidebar.SidebarPortrait;
            var large = sidebar.sidebarCard.View;
            // This EditMode host has no screen layout pass for the sidebar.
            var largeRect = (RectTransform)large.transform;
            largeRect.GetComponent<UnityEngine.UI.AspectRatioFitter>().enabled = false;
            largeRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 274);
            largeRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 400);
            typeof(scr_CharPortraitBox).GetMethod("Awake", flags).Invoke(box, null);
            typeof(scr_CharPortraitBox).GetField("deckPreview", flags).SetValue(box, large);
            box.picture.sprite = sprite;
            box.UpdateAnchor(image);
            Check(large, box.picture.rectTransform);
            Assert.IsFalse(box.picture_fitter.enabled);
            image.portrait_offset_x = image.portrait_offset_y = image.portrait_offset_size = 0;
            box.UpdateAnchor(image);
            Assert.IsTrue(box.picture_fitter.enabled);
        }
        finally
        {
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }
    }

    sealed class PackRoll : System.Random
    {
        readonly int roll;
        public PackRoll(int roll) => this.roll = roll;
        public override int Next(int maxValue) => maxValue == 1000 ? roll : 0;
    }

    [Test]
    public void CardPackRosterAndOdds()
    {
        var home = Directory.GetParent(Application.dataPath).FullName;
        var dir = Path.Combine(home, "Mods", "OcgScripts", "Presets", "CardPacks");
        var rules = JsonConvert.DeserializeObject<CardPacks.Definitions>(File.ReadAllText(Path.Combine(dir, "rules.json")));
        var raw = new[] { "common", "rare", "super", "ultra", "ultimate", "secret", "prismaticsecret" };
        var prints = raw.Select((r,i) => new CardPacks.Printing { id = r, cardId = i + 1, rarity = r }).ToArray();
        var sample = new CardPacks.Product { id = "test", printings = prints };
        var packs = new CardPacks(new[] { rules, new CardPacks.Definitions { products = new[] { sample } } });
        var roster = new HashSet<int>();
        CardPacks.Pool Current() => packs.Available("test", id => roster.Contains(id) ? id : 0);
        var empty = Current();
        Assert.IsFalse(empty.CanOpen);
        Assert.Throws<System.InvalidOperationException>(() => empty.Open(new System.Random(1)));
        roster.Add(3);
        Assert.AreEqual(5, Current().Size);
        Assert.IsTrue(Current().Chances().All(c => c.tier.id == "SR" && c.probability == 1));
        Assert.IsTrue(Current().Open(new PackRoll(0)).All(p => p.CardId == 3), "No lower tier, use the lowest available.");
        roster.Add(1);
        Assert.AreEqual(0.70, Current().Chances().Single(c => c.count == 1 && c.tier.id == "N").probability, 0.00001);
        Assert.AreEqual(1, Current().Open(new PackRoll(699))[4].CardId, "Rare can fall to Normal.");
        Assert.AreEqual(3, Current().Open(new PackRoll(999))[4].CardId, "Skip missing tiers downward.");
        roster.Add(2);
        Assert.AreEqual(2, Current().Open(new PackRoll(699))[4].CardId, "Newly implemented card joins original pack.");
        roster.UnionWith(Enumerable.Range(1, 7));
        var full = Current();
        int[] first = new int[7], last = new int[7];
        for (int i = 0; i < 1000; i++)
        {
            var pulls = full.Open(new PackRoll(i));
            Assert.AreEqual(5, pulls.Length);
            Assert.IsTrue(pulls.Take(4).All(p => p.CardId == pulls[0].CardId));
            first[pulls[0].CardId - 1]++;
            last[pulls[4].CardId - 1]++;
        }
        CollectionAssert.AreEqual(new[] {750,220,30,0,0,0,0}, first);
        CollectionAssert.AreEqual(new[] {0,700,200,70,20,9,1}, last);
        CollectionAssert.AreEqual(new[] {2,5,10,20,35,50,100}, raw.Select(r => packs.Rarity(r).spiritPercent));
        CollectionAssert.AreEqual(full.Open(new System.Random(42)), full.Open(new System.Random(42)));
        var bad = new CardPacks.Definitions { products = new[] { sample } };
        Assert.Throws<InvalidDataException>(() => new CardPacks(new[] { rules, bad, bad }));
        rules.templates["standard"][0].weights["N"] = 0;
        Assert.Throws<InvalidDataException>(() => new CardPacks(new[] { rules, bad }));

        var installed = CardPacks.Load(new[] { dir });
        var product = installed.Containing(26077387).Single(p => p.prefix == "DBDS-JP");
        Assert.AreEqual(200, product.price);
        Assert.AreEqual(300, installed.Products.Single(p => p.prefix == "SLF1-JP").price);
        Assert.AreEqual(500, installed.Products.Single(p => p.prefix == "QCAC-JP").price);
        var raye = product.printings.Where(p => p.number == "DBDS-JP029").ToArray();
        CollectionAssert.AreEquivalent(new[] { "common", "commonparallel" }, raye.Select(p => p.rarity));
        Assert.IsTrue(raye.All(p => p.cardId == 26077387));
        Assert.AreEqual(2, installed.Available(product.id, id => id == 26077387 ? id : 0).PrintingCount);
        OcgLibrary.InitializeDefault(Path.Combine(home, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(home, "Mods", "OcgScripts", "Cards", "OCG", "SkyStriker.json")));
        var available = installed.Available(product.id, DuelCatalog.Current);
        Assert.GreaterOrEqual(available.PrintingCount, 2);
        Assert.IsTrue(available.Open(new System.Random(11)).All(p => OcgDuelHost.Supports((uint)p.CardId)));
    }

    [Test]
    public void CardCatalogRoundTripAndTargetSelection()
    {
        var tournament = DuelCatalog.Current;
        var ocg = tournament.FromJson(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "SkyStriker.json")));
        // Validate the live catalog here. Lua effects are covered by the OCG engine suites.
        DuelNameChecks.Run();
        DuelDeckChecks.Run();
        EraSaveChecks.CheckArtwork();
        CardFieldRegistryAndCustomEffects();
        CardFieldCatalogRelationships();
        ArchetypeDeckChecks.CheckPresets();
        EraCatalogChecks.Run();
        EraActorChecks.Run();
        CardPackRosterAndOdds();
        CardShopChecks.Run();
        CardWorkshopChecks.Run();
        DeckOwnershipChecks.Run();
        MonsterMergeChecks.Run(tournament);
        CollectionIntegrationChecks.Run(tournament);
        var eraEvents = new EraEventChecks();
        eraEvents.UnboundInteractionDoesNotStartOrSignalCompletion();
        eraEvents.RemotePairIsScopedToActiveDuelRequest();
        eraEvents.EventHasOneValidatedRequestAndBothOutcomePaths();
        OCGDeckChecks.CheckPresets(tournament, ocg);
        var legacy = CardsDB.LoadJson(Read("cardsData.json"));
        Assert.AreEqual(23, legacy.data.Count);
        Assert.AreEqual("Albion the Branded Dragon", legacy.GetDefinition(87746184).name);
        var copy = CardsDB.LoadJson(legacy.ToJson());
        foreach (var card in legacy.data)
        {
            var other = copy.GetDefinition(card.id);
            Assert.AreEqual(card.desc, other.desc);
            Assert.IsEmpty(other.effects);
            Assert.IsTrue(JToken.DeepEquals(card.card_sets, other.card_sets));
            if (card.type == "Spell Card") Assert.AreEqual(CardAttribute.None, other.attribute);
        }

        string example = Read("CardExamples.json");
        var first = CardsDB.LoadJson(example);
        string saved = first.ToJson();
        StringAssert.DoesNotContain("Assembly-CSharp", saved);
        StringAssert.DoesNotContain("CandidateIds", saved);
        var db = CardsDB.LoadJson(saved);
        var effects = db.GetDefinition(900001).effects;
        Assert.IsInstanceOf<MoveCards>(effects[0]);
        Assert.IsInstanceOf<MoveSelf>(effects[1]);
        CollectionAssert.AreEqual(new[] { 900002 }, effects[0].CandidateIds);
        CollectionAssert.AreEqual(new[] { 900001 }, effects[1].CandidateIds);
        var position = new CardPosition(db);
        int source = position.Add(900001, CardZone.Graveyard);
        int twin = position.Add(900001, CardZone.Graveyard);
        int target = position.Add(900002, CardZone.Deck);
        int otherCopy = position.Add(900002, CardZone.Hand);
        int unrelated = position.Add(900003, CardZone.Deck);
        Assert.IsFalse(first.GetDefinition(900001).effects[0].CanSelect(position, source, target));
        var slots = new List<int> { -1 };
        effects[0].CollectTargets(position, source, slots);
        CollectionAssert.AreEqual(new[] { target }, slots);
        Assert.IsFalse(effects[0].CanSelect(position, otherCopy, target));
        Assert.IsFalse(effects[0].TryApply(position, source, new[] { unrelated }));
        Assert.IsTrue(effects[0].TryApply(position, source, slots));
        Assert.AreEqual(CardZone.Hand, position.Zone(target));
        Assert.IsFalse(effects[0].TryApply(position, source, slots));
        Assert.IsFalse(effects[1].TryApply(position, source, new[] { twin }));
        Assert.IsTrue(effects[1].TryApply(position, source, new[] { source }));
        Assert.AreEqual(CardZone.Graveyard, position.Zone(twin));
        Assert.AreEqual(CardZone.Hand, position.Zone(source));

        var pairJson = JObject.Parse(example);
        pairJson["data"][0]["effects"][0]["count"] = 2;
        var pairs = CardsDB.LoadJson(pairJson.ToString());
        var pair = pairs.GetDefinition(900001).effects[0];
        var state = new CardPosition(pairs);
        int origin = state.Add(900001, CardZone.Monster);
        int a = state.Add(900002, CardZone.Deck);
        int b = state.Add(900002, CardZone.Deck);
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a }));
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a, a }));
        Assert.IsFalse(pair.TryApply(state, origin, new[] { a, -1 }));
        Assert.AreEqual(CardZone.Deck, state.Zone(a));
        Assert.IsTrue(pair.TryApply(state, origin, new[] { a, b }));
        Assert.AreEqual(CardZone.Hand, state.Zone(a));
        Assert.AreEqual(CardZone.Hand, state.Zone(b));

        foreach (string invalid in new[] {
            example.Replace("MoveSelf", "UnknownEffect"),
            example.Replace("MoveCards", "System.IO.FileInfo, mscorlib"),
            example.Replace("MoveSelf", "MoveSelf, Assembly-CSharp"),
            example.Replace("900003", "900002"),
            example.Replace("900003", "900003.25"),
            example.Replace("\"gather\"", "123"),
            example.Replace("\"filter\":", "\"count\": 1.5, \"filter\":"),
            example.Replace("\"filter\":", "\"count\": null, \"filter\":"),
            example.Replace("\"filter\":", "\"excludeSelf\": 1, \"filter\":"),
            example.Replace("\"maxLevel\": 3", "\"cardId\": 900002.1"),
            example.Replace("return", "gather"),
            example.Replace("maxLevel", "unknownField"),
            example.Replace("maxLevel", "cardId"),
            example.Replace("Graveyard", "NoZone"),
            example.Replace("Graveyard", "Attached"),
            example.Replace("Graveyard", "Deck, Hand"),
            example.Replace("WIND", "WATER, FIRE"),
            example.Replace("Graveyard", "Hand"),
            example.Replace("\"maxLevel\": 3", "\"minLevel\": 4, \"maxLevel\": 3"),
            example.Replace("\"filter\":", "\"count\": 0, \"filter\":")
        })
            Assert.Catch<JsonException>(() => CardsDB.LoadJson(invalid), invalid);
    }
}
