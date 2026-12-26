using System.Collections.Generic;
using CardCombat;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The middle column: the steps to come in the order things happen, then the ones already played</summary>
public class initScript_CardTimeline : MonoBehaviour
{
    public scr_HoverableText title, notice;
    public ScrollRect scroll;
    /// <summary>For the comparison of an attack that is not possible</summary>
    public RectTransform compareBox;
    public RectTransform stepList;
    public prefab_CardCompare prefab_compare;
    public prefab_CardStep prefab_step;

    readonly List<prefab_CardCompare> compares = new List<prefab_CardCompare>();
    readonly List<prefab_CardStep> steps = new List<prefab_CardStep>();
    /// <summary>What was centred last. Only once, so own scrolling is left alone</summary>
    string centred = "";

    public void Draw(scr_Canvas_CardCombat board, CardScreen s)
    {
        title.Show(s.TitleOrder);
        notice.Show(BoardCanvasUtility.Paint(s.Notice, "gold"));
        compareBox.gameObject.SetActive(s.Compare != null);
        if (s.Compare != null) BoardCanvasUtility.Item(compares, 0, prefab_compare, compareBox).Draw(s.Compare);

        prefab_CardRow hot = null;
        for (int i = 0; i < s.Steps.Count; i++)
        {
            var found = BoardCanvasUtility.Item(steps, i, prefab_step, stepList).Draw(board, s.Steps[i]);
            if (found != null) hot = found;
        }
        BoardCanvasUtility.Trim(steps, s.Steps.Count);

        string key = hot != null ? hot.Key : s.Compare != null ? s.Compare.Title : "";
        if (key == centred) return;
        centred = key;
        if (hot != null) BoardCanvasUtility.Centre(scroll, (RectTransform)hot.transform);
        else if (s.Compare != null) BoardCanvasUtility.Centre(scroll, compareBox);
    }
}
