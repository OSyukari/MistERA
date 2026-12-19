using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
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
}
