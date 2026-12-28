using Newtonsoft.Json;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
public class scr_System_CampaignManager_Serializable
{
    public Dictionary<int, Job> Jobs;
    public int deterministicThreshold;
    public bool deterministicRolls;
    public bool debugMode;
    public Dictionary<string, Manageable> Factions;
    public List<int> DeletedRefIDs;
    public int refIDCounter;
    public Map_Instance Map;
    public Party Party;
    public int CurrentRoomRef;
    public CombatManager Combat;
    public Dictionary<int, Character_Trainable> Characters;
    public PendingInheritance PendingInheritance;
    public Dictionary<int, Item_Instance> Items;
    public string campaignSettingID;
    public List<string> WorldPlanIDs;
    public Dictionary<int, ExpeditionInstance> ExpeditionInstances;
    public int debugRoomRef, statisRoomRef, tempRoomRef;
    /// <summary> -1 in saves from before the reserve room </summary>
    public int reserveRoomRef = -1;
    public Dictionary<string, string> LLMResponseStorage;
    public List<int> specialUpdateJobs;
    /// <summary>RefIDs of I_TemporaryJob jobs (Job_Activity) of this save - see the campaign manager's temporaryJobs.</summary>
    public List<int> temporaryJobs;
    public RecreationBoard RecreationBoard;
    public RecreationGroupRegistry RecreationGroups;
    // Input only. Legacy move journals cannot be replayed by ocgcore.
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public MistEra.Duels.EraDuelSave ActiveDuel;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public MistEra.Duels.Ocg.OcgDuelSave ActiveOcgDuel;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public MistEra.Duels.EraDuelRoster ActiveOcgRoster;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<string, MistEra.Duels.CardShop.Stock> CardShopStock;
    public MistEra.Duels.ShopTournament LocalTournament;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public EraDuelTouch DuelTouch;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string LastPlayerDeckKey;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string LastOpponentDeckKey;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string LastMatchOpponentDeckKey;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string PracticeBotBaseID;
    public int PracticeFirstChoice;
    public bool PracticeRandomDeck;
    public PermissionGrantDatabase PermissionGrants;
    public QuestStateDatabase QuestStates;
    // LogsManager? dont need serializing, logs are throwaway lines anyway
}


[Serializable]

public class scr_System_CampaignManager : MonoBehaviour
{
    // Keep ownership visible until characters and rooms are restored and cleanup is safe.
    [NonSerialized] private MistEra.Duels.EraDuelRoster retiringLegacyRoster;
    internal string LastPlayerDeckKey { get; set; }
    // Keep the original opponent key for Practice so existing saves retain their selection.
    internal string LastOpponentDeckKey { get; set; }
    internal string LastMatchOpponentDeckKey { get; set; }
    internal string PracticeBotBaseID { get; set; }
    internal int PracticeFirstChoice { get; set; }
    internal bool PracticeRandomDeck { get; set; }

    private void RememberDuelDecks(string player, string opponent, bool practice)
    {
        LastPlayerDeckKey = player;
        // A random tournament deck has no module and must leave the manual choice alone.
        if (string.IsNullOrEmpty(opponent)) return;
        if (practice) LastOpponentDeckKey = opponent;
        else LastMatchOpponentDeckKey = opponent;
    }

    // Core (ocgcore) duel. The campaign owns it: saved as replay (OcgDuelSave), rebuilt once on load.
    internal MistEra.Duels.Ocg.OcgDuelHost ActiveOcgDuelHost { get; private set; }
    [NonSerialized] private MistEra.Duels.Ocg.OcgDuelSave pendingOcgDuel;

    // Keep campaign participants with the save, separate from the engine's replay.
    internal MistEra.Duels.EraDuelRoster ActiveOcgRoster { get; private set; }
    internal Dictionary<string, MistEra.Duels.CardShop.Stock> CardShopStock;
    internal MistEra.Duels.ShopTournament LocalTournament;
    internal EraDuelTouch DuelTouch;
    internal bool IsDuelActor(int id) => ActiveOcgRoster?.Owns(id) == true || retiringLegacyRoster?.Owns(id) == true;

    internal void SetOcgDuelHost(MistEra.Duels.Ocg.OcgDuelHost host, MistEra.Duels.EraDuelRoster roster = null)
    {
        if (DuelTouch != null && (host != ActiveOcgDuelHost || roster != ActiveOcgRoster))
            EraDuelTouch.Cancel();
        if (ActiveOcgDuelHost != null && ActiveOcgDuelHost != host) ActiveOcgDuelHost.Dispose();
        ActiveOcgDuelHost = host;
        ActiveOcgRoster = host == null ? null : roster;
        if (host == null || host.Transient) return;
        RememberDuelDecks(host.FirstModule, host.SecondModule, host.Practice);
    }

    private void SaveDuelState(scr_System_CampaignManager_Serializable obj)
    {
        obj.ActiveDuel = null;
        obj.ActiveOcgDuel = ActiveOcgDuelHost != null && !ActiveOcgDuelHost.Transient ? ActiveOcgDuelHost.CreateSave() : null;
        obj.ActiveOcgRoster = obj.ActiveOcgDuel == null ? null : ActiveOcgRoster;
        obj.CardShopStock = CardShopStock;
        obj.LocalTournament = LocalTournament;
        obj.DuelTouch = DuelTouch;
        obj.LastPlayerDeckKey = LastPlayerDeckKey;
        obj.LastOpponentDeckKey = LastOpponentDeckKey;
        obj.LastMatchOpponentDeckKey = LastMatchOpponentDeckKey;
        obj.PracticeBotBaseID = PracticeBotBaseID;
        obj.PracticeFirstChoice = PracticeFirstChoice;
        obj.PracticeRandomDeck = PracticeRandomDeck;
    }

    private void LoadDuelState(scr_System_CampaignManager_Serializable obj)
    {
        ActiveOcgDuelHost?.Dispose();
        ActiveOcgDuelHost = null;
        pendingOcgDuel = obj?.ActiveOcgDuel;
        ActiveOcgRoster = pendingOcgDuel == null ? null : obj.ActiveOcgRoster;
        CardShopStock = obj?.CardShopStock;
        LocalTournament = obj?.LocalTournament;
        DuelTouch = obj?.DuelTouch;
        retiringLegacyRoster = obj?.ActiveDuel?.roster;
        if (obj?.ActiveDuel != null)
            Debug.LogWarning("Discarded paused legacy duel during campaign load. OCG cannot resume legacy matches.");
        LastPlayerDeckKey = obj?.LastPlayerDeckKey;
        LastOpponentDeckKey = obj?.LastOpponentDeckKey;
        LastMatchOpponentDeckKey = obj?.LastMatchOpponentDeckKey;
        PracticeBotBaseID = obj?.PracticeBotBaseID;
        PracticeFirstChoice = obj?.PracticeFirstChoice ?? 0;
        PracticeRandomDeck = obj?.PracticeRandomDeck ?? false;
    }

    internal void RemoveDuelActor(Character_Trainable actor)
    {
        actor.Inventory.Destroy();
        Unregister(actor);
    }

    private void ReleaseLegacyDuel(Action<Character_Trainable> removeActor)
    {
        var roster = retiringLegacyRoster;
        retiringLegacyRoster = null;
        if (roster == null || roster == ActiveOcgRoster) return;
        // Preserve shared actors if both journals are present in a transitional save.
        bool InOcgMatch(Character_Trainable actor)
        {
            if (ActiveOcgRoster == null) return false;
            if (ActiveOcgRoster.Owns(actor.RefID) || ActiveOcgRoster.ResolveDuelist(0) == actor ||
                ActiveOcgRoster.ResolveDuelist(1) == actor) return true;
            foreach (var cardActor in ActiveOcgRoster.CardActors())
                if (cardActor == actor) return true;
            return false;
        }
        if (roster.ResolveDuelist(1) is Character_Trainable opponent && !InOcgMatch(opponent))
            ParkInReserve(opponent);
        foreach (var actor in roster.CardActors())
            if (!InOcgMatch(actor)) ParkInReserve(actor);
        roster.Release(actor =>
        {
            if (!InOcgMatch(actor)) removeActor(actor);
        });
    }

    // True when every card in a saved core duel is still present in the loaded catalog and supported by ocgcore.
    public static bool OcgDuelSaveCardsAvailable(MistEra.Duels.Ocg.OcgDuelSave save, MistEra.Duels.DeckCatalog catalog)
    {
        if (save == null || catalog == null || catalog.AllCards == null || catalog.AllCards.Count == 0) return false;
        catalog.RestoreVariants(save.variants);
        var known = new HashSet<int>();
        for (int i = 0; i < catalog.AllCards.Count; i++)
            if (catalog.AllCards[i] != null && catalog.AllCards[i].id > 0) known.Add(catalog.AllCards[i].id);
        foreach (var pile in new[] { save.mains, save.extras })
        {
            if (pile == null) continue;
            for (int seat = 0; seat < pile.Length; seat++)
            {
                var deck = pile[seat];
                if (deck == null) continue;
                for (int c = 0; c < deck.Length; c++)
                {
                    uint code = deck[c];
                    int printed = MistEra.Duels.CustomCards.BaseId((int)code);
                    if (printed != code && (save.variants == null || !save.variants.ContainsKey((int)code))) return false;
                    if (!known.Contains(printed) || !MistEra.Duels.Ocg.OcgDuelHost.Supports(code))
                        return false;
                }
            }
        }
        return true;
    }

    // Rebuild the saved core duel by replay. If a required card or script mod was disabled, discard the saved duel cleanly.
    // A replay that no longer matches is kept (RestoreFailed) so the board can tell the player and restart it from the saved config.
    private void RestoreActiveOcgDuel()
    {
        var save = pendingOcgDuel;
        pendingOcgDuel = null;
        if (save == null)
        {
            if (LocalTournament != null) LocalTournament.playing = false;
            return;
        }
        try
        {
            if (!scr_Menu_DuelCanvas.EnsureOcgLibrary() || !OcgDuelSaveCardsAvailable(save, MistEra.Duels.DuelCatalog.Current))
            {
                ActiveOcgDuelHost = null;
                Debug.LogWarning("Discarded core duel during campaign load: required card or script mod is disabled.");
                return;
            }
            ActiveOcgDuelHost = MistEra.Duels.Ocg.OcgDuelHost.Restore(save);
        }
        catch (Exception ex)
        {
            ActiveOcgDuelHost = null;
            Debug.LogError($"Discarded core duel during campaign load. {ex.Message}");
        }
        finally
        {
            if (ActiveOcgDuelHost == null && LocalTournament != null) LocalTournament.playing = false;
            if (ActiveOcgDuelHost == null && ActiveOcgRoster != null)
            {
                // Detach the scene before a failed restore retires its borrowed body.
                if (DuelTouch != null) EraDuelTouch.Cancel();
                var roster = ActiveOcgRoster;
                ActiveOcgRoster = null;
                if (roster.ResolveDuelist(1) is Character_Trainable opponent) ParkInReserve(opponent);
                foreach (var actor in roster.CardActors()) ParkInReserve(actor);
                roster.Release(RemoveDuelActor);
            }
        }
    }

    public scr_CharPortraitBox CurrentTargetEX_Box = null;
    /// <summary>Current target's activity portrait box (non-banner); used by the debug sprite state panel.</summary>
    public scr_CharPortraitBox CurrentTarget_Box = null;

    public MenuHandler CanvasAnchor = null;


    [NonSerialized] public Action<PortraitManager.CharaPortrait> Observer_UpdateCurrentTargetAnchor;
    public Action Observer_CurrentTargetClick;
    public void NotifyCurrentTargetClick()
    {
        this.Observer_CurrentTargetClick?.Invoke();
    }
    public void UpdateCurrentTargetAnchor(PortraitManager.CharaPortrait p)
    {
        Observer_UpdateCurrentTargetAnchor?.Invoke(p);
    }
    // Singleton
    [NonSerialized] public static scr_System_CampaignManager current;
    private void Awake()
    {
        if (current == null)
        {
            current = this;
        }
        else
        {
            Destroy(gameObject);
        }
        DontDestroyOnLoad(gameObject);
        Index_referenceID = new Dictionary<int, Character_Trainable>();
        Index_ItemReferenceID = new Dictionary<int, Item_Instance>();
        registeredPackagesByRoom = new Dictionary<int, List<ActionPackage>>();


        currentRoomRef = -1;
    }

    protected void Start()
    {

        scr_System_SceneManager.current.Observer_OnPageUnload += OnSceneUnload;
        scr_System_Time.current.Observer_globalTime_Day += HolidaySeasonSystem.OnDayUpdate;
        scr_System_Time.current.Observer_globalTime_Hours += OnHourUpdate_Recreation;
    }

    /// <summary>Every recreation session checks itself once an hour (RecreationGroupRegistry.OnHourUpdate - the registry holds every live session).</summary>
    void OnHourUpdate_Recreation(TimeSpan t)
    {
        RecreationGroups?.OnHourUpdate();
    }

    protected void OnSceneUnload()
    {
        if (actions_sceneUnload != null)
        {
           // Debug.Log($"OnSceneUnload, keyword [{actions_sceneUnload.Name}]");
            scr_UpdateHandler.current.EventHandler.StartEvent(actions_sceneUnload, false);
            scr_System_CampaignManager.current.FreeUpdate(-1, actions_sceneUnload.Name);
        }
        if (onSceneUnload_Action != null)
        {
            onSceneUnload_Action.Invoke();
        }
        onSceneUnload_Action = null;
        actions_sceneUnload = null;
    }

    Action onSceneUnload_Action = null;
    Action onHideAnchor_Action = null;
    EventInstance actions_sceneUnload = null;
    EventInstance actions_viewChange = null;
    EventInstance actions_hideAnchor = null;
    public void RegisterSceneUnloadActionCallback(Action a)
    {
        onSceneUnload_Action += a;
    }
    public void RegisterSceneUnloadEventCallback(EventInstance a, bool immediate = false)
    {
        actions_sceneUnload = a;
        if (immediate) OnSceneUnload();
    }
    public void RegisterCanvasAnchorHideEventCallback(EventInstance a, bool immediate = false)
    {
        actions_hideAnchor = a;
        if (immediate) OnSceneUnload();
    }
    public void RegisterCanvasAnchorHideActionCallback(Action a)
    {
        onHideAnchor_Action += a;
    }
    public void HideCanvasAnchor()
    {
        if (this.CanvasAnchor != null) this.CanvasAnchor.PanelAnchor.gameObject.SetActive(false);
        if (actions_hideAnchor != null)
        {
            // Debug.Log($"OnSceneUnload, keyword [{actions_sceneUnload.Name}]");
            scr_UpdateHandler.current.EventHandler.StartEvent(actions_hideAnchor, false);
            scr_System_CampaignManager.current.FreeUpdate(-1, actions_hideAnchor.Name);
        }
        if (onHideAnchor_Action != null)
        {
            onHideAnchor_Action.Invoke();
        }
        onHideAnchor_Action = null; 
        actions_hideAnchor = null;
    }
    public void EnableCanvasAnchor()
    {
        if (this.CanvasAnchor != null) this.CanvasAnchor.PanelAnchor.gameObject.SetActive(true);
    }
    Dictionary<string, ExpeditionInstance> _uniqueExpeditionInstances = null;

    protected void RebuildExpeditionsList()
    {
        _uniqueExpeditionInstances = new Dictionary<string, ExpeditionInstance>();

        foreach (var exp in Index_ExpeditionInstances)
        {
            var definition = exp.Value.Base;
            if (definition != null && definition.isUnique) _uniqueExpeditionInstances.Add(definition.ExpeditionID, exp.Value);
        }
    }

    /// <summary>
    /// Called when a entry is purged
    /// </summary>
    public void NotifyExpeditionEntryPurge(string id)
    {
        if (_uniqueExpeditionInstances != null && _uniqueExpeditionInstances.TryGetValue(id, out var value))
        {
            Debug.Log($"Removing unique expInstance {id}");
            _uniqueExpeditionInstances.Remove(id);
        }

    }

    public ExpeditionInstance FindExpeditionByID(int id)
    {
        if (_uniqueExpeditionInstances == null) RebuildExpeditionsList();
        if (Index_ExpeditionInstances.TryGetValue(id, out var expinst))
        {
            //Debug.Log($"findExpeditionbyID {id}");
            return expinst;
        }
        //Debug.Log($"cannot findExpeditionbyID {id}");
        return null;
    }
    public ExpeditionInstance CreateExpedition(string id)
    {
        return CreateExpedition(id, null, false);
    }

    /// <summary>Custom features are supported only on non-unique instances. Null preserves the original API.</summary>
    public ExpeditionInstance CreateExpedition(string id, List<string> featureKeywords, bool replaceFeatures)
    {
        if (_uniqueExpeditionInstances == null) RebuildExpeditionsList();
        if (featureKeywords != null && Expeditions.ExpeditionEntry.GetByID(id)?.isUnique == true)
        {
            Debug.LogError($"CreateExpedition: custom features require a non-unique expedition [{id}]");
            return null;
        }
        if (_uniqueExpeditionInstances.TryGetValue(id, out var expinst)) return expinst;
        // create new
        var baseExp = Expeditions.ExpeditionEntry.GetByID(id);
        if (baseExp == null)
        {
            Debug.LogError($"CreateExpedition: cannot find ExpeditionEntry by ID {id}");
            return null;
        }
        var instance = new ExpeditionInstance(baseExp);
        if (featureKeywords != null) instance.SetFeatureKeywords(featureKeywords, replaceFeatures);
        var newstuff = Register(instance);

        //Index_ExpeditionInstances.Add(newstuff.RefID, newstuff); -> already registered
        if (baseExp.isUnique) _uniqueExpeditionInstances.Add(baseExp.ExpeditionID, newstuff);

        return newstuff;
    }


    public void RegisterViewChangeEventCallback(EventInstance b)
    {
        actions_viewChange = b;
    }

    /// <summary>
    /// This inventory's content is not serialized into save data
    /// on save, every refid inside is transferred into deletedrefs
    /// </summary>
    public FactionInventory Recycler = new FactionInventory();

    /// <summary>
    /// This will skip temporary aps
    /// </summary>
    /// <param name="roomID"></param>
    /// <param name="getExecutedAPs"></param>
    /// <returns></returns>
    public List<ActionPackage> GetRegisteredAPByRoom(int roomID, bool getExecutedAPs = true)
    {
        //LocalizeDictionary.Instance.Set();
        // LocalizeDictionary
        var length = Math.Max(registeredPackagesByRoom.ContainsKey(roomID) ? registeredPackagesByRoom[roomID].Count : 0, executedPackagesByRoom.Count);

        var returnVal = new List<ActionPackage>(length);
        if (registeredPackagesByRoom.ContainsKey(roomID))
        {
            foreach (var p in registeredPackagesByRoom[roomID]) if (!p.isTemporaryAP) returnVal.Add(p);
        }
        if (getExecutedAPs)
        {
            foreach (var i in executedPackagesByRoom) if (i.Value == roomID) returnVal.Add(i.Key);
        }
        return returnVal;
    }
    public scr_System_CampaignManager_Serializable GetSerializable()
    {
        var obj = new scr_System_CampaignManager_Serializable();

        PreSaveCleanup();

        obj.Jobs = Index_JobReferenceID;
        obj.deterministicRolls = deterministicRolls;
        obj.debugMode = debugMode;
        obj.deterministicThreshold = deterministicThreshold;
        obj.Factions = organizations;
        //Debug.LogError("Factions serialize count from ["+organizations.Count+"] to ["+obj.Factions.Count+"]");
        obj.CurrentRoomRef = currentRoomRef;
        obj.refIDCounter = refIDCounter;

        obj.DeletedRefIDs = deletedRefIDs;

        obj.Items = Index_ItemReferenceID;
        obj.Party = party;
        obj.Map = map;
        obj.Combat = this.Combat;
        obj.Characters = this.Index_referenceID;
        obj.PendingInheritance = pendingInheritance;
        obj.campaignSettingID = CurrentCampaignID;
        obj.WorldPlanIDs = currentWorldPlanIDs;
        obj.ExpeditionInstances = this.Index_ExpeditionInstances;
        obj.specialUpdateJobs = this.specialUpdateJobs;
        obj.temporaryJobs = this.temporaryJobs;

        obj.statisRoomRef = this.statisRoomID;
        obj.reserveRoomRef = this.reserveRoomID;
        obj.tempRoomRef = this.tempRoomID;
        obj.debugRoomRef = this.debugRoomRef;
        obj.LLMResponseStorage = this.LLMResponseStorage;
        obj.RecreationBoard = this.RecreationBoard;
        obj.RecreationGroups = this.RecreationGroups;
        SaveDuelState(obj);
        obj.PermissionGrants = this.PermissionGrants.CreateSnapshot();
        obj.QuestStates = this.QuestStates.CreateSnapshot();

        return obj;
    }

    protected void PreSaveCleanup()
    {
        var listC = new List<int>( Map.CharaInRoom(TemporaryRoom.RefID));
        if (listC.Count > 0) Debug.Log($"PreSaveCleanup tempRefs [{String.Join("|",listC)}]");
        foreach(var i in listC)
        {
            var chara = FindInstanceByID(i);
            if (chara == null) continue;
            if (IsDuelActor(i)) continue;
            if (chara.CurrentJob == null) Unregister(chara);
        }
        PartyCleanup();
        // Older saves may still have an inactive player job pinning its completed one-shot instance.
        foreach (var job in Index_JobReferenceID.Values)
        {
            if (job is Job_Expedition expJob && expJob.status == Job_Expedition.ExpeditionStatus.inactive
                && !expJob.ExpeditionActive && expJob.FactionOwner_Party?.isPlayerFaction == true)
                expJob.ReleaseCompletedExpedition();
        }
        ExpeditionInstancesCleanup();

        // Recycler is a session-only sink whose contents were never meant to survive a save (see its
        // doc comment) - actually unregister them now so their refIDs land in deletedRefIDs for real,
        // instead of the item surviving the save/load round-trip fully live under the same refID.
        Recycler.Destroy();
    }

    protected void PartyCleanup()
    {

    }

    public event Action<bool> Observer_GameReload;

    public event Action Observer_LoadStart;
    public event Action Observer_LoadCache;
    public event Action<float, string> Observer_LoadProgress;
    public event Action Observer_LoadComplete;

    public void LoadSerializable(scr_System_CampaignManager_Serializable obj)
    {
        ActivityLifecycleLoading = true;
        Observer_GameReload?.Invoke(true);

        foreach (var i in Index_ItemReferenceID.Values) i.DisposeInternal();
        Index_ItemReferenceID.Clear();

        // Recycler is a plain field on this singleton, not part of the serialized data, so loading
        // mid-session would otherwise leave it holding stale pre-load contentRefs pointing at items
        // just disposed above. Reset outright rather than Destroy(): those refIDs may now coincide
        // with unrelated items from the newly-loaded save (refIDs get recycled), and Destroy() would
        // either blow up looking up an already-gone item or, worse, unregister an unrelated live one
        // on the next save.
        Recycler = new FactionInventory();

        foreach (var i in Index_JobReferenceID.Values) i.DisposeInternal();
        Index_JobReferenceID.Clear();
        warnedDuplicateSexJobRooms.Clear();

        foreach (var i in Index_referenceID.Values) i.DisposeInternal();
        Index_referenceID.Clear();
        pendingInheritance = null;

        registeredPackagesByRoom.Clear();

        foreach (var i in Factions) i.DisposeInternal();
        organizations.Clear();

        playerPointer = null;

        deterministicRolls = obj.deterministicRolls;
        debugMode = obj.debugMode;
        deterministicThreshold = obj.deterministicThreshold;

        refIDCounter = obj.refIDCounter;
        deletedRefIDs = obj.DeletedRefIDs ?? new List<int>();
        // Must happen now, before anything below can call GetRefID (AddWorldTemplate/
        // ProcessPlayerInit/ProcessNPCInit) - a duplicate entry left in place could get popped out
        // and handed to two different freshly-created objects, colliding with each other.
        DedupeDeletedRefIDs();

        this.CurrentCampaignID = obj.campaignSettingID;
        this.currentWorldPlanIDs = obj.WorldPlanIDs ?? new List<string>();
        HolidaySeasonSystem.Reset();   // trackers are runtime-only; the next day update/query rebuilds them silently
        ExpPlugRegistry.Reset();
        QuestOverrideService.Reset();
        this.recreationBoard = obj.RecreationBoard;
        this.recreationGroups = obj.RecreationGroups;
        LoadDuelState(obj);
        this.permissionGrants = obj.PermissionGrants?.CreateSnapshot() ?? new PermissionGrantDatabase();
        this.questStates = obj.QuestStates?.CreateSnapshot() ?? new QuestStateDatabase();

        //this.jobs = obj.Jobs;
        //index_JobReferenceIDCache = null;

        // faction path will fail to build since factions do not exist yet
        // but map is required for jobs to serialize so we have to build them despite missing data
        map = obj.Map;
        map.SerializationRebuilt(false);

        //Debug.LogError("Index_JobReferenceID clear");
        //Index_JobReferenceID = obj.Jobs;
        //foreach (var i in Index_JobReferenceID.Values) i.OnAfterDeserialize();

        Index_JobReferenceID = obj.Jobs;
        // not saved: recounted from the loaded furniture on first use
        FurnitureOccupancyUtility.ResetBlockingOccupantCount();
        organizations = obj.Factions;
        Index_ItemReferenceID = obj.Items;
        Index_referenceID = obj.Characters;
        pendingInheritance = obj.PendingInheritance;
        foreach (var actor in Index_referenceID.Values)
            if (actor != null && !IsDuelActor(actor.RefID)) CampaignRoles.Migrate(actor);
        // Room reconciliation can evacuate to this saved orphan room, not the previous campaign's instance.
        debugRoomRef = obj.debugRoomRef;
        debugRoom = map.GetRoomByRef(debugRoomRef);
        // RefIDs are recycled; stale grants must not reach actors generated during load reconciliation.
        var loadedCharaRefIDs = new HashSet<int>(Index_referenceID.Keys);
        int removedPermissionGrants = PermissionGrants.RemoveMissingCharacters(loadedCharaRefIDs);
        if (removedPermissionGrants > 0)
            Debug.Log($"Permissions: removed {removedPermissionGrants} grants with missing characters on load");
        int removedQuestRefs = QuestStates.RemoveMissingCharacters(loadedCharaRefIDs);
        if (removedQuestRefs > 0)
            Debug.Log($"Quests: removed {removedQuestRefs} target refs with missing characters on load");
        DropOrphanedFurnitureJobsOnLoad();
        // temporary grants used to expire by date only: drop those from earlier days (scene lookup via the job index above)
        int removedStaleTemporary = PermissionService.RemoveStaleTemporaryOnLoad(scr_System_Time.current.getCurrentTime());
        if (removedStaleTemporary > 0)
            Debug.Log($"Permissions: removed {removedStaleTemporary} expired temporary grants on load");
        foreach (var i in Index_JobReferenceID) i.Value.OnAfterDeserialize();
        foreach (var i in Index_ItemReferenceID) i.Value.OnAfterDeserialize();
        // factions require job to already exist
        // also requires Items to exist cuz inventory refresh
        foreach (var i in Factions.ToList()) i.OnAfterDeserialize();

        // Map.factionGraphs is not saved: rebuild the same-world mesh before room evacuation / characters can path
        foreach (var world in GetLoadedWorldPlans()) WorldManager.ConnectWorldFactions(world);

        // Existing tenants can now have authored floors of their own. Create those destinations
        // before obsolete host rooms evacuate, without replaying faction/NPC/inventory initialization.
        foreach (var world in GetLoadedWorldPlans())
            foreach (var entry in world.initializeFactions)
            {
                var faction = FindFactionByID(entry.Key);
                if (faction != null)
                {
                    FactionFloorMigration.Reconcile(faction, scr_System_Serializer.current.GetByNameOrID_MapPlan(entry.Value));
                    WorldManager.RegisterRoomConnections(scr_System_Serializer.current.GetByNameOrID_MapPlan(entry.Value), faction);
                }
            }
        // district homes declared by the worlds (WorldPlan.initializeResidences) get the same pass
        foreach (var world in GetLoadedWorldPlans())
        {
            if (world.initializeResidences == null) continue;
            foreach (var entry in world.initializeResidences)
            {
                var faction = entry == null ? null : FindFactionByID(entry.factionID);
                if (faction != null)
                {
                    FactionFloorMigration.Reconcile(faction, scr_System_Serializer.current.GetByNameOrID_MapPlan(entry.MapPlanID));
                    WorldManager.RegisterRoomConnections(scr_System_Serializer.current.GetByNameOrID_MapPlan(entry.MapPlanID), faction);
                }
            }
        }

        // Prepare all replacement rooms, reconcile explicit tenants and authored exits, then evacuate
        // obsolete rooms. All registries and faction hooks must be live before this ordered pass.
        map.ApplyPendingRoomChanges();

        // saves made before furniture_marker_wait existed (or before a MainExit room changed)
        foreach (var i in Factions) i.EnsureMainExitWaitMarker();

        // now rebuild full map data
        map.SerializationRebuilt(true);
        FurnitureOccupancyUtility.ReconcileOnLoad(Index_JobReferenceID.Values, Index_referenceID.Values);

        if (obj.Combat != null) this.Combat = obj.Combat;

        foreach (var i in Index_referenceID) i.Value.OnAfterDeserialize();


        // reconcile: any faction listed in an already-loaded WorldPlan but missing from the restored faction
        // registry was added to the data after this save was made - lazily instantiate just that faction.
        // isPlayerInitWorld is false here: the player's placement already came from the restored save.
        foreach (var worldID in currentWorldPlanIDs) map.AddWorldTemplate(worldID, false);

        // same reconciliation for playerInit/npcInit: InitializePlayer/InitializeNPC skip once the player
        // already has a home faction / the actorBaseID is already present in the restored save, so this only
        // does anything for entries added to a world's JSON after the save was made.
        WorldManager.ProcessPlayerInit(GetLoadedWorldPlans());
        foreach (var world in GetLoadedWorldPlans()) WorldManager.ProcessNPCInit(world);
        FactionGeneratorUtility.ApplyAllMapPlanItemDistributions();

        // preset pairs not met yet (older saves, or a preset added to the data after the save was made)
        WorldManager.MeetPresetRelationships(Index_referenceID);

        this.party = obj.Party;
        this.party.Clear();

        this.Index_ExpeditionInstances = obj.ExpeditionInstances;
        this.specialUpdateJobs = obj.specialUpdateJobs != null ? obj.specialUpdateJobs : new List<int>();
        this.temporaryJobs = obj.temporaryJobs != null ? obj.temporaryJobs : new List<int>();

        this._uniqueExpeditionInstances = null;

        // Every registry GetRefID can be checked against is live now.
        ScrubDeletedRefIDs();

        // factions whose template was removed from the data: homes move to current districts, residents are rehoused
        // (district / hotel) or removed, worker pools go. Needs the new districts (world reconciliation above) and loaded characters.
        FactionLoadCleanup.DropObsoleteFactions();
        Manageable.RebuildInventoryLinks(organizations.Values);
        // saves from before the prison rework: jail markers, old prison locks become cells (Docs/Prison/Plan_PrisonRework.md §11)
        PrisonMigration.Run(Factions, Index_referenceID.Values);

        this.statisRoomID = obj.statisRoomRef;
        this.reserveRoomID = obj.reserveRoomRef;
        this._reserveRoom = null;
        this.tempRoomID = obj.tempRoomRef;
        this.StasisRoom = null;
        this._tempRoom = null;
        this.debugRoomRef = obj.debugRoomRef;
        this.LLMResponseStorage = obj.LLMResponseStorage;

        currentRoomRef = map.FindRoomByChara(0)?.RefID ?? obj.CurrentRoomRef;
        currentTarget = 0;
        viewMode = ViewMode.View_Room;

        // recreation sessions relink their members' bookings / inboxes before each character drops what found no session
        RecreationGroups.OnAfterLoad();
        // fixed-offer posts are world data, never saved: rebuilt now (unheld posted sessions dropped, held ones checked)
        RecreationBoard.RebuildAfterLoad();
        foreach (var i in Index_referenceID) i.Value.PostReloadUpdate();
        ReleaseLegacyDuel(RemoveDuelActor);
        RestoreActiveOcgDuel();
        DuelTouch?.Restore(this);
        ActivityLifecycleLoading = false;
        RecreationUtility.RebuildActivityLifecycle(Index_referenceID.Values);
        QuestOverrideService.RebuildAll();
        // after source relinking: migrate legacy activity furniture locks, then rebuild room activity lists
        foreach (var id in temporaryJobs)
            if (FindJobInstanceByID(id, false) is Job_Activity activity) activity.RestoreActivityRoomContext();

        var ri = CurrentRoom;
        if (!ri.RoomChara.Contains(Player))
        {
            Debug.Log("error room does not contain player ref");
            ri.AddChara(Player);//.Add(scr_System_CampaignManager.current.Player);
            //ri.AddChara(scr_System_CampaignManager.current.Player);
        }

        this.playerAPLogs.Clear();


        // this.Map.RefreshRoomMoodlets();
        if (this.COMmanager != null)
        {
            this.COMmanager.inputfield_llm.text = "";
            this.COMmanager.inputfield_llm.DeactivateInputField();
        }

        ClearLogs(false,true);
       // StartCoroutine(CachePortraitCoroutine());

        // Diagnose legacy duplicates only after jobs and the current map have been rebuilt.
        foreach (var job in Index_JobReferenceID.Values)
        {
            if (job is Job_Sex_Group sexJob && !sexJob.IsEnded)
                FindSexJobInScope(sexJob.ParentRoom, sexJob.ScopeRef);
        }

        NotifyUpdate();
    }


