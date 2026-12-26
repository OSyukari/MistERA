using System.Collections.Generic;
using CardCombat;
using UnityEngine;

/// <summary>The battlefield at the top: its columns and who stands where, at the start and at the end of the step shown</summary>
public class initScript_CardField : MonoBehaviour
{
    public scr_HoverableText title, info;
    public RectTransform columnList;
    public prefab_CardColumn prefab_column;

    readonly List<prefab_CardColumn> columns = new List<prefab_CardColumn>();

    public void Draw(scr_Canvas_CardCombat board, CardScreen s)
    {
        title.Show(s.FieldTitle);
        info.Show(BoardCanvasUtility.Paint(s.FieldInfo, "dim"));
        for (int i = 0; i < s.Columns.Count; i++) BoardCanvasUtility.Item(columns, i, prefab_column, columnList).Draw(board, s.Columns[i]);
        BoardCanvasUtility.Trim(columns, s.Columns.Count);
    }
}
