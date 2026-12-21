using UnityEngine;
using System.Collections.Generic;

// Subsection of Canvas_DeckBuilder: left sidebar (deck info signatures and editor card preview/actions/details).
[DisallowMultipleComponent]
public sealed class initScript_DeckBuilderSidebar : MonoBehaviour
{
    [Header("Signature fan")]
    public RectTransform signaturesRoot;
    public RectTransform signatureLeft;
    public RectTransform signatureMiddle;
    public RectTransform signatureRight;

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
    public scr_SelectableText editCard;
    public scr_SelectableText deleteCopy;
    public RectTransform builderDetailsPane;
    public RectTransform builderDetailsContent;
    public DuelCardDetails cardDetails;
}
