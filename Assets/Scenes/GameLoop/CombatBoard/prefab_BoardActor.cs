using System.Collections.Generic;
using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Panel of one character: portrait, HP and posture, hands and actions</summary>
public class prefab_BoardActor : MonoBehaviour
{
    public scr_BoardClickArea click;
    public CanvasGroup group;
    public Image background;
    public UIOutline outline;
    public prefab_BoardFace face;
    public RectTransform barList, handList, countRow, slotList;
    public scr_HoverableText charaName, place, stats, count;
    public scr_SelectableText btn_less, btn_more;
    public prefab_BoardBar prefab_bar;
    public prefab_BoardSlot prefab_slot;
    public scr_HoverableText prefab_hand;
    public Color allyColor, enemyColor, openColor, targetColor;

    readonly List<prefab_BoardBar> bars = new List<prefab_BoardBar>();
    readonly List<prefab_BoardSlot> slots = new List<prefab_BoardSlot>();
    readonly List<scr_HoverableText> hands = new List<scr_HoverableText>();

    public void Draw(scr_Canvas_BoardCombat board, UiActor a)
    {
        click.Set(board, a.Command);
        group.alpha = a.Down ? 0.4f : 1;
        background.color = a.Ally ? allyColor : enemyColor;
        outline.Display = a.Open || a.Targeted;
        outline.color = a.Open ? openColor : targetColor;
        face.Draw(a.Unknown ? null : board.Character(a.Id), a.Unknown ? "?" : a.Name.Substring(0, 1));

        for (int i = 0; i < a.Bars.Count; i++) BoardCanvasUtility.Item(bars, i, prefab_bar, barList).Draw(a.Bars[i], i == a.Bars.Count - 1);
        BoardCanvasUtility.Trim(bars, a.Bars.Count);

        charaName.Show(a.Name);
        place.Show(BoardCanvasUtility.WithNotes(a.Place, a.Marks), BoardCanvasUtility.Tips(a.Marks));
        stats.Show(BoardCanvasUtility.Paint(a.Stats, "dim"), a.StatsTip);

        handList.gameObject.SetActive(a.Hands.Count > 0);
        for (int i = 0; i < a.Hands.Count; i++) BoardCanvasUtility.Item(hands, i, prefab_hand, handList).Show(BoardCanvasUtility.Paint($"[{a.Hands[i].Text}]", a.Hands[i].State), a.Hands[i].Tip);
        BoardCanvasUtility.Trim(hands, a.Hands.Count);

        countRow.gameObject.SetActive(a.More != null);
        count.Show(a.Count);
        board.Show(btn_less, a.Less);
        board.Show(btn_more, a.More);

        for (int i = 0; i < a.Slots.Count; i++) BoardCanvasUtility.Item(slots, i, prefab_slot, slotList).Draw(board, a.Slots[i], a.Command);
        BoardCanvasUtility.Trim(slots, a.Slots.Count);
    }
}
