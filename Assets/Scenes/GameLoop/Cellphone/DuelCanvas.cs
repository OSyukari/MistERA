using System.Collections;
using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Card = CardsDB.CardInfo;
using DuelPage = DuelSession.Page;

public abstract partial class scr_Menu_DuelCanvas
{
    private readonly DuelArtwork artwork = new DuelArtwork();
    private readonly List<scr_SelectableText> pageButtons = new List<scr_SelectableText>();
    private readonly List<GameObject> pageObjects = new List<GameObject>();
    private DuelCardView sidebarView;
    private scr_CharPortraitBox sidebarPortrait;
    private scr_System_CampaignManager cardCampaign;
    private GameObject cardPage;
    private CardPageRunner runner;
    private Coroutine libraryTileFill;
    private readonly Coroutine[] setupTileFill = new Coroutine[2];
    private readonly List<GameObject> activeTileStagings = new List<GameObject>();
    private const double TileFillFrameBudget = 0.010;

    private void DestroyTileStagings()
    {
        for (int i = 0; i < activeTileStagings.Count; i++)
            if (activeTileStagings[i] != null) Destroy(activeTileStagings[i]);
        activeTileStagings.Clear();
    }

    private void CancelLibraryTileFill()
    {
        if (libraryTileFill != null && runner != null) runner.StopCoroutine(libraryTileFill);
        libraryTileFill = null;
    }

    private void CancelSetupTileFill(int seatIndex)
    {
        if ((uint)seatIndex >= (uint)setupTileFill.Length) return;
        if (setupTileFill[seatIndex] != null && runner != null) runner.StopCoroutine(setupTileFill[seatIndex]);
        setupTileFill[seatIndex] = null;
    }

    private void CancelTileFills()
    {
        CancelLibraryTileFill();
        CancelSetupTileFill(0);
        CancelSetupTileFill(1);
        DestroyTileStagings();
    }
    private Card previewCard;
    private int previewSlot = -1;
    private int previewDuelistSeat = -1;
    private MistEra.Duels.Ocg.OcgDuelistInfo previewDuelist;
    private CardPointer highlightedPointer;
    private bool hasPreviewLinks;
    private string previewName;

    private Character_Trainable previewActor;
    // Where the art buttons read and write: one deck copy, or the card's default choice when null.
    private System.Func<string> previewArtRead;
    private System.Action<string> previewArtWrite;
    private string previewArtKey;
    private string PreviewArt => FixedArtPreview ? artwork.FixedChoice(previewCard) : previewArtRead?.Invoke();
    // A builder preview of a card outside the deck (no deck copy) shows fixed art: no portrait, no art choice.
    private bool FixedArtPreview => liveBuilder && previewArtKey == null;
    private bool rendering;

    private static string Description(Card card) => DuelNames.Description(card);

    private void ClearCardPage()
    {
        CancelTileFills();
        CancelPlayback();
        artwork.CancelPending();
        ReleaseBuilderGrid();
        ReleaseBuilderSearch();
        ReleaseCardFilters();
        CancelProbability();
        CloseGoalEditor();
        goalOverrides.Clear();
        if (liveBuilder) ClearCalculator();
        showingCombo = false;
        comboOperations.Clear();
        usedOperations = 0;
        categoryNameInput = null;
        handPickerInput = null;
        handPickerFilter = "";
        if (duelLibrary == library) duelLibrary = null;
        InvalidateDeckList();
        deckNameInput = deckCommentInput = null;
        rulesetDropdown = banlistDropdown = libraryBanDropdown = opponentDropdown = null;
        sidebarView = null;
        sidebarPortrait = null;
        ClearBoardPool();
        ClearDynamicList(pageButtons, pageObjects);
        previewCard = null;
        previewDuelistSeat = -1;
        previewDuelist = null;
        previewSlot = -1;
        pendingPreviewKey = -1;
        highlightedPointer = null;
        hasPreviewLinks = false;
        previewName = null;
        previewActor = null;
        stillPortraits.Clear();
        cardFaces.Clear();
        portraitSizes.Clear();
        projections.Clear();
        ClearArtTarget();
        cardPage = null;
    }

    // Runs as the canvas is destroyed. A normal close also returns the room view.
    private void CloseCardPage(bool returnToRoom)
    {
        if (stagingBoard)
        {
            artwork.Dispose();
            return;
        }
        // Leaving the board ends a test hand duel. It is never saved. Ending it from the board (EndDuel) has
        // already discarded it and reopened the builder.
        if (liveBoard && Session.DiscardTestDuel()) Session.builderResume = null;
        ResetLibraryFilters();
        if (cardCampaign == null && cardPage == null) return;
        var campaign = cardCampaign;
        cardCampaign = null;
        if (campaign != null) campaign.Observer_CurrentViewMode -= OnCardView;
        ClearCardPage();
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
        if (view == ViewMode.View_Duel && !closing && !liveBuilder) RefreshDuelistPortraits();
        if (view == ViewMode.View_Room && runner != null) runner.StartCoroutine(ResumeCardPage());
    }

    private void RefreshDuelistPortraits()
    {
        if (duelistLeft == null || duelistRight == null || closing || liveBuilder) return;
        var first = liveBoard ? duelRoster?.ResolveDuelistPortrait(0) ?? duelPlayer?.PortraitManager : duelPlayer?.PortraitManager;
        duelistLeft.ShowDuelPortrait(first);
        RefreshOpponentPortrait();
    }

    private void RefreshOpponentPortrait()
    {
        PortraitManager second = null;
        if (liveBoard)
        {
            second = duelRoster?.ResolveDuelistPortrait(1);
        }
        else if (practice && selectedBot >= 0 && selectedBot < practiceBots.Count)
        {
            int identity = practiceBots[selectedBot].identity;
            var resident = EraDuelActors.FindProjection(identity);
            if (resident == null)
            {
                // Match card previews without initializing a character or its generated handlers.
                var still = EraDuelActors.TemplateStillInfo(identity);
                if (string.IsNullOrEmpty(still.path)) duelistRight.ShowDuelPortrait(null);
                else artwork.RequestFile(still.path, identity, duelistRight.BeginDuelStill(still.image));
                return;
            }
            second = resident.PortraitManager;
        }
        else if (!practice && !Session.onlineRandomOpponent)
        {
            var actor = SelectedOpponent();
            if (actor != null) second = actor.PortraitManager;
        }
        duelistRight.ShowDuelPortrait(second);
    }

    private IEnumerator ResumeCardPage()
    {
        yield return null;
        while (cardCampaign != null && cardCampaign.CurrentViewMode == ViewMode.View_Room &&
               scr_UpdateHandler.current.Lock) yield return null;
        if (!closing && !Session.TouchSuspended && cardCampaign != null && cardCampaign.CurrentViewMode == ViewMode.View_Room)
        {
            cardCampaign.ChangeCurrentViewMode(ViewMode.View_Duel);
            Refresh();
        }
    }

