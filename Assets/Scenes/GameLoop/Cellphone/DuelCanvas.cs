using System.Collections;
using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Card = CardsDB.CardInfo;

public partial class scr_panel_Cellphone
{
    private readonly DuelArtwork artwork = new DuelArtwork();
    private readonly HashSet<int> portraitMode = new HashSet<int>();
    private readonly Dictionary<string, Transform> cardZones = new Dictionary<string, Transform>();
    private readonly List<scr_SelectableText> pageButtons = new List<scr_SelectableText>();
    private readonly List<scr_SelectableText> previewButtons = new List<scr_SelectableText>();
    private readonly List<GameObject> previewObjects = new List<GameObject>();
    private readonly List<GameObject> pageObjects = new List<GameObject>();
    private DuelCardView sidebarView, enlargedView;
    private static readonly Dictionary<string, GameObject> cardPrefabs = new Dictionary<string, GameObject>();
    private scr_System_CampaignManager cardCampaign;
    private GameObject cardPage;
    private CardPageRunner runner;
    private Card previewCard;
    private string previewName;
    private readonly List<(int id, DuelCardView view, Character_Trainable actor)> switchable = new List<(int, DuelCardView, Character_Trainable)>();
    private Character_Trainable previewActor;
    private scr_SelectableText artSwitch;
    private scr_SelectableText builderArtSwitch;
    private bool rendering;

    private static GameObject CardPrefab(string name)
    {
        if (cardPrefabs.TryGetValue(name, out var cached) && cached != null) return cached;
        return cardPrefabs[name] = Resources.Load<GameObject>("Duel/" + name);
    }
    private static string Description(Card card) => DuelNames.Description(card);

    // Give the scene stack a distinct menu to validate and close even if another
    // dialog is above the builder. Button validators still belong to the phone.
    private sealed class DeckBuilderMenu : scr_Menu
    {
        protected override void Awake()
        {
            background_solid = new List<Image>();
            background_transparent = new List<Image>();
            m_Canvas = GetComponent<Canvas>();
            base.Awake();
        }

        public override void Notify(int optionID) { }
    }

    private void ClearCardPage(bool closingScene = false)
    {
        artwork.CancelPending();
        ReleaseBuilderGrid();
        ReleaseBuilderSearch();
        InvalidateDeckList();
        builderInputs.Clear();
        sidebarView = enlargedView = null;
        ClearBoardPool();
        ClearDynamicList(previewButtons, previewObjects);
        ClearDynamicList(pageButtons, pageObjects);
        cardZones.Clear();
        previewCard = null;
        previewName = null;
        switchable.Clear();
        previewActor = null;
        artSwitch = null;
        builderArtSwitch = null;
        if (cardPage != null)
        {
            var page = cardPage;
            cardPage = null;
            page.SetActive(false);
            var menu = page.GetComponent<DeckBuilderMenu>();
            if (menu == null) Destroy(page);
            else
            {
                menu.onSelfExit = null;
                // Scene teardown owns its children and must not broadcast a normal close.
                if (!closingScene && scr_System_SceneManager.current != null)
                    scr_System_SceneManager.current.UnloadLastCanvasFromScene(typeof(DeckBuilderMenu));
            }
        }
    }

    private void CloseCardPage(bool returnToRoom = true)
    {
        if (cardCampaign == null && cardPage == null) return;
        var campaign = cardCampaign;
        cardCampaign = null;
        if (campaign != null) campaign.Observer_CurrentViewMode -= OnCardView;
        ClearCardPage(closingScene: !returnToRoom);
        artwork.Dispose();
        if (runner != null) Destroy(runner.gameObject);
        runner = null;
        if (returnToRoom && campaign != null && campaign.CurrentViewMode == ViewMode.View_Duel)
            campaign.ChangeCurrentViewMode(ViewMode.View_Room);
    }

