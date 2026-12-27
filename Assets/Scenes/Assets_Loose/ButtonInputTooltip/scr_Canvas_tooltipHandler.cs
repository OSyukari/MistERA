using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using System;

public class scr_Canvas_tooltipHandler : MonoBehaviour
{
    public RectTransform TextPopup_Prefab_01;

    private Camera m_Camera;
    private Canvas m_Canvas;

    private RectTransform m_TextPopup_RectTransform;
    private TextMeshProUGUI m_TextPopup_TMPComponent;
    private scr_UpdateHandler updateHandler;

    void Start()
    {
        m_Canvas = GetComponent<Canvas>();

        // Get a reference to the camera if Canvas Render Mode is not ScreenSpace Overlay.
        if (m_Canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            m_Camera = null;
        else
            m_Camera = m_Canvas.worldCamera;

        m_TextPopup_RectTransform = Instantiate(TextPopup_Prefab_01) as RectTransform;
        m_TextPopup_RectTransform.SetParent(m_Canvas.transform, false);
        m_TextPopup_TMPComponent = m_TextPopup_RectTransform.GetComponentInChildren<TextMeshProUGUI>();
        m_TextPopup_TMPComponent.OnPreRenderText += DuelCardDetails.DrawHeaderRules;
        m_TextPopup_RectTransform.gameObject.SetActive(false);

        m_TextPopup_TMPComponent.text = ""; // initialize to prevent null

        updateHandler = scr_UpdateHandler.current;
        updateHandler.Observer_PreUpdateTime += UpdateNotice;
    }

    private void UpdateNotice()
    {
        NotifyExit();
    }

    private void OnDestroy()
    {
        if (!ReferenceEquals(updateHandler, null))
        {
            updateHandler.Observer_PreUpdateTime -= UpdateNotice;
            updateHandler = null;
        }
    }

    float x_offset, y_offset;
    int anchor_x, anchor_y;
    Vector3 worldPointInRectangle;

    public void NotifyHover(TextMeshProUGUI m_TextMeshPro, string text)
    {
        if (text.Length < 1) return;
        else if (text == "\n") return;
        m_TextPopup_TMPComponent.text += LocalizeDictionary.QueryThenParse(text);

        var rootCanvas = m_Canvas != null ? m_Canvas.rootCanvas : null;
        float scaleFactor = (rootCanvas != null && rootCanvas.scaleFactor > 0f) ? rootCanvas.scaleFactor : 1f;
        x_offset = 15.0f * scaleFactor;
        y_offset = -15.0f * scaleFactor;
        anchor_x = 0;
        anchor_y = 1;

        int maxCanvasWidth = Math.Max(100, (int)((Screen.width * 0.4f) / scaleFactor));
        m_TextPopup_RectTransform.sizeDelta = new Vector2(Math.Clamp((int)(m_TextPopup_TMPComponent.preferredWidth * 1.3f), 100, maxCanvasWidth), m_TextPopup_TMPComponent.preferredHeight);

        float popupWidthPx = m_TextPopup_RectTransform.sizeDelta.x * scaleFactor;
        float popupHeightPx = m_TextPopup_RectTransform.sizeDelta.y * scaleFactor;

        if (Input.mousePosition.x + x_offset + popupWidthPx > Screen.width)
        {
            anchor_x = 1;
            x_offset = -x_offset;
        }

        if (Input.mousePosition.y + y_offset - popupHeightPx < 50f * scaleFactor)
        {
            anchor_y = 0;
            y_offset = -y_offset;
        }
        m_TextPopup_RectTransform.anchorMin = new Vector2(anchor_x, anchor_y);
        m_TextPopup_RectTransform.anchorMax = new Vector2(anchor_x, anchor_y);
        m_TextPopup_RectTransform.pivot = new Vector2(anchor_x, anchor_y);

        Vector2 targetScreen = new Vector2(Input.mousePosition.x + x_offset, Input.mousePosition.y + y_offset);
        float minScreenX = anchor_x == 1 ? popupWidthPx : 0f;
        float maxScreenX = anchor_x == 1 ? Screen.width : Math.Max(0f, Screen.width - popupWidthPx);
        float minScreenY = anchor_y == 1 ? popupHeightPx : 0f;
        float maxScreenY = anchor_y == 1 ? Screen.height : Math.Max(0f, Screen.height - popupHeightPx);
        targetScreen.x = Mathf.Clamp(targetScreen.x, minScreenX, maxScreenX);
        targetScreen.y = Mathf.Clamp(targetScreen.y, minScreenY, maxScreenY);

        RectTransformUtility.ScreenPointToWorldPointInRectangle(m_TextMeshPro.rectTransform, targetScreen, m_Camera, out worldPointInRectangle);
        m_TextPopup_RectTransform.position = worldPointInRectangle;
        m_TextPopup_RectTransform.SetSiblingIndex(m_Canvas.transform.childCount - 1);

        m_TextPopup_TMPComponent.SetLayoutDirty();
    }

    private void LateUpdate()
    {
        if (m_TextPopup_TMPComponent.text.Length < 1) m_TextPopup_RectTransform.gameObject.SetActive(false);
        else m_TextPopup_RectTransform.gameObject.SetActive(true);
    }

    public void NotifyExit()
    {
        if (m_TextPopup_TMPComponent == null) return;
        m_TextPopup_TMPComponent.text = "";
    }
}
