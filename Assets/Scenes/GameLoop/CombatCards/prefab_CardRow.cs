using System.Collections.Generic;
using CardCombat;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One action in the timeline, or something that happened. Compares both sides while the pointer is on the target</summary>
public class prefab_CardRow : MonoBehaviour
{
    public Image background;
    public UIOutline outline;
    /// <summary>Speed, who, what and result. Hidden for something that is nobody's action</summary>
    public RectTransform line;
    public scr_HoverableText speed, owner, action, result, messages;
    public RectTransform compareBox;
    public prefab_CardCompare prefab_compare;
    public Color allyColor, enemyColor, systemColor;

    readonly List<prefab_CardCompare> compares = new List<prefab_CardCompare>();
    /// <summary>Changes when it stands for something else</summary>
    public string Key { get; private set; }

    public void Draw(CardUiRow r)
    {
        Key = r.Owner + r.Text;
        background.color = r.System ? systemColor : r.Ally ? allyColor : enemyColor;
        outline.Display = r.Hot;
        line.gameObject.SetActive(!r.System);
        speed.Show(BoardCanvasUtility.Paint(r.Speed, "late"));
        owner.Show($"<b>{r.Owner}</b>");
        action.Show(r.System ? "" : r.Text);
        result.Show(BoardCanvasUtility.Paint(r.ResultText, r.Result));
        messages.Show(BoardCanvasUtility.Paint(r.System ? r.Text : string.Join("\n", r.Messages), "dim"));
        compareBox.gameObject.SetActive(r.Compare != null);
        if (r.Compare != null) BoardCanvasUtility.Item(compares, 0, prefab_compare, compareBox).Draw(r.Compare);
    }
}
