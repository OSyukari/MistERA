using System.Collections.Generic;
using MistEra.Duels;
using UnityEngine;

// Session state shared across the duel setup and board canvases.
// Outlives any single canvas instance and retains the live duel host.
public sealed class DuelSession
{
    public enum Page { Setup, PickDeck, Match }

    public const string PracticeRuleKey = "Duel.Practice.Ruleset";
    public const string PracticeBanKey = "Duel.Practice.Banlist";
    public const string DuelRuleKey = "Duel.Match.Ruleset";
    public const string DuelBanKey = "Duel.Match.Banlist";

    public static DuelSession Current { get; } = new DuelSession();

    public readonly string[] deckChoice = new string[2];
    public List<DuelDecks.Entry> duelLibrary;
    public int firstChoice;
    public readonly CardsDB[] decks = new CardsDB[2];
    public readonly List<CardsDB.CardInfo> duelCards = new List<CardsDB.CardInfo>();
    public Page duelPage;
    public Character_Trainable duelPlayer;
    public EraDuelRoster duelRoster;
    public EraDuelHost duelHost;
    // Core (ocgcore) duel, when both decks run on the core (v1: practice only). Owned by the campaign
    // (scr_System_CampaignManager.ActiveOcgDuelHost); practice flag, deck keys and art live on the host.
    public MistEra.Duels.Ocg.OcgDuelHost ocgHost;
    public DuelDecks.Ruleset duelRule;
    public string duelBan;
    public Character_Trainable duelOpponent;
    public bool onlineRandomOpponent;
    public string practiceBotBaseID { get; private set; }
    public bool randomDeck { get; private set; }
    private bool matchRandomDeck;
    private int matchFirstChoice;

    public void SetPracticeBot(string baseID)
    {
        practiceBotBaseID = baseID;
        scr_System_CampaignManager.current.PracticeBotBaseID = baseID;
    }

    public void SetFirstChoice(int choice, bool practice)
    {
        firstChoice = choice;
        if (practice) scr_System_CampaignManager.current.PracticeFirstChoice = choice;
        else matchFirstChoice = choice;
    }

    public void SetRandomDeck(bool enabled, bool practice)
    {
        randomDeck = enabled;
        if (practice) scr_System_CampaignManager.current.PracticeRandomDeck = enabled;
        else matchRandomDeck = enabled;
    }

    public void SelectDeck(int seat, string key, bool practice)
    {
        var campaign = scr_System_CampaignManager.current;
        deckChoice[seat] = key;
        duelLibrary = null;
        if (seat == 0) campaign.LastPlayerDeckKey = key;
        else
        {
            if (practice) campaign.LastOpponentDeckKey = key;
            else campaign.LastMatchOpponentDeckKey = key;
            SetRandomDeck(false, practice);
        }
    }

    public void LoadSetupConfig(bool practice)
    {
        // Practice and Duel each remember their own choice.
        duelRule = PlayerPrefs.GetInt(practice ? PracticeRuleKey : DuelRuleKey) == (int)DuelDecks.Ruleset.NoRules
            ? DuelDecks.Ruleset.NoRules : DuelDecks.Ruleset.MasterRule;
        duelBan = DuelDecks.NormalizeBanlist(PlayerPrefs.GetString(practice ? PracticeBanKey : DuelBanKey,
            DuelDecks.CampaignDefaultBanlist()));

        var campaign = scr_System_CampaignManager.current;
        practiceBotBaseID = campaign.PracticeBotBaseID;
        firstChoice = practice ? campaign.PracticeFirstChoice : matchFirstChoice;
        randomDeck = practice ? campaign.PracticeRandomDeck : matchRandomDeck;
        deckChoice[0] = campaign.LastPlayerDeckKey;
        deckChoice[1] = practice ? campaign.LastOpponentDeckKey : campaign.LastMatchOpponentDeckKey;
        duelLibrary = null;
        // Retain readable selections across rule changes, but leave missing slots empty.
        for (int seat = 0; seat < deckChoice.Length; seat++)
            if (SelectedDeck(seat) == null) deckChoice[seat] = null;
    }

    public void SaveSetupConfig(bool practice, DuelDecks.Ruleset rule, string ban)
    {
        duelRule = rule;
        duelBan = ban;
        PlayerPrefs.SetInt(practice ? PracticeRuleKey : DuelRuleKey, (int)rule);
        PlayerPrefs.SetString(practice ? PracticeBanKey : DuelBanKey, ban);
        PlayerPrefs.Save();
    }

    public void PrepareSession(Character_Trainable player, scr_Menu_DuelCanvas.DuelSetupConfig config)
    {
        var campaign = scr_System_CampaignManager.current;
        if (duelPlayer != player) LoadDuelSession(player);
        if (campaign.ActiveDuel == null && duelHost == null && campaign.ActiveOcgDuelHost == null && ocgHost == null)
        {
            if (!config.practice && config.opponent != null)
            {
                duelOpponent = config.opponent;
                onlineRandomOpponent = false;
            }
            duelPage = Page.Setup;
            if (config.playerDeck != null) SelectDeck(0, config.playerDeck, config.practice);
            LoadSetupConfig(config.practice);
        }
    }

