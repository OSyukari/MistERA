using UnityEngine;

// Subsection of Canvas_DeckBuilder: deck editor page (Main/Extra/Side strips, header actions, catalog search).
[DisallowMultipleComponent]
public sealed class initScript_DeckBuilderEditor : MonoBehaviour
{
    [Header("Page and header")]
    public RectTransform editorPageRoot;
    public RectTransform deckHeaderRow;
    public scr_SelectableText saveDeckButton;
    public scr_SelectableText copyDeckButton;
    public scr_SelectableText deckInfoButton;
    public scr_SelectableText testHandButton;
    public scr_SelectableText undoEditButton;

    [Header("Deck strips")]
    public scr_HoverableText mainCountLabel;
    public scr_HoverableText mainStatsLabel;
    public RectTransform mainCards;
    public scr_HoverableText extraCountLabel;
    public scr_HoverableText editorNoticeLabel;
    public RectTransform extraCards;
    public scr_HoverableText sideCountLabel;
    public scr_HoverableText deckStatusLabel;
    public RectTransform sideCards;

    [Header("Catalog and search")]
    public scr_HoverableText searchTitleLabel;
    public scr_HoverableText searchSummaryLabel;
    public scr_SelectableText filtersButton;
    public scr_SelectableText clearSearchButton;
    public scr_inputFieldLink searchBarInput;
    public scr_SelectableText clearQueryButton;
    public RectTransform inventoryRow;
    public scr_SelectableText ownershipFilterButton;
    public scr_SelectableText workshopButton;
    public scr_SelectableText craftMissingButton;
    public RectTransform catalogPane;
    public RectTransform catalogContent;
    public RectTransform customCatalog;
    public RectTransform regularCatalog;
}
