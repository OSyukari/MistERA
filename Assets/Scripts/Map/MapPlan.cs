using Newtonsoft.Json;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;


[System.Serializable]
public class Index_MapPlan : I_IndexHasID, I_IndexMergeable, I_SerializationCallbackReceiver
{
    public List<MapPlan> factionInit = new List<MapPlan>();
    public List<Floor_Base> floorPlans = new List<Floor_Base>();
    public List<WorldPlan> worldInit = new List<WorldPlan>();
    public List<WorldPlan> worldInitAddons = new List<WorldPlan>();
    public List<MemberType> memberTypes = new List<MemberType>();
    public List<SalesClienteleDef> clienteleDefs = new List<SalesClienteleDef>();
    public List<DebtClassDef> debtClasses = new List<DebtClassDef>();
    /// <summary>
    /// Recreation offers authored in the venue's own data file (under "MapPlans", next to its memberTypes). Template data,
    /// never saved: each world collects the ones whose factionID it initializes (WorldPlan.AllRecreationOffers).
    /// </summary>
    public List<RecreationOfferDef> recreationOffers = new List<RecreationOfferDef>();

    /// <summary>
    /// House activities every home faction offers its own home members (Manageable.HouseActivities - not a subfaction or
    /// worker pool), on top of its own MapPlan.houseActivities (same ID: the faction's own wins). Bound to furniture by
    /// their facility, so a home only offers the ones its furniture allows (FacilityAvailable). Template data, never saved.
    /// Data/Recreation/HouseActivities.json.
    /// </summary>
    public List<RecreationActivity> sharedHouseActivities = new List<RecreationActivity>();

    /// <summary>
    /// MemberType IDs every faction offers in the management job-post tab (Manageable.AssignableMemberTypes - not a
    /// subfaction or worker pool), after its own MapPlan.assignableMemberTypes - e.g. the family doctor.
    /// </summary>
    public List<string> sharedAssignableMemberTypes = new List<string>();

    // MemberType.GetRelationshipWithType will consult this list and lazily build its cache
    // though, we do need to make sure the game does not store membertype inside save file, and always have the game use pointer to this object's stored membertypes
    // also, if there is no memberrelationship applicable, then we store null value so that we dont do the same query next time
    public List<MemberRelations> memberRelations = new List<MemberRelations>();
    public List<FactionGenerator> factionGenerator = new List<FactionGenerator>();
    /// <summary>Reusable spare-room furniture presets referenced by MapPlan.houseAdaptation.spareRoomPresets.</summary>
    public List<HouseRoomPreset> houseRoomPresets = new List<HouseRoomPreset>();