    private void OnCardView(ViewMode view, bool locked)
    {
        if (cardPage == null) return;
        cardPage.SetActive(view == ViewMode.View_Duel);
        if (view == ViewMode.View_Room && runner != null) runner.StartCoroutine(ResumeCardPage());
    }

    private IEnumerator ResumeCardPage()
    {
        yield return null;
        while (cardCampaign != null && cardCampaign.CurrentViewMode == ViewMode.View_Room &&
               scr_UpdateHandler.current.Lock) yield return null;
        if (cardCampaign != null && cardCampaign.CurrentViewMode == ViewMode.View_Room)
        {
            cardCampaign.ChangeCurrentViewMode(ViewMode.View_Duel);
            RefreshPhone();
        }
    }

    private void RenderCardPage()
    {
        if (rendering) return;
        rendering = true;
        try
        {
            bool builder = currentScreen == PhoneScreen.Builder;
            if (cardCampaign == null)
            {
                cardCampaign = scr_System_CampaignManager.current;
                cardCampaign.Observer_CurrentViewMode += OnCardView;
                runner = new GameObject("Duel page controller").AddComponent<CardPageRunner>();
                runner.onUpdate = () => { artwork.PumpAsync(4); UpdateBuilderGrid(); };
                cardCampaign.ChangeCurrentViewMode(ViewMode.View_Duel);
            }
            if (duelPlayer != cardCampaign.Player) LoadDuelSession(cardCampaign.Player);
            bool match = !builder && duelPage == DuelPage.Match && duelHost != null &&
                duelHost.Save.practice == (currentScreen == PhoneScreen.Practice);
            if (match && liveBoard && boardSession == duelHost && cardPage != null)
            {
                RebuildDuel();
                cardPage.SetActive(cardCampaign.CurrentViewMode == ViewMode.View_Duel);
                return;
            }
            if (builder && liveBuilder && cardPage != null)
            {
                RefreshBuilderPage();
                cardPage.SetActive(cardCampaign.CurrentViewMode == ViewMode.View_Duel);
                return;
            }
            ClearCardPage();
            liveBoard = match;
            liveBuilder = builder;
            if (builder)
            {
                var prefab = CardPrefab("Canvas_DeckBuilder").GetComponent<RectTransform>();
                cardPage = scr_System_SceneManager.current.LoadCanvasIntoScene(this, prefab).gameObject;
                var menu = cardPage.AddComponent<DeckBuilderMenu>();
                menu.ParentCanvas = ParentCanvas;
                menu.onSelfExit = () =>
                {
                    // A global close has already removed this menu from the scene stack.
                    cardPage = null;
                    GoHome();
                };
            }
            else cardPage = Instantiate(CardPrefab(match ? "Canvas_Duel" : "Canvas_PracticeDuel"));
            foreach (var rect in cardPage.GetComponentsInChildren<RectTransform>(true))
                cardZones[rect.name] = rect;
            cardZones["MenuPane"].gameObject.SetActive(false);
            artwork.BeginPage();
            if (match)
            {
                fallbackBack = Resources.Load<Texture2D>("Duel/CompassBack");
                Zone("Mat").GetComponent<RawImage>().texture = Resources.Load<Texture2D>("Duel/Astrolabe");
                menuSize = ((RectTransform)Zone("Command")).sizeDelta;
                menuTitleMin = ((RectTransform)Zone("CommandTitle")).anchorMin;
                menuContentMax = ((RectTransform)Zone("CommandsPane")).anchorMax;
                Zone("Dismiss").gameObject.AddComponent<CardPointer>();
            }
            else Row("Footer", LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"), GoBack);
            if (cardZones.TryGetValue("CardInfo", out var info))
            {
                void Close() => info.gameObject.SetActive(false);
                var dismiss = info.gameObject.AddComponent<CardPointer>();
                dismiss.click = dismiss.right = Close;
                Zone("InfoPanel").gameObject.AddComponent<CardPointer>().right = Close;
                Row("CloseInfo", LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"), Close);
                Close();
            }
            if (builder)
            {
                RebuildBuilder();
                TrimBuilderStrips();
            }
            else RebuildDuel();
            artwork.Trim();
            cardPage.SetActive(cardCampaign.CurrentViewMode == ViewMode.View_Duel);
        }
        finally { rendering = false; }
    }

    private void RefreshBuilderPage()
    {
        artwork.CancelPending();
        artwork.BeginPage();
        switchable.Clear();
        foreach (string zone in new[] { "Header", "Tools", "MainTitle", "ExtraTitle", "Search", "Footer", "HandTools", "HandTitle" })
            ClearBoardRows(zone);
        Row("Footer", LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"), GoBack);
        RebuildBuilder();
        TrimBuilderStrips();
        artwork.Trim();
    }

    private Transform Zone(string name)
    {
        if (name == "Menu") cardZones["MenuPane"].gameObject.SetActive(true);
        return cardZones[name];
    }

    private scr_SelectableText Row(string zone, string label, System.Action click = null, string tooltip = null)
    {
        if ((liveBoard || liveBuilder) && zone != "Switch" && (liveBuilder || zone != "Details") && zone != "CloseInfo")
            return BoardRow(zone, label, click, tooltip);
        var parent = Zone(zone);
        if (click == null)
        {
            var text = Instantiate(CardPrefab("CardText"), parent, false).GetComponent<scr_HoverableText>();
            text.SetText(label);
            if (!string.IsNullOrEmpty(tooltip)) text.SetExternalTooltip(tooltip);
            return null;
        }
        var button = Instantiate(CardPrefab("CardButton"), parent, false).GetComponent<scr_SelectableText>();
        RegisterDynamicButton(button, new DuelButton(this, click, tooltip ?? label),
            zone == "BuilderDetails" ? previewButtons : pageButtons);
        button.Hover.UseButtonBounds = true;
        button.SetText(label);
        // Hover and selection can replace the sidebar outside RefreshPhone's validation pass.
        if (zone == "BuilderDetails") button.Validate();
        return button;
    }

    private Character_Trainable CardActor(Card card)
    {
        if (card == null || card.id == 0 || duelRoster == null) return null;
        if (card.id < 0) return card.id >= -2 ? duelRoster.ResolveDuelist(-card.id - 1) : null;
        return duelRoster.Resolve(card.id) ?? (card.eraLinks?.Length > 0 ?
            EraDuelActors.FindProjection(card.eraLinks[0]) : null);
    }

    private static bool HasPortrait(Character_Trainable actor) =>
        actor != null && actor.PortraitManager.HasAnyPortrait;

    private static void Portrait(Transform parent, Character_Trainable actor)
    {
        if (!HasPortrait(actor)) return;
        var box = Instantiate(CardPrefab("Portrait"), parent, false).GetComponent<scr_CharPortraitBox>();
        var campaign = scr_System_CampaignManager.current;
        var previous = campaign.CurrentTargetEXPortrait;
        try { box.InitializeWithArgument(actor); }
        finally { campaign.CurrentTargetEXPortrait = previous; }
    }

    private static void CardIcon(DuelCardView view, Character_Trainable actor)
    {
        var art = view.Art.transform;
        var icon = art.childCount == 0 ? null : art.GetChild(0).GetComponent<scr_CharIconBox>();
        if (icon == null)
            icon = Instantiate(CardPrefab("CardIcon"), art, false).GetComponent<scr_CharIconBox>();
        icon.BindCardIcon(actor);
        icon.gameObject.SetActive(true);
    }

    private static void HideCardIcon(DuelCardView view)
    {
        var art = view.Art.transform;
        if (art.childCount > 0) art.GetChild(0).gameObject.SetActive(false);
    }

    private static void ToggleIcon(DuelCardView view, Character_Trainable actor, bool portrait)
    {
        HideCardIcon(view);
        view.SetPortrait(portrait);
        if (portrait) CardIcon(view, actor);
    }

    private static void ClearChildren(Transform parent)
    {
        foreach (Transform child in parent)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    private bool CloseInfo()
    {
        if (!cardZones.TryGetValue("CardInfo", out var info) || !info.gameObject.activeSelf) return false;
        info.gameObject.SetActive(false);
        return true;
    }

    private void Preview(Card card) => Preview(card, CardActor(card));

    private void Preview(Card card, Character_Trainable actor, string nameOverride = null, bool inspect = false)
    {
        if (card != null) artwork.TryGetCached(card.id, out _);
        bool changed = previewCard != card || actor != previewActor || previewName != nameOverride;
        if (!changed && !inspect) return;
        previewName = nameOverride;
        previewCard = card;
        previewActor = actor;
        bool builder = cardZones.ContainsKey("BuilderDetails");
        if (builder && changed) DrawPreviewText("BuilderDetails");
        if (!builder || inspect) DrawPreviewText("Details");
        DrawPreviewImage();
    }

    private void DrawPreviewText(string zone)
    {
        bool sidebar = zone == "BuilderDetails";
        if (liveBuilder) ClearBoardRows(zone);
        else
        {
            if (sidebar) ClearDynamicList(previewButtons, previewObjects);
            ClearChildren(Zone(zone));
        }
        var card = previewCard;
        if (card == null) return;
        foreach (string line in CardData(card, previewActor, previewName, !sidebar)) Row(zone, line);
        if (sidebar)
        {
            DrawBuilderFields(card);
            string desc = Description(card);
            if (!string.IsNullOrWhiteSpace(desc)) Row(zone, desc);
        }
        // Reset the scroll content without referencing the project's shadowed ScrollRect.
        ((RectTransform)Zone(zone)).anchoredPosition = Vector2.zero;
    }

    private IEnumerable<string> CardData(Card card, Character_Trainable actor, string nameOverride, bool includeDescription = true)
    {
        yield return (nameOverride ?? DuelNames.Card(card)) + (card.id > 0 ? "  ·  #" + card.id : "");
        var info = new List<string>();
        foreach (var value in new[] { card.type, card.race, card.attribute.ToString(), card.archetype, card.eraGender })
            if (!string.IsNullOrEmpty(value) && value != "None") info.Add(BuilderValue(value));
        if (info.Count > 0) yield return string.Join(" · ", info);
        if (card.level > 0 || card.linkRating > 0 || card.type == "Token" || card.id < 0)
            yield return (card.linkRating > 0 ? "LINK-" + card.linkRating + " " + LinkArrows(card.linkMarkers)
                : BuilderText(card.type == "XYZ Monster" ? "Rank" : "Level") + " " + card.level) +
                "   ATK " + card.atk + (card.linkRating > 0 ? "" : "   DEF " + card.def);
        if (actor != null) yield return actor.FullName;
        if (!includeDescription) yield break;
        string desc = Description(card);
        if (!string.IsNullOrWhiteSpace(desc)) yield return desc;
    }

    private void DrawPreviewImage()
    {
        if (cardZones.TryGetValue("BuilderDisplay", out var sidebar))
        {
            DrawPreviewImage(sidebar, "BuilderSwitch", ref builderArtSwitch, DuelCardView.DisplayMode.Small);
            if (!Zone("CardInfo").gameObject.activeSelf) return;
        }
        DrawPreviewImage(Zone("Display"), "Switch", ref artSwitch, cardZones.ContainsKey("CardInfo")
            ? DuelCardView.DisplayMode.Large : DuelCardView.DisplayMode.Small);
    }

    private void DrawPreviewImage(Transform display, string switchZone, ref scr_SelectableText toggle,
        DuelCardView.DisplayMode mode)
    {
        bool small = mode == DuelCardView.DisplayMode.Small;
        DuelCardView view = liveBuilder ? (small ? sidebarView : enlargedView) : null;
        if (!liveBuilder) ClearChildren(display);
        else if (view != null)
        {
            view.gameObject.SetActive(previewCard != null);
            if (small) HideCardIcon(view);
            else ClearChildren(view.Art.transform);
        }
        Sprite sprite = null;
        bool asyncPending = false;
        if (previewCard != null)
        {
            if (liveBuilder && mode == DuelCardView.DisplayMode.Small)
            {
                if (!artwork.TryGetCached(previewCard.id, out sprite)) asyncPending = true;
            }
            else sprite = artwork.Get(previewCard.id);
        }
        bool portrait = previewCard != null && HasPortrait(previewActor);
        bool showActor = portrait && (sprite == null || portraitMode.Contains(previewCard.id));
        if (previewCard != null)
        {
            if (view == null)
            {
                view = DuelCardView.Create(display, mode);
                view.Fit();
                if (liveBuilder)
                {
                    if (small) sidebarView = view;
                    else enlargedView = view;
                }
            }
            view.Bind(previewCard, sprite, null, null, false, showActor);
            view.SetName(previewName ?? DuelNames.Card(previewCard));
            if (mode == DuelCardView.DisplayMode.Large)
            {
                view.SetAttributeIcon(artwork.Attribute(previewCard));
                if (showActor) Portrait(view.Art.transform, previewActor);
            }
            else if (showActor) CardIcon(view, previewActor);
        }
        if (asyncPending && view != null)
        {
            var expectedCard = previewCard;
            var expectedActor = previewActor;
            var expectedView = view;
            bool isSidebar = mode == DuelCardView.DisplayMode.Small;
            artwork.RequestAsync(expectedCard.id, (loadedId, loadedSprite) =>
            {
                if (expectedView == null || previewCard != expectedCard || expectedView.BoundCard != expectedCard) return;
                bool p = HasPortrait(expectedActor);
                bool showP = p && (loadedSprite == null || portraitMode.Contains(loadedId));
                if (showP != showActor)
                {
                    HideCardIcon(expectedView);
                    expectedView.SetArt(loadedSprite, showP);
                    if (showP) CardIcon(expectedView, expectedActor);
                }
                else expectedView.SetArt(loadedSprite, showP);
                if (p && loadedSprite != null)
                {
                    if (isSidebar) UpdateArtToggle(switchZone, ref builderArtSwitch, showP);
                    else UpdateArtToggle(switchZone, ref artSwitch, showP);
                }
            });
        }
        if (portrait && sprite != null) UpdateArtToggle(switchZone, ref toggle, showActor);
        else if (toggle != null) toggle.gameObject.SetActive(false);
    }

    private void UpdateArtToggle(string switchZone, ref scr_SelectableText toggle, bool showActor)
    {
        string label = DuelText(showActor ? "art" : "portrait");
        if (toggle == null)
        {
            toggle = Row(switchZone, label, () => {
                if (previewCard == null) return;
                bool showPortrait = portraitMode.Add(previewCard.id);
                if (!showPortrait) portraitMode.Remove(previewCard.id);
                foreach (var tile in switchable)
                {
                    if (tile.id != previewCard.id) continue;
                    ToggleIcon(tile.view, tile.actor, showPortrait);
                }
                foreach (var entry in boardTiles.Values)
                {
                    if (!entry.root.activeSelf || entry.hidden || entry.card?.id != previewCard.id ||
                        entry.view == null || !HasPortrait(entry.actor)) continue;
                    entry.portrait = showPortrait;
                    ToggleIcon(entry.view, entry.actor, showPortrait);
                }
                DrawPreviewImage();
            });
        }
        toggle.gameObject.SetActive(true);
        toggle.SetText(label);
        ((DuelButton)toggle.Validator).SetHint(label);
        toggle.Validate();
    }

    private static void SetTileDrag(GameObject tile, string drag)
    {
        var dragger = tile.GetComponent<CardDrag>();
        if (drag == null)
        {
            if (dragger != null) dragger.enabled = false;
            return;
        }
        if (dragger == null) dragger = tile.AddComponent<CardDrag>();
        dragger.enabled = true;
        dragger.key = drag;
    }

    private GameObject Tile(string zone, Card card, string caption, System.Action click = null,
        System.Action right = null, System.Action hover = null, string drag = null,
        System.Action<string> drop = null, Character_Trainable liveActor = null, string liveName = null,
        bool concealed = false)
    {
        var entry = liveBoard ? TakeTile(zone) : liveBuilder ? TakeBuilderTile(zone) : null;
        var tile = entry?.root ?? Instantiate(CardPrefab("CardTile"), Zone(zone), false);
        var input = entry?.input ?? tile.AddComponent<CardPointer>();
        input.click = click;
        input.right = right;
        input.drop = drop;
        SetTileDrag(tile, drag);
        bool visible = card != null && !concealed;
        var actor = !visible ? null : liveBoard ? liveActor : CardActor(card);
        Sprite sprite = null;
        bool asyncArt = false;
        if (visible)
        {
            if (liveBuilder) asyncArt = !artwork.TryGetCached(card.id, out sprite);
            else sprite = artwork.Get(card.id);
        }
        bool portrait = visible && HasPortrait(actor) && (sprite == null || portraitMode.Contains(card.id));
        bool same = entry != null && entry.card == card && entry.actor == actor && entry.caption == caption &&
            entry.hidden == concealed && entry.portrait == portrait && !entry.artPending && !asyncArt;
        if (same && (liveBuilder || !visible || input.hover != null))
        {
            if (liveBuilder && visible)
            {
                input.hover = hover;
                if (cardZones.TryGetValue("CardInfo", out var cardInfo))
                    input.inspect = builderPage == BuilderPage.Library ? null : (System.Action)(() =>
                    {
                        cardInfo.gameObject.SetActive(true);
                        Preview(card, actor, liveName, inspect: currentScreen == PhoneScreen.Builder);
                    });
            }
            return tile;
        }
        input.hover = input.exit = input.inspect = null;
        var area = tile.transform.Find("Art");
        area.GetComponent<Image>().enabled = false;
        var view = entry?.view;
        if (card != null || concealed)
        {
            bool hand = zone == "Hand" || zone == "OppHand";
            if (view == null)
            {
                view = DuelCardView.Create(area);
                if (hand)
                {
                    var bounds = tile.GetComponent<LayoutElement>();
                    bounds.preferredWidth = LayoutUtility.GetPreferredWidth(view.Rect);
                    bounds.preferredHeight = LayoutUtility.GetPreferredHeight(view.Rect);
                    bounds.flexibleWidth = bounds.flexibleHeight = 0;
                }
                else view.Fit();
            }
            else HideCardIcon(view);
            view.Rect.gameObject.SetActive(true);
            view.Bind(card, sprite, concealed ? artwork.Back() : null, fallbackBack, concealed, portrait);
            if (visible)
            {
                string name = liveName ?? DuelNames.Card(card);
                view.SetName(name);
                if (!liveBoard && caption != null && caption.Length > name.Length &&
                    caption.StartsWith(name, System.StringComparison.Ordinal))
                    view.SetCounters(caption.Substring(name.Length).TrimStart());
                else view.SetCounters(null);
                if (portrait) CardIcon(view, actor);
                if (!liveBoard && !liveBuilder && sprite != null && HasPortrait(actor)) switchable.Add((card.id, view, actor));
            }
        }
        else if (view != null) view.Rect.gameObject.SetActive(false);
        if (entry != null)
        {
            entry.view = view;
            entry.card = card;
            entry.actor = actor;
            entry.caption = caption;
            entry.hidden = concealed;
            entry.portrait = portrait;
            entry.artPending = asyncArt;
        }
        if (asyncArt && entry != null && view != null)
        {
            int expectedId = card.id;
            artwork.RequestAsync(expectedId, (loadedId, loadedSprite) =>
            {
                if (entry.root == null || !entry.root.activeInHierarchy || entry.card == null ||
                    entry.card.id != loadedId || entry.view == null) return;
                entry.artPending = false;
                bool showPortrait = HasPortrait(entry.actor) && (loadedSprite == null || portraitMode.Contains(loadedId));
                if (entry.portrait != showPortrait)
                {
                    entry.portrait = showPortrait;
                    HideCardIcon(entry.view);
                    entry.view.SetArt(loadedSprite, showPortrait);
                    if (showPortrait) CardIcon(entry.view, entry.actor);
                }
                else entry.view.SetArt(loadedSprite, showPortrait);
            });
        }
        tile.transform.Find("Caption").gameObject.SetActive(false);
        var full = tile.transform.Find("Full");
        bool labelOnly = card == null && !concealed;
        full.gameObject.SetActive(labelOnly);
        if (labelOnly) full.GetComponent<scr_HoverableText>().SetText(caption ?? "");
        if (visible && cardZones.TryGetValue("CardInfo", out var info))
        {
            if (liveBuilder)
            {
                // Builder sidebar already shows full card details; avoid redundant hover tooltips on every tile.
                input.hover = hover;
                input.exit = null;
            }
            else
            {
                var handler = cardPage.GetComponent<scr_Canvas_tooltipHandler>();
                var anchor = view.NameText;
                input.hover = () =>
                {
                    hover?.Invoke();
                    handler.NotifyExit();
                    handler.NotifyHover(anchor, string.Join("\n", CardData(card, actor, liveName)));
                };
                input.exit = handler.NotifyExit;
            }
            if (!liveBoard) input.inspect = (liveBuilder && builderPage == BuilderPage.Library) ? null : (System.Action)(() =>
            {
                info.gameObject.SetActive(true);
                Preview(card, actor, liveName, inspect: currentScreen == PhoneScreen.Builder);
            });
        }
        else if (visible) input.hover = hover ?? (() => Preview(card, actor));
        return tile;
    }

    private void DropZone(string name, System.Action<string> drop)
    {
        var go = Zone(name).parent.gameObject;
        var ptr = go.GetComponent<CardPointer>() ?? go.AddComponent<CardPointer>();
        ptr.drop = drop;
    }

    private sealed class CardPageRunner : MonoBehaviour
    {
        internal System.Action onUpdate;
        private void Update() => onUpdate?.Invoke();
    }

    private sealed class CardPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IDropHandler
    {
        public System.Action click, right, hover, exit, inspect;
        public void OnPointerExit(PointerEventData e) => exit?.Invoke();
        public System.Action<string> drop;
        public void OnPointerEnter(PointerEventData e) => hover?.Invoke();
        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging) return;
            exit?.Invoke();
            if (e.button == PointerEventData.InputButton.Left)
            {
                if (e.clickCount == 2 && inspect != null) inspect();
                else click?.Invoke();
            }
            if (e.button == PointerEventData.InputButton.Right) right?.Invoke();
        }
        public void OnDrop(PointerEventData e)
        {
            var source = e.pointerDrag?.GetComponent<CardDrag>();
            if (source == null) return;
            var receive = drop ?? transform.parent.GetComponentInParent<CardPointer>()?.drop;
            if (source.dragKey != null) receive?.Invoke(source.dragKey);
        }
    }

    private sealed class CardDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public string key, dragKey;
        private RectTransform ghost;
        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            dragKey = key;
            var canvas = GetComponentInParent<Canvas>();
            ghost = (RectTransform)Instantiate(transform, canvas != null ? canvas.transform : transform.root, true);
            ghost.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            OnDrag(e);
        }
        public void OnDrag(PointerEventData e) { if (ghost != null) ghost.position = e.position; }
        public void OnEndDrag(PointerEventData e) => ClearDrag();
        private void OnDisable() => ClearDrag();
        private void ClearDrag()
        {
            dragKey = null;
            if (ghost != null) Destroy(ghost.gameObject);
            ghost = null;
        }
    }
}
