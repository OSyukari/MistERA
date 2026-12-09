using Newtonsoft.Json;
using QuikGraph;
using QuikGraph.Algorithms.Observers;
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Parent owner of the room handle initialization,
/// parent handle room to room connection
/// parent handle room relative to floor display
/// </summary>

public class Room_Instance: IDisposable, I_Disposable
{
    [JsonIgnore] private ActorTagContext actorTagContext;
    [JsonIgnore] private I_IsJobGiver actorTagContextOwner;
    [JsonIgnore] private string actorTagContextOwnerID;
    [JsonIgnore] private bool actorTagContextValid;

    internal ActorTagContext GetActorTagContext()
    {
        var owner = FactionOwner;
        var ownerID = owner?.FactionID;
        if (actorTagContext == null) actorTagContext = new ActorTagContext();
        if (!actorTagContextValid || !ReferenceEquals(actorTagContextOwner, owner)
            || actorTagContextOwnerID != ownerID)
        {
            actorTagContext.Tags.Clear();
            if (owner != null) actorTagContext.Tags.Add(ownerID);
            actorTagContextOwner = owner;
            actorTagContextOwnerID = ownerID;
            actorTagContextValid = true;
            unchecked { actorTagContext.Revision++; }
        }
        return actorTagContext;
    }

    private void ResetActorTagContext()
    {
        actorTagContextValid = false;
        actorTagContextOwner = null;
        actorTagContextOwnerID = null;
        if (actorTagContext != null)
        {
            actorTagContext.Tags.Clear();
            unchecked { actorTagContext.Revision++; }
        }
    }

    [JsonIgnore] readonly List<Job_Activity> activities = new List<Job_Activity>();
    [JsonIgnore] public IReadOnlyList<Job_Activity> Activities { get { return activities; } }

    public void RegisterActivity(Job_Activity activity)
    {
        if (activity != null && !activities.Contains(activity)) activities.Add(activity);
    }

    public void UnregisterActivity(Job_Activity activity)
    {
        activities.Remove(activity);
    }

    /// <summary>
    /// What this room's furniture offers actor through its activities, as one number: the registered activities, their
    /// phases and whether actor takes part. The command panel rebuilds a furniture's buttons when it changes (an
    /// activity launches here, the player arrives late...), since a covered command is swapped for the bound copy.
    /// </summary>
    public int ActivityContextStamp(Character_Trainable actor)
    {
        unchecked
        {
            int stamp = 17;
            for (int i = 0; i < activities.Count; i++)
            {
                var a = activities[i];
                stamp = stamp * 31 + a.RefID;
                stamp = stamp * 31 + (int)a.Phase;
                stamp = stamp * 31 + (a.TookPart(actor) ? 1 : 0);
            }
            return stamp;
        }
    }

    /// <summary>
    /// Whether actor may do command on furniture in some form - the activity's bound copy or the normal command.
    /// Concurrent contexts are alternatives, not cumulative membership requirements: allowed as a participant of any
    /// covering activity; otherwise blocked only by a covering activity that is exclusive (exclusiveUse) or that actor
    /// takes part in (its participants get its commands only as its bound copies, and not this one).
    /// </summary>
    public bool AllowsActivityCommand(Job_Furniture furniture, COM command, Character_Trainable actor)
    {
        bool blocked = false;
        for (int i = 0; i < activities.Count; i++)
        {
            var activity = activities[i];
            if (!activity.ReplacesCommand(furniture, command)) continue;
            if (activity.AllowsParticipantCommand(actor, command)) return true;
            if (activity.ExclusiveUse || activity.TookPart(actor)) blocked = true;
        }
        return !blocked;
    }

    /// <summary>
    /// Whether actor may take part in an UNBOUND (normal) package of command on furniture: not while a covering activity
    /// is exclusive, nor as a participant of a covering activity that offers command as a bound copy (activityCommands -
    /// they use that copy, so groups never mix with outsiders' packages). A participant of an activity without bound
    /// copies keeps using the normal command, as long as the activity allows it (AllowsActivityCommand).
    /// </summary>
    public bool AllowsUnboundActivityCommand(Job_Furniture furniture, COM command, Character_Trainable actor)
    {
        for (int i = 0; i < activities.Count; i++)
        {
            var activity = activities[i];
            if (!activity.ReplacesCommand(furniture, command)) continue;
            if (activity.TookPart(actor))
            {
                if (activity.OffersBoundCopy(command) || !activity.AllowsParticipantCommand(actor, command)) return false;
                continue;
            }
            if (activity.ExclusiveUse) return false;
        }
        return true;
    }

    /// <summary>Reuse a result list across furniture to deduplicate coordinator-bound offers.</summary>
    public void AppendActivityOffers(Job_Furniture furniture, Character_Trainable actor,
        List<ActionPackage> results, bool allowInvalid = false, COM filter = null)
    {
        for (int i = 0; i < activities.Count; i++)
            activities[i].AppendRoomCommandOffers(furniture, actor, results, allowInvalid, filter);
    }

    [JsonProperty] protected List<int> roomCharaRefs = new List<int>();
    List<Character_Trainable> _roomChara = null;
    [JsonIgnore]
    public List<Character_Trainable> RoomChara
    { get
        {
            if (_roomChara == null)
            {
                _roomChara = new List<Character_Trainable>();
                foreach(var i in roomCharaRefs) _roomChara.Add(scr_System_CampaignManager.current.FindInstanceByID(i));
            }
            return _roomChara;
        } }
    [JsonIgnore]
    public List<int> RoomCharaRefs
    {
        get
        {
            return roomCharaRefs;
        }
    }

    // OccupantCanNotice cache, parallel to RoomChara: an entry is reused while it holds the same character and that
    // character's stats did not change since (StatsManager.AnyChangeVersion - status add/remove/severity, stat invalidation)
    struct NoticeEntry
    {
        public Character_Trainable chara;
        public int statsVersion;
        public bool debugForceConscious;
        public bool canNotice;
    }
    readonly List<NoticeEntry> _noticeCache = new List<NoticeEntry>();

    /// <summary>
    /// RoomChara[index] is awake and conscious (can notice what happens in the room - permission scene_observed).
    /// Lazily cached per occupant; time stop is not included (global, cheap - the caller checks it).
    /// </summary>
    public bool OccupantCanNotice(int index)
    {
        var occupants = RoomChara;
        if (index < 0 || index >= occupants.Count) return false;
        var c = occupants[index];
        if (c == null) return false;
        while (_noticeCache.Count < occupants.Count) _noticeCache.Add(default);
        if (_noticeCache.Count > occupants.Count) _noticeCache.RemoveRange(occupants.Count, _noticeCache.Count - occupants.Count);

        var stats = c.Stats;
        var entry = _noticeCache[index];
        if (!ReferenceEquals(entry.chara, c) || entry.statsVersion != stats.AnyChangeVersion || entry.debugForceConscious != stats.DebugForceConscious)
        {
            entry.chara = c;
            entry.canNotice = !c.isSleeping && !stats.isConsciousnessUnconscious;
            // read after the checks: they may recompute (and bump) the stats they read
            entry.statsVersion = stats.AnyChangeVersion;
            entry.debugForceConscious = stats.DebugForceConscious;
            _noticeCache[index] = entry;
        }
        return entry.canNotice;
    }

    List<string> _typetags = new List<string>();

    [JsonIgnore]
    public List<string> roomTypeTags
    {
        get
        {
            _typetags.Clear();

            if (requireCleaning) _typetags.Add("room_type_requireCleaning");
            if (isRoomPrison) _typetags.Add("room_type_prison");
            if (isRoomPrivate) _typetags.Add("room_type_privateRoom");
            if (factionOwner != null && factionOwner.MainExit == this) _typetags.Add("room_type_mainExit");
            if (GenderPreference == RoomGenderPreference.Male) _typetags.Add("room_type_gender_male");
            else if (GenderPreference == RoomGenderPreference.Female) _typetags.Add("room_type_gender_female");

            if (Furnitures.Find(x => x.JobGiver != null && x.JobGiver.HasAvailableCOMwithCOMTags("cooking")) != null)
            {
                _typetags.Add("room_type_prepMeals");
            }
            if (Furnitures.Find(x => x.JobGiver != null && (x.JobGiver.HasAvailableCOMwithCOMTags("food_getmeal") || x.JobGiver.HasAvailableCOMwithCOMTags("food_meal"))) != null)
            {
                _typetags.Add("room_type_offerMeals");
            }



            return _typetags;
        }
    }



    public void MoveTo(Character_Trainable c, Room_Instance ri)
    {
        RoomChara.Remove(c);
        this.roomCharaRefs.Remove(c.RefID);
        ri.RoomChara.Add(c);
        ri.roomCharaRefs.Add(c.RefID);

        ri.dustLevel += 10;
        dustLevel += 10;
    }
    public void AddChara(Character_Trainable c)
    {
        RoomChara.Add(c);
        roomCharaRefs.Add(c.RefID);
    }

