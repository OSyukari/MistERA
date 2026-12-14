using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;
using UnityEngine.UI;

public partial class scr_panel_Cellphone
{
    private enum DuelPage { Setup, PickDeck, Cards, PickActor, Match }
    private readonly string[] deckChoice = { "Default/EraGoblin", "Default/EraDogmarra" };
    private List<DuelDecks.Entry> duelLibrary;
    private bool reflectPractice, debugHistory;
    private int logPage, refreshNumber, firstChoice;
    private bool DuelScreen => currentScreen == PhoneScreen.Duel || currentScreen == PhoneScreen.Practice;
    private readonly CardsDB[] decks = new CardsDB[2];
    private readonly List<CardsDB.CardInfo> duelCards = new List<CardsDB.CardInfo>();
    private DuelPage duelPage;
    private Character_Trainable duelPlayer;
    private EraDuelRoster duelRoster;
    private EraDuelHost duelHost;
    private int duelSeat, duelCard, duelSlot;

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

    private void OpenDuelApp(PhoneScreen screen)
    {
        if (scr_System_CampaignManager.current.ActiveDuel == null && duelHost == null)
            duelPage = DuelPage.Setup;
        duelLibrary = null;
        decks[0] = decks[1] = null;
        OpenScreen(screen);
    }

    private DuelDecks.Entry SelectedDeck(int seat)
    {
        duelLibrary ??= DuelDecks.List();
        return duelLibrary.Find(d => d.legal && d.key == deckChoice[seat]);
    }

    private static string DuelText(string key) => LocalizeDictionary.QueryThenParse("phone_duel_" + key);
    private static string BoundName(Character_Trainable actor) => actor == null ? DuelText("unbound") : actor.FullName;

    private void ShowDuelPage(DuelPage page)
    {
        duelPage = page;
        RefreshPhone();
    }

    private bool GoBackInDuel()
    {
        if (duelPage == DuelPage.Match && CancelBoardInput()) return true;
        switch (duelPage)
        {
            case DuelPage.PickActor: ShowDuelPage(duelCard == 0 ? DuelPage.Setup : DuelPage.Cards); break;
            case DuelPage.PickDeck:
            case DuelPage.Cards: ShowDuelPage(DuelPage.Setup); break;
            default: return false;
        }
        return true;
    }

