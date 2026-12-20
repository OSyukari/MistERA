using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using Callback = System.Action;
using Card = CardsDB.CardInfo;

public abstract partial class scr_Menu_DuelCanvas
{
    private enum BuilderPage { Library, Deck, Hand }
    private static readonly BuilderPage[] BuilderPages = (BuilderPage[])Enum.GetValues(typeof(BuilderPage));
    private enum CardFilter { Type, Race, SpellTrap, Attribute, Ability, Level, Rank, Link, Arrow, Attack, Defense, Gender, Series }

    private BuilderPage builderPage;
    private DuelDecks.Entry selectedDeck, librarySelection;
    private string librarySelectionKey;
    private scr_SelectableText selectedDeckRow;
    private DuelDecks.Draft draft;
    private List<DuelDecks.Entry> library;
    private List<Card> cachedCatalog;
    private bool catalogDirty = true;
    private readonly List<Card> sampleHand = new List<Card>(5);
    private readonly System.Random handRandom = new System.Random();
    private Card selectedCard, relatedTo;
    private DeckArea selectedArea;
    private string builderInput = "", builderSearch = "", builderNotice;
    private bool deckListBound;
    private readonly List<scr_SelectableText> libraryButtons = new List<scr_SelectableText>();
    private readonly List<GameObject> libraryRows = new List<GameObject>();
    private readonly Dictionary<DuelDecks.Entry, List<(Card card, bool side, string art)>> libraryCards =
        new Dictionary<DuelDecks.Entry, List<(Card card, bool side, string art)>>();
    private scr_menu_inputField deckNameInput, deckCommentInput;
    private TMP_Dropdown rulesetDropdown, banlistDropdown;
    private readonly List<string> builderBanlists = new List<string>();
    private bool showingDeckInfo;
    private bool CopyNameOpen => liveBuilder && BuilderCanvas.infoSection.namePaneRoot.gameObject.activeSelf;
    private bool ReadOnlyDeck => selectedDeck != null && !selectedDeck.editable;
    // The nested prefab_deckSelect of the builder or setup canvas. The board has none.
    private initScript_DeckBuilderLibrary DeckSelect =>
        liveBuilder ? BuilderCanvas.librarySection : liveBoard ? null : SetupCanvas.deckSelect;

    private static string BuilderText(string key, params object[] args)
    {
        var text = LocalizeDictionary.QueryThenParse("deck_builder_" + key);
        if (key == "draft" || key == "status_draft" || key == "era_mark") UtilityEX.StringReplace(ref text);
        return args.Length == 0 ? text : string.Format(text, args);
    }

    // List rows mark decks containing E.R.A cards after the name.
    private static string DeckRowName(DuelDecks.Entry deck) =>
        deck.hasEraCards ? deck.name + " " + BuilderText("era_mark") : deck.name;

    private static string ExitCaption() => BuilderText("close_button");

    private static string BuilderValue(string value)
    {
        var key = "deck_value_" + value;
        return LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : value;
    }

    private void ShowBuilder(BuilderPage page, string notice = null)
    {
        long start = BuilderClock();
        if (builderPage == BuilderPage.Hand && page != BuilderPage.Hand)
        {
            CancelProbability();
            CloseGoalEditor();
            ClearCalculator();
            HideHandPicker();
            handPickerFilter = "";
            showingCombo = false;
        }
        if (page != BuilderPage.Deck)
        {
            cardFiltersOpen = false;
            if (builderTextSearching)
            {
                CancelBuilderTextSearch();
                catalogDirty = true;
            }
        }
        builderPage = page;
        builderNotice = notice;
        if (page == BuilderPage.Library)
        {
            goalOverrides.Clear();
            selectedDeck = null;
            draft = null;
            deckEdits.Clear();
            showingDeckInfo = false;
            sampleHand.Clear();
            ResetBuilderSearch();
        }
        Refresh();
        BuilderLog("ShowBuilder", start, page.ToString());
    }

    private void ResetBuilderSearch()
    {
        builderSearch = "";
        ResetBuilderSearchInput();
        ResetCardFilters();
        catalogDirty = true;
    }

    private bool GoBackInBuilder()
    {
        if (CopyNameOpen)
        {
            CloseCopyName();
            return true;
        }
        switch (builderPage)
        {
            case BuilderPage.Library:
                library = null;
                return false;
            case BuilderPage.Deck:
                if (CloseCardFilters()) return true;
                ShowBuilder(BuilderPage.Library);
                break;
            default: ShowBuilder(BuilderPage.Deck); break;
        }
        return true;
    }

    private void EditDeck(DuelDecks.Entry entry)
    {
        long start = BuilderClock();
        selectedCategory = null;
        selectedDeck = entry;
        deckEdits.Clear();
        draft = entry == null ? new DuelDecks.Draft() : DuelCatalog.Current.Preview(entry.json);
        BuilderLog("EditDeck parse", start, entry?.name);
        showingDeckInfo = true;
        selectedCard = null;
        selectedArea = DeckArea.Catalog;
        BuilderCanvas.infoSection.infoMenuContent.anchoredPosition = Vector2.zero;
        ShowBuilder(BuilderPage.Deck);
        BuilderLog("EditDeck total", start, entry?.name);
    }

    private string CurrentDeckTitle() =>
        !string.IsNullOrWhiteSpace(draft?.Name) ? draft.Name : (selectedDeck?.name ?? BuilderText("new"));

    private static string BanlistLabel(string banlist)
    {
        string normalized = DuelDecks.NormalizeBanlist(banlist);
        if (string.Equals(normalized, DuelDecks.DefaultBanlist, StringComparison.OrdinalIgnoreCase))
            return BuilderText("banlist_none");
        return normalized;
    }

    // Prefab mode can show any panel for layout work. Only the initial open
    // resets dialogs. Refreshing the same page must preserve an open dialog.
    private void SelectBuilderPage()
    {
        var b = BuilderCanvas;
        var lib = b.librarySection;
        var ed = b.editorSection;
        var filt = b.filtersSection;
        var side = b.sidebarSection;
        var inf = b.infoSection;
        var hand = b.testHandSection;
        bool libraryOpen = builderPage == BuilderPage.Library;
        bool editing = builderPage == BuilderPage.Deck;
        bool handOpen = builderPage == BuilderPage.Hand;
        b.libraryHeaderRow.gameObject.SetActive(libraryOpen);
        ed.deckHeaderRow.gameObject.SetActive(editing && !cardFiltersOpen);
        hand.handHeaderRow.gameObject.SetActive(handOpen);
        b.builderExitRow.gameObject.SetActive(!editing || !cardFiltersOpen);
        filt.overlayRoot.gameObject.SetActive(editing && cardFiltersOpen);
        bool info = editing && showingDeckInfo;
        inf.infoPaneRoot.gameObject.SetActive(info);
        // The library page draws its own signatures and details in prefab_deckSelect's sidebar.
        side.signaturesRoot.gameObject.SetActive(info);
        lib.libraryPageRoot.gameObject.SetActive(libraryOpen);
        ed.editorPageRoot.gameObject.SetActive(editing);
        hand.testHandPageRoot.gameObject.SetActive(handOpen);
        bool showDetails = !libraryOpen && !info;
        side.builderDisplay.gameObject.SetActive(showDetails);
        side.builderSwitch.gameObject.SetActive(editing && !info);
        side.builderDetailsPane.gameObject.SetActive(showDetails);
        if (!editing && CopyNameOpen) CloseCopyName();
    }

    private void InvalidateDeckList()
    {
        ClearLibraryRows();
        librarySelectionKey = selectedDeck?.key ?? librarySelection?.key ?? librarySelectionKey;
        librarySelection = null;
        library = null;
        libraryCards.Clear();
    }

    private void ClearLibraryRows()
    {
        // The board canvas shares the page teardown but has no deck library.
        var lib = DeckSelect;
        if (lib != null)
        {
            ClearRows(lib.customDeckListContent);
            ClearRows(lib.presetDeckListContent);
        }
        foreach (var row in libraryRows)
            if (row != null) row.SetActive(false);
        ClearDynamicList(libraryButtons, libraryRows);
        selectedDeckRow = null;
        deckListBound = false;
    }

    private void ReloadLibrary()
    {
        InvalidateDeckList();
        ShowBuilder(BuilderPage.Library);
    }

    private void RefreshLibrarySelection()
    {
        if (deckListBound) ClearLibraryRows();
        librarySelection = library.Find(deck => deck.key == librarySelectionKey && MatchesLibraryDeck(deck))
            ?? library.Find(MatchesLibraryDeck);
        if (librarySelection != null) librarySelectionKey = librarySelection.key;
        var lib = DeckSelect;
        lib.customDeckListContent.anchoredPosition = Vector2.zero;
        lib.presetDeckListContent.anchoredPosition = Vector2.zero;
        long step = BuilderClock();
        DrawLibraryRows();
        BuilderLog("Library DrawLibraryRows", step, null, libraryRows.Count);
        deckListBound = true;
        step = BuilderClock();
        DrawLibraryDeckInfo(librarySelection);
        BuilderLog("Library DrawLibraryDeckInfo", step, librarySelection?.name);
    }

