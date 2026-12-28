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
    [Test]
    public void DuelLoadingScreenUsesDiagonalCardAndResetsForCampaignLoads()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/System.unity");
        var previous = scr_System_LoadingScreen.current;
        try
        {
            scr_System_LoadingScreen screen = null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<scr_System_LoadingScreen>(true) is scr_System_LoadingScreen found)
                    screen = found;
            Assert.NotNull(screen);
            Assert.NotNull(screen.progressBar);
            Assert.NotNull(screen.statusTitle);
            Assert.NotNull(screen.statusLabel);
            var serialized = new SerializedObject(screen);
            var card = serialized.FindProperty("duelCard").objectReferenceValue as RawImage;
            Assert.NotNull(card);
            Assert.Greater(serialized.FindProperty("duelRotationSeconds").floatValue, 0f);
            var container = serialized.FindProperty("duelCardContainer").objectReferenceValue as RectTransform;
            var pivot = serialized.FindProperty("duelCardPivot").objectReferenceValue as RectTransform;
            Assert.AreSame(screen.transform, container.parent);
            Assert.AreSame(container, pivot.parent);
            Assert.AreSame(pivot, card.transform.parent);
            Assert.AreEqual(Vector2.right, container.anchorMin);
            Assert.AreEqual(Vector2.right, container.anchorMax);
            var originalSize = container.sizeDelta;
            var originalUV = card.uvRect;
            Assert.IsFalse(card.raycastTarget);
            // No language service or PlayMode animation loop in a preview scene.
            serialized.FindProperty("duelRotationSeconds").floatValue = 0f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            screen.statusLabel = null;
            foreach (bool initial in new[] { false, true })
            {
                container.gameObject.SetActive(initial);
                pivot.gameObject.SetActive(initial);
                card.gameObject.SetActive(initial);
                typeof(scr_System_LoadingScreen).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(screen, null);
                Assert.IsFalse(card.gameObject.activeSelf);
                screen.ShowDuel("Loading duel", null, Texture2D.whiteTexture);
                Assert.IsTrue(screen.DuelLoading && card.gameObject.activeInHierarchy);
                Assert.AreSame(Texture2D.whiteTexture, card.texture);
                Assert.IsTrue(screen.SelfCanvasGroup.blocksRaycasts);
                screen.SetProgress(0.5f, "");
                CheckCardTurn(screen, container, pivot, card);
                container.sizeDelta = new Vector2(originalSize.x / 2, originalSize.y);
                CheckCardTurn(screen, container, pivot, card);
                container.sizeDelta = new Vector2(originalSize.x, originalSize.y / 2);
                CheckCardTurn(screen, container, pivot, card);
                container.sizeDelta = originalSize;
                Assert.AreEqual(0.5f, screen.progressBar.value);
                screen.Show();
                Assert.IsFalse(screen.DuelLoading || card.gameObject.activeSelf || container.gameObject.activeSelf);
                Assert.AreEqual(Quaternion.identity, pivot.localRotation);
                Assert.AreEqual(originalUV, card.uvRect);
                Assert.IsNull(card.texture);
                screen.ShowDuel("Loading duel", null, Texture2D.whiteTexture);
                Assert.IsTrue(card.gameObject.activeInHierarchy);
                screen.Hide();
                Assert.IsFalse(screen.DuelLoading || card.gameObject.activeSelf || screen.SelfCanvasGroup.blocksRaycasts);
            }
        }
        finally
        {
            scr_System_LoadingScreen.current = previous;
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static void CheckCardTurn(scr_System_LoadingScreen screen, RectTransform container, RectTransform pivot, RawImage card)
    {
        var turn = typeof(scr_System_LoadingScreen).GetMethod("SetDuelCardAngle", BindingFlags.NonPublic | BindingFlags.Instance);
        var rect = card.rectTransform;
        var corners = new Vector3[4];
        rect.GetLocalCorners(corners);
        float side = Mathf.Min(container.rect.width, container.rect.height);
        Assert.Greater(side, 0f);
        Assert.AreEqual(side, rect.rect.size.magnitude, 0.001f);
        Assert.AreEqual(96f / 140f, rect.rect.width / rect.rect.height, 0.001f);
        foreach (float angle in new[] { 0f, 45f, 89f, 91f, 180f, 269f, 271f, 360f, 540f })
        {
            turn.Invoke(screen, new object[] { angle });
            float cosine = Mathf.Cos(angle * Mathf.Deg2Rad);
            Assert.AreEqual(cosine < 0, card.uvRect.width < 0);
            for (int i = 0; i < corners.Length; i++)
            {
                var point = pivot.localPosition + pivot.localRotation * (rect.localPosition + rect.localRotation * corners[i]);
                var offset = point - (Vector3)container.rect.center;
                Assert.LessOrEqual(Mathf.Abs(offset.x), side / 2 + 0.001f);
                Assert.LessOrEqual(Mathf.Abs(offset.y), side / 2 + 0.001f);
                if (i == 0 || i == 2) // Bottom left and top right stay on the vertical axis.
                {
                    Assert.AreEqual(0f, offset.x, 0.001f);
                    Assert.AreEqual(0f, offset.z, 0.001f);
                    Assert.AreEqual(i == 0 ? -side / 2 : side / 2, offset.y, 0.001f);
                }
                else
                    Assert.AreEqual((i == 1 ? -1 : 1) * cosine * rect.rect.width * rect.rect.height / side, offset.x, 0.001f);
            }
        }
    }

    [Test]
    public void StagedBoardReusesPreparedTilesOnFirstDraw()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab");
        var copy = Object.Instantiate(prefab);
        try
        {
            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var prepare = typeof(scr_Menu_DuelCanvas).GetMethod("PrepareBoardTiles", flags);
            var take = typeof(scr_Menu_DuelCanvas).GetMethod("TakeDirectTile", flags);
            var rows = new Transform[] { board.frontZones, board.backZones, board.oppFront, board.oppBack, board.sharedZones };
            var counts = System.Array.ConvertAll(rows, row => row.childCount);
            var job = (System.Collections.IEnumerator)prepare.Invoke(board, null);
            while (job.MoveNext()) Assert.IsNull(job.Current);
            for (int i = 0; i < rows.Length; ++i)
            {
                var row = rows[i];
                Assert.AreEqual(counts[i] + 7, row.childCount);
                for (int column = 0; column < 7; ++column)
                    take.Invoke(board, new object[] { row, true });
                Assert.AreEqual(counts[i] + 7, row.childCount, "First draw allocated a second row of tiles");
            }
        }
        finally { Object.DestroyImmediate(copy); }
    }

    [Test]
    public void PortraitFolderPreparationYieldsAndPublishesOnlyCurrentResults()
    {
        var previous = scr_System_Serializer.current;
        var previousControl = scr_System_CentralControl.current;
        var root = new GameObject("Portrait folder check");
        root.SetActive(false);
        const string path = "pack/test+folder";
        const string key = "test+folder/category/image.png";
        var method = typeof(GlobalPortraitTemplate).GetMethod("WarmFolder", BindingFlags.Static | BindingFlags.NonPublic);
        System.Collections.IEnumerator StartLoad() =>
            (System.Collections.IEnumerator)method.Invoke(null, new object[] { path, true });
        void Finish(System.Collections.IEnumerator job)
        {
            var limit = System.Diagnostics.Stopwatch.StartNew();
            while (job.MoveNext())
            {
                Assert.Less(limit.ElapsedMilliseconds, 10000L);
                System.Threading.Thread.Sleep(1);
            }
        }
        try
        {
            var serializer = scr_System_Serializer.current = root.AddComponent<scr_System_Serializer>();
            serializer.ShortFileAddress[key] = "/assets/pack/" + key;
            var control = scr_System_CentralControl.current = root.AddComponent<scr_System_CentralControl>();
            serializer.MasterList = new MasterList();
            const string id = "testAsyncPortrait";
            serializer.MasterList.Character_Bases.SetChara(new Character_SerializableTrainable
            {
                baseID = id,
                Portrait = new PortraitManager
                {
                    useGlobalHandler = new List<PortraitManager.GlobalHandlerEntry> { new() { path = path } }
                }
            });
            var image = new PortraitManager.CharaPortrait_Image();
            image.Variants.Add(new PortraitManager.PortraitVariant { PortraitVariantData = { "$foldername$/category/.*" } });
            image.Variants.Add(new PortraitManager.PortraitVariant { PortraitVariantData = { "missing" } });
            serializer.GlobalPortraitTemplateJson = Newtonsoft.Json.JsonConvert.SerializeObject(
                new List<PortraitManager.CharaPortrait> { image }, UtilityEX.SerializerSettings);
            var stale = StartLoad();
            Assert.IsTrue(stale.MoveNext());
            Assert.IsEmpty(serializer.GlobalPortraitByFolder);
            serializer.GlobalPortraitTemplateJson += " ";
            Finish(stale);
            Assert.IsEmpty(serializer.GlobalPortraitByFolder);
            var manager = new PortraitManager { portraitBaseIDOverride = id };
            var drive = typeof(scr_Menu_DuelCanvas).GetMethod("DrivePortraitCache", BindingFlags.NonPublic | BindingFlags.Static);
            var load = (System.Collections.IEnumerator)drive.Invoke(null, new object[] { manager.CacheInternal(null) });
            Assert.IsTrue(load.MoveNext());
            Assert.IsNull(load.Current);
            Assert.IsEmpty(serializer.GlobalPortraitByFolder);
            Finish(load);
            var result = serializer.GlobalPortraitByFolder[path];
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(1, result[0].Variants.Count);
            CollectionAssert.AreEqual(new[] { key }, result[0].Variants[0].ImagePaths);
            var handlers = control.GetGlobalPortraitHandlers(id);
            Assert.AreEqual(1, handlers.Count);
            Assert.AreSame(result[0].Variants[0], handlers[0].Variants[0]);
            Assert.IsFalse(StartLoad().MoveNext());
            Assert.AreSame(result, GlobalPortraitTemplate.GetHandlers(path, true));
        }
        finally
        {
            scr_System_Serializer.current = previous;
            scr_System_CentralControl.current = previousControl;
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void DuelPortraitLoadingFinishesEmptyRosterAndUnwindsInterruptedHandlers()
    {
        float progress = 0f;
        var empty = new MistEra.Duels.EraDuelRoster().CacheDuelPortraits((value, name) =>
        {
            progress = value;
            Assert.IsNull(name);
        });
        Assert.IsFalse(empty.MoveNext());
        Assert.AreEqual(1f, progress);
        var previous = scr_System_CampaignManager.current;
        var root = new GameObject("Duel portrait loading check");
        root.SetActive(false);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var campaign = scr_System_CampaignManager.current = root.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields)
                .SetValue(campaign, new Dictionary<int, Character_Trainable> { [17] = actor });
            typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, 17);
            typeof(Character_Trainable).GetField("_callName", fields).SetValue(actor, "Duelist");
            typeof(Character_Trainable).GetField("Portrait", fields).SetValue(actor, new PortraitManager());
            var roster = new MistEra.Duels.EraDuelRoster();
            roster.BindDuelist(1, 17);
            var updates = new List<(float, string)>();
            var load = roster.CacheDuelPortraits((value, name) => updates.Add((value, name)));
            Assert.IsTrue(load.MoveNext());
            Assert.IsNull(load.Current, "Render the name before portrait initialization");
            Assert.AreEqual((0f, "Duelist"), updates[0]);
            Assert.IsTrue(load.MoveNext());
            Assert.IsInstanceOf<System.Collections.IEnumerator>(load.Current);
            Assert.AreEqual(1, updates.Count);
            Assert.IsFalse(load.MoveNext());
            Assert.AreEqual((1f, (string)null), updates[1]);
            var interrupted = roster.CacheDuelPortraits(null);
            Assert.IsTrue(interrupted.MoveNext());
            Object.DestroyImmediate(actor);
            Assert.IsFalse(interrupted.MoveNext());
        }
        finally
        {
            scr_System_CampaignManager.current = previous;
            if (actor != null) Object.DestroyImmediate(actor);
            Object.DestroyImmediate(root);
        }
        bool innerClosed = false, outerClosed = false;
        System.Collections.IEnumerator Inner()
        {
            try { yield return null; }
            finally { innerClosed = true; }
        }
        System.Collections.IEnumerator Outer()
        {
            try { yield return Inner(); }
            finally { outerClosed = true; }
        }
        var drive = typeof(scr_Menu_DuelCanvas).GetMethod("DrivePortraitCache", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = (System.Collections.IEnumerator)drive.Invoke(null, new object[] { Outer() });
        Assert.IsTrue(cache.MoveNext());
        Assert.IsNull(cache.Current);
        ((System.IDisposable)cache).Dispose();
        Assert.IsTrue(innerClosed && outerClosed);
    }

    private static readonly string[] PrefabPaths =
    {
        "Assets/Scenes/GameLoop/Duel/Canvas_DuelSetup.prefab",
        "Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab",
        "Assets/Scenes/GameLoop/Duel/Canvas_DeckBuilder.prefab",
        "Assets/Scenes/GameLoop/Duel/Board/ComboCalculator.prefab",
        "Assets/Scenes/GameLoop/Duel/Board/DuelGoals.prefab",
    };

    private static readonly HashSet<string> OptionalFields = new HashSet<string>
    {
        "relatedPanel",
        "allButton",
        "optionsContainer",
    };

    [Test]
    public void DuelPrefabsHaveCleanScriptsWiredFieldsAndUniqueOptionIds()
    {
        foreach (string path in PrefabPaths)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, "Missing prefab: " + path);
            if (prefab.TryGetComponent<scr_Menu_DuelBoard>(out var board))
            {
                Assert.AreNotSame(board.topPlate, board.bottomPlate);
                CheckDuelistIcon(board.topPlate);
                CheckDuelistIcon(board.bottomPlate);
            }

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

    static void CheckDuelistIcon(initScript_DuelPlate source)
    {
        var plate = Object.Instantiate(source);
        try
        {
            // Bind before the canvas opens, without starting a PlayMode portrait load.
            plate.gameObject.SetActive(false);
            Assert.IsNotNull(plate.iconRoot.GetComponent<RectMask2D>());
            Assert.AreSame(plate.iconRoot, plate.icon.transform.parent);
            Assert.IsTrue(new SerializedObject(plate.icon).FindProperty("preserveIconPlacement").boolValue);
            plate.iconRoot.gameObject.SetActive(true);
            plate.icon.gameObject.SetActive(true);
            plate.gameObject.SetActive(true);
            CheckLoadedIcon(plate, 1024, 1024); // Raye's native icon dimensions.
            CheckLoadedIcon(plate, 640, 960, true, -9.2f, -312.7f, 0.6f); // Sensei
            CheckLoadedIcon(plate, 320, 160);
            CheckLoadedIcon(plate, 512, 512, true, scale: 0.25f);
            CheckLoadedIcon(plate, 256, 320, true, y: -12);
            CheckLoadedIcon(plate, 256, 320, true, x: 8);
            CheckLoadedIcon(plate, 1024, 1024);
            // Ordinary card thumbnails always fit, even with a manually framed source.
            var settings = new SerializedObject(plate.icon);
            settings.FindProperty("preserveIconPlacement").boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
            CheckLoadedIcon(plate, 320, 160, x: 8, y: -12, scale: 0.6f);
            settings.FindProperty("preserveIconPlacement").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
            plate.gameObject.SetActive(false);
            var offset = plate.iconRoot.anchoredPosition;
            var zoom = plate.iconRoot.localScale;
            foreach (bool initial in new[] { false, true })
            {
                plate.iconRoot.gameObject.SetActive(initial);
                plate.icon.gameObject.SetActive(initial);
                var portrait = new PortraitManager();
                plate.ShowIcon(portrait);
                Assert.IsTrue(plate.iconRoot.gameObject.activeSelf && plate.icon.gameObject.activeSelf);
                plate.ShowIcon(null);
                Assert.IsFalse(plate.iconRoot.gameObject.activeSelf);
                plate.ShowIcon(portrait);
                Assert.IsTrue(plate.iconRoot.gameObject.activeSelf && plate.icon.gameObject.activeSelf);
                Assert.AreEqual(offset, plate.iconRoot.anchoredPosition);
                Assert.AreEqual(zoom, plate.iconRoot.localScale);
            }
        }
        finally { Object.DestroyImmediate(plate.gameObject); }
    }

    static void CheckLoadedIcon(initScript_DuelPlate plate, int width, int height,
        bool manual = false, float x = 0, float y = 0, float scale = 1)
    {
        var box = plate.icon;
        var image = box.picture;
        var fitter = image.GetComponent<AspectRatioFitter>();
        var texture = new Texture2D(width, height);
        var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * 0.5f);
        try
        {
            // Step the real post-load coroutine around a simulated portrait handler.
            box.currentHandler = new PortraitManager.CharaPortrait_Image
            {
                icon_offset_x = x, icon_offset_y = y, icon_offset_size = scale
            };
            var draw = typeof(scr_CharIconBox).GetMethod("DrawCardIcon", BindingFlags.NonPublic | BindingFlags.Instance);
            var routine = (System.Collections.IEnumerator)draw.Invoke(box, new object[] { null });
            fitter.enabled = false;
            image.enabled = false;
            Assert.IsTrue(routine.MoveNext());
            image.sprite = sprite;
            image.SetNativeSize();
            image.rectTransform.anchoredPosition = new Vector2(x, y);
            image.rectTransform.localScale = Vector3.one * scale;
            Assert.IsFalse(routine.MoveNext());
            if (manual)
            {
                Assert.IsTrue(image.enabled);
                Assert.IsFalse(fitter.enabled);
                Assert.AreEqual(Vector2.one * 0.5f, image.rectTransform.anchorMin);
                Assert.AreEqual(Vector2.one * 0.5f, image.rectTransform.anchorMax);
                Assert.AreEqual(new Vector2(x, y), image.rectTransform.anchoredPosition);
                Assert.AreEqual(Vector3.one * scale, image.rectTransform.localScale);
                Assert.AreEqual(new Vector2(width, height), image.rectTransform.rect.size);
                return;
            }
            Assert.IsTrue(image.enabled && fitter.isActiveAndEnabled);
            Assert.AreEqual(Vector2.zero, image.rectTransform.anchoredPosition);
            Assert.AreEqual(Vector3.one, image.rectTransform.localScale);
            Assert.AreEqual(AspectRatioFitter.AspectMode.EnvelopeParent, fitter.aspectMode);
            Assert.AreEqual((float)width / height, fitter.aspectRatio);
            var frame = plate.iconRoot.rect;
            Assert.AreEqual(frame.height, image.rectTransform.rect.height, 0.01f);
            Assert.AreEqual(frame.height * width / height, image.rectTransform.rect.width, 0.01f);
        }
        finally
        {
            image.sprite = null;
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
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

    static prefab_DuelCardView CardTemplate(bool large = false)
    {
        string file = large ? "DuelCardView_Large.prefab" : "DuelCardView.prefab";
        string path = "Assets/Scenes/GameLoop/Duel/Card/" + file;
        var template = AssetDatabase.LoadAssetAtPath<prefab_DuelCardView>(path);
        Assert.IsNotNull(template, "Missing " + path);
        return template;
    }

    [TestCase(false), TestCase(true)]
    public void HyperdimensionFramesRespectRitualSubtypeAndLiveTypeChanges(bool large)
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var bind = typeof(DuelCardView).GetMethod("Bind", hidden);
        var apply = typeof(DuelCardView).GetMethod("ApplyLiveState", hidden);
        var canvas = new GameObject("TestCardFrames", typeof(RectTransform), typeof(Canvas));
        try
        {
            var root = Object.Instantiate(CardTemplate(large), canvas.transform, false);
            root.Palette.gameObject.SetActive(false);
            root.gameObject.SetActive(true);
            var view = root.View;
            view.gameObject.SetActive(true);
            view.SetMode(large ? DuelCardView.DisplayMode.Large : DuelCardView.DisplayMode.Small);
            var plate = (Image)typeof(DuelCardView).GetField("plate", hidden).GetValue(view);
            Color Sample(string key) => root.Palette.Find(key).GetComponent<Image>().color;
            Color red = Sample("Hyperdimension"), blue = Sample("Ritual");
            Assert.Greater(red.r, red.g * 2);
            Assert.Greater(red.r, red.b * 2);
            Assert.Greater(blue.b, blue.r);
            Assert.Greater(blue.b, blue.g);

            string dir = Path.Combine(Application.dataPath, "..", "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
            var checkedIds = new List<int>();
            foreach (string file in new[] { "EraRogue.json", "EraSlavelswarm.json" })
            foreach (var c in OcgEraCards.ReadCatalogJson(Path.Combine(dir, file)))
            {
                if (c.type != "Hyperdimension Monster") continue;
                checkedIds.Add(c.id);
                bool ritual = c.id == 59567 || c.id == 59568;
                var printed = new CardsDB.CardInfo { id = c.id, type = c.type, typeline = c.typeline, level = c.level };
                bind.Invoke(view, new object[] { printed, null, null, null, false, false });
                Assert.AreEqual(ritual ? blue : red, plate.color, $"Printed frame for {c.id}");
                var info = new OcgCardInfo { Code = (uint)c.id, Type = OcgEraCards.ToRow(c).type };
                apply.Invoke(view, new object[] { info, null, null });
                Assert.AreEqual(ritual ? blue : red, plate.color, $"Live frame for {c.id}");
                info.Type ^= OcgEraCards.TypeRitual;
                apply.Invoke(view, new object[] { info, null, null });
                Assert.AreEqual(ritual ? red : blue, plate.color, $"Changed Ritual flag for {c.id}");
                info.Type = OcgEraCards.TypeSpell | OcgEraCards.TypeContinuous;
                apply.Invoke(view, new object[] { info, null, null });
                Assert.AreEqual(Sample("Spell"), plate.color, $"Spell conversion for {c.id}");
            }
            CollectionAssert.AreEquivalent(new[] { 59866, 59867, 59868, 59869, 59567, 59568 }, checkedIds);
        }
        finally { Object.DestroyImmediate(canvas); }
    }

    [Test]
    public void DuelCardViewShowsPendulumScalesOnlyInLargeModeForPendulumCards()
    {
        if (OcgLibrary.CardCount == 0)
            OcgLibrary.InitializeDefault(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data")));

        var template = CardTemplate();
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
        var small = CardTemplate();
        var large = CardTemplate(true);

        var smallAperture = (RectTransform)small.View.transform.Find("Face/Aperture");
        var smallHeader = (RectTransform)small.View.transform.Find("Face/SmallHeader");
        Assert.AreEqual(-smallHeader.sizeDelta.y, smallAperture.offsetMax.y, 0.01f,
            "Small aperture top edge should sit flush below SmallHeader");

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
        var calc = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Board/ComboCalculator.prefab")
            .GetComponent<initScript_DuelCalculator>();
        Assert.IsNotNull(calc.comboResultPrefab, "ComboCalculator.comboResultPrefab");
        Assert.IsNotNull(calc.comboOperationPrefab, "ComboCalculator.comboOperationPrefab");
        Assert.IsNotNull(calc.comboRankShader, "ComboCalculator.comboRankShader");

        var lib = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/prefab_deckSelect.prefab")
            .GetComponent<initScript_DeckBuilderLibrary>();
        Assert.IsNotNull(lib.deckEntryPrefab, "prefab_deckSelect.deckEntryPrefab");

        var goals = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Board/DuelGoals.prefab")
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
            Assert.IsTrue(board.timingColumn.IsChildOf(board.centerColumn));
            Assert.AreSame(board.centerColumn.parent, cmdMenu.menuBounds.parent);
            Assert.Less(board.centerColumn.GetSiblingIndex(), cmdMenu.menuBounds.GetSiblingIndex());
            Assert.Less(board.decision.transform.GetSiblingIndex(), cmdMenu.menuBounds.GetSiblingIndex());

            foreach (bool initial in new[] { true, false })
            {
                cmdMenu.menuBounds.gameObject.SetActive(initial);
                cmdMenu.dismissOverlay.gameObject.SetActive(initial);
                cmdMenu.commandPanel.gameObject.SetActive(initial);
                var visibleRows = new Transform[] { board.centerColumn, board.boardRows, board.opponentRow,
                    board.playerRow, board.headerRow, board.topPlate.transform, board.bottomPlate.transform,
                    board.oppHand, board.oppBack, board.oppFront, board.sharedZones, board.frontZones,
                    board.backZones, board.hand };
                foreach (var row in visibleRows) row.gameObject.SetActive(initial);
                board.matchActionsRow.gameObject.SetActive(initial);
                board.PrepareInitialVisibility();
                foreach (var row in visibleRows) Assert.IsTrue(row.gameObject.activeInHierarchy, row.name);
                Assert.IsFalse(board.matchActionsRow.gameObject.activeSelf);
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

            // 6. Right click inside the decision panel's ScrollRect must reach HandleRightClick.
            baseType.GetField("liveBoard", flags).SetValue(board, true);
            board.decision.SetState(true, true, true, true);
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
    public void DuelCardInfoFoldsOnExitAndReopensOnlyForHighlightedCardOrPanel()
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
            Assert.IsTrue(info.originalToggle.transform.IsChildOf(info.displayArea));
            Assert.IsTrue(info.originalToggle.isButtonToggle);
            Assert.IsTrue(info.originalToggle.showBrackets);
            Assert.IsFalse(info.originalControl.gameObject.activeSelf);
            int redraws = 0;
            info.SetOriginalAvailable(true, () => redraws++);
            info.OnPointerEnter(null);
            info.ToggleOriginal();
            Assert.IsTrue(info.ShowingOriginal);
            info.OnPointerExit(null);
            Assert.IsFalse(info.ShowingOriginal, "Folding restores the current card");
            Assert.AreEqual(2, redraws);
            info.ToggleOriginal();
            info.SetOriginalAvailable(false, null);
            Assert.IsFalse(info.ShowingOriginal);
            Assert.IsFalse(info.originalToggle.gameObject.activeSelf);

            // Only the highlighted card controls the card-side hover.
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

            CheckBoardCardClickHover(board, info);
            CheckModalDetailsScroll(board);
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    private static void CheckModalDetailsScroll(scr_Menu_DuelBoard board)
    {
        var pane = board.cardInfo.detailsPane;
        var content = (RectTransform)board.cardInfo.cardDetails.transform;
        board.cardInfo.cardInfoRoot.gameObject.SetActive(true);
        pane.gameObject.SetActive(true);
        // Give the prefab a deterministic overflow without requiring live card text.
        foreach (var layout in pane.GetComponentsInParent<LayoutGroup>()) layout.enabled = false;
        foreach (var fitter in content.GetComponents<ContentSizeFitter>()) fitter.enabled = false;
        pane.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 200);
        pane.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 200);
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 800);
        content.anchoredPosition = Vector2.zero;
        var overlay = board.commandMenu.dismissOverlay;
        overlay.gameObject.SetActive(true);
        var type = typeof(scr_Menu_DuelCanvas).GetNestedType("DetailsScrollRelay", BindingFlags.NonPublic);
        var relay = overlay.gameObject.AddComponent(type);
        type.GetField("info", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(relay, board.cardInfo);
        var wheel = new PointerEventData(null) { scrollDelta = Vector2.down };
        var center = RectTransformUtility.WorldToScreenPoint(null, pane.TransformPoint(pane.rect.center));
        wheel.position = center + Vector2.right * 10000;
        ((IScrollHandler)relay).OnScroll(wheel);
        Assert.Zero(content.anchoredPosition.y);
        wheel.position = center;
        ((IPointerMoveHandler)relay).OnPointerMove(wheel);
        Assert.IsTrue(board.cardInfo.IsExpanded, "Left panel must expand through a modal overlay");
        ((IScrollHandler)relay).OnScroll(wheel);
        ((IPointerExitHandler)relay).OnPointerExit(wheel);
        Assert.IsFalse(board.cardInfo.IsExpanded);
        Assert.Greater(content.anchoredPosition.y, 0, "Wheel over details must scroll through an open menu");
    }

    private static void CheckBoardCardClickHover(scr_Menu_DuelBoard board, initScript_DuelCardInfo info)
    {
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        var canvas = typeof(scr_Menu_DuelCanvas);
        var type = canvas.GetNestedType("CardPointer", BindingFlags.NonPublic);
        var tile = new GameObject("Clickable card", typeof(RectTransform));
        tile.transform.SetParent(board.transform, false);
        var rect = (RectTransform)tile.transform;
        var pointer = tile.AddComponent(type);
        type.GetField("board", fields).SetValue(pointer, board);
        type.GetField("boardSlot", fields).SetValue(pointer, 3);
        int clicks = 0, inspected = -1;
        type.GetField("inspect").SetValue(pointer, (System.Action)(() =>
        {
            inspected = (int)type.GetField("boardSlot", fields).GetValue(pointer);
            canvas.GetField("previewSlot", fields).SetValue(board, inspected);
        }));
        type.GetField("click").SetValue(pointer, (System.Action)(() =>
        {
            Assert.AreEqual(type.GetField("boardSlot", fields).GetValue(pointer), inspected);
            clicks++;
        }));
        var evt = new PointerEventData(null) {
            button = PointerEventData.InputButton.Left,
            position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
        };
        ((IPointerEnterHandler)pointer).OnPointerEnter(evt);
        Assert.IsFalse(info.IsExpanded);
        ((IPointerClickHandler)pointer).OnPointerClick(evt);
        Assert.AreEqual(1, clicks);
        Assert.AreEqual(3, inspected);
        Assert.IsTrue(info.IsExpanded);
        Assert.Zero(info.foldSpacer.preferredHeight);
        ((IPointerExitHandler)pointer).OnPointerExit(evt);
        Assert.IsFalse(info.IsExpanded, "Leaving folds the panel without losing the selection");
        Assert.AreEqual(3, canvas.GetField("previewSlot", fields).GetValue(board));
        ((IPointerEnterHandler)pointer).OnPointerEnter(evt);
        Assert.IsTrue(info.IsExpanded, "Returning to the highlighted card unfolds it");
        ((IPointerExitHandler)pointer).OnPointerExit(evt);

        type.GetField("boardSlot", fields).SetValue(pointer, 4);
        ((IPointerEnterHandler)pointer).OnPointerEnter(evt);
        Assert.AreEqual(3, inspected, "Crossing another card must keep the clicked card");
        Assert.IsFalse(info.IsExpanded);
        info.OnPointerEnter(evt);
        Assert.IsTrue(info.IsExpanded);
        info.OnPointerExit(evt);
        Assert.IsFalse(info.IsExpanded);
        evt.dragging = true;
        ((IPointerClickHandler)pointer).OnPointerClick(evt);
        Assert.AreEqual(3, inspected);
        evt.dragging = false;
        evt.clickCount = 2;
        ((IPointerClickHandler)pointer).OnPointerClick(evt);
        Assert.AreEqual(4, inspected);
        Assert.AreEqual(2, clicks);
        Assert.IsTrue(info.IsExpanded);
        var window = canvas.GetField("boardWindow", fields);
        window.SetValue(board, System.Enum.Parse(window.FieldType, "Command"));
        ((IPointerExitHandler)pointer).OnPointerExit(evt);
        Assert.IsTrue(info.IsExpanded, "An overlay taking the raycast is not a mouse departure");
        var check = type.GetMethod("CheckOverlayHover", fields);
        check.Invoke(pointer, new object[] { evt.position + Vector2.right * 10000 });
        Assert.IsFalse(info.IsExpanded);
        check.Invoke(pointer, new object[] { evt.position });
        Assert.IsTrue(info.IsExpanded);
        tile.SetActive(false);
        // EditMode may not deliver MonoBehaviour.OnDisable. Exercise the controller's next tick too.
        check.Invoke(pointer, new object[] { evt.position });
        Assert.IsFalse(info.IsExpanded, "Recycling a tile clears hover under the menu");
        tile.SetActive(true);
        info.ExpandForTitle(rect);
        Assert.IsTrue(info.IsExpanded);
        tile.SetActive(false);
        typeof(initScript_DuelCardInfo).GetMethod("Update", fields).Invoke(info, null);
        Assert.IsFalse(info.IsExpanded, "Closing the clicked title releases its expansion");
        board.PrepareInitialVisibility();
        Assert.IsFalse(info.IsExpanded);
        Assert.IsFalse(info.cardInfoRoot.gameObject.activeSelf);

        var command = canvas.GetMethod("OcgPickCommand", BindingFlags.Static | BindingFlags.NonPublic);
        var prompt = new OcgPrompt { Kind = OcgPromptKind.SelectUnselect };
        prompt.Cards.Add(default);
        prompt.Selected.Add(default);
        string Label(int index) => (string)command.Invoke(null, new object[] { prompt, index });
        Assert.AreEqual("select_card", Label(0));
        Assert.AreEqual("unselect_card", Label(1));
        foreach (var kind in new[] { OcgPromptKind.SelectCard, OcgPromptKind.SelectSum, OcgPromptKind.SelectTribute })
        {
            prompt.Kind = kind;
            Assert.IsNull(Label(0), "Local picks already have an OK button");
        }
    }

    private static void VerifyResponseWindows(LocalizeDictionary language, string lang)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var type = typeof(scr_Menu_DuelCanvas);
        var timingKey = type.GetMethod("OcgTimingKey", flags);
        string Window(uint mask, uint hint = 0) =>
            (string)timingKey.Invoke(null, new object[] { mask, hint });
        Assert.AreEqual("battle_start", Window(8));
        Assert.AreEqual("attack", Window(0x1000));
        Assert.AreEqual("before_step", Window(0x1000000));
        Assert.AreEqual("chain_end", Window(0x9000));
        Assert.AreEqual("step_end", Window(0x4000000));
        Assert.AreEqual("battle_end", Window(0x10));
        Assert.AreEqual("draw", Window(0x210000));
        Assert.IsNull(Window(0));
        string[] damage = { "damage_start", "before_calc", "calc", "after_calc", "damage_end" };
        for (int i = 0; i < damage.Length; ++i)
        {
            Assert.AreEqual(damage[i], Window(0, (uint)(40 + i)));
            Assert.IsNotEmpty(language.Index.Entries[lang]["duel_Board_timing_" + damage[i]]);
        }
        var attackTiming = type.GetMethod("OcgAttackTiming", flags);
        string Attack(string key, OcgCardRef target) =>
            (string)attackTiming.Invoke(null, new object[] { key, "Alpha", target });
        StringAssert.Contains(lang == "zh-cn" ? "直接攻击" : "direct attack", Attack("attack", default));
        StringAssert.Contains(lang == "zh-cn" ? "进入伤害步骤前" : "Before the Damage Step",
            Attack("before_step", default));
        var setTarget = new OcgCardRef { Location = OcgLocation.MZone, Position = OcgPosition.FaceDownDefense, Code = 41350417 };
        string targeted = Attack("attack", setTarget);
        StringAssert.Contains("Alpha", targeted);
        setTarget.Code = 0;
        Assert.AreEqual(Attack("attack", setTarget), targeted);
        StringAssert.Contains(lang == "zh-cn" ? "卷回" : "replay", Attack("replay", setTarget));
    }

    private static void VerifyAttackHistoryContext(scr_Menu_DuelBoard board)
    {
        OcgLibrary.InitializeDefault(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data")));
        uint[] main = { 46986414, 46986414 };
        var empty = System.Array.Empty<uint>();
        using var host = new OcgDuelHost(73, new[] { main, main }, new[] { empty, empty }, 1, false, false, startHand: 1);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var record = typeof(OcgDuelHost).GetMethod("LogMessage", flags);
        void Record(params byte[] bytes) => record.Invoke(host, new object[] { bytes, 0, bytes[0] });
        var title = typeof(scr_Menu_DuelCanvas).GetMethod("OcgResponseTitle", flags);
        string Context(uint timing)
        {
            host.Prompt.OpponentHintTiming = timing;
            object[] args = { host, 3, null, null, -1, null };
            title.Invoke(board, args);
            return (string)args[2];
        }
        StringAssert.Contains("战斗阶段开始", Context(8));
        typeof(OcgDuelHost).GetMethod("RememberField", flags).Invoke(host, new object[] {
            new OcgCardRef { Controller = 1, Location = OcgLocation.MZone, Position = OcgPosition.FaceUpAttack }, 46986414u });
        byte[] direct = { OcgMsg.Attack, 0, OcgLocation.MZone, 0, OcgPosition.FaceUpAttack, 0, 0, 0, 0 };
        Record(direct);
        StringAssert.Contains("宣言直接攻击", Context(0x1000));
        StringAssert.Contains("进入伤害步骤前", Context(0x1000000));
        Record(direct);
        StringAssert.Contains("卷回", Context(0x1000));
        Record(OcgMsg.DamageStepStart);
        Record(OcgMsg.Hint, 1, 0, 40, 0, 0, 0);
        StringAssert.Contains("伤害步骤开始", Context(0));
        Record(OcgMsg.Hint, 1, 0, 44, 0, 0, 0);
        StringAssert.Contains("伤害步骤结束", Context(0));
        Record(OcgMsg.DamageStepEnd);
        Assert.AreEqual(0u, host.DamageStepHint);
        Assert.AreEqual(-1, host.AttackLogIndex);
    }

    [Test]
    public void OcgHistoryPresentation()
    {
        DuelHistoryColumnFoldsToDeckHeightAndExpandsOnHover();
        var copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPaths[1]));
        var old = LocalizeDictionary.Instance;
        var instance = typeof(LocalizeDictionary).GetProperty("Instance");
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var previousCache = cache.GetValue(null);
        try
        {
            var language = copy.AddComponent<LocalizeDictionary>();
            foreach (string file in new[] { "Duel", "DuelBoard", "Phone" })
            {
                string path = Path.Combine(Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_" + file + ".json");
                var source = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(path)).Dictionary;
                foreach (string lang in new[] { "zh-cn", "en-us" })
                    foreach (var pair in source.Entries[lang]) language.Index.Entries[lang][pair.Key] = pair.Value;
            }
            instance.SetValue(null, language);
            cache.SetValue(null, new Dictionary<string, string>());
            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            var col = board.historyColumn;
            Assert.IsNotNull(col.eventPrefab);
            Assert.AreEqual("Assets/Scenes/GameLoop/Duel/DuelHistoryMovement.prefab", AssetDatabase.GetAssetPath(col.movementPrefab));
            Assert.IsEmpty(col.eventPrefab.GetComponentsInChildren<DuelHistoryIcon>(true));
            Assert.IsNotNull(col.transitionPrefab);
            var type = typeof(scr_Menu_DuelCanvas);
            var render = type.GetMethod("RenderHistoryEvents", BindingFlags.Instance | BindingFlags.NonPublic);
            var page = type.GetMethod("HistoryStart", BindingFlags.Static | BindingFlags.NonPublic);
            var format = type.GetMethod("OcgHistoryText", BindingFlags.Static | BindingFlags.NonPublic);
            var tooltip = type.GetMethod("OcgHistoryTip", BindingFlags.Static | BindingFlags.NonPublic);
            var hand = new OcgCardRef { Controller = 1, Location = OcgLocation.Hand };
            var grave = new OcgCardRef { Controller = 1, Location = OcgLocation.Grave };
            var log = new List<OcgLogEntry> { new() { Kind = OcgMsg.NewPhase, Value = 4 } };
            for (int n = 1; n <= 3; n++)
            {
                log.Add(new OcgLogEntry { Kind = OcgMsg.Chaining, Group = 2, Link = n, Seat = 1, From = hand, Code = 23434538 });
                log.Add(new OcgLogEntry { Kind = OcgMsg.Move, Group = 2, Link = n, Seat = 1,
                    From = hand, To = grave, Code = 23434538, Reason = 0x80 });
            }
            log.Add(new OcgLogEntry { Kind = OcgMsg.ChainEnd, Group = 2, Seat = -1 });
            for (int i = 0; i < 28; i++) log.Add(new OcgLogEntry { Kind = OcgMsg.Recover, Value = 100 });
            Assert.AreEqual(1, page.Invoke(null, new object[] { log, log.Count }));
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            foreach (bool active in new[] { false, true, false })
            {
                language.Index.cachedLang = active ? "en-us" : "zh-cn";
                LocalizeDictionary.ClearCache();
                VerifyResponseWindows(language, language.Index.cachedLang);
                if (!active) VerifyAttackHistoryContext(board);
                var selected = new OcgLogEntry { Kind = OcgMsg.Hint, Seat = 1, To = new OcgCardRef {
                    Controller = 0, Location = OcgLocation.MZone, Sequence = 2 } };
                string zoneLabel = (string)format.Invoke(null, new object[] { selected });
                StringAssert.Contains("P1", zoneLabel);
                StringAssert.DoesNotContain("P2", zoneLabel);
                StringAssert.Contains(active ? "Selected zone" : "已选区域", zoneLabel);
                var draw = new OcgLogEntry { Kind = OcgMsg.Draw, Value = 2, Seat = 0 };
                string countOnly = (string)format.Invoke(null, new object[] { draw });
                StringAssert.Contains(active ? "Draws 2" : "抽2张卡", countOnly);
                Assert.IsNull(tooltip.Invoke(null, new object[] { draw }));
                draw.Cards = new uint[] { 23434538, 5318639 };
                Assert.AreEqual(countOnly, format.Invoke(null, new object[] { draw }));
                string names = (string)tooltip.Invoke(null, new object[] { draw });
                Assert.AreEqual(2, names.Split('\n').Length);
                draw.Cards[1] = 0;
                Assert.AreEqual(names.Split('\n')[0], tooltip.Invoke(null, new object[] { draw }));
                int stage = 0;
                foreach (int phase in new[] { 1, 2, 4, 8, 256, 512 })
                {
                    string expected = language.Index.Entries[language.Index.cachedLang]["duel_Board_ev_phase_" + stage++];
                    Assert.AreEqual(expected, format.Invoke(null, new object[] {
                        new OcgLogEntry { Kind = OcgMsg.NewPhase, Value = phase, Seat = -1 } }));
                }
                col.historyContent.gameObject.SetActive(active);
                foreach (var row in col.historyContent.GetComponentsInChildren<DuelHistoryRow>(true))
                    row.gameObject.SetActive(active);
                render.Invoke(board, new object[] { col, log, 0, 8 });
                var rows = (List<DuelHistoryRow>)type.GetField("eventRows", fields).GetValue(board);
                var moves = (List<DuelHistoryMovement>)type.GetField("movementRows", fields).GetValue(board);
                var headings = (List<scr_HoverableText>)type.GetField("transitions", fields).GetValue(board);
                StringAssert.Contains(active ? "Main Phase 1" : "主要阶段1", headings[0].replaceText);
                StringAssert.Contains(active ? "Activate" : "发动效果", rows[0].message.replaceText);
                StringAssert.DoesNotContain(active ? "hand" : "手牌", rows[0].message.replaceText);
                Assert.IsFalse(moves[0].heading.gameObject.activeSelf);
                Assert.AreEqual(active ? "hand" : "手牌", moves[0].sourceLabel.replaceText);
                Assert.AreEqual(active ? "GY" : "墓地", moves[0].destinationLabel.replaceText);
                Assert.AreEqual("→", moves[0].arrow.replaceText);
                StringAssert.Contains(active ? "Cost" : "代价", moves[0].position.replaceText);
                Assert.IsTrue(moves[0].destination.gameObject.activeSelf);
                Assert.IsTrue(moves[0].source.gameObject.activeSelf);
                Assert.AreSame(moves[0].sourceGroup, moves[0].source.transform.parent);
                Assert.AreSame(moves[0].destinationGroup, moves[0].destinationLabel.transform.parent);
                foreach (var icon in new[] { moves[0].source, moves[0].destination })
                {
                    var slot = icon.GetComponent<LayoutElement>();
                    Assert.Greater(slot.minWidth, 0);
                    Assert.AreEqual(slot.minWidth, slot.preferredWidth);
                    Assert.AreEqual(0, slot.flexibleWidth);
                }
                Assert.Greater(rows[0].indentedActions.GetComponent<VerticalLayoutGroup>().padding.left, 0);
                Assert.AreSame(rows[0].indentedActions, moves[0].transform.parent);
                foreach (int i in new[] { 1, 2 })
                {
                    Assert.AreSame(rows[0].indentedActions, rows[i].transform.parent);
                    Assert.AreSame(rows[i].flatActions, moves[i].transform.parent);
                    Assert.AreEqual(0, rows[i].flatActions.GetComponent<VerticalLayoutGroup>().padding.left);
                }
                Assert.AreSame(rows[0].indentedActions, rows[3].transform.parent);
                var monster = new OcgCardRef { Location = OcgLocation.MZone, Controller = 1, Position = OcgPosition.FaceUpAttack };
                var summon = new List<OcgLogEntry>
                {
                    new() { Kind = OcgMsg.Move, From = hand, To = monster, Code = 23434538, Seat = 1 },
                    new() { Kind = OcgMsg.Summoning, From = hand, To = monster, Code = 23434538, Seat = 1 }
                };
                render.Invoke(board, new object[] { col, summon, 0, 2 });
                StringAssert.Contains("P2", rows[0].message.replaceText);
                StringAssert.DoesNotContain(active ? "Monster Zone" : "怪兽区", rows[0].message.replaceText);
                Assert.IsFalse(moves[0].heading.gameObject.activeSelf);
                Assert.AreEqual(active ? "MZ1" : "怪兽区1", moves[0].destinationLabel.replaceText);
                Assert.AreEqual(active ? "Attack Position" : "攻击表示", moves[0].position.replaceText);
                render.Invoke(board, new object[] { col, summon, 0, 1 });
                Assert.IsTrue(moves[0].heading.gameObject.activeSelf);
                StringAssert.Contains("P2", moves[0].heading.replaceText);
                Assert.AreSame(col.historyContent, moves[0].transform.parent);
                if (active)
                {
                    var zone = new OcgCardRef { Location = OcgLocation.SZone, Sequence = 2, Controller = 1,
                        Position = OcgPosition.FaceUpAttack };
                    var spell = new List<OcgLogEntry>
                    {
                        log[1],
                        new() { Kind = OcgMsg.Move, Group = 2, Link = 1, From = hand, To = zone, Code = 5318639, Seat = 1 },
                        new() { Kind = OcgMsg.Chaining, Group = 2, Link = 2, From = zone, Code = 5318639, Seat = 1 }
                    };
                    render.Invoke(board, new object[] { col, spell, 0, spell.Count });
                    StringAssert.Contains("Activate", rows[1].message.replaceText);
                    StringAssert.Contains("Chain 2", rows[1].message.replaceText);
                    Assert.AreEqual("hand", moves[0].sourceLabel.replaceText);
                    Assert.IsFalse(moves[0].heading.gameObject.activeSelf);
                    Assert.AreSame(rows[1].flatActions, moves[0].transform.parent);
                    CheckHistoryBoard(moves[0].destination);
                }
                render.Invoke(board, new object[] { col, log, 8, 9 });
                Assert.IsFalse(moves[0].gameObject.activeSelf);
                Assert.IsFalse(rows[0].indentedActions.gameObject.activeSelf);
                Assert.IsFalse(rows[1].gameObject.activeSelf);
                Assert.IsFalse(headings[0].gameObject.activeSelf);
            }
        }
        finally
        {
            instance.SetValue(null, old);
            cache.SetValue(null, previousCache);
            Object.DestroyImmediate(copy);
        }
    }

    [Test]
    public void DuelPrompts()
    {
        DuelPickerChecks.Run();
        DuelGlowChecks.Run();
        var previousControl = scr_System_CentralControl.current;
        var copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPaths[1]));
        var tile = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scenes/GameLoop/Duel/Board/DuelBoardTile.prefab"));
        var old = LocalizeDictionary.Instance;
        var instance = typeof(LocalizeDictionary).GetProperty("Instance");
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", flags);
        var previousCache = cache.GetValue(null);
        try
        {
            var language = copy.AddComponent<LocalizeDictionary>();
            var path = Path.Combine(Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_DuelBoard.json");
            var source = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(path)).Dictionary;
            instance.SetValue(null, language);
            cache.SetValue(null, new Dictionary<string, string>());
            var type = typeof(scr_Menu_DuelCanvas);
            var choice = type.GetMethod("OcgChoiceText", flags);
            var boardUi = copy.GetComponent<scr_Menu_DuelBoard>();
            Assert.AreSame(boardUi.centerColumn, boardUi.boardRows.parent);
            Assert.AreSame(boardUi.centerColumn, boardUi.phaseRow.parent);
            Assert.AreSame(boardUi.boardRows, boardUi.opponentRow.parent);
            Assert.AreSame(boardUi.boardRows, boardUi.playerRow.parent);
            Assert.AreSame(boardUi.opponentRow, boardUi.headerRow.parent);
            Assert.AreSame(boardUi.playerRow, boardUi.timingColumn.parent);
            foreach (var control in new[] { boardUi.headerBack, boardUi.resolve, boardUi.chain })
                Assert.AreSame(boardUi.headerRow, control.transform.parent);
            foreach (var control in new[] { boardUi.debugToggle, boardUi.matchBack, boardUi.leave })
                Assert.AreSame(boardUi.matchActionsRow, control.transform.parent);
            scr_System_CentralControl.current = copy.AddComponent<scr_System_CentralControl>();
            typeof(scr_Menu_DuelBoard).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(boardUi, null);
            Assert.AreEqual(boardUi.phaseRow, boardUi.turnStatus.transform.parent);
            Assert.AreEqual(boardUi.phaseRow, boardUi.openPhase.transform.parent);
            Assert.AreEqual(boardUi.timingColumn, boardUi.playbackSpeed.transform.parent);
            Assert.AreEqual(boardUi.timingColumn, boardUi.pauseBot.transform.parent);
            Assert.AreSame(boardUi.timingColumn, boardUi.responseTiming.transform.parent);
            var phone = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(
                Path.Combine(Path.GetDirectoryName(path), "dictionary_Phone.json"))).Dictionary;
            var bind = type.GetMethod("BindTurnStatus", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var lang in new[] { "zh-cn", "en-us" })
            {
                foreach (var pair in phone.Entries[lang]) language.Index.Entries[lang][pair.Key] = pair.Value;
                foreach (var pair in source.Entries[lang]) language.Index.Entries[lang][pair.Key] = pair.Value;
                language.Index.cachedLang = lang;
                LocalizeDictionary.ClearCache();
                foreach (bool enabled in new[] { false, true, false })
                {
                    boardUi.phaseRow.gameObject.SetActive(!enabled);
                    int clicks = 0;
                    System.Action click = enabled ? () => clicks++ : null;
                    bind.Invoke(boardUi, new object[] { 2, 1, 2, "Chain 2", click, null });
                    Assert.IsTrue(boardUi.phaseRow.gameObject.activeSelf);
                    var button = boardUi.openPhase;
                    Assert.AreEqual(enabled, button.Text.raycastTarget);
                    Assert.AreEqual(enabled, button.Validator.IsButtonValid());
                    boardUi.Notify(button.optionID);
                    Assert.AreEqual(enabled ? 1 : 0, clicks);
                    Assert.AreEqual(enabled, button.Text.text.Contains("["));
                    Assert.AreEqual(enabled, button.Text.text.Contains("]"));
                    StringAssert.Contains(phone.Entries[lang]["phone_duel_p2"], button.Text.text);
                    StringAssert.Contains(lang == "zh-cn" ? "主要阶段1" : "Main Phase 1", button.Text.text);
                }
                string Ask(uint n) => (string)choice.Invoke(null, new object[] { (41350417u << 4) | n });
                StringAssert.Contains(lang == "zh-cn" ? "特殊召唤" : "Special Summon", Ask(1));
                StringAssert.Contains(lang == "zh-cn" ? "加入手牌" : "to your hand", Ask(2));
                StringAssert.Contains(lang == "zh-cn" ? "破坏" : "destruction",
                    (string)choice.Invoke(null, new object[] { 96u }));
            }
            var log = new List<OcgLogEntry> {
                new() { Kind = OcgMsg.Chaining, Link = 2, Seat = 0 },
                new() { Kind = OcgMsg.ChainSolving, Link = 1, Seat = 1, Code = 41350417 },
                new() { Kind = OcgMsg.SpSummoning, Seat = 1 }
            };
            OcgLogEntry Pending() => (OcgLogEntry)type.GetMethod("OcgPendingEffect", flags).Invoke(null, new object[] { log });
            Assert.AreEqual(41350417u, Pending().Code);
            Assert.AreEqual(1, Pending().Seat);
            log.Add(new OcgLogEntry { Kind = OcgMsg.ChainSolved });
            Assert.Zero(Pending().Code);
            log.Add(new OcgLogEntry { Kind = OcgMsg.Move, Code = 0 });
            var hidden = new OcgEventInfo { Kind = OcgMsg.Move, Seat = 1, Code = 41350417, To = OcgLocation.Hand };
            Assert.IsNull(type.GetMethod("OcgEventLine", flags).Invoke(null, new object[] { hidden, log }));
            var timing = type.GetMethod("OcgSummonTiming", flags);
            Assert.AreEqual(true, timing.Invoke(null, new object[] { 0x80u, OcgMsg.SpSummoning }));
            Assert.AreEqual(false, timing.Invoke(null, new object[] { 0u, OcgMsg.SpSummoning }));

            var panel = copy.GetComponent<scr_Menu_DuelBoard>().decision;
            Assert.AreSame(panel.questionContent, panel.context.transform.parent);
            Assert.AreSame(panel.questionContent, panel.title.transform.parent);
            Assert.IsNull(panel.questionContent.GetComponentInChildren<scr_SelectableText>(true));
            var highlight = tile.GetComponent<DuelSourceHighlight>();
            var frame = (RectTransform)new SerializedObject(highlight).FindProperty("frame").objectReferenceValue;
            foreach (var image in frame.GetComponentsInChildren<Image>(true)) Assert.IsFalse(image.raycastTarget);
            panel.SetState(true, true, false, true);
            int inspections = 0;
            panel.titleHover.Bind(inside =>
            {
                panel.SetSourcePreview(inside);
                highlight.SetHighlighted(inside);
            }, () => inspections++);
            panel.titleHover.OnPointerEnter(null);
            Assert.Zero(inspections);
            var titleClick = new PointerEventData(null) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.ExecuteHierarchy(panel.title.gameObject, titleClick, ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(1, inspections);
            Assert.IsTrue(frame.gameObject.activeSelf);
            Assert.IsTrue(panel.blocker.blocksRaycasts);
            Assert.Zero(panel.blocker.alpha);
            panel.HideControls();
            panel.titleHover.OnPointerClick(titleClick);
            Assert.AreEqual(1, inspections);
            Assert.AreEqual(1f, panel.blocker.alpha);
            Assert.IsFalse(frame.gameObject.activeSelf);
            panel.titleHover.Bind(highlight.SetHighlighted);
            Assert.IsTrue(frame.gameObject.activeSelf);
            panel.titleHover.OnPointerExit(null);
            Assert.IsFalse(frame.gameObject.activeSelf);
            VerifyCurtainPrompt(copy.GetComponent<scr_Menu_DuelBoard>());
            VerifyOptionPrompts(boardUi);
            VerifyChoiceRows(copy.GetComponent<scr_Menu_DuelBoard>());
        }
        finally
        {
            scr_System_CentralControl.current = previousControl;
            instance.SetValue(null, old);
            cache.SetValue(null, previousCache);
            Object.DestroyImmediate(tile);
            Object.DestroyImmediate(copy);
        }
    }

    private static void VerifyChoiceRows(scr_Menu_DuelBoard board)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var begin = typeof(scr_Menu_DuelCanvas).GetMethod("BeginSection", flags);
        var end = typeof(scr_Menu_DuelCanvas).GetMethod("EndSections", flags);
        DuelChoiceSection Show(Transform host, int rows)
        {
            var cards = (Transform)begin.Invoke(board, new object[] { host, "Cards", null });
            var section = cards.GetComponentInParent<DuelChoiceSection>(true);
            Assert.IsTrue(section.gameObject.activeSelf);
            Assert.AreSame(cards.GetComponent<GridLayoutGroup>(), section.cardsLayoutGroup);
            Assert.AreEqual(GridLayoutGroup.Constraint.FixedRowCount, section.cardsLayoutGroup.constraint);
            Assert.AreEqual(rows, section.cardsLayoutGroup.constraintCount);
            end.Invoke(board, null);
            return section;
        }

        var decision = Show(board.decision.choicesContent, 1);
        var picker = Show(board.picker.choicesContent, 3);
        Assert.IsFalse(decision.gameObject.activeSelf);
        Assert.AreSame(decision, Show(board.decision.choicesContent, 1));
        Assert.IsFalse(picker.gameObject.activeSelf);
        Assert.AreSame(picker, Show(board.picker.choicesContent, 3));

        var type = typeof(scr_Menu_DuelCanvas);
        type.GetField("cardPage", flags).SetValue(board, board.gameObject);
        var inspect = type.GetMethod("ShowDeckInspection", flags);
        var waiting = type.GetField("inspectingDeck", flags);
        var entries = new List<OcgLogEntry>();
        for (int i = 0; i < 6; i++)
            entries.Add(new OcgLogEntry { Kind = OcgMsg.ConfirmCards, Seat = 1, Code = 46986414,
                From = new OcgCardRef { Controller = 1, Location = OcgLocation.Deck } });
        foreach (int count in new[] { 6, 2, 6 })
        {
            board.picker.gameObject.SetActive(count == 2);
            inspect.Invoke(board, new object[] { entries, 0, count });
            Assert.IsTrue(board.picker.gameObject.activeSelf && board.picker.window.gameObject.activeSelf);
            Assert.IsTrue((bool)waiting.GetValue(board));
            int visible = 0;
            foreach (Transform tile in picker.cards)
            {
                if (!tile.gameObject.activeSelf) continue;
                visible++;
                Assert.IsFalse(tile.Find("Badge").gameObject.activeSelf);
                Assert.IsFalse(tile.Find("Dim").gameObject.activeSelf);
            }
            Assert.AreEqual(count, visible);
            if (count == 2) type.GetMethod("CancelBoardInput", flags).Invoke(board, null);
            else board.Notify(board.picker.pickCloseButton.optionID);
            Assert.IsFalse((bool)waiting.GetValue(board));
            board.picker.ShowFolder(false);
        }
    }

    public static void VerifyVictoryPanel(OcgDuelHost host)
    {
        var copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPaths[1]));
        var old = LocalizeDictionary.Instance;
        var control = scr_System_CentralControl.current;
        var instance = typeof(LocalizeDictionary).GetProperty("Instance");
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var previousCache = cache.GetValue(null);
        try
        {
            copy.SetActive(true);
            var language = copy.AddComponent<LocalizeDictionary>();
            instance.SetValue(null, language);
            cache.SetValue(null, new Dictionary<string, string>());
            scr_System_CentralControl.current = copy.AddComponent<scr_System_CentralControl>();
            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(scr_Menu_DuelBoard).GetMethod("Awake", flags).Invoke(board, null);
            foreach (string file in new[] { "dictionary_Phone.json", "dictionary_DuelBoard.json" })
            {
                string path = Path.Combine(Application.dataPath, "..", "Data", "Dictionary_UI", file);
                var source = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(path)).Dictionary;
                foreach (string lang in new[] { "zh-cn", "en-us" })
                    foreach (var pair in source.Entries[lang]) language.Index.Entries[lang][pair.Key] = pair.Value;
            }
            foreach (string lang in new[] { "zh-cn", "en-us" })
            {
                language.Index.cachedLang = lang;
                LocalizeDictionary.ClearCache();
                VerifyVictoryChoices(board, lang);
                host.ContinueAfterVictory();
                typeof(scr_Menu_DuelCanvas).GetMethod("BindMatchActions", flags).Invoke(board, new object[] { host });
                StringAssert.Contains(lang == "zh-cn" ? "结束对决" : "End duel", board.leave.Text.text);
                StringAssert.Contains(lang == "zh-cn" ? "暂时离开" : "Step away", board.matchBack.Text.text);
            }
        }
        finally
        {
            scr_System_CentralControl.current = control;
            instance.SetValue(null, old);
            cache.SetValue(null, previousCache);
            Object.DestroyImmediate(copy);
        }
    }

    private static void VerifyVictoryChoices(scr_Menu_DuelBoard board, string lang)
    {
        var bind = typeof(scr_Menu_DuelCanvas).GetMethod("BindVictory", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.AreEqual(Vector2.zero, board.victoryOverlay.anchorMin);
        Assert.AreEqual(Vector2.one, board.victoryOverlay.anchorMax);
        Assert.IsTrue(board.victoryOverlay.GetComponent<Image>().raycastTarget);
        Assert.AreEqual(Vector2.zero, board.victoryPanel.anchoredPosition);
        Assert.Greater(board.victoryOverlay.GetSiblingIndex(), board.commandMenu.menuBounds.GetSiblingIndex());
        foreach (bool initial in new[] { true, false })
        {
            board.victoryOverlay.gameObject.SetActive(initial);
            board.PrepareInitialVisibility();
            Assert.IsFalse(board.victoryOverlay.gameObject.activeSelf);
            board.victoryPanel.gameObject.SetActive(initial);
            board.victoryTitle.gameObject.SetActive(initial);
            board.victoryLeave.gameObject.SetActive(initial);
            board.victoryContinue.gameObject.SetActive(initial);
            int choice = 0;
            System.Action leave = () => choice = 1, resume = () => choice = 2;
            bind.Invoke(board, new object[] { initial ? 0 : 1, leave, resume });
            Assert.IsTrue(board.victoryTitle.gameObject.activeInHierarchy);
            StringAssert.Contains(initial ? "P1" : "P2", board.victoryTitle.replaceText);
            StringAssert.Contains(lang == "zh-cn" ? "离开对决" : "Leave duel", board.victoryLeave.Text.text);
            StringAssert.Contains(lang == "zh-cn" ? "继续游戏" : "Keep playing", board.victoryContinue.Text.text);
            StringAssert.Contains("<color=#FF0000>", board.victoryContinue.Text.text);
            foreach (var button in new[] { board.victoryLeave, board.victoryContinue })
            {
                Assert.IsTrue(button.gameObject.activeInHierarchy && button.Validator.IsButtonValid());
                Assert.AreSame(board.victoryPanel, button.transform.parent);
                board.Notify(button.optionID);
                Assert.AreEqual(button == board.victoryLeave ? 1 : 2, choice);
            }
        }
        board.PrepareInitialVisibility();
    }

    private static void VerifyRecoveryTriggers(OcgDuelHost host, scr_Menu_DuelBoard board, uint code)
    {
        const string script = "test_repeated_recovery.lua";
        OcgLibrary.SetVirtualScript(script, $@"
Debug.ReloadFieldBegin(0,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard({code},0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
local source=Debug.AddCard(89631139,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
for i=0,1 do Debug.AddCard(89631139,1,1,LOCATION_MZONE,i,POS_FACEUP_ATTACK,true) end
local e=Effect.CreateEffect(source)
e:SetType(EFFECT_TYPE_IGNITION)
e:SetRange(LOCATION_MZONE)
e:SetOperation(function()
    Duel.Recover(0,100,REASON_EFFECT)
    Duel.Recover(0,200,REASON_EFFECT)
end)
source:RegisterEffect(e)
Debug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(73);
            Assert.IsTrue(duel.LoadScript(script));
            duel.Start();
            bool started = false, triggered = false, targeted = false;
            var p = host.Prompt;
            var title = typeof(scr_Menu_DuelCanvas).GetMethod("OcgResponseTitle", BindingFlags.NonPublic | BindingFlags.Instance);
            string Question() => (string)title.Invoke(board, new object[] { host, 3, null, null, -1, null });
            var commands = typeof(scr_Menu_DuelCanvas).GetMethod("AddChainCommands", BindingFlags.NonPublic | BindingFlags.Static);
            var inspect = typeof(OcgInspection).GetMethod("Option", BindingFlags.NonPublic | BindingFlags.Static);
            var entries = new List<OcgEffectInfo>();
            OcgReply[] Menu(params int[] expected)
            {
                var replies = new List<OcgReply>();
                void Add(int index, OcgReply reply)
                {
                    Assert.Less(replies.Count, expected.Length, $"Unexpected extra activation for {code}");
                    Assert.AreEqual(expected[replies.Count], index);
                    Assert.AreEqual(p.Chain(index), reply);
                    replies.Add(reply);
                }
                commands.Invoke(null, new object[] { p, (System.Func<int, OcgEffectInfo>)(i => entries[i]),
                    (System.Action<int, OcgReply>)Add });
                Assert.AreEqual(expected.Length, replies.Count);
                return replies.ToArray();
            }
            for (int step = 0; step < 500 && !duel.Ended; step++)
            {
                duel.Process();
                for (int o = 0; o < duel.Length; o += OcgMsg.Length(duel.Buffer, o))
                {
                    byte msg = duel.Buffer[o];
                    Assert.AreNotEqual(OcgMsg.Retry, msg);
                    if (!OcgPrompt.IsPrompt(msg)) continue;
                    Assert.IsTrue(p.Parse(duel.Buffer, o));
                    if (p.Kind == OcgPromptKind.IdleCommand)
                    {
                        if (started)
                        {
                            Assert.IsTrue(triggered && targeted);
                            var result = new OcgBoard();
                            result.Read(duel, true);
                            Assert.AreEqual(8300, result.Players[0].LP);
                            Assert.AreEqual(1, result.Players[1].Grave.Count);
                            Assert.IsNotNull(result.Players[1].MZone[0]);
                            Assert.IsNull(result.Players[1].MZone[1]);
                            return;
                        }
                        started = true;
                        int recovery = p.Activatable.FindIndex(a => a.Card.Code == 89631139);
                        Assert.GreaterOrEqual(recovery, 0, $"Recovery source for {code}");
                        duel.Respond(p.Activate(recovery));
                    }
                    else if (p.Kind == OcgPromptKind.SelectChain && p.Activatable.Exists(a => a.Forced))
                    {
                        Assert.IsFalse(triggered, "Once per turn");
                        triggered = true;
                        Assert.AreEqual(2, p.Activatable.Count);
                        for (int i = 0; i < p.Activatable.Count; i++)
                        {
                            Assert.AreEqual(code, p.Activatable[i].Card.Code);
                            object[] args = { duel, i, p.Player, null };
                            Assert.IsTrue((bool)inspect.Invoke(null, args), "Inspect the actual recovery prompt");
                            entries.Add((OcgEffectInfo)args[3]);
                        }
                        Assert.AreNotEqual(0u, entries[0].Id);
                        Assert.AreEqual(entries[0].Id, entries[1].Id);
                        var first = p.Activatable[0];
                        var original = p.Activatable[1];
                        foreach (var mode in new[] { OcgResponseMode.On, OcgResponseMode.Auto, OcgResponseMode.Off })
                        {
                            host.ResponseMode = mode;
                            Assert.IsFalse(host.TryTimingReply(out _), "Wait for manual activation in " + mode);
                            Menu(0);
                            Assert.AreEqual(2, p.Activatable.Count, "Drawing the menu must preserve both triggers");
                        }
                        // Sweet Marjoram additionally exercises interleaved alternatives and resolution.
                        if (code != 79656239) return;
                        var live = entries[1];
                        var distinct = live;
                        distinct.Id++;
                        entries[1] = distinct;
                        Menu(0, 1);
                        entries[1] = default;
                        Menu(0, 1);
                        entries[1] = live;
                        var other = original;
                        other.Card.Sequence++;
                        p.Activatable[1] = other;
                        Assert.IsFalse(host.TryTimingReply(out _), "Separate copies");
                        Menu(0, 1);
                        other = original;
                        other.Description++;
                        p.Activatable[1] = other;
                        Assert.IsFalse(host.TryTimingReply(out _), "Different effects");
                        Menu(0, 1);
                        p.Activatable.Add(original);
                        p.Activatable.Add(other);
                        entries.Add(live);
                        entries.Add(distinct);
                        Menu(0, 1, 3);
                        p.Activatable.RemoveRange(2, 2);
                        entries.RemoveRange(2, 2);
                        for (int i = 0; i < 7; i++) host.Board.Chain.Add(new OcgChainLink { Code = 89631139 });
                        var labels = LocalizeDictionary.Instance.Index;
                        Assert.AreEqual(labels.Entries[labels.cachedLang]["duel_Board_mandatory_chain"], Question());
                        other = original;
                        other.Forced = false;
                        p.Activatable[1] = other;
                        Assert.IsFalse(host.TryTimingReply(out _), "Mixed window");
                        Menu(0, 1);
                        Assert.AreEqual(labels.Entries[labels.cachedLang]["duel_Board_mandatory_chain"], Question());
                        p.Activatable[0] = other;
                        Menu(0, 1);
                        Assert.AreEqual(labels.Entries[labels.cachedLang]["duel_Board_ask_chain"], Question());
                        host.ResponseMode = OcgResponseMode.On;
                        Assert.IsFalse(host.TryTimingReply(out _), "Optional responses stay open at chain seven");
                        host.ResponseMode = OcgResponseMode.Off;
                        Assert.IsTrue(host.TryTimingReply(out var pass));
                        Assert.AreEqual(p.Pass(), pass);
                        host.Board.Chain.Clear();
                        p.Activatable[0] = first;
                        p.Activatable[1] = original;
                        Assert.IsFalse(host.TryTimingReply(out _));
                        var visible = Menu(0);
                        duel.Respond(visible[0]);
                    }
                    else if (p.Kind == OcgPromptKind.SelectChain) duel.Respond(p.Pass());
                    else if (p.Kind == OcgPromptKind.SelectCard)
                    {
                        Assert.IsTrue(triggered && !targeted);
                        targeted = true;
                        Assert.AreEqual(2, p.Cards.Count);
                        duel.Respond(p.Pick(p.Cards.FindIndex(c => c.Card.Sequence == 1)));
                    }
                    else Assert.Fail("Unexpected recovery prompt " + p.Kind);
                }
            }
            Assert.Fail("Recovery scenario did not return to main phase");
        }
        finally { OcgLibrary.RemoveVirtualScript(script); }
    }

    private static void VerifyResponseModes(scr_Menu_DuelBoard board)
    {
        const uint maxx = 23434538, blue = 89631139, dugg = 24079759, entrance = 90711610;
        uint[] empty = System.Array.Empty<uint>();
        // The same direct attack with a free-chain effect in hand. Record the
        // three real core windows that originally shared a single phase label.
        uint BattleWindows(OcgResponseMode mode)
        {
            const uint elf = 15025844;
            uint[] first = { blue, blue, blue, blue }, second = { maxx, elf, blue, blue };
            using var duel = new OcgDuelHost(73, new[] { first, second }, new[] { empty, empty },
                0, false, false, startHand: 2, topCards: new[] { new[] { blue, blue }, new[] { maxx, elf } })
                { ResponseMode = mode };
            duel.Step();
            uint seen = 0;
            bool summoned = false, attacked = false;
            for (int i = 0; i < 48 && duel.AwaitingHuman; ++i)
            {
                var p = duel.Prompt;
                if (p.Kind == OcgPromptKind.SelectChain)
                {
                    seen |= (p.HintTiming | p.OpponentHintTiming) & 0x1001008u;
                    duel.Reply(p.Pass());
                }
                else if (p.Kind == OcgPromptKind.IdleCommand && duel.PromptSeat == 0) duel.Reply(p.EndPhase());
                else if (p.Kind == OcgPromptKind.IdleCommand && !summoned)
                {
                    int index = p.Summonable.FindIndex(c => c.Code == elf);
                    Assert.GreaterOrEqual(index, 0);
                    summoned = true;
                    duel.Reply(p.Summon(index));
                }
                else if (p.Kind == OcgPromptKind.SelectPlace)
                {
                    var places = new List<OcgPlace>();
                    p.AvailablePlaces(places);
                    duel.Reply(p.Place(new[] { places[0] }));
                }
                else if (p.Kind == OcgPromptKind.IdleCommand && p.CanBattlePhase) duel.Reply(p.BattlePhase());
                else if (p.Kind == OcgPromptKind.BattleCommand)
                {
                    if (attacked) return seen;
                    Assert.IsTrue(p.Attackers[0].DirectAttack);
                    attacked = true;
                    duel.Reply(p.Attack(0));
                }
                else Assert.Fail($"Unexpected {mode} prompt {p.Kind}");
            }
            Assert.Fail($"Did not finish {mode} attack. {duel.Error}");
            return seen;
        }
        Assert.AreEqual(0x1001008u, BattleWindows(OcgResponseMode.On));
        Assert.AreEqual(0x1000u, BattleWindows(OcgResponseMode.Auto));
        Assert.Zero(BattleWindows(OcgResponseMode.Off));

        uint[] main = { maxx, dugg, entrance, blue, blue, blue };
        OcgDuelHost Open(uint first, OcgResponseMode mode) => new OcgDuelHost(73,
            new[] { main, main }, new[] { empty, empty }, 0, false, false, startHand: 1,
            topCards: new[] { new[] { first, blue }, new[] { blue } }) { ResponseMode = mode };

        OcgScriptAnalysisChecks.VerifyTriggerEquivalence();
        using (var host = Open(blue, OcgResponseMode.On))
            foreach (uint code in OcgScriptAnalysisChecks.RecoveryTriggers)
                VerifyRecoveryTriggers(host, board, code);

        using (var host = Open(maxx, OcgResponseMode.Auto))
        {
            var bind = typeof(scr_Menu_DuelCanvas).GetMethod("BindPlaybackControls", BindingFlags.Instance | BindingFlags.NonPublic);
            var button = board.responseTiming;
            foreach (bool active in new[] { false, true, false })
            {
                button.gameObject.SetActive(active);
                board.timingColumn.gameObject.SetActive(active);
                bind.Invoke(board, new object[] { host });
                foreach (var mode in new[] { OcgResponseMode.Auto, OcgResponseMode.On, OcgResponseMode.Off })
                {
                    Assert.AreEqual(mode, host.ResponseMode);
                    Assert.IsTrue(board.timingColumn.gameObject.activeSelf && button.gameObject.activeSelf);
                    Assert.IsTrue(button.Validator.IsButtonValid());
                    StringAssert.Contains(mode.ToString().ToUpperInvariant(), button.Text.text);
                    board.Notify(button.optionID);
                }
                Assert.AreEqual(OcgResponseMode.Auto, host.ResponseMode);
            }
            Assert.IsEmpty(host.Replies);
            host.Step();
            Assert.AreEqual(OcgPromptKind.IdleCommand, host.Prompt.Kind);
            Assert.IsTrue(host.Prompt.Activatable.Exists(a => a.Card.Code == maxx), "Auto must preserve manual activations");
            Assert.IsTrue(host.Replies.Exists(r => !r.IsBytes && r.Value == -1), "Skipped windows must be recorded");
            var save = Newtonsoft.Json.JsonConvert.DeserializeObject<OcgDuelSave>(
                Newtonsoft.Json.JsonConvert.SerializeObject(host.CreateSave()));
            using var restored = OcgDuelHost.Restore(save);
            Assert.IsFalse(restored.RestoreFailed);
            Assert.AreEqual(OcgResponseMode.Auto, restored.ResponseMode);
            Assert.AreEqual(host.Prompt.Kind, restored.Prompt.Kind);
            Assert.AreEqual(host.Replies.Count, restored.Replies.Count);
            save.responseMode = null;
            using var legacy = OcgDuelHost.Restore(save);
            Assert.IsFalse(legacy.RestoreFailed);
            Assert.AreEqual(OcgResponseMode.On, legacy.ResponseMode);
        }

        using (var host = Open(maxx, OcgResponseMode.On))
        {
            host.Step();
            var p = host.Prompt;
            Assert.AreEqual(OcgPromptKind.SelectChain, p.Kind);
            Assert.Zero(p.SpecialCount);
            Assert.IsTrue(p.Activatable.Exists(a => a.Card.Code == maxx));
            Assert.IsFalse(host.TryTimingReply(out _));
            var panel = board.decision;
            panel.SetState(true, true, true, true);
            Assert.IsTrue(panel.blocker.blocksRaycasts);
            panel.SetState(true, false, false, false);
            Assert.IsFalse(panel.blocker.blocksRaycasts);
            Assert.IsTrue(panel.titleRow.gameObject.activeSelf);
            typeof(scr_Menu_DuelCanvas).GetMethod("BindPlaybackControls", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(board, new object[] { host });
            board.Notify(board.responseTiming.optionID);
            Assert.AreEqual(OcgResponseMode.Off, host.ResponseMode);
            Assert.IsTrue(host.TryTimingReply(out var foldedPass));
            Assert.AreEqual(p.Pass(), foldedPass);
            panel.SetState(false, false, false, false);
            int before = host.Replies.Count;
            host.Step();
            Assert.AreEqual(foldedPass, host.Replies[before]);
            Assert.AreEqual(OcgPromptKind.IdleCommand, host.Prompt.Kind);
        }

        using (var host = Open(maxx, OcgResponseMode.On))
        {
            host.Step();
            var p = host.Prompt;
            Assert.AreEqual(OcgPromptKind.SelectChain, p.Kind);
            host.ResponseMode = OcgResponseMode.Auto;
            Assert.IsTrue(host.TryTimingReply(out var pass));
            Assert.AreEqual(p.Pass(), pass);
            p.Activatable.Add(new OcgActivation());
            p.SpecialCount = 1;
            int choices = p.Activatable.Count;
            Assert.IsFalse(host.TryTimingReply(out _));
            Assert.AreEqual(choices, p.Activatable.Count, "A recommended window keeps all choices");
            host.ResponseMode = OcgResponseMode.Off;
            Assert.IsTrue(host.TryTimingReply(out pass));
            Assert.AreEqual(p.Pass(), pass);
            p.SpecialCount = 0;
            p.Activatable.Add(new OcgActivation { Forced = true });
            Assert.IsFalse(host.TryTimingReply(out _));
            host.ResponseMode = OcgResponseMode.Auto;
            Assert.IsFalse(host.TryTimingReply(out _));
        }

        using (var host = Open(dugg, OcgResponseMode.Auto))
        {
            host.Step();
            var p = host.Prompt;
            int index = p.Summonable.FindIndex(c => c.Code == dugg);
            Assert.GreaterOrEqual(index, 0);
            host.Reply(p.Summon(index));
            if (p.Kind == OcgPromptKind.SelectPlace)
            {
                var places = new List<OcgPlace>();
                p.AvailablePlaces(places);
                host.Reply(p.Place(new[] { places[0] }));
            }
            Assert.AreEqual(OcgPromptKind.EffectYesNo, p.Kind);
            Assert.AreEqual(dugg, p.Card.Code);
            Assert.IsFalse(host.TryTimingReply(out _));
            host.ResponseMode = OcgResponseMode.Off;
            Assert.IsTrue(OcgInspection.Prompt(host, 0, out _, host.PromptSeat), "Expected a native optional trigger");
            Assert.IsTrue(host.TryTimingReply(out var decline));
            Assert.AreEqual(p.No(), decline);
            host.Step();
            Assert.AreEqual(OcgPromptKind.IdleCommand, p.Kind);
            using var restored = OcgDuelHost.Restore(host.CreateSave());
            Assert.IsFalse(restored.RestoreFailed);
            Assert.AreEqual(OcgResponseMode.Off, restored.ResponseMode);
            p.Kind = OcgPromptKind.EffectYesNo;
            p.Description = 221;
            Assert.IsFalse(host.TryTimingReply(out _), "Description alone cannot identify a trigger");
            foreach (var kind in new[] { OcgPromptKind.YesNo, OcgPromptKind.SelectCard, OcgPromptKind.Option,
                OcgPromptKind.SelectPlace, OcgPromptKind.StageAsk })
            {
                p.Kind = kind;
                Assert.IsFalse(host.TryTimingReply(out _), kind.ToString());
            }
        }
    }

    private static void VerifyCurtainPrompt(scr_Menu_DuelBoard board)
    {
        OcgLibrary.InitializeDefault(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Application.dataPath, "..",
            "Mods", "OcgScripts", "Cards", "OCG", "eraocg_archetypes.json")));
        VerifyResponseModes(board);
        const uint curtain = 41350417, magician = 46986414;
        uint[] main = { curtain, magician, magician, magician, magician, magician };
        var empty = System.Array.Empty<uint>();
        using var host = new OcgDuelHost(73, new[] { main, main }, new[] { empty, empty },
            1, false, false, startHand: 1, topCards: new[] { empty, new[] { curtain } });
        const BindingFlags controls = BindingFlags.NonPublic | BindingFlags.Instance;
        var canvas = typeof(scr_Menu_DuelCanvas);
        var paused = canvas.GetField("pausedBot", controls);
        var actions = canvas.GetMethod("BindMatchActions", controls);
        foreach (bool transient in new[] { false, true, false })
        {
            host.Transient = transient;
            board.matchActionsRow.gameObject.SetActive(false);
            actions.Invoke(board, new object[] { host });
            Assert.IsTrue(board.matchActionsRow.gameObject.activeSelf);
            Assert.IsTrue(board.debugToggle.gameObject.activeSelf && board.debugToggle.Validator.IsButtonValid());
            Assert.IsTrue(board.leave.gameObject.activeSelf && board.leave.Validator.IsButtonValid());
            Assert.AreEqual(!transient, board.matchBack.gameObject.activeSelf);
        }
        float speed = board.animationSettings.Speed;
        canvas.GetMethod("BindPlaybackControls", controls).Invoke(board, new object[] { host });
        board.Notify(board.pauseBot.optionID);
        Assert.AreSame(host, paused.GetValue(board));
        Assert.AreEqual(speed, board.animationSettings.Speed);
        board.Notify(board.pauseBot.optionID);
        Assert.IsNull(paused.GetValue(board));
        host.Step();
        for (int i = 0; i < 16 && !host.Finished; ++i)
        {
            var p = host.Prompt;
            if (p.Kind == OcgPromptKind.YesNo)
            {
                if (host.PromptSeat == 1) { host.Reply(p.No()); continue; }
                const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(scr_Menu_DuelCanvas);
                type.GetMethod("BuildOcgSnapshot", hidden).Invoke(board, new object[] { host });
                object[] args = { host, p, 0, null, null, -1, null };
                var question = (string)type.GetMethod("OcgQuestion", hidden).Invoke(board, args);
                StringAssert.Contains("Special Summon", question);
                StringAssert.Contains("P2", (string)args[3]);
                StringAssert.Contains("Resolving", (string)args[3]);
                Assert.IsNotNull(args[6]);
                Assert.GreaterOrEqual((int)args[5], 0, "Curtain should still be on the field");
                type.GetMethod("BindDecisionTitle", hidden).Invoke(board,
                    new[] { board.decision, args[3], question, args[4], args[5], args[6] });
                Assert.IsTrue(board.decision.context.gameObject.activeSelf);
                return;
            }
            int index = p.Activatable.FindIndex(a => a.Card.Code == curtain);
            if (p.Kind == OcgPromptKind.SelectChain) host.Reply(index < 0 ? p.Pass() : p.Chain(index));
            else if (p.Kind == OcgPromptKind.IdleCommand && index >= 0) host.Reply(p.Activate(index));
            else if (p.Kind == OcgPromptKind.SelectPlace)
            {
                var places = new List<OcgPlace>();
                p.AvailablePlaces(places);
                host.Reply(p.Place(new[] { places[0] }));
            }
            else Assert.Fail("Unexpected Curtain prompt " + p.Kind);
        }
        Assert.Fail("Missing P1 choice during P2's Curtain. " + host.Error);
    }

    private static void VerifyOptionPrompts(scr_Menu_DuelBoard board)
    {
        const uint spell = 79628, bao = 4731783, blue = 89631139, reborn = 83764718;
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Application.dataPath, "..",
            "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw", "EraVaalmonica.json")));
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var canvas = typeof(scr_Menu_DuelCanvas);
        var panel = board.decision;
        scr_SelectableText first = null;
        // Resolve the spell after placing its counter. A Bao A Qu asks during targeting,
        // before its chain resolves. Discarding a spell leaves only destruction available.
        Check(spell, 0);
        Check(bao, 1);
        Check(bao, 0, single: true);
        Check(spell, 1);
        CheckDestination(39775, 60303688, false);
        CheckDestination(46640168, 60764609, true);

        // SELECT_OPTION contains no card. Durga picks a monster during resolution,
        // while Lacrima targets one when its chain link is created.
        void CheckDestination(uint code, uint monster, bool targeted)
        {
            using var host = new OcgDuelHost(73, new[] { new[] { blue }, new[] { blue } },
                new[] { System.Array.Empty<uint>(), System.Array.Empty<uint>() }, 0, false, false, startHand: 0);
            var card = new OcgCardRef { Code = monster, Location = OcgLocation.Grave, Position = OcgPosition.FaceUp };
            host.Board.Players[0].Grave.Add(new OcgCardInfo { Code = monster, Location = card.Location, Position = card.Position });
            host.Board.Chain.Add(new OcgChainLink { Code = code });
            host.Log.Add(new OcgLogEntry { Kind = OcgMsg.Chaining, Code = code, Group = 1, Link = 1 });
            if (targeted)
                host.Log.Add(new OcgLogEntry { Kind = OcgMsg.BecomeTarget, Code = monster, From = card, Group = 1, Link = 1 });
            host.Log.Add(new OcgLogEntry { Kind = OcgMsg.ChainSolving, Code = code, Group = 1, Link = 1 });
            var p = host.Prompt;
            if (!targeted)
            {
                p.Kind = OcgPromptKind.SelectCard;
                p.Min = p.Max = 1;
                p.Cards.Add(new OcgPromptCard { Card = card });
                typeof(OcgDuelHost).GetMethod("TrackOptionSelection", hidden).Invoke(host, new object[] { p.Pick(0) });
                p.Cards.Clear();
            }
            p.Kind = OcgPromptKind.Option;
            p.Values.AddRange(new uint[] { 1190, 1152 });
            var language = LocalizeDictionary.Instance.Index;
            foreach (var lang in new[] { "zh-cn", "en-us" })
            {
                language.cachedLang = lang;
                LocalizeDictionary.ClearCache();
                bool cn = lang == "zh-cn";
                var choices = new List<(string label, OcgReply reply, string tip)>();
                object[] args = { host, p, choices, null, null, -1, null };
                string title = (string)canvas.GetMethod("OcgOptionQuestion", hidden).Invoke(board, args);
                string Name(uint id) => (string)canvas.GetMethod("OcgCardName", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { id });
                StringAssert.Contains(Name(code), (string)args[3]);
                StringAssert.Contains("①", (string)args[3]);
                StringAssert.Contains(Name(monster), title);
                StringAssert.Contains(targeted ? (cn ? "对象" : "target") : (cn ? "墓地" : "GY"), title);
                Assert.AreEqual(2, choices.Count);
                Assert.AreEqual(cn ? "选项1 加入手卡" : "Option 1 Add to hand", choices[0].label);
                Assert.AreEqual(cn ? "选项2 特殊召唤" : "Option 2 Special Summon", choices[1].label);
                Assert.Zero(choices[0].reply.Value);
                Assert.AreEqual(1, choices[1].reply.Value);
            }
            // A second target or an intervening event makes the subject ambiguous.
            if (targeted)
                host.Log.Insert(1, new OcgLogEntry { Kind = OcgMsg.BecomeTarget, Group = 1, Link = 1, Code = blue });
            else
                host.Log.Add(new OcgLogEntry { Kind = OcgMsg.Move, Group = 1, Link = 1, Code = monster });
            p.Values.Reverse();
            var reversed = new List<(string label, OcgReply reply, string tip)>();
            var fallback = (string)canvas.GetMethod("OcgOptionQuestion", hidden).Invoke(board,
                new object[] { host, p, reversed, null, null, -1, null });
            Assert.AreEqual("Choose where to send this monster", fallback);
            Assert.AreEqual("Option 1 Special Summon", reversed[0].label);
            Assert.AreEqual("Option 2 Add to hand", reversed[1].label);
            Assert.Zero(reversed[0].reply.Value);
            Assert.AreEqual(1, reversed[1].reply.Value);
        }

        // Replay filtered SELECT_OPTION payloads through the actual question builder.
        // The core expects a dense reply even when the displayed numbers have gaps.
        using (var host = new OcgDuelHost(73, new[] { new[] { blue }, new[] { blue } },
            new[] { System.Array.Empty<uint>(), System.Array.Empty<uint>() }, 0, false, false, startHand: 0))
        {
            CheckNumbers(93481594, 1, 1, 3);
            CheckNumbers(93481594, 1, 2, 3);
            CheckNumbers(27870337, 0, 3);
            CheckNumbers(27870337, 0, 2, 3);
            CheckNumbers(95113856, 1, 1, 2, 3, 4);
            CheckNumbers(81560239, 1, 1, 2);
            CheckMixed(35487920, 2, "Shuffle into the Deck");
            CheckMixed(45536531, 3, "Place face-up on the field");
            CheckMixed(8165596, 2, "Attach as Xyz Material");
            VerifyAllMenus();
            void VerifyAllMenus()
            {
                var language = LocalizeDictionary.Instance.Index;
                var commands = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(
                    Path.Combine(Application.dataPath, "..", "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw",
                        "Localization", "duel_cards_nsfw_loc.json"))).Dictionary;
                // Render all labels with the production formatter. The source-card
                // preview loads the whole catalog per lookup outside PlayMode.
                var build = canvas.GetMethod("OcgOptionChoices", BindingFlags.Static | BindingFlags.NonPublic);
                foreach (string lang in new[] { "zh-cn", "en-us" })
                {
                    foreach (var entry in commands.Entries[lang])
                        if (entry.Key.StartsWith("duel_card_798")) language.Entries[lang][entry.Key] = entry.Value;
                    language.cachedLang = lang;
                    LocalizeDictionary.ClearCache();
                    OcgScriptAnalysisChecks.VerifyOptionInventory(Render);
                    Render(0, new uint[] { 60, 61 });
                    Render(0, new uint[] { 1163, 58083496u * 16 + 2, 93481594u * 16 + 5 });
                    Render(0, new uint[] { 10, 39910367u * 16 });
                    // Also exercise native menus, which have no SelectOption call.
                    foreach (var pair in language.Entries[lang])
                    {
                        if (!pair.Key.StartsWith("duel_Board_menu_")) continue;
                        string[] key = pair.Key.Split('_');
                        uint id = uint.Parse(key[3]);
                        string[] parts = pair.Value.Split('|');
                        Assert.IsNotEmpty(parts[0], pair.Key);
                        var ids = new List<uint>();
                        for (int j = 1; j < parts.Length; j++)
                        {
                            var fields = parts[j].Split('=');
                            Assert.AreEqual(2, fields.Length, pair.Key);
                            uint slot = uint.Parse(fields[0]);
                            Assert.Less(slot, 16u, pair.Key);
                            Assert.IsNotEmpty(fields[1], pair.Key);
                            Assert.IsFalse(ids.Contains(id * 16 + slot), pair.Key);
                            ids.Add(id * 16 + slot);
                        }
                        Assert.GreaterOrEqual(ids.Count, 2, pair.Key);
                        Assert.AreEqual(uint.Parse(key[4]), ids[0] & 15, pair.Key);
                        Render(id, ids.ToArray());
                        if (id is 99551 or 99665 or 99666 or 99770)
                        {
                            string lua = File.ReadAllText(Path.Combine("Mods", "OcgScriptsEra", "OcgScriptsEra", "c" + id + ".lua"));
                            foreach (uint desc in ids)
                                StringAssert.Contains("SetDescription(aux.Stringid(" + id + "," + (desc & 15) + "))", lua);
                        }
                    }
                    foreach (uint standard in new uint[] { 1164, 1165, 1166 })
                        Render(0, new[] { standard, 0u });
                    foreach (var key in language.Entries[lang].Keys)
                    {
                        var procedure = System.Text.RegularExpressions.Regex.Match(key,
                            @"^duel_Board_option_(?:extra|proc)_(\d+)_(\d+)$");
                        if (!procedure.Success) continue;
                        uint id = uint.Parse(procedure.Groups[1].Value);
                        uint standard = id switch
                        {
                            59573 => 1166, 59574 or 59783 or 6034 => 1165, 73218989 => 1164, _ => 1
                        };
                        Render(id, new[] { standard, id * 16 + uint.Parse(procedure.Groups[2].Value) });
                    }

                    void Render(uint id, uint[] values)
                    {
                        var prompt = new OcgPrompt { Kind = OcgPromptKind.Option };
                        prompt.Values.AddRange(values);
                        var pending = new OcgLogEntry { Kind = OcgMsg.ChainSolving, Code = id };
                        var choices = new List<(string label, OcgReply reply, string tip)>();
                        var title = (string)build.Invoke(null, new object[] { prompt, pending, choices, null, null, null, 0 });
                        string context = lang + " card " + id + " values " + string.Join(",", values);
                        Assert.IsNotEmpty(title, context);
                        if (id == 86937530 && values.Length == 1)
                            StringAssert.Contains(lang == "zh-cn" ? "当前可选项" : "Only available choice", title);
                        Assert.AreEqual(values.Length, choices.Count, context);
                        var actions = new HashSet<string>();
                        for (int i = 0; i < values.Length; ++i)
                        {
                            string label = choices[i].label;
                            var match = System.Text.RegularExpressions.Regex.Match(label,
                                lang == "zh-cn" ? @"^选项\d+ (.+)$" : @"^Option \d+ (.+)$");
                            Assert.IsTrue(match.Success, context + " " + label);
                            string action = match.Groups[1].Value.Trim();
                            Assert.IsNotEmpty(action, context);
                            Assert.IsFalse(action.StartsWith("#"), context);
                            Assert.IsTrue(actions.Add(action), context + " duplicate " + action);
                            Assert.AreEqual(i, choices[i].reply.Value, context);
                            if (values[i] == 1213)
                                StringAssert.Contains(id == 27170599 ? "2000" : lang == "zh-cn" ? "同名卡" : "copy", action);
                        }
                    }
                }
            }
            CheckExtraDeck(35569555, 3, 4);
            CheckExtraDeck(35569555, 3);
            CheckExtraDeck(35569555, 4);
            CheckExtraDeck(14220547, 1, 2);
            CheckExtraDeck(60921537, 1, 2);
            void CheckExtraDeck(uint code, params uint[] slots)
            {
                var prompt = new OcgPrompt { Kind = OcgPromptKind.Option };
                foreach (uint slot in slots) prompt.Values.Add(code * 16 + slot);
                foreach (string lang in new[] { "zh-cn", "en-us" })
                {
                    LocalizeDictionary.Instance.Index.cachedLang = lang;
                    LocalizeDictionary.ClearCache();
                    bool cn = lang == "zh-cn";
                    var choices = new List<(string label, OcgReply reply, string tip)>();
                    string title = (string)canvas.GetMethod("OcgOptionQuestion", hidden).Invoke(board,
                        new object[] { host, prompt, choices, null, null, -1, null });
                    StringAssert.Contains(cn ? "哪一方的额外卡组" : "whose Extra Deck", title);
                    StringAssert.Contains(cn ? "送去墓地" : "to the GY", title);
                    Assert.AreEqual(slots.Length, choices.Count);
                    for (int i = 0; i < slots.Length; ++i)
                    {
                        bool own = slots[i] == 3 || slots[i] == 1;
                        string pile = cn ? (own ? "自己的额外卡组" : "对方的额外卡组")
                            : (own ? "Your Extra Deck" : "Opponent’s Extra Deck");
                        Assert.AreEqual((cn ? "选项" : "Option ") + (i + 1) + " " + pile, choices[i].label);
                        Assert.AreEqual(i, choices[i].reply.Value);
                    }
                }
            }
            void CheckMixed(uint code, uint slot, string action)
            {
                var prompt = new OcgPrompt { Kind = OcgPromptKind.Option };
                prompt.Values.AddRange(new uint[] { 1190, code * 16 + slot });
                var choices = new List<(string label, OcgReply reply, string tip)>();
                canvas.GetMethod("OcgOptionQuestion", hidden).Invoke(board,
                    new object[] { host, prompt, choices, null, null, -1, null });
                Assert.AreEqual("Option 1 Add to hand", choices[0].label);
                Assert.AreEqual("Option 2 " + action, choices[1].label);
                Assert.AreEqual(1, choices[1].reply.Value);
            }
            void CheckNumbers(uint code, uint firstSlot, params int[] printed)
            {
                var prompt = new OcgPrompt { Kind = OcgPromptKind.Option };
                foreach (int number in printed) prompt.Values.Add(code * 16 + firstSlot + (uint)number - 1);
                var choices = new List<(string label, OcgReply reply, string tip)>();
                canvas.GetMethod("OcgOptionQuestion", hidden).Invoke(board,
                    new object[] { host, prompt, choices, null, null, -1, null });
                Assert.AreEqual(printed.Length, choices.Count);
                for (int i = 0; i < printed.Length; i++)
                {
                    Assert.AreEqual(i, choices[i].reply.Value);
                    StringAssert.Contains("Script summary", choices[i].tip);
                    string[] actions = code switch
                    {
                        93481594 => new[] { "Special Summon from the hand", "additional Pendulum Summon", "Special Summon from the Pendulum Zones" },
                        27870337 => new[] { "Place in the Pendulum Zone", "Add face-up to the Extra Deck", "Draw" },
                        95113856 => new[] { "Banish from the field", "Banish at random from the hand", "Banish from the GY", "Banish from the top of the Deck" },
                        81560239 => new[] { "Special Summon from the Deck", "Special Summon from the hand" },
                        _ => throw new System.ArgumentOutOfRangeException(nameof(code))
                    };
                    StringAssert.Contains(actions[printed[i] - 1], choices[i].tip);
                    string[] buttonActions = code switch
                    {
                        93481594 => new[] { "Discard 1, search 2, may summon", "Extra Pendulum Summon", "Summon 2 from Pendulum Zones" },
                        27870337 => new[] { "Place 1 scale", "Place both scales", "Draw 2 with both scales" },
                        95113856 => new[] { "Field", "Random card in hand", "GY", "Top of Deck" },
                        81560239 => new[] { "From the Deck", "From the hand" },
                        _ => throw new System.ArgumentOutOfRangeException(nameof(code))
                    };
                    Assert.AreEqual("Option " + printed[i] + " " + buttonActions[printed[i] - 1], choices[i].label);
                }
            }
        }

        void Check(uint code, int selected, bool single = false)
        {
            Debug.Log($"Checking option prompt for {code}, reply {selected}, single {single}");
            bool isSpell = code == spell;
            uint hand = isSpell ? spell : single ? reborn : blue;
            uint[] main = { hand, blue, blue, blue };
            uint[] extra = { isSpell ? 59643u : bao };
            using var host = new OcgDuelHost(73, new[] { main, main }, new[] { extra, System.Array.Empty<uint>() },
                0, false, false, startHand: 1, topCards: new[] { new[] { hand }, new[] { blue } })
                { ResponseMode = OcgResponseMode.Off };
            host.Step();
            Assert.IsTrue(host.DebugMoveCard(0, OcgLocation.Extra, 0, 0,
                isSpell ? OcgLocation.SZone : OcgLocation.MZone, 0, OcgPosition.FaceUpAttack));
            var p = host.Prompt;
            Assert.AreEqual(OcgPromptKind.IdleCommand, p.Kind);
            int activation = p.Activatable.FindIndex(a => a.Card.Code == code);
            Assert.GreaterOrEqual(activation, 0, "Activate " + code);
            host.Reply(p.Activate(activation));
            if (p.Kind == OcgPromptKind.SelectPlace)
            {
                var places = new List<OcgPlace>();
                p.AvailablePlaces(places);
                host.Reply(p.Place(new[] { places[0] }));
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                Assert.AreEqual(1, p.Cards.Count, "Counter recipient or discard");
                host.Reply(p.Pick(0));
            }
            Assert.AreEqual(OcgPromptKind.Option, p.Kind, code + " " + host.Error);
            Assert.AreEqual(single ? 1 : 2, p.Values.Count);

            canvas.GetMethod("BuildOcgSnapshot", hidden).Invoke(board, new object[] { host });
            var choices = new List<(string label, OcgReply reply, string tip)>();
            object[] args = { host, p, choices, null, null, -1, null };
            var title = (string)canvas.GetMethod("OcgOptionQuestion", hidden).Invoke(board, args);
            canvas.GetMethod("BindDecisionTitle", hidden).Invoke(board,
                new[] { panel, args[3], title, args[4], args[5], args[6] });
            Assert.IsTrue(panel.context.gameObject.activeSelf);
            Assert.AreEqual((int)code, ((CardsDB.CardInfo)args[6]).id);
            var name = (string)canvas.GetMethod("OcgCardName", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { code });
            // HoverableText retains the pending caption before Awake in EditMode.
            StringAssert.Contains(name, panel.context.replaceText);
            StringAssert.Contains(isSpell ? "Place counter" : "Destroy", panel.title.replaceText);
            if (isSpell) StringAssert.DoesNotContain("Recover LP", panel.title.replaceText);
            else if (!single) StringAssert.Contains("Special Summon", panel.title.replaceText);
            canvas.GetMethod("ClearRows", hidden).Invoke(board, new object[] { panel.optionsRow });
            canvas.GetMethod("BindOcgChoices", hidden).Invoke(board,
                new object[] { panel, choices, (System.Action<OcgReply>)host.Reply });
            var buttons = System.Array.FindAll(panel.optionsRow.GetComponentsInChildren<scr_SelectableText>(true),
                button => button.gameObject.activeSelf);
            Assert.AreEqual(p.Values.Count, buttons.Length);
            if (first == null) first = buttons[0];
            Assert.AreSame(first, buttons[0]);
            string left = isSpell ? "Recover LP" : "Destroy";
            string right = isSpell ? "Take damage" : "Special Summon";
            for (int i = 0; i < buttons.Length; ++i)
            {
                Assert.IsTrue(buttons[i].Hover.UseButtonBounds);
                string tip = buttons[i].GetCustomTooltip();
                StringAssert.Contains("Script summary", tip);
                StringAssert.Contains(i == 0 ? left : right, tip);
                StringAssert.DoesNotContain(i == 0 ? right : left, tip);
                if (isSpell) StringAssert.Contains("500", tip);
                if (isSpell && i == 1) StringAssert.Contains("Search", tip);
                if ((isSpell && i == 0) || (!isSpell && i == 1)) StringAssert.Contains("Banish", tip);
            }
            int before = host.Replies.Count;
            board.Notify(buttons[selected].optionID);
            Assert.Greater(host.Replies.Count, before);
            Assert.AreEqual(selected, host.Replies[before].Value);
            var player = host.Board.Players[0];
            if (isSpell) Assert.AreEqual(selected == 0 ? 8500 : 7500, player.LP);
            else
            {
                Assert.AreEqual(OcgPromptKind.SelectCard, p.Kind);
                Assert.AreEqual(selected == 0 ? bao : blue, p.Cards[0].Card.Code);
            }
        }
    }

    private static void CheckHistoryBoard(DuelHistoryIcon icon)
    {
        var draw = typeof(DuelHistoryIcon).GetMethod("OnPopulateMesh", BindingFlags.NonPublic | BindingFlags.Instance,
            null, new[] { typeof(VertexHelper) }, null);
        icon.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 32);
        icon.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 20);
        using var mesh = new VertexHelper();
        foreach (bool opponent in new[] { true, false })
        {
            icon.Bind(OcgLocation.SZone, 2, opponent, null);
            draw.Invoke(icon, new object[] { mesh });
            Assert.AreEqual(16 * 4, mesh.currentVertCount, "15 cells plus one highlighted center");
            var vertex = new UIVertex();
            mesh.PopulateUIVertex(ref vertex, 0);
            Assert.AreEqual(opponent, vertex.color.r > vertex.color.b);
            int faded = vertex.color.a;
            Assert.Greater(faded, 0);
            mesh.PopulateUIVertex(ref vertex, 5 * 4);
            Assert.Greater((int)vertex.color.a, faded, "Third Spell/Trap slot");
            Assert.Less(vertex.position.y, 0f);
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

    private static void CheckSharedCardDetails(Transform parent)
    {
        const string folder = "Assets/Scenes/GameLoop/Duel/";
        var board = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Canvas_Duel.prefab").GetComponent<scr_Menu_DuelBoard>();
        var builder = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Canvas_DeckBuilder.prefab").GetComponent<scr_Menu_DeckBuilder>();
        var source = PrefabUtility.GetCorrespondingObjectFromSource(board.cardInfo.cardDetails);
        Assert.NotNull(source, "Duel details must be a nested prefab");
        Assert.AreEqual(source, PrefabUtility.GetCorrespondingObjectFromSource(builder.sidebarSection.cardDetails));
        Assert.AreSame(builder.sidebarSection.cardDetails.transform, builder.sidebarSection.builderDetailsContent);
        Assert.AreSame(board.cardInfo.cardDetails.transform, board.cardInfo.duelEffectLabel.transform.parent);
        Assert.AreSame(board.cardInfo.duelEffectLabel, board.cardInfo.cardDetails.duelEffect);
        Assert.NotNull(builder.sidebarSection.cardDetails.exclusionFields);

        var format = typeof(scr_Menu_DuelCanvas).GetMethod("CardIds", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(format);
        string Ids(int ygo, int era) => (string)format.Invoke(null, new object[]
        {
            new CardsDB.CardInfo { id = 912345, ocgId = ygo, eraocgId = era }
        });
        Assert.AreEqual("36326160 · 2077", Ids(36326160, 2077));
        Assert.AreEqual("36326160", Ids(36326160, 0));
        Assert.AreEqual("2077", Ids(0, 2077));
        Assert.AreEqual("912345", Ids(0, 0));

        var draw = typeof(scr_Menu_DuelCanvas).GetMethod("DrawLinkedCharacters", BindingFlags.Instance | BindingFlags.NonPublic);
        var tip = typeof(scr_HoverableText).GetField("tooltip_external", BindingFlags.Instance | BindingFlags.NonPublic);
        var dedicated = typeof(MistEra.Duels.EraDuelActors).GetField("dedicated", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = dedicated.GetValue(null);
        var alice = ScriptableObject.CreateInstance<Character_Trainable>();
        var beth = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            alice.FirstName = "Alice";
            beth.FirstName = "Beth";
            alice.baseTemplateID = beth.baseTemplateID = "era_duel_human_Female";
            // The two unspawned characters share the same fallback display name.
            dedicated.SetValue(null, new Dictionary<int, string> { [31] = "era_duel_31", [42] = "era_duel_42" });
            foreach (var prefab in new scr_Menu_DuelCanvas[] { board, builder })
            {
                var menu = Object.Instantiate(prefab, parent, false);
                var slot = menu.GetComponentInChildren<DuelCardDetails>(true).linkedCharacters;
                Assert.NotNull(slot.root.GetComponent<HorizontalLayoutGroup>());
                Assert.NotNull(slot.rows.GetComponent<VerticalLayoutGroup>());
                Assert.Less(slot.heading.transform.GetSiblingIndex(), slot.rows.GetSiblingIndex());
                void Show(params int[] links)
                {
                    var card = new CardsDB.CardInfo { id = 912345, name = "Linked pair", eraLinks = links };
                    draw.Invoke(menu, new object[] { slot, card, null });
                }
                slot.root.SetActive(false);
                Show(31, 42);
                Assert.IsTrue(slot.root.activeSelf);
                var rows = slot.rows.GetComponentsInChildren<scr_HoverableText>(true);
                Assert.AreEqual(2, rows.Length);
                Assert.IsTrue(rows[0].GetComponent<TMP_Text>().raycastTarget);
                StringAssert.Contains("era_duel_31", (string)tip.GetValue(rows[0]));
                StringAssert.Contains("era_duel_42", (string)tip.GetValue(rows[1]));
                Show(42);
                StringAssert.Contains("era_duel_42", (string)tip.GetValue(rows[0]));
                Assert.IsFalse(rows[1].gameObject.activeSelf);
                Show();
                Assert.IsFalse(slot.root.activeSelf);
                Show(31);
                Assert.IsTrue(slot.root.activeSelf);
                StringAssert.Contains("era_duel_31", (string)tip.GetValue(rows[0]));

                var projections = (Dictionary<int, Character_Trainable>)typeof(scr_Menu_DuelCanvas)
                    .GetField("projections", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(menu);
                projections[31] = alice;
                projections[42] = beth;
                Show(31, 42);
                Assert.IsTrue(rows[1].gameObject.activeSelf, "Distinct actors may share a template");
                StringAssert.Contains("era_duel_human_Female", (string)tip.GetValue(rows[1]));
                projections[42] = projections[31];
                Show(31, 42);
                Assert.IsFalse(rows[1].gameObject.activeSelf, "The same actor should appear once");
            }
        }
        finally
        {
            dedicated.SetValue(null, previous);
            Object.DestroyImmediate(alice);
            Object.DestroyImmediate(beth);
        }
    }

    [Test]
    public void DuelCardViewAndDetailsReflectLiveOcgCardState()
    {
        if (OcgLibrary.CardCount == 0)
            OcgLibrary.InitializeDefault(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data")));

        var template = CardTemplate();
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

            CheckSharedCardDetails(canvas.transform);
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

            var changed = typeof(DuelCardView).GetMethod("FaceChanged", hidden);
            Assert.IsTrue((bool)changed.Invoke(view, new object[] { liveTrap, "Female" }));
            Assert.IsTrue((bool)changed.Invoke(view, new object[] { liveMonster, "Female" }));
            var printed = new OcgCardInfo { Type = OcgEraCards.TypeMonster | OcgEraCards.TypeEffect,
                Race = 0x80, Attribute = 0x20, Level = 4, Attack = 1000, Defense = 2000 };
            Assert.IsFalse((bool)changed.Invoke(view, new object[] { printed, "Female" }));
            var plate = (Image)typeof(DuelCardView).GetField("plate", hidden).GetValue(view);
            var trapColor = plate.color;
            var trapBadge = ((scr_HoverableText)typeof(DuelCardView).GetField("attribute", hidden).GetValue(view)).replaceText;
            var smallBadge = (scr_HoverableText)typeof(DuelCardView).GetField("smallAttribute", hidden).GetValue(view);
            var face = typeof(DuelCardView).GetMethod("BindFace", hidden);
            view.SetMode(DuelCardView.DisplayMode.Small);
            bindMethod.Invoke(view, new object[] { trudea, null, null, null, false, false });
            var monsterColor = plate.color;
            Assert.AreNotEqual(trapColor, monsterColor);
            face.Invoke(view, new object[] { liveTrap, null });
            Assert.AreEqual(trapColor, plate.color);
            Assert.AreEqual(trapBadge, smallBadge.replaceText);
            face.Invoke(view, new object[] { printed, null });
            Assert.AreEqual(monsterColor, plate.color);
            Assert.AreNotEqual(trapBadge, smallBadge.replaceText);
            trudea.type = "Hyperdimension Monster";
            printed.Type |= OcgEraCards.TypeHyperdimension;
            Assert.IsFalse((bool)changed.Invoke(view, new object[] { printed, "Female" }));
            printed.Type |= OcgEraCards.TypeRitual;
            Assert.IsTrue((bool)changed.Invoke(view, new object[] { printed, "Female" }),
                "A ritual frame change alone should enable Original");
            trudea.type = "Effect Monster";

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
