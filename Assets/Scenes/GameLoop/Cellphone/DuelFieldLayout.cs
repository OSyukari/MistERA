using UnityEngine;
using UnityEngine.UI;

// Each field stays an independent button. Wrap at button boundaries, allowing
// a single long localized name to wrap inside the available width.
public sealed class DuelFieldLayout : LayoutGroup
{
    [SerializeField] private Vector2 spacing;

    public override void CalculateLayoutInputHorizontal()
    {
        base.CalculateLayoutInputHorizontal();
        float width = padding.horizontal;
        foreach (var child in rectChildren) width += LayoutUtility.GetPreferredWidth(child);
        width += Mathf.Max(0, rectChildren.Count - 1) * spacing.x;
        SetLayoutInputForAxis(padding.horizontal, width, 1, 0);
    }

    public override void SetLayoutHorizontal()
    {
        float available = Mathf.Max(0, rectTransform.rect.width - padding.horizontal);
        float x = 0;
        foreach (var child in rectChildren)
        {
            float width = Mathf.Min(available, LayoutUtility.GetPreferredWidth(child));
            if (x + width > available) x = 0;
            SetChildAlongAxis(child, 0, padding.left + x, width);
            x += width + spacing.x;
        }
    }

    public override void CalculateLayoutInputVertical()
    {
        float height = ArrangeRows(false);
        SetLayoutInputForAxis(height, height, 0, 1);
    }

    public override void SetLayoutVertical() => ArrangeRows(true);

    private float ArrangeRows(bool position)
    {
        float y = padding.top, rowHeight = 0;
        foreach (var child in rectChildren)
        {
            if (rowHeight > 0 && Mathf.Approximately(child.anchoredPosition.x - child.pivot.x * child.rect.width, padding.left))
            {
                y += rowHeight + spacing.y;
                rowHeight = 0;
            }
            float height = LayoutUtility.GetPreferredHeight(child);
            if (position) SetChildAlongAxis(child, 1, y, height);
            rowHeight = Mathf.Max(rowHeight, height);
        }
        return y + rowHeight + padding.bottom;
    }
}
