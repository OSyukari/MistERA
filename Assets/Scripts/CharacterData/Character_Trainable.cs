using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public enum EraMark { Pain, Pleasure, Submission, Resistance }

public enum Humanoid_GenderAppearance
{
    Male,
    Female,
    Ambiguous,
    Inhuman
}

public enum Character_BodyType
{
    Default,
    BHUNP,
    CBBE_3BA
}


[System.Serializable]
public class Character_Trainable : ScriptableObject, I_Disposable, I_CharaGen
{
    public bool isTemporaryActor = false;

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public int tentacleBirths;

    // Null is an ordinary character (including ordinary temporary actors). Zero is a clothed
    // monster with no active effects. The bits mirror the committed ERA event snapshot.
    const int DuelTimeStop = 1, DuelRestraint = 2, DuelMindControl = 4, DuelNaked = 8, DuelAroused = 16;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] int? duelStatus;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] string[] duelOutfitTags;

    [JsonIgnore] internal bool HasDuelPresentation => duelStatus.HasValue;
    [JsonIgnore] internal bool IsDuelNaked => (duelStatus.GetValueOrDefault() & DuelNaked) != 0;
    [JsonIgnore] internal bool IsDuelAroused => (duelStatus.GetValueOrDefault() & DuelAroused) != 0;
    [JsonIgnore] bool DuelTimeStopped => (duelStatus.GetValueOrDefault() & DuelTimeStop) != 0;

    public void SetDuelPresentation(int status, string[] outfitTags)
    {
        if (outfitTags != null && Array.IndexOf(outfitTags, "naked") >= 0) status |= DuelNaked;
        if (outfitTags != null && Array.IndexOf(outfitTags, "restrained") >= 0) status |= DuelRestraint;
        if (outfitTags != null && Array.IndexOf(outfitTags, "mindcontrolled") >= 0) status |= DuelMindControl;
        duelStatus = status;
        duelOutfitTags = outfitTags == null || outfitTags.Length == 0 ? null : outfitTags;
        if (IsDuelNaked && duelOutfitTags != null && Array.IndexOf(duelOutfitTags, "naked") < 0)
            duelOutfitTags = null;
        // An effect may also have changed the anatomy without advancing the campaign clock.
        InvalidateActorTags();
        Portrait?.InvalidateGeneratedAssetCache();
    }

    internal void AppendDuelOutfitTags(List<string> tags)
    {
        if (duelOutfitTags != null) tags.AddRange(duelOutfitTags);
        else if (IsDuelNaked) tags.Add("naked");
    }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    private MistEra.Duels.CardInstance playerMonster;
    [JsonIgnore] public MistEra.Duels.CardOverrides PlayerCardOverrides =>
        (playerMonster ??= new MistEra.Duels.CardInstance(MistEra.Duels.DeckCatalog.PlayerCardId))
            .overrides ??= new MistEra.Duels.CardOverrides();
    [JsonIgnore] internal MistEra.Duels.CardOverrides SavedCardOverrides => playerMonster?.overrides;

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    private MistEra.Duels.CardCollection cardCollection;
    [JsonIgnore] public MistEra.Duels.CardCollection CardCollection =>
        cardCollection ??= new MistEra.Duels.CardCollection();
    [JsonIgnore] internal MistEra.Duels.CardCollection ExistingCardCollection => cardCollection;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] internal int? SpiritOwnerRef;

    /// <summary>
    /// ID of the Manageable_WorkerPool this character is a fallback worker of, or empty for ordinary
    /// characters. Cleared automatically once they stop being a member of that pool (e.g. recruited).
    /// </summary>
    public string fallbackPoolID = "";

    /// <summary>
    /// Dormant characters get no per-minute ticks and UpdateAllCharaJob skips them; hour/day ticks keep
    /// running. The skipped per-minute state (statuses, cooldowns, digestion, memories) is caught up in one
    /// go by EndDormantState on waking. Only used for fallback workers parked in their pool room - see
    /// SetDormant and FallbackWorkerManager.
    /// </summary>
    [JsonProperty] protected bool isDormant = false;
    [JsonIgnore] public bool IsDormant { get { return isDormant; } }

    /// <summary>Game time SetDormant(true) was called; default (old saves) = no catch-up on waking.</summary>
    [JsonProperty] protected DateTime dormantSince = default;

    public void SetDormant(bool dormant)
    {
        if (isDormant == dormant) return;
        if (dormant)
        {
            ChangeCurrentJob(null);
            // flush this round's buffers now - PreUpdateTime/PostUpdateTime won't run again until waking
            Relationships.FinalizeAttitudeRound();
            Relationships.ClearLastInteractedRelationships();
            Relationships.ClearEPCache();
            Body.ClearLastInteractedRefs();
            Skills.FinalizeExperience();
            RemoveObservers_Minute();
            // fallback workers: drop every memory that would expire anyway, so parked workers stay small in saves
            if (fallbackPoolID != "") Memory.ClearExpiring();
            dormantSince = scr_System_Time.current.getCurrentTime();
            isDormant = true;
        }
        else
        {
            isDormant = false;
            int minutes = dormantSince == default ? 0 : (int)(scr_System_Time.current.getCurrentTime() - dormantSince).TotalMinutes;
            dormantSince = default;
            EndDormantState(minutes);
            ReEstablishObservers_Minute();
            // they didn't eat or sleep while parked - come back rested/fed
            RestoreAll();
        }
    }

    /// <summary>
    /// Catch up, in one go, the per-minute updates a dormant character skipped - mainly so time-limited data
    /// (statuses, cooldowns, stomach contents, memories) expires as if they had been ticking all along.
    /// </summary>
    protected void EndDormantState(int minutes)
    {
        if (minutes <= 0) return;
        Stats.PreUpdateTimeTick(minutes);
        var span = TimeSpan.FromMinutes(minutes);
        Stats.UpdateTimeMinute(span, span);
        Relationships.RefreshMinutes(minutes);
        Body.UpdateTimeMinute(span);
        Memory.Tick(minutes);
        Memory.DailyClear();
    }


    [JsonProperty]
    protected int furnitureLockJobRef = -1;

    [JsonIgnore] public int FurnitureLockRef { get { return furnitureLockJobRef; } }

    Job_Furniture furnitureLockJobCache = null;
    [JsonIgnore] protected Job_Furniture furniturLockJob
    {
        get
        {
            if (furnitureLockJobCache == null && furnitureLockJobRef != -1) furnitureLockJobCache = scr_System_CampaignManager.current.FindJobInstanceByID(furnitureLockJobRef) as Job_Furniture;
            return furnitureLockJobCache;
        }
    }
    /// <summary>
    /// Furniture whose soft container (occupancy) holds this character - lying in a bed, inside a divider. Not job
    /// registration. Written only by FurnitureOccupancyUtility. Docs/Furniture/Plan_FurnitureOccupancy.md
    /// </summary>
    [JsonProperty] protected int furnitureLocationRef = -1;
    Job_Furniture furnitureLocationCache = null;

    [JsonIgnore] public int FurnitureLocationRef { get { return FurnitureLocation == null ? -1 : furnitureLocationRef; } }
    /// <summary> stored ref without the self-heal check (FurnitureOccupancyUtility.PruneStale) </summary>
    [JsonIgnore] internal int FurnitureLocationRefRaw { get { return furnitureLocationRef; } }

    /// <summary> self-heals: a location whose job is gone or no longer lists this character is dropped </summary>
    [JsonIgnore] public Job_Furniture FurnitureLocation
    {
        get
        {
            if (furnitureLocationRef < 0) return null;
            if (furnitureLocationCache == null)
                furnitureLocationCache = scr_System_CampaignManager.current.FindJobInstanceByID(furnitureLocationRef) as Job_Furniture;
            if (furnitureLocationCache == null || !furnitureLocationCache.HasOccupant(RefID))
            {
                furnitureLocationCache = null;
                furnitureLocationRef = -1;
            }
            return furnitureLocationCache;
        }
    }

    /// <summary> the space this character is in: the divider's RefID when inside one, -1 = the room's open area </summary>
    /// <summary> carried (携带): wherever the player carrying them is </summary>
    [JsonIgnore] public int ScopeRef { get
        {
            var campaign = scr_System_CampaignManager.current;
            if (RefID != 0 && campaign != null && FurnitureOccupancyUtility.IsCarriedRef(RefID)) return campaign.Player.ScopeRef;
            var f = FurnitureLocation;
            return f != null && f.IsDivider ? f.RefID : -1;
        } }
    [JsonIgnore] public bool IsInBlockingDivider { get
        {
            int scope = ScopeRef;
            if (scope < 0) return false;
            var f = scr_System_CampaignManager.current.FindJobInstanceByID(scope) as Job_Furniture;
            return f != null && f.BlocksVisibility;
        } }

    // ---- carrying (携带 / 安放) - the carrier holds the carried. Docs/Furniture/Plan_FurnitureOccupancy.md §3 ----
    // Separate from teammates (Party): the carried is no party member and has no Job_FollowPlayer. Moved along with
    // the carrier (scr_System_CampaignManager.MoveCharacterTo), set down on a bed / sofa or standing (安放), or where the
    // carrier is when one of them can no longer go on (CheckConsciousness). Only the player carries for now
    // (FurnitureOccupancyUtility.IsCarriedRef reads the player).

    [JsonProperty] protected int carriedRefID = -1;
    [JsonIgnore] public int CarriedRefID { get { return carriedRefID; } }
    [JsonIgnore] public bool IsCarrying { get { return carriedRefID >= 0; } }
    [JsonIgnore] public Character_Trainable Carried { get { return carriedRefID < 0 ? null : scr_System_CampaignManager.current.FindInstanceByID(carriedRefID); } }

    /// <summary> picks c up: out of any bed / sofa, job dropped; a teammate picked up stops being one (never both) </summary>
    public void Carry(Character_Trainable c)
    {
        if (c == null || c == this) return;
        var campaign = scr_System_CampaignManager.current;
        if (campaign.party.HasMember(c.RefID)) campaign.party.RemoveFromParty(c);
        // no bed / sofa reference left on either side (the carried is in the carrier's arms)
        FurnitureOccupancyUtility.ReleaseForCarry(c);
        c.ChangeCurrentJob(null);
        carriedRefID = c.RefID;
        c.InvalidateActorTags();   // "carried" actor tag
        campaign.NotifyUpdate();
    }

    /// <summary> stops carrying (put down / set down / moved away by something else) </summary>
    public void ClearCarried()
    {
        if (carriedRefID < 0) return;
        var carried = Carried;
        carriedRefID = -1;
        carried?.InvalidateActorTags();   // "carried" actor tag
        scr_System_CampaignManager.current.NotifyUpdate();
    }

    /// <summary>
    /// The carried is set down where the carrier is (no furniture): one of them can no longer go on.
    /// textKey gets $player$ (the carrier) / $name$ (the carried).
    /// </summary>
    public void SetDownCarried(string textKey)
    {
        var carried = Carried;
        ClearCarried();
        if (carried == null) return;
        var text = LocalizeDictionary.QueryThenParse(textKey).Replace("$player$", FirstName).Replace("$name$", carried.FirstName);
        scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog(-1, text));
    }

    /// <summary> FurnitureOccupancyUtility only </summary>
    internal void SetFurnitureLocation(Job_Furniture job)
    {
        furnitureLocationCache = job;
        furnitureLocationRef = job == null ? -1 : job.RefID;
        _cachedJobDescription = string.Empty;
    }

    [JsonIgnore] public Job_Furniture.JobContainer_Chara Jail
    {
        get
        {
            if (this.furniturLockJob == null) return null;
            var v = this.furniturLockJob.Container as Job_Furniture.JobContainer_Chara;
            return v;
        }
    }

    protected FurnitureInstance furnitureLockInstance
    {
        get
        {
            if (furniturLockJob == null) return null;
            return furniturLockJob.ParentInstance;
        }
    }


    Room_Instance _currentRoom = null;
    bool cached_currentroom = false;
    [JsonIgnore] public Room_Instance CurrentRoom { get
        {
            if (_currentRoom == null && !cached_currentroom)
            {
                var map = scr_System_CampaignManager.current?.Map;
                if (map == null || this.RefID < 0) return null;
                _currentRoom = map.FindRoomByChara(this.RefID);
                cached_currentroom = true;
            }
            return _currentRoom;
        } }



    [JsonIgnore] public bool Climaxing { get { return Stats.Climaxing != null && Stats.Climaxing.Severity >= 1; } }
    [JsonIgnore] public bool ClimaxedThisRound => Body.ClimaxStartedThisRound && !isTimeStopped;

    /// <summary>
    /// Return true if character is locked inside a furniture
    /// </summary>
    [JsonIgnore] public bool isRestrained { get { 
            return (duelStatus.GetValueOrDefault() & DuelRestraint) != 0 || furnitureLockInstance != null;
        } }
    [JsonIgnore]
    public bool isImprisoned
    {
        get
        {
            var party = FactionManager.CurrentActiveParty;
            if (party != null && party.isPrisoner(this.RefID)) return true;

            var locale = FactionManager.CurrentLocaleFaction;
            return locale != null && locale.GetMemberType(this).isPrisoner;
        }
    }

    /// <summary>
    /// Whether this character agrees to share their private room with the given full set of other
    /// occupants (the resulting roommate group, excluding themselves). Requirement is lower when the
    /// home faction has no other empty private room to fall back to - same gender needs at least
    /// intimacy_medium (or intimacy_low when there's no empty room to instead move into); different
    /// <summary>
    /// Whether this character agrees to share a room with others in faction/room:
    /// - Enough separate beds in the room for everyone -> agrees.
    /// - No other empty assignable room in the faction -> forced to share (agrees).
    /// - Otherwise (would have to share a bed while another room is available) -> requires permanent permission_share_bed.
    /// </summary>
    public bool WouldAgreeToShareRoom(List<Character_Trainable> others, Manageable faction = null, Room_Instance room = null)
    {
        if (others == null || others.Count == 0) return true;
        if (room != null && room.CountOwnershipBeds() >= others.Count + 1) return true;

        var checkFaction = faction ?? this.FactionManager?.Faction_Home;
        if (checkFaction != null && !checkFaction.HasEmptyAssignableRoom(room != null ? room.RefID : -1))
            return true;

        foreach (var other in others)
        {
            if (other == null || other == this) continue;
            if (!PermissionService.HasPermanentShareBed(this, other)) return false;
        }
        return true;
    }

    [JsonIgnore]
    public bool cannotRefuse
    {
        get
        {
            if ((duelStatus.GetValueOrDefault() & DuelMindControl) != 0) return true;
            if (CurrentJob != null && CurrentJob is Job_Sex_Group && (CurrentJob as Job_Sex_Group).isActorGettingRaped(this.RefID)) return true;
            return false;
        }
    }
    [JsonIgnore] public bool canMove { get { return canMoveIgnoringTimestop && !isTimeStopped; } }
    /// <summary> canMove without the time stop check: conscious, not restrained, not Immobilized. Being a prisoner does not
    /// stop movement - their searches are confined instead (PrisonArea, Docs/Prison/Plan_PrisonRework.md §7) </summary>
    [JsonIgnore] public bool canMoveIgnoringTimestop { get { return (Stats == null || !Stats.isConsciousnessUnconscious) && !isRestrained && !Stats.hasStatusEXTag(StatsUtility.Stat_Tag_Immobilized) && !Stats.hasStatusTag(StatsUtility.Stat_Tag_Immobilized); } }
    [JsonIgnore] public bool canLeave { get { return canMove && (CurrentJob == null || CurrentJob.CanBeInterrupted); } }
    [JsonIgnore] public Manageable.HourlySchedule currentHourSchedule { get {
            return GetJobPost(scr_System_Time.current.getCurrentTime().Hour);
            //return jobpost == null ? null : jobpost.getRandCOM; 
        } }




    /// <summary>
    /// If self is player, check all packages in job and find if has active <br/>
    /// For NPC, since their AI is limited to work on job only when schedules says so, use schedule and match currentjob commands;
    /// </summary>
    [JsonIgnore] public bool isWorkingOnJob { get
        {
            if (this ==  scr_System_CampaignManager.current.Player)
            {
                return CurrentJob != null && CurrentJob.GetExistingPackages(this, false, false, false).FindAll(x => x.ComTags.Contains("job")).Count > 0;
            }
            else
            {
                var allcoms = CurrentJob == null ? new List<COM>() : CurrentJob.allusableCOMs;
                var schedule = currentHourSchedule;
                var scheduleCOMs = schedule == null ? new List<COM>() : schedule.COMs;
                return scheduleCOMs.Count > 0 && allcoms.Count > 0 && Utility.ListContainsLoose(scheduleCOMs, allcoms);
            }
        } }

    public void LockFurnitureJob(Job_Furniture i)
    {
        //Debug.Log("LockFurnitureJob [" + FirstName + "] in [" + i.ParentInstance.DisplayName + "]");
        furnitureLockJobCache = i;
        furnitureLockJobRef = i.RefID;
        InvalidateActorTags();   // "restrained" actor tag
        scr_System_CampaignManager.current.party.RemoveFromParty(this);
        //ChangeCurrentJob(i);
    }

    public void UnlockFurnitureJob()
    {
        furnitureLockJobCache = null ;
        furnitureLockJobRef = -1;
        InvalidateActorTags();   // "restrained" actor tag
        ChangeCurrentJob(null);

    }

    // owned items. worn items stay in here, the body slots only mark them worn
    //public List<int> inventory_ref = new List<int>();
    public CharacterInventory Inventory = new CharacterInventory();
    /// <summary> false only in saves made before worn items stayed in the inventory (migrated on load) </summary>
    [JsonProperty] bool equipInInventory = false;

    [JsonProperty] Character_Wardrobe wardrobe = null;
    /// <summary> outfits per schedule (faction membertype / activity) - see Character_Wardrobe </summary>
    [JsonIgnore] public Character_Wardrobe Wardrobe { get { return wardrobe; } }



    [JsonIgnore] public bool CanActInTimeStop { get { return this.RefID == 0; } }
    public bool MovedInTimeStop = false;
    // An action may be observed after global time resumes. T.S.P. belongs to this body alone.
    internal bool IsTimeStoppedDuring(bool worldStopped) => DuelTimeStopped || (worldStopped && !CanActInTimeStop);
    [JsonIgnore] public bool isTimeStopped => IsTimeStoppedDuring(scr_System_Time.current?.TimeStopStrict == true);
    [JsonIgnore] public bool isTimeStoppedLoose => IsTimeStoppedDuring(scr_System_Time.current?.TimeStop == true);

    /// <summary>
    /// This field is empty in chara data, if chara data is re-deserealized then this field need to be manually copied
    /// </summary>
    [JsonProperty] protected string baseID = "";
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public List<string> campaignRoleTags;
    [JsonIgnore] public string BaseID { get { return baseID; } set {

            if (this.baseTemplateID == "") this.baseTemplateID = this.baseID;
            this.baseID = value; } }
    [JsonProperty] protected int referenceID = -1;
    [JsonIgnore] public int RefID { get { return referenceID; } }

    public event Action<Room_Instance> OnMoveToRoom;
    public void NotifyMoveToRoom(Room_Instance r)
    {
        this._currentRoom = r;
        OnMoveToRoom?.Invoke(r);
    }

    public void InitializeWithRefID(int refID)
    {
        actorTagCache = null;
        this.referenceID = refID;

        if (Template == null)
        {
            Debug.LogError("Error template null!");
        }
        this.Appearance = Template.Appearance;
        // set before the body is built: womb registration quickstarts the repro cycle off Age/isDefaultAge
        this.age = (Template as CharaTrainableTemplate)?.Age;

        //Debug.Log("Setting Appearance to " + this.Appearance);

        this.Inventory.ReEstablishParent(this);
        this.equipInInventory = true;
        if (this.wardrobe == null) this.wardrobe = new Character_Wardrobe();
        this.wardrobe.ReEstablishParent(this);

        if (this.Body == null) Body = new Character_Body(this);
        else Body.ReEstablishParent(this);

        this.Body.Height = Template.Height;
        this.Body.Weight = Template.Weight;

        this.Memory = new MemoryManager(this);
        this.Stats.InitializeWithID(this, Template.stat_STR, Template.stat_CON, Template.stat_PSY, Template.stat_WIL);

        Body.AddMissing();
        //this.sexLogManager = new SexLogManager(refID);
        ReEstablishObservers();
        RestoreAll(true);

        this.interactionJobPointer = new Job_CharaCOM(refID);
        this.interactionJobRef = scr_System_CampaignManager.current.Register(InteractionJob);

        this.Relationships = new RelationshipManager(this);
        this.PortraitManager.RebuildInternal(this);


        // Apply experience initializers declared in the template hierarchy.
        // Parent initializers are prepended (run first), then child's own.
        List<string> expInits = new List<string>();
        var rolled = ExpInitPipeline.Roll(this, expInits);
        ExpInitPipeline.CreatePlugStates(this, rolled);

        Debug.Log($"Character {FirstName} spawned, expinits {expInits.Count}:\n{String.Join("\n", expInits)}");

        if (CharacterGeneration.IsDeferred)
        {
            CharacterGeneration.StoreRolled(this.referenceID, rolled);
            return;
        }

        ExpInitPipeline.Execute(this, rolled);
        Skills.UpdateAllSkills(null);

        // fill statbars against the final maxes: exp inits and skill updates above can add
        // modifiers that change max values after the earlier RestoreAll
        RestoreAll();
    }

    [JsonProperty] List<ExpPlugState> expPlugs = null;
    public bool ShouldSerializeexpPlugs() { return expPlugs != null && expPlugs.Count > 0; }
    [JsonIgnore] public List<ExpPlugState> ExpPlugs { get { return expPlugs; } }

    [JsonProperty] List<ExpInitRecordNode> expInitHistory = null;
    public bool ShouldSerializeexpInitHistory() { return expInitHistory != null && expInitHistory.Count > 0; }
    [JsonIgnore] public List<ExpInitRecordNode> ExpInitHistory { get { return expInitHistory; } }

    public void AddExpInitRecord(ExpInitRecordNode node)
    {
        if (node == null || string.IsNullOrEmpty(node.id)) return;
        if (expInitHistory == null) expInitHistory = new List<ExpInitRecordNode>();
        expInitHistory.Add(node);
    }

    public void AddExpPlug(ExpPlugState plug)
    {
        if (plug == null) return;
        if (expPlugs == null) expPlugs = new List<ExpPlugState>();
        expPlugs.Add(plug);
    }

    public bool IsBoundToPlugPartner(int partnerRef)
    {
        if (expPlugs == null || partnerRef < 0) return false;
        for (int i = 0; i < expPlugs.Count; i++)
            if (expPlugs[i] != null && expPlugs[i].boundRef == partnerRef) return true;
        return false;
    }

    [JsonProperty] protected SkillManager _Skills = null;
    // Reconnected by the active roster on use, after load has reparented local managers.
    [NonSerialized, JsonIgnore] internal Character_Trainable DuelIdentity;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] internal int? DuelSourceRef;
    [JsonIgnore] internal Character_Trainable SocialIdentity => DuelIdentity ?? this;
    [JsonIgnore] public SkillManager Skills{
        get
        {
            if (DuelIdentity is Character_Trainable identity) return identity.Skills;
            if (_Skills == null) _Skills = new SkillManager(this); 
            return _Skills;
        }
    }

    [JsonIgnore]
    public bool canFight
    {
        get
        {
            return this.canAct && (this.Stats.HP == null || this.Stats.HP.Value > 0);
        }
    }
    [JsonIgnore] public bool canAct
    {
        get
        {
            return (this.Stats == null || !this.Stats.isConsciousnessUnconscious) && !isTimeStopped;
        }
    }
    [JsonIgnore]
    public bool canActInResume
    {
        get
        {
            return !isTimeStopped && !this.Stats.isConsciousnessUnconscious;
        }
    }
    public bool hasStatKeyword(string statKeyword)
    {
        if (statKeyword == "") return true;
        // plain loops: hot (StatsManager.Mood, willingness checks) - a captured lambda allocated per call
        var templates = this.RaceTemplates;
        if (this.Race.removeStatsKeyword.Contains(statKeyword)) return false;
        for (int i = 0; i < templates.Count; i++)
            if (templates[i].removeStatsKeyword.Contains(statKeyword)) return false;

        // check race prop
        if (this.Race.addStatsKeyword.Contains(statKeyword)) return true;
        for (int i = 0; i < templates.Count; i++)
            if (templates[i].addStatsKeyword.Contains(statKeyword)) return true;

        return false;
    }

    protected bool queuedWakeup = false;
    [NonSerialized] WakeupRequest pendingNaturalWake;
    [NonSerialized] bool wakeupInProgress;

    private void PreUpdateTime()
    {
        if (!isTimeStoppedLoose && pendingNaturalWake == null && !wakeupInProgress)
        {
            queuedWakeup = false;
        }
        this._cachedJobDescription = string.Empty;
        // normally a no-op (settled in PostUpdateTimeFinalize); catches APs resolved outside any update
        Relationships.FinalizeAttitudeRound();
        Body.ClearLastInteractedRefs();
        Relationships.ClearLastInteractedRelationships();
        this.Stats.PreUpdateTimeTick();
        this.PortraitManager.ClearHandlerCache();
    }

    public bool CompareStatValue(string statID, LogicalOperand operand, string value)
    {
        switch (statID)
        {
            case "hasPenisPiercing":
                return false;
            case "canAct":
                return Utility.CompareValue(canAct, operand, value);
            case "isInEstrus":  // check chara status depending on menstruation cycle, or if chara is drugged
                //Debug.Log(FirstName + " Comparevalue isInEstrus [" + false + "] [" + operand + "] [" + value + "]");
                return Utility.CompareValue(ReproCycle != null && ReproCycle.isEstrus, operand, value);
            case "climaxed":
                return Utility.CompareValue(ClimaxedThisRound, operand, value);
            case "currentClimaxCount": // check chara consecutive climax count. how ? 
                //Debug.LogError("Checking ConsecutiveClimaxCount on " + FirstName + " value is " + this.Status.ConsecutiveClimaxCount);
                //Debug.Log(FirstName + " Comparevalue currentClimaxCount [" + this.Stats.ConsecutiveClimaxCount + "] [" + operand + "] [" + value + "]");
                if (int.TryParse(value, out int cliamxCount))
                {
                    return Utility.CompareValue(this.Stats.ConsecutiveClimaxCount, operand, cliamxCount); ;
                }
                else
                {
                    Debug.LogError($"failed to parse currentClimaxCount target value {value}");
                    return false;
                }
            case "isUnconscious": // check chara sleeping or unconscious
                //Debug.Log(FirstName + " Comparevalue isUnconscious [" + this.Stats.isConsciousnessUnconscious + "] [" + operand + "] [" + value + "]");
                return Utility.CompareValue(this.Stats.isConsciousnessUnconscious, operand, value);
            case "isTimestopped": // check if chara can act in timestop and if currently timestopped
               // bool isTimestopped = scr_System_Time.current.timeStop && !this.CanActInTimeStop;
                //Debug.LogError(FirstName+" Comparevalue isTimestopped [" + isTimeStopped + "] [" + operand + "] [" + value + "]");
                return Utility.CompareValue(isTimeStopped, operand, value);

            case "isCumReady":
                return Utility.CompareValue(ClimaxedThisRound && Body.isClimaxing(true), operand, value);

            case "isFatigued":  // check if chara can act but currently low on stamina
                return false;

            default:
                Debug.LogError("Unrecognized operand " + operand);
                return false;
        }
    }

    private void PostUpdateTime2()
    {
        if (!scr_System_CentralControl.current.isSafeMode) this.Body.CheckClimax(this.InteractionJob.m);
        this.Relationships.ClearEPCache();
        CheckConsciousness();
    }

    /// <summary>
    /// Cause-agnostic consciousness edge detector: whichever unconscious cause (sleep, pain, etc.)
    /// happens first starts the shared snapshot; WakeUp() is the sole consumer regardless of cause,
    /// since sleep's own trigger already no-ops correctly while a different cause still holds the
    /// character under (Memory.consciousnessMemory just stays populated until that resolves).
    /// </summary>
    private void CheckConsciousness()
    {
        if (this.isTemporaryActor) return;

        // carrying (携带): a carrier no longer able to move drops the carried; a carried able to move again gets down
        if (carriedRefID >= 0 && !canMoveIgnoringTimestop) SetDownCarried("ui_carry_setDown_playerOut");
        else if (canMove && FurnitureOccupancyUtility.IsCarriedRef(RefID))   // time stop counts as unable
            scr_System_CampaignManager.current.Player.SetDownCarried("ui_carry_setDown_woke");

        if (Stats.isConsciousnessUnconscious) Memory.ConsciousnessLost_TryStart();
        else if (Memory.consciousnessMemory != null) WakeUp(true);

        // a bed / sofa keeps a character only while they cannot move (asleep, unconscious, immobilized, time stopped and
        // put down there) - able to move again, they get up. Also covers older saves with no consciousness snapshot to wake from.
        if (furnitureLocationRef >= 0 && canMove)
        {
            var lyingIn = FurnitureLocation;
            if (lyingIn != null && !lyingIn.IsDivider) FurnitureOccupancyUtility.Leave(this, OccupancyReason.Wake);
        }
    }

    private void PostUpdateTime3()
    {
        this.Skills.FinalizeExperience();
        this._cachedJobDescription = string.Empty;
        this.Memory.Tick();
        if (!isTimeStoppedLoose)
        {
            MovedInTimeStop = false;
            forbidGreeting = false;
        }
    }

    /// <summary>
    /// Settles this minute's attitude round before the player sees the next command list, so the AC preview
    /// matches the attitude the next roll uses. lastInteractedRelationships are still populated here (cleared
    /// in the next PreUpdateTime), same data FinalizeAttitudeRound used to see there.
    /// </summary>
    private void PostUpdateTimeFinalize()
    {
        Relationships.FinalizeAttitudeRound();
        Relationships.FlushPendingRelationshipChecks();
        // a relationship change outside any room trigger (events) - no-op when this update's UpdateAllRoom already refreshed
        Relationships.RefreshMoodletsIfDirty();
    }

    private void Observer_GlobalMinute5(TimeSpan t)
    {
        this.Body.UpdateTimeMinute(t);
        this.Relationships.RefreshMinute5();
    }
    private void Observer_GlobalMinute(TimeSpan t, TimeSpan t_real)
    {
        //Debug.Log($"Chara stat update globaltime {t.TotalMinutes}");
        this.Stats.UpdateTimeMinute(t, t_real);
        this.Relationships.RefreshMinute1();
    }
    private void Observer_GlobalHour(TimeSpan t)
    {
        //Debug.Log("Character Observer_GlobalHour for [" + FirstName + "]");
        //if (Stats.GetStatusSeverityByStringMatch("chara_status_sleeping") > 0)
        
        var party = this.FactionManager.CurrentParty;
        int currentHour = scr_System_Time.current.getCurrentTime().Hour;
        if (Stats.isConsciousnessUnconscious)
        {
            timeSinceLastSleep = 0;

            // Recover chara based on sleep efficiency ?
        }
        else if (isDormant)
        {
            // parked fallback worker - living off-screen, so no sleep deprivation builds up
            timeSinceLastSleep = 0;
        }
        /*
        else if (party != null && party.isActive && party.SleepHours.Contains(currentHour))
        {
            timeSinceLastSleep = 0;
        }*/
        else if (hasStatKeyword("sleep"))
        {
            timeSinceLastSleep += 1;
            var sleephours = Stats.SleepHours;
            if (timeSinceLastSleep > Math.Max(24, sleephours * 2))
            {
                if (sleephours > 0) Stats.AddOrModStatus("chara_status_sleep_deprived", (sleephours * 60)*1.2f, (int)((sleephours * 60)*0.6f));
            }
        }

        // MIA snapshot: dropped on the first hourly update after the release (ReleaseFromMIA flags it - the homecoming has
        // read it by then). No longer MIA without that flag (e.g. rescued another way): flag now, drop next hour.
        if (HasMIASnapshot)
        {
            if (miaSnapshotReleased) ClearMIASnapshot();
            else if (!FactionManager.isPartyLocked) miaSnapshotReleased = true;
        }

        this.Body.UpdateTimeHour(t);
        this.TickWomb();
        this.TickLabor();
        scr_UpdateHandler.current.EventHandler.Trigger(this, EventTrigger.OnHourlyUpdate);
        timeSinceLastEat = Math.Min(24, timeSinceLastEat + 1);
        this.Relationships.HourlyRefresh();
        //Debug.Log($"{FirstName} Observer_GlobalHour: conscious? {Stats.isConsciousnessUnconscious} sleep? {hasStatKeyword("sleep")} lastSleep {timeSinceLastSleep}, lastEat {timeSinceLastEat}");

        // membertype workModules can vary by day of week (activeDays), so which hours count as
        // "occupied" for sleep purposes can change from one day to the next - rebuild privateSchedule
        // every hour (instead of once/day) so a schedule change is picked up as soon as it's within the
        // rolling 24h lookahead. UpdateSchedule no-ops on its own if the character is currently asleep.
        if (FactionManager != null)
        {
            var scheduleRefreshMsg = new List<string>();
            FactionManager.UpdateSchedule(ref scheduleRefreshMsg, false);
            // Financial accrual only; activity validity and confirmation are change/venue driven.
            FactionManager.OnHourUpdate_Recreation();
        }


    }
    /// <summary>
    /// Externally set timesincelastsleep to 0
    /// </summary>
    public void CapLastSleepTime()
    {
        if (timeSinceLastSleep > 23) timeSinceLastSleep = 23;
    }

    public void NotifyFoodConsume(Item_Instance i)
    {
        //Debug.LogError($"{FirstName} notify food consumption {i.DisplayName}");
        this.timeSinceLastEat = 0;
    }

    [JsonIgnore]
    public bool HasMenstrualCycle
    {
        get
        {
            return ReproCycle != null;
        }
    }

    ReproductionTemplate _reproTemplate = null;
    [JsonIgnore] public ReproductionTemplate ReproTemplate
    {
        get
        {
            if (_reproTemplate == null && Race != null)
            {
                _reproTemplate = scr_System_Serializer.current.MasterList.humanoid_Races.GetReproduction(this.Race.ID);
            }
            return _reproTemplate;
        }
    }

    public ReproductionCycle ReproCycle = null;

    /// <summary>
    /// Advances every womb by one hour. Only a forced (debug) birth delivers here - natural births come from the
    /// "labor" event chain (Labor_Contraction -> GiveBirth), labor stage changes from TickLabor.
    /// </summary>
    public void TickWomb(bool forcebirth = false, bool forbidBirth = false)
    {
        if (this.wombs == null || this.wombs.Count < 1) return;
        bool birth = false;
        foreach (var wb in wombs)
        {
            /// notify result
            wb.HourTick(forcebirth, forbidBirth);
            if (wb.birthEV.Count > 0) birth = true;
        }
        if (birth)
        {
            NotifyBirth();
            ContinueLaborAfterBirth();
        }

        ReproductionUtility.UpdateLaborStatus(this);

        // a baby that entered early labor during this tick (FoetusTemplates.AdvStage_End resets lifespan to 0; the
        // next tick adds 60) - once per mother, however many babies started together
        foreach (var wb in wombs)
        {
            if (wb == null || wb.eggs == null) continue;
            foreach (var egg in wb.eggs)
            {
                if (egg == null || egg.State != OvumState.Final || egg.lifespan != 0) continue;
                NotifyLaborStart();
                return;
            }
        }
    }

    /// <summary>
    /// Labor_Start: the mother may be admitted to a hospital. The player decides - self = player, the mother injected
    /// as "mother" - for the player's own labor and for anyone sharing the player's permanent home faction; any other
    /// mother decides herself (self = mother; shown even out of view when her home or temp home is player-managed -
    /// ReproductionUtility.IsLaborVisibleToPlayer). The admission options are built here (FactionJoinUtility) and only
    /// loaded by the event.
    /// </summary>
    void NotifyLaborStart()
    {
        var player = scr_System_CampaignManager.current.Player;
        bool playerDecides = ReproductionUtility.IsLaborPlayerDecided(this);

        var ev = new EventInstance(playerDecides ? player : this, ReproductionUtility.event_laborStart, "");
        ev.Targets["mother"] = new List<Character_Trainable>() { this };
        if (!playerDecides && ReproductionUtility.IsLaborVisibleToPlayer(this)) ev.displayOverride = true;
        FactionJoinUtility.InsertJoinOptions(ev, ReproductionUtility.laborStart_optionsKey, this, ReproductionUtility.memberType_hospitalPatient);
        scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
    }

    /// <summary>
    /// Hourly labor stage changes. Called from Observer_GlobalHour only - not from the day loop in TickMenstruation,
    /// which bulk-ticks the womb 24 times at once.
    /// Early labor over: the whole labor waits for a C-section if any baby in labor cannot be delivered naturally;
    /// otherwise one baby enters intense labor once the mother is resting (she stays in early labor until then).
    /// The birth itself is events: the hourly Labor_IntenseStart starts the "labor" event chain.
    /// </summary>
    public void TickLabor()
    {
        if (this.wombs == null || this.wombs.Count < 1) return;
        ReproductionUtility.ClampRunningLabor(this);
        if (ReproductionUtility.IsInIntenseLabor(this)) return;
        if (ReproductionUtility.RequiresCSection(this))
        {
            // waiting for a C-section that can no longer come (no hospital available, none running): back to natural birth
            bool operating = scr_System_CampaignManager.current.GetSpecialTrackedJobs(this, j => j is Job_CSection).Count > 0;
            if (operating || ReproductionUtility.IsCSectionAvailable(this)) return;
            foreach (var wb in wombs)
            {
                if (wb == null || wb.eggs == null) continue;
                foreach (var egg in wb.eggs)
                {
                    if (egg != null && egg.State == OvumState.Final_RequireHelp) egg.State = OvumState.Final;
                }
            }
            ReproductionUtility.UpdateLaborStatus(this);
        }

        Ovum ready = null;
        foreach (var wb in wombs)
        {
            if (wb == null || wb.eggs == null) continue;
            foreach (var egg in wb.eggs)
            {
                if (egg == null || !egg.isEarlyLaborOver) continue;
                ready = egg;
                break;
            }
            if (ready != null) break;
        }
        if (ready == null) return;

        if (TrySendLaborToCSection()) return;
        if (!ReproductionUtility.CanBirthNow(this)) return;
        StartIntenseLabor(ready, ReproductionUtility.ClampActiveLabor(ready.foetus == null ? 210 : ready.foetus.duration_labor_intense, false));
        // first baby only - following siblings continue the same active labor
        AddLaborMemory(memory_laborActive, true);
    }

    /// <summary>
    /// If any baby in early labor cannot be delivered naturally and a C-section is available at all
    /// (ReproductionUtility.IsCSectionAvailable), the whole labor (every baby in early labor) waits for it
    /// (Final_RequireHelp). Returns true if it did; otherwise the labor goes on as a natural birth.
    /// </summary>
    bool TrySendLaborToCSection()
    {
        bool unsafeLabor = false;
        if (wombs == null) return false;
        foreach (var wb in wombs)
        {
            if (wb == null || wb.eggs == null) continue;
            foreach (var egg in wb.eggs)
            {
                if (egg == null || egg.State != OvumState.Final) continue;
                if (wb.CanDeliverSafely(egg, out _, out _)) continue;
                unsafeLabor = true;
                break;
            }
            if (unsafeLabor) break;
        }
        if (!unsafeLabor) return false;
        if (!ReproductionUtility.IsCSectionAvailable(this)) return false;

        foreach (var wb in wombs)
        {
            if (wb == null || wb.eggs == null) continue;
            foreach (var egg in wb.eggs)
            {
                if (egg != null && egg.State == OvumState.Final) egg.State = OvumState.Final_RequireHelp;
            }
        }
        EndIntenseLaborState();
        ReproductionUtility.SetLaborObstructed(this, true);
        ReproductionUtility.UpdateLaborStatus(this);
        return true;
    }

    /// <summary>
    /// One baby enters its intense stage (duration minutes). State only - the "labor" event chain (started by the
    /// hourly Labor_IntenseStart, or continued by the previous sibling's birth) rolls the birth.
    /// </summary>
    void StartIntenseLabor(Ovum egg, int duration)
    {
        egg.State = OvumState.IntenseLabor;
        egg.intenseStartTime = scr_System_Time.current.getCurrentTime();
        egg.lastBirthRollTime = egg.intenseStartTime;
        egg.intenseDuration = Math.Max(1, duration);
        // active labor: a pure label replaces the early-labor progress status
        if (Stats.FindStatusByExactID(ReproductionUtility.status_labor_intense) == null) Stats.AddOrModStatus(ReproductionUtility.status_labor_intense, 100);
        ReproductionUtility.UpdateLaborStatus(this);
    }

    /// <summary>No baby in intense labor any more; the labor chain's next Labor_Contraction sees it and ends the chain.</summary>
    void EndIntenseLaborState()
    {
        Stats.RemoveStatusByExactID(ReproductionUtility.status_labor_intense);
    }

    /// <summary>
    /// Delivers babies now: allWaiting = every baby in any labor stage (C-section), else the baby in intense labor.
    /// followupEventID (default PregnancyEnd_Birth) runs through NotifyBirth. Afterwards the next sibling in labor gets
    /// a short intense stage (duration_birth_interval), unless the labor goes to a C-section. False if nobody was delivered.
    /// </summary>
    public bool GiveBirth(bool allWaiting, string followupEventID = "")
    {
        if (this.wombs == null || this.wombs.Count < 1) return false;
        bool any = false;
        foreach (var wb in wombs)
        {
            wb.birthEV.Clear();
            foreach (var egg in wb.eggs)
            {
                if (egg == null) continue;
                if (allWaiting ? !ReproductionUtility.IsLaborState(egg.State) : egg.State != OvumState.IntenseLabor) continue;
                wb.birthEV.Add(egg);
                any = true;
            }
        }
        if (!any) return false;
        NotifyBirth(followupEventID);
        ContinueLaborAfterBirth();
        return true;
    }

    /// <summary>
    /// After a birth: the next baby in early labor gets a short intense stage (multiple birth) - or, if any remaining
    /// baby cannot be delivered naturally, the rest wait for a C-section. With no birth left, intense labor state ends.
    /// </summary>
    void ContinueLaborAfterBirth()
    {
        if (ReproductionUtility.IsInIntenseLabor(this)) return;
        var next = ReproductionUtility.FindOvum(this, OvumState.Final);
        if (next != null && !TrySendLaborToCSection())
        {
            StartIntenseLabor(next, ReproductionUtility.ClampActiveLabor(next.foetus == null ? 20 : next.foetus.duration_birth_interval, true));
            return;
        }
        EndIntenseLaborState();
        // no baby left in any labor stage: removes every labor status
        ReproductionUtility.UpdateLaborStatus(this);
    }


    /// <summary>
    /// Advances the reproduction cycle by whole days. tickWomb also bulk-advances the wombs 24 hours per day - only for
    /// skipping time (debug advance); the daily update must not, since Observer_GlobalHour already ticks the womb hourly.
    /// notify: send status notices (NotifyOvulation) - daily update only, not on womb registration or debug advance.
    /// </summary>
    public void TickMenstruation(int year = 0, int month = 0, int day = 1, bool log = false, bool tickWomb = false, bool notify = false)
    {
        if (ReproCycle == null) return;
        if (ReproTemplate == null) return;

        int totalCycle = year * 365 + month * 30 + day;
        bool birth = false;
        for (int i = 0; i < totalCycle; i++)
        {
            bool stagesupressed = GetStatusSeverity(ReproductionUtility.status_pills_daily) > 0;
            bool emergencyActive = GetStatusSeverity(ReproductionUtility.status_pills_emergency) > 0;
            bool forceOvulateActive = GetStatusSeverity(ReproductionUtility.status_pills_induceovulation) > 0;


            // this variable will be replaced by a boolean getter
            // that return true if every womb is in menopause
            bool isOvumexhausted = false;

            // this shouldnt be necessary. if this is empty, then on "add womb" stage this should have been initialized
            /// if (Menstruation == null) Menstruation = new MenstruationState(ReproTemplate);

            //bool ispregnant = false;

            /*
            if (ReproTemplate.hasEstrus && Menstruation.CycleStage == MenstruationStatus.Ovulation)
            {
                // leave this blank for now, I'll add this in the future
            }*/
            if (tickWomb) for (int j = 0; j < 24; j++) TickWomb(false, log);
            

            var ispregnant = wombs != null && wombs.Any(w => w.isPregnant);
            bool wasOvulating = ReproCycle.CanOvulate;
            ReproCycle.Tick(ReproTemplate, ispregnant, stagesupressed, emergencyActive, forceOvulateActive,  isOvumexhausted);

            foreach (var wb in wombs)
            {
                /// notify result
                wb.dayTick_Cycle(ReproCycle);
            }

            // Ovulation-trigger item: forces the cycle to (re)enter the ovulate-eligible stage and
            // fires ovulation directly every day it's active, bypassing dayTick_Cycle's transition
            // guard above (which would otherwise skip re-firing on consecutive days already sitting
            // in that stage).
            if (forceOvulateActive && ReproCycle.CanOvulate)
            {
                foreach (var wb in wombs) wb.ovulation();
            }

            // menstrual cycle only - an estrus cycle's ovulate-eligible stage is heat, ovulation itself comes on climax
            if (notify && !wasOvulating && ReproCycle is Cycles_Menstruation && ReproCycle.CanOvulate) NotifyOvulation();

            TickCyclePhaseStatus();
            TickPregnancyMoodStatus();
        }

        if (log)
        {
            string debugmsg = $"{FirstName} advance cycle by {totalCycle} days, current stage {ReproCycle.CycleName(this)}";
            foreach (var v in wombs)
            {
                debugmsg += $"\n{v.debugTooltip}";
            }

            Debug.Log(debugmsg);
        }
    }

    /// <summary>
    /// Repro_OvulationStart: one-line notice that the cycle entered ovulation. Only sent when the player should know
    /// (ReproductionUtility.IsReproStatusVisibleToPlayer) and then shown wherever the player is.
    /// </summary>
    void NotifyOvulation()
    {
        if (!ReproductionUtility.IsReproStatusVisibleToPlayer(this)) return;
        var ev = new EventInstance(this, ReproductionUtility.event_ovulation, "");
        ev.displayOverride = true;
        scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
    }

    /// <summary>
    /// Per-day, cycle-type-agnostic status handling: each cycle phase may have a status configured
    /// in ReproTemplate.cycleStatusIDs (indexed by ReproCycle.CurrentStatus). On a phase transition,
    /// the previous phase's status (if any, and if different from the new phase's) is removed.
    /// The current phase's status (if any) has its severity set directly every day from
    /// ReproCycle.CurrentPhaseProgress via SetStatusSeverityRatio (0=variants[0].threshold,
    /// 1=variants[last].threshold) — whether that reads as "ticking up" or "ticking down" is entirely
    /// down to whether the status' own threshold range is e.g. 0..100 or -100..0, not anything decided
    /// here. No decay is involved, since phase lengths vary wildly across races.
    /// </summary>
    private void TickCyclePhaseStatus()
    {
        if (ReproCycle == null || ReproTemplate == null) return;

        int current = ReproCycle.CurrentStatus;
        string currID = ReproTemplate.GetCycleStatusID(current);

        if (current != ReproCycle.PreviousStatus)
        {
            string prevID = ReproTemplate.GetCycleStatusID(ReproCycle.PreviousStatus);
            if (prevID != "" && prevID != currID)
            {
                Stats.RemoveStatusByStringMatch(prevID);
                Stats.SyncPainCompanion(prevID);
            }
            ReproCycle.AdvanceStatusHistory();
        }

        if (currID == "") return;

        float progress = Mathf.Clamp01(ReproCycle.CurrentPhaseProgress(ReproTemplate));
        Stats.SetStatusSeverityRatio(currID, progress);
        Stats.SyncPainCompanion(currID);
    }

    /// <summary>
    /// Pregnancy-stage-agnostic status handling, mirroring TickCyclePhaseStatus but keyed by the
    /// oldest ovum's OvumState via ReproTemplate.pregnancyStatusIDs instead of the cycle phase.
    /// No case-specific branching: every configured slot is checked the same way, whichever one
    /// matches the current OvumState gets its severity set from Ovum.CurrentPhaseProgress via
    /// SetStatusSeverityRatio, every other configured slot gets removed if present (covers stage
    /// transitions and losing pregnancy).
    /// </summary>
    private void TickPregnancyMoodStatus()
    {
        if (ReproTemplate == null) return;

        int activeIndex = -1;
        float progress = 0f;
        if (ReproCycle != null && ReproCycle.isPregnant)
        {
            var ovum = ReproductionUtility.GetOldestOvum(this);
            if (ovum != null)
            {
                activeIndex = (int)ovum.State;
                progress = Mathf.Clamp01(ovum.CurrentPhaseProgress());
            }
        }

        for (int i = 0; i < ReproTemplate.pregnancyStatusIDs.Count; i++)
        {
            string id = ReproTemplate.pregnancyStatusIDs[i];
            if (id == "") continue;

            if (i == activeIndex) Stats.SetStatusSeverityRatio(id, progress);
            else if (Stats.HasStatusByStringMatch(id)) Stats.RemoveStatusByStringMatch(id);
        }
    }


    public static string memory_laborActive = "memory_entry_labor_active";
    public static string memory_csection = "memory_entry_labor_csection";

    /// <summary>
    /// Adds a permanent (important) labor memory with the localized text textKey ($doctor$ = doctor's name, if given).
    /// floorName: the memory names the floor she is on (e.g. 在医院开始分娩) instead of the room.
    /// </summary>
    public void AddLaborMemory(string textKey, bool floorName, Character_Trainable doctor = null)
    {
        var desc = LocalizeDictionary.QueryThenParse(textKey);
        if (doctor != null) desc = desc.Replace("$doctor$", doctor.FullName);
        var memInst = new MemInstance(new List<int>(), new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Neutral, desc);
        var entry = Memory.AddEntry(memInst, new List<string>() { "forbidMerge", "important" });
        if (entry == null) return;
        entry.entryDescription = desc;
        entry.disableRoomName = false;
        if (floorName)
        {
            var room = scr_System_CampaignManager.current.Map.FindRoomByChara(RefID);
            var floor = room == null ? null : scr_System_CampaignManager.current.Map.GetFloorByRoomRefID(room.RefID);
            if (floor != null && !string.IsNullOrEmpty(floor.displayName)) entry.roomNameOverride = floor.displayName;
        }
    }

    /// <summary>Delivers every womb's birthEV and runs eventID (default PregnancyEnd_Birth) on the mother.</summary>
    public void NotifyBirth(string eventID = "")
    {
        if (string.IsNullOrEmpty(eventID)) eventID = ReproductionUtility.event_birth;
        Manageable targetf = null;
        List<string> names = new List<string>();

        if (FactionManager.CurrentActiveParty != null)
        {
            targetf = FactionManager.CurrentActiveParty.FactionOwnerRoot;
        }
        else if (FactionManager.Faction_Home_Temporary != null && FactionManager.Faction_Home_Temporary.isPrisoner(RefID))
        {
            targetf = FactionManager.Faction_Home_Temporary;
        }
        else
        {
            targetf = FactionManager.Faction_Home;
        }

        var ev = new EventInstance(this, eventID, "");

        foreach (var i in this.FactionManager.HomeFactions) ev.displayOverride = ev.displayOverride || i.isPlayerRelatedFaction;
        ev.AppendStrings.Add("babyname", new List<string>());
        List<Action> birth = new List<Action>();


        if (targetf == null)
        {
            ev.AppendStrings.Add("outcome", new List<string>() { "the baby is lost" });
        }
        else if (targetf.isPlayerRelatedFaction)
        {
            ev.AppendStrings.Add("outcome", new List<string>() { $"the baby is taken by {targetf.FactionDisplayName}" });
        }
        else
        {
            ev.AppendStrings.Add("outcome", new List<string>() { $"the baby taken by {targetf.FactionDisplayName}" });
            // fallback workers' babies are kept by their pool (handled later); other non-player factions keep none
            if (!(targetf is Manageable_WorkerPool)) targetf = null;
        }

        ev.AppendStrings.Add("roomname", new List<string>() { (CurrentRoom == null ? "somewhere" : CurrentRoom.DisplayName) });

        bool haspreg = false;
        foreach (var wb in wombs)
        {
            if (wb.birthEV.Count > 0)
            {
                foreach (var egg in wb.birthEV)
                {
                    names.Add(egg.foetusItem.DisplayName);
                    haspreg = true;
                    ev.AppendStrings["babyname"].Add(egg.foetusItem.DisplayName);
                }
                wb.GiveBirthTo(this, wb.birthEV, targetf, ev.message.exp);
            }
        }

        ev.AppendStrings.Add("count", new List<string>() { $"{names.Count}" });

        // add memory entry - two versions: labor still going (another baby in labor or waiting for a C-section; the
        // delivered babies are already out of the womb here), or this birth ended the labor
        bool laborLeft = ReproductionUtility.IsCharaInLabor(this);
        var mem_desc = LocalizeDictionary.QueryThenParse(laborLeft ? "memory_entry_givebirth" : "memory_entry_givebirth_laborEnd")
            .Replace("$count$", $"{names.Count}");
        var memInst_2 = new MemInstance(new List<int>(), new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Neutral, String.Join("\n", names));
        // important: a birth is never forgotten (no expiry, see Memory_Entry's duration)
        var memEntry_2 = Memory.AddEntry(memInst_2, new List<string>() { "forbidMerge", "important" });
        memEntry_2.entryDescription = mem_desc;
        memEntry_2.disableRoomName = false;

        // add experience
        if (targetf != null) targetf.DailyReport.AddMiscRecord(
            LocalizeDictionary.QueryThenParse("faction_report_givebirth")
                .Replace("$count$", $"{names.Count}")
                .Replace("$name$", FirstName)
                .Replace("$room$", CurrentRoom == null ? LocalizeDictionary.QueryThenParse("location_unknown") : CurrentRoom.DisplayName), names);

        scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);

        var ispregnant = wombs != null && wombs.Any(w => w.isPregnant);
        ReproCycle.Birth(ispregnant, ReproTemplate);
    }


    private void Observer_GlobalDay(int updateOrder)
    {
        if (updateOrder != 2) return;
        if (HasMenstrualCycle)
        {
            TickMenstruation(notify: true);

            foreach (var wb in wombs)
            {
                /// notify result
                wb.dayTick_Cycle(ReproCycle);
            }
        }
        
        if (Memory != null) Memory.DailyClear();

        // check food and sleep need
        if (FactionManager != null) FactionManager.DailyNeedConsumption();

        List<Manageable.DailyReportHandler.MiscMessageEntry> updateMessage = new List<Manageable.DailyReportHandler.MiscMessageEntry>();
        this.Skills.UpdateAllSkills(updateMessage);
        this.Relationships.DailyRefresh(updateMessage);
        if (updateMessage.Count > 0)
        {
            foreach (var i in FactionManager.HomeFactions)
            {
                foreach(var m in updateMessage) i.DailyReport.AddMiscRecord(m);
            }
        }
    }

    [JsonIgnore] public List<BodyInternal_Womb> wombs = new List<BodyInternal_Womb>();
    /// <summary>
    /// Any womb organ is pregnant and visibly expanded (BodyInternal_Instance.isVisiblyPregnant); drives the "pregnant" actor tag
    /// </summary>
    [JsonIgnore] public bool isVisiblyPregnant
    {
        get
        {
            if (wombs == null) return false;
            foreach (var wb in wombs) if (wb?.source != null && wb.source.isVisiblyPregnant) return true;
            return false;
        }
    }
    /// <summary>
    /// Body regenerate (console regenBody) refusal: a running sex act caches this body's organ instances in its evaluation
    /// packages, and a birth job works on the eggs that would be discarded.
    /// </summary>
    public bool CanRegenerateBody(out string reason)
    {
        reason = "";
        if (CurrentJob is Job_Sex_Group)
        {
            reason = $"in sex job {CurrentJob.RefID}";
            return false;
        }
        UtilityEX.GetAPsFrom(this, out List<ActionPackage> aps);
        foreach (var ap in aps)
        {
            // Instant events (including vibration pulses) finish before they leave the job's action lists.
            if (ap is ActionPackage_Sex && ap.Duration > 0)
            {
                reason = $"in sex act {ap.DisplayName}";
                return false;
            }
        }
        if (scr_System_CampaignManager.current.GetSpecialTrackedJobs(this, j => j is Job_GiveBirth || j is Job_CSection).Count > 0)
        {
            reason = "a birth job is running";
            return false;
        }
        return true;
    }

    /// <summary>
    /// Console regenBody (Docs/Body/Plan_BodyRegenerate.md): discards the body and builds it again from the current template.
    /// Equipment comes off (kept, single-use items not consumed) and goes back on where the new body has a slot; organ
    /// contents, pregnancy / labor, the reproduction cycle (restarted) and traces are discarded; organ first / last / unaware
    /// experience records move to the new organ with the same base id. Caller checks CanRegenerateBody first.
    /// </summary>
    public void RegenerateBody()
    {
        var log = new System.Text.StringBuilder($"regenBody [{RefID} {FullName}]");

        // 1. Detach existing equipment for body restoration. Keep its instance and exact organ placement.
        var equipped = new List<int>();
        var oldAttachments = new Dictionary<int, (string organID, int ordinal)>();
        var oldAttachmentOrgans = Body.Internals;
        foreach (var id in Body.EquippedItemRefs)
        {
            if (id != -1 && !equipped.Contains(id)) equipped.Add(id);
        }
        foreach (var id in equipped)
        {
            var organ = Body.GetInternalByEquipRef(id);
            if (organ != null)
            {
                int ordinal = 0;
                foreach (var other in oldAttachmentOrgans)
                {
                    if (other == organ) break;
                    if (other.baseID == organ.baseID) ordinal++;
                }
                oldAttachments[id] = (organ.baseID, ordinal);
            }
            Body.UnequipItem(id);
        }

        // 2. + 3. old organs: contents discarded (cum, ingested items, foetus items)
        var oldOrganNames = new List<string>();
        int discarded = 0;
        foreach (var organ in Body.Internals)
        {
            oldOrganNames.Add(organ.TraceHolderID);
            discarded += organ.DiscardContents();
        }
        int traces = Body.GetTraces().Count;

        // 4. pregnancy / cycle discarded, with the statuses they drive
        int eggs = 0;
        foreach (var wb in wombs) if (wb?.eggs != null) eggs += wb.eggs.Count;
        var repro = ReproTemplate;
        if (repro != null)
        {
            foreach (var id in repro.cycleStatusIDs)
            {
                if (string.IsNullOrEmpty(id)) continue;
                Stats.RemoveStatusByStringMatch(id);
                Stats.SyncPainCompanion(id);
            }
            foreach (var id in repro.pregnancyStatusIDs)
            {
                if (!string.IsNullOrEmpty(id) && Stats.HasStatusByStringMatch(id)) Stats.RemoveStatusByStringMatch(id);
            }
        }
        foreach (var id in new[] { ReproductionUtility.status_labor, ReproductionUtility.status_labor_intense, ReproductionUtility.status_labor_obstructed, "chara_status_pain_birth" })
        {
            if (Stats.FindStatusByExactID(id) != null) Stats.RemoveStatusByExactID(id);
        }
        wombs.Clear();
        ReproCycle = null;

        // 5. rebuild (new wombs register a fresh cycle and quickstart it)
        var oldOrgans = Body.Regenerate();

        // 6. organ records to the new organ with the same base id (in order, e.g. two breasts)
        var newOrganNames = new List<string>();
        foreach (var organ in Body.Internals)
        {
            newOrganNames.Add(organ.TraceHolderID);
            for (int i = 0; i < oldOrgans.Count; i++)
            {
                if (oldOrgans[i].TraceHolderID != organ.TraceHolderID) continue;
                organ.CopyRecordsFrom(oldOrgans[i]);
                oldOrgans.RemoveAt(i);
                break;
            }
        }

        // 7. equipment back on where it fits; the rest stays in the inventory / wardrobe
        var notEquipped = new List<string>();
        foreach (var id in equipped)
        {
            var item = Body.ResolveEquip(id);
            if (item == null) continue;
            BodyInternal_Instance target = null;
            bool hadOrgan = oldAttachments.TryGetValue(id, out var attachment);
            if (hadOrgan)
            {
                int ordinal = attachment.ordinal;
                foreach (var organ in Body.Internals)
                {
                    if (organ.baseID != attachment.organID || ordinal-- != 0) continue;
                    target = organ;
                    break;
                }
            }
            if ((target == null && hadOrgan) || !CommitEquipItem(id, target: target))
                notEquipped.Add($"{id} {item.DisplayName}");
        }

        // 8. refresh
        Stats.RefreshTraits();
        Stats.RefreshAllStats(true);
        Skills.RefreshAvailableSkillChecks();
        PortraitManager.RebuildInternal(this);
        actorTagCache = null;
        ClearRedressCache();

        log.Append($"\nold organs [{String.Join(", ", oldOrganNames)}]");
        log.Append($"\nnew organs [{String.Join(", ", newOrganNames)}]");
        log.Append($"\nbody traits [{String.Join(", ", Body.BodyTraits.ConvertAll(t => t.ID))}]");
        log.Append($"\ndiscarded contents {discarded}, eggs {eggs}, traces {traces}, cycle {(ReproCycle == null ? "none" : ReproCycle.CycleName(this))}");
        log.Append($"\nre-equipped {equipped.Count - notEquipped.Count}/{equipped.Count}");
        if (notEquipped.Count > 0) log.Append($", not re-equipped (kept): [{String.Join(", ", notEquipped)}]");
        Debug.Log(log.ToString());
    }

    public void RegisterWomb(BodyInternal_Womb wb)
    {
        if (wb == null) return;
        if (scr_System_CentralControl.current.isSafeMode) return;
        if (wombs.Contains(wb)) return;
        wombs.Add(wb);
        // a womb changes requireFertileWomb permissions (registered separately from the body's part list)
        Body?.ClearPermissionApplicability();

        if (ReproCycle == null)
        {
            ReproCycle = ReproductionCycleUtility.MakeCycle(ReproTemplate);
            if (ReproCycle != null)
            {
                ReproCycle.Quickstart(ReproTemplate, Age, isDefaultAge);
                TickMenstruation();
            }
        }
    }

    public void NotifyFactionChange()
    {
        this.Relationships.NotifyFactionChange();
    }

    // Recovery
    public void FullRest(int recoveryStrength = -1)
    {
        var contextKey = new List<string>() { "fullrest" };
        var strMod = Stats.Strength.GetStatMod(contextKey);
        var conMod = Stats.Constitution.GetStatMod(contextKey);
        var willMod = Stats.Willpower.GetStatMod(contextKey);
        var psyMod = Stats.Psyche.GetStatMod(contextKey);

        if (Stats.Stamina != null) Stats.Stamina.ModValue(recoveryStrength > 0 ? 10 * recoveryStrength : Stats.Stamina.MaxValue);
        if (Stats.Energy != null) Stats.Energy.ModValue(recoveryStrength > 0 ? 10 * recoveryStrength : Stats.Energy.MaxValue);
        if (Stats.HP != null) Stats.HP.ModValue(recoveryStrength > 0 ? recoveryStrength : conMod);
        if (Stats.MP != null) Stats.MP.ModValue(recoveryStrength > 0 ? recoveryStrength : psyMod);

    }

    [JsonProperty] protected int timeSinceLastSleep = 0;
    [JsonProperty] protected int timeSinceLastEat = 24;
    [JsonProperty] public int ScheduledSleepMissingMinutes = 0;
    /// <summary>
    /// Restless wake-up (SleepSexUtility.QueueRestlessWake): the remaining sleep minutes at which this sleep is interrupted by
    /// the OnSleepRestless question (Character_StatsManager's sleep tick). -1 = none; reset by every Sleep.
    /// </summary>
    [JsonProperty] public int RestlessWakeAt = -1;
    /// <summary>
    /// Disturbed by a sex scene nearby (SleepDisturbanceUtility): the remaining sleep minutes at which this sleep is
    /// interrupted (Character_StatsManager's sleep tick). -1 = none; reset by every Sleep.
    /// </summary>
    [JsonProperty] public int DisturbWakeAt = -1;
    /// <summary>
    /// Sex scenes (job RefIDs) this sleeper heard start and has not reacted to yet (SleepDisturbanceUtility): checked in
    /// light sleep, emptied on waking up.
    /// </summary>
    [JsonProperty] public List<int> PendingDisturbances = new List<int>();
    /// <summary> a reaction is queued on the main thread, or the player was already asked (SleepDisturbanceUtility.React). Runtime only. </summary>
    [JsonIgnore] public bool DisturbReactQueued = false;

    // ── MIA snapshot ──────────────────────────────────────────────────────
    // A serialized copy of the character taken when first kidnapped onto an expedition with a homecoming
    // (EventUtility.Kidnap, Expedition.returnEventID), so events can compare her now with her before. Deleted on her
    // first hourly update after the release.
    [JsonProperty] protected string miaSnapshot = "";
    [JsonProperty] protected string miaSnapshotExpeditionID = "";
    [JsonProperty] protected DateTime miaSnapshotTime;
    [JsonProperty] protected bool miaSnapshotReleased = false;
    [JsonIgnore] Character_Trainable _miaSnapshotCache = null;

    [JsonIgnore] public bool HasMIASnapshot { get { return !string.IsNullOrEmpty(miaSnapshot); } }
    /// <summary> MIA expedition def she was taken to with the snapshot ("" = none) </summary>
    [JsonIgnore] public string MIASnapshotExpeditionID { get { return HasMIASnapshot ? miaSnapshotExpeditionID : ""; } }
    [JsonIgnore] public DateTime MIASnapshotTime { get { return miaSnapshotTime; } }

    /// <summary>
    /// The character as she was when kidnapped, or null. A DETACHED copy: never registered, OnAfterDeserialize /
    /// ReEstablishParent never called, so it has no observers or jobs - read plain data only (experience logs, body
    /// internals' first-experience fields, womb eggs). Parent-based lookups (e.g. Body.Owner falls back to
    /// FindInstanceByID) would land on the live character.
    /// </summary>
    [JsonIgnore] public Character_Trainable MIASnapshot
    {
        get
        {
            if (_miaSnapshotCache == null && HasMIASnapshot)
            {
                try { _miaSnapshotCache = JsonConvert.DeserializeObject<Character_Trainable>(miaSnapshot, UtilityEX.SerializerSettings); }
                catch (Exception e) { Debug.LogError($"{FirstName}: MIA snapshot cannot be read, dropped\n{e}"); ClearMIASnapshot(); }
            }
            return _miaSnapshotCache;
        }
    }

    /// <summary> Kidnap: replace any previous snapshot with a copy of her as she is now </summary>
    public void TakeMIASnapshot(string expeditionID)
    {
        ClearMIASnapshot();   // a snapshot never contains another one
        Skills.FinalizeExperience();
        miaSnapshot = JsonConvert.SerializeObject(this, UtilityEX.SerializerSettings);
        miaSnapshotExpeditionID = expeditionID ?? "";
        miaSnapshotTime = scr_System_Time.current.getCurrentTime();
    }

    /// <summary> ReleaseFromMIA: the snapshot is deleted on her next hourly update (after the homecoming read it) </summary>
    public void NotifyMIASnapshotReleased()
    {
        if (HasMIASnapshot) miaSnapshotReleased = true;
    }

    void ClearMIASnapshot()
    {
        miaSnapshot = "";
        miaSnapshotExpeditionID = "";
        miaSnapshotReleased = false;
        _miaSnapshotCache = null;
    }

    private void Observer_GlobalDay_0(int updateOrder)
    {
        if (updateOrder != 0) return;
        this.FactionManager.FlagForDailyNeed();
        // temporary permissions she gave expire, except to a partner in her running sex scene (cleared when it ends);
        // one to a partner in a command still running between them is renewed for the new day instead
        PermissionService.ClearTemporaryOnDayUpdate(this);
    }

    /// <summary>Day update stage 3 (after factions and characters updated): recreation planning only.</summary>
    private void Observer_GlobalDay_3(int updateOrder)
    {
        if (updateOrder != 3) return;
        if (FactionManager != null) FactionManager.OnDayUpdate_Recreation();
    }

    

    public int GetStatusSeverity(string s)
    {
        return (int)Stats.GetStatusSeverityByStringMatch(s);
    }

    [JsonIgnore] public List<int> EquippedItemRefs
    {
        get
        {
            //Debug.LogError("EQUIPPEDREFS BEFORE BODY");
            if (Body == null) return new List<int>();
            return Body.EquippedItemRefs;
        }
    }

    List<string> _actorKeywords = null;
    [JsonIgnore]
    public List<string> ActorKeywords
    {
        get
        {
            if (_actorKeywords == null)
            {
                _actorKeywords = new List<string>();
                if (this.Template != null) _actorKeywords.AddRange(this.Template.actorKeyword);
                if (this.Race != null) _actorKeywords.AddRange(this.Race.RaceType);
                foreach (var template in RaceTemplates) _actorKeywords.AddRange(template.actorKeyword);
                Utility.DistinctInPlace(_actorKeywords);
            }
            return _actorKeywords;
        }
    }

    [NonSerialized, JsonIgnore] private ActorTagCache actorTagCache;

    private sealed class ActorTagCache
    {
        internal readonly List<string> MinuteTags = new List<string>(16);
        internal readonly List<string> Tags = new List<string>(16);
        internal long Minute = long.MinValue;
        // the clock does not advance during timestop, so the state change alone must rebuild the minute tags
        internal TimestopState TimeStop;
        internal int ContextOffset, ConsciousnessOffset;
        internal ActorTagContext Context;
        internal ulong ContextRevision;
        internal byte Consciousness;
        internal bool Valid;
    }

    /// <summary> next AppendActorTags rebuilds the per-minute tags (a state they read changed mid-minute, e.g. carried) </summary>
    internal void InvalidateActorTags()
    {
        if (actorTagCache != null) actorTagCache.Minute = long.MinValue;
        wardrobe?.InvalidateDressCode();
    }

    // Legacy Sealed Toys target a seat for the event, never the campaign inventory.
    [NonSerialized, JsonIgnore] internal string[] DuelSeatTags;
    internal void AppendActorTags(List<string> destination)
    {
        destination.AddRange(GetActorTags());
        if (DuelSeatTags != null) destination.AddRange(DuelSeatTags);
    }

    internal bool HasActorTag(string tag)
    {
        return GetActorTags().Contains(tag) || DuelSeatTags != null && Array.IndexOf(DuelSeatTags, tag) >= 0;
    }

    // Return the insertion point of the faster-changing consciousness tags.
    int AppendStatusTags(List<string> tags)
    {
        if (!DuelTimeStopped && scr_System_Time.current.TimeResume && !CanActInTimeStop) tags.Add("timeResume");
        else if (isTimeStopped)
        {
            tags.Add("timestop");
            tags.Add("timestopped");
            tags.Add("doll");
            tags.Add("empty");
        }
        int consciousnessOffset = tags.Count;
        if (scr_System_CampaignManager.current != null && scr_System_CampaignManager.current.Player == this) tags.Add("pov");
        if (FurnitureOccupancyUtility.IsCarriedRef(RefID)) tags.Add("carried");
        if (isRestrained) tags.Add("restrained");
        if ((duelStatus.GetValueOrDefault() & DuelMindControl) != 0) tags.Add("mindcontrolled");
        if (duelOutfitTags != null)
            foreach (var tag in duelOutfitTags) if (!tags.Contains(tag)) tags.Add(tag);
        return consciousnessOffset;
    }

    private List<string> GetActorTags()
    {
        if (actorTagCache == null) actorTagCache = new ActorTagCache();
        var cache = actorTagCache;
        long minute = scr_System_Time.current.getCurrentTime().Ticks / TimeSpan.TicksPerMinute;
        var timeStop = scr_System_Time.current.timeStop;
        if (cache.Minute != minute || cache.TimeStop != timeStop)
        {
            var tags = cache.MinuteTags;
            tags.Clear();
            var genders = scr_System_CentralControl.current.GetGender(this);
            for (int i = 0; i < genders.Count; i++) tags.Add(genders[i].ToString());
            tags.AddRange(ActorKeywords);
            if (campaignRoleTags != null) tags.AddRange(campaignRoleTags);
            cache.ContextOffset = tags.Count;

            cache.ConsciousnessOffset = AppendStatusTags(tags);
            if (isVisiblyPregnant) tags.Add("pregnant");
            if (ReproductionUtility.IsDangerDay(this)) tags.Add("dangerDay");
            if (Body != null)
            {
                var bodyTraits = Body.BodyTraits;
                for (int i = 0; i < bodyTraits.Count; i++)
                {
                    var traitTags = bodyTraits[i]?.tags;
                    if (traitTags == null || traitTags.Count == 0) continue;
                    for (int j = 0; j < traitTags.Count; j++)
                    {
                        var tt = traitTags[j];
                        if (!string.IsNullOrEmpty(tt) && tt != "do_not_use") tags.Add(tt);
                    }
                }
                var internals = Body.Internals;
                for (int i = 0; i < internals.Count; i++)
                {
                    if (!SingleUseEquipUtility.HasFilledWornContainer(internals[i])) continue;
                    tags.Add("condom_filled");
                    break;
                }
            }
            cache.Minute = minute;
            cache.TimeStop = timeStop;
            cache.Valid = false;
        }

        var context = FactionManager.GetActorTagContext();
        byte consciousness = isSleeping ? (byte)2 : Stats.isConsciousnessUnconscious ? (byte)1 : (byte)0;
        ulong revision = context == null ? 0 : context.Revision;
        if (!cache.Valid || !ReferenceEquals(cache.Context, context) || cache.ContextRevision != revision
            || cache.Consciousness != consciousness)
        {
            var tags = cache.Tags;
            tags.Clear();
            // Keep the original insertion order despite splitting slow state into one minute bucket.
            for (int i = 0; i < cache.ContextOffset; i++) tags.Add(cache.MinuteTags[i]);
            if (context != null) tags.AddRange(context.Tags);
            for (int i = cache.ContextOffset; i < cache.ConsciousnessOffset; i++) tags.Add(cache.MinuteTags[i]);
            if (consciousness == 2) tags.Add("sleeping");
            if (consciousness != 0) tags.Add("unconscious");
            for (int i = cache.ConsciousnessOffset; i < cache.MinuteTags.Count; i++) tags.Add(cache.MinuteTags[i]);
            Utility.DistinctInPlace(tags);
            cache.Context = context;
            cache.ContextRevision = revision;
            cache.Consciousness = consciousness;
            cache.Valid = true;
        }
        return cache.Tags;
    }


    protected CharaSafeTemplate _templateS = null;
    protected CharaTrainableTemplate _template = null;
    [JsonIgnore] public CharaTemplate Template
    { 
        get {
            if (scr_System_CentralControl.current.isSafeMode)
            {
                if (_templateS == null)
                {
                    _templateS = scr_System_Serializer.current.MasterList.Character_Bases.GetTemplateSafeByID(BaseID);
                    if (_templateS == null && baseTemplateID != "")
                    {
                        _templateS = scr_System_Serializer.current.MasterList.Character_Bases.GetTemplateSafeByID(baseTemplateID);
                    }
                    if (_templateS == null)
                    {
                        _templateS = new CharaSafeTemplate();
                        if (BaseID != "") Debug.LogError($"Error failed to find template id {BaseID} nor baseTemplateID {baseTemplateID}, initializing new");
                    }
                }
                return _templateS;
            }
            else
            {
                if (_template == null)
                {
                    _template = scr_System_Serializer.current.MasterList.Character_Bases.GetTemplateByID(BaseID) as CharaTrainableTemplate;
                    if (_template == null && baseTemplateID != "")
                    {
                        _template = scr_System_Serializer.current.MasterList.Character_Bases.GetTemplateByID(baseTemplateID);
                    }
                    if (_template == null)
                    {
                        _template = new CharaTrainableTemplate();
                        if (BaseID != "") Debug.LogError($"Error failed to find template id {BaseID} nor baseTemplateID {baseTemplateID}, initializing new");
                    }
                }
                return _template;
            }
    }
        set
        {
            if (value == null)
            {
                this._template = null;
                this._templateS = null;
            }
            else if (scr_System_CentralControl.current.isSafeMode) {
                this._templateS = value as CharaSafeTemplate;
                this._template = null;
            }
            else
            {
                this._templateS = null;
                this._template = value as CharaTrainableTemplate;
            }
        }
    }

    public Character_Trainable()
    {

    }

    [JsonProperty]
    protected StatsManager stats = null;

    [JsonIgnore] public StatsManager Stats { get { if (stats == null) stats = new StatsManager();
        return stats; } }
    /// <summary>Debug: the stats as stored - null when never created (Stats would create them).</summary>
    [JsonIgnore] public StatsManager Debug_StoredStats { get { return stats; } }

    [JsonProperty]
    protected FameTracker fame = null;

    /// <summary>
    /// Fame by source type (see FameTracker) - e.g. ErAV recordings add "av" / "leaked" fame to their main
    /// actors as copies sell.
    /// </summary>
    [JsonIgnore] public FameTracker Fame { get { if (fame == null) fame = new FameTracker();
        return fame; } }

    [JsonProperty]
    protected RankTracker ranks = null;

    /// <summary>
    /// Current level on each rank track (see RankTrack) - only changes through a promotion evaluation.
    /// </summary>
    [JsonIgnore] public RankTracker Ranks { get { if (ranks == null) ranks = new RankTracker();
        return ranks; } }

    /// <summary>
    /// Current per-character emotional-reaction state (Angry/Happy/Focused/etc). See RelationshipManager /
    /// Character_Attitude. Replaces the old per-relationship RelationshipAttitude.
    /// </summary>
    public Character_Attitude GetCurrentAttitude() { return this.Relationships.GetCurrentAttitude(); }

    [JsonProperty] protected PortraitManager Portrait = null;
    [JsonIgnore] public PortraitManager PortraitManager { get
        {
            if (this.Portrait == null)
            {
                Debug.Log("New PortraitManager instantiated for " + FirstName);
                this.Portrait = new PortraitManager(this);

            }
            return this.Portrait;
        } }
    public void LoadData(string saveData)
    {

        JsonUtility.FromJsonOverwrite(saveData, this);
    }

    public MemoryManager Memory = null;

    [JsonProperty] protected string firstName = "Jane", middleName = "", lastName = "Doe", title = "";
    [JsonProperty] public string nameDisplayFormat = "chara_fullname_firstToLast";
    [JsonIgnore] public string CharacterCard
    {
        get
        {
            if (this.Template != null) return this.Template.GetCharacterCard;
            else return null;
        }
    }
    public void SetName(string firstName, string middleName, string lastName, string displayFormat){
        if (firstName != "") this.FirstName = firstName;
        if (middleName != "") this.middleName = middleName;
        if (lastName != "") this.lastName = lastName;
        if (displayFormat != "") this.nameDisplayFormat = displayFormat;

        _cachedFullName = "";
        _callName = string.Empty;
    }

    bool _isFirstNameCached = false;
    string _cachedFirstName = "";
    [JsonIgnore] public string FirstName {
        get
        {
            if (!_isFirstNameCached)
            {
                _isFirstNameCached = true;
                _cachedFirstName = LocalizeDictionary.QueryThenParse(firstName, firstName);
            }
            return _cachedFirstName;
        }
       set {
            _isFirstNameCached = false;
            firstName = value;
        } 
    }

    string _callName = string.Empty;
    [JsonIgnore] public string CallName { get
        {
            if (_callName == string.Empty)
            {
                _callName = Relationships.ExistRelationship(scr_System_CampaignManager.current.Player.RefID) ? FirstName : Title == "" ? FirstName : Title;
            }
            return _callName;
        } set
        {
            _callName = string.Empty;
        }
    }

    [JsonIgnore] public string MiddleName { get { return middleName == "" ? "" : LocalizeDictionary.QueryThenParse(middleName, middleName); } set { middleName = value; } }
    [JsonIgnore] public string LastName { get { return lastName == "" ? "" : LocalizeDictionary.QueryThenParse(lastName, lastName); } set { lastName = value; } }

    /// <summary>Copies the raw lastName field (preserving localization keys if any) from source without altering first/middle name or format.</summary>
    public void CopyLastNameFrom(Character_Trainable source)
    {
        if (source == null || string.IsNullOrEmpty(source.lastName)) return;
        lastName = source.lastName;
    }

    [JsonIgnore] public string FullNameID { get { return baseID+"_"+referenceID; } }

    string _title = string.Empty;
    [JsonIgnore] public string Title { get {
            if (title == "") return "";
            if (_title == string.Empty)
            {
                _title = LocalizeDictionary.QueryThenParse(title, title);
            }
            return _title;
        }
        set
        {
            this.title = value;
            _title = string.Empty;
        }
    }
    [JsonIgnore]
    public string Title_Raw
    {
        get
        {

            return title;
        }
    }
    string _cachedFullName = "";

    [JsonIgnore] public string FullName { get {
            if (_cachedFullName == "")
            {
                if (MiddleName == "" && LastName == "") _cachedFullName = FirstName;
                else _cachedFullName = LocalizeDictionary.QueryThenParse(nameDisplayFormat)
                                                            .Replace("$lastName$", LastName)
                                                            .Replace(" $middleName$", MiddleName == "" ? "" : " " + MiddleName)
                                                            .Replace("$firstName$", FirstName);
            }
            //Debug.LogError(nameDisplayFormat);
            return _cachedFullName;
        } }

    [JsonProperty] private string origin = "charOrigin_none";
    [JsonIgnore] public Character_Origin Origin { 
        get { return scr_System_Serializer.current.MasterList.Character_Origins.GetByID(origin); } 
        set { 
            if (value == null) { origin = "charOrigin_none"; this.Stats.RefreshAllStats(true); return; }
            origin = value.ID;
            if (value.forceRace_ID != "") this.Race = scr_System_Serializer.current.MasterList.humanoid_Races.GetByID(value.forceRace_ID);
            if (value.forceRaceTemplate_ID != "") this.RaceTemplate = scr_System_Serializer.current.MasterList.humanoid_RaceTemplates.GetByID(value.forceRaceTemplate_ID);
            
            this.Stats.RefreshAllStats(true);
        } }

    [JsonProperty] protected string race = "humanRace_human";
    [JsonIgnore] public Humanoid_Race Race {
        get { return scr_System_Serializer.current.MasterList.humanoid_Races.GetByID(race); }
        set { race = value.ID;
            _actorKeywords = null;
            InvalidateActorTags();
            this.Stats.RefreshAllStats(true);
        } }

    private string legacyRaceTemplate = "humanRaceAddon_standard";
    private List<string> raceTemplateIDs;
    private IReadOnlyList<Humanoid_RaceTemplate> resolvedRaceTemplates;

    // Read shipped single-template definitions and saves; an explicit list takes precedence.
    [JsonProperty("raceTemplate")]
    private string LegacyRaceTemplate
    {
        set { legacyRaceTemplate = value; ClearRaceTemplateCache(); }
    }

    [JsonProperty("raceTemplates", ObjectCreationHandling = ObjectCreationHandling.Replace)]
    private List<string> SerializedRaceTemplates
    {
        get { return raceTemplateIDs ?? new List<string> { legacyRaceTemplate }; }
        set
        {
            raceTemplateIDs = value?.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
            ClearRaceTemplateCache();
        }
    }

    [JsonIgnore] public IReadOnlyList<Humanoid_RaceTemplate> RaceTemplates
    {
        get
        {
            if (resolvedRaceTemplates == null)
            {
                var index = scr_System_Serializer.current.MasterList.humanoid_RaceTemplates;
                resolvedRaceTemplates = SerializedRaceTemplates.Where(id => !string.IsNullOrEmpty(id))
                    .Distinct().Select(index.GetByID).Where(t => t != null).ToList().AsReadOnly();
            }
            return resolvedRaceTemplates;
        }
    }

    // The existing editor cycles the primary template without discarding additional layers.
    [JsonIgnore] public Humanoid_RaceTemplate RaceTemplate
    {
        get { return RaceTemplates.FirstOrDefault(); }
        set
        {
            var ids = new List<string>(SerializedRaceTemplates);
            var primary = RaceTemplate;
            int index = primary == null ? 0 : ids.IndexOf(primary.ID);
            if (primary != null) ids.RemoveAt(index);
            if (value != null) ids.Insert(index, value.ID);
            SetRaceTemplates(ids);
        }
    }

    [JsonIgnore] public string RaceTemplatesDisplayName => string.Join(", ", RaceTemplates.Select(t => t.DisplayName));
    [JsonIgnore] public string RaceTemplatesTooltip => string.Join("\n\n", RaceTemplates.Select(t => t.Tooltip).Where(t => !string.IsNullOrEmpty(t)));

    public void SetRaceTemplates(IEnumerable<string> ids)
    {
        SerializedRaceTemplates = ids?.ToList() ?? new List<string>();
        this.Stats.RefreshAllStats(true);
    }

    private void ClearRaceTemplateCache()
    {
        resolvedRaceTemplates = null;
        _actorKeywords = null;
        InvalidateActorTags();
    }

    [JsonProperty] private string startingGift = "charOriginGift_none";
    [JsonIgnore] public Character_Origin_startingOption StartingGift { 
        get { return scr_System_Serializer.current.MasterList.Character_Origin_StartingOptions.GetByID(startingGift); } 
        set { startingGift = value == null ? "charOriginGift_none" : value.ID;
            this.Stats.RefreshAllStats(true);
        } }

    [JsonProperty] private int currentJobRefID = -1;

    public Humanoid_GenderAppearance Appearance;

    [JsonIgnore] public bool isMale { get { return scr_System_CentralControl.current.isSafeMode ? Appearance == Humanoid_GenderAppearance.Male : scr_System_CentralControl.current.GetGender(this).Contains(InteractionGenderType.male); } }

    [JsonIgnore] public bool isFemale { get { return scr_System_CentralControl.current.isSafeMode ? Appearance == Humanoid_GenderAppearance.Female : scr_System_CentralControl.current.GetGender(this).Contains(InteractionGenderType.female); } }

    [JsonIgnore] public bool isAnimal { get { return this.Race.ID.Contains("beast"); } }
    [JsonIgnore] public bool isDead { get { return false; } }
    [JsonIgnore] public bool isCreature { get { return this.Race.ID.Contains("creature"); } }
    [JsonIgnore] public bool isHumanoid { get { return this.Race.ID.Contains("humanRace"); } }
    [JsonIgnore] public int CurrentJobRefID { get { return currentJobRefID; } }
    private Job currentJobPointer = null;
    [JsonIgnore] public Job CurrentJob { 
        get { 
            if (currentJobRefID == -1) return null;
            else if (currentJobPointer == null) currentJobPointer = scr_System_CampaignManager.current.FindJobInstanceByID(currentJobRefID);
            return currentJobPointer; }
    }


    [JsonProperty] protected List<int> activeJobRefs = new List<int>();
    public void ChangeCurrentJob(Job job = null, string targetCOMid = "", string targetCOMTag = "")
    {

        this._cachedJobDescription = string.Empty;
        if (job != null && job == this.InteractionJob)
        {

        }
        else
        {
            if (RefID == 0 && scr_System_CentralControl.current.LogPrefs.DLog_Jobs) Debug.Log("Changing " + FirstName + "'s job from " + (CurrentJob == null ? "null" : CurrentJob.DisplayName) + " to " + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings)));
            if (this.CurrentJob != null && (job == null || CurrentJob.RefID != job.RefID)) CurrentJob.RemoveActor(RefID);

            this.currentJobPointer = job;
            this.currentJobRefID = job == null ? -1 : job.RefID;
            if (job != null) job.AddActor(RefID, targetCOMid, targetCOMTag);
        }

        if (RefID == 0) scr_System_CampaignManager.current.NotifyPlayerJobChange(job == null? -1:job.RefID, job);
    }



    /// <summary>
    /// Whether c should take/keep working jobs dispatched at faction - false only while faction is one of
    /// c's work factions AND still owes c an unpaid salary backlog: a suspended Obligation_Salary
    /// (payeeRefID == c.RefID, owed > 0 - see RecurringObligation.IsSuspended) on that faction's own
    /// TradeManager, which self-clears the moment the missed wage is paid off. Non-work factions (home,
    /// locale visits) are never gated. See TryFindScheduledJobNode's strike check.
    /// <br/>reason: when returning false, a localized, human-readable explanation (one line per suspended
    /// obligation, amount via ItemEntry.Print) - see Utility.FillFactionRect's tooltip/red-name handling.
    /// </summary>
    public bool ShouldWorkFor(I_IsJobGiver faction)
    {
        var employer = faction == null ? null : faction.Faction;
        if (employer == null || employer.TradeManager == null) return true;
        if (FactionManager == null || !FactionManager.WorkFactions.Contains(employer)) return true;
        var obligations = employer.TradeManager.Obligations;
        for (int i = 0; i < obligations.Count; i++)
            if (obligations[i] is Obligation_Salary salary && salary.payeeRefID == RefID && salary.IsSuspended) return false;
        return true;
    }

    public bool ShouldWorkFor(I_IsJobGiver faction, out string reason)
    {
        reason = "";
        var employer = faction == null ? null : faction.Faction;
        if (employer == null || employer.TradeManager == null) return true;
        if (FactionManager == null || !FactionManager.WorkFactions.Contains(employer)) return true;

        var owedSalaries = employer.TradeManager.Obligations.OfType<Obligation_Salary>()
            .Where(x => x.payeeRefID == RefID && x.IsSuspended).ToList();
        if (owedSalaries.Count > 0)
        {
            // case for failing salary
            reason = string.Join("\n", owedSalaries.Select(x =>
                LocalizeDictionary.QueryThenParse("management_faction_work_strike_tooltip")
                    .Replace("$item$", x.owed == null ? "" : x.owed.Print)));
            return false;
        }
        return true;
    }

    public bool CanWorkFor(I_IsJobGiver faction)
    {
        var provider = faction == null ? null : faction.Faction;
        if (provider == null) return true;
        if (FactionManager == null || (!FactionManager.WorkFactions.Contains(provider) && !FactionManager.RecreationFactions.Contains(provider))) return true;
        var status = provider.GetMemberType(this);
        if (status == null || status.membershipFee == null) return true;
        var sourceFaction = FactionManager.GetWorkFactionSourceOrDefault(provider.ID);
        if (sourceFaction == null || sourceFaction.TradeManager == null) return true;
        var obligations = sourceFaction.TradeManager.Obligations;
        for (int i = 0; i < obligations.Count; i++)
            if (obligations[i] is Obligation_MembershipFee fee && fee.TargetFaction == provider
                && fee.cadence == status.membershipFee.cadence && fee.IsSuspended) return false;
        return true;
    }

    /// <summary>
    /// Blocks working a job at faction (C) when the faction that actually dispatched this character there
    /// (A - Character_Factions.GetWorkFactionSourceOrDefault, the explicitly tracked source or else
    /// HomeFactions[0]) owes C an unpaid membership fee (suspended Obligation_MembershipFee - see
    /// Obligation_MembershipFee.HandlePaymentEvent). Mirror-image of ShouldWorkFor's strike check (C owing
    /// this character unpaid salary); this is "A hasn't paid C for B's membership, so B can't work there,"
    /// not "B personally owes anything" - Obligation_MembershipFee is scoped to (A, C, cadence), not per
    /// character, so this can block every character A dispatched to C at once, same granularity the
    /// obligation itself already has. Filtered to THIS character's own membershipFee.cadence at C (same
    /// lookup Obligation_MembershipFee.GetRelevantFees itself uses) so an unrelated sibling's unpaid dues
    /// under a different MemberType/cadence at the same provider never blocks this character - only the
    /// obligation actually covering this character's own membership arrangement counts. Recreation
    /// memberships (Character_Factions.RecreationFactions) are gated the same way, billed to the priority home.
    /// </summary>
    public bool CanWorkFor(I_IsJobGiver faction, out string reason)
    {
        reason = "";
        var provider = faction == null ? null : faction.Faction;
        if (provider == null) return true;
        if (FactionManager == null || (!FactionManager.WorkFactions.Contains(provider) && !FactionManager.RecreationFactions.Contains(provider))) return true;

        var status = provider.GetMemberType(this);
        if (status == null || status.membershipFee == null) return true;

        var sourceFaction = FactionManager.GetWorkFactionSourceOrDefault(provider.ID);
        if (sourceFaction == null || sourceFaction.TradeManager == null) return true;

        var unpaidFees = sourceFaction.TradeManager.Obligations.OfType<Obligation_MembershipFee>()
            .Where(x => x.TargetFaction == provider && x.cadence == status.membershipFee.cadence && x.IsSuspended).ToList();
        if (unpaidFees.Count > 0)
        {
            // GetDisplayName already resolves the fee's own membershipFeeName override (e.g. "学费"),
            // falling back to the generic "会员费" wording when unset - see Obligation_MembershipFee.
            reason = string.Join("\n", unpaidFees.Select(x =>
                LocalizeDictionary.QueryThenParse("management_faction_work_feeUnpaid_tooltip")
                    .Replace("$name$", x.GetDisplayName(sourceFaction))
                    .Replace("$item$", x.owed == null ? "" : x.owed.Print)));
            return false;
        }
        return true;
    }

    public Manageable.HourlySchedule GetJobPost(int hour = -1, int daysLookahead = 0)
    {
        if (FactionManager == null) return null;
        else
        {
            if(hour == -1) hour = scr_System_Time.current.getCurrentTime().Hour;
            return FactionManager.CurrentJobPost(hour, daysLookahead);
        }
    }

    public string CurrentJobName(int hour = -1)
    {
        if (FactionManager == null) return "none";
        return FactionManager.CurrentJobName(hour);
    }

    public Manageable CurrentJobScheduleFaction(int hour = -1)
    {
        if (FactionManager == null) return null;
        else return FactionManager.CurrentJobScheduleFaction(hour);
    }

    /// <summary>
    /// Whether this character wants a solo flexible visit the planner picked for them (a membership activity, a flexible
    /// offer) - ctx is null. Always yes for now.
    /// </summary>
    public bool AcceptBooking(RecreationBooking booking, RecreationInviteContext ctx)
    {
        return true;
    }

    /// <summary>
    /// Whether this character takes session into consideration at all - asked once, the first time they see it (their
    /// inbox, a faction / world list, an extended invitation - RecreationUtility.RankSessions). No = Refused: final for
    /// this session, never ranked. ctx: who invited them, their role, how they were reached, who attends / is invited.
    /// The player answers through the Recreation_Invite event instead. Always yes for now.
    /// </summary>
    public bool AcceptSession(RecreationGroup session, RecreationInviteContext ctx)
    {
        return true;
    }

    /// <summary>
    /// Whether this character hosts session - asked before it is posted (RecreationUtility.TryHostSession; ctx.invited =
    /// who would be invited). No = not posted: the visit stays solo (a mandatory activity isn't booked). Always yes for now.
    /// </summary>
    public bool AcceptHosting(RecreationGroup session, RecreationInviteContext ctx)
    {
        return true;
    }

    /// <summary>
    /// Whether this character, confirming session, extends the invitation with validator (one of the spec's
    /// InviteeValidators - RecreationUtility.ExtendInvitation). No = that validator isn't used (an inviteRequired one then
    /// keeps them from taking part, as if nobody was found). Always yes for now.
    /// </summary>
    public bool AcceptExtending(RecreationGroup session, RecreationInviteTarget validator, RecreationInviteContext ctx)
    {
        return true;
    }

    /// <summary>
    /// Which of two bookings this character prefers - &gt; 0 incoming, &lt; 0 existing, 0 no preference. The comparator of
    /// the session ranking (RecreationUtility.RankSessions - ties fall back to a fixed order: earlier start, host, venue)
    /// and of a session against a flexible visit in its way (RecreationUtility.TryConfirm: the session wins unless the
    /// visit is preferred). Must be deterministic (no random rolls) so the same situation always resolves the same way.
    /// Uses structural activity priority, then character-dependent weight, without random rolls or availability factors.
    /// </summary>
    public int CompareBookingPreference(RecreationBooking existing, RecreationInviteContext existingCtx, RecreationBooking incoming, RecreationInviteContext incomingCtx)
    {
        return RecreationUtility.CompareActivityPriority(this, existing, existingCtx, incoming, incomingCtx);
    }

    [JsonProperty] private Character_Factions factionManager = null;
    [JsonIgnore] public  Character_Factions FactionManager { get { if (factionManager == null)
            {
                //Debug.LogError("new faction manager created");
                factionManager = new Character_Factions();
                factionManager.ReEstablishParentData(this);
            }
            return factionManager;
        } }

    /// <summary>
    /// What the character is "being" right now, for name labels: taking part in the recreation visit that drives this
    /// hour (Character_Factions.GetEffectiveBooking - a session booking names its session: ui_recreation_participating),
    /// else their social standing in the currently active faction (Manageable.GetCharaSocialStandingName). "" when neither.
    /// </summary>
    [JsonIgnore] public string CurrentActiveFactionName
    {
        get
        {
            var booking = FactionManager.GetEffectiveBooking();
            string activity = booking == null ? "" : booking.DisplayName;
            if (!string.IsNullOrEmpty(activity))
                return LocalizeDictionary.QueryThenParse("ui_recreation_participating").Replace("$activity$", activity);
            var faction = FactionManager.CurrentlyActiveFaction;
            return faction == null ? "" : faction.GetCharaSocialStandingName(this);
        }
    }


    public void InitializeFaction(Manageable m, bool isManager)
    {
        string initFactionID = (m == null ? "" : m.ID);
        this.FactionManager.ReEstablishParentData(this);
        this.FactionManager.SetHomeFaction(initFactionID, isManager? FactionUtility.MemberType_Manager : FactionUtility.MemberType_Member);
    }

    [JsonProperty] protected BodyEquipLayer lastKnownLayer = BodyEquipLayer.Inner;
    public void NotifyConsciousClothingChange(BodyEquipLayer layer)
    {
        this.lastKnownLayer = layer;
    }

    [JsonIgnore]
    public bool DisplayCharaEvent
    {
        get
        {
            foreach(var m in this.FactionManager.Factions)
            {
                if (m.isPlayerFaction) return true;
            }
            return false;
        }
    }

    /// <summary> null = age unspecified (hidden, defaulted); omitted from save data </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    [SerializeField] protected int? age = null;
    [JsonIgnore] public int Age { get { return isDefaultAge || age.Value <= 0 ? 22 : age.Value; } }
    [JsonIgnore] public bool isDefaultAge { get { return age is null; } }
    [JsonProperty] private bool noAging = false;

    [JsonProperty] private DateTime birthday;
    [JsonIgnore] public DateTime Birthday { get { return birthday; } set { birthday = value; } }

    /// <summary>
    /// This hour's booked visit at currentJobFaction has a coordinator waiting for this character
    /// (Job_Activity.AwaitsParticipant - gathering, or launched with them still to arrive) that is not their current job:
    /// the visit TryFindScheduledJobNode.TryActivityJob sends them to. Lets a back-to-back visit at the same venue
    /// break the previous visit's last command instead of waiting it out past the gathering.
    /// </summary>
    bool ShouldLeaveForBookedActivity(I_IsJobGiver currentJobFaction, int currentHour, out Job_Activity awaiting)
    {
        awaiting = null;
        if (currentJobFaction == null || FactionManager == null) return false;
        var booking = FactionManager.GetEffectiveBooking(currentHour);
        // same gate as TryFindScheduledJobNode's booked-visit branch: otherwise the tree would not go there
        if (booking == null || (I_IsJobGiver)booking.Faction != currentJobFaction
            || booking.workModule?.workCommands == null || booking.workModule.workCommands.Count == 0) return false;
        var key = RecreationUtility.ActivityKeyFor(FactionManager, booking);
        var job = key == null ? null : Job_Activity.FindFor(key);
        if (job == null || CurrentJob == job || !job.AwaitsParticipant(this)) return false;
        awaiting = job;
        return true;
    }

    static readonly List<string> FriendlyPartyStayRelTypes = new List<string>()
    {
        "relationship_friend", "relationship_bff", "relationship_couple", "relationship_marriage", "relationship_fwb"
    };

    static bool IsPlayerEatingMeal(Character_Trainable player)
    {
        var pkgs = player?.CurrentJob?.ActivePackages;
        if (pkgs == null) return false;
        for (int i = 0; i < pkgs.Count; i++)
        {
            var ap = pkgs[i];
            if (ap?.targetCOM != null && ap.targetCOM.ID == "com_furniture_getmeal")
                return true;
        }
        return false;
    }

    static bool IsSharedActivityWithPlayer(RecreationBooking booking, Job_Activity activityJob, Character_Trainable player)
    {
        if (player == null) return false;
        if (booking?.Session != null)
        {
            var playerMember = booking.Session.MemberOf(player.RefID);
            if (playerMember != null && playerMember.IsAttending) return true;
        }
        if (activityJob != null && (activityJob.AwaitsParticipant(player) || activityJob.IsCurrentParticipant(player) || activityJob.TookPart(player)))
            return true;
        return false;
    }

    /// <summary>
    /// Checks if a player-party follower has a pressing schedule reason (sleep, booked/upcoming activity,
    /// scheduled job, or mealtime) to politely ask to leave the party. Zero-allocation on the common no-op path.
    /// </summary>
    void TryStartPartyFollowPoliteLeave(I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, int currentHour)
    {
        if (!canAct || isSleeping || Stats.isConsciousnessUnconscious || isTimeStopped || isRestrained || Climaxing) return;
        if (InteractionJob.isActive || CurrentJob is Job_Sex_Group) return;
        if (Relationships == null || Relationships.BehaviorInCooldown("party_leave_snooze")) return;

        var cm = scr_System_CampaignManager.current;
        var player = cm?.Player;
        if (player == null || !player.canAct || player.isSleeping || player.isTimeStopped
            || player.InteractionJob.isActive || player.CurrentJob is Job_Sex_Group) return;

        var evHandler = scr_UpdateHandler.current?.EventHandler;
        if (evHandler == null || evHandler.activeEvents.Count > 0) return;

        string reason = null;
        if (shouldSleep)
        {
            reason = "sleep";
        }
        else if (ShouldLeaveForBookedActivity(currentJobFaction, currentHour, out var bookedJob)
            && !IsSharedActivityWithPlayer(FactionManager?.GetEffectiveBooking(currentHour), bookedJob, player))
        {
            reason = "activity";
        }
        else
        {
            var upcoming = FactionManager?.GetUpcomingBooking();
            var earlyJob = upcoming != null ? TryFindScheduledJobNode.FindEarlyActivityJob(FactionManager, upcoming) : null;
            bool isSharedUpcoming = IsSharedActivityWithPlayer(upcoming, earlyJob, player);
            bool hasEarlyActivity = earlyJob != null
                && earlyJob.Phase == ActivityPhase.Gathering
                && CurrentJob != earlyJob
                && earlyJob.AwaitsParticipant(this)
                && !isSharedUpcoming;
            if (hasEarlyActivity)
            {
                reason = "activity";
            }
            else if (FactionUtility.ShouldTravelForNextHourSchedule(this, currentLocaleFaction, currentHour, out var nextFaction, out _))
            {
                bool isNextHourActivity = upcoming != null && upcoming.Faction == nextFaction;
                if (!isNextHourActivity)
                {
                    reason = "job";
                }
                else if (!isSharedUpcoming)
                {
                    reason = "activity";
                }
            }
            else
            {
                var currentPost = GetJobPost(currentHour);
                bool hasScheduledJob = currentPost != null
                    && currentPost.comIDs != null && currentPost.comIDs.Count > 0
                    && !currentPost.comIDs.Contains("com_furniture_sleep");
                if (hasScheduledJob)
                {
                    reason = "job";
                }
                else if (canEat && !IsPlayerEatingMeal(player)
                    && ((currentLocaleFaction != null && currentLocaleFaction.isMealHour)
                    || (FactionManager?.Faction_Home != null && FactionManager.Faction_Home.isMealHour)))
                {
                    reason = "meal";
                }
            }
        }

        if (reason == null) return;

        var ev = new EventInstance(this, "PartyFollow_PoliteLeave", "");
        ev.displayOverride = true;
        ev.Targets["player"] = new List<Character_Trainable>() { player };
        ev.AppendStrings["leaveReason"] = new List<string>() { reason };
        ev.AppendStrings["leaveKojoKey"] = new List<string>() { "PartyFollow_Leave_" + reason };
        if (forceSleep) ev.AppendStrings["forceSleep"] = new List<string>() { "true" };

        bool willingToStay = false;
        if (!forceSleep)
        {
            var rel = Relationships.PeekRelationshipWith(player);
            if (rel != null)
            {
                willingToStay = rel.Goodwill >= 20f || rel.HasRelationshipType(FriendlyPartyStayRelTypes);
            }
        }
        if (willingToStay) ev.AppendStrings["willingToStay"] = new List<string>() { "true" };

        if (evHandler.StartEvent(ev, false))
        {
            // Short guard so a multi-tick burst cannot fire a second prompt before the player answers.
            // If the player asks them to stay and they accept, SetPartyLeaveSnooze sets the 45-minute cooldown.
            Relationships.BehaviorCooldown("party_leave_snooze", 0, 5);
        }
    }

    public void TryGetJob(int currentHour, List<string> s)
    {
        I_IsJobGiver currentJobFaction = FactionManager.CurrentActiveParty != null ? FactionManager.CurrentActiveParty : FactionManager.CurrentlyActiveFaction;
        I_IsJobGiver currentLocaleFaction = FactionManager.CurrentActiveParty != null ? FactionManager.CurrentActiveParty : FactionManager.CurrentLocaleFaction;
        // the wanted outfit is kept until this context changes
        Wardrobe?.NoteScheduleContext(currentJobFaction, currentLocaleFaction);

        bool resetJob = true;

        if (RefID == 0)
        {
            if (CurrentJob != null && CurrentJob.hasActorCompletedJob(0)) ChangeCurrentJob(null);
            return;
        }
        // pinned in the room by an LLM agent plan: skip the job search entirely until the pin lapses
        if (scr_System_CampaignManager.current.IsPinnedForLLMPlan(this))
        {
            if (s != null) s.Add(FirstName + ": pinned by LLM plan, skipping job search");
            return;
        }
        if (fallbackPoolID != "" && FallbackWorkerManager.TryEnterDormancy(this))
        {
            if (s != null) s.Add(FirstName + ": fallback worker back in pool, going dormant");
            return;
        }
        bool log = s != null;
        bool debugLog = isRestrained;

        string ss = log ? FirstName + ": " : string.Empty;
        string jobInternalStatus;
        if (interrupted)
        {
            if (log) ss += $" | interrupted, delaying job search |";
            interrupted = false;
            if (s != null) s.Add(ss);
            return;
        }
        // Leave the current divider before starting a job that needs another scope.
        if (FurnitureOccupancyUtility.TryLeaveDividerForJob(this))
        {
            if (log) ss += " | leaving " + FurnitureOccupancyUtility.ScopeName(this) + " first |";
            if (s != null) s.Add(ss);
            return;
        }
        if (CurrentJob != null)
        {   // has job, but job cannot give a valid package
            bool hasPackage = CurrentJob.UpdateActorPackage(this, out jobInternalStatus);
            if (log) ss += jobInternalStatus;
            if (CurrentJob == null)
            {
                if (log) ss += $" || released from previous job";
                resetJob = true;
            }
            else if (!hasPackage)
            {
                if (log) ss += $" || Job cannot give valid package, releasing from |{CurrentJob.RefID}|";
                ChangeCurrentJob(null);
                resetJob = true;
            }
            else
            {
                resetJob = false;
            }
            // release from job
        }

        if (scr_System_CampaignManager.current.PlayerPartyMembers.Contains(RefID))
        {
            TryStartPartyFollowPoliteLeave(currentJobFaction, currentLocaleFaction, currentHour);
            if (log) ss += "is following player";
            if(s != null) s.Add(ss);
            return;
        }
        if (CurrentJob != null && !resetJob)
        {
            if (log) ss += "already have a job " + CurrentJob.RefID + " with " + (CurrentJob.allusableCOMStrings.Count > 5 ? CurrentJob.allusableCOMStrings.Count + " coms" : " coms[" + String.Join(", ", CurrentJob.allusableCOMStrings) + "]") + " in room " + scr_System_CampaignManager.current.GetCharaRoomInstance(RefID).DisplayName + " descriptions: " + GetJobDescription();
            if (!CurrentJob.CanBeInterrupted ||
                CurrentJob.actorRefID.Contains(scr_System_CampaignManager.current.Player.RefID) ||
                CurrentJob.isPlayerRelatedJob)
            {

                if (s != null) s.Add(ss);
                return;
            } 
        }
        if (Climaxing)
        {
            if (log) ss += "is climaxing";
            if(s != null) s.Add(ss);
            return;
        }
        if (!canAct)
        {
            if (isTimeStopped)
            {
                if (log) ss += "is in timestop";
                if(s != null) s.Add(ss);
                return;
            }
            else if (Stats.isConsciousnessUnconscious)
            {   // unconscious return
                if (Stats.HasStatusByStringMatch("chara_status_sleeping"))
                {
                    if (log) ss += "is sleeping";
                }
                else
                {
                    if (log) ss += "is unconscious";
                }
                if(s != null) s.Add(ss);
                return;
            }
            else
            {
                if (log) ss += "chara cannot act for undefined reason";
                if(s != null) s.Add(ss);
                return;
            }
        }
        /*
        if (isRestrained)
        {
            ss += "is being restrained";
            s.Add(ss);
            return;
        }*/
        if (this.InteractionJob.isActive)
        {
            if (log) ss += this.InteractionJob.GetJobDescription(this.RefID);
            if(s != null) s.Add(ss);
            return;
        }

        //if (chara.CurrentJobRefID)

        //var jobpost = GetJobPost(currentHour);
        //COM currentScheduleCOM = jobpost == null ? null : jobpost.getRandCOM;
      

        /// if previous almost over (time less than half and time less than 15min)
        /// if still in pathing
        bool tryFinishJob = false;
        if (CurrentJob != null && !resetJob)
        {   // if current job is not pathing and less than 15 min then keep doing it
            var activePackages = CurrentJob.ActivePackages;
            bool hasPackage = false;
            bool hasPathing = false;
            bool allInterrupted = true;
            int maxWait = 5;
            int maxInterruptWait = 0;
            foreach (var package in activePackages)
            {
                if (!package.actorRefs.Contains(RefID)) continue;
                hasPackage = true;
                allInterrupted = allInterrupted && package.isPaused;
                maxInterruptWait = Math.Max(maxInterruptWait, package.pausedTick);
                if (package is ActionPackage_PathTo) hasPathing = true;
            }

            allInterrupted = hasPackage && allInterrupted;
            tryFinishJob = hasPackage && !hasPathing && (!allInterrupted || maxInterruptWait <= maxWait);

            if (tryFinishJob)
            {   // current action would otherwise be left to finish uninterrupted - but as long as it isn't
                // itself job-tagged (work always finishes first), break out early whenever it's time to
                // start traveling for whatever's scheduled next hour, instead of coasting to completion.
                bool currentIsJobAction = false;
                foreach (var package in activePackages)
                {
                    if (package.actorRefs.Contains(RefID) && package.ComTags.Contains("job"))
                    {
                        currentIsJobAction = true;
                        break;
                    }
                }
                if (!currentIsJobAction && FactionUtility.ShouldTravelForNextHourSchedule(this, currentLocaleFaction, currentHour, out var nextFaction, out var travelMinutes))
                {
                    tryFinishJob = false;
                    resetJob = true;
                    if (log) ss += $"| next hour's schedule at {nextFaction.FactionDisplayName} needs ~{travelMinutes}min travel - interrupting current non-job action |";
                }
                else if (!currentIsJobAction && ShouldLeaveForBookedActivity(currentJobFaction, currentHour, out var awaitingActivity))
                {
                    tryFinishJob = false;
                    resetJob = true;
                    if (log) ss += $"| booked activity {awaitingActivity.DisplayName} is waiting ({awaitingActivity.Phase}) - interrupting current non-job action |";
                }
            }

            if (tryFinishJob && allInterrupted && maxInterruptWait <= maxWait)
            {
                if (log) ss += "| waiting for interrupt to end |";
                if (s != null) s.Add(ss);
                return;
            }
            if (allInterrupted && maxInterruptWait > maxWait)
            {
                if (log) ss += "| aborting current job due to interrupt |";
                resetJob = true;
            }
            else if (tryFinishJob) 
            {
                if (s != null) s.Add(ss);
                return;
            }
        }

        /*
        if (resetJob)
        {
            this.ChangeCurrentJob(null);
            resetJob = false;
            if (log) s.Add(", RESET called");
        }*/

        if (s != null) s.Add(ss);

        if (isTemporaryActor)
        {
            if (s != null) s.Add("isTemporaryActor, breaking");
            return;
        }
        else if (currentJobFaction == null && currentLocaleFaction == null)
        {
            if (s != null) s.Add("no faction, breaking");
            return;
        }
        else if (resetJob && this.Relationships != null)
        {
            this.Relationships.Personality.Behavior.TryGetJob(this, currentJobFaction, currentLocaleFaction, resetJob, currentHour, s);
        }

        // Redress check
        /*
        if (shouldRedress)
        {
            //Debug.LogError(FirstName + " should redress");
            if (CurrentJob != null && !resetJob && (CurrentJob.hasActivePackge(RefID, "com_furniture_restroom_fix") || (CurrentJob.allusableCOMs.Find(x => x.ID == "com_furniture_restroom_fix") != null && CurrentJob.hasActivePathing(RefID))))
            {   // if current is of same type as schedule, dont do anything. 
                //Debug.LogError(FirstName + " should redress, current job has related COM");

                if (s != null) s.Add(ss);
                return;
            }
            else if (currentLocaleFaction != null)
            {   // get closest schedule job from current location
                List<Job_Furniture> possibleJobs = currentLocaleFaction.GetValidJobsByCOMID(this, "com_furniture_restroom_fix", s);
                if (possibleJobs != null && possibleJobs.Count > 0)
                {
                    Job job = possibleJobs[0];
                    if (log) ss += "Changing job to " + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]");
                    ChangeCurrentJob(job, "com_furniture_restroom_fix");

                    if (s != null) s.Add(ss);
                    return;
                }
                //}
            }
        }*/


        /*
        // can sleep, should sleep, hasSleepPlan
        if (shouldSleep)
        {   // if current schedule is sleep then go to sleep

            if (CurrentJob != null && !resetJob && CurrentJob.allusableCOMs.Find(x => x.comTags.Contains("sleep")) != null)
            {   // if already using a furniture that allows sleep, then its a valid one, return

                if (s != null) s.Add(ss);
                return;
            }
            else if (currentJobFaction != null)
            {
                // chara should go back home to sleep
                List<Job_Furniture> possibleJobs = currentJobFaction.GetValidJobs_Sleep(this, currentHour, s);
                if (possibleJobs != null && possibleJobs.Count > 0)
                {
                    Job job = possibleJobs[0];
                    if (log) ss += "Changing job to sleep " + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]");
                    ChangeCurrentJob(job, "com_furniture_sleep");

                    if (s != null) s.Add(ss);
                    return;
                }
            }
        }*/

        // temporarily disable eat cuz need to restrict food hours in faction management
        /*
        if (canEat)
        {   // try get food
            if (CurrentJob != null && !resetJob && CurrentJob.allusableCOMs.Find(x => x.comTags.Contains("food_meal")) != null)
            {   // if already eating (dont care if it's pathing or executing)

                if (s != null) s.Add(ss);
                return;
            }
            else if (currentLocaleFaction != null)
            {
                // allow checking during work hour

                List<Job_Furniture> possibleJobs = currentLocaleFaction.GetValidJobs_Meal(this, currentHour, s);
                if (possibleJobs != null && possibleJobs.Count > 0)
                {
                    Job job = possibleJobs[0];
                    if (log) ss += "Changing job to eating " + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]");
                    ChangeCurrentJob(job, "", "food_meal");

                    if (s != null) s.Add(ss);
                    return;
                }
            }

            //}
        }*/

        /*
        if (currentJobFaction is Manageable_Party)
        {
            var party = currentJobFaction as Manageable_Party;
            if (party == null)
            {

            }
            else if ((FactionManager.isPartyLocked || party.isActive) && !party.Job.isResting && !party.skipTryGetJob(this))
            {
                
                if (FactionManager.isPartyLocked && !party.hasExpeditionSet)
                {
                    if (log) ss += $"party locked {party.FactionDisplayName} !hasExpeditionSet {(party.Job == null ? "-" : "exist")} {(party.Job == null || party.Job.Expedition == null ? "-" : "exist")}";
                    if (s != null) s.Add(ss);
                    return;
                }
                else if (this.CurrentJob == party.Job && party.Job.canReturn && party.Job.canExit(this.RefID))
                {
                    this.FactionManager.RemoveFromParty(party);
                    ChangeCurrentJob();
                    if (log) ss += "Exiting party exploration job " + party.FactionDisplayName + "" + party.Job.DisplayName;
                    if (s != null) s.Add(ss);
                    return;
                }
                else if (party.Job != null && this.CurrentJob != party.Job && !party.Job.ShouldRest(this))
                {
                    ChangeCurrentJob(party.Job);
                    if (log) ss += "Changing job to party exploration job " + party.FactionDisplayName + "" + party.Job.DisplayName;
                    if (s != null) s.Add(ss);
                    return;
                }
                else if (party.Job.hasActivePackge(this.RefID))
                {
                    // be careful actorjobcomplete list, but here not necessary as camp ignore the list
                    if (log) ss += "working on party exploration job " + party.FactionDisplayName + "" + party.Job.DisplayName;
                    if (s != null) s.Add(ss);
                    return;
                }
                else if (party.Job.ShouldRest(this))
                {
                    if (log) ss += "exploration shouldRest? TRUE ||";
                    if (s != null) s.Add(ss);
                }
                else
                {
                    // be careful actorjobcomplete list, but here not necessary as camp ignore the list
                    if (log) ss += $"working on party exploration job, inCooldown? {party.Job.HasCooldown()} or returning? {party.Job.status == Job_Expedition.ExpeditionStatus.returning}, faction {party.FactionDisplayName} {party.Job.DisplayName}";
                    if (s != null) s.Add(ss);
                    return;
                }
            }
            else if (FactionManager.isPartyLocked)
            {
                Debug.LogError($"Error party locked and hasExpeditionSet[{party.hasExpeditionSet}] !isResting[{!party.Job.isResting}] !skipTryGetJob[{!party.skipTryGetJob(this)}]");
            }
        }*/


        /*
        if (currentScheduleCOM != null && currentScheduleCOM.ID != "com_furniture_sleep")
        {   // if current schedule has available job (exclude sleep)

            // first get command by ID, if command 
            // first check if chara is already doing related job == currentjob exist
            if (CurrentJob != null && !resetJob && (CurrentJob.hasActivePackge(RefID, currentScheduleCOM.ID) || (CurrentJob.allusableCOMs.Contains(currentScheduleCOM) && CurrentJob.hasActivePathing(RefID))))
            {   // if current is of same type as schedule, dont do anything. 

                if (s != null) s.Add(ss);
                return;
            }
            else if (currentJobFaction != null)
            {   // current job is null, or current job is not schedule

                // at this point we know the previous job can be break
                //foreach (Manageable faction in FactionManager.Factions)
                //{   // get closest schedule job
                List<Job_Furniture> possibleJobs = currentJobFaction.GetValidJobs_Jobs(this, currentHour, ref ss, true);
                if (possibleJobs != null && possibleJobs.Count > 0)
                {
                    Job job = possibleJobs[0];
                    var targetID = ((job == null || currentScheduleCOM == null) ? "" : currentScheduleCOM.ID);
                    if (log) ss += "Changing job to faction "+ currentJobFaction.FactionDisplayName+"" + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]");
                    ChangeCurrentJob(job, targetID);

                    if (s != null) s.Add(ss);
                    return;
                }
               // }
            }
        }*/
        /*
        if (shouldRest && TryFindNonJobByTag(resetJob, "rest", currentLocaleFaction, currentHour, ref ss, log, s, new NonJobSearchWrapper(false, true, true)))
        {
            if (s != null) s.Add(ss);
            return;
        }*/
        /*
        if ((isAnimal || isCreature) && !scr_System_CentralControl.current.isSafeMode && isRestrained)
        {        // try find interaction job (rape job)
            if (CurrentJob != null && !resetJob)
            {
                //Debug.LogError("Animal find job, current job is not null");
                if (CurrentJob.allusableCOMs.Find(x => x.comTags.Contains("sex")) != null)
                {
                    if (log) ss += "|already in sex job|";
                    if (s != null) s.Add(ss);
                    return;
                }
                else if (CurrentJob.allusableCOMs.Find(x => x.comTags.Contains("initSex")) != null)
                {
                    if (log) ss += "|trying to initiate sex|";
                    if (s != null) s.Add(ss);
                    return;
                }
            }
            else if (Stats.Energy.ValuePercentile < 0.9 || Stats.Stamina.ValuePercentile < 0.9)
            {

            }
            else if (currentJobFaction != null)
            {
                //Debug.LogError("Animal looking for new target");
                List<Job_CharaCOM> possibletargets = new List<Job_CharaCOM>();

                //foreach (Manageable faction in FactionManager.HomeFactions)
                possibletargets.AddRange(currentJobFaction.GetValidCharaCOMByTag(this, "initSex", ref ss));

                if (possibletargets.Count > 0)
                {
                    Job_CharaCOM interactionJob = Utility.GetRandomElement(possibletargets);
                    var existingJob = interactionJob == null ? null : interactionJob.Owner.CurrentJob;
                    if (existingJob != null && existingJob is Job_Sex_Group)
                    {
                        var existingSex = existingJob as Job_Sex_Group;
                        ChangeCurrentJob(existingSex);
                        if (log) ss += $"|joining existing Sexjob on {interactionJob.Owner.CallName}|";
                        if (s != null) s.Add(ss);
                        return;
                    }
                    else
                    {

                        ChangeCurrentJob(interactionJob, "com_interaction_initiateSex");
                        if (log) ss += $"|trying to initiate sex on {interactionJob.Owner.CallName} in room {interactionJob.ParentRoom.DisplayName}";
                        if (s != null) s.Add(ss);
                        return;
                    }

                }
            }


        }*/

        /*
        if (Jail != null && Jail.ownerJob != null)
        {
            ChangeCurrentJob(Jail.ownerJob, "", "rest");
            return;
        }*/
        /*
        else if (TryFindNonJobByTag(resetJob, "recreation", currentJobFaction, currentHour, ref ss, log, s, new NonJobSearchWrapper(true, false, true)))
        {
            if (s != null) s.Add(ss);
            return;
        }*/
        // if still no job, set to look for recreation
        // need to find : is there location restriction ? search currently at ?
        // include search : character currently at + home faction
        /*
    else if (TryFindNonJobByTag(resetJob, "rest", currentLocaleFaction, currentHour, ref ss, debugLog, s, new NonJobSearchWrapper(false, true, false)))
    {
        if (s != null) s.Add(ss);
        return;
    }*/

    }


    [JsonIgnore] public bool canEat { get {
            return this.hasStatKeyword("hunger") && this.Stats.GetStatValue("stats_derived_foodConsumption") >= 1 && timeSinceLastEat > 3; } }

    [JsonIgnore] public bool isSleeping { get
        {
            return Stats.GetStatusSeverityByStringMatch("chara_status_sleeping") > 0;
        } }
    [JsonIgnore] public bool hasSleepNeed
    {
        get
        {
            if (!this.hasStatKeyword("sleep")) return false;
            if (this.Stats.SleepHours < 1) return false;
            return true;
        }
    }

    /// <summary>
    /// Allow sleep but respect work schedule
    /// </summary>
    bool canSleep
    {
        get
        {
            if (this.Stats.GetStatusSeverityByStringMatch("chara_status_sleep_deprived") > 0) return true;
            if (this.Stats.Fatigued) return true;
            if (HasForceSleepTag) return true;
            return (hasSleepNeed && Stats.SleepHours > 0 && timeSinceLastSleep > Stats.SleepHours / 2);
        }
    }

    /// <summary>
    /// Allow sleep regardless of current work schedules
    /// </summary>
    bool forceSleep
    {
        get
        {
            // Already unconscious (any cause) - let them lie down regardless of schedule/time,
            // otherwise an unconscious player can never issue any command, including sleep,
            // and since time only advances on player command execution, that's a permanent hardlock.
            if (this.Stats.isConsciousnessUnconscious) return true;
            var induced = this.Stats.FindStatusByExactID("chara_status_inducedSleep");
            if (induced != null && induced.SeverityDisplayable) return true;
            if (HasForceSleepTag) return true;
            return false;
        }
    }

    /// <summary>Any active status (regular or EX) whose current variant carries the forceSleep tag.</summary>
    bool HasForceSleepTag { get { return Stats.hasStatusTag(StatsUtility.Stat_Tag_ForceSleep) || Stats.hasStatusEXTag(StatsUtility.Stat_Tag_ForceSleep); } }

    [JsonIgnore] public bool shouldSleep { get { return SleepAllowedNow(true); } }

    /// <summary>
    /// The player's sleep command gate: shouldSleep, except that the hours kept awake before an accepted session don't
    /// forbid it - the player is asked how long to sleep instead (PlayerSleepChoice). NPCs keep shouldSleep.
    /// </summary>
    [JsonIgnore] public bool canChooseSleep { get { return SleepAllowedNow(false); } }

    bool SleepAllowedNow(bool keepSessionWake)
    {
        if (forceSleep) return true;
        // active labor: stay on bed rest instead of leaving for scheduled sleep (forced sleep above still applies)
        if (ReproductionUtility.IsInIntenseLabor(this)) return false;
        if (!canSleep) return false;

        // check schedule
        //var returnval = hasSleepNeed && sleephours > 0 && timeSinceLastSleep > sleephours;
        //if (!returnval && RefID > 0) Debug.LogError($"{FirstName} cannot sleep! hasSleepNeed {hasSleepNeed}, sleephours > 0 {sleephours > 0}, timeSinceLastSleep {timeSinceLastSleep} > sleephours {sleephours} = {timeSinceLastSleep > sleephours}");
        //return hasSleepNeed && sleephours > 0 && timeSinceLastSleep > sleephours;

        // Party override: while in an ongoing expedition, the party sleep window is authoritative.
        // Personal schedule is bypassed; NPC sleeps iff the party window says so (and canSleep).
        if (!keepSessionWake && hasSleepNeed && Stats.SleepHours > 0
            && (Stats.Fatigued || Stats.GetStatusSeverityByStringMatch("chara_status_sleep_deprived") > 0))
        {
            var party = this.FactionManager.CurrentParty;
            if (party != null && (party.isActive || (party.Room != null && party.Room.RoomChara.Contains(this))))
            {
                return party.SleepHours.Contains(scr_System_Time.current.getCurrentTime().Hour);
            }
            return true;
        }
        return IsScheduleSleep(keepSessionWake);
    }

    [JsonIgnore] public bool isScheduleSleep { get { return IsScheduleSleep(true); } }

    /// <summary>The current hour is a sleep hour (party / own schedule); keepSessionWake: not within the wake-up time of an accepted session.</summary>
    bool IsScheduleSleep(bool keepSessionWake)
    {
        var party = this.FactionManager.CurrentParty;

        if (party != null && (party.isActive || party.Room.RoomChara.Contains(this)))
        {
            int currentHour = scr_System_Time.current.getCurrentTime().Hour;
            // if (RefID > 0) Debug.Log($"{FirstName} should sleep in party? {party.SleepHours.Contains(currentHour)} = current {currentHour} in [{String.Join(" ", party.SleepHours)}]");
            return party.SleepHours.Contains(currentHour);
        }
        else if (this.FactionManager.HasSleepSchedule)
        {
            var v = GetJobPost();
            // if (RefID > 0) Debug.Log($"{FirstName} should sleep in schedule? {v != null && v.comIDs.Contains("com_furniture_sleep")}");
            if (v == null || !v.comIDs.Contains("com_furniture_sleep")) return false;
            // the hours kept awake before an accepted recreation session (trip + getting up) are not slept in
            return !keepSessionWake || RecreationUtility.MinutesUntilSessionWake(this) > 0;
        }
        else return false;
    }

    /// <summary>
    /// UI tooltip explaining why canChooseSleep is currently false, including the exact failing condition,
    /// the character's current-hour schedule, and their scheduled sleep window.
    /// </summary>
    public string GetCannotSleepTooltip()
    {
        int currentHour = scr_System_Time.current.getCurrentTime().Hour;
        var party = this.FactionManager.CurrentParty;
        bool inActiveParty = party != null && (party.isActive || (party.Room != null && party.Room.RoomChara.Contains(this)));

        string reason;
        if (ReproductionUtility.IsInIntenseLabor(this))
        {
            reason = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_labor");
        }
        else if (!canSleep)
        {
            if (!hasSleepNeed || Stats.SleepHours <= 0)
            {
                reason = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_noNeed");
            }
            else
            {
                int minAwakeHours = (Stats.SleepHours / 2) + 1;
                reason = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_notTired")
                    .Replace("$hours$", minAwakeHours.ToString());
            }
        }
        else if (inActiveParty)
        {
            reason = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_partyWindow");
        }
        else if (!this.FactionManager.HasSleepSchedule)
        {
            reason = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_noSchedule");
        }
        else
        {
            reason = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_outsideWindow");
        }

        // Current schedule description
        string currentSchedule;
        if (inActiveParty)
        {
            currentSchedule = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_partySchedule")
                .Replace("$party$", party.FactionDisplayName);
        }
        else
        {
            var slot = this.FactionManager.CurrentJobPost(currentHour);
            string slotName = slot != null ? slot.Name : "";
            var faction = this.FactionManager.CurrentJobScheduleFaction(currentHour);
            if (string.IsNullOrWhiteSpace(slotName))
            {
                slotName = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_freeTime");
            }
            if (faction != null && !string.IsNullOrWhiteSpace(faction.FactionDisplayName))
            {
                currentSchedule = $"{slotName}（{faction.FactionDisplayName}）";
            }
            else
            {
                currentSchedule = slotName;
            }
        }

        // Scheduled sleep window
        var sleepMask = new bool[24];
        if (inActiveParty)
        {
            foreach (int h in party.SleepHours)
            {
                if (h >= 0 && h < 24) sleepMask[h] = true;
            }
        }
        else
        {
            this.FactionManager.FillScheduledSleepHours(sleepMask);
        }
        string sleepWindow = FormatHourRanges(sleepMask);

        string header = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep");
        string scheduleLine = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_currentSchedule")
            .Replace("$hour$", $"{currentHour:D2}:00")
            .Replace("$schedule$", currentSchedule);
        string windowLine = LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_sleepWindow")
            .Replace("$window$", sleepWindow);

        return $"{header}：{reason}\n{scheduleLine}\n{windowLine}";
    }

    static string FormatHourRanges(bool[] mask24)
    {
        int count = 0;
        int firstFalse = -1;
        for (int h = 0; h < 24; h++)
        {
            if (mask24[h]) count++;
            else if (firstFalse < 0) firstFalse = h;
        }
        if (count == 0) return LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip_cannotSleep_none");
        if (count == 24) return "00:00-24:00";

        var ranges = new List<string>();
        int offset = 1;
        while (offset <= 24)
        {
            int h = (firstFalse + offset) % 24;
            if (!mask24[h]) { offset++; continue; }
            int start = h;
            int len = 0;
            while (offset <= 24 && mask24[(firstFalse + offset) % 24])
            {
                len++;
                offset++;
            }
            int end = (start + len) % 24;
            ranges.Add($"{start:D2}:00-{end:D2}:00");
        }
        return String.Join(", ", ranges);
    }


    [JsonIgnore] public bool shouldRest { get
        {
            if (Stats.Stamina != null && Stats.Stamina.ValuePercentile < 0.5) return true;
            if (Stats.Energy != null && Stats.Energy.ValuePercentile < 0.5) return true;
            if (Stats.hasStatusEXTag(StatsUtility.Stat_Tag_ConsReduced)) return true;
            if (Stats.hasStatusTag(StatsUtility.Stat_Tag_NeedRest)) return true;
            return false;
        } }

    /// <summary>
    /// Abnormal condition compelling the character onto bed rest (any labor stage, including waiting for a C-section, or
    /// a status tagged requireBedRest such as post-birth recovery). Drives TryFindBedRestNode and gates
    /// com_furniture_rest_required and hospital admission. Not enforced on the player.
    /// </summary>
    [JsonIgnore] public bool requireBedRest { get
        {
            // not UtilityEX.IsInLabor: it skips Final_RequireHelp, which made a mother waiting for a C-section stop
            // needing bed rest - lost her hospital admission option, and TickLabor flipped her labor between waiting and
            // natural every hour without ever progressing
            if (!scr_System_CentralControl.current.isSafeMode && ReproductionUtility.IsCharaInLabor(this)) return true;
            if (Stats.hasStatusTag(StatsUtility.Stat_Tag_RequireBedRest)) return true;
            if (Stats.hasStatusEXTag(StatsUtility.Stat_Tag_RequireBedRest)) return true;
            return false;
        } }

    /// <summary>
    /// This check ideally should be more complex.
    /// </summary>
    [JsonIgnore] public bool isUndressed { get { return Body != null && HasFittingRedressCandidate(BodyEquipLayer.None); } }
    /// <summary>
    /// Something the character owns and should wear is not worn and fits an empty slot: an unworn inventory clothing
    /// item (layers the active outfit overrides excluded) or an unworn active outfit piece. See GetRedressCandidates.
    /// </summary>
    [JsonIgnore] public bool canRedress { get { return CanRedress(BodyEquipLayer.None); } }

    /// <summary> Redress(layer) would put something on (None = any layer) </summary>
    public bool CanRedress(BodyEquipLayer layer)
    {
        if (Body == null) return false;
        // an outfit toy piece that can get its toy now: only the full Redress fits toys (Character_Wardrobe.FitToyPieces)
        if (layer == BodyEquipLayer.None && Wardrobe?.HasFittableToyPiece() == true) return true;
        return HasFittingRedressCandidate(layer);
    }

    /// <summary> a clothing redress candidate fits an empty slot (no toy pieces - isUndressed reads clothes only) </summary>
    bool HasFittingRedressCandidate(BodyEquipLayer layer)
    {
        foreach (var item in GetRedressCandidates(layer))
        {
            if (!Body.IsEquipped(item.RefID) && Body.CanEquipWithoutReplacing(item)) return true;
        }
        return false;
    }
    [JsonIgnore] public bool shouldRedress { 
        get {
            // not while sleeping / about to sleep: going to bed strips or changes clothes anyway (Character_Wardrobe.PrepareForSleep)
            return canRedress && !FactionManager.isPartyLocked && !isSleeping && !shouldSleep;
            if (!canRedress) return false;
            foreach(var i in this.Inventory.Contents)
            {
                var comp = i.Comp_Equippable;
                if (comp != null && comp.equipLayer <= lastKnownLayer) return true;
            }
            return false;
        }
    }

    // body traces call for cleaning, not inflation (Docs/Body/Plan_InternalFluidFlow.md §8); same awake / free-to-move
    // gate as shouldRedress
    [JsonIgnore] bool canGoClean { get { return Body != null && !FactionManager.isPartyLocked && !isSleeping && !shouldSleep; } }
    /// <summary> Freshen Up: a trace on the head (face, mouth) a wash removes. Tolerance not checked (short trip) </summary>
    [JsonIgnore] public bool needsFaceClean { get { return canGoClean && Body.HasCleanableTraces(TraceCleanAction.Wash, Character_Body.HeadTags); } }
    /// <summary> restroom: a solid / liquid trace on the lower body or legs a wipe changes. Tolerance not checked (short trip) </summary>
    [JsonIgnore] public bool needsRestroom { get { return canGoClean && Body.HasCleanableTraces(TraceCleanAction.Wipe, Character_Body.LowerBodyTags, restroomTrip: true); } }
    /// <summary>
    /// shower: body dirtiness seen through stats_derived_cleanlinessSensitivity reaches stats_derived_cleaningThreshold -
    /// the same comparison a room gets before this character cleans it (TryFindPrivateRoomCleaning)
    /// </summary>
    [JsonIgnore] public bool needsShower
    {
        get
        {
            if (!canGoClean) return false;
            float threshold = Stats.GetStatValue("stats_derived_cleaningThreshold");
            if (threshold < 2) return false;
            var status = Body.BodyCleanliness(this);
            return status > Room_Instance.CleaningStatus.Clean && (int)status >= threshold;
        }
    }

    // ERA-05 D2. Adapt ERAOCG2 TRACHECK marks to current progression without storing
    // a second training history. A projected body shares the represented character's
    // training. Only pass a relationship directed from that character to the other actor.
    public int GetEraMark(EraMark type, Character_Relationship targetRel = null)
    {
        static int Tier(float value, int first, int second, int third) =>
            value >= third ? 3 : value >= second ? 2 : value >= first ? 1 : 0;

        int level;
        float bonus;
        switch (type)
        {
            case EraMark.Pleasure:
                var skills = Skills;
                int total = skills.LevelById("skill_sensitivity_V") + skills.LevelById("skill_sensitivity_A")
                    + skills.LevelById("skill_sensitivity_C") + skills.LevelById("skill_sensitivity_B")
                    + skills.LevelById("skill_sensitivity_W");
                level = Tier(total, 5, 10, 20);
                bonus = targetRel?.Desire ?? 0;
                break;
            case EraMark.Pain:
                level = Tier(Skills.GetExperience("experience_pain"), 50, 300, 1000);
                bonus = targetRel?.Fear ?? 0;
                break;
            case EraMark.Submission:
                level = SocialIdentity.Relationships?.CurrentPride switch
                {
                    PrideLevel.None => 3,
                    PrideLevel.Low => 2,
                    PrideLevel.Medium => 1,
                    _ => 0
                };
                bonus = targetRel == null ? 0 : targetRel.Trust + targetRel.Fear;
                break;
            case EraMark.Resistance:
                // Badwill is directed. High pride alone never implies hostility.
                level = 0;
                bonus = targetRel?.Badwill ?? 0;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type));
        }
        return Math.Min(3, level + Tier(bonus, 50, 100, 150));
    }

    public int GetEraMarkScore(Character_Relationship targetRel = null) =>
        GetEraMark(EraMark.Pleasure, targetRel) + GetEraMark(EraMark.Pain, targetRel)
        + GetEraMark(EraMark.Submission, targetRel) - GetEraMark(EraMark.Resistance, targetRel);

    public enum EraABL
    {
        Desire,
        Obedience,
        Lust,
        Masochism,
        Sadism,
        Technique,
        Service,
        Exposure,
        Masturbation,
        CumAddiction,
        SexAddiction
    }

    /// <summary>
    /// Centralized eraOCG2 ABL lookup mapped to MistERA skills/permissions so card events never hardcode ad-hoc substitutions.
    /// </summary>
    public int GetEraABL(EraABL type, Character_Trainable partner = null)
    {
        var id = SocialIdentity ?? this;
        int Skill(string skillId) => scr_System_Serializer.current != null ? id.GetSkillLevel(skillId) : 0;
        switch (type)
        {
            case EraABL.Desire:
            case EraABL.Lust:
            case EraABL.SexAddiction:
                return Skill("skill_addiction_sex");
            case EraABL.Obedience:
                int svc = Skill("skill_sexSkill_service");
                int perms = partner != null
                    ? PermissionService.CountGrantedPermissions(id, partner.SocialIdentity ?? partner) / 3
                    : 0;
                return Math.Max(svc, perms);
            case EraABL.Masochism:
                return Skill("skill_sexSkill_maso");
            case EraABL.Sadism:
                return Skill("skill_sexSkill_sado");
            case EraABL.Technique:
            case EraABL.Service:
                return Skill("skill_sexSkill_service");
            case EraABL.Exposure:
                return Skill("skill_sexSkill_exposure");
            case EraABL.Masturbation:
                return Skill("skill_addiction_masturbation");
            case EraABL.CumAddiction:
                return Skill("skill_addiction_cum");
            default:
                throw new ArgumentOutOfRangeException(nameof(type));
        }
    }

    /// <summary>
    /// Placeholder for the future abnormal-experience system; call sites record the source ID and description.
    /// </summary>
    public void AddAbnormalExperience(string abnExpID, string description)
    {
    }

    public SkillInstance GetSkill(string skillID) => Skills.GetSkill(skillID);
    public int GetSkillLevel(string skillID) => Skills.LevelById(skillID);

    [JsonProperty] private int interactionJobRef = -1;
    private Job_CharaCOM interactionJobPointer = null;
    [JsonIgnore] public Job_CharaCOM InteractionJob { get { if (interactionJobPointer == null) interactionJobPointer = scr_System_CampaignManager.current.FindJobInstanceByID(interactionJobRef) as Job_CharaCOM;
            return interactionJobPointer;
        } }

    [JsonIgnore] public bool interrupted = false;

    /// <summary>
    /// Wipe cached description
    /// </summary>
    public void NotifyJobStateChange()
    {
        this._cachedJobDescription = string.Empty;
    }

    protected string _cachedJobDescription = string.Empty;
    public string GetJobDescription()
    {
        if(_cachedJobDescription == string.Empty)
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Jobs) Debug.Log($"{FirstName} updating job description\n{this.isSleeping} {this.Stats.isConsciousnessUnconscious} {this.InteractionJob != null && this.InteractionJob.isActive} {this.CurrentJob != null}");
            if (this.isSleeping) _cachedJobDescription = LocalizeDictionary.QueryThenParse("chara_currentjob_sleeping");
            else if (this.Stats.isConsciousnessUnconscious) _cachedJobDescription = LocalizeDictionary.QueryThenParse("chara_currentjob_unconscious");
            else if (this.InteractionJob != null && this.InteractionJob.isActive) _cachedJobDescription = this.InteractionJob.GetJobDescription(RefID);
            else if (this.CurrentJob != null) _cachedJobDescription = this.CurrentJob.GetJobDescription(RefID);
            else _cachedJobDescription = LocalizeDictionary.QueryThenParse("chara_currentjob_none"); ;
        }
        //if (scr_System_CentralControl.current.LogPrefs.DLog_Jobs) Debug.Log($"{FirstName} getjobdescription {_cachedJobDescription}");
        return _cachedJobDescription;
    }

    public bool PostponeClimax()
    {
        return false;
    }



    public void RestoreAll(bool regenerateBody = false)
    {
        if (regenerateBody) Body.AddMissing();
        this.Stats.RestoreAll();
    }



    //public bool canBeFucked() { return (womb == null ? false : true) || (anus == null ? false : true) || (mouth == null ? false : true); }
    // instead check individual organ before

    public Character_Body Body = null;


    public BodyPart_Instance GetPartByEquipRef(int equiRef)
    {
        foreach(var part in Body.Body)
        {
            if (part.EquippedRefIDs.Contains(equiRef) || part.GetInternalByEquipRef(equiRef) != null) return part;
        }
        return null;
    }

    /// <summary>
    /// Put an item on. The item stays in the inventory (body slots only mark it worn); virtual outfit pieces
    /// (negative ids) come from the wardrobe.
    /// </summary>
    public bool EquipItem(int itemRefID, bool forceEquip = false)
        => RequestEquipItem(itemRefID, forceEquip);

    /// <param name="prep">an outfit fitting (Character_Wardrobe.FitToy): the item's fit event may prepare the toy first
    /// (EquipmentEventUtility.SetPrepStrings)</param>
    internal bool RequestEquipItem(int itemRefID, bool forceEquip, bool preserveProtected = false,
        BodyInternal_Instance target = null, Func<bool> stillWanted = null, Action<bool> finished = null,
        Character_Trainable initiator = null, bool prep = false)
    {
        var item = Body.ResolveEquip(itemRefID);
        var comp = EquipmentEventUtility.NormalizeConfigurableItem(item);
        if (comp == null) return false;
        if (comp.NeedsSlotConfig)
        {
            if (Body.IsEquipped(itemRefID)) return false;
            return EquipmentEventUtility.RequestSlotConfiguration(this, initiator, item, (_, chosenOrgan) =>
            {
                RequestEquipItem(itemRefID, forceEquip, preserveProtected, chosenOrgan, stillWanted, finished, initiator, prep);
            });
        }
        if (string.IsNullOrEmpty(comp.EquipEventID))
            return (stillWanted == null || stillWanted()) && CommitEquipItem(itemRefID, forceEquip, preserveProtected, target);
        if (Body.IsEquipped(itemRefID) || EquipmentEventUtility.IsCoolingDown(this, comp.EquipEventID)) return false;
        return EquipmentEventUtility.Request(this, comp.EquipEventID, true, item.DisplayName,
            () => Body.ResolveEquip(itemRefID) == item && (itemRefID < 0 || Inventory.Contains(item))
                && !Body.IsEquipped(itemRefID) && (stillWanted == null || stillWanted())
                && (target == null || Body.Internals.Contains(target)),
            () => CommitEquipItem(itemRefID, forceEquip, preserveProtected: true, target: target), finished,
            initiator: initiator, itemRefID: itemRefID, targetOrgan: target, prep: prep);
    }

    internal bool CommitEquipItem(int itemRefID, bool forceEquip = false, bool preserveProtected = false,
        BodyInternal_Instance target = null)
    {
        Item_Instance item = Body.ResolveEquip(itemRefID);

        if (item != null)
        {
            ItemComponent_Equippable comp = item.GetComp("ItemComponent_Equippable") as ItemComponent_Equippable;
            if (comp != null)
            {
                //Stats.RefreshAllStats(true);
                if (Body.EquipItem(itemRefID, comp.equipCount, forceEquip, preserveProtected, target))
                {
                    if (comp.ShowEquipSlotInName && item.boundEquipSlot == BodyPartEquipSlot.None && comp.equipSlot.Count == 1)
                        item.SetBoundEquipSlot(comp.equipSlot[0]);
                    NotePutOn(itemRefID);
                    Skills.RefreshAvailableSkillChecks();
                    if (comp.statModifiers.Count > 0) this.Stats.RefreshAllStats(true);
                    if (item.Comp_Vibrator != null)
                    {
                        this.Stats?.RefreshDeviceHolds();
                        scr_UpdateHandler.current?.EventHandler?.SyncDeviceSchedule(this, item, resetTimer: true);
                    }
                    this.PortraitManager.ClearHandlerCache();
                    // a dildo / plug put in ends the sex acts using the slots it now fills (slot-based, Plan_SexAutoUndress.md);
                    // the act lists change in the serial callback drain, never from inside the parallel update
                    if (comp.OccupiesCavity && CurrentJob is Job_Sex_Group scene)
                    {
                        var slots = new List<BodyPartEquipSlot>();
                        Body.CollectOrganSlotsOf(itemRefID, slots);
                        var handler = scr_UpdateHandler.current;
                        if (slots.Count > 0 && handler != null && handler.Updating) handler.AddEventCallback(() => scene.EndActsUsingSlots(this, slots));
                        else if (slots.Count > 0) scene.EndActsUsingSlots(this, slots);
                    }
                    return true;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                Debug.LogError($"Equipitem {item.DisplayName} failed on {FirstName}, target item does not have equip comp");
            }
        }
        else
        {
            Debug.LogError($"Equipitem {itemRefID} failed on {FirstName}, target item cannot be found");
        }
        return false;
    }

    


    public void TimestopStart()
    {
        if (this.isTemporaryActor) return;
        // Memorize chara current status if applicable

        if (!CanActInTimeStop)
        {
            this.Memory.TimestopStart();
            // timestop start kojo
            //Debug.Log($"{FirstName} cannot act in timestop");
            var rel = Relationships.FindRelationshipWith(scr_System_CampaignManager.current.Player);
            //var m = Relationships.Personality.GetKOJOMessage("OnTimestopStart", rel, new List<string>(), new List<string>());
            var kol = new KojoCollector(this, "OnTimestopStart");
            kol.LoadRel(rel);
            kol = Relationships.GetKOJOMessage_Suffix(kol, null);
            if (kol != null)
            {
                this.InteractionJob.m.AddKojo(kol);
                Debug.Log($"timestop start {kol.collect.message}");
            }

            this.InteractionJob.NotifyDescriptionsOutOfUpdate();
        }
    }

    public bool forbidGreeting = false;

    public void TimestopEnd()
    {
        if (this.isTemporaryActor) return;

        var mem = Memory.timestopMemory;
        if (mem != null)
        {
            List<string> tags = new List<string>();
            tags.Add("timestop");
            bool skip = false;

            // Check Climax
            if (!Body.isClimaxing())
            {
                if (Body.CheckClimax(this.InteractionJob.m))
                {
                    tags.Add("climax");
                }
            }
            else
            {
                tags.Add("climaxing");
            }
            
            // Check restraint
            if (this.FurnitureLockRef != mem.furnitureLock) tags.Add(this.FurnitureLockRef == -1 ? "unlocked" : "locked");
            
            // check location
            var currentRoomRef = scr_System_CampaignManager.current.GetCharaRoomInstance(this.RefID).RefID;
            if (currentRoomRef != mem.lastLocationRef) tags.Add("location_change");

            var pleasure = Stats.SexStimulation;
            var pain = Stats.Pain;
            var pleasureSeverity = pleasure == null ? 0 : (int)pleasure.Severity;
            var painSeverity = pain == null ? 0 : (int)pain.Severity;

            if (pleasureSeverity > mem.pleasureSeverity) tags.Add("pleasure");
            if (painSeverity > mem.painSeverity) tags.Add("pain");

            bool checkClothes = false;
            if (!Utility.ListEquals(mem.lastEquipRefs, EquippedItemRefs))
            {
                tags.Add("undressed");
                checkClothes = true;
            }
            
            foreach (var part in this.Body.Internals)
            {
                if (checkClothes && part.Base.exposedKojoID != "")
                {
                    var score = part.GetRevealingScore(BodyEquipLayer.None);
                    if (score < 1 && score < mem.exposedBodyRefs[part.baseID])
                    {
                        tags.Add(part.Base.exposedKojoID);
                        if (!tags.Contains("nudity")) tags.Add("nudity");
                    }
                }
                if (part.canContain)
                {
                    if ((int)part.CurrentlyContained > mem.container[part.baseID]) 
                    {
                        if (part.ContainsCum && !tags.Contains("cum")) tags.Add("cum");
                        if (part.isExtremelyExpanded)
                        {
                            tags.Add($"{part.baseID}_Expansion_Extreme");
                            tags.Add("Expansion_Extreme");
                            tags.Add("Expansion");
                        }
                        else if (part.isVisiblyExpanded)
                        {
                            tags.Add($"{part.baseID}_Expansion");
                            tags.Add("Expansion");
                        }
                    }
                }
            }
            Utility.DistinctInPlace(tags);


            if (tags.Count > 1)
            {
                if (!Body.isClimaxing() && Stats.isConsciousnessUnconscious) tags.Add("sleeping_noclimax");
                forbidGreeting = true;
            }

            if (tags.Count > 1) Debug.Log($"Timestop End, {FirstName} tags [{String.Join("|", tags)}]");

            var rel = Relationships.FindRelationshipWith(scr_System_CampaignManager.current.Player);
           // var m = Relationships.Personality.GetKOJOMessage("OnTimestopEnd", rel, tags, new List<string>());



            var kol = new KojoCollector(this, "OnTimestopEnd");
            kol.LoadRel(rel);
            kol.LoadSelfTags(this, tags);
            kol = Relationships.GetKOJOMessage_Suffix(kol, null);
            if (kol != null)
            {
                this.InteractionJob.m.AddKojo(kol);
                Debug.Log($"timestop start {kol.collect.message}");
            }

            this.InteractionJob.NotifyDescriptionsOutOfUpdate();

            // If something notable happened, interrupt the NPC's current job so they recheck what to do
            if (tags.Count > 1 && CurrentJob != null && CurrentJob.CanBeInterrupted)
            {
                ChangeCurrentJob(null);
            }
        }
        Memory.TimestopEnd();
        /*
         * first, change timestop toggle to resuming
         * 
         * then, call timestopend to all chara (do everything here)
         * - check climax (if resuming then call the resuming kojo)
         * then, change timestop toggle to normal
         */
    }




    /// <summary>
    /// Ends the sleep right now like a disturbed sleep (same debt as the sleep status reaching 0 severity in
    /// Character_StatsManager): the remaining sleep + ScheduledSleepMissingMinutes become chara_status_sleep_deprived,
    /// so shouldSleep stays true and the sleep node puts the character back to bed while it is still sleep time.
    /// No-op if not asleep. Used by the DisruptSleep execution.
    /// </summary>
    public void DisruptSleep()
    {
        DisruptSleep(null);
    }

    /// <summary>Same wake mechanics, but auto events and silent result batches retain notification output.</summary>
    public void DisruptSleep(EventInstance eventContext)
    {
        if (!isSleeping) return;
        var sleeping = Stats.GetStatusByStringMatch(StatsUtility.Status_Sleeping);
        float missing = (sleeping != null && sleeping.duration > 0 ? sleeping.duration : 0) + ScheduledSleepMissingMinutes;
        if (missing > 0) Stats.AddOrModStatus(StatsUtility.Status_SleepDeprived, missing, (int)(missing * 0.5f));
        ScheduledSleepMissingMinutes = 0;
        WakeUp(true, eventContext);
    }

    sealed class WakeupRequest
    {
        internal Character_Trainable owner;
        internal EventInstance context, notification;
        Job_Furniture bed;
        Room_Instance room;
        string bedName;
        List<Character_Trainable> bedmates, roommates;
        bool completed;

        internal WakeupRequest(Character_Trainable owner, EventInstance context = null)
        {
            this.owner = owner;
            this.context = context;
        }

        internal void Capture()
        {
            var campaign = scr_System_CampaignManager.current;
            bed = owner.FurnitureLocation;
            FurnitureOccupancyUtility.PruneStale(bed);
            if (bed != null && (bed.IsDivider || !bed.HoldsUnconscious || !bed.HasOccupant(owner.RefID))) bed = null;
            bedName = bed?.ParentInstance?.DisplayName ?? "";
            bedmates = bed == null ? new List<Character_Trainable>() : bed.OccupantRefs
                .Select(campaign.FindInstanceByID).Where(c => c != null && c != owner && c.FurnitureLocation == bed).Distinct().ToList();
            room = campaign.Map.FindRoomByChara(owner.RefID);
            roommates = room == null ? new List<Character_Trainable>() : new List<Character_Trainable>(room.RoomChara);
            bedtimeSexPartners = owner.Memory?.bedtimeSexPartnerRefs != null && owner.Memory.bedtimeSexPartnerRefs.Count > 0
                ? new HashSet<int>(owner.Memory.bedtimeSexPartnerRefs) : null;
        }

        HashSet<int> bedtimeSexPartners;

        internal void Bind(List<WakeupRequest> batch)
        {
            // Only conscious, successfully prepared wakes share a scene. No bed means a singleton, not a room group.
            var group = batch.Where(r => r == this || r.notification != null && !r.owner.Stats.isConsciousnessUnconscious
                    && !r.owner.Stats.isSleeping && bed != null && r.bed == bed)
                .Select(r => r.owner).Distinct().OrderBy(c => c.RefID).ToList();
            var player = scr_System_CampaignManager.current.Player;
            var leader = group.Contains(player) ? player : group[0];
            bool Awake(Character_Trainable c) => c != null && !c.Stats.isConsciousnessUnconscious && !c.Stats.isSleeping;
            notification.Targets["waking_group"] = group;
            notification.Targets["waking_together"] = group.Where(c => c != owner).ToList();
            notification.Targets["still_sleeping"] = bedmates.Where(c => c.Stats.isSleeping && !group.Contains(c)).ToList();
            notification.Targets["awake_bedmates"] = bedmates.Where(c => Awake(c) && !group.Contains(c)).ToList();
            notification.Targets["awake_roommates"] = roommates.Where(c => c != owner && Awake(c)
                && !bedmates.Contains(c) && !group.Contains(c)
                && scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID) == room
                && MapUtility.CanSee(owner, c)).Distinct().ToList();   // not those behind a stall's door
            notification.Targets["wake_scene_leader"] = new List<Character_Trainable> { leader };
            notification.Targets["wake_followers"] = group.Where(c => c != leader).ToList();
            notification.Targets["wake_tired"] = group.Where(c => c.Stats.HasStatusByStringMatch(StatsUtility.Status_SleepDeprived)).ToList();
            notification.Targets["wake_rested"] = group.Where(c => !c.Stats.HasStatusByStringMatch(StatsUtility.Status_SleepDeprived)).ToList();
            notification.AppendStrings["wakeBedName"] = new List<string> { bedName };
            if (bedtimeSexPartners != null && bedtimeSexPartners.Count > 0)
            {
                var matchedPartners = group.Where(c => c != owner && bedtimeSexPartners.Contains(c.RefID)).ToList();
                if (matchedPartners.Count > 0)
                {
                    notification.Targets["wake_bedtime_sex_partners"] = matchedPartners;
                    notification.AppendStrings["wake_after_bedtime_sex"] = new List<string> { "true" };
                }
            }

            // The shared wake replaces today's first greeting, only for actual conscious waking bedmates.
            if (group.Count >= 2 && Awake(owner))
            {
                foreach (var other in group.Where(c => c != owner))
                {
                    var fromOwner = owner.Relationships.FindRelationshipWith(other);
                    var fromOther = other.Relationships.FindRelationshipWith(owner);
                    owner.Relationships.SetKojoVariable(true, fromOwner, "dailyGreeting",
                        Math.Max(1, owner.Relationships.GetKojoVariable(true, fromOwner, "dailyGreeting")));
                    other.Relationships.SetKojoVariable(true, fromOther, "dailyGreeting",
                        Math.Max(1, other.Relationships.GetKojoVariable(true, fromOther, "dailyGreeting")));
                    // The wake scene itself supplies this pair's greeting; replay only unrelated meetings.
                    greetingWakeBatch?.greetings.Remove((owner, other));
                    greetingWakeBatch?.greetings.Remove((other, owner));
                }
            }
        }

        internal void Dispatch()
        {
            try { DispatchWakeupNotification(notification, context); }
            catch
            {
                try { notification.Terminate("exception while dispatching wake notification"); }
                finally { notification.CompleteCallbacks(); }
                throw;
            }
            finally { Complete(); }
        }

        internal void Complete()
        {
            if (completed || notification == null) return;
            completed = true;
            try { owner.Stats.RefreshAllStats(); }
            finally
            {
                try { owner.Memory.ConsciousnessRegained_End(); }
                finally { owner.wakeupInProgress = false; }
            }
        }
    }

    static NaturalWakeBatch naturalWakeBatch;
    static NaturalWakeBatch greetingWakeBatch;

    internal static bool DeferNaturalWakeGreeting(Character_Trainable self, Character_Trainable target)
    {
        var batch = greetingWakeBatch;
        if (batch == null || !(self.Stats.isSleeping || target.Stats.isSleeping
            || batch.requests.Any(r => r.owner == self || r.owner == target))) return false;
        batch.greetings.Add((self, target));
        return true;
    }

    /// <summary>Only natural WakeUp(false) requests during this minute's observers are collected.</summary>
    internal static IDisposable BeginNaturalWakeBatch() => new NaturalWakeBatch();

    sealed class NaturalWakeBatch : IDisposable
    {
        readonly NaturalWakeBatch previous = naturalWakeBatch;
        readonly NaturalWakeBatch previousGreetings = greetingWakeBatch;
        internal readonly List<WakeupRequest> requests = new List<WakeupRequest>();
        internal readonly HashSet<(Character_Trainable self, Character_Trainable target)> greetings = new HashSet<(Character_Trainable, Character_Trainable)>();
        bool disposed;
        bool greetingsReleased;

        internal NaturalWakeBatch() { naturalWakeBatch = this; greetingWakeBatch = this; }

        void ReleaseGreetings()
        {
            if (greetingsReleased) return;
            greetingsReleased = true;
            greetingWakeBatch = previousGreetings;
            foreach (var pair in greetings)
            {
                try { scr_System_CampaignManager.current.Map.ReplayWakeGreeting(pair.self, pair.target); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            // Notification dispatch can advance time or wake another actor reentrantly. Those are separate scopes.
            naturalWakeBatch = null;
            try
            {
                if (requests.Count == 0) return;
                var ready = new List<WakeupRequest>();
                foreach (var request in requests)
                {
                    if (!ReferenceEquals(request.owner.pendingNaturalWake, request) || !request.owner.Stats.isSleeping) continue;
                    try { request.Capture(); ready.Add(request); }
                    catch (Exception ex) { Debug.LogException(ex); }
                }
                foreach (var request in ready)
                {
                    if (!ReferenceEquals(request.owner.pendingNaturalWake, request) || !request.owner.Stats.isSleeping) continue;
                    try { request.owner.WakeUp(true, null, request); }
                    catch (Exception ex) { Debug.LogException(ex); }
                }
                // Bind every snapshot before the first LoadNext/validator/callback can change the world.
                var bound = new List<WakeupRequest>();
                foreach (var request in ready)
                {
                    if (request.notification == null) continue;
                    try { request.Bind(ready); bound.Add(request); }
                    catch (Exception ex) { Debug.LogException(ex); }
                }
                // FullRest/bed exit/AP mechanics may have requested greetings before the group was knowable.
                ReleaseGreetings();
                ScheduleWakeupNotifications(bound);
            }
            finally
            {
                foreach (var request in requests)
                {
                    if (ReferenceEquals(request.owner.pendingNaturalWake, request))
                    {
                        request.owner.pendingNaturalWake = null;
                        request.owner.queuedWakeup = false;
                    }
                    try { request.Complete(); }
                    catch (Exception ex) { Debug.LogException(ex); }
                }
                naturalWakeBatch = previous;
                ReleaseGreetings();
            }
        }
    }

    static void ScheduleWakeupNotifications(List<WakeupRequest> requests)
    {
        // Shared target bindings would otherwise make queued notifications conflict with each other.
        // Trampoline synchronous completion; an asynchronous completion owns the remaining requests.
        int next = 0;
        bool dispatching = false, resume = false;
        void DispatchNext()
        {
            if (dispatching) { resume = true; return; }
            dispatching = true;
            try
            {
                do
                {
                    resume = false;
                    if (next == requests.Count) break;
                    var activeWake = scr_UpdateHandler.current.EventHandler.activeEvents
                        .FirstOrDefault(ev => ev.CurrentEventID == "OnCharaWakeUp");
                    if (activeWake != null)
                    {
                        activeWake.OnCompleted(DispatchNext);
                        break;
                    }
                    var request = requests[next++];
                    request.notification.OnCompleted(DispatchNext);
                    try { request.Dispatch(); }
                    catch (Exception ex) { Debug.LogException(ex); }
                } while (resume);
            }
            catch
            {
                // Also release requests owned by an asynchronous continuation if dispatch cannot proceed.
                foreach (var request in requests)
                {
                    try { request.Complete(); }
                    catch (Exception ex) { Debug.LogException(ex); }
                }
                throw;
            }
            finally { dispatching = false; }
        }
        DispatchNext();
    }

    static EventInstance CreateWakeupNotification(Character_Trainable self, EventInstance context)
    {
        bool suppress = context != null && (context.EntryResultsSilentActive || MessageCollect.PresentationSuppressed);
        bool contained = context != null && (context.silent || suppress);
        var notification = new EventInstance(self, "OnCharaWakeUp", "", immediateInit: false);
        if (contained)
        {
            // Set silent before LoadNext: validation failure must not touch the normal EventManager either.
            notification.silent = true;
            notification.SilentSink = suppress ? null : context.SilentSink;
            notification.message = suppress ? context.message
                : new MessageCollect(true, false) { accumulateExperience = true };
        }
        return notification;
    }

    static void EmitWakeupReaction(EventInstance notification, MessageCollect_KojoEntry message)
    {
        if (notification.silent)
        {
            if (notification.SilentSink != null) message?.DumpMessage(notification.SilentSink.Tooltips);
        }
        else scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog(message));
    }

    static void CollectWakeupJob(EventInstance notification, Job job)
    {
        if (!notification.silent) { job.NotifyDescriptionsOutOfUpdate(); return; }
        job.m.exp.AddRelevantChara(job.actorRefID);
        job.m.exp.AddRelevantChara(job.actorJobComplete);
        job.m.exp.AddRelevantChara(job.actorRemove);
        if (ReferenceEquals(notification.message, job.m)) return;
        if (notification.SilentSink != null) notification.SilentSink.Capture(job.m);
        else notification.message.Merge(job.m);
    }

    static void DispatchWakeupNotification(EventInstance notification, EventInstance context)
    {
        if (!notification.silent)
        {
            if (notification.Self != null)
                scr_System_CampaignManager.current?.Map?.MarkCharaWakeupDirty(notification.Self.RefID);
            notification.LoadNext("OnCharaWakeUp", "");
            if (!notification.isValid || !scr_UpdateHandler.current.EventHandler.StartEvent(notification, false))
                notification.CompleteCallbacks();
            return;
        }

        bool suppress = ReferenceEquals(notification.message, context.message);
        try
        {
            using (suppress ? MessageCollect.SuppressPresentation(notification.message) : null)
            {
                notification.LoadNext("OnCharaWakeUp", "");
                int steps = 0;
                while (notification.canRun && steps++ < ExpeditionSilentRunner.MaxSteps) notification.Start();
                if (notification.canRun) notification.Terminate("contextual wake notification exceeded step limit");
            }
        }
        finally
        {
            // A batch owns this collector and its one final summary. Never drain or clear it here.
            if (!suppress)
            {
                try { notification.SilentSink?.Capture(notification.message); }
                finally { notification.message.Clear(); }
            }
        }
    }

    /// <summary>
    /// Natural requests join the current minute's batch, or queue the legacy wake event outside a minute tick.
    /// Immediate/contextual wakes execute now with a singleton notification context.
    /// </summary>
    public void WakeUp(bool immediate)
    {
        WakeUp(immediate, null);
    }

    void WakeUp(bool immediate, EventInstance eventContext, WakeupRequest request = null)
    {
        if (wakeupInProgress) return;
        if (!immediate) 
        {
            if (!queuedWakeup)
            {
                queuedWakeup = true;
                if (naturalWakeBatch != null)
                {
                    pendingNaturalWake = new WakeupRequest(this);
                    naturalWakeBatch.requests.Add(pendingNaturalWake);
                }
                else scr_UpdateHandler.current.EventHandler.StartEvent(this, "QueuedWakeupEvent", "", RefID == 0);
            }
            return;
        }

        pendingNaturalWake = null;
        queuedWakeup = false;
        // A queued event/request must not wake an actor again after a forced wake consumed it.
        if (!Stats.isSleeping && Memory.consciousnessMemory == null) return;
        bool deferred = request != null;
        request ??= new WakeupRequest(this, eventContext);
        if (!deferred) request.Capture();
        wakeupInProgress = true;
        try
        {
            ApplyWakeup(request);
            if (request.notification == null) wakeupInProgress = false;
            // A queued presentation must not retain the old consciousness snapshot/guard across a new sleep.
            else if (deferred) request.Complete();
            else
            {
                request.Bind(new List<WakeupRequest> { request });
                request.Dispatch();
            }
        }
        catch
        {
            try { request.Complete(); }
            finally { wakeupInProgress = false; }
            throw;
        }
    }

    void ApplyWakeup(WakeupRequest request)
    {
            //Debug.LogError("Wakeup immediate!");
            // IF SLEEP DEPRIVED, IT IS ALREADY ADDED PRIOR TO THIS POINT (ON CALLING WakeupPrep)
            this.Stats.RemoveStatusByStringMatch("chara_status_sleeping");
            // sex scenes heard while asleep: the queue ends (the player is told if one still goes on)
            SleepDisturbanceUtility.OnWokeUp(this);
            SleepUntilRested = false;
            // Debug.Log($"Chara wake up at conscious {this.Stats.Consciousness.Severity}");
            List<Character_Relationship> accepted = new List<Character_Relationship>();
            List<Character_Relationship> refused = new List<Character_Relationship>();

            if (!this.Stats.isConsciousnessUnconscious)
            {
                // gets up from the bed / sofa that kept them (unless still unable to move); a divider (booth, stall) is still where they are
                var lyingIn = FurnitureLocation;
                if (lyingIn != null && !lyingIn.IsDivider && canMove) FurnitureOccupancyUtility.Leave(this, OccupancyReason.Wake);

                var memInst = new MemInstance(new List<int>(), new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.None, LocalizeDictionary.QueryThenParse("ui_entry_memory_sleep_end"));
                var memEntry = this.Memory.AddEntry(memInst, new List<string>() { "forbidMerge" });

                if (!memEntry.explicitTitleOverride && memEntry.descriptionOverride == null)
                    memEntry.entryDescription = memInst.description;
                // re-check every AP
                UtilityEX.GetAPsFrom(this, out List<ActionPackage> aps);

                var wakeupEV = CreateWakeupNotification(this, request.context);
                var callbacks = new List<Action>();
                var appends = new List<Action>();

                List<Job> jobLists_refuse = new List<Job>();
                var refusedBy = new Dictionary<Job, List<Character_Trainable>>();
                var forcedBy = new List<Character_Trainable>();
                List<Job> jobLists_accept = new List<Job>();

                List<Action> apEventCollector = new List<Action>();

                // woken in a scene: decided once, by its own morality and lust (SleepSexUtility.DecideOnWake), instead of
                // re-rolling each act done to it (user 2026-12-10)
                var wakeScene = CurrentJob as Job_Sex_Group;
                Character_Trainable wakeOther = null;
                var wakeAnswer = wakeScene == null ? SleepSexUtility.WakeAnswer.None
                    : SleepSexUtility.DecideOnWake(wakeScene, this, out wakeOther);
                if (wakeAnswer == SleepSexUtility.WakeAnswer.None) wakeScene = null;
                bool wakeStays = wakeAnswer == SleepSexUtility.WakeAnswer.Accepted || wakeAnswer == SleepSexUtility.WakeAnswer.Reversed;

                foreach (var ap in aps)
                {
                    // Retained execution history is not a live action to reconsider on waking.
                    if (ap.Duration <= 0) continue;
                    if (wakeScene != null && ap.job == wakeScene)
                    {
                        // decided above: kept as they are when woken stays willingly; otherwise dropped quietly - the
                        // decision's own reaction (below) carries the consequences, and a forcer re-picks its acts
                        if (!wakeStays)
                        {
                            ap.DisablePackage();
                            scr_System_CampaignManager.current.Unregister(ap);
                            ap.job.RemovePackage_Current(ap);
                        }
                        continue;
                    }
                    // A sleep package whose other doers are all unconscious never ticked while this actor slept (Tick needs a
                    // conscious doer) and holds no answers - re-requesting it accepts vacuously and it later resolves as a
                    // refusal. A sleep package this actor is only a receiver of was someone lying down next to them while
                    // asleep - accepting it on waking would put them straight back to sleep when it resolves. Waking up ends
                    // either quietly: no execution, no refusal event (natural OnWakeUp path below); its doers re-plan sleep.
                    if (IsFrozenSleepPackage(ap) || (ap.targetCOM != null && ap.targetCOM.isSleepCOM && !ap.DoerRefs.Contains(RefID)))
                    {
                        ap.DisablePackage();
                        scr_System_CampaignManager.current.Unregister(ap);
                        ap.job.RemovePackage_Current(ap);
                        continue;
                    }
                    var result = ap.retryRequest(this, "justWokenUp");

                    if (!result)
                    {
                        if (!jobLists_refuse.Contains(ap.job)) jobLists_refuse.Add(ap.job);
                        // who was acting on this actor: on waking up refusing, their morality may force it (SleepSexUtility.TryForceOnWake)
                        if (ap.job is Job_Sex_Group)
                        {
                            if (!refusedBy.TryGetValue(ap.job, out var by)) refusedBy[ap.job] = by = new List<Character_Trainable>();
                            foreach (var d in ap.doer) if (d != null && d != this && !by.Contains(d)) by.Add(d);
                        }
                        //Debug.LogError($"Wakeup revalidating ap {ap.targetCOM.displayName} on {this.FirstName}, isDoer {ap.doer.Contains(this)} isReceiver {ap.receiver.Contains(this)}, result {result}");
                        //ap.ExecutePackageOutsideUpdate();
                        ap.ExecutePackageOutsideUpdate(wakeupEV.silent ? wakeupEV.message : null, eventCollector: apEventCollector);
                        if (wakeupEV.silent || ap.job.isVisibleToPlayer || ap.isOwnRoomVisibleToPlayer)
                            ap.job.CollectLogs(ap, wakeupEV.silent ? wakeupEV.message : null);

                        ap.DisablePackage();
                        scr_System_CampaignManager.current.Unregister(ap);
                        if (ap.job is Job_Sex_Group)
                        {
                            foreach(var ep in ap.ListEP)
                            {
                                var rel = ep.Relationship(this);
                                if (rel == null) continue;
                                if (refused.Contains(rel)) continue;
                                if (accepted.Contains(rel)) continue;

                                refused.Add(rel);
                            }
                            if (ap.ListEP.Count < 1) Debug.LogError("Erorr ap ep null");
                        }
                        ap.job.RemovePackage_Current(ap);
                    }
                    else
                    {
                        if (!jobLists_accept.Contains(ap.job)) jobLists_accept.Add(ap.job);
                        // Debug.Log($"Wakeup revalidating ap {ap.targetCOM.displayName} on {this.FirstName}, isDoer {ap.doer.Contains(this)} isReceiver {ap.receiver.Contains(this)}, result {result}");
                        if (ap.job is Job_Sex_Group)
                        {
                            //var rel = ap.GetRelationship(this);
                            foreach (var ep in ap.ListEP)
                            {
                                var rel = ep.Relationship(this);
                                if (rel == null) continue;
                                if (accepted.Contains(rel)) continue;

                                accepted.Add(rel);
                                refused.Remove(rel);
                            }
                            if (ap.ListEP.Count < 1) Debug.LogError("Erorr ap ep null");
                        }
                        if (wakeupEV.silent || ap.job.isVisibleToPlayer || ap.isOwnRoomVisibleToPlayer)
                            ap.job.CollectLogs(ap, wakeupEV.silent ? wakeupEV.message : null);
                    }
                }

                foreach (var job in jobLists_accept)
                {
                    callbacks.Add(() => CollectWakeupJob(wakeupEV, job));

                    if (jobLists_refuse.Contains(job)) jobLists_refuse.Remove(job);
                }

                foreach(var job in jobLists_refuse)
                {
                    if (job is Job_Sex_Group scene && refusedBy.TryGetValue(job, out var forcers)
                        && SleepSexUtility.TryForceOnWake(scene, this, forcers, out var forcer))
                    {
                        // refused, but one of them takes it by force: stays in the scene as its victim (reaction below)
                        if (!forcedBy.Contains(forcer)) forcedBy.Add(forcer);
                    }
                    else if (job is Job_Sex_Group)
                    {
                        var message = LocalizeDictionary.QueryThenParse("event_onNightAssaultFailed_jobD").Replace("$chara$", this.FirstName);
                        UtilityEX.StringReplace(ref message);
                        (job as Job_Sex_Group).FlagActorLeave(this.RefID, message);
                    }
                    callbacks.Add(() => CollectWakeupJob(wakeupEV, job));
                }

                // These deferred callbacks launch interactive OnAPRefuse events. Rejection mechanics above
                // still run, but an auto/batched wake must not enqueue those normal-UI follow-up choices.
                if (!wakeupEV.silent) callbacks.AddRange(apEventCollector);

                var selfTags = new List<string>();
                if (Memory == null || Memory.consciousnessMemory == null)
                {
                    Debug.LogError($"{FirstName} error no consciousness memory");
                }
                else if (!Utility.ListEquals(Memory.consciousnessMemory.lastEquipRefs, EquippedItemRefs))
                {
                    selfTags.Add("removedClothing");
                }
                bool foundCum = false;
                if (Memory != null && Memory.consciousnessMemory != null)
                {
                    foreach (var organ in this.Body.Internals)
                    {
                        if (foundCum) break;
                        if (!organ.canContain) continue;
                        int baseline = Memory.consciousnessMemory.container.TryGetValue(organ.baseID, out var b) ? b : 0;
                        if ((int)organ.CurrentlyContained > baseline && organ.ContainsCum)
                        {
                            selfTags.Add("cum");
                            foundCum = true;
                        }
                    }
                }

                // the scene woken up in (SleepSexUtility.DecideOnWake above): its outcome
                Character_Relationship reversedRel = null;
                var wakeOtherRel = wakeScene == null || wakeOther == null ? null : this.Relationships.FindRelationshipWith(wakeOther);
                if (wakeOtherRel != null)
                {
                    var scene = wakeScene;
                    switch (wakeAnswer)
                    {
                        case SleepSexUtility.WakeAnswer.Forced:
                            if (!forcedBy.Contains(wakeOther)) forcedBy.Add(wakeOther);
                            break;
                        case SleepSexUtility.WakeAnswer.Accepted:
                            if (!accepted.Contains(wakeOtherRel)) accepted.Add(wakeOtherRel);
                            refused.Remove(wakeOtherRel);
                            if (!jobLists_accept.Contains(scene)) jobLists_accept.Add(scene);
                            break;
                        case SleepSexUtility.WakeAnswer.Reversed:
                            reversedRel = wakeOtherRel;
                            if (!jobLists_accept.Contains(scene)) jobLists_accept.Add(scene);
                            break;
                        case SleepSexUtility.WakeAnswer.Refused:
                            if (!refused.Contains(wakeOtherRel)) refused.Add(wakeOtherRel);
                            var leaveMessage = LocalizeDictionary.QueryThenParse("event_onNightAssaultFailed_jobD").Replace("$chara$", this.FirstName);
                            UtilityEX.StringReplace(ref leaveMessage);
                            scene.FlagActorLeave(this.RefID, leaveMessage);
                            break;
                    }
                    callbacks.Add(() => CollectWakeupJob(wakeupEV, scene));
                }

                Character_Relationship forcedRel = null;
                if (forcedBy.Count >= 1)
                {
                    var forcerChara = Utility.GetRandomElement(forcedBy);
                    forcedRel = this.Relationships.FindRelationshipWith(forcerChara);
                }
                if (reversedRel != null)
                {
                    // woke up wanting it and took over (SleepSexUtility.DecideOnWake): no penalty for this actor, the one
                    // caught remembers it. CharaWakeup.json: the reaction is the scene, no everyday waking flavour
                    wakeupEV.AppendStrings["wake_after_assault"] = new List<string> { "reversed" };
                    var message = this.Relationships.Personality.GetKOJOMessage("OnNightAssaultReversed", reversedRel, selfTags, new List<string>());
                    if (message != null && message.message == "") message.message = $"(OnNightAssaultReversed: {FirstName})";
                    appends.Add(() => EmitWakeupReaction(wakeupEV, message));

                    memInst.targets = new List<int>() { reversedRel.TargetID };
                    memInst.description = LocalizeDictionary.QueryThenParse("memory_onNightAssaultReversed").Replace("$target$", reversedRel.Target.FirstName);
                    if (!memEntry.explicitTitleOverride && memEntry.descriptionOverride == null)
                        memEntry.entryDescription = memInst.description;
                    memEntry.ReEstablishParent(this);

                    var reversedMem = new MemInstance(new List<int>(), new List<string>(), "", -1, -1, true, Memory_Response.None, Memory_Attitude.None,
                        LocalizeDictionary.QueryThenParse("memory_onNightAssaultReversedBy").Replace("$target$", this.FirstName));
                    var reversedEntry = reversedRel.Target.Memory.AddEntry(reversedMem, new List<string>() { "forbidMerge" });
                    if (!reversedEntry.explicitTitleOverride && reversedEntry.descriptionOverride == null)
                        reversedEntry.entryDescription = reversedMem.description;
                }
                else if (forcedRel != null)
                {
                    // refused on waking, but forced on (SleepSexUtility.TryForceOnWake): the refusal's consequences, its own text
                    // CharaWakeup.json: no everyday waking flavour after this reaction (only who else is in the room)
                    wakeupEV.AppendStrings["wake_after_assault"] = new List<string> { "forced" };
                    var message = this.Relationships.Personality.GetKOJOMessage("OnNightAssaultForced", forcedRel, selfTags, new List<string>());
                    if (message != null && message.message == "") message.message = $"(OnNightAssaultForced: {FirstName})";
                    appends.Add(() => EmitWakeupReaction(wakeupEV, message));
                    var logger = wakeupEV.silent ? wakeupEV.message.exp
                        : scr_System_CampaignManager.current.isCharaVisibleToPlayer(this.RefID) ? scr_UpdateHandler.current.GetExpLogs() : null;
                    this.Relationships.IncreaseRelationshipWith(forcedRel.TargetID, RelationshipScoreType.Trust, -30, logger);
                    this.Relationships.IncreaseRelationshipWith(forcedRel.TargetID, RelationshipScoreType.Fear, 30, logger);

                    // Accept as in the failure branch: a refused-response entry would feed the room blacklist (MemoryBase.FillBlacklist)
                    memInst.ResetInternal(Memory_Response.Accept, Memory_Attitude.Hate);
                    memInst.targets = new List<int>() { forcedRel.TargetID };
                    memInst.description = LocalizeDictionary.QueryThenParse("memory_onNightAssaultForced").Replace("$target$", forcedRel.Target.FirstName);
                    memInst.AddMoodletScore(-2, -4, 0);
                    if (!memEntry.explicitTitleOverride && memEntry.descriptionOverride == null)
                        memEntry.entryDescription = memInst.description;
                    memEntry.Duration = Stats.MemoryLength * 10;
                    memEntry.ReEstablishParent(this);

                    var forcerMem = new MemInstance(new List<int>(), new List<string>(), "", -1, -1, true, Memory_Response.None, Memory_Attitude.None,
                        LocalizeDictionary.QueryThenParse("memory_onNightAssaultForcedOn").Replace("$target$", this.FirstName));
                    var forcerEntry = forcedRel.Target.Memory.AddEntry(forcerMem, new List<string>() { "forbidMerge" });
                    if (!forcerEntry.explicitTitleOverride && forcerEntry.descriptionOverride == null)
                        forcerEntry.entryDescription = forcerMem.description;
                }
                else if (accepted.Count >= 1)
                {
                    var randRel = Utility.GetRandomElement(accepted);
                    bool intimateOrPermitted = randRel.HasRelationshipType(SexualRelationshipTypeIDs)
                        || PermissionService.HasPermission(randRel, "permission_intimacy_high");
                    if (!intimateOrPermitted)
                    {
                        selfTags.Add("reluctant_assault");
                        var logger = wakeupEV.silent ? wakeupEV.message.exp
                            : scr_System_CampaignManager.current.isCharaVisibleToPlayer(this.RefID) ? scr_UpdateHandler.current.GetExpLogs() : null;
                        // Desire pushes passive/reluctant acceptance on the spot, but waking up to an
                        // unpermitted assault still instills Fear & Badwill that dominate once Desire subsides.
                        this.Relationships.IncreaseRelationshipWith(randRel.TargetID, RelationshipScoreType.Fear, 20, logger);
                        this.Relationships.IncreaseRelationshipWith(randRel.TargetID, RelationshipScoreType.Badwill, 15, logger);

                        memInst.ResetInternal(Memory_Response.Accept, Memory_Attitude.Dislike);
                        memInst.targets = new List<int>() { randRel.TargetID };
                        memInst.AddMoodletScore(-1, -2, 0);
                        memEntry.Duration = Stats.MemoryLength * 4;
                        memEntry.ReEstablishParent(this);
                    }
                    wakeupEV.AppendStrings["wake_after_assault"] = new List<string> { "success" };
                    var message = this.Relationships.Personality.GetKOJOMessage("OnNightAssaultSuccess", randRel, selfTags, new List<string>());
                    if (message != null && message.message == "") message.message = $"(OnNightAssaultSuccess: {FirstName})";
                    Debug.Log($"({FirstName}) detected night assault accept count {accepted.Count}, random select {randRel.TargetName}, reluctant={!intimateOrPermitted}, message {message.message}");
                    // Deferred twice on purpose: this closure only runs once ExecuteCallback("onWakeUp")
                    // invokes it (after OnCharaWakeUp's Line entry has already queued its own message via
                    // AddEventCallback), and queuing AddLog here rather than calling it directly keeps our
                    // message behind that already-queued one in eventCallbacks instead of jumping ahead of it.
                    appends.Add(() => EmitWakeupReaction(wakeupEV, message));
                }
                else if (refused.Count >= 1)
                {
                    var randRel = Utility.GetRandomElement(refused);
                    wakeupEV.AppendStrings["wake_after_assault"] = new List<string> { "failure" };
                    var message = this.Relationships.Personality.GetKOJOMessage("OnNightAssaultFailure", randRel, selfTags, new List<string>());
                    if (message != null && message.message == "") message.message = $"(OnNightAssaultFailure: {FirstName})";
                    Debug.Log($"({FirstName}) detected night assault refuse count {refused.Count}, random select {randRel.TargetName}, message {message}, apEventCollector {apEventCollector.Count}");
                    appends.Add(() => EmitWakeupReaction(wakeupEV, message));
                    // add moodlet, reduce relationship -> mod relationship record are from ep. or can we directly inject into updatehandler ?
                    // directly add explog to updatehandler's log
                    var relationship = randRel.Owner.Relationships;
                    var logger = wakeupEV.silent ? wakeupEV.message.exp
                        : scr_System_CampaignManager.current.isCharaVisibleToPlayer(this.RefID) ? scr_UpdateHandler.current.GetExpLogs() : null;
                    // fended off: wary of them, but no Trust lost (user 2026-12-10)
                    relationship.IncreaseRelationshipWith(randRel.TargetID, RelationshipScoreType.Fear, 30, logger);


                    memInst.ResetInternal(Memory_Response.Accept, Memory_Attitude.Hate);
                    memInst.targets = new List<int>() { randRel.TargetID };
                    memInst.description = LocalizeDictionary.QueryThenParse("memory_onNightAssaultFailed").Replace("$target$", randRel.Target.FirstName);
                    memInst.AddMoodletScore(-2, -4, 0);

                    if (!memEntry.explicitTitleOverride && memEntry.descriptionOverride == null)
                        memEntry.entryDescription = memInst.description;
                    memEntry.Duration = Stats.MemoryLength * 10;
                    memEntry.ReEstablishParent(this);

                    var memInst_2 = new MemInstance(new List<int>(), new List<string>(), "", -1, -1, true, Memory_Response.None, Memory_Attitude.None, LocalizeDictionary.QueryThenParse("memory_onNightAssaultCaught").Replace("$target$", randRel.Owner.FirstName));
                    var memEntry_2 = randRel.Target.Memory.AddEntry(memInst_2, new List<string>() { "forbidMerge" });
                    if (!memEntry_2.explicitTitleOverride && memEntry_2.descriptionOverride == null)
                        memEntry_2.entryDescription = memInst_2.description;
                }
                else if (jobLists_accept.Count >= 1)
                {
                    // Still legitimately part of a validated AP (e.g. an alternating multi-receiver
                    // position that only builds one EvaluationPackage per round, so this actor simply
                    // wasn't the one it landed on this tick) - stay attached, nothing happened to them
                    // this round that warrants a reaction message either way.
                }
                else
                {
                    // first check last memories if any conscious sex then let it go
                    // NO

                    var rel = this.Relationships.FindRelationshipWith(this);
                    var message = this.Relationships.Personality.GetKOJOMessage("OnWakeUp", rel, selfTags, new List<string>());
                    if (message != null && message.message == "") message.message = $"(OnWakeUp: {FirstName})";
                    //Debug.Log($"({FirstName}) no night assault, message {message}");
                    // add moodlet
                    if (selfTags.Count > 0)
                    {
                        
                        memInst.ResetInternal(Memory_Response.Accept, Memory_Attitude.Hate);
                        memInst.description = LocalizeDictionary.QueryThenParse("memory_onNightAssaultDiscover");
                        memInst.AddMoodletScore(selfTags.Count, (-selfTags.Count - 1) * 2, 0);

                        if (!memEntry.explicitTitleOverride && memEntry.descriptionOverride == null)
                            memEntry.entryDescription = memInst.description;
                        memEntry.Duration = Stats.MemoryLength * 10;
                        memEntry.ReEstablishParent(this);
                    }
                    else
                    {
                        memInst.ResetInternal(Memory_Response.Accept, Memory_Attitude.Neutral);
                    }
#if UNITY_EDITOR
                    Debug.Log($"{FirstName} wakes up naturally, trying to breaking from lingering job");
#endif
                    this.ChangeCurrentJob(null);
                }

                // Populate callbacks before any LoadNext/StartEvent can run synchronously. A natural batch
                // dispatches only after every actor's own wake mechanics and target bindings are ready.
                wakeupEV.FunctionCalls.Add("jobCallback", callbacks);
                if (wakeupEV.silent || this.InteractionJob.isVisibleToPlayer) wakeupEV.FunctionCalls.Add("onWakeUp", appends);
                request.notification = wakeupEV;

                // if exit job, then removeactor already called endongoingmemory
                // so, if last memory is ended and uncons, then, problem!



                /*
                 1. check underwear removal
                 2. check cum in mouth and vagina
                 3. check body stimulation level
                 */

                // if one job got all its ap refused, try leaving job
                // regardless of accept or refuse, job will have collected new kojo entries, need to manually log them outside of update loop.


                // end existing memory entry
                // check self status
            }

            // scr_UpdateHandler.current.FlushCollectedLogs(true, false);
    }

    /// <summary>ApplyWakeup: ap is a sleep package and every doer besides this waking actor is unconscious.</summary>
    bool IsFrozenSleepPackage(ActionPackage ap)
    {
        if (ap.targetCOM == null || !ap.targetCOM.isSleepCOM) return false;
        var doers = ap.DoerRefs;
        for (int i = 0; i < doers.Count; i++)
        {
            if (doers[i] == RefID) continue;
            var other = scr_System_CampaignManager.current.FindInstanceByID(doers[i]);
            if (other != null && !other.Stats.isConsciousnessUnconscious) return false;
        }
        return true;
    }

    private int ComputeSleepWindowMinutes()
    {
        var now = scr_System_Time.current.getCurrentTime();
        int currentHour = now.Hour;
        int currentMinute = now.Minute;
        var party = this.FactionManager.CurrentParty;
        if (party != null && (party.isActive || party.Room.RoomChara.Contains(this)))
        {
            int minutes = 0;
            for (int i = 0; i < Stats.SleepHours; i++)
            {
                if (party.SleepHours.Contains((currentHour + i) % 24))
                    minutes += i == 0 ? (60 - currentMinute) : 60;
                else
                    break;
            }
            return minutes;
        }
        else
        {
            int minutes = 0;
            for (int i = 0; i < Stats.SleepHours; i++)
            {
                int hour = (currentHour + i) % 24;
                int daysLookahead = (currentHour + i) / 24;
                var post = GetJobPost(hour, daysLookahead);
                if (post != null && post.comIDs.Contains("com_furniture_sleep"))
                    minutes += i == 0 ? (60 - currentMinute) : 60;
                else
                    break;
            }
            return minutes;
        }
    }

    /// <summary>Relationship types that count as an established sexual relationship.</summary>
    public static readonly string[] SexualRelationshipTypeIDs = new[]
    {
        "relationship_couple", "relationship_marriage", "relationship_fwb", "relationship_slave"
    };

    /// <summary>True when the character is at high lust (发情, chara_status_lust severity >= 2).</summary>
    [JsonIgnore]
    public bool IsHighLust
    {
        get
        {
            var lust = Stats?.Lust;
            return lust != null && lust.Severity >= 2f;
        }
    }

    /// <summary>
    /// IsHighLust without what ongoing stimulation adds (the chara_status_sex_* body-part statuses, decaying after a scene):
    /// the drive to go seek sex. A partner left aroused by a scene - e.g. a forced target who didn't climax - doesn't count
    /// as wanting someone new from that alone (user 2026-12-10). In-scene reads keep IsHighLust.
    /// </summary>
    [JsonIgnore]
    public bool IsHighRestingLust
    {
        get
        {
            var lust = Stats?.Lust;
            if (lust == null) return false;
            float stimulation = 0f;
            var statuses = Stats.StatusInstances;
            for (int i = 0; i < statuses.Count; i++)
            {
                var status = statuses[i];
                if (status?.ID == null || !status.ID.StartsWith(StimulationStatusPrefix, StringComparison.Ordinal)) continue;
                var mods = status.SeverityModifiers;
                for (int j = 0; j < mods.Count; j++)
                {
                    var mod = mods[j];
                    if (mod.statID == LustStatusID && mod.valueType == Stat_Modifier_Type.number) stimulation += mod.ValueFloat;
                }
            }
            var variants = lust.BaseRef.variants;
            float resting = Math.Clamp(lust.UnclampedSeverity - stimulation, variants[0].threshold, variants[variants.Count - 1].threshold);
            return resting >= 2f;
        }
    }
    const string StimulationStatusPrefix = "chara_status_sex_";
    const string LustStatusID = "chara_status_lust";

    /// <summary>
    /// Whether this character wants sex with target: requires non-null other character, safe mode off,
    /// sexual attraction (CanBeAttractedTo), and an established sexual relationship or high-intimacy permission.
    /// </summary>
    public bool WantSexWith(Character_Trainable target)
    {
        if (target == null || target == this) return false;
        if (scr_System_CentralControl.current != null && scr_System_CentralControl.current.isSafeMode) return false;
        var rel = Relationships?.PeekRelationshipWith(target);
        if (rel == null) return false;
        if (!rel.CanBeAttractedTo) return false;
        return rel.HasRelationshipType(SexualRelationshipTypeIDs) || rel.HasPermission_Intimacy_High();
    }

    /// <summary>How long a sleep starting now lasts (Character_Trainable.Sleep): Scheduled = clipped by the schedule and
    /// bookings; UntilRested = the full sleep need (the player's PlayerSleepChoice).</summary>
    public enum SleepLength { Scheduled, UntilRested }

    /// <summary>A sleep starting now, in minutes (PlanSleep) - one calculation for the player's question and Sleep itself.</summary>
    public struct SleepPlan
    {
        /// <summary>Minutes of sleep needed to be rested.</summary>
        public int needMinutes;
        /// <summary>SleepLength.Scheduled: clipped by the sleep window and the wake-up time of an accepted session.</summary>
        public int scheduledMinutes;
        /// <summary>SleepLength.UntilRested: the full need.</summary>
        public int naturalMinutes;
        /// <summary>False when a session's wake-up time has already passed - the schedule leaves no sleep at all.</summary>
        public bool scheduleAllowsSleep;
    }

    public SleepPlan PlanSleep()
    {
        var tired = Stats.GetStatusSeverityByStringMatch("chara_status_sleep_deprived");
        int windowMinutes = ComputeSleepWindowMinutes();

        int personalNeedMinutes = tired > 0
            ? (int)(Math.Min(Stats.SleepHours * 60, tired))
            : (int)(Stats.SleepHours * 60);

        int sleepHour;
        if (scr_System_CampaignManager.current.Player == this && windowMinutes == 0 && scr_System_CampaignManager.current.DebugMode)
        {
            // Player sleeping outside their assigned sleep hour (e.g. DEBUG-triggered):
            // skip a full night instead of only covering the accrued deprivation debt,
            // so a scheduled sleep that gets interrupted can still resume in sync with the party.
            sleepHour = Stats.SleepHours * 60;
        }
        else
        {
            sleepHour = windowMinutes > 0 ? Math.Min(personalNeedMinutes, windowMinutes) : personalNeedMinutes;
        }

        // up in time for an accepted recreation session: its start minus the trip + getting-up time
        bool allowsSleep = true;
        int sessionWake = RecreationUtility.MinutesUntilSessionWake(this);
        if (sessionWake != int.MaxValue)
        {
            allowsSleep = sessionWake > 0;
            sleepHour = Math.Min(sleepHour, Math.Max(1, sessionWake));
        }

        // up in time for a queued/gathering player expedition: 1-hour wake-up buffer before departure
        int expeditionWake = RecreationUtility.MinutesUntilExpeditionWake(this);
        if (expeditionWake != int.MaxValue)
        {
            allowsSleep = allowsSleep && expeditionWake > 0;
            sleepHour = Math.Min(sleepHour, Math.Max(1, expeditionWake));
        }

        // Player only: while a forceSleep status (e.g. postpartum/post-op recovery) is active, sleep straight
        // through its remaining duration instead of being capped at the usual sleep need. NPCs don't need
        // this - their sleep node keeps re-sleeping them while shouldSleep stays true.
        int forceSleepMinutes = 0;
        if (scr_System_CampaignManager.current.Player == this)
        {
            foreach (var status in Stats.StatusInstances)
            {
                if (status.duration > 0 && status.Tags.Contains(StatsUtility.Stat_Tag_ForceSleep))
                    forceSleepMinutes = Math.Max(forceSleepMinutes, status.duration);
            }
        }
        return new SleepPlan()
        {
            needMinutes = personalNeedMinutes,
            scheduledMinutes = Math.Max(sleepHour, forceSleepMinutes),
            naturalMinutes = Math.Max(personalNeedMinutes, forceSleepMinutes),
            scheduleAllowsSleep = allowsSleep,
        };
    }

    /// <summary>
    /// The player falling asleep now may be asked how long to sleep (PlayerSleepChoice.ShouldAsk): the player, conscious,
    /// not already asleep, no forced sleep. NPCs never are.
    /// </summary>
    public bool CanChooseSleepLength
    {
        get
        {
            if (scr_System_CampaignManager.current.Player != this) return false;
            return !forceSleep && !Stats.isConsciousnessUnconscious && !Stats.isSleeping && hasSleepNeed;
        }
    }

    /// <summary>
    /// The current sleep was chosen to last until rested (PlayerSleepChoice): no schedule or booking cuts it short
    /// (RecreationUtility.WakeForSessions / CutSleepFor). Set by every Sleep, cleared on waking.
    /// </summary>
    [JsonProperty] public bool SleepUntilRested = false;

    /// <param name="fixedMinutes">above 0: sleep exactly this long (the player sleeping until a companion's commitment -
    /// PlayerSleepChoice); wake-ups for sessions still apply unless length is UntilRested</param>
    public int Sleep(SleepLength length = SleepLength.Scheduled, int fixedMinutes = 0)
    {
        var plan = PlanSleep();
        int sleepHour = fixedMinutes > 0 ? fixedMinutes
            : length == SleepLength.UntilRested ? plan.naturalMinutes : plan.scheduledMinutes;
        SleepUntilRested = length == SleepLength.UntilRested;
        ScheduledSleepMissingMinutes = Math.Max(0, plan.needMinutes - sleepHour);
        RestlessWakeAt = -1;
        DisturbWakeAt = -1;

        Stats.AddOrModStatus("chara_status_sleeping", Stats.SleepDepth, sleepHour);
        Stats.RemoveStatusByStringMatch("chara_status_sleep_deprived");

        var memInst2 = new MemInstance(new List<int>() { }, new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.None, LocalizeDictionary.QueryThenParse("ui_entry_memory_sleep_begin"));
        this.Memory.AddEntry(memInst2, new List<string>() { "forbidMerge" });

        // sleep clothes on before the consciousness snapshot, so waking up doesn't read them as clothes removed in sleep
        Wardrobe?.PrepareForSleep();
        Memory.ConsciousnessLost_TryStart();

        if (scr_System_CampaignManager.current.Player == this)
        {
            scr_System_CampaignManager.current.party.DisbandParty();
        }
        else if (scr_System_CampaignManager.current.party.HasMember(this.RefID))
        {
            scr_System_CampaignManager.current.party.RemoveFromParty(this);
        }
        //Debug.Log($"{FirstName} sleep!");
        return sleepHour;
    }

    /// <summary>
    /// Conditions:<br/>
    /// - item above revealing filter, or is outer 
    /// - revealing less than armor, or allow unequip armor
    /// - not locked, or unequip lock
    /// </summary>
    /// <param name="itemRefID"></param>
    /// <param name="RevealingFilter"></param>
    /// <param name="unequipArmor"></param>
    /// <param name="unequipLocked"></param>
    /// <param name="takenOffBySelf">singleUse items: the wearer takes it off (not someone else) - a player wearer may then
    /// choose where a filled condom goes (SingleUseEquipUtility.ConsumeTakenOff)</param>
    public void UnequipItem(int itemRefID, int RevealingFilter = -1, bool unequipArmor = false, bool unequipLocked = false, bool takenOffBySelf = true)
        => RequestUnequipItem(itemRefID, RevealingFilter, unequipArmor, takenOffBySelf);

    internal bool RequestUnequipItem(int itemRefID, int revealingFilter = -1, bool unequipArmor = false,
        bool takenOffBySelf = true, Func<bool> stillWanted = null, Action<bool> finished = null,
        Character_Trainable initiator = null)
    {
        var item = Body.ResolveEquip(itemRefID);
        var comp = EquipmentEventUtility.NormalizeConfigurableItem(item);
        if (comp == null || string.IsNullOrEmpty(comp.UnequipEventID))
            return (stillWanted == null || stillWanted())
                && CommitUnequipItem(itemRefID, revealingFilter, unequipArmor, takenOffBySelf);
        if (!CanUnequip(comp, revealingFilter, unequipArmor)
            || !Body.IsEquipped(itemRefID) || EquipmentEventUtility.IsCoolingDown(this, comp.UnequipEventID)) return false;
        bool ownedInInventory = itemRefID >= 0 && Inventory.Contains(item);
        var locFaction = ownedInInventory ? CurrentRoom?.FactionOwner : null;
        return EquipmentEventUtility.Request(this, comp.UnequipEventID, false, item.DisplayName,
            () => Body.ResolveEquip(itemRefID) == item && Body.IsEquipped(itemRefID)
                && (stillWanted == null || stillWanted()),
            () => CommitUnequipItem(itemRefID, revealingFilter, unequipArmor, takenOffBySelf), finished, initiator,
            itemRefID,
            // an owned item (not an outfit piece) can also be discarded or transferred to the location faction
            ownedInInventory ? () => EquipmentEventUtility.DiscardToFloor(this, item) : (Action)null,
            locFaction?.Inventory != null ? () => EquipmentEventUtility.TransferToLocationFaction(this, item) : (Action)null,
            locFaction?.Inventory != null ? locFaction.FactionDisplayName : "",
            item.Comp_Vibrator != null ? () => EquipmentEventUtility.RequestDeviceConfig(this, initiator ?? this, item) : (Action)null);
    }

    bool CommitUnequipItem(int itemRefID, int RevealingFilter, bool unequipArmor, bool takenOffBySelf)
    {
        var instance = Body.ResolveEquip(itemRefID);
        var comp = instance?.Comp_Equippable;
        if (comp == null)
        {
            // dangling slot (item destroyed elsewhere): just clear it
            return Body.UnequipItem(itemRefID);
        }
        if (CanUnequip(comp, RevealingFilter, unequipArmor))
        {
            // the organ it was worn on, read before it comes off (filled condom discard / inserted bottle liquid transfer)
            var wornOrgan = (comp.singleUse || instance.Comp_Ingestible != null) ? Body.GetInternalByEquipRef(itemRefID) : null;
            // where it was worn, for the used item's note - read before it comes off
            string wornOn = comp.singleUse && !string.IsNullOrEmpty(comp.UsedItemNote)
                ? SingleUseEquipUtility.DescribeWornOn(this, itemRefID, wornOrgan) : "";
            // a strap-on coming off: what is worn on it (a condom) comes off first, used up like any taken-off condom
            var strapOrgan = instance.Comp_BodyInternal != null && instance.Comp_BodyInternal.AttachWhenEquipped ? instance.Comp_BodyInternal.internalInstance : null;
            if (strapOrgan != null)
            {
                var onStrap = new List<int>(strapOrgan.EquippedRefIDs);
                for (int i = 0; i < onStrap.Count; i++) CommitUnequipItem(onStrap[i], -1, true, takenOffBySelf);
            }
            // the item stays where it is owned (inventory / wardrobe); Redress puts it back on
            if (Body.UnequipItem(itemRefID))
            {
                NoteTakenOff(itemRefID);
                // off after all: a sex scene's auto-undress block on it is lifted (Plan_SexAutoUndress.md)
                (CurrentJob as Job_Sex_Group)?.ClearAutoUndressBlock(RefID, itemRefID);
                if (comp.statModifiers.Count > 0) this.Stats.RefreshAllStats(true);
                if (instance.Comp_Vibrator != null)
                {
                    this.Stats?.RefreshDeviceHolds();
                    scr_UpdateHandler.current?.EventHandler?.SyncDeviceSchedule(this, instance);
                }
                // inserted liquid container (beer can / wine bottle): pour any undigested liquid into the now-unsealed organ
                if (wornOrgan != null && wornOrgan.canContain && instance.Comp_Ingestible != null && instance.Comp_Ingestible.amount > 0f)
                    wornOrgan.TransferRemainingLiquidFromEquip(instance);
                Skills.RefreshAvailableSkillChecks();
                this.PortraitManager.ClearHandlerCache();
                // one-time use (condom / inserted bottle): used up when it comes off - destroyed, its used variant left on the floor
                if (comp.singleUse && itemRefID >= 0) SingleUseEquipUtility.ConsumeTakenOff(this, instance, comp, wornOrgan, takenOffBySelf, wornOn);
                return true;
            }
        }
        return false;
    }

    internal static bool CanUnequip(ItemComponent_Equippable comp, int revealingFilter = -1,
        bool unequipArmor = false)
    {
        return comp != null && ((int)comp.revealing >= revealingFilter || comp.equipLayer == BodyEquipLayer.Outer)
            && (comp.revealing < Revealing.Armored || unequipArmor);
    }


    /// <summary>
    /// default undress all<br/>
    /// will undress any item.revealing >= revealingfilter
    /// </summary>
    /// <param name="layer"></param>
    public void Undress(BodyEquipLayer layer = BodyEquipLayer.None, Revealing RevealingFilter = Revealing.Erotic,
        bool unequipArmor = false, bool unequipLocked = false, List<string> keepTags = null, bool skipWardrobeEventPieces = false)
    {
        if (layer == BodyEquipLayer.None)
        {
            //Undress(BodyEquipLayer.Shell, RevealingFilter, unequipArmor, unequipLocked);
            Undress(BodyEquipLayer.Outer, RevealingFilter, unequipArmor, unequipLocked, keepTags, skipWardrobeEventPieces);
            Undress(BodyEquipLayer.Inner, RevealingFilter, unequipArmor, unequipLocked, keepTags, skipWardrobeEventPieces);
            Undress(BodyEquipLayer.Skin, RevealingFilter, unequipArmor, unequipLocked, keepTags, skipWardrobeEventPieces);
        }
        else
        {
            foreach (BodyPart_Instance instance in Body.Body)
            {
                foreach (BodyPartEquipSlot slot in instance.availableSlots)
                {
                    if (instance.TryGetEquip(out var item, layer, slot))
                    {
                        if (skipWardrobeEventPieces && Wardrobe?.ManagesEquipmentEvent(item.RefID) == true) continue;
                        if (keepTags != null && keepTags.Count > 0 && item.Tags != null)
                        {
                            bool keep = false;
                            for (int k = 0; k < keepTags.Count; k++)
                                if (item.Tags.Contains(keepTags[k])) { keep = true; break; }
                            if (keep) continue;
                        }
                        UnequipItem(item.RefID, (int)RevealingFilter, unequipArmor, unequipLocked);
                    }
                }

            }
        }
    }

    public bool NeedUndress(BodyEquipLayer includeLayer, Revealing includeRating)
    {
        if (scr_System_CentralControl.current.isSafeMode) return false;

        foreach(var i in Body.EquippedItemRefs)
        {
            var comp = Body.ResolveEquip(i)?.Comp_Equippable;
            if (comp == null) continue;
            else if (comp.equipLayer <= includeLayer) continue;
            else if (comp.revealing < includeRating) continue;
            else
            {
               // Debug.LogError($"{FirstName} found undress target {item.DisplayName}, equiplayer {comp.equipLayer} < {includeLayer}, {comp.revealing} < {includeRating}");
                return true;
            }
        }
        return false;
    }
    public bool NeedUndress(COM_Requirements req, bool isdoer)
    {
        if (scr_System_CentralControl.current.isSafeMode) return false;
        var charareq = isdoer ? req.requirement.req_Doers : req.requirement.req_Receivers;

        
        if (charareq.requireUndressedTags.Count > 0)
        {
            if (Body.HasEquipByFilter(charareq.requireUndressedTags, charareq.clothingRequirement, charareq.minRevealingScore)) return true;
        }
        else if (charareq.clothingRequirement < BodyEquipLayer.Outer && NeedUndress(charareq.clothingRequirement, Revealing.Erotic)) return true;

        return false;
    }

    public void UndressAll(BodyEquipLayer upToLayer, Revealing RevealingFilter = Revealing.Erotic, bool unequipArmor = false, bool unequipLocked = false, List<string> keepTags = null)
    {
        for (var layer = BodyEquipLayer.Outer; layer > upToLayer; layer --)
        {
            Undress(layer, RevealingFilter, unequipArmor, unequipLocked, keepTags);
        }
    }

    public void Redress(BodyEquipLayer layer = BodyEquipLayer.None)
    {
        if (layer == BodyEquipLayer.None)
        {
            // the active outfit's sex toy pieces come from the inventory through their own fitting (Plan_OutfitSexToys.md)
            Wardrobe?.FitToyPieces();
            Redress(BodyEquipLayer.Skin);
            Redress(BodyEquipLayer.Inner);
            Redress(BodyEquipLayer.Outer);
            //Redress(BodyEquipLayer.Shell);
            // fixing clothes brushes solid traces off (leaves, pubes...), Plan_BodyTraces.md
            Body.BrushTraces();
        }
        else
        {
            // walk a copy: Reequip drops the cache and anything it triggers (canRedress checks) may rebuild the cached
            // list in place. Pooled buffer; a re-entrant Redress gets its own list.
            var candidates = GetRedressCandidates(layer);
            if (candidates.Count == 0) return;
            bool pooled = !_redressBufferInUse;
            List<Item_Instance> buffer;
            if (pooled)
            {
                if (_redressBuffer == null) _redressBuffer = new List<Item_Instance>();
                buffer = _redressBuffer;
                _redressBufferInUse = true;
            }
            else buffer = new List<Item_Instance>(candidates.Count);
            buffer.AddRange(candidates);
            try
            {
                // fill empty slots only: one candidate never pushes another worn item off
                for (int i = 0; i < buffer.Count; i++)
                {
                    var item = buffer[i];
                    if (Body.CanEquipWithoutReplacing(item))
                        Reequip(item, layer, preserveProtected: Wardrobe?.HasActiveVisitOutfit == true);
                }
            }
            finally
            {
                buffer.Clear();
                if (pooled) _redressBufferInUse = false;
            }
        }
    }

    /// <summary>
    /// What the character should be wearing but isn't, for one layer (None = all): the active outfit's unworn pieces,
    /// then every unworn clothing item of the inventory (the default outfit) except on layers the active outfit overrides.
    /// Cached per layer - the returned list is shared, read it only and don't keep it.
    /// </summary>
    public List<Item_Instance> GetRedressCandidates(BodyEquipLayer layer)
    {
        if (Body == null) return _emptyRedressCandidates;
        int index = (int)layer;
        if (index < 0 || index >= RedressLayerCount) return _emptyRedressCandidates;
        if (_redressCandidates == null)
        {
            _redressCandidates = new List<Item_Instance>[RedressLayerCount];
            _redressValid = new bool[RedressLayerCount];
        }
        var result = _redressCandidates[index];
        if (result == null) _redressCandidates[index] = result = new List<Item_Instance>();
        if (!_redressValid[index])
        {
            BuildRedressCandidates(layer, result);
            _redressValid[index] = true;
        }
        return result;
    }

    const int RedressLayerCount = (int)BodyEquipLayer.Outer + 1;
    static readonly List<Item_Instance> _emptyRedressCandidates = new List<Item_Instance>();

    /// <summary>
    /// GetRedressCandidates results per layer (index = (int)BodyEquipLayer). Lists are reused: invalidation only flags
    /// them, the next read refills in place. Invalidated whenever anything is equipped / unequipped or the body's parts
    /// change (Character_Body.ClearEquipCaches), and when the taken-off list changes. Not saved.
    /// </summary>
    [System.NonSerialized][JsonIgnore] List<Item_Instance>[] _redressCandidates = null;
    [System.NonSerialized][JsonIgnore] bool[] _redressValid = null;
    // build scratch, reused; re-entrant calls (e.g. Wardrobe.GetFilteredFallbackOutfit -> OutfitEquipmentPreview.Apply) get local scratch
    [System.NonSerialized][JsonIgnore] HashSet<int> _redressWorn = null;
    [System.NonSerialized][JsonIgnore] HashSet<int> _redressAdded = null;
    [System.NonSerialized][JsonIgnore] List<Item_Instance> _redressPieces = null;
    [System.NonSerialized][JsonIgnore] bool _redressBuildInUse = false;
    // Redress iteration copy, reused
    [System.NonSerialized][JsonIgnore] List<Item_Instance> _redressBuffer = null;
    [System.NonSerialized][JsonIgnore] bool _redressBufferInUse = false;

    public void ClearRedressCache()
    {
        Wardrobe?.InvalidateWanted();
        if (_portraitOutfitSource != null)
        {
            _portraitOutfitSource = null;
            _portraitOutfit.Clear();
        }
        if (_redressValid == null) return;
        for (int i = 0; i < _redressValid.Length; i++) _redressValid[i] = false;
    }

    [NonSerialized] List<PortraitManager.GlobalHandlerEntry> _portraitOutfit;
    [NonSerialized] List<Item_Instance> _portraitPieces;
    [NonSerialized] List<PortraitManager.GlobalHandlerEntry> _portraitOutfitSource;

    internal bool MatchesPortraitOutfit(PortraitManager.GlobalHandlerEntry entry, List<PortraitManager.GlobalHandlerEntry> entries)
    {
        if (HasDuelPresentation)
        {
            if (IsDuelNaked && entry.outfitTags.Contains("naked")) return true;
            if (duelOutfitTags != null)
                for (int i = 0; i < duelOutfitTags.Length; i++)
                    if (entry.outfitTags.Contains(duelOutfitTags[i])) return true;
            return false;
        }
        if (_portraitOutfitSource != entries)
        {
            if (_portraitOutfit == null) _portraitOutfit = new List<PortraitManager.GlobalHandlerEntry>();
            _portraitOutfit.Clear();
            int occupied = 0;
            var worn = Body.EquippedItemRefs;
            for (int i = 0; i < worn.Count; i++)
                AddPortraitGarment(Body.ResolveEquip(worn[i]), true, entries, ref occupied);

            // Newest removal first. Stowing a layer for rest prevents redressing but retains identity.
            for (int i = (takenOffRefs?.Count ?? 0) - 1; i >= 0; i--)
            {
                int id = takenOffRefs[i];
                if (id < 0 || worn.Contains(id)) continue;
                var item = Body.ResolveEquip(id);
                var comp = item?.Comp_Equippable;
                if (comp == null || !Inventory.Contains(item) || Wardrobe?.OverridesLayer(comp.equipLayer) == true) continue;
                AddPortraitGarment(item, false, entries, ref occupied);
            }
            if (Wardrobe != null)
            {
                if (_portraitPieces == null) _portraitPieces = new List<Item_Instance>();
                Wardrobe.GetActivePieceItems(_portraitPieces);
                for (int i = 0; i < _portraitPieces.Count; i++)
                {
                    var piece = _portraitPieces[i];
                    if (!worn.Contains(piece.RefID) && !Wardrobe.IsOutgoingPiece(piece.RefID))
                        AddPortraitGarment(piece, false, entries, ref occupied);
                }
                _portraitPieces.Clear();
            }
            _portraitOutfitSource = entries;
        }
        return _portraitOutfit.Contains(entry);
    }

    void AddPortraitGarment(Item_Instance item, bool worn, List<PortraitManager.GlobalHandlerEntry> entries, ref int occupied)
    {
        var comp = item?.Comp_Equippable;
        if (comp == null || OutfitUtility.IsSexToy(item)) return;
        // Three bits per layer. Ordinary underwear should not erase a removed outfit.
        int slots = PortraitSlots(comp.equipSlot) | PortraitSlots(comp.coverSlot);
        if (slots == 0) return;
        int mask = slots << (3 * (int)comp.equipLayer);
        // Outfit-defining replacements also compete across layers (e.g. Skin swimsuit vs Inner leotard).
        // The unused None layer holds these shared slot bits.
        if (!worn && (occupied & mask) != 0) return;
        for (int i = 0; i < entries.Count; i++)
        {
            var tags = entries[i]?.outfitTags;
            if (tags?.Count > 0 && ImageSpriteGate.ContainsAny(item.Tags, tags))
            {
                mask |= slots;
                if (!worn && (occupied & slots) != 0) return;
                if (!_portraitOutfit.Contains(entries[i])) _portraitOutfit.Add(entries[i]);
            }
        }
        occupied |= mask;
    }

    static int PortraitSlots(List<BodyPartEquipSlot> slots)
    {
        if (slots == null) return 0;
        return (slots.Contains(BodyPartEquipSlot.Torso) ? 1 : 0)
             | (slots.Contains(BodyPartEquipSlot.Breasts) ? 2 : 0)
             | (slots.Contains(BodyPartEquipSlot.Lower) ? 4 : 0);
    }

    internal void BuildRedressCandidates(BodyEquipLayer layer, List<Item_Instance> result,
        OutfitSet projectedOutfit = null, IReadOnlyList<Item_Instance> projectedTakenOff = null)
    {
        result.Clear();
        bool pooled = !_redressBuildInUse;
        HashSet<int> worn;
        HashSet<int> added;
        if (pooled)
        {
            if (_redressWorn == null) _redressWorn = new HashSet<int>();
            if (_redressAdded == null) _redressAdded = new HashSet<int>();
            worn = _redressWorn;
            added = _redressAdded;
            _redressBuildInUse = true;
        }
        else
        {
            worn = new HashSet<int>();
            added = new HashSet<int>();
        }
        worn.Clear();
        added.Clear();
        try
        {
            if (projectedOutfit == null)
            {
                var equipped = Body.EquippedItemRefs;
                for (int i = 0; i < equipped.Count; i++) worn.Add(equipped[i]);
            }

            // A detached change hasn't called NoteTakenOff. Its removals are newer than the live history.
            if (projectedTakenOff != null)
            {
                for (int i = projectedTakenOff.Count - 1; i >= 0; i--)
                {
                    var item = projectedTakenOff[i];
                    if (IsRedressCandidate(item, layer, false, projectedOutfit) && Inventory.Contains(item) && added.Add(item.RefID))
                        result.Add(item);
                }
            }

            // what was taken off comes back first, latest first: a spare item of the same slot never takes its place
            // (e.g. com_furniture_restroom undressing "lower", or the default clothes an outfit change took off)
            if (takenOffRefs != null)
            {
                for (int i = takenOffRefs.Count - 1; i >= 0; i--)
                {
                    int id = takenOffRefs[i];
                    if (worn.Contains(id) || added.Contains(id)) continue;
                    Item_Instance item;
                    if (id <= -2) item = projectedOutfit == null && Wardrobe != null && Wardrobe.IsActivePiece(id) ? Wardrobe.GetVirtualItem(id) : null;
                    else
                    {
                        item = scr_System_CampaignManager.current.FindItemInstanceByID(id);
                        if (item != null && !Inventory.Contains(item)) item = null;
                    }
                    if (!IsRedressCandidate(item, layer, id <= -2, projectedOutfit)) continue;
                    result.Add(item);
                    added.Add(id);
                }
            }

            if (Wardrobe != null && projectedOutfit == null)
            {
                List<Item_Instance> pieces;
                if (pooled)
                {
                    if (_redressPieces == null) _redressPieces = new List<Item_Instance>();
                    pieces = _redressPieces;
                }
                else pieces = new List<Item_Instance>();
                Wardrobe.GetActivePieceItems(pieces);
                for (int i = 0; i < pieces.Count; i++)
                {
                    var piece = pieces[i];
                    if (worn.Contains(piece.RefID) || added.Contains(piece.RefID)) continue;
                    if (!IsRedressCandidate(piece, layer, true)) continue;
                    result.Add(piece);
                    added.Add(piece.RefID);
                }
                pieces.Clear();
            }
            var contents = Inventory.Contents;
            for (int i = 0; i < contents.Count; i++)
            {
                var item = contents[i];
                if (item == null || worn.Contains(item.RefID) || added.Contains(item.RefID)) continue;
                if (!IsRedressCandidate(item, layer, false, projectedOutfit)) continue;
                result.Add(item);
                added.Add(item.RefID);
            }
        }
        finally
        {
            worn.Clear();
            added.Clear();
            if (pooled) _redressBuildInUse = false;
        }
    }

    /// <summary> equippable, of the layer (None = any), and - for an inventory item - not on a layer the active outfit overrides </summary>
    bool IsRedressCandidate(Item_Instance item, BodyEquipLayer layer, bool isOutfitPiece, OutfitSet projectedOutfit = null)
    {
        var comp = item?.Comp_Equippable;
        if (comp == null || (layer != BodyEquipLayer.None && comp.equipLayer != layer)) return false;
        if (comp.NeedsSlotConfig) return false;
        // sex toys are never default clothes: worn only when an outfit's toy piece asks (Character_Wardrobe.FitToyPieces)
        // or fitted by hand / a command / an event (Plan_OutfitSexToys.md)
        if (OutfitUtility.IsSexToy(item)) return false;
        if (isOutfitPiece && projectedOutfit == null && Wardrobe?.ManagesEquipmentEvent(item.RefID) == true) return false;
        if (projectedOutfit != null) return !projectedOutfit.Overrides(comp.equipLayer);
        if (!isOutfitPiece && Wardrobe != null && Wardrobe.OverridesLayer(comp.equipLayer)) return false;
        // a resting party puts some layers away until the rest is over (OutfitSet.restKeepLayers)
        if (Wardrobe != null && Wardrobe.IsLayerStowed(comp.equipLayer)) return false;
        return true;
    }

    /// <summary>
    /// Items taken off and not put back yet, in the order they came off (inventory refIDs and active outfit piece ids).
    /// Redress puts these back before anything else. Entries leave when worn again, lost, or no longer owned.
    /// </summary>
    [JsonProperty] List<int> takenOffRefs = new List<int>();

    void NoteTakenOff(int id)
    {
        if (takenOffRefs == null) takenOffRefs = new List<int>();
        takenOffRefs.Remove(id);
        takenOffRefs.Add(id);
        ClearRedressCache();
    }

    void NotePutOn(int id, bool lost = false)
    {
        if (takenOffRefs == null || !takenOffRefs.Remove(id)) return;
        ClearRedressCache();
        if (lost) PortraitManager?.InvalidateOutfitPortraits();
    }

    /// <summary> drop taken-off entries that are no longer owned (outfit pieces of an outfit taken off, items gone from the inventory) </summary>
    public void PruneTakenOff()
    {
        if (takenOffRefs == null) { takenOffRefs = new List<int>(); return; }
        int removed = takenOffRefs.RemoveAll(id =>
        {
            if (id <= -2) return Wardrobe == null || !Wardrobe.IsActivePiece(id);
            var item = scr_System_CampaignManager.current.FindItemInstanceByID(id);
            return item == null || !Inventory.Contains(item);
        });
        if (removed > 0) ClearRedressCache();
    }

    /// <summary>
    /// Put an owned item (inventory item or active outfit piece) on, replacing what is in its slots.
    /// The item stays in the inventory.
    /// </summary>
    public void Reequip(Item_Instance item, BodyEquipLayer layerFilter = BodyEquipLayer.None, bool preserveProtected = false,
        Character_Trainable initiator = null)
    {
        if (item == null) return;
        if (Wardrobe?.ManagesEquipmentEvent(item.RefID) == true) return;
        bool owned = Inventory.Contains(item) || (Wardrobe != null && Wardrobe.IsActivePiece(item.RefID));
        if (!owned) return;

        ItemComponent_Equippable comp = item.Comp_Equippable;
        if (comp != null && (layerFilter == BodyEquipLayer.None || comp.equipLayer == layerFilter))
        {
            RequestEquipItem(item.RefID, true, preserveProtected, initiator: initiator);
        }
    }

    /// <summary>
    /// The inventory lost an item (traded, sold, used up...): if it was worn, take it off the body as well,
    /// whatever its lock / armor state.
    /// </summary>
    public void OnInventoryItemLost(Item_Instance item)
    {
        if (item == null) return;
        NotePutOn(item.RefID, lost: true);  // gone: nothing to put back
        if (Body == null || !Body.IsEquipped(item.RefID)) return;
        if (!Body.UnequipItem(item.RefID)) return;
        var comp = item.Comp_Equippable;
        if (comp != null && comp.statModifiers.Count > 0) this.Stats.RefreshAllStats(true);
        if (item.Comp_Vibrator != null)
        {
            this.Stats?.RefreshDeviceHolds();
            scr_UpdateHandler.current?.EventHandler?.SyncDeviceSchedule(this, item);
        }
        Skills.RefreshAvailableSkillChecks();
        this.PortraitManager.ClearHandlerCache();
    }

    /// <summary>
    /// Saves made before worn items stayed in the inventory: worn registered items are added to the inventory
    /// (CharacterInventory keeps a worn item unmerged). Unworn clothes already there are redressed as before.
    /// </summary>
    void MigrateEquipIntoInventory()
    {
        if (Body != null)
        {
            foreach (var id in Body.EquippedItemRefs)
            {
                if (id < 0) continue;
                var item = scr_System_CampaignManager.current.FindItemInstanceByID(id);
                if (item != null && !Inventory.Contains(item)) Inventory.AddItem(item);
            }
        }
        equipInInventory = true;
    }

    [JsonIgnore] public bool Deleted = false;

    // Runtime-only quest overrides pushed by QuestOverrideService (never saved; rebuilt post-load).
    [JsonIgnore] private QuestOverrideType _questOverrideFlags = QuestOverrideType.None;
    [JsonIgnore] private List<(string questID, string stageID, QuestCharaOverride data)> _questOverrides = null;

    public bool HasQuestOverride(QuestOverrideType type)
    {
        return (_questOverrideFlags & type) != 0;
    }

    public void AddQuestOverride(string questID, string stageID, QuestCharaOverride data)
    {
        if (data == null || data.OverrideMask == QuestOverrideType.None) return;
        if (_questOverrides == null) _questOverrides = new List<(string, string, QuestCharaOverride)>();
        _questOverrides.Add((questID, stageID, data));
        _questOverrideFlags |= data.OverrideMask;
    }

    public void RemoveQuestOverrides(string questID)
    {
        if (_questOverrides == null || _questOverrides.Count == 0) return;
        int removed = _questOverrides.RemoveAll(e => e.questID == questID);
        if (removed == 0) return;

        QuestOverrideType mask = QuestOverrideType.None;
        for (int i = 0; i < _questOverrides.Count; i++)
            mask |= _questOverrides[i].data.OverrideMask;
        _questOverrideFlags = mask;
    }

    public void ClearAllQuestOverrides()
    {
        _questOverrideFlags = QuestOverrideType.None;
        _questOverrides?.Clear();
    }

    public void CollectQuestAcceptanceMods(List<PersonalityAcceptanceMod> results)
    {
        if (results == null || _questOverrides == null) return;
        for (int i = 0; i < _questOverrides.Count; i++)
        {
            var mods = _questOverrides[i].data?.AcceptanceMods;
            if (mods != null && mods.Count > 0) results.AddRange(mods);
        }
    }

    public void CollectQuestDialogueEventOverrides(string defaultEventID, List<string> results)
    {
        if (results == null || _questOverrides == null || string.IsNullOrEmpty(defaultEventID)) return;
        for (int i = 0; i < _questOverrides.Count; i++)
        {
            var dict = _questOverrides[i].data?.dialogueEventOverrides;
            if (dict != null && dict.TryGetValue(defaultEventID, out var ids) && ids != null)
            {
                for (int j = 0; j < ids.Count; j++)
                    if (!string.IsNullOrEmpty(ids[j])) results.Add(ids[j]);
            }
        }
    }

    /// <summary>
    /// Call when destroy
    /// </summary>
    public void DisposeInternal()
    {
        actorTagCache = null;
        ClearAllQuestOverrides();
        Deleted = true;
        RemoveObservers();
        if (PortraitManager != null) PortraitManager.ClearInternal();
    }

    public void PostReloadUpdate()
    {
        if (this.Relationships != null) Relationships.PostReloadUpdate();
        if (this.factionManager != null) factionManager.PostReloadUpdate_Recreation();
        // factions and bookings are resolved now: register their wardrobe keys (saves from before keys were tracked)
        this.wardrobe?.RegisterCurrentKeys();
    }

    public void OnAfterDeserialize()
    {
        actorTagCache = null;
        string s = "Loaded Chara " + FullName + "\n";
        // locked into furniture whose job was dropped on load (furniture removed from the data since the save)
        if (furnitureLockJobRef != -1 && !(scr_System_CampaignManager.current.FindJobInstanceByID(furnitureLockJobRef, false) is Job_Furniture))
        {
            Debug.LogWarning($"Load: [{FullName}] released from missing furniture lock job [{furnitureLockJobRef}]");
            furnitureLockJobCache = null;
            furnitureLockJobRef = -1;
        }
        if (this.factionManager != null) FactionManager.ReEstablishParentData(this);
        if (this.Inventory != null) Inventory.ReEstablishParent(this);
        if (this.wardrobe == null) this.wardrobe = new Character_Wardrobe();
        this.wardrobe.ReEstablishParent(this);
        if (this.Body != null) Body.ReEstablishParent(this);
        if (!equipInInventory && this.Inventory != null) MigrateEquipIntoInventory();
        if (this.Body != null)
        {
            Body.ReconcileMultiSlotEquipment();
            Body.ReconcileArtificialInternals();
        }
        if (this.Memory != null) Memory.ReEstablishParent(this);
        if (this.Skills != null) Skills.ReEstablishParent(this);
        if (this.Stats != null) Stats.ReEstablishParent(this);  // stats require memory
        if (this.Portrait != null) Portrait.RebuildInternal(this);
        if (this.Relationships != null) Relationships.ReEstablishParent(this);

        if (this.Memory != null) Memory.UpdateBlacklist();

        bool value = true;
        if (CurrentJob != null)
        {
            s += "CurrentJob " + CurrentJob.GetJobDescription(this.referenceID);

            if (!CurrentJob.actorRefID.Contains(this.referenceID))
            {
                CurrentJob.AddActor(this.referenceID);
                s += " MISSING ACTORREF, READDED";
            }
            s += ", hasActivePackage? [" + CurrentJob.hasActivePackge(this.referenceID) + "] hasActivePathing? ["+CurrentJob.hasActivePathing(this.referenceID)+"] isManagedActor ["+CurrentJob.actorRefID.Contains(this.referenceID)+"]";
            value = CurrentJob.actorRefID.Contains(this.referenceID) && value;
        }
        else
        {
            s += "Has no current job";
        }
        //if (value) Debug.Log(s);
        //else Debug.LogError(s);
        ReEstablishObservers_HourDay();
        if (!isDormant) ReEstablishObservers_Minute();
    }

    protected void ReEstablishObservers()
    {
        ReEstablishObservers_HourDay();
        ReEstablishObservers_Minute();
    }

    /// <summary>Hour/day ticks - kept subscribed while dormant.</summary>
    protected void ReEstablishObservers_HourDay()
    {
        if (this.RefID == -1) return;

        scr_System_Time.current.Observer_globalTime_Hours += Observer_GlobalHour;
        scr_System_Time.current.Observer_globalTime_HoursLate += Observer_GlobalHourLate;
        scr_System_Time.current.Observer_globalTime_Day += Observer_GlobalDay;
        scr_System_Time.current.Observer_globalTime_Day += Observer_GlobalDay_0;
        scr_System_Time.current.Observer_globalTime_Day += Observer_GlobalDay_3;
    }

    /// <summary>The hour's second update, per pass: this character answers the recreation sessions sent to it - the player gets their invitation events (RecreationUtility.OnLatePass).</summary>
    protected void Observer_GlobalHourLate(int pass)
    {
        RecreationUtility.OnLatePass(FactionManager, pass);
    }

    /// <summary>Per-minute ticks - dropped while dormant, caught up in one go by EndDormantState.</summary>
    protected void ReEstablishObservers_Minute()
    {
        if (this.RefID == -1) return;

        scr_System_Time.current.Observer_globalTime += Observer_GlobalMinute;
        scr_System_Time.current.Observer_globalTime_5min += Observer_GlobalMinute5;

        scr_UpdateHandler.current.Observer_PreUpdateTime += PreUpdateTime;
        scr_UpdateHandler.current.Observer_PostUpdateTime_2 += PostUpdateTime2;
        scr_UpdateHandler.current.Observer_PostUpdateTime_3 += PostUpdateTime3;
        scr_UpdateHandler.current.Observer_PostUpdateTime_Finalize += PostUpdateTimeFinalize;
        scr_UpdateHandler.current.Observer_PostUpdateTime_EventEnd += PostEvent;
    }

    protected void PostEvent(bool eventhandler_active)
    {

    }

    protected void RemoveObservers()
    {
        RemoveObservers_HourDay();
        RemoveObservers_Minute();
    }

    protected void RemoveObservers_HourDay()
    {
        if (this.RefID == -1) return;

        scr_System_Time.current.Observer_globalTime_Hours -= Observer_GlobalHour;
        scr_System_Time.current.Observer_globalTime_HoursLate -= Observer_GlobalHourLate;
        scr_System_Time.current.Observer_globalTime_Day -= Observer_GlobalDay;
        scr_System_Time.current.Observer_globalTime_Day -= Observer_GlobalDay_0;
        scr_System_Time.current.Observer_globalTime_Day -= Observer_GlobalDay_3;
    }

    protected void RemoveObservers_Minute()
    {
        if (this.RefID == -1) return;

        scr_System_Time.current.Observer_globalTime -= Observer_GlobalMinute;
        scr_System_Time.current.Observer_globalTime_5min -= Observer_GlobalMinute5;

        scr_UpdateHandler.current.Observer_PreUpdateTime -= PreUpdateTime;
        scr_UpdateHandler.current.Observer_PostUpdateTime_2 -= PostUpdateTime2;
        scr_UpdateHandler.current.Observer_PostUpdateTime_3 -= PostUpdateTime3;
        scr_UpdateHandler.current.Observer_PostUpdateTime_Finalize -= PostUpdateTimeFinalize;
        scr_UpdateHandler.current.Observer_PostUpdateTime_EventEnd -= PostEvent;
    }

    public RelationshipManager Relationships = null;

    public void NotifyCharaUnregister(Character_Trainable c)
    {
        this.Memory.NotifyCharaUnregister(c);
        this.Relationships.NotifyCharaUnregister(c.RefID);
    }
    public void NotifyRoomUnregister(Room_Instance r)
    {
        this.Memory.NotifyRoomUnregister(r);
    }

    public string baseTemplateID = "";

    [JsonIgnore] public bool Debug_ForceDeepSleep = false;


    public bool DeflateInternal(EventInstance collector, string deflateStringkey, string kojoStringKey, string memoryStringKey = "",
        bool fullDeflate = false, bool deleteObject = true, string tagFilter = "", string[] excludedTags = null)
    {
        // 1. fetch every applicable bodypart (matching tagFilter, and actually deflate-able for the requested mode)
        var internals = this.Body.Internals;
        List<BodyInternal_Instance> candidates = null;
        for (int i = 0; i < internals.Count; i++)
        {
            var candidate = internals[i];
            if (tagFilter != "" && !candidate.hasTag(tagFilter)) continue;
            if (excludedTags != null && excludedTags.Any(candidate.hasTag)) continue;
            if (fullDeflate ? !candidate.canFullyDeflate : !candidate.canDeflate) continue;
            if (candidates == null) candidates = new List<BodyInternal_Instance>();
            candidates.Add(candidate);
        }
        if (candidates == null) return false;

        bool anyDeflated = false;
        List<string> deflateMessages = null;
        List<string> memoryMessages = null;
        // merge deflated amount across bodyparts that share the same deflateEventID, per-ID, for a single combined kojo query
        Dictionary<string, float> kojoAmountByEventID = null;
        bool collectKojo = collector != null && kojoStringKey != "" && RelationshipManager.CanQueryKojo(this, allowPlayer: true);

        for (int ci = 0; ci < candidates.Count; ci++)
        {
            var part = candidates[ci];

            // 1.1 deflate this part; each returned item's own amount is exactly what left the body
            // (fully-removed items keep their original amount, partially-reduced items are split-off
            // instances holding just the removed delta — see BodyInternal_Instance.Deflate). What
            // happens to those items next (delete vs. drop in the room) is this caller's call, not the
            // body part's.
            var expelledItems = part.Deflate(fullDeflate);
            if (expelledItems == null || expelledItems.Count < 1) continue;

            float partDeflatedAmount = 0f;
            var itemTexts = new List<string>();
            for (int i = 0; i < expelledItems.Count; i++)
            {
                var expelled = expelledItems[i];
                var ing = expelled.Comp_Ingestible;
                if (ing != null) partDeflatedAmount += ing.amount;
                itemTexts.Add(expelled.Print());

                if (deleteObject) scr_System_CampaignManager.current.Unregister(expelled);
                else scr_System_CampaignManager.current.Map.FindRoomByChara(this.RefID).AddItem(expelled);
            }
            if (partDeflatedAmount <= 0f) continue;
            anyDeflated = true;

            // 1.2 collect this part's deflation message: "$name$从$bodypart$排出了$items$" (zh-cn) / "$name$ expelled $items$ from $bodypart$" (en-us)
            // name is included so this reads unambiguously when multiple actors are in the same scene
            if (deflateMessages == null) deflateMessages = new List<string>();
            deflateMessages.Add(LocalizeDictionary.QueryThenParse("deflate_message")
                .Replace("$name$", this.FirstName)
                .Replace("$bodypart$", part.DisplayName)
                .Replace("$items$", String.Join(" ", itemTexts)));

            // 1.3 same message minus $name$, meant to be logged into this character's own memory
            // (a memory entry is already scoped to its owner, so restating the name would be redundant)
            if (memoryStringKey != "")
            {
                if (memoryMessages == null) memoryMessages = new List<string>();
                memoryMessages.Add(LocalizeDictionary.QueryThenParse("deflate_message_memory")
                    .Replace("$bodypart$", part.DisplayName)
                    .Replace("$items$", String.Join(" ", itemTexts)));
            }

            // 2. group this part's deflated amount under its deflateEventID (if any) for the kojo step below.
            // parts with no deflateEventID contribute their message above but are skipped for kojo collection.
            if (collectKojo && part.Base.deflateEventID != "")
            {
                if (kojoAmountByEventID == null) kojoAmountByEventID = new Dictionary<string, float>();
                kojoAmountByEventID.TryGetValue(part.Base.deflateEventID, out var existing);
                kojoAmountByEventID[part.Base.deflateEventID] = existing + partDeflatedAmount;
            }
        }

        if (!anyDeflated) return false;

        if (collector != null && deflateStringkey != "" && deflateMessages != null)
            collector.AppendStrings[deflateStringkey] = deflateMessages;

        if (collector != null && memoryStringKey != "" && memoryMessages != null)
        {
            // accumulate rather than overwrite: callers (e.g. a multi-part deflate event) commonly reuse the
            // same memoryStringKey across several DeflateInternal calls and only read it once, at the end
            if (collector.AppendStrings.TryGetValue(memoryStringKey, out var existingMemoryMessages)) existingMemoryMessages.AddRange(memoryMessages);
            else collector.AppendStrings[memoryStringKey] = memoryMessages;
        }

        // 2.1-2.3 kojo collect: one query per distinct deflateEventID (same-ID parts already merged above),
        // combining every group's output into a single kojoStringKey entry
        if (kojoAmountByEventID != null)
        {
            var rel = this.Relationships.FindRelationshipWith(this);
            List<string> kojoTexts = null;
            foreach (var kvp in kojoAmountByEventID)
            {
                this.Relationships.SetKojoVariable(true, rel, kvp.Key, (int)kvp.Value);
                var kojoResult = this.Relationships.Personality.GetKOJOMessage(kvp.Key, rel, null, null);
                if (kojoResult == null) continue;
                if (kojoTexts == null) kojoTexts = new List<string>();
                kojoResult.DumpMessage(kojoTexts);
            }
            if (kojoTexts != null) collector.AppendStrings[kojoStringKey] = kojoTexts;
        }

        // return true if any deflation happened
        return true;
    }

    /// <param name="swallowedTags">if given, the item tags of everything swallowed are added to it (no duplicates)</param>
    public bool SwallowInternal(bool fullDeflate, string bodyTag = "", ExperienceLog m = null, List<string> swallowedTags = null)
    {
        var internals = this.Body.Internals;
        bool any = false;
        for (int i = 0; i < internals.Count; i++)
        {
            var part = internals[i];
            if (bodyTag != "" && !part.hasTag(bodyTag)) continue;
            if (!(fullDeflate ? part.canFullyDeflate : part.canDeflate)) continue; // nothing swallowable here right now

            // swallowing goes deeper: the In direction (mouth -> stomach)
            var target = (part.overflowInTag == "" || part.overflowInTag == "ext")
                ? null : this.Body.GetRandomInternalWithTag(part.overflowInTag);
            if (target == null) continue;

            if (part.TransferContentTo(target, fullDeflate, m, swallowedTags)) any = true;
        }
        return any;
    }
}

