using System.Collections.Generic;
using CardCombat;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One column of the battlefield: allies above, enemies below</summary>
public class prefab_CardColumn : MonoBehaviour
{
    public scr_CardClickArea click;
    public UIOutline outline;
    public scr_HoverableText columnName, note;
    public GridLayoutGroup allyGrid, enemyGrid;
    public prefab_CardToken prefab_token;
    /// <summary>Height for all rows of characters together, and the most a single one gets</summary>
    public float height = 88, rowHeight = 26;

    readonly List<prefab_CardToken> allies = new List<prefab_CardToken>(), enemies = new List<prefab_CardToken>();

    public void Draw(scr_Canvas_CardCombat board, CardUiColumn c)
    {
        click.Set(board, c.Command);
        outline.Display = c.Command != "";
        columnName.Show(BoardCanvasUtility.Paint(c.Name, "dim"));
        note.Show(BoardCanvasUtility.Paint(c.Note, "good"));

        int own = 0, other = 0;
        foreach (var t in c.Tokens)
        {
            if (t.Ally) BoardCanvasUtility.Item(allies, own++, prefab_token, (RectTransform)allyGrid.transform).Draw(t);
            else BoardCanvasUtility.Item(enemies, other++, prefab_token, (RectTransform)enemyGrid.transform).Draw(t);
        }
        BoardCanvasUtility.Trim(allies, own);
        BoardCanvasUtility.Trim(enemies, other);
        int rows = Mathf.CeilToInt(own / (float)allyGrid.constraintCount) + Mathf.CeilToInt(other / (float)enemyGrid.constraintCount);
        float size = Mathf.Min(rowHeight, height / Mathf.Max(1, rows) - allyGrid.spacing.y);
        allyGrid.cellSize = enemyGrid.cellSize = new Vector2(allyGrid.cellSize.x, size);
    }
}
