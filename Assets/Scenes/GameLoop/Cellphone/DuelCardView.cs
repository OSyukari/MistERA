using System.Collections.Generic;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

// The parent tile owns input and character portrait lifetimes.
public sealed class DuelCardView : MonoBehaviour
{
    static prefab_DuelCardView template;
    static readonly Dictionary<string, Color> palette = new Dictionary<string, Color>();

    [Header("Card")]
    [SerializeField] GameObject face;
    [SerializeField] Image plate;
    [SerializeField] Image art;
    [SerializeField] AspectRatioFitter artFit;
    [SerializeField] Vector2 portraitFrameSize;
    [SerializeField] Image portraitStill;
    [SerializeField] RectMask2D portraitMask;
    bool fixedPortraitFrame;
    [SerializeField] Image sleeve;
    [SerializeField] RawImage defaultSleeve;
    [SerializeField] AspectRatioFitter sleeveFit;
    [SerializeField] DuelSleeveCut sleeveCut;
    [SerializeField] DuelSleeveCut defaultSleeveCut;
    internal bool ShowingSetFace { get; private set; }

    [Header("Animated art (optional)")]
    [Tooltip("Child of Art, stretched to fill it. Shows animated illustrations over the still image.")]
    [SerializeField] RawImage motion;
    [Tooltip("Plays the animated illustration. Leave empty to show only still images.")]
    [SerializeField] VideoPlayer motionPlayer;

    public enum DisplayMode { Small, Large }

    [Header("Display")]
    public bool showCardTooltip = true;
    [SerializeField] DisplayMode mode;
    [SerializeField] RectTransform edgeOverlay;
    [SerializeField] GameObject smallHeader;
    [SerializeField] scr_HoverableText smallName;
    [Tooltip("Multiline title on the small card face when artwork is missing.")]
    public scr_HoverableText smallNoArtName;
    [SerializeField] DuelAttributeBadge smallAttributeBadge;
    [SerializeField] scr_HoverableText smallAttribute;
    [SerializeField] Image smallAttributeIcon;
    [SerializeField] GameObject deckCountBadge;
    [SerializeField] scr_HoverableText deckCount;
    [SerializeField] Color deckCountNormal, deckCountMaxed;
    [SerializeField] RectTransform inscriptions;
    [Header("Collection")]
    [SerializeField] CanvasGroup faceOpacity;
    [SerializeField, Range(0, 1)] float ownedOpacity, missingOpacity;
    [SerializeField] GameObject missingShade;
    [SerializeField] GameObject rarityBadge;
    [System.Serializable] struct Finish { public string tier; public Color tint; }
    [SerializeField] Image foil;
    [SerializeField] Finish[] finishes;
    [SerializeField] scr_HoverableText rarityText;
    [Header("Large face labels")]
    [SerializeField] scr_HoverableText cardName;
    [SerializeField] scr_HoverableText cardGender;
    [SerializeField] GameObject tunerBadge;
    [SerializeField] scr_HoverableText cardType;
    [SerializeField] DuelAttributeBadge attributeBadge;
    [SerializeField] scr_HoverableText attribute;
    [SerializeField] Image attributeIcon;
    [SerializeField] DuelStarLine stars;
    [SerializeField] scr_HoverableText link;
    [SerializeField] scr_HoverableText attack;
    [SerializeField] scr_HoverableText defense;
    [SerializeField] scr_HoverableText counters;
    [SerializeField] GameObject statBackground;
    [SerializeField] GameObject pendulumLeftBadge;
    [SerializeField] scr_HoverableText pendulumLeftScale;
    [SerializeField] GameObject pendulumRightBadge;
    [SerializeField] scr_HoverableText pendulumRightScale;
    [Header("Play outline")]
    [Tooltip("Stays enabled. Its Display toggle shows or hides it; size and style are set on the outline.")]
    [SerializeField] UIOutline playOutline;
    [Tooltip("The card can activate an effect.")]
    [SerializeField] Color activateOutlineColor = new Color(1, 0.87f, 0);
    [Tooltip("The card has only other commands: summon, set, attack, change position.")]
    [SerializeField] Color commandOutlineColor = new Color(0.25f, 0.6f, 1);

