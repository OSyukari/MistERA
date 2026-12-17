using UnityEngine;

// Shared library filter toolbar and overlay used by both Canvas_DuelSetup and Canvas_DeckBuilder.
[DisallowMultipleComponent]
public sealed class initScript_DuelLibraryFilters : MonoBehaviour
{
    [Header("Toolbar")]
    public RectTransform toolbarRow;
    public scr_SelectableText openFiltersButton;
    public scr_SelectableText clearFiltersButton;
    public scr_SelectableText reloadDecksButton;
    public scr_HoverableText filterSummaryLabel;

    [Header("Filter overlay")]
    public RectTransform overlayRoot;
    public scr_HoverableText ruleLabel;
    public scr_SelectableText ruleAllButton;
    public scr_SelectableText ruleMasterButton;
    public scr_SelectableText ruleNoneButton;

    public scr_HoverableText banLabel;
    public scr_SelectableText banAllButton;
    public scr_SelectableText banNoneButton;
    public RectTransform banChoicesContainer;

    public scr_HoverableText eraLabel;
    public scr_SelectableText eraAllowButton;
    public scr_SelectableText eraExcludeButton;

    public scr_SelectableText closeFiltersButton;
}
