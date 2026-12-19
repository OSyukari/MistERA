using System.Collections;
using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;
/// <summary>
/// Detect mouse over text and send Dictionary Query to Canvas for display.
/// 
/// TMPRO guide https://www.youtube.com/watch?v=xm6rVhFqTVU
/// </summary>
public class scr_HoverableText : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
{
    bool updating = false;
    /*
    public void LateUpdate()
    {
        if (updating)
        {
            RefreshHover();
            if (!TMP_TextUtilities.IsIntersectingRectTransform(m_TextMeshPro.rectTransform, Input.mousePosition, m_Camera))
            {
                updating = false;
                lastTrackedIndex = -1;
                //Debug.Log("OnPointerExit");
                Handler.NotifyExit(); 
            }
        }
    }*/
    public RectTransform SelfRect { get { return this.GetComponent<RectTransform>(); } } 

    scr_Canvas_tooltipHandler Handler;
    private Canvas m_Canvas;
    private Camera m_Camera;
    private TextMeshProUGUI m_TextMeshPro;
   // int linkIndex;
    TMP_LinkInfo linkInfo;
    string tooltip;
    string tooltip_custom;
    string tooltip_external = null;
    protected scr_SelectableText button;
    private string holder;

    int lastTrackedIndex = -1;

    // A truncated filename may lose the closing TMP link tag. Use the selector's hit area instead.
    public bool UseButtonBounds { get; set; }

    private void RefreshHover()
    {
        // The EventSystem can reach a label enabled earlier in the same frame, before its Start has run.
        if (Handler == null) ResolveCanvas();
        if (Handler == null) return;
        if (UseButtonBounds && button != null)
        {
            if (lastTrackedIndex != -1 || Handler == null) return;
            lastTrackedIndex = 0;
            Handler.NotifyExit();
            string message = button.GetCustomTooltip();
            if (!string.IsNullOrEmpty(message)) Handler.NotifyHover(m_TextMeshPro, message);
            return;
        }
        //Debug.Log("Input Mouse Position : " + Input.mousePosition.ToString());
        int linkIndex = TMP_TextUtilities.FindIntersectingLink(m_TextMeshPro, Input.mousePosition, m_Camera);
        //linkIndex = 0;  // this is bad. but. hey. what can I do ?
        //if (TMP_TextUtilities.FindIntersectingLink(m_TextMeshPro, Input.mousePosition, m_Camera) != -1) Debug.Log("OnPointerEnter, linkIndex [" + linkIndex + "]");
        if (linkIndex != -1 && lastTrackedIndex != linkIndex)
        //if (m_TextMeshPro.textInfo.linkInfo.Length > 0)
        {
            Handler.NotifyExit();
            lastTrackedIndex = linkIndex;

            linkInfo = m_TextMeshPro.textInfo.linkInfo[linkIndex];
           // tooltip = scr_System_tooltipDictionary.current.FindEntry(linkInfo.GetLinkID() as string);
            tooltip = LocalizeDictionary.QueryThenParse(linkInfo.GetLinkID() as string);
            //Debug.Log("OnPointerEnter, linkIndex [" + linkIndex + "] linkInfo[" + linkInfo + "] tooltip[" + tooltip + "]");
            if (button) tooltip_custom = button.GetCustomTooltip();
            else tooltip_custom = null;

            string[] s = new string[3];
            s[0] = tooltip;
            s[1] = tooltip_custom;
            s[2] = tooltip_external;

           // holder = String.Join("\n", s);

            holder = ((tooltip != null && tooltip.Length > 0) ? tooltip : "") + ((tooltip_custom != null && tooltip_custom.Length > 0) ? (tooltip != null && tooltip.Length > 0? "\n":"") + tooltip_custom : "" )+ ((tooltip_external != null && tooltip_external.Length > 0) ? ((tooltip != null && tooltip.Length > 0 || (tooltip_custom != null && tooltip_custom.Length > 0)) ? "\n" : "") + tooltip_external : "");

            if (holder.Length > 0)
            {
                Handler.NotifyHover(m_TextMeshPro, holder);
            }
        }
    }

