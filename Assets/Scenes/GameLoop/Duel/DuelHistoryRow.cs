using UnityEngine;
using UnityEngine.EventSystems;

// One pooled event. Links after the first own a flat list inside the first link's indent.
public sealed class DuelHistoryRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public RectTransform mainLine;
    public scr_HoverableText message;
    public RectTransform indentedActions, flatActions;
    private string lastTooltip;
    private bool hovered;

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) => hovered = false;

    private void OnDisable()
    {
        if (hovered && message != null) message.DismissTooltip();
        hovered = false;
        lastTooltip = null;
    }

    public void Begin(Transform parent, string text, string tooltip)
    {
        transform.SetParent(parent, false);
        transform.SetAsLastSibling();
        indentedActions.gameObject.SetActive(false);
        flatActions.gameObject.SetActive(false);
        mainLine.gameObject.SetActive(true);
        message.gameObject.SetActive(true);
        gameObject.SetActive(true);
        if (hovered && lastTooltip != tooltip) message.DismissTooltip();
        lastTooltip = tooltip;
        message.SetText(text);
        message.SetExternalTooltip(tooltip);
    }
}