    private void SetBuilderTitle()
    {
        var b = BuilderCanvas;
        if (builderPage == BuilderPage.Deck)
        {
            string label = BuilderText("title", CurrentDeckTitle(), draft.Main, draft.Extra, draft.Side);
            string rules = BuilderText(draft.Ruleset == DuelDecks.Ruleset.NoRules ? "rules_none" : "rules");
            BindButton(b.editorSection.deckHeaderRow, b.editorSection.deckInfoButton, label, ToggleDeckInfo,
                BuilderText("show_info_hint") + "\n" + rules, toggled: showingDeckInfo);
            return;
        }
        var title = builderPage == BuilderPage.Library
            ? b.libraryHeaderTitle
            : b.testHandSection.handHeaderTitle;
        title.gameObject.SetActive(true);
        string text = BuilderText("page_" + builderPage);
        if (builderPage != BuilderPage.Library) text = BuilderText("filter", text, CurrentDeckTitle());
        title.SetText(text);
    }

    private void RebuildBuilder()
    {
        var catalog = DuelCatalog.Current;
        if (catalog == null) return;
        var b = BuilderCanvas;
        long start = BuilderClock();
        SelectBuilderPage();
        SetBuilderTitle();
        string exitHint = builderPage == BuilderPage.Library ? "exit_hint" :
            builderPage == BuilderPage.Deck && !ReadOnlyDeck ? "cancel_exit_hint" : "back_hint";
        BindButton(b.builderExitRow, b.exitBuilder, ExitCaption(), GoBack, BuilderText(exitHint));
        if (builderPage == BuilderPage.Library)
        {
            previewCard = null;
            previewActor = null;
            previewName = null;
            long step = BuilderClock();
            if (library == null)
            {
                library = DuelDecks.List();
                BuilderLog("Library DuelDecks.List", step, null, library.Count);
            }
            if (!string.IsNullOrEmpty(builderNotice))
                BindLabel(b.libraryHeaderRow, b.libraryNoticeLabel, builderNotice);
            else
                b.libraryNoticeLabel.gameObject.SetActive(false);
            step = BuilderClock();
            DrawLibraryFilters();
            BuilderLog("Library DrawLibraryFilters", step);
            step = BuilderClock();
            bool bound = deckListBound;
            if (bound) DrawLibraryIcons(librarySelection);
            else RefreshLibrarySelection();
            BuilderLog(bound ? "Library DrawLibraryIcons" : "Library RefreshLibrarySelection", step);
        }
        else
        {
            if (selectedCard == null)
            {
                var side = b.sidebarSection;
                side.builderDetailsContent.gameObject.SetActive(false);
                side.signatureTitleLabel.gameObject.SetActive(false);
                for (int i = 0; i < side.signatureCards.Count; i++) side.signatureCards[i].gameObject.SetActive(false);
                if (sidebarView != null) sidebarView.gameObject.SetActive(false);
                HideArtButtons();
            }
            if (selectedCard != null)
            {
                if (previewCard == selectedCard)
                {
                    if (previewActions.editing != (builderPage == BuilderPage.Deck) ||
                        previewActions.readOnly != ReadOnlyDeck ||
                        previewActions.sideTarget != (selectedArea == DeckArea.Side)) DrawBuilderDetails();
                    else if (previewActions != BuilderActions(selectedCard)) DrawSignatureAction(selectedCard);
                    if (!artwork.TryGetCached(selectedCard, PreviewArt, out _)) DrawPreviewImage();
                }
                else if (selectedArt.card == selectedCard)
                    Preview(selectedCard, CardActor(selectedCard), null, -1, selectedArt.key, selectedArt.read, selectedArt.write);
                else Preview(selectedCard);
            }
            if (builderPage == BuilderPage.Deck) DrawBuilderDeck();
            else if (builderPage == BuilderPage.Hand)
            {
                var hand = b.testHandSection;
                BindButton(hand.testHandPageRoot, hand.drawAgain, null, SampleOpeningHand, BuilderText("draw_again_hint"));
                BindLabel(hand.testHandPageRoot, hand.handCaptionLabel, null, BuilderText("test_hand_hint"));
                DropZone(hand.sampleCards, DropIntoHand);
                for (int i = 0; i < sampleHand.Count; ++i) DrawSampleCard(i);
                DrawProbability();
            }
        }
        if (builderPage == BuilderPage.Deck) DrawBuilderCatalog();
        BuilderLog("RebuildBuilder", start, builderPage.ToString());
    }

    private void BindLibraryButton(scr_SelectableText button, string label, Callback action, string hint)
    {
        button.gameObject.SetActive(true);
        RegisterDynamicButton(button, new DuelButton(this, action, hint), libraryButtons);
        button.Hover.UseButtonBounds = true;
        button.Validate();
        button.SetText(label);
    }

    private void DrawLibraryRows()
    {
        var lib = DeckSelect;
        lib.customHeadingLabel.gameObject.SetActive(true);
        lib.presetHeadingLabel.gameObject.SetActive(true);
        if (liveBuilder) BindButton(null, lib.newDeckButton, BuilderText("new"), () => EditDeck(null), BuilderText("new_hint"));
        else lib.newDeckButton.gameObject.SetActive(false);
        bool anyCustom = false;
        AddEntries(true, lib.customDeckListContent);
        AddEntries(false, lib.presetDeckListContent);
        // Shown whenever the filters leave no custom deck, even if presets still match.
        lib.libraryEmptyLabel.gameObject.SetActive(!anyCustom);

        void AddEntries(bool custom, RectTransform parent)
        {
            foreach (var deck in library)
            {
                if (deck.custom != custom || !MatchesLibraryDeck(deck)) continue;
                if (custom) anyCustom = true;
                var root = Instantiate(DeckSelect.deckEntryPrefab, parent, false);
                libraryRows.Add(root);
                root.SetActive(true);
                var entry = root.transform;
                var select = entry.Find("Select").GetComponent<scr_SelectableText>();
                select.isButtonToggle = true;
                if (!liveBuilder)
                {
                    BindPickerDeckRow(select, entry.Find("Delete"), deck);
                    continue;
                }
                BindLibraryButton(select, BuilderText(deck.legal ? "ready" : "draft", DeckRowName(deck), deck.main, deck.extra, deck.side),
                    () => SelectLibraryDeck(deck, select),
                    DeckTooltip(deck, BuilderText(deck.editable ? "edit_hint" : "select_preset_hint")));
                select.Toggle(true, deck == librarySelection);
                if (deck == librarySelection) selectedDeckRow = select;
                BindLibraryButton(entry.Find("Delete").GetComponent<scr_SelectableText>(), BuilderText("delete_short"),
                    custom ? () => PersistDeck(() => {
                        DuelDecks.Delete(deck);
                        InvalidateDeckList();
                        ShowBuilder(BuilderPage.Library, BuilderText("deleted"));
                    }) : null,
                    custom ? BuilderText("delete_hint", deck.name) :
                        deck.editable ? BuilderText("preset_delete_hint") : BuilderText("preset_hint"));
            }
        }
    }

    // A deck picker also makes the clicked deck its seat's deck at once. Closing the picker keeps it.
    private void SelectLibraryDeck(DuelDecks.Entry deck, scr_SelectableText row)
    {
        if (liveBuilder ? builderPage != BuilderPage.Library || librarySelection == deck
            : deckChoice[duelSeat] == deck.key) return;
        if (selectedDeckRow != null)
        {
            selectedDeckRow.Toggle(true, false);
            selectedDeckRow.Validate();
        }
        selectedDeckRow = row;
        row.Toggle(true, true);
        row.Validate();
        if (!liveBuilder) Session.SelectDeck(duelSeat, deck.key, practice);
        // A picker can open previewing a deck that is not yet the seat's deck.
        if (librarySelection == deck) return;
        librarySelection = deck;
        librarySelectionKey = deck.key;
        long start = BuilderClock();
        DrawLibraryDeckInfo(deck);
        BuilderLog("SelectLibraryDeck", start, deck?.name);
    }

