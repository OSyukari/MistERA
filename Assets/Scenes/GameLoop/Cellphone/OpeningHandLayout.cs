using UnityEngine;
using UnityEngine.UI;

// Main decks fill each row. The hand, Extra and Side retain their single overlapping strip.
public sealed class OpeningHandLayout : LayoutGroup
{
    [SerializeField, Min(0)] private float cardAspect;
    [SerializeField, Range(0, 1)] private float overlap;

    [SerializeField, Min(1)] private int rows = 1;

    [SerializeField, Min(0)] private int minimumColumns;
    [SerializeField, Min(1)] private int maximumColumns = 1;

    private RectTransform foreground;
    private int originalIndex, layoutIndex;
    private bool restorePending;

    public override void CalculateLayoutInputHorizontal()
    {
        // OnEnable is still inside hierarchy activation. Restore before the first
        // layout pass collects the children, once the preview is active again.
        if (restorePending && gameObject.activeInHierarchy) Restore(foreground);
        base.CalculateLayoutInputHorizontal();
        // Draw the hovered tile last, but keep the original order for positioning.
        if (foreground == null || !rectChildren.Remove(foreground)) return;
        rectChildren.Insert(Mathf.Min(layoutIndex, rectChildren.Count), foreground);
    }

    public override void CalculateLayoutInputVertical() { }

    // Return the neighbor that still owns the covered part of this tile for hit testing.
    public RectTransform Reveal(RectTransform tile)
    {
        if (!gameObject.activeInHierarchy) return null;
        Restore(foreground);
        int index = rectChildren.IndexOf(tile);
        if (index < 0 || index + 1 == rectChildren.Count) return null;
        var next = rectChildren[index + 1];
        var bounds = tile.rect;
        bounds.position += tile.anchoredPosition;
        var neighbor = next.rect;
        neighbor.position += next.anchoredPosition;
        if (!bounds.Overlaps(neighbor)) return null;
        foreground = tile;
        originalIndex = tile.GetSiblingIndex();
        layoutIndex = index;
        tile.SetAsLastSibling();
        return next;
    }

    public void Restore(RectTransform tile)
    {
        if (foreground != tile) return;
        // CardPointer.OnDisable can report pointer exit during parent teardown.
        // Unity forbids sibling changes until the hierarchy transition finishes.
        restorePending = tile != null && !gameObject.activeInHierarchy;
        if (restorePending) return;
        foreground = null;
        if (tile != null && tile.parent == transform) tile.SetSiblingIndex(originalIndex);
    }

    private int RowCount => minimumColumns == 0 ? rows :
        Mathf.Max(rows, 1 + (rectChildren.Count - 1) / maximumColumns);

    private float CardHeight => Mathf.Max(0, Mathf.Min((rectTransform.rect.height - padding.vertical) / RowCount,
        (rectTransform.rect.width - padding.horizontal) / Mathf.Max(cardAspect, Mathf.Epsilon)));

    public override void SetLayoutHorizontal() => Arrange(0);
    public override void SetLayoutVertical() => Arrange(1);

    private void Arrange(int axis)
    {
        int count = rectChildren.Count;
        if (count == 0) return;
        int rowCount = RowCount;
        float height = CardHeight;
        float width = height * cardAspect;
        float room = Mathf.Max(0, rectTransform.rect.width - padding.horizontal - width);
        float top = GetStartOffset(1, height * rowCount);
        bool strip = minimumColumns == 0;
        bool balance = !strip && count > rows * minimumColumns;
        int index = 0;
        for (int row = 0; index < count; row++)
        {
            int length = strip ? count : balance
                ? count / rowCount + (row < count % rowCount ? 1 : 0)
                : Mathf.Min(minimumColumns, count - index);
            int slots = Mathf.Max(minimumColumns, length);
            float step = slots > 1 ? room / (slots - 1) : 0;
            if (strip) step = Mathf.Min(width * (1 - overlap), step);
            float left = GetStartOffset(0, width + (slots - 1) * step);
            for (int column = 0; column < length; ++column, ++index)
            {
                if (axis == 0) SetChildAlongAxis(rectChildren[index], 0, left + column * step, width);
                else SetChildAlongAxis(rectChildren[index], 1, top + row * height, height);
            }
        }
    }

}