    [Header("Prefab root (link arrows)")]
    [SerializeField] prefab_DuelCardView prefab;

    internal RectTransform Rect => (RectTransform)transform;
    internal prefab_DuelCardView Prefab => prefab;
    internal Image Art => art;
    internal CardsDB.CardInfo BoundCard => boundCard;

    // Moving cards have no board tile behind their artwork. The back intercepts
    // presses too, so a concealed flight never selects a card underneath it.
    internal void EnableFlightRaycasts()
    {
        plate.raycastTarget = sleeve.raycastTarget = defaultSleeve.raycastTarget = true;
    }
    internal DuelArtwork Artwork { get; set; }
    bool showingPortrait;
    bool showingNoArtName;
    scr_HoverableText ActiveName => mode == DisplayMode.Large ? cardName :
        showingNoArtName ? smallNoArtName : smallName;
    internal TextMeshProUGUI NameText => ActiveName.GetComponent<TextMeshProUGUI>();
    CardsDB.CardInfo boundCard;
    string displayName;
    int lastMask = -1;
    string lastCounters = string.Empty;
    int lastDeckCopies = -1;
    bool lastCopiesMaxed;
    bool inventoryInitialized, lastMissing;
    string lastTier;

    internal static void EnsurePalette(prefab_DuelCardView source)
    {
        if (palette.Count > 0 || source == null || source.Palette == null) return;
        foreach (Transform sample in source.Palette)
            palette.Add(sample.name, sample.GetComponent<Image>().color);
    }

    static void EnsureTemplate()
    {
        if (template == null)
            template = Resources.Load<prefab_DuelCardView>("Duel/DuelCardView");
        EnsurePalette(template);
    }

    // Instantiates the whole prefab so the root's arrow references stay inside the copy.
    // The root stretches over the parent, so the view lays out as if parented directly.
    internal static DuelCardView CreateFrom(prefab_DuelCardView cardPrefab, Transform parent, DisplayMode displayMode = DisplayMode.Small)
    {
        EnsurePalette(cardPrefab);
        var root = Instantiate(cardPrefab, parent, false);
        return Attach(root, parent, displayMode);
    }

    // Configures an already-instantiated (e.g. InstantiateAsync) card view under parent.
    internal static DuelCardView Attach(prefab_DuelCardView root, Transform parent, DisplayMode displayMode = DisplayMode.Small)
    {
        if (root.transform.parent != parent) root.transform.SetParent(parent, false);
        root.name = "DuelCardView(Clone)";
        var box = (RectTransform)root.transform;
        box.anchorMin = Vector2.zero;
        box.anchorMax = Vector2.one;
        box.offsetMin = box.offsetMax = Vector2.zero;
        root.Palette.gameObject.SetActive(false);
        root.gameObject.SetActive(true);
        var view = root.View;
        view.gameObject.SetActive(true);
        view.SetMode(displayMode);
        return view;
    }

    // Legacy fallback used only by isolated EditMode tests without a canvas prefab.
    internal static DuelCardView Create(Transform parent, DisplayMode displayMode = DisplayMode.Small)
    {
        EnsureTemplate();
        return CreateFrom(template, parent, displayMode);
    }

    // Yellow when the card can activate an effect, blue for its other commands.
    internal void SetPlayOutline(bool playable, bool activates)
    {
        playOutline.Display = playable;
        if (playable) playOutline.color = activates ? activateOutlineColor : commandOutlineColor;
    }

    internal void Fit()
    {
        Rect.GetComponent<LayoutElement>().ignoreLayout = true;
        Rect.GetComponent<AspectRatioFitter>().enabled = true;
    }

    // Only markers and counters follow the card scale. Keep the thumbnail
    // header at its prefab height so that the attribute stays readable.
    void OnRectTransformDimensionsChange()
    {
        if (fixedPortraitFrame) FitPortraitFrame();
        if (edgeOverlay == null) return;
        var size = edgeOverlay.sizeDelta;
        if (size.x <= 0 || size.y <= 0) return;
        var bounds = Rect.rect;
        edgeOverlay.localScale = Vector3.one * Mathf.Min(bounds.width / size.x, bounds.height / size.y);
    }

