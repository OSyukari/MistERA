using System.Collections.Generic;
using CardCombat;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One step of the timeline with everything that happens in it. Clicking the header shows the battlefield at that step</summary>
public class prefab_CardStep : MonoBehaviour
{
    public scr_CardClickArea click;
    public Image header;
    public scr_HoverableText title, hint;
    public RectTransform rowList;
    public prefab_CardRow prefab_row;
    public Color normalColor, openColor;

    readonly List<prefab_CardRow> rows = new List<prefab_CardRow>();

    /// <summary>Returns the row that belongs to what the pointer is on, null if there is none</summary>
    public prefab_CardRow Draw(scr_Canvas_CardCombat board, CardUiStep s)
    {
        click.Set(board, s.Command);
        header.color = s.Open ? openColor : normalColor;
        title.Show($"<b>{s.Title}</b>");
        hint.Show(BoardCanvasUtility.Paint(s.Hint, "dim"));
        prefab_CardRow hot = null;
        for (int i = 0; i < s.Rows.Count; i++)
        {
            var row = BoardCanvasUtility.Item(rows, i, prefab_row, rowList);
            row.Draw(s.Rows[i]);
            if (s.Rows[i].Hot) hot = row;
        }
        BoardCanvasUtility.Trim(rows, s.Rows.Count);
        return hot;
    }
}
