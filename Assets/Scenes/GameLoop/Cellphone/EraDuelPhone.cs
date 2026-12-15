using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public partial class scr_panel_Cellphone
{
    private enum DuelPage { Setup, PickDeck, PickActor, Match }
    private const string DefaultPlayerDeck = "Default/EraGoblin", DefaultOpponentDeck = "Default/EraDogmarra";
    private readonly string[] deckChoice = new string[2];
    private List<DuelDecks.Entry> duelLibrary;
    private bool debugHistory;
    private int logPage, refreshNumber, firstChoice;
    private bool DuelScreen => currentScreen == PhoneScreen.Duel || currentScreen == PhoneScreen.Practice;
    private readonly CardsDB[] decks = new CardsDB[2];
    private readonly List<CardsDB.CardInfo> duelCards = new List<CardsDB.CardInfo>();
    private DuelPage duelPage;
    private Character_Trainable duelPlayer;
    private EraDuelRoster duelRoster;
    private EraDuelHost duelHost;
    private int duelSeat;
    private const string PracticeRuleKey = "Duel.Practice.Ruleset";
    private const string PracticeBanKey = "Duel.Practice.Banlist";
    private DuelDecks.Ruleset duelRule;
    private string duelBan;
    private Character_Trainable duelOpponent;

    private void RegisterDuelApp()
    {
        if (!EraDuelHost.Available) return;
        registeredApps.Add(new PhoneAppDef
        {
            id = "duel",
            labelKey = "phone_app_duel",
            tooltipKey = "phone_app_duel_tooltip",
            icon = icon_OnlineDuels,
            onOpen = () => OpenDuelApp(PhoneScreen.Duel)
        });
        registeredApps.Add(new PhoneAppDef
        {
            id = "builder", labelKey = "phone_app_builder", tooltipKey = "phone_app_builder_tooltip",
            icon = icon_DeckEdit,
            onOpen = () => OpenScreen(PhoneScreen.Builder)
        });
        registeredApps.Add(new PhoneAppDef
        {
            id = "practice", labelKey = "phone_app_practice", tooltipKey = "phone_app_practice_tooltip",
            icon = icon_PracticeDuels,
            onOpen = () => OpenDuelApp(PhoneScreen.Practice)
        });
    }

    private void LoadSetupConfig(bool practice)
    {
        duelRule = practice && PlayerPrefs.GetInt(PracticeRuleKey) == (int)DuelDecks.Ruleset.NoRules
            ? DuelDecks.Ruleset.NoRules : DuelDecks.Ruleset.MasterRule;
        duelBan = DuelDecks.CampaignDefaultBanlist();
        if (practice) duelBan = DuelDecks.NormalizeBanlist(PlayerPrefs.GetString(PracticeBanKey, duelBan));
    }

    private void OpenDuelApp(PhoneScreen screen, string practiceDeck = null)
    {
        var campaign = scr_System_CampaignManager.current;
        if (duelPlayer != campaign.Player) LoadDuelSession(campaign.Player);
        if (campaign.ActiveDuel == null && duelHost == null)
        {
            duelPage = DuelPage.Setup;
            LoadSetupConfig(screen == PhoneScreen.Practice);
            deckChoice[0] = practiceDeck ?? campaign.LastPlayerDeckKey ?? DefaultPlayerDeck;
            deckChoice[1] = campaign.LastOpponentDeckKey ?? DefaultOpponentDeck;
            // Keep readable selections visible when switching rules so players can see why they fail.
            duelLibrary = DuelDecks.List(deckChoice[0], deckChoice[1]);
            bool restoreFirst = practiceDeck == null && deckChoice[0] != DefaultPlayerDeck && SelectedDeck(0) == null;
            bool restoreSecond = deckChoice[1] != DefaultOpponentDeck && SelectedDeck(1) == null;
            if (restoreFirst) deckChoice[0] = DefaultPlayerDeck;
            if (restoreSecond) deckChoice[1] = DefaultOpponentDeck;
            if (restoreFirst || restoreSecond) duelLibrary = null;
        }
        OpenScreen(screen);
    }

    private DuelDecks.Entry SelectedDeck(int seat)
    {
        duelLibrary ??= DuelDecks.List(deckChoice[0], deckChoice[1]);
        return duelLibrary.Find(d => d.loadError == null && d.key == deckChoice[seat]);
    }

    private static string DuelText(string key) => LocalizeDictionary.QueryThenParse("phone_duel_" + key);


    private void ShowDuelPage(DuelPage page)
    {
        if (duelPage == DuelPage.PickDeck && page == DuelPage.Setup && duelLibrary != library)
        {
            // A reload in the picker can change either side, even on cancel.
            libraryCards.Clear();
            duelLibrary = library;
        }
        duelPage = page;
        RefreshPhone();
    }

    private bool GoBackInDuel()
    {
        if (liveBoard && duelPage == DuelPage.Match && CancelBoardInput()) return true;
        if (duelPage == DuelPage.PickDeck && CloseLibraryFilters()) return true;
        switch (duelPage)
        {
            case DuelPage.PickActor:
            case DuelPage.PickDeck: ShowDuelPage(DuelPage.Setup); break;
            default: return false;
        }
        return true;
    }

    private void DetachDuel()
    {
        ClearBoardFocus();
        if (duelHost != null) duelHost.Changed -= RefreshDuel;
        duelHost?.StopCombo();
        duelHost = null;
        boardSession = null;
    }

    private void RefreshDuel()
    {
        if (duelHost != null && duelHost.Finished && !duelHost.Busy) ReleaseDuelActors();
        if (DuelScreen && cardPage != null && cardPage.activeSelf)
        {
            if (liveBoard && duelPage == DuelPage.Match) RebuildDuel();
            else RefreshPhone();
        }
    }

    private void ReleaseDuelActors()
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || campaign.Player != duelPlayer || campaign.ActiveDuel?.roster != duelRoster) return;
        duelRoster?.Release(campaign.RemoveDuelActor);
        campaign.SetDuelHost(null);
    }

    private int comboSession;

    private void BeginComboExecution(EraDuelHost.ComboHint hint)
    {
        var host = duelHost;
        if (!liveBoard || host == null || runner == null || boardWindow == BoardWindow.Exit ||
            !host.StartCombo(hint)) return;
        ClearBoardFocus();
        runner.StartCoroutine(RunComboExecution(host, hint, ++comboSession));
    }

    private System.Collections.IEnumerator RunComboExecution(EraDuelHost host,
        EraDuelHost.ComboHint hint, int session)
    {
        // Allow the current step to render and the player to stop between commands.
        var delay = new WaitForSecondsRealtime(0.35f);
        while (session == comboSession && host.RunningCombo == hint)
        {
            yield return delay;
            if (session != comboSession || host.RunningCombo != hint) yield break;
            if (this == null || host != duelHost || duelPage != DuelPage.Match || !DuelScreen ||
                host.Save.practice != (currentScreen == PhoneScreen.Practice) || !liveBoard ||
                cardPage == null || !cardPage.activeSelf || duelPlayer != scr_System_CampaignManager.current.Player)
            {
                host.StopCombo();
                yield break;
            }
            if (boardWindow != BoardWindow.Exit && !scr_UpdateHandler.current.Lock)
                host.StepCombo();
        }
    }

    private System.Collections.IEnumerator RunOpponent(int refresh, EraDuelHost host)
    {
        yield return null;
        while (refresh == refreshNumber && host == duelHost && currentScreen == PhoneScreen.Practice &&
            duelPage == DuelPage.Match && cardPage != null && cardPage.activeSelf && duelPlayer == scr_System_CampaignManager.current.Player)
        {
            if (boardWindow != BoardWindow.Exit && !scr_UpdateHandler.current.Lock)
            {
                if (host.PreparingPracticePlan()) { yield return null; continue; }
                host.StepBot();
                yield break;
            }
            yield return null;
        }
    }

    private void PracticeWith(string deckKey) => OpenDuelApp(PhoneScreen.Practice, deckKey);

    private void LoadDuelSession(Character_Trainable player)
    {
        // Keep the live host while the phone is closed or an event takes focus.
        // RefIDs are campaign-local, so never reuse a roster after loading another player.
        if (duelPlayer != player)
        {
            DetachDuel();
            duelPlayer = player;
            duelHost = scr_System_CampaignManager.current.ActiveDuelHost;
            duelRoster = duelHost?.Save.roster ?? new EraDuelRoster();
            duelRoster.Configure(DuelCatalog.Current.AllCards);
            firstChoice = 0;
            duelPage = DuelPage.Setup;
            duelOpponent = null;
            debugHistory = false;
            deckChoice[0] = DefaultPlayerDeck;
            deckChoice[1] = DefaultOpponentDeck;
            duelLibrary = null;
            decks[0] = decks[1] = null;
            if (duelHost != null)
            {
                var saved = duelHost.Save;
                string Key(string name) => name.Contains("/") ? name : "Default/" + name;
                if (!string.IsNullOrEmpty(saved.firstModule)) deckChoice[0] = Key(saved.firstModule);
                if (!string.IsNullOrEmpty(saved.secondModule)) deckChoice[1] = Key(saved.secondModule);
                firstChoice = saved.firstSeat;
                duelRule = saved.ruleset;
                duelBan = DuelDecks.NormalizeBanlist(saved.banlist);

                duelHost.Changed += RefreshDuel;
                duelPage = DuelPage.Match;
            }
        }
    }

    private void RefreshSetupPage()
    {
        ClearDeckPickerRows();
        foreach (string group in new[] { "Header", "Menu", "PickerHeader", "Settings", "Player0", "Player1", "Seat0", "Seat1" })
            ClearBoardRows(group);
        Zone("MenuPane").gameObject.SetActive(false);
        RebuildDuel();
    }

    private bool CanOppose(Character_Trainable actor) =>
        actor != null && !actor.isTemporaryActor && actor.RefID != duelPlayer.RefID;

    private Character_Trainable SelectedOpponent()
    {
        if (!CanOppose(duelOpponent) || !ReferenceEquals(cardCampaign.FindInstanceByID(duelOpponent.RefID), duelOpponent))
            duelOpponent = null;
        return duelOpponent;
    }

    private bool customDeckTab;

    private static string DuelDeckSection(DuelDecks.Entry deck, string section)
    {
        int count = deck == null ? 0 : section == "main" ? deck.main : section == "extra" ? deck.extra : deck.side;
        string line = BuilderText(section, count);
        if (count == 0) return line;
        var details = section == "side" ? deck.sideDetails : deck.details;
        void Add(string key, int copies)
        {
            if (copies > 0) line = BuilderText("filter", line, BuilderText("compact_" + key, copies));
        }
        if (section != "extra")
        {
            Add("monsters", details.Monsters);
            Add("spells", details.Spells);
            Add("traps", details.Traps);
        }
        if (section != "main")
        {
            Add("fusion", details.Fusion);
            Add("synchro", details.Synchro);
            Add("xyz", details.Xyz);
            Add("link", details.Link);
            Add("other_extra", details.OtherExtra);
        }
        return line;
    }

    private void OpenDuelPicker(DuelPage page, int seat = 1)
    {
        duelSeat = seat;
        duelPage = page;
        if (page == DuelPage.PickDeck)
        {
            library ??= DuelDecks.ListForPicker();
            customDeckTab = library.Exists(deck => deck.custom);
        }
        DrawDuelPicker();
    }

    private void DrawPickerHeader(string title, bool pickingDeck)
    {
        Zone("PickerOverlay").gameObject.SetActive(true);
        Zone("DeckTools").gameObject.SetActive(pickingDeck);
        Zone("LibraryFilterOverlay").gameObject.SetActive(false);
        ClearBoardRows("PickerHeader");
        Zone("PickerHeader").gameObject.SetActive(!pickingDeck);
        Zone("DeckSidebar").gameObject.SetActive(pickingDeck);
        Zone("DeckTabs").gameObject.SetActive(pickingDeck);
        if (pickingDeck)
        {
            void Label(string zone, string key)
            {
                ClearBoardRows(zone);
                Row(zone, DuelText(key));
            }
            Label("DeckPrefix", "pick_prefix");
            Label("DeckSuffix", "pick_suffix");
            Label("SignatureTitle", "signatures_title");
            Label("LibraryDetailsTitle", "details_title");
        }
        else Row("PickerHeader", title);
        FixedButton("PickerHeader", "SetupDone", DuelText("close"), GoBack,
            LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"));
    }

    private void ResetPickerScroll(string zone)
    {
        var content = (RectTransform)Zone(zone);
        // Follow the builder grid's reset pattern because ScrollRect is shadowed.
        var scroll = content.parent.GetComponent<UnityEngine.EventSystems.IScrollHandler>() as Behaviour;
        if (scroll != null && scroll.isActiveAndEnabled)
        {
            scroll.enabled = false;
            scroll.enabled = true;
        }
        content.anchoredPosition = Vector2.zero;
    }

    private void DrawDuelPicker()
    {
        bool pickingDeck = duelPage == DuelPage.PickDeck;
        DrawPickerHeader(pickingDeck ? null : DuelText("choose_opponent"), pickingDeck);
        if (pickingDeck)
        {
            DrawDuelDeckRows();
            DrawLibraryFilters();
            return;
        }

        ClearBoardRows("Menu");
        ResetPickerScroll("Menu");
        var actors = new List<Character_Trainable>(cardCampaign.AllCharacters);
        actors.RemoveAll(actor => !CanOppose(actor));
        actors.Sort((a, b) => a.RefID.CompareTo(b.RefID));
        foreach (var actor in actors)
            Row("Menu", string.Format(DuelText("actor"), actor.FullName, actor.RefID), () => {
                duelOpponent = actor;
                ShowDuelPage(DuelPage.Setup);
            });
        if (actors.Count == 0) Row("Menu", DuelText("need_opponent"));
    }

    private readonly List<(CardPointer pointer, scr_SelectableText select, scr_HoverableText composition)>
        deckPickerRows = new List<(CardPointer, scr_SelectableText, scr_HoverableText)>();
    private DuelDecks.Entry pickerPreview;

    private void ClearDeckPickerRows()
    {
        foreach (var row in deckPickerRows)
        {
            if (!row.pointer.gameObject.activeSelf) break;
            row.pointer.hover = null;
            ((DuelButton)row.select.Validator).Bind(null, null);
            row.pointer.gameObject.SetActive(false);
        }
        pickerPreview = null;
    }

    private void PreviewPickerDeck(DuelDecks.Entry deck)
    {
        if (deck != null && pickerPreview == deck) return;
        pickerPreview = deck;
        artwork.BeginPickerPreview();
        DrawSignaturePreview(deck?.signatures);
        artwork.Trim();
        ClearBoardRows("LibraryDetails");
        ResetPickerScroll("LibraryDetails");
        if (deck == null) return;
        if (deck.loadError != null)
        {
            Row("LibraryDetails", deck.name);
            Row("LibraryDetails", string.Format(DuelText("load_error"), deck.loadError));
            return;
        }
        DrawDeckDetails(deck);
    }

    private void BindDeckPickerRow(int index, DuelDecks.Entry entry)
    {
        if (index == deckPickerRows.Count)
        {
            var root = Instantiate(CardPrefab("DeckPickerEntry"), Zone("Menu"), false);
            var select = root.transform.Find("Select").GetComponent<scr_SelectableText>();
            var composition = root.transform.Find("Composition").GetComponent<scr_HoverableText>();
            RegisterDynamicButton(select, new DuelButton(this, null, null), pageButtons);
            select.Hover.UseButtonBounds = true;
            select.isButtonToggle = true;
            deckPickerRows.Add((root.AddComponent<CardPointer>(), select, composition));
        }
        var row = deckPickerRows[index];
        row.pointer.gameObject.SetActive(true);
        row.pointer.hover = () => PreviewPickerDeck(entry);
        bool playable = entry.Playable(duelRule, duelBan);
        string hint = entry.loadError == null ? DeckTooltip(entry, status: DuelDeckStatus(entry)) : string.Format(DuelText("load_error"), entry.loadError);
        System.Action choose = null;
        if (playable)
            choose = () => {
                deckChoice[duelSeat] = entry.key;
                ShowDuelPage(DuelPage.Setup);
            };
        ((DuelButton)row.select.Validator).Bind(choose, hint);
        row.select.Toggle(true, playable && entry.key == deckChoice[duelSeat]);
        row.select.Validate();
        row.select.SetText(entry.name);
        row.composition.SetText(entry.loadError == null
            ? string.Format(DuelText("compact_summary"), entry.main, entry.extra, entry.side)
            : DuelText("unreadable_summary"));
        row.composition.SetColor(row.select.Text.color);
        row.composition.SetExternalTooltip(hint);
    }

    private void DrawDuelDeckRows()
    {
        void SelectTab(bool custom)
        {
            if (customDeckTab == custom) return;
            customDeckTab = custom;
            DrawDuelDeckRows();
        }
        FixedButton("DeckTabs", "CustomDecks", DuelText("custom"), () => SelectTab(true), toggled: customDeckTab);
        FixedButton("DeckTabs", "PresetDecks", DuelText("preset"), () => SelectTab(false), toggled: !customDeckTab);
        ClearBoardRows("Menu");
        ResetPickerScroll("Menu");
        ClearDeckPickerRows();
        DuelDecks.Entry preview = null;
        int count = 0;
        foreach (var entry in library)
        {
            if (entry.custom != customDeckTab || !MatchesLibraryDeck(entry)) continue;
            if (preview == null || entry.key == deckChoice[duelSeat]) preview = entry;
            BindDeckPickerRow(count++, entry);
        }
        if (count == 0) Row("Menu", DuelText("no_decks"));
        PreviewPickerDeck(preview);
    }

    private void DrawSetupDeck(int seat, DuelDecks.Entry deck)
    {
        string main = "Main" + seat, extra = "Extra" + seat, side = "Side" + seat;
        void Section(string name, string label)
        {
            ClearBoardRows(name);
            Row(name, DuelDeckSection(deck, label));
        }
        Section("MainTitle" + seat, "main");
        Section("ExtraTitle" + seat, "extra");
        Section("SideTitle" + seat, "side");
        if (deck != null)
            foreach (var (card, reserve) in DeckPreviewCards(deck))
                Tile(reserve ? side : card.recipe == null ? main : extra, card, null);
        foreach (var zone in new[] { main, extra, side })
            if (boardStrips.TryGetValue(zone, out var strip)) strip.Trim();

        FixedButton("Player" + seat, "SelectDeck" + seat,
            string.Format(DuelText("deck_button"), deck?.name ?? DuelText("unbound")),
            () => OpenDuelPicker(DuelPage.PickDeck, seat), deck == null ? null : DeckTooltip(deck, status: DuelDeckStatus(deck)));
    }

    private string DuelDeckStatus(DuelDecks.Entry deck)
    {
        var issue = deck.IssueFor(duelRule);
        if (issue != DuelDecks.DeckIssue.None || deck.MatchesBanlist(duelBan)) return DeckStatus(issue);
        return string.Format(DuelText("ban_mismatch"), BanlistLabel(duelBan));
    }

    // Defer reading the entire library until the dropdown gets keyboard or pointer focus.
    private sealed class BanlistFocus : MonoBehaviour, ISelectHandler, IPointerDownHandler
    {
        public System.Action populate;
        public void OnSelect(BaseEventData data) => populate();
        public void OnPointerDown(PointerEventData data) => populate();
    }

    private void DrawDuelConfig(bool practice)
    {
        if (rulesetDropdown == null)
        {
            rulesetDropdown = Zone("RulesetDropdown").GetComponent<TMP_Dropdown>();
            banlistDropdown = Zone("BanlistDropdown").GetComponent<TMP_Dropdown>();
            rulesetDropdown.onValueChanged.AddListener(index =>
                ChangePracticeConfig((DuelDecks.Ruleset)index, duelBan));
            banlistDropdown.onValueChanged.AddListener(index =>
                ChangePracticeConfig(duelRule, builderBanlists[index]));
            banlistDropdown.gameObject.AddComponent<BanlistFocus>().populate = () =>
            {
                if (!banlistDropdown.interactable || library != null) return;
                library = DuelDecks.ListForPicker();
                SetBanlistOptions(duelBan, library);
            };
        }
        ClearBoardRows("DuelRuleLabel");
        ClearBoardRows("DuelBanLabel");
        Row("DuelRuleLabel", BuilderText("library_rules"), null, DuelText("rules_hint"));
        Row("DuelBanLabel", BuilderText("library_banlist"), null, DuelText("ban_hint"));
        rulesetDropdown.gameObject.SetActive(true);
        banlistDropdown.gameObject.SetActive(true);
        rulesetDropdown.interactable = banlistDropdown.interactable = practice;
        SetRuleOptions(duelRule);
        SetBanlistOptions(duelBan, library);
    }

    private void ChangePracticeConfig(DuelDecks.Ruleset rule, string ban)
    {
        if (currentScreen != PhoneScreen.Practice || duelPage != DuelPage.Setup) return;
        duelRule = rule;
        duelBan = ban;
        PlayerPrefs.SetInt(PracticeRuleKey, (int)rule);
        PlayerPrefs.SetString(PracticeBanKey, ban);
        PlayerPrefs.Save();
        RefreshSetupPage();
    }

    private void DrawFirstTurn(bool practice)
    {
        FixedButton("Settings", "FirstTurn", DuelText(practice && firstChoice == 1 ? "cpu" : "first" + firstChoice),
            () => { firstChoice = (firstChoice + 1) % 3; DrawFirstTurn(practice); });
    }

    // Use the same selected identities for the tooltip and actual assignment.
    // Generated tokens and spells belong to the active archetypes, never the Side Deck.
    private void CollectDuelCards(DuelDecks.Entry first, DuelDecks.Entry second)
    {
        duelCards.Clear();
        var seen = new HashSet<int>();
        var active = new HashSet<int>();
        var archetypes = new HashSet<string>();
        foreach (var deck in new[] { first, second })
        {
            active.Clear();
            archetypes.Clear();
            foreach (var (card, side) in DeckPreviewCards(deck))
            {
                if (side) continue;
                active.Add(card.id);
                archetypes.Add(card.archetype);
            }
            // Preserve player-first catalog order when several cards share a character.
            foreach (var card in DuelCatalog.Current.AllCards)
            {
                bool generated = (card.type == "Token" && card.tags?.Contains("E.R.A") == true && archetypes.Contains(card.archetype)) ||
                    (card.id >= 79840 && card.id <= 79848 && archetypes.Contains("狂逝の機械"));
                if ((active.Contains(card.id) || generated) && seen.Add(card.id)) duelCards.Add(card);
            }
        }
    }

    private void DrawSetup(bool practice, DuelDecks.Entry first, DuelDecks.Entry second, bool dark)
    {
        var opponent = practice ? null : SelectedOpponent();
        Row("Seat0", duelPlayer.FullName);
        Row("Seat1", practice ? DuelText("bot") : opponent?.FullName ?? DuelText("choose_opponent"));
        artwork.BeginPage();
        DrawSetupDeck(0, first);
        DrawSetupDeck(1, second);
        artwork.KeepSetupCards();
        artwork.Trim();
        if (!practice)
            FixedButton("Settings", "SelectDuelist1", opponent == null ? DuelText("choose_opponent") :
                string.Format(DuelText("opponent"), opponent.FullName), () => OpenDuelPicker(DuelPage.PickActor));
        DrawDuelConfig(practice);
        DrawFirstTurn(practice);
        bool ready = first?.Playable(duelRule, duelBan) == true && second?.Playable(duelRule, duelBan) == true;
        var hints = new List<string> { DuelText(practice ? "practice_start_hint" : "start_hint") };
        if (!ready)
        {
            hints.Add(DuelText("need_deck"));
            foreach (var deck in new[] { first, second })
                if (deck != null && !deck.Playable(duelRule, duelBan))
                    hints.Add(deck.name + " · " + DuelDeckStatus(deck));
        }
        if (!practice && opponent == null) hints.Add(DuelText("need_opponent"));
        if (dark) hints.Add(DuelText("reflect_hint"));
        hints.Add(string.Format(DuelText("auto_player"), duelPlayer.FullName));
        if (ready)
        {
            CollectDuelCards(first, second);
            var existing = new List<string>();
            var created = new List<string>();
            foreach (var (card, name, temporary) in duelRoster.PreviewAssignments(duelCards))
            {
                string title = DuelNames.Card(card);
                (temporary ? created : existing).Add(temporary && title == name ? name :
                    string.Format(DuelText("assignment"), title, name));
            }
            if (existing.Count != 0)
            {
                hints.Add(DuelText("auto_actor"));
                hints.AddRange(existing);
            }
            if (created.Count != 0)
            {
                hints.Add(DuelText("auto_temporary"));
                hints.AddRange(created);
            }
        }
        System.Action start = null;
        if (ready && (practice || opponent != null))
            start = () => PrepareDuel(first, second, practice, dark);
        FixedButton("Settings", "StartDuel", DuelText("start"), start, string.Join("\n", hints));
    }

    private void RebuildDuel()
    {
        refreshNumber++;
        bool practice = currentScreen == PhoneScreen.Practice;
        var active = duelHost?.Save ?? scr_System_CampaignManager.current.ActiveDuel;
        bool blocked = active != null && active.practice != practice;
        DuelDecks.Entry first = null, second = null;
        bool dark = false;
        if (!liveBoard)
        {
            Zone("Setup").gameObject.SetActive(!blocked);
            Zone("PickerOverlay").gameObject.SetActive(false);
            if (!blocked)
            {
                first = SelectedDeck(0);
                second = SelectedDeck(1);
                dark = (first?.hasEraCards == true && first.Playable(duelRule, duelBan)) ||
                       (second?.hasEraCards == true && second.Playable(duelRule, duelBan));
            }
            Row("Header", dark ? DuelText(practice ? "dark_practice_title" : "dark_title")
                : LocalizeDictionary.QueryThenParse(practice ? "phone_app_practice" : "phone_app_duel"));
        }
        if (blocked)
        {
            DrawPickerHeader(LocalizeDictionary.QueryThenParse(practice ? "phone_app_practice" : "phone_app_duel"), false);
            FixedButton("Menu", "AlreadyActive", DuelText("already"),
                () => OpenDuelApp(active.practice ? PhoneScreen.Practice : PhoneScreen.Duel));
            return;
        }
        switch (duelPage)
        {
            case DuelPage.Setup:
            case DuelPage.PickDeck:
            case DuelPage.PickActor:
                DrawSetup(practice, first, second, dark);
                if (duelPage != DuelPage.Setup) DrawDuelPicker();
                break;
            case DuelPage.Match:
                DrawBoard();
                RefreshCalculator();
                ClearBoardRows("Footer");
                FixedButton("Footer", "MatchBack", LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"), GoBack);
                FixedButton("Footer", "DebugHistory", DuelText(debugHistory ? "hide_debug" : "debug"), () =>
                    { debugHistory = !debugHistory; logPage = 0; RebuildDuel(); });
                DrawHistory();
                if (duelHost.Busy) Row("Footer", DuelText("waiting"));
                else if (duelHost.Finished) FixedButton("Footer", "MatchDone", DuelText("done"), EndDuel);
                else
                {
                    FixedButton("Footer", "Leave", DuelText("leave"), () => {
                        ClearBoardFocus();
                        boardWindow = BoardWindow.Exit;
                        DrawBoard();
                    });
                    if (practice) runner.StartCoroutine(RunOpponent(refreshNumber, duelHost));
                }
                break;
        }
    }

    private void DrawHistory()
    {
        if (historyCount == duelHost.Save.log.Count && historyPage == logPage && historyDebug == debugHistory)
            return;
        historyCount = duelHost.Save.log.Count;
        historyPage = logPage;
        historyDebug = debugHistory;
        ClearBoardRows("History");
        ((RectTransform)Zone("History")).anchoredPosition = Vector2.zero;
        Row("History", DuelText("log"));
        if (logPage > 0) FixedButton("History", "Newer", DuelText("newer"), () => { logPage--; DrawHistory(); });
        int n = 0;
        foreach (string line in duelHost.History(debugHistory))
        {
            if (n++ < logPage * 30) continue;
            if (n > (logPage + 1) * 30)
            {
                FixedButton("History", "Older", DuelText("older"), () => { logPage++; DrawHistory(); });
                break;
            }
            Row("History", line);
        }
    }

    private void EndDuel()
    {
        if (duelHost?.Busy == true) return;
        ReleaseDuelActors();
        DetachDuel();
        duelLibrary = null;
        decks[0] = decks[1] = null;
        duelRoster = new EraDuelRoster();
        duelRoster.Configure(DuelCatalog.Current.AllCards);
        LoadSetupConfig(currentScreen == PhoneScreen.Practice);
        ShowDuelPage(DuelPage.Setup);
    }

    private void PrepareDuel(DuelDecks.Entry first, DuelDecks.Entry second, bool practice, bool dark)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign.ActiveDuel != null) return;
        var opponent = practice ? null : SelectedOpponent();
        duelLibrary = DuelDecks.List(deckChoice[0], deckChoice[1]);
        if (!first.Playable(duelRule, duelBan) || !second.Playable(duelRule, duelBan) ||
            SelectedDeck(0)?.json != first.json || SelectedDeck(1)?.json != second.json ||
            (!practice && opponent == null))
        {
            library = null;
            libraryCards.Clear();
            ShowDuelPage(DuelPage.Setup);
            return;
        }
        string firstJson = first.MatchJson(duelRule), secondJson = second.MatchJson(duelRule);
        decks[0] = DuelCatalog.Current.FromJson(firstJson);
        decks[1] = DuelCatalog.Current.FromJson(secondJson);
        duelRoster.BindDuelist(0, duelPlayer.RefID);
        duelRoster.BindDuelist(1, opponent?.RefID ?? -1);
        try
        {
            duelRoster.Prepare(duelCards, EraDuelActors.FindProjection, EraDuelActors.CreateTemporary);
            if (!dark) duelRoster.IsolatePractice(campaign.CreatePracticeCopy);
            duelHost = new EraDuelHost(decks[0], decks[1], duelRoster,
                deckChoice[0], deckChoice[1], practice, dark,
                firstChoice == 2 ? Random.Range(0, 2) : firstChoice,
                firstJson, secondJson, duelRule, duelBan);
            logPage = 0;
            campaign.SetDuelHost(duelHost);
            debugHistory = false;
        }
        catch
        {
            duelRoster.Release(campaign.RemoveDuelActor);
            throw;
        }
        duelHost.Changed += RefreshDuel;
        ShowDuelPage(DuelPage.Match);
    }

    private class DuelButton : ButtonValidator, I_ButtonClickable
    {
        private System.Action run;
        public void Bind(System.Action callback, string hint) { run = callback; tooltip = hint; }
        public void SetHint(string hint) => tooltip = hint;
        public DuelButton(scr_panel_Cellphone owner, System.Action run, string hint) : base(owner)
        {
            this.run = run;
            tooltip = hint;
        }
        public override bool IsButtonValid()
        {
            state = run == null ? ButtonValidator_States.Invalid : ButtonValidator_States.Valid;
            return run != null;
        }
        public void OnClickButton() => run?.Invoke();
        public override void Destroy() => run = null;
    }
}