    public void RegisterAllID(List<string> message)
    {
        message.Add("Index_MapPlan : registering ID with list length [" + factionInit.Count + "]");

        foreach (MapPlan o in this.factionInit)
        {
            if (string.IsNullOrEmpty(o.ID)) continue;
            if (!ID_Dictionary_Map.TryAdd(o.ID, o)) Debug.Log($"failed to add Index_MapPlan id [{o.ID}] due to duplicate");
        }

        message.Add("Index_Floor_Base : registering ID with list length [" + floorPlans.Count + "]");

        foreach (Floor_Base o in this.floorPlans)
        {
            if (!o.isValid || string.IsNullOrEmpty(o.ID)) continue;
            if (!ID_Dictionary_Floor.TryAdd(o.ID, o)) Debug.Log($"failed to add Index_Floor_Base id [{o.ID}] due to duplicate");
        }

        message.Add("Index_WorldPlan : registering ID with list length [" + worldInit.Count + "]");

        // merge world addons
        foreach(var i in this.worldInitAddons)
        {
            foreach (var j in this.worldInit)
            {
                if (j.worldID == i.worldID)
                {
                    j.MergeWith(i);
                    break;
                }
            }
        }

        foreach (WorldPlan o in this.worldInit)
        {
            if (string.IsNullOrEmpty(o.worldID)) continue;
            if (!ID_Dictionary_World.TryAdd(o.worldID, o)) Debug.Log($"failed to add Index_WorldPlan id [{o.worldID}] due to duplicate");
        }

        // child MemberTypes defined inline under a parent (MemberType.childMemberTypes) join the flat list, so they are
        // registered and looked up like any other type
        foreach (MemberType o in new List<MemberType>(this.memberTypes)) o?.RegisterChildren(memberTypes.Add);

        message.Add("Index_MemberType : registering ID with list length [" + memberTypes.Count + "]");

        foreach (MemberType o in this.memberTypes)
        {
            if (string.IsNullOrEmpty(o.ID)) continue;
            if (!ID_Dictionary_MemberType.TryAdd(o.ID, o)) Debug.Log($"failed to add Index_MemberType id [{o.ID}] due to duplicate");
        }
        // save-migration aliases (MemberType.legacyIDs) - after every live ID, so an alias shadowing one is caught
        foreach (MemberType o in this.memberTypes)
        {
            if (string.IsNullOrEmpty(o.ID) || o.legacyIDs == null) continue;
            foreach (var legacyID in o.legacyIDs)
            {
                if (string.IsNullOrEmpty(legacyID)) continue;
                if (ID_Dictionary_MemberType.ContainsKey(legacyID)) Debug.LogError($"MemberType [{o.ID}]: legacyID [{legacyID}] is still a live MemberType ID, alias ignored");
                else if (!ID_Dictionary_MemberTypeLegacy.TryAdd(legacyID, o) && ID_Dictionary_MemberTypeLegacy[legacyID] != o) Debug.LogError($"MemberType [{o.ID}]: legacyID [{legacyID}] already aliased to [{ID_Dictionary_MemberTypeLegacy[legacyID].ID}], ignored");
            }
        }
        // field inheritance and remaining defaults - nothing may read MemberType fields before this
        MemberType.ApplyHierarchy(memberTypes);

        message.Add("Index_SalesClienteleDef : registering ID with list length [" + clienteleDefs.Count + "]");

        foreach (SalesClienteleDef o in this.clienteleDefs)
        {
            if (string.IsNullOrEmpty(o.ID)) continue;
            if (!ID_Dictionary_Clientele.TryAdd(o.ID, o)) Debug.Log($"failed to add Index_SalesClienteleDef id [{o.ID}] due to duplicate");
        }

        message.Add("Index_DebtClassDef : registering ID with list length [" + debtClasses.Count + "]");

        foreach (DebtClassDef o in this.debtClasses)
        {
            if (string.IsNullOrEmpty(o.ID)) continue;
            if (!ID_Dictionary_DebtClass.TryAdd(o.ID, o)) Debug.Log($"failed to add Index_DebtClassDef id [{o.ID}] due to duplicate");
        }

        message.Add("Index_RecreationOfferDef : registering ID with list length [" + recreationOffers.Count + "]");

        foreach (RecreationOfferDef o in this.recreationOffers)
        {
            if (o == null || string.IsNullOrEmpty(o.ID)) continue;
            if (!ID_Dictionary_RecreationOffer.TryAdd(o.ID, o)) { Debug.Log($"failed to add Index_RecreationOfferDef id [{o.ID}] due to duplicate"); continue; }
            if (!RecreationOffersByFaction.TryGetValue(o.factionID ?? "", out var atFaction))
                RecreationOffersByFaction[o.factionID ?? ""] = atFaction = new List<RecreationOfferDef>();
            atFaction.Add(o);
        }

        message.Add("Index_MemberRelations : registering ID with list length [" + memberRelations.Count + "]");

        foreach (MemberRelations o in this.memberRelations)
        {
            if (string.IsNullOrEmpty(o.memberTypeA) || string.IsNullOrEmpty(o.memberTypeB)) continue;
            string key = $"{o.memberTypeA}||{o.memberTypeB}";
            if (!ID_Dictionary_MemberRelations.TryAdd(key, o)) Debug.Log($"failed to add Index_MemberRelations pair [{key}] due to duplicate");

            // register the reverse pairing too (unless it's a self-relation) so lookups from either
            // side are a single dictionary hit - see MemberType.GetRelationshipWithType
            if (o.memberTypeB != o.memberTypeA)
            {
                string reverseKey = $"{o.memberTypeB}||{o.memberTypeA}";
                if (!ID_Dictionary_MemberRelations.TryAdd(reverseKey, o)) Debug.Log($"failed to add Index_MemberRelations pair [{reverseKey}] due to duplicate");
            }
        }

        message.Add("Index_FactionGenerator : registering ID with list length [" + factionGenerator.Count + "]");
        foreach (FactionGenerator o in this.factionGenerator)
        {
            if (o == null || string.IsNullOrEmpty(o.ID)) continue;
            if (!ID_Dictionary_FactionGenerator.TryAdd(o.ID, o)) Debug.Log($"failed to add Index_FactionGenerator id [{o.ID}] due to duplicate");
        }

        message.Add("Index_HouseRoomPreset : registering ID with list length [" + houseRoomPresets.Count + "]");
        foreach (HouseRoomPreset o in this.houseRoomPresets)
        {
            if (o == null || string.IsNullOrEmpty(o.ID)) continue;
            if (!ID_Dictionary_HouseRoomPreset.TryAdd(o.ID, o)) Debug.Log($"failed to add Index_HouseRoomPreset id [{o.ID}] due to duplicate");
        }
    }
    Dictionary<string, MapPlan> ID_Dictionary_Map = new Dictionary<string, MapPlan>();
    /// <summary>
    /// FactionInit
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    public MapPlan GetByID_MapPlan(string id) { return ID_Dictionary_Map.ContainsKey(id) ? ID_Dictionary_Map[id] : null; }

    Dictionary<string, Floor_Base> ID_Dictionary_Floor = new Dictionary<string, Floor_Base>();
    public Floor_Base GetByID_FloorBase(string id) { return ID_Dictionary_Floor.ContainsKey(id) ? ID_Dictionary_Floor[id] : null; }

    Dictionary<string, WorldPlan> ID_Dictionary_World = new Dictionary<string, WorldPlan>();
    Dictionary<string, WorldPlan> ResolvedWorldCache = new Dictionary<string, WorldPlan>();

    /// <summary>
    /// Looks up a WorldPlan by ID, resolving its parentWorldID chain (if any) into a merged copy on first
    /// request and caching the result - see ResolveWorldPlanInheritance for the merge rules. Callers (
    /// Map.AddWorldTemplate, scr_System_CampaignManager.GetLoadedWorldPlans, etc.) always get back a single,
    /// fully-merged WorldPlan, so a child world and its parent behave as one world/travel graph rather than
    /// two separately-instantiated ones.
    /// </summary>
    public WorldPlan GetByID_WorldPlan(string id)
    {
        if (!ID_Dictionary_World.ContainsKey(id)) return null;
        if (ResolvedWorldCache.TryGetValue(id, out var resolved)) return resolved;
        resolved = ResolveWorldPlanInheritance(id, new HashSet<string>());
        ResolvedWorldCache[id] = resolved;
        return resolved;
    }