public class Character_BaseID_Index
{

}



public class Character_Base_Index : I_IndexMergeable, I_IndexHasID, I_RemoveNonExisting, I_RemoveNSFW
{
    public List<Character_SerializableBase> baseCharacters = new List<Character_SerializableBase>();

    Dictionary<string, CharaTrainableTemplate> templates = new Dictionary<string, CharaTrainableTemplate>();
    Dictionary<string, CharaSafeTemplate> templatesS = new Dictionary<string, CharaSafeTemplate>();

    public List<CharaTemplateGenerator> generators = new List<CharaTemplateGenerator>();

    Dictionary<string, CharaTemplateGenerator> ID_generators = new Dictionary<string, CharaTemplateGenerator>();
    
    public Dictionary<NameCulture, NameGenerator> names = new Dictionary<NameCulture, NameGenerator>();

    public CharaTrainableTemplate GetTemplateByID(string id) { 
        if (templates.TryGetValue(id, out var value))
        {
            return value;
        }
        else
        {
            //if (id != "") Debug.LogError($"Error GetTemplateByID {id}");
            return null;
        }
    }
    public CharaSafeTemplate GetTemplateSafeByID(string id)
    {
        if (templatesS.TryGetValue(id, out var value))
        {
            return value;
        }
        else
        {
            //Debug.LogError($"Error GetTemplateSafeByID {id}, entries in dict {templatesS.Count}");
            return null;
        }
    }

