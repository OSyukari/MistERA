using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MistEra.Duels.Ocg;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class DuelCanvasPrefabChecks
{
    private static readonly string[] PrefabPaths =
    {
        "Assets/Scenes/GameLoop/Duel/Canvas_DuelSetup.prefab",
        "Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab",
        "Assets/Scenes/GameLoop/Duel/Canvas_DeckBuilder.prefab",
        "Assets/Resources/Duel/ComboCalculator.prefab",
        "Assets/Resources/Duel/DuelGoals.prefab",
    };

    private static readonly HashSet<string> OptionalFields = new HashSet<string>
    {
        "relatedPanel",
        "allButton",
        "noneButton",
        "optionsContainer",
    };

    [Test]
    public void DuelPrefabsHaveCleanScriptsWiredFieldsAndUniqueOptionIds()
    {
        foreach (string path in PrefabPaths)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, "Missing prefab: " + path);

            // 1. No missing scripts anywhere in the prefab hierarchy.
            foreach (var tr in prefab.GetComponentsInChildren<Transform>(true))
            {
                var comps = tr.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                    Assert.IsNotNull(comps[i], $"{path} has missing script on {tr.name}");
            }

            // 2. All public UnityEngine.Object fields on scr_Menu_Duel* and initScript_* are wired.
            foreach (var mb in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var t = mb.GetType();
                if (!t.Name.StartsWith("initScript_") && !typeof(scr_Menu_DuelCanvas).IsAssignableFrom(t))
                    continue;
                foreach (var field in t.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (!typeof(Object).IsAssignableFrom(field.FieldType)) continue;
                    if (OptionalFields.Contains(field.Name)) continue;
                    var value = (Object)field.GetValue(mb);
                    Assert.IsNotNull(value, $"{path}: {t.Name}.{field.Name} on {mb.name} is null");
                }
            }

            // 3. All persistent scr_SelectableText buttons on canvas prefabs have unique positive optionIDs.
            if (prefab.GetComponent<scr_Menu_DuelCanvas>() != null)
            {
                var seen = new HashSet<int>();
                foreach (var btn in prefab.GetComponentsInChildren<scr_SelectableText>(true))
                {
                    Assert.Greater(btn.optionID, 0, $"{path}: {btn.name} needs positive optionID");
                    Assert.IsTrue(seen.Add(btn.optionID), $"{path}: duplicate optionID {btn.optionID} on {btn.name}");
                }
            }
        }
    }

    [Test]
    public void CatalogCardDragParentsGhostToRootCanvasOutsideNestedCanvasAndMask()
    {
        var setTileDrag = typeof(scr_Menu_DuelCanvas).GetMethod("SetTileDrag",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(setTileDrag, "SetTileDrag method not found");
        var cardDragType = typeof(scr_Menu_DuelCanvas).GetNestedType("CardDrag", BindingFlags.NonPublic);
        Assert.IsNotNull(cardDragType, "CardDrag nested type not found");
        var ghostField = cardDragType.GetField("ghost", BindingFlags.Instance | BindingFlags.NonPublic);
        var dragKeyField = cardDragType.GetField("dragKey", BindingFlags.Instance | BindingFlags.Public);
        Assert.IsNotNull(ghostField, "CardDrag.ghost field not found");
        Assert.IsNotNull(dragKeyField, "CardDrag.dragKey field not found");

        var root = new GameObject("RootDeckCanvas", typeof(RectTransform), typeof(Canvas));
        try
        {
            var rootCanvas = root.GetComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var catalogPane = new GameObject("CatalogPane", typeof(RectTransform), typeof(RectMask2D));
            catalogPane.transform.SetParent(root.transform, false);

            var catalog = new GameObject("Catalog", typeof(RectTransform), typeof(Canvas));
            catalog.transform.SetParent(catalogPane.transform, false);

            var tile = new GameObject("CardTile", typeof(RectTransform));
            tile.transform.SetParent(catalog.transform, false);

            setTileDrag.Invoke(null, new object[] { tile, "Catalog:1234" });
            var dragger = tile.GetComponent(cardDragType);
            Assert.IsNotNull(dragger, "SetTileDrag did not attach CardDrag");

            var pointer = new PointerEventData(null)
            {
                button = PointerEventData.InputButton.Left,
                position = new Vector2(320f, 240f),
            };

            ((IBeginDragHandler)dragger).OnBeginDrag(pointer);
            var ghost = (RectTransform)ghostField.GetValue(dragger);
            Assert.IsNotNull(ghost, "Drag ghost was not created");
            Assert.AreEqual(root.transform, ghost.parent,
                "Drag ghost should be parented to the root Canvas so it is not clipped by CatalogPane's RectMask2D");
            Assert.IsNull(ghost.GetComponentInParent<RectMask2D>(), "Drag ghost must not be inside a RectMask2D");
            Assert.AreEqual("Catalog:1234", dragKeyField.GetValue(dragger));
            var group = ghost.GetComponent<CanvasGroup>();
            Assert.IsNotNull(group);
            Assert.IsFalse(group.blocksRaycasts);
            Assert.AreEqual(new Vector3(320f, 240f, 0f), ghost.position);

            pointer.position = new Vector2(500f, 300f);
            ((IDragHandler)dragger).OnDrag(pointer);
            Assert.AreEqual(new Vector3(500f, 300f, 0f), ghost.position);

            ((IEndDragHandler)dragger).OnEndDrag(pointer);
            Assert.IsNull(ghostField.GetValue(dragger));
            Assert.IsNull(dragKeyField.GetValue(dragger));
            Assert.IsTrue(ghost == null, "Drag ghost should be destroyed on OnEndDrag");

            // Interrupted drag via OnDisable also cleans up the ghost.
            ((IBeginDragHandler)dragger).OnBeginDrag(pointer);
            var secondGhost = (RectTransform)ghostField.GetValue(dragger);
            Assert.IsNotNull(secondGhost);
            var onDisable = cardDragType.GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(onDisable, "CardDrag.OnDisable method not found");
            onDisable.Invoke(dragger, null);
            Assert.IsNull(ghostField.GetValue(dragger));
            Assert.IsNull(dragKeyField.GetValue(dragger));
            Assert.IsTrue(secondGhost == null, "Drag ghost should be destroyed on OnDisable");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void UILozengeDrawsFourCornerDiamondMeshAndUsesGraphicColor()
    {
        var onPopulateMesh = typeof(UILozenge).GetMethod("OnPopulateMesh",
            BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(VertexHelper) }, null);
        Assert.IsNotNull(onPopulateMesh, "UILozenge.OnPopulateMesh not found");

        var go = new GameObject("LozengeTest", typeof(RectTransform), typeof(CanvasRenderer), typeof(UILozenge));
        try
        {
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(40f, 20f);
            var lozenge = go.GetComponent<UILozenge>();
            var expectedColor = new Color32(0, 168, 243, 255);
            lozenge.color = expectedColor;

            using (var vh = new VertexHelper())
            {
                onPopulateMesh.Invoke(lozenge, new object[] { vh });
                Assert.AreEqual(4, vh.currentVertCount);
                Assert.AreEqual(6, vh.currentIndexCount);

                var mesh = new Mesh();
                try
                {
                    vh.FillMesh(mesh);
                    var verts = mesh.vertices;
                    var colors = mesh.colors32;
                    Assert.AreEqual(new Vector3(0f, 10f, 0f), verts[0]);
                    Assert.AreEqual(new Vector3(20f, 0f, 0f), verts[1]);
                    Assert.AreEqual(new Vector3(0f, -10f, 0f), verts[2]);
                    Assert.AreEqual(new Vector3(-20f, 0f, 0f), verts[3]);
                    for (int i = 0; i < 4; i++)
                        Assert.AreEqual(expectedColor, colors[i], "Vertex color " + i);
                }
                finally
                {
                    Object.DestroyImmediate(mesh);
                }
            }

            rt.sizeDelta = Vector2.zero;
            using (var vh = new VertexHelper())
            {
                onPopulateMesh.Invoke(lozenge, new object[] { vh });
                Assert.AreEqual(0, vh.currentVertCount);
            }
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void DuelCardViewShowsPendulumScalesOnlyInLargeModeForPendulumCards()
    {
        if (OcgLibrary.CardCount == 0)
            OcgLibrary.InitializeDefault(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data")));

        var template = Resources.Load<prefab_DuelCardView>("Duel/DuelCardView");
        Assert.IsNotNull(template, "Missing Duel/DuelCardView prefab");
        foreach (var tr in template.GetComponentsInChildren<Transform>(true))
        {
            foreach (var comp in tr.GetComponents<Component>())
                Assert.IsNotNull(comp, $"DuelCardView prefab has missing script on {tr.name}");
        }

        var bindMethod = typeof(DuelCardView).GetMethod("Bind", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(bindMethod, "DuelCardView.Bind not found");

        var canvas = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
        try
        {
            var root = Object.Instantiate(template, canvas.transform, false);
            root.Palette.gameObject.SetActive(false);
            root.gameObject.SetActive(true);
            var view = root.View;
            view.gameObject.SetActive(true);
            view.SetMode(DuelCardView.DisplayMode.Large);
            var leftObj = view.transform.Find("Face/Inscriptions/PendulumLeft");
            var rightObj = view.transform.Find("Face/Inscriptions/PendulumRight");
            Assert.IsNotNull(leftObj, "Missing PendulumLeft in DuelCardView prefab");
            Assert.IsNotNull(rightObj, "Missing PendulumRight in DuelCardView prefab");
            Assert.IsNotNull(leftObj.GetComponent<UILozenge>(), "PendulumLeft missing UILozenge");
            Assert.IsNotNull(rightObj.GetComponent<UILozenge>(), "PendulumRight missing UILozenge");

            var pendulum = new CardsDB.CardInfo
            {
                id = 70488851,
                ocgId = 70488851,
                name = "Vidolium",
                type = "Pendulum Effect Monster",
                race = "Fairy",
                attribute = CardAttribute.DARK,
                level = 12,
                atk = 5000,
                def = 0,
            };
            bindMethod.Invoke(view, new object[] { pendulum, null, null, null, false, false });
            Assert.IsTrue(leftObj.gameObject.activeInHierarchy, "Left pendulum lozenge should show in Large mode");
            Assert.IsTrue(rightObj.gameObject.activeInHierarchy, "Right pendulum lozenge should show in Large mode");
            Assert.AreEqual("11", leftObj.GetComponentInChildren<scr_HoverableText>(true).replaceText);
            Assert.AreEqual("11", rightObj.GetComponentInChildren<scr_HoverableText>(true).replaceText);

            view.SetMode(DuelCardView.DisplayMode.Small);
            Assert.IsFalse(leftObj.gameObject.activeInHierarchy, "Left pendulum lozenge must be hidden in Small mode");
            Assert.IsFalse(rightObj.gameObject.activeInHierarchy, "Right pendulum lozenge must be hidden in Small mode");

            view.SetMode(DuelCardView.DisplayMode.Large);
            var nonPendulum = new CardsDB.CardInfo
            {
                id = 89631139,
                name = "Blue-Eyes White Dragon",
                type = "Normal Monster",
                race = "Dragon",
                attribute = CardAttribute.LIGHT,
                level = 8,
                atk = 3000,
                def = 2500,
            };
            bindMethod.Invoke(view, new object[] { nonPendulum, null, null, null, false, false });
            Assert.IsFalse(leftObj.gameObject.activeInHierarchy, "Left pendulum lozenge must hide for non-Pendulum card");
            Assert.IsFalse(rightObj.gameObject.activeInHierarchy, "Right pendulum lozenge must hide for non-Pendulum card");
        }
        finally
        {
            Object.DestroyImmediate(canvas);
        }
    }

    [Test]
    public void DuelCardViewLargeVariantInsetsApertureBelowHeaderAndWiresSidebars()
    {
        var small = Resources.Load<prefab_DuelCardView>("Duel/DuelCardView");
        var large = Resources.Load<prefab_DuelCardView>("Duel/DuelCardView_Large");
        Assert.IsNotNull(small, "Missing Duel/DuelCardView");
        Assert.IsNotNull(large, "Missing Duel/DuelCardView_Large");

        var smallAperture = (RectTransform)small.View.transform.Find("Face/Aperture");
        Assert.AreEqual(0f, smallAperture.offsetMax.y, 0.01f, "Small aperture should stay flush with top edge");

        var largeAperture = (RectTransform)large.View.transform.Find("Face/Aperture");
        var largeHeader = (RectTransform)large.View.transform.Find("Face/Inscriptions/Header");
        Assert.AreEqual(-largeHeader.sizeDelta.y, largeAperture.offsetMax.y, 0.01f,
            "Large aperture top edge should sit flush below Header");
        Assert.AreEqual(0f, largeAperture.offsetMin.y, 0.01f);
        Assert.IsTrue(large.View.transform.Find("Face/Inscriptions").gameObject.activeSelf);
        Assert.IsFalse(large.View.transform.Find("Face/SmallHeader").gameObject.activeSelf);

        foreach (var path in new[]
        {
            "Assets/Scenes/GameLoop/Duel/Canvas_DeckBuilder.prefab",
            "Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab",
        })
        {
            var canvas = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(canvas, "Missing " + path);
            prefab_DuelCardView sidebarCard = null;
            GameObject sidebarPortrait = null;
            var builderSidebar = canvas.GetComponentInChildren<initScript_DeckBuilderSidebar>(true);
            if (builderSidebar != null)
            {
                sidebarCard = builderSidebar.sidebarCard;
                sidebarPortrait = builderSidebar.sidebarPortraitRoot;
            }
            var duelInfo = canvas.GetComponentInChildren<initScript_DuelCardInfo>(true);
            if (duelInfo != null)
            {
                sidebarCard = duelInfo.sidebarCard;
                sidebarPortrait = duelInfo.sidebarPortraitRoot;
            }
            Assert.IsNotNull(sidebarCard, path + ": sidebarCard is null");
            Assert.IsNotNull(sidebarPortrait, path + ": sidebarPortraitRoot is null");
            Assert.AreEqual(large.gameObject, PrefabUtility.GetCorrespondingObjectFromSource(sidebarCard.gameObject),
                path + ": SidebarCard should instantiate DuelCardView_Large");
            var aperture = (RectTransform)sidebarCard.View.transform.Find("Face/Aperture");
            Assert.AreEqual(-50f, aperture.offsetMax.y, 0.01f, path + ": SidebarCard aperture top inset");
            Assert.AreEqual(sidebarCard.View.transform.Find("Face/Aperture/Art"), sidebarPortrait.transform.parent,
                path + ": SidebarPortrait should remain parented under Art");
            foreach (var tr in sidebarCard.GetComponentsInChildren<Transform>(true))
                foreach (var comp in tr.GetComponents<Component>())
                    Assert.IsNotNull(comp, $"{path}: missing script on {tr.name}");

            var inst = Object.Instantiate(canvas);
            try
            {
                var instBuilder = inst.GetComponentInChildren<initScript_DeckBuilderSidebar>(true);
                var instDuel = inst.GetComponentInChildren<initScript_DuelCardInfo>(true);
                var instCard = instBuilder != null ? instBuilder.sidebarCard : instDuel.sidebarCard;
                Assert.IsNotNull(instCard, path + " instance: sidebarCard is null");
                Assert.IsNotNull(instCard.View, path + " instance: sidebarCard.View is null");
                Assert.IsNotNull(instCard.Palette, path + " instance: sidebarCard.Palette is null");
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        // Verify direct prefab/compute references wired on consumers (no Resources.Load).
        var calc = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Duel/ComboCalculator.prefab")
            .GetComponent<initScript_DuelCalculator>();
        Assert.IsNotNull(calc.comboResultPrefab, "ComboCalculator.comboResultPrefab");
        Assert.IsNotNull(calc.comboOperationPrefab, "ComboCalculator.comboOperationPrefab");
        Assert.IsNotNull(calc.comboRankShader, "ComboCalculator.comboRankShader");

        var lib = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/prefab_deckSelect.prefab")
            .GetComponent<initScript_DeckBuilderLibrary>();
        Assert.IsNotNull(lib.deckEntryPrefab, "prefab_deckSelect.deckEntryPrefab");

        var goals = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Duel/DuelGoals.prefab")
            .GetComponent<initScript_DuelGoals>();
        Assert.IsNotNull(goals.matTexture, "DuelGoals.matTexture");

        foreach (var path in new[]
        {
            "Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab",
            "Assets/Scenes/GameLoop/Duel/Canvas_DeckBuilder.prefab",
            "Assets/Scenes/GameLoop/Duel/Canvas_DuelSetup.prefab",
        })
        {
            var menu = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<scr_Menu_DuelCanvas>();
            Assert.IsNotNull(menu.duelCardViewPrefab, path + ".duelCardViewPrefab");
            Assert.IsNotNull(menu.cardTextPrefab, path + ".cardTextPrefab");
            Assert.IsNotNull(menu.deckButtonPrefab, path + ".deckButtonPrefab");
            Assert.IsNotNull(menu.cardTilePrefab, path + ".cardTilePrefab");
            Assert.IsNotNull(menu.duelBoardTilePrefab, path + ".duelBoardTilePrefab");
            Assert.IsNotNull(menu.portraitPrefab, path + ".portraitPrefab");
            Assert.IsNotNull(menu.celestialBackTexture, path + ".celestialBackTexture");
            Assert.IsNotNull(menu.heartFaceTexture, path + ".heartFaceTexture");
            Assert.IsNotNull(menu.starFaceTexture, path + ".starFaceTexture");
            if (menu is scr_Menu_DuelBoard board)
            {
                Assert.IsNotNull(board.matTexture, path + ".matTexture");
                Assert.IsNotNull(board.cardButtonPrefab, path + ".cardButtonPrefab");
                Assert.IsNotNull(board.duelLogBlockPrefab, path + ".duelLogBlockPrefab");
            }
        }
    }

    [Test]
    public void DuelCommandMenuIntegratesDismissAndStaysFullyVisibleAcrossDecisionStates()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab");
        Assert.IsNotNull(prefab, "Missing Canvas_Duel.prefab");

        var copy = Object.Instantiate(prefab);
        try
        {
            copy.SetActive(true);
            var canvas = (RectTransform)copy.transform;
            canvas.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1920f);
            canvas.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 1080f);

            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            Assert.IsNotNull(board);
            var cmdMenu = board.commandMenu;
            Assert.IsNotNull(cmdMenu);
            Assert.IsNotNull(cmdMenu.menuBounds);
            Assert.IsNotNull(cmdMenu.dismissOverlay);
            Assert.IsNotNull(cmdMenu.commandPanel);

            // MenuBounds is a full-screen overlay above TimingColumn and Decision, with Dismiss behind Command.
            Assert.AreEqual(Vector2.zero, cmdMenu.menuBounds.anchorMin);
            Assert.AreEqual(Vector2.one, cmdMenu.menuBounds.anchorMax);
            Assert.AreSame(cmdMenu.menuBounds, cmdMenu.dismissOverlay.parent);
            Assert.AreEqual(Vector2.zero, cmdMenu.dismissOverlay.anchorMin);
            Assert.AreEqual(Vector2.one, cmdMenu.dismissOverlay.anchorMax);
            Assert.Less(cmdMenu.dismissOverlay.GetSiblingIndex(), cmdMenu.commandPanel.GetSiblingIndex());
            Assert.Less(board.timingColumn.GetSiblingIndex(), cmdMenu.menuBounds.GetSiblingIndex());
            Assert.Less(board.decision.transform.GetSiblingIndex(), cmdMenu.menuBounds.GetSiblingIndex());

            foreach (bool initial in new[] { true, false })
            {
                cmdMenu.menuBounds.gameObject.SetActive(initial);
                cmdMenu.dismissOverlay.gameObject.SetActive(initial);
                cmdMenu.commandPanel.gameObject.SetActive(initial);
                board.PrepareInitialVisibility();
                Assert.IsTrue(cmdMenu.menuBounds.gameObject.activeSelf);
                Assert.IsFalse(cmdMenu.dismissOverlay.gameObject.activeSelf);
                Assert.IsFalse(cmdMenu.commandPanel.gameObject.activeSelf);
            }

            var sidebar = board.cardInfo.cardInfoRoot;
            sidebar.gameObject.SetActive(true);
            var title = board.decision.titleRow;
            var command = cmdMenu.commandPanel;
            float outlineMargin = command.TryGetComponent<UIOutline>(out var outline) &&
                outline.enabled && outline.Display && outline.Outward ? outline.Size : 0f;

            void AssertFullyVisible(string label, bool checkSidebar)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(command);
                var corners = new Vector3[4];
                command.GetWorldCorners(corners);
                float xMin = float.PositiveInfinity, yMin = float.PositiveInfinity;
                float xMax = float.NegativeInfinity, yMax = float.NegativeInfinity;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = canvas.InverseTransformPoint(corners[i]);
                    if (p.x < xMin) xMin = p.x;
                    if (p.y < yMin) yMin = p.y;
                    if (p.x > xMax) xMax = p.x;
                    if (p.y > yMax) yMax = p.y;
                }
                Assert.GreaterOrEqual(xMin, canvas.rect.xMin + outlineMargin - 0.05f, label + " xMin clipped");
                Assert.LessOrEqual(xMax, canvas.rect.xMax - outlineMargin + 0.05f, label + " xMax clipped");
                Assert.GreaterOrEqual(yMin, canvas.rect.yMin + outlineMargin - 0.05f, label + " yMin clipped");
                Assert.LessOrEqual(yMax, canvas.rect.yMax - outlineMargin + 0.05f, label + " yMax clipped");
                if (checkSidebar)
                {
                    float sidebarRight = canvas.InverseTransformPoint(sidebar.TransformPoint(sidebar.rect.max)).x;
                    Assert.GreaterOrEqual(xMin, sidebarRight - 0.05f, label + " overlaps CardInfo");
                }
            }

            command.gameObject.SetActive(true);
            cmdMenu.closeInfoButton.gameObject.SetActive(true);
            cmdMenu.confirmLeaveButton.transform.SetParent(cmdMenu.commandsContent, false);
            cmdMenu.confirmLeaveButton.gameObject.SetActive(true);

            // 1. Folded decision (title at bottom of canvas) + centered Exit menu (结束对战).
            board.decision.SetState(true, false, false, false);
            Canvas.ForceUpdateCanvases();
            cmdMenu.FitMatchCommands(title, sidebar, null);
            AssertFullyVisible("FoldedDecision/Centered", false);

            // 2. Folded decision + clicks at all corners and center.
            var samplePoints = new[]
            {
                canvas.rect.min,
                new Vector2(canvas.rect.xMin, canvas.rect.yMax),
                new Vector2(canvas.rect.xMax, canvas.rect.yMin),
                canvas.rect.max,
                canvas.rect.center,
            };
            foreach (var pt in samplePoints)
            {
                var click = RectTransformUtility.WorldToScreenPoint(null, canvas.TransformPoint(pt));
                cmdMenu.FitMatchCommands(title, sidebar, click);
                AssertFullyVisible("FoldedDecision/Click " + pt, true);
            }

            // 3. Expanded decision + centered and corner clicks.
            board.decision.SetState(true, true, true, true);
            Canvas.ForceUpdateCanvases();
            cmdMenu.FitMatchCommands(title, sidebar, null);
            AssertFullyVisible("ExpandedDecision/Centered", false);
            foreach (var pt in samplePoints)
            {
                var click = RectTransformUtility.WorldToScreenPoint(null, canvas.TransformPoint(pt));
                cmdMenu.FitMatchCommands(title, sidebar, click);
                AssertFullyVisible("ExpandedDecision/Click " + pt, true);
            }

            // 4. No decision + empty and populated rows.
            board.decision.SetState(false, false, false, false);
            foreach (bool populated in new[] { false, true })
            {
                cmdMenu.confirmLeaveButton.gameObject.SetActive(populated);
                cmdMenu.FitMatchCommands(title, sidebar, null);
                Assert.AreEqual(populated, cmdMenu.commandsPane.gameObject.activeSelf);
                AssertFullyVisible("NoDecision/Centered/populated=" + populated, false);
                foreach (var pt in samplePoints)
                {
                    var click = RectTransformUtility.WorldToScreenPoint(null, canvas.TransformPoint(pt));
                    cmdMenu.FitMatchCommands(title, sidebar, click);
                    AssertFullyVisible($"NoDecision/Click {pt}/populated={populated}", true);
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    [Test]
    public void DuelRightClickCancelsOpenDecisionDoesNotFoldMandatoryAndUnfoldsFoldedDecision()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab");
        Assert.IsNotNull(prefab, "Missing Canvas_Duel.prefab");

        var copy = Object.Instantiate(prefab);
        try
        {
            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            Assert.IsNotNull(board);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var baseType = typeof(scr_Menu_DuelCanvas);
            var windowEnum = baseType.GetNestedType("BoardWindow", BindingFlags.NonPublic);
            Assert.IsNotNull(windowEnum, "BoardWindow enum not found");
            var fBoardWindow = baseType.GetField("boardWindow", flags);
            var fBeforeExit = baseType.GetField("beforeExit", flags);
            var fDecisionWindow = baseType.GetField("decisionWindow", flags);
            var fDecisionFolded = baseType.GetField("decisionFolded", flags);
            var fDecisionCancel = baseType.GetField("decisionCancel", flags);
            var mRightClickBoard = baseType.GetMethod("RightClickBoard", flags);
            Assert.IsNotNull(mRightClickBoard, "RightClickBoard method not found");

            object winNone = System.Enum.Parse(windowEnum, "None");
            object winResponses = System.Enum.Parse(windowEnum, "Responses");
            object winRoles = System.Enum.Parse(windowEnum, "Roles");
            object winExit = System.Enum.Parse(windowEnum, "Exit");

            // 1. Open cancelable decision -> right click cancels and does not fold.
            int canceled = 0;
            fDecisionWindow.SetValue(board, winResponses);
            fBoardWindow.SetValue(board, winResponses);
            fDecisionFolded.SetValue(board, false);
            fDecisionCancel.SetValue(board, (System.Action)(() => canceled++));
            mRightClickBoard.Invoke(board, null);
            Assert.AreEqual(1, canceled, "Open cancelable decision should cancel on right click");
            Assert.IsFalse((bool)fDecisionFolded.GetValue(board));

            // 2. Open non-cancelable decision -> right click does nothing (must not fold).
            fDecisionWindow.SetValue(board, winResponses);
            fBoardWindow.SetValue(board, winResponses);
            fDecisionFolded.SetValue(board, false);
            fDecisionCancel.SetValue(board, null);
            mRightClickBoard.Invoke(board, null);
            Assert.IsFalse((bool)fDecisionFolded.GetValue(board), "Mandatory decision must not fold on right click");
            Assert.AreEqual(winResponses, fBoardWindow.GetValue(board));

            // 3. Open EffectYesNo / YesNo (Roles) with No cancel callback -> right click chooses No.
            fDecisionWindow.SetValue(board, winRoles);
            fBoardWindow.SetValue(board, winRoles);
            fDecisionFolded.SetValue(board, false);
            fDecisionCancel.SetValue(board, (System.Action)(() => canceled++));
            mRightClickBoard.Invoke(board, null);
            Assert.AreEqual(2, canceled, "Yes/No prompt should answer No on right click");

            // 4. Folded decision -> first right click unfolds (does not cancel), second right click cancels.
            fDecisionWindow.SetValue(board, winResponses);
            fBoardWindow.SetValue(board, winNone);
            fDecisionFolded.SetValue(board, true);
            fDecisionCancel.SetValue(board, (System.Action)(() => canceled++));
            mRightClickBoard.Invoke(board, null);
            Assert.IsFalse((bool)fDecisionFolded.GetValue(board), "First right click on folded decision should unfold");
            Assert.AreEqual(winResponses, fBoardWindow.GetValue(board));
            Assert.AreEqual(2, canceled, "Unfolding should not cancel immediately");
            mRightClickBoard.Invoke(board, null);
            Assert.AreEqual(3, canceled, "Second right click after unfolding should cancel");

            // 5. Overlay (Exit) over folded decision -> closes Exit first, then unfolds, then cancels.
            fDecisionWindow.SetValue(board, winResponses);
            fBoardWindow.SetValue(board, winExit);
            fBeforeExit.SetValue(board, winNone);
            fDecisionFolded.SetValue(board, true);
            fDecisionCancel.SetValue(board, (System.Action)(() => canceled++));
            mRightClickBoard.Invoke(board, null);
            Assert.AreEqual(winNone, fBoardWindow.GetValue(board), "First right click should close Exit overlay");
            Assert.IsTrue((bool)fDecisionFolded.GetValue(board));
            Assert.AreEqual(3, canceled);
            mRightClickBoard.Invoke(board, null);
            Assert.AreEqual(winResponses, fBoardWindow.GetValue(board), "Second right click should unfold decision");
            Assert.IsFalse((bool)fDecisionFolded.GetValue(board));
            Assert.AreEqual(3, canceled);
            mRightClickBoard.Invoke(board, null);
            Assert.AreEqual(4, canceled, "Third right click should cancel decision");

            // 6. Right click inside the decision panel's ScrollRect (with hover-only CardPointer on decision.window)
            // must forward to HandleRightClick instead of being swallowed.
            var ptrType = baseType.GetNestedType("CardPointer", BindingFlags.NonPublic);
            Assert.IsNotNull(ptrType, "CardPointer not found");
            baseType.GetField("liveBoard", flags).SetValue(board, true);
            board.decision.SetState(true, true, true, true);
            if (board.decision.window.GetComponent(ptrType) == null)
                board.decision.window.gameObject.AddComponent(ptrType);
            fDecisionWindow.SetValue(board, winResponses);
            fBoardWindow.SetValue(board, winResponses);
            fDecisionFolded.SetValue(board, false);
            fDecisionCancel.SetValue(board, (System.Action)(() => canceled++));
            var rightEvt = new PointerEventData(null)
            {
                button = PointerEventData.InputButton.Right,
                pressPosition = Vector2.zero,
                position = Vector2.zero,
            };
            ExecuteEvents.ExecuteHierarchy(board.decision.choicesPane.gameObject, rightEvt, ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(5, canceled, "Right click inside decision ScrollRect should cancel open cancelable decision");
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    [Test]
    public void DuelCardInfoFoldsViaRectMaskPaddingAndExpandsOnCardOrPanelHover()
    {
        var boardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab");
        Assert.IsNotNull(boardPrefab, "Missing Canvas_Duel.prefab");

        var copy = Object.Instantiate(boardPrefab);
        try
        {
            copy.SetActive(true);
            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            Assert.IsNotNull(board);
            var info = board.cardInfo;
            Assert.IsNotNull(info);
            Assert.IsNotNull(info.foldSpacer, "CardInfo must have foldSpacer wired");
            Assert.AreEqual(0, info.foldSpacer.transform.GetSiblingIndex(), "FoldSpacer must be first child of CardInfo");
            float configuredSpacerHeight = info.foldSpacer.preferredHeight;
            Assert.Greater(configuredSpacerHeight, 0f, "FoldSpacer LayoutElement should define folded push-down height");
            Assert.Greater(info.foldDuration, 0f, "foldDuration should default to a smooth transition");

            // CardInfo keeps full-height transparent raycast Image so hovering the blank area above the card expands it.
            var raycastImg = info.cardInfoRoot.GetComponent<Image>();
            Assert.IsNotNull(raycastImg);
            Assert.IsTrue(raycastImg.raycastTarget);
            Assert.AreEqual(0f, raycastImg.color.a, 0.001f);

            // Starts folded (FoldSpacer at configured height) and hidden until a card is highlighted.
            board.PrepareInitialVisibility();
            Assert.IsFalse(info.cardInfoRoot.gameObject.activeSelf, "CardInfo starts hidden when nothing is highlighted");
            Assert.IsFalse(info.IsExpanded);
            Assert.AreEqual(configuredSpacerHeight, info.foldSpacer.preferredHeight, 0.05f);
            Assert.AreEqual(configuredSpacerHeight, info.foldSpacer.minHeight, 0.05f);

            // Show CardInfo as if a card is highlighted.
            info.cardInfoRoot.gameObject.SetActive(true);

            // Hovering a card expands CardInfo (FoldSpacer height == 0); leaving folds back.
            info.SetCardHovered(true);
            Assert.IsTrue(info.IsExpanded);
            Assert.AreEqual(0f, info.foldSpacer.preferredHeight, 0.05f);

            info.SetCardHovered(false);
            Assert.IsFalse(info.IsExpanded);
            Assert.AreEqual(configuredSpacerHeight, info.foldSpacer.preferredHeight, 0.05f);

            // Hovering CardInfo (including blank area over FoldSpacer) expands it; leaving folds back.
            var evt = new PointerEventData(null);
            info.OnPointerEnter(evt);
            Assert.IsTrue(info.IsExpanded);
            Assert.AreEqual(0f, info.foldSpacer.preferredHeight, 0.05f);

            info.OnPointerExit(evt);
            Assert.IsFalse(info.IsExpanded);
            Assert.AreEqual(configuredSpacerHeight, info.foldSpacer.preferredHeight, 0.05f);
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    [Test]
    public void DuelHistoryColumnFoldsToDeckHeightAndExpandsOnHover()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab");
        Assert.IsNotNull(prefab, "Missing Canvas_Duel.prefab");

        var copy = Object.Instantiate(prefab);
        try
        {
            copy.SetActive(true);
            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            Assert.IsNotNull(board);
            var history = board.historyColumn;
            Assert.IsNotNull(history);
            Assert.IsNotNull(history.historyPaneLayout, "historyPaneLayout must be wired");

            var raycastImg = history.historyColumnRoot.GetComponent<Image>();
            Assert.IsNotNull(raycastImg, "HistoryColumn needs a transparent raycast Image for hover detection");
            Assert.IsTrue(raycastImg.raycastTarget);
            Assert.AreEqual(0f, raycastImg.color.a, 0.001f);
            Assert.AreEqual(TextAnchor.LowerLeft, history.historyColumnRoot.GetComponent<VerticalLayoutGroup>().childAlignment);
            Assert.Greater(history.historyPaneLayout.preferredHeight, 0f, "HistoryPane LayoutElement should define folded preferredHeight");
            Assert.Greater(history.foldDuration, 0f, "foldDuration should default to a smooth transition");

            float configuredFoldedHeight = history.historyPaneLayout.preferredHeight;

            // PrepareInitialVisibility starts the log folded (flexibleHeight == 0, preferredHeight preserved).
            board.PrepareInitialVisibility();
            Assert.IsFalse(history.IsExpanded);
            Assert.AreEqual(0f, history.historyPaneLayout.flexibleHeight, 0.001f);
            Assert.AreEqual(configuredFoldedHeight, history.historyPaneLayout.preferredHeight, 0.001f);

            // Hovering RightColumn expands (flexibleHeight == 1); leaving folds back (flexibleHeight == 0).
            var evt = new PointerEventData(null);
            history.OnPointerEnter(evt);
            Assert.IsTrue(history.IsExpanded);
            Assert.AreEqual(1f, history.historyPaneLayout.flexibleHeight, 0.001f);

            history.OnPointerExit(evt);
            Assert.IsFalse(history.IsExpanded);
            Assert.AreEqual(0f, history.historyPaneLayout.flexibleHeight, 0.001f);
            Assert.AreEqual(configuredFoldedHeight, history.historyPaneLayout.preferredHeight, 0.001f);
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    [Test]
    public void DuelCardViewAndDetailsReflectLiveOcgCardState()
    {
        if (OcgLibrary.CardCount == 0)
            OcgLibrary.InitializeDefault(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data")));

        var template = AssetDatabase.LoadAssetAtPath<prefab_DuelCardView>("Assets/Scenes/GameLoop/Duel/Board/DuelCardView.prefab");
        Assert.IsNotNull(template, "Missing Assets/Scenes/GameLoop/Duel/Board/DuelCardView.prefab");
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var bindMethod = typeof(DuelCardView).GetMethod("Bind", hidden);
        var applyLiveMethod = typeof(DuelCardView).GetMethod("ApplyLiveState", hidden);
        Assert.IsNotNull(bindMethod, "DuelCardView.Bind not found");
        Assert.IsNotNull(applyLiveMethod, "DuelCardView.ApplyLiveState not found");

        var starsField = typeof(DuelCardView).GetField("stars", hidden);
        var attackField = typeof(DuelCardView).GetField("attack", hidden);
        var defenseField = typeof(DuelCardView).GetField("defense", hidden);
        var tunerField = typeof(DuelCardView).GetField("tunerBadge", hidden);
        var starCountField = typeof(DuelStarLine).GetField("count", hidden);

        var previousLanguage = LocalizeDictionary.Instance;
        var languageProp = typeof(LocalizeDictionary).GetProperty("Instance");
        var cacheField = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var previousCache = cacheField.GetValue(null);

        var canvas = new GameObject("TestLiveCardCanvas", typeof(RectTransform), typeof(Canvas));
        try
        {
            var dictionary = canvas.AddComponent<LocalizeDictionary>();
            dictionary.Index = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(Path.Combine(
                Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_DuelBuilder.json"))).Dictionary;
            dictionary.Index.cachedLang = "zh-cn";
            languageProp.SetValue(null, dictionary);
            cacheField.SetValue(null, new Dictionary<string, string>());

            var root = Object.Instantiate(template, canvas.transform, false);
            root.Palette.gameObject.SetActive(false);
            root.gameObject.SetActive(true);
            var view = root.View;
            view.gameObject.SetActive(true);
            view.SetMode(DuelCardView.DisplayMode.Large);

            // Trudea printed: Level 4, DARK, Pyro, Effect Monster, ATK 1000, DEF 2000.
            var trudea = new CardsDB.CardInfo
            {
                id = 42493140,
                ocgId = 42493140,
                name = "Centur-Ion Trudea",
                type = "Effect Monster",
                race = "Pyro",
                attribute = CardAttribute.DARK,
                level = 4,
                atk = 1000,
                def = 2000,
                eraGender = "Female",
            };
            bindMethod.Invoke(view, new object[] { trudea, null, null, null, false, false });
            var stars = (DuelStarLine)starsField.GetValue(view);
            Assert.AreEqual(4, (int)starCountField.GetValue(stars), "Static bind should show printed Level 4");

            // Live state after Trudea's +4 level effect, +500 ATK buff, -800 DEF debuff, and Tuner grant.
            var liveMonster = new OcgCardInfo
            {
                Code = 42493140,
                Type = OcgEraCards.TypeMonster | OcgEraCards.TypeEffect | OcgEraCards.TypeTuner,
                Level = 8,
                Attribute = 0x20, // DARK
                Race = OcgEraCards.ExpandRace(0x80), // Pyro + expanded Elemental
                Attack = 1500,
                Defense = 1200,
                BaseAttack = 1000,
                BaseDefense = 2000,
            };
            applyLiveMethod.Invoke(view, new object[] { liveMonster, "Female", null });
            Assert.AreEqual(8, (int)starCountField.GetValue(stars), "Large card face should reflect live Level 8");
            Assert.IsTrue(((GameObject)tunerField.GetValue(view)).activeSelf, "Tuner badge should reflect live TypeTuner");
            var atkText = ((scr_HoverableText)attackField.GetValue(view)).replaceText;
            var defText = ((scr_HoverableText)defenseField.GetValue(view)).replaceText;
            Assert.IsTrue(atkText.Contains("1500") && !atkText.Contains("<color="), "Card face ATK should show pure current value: " + atkText);
            Assert.IsTrue(defText.Contains("1200") && !defText.Contains("<color="), "Card face DEF should show pure current value: " + defText);

            // Live state when Trudea is placed in S/T zone as a Continuous Trap.
            var liveTrap = new OcgCardInfo
            {
                Code = 42493140,
                Type = OcgEraCards.TypeTrap | OcgEraCards.TypeContinuous,
            };
            applyLiveMethod.Invoke(view, new object[] { liveTrap, "Female", null });
            Assert.AreEqual(0, (int)starCountField.GetValue(stars), "Trap state should hide monster stars");
            Assert.IsFalse(((scr_HoverableText)attackField.GetValue(view)).gameObject.activeSelf, "Trap state should hide ATK");

            // Details text: increased stats in green (#5CE65C), decreased stats in red (#FF6666), race expansion collapsed.
            var statsMethod = typeof(scr_Menu_DuelCanvas).GetMethod("CardStats", BindingFlags.Static | BindingFlags.NonPublic);
            var typeMethod = typeof(scr_Menu_DuelCanvas).GetMethod("CardTypeData", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(statsMethod, "CardStats not found");
            Assert.IsNotNull(typeMethod, "CardTypeData not found");
            string statsLine = (string)statsMethod.Invoke(null, new object[] { trudea, liveMonster });
            Assert.IsTrue(statsLine.Contains("8") && statsLine.Contains("#5CE65C"), "Increased level/ATK should be colored green: " + statsLine);
            Assert.IsTrue(statsLine.Contains("1500"), "Live ATK should appear in stats line: " + statsLine);
            Assert.IsTrue(statsLine.Contains("1200") && statsLine.Contains("#FF6666"), "Decreased DEF should be colored red: " + statsLine);
            Assert.IsNull(statsMethod.Invoke(null, new object[] { trudea, liveTrap }), "Continuous Trap state should omit monster stats line");

            var races = OcgEraCards.RaceNames(OcgEraCards.ExpandRace(0x80), "Pyro");
            Assert.AreEqual(1, races.Count, "Pyro should not duplicate auto-expanded ERA Elemental race");
            Assert.AreEqual("Pyro", races[0]);
        }
        finally
        {
            languageProp.SetValue(null, previousLanguage);
            cacheField.SetValue(null, previousCache);
            Object.DestroyImmediate(canvas);
        }
    }
}