    public void SetMode(DisplayMode value)
    {
        var icon = mode == DisplayMode.Small ? smallAttributeIcon.sprite : attributeIcon.sprite;
        mode = value;
        smallHeader.SetActive(mode == DisplayMode.Small);
        inscriptions.gameObject.SetActive(mode == DisplayMode.Large);
        RefreshTitle();
        if (boundCard == null) return;
        ActiveName.SetText(displayName);
        SetAttributeIcon(icon);
        if (mode == DisplayMode.Large) BindDetails(boundCard);
    }

    internal void SetName(string value)
    {
        displayName = value;
        ActiveName.SetText(value);
    }

    void RefreshTitle()
    {
        bool small = mode == DisplayMode.Small;
        bool missing = art.sprite == null || Artwork?.IsPlaceholder(art.sprite) == true;
        bool overlay = small && smallNoArtName != null && boundCard != null &&
            !showingPortrait && missing && !motionReady;
        smallName.gameObject.SetActive(small && !overlay);
        if (smallNoArtName != null) smallNoArtName.gameObject.SetActive(overlay);
        if (showingNoArtName == overlay) return;
        showingNoArtName = overlay;
        if (displayName != null) ActiveName.SetText(displayName);
    }

    internal void SetAttributeIcon(Sprite icon) =>
        SetAttributeIcon(icon, boundCard?.type, boundCard?.attribute ?? CardAttribute.None);

    internal void SetAttributeIcon(Sprite icon, string cardType, CardAttribute attr)
    {
        bool small = mode == DisplayMode.Small;
        var image = small ? smallAttributeIcon : attributeIcon;
        var badge = small ? smallAttributeBadge : attributeBadge;
        var label = small ? smallAttribute : attribute;
        image.sprite = icon;
        image.enabled = icon != null;
        bool showBadge = icon == null && boundCard != null;
        if (showBadge)
        {
            showBadge = badge.TryColors(cardType, attr, out var fill, out var ink);
            if (showBadge)
            {
                badge.color = fill;
                label.gameObject.SetActive(true);
                label.GetComponent<TextMeshProUGUI>().color = ink;
                label.SetText(DuelFaceLabels.Attribute(cardType, attr));
            }
        }
        badge.enabled = showBadge;
        if (!showBadge) label.gameObject.SetActive(false);
    }

    internal void SetArt(Sprite sprite, bool portrait)
    {
        art.sprite = sprite;
        SetPortrait(portrait);
    }

    // The still image stays underneath until the first video frame is ready.
    internal void SetMotion(string path)
    {
        if (motion == null || motionPlayer == null) return;
        if (path == motionPath)
        {
            ShowMotion();
            return;
        }
        motionPath = path;
        motionReady = false;
        motionPlayer.Stop();
        motion.texture = null;
        motion.enabled = false;
        RefreshTitle();
        if (path == null) return;
        motionPlayer.playOnAwake = false;
        motionPlayer.isLooping = true;
        motionPlayer.audioOutputMode = VideoAudioOutputMode.None;
        motionPlayer.renderMode = VideoRenderMode.APIOnly;
        motionPlayer.source = VideoSource.Url;
        motionPlayer.url = path;
        motionPlayer.prepareCompleted -= OnMotionPrepared;
        motionPlayer.prepareCompleted += OnMotionPrepared;
        motionPlayer.errorReceived -= OnMotionError;
        motionPlayer.errorReceived += OnMotionError;
        if (isActiveAndEnabled) motionPlayer.Prepare();
    }

    string motionPath;
    bool motionReady;

    void OnMotionPrepared(VideoPlayer player)
    {
        if (motionPath == null) return;
        motionReady = true;
        RefreshTitle();
        motion.texture = player.texture;
        player.Play();
        ShowMotion();
    }

