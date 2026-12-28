using System.Collections.Generic;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using UnityEngine;
using UnityEngine.UI;
using BoardCard = MistEra.Duels.EraDuelHost.BoardCard;
using Callback = System.Action;
using Card = CardsDB.CardInfo;

// Core (ocgcore) duels on the existing board. The core's board is converted into the same BoardCard snapshot the
// old host fills, so tiles, art, previews and linked cards work unchanged. Input follows the core's prompts one at a
// time (Docs/OCG/Plan_OcgCoreMigration.md, P3).
public abstract partial class scr_Menu_DuelCanvas
{
    private static OcgDuelHost ocgHost { get => Session.ocgHost; set => Session.ocgHost = value; }
    private bool OcgMatch => ocgHost != null && ocgHost.Practice == practice;

    private OcgDuelHost ocgBoardHost;
    private long ocgBoardVersion = -1;
    private readonly List<int> ocgPicks = new List<int>();          // indices into Prompt.Cards
    private readonly List<OcgPlace> ocgPlaced = new List<OcgPlace>();
    private readonly Dictionary<long, int> ocgSlots = new Dictionary<long, int>();
    // Board slots of the current prompt's Cards / Selected entries (-1 = not on the board).
    private readonly List<int> ocgCardSlots = new List<int>();
    private readonly List<int> ocgSelectedSlots = new List<int>();
    private struct OcgSlotMeta
    {
        internal byte position;
        internal int seat;
        internal byte location;
        internal int sequence;
        internal OcgCardInfo info;
    }
    private readonly List<OcgSlotMeta> ocgSlotMeta = new List<OcgSlotMeta>();
    private enum OcgDebugMenuKind { None, Card, Pile, PlacePosition, ChangePosition }
    private bool ocgDebugMode;
    private OcgDebugMenuKind ocgDebugKind;
    private int ocgDebugSlot = -1;
    private int ocgDebugSeat;
    private CardZone ocgDebugPileZone;
    private bool ocgDebugPlacing;
    private bool ocgDebugSpecialSummon;
    private bool ocgDebugBrowseForZone;
    private int ocgDebugDstSeat = -1;
    private CardZone ocgDebugDstZone;
    private int ocgDebugDstColumn;
    // The open command menu was opened from a pile view: the pile stays open behind it.
    private bool ocgCommandOverPile;

    private void ClearOcgDebugFocus()
    {
        ocgDebugKind = OcgDebugMenuKind.None;
        ocgDebugSlot = -1;
        ocgDebugPlacing = false;
        ocgDebugSpecialSummon = false;
        ocgDebugBrowseForZone = false;
        ocgDebugDstSeat = -1;
    }
    private static Dictionary<int, Card> ocgCatalog;
    private static int ocgCatalogCount = -1;
    private static int ocgLibraryCatalogCount = -1;
    private const int OcgViewer = 0;     // the human seat

    public static string[] ResolveOcgScriptDirectories(string dataPath, IList<ModInfo> mods)
    {
        var dirs = new List<string>(4);
        // ERA scripts take priority over upstream OCG scripts; within each tier, later mods in load order win.
        if (mods != null)
        {
            for (int i = mods.Count - 1; i >= 0; i--)
            {
                var mod = mods[i];
                if (mod == null || !mod.enabled || string.IsNullOrEmpty(mod.folderPath)) continue;
                string era = System.IO.Path.Combine(mod.folderPath, "OcgScriptsEra");
                if (System.IO.Directory.Exists(era)) dirs.Add(era);
            }
        }
        if (!string.IsNullOrEmpty(dataPath))
        {
            string dataEra = System.IO.Path.Combine(dataPath, "OcgScriptsEra");
            if (System.IO.Directory.Exists(dataEra)) dirs.Add(dataEra);
        }
        if (mods != null)
        {
            for (int i = mods.Count - 1; i >= 0; i--)
            {
                var mod = mods[i];
                if (mod == null || !mod.enabled || string.IsNullOrEmpty(mod.folderPath)) continue;
                string ocg = System.IO.Path.Combine(mod.folderPath, "OcgScripts");
                if (System.IO.Directory.Exists(ocg)) dirs.Add(ocg);
            }
        }
        if (!string.IsNullOrEmpty(dataPath))
        {
            string dataOcg = System.IO.Path.Combine(dataPath, "OcgScripts");
            if (System.IO.Directory.Exists(dataOcg)) dirs.Add(dataOcg);
        }
        return dirs.ToArray();
    }

