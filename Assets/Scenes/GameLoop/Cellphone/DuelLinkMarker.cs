using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

// The prefab sets the size, rotation, tint and position of each inward-bounded marker.
public sealed class DuelLinkMarker : MaskableGraphic
{
    [SerializeField] Color rim;
    [SerializeField, Range(0, 1)] float innerScale;
    [SerializeField, Range(-180, 180), FormerlySerializedAs("rotationScale")] float rotation;
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = rectTransform.rect;
        Vector2 corner = new Vector2(bounds.xMin, bounds.yMax);
        Vector2 right = new Vector2(bounds.xMax, bounds.yMin);
        Vector2 center = (corner + bounds.min + right) / 3;
        Quaternion spin = Quaternion.Euler(0, 0, rotation);
        Triangle(rim, 1);
        Triangle(color, innerScale);

        void Triangle(Color32 tint, float scale)
        {
            int index = mesh.currentVertCount;
            mesh.AddVert(Spin(Vector2.Lerp(center, corner, scale)), tint, Vector2.zero);
            mesh.AddVert(Spin(Vector2.Lerp(center, right, scale)), tint, Vector2.zero);
            mesh.AddVert(Spin(Vector2.Lerp(center, bounds.min, scale)), tint, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
        }

        // Spin around the rect's center so 90-degree steps stay inside the bounds.
        Vector2 Spin(Vector2 point) => bounds.center + (Vector2)(spin * (point - bounds.center));
    }
}
