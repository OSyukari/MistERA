using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using DuelPage = DuelSession.Page;

public abstract partial class scr_Menu_DuelCanvas
{
    private const int HistoryPageSize = 30;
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
    private static DuelDecks.Ruleset duelRule { get => Session.duelRule; set => Session.duelRule = value; }
    private static string duelBan { get => Session.duelBan; set => Session.duelBan = value; }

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

    private void PracticeWith(string deckKey) => OpenPractice(deckKey);

    private static void LoadDuelSession(Character_Trainable player) => Session.LoadDuelSession(player);

    private void RefreshSetupPage()
    {
        CancelTileFills();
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
            Add("hyperdimension", details.Hyperdimension);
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
        DuelDecks.InvalidateCache();
        CardConflicts.Refresh();
        InvalidateDeckList();
        library = DuelDecks.ListForPicker();
        RefreshLibrarySelection();
        DrawLibraryFilters();
    }

    // Like the builder's library: the seat's deck is toggled, and a click selects, previews and chooses another.
    // Decks that cannot play under the current rules stay disabled with their status in the tooltip.
    private void BindPickerDeckRow(scr_SelectableText select, Transform delete, DuelDecks.Entry entry)
    {
        string missing = MissingCopies(entry, duelSeat);
        bool playable = entry.Playable(duelRule, duelBan) && missing == null;
        string hint = entry.loadError == null ? DeckRowTooltip(entry, status: DuelDeckStatus(entry, missing)) : string.Format(DuelText("load_error"), entry.loadError);
        BindLibraryButton(select, BuilderText(playable ? "ready" : "draft", DeckRowName(entry), entry.main, entry.extra, entry.side),
            playable ? () => SelectLibraryDeck(entry, select) : (System.Action)null, hint);
        bool chosen = playable && entry.key == deckChoice[duelSeat];
        select.Toggle(true, chosen);
        if (chosen) selectedDeckRow = select;
        delete.gameObject.SetActive(false);
    }

