using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

/// <summary>The battlefield at the top: its columns and who stands where</summary>
public class initScript_BoardField : MonoBehaviour
{
    public scr_HoverableText title, notes;
    public RectTransform columnList;
    public prefab_BoardColumn prefab_column;

    readonly List<prefab_BoardColumn> columns = new List<prefab_BoardColumn>();

    public void Draw(scr_Canvas_BoardCombat board, BoardScreen s)
    {
        title.Show(s.FieldTitle);
        notes.Show(BoardCanvasUtility.WithNotes(s.FieldInfo, s.FieldNotes), BoardCanvasUtility.Tips(s.FieldNotes));
        float width = columnList.rect.width / Mathf.Max(1, s.Columns.Count);
        for (int i = 0; i < s.Columns.Count; i++) BoardCanvasUtility.Item(columns, i, prefab_column, columnList).Draw(board, s.Columns[i], width);
        BoardCanvasUtility.Trim(columns, s.Columns.Count);
    }
}