    VertexPredecessorRecorderObserver<int, TaggedEdge<int, Door_Instance>> _graph = null;

    [JsonIgnore]
    public VertexPredecessorRecorderObserver<int, TaggedEdge<int, Door_Instance>> SameFloorGraphObserver { get
        {
            return _graph;
        } set {
            _graph = value;
            //Debug.Log($"Setting SameFloorGraphObserver for {this.refID}");
        }
    }

    public void RemoveChara(Character_Trainable c)
    {
        RoomChara.Remove(c);
        roomCharaRefs.Remove(c.RefID);
    }
    public void AddChara(int charaRef)
    {
        AddChara(scr_System_CampaignManager.current.FindInstanceByID(charaRef));
    }

    [JsonIgnore]
    public bool isNameDynamic
    { get
        {
            return this.FactionOwner is Manageable_Party;
        } }
    [JsonProperty] private int refID = -1;
    [JsonIgnore] public int RefID { get { return refID; } }

    public string displayNameOverwrite = "";

    public void SetDisplayNameOverwrite(string name)
    {
        displayNameOverwrite = name ?? "";
        _displayNameCache = "";
        _displayNameShortCache = "";
    }

    [JsonIgnore] public Floor_Instance parentFloor = null;

    [JsonIgnore] public bool connectedInFloor = false;

    protected string _displayNameCache = "";
    protected string _displayNameShortCache = "";

    string displayName(string defaultvalue = "")
    {
        if (displayNameOverwrite != "") return LocalizeDictionary.QueryThenParse(displayNameOverwrite);
        else if (defaultvalue != "") return LocalizeDictionary.QueryThenParse(defaultvalue);
        else if (Base != null) return LocalizeDictionary.QueryThenParse(Base.displayName, LocalizeDictionary.QueryThenParse(Base.ID, Base.ID));
        else return "room";
    }

    [JsonIgnore] public string DisplayNameShort
    {
        get
        {
            if (isNameDynamic)
            {
                return (this.FactionOwner as Manageable_Party).ExpeditionName;
            }
            else if (_displayNameShortCache == "")
            {

                if (isRoomPrison)
                {
                    _displayNameShortCache = LocalizeDictionary.QueryThenParse("ui_map_roomName_prison");
                }
                else if (isRoomPrivate)
                {
                    //Debug.LogError("RoomDisplaynameCond1");
                    if (this.FactionOwner == null)
                    {
                        //Debug.Log("PRIVATE ROOM HAS NO FACTION OWNER");
                        _displayNameShortCache = displayName();
                    }
                    else if (OwnerNames.Count > 2)
                    {
                        var owners = String.Join(",", OwnerNames);
                        _displayNameShortCache = displayName("ui_map_roomName_privateroom_more").Replace("$owners$", owners);
                    }
                    else if (OwnerNames.Count > 1)
                    {
                        //Debug.LogError("RoomDisplaynameCond11");
                        _displayNameShortCache = displayName("ui_map_roomName_privateroom_2").Replace("$owner1$", OwnerNames[0]).Replace("$owner2$", OwnerNames[1]);
                    }
                    else if (OwnerNames.Count > 0)
                    {
                        //Debug.LogError("RoomDisplaynameCond11");
                        _displayNameShortCache = displayName("ui_map_roomName_privateroom_1").Replace("$owner$", OwnerNames[0]);
                    }
                    else
                    {
                        //Debug.LogError("RoomDisplaynameCond12");
                        _displayNameShortCache = displayName("ui_map_roomName_privateroom_0");
                    }
                }
                else
                {
                    //Debug.LogError("RoomDisplaynameCond2, isRoomPrivate ["+isRoomPrivate+"] hasFactionOwner ["+(this.factionOwner != null)+"]");
                    _displayNameShortCache = displayName();
                }
            }

            return _displayNameShortCache;
        }
    }


    [JsonIgnore] public string DisplayName { get
        {
            
            if (isNameDynamic)
            {
                return (this.FactionOwner as Manageable_Party).ExpeditionName;
            }
            else if (_displayNameCache == "")
            {
                _displayNameCache = DisplayNameShort;
                var baseroomname = Base == null ? "" : $" ({LocalizeDictionary.QueryThenParse(Base.displayName, LocalizeDictionary.QueryThenParse(Base.ID, Base.ID))})";
                if (isRoomPrison)
                {
                    _displayNameCache += baseroomname;
                }
                else if (isRoomPrivate)
                {
                    //Debug.LogError("RoomDisplaynameCond1");
                    if(this.FactionOwner == null)
                    {
                        //Debug.Log("PRIVATE ROOM HAS NO FACTION OWNER");
                        //
                    }
                    else if (OwnerNames.Count > 2)
                    {
                        _displayNameCache += baseroomname;
                    }
                    else if (OwnerNames.Count > 1)
                    {
                        _displayNameCache += baseroomname;
                    }
                    else if (OwnerNames.Count > 0)
                    {
                        _displayNameCache += baseroomname;
                    }
                    else
                    {
                        _displayNameCache += baseroomname;
                    }
                }
                else
                {
                    //
                }
            }
            return _displayNameCache;
        } }

    [JsonIgnore] Room_Base baseRoom = null;

    public bool HasFurniture_BaseID(string baseID)
    {
        foreach (var i in Furnitures) if (i.FurnitureBase.ID == baseID) return true;
        return false;
    }
    public int HasFurniture_BaseID_Count(string baseID)
    {
        int c = 0;
        foreach (var i in Furnitures) if (i.FurnitureBase.ID == baseID) c++;
        return c;
    }
    //[JsonIgnore] public List<Item_Instance> Items { get { return this.roomItems; } }

    protected List<string> ownerNames = null;
    [JsonIgnore] public List<string> OwnerNames
    {
        get
        {
            if (ownerNames == null)
            {
                this.ownerNames = new List<string>();
                if (this.FactionOwner != null)
                {
                    foreach (var i in FactionOwner.RoomOwners(this.RefID)) ownerNames.Add(scr_System_CampaignManager.current.FindInstanceByID(i).FirstName);
                }

            }
            return ownerNames;
        }
    }
    public void NotifyOwnershipChange(List<int> ownerRefs)
    {
        actorTagContextValid = false;
        this.ownerNames = null;
        this._displayNameCache = "";
        this._displayNameShortCache = "";
        ReassignFurnitureOwnership();
    }

    // ---- furniture (bed) ownership - Docs/Furniture/Plan_FurnitureOccupancy.md §2.2 ----
    // Computed only when the room's ownership or furniture changes (and once after load), then kept on the
    // furniture's job. Nothing per tick.

    [NonSerialized][JsonIgnore] bool _furnitureOwnershipChecked = false;
    [NonSerialized][JsonIgnore] bool _furnitureOwnershipAssigning;
    [NonSerialized][JsonIgnore] bool _furnitureOwnershipPending;
    [NonSerialized][JsonIgnore] bool _bedOwnershipEligibilityCached;
    [NonSerialized][JsonIgnore] bool _canAssignBedOwnership;

    // Rent a separate workspace for recursive callbacks in another room; retain at most four.
    sealed class OwnershipWorkspace
    {
        public readonly List<Job_Furniture> Beds = new List<Job_Furniture>();
        public readonly List<List<int>> Ideal = new List<List<int>>();
        public readonly List<List<int>> Actual = new List<List<int>>();
        public readonly List<int> Owners = new List<int>();
        public readonly Dictionary<int, string> Preferences = new Dictionary<int, string>();
        public readonly HashSet<int> Assigned = new HashSet<int>();

        public void Clear()
        {
            Beds.Clear();
            Owners.Clear();
            Preferences.Clear();
            Assigned.Clear();
            for (int i = 0; i < Ideal.Count; i++) { Ideal[i].Clear(); Actual[i].Clear(); }
        }
    }
    static readonly Stack<OwnershipWorkspace> _ownershipPool = new Stack<OwnershipWorkspace>();

    /// <summary>First read after load: validate even nonempty saved owners once. Cheap flag check afterwards.</summary>
    public void EnsureFurnitureOwnership()
    {
        if (_furnitureOwnershipChecked || _furnitureOwnershipAssigning) return;
        ReassignFurnitureOwnership();
    }

    /// <summary>Occupancy removal only: ordinary occupancy changes never initiate an ownership scan.</summary>
    internal void ReassignPendingFurnitureOwnership()
    {
        if (_furnitureOwnershipPending && !_furnitureOwnershipAssigning) ReassignFurnitureOwnership();
    }