    public static bool EnsureOcgLibrary()
    {
        if (OcgLibrary.CardCount == 0)
        {
            try
            {
                string[] scriptDirs = ResolveOcgScriptDirectories(scr_System_Serializer.DataPath, scr_System_Serializer.current?.Mods);
                OcgLibrary.InitializeDefault(scr_System_Serializer.DataPath, scriptDirs);
            }
            catch (System.Exception e) { Debug.LogWarning("ocgcore unavailable: " + e.Message); return false; }
        }
        var all = DuelCatalog.Current?.AllCards;
        if (all != null && ocgLibraryCatalogCount != all.Count)
        {
            var rows = new List<OcgCatalogCard>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c.id <= 0) continue;
                // The catalog exposes a mutable view of 9990. Never publish a campaign's stats globally.
                if (c.id == DeckCatalog.PlayerCardId)
                {
                    rows.Add(new OcgCatalogCard { id = c.id, type = "Normal Monster", race = "Warrior",
                        attribute = "DARK", level = 1, tags = c.tags, hasCharacter = true });
                    continue;
                }
                rows.Add(new OcgCatalogCard
                {
                    id = c.id,
                    type = c.type,
                    race = c.race,
                    attribute = c.attribute == CardAttribute.None ? null : c.attribute.ToString().ToUpperInvariant(),
                    gender = c.eraGender,
                    typeline = c.typeline,
                    tags = c.tags,
                    level = c.level,
                    atk = c.atk,
                    def = c.def,
                    linkRating = c.linkRating,
                    linkMarkers = c.linkMarkers,
                    scale = c.scale,
                    tuner = c.tuner,
                    hasCharacter = !string.IsNullOrEmpty(c.eraCharacter) || c.eraLinks?.Length > 0 || c.CompatibleSourceLinks() != null,
                    characterBaseId = !string.IsNullOrEmpty(c.eraCharacter) ? c.eraCharacter : EraDuelActors.Character(EraDuelActors.Identity(c)),
                    primaryLink = EraDuelActors.Identity(c)
                });
            }
            OcgLibrary.AddCatalogCards(rows);
            ocgLibraryCatalogCount = all.Count;
        }
        return true;
    }

    private static string CoreLabel(string key) => BoardLabel("Board " + key);

    // ---- duel start ----

    // True when a single deck can run on OcgDuelHost.
    private bool CanStartOcgDuelDeck(DuelDecks.Entry deck, List<int> unsupported = null)
    {
        if (deck == null) return false;
        if (!EnsureOcgLibrary()) return false;
        bool ok = true;
        foreach (var (card, side, _) in DeckPreviewCards(deck))
        {
            if (side) continue;
            if (card.id <= 0 || !OcgDuelHost.Supports((uint)card.id))
            {
                ok = false;
                if (unsupported != null && card.id > 0 && !unsupported.Contains(card.id))
                    unsupported.Add(card.id);
                else if (unsupported == null)
                    return false;
            }
        }
        return ok;
    }

    // True when a duel (Practice or NPC, normal or Dark) can run on OcgDuelHost.
    private bool CanStartOcgDuel(DuelDecks.Entry first, DuelDecks.Entry second, List<int> unsupported = null)
    {
        if (first == null || second == null) return false;
        bool a = CanStartOcgDuelDeck(first, unsupported);
        if (!a && unsupported == null) return false;
        bool b = CanStartOcgDuelDeck(second, unsupported);
        return a && b;
    }

    // Duels (Practice or NPC, normal or Dark) whose every card runs on the core use OcgDuelHost.
    private void ConfigureDuelists(Character_Trainable opponent, Dictionary<int, int> genders,
        out int[] codes, out OcgLibrary.CardRow[] rows, out bool[] hasPenis, out McDuelistStats[] mcStats)
    {
        codes = new int[2];
        rows = new OcgLibrary.CardRow[2];
        hasPenis = new bool[2];
        mcStats = new McDuelistStats[2];
        for (int seat = 0; seat < 2; seat++)
        {
            var original = seat == 0 ? duelPlayer : opponent;
            if (original == null) continue;
            var actor = duelRoster?.ResolveDuelist(seat) ?? original;
            if (original.isTemporaryActor && (string.IsNullOrEmpty(original.BaseID) ||
                original.BaseID.Contains("dummy", System.StringComparison.OrdinalIgnoreCase))) continue;
            int code = seat == 0 ? DeckCatalog.PlayerCardId : OcgDuelHost.DuelistAvatarSeat1;
            if (seat == 0 && !OcgLibrary.TryGetCard((uint)code, out _)) code = OcgDuelHost.DuelistAvatarSeat0;
            if (seat == 1 && duelRoster != null)
                code = duelRoster.OpponentMonster(original.RefID, actor.RefID, original.BaseID, original.baseTemplateID);
            codes[seat] = code;
            int gender = OcgEraCards.GenderCode(EraDuelRoster.ExactGender(actor));
            if (gender != OcgEraCards.GenderNone) genders[code] = gender;
            hasPenis[seat] = actor.Body?.HasBodyTag("penis") == true;
            mcStats[seat] = new McDuelistStats {
                maxStamina = (int)(actor.Stats?.Stamina?.MaxValue ?? 0),
                technique = actor.GetSkillLevel("skill_intimacy"),
                sizeAttack = hasPenis[seat] ? DuelistCardStats.ForSize(actor.Body?.Size_P?.ID).attack : 0
            };
            if (code != DeckCatalog.PlayerCardId && code != OcgDuelHost.DuelistAvatarSeat0 &&
                code != OcgDuelHost.DuelistAvatarSeat1) continue;
            var card = new Card { id = code };
            DuelistCardStats.Apply(card, original);
            rows[seat] = OcgEraCards.ToRow(new OcgCatalogCard {
                id = code, type = card.type, attribute = card.attribute.ToString(), race = card.race,
                atk = card.atk, def = card.def, level = card.level, tuner = card.tuner, tags = new List<string> { "Duelist" }
            });
        }
    }

    // An opening hand (the deck builder's test hand) makes seat 0 go first holding those cards, with
    // openingSize - openingHand.Length more drawn at random, against a passive bot.
    private bool TryStartOcgDuel(DuelDecks.Entry first, DuelDecks.Entry second, bool practice, bool dark, Character_Trainable opponent = null,
        uint[] openingHand = null, int openingSize = 0)
    {
        var create = PrepareOcgHost(first, second, practice, dark, opponent, openingHand, openingSize);
        return create != null && StartOcgHost(create());
    }

    private System.Func<OcgDuelHost> PrepareOcgHost(DuelDecks.Entry first, DuelDecks.Entry second, bool practice,
        bool dark, Character_Trainable opponent, uint[] openingHand = null, int openingSize = 0)
    {
        if (first == null || second == null || !EnsureOcgLibrary()) return null;
        var mains = new uint[2][];
        var extras = new uint[2][];
        var allCodes = new List<uint>();
        var art = new Dictionary<int, string>();
        for (int seat = 0; seat < 2; seat++)
        {
            var main = new List<uint>();
            var extra = new List<uint>();
            foreach (var (card, side, cardArt) in DeckPreviewCards(seat == 0 ? first : second))
            {
                if (side) continue;
                if (card.id <= 0 || !OcgDuelHost.Supports((uint)card.id)) return null;
                (card.recipe == null ? main : extra).Add((uint)card.id);
                allCodes.Add((uint)card.id);
                if (!art.ContainsKey(card.id)) art[card.id] = cardArt;
            }
            mains[seat] = main.ToArray();
            extras[seat] = extra.ToArray();
        }
        int firstSeat = openingHand != null ? 0 : firstChoice == 2 ? Random.Range(0, 2) : firstChoice;
        return CaptureOcgHost(mains, extras, allCodes, art, firstSeat, practice, dark, opponent,
            deckChoice[1], null, openingHand, openingSize, first.json, second.json);
    }

    // Starts a core duel against a raw tournament deck (seat 1) operated by the BOT, displaying its player name.
    private System.Func<OcgDuelHost> PrepareTournamentHost(DuelDecks.Entry first, uint[] oppMain, uint[] oppExtra,
        string opponentGoals, string opponentName, bool practice, bool dark, Character_Trainable opponent)
    {
        if (first == null || oppMain == null || oppMain.Length == 0 || !EnsureOcgLibrary()) return null;
        var main0 = new List<uint>();
        var extra0 = new List<uint>();
        var allCodes = new List<uint>();
        var art = new Dictionary<int, string>();
        foreach (var (card, side, cardArt) in DeckPreviewCards(first))
        {
            if (side) continue;
            if (card.id <= 0 || !OcgDuelHost.Supports((uint)card.id)) return null;
            (card.recipe == null ? main0 : extra0).Add((uint)card.id);
            allCodes.Add((uint)card.id);
            if (!art.ContainsKey(card.id)) art[card.id] = cardArt;
        }
        oppExtra ??= System.Array.Empty<uint>();
        for (int i = 0; i < oppMain.Length; i++)
        {
            if (!OcgDuelHost.Supports(oppMain[i])) return null;
            allCodes.Add(oppMain[i]);
        }
        for (int i = 0; i < oppExtra.Length; i++)
        {
            if (!OcgDuelHost.Supports(oppExtra[i])) return null;
            allCodes.Add(oppExtra[i]);
        }
        var mains = new[] { main0.ToArray(), (uint[])oppMain.Clone() };
        var extras = new[] { extra0.ToArray(), (uint[])oppExtra.Clone() };
        int firstSeat = firstChoice == 2 ? Random.Range(0, 2) : firstChoice;
        return CaptureOcgHost(mains, extras, allCodes, art, firstSeat, practice, dark, opponent,
            null, opponentName, null, 0, first.json, opponentGoals);
    }

    // Snapshot campaign data and Unity RNG on the main thread. Only the private
    // core instance is built on a worker, before the campaign installs callbacks.
    private System.Func<OcgDuelHost> CaptureOcgHost(uint[][] mains, uint[][] extras, List<uint> allCodes,
        Dictionary<int, string> art, int firstSeat, bool practice, bool dark, Character_Trainable opponent,
        string secondModule, string opponentName, uint[] openingHand, int openingSize,
        string firstDeckJson = null, string secondDeckJson = null)
    {
        var linkedGenders = duelRoster?.SnapshotGenderStrings(0);
        var opponentGenders = duelRoster?.OwnerScoped == true
            ? OcgDuelHost.GenderTable(allCodes, duelRoster.SnapshotGenderStrings(1)) : null;
        var linkedBaseIds = duelRoster != null ? duelRoster.SnapshotCharacterBaseIds() : null;
        var genders = OcgDuelHost.GenderTable(allCodes, linkedGenders);
        ConfigureDuelists(opponent, genders, out var duelistCodes, out var rows, out var hasPenis, out var mcStats);
        uint seed = (uint)Random.Range(1, int.MaxValue);
        int opponentId = opponent?.RefID ?? -1;
        string firstModule = deckChoice[0];
        var level = openingHand != null ? OcgBotLevel.Passive : practice ? PracticeBotLevel : OcgBotLevel.Medium;
        // Endboards the bot's deck shares with others that run the same cards.
        var sharedGoals = new List<OcgGoal>();
        OcgEndboards.AddFor(OcgEndboards.Load(TournamentDecks.ResolveDirectories("Endboards"),
            (file, ex) => Debug.LogWarning($"Cannot read endboards {file}: {ex.Message}")), mains[1], extras[1], sharedGoals);
        return () =>
        {
            var host = new OcgDuelHost(seed, mains, extras, firstSeat, false, true,
                genders: genders, dark: dark, duelistCodes: duelistCodes,
                startHands: openingHand != null ? new[] { openingSize, 5 } : null,
                topCards: openingHand != null ? new[] { openingHand, null } : null,
                duelistRows: rows, duelistHasPenis: hasPenis, mcStats: mcStats, characterBaseIds: linkedBaseIds,
                opponentGenders: opponentGenders)
            {
                ResponseMode = OcgResponseMode.Auto,
                Practice = practice, Transient = openingHand != null, OpponentRefId = opponentId,
                OpponentName = opponentName, FirstModule = firstModule, SecondModule = secondModule, Art = art
            };
            host.Level[1] = level;
            LoadSeatGoals(host.SeatGoals[0], firstDeckJson);
            LoadSeatGoals(host.SeatGoals[1], secondDeckJson);
            host.SeatGoals[1].AddRange(sharedGoals);
            return host;
        };
    }

    private static void LoadSeatGoals(List<OcgGoal> destination, string deckJson)
    {
        if (destination == null || string.IsNullOrWhiteSpace(deckJson)) return;
        try
        {
            var token = Newtonsoft.Json.Linq.JObject.Parse(deckJson)["goals"];
            if (token != null) destination.AddRange(OcgGoal.ParseGoals(token));
        }
        catch { }
    }

    private static bool StartOcgHost(OcgDuelHost host)
    {
        try
        {
            ocgHost = host;
            scr_System_CampaignManager.current.SetOcgDuelHost(host, duelRoster);
            host.OpeningPending = true;
            host.Step();
            return true;
        }
        catch
        {
            Session.EndOcgDuel();
            throw;
        }
    }

    // After a failed restore (the game changed since the save): a fresh duel from the saved config.
    private void RestartOcgDuel()
    {
        var old = ocgHost;
        if (old?.RestoredFrom == null) return;
        var fresh = OcgDuelHost.Restart(old.RestoredFrom, (uint)Random.Range(1, int.MaxValue));
        duelRoster?.ResetBodies(scr_System_CampaignManager.current.RemoveDuelActor);
        ocgHost = fresh;
        scr_System_CampaignManager.current.SetOcgDuelHost(fresh, duelRoster);
        ClearBoardFocus();
        boardSnapshot = null;
        RebuildDuel();
    }

    // ---- practice CPU strength (core duels) ----

    private const string PracticeBotLevelKey = "Duel.Practice.BotLevel";
    private static readonly OcgBotLevel[] PracticeBotLevels = { OcgBotLevel.Easy, OcgBotLevel.Medium };

    private static OcgBotLevel PracticeBotLevel
    {
        get
        {
            int saved = PlayerPrefs.GetInt(PracticeBotLevelKey, (int)OcgBotLevel.Medium);
            foreach (var level in PracticeBotLevels) if ((int)level == saved) return level;
            return OcgBotLevel.Medium;
        }
        set { PlayerPrefs.SetInt(PracticeBotLevelKey, (int)value); PlayerPrefs.Save(); }
    }

    // Difficulty is independent of the chosen character.
    private static int PracticeBotOptions(List<string> labels)
    {
        foreach (var level in PracticeBotLevels)
            labels.Add(string.Format(DuelText("bot_level"), DuelText(level == OcgBotLevel.Easy ? "bot_easy" : "bot_medium")));
        return System.Array.IndexOf(PracticeBotLevels, PracticeBotLevel);
    }

    private static void SetPracticeBotLevel(int index) => PracticeBotLevel = PracticeBotLevels[index];

    // The bot plays one main action at a time with a pause and a redraw between, so the player can follow it.
    private bool ocgPacing;

    private System.Collections.IEnumerator PaceOcgBot(OcgDuelHost host)
    {
        ocgPacing = true;
        try
        {
            while (host == ocgHost && !Session.TouchSuspended && host.BotTurn)
            {
                yield return null;
                while (playbackHost != null) yield return null;
                if (!PlaybackLive(host)) yield break;
                EraDuelTiming.ContinueBot(host, "playback finished");
                var settings = BoardCanvas.animationSettings;
                for (float elapsed = 0; settings.Speed > 0 && elapsed < settings.botPause; )
                {
                    yield return null;
                    if (!PlaybackLive(host)) yield break;
                    elapsed += Time.unscaledDeltaTime * settings.Speed;
                }
                while (pausedBot == host || scr_UpdateHandler.current.Lock)
                {
                    yield return null;
                    if (Session.TouchSuspended || !PlaybackLive(host)) yield break;
                }
                if (this == null || host != ocgHost || Session.TouchSuspended || !liveBoard || cardPage == null || !cardPage.activeInHierarchy) yield break;
                // Medium bots plan the turn on a worker thread; the board keeps rendering while it thinks.
                EraDuelTiming.ContinueBot(host, "bot planning begin");
                host.BeginPlanning();
                while (host.PlanPending || pausedBot == host)
                {
                    yield return null;
                    if (Session.TouchSuspended || !PlaybackLive(host)) yield break;
                }
                if (Session.TouchSuspended || !PlaybackLive(host)) yield break;
                int first = host.Log.Count;
                EraDuelTiming.Begin("bot step", host);
                try
                {
                    host.Step();
                    EraDuelTiming.Mark("step returned");
                    PresentOcgStep(host, first);
                }
                finally { EraDuelTiming.End(host.BotTurn ? host : null); }
                while (playbackHost != null) yield return null;
            }
        }
        finally { ocgPacing = false; }
    }

    // ---- match page ----

    private void DrawOcgMatch()
    {
        var host = ocgHost;
        if (Session.TouchSuspended || playbackHost != null) return;
        if (host.OpeningPending)
        {
            host.OpeningPending = false;
            if (StartPlayback(host, 0, true)) return;
        }
        // A mode change during playback waits for the live board, including
        // reopening after playback was interrupted.
        if (ApplyResponseTiming(host)) return;
        DrawBoard();
        if (playbackHost != null) return;
        DrawOcgSidebar(host);
        BindPlaybackControls(host);
        BindMatchActions(host);
        if (host.VictoryPending && !Session.OcgEventsPending) BindVictory(host.FirstWinner, EndDuel, ContinueDuel);
        else BoardCanvas.victoryOverlay.gameObject.SetActive(false);
        if (host.VictoryPending && Session.OcgEventsPending && runner != null && victoryWaitHost != host)
            runner.StartCoroutine(WaitForVictoryEvents(host));
        if (host.BotTurn && !ocgPacing && runner != null) runner.StartCoroutine(PaceOcgBot(host));
    }

    private OcgDuelHost victoryWaitHost;

    private System.Collections.IEnumerator WaitForVictoryEvents(OcgDuelHost host)
    {
        victoryWaitHost = host;
        while (!closing && host == ocgHost && host.VictoryPending && Session.OcgEventsPending)
            yield return null;
        if (victoryWaitHost != host) yield break;
        victoryWaitHost = null;
        if (PlaybackLive(host) && host.VictoryPending && playbackHost == null && !Session.TouchSuspended)
            BindVictory(host.FirstWinner, EndDuel, ContinueDuel);
    }

    private void ContinueDuel()
    {
        var host = ocgHost;
        if (host?.VictoryPending != true || Session.TouchSuspended || playbackHost != null) return;
        BoardCanvas.victoryOverlay.gameObject.SetActive(false);
        ClearBoardFocus();
        int first = host.Log.Count;
        host.ContinueAfterVictory();
        PresentOcgStep(host, first);
    }

    private void BindVictory(int winner, Callback leave, Callback resume)
    {
        var board = BoardCanvas;
        board.victoryOverlay.gameObject.SetActive(true);
        board.victoryPanel.gameObject.SetActive(true);
        BindLabel(null, board.victoryTitle, OcgResult(winner, null));
        BindButton(null, board.victoryLeave, DuelText("victory_leave"), leave, DuelText("victory_end_hint"));
        BindButton(null, board.victoryContinue, DuelText("victory_continue"), resume, DuelText("victory_continue_hint"));
    }

    private void BindMatchActions(OcgDuelHost host)
    {
        var board = BoardCanvas;
        board.matchActionsRow.gameObject.SetActive(true);
        board.debugToggle.gameObject.SetActive(!host.Finished);
        if (!host.Finished)
            BindButton(board.matchActionsRow, board.debugToggle, DuelText("debug_toggle"), ToggleBoardDebug,
                DuelText("debug_toggle_hint"), toggled: ocgDebugMode);
        // A test hand duel is not saved, so it cannot be left to resume later.
        if (host.Transient) board.matchBack.gameObject.SetActive(false);
        else BindButton(board.matchActionsRow, board.matchBack, DuelText("step_away"), StepAwayFromDuel, DuelText("step_away_hint"));
        if (host.Finished) BindButton(board.matchActionsRow, board.leave, DuelText("done"), EndDuel);
        else if (host.FirstWinner >= 0)
            BindButton(board.matchActionsRow, board.leave, DuelText("victory_end"), AskToSurrender, DuelText("victory_end_hint"));
        else if (host.Transient)
            BindButton(board.matchActionsRow, board.leave, DuelText("end_test"), AskToSurrender, DuelText("end_test_hint"));
        else BindButton(board.matchActionsRow, board.leave, DuelText("leave"), AskToSurrender, DuelText("leave_hint"));
    }

    private void ToggleBoardDebug()
    {
        ocgDebugMode = !ocgDebugMode;
        if (!ocgDebugMode)
        {
            ClearOcgDebugFocus();
            if (boardWindow is BoardWindow.DebugMenu or BoardWindow.DebugBrowse)
                boardWindow = BoardWindow.None;
        }
        BoardCanvas.debugToggle.Toggle(true, ocgDebugMode);
        BoardCanvas.debugToggle.Validate();
        DrawBoard();
    }

    private void DrawOcgSidebar(OcgDuelHost host)
    {
        var col = BoardCanvas.historyColumn;
        col.rightColumnRoot.gameObject.SetActive(true);
        col.rightTabsRow.gameObject.SetActive(true);
        BindButton(col.rightTabsRow, col.historyTab, DuelText("log"), () => { }, DuelText("log_hint"), toggled: true);
        col.calculatorTab.gameObject.SetActive(false);
        col.historyColumnRoot.gameObject.SetActive(true);
        col.calculator.gameObject.SetActive(false);
        col.historyHeaderRow.gameObject.SetActive(false);
        DrawOcgHistory(host);
    }

    private static string OcgLogLine(OcgLogEntry e)
    {
        string seat = e.Seat == 0 ? "P1 · " : e.Seat == 1 ? "P2 · " : "";
        string card = e.Code != 0 ? OcgCardName(e.Code) : null;
        switch (e.Kind)
        {
            case OcgMsg.NewTurn: return seat + BoardLabel("Turn") + " " + e.Turn;
            case OcgMsg.Summoning: return seat + BoardLabel("Normal summon") + " · " + card;
            case OcgMsg.SpSummoning: return seat + BoardLabel("Special summon") + " · " + card;
            case OcgMsg.FlipSummoning: return seat + BoardLabel("Flip summon") + " · " + card;
            case OcgMsg.Set: return seat + BoardLabel("Set");
            case OcgMsg.Chaining: return seat + Caption("effect") + " · " + card;
            case OcgMsg.ChainNegated: return BoardLabel("Negated");
            case OcgMsg.Draw: return seat + string.Format(CoreLabel("drew"), e.Value);
            case OcgMsg.Damage: return seat + BoardLabel("Damage") + " " + e.Value;
            case OcgMsg.Recover: return seat + BoardLabel("Recover") + " " + e.Value;
            case OcgMsg.PayLpCost: return seat + BoardLabel("Pay LP") + " " + e.Value;
            case OcgMsg.Attack: return seat + Caption("attack");
            case OcgMsg.StageNotify:
                if (e.Text == null || e.Text.StartsWith("duel:")) return null;
                string notifyText = e.Text == "player_counter" ? PlayerCounterText(e) : e.Text;
                return string.IsNullOrEmpty(notifyText) ? null : seat + notifyText;
            case OcgMsg.WinIntercepted: return OcgResult(e.Seat, null);
            case OcgMsg.Win: return OcgResult(e.Seat, null);
        }
        return null;
    }

    private static string OcgResult(int winner, string error)
    {
        if (error != null) return string.Format(CoreLabel("core_error"), error);
        if (winner == 0 || winner == 1) return string.Format(CoreLabel("core_won"), DuelText(winner == 0 ? "p1" : "p2"));
        return CoreLabel("core_draw");
    }

    internal static Card OcgCard(uint code)
    {
        if (CustomCards.BaseId((int)code) != code) return DuelCatalog.Current?.Definition((int)code);
        if (code == OcgDuelHost.DuelistAvatarSeat0 || code == OcgDuelHost.DuelistAvatarSeat1)
        {
            int seat = code == OcgDuelHost.DuelistAvatarSeat0 ? 0 : 1;
            var actor = duelRoster?.ResolveDuelist(seat);
            if (actor != null)
            {
                var view = new Card { id = (int)code };
                DuelistCardStats.Apply(view, actor);
                return view;
            }
        }
        var all = DuelCatalog.Current?.AllCards;
        if (all == null) return null;
        if (ocgCatalog == null || ocgCatalogCount != all.Count)
        {
            ocgCatalog = new Dictionary<int, Card>(all.Count);
            foreach (var c in all) if (c.id > 0) ocgCatalog[c.id] = c;
            ocgCatalogCount = all.Count;
        }
        if (ocgCatalog.TryGetValue((int)code, out var card)) return card;
        if (code == OcgDuelHost.DuelistAvatarSeat0 || code == OcgDuelHost.DuelistAvatarSeat1)
        {
            var avatar = new Card { id = (int)code, name = code == OcgDuelHost.DuelistAvatarSeat0 ? "Duelist 1" : "Duelist 2", type = "Token", race = "Warrior", attribute = CardAttribute.EARTH, level = 1 };
            ocgCatalog[(int)code] = avatar;
            return avatar;
        }
        return null;
    }

    private static string OcgCardName(uint code)
    {
        var card = OcgCard(code);
        return card != null ? DuelNames.Card(card) : "#" + code;
    }

    private void PreviewDuelist(int seat, bool refresh)
    {
        var host = ocgHost;
        if (!liveBoard || closing || host == null || host != ocgBoardHost) return;
        int code = host.DuelistCodes[seat];
        if (code <= 0) code = seat == 0 ? OcgDuelHost.DuelistAvatarSeat0 : OcgDuelHost.DuelistAvatarSeat1;
        var card = OcgCard((uint)code);
        if (card == null) return;
        var actor = duelRoster?.ResolveDuelist(seat) ?? (seat == 0 ? duelPlayer : null);
        string name = actor?.FullName;
        if (string.IsNullOrEmpty(name)) name = seat == 0 ? DuelText("p1")
            : string.IsNullOrEmpty(host.OpponentName) ? DuelText("bot") : host.OpponentName;
        Preview(card, actor, name, refresh: refresh, duelistSeat: seat);
        if (!refresh) BoardCanvas.cardInfo.ExpandForTitle(BoardCanvas.Plate(seat == 1).nameRow.SelfRect);
    }

    private OcgCardInfo LiveFace(int slot)
    {
        if (slot < 0 || !liveBoard || playbackHost != null || !OcgMatch || slot >= ocgSlotMeta.Count ||
            boardSnapshot == null || slot >= boardSnapshot.Length || boardSnapshot[slot].card == null)
            return null;
        var info = ocgSlotMeta[slot].info;
        return info != null && info.Type != 0 ? info : null;
    }

    private bool TryGetOcgLivePreview(int slot, out OcgCardInfo info, out OcgCardHints hints, out string liveGender)
    {
        info = LiveFace(slot);
        hints = null;
        liveGender = null;
        if (previewDuelist != null && slot < 0)
        {
            info = previewDuelist;
            liveGender = OcgEraCards.GenderName(previewDuelist.Gender);
            return true;
        }
        if (info == null) return false;
        var meta = ocgSlotMeta[slot];
        hints = ocgHost.GetCardHints(meta.seat, meta.location, meta.sequence);
        if (ocgHost.TryCopiedGender(meta.seat, meta.location, meta.sequence, out int copiedGender))
        {
            liveGender = OcgEraCards.GenderName(copiedGender);
            return true;
        }
        int genderId = boardSnapshot[slot].actorId > 0 ? boardSnapshot[slot].actorId : (int)info.Code;
        var genderTable = boardSnapshot[slot].ownerSeat == 1 ? ocgHost.OpponentGenders ?? ocgHost.Genders : ocgHost.Genders;
        if (genderTable != null && genderTable.TryGetValue(genderId, out int g))
            liveGender = OcgEraCards.GenderName(g);
        if (string.IsNullOrEmpty(liveGender))
            liveGender = boardSnapshot[slot].card.eraGender;
        return true;
    }

    private static string OcgCardHintDescText(uint desc)
    {
        string text = LocalCardText.GetHintDescription(desc);
        if (!string.IsNullOrEmpty(text)) return text;
        if (desc >= 16) return OcgCardName(desc >> 4) + " · " + OcgEffectLabel(desc);
        return "#" + desc;
    }

    private Character_Trainable OcgBoardActor(BoardCard item)
    {
        if (item.card == null) return null;
        int id = item.actorId > 0 ? item.actorId : item.card.id;
        if (id == OcgDuelHost.DuelistAvatarSeat0 || id == DeckCatalog.PlayerCardId) return duelRoster?.ResolveDuelist(0) ?? duelPlayer;
        if (id == OcgDuelHost.DuelistAvatarSeat1) return duelRoster?.ResolveDuelist(1);
        if (duelRoster != null)
        {
            var actor = duelRoster.Resolve(id, ownerSeat: item.ownerSeat ?? item.seat);
            if (actor != null || duelRoster.OwnerScoped) return actor;
        }
        return CardActor(OcgCard((uint)id) ?? item.card);
    }

    // ---- board snapshot ----

    // Physical columns as the old board draws them: one left-to-right perspective for both seats, EMZ 5 / 6.
    private static int OcgMonsterColumn(int seat, int seq) =>
        seq < 5 ? (seat == 0 ? seq : 4 - seq) : (seat == 0 ? seq : (seq == 5 ? 6 : 5));

    private static int OcgSpellColumn(int seat, int seq) =>
        seq < 5 ? (seat == 0 ? seq : 4 - seq) : seq == 5 ? DuelState.FieldColumn : (seq == 6) == (seat == 0) ? 0 : 4;

    private static long OcgKey(int seat, int location, int sequence, int overlay = -1) =>
        ((long)seat << 40) | ((long)(location & 0xff) << 24) | ((long)sequence << 8) | (long)(overlay + 1);

    private long OcgKey(OcgDuelHost host, OcgCardRef c) => (c.Location & OcgLocation.Overlay) != 0
        ? OcgKey(host.CoreToSeat(c.Controller), c.Location & ~OcgLocation.Overlay, c.Sequence, c.Position)
        : OcgKey(host.CoreToSeat(c.Controller), c.Location, c.Sequence);

    private int OcgSlot(OcgDuelHost host, OcgCardRef c) => ocgSlots.TryGetValue(OcgKey(host, c), out int slot) ? slot : -1;

    private void BuildOcgSnapshot(OcgDuelHost host)
    {
        if (ocgBoardHost != host)
        {
            pendingPreviewKey = -1;
            if (previewCard != null) Preview(null, null);
            ocgBoardHost = host;
        }
        else if (boardSnapshot != null && previewSlot >= 0)
        {
            // A refresh without a movement journal can retain the last visible address.
            foreach (var pair in ocgSlots)
                if (pair.Value == previewSlot) { pendingPreviewKey = pair.Key; break; }
        }
        var list = new List<BoardCard>();
        var infos = new List<OcgCardInfo>();      // per slot (null for Xyz materials), valid during this build only
        var equips = new List<(int slot, uint target)>();
        ocgSlots.Clear();
        ocgSlotMeta.Clear();

        void Add(int seat, CardZone zone, int column, OcgCardInfo c, byte location, int sequence, int order)
        {
            var item = new BoardCard { zone = zone, seat = seat, column = column, attachedTo = -1, equippedTo = -1,
                order = order, ownerSeat = zone == CardZone.Deck ? seat : host.CoreToSeat(c.Owner) };
            bool field = zone == CardZone.Monster || zone == CardZone.BackRow;
            bool own = seat == OcgViewer;
            item.set = (field || zone == CardZone.Banished) && !c.FaceUp;
            item.defending = zone == CardZone.Monster && (c.Position & (OcgPosition.FaceUpDefense | OcgPosition.FaceDownDefense)) != 0;
            foreach (uint k in c.Counters) item.counters += (int)(k >> 16);
            long key = OcgKey(seat, location, sequence);
            bool known = zone switch
            {
                CardZone.Hand => own,
                CardZone.Deck => false,
                CardZone.ExtraDeck => own || c.FaceUp,
                CardZone.Graveyard => true,
                _ => c.FaceUp || own,
            };
            if (known) Reveal(ref item, c, zone == CardZone.Monster && c.FaceUp);
            var owners = c.Overlay.Count > 0 || (known && c.ArtOrigin != 0)
                ? host.RepresentedOwners(seat, location, sequence, c.Overlay.Count) : null;
            if (owners != null)
            {
                if (owners[0] >= 0) item.ownerSeat = owners[0];
                if (owners[1] >= 0) item.secondaryOwnerSeat = owners[1];
            }
            int slot = list.Count;
            ocgSlots[key] = slot;
            list.Add(item);
            infos.Add(c);
            ocgSlotMeta.Add(new OcgSlotMeta { seat = seat, location = location, sequence = sequence, info = c, position = c.Position });
            if (c.HasEquipTarget) equips.Add((slot, c.EquipTarget));
            for (int k = 0; k < c.Overlay.Count; k++)
            {
                var material = new BoardCard { zone = CardZone.Attached, seat = seat, attachedTo = slot, equippedTo = -1, order = k };
                if (owners != null && owners.Length > k + 2 && owners[k + 2] >= 0) material.ownerSeat = owners[k + 2];
                var mc = OcgCard(c.Overlay[k]);
                if (mc != null) { material.card = mc; material.name = DuelNames.Card(mc); material.actorId = mc.id; }
                ocgSlots[OcgKey(seat, location, sequence, k)] = list.Count;
                list.Add(material);
                infos.Add(null);
                ocgSlotMeta.Add(new OcgSlotMeta { seat = seat, location = (byte)(location | OcgLocation.Overlay), sequence = k, info = null });
                var xyz = list[slot];
                xyz.materials++;
                list[slot] = xyz;
            }
        }

        void Reveal(ref BoardCard item, OcgCardInfo c, bool stats)
        {
            var card = OcgCard(c.Code);
            if (card == null) return;
            item.card = card;
            // A bound unit keeps its printed name. Its illustration follows the stored actor.
            uint actor = card.eraVariantArtHost > 0 && c.ArtOrigin != 0 ? c.ArtOrigin : c.CurrentCode;
            var stored = actor != 0 && actor != c.Code && actor != CustomCards.BaseId((int)c.Code)
                ? OcgCard(actor) : null;
            item.artHost = (int)c.ArtHost;
            var duelistAvatar = c.Code == OcgDuelHost.DuelistAvatarSeat0 ? (duelRoster?.ResolveDuelist(0) ?? duelPlayer)
                : c.Code == OcgDuelHost.DuelistAvatarSeat1 ? duelRoster?.ResolveDuelist(1) : null;
            item.name = duelistAvatar != null ? duelistAvatar.FullName
                : stored != null ? DuelNames.Card(card) + " · " + DuelNames.Card(stored) : DuelNames.Card(card);
            item.actorId = stored != null ? stored.id : card.id;
            item.art = host.Art != null && host.Art.TryGetValue(card.id, out var art) ? art : null;
            if (stats)
            {
                item.attack = c.Attack;
                if (c.Link == 0) item.defense = c.Defense;
            }
        }

        for (int seat = 0; seat < 2; seat++)
        {
            var pb = host.Board.Players[host.SeatToCore(seat)];
            for (int i = 0; i < pb.MZone.Length; i++)
                if (pb.MZone[i] != null) Add(seat, CardZone.Monster, OcgMonsterColumn(seat, i), pb.MZone[i], OcgLocation.MZone, i, 0);
            for (int i = 0; i < pb.SZone.Length; i++)
                if (pb.SZone[i] != null) Add(seat, CardZone.BackRow, OcgSpellColumn(seat, i), pb.SZone[i], OcgLocation.SZone, i, 0);
            for (int i = 0; i < pb.Hand.Count; i++) Add(seat, CardZone.Hand, i, pb.Hand[i], OcgLocation.Hand, i, i);
            for (int i = 0; i < pb.Grave.Count; i++) Add(seat, CardZone.Graveyard, i, pb.Grave[i], OcgLocation.Grave, i, i);
            for (int i = 0; i < pb.Removed.Count; i++) Add(seat, CardZone.Banished, i, pb.Removed[i], OcgLocation.Removed, i, i);
            for (int i = 0; i < pb.Extra.Count; i++) Add(seat, CardZone.ExtraDeck, i, pb.Extra[i], OcgLocation.Extra, i, i);
            for (int i = 0; i < pb.Deck.Count; i++) Add(seat, CardZone.Deck, i, pb.Deck[i], OcgLocation.Deck, i, i);
        }
        // Map the prompt's cards to slots and reveal them to the chooser. Deck candidates carry a hidden sequence
        // (the core numbers them 0, 1, 2... so the prompt does not leak deck order): match those by code to that
        // player's deck cards, each physical copy once.
        ocgCardSlots.Clear();
        ocgSelectedSlots.Clear();
        if (host.AwaitingHuman)
        {
            var used = new HashSet<int>();
            int Map(OcgCardRef c)
            {
                if (c.Location == OcgLocation.Deck)
                {
                    int seat = host.CoreToSeat(c.Controller);
                    for (int i = 0; i < list.Count; i++)
                        if (list[i].zone == CardZone.Deck && list[i].seat == seat && infos[i] != null &&
                            infos[i].Code == c.Code && used.Add(i)) return i;
                    return -1;
                }
                return ocgSlots.TryGetValue(OcgKey(host, c), out int s) ? s : -1;
            }
            void RevealSlot(int s)
            {
                if (s < 0 || list[s].card != null || infos[s] == null) return;
                var item = list[s];
                // The core includes codes even for selectable opposing set cards.
                // The viewer's own set cards were already revealed in Add.
                if (item.set) return;
                Reveal(ref item, infos[s], false);
                list[s] = item;
            }
            foreach (var c in host.Prompt.Cards) { int s = Map(c.Card); ocgCardSlots.Add(s); RevealSlot(s); }
            foreach (var c in host.Prompt.Selected) { int s = Map(c.Card); ocgSelectedSlots.Add(s); RevealSlot(s); }
        }
        foreach (var (slot, target) in equips)
        {
            long key = OcgKey(host.CoreToSeat((byte)target), (byte)(target >> 8), (byte)(target >> 16));
            if (ocgSlots.TryGetValue(key, out int t))
            {
                var item = list[slot];
                item.equippedTo = t;
                list[slot] = item;
            }
        }
        boardSnapshot = list.ToArray();
        if (previewCard != null)
            RefreshBoardPreview(ocgSlots.TryGetValue(pendingPreviewKey, out int restoredSlot) ? restoredSlot : -1);
        pendingPreviewKey = -1;
    }

    private static int OcgPhaseStage(int phase)
    {
        if ((phase & 0x1) != 0) return 0;
        if ((phase & 0x2) != 0) return 1;
        if ((phase & 0x4) != 0) return 2;
        if ((phase & 0xF8) != 0) return 3;
        if ((phase & 0x100) != 0) return 4;
        return phase == 0 ? 0 : 5;
    }

    private static string OcgEffectLabel(uint description) =>
        OcgChoiceText(description) ?? Caption("effect");

    // A yes/no string index identifies a choice in the script, not an effect number.
    private static string OcgChoiceText(uint desc)
    {
        if (desc == 0 || desc == 200 || desc == 221) return null;
        string key = desc < 10000 ? "ask_system_" + desc : "ask_" + (desc >> 4) + "_" + (desc & 15);
        if (LocalizeDictionary.HasKey("duel_Board_" + key)) return CoreLabel(key);
        string text = LocalCardText.GetHintDescription(desc);
        return string.IsNullOrWhiteSpace(text) || text.Contains("%ls") || text.Contains("%d") ? null : text;
    }

    // A menu keeps its original slot order even if the Lua script suppresses
    // unavailable actions. The core always expects the dense index in Values.
    private static string OcgMenuText(uint code, List<uint> values, out string[] labels, out int[] ordinals)
    {
        labels = null;
        ordinals = null;
        if (code == 0 || values.Count == 0) return null;
        int first = 15;
        foreach (uint value in values) first = System.Math.Min(first, (int)(value & 15));
        for (int slot = first; slot >= 0; --slot)
        {
            string key = "duel_Board_menu_" + code + "_" + slot;
            if (!LocalizeDictionary.HasKey(key)) continue;
            // Question|slot=action|slot=action ... in printed order.
            var parts = LocalizeDictionary.QueryThenParse(key).Split('|');
            var names = new string[values.Count];
            var numbers = new int[values.Count];
            for (int j = 1; j < parts.Length; ++j)
            {
                int separator = parts[j].IndexOf('=');
                if (separator <= 0 || separator == parts[j].Length - 1 ||
                    !uint.TryParse(parts[j].Substring(0, separator), out uint index)) continue;
                int i = values.IndexOf(code * 16 + index);
                if (i < 0) continue;
                names[i] = parts[j].Substring(separator + 1);
                numbers[i] = j;
            }
            if (System.Array.IndexOf(names, null) >= 0) continue;
            labels = names;
            ordinals = numbers;
            return parts[0];
        }
        return null;
    }

    // The core can also ask for a summon procedure without a Lua SelectOption.
    // Only interpret an anonymous alternative alongside its standard procedure.
    private static string OcgSummonMenu(List<uint> values, out string[] labels)
    {
        labels = null;
        if (values.Count < 2) return null;
        bool extra = false;
        var actions = new string[values.Count];
        for (int i = 0; i < values.Count; ++i)
        {
            uint value = values[i];
            string key;
            if (value is 1 or 1164 or 1165 or 1166)
                key = "option_procedure_" + value;
            else if (value == 0 && values.Count == 2 && values.Contains(1166))
                key = "option_procedure_facedown";
            else if (value == 0 && values.Count == 2 && (values.Contains(1164) || values.Contains(1165)))
                key = "option_procedure_tribute";
            else
            {
                string suffix = (value >> 4) + "_" + (value & 15);
                key = "option_proc_" + suffix;
                if (!LocalizeDictionary.HasKey("duel_Board_" + key))
                {
                    key = "option_extra_" + suffix;
                    if (!LocalizeDictionary.HasKey("duel_Board_" + key)) return null;
                    extra = true;
                }
            }
            actions[i] = CoreLabel(key);
        }
        labels = actions;
        return CoreLabel(extra ? "option_extra_summon" : "option_procedure");
    }

    private static uint OcgMenuOwner(OcgPrompt p)
    {
        uint code = p.Values.Count > 0 ? p.Values[0] >> 4 : 0;
        foreach (uint value in p.Values)
            if (value < 10000 || value >> 4 != code) return 0;
        return code;
    }

    // SELECT_OPTION carries string IDs, not a card reference. A target callback can
    // ask before its chain link exists, while an older link is still on the board.
    private string OcgOptionQuestion(OcgDuelHost host, OcgPrompt p,
        List<(string label, OcgReply reply, string tip)> choices, out string context,
        out string tip, out int slot, out Card source)
    {
        context = tip = null;
        source = null;
        slot = -1;
        var pending = OcgPendingEffect(host.Log);
        var chain = host.Board.Chain;
        uint code = OcgMenuOwner(p);

        int operationLine = 0;
        string effectName = null;
        bool destination = p.Values.Count == 2 && p.Values.Contains(1190) && p.Values.Contains(1152);
        string question = destination ? CoreLabel("option_destination") : null;
        if (pending.Kind == OcgMsg.ChainSolving && pending.Link > 0 && pending.Link <= chain.Count &&
            chain[pending.Link - 1].Code == pending.Code &&
            (code == 0 || code == OcgLibrary.BaseId((int)pending.Code)))
        {
            source = OcgCard(pending.Code);
            slot = OcgHandlerSlot(host, chain[pending.Link - 1]);
            context = string.Format(CoreLabel("resolving"), "P" + (pending.Seat + 1), OcgCardName(pending.Code));
            // These two effects ask the same question, but only Lacrima targets.
            // Do not infer an effect number from the script's string index.
            if (destination && (pending.Code == 39775 || pending.Code == 46640168))
            {
                context = string.Format(CoreLabel("resolving_first"), "P" + (pending.Seat + 1), OcgCardName(pending.Code));
                bool grave = pending.Code == 39775;
                uint subject = grave ? host.OptionGraveCode : OcgSingleChainTarget(host.Log, pending);
                if (subject != 0)
                    question = string.Format(CoreLabel(grave ? "option_grave" : "option_target"), OcgCardName(subject));
            }
            if (OcgInspection.Chain(host, pending.Link - 1, out var effect, OcgViewer))
            {
                (effectName, tip) = DescribeEffect(effect);
                if (effect.Script == code) operationLine = (int)effect.OperationLine;
            }
        }
        else if (code != 0 && (source = OcgCard(code)) != null)
            context = DuelNames.Card(source);

        return OcgOptionChoices(p, pending, choices, ref tip, question, effectName, operationLine);
    }

    private static string OcgOptionChoices(OcgPrompt p, OcgLogEntry pending,
        List<(string label, OcgReply reply, string tip)> choices, ref string tip,
        string question, string effectName, int operationLine)
    {
        uint code = OcgMenuOwner(p);
        bool systemChoices = p.Values.Exists(value => value < 10000);
        // These menus select a source pile before a single shared SendtoGrave.
        // Dogmatikamatrix omits empty piles, so the first reply can mean either side.
        uint ownExtra = code switch
        {
            35569555 => code * 16 + 3,
            14220547 or 60921537 => code * 16 + 1,
            _ => 0
        };
        if (ownExtra != 0 && p.Values.TrueForAll(v => v == ownExtra || v == ownExtra + 1))
        {
            for (int i = 0; i < p.Values.Count; ++i)
            {
                string pile = CoreLabel(p.Values[i] == ownExtra ? "option_own_extra" : "option_opponent_extra");
                string number = string.Format(CoreLabel("option_n"), i + 1);
                choices.Add((string.Format(CoreLabel("option_action"), number, pile), p.Choose(i), null));
            }
            return CoreLabel("option_extra_to_grave");
        }

        var analysis = OcgScriptAnalysis.Analyze(OcgLibrary.CardScript(code));
        string menu = OcgMenuText(code, p.Values, out var names, out var numbers);
        if (menu == null) menu = OcgSummonMenu(p.Values, out names);
        numbers ??= analysis.OptionNumbers(code, p.Values, operationLine);
        question ??= names != null && p.Values.Count == 1
            ? string.Format(CoreLabel("option_only"), names[0]) : menu;
        bool mindController = p.Values.Contains(79849u * 16) && p.Values.Count > 1;
        bool pendulum = p.Values.Contains(1163) || p.Values.Contains(58083496u * 16 + 2) ||
            p.Values.Contains(93481594u * 16 + 5);
        bool response = pending.Kind == OcgMsg.ChainSolving && pending.Code is 27170599 or 86937530 &&
            p.Values.Count > 0 && p.Values.TrueForAll(v => v == 1213 || v == 1214);
        if (mindController) question = CoreLabel("option_commands");
        else if (pendulum) question = CoreLabel("option_pendulum");
        else if (response)
            question = p.Values.Count == 1
                ? string.Format(CoreLabel("option_only"), CoreLabel("option_response_" + pending.Code + "_" + p.Values[0]))
                : CoreLabel("option_response_" + pending.Code);
        else if (p.Values.Count > 0 && p.Values.TrueForAll(v => v is 1057 or 1056 or 1063 or 1073 or 1074))
            question = CoreLabel("option_monster_type");
        else if (p.Values.Exists(v => v is 1190 or 1191 or 1192 or 1152 or 1153))
            question ??= CoreLabel("option_card_action");
        OcgScriptAnalysis.Summary owner = null;
        var alternatives = new List<string>();
        for (int i = 0; i < p.Values.Count; i++)
        {
            uint value = p.Values[i];
            string text;
            if (mindController)
                text = value == 79849u * 16 ? CoreLabel("option_random_commands")
                    : DuelNames.Card((int)(value >> 4), null) ?? OcgCardName(value >> 4);
            else if (response)
                text = CoreLabel("option_response_" + pending.Code + "_" + value);
            else text = names?[i] ?? OcgChoiceText(value);
            string number = string.Format(CoreLabel("option_n"), numbers?[i] ?? i + 1);
            string label = text == null ? number : string.Format(CoreLabel("option_action"), number, text);
            var match = analysis.FindOption(code, value, out var operations, operationLine);
            if (i == 0) owner = match;
            else if (owner != match) owner = null;
            string branch = null;
            if (operations != null && operations.Length > 0)
            {
                string actions = EffectTokens(operations);
                if (text == null)
                {
                    // Include enough of a shared opening sequence to distinguish the branches.
                    int limit = 1;
                    foreach (uint other in p.Values)
                    {
                        if (other == value) continue;
                        analysis.FindOption(code, other, out var sibling, operationLine);
                        if (sibling == null) continue;
                        int shared = 0;
                        while (shared < operations.Length && shared < sibling.Length &&
                               operations[shared] == sibling[shared]) ++shared;
                        limit = System.Math.Max(limit, shared + 1);
                    }
                    label = string.Format(CoreLabel("option_action"), number, EffectTokens(operations, limit));
                }
                alternatives.Add(actions);
                branch = label + "\n" + StatusText("possible", actions) + "\n" + StatusText("generated");
            }
            choices.Add((label, p.Choose(i), branch));
        }
        if (question != null) return question;
        if (systemChoices) return CoreLabel("choose_option");
        if (owner != null && alternatives.Count == p.Values.Count)
        {
            string options = string.Join(CoreLabel("option_or"), alternatives);
            effectName = owner.OperationsBeforeChoice > 0
                ? EffectTokens(owner.Operations, System.Math.Min(2, owner.OperationsBeforeChoice))
                : options;
            tip ??= StatusText("possible", options) + "\n" + StatusText("generated");
        }
        return string.IsNullOrEmpty(effectName) ? CoreLabel("choose_option") :
            effectName + " · " + CoreLabel("choose_option");
    }

    private static uint OcgSingleChainTarget(List<OcgLogEntry> log, OcgLogEntry pending)
    {
        if (pending.Group <= 0) return 0;
        uint code = 0;
        for (int i = pending.Group - 1; i < log.Count; ++i)
        {
            var entry = log[i];
            if (entry.Group != pending.Group || entry.Link != pending.Link) continue;
            if (entry.Kind == OcgMsg.ChainSolving) break;
            if (entry.Kind != OcgMsg.BecomeTarget) continue;
            if (code != 0 || entry.Code == 0) return 0;
            code = entry.Code;
        }
        return code;
    }

    private void BindOcgChoices(initScript_DuelDecisionPanel decision,
        List<(string label, OcgReply reply, string tip)> choices, System.Action<OcgReply> send)
    {
        foreach (var (label, reply, tip) in choices)
            AddButtonRow(decision.optionsRow, decision.optionButtonPrefab, label, () => send(reply), tip);
    }

    // A resolution can open a prompt after several intervening moves, including a summon.
    private static OcgLogEntry OcgPendingEffect(List<OcgLogEntry> log)
    {
        for (int i = log.Count - 1; i >= 0; --i)
        {
            switch (log[i].Kind)
            {
                case OcgMsg.ChainSolving:
                case OcgMsg.Chaining: return log[i];
                case OcgMsg.ChainEnd:
                case OcgMsg.ChainSolved:
                case OcgMsg.NewTurn:
                case OcgMsg.NewPhase: return default;
            }
        }
        return default;
    }

    private int OcgHandlerSlot(OcgDuelHost host, OcgChainLink link)
    {
        uint info = link.InfoLocation;
        if (info == 0) return -1;
        return OcgSlot(host, new OcgCardRef { Controller = (byte)info, Location = (byte)(info >> 8),
            Sequence = (byte)(info >> 16), Position = (byte)(info >> 24) });
    }

    private string OcgQuestion(OcgDuelHost host, OcgPrompt p, int stage, out string context,
        out string tip, out int slot, out Card source)
    {
        tip = null;
        slot = -1;
        source = null;
        var chain = host.Board.Chain;
        if (p.Kind == OcgPromptKind.EffectYesNo)
        {
            source = OcgCard(p.Card.Code);
            if (source != null) slot = OcgSlot(host, p.Card);
            context = chain.Count > 0 ? OcgChainLinkLine(host, chain.Count - 1)
                : OcgEventLine(host.LastEvent, host.Log) ?? CoreLabel("ev_phase_" + stage);
            string name = OcgCardName(p.Card.Code);
            string zone = OcgZoneName(p.Card);
            if (p.Description == 221) tip = CoreLabel("trigger_later");
            string summary = null;
            if (OcgInspection.Prompt(host, 0, out var trigger, OcgViewer))
            {
                var effect = DescribeEffect(trigger);
                summary = effect.name;
                tip = string.IsNullOrEmpty(tip) ? effect.tip : tip + "\n" + effect.tip;
            }
            if (p.Description != 0 && p.Description != 221 && OcgChoiceText(p.Description) is string choice)
            {
                context += " · " + zone + " · " + name;
                return choice;
            }
            string question = string.Format(CoreLabel(p.Description == 221 ? "trigger_ask" : "effect_ask"), zone, name);
            return summary == null ? question : question + " · " + summary;
        }

        var pending = OcgPendingEffect(host.Log);
        if (pending.Code != 0)
        {
            source = OcgCard(pending.Code);
            if (source != null && pending.Link > 0 && pending.Link <= chain.Count)
            {
                var link = chain[pending.Link - 1];
                if (link.Code == pending.Code) slot = OcgHandlerSlot(host, link);
            }
            context = string.Format(CoreLabel(pending.Kind == OcgMsg.ChainSolving ? "resolving" : "activating"),
                "P" + (pending.Seat + 1), OcgCardName(pending.Code));
        }
        else
        {
            // SELECT_YESNO has no card reference. A card-specific string can identify the
            // card, but never a particular copy. Small IDs belong to the system dictionary.
            uint code = p.Description >> 4;
            if (p.Description >= 10000) source = OcgCard(code);
            context = source != null ? OcgCardName(code) : CoreLabel("ev_phase_" + stage);
        }
        return OcgChoiceText(p.Description) ?? CoreLabel("apply_choice");
    }

    private static string OcgZoneName(OcgCardRef c)
    {
        switch (c.Location & ~OcgLocation.Overlay)
        {
            case OcgLocation.Hand: return CoreLabel("zone_hand");
            case OcgLocation.MZone: return CoreLabel("zone_monster");
            case OcgLocation.SZone: return CoreLabel(c.Sequence == 5 ? "zone_field" : "zone_spell");
            case OcgLocation.Grave: return CoreLabel("zone_grave");
            case OcgLocation.Removed: return CoreLabel("zone_banished");
            case OcgLocation.Deck: return CoreLabel("zone_deck");
            case OcgLocation.Extra: return CoreLabel("zone_extra");
        }
        return CoreLabel("zone_field_any");
    }

    private const uint ReasonDestroy = 0x1, ReasonRelease = 0x2, ReasonBattle = 0x20, ReasonDiscard = 0x4000;

    // The host's latest event as a short sentence, or null when there is none to name.
    private static string OcgEventLine(OcgEventInfo e, List<OcgLogEntry> log)
    {
        // LastEvent contains raw identities, including the opponent's private draws and searches.
        if (e.Kind == OcgMsg.Move || e.Kind == OcgMsg.PosChange)
        {
            if (log.Count == 0) return null;
            var visible = log[log.Count - 1];
            if (visible.Kind != e.Kind || visible.Code == 0 || visible.Code != e.Code) return null;
        }
        string card = e.Code != 0 ? OcgCardName(e.Code) : null;
        string seat = "P" + (e.Seat + 1);
        switch (e.Kind)
        {
            case OcgMsg.Summoned: return CoreLabel("ev_summoned");
            case OcgMsg.SpSummoned: return CoreLabel("ev_spsummoned");
            case OcgMsg.FlipSummoned: return CoreLabel("ev_flipsummoned");
            case OcgMsg.Chaining: return string.Format(CoreLabel("ev_chaining"), card);
            case OcgMsg.PosChange: return string.Format(CoreLabel("ev_poschange"), card);
            case OcgMsg.Draw: return string.Format(CoreLabel("ev_draw"), seat);
            case OcgMsg.Attack: return CoreLabel("ev_attack");
            case OcgMsg.Damage: return string.Format(CoreLabel("ev_damage"), seat, e.Value);
            case OcgMsg.Recover: return string.Format(CoreLabel("ev_recover"), seat, e.Value);
            case OcgMsg.NewPhase: return CoreLabel("ev_phase_" + OcgPhaseStage(e.Value));
            case OcgMsg.Move:
                if ((e.Reason & ReasonDestroy) != 0) return string.Format(CoreLabel((e.Reason & ReasonBattle) != 0 ? "ev_battle_destroyed" : "ev_destroyed"), card);
                if ((e.Reason & ReasonRelease) != 0) return string.Format(CoreLabel("ev_released"), card);
                if ((e.Reason & ReasonDiscard) != 0) return string.Format(CoreLabel("ev_discarded"), card);
                switch (e.To)
                {
                    case OcgLocation.Grave: return string.Format(CoreLabel("ev_to_grave"), card);
                    case OcgLocation.Removed:
                        return (e.Position & OcgPosition.FaceDown) != 0 ? CoreLabel("ev_banished_facedown") : string.Format(CoreLabel("ev_banished"), card);
                    case OcgLocation.Hand: return string.Format(CoreLabel("ev_to_hand"), card);
                    case OcgLocation.Deck: return CoreLabel("ev_to_deck");
                    case OcgLocation.Extra: return CoreLabel("ev_to_extra");
                }
                return null;
        }
        return null;
    }

    // An activation row's tooltip: the card's full effect text, as the sidebar shows it.
    private static string OcgEffectTip(OcgCardRef c)
    {
        var card = OcgCard(c.Code);
        return card != null ? Description(card) : null;
    }

    private static string OcgChainLinkLine(OcgDuelHost host, int index)
    {
        var link = host.Board.Chain[index];
        string label = OcgInspection.Chain(host, index, out var effect, OcgViewer)
            ? DescribeEffect(effect).name : OcgEffectLabel(link.Description);
        return "P" + (host.CoreToSeat(link.Controller) + 1) + " · " + OcgCardName(link.Code) + " · " + label;
    }

    // Every chain link, newest first, numbered as on the chain.
    private static string OcgChainTip(OcgDuelHost host, bool clickable = true)
    {
        var chain = host.Board.Chain;
        string tip = Caption("chain");
        for (int i = chain.Count - 1; i >= 0; i--)
            tip += "\n" + (i + 1) + " · " + OcgChainLinkLine(host, i);
        return clickable ? tip + "\n\n" + CoreLabel("source_hint") : tip;
    }

    // The newest chain link's card: its board slot when it is still there, plus the catalog card as a fallback.
    private void OcgChainSource(OcgDuelHost host, out int slot, out Card card)
    {
        var chain = host.Board.Chain;
        slot = -1;
        card = null;
        if (chain.Count == 0) return;
        var top = chain[chain.Count - 1];
        card = OcgCard(top.Code);
        slot = OcgSlot(host, new OcgCardRef { Code = top.Code, Controller = top.Controller, Location = top.Location, Sequence = top.Sequence });
    }

    private static void AddChainCommands(OcgPrompt prompt, System.Func<int, OcgEffectInfo> inspect,
        System.Action<int, OcgReply> add)
    {
        // Keep the first original reply index, even when other effects are interleaved.
        // Most prompts have no repeated source, so only inspect plausible duplicates.
        var options = prompt.Activatable;
        for (int i = 0; i < options.Count; i++)
        {
            var option = options[i];
            var card = option.Card;
            if (option.Forced && option.DescKind == 0 && card.Code != 0)
            {
                bool duplicate = false;
                OcgEffectInfo effect = default;
                for (int j = 0; j < i; j++)
                {
                    var prior = options[j];
                    var source = prior.Card;
                    if (!prior.Forced || prior.DescKind != option.DescKind || prior.Description != option.Description ||
                        source.Code != card.Code || source.Controller != card.Controller || source.Location != card.Location ||
                        source.Sequence != card.Sequence || source.Position != card.Position) continue;
                    if (effect.Id == 0)
                    {
                        effect = inspect(i);
                        if (effect.Id == 0 || effect.Source != card.Code || effect.Description != option.Description ||
                            !OcgScriptAnalysis.Analyze(OcgLibrary.CardScript(effect.Script)).CanCombineTriggers(effect)) break;
                    }
                    if (inspect(j).Id != effect.Id) continue;
                    duplicate = true;
                    break;
                }
                if (duplicate) continue;
            }
            add(i, prompt.Chain(i));
        }
    }

    private string OcgResponseTitle(OcgDuelHost host, int stage, out string context, out string tip,
        out int slot, out Card card)
    {
        tip = null;
        slot = -1;
        card = null;
        var chain = host.Board.Chain;
        bool mandatory = host.Prompt.Activatable.Exists(a => a.Forced);
        if (chain.Count > 0)
        {
            var top = chain[chain.Count - 1];
            card = OcgCard(top.Code);
            if (card != null) slot = OcgHandlerSlot(host, top);
            if (chain.Count > 1) tip = OcgChainTip(host, false);
            context = OcgChainLinkLine(host, chain.Count - 1);
            return CoreLabel(mandatory ? "mandatory_chain" : "ask_chain");
        }
        var last = host.Log.Count == 0 ? default : host.Log[host.Log.Count - 1];
        uint timing = host.Prompt.HintTiming | host.Prompt.OpponentHintTiming;
        if (OcgSummonTiming(timing, last.Kind))
        {
            card = OcgCard(last.Code);
            var to = last.To;
            if (card != null && ocgSlots.TryGetValue(OcgKey(to.Controller, to.Location, to.Sequence), out int exact))
                slot = exact;
            context = OcgLogLine(last);
            return CoreLabel(mandatory ? "mandatory_chain" : "ask_response");
        }
        string window = OcgTimingKey(timing, host.DamageStepHint);
        if (window == "attack" && host.AttackReplay && host.AttackLogIndex >= 0) window = "replay";
        string detail = window == null ? CoreLabel("ev_phase_" + stage) : CoreLabel("timing_" + window);
        if (window == "main_end")
            detail = string.Format(detail, CoreLabel("ev_phase_" + stage));
        if ((window == "attack" || window == "replay" || window == "before_step") &&
            (uint)host.AttackLogIndex < (uint)host.Log.Count)
        {
            var attack = host.Log[host.AttackLogIndex];
            if (attack.Kind == OcgMsg.Attack && attack.Code != 0)
            {
                var from = attack.From;
                card = OcgCard(attack.Code);
                if (card != null && ocgSlots.TryGetValue(OcgKey(from.Controller, from.Location, from.Sequence), out int exact)
                    && ocgSlotMeta[exact].info?.Code == attack.Code)
                    slot = exact;
                detail = OcgAttackTiming(window, OcgCardName(attack.Code), attack.To);
            }
        }
        context = "P" + (host.CoreToSeat(host.Board.TurnPlayer) + 1) + " · " + detail;
        return CoreLabel(mandatory ? "mandatory_chain" : "ask_timing");
    }

    private static string OcgAttackTiming(string window, string attacker, OcgCardRef target)
    {
        if (window == "before_step") return string.Format(CoreLabel("timing_before_attack_step"), attacker);
        if (target.Location == 0)
            return string.Format(CoreLabel(window == "replay" ? "timing_replay_direct" : "timing_direct"), attacker);
        uint visible = (target.Position & OcgPosition.FaceUp) != 0 ? target.Code : 0;
        return string.Format(CoreLabel(window == "replay" ? "timing_replay_target" : "timing_target"), attacker, HistoryCard(visible));
    }

    // field.h TIMING_* flags are cumulative. A resolved chain may retain earlier
    // flags, and the Damage Step's first and last windows have no dedicated flag.
    private static string OcgTimingKey(uint timing, uint damageHint)
    {
        if ((timing & 0x8000) != 0) return "chain_end";
        if (damageHint >= 40 && damageHint <= 44)
            return damageHint switch
            {
                40 => "damage_start", 41 => "before_calc", 42 => "calc",
                43 => "after_calc", _ => "damage_end"
            };
        if ((timing & 0x8000000) != 0) return "after_calc";
        if ((timing & 0x4000) != 0) return "calc";
        if ((timing & 0x2000) != 0) return "before_calc";
        if ((timing & 0x1000000) != 0) return "before_step";
        if ((timing & 0x1000) != 0) return "attack";
        if ((timing & 0x4000000) != 0) return "step_end";
        if ((timing & 0x10) != 0) return "battle_end";
        if ((timing & 0x8) != 0) return "battle_start";
        if ((timing & 0x4) != 0) return "main_end";
        if ((timing & 0x10000) != 0) return "draw";
        if ((timing & 0x80000) != 0) return "destroy";
        return timing switch
        {
            0x40 => "summon", 0x80 => "special", 0x100 => "flip",
            0x200 => "monster_set", 0x400 => "spell_set", 0x800 => "position",
            0x20000 => "damage", 0x40000 => "recover", 0x100000 => "remove",
            0x200000 => "hand", 0x400000 => "deck", 0x800000 => "grave",
            0x2000000 => "equip", _ => null
        };
    }

    // TIMING_SUMMON / TIMING_SPSUMMON / TIMING_FLIPSUMMON in constant.lua.
    private static bool OcgSummonTiming(uint timing, byte kind) =>
        (kind == OcgMsg.Summoning && (timing & 0x40) != 0) ||
        (kind == OcgMsg.SpSummoning && (timing & 0x80) != 0) ||
        (kind == OcgMsg.FlipSummoning && (timing & 0x100) != 0);

    private void SendOcgReply(OcgReply reply)
    {
        var host = ocgHost;
        if (host == null || Session.TouchSuspended || playbackHost != null || !host.AwaitingHuman) return;
        EraDuelTiming.Begin("action click");
        try
        {
            ClearBoardFocus();
            int first = host.Log.Count;
            EraDuelTiming.Mark("reply begin");
            host.Reply(reply);
            EraDuelTiming.Mark("reply returned");
            PresentOcgStep(host, first);
        }
        finally { EraDuelTiming.End(host.BotTurn ? host : null); }
    }

    // ---- board ----

    private void BindTurnStatus(int turn, int seat, int stage, string action, Callback changePhase, string tip = null)
    {
        var board = BoardCanvas;
        board.phaseRow.gameObject.SetActive(true);
        string status = BoardLabel("Turn") + " " + turn;
        if (!string.IsNullOrEmpty(action)) status += "\n" + action;
        BindLabel(board.phaseRow, board.turnStatus, status, tip ?? status);
        string phase = HistorySeat(seat) + " " + CoreLabel("ev_phase_" + stage);
        board.openPhase.showBrackets = changePhase != null;
        board.openPhase.forbidNotify = changePhase == null;
        board.openPhase.Text.raycastTarget = changePhase != null;
        BindButton(board.phaseRow, board.openPhase, phase, changePhase, phase);
    }

    private static string OcgPickCommand(OcgPrompt prompt, int index)
    {
        if (prompt.Kind != OcgPromptKind.SelectUnselect) return null;
        return index < prompt.Cards.Count ? "select_card" : "unselect_card";
    }

    private static int OcgPickNumber(OcgPrompt prompt, int index, List<int> localPicks)
    {
        // The engine tracks confirmed picks. The next prompt lists selected cards after candidates.
        if (prompt.Kind == OcgPromptKind.SelectUnselect)
            return index < prompt.Cards.Count ? 0 : index - prompt.Cards.Count + 1;
        return localPicks.IndexOf(index) + 1;
    }

    private static (bool field, bool list) CollectOcgChoices(BoardCard[] cards,
        Dictionary<int, int> pickSlots, List<int> gridSlots)
    {
        bool field = false, list = false;
        gridSlots.Clear();
        foreach (int slot in pickSlots.Keys)
        {
            if (InField(cards[slot])) field = true;
            else list = true;
        }
        // Field-only prompts stay on the board. An open picker covers every eligible zone.
        if (list) gridSlots.AddRange(pickSlots.Keys);
        return (field, list);
    }

    // The core appends face-up arrivals at the high end of the Extra Deck.
    // The owner's hidden cards also have artwork, so always check position.
    private int ExtraPreviewSlot(int seat, int belowOrder, bool presenting)
    {
        int best = -1;
        for (int i = 0; i < boardSnapshot.Length; i++)
        {
            ref var item = ref boardSnapshot[i];
            if (item.zone != CardZone.ExtraDeck || item.seat != seat || item.order >= belowOrder ||
                item.card == null || presenting && pendingPileArrivals.Contains(i)) continue;
            byte position = presenting ? playbackRefs[i].Position : ocgSlotMeta[i].position;
            if ((position & OcgPosition.FaceUp) == 0) continue;
            if (best < 0 || item.order > boardSnapshot[best].order) best = i;
        }
        return best;
    }

    private void ShowDeckStack(BoardTile tile, int seat, bool extra, bool presenting)
    {
        var stack = tile.parts["Stack"].transform;
        int below = int.MaxValue;
        for (int i = 0; i < stack.childCount; i++)
        {
            int slot = extra && below > 0 ? ExtraPreviewSlot(seat, below, presenting) : -1;
            below = slot < 0 ? 0 : boardSnapshot[slot].order;
            var view = tile.extraFaces?[i];
            if (slot < 0 && view == null) continue;
            // The prefab draws its three layers back to front.
            var layer = stack.GetChild(stack.childCount - 1 - i);
            layer.GetComponent<RawImage>().enabled = slot < 0;
            if (slot < 0)
            {
                view.gameObject.SetActive(false);
                continue;
            }
            if (view == null)
            {
                tile.extraFaces ??= new DuelCardView[stack.childCount];
                tile.extraFaces[i] = view = DuelCardView.CreateFrom(duelCardViewPrefab, layer);
                view.Fit();
            }
            view.gameObject.SetActive(true);
            ref var item = ref boardSnapshot[slot];
            BindMotionCard(view, item.card, item.art);
        }
    }


    private void Decorate(GameObject tile, string frame, string icon, bool playable, bool eligible,
        int number, bool dim, string iconLabel = null, int side = 0, bool defending = false,
        int? stat = null, CardZone zone = CardZone.None, bool thumbnail = false, bool activates = false)
    {
        var entry = boardTiles[tile];
        bool opponent = side == 1;
        entry.ShowStat(stat, defending, opponent);
        if (zone != CardZone.None && (frame == "Monster" || frame == "Spell")) entry.SetZoneOwner(frame, opponent);
        foreach (string child in tileDecorations) entry.Visible(child, child == frame || child == icon);
        entry.highlight.SetCommandOutline(entry.view, zone, playable && !eligible && number == 0, activates);
        foreach (string marker in tileOutlines)
        {
            bool show = !thumbnail && (marker == "Target" ? eligible && number == 0 : marker == "Chosen" && number > 0);
            entry.Visible(marker, show && !opponent);
            entry.Visible("Opponent" + marker, show && opponent);
        }
        entry.Visible("Badge", number > 0);
        entry.Visible("Dim", dim);
        if (entry.number != number && number > 0)
            entry.parts["Badge"].transform.Find("Number").GetComponent<scr_HoverableText>().SetText(number.ToString());
        entry.number = number;
        if (iconLabel != null)
        {
            bool newlyVisible = !entry.parts["Caption"].activeSelf;
            entry.Visible("Caption", true);
            if (newlyVisible || entry.iconLabel != iconLabel)
                entry.parts["Caption"].GetComponent<scr_HoverableText>().SetText(iconLabel);
            entry.Visible("Full", false);
        }
        entry.iconLabel = iconLabel;
        entry.Visible("CaptionBar", entry.parts["Caption"].activeSelf);
        entry.OrientCard(zone, side, defending);
    }

    private void DrawOcgBoard(bool popupOnly)
    {
        var host = ocgHost;
        var p = host.Prompt;
        long version = host.Replies.Count * 1024L + host.Retries + host.DebugVersion * 1048576L + (host.Finished ? 1L << 40 : 0);
        bool newSession = ocgBoardHost != host;
        bool presenting = playbackHost != null;
        bool changed = !presenting && (newSession || version != ocgBoardVersion || boardSnapshot == null);
        if (changed)
        {
            if (boardSnapshot != null) cardPage.GetComponent<scr_Canvas_tooltipHandler>().NotifyExit();
            ocgBoardVersion = version;
            ClearBoardFocus();
            menuPoint = null;
            artwork.BeginPage();
            BuildOcgSnapshot(host);
            popupOnly = false;
        }
        var cards = boardSnapshot;
        bool human = !presenting && !Session.TouchSuspended && host.AwaitingHuman;

        // Prompts answered for the player until their UI exists: counters, sorting, card declaration, multi-announce.
        if (human && (p.Kind == OcgPromptKind.SelectCounter || p.Kind == OcgPromptKind.SortCard ||
            p.Kind == OcgPromptKind.AnnounceCard ||
            ((p.Kind == OcgPromptKind.AnnounceRace || p.Kind == OcgPromptKind.AnnounceAttribute) && p.Count > 1)))
        {
            SendOcgReply(host.SuggestReply());
            return;
        }

        // ---- read the prompt ----
        var commands = new Dictionary<int, List<(string label, OcgReply reply, string tip)>>();
        var activations = new HashSet<int>();                // commands using the activation highlight
        var phases = new (string label, OcgReply reply)[phaseCodes.Length];
        var hasPhase = new bool[phaseCodes.Length];
        var choices = new List<(string label, OcgReply reply, string tip)>();
        var positions = new List<(string label, OcgReply reply)>();   // listed in the command menu, not the decision panel
        var pickSlots = new Dictionary<int, int>();       // slot -> index into Cards (or Cards.Count + Selected index)
        int stage = OcgPhaseStage(host.Board.Phase);
        string prompt = null, questionContext = null, questionTip = null;
        int questionSlot = -1;
        Card questionSource = null;
        bool picking = false, placing = false, responding = false;

        void Command(OcgCardRef c, string label, OcgReply reply, string tip = null, bool activates = false)
        {
            int slot = OcgSlot(host, c);
            if (slot < 0) return;
            if (!commands.TryGetValue(slot, out var list)) commands[slot] = list = new List<(string, OcgReply, string)>();
            list.Add((label, reply, tip));
            if (activates) activations.Add(slot);
        }
        void Activation(int index, OcgReply reply)
        {
            var option = p.Activatable[index];
            if (option.DescKind == 0 && OcgInspection.Prompt(host, index, out var entry, OcgViewer))
            {
                var effect = DescribeEffect(entry);
                Command(option.Card, StatusText("activate", effect.name), reply, effect.tip, true);
            }
            else Command(option.Card, OcgEffectLabel(option.Description), reply, OcgEffectTip(option.Card), true);
        }
        void Phase(int stage, OcgReply reply)
        {
            phases[stage] = (BoardLabel(phaseNames[stage]), reply);
            hasPhase[stage] = true;
        }

        if (human)
        {
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                    for (int i = 0; i < p.Summonable.Count; i++) Command(p.Summonable[i], BoardLabel("Normal summon"), p.Summon(i));
                    for (int i = 0; i < p.SpSummonable.Count; i++)
                        Command(p.SpSummonable[i], Caption("summon"), p.SpSummon(i),
                            activates: DuelSourceHighlight.HighlightSpecialSummon(p.SpSummonable[i].Location));
                    for (int i = 0; i < p.Repositionable.Count; i++) Command(p.Repositionable[i], BoardLabel("Change position"), p.Reposition(i));
                    for (int i = 0; i < p.MSettable.Count; i++) Command(p.MSettable[i], BoardLabel("Set"), p.SetMonster(i));
                    for (int i = 0; i < p.SSettable.Count; i++) Command(p.SSettable[i], BoardLabel("Set"), p.SetSpellTrap(i));
                    for (int i = 0; i < p.Activatable.Count; i++)
                        Activation(i, p.Activate(i));
                    if (p.CanBattlePhase) Phase(3, p.BattlePhase());
                    if (p.CanEndPhase) Phase(5, p.EndPhase());
                    break;
                case OcgPromptKind.BattleCommand:
                    for (int i = 0; i < p.Activatable.Count; i++)
                        Activation(i, p.Activate(i));
                    for (int i = 0; i < p.Attackers.Count; i++)
                        Command(p.Attackers[i].Card, p.Attackers[i].DirectAttack ? BoardLabel("Direct attack") : Caption("attack"), p.Attack(i));
                    if (p.CanMain2) Phase(4, p.Main2());
                    if (p.CanEndPhase) Phase(5, p.EndPhase());
                    break;
                case OcgPromptKind.SelectChain:
                    responding = true;
                    AddChainCommands(p, i => OcgInspection.Prompt(host, i, out var entry, OcgViewer) ? entry : default, Activation);
                    break;
                case OcgPromptKind.SelectCard:
                case OcgPromptKind.SelectTribute:
                case OcgPromptKind.SelectSum:
                case OcgPromptKind.SelectUnselect:
                    picking = true;
                    prompt = Caption(p.Kind == OcgPromptKind.SelectTribute ? "material" : "pick");
                    for (int i = 0; i < p.Cards.Count && i < ocgCardSlots.Count; i++)
                        if (ocgCardSlots[i] >= 0) pickSlots[ocgCardSlots[i]] = i;
                    if (p.Kind == OcgPromptKind.SelectUnselect)
                        for (int i = 0; i < p.Selected.Count && i < ocgSelectedSlots.Count; i++)
                            if (ocgSelectedSlots[i] >= 0) pickSlots[ocgSelectedSlots[i]] = p.Cards.Count + i;
                    break;
                case OcgPromptKind.SelectPlace:
                case OcgPromptKind.SelectDisfield:
                    placing = true;
                    prompt = Caption("zone");
                    break;
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    prompt = OcgQuestion(host, p, stage, out questionContext, out questionTip, out questionSlot, out questionSource);
                    choices.Add((CoreLabel("yes"), p.Yes(), null));
                    choices.Add((CoreLabel("no"), p.No(), null));
                    break;
                case OcgPromptKind.Option:
                    prompt = OcgOptionQuestion(host, p, choices, out questionContext, out questionTip,
                        out questionSlot, out questionSource);
                    break;
                case OcgPromptKind.StageAsk:
                    prompt = p.StageId;
                    for (int i = 0; i < p.Count; i++) choices.Add((string.Format(CoreLabel("option_n"), i + 1), p.Choose(i), null));
                    break;
                case OcgPromptKind.AnnounceNumber:
                    prompt = CoreLabel("declare");
                    for (int i = 0; i < p.Values.Count; i++) choices.Add((p.Values[i].ToString(), p.Choose(i), null));
                    break;
                case OcgPromptKind.AnnounceRace:
                case OcgPromptKind.AnnounceAttribute:
                    prompt = CoreLabel("declare");
                    for (int bit = 0, n = 0; bit < 32; bit++)
                        if ((p.Mask & (1u << bit)) != 0) choices.Add((string.Format(CoreLabel("option_n"), ++n), p.Announce(1u << bit), null));
                    break;
                case OcgPromptKind.SelectPosition:
                    prompt = OcgCardName(p.Card.Code) + " · " + CoreLabel("position");
                    if ((p.Mask & OcgPosition.FaceUpAttack) != 0) positions.Add((Caption("faceup attack"), p.Position(OcgPosition.FaceUpAttack)));
                    if ((p.Mask & OcgPosition.FaceUpDefense) != 0) positions.Add((Caption("faceup defense"), p.Position(OcgPosition.FaceUpDefense)));
                    if ((p.Mask & OcgPosition.FaceDownDefense) != 0) positions.Add((CoreLabel("facedown defense"), p.Position(OcgPosition.FaceDownDefense)));
                    if ((p.Mask & OcgPosition.FaceDownAttack) != 0) positions.Add((CoreLabel("facedown attack"), p.Position(OcgPosition.FaceDownAttack)));
                    break;
                case OcgPromptKind.RockPaperScissors:
                    prompt = CoreLabel("hand");
                    choices.Add((CoreLabel("rock"), p.Hand(1), null));
                    choices.Add((CoreLabel("paper"), p.Hand(2), null));
                    choices.Add((CoreLabel("scissors"), p.Hand(3), null));
                    break;
            }
            if (host.Retries > 0) prompt = CoreLabel("retry") + (prompt == null ? "" : " · " + prompt);
            if (choices.Count > 0 && boardWindow == BoardWindow.None && !decisionFolded)
            {
                decisionWindow = BoardWindow.Roles;
                boardWindow = BoardWindow.Roles;
            }
            // Positions open the command menu; closing a pile or the dismiss overlay returns to it.
            if (positions.Count > 0)
            {
                decisionWindow = BoardWindow.Position;
                if (boardWindow == BoardWindow.None) boardWindow = BoardWindow.Position;
            }
            if (responding && decisionWindow == BoardWindow.None)
            {
                decisionWindow = BoardWindow.Responses;
                decisionFolded = boardWindow != BoardWindow.None;
                if (!decisionFolded) boardWindow = decisionWindow;
            }
        }

        // ---- picking ----
        bool CanPick(int slot) => pickSlots.ContainsKey(slot);
        // Pick refuses another card once a card selection holds its maximum; only its picks stay clickable.
        bool PicksFull(int slot) => p.Kind == OcgPromptKind.SelectCard && ocgPicks.Count >= p.Max && Number(slot) == 0;
        int Number(int slot)
        {
            if (!pickSlots.TryGetValue(slot, out int index)) return 0;
            return OcgPickNumber(p, index, ocgPicks);
        }
        bool CanConfirm()
        {
            switch (p.Kind)
            {
                case OcgPromptKind.SelectCard: return ocgPicks.Count >= p.Min && ocgPicks.Count <= p.Max;
                case OcgPromptKind.SelectTribute:
                {
                    int sum = 0;
                    foreach (int i in ocgPicks) sum += p.Cards[i].Param;
                    return ocgPicks.Count > 0 && ocgPicks.Count <= p.Max && sum >= p.Min;
                }
                case OcgPromptKind.SelectSum: return ocgPicks.Count > 0 && p.SumSatisfied(ocgPicks);
            }
            return false;
        }
        void Pick(int slot)
        {
            if (!pickSlots.TryGetValue(slot, out int index)) return;
            if (OcgPickCommand(p, index) != null)
            {
                boardFocus = slot;
                ocgCommandOverPile = false;
                Show(BoardWindow.Command);
                return;
            }
            if (!ocgPicks.Remove(index))
            {
                if (p.Kind == OcgPromptKind.SelectCard && ocgPicks.Count >= p.Max) return;
                ocgPicks.Add(index);
            }
            DrawBoard();
        }
        void Confirm() { if (CanConfirm()) SendOcgReply(p.Select(new List<int>(ocgPicks))); }
        var (fieldPick, listPick) = CollectOcgChoices(cards, pickSlots, gridSlots);
        if (picking && listPick && boardWindow == BoardWindow.None && !decisionFolded && decisionWindow == BoardWindow.None)
        {
            decisionWindow = boardWindow = BoardWindow.Choices;
        }

        // ---- placing ----
        var legalZones = new Dictionary<(int seat, CardZone zone, int column), OcgPlace>();
        if (placing)
        {
            var free = new List<OcgPlace>();
            p.AvailablePlaces(free);
            foreach (var z in free)
            {
                bool taken = false;
                foreach (var placed in ocgPlaced) taken |= placed.Player == z.Player && placed.Location == z.Location && placed.Sequence == z.Sequence;
                if (taken) continue;
                int seat = host.CoreToSeat(z.Player);
                bool monster = z.Location == OcgLocation.MZone;
                int column = monster ? OcgMonsterColumn(seat, z.Sequence) : OcgSpellColumn(seat, z.Sequence);
                if (!monster && column == DuelState.FieldColumn) column = -1;
                // EMZs are shared: the old board draws them with seat -1.
                legalZones[(monster && column >= 5 ? -1 : seat, monster ? CardZone.Monster : CardZone.BackRow, column)] = z;
            }
        }
        void Place(OcgPlace z)
        {
            ocgPlaced.Add(z);
            if (ocgPlaced.Count >= (p.Count > 0 ? p.Count : 1)) SendOcgReply(p.Place(new List<OcgPlace>(ocgPlaced)));
            else DrawBoard();
        }

        // ---- drawing ----
        void Reset()
        {
            if (boardWindow is BoardWindow.Pile or BoardWindow.Chain or BoardWindow.Exit) { CancelBoardInput(); return; }
            // Closing a card's menu over a pile returns to the pile.
            if (boardWindow == BoardWindow.Command && ocgCommandOverPile)
            {
                ocgCommandOverPile = false;
                boardWindow = BoardWindow.Pile;
                boardFocus = -1;
                DrawBoard(true);
                return;
            }
            boardWindow = decisionFolded || decisionWindow == BoardWindow.None ? BoardWindow.None : decisionWindow;
            boardFocus = -1;
            DrawBoard(true);
        }
        void ClosePileUnderCommand()
        {
            ocgCommandOverPile = false;
            boardWindow = BoardWindow.Pile;
            boardFocus = -1;
            CancelBoardInput();
        }
        void Show(BoardWindow window)
        {
            if (window is BoardWindow.Choices or BoardWindow.Responses or BoardWindow.Roles)
            {
                decisionWindow = window;
                decisionFolded = false;
            }
            if (window is BoardWindow.Pile or BoardWindow.Chain or BoardWindow.DebugBrowse) folderFolded = false;
            boardWindow = window;
            DrawBoard(window != BoardWindow.None);
        }
        void MenuAt(int slot)
        {
            if (!commands.ContainsKey(slot)) { PreviewBoardSlot(slot); return; }
            if (boardWindow != BoardWindow.Command) ocgCommandOverPile = boardWindow == BoardWindow.Pile;
            boardFocus = slot;
            Show(BoardWindow.Command);
        }
        bool DebugIdle() => ocgDebugMode && !host.Finished && !picking && !placing && !ocgDebugPlacing &&
            boardWindow is BoardWindow.None or BoardWindow.Pile or BoardWindow.DebugBrowse;
        void OpenDebugCard(int slot)
        {
            if (!ocgDebugMode || host.Finished || slot < 0 || slot >= ocgSlotMeta.Count || ocgSlotMeta[slot].info == null)
            {
                Reset();
                return;
            }
            ocgDebugKind = OcgDebugMenuKind.Card;
            ocgDebugSlot = slot;
            ocgDebugPlacing = false;
            ocgDebugBrowseForZone = false;
            Show(BoardWindow.DebugMenu);
        }
        void OpenDebugPile(int seat, CardZone zone)
        {
            if (!DebugIdle()) { Reset(); return; }
            ocgDebugKind = OcgDebugMenuKind.Pile;
            ocgDebugSeat = seat;
            ocgDebugPileZone = zone;
            Show(BoardWindow.DebugMenu);
        }
        void OpenDebugEmptyZone(int seat, CardZone zone, int column)
        {
            if (!DebugIdle()) { Reset(); return; }
            ocgDebugDstSeat = seat;
            ocgDebugDstZone = zone;
            ocgDebugDstColumn = column;
            ocgDebugBrowseForZone = true;
            ocgDebugSpecialSummon = zone == CardZone.Monster;
            Show(BoardWindow.DebugBrowse);
        }
        void PickDebugZone(int seat, CardZone zone, int column)
        {
            ocgDebugPlacing = false;
            ocgDebugDstSeat = seat;
            ocgDebugDstZone = zone;
            ocgDebugDstColumn = column;
            ocgDebugKind = OcgDebugMenuKind.PlacePosition;
            Show(BoardWindow.DebugMenu);
        }
        void RunDebugOp(System.Func<bool> op)
        {
            ClearBoardFocus();
            if (op())
            {
                boardSnapshot = null;
                RebuildDuel();
            }
            else DrawBoard();
        }
        var board = BoardCanvas;
        void CardTile(Transform row, int slot, string frame = null, OcgPlace? destination = null, int handIndex = -1)
        {
            var item = cards[slot];
            bool known = item.card != null;
            string title = known ? item.name : BoardLabel("Hidden");
            if (row == board.sharedZones) title = DuelText(item.seat == 0 ? "p1" : "p2") + " · " + title;
            if (item.set && known) title += " · " + BoardLabel("Set");
            bool legal = placing ? destination != null : picking && InField(item) && CanPick(slot);
            void Click()
            {
                if (ocgDebugPlacing) return;
                // A known set card has a concealed tile, so it has no face-up inspection callback.
                if (known && item.set && (placing || picking)) PreviewBoardSlot(slot);
                if (placing) { if (destination != null) Place(destination.Value); return; }
                if (picking) { if (legal) Pick(slot); return; }
                MenuAt(slot);
            }
            Callback rightClick = DebugIdle() ? (Callback)(() => OpenDebugCard(slot)) : RightClickBoard;
            var tile = Tile(row, item.card, title, Click, rightClick, liveActor: OcgBoardActor(item),
                liveName: item.name, concealed: !known || item.set, boardSlot: slot);
            if (presenting)
            {
                int column = handIndex >= 0 ? handIndex :
                    item.zone == CardZone.BackRow && item.column == DuelState.FieldColumn ? -1 : item.column;
                RememberAnchor(tile, row == board.sharedZones ? -1 : item.seat, item.zone, column);
            }
            if (known && !item.set)
            {
                var view = boardTiles[tile].view;
                string counts = null;
                if (item.materials > 0) counts = "X×" + item.materials;
                if (item.counters > 0) counts += " ×" + item.counters;
                view.SetCounters(counts);
            }
            Decorate(tile, frame, known ? null : "Concealed", !picking && !placing && commands.ContainsKey(slot),
                legal, placing ? 0 : Number(slot), (placing || picking) && !legal,
                side: item.seat, defending: item.defending, zone: item.zone,
                stat: known && !item.set && item.zone == CardZone.Monster ? (item.defending ? item.defense : item.attack) : null,
                activates: activations.Contains(slot));
        }
        void Pile(Transform row, int seat, CardZone zone)
        {
            int count = 0, preview = -1;
            bool legal = false, target = false, activates = false;
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i].zone != zone || cards[i].seat != seat) continue;
                if (presenting && pendingPileArrivals.Contains(i)) continue;
                count++;
                legal |= commands.ContainsKey(i);
                activates |= activations.Contains(i);
                target |= picking && CanPick(i);
                if ((zone == CardZone.Graveyard || zone == CardZone.Banished) && (preview < 0 || cards[preview].order < cards[i].order))
                    preview = i;
            }
            void OpenPile()
            {
                pileSeat = seat;
                pileZone = zone;
                Show(BoardWindow.Pile);
            }
            string label = BoardLabel(zone.ToString()) + "  " + count;
            Callback rightClick = DebugIdle() ? (Callback)(() => OpenDebugPile(seat, zone)) : RightClickBoard;
            var tile = Tile(row, preview < 0 ? null : cards[preview].card, label, OpenPile, rightClick,
                liveActor: preview < 0 ? null : OcgBoardActor(cards[preview]),
                liveName: preview < 0 ? null : cards[preview].name,
                concealed: preview >= 0 && (cards[preview].set || cards[preview].card == null), boardSlot: preview);
            if (presenting) RememberAnchor(tile, seat, zone, 0);
            string icon = zone == CardZone.Graveyard ? "Grave" : zone == CardZone.Banished ? "Exile" : "Stack";
            if (icon == "Stack") ShowDeckStack(boardTiles[tile], seat, zone == CardZone.ExtraDeck, presenting);
            Decorate(tile, "Spell", preview >= 0 ? null : icon, legal && !picking && !placing, target, 0,
                placing || picking && !target, label, seat, zone: zone, activates: activates);
        }
        int FindSlot(int seat, CardZone zone, int column)
        {
            for (int i = 0; i < cards.Length; i++)
            {
                var item = cards[i];
                if (item.zone != zone || seat >= 0 && item.seat != seat) continue;
                bool field = zone == CardZone.BackRow && item.column == DuelState.FieldColumn;
                if ((field ? -1 : item.column) == column) return i;
            }
            return -1;
        }
        void ZoneTile(Transform row, int seat, CardZone zone, int column, string label)
        {
            bool shared = column >= 5;
            int slot = FindSlot(shared ? -1 : seat, zone, column);
            OcgPlace? destination = legalZones.TryGetValue((shared ? -1 : seat, zone, column), out var z) ? z : (OcgPlace?)null;
            string frame = shared ? "Extra" : zone == CardZone.BackRow ? "Spell" : "Monster";
            if (slot >= 0) CardTile(row, slot, frame, destination);
            else
            {
                bool debugTarget = ocgDebugPlacing;
                void EmptyClick()
                {
                    if (debugTarget) { PickDebugZone(shared ? -1 : seat, zone, column); return; }
                    if (destination != null) Place(destination.Value);
                }
                Callback rightClick = DebugIdle() ? (Callback)(() => OpenDebugEmptyZone(shared ? -1 : seat, zone, column)) : RightClickBoard;
                var tile = Tile(row, null, label, EmptyClick, rightClick);
                if (presenting) RememberAnchor(tile, seat, zone, column);
                Decorate(tile, frame, "Seal", false, debugTarget || destination != null, 0,
                    !debugTarget && (placing || picking) && destination == null,
                    label, shared ? 0 : seat, zone: zone);
            }
        }
        void Seat(int seat)
        {
            bool top = seat == 1;
            Transform hand = top ? board.oppHand : board.hand;
            Transform front = top ? board.oppFront : board.frontZones;
            Transform rear = top ? board.oppBack : board.backZones;
            int held = 0;
            if (presenting)
            {
                held = PlaybackHandCount(seat);
                for (int i = 0; i < held; i++) CardTile(hand, PlaybackHandSlot(seat, i), handIndex: i);
            }
            else
                for (int i = 0; i < cards.Length; i++)
                    if (cards[i].zone == CardZone.Hand && cards[i].seat == seat) { held++; CardTile(hand, i); }
            var pb = host.Board.Players[host.SeatToCore(seat)];
            var plate = board.Plate(top);
            plate.ShowIcon(duelRoster?.ResolveDuelistPortrait(seat) ?? (top ? null : duelPlayer?.PortraitManager));
            if (presenting) plate.countRow.SetText(BoardLabel("Hand") + " " + held);
            if (changed || !plate.HasNameBinding)
            {
                var oppActor = top ? duelRoster?.ResolveDuelist(1) : null;
                string oppLabel = oppActor != null ? oppActor.FullName
                    : !string.IsNullOrEmpty(host.OpponentName) ? host.OpponentName
                    : DuelText("bot");
                string seatLabel = top
                    ? " · " + oppLabel
                    : (duelPlayer == null ? "" : " · " + duelPlayer.FullName);
                plate.BindName(DuelText(top ? "p2" : "p1") + seatLabel,
                    CoreLabel("inspect_duelist"), () => PreviewDuelist(seat, false));
            }
            if (changed || presenting && newSession && playbackHistoryEnd == 0)
            {
                plate.lpRow.SetText("LP " + pb.LP);
                plate.countRow.SetText(BoardLabel("Hand") + " " + held);
                var life = plate.lifeFill;
                life.anchorMax = new Vector2(Mathf.Clamp01(pb.LP / 8000f), life.anchorMax.y);
                plate.turnIndicator.SetActive(host.CoreToSeat(host.Board.TurnPlayer) == seat);
            }
            if (top) Pile(front, seat, CardZone.Graveyard);
            else ZoneTile(front, seat, CardZone.BackRow, -1, BoardLabel("Field spell"));
            Pile(rear, seat, top ? CardZone.Deck : CardZone.ExtraDeck);
            for (int col = 0; col < 5; col++)
            {
                ZoneTile(front, seat, CardZone.Monster, col, "M" + (col + 1));
                ZoneTile(rear, seat, CardZone.BackRow, col, "S/T " + (col + 1));
            }
            if (top) ZoneTile(front, seat, CardZone.BackRow, -1, BoardLabel("Field spell"));
            else Pile(front, seat, CardZone.Graveyard);
            Pile(rear, seat, top ? CardZone.ExtraDeck : CardZone.Deck);
        }

        bool anyPhase = false;
        foreach (bool h in hasPhase) anyPhase |= h;
        if (!popupOnly)
        {
            Seat(0);
            Seat(1);
            Pile(board.sharedZones, 1, CardZone.Banished);
            for (int i = 0; i < 5; i++)
            {
                if (i == 1 || i == 3) ZoneTile(board.sharedZones, -1, CardZone.Monster, i == 1 ? 5 : 6, "EMZ");
                else
                {
                    var blank = Tile(board.sharedZones, null, "", null, RightClickBoard);
                    blank.GetComponent<Image>().enabled = false;
                    Decorate(blank, null, null, false, false, 0, false);
                }
            }
            Pile(board.sharedZones, 0, CardZone.Banished);
            TrimStrip(board.oppHand);
            TrimStrip(board.hand);
            TrimStrip(board.oppBack);
            TrimStrip(board.oppFront);
            TrimStrip(board.sharedZones);
            TrimStrip(board.frontZones);
            TrimStrip(board.backZones);
            if (presenting) return;
            int links = host.Board.Chain.Count;
            string action = links > 0 ? Caption("chain") + " " + links + " · " +
                ColorDuelSeats(OcgChainLinkLine(host, links - 1)) : null;
            if (picking || placing) action = HistoryJoin(action, prompt);
            else if (host.BotTurn) action = HistoryJoin(action, CoreLabel("core_waiting"));
            BindTurnStatus(host.Board.Turn, host.CoreToSeat(host.Board.TurnPlayer), stage, action,
                human && !picking && !placing && anyPhase ? () => Show(BoardWindow.Phases) : (Callback)null,
                links > 0 ? ColorDuelSeats(OcgChainTip(host, false)) : null);
            board.ResetHeader();
            DrawHeader();
        }

        string PickCount()
        {
            string need = p.Kind == OcgPromptKind.SelectTribute || p.Kind == OcgPromptKind.SelectSum ? "" :
                p.Min == p.Max ? p.Min.ToString() : p.Min + "–" + p.Max;
            return string.Format(Caption("choose"), ocgPicks.Count, need);
        }
        // Status only. Every prompt, its controls and its answers live in the decision panel.
        void DrawHeader()
        {
            var hdr = board.headerRow;
            if (host.RestoreFailed)
            {
                AddRow(hdr, CoreLabel("restore_failed"));
                BindButton(hdr, board.resolve, CoreLabel("restart"), RestartOcgDuel);
                return;
            }
            if (host.Finished) { AddRow(hdr, ColorDuelSeats(OcgResult(host.Winner, host.Error))); return; }
            if (ocgDebugPlacing && ocgDebugSlot >= 0 && ocgDebugSlot < ocgSlotMeta.Count && ocgSlotMeta[ocgDebugSlot].info != null)
            {
                string cardName = OcgCardName(ocgSlotMeta[ocgDebugSlot].info.Code);
                AddRow(hdr, string.Format(DuelText("debug_select_zone"), cardName));
                BindButton(hdr, board.headerBack, Caption("back"), Reset);
                return;
            }
            if (!human) return;
            if (host.Board.Chain.Count != 0)
                BindButton(hdr, board.chain, Caption("chain") + " ×" + host.Board.Chain.Count, () => Show(BoardWindow.Chain));
        }

        // ---- windows ----
        var dismiss = board.commandMenu.dismissOverlay.gameObject;
        var pointer = dismiss.GetComponent<CardPointer>();
        int pickIndex = -1;
        string pickCommand = boardWindow == BoardWindow.Command && picking && pickSlots.TryGetValue(boardFocus, out pickIndex)
            ? OcgPickCommand(p, pickIndex) : null;
        if (boardWindow == BoardWindow.Command && pickCommand == null && !commands.ContainsKey(boardFocus))
        {
            boardWindow = ocgCommandOverPile ? BoardWindow.Pile : BoardWindow.None;
            boardFocus = -1;
        }
        bool overPile = boardWindow == BoardWindow.Command && ocgCommandOverPile;
        bool commandWindow = boardWindow is BoardWindow.Command or BoardWindow.Phases or BoardWindow.Exit or BoardWindow.DebugMenu or BoardWindow.Position;
        var cmdMenu = board.commandMenu;
        var pickerPopup = board.picker;
        var decision = board.decision;
        ClearRows(cmdMenu.commandsContent);
        ClearRows(decision.titleRow);
        ClearRows(pickerPopup.pickTitleRow);
        ClearRows(decision.buttonsRow);
        ClearRows(decision.optionsRow);
        // Buttons this flow has not bound yet keep their prefab state; hide them until bound below.
        decision.HideControls();
        pickerPopup.pickCloseButton.gameObject.SetActive(false);
        pickerPopup.foldButton.gameObject.SetActive(false);
        cmdMenu.confirmLeaveButton.gameObject.SetActive(false);    // bound only by the Exit window
        bool folder = boardWindow is BoardWindow.Pile or BoardWindow.Chain or BoardWindow.DebugBrowse;
        bool body = boardWindow is BoardWindow.Responses or BoardWindow.Choices;
        // Yes / no, options and positions: answer buttons over a blocked board.
        bool answers = boardWindow == BoardWindow.Roles;
        // Field picks and zones keep the board clickable: title and buttons only.
        bool boardPrompt = boardWindow == BoardWindow.None && (picking || placing);
        bool foldable = decisionWindow is BoardWindow.Responses or BoardWindow.Choices or BoardWindow.Roles;
        bool hasDecision = human && (foldable || picking || placing);
        // A card's command menu opened from the list keeps the list showing behind it, unblocked:
        // the dismiss overlay above the panel closes the menu and returns to the list.
        bool underCommand = boardWindow == BoardWindow.Command && !decisionFolded &&
            decisionWindow is BoardWindow.Responses or BoardWindow.Choices;
        if (commandWindow && !underCommand || answers || boardWindow == BoardWindow.None) EndSections();
        decision.SetState(hasDecision, body || answers || boardPrompt || underCommand, body || underCommand, body || answers);
        // A card's menu opened from a pile keeps the pile open behind it.
        pickerPopup.ShowFolder(folder || overPile, !folderFolded);
        // Each window owns its card list.
        var sectionHost = body ? decision.choicesContent : pickerPopup.choicesContent;
        decisionCancel = null;
        if (hasDecision)
        {
            var row = decision.buttonsRow;
            string title;
            if (decisionWindow == BoardWindow.Responses)
            {
                title = OcgResponseTitle(host, stage, out questionContext, out questionTip, out questionSlot, out questionSource);
                if (!p.Activatable.Exists(a => a.Forced))
                {
                    BindButton(row, decision.passButton, BoardLabel("Pass"), () => SendOcgReply(p.Pass()), Caption("pass hint"));
                    decisionCancel = () => SendOcgReply(p.Pass());
                }
            }
            else if (choices.Count > 0)
            {
                title = prompt ?? CoreLabel("choose_option");
                if (p.Kind is OcgPromptKind.EffectYesNo or OcgPromptKind.YesNo)
                    decisionCancel = () => SendOcgReply(p.No());
                BindOcgChoices(decision, choices, SendOcgReply);
            }
            else if (placing)
            {
                title = prompt;
                if (ocgPlaced.Count > 0)
                    BindButton(row, decision.undoButton, Caption("undo"), () => { ocgPlaced.Clear(); DrawBoard(); });
            }
            else
            {
                title = prompt ?? Caption("on field");
                if (p.Kind != OcgPromptKind.SelectUnselect)
                {
                    title += " · " + PickCount();
                    if (CanConfirm()) BindButton(row, decision.confirmButton, Caption("ok"), Confirm);
                }
                else if (p.Finishable)
                    BindButton(row, decision.confirmButton, CoreLabel("finish"), () => SendOcgReply(p.Finish()));
                if (body && fieldPick) BindButton(row, decision.fieldButton, Caption("field"), () => CancelBoardInput());
                if (p.Cancelable)
                {
                    BindButton(row, decision.passButton, Caption("back"), () => SendOcgReply(p.Cancel()));
                    decisionCancel = () => SendOcgReply(p.Cancel());
                }
            }
            BindDecisionTitle(decision, questionContext, title, questionTip, questionSlot, questionSource);
            // Field picks and zones have nothing to fold; card lists and answers do.
            if (foldable)
            {
                bool open = boardWindow == decisionWindow;
                BindButton(decision.titleRow, decision.foldButton, open ? "▽" : "△", () =>
                {
                    decisionFolded = open;
                    boardWindow = open ? BoardWindow.None : decisionWindow;
                    DrawBoard();
                }, Caption(open ? "fold" : "unfold"));
            }
        }
        pointer.click = pointer.right = Reset;
        // Modal prompts and folder views bring their own click catchers.
        dismiss.SetActive(boardWindow != BoardWindow.None && !body && !folder && !answers);
        cmdMenu.commandPanel.gameObject.SetActive(commandWindow);
        ClearRows(cmdMenu.closeInfoRow);
        cmdMenu.title.gameObject.SetActive(false);    // bound only by menus with a title
        if (commandWindow)
        {
            ResetDuelScroll(cmdMenu.commandsContent);
            // A position must be chosen: nothing to close.
            if (boardWindow != BoardWindow.Position)
                BindButton(cmdMenu.closeInfoRow, cmdMenu.closeInfoButton, "X", Reset, Caption("back"));
        }
        // Answer windows are complete: their answers were bound with the decision panel above.
        if (boardWindow == BoardWindow.None || answers) return;
        if (boardWindow == BoardWindow.Phases)
        {
            BindLabel(cmdMenu.closeInfoRow, cmdMenu.title, BoardLabel(phaseNames[stage]));
            for (int i = 0; i < phases.Length; i++)
            {
                if (!hasPhase[i]) continue;
                var reply = phases[i].reply;
                AddRow(cmdMenu.commandsContent, phases[i].label, () => SendOcgReply(reply));
            }
            cmdMenu.FitMatchCommands(board.decision.titleRow, board.cardInfo.cardInfoRoot, null);
            return;
        }
        if (boardWindow == BoardWindow.Position)
        {
            int source = OcgSlot(host, p.Card);
            var sourceCard = OcgCard(p.Card.Code);
            if (previewCard == null)
            {
                if (source >= 0 && cards[source].card != null) PreviewBoardSlot(source);
                else if (sourceCard != null) Preview(sourceCard, CardActor(sourceCard), OcgCardName(p.Card.Code));
            }
            if (p.Card.Code != 0) BindLabel(cmdMenu.closeInfoRow, cmdMenu.title, OcgCardName(p.Card.Code));
            AddRow(cmdMenu.commandsContent, prompt);
            foreach (var (label, reply) in positions)
                AddRow(cmdMenu.commandsContent, label, () => SendOcgReply(reply));
            cmdMenu.FitMatchCommands(board.decision.titleRow, board.cardInfo.cardInfoRoot, menuPoint);
            return;
        }
        if (boardWindow == BoardWindow.Exit)
        {
            bool won = host.FirstWinner >= 0;
            bool test = host.Transient;
            AddRow(cmdMenu.commandsContent, DuelText(won ? "victory_end" : test ? "end_test" : "leave"));
            BindButton(cmdMenu.commandsContent, cmdMenu.confirmLeaveButton,
                DuelText(won ? "victory_confirm" : test ? "end_test_confirm" : "confirm"),
                EndDuel, DuelText(won ? "victory_end_hint" : test ? "end_test_hint" : "leave_hint"));
            cmdMenu.FitMatchCommands(board.decision.titleRow, board.cardInfo.cardInfoRoot, null);
            return;
        }
        if (boardWindow == BoardWindow.Command)
        {
            if (cards[boardFocus].card != null)
            {
                PreviewBoardSlot(boardFocus);
                BindLabel(cmdMenu.closeInfoRow, cmdMenu.title, cards[boardFocus].name);
            }
            else AddRow(cmdMenu.commandsContent, BoardLabel("Hidden"));
            if (pickCommand != null)
                AddRow(cmdMenu.commandsContent, CoreLabel(pickCommand), () => SendOcgReply(p.Pick(pickIndex)));
            else
                foreach (var (label, reply, tip) in commands[boardFocus])
                    AddRow(cmdMenu.commandsContent, label, () => SendOcgReply(reply), tip);
            cmdMenu.FitMatchCommands(board.decision.titleRow, board.cardInfo.cardInfoRoot, menuPoint);
            // The pile behind the menu is redrawn below.
            if (!overPile) return;
        }
        if (boardWindow == BoardWindow.DebugMenu)
        {
            DrawOcgDebugMenu(host, cmdMenu, pickerPopup, board, RunDebugOp);
            return;
        }

        void GridCard(Transform section, int slot)
        {
            var item = cards[slot];
            bool debugBrowse = boardWindow == BoardWindow.DebugBrowse;
            bool choice = boardWindow == BoardWindow.Choices;
            bool enabled = !choice || CanPick(slot);
            var debugCard = debugBrowse && slot < ocgSlotMeta.Count && ocgSlotMeta[slot].info != null
                ? OcgCard(ocgSlotMeta[slot].info.Code) : item.card;
            string title = debugCard != null
                ? (item.card != null ? item.name : DuelNames.Card(debugCard))
                : BoardLabel("Hidden");
            void Click()
            {
                if (!enabled) return;
                if (debugBrowse)
                {
                    if (ocgDebugBrowseForZone)
                    {
                        ocgDebugSlot = slot;
                        ocgDebugBrowseForZone = false;
                        ocgDebugKind = OcgDebugMenuKind.PlacePosition;
                        Show(BoardWindow.DebugMenu);
                    }
                    else OpenDebugCard(slot);
                    return;
                }
                if (choice) Pick(slot);
                else if (boardWindow == BoardWindow.Chain) PreviewBoardSlot(slot);
                else MenuAt(slot);
            }
            Callback rightClick = DebugIdle() ? (Callback)(() => OpenDebugCard(slot)) : body ? (Callback)DismissDecision : Reset;
            var tile = Tile(section, debugCard, title, Click, rightClick,
                liveActor: debugCard != null ? (item.card != null ? OcgBoardActor(item) : CardActor(debugCard)) : null,
                liveName: debugCard != null ? title : null,
                concealed: debugCard == null, boardSlot: slot,
                showSetFace: !debugBrowse && item.card != null && item.set);
            Decorate(tile, null, debugCard == null ? "Concealed" : null,
                (boardWindow == BoardWindow.Pile || overPile) && commands.ContainsKey(slot), false,
                choice ? Number(slot) : 0, !enabled, debugCard == null ? title : null, item.seat, thumbnail: true,
                activates: activations.Contains(slot));
            boardTiles[tile].Fade(choice && enabled && PicksFull(slot));
        }
        void Groups(IEnumerable<int> slots)
        {
            var bySection = new Dictionary<(int, CardZone), List<int>>();
            var order = new List<(int, CardZone)>();
            foreach (int slot in slots)
            {
                var key = (cards[slot].seat, cards[slot].zone);
                if (!bySection.TryGetValue(key, out var list)) { bySection[key] = list = new List<int>(); order.Add(key); }
                list.Add(slot);
            }
            foreach (var key in order)
            {
                var section = BeginSection(sectionHost, DuelText(key.Item1 == 0 ? "p1" : "p2") + " · " + BoardLabel(key.Item2.ToString()));
                foreach (int slot in bySection[key]) GridCard(section, slot);
            }
        }
        if (boardWindow == BoardWindow.Choices)
        {
            Groups(gridSlots);
            EndSections();
            return;
        }
        if (boardWindow == BoardWindow.Chain)
        {
            var chain = host.Board.Chain;
            OcgChainSource(host, out int chainSlot, out var chainCard);
            BindSourceTitle(pickerPopup.pickTitleRow, pickerPopup.title,
                Caption("chain") + (chain.Count > 0 ? " · " + OcgChainLinkLine(host, chain.Count - 1) : ""),
                OcgChainTip(host), chainSlot, chainCard);
            for (int i = host.Board.Chain.Count - 1; i >= 0; i--)
            {
                var link = host.Board.Chain[i];
                int slot = OcgSlot(host, new OcgCardRef { Code = link.Code, Controller = link.Controller, Location = link.Location, Sequence = link.Sequence });
                var section = BeginSection(sectionHost, (i + 1) + " · " + OcgCardName(link.Code));
                if (slot >= 0) GridCard(section, slot);
            }
        }
        else if (boardWindow == BoardWindow.Responses)
        {
            Groups(commands.Keys);
        }
        else if (boardWindow == BoardWindow.DebugBrowse)
        {
            var slots = new List<int>();
            if (ocgDebugBrowseForZone)
            {
                BindButton(pickerPopup.pickTitleRow, pickerPopup.title, DuelText("debug_pick_for_zone"), null);
                for (int i = 0; i < cards.Length && i < ocgSlotMeta.Count; i++)
                {
                    if (ocgSlotMeta[i].info == null) continue;
                    var z = cards[i].zone;
                    if (z is CardZone.Hand or CardZone.Deck or CardZone.ExtraDeck or CardZone.Graveyard or CardZone.Banished)
                        slots.Add(i);
                }
            }
            else
            {
                BindButton(pickerPopup.pickTitleRow, pickerPopup.title, DuelText("debug_title") + " · " +
                    DuelText(ocgDebugSeat == 0 ? "p1" : "p2") + " · " + BoardLabel(ocgDebugPileZone.ToString()), null);
                for (int i = 0; i < cards.Length && i < ocgSlotMeta.Count; i++)
                    if (ocgSlotMeta[i].info != null && cards[i].seat == ocgDebugSeat && cards[i].zone == ocgDebugPileZone)
                        slots.Add(i);
            }
            Groups(slots);
        }
        else if (boardWindow == BoardWindow.Pile || overPile)
        {
            int hidden = 0;
            var visible = new List<int>();
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i].seat != pileSeat || cards[i].zone != pileZone) continue;
                if (cards[i].card == null) hidden++;
                else visible.Add(i);
            }
            Groups(visible);
            BindPileTitle(pickerPopup, visible, hidden);
        }
        EndSections();
        if (folder || overPile)
        {
            // Folded views show the title row only. Choosing a card for a debug zone is cancelled, not closed.
            if (!folderFolded)
            {
                string closeLabel = boardWindow == BoardWindow.DebugBrowse && ocgDebugBrowseForZone ? Caption("back") :
                    string.Format(CoreLabel("close_view"), boardWindow == BoardWindow.Chain ? Caption("chain") :
                        BoardLabel((boardWindow == BoardWindow.DebugBrowse ? ocgDebugPileZone : pileZone).ToString()));
                // Over a card's menu, closing the pile closes both.
                BindButton(pickerPopup.pickTitleRow, pickerPopup.pickCloseButton, closeLabel,
                    overPile ? (System.Action)ClosePileUnderCommand : Reset, CoreLabel("close_hint"));
            }
            BindButton(pickerPopup.pickTitleRow, pickerPopup.foldButton, folderFolded ? "▽" : "△", () =>
            {
                folderFolded = !folderFolded;
                DrawBoard(true);
            }, Caption(folderFolded ? "unfold" : "fold"));
        }
    }

    private static (byte loc, int seq) OcgZoneToCore(int seat, CardZone zone, int column)
    {
        if (zone == CardZone.Monster)
        {
            if (column >= 5)
                return (OcgLocation.MZone, seat == 0 ? column : (column == 5 ? 6 : 5));
            return (OcgLocation.MZone, seat == 0 ? column : 4 - column);
        }
        if (column < 0) return (OcgLocation.SZone, 5);
        return (OcgLocation.SZone, seat == 0 ? column : 4 - column);
    }

    private void DrawOcgDebugMenu(OcgDuelHost host, initScript_DuelCommandMenu cmdMenu,
        initScript_DuelPickerPopup pickerPopup, scr_Menu_DuelBoard board, System.Action<System.Func<bool>> runOp)
    {
        var content = cmdMenu.commandsContent;
        string SeatName(int seat) => DuelText(seat == 0 ? "p1" : "p2");

        if (ocgDebugKind == OcgDebugMenuKind.Pile)
        {
            int seat = ocgDebugSeat;
            var zone = ocgDebugPileZone;
            string sName = SeatName(seat);
            var pb = host.Board.Players[host.SeatToCore(seat)];
            AddRow(content, DuelText("debug_title") + " · " + sName + " · " + BoardLabel(zone.ToString()));
            AddRow(content, DuelText("debug_browse_pile"), () =>
            {
                ocgDebugBrowseForZone = false;
                folderFolded = false;
                boardWindow = BoardWindow.DebugBrowse;
                DrawBoard(true);
            }, DuelText("debug_browse_hint"));
            if (zone == CardZone.Deck)
            {
                if (pb.Deck.Count > 0)
                {
                    AddRow(content, string.Format(DuelText("debug_draw"), sName), () => runOp(() => host.DebugDraw(seat)));
                    AddRow(content, string.Format(DuelText("debug_mill"), sName), () => runOp(() => host.DebugMill(seat)));
                }
                AddRow(content, string.Format(DuelText("debug_shuffle"), sName), () => runOp(() => host.DebugShuffleDeck(seat)));
            }
            AddRow(content, string.Format(DuelText("debug_reset_player"), sName), () => runOp(() => host.DebugResetPlayerUses(seat)));
            AddRow(content, string.Format(DuelText("debug_lp_add"), sName), () => runOp(() => host.DebugSetLP(seat, pb.LP + 1000)));
            AddRow(content, string.Format(DuelText("debug_lp_sub"), sName), () => runOp(() => host.DebugSetLP(seat, pb.LP - 1000)));
            AddRow(content, string.Format(DuelText("debug_lp_8000"), sName), () => runOp(() => host.DebugSetLP(seat, 8000)));
            AddRow(content, string.Format(DuelText("debug_lp_100"), sName), () => runOp(() => host.DebugSetLP(seat, 100)));
            cmdMenu.FitMatchCommands(board.decision.titleRow, board.cardInfo.cardInfoRoot, menuPoint);
            return;
        }

        if (ocgDebugSlot < 0 || ocgDebugSlot >= ocgSlotMeta.Count || ocgSlotMeta[ocgDebugSlot].info == null)
        {
            boardWindow = BoardWindow.None;
            cmdMenu.commandPanel.gameObject.SetActive(false);
            return;
        }
        var meta = ocgSlotMeta[ocgDebugSlot];
        var cardObj = OcgCard(meta.info.Code);
        string cardName = OcgCardName(meta.info.Code);
        if (cardObj != null) Preview(cardObj, CardActor(cardObj), cardName, ocgDebugSlot);
        BindLabel(cmdMenu.closeInfoRow, cmdMenu.title, cardName);

        if (ocgDebugKind == OcgDebugMenuKind.PlacePosition)
        {
            AddRow(content, DuelText("debug_title"));
            bool shared = ocgDebugDstSeat < 0;
            bool monsterZone = ocgDebugDstZone == CardZone.Monster;
            void AddPositionOptions(int targetSeat, string prefix)
            {
                var (loc, seq) = OcgZoneToCore(targetSeat, ocgDebugDstZone, ocgDebugDstColumn);
                if (monsterZone)
                {
                    AddRow(content, prefix + DuelText("debug_pos_atk"), () => runOp(() =>
                        host.DebugMoveCard(meta.seat, meta.location, meta.sequence, targetSeat, loc, seq, OcgPosition.FaceUpAttack, ocgDebugSpecialSummon)));
                    AddRow(content, prefix + DuelText("debug_pos_def"), () => runOp(() =>
                        host.DebugMoveCard(meta.seat, meta.location, meta.sequence, targetSeat, loc, seq, OcgPosition.FaceUpDefense, ocgDebugSpecialSummon)));
                    AddRow(content, prefix + DuelText("debug_pos_set"), () => runOp(() =>
                        host.DebugMoveCard(meta.seat, meta.location, meta.sequence, targetSeat, loc, seq, OcgPosition.FaceDownDefense, ocgDebugSpecialSummon)));
                }
                else
                {
                    AddRow(content, prefix + DuelText("debug_pos_faceup"), () => runOp(() =>
                        host.DebugMoveCard(meta.seat, meta.location, meta.sequence, targetSeat, loc, seq, OcgPosition.FaceUp, false)));
                    AddRow(content, prefix + DuelText("debug_pos_set"), () => runOp(() =>
                        host.DebugMoveCard(meta.seat, meta.location, meta.sequence, targetSeat, loc, seq, OcgPosition.FaceDown, false)));
                }
            }
            if (shared)
            {
                AddPositionOptions(0, SeatName(0) + " · ");
                AddPositionOptions(1, SeatName(1) + " · ");
            }
            else AddPositionOptions(ocgDebugDstSeat, "");
            cmdMenu.FitMatchCommands(board.decision.titleRow, board.cardInfo.cardInfoRoot, menuPoint);
            return;
        }

        if (ocgDebugKind == OcgDebugMenuKind.ChangePosition)
        {
            AddRow(content, DuelText("debug_title"));
            if (meta.location == OcgLocation.MZone)
            {
                AddRow(content, DuelText("debug_pos_atk"), () => runOp(() => host.DebugSetPosition(meta.seat, meta.location, meta.sequence, OcgPosition.FaceUpAttack)));
                AddRow(content, DuelText("debug_pos_def"), () => runOp(() => host.DebugSetPosition(meta.seat, meta.location, meta.sequence, OcgPosition.FaceUpDefense)));
                AddRow(content, DuelText("debug_pos_set"), () => runOp(() => host.DebugSetPosition(meta.seat, meta.location, meta.sequence, OcgPosition.FaceDownDefense)));
            }
            else
            {
                AddRow(content, DuelText("debug_pos_faceup"), () => runOp(() => host.DebugSetPosition(meta.seat, meta.location, meta.sequence, OcgPosition.FaceUp)));
                AddRow(content, DuelText("debug_pos_set"), () => runOp(() => host.DebugSetPosition(meta.seat, meta.location, meta.sequence, OcgPosition.FaceDown)));
            }
            cmdMenu.FitMatchCommands(board.decision.titleRow, board.cardInfo.cardInfoRoot, menuPoint);
            return;
        }

        // Default: OcgDebugMenuKind.Card
        bool onField = meta.location == OcgLocation.MZone || meta.location == OcgLocation.SZone;
        int ownerSeat = host.CoreToSeat(meta.info.Owner);
        int otherSeat = 1 - meta.seat;
        AddRow(content, DuelText("debug_title"));

        AddRow(content, DuelText("debug_spsummon_field"), () =>
        {
            ocgDebugSpecialSummon = true;
            ocgDebugPlacing = true;
            boardWindow = BoardWindow.None;
            DrawBoard();
        });
        AddRow(content, DuelText("debug_place_field"), () =>
        {
            ocgDebugSpecialSummon = false;
            ocgDebugPlacing = true;
            boardWindow = BoardWindow.None;
            DrawBoard();
        });
        if (onField)
        {
            AddRow(content, DuelText("debug_change_pos"), () =>
            {
                ocgDebugKind = OcgDebugMenuKind.ChangePosition;
                DrawBoard(true);
            });
            AddRow(content, string.Format(DuelText("debug_switch_control"), SeatName(otherSeat)), () => runOp(() =>
                host.DebugMoveCard(meta.seat, meta.location, meta.sequence, otherSeat, meta.location, 0xff, meta.info.Position, false)));
            AddRow(content, DuelText("debug_counter_add"), () => runOp(() => host.DebugAddCounter(meta.seat, meta.location, meta.sequence, 1)));
            if (boardSnapshot[ocgDebugSlot].counters > 0)
                AddRow(content, DuelText("debug_counter_sub"), () => runOp(() => host.DebugAddCounter(meta.seat, meta.location, meta.sequence, -1)));
            if (boardSnapshot[ocgDebugSlot].materials > 0)
                AddRow(content, DuelText("debug_detach_all"), () => runOp(() => host.DebugDetachAll(meta.seat, meta.location, meta.sequence)));
        }
        AddRow(content, DuelText("debug_reset_card"), () => runOp(() => host.DebugResetCardUses(meta.seat, meta.location, meta.sequence)));

        if (meta.location != OcgLocation.Hand || meta.seat != 0)
            AddRow(content, string.Format(DuelText("debug_send_hand"), SeatName(0)), () => runOp(() =>
                host.DebugMoveCard(meta.seat, meta.location, meta.sequence, 0, OcgLocation.Hand, 0, OcgPosition.FaceUp)));
        if (meta.location != OcgLocation.Hand || meta.seat != 1)
            AddRow(content, string.Format(DuelText("debug_send_hand"), SeatName(1)), () => runOp(() =>
                host.DebugMoveCard(meta.seat, meta.location, meta.sequence, 1, OcgLocation.Hand, 0, OcgPosition.FaceUp)));
        if (meta.location != OcgLocation.Grave)
            AddRow(content, DuelText("debug_send_gy"), () => runOp(() =>
                host.DebugMoveCard(meta.seat, meta.location, meta.sequence, ownerSeat, OcgLocation.Grave, 0, OcgPosition.FaceUp)));
        AddRow(content, DuelText("debug_banish_up"), () => runOp(() =>
            host.DebugMoveCard(meta.seat, meta.location, meta.sequence, ownerSeat, OcgLocation.Removed, 0, OcgPosition.FaceUp)));
        AddRow(content, DuelText("debug_banish_down"), () => runOp(() =>
            host.DebugMoveCard(meta.seat, meta.location, meta.sequence, ownerSeat, OcgLocation.Removed, 0, OcgPosition.FaceDown)));
        AddRow(content, DuelText("debug_deck_top"), () => runOp(() =>
            host.DebugMoveCard(meta.seat, meta.location, meta.sequence, ownerSeat, OcgLocation.Deck, 0, OcgPosition.FaceDown)));
        AddRow(content, DuelText("debug_deck_bottom"), () => runOp(() =>
            host.DebugMoveCard(meta.seat, meta.location, meta.sequence, ownerSeat, OcgLocation.Deck, 1, OcgPosition.FaceDown)));
        AddRow(content, DuelText("debug_deck_shuffle"), () => runOp(() =>
            host.DebugMoveCard(meta.seat, meta.location, meta.sequence, ownerSeat, OcgLocation.Deck, 2, OcgPosition.FaceDown)));
        AddRow(content, DuelText("debug_extra_down"), () => runOp(() =>
            host.DebugMoveCard(meta.seat, meta.location, meta.sequence, ownerSeat, OcgLocation.Extra, 0, OcgPosition.FaceDownDefense)));
        AddRow(content, DuelText("debug_extra_up"), () => runOp(() =>
            host.DebugMoveCard(meta.seat, meta.location, meta.sequence, ownerSeat, OcgLocation.Extra, 0, OcgPosition.FaceUp)));

        cmdMenu.FitMatchCommands(board.decision.titleRow, board.cardInfo.cardInfoRoot, menuPoint);
    }
}