    WorldPlan ResolveWorldPlanInheritance(string id, HashSet<string> visited)
    {
        var self = ID_Dictionary_World[id];
        if (string.IsNullOrEmpty(self.parentWorldID) || !visited.Add(id)) return self;
        if (!ID_Dictionary_World.ContainsKey(self.parentWorldID))
        {
            Debug.LogError($"WorldPlan [{id}]: parentWorldID [{self.parentWorldID}] not found");
            return self;
        }
        var parent = ResolveWorldPlanInheritance(self.parentWorldID, visited);

        var merged = new WorldPlan
        {
            worldID = self.worldID,
            parentWorldID = self.parentWorldID,
            mapImagePath = string.IsNullOrEmpty(self.mapImagePath) ? parent.mapImagePath : self.mapImagePath,
            AnchorType = self.AnchorType != default ? self.AnchorType : parent.AnchorType,
            worldWidth = self.worldWidth > 0f ? self.worldWidth : parent.worldWidth,
            worldHeight = self.worldHeight > 0f ? self.worldHeight : parent.worldHeight,
            worldSizeMult = self.worldSizeMult > 0f ? self.worldSizeMult : parent.worldSizeMult,
            travelDistancePerMinute = self.travelDistancePerMinute > 0f ? self.travelDistancePerMinute : parent.travelDistancePerMinute,
            playerInitLocationFaction = string.IsNullOrEmpty(self.playerInitLocationFaction) ? parent.playerInitLocationFaction : self.playerInitLocationFaction,
            playerInit = self.playerInit ?? parent.playerInit,
            clienteleInfo = self.clienteleInfo.population > 0 ? self.clienteleInfo : parent.clienteleInfo,
            initializeFactions = new Dictionary<string, string>(parent.initializeFactions),
            initializeResidences = new List<ResidenceInit>(parent.initializeResidences),
            doors = new List<WorldPlan.DoorConnection>(parent.doors),
            npcInit = new List<NPCInit>(parent.npcInit),
            recreationOffers = new List<RecreationOfferDef>(parent.recreationOffers),
            holidayDefs = new List<HolidayDef>(parent.holidayDefs),
            seasonDefs = new List<SeasonDef>(parent.seasonDefs),
        };
        foreach (var kvp in self.initializeFactions) merged.initializeFactions[kvp.Key] = kvp.Value;
        foreach (var residence in self.initializeResidences)
        {
            if (residence == null) continue;
            merged.initializeResidences.RemoveAll(x => x != null && x.factionID == residence.factionID);
            merged.initializeResidences.Add(residence);
        }
        merged.doors.AddRange(self.doors);
        merged.npcInit.AddRange(self.npcInit);
        merged.recreationOffers.AddRange(self.recreationOffers);   // a child's entry with a parent's ID wins (RecreationBoard.FindDef takes the last)
        merged.holidayDefs.AddRange(self.holidayDefs);             // same-day overlap across parent/child: the first entry in the merged list wins (HolidaySystem.BuildYearCalendar)
        merged.seasonDefs.AddRange(self.seasonDefs);
        return merged;
    }

    Dictionary<string, SalesClienteleDef> ID_Dictionary_Clientele = new Dictionary<string, SalesClienteleDef>();
    public SalesClienteleDef GetByID_SalesClienteleDef(string id) { return ID_Dictionary_Clientele.ContainsKey(id) ? ID_Dictionary_Clientele[id] : null; }

    Dictionary<string, DebtClassDef> ID_Dictionary_DebtClass = new Dictionary<string, DebtClassDef>();
    public DebtClassDef GetByID_DebtClassDef(string id) { return ID_Dictionary_DebtClass.ContainsKey(id) ? ID_Dictionary_DebtClass[id] : null; }

    Dictionary<string, RecreationOfferDef> ID_Dictionary_RecreationOffer = new Dictionary<string, RecreationOfferDef>();
    Dictionary<string, List<RecreationOfferDef>> RecreationOffersByFaction = new Dictionary<string, List<RecreationOfferDef>>();
    static readonly List<RecreationOfferDef> NoRecreationOffers = new List<RecreationOfferDef>();
    /// <summary>The data-file recreation offers (recreationOffers) whose venue is factionID, in authored order - read-only.</summary>
    public IReadOnlyList<RecreationOfferDef> GetRecreationOffersAt(string factionID)
    {
        return factionID != null && RecreationOffersByFaction.TryGetValue(factionID, out var list) ? list : NoRecreationOffers;
    }

    Dictionary<string, MemberType> ID_Dictionary_MemberType = new Dictionary<string, MemberType>();
    public MemberType GetByID_MemberType(string id) { return ID_Dictionary_MemberType.ContainsKey(id) ? ID_Dictionary_MemberType[id] : null; }
    Dictionary<string, MemberType> ID_Dictionary_MemberTypeLegacy = new Dictionary<string, MemberType>();
    /// <summary>The MemberType listing id in its legacyIDs (a removed/renamed type's replacement), or null. Save migration only.</summary>
    public MemberType GetByLegacyID_MemberType(string id) { return id != null && ID_Dictionary_MemberTypeLegacy.TryGetValue(id, out var type) ? type : null; }

    Dictionary<string, MemberRelations> ID_Dictionary_MemberRelations = new Dictionary<string, MemberRelations>();
    /// <summary>
    /// Looks up an authored MemberRelations entry between typeA and typeB, in either direction
    /// (RegisterAllID registers both orderings) - or null if no relationship is defined for this pair.
    /// </summary>
    public MemberRelations GetMemberRelations(string typeA, string typeB)
    {
        return ID_Dictionary_MemberRelations.TryGetValue($"{typeA}||{typeB}", out var result) ? result : null;
    }

    Dictionary<string, FactionGenerator> ID_Dictionary_FactionGenerator = new Dictionary<string, FactionGenerator>();
    public FactionGenerator GetByID_FactionGenerator(string id) { return !string.IsNullOrEmpty(id) && ID_Dictionary_FactionGenerator.TryGetValue(id, out var result) ? result : null; }

    Dictionary<string, HouseRoomPreset> ID_Dictionary_HouseRoomPreset = new Dictionary<string, HouseRoomPreset>();
    public HouseRoomPreset GetByID_HouseRoomPreset(string id) { return !string.IsNullOrEmpty(id) && ID_Dictionary_HouseRoomPreset.TryGetValue(id, out var result) ? result : null; }