    public CharaTemplateGenerator GetGeneratorByID(string id)
    {
        if (ID_generators.TryGetValue(id, out var value)) return value;
        foreach(var vv in generators)
        {
            if (vv.ID == id)
            {
                ID_generators.Add(vv.ID, vv);
                return vv;
            }
        }
        return null;
    }

    public void GenerateNamesFor(Character_Trainable c, Humanoid_GenderAppearance gender, NameCulture firstname, NameCulture middleName, NameCulture lastname, string displayFormat = "")
    {
        var fst = firstname == NameCulture.none || !names.ContainsKey(firstname) ? null : names[firstname];
        //var mdl = middleName == NameCulture.none || !names.ContainsKey(middleName) ? null : names[middleName];
        var lst = lastname == NameCulture.none || !names.ContainsKey(lastname) ? null : names[lastname];

        if (fst != null)
        {
            var list_fst = gender == Humanoid_GenderAppearance.Female ? fst.firstname_female : fst.firstname_male;
            c.FirstName = Utility.GetRandomElement(list_fst);
        }
        if (lst != null)
        {
            var list_lst = gender == Humanoid_GenderAppearance.Female ? lst.lastname_female : lst.lastname_male;
            c.LastName = Utility.GetRandomElement(list_lst);
        }
        else
        {
            c.LastName = "";
        }


        if (displayFormat != "") c.nameDisplayFormat = displayFormat;

    }
    public void SetTemplate(string id, CharaTrainableTemplate t, bool log = false)
    {
        templates[id] = t;
        if (log) Debug.Log($"setting custom template [{id}], value {(t == null? "null" : "exist")}");
    }
    public void SetTemplateSafe(string id, CharaSafeTemplate t, bool log = false)
    {
        templatesS[id] = t;
        if (log) Debug.Log($"setting custom safe template [{id}], value {(t == null ? "null" : "exist")}");
    }

