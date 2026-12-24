using System.Collections.Generic;
using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One column of the battlefield: allies above, enemies below, terrain and weapons on the ground</summary>
public class prefab_BoardColumn : MonoBehaviour
{
    public scr_BoardClickArea click;
    public Image background;
    public UIOutline outline;
    public scr_HoverableText columnName, note, ground;
    public GridLayoutGroup allyGrid, enemyGrid;
    public prefab_BoardToken prefab_token;
    public Color normalColor, rangeColor, darkColor, darkRangeColor, blindColor;

    /// <summary>Space inside the box at the left and right</summary>
    const float Border = 16;
    static readonly int[] sizes = { 42, 36, 30, 25, 20, 16 };
    readonly List<prefab_BoardToken> allies = new List<prefab_BoardToken>(), enemies = new List<prefab_BoardToken>();

    public void Draw(scr_Canvas_BoardCombat board, UiColumn c, float width)
    {
        click.Set(board, c.Command);
        background.color = c.Blind ? blindColor : c.Dark ? c.InRange ? darkRangeColor : darkColor : c.InRange ? rangeColor : normalColor;
        outline.Display = c.Command != "";
        columnName.Show(BoardCanvasUtility.WithNotes($"<b>{c.Name}</b>", c.Terrain), BoardCanvasUtility.Tips(c.Terrain));
        note.Show(BoardCanvasUtility.Paint(c.Note, "dim"));
        ground.Show(string.Join(" · ", c.Ground));

        int own = 0, other = 0;
        foreach (var t in c.Tokens) if (t.Ally) own++; else other++;
        float size = SizeFor(own, other, width - Border, allyGrid.spacing.x);
        allyGrid.cellSize = enemyGrid.cellSize = new Vector2(size, size);
        own = other = 0;
        for (int lean = -1; lean <= 1; lean++) foreach (var t in c.Tokens) // whoever moves left stands at the left
        {
            if ((t.Ghost ? 0 : t.Lean) != lean) continue;
            if (t.Ally) BoardCanvasUtility.Item(allies, own++, prefab_token, (RectTransform)allyGrid.transform).Draw(board, t);
            else BoardCanvasUtility.Item(enemies, other++, prefab_token, (RectTransform)enemyGrid.transform).Draw(board, t);
        }
        BoardCanvasUtility.Trim(allies, own);
        BoardCanvasUtility.Trim(enemies, other);
    }
    /// <summary>The largest size with which everyone fits, in at most two rows of the large ones</summary>
    static float SizeFor(int allies, int enemies, float width, float gap)
    {
        const float height = 84;
        foreach (int size in sizes)
        {
            int perRow = Mathf.Max(1, Mathf.FloorToInt((width + gap) / (size + gap)));
            if ((Mathf.CeilToInt(allies / (float)perRow) + Mathf.CeilToInt(enemies / (float)perRow)) * (size + gap) <= height) return size;
        }
        return sizes[sizes.Length - 1];
    }
}
