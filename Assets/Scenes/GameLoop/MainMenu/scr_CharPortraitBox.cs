using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum PortraitOverlayAnchor
{
    None,
    Center,
    TopLeft,
    TopCenter,
    TopRight,
    MiddleLeft,
    MiddleRight,
    BottomLeft,
    BottomCenter,
    BottomRight
}

public struct PortraitOverlayDraw
{
    public Sprite Sprite;
    public PortraitOverlayAnchor Anchor;
    public float OffsetX;
    public float OffsetY;
    public float Scale;
}

public class scr_CharPortraitBox : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private scr_System_CampaignManager campaignManager;

    public Image picture;
    public Image picture_landscape;
    public CanvasGroup picture_landscape_group;
    /// <summary>
    /// Optional, on the picture object. Used (stretch to fit) for image portraits whose x/y/size offsets are all default (0).
    /// Keep it disabled in the prefab: its anchors are recorded on Awake and restored when manual offsets are used.
    /// </summary>
    public AspectRatioFitter picture_fitter;
    [SerializeField] private bool envelopeImages;
    // Only the deck editor sidebar supplies a card with a native portrait canvas.
    internal DuelCardView deckPreview;
    internal DuelCardView cardView;
    bool cardFallback;

    // A neutral portrait may reuse the last draw without starting another coroutine.
    // Recheck both on binding and on completion, including cached load failures.
    internal void RefreshCardPortrait()
    {
        if (cardView == null || currentlyRunning != null || _pendingRedraw) return;
        var slot = isShowingLandscape ? picture_landscape : picture;
        bool image = currentHandler is PortraitManager.CharaPortrait_Image or PortraitManager.CharaPortrait_ImageSprite;
        if (image && !isShowingWebp && !isShowingWebpLandscape &&
            (slot == null || slot.sprite == null || slot.sprite == SpriteAsset.transparent ||
             AssetsLoader.IsPlaceholder(slot.sprite.texture)))
        {
            if (slot != null) slot.sprite = SpriteAsset.transparent;
            cardFallback = true;
            cardView.ShowPortraitFallback();
        }
        else if (cardFallback)
        {
            cardFallback = false;
            cardView.SetPortrait(true);
            RefreshDeckFrame(currentHandler);
        }
    }
    protected Vector2 _pictureAnchorMin, _pictureAnchorMax;
    public scr_SpineLoader spineLoader;
    /// <summary>
    /// Optional animated .webp player: its own slot, a sibling of picture laid out like it (same anchors/pivot in the prefab).
    /// Activated only while it draws/shows; every other draw path deactivates it. Its optional fitter is used like picture_fitter
    /// (keep it disabled in the prefab). Null: animated webp is drawn as its first frame through picture.
    /// </summary>
    public scr_WebpPlayer webpPlayer;
    /// <summary>
    /// Optional animated .webp player for the landscape slot: inside picture_landscape_group, covering picture_landscape (fixed, no offsets).
    /// While it shows, the group is visible (isShowingLandscape) and picture_landscape is deactivated.
    /// Null: landscape animated webp is drawn as its first frame through picture_landscape.
    /// </summary>
    public scr_WebpPlayer webpPlayer_landscape;
    protected bool _showingWebp = false;
    protected bool _showingWebpLandscape = false;
    protected Vector2 _webpAnchorMin, _webpAnchorMax;
    protected RectTransform WebpRect { get { return webpPlayer == null ? null : webpPlayer.transform as RectTransform; } }
    public Transform spineRect { get { return (spineLoader == null ? null : spineLoader.GetLoaderRect); } }

    public RectTransform box_Xray;
    public RectTransform box_lust;
    public RectTransform box_ovum;

    public bool InvertXAxis = false;

    public bool isCurrentTargetBox = false;
    public bool isCurrentTargetEXBox = false;
    public bool isCombatBox = false;
    public bool isDuelBox;
    public bool isBannerBox = false;

    // Start is called before the first frame update
    protected Character_Trainable currentChara = null;

    private void Awake()
    {
        if (picture_fitter != null && picture != null)
        {
            _pictureAnchorMin = picture.rectTransform.anchorMin;
            _pictureAnchorMax = picture.rectTransform.anchorMax;
        }
        if (webpPlayer != null && webpPlayer.fitter != null)
        {
            _webpAnchorMin = WebpRect.anchorMin;
            _webpAnchorMax = WebpRect.anchorMax;
        }

        if (isCurrentTargetBox || isCurrentTargetEXBox) campaignManager = scr_System_CampaignManager.current;

        if (isCurrentTargetBox)
        {
            campaignManager.Observer_CurrentTarget += ReadCurrentChar;
            campaignManager.Observer_LogsCharaChange += ReadCurrentLogImage;
            campaignManager.Observer_CurrentViewMode += OnVMChange;
            campaignManager.Observer_UpdateCurrentTargetAnchor += OnAnchorChange;
            campaignManager.Observer_CurrentTargetClick += OnPointerClick;
            campaignManager.Observer_Peek += OnPeek;
            if (!isBannerBox) campaignManager.CurrentTarget_Box = this;
        }
        if (isCurrentTargetEXBox)
        {
            campaignManager.Observer_CurrentTargetEX += ReadCurrentChar;
            campaignManager.Observer_UpdateCurrentTargetAnchor += OnAnchorChange;
            if(!isBannerBox) campaignManager.CurrentTargetEX_Box = this;
        }
    }

    bool firstInit = true;

    bool active = true;

    private void Start()
    {
       // box_lust.gameObject.SetActive(false);
       // box_Xray.gameObject.SetActive(false);
       // ActivateOvumBox(false);

        if ((isCurrentTargetBox || isCurrentTargetEXBox)
            && portrait == null
            && scr_System_CampaignManager.current != null
            && scr_System_CampaignManager.current.FindInstanceByID(0) != null)
        {
            InitializeWithArgument(0);
        }
    }

    
    private void OnAnchorChange(PortraitManager.CharaPortrait p)
    {
        if (this.currentHandler != p) return;
        UpdateAnchor(p);
    }

    /// <summary> a peek (scr_System_CampaignManager.PeekCharacter): that character's activity portrait; ended (-1): the target's again </summary>
    private void OnPeek(int refID)
    {
        ReadCurrentChar(refID >= 0 ? refID : scr_System_CampaignManager.current.CurrentTargetRef, true);
    }

    private void OnVMChange(ViewMode vm, bool lockView)
    {
        if (this.isCurrentTargetBox && vm == ViewMode.View_Room) ReadCurrentChar(scr_System_CampaignManager.current.CurrentTargetRef, false);
    }

    Coroutine equipmentRefresh;
    PortraitManager equipmentRefreshPortrait;

    internal void QueueEquipmentRefresh(PortraitManager changedPortrait)
    {
        if (portrait != changedPortrait) return;
        if (campaignManager.CurrentViewMode != ViewMode.View_Room)
        {
            LogEquipmentRefresh("skipped outside room", changedPortrait);
            return;
        }

        equipmentRefreshPortrait = changedPortrait;
        if (!isActiveAndEnabled)
        {
            LogEquipmentRefresh("deferred while hidden", changedPortrait);
            return;
        }
        if (equipmentRefresh == null) equipmentRefresh = StartCoroutine(RefreshEquipmentAfterChanges());
    }

    void LogEquipmentRefresh(string reason, PortraitManager source)
    {
        if (scr_System_CentralControl.current?.LogPrefs.DLog_Portraits == true)
            Debug.Log($"Portrait equipment refresh {reason} actor={source.Owner?.RefID} view={campaignManager.CurrentViewMode} displayed=[{currentPortrait}]");
    }

    IEnumerator RefreshEquipmentAfterChanges()
    {
        // Outfit changes can update several equipment slots before the final outfit is ready.
        yield return null;
        equipmentRefresh = null;
        ApplyEquipmentRefresh();
    }

    bool ApplyEquipmentRefresh()
    {
        var changedPortrait = equipmentRefreshPortrait;
        equipmentRefreshPortrait = null;
        if (changedPortrait == null) return false;
        if (portrait != changedPortrait || campaignManager.CurrentViewMode != ViewMode.View_Room)
        {
            LogEquipmentRefresh("discarded after target or view change", changedPortrait);
            return false;
        }
        LogEquipmentRefresh("applying", changedPortrait);
        CheckCharaChange(changedPortrait);
        return true;
    }

    private bool _pendingRedraw;
    int pendingRoomTarget = -1;
    bool pendingRoomForce;

    private void OnEnable()
    {
        if (pendingRoomTarget >= 0)
        {
            int id = pendingRoomTarget;
            pendingRoomTarget = -1;
            if (campaignManager.CurrentViewMode == ViewMode.View_Room)
            {
                if (equipmentRefreshPortrait != null) LogEquipmentRefresh("superseded by room target", equipmentRefreshPortrait);
                equipmentRefreshPortrait = null;
                _pendingRedraw = false;
                ReadCurrentChar(id, pendingRoomForce);
                return;
            }
        }
        if (ApplyEquipmentRefresh())
        {
            _pendingRedraw = false;
            return;
        }
        if (!_pendingRedraw || portrait == null) return;
        _pendingRedraw = false;
        if (isCombatBox || isDuelBox)
        {
            // Hiding the canvas can interrupt a load after the handler was selected.
            // Force the next draw even if it resolves to the same cached path.
            currentHandler = null;
            if (isDuelBox) portrait.DrawPortrait(this);
            else CombatRefresh(null, true);
            return;
        }
        var cm = scr_System_CampaignManager.current;
        if (!isCurrentTargetBox && !isCurrentTargetEXBox && cm != null)
        {
            var previous = cm.CurrentTargetEXPortrait;
            try { CheckCharaChange(portrait); }
            finally { cm.CurrentTargetEXPortrait = previous; }
        }
        else
        {
            CheckCharaChange(portrait);
        }
    }

    private void OnDisable()
    {
        if (equipmentRefresh != null) StopCoroutine(equipmentRefresh);
        equipmentRefresh = null;
        // Preserve the requested owner until re-enable. The next draw still
        // checks the bound target and view before replacing a message portrait.
        if (equipmentRefreshPortrait != null) LogEquipmentRefresh("interrupted", equipmentRefreshPortrait);
        if (currentlyRunning != null)
        {
            _pendingRedraw = true;
            currentlyRunning = null;
        }
    }

    private void ReadCurrentLogImage(PortraitManager id, I_hasPortrait handler)
    {
        //Debug.Log("ReadCurrentChar");
        if (id == null) return;
        else if (!this.gameObject.activeInHierarchy) return;
        else if (scr_System_CampaignManager.current.CurrentViewMode != ViewMode.View_Logs) return;
        else CheckCharaChange(id, handler);
    }

    private void ReadCurrentChar(int id, bool foceUpdate)
    {
        //Debug.Log("ReadCurrentChar");
        if (id == -1) return;
        if (isCurrentTargetBox && campaignManager.CurrentViewMode != ViewMode.View_Room) return;
        if (!gameObject.activeInHierarchy)
        {
            if (isCurrentTargetBox && !isBannerBox)
            {
                pendingRoomTarget = id;
                pendingRoomForce = foceUpdate;
            }
            return;
        }
        //else if (scr_System_CampaignManager.current.CurrentViewMode == ViewMode.View_Logs) return;

        if (foceUpdate)
        {
            currentHandler = null;
            currentPortrait = "";
            spriteClickVariant = 0;
            spriteClickValues = null;
        }
        CheckCharaChange(id);
    }
    /*
    Character_Trainable chara { get
        {
            if (chara_refID < 0) return null;
            return scr_System_CampaignManager.current.FindInstanceByID(chara_refID);
        } }*/

    //int chara_refID = -1;
    PortraitManager portrait = null;
    /// <summary>Portrait manager this box draws (the target, or a peeked character).</summary>
    public PortraitManager Portrait { get { return portrait; } }
   // Canvas canvas = null;
    public bool InitializeWithArgument(int refID)
    {
        if (refID < 0) return false;
        CheckCharaChange(refID);
        return true;
    }
    public bool InitializeWithArgument(Character_Trainable chara)
    {
        if (chara == null) return false;
        CheckCharaChange(chara);
        return true;
    }

    /// <summary> Draws a portrait without a character, such as an owner-less preview built from a definition (PortraitManager.InitFromTemplate) </summary>
    public bool InitializePreview(PortraitManager preview)
    {
        if (preview == null) return false;
        CheckCharaChange(preview);
        return true;
    }

    public bool InitializeWithArgument(Character_SerializableBase template)
    {
        if (template == null)
        {
# if UNITY_EDITOR
            Debug.LogError("error serialized base null");
#endif
            return false;
        }
        else
        {
            CheckCharaChange(template.Portrait);
            return true;
        }
    }


    PortraitManager PreviousRef = null;

    private void CheckCharaChange(int refID)
    {
        //Debug.Log($"CheckCharaChange {refID}");
        var chara = scr_System_CampaignManager.current.FindInstanceByID(refID);
        CheckCharaChange(chara == null ? null : chara.PortraitManager);
    }
    private void CheckCharaChange(Character_Trainable chara)
    {
        CheckCharaChange(chara == null ? null : chara.PortraitManager);
    }

    public Coroutine currentlyRunning = null;

    /// <summary>
    /// True while the landscape slot is the visible image (every draw path sets the group alpha).
    /// Landscape images are fixed: no offsets, no drag.
    /// </summary>
    public bool isShowingLandscape { get { return picture_landscape_group != null && picture_landscape_group.alpha > 0; } }

    internal void RefreshDeckFrame(PortraitManager.CharaPortrait p)
    {
        if (deckPreview != null)
            deckPreview.SetPortraitFrame(!isShowingLandscape && p is PortraitManager.CharaPortrait_Image && !HasDefaultOffsets(p));
    }

    public void UpdateAnchor(PortraitManager.CharaPortrait p)
    {
        if (picture == null || picture.rectTransform == null) return;
        RefreshDeckFrame(p);
        if (isShowingLandscape) return;
        //Debug.Log($"update anchor {x} {y} {size}");
        if (isShowingWebp)
        {
            UpdateWebpAnchor(p);
        }
        else if (UsePictureFitter(p))
        {
            picture.rectTransform.localScale = Vector3.one;
            picture.rectTransform.anchoredPosition = Vector2.zero;
            picture_fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            picture_fitter.aspectRatio = picture.sprite.rect.width / picture.sprite.rect.height;
            picture_fitter.enabled = true;
            picture.rectTransform.localPosition = new Vector3(picture.rectTransform.localPosition.x, picture.rectTransform.localPosition.y, 0);
        }
        else
        {
            if (picture_fitter != null)
            {
                // fitter stretches the anchors, put them back before manual offsets
                picture_fitter.enabled = false;
                picture.rectTransform.anchorMin = _pictureAnchorMin;
                picture.rectTransform.anchorMax = _pictureAnchorMax;
            }
            // size 0 marks "auto" (fitter); without the fitter fall back to native size
            float size = Mathf.Approximately(p.portrait_offset_size, 0) ? 1 : p.portrait_offset_size;
            picture.SetNativeSize();
            picture.rectTransform.localScale = new Vector3(size, size, size);
            picture.rectTransform.anchoredPosition = new Vector2(p.portrait_offset_x, p.portrait_offset_y);
            picture.rectTransform.localPosition = new Vector3(picture.rectTransform.localPosition.x, picture.rectTransform.localPosition.y, 0);

            if (this.spineRect != null)
            {
                spineRect.localScale = new Vector3(size, size, size);
                spineRect.position = new Vector2(p.portrait_offset_x, p.portrait_offset_y);
                spineRect.localPosition = new Vector3(picture.rectTransform.localPosition.x, picture.rectTransform.localPosition.y, 0);
            }
        }

        ApplyPortraitFlip(p);
    }

    private void ApplyPortraitFlip(PortraitManager.CharaPortrait handler)
    {
        if (spineLoader != null)
            spineLoader.SelfRect.localScale = new Vector3(InvertXAxis && handler.AllowXAxisFlip ? -1 : 1, 1, 1);
    }

    /// <summary>
    /// Image portraits use the fitter with default offsets or when the containing frame requests it.
    /// Layered sprite portraits (ImageSprite) also use the fitter when envelopeImages is enabled (e.g. card frames),
    /// while keeping native offsets and uniform scale in standard portrait boxes.
    /// </summary>
    protected bool UsePictureFitter(PortraitManager.CharaPortrait p)
    {
        if (picture_fitter == null || picture.sprite == null || picture.sprite.rect.height <= 0) return false;
        if (p is PortraitManager.CharaPortrait_Image) return (envelopeImages && deckPreview == null) || HasDefaultOffsets(p);
        return envelopeImages && p is PortraitManager.CharaPortrait_ImageSprite;
    }

    protected internal static bool HasDefaultOffsets(PortraitManager.CharaPortrait p)
    {
        return Mathf.Approximately(p.portrait_offset_x, 0) && Mathf.Approximately(p.portrait_offset_y, 0) && Mathf.Approximately(p.portrait_offset_size, 0);
    }

    /// <summary>Same layout rules as the picture slot (fitter for image portraits with default offsets, or image/ImageSprite when envelopeImages is set; else native size + offsets), on the webp slot.</summary>
    protected void UpdateWebpAnchor(PortraitManager.CharaPortrait p)
    {
        // size unknown while the player reloads (eg. box re-enabled): keep the current layout, it is still valid
        if (webpPlayer.Height <= 0) return;
        var rect = WebpRect;
        var fitter = webpPlayer.fitter;
        bool useFitter = fitter != null && (p is PortraitManager.CharaPortrait_Image
            ? ((envelopeImages && deckPreview == null) || HasDefaultOffsets(p))
            : (envelopeImages && p is PortraitManager.CharaPortrait_ImageSprite));
        if (useFitter)
        {
            rect.localScale = Vector3.one;
            rect.anchoredPosition = Vector2.zero;
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = (float)webpPlayer.Width / webpPlayer.Height;
            fitter.enabled = true;
        }
        else
        {
            if (fitter != null)
            {
                // fitter stretches the anchors, put them back before manual offsets
                fitter.enabled = false;
                rect.anchorMin = _webpAnchorMin;
                rect.anchorMax = _webpAnchorMax;
            }
            float size = Mathf.Approximately(p.portrait_offset_size, 0) ? 1 : p.portrait_offset_size;
            rect.sizeDelta = new Vector2(webpPlayer.Width, webpPlayer.Height);  // native size
            rect.localScale = new Vector3(size, size, size);
            rect.anchoredPosition = new Vector2(p.portrait_offset_x, p.portrait_offset_y);
        }
        rect.localPosition = new Vector3(rect.localPosition.x, rect.localPosition.y, 0);
    }

    /// <summary>True while the portrait webp slot is the visible portrait (offsets apply).</summary>
    public bool isShowingWebp { get { return _showingWebp && webpPlayer != null; } }
    /// <summary>True while the landscape webp player is the visible portrait (fixed, isShowingLandscape is also true).</summary>
    public bool isShowingWebpLandscape { get { return _showingWebpLandscape && webpPlayer_landscape != null; } }

    /// <summary>True while either webp player is showing this path (it is not in the sprite cache, so redraw checks use this).</summary>
    public bool IsShowingWebp(string path)
    {
        return (isShowingWebp && webpPlayer.CurrentPath == path)
            || (isShowingWebpLandscape && webpPlayer_landscape.CurrentPath == path);
    }

    /// <summary>The path is an animated webp and this box has a player for that slot. Otherwise it is drawn as a still image.</summary>
    public bool CanPlayAnimatedWebp(string path, bool landscape)
    {
        var player = landscape ? webpPlayer_landscape : webpPlayer;
        return player != null && (!landscape || picture_landscape_group != null) && PortraitImageInfo.IsAnimatedWebp(path);
    }

    /// <summary>
    /// Plays an animated webp in the portrait or landscape webp slot. The previous portrait stays visible until
    /// the first frame is ready (the player keeps its RawImage hidden until then), then every other slot is hidden.
    /// On failure only that player is stopped and deactivated, nothing else is touched and IsShowingWebp stays false,
    /// so the caller can fall back to a still draw. Portrait offsets are not applied here (call UpdateAnchor after).
    /// </summary>
    public IEnumerator DrawAnimatedWebp(string path, bool landscape)
    {
        var player = landscape ? webpPlayer_landscape : webpPlayer;
        player.gameObject.SetActive(true);
        player.Play(path);
        yield return ShowWebpSlot(player, landscape);
    }

    /// <summary>This box has a webp player for that slot (animated layered portraits play there).</summary>
    public bool CanPlayAnimatedComposite(bool landscape)
    {
        var player = landscape ? webpPlayer_landscape : webpPlayer;
        return player != null && (!landscape || picture_landscape_group != null);
    }

    /// <summary>
    /// Plays a layered portrait with animated .webp layers (CharaPortrait_ImageSprite) in the portrait or landscape webp slot.
    /// Same contract as DrawAnimatedWebp; IsShowingWebp(recipe.Key) is true on success.
    /// </summary>
    public IEnumerator DrawAnimatedComposite(AnimatedCompositeRecipe recipe, bool landscape)
    {
        var player = landscape ? webpPlayer_landscape : webpPlayer;
        player.gameObject.SetActive(true);
        player.PlayComposite(recipe);
        yield return ShowWebpSlot(player, landscape);
    }

    IEnumerator ShowWebpSlot(scr_WebpPlayer player, bool landscape)
    {
        while (player.IsBusy) yield return null;

        if (!player.IsShowing)
        {
            StopWebpPlayer(player);
            if (landscape) _showingWebpLandscape = false;
            else _showingWebp = false;
            yield break;
        }

        picture.gameObject.SetActive(false);
        ClearSpriteOverlays();
        HideSpine();
        if (landscape)
        {
            StopWebpPlayer(webpPlayer);
            _showingWebp = false;
            _showingWebpLandscape = true;
            if (picture_landscape != null) picture_landscape.gameObject.SetActive(false);
            picture_landscape_group.alpha = 1;
        }
        else
        {
            StopWebpPlayer(webpPlayer_landscape);
            _showingWebpLandscape = false;
            if (picture_landscape != null) picture_landscape.gameObject.SetActive(true);
            if (picture_landscape_group != null) picture_landscape_group.alpha = 0;
            _showingWebp = true;
        }
    }

    public void HideSpine()
    {
        if (spineLoader != null) spineLoader.HideAllAnimators();
    }

    /// <summary>
    /// Stops and deactivates both webp players (frees their decoders and textures) and gives the landscape slot back to
    /// picture_landscape. Called by every non-webp draw.
    /// </summary>
    public void HideWebp()
    {
        _showingWebp = false;
        _showingWebpLandscape = false;
        StopWebpPlayer(webpPlayer);
        StopWebpPlayer(webpPlayer_landscape);
        if (picture_landscape != null) picture_landscape.gameObject.SetActive(true);
        ClearSpriteOverlays();
    }

    private readonly List<Image> _spriteOverlays = new List<Image>();

    public void ClearSpriteOverlays()
    {
        for (int i = 0; i < _spriteOverlays.Count; i++)
        {
            if (_spriteOverlays[i] != null) _spriteOverlays[i].gameObject.SetActive(false);
        }
    }

    public void SetSpriteOverlays(IList<PortraitOverlayDraw> overlays)
    {
        if (envelopeImages || overlays == null || overlays.Count == 0 || picture == null || picture.transform.parent == null)
        {
            ClearSpriteOverlays();
            return;
        }

        Transform parent = picture.transform.parent;
        int baseSibling = picture.transform.GetSiblingIndex() + 1;

        for (int i = 0; i < overlays.Count; i++)
        {
            var ov = overlays[i];
            Image img = GetOrCreateSpriteOverlay(i, parent);
            if (ov.Sprite == null)
            {
                img.gameObject.SetActive(false);
                continue;
            }

            img.sprite = ov.Sprite;
            img.SetNativeSize();
            RectTransform rt = img.rectTransform;
            Vector2 anchor = OverlayAnchorToVector2(ov.Anchor);
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            float scale = Mathf.Approximately(ov.Scale, 0f) ? 1f : ov.Scale;
            rt.localScale = new Vector3(scale, scale, 1f);
            rt.anchoredPosition = new Vector2(ov.OffsetX, ov.OffsetY);
            rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0f);
            img.transform.SetSiblingIndex(Mathf.Min(baseSibling + i, parent.childCount - 1));
            img.gameObject.SetActive(true);
        }

        for (int i = overlays.Count; i < _spriteOverlays.Count; i++)
        {
            if (_spriteOverlays[i] != null) _spriteOverlays[i].gameObject.SetActive(false);
        }
    }

    private Image GetOrCreateSpriteOverlay(int index, Transform parent)
    {
        while (_spriteOverlays.Count <= index)
        {
            var go = new GameObject($"SpriteOverlay_{_spriteOverlays.Count}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            go.SetActive(false);
            _spriteOverlays.Add(img);
        }
        return _spriteOverlays[index];
    }

    private static Vector2 OverlayAnchorToVector2(PortraitOverlayAnchor anchor)
    {
        switch (anchor)
        {
            case PortraitOverlayAnchor.TopLeft:      return new Vector2(0f, 1f);
            case PortraitOverlayAnchor.TopCenter:    return new Vector2(0.5f, 1f);
            case PortraitOverlayAnchor.TopRight:     return new Vector2(1f, 1f);
            case PortraitOverlayAnchor.MiddleLeft:   return new Vector2(0f, 0.5f);
            case PortraitOverlayAnchor.MiddleRight:  return new Vector2(1f, 0.5f);
            case PortraitOverlayAnchor.BottomLeft:   return new Vector2(0f, 0f);
            case PortraitOverlayAnchor.BottomCenter: return new Vector2(0.5f, 0f);
            case PortraitOverlayAnchor.BottomRight:  return new Vector2(1f, 0f);
            case PortraitOverlayAnchor.Center:
            default:                                 return new Vector2(0.5f, 0.5f);
        }
    }

    protected static void StopWebpPlayer(scr_WebpPlayer player)
    {
        if (player == null) return;
        player.Stop();
        player.gameObject.SetActive(false);
    }

    private void CheckCharaChange(PortraitManager newPortrait, I_hasPortrait handler = null)
    {
        if (portrait != newPortrait || handler != null) { spriteClickVariant = 0; spriteClickValues = null; }
        portrait = newPortrait;
        if (portrait != null)
        {
            //Debug.Log($"drawing portrait for {newPortrait.Owner.RefID}");
            if (!isCombatBox)
            {
                if (isBannerBox)
                {
                    portrait.DrawBanner(this);
                }
                else portrait.DrawPortrait(this, handler);
            }
        }
        else
        {
            Debug.LogError("error portrait null");
        }
    }

    public void CombatRefresh(I_StatsManager stats, bool forceRefresh = false)
    {
        if (!isCombatBox || portrait == null) return;
        portrait.DrawCombatPortrait(stats, this, forceRefresh);
    }

    // Rebuilding the board must not restart an animation or reroll a preview.
    internal void ShowDuelPortrait(PortraitManager source)
    {
        if (source != null && ReferenceEquals(portrait, source) && gameObject.activeSelf) return;
        ClearPortrait();
        // Generated portrait handlers need the game's template registry.
        bool visible = source != null && scr_System_CentralControl.current != null && source.HasAnyPortrait;
        gameObject.SetActive(visible);
        if (!visible) return;
        portrait = source;
        source.DrawPortrait(this);
    }

    private PortraitManager.CharaPortrait_Image pendingDuelStill;

    // The card-art cache owns this sprite. Never register it with the portrait texture cache.
    internal System.Action<int, Sprite> BeginDuelStill(PortraitManager.CharaPortrait_Image image)
    {
        ShowDuelPortrait(null);
        pendingDuelStill = image;
        return (_, sprite) =>
        {
            if (this == null || pendingDuelStill != image) return;
            pendingDuelStill = null;
            if (sprite == null) return;
            gameObject.SetActive(true);
            picture.sprite = sprite;
            picture.gameObject.SetActive(true);
            UpdateAnchor(image);
        };
    }

    internal void ClearPortrait()
    {
        pendingDuelStill = null;
        if (currentlyRunning != null) StopCoroutine(currentlyRunning);
        currentlyRunning = null;
        _pendingRedraw = false;
        portrait = null;
        currentHandler = null;
        currentPortrait = _storedPortrait = "";
        spriteClickVariant = 0;
        spriteClickValues = null;
        spriteDrawState = null;
        HideWebp();
        HideSpine();
        picture.gameObject.SetActive(false);
        picture.sprite = null;
        if (picture_landscape != null) picture_landscape.sprite = null;
        if (picture_landscape_group != null) picture_landscape_group.alpha = 0;
    }

    public void Draw(IEnumerator routine)
    {
        if (currentlyRunning != null)
        {
            StopCoroutine(currentlyRunning);
            currentlyRunning = null;
        }
        if (!isActiveAndEnabled)
        {
            _pendingRedraw = true;
            mouseOver = false;
            updateImage();
            return;
        }
        _pendingRedraw = false;
        _storedPortrait = this.currentPortrait;
        bool finished = false;
        IEnumerator DrawToCompletion()
        {
            try { yield return routine; }
            finally
            {
                finished = true;
                currentlyRunning = null;
            }
        }
        var running = StartCoroutine(DrawToCompletion());
        // Cached Spine draws may finish synchronously, before StartCoroutine returns its handle.
        currentlyRunning = finished ? null : running;
        mouseOver = false;
        updateImage();
    }

    string _storedPortrait = "";

    public void NotifyEndDraw()
    {
        if (isCurrentTargetBox && scr_System_CentralControl.current?.LogPrefs.DLog_Portraits == true)
            Debug.Log($"Portrait displayed actor={portrait?.Owner?.RefID} handler={currentHandler?.GetType().Name} path=[{currentPortrait}]");
        // Landscape handlers bypass UpdateAnchor but share the same mirrored parent.
        if ((isCombatBox || isDuelBox) && isShowingLandscape && currentHandler != null) ApplyPortraitFlip(currentHandler);
        if (_storedPortrait != "" && currentPortrait != _storedPortrait)
        {
            // the character's icon may still show the same texture (ImageSprite composite without icon_crop): keep it
            if ((isCurrentTargetBox || isCombatBox) && !(portrait != null && portrait.IsIconPath(_storedPortrait)))
                scr_System_CentralControl.current.UnloadTextureCache(_storedPortrait);
        }
        _storedPortrait = "";
        currentlyRunning = null;
        RefreshCardPortrait();
    }

    public PortraitManager.CharaPortrait currentHandler = null;
    public string currentPortrait = "";
    /// <summary>Transient click variant for CharaPortrait_ImageSprite. Zero is the default portrait.</summary>
    [System.NonSerialized] public int spriteClickVariant;
    /// <summary>Tree ImageSprite configs: debug panel choices, axis name -> value; null / missing axis = decided by the config defaults.</summary>
    [System.NonSerialized] public Dictionary<string, string> spriteClickValues;
    /// <summary>Tree ImageSprite configs: the last draw's chosen value per axis and supported combinations.</summary>
    [System.NonSerialized] public ImageSpriteDrawState spriteDrawState;


    void OnDestroy()
    {
        if (!ReferenceEquals(campaignManager, null))
        {
            campaignManager.Observer_CurrentTarget -= ReadCurrentChar;
            campaignManager.Observer_LogsCharaChange -= ReadCurrentLogImage;
            campaignManager.Observer_CurrentViewMode -= OnVMChange;
            campaignManager.Observer_CurrentTargetClick -= OnPointerClick;
            campaignManager.Observer_Peek -= OnPeek;
            campaignManager.Observer_CurrentTargetEX -= ReadCurrentChar;
            // Both target roles can register the same anchor callback in Awake.
            campaignManager.Observer_UpdateCurrentTargetAnchor -= OnAnchorChange;
            campaignManager.Observer_UpdateCurrentTargetAnchor -= OnAnchorChange;
            if (ReferenceEquals(campaignManager.CurrentTargetEX_Box, this)) campaignManager.CurrentTargetEX_Box = null;
            if (ReferenceEquals(campaignManager.CurrentTarget_Box, this)) campaignManager.CurrentTarget_Box = null;
            campaignManager = null;
        }
    }

    //public RectTransform prefab_Canvas_charaDetail;
    scr_Menu_CharaDetail detail;

    void OnPointerClick()
    {
        if (portrait != null && isCurrentTargetBox) portrait.ActivityClick(this);
    }

    bool mouseOver;
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (mouseOver != true)
        {
            //picture.gameObject.SetActive(true);
            //picture_AA.gameObject.SetActive(false);
            mouseOver = true;
            updateImage();

        }

    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (mouseOver != false)
        {
            //picture.gameObject.SetActive(false);
            //picture_AA.gameObject.SetActive(true);
            mouseOver = false;

            updateImage();
        }

    }

    /// <summary>
    /// This updates the extended UI (currently disabled)
    /// </summary>
    private void updateImage()
    {
        if (isDuelBox) return;
        if (portrait == null)
        {
            Debug.Log("updateImage null portrait disabling");
            picture.gameObject.SetActive(false);
            HideSpine();
            HideWebp();
            return;
        }

        if (scr_System_CentralControl.current.adult)
        {
            box_lust.gameObject.SetActive(true);
        }

        if (scr_System_CentralControl.current.xray_mode > 0 && scr_System_CampaignManager.current.XrayMode)
        {
            box_Xray.gameObject.SetActive(true);
            switch (scr_System_CentralControl.current.xray_mode)
            {
                case (XRay_Mode.widget_first):
                    if (mouseOver) xray_eratw();
                    else xray_widget();
                    break;
                default:
                    xray_none();
                    break;
            }
            if (box_ovum.gameObject.activeInHierarchy) ActivateOvumBox(true);
        }
        else
        {
            box_lust.gameObject.SetActive(false);
            box_Xray.gameObject.SetActive(false);
            ActivateOvumBox(false);
        }

        //ScaleStatBar(hp, chara.Stats.HP);
        //ScaleStatBar(mp, chara.Stats.MP);
        //ScaleStatBar(st, chara.Stats.Stamina);
        //ScaleStatBar(en, chara.Stats.Energy);

        //Debug.Log("refresh character " + chara.FirstName + " hp " + chara.Stats.HP.Value + "/" + chara.Stats.HP.MaxValue + " mp "+chara.Stats.MP.Value+"/"+ chara.Stats.MP.MaxValue+" st "+ chara.Stats.Stamina.Value+"/"+ chara.Stats.Stamina.MaxValue+" en "+ chara.Stats.Energy.Value+"/"+ chara.Stats.Energy.MaxValue);
    }

    public RectTransform hp, mp, st, en;

    private void xray_widget()
    {
        xray_B.GetComponent<Image>().sprite = null;
        xray_W.GetComponent<Image>().sprite = null;


        if (true)//chara.Template.isMale && !scr_System_CentralControl.current.gay)
        {
            xray_A.GetComponent<Image>().sprite = null;
            xray_M.GetComponent<Image>().sprite = null;
        }
        else
        {
           // Utility.LoadSprite(XraySprite.widget_ass0, xray_A.GetComponent<Image>());
          //  Utility.LoadSprite(XraySprite.widget_oral0, xray_M.GetComponent<Image>());
        }

        if (false)//chara.Template.isFemale)
        {
            ActivateOvumBox(true);
           // Utility.LoadSprite(XraySprite.rjw_egg1, box_ovum.GetComponent<Image>());
           // Utility.LoadSprite(XraySprite.widget_vag1, xray_V.GetComponent<Image>());
        }
        else
        {
            ActivateOvumBox(false);
            xray_V.GetComponent<Image>().sprite = null;
        }

    }

    private void ActivateOvumBox(bool toggle)
    {

        if (false)//toggle)
        {
            /*
            box_ovum.gameObject.SetActive(true);
            if (chara.Womb != null)
            {
                if (chara.Womb.State == MenstruationStatus.PreOvulation) Utility.LoadSprite(XraySprite.rjw_ovary3, box_ovum.GetComponent<Image>());
                else if (chara.Womb.State == MenstruationStatus.Ovulation) Utility.LoadSprite(XraySprite.rjw_egg1, box_ovum.GetComponent<Image>());
                else if (chara.Womb.State == MenstruationStatus.Insemination) Utility.LoadSprite(XraySprite.rjw_eggInseminate3, box_ovum.GetComponent<Image>());
                else if (chara.Womb.State == MenstruationStatus.Pregnant) Utility.LoadSprite(XraySprite.rjw_eggPlanted, box_ovum.GetComponent<Image>());
                else Utility.LoadSprite(null, box_ovum.GetComponent<Image>());
            }
            else
            {
                Utility.LoadSprite(null, box_ovum.GetComponent<Image>());
            }
            */
        }
        else
        {
            box_ovum.gameObject.SetActive(false);
        }
    }

    private void xray_eratw()
    {
        xray_B.GetComponent<Image>().sprite = null;
        xray_M.GetComponent<Image>().sprite = null;

        /*
        if (chara.Template.isMale && !scr_System_CentralControl.current.gay) xray_A.GetComponent<Image>().sprite = null;
        else Utility.LoadSprite(XraySprite.eratw_a1, xray_A.GetComponent<Image>());

        if (chara.Template.isFemale)
        {
            ActivateOvumBox(true);
            Utility.LoadSprite(XraySprite.rjw_egg1, box_ovum.GetComponent<Image>());
            Utility.LoadSprite(XraySprite.eratw_w1, xray_W.GetComponent<Image>());
            Utility.LoadSprite(XraySprite.eratw_v1, xray_V.GetComponent<Image>());
        }
        else
        {
            ActivateOvumBox(false);
            xray_W.GetComponent<Image>().sprite = null;
            xray_V.GetComponent<Image>().sprite = null;
        }*/
    }


    private void xray_none()
    {
        ActivateOvumBox(false);
        xray_A.GetComponent<Image>().sprite = null;
        xray_B.GetComponent<Image>().sprite = null;
        xray_M.GetComponent<Image>().sprite = null;
        xray_W.GetComponent<Image>().sprite = null;
        xray_V.GetComponent<Image>().sprite = null;
    }

    public RectTransform xray_B, xray_M, xray_W, xray_V, xray_A;

    
}
