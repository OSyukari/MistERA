using UnityEngine;
using UnityEngine.UI;

// The prefab sets the size, rotation, tint and position of each inward-bounded marker.
public sealed class DuelLinkMarker : MaskableGraphic
{
    [SerializeField] Color rim;
    [SerializeField, Range(0, 1)] float innerScale;
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = rectTransform.rect;
        Vector2 tip = new Vector2(bounds.center.x, bounds.yMax);
        Vector2 right = new Vector2(bounds.xMax, bounds.yMin);
        Vector2 center = (tip + bounds.min + right) / 3;
        Triangle(rim, 1);
        Triangle(color, innerScale);

        void Triangle(Color32 tint, float scale)
        {
            int index = mesh.currentVertCount;
            mesh.AddVert(Vector2.Lerp(center, tip, scale), tint, Vector2.zero);
            mesh.AddVert(Vector2.Lerp(center, right, scale), tint, Vector2.zero);
            mesh.AddVert(Vector2.Lerp(center, bounds.min, scale), tint, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
        }
    }
}
