using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public sealed class DuelStatusOverlayChecks
{
    const string Path = "Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab";

    [Test]
    public void DuelistNamesSelectOnlyTheirOwnSeatAndRebindOnReopen()
    {
        var copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
        try
        {
            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            int selected = -1;
            var click = new PointerEventData(null);
            foreach (bool initial in new[] { false, true })
            {
                foreach (int seat in new[] { 0, 1 })
                {
                    var plate = board.Plate(seat == 1);
                    Assert.AreSame(plate.nameRow.gameObject, plate.nameClick.gameObject);
                    Assert.IsTrue(plate.nameRow.GetComponent<TMP_Text>().raycastTarget);
                    plate.nameRow.gameObject.SetActive(initial);
                    plate.BindName("Previous duel", null, () => Assert.Fail("Stale binding"));
                    plate.BindName("Duelist", "Inspect", () => selected = seat);
                    Assert.IsTrue(plate.nameRow.gameObject.activeSelf);
                }
                foreach (int seat in new[] { 1, 0 })
                {
                    var plate = board.Plate(seat == 1);
                    selected = -1;
                    click.dragging = true;
                    plate.nameClick.OnPointerClick(click);
                    Assert.AreEqual(-1, selected);
                    click.dragging = false;
                    plate.nameClick.OnPointerClick(click);
                    Assert.AreEqual(seat, selected);
                }
            }
        }
        finally { Object.DestroyImmediate(copy); }
    }

    [Test]
    public void BoardOverlayIsInsideArtworkAndLeavesPointerInputToTheCard()
    {
        var info = AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<scr_Menu_DuelBoard>().cardInfo;
        var panel = info.statusPanel;
        Assert.AreEqual(info.displayArea, panel.parent);
        Assert.AreEqual(info.displayArea, info.statusControl.parent);
        Assert.AreEqual(info.statusControl, info.statusToggle.transform.parent);
        Assert.Greater(info.statusToggle.optionID, 0);
        foreach (var button in info.GetComponentInParent<scr_Menu_DuelBoard>(true)
                     .GetComponentsInChildren<scr_SelectableText>(true))
            if (button != info.statusToggle)
                Assert.AreNotEqual(info.statusToggle.optionID, button.optionID, button.name);
        Assert.Greater(panel.GetSiblingIndex(), info.sidebarCard.transform.GetSiblingIndex());
        Assert.That(panel.GetComponent<Image>().color.a, Is.InRange(0.5f, 0.8f));
        Assert.AreEqual(0f, panel.pivot.y);
        Assert.AreEqual(ContentSizeFitter.FitMode.PreferredSize, panel.GetComponent<ContentSizeFitter>().verticalFit);
        Assert.Greater(info.statusLines.Length, 1);
        Assert.AreEqual(info.statusLines.Length + 1, panel.childCount);
        Assert.AreEqual(info.statusUsage.transform, panel.GetChild(info.statusLines.Length));
        var layout = panel.GetComponent<VerticalLayoutGroup>();
        float height = layout.padding.vertical + layout.spacing * (panel.childCount - 1);
        for (int i = 0; i < panel.childCount; i++)
        {
            var line = i == info.statusLines.Length ? info.statusUsage : info.statusLines[i];
            Assert.AreEqual(panel.GetChild(i), line.transform);
            var label = line.GetComponent<TMP_Text>();
            Assert.IsNotEmpty(label.text);
            Assert.IsFalse(label.raycastTarget);
            Assert.AreEqual(TextOverflowModes.Ellipsis, label.overflowMode);
            height += line.GetComponent<LayoutElement>().preferredHeight;
        }
        foreach (var graphic in panel.GetComponentsInChildren<Graphic>(true))
            Assert.IsFalse(graphic.raycastTarget);
        float displayHeight = info.displayArea.GetComponent<LayoutElement>().preferredHeight;
        Assert.LessOrEqual(height, displayHeight * 0.48f, "Leave the upper half of the card visible");
        Assert.Greater(panel.anchorMin.y, 0.07f, "Leave ATK and DEF visible");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void OverlayHandlesSwitchingOverflowAndReopening(bool initial)
    {
        var copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
        try
        {
            var board = copy.GetComponent<scr_Menu_DuelBoard>();
            var info = board.cardInfo;
            info.displayArea.gameObject.SetActive(initial);
            info.statusPanel.gameObject.SetActive(initial);
            info.statusControl.gameObject.SetActive(initial);
            info.statusToggle.gameObject.SetActive(initial);
            info.statusUsage.gameObject.SetActive(initial);
            foreach (var row in info.statusLines) row.gameObject.SetActive(initial);
            board.PrepareInitialVisibility();
            Assert.IsTrue(info.displayArea.gameObject.activeSelf);
            Assert.IsFalse(info.statusPanel.gameObject.activeSelf);
            Assert.IsFalse(info.statusControl.gameObject.activeSelf);

            bool bound = false;
            info.ResetStatus("+{0} more", shown => bound = shown);
            info.cardInfoRoot.gameObject.SetActive(true);
            var values = new string[info.statusLines.Length + 2];
            for (int i = 0; i < values.Length; i++) values[i] = "Condition " + i;
            info.SetStatus(values, "Draw 1/1");
            Assert.IsTrue(bound);
            Assert.IsTrue(info.statusPanel.gameObject.activeSelf);
            Assert.IsTrue(info.statusToggle.gameObject.activeSelf);
            Assert.IsTrue(info.statusUsage.gameObject.activeSelf);
            // EditMode has no game font manager. Check the pending SetText value
            // that scr_HoverableText applies when Awake runs in the player.
            Assert.AreEqual("+3 more", info.statusLines[info.statusLines.Length - 1].replaceText);
            Assert.AreEqual("Draw 1/1", info.statusUsage.replaceText);
            info.ToggleStatus();
            Assert.IsFalse(bound);
            Assert.IsFalse(info.statusPanel.gameObject.activeSelf);
            Assert.IsTrue(info.statusControl.gameObject.activeSelf);
            info.SetStatus(new[] { "Negated" }, null);
            Assert.IsFalse(info.statusPanel.gameObject.activeSelf);
            info.ToggleStatus();
            Assert.IsTrue(bound);
            Assert.IsTrue(info.statusPanel.gameObject.activeSelf);
            Assert.AreEqual("Negated", info.statusLines[0].replaceText);
            Assert.IsFalse(info.statusLines[1].gameObject.activeSelf);
            Assert.IsFalse(info.statusUsage.gameObject.activeSelf);
            info.SetStatus(null, "Draw 0/1");
            Assert.IsTrue(info.statusUsage.gameObject.activeSelf);
            Assert.IsFalse(info.statusLines[0].gameObject.activeSelf);
            info.SetStatus(null, null);
            Assert.IsFalse(info.statusPanel.gameObject.activeSelf);
            Assert.IsFalse(info.statusToggle.gameObject.activeSelf);
            info.SetStatus(values, null);
            info.ToggleStatus();
            info.ResetStatus("+{0} more", shown => bound = shown);
            info.SetStatus(values, null);
            Assert.IsTrue(bound, "Reopening defaults to showing status");
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }
}