    protected void ExpeditionInstancesCleanup()
    {
        //Debug.LogError($"ExpeditionInstancesCleanup");
        foreach (var ex in this.Index_ExpeditionInstances)
        {
            ex.Value.ResetUsage();// = 0;
        }
        foreach (var job in Index_JobReferenceID.Values)
        {
            if (job is Job_Expedition expJob && expJob.Expedition != null) expJob.Expedition.NotifyUsage();
        }
        var list = this.Index_ExpeditionInstances.Keys.ToList();
        foreach(var k in list)
        {
            if (this.Index_ExpeditionInstances[k].CanDelete)
            {

                Debug.LogError($"Cleanup: Removing ExpeditionInstance {this.Index_ExpeditionInstances[k].Base.DisplayName}");
                this.Index_ExpeditionInstances.Remove(k);
            }
        }
        RebuildExpeditionsList();
    }

    /// <summary>Collect a disposable instance only after every registered expedition job has released it.</summary>
    public void TryCleanupExpedition(ExpeditionInstance expedition)
    {
        if (expedition == null) return;
        expedition.ResetUsage();
        foreach (var job in Index_JobReferenceID.Values)
        {
            if (job is Job_Expedition expJob && expJob.Expedition == expedition) expedition.NotifyUsage();
        }
        if (expedition.CanDelete) Unregister(expedition);
    }

    public MessageLogManager LogManager = new MessageLogManager();

    public List<MessageLog> Logs { get { return LogManager.Logs; } }

    public Dictionary<string, string> LLMResponseStorage = new Dictionary<string, string>();

    public string AddLLMEntry(string s)
    {
        if (LLMResponseStorage == null) LLMResponseStorage = new Dictionary<string, string>();
        var key = $"%%{DateTime.Now.Ticks}%%";
        LLMResponseStorage.Add(key, s);
        return key;
    }

    public bool TryGetCustomEntry(string s, out string value)
    {
        if (LLMResponseStorage == null) LLMResponseStorage = new Dictionary<string, string>();
        if (LLMResponseStorage.TryGetValue(s, out value)) return true;
        else return false;
    }

    /// <summary>
    /// Player past AP history
    /// </summary>
    public List<ActionPackage> playerAPLogs = new List<ActionPackage>();
    public void LogPlayerPackage(ActionPackage ap)
    {
        if (ap == null) return;
        ap.nameOverwrite = ap.DisplayName;
        for (int i = playerAPLogs.Count - 1; i >= 0; i--)
        {
            if (playerAPLogs[i] != null && playerAPLogs[i].IsSameRecentAction(ap))
                playerAPLogs.RemoveAt(i);
        }
        while (playerAPLogs.Count >= 5)
        {
            playerAPLogs.RemoveAt(0);
        }
        playerAPLogs.Add(ap);
    }

    /// <summary>
    /// Log section of the messages being added right now (0 = none): MessageCollect flushes an update in sections
    /// (accept / result / after) and the logs panel only auto-advances animated messages within one section, so
    /// each later section waits for a click. LogSectionIsFlushStart: the first section of its flush, which may
    /// still print on arrival like any animated message.
    /// </summary>
    [JsonIgnore] public int LogSection { get; private set; } = 0;
    [JsonIgnore] public bool LogSectionIsFlushStart { get; private set; } = false;
    int logSectionCounter = 0;

    public void BeginLogSection(bool isFlushStart)
    {
        LogSection = ++logSectionCounter;
        LogSectionIsFlushStart = isFlushStart;
    }

    public void EndLogSections()
    {
        LogSection = 0;
        LogSectionIsFlushStart = false;
    }

