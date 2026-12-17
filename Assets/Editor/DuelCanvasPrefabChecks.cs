using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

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
}