    /// <summary>Event-driven, stable, capacity-limited matching; occupied beds keep their owners until vacated.</summary>
    public void ReassignFurnitureOwnership()
    {
        if (_furnitureOwnershipAssigning) return;
        _furnitureOwnershipAssigning = true;
        var work = _ownershipPool.Count > 0 ? _ownershipPool.Pop() : new OwnershipWorkspace();
        try
        {
            _furnitureOwnershipPending = false;
            var beds = work.Beds;
            if (!CollectOwnershipCandidates(work))
            {
                (FactionOwner as Manageable)?.SyncCellBeds(this);
                _furnitureOwnershipChecked = true;
                return;
            }

            (FactionOwner as Manageable)?.SyncCellBeds(this);
            MatchFurnitureOwners(work, work.Ideal, false);
            MatchFurnitureOwners(work, work.Actual, true);
            bool occupied = false, blocked = false;
            for (int b = 0; b < beds.Count; b++)
            {
                var current = beds[b].OwnerRefs;
                var actual = work.Actual[b];
                var ideal = work.Ideal[b];
                occupied |= beds[b].OccupantRefs.Count > 0;
                if (ideal.Count != actual.Count) blocked = true;
                else for (int i = 0; i < ideal.Count; i++) if (!actual.Contains(ideal[i])) blocked = true;
                bool changed = current.Count != actual.Count;
                if (!changed)
                    for (int i = 0; i < current.Count; i++) if (current[i] != actual[i]) { changed = true; break; }
                if (changed) beds[b].Ownership_Set(actual);
            }
            _furnitureOwnershipPending = occupied && blocked;
            _furnitureOwnershipChecked = true;
        }
        finally
        {
            _furnitureOwnershipAssigning = false;
            work.Clear();
            if (_ownershipPool.Count < 4) _ownershipPool.Push(work);
        }
    }

    /// <summary>
    /// Puts actorRefs (room owners here) on one ownership bed together - NPCInit.actors at setup. The bed one of them
    /// already owns if it takes them all, else the one with the fewest other owners; capacity and bed type
    /// (BedPreferenceUtility.Allows) must fit everyone, an occupied bed is never used. The others' old beds drop them, then
    /// the normal matching runs and keeps the shared bed (it keeps existing assignments first). False = no bed fits.
    /// </summary>
    public bool AssignSharedBed(List<int> actorRefs)
    {
        if (actorRefs == null || actorRefs.Count == 0 || _furnitureOwnershipAssigning) return false;
        var faction = FactionOwner as Manageable;
        if (faction == null || roomJobFurnitures == null) return false;
        var owners = faction.RoomOwners(RefID);
        for (int i = 0; i < actorRefs.Count; i++) if (owners == null || !owners.Contains(actorRefs[i])) return false;

        Job_Furniture best = null;
        int bestOthers = int.MaxValue;
        bool bestHeld = false;
        for (int b = 0; b < roomJobFurnitures.Count; b++)
        {
            if (!(roomJobFurnitures[b].JobGiver is Job_Furniture bed) || !bed.AssignsOwnership || bed.OccupantRefs.Count > 0
                || faction.IsCellBed(RefID, bed.RefID)) continue;
            int others = 0;
            bool held = false;
            var current = bed.OwnerRefs;
            for (int i = 0; i < current.Count; i++)
            {
                if (actorRefs.Contains(current[i])) held = true;
                else others++;
            }
            if (others + actorRefs.Count > bed.Capacity) continue;
            bool fits = true;
            for (int i = 0; i < actorRefs.Count && fits; i++)
            {
                var actor = scr_System_CampaignManager.current.FindInstanceByID(actorRefs[i]);
                fits = BedPreferenceUtility.Allows(BedPreferenceUtility.GetPriority(BedPreferenceUtility.GetEffectiveType(actor, faction)), bed);
            }
            if (!fits) continue;
            // a bed one of them already holds wins, then the fewest other owners
            if (best == null || (held && !bestHeld) || (held == bestHeld && others < bestOthers))
            { best = bed; bestOthers = others; bestHeld = held; }
        }
        if (best == null)
        {
            Debug.LogWarning($"AssignSharedBed: no ownership bed in room [{RefID}] fits {actorRefs.Count} actors together");
            return false;
        }

        for (int b = 0; b < roomJobFurnitures.Count; b++)
        {
            if (!(roomJobFurnitures[b].JobGiver is Job_Furniture bed) || !bed.AssignsOwnership || faction.IsCellBed(RefID, bed.RefID)) continue;
            var current = bed.OwnerRefs;
            var next = new List<int>(current.Count + actorRefs.Count);
            for (int i = 0; i < current.Count; i++) if (!actorRefs.Contains(current[i])) next.Add(current[i]);
            if (bed == best) next.AddRange(actorRefs);
            if (next.Count != current.Count || bed == best) bed.Ownership_Set(next);
        }
        ReassignFurnitureOwnership();
        return true;
    }

    /// <summary>Fills work with this room's ownership beds and its faction's room owners. False when the room has no such bed.</summary>
    bool CollectOwnershipCandidates(OwnershipWorkspace work)
    {
        var beds = work.Beds;
        var cellFaction = FactionOwner as Manageable;
        if (roomJobFurnitures != null)
        {
            // a cell (prison bed holding a prisoner) is no bed for the room's owners (Docs/Prison/Plan_PrisonRework.md §3)
            for (int i = 0; i < roomJobFurnitures.Count; i++)
                if (roomJobFurnitures[i].JobGiver is Job_Furniture jf && jf.AssignsOwnership
                    && (cellFaction == null || !cellFaction.IsCellBed(RefID, jf.RefID))) beds.Add(jf);
        }
        if (beds.Count == 0) return false;
        while (work.Ideal.Count < beds.Count)
        {
            work.Ideal.Add(new List<int>());
            work.Actual.Add(new List<int>());
        }
        // Party rooms deliberately have no individual bed owners.
        var faction = FactionOwner as Manageable;
        var owners = faction?.RoomOwners(RefID);
        if (owners != null)
            for (int i = 0; i < owners.Count; i++)
            {
                int actorRef = owners[i];
                var actor = scr_System_CampaignManager.current.FindInstanceByID(actorRef);
                if (actor == null || work.Preferences.ContainsKey(actorRef)) continue;
                work.Owners.Add(actorRef);
                work.Preferences.Add(actorRef, BedPreferenceUtility.GetEffectiveType(actor, faction));
            }
        return true;
    }

    /// <summary>Number of non-cell ownership beds currently in this room.</summary>
    public int CountOwnershipBeds()
    {
        if (roomJobFurnitures == null) return 0;
        var faction = FactionOwner as Manageable;
        int count = 0;
        for (int i = 0; i < roomJobFurnitures.Count; i++)
            if (roomJobFurnitures[i].JobGiver is Job_Furniture jf && jf.AssignsOwnership
                && (faction == null || !faction.IsCellBed(RefID, jf.RefID))) count++;
        return count;
    }

    /// <summary>
    /// Furniture removal, or a bed becoming a cell (Manageable.AssignCell): a room owner no remaining bed can take
    /// (capacity / bed type) loses the room, and any non-player owner now forced to share a remaining bed without
    /// permanent permission_share_bed also loses the room when another empty assignable room exists in the faction.
    /// Matched ignoring occupancy, so an owner only kept out by a sleeper stays. A room left without any ownership
    /// bed is RemoveFurniture's ClearRoomOwnership case, not this one.
    /// </summary>
    internal void ReleaseOwnersWithoutBed()
    {
        var faction = FactionOwner as Manageable;
        if (faction == null || _furnitureOwnershipAssigning) return;
        List<int> release = null;
        var work = _ownershipPool.Count > 0 ? _ownershipPool.Pop() : new OwnershipWorkspace();
        try
        {
            if (!CollectOwnershipCandidates(work)) return;
            MatchFurnitureOwners(work, work.Ideal, false);
            for (int i = 0; i < work.Owners.Count; i++)
            {
                if (work.Assigned.Contains(work.Owners[i])) continue;
                if (release == null) release = new List<int>();
                release.Add(work.Owners[i]);
            }

            // If another empty assignable room exists in the faction, release unwilling co-sharers forced onto a bed.
            if (faction.HasEmptyAssignableRoom(RefID))
            {
                var campaign = scr_System_CampaignManager.current;
                int playerRef = campaign?.Player != null ? campaign.Player.RefID : -1;
                for (int b = 0; b < work.Beds.Count; b++)
                {
                    var list = work.Ideal[b];
                    if (list.Count <= 1) continue;
                    for (int j = list.Count - 1; j >= 0 && list.Count > 1; j--)
                    {
                        int actorRef = list[j];
                        if (actorRef == playerRef) continue;
                        var actor = campaign?.FindInstanceByID(actorRef);
                        if (actor == null) continue;
                        bool willing = false;
                        for (int k = 0; k < list.Count; k++)
                        {
                            if (k == j) continue;
                            var other = campaign.FindInstanceByID(list[k]);
                            if (other != null && PermissionService.HasPermanentShareBed(actor, other)) { willing = true; break; }
                        }
                        if (!willing)
                        {
                            list.RemoveAt(j);
                            if (release == null) release = new List<int>();
                            if (!release.Contains(actorRef)) release.Add(actorRef);
                        }
                    }
                }
            }
        }
        finally
        {
            work.Clear();
            if (_ownershipPool.Count < 4) _ownershipPool.Push(work);
        }
        // after the workspace is returned: each removal re-runs ReassignFurnitureOwnership through NotifyOwnershipChange
        if (release != null)
            for (int i = 0; i < release.Count; i++) faction.RemoveRoomOwnership(release[i], RefID);
    }

