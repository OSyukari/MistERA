using System.Collections.Generic;
using CardCombat;
using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Panel of one character. CardAlly has a portrait and the planned steps, CardEnemy is smaller and shows what the enemy does this round</summary>
public class prefab_CardFighter : MonoBehaviour
{
    public scr_CardClickArea click;
    public CanvasGroup group;
    public UIOutline outline;
    public scr_HoverableText charaName, place, stats, marks;
    public RectTransform barList;
    public prefab_CardBar prefab_bar;
    public Color openColor, targetColor, retargetColor;

    /// <summary>Only allies</summary>
    public RectTransform faceBox, slotList;
    public prefab_BoardFace prefab_face;
    public prefab_CardButton prefab_slot;
    /// <summary>Only enemies</summary>
    public scr_HoverableText steps;

    readonly List<prefab_CardBar> bars = new List<prefab_CardBar>();
    readonly List<prefab_BoardFace> faces = new List<prefab_BoardFace>();
    readonly List<prefab_CardButton> slots = new List<prefab_CardButton>();

    public void Draw(scr_Canvas_CardCombat board, CardUiFighter f)
    {
        click.Set(board, f.Command);
        group.alpha = f.Down ? 0.4f : 1;
        outline.Display = f.Open || f.CanTarget;
        outline.color = f.Open ? openColor : f.Retarget ? retargetColor : targetColor;
        charaName.Show($"<b>{f.Name}</b>");
        place.Show(BoardCanvasUtility.Paint(f.Place, "dim"));
        stats.Show(BoardCanvasUtility.Paint(f.Stats, "dim"), f.StatsTip);
        marks.Show(Join(f.Marks, "  "), BoardCanvasUtility.Tips(f.Marks));
        for (int i = 0; i < f.Bars.Count; i++) BoardCanvasUtility.Item(bars, i, prefab_bar, barList).Draw(f.Bars[i], i == 1);
        BoardCanvasUtility.Trim(bars, f.Bars.Count);

        if (faceBox != null) BoardCanvasUtility.Item(faces, 0, prefab_face, faceBox).Draw(board.Character(f.Id), f.Name.Substring(0, 1));
        if (slotList != null)
        {
            slotList.gameObject.SetActive(f.Slots.Count > 0);
            for (int i = 0; i < f.Slots.Count; i++) BoardCanvasUtility.Item(slots, i, prefab_slot, slotList).Draw(board, f.Slots[i]);
            BoardCanvasUtility.Trim(slots, f.Slots.Count);
        }
        if (steps != null) steps.Show(Join(f.Steps, "  "));
    }

    static string Join(List<UiNote> notes, string between)
    {
        string s = "";
        foreach (var n in notes) s += (s == "" ? "" : between) + BoardCanvasUtility.Paint(n.Text, n.Kind);
        return s;
    }
}
