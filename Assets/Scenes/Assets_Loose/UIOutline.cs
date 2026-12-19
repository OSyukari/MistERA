using UnityEngine;
using UnityEngine.UI;

// Draws a band along the rect's edges, inside or outside them. Glow fades from the edge to clear.
// A Graphic cannot share a GameObject with an Image/Text, so put it on its own (stretched) rect.
public sealed class UIOutline : MaskableGraphic
{
    public enum Style { Solid, Glow }

    const int GlowRings = 8;
    const int CornerSteps = 6;

    [Tooltip("Off = draws nothing, keeping size and style for when it is shown again.")]
    [SerializeField] bool display = true;
    [SerializeField, Min(0)] float size = 2;
    [Tooltip("On = draws outside the rect's edges, off = inside them.")]
    [SerializeField] bool outward;
    [SerializeField] Style style = Style.Solid;
    [Tooltip("Glow only. 0 = fades right off the edge, 1 = stays bright almost to the far edge.")]
    [SerializeField, Range(0, 1)] float strength = 0.5f;

    public bool Display { get => display; set { if (display == value) return; display = value; SetVerticesDirty(); } }
    public float Size { get => size; set { size = Mathf.Max(0, value); SetVerticesDirty(); } }
    public bool Outward { get => outward; set { outward = value; SetVerticesDirty(); } }
    public Style OutlineStyle { get => style; set { style = value; SetVerticesDirty(); } }
    public float Strength { get => strength; set { strength = Mathf.Clamp01(value); SetVerticesDirty(); } }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = rectTransform.rect;
        float width = outward ? size : Mathf.Min(size, bounds.width / 2, bounds.height / 2);
        if (!display || width <= 0)
            return;

        bool glow = style == Style.Glow;
        int rings = glow ? GlowRings : 1;
        float exponent = Mathf.Lerp(4, 0.25f, strength);
        float direction = outward ? 1 : -1;
        // Only an outward glow rounds its corners; borders and inward offsets stay square.
        bool rounded = glow && outward;
        Color32 tint = color;
        for (int i = 0; i <= rings; i++)
        {
            float t = (float)i / rings;
            Color32 ring = tint;
            if (glow)
                ring.a = (byte)(tint.a * Mathf.Pow(1 - t, exponent));
            AddRing(mesh, bounds, width * t * direction, rounded, ring);
        }
        int perRing = 4 * (CornerSteps + 1);
        for (int i = 0; i < rings; i++)
            Stitch(mesh, i * perRing, (i + 1) * perRing, perRing);
    }

    // The rect's outline moved `offset` units out (positive) or in (negative).
    // Square rings repeat each corner point so every ring has the same vertex count for stitching.
    static void AddRing(VertexHelper mesh, Rect bounds, float offset, bool rounded, Color32 tint)
    {
        Corner(bounds.xMax, bounds.yMax, 1, 1, 0);
        Corner(bounds.xMin, bounds.yMax, -1, 1, 90);
        Corner(bounds.xMin, bounds.yMin, -1, -1, 180);
        Corner(bounds.xMax, bounds.yMin, 1, -1, 270);

        void Corner(float x, float y, float signX, float signY, float startAngle)
        {
            for (int step = 0; step <= CornerSteps; step++)
            {
                Vector3 point;
                if (rounded)
                {
                    float angle = (startAngle + 90f * step / CornerSteps) * Mathf.Deg2Rad;
                    point = new Vector3(x + Mathf.Cos(angle) * offset, y + Mathf.Sin(angle) * offset);
                }
                else
                    point = new Vector3(x + signX * offset, y + signY * offset);
                mesh.AddVert(point, tint, Vector2.zero);
            }
        }
    }

    // Joins two closed rings with the same vertex count into a strip of quads.
    static void Stitch(VertexHelper mesh, int ringA, int ringB, int count)
    {
        for (int k = 0; k < count; k++)
        {
            int next = (k + 1) % count;
            mesh.AddTriangle(ringA + k, ringA + next, ringB + next);
            mesh.AddTriangle(ringB + next, ringB + k, ringA + k);
        }
    }

#if UNITY_EDITOR
    protected override void Reset()
    {
        base.Reset();
        // The outline covers the whole rect for raycasts, so it should not eat clicks by default.
        raycastTarget = false;
    }
#endif
}