    public DuelDecks.Entry SelectedDeck(int seat)
    {
        if (string.IsNullOrEmpty(deckChoice[seat])) return null;
        // A null first argument asks List to parse the entire library.
        duelLibrary ??= DuelDecks.List(deckChoice[0] ?? deckChoice[1], deckChoice[1]);
        return duelLibrary.Find(d => d.loadError == null && d.key == deckChoice[seat]);
    }

    public void DetachDuel()
    {
        duelHost?.StopCombo();
        duelHost?.StopPracticePlanning();
        duelHost = null;
        // The campaign owns a core duel (it is saved and restored there); detaching only forgets it here.
        ocgHost = null;
    }

    // Ends the core duel for good: the campaign drops (and disposes) it.
    public void EndOcgDuel()
    {
        if (ocgHost == null) return;
        var campaign = scr_System_CampaignManager.current;
        if (campaign != null && campaign.ActiveOcgDuelHost == ocgHost) campaign.SetOcgDuelHost(null);
        else ocgHost.Dispose();
        ocgHost = null;
    }

    // The deck builder state to reopen when a test hand duel ends.
    public sealed class BuilderResume
    {
        public DuelDecks.Entry deck;
        public DuelDecks.Draft draft;
        public List<CardsDB.CardInfo> hand;
        public bool combo;
    }

    public BuilderResume builderResume;

    // Drops the deck builder's test hand duel and its card characters, leaving the session at the setup.
    // False when no test hand duel is running.
    public bool DiscardTestDuel()
    {
        if (ocgHost == null || !ocgHost.Transient) return false;
        var campaign = scr_System_CampaignManager.current;
        EndOcgDuel();
        if (campaign != null && duelRoster != null)
        {
            foreach (var actor in duelRoster.CardActors()) campaign.ParkInReserve(actor);
            duelRoster.Release(campaign.RemoveDuelActor);
        }
        duelRoster = new EraDuelRoster();
        duelRoster.Configure(DuelCatalog.Current.AllCards);
        duelLibrary = null;
        decks[0] = decks[1] = null;
        duelPage = Page.Setup;
        return true;
    }

    // A character BOT can be a reserve resident even when neither deck contains its card.
    public void SetParticipantsAwake(scr_System_CampaignManager campaign, bool awake)
    {
        void Set(Character_Trainable actor)
        {
            if (actor == null) return;
            if (awake) campaign.WakeInReserve(actor);
            else campaign.ParkInReserve(actor);
        }
        Set(duelRoster.ResolveDuelist(1));
        foreach (var actor in duelRoster.CardActors()) Set(actor);
    }

    public void ReleaseDuelActors()
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || campaign.Player != duelPlayer || duelRoster == null) return;
        bool legacy = campaign.ActiveDuel?.roster == duelRoster;
        if (!legacy && (ocgHost == null || campaign.ActiveOcgDuelHost != ocgHost)) return;
        SetParticipantsAwake(campaign, false);
        duelRoster.Release(campaign.RemoveDuelActor);
        if (legacy) campaign.SetDuelHost(null);
    }

    public void LoadDuelSession(Character_Trainable player)
    {
        // Keep the live host while the phone is closed or an event takes focus.
        // RefIDs are campaign-local, so never reuse a roster after loading another player.
        if (duelPlayer != player)
        {
            DetachDuel();
            duelPlayer = player;
            duelHost = scr_System_CampaignManager.current.ActiveDuelHost;
            duelRoster = duelHost?.Save.roster ?? scr_System_CampaignManager.current.ActiveOcgRoster ?? new EraDuelRoster();
            duelRoster.Configure(DuelCatalog.Current.AllCards);
            firstChoice = matchFirstChoice = 0;
            randomDeck = matchRandomDeck = false;
            practiceBotBaseID = null;
            duelPage = Page.Setup;
            duelOpponent = null;
            onlineRandomOpponent = false;
            deckChoice[0] = deckChoice[1] = null;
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
                duelPage = Page.Match;
            }
            ocgHost = duelHost == null ? scr_System_CampaignManager.current.ActiveOcgDuelHost : null;
            if (ocgHost != null)
            {
                if (!string.IsNullOrEmpty(ocgHost.FirstModule)) deckChoice[0] = ocgHost.FirstModule;
                if (!string.IsNullOrEmpty(ocgHost.SecondModule)) deckChoice[1] = ocgHost.SecondModule;
                firstChoice = ocgHost.FirstSeat;
                duelPage = Page.Match;
            }
        }
    }

    public bool CanOppose(Character_Trainable actor) =>
        actor != null && !actor.isTemporaryActor && duelPlayer != null && actor.RefID != duelPlayer.RefID;

    public Character_Trainable SelectedOpponent(scr_System_CampaignManager campaign)
    {
        if (!CanOppose(duelOpponent) || campaign == null ||
            !ReferenceEquals(campaign.FindInstanceByID(duelOpponent.RefID), duelOpponent))
            duelOpponent = null;
        return duelOpponent;
    }
}
