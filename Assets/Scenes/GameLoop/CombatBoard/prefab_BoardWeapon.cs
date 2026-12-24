using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

/// <summary>One weapon of the selected character: where it is, taking or stowing it, and its attacks</summary>
public class prefab_BoardWeapon : MonoBehaviour
{
    public scr_HoverableText weaponName;
    public RectTransform controlRow, optionGrid;

    readonly List<scr_SelectableText> controls = new List<scr_SelectableText>();
    readonly List<prefab_BoardOption> options = new List<prefab_BoardOption>();

    public void Draw(scr_Canvas_BoardCombat board, UiWeapon w, prefab_BoardOption prefab_option)
    {
        weaponName.Show($"{w.Name} <size=85%>{BoardCanvasUtility.Paint(w.StateText, w.State == "ready" || w.State == "start" ? "dim" : w.State)}</size>", w.StateTip);
        for (int i = 0; i < w.Controls.Count; i++) board.Show(BoardCanvasUtility.Item(controls, i, board.LinkButton, controlRow), w.Controls[i]);
        BoardCanvasUtility.Trim(controls, w.Controls.Count);
        controlRow.gameObject.SetActive(w.Controls.Count > 0);
        optionGrid.gameObject.SetActive(w.Options.Count > 0);
        prefab_BoardOption.DrawList(board, w.Options, options, prefab_option, optionGrid);
    }
}
