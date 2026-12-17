using UnityEngine;

// Subsection of Canvas_Duel: card preview sidebar, detail slots, artwork switch, and related cards panel.
[DisallowMultipleComponent]
public sealed class initScript_DuelCardInfo : MonoBehaviour
{
    [Header("Sidebar")]
    public RectTransform cardInfoRoot;
    public RectTransform displayArea;
    public prefab_DuelCardView sidebarCard;
    public GameObject sidebarPortraitRoot;
    public scr_CharPortraitBox SidebarPortrait => sidebarPortraitRoot != null ? sidebarPortraitRoot.GetComponent<scr_CharPortraitBox>() : null;

    [Header("Details")]
    public RectTransform detailsPane;
    public DuelCardDetails cardDetails;
    public scr_HoverableText duelEffectLabel;

    [Header("Artwork switch and related panel")]
    public RectTransform switchRow;
    public scr_SelectableText switchArtworkButton;
    public DuelRelatedPanel relatedPanel;
}
