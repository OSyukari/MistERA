using System.Collections.Generic;
using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The character panels of one side. On the player's side the menu of the selected character opens below their panel</summary>
public class initScript_BoardTeam : MonoBehaviour
{
    public scr_HoverableText title;
    public ScrollRect scroll;
    public RectTransform actorList;
    public prefab_BoardActor prefab_actor;
    /// <summary>Only on the player's side</summary>
    public initScript_BoardActions actions;

    readonly List<prefab_BoardActor> actors = new List<prefab_BoardActor>();
    int opened = -1;
    public void Restart() { opened = -1; }

    public void Draw(scr_Canvas_BoardCombat board, string titleText, List<UiActor> list)
    {
        title.Show(titleText);
        int open = -1;
        for (int i = 0; i < list.Count; i++)
        {
            BoardCanvasUtility.Item(actors, i, prefab_actor, actorList).Draw(board, list[i]);
            if (list[i].Menu != null) open = i;
        }
        BoardCanvasUtility.Trim(actors, list.Count);
        if (actions == null) return;

        actions.gameObject.SetActive(open >= 0);
        if (open >= 0)
        {
            actions.Self.SetAsLastSibling(); // so that the panels alone decide the place it gets
            actions.Self.SetSiblingIndex(actors[open].transform.GetSiblingIndex() + 1);
            actions.Draw(board, list[open].Menu);
        }
        // centre what was opened, but only when that changed, so own scrolling is left alone
        int now = open >= 0 ? list[open].Id : -1;
        if (now == opened) return;
        opened = now;
        if (open < 0) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        BoardCanvasUtility.Centre(scroll, (RectTransform)actors[open].transform, actions.Self.rect.height);
    }
}