    /// <summary>
    /// Bypass room recording
    /// </summary>
    /// <param name="record"></param>
    /// <param name="visible"></param>
    /// <param name="animate"></param>
    public void AddLog(I_Records record, Character_Trainable visible, bool animate = false, Dictionary<string, string> replaceStrings = null, UISpec displaySnapshot = null, bool playerDuel = false)
    {
        if (record == null) return;
        // D1. A null log perspective selects the participant text and left alignment.
        // Apply it before checking for empty alternate text, including for climax and EXP.
        if (playerDuel) visible = null;
        else if (HiddenFromUnconsciousPlayer(record))
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Visibility) Debug.LogWarning($"[Visibility] hidden from unconscious player (not directly related): {record.Dump}");
            return;
        }

        if (record is DescriptionCollector)
        {
            var desc = record as DescriptionCollector;
            if (desc == null) return;
            var purged = desc.DirectlyRelated(visible) ? desc.message : desc.message_excludeRelated;
            purged = purged.Replace("\n", "");
            if (purged.Length < 1)
            {
                Debug.Log($"skipping empty message? {desc.message.Length} {desc.message_excludeRelated.Length}\nMessage: {desc.message}\nM_Excluded: {desc.message_excludeRelated}\nDirectly Related to {(visible == null ? "null" : visible.FirstName)} ? {desc.DirectlyRelated(visible)}, desc actors [{String.Join(" ", desc.relevantActors)}]");
                return;
            }
            else
            {
                //Debug.LogError($"{scr_System_Time.current.getCurrentTime()}: AddLog {desc.message}, {desc.message_excludeRelated}");
            }
            var log = LogManager.AddLog(desc, visible, replaceStrings, displaySnapshot);
            if (log != null) Observer_MessageLogs?.Invoke(log, animate);
            else
            {
                Debug.Log($"Log skipped {desc.message}");
            }

        }
        else if (record is KojoCollector)
        {
            var desc = record as KojoCollector;
            // RefID -1 no display
            // RefID -2 
            if (desc == null) return;
            if (desc.VisibleTo(visible, null)) AddLog(desc, animate, desc.RightAlign(visible), "", replaceStrings);
            else
            {
                List<string> dump = new List<string>();
                desc.DumpMessage(dump);
                Debug.Log($"Log skipped {dump.Count}\n{String.Join("\n", dump)}");
            }
        }
        else if (record is QuestionBoxCollector)
        {
            var desc = record as QuestionBoxCollector;
            // RefID -1 no display
            // RefID -2 
            if (desc == null) return;
            if (desc.VisibleTo(visible, null))
            {
                MessageLog log = LogManager.AddLog(new Message_Question_Record(desc, replaceStrings));
                Observer_MessageLogs?.Invoke(log, !log.DisplaPortrait);
            }
        }
        else
        {
            Debug.LogError("unknown record type");
        }

    }

    /// <summary>
    /// The player is unconscious (asleep, fainted): only records directly related to them reach the log - others in the
    /// room acting around them aren't seen. Judged against the player, not AddLog's visible (event lines pass their owner).
    /// Room recordings / memories are fed before this, so they're unaffected. Lines without actors (elapsed time) are
    /// directly related and still shown.
    /// </summary>
    bool HiddenFromUnconsciousPlayer(I_Records record)
    {
        var player = Player;
        if (player == null || !player.Stats.isConsciousnessUnconscious) return false;
        if (record is DescriptionCollector desc) return !desc.DirectlyRelated(player);
        if (record is KojoCollector kojo) return !kojo.DirectlyRelated(player);
        if (record is QuestionBoxCollector question) return !question.DirectlyRelated(player);
        return false;
    }

    public canvas_videoEdit Canvas_VideoEditor;

    /// <summary>
    /// RefID -1 no display
    /// RefID -2 
    /// </summary>
    /// <param name="refID"></param>
    /// <param name="s"></param>
    /// <param name="animate"></param>
    public void AddLog(int refID, string s, bool animate = false, bool rightAlign = false, string tooltip = "")
    {
        if (s.Length < 1) return;
        if (s == "\n")
        {
            //Debug.LogError("Detect addlog \\ n");
            return;
        }
        if (s == "\n\n")
        {
           // Debug.LogError("Detect addlog \\ n 2");
            return;
        }
        if (s == "\n\n\n")
        {
           // Debug.LogError("Detect addlog \\ n 3");
            return;
        }
        if (s.Contains("<align=\"right\"></align>"))
        {
            Debug.LogError($"empty string dtected, full string [{s}]");
            return;
        }
        var chara = refID >= 0 ? FindInstanceByID(refID) : null;
        var lg = LogManager.AddLog(chara == null ? null : chara.PortraitManager, s, tooltip, false, rightAlign);
        //lg.DisplaPortrait
        Observer_MessageLogs?.Invoke(lg, animate);
        //ChangeCurrentViewMode(ViewMode.View_Logs);
    }


    public void AddLog(MessageCollect_KojoEntry m, bool animate = false, bool rightAlign = false, string tooltip = "", bool skipVisibility = false)
    {
        if (m == null) return;
        if (m.message != null && m.message.Length > 0 && (skipVisibility || scr_System_CampaignManager.current.isCharaVisibleToPlayer(m.PortraitRefID)))
        {
            Message_Text msg = new Message_Text(m, rightAlign || m.rightAlign, tooltip);
            Observer_MessageLogs?.Invoke(LogManager.AddLog(msg), animate);
        }
        foreach(var next in m.nexts) AddLog(next, animate, rightAlign || m.rightAlign);
    }
    /// <summary>
    /// This function bypass visibility check
    /// </summary>
    /// <param name="kol"></param>
    /// <param name="animate"></param>
    /// <param name="rightAlign"></param>
    /// <param name="tooltip"></param>
    public void AddLog(KojoCollector kol, bool animate = false, bool rightAlign = false, string tooltip = "", Dictionary<string, string> replaceStrings = null)
    {
        if (kol.collect == null) return;
        AddLog_Recursive(kol.collect, animate, rightAlign, tooltip, replaceStrings);
    }

    void AddLog_Recursive(MessageCollect_KojoEntry m, bool animate, bool rightAlign, string tooltip, Dictionary<string, string> replaceStrings)
    {
        if (m.message != null && m.message.Length > 0)
        {
            Message_Text msg = new Message_Text(m, rightAlign || m.rightAlign, tooltip, replaceStrings);
            Observer_MessageLogs?.Invoke(LogManager.AddLog(msg), animate);
        }
        foreach (var next in m.nexts) AddLog_Recursive(next, animate, rightAlign || m.rightAlign, tooltip, replaceStrings);
    }

    public bool shortenLogsPrint { get { return scr_System_CentralControl.current.DisplaySetting.shortenLogsPrint.value; } }

    public void NotifyEventEnd()
    {
        this.Map.NotifyEventEnd();
        foreach(var c in Index_referenceID.Values)
        {
            c.Stats.RefreshAttitude();
        }
        //Debug.Log("NotifyEventEnd");
    }

    /// <summary>
    /// For now, line does not register parent instance, as there is no need, it does not catch a response
    /// </summary>
    /// <param name="parent"></param>
    /// <param name="line"></param>
    /// <param name="animate">whether on add line invoke a ui update</param>
    /// <param name="parsed">text/tooltip/portrait targets resolved when the entry executed (EventLineSnapshot); null = resolve now</param>
    public void AddLog_Line(EventInstance instance, Event.EventEntry.EventEntry_Line line, bool rA, bool animate = true, UISpec displaySnapshot = null, EventLineSnapshot parsed = null)
    {
        AddLog_LineContent(instance, line, line.line, displaySnapshot ?? line.UISpec, rA, line.tooltip, parsed);
    }

    public void AddLog_Line(EventInstance instance, Event.EventEntry.Options option, bool rA, bool animate = true, UISpec displaySnapshot = null, EventLineSnapshot parsed = null)
    {
        AddLog_LineContent(instance, option, option.line, displaySnapshot ?? option.UISpec, rA, option.tooltip, parsed);
    }

    private void AddLog_LineContent(EventInstance instance, I_hasPortrait handler, string rawLine, UISpec spec, bool rA, string rawTooltip = "", EventLineSnapshot parsed = null)
    {
        // here we need to process line into translated
        //Debug.Log($"Event Addline {line}");
        Message_Text log = null;

        // display runs once the event next waits; a snapshot taken at execution keeps targets/append strings that later
        // entries reassign before then (e.g. a loop popping the next character into the same key)
        var content = parsed != null ? parsed.content : UtilityEX.ParseEventEntry(instance, rawLine);
        if (content.Length < 1) return;
        //Debug.Log($"AddLog_Line parsed content: {content}");
        var tooltip = parsed != null ? parsed.tooltip : string.IsNullOrEmpty(rawTooltip) ? "" : UtilityEX.ParseEventEntry(instance, rawTooltip);
        List<Character_Trainable> targetrefs = null;
        bool hasTargets = parsed != null ? parsed.portraitTargets != null : instance.Targets.TryGetValue(spec.PortraitRefKey, out targetrefs);
        if (parsed != null) targetrefs = parsed.portraitTargets;
        if (spec.PortraitRefKey == "self" && instance.Self != null && instance.Self.RefID != 0)
        {
            var msglog = new Message_Text(instance.Self, handler, content, rA, tooltip, default, instance);
            //msglog.AddMessage(content, rA);
            log = LogManager.AddLog(msglog) as Message_Text;
        }
        else if (hasTargets)
        {
            var msglog = new Message_Text(targetrefs, handler, null, tooltip, default, instance);
            msglog.AddMessage(content, rA);
            log = LogManager.AddLog(msglog) as Message_Text;
        }
        else
        {
            log = LogManager.AddLog(null, rA ? $"<align=\"right\">{content}</align>" : content, tooltip, false, false) as Message_Text;
        }

        if (log != null) log.Display.LoadDataFrom(spec);
        //
        if (log != null && instance.Self != null && instance.Self.CurrentRoom != null && instance.Self.CurrentRoom.HasRecording)
        {
            var actors = new List<int>();

            // collect actors from event... TODO

            actors.Add(instance.Self.RefID);
            foreach(var trefs in instance.Targets)
            {
                foreach(var tgt in trefs.Value)
                {
                    if (!actors.Contains(tgt.RefID)) actors.Add(tgt.RefID);
                }
            }
            var desc = new DescriptionCollector(content, actors);

            var export = log.PortraitRefExport;
            if (export.Count > 0)
            {
                foreach (var c in export) desc.AddPortraitRef(c.RefID);
            }
            desc.displayTagsOverride_Self.AddRange(log.Display.SelfTags);
            desc.displayTagsOverride_Target.AddRange(log.Display.TargetTags);
            desc.message = content;

            instance.Self.CurrentRoom.NotifyDescCollect(desc);
        }


        EraDuelTiming.Publishing(instance, log);
        Observer_MessageLogs?.Invoke(log, false);
    }
    /// <summary>
    /// 
    /// </summary>
    /// <param name="parent"></param>
    /// <param name="question"></param>
    /// <param name="animate">whether on add line invoke a ui update</param>
    public void AddLog_Question(EventInstance parent, Event.EventEntry.EventEntry_Question question, bool animate = true, UISpec displaySnapshot = null)
    {
        //scr_UpdateHandler.current.FlushCollectedLogs(true, false);
        MessageLog log = null;
        var spec = displaySnapshot ?? question.UISpec;
        if (spec.PortraitRefKey == "self")
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"AddLog_Question Self {parent.Self.RefID}");
            log = LogManager.AddLog(new Message_Question(parent.Self == null ? null : parent.Self.PortraitManager,question,  parent, question));
        }
        else if (parent.Targets.TryGetValue(spec.PortraitRefKey, out var targetrefs))
        {
            log = LogManager.AddLog(new Message_Question(targetrefs, question, parent, question));
        }
        else
        {
            Debug.Log("null AddLog_Question portraitref");
            PortraitManager portraitRef = null;
            log = LogManager.AddLog(new Message_Question(portraitRef, question, parent, question));
        }
        if (log != null) log.Display.LoadDataFrom(spec);
        EraDuelTiming.Publishing(parent, log);
        Observer_MessageLogs?.Invoke(log, !log.DisplaPortrait);
    }
    /// <summary>
    /// 
    /// </summary>
    /// <param name="parent"></param>
    /// <param name="question"></param>
    /// <param name="animate">whether on add line invoke a ui update</param>
    public void AddLog_InputField(EventInstance parent, Event.EventEntry.EventEntry_InputField question, bool animate = true, UISpec displaySnapshot = null)
    {
        //scr_UpdateHandler.current.FlushCollectedLogs(true, false);
        MessageLog log = null;
        var spec = displaySnapshot ?? question.UISpec;
        if (spec.PortraitRefKey == "self")
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"AddLog_Question Self {parent.Self.RefID}");
            log = LogManager.AddLog(new Message_InputField(parent.Self == null ? null : parent.Self.PortraitManager, question, parent, question));
        }
        else if (parent.Targets.TryGetValue(spec.PortraitRefKey, out var targetrefs))
        {
            log = LogManager.AddLog(new Message_InputField(targetrefs, question, parent, question));
        }
        else
        {
            Debug.Log("null AddLog_Question portraitref");
            PortraitManager portraitRef = null;
            log = LogManager.AddLog(new Message_InputField(portraitRef, question, parent, question));
            
        }
        if (log != null) log.Display.LoadDataFrom(spec);
        Observer_MessageLogs?.Invoke(log, !log.DisplaPortrait);
    }


    public void FinalizeLog_Question(QuestionBoxCollector box, Room_Instance room)
    {
        // The prompt + player's actual answer are only known here (both scr_menu_question and
        // scr_menu_inputField call this on resolution), independent of which rect drew the box -
        // capture it into the running agent session's context, same buffer ambient messages use.
        if (scr_UpdateHandler.current != null && scr_UpdateHandler.current.IsAgentRunning)
            scr_UpdateHandler.current.CurrentAgentSession?.AppendInterceptedMessage(box.timestamp, QuestionBoxPlainText(box));

        if (room != null && room.HasRecording)
        {
            Debug.Log($"FinalizeLog_Question {(room == null ? "room null" : !room.HasRecording ? "no recording" : "recording...")}");
            room.NotifyDescCollect(box);
        }
    }

    string QuestionBoxPlainText(QuestionBoxCollector box)
    {
        var chosen = box.options.FirstOrDefault(o => o.selected);
        return chosen != null && !box.message.Contains("->")
            ? $"{box.message}\n-> {chosen.message}"
            : box.message; // input-field message already embeds "-> [typed text]"
    }

    public void FinalizeLog_LLM(LLMCollector box, Room_Instance room)
    {
        Debug.LogError("UNIMPLEMENTED");
        //if (room != null) room.NotifyKojoCollect(box);
    }

    /// <summary>
    /// Registers and actually applies one finished LLM response's package/UpdateVariable content to the
    /// game - the exact logic scr_panel_LLM's single-shot Confirm runs when the player clicks "Confirm
    /// and Execute" on a single-shot response, extracted here so agent mode's orchestration loop
    /// (scr_UpdateHandler.AgentLoop_Routine) can also run it automatically on its final answer, since
    /// agent mode has no popup/confirm button for a player to click. No-op if json is null.
    /// </summary>
    public void ExecuteLLMResponse(MessageJSON json)
    {
        if (json == null) return;

        scr_System_CentralControl.current.AutoSave();

        var allrelevantActors = new List<int>(json.relevantActorRefs);
        var allrelevantJobRefs = new List<int>();

        foreach (var ap in json.GetActionPackages(out var tooltips2))
        {
            allrelevantActors.AddRange(ap.DoerRefs);
            allrelevantActors.AddRange(ap.ReceiverRefs);
            allrelevantJobRefs.Add(ap.job.RefID);
        }
        allrelevantActors.RemoveAll(x => x < 0);
        allrelevantActors = Utility.Distinct(allrelevantActors);
        allrelevantJobRefs = Utility.Distinct(allrelevantJobRefs);

        var player = scr_System_CampaignManager.current.Player;
        var currentjob = player.CurrentJob;

        var playerjob = currentjob == null || currentjob.CanBeInterrupted ? scr_System_CampaignManager.current.FindJobInstanceByID(scr_System_CampaignManager.current.jobRef_playerCOM) : currentjob;
        playerjob.m.displayOverride = true;

        var apLLM = new ActionPackage_LLM(playerjob, json.timeCost, new List<int>() { player.RefID }, json);

        foreach (var jobref in allrelevantJobRefs)
        {
            // placeholder package should be added to every job mentioned in json
            var job = scr_System_CampaignManager.current.FindJobInstanceByID(jobref);
            if (job != null && job != playerjob) job.AddPlaceholderPackage(apLLM);
        }

        List<string> errors = new List<string>();

        foreach (var actorref in allrelevantActors)
        {
            var actor = scr_System_CampaignManager.current.FindInstanceByID(actorref);
            if (actor == null)
            {
                errors.Add($"hallucinating actorref {actorref}");
                continue;
            }
            if (scr_System_CampaignManager.current.Map.FindRoomByChara(actorref) != scr_System_CampaignManager.current.CurrentRoom)
            {
                errors.Add($"actorref {actorref} not in current room");
                continue;
            }
            if (actor == player) continue;

            var actorjob = actor.CurrentJob != null ? actor.CurrentJob : actor.InteractionJob;
            if (actorjob != actor.CurrentJob)
            {
                // changejob
                actor.ChangeCurrentJob(actorjob);
            }
            actor.Stats.pauseLLMTicks = apLLM.Duration;
            // injected, not AddPackage'd - see InjectLLMPin (a queued conflicting package would make the job drop it)
            InjectLLMPin(actor, actorjob, json.timeCost);
        }

        player.ChangeCurrentJob(playerjob);
        playerjob.AddPackage(new List<ActionPackage>() { apLLM }, true);

        scr_System_CampaignManager.current.FreeUpdate(flushLogsOnly: true);
    }

    /// <summary>
    /// Agent-mode stepwise execution (see scr_UpdateHandler.AgentLoop_Routine): registers an
    /// ActionPackage_LLM wrapper for ONE batch of the submitted plan - the anchor package plus
    /// whatever JoinAP-merged into it - while pinning every actor of the FULL remaining plan, so
    /// characters only scheduled for later batches cannot wander off while an earlier batch
    /// resolves ("talk with A" running first must not let B leave the room before "talk with B"
    /// gets its turn). Mirrors ExecuteLLMResponse's registration recipe exactly, but wraps
    /// batchJson instead of the whole response - the single-shot flow (Button_Confirm ->
    /// ExecuteLLMResponse) is untouched. batchJson's APs get trackCapture set so the orchestrator
    /// can read their capturedLog for the post-settle report back to the model.
    ///
    /// Pinning is RE-PINNED on every call (PinActorForLLMPlan): wait-packages are sized to the
    /// whole REMAINING plan (this batch + every deferred package's scale) and refreshed in place,
    /// never stacked - an event-extended update can outlive the batch's own duration and would
    /// otherwise release deferred actors mid-plan exactly when their later batch needs them.
    /// </summary>
    public void ExecuteLLMResponseBatch(MessageJSON batchJson, List<ActionPackage> fullPlanPackages)
    {
        scr_System_CentralControl.current.AutoSave();

        var allrelevantActors = new List<int>(batchJson.relevantActorRefs);
        var allrelevantJobRefs = new List<int>();

        foreach (var ap in fullPlanPackages)
        {
            allrelevantActors.AddRange(ap.DoerRefs);
            allrelevantActors.AddRange(ap.ReceiverRefs);
            if (ap.job != null) allrelevantJobRefs.Add(ap.job.RefID);
        }
        allrelevantActors.RemoveAll(x => x < 0);
        allrelevantActors = Utility.Distinct(allrelevantActors);
        allrelevantJobRefs = Utility.Distinct(allrelevantJobRefs);

        var player = scr_System_CampaignManager.current.Player;
        var currentjob = player.CurrentJob;

        var playerjob = currentjob == null || currentjob.CanBeInterrupted ? scr_System_CampaignManager.current.FindJobInstanceByID(scr_System_CampaignManager.current.jobRef_playerCOM) : currentjob;
        playerjob.m.displayOverride = true;

        var apLLM = new ActionPackage_LLM(playerjob, batchJson.timeCost, new List<int>() { player.RefID }, batchJson);
        // Reservation record on the wrapper itself: every FULL-plan actor (batch participants and
        // deferred "keep for future's sake" actors alike). Bookkeeping only - the enforcement pin
        // is the wait-package issued/refreshed per actor below.
        apLLM.pinnedActorRefs = new List<int>(allrelevantActors);

        foreach (var jobref in allrelevantJobRefs)
        {
            // placeholder package should be added to every job mentioned in the full plan, not just this batch
            var job = scr_System_CampaignManager.current.FindJobInstanceByID(jobref);
            if (job != null && job != playerjob) job.AddPlaceholderPackage(apLLM);
        }

        // capture hook for the orchestrator's post-settle report (same mechanism Tool_ExecuteAP uses)
        foreach (var ap in batchJson.GetActionPackages(out _)) ap.trackCapture = true;

        // Whole REMAINING plan duration: this batch's scale plus every deferred package's. Wait-
        // packages below are sized to this, not to the batch alone.
        int planDuration = batchJson.timeCost;
        for (int i = 1; i < fullPlanPackages.Count; i++)
        {
            planDuration += LLMPackageTimeCost(fullPlanPackages[i]);
        }

        foreach (var actorref in allrelevantActors)
        {
            var actor = scr_System_CampaignManager.current.FindInstanceByID(actorref);
            if (actor == null) continue;
            if (scr_System_CampaignManager.current.Map.FindRoomByChara(actorref) != scr_System_CampaignManager.current.CurrentRoom) continue;
            if (actor == player) continue;

            PinActorForLLMPlan(actor, planDuration);
        }

        player.ChangeCurrentJob(playerjob);
        playerjob.AddPackage(new List<ActionPackage>() { apLLM }, true);

        scr_System_CampaignManager.current.FreeUpdate(flushLogsOnly: true);
    }

    [NonSerialized][JsonIgnore] Dictionary<int, (ActionPackage_LLMWait wait, Job job)> llmPinnedWaits = new Dictionary<int, (ActionPackage_LLMWait, Job)>();

    /// <summary>
    /// The re-pin at the heart of agent-mode stepwise execution: called on EVERY
    /// ExecuteLLMResponseBatch (each execute_actions / submit_response plan-step round) for every
    /// FULL-plan actor, so deferred actors' room-pins never lapse mid-plan. A wait-package already
    /// ticking on the same job is REFILLED in place (ActionPackage_Wait.Refill - never stacked, so
    /// finished plans don't leave NPCs idling on leftover waits) to cover at least this round's
    /// whole remaining-plan duration, topping up whatever earlier rounds' event tails consumed. A
    /// stale wait (expired, paused/evicted, dropped, or the actor changed jobs since it was issued) is
    /// cleanly evicted via Job.RemovePackage (disable + unregister + untrack from both package lists -
    /// never a bare Remove) before a fresh one is issued on the actor's current job.
    /// </summary>
    void PinActorForLLMPlan(Character_Trainable actor, int minutes)
    {
        var actorjob = actor.CurrentJob != null ? actor.CurrentJob : actor.InteractionJob;
        if (actorjob != actor.CurrentJob)
        {
            // changejob
            actor.ChangeCurrentJob(actorjob);
        }

        if (llmPinnedWaits.TryGetValue(actor.RefID, out var prev) && prev.wait != null)
        {
            if (prev.job == actorjob && IsLivePin(prev.wait, prev.job))
            {
                // live pin on the same job - refresh it, no stacking
                prev.wait.Refill(minutes);
                actor.Stats.pauseLLMTicks = Math.Max(actor.Stats.pauseLLMTicks, minutes);
                return;
            }
            // expired, evicted or stranded on an old job - evict cleanly before re-issuing
            if (prev.job != null) prev.job.RemovePackage(prev.wait, false);
            llmPinnedWaits.Remove(actor.RefID);
        }

        llmPinnedWaits[actor.RefID] = (InjectLLMPin(actor, actorjob, minutes), actorjob);
        actor.Stats.pauseLLMTicks = minutes;
    }

    /// <summary>
    /// Issues an ActionPackage_LLMWait room-pin on the given job, bypassing Job.AddPackage: that path
    /// (Job_Furniture's override in particular) silently DROPS a non-player package that conflicts with
    /// anything queued in packages_current - e.g. the actor's own pending movement - so the pin never
    /// existed while the movement went ahead. Instead the actor's queued conflicting packages on this job
    /// are evicted first, then the pin is injected straight into packages_previous + the room registry
    /// (Job.InjectPackage), where CampaignManager.Register resolves it against already-running packages
    /// by priority - its near player-command priority evicts a movement in progress, and a movement
    /// queued on another job is paused when it tries to register later.
    /// </summary>
    ActionPackage_LLMWait InjectLLMPin(Character_Trainable actor, Job job, int minutes)
    {
        var waiting = new ActionPackage_LLMWait(job, actor.RefID, minutes);

        var queued = job.CurrentPackages;
        for (int i = queued.Count - 1; i >= 0; i--)
        {
            if (UtilityEX.DetectConflict(queued[i], waiting)) job.RemovePackage(queued[i], false);
        }

        waiting.SetActive(scr_System_Time.current.getCurrentTime());
        job.InjectPackage(waiting, true);
        return waiting;
    }

    /// <summary>
    /// A pin that actually holds: its job still tracks it (it wasn't dropped or removed), it has time left
    /// and it isn't paused/evicted.
    /// </summary>
    static bool IsLivePin(ActionPackage_LLMWait wait, Job job)
    {
        return wait != null && job != null && wait.Duration > 0 && !wait.isPaused && job.ActivePackages.Contains(wait);
    }

    /// <summary>
    /// True while the actor holds a live LLM-plan pin (PinActorForLLMPlan, see IsLivePin) and is still on
    /// the job it was issued on. Checked by Character_Trainable.TryGetJob so the actor's own job search
    /// (schedule/sandbox/activity) can't pull it away mid-plan. Explicit job changes (events, medical,
    /// player orders) don't go through TryGetJob and still apply; one that moves the actor to another job
    /// releases the pin. A pin that never landed or was removed reads as not pinned, so it can never
    /// freeze an actor's job search past the plan.
    /// </summary>
    public bool IsPinnedForLLMPlan(Character_Trainable actor)
    {
        if (actor == null || !llmPinnedWaits.TryGetValue(actor.RefID, out var pin)) return false;
        return pin.job == actor.CurrentJob && IsLivePin(pin.wait, pin.job);
    }

    /// <summary>
    /// Shared strict-JoinAP batch partition for agent-mode stepwise execution - used by both
    /// scr_UpdateHandler.AgentLoop_Routine's submit_response plan steps and the execute_actions
    /// tool. Anchor = packages[0]; every subsequent APJSON that JoinAP-merges into the anchor (same
    /// commandID/sourceJobID/result-acceptance + canJoinAP variant check - the existing conflict
    /// detection normal game APs use) joins this round's batch; everything else is deferred for
    /// later rounds (e.g. two talks against different jobs never merge, so they always cost two
    /// rounds). Returns the batch as a standalone sub-MessageJSON with its own GetActionPackages
    /// cache and timeCost (the anchor's own COM scale), ready for ExecuteLLMResponseBatch;
    /// summary/relevantActorRefs carry over from source.
    /// </summary>
    public static MessageJSON BuildAPBatch(MessageJSON source, List<ActionPackage> packages, out List<APJSON> deferred)
    {
        deferred = new List<APJSON>();
        var anchor = packages[0];

        for (int i = 1; i < packages.Count; i++)
        {
            // A successful join mutates the anchor's epjson list - that merged list IS the batch.
            foreach (var ep in packages[i].epjson)
            {
                if (anchor.JoinAP(ep, out _)) continue;
                deferred.Add(ep);
            }
        }

        var batchJson = new MessageJSON();
        batchJson.gameRollsUnsetResults = source.gameRollsUnsetResults;
        batchJson.summary = source.summary;
        batchJson.relevantActorRefs = new List<int>(source.relevantActorRefs);
        // the wrapper re-executes the anchor repeatCount times (ActionPackage_LLM.Execution), so the
        // batch must advance time for every repetition, not just one
        batchJson.timeCost = LLMPackageTimeCost(anchor);
        batchJson.UpdateVariable.AddRange(anchor.epjson);
        return batchJson;
    }

    /// <summary>
    /// Game time an agent-mode package consumes: its COM's TimeScale times its repeat count (the
    /// highest repeatCount among its merged APJSONs - the same count ActionPackage_LLM executes it).
    /// </summary>
    public static int LLMPackageTimeCost(ActionPackage ap)
    {
        int count = 1;
        if (ap.epjson != null) foreach (var ep in ap.epjson) count = Math.Max(count, ep.repeatCount);
        return (ap.targetCOM != null ? ap.targetCOM.TimeScale : 1) * count;
    }

    public event Action<MessageLog, bool> Observer_MessageLogs;

    /// <summary>
    /// Fires when a message is actually drawn on screen (not just queued - see Observer_MessageLogs),
    /// carrying its resolved UISpec, so UI elements can react to bgImagePath/displayMode/infoDisplay
    /// at the exact drawing moment. Invoked from scr_panel_logs.AnimateOneStep.
    /// </summary>
    public event Action<UISpec> Observer_MessageDisplay;

    public void InvokeMessageDisplay(UISpec display)
    {
        //Debug.Log($"InvokeMessageDisplay info {display.infoDisplay} mode {display.displayMode}");
        Observer_MessageDisplay?.Invoke(display);
    }


    public event Action<PortraitManager, I_hasPortrait> Observer_LogsCharaChange;
    public void Log_TrySetChara(PortraitManager refID, I_hasPortrait handler)
    {
        bool debug = scr_System_CentralControl.current.LogPrefs.DLog_Portraits;
        //if (debug) Debug.Log($"Log_TrySetChara {(refID == null ? "null" : refID.Owner.FirstName )}, tags {String.Join("|", keywords)}");
        if (LogManager.SetLogChara(refID, true))
        {
            if (debug)  Debug.Log($"Log_TrySetChara TRUE {(refID == null ? "null" : refID.Owner.FirstName)}, tags [{String.Join("|", handler.SelfPortraitTag)}] [{String.Join("|", handler.TargetPortraitTag)}]");
            Observer_LogsCharaChange?.Invoke(refID, handler);
        }
        else if (debug)
        {
            Debug.Log($"Log_TrySetChara FAILED {(refID == null ? "null" : refID.Owner.FirstName)}, tags [{String.Join("|", handler.SelfPortraitTag)}] [{String.Join("|", handler.TargetPortraitTag)}]");
        }
    }
    public PortraitManager Log_TrySetChara(List<Character_Trainable> list, I_hasPortrait handler)
    {
        LogManager.SetLogChara(list, true, out var selected);
        if (selected != null)
        {
            //if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log("Log_TrySetChara true " + selected.Owner.CallName);
            //Debug.Log($"Invoking logs change chara on {selected.Owner.CallName} with tags {String.Join("|", keywords)}");
            Observer_LogsCharaChange?.Invoke(selected, handler);
        }
        return selected;
    }
    public void Log_TryClearChar(bool isAnimating)
    {
        LogManager.ClearLogChara(isAnimating);
    }

    [SerializeField] Dictionary<int, Job> Index_JobReferenceID = new Dictionary<int, Job>();

    /// <summary>
    /// characters kept inside room dividers that block visibility (stalls), over all furniture - the one-off recount
    /// behind FurnitureOccupancyUtility.AnyoneInBlockingDivider. Walks the job index (no allocation), not the characters.
    /// </summary>
    public int CountBlockingDividerOccupants()
    {
        int n = 0;
        foreach (var job in Index_JobReferenceID.Values)
        {
            if (job is Job_Furniture f && f.BlocksVisibility)
            {
                FurnitureOccupancyUtility.PruneStale(f);
                n += f.OccupantRefs.Count;
            }
        }
        return n;
    }

    public int GlobalTimeScale { get { return 4; } }

    //public void displayDetach(scr_Panel_CurrentChars s)
    //{
    //    if (this.display == s) display = null;
    //}

    // FACTORY METHOD
    // in actor creation get a boolean-toggle getter for getID and automate registering into dictionary
    // put dictionary into serializer
    // 

    // Initialize script call in order by CentralControl
    public void Initialize()
    {

    }

    public bool displaySex
    {
        get
        {
            return Player.CurrentJob != null && Player.CurrentJob is Job_Sex_Group;
        }
    }


    [NonSerialized] public bool ColdLoad = true;

    public void UpdateScene()
    {
        NotifyUpdate();
    }

    public void RegisterExecutedAP(ActionPackage ap)
    {
        Map.dirtyCharaAPRef.Add(ap);
        Map.MarkMoodletsDirty(ap.Room);
        executedPackagesByRoom.Add(ap, ap.RoomKey);
    }

    Dictionary<int, List<ActionPackage>> registeredPackagesByRoom;
    Dictionary<ActionPackage, int> executedPackagesByRoom = new Dictionary<ActionPackage, int>();
    /// <summary>
    /// <para>Receive Package registration from all different Jobs. <br/>
    /// Depending on the type of package, its added to 3 possible package queues : <br/>
    /// request queue (where package has not executed and might be refused)<br/>
    /// action queue (where package has begun execution) movement package also falls into this one<br/>
    /// package has internal priority setting. on add package, sort list by priority.
    /// </summary>
    /// <param name="p"></param>
    public void Register(ActionPackage p, bool avoidConflict = false, bool ignoreConflict = false)
    {
        if (p == null) Debug.LogError("campaignmanager registerAP null");
        if (p != null && p.IsSexSceneEntry && !p.PrepareSexSceneEntry(out var entryReason))
        {
            p.FailureReason = LocalizeDictionary.QueryThenParse(entryReason);
            p.executeSuccessful = false;
            p.DisablePackage();
            return;
        }
        if (!registeredPackagesByRoom.ContainsKey(p.RoomKey)) registeredPackagesByRoom.Add(p.RoomKey, new List<ActionPackage>() { p });
        else
        {
            // first validate package conflict
            int validInsertIndex = 0;
            var priority = p.PackagePriority;
            var jobref = p.job?.RefID ?? -1;
            bool insertPosFound = false;
            for (int i = registeredPackagesByRoom[p.RoomKey].Count - 1; i >= 0; i--)
            {
                var currentP = registeredPackagesByRoom[p.RoomKey][i];

                if (!insertPosFound)
                {
                    var cPriority = currentP.PackagePriority;
                    int cJobRef = currentP.job?.RefID ?? -1;
                    if (cPriority < priority || (cPriority == priority && cJobRef < jobref))
                    {
                        validInsertIndex = i + 1;
                        insertPosFound = true;
                    }
                }

                if (!ignoreConflict && currentP.Duration > 0 && UtilityEX.DetectConflict(currentP, p))
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_APConflict) Debug.Log("CM registerAP detect conflict former[" + currentP.COMVariantID + $"]{currentP.PackagePriority} [" + p.COMVariantID + $"]{p.PackagePriority} avoidConflict?[" + (avoidConflict) + "]");
                    if (avoidConflict)
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_APConflict) Debug.Log("CM registerAP detect conflict former[" + currentP.COMVariantID + "] [" + p.COMVariantID + "] avoidConflict?[" + (avoidConflict) + "], skipping");
                        return;
                    }
                    if (currentP.PackagePriority > p.PackagePriority)
                    {
                        p.isPaused = true;
                        //p.NotifyInterrupted();
                        if (scr_System_CentralControl.current.LogPrefs.DLog_APConflict) Debug.Log("CM RegisterAP: Package [" + p.DisplayName + " " + p.PackagePriority + "] is not getting registered (set to paused) due to not having at least equal priority than [" + currentP.DisplayName + " " + currentP.PackagePriority + "]");
                        return;
                    }
                    else
                    {
                        if (scr_System_CentralControl.current.LogPrefs.DLog_APConflict) Debug.LogError($"CM RegisterAP: [{currentP.DisplayName} {currentP.PackagePriority}] (remain {currentP.Duration}) is being set to paused due to conflict with [{p.DisplayName} {p.PackagePriority}] and failed priority check.");
                        p.job.LogMessage_Begin_Replace(registeredPackagesByRoom[p.RoomKey][i], p);

                        registeredPackagesByRoom[p.RoomKey][i].isPaused = true;
                        //registeredPackagesByRoom[p.RoomKey][i].NotifyInterrupted();
                        registeredPackagesByRoom[p.RoomKey].RemoveAt(i);

                        if (validInsertIndex > i) validInsertIndex -= 1;
                    }
                }
            }
            if (p.isPaused)
            {
                var resume = true;
                foreach (var actor in p.Actors)
                {
                    if (actor.CurrentJob is Job_Sex_Group scene && p.PreservesSexScene(scene)) continue;
                    if (actor.CurrentJob != null && actor.CurrentJob != p.job && !actor.CurrentJob.CanBeInterrupted)
                    {
                        resume = false;
                        if (scr_System_CentralControl.current.LogPrefs.DLog_APConflict) Debug.Log($"CM RegisterAP: resuming package [{p.DisplayName}] ? {resume} due to {actor.FirstName} currentjob {actor.CurrentJob.RefID} != {p.job.RefID}");
                        return;
                    }
                }
                if (scr_System_CentralControl.current.LogPrefs.DLog_APConflict) Debug.Log($"CM RegisterAP: resuming package [{p.DisplayName}] ? {resume}");
                p.isPaused = false;
            }
            if (validInsertIndex >= registeredPackagesByRoom[p.RoomKey].Count) registeredPackagesByRoom[p.RoomKey].Add(p);
            else registeredPackagesByRoom[p.RoomKey].Insert(validInsertIndex, p);
        }
        Map.dirtyCharaAPRef.Add(p);
        Map.MarkMoodletsDirty(p.Room);   // an action starts
    }
    public bool Unregister(ActionPackage p)
    {
        bool debug = scr_System_CentralControl.current.LogPrefs.DLog_Jobs;
        if (debug || p is ActionPackage_LLM) Debug.Log("Unregistering AP " + p.DisplayName);
        if (!registeredPackagesByRoom.ContainsKey(p.RoomKey)) return false;
        //if (p.targetCOM.comTags.Contains("character_trainable") && p.Duration > -1) return;
        var possibleTargets = registeredPackagesByRoom[p.RoomKey].FindAll(x => UtilityEX.ArePackagesEqual(x, p));
        if (possibleTargets.Count > 0)
        {
            if (debug) Debug.Log("Unregistering AP " + p.DisplayName + ", found " + possibleTargets.Count + " matching AP");
            foreach (var i in possibleTargets) { if (registeredPackagesByRoom.ContainsKey(i.RoomKey)) registeredPackagesByRoom[i.RoomKey].Remove(i); }
        }
        else
        {
            if (debug) Debug.Log("Unregistering AP " + p.DisplayName + ", did not find any matching package");
        }
        return possibleTargets.Count > 0;
        //if (registeredPackagesByRoom[p.RoomKey].Contains(p)) registeredPackagesByRoom[p.RoomKey].Remove(p);
    }


    public Room_Instance GetCharaRoomInstance(int charaRefID)
    {
        return Map.FindRoomByChara(charaRefID);
    }



    public List<int> specialUpdateJobs = new List<int>();
    /// <summary>
    /// RefIDs of this campaign's temporary jobs (I_TemporaryJob - Job_Activity): registered like any job, saved like
    /// every job (Index_JobReferenceID), but belonging to no room's job list. A job quietly ended early stays listed
    /// until its visit's hours are over (its own LastUpdate releases it then), so no new one is created for it.
    /// </summary>
    public List<int> temporaryJobs = new List<int>();
    [JsonIgnore] public IReadOnlyList<int> TemporaryJobRefs { get { return temporaryJobs; } }
    List<Room_Instance> specialUpdateRooms = new List<Room_Instance>();
    /// <summary>
    /// Clear executed APs, and resolve filming
    /// </summary>
    public void ClearExecutedAPs()
    {
        executedPackagesByRoom.Clear();
        for (int i = specialUpdateJobs.Count - 1; i >= 0; i--)
        {
            if (Index_JobReferenceID.TryGetValue(specialUpdateJobs[i], out var job)) job.LastUpdate();
        }
        for (int i = specialUpdateRooms.Count - 1; i >= 0; i--)
        {
            var room = specialUpdateRooms[i];
            room.ClearRecords();
            if (!room.HasRecording) specialUpdateRooms.RemoveAt(i);
        }

    }



    public void NotifyRoomSpecialUpdate(Room_Instance r)
    {
        if (!specialUpdateRooms.Contains(r)) specialUpdateRooms.Add(r);
    }

    public void UpdateAllRoom()
    {
        Map.UpdateAllRoom();
    }

    public bool isCharaVisibleToPlayer(int charaRefID)
    {
        if (!CurrentRoom.RoomCharaRefs.Contains(charaRefID)) return false;
        // same room, but not behind a stall's door (room dividers blocking visibility)
        return charaRefID == Player.RefID || MapUtility.CanSee(Player, FindInstanceByID(charaRefID));
        //return Map.IsBothCharaInSameRoom(charaRefID, Player.RefID);// Map.FindRoomByChara(charaRefID) == Map.FindRoomByChara();//.RefID == currentRoomRef;
    }

    /// <summary>
    /// The player can interact with the character: same room and same scope (MapUtility.CanInteract) - someone seen
    /// through a divider that doesn't block sight (a prison cell) is still out of reach. Drives selecting / targeting.
    /// </summary>
    public bool isCharaInteractableByPlayer(int charaRefID)
    {
        if (!CurrentRoom.RoomCharaRefs.Contains(charaRefID)) return false;
        return charaRefID == Player.RefID || MapUtility.CanInteract(Player, FindInstanceByID(charaRefID));
    }

    public void NotifyUpdateHandlerExist()
    {

        scr_UpdateHandler.current.Observer_PreUpdateTime += Job_PreUpdateTime;
        scr_UpdateHandler.current.Observer_PostUpdateTime_1 += Job_PostUpdateTime_getLogsBegin;
        scr_UpdateHandler.current.Observer_PostUpdateTime_3 += Job_PostUpdateTime;
    }

    public bool DoFullUpdate(int charaRef)
    {
        return true;
        if (charaRef == 0) return true;
        //if (Map.IsCharaInInactiveRooms(charaRef)) return false;
        return FullUpdate || Map.IsCharaInActiveFloors(charaRef);
    }

    /// <summary>
    /// Character will take 1 to 2 minutes to decide and start execute the new job.
    /// </summary>
    public void UpdateAllCharaJob()
    {
        DateTime currentTime = scr_System_Time.current.getCurrentTime();
        int currentHour = currentTime.Hour;
        List<string> s = scr_System_CentralControl.current.LogPrefs.DLog_Update ? new List<string>() : null;
        if (s != null) s.Add("UpdateAllChara [" + currentTime.ToString() + "]");
        var list = this.Index_referenceID.Values.ToList();

        if(true)
        {

            foreach(var chara in list)
            {
                if (chara.RefID > 0 && !chara.IsDormant && DoFullUpdate(chara.RefID))
                {
                    List<string> sss = s == null ? null : new List<string>();
                    chara.TryGetJob(currentHour, sss);
                    if (s != null) s.AddRange(sss);
                    //if (s != null) s.Add("Update time cost : " + (DateTime.Now - curr).TotalNanoseconds + "ms");
                }
                else
                {
                    if (s != null) s.Add(chara.FirstName + "--- Update Skipped");
                }
            }
        }

        if (s != null) Debug.Log(String.Join("\n", s));
        //Debug.Log("UpdateAllCharaJob complete after " + (DateTime.Now - currentTime).TotalNanoseconds + "ms");
    }

    /// <summary>
    /// Check all package by room, find all player related packages, take the maximum package duration from all and write into both arguments.<br/>
    /// If no player package, both arguments will have a value of 1
    /// </summary>
    /// <param name="updateTime"></param>
    /// <param name="totalUpdateTime"></param>
    /// <returns></returns>
    public bool ExistPlayerPackage(out int updateTime, out int totalUpdateTime, bool checkUnexecuted = true)
    {
        var status = Player.Stats.GetStatusByStringMatch(StatsUtility.Status_Sleeping);
        updateTime = Player.isSleeping && status != null && status.duration > 0 && status.Severity > 0
            ? status.duration
            : PendingPlayerMinutes(GetExistingPackages(Player, checkUnexecuted, true, true));
        totalUpdateTime = updateTime;
        return updateTime > 0;
    }

    private static int PendingPlayerMinutes(List<ActionPackage> actions)
    {
        int minutes = 0;
        foreach (var action in actions)
        {
            if (action.Duration < 1) continue;
            // A board transition spends its own minute even alongside a longer scene action.
            if (action is ActionPackage_DuelTransition) return action.Duration;
            minutes = Math.Max(minutes, action.Duration);
        }
        return minutes;
    }

    public List<ActionPackage> GetExistingPackages (Character_Trainable c, bool checkUnexecuted, bool checkExecuted, bool checkMaster)
    {
        List<ActionPackage> results = new List<ActionPackage>();
        if (c == null)
        {
            Debug.LogError("GetExistingPackages null chara");
            return results;
        }
        var room = Map.FindRoomByChara(c.RefID);

        /*
        foreach (var kvpair_list in registeredPackagesByRoom)
        {
            foreach (var p in GetExistingPackages2(c, kvpair_list.Value, checkUnexecuted, checkExecuted, checkMaster)) if (!results.Contains(p)) results.Add(p);
        }
        */
        if (room != null && registeredPackagesByRoom.ContainsKey(room.RefID)) foreach(var p in GetExistingPackages2(c, registeredPackagesByRoom[room.RefID], checkUnexecuted, checkExecuted, checkMaster)) if (!results.Contains(p)) results.Add(p);
        if (c.CurrentJob != null) foreach(var p in GetExistingPackages2(c, c.CurrentJob.ActivePackages, checkUnexecuted, checkExecuted, checkMaster)) if (!results.Contains(p)) results.Add(p);
        if (c.InteractionJob != null) foreach (var p in GetExistingPackages2(c, c.InteractionJob.ActivePackages, checkUnexecuted, checkExecuted, checkMaster)) if (!results.Contains(p)) results.Add(p);
        return results;

    }

    public static List<ActionPackage> GetExistingPackages2 (Character_Trainable c, List<ActionPackage> list, bool checkUnexecuted, bool checkExecuted, bool checkMaster, bool checkDeleted = false)
    {
        List<ActionPackage> results = new List<ActionPackage>();
        foreach (var p in list)
        {
            if (!checkDeleted && p.Duration < 0) continue;
            else if (!p.actorRefs.Contains(c.RefID) && p.masterRef != c.RefID) continue;
            else if (results.Contains(p)) continue;
            else if (!p.Ticked && !checkUnexecuted) continue;
            else if (p.Duration == 0 && !checkExecuted) continue;
            else if (p.Duration < 0 && !checkDeleted) continue;
            else results.Add(p);
        }
        return results;
    }


    public bool ShowCharaLog(int refID)
    {
        if (refID < 0) return false;
        

        var room = GetCharaRoomInstance(refID);
        //Debug.LogError("SHOWCHARALOG ? room " + (room == null?"null":room.RefID) + " vs "+ (CurrentRoom == null ? "null" : CurrentRoom.RefID));
        return room != null && room.RefID == CurrentRoom.RefID;
    }

    /// <summary>
    /// Include a FreeUpdate calls within.
    /// </summary>
    public void ToggleTimeStop()
    {
        //ClearLogs();
        if (scr_UpdateHandler.current.Lock)
        {
            Debug.LogError($"Error ToggleTimeStop, system currently locked in update");
            return;
        }
        scr_System_Time.current.ToggleTimeStop();

        string s = "";
        if (!scr_System_Time.current.NotTimetop)
        {
            s = "TIMESTOP!";
            foreach(var c in this.Index_referenceID)
            {
                c.Value.TimestopStart();
            }
            // updatehandler flush logs
        }
        else
        {
            s = "TIMESTOP ended.";
            foreach (var c in this.Index_referenceID)
            {
                c.Value.TimestopEnd();
            }
            // updatehandler flush logs
        }
        //scr_UpdateHandler.current.Message.FlushCollectLogsCallback();
        FreeUpdate(-1, s);
    }

    public enum displayAP_Reason
    {
        none,
        isPlayerCOM,
        isFailedCOM
    }

    ActionPackage displayAP = null;
    displayAP_Reason displayAP_reason = displayAP_Reason.none;
    public void SetDisplayCOM(ActionPackage ap, displayAP_Reason reason = displayAP_Reason.none)
    {
        if (ap == null)
        {
            displayAP = null;
            return;
        }
        if (displayAP_reason <= reason)
        {
            displayAP = ap;
            displayAP_reason = reason;

            if (reason == displayAP_Reason.isPlayerCOM)
            {
                //AddLog(-1, ap.DisplayName, false);
                scr_UpdateHandler.current.NotifyLogsSingleUpdate();
            }
        }
    }

    public bool isPlayerConscious { get { return !Player.Stats.isConsciousnessUnconscious; } }


    public bool IsInSameParty(Character_Trainable a, Character_Trainable b)
    {
        if (a == null || b == null) return false;
        return (a == b || (isPlayerPartyMember(a.RefID) && isPlayerPartyMember(b.RefID)));
    }

    /// <summary>
    /// Travels with the player: the player, a teammate (party mechanism - isPlayerPartyMember, unchanged) or the
    /// character the player carries (carry mechanism - Player.CarriedRefID). Two separate mechanisms, each asked on its own.
    /// </summary>
    public bool TravelsWithPlayer(int refID)
    {
        if (isPlayerPartyMember(refID)) return true;                 // teammate (and the player)
        return refID > 0 && refID == Player.CarriedRefID;           // carried
    }

    /// <summary>
    /// a and b move together: teammates (IsInSameParty - party mechanism, unchanged) or the carrier and the carried
    /// (carry mechanism). Two separate mechanisms, each asked on its own.
    /// </summary>
    public bool TravelsTogether(Character_Trainable a, Character_Trainable b)
    {
        if (IsInSameParty(a, b)) return true;                                                   // teammates
        if (a == null || b == null) return false;
        return (a.IsCarrying && a.CarriedRefID == b.RefID) || (b.IsCarrying && b.CarriedRefID == a.RefID);   // carrier + carried
    }

    public bool IsDisplayCOM(ActionPackage ap)
    {
        bool returnVal = false;


        if (displayAP == ap) returnVal = true;
        else if (displayAP == null && ap != null) returnVal = false;
        else if (displayAP != null && ap == null) returnVal = false;
        // now both ap are not null
        else if (displayAP.targetCOM == ap.targetCOM
            && displayAP.job == ap.job
            && displayAP.actorRefs == ap.actorRefs) returnVal = true;

        //Debug.Log("ISDISPLAYCOM ? " + (displayAP == null ? "nullAP" : displayAP.DisplayName) + " COMPARE WITH " + (ap == null ? "nullAP" : ap.DisplayName) + " result "+ returnVal);

        return returnVal;
    }

    //Job displayJob = null;

    public void FreeUpdate(int addLogRefID = -1, string addText = "", bool silent = false, bool flushLogsOnly = false)
    {
        //FreeUpdateAsync();
        ClearLogs(flushLogsOnly);
        if (!silent && addText != "") AddLog(addLogRefID, addText, true);
        scr_UpdateHandler.current.StartUpdate(true, silent);
        //StartCoroutine(FreeUpdateCoroutine());

        // coroutine will catch all job that need detailed display
        // coroutine will catch a single COM (if any, or all) that needs check display
        /*
         COM success check display
        - all COM will go through success check.
        - if all success, only display last COM (player issued)
        - if any failed, display the failed one and break
        - anyway, there will only be ONE COM displaying name and check success result
         */


    }

    [NonSerialized] public static int ThrottledUpdate = 3;
    public static bool FullUpdate
    {
        get
        {
            return scr_System_Time.current.getCurrentTime().Minute % 3 == 0;
        }
    }

    /// <summary>
    /// Ticks the registered APs of one minute in priority passes, from firstPass down to lastPass: 3 = the player's
    /// (pathing and interactions), 2 = npc interactions, 1 = npc pathing, 0 = npc actions. SingleUpdate runs pass 3
    /// on its own first, so a meet prompt (PlayerMeetUtility) can stop the minute before any NPC moves.
    /// </summary>
    public void FreeUpdateOneStep(ref int totalUpdateTime, ref int updateTime, int firstPass = 3, int lastPass = 0)
    {
        List<ActionPackage> detachedAPs = new List<ActionPackage>();

        //if (registeredPackagesByRoom.Count < 1) Debug.LogError("CampaignManager FreeUpdate called but no package in list");

        int updateDuration = 1;


        // 1st pass 5 6 7 8
        // 2nd pass 2 3 4
        // 3rd pass 1
        // 4th pass 0
        for(int currentpass = firstPass; currentpass >= lastPass; currentpass--)
        {
            foreach (var kvpair_list in registeredPackagesByRoom)
            {
                var floor = Map.GetFloorByRoomRefID(kvpair_list.Key);

                if (floor != null && (true || kvpair_list.Value.Find(x => x.actorRefs.Contains(0)) != null))
                {
                    // normal loop
                    updateDuration = 1;
                }
                else if (FullUpdate)
                {
                    updateDuration = 3;
                }
                else
                {
                    continue;
                }

                //List<ActionPackage> roomEffects = new List<ActionPackage>();
                //List<int> allActorsInRoom = CharaRefsInRoom(kvpair_list.Key);
                //List<int> freeActors = new List<int>(allActorsInRoom);
                var list = kvpair_list.Value;

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    // list.RemoveAt(list.Count);// -> used to launch a CTD error
                    //Debug.Log("list count " + i + " " + String.Join("|", list));
                    if (i >= list.Count) continue;  // list might get modified

                    ActionPackage p = list[i];


                    if (currentpass == 3)
                    {
                        if (p.PackagePriority < AP_Priority.player_pathing) break;
                        else if (p.PackagePriority > AP_Priority.player_interaction_special) continue;
                    }
                    else if (currentpass == 2)
                    {
                        if (p.PackagePriority < AP_Priority.npc_interaction) break;
                        else if (p.PackagePriority > AP_Priority.npc_interaction_special) continue;
                    }
                    else if (currentpass == 1)
                    {
                        if (p.PackagePriority < AP_Priority.npc_pathing) break;
                        else if (p.PackagePriority > AP_Priority.npc_pathing) continue;
                    }
                    else if (currentpass == 0)
                    {
                        if (p.PackagePriority < AP_Priority.npc_action) break;
                        else if (p.PackagePriority > AP_Priority.npc_action) continue;
                    }


                    int roomKey = p.RoomKey;
                    int duration = p.Duration;
                    if (p is ActionPackage_LLM)
                    {
                        Debug.Log("ticking llm package");
                    }
                    if (p.isPaused) continue;
                    if (p.Tick(null, updateDuration))
                    {
                        // check package has room-wide effect
                        // if yes, then add to list
                        // add to roomEffects

                        // finally remove from list
                        if (p.Duration <= 0)
                        {
                            if (duration != 1 && p.actorRefs.Contains(0))
                            {   // player package has been refused or externally interrupted (e.g. InterruptAP from an event like childbirth), reevaluate
                                totalUpdateTime -= (updateTime - 1);
                                updateTime = 0;
                            }

                            if (p != null && roomKey != -1 && !executedPackagesByRoom.ContainsKey(p)) executedPackagesByRoom.Add(p, roomKey);
                            kvpair_list.Value.Remove(p);// (p);

                            //kvpair_list.Value.RemoveAt(i);

                        }
                        else if (p is ActionPackage_PathTo && p.RoomKey != kvpair_list.Key)
                        {
                            // check if movement ap changed room

                            kvpair_list.Value.Remove(p);// (p);
                            detachedAPs.Add(p);

                        }
                        else if (!p.isTemporaryAP)
                        {
                            Debug.Log($"package ticked and duration reset to {p.Duration}");
                        }
                    }
                }

                
            }
        }




        foreach(var p in detachedAPs)
        {
            var roomKey = p.RoomKey;
            if (!registeredPackagesByRoom.ContainsKey(roomKey)) registeredPackagesByRoom.Add(roomKey, new List<ActionPackage>() { p });
            else
            {
                // keep the room list sorted by priority (same order as Register) - the passes above walk it from the end
                // and break on the first lower-priority AP, so an appended npc pathing AP would stop the player's APs from ticking
                var list = registeredPackagesByRoom[roomKey];
                var priority = p.PackagePriority;
                var jobref = p.job?.RefID ?? -1;
                int insertIndex = 0;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var cPriority = list[i].PackagePriority;
                    int cJobRef = list[i].job?.RefID ?? -1;
                    if (cPriority < priority || (cPriority == priority && cJobRef < jobref))
                    {
                        insertIndex = i + 1;
                        break;
                    }
                }
                list.Insert(insertIndex, p);
            }
        }

    }

    public void NotifyEndJob(Job j)
    {
        Unregister(j);
    }
    

    public bool isPackageExecuted(ActionPackage p)
    {
        return this.executedPackagesByRoom.ContainsKey(p);
    }

    /// <summary>
    /// Load cleanup, before jobs deserialize: furniture jobs whose furniture (or room) was removed from the data since
    /// the save was made cannot rebuild. Drop them from the registry and from their room; actors still pointing at them
    /// resolve a null CurrentJob and re-pick work.
    /// </summary>
    private void DropOrphanedFurnitureJobsOnLoad()
    {
        List<Job_Furniture> orphans = null;
        foreach (var kvp in Index_JobReferenceID)
        {
            if (kvp.Value is Job_Furniture jf && jf.IsOrphanedOnLoad)
            {
                if (orphans == null) orphans = new List<Job_Furniture>();
                orphans.Add(jf);
            }
        }
        if (orphans == null) return;

        for (int i = 0; i < orphans.Count; i++)
        {
            var jf = orphans[i];
            Debug.LogWarning($"Load: dropped furniture job [{jf.RefID}] furniture [{jf.FurnitureBaseID}] room [{jf.ParentRoomID}]: furniture or room no longer exists");
            map.GetRoomByRef(jf.ParentRoomID)?.DropMissingJobRef(jf.RefID);
            Index_JobReferenceID.Remove(jf.RefID);
        }
    }

    public void Unregister(Job j)
    {
        var expeditionJob = j as Job_Expedition;
        var expedition = expeditionJob?.Expedition;
        // Transfers may still move this job's banked entries after the last captive removes its party.
        expeditionJob?.SnapshotPendingEventFeatures();
        Index_JobReferenceID.Remove(j.RefID);
        TryCleanupExpedition(expedition);
        specialUpdateJobs.Remove(j.RefID);
        temporaryJobs.Remove(j.RefID);
        int jj = 0;
        foreach(var kvp in registeredPackagesByRoom)
        {
            var list = kvp.Value;
            for(int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].job == j)
                {
                    jj++;
                    list.RemoveAt(i);
                }
            }
        }
