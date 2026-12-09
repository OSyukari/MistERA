using QuikGraph;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class canvas_RoomDisplay : scr_Menu, IPointerClickHandler
{

    public TMP_Text floorName;
    public RectTransform roomList;

    public IEnumerable<TaggedEdge<int, Door_Instance>> path = null;
    public int pathCost = 0;

    public Image picture;
    public Image bgpicture;

    public CanvasGroup CG_floorplan;
    public CanvasGroup CG_bgImage;

    void LoadFloorImage(bool isFloorPlan)
    {
        CG_floorplan.alpha = isFloorPlan ? 1 : 0;
        CG_floorplan.blocksRaycasts = isFloorPlan;
        CG_floorplan.interactable = isFloorPlan;

        CG_bgImage.alpha = isFloorPlan ? 0 : 1;
        CG_bgImage.blocksRaycasts = !isFloorPlan;
        CG_bgImage.interactable = !isFloorPlan;
    }

    Floor_Instance floor = null;

    public scr_roomBTN prefab_roomButton;

    public RectTransform WorldList;
    public scr_SelectableText prefab_WorldButton;

    Dictionary<string, scr_factionBlock> factionBlocksByID = new Dictionary<string, scr_factionBlock>();
    string selectedWorldID = "";
    public string SelectedWorldID { get { return selectedWorldID; } }

    /// <summary>
    /// Non-null while the picture area is showing a world map (doors) instead of a floor (rooms). Mutually
    /// exclusive with `floor` - each loader coroutine clears the other.
    /// </summary>
    WorldPlan worldView = null;
    Floor_Instance floorBeforeWorldView = null;
    bool floorListInitialized = false;

    //scr_Panel_Map parent;

    protected List<int> currentFloorIDs = new List<int>();

    /// ANCHOR CONVERSION ///
    /// <summary>
    /// Converts a room/door offset (defined in the picture's native, unscaled pixel space) into the picture
    /// RectTransform's local space. The picture is resized (not scaled) by resize/worldSizeMult - see LoadFloorTex
    /// /LoadWorldTex - so button positions must be scaled by the same factor here to still land on the correct
    /// spot, while the buttons themselves (children of the picture) keep their own unscaled size.
    /// </summary>
    private Vector2 ConvertOffset(float offsetX, float offsetY)
    {
        if (worldView != null)
        {
            Vector2 offset = worldView.AnchorType == FloorCoordinateAnchor.TopLeft
                ? new Vector2(offsetX - worldView.worldWidth / 2f, worldView.worldHeight / 2f - offsetY)
                : new Vector2(offsetX, offsetY);
            return offset * worldView.worldSizeMult;
        }
        if (floor != null)
        {
            Vector2 offset = floor.FloorBase.AnchorType == FloorCoordinateAnchor.TopLeft
                ? new Vector2(offsetX - floor.FloorBase.floorWidth / 2f, floor.FloorBase.floorHeight / 2f - offsetY)
                : new Vector2(offsetX, offsetY);
            return offset * floor.FloorBase.resize;
        }
        return new Vector2(offsetX, offsetY);
    }
    /// ANCHOR CONVERSION ///

    private void addWorldDoor(scr_roomBTN prefab, RectTransform parent, WorldPlan world, WorldPlan.DoorConnection door)
    {
        scr_roomBTN r2 = Instantiate(prefab);
        r2.SelfRect.SetParent(parent, false);
        r2.SelfRect.anchoredPosition = ConvertOffset(door.offset_x, door.offset_y);
        r2.transform.rotation = Quaternion.identity;

        r2.bgImage.color = scr_System_CentralControl.current.DisplaySetting.BackgroundColor_Transparent.Color;

        scr_SelectableText btn = r2.Button;

        btn.Initialize(this, new ButtonValidator_SelectWorldDoor(this, world, door, btn));

        if (!string.IsNullOrEmpty(door.childWorldID))
        {
            var childWorld = scr_System_Serializer.current.GetByNameOrID_WorldPlan(door.childWorldID);
            btn.SetText(childWorld != null ? LocalizeDictionary.QueryThenParse(childWorld.worldID) : door.childWorldID);
        }
        else
        {
            var faction = scr_System_CampaignManager.current.FindFactionByID(door.factionID);
            btn.SetText(faction != null ? faction.FactionDisplayName : door.factionID);
        }

        btn.optionID = UniqueDisplayID(world.GetHashCode() + door.GetHashCode());
        buttonsByID.Add(btn.optionID, btn);
        validatorsByID.Add(btn.optionID, btn.Validator);
        btn.Validate();

        r2.sizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

        currentFloorIDs.Add(btn.optionID);
    }

    /// <summary>
    /// listEntry = false: the exit pin on the floor-plan picture (positioned by offset). true: the same exit as an
    /// entry in the right-panel exitList, drawn for every connected exit including hideOnMap ones.
    /// </summary>
    private void addExit(scr_roomBTN prefab, RectTransform parent, Floor_Base.FloorPlan_Exit exits, Floor_Instance targetFloor, bool listEntry = false)
    {
        scr_roomBTN r2 = Instantiate(prefab);
        r2.SelfRect.SetParent(parent, false);
        /// ANCHOR CONVERSION ///
        if (!listEntry) r2.SelfRect.anchoredPosition = ConvertOffset(exits.offsetX, exits.offsetY);
        /// ANCHOR CONVERSION ///

        r2.bgImage.color = listEntry
            ? scr_System_CentralControl.current.DisplaySetting.TextColor_transparent
            : scr_System_CentralControl.current.DisplaySetting.BackgroundColor_Transparent.Color;

        r2.transform.rotation = Quaternion.identity;

        scr_SelectableText btn = r2.Button;

        btn.Initialize(this, new ButtonValidator_ChangeFloor(this, targetFloor, btn));
        btn.SetText(targetFloor.displayName);

        btn.optionID = UniqueDisplayID((floor.GetHashCode() + exits.GetHashCode()) * 2 + (listEntry ? 1 : 0));
        buttonsByID.Add(btn.optionID, btn);
        validatorsByID.Add(btn.optionID, btn.Validator);
        btn.Validate();

        if (!listEntry) r2.sizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

        currentFloorIDs.Add(btn.optionID);

        if (listEntry && !IsParentExit(targetFloor))
            AddOccupantText(parent, targetFloor.rooms.SelectMany(room => scr_System_CampaignManager.current.CharaInRoom(room.RefID)));
    }

    private int UniqueDisplayID(int seed)
    {
        while (seed == -1 || seed == -9999 || buttonsByID.ContainsKey(seed) || validatorsByID.ContainsKey(seed))
            seed = unchecked(seed + 1);
        return seed;
    }

    private bool IsParentExit(Floor_Instance target)
    {
        if (target == FindParentFloor(floor)) return true;
        // Legacy home floors may have no floor-list host, but still belong to a district.
        foreach (var room in floor.rooms)
        {
            if (scr_System_CampaignManager.current.Map.IsAttachedRoom(room.RefID)) continue;
            var districtID = room.FactionOwner?.FactionOwnerRoot?.residentialDistrictID;
            if (!string.IsNullOrEmpty(districtID) && target.rooms.Any(r => r.FactionOwner?.FactionOwnerRoot?.ID == districtID))
                return true;
        }
        return false;
    }

    private sealed class OccupantText
    {
        public scr_HoverableText hover;
        public TMP_Text text;
        public string fullText;
        public int count;
        public Vector2 size;
        public bool pending = true;
    }

    private readonly List<OccupantText> occupantTexts = new List<OccupantText>();

    private void AddOccupantText(RectTransform parent, IEnumerable<Character_Trainable> occupants)
    {
        var names = occupants.Where(c => c.RefID != 0).GroupBy(c => c.RefID).Select(g => g.First().CallName).ToList();
        var rect = Instantiate(prefab_text_link);
        rect.SetParent(parent, false);
        var hover = rect.GetComponent<scr_HoverableText>();
        string fullText = String.Join(" ", names);
        hover.SetText(fullText);
        hover.SetExternalTooltip(fullText);
        occupantTexts.Add(new OccupantText { hover = hover, text = rect.GetComponent<TMP_Text>(), fullText = fullText, count = names.Count });
    }

    private void LateUpdate()
    {
        bool changed = false;
        foreach (var entry in occupantTexts)
        {
            if (entry.text == null || !entry.text.isActiveAndEnabled) continue;
            if (!entry.pending && entry.size == entry.text.rectTransform.rect.size) continue;
            // Always measure the original names, not the previously collapsed label.
            entry.hover.SetText(entry.fullText);
            entry.pending = true;
            changed = true;
        }
        if (!changed) return;

        // Layout is deferred by Unity; settle it only for new entries or changed rects.
        Canvas.ForceUpdateCanvases();
        bool collapsed = false;
        foreach (var entry in occupantTexts)
        {
            if (!entry.pending || entry.text == null || !entry.text.isActiveAndEnabled) continue;
            entry.text.ForceMeshUpdate();
            if (entry.text.isTextOverflowing || entry.text.isTextTruncated)
            {
                entry.hover.SetText("(" + entry.count + ")...");
                collapsed = true;
            }
        }
        // Capture the final rects so a content-sized collapsed label cannot trigger a rebuild every frame.
        if (collapsed) Canvas.ForceUpdateCanvases();
        foreach (var entry in occupantTexts)
        {
            if (!entry.pending || entry.text == null || !entry.text.isActiveAndEnabled) continue;
            entry.size = entry.text.rectTransform.rect.size;
            entry.pending = false;
        }
    }

    private void AddAttachment(RectTransform parent, Room_Instance room)
    {
        var row = Instantiate(prefab_exitButton != null ? prefab_exitButton : prefab_roomButton);
        row.SelfRect.SetParent(parent, false);
        row.transform.rotation = Quaternion.identity;
        row.bgImage.color = scr_System_CentralControl.current.DisplaySetting.TextColor_transparent;
        var btn = row.Button;
        btn.Initialize(this, new ButtonValidator_MoveRoom(this, room, btn, false, true));
        btn.SetText(room.DisplayNameShort);
        btn.optionID = UniqueDisplayID(room.GetHashCode());
        buttonsByID.Add(btn.optionID, btn);
        validatorsByID.Add(btn.optionID, btn.Validator);
        currentFloorIDs.Add(btn.optionID);
        btn.Validate();
        AddOccupantText(parent, scr_System_CampaignManager.current.CharaInRoom(room.RefID));
    }

    /// <summary>Right-panel list of every connected exit of the shown floor (hidden exits included).</summary>
    public RectTransform exitList;
    /// <summary>Optional list-entry prefab for exitList; falls back to prefab_roomButton.</summary>
    public scr_roomBTN prefab_exitButton;
    /// <summary>Optional container (exitList + its header), hidden when the shown floor has no connected exit.</summary>
    public GameObject exitPanel;
    /// <summary>
    /// Optional right-panel list of district homes (floor exits or directly attached rooms,
    /// ResidenceUtility.IsGeneratedHome), kept apart from exitList. Unassigned = homes are listed in exitList.
    /// </summary>
    public RectTransform residenceList;
    /// <summary>Optional container (residenceList + its header, ui_map_floor_residences), hidden when there is no home.</summary>
    public GameObject residencePanel;

    /// <summary>
    /// A district map: a background-image floor (no floor plan) that exists to connect other floors through exits.
    /// The floors it leads to are listed in the right panel instead of under its block in the floor list - except
    /// venues of a host with MapPlan.listConnectedFloors, which keep their own button (district homes never do).
    /// </summary>
    private static bool IsDistrictHub(Floor_Instance f)
    {
        if (f == null || f.FloorBase.isFloorPlan) return false;
        foreach (var _ in f.Exits) return true;
        return false;
    }

    private static bool HasExitTo(Floor_Instance from, Floor_Instance to)
    {
        foreach (var exit in from.Exits)
            if (scr_System_CampaignManager.current.Map.TryGetExitDestination(from, exit, out _, out var destinationFloor) && destinationFloor == to) return true;
        return false;
    }

    /// <summary>Whether f belongs to a home of a residential district (generated or adopted - ResidenceUtility.IsGeneratedHome).</summary>
    private static bool IsResidenceFloor(Floor_Instance f)
    {
        if (f == null || f.rooms.Count == 0) return false;
        return ResidenceUtility.IsGeneratedHome(f.rooms[0].FactionOwner?.FactionOwnerRoot);
    }

    /// <summary>Floor hidden from the floor list -> the district hub floor whose button stands in for it.</summary>
    Dictionary<Floor_Instance, Floor_Instance> districtFloorOf = new Dictionary<Floor_Instance, Floor_Instance>();
    public Floor_Instance GetDistrictFloorOf(Floor_Instance f)
    {
        return f != null && districtFloorOf.TryGetValue(f, out var hub) ? hub : null;
    }

    /// <summary>
    /// One level up from a floor: the floor of its floor-list host faction (ResolveHost) that has an exit leading to
    /// it - e.g. 图书馆 -> 绿地区, 摄影工作室 -> 桐生组事务所. Null when the floor is its own host (back goes to the world map).
    /// </summary>
    private Floor_Instance FindParentFloor(Floor_Instance f)
    {
        if (f == null || f.rooms.Count == 0) return null;
        var owner = f.rooms[0].FactionOwner?.FactionOwnerRoot;
        if (owner == null) return null;

        var host = ResolveHost(owner, new Dictionary<Manageable, Manageable>(), new HashSet<Manageable>());
        if (host == null || host == owner) return null;

        foreach (var hostFloor in host.ManagedFloors)
            if (hostFloor != f && HasExitTo(hostFloor, f)) return hostFloor;

        // an annex behind a venue of the host (繁华街 -> 桐生组事务所 -> 摄影工作室): its door-connected neighbor in the same block
        foreach (var connected in owner.factionConnection)
        {
            if (connected == host || ResolveHost(connected, new Dictionary<Manageable, Manageable>(), new HashSet<Manageable>()) != host) continue;
            foreach (var connectedFloor in connected.ManagedFloors)
                if (connectedFloor != f && HasExitTo(connectedFloor, f)) return connectedFloor;
        }
        return null;
    }

    private void addBtn(scr_roomBTN prefab, RectTransform parent, Room_Instance ri, bool extraOffset = false, bool displayCharaName = false, bool ignorePathToggle = false)
    {
        scr_roomBTN r2 = Instantiate(prefab);
        r2.SelfRect.SetParent(parent, false);
        /// ANCHOR CONVERSION ///
        if (parent == picture.rectTransform) r2.SelfRect.anchoredPosition = ConvertOffset(ri.Base.offsetX, ri.Base.offsetY);
        /// ANCHOR CONVERSION ///

        r2.transform.rotation = Quaternion.identity;


        scr_SelectableText btn = r2.Button;

        Floor_Instance parentFloor = scr_System_CampaignManager.current.Map.GetFloorByRoomRefID(ri.RefID);
        int tempRefID = ri.RefID;
        if (parentFloor != null) tempRefID -= parentFloor.FloorCode;

        if (displayCharaName)
        {
            btn.Initialize(this, new ButtonValidator_MoveRoom(this, ri, btn, false, ignorePathToggle));
            btn.SetText(tempRefID + " - " + ri.DisplayNameShort);
            r2.bgImage.color = scr_System_CentralControl.current.DisplaySetting.TextColor_transparent;

            AddOccupantText(parent, scr_System_CampaignManager.current.CharaInRoom(ri.RefID));
        }
        else
        {
            btn.Initialize(this, new ButtonValidator_MoveRoom(this, ri, btn, true, ignorePathToggle));
            //btn.SetText(tempRefID.ToString());
            btn.SetText(ri.DisplayNameShort);
            r2.bgImage.color = scr_System_CentralControl.current.DisplaySetting.BackgroundColor_Transparent.Color;
            r2.sizeFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        btn.optionID = UniqueDisplayID((floor.GetHashCode() + ri.GetHashCode()) * 2 + (extraOffset ? 1 : 0));


        buttonsByID.Add(btn.optionID, btn);
        validatorsByID.Add(btn.optionID, btn.Validator);
        btn.Validate();


        currentFloorIDs.Add(btn.optionID);
    }


    public override void Initialize()
    {
        base.Initialize();
        this.m_Canvas.overrideSorting = true;

        selfRect = GetComponent<RectTransform>();
        this.buttonsByID = new Dictionary<int, scr_SelectableText>();
        validatorsByID = new Dictionary<int, ButtonValidator>();

        button_alwaysValid = new ButtonValidator_AlwaysTrue(this);


        foreach (scr_SelectableText button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            // Debug.Log("Button " + button + " " + button.optionID);
            switch (button.optionID)
            {
                case -9999: // exit
                    button.Initialize(this, button_alwaysValid); break;
            }
            if (button.optionID != -1)
            {
                buttonsByID.Add(button.optionID, button);
                validatorsByID.Add(button.optionID, button.Validator);
            }

        }
        // build all presetList
        ValidateAll();
    }

    public scr_factionBlock prefab_FactionBlock;
    public RectTransform FactionList;

    protected void InitFloorList()
    {
        //Debug.Log("initfloorlist");
        var currentFaction = scr_System_CampaignManager.current.CurrentRoom.FactionOwner;

        // first, start from current room, and floor and faction, recursively build a or multiple list of everything to be built
        // the built data need to distinguish between faction with standalone button and faction built inside other faction
        var plan = BuildFactionDrawPlan(currentFaction.FactionOwnerRoot);
        foreach (var faction in plan.Keys)
            foreach (var w in faction.worldConnection) if (!trackedWorld.Contains(w)) trackedWorld.Add(w);

        // then, go through the list and build each faction
        foreach (var kvp in plan) if (kvp.Value == kvp.Key) BuildFaction(kvp.Key);
        foreach (var kvp in plan.OrderBy(p => p.Key.ID, StringComparer.Ordinal))
            if (kvp.Value != kvp.Key && factionBlocksByID.TryGetValue(kvp.Value.FactionOwnerRoot.ID, out var hostBlock))
                AddFloorButtons(hostBlock, kvp.Key, kvp.Value);

        // only once every faction (including merged-in companions) has finished drawing into its block can we
        // tell what actually ended up under it. A block left with no floor at all (e.g. its host faction was
        // hidden-from-world-map and no visible companion merged into it) gets removed outright instead of
        // showing an empty rect; otherwise its title visibility is decided from the final child count (a
        // block hosting just one floor of its own but merged with a companion's floor ends up with 2+
        // children and should show its title, so this checks floorList.childCount rather than the host
        // faction's own ManagedFloors.Count).
        foreach (var key in new List<string>(factionBlocksByID.Keys))
        {
            var block = factionBlocksByID[key];
            if (block.floorList.childCount == 0)
            {
                factionBlocksByID.Remove(key);
                Destroy(block.gameObject);
            }
            else
            {
                block.factionTitle.gameObject.SetActive(block.floorList.childCount >= 2);
            }
        }

        InitWorldList();

        selectedWorldID = ResolveWorldID(currentFaction.FactionOwnerRoot, new HashSet<Manageable>());

        RefreshFactionVisibility();
    }

    protected void InitWorldList()
    {
        var worldIDs = new List<string>();
        foreach (var w in scr_System_CampaignManager.current.GetLoadedWorldPlans()) if (!worldIDs.Contains(w.worldID)) worldIDs.Add(w.worldID);
        foreach (var id in trackedWorld) if (!worldIDs.Contains(id)) worldIDs.Add(id);

        foreach (var worldID in worldIDs)
        {
            var world = scr_System_Serializer.current.GetByNameOrID_WorldPlan(worldID);
            if (world == null) continue;

            var btn = Instantiate(prefab_WorldButton);
            btn.transform.SetParent(WorldList, false);

            btn.Initialize(this, new ButtonValidator_SelectWorld(this, world, btn));
            btn.SetText(LocalizeDictionary.QueryThenParse(world.worldID));

            btn.optionID = world.worldID.GetHashCode();
            buttonsByID.Add(btn.optionID, btn);
            validatorsByID.Add(btn.optionID, btn.Validator);

            noDestroyList.Add(btn.optionID);
        }
    }

    protected void RefreshFactionVisibility()
    {
        WorldPlan world = selectedWorldID == "" ? null : scr_System_Serializer.current.GetByNameOrID_WorldPlan(selectedWorldID);
        foreach (var kvp in factionBlocksByID)
        {
            bool visible = world == null || world.initializeFactions.ContainsKey(kvp.Key);
            if (!visible && world != null)
            {
                var faction = scr_System_CampaignManager.current.FindFactionByID(kvp.Key);
                if (faction != null) visible = IsFactionInWorld(faction, world, new HashSet<Manageable>());
            }
            kvp.Value.gameObject.SetActive(visible);
        }
    }

    /// <summary>
    /// True if faction (or any faction reachable through its factionConnection chain) belongs to world - used
    /// so a door-connected annex faction with no worldConnection of its own (e.g. ErAV_KiryuGumi_Filmstudio)
    /// doesn't get its block hidden once selectedWorldID resolves to a connected neighbor's world.
    /// </summary>
    private bool IsFactionInWorld(Manageable faction, WorldPlan world, HashSet<Manageable> visited)
    {
        if (faction == null || visited.Contains(faction)) return false;
        visited.Add(faction);
        if (world.initializeFactions.ContainsKey(faction.ID)) return true;
        foreach (var connected in faction.factionConnection)
            if (IsFactionInWorld(connected, world, visited)) return true;
        return false;
    }

    List<int> noDestroyList = new List<int>();




    List<string> trackedWorld = new List<string>();

    /// <summary>
    /// Discovers every faction reachable from startFaction (recursively through ConnectedFactions) and resolves
    /// each to a host faction whose block it should be drawn in (itself = standalone). Resolved from data alone
    /// (worldConnection/factionConnection) before anything is built, so the outcome is independent of build
    /// order/viewing direction - see ResolveHost.
    /// </summary>
    private Dictionary<Manageable, Manageable> BuildFactionDrawPlan(Manageable startFaction)
    {
        var discovered = new List<Manageable> { startFaction };
        var seen = new HashSet<Manageable> { startFaction };
        for (int i = 0; i < discovered.Count; i++)
        {
            foreach (var connect in discovered[i].ConnectedFactions)
                if (seen.Add(connect)) discovered.Add(connect);
        }

        var hosts = new Dictionary<Manageable, Manageable>();
        foreach (var faction in discovered) ResolveHost(faction, hosts, new HashSet<Manageable>());
        return hosts;
    }

    /// <summary>
    /// faction -> the faction whose block it should be drawn in (itself = standalone). Memoized into hosts so
    /// explicitly grouped shop floors stay with their district even when both are initialized by the world.
    /// each faction is resolved once; visiting guards against a factionConnection cycle with no world-connected
    /// anchor in it. A subfaction (e.g. a mall shop tenant) always resolves to its Parent's host instead of
    /// falling into the "no anchor - stand alone" case below - its rooms are a per-room-owned subset of the
    /// Parent's own floor (see Manageable.AddToFaction/Room_Base.subfactionOwnerOverwrite), not a distinct
    /// floor of its own, so it must never independently draw a block (AddFloorButtons dedupes by floor
    /// identity as a backstop, but this keeps the floor's button attributed to the right block instead of
    /// racing on build order).
    /// </summary>
    private Manageable ResolveHost(Manageable faction, Dictionary<Manageable, Manageable> hosts, HashSet<Manageable> visiting)
    {
        if (hosts.TryGetValue(faction, out var resolved)) return resolved;

        var template = scr_System_Serializer.current.GetByNameOrID_MapPlan(faction.mapPlanID);
        var hostID = template?.floorListHostFactionID;
        if (!string.IsNullOrEmpty(hostID) && hostID != faction.ID && !visiting.Contains(faction))
        {
            var explicitHost = scr_System_CampaignManager.current.FindFactionByID(hostID);
            if (explicitHost != null)
            {
                visiting.Add(faction);
                var host = ResolveHost(explicitHost, hosts, visiting);
                visiting.Remove(faction);
                hosts[faction] = host;
                return host;
            }
        }

        if (faction is Manageable_Subfaction sub && sub.Parent != null)
        {
            var parentHost = ResolveHost(sub.Parent, hosts, visiting);
            hosts[faction] = parentHost;
            return parentHost;
        }

        if (faction.worldConnection.Count > 0 || !visiting.Add(faction))
        {
            hosts[faction] = faction;
            return faction;
        }

        foreach (var connected in faction.factionConnection)
        {
            var host = ResolveHost(connected, hosts, visiting);
            if (host.worldConnection.Count > 0)
            {
                hosts[faction] = host;
                return host;
            }
        }

        hosts[faction] = faction; // no world-connected anchor reachable - stand alone as a last resort
        return faction;
    }

    protected scr_factionBlock BuildFaction(I_IsJobGiver faction)
    {
        if (faction == null || faction is Manageable logical && logical.IsLocationless)
        {
           // Debug.LogError("initfaction error faction null");
            return null;
        }
        else if (faction.MainExit == null)
        {
            return null;
           // Debug.Log("initffactionblock " + faction.FactionDisplayName);
        }

        var block = Instantiate(prefab_FactionBlock);
        block.transform.SetParent(FactionList, false);
        block.factionTitle.text = faction.FactionDisplayName;

        factionBlocksByID[faction.FactionOwnerRoot.ID] = block;

        AddFloorButtons(block, faction);

        return block;
    }

    /// <param name="host">The block's own faction when faction is a merged-in companion; null when drawing the host itself.</param>
    private void AddFloorButtons(scr_factionBlock block, I_IsJobGiver faction, I_IsJobGiver host = null)
    {
        if (faction is Manageable logical && logical.IsLocationless) return;
        bool? displayOverride = (faction as Manageable)?.OverrideMapFloorDisplay;
        if (displayOverride == false) return;

        // a faction hidden from the world map is still tracked (discovered, host-resolved, contributes to
        // trackedWorld) but its own floors stay undrawn unless debug mode is on - matches the world-map door
        // pin visibility rule (canvas_FloorDisplay.cs addWorldDoor). A template with showLockedFloors (generated homes)
        // is still drawn - visible but locked: its rooms refuse entry without access (Room_Instance.CanBeAccessedBy).
        // overrideMapFloorDisplay true does not bypass this: it only keeps the button once revealed (桐生组事务所).
        if (faction is Manageable m && m.hiddenOnWorldMap && !m.ShowLockedFloors && !scr_System_CampaignManager.current.DebugMode) return;

        foreach(var floor in faction.ManagedFloors)
        {
            // a floor can be jointly owned by a host faction and a subfaction tenant (per-room
            // subfactionOwnerOverwrite, e.g. a mall shop) - both list the same Floor_Instance in their own
            // ManagedFloors, so skip it here if some earlier faction in this pass already drew it.
            if (buttonsByID.ContainsKey(floor.GetHashCode())) continue;

            // a floor that a district hub of the host leads to is reached through that hub's right panel instead:
            // always for district homes (独栋住宅区 -> 葛城家宅), and for venues unless the host lists them
            // (MapPlan.listConnectedFloors: 独栋住宅区 -> 公园 keeps its button, 霓虹街 -> 卡拉OK doesn't). Floors behind a
            // host with real content (桐生组事务所 -> 摄影工作室) always keep their button
            if (displayOverride == null && host != null && (IsResidenceFloor(floor) || !(host is Manageable hm && hm.ListConnectedFloors))
                && IsReachedFromDistrictHub(host, floor)) continue;

            var btn = Instantiate(block.buttonPrefab);
            btn.transform.SetParent(block.floorList, false);

            btn.Initialize(this, new ButtonValidator_Floor(this, floor, btn));
            btn.SetText(floor.displayName);

            btn.optionID = floor.GetHashCode();
            buttonsByID.Add(btn.optionID, btn);
            validatorsByID.Add(btn.optionID, btn.Validator);

            noDestroyList.Add(btn.optionID);
        }
    }

    private bool IsReachedFromDistrictHub(I_IsJobGiver host, Floor_Instance floor)
    {
        foreach (var hostFloor in host.ManagedFloors)
        {
            if (hostFloor == floor || !IsDistrictHub(hostFloor) || !HasExitTo(hostFloor, floor)) continue;
            districtFloorOf[floor] = hostFloor;
            return true;
        }
        return false;
    }

    Coroutine CO = null;

    private void ClearDisplay()
    {
        occupantTexts.Clear();
        foreach (var button in currentFloorIDs)
        {
            if (noDestroyList.Contains(button)) continue;
            var validator = this.validatorsByID[button];

            this.buttonsByID.Remove(button);
            this.validatorsByID.Remove(button);

            validator.Destroy();
        }
        currentFloorIDs.Clear();
        Utility.DestroyAllChildrenFrom( roomList);
        if (exitList != null) Utility.DestroyAllChildrenFrom(exitList);
        if (exitPanel != null) exitPanel.SetActive(false);
        if (residenceList != null) Utility.DestroyAllChildrenFrom(residenceList);
        if (residencePanel != null) residencePanel.SetActive(false);
        var pictureRect = picture.rectTransform;
        Utility.DestroyAllChildrenFrom( pictureRect, 1);
    }

    IEnumerator LoadFloorTex(Floor_Instance floornew = null)
    {
        floor = floornew;
        worldView = null;

        ClearDisplay();

        // a floor plan goes on `picture` (sized to the plan, room buttons on it); a straight background image
        // goes on `bgpicture` at its fixed display size, with no map buttons drawn over it
        bool isFloorPlan = floor.FloorBase.isFloorPlan;
        LoadFloorImage(isFloorPlan);
        Image target = isFloorPlan ? picture : bgpicture;
        if (isFloorPlan) target.rectTransform.localScale = Vector3.one;

        if (scr_System_CentralControl.current.GetSprite(floor.FloorBase.imagePath, out var sprite))
        {
            target.sprite = sprite;
        }
        else
        {
            Texture2D texture = null;
            yield return AssetsLoader.LoadTextureCoroutine(floor.FloorBase.imagePath, tex => texture = tex);
            target.sprite = scr_System_CentralControl.current.MakeSprite(floor.FloorBase.imagePath, texture);
        }

        // straight image sits in bgpicture's fixed rect, so keep its aspect instead of stretching it
        if (!isFloorPlan) bgpicture.preserveAspect = true;
        else
        {
            var scale = floor.FloorBase.resize;
            // resize the picture's own rect instead of its transform scale, so child buttons (room/exit buttons
            // parented to picture.rectTransform) don't inherit the zoom - only their ConvertOffset position does.
            picture.rectTransform.sizeDelta = new Vector2(floor.FloorBase.floorWidth, floor.FloorBase.floorHeight) * scale;
        }
        floorName.text = floor.displayName;

        var map = scr_System_CampaignManager.current.Map;
        var listedRooms = new HashSet<int>();
        foreach (Room_Instance ri in floor.rooms)
        {
            if (map.IsAttachedRoom(ri.RefID) || !listedRooms.Add(ri.RefID)) continue;
            if (isFloorPlan && !ri.Base.hideOnMap) addBtn(prefab_roomButton, picture.rectTransform, ri, false, false, false);
            addBtn(prefab_roomButton, roomList, ri, true, true, true);
        }

        // every exit whose door is connected gets a right-panel entry (one per destination floor): district homes in
        // residenceList (when assigned), everything else in exitList; a visible exit on a floor plan additionally gets
        // its pin on the picture
        var listedExitFloors = new List<Floor_Instance>();
        int exitCount = 0, residenceCount = 0;
        foreach (var exit in floor.Exits)
        {
            if (!scr_System_CampaignManager.current.Map.TryGetExitDestination(floor, exit, out _, out var destinationFloor)) continue;
            if (isFloorPlan && !exit.hideOnMap) addExit(prefab_roomButton, picture.rectTransform, exit, destinationFloor);
            if (listedExitFloors.Contains(destinationFloor)) continue;
            listedExitFloors.Add(destinationFloor);

            bool asResidence = residenceList != null && IsResidenceFloor(destinationFloor);
            var list = asResidence ? residenceList : exitList;
            if (list == null) continue;
            addExit(prefab_exitButton != null ? prefab_exitButton : prefab_roomButton, list, exit, destinationFloor, true);
            if (asResidence) residenceCount++;
            else exitCount++;
        }
        var listedAttachments = new HashSet<int>();
        foreach (var attachment in map.GetRoomAttachments(floor))
        {
            var room = map.GetRoomByRef(attachment.roomRef);
            if (room == null || room.parentFloor != floor || floor.FindRoom(attachment.sourceRoomRef) == null
                || !listedAttachments.Add(room.RefID)) continue;
            bool asResidence = residenceList != null && ResidenceUtility.IsGeneratedHome(room.FactionOwner?.FactionOwnerRoot);
            var list = asResidence ? residenceList : exitList;
            if (list == null) continue;
            AddAttachment(list, room);
            if (asResidence) residenceCount++;
            else exitCount++;
        }
        if (exitPanel != null) exitPanel.SetActive(exitCount > 0);
        if (residencePanel != null) residencePanel.SetActive(residenceCount > 0);


        // --- AI GENERATED FLOOR LINE DRAW FUNCTION --- //

        cachedPath = null;
        connectionSegments = new List<(Vector2, Vector2, Color)>();
        connectionPosLookup = new Dictionary<int, Vector2>();
        foreach (var ri in floor.rooms)
        {
            /// ANCHOR CONVERSION ///
            // hideOnMap rooms/exits get no lookup entry, so DrawConnections leaves a gap in the path line there
            if (!map.IsAttachedRoom(ri.RefID) && !ri.Base.hideOnMap) connectionPosLookup[ri.RefID] = ConvertOffset(ri.Base.offsetX, ri.Base.offsetY);
            /// ANCHOR CONVERSION ///
        }
        // the room behind each visible exit is drawn at that exit
        foreach (var exit in floor.Exits)
        {
            if (exit.hideOnMap || !scr_System_CampaignManager.current.Map.TryGetExitDestination(floor, exit, out var connectedRoom, out _)) continue;
            connectionPosLookup[connectedRoom.RefID] = ConvertOffset(exit.offsetX, exit.offsetY);
        }

        connectionLines.SetSegments(connectionSegments);

        // --- END --- //

        ValidateAll();
    }

    public void LoadFloor(Floor_Instance floornew = null)
    {
        if (!floorListInitialized)
        {
            floorListInitialized = true;
            InitFloorList();
        }

        if (floornew == null)
        {
            // no owning floor to show - e.g. the player is in a floorless room (a world-map transit room,
            // Manageable_World.MainExit, or any other orphaned room). Fall back to opening the world map of
            // whichever world the room's faction belongs to, instead of running the floor-only code below
            // (which assumes floornew is non-null throughout).
            var room = scr_System_CampaignManager.current.CurrentRoom;
            var owner = room?.FactionOwner?.FactionOwnerRoot;
            // a world-transit hub's own ID literally is the worldID it belongs to (Manageable_World) - the
            // general ResolveWorldID lookup below is for real factions and would never find it, since it's
            // deliberately not listed as a member of any world's initializeFactions.
            string worldID = owner is Manageable_World ? owner.ID : ResolveWorldID(owner, new HashSet<Manageable>());
            var world = string.IsNullOrEmpty(worldID) ? null : scr_System_Serializer.current.GetByNameOrID_WorldPlan(worldID);

            if (world != null && !string.IsNullOrEmpty(world.mapImagePath)) OpenWorldMap(world);
            else Debug.LogError("canvas_RoomDisplay LoadFloor: no floor and no resolvable world to fall back to for room [" + (room == null ? "null" : room.DisplayName) + "]");
            return;
        }

        if (floor != floornew || worldView != null)
        {
            // create new
            if (CO != null)
            {
                StopCoroutine(CO);
                CO = null;
            }
            CO = StartCoroutine(LoadFloorTex(floornew));
        }
        else
        {
            ValidateAll();
        }

    }

    /// <summary>
    /// Queues a path-to job for the player to the given room and closes this canvas, without ever
    /// rendering a floor screen for it. Used by ordinary and attached room buttons.
    /// </summary>
    public void MoveToRoom(Room_Instance room)
    {
        if (room.RefID == scr_System_CampaignManager.current.CurrentRoom.RefID)
        {
            scr_System_CampaignManager.current.ChangeCurrentViewMode(ViewMode.View_Room);
            return;
        }
        // inside a room divider (stall): leave it first - always explicit (the room buttons show why)
        if (scr_System_CampaignManager.current.Player.ScopeRef != -1) return;
        scr_System_CentralControl.current.AutoSave();

        var playerJob = scr_System_CampaignManager.current.Player.InteractionJob;
        ActionPackage_PathTo package = new ActionPackage_PathTo(playerJob, 0, room.RefID);
        playerJob.AddPackage(new List<ActionPackage>() { package });

        scr_System_CampaignManager.current.FreeUpdate();
        NotifyMove();
    }

    /// <summary>
    /// Switches the picture area from the floor view to a graphical world map (background image + faction door
    /// pins at world.doors offsets), reusing the same picture/room-list infrastructure as LoadFloor.
    /// </summary>
    public void OpenWorldMap(WorldPlan world)
    {
        if (worldView == null) floorBeforeWorldView = floor;

        if (CO != null)
        {
            StopCoroutine(CO);
            CO = null;
        }
        CO = StartCoroutine(LoadWorldTex(world));
    }

    List<WorldPlan> worldViewStack = new List<WorldPlan>();

    /// <summary>
    /// Drills into a child world reached via a door's childWorldID, remembering the current world so
    /// WorldMapBack() can return to it. Instantiates the child world's factions on first visit, mirroring
    /// the campaign_init_world bootstrap.
    /// </summary>
    public void EnterChildWorld(WorldPlan childWorld)
    {
        if (worldView != null) worldViewStack.Add(worldView);

        if (!scr_System_CampaignManager.current.currentWorldPlanIDs.Contains(childWorld.worldID))
        {
            scr_System_CampaignManager.current.Map.AddWorldTemplate(childWorld.worldID, false);
            scr_System_CampaignManager.current.currentWorldPlanIDs.Add(childWorld.worldID);
        }

        OpenWorldMap(childWorld);
    }

    /// <summary>
    /// Back navigation. A floor backs up to the world map of its owning faction's world, if any; a world
    /// backs up to whichever world it's a child of - preferring drill-down history if we got here via
    /// EnterChildWorld, otherwise falling back to a live scan of every WorldPlan def for a door whose
    /// childWorldID references it (parent/child is pure JSON, never saved, so this must work even when we
    /// jumped straight into a child world without drilling in through its parent). Closes the canvas
    /// entirely only when no parent context exists.
    /// </summary>
    public void WorldMapBack()
    {
        WorldPlan parentWorld = null;

        if (worldView != null)
        {
            if (worldViewStack.Count > 0)
            {
                parentWorld = worldViewStack[worldViewStack.Count - 1];
                worldViewStack.RemoveAt(worldViewStack.Count - 1);
            }
            else
            {
                parentWorld = FindWorldByChildWorldID(worldView.worldID);
            }
        }
        else if (floor != null && floor.rooms.Count > 0)
        {
            // a venue/annex floor backs up to the floor that leads to it before the world map
            var parentFloor = FindParentFloor(floor);
            if (parentFloor != null) { LoadFloor(parentFloor); return; }

            var owner = floor.rooms[0].FactionOwner?.FactionOwnerRoot;
            if (owner != null)
            {
                var worldID = ResolveWorldID(owner, new HashSet<Manageable>());
                var world = string.IsNullOrEmpty(worldID) ? null : scr_System_Serializer.current.GetByNameOrID_WorldPlan(worldID);
                if (world != null && !string.IsNullOrEmpty(world.mapImagePath)) parentWorld = world;
            }
        }

        if (parentWorld != null) OpenWorldMap(parentWorld);
        else Notify(-9999);
    }

    /// <summary>Delegates to Manageable.ResolveWorldID (promoted there so Obligation_Rent's world-level
    /// rent event fallback can reuse the exact same faction-to-world resolution).</summary>
    private string ResolveWorldID(Manageable faction, HashSet<Manageable> visited)
    {
        return Manageable.ResolveWorldID(faction, visited);
    }

    private static WorldPlan FindWorldByChildWorldID(string worldID)
    {
        foreach (var w in scr_System_Serializer.current.MasterList.MapPlans.worldInit)
        {
            if (w.doors.Exists(d => d.childWorldID == worldID)) return w;
        }
        return null;
    }

    /// <summary>
    /// The door on the given world map that represents the player's current location (matched by the
    /// current room's owning root faction), used as the travel-time tooltip's distance origin.
    /// </summary>
    public WorldPlan.DoorConnection FindPlayerOriginDoor(WorldPlan world)
    {
        var ownerID = ResolvePlayerDoorFactionID(world);
        return ownerID == null ? null : world.doors.Find(d => d.factionID == ownerID);
    }

    /// <summary>
    /// ID of the faction whose door on the given world map stands in for the player's current location. A
    /// subfaction (e.g. a mall shop) has no door of its own - its MainExit resolves to its parent's room, so
    /// that room's owner is used. A faction with no door on this map at all (e.g. an annex like
    /// ErAV_KiryuGumi_Filmstudio, only door-connected to ErAV_KiryuGumi_Office) is walked out through
    /// factionConnection, nearest first, until a faction that does have a door here is found.
    /// </summary>
    public static string ResolvePlayerDoorFactionID(WorldPlan world)
    {
        var faction = scr_System_CampaignManager.current.CurrentRoom?.FactionOwner?.FactionOwnerRoot;
        if (faction == null || world == null) return null;

        if (faction.MainExit != null && faction.MainExit.FactionOwner != null)
            faction = faction.MainExit.FactionOwner.FactionOwnerRoot;

        var queue = new Queue<Manageable>();
        var seen = new HashSet<Manageable> { faction };
        queue.Enqueue(faction);
        while (queue.Count > 0)
        {
            var f = queue.Dequeue();
            if (world.doors.Exists(d => d.factionID == f.ID)) return f.ID;
            foreach (var connected in f.factionConnection)
                if (seen.Add(connected)) queue.Enqueue(connected);
        }
        return null;
    }

    /// <summary>
    /// Cost for the player to walk from their current room to their current faction's MainExit - the "leaving
    /// the building" segment of a cross-faction trip, so the world-map tooltip can show the same total a real
    /// move would actually cost instead of just the map-distance segment.
    /// </summary>
    public static float PlayerExitCost()
    {
        var faction = scr_System_CampaignManager.current.CurrentRoom.FactionOwner?.FactionOwnerRoot;
        if (faction == null || faction.MainExit == null || scr_System_CampaignManager.current.CurrentRoom == faction.MainExit) return 0f;

        var path = scr_System_CampaignManager.current.Map.Findpath(0, faction.MainExit.RefID);
        if (path == null) return 0f;

        float cost = 0f;
        foreach (var e in path) cost += e.Tag.Cost;
        return cost;
    }

    /// <summary>
    /// takes 2 door points, calc pixel distance, divide by travelDistancePerMinute to get map travel time, and
    /// add the cost of walking from the player's current room to their faction's exit door.
    /// </summary>
    public static string TravelTimeMinutesString(WorldPlan world, WorldPlan.DoorConnection origin, WorldPlan.DoorConnection target)
    {
        if (origin == null || target == null || world.travelDistancePerMinute <= 0f) return "-";
        float dist = Vector2.Distance(new Vector2(origin.offset_x, origin.offset_y), new Vector2(target.offset_x, target.offset_y));
        float mapCost = dist / world.travelDistancePerMinute;
        return Mathf.CeilToInt(mapCost + PlayerExitCost()).ToString();
    }

    /// <summary>
    /// Builds the shared room tooltip text (room name, furniture, items, occupants, activity state) with
    /// $time$ left as a literal placeholder for the caller to fill in - shared by room buttons and, for a
    /// world door that leads to a single-room floor, the world map door tooltip.
    /// </summary>
    public static string BuildRoomTooltipTemplate(Room_Instance room)
    {
        List<string> names = new List<string>();
        var list = scr_System_CampaignManager.current.CharaInRoom(room.RefID);
        foreach (var ii in list) if (ii.RefID != 0) names.Add(ii.CallName);

        return LocalizeDictionary.QueryThenParse("ui_map_roomTooltip")
            .Replace("$room$", room.DisplayName)
            .Replace("$faction$", room.FactionOwner != null ? room.FactionOwner.FactionDisplayName : "-")
            .Replace("$items$", room.Inventory.PrintContent(" ", true))
            .Replace("$furnitures$", room.DisplayableFurnitureNames)
            .Replace("$names$", names.Count > 0 ? String.Join(" ", names) : "-")
            .Replace("$roomActivityState$", room.ActivityStateString);
    }

    /// <summary>
    /// Lists the display names of every door inside a child world, for previewing its contents on hover
    /// before drilling in.
    /// </summary>
    public static string BuildChildWorldDoorListTooltip(WorldPlan childWorld)
    {
        List<string> names = new List<string>();
        foreach (var d in childWorld.doors)
        {
            if (string.IsNullOrEmpty(d.floorExitID) && string.IsNullOrEmpty(d.childWorldID)) continue;

            if (!string.IsNullOrEmpty(d.childWorldID))
            {
                var nested = scr_System_Serializer.current.GetByNameOrID_WorldPlan(d.childWorldID);
                names.Add(nested != null ? LocalizeDictionary.QueryThenParse(nested.worldID) : d.childWorldID);
            }
            else
            {
                var faction = scr_System_CampaignManager.current.FindFactionByID(d.factionID);
                names.Add(faction != null ? faction.FactionDisplayName : d.factionID);
            }
        }
        return names.Count > 0 ? String.Join(", ", names) : "-";
    }

    IEnumerator LoadWorldTex(WorldPlan worldnew)
    {
        worldView = worldnew;
        floor = null;

        ClearDisplay();
        // the world map always uses the floor-plan picture (door pins are placed on it by offset)
        LoadFloorImage(true);

        if (scr_System_CentralControl.current.GetSprite(worldView.mapImagePath, out var sprite))
        {
            picture.sprite = sprite;
        }
        else
        {
            Texture2D texture = null;
            yield return AssetsLoader.LoadTextureCoroutine(worldView.mapImagePath, tex => texture = tex);
            picture.sprite = scr_System_CentralControl.current.MakeSprite(worldView.mapImagePath, texture);
        }

        var scale = worldView.worldSizeMult;
        // resize the picture's own rect instead of its transform scale, so child buttons (door pins parented to
        // picture.rectTransform) don't inherit the zoom - only their ConvertOffset position does.
        picture.rectTransform.sizeDelta = new Vector2(worldView.worldWidth, worldView.worldHeight) * scale;
        floorName.text = LocalizeDictionary.QueryThenParse(worldView.worldID);

        foreach (var door in worldView.doors)
        {
            if (string.IsNullOrEmpty(door.floorExitID) && string.IsNullOrEmpty(door.childWorldID)) continue;

            // a door leading to a floor is hidden while its owning faction hasn't been revealed to the
            // player yet (Manageable.hiddenOnWorldMap, set from MapPlan.isPublic at faction instantiation
            // and cleared the moment the player joins) - falls back to the door's own isPublic when the
            // faction hasn't been instantiated at all yet. Child-world doors are unaffected.
            if (!string.IsNullOrEmpty(door.floorExitID) && !scr_System_CampaignManager.current.DebugMode)
            {
                var owner = scr_System_CampaignManager.current.FindFactionByID(door.factionID);
                bool hidden = owner != null ? owner.hiddenOnWorldMap : !door.isPublic;
                if (hidden) continue;
            }

            addWorldDoor(prefab_roomButton, picture.rectTransform, worldView, door);
        }

        cachedPath = null;
        connectionSegments = new List<(Vector2, Vector2, Color)>();
        connectionLines.SetSegments(connectionSegments);

        // recenter the (potentially oversized) world map on the player's current location - falls back to
        // the map's own center when the player's faction has no door here (e.g. a disconnected sub-world).
        var originDoor = FindPlayerOriginDoor(worldView);
        picture.rectTransform.anchoredPosition = originDoor != null
            ? -ConvertOffset(originDoor.offset_x, originDoor.offset_y)
            : Vector2.zero;

        ValidateAll();
    }

    /// <summary>
    /// Called when a door pin on the world map is clicked: filters the faction list to this world and jumps
    /// straight to the clicked faction's first managed floor.
    /// </summary>
    public void ApplySelectedWorld(WorldPlan world, string focusFactionID = "")
    {
        selectedWorldID = world == null ? "" : world.worldID;
        RefreshFactionVisibility();

        Floor_Instance target = floorBeforeWorldView;
        if (focusFactionID != "")
        {
            var faction = scr_System_CampaignManager.current.FindFactionByID(focusFactionID);
            if (faction != null && faction.ManagedFloors.Count > 0) target = faction.ManagedFloors[0];
        }
        LoadFloor(target != null ? target : scr_System_CampaignManager.current.Map.GetFloorByRoomRefID(scr_System_CampaignManager.current.CurrentRoom.RefID));
    }


    public override void ValidateAll()
    {
        base.ValidateAll();
        DrawConnections();
    }

    // --- AI GENERATED FLOOR LINE DRAW FUNCTION --- //
    public scr_mapLineRenderer connectionLines;
    List<(Vector2 a, Vector2 b, Color c)> connectionSegments = new List<(Vector2, Vector2, Color)>();
    Dictionary<int, Vector2> connectionPosLookup = new Dictionary<int, Vector2>();
    IEnumerable<TaggedEdge<int, Door_Instance>> cachedPath = null;

    private void DrawConnections()
    {

        // --- AI GENERATED FLOOR LINE DRAW FUNCTION --- //
        if (connectionLines == null || floor == null) return;
        if (path == cachedPath) return;

        connectionSegments.Clear();
        cachedPath = path;

        if (path != null)
        {
            foreach (var e in path)
            {
                if (connectionPosLookup.TryGetValue(e.Source, out var posA) && connectionPosLookup.TryGetValue(e.Target, out var posB))
                    connectionSegments.Add((posA, posB, Color.white));
            }
        }

        connectionLines.SetSegments(connectionSegments);

        // --- END --- //
    }


    public override void Notify(int optionID)
    {
        //Debug.Log("Parent Notified ! [" + optionID + "]");
        ButtonValidator validator = validatorsByID[optionID];
        I_ButtonClickable button = validator as I_ButtonClickable;
        if (button != null)
        {
            button.OnClickButton();
        }
        else
        {
            switch (optionID)
            {
                case -9999:
                    //this.gameObject.SetActive(false);
                    //parent.destroyFloorDisplay();
                    scr_System_SceneManager.current.UnloadLastCanvasFromScene(); break;
                default: break;
            }
        }
    }

    RectTransform selfRect;

    Texture2D SpriteTexture = null;
    Sprite NewSprite;

    public void NotifyMove()
    {
        this.Notify(-9999);
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        Destroy(SpriteTexture);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.pointerPress == eventData.rawPointerPress && eventData.button == PointerEventData.InputButton.Left) WorldMapBack();
        else if (eventData.pointerPress != eventData.rawPointerPress && eventData.button == PointerEventData.InputButton.Right) WorldMapBack();

        //Debug.Log("scr_Menu_CharaDetail: OnPointerClick! Data["+eventData.pointerPress+"] rawData["+ eventData.rawPointerPress + "]");
    }


    public class ButtonValidator_MoveRoom : ButtonValidator, I_ButtonClickable
    {
        Room_Instance room { get { return scr_System_CampaignManager.current.Map.GetRoomByRef(roomRef); } }
        scr_SelectableText text;

        int roomRef = -1;
        bool ignorePathToggle;
        new canvas_RoomDisplay parent;

        string ttip = "";
        public ButtonValidator_MoveRoom(canvas_RoomDisplay parent, Room_Instance room, scr_SelectableText text, bool attachHover = false, bool ignorePathToggle = false) : base(parent)
        {
            this.roomRef = room.RefID;
            this.text = text;
            this.parent = parent;
            this.ignorePathToggle = ignorePathToggle;

            text.AttachOnHoverEnter(OnHoverEnter);
            text.AttachOnHoverExit(OnHoverExit);

            ttip = canvas_RoomDisplay.BuildRoomTooltipTemplate(room);
        }

        protected void OnHoverExit()
        {
            parent.path = null;
            parent.ValidateAll();
        }

        protected void OnHoverEnter()
        {
            parent.path = scr_System_CampaignManager.current.Map.Findpath(0, room.RefID);
            float i = 0f;
            if (parent.path != null) foreach (TaggedEdge<int, Door_Instance> e in parent.path) i += e.Tag.Cost;
            parent.pathCost = (int)i;

            parent.ValidateAll();
        }

        public override bool IsButtonValid()
        {
            if (room == null) return false;
            if (scr_System_CampaignManager.current.CurrentRoom == room)
            {
                this.text.Toggle(true, true);
                this.tooltip = ttip.Replace("$time$", "0");
                return true;
            }
            else if (scr_System_CampaignManager.current.Player.ScopeRef != -1)
            {
                // inside a room divider (stall): leaving it is an explicit step first
                var player = scr_System_CampaignManager.current.Player;
                this.text.Toggle(true, false);
                this.tooltip = ttip.Replace("$time$", "-") + "\n" + LocalizeDictionary.QueryThenParse("ui_divider_leaveFirst")
                    .Replace("$name$", player.FirstName).Replace("$furniture$", FurnitureOccupancyUtility.ScopeName(player));
                return false;
            }
            else if (!room.CanBeAccessedBy(scr_System_CampaignManager.current.Player))
            {
                this.text.Toggle(true, false);
                // a generated home's rooms need an invitation (visit pass, booking...), not a membership
                string lockKey = ResidenceUtility.IsGeneratedHome(room.FactionOwner?.Faction) ? "ui_room_requireVisitAccess" : "ui_room_requireFactionMembership";
                this.tooltip = ttip.Replace("$time$", "-") + "\n" + LocalizeDictionary.QueryThenParse(lockKey)
                    .Replace("$faction$", room.FactionOwner?.Faction?.FactionDisplayName ?? "-");
                return false;
            }
            else if (parent.path != null && parent.path.ToList().Find(x => x.Source == room.RefID || x.Target == room.RefID) != null)
            {
                this.text.Toggle(true, false);
                this.tooltip = ttip.Replace("$time$", (parent.pathCost).ToString());
                return true;
            }
            else if (parent.path == null)
            {
                this.text.Toggle(true, false);
                this.tooltip = ttip.Replace("$time$", "-");
                return true;
            }
            else // parent path not null and current room not in path
            {
                return ignorePathToggle;
            }
        }

        public void OnClickButton()
        {
            parent.MoveToRoom(room);
        }

        public override void Destroy()
        {
            base.Destroy();
            DestroyImmediate(this.text);
        }
    }

    public class ButtonValidator_ChangeFloor : ButtonValidator, I_ButtonClickable
    {
        Floor_Instance floor;
        scr_SelectableText text;
        new canvas_RoomDisplay parent;
        public ButtonValidator_ChangeFloor(canvas_RoomDisplay parent, Floor_Instance floor, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.floor = floor;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            var playerFloor = scr_System_CampaignManager.current.PlayerFloor;
            text.Toggle(true, playerFloor == floor || parent.GetDistrictFloorOf(playerFloor) == floor);
            return true;
        }

        public void OnClickButton()
        {
            parent.LoadFloor(floor);
        }
        public override void Destroy()
        {
            base.Destroy();
            DestroyImmediate(this.text);
        }
    }

    public class ButtonValidator_Floor : ButtonValidator, I_ButtonClickable
    {
        Floor_Instance floor;
        scr_SelectableText text;
        new canvas_RoomDisplay parent;
        public ButtonValidator_Floor(canvas_RoomDisplay parent, Floor_Instance floor, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.floor = floor;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            // only the player's own floor lights up in the floor list - an annex/sub floor is listed in its
            // host's block itself, so there's nothing to forward to (the world-map pin handles that case, see
            // ButtonValidator_SelectWorldDoor). A district hub also lights up while the player is in one of the
            // floors it hides from the list (see IsReachedFromDistrictHub).
            var playerFloor = scr_System_CampaignManager.current.PlayerFloor;
            text.Toggle(true, playerFloor == floor || parent.GetDistrictFloorOf(playerFloor) == floor);
            return true;
        }

        public void OnClickButton()
        {
            parent.LoadFloor(floor);
        }
    }

    public class ButtonValidator_SelectWorld : ButtonValidator, I_ButtonClickable
    {
        WorldPlan world;
        scr_SelectableText text;
        new canvas_RoomDisplay parent;
        public ButtonValidator_SelectWorld(canvas_RoomDisplay parent, WorldPlan world, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.world = world;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            if (world.mapImagePath == "") return false;
            if (world.initializeFactions.Count < 2) return false;
            this.text.Toggle(true, parent.SelectedWorldID == world.worldID);
            return true;
        }

        public void OnClickButton()
        {
            parent.OpenWorldMap(world);
        }
    }

    public class ButtonValidator_SelectWorldDoor : ButtonValidator, I_ButtonClickable
    {
        WorldPlan world;
        WorldPlan.DoorConnection door;
        scr_SelectableText text;
        new canvas_RoomDisplay parent;
        public ButtonValidator_SelectWorldDoor(canvas_RoomDisplay parent, WorldPlan world, WorldPlan.DoorConnection door, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.world = world;
            this.door = door;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            // factionID/childWorldID not resolvable yet (e.g. a placeholder door added ahead of its target being defined)
            if (!string.IsNullOrEmpty(door.childWorldID))
            {
                var childWorld = scr_System_Serializer.current.GetByNameOrID_WorldPlan(door.childWorldID);
                this.tooltip = childWorld != null
                    ? LocalizeDictionary.QueryThenParse("ui_worldmap_childWorldTooltip")
                        .Replace("$list$", canvas_RoomDisplay.BuildChildWorldDoorListTooltip(childWorld))
                    : "";
                return childWorld != null;
            }

            var faction = scr_System_CampaignManager.current.FindFactionByID(door.factionID);
            var timeString = canvas_RoomDisplay.TravelTimeMinutesString(world, parent.FindPlayerOriginDoor(world), door);

            // same resolution as the travel-time origin, so a player inside an annex/sub floor with no pin of its
            // own (e.g. 摄影工作室 -> 桐生组事务所) lights up the pin they'd actually leave from
            text.Toggle(true, faction != null && door.factionID == canvas_RoomDisplay.ResolvePlayerDoorFactionID(world));


            Floor_Instance targetFloor = faction != null && faction.ManagedFloors.Count > 0 ? faction.ManagedFloors[0] : null;
            this.tooltip = targetFloor != null && targetFloor.rooms.Count == 1
                ? canvas_RoomDisplay.BuildRoomTooltipTemplate(targetFloor.rooms[0]).Replace("$time$", timeString)
                : LocalizeDictionary.QueryThenParse("ui_worldmap_doorTooltip").Replace("$time$", timeString);

            return faction != null;
        }

        public void OnClickButton()
        {
            if (!string.IsNullOrEmpty(door.childWorldID))
            {
                var childWorld = scr_System_Serializer.current.GetByNameOrID_WorldPlan(door.childWorldID);
                if (childWorld != null) parent.EnterChildWorld(childWorld);
            }
            else
            {
                parent.ApplySelectedWorld(world, door.factionID);
            }
        }
    }
}