    public void MergeWith(I_IndexMergeable list)
    {
        var l = list as Index_MapPlan;
        if (l == null) return;
        if (l.factionInit != null) this.factionInit.AddRange(l.factionInit);
        if (l.floorPlans != null) this.floorPlans.AddRange(l.floorPlans);
        if (l.worldInit != null) this.worldInit.AddRange(l.worldInit);
        if (l.worldInitAddons != null) this.worldInitAddons.AddRange(l.worldInitAddons);
        if (l.memberTypes != null) this.memberTypes.AddRange(l.memberTypes);
        if (l.clienteleDefs != null) this.clienteleDefs.AddRange(l.clienteleDefs);
        if (l.debtClasses != null) this.debtClasses.AddRange(l.debtClasses);
        if (l.recreationOffers != null) this.recreationOffers.AddRange(l.recreationOffers);
        if (l.sharedHouseActivities != null) this.sharedHouseActivities.AddRange(l.sharedHouseActivities);
        if (l.sharedAssignableMemberTypes != null) this.sharedAssignableMemberTypes.AddRange(l.sharedAssignableMemberTypes);
        if (l.memberRelations != null) this.memberRelations.AddRange(l.memberRelations);
        if (l.factionGenerator != null) this.factionGenerator.AddRange(l.factionGenerator);
        if (l.houseRoomPresets != null) this.houseRoomPresets.AddRange(l.houseRoomPresets);
        houseActivityCache.Clear();
    }

    /// <summary>
    /// The house activities a faction built from plan offers (Manageable.HouseActivities): sharedHouseActivities, a
    /// same-ID entry of plan.houseActivities replacing the shared one, then plan's own others. plan null = the shared
    /// ones only. Built once per plan and cached (template data); null when there are none.
    /// </summary>
    public RecreationSpec GetHouseActivities(MapPlan plan)
    {
        string key = plan?.ID ?? "";
        if (houseActivityCache.TryGetValue(key, out var cached)) return cached;
        RecreationSpec spec = null;
        var own = plan?.houseActivities?.activities;
        foreach (var a in sharedHouseActivities)
        {
            if (a == null || string.IsNullOrEmpty(a.ID)) continue;
            if (spec == null) spec = new RecreationSpec();
            if (spec.GetActivity(a.ID) != null) { Debug.LogError($"Shared house activity ID [{a.ID}] is used twice - IDs must be unique"); continue; }
            spec.activities.Add(plan?.houseActivities?.GetActivity(a.ID) ?? a);
        }
        if (own != null)
            foreach (var a in own)
            {
                if (a == null || string.IsNullOrEmpty(a.ID)) continue;
                if (spec == null) spec = new RecreationSpec();
                if (spec.GetActivity(a.ID) == null) spec.activities.Add(a);
            }
        houseActivityCache[key] = spec;
        return spec;
    }
    [JsonIgnore] readonly Dictionary<string, RecreationSpec> houseActivityCache = new Dictionary<string, RecreationSpec>();
    public void OnAfterDeserialize()
    {
        foreach (var i in floorPlans) i.OnAfterDeserialize();
    }

}


public class Map_MainExit
{
    public string roomID = "";
    public int exitCost = 1;
}


public class CampaignSettings_Initializer
{
    public string initClass = "";
    public List<string> initArguments = new List<string>();
}

/// <summary>
/// MapPlan.gainContact entry: members in groupA and members in groupB get each other's remote contact. The same group on
/// both sides = its members get each other's.
/// </summary>
public class FactionContactRule
{
    public FactionContactGroup groupA = null;
    public FactionContactGroup groupB = null;

    public bool Pairs(MemberType x, MemberType y)
    {
        if (groupA == null || groupB == null) return false;
        return (groupA.Matches(x) && groupB.Matches(y)) || (groupA.Matches(y) && groupB.Matches(x));
    }
}

/// <summary>
/// One side of a FactionContactRule: every manager MemberType (isManager) and/or the listed MemberType IDs (a parent ID
/// stands for every type under it, e.g. all shifts of one post).
/// </summary>
public class FactionContactGroup
{
    public bool isManager = false;
    public List<string> memberTypes = null;

    public bool Matches(MemberType type)
    {
        if (type == null) return false;
        if (isManager && type.isManager) return true;
        if (memberTypes == null || memberTypes.Count == 0) return false;
        for (var t = type; t != null; t = t.Parent)
            if (memberTypes.Contains(t.ID)) return true;
        return false;
    }
}

/// <summary>
/// Assets\Data\Defs\MapDefs\MapDefs.json
/// </summary>

public class MapPlan
{
    public string ID = "";
    public float z_rotation = 0f;
    /// <summary>Logical faction with no authored premises or travel destination; world membership and management remain available.</summary>
    public bool isLocationless = false;
    public List<MapPlan_Floor> floors = new List<MapPlan_Floor>();
    /// <summary>Standalone rooms instantiated from floorPlans definitions without creating those floors.</summary>
    public List<MapPlan_Room> rooms = new List<MapPlan_Room>();
    public Map_MainExit mainExit = null;

    /// <summary>
    /// Cross-faction door connections declared by this factionInit, exit to exit (exits may be hidden, see
    /// Floor_Base.FloorPlan_Exit.hideOnMap). Resolved into Map_Instance.factionFloorDoorConnections at instantiation
    /// time (WorldManager.Instantiate) - see Door.cs. A blank faction (or this MapPlan's own ID) means the instantiated faction.
    /// </summary>
    public List<FloorDoor> floorDoors = new List<FloorDoor>();

    /// <summary>Hidden room attachments, registered at instantiation/setup/load and resolved during path building. Targets must be standalone rooms.</summary>
    public List<RoomConnection> roomConnections = new List<RoomConnection>();

