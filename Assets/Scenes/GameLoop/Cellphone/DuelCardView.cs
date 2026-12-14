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
    [SerializeField] DisplayMode mode;
    [SerializeField] RectTransform edgeOverlay;
    [SerializeField] GameObject smallHeader;
    [SerializeField] scr_HoverableText smallName;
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
    string displayName;
    int lastMask = -1;
    string lastCounters;

    internal static DuelCardView Create(Transform parent, DisplayMode displayMode = DisplayMode.Small)
    {
        if (template == null)
        {
            var prefab = Resources.Load<GameObject>("Duel/DuelCardView");
            template = prefab.GetComponentInChildren<DuelCardView>(true);
            palette.Clear();
            foreach (Transform sample in prefab.transform.Find("Palette"))
                palette.Add(sample.name, sample.GetComponent<Image>().color);
        }
        var view = Instantiate(template, parent, false);
        view.name = "DuelCardView(Clone)";
        view.SetMode(displayMode);
        return view;
    }

    internal void Fit()
    {
        Rect.GetComponent<LayoutElement>().ignoreLayout = true;
        Rect.GetComponent<AspectRatioFitter>().enabled = true;
    }

    // Only edge markers and the thumbnail strip follow the card scale.
    // The large labels stretch with their parent at the prefab's font sizes.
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
        mode = value;
        smallHeader.SetActive(mode == DisplayMode.Small);
        inscriptions.gameObject.SetActive(mode == DisplayMode.Large);
        if (boundCard == null) return;
        ActiveName.SetText(displayName);
        if (mode == DisplayMode.Large) BindDetails(boundCard);
    }

    internal void SetName(string value)
    {
        displayName = value;
        ActiveName.SetText(value);
    }

    internal void SetAttributeIcon(Sprite icon)
    {
        attributeIcon.sprite = icon;
        attributeIcon.enabled = icon != null;
        bool showBadge = icon == null && boundCard != null;
        if (showBadge)
        {
            showBadge = attributeBadge.TryColors(boundCard, out var fill, out var ink);
            if (showBadge)
            {
                attributeBadge.color = fill;
                attribute.gameObject.SetActive(true);
                attribute.GetComponent<TextMeshProUGUI>().color = ink;
                attribute.SetText(DuelFaceLabels.Attribute(boundCard));
            }
        }
        attributeBadge.enabled = showBadge;
        if (!showBadge) attribute.gameObject.SetActive(false);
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
        attributeIcon.sprite = null;
        attributeIcon.enabled = false;
        displayName = null;
        face.SetActive(visible);
        sleeve.sprite = concealed ? back : null;
        sleeve.enabled = sleeve.sprite != null;
        defaultSleeve.texture = concealed && back == null ? fallbackBack : null;
        defaultSleeve.enabled = defaultSleeve.texture != null;
        if (defaultSleeve.enabled)
            sleeveFit.aspectRatio = (float)fallbackBack.width / fallbackBack.height;

        art.sprite = visible ? sprite : null;
        SetPortrait(visible && portrait);
        if (!visible) return;
        string type = DuelArtwork.FrameName(card);
        plate.color = type != null && palette.TryGetValue(type, out var tint) ? tint : palette["Default"];
        SetMarkers(card.linkRating > 0 ? card.linkMarkers : 0, false);
        SetCounters(null);
        if (mode == DisplayMode.Large) BindDetails(card);
    }

    void BindDetails(CardsDB.CardInfo card)
    {
        string type = DuelArtwork.FrameName(card);
        cardType.SetText(DuelFaceLabels.Type(card));
        SetAttributeIcon(attributeIcon.sprite);
        bool monster = type != "Spell" && type != "Trap";
        bool isLink = card.linkRating > 0;
        stars.Bind(monster && !isLink ? card.level : 0, type == "Xyz");
        link.gameObject.SetActive(isLink);
        if (isLink) link.SetText(DuelFaceLabels.Link(card.linkRating));
        attack.gameObject.SetActive(monster);
        defense.gameObject.SetActive(monster && !isLink);
        if (monster) attack.SetText(DuelFaceLabels.Attack(card.atk));
        if (monster && !isLink) defense.SetText(DuelFaceLabels.Defense(card.def));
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
