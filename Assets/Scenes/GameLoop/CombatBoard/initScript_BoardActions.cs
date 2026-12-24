using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

/// <summary>Everything the selected character can do: basic actions, one card per weapon, moves, or where to hit while in a grapple</summary>
public class initScript_BoardActions : MonoBehaviour
{
    public scr_HoverableText basicTitle, moveTitle, freeMoveTitle, partTitle;
    public scr_SelectableText btn_close, btn_clear;
    public RectTransform basicGrid, weaponList, moveGrid, freeMoveRow, partGrid;
    public prefab_BoardOption prefab_option;
    public prefab_BoardWeapon prefab_weapon;

    readonly List<prefab_BoardOption> basic = new List<prefab_BoardOption>(), moves = new List<prefab_BoardOption>();
    readonly List<prefab_BoardWeapon> weapons = new List<prefab_BoardWeapon>();
    readonly List<scr_SelectableText> freeMoves = new List<scr_SelectableText>(), parts = new List<scr_SelectableText>();

    public RectTransform Self { get { return (RectTransform)transform; } }

    public void Draw(scr_Canvas_BoardCombat board, UiMenu m)
    {
        board.Show(btn_close, m.Close);
        board.Show(btn_clear, m.Clear);
        basicTitle.Show(m.BasicTitle);
        prefab_BoardOption.DrawList(board, m.Basic, basic, prefab_option, basicGrid);

        for (int i = 0; i < m.Weapons.Count; i++) BoardCanvasUtility.Item(weapons, i, prefab_weapon, weaponList).Draw(board, m.Weapons[i], prefab_option);
        BoardCanvasUtility.Trim(weapons, m.Weapons.Count);
        weaponList.gameObject.SetActive(m.Weapons.Count > 0);

        bool grapple = m.Parts.Count > 0;
        moveGrid.gameObject.SetActive(!grapple);
        freeMoveRow.gameObject.SetActive(!grapple);
        partGrid.gameObject.SetActive(grapple);
        moveTitle.Show(grapple ? "" : m.MoveTitle);
        freeMoveTitle.Show(grapple ? "" : $"{m.FreeMoveTitle} <size=85%>{BoardCanvasUtility.Paint(m.FreeMoveHint, "dim")}</size>");
        partTitle.Show(grapple ? m.PartTitle : "", m.PartTip);
        prefab_BoardOption.DrawList(board, m.Moves, moves, prefab_option, moveGrid);
        Buttons(board, m.FreeMoves, freeMoves, freeMoveRow);
        Buttons(board, m.Parts, parts, partGrid);
    }
    static void Buttons(scr_Canvas_BoardCombat board, List<UiButton> list, List<scr_SelectableText> items, RectTransform parent)
    {
        for (int i = 0; i < list.Count; i++) board.Show(BoardCanvasUtility.Item(items, i, board.LinkButton, parent), list[i]);
        BoardCanvasUtility.Trim(items, list.Count);
    }
}