#if UNITY_EDITOR
        Debug.Log($"Job {j.RefID} purged, removed AP {jj}");
#endif
    }
    [NonSerialized, JsonIgnore] private HashSet<int> warnedDuplicateSexJobRooms = new HashSet<int>();

    /// <summary>The scene of this live map room's open area (scope -1) - see FindSexJobInScope.</summary>
    public Job_Sex_Group FindSexJobInRoom(Room_Instance room)
    {
        return FindSexJobInScope(room, -1);
    }

    /// <summary>
    /// Returns the lowest-RefID registered, unended sex job in this live map room's scope (-1 = open area, else the room
    /// divider it takes place in - one scene each, Plan_FurnitureOccupancy.md §4.5), including legacy duplicates.
    /// </summary>
    public Job_Sex_Group FindSexJobInScope(Room_Instance room, int scopeRef)
    {
        if (room == null || map == null || !ReferenceEquals(map.GetRoomByRef(room.RefID), room)) return null;

        Job_Sex_Group first = null;
        bool duplicate = false;
        foreach (var job in Index_JobReferenceID.Values)
        {
            if (!(job is Job_Sex_Group sexJob) || sexJob.IsEnded || sexJob.ScopeRef != scopeRef || sexJob.ParentRoom?.RefID != room.RefID) continue;
            if (first == null) first = sexJob;
            else
            {
                duplicate = true;
                if (sexJob.RefID < first.RefID) first = sexJob;
            }
        }
        if (duplicate && warnedDuplicateSexJobRooms.Add(room.RefID))
            Debug.LogWarning($"Multiple unended sex jobs registered in room {room.RefID} scope {scopeRef}; using first job {first.RefID}, leaving legacy jobs unchanged.");
        return first;
    }

    /// <summary> the scene where c is: c's room and scope (open area / the divider c is inside) </summary>
    public Job_Sex_Group FindSexJobForViewer(Character_Trainable c)
    {
        if (c == null || map == null) return null;
        return FindSexJobInScope(map.FindRoomByChara(c.RefID), c.ScopeRef);
    }

    /// <summary>Returns the lowest-RefID registered, unended sex job containing the actor, regardless of CurrentJob.</summary>
    public Job_Sex_Group FindSexJobForActor(int actorRefID)
    {
        Job_Sex_Group found = null;
        foreach (var job in Index_JobReferenceID.Values)
        {
            if (job is Job_Sex_Group sexJob && !sexJob.IsEnded
                && (found == null || sexJob.RefID < found.RefID)
                && sexJob.actorRefID.Contains(actorRefID))
                found = sexJob;
        }
        return found;
    }

    /// <summary>Checks new-scene entry only. Join/event callers must resolve and reuse an existing job separately.</summary>
    public bool CanStartSexJob(Room_Instance room, out string reason)
    {
        return CanStartSexJob(room, -1, out reason);
    }

    /// <summary> new scene in room's scope (-1 = open area, else a room divider - which must allow sex) </summary>
    public bool CanStartSexJob(Room_Instance room, int scopeRef, out string reason)
    {
        if (room == null || map == null || !ReferenceEquals(map.GetRoomByRef(room.RefID), room))
        {
            reason = "ui_sexEntry_invalidRoom";
            return false;
        }
        if (!FurnitureOccupancyUtility.ScopeAllowsSex(scopeRef))
        {
            reason = "ui_sexEntry_scopeNoSex";
            return false;
        }
        if (FindSexJobInScope(room, scopeRef) != null)
        {
            reason = "ui_sexEntry_roomOccupied";
            return false;
        }
        reason = "";
        return true;
    }

    public int Register(Job j, int forceRefID = -1)
    {
        if (j is Job_Sex_Group candidate)
        {
            var room = candidate.ParentRoom;
            if (room == null || map == null || !ReferenceEquals(map.GetRoomByRef(room.RefID), room)) return -1;
            // Check every entry: a legacy duplicate may follow the candidate itself in the index.
            foreach (var registered in Index_JobReferenceID.Values)
            {
                if (registered is Job_Sex_Group occupied && !ReferenceEquals(occupied, candidate)
                    && !occupied.IsEnded && occupied.ScopeRef == candidate.ScopeRef && occupied.ParentRoom?.RefID == room.RefID) return -1;
            }
        }

        if (forceRefID > -1 && !Index_JobReferenceID.ContainsKey(forceRefID))
        {
            // do nothing
        }
        else
        {
            if (forceRefID != -1) Debug.LogError("Registering Job with forceRefID " + forceRefID + " Indexjobref already contain forceRef");
            forceRefID = GetRefID;
        }


        Index_JobReferenceID.Add(forceRefID, j);
        j.Register(forceRefID);

        if (j is I_RequireSpecialTracker) specialUpdateJobs.Add(j.RefID);
        if (j is I_TemporaryJob) temporaryJobs.Add(j.RefID);
        // a new sex scene disturbs light sleepers in its location (loading fills the index directly, not through here)
        if (j is Job_Sex_Group newScene) SleepDisturbanceUtility.Emit(newScene);
        //Debug.Log("Registering job " + j.RefID);
        //index_JobReferenceIDCache = null;
        //Index_JobReferenceID.Add(j.RefID, j);

        //if (j.actorRefID.Contains(0)) NotifyPlayerJobChange(j.RefID, j);

        return j.RefID;
    }

    public Job GetSpecialTrackedJob(Character_Trainable c, Func<Job, bool> validator)
    {
        foreach(var i in specialUpdateJobs)
        {
            if (Index_JobReferenceID.TryGetValue(i, out var job))
            {
                var jj = job as I_RequireSpecialTracker;
                if (jj == null) continue;
                if (!jj.MatchTracker(c)) continue;
                if (!validator(job)) continue;
                return job;
            }
        }
        return null;
    }

    /// <summary>Every specially tracked job matching c (I_RequireSpecialTracker.MatchTracker) that passes validator.</summary>
    public List<Job> GetSpecialTrackedJobs(Character_Trainable c, Func<Job, bool> validator)
    {
        var result = new List<Job>();
        foreach (var i in specialUpdateJobs)
        {
            if (!Index_JobReferenceID.TryGetValue(i, out var job)) continue;
            var jj = job as I_RequireSpecialTracker;
            if (jj == null || !jj.MatchTracker(c)) continue;
            if (validator != null && !validator(job)) continue;
            result.Add(job);
        }
        return result;
    }

    Dictionary<int, ExpeditionInstance> Index_ExpeditionInstances = new Dictionary<int, ExpeditionInstance>();

    public void Unregister(ExpeditionInstance i)
    {
        if (this.Index_ExpeditionInstances.ContainsKey(i.RefID))
        {
            this.Index_ExpeditionInstances.Remove(i.RefID);
        }
        RebuildExpeditionsList();
    }

    public ExpeditionInstance Register(ExpeditionInstance i, int forceRefID = -1)
    {
        if (forceRefID > -1 && !Index_ExpeditionInstances.ContainsKey(forceRefID))
        {
            // do nothing
        }
        else
        {
            if (forceRefID != -1) Debug.LogError("Registering Job with forceRefID " + forceRefID + " Indexjobref already contain forceRef");
            forceRefID = GetRefID;
        }

        Index_ExpeditionInstances.Add(forceRefID, i);
        i.Register(forceRefID);
        return i;
    }

    private ViewMode viewMode;
    public ViewMode CurrentViewMode { get { return viewMode; } }
    public event Action<ViewMode,bool> Observer_CurrentViewMode;

    public void ChangeCurrentViewMode(ViewMode vm, bool lockView = false)
    {
        if (actions_viewChange != null)
        {
            var act = actions_viewChange;
            actions_viewChange = null;
            scr_UpdateHandler.current.EventHandler.StartEvent(act, false);
            scr_System_CampaignManager.current.FreeUpdate(-1, act.Name);
            return;
        }

        if (scr_System_CentralControl.current.LogPrefs.DLog_UIChange && vm == ViewMode.View_Room) Debug.Log("changevm");
        // if update lock, allow only setting to logs
        if (scr_UpdateHandler.current.Animating && vm != ViewMode.View_Logs)
        {
            Debug.LogError($"ChangeCurrentViewMode to {vm}, error, still animating");
            return;
        }
        else if (!scr_UpdateHandler.current.Updating && Combat.PlayerCombatInstance != null)
        {
            viewMode = ViewMode.View_Combat;
            Observer_CurrentViewMode?.Invoke(viewMode, lockView);
        }
        else if (viewMode == ViewMode.View_Logs && vm == ViewMode.View_Room && ExistPlayerPackage(out int a, out int b, false)) scr_UpdateHandler.current.StartUpdate(true);

        else if (scr_UpdateHandler.current.Lock && vm != ViewMode.View_Logs)
        {
            Debug.Log($"ChangeCurrentViewMode failed, currently locked");
            return;
        }
        else
        {
            if (viewMode != vm) viewMode = vm;
            // the target box redraws for the new mode: a peek ends
            ClearPeek(false);
            Observer_CurrentViewMode?.Invoke(vm, lockView);
            Observer_UpdateNotice?.Invoke(false);
            if (viewMode == ViewMode.View_Room)
            {
                scr_UpdateHandler.current.Animating = false;
                EnableCanvasAnchor();
                Observer_MessageDisplay?.Invoke(defaultUI);
            }
        }
    }

    UISpec defaultUI = new UISpec();

    public event Action<int, Job> Observer_PlayerJob;
    public void NotifyPlayerJobChange(int jobRefID, Job job)
    {
        //Debug.LogError("ONPLAYERJOBCHANGE OBSERVER CALLED");
        Observer_PlayerJob?.Invoke(jobRefID, job);
    }

    private int currentTarget = -1;
    public event Action<int, bool> Observer_CurrentTarget;
    public event Action<int, bool> Observer_CurrentTargetEX;

    public event Action<bool, bool> Observer_LogsClear;

    public void ChangeCurrentTarget(int refID = 0, bool forceUpdate = false)
    {
        if (Index_referenceID.ContainsKey(refID))
        {
            if (currentTarget != refID || forceUpdate)
            {
                ClearPeek(false);
                currentTarget = refID;
                Observer_CurrentTarget?.Invoke(currentTarget, forceUpdate);
            }
        }
    }

    // ---- peek: an out-of-reach character's activity portrait in the target box, with no current target ----
    // (in the room but across a room divider - isCharaInteractableByPlayer false). Anything else that redraws the target
    // box (a target change, a view mode change, a room change) ends it.

    int peekRef = -1;
    /// <summary> the character whose activity portrait the target box shows instead of the target's; -1 = none </summary>
    public int PeekRef { get { return peekRef; } }
    /// <summary> peek started (refID) or ended (-1): the target box and target info panel redraw, the character list / icons relabel </summary>
    public event Action<int> Observer_Peek;

    /// <summary> shows refID's activity portrait and target info panel; the current target is unset (no target while peeking) </summary>
    public void PeekCharacter(int refID)
    {
        if (refID < 0 || !Index_referenceID.ContainsKey(refID)) return;
        // unset first: a target change ends any previous peek
        ChangeCurrentTarget(0);
        peekRef = refID;
        Observer_Peek?.Invoke(peekRef);
    }

    /// <summary> ends the peek. redraw: the target box goes back to the target (false when something else redraws it anyway) </summary>
    public void ClearPeek(bool redraw = true)
    {
        if (peekRef < 0) return;
        peekRef = -1;
        if (redraw) Observer_Peek?.Invoke(-1);
        else Observer_PeekLabel?.Invoke();
    }
    /// <summary> the peek ended without a redraw of its own: only the labels refresh </summary>
    public event Action Observer_PeekLabel;
    public void ChangeCurrentTarget_Training(int refID = 0)
    {
        ChangeCurrentTarget(refID);
        if (displaySex && COMmanager != null)
        {
            var playerref = Player.RefID;
            COMmanager.SexComDoers.Clear();
            COMmanager.SexComDoers.Add(playerref);
            COMmanager.SexComReceivers.Clear();
            if (refID != playerref && refID >= 0 && Player.CurrentJob.actorRefID.Contains(refID)) COMmanager.SexComReceivers.Add(refID);
            Observer_UpdateNotice?.Invoke(false);
        }
    }

    public void Job_PreUpdateTime()
    {
        int currentMinute = scr_System_Time.current.getCurrentTime().Minute;

        foreach (var job in this.Index_JobReferenceID.Values)
        {
            job.PreUpdateTime(currentMinute);
        }
    }


    public void Job_PostUpdateTime_getLogsBegin()
    {
        //System.Threading.Tasks.Parallel.ForEach(this.Index_JobReferenceID.Values, job => job.PostUpdateTime_getLogsBegin());
        return;
        foreach (var job in this.Index_JobReferenceID.Values)
        {
            job.PostUpdateTime_getLogsBegin();
        }
    }


    /// <summary>
    /// Called on PostUpdateTime3
    /// </summary>
    public void Job_PostUpdateTime()
    {
        System.Threading.Tasks.Parallel.ForEach(this.Index_JobReferenceID.Values, job => job.PostUpdateTime());
    }

    public void ResetAllActorJobs()
    {
        foreach(var c in this.Index_referenceID.Values)
        {
            c.ChangeCurrentJob(null);// = null;
        }
        this.registeredPackagesByRoom.Clear();
        foreach(var j in this.Index_JobReferenceID.Values)
        {
            j.Clear();
        }
        this.Map.Clear();
    }

    public bool DisplayPortrait(int refID)
    {
        if (refID <= 0) return false;
        return true;
    }

    private Character_Trainable playerPointer = null;
    public Character_Trainable Player { get {
            if (playerPointer == null) playerPointer = FindInstanceByID(0);
            return playerPointer;
        } }

    public bool IsPlayer(Character_Trainable c) => c != null && c.RefID == 0;

    public int CurrentTargetRef { get {
            if (currentTarget >= 0) return currentTarget;
            else return 0; } }

    public List<int> ActiveJobsRefsInCurrentRoom { get
        {

            var i = new List<int>();
            foreach(var chara in CharaInCurrentRoom)
            {
                if(chara.CurrentJob != null) i.Add(chara.CurrentJob.RefID);
                if (chara.InteractionJob != null) i.Add(chara.InteractionJob.RefID);
            }
            if(Player.CurrentJob != null) i.Add(Player.CurrentJob.RefID);

            i = i.Distinct().ToList();
            return i;
        } }

    public bool ConsoleTargetEX = false;

    public Character_Trainable CurrentTarget { get { if (currentTarget >= 0) return this.FindInstanceByID(currentTarget);
            else return this.FindInstanceByID(0);
        } }

    [SerializeField] Character_Trainable _currentTargetEX = null;
    public Character_Trainable CurrentTargetEX { 
        get { return _currentTargetEX; }
        set
        {
            if (value == null) _currentTargetEX = CurrentTarget;
            else _currentTargetEX = value;
           // Debug.Log($"Invoking CurrentTargetEX {_currentTargetEX.RefID}");
            Observer_CurrentTargetEX?.Invoke(_currentTargetEX.RefID, false);
        }
    }
    /// <summary>
    /// call for currentTargetEX to reload
    /// </summary>
    public void NotifyCurrentTargetEXReset()
    {
        //Observer_CurrentTarget?.Invoke(currentTarget, true);
        Observer_CurrentTargetEX?.Invoke(_currentTargetEX.RefID, true);
    }
    public void NotifyCurrentTargetReset()
    {
        Observer_CurrentTarget?.Invoke(currentTarget, true);
    }

    public PortraitManager.CharaPortrait CurrentTargetEXPortrait = null;


    int currentRoomRef = -1;
    public event Action<int, Room_Instance> Observer_CurrentRoom;
    public void ChangeCurrentRoom(Room_Instance room, bool forceReinitTarget = false)
    {
        currentRoomRef = room.RefID;
        //Map.MoveCharaTo(0, room.RefID);
        //if (CurrentTargetRef > 0 && scr_System_CampaignManager.current.charaLocation[CurrentTargetRef] != room.RefID) ChangeCurrentTarget(0);
        Observer_CurrentRoom?.Invoke(0,room);
        Observer_CurrentRoom?.Invoke(1,room);
        Observer_CurrentRoom?.Invoke(2,room);
    }

    public Room_Instance CurrentRoom { get {
            if (currentRoomRef < 0) return null;
            return map.GetRoomByRef(currentRoomRef);
        } }

    public event Action<bool> Observer_playerParty;
    public void NotifyPlayerPartyChange(bool value = true)
    {
        Observer_playerParty?.Invoke(value);
    }

    public void NotifyUpdate(bool value = false)
    {
        //Debug.Log("CAMPAIGNMANAGER NOTIFY UPDATE");
        Observer_UpdateNotice?.Invoke(value);
        ChangeCurrentRoom(CurrentRoom);
        ChangeCurrentTarget(CurrentTargetRef, true);
    }
    public event Action<bool> Observer_UpdateNotice;

    //public Job_PlayerCOM PlayerCOM { get { return FindJobInstanceByID(0) as Job_PlayerCOM; } }
    public Floor_Instance PlayerFloor
    {
        get
        {
            return this.Map.GetFloorByRoomRefID(currentRoomRef);
        }
    }

    public List<Character_Trainable> CharaInRoom(int refID)
    {
        return Map.GetRoomByRef(refID).RoomChara;
    }
    public List<int> CharaRefsInRoom(int refID)
    {
        return Map.GetRoomByRef(refID).RoomCharaRefs;
    }

    [JsonProperty] protected Dictionary<string, string> relationshipRecords = new Dictionary<string, string>();

    public List<Character_Trainable> CharaInCurrentRoom { get {
            if (CurrentRoom == null) return new List<Character_Trainable>();
            return Map.GetRoomByRef(currentRoomRef).RoomChara;
        } }

    [JsonIgnore]
    public List<int> CharaRefInCurrentRoom
    {
        get
        {
            if (CurrentRoom == null) return new List<int>();
            return Map.GetRoomByRef(currentRoomRef).RoomCharaRefs;
        }
    }

    public Party party = new Party();

    Map_Instance map;
    public Map_Instance Map { get { return map; } }


    int debugRoomRef = 0;
    string CurrentCampaignID = "";

    /// <summary>
    /// IDs of every WorldPlan instantiated in the current campaign (via campaign_init_world). Only the IDs are
    /// saved; WorldPlan content is always re-resolved from MasterList on load.
    /// </summary>
    public List<string> currentWorldPlanIDs = new List<string>();
    public Room_Instance debugRoom;

    protected int statisRoomID = -1;
    Room_Instance _statisRoom = null;

    /// <summary>
    /// Room that houses persistent characters (such as combat dummies)
    /// </summary>
    public Room_Instance StasisRoom { get
        {
            if (_statisRoom == null) {
                if (statisRoomID == -1)
                {
                    _statisRoom = new Room_Instance(null, null);// Register();
                    statisRoomID = Register(_statisRoom);//.RefID;
                }
                else
                {
                    _statisRoom = scr_System_CampaignManager.current.Map.GetRoomByRef(statisRoomID);
                }
            } 
            return _statisRoom;
        }set
        {
            _statisRoom = null;
        }
    }

    protected int reserveRoomID = -1;
    Room_Instance _reserveRoom = null;

    /// <summary>
    /// Room that keeps real characters outside the live world (for example duel characters that have not been met yet).
    /// They stay dormant here: no per-minute updates. Unlike StasisRoom (copies such as combat dummies), a reserved
    /// character is the one and only instance of its base, so a world spawn of that base promotes it instead of creating
    /// another (InstantiateCharacter_FromBaseID). Any system may reserve characters through InstantiateReserved and
    /// bring them into the world through ReleaseFromReserve.
    /// </summary>
    public Room_Instance ReserveRoom
    {
        get
        {
            if (_reserveRoom == null)
            {
                if (reserveRoomID == -1)
                {
                    _reserveRoom = new Room_Instance(null, null);
                    reserveRoomID = Register(_reserveRoom);
                }
                else _reserveRoom = Map.GetRoomByRef(reserveRoomID);
            }
            return _reserveRoom;
        }
    }

    bool InRoom(Character_Trainable c, int roomRef)
    {
        if (c == null || roomRef == -1) return false;
        var room = map.FindRoomByChara(c.RefID);
        return room != null && room.RefID == roomRef;
    }

    public bool IsReserved(Character_Trainable c) => InRoom(c, reserveRoomID);

    /// <summary> A copy in the stasis room (such as a combat dummy), not the character itself </summary>
    public bool IsStasisCopy(Character_Trainable c) => InRoom(c, statisRoomID);

    /// <summary> The reserved character of this base, or null </summary>
    public Character_Trainable FindReservedByBaseID(string baseID)
    {
        if (reserveRoomID == -1 || string.IsNullOrEmpty(baseID)) return null;
        foreach (int refID in Map.CharaInRoom(reserveRoomID))
        {
            var c = FindInstanceByID(refID);
            if (c != null && !c.isTemporaryActor && !c.SpiritOwnerRef.HasValue && c.BaseID == baseID) return c;
        }
        return null;
    }

    /// <summary> Creates a character from its base directly in the reserve room, dormant </summary>
    public Character_Trainable InstantiateReserved(string baseID)
    {
        var chara = InstantiateCharacter_FromBaseID(baseID, ReserveRoom);
        chara?.SetDormant(true);
        return chara;
    }

    /// <summary>
    /// Lets a reserved character take part in something (such as a duel) without entering the world: woken where it is,
    /// like a fallback worker taken out of its pool. ParkInReserve puts it back to sleep afterwards.
    /// </summary>
    public void WakeInReserve(Character_Trainable c)
    {
        if (IsReserved(c) && c.IsDormant) c.SetDormant(false);
    }

    public void ParkInReserve(Character_Trainable c)
    {
        if (IsReserved(c) && !c.IsDormant) c.SetDormant(true);
    }

    /// <summary> Brings a reserved character into the world: moved to room and woken (catches up the skipped time) </summary>
    public void ReleaseFromReserve(Character_Trainable c, Room_Instance room)
    {
        if (c == null || room == null || !IsReserved(c)) return;
        MoveCharacterTo(c, room, true);
        c.SetDormant(false);
    }

    protected int tempRoomID = -1;
    Room_Instance _tempRoom = null;

    /// <summary>
    /// Room that houses temporary characters (such as combat encounter generated enemies)
    /// </summary>
    public Room_Instance TemporaryRoom
    {
        get
        {
            if (_tempRoom == null)
            {
                if (tempRoomID == -1)
                {
                    _tempRoom = new Room_Instance(null, null);// Register();
                    tempRoomID = Register(_tempRoom);//.RefID;
                }
                else
                {
                    _tempRoom = scr_System_CampaignManager.current.Map.GetRoomByRef(tempRoomID);
                }
            }
            return _tempRoom;
        }
    }

    CampaignSettings _currentCampaign = null;
    public CampaignSettings CurrentCampaign
    {
        get
        {
            if (_currentCampaign == null && CurrentCampaignID != "")
            {
                _currentCampaign = scr_System_Serializer.current.MasterList.CampaignSettings.GetByID(CurrentCampaignID);
            }
            return _currentCampaign;
        }
        set
        {
            _currentCampaign = value;
            CurrentCampaignID = value == null ? "" : _currentCampaign.ID;
        }
    }

    public void StartCampaign(CampaignSettings camp, CampaignSettings_ExtraOptions camp_ex, Character_Trainable main, Character_Trainable sub = null)
    {
        var sel = new CampaignStartSelection { campaign = camp, rootOption = camp_ex };
        if (camp_ex != null) sel.selectedOptions.Add(camp_ex);
        if (sub != null) sel.selectedCharacters["companion"] = sub;
        StartCampaign(sel, main, sub);
    }

    public void StartCampaign(CampaignStartSelection selection, Character_Trainable main, Character_Trainable sub = null)
    {
        LoadDuelState(null);
        pendingInheritance = null;
        CampaignSettings camp = selection?.campaign;
        CampaignSettings_ExtraOptions camp_ex = selection?.rootOption;
        // Regular-load wipe (user decision 2.2): a brand-new campaign must never inherit a stale LLM
        // comparison chain (or its checkpoint files) from whatever play session preceded it.
        LLMSessionStore.Clear();

        // Debug.Log("3d8 " + Utility.Dice(1, 8) + " " + Utility.Dice(1, 8) + " " + Utility.Dice(1, 8));

        viewMode = ViewMode.View_Room;

        this.CurrentCampaignID = camp.ID;
        this.recreationBoard = null;
        this.permissionGrants = new PermissionGrantDatabase();
        this.questStates = new QuestStateDatabase();
        QuestOverrideService.Reset();

        map = new Map_Instance();

        debugRoom = new Room_Instance(null, null);
        currentRoomRef = Register(debugRoom, debugRoomRef);

        refIDCounter = 1000000;

        CampaignRoles.Assign(main, selection, "player");
        main = InstantiateCharacter(main, debugRoom,0);
        //main = Register(main);
        var instantiatedSlotChars = new Dictionary<string, Character_Trainable>();
        if (selection != null && selection.selectedCharacters != null)
        {
            foreach (var kv in selection.selectedCharacters)
            {
                if (kv.Value == null) continue;
                CampaignRoles.Assign(kv.Value, selection, kv.Key);
                var inst = InstantiateCharacter(kv.Value, debugRoom);
                instantiatedSlotChars[kv.Key] = inst;
                if (kv.Key == "companion" && sub == null) sub = inst;
            }
        }
        if (sub != null && !instantiatedSlotChars.ContainsKey("companion"))
        {
            CampaignRoles.Assign(sub, selection, "companion");
            sub = InstantiateCharacter(sub, debugRoom);
            instantiatedSlotChars["companion"] = sub;
        }

        HolidaySeasonSystem.Reset();   // a new campaign starts with no holiday/season trackers
        ExpPlugRegistry.Reset();

        scr_System_Time.current.initializeTime();

        var hostile = FindorAddHomeFactionByID("AlwaysHostile");

        var allInitializers = new List<CampaignSettings_Initializer>();
        if (selection != null && selection.selectedOptions != null && selection.selectedOptions.Count > 0)
        {
            foreach (var opt in selection.selectedOptions)
            {
                if (opt != null && opt.initializers != null) allInitializers.AddRange(opt.initializers);
            }
        }
        else if (camp_ex != null && camp_ex.initializers != null)
        {
            allInitializers.AddRange(camp_ex.initializers);
        }

        var postHomeInitializers = new List<CampaignSettings_Initializer>();
        var postHomeInventoryInitializers = new List<CampaignSettings_Initializer>();
        var postRelInitializers = new List<CampaignSettings_Initializer>();
        var postSocialIdentityInitializers = new List<CampaignSettings_Initializer>();
        var pendingCompanionRooms = new List<(Character_Trainable comp, string preferredRoomID)>();

        if (allInitializers.Count > 0 || camp_ex != null)
        {
            foreach (CampaignSettings_Initializer ini in allInitializers)
            {
                if (ini.initClass == "campaign_init_companion")
                {
                    postHomeInitializers.Add(ini);
                    continue;
                }
                if (ini.initClass == "campaign_init_companionRelationship")
                {
                    postRelInitializers.Add(ini);
                    continue;
                }
                if (ini.initClass == "campaign_init_socialIdentity")
                {
                    postSocialIdentityInitializers.Add(ini);
                    continue;
                }
                
                if (ini.initClass == "campaign_init_partymembers")
                {
                    Character_Trainable player = Player;
                    Manageable playerFaction = (player.FactionManager.HomeFactions != null && player.FactionManager.HomeFactions.Count > 0 ? player.FactionManager.HomeFactions[player.FactionManager.HomeFactions.Count - 1] : null);
                    foreach (string s in ini.initArguments)
                    {
                        var playerRoom = Map.FindRoomByChara(player.RefID);
                        Character_Trainable c = InstantiateCharacter_FromBaseID(s, playerRoom);
                        if (c == null && c.RefID < 1) continue;
                        
                        //party.AddToParty(c);
                        //if (playerRoom != null) charaLocation.Add(c.RefID, playerRoom.RefID);
                        if (playerFaction != null) c.InitializeFaction(playerFaction, false);
                        if (playerFaction != null && playerRoom != null) playerFaction.AddRoomOwnership(c.RefID, playerRoom.RefID);
                        
                    }
                }
                else if (ini.initClass == "campaign_init_playerNameIDs")
                {
                    var target = FindInstanceByID(0);
                    if (ini.initArguments.Count > 0 && !string.IsNullOrEmpty(ini.initArguments[0]))
                    {
                        target.BaseID = ini.initArguments[0];
                    }
                    if (ini.initArguments.Count >= 5)
                    {
                        bool onlyIfEmpty = ini.initArguments.Count >= 6 && ini.initArguments[5] == "ifEmpty";
                        string lastArg = ini.initArguments[3];
                        if (onlyIfEmpty && !string.IsNullOrWhiteSpace(target.LastName))
                        {
                            lastArg = "";
                        }
                        target.SetName(ini.initArguments[1], ini.initArguments[2], lastArg, ini.initArguments[4]);
                    }
                }
                else if (ini.initClass == "campaign_init_playerHome")
                {
                    // [districtID, templateID] - creates and assigns a residential home for the player before ProcessPlayerInit
                    if (ini.initArguments.Count >= 2)
                    {
                        var district = FindFactionByID(ini.initArguments[0]);
                        string templateID = ini.initArguments[1];
                        if (district != null
                            && FactionUtility.TryGetMemberType("membertype_family_leader", out var leaderType)
                            && FactionUtility.TryGetMemberType("membertype_family_member", out var memberType))
                        {
                            var household = new List<Character_Trainable> { Player };
                            var home = ResidenceUtility.AssignResidence(household, district, leaderType, memberType, templateID, false, false);
                            if (home != null)
                            {
                                Room_Instance spawnRoom = null;
                                var owned = home.GetOwnedRooms(Player);
                                if (owned != null && owned.Count > 0) spawnRoom = Map.GetRoomByRef(owned[0]);
                                if (spawnRoom == null && home.ManagedRooms.Count > 0) spawnRoom = home.ManagedRooms.Values.First();
                                if (spawnRoom != null) MoveAllCharaFromDebugToRoom(spawnRoom);
                            }
                        }
                    }
                }
                else if (ini.initClass == "campaign_init_playerPortrait")
                {
                    PortraitManager.CharaPortrait cm = JsonConvert.DeserializeObject<PortraitManager.CharaPortrait>(ini.initArguments[0], UtilityEX.SerializerSettings);
                    Player.PortraitManager.Prepend(cm);

                }
                else if (ini.initClass == "campaign_init_playerPortrait_fromBaseID")
                {
                    var chara = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(ini.initArguments[0]);
                    if (chara != null && chara.Portrait != null && chara.Portrait.portraitPriorityList != null)
                    {
                        Player.PortraitManager.SetTemplate(chara);
                    }
                }
                else if (ini.initClass == "campaign_init_world")
                {
                    map.AddWorldTemplate(ini.initArguments[0], ini.initArguments[1] == "true");
                    if (!currentWorldPlanIDs.Contains(ini.initArguments[0])) currentWorldPlanIDs.Add(ini.initArguments[0]);
                }
                /*
                else if (ini.initClass == "campaign_init_homefaction")
                {
                    Manageable f = FindorAddHomeFactionByID(ini.initArguments[0]);
                    if (ini.initArguments[1] == "true"){
                        FindInstanceByID(0).FactionManager.SetHomeFaction(f.ID, ini.initArguments[2] == "true" ? Manageable_GuestStatus.Manager : Manageable_GuestStatus.Member);
                    }
                    if (ini.initArguments.Count >= 4)
                    {
                        f.backgroundIMG = ini.initArguments[3];
                    }
                }*/
                else if (ini.initClass == "campaign_init_productionOrder")
                {
                    Manageable f = FindorAddHomeFactionByID(ini.initArguments[0]);
                    ItemComponentTemplate_Craftable_Recipe r = Masterlist_Items.Instance.GetRecipeByID(ini.initArguments[1]);
                    Manageable.ProductionOrderType type = (Manageable.ProductionOrderType) Enum.Parse(typeof(Manageable.ProductionOrderType), ini.initArguments[2]);
                    if (int.TryParse(ini.initArguments[3], out int count)) f.AddProductionOrder(r, count, type);
                    
                }
                else if (ini.initClass == "campaign_init_factionVisitor")
                {
                    Manageable f = FindorAddHomeFactionByID(ini.initArguments[0]);
                    Manageable g = FindorAddHomeFactionByID(ini.initArguments[3]);
                    Room_Instance ri = f.ManagedRooms.Values.ToList().Find(x=>x.Base.ID ==  ini.initArguments[1]);
                    if (ri == null) continue;

                    Character_Trainable c = InstantiateCharacter_FromBaseID(ini.initArguments[2], ri);
                    c.FactionManager.SetHomeFaction(g.ID, FactionUtility.MemberType_Member);

                    if (ini.initArguments.Count >=5 && FactionUtility.TryGetMemberType( ini.initArguments[4], out var guestStatus))
                    {
                        c.FactionManager.SetTempHomeFaction(f.ID, guestStatus, false);
                    }
                    else
                    {
                        c.FactionManager.SetTempHomeFaction(f.ID, FactionUtility.MemberType_Visitor);
                    }

                }
                else if (ini.initClass == "campaign_init_map_extra")
                {
                    map.AddMapTemplate(ini.initArguments[0], ini.initArguments[1].ToString(),true);
                    // FindInstanceByID(0).baseID = ini.initArguments[0];
                }
#if UNITY_EDITOR
                else if (ini.initClass == "campaign_init_map_extra_debug")
                {
                    for(int i = 0; i < 1; i ++)
                    {
                        map.AddMapTemplate(ini.initArguments[0], $"{ini.initArguments[1]}_{i}", true);
                    }
                }
#endif
                else if (ini.initClass == "campaign_init_commercialPact")
                {
                    var f1 = scr_System_CampaignManager.current.FindFactionByID(ini.initArguments[0]);
                    var f2 = scr_System_CampaignManager.current.FindFactionByID(ini.initArguments[1]);
                    if (f1 != null && f2 != null)
                    {
                        scr_System_CampaignManager.current.Map.ConnectCommercialPact(f1, f2);
                    }
                    else
                    {
                        Debug.LogError($"campaign_init_commercialPact: cannot connect, {(f1 == null ? ini.initArguments[0] + " missing" : "")} {(f2 == null ? ini.initArguments[1] + " missing" : "")}");
                    }
                }
                else if (ini.initClass == "campaign_init_factionInventory")
                {
                    string targetFactionArg = ini.initArguments.Count > 0 ? ini.initArguments[0] : "";
                    if (string.IsNullOrEmpty(targetFactionArg) || targetFactionArg == "player_home")
                    {
                        postHomeInventoryInitializers.Add(ini);
                        continue;
                    }
                    var f1 = scr_System_CampaignManager.current.FindFactionByID(targetFactionArg);
                    var f2 = scr_System_Serializer.current.GetByNameOrID_Item_Base(ini.initArguments[1]);
                    if (f1 != null && f2 != null && int.TryParse(ini.initArguments[3], out int f4))
                    {
                        Debug.Log($"Instantiating inventory {f1.FactionDisplayName} {f2.DisplayName} {ini.initArguments[2]} {f4}");
                        f1.Inventory.AddItem(WorldManager.Instantiate(f2.id, ini.initArguments[2], f4));
                    }
                    else
                    {
                        Debug.LogError($"Error instantiating inventory, {(f1 == null ? ini.initArguments[0] + " missing" : "")} {(f2 == null ? ini.initArguments[1] + " missing" : "")}");
                    }
                }
            }

            // playerInit/npcInit run only after every campaign_init_world/campaign_init_map_extra above has
            // finished generating its factions/floors, so the player and NPCs can spawn into and be assigned
            // to any faction in this campaign. Player goes first so its starting room is settled before any
            // NPC placement that might care where the player ended up.
            WorldManager.ProcessPlayerInit(GetLoadedWorldPlans());
            foreach (var world in GetLoadedWorldPlans()) WorldManager.ProcessNPCInit(world);

            // Player-home faction inventory initializers (starting cash/food for chosen home)
            foreach (var ini in postHomeInventoryInitializers)
            {
                if (ini.initArguments == null || ini.initArguments.Count < 4) continue;
                var homeFaction = Player.FactionManager.Faction_Home;
                var itemBase = scr_System_Serializer.current.GetByNameOrID_Item_Base(ini.initArguments[1]);
                if (homeFaction != null && itemBase != null && int.TryParse(ini.initArguments[3], out int qty) && qty > 0)
                {
                    homeFaction.Inventory.AddItem(WorldManager.Instantiate(itemBase.id, ini.initArguments[2], qty));
                }
                else
                {
                    Debug.LogError($"Error instantiating player-home inventory: home={(homeFaction == null ? "null" : homeFaction.ID)}, item={ini.initArguments[1]}");
                }
            }

            // Post-home companion initializers: instantiate and join player's home faction (room assignment runs after
            // companion relationships are applied so bed-sharing willingness is known)
            foreach (var ini in postHomeInitializers)
            {
                if (ini.initArguments == null || ini.initArguments.Count < 1) continue;
                string slotKey = ini.initArguments[0];
                Character_Trainable comp = null;
                if (slotKey.StartsWith("preset:"))
                {
                    string presetID = slotKey.Substring("preset:".Length);
                    comp = GetCharaTemplate(presetID);
                    if (comp != null)
                    {
                        CampaignRoles.Assign(comp, selection, "companion");
                        comp = InstantiateCharacter(comp, debugRoom);
                    }
                    if (comp != null) instantiatedSlotChars["companion"] = comp;
                }
                else
                {
                    instantiatedSlotChars.TryGetValue(slotKey, out comp);
                }
                if (comp == null) continue;

                string newBaseID = ini.initArguments.Count > 1 ? ini.initArguments[1] : "";
                string guestStatusID = ini.initArguments.Count > 2 && !string.IsNullOrEmpty(ini.initArguments[2]) ? ini.initArguments[2] : "membertype_family_member";
                string preferredRoomID = ini.initArguments.Count > 3 ? ini.initArguments[3] : "";
                string presetWorkCheck = ini.initArguments.Count > 4 ? ini.initArguments[4] : "";
                string workFactionID = ini.initArguments.Count > 5 ? ini.initArguments[5] : "";
                string workMemberTypeID = ini.initArguments.Count > 6 ? ini.initArguments[6] : "";

                if (!string.IsNullOrEmpty(newBaseID))
                {
                    comp.BaseID = newBaseID;
                }

                var playerHome = Player.FactionManager.Faction_Home;
                if (playerHome != null && FactionUtility.TryGetMemberType(guestStatusID, out var compMemberType))
                {
                    comp.FactionManager.SetHomeFaction(playerHome.ID, compMemberType, false);
                    pendingCompanionRooms.Add((comp, preferredRoomID));
                }

                if (!string.IsNullOrEmpty(workFactionID) && !string.IsNullOrEmpty(workMemberTypeID))
                {
                    bool matchesPreset = string.IsNullOrEmpty(presetWorkCheck)
                        || comp.baseTemplateID == presetWorkCheck
                        || comp.BaseID == presetWorkCheck;
                    if (matchesPreset && FactionUtility.TryGetMemberType(workMemberTypeID, out var workType))
                    {
                        comp.FactionManager.AddWorkFaction(workFactionID, workType, false);
                    }
                }
            }
        }

        // after every spawn and faction join (which seeds faction-mate relationships): preset pairs that share
        // no faction (e.g. a couple living apart) start the campaign already knowing each other
        WorldManager.MeetPresetRelationships(Index_referenceID);

        // Apply selected household relationships and family-name inheritance before assigning rooms.
        foreach (var ini in postRelInitializers)
        {
            if (ini.initArguments == null || ini.initArguments.Count < 1) continue;
            string slotKey = ini.initArguments[0];
            if (!instantiatedSlotChars.TryGetValue(slotKey, out var comp) || comp == null) continue;

            // The optional seventh argument names the other slot. Existing definitions target the player.
            string targetSlotKey = ini.initArguments.Count > 6 ? ini.initArguments[6] : "";
            var target = Player;
            if (!string.IsNullOrEmpty(targetSlotKey) && targetSlotKey != "player"
                && !instantiatedSlotChars.TryGetValue(targetSlotKey, out target)) continue;
            if (target == null || target == comp) continue;

            string bioRelID = ini.initArguments.Count > 1 ? ini.initArguments[1] : "";
            bool bioIsA = ini.initArguments.Count > 2 && ini.initArguments[2] == "true";
            string personalRelID = ini.initArguments.Count > 3 ? ini.initArguments[3] : "";
            bool personalIsA = ini.initArguments.Count > 4 && ini.initArguments[4] == "true";
            bool inheritLastName = ini.initArguments.Count > 5 && ini.initArguments[5] == "true";

            if (inheritLastName && string.IsNullOrWhiteSpace(comp.LastName) && !string.IsNullOrWhiteSpace(target.LastName))
            {
                comp.SetName("", "", target.LastName, "");
            }

            var compToTarget = comp.Relationships.FindRelationshipWith(target);
            var targetToComp = target.Relationships.FindRelationshipWith(comp);
            if (!string.IsNullOrEmpty(bioRelID))
            {
                compToTarget.ChangeBiologicalRelationship(bioRelID, bioIsA);
                targetToComp.ChangeBiologicalRelationship(bioRelID, !bioIsA);
            }
            if (!string.IsNullOrEmpty(personalRelID))
            {
                compToTarget.ChangePersonalRelationship(personalRelID, personalIsA);
                targetToComp.ChangePersonalRelationship(personalRelID, !personalIsA);
            }
        }

        // Assign companion rooms now that relationships (and permission_share_bed) are active, then adapt the
        // player's home (pet beds, prisoner spots, overcrowded bed upgrades, spare room presets).
        {
            var playerHome = Player.FactionManager.Faction_Home;
            if (playerHome != null)
            {
                for (int i = 0; i < pendingCompanionRooms.Count; i++)
                {
                    var (comp, preferredRoomID) = pendingCompanionRooms[i];
                    var compRoom = ResidenceUtility.AssignCompanionRoom(playerHome, Player, comp, preferredRoomID);
                    if (compRoom != null) MoveCharacterTo(comp, compRoom, true);
                }
                HouseAdaptationUtility.AdaptHouse(playerHome);
                var fallbackRoom = Map.FindRoomByChara(Player.RefID) ?? playerHome.MainExit;
                if (fallbackRoom != null)
                {
                    for (int i = 0; i < pendingCompanionRooms.Count; i++)
                    {
                        var comp = pendingCompanionRooms[i].comp;
                        if (Map.FindRoomByChara(comp.RefID) == debugRoom)
                            MoveCharacterTo(comp, fallbackRoom, true);
                    }
                }
            }
        }

        // Apply social identity initializers (full-time work / full-time study + optional exp initializer)
        foreach (var ini in postSocialIdentityInitializers)
        {
            ApplyCampaignSocialIdentity(ini, instantiatedSlotChars);
        }

        // Run after playerInit, npcInit, companion placement, and social-identity faction joins so every
        // starting character (including companions and generated player homes) receives MapPlan itemDistributions.
        FactionGeneratorUtility.ApplyAllMapPlanItemDistributions();
        if (selection?.inheritance != null)
        {
            selection.inheritanceSummary = selection.inheritance.Apply(Index_referenceID, out pendingInheritance);
            selection.inheritance = null;
        }

        // The Debug Room campaign has its own starting hall. All campaigns pass through debugRoom.
        GrantDebugRoomPhone();

#if UNITY_EDITOR
        // editor-only convenience: jp_debug_store is normally only brought in by world_kivotos_debug
        // (campaign1_start_debug's campaign_init_world). Force it in for every other start option too,
        // but skip if worldinit above already instantiated it to avoid a duplicate faction.
        if (FindFactionByID("jp_debug_store") == null)
        {
            map.AddMapTemplate("jp_debug_store", "jp_debug_store", true);
        }
#endif



        //Debug.Log("CampaignManager: StartCampaign Complete\n"+ party.DebugInfo());


        Register(new Job_PlayerCOM(), jobRef_playerCOM);
        Register(new Job_FollowPlayer(), jobRef_followPlayerCOM);

        //if (sub != null) party.AddToParty(sub);

        /*
        Manageable m = FindorAddHomeFactionByID("Utnapishtim");
        foreach(var recipe in scr_System_Serializer.current.CraftingRecipe)
        {
            m.AddProductionOrder(recipe, 11, Manageable.ProductionOrderType.craftUntilCount);
        }
        */
        //Observer_UpdateNotice?.Invoke(false);
        Map.SerializationRebuilt(true);
        Map.UpdateRoomForceGreeting();
        ColdLoad = false;
        QuestOverrideService.RebuildAll();

        Player.PortraitManager.ClearHandlerCache();

        UpdateScene();
        scr_System_Time.current.UpdateTime(0, 0, 0, 0, true);
    }

    private void GrantDebugRoomPhone()
    {
        const string phone = "item_cellphone";
        if (CurrentCampaignID == "campaign_debug_room" && Player.Inventory.GetLocalItemCount(phone) == 0)
            Player.Inventory.AddItem(WorldManager.Instantiate(phone));
    }

    private void ApplyCampaignSocialIdentity(CampaignSettings_Initializer ini, Dictionary<string, Character_Trainable> instantiatedSlotChars)
    {
        if (ini == null || ini.initArguments == null || ini.initArguments.Count < 2) return;

        string targetSlotKey = ini.initArguments[0];
        string identityMode = ini.initArguments[1];
        string memberTypeFilter = ini.initArguments.Count > 2 ? ini.initArguments[2] : "";
        string expInitMale = ini.initArguments.Count > 3 ? ini.initArguments[3] : "";
        string expInitFemale = ini.initArguments.Count > 4 ? ini.initArguments[4] : "";

        Character_Trainable target = null;
        if (targetSlotKey == "player") target = Player;
        else if (instantiatedSlotChars != null) instantiatedSlotChars.TryGetValue(targetSlotKey, out target);
        if (target == null) return;

        bool validForExpInit = false;

        if (identityMode == "none" || string.IsNullOrEmpty(identityMode))
        {
            validForExpInit = true;
        }
        else if (identityMode == "work_fullTime" || identityMode == "work_partTime" || identityMode == "student_fullTime")
        {
            string requiredTag = identityMode == "student_fullTime"
                ? "memberType_student_fullTime"
                : (identityMode == "work_partTime" ? "memberType_work_partTime" : "memberType_work_fullTime");
            string worldID = target.FactionManager.Faction_Home != null
                ? Manageable.ResolveWorldID(target.FactionManager.Faction_Home)
                : "";
            if (string.IsNullOrEmpty(worldID) && currentWorldPlanIDs != null && currentWorldPlanIDs.Count > 0)
            {
                worldID = currentWorldPlanIDs[0];
            }

            var scope = new FactionScope
            {
                respectMaxHolders = true
            };

            bool HasTagInHierarchy(MemberType mt, string tag)
            {
                for (var t = mt; t != null; t = t.Parent)
                    if (t.Tags != null && t.Tags.Contains(tag)) return true;
                return false;
            }

            bool IsCandidatePost(Manageable faction, MemberType type)
            {
                if (!scope.MatchesPost(faction, type, PostKind.Work)) return false;
                if (!HasTagInHierarchy(type, requiredTag)) return false;
                if (!string.IsNullOrEmpty(memberTypeFilter))
                {
                    bool matchFilter = type.IsOrDescendsFrom(memberTypeFilter)
                        || HasTagInHierarchy(type, memberTypeFilter);
                    if (!matchFilter) return false;
                }
                if (type.assignRequirements != null && !type.assignRequirements.Check(target, faction, type, out _)) return false;
                return true;
            }

            var candidates = new List<(Manageable faction, MemberType type)>();
            foreach (var faction in ActivityFactions)
            {
                if (!scope.MatchesFaction(faction, worldID)) continue;
                if (faction.isManagedChara(target.RefID)) continue;

                var posts = faction.OfferedPosts(PostKind.Work);
                for (int i = 0; i < posts.Count; i++)
                {
                    var type = posts[i];
                    if (!IsCandidatePost(faction, type)) continue;
                    candidates.Add((faction, type));
                }
            }

            if (candidates.Count > 0)
            {
                var picked = candidates[UnityEngine.Random.Range(0, candidates.Count)];
                // spread over the shifts of the picked post's parent (MemberType.targetHolders)
                var pickedType = FactionScope.SpreadAmongSiblings(picked.faction, picked.type, PostKind.Work, target, t => IsCandidatePost(picked.faction, t));
                validForExpInit = FactionScope.JoinPost(picked.faction, pickedType, PostKind.Work, target, false, null);
            }
            else
            {
                Debug.Log($"campaign_init_socialIdentity: no valid {identityMode} post (filter=[{memberTypeFilter}]) for {target.FullName}");
            }
        }

        if (!validForExpInit) return;

        bool isFemale = target.Template != null && target.Template.isFemale;
        string expID = (isFemale && !string.IsNullOrEmpty(expInitFemale)) ? expInitFemale : expInitMale;
        if (string.IsNullOrEmpty(expID)) return;

        var rolled = ExpInitPipeline.RollAdditional(target, new List<string> { expID });
        if (rolled.Count > 0)
        {
            ExpInitPipeline.CreatePlugStates(target, rolled);
            ExpInitPipeline.Execute(target, rolled);
            target.Skills.UpdateAllSkills(null);
            target.RestoreAll();
            ExpPlugRegistry.RegisterCharacter(target);
        }
    }

    protected IEnumerator CachePortraitCoroutine()
    {
        var chars = new List<Character_Trainable>();
        foreach (var chara in this.Index_referenceID.Values)
        {
            if (chara.FactionManager.HasPlayerFaction) chars.Add(chara);
        }
        int total = chars.Count;
        float lastProgressYield = Time.realtimeSinceStartup;
        for (int i = 0; i < total; i++)
        {
            Observer_LoadProgress?.Invoke((float)i / Mathf.Max(total, 1), $"Caching portraits... {chars[i].CallName}");
            yield return chars[i].PortraitManager.CacheInternal(chars[i]);
            // Keep progress responsive without imposing a frame wait per character or handler.
            if (Time.realtimeSinceStartup - lastProgressYield >= 0.016f)
            {
                yield return null;
                lastProgressYield = Time.realtimeSinceStartup;
            }
        }
        Observer_LoadProgress?.Invoke(1f, "");
        Debug.Log("CachePortraitComplete");
    }

    public void CacheCharaPortrait(Character_Trainable c)
    {
        StartCoroutine(c.PortraitManager.CacheInternal(c));
    }


    /// <summary>
    /// Starts a new game and fires load events for the loading screen to listen to.
    /// Call this instead of StartCampaign directly when a loading screen is present.
    /// </summary>
    public void StartNewGame(
        CampaignSettings camp,
        CampaignSettings_ExtraOptions camp_ex,
        Character_Trainable main,
        Character_Trainable sub)
    {
        var sel = new CampaignStartSelection { campaign = camp, rootOption = camp_ex };
        if (camp_ex != null) sel.selectedOptions.Add(camp_ex);
        if (sub != null) sel.selectedCharacters["companion"] = sub;
        StartNewGame(sel, main, sub);
    }

    public void StartNewGame(
        CampaignStartSelection selection,
        Character_Trainable main,
        Character_Trainable sub = null)
    {
        scr_System_SceneManager.current.LoadScene(GlobalValues.GameScene);
        StartCoroutine(InitializeNewGame(selection, main, sub));
        scr_System_SceneManager.current.UnloadScene(GlobalValues.IntroScene);

    }

    /// <summary>
    /// Loads a save file and fires load events for the loading screen to listen to.
    /// Call this instead of scr_UpdateHandler.LoadSaveFile directly when a loading screen is present.
    /// </summary>
    public void StartLoadSave(SaveFileHolder saveHolder)
    {
        StartCoroutine(InitializeLoadSave(saveHolder));
    }

    private IEnumerator InitializeNewGame(
        CampaignStartSelection selection,
        Character_Trainable main,
        Character_Trainable sub)
    {
        Observer_LoadStart?.Invoke();
        yield return null;
        StartCampaign(selection, main, sub);
        yield return null;
        yield return CachePortraitCoroutine();
        // StartNewGame only kicks off the Game scene load; nothing above waited for it. On a slow load the
        // opening event (OnCampaignStart) used to run before the scene's panels existed and left the player
        // on an empty Logs view, so hold the loading screen until the scene is actually in.
        if (scr_System_SceneManager.current.SceneLoading)
        {
            Observer_LoadProgress?.Invoke(1f, "Loading scene...");
            while (scr_System_SceneManager.current.SceneLoading) yield return null;
            Observer_LoadProgress?.Invoke(1f, "");
        }
        Observer_LoadComplete?.Invoke();
        if (!string.IsNullOrEmpty(selection?.inheritanceSummary))
            AddLog(-1, selection.inheritanceSummary);
        // launch all on-gamestart event
        scr_UpdateHandler.current.EventHandler.Trigger(Player, EventTrigger.OnCampaignStart);
        if (scr_UpdateHandler.current.EventHandler.Active)
        {
            ChangeCurrentViewMode(ViewMode.View_Logs);
            scr_UpdateHandler.current.EventHandler.Run();
            // Run re-validates before starting; an event dropped there (or one that finished without a visible
            // entry) must not strand the player on the Logs view it never used.
            if (!scr_UpdateHandler.current.EventHandler.Active) ChangeCurrentViewMode(ViewMode.View_Room);
        }
        // always notify after load completes (mirrors InitializeLoadSave) - UI ValidateAll calls made
        // during the loading screen are skipped, so listeners like scr_Panel_BottomBar need this pass.
        Observer_UpdateNotice?.Invoke(false);
    }

    private IEnumerator InitializeLoadSave(SaveFileHolder saveHolder)
    {
        Observer_LoadStart?.Invoke();
        yield return null;
        scr_UpdateHandler.current.LoadSaveFile(saveHolder, true);
        Observer_LoadCache?.Invoke();
        yield return CachePortraitCoroutine();
        yield return Resources.UnloadUnusedAssets(); 
        System.GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        System.GC.WaitForPendingFinalizers();
        yield return null;

        Observer_LoadComplete?.Invoke();
        Observer_UpdateNotice?.Invoke(false);
    }



    [NonSerialized] public int jobRef_playerCOM = 2;
    [NonSerialized] public int jobRef_followPlayerCOM = 1;

    Dictionary<int, Character_Trainable> Index_referenceID;
    [JsonIgnore] internal Dictionary<int, Character_Trainable>.ValueCollection AllCharacters => Index_referenceID.Values;

    /// <summary> Snapshot of registered character IDs, including actors not located on the current map. </summary>
    public int[] LoadedCharacterIDs => Index_referenceID == null ? Array.Empty<int>() : Index_referenceID.Keys.ToArray();

    /*
    List<Item_Instance> items;
    private Dictionary<int, Item_Instance> index_ItemReferenceIDCache = null;
    Dictionary<int, Item_Instance> Index_ItemReferenceID
    {
        get
        {
            if (index_ItemReferenceIDCache == null)
            {
                index_ItemReferenceIDCache= new Dictionary<int, Item_Instance>();
                foreach(var i in items) index_ItemReferenceIDCache.Add(i.RefID, i);
            }
            return index_ItemReferenceIDCache;
        }
    }*/
    Dictionary<int, Item_Instance> Index_ItemReferenceID;
    public List<Item_Instance> InstancedItems { get { return Index_ItemReferenceID.Values.ToList(); } }

    /// <summary>
    /// return first match
    /// </summary>
    /// <param name="baseID"></param>
    /// <returns></returns>
    public Character_Trainable HasInstanceCharaWithBaseID(string baseID)
    {
        foreach(var kvp in Index_referenceID)
        {
            if (kvp.Value != null && kvp.Value.BaseID == baseID) return kvp.Value;
        }
        return null;
    }
    /// <summary>
    /// Unique check for character generation: true if a live instance with this baseID exists outside the stasis and reserve rooms
    /// (stasis houses persistent copies such as combat dummies, which must not block generating the real character; a reserved
    /// character must not block it either, because generating it promotes the reserved one).
    /// </summary>
    public bool HasNonStasisInstanceWithBaseID(string baseID)
    {
        foreach (var kvp in Index_referenceID)
        {
            var c = kvp.Value;
            if (c == null || c.BaseID != baseID) continue;
            if (InRoom(c, statisRoomID) || InRoom(c, reserveRoomID)) continue;
            return true;
        }
        return false;
    }
    public Character_Trainable FindInstanceByID(int id)
    {
        if (Index_referenceID.ContainsKey(id)) return Index_referenceID[id] as Character_Trainable;
        else return null;
    }

    public List<int> FindRefIDByBaseID(string baseID)
    {
        if (string.IsNullOrEmpty(baseID)) return null;
        List<int> list = new List<int>();
        foreach (KeyValuePair<int, Character_Trainable> entry in Index_referenceID)
        {
            var c = entry.Value;
            if (c != null && (c.BaseID == baseID || c.baseTemplateID == baseID)
                && !IsDuelActor(entry.Key)) list.Add(entry.Key);
        }
        if (list.Count > 0) return list;
        else return null;
    }

    public Item_Instance FindItemInstanceByID(int id)
    {
        if (Index_ItemReferenceID.ContainsKey(id)) return Index_ItemReferenceID[id] as Item_Instance;
        else return null;
    }

    public List<Item_Instance> GetAllEquippedItemsFrom(Character_Trainable c)
    {
        var list = c.EquippedItemRefs;
        var results = new List<Item_Instance>(list.Count);
        // through the body: virtual outfit pieces are not in the registry
        foreach (var i in list)
        {
            var item = c.Body.ResolveEquip(i);
            if (item != null) results.Add(item);
        }
        return results;
    }

    public Job FindJobInstanceByID(int id, bool logMiss = true)
    {
        if (id < 0) return null;
        if (Index_JobReferenceID.ContainsKey(id)) return Index_JobReferenceID[id];
        else
        {
            if (logMiss) Debug.LogError("CampaignManager FindJobInstanceByID " + id + " cannot find key");
            return null;
        }
    }

    private int refIDCounter;
    /// <summary>
    /// Pops a freed refID off deletedRefIDs LIFO (cheap List.RemoveAt at the end, no shifting) if one
    /// is available, else hands out a fresh monotonic one. Safe to reuse without re-validating here:
    /// PreSaveCleanup destroys Recycler's contents before every save so nothing still-live ever gets
    /// added going forward, and ScrubDeletedRefIDs removes any pre-existing bad entry once at load.
    /// </summary>
    protected int GetRefID { get {
            if (deletedRefIDs.Count > 0)
            {
                int reused = deletedRefIDs[deletedRefIDs.Count - 1];
                deletedRefIDs.RemoveAt(deletedRefIDs.Count - 1);
                return reused;
            }
            refIDCounter++;
            return refIDCounter - 1; } }

    [SerializeField] protected List<int> deletedRefIDs;

    /// <summary>
    /// Removes duplicate entries from deletedRefIDs (the old Recycler-at-save-time bug re-added the
    /// same still-live item's refID on every single save, so a long playthrough's save can carry many
    /// repeats here - large enough that Utility.DistinctInPlace's O(N^2) nested loop, fine for the
    /// short lists it's normally used on, is far too slow). Just rebuild the list from a HashSet -
    /// this runs once at load, so the extra allocation doesn't matter, only the speed does.
    ///
    /// Must run immediately once deletedRefIDs is assigned in LoadSerializable, before anything else
    /// in that method can call GetRefID - otherwise two copies of the same duplicated entry could
    /// each get popped out and handed to two different freshly-created objects, colliding with
    /// each other.
    /// </summary>
    private void DedupeDeletedRefIDs()
    {
        deletedRefIDs = new List<int>(new HashSet<int>(deletedRefIDs));
    }

    /// <summary>
    /// Called once right after loading, once every registry GetRefID draws refIDs from is live (and
    /// after DedupeDeletedRefIDs has already run, so every candidate here is unique). Older saves can
    /// carry a deletedRefIDs entry that's actually still in use (predates the Recycler.Destroy() fix
    /// in PreSaveCleanup, or other legacy corruption). Single O(N) forward pass with write-pointer
    /// compaction rather than N calls to List.RemoveAt (each O(N) for a non-tail index) - a long
    /// playthrough's save can carry tens of thousands of entries here.
    ///
    /// For an item specifically, "its refID is in deletedRefIDs AND Index_ItemReferenceID still
    /// holds it" is an unambiguous fingerprint of old Recycler trash: under the pre-fix save code,
    /// the item was serialized fully alive while its refID was separately (and wrongly) dumped into
    /// DeletedRefIDs at the same time. Now that PreSaveCleanup actually destroys Recycler's contents
    /// before every save, nothing else can produce that combination - so it's actually unregistered
    /// here instead of just being left behind as a permanent zombie item.
    ///
    /// Any other type (character/job/room/floor/expedition) just gets the stale entry dropped; a
    /// conflict there isn't provably trash the way it is for items, and destroying a live object on
    /// the strength of a bookkeeping error would be a real regression.
    /// </summary>
    private void ScrubDeletedRefIDs()
    {
        List<Item_Instance> trashItems = null;
        int writeIndex = 0;

        for (int readIndex = 0; readIndex < deletedRefIDs.Count; readIndex++)
        {
            int candidate = deletedRefIDs[readIndex];

            if (Index_ItemReferenceID.TryGetValue(candidate, out var trashItem))
            {
                if (trashItems == null) trashItems = new List<Item_Instance>();
                trashItems.Add(trashItem);
                continue;
            }

            bool stillInUse = Index_referenceID.ContainsKey(candidate)
                || Index_JobReferenceID.ContainsKey(candidate)
                || Index_ExpeditionInstances.ContainsKey(candidate)
                || map.HasRoomWithRef(candidate)
                || map.HasFloorWithRef(candidate);
            if (stillInUse) continue;

            deletedRefIDs[writeIndex] = candidate;
            writeIndex++;
        }
        deletedRefIDs.RemoveRange(writeIndex, deletedRefIDs.Count - writeIndex);

        // Deferred until after compaction: Unregister() re-appends each item's freed refID to
        // deletedRefIDs, which would otherwise interleave more writes into the list mid-pass.
        if (trashItems != null)
        {
            foreach (var item in trashItems) Unregister(item);
        }
    }

    public void UnregisterRoom(int refID, bool rebuildPath = true)
    {
        var room = this.Map.UnregisterRoom(refID, rebuildPath);
        if (room == null) return;
        if (room != null && this.registeredPackagesByRoom.TryGetValue(refID, out var packages))
        {
            Debug.Log($"UnregisterRoom {room.DisplayName} with {packages.Count} APs");
            registeredPackagesByRoom.Remove(refID);
        }

        foreach (var chara in this.Index_referenceID.Values)
        {
            chara.NotifyRoomUnregister(room);
        }
    }

    public void Unregister(Character_Trainable c)
    {
        ActiveOcgRoster?.Forget(c.RefID);
        retiringLegacyRoster?.Forget(c.RefID);
        var room = Map.FindRoomByChara(c.RefID);
        if (room != null) room.RemoveChara(c);
        pendingInheritance?.Forget(c.RefID);
        this.Index_referenceID.Remove(c.RefID);
        RecreationUtility.ForgetActivityCharacter(c.FactionManager);
        PermissionGrants.RemoveCharacter(c.RefID);
        var affectedQuests = QuestStates.RemoveCharacter(c.RefID);
        QuestOverrideService.NotifyCharacterUnregistered(c, affectedQuests);
        ExpPlugRegistry.UnregisterCharacter(c.RefID);
        // first, notify everyone that this should be purged
        foreach (var chara in this.Index_referenceID.Values)
        {
            chara.NotifyCharaUnregister(c);
        }

        deletedRefIDs.Add(c.RefID);
        Unregister(c.InteractionJob);
        Map.charaRoomRef.Remove(c.RefID);
        Debug.Log($"Unregistering chara {c.FirstName}");
        foreach(var m in c.FactionManager.Factions)
        {
            m.RemoveFromFaction(c);
        }
        // A captor faction holding c isn't necessarily one of c's own factions above (kidnappedTime
        // is keyed on the captor, not the captive's membership), so it needs its own sweep across
        // every faction rather than relying on the FactionManager.Factions loop.
        foreach (var m in organizations.Values)
        {
            m.NotifyCharaRescued(c);
        }
        c.DisposeInternal();
    }

    public Character_Trainable Register(Character_Trainable c, int forceRefID = -1)
    {
        if (c.RefID == -1)
        {
            if (forceRefID > -1)
            {
                Index_referenceID.Add(forceRefID, c);
                c.InitializeWithRefID(forceRefID);
            }
            else
            {
                int refID = GetRefID;
                Index_referenceID.Add(refID, c);
                c.InitializeWithRefID(refID);
            }

        }
        else
        {
            if (Index_referenceID.ContainsKey(c.RefID))
            {
                Debug.LogError("CampaignManager: Registering character baseID [" + c.FullName + "] with refID [" + c.RefID + "] duplicate refID with [" + Index_referenceID[c.RefID].FullName +"]");
                return c;
            }
            else{
                Index_referenceID.Add(c.RefID, c);
            }

        }

        //Debug.Log("CampaignManager: Registering character baseID ["+c.baseID+"] with refID [" + c.RefID + "]");
        return c;
    }

    public Item_Instance Register(Item_Instance c)
    {
        if (c.RefID == -1) c.RegisterItem(GetRefID);
        Index_ItemReferenceID.Add(c.RefID, c);
        //Debug.Log("CampaignManager: Registering item baseID [" + c.BaseID + "] with refID [" + c.RefID + "]");
        return c;
    }

    /// <summary>
    /// key - charaRefID, value - roomRefID
    /// </summary>
    //public Dictionary<int, int> charaLocation { get { return Map.charaRoomRef; } }

    public int Register(Room_Instance r, int forceRefID = -1)
    {
        if (forceRefID == -1) forceRefID = GetRefID;
        if (map.HasRoomWithRef(forceRefID)) Debug.LogError("CampaignManager Registering room with force refID [" + forceRefID + "]already taken!");
        else
        {
            r.Register(forceRefID);
            map.AddRoom(r);
        }
        return r.RefID;
    }

    public Floor_Instance Register(Floor_Instance r, int forceRefID = -1)
    {
        if (forceRefID == -1) forceRefID = GetRefID;
        if (map.HasFloorWithRef(forceRefID)) Debug.LogError("CampaignManager Registering floor with force refID [" + forceRefID + "]already taken!");
        else
        {
            r.refID = forceRefID;
            map.AddRegisteredFloor(r.refID, r);
        }
        return r;
    }



    public void MoveAllCharaFromDebugToRoom(Room_Instance room)
    {
        //Debug.LogError("moveallchara from debug to room " + (room != null ? room.RefID : "null"));

        
        List<Character_Trainable> charaInDebug = new List<Character_Trainable>(Map.GetRoomByRef(0).RoomChara) ;

        if(charaInDebug.Count < 1)
        {
            Debug.Log("Player already initialized into another room, init location failed");
        }
        foreach (var i in charaInDebug)
        {
            MoveCharacterTo(i, room, true);
            Debug.Log("CampaignManager: MoveCharaToRoom character refID [" + i + "] registered to room [" + room.DisplayName + "]");

        }
        if(charaInDebug.Any(x=>x.RefID == 0)) currentRoomRef = room.RefID;
        
        //NotifyUpdate();
        UpdateScene();
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="flushOnly">if true, do not clear logs. else, clear logs.</param>
    public void ClearLogs(bool flushOnly = false, bool clearAll = false)
    {
        // Nothing about the log - UI or underlying history - should change while an agent run's
        // content is pending review in the LLM display.
        if (scr_UpdateHandler.current != null && scr_UpdateHandler.current.IsAgentRunning) return;

        if (!flushOnly) LogManager.Clear();
        Observer_LogsClear?.Invoke(flushOnly, clearAll);
    }


    /// <summary> the current target is dropped when the player no longer sees them (room change, a room divider's door between them) </summary>
    public void UpdateCurrentTarget()
    {
        // a peeked character who left the room or came within reach: the peek ends
        if (peekRef >= 0 && (!CurrentRoom.RoomCharaRefs.Contains(peekRef) || isCharaInteractableByPlayer(peekRef))) ClearPeek();
        if (currentTarget == 0) return;
        // in the room and on the same side of any room divider (a target in a prison cell needs the player inside too)
        if (currentTarget > 0 && isCharaInteractableByPlayer(currentTarget)) return;
        ChangeCurrentTarget(0);
    }

    public bool isPlayerPartyMember(int i)
    {
        return i == 0 || PlayerPartyMembers.Contains(i);
    }
    public List<int> PlayerPartyMembers { get { 
            return party.MemberRefIDs; } }
    public void MoveCharacterTo(Character_Trainable charaRef, int targetRoomRef)
    {
        MoveCharacterTo(charaRef, Map.GetRoomByRef(targetRoomRef));
    }
    public void MoveCharacterTo(int charaRef, int targetRoomRef)
    {
        MoveCharacterTo(FindInstanceByID(charaRef), Map.GetRoomByRef(targetRoomRef));
    }
    [NonSerialized][JsonIgnore] bool movingCarried = false;

    public void MoveCharacterTo(Character_Trainable charaRef, Room_Instance targetRoomRef, bool silent = false)
    {
        bool playerMoved = false;
        bool updateScene = false;
        bool updateTarget = false;
        if (CharaRefInCurrentRoom.Contains(charaRef.RefID)) updateScene = true;
        else if (charaRef.RefID == 0) updateScene = true;
        else if (targetRoomRef.RefID == currentRoomRef) updateScene = true;

        if (charaRef.RefID == CurrentTargetRef || charaRef.RefID == 0) updateTarget = true;
        //if (charaLocation[charaRef] == currentRoomRef) updateTarget = true;
        //else if (targetRoomRef == currentRoomRef && currentTarget < 1) updateTarget = true;

        // the carried character moved by something other than the player carrying them (event, kidnapping...) - no longer carried
        if (!movingCarried && charaRef.RefID != 0 && FurnitureOccupancyUtility.IsCarriedRef(charaRef.RefID)) Player.ClearCarried();

        Map.MoveCharaTo(charaRef, targetRoomRef, silent);

        if (charaRef.RefID == 0)
        {
            playerMoved = true;
            // if player is moved, do additional update

            foreach (int i in PlayerPartyMembers)
            {
                // do we break team if timestop ?
                //charaLocation[i] = targetRoomRef; // move party members
                var teammate = FindInstanceByID(i);
                MoveCharacterTo(teammate, targetRoomRef, silent);

                if (teammate.CurrentJob != null)
                {
#if UNITY_EDITOR
                    Debug.Log($"Teammate {teammate.FirstName} still has ongoing job on moving room, force exiting");
#endif
                    teammate.ChangeCurrentJob(null);
                }
            }
            // the character the player carries (携带) comes along
            var carried = charaRef.Carried;   // the player's own carried (carry mechanism, not the party)
            if (carried != null)
            {
                movingCarried = true;
                try { MoveCharacterTo(carried, targetRoomRef, silent); }
                finally { movingCarried = false; }
            }
            ChangeCurrentRoom(Map.GetRoomByRef(targetRoomRef.RefID));
            //UpdateScene();
        }
        

        if (updateScene || playerMoved) UpdateScene();
        if (updateTarget) UpdateCurrentTarget();
    }

    Dictionary<string, Manageable> organizations = new Dictionary<string, Manageable>();
    [JsonIgnore] internal Dictionary<string, Manageable>.ValueCollection ActivityFactions => organizations.Values;
    [JsonIgnore] public List<Manageable> Factions { get { return organizations.Values.ToList(); } }
    public Manageable FindorAddHomeFactionByID(string id)
    {
        if (organizations.TryGetValue(id, out var target))
        {
            return target;
        }
        else
        {

            var newstuff = new Manageable(id);
            organizations.Add(id, newstuff);

            var template = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(id);
            if (template != null)
            {
                Debug.LogError($"FindorAddHomeFactionByID: faction [{id}] was naively looked up and self-healed from factionInit MapPlan [{template.ID}] - it should be declared in a WorldPlan.initializeFactions instead.");
                WorldManager.Instantiate(template);
            }

            return newstuff;
        }
    }

    public Manageable FindOrAddFaction(string key, string value)
    {
        if (organizations.TryGetValue(key, out var target))
        {
            return target;
        }
        else
        {

            var newstuff = new Manageable(key);
            organizations.Add(key, newstuff);
            return newstuff;
        }

    }

    /// <summary>
    /// Find-or-add for the Manageable_World faction representing a WorldPlan itself - the only place one is
    /// ever constructed, so getting the faction always goes through its worldInit (WorldPlan) data. Every
    /// request for "the transit room of world X" should go through FindOrAddWorldFaction(X).MainExit
    /// (Map_Instance.CreateWorldTransitRoom builds it lazily) rather than reaching into Map_Instance directly.
    /// A save made before Manageable_World existed still has organizations[worldID] as a plain Manageable -
    /// Manageable_World's migration constructor logs an error and adopts its existing transit room in place.
    /// </summary>
    public Manageable FindOrAddWorldFaction(string worldID)
    {
        if (organizations.TryGetValue(worldID, out var target))
        {
            if (target is Manageable_World worldFaction) return worldFaction;

            var migrated = new Manageable_World(target);
            organizations[worldID] = migrated;
            return migrated;
        }

        var worldInit = scr_System_Serializer.current.GetByNameOrID_WorldPlan(worldID);
        if (worldInit == null) return null;

        var newFaction = new Manageable_World(worldInit);
        organizations.Add(worldID, newFaction);
        return newFaction;
    }

    /// <summary>
    /// Registers an already-constructed faction (e.g. a Manageable_WorkerPool) under its own ID. Returns the
    /// existing entry instead if that ID is already taken.
    /// </summary>
    public Manageable AddFaction(Manageable faction)
    {
        if (faction == null) return null;
        if (organizations.TryGetValue(faction.ID, out var existing)) return existing;
        organizations.Add(faction.ID, faction);
        return faction;
    }

    /// <summary>Load cleanup only (FactionLoadCleanup): takes an emptied, released faction out of the registry.</summary>
    public void RemoveFaction(Manageable faction)
    {
        if (faction == null) return;
        if (organizations.TryGetValue(faction.ID, out var registered) && registered == faction) organizations.Remove(faction.ID);
    }

    public Manageable FindorAddSubfactionByID(string id, Manageable prevOwner)
    {
        if (organizations.TryGetValue(id, out var target))
        {
            return target;
        }
        else
        {
            var template = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(id);

            var newstuff = new Manageable_Subfaction(id, prevOwner);
            // register before WorldManager.Instantiate below - it resolves its target faction via
            // FindorAddHomeFactionByID(id), which must find this subfaction already in place instead of
            // creating an unrelated plain home faction under the same key.
            organizations.Add(id, newstuff);

            if (template != null)
            {
                // floors is expected empty for a subfaction's MapPlan (its room arrives later via the host
                // floor's subfactionOwnerOverwrite) - this call only applies mainExit/sales/workHours/etc setup.
                WorldManager.Instantiate(template, id, true);
                return newstuff;
            }
            else
            {
                Debug.LogError($"FindorAddSubfactionByID: cannot find factionInit MapPlan [{id}]");
                return null;
            }

        }
    }

    public Manageable FindFactionByID(string id)
    {
        if (organizations.TryGetValue(id, out var target))
        {
            return target;
        }
        else return null;
    }

    /// <summary>
    /// Resolves every WorldPlan ID tracked by the current campaign back into its (always re-read, never saved) def.
    /// </summary>
    RecreationBoard recreationBoard = null;
    /// <summary>Posted recreation offers of this campaign (saved with it) - see RecreationBoard / RecreationUtility.</summary>
    public RecreationBoard RecreationBoard
    {
        get { if (recreationBoard == null) recreationBoard = new RecreationBoard(); return recreationBoard; }
    }

    RecreationGroupRegistry recreationGroups = null;
    [JsonIgnore] public bool ActivityLifecycleLoading { get; private set; }
    /// <summary>Recreation sessions (shared multi-character activities) of this campaign (saved with it) - see RecreationGroup.</summary>
    public RecreationGroupRegistry RecreationGroups
    {
        get { if (recreationGroups == null) recreationGroups = new RecreationGroupRegistry(); return recreationGroups; }
    }

    private PermissionGrantDatabase permissionGrants = new PermissionGrantDatabase();
    /// <summary>Explicit pair grants saved with this campaign, not shared relationship definitions.</summary>
    public PermissionGrantDatabase PermissionGrants { get { return permissionGrants; } }

    private QuestStateDatabase questStates = new QuestStateDatabase();
    /// <summary>Persisted quest refKey -> RefID target bindings (overrides themselves are runtime-only, rebuilt post-load).</summary>
    public QuestStateDatabase QuestStates { get { return questStates; } }

    public List<WorldPlan> GetLoadedWorldPlans()
    {
        var list = new List<WorldPlan>();
        foreach (var id in currentWorldPlanIDs)
        {
            var w = scr_System_Serializer.current.GetByNameOrID_WorldPlan(id);
            if (w != null) list.Add(w);
        }
        return list;
    }

    /// <summary>
    /// Every currently-loaded WorldPlan whose initializeFactions contains the given faction. A faction can belong
    /// to more than one world (e.g. a shared border faction), so this returns all matches, not just the first.
    /// </summary>
    public List<WorldPlan> FindWorldsContainingFaction(string factionID)
    {
        var list = new List<WorldPlan>();
        foreach (var w in GetLoadedWorldPlans())
        {
            if (w.initializeFactions.ContainsKey(factionID)) list.Add(w);
        }
        return list;
    }

    PendingInheritance pendingInheritance;

    internal void ApplyPendingInheritance(Character_Trainable actor)
    {
        if (pendingInheritance != null && pendingInheritance.TryConsume(actor, Index_referenceID) &&
            pendingInheritance.Count == 0) pendingInheritance = null;
    }

    protected Character_Trainable InstantiateCharacter(Character_Trainable c, Room_Instance room, int forceRefID = -1,
        Character_Body duelSource = null){

        if (c == null) return c;

        if (forceRefID > -1)
        {
            c = Register(c,forceRefID);
        }
        else
        {
            c = Register(c);
        }

        MoveCharacterTo(c, room, true);
        //Debug.LogError("Adding charaRef "+c.RefID +" to roomRef "+room.RefID);
        //Debug.Log("CampaignManager: Instantiate character baseID [" + c.baseID + "] with refID [" + c.RefID + "] registered to room ["+room.RefID+"]");

        InitializeStartingEquipment(c, duelSource);

        // the equips above can add stat modifiers that raise max values after
        // InitializeWithRefID's RestoreAll; fill statbars to their settled maxes
        c.RestoreAll();

        // meet the already-spawned characters this one's template presets a relationship with; characters
        // spawned later are met by WorldManager.MeetPresetRelationships at campaign start / load
        if (!c.isTemporaryActor) c.Relationships?.MeetPresetTargets();
        if (!CharacterGeneration.IsDeferred && !c.isTemporaryActor) ApplyPendingInheritance(c);
        return c;
    }


    static void InitializeStartingEquipment(Character_Trainable actor, Character_Body duelSource)
    {
        if (duelSource != null)
        {
            // Mount first. The body clone detaches every live item, including any resident's clothes.
            Character_Body.CreateDuelCopy(actor, duelSource);
            if (actor.BaseID?.StartsWith("era_duel_", StringComparison.Ordinal) != true &&
                actor.baseTemplateID?.StartsWith("era_duel_", StringComparison.Ordinal) != true) return;
        }
        Give(actor.Template.initialInventory);
        Give(actor.Template.overrideInventory);

        void Give(List<presetInventory> entries)
        {
            foreach (var p in entries)
            {
                if (duelSource != null && (!p.equipOnSpawn || !p.ID.StartsWith("clothing_", StringComparison.Ordinal))) continue;
                Item_Instance i = WorldManager.Instantiate(p.ID, p.nameOverwrite);
                if (i == null) continue;
                i.promptTags = p.promptTags;
                i.promptTags_overrideBase = p.promptTags_baseOverride;
                i.promptTags_slots = p.promptTags_slots;
                // Equip before adding so worn instances cannot merge with inventory stacks.
                if (p.equipOnSpawn && i.Comp_Equippable != null) actor.EquipItem(i.RefID, false);
                actor.Inventory.AddItem(i);
            }
        }
    }

    // Copy only character preset data. Live inventory, faction, relationship and job
    // references must never be shared by a practice participant and its source.
    public Character_Trainable CreatePracticeCopy(Character_Trainable source) => CreateDuelCopy(source, false);

    internal Character_Trainable CreateDuelCopy(Character_Trainable source, bool monster)
    {
        var settings = UtilityEX.SerializerSettings;
        var preset = JsonConvert.DeserializeObject<Character_SerializableTrainable>(
            JsonConvert.SerializeObject(source, settings), settings);
        if (!monster) preset.Portrait = null;
        var actor = JsonConvert.DeserializeObject<Character_Trainable>(
            JsonConvert.SerializeObject(preset, settings), settings);
        actor.baseTemplateID = source.baseTemplateID;
        actor.Template = JsonConvert.DeserializeObject<CharaTrainableTemplate>(
            JsonConvert.SerializeObject(source.Template, settings), settings);
        actor.Template.Appearance = source.Appearance;
        actor.isTemporaryActor = true;
        return InstantiateCharacter(actor, TemporaryRoom, duelSource: monster ? source.Body : null);
    }

    protected Character_Trainable GetCharaTemplate(string ID)
    {
        var genTemplate = scr_System_Serializer.current.MasterList.Character_Bases.GetGeneratorByID(ID);
        if (genTemplate != null)
        {
            return genTemplate.GenerateChara();
            // operate on template
            //return template
        }
        return scr_System_Serializer.current.index_Characters_Bases.GetChara(ID);
    }

    public Character_Trainable InstantiateCharacter_FromBaseID(string ID, Room_Instance room, int forceRefID = -1,
        string fallbackPoolID = null, bool temporaryActor = false)
    {
        //Debug.Log($"CampaignManager: Instantiate request for ID [{ID}]");
        Character_Trainable chara = GetCharaTemplate(ID);

        // A world spawn of a reserved base promotes the reserved character instead of creating a second one.
        // A generator may have picked the base: its unregistered new character is dropped.
        if (chara != null && !temporaryActor && forceRefID < 0 && room != null &&
            room.RefID != reserveRoomID && room.RefID != statisRoomID && room.RefID != tempRoomID)
        {
            var reserved = FindReservedByBaseID(chara.BaseID);
            if (reserved != null)
            {
                if (fallbackPoolID != null) reserved.fallbackPoolID = fallbackPoolID;
                ReleaseFromReserve(reserved, room);
                return reserved;
            }
        }

        if (chara != null && map.HasRoomWithRef(room.RefID))
        {
            if (fallbackPoolID != null) chara.fallbackPoolID = fallbackPoolID;
            if (temporaryActor) chara.isTemporaryActor = true;
            return InstantiateCharacter(chara, room, forceRefID);
        }
        else
        {
            string s = "InstantiateCharacter error";
            if (!map.HasRoomWithRef(room.RefID)) s += "\nmap has no ref with roomRef " + room.RefID;
            Debug.LogError(s);

        }
        return null;
    }

    public bool XrayMode { get
        {
            return debug_xray;
        } }

    [NonSerialized] public bool debug_xray = false;

    private bool debugMode = false;
    public bool DebugMode { get { return debugMode; } set { debugMode = value; } }

    protected int deterministicThreshold = 65;
    public int DeterministicThreshold { get { return deterministicThreshold; } }
    private bool deterministicRolls = true;
    public bool DeterministicRolls { get { return deterministicRolls; } set { deterministicRolls = value; } }

    [NonSerialized][JsonIgnore] public string QuickSaveFilePath = "";

    public scr_panel_COMmanager COMmanager;
    public void Unregister(Item_Instance i)
    {
        if (Index_ItemReferenceID.ContainsKey(i.RefID))
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Inventory) Debug.Log($"Item {i.DisplayName} unregistered " + i.RefID);
            Index_ItemReferenceID.Remove(i.RefID);
            deletedRefIDs.Add(i.UnregisterItem());
            // items held inside it (a filled condom's semen) go with it
            i.Comp_Contents?.UnregisterContents();
        }
    }

    public CombatManager Combat = new CombatManager();

    public bool isInCombat(int charaRef)
    {
        return Combat.isCharaInCombat(charaRef);
    }

    public void EndOngoingCombat(int charRef)
    {
        Combat.EndOngoingCombatWith(charRef);
    }

    public canvas_furniturePacking prefab_furniturePacking;
    public void QueueFurniturePacking(Room_Instance room)
    {
        canvas_furniturePacking cvs = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_furniturePacking.GetComponent<RectTransform>(), CanvasAnchor == null ? null : CanvasAnchor.PanelAnchor_AlwaysEnable).GetComponent<canvas_furniturePacking>();
        cvs.InitializeWithArgument(room);
    }

    public menu_combatSim prefab_Simulation;
    public void QueueCombatSimulation(Character_Trainable self, List<int> teammates)
    {

        EventInstance simEvent = new EventInstance(self, "CombatSimulation", "");

        List<Character_Trainable> team = new List<Character_Trainable>();
        simEvent.Targets.Add("teammates", team);
        foreach (var i in teammates) if (i != self.RefID) team.Add(scr_System_CampaignManager.current.FindInstanceByID(i));

        var teamWhole = new List<int>(teammates);
        teamWhole.Add(self.RefID);

        simEvent.FunctionCalls.Add("startCombat", new List<Action>() { () => StartCombatSimulation(teamWhole) });

        scr_UpdateHandler.current.EventHandler.StartEvent(simEvent, false);

    }
    protected void StartCombatSimulation(List<int> self, Action successCallback = null, Action failCallback = null)
    {
        // open up combat selection UI, and ui call startcombat proper
        menu_combatSim detail = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_Simulation.GetComponent<RectTransform>(), CanvasAnchor == null ? null : CanvasAnchor.PanelAnchor_AlwaysEnable).GetComponent<menu_combatSim>();
        detail.InitializeWithArgument(self, successCallback, failCallback);
    }


    public scr_menu_mealadditives prefab_Meals;

    public void QueueMealAdditive(Manageable f)
    {
        // open up combat selection UI, and ui call startcombat proper
        scr_menu_mealadditives detail = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_Meals.GetComponent<RectTransform>(), CanvasAnchor == null ? null : CanvasAnchor.PanelAnchor_AlwaysEnable).GetComponent<scr_menu_mealadditives>();
        detail.InitializeWithArgument(f);
    }


    public void StartCombat(TeamComposition teamA, TeamComposition teamB, string victoryEvID, string drawEvID, string defeatEvID, EventInstance source = null, bool forcePlayerInstance = false, bool newCombat = false, string fieldID = "")
    {
        Combat.StartCombat(teamA, teamB, victoryEvID, drawEvID, defeatEvID, source, forcePlayerInstance, newCombat, fieldID);
    }

    public menu_Trade prefab_FactionExchange;

    public void StartFactionExchange(I_IsJobGiver fa, I_IsJobGiver fb, bool allowChara, bool allowHostile, bool allowKill, bool allowTransfer, string rescueEventID)
    {
        //Combat.StartCombat(teamA, teamB, victoryEvID, drawEvID, defeatEvID, source, forcePlayerInstance);
        menu_Trade trade = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_FactionExchange.GetComponent<RectTransform>(), CanvasAnchor == null ? null : CanvasAnchor.PanelAnchor_AlwaysEnable).GetComponent<menu_Trade>();
        trade.InitializeWithArgument(fa, fb, allowChara, allowHostile, allowKill, allowTransfer, rescueEventID);
    }

    public scr_Menu_CardShop prefab_CardShop;
    public scr_Menu_CardWorkshop prefab_CardWorkshop;
    internal const string CardShopVenue = "jp_otaku_hobbyshop";
    private MistEra.Duels.CardPacks shopPacks;
    private MistEra.Duels.DeckCatalog shopCatalog;

    internal bool CanBrowseCardPacks(Character_Trainable clerk)
    {
        if (clerk == null || clerk == Player || clerk.CurrentRoom?.TemplateRoomID != "hobbyshop_floor" ||
            Player?.CurrentRoom != clerk.CurrentRoom || clerk.FactionManager.CurrentActiveParty != null ||
            clerk.Stats.isConsciousnessUnconscious) return false;
        var shop = clerk.FactionManager.CurrentlyActiveFaction;
        if (shop == null || shop.ID != CardShopVenue || shop.isPlayerFaction) return false;
        var shift = shop.GetActiveWorkModule(clerk, scr_System_Time.current.getCurrentTime().Hour);
        return shift != null && shift.workCommands.Contains("otaku_hobby_duty") &&
            clerk.CurrentRoom.HasFurniture_BaseID("furniture_otaku_hobby_counter") &&
            MistEra.Duels.DuelCatalog.Available && prefab_CardShop != null;
    }

    internal MistEra.Duels.CardPacks InstalledPacks(MistEra.Duels.DeckCatalog catalog)
    {
        if (shopPacks == null || !ReferenceEquals(catalog, shopCatalog))
        {
            shopPacks = MistEra.Duels.CardPacks.LoadInstalled();
            shopCatalog = catalog;
        }
        return shopPacks;
    }

    internal void OpenCardWorkshop(int selectedCardId, MistEra.Duels.DuelDecks.Draft draft, System.Action refresh,
        List<MistEra.Duels.DuelDecks.Entry> library, bool craftMissing, Action<CardsDB.CardInfo> addMerged = null)
    {
        if (this != current || Player == null || !scr_Menu_DuelCanvas.EnsureOcgLibrary()) return;
        var catalog = MistEra.Duels.DuelCatalog.Current;
        var packs = InstalledPacks(catalog);
        var root = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_CardWorkshop.GetComponent<RectTransform>(),
            CanvasAnchor == null ? null : CanvasAnchor.PanelAnchor_AlwaysEnable);
        root.gameObject.SetActive(true);
        root.GetComponent<scr_Menu_CardWorkshop>().Open(Player.CardCollection, packs, catalog, selectedCardId, draft, refresh, library, craftMissing, addMerged);
    }

    internal void OpenCardShop(Character_Trainable clerk)
    {
        // Deferred dialogue callbacks can run after a room or shift change.
        if (this != current || !CanBrowseCardPacks(clerk) || !scr_Menu_DuelCanvas.EnsureOcgLibrary()) return;
        var catalog = MistEra.Duels.DuelCatalog.Current;
        var packs = InstalledPacks(catalog);
        var root = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_CardShop.GetComponent<RectTransform>(),
            CanvasAnchor == null ? null : CanvasAnchor.PanelAnchor_AlwaysEnable);
        root.gameObject.SetActive(true);
        root.GetComponent<scr_Menu_CardShop>().InitializeShop(CardShopVenue, Player, packs, catalog, clerk);
    }

    public scr_Menu_RetailTrade prefab_RetailTrade;
    public void StartRetailExchange(Character_Trainable trader, Manageable sourceFactionDefault, Manageable targetFaction)
    {
        //Combat.StartCombat(teamA, teamB, victoryEvID, drawEvID, defeatEvID, source, forcePlayerInstance);
        scr_Menu_RetailTrade trade = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_RetailTrade.GetComponent<RectTransform>(), CanvasAnchor == null ? null : CanvasAnchor.PanelAnchor_AlwaysEnable).GetComponent<scr_Menu_RetailTrade>();
        trade.InitializeWithArgument(trader, sourceFactionDefault, targetFaction, null);
    }
}



