using TMPro;
using UnityEngine;

// The picker displays a read-only deck summary. Its layout includes inactive input
// controls that must be hidden on every draw, but it has no editor dialogs.
[DisallowMultipleComponent]
public sealed class initScript_DeckPreviewInfo : MonoBehaviour
{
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
}
