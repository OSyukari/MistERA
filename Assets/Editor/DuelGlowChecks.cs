using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public static class DuelGlowChecks
{
    public static void Run()
    {
        var board = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab")
            .GetComponent<scr_Menu_DuelBoard>();
        var tile = Object.Instantiate(board.duelBoardTilePrefab);
        try
        {
            var highlight = tile.GetComponent<DuelSourceHighlight>();
            var pile = highlight.pileOutline;
            Assert.IsFalse(pile.raycastTarget);
            Assert.AreSame(tile.transform, pile.transform.parent);
            Assert.AreEqual(Vector2.zero, pile.rectTransform.anchorMin);
            Assert.AreEqual(Vector2.one, pile.rectTransform.anchorMax);
            Assert.AreEqual(Vector2.zero, pile.rectTransform.sizeDelta);
            var view = Object.Instantiate(board.duelCardViewPrefab, tile.transform).View;
            var fields = new SerializedObject(view);
            var card = (UIOutline)fields.FindProperty("playOutline").objectReferenceValue;
            var activation = fields.FindProperty("activateOutlineColor").colorValue;
            var command = fields.FindProperty("commandOutlineColor").colorValue;
            Assert.AreNotEqual(command, activation);
            Assert.AreEqual(activation, pile.color);

            foreach (var zone in new[] { CardZone.Graveyard, CardZone.Banished, CardZone.ExtraDeck })
            {
                // The stack may have no preview. A visible preview may be unrelated to the source.
                pile.gameObject.SetActive(false);
                highlight.SetCommandOutline(null, zone, true, true);
                Assert.IsTrue(pile.gameObject.activeSelf);
                Assert.IsTrue(pile.Display);
                highlight.SetCommandOutline(view, zone, true, true);
                Assert.IsTrue(pile.Display);
                Assert.IsFalse(card.Display);
                highlight.SetCommandOutline(view, zone, false, true);
                Assert.IsFalse(pile.Display);
                highlight.SetCommandOutline(view, zone, true, false);
                Assert.IsFalse(pile.Display);
            }

            Assert.IsTrue(DuelSourceHighlight.HighlightSpecialSummon(OcgLocation.Extra));
            Assert.IsTrue(DuelSourceHighlight.HighlightSpecialSummon(OcgLocation.SZone));
            Assert.IsFalse(DuelSourceHighlight.HighlightSpecialSummon(OcgLocation.MZone));
            highlight.SetCommandOutline(null, CardZone.ExtraDeck, true, true);
            highlight.SetCommandOutline(view, CardZone.Hand, true,
                DuelSourceHighlight.HighlightSpecialSummon(OcgLocation.Hand));
            Assert.IsFalse(pile.Display);
            Assert.IsTrue(card.Display);
            Assert.AreEqual(activation, card.color);
            highlight.SetCommandOutline(view, CardZone.Hand, true, false);
            Assert.IsTrue(card.Display);
            Assert.AreEqual(command, card.color);
            highlight.SetCommandOutline(view, CardZone.Hand, false, false);
            Assert.IsFalse(card.Display);
        }
        finally
        {
            Object.DestroyImmediate(tile);
        }
    }
}
