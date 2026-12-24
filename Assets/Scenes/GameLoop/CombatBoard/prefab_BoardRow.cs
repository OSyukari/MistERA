using System.Collections.Generic;
using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One action in the action order. The open row compares both sides and shows why it hits or misses</summary>
public class prefab_BoardRow : MonoBehaviour
{
    public scr_BoardClickArea click;
    public Image background;
    public UIOutline outline;
    public scr_HoverableText speed, owner, action, result, messages, compareNotes;
    public RectTransform compareBox, lineList;
    public prefab_BoardCompareLine prefab_line;
    public Color allyColor, enemyColor;

    readonly List<prefab_BoardCompareLine> lines = new List<prefab_BoardCompareLine>();
    public string Command { get; private set; }

    public void Draw(scr_Canvas_BoardCombat board, UiRow r)
    {
        Command = r.Command;
        click.Set(board, r.Command);
        background.color = r.Ally ? allyColor : enemyColor;
        outline.Display = r.Hot;
        speed.Show(BoardCanvasUtility.Paint(r.Speed, r.Lost || r.Unknown ? "dim" : "late"), r.SpeedTip);
        owner.Show($"<b>{r.Owner}</b>");
        action.Show(BoardCanvasUtility.WithNotes(r.Text, r.Notes), BoardCanvasUtility.Tips(r.Notes));
        result.Show(BoardCanvasUtility.Paint(r.ResultText, r.Result));
        messages.Show(BoardCanvasUtility.Paint(string.Join("\n", r.Messages), "dim"));

        var c = r.Compare;
        compareBox.gameObject.SetActive(c != null);
        if (c == null) return;
        for (int i = 0; i < c.Lines.Count; i++) BoardCanvasUtility.Item(lines, i, prefab_line, lineList).Draw(c.Lines[i]);
        BoardCanvasUtility.Trim(lines, c.Lines.Count);
        lineList.gameObject.SetActive(c.Lines.Count > 0);
        compareNotes.Show(string.Join("\n", c.Notes));
    }
}
