using System.Collections.Generic;
using MistEra.Duels;
using MistEra.Duels.Ocg;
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

    public static bool CanStartMatch(bool ocgSupported, bool randomOpponentDeck, int tournamentPoolCount) =>
        ocgSupported && (!randomOpponentDeck || tournamentPoolCount > 0);

    public readonly string[] deckChoice = new string[2];
    public List<DuelDecks.Entry> duelLibrary;
    public int firstChoice;
    public readonly CardsDB[] decks = new CardsDB[2];
    public readonly List<CardsDB.CardInfo> duelCards = new List<CardsDB.CardInfo>();
    public readonly List<CardsDB.CardInfo> opponentCards = new List<CardsDB.CardInfo>();
    public Page duelPage;
    public Character_Trainable duelPlayer;
    public EraDuelRoster duelRoster;
    public OcgDuelHost ocgHost
    {
        get => ocgEventHost;
        set => AttachOcgEvents(value);
    }
    public DuelDecks.Ruleset duelRule;
    public string duelBan;
    private Character_Trainable duelOpponent;
    public bool onlineRandomOpponent { get; private set; }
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
        if (!practice && onlineRandomOpponent) return;
        randomDeck = enabled;
        if (practice) scr_System_CampaignManager.current.PracticeRandomDeck = enabled;
        else matchRandomDeck = enabled;
    }

    public void SelectDeck(int seat, string key, bool practice)
    {
        if (seat == 1 && !practice && onlineRandomOpponent) return;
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
        randomDeck = practice ? campaign.PracticeRandomDeck : onlineRandomOpponent || matchRandomDeck;
        deckChoice[0] = campaign.LastPlayerDeckKey;
        deckChoice[1] = practice ? campaign.LastOpponentDeckKey : onlineRandomOpponent ? null : campaign.LastMatchOpponentDeckKey;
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
        CustomCards.RefreshPlayer(player);
        duelLibrary = null;
        var campaign = scr_System_CampaignManager.current;
        if (duelPlayer != player) LoadDuelSession(player);
        // The entry point determines the next setup, never the participants of a live duel.
        // A destroyed dialogue target must not be mistaken for a phone request.
        if (!config.practice || campaign.ActiveOcgDuelHost == null)
        {
            duelOpponent = config.practice ? null : config.opponent;
            onlineRandomOpponent = !config.practice && ReferenceEquals(config.opponent, null);
        }
        if (campaign.ActiveOcgDuelHost == null && ocgHost == null)
        {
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
        if (ocgHost == null || campaign.ActiveOcgDuelHost != ocgHost) return;
        SetParticipantsAwake(campaign, false);
        duelRoster.Release(campaign.RemoveDuelActor);
    }

    public void LoadDuelSession(Character_Trainable player)
    {
        // Keep the live host while the phone is closed or an event takes focus.
        // RefIDs are campaign-local, so never reuse a roster after loading another player.
        if (duelPlayer != player)
        {
            DetachDuel();
            duelPlayer = player;
            duelRoster = scr_System_CampaignManager.current.ActiveOcgRoster ?? new EraDuelRoster();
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
            ocgHost = scr_System_CampaignManager.current.ActiveOcgDuelHost;
            if (ocgHost != null)
            {
                if (!string.IsNullOrEmpty(ocgHost.FirstModule)) deckChoice[0] = ocgHost.FirstModule;
                if (!string.IsNullOrEmpty(ocgHost.SecondModule)) deckChoice[1] = ocgHost.SecondModule;
                firstChoice = ocgHost.FirstSeat;
                duelPage = Page.Match;
            }
        }
    }

    private bool CanOppose(Character_Trainable actor) =>
        actor != null && !actor.isTemporaryActor && duelPlayer != null && actor.RefID != duelPlayer.RefID;

    public Character_Trainable SelectedOpponent(scr_System_CampaignManager campaign)
    {
        if (!CanOppose(duelOpponent) || campaign == null ||
            !ReferenceEquals(campaign.FindInstanceByID(duelOpponent.RefID), duelOpponent))
            duelOpponent = null;
        return duelOpponent;
    }

    // Setup, test-hand and board canvases share this listener and queue for the
    // lifetime of the live host, even while a log or choice hides the board.
    private EraDuelEvents.ShadowHistory shadowHistory;
    private OcgDuelHost ocgEventHost;

    private void AttachOcgEvents(OcgDuelHost host)
    {
        if (ocgEventHost == host) return;
        if (ocgEventHost != null)
        {
            ocgEventHost.StageNotified -= OnOcgStageNotified;
            if (ocgEventHost.Duel != null) ocgEventHost.Duel.EraSource = null;
        }
        waitingOcgEvents.Clear();
        shadowHistory = default;
        runningOcgEvent = false;
        ocgEventHost = host;
        if (host == null) return;
        duelRoster?.RestoreWind();
        host.StageNotified += OnOcgStageNotified;
        if (duelRoster != null && duelRoster.ResolveDuelist(0) == null && duelPlayer != null)
        {
            duelRoster.BindDuelist(0, duelPlayer.RefID);
            if (host.OpponentRefId >= 0) duelRoster.BindDuelist(1, host.OpponentRefId);
        }
        if (host.Duel != null)
        {
            host.Duel.EraSource = (key, corePlayer, code) =>
            {
                int ownerSeat = host.CoreToSeat(corePlayer);
                var owner = duelRoster?.ResolveDuelist(ownerSeat) ?? (ownerSeat == 0 ? duelPlayer : null);
                if (key == "tentacle_births") return owner?.tentacleBirths ?? 0;
                if (key == "duelist_aroused") return duelRoster?.IsOcgAroused(duelRoster.DuelistBody(ownerSeat)) == true ? 1 : 0;
                if (key == "wind_rank")
                {
                    var body = duelRoster?.DuelistBody(ownerSeat);
                    return duelRoster?.HasDefinedActor(body) == true && EraDuelRoster.ExactGender(body) != "Male"
                        && body.Body?.HasBodyTag("anus") == true ? body.GetSkillLevel("skill_sensitivity_A") : -1;
                }
                if (key == "pilica_stage8:0" || key == "pilica_stage8:1" || key == "pilica_stage8")
                {
                    int sourceSeat = key == "pilica_stage8" ? -1 : host.CoreToSeat(key[key.Length - 1] - '0');
                    return EraDuelEvents.CanApplyPilicaStageEight(duelRoster?.Resolve(59554, ownerSeat: sourceSeat),
                        duelRoster?.Resolve((int)code, ownerSeat: ownerSeat), duelRoster) ? 1 : 0;
                }
                if (key == "defined_actor" || key == "sensitivity_a")
                {
                    var actor = code == OcgDuelHost.DuelistAvatarSeat0 || code == DeckCatalog.PlayerCardId
                        ? duelRoster?.ResolveDuelist(0) ?? duelPlayer
                        : code == OcgDuelHost.DuelistAvatarSeat1 ? duelRoster?.ResolveDuelist(1) :
                            duelRoster?.Resolve((int)code, ownerSeat: ownerSeat);
                    if (key == "sensitivity_a") return actor?.GetSkillLevel("skill_sensitivity_A") ?? 0;
                    return duelRoster?.HasDefinedActor(actor) == true ? 1 : 0;
                }
                if (key == "duelist_attribute") return (int)host.DuelistAttribute(ownerSeat);
                if ((key == "duelist_stats" || key == "duelist_attack") && owner != null)
                {
                    // Practice actors carry their own body, but the original player owns the saved card.
                    var edits = (ownerSeat == 0 ? duelPlayer ?? owner : owner).SavedCardOverrides;
                    var (attack, level) = DuelistCardStats.Effective(owner.Body?.Size_P?.ID, edits);
                    bool eligible = owner.Body?.HasBodyTag("penis") == true;
                    if (key == "duelist_attack")
                    {
                        if (!eligible) return -1;
                        if (code == DeckCatalog.PlayerCardId || code == OcgDuelHost.DuelistAvatarSeat0 ||
                            code == OcgDuelHost.DuelistAvatarSeat1) return attack + 1;
                        return OcgLibrary.TryGetCard(code, out var row) ? System.Math.Max(0, row.atk) + 1 : -1;
                    }
                    int gender = OcgEraCards.GenderCode(EraDuelRoster.ExactGender(owner));
                    return attack | (level << 16) | (gender << 24) | (eligible ? 1 << 26 : 0);
                }
                if (key == "opp_permission_count")
                {
                    var opp = duelRoster?.ResolveDuelist(1 - ownerSeat);
                    return PermissionService.CountGrantedPermissions(opp, owner);
                }
                if (key == "pulsate_meshachrer_counter")
                {
                    var actor = ResolveCardIdentity((int)code, ownerSeat);
                    EraDuelEvents.PulsateMeshachrerProfile(actor, owner, out _, out _, out _, out bool gain);
                    return gain ? 1 : 0;
                }
                if (key == "spirit_seller_draw")
                {
                    if (owner == null || code == 0) return 1;
                    var actor = ResolveCardIdentity((int)code, ownerSeat);
                    if (actor == null || actor == owner) return 1;
                    int perms = PermissionService.CountGrantedPermissions(actor, owner);
                    int obedience = 0;
                    var rel = actor.Relationships?.PeekRelationshipWith(owner);
                    if (rel != null)
                    {
                        obedience = (int)(rel.Trust / 50f) + (int)(rel.Fear / 50f);
                        var attitude = actor.GetCurrentAttitude();
                        if (attitude != null)
                            obedience += System.Math.Max(0, attitude.GetObedienceMod(rel));
                    }
                    return System.Math.Max(0, (perms + System.Math.Max(0, obedience)) / 3);
                }
                if (key == "pot_of_lust_sex_accepted")
                {
                    var opp = duelRoster?.ResolveDuelist(1 - ownerSeat);
                    var control = scr_System_CentralControl.current;
                    var campaign = scr_System_CampaignManager.current;
                    var serializer = scr_System_Serializer.current;
                    if (owner == null || opp == null || opp == owner || opp.isTemporaryActor ||
                        control == null || control.isSafeMode || campaign == null || serializer == null ||
                        campaign.FindInstanceByID(owner.RefID) != owner || campaign.FindInstanceByID(opp.RefID) != opp)
                        return 0;
                    var cmd = serializer.GetByNameOrID_COM("com_sex_finger_insert_V");
                    if (cmd == null || cmd.requirements == null || cmd.requirements.requirement == null) return 0;
                    List<string> tooltip = null;
                    bool ok = cmd.requirements.requirement.Validate(ref tooltip,
                        new List<Character_Trainable> { owner },
                        new List<Character_Trainable> { opp },
                        out _);
                    return ok ? 1 : 0;
                }
                if (key == "argostars_bond" || key == "argostars_fallen")
                {
                    if (owner == null || code == 0) return 0;
                    var actor = ResolveCardIdentity((int)code, ownerSeat);
                    if (actor == null || actor == owner) return 0;
                    int perms = PermissionService.CountGrantedPermissions(actor, owner);
                    var rel = actor.Relationships?.PeekRelationshipWith(owner);
                    if (key == "argostars_fallen")
                        return (rel != null && rel.HasPermission_Intimacy_High()) || perms >= 4 ? 1 : 0;
                    int bond = System.Math.Min(8, perms);
                    if (rel != null)
                    {
                        float peak = System.Math.Max(rel.Goodwill, rel.Fear);
                        if (peak >= 100f) bond += 5;
                        else if (peak >= 80f) bond += 4;
                        else if (peak >= 60f) bond += 3;
                        else if (peak >= 40f) bond += 2;
                        else if (peak >= 20f) bond += 1;
                        if (rel.Trust >= 70f) bond += 2;
                        else if (rel.Trust >= 30f) bond += 1;
                        if (rel.Desire >= 70f) bond += 2;
                        else if (rel.Desire >= 30f) bond += 1;
                        if (rel.HasPermission_Intimacy_High()) bond += 2;
                        if (rel.HasPermission_Intimacy_Medium()) bond += 2;
                    }
                    int corruption = actor.Relationships != null ? actor.Relationships.Corruption : 0;
                    if (corruption >= 70) bond += 2;
                    else if (corruption >= 30) bond += 1;
                    return System.Math.Max(0, System.Math.Min(20, bond));
                }
                return 0;
            };
        }
    }

    private readonly Queue<(string text, int seat, int[] values, int[] cards)> waitingOcgEvents = new();
    private bool runningOcgEvent, pumpingOcgEvents;
    public bool OcgEventsPending => runningOcgEvent || pumpingOcgEvents || waitingOcgEvents.Count != 0;

    private void OnOcgStageNotified(string text, int seat, int[] values)
    {
        if (text == "player_counter")
        {
            if ((uint)seat > 1 || values == null || values.Length < 2 || values[0] <= 0 || values[1] != 0x1e08) return;
            // A preceding sugar_drug action may still be waiting for the player to advance it.
            waitingOcgEvents.Enqueue((text, seat, values, null));
            PumpOcgEvents();
            return;
        }
        if (string.IsNullOrEmpty(text) || !text.StartsWith("duel:")) return;
        EraDuelTiming.Notified(text);
        // A chain can emit multiple events before the player advances the first log.
        // Keep later snapshots inert until the prior AP has finished using its actors.
        waitingOcgEvents.Enqueue((text, seat, values, ocgEventHost.CopyEventCards()));
        PumpOcgEvents();
    }

    private void PumpOcgEvents()
    {
        if (pumpingOcgEvents || runningOcgEvent || ocgEventHost == null) return;
        pumpingOcgEvents = true;
        try
        {
            while (!runningOcgEvent && waitingOcgEvents.Count > 0)
            {
                var ev = waitingOcgEvents.Dequeue();
                if (ev.text == "player_counter") LogHappyCounter(ev.seat, ev.values[0]);
                else DispatchOcgEvent(ev.text, ev.seat, ev.values, ev.cards);
            }
        }
        finally { pumpingOcgEvents = false; }
    }

    private void LogHappyCounter(int seat, int amount)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return;
        var name = duelRoster?.ResolveDuelist(seat)?.FirstName;
        if (string.IsNullOrEmpty(name)) name = seat == 0 ? "P1" : "P2";
        string line = string.Format(LocalizeDictionary.QueryThenParse("duel_Board_happy_gain"), name, amount);
        // Event completion can run before the queued narration and AP report reach the log.
        var update = scr_UpdateHandler.current;
        if (campaign.CurrentViewMode != ViewMode.View_Logs) campaign.ChangeCurrentViewMode(ViewMode.View_Logs);
        if (update.HasPendingEventCallbacks) update.AddEventCallback(() => campaign.AddLog(-1, line));
        else campaign.AddLog(-1, line);
    }

    public bool TouchSuspended => EraDuelTouch.Active;

    public bool HasTouchStatus(int seat, byte location, int sequence) =>
        ocgHost?.TouchSnapshot(seat, location, sequence) != null;

    private bool TouchReady => ocgHost != null && !ocgHost.Transient && ocgHost.AwaitingHuman &&
        scr_System_CampaignManager.current?.ActiveOcgDuelHost == ocgHost && duelRoster != null &&
        !TouchSuspended && !OcgEventsPending &&
        scr_System_CentralControl.current?.isSafeMode == false;

    public bool CanTouch(int seat, byte location, int sequence)
    {
        if (!TouchReady) return false;
        var records = ocgHost.TouchSnapshot(seat, location, sequence, out int ownerSeat);
        return records != null && records[2] > 0 &&
            EraDuelTouch.CanStart(ResolveCardIdentity(records[1], ownerSeat));
    }

    public bool TryBeginTouch(int seat, byte location, int sequence, System.Action resume)
    {
        if (resume == null || !CanTouch(seat, location, sequence)) return false;
        var shown = ocgHost.TouchSnapshot(seat, location, sequence, out int shownOwner);
        var current = ocgHost.TouchSnapshot(seat, location, sequence, out int currentOwner, refresh: true);
        if (current == null || currentOwner != shownOwner || current[2] != shown[2] || current[1] != shown[1]) return false;
        var body = CardBody(current, 0, currentOwner);
        return body != null && EraDuelTouch.TryStart(body, resume);
    }

    Character_Trainable ResolveCardIdentity(int code, int ownerSeat = -1)
    {
        if (code == 0) return null;
        if (code == OcgDuelHost.DuelistAvatarSeat0 || code == DeckCatalog.PlayerCardId) return duelRoster?.ResolveDuelist(0) ?? scr_System_CampaignManager.current?.Player;
        if (code == OcgDuelHost.DuelistAvatarSeat1) return duelRoster?.ResolveDuelist(1);
        if (duelRoster != null)
        {
            var actor = duelRoster.Resolve(code, ownerSeat: ownerSeat);
            if (actor != null || duelRoster.Isolated || duelRoster.OwnerScoped) return actor;
        }
        var card = scr_Menu_DuelCanvas.OcgCard((uint)code);
        return card != null ? EraDuelActors.FindProjection(EraDuelActors.Identity(card)) : null;
    }

    Character_Trainable CardBody(IReadOnlyList<int> records, int offset, int? touchOwner = null)
    {
        int code = records[offset + 1];
        int packed = records[offset + 3];
        var identity = ResolveCardIdentity(code, touchOwner ?? ocgHost?.RecordOwner(packed) ?? -1);
        if (records[offset + 2] <= 0) return duelRoster?.UnnumberedActor(code, identity);
        string gender = OcgEraCards.GenderName(packed & 255);
        List<string> providers = null;
        for (int j = offset + 5; j < records.Count && records[j] is -3 or -4; j += 5)
        {
            if (records[j + 2] != records[offset + 2]) break;
            var provider = scr_Menu_DuelCanvas.OcgCard((uint)records[j + 1]);
            EraCardTags.Add(ref providers, records[j] == -3 ? provider?.eraEquipTargetTags : provider?.eraEquippedCardTags);
        }
        return duelRoster.BodyActor(records[offset + 2], identity, gender, (packed >> 8) & 0xffff,
            scr_Menu_DuelCanvas.OcgCard((uint)records[offset + 4]), providers);
    }

    private void DispatchOcgEvent(string text, int seat, int[] values, IReadOnlyList<int> records)
    {
        int sep = text.IndexOf(':', 5);
        if (sep <= 5 || sep >= text.Length - 1) return;
        if (!int.TryParse(text.Substring(5, sep - 5), out int cardId)) return;
        string trigger = text.Substring(sep + 1);
        EraDuelTiming.Mark("dispatch");
        var cm = scr_System_CampaignManager.current;
        if (cm == null) return;

        int sourceCode = values != null && values.Length > 0 ? values[0] : cardId;
        int counters = values != null && values.Length > 1 ? values[1] : 0;
        int targetCount = values != null && values.Length > 2 ? values[2] : 0;

        Character_Trainable ResolveCardActor(int code, int originalSeat) =>
            duelRoster?.UnnumberedActor(code, ResolveCardIdentity(code, originalSeat));

        // Read the event-time snapshot. The board can already have moved, reset or
        // concealed these cards by the time the core yields its messages.
        bool snapshot = records != null && records.Count > 0 && duelRoster != null;
        Character_Trainable Participant(int offset) => CardBody(records, offset);

        Character_Trainable source = null;
        bool suppliedSource = false;
        int effectOwner = -1;
        var targets = new List<Character_Trainable>();
        var females = new List<Character_Trainable>();
        var males = new List<Character_Trainable>();
        int suppliedTargets = 0;
        if (snapshot)
        {
            for (int i = 0; i < records.Count; i += 5)
            {
                int role = records[i];
                if (role < -2) continue;
                if (role >= 0 && effectOwner < 0 && (records[i + 1] == cardId || records[i + 4] == cardId))
                    effectOwner = ocgHost.RecordOwner(records[i + 3]);
                var actor = Participant(i);
                if (role == 0) { source = actor; suppliedSource = true; }
                else if (role > 0)
                {
                    suppliedTargets = role;
                    if (actor != null && !targets.Contains(actor)) targets.Add(actor);
                }
                else if (actor != null)
                {
                    int gender = records[i + 3] & 255;
                    if (gender == 1 || gender == 3) females.Add(actor);
                    else if (gender == 2) males.Add(actor);
                }
            }
        }
        if (!suppliedSource) source = ResolveCardActor(sourceCode, seat);
        if (values != null)
        {
            for (int i = suppliedTargets; i < targetCount && 3 + i * 2 + 1 < values.Length; i++)
            {
                int coreOwner = values[3 + i * 2];
                var t = ResolveCardActor(values[3 + i * 2 + 1],
                    (uint)coreOwner <= 1 ? ocgEventHost.CoreToSeat(coreOwner) : -1);
                if (t != null && !targets.Contains(t)) targets.Add(t);
            }
        }
        if (cardId == 59740 && trigger == "reaction")
        {
            if ((uint)seat > 1 || duelRoster == null || source == null) return;
            targets.Clear();
            duelRoster.AddLubellionSaints(ocgEventHost.InitialDeckCodes(seat), targets, seat);
            if (targets.Count == 0) return;
        }
        var owner = seat >= 0 ? duelRoster?.DuelistBody(seat) : null;
        var opponent = seat >= 0 ? duelRoster?.DuelistBody(1 - seat) : null;
        // A monster always supplies a target pair, even if its actor cannot be resolved.
        if (trigger == "sugar_drug" && targetCount == 0 && opponent != null)
            targets.Add(opponent);
        // Apply once on committed notifications, never during replay or hand testing.
        if (ocgEventHost?.Transient == false && counters > 0 &&
            ((cardId == 79875 && trigger == "relics") || (cardId == 99721 && (trigger == "master" || trigger == "unit"))))
        {
            var recipient = trigger == "unit" ? (targets.Count == 0 ? null : targets[0]) : owner;
            var stats = recipient?.Stats;
            float fraction = System.Math.Min(counters, 1000) / 1000f;
            stats?.Energy?.ModValue(stats.Energy.MaxValue * fraction);
            stats?.Stamina?.ModValue(stats.Stamina.MaxValue * fraction);
        }
        if (targets.Count == 0 && cardId == 79651 && trigger == "den" && opponent != null)
            targets.Add(opponent);
        if (cardId == 0 && trigger == "arousal_clear")
        {
            if (!snapshot && duelRoster != null)
                foreach (var t in targets) duelRoster.SetOcgArousal(t, false);
            return;
        }
        if (!snapshot && cardId == 0 && trigger == "arousal_set" && duelRoster != null)
        {
            foreach (var t in targets) duelRoster.SetOcgArousal(t, true);
        }
        // Avatar summons still have a board status when there is no controlled
        // character to participate in a machine-to-duelist event.
        if (cardId == 0 && trigger == "arousal_set" && sourceCode == 39913 &&
            duelRoster?.HasDefinedActor(source) != true) return;
        if (cardId == 0 && trigger.StartsWith("mat_generic_", System.StringComparison.Ordinal) && source != null)
            targets.RemoveAll(t => t == null || t == source || t.RefID == source.RefID);
        var selfActor = source ?? owner ?? duelRoster?.DuelistBody(0);
        if (selfActor == null) return;

        if (!snapshot && ocgHost != null)
        {
            for (int p = 0; p < 2; p++)
            {
                var pl = ocgHost.Board.Players[p];
                if (pl == null) continue;
                for (int i = 0; i < pl.MZone.Length; i++)
                {
                    var mc = pl.MZone[i];
                    if (mc == null || mc.Code == 0) continue;
                    var a = ResolveCardActor((int)mc.Code, ocgHost.CoreToSeat(mc.Owner));
                    if (a == null) continue;
                    string g = EraDuelRoster.ExactGender(a);
                    if ((g == "Female" || g == "Futanari") && !females.Contains(a)) females.Add(a);
                    else if (g == "Male" && !males.Contains(a)) males.Add(a);
                }
            }
        }

        var all = new List<Character_Trainable>();
        if (source != null) all.Add(source);
        foreach (var t in targets) if (!all.Contains(t)) all.Add(t);
        if (owner != null && !all.Contains(owner)) all.Add(owner);
        if (opponent != null && !all.Contains(opponent)) all.Add(opponent);
        foreach (var f in females) if (!all.Contains(f)) all.Add(f);
        foreach (var m in males) if (!all.Contains(m)) all.Add(m);

        var scopes = new Dictionary<string, List<Character_Trainable>>
        {
            ["duelSource"] = source != null ? new List<Character_Trainable> { source } : new List<Character_Trainable>(),
            ["duelTargets"] = targets,
            ["duelOwner"] = owner != null ? new List<Character_Trainable> { owner } : new List<Character_Trainable>(),
            ["duelOpponent"] = opponent != null ? new List<Character_Trainable> { opponent } : new List<Character_Trainable>(),
            ["duelFieldFemales"] = females,
            ["duelFieldMales"] = males,
            ["duelAll"] = all
        };
        var append = new Dictionary<string, List<string>>
        {
            ["duelCardId"] = new List<string> { cardId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            ["duelTrigger"] = new List<string> { trigger },
            ["duelCounters"] = new List<string> { counters.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            ["duelCardName"] = new List<string> { DuelNames.Card(cardId == 0 ? sourceCode : cardId, (cardId == 0 ? sourceCode : cardId).ToString(System.Globalization.CultureInfo.InvariantCulture)) }
        };
        if (cardId is 59781 or 59782 or 39903)
            append["duelEffectOwner"] = new List<string> { (effectOwner < 0 ? seat : effectOwner).ToString() };
        if (targetCount >= 1 && values != null && values.Length > 4)
            append["duelTargetCardId"] = new List<string> { values[4].ToString(System.Globalization.CultureInfo.InvariantCulture) };
        // S1-B1/S1-B2. Use the event-time result from c79530 because the next monster may already have
        // changed the counter total on the board. Captives set bit 0; both captives and Meshachrer set bit 1 on gain.
        if (cardId == 79530 && trigger == "reaction" && targetCount == 1 && values.Length == 6)
            EraDuelEvents.PulsateCaptive(append, values[5], targets.Count == 1 ? targets[0] : null, opponent);
        // Pulsate slave_torment (ERB L505): bit 0 marks a female monster originally owned by the opponent.
        if (cardId == 79530 && trigger == "slave_torment" && targetCount == 0 && values.Length == 4 && (values[3] & 1) != 0)
            append["pulsateStolen"] = new List<string> { "1" };
        // 199631 direct (ERB L515-527): bit 0 = opponent (1-tp, MASTER/receiver) is attacking player.
        if (cardId == 199631 && trigger == "direct" && targetCount == 0 && values.Length == 4 && (values[3] & 1) != 0)
            append["mcAttackerSide"] = new List<string> { "owner" };
        // 199631 directRide/directSolo (ERB L731-753): bit 0 = affected duelist LP<=0, bit 1 = other<1500, bit 2 = opponent LP<=0.
        if (cardId == 199631 && trigger is "directRide" or "directSolo" && targetCount == 0 && values.Length == 4)
        {
            if ((values[3] & 1) != 0) append["mcTargetDefeated"] = new List<string> { "1" };
            if ((values[3] & 2) != 0) append["mcLowDamage"] = new List<string> { "1" };
            if ((values[3] & 4) != 0) append["mcMasterDefeated"] = new List<string> { "1" };
        }
        // A multi-recipient scene carries framing bits after its one owner/code pair.
        if (targetCount == 1 && values.Length == 6 && (trigger == "living_part"
            || (cardId == 39651 && trigger is "heal" or "heal_master")
            || (cardId == 99631 && trigger is "convert" or "convert_solo")))
        {
            if ((values[5] & 1) != 0) append["skipOpening"] = new List<string> { "1" };
            if ((values[5] & 2) != 0) append["skipClosing"] = new List<string> { "1" };
        }
        if (opponent != null && !shadowHistory.Prepare(cardId, trigger, seat, counters, ocgEventHost.Duel.Turn, append)) return;
        if (cardId == 0 && trigger.StartsWith("mat_", System.StringComparison.Ordinal))
        {
            append["duelSummonKind"] = new List<string> { OcgSummonKindKey(counters) };
            append["duelRandom2"] = new List<string> { Random.Range(0, 2).ToString(System.Globalization.CultureInfo.InvariantCulture) };
            append["duelRandom3"] = new List<string> { Random.Range(0, 3).ToString(System.Globalization.CultureInfo.InvariantCulture) };
            // 指定素材イベント.ERB L295–304: Marfas summons Martha (2104) caressing all 4 sisters (2100..2103) in order.
            if (trigger == "mat_catharsister_marfas")
            {
                for (int i = 0; i < 4; i++)
                {
                    var sister = i < targets.Count ? targets[i] : null;
                    bool eligible = sister != null && source != null && sister != source && sister.RefID != source.RefID
                        && (duelRoster == null || duelRoster.HasDefinedActor(source) || duelRoster.HasDefinedActor(sister));
                    scopes["matSister" + i] = eligible ? new List<Character_Trainable> { sister } : new List<Character_Trainable>();
                    append["matSister" + i + "Ready"] = new List<string> { eligible ? "1" : "0" };
                }
            }
        }
        var host = ocgEventHost;
        runningOcgEvent = true;
        void FightBack()
        {
            if (host != ocgEventHost) return;
            waitingOcgEvents.Clear();
            // Resolve the seat occupant, not the physical card body. Practice uses its own copy.
            if (!host.Transient) duelRoster.ResolveDuelist(0)?.Stats?.Stamina?.SetValue(0);
            host.EndNephilimFight();
        }
        void Finished()
        {
            if (host != ocgEventHost) return;
            runningOcgEvent = false;
            PumpOcgEvents();
        }
        EraDuelTiming.Mark("participants ready");
        if (!EraDuelEvents.TryStartTrigger(selfActor, scopes, append, Finished, null,
            reason => Debug.LogWarning($"[OcgDuelTrigger skipped] card={cardId} trigger={trigger} source={source?.FirstName ?? "none"} targets={targets.Count}: {reason}"),
            allowSafeMode: cardId == 0 && IsSfwMaterialTrigger(trigger), roster: duelRoster,
            onNephilimFightBack: cardId == 59532 && trigger == "torment" && seat == 1 ? FightBack : null)) Finished();
    }

    private static string OcgSummonKindKey(int kind)
    {
        switch (kind)
        {
            case 1: return "fusion";
            case 2: return "synchro";
            case 3: return "xyz";
            case 4: return "link";
            case 5: return "ritual";
            default: return "special";
        }
    }

    private static bool IsSfwMaterialTrigger(string trigger)
    {
        switch (trigger)
        {
            case "mat_exo_elis":
            case "mat_exo_stella":
            case "mat_exo_sophia":
            case "mat_exo_irene":
            case "mat_exo_martha":
            case "mat_cry_elis":
            case "mat_cry_stella":
            case "mat_cry_sophia":
            case "mat_cry_irene":
            case "mat_albaz_ecclesia":
            case "mat_aluber_ecclesia":
            case "mat_fiendsmith_crysister":
            case "mat_vaalmonica_lascivia":
                return true;
            default:
                return false;
        }
    }
}
