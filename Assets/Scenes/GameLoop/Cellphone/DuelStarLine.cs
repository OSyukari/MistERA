using UnityEngine;
using UnityEngine.UI;

// The type takes its preferred width first. The flexible remainder always
// reserves room for one disk and its multiplier.
public sealed class DuelStarLine : MaskableGraphic
{
    [SerializeField] HorizontalLayoutGroup row;
    [SerializeField] LayoutElement allocation;
    [SerializeField] scr_HoverableText multiplier;
    [SerializeField] Color levelBackground;
    [SerializeField] Color rankBackground;
    [SerializeField] Color starColor;
    [SerializeField] float diameter;
    [SerializeField] float spacing;
    [SerializeField, Range(0, 1)] float outerRadius;
    [SerializeField, Range(0, 1)] float innerRadius;

    int count;
    bool rank;
    bool compact;

    float LineWidth => count * diameter + (count - 1) * spacing;

    internal void Bind(int value, bool isRank)
    {
        count = value;
        rank = isRank;
        row.reverseArrangement = rank;
        gameObject.SetActive(count > 0);
        if (count <= 0) return;
        // A resize can run inside CanvasUpdateRegistry. Keep TMP registered there.
        multiplier.gameObject.SetActive(true);
        UpdateMultiplier(true);
        SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        if (count > 0) UpdateMultiplier(false);
    }

    void UpdateMultiplier(bool rebind)
    {
        bool shorten = LineWidth >= rectTransform.rect.width;
        if (!rebind && compact == shorten) return;
        compact = shorten;
        if (compact)
        {
            float inset = diameter + spacing;
            multiplier.SelfRect.SetInsetAndSizeFromParentEdge(
                rank ? RectTransform.Edge.Left : RectTransform.Edge.Right,
                rank ? inset : 0, allocation.minWidth - inset);
        }
        multiplier.SetText(compact ? "× " + count : string.Empty);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = rectTransform.rect;
        if (count <= 0 || bounds.width <= 0 || bounds.height <= 0 || diameter <= 0) return;
        float width = compact ? allocation.minWidth : LineWidth;
        float radius = diameter * .5f;
        float step = diameter + spacing;
        float start = rank ? bounds.xMin : bounds.xMax - width;
        int disks = compact ? 1 : count;
        for (int i = 0; i < disks; i++)
        {
            var center = new Vector2(start + radius + i * step, bounds.center.y);
            DrawRadial(mesh, center, radius, radius, 32, rank ? rankBackground : levelBackground);
            DrawRadial(mesh, center, radius * outerRadius, radius * innerRadius, 10, starColor);
        }
    }

    static void DrawRadial(VertexHelper mesh, Vector2 center, float outer, float inner, int segments, Color32 tint)
    {
        int first = mesh.currentVertCount;
        mesh.AddVert(center, tint, Vector2.zero);
        for (int i = 0; i < segments; i++)
        {
            float angle = i * (2 * Mathf.PI / segments);
            float radius = (i & 1) == 0 ? outer : inner;
            Vector2 point = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
            mesh.AddVert(center + point, tint, Vector2.zero);
        }
        for (int i = 0; i < segments; i++)
            mesh.AddTriangle(first, first + 1 + i, first + 1 + (i + 1) % segments);
    }
}
