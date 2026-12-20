using UnityEngine;
using TMPro;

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
    [Tooltip("The nested prefab_deckSelect, opened to pick a seat's deck.")]
    public initScript_DeckBuilderLibrary deckSelect;

    public initScript_DuelSeat Seat(int index) => index == 0 ? seat0 : seat1;

    // Explicitly sets initial panel visibility on first open regardless of prefab preview state.
    public void PrepareInitialVisibility()
    {
        if (headerPanel != null) headerPanel.gameObject.SetActive(true);
        if (footerPanel != null) footerPanel.gameObject.SetActive(true);
        if (setupPanel != null) setupPanel.gameObject.SetActive(true);
        if (deckSelect != null)
        {
            foreach (var dropdown in deckSelect.GetComponentsInChildren<TMP_Dropdown>(true))
                if (dropdown.template != null) dropdown.template.gameObject.SetActive(false);
            if (deckSelect.libraryPageRoot != null) deckSelect.libraryPageRoot.gameObject.SetActive(false);
        }
        if (settings != null)
        {
            if (settings.rulesSelect != null) settings.rulesSelect.template.gameObject.SetActive(false);
            if (settings.banlistSelect != null) settings.banlistSelect.template.gameObject.SetActive(false);
            settings.settingsRoot.gameObject.SetActive(true);
            settings.opponentLabelRow.gameObject.SetActive(true);
            settings.opponentSelect.gameObject.SetActive(true);
            settings.opponentSelect.template.gameObject.SetActive(false);
            settings.difficultySelect.gameObject.SetActive(true);
            settings.difficultySelect.template.gameObject.SetActive(false);
            seat1.playerRow.gameObject.SetActive(true);
            seat1.selectDeckButton.gameObject.SetActive(true);
            settings.randomDeckButton.gameObject.SetActive(true);
        }
    }
}