    public class RoomConnection
    {
        /// <summary>Blank or this MapPlan's ID means the instantiated faction, for either endpoint.</summary>
        public string sourceFaction = "";
        /// <summary>Source floor template ID and room base ID; target is matched by faction and room base ID.</summary>
        public string sourceFloor = "";
        public string sourceRoom = "";
        public string targetFaction = "";
        public string targetRoom = "";
        public float cost = 1f;
    }

    /// <summary>Floor-list UI grouping only; never determines ownership, connectivity, or world travel.</summary>
    public string floorListHostFactionID = "";

    /// <summary>
    /// Floor-list UI only, for a district hub (a background-image floor with exits, e.g. a street or a residential
    /// district): true = the venue floors its exits lead to also get their own button under this faction's block in
    /// the left floor list (e.g. 独栋住宅区 -> 公园); false (default) = they are only listed in the hub's right-panel
    /// exit list (e.g. 霓虹街 -> 卡拉OK). District homes are never listed on the left either way.
    /// </summary>
    public bool listConnectedFloors = false;

    /// <summary>Floor-panel buttons for this faction: null uses automatic visibility, true always keeps its own button (even behind a district hub, e.g. STARRY in 繁华街) but still not while hiddenOnWorldMap, false forces hide (including debug mode). Does not change access, grouping or world-map pins.</summary>
    public bool? overrideMapFloorDisplay = null;

    /// <summary>
    /// Residential district: the homes it may generate (ResidenceUtility.CreateResidence / AssignResidence result). Read
    /// from this template when needed, never saved. Null = not a district.
    /// </summary>
    public ResidentialSpec residential = null;

    /// <summary>
    /// Post-assignment house adaptation rules (pet beds, prisoner containment spots, bed upgrades, spare-room presets).
    /// Read from this home template when needed, never saved. Null = no automatic house adaptation.
    /// </summary>
    public HouseAdaptationSpec houseAdaptation = null;

    /// <summary>
    /// Hotel: the guest MemberTypes (JoinHandler_HotelGuest, one per room type) characters can be checked in as. Lets code
    /// find the world's hotels - e.g. rehousing residents of a faction dropped on load (FactionLoadCleanup). Empty = not a hotel.
    /// </summary>
    public List<string> hotelGuestMemberTypes = new List<string>();

    /// <summary>
    /// A private (isPublic false) faction whose floor buttons are still drawn - visible but locked, e.g. generated homes
    /// (their rooms stay closed without access, Room_Instance.CanBeAccessedBy). Read from the template by the floor list.
    /// </summary>
    public bool showLockedFloors = false;

    public bool setPrivateRoomOwner = false;

    /// <summary>
    /// Whether this faction is renting (not owning) the floor(s)/unit it occupies - defaults to true
    /// (renting); set false explicitly for a faction that owns its premises outright. Read once at
    /// instantiation time (see scr_System_CampaignManager.Instantiate's AddToFaction(Floor_Instance,...)
    /// call) into TradeManager.rentedFloors; gates whether Obligation_Rent's rentFee component applies on
    /// top of the always-charged maintenanceFee - see Floor_Base.wholeBuildingRent/.unitRent.
    /// </summary>
    public bool isRentingFloor = true;

    /// <summary>
    /// If isRentingFloor is true and this faction rents from a specific, real landlord faction (rather
    /// than an unspecified/abstracted one), that landlord's faction ID - e.g. erav_kiryu_filmstudio rents
    /// from erav_kiryu_office. Read once at instantiation time alongside isRentingFloor. Leave empty for
    /// "renting, but no specific landlord" (charged to the Recycler as a plain expenditure instead).
    /// </summary>
    public string landlordFactionID = "";

    /// <summary>
    /// Optional rent payment-outcome event override for THIS faction acting as a landlord (read off the
    /// landlord's own MapPlan template via Manageable.GetTemplateRentEventID) - only consulted for floors
    /// rented from a specific, concrete landlord (Obligation_Rent.TargetFaction resolves to someone), and
    /// takes precedence over the broader WorldPlan-level fallback (WorldPlan.onRentPaidEventID/
    /// onRentFailedEventID) when set. See Obligation_Rent.HandlePaymentEvent.
    /// </summary>
    public string onRentPaidEventID = "";
    public string onRentFailedEventID = "";

    /// <summary>
    /// open to public, everyone knows and have access to this location by default. Copied onto the
    /// instantiated faction's Manageable.hiddenOnWorldMap (inverted) - see WorldManager.Instantiate.
    /// </summary>
    public bool isPublic = true;

    public int activeHoursStart = 0;
    public int activeHoursEnd = 0;

    public List<string> managerBaseIDs = new List<string>();

    /// <summary>
    /// baseID -> MemberType ID. Like managerBaseIDs (promotes an already-managed character found by
    /// BaseID), but targets an arbitrary MemberType instead of the hardcoded built-in manager - see
    /// WorldManager.Instantiate, applied right after the managerBaseIDs loop.
    /// </summary>
    public Dictionary<string, string> memberTypeOverrideBaseIDs = new Dictionary<string, string>();

    /// <summary>
    /// baseID -> MemberType ID, like memberTypeOverrideBaseIDs but only applied to whichever listed
    /// baseID matches the currently active Player (if any) - lets a faction with multiple
    /// selectable-as-PC characters (e.g. either sibling can be played) promote specifically the one
    /// actually being played, on top of the uniform baseline memberTypeOverrideBaseIDs already set for
    /// all of them. Exists because NPCInit.FactionInit.guestStatus on WorldPlan.playerInit does NOT
    /// work for this case: WorldManager.InitializePlayer skips entirely once the player already has a
    /// home faction, which is already true here since the player's character is also pre-placed/swept
    /// into this same faction (e.g. via map_init_placeChara) before playerInit ever runs. Applied after
    /// memberTypeOverrideBaseIDs, so it overrides that baseline for whichever one is actually PC.
    /// </summary>
    public Dictionary<string, string> memberTypeOverrideBaseIDs_PlayerOnly = new Dictionary<string, string>();
    public List<WorkHoursInit> workHours = null;
    public List<WorkModuleInit> workModules = new List<WorkModuleInit>();

