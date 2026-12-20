using UnityEngine;
using TMPro;

// Root of prefab_deckSelect: the deck library shared by every deck selection UI.
// Canvas_DeckBuilder browses decks to edit them. Canvas_DuelSetup picks a seat's deck with it.
[DisallowMultipleComponent]
public sealed class initScript_DeckBuilderLibrary : MonoBehaviour
{
    [Header("Page")]
    public RectTransform libraryPageRoot;
    [Tooltip("Closes a deck picker. Hidden in the deck builder, which has its own exit.")]
    public scr_SelectableText closeButton;
    [Tooltip("Deck builder only.")]
    public scr_SelectableText newDeckButton;

    [Header("Deck lists")]
    public GameObject deckEntryPrefab;
    public scr_HoverableText customHeadingLabel;
    public RectTransform customDeckListContent;
    public scr_HoverableText presetHeadingLabel;
    public RectTransform presetDeckListContent;
    public scr_HoverableText libraryEmptyLabel;

    [Header("Preview column")]
    [Tooltip("Deck builder only.")]
    public scr_SelectableText editDeckButton;
    public scr_HoverableText previewMainTitleLabel;
    public RectTransform previewMainCards;
    public scr_HoverableText previewExtraTitleLabel;
    public RectTransform previewExtraCards;
    public scr_HoverableText previewSideTitleLabel;
    public RectTransform previewSideCards;

    // Only the signature fan of this sidebar is used. The info pane shows the selected deck read-only.
    [Header("Deck sidebar")]
    public initScript_DeckBuilderSidebar deckSidebar;
    public initScript_DeckBuilderInfo deckInfo;

    // Titles (filter decks, rules, banlist) are prefab text.
    [Header("Deck filters")]
    public scr_SelectableText reloadDecksButton;
    public scr_SelectableText ruleAnyButton;
    public scr_SelectableText ruleMasterButton;
    public scr_SelectableText ruleEraOcgButton;
    public TMP_Dropdown banlistFilterDropdown;
    public scr_SelectableText clearFiltersButton;
}
