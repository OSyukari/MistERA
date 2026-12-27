using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class scr_Canvas_DummyMenuTest : scr_Menu, IPointerClickHandler
{
    public const string PrefabAssetPath = "Assets/Scenes/GameLoop/Console/Canvas_DummyMenuTest.prefab";

    [SerializeField] public TMP_Text titleText;
    [SerializeField] public TMP_Text metricsText;
    [SerializeField] public RectTransform panelMain;
    [SerializeField] public RectTransform markerTL;
    [SerializeField] public RectTransform markerTR;
    [SerializeField] public RectTransform markerBL;
    [SerializeField] public RectTransform markerBR;

    protected override void Awake()
    {
        base.Awake();
        button_alwaysValid = new ButtonValidator_AlwaysTrue(this);
    }

    public override void Initialize()
    {
        base.Initialize();

        buttonsByID.Clear();
        validatorsByID.Clear();

        foreach (scr_SelectableText button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            switch (button.optionID)
            {
                case -9999: // exit
                case 1001:  // refresh metrics
                    button.Initialize(this, button_alwaysValid);
                    break;
                default:
                    break;
            }
            if (button.optionID != -1 && button.Validator != null && !buttonsByID.ContainsKey(button.optionID))
            {
                buttonsByID.Add(button.optionID, button);
                validatorsByID.Add(button.optionID, button.Validator);
            }
        }

        ValidateAll();
    }

    protected override void Start()
    {
        base.Start();
        if (!initialized) Initialize();
        RefreshMetrics();
    }

    protected override void OnEnable()
    {
        if (panelMain != null) panelMain.gameObject.SetActive(true);
        if (markerTL != null) markerTL.gameObject.SetActive(true);
        if (markerTR != null) markerTR.gameObject.SetActive(true);
        if (markerBL != null) markerBL.gameObject.SetActive(true);
        if (markerBR != null) markerBR.gameObject.SetActive(true);
        if (initialized)
        {
            ValidateAll();
            RefreshMetrics();
        }
    }

    public void RefreshMetrics()
    {
        if (metricsText == null) return;
        Canvas.ForceUpdateCanvases();

        var rootCanvas = m_Canvas != null ? m_Canvas.rootCanvas : GetComponentInParent<Canvas>()?.rootCanvas;
        var scaler = rootCanvas != null ? rootCanvas.GetComponent<CanvasScaler>() : null;

        var sb = new StringBuilder(256);
        sb.AppendLine($"Screen: {Screen.width} x {Screen.height} (aspect {(Screen.height > 0 ? (float)Screen.width / Screen.height : 0f):F3})");
        if (rootCanvas != null)
        {
            var pr = rootCanvas.pixelRect;
            sb.AppendLine($"RootCanvas: {rootCanvas.name} | pixelRect={pr.width:F0}x{pr.height:F0} | scaleFactor={rootCanvas.scaleFactor:F4}");
        }
        if (scaler != null)
        {
            sb.AppendLine($"CanvasScaler: mode={scaler.uiScaleMode} | ref={scaler.referenceResolution.x:F0}x{scaler.referenceResolution.y:F0} | matchMode={scaler.screenMatchMode} | match={scaler.matchWidthOrHeight:F2}");
        }
        if (panelMain != null)
        {
            var r = GetScreenRect(panelMain);
            sb.AppendLine($"Panel_Main: x={r.x:F1}, y={r.y:F1}, w={r.width:F1}, h={r.height:F1}");
        }
        metricsText.text = sb.ToString();
    }

    static Rect GetScreenRect(RectTransform rt)
    {
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        var canvas = rt.GetComponentInParent<Canvas>();
        Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
        Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        for (int i = 0; i < 4; i++)
        {
            Vector2 sp = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
            if (sp.x < min.x) min.x = sp.x;
            if (sp.y < min.y) min.y = sp.y;
            if (sp.x > max.x) max.x = sp.x;
            if (sp.y > max.y) max.y = sp.y;
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.rawPointerPress != null && eventData.rawPointerPress.GetComponent<scr_Canvas_DummyMenuTest>() != null)
        {
            CloseSelf();
        }
        else if (eventData.button == PointerEventData.InputButton.Right && UtilityEX.isClickBelowDragThreshold(eventData))
        {
            CloseSelf();
        }
    }

    public override void Notify(int optionID)
    {
        switch (optionID)
        {
            case -9999:
                CloseSelf();
                return;
            case 1001:
                RefreshMetrics();
                break;
            default:
                break;
        }
        ValidateAll();
    }

    void CloseSelf()
    {
        if (scr_System_SceneManager.current != null)
        {
            scr_System_SceneManager.current.UnloadLastCanvasFromScene();
        }
        else
        {
            Destroy(gameObject);
        }
    }

#if UNITY_EDITOR
    public static scr_Canvas_DummyMenuTest Open()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<RectTransform>(PrefabAssetPath);
        if (prefab == null)
        {
            Debug.LogError($"dummymenu: prefab not found at {PrefabAssetPath}");
            return null;
        }

        RectTransform parent = null;
        if (scr_System_CampaignManager.current != null && scr_System_CampaignManager.current.CanvasAnchor != null)
        {
            parent = scr_System_CampaignManager.current.CanvasAnchor.PanelAnchor_AlwaysEnable;
        }
        if (parent == null)
        {
            var menuHandler = FindFirstObjectByType<MenuHandler>();
            if (menuHandler != null) parent = menuHandler.PanelAnchor_AlwaysEnable != null ? menuHandler.PanelAnchor_AlwaysEnable : menuHandler.PanelAnchor;
        }

        RectTransform instanceRect;
        if (scr_System_SceneManager.current != null)
        {
            instanceRect = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab, parent);
        }
        else
        {
            instanceRect = Instantiate(prefab, parent, false);
            instanceRect.localScale = Vector3.one;
            instanceRect.anchorMin = Vector2.zero;
            instanceRect.anchorMax = Vector2.one;
            instanceRect.offsetMin = Vector2.zero;
            instanceRect.offsetMax = Vector2.zero;
        }

        var menu = instanceRect.GetComponent<scr_Canvas_DummyMenuTest>();
        if (menu != null)
        {
            menu.gameObject.SetActive(true);
            menu.RefreshMetrics();
            Debug.Log($"Dummy menu opened: Screen={Screen.width}x{Screen.height}");
        }
        return menu;
    }
#endif
}
