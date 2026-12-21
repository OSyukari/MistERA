using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Card = CardsDB.CardInfo;

public abstract partial class scr_Menu_DuelCanvas
{
    private RectTransform gridViewport, gridContent;
    private readonly CatalogSection customGrid = new(), regularGrid = new();
    private bool gridEditable, gridDirty;
    private Vector2 gridSize;
    private float gridOffset;

    // MDPro3's OnScrollSetFreeze: art decoding pauses while the catalog scrolls fast. Slower movement ends the
    // pause at once; otherwise it lasts FreezeTime after the last fast movement.
    private const float FreezeSpeed = 200f, FreezeTime = 0.15f;
    private float gridLastY, gridFreezeUntil;

    private bool CatalogScrollFrozen()
    {
        if (gridContent == null || !gridContent.gameObject.activeInHierarchy) return false;
        float y = gridContent.anchoredPosition.y;
        float dt = Time.unscaledDeltaTime;
        float speed = dt > 0 ? Mathf.Abs(y - gridLastY) / dt : 0;
        gridLastY = y;
        if (speed >= FreezeSpeed) gridFreezeUntil = Time.unscaledTime + FreezeTime;
        else if (speed > 0) gridFreezeUntil = 0;
        return Time.unscaledTime < gridFreezeUntil;
    }

