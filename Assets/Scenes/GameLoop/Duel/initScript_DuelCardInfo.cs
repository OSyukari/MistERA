using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Subsection of Canvas_Duel: card preview sidebar, detail slots, artwork switch, and related cards panel.
// Pushes Display and DetailsPane down via an invisible top FoldSpacer LayoutElement when folded,
// keeping the full left column raycastable (including the blank area above the card) with zero deformation.
[DisallowMultipleComponent]
public sealed class initScript_DuelCardInfo : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("Sidebar")]
    public RectTransform cardInfoRoot;
    public RectTransform displayArea;
    public prefab_DuelCardView sidebarCard;
    public GameObject sidebarPortraitRoot;
    public scr_CharPortraitBox SidebarPortrait => sidebarPortraitRoot != null ? sidebarPortraitRoot.GetComponent<scr_CharPortraitBox>() : null;

    [Header("Details")]
    public RectTransform detailsPane;
    public DuelCardDetails cardDetails;
    public scr_HoverableText duelEffectLabel;

    [Header("Artwork switch and related panel")]
    public RectTransform switchRow;
    public scr_SelectableText switchArtworkButton;
    public DuelRelatedPanel relatedPanel;

    [Header("Fold transition")]
    [Tooltip("Invisible top spacer inside CardInfo's VerticalLayoutGroup. Its PreferredHeight sets the folded push-down distance.")]
    public LayoutElement foldSpacer;
    [Tooltip("Seconds to animate FoldSpacer height between folded and 0 (0 = instant).")]
    [Min(0f)] public float foldDuration = 0.06f;
    [Tooltip("Easing curve for the fold/expand transition (evaluated over normalized time 0..1).")]
    public AnimationCurve foldCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private bool cardHovered;
    private bool pointerInPanel;
    private bool animating;
    private float foldedSpacerHeight = -1f;
    private float animStartHeight;
    private float animTargetHeight;
    private float animElapsed;

    public bool IsExpanded => cardHovered || pointerInPanel;

    private void EnsureFoldedHeightCached()
    {
        if (foldedSpacerHeight < 0f && foldSpacer != null)
            foldedSpacerHeight = Mathf.Max(0f, foldSpacer.preferredHeight);
    }

    public void SetCardHovered(bool hovered, bool immediate = false)
    {
        if (cardHovered == hovered && !immediate) return;
        cardHovered = hovered;
        UpdateFoldTarget(immediate);
    }

    public void ResetFold(bool immediate = true)
    {
        cardHovered = false;
        pointerInPanel = false;
        UpdateFoldTarget(immediate);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        pointerInPanel = true;
        UpdateFoldTarget(false);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        pointerInPanel = false;
        UpdateFoldTarget(false);
    }

    private void OnDisable()
    {
        pointerInPanel = false;
        animating = false;
    }

    private void UpdateFoldTarget(bool immediate)
    {
        if (foldSpacer == null) return;
        EnsureFoldedHeightCached();
        float target = IsExpanded ? 0f : foldedSpacerHeight;
        float current = Mathf.Max(0f, foldSpacer.preferredHeight);
        if (immediate || foldDuration <= 0.0001f || !Application.isPlaying || !gameObject.activeInHierarchy ||
            Mathf.Abs(current - target) <= 0.5f)
        {
            animating = false;
            ApplySpacerHeight(target);
            return;
        }
        animStartHeight = current;
        animTargetHeight = target;
        animElapsed = 0f;
        animating = true;
    }

    private void Update()
    {
        if (!animating || foldSpacer == null) return;
        animElapsed += Time.unscaledDeltaTime;
        float t = foldDuration > 0f ? Mathf.Clamp01(animElapsed / foldDuration) : 1f;
        float eased = foldCurve != null && foldCurve.length > 0 ? foldCurve.Evaluate(t) : t;
        ApplySpacerHeight(Mathf.Max(0f, Mathf.LerpUnclamped(animStartHeight, animTargetHeight, eased)));
        if (t >= 1f)
        {
            animating = false;
            ApplySpacerHeight(animTargetHeight);
        }
    }

    private void ApplySpacerHeight(float height)
    {
        if (Mathf.Approximately(foldSpacer.preferredHeight, height) &&
            Mathf.Approximately(foldSpacer.minHeight, height))
            return;
        foldSpacer.minHeight = height;
        foldSpacer.preferredHeight = height;
    }
}
