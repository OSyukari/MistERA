using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Subsection of Canvas_Duel: right-hand History log and Combo Calculator tabs.
// Toggles HistoryPane's LayoutElement between fixed PreferredHeight (folded) and FlexibleHeight (expanded) on hover.
[DisallowMultipleComponent]
public sealed class initScript_DuelHistoryColumn : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("Column and tabs")]
    public RectTransform rightColumnRoot;
    public RectTransform rightTabsRow;
    public scr_SelectableText historyTab;
    public scr_SelectableText calculatorTab;

    [Header("History log")]
    public RectTransform historyColumnRoot;
    public RectTransform historyHeaderRow;
    public scr_SelectableText debugHistoryButton;
    public RectTransform historyContent;
    public DuelHistoryRow eventPrefab;
    public DuelHistoryMovement movementPrefab;
    public scr_HoverableText transitionPrefab;
    public LayoutElement historyPaneLayout;
    public scr_SelectableText newerButton;
    public scr_SelectableText olderButton;

    [Header("Fold transition")]
    [Tooltip("Seconds to animate between folded PreferredHeight and full height (0 = instant flexibleHeight toggle).")]
    [Min(0f)] public float foldDuration = 0.14f;
    [Tooltip("Easing curve for the fold/expand transition (evaluated over normalized time 0..1).")]
    public AnimationCurve foldCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Combo calculator")]
    public initScript_DuelCalculator calculator;

    private bool expanded;
    private float foldedPreferredHeight = -1f;
    private float animStartHeight;
    private float animTargetHeight;
    private float animElapsed;
    private bool animating;

    public bool IsExpanded => expanded;

    private void EnsureFoldedHeightCached()
    {
        if (foldedPreferredHeight < 0f && historyPaneLayout != null)
            foldedPreferredHeight = historyPaneLayout.preferredHeight;
    }

    private float ExpandedAvailableHeight()
    {
        if (historyColumnRoot == null) return Mathf.Max(0f, foldedPreferredHeight);
        float total = historyColumnRoot.rect.height;
        if (historyHeaderRow != null && historyHeaderRow.gameObject.activeSelf)
            total -= LayoutUtility.GetPreferredHeight(historyHeaderRow);
        return Mathf.Max(foldedPreferredHeight, total);
    }

    public void SetExpanded(bool expand, bool immediate = false)
    {
        expanded = expand;
        if (historyPaneLayout == null) return;
        EnsureFoldedHeightCached();

        if (immediate || foldDuration <= 0.0001f || !Application.isPlaying)
        {
            animating = false;
            historyPaneLayout.preferredHeight = foldedPreferredHeight;
            historyPaneLayout.flexibleHeight = expand ? 1f : 0f;
            return;
        }

        float currentHeight = ((RectTransform)historyPaneLayout.transform).rect.height;
        float targetHeight = expand ? ExpandedAvailableHeight() : foldedPreferredHeight;
        if (Mathf.Abs(currentHeight - targetHeight) <= 0.5f)
        {
            animating = false;
            historyPaneLayout.preferredHeight = foldedPreferredHeight;
            historyPaneLayout.flexibleHeight = expand ? 1f : 0f;
            return;
        }

        historyPaneLayout.flexibleHeight = 0f;
        historyPaneLayout.preferredHeight = currentHeight;
        animStartHeight = currentHeight;
        animTargetHeight = targetHeight;
        animElapsed = 0f;
        animating = true;
    }

    public void OnPointerEnter(PointerEventData eventData) => SetExpanded(true);

    public void OnPointerExit(PointerEventData eventData) => SetExpanded(false);

    private void OnDisable()
    {
        if (Application.isPlaying && expanded)
            SetExpanded(false, immediate: true);
    }

    private void Update()
    {
        if (!animating || historyPaneLayout == null) return;
        animElapsed += Time.unscaledDeltaTime;
        float t = foldDuration > 0f ? Mathf.Clamp01(animElapsed / foldDuration) : 1f;
        float eased = foldCurve != null && foldCurve.length > 0 ? foldCurve.Evaluate(t) : t;
        historyPaneLayout.preferredHeight = Mathf.Max(0f, Mathf.LerpUnclamped(animStartHeight, animTargetHeight, eased));
        if (t >= 1f)
        {
            animating = false;
            historyPaneLayout.preferredHeight = foldedPreferredHeight;
            historyPaneLayout.flexibleHeight = expanded ? 1f : 0f;
        }
    }
}
