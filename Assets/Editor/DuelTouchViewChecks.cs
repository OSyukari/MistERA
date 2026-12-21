using System.Reflection;
using MistEra.Duels.Ocg;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

public sealed class DuelTouchViewChecks
{
    [TestCase(false, false, "touch_wip")]
    [TestCase(false, true, "touch_wip")]
    [TestCase(true, false, "touch_blocked")]
    [TestCase(true, true, "touch_hint")]
    public void TouchActionIsEditorOnly(bool editor, bool eligible, string expectedHint)
    {
        var bind = typeof(scr_Menu_DuelCanvas).GetMethod("TouchBinding", BindingFlags.Static | BindingFlags.NonPublic);
        System.Action begin = () => Assert.Fail("Binding must not start a scene.");
        var binding = ((System.Action click, string hint))bind.Invoke(null, new object[] { editor, eligible ? begin : null });
        Assert.AreSame(editor && eligible ? begin : null, binding.click);
        Assert.AreEqual(expectedHint, binding.hint);
    }

    [TestCase(true), TestCase(false)]
    public void TouchButtonBelongsToLargePreviewAndResetsOnReopen(bool initial)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab");
        var instance = Object.Instantiate(prefab);
        try
        {
            var board = instance.GetComponent<scr_Menu_DuelBoard>();
            var info = board.cardInfo;
            Assert.AreSame(info.displayArea, info.touchControl.parent);
            var button = info.touchButton;
            Assert.IsTrue(button.transform.IsChildOf(info.touchControl));
            Assert.AreEqual("Touch", button.GetComponent<TMP_Text>().text);
            Assert.Greater(button.optionID, 0);
            foreach (var other in instance.GetComponentsInChildren<scr_SelectableText>(true))
                if (other != button) Assert.AreNotEqual(button.optionID, other.optionID);

            info.touchControl.gameObject.SetActive(initial);
            button.gameObject.SetActive(initial);
            board.PrepareInitialVisibility();
            Check(false);
            info.SetTouchVisible(true);
            Check(true);
            info.SetTouchVisible(false);
            Check(false);
            info.SetTouchVisible(true);
            board.PrepareInitialVisibility();
            Check(false);

            void Check(bool visible)
            {
                Assert.AreSame(button, info.touchButton);
                Assert.AreEqual(visible, info.touchControl.gameObject.activeSelf);
                Assert.AreEqual(visible, button.gameObject.activeSelf);
            }
        }
        finally { Object.DestroyImmediate(instance); }
    }

    [Test]
    public void OnlyLiveFaceUpFieldPreviewsCanShowTouch()
    {
        var preview = typeof(scr_Menu_DuelCanvas).GetMethod("TouchFieldPreview",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(preview);
        var card = new OcgCardInfo();
        bool Visible(byte location, bool presenting = false) =>
            (bool)preview.Invoke(null, new object[] { card, location, presenting });

        foreach (byte position in new[] { OcgPosition.FaceUpAttack, OcgPosition.FaceUpDefense })
        {
            card.Position = position;
            Assert.IsTrue(Visible(OcgLocation.MZone));
            Assert.IsTrue(Visible(OcgLocation.SZone));
            Assert.IsFalse(Visible(OcgLocation.MZone, true));
            Assert.IsFalse(Visible(OcgLocation.SZone, true));
            Assert.IsFalse(Visible(OcgLocation.Hand));
            Assert.IsFalse(Visible(OcgLocation.Grave));
            Assert.IsFalse(Visible(OcgLocation.Overlay | OcgLocation.MZone));
        }
        card.Position = OcgPosition.FaceDownDefense;
        Assert.IsFalse(Visible(OcgLocation.MZone));
        Assert.IsFalse(Visible(OcgLocation.SZone));
        card = null;
        Assert.IsFalse(Visible(OcgLocation.MZone));
    }
}
