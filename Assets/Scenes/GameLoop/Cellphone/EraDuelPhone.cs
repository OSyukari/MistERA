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
        if (duelPage != DuelPage.PickDeck) return false;
        ShowDuelPage(DuelPage.Setup);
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
        ClearLibraryRows();
        ClearRows(setup.headerPanel);
        ClearRows(setup.settings.settingsRoot);
        ClearRows(setup.seat0.playerRow);
        ClearRows(setup.seat1.playerRow);
        ClearRows(setup.seat0.seatNameRow);
        ClearRows(setup.seat1.seatNameRow);
        RebuildDuel();
    }

    private bool CanOppose(Character_Trainable actor) => Session.CanOppose(actor);

    private Character_Trainable SelectedOpponent() => Session.SelectedOpponent(cardCampaign);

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

    private void OpenDeckSelect(int seat)
    {
        duelSeat = seat;
        duelPage = DuelPage.PickDeck;
        library ??= DuelDecks.ListForPicker();
        // Open on the seat's current deck, else the first deck the filters allow.
        librarySelectionKey = deckChoice[seat];
        librarySelection = null;
        DrawDeckSelect();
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

    // Canvas_DuelSetup picks a seat's deck with prefab_deckSelect, the deck builder's library page.
    private void DrawDeckSelect()
    {
        var select = SetupCanvas.deckSelect;
        library ??= DuelDecks.ListForPicker();
        select.libraryPageRoot.gameObject.SetActive(true);
        BindButton(null, select.closeButton, DuelText("close"), GoBack,
            LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"));
        DrawLibraryFilters();
        RefreshLibrarySelection();
    }

    private void ReloadPickerLibrary()
    {
        InvalidateDeckList();
        library = DuelDecks.ListForPicker();
        RefreshLibrarySelection();
        DrawLibraryFilters();
    }

    // Like the builder's library: the seat's deck is toggled, and a click selects, previews and chooses another.
    // Decks that cannot play under the current rules stay disabled with their status in the tooltip.
    private void BindPickerDeckRow(scr_SelectableText select, Transform delete, DuelDecks.Entry entry)
    {
        bool playable = entry.Playable(duelRule, duelBan);
        string hint = entry.loadError == null ? DeckTooltip(entry, status: DuelDeckStatus(entry)) : string.Format(DuelText("load_error"), entry.loadError);
        BindLibraryButton(select, BuilderText(playable ? "ready" : "draft", DeckRowName(entry), entry.main, entry.extra, entry.side),
            playable ? () => SelectLibraryDeck(entry, select) : (System.Action)null, hint);
        bool chosen = playable && entry.key == deckChoice[duelSeat];
        select.Toggle(true, chosen);
        if (chosen) selectedDeckRow = select;
        delete.gameObject.SetActive(false);
    }

    private void DrawSetupDeck(int seatIndex, DuelDecks.Entry deck, bool blocked, bool random = false, bool online = false)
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

        void PickManual()
        {
            if (seatIndex == 1) Session.SetRandomDeck(false, practice);
            OpenDeckSelect(seatIndex);
        }
        BindButton(seat.playerRow, seat.selectDeckButton,
            string.Format(DuelText("deck_button"), deck?.name ?? DuelText("unbound")),
            blocked || online ? null : (System.Action)PickManual,
            blocked ? DuelText("ongoing") : deck == null ? null : DeckTooltip(deck, status: DuelDeckStatus(deck)),
            toggled: seatIndex == 1 ? !random : (bool?)null);
        if (seatIndex == 1)
        {
            void PickRandom()
            {
                if (!online) Session.SetRandomDeck(true, practice);
                RefreshSetupPage();
            }
            BindButton(seat.playerRow, SetupCanvas.settings.randomDeckButton, DuelText("random_online_deck_button"),
                blocked ? null : (System.Action)PickRandom, DuelText("random_online_deck_hint"), toggled: random);
        }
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

    private void DrawDuelConfig(bool blocked)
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
        rulesetDropdown.interactable = banlistDropdown.interactable = !blocked;
        SetRuleOptions(duelRule);
        SetBanlistOptions(duelBan, library);
    }

    private void ChangeDuelConfig(DuelDecks.Ruleset rule, string ban)
    {
        if (!DuelScreen || duelPage != DuelPage.Setup) return;
        Session.SaveSetupConfig(practice, rule, ban);
        RefreshSetupPage();
    }

    // A duel lists no opponent at index 0, Random Online Opponent (BOT) at index 1, then campaign characters by ID.
    private readonly List<(string id, int identity, string name)> practiceBots = new();
    private int selectedBot;

    private void LoadPracticeBots()
    {
        if (practiceBots.Count == 0)
        {
            var seen = new HashSet<string>();
            foreach (var card in DuelCatalog.Current.AllCards)
            {
                int identity = EraDuelActors.Identity(card);
                string id = EraDuelActors.Character(identity);
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                var template = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(id);
                if (template != null) practiceBots.Add((id, identity, template.FullName));
            }
            practiceBots.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.CurrentCulture));
        }
        selectedBot = practiceBots.FindIndex(bot => bot.id == Session.practiceBotBaseID);
    }

    private Character_Trainable SetupOpponent()
    {
        if (!practice) return Session.onlineRandomOpponent ? null : SelectedOpponent();
        return selectedBot < 0 ? null : EraDuelActors.Resident(practiceBots[selectedBot].identity);
    }

    private const int RandomOnlineOptionIndex = 1;
    private TMP_Dropdown opponentDropdown, difficultyDropdown;
    private readonly List<Character_Trainable> opponentOptions = new List<Character_Trainable>();
    private static readonly Comparer<Character_Trainable> ByRefID =
        Comparer<Character_Trainable>.Create((a, b) => a.RefID.CompareTo(b.RefID));

    private void DrawOpponentSelect(Character_Trainable opponent, bool blocked)
    {
        var settings = SetupCanvas.settings;
        if (opponentDropdown == null)
        {
            opponentDropdown = settings.opponentSelect;
            opponentDropdown.onValueChanged.AddListener(index =>
            {
                if (!DuelScreen || duelPage != DuelPage.Setup) return;
                if (practice)
                {
                    Session.SetPracticeBot(index == 0 ? null : practiceBots[index - 1].id);
                    RefreshSetupPage();
                    return;
                }
                if (index == RandomOnlineOptionIndex)
                {
                    Session.onlineRandomOpponent = true;
                    duelOpponent = null;
                }
                else
                {
                    Session.onlineRandomOpponent = false;
                    duelOpponent = index >= 0 && index < opponentOptions.Count ? opponentOptions[index] : null;
                }
                RefreshSetupPage();
            });
        }
        if (settings.difficultySelect != difficultyDropdown)
        {
            difficultyDropdown = settings.difficultySelect;
            settings.difficultySelect.onValueChanged.AddListener(index =>
            {
                if (practice && duelPage == DuelPage.Setup) SetPracticeBotLevel(index);
            });
        }
        ClearRows(settings.opponentLabelRow);
        AddRow(settings.opponentLabelRow, DuelText("choose_opponent"));
        var difficulty = settings.difficultySelect;
        difficulty.gameObject.SetActive(true);
        var levels = new List<string>();
        int level = PracticeBotOptions(levels);
        difficulty.ClearOptions();
        difficulty.AddOptions(levels);
        difficulty.SetValueWithoutNotify(practice ? level : System.Array.IndexOf(PracticeBotLevels, MistEra.Duels.Ocg.OcgBotLevel.Medium));
        difficulty.interactable = practice && !blocked;

        opponentDropdown.gameObject.SetActive(true);
        if (practice)
        {
            var bots = new List<string> { DuelText("bot") };
            foreach (var bot in practiceBots) bots.Add(bot.name);
            opponentDropdown.interactable = !blocked;
            opponentDropdown.ClearOptions();
            opponentDropdown.AddOptions(bots);
            opponentDropdown.SetValueWithoutNotify(selectedBot + 1);
            return;
        }
        opponentOptions.Clear();
        opponentOptions.Add(null); // index 0: choose opponent
        opponentOptions.Add(null); // index 1: Random Online Opponent (BOT)
        foreach (var actor in cardCampaign.AllCharacters)
            if (CanOppose(actor)) opponentOptions.Add(actor);
        if (opponentOptions.Count > 2)
            opponentOptions.Sort(2, opponentOptions.Count - 2, ByRefID);
        var labels = new List<string>(opponentOptions.Count)
        {
            DuelText("choose_opponent"),
            DuelText("random_online_opponent")
        };
        for (int i = 2; i < opponentOptions.Count; i++)
            labels.Add(string.Format(DuelText("actor"), opponentOptions[i].FullName, opponentOptions[i].RefID));
        opponentDropdown.interactable = !blocked && opponentOptions.Count > 1;
        opponentDropdown.ClearOptions();
        opponentDropdown.AddOptions(labels);
        int selectedIndex = 0;
        if (Session.onlineRandomOpponent)
            selectedIndex = RandomOnlineOptionIndex;
        else if (opponent != null)
        {
            int idx = opponentOptions.IndexOf(opponent, 2);
            if (idx >= 2) selectedIndex = idx;
        }
        opponentDropdown.SetValueWithoutNotify(selectedIndex);
    }

    private void DrawFirstTurn(bool practice, bool blocked)
    {
        // Name the duelist who goes first; keep the seat label until an opponent is picked.
        bool onlineRandom = !practice && Session.onlineRandomOpponent;
        var first = firstChoice == 0 ? duelPlayer : firstChoice == 1 && !practice && !onlineRandom ? SelectedOpponent() : null;
        string label = first != null ? string.Format(DuelText("first_named"), first.FullName)
            : DuelText((practice || onlineRandom) && firstChoice == 1 ? "cpu" : "first" + firstChoice);
        BindButton(SetupCanvas.settings.settingsRoot, SetupCanvas.settings.firstTurnButton, label,
            blocked ? null : (System.Action)(() => { Session.SetFirstChoice((firstChoice + 1) % 3, practice); DrawFirstTurn(practice, false); }));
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
            if (deck == null) continue;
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

    // Blocked: a duel of the other mode is running. The setup shows but locks, and Start reads as a conflict.
    private void DrawSetup(bool practice, DuelDecks.Entry first, DuelDecks.Entry second, bool dark, bool blocked)
    {
        var setup = SetupCanvas;
        bool onlineRandom = !practice && Session.onlineRandomOpponent;
        bool randomDeck = onlineRandom || Session.randomDeck;
        if (practice) LoadPracticeBots();
        var opponent = practice || onlineRandom ? null : SelectedOpponent();
        AddRow(setup.seat0.seatNameRow, duelPlayer.FullName);
        AddRow(setup.seat1.seatNameRow, onlineRandom ? DuelText("random_online_opponent")
            : practice ? (selectedBot < 0 ? DuelText("bot") : practiceBots[selectedBot].name) : opponent?.FullName ?? DuelText("choose_opponent"));
        artwork.BeginPage();
        DrawSetupDeck(0, first, blocked);
        DrawSetupDeck(1, randomDeck ? null : second, blocked, randomDeck, onlineRandom);
        artwork.KeepSetupCards();
        artwork.Trim();
        DrawOpponentSelect(opponent, blocked);
        DrawDuelConfig(blocked);
        DrawFirstTurn(practice, blocked);
        bool ready = randomDeck
            ? first?.Playable(duelRule, duelBan) == true
            : first?.Playable(duelRule, duelBan) == true && second?.Playable(duelRule, duelBan) == true;
        int tournamentPoolCount = randomDeck && EnsureOcgLibrary()
            ? TournamentDecks.PlayableCount(MistEra.Duels.Ocg.OcgDuelHost.Supports)
            : 0;
        // No hot seat for now: every duel plays against the bot, so both use the practice hint.
        var hints = new List<string> { DuelText("practice_start_hint") };
        if (blocked) hints.Insert(0, DuelText("ongoing"));
        if (!ready)
        {
            hints.Add(DuelText("need_deck"));
            foreach (var deck in randomDeck ? new[] { first } : new[] { first, second })
                if (deck != null && !deck.Playable(duelRule, duelBan))
                    hints.Add(deck.name + " · " + DuelDeckStatus(deck));
        }
        if (!practice && !onlineRandom && opponent == null) hints.Add(DuelText("need_opponent"));
        if (randomDeck)
        {
            hints.Add(tournamentPoolCount > 0
                ? string.Format(DuelText("online_pool_hint"), tournamentPoolCount)
                : DuelText("no_tournament_decks"));
        }
        if (dark) hints.Add(DuelText("reflect_hint"));
        bool canStart = true;
        if (ready)
        {
            var unsupported = new List<int>();
            bool useOcg = randomDeck ? CanStartOcgDuelDeck(first, unsupported) : CanStartOcgDuel(first, second, unsupported);
            canStart = !randomDeck || (useOcg && tournamentPoolCount > 0);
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
            CollectDuelCards(first, randomDeck ? null : second);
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
        if (ready && !blocked && canStart && (onlineRandom || practice || opponent != null))
            start = randomDeck
                ? (System.Action)(() => PrepareRandomDuel(first, dark))
                : () => PrepareDuel(first, second, practice, dark);
        BindButton(setup.settings.settingsRoot, setup.settings.startDuelButton, DuelText(blocked ? "ongoing" : "start"),
            start, string.Join("\n", hints), conflict: blocked);
    }

    private void RebuildDuel()
    {
        refreshNumber++;
        var active = duelHost?.Save ?? scr_System_CampaignManager.current.ActiveDuel;
        var activeCore = active == null ? ocgHost ?? scr_System_CampaignManager.current.ActiveOcgDuelHost : null;
        bool activePractice = active != null ? active.practice : activeCore != null && activeCore.Practice;
        bool blocked = (active != null || activeCore != null) && activePractice != practice;
        if (!liveBoard)
        {
            var setup = SetupCanvas;
            setup.setupPanel.gameObject.SetActive(true);
            setup.deckSelect.libraryPageRoot.gameObject.SetActive(false);
            var first = SelectedDeck(0);
            var second = SelectedDeck(1);
            bool onlineRandom = !practice && Session.onlineRandomOpponent;
            bool dark = (first?.hasEraCards == true && first.Playable(duelRule, duelBan)) ||
                        (!onlineRandom && !Session.randomDeck && second?.hasEraCards == true && second.Playable(duelRule, duelBan));
            AddRow(setup.headerPanel, dark ? DuelText(practice ? "dark_practice_title" : "dark_title")
                : LocalizeDictionary.QueryThenParse(practice ? "phone_app_practice" : "phone_app_duel"));
            // While the other mode's duel runs, the session stays on its Match page. Draw the setup regardless.
            DrawSetup(practice, first, second, dark, blocked);
            if (duelPage == DuelPage.PickDeck) DrawDeckSelect();
            return;
        }
        switch (duelPage)
        {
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

        internal void Append(DuelLogEntry entry, EraDuelHost host, GameObject linePrefab)
        {
            if (used == lines.Count)
                lines.Add(UnityEngine.Object.Instantiate(linePrefab, actions, false).GetComponent<scr_HoverableText>());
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
        ReleaseOcgHistory();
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
                    historyBlocks.Add(new HistoryBlock(Instantiate(BoardCanvas.duelLogBlockPrefab, col.historyContent, false).transform));
                block = historyBlocks[used++];
                PlaceDirectRow(block.root, col.newerButton.transform);
                block.Begin(line.player);
            }
            block.Append(line, duelHost, cardTextPrefab);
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
        // A test hand duel returns to the deck builder where it started.
        if (Session.DiscardTestDuel() && Session.builderResume != null && prefab_Builder != null)
        {
            ClearBoardFocus();
            SwitchToBuilder();
            return;
        }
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

    private void PrepareRandomDuel(DuelDecks.Entry first, bool dark)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign.ActiveDuel != null || campaign.ActiveOcgDuelHost != null) return;
        duelLibrary = DuelDecks.List(deckChoice[0], deckChoice[1]);
        if (first == null || !first.Playable(duelRule, duelBan) || SelectedDeck(0)?.json != first.json || !CanStartOcgDuelDeck(first))
        {
            library = null;
            libraryCards.Clear();
            ShowDuelPage(DuelPage.Setup);
            return;
        }
        var tDeck = TournamentDecks.PickRandom(isSupported: MistEra.Duels.Ocg.OcgDuelHost.Supports);
        if (tDeck == null)
        {
            ShowDuelPage(DuelPage.Setup);
            return;
        }
        var opponent = SetupOpponent();
        if (opponent == null && (practice ? selectedBot >= 0 : !Session.onlineRandomOpponent)) return;
        string firstJson = first.MatchJson(duelRule);
        decks[0] = DuelCatalog.Current.FromJson(firstJson);
        decks[1] = null;
        CollectDuelCards(first, null);
        duelRoster.BindDuelist(0, duelPlayer.RefID);
        duelRoster.BindDuelist(1, opponent?.RefID ?? -1);
        try
        {
            duelRoster.Prepare(duelCards, EraDuelActors.Resident, EraDuelActors.CreateTemporary);
            if (practice && !dark) duelRoster.IsolatePractice(campaign.CreatePracticeCopy);
            Session.SetParticipantsAwake(campaign, true);
            if (TryStartOcgDuelWithOpponentDeck(first, tDeck.main, tDeck.extra,
                !practice && Session.onlineRandomOpponent ? tDeck.DisplayName : null, practice, dark, opponent))
            {
                logPage = 0;
                debugHistory = false;
                ShowDuelPage(DuelPage.Match);
                return;
            }
            Session.SetParticipantsAwake(campaign, false);
            duelRoster.Release(campaign.RemoveDuelActor);
        }
        catch
        {
            Session.SetParticipantsAwake(campaign, false);
            duelRoster.Release(campaign.RemoveDuelActor);
            throw;
        }
        ShowDuelPage(DuelPage.Setup);
    }

    private void PrepareDuel(DuelDecks.Entry first, DuelDecks.Entry second, bool practice, bool dark)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign.ActiveDuel != null || campaign.ActiveOcgDuelHost != null) return;
        duelLibrary = DuelDecks.List(deckChoice[0], deckChoice[1]);
        if (!first.Playable(duelRule, duelBan) || !second.Playable(duelRule, duelBan) ||
            SelectedDeck(0)?.json != first.json || SelectedDeck(1)?.json != second.json)
        {
            library = null;
            libraryCards.Clear();
            ShowDuelPage(DuelPage.Setup);
            return;
        }
        var opponent = SetupOpponent();
        if (opponent == null && (!practice || selectedBot >= 0)) return;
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
                Session.SetParticipantsAwake(campaign, true);
                if (TryStartOcgDuel(first, second, practice, dark, opponent))
                {
                    logPage = 0;
                    debugHistory = false;
                    ShowDuelPage(DuelPage.Match);
                    return;
                }
                Session.SetParticipantsAwake(campaign, false);
                duelRoster.Release(campaign.RemoveDuelActor);
            }
            catch
            {
                Session.SetParticipantsAwake(campaign, false);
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
            Session.SetParticipantsAwake(campaign, true);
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
            Session.SetParticipantsAwake(campaign, false);
            duelRoster.Release(campaign.RemoveDuelActor);
            throw;
        }
        ShowDuelPage(DuelPage.Match);
    }

    private class DuelButton : ButtonValidator, I_ButtonClickable
    {
        private System.Action run;
        // Red and inert: something the player has to resolve elsewhere blocks this action.
        private bool conflict;
        public void Bind(System.Action callback, string hint, bool conflicted = false)
        {
            run = conflicted ? null : callback;
            tooltip = hint;
            conflict = conflicted;
        }
        public void SetHint(string hint) => tooltip = hint;
        public DuelButton(scr_Menu_DuelCanvas owner, System.Action run, string hint) : base(owner)
        {
            this.run = run;
            tooltip = hint;
        }
        public override bool IsButtonValid()
        {
            // The conflict colour shows only on a valid button. With no command, a click does nothing.
            if (conflict)
            {
                state = ButtonValidator_States.Conflict;
                return true;
            }
            state = run == null ? ButtonValidator_States.Invalid : ButtonValidator_States.Valid;
            return run != null;
        }
        public void OnClickButton() => run?.Invoke();
        public override void Destroy() => run = null;
    }
}
