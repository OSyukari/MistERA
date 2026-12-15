using System.Collections.Generic;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The parent tile owns input and character portrait lifetimes.
public sealed class DuelCardView : MonoBehaviour
{
    static DuelCardView template;
    static readonly Dictionary<string, Color> palette = new Dictionary<string, Color>();

    [Header("Card")]
    [SerializeField] GameObject face;
    [SerializeField] Image plate;
    [SerializeField] Image art;
    [SerializeField] AspectRatioFitter artFit;
    [SerializeField] Image sleeve;
    [SerializeField] RawImage defaultSleeve;
    [SerializeField] AspectRatioFitter sleeveFit;

    public enum DisplayMode { Small, Large }

    [Header("Display")]
    public bool showCardTooltip = true;
    [SerializeField] DisplayMode mode;
    [SerializeField] RectTransform edgeOverlay;
    [SerializeField] GameObject smallHeader;
    [SerializeField] scr_HoverableText smallName;
    [SerializeField] DuelAttributeBadge smallAttributeBadge;
    [SerializeField] scr_HoverableText smallAttribute;
    [SerializeField] Image smallAttributeIcon;
    [SerializeField] GameObject deckCountBadge;
    [SerializeField] scr_HoverableText deckCount;
    [SerializeField] Color deckCountNormal, deckCountMaxed;
    [SerializeField] RectTransform inscriptions;
    [Header("Large face labels")]
    [SerializeField] scr_HoverableText cardName;
    [SerializeField] scr_HoverableText cardType;
    [SerializeField] DuelAttributeBadge attributeBadge;
    [SerializeField] scr_HoverableText attribute;
    [SerializeField] Image attributeIcon;
    [SerializeField] DuelStarLine stars;
    [SerializeField] scr_HoverableText link;
    [SerializeField] scr_HoverableText attack;
    [SerializeField] scr_HoverableText defense;
    [SerializeField] scr_HoverableText counters;

    [Header("Link markers in controller order")]
    [SerializeField] GameObject bottomLeft, bottom, bottomRight;
    [SerializeField] GameObject left, right;
    [SerializeField] GameObject topLeft, top, topRight;

    internal RectTransform Rect => (RectTransform)transform;
    internal Image Art => art;
    internal CardsDB.CardInfo BoundCard => boundCard;
    scr_HoverableText ActiveName => mode == DisplayMode.Small ? smallName : cardName;
    internal TextMeshProUGUI NameText => ActiveName.GetComponent<TextMeshProUGUI>();
    CardsDB.CardInfo boundCard;
    GameObject statBackground;
    string displayName;
    int lastMask = -1;
    string lastCounters = string.Empty;
    int lastDeckCopies = -1;
    bool lastCopiesMaxed;

    static void EnsureTemplate()
    {
        if (template == null)
        {
            var prefab = Resources.Load<GameObject>("Duel/DuelCardView");
            template = prefab.GetComponentInChildren<DuelCardView>(true);
            palette.Clear();
            foreach (Transform sample in prefab.transform.Find("Palette"))
                palette.Add(sample.name, sample.GetComponent<Image>().color);
        }
    }

    internal static DuelCardView Create(Transform parent, DisplayMode displayMode = DisplayMode.Small)
    {
        EnsureTemplate();
        var view = Instantiate(template, parent, false);
        view.name = "DuelCardView(Clone)";
        view.gameObject.SetActive(true);
        view.SetMode(displayMode);
        return view;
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

    internal void SetAttributeIcon(Sprite icon)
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
            showBadge = badge.TryColors(boundCard, out var fill, out var ink);
            if (showBadge)
            {
                badge.color = fill;
                label.gameObject.SetActive(true);
                label.GetComponent<TextMeshProUGUI>().color = ink;
                label.SetText(DuelFaceLabels.Attribute(boundCard));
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

    internal void SetPortrait(bool portrait)
    {
        art.enabled = !portrait && art.sprite != null;
        artFit.enabled = art.enabled;
        if (art.enabled) artFit.aspectRatio = art.sprite.rect.width / art.sprite.rect.height;
        else if (portrait)
        {
            var box = art.rectTransform;
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = box.offsetMax = Vector2.zero;
        }
    }

    internal void Bind(CardsDB.CardInfo card, Sprite sprite, Sprite back,
        Texture2D fallbackBack, bool concealed, bool portrait)
    {
        bool visible = !concealed && card != null;
        boundCard = visible ? card : null;
        displayName = null;
        face.SetActive(visible);
        SetAttributeIcon(null);
        sleeve.sprite = concealed ? back : null;
        sleeve.enabled = sleeve.sprite != null;
        defaultSleeve.texture = concealed && back == null ? fallbackBack : null;
        defaultSleeve.enabled = defaultSleeve.texture != null;
        if (defaultSleeve.enabled)
            sleeveFit.aspectRatio = (float)fallbackBack.width / fallbackBack.height;

        art.sprite = visible ? sprite : null;
        SetPortrait(visible && portrait);
        if (!visible) return;
        // A preplaced ace can be bound before the first dynamically created card.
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
        cardType.SetText(DuelFaceLabels.TypeWithGender(card));
        bool monster = type != "Spell" && type != "Trap";
        bool isLink = card.linkRating > 0;
        if (statBackground == null) statBackground = inscriptions.Find("Footer").gameObject;
        statBackground.SetActive(monster || isLink);
        stars.Bind(monster && !isLink ? card.level : 0, type == "Xyz" || card.type == "XYZ Pendulum Effect Monster");
        link.gameObject.SetActive(isLink);
        if (isLink) link.SetText(DuelFaceLabels.Link(card.linkRating));
        attack.gameObject.SetActive(monster);
        defense.gameObject.SetActive(monster && !isLink);
        if (monster) attack.SetText(DuelFaceLabels.Attack(card.atk));
        if (monster && !isLink) defense.SetText(DuelFaceLabels.Defense(card.def));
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

    internal void SetMarkers(int mask, bool opposite)
    {
        int key = opposite ? ~mask : mask;
        if (key == lastMask) return;
        lastMask = key;
        bool Pointed(int bit) => (mask & (1 << (opposite ? 8 - bit : bit))) != 0;
        bottomLeft.SetActive(Pointed(0));
        bottom.SetActive(Pointed(1));
        bottomRight.SetActive(Pointed(2));
        left.SetActive(Pointed(3));
        right.SetActive(Pointed(5));
        topLeft.SetActive(Pointed(6));
        top.SetActive(Pointed(7));
        topRight.SetActive(Pointed(8));
    }
}
