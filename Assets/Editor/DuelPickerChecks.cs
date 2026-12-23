using System.Collections.Generic;
using System.Reflection;
using CardZone = MistEra.Duels.CardZone;
using MistEra.Duels.Ocg;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class DuelPickerChecks
{
    static void CheckPickNumbers()
    {
        var number = typeof(scr_Menu_DuelCanvas).GetMethod("OcgPickNumber", BindingFlags.NonPublic | BindingFlags.Static);
        var prompt = new OcgPrompt { Kind = OcgPromptKind.SelectUnselect };
        var local = new List<int>();
        int Badge(int index) => (int)number.Invoke(null, new object[] { prompt, index, local });

        // Three candidates followed by Nephilim, already selected in the previous window.
        for (int i = 0; i < 3; i++) prompt.Cards.Add(default);
        prompt.Selected.Add(default);
        Assert.AreEqual(0, Badge(2));
        Assert.AreEqual(1, Badge(3));
        while (prompt.Cards.Count > 0)
        {
            prompt.Selected.Add(prompt.Cards[0]);
            prompt.Cards.RemoveAt(0);
        }
        for (int i = 0; i < 4; i++) Assert.AreEqual(i + 1, Badge(i));

        // Removing the second material returns it to the candidate list.
        prompt.Cards.Add(prompt.Selected[1]);
        prompt.Selected.RemoveAt(1);
        Assert.AreEqual(0, Badge(0));
        for (int i = 1; i < 4; i++) Assert.AreEqual(i, Badge(i));

        prompt.Kind = OcgPromptKind.SelectCard;
        prompt.Cards.AddRange(prompt.Selected);
        prompt.Selected.Clear();
        for (int i = 0; i < 4; i++) Assert.AreEqual(0, Badge(i));
        local.Add(3);
        local.Add(0);
        Assert.AreEqual(1, Badge(3));
        Assert.AreEqual(2, Badge(0));
    }

    static void CheckMixedZoneChoices()
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var collect = typeof(scr_Menu_DuelCanvas).GetMethod("CollectOcgChoices", flags);
        var number = typeof(scr_Menu_DuelCanvas).GetMethod("OcgPickNumber", flags);
        var type = collect.GetParameters()[0].ParameterType.GetElementType();
        var zone = type.GetField("zone", BindingFlags.NonPublic | BindingFlags.Instance);
        var zones = new[] { CardZone.Monster, CardZone.Hand, CardZone.Graveyard, CardZone.BackRow, CardZone.Monster };
        var cards = System.Array.CreateInstance(type, zones.Length);
        for (int i = 0; i < zones.Length; i++)
        {
            var card = cards.GetValue(i);
            zone.SetValue(card, zones[i]);
            cards.SetValue(card, i);
        }

        var slots = new Dictionary<int, int> { [0] = 2, [1] = 0, [2] = 3, [3] = 1 };
        var grid = new List<int>();
        (bool, bool) Collect() => ((bool, bool))collect.Invoke(null, new object[] { cards, slots, grid });
        Assert.AreEqual((true, true), Collect());
        CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, grid);

        var prompt = new OcgPrompt { Kind = OcgPromptKind.SelectCard };
        var picks = new List<int> { slots[1], slots[grid.Find(slot => slot == 3)] };
        int Badge(int slot) => (int)number.Invoke(null, new object[] { prompt, slots[slot], picks });
        Assert.AreEqual(2, Badge(3));
        picks.Remove(slots[3]);
        Collect();
        Assert.AreEqual(0, Badge(3));
        Assert.AreEqual(1, Badge(1));

        slots.Remove(1);
        slots.Remove(2);
        Assert.AreEqual((true, false), Collect());
        Assert.IsEmpty(grid);
        slots.Clear();
        slots.Add(2, 0);
        Assert.AreEqual((false, true), Collect());
        CollectionAssert.AreEqual(new[] { 2 }, grid);
    }

    public static void Run()
    {
        CheckMixedZoneChoices();
        CheckPickNumbers();
        var template = AssetDatabase.LoadAssetAtPath<prefab_DuelCardView>(
            "Assets/Scenes/GameLoop/Duel/Card/DuelCardView.prefab");
        var root = Object.Instantiate(template);
        var back = new Texture2D(64, 96);
        var sprite = Sprite.Create(back, new Rect(0, 0, 64, 96), Vector2.one * .5f);
        try
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var view = root.View;
            var bind = typeof(DuelCardView).GetMethod("BindTile", flags);
            var face = (GameObject)typeof(DuelCardView).GetField("face", flags).GetValue(view);
            var sleeve = (Image)typeof(DuelCardView).GetField("sleeve", flags).GetValue(view);
            var fallback = (RawImage)typeof(DuelCardView).GetField("defaultSleeve", flags).GetValue(view);
            var card = new CardsDB.CardInfo { id = 1, type = "Spell Card" };
            root.gameObject.SetActive(true);
            view.gameObject.SetActive(true);
            foreach (bool custom in new[] { true, false })
            {
                Graphic graphic = custom ? (Graphic)sleeve : fallback;
                var cut = graphic.GetComponent<DuelSleeveCut>();
                Assert.IsNotNull(cut);
                graphic.gameObject.SetActive(false);
                void Bind(CardsDB.CardInfo known, bool concealed, bool set) =>
                    bind.Invoke(view, new object[] { known, null, custom ? sprite : null, back, concealed, false, set });

                Bind(card, false, true);
                Assert.IsTrue(face.activeSelf && graphic.isActiveAndEnabled && cut.isActiveAndEnabled);
                Assert.AreEqual(custom, sleeve.enabled);
                Assert.AreEqual(!custom, fallback.enabled);
                CheckCut(cut);

                // Reuse the same tile for a hidden identity, a set card on the board and a face-up card.
                Bind(null, true, true);
                Assert.IsTrue(!face.activeSelf && graphic.enabled && !cut.enabled);
                Bind(card, true, false);
                Assert.IsTrue(!face.activeSelf && graphic.enabled && !cut.enabled);
                Bind(card, false, true);
                Bind(card, false, false);
                Assert.IsTrue(face.activeSelf && !sleeve.enabled && !fallback.enabled && !cut.enabled);
            }
        }
        finally
        {
            Object.DestroyImmediate(root.gameObject);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(back);
        }
    }

    static void CheckCut(DuelSleeveCut cut)
    {
        using var mesh = new VertexHelper();
        foreach (Vector2 corner in new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right })
            mesh.AddVert(corner, Color.white, corner);
        cut.ModifyMesh(mesh);
        UIVertex left = default, right = default;
        mesh.PopulateUIVertex(ref left, 1);
        mesh.PopulateUIVertex(ref right, 2);
        Assert.IsTrue(1 > left.position.y && left.position.y > right.position.y && right.position.y > 0);
        Assert.AreEqual(left.position.y, left.uv0.y);
        Assert.AreEqual(right.position.y, right.uv0.y);
    }
}