    static void MatchFurnitureOwners(OwnershipWorkspace work, List<List<int>> result, bool preserveOccupied)
    {
        var beds = work.Beds;
        var assigned = work.Assigned;
        assigned.Clear();
        if (preserveOccupied)
            for (int b = 0; b < beds.Count; b++)
            {
                if (beds[b].OccupantRefs.Count == 0) continue;
                // Freeze the whole occupied bed, including absent co-owners. Never wake or evict anyone.
                result[b].AddRange(beds[b].OwnerRefs);
                for (int i = 0; i < result[b].Count; i++) assigned.Add(result[b][i]);
                for (int i = 0; i < beds[b].OccupantRefs.Count; i++) assigned.Add(beds[b].OccupantRefs[i]);
            }

        // Keep matching assignments, fill matching slots, keep fallback assignments, fill any legal slot.
        for (int pass = 0; pass < 4; pass++)
            for (int i = 0; i < work.Owners.Count; i++)
            {
                int actorRef = work.Owners[i];
                if (assigned.Contains(actorRef)) continue;
                var bedPriority = BedPreferenceUtility.GetPriority(work.Preferences[actorRef]);
                int best = -1, fewestOwners = int.MaxValue;
                for (int b = 0; b < beds.Count; b++)
                {
                    var bed = beds[b];
                    if (!BedPreferenceUtility.Allows(bedPriority, bed)) continue;
                    if (preserveOccupied && bed.OccupantRefs.Count > 0) continue;
                    if (result[b].Count >= bed.Capacity) continue;
                    if ((pass == 0 || pass == 2) && !bed.OwnerRefs.Contains(actorRef)) continue;
                    if (pass < 2 && bed.ParentInstance.FurnitureBase.BedTypeID != work.Preferences[actorRef]) continue;
                    if (pass == 0 || pass == 2) { best = b; break; }
                    if (result[b].Count < fewestOwners) { best = b; fewestOwners = result[b].Count; }
                }
                if (best < 0) continue;
                result[best].Add(actorRef);
                assigned.Add(actorRef);
            }

        SeparateUnpermittedBedSharers(work, result, preserveOccupied);
        ConsolidatePermittedBedPartners(work, result, preserveOccupied);
    }

    /// <summary>
    /// When a room gains a new empty bed, owners who were forced to share a bed without permanent permission_share_bed
    /// move onto an empty bed of their own (respecting bed preference and occupied-bed freeze).
    /// </summary>
    static void SeparateUnpermittedBedSharers(OwnershipWorkspace work, List<List<int>> result, bool preserveOccupied)
    {
        var beds = work.Beds;
        if (beds.Count < 2) return;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return;

        for (int b = 0; b < beds.Count; b++)
        {
            var list = result[b];
            if (list.Count <= 1) continue;
            if (preserveOccupied && beds[b].OccupantRefs.Count > 0) continue;

            for (int j = list.Count - 1; j >= 0 && list.Count > 1; j--)
            {
                int actorRef = list[j];
                var actor = campaign.FindInstanceByID(actorRef);
                if (actor == null) continue;

                bool hasPartnerOnBed = false;
                for (int k = 0; k < list.Count; k++)
                {
                    if (k == j) continue;
                    var other = campaign.FindInstanceByID(list[k]);
                    if (other != null && (PermissionService.HasPermanentShareBed(actor, other)
                        || PermissionService.HasPermanentShareBed(other, actor)))
                    { hasPartnerOnBed = true; break; }
                }
                if (hasPartnerOnBed) continue;

                var pref = work.Preferences[actorRef];
                var priority = BedPreferenceUtility.GetPriority(pref);
                int emptyBed = -1;
                for (int t = 0; t < beds.Count; t++)
                {
                    if (t == b || result[t].Count > 0) continue;
                    if (preserveOccupied && beds[t].OccupantRefs.Count > 0) continue;
                    if (!BedPreferenceUtility.Allows(priority, beds[t])) continue;
                    bool matchesPref = beds[t].ParentInstance?.FurnitureBase?.BedTypeID == pref;
                    if (matchesPref) { emptyBed = t; break; }
                    if (emptyBed < 0) emptyBed = t;
                }
                if (emptyBed < 0) continue;

                list.RemoveAt(j);
                result[emptyBed].Add(actorRef);
            }
        }
    }

    /// <summary>
    /// Room owners who granted permanent permission_share_bed to another room owner prefer sharing that partner's bed
    /// (preferring the player when applicable), provided capacity, bed preference and occupancy rules allow it.
    /// </summary>
    static void ConsolidatePermittedBedPartners(OwnershipWorkspace work, List<List<int>> result, bool preserveOccupied)
    {
        var beds = work.Beds;
        if (work.Owners.Count < 2 || beds.Count < 1) return;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return;
        int playerRef = campaign.Player != null ? campaign.Player.RefID : -1;

        for (int i = 0; i < work.Owners.Count; i++)
        {
            int actorRef = work.Owners[i];
            int myBed = -1;
            for (int b = 0; b < beds.Count; b++)
                if (result[b].Contains(actorRef)) { myBed = b; break; }
            if (myBed < 0) continue;
            if (preserveOccupied && beds[myBed].OccupantRefs.Count > 0) continue;

            var actor = campaign.FindInstanceByID(actorRef);
            if (actor == null) continue;

            // Already sharing a bed with a permanent share-bed partner -> keep it.
            bool alreadySharing = false;
            var myList = result[myBed];
            for (int j = 0; j < myList.Count; j++)
            {
                int otherRef = myList[j];
                if (otherRef == actorRef) continue;
                var other = campaign.FindInstanceByID(otherRef);
                if (other != null && PermissionService.HasPermanentShareBed(actor, other)) { alreadySharing = true; break; }
            }
            if (alreadySharing) continue;

            var actorPriority = BedPreferenceUtility.GetPriority(work.Preferences[actorRef]);
            int bestMoveToBed = -1;
            bool bestMoveIsPlayer = false;
            int bestPullBed = -1;
            int bestPullPartnerRef = -1;
            bool bestPullIsPlayer = false;
            int bestSwapBed = -1;
            int bestSwapOtherRef = -1;
            bool bestSwapIsPlayer = false;

            for (int b = 0; b < beds.Count; b++)
            {
                if (b == myBed) continue;
                if (preserveOccupied && beds[b].OccupantRefs.Count > 0) continue;
                var list = result[b];
                for (int j = 0; j < list.Count; j++)
                {
                    int partnerRef = list[j];
                    var partner = campaign.FindInstanceByID(partnerRef);
                    if (partner == null || !PermissionService.HasPermanentShareBed(actor, partner)) continue;
                    bool isPlayer = partnerRef == playerRef;

                    if (list.Count < beds[b].Capacity && BedPreferenceUtility.Allows(actorPriority, beds[b]))
                    {
                        if (bestMoveToBed < 0 || (isPlayer && !bestMoveIsPlayer))
                        { bestMoveToBed = b; bestMoveIsPlayer = isPlayer; }
                    }
                    else if (result[myBed].Count < beds[myBed].Capacity
                        && (isPlayer || PermissionService.HasPermanentShareBed(partner, actor))
                        && work.Preferences.TryGetValue(partnerRef, out var partnerPref)
                        && BedPreferenceUtility.Allows(BedPreferenceUtility.GetPriority(partnerPref), beds[myBed]))
                    {
                        if (bestPullBed < 0 || (isPlayer && !bestPullIsPlayer))
                        { bestPullBed = b; bestPullPartnerRef = partnerRef; bestPullIsPlayer = isPlayer; }
                    }
                    else if (BedPreferenceUtility.Allows(actorPriority, beds[b]))
                    {
                        // Partner's bed is full: swap with a non-partner occupant on that bed if they fit on myBed.
                        for (int k = 0; k < list.Count; k++)
                        {
                            int candidateRef = list[k];
                            if (candidateRef == partnerRef) continue;
                            var candidate = campaign.FindInstanceByID(candidateRef);
                            if (candidate == null) continue;
                            if (PermissionService.HasPermanentShareBed(candidate, partner) || PermissionService.HasPermanentShareBed(partner, candidate)) continue;
                            if (!work.Preferences.TryGetValue(candidateRef, out var candPref)
                                || !BedPreferenceUtility.Allows(BedPreferenceUtility.GetPriority(candPref), beds[myBed])) continue;
                            if (bestSwapBed < 0 || (isPlayer && !bestSwapIsPlayer))
                            { bestSwapBed = b; bestSwapOtherRef = candidateRef; bestSwapIsPlayer = isPlayer; }
                            break;
                        }
                    }
                }
            }

            if (bestMoveToBed >= 0)
            {
                result[myBed].Remove(actorRef);
                result[bestMoveToBed].Add(actorRef);
            }
            else if (bestPullBed >= 0)
            {
                result[bestPullBed].Remove(bestPullPartnerRef);
                result[myBed].Add(bestPullPartnerRef);
            }
            else if (bestSwapBed >= 0)
            {
                result[myBed].Remove(actorRef);
                result[bestSwapBed].Remove(bestSwapOtherRef);
                result[bestSwapBed].Add(actorRef);
                result[myBed].Add(bestSwapOtherRef);
            }
        }
    }

