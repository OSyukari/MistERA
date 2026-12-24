using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One planned or played action in a character panel</summary>
public class prefab_BoardSlot : MonoBehaviour
{
    public Image background;
    public scr_SelectableText btn_slot;
    public prefab_BoardDelay delay;
    public Color normalColor, selectedColor;

    /// <summary>panelCommand: what a click on the panel does, for slots that have no command</summary>
    public void Draw(scr_Canvas_BoardCombat board, UiSlot s, string panelCommand)
    {
        background.color = s.Selected ? selectedColor : normalColor;
        string text = BoardCanvasUtility.WithNotes(s.Ghost ? $"<i>{BoardCanvasUtility.Paint(s.Text, "gold")}</i>" : s.Text, s.Notes);
        if (s.ResultText != "") text += "  " + BoardCanvasUtility.Paint(s.ResultText, s.Result);
        bool own = s.Command != "";
        board.Show(btn_slot, new UiButton { Command = own ? s.Command : panelCommand, Tip = s.Tip, Enabled = s.Enabled || !own }, $"{s.Label}: {text}", own ? "clear" + s.Command.Substring(4) : "");
        delay.Draw(board, s.Earlier, null, s.Later);
    }
}