    private List<(Card card, bool side, string art)> DeckPreviewCards(DuelDecks.Entry deck)
    {
        if (!libraryCards.TryGetValue(deck, out var cards))
        {
            var contents = DuelCatalog.Current.Preview(deck.json);
            cards = new List<(Card, bool, string)>(deck.main + deck.extra + deck.side);
            foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c =>
                contents.Count(c.id) > 0 || contents.SideCount(c.id) > 0)))
            {
                for (int i = 0; i < contents.Count(card.id); i++) cards.Add((card, false, contents.Art(card.id, i, false)));
                for (int i = 0; i < contents.SideCount(card.id); i++) cards.Add((card, true, contents.Art(card.id, i, true)));
            }
            libraryCards.Add(deck, cards);
        }
        return cards;
    }

    private void DrawLibraryIcons(DuelDecks.Entry deck)
    {
        var lib = DeckSelect;
        ResetTileSteps();
        if (deck != null)
        {
            foreach (var (card, sideCard, art) in DeckPreviewCards(deck))
            {
                var strip = sideCard ? lib.previewSideCards : card.recipe == null ? lib.previewMainCards : lib.previewExtraCards;
                if (liveBuilder) DrawBuilderTile(strip, card, false, previewArt: art);
                else Tile(strip, card, null, readArt: () => art);
            }
        }
        TrimStrip(lib.previewMainCards);
        TrimStrip(lib.previewExtraCards);
        TrimStrip(lib.previewSideCards);
        DrawSignaturePreview(lib.deckSidebar, deck?.signatures);
        LogTileSteps("library");
    }

    private void DrawSignaturePreview(initScript_DeckBuilderSidebar sidebar, IReadOnlyList<int> signatures)
    {
        var catalog = DuelCatalog.Current.AllCards;
        for (int slot = 0; slot < 3; slot++)
        {
            int id = signatures != null && slot < signatures.Count ? signatures[slot] : 0;
            var root = (slot == 0 ? sidebar.signatureLeft : slot == 1 ? sidebar.signatureMiddle : sidebar.signatureRight).gameObject;
            var card = id == 0 ? null : catalog.FirstOrDefault(c => c.id == id);
            if (!boardTiles.TryGetValue(root, out var entry))
            {
                entry = new BoardTile {
                    root = root,
                    view = root.GetComponentInChildren<prefab_DuelCardView>(true).View,
                    input = root.AddComponent<CardPointer>()
                };
                boardTiles.Add(root, entry);
            }
            Tile((Transform)null, card, card == null ? null : DuelNames.Card(card), concealed: card == null, preplaced: entry);
        }
    }

    private void DrawLibraryDeckInfo(DuelDecks.Entry deck)
    {
        var lib = DeckSelect;
        // A picker keeps the setup decks' art behind it as its preview changes.
        if (liveBuilder)
        {
            artwork.CancelPending();
            artwork.BeginPage();
        }
        else artwork.BeginPickerPreview();
        DrawLibraryIcons(deck);
        artwork.Trim();
        lib.previewMainTitleLabel.gameObject.SetActive(deck != null);
        lib.previewExtraTitleLabel.gameObject.SetActive(deck != null);
        lib.previewSideTitleLabel.gameObject.SetActive(deck != null);
        if (liveBuilder)
            BindButton(null, lib.editDeckButton, BuilderText("edit"),
                deck == null ? null : (Callback)(() => EditDeck(deck)),
                deck == null ? BuilderText("library_empty") : BuilderText(deck.custom ? "edit_custom_hint" :
                    deck.editable ? "edit_preset_hint" : "edit_selected_hint", deck.name));
        else lib.editDeckButton.gameObject.SetActive(false);
        DrawDeckDetails(deck);
        if (deck == null) return;
        SetBuilderLabel(lib.previewMainTitleLabel, BuilderText("main", deck.main), null);
        SetBuilderLabel(lib.previewExtraTitleLabel, BuilderText("extra", deck.extra), null);
        SetBuilderLabel(lib.previewSideTitleLabel, BuilderText("side", deck.side), null);
    }

    // The selected deck in prefab_deckSelect's info pane, laid out like a read-only Deck Info.
    private void DrawDeckDetails(DuelDecks.Entry deck)
    {
        var inf = DeckSelect.deckInfo;
        var menu = inf.infoMenuContent;
        ClearRows(menu);
        inf.deckNameInput.gameObject.SetActive(false);
        inf.deckCommentInput.gameObject.SetActive(false);
        inf.rulesetDropdown.gameObject.SetActive(false);
        inf.banlistDropdown.gameObject.SetActive(false);
        inf.infoNameLabel.gameObject.SetActive(false);
        inf.infoDescriptionLabel.gameObject.SetActive(false);
        inf.infoRulesLabel.gameObject.SetActive(false);
        inf.infoBanlistLabel.gameObject.SetActive(false);
        inf.infoSignaturesLabel.gameObject.SetActive(false);
        inf.signatureNamesRow.gameObject.SetActive(false);
        inf.infoLine0Label.gameObject.SetActive(false);
        inf.infoLine1Label.gameObject.SetActive(false);
        inf.infoLine2Label.gameObject.SetActive(false);
        menu.anchoredPosition = Vector2.zero;
        if (deck == null) return;

        void Detail(scr_HoverableText label, string text, string tip = null)
        {
            BindLabel(menu, label, text, tip);
            label.transform.SetAsLastSibling();
        }
        // The name carries the full summary, with the status under the current duel rules in a picker.
        Detail(inf.infoNameLabel, BuilderText("info_name", deck.name),
            deck.loadError == null ? DeckTooltip(deck, status: liveBuilder ? null : DuelDeckStatus(deck)) : null);
        if (deck.loadError != null)
        {
            Detail(inf.infoDescriptionLabel, string.Format(DuelText("load_error"), deck.loadError));
            return;
        }
        Detail(inf.infoDescriptionLabel, string.IsNullOrWhiteSpace(deck.description)
            ? BuilderText("info_description_empty") : BuilderText("info_description", deck.description));
        Detail(inf.infoRulesLabel, BuilderText("info_ruleset", BuilderText("ruleset_" + deck.ruleset)));
        Detail(inf.infoBanlistLabel, BuilderText("info_banlist", BanlistLabel(deck.banlist)));

        var catalog = DuelCatalog.Current;
        int signatureCount = 0;
        if (deck.signatures != null)
            foreach (int id in deck.signatures)
                if (id != 0) signatureCount++;
        Detail(inf.infoSignaturesLabel, BuilderText("info_signatures", signatureCount, DuelDecks.MaxSignatures));
        var namesRow = inf.signatureNamesRow;
        namesRow.gameObject.SetActive(true);
        namesRow.SetAsLastSibling();
        for (int slot = 0; slot < DuelDecks.MaxSignatures; slot++)
        {
            int id = deck.signatures != null && slot < deck.signatures.Count ? deck.signatures[slot] : 0;
            var card = id == 0 ? null : catalog.AllCards.FirstOrDefault(c => c.id == id);
            SetBuilderLabel(inf.SignatureNameLabel(slot), card == null ? BuilderText("empty_slot") : DuelNames.Card(card), null);
            inf.ClearSignatureButton(slot).gameObject.SetActive(false);
        }

        int lineIndex = 0;
        foreach (string line in DeckBreakdownLines(deck.details))
        {
            var label = inf.InfoLine(lineIndex++);
            if (label != null) Detail(label, line);
        }
    }

    private static string DeckStatus(DuelDecks.DeckIssue issue) => issue == DuelDecks.DeckIssue.None
        ? BuilderText("status_ready") : BuilderText("status_draft") + " · " + BuilderText("issue_" + issue);

    private static string DeckTooltip(DuelDecks.Entry deck, string actionHint = null, string status = null)
    {
        var lines = new List<string>
        {
            deck.name,
            BuilderText("info_ruleset", BuilderText("ruleset_" + deck.ruleset)),
            BuilderText("info_banlist", BanlistLabel(deck.banlist))
        };
        lines.AddRange(DeckBreakdownLines(deck.details));
        lines.Add(BuilderText("side", deck.side));
        lines.Add(status ?? DeckStatus(deck.issue));
        lines.Add(BuilderText(deck.hasEraCards ? "contains_era_yes" : "contains_era_no"));
        if (!string.IsNullOrEmpty(actionHint)) lines.Add(actionHint);
        return string.Join("\n", lines);
    }

    private static IEnumerable<string> DeckBreakdownLines(DuelDecks.Breakdown b)
    {
        yield return BuilderText("main", b.Main) + " — " + BuilderText("stats", b.Monsters, b.Spells, b.Traps);
        var monsterParts = new List<string>(4);
        if (b.NormalMonsters > 0) monsterParts.Add(BuilderValue("Normal Monster") + " " + b.NormalMonsters);
        if (b.EffectMonsters > 0) monsterParts.Add(BuilderValue("Effect Monster") + " " + b.EffectMonsters);
        if (b.RitualMonsters > 0) monsterParts.Add(BuilderValue("Ritual Monster") + " " + b.RitualMonsters);
        if (b.PendulumMonsters > 0) monsterParts.Add(BuilderValue("Pendulum Effect Monster") + " " + b.PendulumMonsters);
        if (monsterParts.Count > 0) yield return "  " + string.Join(" · ", monsterParts);

        var extraParts = new List<string>(4);
        if (b.Fusion > 0) extraParts.Add(BuilderValue("Fusion Monster") + " " + b.Fusion);
        if (b.Synchro > 0) extraParts.Add(BuilderValue("Synchro Monster") + " " + b.Synchro);
        if (b.Xyz > 0) extraParts.Add(BuilderValue("XYZ Monster") + " " + b.Xyz);
        if (b.Link > 0) extraParts.Add(BuilderValue("Link Monster") + " " + b.Link);
        if (b.OtherExtra > 0) extraParts.Add(BuilderText("other_extra", b.OtherExtra));
        yield return extraParts.Count > 0
            ? BuilderText("extra", b.Extra) + " — " + string.Join(" · ", extraParts)
            : BuilderText("extra", b.Extra);
    }

    private void OpenCopyName()
    {
        var inf = BuilderCanvas.infoSection;
        builderInput = BuilderText("copy_name", CurrentDeckTitle());
        inf.SetCopyName(builderInput);
        var pane = inf.namePaneRoot;
        pane.SetAsLastSibling();
        pane.gameObject.SetActive(true);
        SetBuilderLabel(inf.nameHeaderTitle, BuilderText("copy_title"), null);
        string prompt = BuilderText("name");
        SetBuilderLabel(inf.namePromptLabel, prompt, null);
        SetBuilderLabel(inf.nameNoticeLabel, "", null);
        ((TMP_Text)inf.copyNameInput.placeholder).SetText(prompt);
        BindButton(pane, inf.closeNameButton, ExitCaption(), CloseCopyName, BuilderText("copy_close_hint"));
        BindButton(pane, inf.confirmNameButton, BuilderText("confirm"), ConfirmCopyName, BuilderText("confirm_create_hint"));
    }

    private void CloseCopyName()
    {
        var inf = BuilderCanvas.infoSection;
        inf.copyNameInput.DeactivateInputField();
        ClearRows(inf.namePaneRoot);
        inf.namePaneRoot.gameObject.SetActive(false);
    }

    private void ConfirmCopyName()
    {
        string name = CleanDeckText(builderInput);
        if (string.IsNullOrWhiteSpace(name))
        {
            SetBuilderLabel(BuilderCanvas.infoSection.nameNoticeLabel, BuilderText("invalid"), null);
            return;
        }
        PersistDeck(() => {
            string previous = draft.Name;
            draft.Name = name;
            try { SaveBuilderDeck(null, copy: true); }
            catch { draft.Name = previous; throw; }
        });
    }

    private static string CleanDeckText(string value) =>
        (value ?? "").Replace("<", "").Replace(">", "").Trim();

    private void DrawDeckInput(ref scr_menu_inputField panel, scr_menu_inputField target, string label, string value,
        UnityEngine.Events.UnityAction<string> changed, string placeholder = null)
    {
        if (panel == null)
        {
            panel = target;
            panel.Grid.gameObject.SetActive(false);
            panel.inputField.onValueChanged.AddListener(changed);
        }
        panel.gameObject.SetActive(true);
        panel.inputField.gameObject.SetActive(true);
        panel.transform.SetAsLastSibling();
        string prompt = BuilderText(label);
        panel.Text.SetText(prompt);
        ((TMP_Text)panel.inputField.placeholder).SetText(placeholder ?? prompt);
        panel.inputField.SetTextWithoutNotify(value ?? "");
    }

    private void DrawDeckDropdowns()
    {
        var inf = BuilderCanvas.infoSection;
        var menu = inf.infoMenuContent;
        if (rulesetDropdown == null)
        {
            rulesetDropdown = inf.rulesetDropdown;
            banlistDropdown = inf.banlistDropdown;
            rulesetDropdown.onValueChanged.AddListener(index => {
                if (draft == null || ReadOnlyDeck) return;
                draft.Ruleset = (DuelDecks.Ruleset)index;
                ShowBuilder(BuilderPage.Deck);
            });
            banlistDropdown.onValueChanged.AddListener(index => {
                if (draft == null || ReadOnlyDeck) return;
                draft.Banlist = builderBanlists[index];
                ShowBuilder(BuilderPage.Deck);
            });
        }
        rulesetDropdown.gameObject.SetActive(!ReadOnlyDeck);
        banlistDropdown.gameObject.SetActive(!ReadOnlyDeck);
        if (ReadOnlyDeck)
        {
            BindLabel(menu, inf.infoRulesLabel, BuilderText("info_ruleset", BuilderText("ruleset_" + draft.Ruleset)));
            inf.infoRulesLabel.transform.SetAsLastSibling();
            BindLabel(menu, inf.infoBanlistLabel, BuilderText("info_banlist", BanlistLabel(draft.Banlist)));
            inf.infoBanlistLabel.transform.SetAsLastSibling();
            return;
        }

        BindLabel(menu, inf.infoRulesLabel, BuilderText("library_rules"), BuilderText("ruleset_hint"));
        inf.infoRulesLabel.transform.SetAsLastSibling();
        rulesetDropdown.transform.SetAsLastSibling();
        SetRuleOptions(draft.Ruleset);
        BindLabel(menu, inf.infoBanlistLabel, BuilderText("library_banlist"), BuilderText("banlist_hint"));
        inf.infoBanlistLabel.transform.SetAsLastSibling();
        banlistDropdown.transform.SetAsLastSibling();
        SetBanlistOptions(draft.Banlist, library ??= DuelDecks.List());
    }

    private void SetRuleOptions(DuelDecks.Ruleset rule)
    {
        rulesetDropdown.ClearOptions();
        rulesetDropdown.AddOptions(new List<string> { BuilderText("ruleset_MasterRule"), BuilderText("ruleset_NoRules") });
        rulesetDropdown.SetValueWithoutNotify((int)rule);
    }

    private void SetBanlistOptions(string selected, List<DuelDecks.Entry> entries)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { selected };
        foreach (var card in DuelCatalog.Current.AllCards)
            if (card.deckLimits != null) names.UnionWith(card.deckLimits.Keys);
        if (entries != null)
            foreach (var deck in entries)
                if (deck.loadError == null) names.Add(deck.banlist);
        names.Remove(DuelDecks.DefaultBanlist);
        builderBanlists.Clear();
        builderBanlists.Add(DuelDecks.DefaultBanlist);
        builderBanlists.AddRange(names);
        banlistDropdown.ClearOptions();
        banlistDropdown.AddOptions(builderBanlists.ConvertAll(BanlistLabel));
        banlistDropdown.SetValueWithoutNotify(builderBanlists.FindIndex(
            name => string.Equals(name, selected, StringComparison.OrdinalIgnoreCase)));
    }

    private void DrawBuilderInfo()
    {
        var inf = BuilderCanvas.infoSection;
        var menu = inf.infoMenuContent;
        DrawSignaturePreview(BuilderCanvas.sidebarSection, draft.Signatures);
        ClearRows(menu);
        inf.infoNameLabel.gameObject.SetActive(false);
        inf.infoDescriptionLabel.gameObject.SetActive(false);
        inf.infoLine0Label.gameObject.SetActive(false);
        inf.infoLine1Label.gameObject.SetActive(false);
        inf.infoLine2Label.gameObject.SetActive(false);
        if (ReadOnlyDeck)
        {
            inf.deckNameInput.gameObject.SetActive(false);
            inf.deckCommentInput.gameObject.SetActive(false);
            BindLabel(menu, inf.infoNameLabel, BuilderText("info_name", CurrentDeckTitle()));
            inf.infoNameLabel.transform.SetAsLastSibling();
            BindLabel(menu, inf.infoDescriptionLabel, string.IsNullOrWhiteSpace(draft.Description)
                ? BuilderText("info_description_empty") : BuilderText("info_description", draft.Description));
            inf.infoDescriptionLabel.transform.SetAsLastSibling();
        }
        else
        {
            DrawDeckInput(ref deckNameInput, inf.deckNameInput, "name_label", draft.Name, value => {
                draft.Name = CleanDeckText(value);
                ClearSaveNotice();
                SetBuilderTitle();
            }, string.IsNullOrWhiteSpace(selectedDeck?.customName) ? selectedDeck?.name : null);
            DrawDeckInput(ref deckCommentInput, inf.deckCommentInput, "description_label", draft.Description, value => {
                draft.Description = CleanDeckText(value);
                ClearSaveNotice();
            });
        }

        DrawDeckDropdowns();
        BindLabel(menu, inf.infoSignaturesLabel, BuilderText("info_signatures", draft.SignatureCount, DuelDecks.MaxSignatures),
            BuilderText("signature_hint"));
        inf.infoSignaturesLabel.transform.SetAsLastSibling();
        var namesRow = inf.signatureNamesRow;
        ClearRows(namesRow);
        namesRow.gameObject.SetActive(true);
        namesRow.SetAsLastSibling();
        var catalog = DuelCatalog.Current;
        for (int slot = 0; slot < DuelDecks.MaxSignatures; slot++)
        {
            int id = SignatureAt(slot);
            var card = id == 0 ? null : catalog.AllCards.FirstOrDefault(c => c.id == id);
            string name = card == null ? BuilderText("empty_slot") : DuelNames.Card(card);
            string hint = card == null ? BuilderText("empty_slot_hint") : null;
            SetBuilderLabel(inf.SignatureNameLabel(slot), name, hint);
            Callback remove = null;
            if (card != null && !ReadOnlyDeck)
                remove = () => {
                    if (draft.ToggleSignature(id)) ShowBuilder(BuilderPage.Deck);
                };
            BindButton(namesRow, inf.ClearSignatureButton(slot), BuilderText("clear_ace"), remove,
                remove == null ? hint : BuilderText("clear_ace_hint", name));
        }

        int lineIndex = 0;
        foreach (string line in DeckBreakdownLines(draft.GetBreakdown()))
        {
            var lbl = inf.InfoLine(lineIndex++);
            if (lbl != null)
            {
                BindLabel(menu, lbl, line);
                lbl.transform.SetAsLastSibling();
            }
        }
    }

    private void ClearSaveNotice()
    {
        if (builderNotice == null || selectedDeck == null) return;
        builderNotice = null;
        SetBuilderLabel(BuilderCanvas.editorSection.editorNoticeLabel, BuilderText("controls"), null);
    }

    private void SaveCurrentDeck()
    {
        if (string.IsNullOrWhiteSpace(draft.Name) && (selectedDeck == null || !string.IsNullOrWhiteSpace(selectedDeck.customName)))
        {
            showingDeckInfo = true;
            ShowBuilder(BuilderPage.Deck, BuilderText("name_required"));
            BuilderCanvas.infoSection.infoMenuContent.anchoredPosition = Vector2.zero;
            deckNameInput.inputField.ActivateInputField();
            return;
        }
        PersistDeck(() => SaveBuilderDeck(selectedDeck));
    }

    private void PersistDeck(System.Action operation)
    {
        try { operation(); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            Debug.LogWarning("Deck preset write failed: " + ex.Message);
            if (CopyNameOpen) SetBuilderLabel(BuilderCanvas.infoSection.nameNoticeLabel, BuilderText("failed"), null);
            else ShowBuilder(builderPage, BuilderText("failed"));
        }
    }

    private void SaveBuilderDeck(DuelDecks.Entry original, bool copy = false)
    {
        string fileName = original?.fileName ?? DuelDecks.DeriveFileName(draft.Name, library ??= DuelDecks.List());
        selectedDeck = DuelDecks.Save(fileName, draft, original);
        // Temporary calculator choices from a bundled deck do not belong to its writable copy.
        goalOverrides.Clear();
        if (CopyNameOpen) CloseCopyName();
        CommitOpeningLearning(draft, selectedDeck.key);
        InvalidateDeckList();
        string notice = BuilderText(draft.Legal ? "saved" : "saved_draft");
        if (original != null && !copy)
        {
            // Keep the deck's current selection, scroll position and undo history.
            builderNotice = notice;
            SetBuilderLabel(BuilderCanvas.editorSection.editorNoticeLabel, notice, null);
            return;
        }
        // A new deck or copy changes the selected entry, so redraw the editor header.
        ShowBuilder(BuilderPage.Deck, notice);
    }

    private static async void CommitOpeningLearning(DuelDecks.Draft saved, string key)
    {
        try { await EraDuelHost.CommitOpeningEditAsync(DuelCatalog.Current, saved, key); }
        catch (Exception ex) { Debug.LogWarning("Deck exploration could not be updated: " + ex.Message); }
    }

    private void DrawRelatedButton()
    {
        var side = BuilderCanvas.sidebarSection;
        BindButton(side.builderSwitch, side.relatedCards, BuilderText("related"), selectedCard == null ? null : () => {
            ResetBuilderSearch();
            relatedTo = selectedCard;
            ShowBuilder(BuilderPage.Deck);
        }, BuilderText("related_hint"));
    }

    private void ToggleDeckInfo()
    {
        showingDeckInfo = selectedCard == null || !showingDeckInfo;
        ShowBuilder(BuilderPage.Deck);
        if (showingDeckInfo) BuilderCanvas.infoSection.infoMenuContent.anchoredPosition = Vector2.zero;
    }

    private void DrawBuilderDeck()
    {
        var ed = BuilderCanvas.editorSection;
        long start = BuilderClock();
        if (selectedDeck != null)
            BindButton(ed.deckHeaderRow, ed.copyDeckButton, BuilderText(ReadOnlyDeck ? "copy" : "duplicate"),
                OpenCopyName, BuilderText("copy_hint"));
        else ed.copyDeckButton.gameObject.SetActive(false);
        if (!ReadOnlyDeck)
        {
            string saveKey = selectedDeck?.custom == false ? "save_preset" : "save";
            BindButton(ed.deckHeaderRow, ed.saveDeckButton, BuilderText(saveKey), SaveCurrentDeck, BuilderText(saveKey + "_hint"));
            DropZone(ed.mainCards, DropIntoDeck);
            DropZone(ed.extraCards, DropIntoDeck);
            DropZone(ed.sideCards, DropIntoSide);
            DropZone(ed.catalogContent, DropIntoCatalog);
        }
        else ed.saveDeckButton.gameObject.SetActive(false);
        if (showingDeckInfo) DrawBuilderInfo();
        if (draft.Main > 0)
            BindButton(ed.deckHeaderRow, ed.testHandButton, BuilderText("probability"), SampleOpeningHand, BuilderText("probability_hint"));
        else ed.testHandButton.gameObject.SetActive(false);
        DrawRelatedButton();

        BuilderLog("DrawBuilderDeck header", start, showingDeckInfo ? "info" : null);
        long tiles = BuilderClock();
        ResetTileSteps();
        int spells = 0, traps = 0;
        foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c => draft.Count(c.id) > 0 || draft.SideCount(c.id) > 0)))
        {
            int count = draft.Count(card.id);
            if (card.type == "Spell Card") spells += count;
            if (card.type == "Trap Card") traps += count;
            for (int i = 0; i < count; ++i)
                DrawBuilderTile(card.recipe == null ? ed.mainCards : ed.extraCards, card, !ReadOnlyDeck, i);
            for (int i = 0; i < draft.SideCount(card.id); ++i)
                DrawBuilderTile(ed.sideCards, card, !ReadOnlyDeck, i);
        }
        LogTileSteps("deck");
        BuilderLog("DrawBuilderDeck tiles", tiles, null, draft.Main + draft.Extra + draft.Side);
        SetBuilderLabel(ed.mainCountLabel, BuilderText("main", draft.Main),
            BuilderText(draft.Ruleset == DuelDecks.Ruleset.NoRules ? "rules_none" : "rules"));
        SetBuilderLabel(ed.mainStatsLabel, BuilderText("stats", draft.Main - spells - traps, spells, traps), null);
        SetBuilderLabel(ed.extraCountLabel, BuilderText("extra", draft.Extra), null);
        SetBuilderLabel(ed.editorNoticeLabel, builderNotice ?? BuilderText(ReadOnlyDeck ? "preset_hint" : "controls"), null);
        SetBuilderLabel(ed.sideCountLabel, BuilderText("side", draft.Side), null);
        SetBuilderLabel(ed.deckStatusLabel, DeckStatus(draft.Issue), null);
        if (!ReadOnlyDeck && deckEdits.Count > 0)
            BindButton(ed.editorPageRoot, ed.undoEditButton, BuilderText("undo"), UndoDeckEdit, BuilderText("undo_hint"));
        else ed.undoEditButton.gameObject.SetActive(false);
        BuilderLog("DrawBuilderDeck total", start);
    }

    private IEnumerable<Card> SortBuilderCards(IEnumerable<Card> cards)
    {
        return cards.OrderBy(c => c.type == "Spell Card" ? 1 : c.type == "Trap Card" ? 2 : 0)
            .ThenBy(c => c.type).ThenByDescending(c => c.level + c.linkRating)
            .ThenByDescending(c => c.atk).ThenBy(c => c.id);
    }

    private const string HandPool = "HandPool";
    private scr_menu_inputField handPickerInput;
    private string handPickerFilter = "";
    private static readonly Card AnyOpeningCard = new Card { id = 0 };

    // Test hand drag payloads: Pool:id and Category:id carry a card id, Hand:index a hand position.
    private const string PoolDrag = "Pool", HandDrag = "Hand", CategoryDrag = "Category";

    private static bool ParseHandDrag(string payload, out string source, out int value)
    {
        source = null;
        value = 0;
        int split = payload == null ? -1 : payload.IndexOf(':');
        if (split <= 0) return false;
        source = payload.Substring(0, split);
        return int.TryParse(payload.Substring(split + 1), out value);
    }

    private Card DraggedCard(string source, int value)
    {
        if (source == HandDrag) return value >= 0 && value < sampleHand.Count ? sampleHand[value] : null;
        if (source != PoolDrag && source != CategoryDrag) return null;
        foreach (var card in DuelCatalog.Current.AllCards)
            if (card.id == value) return card;
        return null;
    }

    // Left click highlights a test hand page card in the sidebar. Placeholders have nothing to show.
    private void InspectHandCard(Card card)
    {
        if (card == null || card.id == 0) return;
        showingDeckInfo = false;
        selectedArea = DeckArea.Active;
        selectedCard = card;
        Preview(card);
    }

    private void DrawSampleCard(int index)
    {
        var card = sampleHand[index];
        Tile(BuilderCanvas.testHandSection.sampleCards, card.id == 0 ? null : card,
            card.id == 0 ? BuilderText("hand_any") : DuelNames.Card(card), () => InspectHandCard(card),
            () => RemoveSample(index), drag: HandDrag + ":" + index, isSample: true);
    }

    private void RemoveSample(int index)
    {
        if (index < 0 || index >= sampleHand.Count) return;
        sampleHand.RemoveAt(index);
        RefreshEditedHand();
    }

    private void DropIntoHand(string payload)
    {
        if (!ParseHandDrag(payload, out string source, out int value) || source == HandDrag) return;
        var card = DraggedCard(source, value);
        if (card != null) AddSample(card);
    }

    private void DropIntoHandPool(string payload)
    {
        if (!ParseHandDrag(payload, out string source, out int value)) return;
        if (source == HandDrag) RemoveSample(value);
        else if (source == CategoryDrag) RemoveFromCategory(selectedCategory, value);
    }

    private void RefreshEditedHand()
    {
        ClearCalculator();
        ShowBuilder(BuilderPage.Hand);
    }

    private int SampleRemaining(int id)
    {
        int left = draft.MainCopies(id);
        foreach (var card in sampleHand)
            if (card.id == id) --left;
        return left;
    }

    private bool TryAddSample(Card card)
    {
        if (sampleHand.Count >= draft.Main || (card.id != 0 && SampleRemaining(card.id) <= 0)) return false;
        sampleHand.Add(card);
        return true;
    }

    private void AddSample(Card card)
    {
        if (TryAddSample(card)) RefreshEditedHand();
    }

    private void HideHandPicker()
    {
        if (handPickerInput != null) handPickerInput.gameObject.SetActive(false);
        if (!liveBuilder) return;
        var hand = BuilderCanvas.testHandSection;
        if (hand.handPoolRoot == null) return;
        if (hand.handPoolRoot.gameObject.activeSelf) hand.handResultsContent.anchoredPosition = Vector2.zero;
        hand.handPoolRoot.gameObject.SetActive(false);
    }

    // Both calculator tabs share the results column: the probability tab's rates first, then the hand editor.
    private void DrawHandResults()
    {
        var hand = BuilderCanvas.testHandSection;
        var results = hand.handResultsContent;
        if (!hand.handPoolRoot.gameObject.activeSelf) results.anchoredPosition = Vector2.zero;
        ClearRows(results);
        if (!showingCombo) DrawProbabilityRates();
        DrawHandPicker();
    }

    private void DrawHandPicker()
    {
        var hand = BuilderCanvas.testHandSection;
        var results = hand.handResultsContent;
        var pool = hand.handPoolRoot;
        BindLabel(results, hand.handEditLabel, BuilderText("hand_edit", sampleHand.Count), BuilderText("hand_edit_hint"));
        hand.handEditLabel.transform.SetAsLastSibling();
        BindButton(results, hand.handClear, null, sampleHand.Count == 0 ? (Callback)null : () => {
            sampleHand.Clear();
            RefreshEditedHand();
        }, BuilderText("hand_clear_hint")).transform.SetAsLastSibling();
        BindButton(results, hand.handAddAny, null, sampleHand.Count >= draft.Main ? (Callback)null :
            () => AddSample(AnyOpeningCard), BuilderText("hand_any_hint")).transform.SetAsLastSibling();
        DrawHandGameButton(results).transform.SetAsLastSibling();
        DrawDeckInput(ref handPickerInput, hand.handPickerInput, "hand_filter", handPickerFilter, value => {
            handPickerFilter = value;
            if (builderPage == BuilderPage.Hand) DrawHandPool();
        });
        DropZone(hand.handPoolContent, DropIntoHandPool);
        pool.gameObject.SetActive(true);
        pool.SetAsLastSibling();
        DrawHandPool();
    }

    private void DrawHandPool()
    {
        var pool = BuilderCanvas.testHandSection.handPoolContent;
        string query = handPickerFilter.Trim();
        foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c => draft.MainCopies(c.id) > 0)))
        {
            string name = DuelNames.Card(card);
            if (query.Length > 0 && name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                (card.name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                !card.id.ToString().Contains(query)) continue;
            int left = SampleRemaining(card.id);
            string caption = name + " " + BuilderText("hand_copies", left, draft.MainCopies(card.id));
            Tile(pool, card, caption, () => InspectHandCard(card),
                left > 0 && sampleHand.Count < draft.Main ? () => AddSample(card) : (Callback)null,
                drag: PoolDrag + ":" + card.id);
        }
        TrimStrip(pool);
    }

    // The deck the test hand game plays (the current draft, saved or not), built when the page opens.
    private DuelDecks.Entry handGameDeck;
    private bool handGameSupported;

    private scr_SelectableText DrawHandGameButton(Transform group)
    {
        var campaign = scr_System_CampaignManager.current;
        bool busy = campaign == null || campaign.ActiveDuel != null || campaign.ActiveOcgDuelHost != null ||
            duelHost != null || ocgHost != null;
        string hint = BuilderText("hand_game_hint");
        if (busy) hint += "\n" + BuilderText("hand_game_busy");
        else if (!handGameSupported) hint += "\n" + BuilderText("hand_game_unsupported");
        bool ready = !busy && handGameSupported && sampleHand.Count > 0;
        return BindButton(group, BuilderCanvas.testHandSection.playTestHand, null,
            ready ? StartHandGame : (Callback)null, hint);
    }

    // A practice duel on the core: the player goes first holding the shown hand. Placeholders become random
    // draws. The bot plays the same deck, draws five and only passes.
    private void StartHandGame()
    {
        var campaign = scr_System_CampaignManager.current;
        var deck = handGameDeck;
        if (deck == null || campaign == null || campaign.ActiveDuel != null || campaign.ActiveOcgDuelHost != null) return;
        PrepareSession(campaign.Player, new DuelSetupConfig { practice = true });
        if (duelHost != null || ocgHost != null) return;
        var opening = new List<uint>(sampleHand.Count);
        foreach (var card in sampleHand)
            if (card.id != 0) opening.Add((uint)card.id);
        duelRule = draft.Ruleset;
        duelBan = DuelDecks.NormalizeBanlist(draft.Banlist);
        deckChoice[0] = deckChoice[1] = selectedDeck?.key ?? deck.key;
        CollectDuelCards(deck, deck);
        duelRoster.BindDuelist(0, duelPlayer.RefID);
        duelRoster.BindDuelist(1, -1);
        try
        {
            duelRoster.Prepare(duelCards, EraDuelActors.Resident, EraDuelActors.CreateTemporary);
            duelRoster.IsolatePractice(campaign.CreatePracticeCopy);
            foreach (var actor in duelRoster.CardActors()) campaign.WakeInReserve(actor);
            if (TryStartOcgDuel(deck, deck, true, false, null, opening.ToArray(), sampleHand.Count))
            {
                duelPage = DuelSession.Page.Match;
                Session.builderResume = new DuelSession.BuilderResume
                {
                    deck = selectedDeck, draft = draft, hand = new List<Card>(sampleHand), combo = showingCombo
                };
                OpenPractice(null);
                return;
            }
            foreach (var actor in duelRoster.CardActors()) campaign.ParkInReserve(actor);
            duelRoster.Release(campaign.RemoveDuelActor);
        }
        catch
        {
            foreach (var actor in duelRoster.CardActors()) campaign.ParkInReserve(actor);
            duelRoster.Release(campaign.RemoveDuelActor);
            throw;
        }
    }

    private void SampleOpeningHand()
    {
        ClearCalculator();
        bool entering = builderPage != BuilderPage.Hand;
        // Use a private random stream and a pool of copies, leaving campaign and duel RNG untouched.
        var pool = new List<Card>(draft.Main);
        foreach (var card in DuelCatalog.Current.AllCards)
            if (card.recipe == null)
                for (int i = 0; i < draft.Count(card.id); ++i) pool.Add(card);
        sampleHand.Clear();
        while (sampleHand.Count < draft.HandSize && pool.Count > 0)
        {
            int next = handRandom.Next(pool.Count);
            sampleHand.Add(pool[next]);
            pool.RemoveAt(next);
        }
        if (entering) PrepareHandPage();
        ShowBuilder(BuilderPage.Hand);
    }

    // Opening the test hand page, by sampling a hand or returning from a test hand duel.
    private void PrepareHandPage()
    {
        // The deck cannot change on this page, so check core support once.
        handGameDeck = new DuelDecks.Entry(selectedDeck?.fileName ?? "TestHand", true, draft.Json(), draft);
        handGameSupported = draft.Main > 0 && CanStartOcgDuel(handGameDeck, handGameDeck);
        var hand = BuilderCanvas.testHandSection;
        hand.handCalculatorContent.anchoredPosition = Vector2.zero;
        hand.handResultsContent.anchoredPosition = Vector2.zero;
        // Show the first hand card in the sidebar instead of an empty detail pane. The page rebuild previews it.
        foreach (var card in sampleHand)
            if (card.id != 0)
            {
                showingDeckInfo = false;
                selectedArea = DeckArea.Active;
                selectedCard = card;
                break;
            }
    }

    // After a test hand duel the builder reopens on the test hand page with the same deck, draft and hand.
    // Runs on the canvas's first draw, before the page is built.
    private void ResumeFromTestDuel()
    {
        var resume = Session.builderResume;
        Session.builderResume = null;
        if (resume?.draft == null) return;
        selectedDeck = resume.deck;
        draft = resume.draft;
        sampleHand.Clear();
        sampleHand.AddRange(resume.hand);
        showingCombo = resume.combo;
        PrepareHandPage();
        builderPage = BuilderPage.Hand;
    }

    private static string FilterLabel(CardFilter filter, string value) => filter switch
    {
        CardFilter.Series => DuelCatalog.Current.Fields.Label(value),
        CardFilter.Arrow => BuilderText("arrow_" + value),
        _ => BuilderValue(value)
    };

    private (bool editing, bool readOnly, bool owned, bool sideTarget, int left, int middle, int right) previewActions;

    private int SignatureAt(int slot) => slot < draft.Signatures.Count ? draft.Signatures[slot] : 0;

    private (bool, bool, bool, bool, int, int, int) BuilderActions(Card card) =>
        (builderPage == BuilderPage.Deck, ReadOnlyDeck, draft.Count(card.id) > 0 || draft.SideCount(card.id) > 0,
            selectedArea == DeckArea.Side, SignatureAt(0), SignatureAt(1), SignatureAt(2));

    private void DrawBuilderDetails()
    {
        var card = previewCard;
        if (card == null) return;
        var details = BuilderCanvas.sidebarSection.builderDetailsContent;
        details.gameObject.SetActive(true);
        DrawCopyActions(card);
        DrawCardSlots(card, relative => {
            bool sideChanged = selectedArea == DeckArea.Side;
            selectedArea = DeckArea.Catalog;
            bool samePreview = previewCard == relative && previewArtKey == null;
            selectedCard = relative;
            Preview(relative);
            if (samePreview && sideChanged && builderPage == BuilderPage.Deck)
            {
                DrawCopyActions(relative);
                previewActions = BuilderActions(relative);
            }
        }, builderPage != BuilderPage.Deck ? (System.Action<string>)null : key => ToggleCardFilter(CardFilter.Series, key));
        DrawSignatureAction(card);
        details.anchoredPosition = Vector2.zero;
    }

    private void DrawCopyActions(Card card)
    {
        var side = BuilderCanvas.sidebarSection;
        var actions = side.cardCopyActions;
        ClearRows(actions);
        bool editable = builderPage == BuilderPage.Deck && !ReadOnlyDeck;
        actions.gameObject.SetActive(editable);
        if (!editable) return;
        string name = DuelNames.Card(card);
        bool targetSide = selectedArea == DeckArea.Side;
        BindButton(actions, side.addCopy, BuilderText("copy_add"),
            () => ChangeDraft(card, DeckArea.Catalog, targetSide ? DeckArea.Side : DeckArea.Active),
            BuilderText(targetSide ? "copy_add_side_hint" : "copy_add_hint", name)).transform.SetAsLastSibling();
        BindButton(actions, side.removeCopy, BuilderText("copy_remove"), () => {
            if (targetSide)
            {
                if (draft.SideCount(card.id) > 0) ChangeDraft(card, DeckArea.Side, DeckArea.Catalog);
            }
            else if (draft.Count(card.id) > 0) ChangeDraft(card, DeckArea.Active, DeckArea.Catalog);
            else if (draft.SideCount(card.id) > 0) ChangeDraft(card, DeckArea.Side, DeckArea.Catalog);
        }, BuilderText(targetSide ? "copy_remove_side_hint" : "copy_remove_hint", name)).transform.SetAsLastSibling();
    }

    private void DrawSignatureAction(Card card)
    {
        var side = BuilderCanvas.sidebarSection;
        previewActions = BuilderActions(card);
        bool visible = previewActions.editing && !previewActions.readOnly && previewActions.owned;
        var buttons = side.signatureCards;
        side.signatureTitleLabel.gameObject.SetActive(visible);
        for (int i = 0; i < buttons.Count; i++) buttons[i].gameObject.SetActive(visible);
        if (!visible) return;
        SetBuilderLabel(side.signatureTitleLabel, BuilderText("signature_title"), BuilderText("signature_hint"));
        string name = DuelNames.Card(card);
        for (int index = 0; index < buttons.Count; index++)
        {
            int slot = index;
            string label = slot.ToString();
            int previous = SignatureAt(slot);
            string hint = previous == card.id ? BuilderText("signature_slot_clear", label, name)
                : previous == 0 ? BuilderText("signature_slot_set", label, name)
                : BuilderText("signature_slot_replace", label, name,
                    DuelNames.Card(DuelCatalog.Current.AllCards.First(c => c.id == previous)));
            BindButton(side.builderSwitch, buttons[slot], label, () => {
                if (draft.ToggleSignature(card.id, slot)) ShowBuilder(BuilderPage.Deck);
            }, hint, toggled: previous == card.id);
        }
    }

    // The deck copy selected for the art buttons, kept across redraws of the builder.
    private (Card card, string key, Func<string> read, System.Action<string> write) selectedArt;

    // A copy is the n-th tile of its card in Main/Extra or Side. A preview copy carries a fixed art choice.
    private void DrawBuilderTile(Transform parent, Card card, bool editable, int copy = -1, string previewArt = null)
    {
        var b = BuilderCanvas;
        bool catalog = parent == b.editorSection.catalogContent;
        bool isSide = parent == b.editorSection.sideCards;
        bool isPreview = parent == b.librarySection.previewMainCards ||
            parent == b.librarySection.previewExtraCards || parent == b.librarySection.previewSideCards;
        bool browsingLibrary = builderPage == BuilderPage.Library;
        string label = DuelNames.Card(card);
        var source = catalog ? DeckArea.Catalog : isSide ? DeckArea.Side : DeckArea.Active;
        int copies = catalog && draft != null ? draft.TotalCopies(card) : 0;
        bool sideCopy = source == DeckArea.Side;
        var ownDraft = draft;
        Func<string> readArt = null;
        System.Action<string> writeArt = null;
        string artKey = null;
        if (isPreview) readArt = () => previewArt;
        else if (!catalog && copy >= 0 && ownDraft != null)
        {
            artKey = parent.name + ":" + card.id + ":" + copy;
            readArt = () => ownDraft.Art(card.id, copy, sideCopy);
            // A preset is saved only after copying it, so its copies keep their art.
            if (editable) writeArt = choice => ownDraft.SetArt(card.id, copy, sideCopy, choice);
        }
        void SelectCard()
        {
            if (catalog) CloseCardFilters();
            if (builderPage == BuilderPage.Hand) showingDeckInfo = false;
            bool sideChanged = (selectedArea == DeckArea.Side) != (source == DeckArea.Side);
            selectedArea = source;
            selectedArt = (card, artKey, artKey == null ? null : readArt, writeArt);
            if (showingDeckInfo && builderPage == BuilderPage.Deck)
            {
                showingDeckInfo = false;
                selectedCard = card;
                ShowBuilder(BuilderPage.Deck);
                return;
            }
            bool first = selectedCard == null;
            bool samePreview = previewCard == card && previewArtKey == artKey;
            selectedCard = card;
            Preview(card, CardActor(card), null, -1, artKey, artKey == null ? null : readArt, writeArt);
            if (samePreview && sideChanged && builderPage == BuilderPage.Deck)
            {
                DrawCopyActions(card);
                previewActions = BuilderActions(card);
            }
            if (first && builderPage == BuilderPage.Deck) DrawRelatedButton();
        }
        Callback rightClick = null;
        string drag = null;
        System.Action<string> drop = null;
        if (editable)
        {
            if (!catalog) rightClick = () => ChangeDraft(card, source, DeckArea.Catalog, copy);
            drag = source + ":" + card.id + (catalog || copy < 0 ? "" : ":" + copy);
            if (catalog) drop = DropIntoCatalog;
            else if (source == DeckArea.Side) drop = DropIntoSide;
            else drop = DropIntoDeck;
        }
        if (catalog) rightClick = () => {
            CloseCardFilters();
            if (editable) ChangeDraft(card, DeckArea.Catalog, DeckArea.Active);
        };
        Tile(parent, card, label, browsingLibrary ? null : (Callback)SelectCard, rightClick, null, drag, drop,
            deckCopies: copies, copiesMaxed: copies > 0 && copies >= draft.CopyLimit(card), readArt: readArt,
            fixedArt: catalog);
    }

    private enum DeckArea { Catalog, Active, Side }
    private readonly Stack<Callback> deckEdits = new Stack<Callback>();

    private void DropIntoDeck(string payload) => DropBuilderCard(payload, DeckArea.Active);
    private void DropIntoSide(string payload) => DropBuilderCard(payload, DeckArea.Side);
    private void DropIntoCatalog(string payload) => DropBuilderCard(payload, DeckArea.Catalog);

    private void DropBuilderCard(string payload, DeckArea destination)
    {
        // Area:id, or Area:id:copy for a deck copy.
        var parts = payload?.Split(':');
        if (parts == null || parts.Length < 2 || !Enum.TryParse(parts[0], out DeckArea source) ||
            !int.TryParse(parts[1], out int id)) return;
        int copy = parts.Length > 2 && int.TryParse(parts[2], out int n) ? n : -1;
        var card = DuelCatalog.Current.AllCards.FirstOrDefault(c => c.id == id);
        if (card != null) ChangeDraft(card, source, destination, copy);
    }

    // A negative copy is the last one. A moved copy keeps its art.
    private bool TransferCard(Card card, DeckArea from, DeckArea to, int copy = -1)
    {
        if (from == DeckArea.Catalog) return to == DeckArea.Side ? draft.AddSide(card) : draft.Add(card);
        if (to == DeckArea.Catalog) return from == DeckArea.Side ? draft.RemoveSide(card.id, copy) : draft.Remove(card.id, copy);
        return draft.Move(card, to == DeckArea.Side, copy);
    }

    private void ChangeDraft(Card card, DeckArea from, DeckArea to, int copy = -1)
    {
        if (builderPage != BuilderPage.Deck || ReadOnlyDeck || from == to) return;
        long start = BuilderClock();
        // The removed copy's art returns with an undo.
        string removedArt = to == DeckArea.Catalog && from != DeckArea.Catalog
            ? draft.Art(card.id, copy >= 0 ? copy : (from == DeckArea.Side ? draft.SideCount(card.id) : draft.Count(card.id)) - 1,
                from == DeckArea.Side)
            : null;
        // Removing the last copy in the deck clears the ace slot; removing the last active copy clears hand categories.
        int ace = -1;
        List<DeckProbability.Category> categories = null;
        if (to == DeckArea.Catalog && from != DeckArea.Catalog && draft.Count(card.id) + draft.SideCount(card.id) == 1)
        {
            for (int i = 0; i < draft.Signatures.Count; i++)
                if (draft.Signatures[i] == card.id) ace = i;
        }
        if (from == DeckArea.Active && draft.Count(card.id) == 1)
            categories = draft.Categories.Where(c => c.CardIds.Contains(card.id)).ToList();
        if (!TransferCard(card, from, to, copy))
        {
            if (from == DeckArea.Catalog)
                ShowBuilder(BuilderPage.Deck, BuilderText(DuelDecks.Deckable(card) ? "copy_limit" : "generated"));
            return;
        }
        // Copy indexes shift after a change, so the art buttons fall back to the card's default.
        if (selectedArt.card == card) selectedArt = default;
        if (previewCard == card && previewArtKey != null) Preview(card);
        deckEdits.Push(() => {
            if (to == DeckArea.Catalog) draft.RestoreRemovedCopy(card, from == DeckArea.Side, removedArt);
            else if (!TransferCard(card, to, from)) return;
            if (ace >= 0 && SignatureAt(ace) == 0) draft.ToggleSignature(card.id, ace);
            if (categories != null)
                foreach (var category in categories)
                    if (draft.Categories.Contains(category) && !category.CardIds.Contains(card.id))
                        category.CardIds.Add(card.id);
        });
        ShowBuilder(BuilderPage.Deck);
        BuilderLog("ChangeDraft", start, from + "->" + to);
    }

    private void UndoDeckEdit()
    {
        if (ReadOnlyDeck || deckEdits.Count == 0) return;
        deckEdits.Pop().Invoke();
        selectedArt = default;
        if (previewCard != null && previewArtKey != null) Preview(previewCard);
        ShowBuilder(BuilderPage.Deck);
    }

    private static void SetBuilderLabel(scr_HoverableText label, string text, string hint)
    {
        if (label == null) return;
        label.gameObject.SetActive(true);
        label.SetText(text);
        label.SetExternalTooltip(hint);
    }

    private void DrawBuilderCatalog()
    {
        var ed = BuilderCanvas.editorSection;
        long start = BuilderClock();
        BindBuilderSearch();
        SetBuilderLabel(ed.searchSummaryLabel, BuilderText("search_label"), BuilderText("search_hint"));
        BindButton(ed.editorPageRoot, ed.filtersButton, BuilderText("filters", conditions.Count),
            ToggleCardFilters, BuilderText("filters_hint"));
        Callback clear = conditions.Count > 0 || relatedTo != null ? ClearCardFilters : (Callback)null;
        BindButton(ed.editorPageRoot, ed.clearSearchButton, BuilderText("clear"), clear, BuilderText("reset"));
        BindBuilderClearQueryButton();
        bool resetScroll = catalogDirty || cachedCatalog == null;
        if (resetScroll)
        {
            long step = BuilderClock();
            CancelBuilderTextSearch();
            var catalog = DuelCatalog.Current;
            cachedCatalog = FilteredCatalog(catalog, MatchesBuilderText, relatedTo, conditions);
            catalogDirty = false;
            BuilderLog("FilteredCatalog", step, "filters=" + conditions.Count, cachedCatalog.Count);
            if (!string.IsNullOrEmpty(builderSearch))
                StartBuilderTextSearch(catalog, builderSearch, relatedTo, conditions);
        }
        UpdateBuilderSearchDisplay(resetScroll);
        BuilderLog("DrawBuilderCatalog", start, resetScroll ? "refiltered" : "cached", cachedCatalog.Count);
    }

    private void UpdateBuilderSearchDisplay(bool resetScroll, bool updateGrid = true)
    {
        if (!liveBuilder || builderPage != BuilderPage.Deck || cachedCatalog == null) return;
        var ed = BuilderCanvas.editorSection;
        var results = cachedCatalog;
        string count = BuilderText("result_count", results.Count);
        if (relatedTo != null) count = BuilderText("related_count", DuelNames.Card(relatedTo), count);
        else if (!string.IsNullOrEmpty(builderSearch)) count = BuilderText("query_count", builderSearch, count);
        string title = relatedTo == null ? BuilderText("search_title", results.Count)
            : BuilderText("related_title", DuelNames.Card(relatedTo));
        if (builderTextSearching) title = BuilderText("searching_text", title);
        SetBuilderLabel(ed.searchTitleLabel, title, count);
        if (updateGrid) BindBuilderGrid(results, !ReadOnlyDeck, resetScroll);
    }

    private static List<Card> FilteredCatalog(DeckCatalog catalog, Func<Card, bool> matchesText,
        Card relatedTo, Dictionary<CardFilter, HashSet<string>> conditions)
    {
        return SearchableCards(catalog, matchesText).Where(card =>
            (relatedTo == null || RelatedCards(card, relatedTo)) && MatchesCardFilters(card, catalog, conditions)).ToList();
    }

    private static bool RelatedCards(Card card, Card other)
    {
        // The selected card stays in its own related list.
        if (card.id == other.id) return true;
        if (card.name == other.name || (card.alias > 0 ? card.alias : card.id) ==
            (other.alias > 0 ? other.alias : other.id)) return true;
        return DuelCatalog.Current.Fields.Related(card.id, other.id);
    }

    private static IEnumerable<string> FilterValues(Card card, CardFilter filter)
    {
        bool spellTrap = card.type == "Spell Card" || card.type == "Trap Card";
        bool xyz = card.type == "XYZ Monster" || card.type == "XYZ Pendulum Effect Monster";
        switch (filter)
        {
            case CardFilter.Type: yield return card.type; break;
            case CardFilter.Race:
                if (card.race == MistEra.Duels.CardFilter.ScaledBeast)
                {
                    yield return "Reptile";
                    yield return "Dinosaur";
                }
                else if (!spellTrap) yield return card.race;
                break;
            case CardFilter.SpellTrap:
                if (spellTrap) yield return card.race;
                break;
            case CardFilter.Ability:
                if (DuelFaceLabels.IsTuner(card)) yield return "Tuner";
                if (card.specialOnly || HasTrait("Special Summon")) yield return "SpecialOnly";
                if (HasTrait("Pendulum")) yield return "Pendulum";
                if (HasTrait("Flip")) yield return "Flip";
                if (HasTrait("Toon") || (!spellTrap && card.tags?.Contains("Toon") == true)) yield return "Toon";
                if (HasTrait("Spirit")) yield return "Spirit";
                if (HasTrait("Union")) yield return "Union";
                if (HasTrait("Gemini")) yield return "Gemini";
                if (HasTrait("Trap Monster")) yield return "TrapMonster";
                if (!spellTrap && (card.type == "Token" || HasTrait("Normal") ||
                    (card.typeline?.Count > 0 && !HasTrait("Effect")))) yield return "NonEffect";
                break;
            case CardFilter.Attribute:
                if (card.attribute != CardAttribute.None) yield return card.attribute.ToString();
                break;
            case CardFilter.Level:
                if (card.level > 0 && !xyz && card.linkRating == 0) yield return card.level.ToString();
                break;
            case CardFilter.Rank:
                if (xyz) yield return card.level.ToString();
                break;
            case CardFilter.Link:
                if (card.linkRating > 0) yield return card.linkRating.ToString();
                break;
            case CardFilter.Arrow:
                for (int bit = 1; bit <= 256; bit <<= 1)
                    if (bit != 16 && (card.linkMarkers & bit) != 0) yield return bit.ToString();
                break;
            case CardFilter.Attack:
                if (!spellTrap) yield return card.atk.ToString();
                break;
            case CardFilter.Defense:
                if (!spellTrap && card.linkRating == 0)
                    yield return card.def.ToString();
                break;
            case CardFilter.Gender:
                yield return card.eraGender;
                break;
        }

        bool HasTrait(string trait) => card.typeline?.Contains(trait) == true ||
            card.type?.IndexOf(trait, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