public static class WorldManager
{

    public static Item_Instance Instantiate(ItemEntry entry)
    {
        return Instantiate(entry.itemID, entry.itemCountOverride ? "" : entry.itemNameOverwrite, entry.itemCount);
    }
    public static Item_Instance Instantiate(string parentID, string nameOverwrite = "", int innerCount = 1)
    {
        var baseItem = scr_System_Serializer.current.GetByNameOrID_Item_Base(parentID);
        if (baseItem == null)
        {
            if (!scr_System_CentralControl.current.isSafeMode) Debug.LogError($"worldmanager instantiate error cannot find baseitem {parentID}");
            return null;
        }
        Item_Instance i = new Item_Instance(parentID, nameOverwrite);
        i.SetCount(innerCount);
        scr_System_CampaignManager.current.Register(i);
        return i;
    }

    public static Item_Instance_Cum Instantiate(Character_Trainable owner, string nameOverwrite = "")
    {
        Item_Instance_Cum i = new Item_Instance_Cum(owner, nameOverwrite);
        scr_System_CampaignManager.current.Register(i);
        return i;
    }

    public static Item_Instance_Cum Instantiate (string raceid, string baseid, string templateid, string nameOverwrite = "")
    {
        Item_Instance_Cum i = new Item_Instance_Cum(raceid, baseid, templateid, nameOverwrite);
        scr_System_CampaignManager.current.Register(i);
        return i;
    }