    void OnMotionError(VideoPlayer player, string message)
    {
        Debug.LogWarning($"Animated card art {motionPath}: {message}");
        motionPath = null;
        motionReady = false;
        motion.enabled = false;
        RefreshTitle();
    }

    void ShowMotion()
    {
        if (motion == null) return;
        motion.enabled = motionReady && art.enabled;
        // APIOnly can replace the texture once playback starts.
        if (motion.enabled && motionPlayer.texture != null) motion.texture = motionPlayer.texture;
    }

    void LateUpdate()
    {
        if (motionReady && motion.enabled && motion.texture != motionPlayer.texture) motion.texture = motionPlayer.texture;
    }

    void OnEnable()
    {
        if (motionPlayer == null || motionPath == null) return;
        if (motionReady) motionPlayer.Play();
        else motionPlayer.Prepare();
    }

    void OnDisable()
    {
        if (motionPlayer != null && motionPlayer.isActiveAndEnabled && motionPath != null) motionPlayer.Pause();
    }

    // The character editor stores native image offsets in a fixed portrait canvas.
    // Scale that canvas once, including its offsets, after the card has been laid out.
    void FitPortraitFrame()
    {
        var frame = art.rectTransform;
        var available = ((RectTransform)frame.parent).rect.size;
        float scale = Mathf.Max(0, Mathf.Min(available.x / portraitFrameSize.x, available.y / portraitFrameSize.y));
        frame.localScale = Vector3.one * scale;
    }

    internal void SetPortraitFrame(bool fixedSize)
    {
        fixedPortraitFrame = fixedSize;
        portraitMask.enabled = fixedSize;
        var box = art.rectTransform;
        if (fixedSize)
        {
            artFit.enabled = false;
            art.enabled = false;
            box.anchorMin = box.anchorMax = Vector2.one * .5f;
            box.sizeDelta = portraitFrameSize;
            box.anchoredPosition = Vector2.zero;
            FitPortraitFrame();
        }
        else
        {
            box.localScale = Vector3.one;
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = box.offsetMax = Vector2.zero;
        }
    }

    internal void SetPortraitStill(Sprite sprite, PortraitManager.CharaPortrait_Image image, Vector2 nativeSize)
    {
        if (image == null || scr_CharPortraitBox.HasDefaultOffsets(image) || nativeSize.x <= 0 || nativeSize.y <= 0)
        {
            SetArt(sprite, false);
            return;
        }
        showingPortrait = true;
        RefreshTitle();
        SetPortraitFrame(true);
        var picture = portraitStill.rectTransform;
        picture.sizeDelta = nativeSize;
        picture.anchoredPosition = new Vector2(image.portrait_offset_x, image.portrait_offset_y);
        picture.localScale = Vector3.one * (Mathf.Approximately(image.portrait_offset_size, 0) ? 1 : image.portrait_offset_size);
        portraitStill.sprite = sprite;
        portraitStill.gameObject.SetActive(true);
    }

    internal void ShowPortraitFallback()
    {
        if (boundCard == null) return;
        if (art.sprite == null && Artwork != null) art.sprite = Artwork.Face(boundCard, null);
        SetPortrait(false);
    }

    internal void SetPortrait(bool portrait)
    {
        if (fixedPortraitFrame) SetPortraitFrame(false);
        portraitStill.gameObject.SetActive(false);
        portraitStill.sprite = null;
        showingPortrait = portrait;
        art.enabled = !portrait && art.sprite != null;
        RefreshTitle();
        ShowMotion();
        artFit.enabled = art.enabled;
        if (artFit.enabled) artFit.aspectRatio = art.sprite.rect.width / art.sprite.rect.height;
        else if (portrait) SetPortraitFrame(false);
    }

    internal void Bind(CardsDB.CardInfo card, Sprite sprite, Sprite back,
        Texture2D fallbackBack, bool concealed, bool portrait)
        => BindTile(card, sprite, back, fallbackBack, concealed, portrait, false);

