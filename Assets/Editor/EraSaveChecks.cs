using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Vector2 = UnityEngine.Vector2;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;

public static class EraSaveChecks
{
    static UnityEngine.GameObject LoadDuelCanvas(string page)
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(
            "Assets/Scenes/GameLoop/Duel/" + page + ".prefab");
        Assert.IsNotNull(prefab, page);
        return prefab;
    }

    static void CheckPreviewHoverRestore()
    {
        var parent = new UnityEngine.GameObject("PreviewMain", typeof(UnityEngine.RectTransform), typeof(OpeningHandLayout));
        try
        {
            var layout = parent.GetComponent<OpeningHandLayout>();
            var cards = new UnityEngine.RectTransform[3];
            for (int i = 0; i < cards.Length; i++)
            {
                cards[i] = new UnityEngine.GameObject("CardTile", typeof(UnityEngine.RectTransform))
                    .GetComponent<UnityEngine.RectTransform>();
                cards[i].SetParent(parent.transform, false);
                cards[i].sizeDelta = new Vector2(80, 100);
            }
            layout.CalculateLayoutInputHorizontal();
            for (int i = 0; i < 2; i++)
            {
                Assert.AreSame(cards[i + 1], layout.Reveal(cards[i]));
                parent.SetActive(false);
                // CardPointer.OnDisable reports the hover exit while the parent is inactive.
                layout.Restore(cards[i]);
                Assert.AreEqual(2, cards[i].GetSiblingIndex(), "Do not reorder a closing preview");
                parent.SetActive(true);
                layout.CalculateLayoutInputHorizontal();
                for (int j = 0; j < cards.Length; j++) Assert.AreSame(cards[j], parent.transform.GetChild(j));
            }
            Assert.AreSame(cards[1], layout.Reveal(cards[0]));
            layout.Restore(cards[0]);
            Assert.AreSame(cards[0], parent.transform.GetChild(0), "Ordinary pointer exit restores immediately");
        }
        finally { UnityEngine.Object.DestroyImmediate(parent); }
    }

    static void CheckPortraitSlots(scr_CharPortraitBox box)
    {
        foreach (var slot in new UnityEngine.Component[] { box.picture, box.picture_landscape,
            box.picture_landscape_group, box.spineLoader, box.webpPlayer, box.webpPlayer_landscape })
        {
            Assert.IsNotNull(slot, box.name);
            Assert.IsTrue(slot.transform.IsChildOf(box.transform), slot.name);
        }
        Assert.AreSame(box.picture.transform, box.picture_fitter.transform);
        Assert.IsFalse(box.picture_fitter.enabled);
        Assert.AreSame(box.webpPlayer.transform, box.webpPlayer.fitter.transform);
        Assert.IsFalse(box.webpPlayer.fitter.enabled);
        Assert.AreNotSame(box.webpPlayer, box.webpPlayer_landscape);
        Assert.AreNotSame(box.picture, box.picture_landscape);
        foreach (var player in new[] { box.webpPlayer, box.webpPlayer_landscape })
            Assert.AreSame(player.transform, player.target.transform);
        var landscape = box.picture_landscape_group.transform;
        Assert.IsTrue(box.picture_landscape.transform.IsChildOf(landscape));
        Assert.IsTrue(box.webpPlayer_landscape.transform.IsChildOf(landscape));
        Assert.IsTrue(PortraitManager.CharaPortrait_Image.BoxAcceptsLandscape(box));
        Assert.IsTrue(box.CanPlayAnimatedComposite(false));
        Assert.IsTrue(box.CanPlayAnimatedComposite(true));
        Assert.IsTrue(new PortraitManager.CharaPortrait_Image
            { image_orientation = PortraitManager.ImageOrientation.landscape }.isValidForBox(box));
        Assert.IsTrue(new PortraitManager.CharaPortrait_ImageSprite
            { image_orientation = PortraitManager.ImageOrientation.landscape }.isValidForBox(box));
    }

    static void CheckPortraitClear(scr_CharPortraitBox source)
    {
        var box = UnityEngine.Object.Instantiate(source);
        try
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            var show = typeof(scr_CharPortraitBox).GetMethod("ShowDuelPortrait", flags);
            var clear = typeof(scr_CharPortraitBox).GetMethod("ClearPortrait", flags);
            var begin = typeof(scr_CharPortraitBox).GetMethod("BeginDuelStill", flags);
            var image = new PortraitManager.CharaPortrait_Image();
            System.Action<int, UnityEngine.Sprite> RequestStill() =>
                (System.Action<int, UnityEngine.Sprite>)begin.Invoke(box, new object[] { image });
            var sprite = UnityEngine.Sprite.Create(UnityEngine.Texture2D.whiteTexture,
                new UnityEngine.Rect(0, 0, 1, 1), Vector2.one * 0.5f);
            try
            {
                // A slow first decode must not bring Raye back after switching to empty BOT.
                var delayed = RequestStill();
                show.Invoke(box, new object[] { null });
                delayed(2000, sprite);
                Assert.IsNull(box.picture.sprite);
                Assert.IsFalse(box.gameObject.activeSelf);

                RequestStill()(2000, sprite);
                Assert.IsTrue(box.gameObject.activeSelf);
                Assert.IsTrue(box.picture.gameObject.activeSelf);
                Assert.AreSame(sprite, box.picture.sprite);
                Assert.IsNull(box.Portrait);
                show.Invoke(box, new object[] { null });
                Assert.IsNull(box.picture.sprite);
            }
            finally { UnityEngine.Object.DestroyImmediate(sprite); }
            // An empty BOT and closing the page must each clear the previous occupant's visible slots.
            foreach (bool emptyBot in new[] { true, false })
            {
                show.Invoke(box, new object[] { new PortraitManager() });
                box.picture.gameObject.SetActive(true);
                box.picture_landscape_group.alpha = 1;
                box.webpPlayer.gameObject.SetActive(true);
                box.webpPlayer_landscape.gameObject.SetActive(true);
                if (emptyBot) show.Invoke(box, new object[] { null });
                else clear.Invoke(box, null);
                Assert.IsNull(box.Portrait);
                Assert.IsFalse(box.picture.gameObject.activeSelf);
                Assert.IsFalse(box.isShowingLandscape);
                Assert.IsFalse(box.webpPlayer.gameObject.activeSelf);
                Assert.IsFalse(box.webpPlayer_landscape.gameObject.activeSelf);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(box.gameObject); }
    }

    static void CheckDuelPortraits(scr_Menu_DuelSetup setup)
    {
        var portrait = LoadDuelCanvas("prefab_DuelistPortrait");
        var board = LoadDuelCanvas("Canvas_Duel").GetComponent<scr_Menu_DuelBoard>();
        Assert.AreEqual(0, board.matImage.transform.GetSiblingIndex());
        foreach (var menu in new scr_Menu_DuelCanvas[] { setup, board })
        {
            Assert.AreNotSame(menu.duelistLeft, menu.duelistRight);
            int layer = menu == setup ? 0 : 1;
            foreach (var box in new[] { menu.duelistLeft, menu.duelistRight })
            {
                Assert.IsNotNull(box, menu.name);
                Assert.AreSame(portrait, UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(box.gameObject));
                Assert.IsTrue(box.isDuelBox);
                Assert.IsFalse(box.isCombatBox);
                Assert.AreEqual(box == menu.duelistRight, box.InvertXAxis);
                var rect = (UnityEngine.RectTransform)box.transform;
                Assert.AreSame(menu.transform, rect.parent);
                Assert.AreSame(rect, box.spineLoader.parentRect);
                Assert.AreEqual(layer++, rect.GetSiblingIndex());
                Assert.Less(rect.anchorMin.x, rect.anchorMax.x);
                Assert.Less(rect.anchorMin.y, rect.anchorMax.y);
                if (box == menu.duelistLeft) Assert.LessOrEqual(rect.anchorMax.x, 0.5f);
                else Assert.GreaterOrEqual(rect.anchorMin.x, 0.5f);
                Assert.IsFalse(box.GetComponent<UnityEngine.CanvasGroup>().blocksRaycasts);
                foreach (var graphic in box.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                    Assert.IsFalse(graphic.raycastTarget, graphic.name);
                CheckPortraitSlots(box);
                CheckPortraitClear(box);
            }
        }

        // Inspect the saved scene in isolation without switching or saving the active scene.
        var texture = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.RenderTexture>("Assets/Scenes/CombatRT.renderTexture");
        Assert.IsNotNull(texture);
        var preview = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/GameLoop/Menu_Game.unity");
        try
        {
            var combat = preview.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<scr_Menu_Combat>(true)).Single();
            Assert.AreNotSame(combat.left, combat.right);
            foreach (var box in new[] { combat.left, combat.right })
            {
                Assert.IsNotNull(box);
                Assert.IsTrue(box.isCombatBox);
                Assert.IsFalse(box.isDuelBox);
                var canvas = box.GetComponentInParent<UnityEngine.Canvas>(true);
                var camera = canvas.rootCanvas.GetComponent<UnityEngine.Camera>();
                Assert.IsNotNull(camera);
                Assert.AreSame(texture, camera.targetTexture);
                Assert.AreEqual(UnityEngine.CameraClearFlags.SolidColor, camera.clearFlags);
                Assert.AreEqual(0f, camera.backgroundColor.a);
                Assert.AreEqual(UnityEngine.RenderMode.WorldSpace, canvas.renderMode);
                Assert.AreNotEqual(0, camera.cullingMask & (1 << box.gameObject.layer));
                var center = camera.WorldToViewportPoint(box.transform.TransformPoint(
                    ((UnityEngine.RectTransform)box.transform).rect.center));
                Assert.That(center.z, Is.InRange(camera.nearClipPlane, camera.farClipPlane));
                Assert.That(center.x, box == combat.left ? Is.InRange(0f, 0.49f) : Is.InRange(0.51f, 1f));
                Assert.That(center.y, Is.InRange(0f, 1f));
                CheckPortraitSlots(box);
                Assert.IsTrue(new PortraitManager.CharaPortrait_Spine().isValidForBox(box));
            }
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); }
    }

    [Test]
    public static void DuelNavigationKeepsReturnPrefabsAfterClosingCanvas()
    {
        var root = new UnityEngine.GameObject("Duel navigation check");
        root.SetActive(false);
        try
        {
            var setup = LoadDuelCanvas("Canvas_DuelSetup").GetComponent<scr_Menu_DuelSetup>();
            CheckDuelNavigation(setup, root.transform);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void CheckDuelNavigation(scr_Menu_DuelSetup setupPrefab, UnityEngine.Transform parent)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic;
        var type = typeof(scr_Menu_DuelCanvas);
        var configure = type.GetMethod("ConfigureNavigation", flags);
        var setup = type.GetField("prefab_Setup", flags);
        var board = type.GetField("prefab_Board", flags);
        var builder = type.GetField("prefab_Builder", flags);
        var builderPrefab = LoadDuelCanvas("Canvas_DeckBuilder").GetComponent<scr_Menu_DeckBuilder>();
        var boardPrefab = LoadDuelCanvas("Canvas_Duel").GetComponent<scr_Menu_DuelBoard>();
        Assert.AreSame(boardPrefab, board.GetValue(setupPrefab));
        Assert.AreSame(setupPrefab, setup.GetValue(builderPrefab));

        foreach (bool practice in new[] { true, false })
        {
            var menu = UnityEngine.Object.Instantiate(setupPrefab, parent, false);
            configure.Invoke(menu, new object[] { null, setupPrefab, practice });
            var source = (scr_Menu_DuelSetup)setup.GetValue(menu);
            UnityEngine.Object.DestroyImmediate(menu.gameObject);
            Assert.AreSame(setupPrefab, source, "The board must receive the asset, never the closed setup instance");

            var match = UnityEngine.Object.Instantiate((scr_Menu_DuelBoard)board.GetValue(source), parent, false);
            // Reproduce the missing return reference seen on surrender. Normal completion uses the same route.
            setup.SetValue(match, null);
            configure.Invoke(match, new object[] { null, source, practice });
            var destination = (scr_Menu_DuelSetup)setup.GetValue(match);
            Assert.AreSame(builderPrefab, builder.GetValue(match), "Test hands must still return to the builder");
            Assert.AreEqual(practice, type.GetField("practice", flags).GetValue(match));
            UnityEngine.Object.DestroyImmediate(match.gameObject);
            Assert.AreSame(setupPrefab, destination);
            var reopened = UnityEngine.Object.Instantiate(destination, parent, false);
            Assert.AreSame(boardPrefab, board.GetValue(reopened));
        }
    }

    internal static void CheckSetupControls()
    {
        CheckPreviewHoverRestore();
        var prefab = LoadDuelCanvas("Canvas_DuelSetup");
        CheckFixedControls(prefab);
        var setupMenu = prefab.GetComponent<scr_Menu_DuelSetup>();
        Assert.IsNotNull(setupMenu);
        CheckDuelPortraits(setupMenu);
        CollectionAssert.AreEqual(new[] { "era_duel_2000" }, setupMenu.settings.practiceBotBaseIDs,
            "Practice offers only Raye in addition to the empty BOT");
        Assert.IsNotNull(setupMenu.settings.rulesSelect.template);
        Assert.IsNotNull(setupMenu.settings.banlistSelect.template);
        var opponent = setupMenu.settings.opponentSelect;
        Assert.IsTrue(opponent != null && opponent.template != null, "settings.opponentSelect");
        Assert.IsTrue(opponent.transform.IsChildOf(setupMenu.settings.settingsRoot), "settings.opponentSelect");
        var difficulty = setupMenu.settings.difficultySelect;
        Assert.IsTrue(difficulty != null && difficulty.template != null, "settings.difficultySelect");
        Assert.IsTrue(difficulty.transform.IsChildOf(setupMenu.settings.settingsRoot), "settings.difficultySelect");
        Assert.AreNotSame(opponent, difficulty);
        Assert.AreNotSame(opponent.template, difficulty.template);
        Assert.IsTrue(difficulty.template.IsChildOf(difficulty.transform));
        var randomDeck = setupMenu.settings.randomDeckButton;
        Assert.IsNotNull(randomDeck);
        Assert.AreNotSame(setupMenu.seat1.selectDeckButton, randomDeck);
        Assert.AreSame(setupMenu.seat1.playerRow, randomDeck.transform.parent);

        var root = new UnityEngine.GameObject("Setup visibility check");
        root.SetActive(false);
        try
        {
            var menu = UnityEngine.Object.Instantiate(setupMenu, root.transform, false);
            var settings = menu.settings;
            var controls = new UnityEngine.Component[] { menu.setupPanel, settings.settingsRoot,
                settings.opponentSelect, settings.difficultySelect, menu.seat1.playerRow,
                menu.seat1.selectDeckButton, settings.randomDeckButton };
            foreach (bool active in new[] { false, true, false })
            {
                foreach (var control in controls) control.gameObject.SetActive(active);
                settings.opponentSelect.template.gameObject.SetActive(active);
                settings.difficultySelect.template.gameObject.SetActive(active);
                menu.PrepareInitialVisibility();
                foreach (var control in controls) Assert.IsTrue(control.gameObject.activeSelf, control.name);
                Assert.IsFalse(settings.opponentSelect.template.gameObject.activeSelf);
                Assert.IsFalse(settings.difficultySelect.template.gameObject.activeSelf);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void CheckFixedControls(UnityEngine.GameObject prefab)
    {
        var menu = prefab.GetComponent<scr_Menu_DuelCanvas>();
        Assert.IsNotNull(menu, prefab.name + " must carry a scr_Menu_DuelCanvas subclass on its root");
        var buttons = prefab.GetComponentsInChildren<scr_SelectableText>(true);
        Assert.IsNotEmpty(buttons, prefab.name);
        var ids = new HashSet<int>();
        foreach (var button in buttons)
        {
            // The nested picker shares the owning canvas's persistent button registry.
            Assert.Greater(button.optionID, 0, prefab.name + "/" + button.name + " must have a positive optionID");
            Assert.IsTrue(ids.Add(button.optionID), prefab.name + " duplicate optionID " + button.optionID + " on " + button.name);
            Assert.IsFalse(button.showOptionID, prefab.name + "/" + button.name);
            if (prefab.name == "Canvas_DeckBuilder" || prefab.name == "Canvas_DuelSetup")
                Assert.IsTrue(button.showBrackets, prefab.name + "/" + button.name);
        }
        if (prefab.name == "Canvas_DeckBuilder")
            CheckCardFilters(prefab);
    }

    static void CheckCardFilters(UnityEngine.GameObject prefab)
    {
        var builder = prefab.GetComponent<scr_Menu_DeckBuilder>();
        Assert.IsNotNull(builder);
        var filt = builder.filtersSection;
        Assert.IsNotNull(filt);
        var overlay = filt.overlayRoot;
        Assert.IsNotNull(overlay);
        var copy = builder.infoSection.namePaneRoot;
        Assert.AreSame(copy, prefab.transform.GetChild(prefab.transform.childCount - 1));
        Assert.AreSame(overlay, prefab.transform.GetChild(prefab.transform.childCount - 2));
        Assert.IsTrue(overlay.GetComponent<UnityEngine.UI.Image>().raycastTarget);
        var catalogArea = (UnityEngine.RectTransform)prefab.transform.Find("EditorPage/CatalogColumn");
        var main = (UnityEngine.RectTransform)prefab.transform.Find("EditorPage/DeckColumn");
        Assert.AreEqual(Vector2.zero, overlay.anchorMin);
        Assert.AreEqual(1f, overlay.anchorMax.y);
        Assert.That(overlay.anchorMax.x, Is.InRange(main.anchorMax.x, catalogArea.anchorMin.x));
        Assert.IsNull(prefab.transform.Find("MenuPane"));
        Assert.IsNull(prefab.transform.Find("ValuesPane"));
        Assert.IsNull(prefab.transform.Find("ValuesHeader"));
        Assert.IsNull(prefab.transform.Find("FiltersHeader"));
        Assert.AreSame(overlay.Find("FilterHeader"), filt.closeFiltersButton.transform.parent);
        Assert.IsNotNull(filt.overlayTitleLabel);
        var content = overlay.Find("FilterPane/FilterContent");
        Assert.IsNotNull(content);
        Assert.IsNotNull(content.parent.GetComponent<UnityEngine.EventSystems.IScrollHandler>());
        var catalog = DuelCatalog.Current;
        var type = typeof(scr_Menu_DuelCanvas);
        var filterType = type.GetNestedType("CardFilter", System.Reflection.BindingFlags.NonPublic);
        void CheckInput(UnityEngine.Transform host, string name)
        {
            Assert.AreEqual(name, host.name);
            Assert.IsTrue(host.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth,
                name + " must provide its width to the input");
        }
        int next = 0;
        var sections = new[] { "Type", "Race", "SpellTrap", "Attribute", "Ability", "Level", "Rank", "Link",
            "Arrow", "Attack", "Defense", "Gender", "Series" };
        CollectionAssert.AreEquivalent(sections, System.Enum.GetNames(filterType));
        foreach (string key in sections)
        {
            Assert.IsTrue(filt.TryGetSection(key, out var sec), key);
            string prefix = "Filter" + key;
            var heading = content.GetChild(next++);
            if (key == "Series")
            {
                Assert.AreEqual(2, heading.childCount);
                heading = heading.GetChild(0);
            }
            Assert.AreEqual(prefix + "Header", heading.name);
            Assert.AreSame(sec.titleLabel.transform, heading.GetChild(0));
            Assert.AreSame(heading, sec.resetButton.transform.parent, prefix + "Reset");
            bool range = key == "Attack" || key == "Defense";
            bool resetOnly = range || key == "Series";
            if (!resetOnly)
            {
                Assert.AreSame(heading, sec.allButton.transform.parent, prefix + "All");
                Assert.AreEqual(3, heading.childCount, key + " should contain only its title, Select All and Reset");
            }
            if (resetOnly || key == "Gender")
            {
                Assert.IsNotNull(heading.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>(), key);
                Assert.AreSame(sec.resetButton.transform, heading.GetChild(heading.childCount - 1));
            }
            if (range)
            {
                Assert.AreEqual(6, heading.childCount, key);
                foreach (var bound in new[] { "Lower", "Upper" })
                {
                    int index = bound == "Lower" ? 1 : 3;
                    var label = heading.GetChild(index);
                    Assert.AreEqual(prefix + bound + "Label", label.name);
                    Assert.IsNotNull(label.GetComponent<scr_HoverableText>());
                    CheckInput(heading.GetChild(index + 1), prefix + bound);
                }
                continue;
            }
            if (key == "Series")
            {
                Assert.AreEqual(6, heading.childCount, key);
                Assert.AreSame(filt.eraButton.transform, heading.GetChild(1));
                Assert.AreSame(filt.originalButton.transform, heading.GetChild(2));
                Assert.AreSame(filt.gameOriginalButton.transform, heading.GetChild(3));
                Assert.AreSame(filt.seriesSelectedLabel.transform, heading.GetChild(4));
                Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis,
                    filt.seriesSelectedLabel.GetComponent<TMPro.TMP_Text>().overflowMode);
                var search = heading.parent.GetChild(1);
                Assert.AreEqual(2, search.childCount);
                CheckInput(search.GetChild(0), "FilterSeriesSearch");
                Assert.AreSame(search.GetChild(0), filt.seriesSearchInput.transform.parent);
                var results = search.GetChild(1);
                Assert.AreSame(results.Find("SeriesEmpty"), filt.seriesEmptyLabel.transform);
                Assert.AreEqual("SeriesResults", results.name);
                var scroll = results.GetComponent<UnityEngine.EventSystems.IScrollHandler>();
                object ScrollProperty(string property) => scroll.GetType().GetProperty(property).GetValue(scroll);
                Assert.AreEqual(true, ScrollProperty("horizontal"));
                Assert.AreEqual(false, ScrollProperty("vertical"));
                Assert.AreEqual("Clamped", ScrollProperty("movementType").ToString());
                Assert.IsNotNull(results.GetComponent<UnityEngine.UI.RectMask2D>());
                Assert.IsTrue(results.Find("SeriesHitArea").GetComponent<UnityEngine.UI.Image>().raycastTarget);
                foreach (string zone in new[] { "SeriesHitArea", "FilterSeriesOptions", "SeriesEmpty" })
                    Assert.IsNotNull(results.Find(zone).GetComponent<FieldResultScroll>(), zone);
                var strip = results.Find("FilterSeriesOptions");
                Assert.AreSame(strip, ScrollProperty("content"));
                Assert.AreSame(strip, sec.optionsContainer);
                Assert.AreEqual(0, strip.childCount, "Series options come from the active catalog");
                continue;
            }
            var options = key == "Gender" ? heading : content.GetChild(next++);
            Assert.AreSame(options, sec.optionsContainer, key);
            if (key != "Gender")
            {
                Assert.AreEqual(prefix + "Options", options.name);
                Assert.IsNotNull(options.GetComponent<UnityEngine.UI.GridLayoutGroup>());
                Assert.AreEqual(0, options.childCount, key + " options are instantiated dynamically from data");
                if (key == "Arrow")
                {
                    var grid = options.GetComponent<UnityEngine.UI.GridLayoutGroup>();
                    Assert.AreEqual(UnityEngine.UI.GridLayoutGroup.Constraint.FixedColumnCount, grid.constraint);
                    Assert.AreEqual(8, grid.constraintCount);
                }
            }
        }
        Assert.AreEqual(next, content.childCount);
        CheckFilterMatching(catalog, filterType);
    }

    static void CheckFilterMatching(DeckCatalog catalog, System.Type filterType)
    {
        var type = typeof(scr_Menu_DuelCanvas);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static;
        var match = type.GetMethod("MatchesCardFilters", flags);
        var conditions = (System.Collections.IDictionary)System.Activator.CreateInstance(match.GetParameters()[2].ParameterType);
        void Set(string key, params string[] selected) =>
            conditions[System.Enum.Parse(filterType, key)] = new HashSet<string>(selected);
        var aluber = catalog.AllCards.Single(c => c.id == 62962630);
        var fusion = catalog.AllCards.Single(c => c.id == 44362883);
        bool Matches(CardsDB.CardInfo card) => (bool)match.Invoke(null, new object[] { card, catalog, conditions });
        var rangeChoices = type.GetMethod("RangeChoices", flags);
        string[] stats = { "0", "100", "900", "1700", "1800", "1900" };
        HashSet<string> Range(string lower, string upper) =>
            (HashSet<string>)rangeChoices.Invoke(null, new object[] { stats, lower, upper });
        Assert.IsNull(Range("", ""));
        CollectionAssert.AreEquivalent(new[] { "0", "100", "900" }, Range("", "900"));
        CollectionAssert.AreEquivalent(new[] { "1800", "1900" }, Range("1800", ""));
        CollectionAssert.AreEquivalent(new[] { "900", "1700", "1800" }, Range("900", "1800"));
        CollectionAssert.AreEquivalent(new[] { "0" }, Range("0", "0"));
        Assert.IsEmpty(Range("1800", "900"));
        var toggle = type.GetMethod("ToggleChoice", flags);
        HashSet<string> Toggle(string key, HashSet<string> current, string value) =>
            (HashSet<string>)toggle.Invoke(null, new[] { System.Enum.Parse(filterType, key), current, value });
        var types = Toggle("Type", null, "Effect Monster");
        CollectionAssert.AreEquivalent(new[] { "Effect Monster", "Spell Card" }, Toggle("Type", types, "Spell Card"));
        CollectionAssert.AreEquivalent(new[] { "Spell Card" }, Toggle("Type", types, "Effect Monster"));
        Assert.IsNull(Toggle("Type", types, "Spell Card"));
        Assert.IsNull(Toggle("Rank", Toggle("Rank", null, "2"), "2"));
        Assert.IsTrue(Matches(aluber));
        Set("Type");
        Assert.IsFalse(Matches(aluber), "An explicit empty set matches no cards");
        Set("Type", "Spell Card", "Effect Monster");
        Assert.IsTrue(Matches(aluber));
        Assert.IsTrue(Matches(fusion));
        Set("Attribute", "DARK", "LIGHT");
        Assert.IsTrue(Matches(aluber));
        Assert.IsFalse(Matches(fusion), "Different categories are combined with AND");
        Set("Attack", Range("0", "1700").ToArray());
        Assert.IsFalse(Matches(aluber));
        Set("Attack", Range("1700", "1800").ToArray());
        Set("Defense", Range("0", "0").ToArray());
        Assert.IsTrue(Matches(aluber));
        Set("Defense", Range("1800", "900").ToArray());
        Assert.IsFalse(Matches(aluber));
        conditions.Clear();
        Set("SpellTrap", "Normal");
        Assert.IsTrue(Matches(fusion));
        Assert.IsFalse(Matches(aluber));
        conditions.Clear();
        Set("Race", "Normal");
        Assert.IsFalse(Matches(fusion), "Spell properties do not count as monster races");
        Set("Race", "Fairy");
        Assert.IsTrue(Matches(aluber));
        conditions.Clear();
        var link = new CardsDB.CardInfo { type = "Link Monster", linkRating = 2, linkMarkers = 5 };
        Set("Arrow", "1", "4");
        Assert.IsTrue(Matches(link));
        Set("Arrow", "1", "2");
        Assert.IsFalse(Matches(link), "All selected link directions are required");
        Set("Arrow", "2");
        Assert.IsFalse(Matches(link));
        Set("Arrow", "4");
        Assert.IsTrue(Matches(link));
        Assert.IsFalse(Matches(aluber));
        conditions.Clear();
        var tuner = new CardsDB.CardInfo { type = "Effect Monster", tuner = true };
        Set("Ability", "Tuner");
        Assert.IsTrue(Matches(tuner));
        Set("Ability", "SpecialOnly");
        Assert.IsFalse(Matches(tuner));
        tuner.specialOnly = true;
        Assert.IsTrue(Matches(tuner));
        foreach (string trait in new[] { "Flip", "Toon", "Spirit", "Union", "Gemini", "Trap Monster" })
        {
            Set("Ability", trait.Replace(" ", ""));
            Assert.IsTrue(Matches(new CardsDB.CardInfo { type = "Effect Monster", typeline = new List<string> { trait } }), trait);
        }
        Set("Ability", "Toon");
        Assert.IsTrue(Matches(catalog.AllCards.Single(c => c.id == 21296502)), "Toon Dark Magician");
        Assert.IsFalse(Matches(catalog.AllCards.Single(c => c.id == 15259703)), "Toon World is a spell");
        Set("Ability", "NonEffect");
        Assert.IsTrue(Matches(new CardsDB.CardInfo { type = "Normal Monster" }));
        Assert.IsFalse(Matches(fusion));
        var pendulum = new CardsDB.CardInfo { type = "XYZ Pendulum Effect Monster", level = 13 };
        Set("Ability", "Pendulum");
        Set("Rank", "13");
        Assert.IsTrue(Matches(pendulum));
        Set("Level", "13");
        Assert.IsFalse(Matches(pendulum));
        conditions.Clear();
        var field = Toggle("Series", null, "Despia");
        CollectionAssert.AreEquivalent(new[] { "Despia" }, field);
        field = Toggle("Series", field, "Branded");
        CollectionAssert.AreEquivalent(new[] { "Branded" }, field);
        Set("Series", field.ToArray());
        Assert.IsTrue(Matches(aluber), "Field references match alongside members");
        Assert.IsTrue(Matches(fusion));
        Assert.IsNull(Toggle("Series", field, "Branded"));
        conditions.Clear();
        Assert.IsTrue(Matches(fusion));
        var query = type.GetMethod("MatchesFieldQuery", flags);
        bool Search(string text) => (bool)query.Invoke(null, new object[] { text, "烙印融合", "Branded Fusion" });
        Assert.IsTrue(Search(" "));
        Assert.IsTrue(Search(" 印融 "));
        Assert.IsTrue(Search(" ANded fU "));
        Assert.IsFalse(Search("Despia"));
    }

    static void CheckLibraryFilters(scr_Menu_DuelCanvas phone)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var type = typeof(scr_Menu_DuelCanvas);
        var catalog = DuelCatalog.Current;
        bool Matches(DuelDecks.Ruleset rule, string ban, bool custom, int cardId = 0)
        {
            var draft = new DuelDecks.Draft { Name = "Example", Ruleset = rule, Banlist = ban };
            if (cardId != 0) Assert.IsTrue(draft.Add(catalog.AllCards.Single(c => c.id == cardId)));
            var entry = System.Activator.CreateInstance(typeof(DuelDecks.Entry), flags, null,
                new object[] { "Example", custom, draft.Json(), draft, null, null }, null);
            return (bool)type.GetMethod("MatchesLibraryDeck", flags).Invoke(phone, new[] { entry });
        }
        var master = DuelDecks.Ruleset.MasterRule;
        var free = DuelDecks.Ruleset.NoRules;
        const int eraMain = 79695, eraExtra = 59645, ordinary = 62962630, genderOnly = 15005145;
        var sample = new DuelDecks.Draft { Ruleset = free, Banlist = "Example" };
        var ordinaryCard = catalog.AllCards.Single(c => c.id == ordinary);
        var fillers = DuelDeckChecks.DistinctMain(catalog, ordinaryCard).Take(14).ToArray();
        for (int i = 1; i <= 40; i++)
        {
            Assert.IsTrue(sample.Add(fillers[(i - 1) / 3]));
            if (i != 1 && i != 29 && i != 30) continue;
            var entry = (DuelDecks.Entry)System.Activator.CreateInstance(typeof(DuelDecks.Entry), flags, null,
                new object[] { "Boundary", true, sample.Json(), sample, null, null }, null);
            Assert.AreEqual(i >= 30, entry.Playable(free, "Example"));
            Assert.IsFalse(entry.Playable(master, "Example"));
        }
        // Only ERAOCG decks may contain E.R.A cards.
        var eraDeck = new DuelDecks.Draft { Ruleset = master };
        Assert.IsTrue(eraDeck.Add(catalog.AllCards.Single(c => c.id == eraMain)));
        Assert.AreEqual(DuelDecks.DeckIssue.EraCards, eraDeck.Issue);
        eraDeck.Ruleset = free;
        Assert.AreEqual(DuelDecks.DeckIssue.EraMain, eraDeck.Issue);
        sample.Ruleset = master;
        var configDeck = (DuelDecks.Entry)System.Activator.CreateInstance(typeof(DuelDecks.Entry), flags, null,
            new object[] { "Config", true, sample.Json(), sample, null, null }, null);
        Assert.IsTrue(configDeck.Playable(master, "Example"));
        Assert.IsFalse(configDeck.Playable(free, "None"));
        Assert.IsTrue(configDeck.Playable(free, "example"));
        var active = catalog.FromJson(configDeck.MatchJson(free));
        Assert.AreEqual(40, active.data.Sum(c => c.copies));
        Assert.AreEqual(3, active.data.Single(c => c.id == ordinary).copies);
        Assert.AreEqual(master, configDeck.ruleset);
        var legacy = JObject.Parse(sample.Json());
        legacy["side"] = new JArray(new JObject { ["id"] = ordinary, ["copies"] = 1 });
        var invalid = (DuelDecks.Entry)System.Activator.CreateInstance(typeof(DuelDecks.Entry), flags, null,
            new object[] { "Legacy", true, legacy.ToString(), catalog.Preview(legacy.ToString()), null, null }, null);
        foreach (var rule in new[] { master, free })
        {
            Assert.AreEqual(DuelDecks.DeckIssue.Copies, invalid.IssueFor(rule));
            Assert.IsFalse(invalid.Playable(rule, "Example"));
        }
        Assert.IsTrue(Matches(master, "None", true, eraMain));
        Assert.IsTrue(Matches(free, "Example", false, eraExtra));
        Assert.IsTrue(Matches(master, "None", false, genderOnly));
        Assert.IsTrue(Matches(master, "None", false, ordinary));
        Assert.IsTrue(Matches(master, "None", true));
        Assert.IsTrue(Matches(free, "Example", false));
        type.GetField("libraryRule", flags).SetValue(phone, free);
        Assert.IsFalse(Matches(master, "Example", false));
        type.GetField("libraryBan", flags).SetValue(phone, "example");
        Assert.IsTrue(Matches(free, "Example", true, eraMain));
        Assert.IsTrue(Matches(free, "Example", true, ordinary));
        Assert.IsTrue(Matches(free, "Example", false));
        Assert.IsTrue(Matches(free, "Example", true));
        Assert.IsFalse(Matches(master, "Example", true));
        Assert.IsFalse(Matches(free, "None", false));
        type.GetField("libraryBan", flags).SetValue(phone, "None");
        Assert.IsTrue(Matches(free, "", true));
        Assert.IsFalse(Matches(free, "Example", true));
        type.GetMethod("ResetLibraryFilters", flags).Invoke(phone, null);
        Assert.IsTrue(Matches(master, "None", false, eraExtra));
        Assert.IsTrue(Matches(master, "Example", false));
    }

    static void CheckDeckInfoControls(UnityEngine.Transform menu, scr_Menu_DeckBuilder builder)
    {
        var inf = builder.infoSection;
        int prior = -1;
        foreach (var key in new[] { "RulesetDropdown", "BanlistDropdown" })
        {
            var row = menu.Find(key);
            Assert.IsNotNull(row, key);
            Assert.Greater(row.GetSiblingIndex(), prior, key);
            prior = row.GetSiblingIndex();
            var dropdown = row.GetComponent<TMPro.TMP_Dropdown>();
            var style = row.GetComponent<scr_dropdown>();
            Assert.IsNotNull(dropdown, key);
            Assert.IsNotNull(style, key);
            Assert.IsTrue(style.enabled && (style.dropdown == null || style.dropdown == dropdown), key);
            Assert.IsNotNull(dropdown.captionText, key);
            Assert.IsNotNull(dropdown.template, key);
            Assert.IsFalse(dropdown.template.gameObject.activeSelf, key);
            Assert.IsNotNull(dropdown.itemText, key);
            Assert.IsTrue(dropdown.itemText.transform.IsChildOf(dropdown.template), key);
            Assert.IsNotNull(dropdown.itemText.GetComponentInParent<UnityEngine.UI.Toggle>(true), key);
        }
        var names = inf.signatureNamesRow;
        Assert.IsNotNull(names);
        Assert.Greater(names.GetSiblingIndex(), prior);
        Assert.IsTrue(names.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childControlWidth);
        Assert.AreEqual(DuelDecks.MaxSignatures, names.childCount);
        for (int i = 0; i < names.childCount; i++)
        {
            var slot = names.GetChild(i);
            Assert.AreEqual("SignatureSlot" + i, slot.name);
            var layout = slot.GetComponent<UnityEngine.UI.LayoutElement>();
            Assert.AreEqual(0f, layout.preferredWidth);
            Assert.AreEqual(1f, layout.flexibleWidth);
            var label = inf.SignatureNameLabel(i).transform;
            Assert.AreSame(slot.GetChild(0), label);
            Assert.IsNotNull(label.GetComponent<scr_HoverableText>());
            Assert.IsNull(label.GetComponent<scr_SelectableText>());
            var text = label.GetComponent<TMPro.TMP_Text>();
            Assert.IsTrue(text.raycastTarget);
            Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, text.overflowMode);
            Assert.AreEqual(TMPro.TextWrappingModes.NoWrap, text.textWrappingMode);
            Assert.AreSame(slot.GetChild(1), inf.ClearSignatureButton(i).transform);
        }
    }

    static void CheckBuilderHandAndSearch(scr_Menu_DeckBuilder builder)
    {
        var hand = builder.testHandSection;
        var ed = builder.editorSection;
        var calc = hand.calculator;
        var root = builder.transform;
        UnityEngine.RectTransform FindRect(string path) => (UnityEngine.RectTransform)root.Find(path);

        Assert.AreSame(hand.handHeaderRow, hand.handHeaderTitle.transform.parent);
        Assert.AreSame(calc.headerRow.GetChild(0), calc.titleLabel.transform);
        Assert.AreSame(calc.headerRow.GetChild(1), calc.actionButton.transform);
        Assert.IsTrue(hand.probabilityTab.isButtonToggle && hand.probabilityTab.useDisabledColorWhenUntoggled);
        Assert.IsTrue(hand.comboTab.isButtonToggle && hand.comboTab.useDisabledColorWhenUntoggled);
        CheckOpeningHand(hand.sampleCards);
        foreach (var main in new[] { ed.mainCards, builder.librarySection.previewMainCards })
        {
            CheckDeckRows(main, 10, 1);
            CheckDeckRows(main, 10, 10, 10, 9);
            CheckDeckRows(main, 10, 10, 10, 10);
            CheckDeckRows(main, 11, 10, 10, 10);
            CheckDeckRows(main, 13, 13, 12, 12);
            CheckDeckRows(main, 15, 15, 15, 15);
        }
        CheckDeckRows(ed.extraCards, 16);
        CheckDeckRows(ed.sideCards, 16);
        CheckDeckRows(builder.librarySection.previewExtraCards, 16);
        CheckDeckRows(builder.librarySection.previewSideCards, 16);
        var area = FindRect("EditorPage/CatalogColumn/CatalogArea");
        Assert.AreSame(ed.catalogContent, ed.customCatalog.parent);
        Assert.AreSame(ed.catalogContent, ed.regularCatalog.parent);
        Assert.IsNotNull(ed.catalogContent.GetComponent<UnityEngine.UI.VerticalLayoutGroup>());
        Assert.AreEqual(0, ed.customCatalog.GetSiblingIndex());
        Assert.AreEqual(1, ed.regularCatalog.GetSiblingIndex());
        var grid = ed.regularCatalog.GetComponent<UnityEngine.UI.GridLayoutGroup>();
        var customGrid = ed.customCatalog.GetComponent<UnityEngine.UI.GridLayoutGroup>();
        Assert.AreEqual(grid.cellSize, customGrid.cellSize);
        Assert.AreEqual(grid.spacing, customGrid.spacing);
        float width = builder.GetComponent<UnityEngine.UI.CanvasScaler>().referenceResolution.x *
            (FindRect("EditorPage/CatalogColumn").anchorMax.x - FindRect("EditorPage/CatalogColumn").anchorMin.x) *
            (area.anchorMax.x - area.anchorMin.x);
        Assert.AreEqual(7, UnityEngine.Mathf.FloorToInt((width - grid.padding.horizontal + grid.spacing.x) /
            (grid.cellSize.x + grid.spacing.x)), "Card search columns at reference resolution");
    }

    static void CheckDeckRows(UnityEngine.RectTransform source, params int[] lengths)
    {
        var pane = UnityEngine.Object.Instantiate(source);
        try
        {
            bool main = source.name.EndsWith("Main");
            int count = lengths.Sum();
            pane.gameObject.SetActive(true);
            pane.sizeDelta = new Vector2(640, main ? 512 : 128);
            var layout = pane.GetComponent<OpeningHandLayout>();
            Assert.IsNotNull(layout);
            for (int i = 0; i < count; i++)
                new UnityEngine.GameObject("Deck card", typeof(UnityEngine.RectTransform)).transform.SetParent(pane, false);
            var face = LoadDuelCanvas("Card/DuelCardView").GetComponent<prefab_DuelCardView>().View;
            var firstFace = UnityEngine.Object.Instantiate(face, pane.GetChild(0), false);
            var lastFace = UnityEngine.Object.Instantiate(face, pane.GetChild(count - 1), false);
            layout.CalculateLayoutInputHorizontal();
            layout.SetLayoutHorizontal();
            layout.SetLayoutVertical();
            foreach (string part in new[] { "Face/SmallHeader", "Face/SmallHeader/AttributeBadge" })
            {
                var template = (UnityEngine.RectTransform)face.transform.Find(part);
                foreach (var instance in new[] { firstFace, lastFace })
                {
                    var rect = (UnityEngine.RectTransform)instance.transform.Find(part);
                    Assert.AreEqual(template.anchorMax, rect.anchorMax, part);
                    Assert.AreEqual(template.anchorMin, rect.anchorMin, part);
                    Assert.AreEqual(template.anchoredPosition, rect.anchoredPosition, part);
                }
            }
            float height = (pane.rect.height - layout.padding.vertical) / (main ? System.Math.Max(4, lengths.Length) : 1);
            int index = 0;
            for (int row = 0; row < lengths.Length; row++)
            {
                int slots = main ? System.Math.Max(10, lengths[row]) : lengths[row];
                float last = 0;
                for (int col = 0; col < lengths[row]; col++)
                {
                    var card = (UnityEngine.RectTransform)pane.GetChild(index++);
                    float left = card.anchoredPosition.x - card.rect.width * card.pivot.x;
                    float top = -card.anchoredPosition.y - card.rect.height * (1 - card.pivot.y);
                    Assert.AreEqual(height, card.rect.height, 0.01f);
                    Assert.AreEqual(layout.padding.top + row * height, top, 0.01f, source.name + " " + count);
                    Assert.GreaterOrEqual(left, 0f);
                    Assert.LessOrEqual(left + card.rect.width, pane.rect.width + 0.01f);
                    if (main)
                    {
                        float span = pane.rect.width - layout.padding.horizontal - card.rect.width;
                        Assert.AreEqual(layout.padding.left + col * span / (slots - 1), left, 0.01f);
                    }
                    if (col > 0)
                    {
                        Assert.Greater(left, last);
                        if (!main || slots > 10 && lengths.Length <= 6) Assert.Less(left - last, card.rect.width);
                    }
                    last = left;
                }
            }
            if (count > 1)
            {
                var first = (UnityEngine.RectTransform)pane.GetChild(0);
                var next = (UnityEngine.RectTransform)pane.GetChild(1);
                Vector2 a = first.anchoredPosition, b = next.anchoredPosition;
                bool overlapping = b.y == a.y && b.x - a.x < first.rect.width;
                var neighbor = layout.Reveal(first);
                Assert.AreSame(overlapping ? next : null, neighbor);
                Assert.AreEqual(overlapping ? count - 1 : 0, first.GetSiblingIndex());
                layout.CalculateLayoutInputHorizontal();
                layout.SetLayoutHorizontal();
                layout.SetLayoutVertical();
                Assert.AreEqual(a, first.anchoredPosition);
                Assert.AreEqual(b, next.anchoredPosition);
                layout.Restore(first);
                Assert.AreSame(first, pane.GetChild(0));
                Assert.AreSame(next, pane.GetChild(1));
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(pane.gameObject); }
    }

    static void CheckOpeningHand(UnityEngine.RectTransform source)
    {
        var sample = UnityEngine.Object.Instantiate(source);
        try
        {
            var layout = sample.GetComponent<OpeningHandLayout>();
            Assert.IsNotNull(layout);
            sample.gameObject.SetActive(true);
            sample.sizeDelta = new Vector2(800, 240);
            float width = 0;
            foreach (int count in new[] { 1, 5, 60 })
            {
                while (sample.childCount < count)
                    new UnityEngine.GameObject("Hand card", typeof(UnityEngine.RectTransform)).transform.SetParent(sample, false);
                layout.CalculateLayoutInputHorizontal();
                layout.SetLayoutHorizontal();
                layout.SetLayoutVertical();
                var first = (UnityEngine.RectTransform)sample.GetChild(0);
                if (count == 1) width = first.rect.width;
                Assert.Greater(width, 0f);
                float last = 0;
                foreach (UnityEngine.RectTransform card in sample)
                {
                    Assert.AreEqual(width, card.rect.width, 0.01f);
                    Assert.AreEqual(first.rect.height, card.rect.height, 0.01f);
                    float left = card.anchoredPosition.x - card.rect.width * card.pivot.x;
                    Assert.GreaterOrEqual(left, 0f);
                    Assert.LessOrEqual(left + width, sample.rect.width);
                    if (card != first)
                    {
                        Assert.Greater(left, last);
                        Assert.Less(left, last + width, "Each card must overlap its left neighbor.");
                    }
                    last = left;
                }
            }
            var target = (UnityEngine.RectTransform)sample.GetChild(0);
            var hit = target.anchoredPosition;
            var art = (UnityEngine.RectTransform)new UnityEngine.GameObject("Art", typeof(UnityEngine.RectTransform)).transform;
            art.SetParent(target, false);
            var next = sample.GetChild(1);
            Assert.AreSame(next, layout.Reveal(target));
            Assert.AreSame(target, sample.GetChild(sample.childCount - 1));
            layout.CalculateLayoutInputHorizontal();
            layout.SetLayoutHorizontal();
            layout.SetLayoutVertical();
            Assert.AreEqual(Vector2.zero, art.anchoredPosition);
            Assert.AreEqual(hit, target.anchoredPosition);
            layout.Restore(target);
            Assert.AreSame(target, sample.GetChild(0));
            Assert.AreSame(next, sample.GetChild(1));
            Assert.AreEqual(Vector2.zero, art.anchoredPosition);
        }
        finally { UnityEngine.Object.DestroyImmediate(sample.gameObject); }
    }

    internal static void CheckBuilderPages()
    {
        var builder = LoadDuelCanvas("Canvas_DeckBuilder");
        CheckPreviewText(builder);
        foreach (string name in new[] { "DeckButton", "CardButton", "CardText", "DeckHeading", "DeckEntry",
            "ComboCalculator", "ComboResult", "ComboOperation", "DuelGoals", "CardTile", "DuelBoardTile", "DuelCardView" })
            CheckPreviewText(LoadDuelCanvas("Board/" + name));
        CheckFixedControls(builder);
        DuelMatchControls();
        CheckBuilderPages(builder);
    }

    [Test]
    public static void DuelMatchControls()
    {
        var prefab = LoadDuelCanvas("Canvas_Duel");
        CheckFixedControls(prefab);
        CheckPreviewText(prefab);
        CheckBoardPresentation();
        CheckBoardTilePresentation();
        var copy = UnityEngine.Object.Instantiate(prefab);
        try
        {
            copy.SetActive(true);
            var canvas = (UnityEngine.RectTransform)copy.transform;
            var boardMenu = copy.GetComponent<scr_Menu_DuelBoard>();
            Assert.IsNotNull(boardMenu);
            Assert.IsNull(copy.transform.Find("Footer"));
            Assert.IsNull(copy.transform.Find("MenuPane"));
            Assert.IsNull(copy.transform.Find("Trim"));
            Assert.AreSame(boardMenu.matchActionsRow, boardMenu.debugToggle.transform.parent);
            Assert.AreSame(boardMenu.matchActionsRow, boardMenu.matchBack.transform.parent);
            Assert.AreSame(boardMenu.matchActionsRow, boardMenu.leave.transform.parent);
            Assert.AreSame(boardMenu.historyColumn.historyHeaderRow, boardMenu.historyColumn.debugHistoryButton.transform.parent);
            Assert.AreSame(boardMenu.commandMenu.closeInfoRow, boardMenu.commandMenu.closeInfoButton.transform.parent);
            foreach (var plate in new[] { boardMenu.topPlate, boardMenu.bottomPlate })
            {
                var icon = plate.iconRoot;
                var box = icon.GetComponentInChildren<scr_CharIconBox>(true);
                Assert.IsNotNull(box);
                Assert.AreEqual(new Vector2(145, 145), icon.rect.size);
                Assert.IsNotNull(icon.GetComponent<UnityEngine.UI.RectMask2D>());
                Assert.AreEqual(Vector2.one * 0.5f, box.picture.rectTransform.anchorMin);
                Assert.AreEqual(Vector2.one * 0.5f, box.picture.rectTransform.anchorMax);
                Assert.IsTrue(new UnityEditor.SerializedObject(box).FindProperty("preserveIconPlacement").boolValue);
            }
            var sidebar = boardMenu.cardInfo.cardInfoRoot;
            var board = boardMenu.centerColumn;
            Assert.AreSame(boardMenu.boardRows, boardMenu.frontZones.parent);
            Assert.AreSame(board, boardMenu.boardRows.parent);
            var right = boardMenu.historyColumn.rightColumnRoot;
            var picker = boardMenu.picker.pickerRoot;
            var decision = boardMenu.decision;
            var title = decision.titleRow;
            // The center column uses a fixed size at the reference resolution.
            var scale = copy.GetComponent<UnityEngine.UI.CanvasScaler>();
            var width = scale.referenceResolution.x;
            Assert.LessOrEqual(sidebar.anchorMax.x * width + sidebar.offsetMax.x,
                board.anchorMin.x * width + board.offsetMin.x);
            Assert.LessOrEqual(sidebar.anchorMax.x, picker.anchorMin.x);
            Assert.LessOrEqual(board.anchorMax.x * width + board.offsetMax.x,
                right.anchorMin.x * width + right.offsetMin.x);
            Assert.AreSame(boardMenu.cardInfo.displayArea, boardMenu.cardInfo.sidebarCard.transform.parent);
            Assert.IsNotNull(boardMenu.cardInfo.SidebarPortrait);
            Assert.AreSame(boardMenu.cardInfo.cardDetails.transform, boardMenu.cardInfo.duelEffectLabel.transform.parent);
            Assert.IsTrue(boardMenu.historyColumn.historyTab.showBrackets && boardMenu.historyColumn.historyTab.isButtonToggle);
            Assert.IsTrue(boardMenu.historyColumn.calculatorTab.showBrackets && boardMenu.historyColumn.calculatorTab.isButtonToggle);
            var history = boardMenu.historyColumn.historyContent;
            var logBlock = LoadDuelCanvas("Board/DuelLogBlock");
            CheckPreviewText(logBlock);
            Assert.IsNotNull(logBlock.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
            Assert.IsNotNull(logBlock.transform.Find("Player").GetComponent<scr_HoverableText>());
            Assert.IsNotNull(logBlock.transform.Find("Actions").GetComponent<UnityEngine.UI.VerticalLayoutGroup>());
            Assert.IsNotNull(logBlock.transform.Find("Actions/Action").GetComponent<scr_HoverableText>());
            Assert.AreEqual(0f, history.pivot.y);
            Assert.AreEqual(0f, history.anchorMin.y);
            Assert.AreEqual(0f, history.anchorMax.y);
            Assert.AreSame(boardMenu.historyColumn.olderButton.transform, history.GetChild(0));
            var close = boardMenu.commandMenu.closeInfoRow;
            var pane = boardMenu.commandMenu.commandsPane;
            Assert.AreEqual(Vector2.one, close.anchorMin);
            Assert.GreaterOrEqual(close.offsetMin.y, pane.offsetMax.y);
            var scroll = pane.GetComponents<UnityEngine.Component>().Single(c =>
                c != null && c.GetType().FullName == "UnityEngine.UI.ScrollRect");
            var serialized = new UnityEditor.SerializedObject(scroll);
            Assert.AreSame(boardMenu.commandMenu.commandsContent, serialized.FindProperty("m_Content").objectReferenceValue);
            Assert.IsTrue(serialized.FindProperty("m_Vertical").boolValue);
            var timing = boardMenu.timingColumn;
            Assert.AreSame(title, decision.foldButton.transform.parent);
            Assert.AreSame(title, decision.questionContent.parent);
            Assert.AreSame(decision.questionContent, decision.title.transform.parent);
            Assert.AreSame(decision.questionContent, decision.context.transform.parent);
            Assert.AreSame(decision.questionContent, decision.titleHover.transform);
            Assert.IsNull(decision.questionContent.GetComponentInChildren<scr_SelectableText>(true));
            foreach (var button in new[] { decision.confirmButton, decision.fieldButton, decision.undoButton, decision.passButton })
                Assert.AreSame(decision.buttonsRow, button.transform.parent);
            Assert.AreNotSame(decision.buttonsRow, decision.choicesContent);
            Assert.AreNotSame(decision.optionsRow, decision.choicesContent);
            Assert.IsNotNull(decision.optionButtonPrefab);
            Assert.LessOrEqual(decision.optionButtonPrefab.optionID, 0, "Runtime answers are bound by script, not optionID.");
            Assert.IsTrue(decision.choicesContent.IsChildOf(decision.choicesPane));
            foreach (var part in new[] { decision.choicesPane, decision.optionsRow, decision.buttonsRow })
                Assert.IsTrue(part.IsChildOf(decision.window), part.name);
            // Prompts without cards hide the list only: answers and buttons stay outside it.
            Assert.IsFalse(decision.optionsRow.IsChildOf(decision.choicesPane));
            Assert.IsFalse(decision.buttonsRow.IsChildOf(decision.choicesPane));
            Assert.IsNotNull(decision.blocker.GetComponent<UnityEngine.UI.Image>());
            Assert.IsTrue(decision.blocker.GetComponent<UnityEngine.UI.Image>().raycastTarget);
            // A blocker draws behind a part when it comes first among their shared parent's children.
            void AssertBehind(UnityEngine.Transform blocker, UnityEngine.Transform part)
            {
                var branch = part;
                while (branch != null && branch.parent != blocker.parent) branch = branch.parent;
                Assert.IsNotNull(branch, part.name + " must share a parent branch with " + blocker.name);
                Assert.Less(blocker.GetSiblingIndex(), branch.GetSiblingIndex(), blocker.name + " must draw behind " + part.name);
            }
            // The blocker sits behind the window and the title, which stay clickable.
            AssertBehind(decision.blocker.transform, decision.window);
            AssertBehind(decision.blocker.transform, title);
            Assert.IsTrue(boardMenu.picker.pickCloseButton.transform.IsChildOf(picker));
            Assert.AreSame(boardMenu.picker.pickTitleRow, boardMenu.picker.title.transform.parent);
            Assert.AreSame(boardMenu.picker.pickTitleRow, boardMenu.picker.foldButton.transform.parent);
            // Folding hides the window only: the title row must stay outside it.
            Assert.IsTrue(boardMenu.picker.choicesContent.IsChildOf(boardMenu.picker.window));
            Assert.IsFalse(boardMenu.picker.pickTitleRow.IsChildOf(boardMenu.picker.window));
            Assert.IsTrue(boardMenu.picker.blocker.GetComponent<UnityEngine.UI.Image>().raycastTarget);
            // The picker's blocker sits behind its popup and stays outside it, so hiding the popup cannot hide it.
            AssertBehind(boardMenu.picker.blocker.transform, picker);
            Assert.IsFalse(boardMenu.picker.blocker.transform.IsChildOf(picker));
            Assert.AreSame(timing, boardMenu.pauseBot.transform.parent);
            Assert.AreSame(timing, boardMenu.playbackSpeed.transform.parent);
            var dismiss = boardMenu.commandMenu.dismissOverlay;
            Assert.AreSame(boardMenu.commandMenu.menuBounds, dismiss.parent);
            Assert.IsTrue(timing.IsChildOf(board));
            AssertBehind(board, boardMenu.commandMenu.menuBounds);
            // A card's command menu opens over a showing decision list; outside clicks close the menu first.
            AssertBehind(decision.transform, boardMenu.commandMenu.menuBounds);
            AssertBehind(dismiss, boardMenu.commandMenu.commandPanel);
            // Both card lists scroll horizontally through their own content.
            // Unity's ScrollRect only: the project has its own class with the same full name.
            UnityEngine.Component UnityScrollRect(UnityEngine.Transform from)
            {
                for (var t = from; t != null; t = t.parent)
                    foreach (var c in t.GetComponents<UnityEngine.Component>())
                        if (c != null && c.GetType().FullName == "UnityEngine.UI.ScrollRect" &&
                            c.GetType().Assembly.GetName().Name == "UnityEngine.UI")
                            return c;
                return null;
            }
            foreach (var content in new[] { boardMenu.picker.choicesContent, decision.choicesContent })
            {
                var scrollRect = UnityScrollRect(content);
                Assert.IsNotNull(scrollRect, content.name);
                var scrollData = new UnityEditor.SerializedObject(scrollRect);
                Assert.AreSame(content, scrollData.FindProperty("m_Content").objectReferenceValue);
                Assert.IsTrue(scrollData.FindProperty("m_Horizontal").boolValue);
                Assert.IsFalse(scrollData.FindProperty("m_Vertical").boolValue);
            }
            var section = boardMenu.choiceSectionPrefab;
            var grid = section.cards.GetComponent<UnityEngine.UI.GridLayoutGroup>();
            Assert.AreEqual(UnityEngine.UI.GridLayoutGroup.Constraint.FixedRowCount, grid.constraint);
            Assert.AreEqual(2, grid.constraintCount);
            UnityEngine.RectTransform strip = null;
            UnityEngine.RectTransform cards = null;
            void Sample(UnityEngine.RectTransform content)
            {
                strip = content;
                cards = UnityEngine.Object.Instantiate(section, content, false).cards;
                for (int i = 0; i < 15; i++)
                    new UnityEngine.GameObject("Card " + i, typeof(UnityEngine.RectTransform)).transform.SetParent(cards, false);
            }
            void CheckRows()
            {
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(strip);
                var first = (UnityEngine.RectTransform)cards.GetChild(0);
                var second = (UnityEngine.RectTransform)cards.GetChild(1);
                var last = (UnityEngine.RectTransform)cards.GetChild(14);
                Assert.AreEqual(first.anchoredPosition.x, second.anchoredPosition.x, 0.01f);
                Assert.AreEqual(grid.cellSize.y + grid.spacing.y, first.anchoredPosition.y - second.anchoredPosition.y, 0.01f);
                Assert.AreEqual(first.anchoredPosition.y, last.anchoredPosition.y, 0.01f);
                Assert.AreEqual(7 * (grid.cellSize.x + grid.spacing.x), last.anchoredPosition.x - first.anchoredPosition.x, 0.01f);
            }
            foreach (bool initial in new[] { true, false, true })
            {
                boardMenu.cardInfo.detailsPane.gameObject.SetActive(initial);
                boardMenu.commandMenu.commandPanel.gameObject.SetActive(initial);
                boardMenu.commandMenu.dismissOverlay.gameObject.SetActive(initial);
                boardMenu.picker.pickerRoot.gameObject.SetActive(initial);
                decision.gameObject.SetActive(initial);
                decision.window.gameObject.SetActive(initial);
                boardMenu.PrepareInitialVisibility();
                Assert.IsFalse(boardMenu.cardInfo.cardInfoRoot.gameObject.activeSelf);
                Assert.IsFalse(boardMenu.cardInfo.detailsPane.gameObject.activeSelf);
                Assert.IsFalse(boardMenu.commandMenu.commandPanel.gameObject.activeSelf);
                Assert.IsFalse(boardMenu.commandMenu.dismissOverlay.gameObject.activeSelf);
                Assert.IsFalse(boardMenu.picker.pickerRoot.gameObject.activeSelf);
                Assert.IsFalse(boardMenu.picker.blocker.blocksRaycasts);
                Assert.IsFalse(title.gameObject.activeInHierarchy);
                Assert.IsFalse(decision.blocker.blocksRaycasts);
                // Card list prompt: list, answers and buttons show, the blocker catches clicks.
                decision.SetState(true, true, true, true);
                boardMenu.picker.ShowFolder(false);
                if (initial) Sample(decision.choicesContent);
                if (initial) CheckRows();
                Assert.IsTrue(title.gameObject.activeInHierarchy && decision.choicesContent.gameObject.activeInHierarchy);
                Assert.IsFalse(picker.gameObject.activeSelf);
                Assert.IsTrue(decision.buttonsRow.gameObject.activeInHierarchy && decision.optionsRow.gameObject.activeInHierarchy);
                Assert.IsTrue(decision.blocker.blocksRaycasts && decision.blocker.interactable);
                // Answers (yes / no, options): no list, the board stays blocked.
                decision.SetState(true, true, false, true);
                Assert.IsFalse(decision.choicesPane.gameObject.activeSelf);
                Assert.IsTrue(decision.optionsRow.gameObject.activeInHierarchy && decision.blocker.blocksRaycasts);
                // Board prompt (field pick, zone): title and buttons, the board stays clickable.
                decision.SetState(true, true, false, false);
                Assert.IsTrue(decision.buttonsRow.gameObject.activeInHierarchy && !decision.choicesPane.gameObject.activeSelf);
                Assert.IsFalse(decision.blocker.blocksRaycasts || decision.blocker.interactable);
                // Fixed buttons stay hidden until a prompt binds them.
                decision.HideControls();
                foreach (var button in new[] { decision.foldButton, decision.confirmButton, decision.fieldButton, decision.undoButton, decision.passButton })
                    Assert.IsFalse(button.gameObject.activeSelf, button.name);
                // Folded: title only, blocker invisible and click-through.
                decision.SetState(true, false, false, false);
                Assert.IsTrue(title.gameObject.activeInHierarchy && !decision.window.gameObject.activeSelf);
                Assert.IsFalse(decision.blocker.blocksRaycasts || decision.blocker.interactable);
                Assert.AreEqual(0f, decision.blocker.alpha);
                // Folder: the picker opens beside a folded decision.
                boardMenu.picker.ShowFolder(true);
                if (initial) Sample(boardMenu.picker.choicesContent);
                if (initial) CheckRows();
                Assert.IsTrue(picker.gameObject.activeSelf && boardMenu.picker.pickTitleRow.gameObject.activeSelf);
                Assert.IsTrue(boardMenu.picker.blocker.blocksRaycasts && boardMenu.picker.blocker.interactable);
                Assert.IsTrue(title.gameObject.activeInHierarchy);
                // Folded picker: title row only, blocker invisible and click-through.
                boardMenu.picker.ShowFolder(true, false);
                Assert.IsTrue(boardMenu.picker.pickTitleRow.gameObject.activeInHierarchy);
                Assert.IsFalse(boardMenu.picker.window.gameObject.activeSelf);
                Assert.IsFalse(boardMenu.picker.blocker.blocksRaycasts || boardMenu.picker.blocker.interactable);
                boardMenu.picker.ShowFolder(true, true);
                Assert.IsTrue(boardMenu.picker.window.gameObject.activeInHierarchy);
                boardMenu.picker.ShowFolder(false);
                Assert.IsFalse(boardMenu.picker.blocker.blocksRaycasts || boardMenu.picker.blocker.interactable);
                Assert.AreEqual(0f, boardMenu.picker.blocker.alpha);
                decision.SetState(false, false, false, false);
                Assert.IsFalse(title.gameObject.activeInHierarchy);
                var command = boardMenu.commandMenu.commandPanel;
                command.gameObject.SetActive(true);
                boardMenu.commandMenu.closeInfoButton.gameObject.SetActive(true);
                foreach (bool populated in new[] { true, false, true })
                {
                    boardMenu.commandMenu.confirmLeaveButton.gameObject.SetActive(populated);
                    boardMenu.commandMenu.FitMatchCommands(title, sidebar, null);
                    Assert.AreEqual(populated, pane.gameObject.activeSelf);
                    Assert.LessOrEqual(command.rect.height, ((UnityEngine.RectTransform)command.parent).rect.height);
                    Assert.GreaterOrEqual(command.rect.height, close.rect.height);
                    foreach (var corner in new[] { canvas.rect.min, canvas.rect.max, canvas.rect.center })
                    {
                        var click = UnityEngine.RectTransformUtility.WorldToScreenPoint(null, canvas.TransformPoint(corner));
                        boardMenu.commandMenu.FitMatchCommands(title, sidebar, click);
                        var min = canvas.InverseTransformPoint(command.TransformPoint(command.rect.min));
                        var max = canvas.InverseTransformPoint(command.TransformPoint(command.rect.max));
                        Assert.GreaterOrEqual(min.x, canvas.InverseTransformPoint(sidebar.TransformPoint(sidebar.rect.max)).x - 0.01f);
                        Assert.GreaterOrEqual(min.y, canvas.rect.yMin - 0.01f);
                        Assert.LessOrEqual(max.x, canvas.rect.xMax + 0.01f);
                        Assert.LessOrEqual(max.y, canvas.rect.yMax + 0.01f);
                    }
                }
                boardMenu.commandMenu.confirmLeaveButton.gameObject.SetActive(false);
                boardMenu.commandMenu.closeInfoButton.gameObject.SetActive(false);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(copy); }
    }

    static void CheckBoardTilePresentation()
    {
        var root = UnityEngine.Object.Instantiate(LoadDuelCanvas("Board/DuelBoardTile"));
        try
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic;
            var type = typeof(scr_Menu_DuelCanvas).GetNestedType("BoardTile", flags);
            object tile = System.Activator.CreateInstance(type, true);
            var fields = flags | System.Reflection.BindingFlags.Instance;
            var parts = (Dictionary<string, UnityEngine.GameObject>)type.GetField("parts", fields).GetValue(tile);
            foreach (UnityEngine.Transform part in root.transform) parts.Add(part.name, part.gameObject);
            var stat = (UnityEngine.RectTransform)parts["ActiveStat"].transform;
            foreach (string name in new[] { "Attack", "Defense" })
                type.GetField(name.ToLowerInvariant() + "Label", fields).SetValue(tile,
                    stat.Find(name).GetComponent<scr_HoverableText>());
            UnityEngine.Color Edge(string frame) =>
                parts[frame].transform.Find("North").GetComponent<UnityEngine.UI.Image>().color;
            var neutral = Edge("Extra");
            var orient = type.GetMethod("OrientCard", fields);
            var face = UnityEngine.Object.Instantiate(LoadDuelCanvas("Card/DuelCardView").GetComponent<prefab_DuelCardView>(),
                parts["Art"].transform, false).View;
            type.GetField("view", fields).SetValue(tile, face);
            typeof(DuelCardView).GetMethod("SetCounters", fields).Invoke(face, new object[] { "×2" });
            var counters = (scr_HoverableText)typeof(DuelCardView).GetField("counters", fields).GetValue(face);
            foreach (bool opponent in new[] { false, true, false })
            {
                int seat = opponent ? 1 : 0;
                foreach (var zone in new[] { CardZone.Deck, CardZone.ExtraDeck, CardZone.Hand, CardZone.BackRow })
                {
                    orient.Invoke(tile, new object[] { zone, seat, false });
                    var layer = zone == CardZone.Deck || zone == CardZone.ExtraDeck ? "Stack" : "Art";
                    Assert.AreEqual(seat * 180f, parts[layer].transform.localEulerAngles.z, 0.01f);
                    Assert.AreEqual(UnityEngine.Quaternion.identity, parts["Caption"].transform.rotation);
                    Assert.AreEqual(UnityEngine.Quaternion.identity, parts["Badge"].transform.rotation);
                }
                orient.Invoke(tile, new object[] { CardZone.Monster, seat, true });
                Assert.AreEqual(90f + seat * 180f, parts["Art"].transform.localEulerAngles.z, 0.01f);
                Assert.Less(UnityEngine.Quaternion.Angle(UnityEngine.Quaternion.identity, counters.transform.rotation), 0.1f);
                type.GetMethod("ShowStat", fields).Invoke(tile, new object[] { 1800, false, opponent });
                Assert.AreEqual(opponent, stat.anchorMin.y > 0.5f);
                Assert.AreEqual(UnityEngine.Quaternion.identity, stat.localRotation);
                Assert.AreEqual(UnityEngine.Quaternion.identity, stat.Find("Attack").localRotation);
                foreach (string frame in new[] { "Monster", "Spell" })
                {
                    type.GetMethod("SetZoneOwner", fields).Invoke(tile, new object[] { frame, opponent });
                    var expected = Edge(opponent ? "OpponentPlayable" : "Playable");
                    expected.a = Edge(frame).a;
                    Assert.AreEqual(expected, Edge(frame));
                }
                Assert.AreEqual(neutral, Edge("Extra"));
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void CheckBoardPresentation()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static;
        var phone = typeof(scr_Menu_DuelCanvas);
        var menu = phone.GetMethod("CanOpenCardMenu", flags);
        var sources = new HashSet<int>();
        bool CanOpen(int slot, bool busy = false, bool finished = false) =>
            (bool)menu.Invoke(null, new object[] { sources, slot, busy, finished });
        Assert.IsFalse(CanOpen(0), "Inspecting an idle card should leave the menu closed.");
        sources.Add(1);
        Assert.IsFalse(CanOpen(0), "An action belonging to a different card cannot open this menu.");
        Assert.IsTrue(CanOpen(1));
        Assert.IsFalse(CanOpen(1, busy: true));
        Assert.IsFalse(CanOpen(1, finished: true));
        sources.Clear();
        Assert.IsFalse(CanOpen(1), "A refreshed board can revoke a previously available action.");
        var pattern = (System.Text.RegularExpressions.Regex)phone.GetField("DuelSeatPattern", flags).GetValue(null);
        CollectionAssert.AreEqual(new[] { "P1", "P2", "P1" },
            pattern.Matches("P1→P2，P1抽卡 MP1 MP2 LP100 P10 P20")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value));
        var fill = phone.GetMethod("FillDuelHistoryPage", flags);
        var lines = Enumerable.Range(0, 61).Reverse().Select(n => new DuelLogEntry { text = n.ToString() }).ToArray();
        var page = new List<DuelLogEntry>();
        foreach (int index in new[] { 0, 1, 2, 0 })
        {
            Assert.AreEqual(index < 2, fill.Invoke(null, new object[] { lines, index, page }));
            CollectionAssert.AreEqual(lines.Skip(index * 30).Take(30).Reverse(), page);
        }
        var rotation = phone.GetMethod("BoardArtRotation", flags);
        void CheckAngle(CardZone zone, int seat, bool defending, float angle)
        {
            var actual = (UnityEngine.Quaternion)rotation.Invoke(null, new object[] { zone, seat, defending });
            Assert.AreEqual(angle, actual.eulerAngles.z, 0.01f, $"{zone} P{seat + 1} defending={defending}");
        }
        for (int seat = 0; seat < 2; seat++)
        {
            foreach (var zone in new[] { CardZone.Monster, CardZone.BackRow, CardZone.Hand,
                CardZone.Deck, CardZone.ExtraDeck, CardZone.Graveyard })
                CheckAngle(zone, seat, false, seat * 180);
            CheckAngle(CardZone.Monster, seat, true, 90 + seat * 180);
            CheckAngle(CardZone.Banished, seat, false, 90 + seat * 180);
            CheckAngle(CardZone.None, seat, false, 0);
        }
        var type = typeof(EraDuelHost).GetNestedType("BoardCard", System.Reflection.BindingFlags.NonPublic);
        var cards = System.Array.CreateInstance(type, 5);
        void Card(int slot, CardZone zone, int attached = -1, int equipped = -1)
        {
            object card = System.Activator.CreateInstance(type);
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            type.GetField("zone", fields).SetValue(card, zone);
            type.GetField("attachedTo", fields).SetValue(card, attached);
            type.GetField("equippedTo", fields).SetValue(card, equipped);
            cards.SetValue(card, slot);
        }
        Card(0, CardZone.Monster);
        Card(1, CardZone.BackRow, equipped: 0);
        Card(2, CardZone.Attached, attached: 0);
        Card(3, CardZone.Attached, attached: 0);
        // Slot 4 is unused. Its zero-valued indices must not link to slot 0.
        IEnumerable<(string, int)> Links(int source) => (IEnumerable<(string, int)>)
            phone.GetMethod("LinkedCards", flags).Invoke(null, new object[] { cards, source });
        CollectionAssert.AreEqual(new[] { ("materials", 2), ("materials", 3), ("equipment", 1) }, Links(0));
        CollectionAssert.AreEqual(new[] { ("equipped_to", 0) }, Links(1));
        CollectionAssert.AreEqual(new[] { ("attached_to", 0) }, Links(2));
    }

    static void CheckPreviewText(UnityEngine.GameObject prefab)
    {
        Assert.IsNotNull(prefab);
        var missing = new List<string>();
        var labels = prefab.GetComponentsInChildren<TMPro.TMP_Text>(true);
        Assert.IsNotEmpty(labels, prefab.name);
        foreach (var label in labels)
        {
            string caption = new UnityEditor.SerializedObject(label).FindProperty("m_text").stringValue ?? "";
            var plain = System.Text.RegularExpressions.Regex.Replace(caption, "<[^>]*>", "");
            if (!plain.Any(c => c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z') ||
                plain == "Enter text..." || plain == "Option A" || plain == "link here" ||
                plain.Contains("Party Name") || plain.Contains("%%") || plain.StartsWith("deck_builder_"))
                missing.Add(UnityEditor.AnimationUtility.CalculateTransformPath(label.transform, prefab.transform) +
                    " [" + caption + "]");
        }
        foreach (var input in prefab.GetComponentsInChildren<TMPro.TMP_InputField>(true))
            Assert.IsTrue(string.IsNullOrEmpty(input.text), input.name + " must not contain preview data");
        foreach (var hover in prefab.GetComponentsInChildren<scr_HoverableText>(true))
            Assert.IsNotNull(hover.GetComponent<TMPro.TMP_Text>(), hover.name);
        foreach (var button in prefab.GetComponentsInChildren<scr_SelectableText>(true))
            Assert.IsNotNull(button.GetComponent<TMPro.TMP_Text>(), button.name);
        Assert.IsEmpty(missing, prefab.name + " needs English preview text on " + string.Join(", ", missing));
    }

    static void CheckBuilderPages(UnityEngine.GameObject prefab)
    {
        var entry = LoadDuelCanvas("Board/DeckEntry");
        var heading = LoadDuelCanvas("Board/DeckHeading");
        Assert.IsNotNull(entry.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        Assert.IsNotNull(heading.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        var title = heading.transform.Find("Title");
        Assert.IsNotNull(title.GetComponent<scr_HoverableText>());
        Assert.Greater(title.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth, 0f);
        foreach (var control in new[] { entry.transform.Find("Select"),
            entry.transform.Find("Delete"), heading.transform.Find("New"),
            LoadDuelCanvas("Board/DeckButton").transform })
        {
            var button = control.GetComponent<scr_SelectableText>();
            Assert.IsTrue(button.showBrackets, control.name);
            Assert.IsFalse(button.showOptionID, control.name);
        }
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var type = typeof(scr_Menu_DuelCanvas);
        var root = UnityEngine.Object.Instantiate(prefab);
        try
        {
            root.SetActive(false);
            var builder = root.GetComponent<scr_Menu_DeckBuilder>();
            Assert.IsNotNull(builder);
            var lib = builder.librarySection;
            var ed = builder.editorSection;
            var filt = builder.filtersSection;
            var side = builder.sidebarSection;
            var inf = builder.infoSection;
            var hand = builder.testHandSection;
            var dropdowns = root.GetComponentsInChildren<TMPro.TMP_Dropdown>(true);
            foreach (bool initial in new[] { true, false })
            {
                foreach (var dropdown in dropdowns) dropdown.template.gameObject.SetActive(initial);
                lib.libraryPageRoot.gameObject.SetActive(initial);
                ed.editorPageRoot.gameObject.SetActive(initial);
                hand.testHandPageRoot.gameObject.SetActive(initial);
                inf.namePaneRoot.gameObject.SetActive(initial);
                filt.overlayRoot.gameObject.SetActive(initial);
                inf.infoPaneRoot.gameObject.SetActive(initial);
                builder.PrepareInitialVisibility();
                foreach (var dropdown in dropdowns) Assert.IsFalse(dropdown.template.gameObject.activeSelf, dropdown.name);
                type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);
                Assert.IsTrue(lib.libraryPageRoot.gameObject.activeSelf);
                Assert.IsFalse(ed.editorPageRoot.gameObject.activeSelf);
                Assert.IsFalse(hand.testHandPageRoot.gameObject.activeSelf);
                Assert.IsFalse(inf.namePaneRoot.gameObject.activeSelf);
                Assert.IsFalse(filt.overlayRoot.gameObject.activeSelf);
                Assert.IsFalse(inf.infoPaneRoot.gameObject.activeSelf);
            }
            Assert.IsNotNull(inf.deckNameInput.inputField);
            Assert.IsNotNull(inf.deckCommentInput.inputField);
            Assert.IsNotNull(hand.categoryNameInput.inputField);
            Assert.IsNotNull(hand.handPickerInput.inputField);
            Assert.IsNotNull(ed.searchBarInput.self_inputfield);
            Assert.IsNotNull(ed.clearQueryButton);
            Assert.IsNotNull(filt.seriesSearchInput.self_inputfield);
            Assert.IsNotNull(builder.goalEditorSection.nameInput);
            Assert.IsNotNull(hand.calculator.openingPresetDropdown.template);
            Assert.IsNotNull(side.sidebarCard);
            Assert.IsNotNull(side.SidebarPortrait);
            Assert.IsFalse(inf.namePaneRoot.gameObject.activeSelf);
            Assert.IsTrue(inf.namePaneRoot.GetComponent<UnityEngine.UI.Image>().raycastTarget);
            var exit = builder.builderExitRow;
            Assert.AreSame(exit, builder.exitBuilder.transform.parent);
            Assert.Greater(exit.anchorMin.x, 0.95f);
            Assert.Greater(exit.anchorMin.y, 0.9f);
            Assert.Less(ed.testHandButton.transform.GetSiblingIndex(), ed.copyDeckButton.transform.GetSiblingIndex());
            Assert.Less(ed.copyDeckButton.transform.GetSiblingIndex(), ed.saveDeckButton.transform.GetSiblingIndex());
            Assert.Less(ed.deckHeaderRow.GetSiblingIndex(), exit.GetSiblingIndex());
            Assert.AreSame(ed.deckHeaderRow.GetChild(0), ed.deckInfoButton.transform);
            CheckDeckInfoControls(inf.infoMenuContent, builder);
            CheckBuilderHandAndSearch(builder);
            CheckSampleEdits(builder);
            var page = type.GetField("builderPage", flags);
            var showingInfo = type.GetField("showingDeckInfo", flags);
            var filtersOpen = type.GetField("cardFiltersOpen", flags);
            foreach (var state in new[] { "Library", "Deck", "Library", "Deck", "CardFilters", "Deck", "DeckInfo", "Deck",
                "Copy", "DeckInfo", "CopyInfo", "Hand", "DeckInfo", "Library" })
            {
                bool copy = state == "Copy" || state == "CopyInfo";
                bool info = state == "DeckInfo" || state == "CopyInfo";
                bool filtering = state == "CardFilters";
                filtersOpen.SetValue(builder, filtering);
                string name = info || filtering || copy ? "Deck" : state;
                inf.namePaneRoot.gameObject.SetActive(copy);
                showingInfo.SetValue(builder, info || name == "Hand");
                page.SetValue(builder, System.Enum.Parse(page.FieldType, name));
                type.GetMethod("SelectBuilderPage", flags).Invoke(builder, null);
                Assert.AreEqual(name == "Library", lib.libraryPageRoot.gameObject.activeSelf);
                Assert.AreEqual(name == "Library", builder.libraryHeaderRow.gameObject.activeSelf);
                Assert.AreEqual(!filtering, exit.gameObject.activeSelf);
                Assert.AreEqual(copy, inf.namePaneRoot.gameObject.activeSelf, state);
                Assert.AreEqual(info, inf.infoPaneRoot.gameObject.activeSelf, state);
                Assert.AreEqual(info, side.signaturesRoot.gameObject.activeSelf, state);
                Assert.AreEqual(name != "Library" && !info, side.builderDetailsPane.gameObject.activeSelf, state);
                Assert.AreEqual(name != "Library" && !info, side.builderDisplay.gameObject.activeSelf, state);
                Assert.AreEqual(name == "Deck" && !info, side.builderSwitch.gameObject.activeSelf, state);
                Assert.AreEqual(name == "Deck", ed.editorPageRoot.gameObject.activeSelf);
                Assert.AreEqual(name == "Hand", hand.testHandPageRoot.gameObject.activeSelf);
                Assert.AreEqual(filtering, filt.overlayRoot.gameObject.activeSelf, state);
            }
            CheckFieldWrapping((UnityEngine.RectTransform)side.cardDetails.memberFields.root.transform);
            CheckDeckSelect(lib, builder.transform);
            CheckLibraryFilters(builder);
            var terms = (System.Collections.Generic.Dictionary<int, string[]>)type.GetMethod("BuildBuilderSearchTerms",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, new object[] { DuelCatalog.Current });
            CollectionAssert.Contains(terms[62962630], "Branded");
            CollectionAssert.Contains(terms[44362883], "Branded");
            CollectionAssert.DoesNotContain(terms[62962630], "62962630");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void CheckSampleEdits(scr_Menu_DuelCanvas phone)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var type = typeof(scr_Menu_DuelCanvas);
        var main = DuelCatalog.Current.AllCards.Where(c => DuelDecks.Deckable(c) && c.recipe == null).Take(2).ToArray();
        var extra = DuelCatalog.Current.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe != null);
        var deck = new DuelDecks.Draft { Ruleset = DuelDecks.Ruleset.NoRules };
        Assert.IsTrue(deck.Add(main[0]));
        Assert.IsTrue(deck.Add(main[1]));
        Assert.IsTrue(deck.Add(main[1]));
        Assert.IsTrue(deck.Add(extra));
        string before = deck.Json();
        type.GetField("draft", flags).SetValue(phone, deck);
        var hand = (List<CardsDB.CardInfo>)type.GetField("sampleHand", flags).GetValue(phone);
        var add = type.GetMethod("TryAddSample", flags);
        bool TryAdd(CardsDB.CardInfo card) => (bool)add.Invoke(phone, new object[] { card });
        Assert.IsFalse(TryAdd(extra));
        Assert.IsTrue(TryAdd(new CardsDB.CardInfo { id = 0 }));
        Assert.IsTrue(TryAdd(main[0]));
        Assert.IsFalse(TryAdd(main[0]), "Cannot reuse the only copy.");
        Assert.IsTrue(TryAdd(main[1]));
        Assert.IsFalse(TryAdd(main[1]), "The hand already has as many cards as the main deck.");
        hand.RemoveAt(0);
        Assert.IsTrue(TryAdd(main[1]));
        CollectionAssert.AreEqual(new[] { main[0].id, main[1].id, main[1].id }, hand.Select(c => c.id));
        Assert.AreEqual(before, deck.Json());
        hand.Clear();
        type.GetField("draft", flags).SetValue(phone, null);
    }

    static void CheckFieldWrapping(UnityEngine.RectTransform template)
    {
        var group = UnityEngine.Object.Instantiate(template);
        try
        {
            group.gameObject.SetActive(true);
            var layout = group.GetComponent<DuelFieldLayout>();
            var children = new UnityEngine.RectTransform[3];
            for (int i = 0; i < children.Length; ++i)
            {
                var item = new UnityEngine.GameObject("Field", typeof(UnityEngine.RectTransform),
                    typeof(UnityEngine.UI.LayoutElement));
                children[i] = (UnityEngine.RectTransform)item.transform;
                children[i].SetParent(group, false);
                var size = item.GetComponent<UnityEngine.UI.LayoutElement>();
                size.preferredWidth = 80;
                size.preferredHeight = 30;
            }
            void Fit(float width)
            {
                group.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, width);
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(group);
            }
            Fit(300);
            float singleLine = layout.preferredHeight;
            Assert.Greater(singleLine, 0);
            Assert.AreEqual(children[0].anchoredPosition.y, children[2].anchoredPosition.y);
            Assert.Greater(children[1].anchoredPosition.x, children[0].anchoredPosition.x);
            Fit(190);
            Assert.AreEqual(children[0].anchoredPosition.y, children[1].anchoredPosition.y);
            Assert.Less(children[2].anchoredPosition.y, children[0].anchoredPosition.y);
            Assert.Greater(layout.preferredHeight, singleLine);
            Fit(60);
            Assert.LessOrEqual(children[0].rect.width, group.rect.width);
        }
        finally { UnityEngine.Object.DestroyImmediate(group.gameObject); }
    }

    static EraDuelHost RoundTrip(EraDuelHost host)
    {
        var json = JsonConvert.SerializeObject(host.Save);
        var copy = JsonConvert.DeserializeObject<EraDuelSave>(json);
        var restored = EraDuelHost.Restore(copy);
        Assert.AreSame(copy, restored.Save);
        Assert.AreEqual(host.Save.moves.Count, restored.Save.moves.Count, "Replay must not record moves again");
        Assert.AreEqual(host.Status, restored.Status);
        CollectionAssert.AreEqual(host.History(true).ToArray(),restored.History(true).ToArray());
        CollectionAssert.AreEqual(host.Board().ToArray(), restored.Board().ToArray());
        CollectionAssert.AreEqual(host.Options().Select(row => row.label).ToArray(),
            restored.Options().Select(row => row.label).ToArray());
        Assert.IsFalse(restored.Busy);
        return restored;
    }

    static void Play(EraDuelHost host, string text)
    {
        var row = host.Options().FirstOrDefault(r => r.run != null && r.label.Contains(text));
        Assert.IsNotNull(row.run, text + " at " + host.Status);
        row.run();
    }

    [Test]
    public static void DuelBoardResponses()
    {
        CheckChainHistory();
        CheckPublicCardHistory();
        CheckPhaseRequest();
        DuelMatchControls();
        DuelTimingHintChecks.MatchesControllerRelativeTiming(21744288, "summon", 0, 4);
        DuelTimingHintChecks.MatchesControllerRelativeTiming(0, "unhinted", 0, 0);
        DuelTimingHintChecks.DistinguishesEventOffersFromFreeChain(94145021, "lock", true);
    }

    // A label enabled during a click can receive OnPointerMove in the same EventSystem update, before Start.
    [Test]
    public static void HoverableTextBeforeStart()
    {
        const System.Reflection.BindingFlags instance =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var handlerField = typeof(scr_HoverableText).GetField("Handler", instance);
        var textField = typeof(scr_HoverableText).GetField("m_TextMeshPro", instance);
        foreach (bool withHandler in new[] { false, true })
        {
            var root = new UnityEngine.GameObject("Hoverable before Start check", typeof(UnityEngine.Canvas));
            try
            {
                var tooltips = withHandler ? root.AddComponent<scr_Canvas_tooltipHandler>() : null;
                var label = new UnityEngine.GameObject("Label", typeof(UnityEngine.RectTransform));
                label.transform.SetParent(root.transform, false);
                var text = label.AddComponent<TMPro.TextMeshProUGUI>();
                var hover = label.AddComponent<scr_HoverableText>();
                textField.SetValue(hover, text);
                Assert.IsNull(handlerField.GetValue(hover), "Start must not have run");
                Assert.DoesNotThrow(() => hover.OnPointerMove(null), "handler present: " + withHandler);
                Assert.AreSame(tooltips, handlerField.GetValue(hover) as scr_Canvas_tooltipHandler,
                    "hover resolves the parent canvas tooltip handler");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }

    [Test]
    public static void CheckCardImageSpritePortrait()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic;
        const System.Reflection.BindingFlags instance = hidden | System.Reflection.BindingFlags.Instance;
        var root = new UnityEngine.GameObject("ImageSprite card portrait check", typeof(UnityEngine.Canvas));
        var tex = new UnityEngine.Texture2D(300, 300, UnityEngine.TextureFormat.RGBA32, false);
        var ovTex = new UnityEngine.Texture2D(64, 64, UnityEngine.TextureFormat.RGBA32, false);
        var sprite = UnityEngine.Sprite.Create(tex, new UnityEngine.Rect(0, 0, 300, 300), UnityEngine.Vector2.one * 0.5f);
        var ovSprite = UnityEngine.Sprite.Create(ovTex, new UnityEngine.Rect(0, 0, 64, 64), UnityEngine.Vector2.one * 0.5f);
        try
        {
            var rootRect = root.GetComponent<UnityEngine.RectTransform>();
            rootRect.sizeDelta = new UnityEngine.Vector2(1920f, 1080f);
            var handler = new PortraitManager.CharaPortrait_ImageSprite
            {
                portrait_offset_x = 30f,
                portrait_offset_y = -8f,
                portrait_offset_size = 2.5f
            };
            var overlays = new List<PortraitOverlayDraw>
            {
                new PortraitOverlayDraw { Sprite = ovSprite, Anchor = PortraitOverlayAnchor.BottomLeft, OffsetX = 10f, OffsetY = 10f, Scale = 1f }
            };
            var token = new CardsDB.CardInfo { id = 100069, name = "Duelist 2", type = "Token", race = "Warrior", attribute = CardAttribute.EARTH, level = 1 };
            var portraitPrefab = LoadDuelCanvas("Board/Portrait");
            var boardTilePrefab = LoadDuelCanvas("Board/DuelBoardTile");
            Assert.IsNotNull(portraitPrefab);
            Assert.IsNotNull(boardTilePrefab);
            var viewType = typeof(DuelCardView);
            var awakeMethod = typeof(scr_CharPortraitBox).GetMethod("Awake", instance);

            void VerifyCardPortrait(DuelCardView.DisplayMode mode, UnityEngine.Vector2 cardSize, float zRotation, bool useBoardTile)
            {
                UnityEngine.RectTransform holderRect;
                UnityEngine.Transform cardParent;
                if (useBoardTile)
                {
                    var tileObj = UnityEngine.Object.Instantiate(boardTilePrefab, root.transform, false);
                    holderRect = tileObj.GetComponent<UnityEngine.RectTransform>();
                    holderRect.sizeDelta = cardSize;
                    cardParent = tileObj.transform.Find("Art");
                    cardParent.GetComponent<UnityEngine.UI.Image>().enabled = false;
                    cardParent.localRotation = UnityEngine.Quaternion.Euler(0f, 0f, zRotation);
                }
                else
                {
                    var holder = new UnityEngine.GameObject("Card_" + mode, typeof(UnityEngine.RectTransform));
                    holder.transform.SetParent(root.transform, false);
                    holderRect = holder.GetComponent<UnityEngine.RectTransform>();
                    holderRect.sizeDelta = cardSize;
                    holderRect.localRotation = UnityEngine.Quaternion.Euler(0f, 0f, zRotation);
                    cardParent = holder.transform;
                }

                var view = (DuelCardView)viewType.GetMethod("CreateFrom", hidden | System.Reflection.BindingFlags.Static)
                    .Invoke(null, new object[] { LoadDuelCanvas("Card/DuelCardView").GetComponent<prefab_DuelCardView>(), cardParent, mode });
                viewType.GetMethod("Fit", instance).Invoke(view, null);
                viewType.GetMethod("Bind", instance).Invoke(view, new object[] { token, null, null, null, false, true });

                var art = (UnityEngine.UI.Image)viewType.GetField("art", instance).GetValue(view);
                Assert.IsFalse(art.enabled, $"{mode}: card art Image should be disabled in portrait mode");

                var box = UnityEngine.Object.Instantiate(portraitPrefab, art.transform, false).GetComponent<scr_CharPortraitBox>();
                awakeMethod.Invoke(box, null);
                box.gameObject.SetActive(true);
                box.picture.sprite = sprite;
                box.picture.gameObject.SetActive(true);
                box.UpdateAnchor(handler);
                box.SetSpriteOverlays(overlays);

                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(holderRect);
                UnityEngine.Canvas.ForceUpdateCanvases();

                var artRect = art.rectTransform.rect;
                var boxRect = box.GetComponent<UnityEngine.RectTransform>().rect;
                var picRect = box.picture.rectTransform.rect;

                Assert.Greater(artRect.width, cardSize.x * 0.5f, $"{mode}: art width {artRect.width}");
                Assert.Greater(artRect.height, cardSize.y * 0.5f, $"{mode}: art height {artRect.height}");
                Assert.Greater(boxRect.width, cardSize.x * 0.5f, $"{mode}: portrait box width {boxRect.width}");
                Assert.Greater(boxRect.height, cardSize.y * 0.5f, $"{mode}: portrait box height {boxRect.height}");
                Assert.IsTrue(box.picture.gameObject.activeInHierarchy, $"{mode}: picture should be active");
                Assert.IsTrue(box.picture_fitter.enabled, $"{mode}: ImageSprite in envelopeImages box should use picture_fitter");
                Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent, box.picture_fitter.aspectMode, mode.ToString());
                Assert.AreEqual(UnityEngine.Vector3.one, box.picture.rectTransform.localScale, $"{mode}: fitted ImageSprite scale");
                Assert.GreaterOrEqual(picRect.width, boxRect.width - 1f, $"{mode}: picture width {picRect.width} < box {boxRect.width}");
                Assert.GreaterOrEqual(picRect.height, boxRect.height - 1f, $"{mode}: picture height {picRect.height} < box {boxRect.height}");
                Assert.AreEqual(1f, picRect.width / picRect.height, 0.02f, $"{mode}: fitted aspect ratio");

                // Overlays should stay suppressed on envelopeImages card portrait boxes.
                var overlayList = (List<UnityEngine.UI.Image>)typeof(scr_CharPortraitBox).GetField("_spriteOverlays", instance).GetValue(box);
                Assert.AreEqual(0, overlayList.Count, $"{mode}: card portrait should suppress native-scale overlays");
            }

            VerifyCardPortrait(DuelCardView.DisplayMode.Small, new UnityEngine.Vector2(91.2f, 133f), 180f, true);
            VerifyCardPortrait(DuelCardView.DisplayMode.Large, new UnityEngine.Vector2(380f, 555f), 0f, false);

            // Standard portrait box (envelopeImages = false) must keep native offsets, scale, and overlays for ImageSprite.
            var standardPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/Scenes/GameLoop/CharPortraitBox.prefab");
            Assert.IsNotNull(standardPrefab);
            var standardBox = UnityEngine.Object.Instantiate(standardPrefab, root.transform, false).GetComponent<scr_CharPortraitBox>();
            standardBox.isCurrentTargetBox = false;
            standardBox.isCurrentTargetEXBox = false;
            awakeMethod.Invoke(standardBox, null);
            standardBox.picture.sprite = sprite;
            standardBox.picture.gameObject.SetActive(true);
            standardBox.UpdateAnchor(handler);
            standardBox.SetSpriteOverlays(overlays);

            Assert.IsFalse(standardBox.picture_fitter.enabled, "Standard box should not fit ImageSprite");
            Assert.AreEqual(new UnityEngine.Vector3(2.5f, 2.5f, 2.5f), standardBox.picture.rectTransform.localScale);
            Assert.AreEqual(new UnityEngine.Vector2(30f, -8f), standardBox.picture.rectTransform.anchoredPosition);
            var stdOverlays = (List<UnityEngine.UI.Image>)typeof(scr_CharPortraitBox).GetField("_spriteOverlays", instance).GetValue(standardBox);
            Assert.AreEqual(1, stdOverlays.Count);
            Assert.IsTrue(stdOverlays[0].gameObject.activeSelf);

            // Inactive portrait boxes must defer Draw instead of failing StartCoroutine, and mark pending redraw on mid-draw disable.
            var pendingField = typeof(scr_CharPortraitBox).GetField("_pendingRedraw", instance);
            var onDisableMethod = typeof(scr_CharPortraitBox).GetMethod("OnDisable", instance);
            var deferredHolder = new UnityEngine.GameObject("DeferredPortraitHolder", typeof(UnityEngine.RectTransform));
            deferredHolder.transform.SetParent(root.transform, false);
            var deferredBox = UnityEngine.Object.Instantiate(portraitPrefab, deferredHolder.transform, false).GetComponent<scr_CharPortraitBox>();
            awakeMethod.Invoke(deferredBox, null);
            deferredHolder.SetActive(false);
            System.Collections.IEnumerator DummyRoutine() { yield return null; }
            deferredBox.Draw(DummyRoutine());
            Assert.IsTrue((bool)pendingField.GetValue(deferredBox), "Draw on an inactive portrait box should queue _pendingRedraw");
            Assert.IsNull(deferredBox.currentlyRunning);
            deferredHolder.SetActive(true);
            deferredBox.Draw(DummyRoutine());
            Assert.IsFalse((bool)pendingField.GetValue(deferredBox), "Active Draw should clear _pendingRedraw");
            Assert.IsNotNull(deferredBox.currentlyRunning, "Yielding coroutine should be tracked while running");
            deferredHolder.SetActive(false);
            onDisableMethod.Invoke(deferredBox, null);
            Assert.IsTrue((bool)pendingField.GetValue(deferredBox), "Disabling mid-draw should queue _pendingRedraw for resume");
            Assert.IsNull(deferredBox.currentlyRunning, "OnDisable should clear stopped coroutine handle");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(sprite);
            UnityEngine.Object.DestroyImmediate(ovSprite);
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(ovTex);
        }
    }

    static void CheckPublicCardHistory()
    {
        var deck = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        EraDuelHost host = null;
        DuelState Start()
        {
            host = new EraDuelHost(deck, deck, new EraDuelRoster(), "Fixture", "Fixture");
            return (DuelState)typeof(EraDuelHost).GetField("state", flags).GetValue(host);
        }
        void Execute(Kind kind, int source = -1, int target = -1, string ability = null)
        {
            var args = new object[] { null };
            typeof(EraDuelHost).GetMethod("BoardOptions", flags).Invoke(host, args);
            var offers = (IReadOnlyList<Move>)args[0];
            int index = Enumerable.Range(0, offers.Count).FirstOrDefault(i => offers[i].kind == kind &&
                (source < 0 || offers[i].slot == source) && (target < 0 || offers[i].target == target) &&
                (ability == null || offers[i].ability == ability));
            var offer = offers[index];
            Assert.AreEqual(kind, offer.kind);
            if (source >= 0) Assert.AreEqual(source, offer.slot);
            if (target >= 0) Assert.AreEqual(target, offer.target);
            if (ability != null) Assert.AreEqual(ability, offer.ability);
            host.Options()[index].run();
        }
        var state = Start();
        int search = state.Add(61976639, 0, CardZone.Hand);
        int result = state.Add(37582948, 0, CardZone.Deck);
        Execute(Kind.Activate, search, ability: "find");
        Execute(Kind.Resolve);
        if (state.PendingChoice) Execute(Kind.Accept, result);
        Assert.AreEqual(CardZone.Hand, state.Zone(result));
        Assert.AreEqual(0, state.VisibleId(1, result));
        Assert.IsTrue(host.Save.log.Any(e => e.text.Contains("Search " + DuelNames.Card(deck.GetDefinition(37582948)) + " · Deck → Hand")));
        Assert.IsFalse(host.Save.log.Any(e => e.text.Contains(" · Target ")));

        state = Start();
        int draw = state.Add(70368879, 0, CardZone.Hand);
        state.Add(37582948, 0, CardZone.Deck);
        Execute(Kind.Activate, draw);
        Execute(Kind.Resolve);
        Assert.IsTrue(host.Save.log.Any(e => e.text == "P1 · Draw card"));
        Assert.IsFalse(host.Save.log.Any(e => e.text.Contains(DuelNames.Card(deck.GetDefinition(37582948)))));

        state = Start();
        int channel = state.Add(35487920, 0, CardZone.BackRow);
        int grave = state.Add(36326160, 0, CardZone.Graveyard);
        state.BeginPhase(Phase.End);
        Execute(Kind.Activate, channel, grave, "retrieve");
        string name = DuelNames.Card(deck.GetDefinition(36326160));
        Assert.IsTrue(host.Save.log.Any(e => e.continuation && e.text.EndsWith("Target · P1 · Graveyard · " + name)));
        Execute(Kind.Resolve);
        Assert.AreEqual(0, state.VisibleId(1, grave));
        Assert.IsTrue(host.Save.log.Any(e => e.text.Contains("Recover " + name + " · Graveyard → Hand")));

        state = Start();
        int baronne = state.Add(84815190, 0, CardZone.Monster);
        int hidden = state.Add(70368879, 1, CardZone.BackRow, false);
        Execute(Kind.Activate, baronne, hidden);
        var concealed = host.Save.log.Single(e => e.text.Contains("Target · P2 · S/T "));
        StringAssert.EndsWith(" · Hidden", concealed.text);
        Execute(Kind.Resolve);
        StringAssert.EndsWith(" · Hidden", concealed.text);

        state = Start();
        int shaulas = state.Add(42125140, 0, CardZone.Monster);
        state.Add(75003700, 0, CardZone.Graveyard);
        state.Add(75003700, 0, CardZone.Graveyard);
        Execute(Kind.Activate, shaulas, ability: "shuffle");
        var targets = host.Save.log.Where(e => e.text.Contains(" · Target ")).ToArray();
        Assert.AreEqual(3, targets.Length);
        StringAssert.Contains("Target 1 · P1 · Graveyard", targets[0].text);
        StringAssert.Contains("Target 2 · P1 · Graveyard", targets[1].text);
        StringAssert.Contains("Target 3 · P1 · M" + (state.MonsterPosition(shaulas) + 1), targets[2].text);
        Assert.IsTrue(targets.All(e => e.continuation));
    }

    static void CheckPhaseRequest()
    {
        var twins = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var responders = DuelCatalog.Current.FromYdk("#main\n23434538\n23434538\n23434538\n49036338\n49036338");
        var host = new EraDuelHost(twins, responders, new EraDuelRoster(), "Fixture", "Fixture");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        object Call(string method, params object[] args) => typeof(EraDuelHost).GetMethod(method, flags).Invoke(host, args);
        object Value(string key) => typeof(EraDuelHost).GetProperty(key, flags).GetValue(host);
        IReadOnlyList<Move> Offers()
        {
            var args = new object[] { null };
            Call("LiveBoardOptions", args);
            return (IReadOnlyList<Move>)args[0];
        }
        Move End() => Offers().Single(m => m.kind == Kind.Phase && m.target == (int)Phase.End);
        Assert.AreEqual(false, Call("ReviewPhase", End()), "Maxx C has no Main End hint");
        Call("CommitBoardChoice", Offers().Single(m => m.kind == Kind.Review));
        Call("CycleBoardTiming");
        Call("CycleBoardTiming");
        Call("CommitBoardChoice", Offers().Single(m => m.kind == Kind.Review));
        Assert.AreEqual(true, Call("ReviewPhase", End()));
        var choices = Offers();
        Assert.AreEqual(true, Value("BoardResponding"));
        Assert.IsTrue(choices.Any(m => m.kind == Kind.Activate));
        host = RoundTrip(host);
        choices = Offers();
        Assert.AreEqual(true, Value("BoardResponding"), "Reload preserves timing and phase intent");
        Call("CommitBoardChoice", choices.Single(m => m.kind == Kind.Review));
        choices = Offers();
        var resume = choices[(int)Value("BoardAuto")];
        Assert.AreEqual(Kind.Phase, resume.kind);
        Assert.AreEqual((int)Phase.End, resume.target);
        Assert.AreEqual(false, Call("ReviewPhase", resume));
    }

    static void CheckChainHistory()
    {
        const int ki = 36326160, ash = 14558128;
        var twins = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var response = DuelCatalog.Current.FromYdk("#main\n14558128\n14558128\n14558128\n49036338\n49036338");
        var host = new EraDuelHost(twins, response, new EraDuelRoster(), "Fixture", "Fixture");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        object Value(string key) => typeof(EraDuelHost).GetProperty(key, flags).GetValue(host);
        void Cycle() => typeof(EraDuelHost).GetMethod("CycleBoardTiming", flags).Invoke(host, null);
        void CheckWindow(bool ask, Kind automatic = Kind.Invalid)
        {
            var args = new object[] { null };
            typeof(EraDuelHost).GetMethod("LiveBoardOptions", flags).Invoke(host, args);
            var moves = (IReadOnlyList<Move>)args[0];
            int index = (int)Value("BoardAuto");
            Assert.AreEqual(ask, Value("BoardResponding"), host.Status);
            Assert.AreEqual(automatic, index < 0 ? Kind.Invalid : moves[index].kind, host.Status);
        }
        void Offer(Kind kind, int id = 0)
        {
            var args = new object[] { null };
            typeof(EraDuelHost).GetMethod("BoardOptions", flags).Invoke(host, args);
            var offers = (IReadOnlyList<Move>)args[0];
            int i = Enumerable.Range(0, offers.Count).First(n => offers[n].kind == kind &&
                (id == 0 || host.Save.initialCards[offers[n].slot] == id));
            host.Options()[i].run();
        }
        Offer(Kind.Normal, ki);
        CheckWindow(true);
        Offer(Kind.Activate, ki);
        CheckWindow(false, Kind.Review);
        Offer(Kind.Review);
        CheckWindow(true);
        Cycle();
        CheckWindow(false, Kind.Review);
        Cycle();
        CheckWindow(true);
        Cycle();
        Offer(Kind.Activate, ash);
        var cost = host.Save.log.Last();
        Assert.AreEqual(2, cost.player);
        Assert.IsTrue(cost.continuation);
        StringAssert.Contains("COST Discarded", cost.text);
        var activation = host.Save.log.Last(e => e.effectNumber > 0);
        Assert.IsFalse(activation.continuation);
        StringAssert.Contains("C2 Activate", activation.text);
        CheckWindow(false, Kind.Resolve);
        Offer(Kind.Resolve);
        CheckWindow(false, Kind.Resolve);
        Offer(Kind.Resolve);
        var steps = host.Save.log.Where(e => e.effectNumber > 0).ToArray();
        CollectionAssert.AreEqual(new[] { 1, 2, 2, 2, 1 }, steps.Select(e => e.player));
        StringAssert.Contains("C2 Resolve", steps[2].text);
        StringAssert.Contains("Negate link C1", steps[3].text);
        Assert.IsTrue(steps[3].continuation);
        StringAssert.Contains("C1 Resolve", steps[4].text);
        Assert.AreEqual("P1 · Negated", host.Save.log.Last().text);
        Assert.IsTrue(host.Save.log.Last().continuation);
        var tooltip = typeof(EraDuelHost).GetMethod("BoardEffectTooltip", flags);
        Assert.AreEqual(DuelNames.EffectTooltip(response.GetDefinition(ash), 0),
            tooltip.Invoke(host, new object[] { activation.effectSlot, activation.effectNumber - 1 }));
    }

    static void CheckComboExecution()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var twins = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var frames = DuelCatalog.Current.FromYdk("#main\n38814750\n38814750\n38814750\n49036338\n49036338");
        var goal = new DuelDecks.Goal { Name = "Twin columns" };
        goal.Requirements.Add(new DuelDecks.Requirement { CardId = 36326160, Zone = CardZone.Monster, Column = 4 });
        goal.Requirements.Add(new DuelDecks.Requirement { CardId = 73810864, Zone = CardZone.Monster, Column = 0 });
        EraDuelHost Start(bool bot) => new EraDuelHost(twins, frames, new EraDuelRoster(),
            "Fixture", "Fixture", bot, false);
        EraDuelHost host = Start(false);
        object Call(string method, params object[] args) =>
            typeof(EraDuelHost).GetMethod(method, flags).Invoke(host, args);
        object Value(string property) => typeof(EraDuelHost).GetProperty(property, flags).GetValue(host);
        object Calculate()
        {
            var task = (System.Threading.Tasks.Task)Call("CalculateGoalAsync", System.Threading.CancellationToken.None, goal);
            task.GetAwaiter().GetResult();
            var hints = (System.Collections.IList)task.GetType().GetProperty("Result").GetValue(task);
            Assert.IsNotEmpty(hints, "The two twins can reach the required columns from hand.");
            return hints[0];
        }
        void Advance(Kind kind)
        {
            int before = host.Save.moves.Count;
            Assert.AreEqual(true, Call("StepCombo"), host.Status + " / " + Value("ComboReason"));
            Assert.AreEqual(before + 1, host.Save.moves.Count);
            Assert.AreEqual(kind, host.Save.moves.Last().kind);
        }

        var route = Calculate();
        Assert.AreEqual(true, Call("StartCombo", route));
        Assert.AreEqual(0, Value("ComboStepIndex"));
        Call("StopCombo");
        Assert.AreEqual("stopped", Value("ComboStatus"));
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.IsEmpty(host.Save.moves);
        var commands = (List<Move>)route.GetType().GetField("moves", flags).GetValue(route);
        var first = commands[0];
        var invalid = first;
        invalid.columns = new[] { 99 };
        commands[0] = invalid;
        Assert.AreEqual(true, Call("StartCombo", route));
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.AreEqual("reasonChanged", Value("ComboReason"));
        Assert.IsEmpty(host.Save.moves, "An invalid location must fail on a fork before paying any cost.");
        commands[0] = first;
        Assert.AreEqual(true, Call("StartCombo", route));
        Advance(Kind.Normal);
        Assert.AreEqual(1, Value("ComboStepIndex"));
        var original = host;
        host = RoundTrip(host);
        Assert.IsNull(Value("RunningCombo"));
        Assert.AreEqual(false, Call("StartCombo", route), "A restored session cannot resume stale execution.");
        host = original;
        Advance(Kind.Activate);
        Advance(Kind.Review);
        Assert.AreEqual("waiting", Value("ComboStatus"));
        Assert.AreEqual(false, Call("StepCombo"), "Gamma's owner must choose whether to respond.");
        Play(host, "Review responses");
        Advance(Kind.Resolve);
        Advance(Kind.Accept);
        Assert.AreEqual("completed", Value("ComboStatus"));
        Assert.AreEqual(false, Call("StartCombo", route), "A previous board revision cannot be replayed.");
        host = RoundTrip(host);
        var state = (DuelState)typeof(EraDuelHost).GetField("state", flags).GetValue(host);
        Assert.IsTrue(goal.Matches(state, 0), "Exact placements must survive ordinary journal replay.");

        // In practice the same response belongs to the existing bot. Its private
        // Driver choice must never be consumed as a planned twin selection.
        host = Start(true);
        Assert.AreEqual(true, Call("StartCombo", Calculate()));
        Advance(Kind.Normal);
        Advance(Kind.Activate);
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.IsTrue(host.StepBot());
        Assert.AreEqual(Kind.Review, host.Save.moves.Last().kind);
        Assert.IsTrue(host.StepBot());
        Assert.AreEqual(Kind.Activate, host.Save.moves.Last().kind);
        Advance(Kind.Resolve);
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.IsTrue(host.StepBot());
        Assert.AreEqual(Kind.Accept, host.Save.moves.Last().kind);
        int committed = host.Save.moves.Count;
        Assert.AreEqual(false, Call("StepCombo"));
        Assert.AreEqual("interrupted", Value("ComboStatus"));
        Assert.AreEqual("reasonNegated", Value("ComboReason"));
        Assert.IsNull(Value("RunningCombo"));
        Assert.AreEqual(committed, host.Save.moves.Count);
        RoundTrip(host);
    }

    static void CheckBoardSelection()
    {
        var paidAttack = new DuelBoardSelection(new[] {
            new Move(Kind.Attack, 7, 2, new[] { 0 }),
            new Move(Kind.Attack, 7, 3, new[] { 1 }),
            new Move(Kind.Attack, 7, -1, new[] { 0 })
        }, 0, true);
        CollectionAssert.AreEquivalent(new[] { 0, 1 }, paidAttack.Eligible);
        Assert.IsTrue(paidAttack.Toggle(0) && paidAttack.Advance());
        CollectionAssert.AreEqual(new[] { 2 }, paidAttack.Eligible);
        Assert.IsTrue(paidAttack.Toggle(2));
        CollectionAssert.AreEqual(new[] { 0 }, paidAttack.Matches);
        var moves = new[] {
            default(Move), new Move(Kind.Review),
            new Move(Kind.Summon, 7, materials: new[] { 0, 1 }),
            new Move(Kind.Summon, 7, materials: new[] { 0, 2, 3 }),
            new Move(Kind.SummonDefense, 7, materials: new[] { 0, 1 }),
            new Move(Kind.Normal, 7), new Move(Kind.Set, 7),
            new Move(Kind.Attack, 7), new Move(Kind.Attack, 7, 0), new Move(Kind.Attack, 7, 1),
            new Move(Kind.Protect, 7), new Move(Kind.Protect, 7, 2), new Move(Kind.Protect, 7, 3),
            new Move(Kind.Position, 7), new Move(Kind.Summon, 8)
        };
        CollectionAssert.IsEmpty(DuelBoardSelection.Groups(moves, 0), "Prompt row has a default slot of zero");
        CollectionAssert.IsEmpty(DuelBoardSelection.Groups(moves, -1));
        CollectionAssert.AreEqual(new[] { 2, 5, 6, 7, 8, 10, 11, 13 }, DuelBoardSelection.Groups(moves, 7),
            "Special summon has one command before placement.");
        var picks = new DuelBoardSelection(moves, 2);
        Assert.AreEqual(2, picks.Minimum);
        Assert.AreEqual(3, picks.Maximum);
        Assert.IsTrue(picks.Toggle(2));
        Assert.AreEqual(3, picks.Minimum);
        CollectionAssert.AreEquivalent(new[] { 0, 3 }, picks.Eligible);
        Assert.IsFalse(picks.Toggle(1), "Can't combine materials from incompatible offers");
        Assert.IsTrue(picks.Toggle(0));
        CollectionAssert.IsEmpty(picks.Matches);
        Assert.IsTrue(picks.Toggle(3));
        CollectionAssert.AreEqual(new[] { 2, 0, 3 }, picks.Selected);
        CollectionAssert.AreEqual(new[] { 3 }, picks.Matches);
        Assert.IsTrue(picks.Toggle(2));
        Assert.IsTrue(picks.Toggle(3));
        CollectionAssert.AreEqual(new[] { 2, 3 }, picks.Candidates);
        Assert.IsTrue(picks.Toggle(1));
        CollectionAssert.AreEqual(new[] { 2 }, picks.Matches);
        picks.Clear();
        CollectionAssert.IsEmpty(picks.Selected);
        CollectionAssert.IsEmpty(picks.Matches);
        CollectionAssert.AreEqual(new[] { 7 }, new DuelBoardSelection(moves, 7).Matches);
        CollectionAssert.AreEqual(new[] { 0, 1 }, new DuelBoardSelection(moves, 8).Eligible);
        CollectionAssert.AreEqual(new[] { 2, 3 }, new DuelBoardSelection(moves, 11).Eligible);

        var choices = new[] {
            new Move(Kind.Activate, 4, 1) { cost = 0, secondTarget = -1, ability = "A" },
            new Move(Kind.Activate, 4, 0) { cost = 1, secondTarget = -1, ability = "A" },
            new Move(Kind.Activate, 4, 1, new[] { 0, 2 }) { cost = 0, targets = new[] { 1, 3 }, ability = "A" },
            new Move(Kind.Activate, 4, 4) { cost = 4, secondTarget = 2, ability = "B", abilityIndex = 1 },
            new Move(Kind.Activate, 4) { cost = 4, secondTarget = -1, ability = "C", abilityIndex = 2 },
            new Move(Kind.Accept, 5, materials: new[] { 0, 2 }),
            new Move(Kind.Accept, 5, materials: new[] { 1, 2 }),
            new Move(Kind.Accept, 6), new Move(Kind.Decline)
        };
        CollectionAssert.AreEqual(new[] { 0, 3, 4 }, DuelBoardSelection.Groups(choices, 4));
        var effect = new DuelBoardSelection(choices, 0);
        Assert.IsTrue(effect.Toggle(1));
        Assert.IsTrue(effect.Toggle(0));
        CollectionAssert.AreEqual(new[] { 0, 1 }, effect.Matches, "Preserve both payment/target orders");
        CollectionAssert.AreEqual(new[] { 2, 3 }, effect.Eligible, "A larger legal group can still be chosen");
        Assert.IsTrue(effect.Toggle(3));
        CollectionAssert.IsEmpty(effect.Matches);
        Assert.IsTrue(effect.Toggle(2));
        CollectionAssert.AreEqual(new[] { 2 }, effect.Matches);
        CollectionAssert.AreEqual(new[] { 4, 2 }, new DuelBoardSelection(choices, 3).Eligible);
        CollectionAssert.AreEqual(new[] { 4 }, new DuelBoardSelection(choices, 4).Matches);
        var fusion = new DuelBoardSelection(choices, 5);
        CollectionAssert.AreEqual(new[] { 5, 6 }, fusion.Candidates);
        Assert.IsTrue(fusion.Toggle(1));
        CollectionAssert.AreEqual(new[] { 2 }, fusion.Eligible);
        // A top-of-deck offer is accepted directly. Never ask for another card
        // or use default scalar fields as card slots.
        CollectionAssert.AreEqual(new[] { 7 }, new DuelBoardSelection(choices, 7).Matches);

        var stages = new DuelBoardSelection(choices, 0, true);
        Assert.AreEqual("cost", stages.StageLabel);
        Assert.IsFalse(stages.Advance());
        Assert.IsTrue(stages.Toggle(1) && stages.Advance());
        CollectionAssert.AreEqual(new[] { 0 }, stages.Eligible);
        Assert.IsTrue(stages.Toggle(0));
        CollectionAssert.AreEqual(new[] { 1 }, stages.Matches);

        Move Pair(int id, int first, int second)
        {
            object move = new Move(Kind.Activate, 8, first) { secondTarget = second, cost = -1 };
            typeof(Move).GetField("boardCardId", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).SetValue(move, id);
            return (Move)move;
        }
        var pair = new[] { Pair(29301450, 2, 4), Pair(29301450, 4, 2) };
        var ordered = new DuelBoardSelection(pair, 0, true);
        Assert.IsTrue(ordered.Toggle(4) && ordered.Advance());
        Assert.AreEqual("second target", ordered.StageLabel);
        Assert.IsTrue(ordered.Toggle(2));
        CollectionAssert.AreEqual(new[] { 1 }, ordered.Matches);
        var together = new DuelBoardSelection(new[] { Pair(5800323, 2, 4), Pair(5800323, 4, 2) }, 0, true);
        Assert.IsTrue(together.Toggle(4) && together.Toggle(2));
        Assert.IsFalse(together.HasNextStage);
        CollectionAssert.AreEqual(new[] { 1 }, together.Matches);
        var grouped = new DuelBoardSelection(new[] {
            new Move(Kind.Accept, materials: new[] { 3, 7 }),
            new Move(Kind.Accept, materials: new[] { 3, 8 }),
            new Move(Kind.Decline)
        }, 0, true);
        Assert.IsTrue(grouped.Toggle(8));
        CollectionAssert.AreEqual(new[] { 3 }, grouped.Eligible);
        Assert.IsTrue(grouped.Toggle(3));
        CollectionAssert.AreEqual(new[] { 1 }, grouped.Matches);
    }

    static void CheckAttributeBadge(UnityEngine.Transform labels, string name)
    {
        var badge = labels.Find("AttributeBadge").GetComponent<DuelAttributeBadge>();
        Assert.IsNotNull(badge);
        var title = (UnityEngine.RectTransform)labels.Find(name);
        var seal = badge.rectTransform;
        Assert.AreEqual(title.anchorMin.y + title.anchorMax.y, seal.anchorMin.y + seal.anchorMax.y, 0.001f, name);
        Assert.AreEqual(title.anchoredPosition.y, seal.anchoredPosition.y, 0.001f, name);
        Assert.AreEqual(title.anchorMax.x, seal.anchorMin.x, 0.001f, name);
        if (name == "SmallName")
        {
            Assert.LessOrEqual(title.offsetMax.x, seal.offsetMin.x, "Reserve the icon width");
            Assert.GreaterOrEqual(seal.rect.width, 15f);
        }
        else Assert.Greater(title.offsetMax.x, seal.offsetMin.x, "The name can extend under the badge");
        Assert.Greater(seal.GetSiblingIndex(), title.GetSiblingIndex(), "Draw the badge in front of long names");
        if (name == "Name") Assert.GreaterOrEqual(title.rect.height, 34f, "Allow a full CJK line before ellipsis");
        Assert.IsFalse(badge.raycastTarget);
        Assert.IsTrue(badge.transform.Find("AttributeIcon").GetComponent<UnityEngine.UI.Image>().preserveAspect);
        var dictionary = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(Path.Combine(
            UnityEngine.Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_DuelFace.json"))).Dictionary;
        var fills = new System.Collections.Generic.HashSet<UnityEngine.Color>();
        float Luminance(UnityEngine.Color color)
        {
            var c = color.linear;
            return .2126f * c.r + .7152f * c.g + .0722f * c.b;
        }
        void Check(string key, string glyph, CardAttribute attribute, string type = "Effect Monster")
        {
            Assert.AreEqual(glyph, dictionary.Entries["default"]["duel_face_attr_" + key]);
            var card = new CardsDB.CardInfo { type = type, attribute = attribute };
            Assert.IsTrue(badge.TryColors(card, out var fill, out var ink), key);
            Assert.IsTrue(fills.Add(fill), key);
            float a = Luminance(fill), b = Luminance(ink);
            Assert.GreaterOrEqual((System.Math.Max(a, b) + .05f) / (System.Math.Min(a, b) + .05f), 4.5f, key);
        }
        Check("dark", "暗", CardAttribute.DARK);
        Check("light", "光", CardAttribute.LIGHT);
        Check("earth", "地", CardAttribute.EARTH);
        Check("water", "水", CardAttribute.WATER);
        Check("fire", "炎", CardAttribute.FIRE);
        Check("wind", "風", CardAttribute.WIND);
        Check("divine", "神", CardAttribute.DIVINE);
        Check("spell", "魔", CardAttribute.None, "Spell Card");
        Check("trap", "罠", CardAttribute.None, "Trap Card");
        Assert.IsFalse(badge.TryColors(new CardsDB.CardInfo(), out _, out _));
    }

    static void CheckStarMesh(DuelStarLine stars, bool rank)
    {
        Assert.IsTrue(stars.gameObject.activeSelf);
        Assert.IsFalse(stars.raycastTarget);
        Assert.AreEqual(rank, stars.transform.parent.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().reverseArrangement);
        var populate = typeof(DuelStarLine).GetMethod("OnPopulateMesh",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
            new[] { typeof(UnityEngine.UI.VertexHelper) }, null);
        using var mesh = new UnityEngine.UI.VertexHelper();
        populate.Invoke(stars, new object[] { mesh });
        Assert.Greater(mesh.currentVertCount, 0);
        var bounds = stars.rectTransform.rect;
        var vertex = new UnityEngine.UIVertex();
        var colors = new HashSet<UnityEngine.Color32>();
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref vertex, i);
            colors.Add(vertex.color);
            Assert.That(vertex.position.x, Is.InRange(bounds.xMin - .001f, bounds.xMax + .001f));
            Assert.That(vertex.position.y, Is.InRange(bounds.yMin - .001f, bounds.yMax + .001f));
            if (rank) Assert.Less(vertex.position.x, bounds.center.x);
            else Assert.Greater(vertex.position.x, bounds.center.x);
        }
        Assert.AreEqual(2, colors.Count, "The star and its background should be distinct");
        if (rank) Assert.IsTrue(colors.Any(c => c.r < 100 && c.g < 100 && c.b < 100 && c.a > 0), "Dark rank disk");
        else Assert.IsTrue(colors.Any(c => c.r > 2 * c.g && c.g > c.b && c.a > 0), "Orange level disk");
    }

    // prefab_deckSelect as nested in a duel canvas: every slot the deck pages draw lives inside the prefab.
    static void CheckDeckSelect(initScript_DeckBuilderLibrary select, UnityEngine.Transform canvas)
    {
        Assert.IsTrue(select != null, canvas.name + " deckSelect");
        Assert.IsTrue(select.transform.IsChildOf(canvas), canvas.name);
        Assert.AreSame(select.transform, select.libraryPageRoot, canvas.name);
        void Inside(UnityEngine.Component part, string label)
        {
            Assert.IsTrue(part != null, canvas.name + "/" + label);
            Assert.IsTrue(part.transform.IsChildOf(select.transform), canvas.name + "/" + label);
        }
        Inside(select.closeButton, "closeButton");
        Inside(select.newDeckButton, "newDeckButton");
        Inside(select.customHeadingLabel, "customHeadingLabel");
        Inside(select.customDeckListContent, "customDeckListContent");
        Inside(select.presetHeadingLabel, "presetHeadingLabel");
        Inside(select.presetDeckListContent, "presetDeckListContent");
        Inside(select.libraryEmptyLabel, "libraryEmptyLabel");
        Inside(select.editDeckButton, "editDeckButton");
        Inside(select.previewMainTitleLabel, "previewMainTitleLabel");
        Inside(select.previewMainCards, "previewMainCards");
        Inside(select.previewExtraTitleLabel, "previewExtraTitleLabel");
        Inside(select.previewExtraCards, "previewExtraCards");
        Inside(select.previewSideTitleLabel, "previewSideTitleLabel");
        Inside(select.previewSideCards, "previewSideCards");
        Inside(select.reloadDecksButton, "reloadDecksButton");
        Inside(select.ruleAnyButton, "ruleAnyButton");
        Inside(select.ruleMasterButton, "ruleMasterButton");
        Inside(select.ruleEraOcgButton, "ruleEraOcgButton");
        Inside(select.banlistFilterDropdown, "banlistFilterDropdown");
        Inside(select.clearFiltersButton, "clearFiltersButton");
        var side = select.deckSidebar;
        Inside(side, "deckSidebar");
        Inside(side.signaturesRoot, "deckSidebar.signaturesRoot");
        Inside(side.signatureLeft, "deckSidebar.signatureLeft");
        Inside(side.signatureMiddle, "deckSidebar.signatureMiddle");
        Inside(side.signatureRight, "deckSidebar.signatureRight");
        var inf = select.deckInfo;
        Inside(inf, "deckInfo");
        Inside(inf.infoMenuContent, "deckInfo.infoMenuContent");
        Inside(inf.infoNameLabel, "deckInfo.infoNameLabel");
        Inside(inf.infoDescriptionLabel, "deckInfo.infoDescriptionLabel");
        Inside(inf.infoRulesLabel, "deckInfo.infoRulesLabel");
        Inside(inf.infoBanlistLabel, "deckInfo.infoBanlistLabel");
        Inside(inf.infoSignaturesLabel, "deckInfo.infoSignaturesLabel");
        Inside(inf.signatureNamesRow, "deckInfo.signatureNamesRow");
        Inside(inf.deckNameInput, "deckInfo.deckNameInput");
        Inside(inf.deckCommentInput, "deckInfo.deckCommentInput");
        Inside(inf.rulesetDropdown, "deckInfo.rulesetDropdown");
        Inside(inf.banlistDropdown, "deckInfo.banlistDropdown");
        for (int i = 0; i < 3; i++)
        {
            Inside(inf.SignatureNameLabel(i), "deckInfo.signatureName" + i);
            Inside(inf.ClearSignatureButton(i), "deckInfo.clearSignature" + i);
            Inside(inf.InfoLine(i), "deckInfo.infoLine" + i);
        }
    }

    static void CheckSignaturePreviews()
    {
        var builderCanvas = LoadDuelCanvas("Canvas_DeckBuilder");
        var builderBox = (UnityEngine.RectTransform)builderCanvas.transform.Find("Sidebar/Signatures");
        var pickerBox = LoadDuelCanvas("prefab_deckSelect").GetComponent<initScript_DeckBuilderLibrary>().deckSidebar.signaturesRoot;
        var fan = builderBox.Find("SignatureFan");
        var pickerFan = pickerBox.Find("SignatureFan");
        var fanFit = fan.GetComponent<UnityEngine.UI.AspectRatioFitter>();
        foreach (var preview in new[] { fan, pickerFan })
        {
            var mask = preview.GetComponent<UnityEngine.UI.Mask>();
            Assert.IsTrue(mask.enabled);
            Assert.IsFalse(mask.showMaskGraphic);
            Assert.IsFalse(preview.GetComponent<UnityEngine.UI.Image>().raycastTarget);
            var fitter = preview.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            Assert.IsTrue(fitter.enabled);
            Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent, fitter.aspectMode);
            Assert.AreEqual(fanFit.aspectRatio, fitter.aspectRatio);
        }
        var signatureSlots = new[] { "SignatureLeft", "SignatureMiddle", "SignatureRight" };
        for (int i = 0; i < signatureSlots.Length; i++)
        {
            string slotName = signatureSlots[i];
            var actualSlot = (UnityEngine.RectTransform)pickerFan.Find(slotName);
            var expectedSlot = (UnityEngine.RectTransform)fan.Find(slotName);
            Assert.AreEqual(0f, UnityEngine.Mathf.DeltaAngle((1 - i) * 15f, expectedSlot.localEulerAngles.z), 0.01f);
            Assert.IsNotNull(actualSlot.GetComponentInChildren<DuelCardView>(true));
            Assert.AreEqual(expectedSlot.anchorMin, actualSlot.anchorMin);
            Assert.AreEqual(expectedSlot.anchorMax, actualSlot.anchorMax);
            Assert.AreEqual(expectedSlot.localRotation, actualSlot.localRotation);
        }
        // Project the actual art corners into the shared preview, in units of preview height.
        foreach (float aspect in new[] { 4f / 3f, 16f / 9f, 21f / 9f })
        {
            float panelWidth = aspect * (builderBox.anchorMax.x - builderBox.anchorMin.x) /
                (builderBox.anchorMax.y - builderBox.anchorMin.y);
            float fanHeight = UnityEngine.Mathf.Min(1f, panelWidth / fanFit.aspectRatio);
            float fanWidth = fanHeight * fanFit.aspectRatio;
            float previousTitleEnd = 0, previousBottomEnd = 0;
            foreach (string slotName in signatureSlots)
            {
                var slot = (UnityEngine.RectTransform)fan.Find(slotName);
                var view = slot.GetComponentInChildren<DuelCardView>(true);
                var art = (UnityEngine.RectTransform)view.transform.parent;
                var fit = slot.GetComponent<UnityEngine.UI.AspectRatioFitter>();
                Assert.IsTrue(fit.enabled, slot.name);
                Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.HeightControlsWidth, fit.aspectMode);
                float height = (slot.anchorMax.y - slot.anchorMin.y) * fanHeight;
                var size = new Vector2(height * fit.aspectRatio, height);
                // Layout the full face before projecting its scaled-down ace into the fan.
                Assert.Greater(art.anchorMax.y - art.anchorMin.y, 2f, slotName);
                Assert.That(art.localScale.x, Is.InRange(0.01f, 0.99f), slotName);
                Assert.AreEqual(art.localScale.x, art.localScale.y, slotName);
                Vector2 Project(Vector2 point) => art.pivot + (point - art.pivot) * art.localScale.x;
                var min = Project(art.anchorMin);
                var max = Project(art.anchorMax);
                var faceSize = Vector2.Scale(max - min, size);
                Assert.AreEqual(Vector2.zero, art.sizeDelta, slotName);
                Assert.AreEqual(Vector2.zero, art.anchoredPosition, slotName);
                Assert.AreEqual(view.GetComponent<UnityEngine.UI.AspectRatioFitter>().aspectRatio,
                    faceSize.x / faceSize.y, 0.001f, slotName);
                var origin = new Vector2((panelWidth - fanWidth) / 2 + slot.anchorMin.x * fanWidth,
                    (1 - fanHeight) / 2 + slot.anchorMin.y * fanHeight + height * slot.pivot.y);
                Vector2 Corner(float x, float y) => origin + (Vector2)(slot.localRotation *
                    Vector2.Scale(new Vector2(x, y) - slot.pivot, size));
                var topLeft = Corner(min.x, max.y);
                var topRight = Corner(max.x, max.y);
                var bottomLeft = Corner(min.x, min.y);
                var bottomRight = Corner(max.x, min.y);
                Assert.AreEqual(fanHeight, faceSize.y, 0.003f, slotName);
                float left = (panelWidth - fanWidth) / 2;
                float bottom = (1 - fanHeight) / 2;
                if (slotName == "SignatureMiddle")
                {
                    Assert.GreaterOrEqual(bottomLeft.y, bottom);
                    Assert.LessOrEqual(topRight.y, bottom + fanHeight);
                    Assert.Greater(topLeft.x, left);
                    Assert.Less(topRight.x, left + fanWidth);
                }
                else
                {
                    bool isLeft = slotName == "SignatureLeft";
                    float crop = isLeft ? left - topLeft.x : topRight.x - left - fanWidth;
                    Assert.That(crop / faceSize.x, Is.InRange(0.25f, 0.35f), slotName);
                    Assert.That((isLeft ? topRight : topLeft).y,
                        Is.InRange(bottom + 0.99f * fanHeight, bottom + fanHeight), slotName);
                    Assert.Less((isLeft ? bottomLeft : bottomRight).y, bottom);
                    Assert.Greater((isLeft ? bottomRight : bottomLeft).y, bottom);
                }
                if (slotName == "SignatureLeft") Assert.Less(topLeft.x, bottomLeft.x);
                if (slotName == "SignatureRight") Assert.Greater(topRight.x, bottomRight.x);
                // The fan leaves all three title edges exposed while the lower edges overlap.
                if (slotName != "SignatureLeft")
                {
                    Assert.Greater(topLeft.x, previousTitleEnd, slotName);
                    Assert.Less(bottomLeft.x, previousBottomEnd, slotName);
                }
                previousTitleEnd = topRight.x;
                previousBottomEnd = bottomRight.x;
            }
        }
    }

    public static void CheckArtwork()
    {
        CheckSignaturePreviews();
        var type = typeof(scr_Menu_DuelCanvas).Assembly.GetType("MistEra.Duels.DuelArtwork", true);
        var artwork = System.Activator.CreateInstance(type);
        var face = type.GetMethod("Face");
        UnityEngine.Sprite Resolve(CardsDB.CardInfo card, UnityEngine.Sprite image = null) =>
            (UnityEngine.Sprite)face.Invoke(artwork, new object[] { card, image });
        var normal = new CardsDB.CardInfo { id = 1, type = "Normal Monster", attribute = CardAttribute.LIGHT };
        var era = new CardsDB.CardInfo { id = 59645, tags = new System.Collections.Generic.List<string> { "E.R.A" } };
        var star = Resolve(normal);
        var heart = Resolve(era);
        var root = new UnityEngine.GameObject("Card art check", typeof(UnityEngine.Canvas));
        try
        {
            Assert.AreSame(UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/StarFace"), star.texture);
            Assert.AreSame(UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/HeartFace"), heart.texture);
            Assert.AreNotSame(star.texture, heart.texture);
            Assert.AreSame(star, Resolve(normal));
            Assert.AreSame(star, Resolve(era, star), "Loaded artwork takes priority");
            Assert.IsNull(Resolve(null));
            var back = UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/CelestialBack");
            Assert.Greater(back.height, back.width);
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic;
            const System.Reflection.BindingFlags instance = hidden | System.Reflection.BindingFlags.Instance;
            var viewType = typeof(DuelCardView);
            var view = viewType.GetMethod("CreateFrom", hidden | System.Reflection.BindingFlags.Static)
                .Invoke(null, new object[] { LoadDuelCanvas("Card/DuelCardView").GetComponent<prefab_DuelCardView>(), root.transform, DuelCardView.DisplayMode.Small });
            var art = (UnityEngine.UI.Image)viewType.GetField("art", instance).GetValue(view);
            var badge = ((DuelCardView)view).transform.Find("Face/DeckCountBadge");
            badge.gameObject.SetActive(true);
            var numeral = badge.Find("Count").GetComponent<TMPro.TextMeshProUGUI>();
            // EditMode skips HoverableText.Awake. Bind its TMP target as the player does.
            typeof(scr_HoverableText).GetField("m_TextMeshPro", instance)
                .SetValue(numeral.GetComponent<scr_HoverableText>(), numeral);
            void Copies(int count, bool maxed) => viewType.GetMethod("SetDeckCopies", instance)
                .Invoke(view, new object[] { count, maxed });
            Copies(0, false);
            Assert.IsFalse(badge.gameObject.activeSelf);
            Copies(1, false);
            Assert.IsTrue(badge.gameObject.activeSelf);
            numeral.ForceMeshUpdate(true);
            Assert.AreEqual("1", numeral.GetParsedText(),
                $"Source '{numeral.text}', size {numeral.rectTransform.rect}, active {numeral.isActiveAndEnabled}, font {numeral.fontSize}");
            Assert.IsTrue(numeral.textInfo.characterInfo[0].isVisible);
            Assert.AreEqual(UnityEngine.Color.white, numeral.color);
            Copies(1, true);
            Assert.AreEqual(new UnityEngine.Color(1, 1, 0, 1), numeral.color);
            Copies(0, false);
            Assert.IsFalse(badge.gameObject.activeSelf);
            var sleeve = (UnityEngine.UI.RawImage)viewType.GetField("defaultSleeve", instance).GetValue(view);
            void Bind(bool concealed) => viewType.GetMethod("Bind", instance)
                .Invoke(view, new object[] { normal, star, null, back, concealed, false });
            var cardView = (DuelCardView)view;
            viewType.GetProperty("Artwork", instance).SetValue(view, artwork);
            var header = (scr_HoverableText)viewType.GetField("smallName", instance).GetValue(view);
            var overlay = cardView.smallNoArtName;
            Assert.IsNotNull(overlay);
            foreach (var label in new[] { header, overlay })
                typeof(scr_HoverableText).GetField("m_TextMeshPro", instance)
                    .SetValue(label, label.GetComponent<TMPro.TextMeshProUGUI>());
            void SetImage(UnityEngine.Sprite image, bool portrait = false) =>
                viewType.GetMethod("SetArt", instance).Invoke(view, new object[] { image, portrait });
            void CheckTitle(bool noArt, string title)
            {
                Assert.AreEqual(noArt, overlay.gameObject.activeInHierarchy);
                Assert.AreEqual(!noArt, header.gameObject.activeInHierarchy);
                StringAssert.Contains(title, (noArt ? overlay : header).GetComponent<TMPro.TextMeshProUGUI>().text);
            }
            Bind(false);
            foreach (string title in new[] { "一张名字很长的卡片", "A long card name without artwork" })
            {
                viewType.GetMethod("SetName", instance).Invoke(view, new object[] { title });
                CheckTitle(true, title);
                Assert.IsTrue(art.enabled, "The multiline title must leave fallback art visible");
                SetImage(UnityEngine.Sprite.Create(back, new UnityEngine.Rect(0, 0, 1, 1), UnityEngine.Vector2.zero));
                var illustration = art.sprite;
                CheckTitle(false, title);
                Assert.IsTrue(art.enabled);
                SetImage(null, true);
                UnityEngine.Object.DestroyImmediate(illustration);
                CheckTitle(false, title);
                viewType.GetMethod("SetPortrait", instance).Invoke(view, new object[] { false });
                CheckTitle(true, title);
                SetImage(heart);
                CheckTitle(true, title);
                Assert.AreSame(heart, art.sprite);
                Assert.IsTrue(art.enabled, "The heart stays visible behind the title");
                cardView.SetMode(DuelCardView.DisplayMode.Large);
                Assert.IsFalse(overlay.gameObject.activeSelf);
                Assert.IsTrue(art.enabled);
                cardView.SetMode(DuelCardView.DisplayMode.Small);
                CheckTitle(true, title);
            }
            Bind(true);
            Assert.IsFalse(overlay.gameObject.activeSelf);
            Bind(false);
            Assert.AreSame(star, art.sprite);
            var smallBadge = (DuelAttributeBadge)viewType.GetField("smallAttributeBadge", instance).GetValue(view);
            Assert.IsTrue(smallBadge.enabled);
            viewType.GetMethod("SetAttributeIcon", instance, null, new[] { typeof(UnityEngine.Sprite) }, null)
                .Invoke(view, new object[] { star });
            Assert.IsFalse(smallBadge.enabled);
            Assert.AreSame(star, smallBadge.transform.Find("AttributeIcon").GetComponent<UnityEngine.UI.Image>().sprite);
            Bind(true);
            Assert.IsNull(art.sprite);
            Assert.AreSame(back, sleeve.texture);
            Bind(false);
            Assert.IsTrue(smallBadge.enabled, "A new card should clear the previous icon");
            Assert.IsNull(sleeve.texture);
            Bind(true);
            ((DuelCardView)view).SetMode(DuelCardView.DisplayMode.Large);
            var footer = ((DuelCardView)view).transform.Find("Face/Inscriptions/Footer").gameObject;
            var stars = (DuelStarLine)viewType.GetField("stars", instance).GetValue(view);
            normal.level = 1;
            Bind(false);
            var tuner = ((DuelCardView)view).transform.Find("Face/Inscriptions/TypeRow/TunerBadge");
            var gender = tuner.parent.Find("Gender").GetComponent<scr_HoverableText>();
            var typeLabel = tuner.parent.Find("Type").GetComponent<scr_HoverableText>();
            Assert.AreEqual(0, gender.transform.GetSiblingIndex());
            Assert.AreEqual(1, tuner.GetSiblingIndex());
            Assert.AreEqual(2, typeLabel.transform.GetSiblingIndex());
            Assert.AreEqual(15f, tuner.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth);
            Assert.IsFalse(gender.gameObject.activeSelf);
            Assert.IsFalse(tuner.gameObject.activeSelf);
            var typeData = typeof(scr_Menu_DuelCanvas).GetMethod("CardTypeData", hidden | System.Reflection.BindingFlags.Static);
            string TooltipType() => (string)typeData.Invoke(null, new object[] { normal, true, null, null });
            string originalType = TooltipType();
            normal.tuner = true;
            Bind(false);
            Assert.IsTrue(tuner.gameObject.activeSelf);
            Assert.IsFalse(gender.gameObject.activeSelf);
            StringAssert.Contains(LocalizeDictionary.HasKey("deck_value_Tuner")
                ? LocalizeDictionary.QueryThenParse("deck_value_Tuner") : "Tuner", TooltipType());
            if (LocalizeDictionary.HasKey("deck_builder_gender_Female"))
            {
                string originalLabel = typeLabel.replaceText;
                normal.eraGender = "Female";
                Bind(false);
                Assert.IsTrue(gender.gameObject.activeSelf);
                Assert.IsTrue(tuner.gameObject.activeSelf);
                Assert.AreEqual(LocalizeDictionary.QueryThenParse("deck_builder_gender_Female"), gender.replaceText);
                Assert.AreEqual(originalLabel, typeLabel.replaceText);
                normal.tuner = false;
                Bind(false);
                Assert.IsTrue(gender.gameObject.activeSelf);
                Assert.IsFalse(tuner.gameObject.activeSelf);
                normal.eraGender = null;
            }
            normal.tuner = false;
            Bind(false);
            Assert.IsFalse(gender.gameObject.activeSelf);
            Assert.IsFalse(tuner.gameObject.activeSelf);
            Assert.AreEqual(originalType, TooltipType());
            Assert.IsTrue(((DuelAttributeBadge)viewType.GetField("attributeBadge", instance).GetValue(view)).enabled);
            CheckStarMesh(stars, false);
            normal.type = "XYZ Monster";
            Bind(false);
            CheckStarMesh(stars, true);
            var starSettings = new UnityEditor.SerializedObject(stars);
            var multiplier = stars.transform.Find("Multiplier").GetComponent<scr_HoverableText>();
            var allocation = stars.GetComponent<UnityEngine.UI.LayoutElement>();
            Assert.Greater(allocation.flexibleWidth, 0);
            Assert.Greater(allocation.minWidth, starSettings.FindProperty("diameter").floatValue);
            normal.level = 12;
            float full = normal.level * starSettings.FindProperty("diameter").floatValue +
                (normal.level - 1) * starSettings.FindProperty("spacing").floatValue;
            foreach (bool rank in new[] { true, false })
            {
                normal.type = rank ? "XYZ Monster" : "Normal Monster";
                stars.rectTransform.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, full);
                Bind(false);
                Assert.AreEqual("× 12", multiplier.replaceText, "Exact fit uses the compact form");
                Assert.IsTrue(multiplier.gameObject.activeSelf);
                Assert.AreEqual(rank ? 0f : 1f, multiplier.SelfRect.anchorMin.x);
                stars.rectTransform.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, full + 1);
                Assert.AreEqual("", multiplier.replaceText, "Expansion restores the full line");
                Assert.IsTrue(multiplier.gameObject.activeSelf, "Expansion must not unregister TMP during layout");
                stars.rectTransform.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, allocation.minWidth);
                Assert.AreEqual("× 12", multiplier.replaceText);
                Assert.GreaterOrEqual(multiplier.SelfRect.offsetMin.x + multiplier.SelfRect.anchorMin.x * allocation.minWidth, 0);
                Assert.LessOrEqual(multiplier.SelfRect.offsetMax.x + multiplier.SelfRect.anchorMax.x * allocation.minWidth, allocation.minWidth);
            }
            // Exercise the canvas registry's layout pass, not just direct rect changes.
            var row = (UnityEngine.RectTransform)stars.transform.parent;
            var caption = multiplier.GetComponent<TMPro.TextMeshProUGUI>();
            typeof(scr_HoverableText).GetField("m_TextMeshPro", instance).SetValue(multiplier, caption);
            foreach (float width in new[] { full * 4, allocation.minWidth })
            {
                row.SetSizeWithCurrentAnchors(UnityEngine.RectTransform.Axis.Horizontal, width);
                UnityEngine.UI.LayoutRebuilder.MarkLayoutForRebuild(row);
                UnityEngine.Canvas.ForceUpdateCanvases();
                Assert.IsTrue(caption.isActiveAndEnabled);
                Assert.AreEqual(width < full, caption.text.Contains("× 12"), "Multiplier after canvas layout");
            }
            foreach (string kind in new[] { "Spell Card", "Trap Card", "Normal Monster" })
            {
                normal.type = kind;
                Bind(false);
                Assert.AreEqual(kind == "Normal Monster", footer.activeSelf, kind);
                Assert.AreEqual(kind == "Normal Monster", stars.gameObject.activeSelf, kind);
            }
            // Empty ace slots have no card ID. Reuse the same face across both back sources.
            var customBack = ((DuelCardView)view).transform.Find("Back").GetComponent<UnityEngine.UI.Image>();
            void BindEmpty(UnityEngine.Sprite image) => viewType.GetMethod("Bind", instance)
                .Invoke(view, new object[] { null, null, image, back, true, false });
            BindEmpty(heart);
            Assert.IsTrue(customBack.enabled);
            Assert.AreSame(heart, customBack.sprite);
            Assert.IsFalse(sleeve.enabled);
            BindEmpty(null);
            Assert.IsFalse(customBack.enabled);
            Assert.IsTrue(sleeve.enabled);
            Assert.AreSame(back, sleeve.texture);
            Assert.IsFalse(((DuelCardView)view).transform.Find("Face").gameObject.activeSelf);
            Bind(false);
            Assert.IsFalse(sleeve.enabled);
            Assert.IsFalse(customBack.enabled);
            Assert.AreSame(star, art.sprite);
            System.Action<int, UnityEngine.Sprite> ready = (id, loaded) =>
            {
                Assert.AreEqual(era.id, id);
                Assert.IsNull(loaded);
                viewType.GetMethod("SetArt", instance).Invoke(view, new object[] { Resolve(era, loaded), false });
            };
            type.GetMethod("RequestAsync").Invoke(artwork, new object[] { era, null, ready, false });
            Assert.AreSame(heart, art.sprite);
            Assert.IsNull(type.GetMethod("Get").Invoke(artwork, new object[] { normal, null }));
            Assert.IsNull(type.GetMethod("NextOcg").Invoke(artwork, new object[] { normal, null }));
            Assert.IsNull(type.GetMethod("NextEra").Invoke(artwork, new object[] { normal, null }));

            // Seed only the in-memory file indexes. No image decoding or player settings writes.
            var prints = new CardsDB.CardInfo { id = 17, alternateArt = new[] { 22, 23 } };
            ((Dictionary<int, string>)type.GetField("defaults", instance).GetValue(artwork))[prints.id] = null;
            var extensions = type.GetField("Extensions", hidden | System.Reflection.BindingFlags.Static).GetValue(null);
            Dictionary<string, string> Files(string folder) => (Dictionary<string, string>)
                type.GetMethod("ModFiles", instance).Invoke(artwork, new[] { folder, extensions });
            foreach (string id in new[] { "17", "22", "23" }) Files("Cards")[id] = id + ".png";
            Files("EraCards")["17"] = "era17.png";
            Files("EraCards")["17_1"] = "era17_1.png";
            string Choice(string method, string current) =>
                (string)type.GetMethod(method).Invoke(artwork, new object[] { prints, current });
            Assert.AreEqual("ocg:22", Choice("NextOcg", "ocg:17"));
            Assert.AreEqual("ocg:23", Choice("NextOcg", "ocg:22"));
            Assert.AreEqual("ocg:17", Choice("NextOcg", "ocg:23"));
            Assert.AreEqual("era:0", Choice("NextEra", "ocg:23"));
            Assert.AreEqual("era:1", Choice("NextEra", "era:0"));
            Assert.AreEqual("era:0", Choice("NextEra", "era:1"));
            Assert.AreEqual("ocg:17", Choice("NextOcg", "era:1"));
            Assert.AreEqual("ocg:17", Choice("IllustrationChoice", "ocg:99"));
            Assert.IsTrue((bool)type.GetMethod("WantsPortrait").Invoke(artwork, new object[] { prints, "portrait" }));
            Assert.IsFalse((bool)type.GetMethod("WantsPortrait").Invoke(artwork, new object[] { prints, "ocg:17" }));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(star);
            UnityEngine.Object.DestroyImmediate(heart);
        }
    }

    public static void Run()
    {
        CheckBoardSelection();
        Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.Texture2D>("Duel/Astrolabe"));
        var board = LoadDuelCanvas("Canvas_Duel");
        Assert.IsNull(board.transform.Find("ActionsPane"));
        Assert.IsNull(board.transform.Find("Phases"));
        var duelBoard = board.GetComponent<scr_Menu_DuelBoard>();
        foreach (var (name, content) in new[] { ("hand", duelBoard.hand), ("oppHand", duelBoard.oppHand) })
        {
            Assert.IsNotNull(content, name + " is wired on Canvas_Duel.");
            Assert.IsNotNull(content.GetComponent<OpeningHandLayout>(), name + " lays out its own cards.");
            Assert.IsFalse(content.GetComponents<UnityEngine.MonoBehaviour>().Any(c =>
                c != null && c.GetType().FullName == "UnityEngine.UI.ScrollRect"), name + " does not scroll.");
        }
        var view = LoadDuelCanvas("Card/DuelCardView").transform.Find("View");
        var size = view.GetComponent<UnityEngine.UI.LayoutElement>();
        Assert.Greater(size.preferredWidth, 0);
        Assert.Greater(size.preferredHeight, size.preferredWidth);
        Assert.IsNotNull(view.Find("Face/Aperture/Art"));
        Assert.IsNotNull(view.Find("Back"));
        Assert.IsNull(view.Find("Face/Frame"));
        Assert.AreEqual(UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent,
            view.Find("Face/Aperture/Art").GetComponent<UnityEngine.UI.AspectRatioFitter>().aspectMode);
        var bindings = new UnityEditor.SerializedObject(view.GetComponent<DuelCardView>());
        foreach (var field in new[] { "plate", "sleeve", "art", "cardName", "cardType", "attributeBadge", "attribute", "attributeIcon",
            "stars", "link", "attack", "defense", "counters", "bottomLeft", "bottom", "bottomRight",
            "left", "right", "topLeft", "top", "topRight", "smallHeader", "smallName", "edgeOverlay", "inscriptions",
            "smallAttributeBadge", "smallAttribute", "smallAttributeIcon" })
            Assert.IsNotNull(bindings.FindProperty(field).objectReferenceValue, field);
        var labels = view.Find("Face/Inscriptions");
        var title = labels.Find("Name").GetComponent<TMPro.TextMeshProUGUI>();
        Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, title.overflowMode);
        Assert.AreEqual(TMPro.TextWrappingModes.NoWrap, title.textWrappingMode);
        Assert.AreEqual(18f, title.fontSize);
        CheckAttributeBadge(labels, "Name");
        var aperture = (UnityEngine.RectTransform)view.Find("Face/Aperture");
        var header = (UnityEngine.RectTransform)labels.Find("Header");
        var footer = (UnityEngine.RectTransform)labels.Find("Footer");
        foreach (var strip in new[] { header, footer })
        {
            Assert.AreEqual(aperture.anchorMin.x, strip.anchorMin.x);
            Assert.AreEqual(aperture.anchorMax.x, strip.anchorMax.x);
            Assert.AreEqual(aperture.offsetMin.x, strip.offsetMin.x);
            Assert.AreEqual(aperture.offsetMax.x, strip.offsetMax.x);
        }
        Assert.AreEqual(aperture.anchorMax.y, header.anchorMax.y);
        Assert.AreEqual(0f, header.offsetMax.y, 0.01f);
        Assert.AreEqual(aperture.anchorMin.y, footer.anchorMin.y);
        Assert.AreEqual(aperture.offsetMin.y, footer.offsetMin.y);
        Assert.IsTrue(labels.Find("TypeRow/Type").GetComponent<TMPro.TMP_Text>().richText);
        Assert.IsNull(labels.Find("StarRibbon"));
        Assert.IsNotNull(labels.Find("TypeRow/Stars").GetComponent<DuelStarLine>());
        foreach (string field in new[] { "TypeRow/Type", "Attack", "Defense", "LinkRating", "AttributeBadge/Attribute" })
            Assert.AreEqual(16f, labels.Find(field).GetComponent<TMPro.TextMeshProUGUI>().fontSize, field);
        var edge = view.Find("Face/EdgeOverlay");
        Assert.AreEqual(8, edge.GetComponentsInChildren<DuelLinkMarker>(true).Length);
        var small = view.Find("Face/SmallHeader/SmallName").GetComponent<TMPro.TextMeshProUGUI>();
        var smallHeader = (UnityEngine.RectTransform)small.transform.parent;
        Assert.AreEqual(aperture.anchorMax.y, smallHeader.anchorMax.y);
        Assert.AreEqual(0f, smallHeader.offsetMax.y, 0.01f);
        Assert.AreEqual(smallHeader.offsetMin.y, aperture.offsetMax.y, 0.01f, "Art starts below the small header");
        Assert.AreEqual(TMPro.HorizontalAlignmentOptions.Left, small.horizontalAlignment);
        CheckAttributeBadge(small.transform.parent, "SmallName");
        Assert.AreEqual(TMPro.TextOverflowModes.Ellipsis, small.overflowMode);
        Assert.AreEqual(TMPro.TextWrappingModes.NoWrap, small.textWrappingMode);
        Assert.IsFalse(labels.gameObject.activeSelf);
        Assert.IsTrue(small.transform.parent.gameObject.activeSelf);
        var icon = LoadDuelCanvas("Board/CardIcon");
        Assert.IsNotNull(icon.GetComponent<scr_CharIconBox>().picture);
        Assert.IsNotNull(icon.GetComponent<UnityEngine.UI.AspectRatioFitter>());
        var section = board.GetComponent<scr_Menu_DuelBoard>().choiceSectionPrefab;
        Assert.IsNotNull(section);
        Assert.IsNotNull(section.location);
        Assert.IsNotNull(section.cards.GetComponent<UnityEngine.UI.GridLayoutGroup>());
        Assert.AreSame(duelBoard.centerColumn, duelBoard.phaseRow.parent);
        Assert.IsTrue(duelBoard.topPlate.lpRow.transform.IsChildOf(duelBoard.opponentRow));
        Assert.IsTrue(duelBoard.bottomPlate.countRow.transform.IsChildOf(duelBoard.playerRow));
        Assert.IsTrue(duelBoard.commandMenu.commandsContent.IsChildOf(duelBoard.commandMenu.commandPanel));
        foreach (string path in new[] { "Mat", "RightColumn/HistoryColumn/HistoryPane/History", "MenuBounds/Dismiss" })
            Assert.IsNotNull(board.transform.Find(path), path);
        var operation = LoadDuelCanvas("Board/ComboOperation");
        Assert.IsNotNull(operation);
        Assert.IsNotNull(operation.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        Assert.IsNotNull(operation.GetComponentsInChildren<scr_HoverableText>(true)
            .SingleOrDefault(label => label.name == "OperationLabel"));
        foreach (var part in new[] { "OperationCard", "OperationCard2" })
            Assert.IsNotNull(operation.GetComponentsInChildren<scr_SelectableText>(true)
                .SingleOrDefault(button => button.name == part && button.showBrackets), part);
        Assert.IsNotNull(operation.GetComponentsInChildren<UnityEngine.UI.Image>(true)
            .SingleOrDefault(image => image.name == "CurrentStep"));
        var comboResult = LoadDuelCanvas("Board/ComboResult");
        Assert.IsNotNull(comboResult);
        Assert.IsNotNull(comboResult.GetComponent<UnityEngine.UI.VerticalLayoutGroup>());
        var resultHeader = comboResult.transform.Find("ResultHeader");
        Assert.IsNotNull(resultHeader.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>());
        Assert.IsNotNull(resultHeader.Find("ResultTitle").GetComponent<scr_HoverableText>());
        foreach (string part in new[] { "ResultToggle", "ResultExecute" })
            Assert.IsNotNull(resultHeader.Find(part).GetComponent<scr_SelectableText>(), part);
        Assert.IsNotNull(comboResult.transform.Find("ResultSummary").GetComponent<scr_HoverableText>());
        foreach (string part in new[] { "ResultField", "ResultSteps" })
            Assert.IsNotNull(comboResult.transform.Find(part).GetComponent<UnityEngine.UI.VerticalLayoutGroup>(), part);
        Assert.IsFalse(comboResult.transform.Find("ResultSteps").gameObject.activeSelf);
        var calculator = LoadDuelCanvas("Board/ComboCalculator");
        Assert.IsNotNull(calculator);
        foreach (string zone in new[] { "CalcHeader", "CalculatorGoals", "CalcLinesPane/CalcLines" })
            Assert.IsNotNull(calculator.transform.Find(zone), zone);
        var tile = LoadDuelCanvas("Board/DuelBoardTile");
        var activeStat = tile.transform.Find("ActiveStat");
        Assert.IsFalse(activeStat.gameObject.activeSelf);
        Assert.IsNotNull(activeStat.Find("Attack").GetComponent<scr_HoverableText>());
        Assert.IsNotNull(activeStat.Find("Defense").GetComponent<scr_HoverableText>());
        foreach (string path in new[] { "Art", "Concealed", "Playable", "Target", "Chosen", "Badge/Number",
            "OpponentPlayable", "OpponentTarget", "OpponentChosen" })
            Assert.IsNotNull(tile.transform.Find(path), path);
        foreach (string page in new[] { "Canvas_Duel", "Canvas_DeckBuilder", "Canvas_DuelSetup" })
        {
            var prefab = LoadDuelCanvas(page);
            CheckFixedControls(prefab);
            Assert.IsNotNull(prefab.GetComponent<UnityEngine.Canvas>(), page);
            Assert.IsNotNull(prefab.GetComponent<scr_Canvas_tooltipHandler>().TextPopup_Prefab_01, page);
            if (page == "Canvas_Duel")
            {
                Assert.AreSame(duelBoard.opponentRow, duelBoard.headerRow.parent);
                Assert.AreSame(duelBoard.playerRow, duelBoard.timingColumn.parent);
                Assert.AreSame(prefab.transform, duelBoard.matchActionsRow.parent);
            }
            else foreach (string zone in new[] { page == "Canvas_DeckBuilder" ? "LibraryHeader" : "Header",
                page == "Canvas_DeckBuilder" ? "NamePane/NameDialog/NameMenu" :
                "Footer",
                page == "Canvas_DeckBuilder" ? "FilterOverlay/FilterPane/FilterContent" : "Setup/Settings" })
                Assert.IsNotNull(prefab.transform.Find(zone), page + "/" + zone);
            if (page == "Canvas_DuelSetup")
            {
                CheckSetupControls();
                var setupMenu = prefab.GetComponent<scr_Menu_DuelSetup>();
                CheckDeckSelect(setupMenu.deckSelect, setupMenu.transform);
                Assert.IsFalse(setupMenu.deckSelect.libraryPageRoot.gameObject.activeSelf);
                Assert.AreEqual(0.9f, setupMenu.deckSelect.libraryPageRoot.localScale.x, 0.001f);
                Assert.AreSame(setupMenu.footerPanel, setupMenu.back.transform.parent);
                for (int s = 0; s < 2; s++)
                {
                    var seat = setupMenu.Seat(s);
                    Assert.IsNotNull(seat);
                    Assert.AreSame(seat.playerRow, seat.selectDeckButton.transform.parent);
                    Assert.AreEqual(seat.seatNameRow.anchorMin.y, seat.playerRow.anchorMin.y);
                    Assert.AreEqual(seat.seatNameRow.anchorMax.y, seat.playerRow.anchorMax.y);
                    Assert.LessOrEqual(seat.seatNameRow.anchorMax.x, seat.playerRow.anchorMin.x);
                    Assert.IsNotNull(seat.mainCards);
                    Assert.IsNotNull(seat.extraCards);
                    Assert.IsNotNull(seat.sideCards);
                }
                continue;
            }
            var preview = prefab.transform.Find("CardInfo/InfoPanel");
            Assert.IsNotNull(preview, page);
            foreach (string zone in new[] { "Display", "Switch", "DetailsPane/Details" })
                Assert.IsNotNull(preview.Find(zone), page + "/" + zone);
            {
                var nested = prefab.transform.Find(page == "Canvas_DeckBuilder"
                    ? "TestHandPage/CalculatorColumn/ComboCalculator" : "RightColumn/ComboCalculator");
                Assert.IsNotNull(nested, page);
                Assert.AreSame(calculator, UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(nested.gameObject), page);
                Assert.IsNull(prefab.transform.Find("DetailsPane"));
                Assert.IsNotNull(page == "Canvas_Duel" ? prefab.transform.Find("MenuBounds/Command/CloseInfo")
                    : preview.Find("CloseInfo"));
            }
            if (page == "Canvas_DeckBuilder")
            {
                foreach (string zone in new[] { "BuilderDisplay", "BuilderSwitch", "BuilderDetailsPane/BuilderDetails" })
                    Assert.IsNotNull(prefab.transform.Find("Sidebar/" + zone), page + "/Sidebar/" + zone);
                CheckBuilderPages(prefab);
                var main = (UnityEngine.RectTransform)prefab.transform.Find("EditorPage/DeckColumn");
                var sidebar = (UnityEngine.RectTransform)prefab.transform.Find("Sidebar");
                Assert.LessOrEqual(sidebar.anchorMax.x, main.anchorMin.x);
                foreach (string zone in new[] { "BuilderDisplay", "BuilderSwitch", "BuilderDetailsPane" })
                {
                    var rect = (UnityEngine.RectTransform)sidebar.Find(zone);
                    Assert.AreSame(sidebar, rect.parent, zone);
                    Assert.Greater(rect.anchorMax.x, rect.anchorMin.x, zone);
                    Assert.LessOrEqual(rect.anchorMax.x, 1f, zone);
                }
            }
        }
        Assert.IsNotNull(LoadDuelCanvas("Board/Portrait")
            .GetComponent<scr_CharPortraitBox>().picture);
        CheckChainHistory();
        CheckComboExecution();
        var machines = EraDuelHost.LoadDeck("EraMachines");
        var second = new EraDuelHost(machines, EraDuelHost.LoadDeck("EraGoblin"), new EraDuelRoster(),
            "EraMachines", "EraGoblin", true, false, 1);
        StringAssert.Contains("P2", RoundTrip(second).Status);
        Assert.AreEqual(1, second.Save.firstSeat);
        var save = new EraDuelHost(machines, EraDuelHost.LoadDeck("EraGoblin"), new EraDuelRoster(),
            "EraMachines", "EraGoblin").Save;
        // Seed 3 opens with #7, the third copy of 39903.
        save.seed = 3;
        save.genders[39903] = false;
        save.firstGender = "Female";
        var host = EraDuelHost.Restore(save);
        var concealed = EraDuelHost.Restore(JsonConvert.DeserializeObject<EraDuelSave>(
            JsonConvert.SerializeObject(save)));
        var set = concealed.Options().FirstOrDefault(r => r.label.StartsWith("Set "));
        for (uint seed = 4; set.run == null && seed < 12; seed++)
        {
            concealed.Save.seed = seed;
            concealed = EraDuelHost.Restore(concealed.Save);
            set = concealed.Options().FirstOrDefault(r => r.label.StartsWith("Set "));
        }
        Assert.IsNotNull(set.run);
        {
            set.run();
            Play(concealed, "Review responses");
            var hidden = concealed.Board().Single(row => row.label.Contains("BackRow"));
            StringAssert.DoesNotContain("#",hidden.label);
            Assert.AreEqual("Set",hidden.tooltip);
        }
        var visible = host.History(false).ToArray();
        int recorded = host.History(true).Count();
        Play(host, "Review responses");
        CollectionAssert.AreEqual(visible,host.History(false).ToArray());
        Assert.AreEqual(recorded+1,host.History(true).Count());
        host.Save.firstModule = "Custom/NoLongerPresent";
        host = RoundTrip(host);
        Assert.IsFalse(host.Save.genders[39903]);
        Assert.AreEqual("Female", host.Save.firstGender);
        Play(host, "Review responses");
        Play(host, "Summon " + machines.GetDefinition(39903).name);
        Play(host, " · Effect 1");
        Assert.AreEqual("Search monster", host.Save.moves.Last().ability);
        var activated = host.Save.log.Last(entry => entry.effectNumber > 0);
        Assert.AreEqual(1, activated.effectNumber);
        Assert.AreEqual(host.Save.moves.Last().slot, activated.effectSlot);
        Assert.AreEqual(1, activated.player);
        StringAssert.Contains("C1 Activate", activated.text);
        StringAssert.EndsWith(" · Effect 1", activated.text);
        StringAssert.Contains("Chain 1", host.Status);
        host = RoundTrip(host);
        Assert.AreEqual(activated.effectNumber, host.Save.log.Last(entry => entry.effectNumber > 0).effectNumber);
        Play(host, "Resolve");
        StringAssert.Contains("choosing", host.Status);
        var fork = RoundTrip(host);
        var choice = host.Options().Last(r => r.run != null && r.label.Contains("#"));
        choice.run();
        Play(fork, choice.label);
        Assert.AreEqual(host.Status, fork.Status);
        CollectionAssert.AreEqual(host.Board().ToArray(), fork.Board().ToArray());
        Play(host, "Proceed · End");
        Play(host, "Next turn");
        StringAssert.Contains("Turn 2", host.Status);
        host = RoundTrip(host);
        var badMove = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        badMove.log.Add(null);
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(badMove));
        badMove.log.RemoveAt(badMove.log.Count - 1);
        int normal = badMove.moves.FindIndex(move => move.kind == EraDuelSave.Kind.Normal);
        badMove.moves[normal] = new EraDuelSave.Move(EraDuelSave.Kind.Normal, 55);
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(badMove));
        var badPhase = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        badPhase.moves[0] = new Move(Kind.NextTurn);
        StringAssert.Contains("Move 1 (NextTurn)", Assert.Throws<InvalidDataException>(
            () => EraDuelHost.Restore(badPhase)).Message);
        var badPick = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        int accepted = badPick.moves.FindIndex(move => move.kind == Kind.Accept);
        Assert.GreaterOrEqual(accepted, 0);
        badPick.moves[accepted] = new Move(Kind.Accept, int.MaxValue);
        StringAssert.Contains($"Move {accepted + 1} (Accept)", Assert.Throws<InvalidDataException>(
            () => EraDuelHost.Restore(badPick)).Message);
        host.Save.initialCards[0] = -1;
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(host.Save));
        save.format++;
        Assert.Throws<InvalidDataException>(() => EraDuelHost.Restore(save));
    }
}
