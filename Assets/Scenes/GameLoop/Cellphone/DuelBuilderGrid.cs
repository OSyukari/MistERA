using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Card = CardsDB.CardInfo;

public partial class scr_panel_Cellphone
{
    private RectTransform gridViewport, gridContent;
    private GridLayoutGroup gridLayout;
    private List<Card> gridCards;
    private bool gridEditable, gridDirty;
    private int gridFirst, gridColumns, gridRows;
    private Vector2 gridSize;
    private float gridOffset;

    private void BindBuilderGrid(List<Card> cards, bool editable, bool resetScroll)
    {
        if (gridContent == null)
        {
            gridViewport = (RectTransform)Zone("CatalogPane");
            gridContent = (RectTransform)Zone("Catalog");
            // The prefab supplies the geometry. Its children represent only a window
            // of the results, so their preferred height cannot size the scroll area.
            gridLayout = gridContent.GetComponent<GridLayoutGroup>();
            gridLayout.enabled = false;
            gridContent.GetComponent<ContentSizeFitter>().enabled = false;
        }
        if (resetScroll)
        {
            // Stop inertia without resolving the project's shadowed ScrollRect type.
            var scroll = gridViewport.GetComponent<IScrollHandler>() as Behaviour;
            if (scroll != null && scroll.isActiveAndEnabled)
            {
                scroll.enabled = false;
                scroll.enabled = true;
            }
            gridContent.anchoredPosition = Vector2.zero;
        }
        gridCards = cards;
        gridEditable = editable;
        gridDirty = true;
        UpdateBuilderGrid();
    }

    private void ReleaseBuilderGrid()
    {
        gridContent = gridViewport = null;
        gridLayout = null;
        gridCards = null;
        gridFirst = gridColumns = gridRows = 0;
    }

    private void UpdateBuilderGrid()
    {
        if (gridContent == null || !gridContent.gameObject.activeInHierarchy) return;
        Vector2 size = gridViewport.rect.size;
        float offset = gridContent.anchoredPosition.y;
        if (size.x <= 0 || size.y <= 0 || (!gridDirty && size == gridSize && offset == gridOffset)) return;

        Vector2 cell = gridLayout.cellSize;
        Vector2 step = cell + gridLayout.spacing;
        RectOffset padding = gridLayout.padding;
        int columns = Mathf.Max(1, Mathf.FloorToInt((size.x - padding.horizontal + gridLayout.spacing.x) / step.x));
        int totalRows = (gridCards.Count + columns - 1) / columns;
        if (gridDirty || size != gridSize)
        {
            float height = padding.vertical + Mathf.Max(0, totalRows * step.y - gridLayout.spacing.y);
            gridContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            offset = Mathf.Clamp(offset, 0, Mathf.Max(0, height - size.y));
            gridContent.anchoredPosition = new Vector2(0, offset);
        }
        gridSize = size;
        gridOffset = offset;

        // Include a partially visible row and one spare row on either side.
        int rows = Mathf.Min(totalRows, Mathf.CeilToInt(size.y / step.y) + 3);
        int firstRow = Mathf.Clamp(Mathf.FloorToInt((offset - padding.top) / step.y) - 1, 0, totalRows - rows);
        int first = firstRow * columns;
        bool sameShape = columns == gridColumns && rows == gridRows;
        if (!gridDirty && sameShape && first == gridFirst) return;

        if (!boardStrips.TryGetValue("Catalog", out var strip))
            boardStrips.Add("Catalog", strip = new TileStrip());
        int capacity = columns * rows;
        int shift = first - gridFirst;
        if (sameShape && shift != 0 && Mathf.Abs(shift) < capacity && strip.tiles.Count >= capacity)
        {
            // Rotate references only. Overlapping rows retain their bindings,
            // including pending artwork, without changing transform siblings.
            int split = shift > 0 ? shift : capacity + shift;
            strip.tiles.Reverse(0, split);
            strip.tiles.Reverse(split, capacity - split);
            strip.tiles.Reverse(0, capacity);
        }
        gridFirst = first;
        gridColumns = columns;
        gridRows = rows;
        int end = Mathf.Min(gridCards.Count, first + capacity);
        for (int index = first; index < end; index++)
        {
            int slot = index - first;
            Card card = gridCards[index];
            if (!gridDirty && sameShape && slot < strip.tiles.Count &&
                strip.tiles[slot].root.activeSelf && strip.tiles[slot].card == card)
            {
                strip.used++;
                continue;
            }
            DrawBuilderTile("Catalog", card, gridEditable);
            var rect = (RectTransform)strip.tiles[slot].root.transform;
            rect.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Left, padding.left + index % columns * step.x, cell.x);
            rect.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, padding.top + index / columns * step.y, cell.y);
        }
        strip.Trim();
        if (!gridDirty)
        {
            // Scrolling can traverse the entire catalog without a page refresh.
            // Keep visible deck and preview sprites pinned while evicting old rows.
            artwork.BeginPage();
            foreach (var tile in boardTiles.Values)
                if (tile.card != null && tile.root.activeInHierarchy)
                    artwork.TryGetCached(tile.card.id, out _);
            if (previewCard != null) artwork.TryGetCached(previewCard.id, out _);
            artwork.Trim();
        }
        gridDirty = false;
    }
}
