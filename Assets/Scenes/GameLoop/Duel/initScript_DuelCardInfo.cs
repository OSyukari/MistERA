using System.Collections.Generic;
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

    [Header("Live card status")]
    public RectTransform statusPanel;
    public scr_HoverableText[] statusLines;
    public scr_HoverableText statusUsage;
    public RectTransform statusControl;
    public scr_SelectableText statusToggle;
    public RectTransform touchControl;
    public scr_SelectableText touchButton;
    public RectTransform originalControl;
    public scr_SelectableText originalToggle;
    public bool ShowingOriginal { get; private set; }
    private System.Action refreshFace;

    public void SetOriginalAvailable(bool available, System.Action refresh)
    {
        if (!available) ShowingOriginal = false;
        refreshFace = available ? refresh : null;
        originalControl.gameObject.SetActive(available);
        originalToggle.gameObject.SetActive(available);
    }

    public void ToggleOriginal()
    {
        if (refreshFace == null) return;
        ShowingOriginal = !ShowingOriginal;
        refreshFace();
    }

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

    private bool overHighlightedCard;
    private RectTransform clickedTitle;
    private Camera titleCamera;
    private bool pointerInPanel;
    private bool animating;
    private float foldedSpacerHeight = -1f;
    private float animStartHeight;
    private float animTargetHeight;
    private float animElapsed;

    private bool showStatus;
    private bool hasStatus;
    private string moreFormat;
    private System.Action<bool> bindToggle;

    public void SetTouchVisible(bool visible)
    {
        touchButton.gameObject.SetActive(visible);
        touchControl.gameObject.SetActive(visible);
    }

    public void ResetStatus(string overflowFormat, System.Action<bool> bind)
    {
        moreFormat = overflowFormat;
        bindToggle = bind;
        showStatus = true;
        hasStatus = false;
        displayArea.gameObject.SetActive(true);
        SetStatus(null, null);
    }

    public void SetStatus(IReadOnlyList<string> lines, string usage)
    {
        int count = lines?.Count ?? 0;
        bool hasUsage = !string.IsNullOrEmpty(usage);
        bool wasAvailable = hasStatus;
        hasStatus = count > 0 || hasUsage;
        // Never retain a reference to a pooled snapshot. Hidden rows must also be
        // updated when changing cards so restoring the panel shows the new card.
        for (int i = 0; i < statusLines.Length; i++)
        {
            var row = statusLines[i];
            row.gameObject.SetActive(i < count);
            if (i >= count) continue;
            bool overflow = i == statusLines.Length - 1 && count > statusLines.Length;
            row.SetText(overflow ? string.Format(moreFormat, count - i) : lines[i]);
        }
        statusUsage.gameObject.SetActive(hasUsage);
        if (hasUsage) statusUsage.SetText(usage);
        statusPanel.gameObject.SetActive(hasStatus && showStatus);
        statusControl.gameObject.SetActive(hasStatus);
        statusToggle.gameObject.SetActive(hasStatus);
        if (hasStatus && !wasAvailable) bindToggle(showStatus);
    }

    public void ToggleStatus()
    {
        if (!hasStatus) return;
        showStatus = !showStatus;
        statusPanel.gameObject.SetActive(showStatus);
        bindToggle(showStatus);
    }

    public bool IsExpanded => overHighlightedCard || pointerInPanel;

    private void EnsureFoldedHeightCached()
    {
        if (foldedSpacerHeight < 0f && foldSpacer != null)
            foldedSpacerHeight = Mathf.Max(0f, foldSpacer.preferredHeight);
    }

    public void SetCardHovered(bool active, bool immediate = false)
    {
        clickedTitle = null;
        if (overHighlightedCard == active && !immediate) return;
        overHighlightedCard = active;
        UpdateFoldTarget(immediate);
    }

    public void ExpandForTitle(RectTransform title)
    {
        SetCardHovered(true);
        clickedTitle = title;
        var canvas = title.GetComponentInParent<Canvas>();
        titleCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
    }

    public void ResetFold(bool immediate = true)
    {
        clickedTitle = null;
        overHighlightedCard = false;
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
        ShowingOriginal = false;
        pointerInPanel = false;
        animating = false;
    }

    private void UpdateFoldTarget(bool immediate)
    {
        if (!IsExpanded && ShowingOriginal) ToggleOriginal();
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
        if (clickedTitle != null && (!clickedTitle.gameObject.activeInHierarchy ||
            !RectTransformUtility.RectangleContainsScreenPoint(clickedTitle, Input.mousePosition, titleCamera)))
            SetCardHovered(false);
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
