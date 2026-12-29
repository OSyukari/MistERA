using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Shared EditMode harness for auditing ERA duel events end-to-end:
/// 1) Boots the real MasterList (COMs, BodyPartBases, Skills, Traits, Statuses, Races, Personalities, Events, Characters)
///    and OcgLibrary once per test run.
/// 2) Creates real Character_Trainable actors (Female / Male / Futanari) with authentic bodies and organs.
/// 3) Executes EraDuelEvents.TryStartTrigger -> EventManager -> EventInstance -> real EventUtility.ExecuteOptionAP / COMs,
///    catching every "Event AP failed" warning, unmet requirement, unresolved target, or stall.
/// 4) Runs Lua OcgDuel scenarios to verify Stage.Notify("duel:card:trigger", ...) emission and AP polarity.
/// </summary>
public static class EraDuelEventAuditHarness
{
    const BindingFlags NonPublicInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags NonPublicStatic = BindingFlags.Static | BindingFlags.NonPublic;

    static bool booted;
    static GameObject host;
    static Room_Instance room;
    static int luaSerial;
    static readonly List<string> scriptErrors = new List<string>();
    static readonly List<Character_Trainable> createdActors = new List<Character_Trainable>();

    public struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int Counters;
        public int TargetCount;
        public int FirstTarget;
    }

    public sealed class EventRunResult
    {
        public bool Started;
        public bool Completed;
        public List<string> Lines = new List<string>();
        public List<string> DebugReasons = new List<string>();
        public List<string> ApFailures = new List<string>();
        public List<string> Errors = new List<string>();
        public int QuestionsAnswered;
        public int RealComEventsObserved;

        public void AssertSucceeded(string context, bool allowKnownUnimplementedStub = false)
        {
            Assert.IsTrue(Started, $"{context}: EraDuelEvents.TryStartTrigger returned false. Debug=[{string.Join(" | ", DebugReasons)}]");
            Assert.IsTrue(Completed, $"{context}: Event did not complete (stalled or aborted). Debug=[{string.Join(" | ", DebugReasons)}] Errors=[{string.Join(" | ", Errors)}]");
            Assert.IsEmpty(Errors, $"{context}: Unexpected errors: {string.Join(" | ", Errors)}");
            var unexpectedApFailures = allowKnownUnimplementedStub
                ? ApFailures.Where(f => !f.Contains("COM=com_eraduel_")).ToList()
                : ApFailures;
            Assert.IsEmpty(unexpectedApFailures, $"{context}: AP execution failures:\n{string.Join("\n", unexpectedApFailures)}");
        }
    }

    public static void EnsureBooted()
    {
        if (booted && scr_System_Serializer.current != null && scr_System_CampaignManager.current != null)
            return;

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string dataDir = Path.Combine(projectRoot, "Data");

        // Initialize OcgLibrary with core + OCG + ERA + Original card catalogs
        OcgLibrary.InitializeDefault(dataDir);
        foreach (string dir in new[]
        {
            Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG"),
            Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw"),
            Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_original")
        })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (string file in Directory.GetFiles(dir, "*.json"))
                OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(file));
        }
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;

        if (host != null) UnityEngine.Object.DestroyImmediate(host);
        host = new GameObject("EraDuelEventAuditHarness_Host");
        host.SetActive(false);

        var control = scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
        control._SafeMode = false;

        var locProp = typeof(LocalizeDictionary).GetProperty(nameof(LocalizeDictionary.Instance));
        locProp.SetValue(null, host.AddComponent<LocalizeDictionary>());

        void BindSingleton<T>() where T : Component
        {
            var comp = host.AddComponent<T>();
            typeof(T).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.SetValue(null, comp);
        }
        BindSingleton<Masterlist_Event>();
        BindSingleton<Masterlist_Items>();
        BindSingleton<CharaOrigins>();
        BindSingleton<Expeditions>();

        var time = scr_System_Time.current = host.AddComponent<scr_System_Time>();
        typeof(scr_System_Time).GetField("startDate", NonPublicInstance)?.SetValue(time, new DateTime(2025, 6, 1, 12, 0, 0));
        typeof(scr_System_Time).GetField("currentDate", NonPublicInstance)?.SetValue(time, new DateTime(2025, 6, 1, 12, 0, 0));
        var update = scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
        update.Updating = true;

        var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
        typeof(scr_System_CampaignManager).GetField("deletedRefIDs", NonPublicInstance)?.SetValue(campaign, new List<int>());
        typeof(scr_System_CampaignManager).GetField("Index_referenceID", NonPublicInstance)?.SetValue(campaign, new Dictionary<int, Character_Trainable>());
        typeof(scr_System_CampaignManager).GetField("Index_ItemReferenceID", NonPublicInstance)?.SetValue(campaign, new Dictionary<int, Item_Instance>());
        typeof(scr_System_CampaignManager).GetField("registeredPackagesByRoom", NonPublicInstance)?.SetValue(campaign, new Dictionary<int, List<ActionPackage>>());
        typeof(scr_System_CampaignManager).GetField("refIDCounter", NonPublicInstance)?.SetValue(campaign, 1);
        var map = new Map_Instance();
        typeof(scr_System_CampaignManager).GetField("map", NonPublicInstance).SetValue(campaign, map);
        room = new Room_Instance();
        typeof(Room_Instance).GetField("refID", NonPublicInstance).SetValue(room, 1);
        map.AddRoom(room);
        var tempRoom = new Room_Instance();
        typeof(Room_Instance).GetField("refID", NonPublicInstance).SetValue(tempRoom, 2);
        map.AddRoom(tempRoom);
        typeof(scr_System_CampaignManager).GetField("tempRoomID", NonPublicInstance)?.SetValue(campaign, 2);
        campaign.ChangeCurrentRoom(room);

        var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
        typeof(scr_System_Serializer).GetField("sensitivityClass_statusID_LookUp", NonPublicInstance)
            .SetValue(serializer, new Dictionary<string, string>());

        // Scan mods & load all definitions synchronously (non-safeMode so NSFW ERA events & COMs load)
        string modsPath = Path.Combine(projectRoot, "Mods");
        string assetPacksPath = Path.Combine(modsPath, "Assetpacks");
        bool prevIgnoreLogs = UnityEngine.TestTools.LogAssert.ignoreFailingMessages;
        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        try
        {
            var mods = ModLoader.Scan(modsPath, Path.GetFileName(assetPacksPath), null);
            foreach (var m in mods) m.enabled = true;
            serializer.Mods = mods;
            ModLoader.LoadPatches(mods, _ => false);

            var loadDefs = (IEnumerator)typeof(scr_System_Serializer)
                .GetMethod("LoadDefs", NonPublicInstance)
                .Invoke(serializer, new object[] { false });
            while (loadDefs.MoveNext()) { }

            typeof(scr_System_Serializer).GetMethod("LoadCharactersFoldersJSON", NonPublicInstance)?.Invoke(serializer, null);
            typeof(scr_System_Serializer).GetMethod("LoadCharactersPresetsJSON", NonPublicInstance)?.Invoke(serializer, null);
            ModLoader.ReportAndClear();
        }
        finally
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = prevIgnoreLogs;
        }

        serializer.MasterList.Initialize();
        LocalizeDictionary.Instance.Index = serializer.MasterList.Dictionary;

        // Register a persistent Player character at RefID 0 so RelationshipManager.MakeRelationshipWith works.
        var player = campaign.InstantiateCharacter_FromBaseID("era_duel_human_Male", room, forceRefID: 0);
        if (player != null)
        {
            player.SetName("AuditPlayer", "", "", "");
            player.Stats.DebugForceConscious = true;
        }

        booted = true;
    }

    static void OnScriptError(IntPtr duel, string text)
    {
        lock (scriptErrors) scriptErrors.Add(text);
    }

    /// <summary>
    /// Creates a real Character_Trainable from era_duel_human_Female / era_duel_human_Male with full body & organs.
    /// </summary>
    public static Character_Trainable CreateActor(string name, bool isMale = false, bool temporary = false, bool futanari = false)
    {
        EnsureBooted();
        var campaign = scr_System_CampaignManager.current;
        string baseId = isMale ? "era_duel_human_Male" : "era_duel_human_Female";
        var actor = campaign.InstantiateCharacter_FromBaseID(baseId, room, temporaryActor: temporary);
        Assert.IsNotNull(actor, $"Failed to instantiate {baseId} in audit harness");
        actor.SetName(name, "", "", "");
        actor.Stats.DebugForceConscious = true;
        createdActors.Add(actor);
        if (futanari)
        {
            var copy = (Character_Trainable)typeof(scr_System_CampaignManager)
                .GetMethod("CreateDuelCopy", NonPublicInstance | BindingFlags.Public)
                .Invoke(campaign, new object[] { actor, true });
            Assert.IsNotNull(copy, "Failed to create duel copy for Futanari test actor");
            typeof(Character_Trainable).GetField("DuelIdentity", NonPublicInstance | BindingFlags.Public)?.SetValue(copy, actor);
            copy.Body.ApplyDuelGender("Futanari");
            copy.Stats.DebugForceConscious = true;
            createdActors.Add(copy);
            return copy;
        }
        return actor;
    }

    /// <summary>
    /// Creates a duel copy of the persistent Player (RefID != 0, SocialIdentity.RefID == 0), matching live EraDuelRoster.
    /// </summary>
    public static Character_Trainable CreatePlayerDuelCopy(string name = "AuditPlayer")
    {
        EnsureBooted();
        var campaign = scr_System_CampaignManager.current;
        var player = campaign.Player;
        Assert.IsNotNull(player, "Persistent Player (RefID 0) must exist in audit harness");
        player.SetName(name, "", "", "");
        var copy = (Character_Trainable)typeof(scr_System_CampaignManager)
            .GetMethod("CreateDuelCopy", NonPublicInstance | BindingFlags.Public)
            .Invoke(campaign, new object[] { player, true });
        Assert.IsNotNull(copy, "Failed to create duel copy for Player");
        typeof(Character_Trainable).GetField("DuelIdentity", NonPublicInstance | BindingFlags.Public)?.SetValue(copy, player);
        copy.Stats.DebugForceConscious = true;
        createdActors.Add(copy);
        return copy;
    }

    /// <summary>
    /// Releases all actors created during a test so tests stay isolated.
    /// </summary>
    public static void CleanupActors()
    {
        var campaign = scr_System_CampaignManager.current;
        for (int i = createdActors.Count - 1; i >= 0; i--)
        {
            var a = createdActors[i];
            if (a != null)
            {
                try { typeof(scr_System_CampaignManager).GetMethod("RemoveDuelActor", NonPublicInstance)?.Invoke(campaign, new object[] { a }); } catch { }
                if (a != null) UnityEngine.Object.DestroyImmediate(a);
            }
        }
        createdActors.Clear();
    }

    /// <summary>
    /// Executes EraDuelEvents.TryStartTrigger for (cardId, trigger), drives any EventEntry_Question prompts,
    /// and captures every AP failure warning or exception.
    /// </summary>
    public static EventRunResult RunDuelEvent(
        int cardId,
        string trigger,
        Character_Trainable selfActor,
        Dictionary<string, List<Character_Trainable>> scopes,
        Dictionary<string, List<string>> extraAppend = null,
        EraDuelRoster roster = null,
        Func<Event.EventEntry.EventEntry_Question, EventInstance, int> chooseQuestionOption = null,
        bool allowSafeMode = false)
    {
        EnsureBooted();
        var result = new EventRunResult();
        var append = extraAppend != null
            ? new Dictionary<string, List<string>>(extraAppend)
            : new Dictionary<string, List<string>>();
        if (!append.ContainsKey("duelCardId")) append["duelCardId"] = new List<string> { cardId.ToString() };
        if (!append.ContainsKey("duelTrigger")) append["duelTrigger"] = new List<string> { trigger };
        if (!append.ContainsKey("duelCounters")) append["duelCounters"] = new List<string> { "1" };
        if (!append.ContainsKey("duelCardName")) append["duelCardName"] = new List<string> { DuelNames.Card(cardId, cardId.ToString()) };

        void OnLog(string condition, string stackTrace, LogType type)
        {
            if (condition != null && (condition.Contains("Event AP failed:")
                || (condition.Contains("failed to execute") && !condition.Contains("当前无法执行此行为"))))
                result.ApFailures.Add(condition);
            else if (type == LogType.Exception)
                result.Errors.Add(condition + "\n" + stackTrace);
        }

        Application.logMessageReceived += OnLog;
        try
        {
            var handler = scr_UpdateHandler.current.EventHandler;
            handler.activeEvents.Clear();
            typeof(EventManager).GetField("runningEV", NonPublicInstance)?.SetValue(handler, null);
            result.Started = EraDuelEvents.TryStartTrigger(
                selfActor,
                scopes,
                append,
                onCompleted: () => result.Completed = true,
                onLine: line => result.Lines.Add(line),
                onDebug: reason => result.DebugReasons.Add(reason),
                allowSafeMode: allowSafeMode,
                roster: roster);

            if (result.Started)
            {
                var entryField = typeof(EventInstance).GetField("currentEntry", NonPublicInstance);
                int guard = 0;
                while (!result.Completed && guard++ < 64)
                {
                    var active = handler.activeEvents;
                    if (active == null || active.Count == 0) break;
                    var ev = active[0];
                    if (ev.Status == EventStatus.waiting)
                    {
                        var rawEntry = entryField.GetValue(ev) as Event.EventEntry;
                        var entry = rawEntry as Event.EventEntry.EventEntry_Question;
                        if (entry == null || entry.options == null || entry.options.Count == 0)
                        {
                            result.Errors.Add($"Stalled in waiting state at entry '{rawEntry?.label}' with no question options");
                            break;
                        }
                        int idx = chooseQuestionOption != null ? chooseQuestionOption(entry, ev) : PickFirstValidOption(entry, ev);
                        if (idx < 0 || idx >= entry.options.Count)
                        {
                            result.Errors.Add($"No valid option selectable at question '{rawEntry?.label}'");
                            break;
                        }
                        result.QuestionsAnswered++;
                        EventUtility.Execute(ev, entry.options[idx], sendNotify: true);
                    }
                    else
                    {
                        handler.Run();
                    }
                }
            }
        }
        finally
        {
            Application.logMessageReceived -= OnLog;
        }
        return result;
    }

    static int PickFirstValidOption(Event.EventEntry.EventEntry_Question q, EventInstance ev)
    {
        // Prefer first valid non-cancel option so AP branches are actually exercised
        int fallbackCancel = -1;
        for (int i = 0; i < q.options.Count; i++)
        {
            var opt = q.options[i];
            if (!EventUtility.CanSelectOption(ev, opt)) continue;
            if (!opt.isDefaultCancel) return i;
            if (fallbackCancel < 0) fallbackCancel = i;
        }
        return fallbackCancel;
    }

    /// <summary>
    /// Runs an isolated OcgDuel Lua scenario, asserts zero scriptErrors, and validates StageNotify AP polarity.
    /// </summary>
    public static (OcgBoard board, List<TriggerHit> hits) RunLuaScenario(
        string setupLua,
        Func<OcgPrompt, int, OcgReply?> decide,
        Func<string, int, uint, int> eraSource = null,
        int maxSteps = 120,
        bool checkPolarity = true)
    {
        EnsureBooted();
        scriptErrors.Clear();
        string name = "eraaudit_" + System.Threading.Interlocked.Increment(ref luaSerial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        try
        {
            using (var duel = OcgDuel.Create(12000 + (uint)luaSerial))
            {
                duel.EraSource = eraSource;
                Assert.IsTrue(duel.LoadScript("./script/era.lua"), "load era.lua");
                Assert.IsTrue(duel.LoadScript(name), "load scenario " + name);
                duel.Start();
                var vals = new List<int>();
                var prompt = new OcgPrompt();
                int promptIndex = 0;
                for (int step = 0; step < maxSteps; step++)
                {
                    duel.Process();
                    var b = duel.Buffer;
                    bool stopped = false;
                    for (int o = 0; o < duel.Length;)
                    {
                        int len = OcgMsg.Length(b, o);
                        if (len <= 0) break;
                        if (b[o] == OcgMsg.StageNotify)
                        {
                            string text = OcgStage.ReadNotify(b, o, out int player, vals);
                            hits.Add(new TriggerHit
                            {
                                Id = text,
                                Seat = player,
                                Doer = vals.Count > 0 ? vals[0] : 0,
                                Counters = vals.Count > 1 ? vals[1] : 0,
                                TargetCount = vals.Count > 2 ? vals[2] : 0,
                                FirstTarget = vals.Count > 4 ? vals[4] : 0
                            });
                        }
                        else if (OcgPrompt.IsPrompt(b[o]))
                        {
                            prompt.Parse(b, o);
                            var reply = decide(prompt, promptIndex++);
                            if (!reply.HasValue) { stopped = true; break; }
                            duel.Respond(reply.Value);
                        }
                        o += len;
                    }
                    if (stopped || duel.Ended) break;
                }
                board.Read(duel, true);
            }
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(name);
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        if (checkPolarity)
        {
            foreach (var h in hits)
                if (h.Id != null && h.Id.StartsWith("duel:", StringComparison.Ordinal))
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        }
        return (board, hits);
    }

    public static bool HasHit(List<TriggerHit> hits, string id, out TriggerHit found)
    {
        foreach (var h in hits) if (h.Id == id) { found = h; return true; }
        found = default;
        return false;
    }

    public static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    public static int FindSpSummon(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.SpSummonable.Count; i++) if (p.SpSummonable[i].Code == code) return i;
        return -1;
    }

    public static OcgReply DefaultSelect(OcgPrompt p)
    {
        if (p.Kind == OcgPromptKind.SelectPosition)
        {
            byte pos = 1;
            for (byte bit = 1; bit <= 8; bit <<= 1) if ((p.Mask & bit) != 0) { pos = bit; break; }
            return p.Position(pos);
        }
        if (p.Kind == OcgPromptKind.SelectPlace)
        {
            var places = new List<OcgPlace>();
            p.AvailablePlaces(places);
            return p.Place(new[] { places[0] });
        }
        if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
        {
            var idx = new List<int>();
            for (int i = 0; i < Math.Max(1, p.Min); i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.SelectSum)
        {
            var sum = new List<int>();
            return p.TryFindSum(sum) ? p.Select(sum) : p.Pass();
        }
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable) return p.Finish();
            return p.Pick(0);
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain) return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        return p.Pass();
    }
}
