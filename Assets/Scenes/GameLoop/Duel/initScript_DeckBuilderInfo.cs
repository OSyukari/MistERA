using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

// Subsection of Canvas_DeckBuilder: Deck Info panel and Copy Deck name dialog.
[DisallowMultipleComponent]
public sealed class initScript_DeckBuilderInfo : MonoBehaviour
{
    [Header("Deck info panel")]
    public RectTransform infoPaneRoot;
    public RectTransform infoMenuContent;
    public scr_HoverableText infoNameLabel;
    public scr_menu_inputField deckNameInput;
    public scr_HoverableText infoDescriptionLabel;
    public scr_menu_inputField deckCommentInput;
    public scr_HoverableText infoRulesLabel;
    public TMP_Dropdown rulesetDropdown;
    public scr_HoverableText infoBanlistLabel;
    public TMP_Dropdown banlistDropdown;
    public scr_HoverableText infoSignaturesLabel;
    public RectTransform signatureNamesRow;
    public scr_HoverableText signatureName0;
    public scr_HoverableText signatureName1;
    public scr_HoverableText signatureName2;
    public scr_SelectableText clearSignature0;
    public scr_SelectableText clearSignature1;
    public scr_SelectableText clearSignature2;
    public scr_HoverableText infoLine0Label;
    public scr_HoverableText infoLine1Label;
    public scr_HoverableText infoLine2Label;

    [Header("Copy name dialog")]
    public RectTransform namePaneRoot;
    public scr_HoverableText nameHeaderTitle;
    public scr_HoverableText namePromptLabel;
    public scr_HoverableText nameNoticeLabel;
    public TMP_InputField copyNameInput;
    public scr_SelectableText closeNameButton;
    public scr_SelectableText confirmNameButton;

    public scr_HoverableText SignatureNameLabel(int slot) => slot switch
    {
        0 => signatureName0,
        1 => signatureName1,
        2 => signatureName2,
        _ => null
    };

    public scr_SelectableText ClearSignatureButton(int slot) => slot switch
    {
        0 => clearSignature0,
        1 => clearSignature1,
        2 => clearSignature2,
        _ => null
    };

    public scr_HoverableText InfoLine(int index) => index switch
    {
        0 => infoLine0Label,
        1 => infoLine1Label,
        2 => infoLine2Label,
        _ => null
    };

    public void SetCopyName(string name)
    {
        copyNameInput.DeactivateInputField();
        var events = EventSystem.current;
        var module = events != null ? events.currentInputModule : null;
        string pending = module != null ? module.input.compositionString : Input.compositionString;
        copyNameInput.onSelect.RemoveListener(BeginCopyEdit);
        copyNameInput.readOnly = !string.IsNullOrEmpty(pending);
        if (copyNameInput.readOnly) copyNameInput.onSelect.AddListener(BeginCopyEdit);
        copyNameInput.text = name;
    }

    private void BeginCopyEdit(string _)
    {
        copyNameInput.readOnly = false;
        copyNameInput.onSelect.RemoveListener(BeginCopyEdit);
    }
}