    // Draws this canvas for the current session. The setup and the board hand over to each other.
    protected void Refresh()
    {
        if (rendering || closing) return;
        rendering = true;
        try
        {
            bool builder = liveBuilder;
            if (cardCampaign == null)
            {
                cardCampaign = scr_System_CampaignManager.current;
                cardCampaign.Observer_CurrentViewMode += OnCardView;
                runner = new GameObject("Duel page controller").AddComponent<CardPageRunner>();
                runner.onUpdate = () => {
                    if (highlightedPointer != null && !highlightedPointer.hovering)
                        highlightedPointer.CheckOverlayHover(Input.mousePosition);
                    if (!CatalogScrollFrozen())
                    {
                        long pump = BuilderClock();
                        int decoded = artwork.PumpAsync(out int skipped, 4);
                        if (decoded > 0 || skipped > 0)
                            BuilderLog("PumpAsync", pump, skipped > 0 ? "skipped=" + skipped : null, decoded);
                    }
                    UpdateBuilderGrid();
                    PollProbability();
                };
                cardCampaign.ChangeCurrentViewMode(ViewMode.View_Duel);
            }
            if (duelPlayer != cardCampaign.Player) LoadDuelSession(cardCampaign.Player);
            bool match = !builder && duelPage == DuelPage.Match && OcgMatch;
            if (!builder && match != liveBoard)
            {
                rendering = false;
                if (match) SwitchToBoard();
                else SwitchToSetup();
                return;
            }
            if (cardPage != null)
            {
                if (match) RebuildDuel();
                else if (builder) RefreshBuilderPage();
                else RefreshSetupPage();
                cardPage.SetActive(cardCampaign.CurrentViewMode == ViewMode.View_Duel);
                return;
            }
            cardPage = gameObject;
            if (builder)
            {
                var b = BuilderCanvas;
                CustomCards.RefreshPlayer(duelPlayer);
                b.PrepareInitialVisibility();
                b.infoSection.copyNameInput.onValueChanged.AddListener(value => builderInput = value);
                cardPage.SetActive(cardCampaign.CurrentViewMode == ViewMode.View_Duel);
                BindFilterDismissal();
                ResumeFromTestDuel();
            }
            artwork.BeginPage();
            fallbackBack = celestialBackTexture;
            if (match)
            {
                var board = BoardCanvas;
                board.matImage.texture = board.matTexture;
                board.PrepareInitialVisibility();
                cardPage.SetActive(cardCampaign.CurrentViewMode == ViewMode.View_Duel);
                if (board.commandMenu.dismissOverlay.GetComponent<CardPointer>() == null)
                    board.commandMenu.dismissOverlay.gameObject.AddComponent<CardPointer>();
                // Swallows left clicks; a right click cancels the open decision when it can, else does nothing.
                var blockerPtr = board.decision.blocker.GetComponent<CardPointer>();
                if (blockerPtr == null) blockerPtr = board.decision.blocker.gameObject.AddComponent<CardPointer>();
                blockerPtr.right = DismissDecision;
                // Any click outside the open pile or chain view closes it.
                var pickerPtr = board.picker.blocker.GetComponent<CardPointer>();
                if (pickerPtr == null) pickerPtr = board.picker.blocker.gameObject.AddComponent<CardPointer>();
                pickerPtr.click = pickerPtr.right = () => CancelBoardInput();
                // Modal click catchers cover the sidebar. Only pass through wheel input over its details.
                foreach (var overlay in new Transform[] { board.commandMenu.dismissOverlay, board.decision.blocker.transform, board.picker.blocker.transform })
                {
                    var relay = overlay.GetComponent<DetailsScrollRelay>() ?? overlay.gameObject.AddComponent<DetailsScrollRelay>();
                    relay.info = board.cardInfo;
                }
            }
            else if (!builder)
            {
                SetupCanvas.PrepareInitialVisibility();
                BindButton(SetupCanvas.footerPanel, SetupCanvas.back, DuelText("close"), GoBack,
                    LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"));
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
        CancelLibraryTileFill();
        artwork.CancelPending();
        artwork.BeginPage();
        RebuildBuilder();
        TrimBuilderStrips();
        artwork.Trim();
    }

    private static void SetActionText(scr_SelectableText button, string label) =>
        ((FixedDuelButton)button.Validator).SetCaption(label);

    private sealed class FixedDuelButton : DuelButton
    {
        private readonly scr_SelectableText control;

        public FixedDuelButton(scr_Menu_DuelCanvas owner, scr_SelectableText control)
            : base(owner, null, null) => this.control = control;

        public void SetCaption(string label) => control.SetText(label);

        // A null label keeps the caption authored in the prefab.
        public void Show(string label, System.Action callback, string hint = null, bool conflict = false)
        {
            Bind(callback, hint ?? label, conflict);
            control.Validate();
            if (label != null) SetCaption(label);
        }

        public void ShowCalculation(bool hasResults, string assumptions)
        {
            var phone = (scr_Menu_DuelCanvas)parent;
            if (phone.calculating != null)
                Show(CalculationLabel(0), phone.InvalidateComboRoutes, CalcText("cancel"));
            else
            {
                bool ready = phone.calculatorReady && phone.learningDeck == null && phone.sampleHand.Count > 0;
                Show(CalcText(hasResults ? "again" : "run"), ready ? phone.RequestCalculation : null,
                    CalcText(assumptions));
                if (ready) phone.runOpening = control;
            }
        }
    }

    private Character_Trainable CardActor(Card card)
    {
        if (card?.id == DeckCatalog.PlayerCardId && !liveBoard) return duelPlayer;
        if (card == null || card.id == 0 || duelRoster == null) return null;
        if (card.id < 0) return card.id >= -2 ? duelRoster.ResolveDuelist(-card.id - 1) : null;
        // Only characters that already exist. A defined character that does not is shown from its definition (Face).
        return duelRoster.Resolve(card.id, ownerSeat: 0) ?? Projection(EraDuelActors.Identity(card));
    }

    // Tiles ask on every redraw. Characters are only created when
    // a duel starts, which rebuilds the page, so the answer (null included) holds for the page.
    private readonly Dictionary<int, Character_Trainable> projections = new Dictionary<int, Character_Trainable>();

    private Character_Trainable Projection(int identity)
    {
        if (!projections.TryGetValue(identity, out var actor))
            projections[identity] = actor = EraDuelActors.Spirit(duelPlayer, identity, false);
        return actor;
    }

    // The portrait a card can switch to: its actor's, else (outside duels) the owner-less preview of the
    // character defined for it. Browsing cards never instantiates a character.
    private readonly Dictionary<(Character_Trainable, Card, string), PortraitManager> cardFaces = new();
    private readonly List<MistEra.Duels.Ocg.OcgEffectInfo> portraitEffects = new();
    private PortraitManager Face(Card card, Character_Trainable actor, int slot = -1)
    {
        if (liveBoard && card != null && actor != null && !actor.HasDuelPresentation)
        {
            int status = 0;
            List<string> providers = null;
            if (boardSnapshot != null && (uint)slot < (uint)boardSnapshot.Length)
            {
                var item = boardSnapshot[slot];
                status |= item.portraitStatus;
                if (item.aroused) status |= 16;
                if (item.actorId > 0 && item.actorId != card.id) status |= 32;
                if (item.actorId == 179530) status |= 512 | 2;
                if ((uint)item.equippedTo < (uint)boardSnapshot.Length &&
                    (card.type?.Contains("Monster") == true || card.type == "Token"))
                    EraCardTags.Add(ref providers, boardSnapshot[item.equippedTo].card?.eraEquippedCardTags);
                foreach (var attachment in boardSnapshot)
                    if (attachment.equippedTo == slot && !attachment.set)
                        EraCardTags.Add(ref providers, attachment.card?.eraEquipTargetTags);
            }
            if (playbackHost == null && ocgHost != null && (uint)slot < (uint)ocgSlotMeta.Count)
            {
                var meta = ocgSlotMeta[slot];
                if (meta.info != null && MistEra.Duels.Ocg.OcgInspection.Card(ocgHost, meta.seat,
                    meta.location, meta.sequence, portraitEffects, OcgViewer))
                {
                    int gender = 0, continuous = 0;
                    int sourceId = boardSnapshot[slot].actorId > 0 ? boardSnapshot[slot].actorId : (int)meta.info.Code;
                    ocgHost.Genders?.TryGetValue(sourceId, out gender);
                    foreach (var effect in portraitEffects)
                    {
                        if (effect.Aroused) status |= 16;
                        if (effect.Code == 0xe0e0 && effect.Value > 0) gender = effect.Value;
                        if (effect.Source == 79630 && effect.Code == 85) continuous |= 1024;
                        if (effect.Source == 79631 && effect.Code == 7) continuous |= 8192;
                        // Public card flags from era.lua. APs use the exact event snapshot.
                        if ((effect.Code & 0x20000000) == 0) continue;
                        status |= (effect.Code & 0x0fffffff) switch
                        {
                            99602 => 1, 99608 or 0xe0ee => 2, 0xe0ef => 4,
                            0xe0f0 => 8, 0xe0ec or 0xe0ed => 64, 0xe0f2 => 128,
                            99650 => 256, 0xe0f1 => 1024, 0xe0e8 => 2048 | 2, 0xe0e3 => 4096,
                            _ => 0
                        };
                    }
                    if (meta.location == MistEra.Duels.Ocg.OcgLocation.MZone && meta.info.FaceUp &&
                        (gender is 1 or 3 || (gender == 0 && card.eraGender is "Female" or "Futanari")))
                        status |= continuous;
                }
            }
            if ((status & 1) != 0) EraCardTags.Add(ref providers, "timestopped");
            var tags = EraCardTags.Resolve(card, status, providers);
            var key = (actor, card, tags == null ? "" : string.Join(" ", tags));
            if (!cardFaces.TryGetValue(key, out var face))
                cardFaces.Add(key, face = actor.PortraitManager.CardPreview(tags));
            return face;
        }
        if (actor != null) return actor.PortraitManager;
        if (liveBoard || card == null || card.id <= 0) return null;
        return EraDuelActors.PreviewPortrait(EraDuelActors.Identity(card));
    }

    // A card with its own OCG or ERA art keeps it when it inherits another card's actor; only an artless one borrows.
    // Cards with eraVariantArtHost (e.g. Pinzhen Xyz) prefer character-bound ERA variant art (<host>_char_<baseId>)
    // when storing a character, and fall back to the stored character's own art/portrait when no variant exists.
    private bool HasOwnArt(Card card) => artwork.OcgCount(card) > 0 || artwork.EraCount(card) > 0;

    private Card StoredActorCard(Card card, int slot)
    {
        if (!liveBoard || card == null || boardSnapshot == null || (uint)slot >= (uint)boardSnapshot.Length) return null;
        int actorId = boardSnapshot[slot].actorId;
        if (boardSnapshot[slot].artHost == 79720 && actorId == card.id) return card;
        if (actorId > 0 && actorId != card.id && DuelCatalog.Current != null)
        {
            var all = DuelCatalog.Current.AllCards;
            for (int i = 0; i < all.Count; i++)
                if (all[i].id == actorId) return all[i];
        }
        return null;
    }

    private Card EffectiveArtCard(Card card, int slot)
    {
        var stored = StoredActorCard(card, slot);
        if (stored == null) return card;
        if (artwork.CharacterVariantChoice(card, stored, boardSnapshot[slot].artHost) != null) return card;
        if (!HasOwnArt(card) || card.eraVariantArtHost > 0) return stored;
        return card;
    }

    private bool InheritedActor(Card card, Character_Trainable actor) =>
        liveBoard && card != null && actor != null && actor != CardActor(card);

    // A card without any OCG or ERA art shows its character's portrait instead of a placeholder face.
    // An inherited actor shows its portrait unless this copy chose an illustration or the card has its own art.
    // Decided by the art file, not the loaded sprite: the placeholder face is never null, and art may still be loading.
    // The portrait check comes last: its first use for a character builds the portrait handlers, which no card with
    // art and no portrait choice needs (most cards while browsing or filtering).
    private bool ShouldShowPortrait(Card card, Character_Trainable actor, Card artCard, string copyArt, bool fixedArt = false)
    {
        if (card == null) return false;
        long mark = BuilderClock();
        bool wanted = card.id == DeckCatalog.PlayerCardId || artCard == null || artwork.Resolve(artCard, copyArt).path == null ||
            (!fixedArt && artwork.WantsPortrait(card, copyArt)) ||
            (InheritedActor(card, actor) && !DuelArtwork.IsIllustration(copyArt) && !HasOwnArt(artCard));
        TileMark(ref mark, TileStep.PortraitResolve);
        if (!wanted) return false;
        bool has = HasCardPortrait(card, actor);
        TileMark(ref mark, TileStep.PortraitHas);
        return has;
    }

    // Outside duels, a character that does not exist yet shows its template still (EraDuelActors.TemplateStill)
    // without building its portrait. An existing character, including one a duel created, uses its own portrait.
    private bool TemplatePortrait(Character_Trainable actor) => actor == null && !liveBoard;

    private bool HasCardPortrait(Card card, Character_Trainable actor) => TemplatePortrait(actor)
        ? CardStill(card, actor).Length > 0
        : HasPortrait(Face(card, actor));

    // The still image a card face shows for its character, or "".
    private string CardStill(Card card, Character_Trainable actor) => CardStillInfo(card, actor).path;

    private (string path, PortraitManager.CharaPortrait_Image image) CardStillInfo(Card card, Character_Trainable actor)
    {
        if (TemplatePortrait(actor))
            return card == null || card.id <= 0 ? ("", null) : EraDuelActors.TemplateStillInfo(EraDuelActors.Identity(card));
        return actor != null && HasPortrait(actor.PortraitManager) ? StillPortrait(actor.PortraitManager) : ("", null);
    }

    // The board shows each copy's art from the deck. Art cannot be changed during a duel.
    private string BoardArt(int slot) =>
        boardSnapshot != null && (uint)slot < (uint)boardSnapshot.Length ? boardSnapshot[slot].art : null;

    // The copy's choice applies only while the card shows its own art.
    private string TileArt(Card card, Card artCard, int slot, string art)
    {
        if (artCard != card) return null;
        if (liveBoard && slot >= 0)
        {
            var stored = StoredActorCard(card, slot);
            if (stored != null)
            {
                string charVariant = artwork.CharacterVariantChoice(card, stored, boardSnapshot[slot].artHost);
                if (charVariant != null) return charVariant;
            }
            return BoardArt(slot);
        }
        return art;
    }

    private void ClearArtTarget()
    {
        previewArtRead = null;
        previewArtWrite = null;
        previewArtKey = null;
    }

    private static bool HasPortrait(PortraitManager face) => face != null && face.HasAnyPortrait;

    private static void BindPortrait(scr_CharPortraitBox box, PortraitManager face)
    {
        if (face.Owner == null || face.IsCardPreview)
        {
            box.InitializePreview(face);
            return;
        }
        var campaign = scr_System_CampaignManager.current;
        var previous = campaign.CurrentTargetEXPortrait;
        try { box.InitializeWithArgument(face.Owner); }
        finally { campaign.CurrentTargetEXPortrait = previous; }
    }

    // Art can also hold the animated illustration, so find the portrait among its children.
    private static scr_CharPortraitBox FindCardPortrait(Transform art)
    {
        for (int i = 0; i < art.childCount; i++)
            if (art.GetChild(i).TryGetComponent<scr_CharPortraitBox>(out var box)) return box;
        return null;
    }

    // Small card faces show the full character portrait, like the large view. Pooled tiles reuse their box.
    private void CardPortrait(DuelCardView view, PortraitManager face)
    {
        if (!HasPortrait(face))
        {
            view.ShowPortraitFallback();
            return;
        }
        var art = view.Art.transform;
        var box = FindCardPortrait(art);
        if (box == null)
            box = Instantiate(portraitPrefab, art, false).GetComponent<scr_CharPortraitBox>();
        box.cardView = view;
        box.gameObject.SetActive(true);
        BindPortrait(box, face);
        box.RefreshCardPortrait();
    }

    // Still portrait file per portrait, kept for the page so a random fallback image stays the same.
    private readonly Dictionary<PortraitManager, (string path, PortraitManager.CharaPortrait_Image image)> stillPortraits = new();
    private readonly Dictionary<string, Vector2> portraitSizes = new();

    private (string path, PortraitManager.CharaPortrait_Image image) StillPortrait(PortraitManager face)
    {
        if (!stillPortraits.TryGetValue(face, out var still))
        {
            string key = face.StillPortraitPath(out var image);
            stillPortraits[face] = still = (string.IsNullOrEmpty(key) ? "" : scr_System_Serializer.current.GetFullPath(key), image);
        }
        return still;
    }

    // A tile's portrait. Duels show the full portrait. Elsewhere (deck editing, setup) many tiles are visible at once,
    // so a tile shows the portrait's still image as its card art instead of a portrait box each.
    private void TilePortrait(BoardTile entry, DuelCardView view, Card card, Character_Trainable actor)
    {
        if (!HasCardPortrait(card, actor)) return;
        var (path, image) = liveBoard ? ("", null) : CardStillInfo(card, actor);
        if (path.Length == 0)
        {
            CardPortrait(view, Face(card, actor, entry?.input?.boardSlot ?? previewSlot));
            return;
        }
        view.SetMotion(null);
        // A tile shows the thumbnail. The large preview (no tile entry) shows the full image.
        bool thumb = entry != null;
        void Show(Sprite sprite)
        {
            if (sprite == null)
            {
                view.ShowPortraitFallback();
                return;
            }
            var size = sprite.rect.size;
            if (thumb && image != null && !scr_CharPortraitBox.HasDefaultOffsets(image) &&
                !portraitSizes.TryGetValue(path, out size))
            {
                // Read only the header. The cached thumbnail has already been downscaled.
                portraitSizes[path] = size = PortraitImageInfo.TryGetSize(path, out int width, out int height)
                    ? new Vector2(width, height) : Vector2.zero;
            }
            view.SetPortraitStill(sprite, image, size);
        }
        if (artwork.TryGetCachedFile(path, out var cached, thumb))
        {
            Show(cached);
            return;
        }
        artwork.RequestFile(path, card.id, (_, loaded) =>
        {
            if (view == null || view.BoundCard != card || (entry != null && (!entry.portrait || entry.card != card || entry.actor != actor))) return;
            if (entry == null && (previewActor != actor || !ShouldShowPortrait(card, actor,
                EffectiveArtCard(card, previewSlot), PreviewArt, FixedArtPreview))) return;
            Show(loaded);
        }, thumb);
    }

    private static void HideCardPortrait(DuelCardView view)
    {
        var box = FindCardPortrait(view.Art.transform);
        if (box != null) box.gameObject.SetActive(false);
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
        if (!liveBuilder || BuilderCanvas.cardInfoOverlay == null ||
            !BuilderCanvas.cardInfoOverlay.gameObject.activeSelf) return false;
        BuilderCanvas.cardInfoOverlay.gameObject.SetActive(false);
        return true;
    }

    private void Preview(Card card) => Preview(card, CardActor(card));

    // A deck copy passes its key and accessors. Board slots use the duel's own choices.
    private void Preview(Card card, Character_Trainable actor, string nameOverride = null, int slot = -1,
        string artKey = null, System.Func<string> readArt = null, System.Action<string> writeArt = null,
        bool refresh = false, int duelistSeat = -1)
    {
        if (liveBoard && slot >= 0)
        {
            artKey = "Board:" + slot;
            readArt = () => BoardArt(slot);
            writeArt = null;
        }
        if (card != null)
        {
            var artCard = EffectiveArtCard(card, slot);
            artwork.TryGetCached(artCard, liveBuilder && artKey == null ? artwork.FixedChoice(artCard)
                : TileArt(card, artCard, slot, readArt?.Invoke()), out _);
        }
        if (!refresh && previewCard == card && actor == previewActor && previewName == nameOverride && previewSlot == slot &&
            previewArtKey == artKey && previewDuelistSeat == duelistSeat) return;
        if (liveBoard && (previewSlot != slot || previewCard != card || previewActor != actor || previewName != nameOverride))
            BoardCanvas.cardInfo.SetOriginalAvailable(false, null);
        previewArtKey = artKey;
        previewArtRead = readArt;
        previewArtWrite = writeArt;
        previewSlot = slot;
        previewDuelistSeat = duelistSeat;
        // Text and artwork share one snapshot. During playback the core is ahead of the visible board.
        previewDuelist = duelistSeat >= 0 && playbackHost == null ? ocgHost.DuelistSnapshot(duelistSeat) : null;
        previewName = nameOverride;
        previewCard = card;
        previewActor = actor;
        if (liveBuilder) DrawBuilderDetails();
        else DrawPreviewText(refresh);
        DrawPreviewImage();
    }

    private string BoardDescription(Card card, int slot)
    {
        if (card == null) return null;
        string effect = Description(card);
        if (boardSnapshot == null || (uint)slot >= (uint)boardSnapshot.Length ||
            !boardSnapshot[slot].aroused) return effect;
        string status = DuelText("aroused");
        return string.IsNullOrWhiteSpace(effect) ? status : status + "\n" + effect;
    }

    private void DrawPreviewText(bool refresh)
    {
        if (liveBoard)
        {
            var info = BoardCanvas.cardInfo;
            var detailsRoot = info.cardDetails.transform;
            ClearRows(detailsRoot);
            hasPreviewLinks = false;
            bool hasPreview = previewCard != null;
            if (!refresh || highlightedPointer == null || highlightedPointer.boardSlot != previewSlot)
            {
                highlightedPointer = null;
                if (hasPreview) info.SetCardHovered(false);
                else info.ResetFold();
            }
            if (info.cardInfoRoot != null) info.cardInfoRoot.gameObject.SetActive(hasPreview);
            info.detailsPane.gameObject.SetActive(hasPreview);
            if (!hasPreview)
            {
                info.SetTouchVisible(false);
                info.SetStatus(null, null);
                return;
            }
            // The card's full details come first. Board state follows as rows after the fixed slots.
            bool hasLive = TryGetOcgLivePreview(previewSlot, out var liveInfo, out var liveHints, out string liveGender);
            InspectPreviewEffects(hasLive);
            DrawCardSlots(previewCard, PreviewRelatedCard, null, hasLive ? liveInfo : null, hasLive ? liveGender : null);
            string section = null;
            DrawStatus(detailsRoot, hasLive ? liveInfo : null, hasLive ? liveHints : null);
            if (hasLive && liveHints != null)
            {
                if (liveHints.Turn > 0) AddRow(detailsRoot, BuilderText("live_turn_count", liveHints.Turn));
                if (liveHints.CardCode != 0) AddRow(detailsRoot, BuilderText("live_hint_card", OcgCardName(liveHints.CardCode)));
                if (liveHints.Race != 0)
                {
                    var races = MistEra.Duels.Ocg.OcgEraCards.RaceNames(liveHints.Race);
                    for (int i = 0; i < races.Count; i++) races[i] = BuilderValue(races[i]);
                    if (races.Count > 0) AddRow(detailsRoot, BuilderText("live_hint_race", string.Join("/", races)));
                }
                if (liveHints.Attribute != 0)
                {
                    var attrs = MistEra.Duels.Ocg.OcgEraCards.AttributeNames(liveHints.Attribute);
                    for (int i = 0; i < attrs.Count; i++) attrs[i] = BuilderValue(attrs[i]);
                    if (attrs.Count > 0) AddRow(detailsRoot, BuilderText("live_hint_attr", string.Join("/", attrs)));
                }
                if (liveHints.HasNumber) AddRow(detailsRoot, BuilderText("live_hint_number", liveHints.Number));
            }
            if (previewSlot >= 0 && playbackHost == null)
            {
                foreach (var link in LinkedCards(boardSnapshot, previewSlot))
                {
                    if (section != link.section)
                    {
                        section = link.section;
                        AddRow(detailsRoot, DuelText(section));
                    }
                    var related = boardSnapshot[link.slot];
                    if (related.card == null)
                        AddRow(detailsRoot, BoardLabel("Hidden"));
                    else
                    {
                        hasPreviewLinks = true;
                        AddRow(detailsRoot, related.name, () => InspectBoardLink(link.slot), Description(related.card));
                    }
                }
            }
            if (!refresh) ResetDuelScroll((RectTransform)detailsRoot);
            return;
        }
    }

    private static string CardTitle(Card card, string nameOverride)
    {
        string primary = nameOverride ?? DuelNames.Card(card);
        string alt = nameOverride == null ? DuelNames.AlternateName(card) : string.Empty;
        string title = !string.IsNullOrEmpty(alt) && alt != primary ? primary + " (" + alt + ")" : primary;
        return title;
    }

    private static string CardIds(Card card)
    {
        if (card.ocgId > 0 && card.eraocgId > 0)
            return BuilderText("card_ids", card.ocgId, card.eraocgId);
        int id = card.ocgId > 0 ? card.ocgId : card.eraocgId > 0 ? card.eraocgId : card.id;
        return id > 0 ? id.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    private static string FormatLiveStat(int current, int printed)
    {
        string text = current < 0 ? "?" : current.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (current >= 0 && printed >= 0)
        {
            if (current > printed) return BuilderText("stat_up", text);
            if (current < printed) return BuilderText("stat_down", text);
        }
        return text;
    }

    private static string CardTypeData(Card card, bool showArchetype = true,
        MistEra.Duels.Ocg.OcgCardInfo liveInfo = null, string liveGender = null)
    {
        if (liveInfo != null && liveInfo.Type != 0)
        {
            var live = new List<string>();
            string cardType = MistEra.Duels.Ocg.OcgEraCards.CardTypeName(liveInfo.Type) ?? card.type;
            if (!string.IsNullOrEmpty(cardType) && cardType != "None")
                live.Add(DuelFaceLabels.LiveTypeName(cardType, liveInfo.Type, card));
            bool isMonster = (liveInfo.Type & MistEra.Duels.Ocg.OcgEraCards.TypeMonster) != 0;
            if (isMonster)
            {
                if ((liveInfo.Type & MistEra.Duels.Ocg.OcgEraCards.TypeTuner) != 0) live.Add(BuilderValue("Tuner"));
                var races = MistEra.Duels.Ocg.OcgEraCards.RaceNames(liveInfo.Race, card.race);
                for (int i = 0; i < races.Count; i++) live.Add(BuilderValue(races[i]));
                var attrs = MistEra.Duels.Ocg.OcgEraCards.AttributeNames(liveInfo.Attribute);
                for (int i = 0; i < attrs.Count; i++) live.Add(BuilderValue(attrs[i]));
            }
            else if (cardType == "Spell Card" || cardType == "Trap Card")
            {
                live.Add(BuilderValue(MistEra.Duels.Ocg.OcgEraCards.SpellTrapSubType(liveInfo.Type)));
            }
            if (showArchetype && !string.IsNullOrEmpty(card.archetype) && card.archetype != "None")
                live.Add(BuilderValue(card.archetype));
            string gender = string.IsNullOrEmpty(liveGender) ? card.eraGender : liveGender;
            if (!string.IsNullOrEmpty(gender) && gender != "None") live.Add(BuilderValue(gender));
            return string.Join(" · ", live);
        }
        var info = new List<string>();
        if (!string.IsNullOrEmpty(card.type) && card.type != "None") info.Add(DuelFaceLabels.TypeName(card));
        if (DuelFaceLabels.IsTuner(card)) info.Add(BuilderValue("Tuner"));
        foreach (var value in new[] { card.race, card.attribute.ToString(), showArchetype ? card.archetype : null, card.eraGender })
            if (!string.IsNullOrEmpty(value) && value != "None") info.Add(BuilderValue(value));
        return string.Join(" · ", info);
    }

    private static string CardStats(Card card, MistEra.Duels.Ocg.OcgCardInfo liveInfo = null)
    {
        if (card.id == DuelState.MaterialTokenId || card.typeline?.Contains("Overlay") == true) return null;
        if (liveInfo != null && liveInfo.Type != 0)
        {
            bool isMonster = (liveInfo.Type & MistEra.Duels.Ocg.OcgEraCards.TypeMonster) != 0;
            bool isPendulum = (liveInfo.Type & MistEra.Duels.Ocg.OcgEraCards.TypePendulum) != 0;
            if (!isMonster && !isPendulum) return null;
            string line = null;
            if (isMonster)
            {
                bool isLink = (liveInfo.Type & MistEra.Duels.Ocg.OcgEraCards.TypeLink) != 0;
                bool isXyz = (liveInfo.Type & MistEra.Duels.Ocg.OcgEraCards.TypeXyz) != 0;
                int baseAtk = card.atk >= 0 ? card.atk : liveInfo.BaseAttack;
                int baseDef = card.def >= 0 ? card.def : liveInfo.BaseDefense;
                line = (isLink
                    ? "LINK-" + FormatLiveStat((int)liveInfo.Link, card.linkRating) + " " + LinkArrows((int)liveInfo.LinkMarker)
                    : BuilderText(isXyz ? "Rank" : "Level") + " " + FormatLiveStat((int)(isXyz ? liveInfo.Rank : liveInfo.Level), card.level))
                    + "   ATK " + FormatLiveStat(liveInfo.Attack, baseAtk)
                    + (isLink ? "" : "   DEF " + FormatLiveStat(liveInfo.Defense, baseDef));
            }
            if (isPendulum)
            {
                bool hasPrinted = DuelFaceLabels.TryPendulumScales(card, out int pLeft, out int pRight);
                if (!isMonster || !hasPrinted || liveInfo.LeftScale != pLeft || liveInfo.RightScale != pRight)
                {
                    string scale = "P " + FormatLiveStat((int)liveInfo.LeftScale, hasPrinted ? pLeft : -1)
                        + "/" + FormatLiveStat((int)liveInfo.RightScale, hasPrinted ? pRight : -1);
                    line = string.IsNullOrEmpty(line) ? scale : line + "   " + scale;
                }
            }
            return line;
        }
        if (card.level <= 0 && card.linkRating <= 0 && card.type != "Token" && card.id >= 0) return null;
        return (card.linkRating > 0 ? "LINK-" + card.linkRating + " " + LinkArrows(card.linkMarkers)
            : BuilderText(card.type == "XYZ Monster" || card.type == "XYZ Pendulum Effect Monster" ? "Rank" : "Level") + " " + card.level) +
            "   ATK " + card.atk + (card.linkRating > 0 ? "" : "   DEF " + card.def);
    }

    private void DrawLinkedCharacters(DuelCardDetails.ListSlot slot, Card card, MistEra.Duels.Ocg.OcgCardInfo liveInfo)
    {
        ClearRows(slot.rows);
        slot.root.SetActive(false);
        if (card == null) return;
        // Distinct actors can share a generic base template and even the same display name.
        var shown = new HashSet<(Character_Trainable actor, int identity)>();
        void AddName(string name, string id, Character_Trainable actor, int identity)
        {
            if (string.IsNullOrWhiteSpace(name) || !shown.Add((actor, identity))) return;
            if (shown.Count == 1)
            {
                slot.root.SetActive(true);
                slot.rows.gameObject.SetActive(true);
                BindLabel(slot.root.transform, slot.heading, BuilderText("linked_characters"));
            }
            AddRow(slot.rows, name, tip: string.IsNullOrEmpty(id) ? null : BuilderText("character_id", id));
        }
        void AddActor(Character_Trainable actor)
        {
            AddName(actor.FullName, string.IsNullOrEmpty(actor.baseTemplateID) ? actor.BaseID : actor.baseTemplateID, actor, 0);
        }
        void AddDefinition(int identity, Card definition)
        {
            if (EraDuelActors.HasResident(identity))
                AddName(EraDuelActors.TemporaryName(identity, definition), EraDuelActors.Character(identity), null, identity);
        }
        bool hasSlot = liveBoard && boardSnapshot != null && (uint)previewSlot < boardSnapshot.Length;
        int seat = hasSlot ? boardSnapshot[previewSlot].ownerSeat ?? boardSnapshot[previewSlot].seat : 0;
        void AddCode(int code, int ownerSeat)
        {
            if (code <= 0) return;
            var actor = duelRoster?.Resolve(code, ownerSeat: ownerSeat);
            if (actor != null) { AddActor(actor); return; }
            var def = DuelCatalog.Current?.Definition(code);
            int identity = def != null ? EraDuelActors.Identity(def) : code;
            var projected = hasSlot ? null : Projection(identity);
            if (projected != null) AddActor(projected);
            else AddDefinition(identity, def ?? card);
        }
        if (liveInfo != null)
        {
            int origin1 = (int)liveInfo.ArtOrigin;
            int origin2 = 0;
            for (int i = 0; i < inspectedEffects.Count; i++)
            {
                var effect = inspectedEffects[i];
                if ((effect.Code & 0x20000000) == 0 || effect.Value <= 0) continue;
                uint flag = effect.Code & 0x0fffffff;
                if (flag == 0xe0e1 && origin1 <= 0) origin1 = effect.Value;
                else if (flag == 0xe0f5) origin2 = effect.Value;
            }
            if ((origin1 > 0 && origin1 != card.id) || origin2 > 0)
            {
                AddCode(origin1 > 0 ? origin1 : card.id, seat);
                if (origin2 > 0) AddCode(origin2, hasSlot ? boardSnapshot[previewSlot].secondaryOwnerSeat ?? seat : seat);
                if (shown.Count > 0) return;
            }
        }
        var links = card.LinkedIdentities();
        if (links != null && links.Length > 1)
        {
            for (int i = 0; i < links.Length; i++)
            {
                var actor = duelRoster?.Resolve(card.id, i, seat) ?? (hasSlot ? null : Projection(links[i]));
                if (actor != null) AddActor(actor);
                else AddDefinition(links[i], card);
            }
            if (shown.Count > 0) return;
        }
        if (previewActor != null) AddActor(previewActor);
        else AddDefinition(EraDuelActors.Identity(card), card);
    }

    private IEnumerable<string> CardData(Card card, Character_Trainable actor, string nameOverride)
    {
        yield return CardTitle(card, nameOverride) + (card.id > 0 ? "  ·  #" + card.id : "");
        string type = CardTypeData(card);
        if (type.Length > 0) yield return type;
        string stats = CardStats(card);
        if (stats != null) yield return stats;
        if (actor != null) yield return actor.FullName;
        string desc = Description(card);
        if (!string.IsNullOrWhiteSpace(desc)) yield return desc;
    }

    // The builder and duel sidebars share these detail slots. Each slot hides while it is empty.
    // A null openField shows the fields as plain text.
    private void DrawCardSlots(Card card, System.Action<Card> openRelative, System.Action<string> openField,
        MistEra.Duels.Ocg.OcgCardInfo liveInfo = null, string liveGender = null)
    {
        var slots = ActiveCardDetails;
        slots.duelEffect.gameObject.SetActive(false);
        slots.exclusionFields.SetActive(false);
        slots.gameObject.SetActive(true);
        var fields = DuelCatalog.Current.Fields;
        // Each field shows once: 字段 first, then 关联. The archetype stays on the type line only when 字段 omits it.
        var members = new List<string>();
        var memberSet = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var key in fields.Members(card.id))
            if (memberSet.Add(key)) members.Add(key);
        var addedMembers = liveInfo != null ? AddLiveMembers(inspectedEffects, memberSet, members) : null;
        SetSlot(slots.title, CardTitle(card, previewName));
        SetSlot(slots.ids, CardIds(card));
        SetSlot(slots.typeData, CardTypeData(card, !memberSet.Contains(card.archetype ?? ""), liveInfo, liveGender));
        SetSlot(slots.stats, CardStats(card, liveInfo));
        // A defined character that does not exist yet is named from its definition.
        DrawLinkedCharacters(slots.linkedCharacters, card, liveInfo);
        SetSlot(slots.description, Description(card));
        var parents = fields.ParentCards(card.id);
        var children = fields.ChildCards(card.id);
        var references = new List<string>();
        foreach (var key in fields.References(card.id))
            if (!memberSet.Contains(key) && (!key.StartsWith("#", System.StringComparison.Ordinal) ||
                !int.TryParse(key.Substring(1), out int id) || (!Lists(children, id) && !Lists(parents, id))))
                references.Add(key);
        Links(slots.memberFields, "members_title", members, addedMembers);
        Links(slots.referenceFields, "references_title", references);
        Family(slots.parentCards, "parents_title", parents);
        Family(slots.childCards, "children_title", children);

        bool Lists(IReadOnlyList<int> ids, int id)
        {
            for (int i = 0; i < ids.Count; i++)
                if (ids[i] == id) return true;
            return false;
        }

        void Family(DuelCardDetails.ListSlot slot, string heading, IReadOnlyList<int> ids)
        {
            ClearRows(slot.rows);
            slot.root.SetActive(ids.Count > 0);
            if (ids.Count == 0) return;
            BindLabel(slot.root.transform, slot.heading, BuilderText(heading));
            foreach (int id in ids)
            {
                var relative = DuelCatalog.Current.Definition(id);
                string name = DuelNames.Card(relative);
                AddRow(slot.rows, name, () => openRelative(relative), BuilderText("preview_relative", name));
            }
        }

        void SetSlot(DuelCardDetails.Slot slot, string value)
        {
            bool show = !string.IsNullOrWhiteSpace(value);
            slot.root.SetActive(show);
            if (show) BindLabel(slot.root.transform, slot.label, value);
        }

        void Links(DuelCardDetails.ListSlot slot, string heading, List<string> keys, HashSet<string> added = null)
        {
            ClearRows(slot.rows);
            slot.root.SetActive(keys.Count > 0);
            if (keys.Count == 0) return;
            BindLabel(slot.root.transform, slot.heading, BuilderText(heading));
            keys.Sort((a, b) => string.Compare(fields.Label(a), fields.Label(b)));
            foreach (var key in keys)
            {
                string label = fields.Label(key);
                string link = BuilderText("field_link", label);
                if (added?.Contains(key) == true) link = BuilderText("stat_up", link);
                if (openField == null) AddRow(slot.rows, link);
                else AddRow(slot.rows, link, () => openField(key), BuilderText("field_hint", label));
            }
        }
    }

    private void DrawPreviewImage()
    {
        if (liveBuilder)
        {
            DrawPreviewImage(BuilderCanvas.sidebarSection.builderDisplay, null, DuelCardView.DisplayMode.Large);
            return;
        }
        if (liveBoard)
        {
            DrawPreviewImage(BoardCanvas.cardInfo.displayArea, null, DuelCardView.DisplayMode.Large);
            return;
        }
    }

    private void DrawPreviewImage(Transform display, string switchZone, DuelCardView.DisplayMode mode)
    {
        bool embedded = liveBuilder || liveBoard;
        DuelCardView view = embedded ? sidebarView : null;
        if (!embedded) ClearChildren(display);
        else if (view != null) view.gameObject.SetActive(previewCard != null);
        Sprite sprite = null;
        bool asyncPending = false;
        var artCard = EffectiveArtCard(previewCard, previewSlot);
        string copyArt = TileArt(previewCard, artCard, previewSlot, PreviewArt);
        if (artCard != null)
        {
            // The sidebar view persists, so its art can arrive later. A page-built view loads at once.
            if (embedded) asyncPending = !artwork.TryGetCached(artCard, copyArt, out sprite);
            else sprite = artwork.Get(artCard, copyArt);
            if (!asyncPending) sprite = artwork.Face(artCard, sprite);
        }
        bool showActor = ShouldShowPortrait(previewCard, previewActor, artCard, copyArt, FixedArtPreview);
        if (previewCard != null)
        {
            if (view == null)
            {
                if (embedded)
                {
                    var sidebar = liveBoard ? BoardCanvas.cardInfo.sidebarCard : BuilderCanvas.sidebarSection.sidebarCard;
                    view = sidebar.View;
                    // The canvas saves the prefab root inactive. Its Palette sits next to the view.
                    sidebar.gameObject.SetActive(true);
                    sidebar.Palette.gameObject.SetActive(false);
                }
                else view = DuelCardView.CreateFrom(duelCardViewPrefab, display, mode);
                view.gameObject.SetActive(true);
                view.Fit();
                if (embedded)
                {
                    view.SetMode(mode);
                    view.showCardTooltip = false;
                    sidebarView = view;
                }
            }
            view.Artwork = artwork;
            view.Bind(previewCard, sprite, null, null, false, showActor);
            view.SetMotion(showActor || artCard == null ? null : artwork.Video(artCard, copyArt));
            TryGetOcgLivePreview(previewSlot, out var liveInfo, out _, out string liveGender);
            bool original = false;
            if (liveBoard)
            {
                var panel = BoardCanvas.cardInfo;
                bool changed = view.FaceChanged(liveInfo, liveGender);
                panel.SetOriginalAvailable(changed, DrawPreviewImage);
                original = panel.ShowingOriginal;
                if (changed)
                {
                    BindButton(null, panel.originalToggle, BuilderText("face_original"), panel.ToggleOriginal,
                        BuilderText(original ? "face_current_hint" : "face_original_hint"), toggled: original);
                }
            }
            view.SetName(original ? DuelNames.Card(previewCard) : previewName ?? DuelNames.Card(previewCard));
            view.BindFace(original ? null : liveInfo, liveGender);
            if (mode == DuelCardView.DisplayMode.Large)
            {
                if (embedded) ShowSidebarPortrait(showActor);
                else if (showActor && TemplatePortrait(previewActor)) TilePortrait(null, view, previewCard, previewActor);
                else if (showActor) CardPortrait(view, Face(previewCard, previewActor, previewSlot));
            }
            else if (showActor) TilePortrait(null, view, previewCard, previewActor);
        }
        // A missing file completes RequestAsync inline, including the final button state.
        UpdateArtButtons(switchZone, artCard, copyArt, showActor);
        if (asyncPending && view != null)
        {
            var expectedCard = previewCard;
            var expectedActor = previewActor;
            var expectedView = view;
            string expectedKey = previewArtKey;
            artwork.RequestAsync(artCard, copyArt, (loadedId, loadedSprite) =>
            {
                if (expectedView == null || sidebarView != expectedView || previewCard != expectedCard ||
                    previewActor != expectedActor || expectedView.BoundCard != expectedCard ||
                    previewArtKey != expectedKey || TileArt(previewCard, artCard, previewSlot, PreviewArt) != copyArt) return;
                loadedSprite = artwork.Face(artCard, loadedSprite);
                bool showP = ShouldShowPortrait(expectedCard, expectedActor, artCard, copyArt, FixedArtPreview);
                expectedView.SetArt(loadedSprite, showP);
                expectedView.SetMotion(showP ? null : artwork.Video(artCard, copyArt));
                // SetArt replaced a template still, so show it again.
                if (showP != showActor || (showP && (liveBuilder || TemplatePortrait(expectedActor)))) ShowSidebarPortrait(showP);
                else if (showP && sidebarPortrait != null) sidebarPortrait.RefreshCardPortrait();
                UpdateArtButtons(switchZone, artCard, copyArt, showP);
            });
        }
    }

    private void ShowSidebarPortrait(bool visible)
    {
        // A character that does not exist yet shows its template still as the card art, like the tiles.
        bool still = visible && TemplatePortrait(previewActor) && sidebarView != null;
        if (!visible || still)
        {
            if (sidebarPortrait != null) sidebarPortrait.gameObject.SetActive(false);
            if (still) TilePortrait(null, sidebarView, previewCard, previewActor);
            return;
        }
        if (sidebarPortrait == null)
            sidebarPortrait = liveBoard ? BoardCanvas.cardInfo.SidebarPortrait : BuilderCanvas.sidebarSection.SidebarPortrait;
        sidebarPortrait.deckPreview = liveBuilder ? sidebarView : null;
        sidebarPortrait.cardView = sidebarView;
        sidebarPortrait.gameObject.SetActive(true);
        BindPortrait(sidebarPortrait, Face(previewCard, previewActor, previewSlot));
        if (liveBuilder) sidebarPortrait.RefreshDeckFrame(sidebarPortrait.currentHandler);
        sidebarPortrait.RefreshCardPortrait();
    }

    private void HideArtButtons()
    {
        if (!liveBuilder) return;
        var s = BuilderCanvas.sidebarSection;
        if (s.useOcgArt != null) s.useOcgArt.gameObject.SetActive(false);
        if (s.useEraArt != null) s.useEraArt.gameObject.SetActive(false);
        if (s.usePortrait != null) s.usePortrait.gameObject.SetActive(false);
    }

    // A copy of a deck that cannot be saved shows its art, but cannot change it.
    private bool ArtLocked => previewArtKey != null && previewArtWrite == null;

    // Copies write their own choice while showing their own art. Other previews change the card's default.
    private bool CopyArtTarget(Card artCard) => previewArtWrite != null && artCard == previewCard;

    private void UpdateArtButtons(string switchZone, Card artCard, string copyArt, bool showActor)
    {
        // Art is chosen outside duels only. A duel keeps only the related-cards button.
        if (liveBoard) DrawDuelRelatedButton();
        if (liveBoard || previewCard == null || artCard == null || FixedArtPreview)
        {
            HideArtButtons();
            return;
        }
        var s = BuilderCanvas.sidebarSection;
        var resolved = artwork.Resolve(artCard, copyArt);
        string scope = DuelText(ArtLocked ? "art_locked" : !CopyArtTarget(artCard) ? "art_scope_default" : "art_scope_copy");

        int ocg = artwork.OcgCount(artCard);
        int era = artwork.EraCount(artCard);
        bool hasPortrait = HasCardPortrait(previewCard, previewActor);
        int[] charVariants = artwork.CharacterVariantIds(artCard);
        List<string> charVariantNames = null;
        if (charVariants.Length > 0)
        {
            charVariantNames = new List<string>(charVariants.Length);
            for (int i = 0; i < charVariants.Length; i++)
            {
                string fullName = EraDuelActors.CharacterFullName(charVariants[i]);
                if (!string.IsNullOrEmpty(fullName) && !charVariantNames.Contains(fullName))
                    charVariantNames.Add(fullName);
            }
        }
        bool hasCharVariants = charVariantNames != null && charVariantNames.Count > 0;
        // A card with a single art choice has nothing to pick, so the art buttons stay hidden
        // unless it has character-specific ERA art variants to advertise in the ERA button tooltip.
        if ((ArtLocked && !hasCharVariants) || (!hasCharVariants && ocg + era + (hasPortrait ? 1 : 0) <= 1))
        {
            HideArtButtons();
            return;
        }

        bool showingOcg = !showActor && resolved.source == ArtSource.Ocg;
        // A print with a video offers both its animated and still illustrations.
        string motionTag = showingOcg && artwork.HasOcgVideo(artCard, copyArt)
            ? DuelText(resolved.animated ? "ocg_art_animated" : "ocg_art_static") : "";
        ArtButton(s.builderSwitch, s.useOcgArt,
            (showingOcg && ocg > 1 ? string.Format(DuelText("next_ocg_art"), resolved.index + 1, ocg)
                : DuelText(showingOcg ? "ocg_art" : "use_ocg_art")) + motionTag,
            !ArtLocked && ocg > 0, !ArtLocked && showingOcg, DuelText("ocg_art_hint") + "\n" + scope,
            () => resolved.source == ArtSource.Ocg && !showingOcg
                ? artwork.IllustrationChoice(artCard, copyArt) : artwork.NextOcg(artCard, copyArt));

        bool showingEra = !showActor && resolved.source == ArtSource.Era;
        string eraHint = DuelText("era_art_hint") + "\n" + scope;
        if (hasCharVariants)
            eraHint += "\n" + string.Format(DuelText("era_char_variants_hint"), string.Join(" / ", charVariantNames));
        ArtButton(s.builderSwitch, s.useEraArt,
            showingEra && era > 1 ? string.Format(DuelText("next_era_art"), resolved.index + 1, era)
                : DuelText(showingEra ? "era_art" : "use_era_art"),
            era > 0 || hasCharVariants, showingEra, eraHint,
            () => era <= 0 ? null
                : resolved.source == ArtSource.Era && !showingEra
                    ? artwork.IllustrationChoice(artCard, copyArt) : artwork.NextEra(artCard, copyArt));

        ArtButton(s.builderSwitch, s.usePortrait, DuelText("use_portrait"), !ArtLocked && hasPortrait, !ArtLocked && showActor,
            DuelText("portrait_hint") + "\n" + scope, () => DuelArtwork.PortraitChoice);
    }

    // The art in use is toggled on. Clicking it cycles its prints and never turns it off.
    // An option the card does not have is hidden.
    private void ArtButton(Transform group, scr_SelectableText button, string label, bool valid, bool active,
        string hint, System.Func<string> choice)
    {
        if (button == null) return;
        if (!valid && !active)
        {
            button.gameObject.SetActive(false);
            return;
        }
        BindButton(group, button, label, () => ApplyArtChoice(choice()), hint, toggled: active);
    }

    private void ApplyArtChoice(string choice)
    {
        if (previewCard == null || choice == null || ArtLocked) return;
        var artCard = EffectiveArtCard(previewCard, previewSlot);
        if (artCard == null) return;
        if (CopyArtTarget(artCard)) previewArtWrite(choice);
        else artwork.SetDefaultChoice(artCard, choice);
        RefreshArtTiles(artCard.id);
        DrawPreviewImage();
    }

    // Redraw every visible tile that shows this card's art, keeping each copy's own choice.
    private void RefreshArtTiles(int artId)
    {
        foreach (var entry in boardTiles.Values)
        {
            if (entry.root == null || !entry.root.activeSelf || entry.hidden || entry.card == null ||
                entry.view == null || entry.fixedArt) continue;
            int slot = entry.input != null ? entry.input.boardSlot : -1;
            var artCard = EffectiveArtCard(entry.card, slot);
            if (artCard == null || artCard.id != artId) continue;
            string art = TileArt(entry.card, artCard, slot, entry.readArt?.Invoke());
            bool portrait = ShouldShowPortrait(entry.card, entry.actor, artCard, art);
            entry.art = art;
            entry.portrait = portrait;
            HideCardPortrait(entry.view);
            if (portrait)
            {
                entry.artPending = false;
                entry.view.SetArt(null, true);
                entry.view.SetMotion(null);
                TilePortrait(entry, entry.view, entry.card, entry.actor);
                continue;
            }
            // The previous art stays until the new choice has loaded.
            entry.artPending = !artwork.TryGetCached(artCard, art, out var sprite, thumb: true);
            if (!entry.artPending)
            {
                ShowArt(entry, artCard, art, sprite);
                continue;
            }
            var card = entry.card;
            var tile = entry;
            artwork.RequestAsync(artCard, art, (_, loaded) =>
            {
                if (tile.root == null || !tile.root.activeSelf || tile.card != card || tile.art != art ||
                    tile.portrait || tile.view == null) return;
                tile.artPending = false;
                ShowArt(tile, artCard, art, loaded);
            }, thumb: true);
        }

        void ShowArt(BoardTile tile, Card artCard, string art, Sprite sprite)
        {
            tile.view.SetArt(artwork.Face(artCard, sprite), false);
            tile.view.SetMotion(artwork.Video(artCard, art));
        }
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

    private GameObject Tile(Transform parent, Card card, string caption, System.Action click = null,
        System.Action right = null, System.Action hover = null, string drag = null,
        System.Action<string> drop = null, Character_Trainable liveActor = null, string liveName = null,
        bool concealed = false, BoardTile preplaced = null, int deckCopies = 0, bool copiesMaxed = false,
        int boardSlot = -1, System.Func<string> readArt = null, bool fixedArt = false, bool isSample = false,
        bool showSetFace = false, (bool missing, string tier) inventory = default)
    {
        long mark = BuilderClock();
#if DECK_PERF
        tileCalls++;
#endif
        var entry = preplaced ?? TakeDirectTile(parent, liveBoard);
        var tile = entry.root;
        var input = entry.input;
        // A redraw can replace the card in an active pooled tile without a pointer exit.
        if ((input.hovering || highlightedPointer == input) && input.board != null &&
            (card == null || entry.card != card || input.boardSlot != boardSlot || entry.hidden != concealed))
            input.OnPointerExit(null);
        string zone = isSample ? "Sample" : null;
        input.click = click;
        input.board = liveBoard && preplaced == null ? this : null;
        input.boardSlot = boardSlot;
        input.right = right;
        input.drop = drop;
        SetTileDrag(tile, drag);
        TileMark(ref mark, TileStep.Take);
        bool visible = card != null && !concealed;
        var actor = !visible ? null : liveBoard ? liveActor : CardActor(card);
        TileMark(ref mark, TileStep.Actor);
        Sprite sprite = null;
        bool asyncArt = false;
        Card artCard = null;
        string art = null;
        if (visible)
        {
            artCard = EffectiveArtCard(card, boardSlot);
            art = fixedArt ? artwork.FixedChoice(artCard) : TileArt(card, artCard, boardSlot, readArt?.Invoke());
            asyncArt = !artwork.TryGetCached(artCard, art, out sprite, thumb: true);
            if (!asyncArt) sprite = artwork.Face(artCard, sprite);
        }
        TileMark(ref mark, TileStep.Art);
        bool portrait = visible && ShouldShowPortrait(card, actor, artCard, art, fixedArt);
        TileMark(ref mark, TileStep.Portrait);
        var liveInfo = visible ? LiveFace(boardSlot) : null;
        // Snapshot values because the core reuses the live card object between board draws.
        var faceKey = (liveInfo?.Type ?? 0u, liveInfo?.Attribute ?? 0u, liveInfo?.LinkMarker ?? 0u);
        // The player view is updated in place, including its attribute and Tuner badge.
        bool same = entry != null && (!liveBoard || !portrait || entry.face == Face(card, actor, boardSlot)) &&
            card?.id != DeckCatalog.PlayerCardId && entry.card == card && entry.actor == actor && entry.caption == caption &&
            entry.hidden == concealed && (entry.view != null && entry.view.ShowingSetFace) == showSetFace &&
            entry.portrait == portrait && entry.art == art && entry.liveFace == faceKey &&
            !entry.artPending && !asyncArt;
        if (entry != null)
        {
            entry.readArt = readArt;
            entry.fixedArt = fixedArt;
        }
        if (same && (input.hover != null || (!visible && zone != "Sample")))
        {
            // A deck edit or banlist change can leave the card and artwork unchanged.
            entry.view?.SetDeckCopies(deckCopies, copiesMaxed);
            if (!liveBoard) entry.view?.SetInventory(inventory.missing, inventory.tier);
#if DECK_PERF
            tileReused++;
#endif
            TileMark(ref mark, TileStep.Same);
            return tile;
        }
        if (!liveBoard && input.hovering) input.exit?.Invoke();
        input.hover = input.exit = input.inspect = null;
        var area = preplaced == null ? tile.transform.Find("Art") : null;
        if (area != null) area.GetComponent<Image>().enabled = false;
        var view = entry?.view;
        if (card != null || concealed)
        {
            if (view == null)
            {
                view = DuelCardView.CreateFrom(duelCardViewPrefab, area);
                view.Fit();
            }
            else HideCardPortrait(view);
            TileMark(ref mark, TileStep.View);
            view.Rect.gameObject.SetActive(true);
            view.Artwork = artwork;
            view.BindTile(card, sprite, concealed || showSetFace ? artwork.Back() : null,
                fallbackBack, concealed, portrait, showSetFace);
            TileMark(ref mark, TileStep.Bind);
            view.SetMotion(visible && !portrait && !asyncArt ? artwork.Video(artCard, art) : null);
            TileMark(ref mark, TileStep.Motion);
            view.SetDeckCopies(deckCopies, copiesMaxed);
            if (!liveBoard) view.SetInventory(inventory.missing, inventory.tier);
            if (visible)
            {
                view.BindFace(liveInfo);
                string name = liveName ?? DuelNames.Card(card);
                view.SetName(name);
                if (!liveBoard && caption != null && caption.Length > name.Length &&
                    caption.StartsWith(name, System.StringComparison.Ordinal))
                    view.SetCounters(caption.Substring(name.Length).TrimStart());
                else view.SetCounters(null);
                TileMark(ref mark, TileStep.Labels);
                if (portrait)
                {
                    TilePortrait(entry, view, card, actor);
                    TileMark(ref mark, TileStep.TilePortrait);
                }

            }
        }
        else if (view != null) view.Rect.gameObject.SetActive(false);
        if (entry != null)
        {
            entry.view = view;
            entry.card = card;
            entry.liveFace = faceKey;
            entry.actor = actor;
            entry.face = liveBoard && portrait ? Face(card, actor, boardSlot) : null;
            entry.caption = caption;
            entry.hidden = concealed;
            entry.portrait = portrait;
            entry.art = art;
            entry.artPending = asyncArt;
        }
        if (asyncArt && entry != null && view != null)
        {
            var requested = artCard;
            artwork.RequestAsync(requested, art, (loadedId, loadedSprite) =>
            {
                if (entry.root == null || !entry.root.activeSelf || entry.card != card ||
                    entry.art != art || entry.hidden || entry.view == null) return;
                entry.artPending = false;
                loadedSprite = artwork.Face(requested, loadedSprite);
                bool showPortrait = ShouldShowPortrait(entry.card, entry.actor, requested, art, entry.fixedArt);
                if (entry.portrait != showPortrait)
                {
                    entry.portrait = showPortrait;
                    HideCardPortrait(entry.view);
                    entry.view.SetArt(loadedSprite, showPortrait);
                    if (showPortrait) TilePortrait(entry, entry.view, entry.card, entry.actor);
                }
                else
                {
                    entry.view.SetArt(loadedSprite, showPortrait);
                    // SetArt replaced the still portrait, so show it again.
                    if (showPortrait) TilePortrait(entry, entry.view, entry.card, entry.actor);
                }
                entry.view.SetMotion(showPortrait ? null : artwork.Video(requested, art));
            }, thumb: true);
            TileMark(ref mark, TileStep.Async);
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
            if (input.board != null)
                input.inspect = () => Preview(card, actor, liveName, input.boardSlot);
            input.hover = () =>
            {
                hover?.Invoke();
                if (!view.showCardTooltip) return;
                var anchor = view.NameText;
                handler.NotifyExit();
                if (input.board != null)
                {
                    if (boardWindow is BoardWindow.Command or BoardWindow.Roles) return;
                    var effect = BoardDescription(card, input.boardSlot);
                    if (!string.IsNullOrWhiteSpace(effect)) handler.NotifyHover(anchor, effect);
                }
                else handler.NotifyHover(anchor, string.Join("\n", CardData(card, actor, liveName)));
            };
            input.exit = () => handler.NotifyExit();
        }
        // The full tile, including a label-only placeholder, comes forward in its original slot.
        if (tile.transform.parent.TryGetComponent<OpeningHandLayout>(out var deckLayout))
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
        TileMark(ref mark, TileStep.Hover);
        return tile;
    }

    private void DropZone(Transform content, System.Action<string> drop)
    {
        var go = content.parent.gameObject;
        var ptr = go.GetComponent<CardPointer>() ?? go.AddComponent<CardPointer>();
        ptr.drop = drop;
    }

    private sealed class CardPageRunner : MonoBehaviour
    {
        internal System.Action onUpdate;
        private void Update() => onUpdate?.Invoke();
    }

    private sealed class DetailsScrollRelay : MonoBehaviour, IScrollHandler, IPointerEnterHandler,
        IPointerMoveHandler, IPointerExitHandler
    {
        internal initScript_DuelCardInfo info;
        private bool overPanel;

        public void OnPointerEnter(PointerEventData e) => OnPointerMove(e);
        public void OnPointerMove(PointerEventData e) => SetOverPanel(info.cardInfoRoot.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(info.cardInfoRoot, e.position, e.enterEventCamera));
        public void OnPointerExit(PointerEventData e) => SetOverPanel(false);
        private void OnDisable() => SetOverPanel(false);

        private void SetOverPanel(bool inside)
        {
            if (overPanel == inside) return;
            overPanel = inside;
            if (info == null) return;
            if (inside) info.OnPointerEnter(null);
            else info.OnPointerExit(null);
        }

        public void OnScroll(PointerEventData e)
        {
            var pane = info.detailsPane;
            if (pane.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(pane, e.position, e.enterEventCamera))
                ExecuteEvents.Execute(pane.gameObject, e, ExecuteEvents.scrollHandler);
        }
    }

    private sealed class CardPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerClickHandler, IDropHandler, ICanvasRaycastFilter
    {
        internal scr_Menu_DuelCanvas board;
        internal int boardSlot;
        public System.Action click, right, hover, exit, inspect;
        internal RectTransform coveredBy;
        public bool IsRaycastLocationValid(Vector2 point, Camera camera) =>
            coveredBy == null || !coveredBy.gameObject.activeInHierarchy ||
            !RectTransformUtility.RectangleContainsScreenPoint(coveredBy, point, camera);
        public bool hovering { get; private set; }
        private Camera hoverCamera;
        private bool playbackPress;

        private void ExpandIfHighlighted()
        {
            if (board == null || boardSlot < 0 || board.previewSlot != boardSlot || !isActiveAndEnabled) return;
            board.highlightedPointer = this;
            board.BoardCanvas.cardInfo.SetCardHovered(true);
        }

        private void ReleaseHighlightHover()
        {
            if (board == null || board.highlightedPointer != this) return;
            board.highlightedPointer = null;
            board.BoardCanvas.cardInfo.SetCardHovered(false);
        }

        // A command menu can take the raycast without the mouse moving off the clicked tile.
        internal void CheckOverlayHover(Vector2 position)
        {
            if (!isActiveAndEnabled || board.boardWindow != BoardWindow.Command || board.previewSlot != boardSlot)
            {
                ReleaseHighlightHover();
                return;
            }
            board.BoardCanvas.cardInfo.SetCardHovered(
                RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, position, hoverCamera));
        }

        public void OnPointerExit(PointerEventData e)
        {
            hovering = false;
            exit?.Invoke();
            if (e != null && board != null && board.highlightedPointer == this) CheckOverlayHover(e.position);
            else ReleaseHighlightHover();
        }
        private void OnDisable()
        {
            if (hovering || (board != null && board.highlightedPointer == this)) OnPointerExit(null);
        }
        public System.Action<string> drop;
        public void OnPointerEnter(PointerEventData e)
        {
            hovering = true;
            hoverCamera = e?.enterEventCamera;
            if (board != null && board.playbackHost != null && board.MaskedPlaybackTile(transform)) return;
            ExpandIfHighlighted();
            if (board == null || board.playbackHost == null) hover?.Invoke();
        }

        // Capture the displayed face before the tile moves or is reassigned. Never let
        // release after an animation submit a command on the newly bound card.
        public void OnPointerDown(PointerEventData e)
        {
            playbackPress = board != null && board.playbackHost != null;
            if (!playbackPress || e.button != PointerEventData.InputButton.Left || e.dragging ||
                inspect == null || board.MaskedPlaybackTile(transform)) return;
            inspect();
            ExpandIfHighlighted();
        }
        public void OnPointerClick(PointerEventData e)
        {
            if (playbackPress) { playbackPress = false; return; }
            if (board != null && board.playbackHost != null) return;
            if (e.dragging) return;
            bool leftClick = e.button == PointerEventData.InputButton.Left;
            bool rightClick = e.button == PointerEventData.InputButton.Right;
            if (rightClick)
            {
                if (board != null) board.menuPoint = e.position;
                if (right != null) right();
                else (board ?? GetComponentInParent<scr_Menu_DuelCanvas>())?.HandleRightClick(e);
                return;
            }
            if (click == null && inspect == null) return;
            // Only non-board tiles end their hover as part of a click.
            if (board == null) OnPointerExit(e);
            if (leftClick)
            {
                if (board != null)
                {
                    board.menuPoint = e.position;
                    inspect?.Invoke();
                }
                click?.Invoke();
                ExpandIfHighlighted();
            }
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
            ClearDrag();
            dragKey = key;
            var canvas = GetComponentInParent<Canvas>();
            if (canvas != null) canvas = canvas.rootCanvas;
            ghost = (RectTransform)Instantiate(transform, canvas != null ? canvas.transform : transform.root, true);
            var group = ghost.GetComponent<CanvasGroup>();
            if (group == null) group = ghost.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            OnDrag(e);
        }
        public void OnDrag(PointerEventData e) { if (ghost != null) ghost.position = e.position; }
        public void OnEndDrag(PointerEventData e) => ClearDrag();
        private void OnDisable() => ClearDrag();
        private void ClearDrag()
        {
            dragKey = null;
            if (ghost != null)
            {
                if (Application.isPlaying) Destroy(ghost.gameObject);
                else DestroyImmediate(ghost.gameObject);
            }
            ghost = null;
        }
    }
}
