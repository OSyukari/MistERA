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
    private OcgDuelHost ocgEventHost;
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
                    tuner = c.tuner,
                    hasCharacter = !string.IsNullOrEmpty(c.eraCharacter) || (c.eraLinks != null && c.eraLinks.Length > 0)
                });
            }
            OcgLibrary.AddCatalogCards(rows);
            ocgLibraryCatalogCount = all.Count;
        }
        return true;
    }

    private static string CoreLabel(string key) => BoardLabel("Board " + key);

    // ---- duel start ----

    // True when a duel (Practice or NPC, normal or Dark) can run on OcgDuelHost.
    private bool CanStartOcgDuel(DuelDecks.Entry first, DuelDecks.Entry second, List<int> unsupported = null)
    {
        if (first == null || second == null) return false;
        if (!EnsureOcgLibrary()) return false;
        bool ok = true;
        for (int seat = 0; seat < 2; seat++)
        {
            foreach (var (card, side, _) in DeckPreviewCards(seat == 0 ? first : second))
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
        }
        return ok;
    }

    // Duels (Practice or NPC, normal or Dark) whose every card runs on the core use OcgDuelHost.
    private bool TryStartOcgDuel(DuelDecks.Entry first, DuelDecks.Entry second, bool practice, bool dark, Character_Trainable opponent = null)
    {
        if (first == null || second == null) return false;
        if (!EnsureOcgLibrary()) return false;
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
                if (card.id <= 0 || !OcgDuelHost.Supports((uint)card.id)) return false;
                (card.recipe == null ? main : extra).Add((uint)card.id);
                allCodes.Add((uint)card.id);
                if (!art.ContainsKey(card.id)) art[card.id] = cardArt;
            }
            mains[seat] = main.ToArray();
            extras[seat] = extra.ToArray();
        }
        int firstSeat = firstChoice == 2 ? Random.Range(0, 2) : firstChoice;
        var linkedGenders = duelRoster != null ? duelRoster.SnapshotGenderStrings() : null;
        var genders = OcgDuelHost.GenderTable(allCodes, linkedGenders);
        var duelistCodes = new int[2];
        if (duelPlayer != null)
        {
            int p0Card = duelRoster != null && duelRoster.TryGetDuelistCard(duelPlayer.RefID, out int bound0)
                ? bound0 : OcgDuelHost.DuelistAvatarSeat0;
            duelistCodes[0] = p0Card;
            int g0 = OcgEraCards.GenderCode(EraDuelRoster.ExactGender(duelPlayer));
            if (g0 != OcgEraCards.GenderNone) genders[p0Card] = g0;
        }
        if (!practice && opponent != null)
        {
            int p1Card = duelRoster != null && duelRoster.TryGetDuelistCard(opponent.RefID, out int bound1)
                ? bound1 : OcgDuelHost.DuelistAvatarSeat1;
            duelistCodes[1] = p1Card;
            int g1 = OcgEraCards.GenderCode(EraDuelRoster.ExactGender(opponent));
            if (g1 != OcgEraCards.GenderNone) genders[p1Card] = g1;
        }
        var host = new OcgDuelHost((uint)Random.Range(1, int.MaxValue), mains, extras, firstSeat, false, true,
            genders: genders, dark: dark, duelistCodes: duelistCodes)
        {
            Practice = practice, OpponentRefId = opponent?.RefID ?? -1, FirstModule = deckChoice[0], SecondModule = deckChoice[1], Art = art
        };
        host.Level[1] = PracticeBotLevel;       // practice setup's CPU strength button
        ocgHost = host;
        AttachOcgEvents(host);
        scr_System_CampaignManager.current.SetOcgDuelHost(host);    // saved and restored with the campaign
        host.Step();        // to the first stop; the bot's actions are then paced by the board
        return true;
    }

    private void AttachOcgEvents(OcgDuelHost host)
    {
        if (host == null || ocgEventHost == host) return;
        if (ocgEventHost != null) ocgEventHost.StageNotified -= OnOcgStageNotified;
        ocgEventHost = host;
        host.StageNotified += OnOcgStageNotified;
        if (duelRoster != null && duelRoster.ResolveDuelist(0) == null && duelPlayer != null)
        {
            duelRoster.BindDuelist(0, duelPlayer.RefID);
            if (host.OpponentRefId >= 0) duelRoster.BindDuelist(1, host.OpponentRefId);
        }
    }

    private void OnOcgStageNotified(string text, int seat, int[] values)
    {
        if (string.IsNullOrEmpty(text) || !text.StartsWith("duel:")) return;
        int sep = text.IndexOf(':', 5);
        if (sep <= 5 || sep >= text.Length - 1) return;
        if (!int.TryParse(text.Substring(5, sep - 5), out int cardId)) return;
        string trigger = text.Substring(sep + 1);
        var cm = scr_System_CampaignManager.current;
        if (cm == null) return;

        int sourceCode = values != null && values.Length > 0 ? values[0] : cardId;
        int counters = values != null && values.Length > 1 ? values[1] : 0;
        int targetCount = values != null && values.Length > 2 ? values[2] : 0;

        Character_Trainable ResolveCardActor(int code)
        {
            if (code == OcgDuelHost.DuelistAvatarSeat0) return duelRoster?.ResolveDuelist(0) ?? cm.Player;
            if (code == OcgDuelHost.DuelistAvatarSeat1) return duelRoster?.ResolveDuelist(1);
            if (duelRoster != null)
            {
                var actor = duelRoster.Resolve(code);
                if (actor != null) return actor;
            }
            var card = OcgCard((uint)code);
            return card != null ? EraDuelActors.FindProjection(EraDuelActors.Identity(card)) : null;
        }

        var source = ResolveCardActor(sourceCode);
        var targets = new List<Character_Trainable>();
        if (values != null)
        {
            for (int i = 0; i < targetCount && 3 + i * 2 + 1 < values.Length; i++)
            {
                var t = ResolveCardActor(values[3 + i * 2 + 1]);
                if (t != null && !targets.Contains(t)) targets.Add(t);
            }
        }
        var owner = duelRoster != null && seat >= 0 ? duelRoster.ResolveDuelist(seat) : (seat == 0 ? cm.Player : null);
        var opponent = duelRoster != null && seat >= 0 ? duelRoster.ResolveDuelist(1 - seat) : (seat == 1 ? cm.Player : null);
        if (targets.Count == 0 && cardId == 79651 && trigger == "den" && opponent != null)
            targets.Add(opponent);
        if (cardId == 0 && trigger == "arousal_clear")
        {
            if (duelRoster != null)
                foreach (var t in targets) duelRoster.SetOcgArousal(t, false);
            return;
        }
        if (cardId == 0 && trigger == "arousal_set" && duelRoster != null)
        {
            foreach (var t in targets) duelRoster.SetOcgArousal(t, true);
        }
        if (cardId == 0 && trigger.StartsWith("mat_generic_", System.StringComparison.Ordinal) && source != null)
            targets.RemoveAll(t => t == null || t == source || t.RefID == source.RefID);
        var selfActor = source ?? owner ?? cm.Player;
        if (selfActor == null) return;

        var females = new List<Character_Trainable>();
        var males = new List<Character_Trainable>();
        if (ocgHost != null)
        {
            for (int p = 0; p < 2; p++)
            {
                var pl = ocgHost.Board.Players[p];
                if (pl == null) continue;
                for (int i = 0; i < pl.MZone.Length; i++)
                {
                    var mc = pl.MZone[i];
                    if (mc == null || mc.Code == 0) continue;
                    var a = ResolveCardActor((int)mc.Code);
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
        if (cardId == 0 && trigger.StartsWith("mat_", System.StringComparison.Ordinal))
        {
            append["duelSummonKind"] = new List<string> { OcgSummonKindKey(counters) };
            append["duelRandom2"] = new List<string> { Random.Range(0, 2).ToString(System.Globalization.CultureInfo.InvariantCulture) };
            append["duelRandom3"] = new List<string> { Random.Range(0, 3).ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
        EraDuelEvents.TryStartTrigger(selfActor, scopes, append, null, null,
            reason => Debug.LogWarning($"[OcgDuelTrigger skipped] card={cardId} trigger={trigger} source={source?.FirstName ?? "none"} targets={targets.Count}: {reason}"),
            allowSafeMode: cardId == 0 && IsSfwMaterialTrigger(trigger));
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

    // After a failed restore (the game changed since the save): a fresh duel from the saved config.
    private void RestartOcgDuel()
    {
        var old = ocgHost;
        if (old?.RestoredFrom == null) return;
        var fresh = OcgDuelHost.Restart(old.RestoredFrom, (uint)Random.Range(1, int.MaxValue));
        ocgHost = fresh;
        scr_System_CampaignManager.current.SetOcgDuelHost(fresh);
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

    private void DrawPracticeBotLevel()
    {
        var level = PracticeBotLevel;
        string name = DuelText(level == OcgBotLevel.Easy ? "bot_easy" : "bot_medium");
        BindButton(SetupCanvas.settings.settingsRoot, SetupCanvas.settings.selectDuelistButton,
            string.Format(DuelText("bot_level"), name), () =>
            {
                int i = System.Array.IndexOf(PracticeBotLevels, PracticeBotLevel);
                PracticeBotLevel = PracticeBotLevels[(i + 1) % PracticeBotLevels.Length];
                DrawPracticeBotLevel();
            }, DuelText("bot_level_hint"));
    }

    // The bot plays one main action at a time with a pause and a redraw between, so the player can follow it.
    private const float OcgBotPause = 0.5f;
    private bool ocgPacing;

    private System.Collections.IEnumerator PaceOcgBot(OcgDuelHost host)
    {
        ocgPacing = true;
        try
        {
            var pause = new WaitForSecondsRealtime(OcgBotPause);
            while (host == ocgHost && host.BotTurn)
            {
                yield return pause;
                while (scr_UpdateHandler.current.Lock) yield return null;
                if (this == null || host != ocgHost || !liveBoard || cardPage == null || !cardPage.activeInHierarchy) yield break;
                // Medium bots plan the turn on a worker thread; the board keeps rendering while it thinks.
                host.BeginPlanning();
                while (host.PlanPending) yield return null;
                if (this == null || host != ocgHost || !liveBoard) yield break;
                host.Step();
                boardSnapshot = null;
                RebuildDuel();
            }
        }
        finally { ocgPacing = false; }
    }

    // ---- match page ----

    private void DrawOcgMatch()
    {
        var host = ocgHost;
        AttachOcgEvents(host);
        DrawBoard();
        DrawOcgSidebar(host);
        var board = BoardCanvas;
        board.matchActionsRow.gameObject.SetActive(true);
        BindButton(board.matchActionsRow, board.matchBack, DuelText("step_away"), StepAwayFromDuel, DuelText("step_away_hint"));
        if (host.Finished) BindButton(board.matchActionsRow, board.leave, DuelText("done"), EndDuel);
        else BindButton(board.matchActionsRow, board.leave, DuelText("leave"), AskToSurrender, DuelText("leave_hint"));
        if (host.BotTurn && !ocgPacing && runner != null) runner.StartCoroutine(PaceOcgBot(host));
    }

    private void DrawOcgSidebar(OcgDuelHost host)
    {
        var col = BoardCanvas.historyColumn;
        col.rightColumnRoot.gameObject.SetActive(true);
        col.rightTabsRow.gameObject.SetActive(true);
        BindButton(col.rightTabsRow, col.historyTab, DuelText("log"), () => { }, DuelText("log_hint"), toggled: true);
        BindButton(col.rightTabsRow, col.calculatorTab, DuelText("calculator_tab"), null, CoreLabel("core_unavailable"));
        col.historyColumnRoot.gameObject.SetActive(true);
        col.calculator.gameObject.SetActive(false);
        col.historyHeaderRow.gameObject.SetActive(false);
        col.olderButton.gameObject.SetActive(false);
        col.newerButton.gameObject.SetActive(false);
        ClearRows(col.historyContent);
        foreach (var block in historyBlocks) block.root.gameObject.SetActive(false);
        int start = Mathf.Max(0, host.Log.Count - HistoryPageSize * 2);
        for (int i = start; i < host.Log.Count; i++)
        {
            string line = OcgLogLine(host.Log[i]);
            if (line != null) AddRow(col.historyContent, ColorDuelSeats(line));
        }
        ResetDuelScroll(col.historyContent);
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
            case OcgMsg.StageNotify: return e.Text != null && e.Text.StartsWith("duel:") ? null : seat + e.Text;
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

    private static Card OcgCard(uint code)
    {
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

    private Character_Trainable OcgBoardActor(BoardCard item)
    {
        if (item.card == null) return null;
        int id = item.actorId > 0 ? item.actorId : item.card.id;
        if (id == OcgDuelHost.DuelistAvatarSeat0) return duelRoster?.ResolveDuelist(0) ?? duelPlayer;
        if (id == OcgDuelHost.DuelistAvatarSeat1) return duelRoster?.ResolveDuelist(1);
        if (duelRoster != null)
        {
            var actor = duelRoster.Resolve(id);
            if (actor != null) return actor;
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
        var list = new List<BoardCard>();
        var infos = new List<OcgCardInfo>();      // per slot (null for Xyz materials), valid during this build only
        var equips = new List<(int slot, uint target)>();
        ocgSlots.Clear();
        ocgSlotMeta.Clear();

        void Add(int seat, CardZone zone, int column, OcgCardInfo c, byte location, int sequence, int order)
        {
            var item = new BoardCard { zone = zone, seat = seat, column = column, attachedTo = -1, equippedTo = -1, order = order };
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
            int slot = list.Count;
            ocgSlots[key] = slot;
            list.Add(item);
            infos.Add(c);
            ocgSlotMeta.Add(new OcgSlotMeta { seat = seat, location = location, sequence = sequence, info = c });
            if (c.HasEquipTarget) equips.Add((slot, c.EquipTarget));
            for (int k = 0; k < c.Overlay.Count; k++)
            {
                var material = new BoardCard { zone = CardZone.Attached, seat = seat, attachedTo = slot, equippedTo = -1, order = k };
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
            var stored = c.CurrentCode != 0 && c.CurrentCode != c.Code ? OcgCard(c.CurrentCode) : null;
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
        description >= 0x10 ? string.Format(CoreLabel("effect_n"), (description & 0xf) + 1) : Caption("effect");

    private void SendOcgReply(OcgReply reply)
    {
        var host = ocgHost;
        if (host == null || !host.AwaitingHuman) return;
        ClearBoardFocus();
        host.Reply(reply);
        boardSnapshot = null;
        RebuildDuel();
    }

    // ---- board ----

    private void DrawOcgBoard(bool popupOnly)
    {
        var host = ocgHost;
        var p = host.Prompt;
        long version = host.Replies.Count * 1024L + host.Retries + host.DebugVersion * 1048576L + (host.Finished ? 1L << 40 : 0);
        bool newSession = ocgBoardHost != host;
        bool changed = newSession || version != ocgBoardVersion || boardSnapshot == null;
        if (changed)
        {
            if (boardSnapshot != null) cardPage.GetComponent<scr_Canvas_tooltipHandler>().NotifyExit();
            ocgBoardHost = host;
            ocgBoardVersion = version;
            ClearBoardFocus();
            Preview(null, null);
            menuPoint = null;
            BuildOcgSnapshot(host);
            popupOnly = false;
            artwork.BeginPage();
        }
        var cards = boardSnapshot;
        bool human = host.AwaitingHuman;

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
        var phases = new (string label, OcgReply reply)[phaseCodes.Length];
        var hasPhase = new bool[phaseCodes.Length];
        var choices = new List<(string label, OcgReply reply)>();
        var pickSlots = new Dictionary<int, int>();       // slot -> index into Cards (or Cards.Count + Selected index)
        string prompt = null;
        bool picking = false, placing = false, responding = false;

        void Command(OcgCardRef c, string label, OcgReply reply, string tip = null)
        {
            int slot = OcgSlot(host, c);
            if (slot < 0) return;
            if (!commands.TryGetValue(slot, out var list)) commands[slot] = list = new List<(string, OcgReply, string)>();
            list.Add((label, reply, tip));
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
                    for (int i = 0; i < p.SpSummonable.Count; i++) Command(p.SpSummonable[i], Caption("summon"), p.SpSummon(i));
                    for (int i = 0; i < p.Repositionable.Count; i++) Command(p.Repositionable[i], BoardLabel("Change position"), p.Reposition(i));
                    for (int i = 0; i < p.MSettable.Count; i++) Command(p.MSettable[i], BoardLabel("Set"), p.SetMonster(i));
                    for (int i = 0; i < p.SSettable.Count; i++) Command(p.SSettable[i], BoardLabel("Set"), p.SetSpellTrap(i));
                    for (int i = 0; i < p.Activatable.Count; i++)
                        Command(p.Activatable[i].Card, OcgEffectLabel(p.Activatable[i].Description), p.Activate(i));
                    if (p.CanBattlePhase) Phase(3, p.BattlePhase());
                    if (p.CanEndPhase) Phase(5, p.EndPhase());
                    break;
                case OcgPromptKind.BattleCommand:
                    for (int i = 0; i < p.Activatable.Count; i++)
                        Command(p.Activatable[i].Card, OcgEffectLabel(p.Activatable[i].Description), p.Activate(i));
                    for (int i = 0; i < p.Attackers.Count; i++)
                        Command(p.Attackers[i].Card, p.Attackers[i].DirectAttack ? BoardLabel("Direct attack") : Caption("attack"), p.Attack(i));
                    if (p.CanMain2) Phase(4, p.Main2());
                    if (p.CanEndPhase) Phase(5, p.EndPhase());
                    break;
                case OcgPromptKind.SelectChain:
                    responding = true;
                    for (int i = 0; i < p.Activatable.Count; i++)
                        Command(p.Activatable[i].Card, OcgEffectLabel(p.Activatable[i].Description), p.Chain(i));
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
                    prompt = (p.Kind == OcgPromptKind.EffectYesNo ? OcgCardName(p.Card.Code) + " · " : "") + CoreLabel("question");
                    choices.Add((CoreLabel("yes"), p.Yes()));
                    choices.Add((CoreLabel("no"), p.No()));
                    break;
                case OcgPromptKind.Option:
                    prompt = CoreLabel("choose_option");
                    for (int i = 0; i < p.Values.Count; i++) choices.Add((string.Format(CoreLabel("option_n"), i + 1), p.Choose(i)));
                    break;
                case OcgPromptKind.StageAsk:
                    prompt = p.StageId;
                    for (int i = 0; i < p.Count; i++) choices.Add((string.Format(CoreLabel("option_n"), i + 1), p.Choose(i)));
                    break;
                case OcgPromptKind.AnnounceNumber:
                    prompt = CoreLabel("declare");
                    for (int i = 0; i < p.Values.Count; i++) choices.Add((p.Values[i].ToString(), p.Choose(i)));
                    break;
                case OcgPromptKind.AnnounceRace:
                case OcgPromptKind.AnnounceAttribute:
                    prompt = CoreLabel("declare");
                    for (int bit = 0, n = 0; bit < 32; bit++)
                        if ((p.Mask & (1u << bit)) != 0) choices.Add((string.Format(CoreLabel("option_n"), ++n), p.Announce(1u << bit)));
                    break;
                case OcgPromptKind.SelectPosition:
                    prompt = OcgCardName(p.Card.Code) + " · " + CoreLabel("position");
                    if ((p.Mask & OcgPosition.FaceUpAttack) != 0) choices.Add((Caption("faceup attack"), p.Position(OcgPosition.FaceUpAttack)));
                    if ((p.Mask & OcgPosition.FaceUpDefense) != 0) choices.Add((Caption("faceup defense"), p.Position(OcgPosition.FaceUpDefense)));
                    if ((p.Mask & OcgPosition.FaceDownDefense) != 0) choices.Add((CoreLabel("facedown defense"), p.Position(OcgPosition.FaceDownDefense)));
                    if ((p.Mask & OcgPosition.FaceDownAttack) != 0) choices.Add((CoreLabel("facedown attack"), p.Position(OcgPosition.FaceDownAttack)));
                    break;
                case OcgPromptKind.RockPaperScissors:
                    prompt = CoreLabel("hand");
                    choices.Add((CoreLabel("rock"), p.Hand(1)));
                    choices.Add((CoreLabel("paper"), p.Hand(2)));
                    choices.Add((CoreLabel("scissors"), p.Hand(3)));
                    break;
            }
            if (host.Retries > 0) prompt = CoreLabel("retry") + (prompt == null ? "" : " · " + prompt);
            if (choices.Count > 0 && boardWindow == BoardWindow.None && !decisionFolded)
            {
                decisionWindow = BoardWindow.Roles;
                boardWindow = BoardWindow.Roles;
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
        int Number(int slot)
        {
            if (!pickSlots.TryGetValue(slot, out int index)) return 0;
            int n = ocgPicks.IndexOf(index);
            return n < 0 ? 0 : n + 1;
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
            if (p.Kind == OcgPromptKind.SelectUnselect) { SendOcgReply(p.Pick(index)); return; }
            if (!ocgPicks.Remove(index))
            {
                if (p.Kind == OcgPromptKind.SelectCard && ocgPicks.Count >= p.Max) return;
                ocgPicks.Add(index);
            }
            DrawBoard();
        }
        void Confirm() { if (CanConfirm()) SendOcgReply(p.Select(new List<int>(ocgPicks))); }
        bool fieldPick = false, listPick = false;
        gridSlots.Clear();
        foreach (var slot in pickSlots.Keys)
        {
            if (InField(cards[slot])) fieldPick = true;
            else { listPick = true; gridSlots.Add(slot); }
        }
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
            boardWindow = decisionFolded || decisionWindow == BoardWindow.None ? BoardWindow.None : decisionWindow;
            boardFocus = -1;
            DrawBoard(true);
        }
        void Show(BoardWindow window)
        {
            if (window is BoardWindow.Choices or BoardWindow.Responses or BoardWindow.Roles)
            {
                decisionWindow = window;
                decisionFolded = false;
            }
            boardWindow = window;
            DrawBoard(window != BoardWindow.None);
        }
        void MenuAt(int slot)
        {
            if (!commands.ContainsKey(slot)) { PreviewBoardSlot(slot); return; }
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

        void Decorate(GameObject tile, string frame, string icon, bool playable, bool eligible,
            int number, bool dim, string iconLabel = null, int side = 0, bool defending = false,
            int? stat = null, CardZone zone = CardZone.None, bool thumbnail = false)
        {
            var entry = boardTiles[tile];
            bool opponent = side == 1;
            entry.ShowStat(stat, defending, opponent);
            if (zone != CardZone.None && (frame == "Monster" || frame == "Spell")) entry.SetZoneOwner(frame, opponent);
            foreach (string child in tileDecorations) entry.Visible(child, child == frame || child == icon);
            if (entry.view != null)
                entry.view.transform.Find("ActivationContour").gameObject.SetActive(playable && !eligible && number == 0);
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

        var board = BoardCanvas;
        void CardTile(Transform row, int slot, string frame = null, OcgPlace? destination = null)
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
                if (placing) { if (destination != null) Place(destination.Value); return; }
                if (picking) { if (legal) Pick(slot); return; }
                MenuAt(slot);
            }
            Callback rightClick = DebugIdle() ? (Callback)(() => OpenDebugCard(slot)) : Reset;
            var tile = Tile(row, item.card, title, Click, rightClick, liveActor: OcgBoardActor(item),
                liveName: item.name, concealed: !known || item.set, boardSlot: slot);
            if (known && !item.set)
            {
                var view = boardTiles[tile].view;
                if (item.card.linkRating > 0) view.SetMarkers(item.card.linkMarkers, false);
                string counts = null;
                if (item.materials > 0) counts = "X×" + item.materials;
                if (item.counters > 0) counts += " ×" + item.counters;
                view.SetCounters(counts);
            }
            Decorate(tile, frame, known ? null : "Concealed", !picking && !placing && commands.ContainsKey(slot),
                legal, placing ? 0 : Number(slot), (placing || picking) && !legal,
                side: item.seat, defending: item.defending, zone: item.zone,
                stat: known && !item.set && item.zone == CardZone.Monster ? (item.defending ? item.defense : item.attack) : null);
        }
        void Pile(Transform row, int seat, CardZone zone)
        {
            int count = 0, preview = -1;
            bool legal = false, target = false;
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i].zone != zone || cards[i].seat != seat) continue;
                count++;
                legal |= commands.ContainsKey(i);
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
            Callback rightClick = DebugIdle() ? (Callback)(() => OpenDebugPile(seat, zone)) : Reset;
            var tile = Tile(row, preview < 0 ? null : cards[preview].card, label, OpenPile, rightClick,
                liveActor: preview < 0 ? null : OcgBoardActor(cards[preview]),
                liveName: preview < 0 ? null : cards[preview].name,
                concealed: preview >= 0 && (cards[preview].set || cards[preview].card == null), boardSlot: preview);
            string icon = zone == CardZone.Graveyard ? "Grave" : zone == CardZone.Banished ? "Exile" : "Stack";
            Decorate(tile, "Spell", preview >= 0 ? null : icon, legal && !picking && !placing, target, 0,
                placing || picking && !target, label, seat, zone: zone);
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
                Callback rightClick = DebugIdle() ? (Callback)(() => OpenDebugEmptyZone(shared ? -1 : seat, zone, column)) : Reset;
                var tile = Tile(row, null, label, EmptyClick, rightClick);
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
            for (int i = 0; i < cards.Length; i++)
                if (cards[i].zone == CardZone.Hand && cards[i].seat == seat) { held++; CardTile(hand, i); }
            var pb = host.Board.Players[host.SeatToCore(seat)];
            var plate = board.Plate(top);
            if (changed)
            {
                var oppActor = top && !host.Practice ? duelRoster?.ResolveDuelist(1) : null;
                string seatLabel = top
                    ? " · " + (oppActor != null ? oppActor.FullName : DuelText("bot"))
                    : (duelPlayer == null ? "" : " · " + duelPlayer.FullName);
                plate.nameRow.SetText(DuelText(top ? "p2" : "p1") + seatLabel);
                plate.lpRow.SetText("LP " + pb.LP);
                plate.countRow.SetText(BoardLabel("Hand") + " " + held);
                if (newSession)
                {
                    var icon = plate.iconRoot.GetComponentInChildren<scr_CharIconBox>(true);
                    bool show = !top && duelPlayer != null;
                    icon.gameObject.SetActive(show);
                    if (show) icon.BindCardIcon(duelPlayer);
                }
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

        int stage = OcgPhaseStage(host.Board.Phase);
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
                    var blank = Tile(board.sharedZones, null, "", null, Reset);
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
            ClearRows(board.phaseRow);
            string phaseText = BoardLabel("Turn") + " " + host.Board.Turn + "\n" + phaseCodes[stage];
            BindButton(board.phaseRow, board.openPhase, phaseText,
                !picking && !placing && anyPhase ? () => Show(BoardWindow.Phases) : (Callback)null, BoardLabel(phaseNames[stage]));
            ClearRows(board.timingColumn);
            board.timingColumn.gameObject.SetActive(false);
            if (board.debugRow != null && board.debugToggle != null)
            {
                board.debugRow.gameObject.SetActive(!host.Finished);
                if (!host.Finished)
                    BindButton(board.debugRow, board.debugToggle, DuelText("debug_toggle"), () =>
                    {
                        ocgDebugMode = !ocgDebugMode;
                        if (!ocgDebugMode)
                        {
                            ClearOcgDebugFocus();
                            if (boardWindow is BoardWindow.DebugMenu or BoardWindow.DebugBrowse)
                                boardWindow = BoardWindow.None;
                        }
                        DrawBoard();
                    }, DuelText("debug_toggle_hint"), toggled: ocgDebugMode);
            }
            ClearRows(board.headerRow);
            // Fixed header buttons keep their prefab state until bound; hide them, DrawHeader binds what it needs.
            foreach (var fixedButton in new[] { board.headerConfirm, board.headerOptions, board.headerBack,
                         board.undoPlacement, board.resolve, board.chain, board.response })
                if (fixedButton != null) fixedButton.gameObject.SetActive(false);
            DrawHeader();
        }

        string PickCount()
        {
            string need = p.Kind == OcgPromptKind.SelectTribute || p.Kind == OcgPromptKind.SelectSum ? "" :
                p.Min == p.Max ? p.Min.ToString() : p.Min + "–" + p.Max;
            return string.Format(Caption("choose"), ocgPicks.Count, need);
        }
        void PickControls(Transform container, bool inPicker)
        {
            if (p.Kind != OcgPromptKind.SelectUnselect)
            {
                AddRow(container, PickCount());
                if (CanConfirm()) BindButton(container, inPicker ? board.picker.pickConfirmButton : board.headerConfirm, Caption("ok"), Confirm);
            }
            else if (p.Finishable)
                BindButton(container, inPicker ? board.picker.pickConfirmButton : board.headerConfirm, CoreLabel("finish"), () => SendOcgReply(p.Finish()));
            if (inPicker && fieldPick) BindButton(container, board.picker.pickFieldButton, Caption("field"), () => CancelBoardInput());
            if (!inPicker && listPick) BindButton(container, board.headerOptions, Caption("options"), () => Show(BoardWindow.Choices));
            if (p.Cancelable) BindButton(container, inPicker ? board.picker.pickBackButton : board.headerBack, Caption("back"), () => SendOcgReply(p.Cancel()));
        }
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
            if (!human) { AddRow(hdr, CoreLabel("core_waiting")); return; }
            if (placing)
            {
                AddRow(hdr, ColorDuelSeats(prompt));
                if (ocgPlaced.Count > 0) BindButton(hdr, board.undoPlacement, Caption("undo"), () => { ocgPlaced.Clear(); DrawBoard(); });
                return;
            }
            if (picking)
            {
                AddRow(hdr, ColorDuelSeats(prompt ?? Caption("on field")));
                PickControls(hdr, false);
                return;
            }
            var pb0 = host.Board.Players[host.SeatToCore(0)];
            var pb1 = host.Board.Players[host.SeatToCore(1)];
            AddRow(hdr, ColorDuelSeats(prompt ?? BoardLabel("Turn") + " " + host.Board.Turn + " · P" + (host.CoreToSeat(host.Board.TurnPlayer) + 1) +
                " · " + phaseCodes[stage] + " · LP " + pb0.LP + " / " + pb1.LP));
            if (host.Board.Chain.Count != 0)
                BindButton(hdr, board.chain, Caption("chain") + " ×" + host.Board.Chain.Count, () => Show(BoardWindow.Chain));
            if (choices.Count > 0 && boardWindow != BoardWindow.Roles)
                BindButton(hdr, board.resolve, Caption("pending"), () => Show(BoardWindow.Roles));
        }

        // ---- windows ----
        var dismiss = board.dismissOverlay.gameObject;
        var pointer = dismiss.GetComponent<CardPointer>();
        if (boardWindow == BoardWindow.Command && !commands.ContainsKey(boardFocus)) { boardWindow = BoardWindow.None; boardFocus = -1; }
        bool commandWindow = boardWindow is BoardWindow.Command or BoardWindow.Roles or BoardWindow.Phases or BoardWindow.Exit or BoardWindow.DebugMenu;
        var cmdMenu = board.commandMenu;
        var pickerPopup = board.picker;
        ClearRows(cmdMenu.commandsContent);
        ClearRows(pickerPopup.decisionTitleRow);
        ClearRows(pickerPopup.pickTitleRow);
        ClearRows(pickerPopup.pickButtonsRow);
        // Buttons this flow has not bound yet keep their prefab state; hide them until bound below.
        pickerPopup.pickConfirmButton.gameObject.SetActive(false);
        pickerPopup.pickFieldButton.gameObject.SetActive(false);
        pickerPopup.pickBackButton.gameObject.SetActive(false);
        pickerPopup.pickCloseButton.gameObject.SetActive(false);
        cmdMenu.confirmLeaveButton.gameObject.SetActive(false);    // bound only by the Exit window
        if (commandWindow || boardWindow == BoardWindow.None) EndSections();
        if (!pickerPopup.pickerRoot.gameObject.activeSelf) pickerPopup.choicesContent.anchoredPosition = Vector2.zero;
        bool folder = boardWindow is BoardWindow.Pile or BoardWindow.Chain or BoardWindow.DebugBrowse;
        bool body = boardWindow is BoardWindow.Responses or BoardWindow.Choices;
        bool hasDecision = decisionWindow == BoardWindow.Responses || decisionWindow == BoardWindow.Choices;
        pickerPopup.SetPickerLayout(hasDecision, body, folder);
        if (hasDecision)
        {
            string title = decisionWindow == BoardWindow.Responses ? Caption("response") : prompt ?? Caption("pick");
            AddRow(pickerPopup.decisionTitleRow, ColorDuelSeats(title));
            BindButton(pickerPopup.decisionTitleRow, pickerPopup.foldButton, body ? "△" : "▽", () =>
            {
                decisionFolded = body;
                boardWindow = body ? BoardWindow.None : decisionWindow;
                DrawBoard();
            }, Caption(body ? "fold" : "unfold"));
        }
        pointer.click = pointer.right = body ? (Callback)(() => CancelBoardInput()) : Reset;
        dismiss.SetActive(boardWindow != BoardWindow.None);
        cmdMenu.commandPanel.gameObject.SetActive(commandWindow);
        ClearRows(cmdMenu.closeInfoRow);
        if (commandWindow)
        {
            ResetDuelScroll(cmdMenu.commandsContent);
            if (boardWindow != BoardWindow.Roles) BindButton(cmdMenu.closeInfoRow, cmdMenu.closeInfoButton, "X", Reset, Caption("back"));
        }
        if (!dismiss.activeSelf) return;

        if (boardWindow == BoardWindow.Roles)
        {
            AddRow(cmdMenu.commandsContent, ColorDuelSeats(prompt ?? CoreLabel("choose_option")));
            foreach (var (label, reply) in choices) AddRow(cmdMenu.commandsContent, label, () => SendOcgReply(reply));
            cmdMenu.FitMatchCommands(pickerPopup.decisionTitleRow, board.cardInfo.cardInfoRoot, null);
            return;
        }
        if (boardWindow == BoardWindow.Phases)
        {
            AddRow(cmdMenu.commandsContent, BoardLabel(phaseNames[stage]));
            for (int i = 0; i < phases.Length; i++)
            {
                if (!hasPhase[i]) continue;
                var reply = phases[i].reply;
                AddRow(cmdMenu.commandsContent, phases[i].label, () => SendOcgReply(reply));
            }
            cmdMenu.FitMatchCommands(pickerPopup.decisionTitleRow, board.cardInfo.cardInfoRoot, null);
            return;
        }
        if (boardWindow == BoardWindow.Exit)
        {
            AddRow(cmdMenu.commandsContent, DuelText("leave"));
            BindButton(cmdMenu.commandsContent, cmdMenu.confirmLeaveButton, DuelText("confirm"), EndDuel, DuelText("leave_hint"));
            cmdMenu.FitMatchCommands(pickerPopup.decisionTitleRow, board.cardInfo.cardInfoRoot, null);
            return;
        }
        if (boardWindow == BoardWindow.Command)
        {
            if (cards[boardFocus].card != null) PreviewBoardSlot(boardFocus);
            else AddRow(cmdMenu.commandsContent, BoardLabel("Hidden"));
            foreach (var (label, reply, tip) in commands[boardFocus])
                AddRow(cmdMenu.commandsContent, label, () => SendOcgReply(reply), tip);
            cmdMenu.FitMatchCommands(pickerPopup.decisionTitleRow, board.cardInfo.cardInfoRoot, menuPoint);
            return;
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
            Callback rightClick = DebugIdle() ? (Callback)(() => OpenDebugCard(slot)) : Reset;
            var tile = Tile(section, debugCard, title, Click, rightClick,
                liveActor: debugCard != null ? (item.card != null ? OcgBoardActor(item) : CardActor(debugCard)) : null,
                liveName: debugCard != null ? title : null,
                concealed: !debugBrowse && (item.card == null || item.set), boardSlot: slot);
            Decorate(tile, null, debugCard == null ? "Concealed" : null,
                boardWindow != BoardWindow.Choices && !debugBrowse && commands.ContainsKey(slot), false,
                choice ? Number(slot) : 0, !enabled, debugCard == null ? title : null, item.seat, thumbnail: true);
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
                var section = BeginSection(DuelText(key.Item1 == 0 ? "p1" : "p2") + " · " + BoardLabel(key.Item2.ToString()));
                foreach (int slot in bySection[key]) GridCard(section, slot);
            }
        }
        if (boardWindow == BoardWindow.Choices)
        {
            Groups(gridSlots);
            EndSections();
            PickControls(pickerPopup.pickButtonsRow, true);
            return;
        }
        if (boardWindow == BoardWindow.Chain)
        {
            AddRow(pickerPopup.pickTitleRow, Caption("chain"));
            for (int i = host.Board.Chain.Count - 1; i >= 0; i--)
            {
                var link = host.Board.Chain[i];
                int slot = OcgSlot(host, new OcgCardRef { Code = link.Code, Controller = link.Controller, Location = link.Location, Sequence = link.Sequence });
                var section = BeginSection((i + 1) + " · " + OcgCardName(link.Code));
                if (slot >= 0) GridCard(section, slot);
            }
        }
        else if (boardWindow == BoardWindow.Responses)
        {
            Groups(commands.Keys);
            bool forced = false;
            foreach (var a in p.Activatable) forced |= a.Forced;
            if (!forced)
                BindButton(pickerPopup.pickButtonsRow, pickerPopup.pickBackButton, BoardLabel("Pass"), () => SendOcgReply(p.Pass()), BoardLabel("Pass"));
        }
        else if (boardWindow == BoardWindow.DebugBrowse)
        {
            var slots = new List<int>();
            if (ocgDebugBrowseForZone)
            {
                AddRow(pickerPopup.pickTitleRow, DuelText("debug_pick_for_zone"));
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
                AddRow(pickerPopup.pickTitleRow, DuelText("debug_title") + " · " +
                    DuelText(ocgDebugSeat == 0 ? "p1" : "p2") + " · " + BoardLabel(ocgDebugPileZone.ToString()));
                for (int i = 0; i < cards.Length && i < ocgSlotMeta.Count; i++)
                    if (ocgSlotMeta[i].info != null && cards[i].seat == ocgDebugSeat && cards[i].zone == ocgDebugPileZone)
                        slots.Add(i);
            }
            Groups(slots);
        }
        else if (boardWindow == BoardWindow.Pile)
        {
            int hidden = 0;
            var visible = new List<int>();
            AddRow(pickerPopup.pickTitleRow, DuelText(pileSeat == 0 ? "p1" : "p2") + " · " + BoardLabel(pileZone.ToString()));
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i].seat != pileSeat || cards[i].zone != pileZone) continue;
                if (cards[i].card == null) hidden++;
                else visible.Add(i);
            }
            Groups(visible);
            if (hidden > 0) AddRow(pickerPopup.pickTitleRow, BoardLabel("Hidden") + " ×" + hidden);
        }
        EndSections();
        if (folder) BindButton(pickerPopup.pickTitleRow, pickerPopup.pickCloseButton, "X", Reset, Caption("close"));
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
            cmdMenu.FitMatchCommands(pickerPopup.decisionTitleRow, board.cardInfo.cardInfoRoot, menuPoint);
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

        if (ocgDebugKind == OcgDebugMenuKind.PlacePosition)
        {
            AddRow(content, DuelText("debug_title") + " · " + cardName);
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
            cmdMenu.FitMatchCommands(pickerPopup.decisionTitleRow, board.cardInfo.cardInfoRoot, menuPoint);
            return;
        }

        if (ocgDebugKind == OcgDebugMenuKind.ChangePosition)
        {
            AddRow(content, DuelText("debug_title") + " · " + cardName);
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
            cmdMenu.FitMatchCommands(pickerPopup.decisionTitleRow, board.cardInfo.cardInfoRoot, menuPoint);
            return;
        }

        // Default: OcgDebugMenuKind.Card
        bool onField = meta.location == OcgLocation.MZone || meta.location == OcgLocation.SZone;
        int ownerSeat = host.CoreToSeat(meta.info.Owner);
        int otherSeat = 1 - meta.seat;
        AddRow(content, DuelText("debug_title") + " · " + cardName);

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

        cmdMenu.FitMatchCommands(pickerPopup.decisionTitleRow, board.cardInfo.cardInfoRoot, menuPoint);
    }
}