    /// <summary>
    /// Instantiates every faction listed in a WorldPlan that isn't already present in the current campaign's faction registry
    /// (fresh campaign start: nothing exists yet, so everything gets instantiated; save-load reconciliation: only newly-added
    /// factions get instantiated). Existing factions receive only missing authored floors, without
    /// replaying their initialization. Auto-connects physical factions, while locationless organizations retain only world membership.
    /// </summary>
    public static Dictionary<int, Floor_Instance> InstantiateWorld(WorldPlan world, bool isPlayerInitWorld = false)
    {
        var allFloors = new Dictionary<int, Floor_Instance>();
        var factionsInWorld = new List<Manageable>();

        foreach (var kvp in world.initializeFactions)
        {
            var existing = scr_System_CampaignManager.current.FindFactionByID(kvp.Key);
            if (existing == null)
            {
                var mapPlan = scr_System_Serializer.current.GetByNameOrID_MapPlan(kvp.Value);
                if (mapPlan == null)
                {
                    Debug.LogError($"InstantiateWorld: cannot find MapPlan [{kvp.Value}] for faction [{kvp.Key}] in world [{world.worldID}]");
                    continue;
                }
                var fac = scr_System_CampaignManager.current.FindOrAddFaction(kvp.Key, kvp.Value);
                
                bool disablePlayerInit = !(isPlayerInitWorld && kvp.Key == world.playerInitLocationFaction);
                foreach (var kvpF in Instantiate(mapPlan, kvp.Key, disablePlayerInit))
                {
                    allFloors[kvpF.Key] = kvpF.Value;
                }
                existing = scr_System_CampaignManager.current.FindFactionByID(kvp.Key);
            }
            else
            {
                FactionFloorMigration.Reconcile(existing, scr_System_Serializer.current.GetByNameOrID_MapPlan(kvp.Value));
                RegisterRoomConnections(scr_System_Serializer.current.GetByNameOrID_MapPlan(kvp.Value), existing);
            }
            if (existing != null)
            {
                if (existing.IsLocationless) scr_System_CampaignManager.current.Map.RemoveFromFactionGraphs(existing.ID);
                else factionsInWorld.Add(existing);
            }
        }

        ConnectWorldFactions(world, factionsInWorld);

        // district homes: instantiated after the mesh so they never join it, then registered with their district
        InstantiateResidences(world, allFloors);

        // Generated homes are not initializeResidences entries. Restore their standalone attachments too.
        foreach (var faction in factionsInWorld)
            if (ResidenceUtility.GetSpec(faction) != null)
                ResidenceUtility.RestoreStandaloneResidenceAttachments(faction, false);

        return allFloors;
    }

