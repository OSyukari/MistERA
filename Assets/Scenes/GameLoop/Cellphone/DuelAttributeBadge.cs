using UnityEngine;
using UnityEngine.UI;

// Draw a circular seal even if the containing rect is stretched.
public sealed class DuelAttributeBadge : MaskableGraphic
{
    [System.Serializable]
    struct BadgeColors
    {
        public Color fill;
        public Color ink;
    }

    [Header("Monster attributes")]
    [SerializeField] BadgeColors dark, light, earth, water, fire, wind, divine;
    [Header("Other cards")]
    [SerializeField] BadgeColors spell, trap;
    [Header("Edge")]
    [SerializeField] Color rim;
    [SerializeField, Range(0, 1)] float rimFraction;
    [Header("Optional emblem (quads in units of badge radius)")]
    [SerializeField] Color emblemColor;
    [SerializeField] Vector2[] emblem;

    public bool TryColors(CardsDB.CardInfo card, out Color fill, out Color ink)
    {
        if (card == null) { fill = ink = default; return false; }
        return TryColors(card.type, card.attribute, out fill, out ink);
    }

    public bool TryColors(string cardType, CardAttribute attr, out Color fill, out Color ink)
    {
        BadgeColors colors;
        if (cardType == "Spell Card") colors = spell;
        else if (cardType == "Trap Card") colors = trap;
        else switch (attr)
        {
            case CardAttribute.DARK: colors = dark; break;
            case CardAttribute.LIGHT: colors = light; break;
            case CardAttribute.EARTH: colors = earth; break;
            case CardAttribute.WATER: colors = water; break;
            case CardAttribute.FIRE: colors = fire; break;
            case CardAttribute.WIND: colors = wind; break;
            case CardAttribute.DIVINE: colors = divine; break;
            default: fill = ink = default; return false;
        }
        fill = colors.fill;
        ink = colors.ink;
        return true;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        float radius = Mathf.Min(rect.width, rect.height) * .5f;
        if (radius <= 0) return;
        const int segments = 64;
        mesh.AddVert(rect.center, color, Vector2.zero);
        for (int i = 0; i < segments; ++i)
        {
            float angle = i * (Mathf.PI * 2 / segments);
            Vector2 outer = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
            Vector2 inner = outer * (1 - rimFraction);
            mesh.AddVert(rect.center + inner, color, Vector2.zero);
            mesh.AddVert(rect.center + inner, rim, Vector2.zero);
            mesh.AddVert(rect.center + outer, rim, Vector2.zero);
        }
        for (int i = 0; i < segments; ++i)
        {
            int a = 1 + 3 * i;
            int b = 1 + 3 * ((i + 1) % segments);
            mesh.AddTriangle(0, a, b);
            mesh.AddTriangle(a + 1, a + 2, b + 2);
            mesh.AddTriangle(a + 1, b + 2, b + 1);
        }
        if (emblem == null) return;
        for (int i = 0; i + 3 < emblem.Length; i += 4)
        {
            int start = mesh.currentVertCount;
            for (int j = 0; j < 4; j++)
                mesh.AddVert(rect.center + emblem[i + j] * radius, emblemColor, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
