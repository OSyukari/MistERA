using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

/// <summary>Everybody's 1st, 2nd... actions under one heading</summary>
public class prefab_BoardBlock : MonoBehaviour
{
    public scr_HoverableText title, empty;
    public RectTransform rowList;
    public prefab_BoardRow prefab_row;

    readonly List<prefab_BoardRow> rows = new List<prefab_BoardRow>();

    /// <summary>Returns the open row, null if it is not in this block</summary>
    public prefab_BoardRow Draw(scr_Canvas_BoardCombat board, UiBlock b)
    {
        title.Show($"<b>{b.Title}</b>  <size=85%>{BoardCanvasUtility.Paint(b.Hint, "dim")}</size>");
        empty.Show(BoardCanvasUtility.Paint(b.Empty, "dim"));
        rowList.gameObject.SetActive(b.Rows.Count > 0);
        prefab_BoardRow hot = null;
        for (int i = 0; i < b.Rows.Count; i++)
        {
            var row = BoardCanvasUtility.Item(rows, i, prefab_row, rowList);
            row.Draw(board, b.Rows[i]);
            if (b.Rows[i].Hot) hot = row;
        }
        BoardCanvasUtility.Trim(rows, b.Rows.Count);
        return hot;
    }
}