    /// <summary>Ownership eligibility is not room privacy: a typed pet bed need not make a living room private.</summary>
    [JsonIgnore] public bool CanAssignBedOwnership
    {
        get
        {
            if (_bedOwnershipEligibilityCached) return _canAssignBedOwnership;
            _bedOwnershipEligibilityCached = true;
            _canAssignBedOwnership = false;
            // jail rooms too: a prison bed nobody is held in is a normal bed (Docs/Prison/Plan_PrisonRework.md)
            for (int i = 0; i < FurnitureCount; i++)
            {
                var furniture = GetFurniture(i);
                if (furniture?.JobGiver != null && furniture.JobGiver.AssignsOwnership
                    && !string.IsNullOrEmpty(furniture.FurnitureBase?.BedTypeID)) { _canAssignBedOwnership = true; break; }
            }
            return _canAssignBedOwnership;
        }
    }

    public Inventory Inventory = new Inventory();

    [JsonProperty] string baseFloorID = "";
    /// <summary>Persisted separately from floor templates; may be attached to a live floor at runtime.</summary>
    public bool isStandalone = false;
    [JsonProperty] string baseRoomID = "";
    [JsonIgnore] internal string TemplateRoomID => baseRoomID;

    /// <summary>Rebind only template identity; keep this room's saved furniture, jobs and ownership intact.</summary>
    internal void ChangeTemplateFloorID(string floorID)
    {
        baseRoom = null;
        baseFloorID = floorID;
        _displayNameCache = "";
        _displayNameShortCache = "";
    }

    [JsonIgnore] public Room_Base Base
    {
        get
        {
            // the floor template may have been removed from the data since the save was made (the floor then drops this room on load)
            if (baseRoom == null && baseRoomID != "Debug") baseRoom = scr_System_Serializer.current.GetByNameOrID_Floor_Base(baseFloorID)?.GetRoom(baseRoomID);
            //else baseRoom = new Room_Base();
            return baseRoom;
        }
    }

    Dictionary<FurnitureBase, int> displayableFurnitures = null;
    [JsonIgnore] public Dictionary<FurnitureBase, int> DisplayableFurnitures 
    { 
        get 
        { 
            if (displayableFurnitures == null)
            {
                displayableFurnitures = new Dictionary<FurnitureBase, int>();
                foreach(var inst in Furnitures)
                {
                    if (!inst.noDisplay)
                    {
                        if (displayableFurnitures.ContainsKey(inst.FurnitureBase)) displayableFurnitures[inst.FurnitureBase] += 1;
                        else displayableFurnitures.Add(inst.FurnitureBase, 1);
                    }
                }
            }
            return displayableFurnitures; 
        } 
    }

    [JsonIgnore] public string DisplayableFurnitureNames
    {
        get
        {
            string multiples = LocalizeDictionary.QueryThenParse("ui_entry_multipleCount");
            List<string> names = new List<string>();
            foreach (KeyValuePair<FurnitureBase, int> kvp in DisplayableFurnitures) names.Add(kvp.Value > 1 ? multiples.Replace("$item$", kvp.Key.DisplayName).Replace("$count$", kvp.Value.ToString()) : kvp.Key.DisplayName);
            return LocalizeDictionary.QueryThenParse("ui_room_furnitureList").Replace("$list$", names.Count > 0 ? String.Join(LocalizeDictionary.QueryThenParse("ui_entry_separator"), names) : "-");
        }
    }

    protected List<I_CanEndJob> recorders = new List<I_CanEndJob>();
    /// <summary>
    /// Parallel to recorders: what each one recorded this update, from its own viewpoint (Job_Recording.TryGetViewScope -
    /// a divider blocking visibility hides its inside from a camera outside and the other way round).
    /// Docs/Furniture/Plan_DividerVisibility.md §2.4
    /// </summary>
    protected List<RecorderBuffer> recorderBuffers = new List<RecorderBuffer>();
    protected class RecorderBuffer
    {
        public MessageCollect kols = new MessageCollect(false, false);
        public bool stored = false;
    }
    //protected List<ActionPackageRecords> apRecords = new List<ActionPackageRecords>();

    /// <summary> recorder i's viewpoint; false = it films the whole room </summary>
    bool TryGetRecorderScope(int i, out int scope)
    {
        scope = -1;
        return recorders[i] is Job_Recording rec && rec.TryGetViewScope(this, out scope);
    }

    bool RecorderSees(int i, I_Records r)
    {
        if (!TryGetRecorderScope(i, out int scope)) return true;
        return !MapUtility.RecordHiddenFromScope(scope, this, r);
    }

    bool RecorderSees(int i, ActionPackage ap)
    {
        if (!FurnitureOccupancyUtility.AnyoneInBlockingDivider) return true;
        if (!TryGetRecorderScope(i, out int scope)) return true;
        return MapUtility.CanSeeScope(scope, MapUtility.PackageScope(ap));
    }

    public void CaptureAPSnapshot(ActionPackage ap)
    {
        if (!this.HasRecording) return;
        if (ap == null) return;
        for (int i = 0; i < recorders.Count; i++)
        {
            if (!RecorderSees(i, ap)) continue;
            var buffer = recorderBuffers[i];
            buffer.kols.apRecords.Add(new ActionPackageRecords(ap));
            buffer.stored = true;
        }
        // merge ap
        //this.kols.Merge(ap.mcol);
    }

    public void NotifyKojoCollect(KojoCollector kol, MessageCollect_Type type = MessageCollect_Type.kojo)
    {
        if (recorders.Count < 1) return;
        if (type != MessageCollect_Type.kojo && type != MessageCollect_Type.kojo_after)
        {
            Debug.LogError($"error NotifyKojoCollect cannot add KojoCollector into other types [{type}]");
            return;
        }
        for (int i = 0; i < recorders.Count; i++)
        {
            if (!RecorderSees(i, kol)) continue;
            var buffer = recorderBuffers[i];
            if (type == MessageCollect_Type.kojo) buffer.kols.AddKojo(kol);
            else buffer.kols.AddKojoAfter(kol);
            buffer.stored = true;
        }
    }
    public void NotifyDescCollect(I_Records kol, MessageCollect_Type type = MessageCollect_Type.before)
    {
        if (recorders.Count < 1) return;
        if (!kol.isValid)
        {
            Debug.LogError("error message invalid skipping");
            return;
        }
        if (type != MessageCollect_Type.checks && type != MessageCollect_Type.results && type != MessageCollect_Type.before
            && type != MessageCollect_Type.after && type != MessageCollect_Type.exp)
        {
            Debug.LogError($"error NotifyKojoCollect cannot add DescriptionCollector into other types [{type}]");
            return;
        }

        for (int i = 0; i < recorders.Count; i++)
        {
            if (!RecorderSees(i, kol)) continue;
            var kols = recorderBuffers[i].kols;
            switch (type)
            {
                case MessageCollect_Type.checks:
                    kols.AddMessage_Checks(kol, null); break;
                case MessageCollect_Type.results:
                    kols.AddMessage_Results(kol, null); break;
                case MessageCollect_Type.before:
                    kols.AddMessage_Before(kol, null); break;
                case MessageCollect_Type.after:
                    kols.AddMessage_After(kol, null); break;
                case MessageCollect_Type.exp:
                    kols.AddMessage_EXP(kol, null);  break;
            }
            recorderBuffers[i].stored = true;
        }
    }

    public void AddCollector(I_CanEndJob job)
    {
        if (!recorders.Contains(job))
        {
            recorders.Add(job);
            recorderBuffers.Add(new RecorderBuffer());
            scr_System_CampaignManager.current.NotifyRoomSpecialUpdate(this);
        }
    }

    /// <summary>
    /// Records an externally-built MessageCollect into this room's recording - the whole-entry
    /// counterpart of the per-message NotifyDescCollect/NotifyKojoCollect and per-AP
    /// CaptureAPSnapshot paths. Used by scr_panel_logs's Confirm (RecordConfirmedResponse): LLM
    /// inner APs run with suppressRoomRecording so their individual messages never reach the
    /// recording, and the confirmed final response is submitted here as ONE consolidated entry
    /// (the narrative as a single message, with every executed AP registered in its apRecords).
    /// </summary>
    public void RecordLLMEntry(MessageCollect mc)
    {
        if (recorders.Count < 1 || mc == null) return;
        for (int i = 0; i < recorders.Count; i++)
        {
            var buffer = recorderBuffers[i];
            if (FurnitureOccupancyUtility.AnyoneInBlockingDivider && TryGetRecorderScope(i, out int scope))
            {
                // this recorder's view of the entry only
                var seen = new MessageCollect(false, false);
                seen.Merge(mc, false);
                seen.DropHiddenFromScope(scope, this);
                buffer.kols.Merge(seen, false);
            }
            else buffer.kols.Merge(mc, false);
            buffer.stored = true;
        }
    }

