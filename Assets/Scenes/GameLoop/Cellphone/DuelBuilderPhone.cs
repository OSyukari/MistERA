using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using TMPro;
using UnityEngine;
using Callback = System.Action;
using Card = CardsDB.CardInfo;

public partial class scr_panel_Cellphone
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
    private string builderInput = "", builderSearch = "", builderNotice;
    private bool deckListBound;
    private readonly List<scr_SelectableText> libraryButtons = new List<scr_SelectableText>();
    private readonly List<GameObject> libraryRows = new List<GameObject>();
    private readonly Dictionary<DuelDecks.Entry, List<(Card card, bool side)>> libraryCards = new Dictionary<DuelDecks.Entry, List<(Card card, bool side)>>();
    private scr_menu_inputField deckNameInput, deckCommentInput;
    private TMP_Dropdown rulesetDropdown, banlistDropdown;
    private readonly List<string> builderBanlists = new List<string>();
    private bool showingDeckInfo;
    private bool CopyNameOpen => liveBuilder && canvasControls != null && Zone("NamePane").gameObject.activeSelf;
    private bool ReadOnlyDeck => selectedDeck != null && !selectedDeck.custom;

    private static string BuilderText(string key, params object[] args)
    {
        var text = LocalizeDictionary.QueryThenParse("deck_builder_" + key);
        if (key == "draft" || key == "status_draft") UtilityEX.StringReplace(ref text);
        return args.Length == 0 ? text : string.Format(text, args);
    }

    private static string ExitCaption() => BuilderText("close_button");

    private static string BuilderValue(string value)
    {
        var key = "deck_value_" + value;
        return LocalizeDictionary.HasKey(key) ? LocalizeDictionary.QueryThenParse(key) : value;
    }

    private void ShowBuilder(BuilderPage page, string notice = null)
    {
        if (builderPage == BuilderPage.Hand && page != BuilderPage.Hand)
        {
            CancelProbability();
            CloseGoalEditor();
            ClearCalculator();
            HideHandPicker();
            handPickerFilter = "";
            showingCombo = false;
        }
        if (page != BuilderPage.Deck) cardFiltersOpen = false;
        builderPage = page;
        builderNotice = notice;
        if (page == BuilderPage.Library)
        {
            selectedDeck = null;
            draft = null;
            deckEdits.Clear();
            showingDeckInfo = false;
            sampleHand.Clear();
            ResetBuilderSearch();
        }
        RefreshPhone();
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
                if (CloseLibraryFilters()) return true;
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
        selectedCategory = null;
        selectedDeck = entry;
        deckEdits.Clear();
        draft = entry == null ? new DuelDecks.Draft() : DuelCatalog.Current.Preview(entry.json);
        showingDeckInfo = true;
        selectedCard = null;
        ((RectTransform)Zone("InfoMenu")).anchoredPosition = Vector2.zero;
        ShowBuilder(BuilderPage.Deck);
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
        bool libraryOpen = builderPage == BuilderPage.Library;
        foreach (var page in BuilderPages)
            Zone(page + "Header").gameObject.SetActive(page == builderPage);
        bool editing = builderPage == BuilderPage.Deck;
        Zone("LibraryFilterOverlay").gameObject.SetActive(libraryOpen && libraryFiltersOpen);
        Zone("BuilderExit").gameObject.SetActive(!editing || !cardFiltersOpen);
        Zone("LibraryDetailsPane").gameObject.SetActive(libraryOpen);
        Zone("FilterOverlay").gameObject.SetActive(editing && cardFiltersOpen);
        if (editing && cardFiltersOpen) Zone("DeckHeader").gameObject.SetActive(false);
        bool info = editing && showingDeckInfo;
        Zone("InfoPane").gameObject.SetActive(info);
        Zone("Signatures").gameObject.SetActive(libraryOpen || info);
        if (!libraryOpen) CloseLibraryFilters();
        Zone("LibraryPage").gameObject.SetActive(libraryOpen);
        Zone("EditorPage").gameObject.SetActive(builderPage == BuilderPage.Deck);
        Zone("TestHandPage").gameObject.SetActive(builderPage == BuilderPage.Hand);
        bool showDetails = !libraryOpen && !info;
        Zone("BuilderDisplay").gameObject.SetActive(showDetails);
        Zone("BuilderSwitch").gameObject.SetActive(editing && !info);
        Zone("BuilderDetailsPane").gameObject.SetActive(showDetails);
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
        ClearBoardRows("DeckList");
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
        ((RectTransform)Zone("DeckList")).anchoredPosition = Vector2.zero;
        DrawLibraryRows();
        deckListBound = true;
        DrawLibraryDeckInfo(librarySelection);
    }

    private void SetBuilderTitle()
    {
        if (builderPage == BuilderPage.Deck)
        {
            string label = BuilderText("title", CurrentDeckTitle(), draft.Main, draft.Extra, draft.Side);
            string rules = BuilderText(draft.Ruleset == DuelDecks.Ruleset.NoRules ? "rules_none" : "rules");
            FixedButton("Header", "DeckInfo", label, ToggleDeckInfo,
                BuilderText("show_info_hint") + "\n" + rules, toggled: showingDeckInfo);
            return;
        }
        var title = Zone(builderPage + "HeaderTitle").GetComponent<scr_HoverableText>();
        title.gameObject.SetActive(true);
        string text = BuilderText("page_" + builderPage);
        if (builderPage != BuilderPage.Library) text = BuilderText("filter", text, CurrentDeckTitle());
        title.SetText(text);
    }

    private void RebuildBuilder()
    {
        var catalog = DuelCatalog.Current;
        if (catalog == null) return;
        SelectBuilderPage();
        SetBuilderTitle();
        string exitHint = builderPage == BuilderPage.Library ? "exit_hint" :
            builderPage == BuilderPage.Deck && !ReadOnlyDeck ? "cancel_exit_hint" : "back_hint";
        FixedButton("Header", "ExitBuilder", ExitCaption(), GoBack, BuilderText(exitHint));
        if (builderPage == BuilderPage.Library)
        {
            previewCard = null;
            previewActor = null;
            previewName = null;
            library ??= DuelDecks.List();
            if (!string.IsNullOrEmpty(builderNotice)) FixedLabel("LibraryHeader", "LibraryNotice", builderNotice);
            DrawLibraryFilters();
            if (deckListBound) DrawLibraryIcons(librarySelection);
            else RefreshLibrarySelection();
        }
        else
        {
            if (selectedCard == null)
            {
                Zone("BuilderDetails").gameObject.SetActive(false);
                Zone("CardSignature").gameObject.SetActive(false);
                Zone("SignatureTitle").gameObject.SetActive(false);
                if (sidebarView != null) sidebarView.gameObject.SetActive(false);
                if (builderArtSwitch != null) builderArtSwitch.gameObject.SetActive(false);
            }
            if (selectedCard != null)
            {
                if (previewCard == selectedCard)
                {
                    if (previewActions.editing != (builderPage == BuilderPage.Deck) ||
                        previewActions.readOnly != ReadOnlyDeck) DrawBuilderDetails();
                    else if (previewActions != BuilderActions(selectedCard)) DrawSignatureAction(selectedCard);
                    if (!artwork.TryGetCached(selectedCard.id, out _)) DrawPreviewImage();
                }
                else Preview(selectedCard);
            }
            if (builderPage == BuilderPage.Deck) DrawBuilderDeck();
            else if (builderPage == BuilderPage.Hand)
            {
                FixedButton("HandTools", "DrawAgain", BuilderText("draw_again"), SampleOpeningHand, BuilderText("draw_again_hint"));
                FixedLabel("HandTitle", "HandCaption", BuilderText("test_hand"), BuilderText("test_hand_hint"));
                for (int i = 0; i < sampleHand.Count; ++i) DrawSampleCard(i);
                DrawProbability();
            }
        }
        if (builderPage == BuilderPage.Deck) DrawBuilderCatalog();
    }

    private void DrawLibraryRows()
    {
        void Bind(scr_SelectableText button, string label, Callback action, string hint)
        {
            button.gameObject.SetActive(true);
            RegisterDynamicButton(button, new DuelButton(this, action, hint), libraryButtons);
            button.Hover.UseButtonBounds = true;
            button.Validate();
            button.SetText(label);
        }

        var heading = Zone("DeckHeading").Find("Title");
        heading.gameObject.SetActive(true);
        heading.GetComponent<scr_HoverableText>().SetText(BuilderText("custom"));
        FixedButton("DeckList", "NewDeck", BuilderText("new"), () => EditDeck(null), BuilderText("new_hint"));
        if (librarySelection == null)
            FixedLabel("DeckList", "LibraryEmpty", BuilderText("library_empty"));
        AddEntries(true);
        FixedLabel("DeckList", "DefaultHeading", BuilderText("default"));
        AddEntries(false);

        void AddEntries(bool custom)
        {
            foreach (var deck in library)
            {
                if (deck.custom != custom || !MatchesLibraryDeck(deck)) continue;
                var root = Instantiate(CardPrefab("DeckEntry"), Zone("DeckList"), false);
                libraryRows.Add(root);
                root.SetActive(true);
                var entry = root.transform;
                var select = entry.Find("Select").GetComponent<scr_SelectableText>();
                select.isButtonToggle = true;
                Bind(select, BuilderText(deck.legal ? "ready" : "draft", deck.name, deck.main, deck.extra, deck.side),
                    () => SelectLibraryDeck(deck, select),
                    DeckTooltip(deck, BuilderText(custom ? "edit_hint" : "select_preset_hint")));
                select.Toggle(true, deck == librarySelection);
                if (deck == librarySelection) selectedDeckRow = select;
                Bind(entry.Find("Edit").GetComponent<scr_SelectableText>(), BuilderText("edit"),
                    () => EditDeck(deck), BuilderText(custom ? "edit_custom_hint" : "edit_selected_hint", deck.name));
                Bind(entry.Find("Delete").GetComponent<scr_SelectableText>(), BuilderText("delete_short"),
                    custom ? () => PersistDeck(() => {
                        DuelDecks.Delete(deck);
                        InvalidateDeckList();
                        ShowBuilder(BuilderPage.Library, BuilderText("deleted"));
                    }) : null,
                    custom ? BuilderText("delete_hint", deck.name) : BuilderText("preset_hint"));
            }
        }
    }

    private void SelectLibraryDeck(DuelDecks.Entry deck, scr_SelectableText row)
    {
        if (builderPage != BuilderPage.Library || librarySelection == deck) return;
        if (selectedDeckRow != null)
        {
            selectedDeckRow.Toggle(true, false);
            selectedDeckRow.Validate();
        }
        selectedDeckRow = row;
        row.Toggle(true, true);
        row.Validate();
        librarySelection = deck;
        librarySelectionKey = deck.key;
        DrawLibraryDeckInfo(deck);
    }

    private static readonly string[] SignatureZones = { "SignatureLeft", "SignatureMiddle", "SignatureRight" };
    private static readonly string[] SignatureButtons = { "SignatureL", "SignatureM", "SignatureR" };

    private List<(Card card, bool side)> DeckPreviewCards(DuelDecks.Entry deck)
    {
        if (!libraryCards.TryGetValue(deck, out var cards))
        {
            var contents = DuelCatalog.Current.Preview(deck.json);
            cards = new List<(Card, bool)>(deck.main + deck.extra + deck.side);
            foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c =>
                contents.Count(c.id) > 0 || contents.SideCount(c.id) > 0)))
            {
                for (int i = 0; i < contents.Count(card.id); i++) cards.Add((card, false));
                for (int i = 0; i < contents.SideCount(card.id); i++) cards.Add((card, true));
            }
            libraryCards.Add(deck, cards);
        }
        return cards;
    }

    private void DrawLibraryIcons(DuelDecks.Entry deck)
    {
        if (deck != null)
        {
            foreach (var (card, sideCard) in DeckPreviewCards(deck))
                DrawBuilderTile(sideCard ? "PreviewSide" : card.recipe == null ? "PreviewMain" : "PreviewExtra", card, false);
        }
        if (boardStrips.TryGetValue("PreviewMain", out var main)) main.Trim();
        if (boardStrips.TryGetValue("PreviewExtra", out var extra)) extra.Trim();
        if (boardStrips.TryGetValue("PreviewSide", out var side)) side.Trim();
        DrawSignaturePreview(deck?.signatures);
    }

    private void DrawSignaturePreview(IReadOnlyList<int> signatures)
    {
        var catalog = DuelCatalog.Current.AllCards;
        for (int slot = 0; slot < SignatureZones.Length; slot++)
        {
            string zone = SignatureZones[slot];
            int id = signatures != null && slot < signatures.Count ? signatures[slot] : 0;
            var root = Zone(zone).gameObject;
            var card = id == 0 ? null : catalog.FirstOrDefault(c => c.id == id);
            if (!boardTiles.TryGetValue(root, out var entry))
            {
                entry = new BoardTile {
                    root = root,
                    view = root.GetComponentInChildren<DuelCardView>(true),
                    input = root.AddComponent<CardPointer>()
                };
                boardTiles.Add(root, entry);
            }
            Tile(zone, card, card == null ? null : DuelNames.Card(card), concealed: card == null, preplaced: entry);
        }
    }

    private void DrawLibraryDeckInfo(DuelDecks.Entry deck)
    {
        artwork.CancelPending();
        artwork.BeginPage();
        DrawLibraryIcons(deck);
        artwork.Trim();
        ClearBoardRows("LibraryDetails");
        ClearBoardRows("PreviewMainTitle");
        ClearBoardRows("PreviewExtraTitle");
        ClearBoardRows("PreviewSideTitle");
        if (deck == null) return;
        FixedLabel("PreviewMainTitle", "PreviewMainTitleLabel", BuilderText("main", deck.main));
        FixedLabel("PreviewExtraTitle", "PreviewExtraTitleLabel", BuilderText("extra", deck.extra));
        FixedLabel("PreviewSideTitle", "PreviewSideTitleLabel", BuilderText("side", deck.side));
        DrawDeckDetails(deck);
    }

    private void DrawDeckDetails(DuelDecks.Entry deck)
    {
        void Detail(string id, string text)
        {
            if (liveBuilder) FixedLabel("LibraryDetails", id, text);
            else Row("LibraryDetails", text);
        }

        var catalog = DuelCatalog.Current;
        Detail("LibraryName", deck.name);
        Detail("LibraryStatus", BuilderText(deck.custom ? "custom" : "default") + " · " +
            (liveBuilder ? DeckStatus(deck.issue) : DuelDeckStatus(deck)));
        Detail("LibraryRulesLabel", BuilderText("info_ruleset", BuilderText("ruleset_" + deck.ruleset)));
        Detail("LibraryBanlist", BuilderText("info_banlist", BanlistLabel(deck.banlist)));
        if (deck.signatures != null && deck.signatures.Count > 0)
        {
            var names = new List<string>(deck.signatures.Count);
            foreach (int id in deck.signatures)
            {
                if (id == 0) continue;
                var card = catalog.AllCards.FirstOrDefault(c => c.id == id);
                if (card != null) names.Add(DuelNames.Card(card));
            }
            if (names.Count > 0)
                Detail("LibrarySignatures", BuilderText("info_signatures_list", string.Join(" · ", names)));
        }
        int lineIndex = 0;
        foreach (string line in DeckBreakdownLines(deck.details))
            Detail("LibraryLine" + lineIndex++, line);
        if (!liveBuilder)
        {
            Row("LibraryDetails", DuelDeckSection(deck, "side"));
            Row("LibraryDetails", BuilderText(deck.hasEraCards ? "contains_era_yes" : "contains_era_no"));
        }
        if (!string.IsNullOrWhiteSpace(deck.description))
            Detail("LibraryDescription", deck.description);
        ((RectTransform)Zone("LibraryDetails")).anchoredPosition = Vector2.zero;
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
        builderInput = BuilderText("copy_name", CurrentDeckTitle());
        canvasControls.SetCopyName(builderInput);
        var pane = Zone("NamePane");
        pane.SetAsLastSibling();
        pane.gameObject.SetActive(true);
        BuilderLabel("NameHeaderTitle", BuilderText("copy_title"), null);
        string prompt = BuilderText("name");
        BuilderLabel("NamePrompt", prompt, null);
        BuilderLabel("NameNotice", "", null);
        ((TMP_Text)canvasControls.CopyName.placeholder).SetText(prompt);
        FixedButton("NamePane", "CloseName", ExitCaption(), CloseCopyName, BuilderText("copy_close_hint"));
        FixedButton("NamePane", "ConfirmName", BuilderText("confirm"), ConfirmCopyName, BuilderText("confirm_create_hint"));
    }

    private void CloseCopyName()
    {
        canvasControls.CopyName.DeactivateInputField();
        ClearBoardRows("NamePane");
        Zone("NamePane").gameObject.SetActive(false);
    }

    private void ConfirmCopyName()
    {
        string name = CleanDeckText(builderInput);
        if (string.IsNullOrWhiteSpace(name))
        {
            BuilderLabel("NameNotice", BuilderText("invalid"), null);
            return;
        }
        PersistDeck(() => {
            string previous = draft.Name;
            draft.Name = name;
            try { SaveBuilderDeck(null, false); }
            catch { draft.Name = previous; throw; }
        });
    }

    private static string CleanDeckText(string value) =>
        (value ?? "").Replace("<", "").Replace(">", "").Trim();

    private void DrawDeckInput(ref scr_menu_inputField panel, string id, string label, string value,
        UnityEngine.Events.UnityAction<string> changed, string placeholder = null)
    {
        if (panel == null)
        {
            panel = FixedPart<scr_menu_inputField>(id);
            panel.Grid.gameObject.SetActive(false);
            panel.inputField.onValueChanged.AddListener(changed);
        }
        panel.gameObject.SetActive(true);
        panel.inputField.gameObject.SetActive(true);
        canvasControls.PlaceRow(panel.transform);
        string prompt = BuilderText(label);
        panel.Text.SetText(prompt);
        ((TMP_Text)panel.inputField.placeholder).SetText(placeholder ?? prompt);
        panel.inputField.SetTextWithoutNotify(value ?? "");
    }

    private void DrawDeckDropdowns()
    {
        const string zone = "InfoMenu";
        if (rulesetDropdown == null)
        {
            rulesetDropdown = Zone("RulesetDropdown").GetComponent<TMP_Dropdown>();
            banlistDropdown = Zone("BanlistDropdown").GetComponent<TMP_Dropdown>();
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
            FixedLabel(zone, "InfoRules", BuilderText("info_ruleset", BuilderText("ruleset_" + draft.Ruleset)));
            FixedLabel(zone, "InfoBanlist", BuilderText("info_banlist", BanlistLabel(draft.Banlist)));
            return;
        }

        FixedLabel(zone, "InfoRules", BuilderText("library_rules"), BuilderText("ruleset_hint"));
        canvasControls.PlaceRow(rulesetDropdown.transform);
        SetRuleOptions(draft.Ruleset);
        FixedLabel(zone, "InfoBanlist", BuilderText("library_banlist"), BuilderText("banlist_hint"));
        canvasControls.PlaceRow(banlistDropdown.transform);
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
        const string zone = "InfoMenu";
        DrawSignaturePreview(draft.Signatures);
        ClearBoardRows(zone);
        if (ReadOnlyDeck)
        {
            FixedRoot("DeckNameInput").SetActive(false);
            FixedRoot("DeckCommentInput").SetActive(false);
            FixedLabel(zone, "InfoName", BuilderText("info_name", CurrentDeckTitle()));
            FixedLabel(zone, "InfoDescription", string.IsNullOrWhiteSpace(draft.Description)
                ? BuilderText("info_description_empty") : BuilderText("info_description", draft.Description));
        }
        else
        {
            DrawDeckInput(ref deckNameInput, "DeckNameInput", "name_label", draft.Name, value => {
                draft.Name = CleanDeckText(value);
                SetBuilderTitle();
            }, string.IsNullOrWhiteSpace(selectedDeck?.customName) ? selectedDeck?.name : null);
            DrawDeckInput(ref deckCommentInput, "DeckCommentInput", "description_label", draft.Description,
                value => draft.Description = CleanDeckText(value));
        }

        DrawDeckDropdowns();
        FixedLabel(zone, "InfoSignatures", BuilderText("info_signatures", draft.SignatureCount, DuelDecks.MaxSignatures),
            BuilderText("signature_hint"));
        const string names = "SignatureNames";
        ClearBoardRows(names);
        Zone(names).gameObject.SetActive(true);
        canvasControls.PlaceRow(Zone(names));
        var catalog = DuelCatalog.Current;
        for (int slot = 0; slot < DuelDecks.MaxSignatures; slot++)
        {
            int id = SignatureAt(slot);
            var card = id == 0 ? null : catalog.AllCards.FirstOrDefault(c => c.id == id);
            string name = card == null ? BuilderText("empty_slot") : DuelNames.Card(card);
            string hint = card == null ? BuilderText("empty_slot_hint") : null;
            BuilderLabel("SignatureName" + slot, name, hint);
            Callback remove = null;
            if (card != null && !ReadOnlyDeck)
                remove = () => {
                    if (draft.ToggleSignature(id)) ShowBuilder(BuilderPage.Deck);
                };
            FixedButton(names, "ClearSignature" + slot, BuilderText("clear_ace"), remove,
                remove == null ? hint : BuilderText("clear_ace_hint", name));
        }

        int lineIndex = 0;
        foreach (string line in DeckBreakdownLines(draft.GetBreakdown()))
            FixedLabel(zone, "InfoLine" + lineIndex++, line);
    }

    private void SaveAndExit()
    {
        if (string.IsNullOrWhiteSpace(draft.Name) && (selectedDeck == null || !string.IsNullOrWhiteSpace(selectedDeck.customName)))
        {
            showingDeckInfo = true;
            ShowBuilder(BuilderPage.Deck, BuilderText("name_required"));
            ((RectTransform)Zone("InfoMenu")).anchoredPosition = Vector2.zero;
            deckNameInput.inputField.ActivateInputField();
            return;
        }
        PersistDeck(() => SaveBuilderDeck(selectedDeck, true));
    }

    private void PersistDeck(System.Action operation)
    {
        try { operation(); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            Debug.LogWarning("Deck preset write failed: " + ex.Message);
            if (CopyNameOpen) BuilderLabel("NameNotice", BuilderText("failed"), null);
            else ShowBuilder(builderPage, BuilderText("failed"));
        }
    }

    private void SaveBuilderDeck(DuelDecks.Entry original, bool exit)
    {
        string fileName = original?.fileName ?? DuelDecks.DeriveFileName(draft.Name, library ??= DuelDecks.List());
        selectedDeck = DuelDecks.Save(fileName, draft, original);
        if (CopyNameOpen) CloseCopyName();
        CommitOpeningLearning(draft, selectedDeck.key);
        InvalidateDeckList();
        ShowBuilder(exit ? BuilderPage.Library : BuilderPage.Deck, BuilderText(draft.Legal ? "saved" : "saved_draft"));
    }

    private static async void CommitOpeningLearning(DuelDecks.Draft saved, string key)
    {
        try { await EraDuelHost.CommitOpeningEditAsync(DuelCatalog.Current, saved, key); }
        catch (Exception ex) { Debug.LogWarning("Deck exploration could not be updated: " + ex.Message); }
    }

    private void DrawRelatedButton()
    {
        ClearBoardRows("RelatedAction");
        FixedButton("RelatedAction", "RelatedCards", BuilderText("related"), selectedCard == null ? null : () => {
            ResetBuilderSearch();
            relatedTo = selectedCard;
            ShowBuilder(BuilderPage.Deck);
        }, BuilderText("related_hint"));
    }

    private void ToggleDeckInfo()
    {
        showingDeckInfo = selectedCard == null || !showingDeckInfo;
        ShowBuilder(BuilderPage.Deck);
        if (showingDeckInfo) ((RectTransform)Zone("InfoMenu")).anchoredPosition = Vector2.zero;
    }

    private void DrawBuilderDeck()
    {
        if (selectedDeck != null)
            FixedButton("Header", "CopyDeck", BuilderText(ReadOnlyDeck ? "copy" : "duplicate"),
                OpenCopyName, BuilderText("copy_hint"));
        if (!ReadOnlyDeck)
        {
            FixedButton("Header", "SaveDeck", BuilderText("save_exit"), SaveAndExit, BuilderText("save_exit_hint"));
            DropZone("Main", DropIntoDeck);
            DropZone("Extra", DropIntoDeck);
            DropZone("Side", DropIntoSide);
            DropZone("Catalog", DropIntoCatalog);
        }
        if (showingDeckInfo) DrawBuilderInfo();
        if (draft.Main > 0)
            FixedButton("Header", "TestHand", BuilderText("probability"), SampleOpeningHand, BuilderText("probability_hint"));
        DrawRelatedButton();

        int spells = 0, traps = 0;
        foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c => draft.Count(c.id) > 0 || draft.SideCount(c.id) > 0)))
        {
            int count = draft.Count(card.id);
            if (card.type == "Spell Card") spells += count;
            if (card.type == "Trap Card") traps += count;
            for (int i = 0; i < count; ++i)
                DrawBuilderTile(card.recipe == null ? "Main" : "Extra", card, !ReadOnlyDeck);
            for (int i = 0; i < draft.SideCount(card.id); ++i)
                DrawBuilderTile("Side", card, !ReadOnlyDeck);
        }
        FixedLabel("MainTitle", "MainCount", BuilderText("main", draft.Main),
            BuilderText(draft.Ruleset == DuelDecks.Ruleset.NoRules ? "rules_none" : "rules"));
        FixedLabel("MainTitle", "MainStats", BuilderText("stats", draft.Main - spells - traps, spells, traps));
        FixedLabel("ExtraTitle", "ExtraCount", BuilderText("extra", draft.Extra));
        FixedLabel("ExtraTitle", "EditorNotice", builderNotice ?? BuilderText(ReadOnlyDeck ? "preset_hint" : "controls"));
        FixedLabel("SideTitle", "SideCount", BuilderText("side", draft.Side));
        FixedLabel("SideTitle", "DeckStatus", DeckStatus(draft.Issue));
        if (!ReadOnlyDeck && deckEdits.Count > 0)
            FixedAction("SideTitle", "UndoEdit", BuilderText("undo"), UndoDeckEdit, BuilderText("undo_hint"));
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

    private void DrawSampleCard(int index)
    {
        var card = sampleHand[index];
        void Inspect()
        {
            if (card.id == 0) return;
            showingDeckInfo = false;
            selectedCard = card;
            Preview(card);
        }
        void Select()
        {
            // Tab switches reuse the displayed tiles, so check the mode at click time.
            if (!showingCombo) { Inspect(); return; }
            sampleHand.RemoveAt(index);
            RefreshEditedHand();
        }
        Tile("Sample", card.id == 0 ? null : card,
            card.id == 0 ? BuilderText("hand_any") : DuelNames.Card(card), Select, Inspect);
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
        if (!cardZones.TryGetValue(HandPool, out var pool)) return;
        if (pool.gameObject.activeSelf) ((RectTransform)Zone("HandResults")).anchoredPosition = Vector2.zero;
        pool.gameObject.SetActive(false);
    }

    private void DrawHandPicker()
    {
        const string zone = "HandResults";
        var pool = Zone(HandPool);
        if (!pool.gameObject.activeSelf) ((RectTransform)Zone(zone)).anchoredPosition = Vector2.zero;
        ClearBoardRows(zone);
        FixedLabel(zone, "HandEdit", BuilderText("hand_edit", sampleHand.Count), BuilderText("hand_edit_hint"));
        FixedAction(zone, "HandClear", BuilderText("hand_clear"), sampleHand.Count == 0 ? (Callback)null : () => {
            sampleHand.Clear();
            RefreshEditedHand();
        }, BuilderText("hand_clear_hint"));
        FixedAction(zone, "HandAddAny", BuilderText("hand_add_any"), sampleHand.Count >= draft.Main ? (Callback)null :
            () => AddSample(AnyOpeningCard), BuilderText("hand_any_hint"));
        DrawDeckInput(ref handPickerInput, "HandPickerInput", "hand_filter", handPickerFilter, value => {
            handPickerFilter = value;
            if (showingCombo && builderPage == BuilderPage.Hand) DrawHandPool();
        });
        pool.gameObject.SetActive(true);
        canvasControls.PlaceRow(pool);
        DrawHandPool();
    }

    private void DrawHandPool()
    {
        string query = handPickerFilter.Trim();
        foreach (var card in SortBuilderCards(DuelCatalog.Current.AllCards.Where(c => draft.MainCopies(c.id) > 0)))
        {
            string name = DuelNames.Card(card);
            if (query.Length > 0 && name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                (card.name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                !card.id.ToString().Contains(query)) continue;
            int left = SampleRemaining(card.id);
            string caption = name + " " + BuilderText("hand_copies", left, draft.MainCopies(card.id));
            Tile(HandPool, card, caption, left > 0 && sampleHand.Count < draft.Main ?
                () => AddSample(card) : (Callback)null, () => { selectedCard = card; Preview(card); });
        }
        if (boardStrips.TryGetValue(HandPool, out var strip)) strip.Trim();
    }

    private void SampleOpeningHand()
    {
        ClearCalculator();
        if (builderPage != BuilderPage.Hand)
        {
            ((RectTransform)Zone("HandCalculator")).anchoredPosition = Vector2.zero;
            ((RectTransform)Zone("HandResults")).anchoredPosition = Vector2.zero;
        }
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
        ShowBuilder(BuilderPage.Hand);
    }

    private static string FilterLabel(CardFilter filter, string value) => filter switch
    {
        CardFilter.Series => DuelCatalog.Current.Fields.Label(value),
        CardFilter.Arrow => BuilderText("arrow_" + value),
        _ => BuilderValue(value)
    };

    private (bool editing, bool readOnly, bool owned, int left, int middle, int right) previewActions;

    private int SignatureAt(int slot) => slot < draft.Signatures.Count ? draft.Signatures[slot] : 0;

    private (bool, bool, bool, int, int, int) BuilderActions(Card card) =>
        (builderPage == BuilderPage.Deck, ReadOnlyDeck, draft.Count(card.id) > 0,
            SignatureAt(0), SignatureAt(1), SignatureAt(2));

    private void DrawBuilderDetails()
    {
        var card = previewCard;
        if (card == null) return;
        var details = (RectTransform)Zone("BuilderDetails");
        details.gameObject.SetActive(true);
        SetSlot("CardTitle", CardTitle(card, previewName));
        DrawCopyActions(card);
        SetSlot("CardTypeData", CardTypeData(card));
        SetSlot("CardStats", CardStats(card));
        SetSlot("CardActorName", previewActor?.FullName);
        SetSlot("CardDescription", Description(card));
        var fields = DuelCatalog.Current.Fields;
        var parents = fields.ParentCards(card.id);
        var children = fields.ChildCards(card.id);
        Links("MemberFields", "members_title", fields.Members(card.id));
        Links("ReferenceFields", "references_title", fields.References(card.id).Where(key =>
            !key.StartsWith("#", StringComparison.Ordinal) || !int.TryParse(key.Substring(1), out int id) ||
            (!children.Contains(id) && !parents.Contains(id))));
        Links("ExclusionFields", "exclusions_title", fields.Exclusions(card.id));
        Family("ParentCards", "parents_title", parents);
        Family("ChildCards", "children_title", children);
        DrawSignatureAction(card);
        details.anchoredPosition = Vector2.zero;

        void Family(string slot, string heading, IReadOnlyList<int> ids)
        {
            ClearBoardRows(slot);
            Zone(slot).gameObject.SetActive(ids.Count > 0);
            if (ids.Count == 0) return;
            FixedLabel(slot, slot + "Label", BuilderText(heading));
            foreach (int id in ids)
            {
                var relative = DuelCatalog.Current.Definition(id);
                string name = DuelNames.Card(relative);
                Row(slot, name, () => {
                    selectedCard = relative;
                    Preview(relative);
                }, BuilderText("preview_relative", name));
            }
        }

        void SetSlot(string slot, string value)
        {
            bool show = !string.IsNullOrWhiteSpace(value);
            Zone(slot).gameObject.SetActive(show);
            if (show) FixedLabel(slot, slot + "Label", value);
        }

        void Links(string slot, string heading, IEnumerable<string> keys)
        {
            ClearBoardRows(slot);
            var container = Zone(slot).gameObject;
            bool populated = false;
            foreach (var key in keys.OrderBy(fields.Label))
            {
                if (!populated)
                {
                    container.SetActive(true);
                    FixedLabel(slot, slot + "Label", BuilderText(heading));
                    populated = true;
                }
                string label = fields.Label(key);
                string link = BuilderText("field_link", label);
                if (builderPage != BuilderPage.Deck) Row(slot, link);
                else Row(slot, link, () => {
                    ToggleCardFilter(CardFilter.Series, key);
                }, BuilderText("field_hint", label));
            }
            if (!populated) container.SetActive(false);
        }
    }

    private void DrawCopyActions(Card card)
    {
        const string zone = "CardCopyActions";
        ClearBoardRows(zone);
        bool editable = builderPage == BuilderPage.Deck && !ReadOnlyDeck;
        Zone(zone).gameObject.SetActive(editable);
        if (!editable) return;
        string name = DuelNames.Card(card);
        FixedAction(zone, "AddCopy", BuilderText("copy_add"), () => ChangeDraft(card, DeckArea.Catalog, DeckArea.Active),
            BuilderText("copy_add_hint", name));
        FixedAction(zone, "RemoveCopy", BuilderText("copy_remove"), () => {
            if (draft.Count(card.id) > 0) ChangeDraft(card, DeckArea.Active, DeckArea.Catalog);
            else if (draft.SideCount(card.id) > 0) ChangeDraft(card, DeckArea.Side, DeckArea.Catalog);
        }, BuilderText("copy_remove_hint", name));
    }

    private void DrawSignatureAction(Card card)
    {
        const string zone = "CardSignature";
        previewActions = BuilderActions(card);
        ClearBoardRows(zone);
        ClearBoardRows("SignatureTitle");
        bool visible = previewActions.editing && !previewActions.readOnly && previewActions.owned;
        Zone(zone).gameObject.SetActive(visible);
        Zone("SignatureTitle").gameObject.SetActive(visible);
        if (!visible) return;
        FixedLabel("SignatureTitle", "SignatureTitleLabel", BuilderText("signature_title"), BuilderText("signature_hint"));
        string name = DuelNames.Card(card);
        for (int index = 0; index < SignatureButtons.Length; index++)
        {
            int slot = index;
            string label = slot.ToString();
            int previous = SignatureAt(slot);
            string hint = previous == card.id ? BuilderText("signature_slot_clear", label, name)
                : previous == 0 ? BuilderText("signature_slot_set", label, name)
                : BuilderText("signature_slot_replace", label, name,
                    DuelNames.Card(DuelCatalog.Current.AllCards.First(c => c.id == previous)));
            FixedButton(zone, SignatureButtons[slot], label, () => {
                if (draft.ToggleSignature(card.id, slot)) ShowBuilder(BuilderPage.Deck);
            }, hint, toggled: previous == card.id);
        }
    }

    private void DrawBuilderTile(string zone, Card card, bool editable)
    {
        bool catalog = zone == "Catalog";
        bool browsingLibrary = builderPage == BuilderPage.Library;
        string label = DuelNames.Card(card);
        var source = catalog ? DeckArea.Catalog : zone == "Side" ? DeckArea.Side : DeckArea.Active;
        int copies = catalog && draft != null ? draft.TotalCopies(card) : 0;
        void SelectCard()
        {
            if (catalog) CloseCardFilters();
            if (builderPage == BuilderPage.Hand) showingDeckInfo = false;
            if (showingDeckInfo && builderPage == BuilderPage.Deck)
            {
                showingDeckInfo = false;
                selectedCard = card;
                ShowBuilder(BuilderPage.Deck);
                return;
            }
            bool first = selectedCard == null;
            selectedCard = card;
            Preview(card);
            if (first && builderPage == BuilderPage.Deck) DrawRelatedButton();
        }
        Callback rightClick = null;
        string drag = null;
        System.Action<string> drop = null;
        if (editable)
        {
            if (!catalog) rightClick = () => ChangeDraft(card, source, DeckArea.Catalog);
            drag = source + ":" + card.id;
            if (catalog) drop = DropIntoCatalog;
            else if (source == DeckArea.Side) drop = DropIntoSide;
            else drop = DropIntoDeck;
        }
        if (catalog) rightClick = () => {
            CloseCardFilters();
            if (editable) ChangeDraft(card, DeckArea.Catalog, DeckArea.Active);
        };
        Tile(zone, card, label, browsingLibrary ? null : (Callback)SelectCard, rightClick, null, drag, drop,
            deckCopies: copies, copiesMaxed: copies > 0 && copies >= draft.CopyLimit(card));
    }

    private enum DeckArea { Catalog, Active, Side }
    private readonly Stack<Callback> deckEdits = new Stack<Callback>();

    private void DropIntoDeck(string payload) => DropBuilderCard(payload, DeckArea.Active);
    private void DropIntoSide(string payload) => DropBuilderCard(payload, DeckArea.Side);
    private void DropIntoCatalog(string payload) => DropBuilderCard(payload, DeckArea.Catalog);

    private void DropBuilderCard(string payload, DeckArea destination)
    {
        int split = payload?.IndexOf(':') ?? -1;
        if (split <= 0 || !Enum.TryParse(payload.Substring(0, split), out DeckArea source) ||
            !int.TryParse(payload.Substring(split + 1), out int id)) return;
        var card = DuelCatalog.Current.AllCards.FirstOrDefault(c => c.id == id);
        if (card != null) ChangeDraft(card, source, destination);
    }

    private bool TransferCard(Card card, DeckArea from, DeckArea to)
    {
        if (from == DeckArea.Catalog) return to == DeckArea.Side ? draft.AddSide(card) : draft.Add(card);
        if (to == DeckArea.Catalog) return from == DeckArea.Side ? draft.RemoveSide(card.id) : draft.Remove(card.id);
        return draft.Move(card, to == DeckArea.Side);
    }

    private void ChangeDraft(Card card, DeckArea from, DeckArea to)
    {
        if (builderPage != BuilderPage.Deck || ReadOnlyDeck || from == to) return;
        // Removing the last active copy also clears the ace slot and hand categories.
        int ace = -1;
        List<DeckProbability.Category> categories = null;
        if (from == DeckArea.Active && draft.Count(card.id) == 1)
        {
            for (int i = 0; i < draft.Signatures.Count; i++)
                if (draft.Signatures[i] == card.id) ace = i;
            categories = draft.Categories.Where(c => c.CardIds.Contains(card.id)).ToList();
        }
        if (!TransferCard(card, from, to))
        {
            if (from == DeckArea.Catalog)
                ShowBuilder(BuilderPage.Deck, BuilderText(DuelDecks.Deckable(card) ? "copy_limit" : "generated"));
            return;
        }
        deckEdits.Push(() => {
            if (to == DeckArea.Catalog) draft.RestoreRemovedCopy(card, from == DeckArea.Side);
            else if (!TransferCard(card, to, from)) return;
            if (ace >= 0 && SignatureAt(ace) == 0) draft.ToggleSignature(card.id, ace);
            if (categories != null)
                foreach (var category in categories)
                    if (draft.Categories.Contains(category) && !category.CardIds.Contains(card.id))
                        category.CardIds.Add(card.id);
        });
        ShowBuilder(BuilderPage.Deck);
    }

    private void UndoDeckEdit()
    {
        if (ReadOnlyDeck || deckEdits.Count == 0) return;
        deckEdits.Pop().Invoke();
        ShowBuilder(BuilderPage.Deck);
    }

    private void BuilderLabel(string zone, string text, string hint)
    {
        var label = Zone(zone).GetComponent<scr_HoverableText>();
        label.gameObject.SetActive(true);
        label.SetText(text);
        label.SetExternalTooltip(hint);
    }

    private void DrawBuilderCatalog()
    {
        BindBuilderSearch();
        BuilderLabel("SearchLabel", BuilderText("search_label"), BuilderText("search_hint"));
        FixedButton("Search", "Filters", BuilderText("filters", conditions.Count),
            ToggleCardFilters, BuilderText("filters_hint"));
        Callback clear = conditions.Count > 0 || relatedTo != null ? ClearCardFilters : (Callback)null;
        FixedButton("Search", "ClearSearch", BuilderText("clear"), clear, BuilderText("reset"));
        bool resetScroll = catalogDirty || cachedCatalog == null;
        if (resetScroll)
        {
            var catalog = DuelCatalog.Current;
            var matches = SearchableCards(catalog, MatchesBuilderText).Where(card =>
                (relatedTo == null || RelatedCards(card, relatedTo)) && MatchesCardFilters(card, catalog, conditions));
            cachedCatalog = SortBuilderCards(matches).ToList();
            catalogDirty = false;
        }
        var results = cachedCatalog;
        string count = BuilderText("result_count", results.Count);
        if (relatedTo != null) count = BuilderText("related_count", DuelNames.Card(relatedTo), count);
        else if (!string.IsNullOrEmpty(builderSearch)) count = BuilderText("query_count", builderSearch, count);
        BuilderLabel("SearchTitle", relatedTo == null ? BuilderText("search_title", results.Count)
            : BuilderText("related_title", DuelNames.Card(relatedTo)), count);
        BindBuilderGrid(results, !ReadOnlyDeck, resetScroll);
    }

    private static bool RelatedCards(Card card, Card other)
    {
        if (card.id == other.id) return false;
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
                if (!spellTrap) yield return card.race;
                break;
            case CardFilter.SpellTrap:
                if (spellTrap) yield return card.race;
                break;
            case CardFilter.Ability:
                if (card.tuner || HasTrait("Tuner")) yield return "Tuner";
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
