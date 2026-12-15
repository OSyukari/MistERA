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
    private readonly List<GameObject> pageObjects = new List<GameObject>();
    private DuelCardView sidebarView;
    private scr_CharPortraitBox sidebarPortrait;
    private static readonly Dictionary<string, GameObject> cardPrefabs = new Dictionary<string, GameObject>();
    private scr_System_CampaignManager cardCampaign;
    private GameObject cardPage;
    private DuelCanvasControls canvasControls;
    private readonly Dictionary<string, List<scr_SelectableText>> fixedGroups =
        new Dictionary<string, List<scr_SelectableText>>();
    private readonly Dictionary<string, List<GameObject>> fixedLabels = new Dictionary<string, List<GameObject>>();
    private CardPageRunner runner;
    private Card previewCard;
    private string previewName;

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
        if (liveBoard) duelHost?.LeaveCombo();
        artwork.CancelPending();
        ReleaseBuilderGrid();
        ReleaseBuilderSearch();
        ReleaseCardFilters();
        CancelProbability();
        CloseGoalEditor();
        if (liveBuilder) ClearCalculator();
        showingCombo = false;
        comboOperations.Clear();
        usedOperations = 0;
        categoryNameInput = null;
        handPickerInput = null;
        handPickerFilter = "";
        libraryFiltersOpen = false;
        if (duelLibrary == library) duelLibrary = null;
        InvalidateDeckList();
        deckPickerRows.Clear();
        pickerPreview = null;
        deckNameInput = deckCommentInput = null;
        rulesetDropdown = banlistDropdown = null;
        sidebarView = null;
        sidebarPortrait = null;
        ClearBoardPool();
        ClearDynamicList(pageButtons, pageObjects);
        fixedGroups.Clear();
        fixedLabels.Clear();
        canvasControls = null;
        cardZones.Clear();
        previewCard = null;
        previewName = null;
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
        ResetLibraryFilters();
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
                runner.onUpdate = () => { artwork.PumpAsync(4); UpdateBuilderGrid(); PollProbability(); };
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
            if (!builder && !match && !liveBoard && !liveBuilder && cardPage != null)
            {
                RefreshSetupPage();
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
            if (!match)
            {
                cardPage = scr_System_SceneManager.current.LoadCanvasIntoScene(this,
                    builder ? deckBuilderCanvas : practiceDuelCanvas).gameObject;
                var menu = cardPage.AddComponent<DeckBuilderMenu>();
                menu.ParentCanvas = ParentCanvas;
                menu.onSelfExit = () =>
                {
                    // A global close has already removed this menu from the scene stack.
                    cardPage = null;
                    GoHome();
                };
            }
            else cardPage = Instantiate(duelCanvas).gameObject;
            canvasControls = cardPage.GetComponent<DuelCanvasControls>();
            canvasControls.Initialize();
            canvasControls.IndexZones(cardZones);
            if (builder)
            {
                canvasControls.PrepareBuilderLayout();
                canvasControls.CopyName.onValueChanged.AddListener(value => builderInput = value);
                cardPage.SetActive(cardCampaign.CurrentViewMode == ViewMode.View_Duel);
                BindFilterDismissal();
            }
            else cardZones["MenuPane"].gameObject.SetActive(false);
            artwork.BeginPage();
            fallbackBack = Resources.Load<Texture2D>("Duel/CelestialBack");
            if (match)
            {
                Zone("Mat").GetComponent<RawImage>().texture = Resources.Load<Texture2D>("Duel/Astrolabe");
                menuSize = ((RectTransform)Zone("Command")).sizeDelta;
                menuTitleMin = ((RectTransform)Zone("CommandTitle")).anchorMin;
                menuContentMax = ((RectTransform)Zone("CommandsPane")).anchorMax;
                Zone("Dismiss").gameObject.AddComponent<CardPointer>();
            }
            else if (!builder)
                FixedButton("Footer", "Back", DuelText("close"), GoBack, LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"));
            if (builder) Zone("CardInfo").gameObject.SetActive(false);
            else if (cardZones.TryGetValue("CardInfo", out var info))
            {
                void Close() => info.gameObject.SetActive(false);
                var dismiss = info.gameObject.AddComponent<CardPointer>();
                dismiss.click = dismiss.right = Close;
                Zone("InfoPanel").gameObject.AddComponent<CardPointer>().right = Close;
                FixedButton("CloseInfo", "CloseCardInfo", LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"), Close);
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
        foreach (string zone in new[] { "Header", "MainTitle", "ExtraTitle", "SideTitle", "Search", "HandTools", "HandTitle" })
            ClearBoardRows(zone);
        ClearBoardRows("LibraryHeader");
        RebuildBuilder();
        TrimBuilderStrips();
        artwork.Trim();
    }

    private Transform Zone(string name)
    {
        if (name == "Menu") cardZones["MenuPane"].gameObject.SetActive(true);
        return cardZones[name];
    }

    private GameObject FixedRoot(string id) => canvasControls.Part(id);
    private static void SetActionText(scr_SelectableText button, string label) =>
        ((FixedDuelButton)button.Validator).SetCaption(label);

    private sealed class FixedDuelButton : DuelButton
    {
        private readonly scr_SelectableText control;

        public FixedDuelButton(scr_panel_Cellphone owner, scr_SelectableText control)
            : base(owner, null, null) => this.control = control;

        public void SetCaption(string label) => control.SetText(label);

        public void Show(string label, System.Action callback, string hint = null)
        {
            Bind(callback, hint ?? label);
            control.Validate();
            SetCaption(label);
        }

        public void ShowCalculation(bool hasResults, string assumptions)
        {
            var phone = (scr_panel_Cellphone)parent;
            if (phone.calculatorRoute != null)
                Show(CalcText("stop"), phone.calculatorHost.StopCombo);
            else if (phone.calculating != null)
                Show(CalculationLabel(0), phone.InvalidateComboRoutes, CalcText("cancel"));
            else
            {
                bool ready = phone.calculatorReady && (phone.liveBoard ||
                    (phone.learningDeck == null && phone.sampleHand.Count > 0));
                Show(CalcText(hasResults ? "again" : "run"), ready ? phone.RequestCalculation : null,
                    CalcText(assumptions));
                if (ready) phone.runOpening = control;
            }
        }
    }
    private T FixedPart<T>(string id) where T : Component => FixedRoot(id).GetComponent<T>();

    private scr_SelectableText FixedAction(string zone, string id, string label, System.Action click,
        string tip = null, bool? toggled = null)
    {
        var button = FixedButton(zone, id, label, click, tip, toggled);
        canvasControls.PlaceRow(button.transform);
        return button;
    }

    private void FixedLabel(string zone, string id, string text, string tip = null)
    {
        var label = FixedPart<scr_HoverableText>(id);
        if (!fixedLabels.TryGetValue(zone, out var labels))
            fixedLabels.Add(zone, labels = new List<GameObject>());
        if (!labels.Contains(label.gameObject)) labels.Add(label.gameObject);
        label.gameObject.SetActive(true);
        canvasControls.PlaceRow(label.transform);
        label.SetText(text);
        label.SetExternalTooltip(tip);
    }

    // Group by refresh lifetime, independently of where the button is placed in the prefab.
    private scr_SelectableText FixedButton(string group, string id, string label, System.Action click,
        string tooltip = null, bool? toggled = null)
    {
        var button = PrepareFixedButton(group, id);
        if (toggled.HasValue)
        {
            button.isButtonToggle = true;
            button.Toggle(true, toggled.Value);
        }
        ((FixedDuelButton)button.Validator).Show(label, click, tooltip);
        return button;
    }

    private scr_SelectableText PrepareFixedButton(string group, string id)
    {
        if (group == "Menu") Zone("MenuPane").gameObject.SetActive(true);
        var button = canvasControls[id];
        if (button.Validator == null)
        {
            RegisterDynamicButton(button, new FixedDuelButton(this, button), pageButtons);
            button.Hover.UseButtonBounds = true;
            if (!fixedGroups.TryGetValue(group, out var buttons))
                fixedGroups.Add(group, buttons = new List<scr_SelectableText>());
            buttons.Add(button);
        }
        button.gameObject.SetActive(true);
        return button;
    }

    private scr_SelectableText Row(string zone, string label, System.Action click = null, string tooltip = null)
    {
        if (zone != "Switch" && (liveBuilder || zone != "Details") && zone != "CloseInfo")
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
        RegisterDynamicButton(button, new DuelButton(this, click, tooltip ?? label), pageButtons);
        button.Hover.UseButtonBounds = true;
        button.Validate();
        button.SetText(label);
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
        BindPortrait(box, actor);
    }

    private static void BindPortrait(scr_CharPortraitBox box, Character_Trainable actor)
    {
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

    private void Preview(Card card, Character_Trainable actor, string nameOverride = null)
    {
        if (card != null) artwork.TryGetCached(card.id, out _);
        if (previewCard == card && actor == previewActor && previewName == nameOverride) return;
        previewName = nameOverride;
        previewCard = card;
        previewActor = actor;
        if (liveBuilder) DrawBuilderDetails();
        else DrawPreviewText();
        DrawPreviewImage();
    }

    private void DrawPreviewText()
    {
        const string zone = "Details";
        ClearChildren(Zone(zone));
        var card = previewCard;
        if (card == null) return;
        foreach (string line in CardData(card, previewActor, previewName)) Row(zone, line);
        // Reset the scroll content without referencing the project's shadowed ScrollRect.
        ((RectTransform)Zone(zone)).anchoredPosition = Vector2.zero;
    }

    private static string CardTitle(Card card, string nameOverride)
    {
        string primary = nameOverride ?? DuelNames.Card(card);
        string alt = nameOverride == null ? DuelNames.AlternateName(card) : string.Empty;
        string title = !string.IsNullOrEmpty(alt) && alt != primary ? primary + " (" + alt + ")" : primary;
        return title + (card.id > 0 ? "  ·  #" + card.id : "");
    }

    private static string CardTypeData(Card card)
    {
        var info = new List<string>();
        foreach (var value in new[] { card.type, card.race, card.attribute.ToString(), card.archetype, card.eraGender })
            if (!string.IsNullOrEmpty(value) && value != "None") info.Add(BuilderValue(value));
        return string.Join(" · ", info);
    }

    private static string CardStats(Card card)
    {
        if (card.level <= 0 && card.linkRating <= 0 && card.type != "Token" && card.id >= 0) return null;
        return (card.linkRating > 0 ? "LINK-" + card.linkRating + " " + LinkArrows(card.linkMarkers)
            : BuilderText(card.type == "XYZ Monster" || card.type == "XYZ Pendulum Effect Monster" ? "Rank" : "Level") + " " + card.level) +
            "   ATK " + card.atk + (card.linkRating > 0 ? "" : "   DEF " + card.def);
    }

    private IEnumerable<string> CardData(Card card, Character_Trainable actor, string nameOverride)
    {
        yield return CardTitle(card, nameOverride);
        string type = CardTypeData(card);
        if (type.Length > 0) yield return type;
        string stats = CardStats(card);
        if (stats != null) yield return stats;
        if (actor != null) yield return actor.FullName;
        string desc = Description(card);
        if (!string.IsNullOrWhiteSpace(desc)) yield return desc;
    }

    private void DrawPreviewImage()
    {
        if (liveBuilder)
        {
            DrawPreviewImage(Zone("BuilderDisplay"), "BuilderSwitch", ref builderArtSwitch, DuelCardView.DisplayMode.Large);
            return;
        }
        DrawPreviewImage(Zone("Display"), "Switch", ref artSwitch, cardZones.ContainsKey("CardInfo")
            ? DuelCardView.DisplayMode.Large : DuelCardView.DisplayMode.Small);
    }

    private void DrawPreviewImage(Transform display, string switchZone, ref scr_SelectableText toggle,
        DuelCardView.DisplayMode mode)
    {
        DuelCardView view = liveBuilder ? sidebarView : null;
        if (!liveBuilder) ClearChildren(display);
        else if (view != null) view.gameObject.SetActive(previewCard != null);
        Sprite sprite = null;
        bool asyncPending = false;
        if (previewCard != null)
        {
            if (liveBuilder) asyncPending = !artwork.TryGetCached(previewCard.id, out sprite);
            else sprite = artwork.Get(previewCard);
            if (!asyncPending) sprite = artwork.Face(previewCard, sprite);
        }
        bool portrait = previewCard != null && HasPortrait(previewActor);
        bool showActor = portrait && (sprite == null || portraitMode.Contains(previewCard.id));
        if (previewCard != null)
        {
            if (view == null)
            {
                if (liveBuilder)
                {
                    var sidebar = FixedRoot("SidebarCard");
                    sidebar.SetActive(true);
                    view = sidebar.GetComponentInChildren<DuelCardView>(true);
                }
                else view = DuelCardView.Create(display, mode);
                view.gameObject.SetActive(true);
                view.Fit();
                if (liveBuilder)
                {
                    view.SetMode(mode);
                    view.showCardTooltip = false;
                    sidebarView = view;
                }
            }
            view.Bind(previewCard, sprite, null, null, false, showActor);
            view.SetName(previewName ?? DuelNames.Card(previewCard));
            view.SetAttributeIcon(artwork.Attribute(previewCard));
            if (mode == DuelCardView.DisplayMode.Large)
            {
                if (liveBuilder) ShowSidebarPortrait(showActor);
                else if (showActor) Portrait(view.Art.transform, previewActor);
            }
            else if (showActor) CardIcon(view, previewActor);
        }
        // A missing file completes RequestAsync inline, including the final toggle state.
        if (sprite != null && (portrait || artwork.CanCycle(previewCard)))
            UpdateArtToggle(switchZone, ref toggle, showActor);
        else if (toggle != null) toggle.gameObject.SetActive(false);
        if (asyncPending && view != null)
        {
            var expectedCard = previewCard;
            var expectedActor = previewActor;
            var expectedView = view;
            artwork.RequestAsync(expectedCard, (loadedId, loadedSprite) =>
            {
                if (expectedView == null || sidebarView != expectedView || previewCard != expectedCard ||
                    previewActor != expectedActor || expectedView.BoundCard != expectedCard) return;
                loadedSprite = artwork.Face(expectedCard, loadedSprite);
                bool p = HasPortrait(expectedActor);
                bool showP = p && (loadedSprite == null || portraitMode.Contains(loadedId));
                expectedView.SetArt(loadedSprite, showP);
                if (showP != showActor) ShowSidebarPortrait(showP);
                if (loadedSprite != null && (p || artwork.CanCycle(expectedCard)))
                    UpdateArtToggle(switchZone, ref builderArtSwitch, showP);
            });
        }
    }

    private void ShowSidebarPortrait(bool visible)
    {
        if (!visible)
        {
            if (sidebarPortrait != null) sidebarPortrait.gameObject.SetActive(false);
            return;
        }
        if (sidebarPortrait == null)
            sidebarPortrait = FixedPart<scr_CharPortraitBox>("SidebarPortrait");
        sidebarPortrait.gameObject.SetActive(true);
        BindPortrait(sidebarPortrait, previewActor);
    }

    private void UpdateArtToggle(string switchZone, ref scr_SelectableText toggle, bool showActor)
    {
        bool variants = artwork.CanCycle(previewCard);
        string label = DuelText(variants ? "next_art" : showActor ? "art" : "portrait");
        if (toggle == null)
        {
            toggle = FixedButton(switchZone, "SwitchArtwork", label, () => {
                if (previewCard == null) return;
                int id = previewCard.id;
                bool actor = HasPortrait(previewActor);
                bool wasPortrait = portraitMode.Remove(id);
                bool changed = artwork.Cycle(previewCard, !actor || wasPortrait);
                bool showPortrait = actor && !wasPortrait && !changed;
                if (showPortrait) portraitMode.Add(id);
                foreach (var entry in boardTiles.Values)
                {
                    if (!entry.root.activeSelf || entry.hidden || entry.card?.id != previewCard.id ||
                        entry.view == null) continue;
                    entry.portrait = showPortrait && HasPortrait(entry.actor);
                    if (changed) entry.view.SetArt(artwork.Get(previewCard), entry.portrait);
                    ToggleIcon(entry.view, entry.actor, entry.portrait);
                }
                DrawPreviewImage();
            });
        }
        toggle.gameObject.SetActive(true);
        ((DuelButton)toggle.Validator).SetHint(variants ? DuelText("next_art_hint") :
            liveBuilder ? BuilderText(showActor ? "art_hint" : "portrait_hint") : label);
        toggle.Validate();
        toggle.SetText(label);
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
        bool concealed = false, BoardTile preplaced = null, int deckCopies = 0, bool copiesMaxed = false)
    {
        var entry = preplaced ?? (liveBoard ? TakeTile(zone) : TakeBuilderTile(zone));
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
            if (!liveBoard) asyncArt = !artwork.TryGetCached(card.id, out sprite);
            else sprite = artwork.Get(card);
            if (!asyncArt) sprite = artwork.Face(card, sprite);
        }
        bool portrait = visible && HasPortrait(actor) && (sprite == null || portraitMode.Contains(card.id));
        bool same = entry != null && entry.card == card && entry.actor == actor && entry.caption == caption &&
            entry.hidden == concealed && entry.portrait == portrait && !entry.artPending && !asyncArt;
        if (same && (input.hover != null || (!visible && zone != "Sample")))
        {
            // A deck edit or banlist change can leave the card and artwork unchanged.
            entry.view?.SetDeckCopies(deckCopies, copiesMaxed);
            return tile;
        }
        if (!liveBoard && input.hovering) input.exit?.Invoke();
        input.hover = input.exit = input.inspect = null;
        var area = preplaced == null ? tile.transform.Find("Art") : null;
        if (area != null) area.GetComponent<Image>().enabled = false;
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
            view.SetDeckCopies(deckCopies, copiesMaxed);
            if (visible)
            {
                view.SetAttributeIcon(artwork.Attribute(card));
                string name = liveName ?? DuelNames.Card(card);
                view.SetName(name);
                if (!liveBoard && caption != null && caption.Length > name.Length &&
                    caption.StartsWith(name, System.StringComparison.Ordinal))
                    view.SetCounters(caption.Substring(name.Length).TrimStart());
                else view.SetCounters(null);
                if (portrait) CardIcon(view, actor);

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
            artwork.RequestAsync(card, (loadedId, loadedSprite) =>
            {
                if (entry.root == null || !entry.root.activeSelf || entry.card == null ||
                    entry.card.id != loadedId || entry.hidden || entry.view == null) return;
                entry.artPending = false;
                loadedSprite = artwork.Face(entry.card, loadedSprite);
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
        if (preplaced == null)
        {
            tile.transform.Find("Caption").gameObject.SetActive(false);
            var full = tile.transform.Find("Full");
            bool labelOnly = card == null && !concealed;
            full.gameObject.SetActive(labelOnly);
            if (labelOnly) full.GetComponent<scr_HoverableText>().SetText(caption ?? "");
        }
        if (visible)
        {
            var handler = cardPage.GetComponent<scr_Canvas_tooltipHandler>();
            var anchor = view.NameText;
            input.hover = () =>
            {
                hover?.Invoke();
                if (!view.showCardTooltip) return;
                handler.NotifyExit();
                handler.NotifyHover(anchor, string.Join("\n", CardData(card, actor, liveName)));
            };
            input.exit = handler.NotifyExit;
        }
        // The full tile, including a label-only placeholder, comes forward in its original slot.
        if (!liveBoard && tile.transform.parent.TryGetComponent<OpeningHandLayout>(out var deckLayout))
        {
            var rect = (RectTransform)tile.transform;
            input.hover += () => input.coveredBy = deckLayout.Reveal(rect);
            input.exit += () => {
                input.coveredBy = null;
                deckLayout.Restore(rect);
            };
        }
        // A pooled tile can change cards without another pointer-enter event.
        if (!liveBoard && input.hovering) input.hover?.Invoke();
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

    private sealed class CardPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IDropHandler, ICanvasRaycastFilter
    {
        public System.Action click, right, hover, exit, inspect;
        internal RectTransform coveredBy;
        public bool IsRaycastLocationValid(Vector2 point, Camera camera) =>
            coveredBy == null || !coveredBy.gameObject.activeInHierarchy ||
            !RectTransformUtility.RectangleContainsScreenPoint(coveredBy, point, camera);
        public bool hovering { get; private set; }
        public void OnPointerExit(PointerEventData e)
        {
            hovering = false;
            exit?.Invoke();
        }
        private void OnDisable()
        {
            if (hovering) OnPointerExit(null);
        }
        public System.Action<string> drop;
        public void OnPointerEnter(PointerEventData e)
        {
            hovering = true;
            hover?.Invoke();
        }
        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging) return;
            // A preview-only card remains hovered until the pointer actually leaves.
            if (click == null && right == null && inspect == null) return;
            OnPointerExit(e);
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
