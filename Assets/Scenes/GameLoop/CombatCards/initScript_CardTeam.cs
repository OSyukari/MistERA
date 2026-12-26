using System.Collections.Generic;
using CardCombat;
using UnityEngine;

/// <summary>The character panels of one side</summary>
public class initScript_CardTeam : MonoBehaviour
{
    public scr_HoverableText title;
    public RectTransform fighterList;
    public prefab_CardFighter prefab_fighter;

    readonly List<prefab_CardFighter> fighters = new List<prefab_CardFighter>();

    public void Draw(scr_Canvas_CardCombat board, string titleText, List<CardUiFighter> list)
    {
        title.Show(titleText);
        for (int i = 0; i < list.Count; i++) BoardCanvasUtility.Item(fighters, i, prefab_fighter, fighterList).Draw(board, list[i]);
        BoardCanvasUtility.Trim(fighters, list.Count);
    }
}
