using UnityEngine;
using UnityEngine.EventSystems;

// Serialized layout shared by standalone movements and the detail line under a card action.
public sealed class DuelHistoryMovement : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public scr_HoverableText heading;
    public RectTransform route, sourceGroup, destinationGroup;
    public DuelHistoryIcon source, destination;
    public scr_HoverableText sourceLabel, arrow, destinationLabel, position;
    private bool hovered;

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) => hovered = false;

    private void OnDisable()
    {
        DismissHover();
        hovered = false;
    }

    private void DismissHover()
    {
        if (!hovered) return;
        heading.DismissTooltip();
        sourceLabel.DismissTooltip();
        arrow.DismissTooltip();
        destinationLabel.DismissTooltip();
        position.DismissTooltip();
    }

    public void Bind(RectTransform parent, string title, string from, string direction, string to,
        string detail, string tooltip)
    {
        DismissHover();
        transform.SetParent(parent, false);
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        route.gameObject.SetActive(from != null || to != null);
        sourceGroup.gameObject.SetActive(from != null);
        destinationGroup.gameObject.SetActive(to != null);
        Set(heading, title);
        Set(sourceLabel, from);
        Set(arrow, from != null && to != null ? direction : null);
        Set(destinationLabel, to);
        Set(position, detail);

        void Set(scr_HoverableText label, string value)
        {
            label.gameObject.SetActive(!string.IsNullOrEmpty(value));
            label.SetText(value);
            label.SetExternalTooltip(tooltip);
        }
    }
}
