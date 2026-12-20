using UnityEngine;
using UnityEngine.UI;

// Draws a filled lozenge (diamond) inscribed in the rect, touching the midpoint of each edge.
// Uses Graphic.color for the fill so the color is configurable directly in the Inspector.
public sealed class UILozenge : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = rectTransform.rect;
        if (bounds.width <= 0f || bounds.height <= 0f)
            return;

        Color32 tint = color;
        Vector2 center = bounds.center;
        mesh.AddVert(new Vector3(center.x, bounds.yMax), tint, new Vector2(0.5f, 1f));
        mesh.AddVert(new Vector3(bounds.xMax, center.y), tint, new Vector2(1f, 0.5f));
        mesh.AddVert(new Vector3(center.x, bounds.yMin), tint, new Vector2(0.5f, 0f));
        mesh.AddVert(new Vector3(bounds.xMin, center.y), tint, new Vector2(0f, 0.5f));
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(0, 2, 3);
    }

#if UNITY_EDITOR
    protected override void Reset()
    {
        base.Reset();
        raycastTarget = false;
    }
#endif
}
