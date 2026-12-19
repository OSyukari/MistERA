using TMPro;
using UnityEngine;

// Subsection of Canvas_DeckBuilder: Test Hand page (sample hand, probability categories, and shared combo calculator).
[DisallowMultipleComponent]
public sealed class initScript_DeckBuilderTestHand : MonoBehaviour
{
    [Header("Page and header")]
    public RectTransform testHandPageRoot;
    public RectTransform handHeaderRow;
    public scr_HoverableText handHeaderTitle;

    [Header("Opening hand controls")]
    public scr_HoverableText handCaptionLabel;
    public scr_HoverableText handCountLabel;
    public scr_SelectableText handLess;
    public scr_SelectableText handMore;
    public scr_SelectableText drawAgain;
    public RectTransform sampleCards;
    public RectTransform handResultsContent;
    public scr_HoverableText handEditLabel;
    public scr_SelectableText handClear;
    public scr_SelectableText handAddAny;
    public scr_SelectableText playTestHand;
    public RectTransform handPoolRoot;
    public scr_menu_inputField handPickerInput;
    public RectTransform handPoolContent;

    [Header("Calculator column")]
    public scr_SelectableText probabilityTab;
    public scr_SelectableText comboTab;
    public RectTransform handCalculatorPane;
    public RectTransform handCalculatorContent;
    public scr_HoverableText resultsTitleLabel;
    public scr_HoverableText resultsStatusLabel;
    public scr_HoverableText categoriesTitleLabel;
    public RectTransform categoriesListContent;
    public scr_SelectableText addCategory;
    public scr_SelectableText removeCategory;
    public RectTransform categoryControlsRoot;
    public scr_menu_inputField categoryNameInput;
    public scr_HoverableText requirementsTextLabel;
    public scr_SelectableText minLess;
    public scr_SelectableText minMore;
    public scr_SelectableText maxLess;
    public scr_SelectableText maxMore;
    public scr_HoverableText chooseCardsLabel;
    public RectTransform categoryCardsContent;
    public initScript_DuelCalculator calculator;
}
