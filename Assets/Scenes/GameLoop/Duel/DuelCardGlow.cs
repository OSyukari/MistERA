using UnityEngine;
using UnityEngine.UI;
using Kind = DuelCardAnimator.Kind;

// A copy of the canvas template lives above the artwork of each pooled moving card.
public sealed class DuelCardGlow : MaskableGraphic
{
    private Kind kind;
    private float width, progress;
    private Color tint;
    private float faceOpacity;

    private static bool YellowHighlight(Kind effect) =>
        effect == Kind.Target || effect == Kind.Reveal || effect == Kind.Search;

    internal void Show(DuelAnimationSettings settings, Kind effect, float t)
    {
        kind = effect;
        progress = Mathf.Clamp01(t);
        tint = effect switch
        {
            Kind.Target or Kind.Reveal or Kind.Search => settings.targetColor,
            Kind.Negate => settings.negateColor,
            Kind.Destroy => settings.destructionColor,
            Kind.Banish => settings.banishColor,
            _ => settings.activationColor
        };
        float pulse = Mathf.Sin(progress * Mathf.PI);
        faceOpacity = settings.highlightFaceOpacity;
        if (YellowHighlight(effect))
            pulse = Mathf.Abs(Mathf.Sin(progress * Mathf.PI * Mathf.Max(1, settings.highlightPulses)));
        else if (effect == Kind.Resolve)
            pulse *= 1 - Mathf.Abs(Mathf.Cos(progress * Mathf.PI * 2)) * .5f;
        tint.a *= Mathf.Clamp01(pulse * settings.highlightIntensity);
        width = settings.highlightWidth;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        if (width <= 0 || tint.a <= 0 || rect.width <= 0 || rect.height <= 0) return;

        // Three concentric bands, fading to transparent on both sides of the rim.
        float rim = Mathf.Min(width, Mathf.Min(rect.width, rect.height) / 4);
        Color clear = tint;
        clear.a = 0;
        Band(mesh, rect, -rim * 2, clear);
        Band(mesh, rect, -rim, tint);
        Band(mesh, rect, 0, tint);
        Band(mesh, rect, rim * 2, clear);
        for (int i = 0; i < 12; i++)
        {
            int next = i % 4 == 3 ? i - 3 : i + 1;
            mesh.AddTriangle(i, next, i + 4);
            mesh.AddTriangle(next, next + 4, i + 4);
        }

        if (kind == Kind.Negate)
        {
            Stroke(mesh, rect.min, rect.max, rim);
            Stroke(mesh, new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMax, rect.yMin), rim);
        }
        bool highlight = YellowHighlight(kind);
        if (!highlight && kind != Kind.Destroy && kind != Kind.Banish) return;
        Color flash = tint;
        flash.a *= highlight ? faceOpacity : progress;
        int start = mesh.currentVertCount;
        Band(mesh, rect, 0, flash);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start + 2, start + 3, start);
        if (kind != Kind.Destroy) return;

        // Stable broken spokes grow from the impact point. Never consume gameplay RNG.
        for (int i = 0; i < 8; ++i)
        {
            float angle = (i + .25f) * Mathf.PI / 4;
            Vector2 ray = Vector2.Scale(rect.size * .5f, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
            Vector2 tip = rect.center + ray * Mathf.Clamp01(progress * 2);
            Vector2 bend = Vector2.Lerp(rect.center, tip, .5f) + Vector2.Perpendicular(tip - rect.center) *
                ((i & 1) == 0 ? .125f : -.125f);
            Stroke(mesh, rect.center, bend, rim * .5f);
            Stroke(mesh, bend, tip, rim * .25f);
        }
    }

    private static void Band(VertexHelper mesh, Rect rect, float pad, Color shade)
    {
        mesh.AddVert(new Vector2(rect.xMin - pad, rect.yMin - pad), shade, Vector2.zero);
        mesh.AddVert(new Vector2(rect.xMin - pad, rect.yMax + pad), shade, Vector2.zero);
        mesh.AddVert(new Vector2(rect.xMax + pad, rect.yMax + pad), shade, Vector2.zero);
        mesh.AddVert(new Vector2(rect.xMax + pad, rect.yMin - pad), shade, Vector2.zero);
    }

    private void Stroke(VertexHelper mesh, Vector2 from, Vector2 to, float radius)
    {
        int start = mesh.currentVertCount;
        Vector2 normal = Vector2.Perpendicular(to - from).normalized * radius;
        mesh.AddVert(from + normal, tint, Vector2.zero);
        mesh.AddVert(to + normal, tint, Vector2.zero);
        mesh.AddVert(to - normal, tint, Vector2.zero);
        mesh.AddVert(from - normal, tint, Vector2.zero);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start + 2, start + 3, start);
    }
}