    [JsonIgnore]
    public bool HasRecording { get
        {
            return recorders.Count > 0;
        } }

    /// <summary>
    /// The job collects its own log (what it saw this update). Buffers are renewed by ClearRecords after every recorder
    /// has collected; !renew_recording drops the recorder here.
    /// </summary>
    public MessageCollect Collect(I_CanEndJob job, bool renew_recording)
    {
        int i = recorders.IndexOf(job);
        if (i < 0) return null;
        var buffer = recorderBuffers[i];
        if (!renew_recording)
        {
            recorders.RemoveAt(i);
            recorderBuffers.RemoveAt(i);
        }
        return buffer.stored ? buffer.kols : null;
    }
    public List<I_CanEndJob> GetCollectors()
    {
        return recorders;
    }
    public void ClearRecords()
    {
        for (int i = 0; i < recorderBuffers.Count; i++)
        {
            recorderBuffers[i].kols = new MessageCollect(false, false);
            recorderBuffers[i].stored = false;
        }
    }


    [JsonIgnore]
    public string DisplayableFurnitureNames_withLink
    {
        get
        {
            string multiples = LocalizeDictionary.QueryThenParse("ui_entry_multipleCount");
            List<string> names = new List<string>();
            foreach (KeyValuePair<FurnitureBase, int> kvp in DisplayableFurnitures) names.Add("<link="+kvp.Key.ID + "_tooltip" + ">" + (kvp.Value > 1 ? multiples.Replace("$item$", kvp.Key.DisplayName).Replace("$count$", kvp.Value.ToString()) : kvp.Key.DisplayName) + "</link>");
            return LocalizeDictionary.QueryThenParse("ui_room_furnitureList").Replace("$list$", names.Count > 0 ? String.Join(LocalizeDictionary.QueryThenParse("ui_entry_separator"), names) : "-");
        }
    }

    /// <summary>
    /// Register this room's refID
    /// </summary>
    /// <param name="refID"></param>
    public void Register(int refID)
    {
        roomJobRefs = new List<int>();
        this.furnitures = new List<FurnitureInstance>();
        this.refID = refID;

        if (baseRoomID != "Debug")
        {
            foreach (string f in Base.furnitureIDs) AddFurniture(f);
            if (!baseRoom.noCleaning) AddFurniture(scr_System_Serializer.current.GetByNameOrID_FurnitureBase("furniture_marker_cleaning"));
        }
    }

    

    public FurnitureInstance AddFurniture(FurnitureBase baseFurniture)
    {
        if (baseFurniture == null) return null;

        FurnitureInstance inst = new FurnitureInstance(this, baseFurniture);

        if (inst.JobGiver != null)
        {
            roomJobRefs.Add(inst.JobGiver.RefID);
            roomJobFurnitures.Add(inst);
        }
        else this.furnitures.Add(inst);

        // caches first: NotifyFurnitureChange -> RefreshRoomJobs reads Jobs to set the new job's FactionOwner
        roomJobs = null;
        displayableFurnitures = null;
        InvalidateFurnitureDependentCache();

        if (this.FactionOwner != null) FactionOwner.NotifyFurnitureChange(this);

        if (inst.JobGiver != null && inst.JobGiver.AssignsOwnership) ReassignFurnitureOwnership();

        return inst;
    }


    [JsonProperty] protected string factionOwnerRef = "";
    [JsonProperty] protected string factionOwnerPartyRef = "";

    /// <summary>
    /// Should only be called by map serialization rebuilt
    /// </summary>
    [JsonIgnore]
    public string FactionOwnerRef
    {
        get
        {
            if (factionOwnerPartyRef != "") return factionOwnerPartyRef;
            else return factionOwnerRef;
        }
    }

    protected I_IsJobGiver factionOwner = null;
    [JsonIgnore] public I_IsJobGiver FactionOwner 
    { 
        get {
            if (factionOwner == null && factionOwnerRef != "")
            {
                var f = scr_System_CampaignManager.current.FindFactionByID(factionOwnerRef);
                if (factionOwnerPartyRef != "")
                {
                    factionOwner = f.GetParty(factionOwnerPartyRef);
                }
                else
                {
                    factionOwner = scr_System_CampaignManager.current.FindFactionByID(factionOwnerRef);
                }
            }
            return factionOwner;
        } set
        {
            var a = value as Manageable;
            var b = value as Manageable_Party;
            if (b != null)
            {
                factionOwnerRef = b.OwnerFaction.ID;
                factionOwnerPartyRef = b.ID;
            }
            else if (a != null)
            {
                factionOwnerRef = a.ID;
                factionOwnerPartyRef = "";
            }
            else
            {
                Debug.LogError("Error setting FactionOwner");
                return;
            }
            factionOwner = value;
            NotifyOwnershipChange(null);
        }
    }

    public int dustLevel = 0;

    public void Tick()
    {
        if (this.Base != null && !this.Base.noCleaning && RoomChara.Count > 0 && FactionOwner != null && FactionOwner.isPlayerFaction)
        {
            dustLevel += RoomChara.Count;
            if (dustLevel >= 5000)
            {
                var dust = WorldManager.Instantiate("item_dust", "", dustLevel / 5000);
                dustLevel %= 5000;
                AddItem(dust);
            }
        }
    }

    public void SetFaction(I_IsJobGiver org)
    {
        this.FactionOwner = org;
        foreach (var furniture in this.Furnitures)
        {
            if (furniture.JobGiver == null) continue;
            // Job's setter updates its saved refs but only clears its cached owner on null.
            furniture.JobGiver.FactionOwner = null;
            furniture.JobGiver.FactionOwner = org;
        }
    }

    public FurnitureInstance AddFurniture(string s)
    {
        return AddFurniture(scr_System_Serializer.current.GetByNameOrID_FurnitureBase(s));
    }

    public bool RemoveFurniture(FurnitureInstance inst)
    {
        if (inst == null) return false;
        bool removed;
        // read before the job is disposed below
        bool wasOwnedFurniture = inst.JobGiver != null && inst.JobGiver.AssignsOwnership;
        if (inst.JobGiver != null)
        {
            var job = inst.JobGiver;
            removed = roomJobFurnitures.Remove(inst);
            if (removed)
            {
                roomJobRefs.Remove(job.RefID);

                // evict every actor still assigned to this job before it's disposed/unregistered -
                // otherwise their Character_Trainable.CurrentJob is left pointing at a job that no
                // longer resolves via FindJobInstanceByID, which surfaces as errors on the next save/load
                foreach (var charaRef in new List<int>(job.actorRefID))
                {
                    scr_System_CampaignManager.current.FindInstanceByID(charaRef)?.ChangeCurrentJob(null);
                }
                if (job is Job_Furniture jf)
                {
                    FurnitureOccupancyUtility.EvictAll(jf, OccupancyReason.FurnitureRemoved);
                    // a lingering reference to the removed bed must not still name owners
                    if (jf.AssignsOwnership) jf.Ownership_Set(null);
                }

                this.FactionOwner?.RemoveJobPost(job);
                job.DisposeInternal();
                scr_System_CampaignManager.current.Unregister(job);
                roomJobs = null;
            }
        }
        else
        {
            removed = furnitures.Remove(inst);
        }

        if (removed)
        {
            InvalidateFurnitureDependentCache();
            if (wasOwnedFurniture)
            {
                ReassignFurnitureOwnership();
                ReleaseOwnersWithoutBed();
            }

            if (this.FactionOwner != null)
            {
                FactionOwner.NotifyFurnitureChange(this);
                if (!isRoomPrivate && !CanAssignBedOwnership) (this.FactionOwner as Manageable)?.ClearRoomOwnership(this.RefID);
            }
            displayableFurnitures = null;
        }
        return removed;
    }


    [JsonProperty] private List<int> roomJobRefs = new List<int>();
    private List<Job> roomJobs = null;
    [JsonIgnore] public List<Job> Jobs 
    { 
        get { 
            if (roomJobs == null)
            {
                roomJobs = new List<Job>();
                foreach(var i in roomJobRefs)
                {
                    // a ref left behind by a job dropped on load (its furniture no longer exists)
                    var job = scr_System_CampaignManager.current.FindJobInstanceByID(i);
                    if (job != null) roomJobs.Add(job);
                }
            }
            return roomJobs;
        } 
    }


    [JsonProperty] private List<FurnitureInstance> furnitures = new List<FurnitureInstance>();
    private List<FurnitureInstance> roomJobFurnitures = new List<FurnitureInstance>();
    [JsonIgnore] internal int FurnitureCount => (furnitures?.Count ?? 0) + (roomJobFurnitures?.Count ?? 0);