    /// <summary>
    /// IDs of MemberType entries (from Index_MapPlan.memberTypes) this faction offers as player-
    /// assignable statuses in the Management UI's job-post tab (a parent ID stands for all its child posts) - see
    /// Manageable.AssignableMemberTypes. Who may be moved to which: MemberType.SwapRefusal + assignRequirements.
    /// </summary>
    public List<string> assignableMemberTypes = new List<string>();

    /// <summary>
    /// IDs of MemberType entries (from Index_MapPlan.memberTypes) this faction can be joined as through the
    /// reachable-faction searches (FactionJoinUtility) - see Manageable.CanBeJoinedAs. Read from this template, never
    /// saved. The MemberType's joinHandler still decides who is admitted.
    /// </summary>
    public List<string> joinableMemberTypes = new List<string>();

    /// <summary>
    /// Activities this faction offers its own home members (permanent and temporary home) without any membership -
    /// e.g. training at the home's shooting range. Booked by the daily planner like a membership's activities
    /// (RecreationUtility.ActivitySources), acting under the member's normal MemberType; key = faction ID + ":" +
    /// activity ID. Who may take part is up to each activity's eligibility. Read from this template, never saved.
    /// Only this faction's own additions / overrides: every home faction also offers Index_MapPlan.sharedHouseActivities
    /// (an entry here with a shared ID replaces it) - Manageable.HouseActivities merges them.
    /// </summary>
    public RecreationSpec houseActivities = null;

    public ActivityOrganizationSpec activityOrganization = null;
    public List<VenueRentalOfferDef> venueRentalOffers = new List<VenueRentalOfferDef>();

    /// <summary>
    /// Which members of this faction get each other's personal remote contact (Character_Relationship.hasRemoteContact,
    /// RemoteCommunicationUtility.FactionGrantsContact): each entry pairs two member groups, and a member of one side
    /// gets the contact of every member of the other side. Null / empty = membership grants no contact. Keep it narrow
    /// (typically managers <-> workers): reaching members on the faction's behalf is a separate faction-held contact
    /// system, not this. Read from this template, never saved.
    /// </summary>
    public List<FactionContactRule> gainContact = null;

    /// <summary>
    /// Per-shift staffing targets for this (non-player) faction, one entry per shift MemberType. Each hour
    /// FallbackWorkerManager.UpdateStaffing counts the real members covering that shift and wakes up to
    /// maxFallback pooled fallback workers to fill the gap, generating new ones from templateID as needed.
    /// Event-requested roles are not listed here - the pool adds them on request (FallbackWorkerManager.RequestOnDemand).
    /// See Manageable_WorkerPool.
    /// </summary>
    public List<FallbackWorkerInit> fallbackWorkers = new List<FallbackWorkerInit>();

    public class FallbackWorkerInit
    {
        public string memberTypeID = "";
        /// <summary>Additional real-worker types (including descendants) covering this target. Null/empty = own type only.</summary>
        public List<string> coversMemberTypes = null;
        /// <summary>Total workers wanted on this shift, real NPCs and fallback workers combined.</summary>
        public int headcount = 1;
        /// <summary>Maximum fallback workers enabled for this target at once. Negative = headcount; temporary-home replacements can grow the parked pool.</summary>
        public int maxFallback = -1;
        /// <summary>CharaTemplateGenerator ID or base character ID fallback workers are generated from.</summary>
        public string templateID = "";

        [JsonIgnore] public int MaxFallback { get { return maxFallback < 0 ? headcount : maxFallback; } }
    }

    /// <summary>
    /// Events this faction starts every hour on its own members (Manageable.OnHourUpdate) - e.g. a hospital dispatching
    /// staff to its patients. These events should have no trigger of their own, so they never run anywhere else.
    /// </summary>
    public List<HourlyEventInit> hourlyEvents = new List<HourlyEventInit>();

    public class HourlyEventInit
    {
        public string eventID = "";
        /// <summary>Only members holding this MemberType here; "" = every member.</summary>
        public string memberTypeID = "";
    }

    public List<string> explorationKeywords = new List<string>();

    /// <summary>
    /// Faction-identity tags merged into a managed character's tag set (Utility.GetActorTag) via
    /// the instantiated faction's Manageable.factionTags - see WorldManager.Instantiate.
    /// </summary>
    public List<string> factionTags = new List<string>();

    /// <summary>
    /// Location/zone tags (e.g. "downtown", "docks") merged into a managed character's tag set via
    /// the instantiated faction's Manageable.localeTags - see WorldManager.Instantiate.
    /// </summary>
    public List<string> localeTags = new List<string>();
    public List<SalesInventoryInit> salesInventory = new List<SalesInventoryInit>();
    public string salesCurrency = "currency_JPY";

    /// <summary>
    /// Template-authored sales clientele this faction starts with (see SalesManager.clientele /
    /// Manageable.RefreshSalesInventory, which re-reads this into SalesManager on refresh - it is not
    /// saved directly, so template changes always take effect).
    /// </summary>
    public List<SalesManager.SalesClienteleInstance> salesClientele = new List<SalesManager.SalesClienteleInstance>();

    /// <summary>
    /// Rank track (Ranks index) of this faction as a seller - its current level's renownCap caps the
    /// faction's sales renown (see SalesManager.Renown). Empty = no studio rank, renown uncapped.
    /// </summary>
    public string renownRankTrackID = "";