    /// <summary>
    /// Map.factionGraphs is not saved: rebuilds the same-world full mesh from the WorldPlan alone. Used on load before
    /// anything paths; InstantiateWorld runs it again later for factions added to the data after the save.
    /// </summary>
    public static void ConnectWorldFactions(WorldPlan world)
    {
        var factionsInWorld = new List<Manageable>();
        foreach (var kvp in world.initializeFactions)
        {
            var faction = scr_System_CampaignManager.current.FindFactionByID(kvp.Key);
            if (faction != null && !faction.IsLocationless) factionsInWorld.Add(faction);
        }
        ConnectWorldFactions(world, factionsInWorld);
    }

    static void ConnectWorldFactions(WorldPlan world, List<Manageable> factionsInWorld)
    {
        // the world's own synthetic hub faction (Manageable_World) - see FindOrAddWorldFaction, the only
        // place one is ever constructed - is added to the same full-mesh below so it's reachable via Findpath
        // like any other member, letting a stuck traveler path out of its transit room like a world door. The
        // room itself is built lazily off MainExit (Map_Instance.CreateWorldTransitRoom) the first time
        // anything actually needs it, not forced here.
        factionsInWorld.Add(scr_System_CampaignManager.current.FindOrAddWorldFaction(world.worldID));

        // same-world factions are connected to each other automatically (full mesh)
        for (int i = 0; i < factionsInWorld.Count; i++)
        {
            for (int j = i + 1; j < factionsInWorld.Count; j++)
            {
                scr_System_CampaignManager.current.Map.ConnectFactions(factionsInWorld[i], factionsInWorld[j]);
            }
        }
    }

    /// <summary>
    /// WorldPlan.initializeResidences: instantiates each missing home from its own factionInit (an existing one only gets
    /// its missing authored floors, like a world faction), then registers it as a home of its district
    /// (ResidenceUtility.AdoptResidence - idempotent, also adopts homes of saves made before the move). The districts
    /// must already exist (world initializeFactions). See Docs/Locations/Plan_HouseholdsIntoDistricts.md.
    /// </summary>
    static void InstantiateResidences(WorldPlan world, Dictionary<int, Floor_Instance> allFloors)
    {
        if (world.initializeResidences == null) return;
        var campaign = scr_System_CampaignManager.current;
        foreach (var entry in world.initializeResidences)
        {
            if (entry == null || string.IsNullOrEmpty(entry.factionID)) continue;
            var mapPlan = scr_System_Serializer.current.GetByNameOrID_MapPlan(entry.MapPlanID);
            if (mapPlan == null)
            {
                Debug.LogError($"InstantiateResidences: cannot find MapPlan [{entry.MapPlanID}] for home [{entry.factionID}] in world [{world.worldID}]");
                continue;
            }
            var district = campaign.FindFactionByID(entry.districtID);
            if (district == null)
            {
                Debug.LogError($"InstantiateResidences: district [{entry.districtID}] of home [{entry.factionID}] not found in world [{world.worldID}]");
                continue;
            }

            var home = campaign.FindFactionByID(entry.factionID);
            if (home == null)
            {
                campaign.FindOrAddFaction(entry.factionID, entry.MapPlanID);
                foreach (var kvpF in Instantiate(mapPlan, entry.factionID, true)) allFloors[kvpF.Key] = kvpF.Value;
                home = campaign.FindFactionByID(entry.factionID);
            }
            else
            {
                FactionFloorMigration.Reconcile(home, mapPlan);
                RegisterRoomConnections(mapPlan, home);
            }
            if (home == null) continue;

            // the caller (Map.AddWorldTemplate) adds the floors to the map and rebuilds pathing afterwards
            ResidenceUtility.AdoptResidence(district, home, entry.templateID, false);
        }
    }

    /// <summary>Refresh deferred attachments without replaying faction initialization or mutating template endpoints.</summary>
    public static void RegisterRoomConnections(MapPlan plan, Manageable faction)
    {
        if (plan == null || faction == null || faction.mapPlanID != plan.ID || plan.isLocationless || plan.roomConnections == null) return;
        foreach (var connection in plan.roomConnections)
        {
            if (connection == null) continue;
            scr_System_CampaignManager.current.Map.RegisterRoomConnection(new MapPlan.RoomConnection
            {
                sourceFaction = string.IsNullOrEmpty(connection.sourceFaction) || connection.sourceFaction == plan.ID ? faction.ID : connection.sourceFaction,
                sourceFloor = connection.sourceFloor,
                sourceRoom = connection.sourceRoom,
                targetFaction = string.IsNullOrEmpty(connection.targetFaction) || connection.targetFaction == plan.ID ? faction.ID : connection.targetFaction,
                targetRoom = connection.targetRoom,
                cost = connection.cost
            });
        }
    }