    // Read-only scans only; callers that mutate furniture still need the Furnitures snapshot.
    internal FurnitureInstance GetFurniture(int index)
    {
        if ((uint)index >= (uint)FurnitureCount) throw new ArgumentOutOfRangeException(nameof(index));
        int count = furnitures?.Count ?? 0;
        return index < count ? furnitures[index] : roomJobFurnitures[index - count];
    }

    [JsonIgnore] public List<FurnitureInstance> Furnitures
    {
        get
        {
            var list = new List<FurnitureInstance>();
            if (furnitures != null) list.AddRange(furnitures);
            if (this.roomJobFurnitures != null) list.AddRange(roomJobFurnitures);
            return list;
        }
    }

    /// <summary>
    /// Load cleanup: forget a furniture job that was dropped before deserializing (its furniture base no longer exists).
    /// </summary>
    public void DropMissingJobRef(int jobRefID)
    {
        roomJobRefs.Remove(jobRefID);
        roomJobs = null;
        displayableFurnitures = null;
    }

    public void RegisterJobFurniture(Job_Furniture j, FurnitureInstance i)
    {
        //Debug.Log("Re-registering furniture [" + i.DisplayName + "] from job [" + j.DisplayName + "]");
        if (!this.roomJobRefs.Contains(j.RefID)) this.roomJobRefs.Add(j.RefID);
        if (this.roomJobFurnitures == null) this.roomJobFurnitures=new List<FurnitureInstance>();
        if (!this.roomJobFurnitures.Contains(i)) roomJobFurnitures.Add(i);
        //if (!this.furnituresMergedCache.Contains(i)) this.furnituresMergedCache.Add(i);
    }

    public string roomImageOverride = "";

    [JsonIgnore]
    public string RoomImagePath
    {
        get
        {
            if (roomImageOverride != "") return roomImageOverride;
            if (this.Base != null) return this.Base.roomImagePath;
            return "";
        }
    }

/// <summary>
/// DO NOT CALL THIS MANUALLY, SERIALIZER ONLY
/// </summary>
    public Room_Instance()
    {

    }
    public Room_Instance(Floor_Base fb, Room_Base baseRoom):this()
    {
        if (fb == null || baseRoom == null)
        {
            baseRoom = new Room_Base();
            baseRoomID = "Debug";
            baseFloorID = "Debug";
            this.baseRoom = baseRoom;
        }
        else
        {
            baseRoomID = baseRoom.ID;
            baseFloorID = fb.ID;
            this.baseRoom = baseRoom;
        }
    }

    /// <summary> furniture tag marking its room as a jail room (furniture_marker_prison) </summary>
    public const string FurnitureTag_PrisonRoom = "room_prison";
    /// <summary> furniture tag of prison furniture (cages): a prison bed wherever it stands </summary>
    public const string FurnitureTag_Prison = "prison";
    public const string FurnitureID_PrisonMarker = "furniture_marker_prison";

    bool _isRoomPrison = false;
    bool _isRoomPrison_cached = false;
    /// <summary> jail room: holds a furniture tagged room_prison (the marker). Prison furniture alone does not make one
    /// (Docs/Prison/Plan_PrisonRework.md). </summary>
    [JsonIgnore] public bool isRoomPrison { get {
            if (!_isRoomPrison_cached)
            {
                _isRoomPrison_cached = true;
                _isRoomPrison = false;
                for (int i = 0; i < FurnitureCount; i++)
                    if (GetFurniture(i)?.FurnitureBase?.Tags?.Contains(FurnitureTag_PrisonRoom) == true) { _isRoomPrison = true; break; }
            }
            return _isRoomPrison;
        }
    }

    /// <summary> holds prison furniture (tag prison) - old saves' jail rooms before the marker (migration) </summary>
    internal bool HasPrisonFurniture()
    {
        for (int i = 0; i < FurnitureCount; i++)
            if (GetFurniture(i)?.FurnitureBase?.Tags?.Contains(FurnitureTag_Prison) == true) return true;
        return false;
    }



    /// <summary>
    /// Public-access rooms bypass membership and residence locks. Otherwise, home-only rooms require actual residence before generic membership/visit checks. Other locked rooms use Room_Base.requireFactionMembership,
    /// Room_Base.residentsOnly, or any room of a generated home (ResidenceUtility.IsGeneratedHome). Access = membership
    /// (home, temporary home, work or recreation) or the residence rules of ResidenceUtility.HasRoomAccess (residents-only
    /// rooms, visit passes, bookings there, the player's followers). Unowned rooms and unlocked rooms are open to everyone.
    /// </summary>
    public bool CanBeAccessedBy(Character_Trainable c)
    {
        if (c == null || Base == null) return true;
        if (Base.allowPublicAccess) return true;
        var owner = FactionOwner?.Faction;
        if (c == scr_System_CampaignManager.current.Player && scr_System_CampaignManager.current.DebugMode) return true;
        if (Base.requireHomeMembership)
            return owner != null && c.FactionManager != null && c.FactionManager.HomeFactions.Contains(owner);
        if (!Base.requireFactionMembership && !Base.residentsOnly && !ResidenceUtility.IsGeneratedHome(owner)) return true;
        if (owner == null) return true;
        return ResidenceUtility.HasRoomAccess(this, owner, c);
    }

    bool _isRoomPrivate = false;
    bool _isRoomPrivate_cached = false;
    [JsonIgnore] public bool isRoomPrivate{ get {
            if (isRoomPrison) return false;
            if (!_isRoomPrivate_cached)
            {
                _isRoomPrivate_cached = true;
                _isRoomPrivate = false;
                for (int i = 0; i < FurnitureCount; i++)
                    if (GetFurniture(i)?.FurnitureBase?.BedTypeID == BedPreferenceUtility.HumanType) { _isRoomPrivate = true; break; }
            }
            return _isRoomPrivate; } }

    /// <summary> image prompt tags of the room (ActionScenePrompt room section): Room_Base.promptTags + prison / bedroom when the room is one </summary>
    [JsonIgnore] public List<string> PromptTags { get {
            var list = new List<string>();
            if (Base?.promptTags != null) list.AddRange(Base.promptTags);
            if (isRoomPrison) list.Add("prison");
            else if (isRoomPrivate) list.Add("bedroom");
            return list;
        } }

    public const string FurnitureTag_GenderMale = "room_gender_male";
    public const string FurnitureTag_GenderFemale = "room_gender_female";

    RoomGenderPreference _genderPreference = RoomGenderPreference.DontCare;
    bool _genderPreference_cached = false;
    /// <summary>
    /// Social gender preference of the room, from furniture tagged room_gender_male / room_gender_female
    /// (e.g. furniture_marker_gender_male). Both or neither present -> DontCare.
    /// </summary>
    [JsonIgnore] public RoomGenderPreference GenderPreference { get {
            if (!_genderPreference_cached)
            {
                _genderPreference_cached = true;
                bool male = Furnitures.Find(x => x.FurnitureBase.Tags.Contains(FurnitureTag_GenderMale)) != null;
                bool female = Furnitures.Find(x => x.FurnitureBase.Tags.Contains(FurnitureTag_GenderFemale)) != null;
                _genderPreference = male == female ? RoomGenderPreference.DontCare : (male ? RoomGenderPreference.Male : RoomGenderPreference.Female);
            }
            return _genderPreference; } }

    /// <summary>
    /// True only if c is strictly the opposite sex of this room's GenderPreference.
    /// Characters that are both or neither (ambiguous gender) are never opposite sex.
    /// </summary>
    public bool IsOppositeSex(Character_Trainable c)
    {
        if (c == null) return false;
        switch (GenderPreference)
        {
            case RoomGenderPreference.Male: return c.isFemale && !c.isMale;
            case RoomGenderPreference.Female: return c.isMale && !c.isFemale;
            default: return false;
        }
    }

    /// <summary>
    /// A hospital patient room (admission claims one - JoinHandler_HospitalPatient). For now: Base ID starts with
    /// "hospital_patient_room_"; may be widened later.
    /// </summary>
    [JsonIgnore] public bool isRoomHospital { get { return Base != null && Base.ID.StartsWith("hospital_patient_room_"); } }

    /// <summary>
    /// isRoomPrison/isRoomPrivate are cached off the furniture list - must be invalidated whenever
    /// that list changes or they'll keep returning a stale verdict for the rest of the room's life.
    /// DisplayName/DisplayNameShort branch on those same flags (prison/private/plain), so a furniture
    /// change can flip which branch applies and must refresh the name caches too, or the room keeps
    /// showing its pre-change name until something unrelated (an ownership change) happens to clear it.
    /// </summary>
    public void InvalidateFurnitureDependentCache()
    {
        _isRoomPrison_cached = false;
        _isRoomPrivate_cached = false;
        _bedOwnershipEligibilityCached = false;
        _genderPreference_cached = false;
        _displayNameCache = "";
        _displayNameShortCache = "";
    }

    [JsonProperty] private RoomActivityState? activityStateOverride = null;