    /// <summary>
    /// Clientele of other factions this faction starts with access to (one entry per clientele, each with its own
    /// commission) - see SalesManager.ClienteleAccess. Runtime grants (GrantClienteleAccess) add to / override these.
    /// </summary>
    public List<SalesManager.ClienteleAccess> salesClienteleAccess = new List<SalesManager.ClienteleAccess>();
    public List<int> mealHours = new List<int>();
    public List<CampaignSettings_Initializer> initializers = new List<CampaignSettings_Initializer>();
    /// <summary>Per-character inventory item distributions applied to this faction's managed characters (filtered by actor tags).</summary>
    public List<FactionGenItemDistribution> itemDistributions = new List<FactionGenItemDistribution>();
    public Dictionary<string, string> Lorebooks = new Dictionary<string, string>();
    public double priceMult = 1;
    public class SalesInventoryInit
    {
        public List<string> matchByTags = new List<string>();
        public List<string> exceptTags = new List<string>();
        public string matchByID = "";
        public string nameOverwrite = "";
        public int itemCount = 1;
        public bool countOverride = false;
    }

    public class WorkModuleInit
    {
        public string jobPostID = "";
        public List<int> peakHours = new List<int>();
        public List<string> workCommands = new List<string>();
        public List<int> activeHours = new List<int>();
        /// <summary>
        /// Per-day toggle, 1 = active that day, 0 = inactive. The list length picks the cycle:
        /// up to 7 entries = weekly, index 0 = Monday ... 6 = Sunday, e.g. [1,1,1,1,1,0,0] for a Monday-Friday
        /// student schedule; 8-14 entries = two-week cycle, 0-6 = week A Monday-Sunday, 7-13 = week B (week A
        /// is the week of the campaign start date - scr_System_Time.getCurrentDayInCycle). Missing entries are
        /// inactive. Leave empty to keep the module active every day (7/7). Check through IsDayActive.
        /// </summary>
        public List<int> activeDays = new List<int>();

        /// <summary>Cycle length picked by activeDays' length: 14 for more than 7 entries, else 7.</summary>
        public static int GetCycleLength(List<int> activeDays) { return activeDays != null && activeDays.Count > 7 ? 14 : 7; }

        /// <summary>Whether activeDays allows work daysLookahead days from now (0 = today). Empty = every day.</summary>
        public static bool IsDayActive(List<int> activeDays, int daysLookahead = 0)
        {
            if (activeDays == null || activeDays.Count == 0) return true;
            int day = scr_System_Time.current.getCurrentDayInCycle(GetCycleLength(activeDays), daysLookahead);
            return day < activeDays.Count && activeDays[day] != 0;
        }

        /// <summary>IsDayActive for this module's activeDays.</summary>
        public bool IsActiveOnDay(int daysLookahead = 0) { return IsDayActive(activeDays, daysLookahead); }

        /// <summary>
        /// On a day off (HolidaySystem.DayMatchesTags with holidayTags_any / holidayTags_all, in the calendar of the
        /// faction's world): 0 = the module is off that day (no shift, no fallback staffing; a recreation activity can't be
        /// booked); above 0 = it runs as usual and hourlyPayout is multiplied by this (1.35 = 35% holiday premium). Default
        /// 1 = days off change nothing. Household factions ignore days off (Manageable.HolidayCalendarFor).
        /// </summary>
        public float holidayPayoutMultiplier = 1f;
        /// <summary>Day-off tags, any of them (holiday or season tags of the day). Both lists empty = ["isHoliday"] (HolidaySystem.DayOffTag).</summary>
        public List<string> holidayTags_any = new List<string>();
        /// <summary>Day-off tags, all of them (holiday or season tags of the day).</summary>
        public List<string> holidayTags_all = new List<string>();

        /// <summary>Whether the day daysLookahead from today is a day off for this module in faction's world calendar (null faction = never).</summary>
        public bool IsDayOff(Manageable faction, int daysLookahead)
        {
            if (faction == null) return false;
            var worldID = Manageable.ResolveWorldID(faction);
            if (string.IsNullOrEmpty(worldID)) return false;
            var world = scr_System_Serializer.current?.GetByNameOrID_WorldPlan(worldID);
            if (world == null) return false;
            var date = scr_System_Time.current.getCurrentTime().Date.AddDays(daysLookahead);
            return HolidaySystem.DayMatchesTags(world, date, holidayTags_any, holidayTags_all);
        }

        /// <summary>Whether the module runs on the day daysLookahead from today: not a day off, or its holidayPayoutMultiplier keeps it running.</summary>
        public bool RunsOnDay(Manageable faction, int daysLookahead)
        {
            return holidayPayoutMultiplier > 0f || !IsDayOff(faction, daysLookahead);
        }

        /// <summary>Pay multiplier for the day daysLookahead from today: holidayPayoutMultiplier on a day off it runs on, else 1.</summary>
        public float PayoutMultiplierOnDay(Manageable faction, int daysLookahead)
        {
            if (holidayPayoutMultiplier <= 0f || holidayPayoutMultiplier == 1f) return 1f;
            return IsDayOff(faction, daysLookahead) ? holidayPayoutMultiplier : 1f;
        }

        /// <summary>Pay multiplier for hour, daysLookahead days from now - judged by the day its shift started (see IsActiveAt).</summary>
        public float PayoutMultiplierAt(int hour, int daysLookahead, Manageable faction)
        {
            return PayoutMultiplierOnDay(faction, ShiftDayOffset(hour, daysLookahead));
        }