    internal void BindTile(CardsDB.CardInfo card, Sprite sprite, Sprite back,
        Texture2D fallbackBack, bool concealed, bool portrait, bool showSetFace)
    {
        bool visible = !concealed && card != null;
        boundCard = visible ? card : null;
        displayName = null;
        face.SetActive(visible);
        SetAttributeIcon(null);
        ShowingSetFace = visible && showSetFace;
        bool showBack = concealed || ShowingSetFace;
        sleeveCut.enabled = ShowingSetFace && back != null;
        defaultSleeveCut.enabled = ShowingSetFace && back == null;
        sleeve.sprite = showBack ? back : null;
        sleeve.enabled = sleeve.sprite != null;
        defaultSleeve.texture = showBack && back == null ? fallbackBack : null;
        defaultSleeve.enabled = defaultSleeve.texture != null;
        if (sleeve.enabled && !sleeve.gameObject.activeSelf) sleeve.gameObject.SetActive(true);
        if (defaultSleeve.enabled && !defaultSleeve.gameObject.activeSelf) defaultSleeve.gameObject.SetActive(true);
        if (defaultSleeve.enabled)
            sleeveFit.aspectRatio = (float)fallbackBack.width / fallbackBack.height;

        art.sprite = visible ? sprite : null;
        if (!visible) SetMotion(null);
        SetPortrait(visible && portrait);
        if (!visible) return;
        // A preplaced card carries its own Palette on the prefab root.
        if (palette.Count == 0) EnsurePalette(prefab);
        if (palette.Count == 0) EnsureTemplate();
        string type = DuelArtwork.FrameName(card);
        plate.color = type != null && palette.TryGetValue(type, out var tint) ? tint : palette["Default"];
        SetMarkers(card.linkRating > 0 ? card.linkMarkers : 0, false);
        if (lastDeckCopies < 0) SetDeckCopies(0, false);
        SetCounters(null);
        if (mode == DisplayMode.Large) BindDetails(card);
    }

    void BindDetails(CardsDB.CardInfo card)
    {
        string type = DuelArtwork.FrameName(card);
        string gender = DuelFaceLabels.Gender(card);
        cardGender.gameObject.SetActive(!string.IsNullOrEmpty(gender));
        cardGender.SetText(gender);
        tunerBadge.SetActive(DuelFaceLabels.IsTuner(card));
        cardType.SetText(DuelFaceLabels.Type(card));
        bool monster = card.id != DuelState.MaterialTokenId && type != "Spell" && type != "Trap";
        bool isLink = card.linkRating > 0;
        statBackground.SetActive(monster || isLink);
        stars.Bind(monster && !isLink ? card.level : 0, type == "Xyz" || card.type == "XYZ Pendulum Effect Monster");
        link.gameObject.SetActive(isLink);
        if (isLink) link.SetText(DuelFaceLabels.Link(card.linkRating));
        attack.gameObject.SetActive(monster);
        defense.gameObject.SetActive(monster && !isLink);
        if (monster) attack.SetText(DuelFaceLabels.Attack(card.atk));
        if (monster && !isLink) defense.SetText(DuelFaceLabels.Defense(card.def));
        bool showPendulum = DuelFaceLabels.TryPendulumScales(card, out int leftScale, out int rightScale);
        if (pendulumLeftBadge != null) pendulumLeftBadge.SetActive(showPendulum);
        if (pendulumRightBadge != null) pendulumRightBadge.SetActive(showPendulum);
        if (showPendulum)
        {
            if (pendulumLeftScale != null) pendulumLeftScale.SetText(DuelFaceLabels.PendulumScale(leftScale));
            if (pendulumRightScale != null) pendulumRightScale.SetText(DuelFaceLabels.PendulumScale(rightScale));
        }
    }

