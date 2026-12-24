using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

/// <summary>An action that can be put into the selected slot, with its speed and a button that puts it into every open slot</summary>
public class prefab_BoardOption : MonoBehaviour
{
    /// <summary>Hidden for a move this character does not have, so the others keep their side of the grid</summary>
    public CanvasGroup group;
    public scr_SelectableText btn_action, btn_fill;
    public prefab_BoardDelay delay;

    public void Draw(scr_Canvas_BoardCombat board, UiOption o)
    {
        group.alpha = o != null ? 1 : 0;
        group.blocksRaycasts = o != null;
        if (o == null) return;
        var b = o.Button;
        string text = o.Push && b.Enabled ? BoardCanvasUtility.Paint(b.Text, "gold") : b.Text;
        if (o.Key < 10) text = $"<size=75%>{BoardCanvasUtility.Paint(o.Key.ToString(), "dim")}</size> {text}";
        string fill = b.Command.StartsWith("act:") ? "fill" + b.Command.Substring(3) : "";
        board.Show(btn_action, b, text, fill);
        var speed = o.Speed == "" ? null : new UiButton { Command = b.Command, Tip = o.SpeedTip, Enabled = b.Enabled, Warn = o.SpeedWarn, Text = o.SpeedLate && !o.SpeedWarn ? $"<u>{o.Speed}</u>" : o.Speed };
        delay.Draw(board, o.Earlier, speed, o.Later);
        board.Show(btn_fill, o.Fill);
    }

    public static void DrawList(scr_Canvas_BoardCombat board, List<UiOption> list, List<prefab_BoardOption> items, prefab_BoardOption prefab, RectTransform parent)
    {
        for (int i = 0; i < list.Count; i++) BoardCanvasUtility.Item(items, i, prefab, parent).Draw(board, list[i]);
        BoardCanvasUtility.Trim(items, list.Count);
    }
}
