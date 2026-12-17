using UnityEngine;
using System.Collections.Generic;

// Subsection of Canvas_DeckBuilder: left sidebar (library signatures/details and editor card preview/actions/details).
[DisallowMultipleComponent]
public sealed class initScript_DeckBuilderSidebar : MonoBehaviour
{
    [Header("Library preview")]
    public RectTransform signaturesRoot;
    public RectTransform signatureLeft;
    public RectTransform signatureMiddle;
    public RectTransform signatureRight;
    public RectTransform libraryDetailsPane;
    public RectTransform libraryDetailsContent;
    public scr_HoverableText libraryNameLabel;
    public scr_HoverableText libraryStatusLabel;
    public scr_HoverableText libraryRulesLabel;
    public scr_HoverableText libraryBanlistLabel;
    public scr_HoverableText librarySignaturesLabel;
    public scr_HoverableText libraryDescriptionLabel;
    public scr_HoverableText libraryLine0Label;
    public scr_HoverableText libraryLine1Label;
    public scr_HoverableText libraryLine2Label;

    [Header("Card preview")]
    public RectTransform builderDisplay;
    public prefab_DuelCardView sidebarCard;
    public GameObject sidebarPortraitRoot;
    public scr_CharPortraitBox SidebarPortrait =>
        sidebarPortraitRoot != null ? sidebarPortraitRoot.GetComponent<scr_CharPortraitBox>() : null;

    [Header("Card controls")]
    public RectTransform builderSwitch;
    public scr_HoverableText signatureTitleLabel;
    public List<scr_SelectableText> signatureCards;
    public scr_SelectableText relatedCards;
    public scr_SelectableText useOcgArt;
    public scr_SelectableText useEraArt;
    public scr_SelectableText usePortrait;

    [Header("Copy actions and details")]
    public RectTransform cardCopyActions;
    public scr_SelectableText addCopy;
    public scr_SelectableText removeCopy;
    public RectTransform builderDetailsPane;
    public RectTransform builderDetailsContent;
    public DuelCardDetails cardDetails;

    public scr_HoverableText LibraryLine(int index) => index switch
    {
        0 => libraryLine0Label,
        1 => libraryLine1Label,
        2 => libraryLine2Label,
        _ => null
    };
}
