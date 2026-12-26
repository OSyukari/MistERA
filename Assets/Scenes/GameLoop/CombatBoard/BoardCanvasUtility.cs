using System.Collections.Generic;
using System.Text;
using CombatBoard;
using UnityEngine;
using UnityEngine.UI;

/// <summary>What every part of the combat canvas uses: reused list items and the colors that go with the kinds of a BoardScreen</summary>
public static class BoardCanvasUtility
{
    /// <summary>
    /// Item number i of a list. Items are kept and filled again instead of being replaced, so nothing under the pointer is swapped out.
    /// Call Trim once all items are filled
    /// </summary>
    public static T Item<T>(List<T> items, int i, T prefab, RectTransform parent) where T : Component
    {
        while (items.Count <= i)
        {
            var made = Object.Instantiate(prefab);
            made.transform.SetParent(parent, false);
            items.Add(made);
        }
        if (!items[i].gameObject.activeSelf) items[i].gameObject.SetActive(true);
        return items[i];
    }
    public static void Trim<T>(List<T> items, int used) where T : Component
    {
        for (int i = used; i < items.Count; i++) if (items[i].gameObject.activeSelf) items[i].gameObject.SetActive(false);
    }

    /// <summary>Kinds of UiNote, results of actions and states of comparisons and weapons. The same colors as on the web page</summary>
    static readonly Dictionary<string, string> colors = new Dictionary<string, string>
    {
        { "warn", "#ffb27a" }, { "late", "#9fd0ff" }, { "charge", "#ffc27a" }, { "dim", "#b3b6be" }, { "exec", "#ff8a8a" }, { "cover", "#a9d8a0" }, { "grapple", "#ffd9a0" },
        { "Hit", "#86dba0" }, { "Miss", "#ff9f80" }, { "Success", "#93cdf0" }, { "Failure", "#b3b6be" }, { "Blocked", "#b3b6be" }, { "Unknown", "#b3b6be" },
        { "good", "#86dba0" }, { "bad", "#ff9f80" }, { "off", "#b3b6be60" }, { "gold", "#f5c451" },
        { "held", "#8a8f9a" }, { "stowed", "#8a8f9a" }, { "dropped", "#ffb27a" }, { "empty", "#8a8f9a" },
        // card combat: results and kinds of cards
        { "Clash", "#f5c451" }, { "kind_H", "#6fb7e8" }, { "kind_V", "#e8a05f" }, { "kind_T", "#c9a5f0" }, { "kind_M", "#8fd19a" }, { "kind_C", "#e8d06f" }, { "kind_G", "#e8d06f" }, { "kind_P", "#e8d06f" },
        { "kind_R", "#b3b6be" }, { "kind_A", "#b3b6be" }, { "kind_W", "#b3b6be" }
    };
    public static string Paint(string text, string kind)
    {
        return text != "" && kind != "" && colors.TryGetValue(kind, out string color) ? $"<color={color}>{text}</color>" : text;
    }

    static readonly StringBuilder line = new StringBuilder();
    /// <summary>A text with its notes behind it</summary>
    public static string WithNotes(string text, List<UiNote> notes)
    {
        if (notes.Count == 0) return text;
        line.Clear();
        line.Append(text);
        foreach (var n in notes)
        {
            if (line.Length > 0) line.Append(" ");
            line.Append(Paint("· " + n.Text, n.Kind));
        }
        return line.ToString();
    }
    /// <summary>What the notes mean, one per line</summary>
    public static string Tips(List<UiNote> notes)
    {
        line.Clear();
        foreach (var n in notes)
        {
            if (line.Length > 0) line.Append("\n");
            line.Append(n.Tip != "" ? $"{n.Text}: {n.Tip}" : n.Text);
        }
        return line.ToString();
    }

    public static void Show(this scr_HoverableText label, string text, string tip = "")
    {
        if (label.gameObject.activeSelf != (text != "")) label.gameObject.SetActive(text != "");
        if (text == "") return;
        label.SetText(text);
        label.SetExternalTooltip(tip);
    }

    /// <summary>Scroll so that this is in the middle. height = with what belongs to it below</summary>
    public static void Centre(ScrollRect scroll, RectTransform item, float extraHeight = 0)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        var area = item.rect;
        float top = -scroll.content.InverseTransformPoint(item.TransformPoint(new Vector3(0, area.yMax))).y, view = scroll.viewport.rect.height;
        float free = Mathf.Max(0, scroll.content.rect.height - view);
        scroll.velocity = Vector2.zero;
        scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, Mathf.Clamp(top - Mathf.Max(2, (view - area.height - extraHeight) / 2), 0, free));
    }
}
