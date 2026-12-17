using UnityEngine;

// Control script of Canvas_DuelSetup: seats, decks, rules and the start of a duel or practice.
public sealed class scr_Menu_DuelSetup : scr_Menu_DuelCanvas
{
    [Header("Layout panels")]
    public RectTransform headerPanel;
    public RectTransform footerPanel;
    public RectTransform setupPanel;

    [Header("Footer")]
    public scr_SelectableText back;

    [Header("Sections")]
    public initScript_DuelSeat seat0;
    public initScript_DuelSeat seat1;
    public initScript_DuelSettings settings;
    public initScript_DuelPicker picker;

    protected override initScript_DuelLibraryFilters LibraryFiltersView => picker != null ? picker.libraryFilters : null;

    public initScript_DuelSeat Seat(int index) => index == 0 ? seat0 : seat1;

    // Explicitly sets initial panel visibility on first open regardless of prefab preview state.
    public void PrepareInitialVisibility()
    {
        if (headerPanel != null) headerPanel.gameObject.SetActive(true);
        if (footerPanel != null) footerPanel.gameObject.SetActive(true);
        if (setupPanel != null) setupPanel.gameObject.SetActive(true);
        if (picker != null)
        {
            if (picker.overlayRoot != null) picker.overlayRoot.gameObject.SetActive(false);
            if (picker.menuPane != null) picker.menuPane.gameObject.SetActive(false);
            if (picker.libraryFilters != null && picker.libraryFilters.overlayRoot != null)
                picker.libraryFilters.overlayRoot.gameObject.SetActive(false);
        }
        if (settings != null)
        {
            if (settings.rulesSelect != null) settings.rulesSelect.template.gameObject.SetActive(false);
            if (settings.banlistSelect != null) settings.banlistSelect.template.gameObject.SetActive(false);
        }
    }
}
