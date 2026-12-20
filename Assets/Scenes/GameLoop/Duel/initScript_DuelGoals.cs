using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Shared endboard goal editor subsection on DuelGoals.prefab (used by Canvas_Duel and Canvas_DeckBuilder).
[DisallowMultipleComponent]
public sealed class initScript_DuelGoals : MonoBehaviour
{
    [Header("Header and toolbar")]
    public RectTransform titleRow;
    public scr_HoverableText titleLabel;
    public RectTransform nameRow;
    public TMP_InputField nameInput;
    public scr_HoverableText readOnlyNameLabel;
    public RectTransform toolsRow;
    public scr_SelectableText activeButton;
    public scr_SelectableText newButton;
    public scr_SelectableText editButton;
    public scr_SelectableText applyButton;
    public scr_SelectableText deleteButton;
    public scr_SelectableText closeButton;

    [Header("Presets")]
    public RectTransform presetsTitleRow;
    public scr_HoverableText presetsTitleLabel;
    public RectTransform presetsPane;
    public RectTransform presetsContent;

    [Header("Left column (summons, hints, requirements)")]
    public RectTransform summonsRow;
    public scr_SelectableText unlimitedButton;
    public scr_SelectableText fiveButton;
    public scr_SelectableText summonsLessButton;
    public scr_HoverableText summonsLabel;
    public scr_SelectableText summonsMoreButton;

    public RectTransform hintsTitleRow;
    public scr_HoverableText hintsTitleLabel;
    public RectTransform hintsPane;
    public RectTransform hintsContent;
    public scr_HoverableText hintsHelpLabel;
    public RectTransform hintToolsRow;
    public scr_SelectableText addHintButton;

    public RectTransform requirementsTitleRow;
    public scr_HoverableText requirementsTitleLabel;
    public RectTransform requirementsPane;
    public RectTransform requirementsContent;
    public scr_HoverableText conditionsHeadingLabel;

    public RectTransform modifyRow;
    public scr_SelectableText modifyLessButton;
    public scr_HoverableText quantityLabel;
    public scr_SelectableText modifyMoreButton;
    public scr_SelectableText removeButton;

    [Header("Board column")]
    public Texture2D matTexture;
    public RectTransform statusRow;
    public scr_HoverableText statusLabel;
    public RectTransform mirrorRow;
    public scr_SelectableText switchBoardButton;
    public scr_SelectableText mirrorBoardButton;
    public RawImage finalBoardImage;
    public RectTransform finalOppBack;
    public RectTransform finalOppFront;
    public RectTransform finalShared;
    public RectTransform finalFront;
    public RectTransform finalBack;
    public RectTransform targetsRow;
    public RectTransform positionRow;
    public scr_SelectableText ownButton;
    public scr_SelectableText opponentButton;
    public scr_SelectableText attachedButton;
    public scr_SelectableText asMonsterButton;
    public scr_SelectableText anyHostButton;
    public scr_SelectableText chooseHostButton;
    public scr_SelectableText cancelButton;

    [Header("Deck column")]
    public RectTransform cardsTitleRow;
    public scr_HoverableText cardsTitleLabel;
    public scr_SelectableText backToDeckButton;
    public RectTransform cardsPane;
    public RectTransform cardsContent;
    public RectTransform childrenTitleRow;
    public scr_HoverableText childrenTitleLabel;
    public RectTransform childrenPane;
    public RectTransform childrenContent;
}