    internal bool FaceChanged(OcgCardInfo info, string gender)
    {
        var card = boundCard;
        if (info == null || card == null || info.Type == 0) return false;
        string liveType = OcgEraCards.CardTypeName(info.Type) ?? card.type;
        if (DuelArtwork.FrameName(liveType, (info.Type & OcgEraCards.TypeRitual) != 0) != DuelArtwork.FrameName(card) ||
            DuelFaceLabels.LiveType(info, card) != DuelFaceLabels.Type(card) ||
            (!string.IsNullOrEmpty(gender) && DuelFaceLabels.Gender(gender) != DuelFaceLabels.Gender(card)))
            return true;
        bool pendulum = DuelFaceLabels.TryPendulumScales(card, out int left, out int right);
        if (pendulum != ((info.Type & OcgEraCards.TypePendulum) != 0) ||
            (pendulum && (left != info.LeftScale || right != info.RightScale))) return true;
        if ((info.Type & OcgEraCards.TypeMonster) == 0 || card.id == DuelState.MaterialTokenId) return false;
        bool linkMonster = (info.Type & OcgEraCards.TypeLink) != 0;
        return card.attribute != DuelFaceLabels.ParseAttribute(OcgEraCards.PrimaryAttributeName(info.Attribute)) ||
            DuelFaceLabels.IsTuner(card) != ((info.Type & OcgEraCards.TypeTuner) != 0) ||
            card.atk != info.Attack || linkMonster != (card.linkRating > 0) ||
            (linkMonster ? card.linkRating != info.Link || card.linkMarkers != info.LinkMarker
                : card.def != info.Defense || card.level != ((info.Type & OcgEraCards.TypeXyz) != 0 ? info.Rank : info.Level));
    }

    internal void BindFace(OcgCardInfo info, string gender = null)
    {
        if (info == null)
        {
            SetAttributeIcon(Artwork?.Attribute(boundCard));
            return;
        }
        string type = OcgEraCards.CardTypeName(info.Type) ?? boundCard.type;
        var attr = DuelFaceLabels.ParseAttribute(OcgEraCards.PrimaryAttributeName(info.Attribute));
        ApplyLiveState(info, gender, Artwork?.Attribute(type, attr));
    }

    internal void ApplyLiveState(MistEra.Duels.Ocg.OcgCardInfo info, string liveGender, Sprite liveAttrIcon)
    {
        if (info == null || info.Type == 0 || boundCard == null) return;
        string cardTypeName = MistEra.Duels.Ocg.OcgEraCards.CardTypeName(info.Type) ?? boundCard.type;
        CardAttribute liveAttr = DuelFaceLabels.ParseAttribute(
            MistEra.Duels.Ocg.OcgEraCards.PrimaryAttributeName(info.Attribute));
        string frame = DuelArtwork.FrameName(cardTypeName,
            (info.Type & MistEra.Duels.Ocg.OcgEraCards.TypeRitual) != 0);
        if (palette.Count == 0) EnsurePalette(prefab);
        if (palette.Count == 0) EnsureTemplate();
        plate.color = frame != null && palette.TryGetValue(frame, out var tint) ? tint : palette["Default"];
        SetAttributeIcon(liveAttrIcon, cardTypeName, liveAttr);
        bool isMonster = boundCard.id != DuelState.MaterialTokenId &&
            (info.Type & MistEra.Duels.Ocg.OcgEraCards.TypeMonster) != 0;
        bool isLink = isMonster && (info.Type & MistEra.Duels.Ocg.OcgEraCards.TypeLink) != 0;
        SetMarkers(isLink ? (int)info.LinkMarker : 0, false);
        if (mode != DisplayMode.Large) return;

        string gender = DuelFaceLabels.Gender(string.IsNullOrEmpty(liveGender) ? boundCard.eraGender : liveGender);
        cardGender.gameObject.SetActive(!string.IsNullOrEmpty(gender));
        cardGender.SetText(gender);
        tunerBadge.SetActive(isMonster && (info.Type & MistEra.Duels.Ocg.OcgEraCards.TypeTuner) != 0);
        cardType.SetText(DuelFaceLabels.LiveType(info, boundCard));
        bool isXyz = isMonster && (info.Type & MistEra.Duels.Ocg.OcgEraCards.TypeXyz) != 0;
        int starValue = !isMonster || isLink ? 0 : (int)(isXyz ? info.Rank : info.Level);
        statBackground.SetActive(isMonster);
        stars.Bind(starValue, isXyz);
        link.gameObject.SetActive(isLink);
        if (isLink) link.SetText(DuelFaceLabels.Link((int)info.Link));
        attack.gameObject.SetActive(isMonster);
        defense.gameObject.SetActive(isMonster && !isLink);
        if (isMonster) attack.SetText(DuelFaceLabels.Attack(info.Attack));
        if (isMonster && !isLink) defense.SetText(DuelFaceLabels.Defense(info.Defense));
        bool showPendulum = (info.Type & MistEra.Duels.Ocg.OcgEraCards.TypePendulum) != 0;
        if (pendulumLeftBadge != null) pendulumLeftBadge.SetActive(showPendulum);
        if (pendulumRightBadge != null) pendulumRightBadge.SetActive(showPendulum);
        if (showPendulum)
        {
            if (pendulumLeftScale != null) pendulumLeftScale.SetText(DuelFaceLabels.PendulumScale((int)info.LeftScale));
            if (pendulumRightScale != null) pendulumRightScale.SetText(DuelFaceLabels.PendulumScale((int)info.RightScale));
        }
    }

