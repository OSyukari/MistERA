using UnityEngine;

// Subsection of Canvas_DuelSetup: overlay picker for choosing a deck, opponent, or switching to an active duel.
[DisallowMultipleComponent]
public sealed class initScript_DuelPicker : MonoBehaviour
{
    [Header("Overlay panels")]
    public RectTransform overlayRoot;
    public RectTransform pickerHeader;
    public RectTransform deckTools;
    public RectTransform deckSidebar;
    public RectTransform deckTabs;

    [Header("Deck picker labels and signatures")]
    public RectTransform deckPrefix;
    public RectTransform deckSuffix;
    public RectTransform signatureTitle;
    public RectTransform signatureLeft;
    public RectTransform signatureMiddle;
    public RectTransform signatureRight;
    public RectTransform libraryDetailsTitle;
    public RectTransform libraryDetails;

    [Header("List and controls")]
    public RectTransform menuPane;
    public RectTransform menuContent;
    public scr_SelectableText closeButton;
    public scr_SelectableText customDecksButton;
    public scr_SelectableText presetDecksButton;
    public scr_SelectableText alreadyActiveButton;

    [Header("Library filters")]
    public initScript_DuelLibraryFilters libraryFilters;
}
