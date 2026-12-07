using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Cellphone app icon tile. Click &amp; hover events are attached directly to selfRect
/// (no scr_SelectableText required). Supports optional notification badge.
/// </summary>
public class scr_phone_appicon : MonoBehaviour
{
    public RectTransform selfRect;
    public Image icon;
    public scr_HoverableText appname;

    [Header("Optional Notification Badge")]
    public GameObject badge;
    public TMP_Text badgeText;

    private Action onClick;
    private Func<bool> canClick;
    private Func<string> getTooltip;
    private bool isInteractable = true;
    private Color baseIconColor = Color.white;
    private bool capturedBaseColor = false;

    public void SetDisplay(Sprite iconSprite, string displayName)
    {
        if (icon != null && iconSprite != null)
        {
            icon.sprite = iconSprite;
            icon.gameObject.SetActive(true);
        }

        if (appname != null)
        {
            appname.SetText(displayName ?? "");
        }
    }

    public void SetBadge(int count)
    {
        if (badge != null) badge.SetActive(count > 0);
        if (badgeText != null) badgeText.text = count > 99 ? "99+" : count.ToString();
    }

    /// <summary>
    /// Attaches click and hover handling onto selfRect (or this GameObject if selfRect is null).
    /// </summary>
    public void Bind(Action onClickAction, Func<bool> isValidCheck = null, Func<string> tooltipProvider = null)
    {
        onClick = onClickAction;
        canClick = isValidCheck;
        getTooltip = tooltipProvider;

        if (icon != null && !capturedBaseColor)
        {
            baseIconColor = icon.color;
            capturedBaseColor = true;
        }

        GameObject targetObj = selfRect != null ? selfRect.gameObject : gameObject;
        var handler = targetObj.GetComponent<AppIconPointerHandler>();
        if (handler == null) handler = targetObj.AddComponent<AppIconPointerHandler>();
        handler.owner = this;

        Refresh();
    }

    public void Refresh()
    {
        isInteractable = canClick == null || canClick();

        if (icon != null)
        {
            if (!capturedBaseColor)
            {
                baseIconColor = icon.color;
                capturedBaseColor = true;
            }
            icon.color = isInteractable
                ? baseIconColor
                : new Color(baseIconColor.r * 0.5f, baseIconColor.g * 0.5f, baseIconColor.b * 0.5f, baseIconColor.a * 0.65f);
        }

        if (appname != null && getTooltip != null)
        {
            appname.SetExternalTooltip(getTooltip() ?? "");
        }
    }

    internal void HandleClick(PointerEventData eventData)
    {
        if (eventData != null && eventData.button == PointerEventData.InputButton.Right)
        {
            GetComponentInParent<scr_panel_Cellphone>()?.HandleRightClick(eventData);
            return;
        }
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
        Refresh();
        if (!isInteractable) return;
        onClick?.Invoke();
    }

    internal void HandleHoverEnter()
    {
        if (icon != null && isInteractable)
        {
            icon.color = Color.Lerp(baseIconColor, Color.white, 0.2f);
        }
        if (appname != null && getTooltip != null)
        {
            appname.SetExternalTooltip(getTooltip() ?? "");
        }
    }

    internal void HandleHoverExit()
    {
        if (icon != null && isInteractable)
        {
            icon.color = baseIconColor;
        }
    }

    private class AppIconPointerHandler : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public scr_phone_appicon owner;

        public void OnPointerClick(PointerEventData eventData)
        {
            owner?.HandleClick(eventData);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            owner?.HandleHoverEnter();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            owner?.HandleHoverExit();
        }
    }
}
