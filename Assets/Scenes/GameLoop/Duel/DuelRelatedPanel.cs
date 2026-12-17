using UnityEngine;

// Lists the cards related to the previewed card. The panel root is this GameObject.
[DisallowMultipleComponent]
public sealed class DuelRelatedPanel : MonoBehaviour
{
    [Tooltip("Opens the panel for the previewed card. It may sit outside the panel.")]
    public scr_SelectableText openButton;
    public scr_HoverableText title;
    public scr_SelectableText closeButton;
    [Tooltip("Rows are added here.")]
    public RectTransform rows;
}