    private void DetachDuel()
    {
        ClearBoardFocus();
        if (duelHost != null) duelHost.Changed -= RefreshDuel;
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

    private System.Collections.IEnumerator RunOpponent(int refresh, EraDuelHost host)
    {
        yield return null;
        while (refresh == refreshNumber && host == duelHost && currentScreen == PhoneScreen.Practice &&
            duelPage == DuelPage.Match && cardPage != null && cardPage.activeSelf && duelPlayer == scr_System_CampaignManager.current.Player)
        {
            if (boardWindow != BoardWindow.Exit && !scr_UpdateHandler.current.Lock)
            {
                host.StepBot();
                yield break;
            }
            yield return null;
        }
    }

    private void PracticeWith(string deckKey)
    {
        deckChoice[0] = deckKey;
        decks[0] = null;
        OpenDuelApp(PhoneScreen.Practice);
    }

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
            reflectPractice = debugHistory = false;
            deckChoice[0] = "Default/EraGoblin";
            deckChoice[1] = "Default/EraDogmarra";
            duelLibrary = null;
            decks[0] = decks[1] = null;
            if (duelHost != null)
            {
                var saved = duelHost.Save;
                string Key(string name) => name.Contains("/") ? name : "Default/" + name;
                if (!string.IsNullOrEmpty(saved.firstModule)) deckChoice[0] = Key(saved.firstModule);
                if (!string.IsNullOrEmpty(saved.secondModule)) deckChoice[1] = Key(saved.secondModule);
                firstChoice = saved.firstSeat;
                reflectPractice = saved.practice && saved.reflectExperience;
                duelHost.Changed += RefreshDuel;
                duelPage = DuelPage.Match;
            }
        }
    }

    private void RebuildDuel()
    {
        refreshNumber++;
        bool practice = currentScreen == PhoneScreen.Practice;
        var active = duelHost?.Save ?? scr_System_CampaignManager.current.ActiveDuel;
        if (duelPage != DuelPage.Match)
            Row("Header", LocalizeDictionary.QueryThenParse(practice ? "phone_app_practice" : "phone_app_duel"));
        if (active != null && active.practice != practice)
        {
            AddDuelRow(DuelText("already"), () => OpenDuelApp(active.practice ? PhoneScreen.Practice : PhoneScreen.Duel));
            return;
        }
        switch (duelPage)
        {
            case DuelPage.Setup:
                for (int i = 0; i < 2; i++)
                {
                    int seat = i;
                    var actor = duelRoster.ResolveDuelist(seat);
                    Portrait(Zone("Seat" + seat), actor);
                    var entry = SelectedDeck(seat);
                    if (entry != null)
                    {
                        decks[seat] ??= DuelCatalog.Current.FromJson(entry.json);
                        foreach (var card in decks[seat].data)
                        {
                            if (card.copies < 1) continue;
                            Tile("Deck" + seat, card, DuelNames.Card(card) + " ×" + card.copies, () => Preview(card));
                        }
                    }
                    Row("Player" + seat, string.Format(DuelText(practice && seat == 1 ? "bot_deck" : "deck"), seat + 1,
                        SelectedDeck(seat)?.name ?? DuelText("unbound")),
                        () => { duelSeat = seat; duelLibrary = DuelDecks.List(); ShowDuelPage(DuelPage.PickDeck); });
                    Row("Player" + seat, string.Format(DuelText("duelist"), seat + 1, BoundName(duelRoster.ResolveDuelist(seat))),
                        () => { duelSeat = seat; duelCard = 0; ShowDuelPage(DuelPage.PickActor); }, DuelText("binding_hint"));
                }
                Row("Settings", DuelText(practice && firstChoice == 1 ? "cpu" : "first" + firstChoice),
                    () => { firstChoice = (firstChoice + 1) % 3; RefreshPhone(); });
                if (practice) Row("Settings", DuelText(reflectPractice ? "reflect_on" : "reflect_off"),
                    () => { reflectPractice = !reflectPractice; RefreshPhone(); }, DuelText("reflect_hint"));
                if (SelectedDeck(0) != null && SelectedDeck(1) != null)
                {
                    Row("Settings", DuelText("cards"), () => PrepareDuel(false), DuelText("binding_hint"));
                    Row("Settings", DuelText("start"), () => PrepareDuel(true), DuelText(practice ? "reflect_hint" : "start_hint"));
                }
                else Row("Settings", DuelText("need_deck"));

                break;
            case DuelPage.PickDeck:
                AddDuelRow(DuelText("done"), () => ShowDuelPage(DuelPage.Setup));
                foreach (var entry in duelLibrary)
                {
                    if (!entry.legal) continue;
                    AddDuelRow(DuelText(entry.custom ? "custom" : "preset") + " · " + entry.name, () =>
                    {
                        deckChoice[duelSeat] = entry.key;
                        decks[duelSeat] = null;
                        ShowDuelPage(DuelPage.Setup);
                    });
                }
                break;
            case DuelPage.Cards:
                AddDuelRow(DuelText("done"), () => ShowDuelPage(DuelPage.Setup));
                foreach (var card in duelCards)
                {
                    int slots = duelRoster.Count(card.id);
                    for (int i = 0; i < slots; i++)
                    {
                        int slot = i;
                        string name = slots == 1 ? DuelNames.Card(card) : string.Format(DuelText("slot"), DuelNames.Card(card), slot + 1);
                        string actor = BoundName(duelRoster.Resolve(card.id, slot));
                        Row("Menu", string.Format(DuelText("binding"), name, actor), () =>
                        {
                            duelCard = card.id;
                            duelSlot = slot;
                            ShowDuelPage(DuelPage.PickActor);
                        }, Description(card)).AttachOnHoverEnter(() => Preview(card, duelRoster.Resolve(card.id, slot)));
                    }
                }
                break;
            case DuelPage.PickActor:
                AddDuelRow(DuelText("unbind"), () => AssignDuelActor(-1));
                var actors = new List<Character_Trainable>(scr_System_CampaignManager.current.AllCharacters);
                actors.RemoveAll(actor => actor == null || actor.isTemporaryActor);
                actors.Sort((a, b) => a.RefID.CompareTo(b.RefID));
                foreach (var actor in actors)
                {
                    int id = actor.RefID;
                    Row("Menu", string.Format(DuelText("actor"), actor.FullName, id), () => AssignDuelActor(id))
                        .AttachOnHoverEnter(() => Preview(duelCards.Find(c => c.id == duelCard), actor));
                }
                break;
            case DuelPage.Match:
                DrawBoard();
                RefreshCalculator();
                ClearBoardRows("Footer");
                Row("Footer", LocalizeDictionary.QueryThenParse("phone_nav_back_tooltip"), GoBack);
                Row("Footer", DuelText(debugHistory ? "hide_debug" : "debug"), () =>
                    { debugHistory = !debugHistory; logPage = 0; RebuildDuel(); });
                DrawHistory();
                if (duelHost.Busy) Row("Footer", DuelText("waiting"));
                else if (duelHost.Finished) Row("Footer", DuelText("done"), EndDuel);
                else
                {
                    Row("Footer", DuelText("leave"), () => {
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
        if (logPage > 0) Row("History", DuelText("newer"), () => { logPage--; DrawHistory(); });
        int n = 0;
        foreach (string line in duelHost.History(debugHistory))
        {
            if (n++ < logPage * 30) continue;
            if (n > (logPage + 1) * 30)
            {
                Row("History", DuelText("older"), () => { logPage++; DrawHistory(); });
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
        duelRoster ??= new EraDuelRoster();
        duelRoster.Configure(DuelCatalog.Current.AllCards);
        ShowDuelPage(DuelPage.Setup);
    }

    private void AssignDuelActor(int refId)
    {
        if (duelCard == 0) duelRoster.BindDuelist(duelSeat, refId);
        else duelRoster.Bind(duelCard, refId, duelSlot);
        GoBackInDuel();
    }

    private void PrepareDuel(bool start)
    {
        duelLibrary = DuelDecks.List();
        if (SelectedDeck(0) == null || SelectedDeck(1) == null)
        {
            ShowDuelPage(DuelPage.Setup);
            return;
        }
        {
            var ids = new HashSet<int>();
            duelCards.Clear();
            for (int seat = 0; seat < 2; seat++)
            {
                decks[seat] = DuelCatalog.Current.FromJson(SelectedDeck(seat).json);
                foreach (var card in decks[seat].data)
                {
                    bool generated = (card.type == "Token" && card.tags?.Contains("E.R.A") == true &&
                        decks[seat].data.Exists(c => c.copies > 0 && c.archetype == card.archetype))
                        || (card.id >= 79840 && card.id <= 79848 &&
                            decks[seat].data.Exists(c => c.copies > 0 && c.archetype == "狂逝の機械"));
                    if ((card.copies > 0 || generated) && ids.Add(card.id)) duelCards.Add(card);
                }
            }
            duelRoster.Configure(decks[0].data);
        }
        if (!start)
        {
            ShowDuelPage(DuelPage.Cards);
            return;
        }
        var campaign = scr_System_CampaignManager.current;
        if (campaign.ActiveDuel != null) return;
        try
        {
            duelRoster.Prepare(duelCards, EraDuelActors.FindProjection, EraDuelActors.CreateTemporary);
            bool practice = currentScreen == PhoneScreen.Practice;
            if (practice && !reflectPractice) duelRoster.IsolatePractice(campaign.CreatePracticeCopy);
            duelHost = new EraDuelHost(decks[0], decks[1], duelRoster,
                deckChoice[0], deckChoice[1], practice, !practice || reflectPractice,
                firstChoice == 2 ? Random.Range(0, 2) : firstChoice);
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

    private void AddDuelRow(string label, System.Action run, string tooltip = null)
    {
        Row("Menu", label, run, tooltip);
    }

    private sealed class DuelButton : ButtonValidator, I_ButtonClickable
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
