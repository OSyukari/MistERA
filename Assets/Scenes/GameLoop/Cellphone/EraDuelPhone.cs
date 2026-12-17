using System.Collections.Generic;
using System.Text.RegularExpressions;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using DuelPage = DuelSession.Page;

public abstract partial class scr_Menu_DuelCanvas
{
    private bool debugHistory;
    private const int HistoryPageSize = 30;
    private readonly List<DuelLogEntry> historyLines = new List<DuelLogEntry>(HistoryPageSize);
    private readonly List<HistoryBlock> historyBlocks = new List<HistoryBlock>();
    private int logPage, refreshNumber;
    private bool DuelScreen => !liveBuilder;
    private int duelSeat;

    // Forwarders to DuelSession.Current (shared by setup and board canvases).
    private static string[] deckChoice => Session.deckChoice;
    private static List<DuelDecks.Entry> duelLibrary { get => Session.duelLibrary; set => Session.duelLibrary = value; }
    private static int firstChoice { get => Session.firstChoice; set => Session.firstChoice = value; }
    private static CardsDB[] decks => Session.decks;
    private static List<CardsDB.CardInfo> duelCards => Session.duelCards;
    private static DuelPage duelPage { get => Session.duelPage; set => Session.duelPage = value; }
    private static Character_Trainable duelPlayer { get => Session.duelPlayer; set => Session.duelPlayer = value; }
    private static EraDuelRoster duelRoster { get => Session.duelRoster; set => Session.duelRoster = value; }
    private static EraDuelHost duelHost { get => Session.duelHost; set => Session.duelHost = value; }
    private static DuelDecks.Ruleset duelRule { get => Session.duelRule; set => Session.duelRule = value; }
    private static string duelBan { get => Session.duelBan; set => Session.duelBan = value; }
    private static Character_Trainable duelOpponent { get => Session.duelOpponent; set => Session.duelOpponent = value; }

    private static void LoadSetupConfig(bool practice) => Session.LoadSetupConfig(practice);
    private static void PrepareSession(Character_Trainable player, DuelSetupConfig config) => Session.PrepareSession(player, config);
    private static DuelDecks.Entry SelectedDeck(int seat) => Session.SelectedDeck(seat);

    private static string DuelText(string key) => LocalizeDictionary.QueryThenParse("phone_duel_" + key);

    // Chinese text can touch the seat label. Exclude identifiers such as MP1 and LP2000.
    private static readonly Regex DuelSeatPattern = new Regex(@"(?<![A-Za-z0-9_])P[12](?![A-Za-z0-9_])");

    private static string ColorDuelSeats(string text) =>
        string.IsNullOrEmpty(text) || text.IndexOf('P') < 0 ? text :
            DuelSeatPattern.Replace(text, match => DuelText(match.Value == "P1" ? "p1" : "p2"));

    private void ShowDuelPage(DuelPage page)
    {
        if (duelPage == DuelPage.PickDeck && page == DuelPage.Setup && duelLibrary != library)
        {
            // A reload in the picker can change either side, even on cancel.
            libraryCards.Clear();
            duelLibrary = library;
        }
        duelPage = page;
        Refresh();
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

    private static void DetachDuel() => Session.DetachDuel();

    // Each open duel canvas listens to the live host while it exists.
    private EraDuelHost listenedHost;

    private void ListenToHost()
    {
        if (listenedHost == duelHost) return;
        if (listenedHost != null) listenedHost.Changed -= RefreshDuel;
        listenedHost = duelHost;
        if (listenedHost != null) listenedHost.Changed += RefreshDuel;
    }

    private void RefreshDuel()
    {
        if (duelHost != null && duelHost.Finished && !duelHost.Busy) ReleaseDuelActors();
        if (DuelScreen && cardPage != null && cardPage.activeSelf)
        {
            if (liveBoard && duelPage == DuelPage.Match) RebuildDuel();
            else Refresh();
        }
    }

    private static void ReleaseDuelActors() => Session.ReleaseDuelActors();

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
                host.Save.practice != practice || !liveBoard ||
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
        while (refresh == refreshNumber && host == duelHost && DuelScreen && host.BotSeat &&
            host.Save.practice == practice &&
            duelPage == DuelPage.Match && cardPage != null && cardPage.activeSelf && duelPlayer == scr_System_CampaignManager.current.Player)
        {
            if (boardWindow != BoardWindow.Exit && !scr_UpdateHandler.current.Lock)
            {
                if (host.PollPracticeMove(Time.realtimeSinceStartupAsDouble)) { yield return null; continue; }
                yield break;
            }
            yield return null;
        }
    }

