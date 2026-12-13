using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

// Only multi-page inheritance rows intercept the wheel. The surrounding list
// still scrolls over short rows, blank space and at either end of the pages.
public sealed class InheritanceTooltip : MonoBehaviour, IScrollHandler
{
    private scr_HoverableText hover;
    private List<string> pages;
    private int index;

    private System.Action<string> setTooltip;

    public static void Bind(scr_HoverableText target, List<string> lines, System.Action<string> setTooltip = null)
    {
        if (setTooltip == null) setTooltip = target.SetExternalTooltip;
        // The shared popup is capped at 40% of screen width and flips above/below the pointer.
        float scale = Mathf.Max(1f, target.GetComponentInParent<Canvas>().scaleFactor);
        int columns = Mathf.Clamp((int)(Screen.width * .36f / (14 * scale)), 12, 48);
        int rows = Mathf.Clamp((int)(Screen.height * .4f / (20 * scale)) - 2, 3, 14);
        var parts = Paginate(lines, columns, rows);
        var pager = target.GetComponent<InheritanceTooltip>();
        if (parts.Count == 1)
        {
            if (pager != null) pager.enabled = false;
            setTooltip(parts[0]);
            return;
        }
        if (pager == null) pager = target.gameObject.AddComponent<InheritanceTooltip>();
        pager.enabled = true;
        pager.hover = target;
        pager.setTooltip = setTooltip;
        pager.pages = parts;
        pager.SetPage(0);
    }

    internal static List<string> Paginate(List<string> lines, int columns, int rows)
    {
        var result = new List<string>();
        var page = new StringBuilder();
        int used = 0;
        foreach (string entry in lines)
        {
            foreach (string line in entry.Split('\n'))
            {
                for (int start = 0; start < line.Length;)
                {
                    int length = Mathf.Min(columns * rows, line.Length - start);
                    if (start + length < line.Length && char.IsHighSurrogate(line[start + length - 1])) length--;
                    int cost = (length + columns - 1) / columns;
                    if (used + cost > rows)
                    {
                        result.Add(page.ToString());
                        page.Clear();
                        used = 0;
                    }
                    if (used > 0) page.Append('\n');
                    page.Append(line, start, length);
                    used += cost;
                    start += length;
                }
            }
        }
        if (page.Length > 0 || result.Count == 0) result.Add(page.ToString());
        return result;
    }

    private void SetPage(int value)
    {
        index = value;
        setTooltip(pages[index] + "\n" +
            CampaignInheritance.Text("Mouse wheel", "滚轮翻页") + $"  {index + 1}/{pages.Count}");
    }

    public void OnScroll(PointerEventData data)
    {
        int next = index - System.Math.Sign(data.scrollDelta.y);
        if (next < 0 || next >= pages.Count || next == index ||
            (!hover.UseButtonBounds && TMP_TextUtilities.FindIntersectingLink(hover.GetComponent<TextMeshProUGUI>(),
                data.position, data.enterEventCamera) < 0))
        {
            ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, data, ExecuteEvents.scrollHandler);
            return;
        }
        SetPage(next);
        // Read the newly selected page even when the pointer hasn't moved.
        hover.DismissTooltip();
        hover.OnPointerMove(data);
        data.Use();
    }
}