    public void MergeWith(I_IndexMergeable list)
    {
        var l = list as Character_Base_Index;
        if (l == null || l.baseCharacters == null) return;

        string s = "";
        foreach (var i in baseCharacters) s += i.baseID + " | ";
        s += "+++";
        foreach (var i in l.baseCharacters) s += i.baseID + " | ";
        //Debug.Log("Merging with " + s);
        this.baseCharacters.AddRange(l.baseCharacters);
        this.baseCharacters.RemoveAll(x => x.baseID == null || x.baseID.Length < 1);

        foreach (var kvp in l.names)
        {
            if (this.names.ContainsKey(kvp.Key)) this.names[kvp.Key].MergeWith(kvp.Value);
            else this.names.Add(kvp.Key, kvp.Value);
        }

        this.generators.AddRange(l.generators);

        foreach (var kvp in l.templates) if (!templates.ContainsKey(kvp.Key)) templates[kvp.Key] = kvp.Value;
        foreach (var kvp in l.templatesS) if (!templatesS.ContainsKey(kvp.Key)) templatesS[kvp.Key] = kvp.Value;



    }

    public void LateInitialize()
    {

    }

    Dictionary <string, Character_SerializableBase> ID_Dictionary = new Dictionary<string, Character_SerializableBase>();
    public void RegisterAllID(List<string> s)
    {
        if (s != null) s.Add("Character_Base_Index : registering ID with list length [" + baseCharacters.Count + "]");
        foreach (Character_SerializableBase o in this.baseCharacters)
        {
            if (o.baseID == "") continue;
            if (!ID_Dictionary.ContainsKey(o.baseID)) ID_Dictionary[o.baseID] = o;
            else Debug.LogError($"Error registering allID in Character_Base_Index, {o.baseID} already registered");

            // templates/templatesS are lookup caches and are not serialized; rebuild them here
            // from each character's own embedded Template field, which IS serialized as part of baseCharacters.
            if (o is Character_SerializableSafe safe && safe.Template != null) SetTemplateSafe(o.baseID, safe.Template);
            else if (o is Character_SerializableTrainable trainable && trainable.Template != null) SetTemplate(o.baseID, trainable.Template);
        }

        foreach( var gen in this.generators)
        {
            if (string.IsNullOrEmpty(gen.ID)) continue;
            if (!ID_generators.TryAdd(gen.ID, gen)) Debug.Log($"failed to add ID_generators id [{gen.ID}] due to duplicate");
        }
    }