    private void BindBuilderGrid(List<Card> cards, bool editable, bool resetScroll)
    {
        if (gridContent == null)
        {
            var ed = BuilderCanvas.editorSection;
            gridViewport = ed.catalogPane;
            gridContent = ed.catalogContent;
            gridViewport.gameObject.SetActive(true);
            gridContent.gameObject.SetActive(true);
            customGrid.Bind(ed.customCatalog);
            regularGrid.Bind(ed.regularCatalog);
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
        customGrid.cards.Clear();
        regularGrid.cards.Clear();
        foreach (var card in cards)
        {
            if (card.id == DeckCatalog.PlayerCardId) customGrid.cards.Insert(0, card);
            else if (CustomCards.BaseId(card.id) != card.id) customGrid.cards.Add(card);
            else regularGrid.cards.Add(card);
        }
        gridEditable = editable;
        gridDirty = true;
        UpdateBuilderGrid();
        // A refilter's jump back to the top is not a scroll.
        gridLastY = gridContent.anchoredPosition.y;
    }

    private void ReleaseBuilderGrid()
    {
        gridContent = gridViewport = null;
        customGrid.Release();
        regularGrid.Release();
        gridLastY = gridFreezeUntil = 0;
    }

    private void UpdateBuilderGrid()
    {
        if (gridContent == null || !gridContent.gameObject.activeInHierarchy) return;
        Vector2 size = gridViewport.rect.size;
        float offset = gridContent.anchoredPosition.y;
        if (size.x <= 0 || size.y <= 0 || (!gridDirty && size == gridSize && offset == gridOffset)) return;
        long start = BuilderClock();
        bool fullRedraw = gridDirty || size != gridSize;
        ResetTileSteps();
        if (fullRedraw)
        {
            customGrid.Measure(size.x);
            regularGrid.Measure(size.x);
            // Only two layout children. Each reports the height of its complete
            // result set, independent of the number of pooled tiles in view.
            LayoutRebuilder.ForceRebuildLayoutImmediate(gridContent);
            offset = Mathf.Clamp(offset, 0, Mathf.Max(0, gridContent.rect.height - size.y));
            gridContent.anchoredPosition = new Vector2(0, offset);
        }
        gridSize = size;
        gridOffset = offset;
        gridDirty = false;
        int drawn = DrawSection(customGrid, offset, size.y, fullRedraw);
        drawn += DrawSection(regularGrid, offset, size.y, fullRedraw);
        if (!fullRedraw && drawn == 0) return;
        if (!fullRedraw) TrimBuilderArtwork();
        LogTileSteps(fullRedraw ? "grid full" : "grid scroll");
        BuilderLog("Grid", start, fullRedraw ? "full" : "scroll", drawn);
    }

    private sealed class CatalogSection
    {
        internal readonly List<Card> cards = new();
        internal RectTransform root;
        internal GridLayoutGroup layout;
        internal int columns, totalRows, first, rows;

        internal void Bind(RectTransform rect)
        {
            root = rect;
            layout = rect.GetComponent<GridLayoutGroup>();
            layout.enabled = false;
        }

        internal void Release()
        {
            cards.Clear();
            root = null;
            layout = null;
            first = rows = 0;
        }

        internal void Measure(float width)
        {
            root.gameObject.SetActive(cards.Count != 0);
            var step = layout.cellSize + layout.spacing;
            columns = Mathf.Max(1, Mathf.FloorToInt((width - layout.padding.horizontal + layout.spacing.x) / step.x));
            totalRows = (cards.Count + columns - 1) / columns;
            float height = totalRows == 0 ? 0 : layout.padding.vertical + totalRows * step.y - layout.spacing.y;
            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        }
    }

    private int DrawSection(CatalogSection grid, float offset, float height, bool redraw)
    {
        var parent = grid.root;
        var cell = grid.layout.cellSize;
        var step = cell + grid.layout.spacing;
        var padding = grid.layout.padding;
        int columns = grid.columns;
        // The viewport moves over the vertical stack. Convert the visible interval
        // to this canvas's local row indices, with one spare row at each edge.
        float top = offset + parent.anchoredPosition.y - padding.top;
        int firstRow = Mathf.Clamp(Mathf.FloorToInt(top / step.y) - 1, 0, grid.totalRows);
        int lastRow = Mathf.Clamp(Mathf.CeilToInt((top + height) / step.y) + 1, firstRow, grid.totalRows);
        int rows = lastRow - firstRow;
        int first = firstRow * columns;
        bool sameShape = !redraw && rows == grid.rows;
        if (sameShape && first == grid.first) return 0;

        int drawn = 0;
        if (!directStrips.TryGetValue(parent, out var strip))
            directStrips.Add(parent, strip = new TileStrip());
        int capacity = columns * rows;
        int shift = first - grid.first;
        if (sameShape && shift != 0 && Mathf.Abs(shift) < capacity && strip.tiles.Count >= capacity)
        {
            // Rotate references only. Overlapping rows retain their bindings,
            // including pending artwork, without changing transform siblings.
            int split = shift > 0 ? shift : capacity + shift;
            strip.tiles.Reverse(0, split);
            strip.tiles.Reverse(split, capacity - split);
            strip.tiles.Reverse(0, capacity);
        }
        grid.first = first;
        grid.rows = rows;
        int end = Mathf.Min(grid.cards.Count, first + capacity);
        for (int index = first; index < end; index++)
        {
            int slot = index - first;
            Card card = grid.cards[index];
            if (sameShape && slot < strip.tiles.Count &&
                strip.tiles[slot].root.activeSelf && strip.tiles[slot].card == card)
            {
                strip.used++;
                continue;
            }
            DrawBuilderTile(parent, card, gridEditable);
            drawn++;
            var rect = (RectTransform)strip.tiles[slot].root.transform;
            rect.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Left, padding.left + index % columns * step.x, cell.x);
            rect.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Top, padding.top + index / columns * step.y, cell.y);
        }
        strip.Trim();
        return drawn;
    }

    // Scrolling and filtering can both traverse the catalog without a full refresh.
    private void TrimBuilderArtwork()
    {
        long start = BuilderClock();
        artwork.BeginPage();
        foreach (var tile in boardTiles.Values)
            if (tile.card != null && tile.root.activeInHierarchy)
            {
                artwork.TryGetCached(tile.card, tile.art, out _, thumb: true);
                // A tile in portrait mode shows the character's still portrait (TilePortrait).
                string still = tile.portrait ? CardStill(tile.card, tile.actor) : "";
                if (still.Length > 0) artwork.TryGetCachedFile(still, out _, thumb: true);
            }
        if (previewCard != null) artwork.TryGetCached(previewCard, PreviewArt, out _);
        artwork.Trim();
        BuilderLog("TrimBuilderArtwork", start, null, boardTiles.Count);
    }
}
