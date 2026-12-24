using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A character on the battlefield</summary>
public class prefab_BoardToken : MonoBehaviour
{
    public scr_BoardClickArea click;
    public CanvasGroup group;
    public Image background;
    public UIOutline outline;
    public prefab_BoardFace face;
    /// <summary>Dark strips behind the marks, so they can be read on any portrait</summary>
    public RectTransform topBar, bottomBar;
    /// <summary>marks: in cover, left alone, grapple or move. evasion at the lower left, number of enemies that share a name at the lower right</summary>
    public scr_HoverableText marks, evasion, number;
    public Color allyColor, enemyColor, unknownColor, selectedColor, targetColor;

    public void Draw(scr_Canvas_BoardCombat board, UiToken t)
    {
        click.Set(board, t.Ghost ? "" : t.Command, t.Name);
        group.alpha = t.Down ? 0.25f : t.Ghost ? 0.5f : 1;
        group.blocksRaycasts = !t.Ghost;
        background.color = t.Unknown ? unknownColor : t.Ally ? allyColor : enemyColor;
        outline.Display = t.Selected || t.Targeted;
        outline.color = t.Selected ? selectedColor : targetColor;
        face.Draw(t.Unknown ? null : board.Character(t.Id), t.Unknown ? "?" : t.Letter);

        string top = (t.Cover ? BoardCanvasUtility.Paint("■", "cover") : "") + (t.Alone ? BoardCanvasUtility.Paint("!", "warn") : "");
        if (t.Move != 0) top += BoardCanvasUtility.Paint($"{(t.Lean < 0 ? "◀" : "")}{t.Move}{(t.Lean > 0 ? "▶" : "")}", "gold");
        else if (t.InGrapple) top += BoardCanvasUtility.Paint(t.Pinned ? "▼" : "◆", "grapple");
        string left = t.Evasion != 0 ? BoardCanvasUtility.Paint(t.Evasion.ToString(), "late") : "", right = t.Unknown ? "" : NumberOf(t.Name);
        topBar.gameObject.SetActive(top != "");
        bottomBar.gameObject.SetActive(left != "" || right != "");
        marks.Show(top);
        evasion.Show(left);
        number.Show(right);
    }
    static string NumberOf(string name)
    {
        int space = name.LastIndexOf(' ');
        return space >= 0 && int.TryParse(name.Substring(space + 1), out _) ? name.Substring(space + 1) : "";
    }
}