    private void DrawSetupDeck(int seatIndex, DuelDecks.Entry deck, bool blocked, bool random = false, bool online = false, string missing = null)
    {
        CancelSetupTileFill(seatIndex);
        var seat = SetupCanvas.Seat(seatIndex);
        void Section(RectTransform titleRow, string label)
        {
            ClearRows(titleRow);
            AddRow(titleRow, DuelDeckSection(deck, label));
        }
        Section(seat.mainTitleRow, "main");
        Section(seat.extraTitleRow, "extra");
        Section(seat.sideTitleRow, "side");
        ClearStrip(seat.mainCards);
        ClearStrip(seat.extraCards);
        ClearStrip(seat.sideCards);
        if (deck != null)
        {
            var slots = PreviewSlots(deck, seatIndex).ToList();
            if (slots.Count > 0)
            {
                if (runner == null || !runner.isActiveAndEnabled)
                {
                    foreach (var (card, reserve, art, inventory) in slots)
                        Tile(reserve ? seat.sideCards : card.recipe == null ? seat.mainCards : seat.extraCards, card, null,
                            seatIndex == 0 && CanSideLocal ? () => PickLocalSwap(card.id, reserve) : null,
                            readArt: () => art, inventory: inventory);
                    TrimStrip(seat.mainCards);
                    TrimStrip(seat.extraCards);
                    TrimStrip(seat.sideCards);
                }
                else
                {
                    setupTileFill[seatIndex] = runner.StartCoroutine(FillSetupDeckTiles(seatIndex, seat, slots));
                }
            }
        }

        void PickManual()
        {
            if (seatIndex == 1) Session.SetRandomDeck(false, practice);
            OpenDeckSelect(seatIndex);
        }
        BindButton(seat.playerRow, seat.selectDeckButton,
            string.Format(DuelText("deck_button"), deck?.name ?? DuelText("unbound")),
            blocked || online ? null : (System.Action)PickManual,
            blocked ? DuelText("ongoing") : deck == null ? null : DeckTooltip(deck, status: DuelDeckStatus(deck, missing)),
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

    private System.Collections.IEnumerator FillSetupDeckTiles(int seatIndex, initScript_DuelSeat seat,
        List<(CardsDB.CardInfo card, bool side, string art, (bool missing, string tier) inventory)> slots)
    {
        // Let the setup canvas frame render before instantiating card views.
        yield return null;
        bool Alive() => !closing && !liveBoard && !liveBuilder && seat != null;
        if (!Alive())
        {
            setupTileFill[seatIndex] = null;
            yield break;
        }
        int mainNeed = 0, extraNeed = 0, sideNeed = 0;
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].side) sideNeed++;
            else if (slots[i].card.recipe == null) mainNeed++;
            else extraNeed++;
        }
        var prewarm = PrewarmDirectTilesAsync(seat.mainCards, mainNeed,
            seat.extraCards, extraNeed, seat.sideCards, sideNeed, Alive);
        while (prewarm.MoveNext()) yield return prewarm.Current;
        if (!Alive())
        {
            setupTileFill[seatIndex] = null;
            yield break;
        }
        double deadline = Time.realtimeSinceStartupAsDouble + TileFillFrameBudget;
        for (int i = 0; i < slots.Count; i++)
        {
            if (!Alive())
            {
                setupTileFill[seatIndex] = null;
                yield break;
            }
            var (card, reserve, art, inventory) = slots[i];
            Tile(reserve ? seat.sideCards : card.recipe == null ? seat.mainCards : seat.extraCards, card, null,
                seatIndex == 0 && CanSideLocal ? () => PickLocalSwap(card.id, reserve) : null,
                readArt: () => art, inventory: inventory);
            if (i + 1 < slots.Count && Time.realtimeSinceStartupAsDouble >= deadline)
            {
                yield return null;
                deadline = Time.realtimeSinceStartupAsDouble + TileFillFrameBudget;
            }
        }
        TrimStrip(seat.mainCards);
        TrimStrip(seat.extraCards);
        TrimStrip(seat.sideCards);
        artwork.KeepSetupCards();
        artwork.Trim();
        setupTileFill[seatIndex] = null;
    }

    private string MissingCopies(DuelDecks.Entry deck, int seat)
    {
        if (practice || seat != 0 || deck == null || deck.loadError != null) return null;
        var catalog = DuelCatalog.Current;
        List<string> lines = null;
        foreach (var (id, count) in DeckOwnership.Missing(deck, catalog, duelPlayer?.CardCollection, practice, seat))
        {
            lines ??= new List<string>();
            lines.Add(string.Format(DuelText("missing_count"), DuelNames.Card(catalog.Definition(id)), count));
        }
        return lines == null ? null : string.Format(DuelText("missing_cards"), string.Join(", ", lines));
    }

    // The deck picker also shows the current seat's status in its detail panel.
    private string DuelDeckStatus(DuelDecks.Entry deck) => DuelDeckStatus(deck, MissingCopies(deck, duelSeat));

    private string DuelDeckStatus(DuelDecks.Entry deck, string missing)
    {
        var issue = deck.IssueFor(duelRule);
        if (issue == DuelDecks.DeckIssue.None && deck.MatchesBanlist(duelBan))
            return missing ?? DeckStatus(issue);
        string status = issue != DuelDecks.DeckIssue.None ? DeckStatus(issue)
            : string.Format(DuelText("ban_mismatch"), BanlistLabel(duelBan));
        return missing == null ? status : status + "\n" + missing;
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

    private readonly List<(string id, int identity, string name)> practiceBots = new();
    private int selectedBot;

    private void LoadPracticeBots()
    {
        practiceBots.Clear();
        foreach (var id in SetupCanvas.settings.practiceBotBaseIDs)
        {
            if (string.IsNullOrWhiteSpace(id) || practiceBots.Exists(bot => bot.id == id)) continue;
            var cards = EraDuelActors.CardsOf(id);
            if (cards.Length == 0) continue;
            var template = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(id);
            if (template == null) continue;
            int identity = EraDuelActors.IdentityForCharacter(DuelCatalog.Current.Definition(cards[0]), id);
            practiceBots.Add((id, identity, template.FullName));
        }
        selectedBot = practiceBots.FindIndex(bot => bot.id == Session.practiceBotBaseID);
    }

    private Character_Trainable SetupOpponent()
    {
        if (!practice) return Session.onlineRandomOpponent ? null : SelectedOpponent();
        return selectedBot < 0 ? null : EraDuelActors.Resident(practiceBots[selectedBot].identity);
    }

    private TMP_Dropdown opponentDropdown, difficultyDropdown;

    private void DrawOpponentSelect(Character_Trainable opponent, bool blocked)
    {
        var settings = SetupCanvas.settings;
        if (opponentDropdown == null)
        {
            opponentDropdown = settings.opponentSelect;
            opponentDropdown.onValueChanged.AddListener(index =>
            {
                if (!closing && !practice && Session.onlineRandomOpponent && DuelScreen && duelPage == DuelPage.Setup)
                {
                    localEvent = index == 1 && ShopTournament.Staffed(scr_System_CampaignManager.current);
                    choseEvent = true;
                    outgoing = incoming = 0;
                    confirmWithdrawal = false;
                    LoadSetupConfig(false);
                    RefreshSetupPage();
                    return;
                }
                if (closing || !practice || !DuelScreen || duelPage != DuelPage.Setup) return;
                if (index < 0 || index > practiceBots.Count || index == selectedBot + 1) return;
                selectedBot = index - 1;
                Session.SetPracticeBot(selectedBot < 0 ? null : practiceBots[selectedBot].id);
                // Start resolves the selected bot on click. Both decks and their previews are unchanged.
                var row = SetupCanvas.seat1.seatNameRow;
                ClearRows(row);
                AddRow(row, PracticeOpponentName);
                RefreshOpponentPortrait();
                artwork.KeepSetupCards();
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
        string lockedOpponent = Session.onlineRandomOpponent ? DuelText("random_online_opponent")
            : opponent == null ? DuelText("opponent_unavailable")
            : string.Format(DuelText("actor"), opponent.FullName, opponent.RefID);
        bool available = Session.onlineRandomOpponent && !blocked && ShopTournament.Staffed(scr_System_CampaignManager.current);
        opponentDropdown.interactable = available;
        opponentDropdown.ClearOptions();
        opponentDropdown.AddOptions(new List<string> { lockedOpponent });
        if (available) opponentDropdown.AddOptions(new List<string> { DuelText("local_event") });
        opponentDropdown.SetValueWithoutNotify(available && localEvent ? 1 : 0);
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
    private void CollectDuelCards(DuelDecks.Entry first, DuelDecks.Entry second, TournamentDecks.Entry raw = null)
    {
        Collect(first, duelCards, null);
        Collect(second, Session.opponentCards, raw);

        void Collect(DuelDecks.Entry deck, List<CardsDB.CardInfo> cards, TournamentDecks.Entry imported)
        {
            cards.Clear();
            if (deck == null && imported == null) return;
            var active = new HashSet<int>();
            var archetypes = new HashSet<string>();
            if (imported != null)
            {
                foreach (uint code in imported.main.Concat(imported.extra ?? System.Array.Empty<uint>()))
                {
                    active.Add((int)code);
                    if (OcgCard(code) is CardsDB.CardInfo card) archetypes.Add(card.archetype);
                }
            }
            else
                foreach (var (card, side, _) in DeckPreviewCards(deck))
                {
                    if (side) continue;
                    active.Add(MergeParents.IsMerge(card.id) ? CustomCards.BaseId(card.id) : card.id);
                    archetypes.Add(card.archetype);
                }
            CollectRosterCards(DuelCatalog.Current, active, archetypes, cards);
        }
    }

    // Deduplicate within each owner's deck, never across opposing seats.
    public static void CollectRosterCards(DeckCatalog catalog, HashSet<int> active,
        HashSet<string> archetypes, List<CardsDB.CardInfo> cards)
    {
        CardsDB.CardInfo trudea = null;
        var seen = new HashSet<int>();
        foreach (var card in catalog.AllCards)
        {
            if (card.id == 42493140) trudea = card;
            bool generated = (card.type == "Token" && card.tags?.Contains("E.R.A") == true && archetypes.Contains(card.archetype)) ||
                (card.id >= 79840 && card.id <= 79848 && archetypes.Contains("狂逝の機械"));
            if ((active.Contains(card.id) || generated) && seen.Add(card.id)) cards.Add(card);
        }
        // Legatia's 39903 scene also calls Trudea off deck.
        if (seen.Contains(39903) && seen.Contains(15982593) && !seen.Contains(42493140) && trudea != null)
            cards.Add(trudea);
    }

    private string PracticeOpponentName => selectedBot < 0 ? DuelText("bot") : practiceBots[selectedBot].name;

    // Blocked: a duel of the other mode is running. The setup shows but locks, and Start reads as a conflict.
    private void DrawSetup(bool practice, DuelDecks.Entry first, DuelDecks.Entry second, bool dark, bool blocked)
    {
        var setup = SetupCanvas;
        bool onlineRandom = !practice && Session.onlineRandomOpponent;
        bool randomDeck = onlineRandom || Session.randomDeck;
        if (practice) LoadPracticeBots();
        artwork.BeginPage();
        RefreshDuelistPortraits();
        var opponent = practice || onlineRandom ? null : SelectedOpponent();
        AddRow(setup.seat0.seatNameRow, duelPlayer.FullName);
        AddRow(setup.seat1.seatNameRow, onlineRandom ? DuelText("random_online_opponent")
            : practice ? PracticeOpponentName : opponent?.FullName ?? DuelText("opponent_unavailable"));
        string missing = MissingCopies(first, 0);
        DrawSetupDeck(0, first, blocked, missing: missing);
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
                    hints.Add(deck.name + " · " + DuelDeckStatus(deck, null));
        }
        if (missing != null)
        {
            hints.Add(missing);
            ready = false;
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
            canStart = DuelSession.CanStartMatch(useOcg, randomDeck, tournamentPoolCount);
            string hostLabel = DuelText(useOcg || unsupported.Count > 0 ? "host_ocg" : "host_unavailable");
            AddRow(setup.headerPanel, hostLabel);
            hints.Add(hostLabel);
            if (!useOcg && unsupported.Count > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < Mathf.Min(unsupported.Count, 3); i++)
                    names.Add(DuelNames.Card(unsupported[i], unsupported[i].ToString(System.Globalization.CultureInfo.InvariantCulture)));
                if (unsupported.Count > 3) names.Add("+" + (unsupported.Count - 3));
                hints.Add(string.Format(DuelText("host_unsupported"), string.Join(", ", names)));
            }
        }
        hints.Add(string.Format(DuelText("auto_player"), duelPlayer.FullName));
        if (ready)
        {
            CollectDuelCards(first, randomDeck ? null : second);
            var existing = new List<string>();
            var created = new List<string>();
            foreach (var (card, name, temporary) in duelRoster.PreviewDeck(duelCards, 0, duelPlayer, practice)
                         .Concat(duelRoster.PreviewDeck(Session.opponentCards, 1, opponent, practice)))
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
        System.Func<System.Collections.IEnumerator> start = null;
        if (ready && !blocked && canStart && (onlineRandom || practice || opponent != null))
            start = () => PrepareDuel(first, second, randomDeck, practice, dark);
        BindButton(setup.settings.settingsRoot, setup.settings.startDuelButton, DuelText(blocked ? "ongoing" : "start"),
            start == null ? null : () => OpenBoard(opener, prefab_Setup, practice, this, start),
            string.Join("\n", hints), conflict: blocked);
    }

    private void RebuildDuel()
    {
        var activeCore = ocgHost ?? scr_System_CampaignManager.current.ActiveOcgDuelHost;
        bool blocked = activeCore != null && activeCore.Practice != practice;
        if (!liveBoard)
        {
            var setup = SetupCanvas;
            setup.setupPanel.gameObject.SetActive(true);
            setup.deckSelect.libraryPageRoot.gameObject.SetActive(false);
            var first = SelectedDeck(0);
            var second = SelectedDeck(1);
            if (!choseEvent && !practice && !blocked && Session.onlineRandomOpponent)
            {
                choseEvent = true;
                localEvent = LocalEntry != null && ShopTournament.Staffed(scr_System_CampaignManager.current);
            }
            if (localEvent && !practice && !blocked && Session.onlineRandomOpponent && ShopTournament.Staffed(scr_System_CampaignManager.current))
            {
                DrawLocalEvent(first);
                if (duelPage == DuelPage.PickDeck) DrawDeckSelect();
                return;
            }
            localEvent = false;
            bool onlineRandom = !practice && Session.onlineRandomOpponent;
            bool dark = (first?.hasEraCards == true && first.Playable(duelRule, duelBan)) ||
                        (!onlineRandom && !Session.randomDeck && second?.hasEraCards == true && second.Playable(duelRule, duelBan));
            string title = dark ? DuelText(practice ? "dark_practice_title" : onlineRandom ? "dark_online_title" : "dark_title")
                : practice || onlineRandom ? LocalizeDictionary.QueryThenParse(practice ? "phone_app_practice" : "phone_app_duel")
                : DuelText("npc_title");
            AddRow(setup.headerPanel, title);
            // While the other mode's duel runs, the session stays on its Match page. Draw the setup regardless.
            DrawSetup(practice, first, second, dark, blocked);
            if (duelPage == DuelPage.PickDeck) DrawDeckSelect();
            return;
        }
        if (duelPage == DuelPage.Match && OcgMatch)
        {
            DrawOcgMatch();
            RefreshDuelistPortraits();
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

    private void EndDuel()
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign?.LocalTournament is { playing: true } local && ocgHost != null &&
            campaign.ActiveOcgDuelHost == ocgHost && !ocgHost.Practice)
        {
            local.Resolve(ocgHost.Error != null || ocgHost.RestoreFailed ? -1 :
                ocgHost.FirstWinner >= 0 ? ocgHost.FirstWinner : ocgHost.Finished ? ocgHost.Winner : 1);
            local.Pay(campaign);
        }
        exitAction = ocgHost?.Finished == true || ocgHost?.FirstWinner >= 0 ? "done" : "leave";
        // A test hand duel returns to the deck builder where it started.
        if (Session.DiscardTestDuel() && Session.builderResume != null && prefab_Builder != null)
        {
            ClearBoardFocus();
            SwitchToBuilder();
            return;
        }
        Session.ReleaseDuelActors();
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

    private System.Collections.IEnumerator PrepareDuel(DuelDecks.Entry first, DuelDecks.Entry second,
        bool randomDeck, bool practice, bool dark, ShopTournament local = null)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign.ActiveOcgDuelHost != null) yield break;
        var player = campaign.Player;
        var roster = duelRoster;
        bool SameRoster() => campaign != null && campaign == scr_System_CampaignManager.current &&
            player != null && campaign.Player == player && duelRoster == roster;
        bool CanContinue() => SameRoster() && campaign.ActiveOcgDuelHost == null && this != null && !closing;

        const double budget = 0.004;
        double deadline = Time.realtimeSinceStartupAsDouble + budget;
        scr_System_LoadingScreen.DuelStage("deck library");
        duelLibrary = DuelDecks.List(deckChoice[0], deckChoice[1]);
        bool ValidLocal() => local != null && campaign.LocalTournament == local &&
            local.Ready(scr_System_Time.current.getAbsoluteDay(), player.RefID) && ShopTournament.Staffed(campaign) &&
            local.current == first.json && !practice && randomDeck && duelRule == DuelDecks.Ruleset.MasterRule;
        if (first == null || !first.Playable(duelRule, duelBan) || (local == null ? SelectedDeck(0)?.json != first.json : !ValidLocal()) ||
            (randomDeck ? !CanStartOcgDuelDeck(first) :
                second == null || !second.Playable(duelRule, duelBan) || SelectedDeck(1)?.json != second.json))
        {
            library = null;
            libraryCards.Clear();
            ShowDuelPage(DuelPage.Setup);
            yield break;
        }
        if (Time.realtimeSinceStartupAsDouble >= deadline)
        {
            yield return null;
            if (!CanContinue()) yield break;
            deadline = Time.realtimeSinceStartupAsDouble + budget;
        }

        scr_System_LoadingScreen.DuelStage("opponent");
        var tournament = local != null ? local.opponents[local.wins] :
            randomDeck ? TournamentDecks.PickRandom(isSupported: MistEra.Duels.Ocg.OcgDuelHost.Supports) : null;
        if (randomDeck && tournament == null)
        {
            ShowDuelPage(DuelPage.Setup);
            yield break;
        }
        var opponent = SetupOpponent();
        if (opponent == null && (practice ? selectedBot >= 0 : !randomDeck || !Session.onlineRandomOpponent)) yield break;
        if (Time.realtimeSinceStartupAsDouble >= deadline)
        {
            yield return null;
            if (!CanContinue()) yield break;
            deadline = Time.realtimeSinceStartupAsDouble + budget;
        }
        scr_System_LoadingScreen.DuelStage("deck validation");
        var catalog = DuelCatalog.Current;
        catalog.ReadPlayableJson(first.MatchJson(duelRule));
        if (!randomDeck) catalog.ReadPlayableJson(second.MatchJson(duelRule));
        if ((!practice && DeckOwnership.Missing(first, catalog, player.CardCollection, practice, 0).Any()) ||
            (!randomDeck && !CanStartOcgDuel(first, second)))
        {
            ShowDuelPage(DuelPage.Setup);
            yield break;
        }
        scr_System_LoadingScreen.DuelStage("deck actors");
        CollectDuelCards(first, randomDeck ? null : second, tournament);
        roster.BindDuelist(0, duelPlayer.RefID);
        roster.BindDuelist(1, opponent?.RefID ?? -1);
        bool started = false;
        try
        {
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                yield return null;
                if (!CanContinue()) yield break;
                deadline = Time.realtimeSinceStartupAsDouble + budget;
            }
            scr_System_LoadingScreen.DuelStage("roster");
            foreach (var key in roster.PrepareDeck(duelCards, 0, practice)
                         .Concat(roster.PrepareDeck(Session.opponentCards, 1, practice)))
            {
                if (Time.realtimeSinceStartupAsDouble < deadline) continue;
                yield return null;
                if (!CanContinue()) yield break;
                deadline = Time.realtimeSinceStartupAsDouble + budget;
            }

            Session.SetParticipantsAwake(campaign, true);
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                yield return null;
                if (!CanContinue()) yield break;
            }
            scr_System_LoadingScreen.DuelStage("engine");
            var create = randomDeck
                ? PrepareTournamentHost(first, tournament.main, tournament.extra, tournament.goalsJson,
                    !practice && Session.onlineRandomOpponent ? tournament.DisplayName : null, practice, dark, opponent)
                : PrepareOcgHost(first, second, practice, dark, opponent);
            if (create != null)
            {
                var work = System.Threading.Tasks.Task.Run(create);
                bool claimed = false;
                try
                {
                    while (!work.IsCompleted) yield return null;
                    if (!CanContinue()) yield break;
                    scr_System_LoadingScreen.DuelStage("engine first step");
                    var host = work.GetAwaiter().GetResult();
                    claimed = true;
                    if (local != null && (!ValidLocal() || DeckOwnership.Missing(first, catalog, player.CardCollection, false, 0).Any()))
                    {
                        host.Dispose();
                        yield break;
                    }
                    started = StartOcgHost(host);
                    if (started && local != null) local.playing = true;
                }
                finally
                {
                    // The native constructor cannot be cancelled midway. Release an
                    // abandoned handle without installing it in a different campaign.
                    if (!claimed) _ = work.ContinueWith(done =>
                    {
                        if (done.IsFaulted) _ = done.Exception;
                        else if (!done.IsCanceled) done.Result.Dispose();
                    }, System.Threading.Tasks.TaskScheduler.Default);
                }
            }
            if (started) duelPage = DuelPage.Match;
        }
        finally
        {
            // Disposal also aborts an interrupted load. RefIDs can be reused in
            // another campaign, so never look up the old roster there.
            if (!started && SameRoster() && campaign.ActiveOcgDuelHost == null)
            {
                Session.SetParticipantsAwake(campaign, false);
                roster.Release(campaign.RemoveDuelActor);
            }
        }
        if (!started) ShowDuelPage(DuelPage.Setup);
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