    public static Dictionary<int, Floor_Instance> Instantiate(MapPlan map, string factionOverride = "", bool disablePlayerInit = false, bool disableCharaInstantiation = false)
    {
        Dictionary<int, Floor_Instance> list = new Dictionary<int, Floor_Instance>();
        var initialRefID = -1;
        var targetFaction = factionOverride != "" ? factionOverride : map.ID;

        for (int i = 0; !map.isLocationless && i < map.floors.Count; i++)
        {
            var fpi = map.floors[i];
            Floor_Instance fp = Instantiate( fpi,disablePlayerInit, disableCharaInstantiation);

            if (fp != null && fp.refID > 0)
            {
                list.Add(fp.refID, fp);

                if (initialRefID == -1) initialRefID = fp.refID;
                fp.RegisterMapTemplate(map.ID, initialRefID);
            }
            else
            {
#if UNITY_EDITOR
                Debug.LogError($"Instantiate MapPlan Error, Cannot find Floor {fpi.ID}");
#endif
                continue;
            }
        }

        // at this stage, all character should have been initialized
        if (targetFaction != "")
        {
            // get target faction
            Manageable org = scr_System_CampaignManager.current.FindorAddHomeFactionByID(targetFaction);

            // add floor to faction and set all chara in map as faction member and set private room ownership
            foreach (var f in list.Values)
            {
                org.AddToFaction(f, true, map.setPrivateRoomOwner, map.isRentingFloor, map.landlordFactionID);
            }

            if (!map.isLocationless && map.rooms != null)
                foreach (var definition in map.rooms)
                {
                    var templateFloor = definition == null || string.IsNullOrEmpty(definition.floorID)
                        ? null : scr_System_Serializer.current.GetByNameOrID_Floor_Base(definition.floorID);
                    var roomBase = templateFloor?.rooms?.Find(r => r != null && r.ID == definition.roomID);
                    if (roomBase == null)
                    {
                        Debug.LogError($"Instantiate MapPlan [{map.ID}]: standalone room [{definition?.floorID}/{definition?.roomID}] not found");
                        continue;
                    }
                    var room = new Room_Instance(templateFloor, roomBase) { isStandalone = true };
                    scr_System_CampaignManager.current.Register(room);
                    org.AddToFaction(room, true, map.setPrivateRoomOwner, map.isRentingFloor, map.landlordFactionID);
                }
            
            foreach (var ini in map.initializers)
            {
                switch (ini.initClass)
                {
                    case "campaign_init_productionOrder":
                        //Manageable f = FindorAddHomeFactionByID(ini.initArguments[0]);
                        ItemComponentTemplate_Craftable_Recipe r = Masterlist_Items.Instance.GetRecipeByID(ini.initArguments[1]);
                        Manageable.ProductionOrderType type = (Manageable.ProductionOrderType)Enum.Parse(typeof(Manageable.ProductionOrderType), ini.initArguments[2]);
                        if (int.TryParse(ini.initArguments[3], out int count)) org.AddProductionOrder(r, count, type);
                        break;
                    /*
                case "campaign_init_factionVisitor":
                    Manageable f = FindorAddHomeFactionByID(ini.initArguments[0]);
                    Manageable g = FindorAddHomeFactionByID(ini.initArguments[3]);
                    Room_Instance ri = f.ManagedRooms.Values.ToList().Find(x => x.Base.ID == ini.initArguments[1]);
                    if (ri == null) continue;
                    Character_Trainable c = InstantiateCharacter_FromBaseID(ini.initArguments[2], ri);
                    c.FactionManager.SetHomeFaction(g.ID);
                    c.FactionManager.SetTempHomeFaction(f.ID);
                    break;*/
                    case "campaign_init_factionInventory":
                        var f1 = org;
                        var f2 = scr_System_Serializer.current.GetByNameOrID_Item_Base(ini.initArguments[1]);
                        if (f1 != null && f2 != null && int.TryParse(ini.initArguments[3], out int f4))
                        {
                            //Debug.Log($"Instantiating inventory {f1.FactionDisplayName} {f2.DisplayName} {ini.initArguments[2]} {f4}");
                            f1.Inventory.AddItem(WorldManager.Instantiate(f2.id, ini.initArguments[2], f4));
                        }
                        else
                        {
                            Debug.LogError($"Error instantiating inventory, {(f1 == null ? ini.initArguments[0] + " missing" : "")} {(f2 == null ? ini.initArguments[1] + " missing" : "")}");
                        }
                        break;
                    default: break;
                }                
            }


            if (map.itemDistributions != null && map.itemDistributions.Count > 0)
                FactionGeneratorUtility.ApplyMapPlanItemDistributions(org, map);

            if (map.workHours != null && map.workHours.Count > 0) foreach (var i in map.workHours) org.InitWorkHours(i);

            if (map.managerBaseIDs != null && map.managerBaseIDs.Count > 0)
            {
                // player manager promotion moved to the standalone playerInit (WorldPlan.playerInit /
                // WorldManager.InitializePlayer) - this loop now only matches already-managed characters
                // (e.g. NPCs swept in above) by BaseID.
                foreach (string id in map.managerBaseIDs)
                {
                    foreach (var i in org.ManagedChara) if (i.BaseID == id) org.AddToFaction(i, FactionUtility.MemberType_Manager);
                }
            }

            if (map.memberTypeOverrideBaseIDs != null && map.memberTypeOverrideBaseIDs.Count > 0)
            {
                // Like the managerBaseIDs loop above, but targets an arbitrary MemberType instead of the
                // hardcoded built-in manager.
                foreach (var kvp in map.memberTypeOverrideBaseIDs)
                {
                    if (!FactionUtility.TryGetMemberType(kvp.Value, out var targetType)) continue;
                    foreach (var i in org.ManagedChara) if (i.BaseID == kvp.Key) org.AddToFaction(i, targetType);
                }
            }

            if (map.memberTypeOverrideBaseIDs_PlayerOnly != null && map.memberTypeOverrideBaseIDs_PlayerOnly.Count > 0)
            {
                // Overrides memberTypeOverrideBaseIDs' baseline for whichever listed baseID is actually
                // the current Player - see MapPlan.memberTypeOverrideBaseIDs_PlayerOnly for why this
                // can't just be done via playerInit's own guestStatus.
                var playerBaseID = scr_System_CampaignManager.current.Player != null ? scr_System_CampaignManager.current.Player.BaseID : "";
                if (!string.IsNullOrEmpty(playerBaseID) && map.memberTypeOverrideBaseIDs_PlayerOnly.TryGetValue(playerBaseID, out var playerTypeID) && FactionUtility.TryGetMemberType(playerTypeID, out var playerType))
                {
                    foreach (var i in org.ManagedChara) if (i.BaseID == playerBaseID) org.AddToFaction(i, playerType);
                }
            }

            // SET SLEEP HOURS
            org.SetActiveHours(map.activeHoursStart, map.activeHoursEnd);

            // set work hours
            foreach (var module in map.workModules)
            {
                org.AddJobPost(module);
            }

            if (!map.isLocationless && map.mainExit != null && map.mainExit.roomID != "")
            {
                org.SetMainExit(map.mainExit);
                org.EnsureMainExitWaitMarker();
            }

            // blank / own-template faction IDs resolve to the instantiated faction ID (a factionOverride instance must
            // not match the template's first instance - Map_Instance.ResolveFloorDoorExit)
            for (int i = 0; !map.isLocationless && i < map.floorDoors.Count; i++)
            {
                var fd = map.floorDoors[i];
                scr_System_CampaignManager.current.Map.RegisterFactionFloorDoor(new FloorDoor
                {
                    cost = fd.cost,
                    sourceFaction = string.IsNullOrEmpty(fd.sourceFaction) || fd.sourceFaction == map.ID ? targetFaction : fd.sourceFaction,
                    sourceFloor = fd.sourceFloor,
                    sourceExit = fd.sourceExit,
                    targetFaction = string.IsNullOrEmpty(fd.targetFaction) || fd.targetFaction == map.ID ? targetFaction : fd.targetFaction,
                    targetFloor = fd.targetFloor,
                    targetExit = fd.targetExit
                });
            }

            org.mapPlanID = map.ID;
            RegisterRoomConnections(map, org);
            org.hiddenOnWorldMap = !map.isPublic;
            org.RefreshSalesInventory(map);

            org.explorationKeywords = map.explorationKeywords;
            org.mealHours = map.mealHours;
            org.factionTags = map.factionTags;
            org.localeTags = map.localeTags;
        }

        return list;
    }

    public static Floor_Instance Instantiate(MapPlan.MapPlan_Floor floor, bool disablePlayerInit = false, bool disableCharaInstantiation = false)
    {
        Floor_Base fp = scr_System_Serializer.current.GetByNameOrID_Floor_Base(floor.ID);
        if (fp != null)
        {
            Floor_Instance f = new Floor_Instance(fp, floor.nameOverwrite);
            scr_System_CampaignManager.current.Register(f);
            // initialize with additional
            foreach (MapPlan.MapPlan_FloorInit init in floor.Additional)
            {
                Intialize(init, f, disablePlayerInit, disableCharaInstantiation);
            }

            return f;
        }
        else return null;
    }

    public static void Intialize(MapPlan.MapPlan_FloorInit init, Floor_Instance f, bool disablePlayerInit = false, bool disableCharaInstantiation = false)
    {
        switch (init.addClass)
        {
            case "map_init_playerLocation":
                if (disablePlayerInit) break;
                if (init.map_init_playerLocation != null && init.map_init_playerLocation.roomID != "")
                {
                    Room_Instance r = f.FindRoom(init.map_init_playerLocation.roomID);
                    if (r != null)
                    {
                        scr_System_CampaignManager.current.MoveAllCharaFromDebugToRoom(r);
                        // TODO
                    }
                    else
                    {
                        Debug.LogError("map_init_playerLocation, error room not found.");
                    }
                }
                else
                {
                    Debug.LogError("map_init_playerLocation, error reading room init config.");
                }

                break;
            case "map_init_roomNameOverwrite":
                if (init.arguments.Count >= 2)
                {
                    Room_Instance r = f.FindRoom(init.arguments[0]);
                    if (r != null)
                    {
                        r.displayNameOverwrite = init.arguments[1];
                    }
                }
                break;
            case "map_init_placeChara":
                if (!disableCharaInstantiation && init.map_init_placeChara != null && init.map_init_placeChara.roomID != "")
                {
                    Room_Instance r = f.FindRoom(init.map_init_placeChara.roomID);
                    if (r != null && init.map_init_placeChara.charaBaseID.Count > 0)
                    {
                        foreach (string s in init.map_init_placeChara.charaBaseID)
                        {
                            if (!init.map_init_placeChara.allowDuplicate)
                            {
                                // first find chara
                                var c = scr_System_CampaignManager.current.FindRefIDByBaseID(s);
                                if (c != null && c.Count > 0)
                                {
                                    var cc = scr_System_CampaignManager.current.FindInstanceByID(c[0]);
                                    if (cc != null)
                                    {
                                        scr_System_CampaignManager.current.MoveCharacterTo(cc, r, true);
                                        continue;
                                    }
                                }
                            }

                            scr_System_CampaignManager.current.InstantiateCharacter_FromBaseID(s, r);
                        }
                    }
                    else
                    {
#if UNITY_EDITOR
                        Debug.LogError("map_init_placeChara, error room not found.");
#endif
                    }
                }
                else
                {
                    Debug.LogError("map_init_placeChara, error reading chara init config.");
                }

                break;



            default: break;

        }
    }

    /// <summary>
    /// Resolves the Room_Instance a NPCInit.FactionInit points at, scoped to that specific faction's own
    /// managed floors/rooms (a Floor_Base ID can be reused by several factions via separate MapPlans, so a
    /// bare global floor-ID lookup would be ambiguous). Falls back to the faction's MainExit if no spawn
    /// room was specified. Returns null if the entry (or the faction/room it points at) cannot be resolved.
    /// </summary>
    static Room_Instance ResolveNPCInitRoom(NPCInit.FactionInit fi)
    {
        if (fi == null || string.IsNullOrEmpty(fi.factionID)) return null;
        var faction = scr_System_CampaignManager.current.FindFactionByID(fi.factionID);
        if (faction == null) return null;

        if (string.IsNullOrEmpty(fi.spawnRoomID)) return faction.MainExit;

        if (!string.IsNullOrEmpty(fi.spawnFloorID))
        {
            var floors = faction.ManagedFloors;
            for (int i = 0; i < floors.Count; i++)
                if (floors[i].floorPlanID == fi.spawnFloorID) return floors[i].FindRoom(fi.spawnRoomID);
            return null;
        }
        foreach (var room in faction.ManagedRooms.Values)
            if (room.Base != null && room.Base.ID == fi.spawnRoomID) return room;
        return null;
    }

    /// <summary>
    /// Picks a spawn room from an NPCInit's Homefaction > TempHomefaction > Workfactions (first one that
    /// resolves wins) - shared by InitializeNPC (new character) and InitializePlayer (existing Player).
    /// </summary>
    static Room_Instance ResolveNPCInitSpawnRoom(NPCInit init)
    {
        var spawnRoom = ResolveNPCInitRoom(init.Homefaction) ?? ResolveNPCInitRoom(init.TempHomefaction);
        if (spawnRoom != null) return spawnRoom;
        if (init.Workfactions != null)
            for (int i = 0; i < init.Workfactions.Count; i++)
            {
                spawnRoom = ResolveNPCInitRoom(init.Workfactions[i]);
                if (spawnRoom != null) return spawnRoom;
            }
        return null;
    }

    /// <summary>
    /// Applies an NPCInit's Home/TempHome/Work faction membership (work factions in list order, most
    /// important first) with each entry's guest status and optional room ownership, then its recreation
    /// memberships, onto an already-placed character - shared by InitializeNPC (new character) and InitializePlayer (existing Player).
    /// </summary>
    static void ApplyFactionAssignments(Character_Trainable chara, NPCInit init)
    {
        if (init.Homefaction != null && FactionUtility.TryGetMemberType(init.Homefaction.guestStatus, out var status1))
        {
            // FindorAdd, not FindFactionByID: a Homefaction/Workfaction entry may point at an abstract
            // bucket faction (e.g. "External") that no MapPlan ever instantiates, exactly like the old
            // campaign_init_factionVisitor pattern this replaces - it must exist before SetHomeFaction can
            // register guest status against it.
            scr_System_CampaignManager.current.FindorAddHomeFactionByID(init.Homefaction.factionID);
            // a prisoner placed by campaign init: no capture event, its default answer applied at once (a cell, or member
            // when none is free) - prisoners hold cells, never rooms (Docs/Prison/Plan_PrisonRework.md §3)
            chara.FactionManager.SetHomeFaction(init.Homefaction.factionID, status1, !status1.isPrisoner);
            if (status1.isPrisoner)
            {
                var preferredRoom = string.IsNullOrEmpty(init.Homefaction.spawnRoomID) ? null : ResolveNPCInitRoom(init.Homefaction);
                PrisonUtility.AutoResolveNewPrisoner(chara.FactionManager.Faction_Home, chara, preferredRoom);
            }
            else if (init.Homefaction.setRoomOwnership)
            {
                Room_Instance r = ResolveNPCInitRoom(init.Homefaction);
                if (r != null) chara.FactionManager.Faction_Home.AddRoomOwnership(chara.RefID, r.RefID);
            }
        }

        if (init.TempHomefaction != null && FactionUtility.TryGetMemberType(init.TempHomefaction.guestStatus, out var status))
        {
            scr_System_CampaignManager.current.FindorAddHomeFactionByID(init.TempHomefaction.factionID);
            chara.FactionManager.SetTempHomeFaction(init.TempHomefaction.factionID, status, !status.isPrisoner);
            if (status.isPrisoner)
            {
                var preferredRoom = string.IsNullOrEmpty(init.TempHomefaction.spawnRoomID) ? null : ResolveNPCInitRoom(init.TempHomefaction);
                PrisonUtility.AutoResolveNewPrisoner(chara.FactionManager.Faction_Home_Temporary, chara, preferredRoom);
            }
            else if (init.TempHomefaction.setRoomOwnership)
            {
                Room_Instance r = ResolveNPCInitRoom(init.TempHomefaction);
                if (r != null) chara.FactionManager.Faction_Home_Temporary.AddRoomOwnership(chara.RefID, r.RefID);
            }
        }

        if (init.Workfactions != null)
        {
            foreach (var w in init.Workfactions)
            {
                MemberType status2 = null;
                if (FactionUtility.TryGetMemberType(w.guestStatus, out status2))
                {
                    scr_System_CampaignManager.current.FindorAddHomeFactionByID(w.factionID);
                    // Optional dispatcher (e.g. a working member sent to study at a school) - left blank,
                    // AddWorkFaction leaves no tracked source and Character_Factions.
                    // GetWorkFactionSourceOrDefault falls back to the character's own home faction.
                    Manageable sourceFaction = string.IsNullOrEmpty(w.sourceFactionID) ? null
                        : scr_System_CampaignManager.current.FindFactionByID(w.sourceFactionID);
                    chara.FactionManager.AddWorkFaction(w.factionID, status2, true, sourceFaction);
                    if (w.setRoomOwnership)
                    {
                        Room_Instance r = ResolveNPCInitRoom(w);
                        Manageable workFaction = scr_System_CampaignManager.current.FindFactionByID(w.factionID);
                        if (r != null && workFaction != null) workFaction.AddRoomOwnership(chara.RefID, r.RefID);
                    }
                }

            }
        }

        if (init.Recreationfactions != null)
        {
            foreach (var rec in init.Recreationfactions)
            {
                if (rec == null || !FactionUtility.TryGetMemberType(rec.guestStatus, out var status3)) continue;
                scr_System_CampaignManager.current.FindorAddHomeFactionByID(rec.factionID);
                chara.FactionManager.AddRecreationFaction(rec.factionID, status3, true);
            }
        }
    }

    static bool ReconcileNPCInitAssignments(Character_Trainable chara, NPCInit init)
    {
        var campaign = scr_System_CampaignManager.current;
        var factions = chara?.FactionManager;
        if (factions == null || chara == campaign.Player) return false;

        bool Available(NPCInit.FactionInit assignment) => assignment == null
            || campaign.FindFactionByID(assignment.factionID) != null && FactionUtility.TryGetMemberType(assignment.guestStatus, out _);
        if (!Available(init.Homefaction) || !Available(init.TempHomefaction)) return false;
        if (init.Workfactions != null)
            for (int i = 0; i < init.Workfactions.Count; i++) if (!Available(init.Workfactions[i])) return false;
        if (init.Recreationfactions != null)
            for (int i = 0; i < init.Recreationfactions.Count; i++) if (!Available(init.Recreationfactions[i])) return false;

        void ReconcileHome(NPCInit.FactionInit assignment, bool temporary)
        {
            if (assignment == null || !FactionUtility.TryGetMemberType(assignment.guestStatus, out var status)) return;
            var home = campaign.FindFactionByID(assignment.factionID);
            if (home == null) return;
            var held = temporary ? factions.Faction_Home_Temporary : factions.Faction_Home;
            if (held != null && held != home) return;
            if (held == null)
            {
                if (temporary) factions.SetTempHomeFaction(home.ID, status, false);
                else factions.SetHomeFaction(home.ID, status, false);
            }
            if (!assignment.setRoomOwnership || home.OwnedRoomByChara.TryGetValue(chara.RefID, out var owned) && owned.Count > 0) return;
            var room = ResolveNPCInitRoom(assignment);
            if (room != null && !home.HasRoomOwners(room.RefID)) home.AddRoomOwnership(chara.RefID, room.RefID);
        }

        // Setup/load only: never teleport an existing actor or overwrite their household and employment choices.
        ReconcileHome(init.Homefaction, false);
        ReconcileHome(init.TempHomefaction, true);
        if (init.Workfactions != null && factions.WorkFactions.Count == 0)
            for (int i = 0; i < init.Workfactions.Count; i++)
            {
                var assignment = init.Workfactions[i];
                if (assignment == null || !FactionUtility.TryGetMemberType(assignment.guestStatus, out var status)) continue;
                var work = campaign.FindFactionByID(assignment.factionID);
                if (work == null || factions.HomeFactions.Contains(work) || factions.RecreationFactions.Contains(work)) continue;
                var source = string.IsNullOrEmpty(assignment.sourceFactionID) ? null : campaign.FindFactionByID(assignment.sourceFactionID);
                factions.AddWorkFaction(work.ID, status, false, source);
            }
        if (init.Recreationfactions == null) return true;
        for (int i = 0; i < init.Recreationfactions.Count; i++)
        {
            var assignment = init.Recreationfactions[i];
            if (assignment == null || !FactionUtility.TryGetMemberType(assignment.guestStatus, out var status)) continue;
            var band = campaign.FindFactionByID(assignment.factionID);
            if (band == null || factions.HomeFactions.Contains(band) || factions.WorkFactions.Contains(band)) continue;
            if (factions.RecreationFactions.Contains(band))
            {
                if (!MemberType.Matches(band.GetMemberType(chara), status.ID))
                    Debug.LogWarning($"NPCInit [{init.initID}]: preserving existing role at [{band.ID}] for [{chara.RefID}]");
                continue;
            }
            // Keep a role already recorded by the faction if only the supplementary-list entry was missing.
            var held = band.isManagedChara(chara.RefID) ? band.GetMemberType(chara) : status;
            factions.AddRecreationFaction(band.ID, held, false);
        }
        return true;
    }

    static void MigrateNPCInitHome(Character_Trainable chara, NPCInit.FactionInit assignment)
    {
        var campaign = scr_System_CampaignManager.current;
        var factions = chara?.FactionManager;
        if (factions == null || chara == campaign.Player || assignment == null || string.IsNullOrEmpty(assignment.migrateFromFactionID)) return;
        var previous = factions.Faction_Home;
        if (previous == null || previous.ID != assignment.migrateFromFactionID) return;
        var home = campaign.FindFactionByID(assignment.factionID);
        var destination = ResolveNPCInitRoom(assignment);
        if (home == null || destination == null || !FactionUtility.TryGetMemberType(assignment.guestStatus, out var declaredStatus)) return;

        var currentRoom = campaign.Map.FindRoomByChara(chara.RefID);
        bool leaveRetiredRooms = currentRoom == null || currentRoom.FactionOwner?.Faction == previous;
        bool employedHere = factions.WorkFactions.Contains(home);
        var status = home.isManagedChara(chara.RefID) ? home.GetMemberType(chara) : declaredStatus;
        factions.SetHomeFaction(home.ID, status, false);
        if (!employedHere && status.workModule != null) factions.SetWorkPaused(home, true);

        if (home.OwnedRoomByChara.TryGetValue(chara.RefID, out var existing) && existing.Count > 0)
            destination = campaign.Map.GetRoomByRef(existing[0]) ?? destination;
        else if (assignment.setRoomOwnership && destination.CanAssignBedOwnership)
        {
            int places = 0;
            for (int i = 0; i < destination.FurnitureCount; i++)
                if (destination.GetFurniture(i)?.JobGiver is Job_Furniture bed && bed.AssignsOwnership)
                {
                    // size 0 = no limit (int.MaxValue): saturate instead of overflowing
                    places = bed.Capacity >= int.MaxValue - places ? int.MaxValue : places + Math.Max(0, bed.Capacity);
                    if (places == int.MaxValue) break;
                }
            if (home.RoomOwners(destination.RefID).Count < places) home.AddRoomOwnership(chara.RefID, destination.RefID);
        }
        if (leaveRetiredRooms)
        {
            if (chara.CurrentJob?.ParentRoom?.FactionOwner?.Faction == previous) chara.ChangeCurrentJob(null);
            campaign.Map.MoveCharaTo(chara, destination, true);
        }
    }

    /// <summary>
    /// Spawns one NPCInit entry: resolves a spawn room, instantiates the character there, then applies
    /// Home/TempHome/Work faction membership. Must only run after every faction/map in the campaign has
    /// finished generating. An entry with actors spawns each listed actor with the entry's assignments and its own
    /// Homefaction guest status (NPCInit.ForActor); those spawned now share one ownership bed in the Homefaction room
    /// (setRoomOwnership) - Room_Instance.AssignSharedBed.
    /// </summary>
    public static void InitializeNPC(NPCInit init)
    {
        if (init == null || (string.IsNullOrEmpty(init.actorBaseID) && (init.actors == null || init.actors.Count == 0)))
        {
            Debug.LogError("InitializeNPC: init or actorBaseID missing.");
            return;
        }
        if (init.actors == null || init.actors.Count == 0)
        {
            InitializeNPC(init, init.actorBaseID);
            return;
        }

        List<int> spawned = null;
        for (int i = 0; i < init.actors.Count; i++)
        {
            var actor = init.actors[i];
            if (actor == null || string.IsNullOrEmpty(actor.actorBaseID)) continue;
            var chara = InitializeNPC(init.ForActor(actor), actor.actorBaseID);
            if (chara == null) continue;
            if (spawned == null) spawned = new List<int>();
            spawned.Add(chara.RefID);
        }
        // setup only: actors already present (save-load reconciliation) keep whatever bed they have now
        if (spawned != null && spawned.Count > 1 && init.Homefaction != null && init.Homefaction.setRoomOwnership)
            ResolveNPCInitRoom(init.Homefaction)?.AssignSharedBed(spawned);
    }

    /// <summary>One actor of an NPCInit entry. Returns the character spawned now, null if it already existed or failed.</summary>
    static Character_Trainable InitializeNPC(NPCInit init, string actorBaseID)
    {
        // Existing entries are untouched unless their content explicitly opts into filling missing assignments.
        var existingRefs = scr_System_CampaignManager.current.FindRefIDByBaseID(actorBaseID);
        if (existingRefs != null && existingRefs.Count > 0)
        {
            if (init.reconcileExistingAssignments)
            {
                if (string.IsNullOrEmpty(init.initID)) Debug.LogError("NPCInit: assignment reconciliation requires a stable initID");
                else if (existingRefs.Count == 1)
                {
                    var existing = scr_System_CampaignManager.current.FindInstanceByID(existingRefs[0]);
                    MigrateNPCInitHome(existing, init.Homefaction);
                    if (existing?.FactionManager != null && !existing.FactionManager.HasAppliedNpcAssignments(init.initID)
                        && ReconcileNPCInitAssignments(existing, init)) existing.FactionManager.MarkNpcAssignmentsApplied(init.initID);
                }
                else Debug.LogWarning($"NPCInit [{init.initID}]: ambiguous existing actors for [{actorBaseID}], assignments left unchanged");
            }
            return null;
        }

        Room_Instance spawnRoom = ResolveNPCInitSpawnRoom(init);
        if (spawnRoom == null)
        {
            Debug.LogError($"InitializeNPC [{init.initID}]: could not resolve a spawn room from Homefaction/TempHomefaction/Workfactions.");
            return null;
        }

        Character_Trainable chara = scr_System_CampaignManager.current.InstantiateCharacter_FromBaseID(actorBaseID, spawnRoom);
        if (chara == null)
        {
            Debug.LogError($"InitializeNPC [{init.initID}]: failed to instantiate actorBaseID [{actorBaseID}].");
            return null;
        }

        ApplyFactionAssignments(chara, init);
        if (init.reconcileExistingAssignments && !string.IsNullOrEmpty(init.initID)) chara.FactionManager.MarkNpcAssignmentsApplied(init.initID);
        return chara;
    }

    /// <summary>
    /// Runs every npcInit entry in a WorldPlan. InitializeNPC itself skips any actorBaseID that's already
    /// instantiated, so this is safe to call again on save-load reconciliation - only npcInit entries added
    /// to a world's JSON after the save was made actually spawn anyone. Opted-in entries can also fill missing assignments.
    /// </summary>
    public static void ProcessNPCInit(WorldPlan world)
    {
        if (world == null || world.npcInit == null) return;
        foreach (var init in world.npcInit) InitializeNPC(init);
    }

    /// <summary>
    /// One pass at campaign start / load, after every npcInit: each character meets the characters its own
    /// Template.initialRelationship names (RelationshipManager.MeetPresetTargets). Pairs already met are left
    /// untouched, so re-running on load only fills pairs that never met. The baseID index is built once here
    /// so each preset is a dictionary hit instead of a FindRefIDByBaseID walk.
    /// </summary>
    public static void MeetPresetRelationships(Dictionary<int, Character_Trainable> characters)
    {
        if (characters == null || characters.Count == 0) return;
        var campaign = scr_System_CampaignManager.current;
        var byBaseID = new Dictionary<string, List<Character_Trainable>>();
        foreach (var chara in characters.Values)
        {
            if (chara == null || string.IsNullOrEmpty(chara.BaseID) || campaign?.IsDuelActor(chara.RefID) == true) continue;
            if (!byBaseID.TryGetValue(chara.BaseID, out var list)) byBaseID[chara.BaseID] = list = new List<Character_Trainable>(1);
            list.Add(chara);
        }
        // MeetPresetTargets never adds characters, so iterating the dictionary while relationships are created is safe
        foreach (var chara in characters.Values)
            if (chara != null && campaign?.IsDuelActor(chara.RefID) != true) chara.Relationships?.MeetPresetTargets(byBaseID);
    }

    /// <summary>
    /// Player equivalent of InitializeNPC: resolves a spawn room from playerInit's Homefaction/
    /// TempHomefaction/Workfactions, moves the player there (instead of instantiating a new character),
    /// then applies the same Home/TempHome/Work faction membership. Skips once the player already has a
    /// home faction - covers both fresh-campaign re-entry and save-load reconciliation, since the player's
    /// placement/membership persists on the save exactly like any other assignment.
    /// </summary>
    public static void InitializePlayer(NPCInit init)
    {
        if (init == null) return;

        var player = scr_System_CampaignManager.current.Player;
        if (player.FactionManager.Faction_Home != null) return;

        Room_Instance spawnRoom = ResolveNPCInitSpawnRoom(init);
        if (spawnRoom == null)
        {
            Debug.LogError($"InitializePlayer [{init.initID}]: could not resolve a spawn room from Homefaction/TempHomefaction/Workfactions.");
            return;
        }

        scr_System_CampaignManager.current.MoveAllCharaFromDebugToRoom(spawnRoom);
        ApplyFactionAssignments(player, init);
    }

    /// <summary>
    /// Scans every given world for a playerInit and fires only the last non-null one found - only one
    /// world is meant to carry the campaign's playerInit, but if more than one loaded world happens to
    /// define one, the most-recently-loaded entry wins instead of all of them firing.
    /// </summary>
    public static void ProcessPlayerInit(IEnumerable<WorldPlan> worlds)
    {
        NPCInit lastValid = null;
        foreach (var world in worlds)
        {
            if (world != null && world.playerInit != null) lastValid = world.playerInit;
        }
        InitializePlayer(lastValid);
    }
}