    [JsonIgnore] public RoomActivityState ActivityState
    {
        get {
            if (this.FactionOwner != null && this.FactionOwner is Manageable)
            {
                if (activityStateOverride != null) return activityStateOverride.Value;
                else if (Base != null) return Base.activityState;
            }
            return RoomActivityState.AlwaysActive;

        }
    }

    [JsonIgnore]
    public string ActivityStateString
    {
        get {

            var target = ActivityState;
            if (target == RoomActivityState.AlwaysActive) return "";
            else
            {
                var targetS = LocalizeDictionary.QueryThenParse($"ui_room_roomActivityState_{target}");
                var fff = this.FactionOwner as Manageable;
                if (fff == null)
                {
                    // error
                }else if (target == RoomActivityState.DayOnly)
                {
                    targetS = targetS.Replace("$start$", $"{fff.DayStartHour % 12}{(fff.DayStartHour < 12 ? "AM" : "PM")}")
                                        .Replace("$end$", $"{fff.DayEndHour % 12}{(fff.DayEndHour < 12 ? "AM" : "PM")}");
                }
                else if (target == RoomActivityState.NightOnly)
                {
                    targetS = targetS.Replace("$start$", $"{fff.NightStartHour % 12}{(fff.NightStartHour < 12 ? "AM" : "PM")}")
                                        .Replace("$end$", $"{fff.NightEndHour % 12}{(fff.NightEndHour < 12 ? "AM" : "PM")}");
                }
                else
                {
                    // unknown error
                }
                return targetS;
            }
        }

    }

    public void SetActivityStateOverride(RoomActivityState? state)
    {
        activityStateOverride = state;
    }

    public bool IsCurrentlyActive()
    {
        var currentHour = scr_System_Time.current.getCurrentTime().Hour;
        var state = ActivityState;
        if (state == RoomActivityState.AlwaysActive) return true;

        var manageable = FactionOwner as Manageable;
        if (manageable == null || manageable.IsAlwaysActive) return true;

        switch (state)
        {
            case RoomActivityState.DayOnly: return manageable.IsActiveHour(currentHour);
            case RoomActivityState.NightOnly: return !manageable.IsActiveHour(currentHour);
            default: return true;
        }
    }

    public bool IsCurrentlyActive(int currentHour)
    {
        var state = ActivityState;
        if (state == RoomActivityState.AlwaysActive) return true;

        var manageable = FactionOwner as Manageable;
        if (manageable == null || manageable.IsAlwaysActive) return true;

        switch (state)
        {
            case RoomActivityState.DayOnly:   return manageable.IsActiveHour(currentHour);
            case RoomActivityState.NightOnly: return !manageable.IsActiveHour(currentHour);
            default: return true;
        }
    }

    [JsonIgnore] public Room_Instance.CleaningStatus isRoomClean
    {
        get
        {
            return Room_Instance.CleaningStatus.Clean;
        }
    }

    public bool HasItem_Tag(string tag)
    {
        return Inventory.GetItemCountByTag(tag) > 0;
    }
    public int HasItem_Tag_Count(string tag)
    {
        return Inventory.GetItemCountByTag(tag);
    }
    public bool HasItem_BaseID(string baseID)
    {
        return Inventory.GetItemCount(baseID) > 0;
    }
    public int HasItem_BaseID_Count(string baseID)
    {
        return Inventory.GetItemCount(baseID);
    }

    bool _cachedCleanliness = false;

    /// <summary>
    /// Occupants need RefreshMoodlets (someone entered / left, an action started / ended, a divider or the cleanliness
    /// changed); consumed by Map_Instance.UpdateAllRoom. A plain flag, so Job.PostUpdateTime may set it from
    /// Parallel.ForEach worker threads. Orphan rooms are never consumed (frozen on purpose).
    /// </summary>
    [JsonIgnore] public bool MoodletsDirty = false;

    string cleanlinessStringRef = string.Empty;

    Dictionary<CleaningStatus, Stat_Modifier> cleanlinessMod_cache = new Dictionary<CleaningStatus, Stat_Modifier>();

    public Stat_Modifier GetCleanlinessMod(Character_Trainable c)
    {
        if (Base == null || Base.noCleaning) return null;
        var cl = RoomCleanliness(c);
        if (cl == CleaningStatus.None) return null;

        // cl is one of a handful of enum values; the resulting DisplayName/value pair depends only on
        // cl itself, so build each variant once and reuse it instead of re-localizing/re-allocating every call.
        if (cleanlinessMod_cache.TryGetValue(cl, out var cleanlinessMod)) return cleanlinessMod;

        if (cleanlinessStringRef == string.Empty)
        {
            cleanlinessStringRef = LocalizeDictionary.QueryThenParse("room_CleaningStatus");
        }

        cleanlinessMod = new Stat_Modifier()
        {
            ModString = "room_CleaningStatus",
            type = Stat_Modifier.StatMod_Type.addBase,
            statID = "chara_status_mood"
        };
        cleanlinessMod.DisplayName = cleanlinessStringRef.Replace("$status$", LocalizeDictionary.QueryThenParse($"room_CleaningStatus_{cl}") );

        switch (cl)
        {
            case CleaningStatus.Clean:
                cleanlinessMod.SetNumber(1);
                break;
            case CleaningStatus.Dirty:
                cleanlinessMod.SetNumber(-1);
                break;
            case CleaningStatus.Very_Dirty:
                cleanlinessMod.SetNumber(-2);
                break;
            default:
                cleanlinessMod.SetNumber(0);
                break;
        }
        cleanlinessMod_cache[cl] = cleanlinessMod;
        return cleanlinessMod;
    }

    /// <summary>
    /// When inventory change
    /// </summary>
    protected void RoomRefresh()
    {
        _cachedCleanliness = false;

        // the cleanliness moodlet: refreshed with the room's next update
        MoodletsDirty = true;
    }

    public CleaningStatus RoomCleanliness(Character_Trainable c) 
    {
        if (c == null) return RoomCleanliness();
        var cleanmod = c.Stats.GetStatValue("stats_derived_cleanlinessSensitivity");
        return RoomCleanliness(cleanmod);
    }

    int cachedCleanliness = 0;

    /// <summary>
    /// NPC factions can't schedule cleaning hours (their schedules are auto-driven and can be
    /// overwritten by a lot of things), so rooms outside a player-managed faction never accumulate
    /// dust (see Tick) and are never flagged as needing cleaning.
    /// </summary>
    [JsonIgnore]
    public bool requireCleaning
    {
        get
        {
            if (Base == null || Base.noCleaning) return false;
            if (FactionOwner == null || !FactionOwner.isPlayerFaction) return false;
            return true;
        }
    }

    public CleaningStatus RoomCleanliness(float extraMod = 1f)
    {
        {
            if (!requireCleaning) return CleaningStatus.None;

            if (_cachedCleanliness == false)
            {
                _cachedCleanliness = true;

                cachedCleanliness = 0;
                foreach (var item in Inventory.Contents)
                {
                    cachedCleanliness -= item.Cleanliness * item.Count;
                }
            }

            var i = (int)(cachedCleanliness * extraMod);
            if (i <= 0) return CleaningStatus.Clean;
            else if (i <= 3) return CleaningStatus.Normal;
            else if (i <= 6) return CleaningStatus.Dirty;
            else return CleaningStatus.Very_Dirty;
        }
    }



    public bool AddItem(Item_Instance itemInstance)
    {
        var returnval = Inventory.AddItem(itemInstance);
        RoomRefresh();
        return returnval;
    }

    public List<Item_Instance> RemoveItemByTag(string tag, int maxcount)
    {
        var removed = new List<Item_Instance>();
        var messages = new List<string>();
        Inventory.RemoveItemByTag(tag, maxcount, ref removed, ref messages);
        RoomRefresh();
        return removed;
        /*
        Item_Instance returnValue = roomItems.Find(x => x.Tags.Contains(tag));
        if (returnValue != null) roomItems.Remove(returnValue);
        return returnValue;*/
    }

    public void Dispose()
    {
        ResetActorTagContext();
        Debug.Log("Room " + refID + " disposed");
    }

    public void DisposeInternal()
    {
        ResetActorTagContext();
        baseRoom = null;
        roomJobs.Clear();
        factionOwner = null;
        displayableFurnitures.Clear();
    }


    public void SerializationRebuilt()
    {
        ResetActorTagContext();
        _furnitureOwnershipChecked = false;
        _furnitureOwnershipPending = false;
        //Debug.LogError("Room SerializationRebuilt");
        for (int n = furnitures.Count - 1; n >= 0; n--)
        {
            var i = furnitures[n];
            // furniture removed from the data since this save was made
            if (i == null || i.FurnitureBase == null)
            {
                Debug.LogWarning($"Room [{RefID}] dropped furniture [{i?.FurnitureBaseID}] on load: furniture base no longer exists");
                furnitures.RemoveAt(n);
                continue;
            }
            i.ReEstablishParent(RefID, -1);
        }
    }

    public enum CleaningStatus
    {
        None,
        Clean,
        Normal, 
        Dirty,
        Very_Dirty
    }
}