    public void SetExternalTooltip(string s)
    {
        this.tooltip_external = s;
    }


    public void OnPointerMove(PointerEventData eventData)
    {
        //Debug.Log("OnPointerMove");
        RefreshHover();
    }
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (UseButtonBounds) RefreshHover();
        updating = true;
        //Debug.Log("OnPointerEnter");

    }
    public void OnPointerExit(PointerEventData eventData)
    {
        DismissTooltip();
    }

    /// <summary>
    /// Clears any tooltip currently shown for this element and resets hover tracking. Shared by the normal
    /// pointer-exit case and by a click's dismiss call - a click never raises OnPointerExit on its own,
    /// especially when it destroys/replaces the button under the mouse (e.g. navigating within the same
    /// canvas), which otherwise leaves the last hovered tooltip orphaned on screen.
    /// </summary>
    public void DismissTooltip()
    {
        updating = false;
        lastTrackedIndex = -1;
        if (Handler != null) Handler.NotifyExit();
    }

    void Awake()
    {
        this.m_TextMeshPro = GetComponent<TextMeshProUGUI>();
        this.button = GetComponent<scr_SelectableText>();
        if (button == null)
        {
            // An explicit clear before Awake must not restore the prefab's preview caption.
            string caption = hasPendingText || replaceText != "" ? replaceText : m_TextMeshPro.text;
            m_TextMeshPro.text = string.IsNullOrEmpty(caption) ? "" : LocalizeDictionary.QueryThenParse(caption);
        }
        this.m_TextMeshPro.font = scr_System_CentralControl.current.Font;
        this.m_TextMeshPro.UpdateFontAsset();
        this.m_TextMeshPro.verticalAlignment = VerticalAlignmentOptions.Geometry;
/*
        this.m_TextMeshPro.enableAutoSizing = true;
        this.m_TextMeshPro.fontSizeMax = 24;
        this.m_TextMeshPro.fontSizeMin = 8;
        this.m_TextMeshPro.verticalAlignment = VerticalAlignmentOptions.Middle;*/
    }

    void Start()
    {
        ResolveCanvas();
        /*
        this.m_TextMeshPro.text = scr_System_Serializer.current.Dictionary.Parse(this.m_TextMeshPro.text);

        this.m_TextMeshPro.enableAutoSizing = true;
        this.m_TextMeshPro.fontSizeMax = 24;
        this.m_TextMeshPro.fontSizeMin = 8;
        this.m_TextMeshPro.verticalAlignment = VerticalAlignmentOptions.Middle;*/
    }

    private void ResolveCanvas()
    {
        m_Canvas = gameObject.GetComponentInParent<Canvas>(true);
        if (m_Canvas == null) return;
        Handler = m_Canvas.GetComponent<scr_Canvas_tooltipHandler>();
        m_Camera = m_Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : m_Canvas.worldCamera;
    }

    void OnEnable()
    {
        //this.m_TextMeshPro.text = scr_System_Serializer.current.Dictionary.Parse(this.m_TextMeshPro.text);
    }

    public string replaceText = "";
    private bool hasPendingText;
    public string Text
    {
        get
        {
            return this.GetComponent<TMP_Text>().text;
        }
    }
    public void SetText(string text, bool leadingSpace = false, string link = "", bool dictParse = false)
    {
        if (this.m_TextMeshPro == null || this.m_TextMeshPro.text == null)
        {
            // fallback
            hasPendingText = true;
            replaceText = text ?? "";
            return;
        }
        if (text == null) text = "";
        if (dictParse) text = LocalizeDictionary.QueryThenParse(text);
        //Debug.LogError(text);
        //if (link == "" || link == "trait_neutral" || link.Length < 1)
        //{
        this.m_TextMeshPro.text = "<link=" + link + ">" + (leadingSpace ? " " : "")  + text + "</link>";
        //}
        //else
        //{
           // this.m_TextMeshPro.text = "<link=" + link + ">" + (leadingSpace ? " " : "") + "<u>" + text + "</u></link>";
        //}
       
    }

    public void SetColor(Color32 color)
    {
        this.m_TextMeshPro.color = color;
    }
}
