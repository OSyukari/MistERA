using CombatBoard;
using UnityEngine;

/// <summary>One line of a comparison: attacker, verdict, defender</summary>
public class prefab_BoardCompareLine : MonoBehaviour
{
    public scr_HoverableText left, verdict, right;

    public void Draw(UiCompareLine l)
    {
        // an empty side keeps its place, so nothing here is hidden by Show
        left.SetText(Side(l.Left, l.LeftNote, l.State));
        verdict.SetText(BoardCanvasUtility.Paint(l.Verdict, l.State));
        right.SetText(Side(l.Right, l.RightNote, l.State));
    }
    static string Side(string text, string note, string state)
    {
        if (note != "") text += $"\n<size=85%>{BoardCanvasUtility.Paint(note, state == "off" ? "" : "dim")}</size>";
        return state == "off" || state == "exec" ? BoardCanvasUtility.Paint(text, state) : text;
    }
}