    private void PracticeWith(string deckKey) => OpenPractice(deckKey);

    private static void LoadDuelSession(Character_Trainable player) => Session.LoadDuelSession(player);

    private void RefreshSetupPage()
    {
        var setup = SetupCanvas;
        ClearDeckPickerRows();
        ClearRows(setup.headerPanel);
        ClearRows(setup.picker.menuContent);
        ClearRows(setup.picker.pickerHeader);
        ClearRows(setup.settings.settingsRoot);
        ClearRows(setup.seat0.playerRow);
        ClearRows(setup.seat1.playerRow);
        ClearRows(setup.seat0.seatNameRow);
        ClearRows(setup.seat1.seatNameRow);
        setup.picker.menuPane.gameObject.SetActive(false);
        RebuildDuel();
    }

    private bool CanOppose(Character_Trainable actor) => Session.CanOppose(actor);

    private Character_Trainable SelectedOpponent() => Session.SelectedOpponent(cardCampaign);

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
        var picker = SetupCanvas.picker;
        picker.overlayRoot.gameObject.SetActive(true);
        picker.deckTools.gameObject.SetActive(pickingDeck);
        picker.libraryFilters.overlayRoot.gameObject.SetActive(false);
        ClearRows(picker.pickerHeader);
        picker.pickerHeader.gameObject.SetActive(!pickingDeck);
        picker.deckSidebar.gameObject.SetActive(pickingDeck);
        picker.deckTabs.gameObject.SetActive(pickingDeck);
        if (pickingDeck)
        {
            void Label(RectTransform target, string key)
            {
                ClearRows(target);
                AddRow(target, DuelText(key));
            }
            Label(picker.deckPrefix, "pick_prefix");
            Label(picker.deckSuffix, "pick_suffix");
            Label(picker.signatureTitle, "signatures_title");
            Label(picker.libraryDetailsTitle, "details_title");
        }
        else AddRow(picker.pickerHeader, title);
        BindButton(picker.pickerHeader, picker.closeButton, DuelText("close"), GoBack,
            LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"));
    }

    private static void ResetDuelScroll(RectTransform content)
    {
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

        var picker = SetupCanvas.picker;
        ClearRows(picker.menuContent);
        picker.menuPane.gameObject.SetActive(true);
        ResetDuelScroll(picker.menuContent);
        var actors = new List<Character_Trainable>(cardCampaign.AllCharacters);
        actors.RemoveAll(actor => !CanOppose(actor));
        actors.Sort((a, b) => a.RefID.CompareTo(b.RefID));
        foreach (var actor in actors)
            AddRow(picker.menuContent, string.Format(DuelText("actor"), actor.FullName, actor.RefID), () => {
                duelOpponent = actor;
                ShowDuelPage(DuelPage.Setup);
            });
        if (actors.Count == 0) AddRow(picker.menuContent, DuelText("need_opponent"));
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
        var details = SetupCanvas.picker.libraryDetails;
        ClearRows(details);
        ResetDuelScroll(details);
        if (deck == null) return;
        if (deck.loadError != null)
        {
            AddRow(details, deck.name);
            AddRow(details, string.Format(DuelText("load_error"), deck.loadError));
            return;
        }
        DrawDeckDetails(deck);
    }

