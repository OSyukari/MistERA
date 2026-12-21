using UnityEngine;
using TMPro;

// Control script of Canvas_DeckBuilder: the deck library, editor and test hand.
public sealed class scr_Menu_DeckBuilder : scr_Menu_DuelCanvas
{
    [Header("Top-level controls")]
    public RectTransform builderExitRow;
    public scr_SelectableText exitBuilder;
    public RectTransform cardInfoOverlay;

    [Header("Library header")]
    public RectTransform libraryHeaderRow;
    public scr_HoverableText libraryHeaderTitle;
    public scr_HoverableText libraryNoticeLabel;
    public scr_SelectableText resolveCardConflicts;

    [Header("Sections")]
    [Tooltip("The nested prefab_deckSelect.")]
    public initScript_DeckBuilderLibrary librarySection;
    public initScript_DeckBuilderEditor editorSection;
    public initScript_DeckBuilderFilters filtersSection;
    public initScript_DeckBuilderSidebar sidebarSection;
    public initScript_DeckBuilderInfo infoSection;
    public initScript_DeckBuilderTestHand testHandSection;
    public initScript_DuelGoals goalEditorSection;

    protected override initScript_DuelCalculator CalculatorView =>
        testHandSection != null ? testHandSection.calculator : null;
    protected override initScript_DuelGoals GoalsView => goalEditorSection;
    protected override DuelCardDetails ActiveCardDetails =>
        sidebarSection != null ? sidebarSection.cardDetails : null;
    protected override DuelRelatedPanel ActiveRelatedPanel => null;

    protected override void Awake()
    {
        base.Awake();
        liveBuilder = true;
    }

    // Explicitly sets initial panel visibility on first open regardless of prefab preview state.
    public void PrepareInitialVisibility()
    {
        foreach (var dropdown in GetComponentsInChildren<TMP_Dropdown>(true))
            if (dropdown.template != null) dropdown.template.gameObject.SetActive(false);

        if (builderExitRow != null) builderExitRow.gameObject.SetActive(true);
        if (cardInfoOverlay != null) cardInfoOverlay.gameObject.SetActive(false);
        if (goalEditorSection != null) goalEditorSection.gameObject.SetActive(false);

        if (libraryHeaderRow != null) libraryHeaderRow.gameObject.SetActive(true);
        resolveCardConflicts.gameObject.SetActive(false);
        if (librarySection != null)
        {
            if (librarySection.libraryPageRoot != null) librarySection.libraryPageRoot.gameObject.SetActive(true);
            if (librarySection.closeButton != null) librarySection.closeButton.gameObject.SetActive(false);
        }
        if (editorSection != null)
        {
            if (editorSection.editorPageRoot != null) editorSection.editorPageRoot.gameObject.SetActive(false);
            if (editorSection.deckHeaderRow != null) editorSection.deckHeaderRow.gameObject.SetActive(false);
        }
        if (filtersSection != null)
        {
            if (filtersSection.overlayRoot != null) filtersSection.overlayRoot.gameObject.SetActive(false);
            if (filtersSection.seriesEmptyLabel != null) filtersSection.seriesEmptyLabel.gameObject.SetActive(false);
        }
        if (sidebarSection != null)
        {
            if (sidebarSection.builderDisplay != null) sidebarSection.builderDisplay.gameObject.SetActive(false);
            if (sidebarSection.builderSwitch != null) sidebarSection.builderSwitch.gameObject.SetActive(false);
            if (sidebarSection.cardCopyActions != null) sidebarSection.cardCopyActions.gameObject.SetActive(false);
            if (sidebarSection.builderDetailsPane != null) sidebarSection.builderDetailsPane.gameObject.SetActive(false);
            if (sidebarSection.builderDetailsContent != null) sidebarSection.builderDetailsContent.gameObject.SetActive(false);
            if (sidebarSection.sidebarCard != null) sidebarSection.sidebarCard.Palette.gameObject.SetActive(false);
        }
        if (infoSection != null)
        {
            infoSection.ShowChoices(false, false);
            if (infoSection.infoPaneRoot != null) infoSection.infoPaneRoot.gameObject.SetActive(false);
            if (infoSection.namePaneRoot != null) infoSection.namePaneRoot.gameObject.SetActive(false);
        }
        if (testHandSection != null)
        {
            if (testHandSection.testHandPageRoot != null) testHandSection.testHandPageRoot.gameObject.SetActive(false);
            if (testHandSection.handHeaderRow != null) testHandSection.handHeaderRow.gameObject.SetActive(false);
            if (testHandSection.handPoolRoot != null) testHandSection.handPoolRoot.gameObject.SetActive(false);
            if (testHandSection.handCalculatorPane != null) testHandSection.handCalculatorPane.gameObject.SetActive(false);
            if (testHandSection.categoryControlsRoot != null) testHandSection.categoryControlsRoot.gameObject.SetActive(false);
            if (testHandSection.calculator != null) testHandSection.calculator.gameObject.SetActive(false);
        }
    }
}
