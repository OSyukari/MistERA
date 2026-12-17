using UnityEngine;

// Subsection of Canvas_DeckBuilder: deck library list, preview strips, and shared library filters.
[DisallowMultipleComponent]
public sealed class initScript_DeckBuilderLibrary : MonoBehaviour
{
    [Header("Page and header")]
    public RectTransform libraryPageRoot;
    public RectTransform libraryHeaderRow;
    public scr_HoverableText libraryHeaderTitle;
    public scr_HoverableText libraryNoticeLabel;
    public scr_SelectableText newDeckButton;

    [Header("Deck list")]
    public RectTransform deckListContent;
    public RectTransform deckHeadingRow;
    public scr_HoverableText defaultHeadingLabel;
    public scr_HoverableText libraryEmptyLabel;

    [Header("Preview column")]
    public scr_HoverableText previewMainTitleLabel;
    public RectTransform previewMainCards;
    public scr_HoverableText previewExtraTitleLabel;
    public RectTransform previewExtraCards;
    public scr_HoverableText previewSideTitleLabel;
    public RectTransform previewSideCards;

    [Header("Library filters")]
    public initScript_DuelLibraryFilters libraryFilters;
}