    private void BindDeckPickerRow(int index, DuelDecks.Entry entry)
    {
        var menu = SetupCanvas.picker.menuContent;
        SetupCanvas.picker.menuPane.gameObject.SetActive(true);
        if (index == deckPickerRows.Count)
        {
            var root = Instantiate(CardPrefab("DeckPickerEntry"), menu, false);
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
        var picker = SetupCanvas.picker;
        BindButton(picker.deckTabs, picker.customDecksButton, DuelText("custom"), () => SelectTab(true), toggled: customDeckTab);
        BindButton(picker.deckTabs, picker.presetDecksButton, DuelText("preset"), () => SelectTab(false), toggled: !customDeckTab);
        ClearRows(picker.menuContent);
        picker.menuPane.gameObject.SetActive(true);
        ResetDuelScroll(picker.menuContent);
        ClearDeckPickerRows();
        DuelDecks.Entry preview = null;
        int count = 0;
        foreach (var entry in library)
        {
            if (entry.custom != customDeckTab || !MatchesLibraryDeck(entry)) continue;
            if (preview == null || entry.key == deckChoice[duelSeat]) preview = entry;
            BindDeckPickerRow(count++, entry);
        }
        if (count == 0) AddRow(picker.menuContent, DuelText("no_decks"));
        PreviewPickerDeck(preview);
    }

    private void DrawSetupDeck(int seatIndex, DuelDecks.Entry deck)
    {
        var seat = SetupCanvas.Seat(seatIndex);
        void Section(RectTransform titleRow, string label)
        {
            ClearRows(titleRow);
            AddRow(titleRow, DuelDeckSection(deck, label));
        }
        Section(seat.mainTitleRow, "main");
        Section(seat.extraTitleRow, "extra");
        Section(seat.sideTitleRow, "side");
        if (deck != null)
            foreach (var (card, reserve, art) in DeckPreviewCards(deck))
                Tile(reserve ? seat.sideCards : card.recipe == null ? seat.mainCards : seat.extraCards, card, null, readArt: () => art);
        TrimStrip(seat.mainCards);
        TrimStrip(seat.extraCards);
        TrimStrip(seat.sideCards);

        BindButton(seat.playerRow, seat.selectDeckButton,
            string.Format(DuelText("deck_button"), deck?.name ?? DuelText("unbound")),
            () => OpenDuelPicker(DuelPage.PickDeck, seatIndex), deck == null ? null : DeckTooltip(deck, status: DuelDeckStatus(deck)));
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

    private void DrawDuelConfig()
    {
        var settings = SetupCanvas.settings;
        if (rulesetDropdown == null)
        {
            rulesetDropdown = settings.rulesSelect;
            banlistDropdown = settings.banlistSelect;
            rulesetDropdown.onValueChanged.AddListener(index =>
                ChangeDuelConfig((DuelDecks.Ruleset)index, duelBan));
            banlistDropdown.onValueChanged.AddListener(index =>
                ChangeDuelConfig(duelRule, builderBanlists[index]));
            banlistDropdown.gameObject.AddComponent<BanlistFocus>().populate = () =>
            {
                if (!banlistDropdown.interactable || library != null) return;
                library = DuelDecks.ListForPicker();
                SetBanlistOptions(duelBan, library);
            };
        }
        ClearRows(settings.ruleLabelRow);
        ClearRows(settings.banLabelRow);
        AddRow(settings.ruleLabelRow, BuilderText("library_rules"), null, DuelText("rules_hint"));
        AddRow(settings.banLabelRow, BuilderText("library_banlist"), null, DuelText("ban_hint"));
        rulesetDropdown.gameObject.SetActive(true);
        banlistDropdown.gameObject.SetActive(true);
        rulesetDropdown.interactable = banlistDropdown.interactable = true;
        SetRuleOptions(duelRule);
        SetBanlistOptions(duelBan, library);
    }

    private void ChangeDuelConfig(DuelDecks.Ruleset rule, string ban)
    {
        if (!DuelScreen || duelPage != DuelPage.Setup) return;
        Session.SaveSetupConfig(practice, rule, ban);
        RefreshSetupPage();
    }

    private void DrawFirstTurn(bool practice)
    {
        // Name the duelist who goes first; keep the seat label until an opponent is picked.
        var first = firstChoice == 0 ? duelPlayer : firstChoice == 1 && !practice ? SelectedOpponent() : null;
        string label = first != null ? string.Format(DuelText("first_named"), first.FullName)
            : DuelText(practice && firstChoice == 1 ? "cpu" : "first" + firstChoice);
        BindButton(SetupCanvas.settings.settingsRoot, SetupCanvas.settings.firstTurnButton, label,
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
            foreach (var (card, side, _) in DeckPreviewCards(deck))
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
        var setup = SetupCanvas;
        var opponent = practice ? null : SelectedOpponent();
        AddRow(setup.seat0.seatNameRow, duelPlayer.FullName);
        AddRow(setup.seat1.seatNameRow, practice ? DuelText("bot") : opponent?.FullName ?? DuelText("choose_opponent"));
        artwork.BeginPage();
        DrawSetupDeck(0, first);
        DrawSetupDeck(1, second);
        artwork.KeepSetupCards();
        artwork.Trim();
        if (!practice)
            BindButton(setup.settings.settingsRoot, setup.settings.selectDuelistButton,
                opponent == null ? DuelText("choose_opponent") : string.Format(DuelText("opponent"), opponent.FullName),
                () => OpenDuelPicker(DuelPage.PickActor));
        else
            DrawPracticeBotLevel();     // practice has no opponent to pick: the same button picks the CPU strength
        DrawDuelConfig();
        DrawFirstTurn(practice);
        bool ready = first?.Playable(duelRule, duelBan) == true && second?.Playable(duelRule, duelBan) == true;
        // No hot seat for now: every duel plays against the bot, so both use the practice hint.
        var hints = new List<string> { DuelText("practice_start_hint") };
        if (!ready)
        {
            hints.Add(DuelText("need_deck"));
            foreach (var deck in new[] { first, second })
                if (deck != null && !deck.Playable(duelRule, duelBan))
                    hints.Add(deck.name + " · " + DuelDeckStatus(deck));
        }
        if (!practice && opponent == null) hints.Add(DuelText("need_opponent"));
        if (dark) hints.Add(DuelText("reflect_hint"));
        if (ready)
        {
            var unsupported = new List<int>();
            bool useOcg = CanStartOcgDuel(first, second, unsupported);
            string hostLabel = DuelText(useOcg ? "host_ocg" : "host_legacy");
            AddRow(setup.headerPanel, hostLabel);
            hints.Add(hostLabel);
            if (!useOcg && unsupported.Count > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < Mathf.Min(unsupported.Count, 3); i++)
                    names.Add(DuelNames.Card(unsupported[i], unsupported[i].ToString(System.Globalization.CultureInfo.InvariantCulture)));
                if (unsupported.Count > 3) names.Add("+" + (unsupported.Count - 3));
                hints.Add(string.Format(DuelText("host_legacy_reason"), string.Join(", ", names)));
            }
        }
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
        BindButton(setup.settings.settingsRoot, setup.settings.startDuelButton, DuelText("start"), start, string.Join("\n", hints));
    }

    private void RebuildDuel()
    {
        refreshNumber++;
        var active = duelHost?.Save ?? scr_System_CampaignManager.current.ActiveDuel;
        var activeCore = active == null ? ocgHost ?? scr_System_CampaignManager.current.ActiveOcgDuelHost : null;
        bool activePractice = active != null ? active.practice : activeCore != null && activeCore.Practice;
        bool blocked = (active != null || activeCore != null) && activePractice != practice;
        DuelDecks.Entry first = null, second = null;
        bool dark = false;
        if (!liveBoard)
        {
            var setup = SetupCanvas;
            setup.setupPanel.gameObject.SetActive(!blocked);
            setup.picker.overlayRoot.gameObject.SetActive(false);
            if (!blocked)
            {
                first = SelectedDeck(0);
                second = SelectedDeck(1);
                dark = (first?.hasEraCards == true && first.Playable(duelRule, duelBan)) ||
                       (second?.hasEraCards == true && second.Playable(duelRule, duelBan));
            }
            AddRow(setup.headerPanel, dark ? DuelText(practice ? "dark_practice_title" : "dark_title")
                : LocalizeDictionary.QueryThenParse(practice ? "phone_app_practice" : "phone_app_duel"));
        }
        if (blocked)
        {
            DrawPickerHeader(LocalizeDictionary.QueryThenParse(practice ? "phone_app_practice" : "phone_app_duel"), false);
            SetupCanvas.picker.menuPane.gameObject.SetActive(true);
            BindButton(SetupCanvas.picker.menuContent, SetupCanvas.picker.alreadyActiveButton,
                DuelText("already"), () => SwitchDuelMode(activePractice));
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
                if (OcgMatch)
                {
                    DrawOcgMatch();
                    break;
                }
                DrawBoard();
                DrawMatchSidebar();
                var board = BoardCanvas;
                board.matchActionsRow.gameObject.SetActive(true);
                BindButton(board.matchActionsRow, board.matchBack, DuelText("step_away"), StepAwayFromDuel,
                    DuelText("step_away_hint"));
                if (duelHost.Busy)
                    BindButton(board.matchActionsRow, board.leave, DuelText("leave"), null, DuelText("waiting"));
                else if (duelHost.Finished)
                    BindButton(board.matchActionsRow, board.leave, DuelText("done"), EndDuel);
                else
                    BindButton(board.matchActionsRow, board.leave, DuelText("leave"), AskToSurrender, DuelText("leave_hint"));
                if (duelHost.BotSeat && !duelHost.Busy && !duelHost.Finished)
                    runner.StartCoroutine(RunOpponent(refreshNumber, duelHost));
                break;
        }
    }

    private void StepAwayFromDuel()
    {
        // Closing the page restores the room and retains the campaign's live duel.
        var sidePanel = opener != null ? opener.GetComponentInParent<scr_Panel_SexComTarget>(true) : null;
        Close();
        sidePanel?.ClosePhone();
    }

    private void AskToSurrender()
    {
        if (boardWindow != BoardWindow.Exit) beforeExit = boardWindow;
        boardWindow = BoardWindow.Exit;
        DrawBoard();
    }

    private void DrawMatchSidebar()
    {
        var col = BoardCanvas.historyColumn;
        col.rightColumnRoot.gameObject.SetActive(true);
        col.rightTabsRow.gameObject.SetActive(true);
        BindButton(col.rightTabsRow, col.historyTab, DuelText("log"), () => SelectTab(false),
            DuelText("log_hint"), toggled: !showingCombo);
        BindButton(col.rightTabsRow, col.calculatorTab, DuelText("calculator_tab"), () => SelectTab(true),
            DuelText("calculator_hint"), toggled: showingCombo);
        col.historyColumnRoot.gameObject.SetActive(!showingCombo);
        col.calculator.gameObject.SetActive(showingCombo);
        if (showingCombo || calculatorBound) RefreshCalculator();
        if (!showingCombo) DrawHistory();

        void SelectTab(bool calculator)
        {
            if (showingCombo == calculator) return;
            showingCombo = calculator;
            DrawMatchSidebar();
        }
    }

    private void ToggleDebugHistory()
    {
        debugHistory = !debugHistory;
        logPage = 0;
        DrawHistory();
    }

    // History is newest-first. Keep page zero at the live end and reverse only its visible rows.
    private static bool FillDuelHistoryPage(IEnumerable<DuelLogEntry> newestFirst, int page, List<DuelLogEntry> rows)
    {
        rows.Clear();
        int skip = page * HistoryPageSize;
        bool older = false;
        foreach (var line in newestFirst)
        {
            if (skip-- > 0) continue;
            if (rows.Count == HistoryPageSize)
            {
                older = true;
                break;
            }
            rows.Add(line);
        }
        rows.Reverse();
        return older;
    }

    private sealed class HistoryBlock
    {
        internal readonly Transform root;
        private readonly Transform actions;
        private readonly scr_HoverableText player;
        private readonly List<scr_HoverableText> lines = new List<scr_HoverableText>();
        private int used;

        internal HistoryBlock(Transform block)
        {
            root = block;
            player = block.Find("Player").GetComponent<scr_HoverableText>();
            actions = block.Find("Actions");
            lines.Add(actions.Find("Action").GetComponent<scr_HoverableText>());
        }

        internal void Begin(int seat)
        {
            root.gameObject.SetActive(true);
            player.gameObject.SetActive(seat != 0);
            if (seat != 0) player.SetText(DuelText(seat == 1 ? "p1" : "p2"));
            actions.gameObject.SetActive(true);
            for (int i = 0; i < used; i++) lines[i].gameObject.SetActive(false);
            used = 0;
        }

        internal void Append(DuelLogEntry entry, EraDuelHost host)
        {
            if (used == lines.Count)
                lines.Add(UnityEngine.Object.Instantiate(CardPrefab("CardText"), actions, false).GetComponent<scr_HoverableText>());
            var label = lines[used++];
            label.gameObject.SetActive(true);
            string prefix = entry.player == 1 ? "P1 · " : "P2 · ";
            label.SetText(ColorDuelSeats(entry.player != 0 && entry.text.StartsWith(prefix, System.StringComparison.Ordinal)
                ? entry.text.Substring(prefix.Length) : entry.text));
            label.SetExternalTooltip(entry.effectNumber > 0
                ? host.BoardEffectTooltip(entry.effectSlot, entry.effectNumber - 1) : null);
        }
    }

    private void DrawHistory()
    {
        var col = BoardCanvas.historyColumn;
        if (historyCount != duelHost.Save.log.Count) logPage = 0;
        if (historyCount == duelHost.Save.log.Count && historyPage == logPage && historyDebug == debugHistory)
            return;
        historyCount = duelHost.Save.log.Count;
        historyPage = logPage;
        historyDebug = debugHistory;
        col.historyHeaderRow.gameObject.SetActive(true);
        ClearRows(col.historyHeaderRow);
        BindButton(col.historyHeaderRow, col.debugHistoryButton, DuelText("debug"), ToggleDebugHistory,
            DuelText(debugHistory ? "hide_debug" : "debug"), toggled: debugHistory);
        ClearRows(col.historyContent);
        bool older = FillDuelHistoryPage(duelHost.HistoryEntries(debugHistory), logPage, historyLines);
        if (older) BindButton(col.historyContent, col.olderButton, DuelText("older"), () => { logPage++; DrawHistory(); });
        else col.olderButton.gameObject.SetActive(false);
        int used = 0;
        HistoryBlock block = null;
        foreach (var line in historyLines)
        {
            // A page may start in the middle of an action. Repeat the seat there.
            if (block == null || !line.continuation)
            {
                if (used == historyBlocks.Count)
                    historyBlocks.Add(new HistoryBlock(Instantiate(CardPrefab("DuelLogBlock"), col.historyContent, false).transform));
                block = historyBlocks[used++];
                PlaceDirectRow(block.root, col.newerButton.transform);
                block.Begin(line.player);
            }
            block.Append(line, duelHost);
        }
        for (int i = used; i < historyBlocks.Count; i++) historyBlocks[i].root.gameObject.SetActive(false);
        if (logPage > 0)
        {
            BindButton(col.historyContent, col.newerButton, DuelText("newer"), () => { logPage--; DrawHistory(); });
            col.newerButton.transform.SetAsLastSibling();
        }
        else col.newerButton.gameObject.SetActive(false);
        // History grows upward from a bottom pivot, even when the last row wraps.
        ResetDuelScroll(col.historyContent);
    }

    private void EndDuel()
    {
        if (duelHost?.Busy == true) return;
        ReleaseDuelActors();
        ClearBoardFocus();
        Session.EndOcgDuel();
        DetachDuel();
        duelLibrary = null;
        decks[0] = decks[1] = null;
        duelRoster = new EraDuelRoster();
        duelRoster.Configure(DuelCatalog.Current.AllCards);
        LoadSetupConfig(practice);
        ShowDuelPage(DuelPage.Setup);
    }

    private void PrepareDuel(DuelDecks.Entry first, DuelDecks.Entry second, bool practice, bool dark)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign.ActiveDuel != null || campaign.ActiveOcgDuelHost != null) return;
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
        if (CanStartOcgDuel(first, second))
        {
            CollectDuelCards(first, second);
            duelRoster.BindDuelist(0, duelPlayer.RefID);
            duelRoster.BindDuelist(1, opponent?.RefID ?? -1);
            try
            {
                duelRoster.Prepare(duelCards, EraDuelActors.Resident, EraDuelActors.CreateTemporary);
                if (practice && !dark) duelRoster.IsolatePractice(campaign.CreatePracticeCopy);
                foreach (var actor in duelRoster.CardActors()) campaign.WakeInReserve(actor);
                if (TryStartOcgDuel(first, second, practice, dark, opponent))
                {
                    logPage = 0;
                    debugHistory = false;
                    ShowDuelPage(DuelPage.Match);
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
        duelRoster.BindDuelist(0, duelPlayer.RefID);
        duelRoster.BindDuelist(1, opponent?.RefID ?? -1);
        try
        {
            duelRoster.Prepare(duelCards, EraDuelActors.Resident, EraDuelActors.CreateTemporary);
            if (!dark) duelRoster.IsolatePractice(campaign.CreatePracticeCopy);
            // Reserved characters play in place: awake for the duel, dormant again in ReleaseDuelActors.
            foreach (var actor in duelRoster.CardActors()) campaign.WakeInReserve(actor);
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
            foreach (var actor in duelRoster.CardActors()) campaign.ParkInReserve(actor);
            duelRoster.Release(campaign.RemoveDuelActor);
            throw;
        }
        ShowDuelPage(DuelPage.Match);
    }

    private class DuelButton : ButtonValidator, I_ButtonClickable
    {
        private System.Action run;
        public void Bind(System.Action callback, string hint) { run = callback; tooltip = hint; }
        public void SetHint(string hint) => tooltip = hint;
        public DuelButton(scr_Menu_DuelCanvas owner, System.Action run, string hint) : base(owner)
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