    void Awake()
    {
        // Hidden strips can be populated before their first activation.
        if (!inventoryInitialized) SetInventory(false, null);
    }

    // Apply to the entire face so late-loading artwork and portraits inherit
    // the same opacity. The badge and shade never intercept tile input.
    public void SetInventory(bool missing, string tier)
    {
        if (missing) tier = null;
        if (inventoryInitialized && missing == lastMissing && tier == lastTier) return;
        inventoryInitialized = true;
        lastMissing = missing;
        lastTier = tier;
        faceOpacity.alpha = missing ? missingOpacity : ownedOpacity;
        missingShade.SetActive(missing);
        bool showTier = !string.IsNullOrEmpty(tier);
        rarityBadge.SetActive(showTier);
        if (foil != null)
        {
            bool visible = false;
            if (showTier)
                foreach (var finish in finishes)
                    if (finish.tier == tier) { foil.color = finish.tint; visible = true; break; }
            foil.gameObject.SetActive(visible);
        }
        if (showTier)
        {
            rarityText.gameObject.SetActive(true);
            rarityText.SetText(tier);
        }
    }

    internal void SetDeckCopies(int copies, bool maxed)
    {
        if (copies == lastDeckCopies && maxed == lastCopiesMaxed) return;
        lastDeckCopies = copies;
        lastCopiesMaxed = maxed;
        deckCountBadge.SetActive(copies > 0);
        if (copies <= 0) return;
        deckCount.SetText(copies.ToString());
        deckCount.GetComponent<TextMeshProUGUI>().color = maxed ? deckCountMaxed : deckCountNormal;
    }

    internal void SetCounters(string text)
    {
        if (lastCounters == text) return;
        counters.gameObject.SetActive(!string.IsNullOrEmpty(text));
        if (!string.IsNullOrEmpty(text)) counters.SetText(text);
        lastCounters = text;
    }

    internal void AlignBoardCounters(Quaternion artRotation)
    {
        if (string.IsNullOrEmpty(lastCounters)) return;
        var upright = Quaternion.Inverse(artRotation);
        if (counters.transform.localRotation != upright) counters.transform.localRotation = upright;
    }

    internal void SetMarkers(int mask, bool opposite)
    {
        int key = opposite ? ~mask : mask;
        if (key == lastMask) return;
        lastMask = key;
        bool Pointed(int bit) => (mask & (1 << (opposite ? 8 - bit : bit))) != 0;
        prefab.ArrowBL.gameObject.SetActive(Pointed(0));
        prefab.ArrowB.gameObject.SetActive(Pointed(1));
        prefab.ArrowBR.gameObject.SetActive(Pointed(2));
        prefab.ArrowL.gameObject.SetActive(Pointed(3));
        prefab.ArrowR.gameObject.SetActive(Pointed(5));
        prefab.ArrowTL.gameObject.SetActive(Pointed(6));
        prefab.ArrowT.gameObject.SetActive(Pointed(7));
        prefab.ArrowTR.gameObject.SetActive(Pointed(8));
    }
}