    public void DeleteChara(Character_SerializableBase c)
    {
        baseCharacters.Remove(c);
        ID_Dictionary.Remove(c.baseID);
    }

    public void SetChara(Character_SerializableBase c)
    {
        if (ID_Dictionary.ContainsKey(c.baseID))
        {
            DeleteChara(ID_Dictionary[c.baseID]);
        }
        baseCharacters.Add(c);
        ID_Dictionary[c.baseID] = c;
    }

    public Character_SerializableBase GetByID(string id) { return ID_Dictionary.ContainsKey(id) ? ID_Dictionary[id] : null; }

    /// <summary>
    /// Return a new serialized copy of [id] character with wiped template data
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    public Character_Trainable GetChara(string id)
    {
        var template = GetByID(id);
        if (template == null) return null;
        var str = JsonConvert.SerializeObject(template, UtilityEX.SerializerSettings);
        var chara = JsonConvert.DeserializeObject<Character_Trainable>(str, UtilityEX.SerializerSettings);
        chara.Template = null;
        // resolve portraits from the template instead of saving a full copy per character
        if (template.Portrait != null)
        {
            string portraitSource = string.IsNullOrEmpty(template.Portrait.portraitBaseIDOverride)
                ? id
                : template.Portrait.portraitBaseIDOverride;
            chara.PortraitManager.InitFromTemplate(portraitSource);
        }
        return chara;
    }

    public void RemoveNonExisting()
    {
        Debug.Log($"CALLING RemoveNonExisting on {baseCharacters.Count} instances");
        foreach (var c in baseCharacters)
        {
            c.PurgeNonExistingData();
        }
    }

    public void RemoveNSFW()
    {
        foreach(var c in baseCharacters)
        {
            if (c.Portrait == null) continue;
            foreach(var p in c.Portrait.portraitPriorityList)
            {
                p.Variants = null;
            }
        }
    }
}
