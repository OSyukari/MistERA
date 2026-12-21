using UnityEngine;
using UnityEngine.UI;

// Both the simple sleeve Image and fallback RawImage emit a BL, TL, TR, BR quad.
public sealed class DuelSleeveCut : BaseMeshEffect
{
    [SerializeField, Range(0, 1)] float leftHeight;
    [SerializeField, Range(0, 1)] float rightHeight;

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive() || mesh.currentVertCount != 4) return;
        Crop(mesh, 0, 1, leftHeight);
        Crop(mesh, 3, 2, rightHeight);
    }

    // Interpolate UVs as well as positions to crop the back without stretching it.
    static void Crop(VertexHelper mesh, int bottom, int top, float height)
    {
        UIVertex lower = default, upper = default;
        mesh.PopulateUIVertex(ref lower, bottom);
        mesh.PopulateUIVertex(ref upper, top);
        upper.position = Vector3.Lerp(lower.position, upper.position, height);
        upper.uv0 = Vector4.Lerp(lower.uv0, upper.uv0, height);
        mesh.SetUIVertex(upper, top);
    }
}
