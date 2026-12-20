using MistEra.Duels.Ocg;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// One graphic per location or action. All glyphs use the UI white texture and inherit ScrollRect masking.
public sealed class DuelHistoryIcon : MaskableGraphic, IPointerEnterHandler, IPointerExitHandler
{
    public const int Cost = -1, Target = -2, Chain = -3, Negation = -4;

    [SerializeField] TextMeshProUGUI tooltipAnchor;
    [SerializeField] Color ownColor, opponentColor, pieceColor;
    [SerializeField, Range(0, 1)] float inactiveCellOpacity;
    [Header("Prefab preview")]
    [SerializeField] int previewLocation, previewSequence;
    [SerializeField] bool previewOpponent;

    private bool bound, opponent, faceDown;
    private int location, sequence;
    private string tooltip;
    private scr_Canvas_tooltipHandler activeTooltip;

    public void Bind(int location, int sequence, bool opponent, string tooltip, bool faceDown = false)
    {
        if (activeTooltip != null && this.tooltip != tooltip) Dismiss();
        this.tooltip = tooltip;
        if (bound && this.location == location && this.sequence == sequence &&
            this.opponent == opponent && this.faceDown == faceDown) return;
        bound = true;
        this.location = location;
        this.sequence = sequence;
        this.opponent = opponent;
        this.faceDown = faceDown;
        SetVerticesDirty();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!isActiveAndEnabled || tooltipAnchor == null || string.IsNullOrEmpty(tooltip)) return;
        activeTooltip = GetComponentInParent<scr_Canvas_tooltipHandler>();
        if (activeTooltip == null) return;
        activeTooltip.NotifyExit();
        activeTooltip.NotifyHover(tooltipAnchor, tooltip);
    }

    public void OnPointerExit(PointerEventData eventData) => Dismiss();

    protected override void OnDisable()
    {
        Dismiss();
        base.OnDisable();
    }

    private void Dismiss()
    {
        if (activeTooltip != null) activeTooltip.NotifyExit();
        activeTooltip = null;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        if (rect.width <= 0 || rect.height <= 0) return;
        int kind = bound ? location : previewLocation;
        int slot = bound ? sequence : previewSequence;
        if (kind > 0 && (kind & OcgLocation.Overlay) != 0) kind = OcgLocation.Overlay;
        Color side = color * ((bound ? opponent : previewOpponent) ? opponentColor : ownColor);
        Color ink = color * pieceColor;
        Vector2 center = rect.center;
        // Artwork coordinates run from -10 to 10 vertically. The miniature board spans 7 columns.
        bool board = kind == OcgLocation.MZone || kind == OcgLocation.SZone;
        float unit = Mathf.Min(rect.width / (board ? 32f : 20f), rect.height / 20f);
        switch (kind)
        {
            case OcgLocation.MZone:
            case OcgLocation.SZone:
                // Native sequences are already relative to the controller. Do not mirror a second time.
                for (int i = 0; i < 5; i++)
                {
                    Cell(i - 2, 0, OcgLocation.MZone, i);
                    Cell(i - 2, -1, OcgLocation.SZone, i);
                }
                Cell(-1, 1, OcgLocation.MZone, 5);
                Cell(1, 1, OcgLocation.MZone, 6);
                Cell(-3, 0, OcgLocation.SZone, 5);
                Cell(-3, -1, OcgLocation.SZone, 6);
                Cell(3, -1, OcgLocation.SZone, 7);
                break;
            case OcgLocation.Hand:
                // Fanned card backs, with an unobstructed center card.
                Quad(new(-10, 4), new(-6, 6), new(-4, -6), new(-5, -8), side);
                Quad(new(5, -8), new(4, -6), new(6, 6), new(10, 4), side);
                Box(0, 0, 7, 16, ink);
                Diamond(0, 0, 2, 4, side);
                break;
            case OcgLocation.Deck:
            case OcgLocation.Extra:
                Box(0, 3, 13, 12, side);
                Box(0, -5, 13, 1.5f, ink);
                Box(0, -8, 13, 1.5f, ink);
                if (kind == OcgLocation.Extra)
                {
                    Box(0, 3, 8, 2, ink);
                    Box(0, 3, 2, 8, ink);
                }
                break;
            case OcgLocation.Grave:
                Box(0, -1, 13, 10, side);
                Quad(new(-6.5f, 4), new(-3, 9), new(3, 9), new(6.5f, 4), side);
                Box(0, -8, 18, 2, ink);
                Box(0, 2, 8, 2, ink);
                Box(0, 1, 2, 10, ink);
                break;
            case OcgLocation.Removed:
                if (faceDown)
                {
                    Box(0, 0, 10, 15, side);
                    Diamond(0, 0, 3, 5, ink);
                }
                else Ring(0, 0, 8, side);
                Stroke(-7, -7, 7, 7, ink);
                break;
            case OcgLocation.Overlay:
                Diamond(0, 4, 9, 5, ink);
                for (int y = -1; y >= -5; y -= 4)
                {
                    Stroke(-8, y, 0, y - 4, side);
                    Stroke(0, y - 4, 8, y, side);
                }
                break;
            case Cost:
                Diamond(0, 0, 9, 10, side);
                Box(0, 0, 9, 2, ink);
                break;
            case Target:
                Ring(0, 0, 7, ink);
                Box(0, 0, 4, 4, side);
                Box(-8, 0, 4, 2, side);
                Box(8, 0, 4, 2, side);
                Box(0, -8, 2, 4, side);
                Box(0, 8, 2, 4, side);
                break;
            case Chain:
                Ring(-4, -4, 4.5f, side);
                Ring(4, 4, 4.5f, ink);
                Stroke(-4, -4, 4, 4, side);
                break;
            case Negation:
                Ring(0, 0, 9, side);
                Stroke(-4, -4, 4, 4, ink);
                Stroke(-4, 4, 4, -4, ink);
                break;
        }

        void Cell(int column, int row, int zone, int index)
        {
            bool selected = kind == zone && slot == index;
            Color cell = side;
            if (!selected) cell.a *= inactiveCellOpacity;
            Box(column * 4.5f, row * 6.5f, selected ? 4.25f : 3, selected ? 6 : 5, cell);
            if (selected) Box(column * 4.5f, row * 6.5f, 2, 3.5f, ink);
        }

        void Ring(float x, float y, float radius, Color tint)
        {
            const int steps = 20;
            Vector2 p = new(x, y);
            Vector2 prev = Vector2.right;
            for (int i = 1; i <= steps; i++)
            {
                float a = i * (-2 * Mathf.PI / steps);
                Vector2 next = new(Mathf.Cos(a), Mathf.Sin(a));
                Quad(p + prev * radius, p + next * radius, p + next * (radius - 2), p + prev * (radius - 2), tint);
                prev = next;
            }
        }

        void Stroke(float x, float y, float endX, float endY, Color tint)
        {
            Vector2 a = new(x, y), b = new(endX, endY);
            Vector2 normal = Vector2.Perpendicular(b - a).normalized;
            Quad(a + normal, b + normal, b - normal, a - normal, tint);
        }

        void Diamond(float x, float y, float w, float h, Color tint) =>
            Quad(new(x - w, y), new(x, y + h), new(x + w, y), new(x, y - h), tint);

        void Box(float x, float y, float w, float h, Color tint)
        {
            float l = x - w / 2, r = x + w / 2, b = y - h / 2, t = y + h / 2;
            Quad(new(l, b), new(l, t), new(r, t), new(r, b), tint);
        }

        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(center + unit * a, tint, Vector2.zero);
            mesh.AddVert(center + unit * b, tint, Vector2.zero);
            mesh.AddVert(center + unit * c, tint, Vector2.zero);
            mesh.AddVert(center + unit * d, tint, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