        /// <summary>
        /// Whether this module works at hour, daysLookahead days from now: hour is in activeHours and the day its shift
        /// started is active. An hour belonging to a shift that began before midnight (e.g. 03:00 of a 19:00-07:00
        /// night shift - its run of consecutive activeHours wraps from 23 to 0) is checked against the previous day,
        /// so an overnight shift follows activeDays as one shift instead of being split by the calendar day.
        /// <br/>holidayFaction: the faction whose world's days off apply (RunsOnDay, same shift day) - null = ignore days off.
        /// </summary>
        public bool IsActiveAt(int hour, int daysLookahead = 0, Manageable holidayFaction = null)
        {
            if (!activeHours.Contains(hour)) return false;
            int shiftDay = ShiftDayOffset(hour, daysLookahead);
            return IsDayActive(activeDays, shiftDay) && RunsOnDay(holidayFaction, shiftDay);
        }

        /// <summary>daysLookahead of the day hour's shift started on (the previous day for the after-midnight part of an overnight shift).</summary>
        int ShiftDayOffset(int hour, int daysLookahead)
        {
            return daysLookahead + (StartedPreviousDay(hour) ? -1 : 0);
        }

        /// <summary>Walking back through consecutive activeHours from hour reaches 23 (the shift started the day before).</summary>
        bool StartedPreviousDay(int hour)
        {
            if (activeHours.Count >= 24) return false;
            for (int h = hour, steps = 0; steps < 24; steps++)
            {
                int prev = (h + 23) % 24;
                if (!activeHours.Contains(prev)) return false;
                if (h == 0) return true;
                h = prev;
            }
            return false;
        }
        public List<ItemEntry> hourlyPayout = new List<ItemEntry>();
        public List<ItemEntry> hourlyCost = new List<ItemEntry>();

        /// <summary>
        /// How often hourlyPayout accrued by this job post gets resolved into an actual payment - see
        /// TradeManager/Obligation_Salary. Defaults to Biweekly so job posts authored before this field
        /// existed (no "paymentCadence" key in their JSON) keep the same real-world-payday cadence as
        /// newly-authored ones, rather than silently falling back to Daily.
        /// </summary>
        public PaymentCadence paymentCadence = PaymentCadence.Biweekly;

        /// <summary>
        /// Payment-outcome events for this specific job post, sourced here (rather than a per-obligation
        /// field) since a single Obligation_Salary can aggregate hours from several characters sharing this
        /// same job post/MemberType - see Obligation_Salary.AccrueHour/HandlePaymentEvent. Copied across
        /// onto JobPostPreset by its WorkModuleInit constructor. Non-empty by default (same "always-on
        /// global default" treatment as WorldPlan.onRentPaidEventID/onRentFailedEventID and
        /// MembershipFeeInit.onPaidEventID/onFailedEventID) so every job post fires the generic default
        /// event for free.
        /// </summary>
        public string onPaidEventID = "OnSalaryPaid";
        public string onFailedEventID = "OnSalaryFailed";

        [JsonIgnore] Manageable.HourlySchedule _cachedSchedule = null;
        /// <summary>
        /// Lazily-built HourlySchedule for jobPostID/workCommands, shared by every character holding
        /// this status - see Manageable.GetMemberTypeSchedule, which used to allocate a fresh instance
        /// on every hour query. Safe to share since it's read-only (nothing mutates the returned
        /// object) and jobPostID/workCommands never change for a given module.
        /// </summary>
        [JsonIgnore]
        public Manageable.HourlySchedule CachedSchedule
        {
            get
            {
                if (_cachedSchedule == null)
                {
                    _cachedSchedule = new Manageable.HourlySchedule();
                    _cachedSchedule.Set(jobPostID, workCommands);
                }
                return _cachedSchedule;
            }
        }
    }

    public class WorkHoursInit
    {
        public string charaBaseID = "";
        public int startHour = 0;
        public int endHour = 0;
        public string comID = "";
    }
    public class MapPlan_Room
    {
        public string floorID = "";
        public string roomID = "";
        /// <summary>Opt-in setup/load migration: detach the owned room from this single-room physical host floor in place.</summary>
        public string migrateFromFloorID = "";
    }

    public class MapPlan_Floor
    {
        public string ID = "";
        /// <summary>Opt-in setup/load migration: reuse this physical host's old floor instance instead of appending a replacement.</summary>
        public string migrateFromFloorID = "";
        public List<MapPlan_FloorInit> Additional = new List<MapPlan_FloorInit>();
        public string nameOverwrite = "";
    }

    /// <summary>
    /// One rent/maintenance cost definition, referenced by Floor_Base.wholeBuildingRent/.unitRent (rent
    /// describes the physical floor itself, authored once in floorPlans - not repeated per factionInit
    /// reference to it). Pure expenditure for now - charged and deducted, with no receiving faction (see
    /// TradeManager.TryChargeObligation's null-target handling). A landlord/recipient concept is planned
    /// but will live on Floor_Instance later, not here.
    /// </summary>
    public class RentCostInit
    {
        /// <summary>Always charged, whether the occupying faction owns or rents (taxes/water/electricity
        /// etc). Null = no maintenance charge.</summary>
        public ItemEntry maintenanceFee = null;

        /// <summary>Only charged while the occupying faction is renting, not owning - see
        /// TradeManager.rentedFloors. Null = no rent charge (e.g. a maintenance-only condo fee).</summary>
        public ItemEntry rentFee = null;

        public PaymentCadence cadence = PaymentCadence.Monthly;
    }

    public class MapPlan_FloorInit
    {
        public string addClass = "";
        public Map_init_playerLocation map_init_playerLocation = null;
        public Map_init_placeChara map_init_placeChara = null;
        public List<string> arguments = new List<string>();
        /*
         map_init_roomNameOverwrite: [roomID, overwritestring]
         
         
         */
        public class Map_init_playerLocation
        {
            public string roomID = "";
        }

        public class Map_init_placeChara
        {
            public string roomID = "";
            public List<string> charaBaseID = new List<string>();
            public bool allowDuplicate = false;
        }


    }
}





