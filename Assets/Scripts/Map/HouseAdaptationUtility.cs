using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reusable spare-room furniture preset (Index_MapPlan.houseRoomPresets), referenced by ID from
/// MapPlan.houseAdaptation.spareRoomPresets.
/// </summary>
public class HouseRoomPreset
{
    public string ID = "";
    /// <summary>Localization key applied to room.displayNameOverwrite (empty = keep original room name).</summary>
    public string displayNameOverwrite = "";
    /// <summary>Optional room image path override (empty = keep base room image).</summary>
    public string roomImageOverride = "";
    /// <summary>If true, removes existing non-system furniture (preserves furniture_marker_cleaning) before adding furnitureIDs.</summary>
    public bool clearExistingFurniture = true;
    /// <summary>Furniture Base IDs to add to the room.</summary>
    public List<string> furnitureIDs = new List<string>();
    /// <summary>Maximum number of times this preset may be rolled per house (0 = unlimited).</summary>
    public int maxPerHouse = 1;
}

/// <summary>Weighted reference to a HouseRoomPreset inside MapPlan.houseAdaptation.spareRoomPresets.</summary>
public class HouseSpareRoomEntry
{
    public string presetID = "";
    public float weight = 1f;
}

/// <summary>
/// Data-driven per-member furniture rule evaluated during HouseAdaptationUtility.AdaptHouse:
/// if a household member matches (memberTypeIDs / actorTags_any / actorTags_all / excludeActorTags),
/// add furnitureIDs to roomID (or a spare bedroom / fallbackRoomIDs when roomID is empty).
/// </summary>
public class HouseMemberFurnitureRule
{
    /// <summary>Optional MemberType ID whitelist (empty = any member type).</summary>
    public List<string> memberTypeIDs = new List<string>();
    /// <summary>Match members carrying ANY of these actor tags (UtilityEX.GetActorTag). Empty = no filter.</summary>
    public List<string> actorTags_any = new List<string>();
    /// <summary>Match members carrying ALL of these actor tags. Empty = no filter.</summary>
    public List<string> actorTags_all = new List<string>();
    /// <summary>Exclude members carrying ANY of these actor tags.</summary>
    public List<string> excludeActorTags = new List<string>();

    /// <summary>Optional target room Base ID. Empty = pick lowest-priority spare bedroom, else fallbackRoomIDs.</summary>
    public string roomID = "";
    /// <summary>Ordered fallback room Base IDs when roomID is empty and no spare bedroom is available.</summary>
    public List<string> fallbackRoomIDs = new List<string>();

    /// <summary>Furniture Base IDs to add to the resolved target room.</summary>
    public List<string> furnitureIDs = new List<string>();
    /// <summary>Optional furniture Base ID to replace in the target room (adds new furniture first so ownership is preserved).</summary>
    public string replaceFurnitureID = "";
    /// <summary>If true, only fires when the target room lacks bed capacity for the matching members.</summary>
    public bool onlyWhenFull = false;
    /// <summary>If true and a spare bedroom was picked, clears existing furniture (preserving cleaning marker) before adding.</summary>
    public bool clearSpareRoom = false;
    /// <summary>Optional localization key for displayNameOverwrite when a spare bedroom was picked.</summary>
    public string spareRoomDisplayName = "";
}

/// <summary>
/// Data-driven post-assignment house adaptation spec on a home template MapPlan.
/// Runs via HouseAdaptationUtility.AdaptHouse after household members are added.
/// </summary>
public class HouseAdaptationSpec
{
    /// <summary>Per-member furniture rules evaluated across every household member.</summary>
    public List<HouseMemberFurnitureRule> memberRules = new List<HouseMemberFurnitureRule>();
    /// <summary>Weighted HouseRoomPreset IDs rolled for any remaining unused spare bedrooms.</summary>
    public List<HouseSpareRoomEntry> spareRoomPresets = new List<HouseSpareRoomEntry>();
}

/// <summary>
/// Post-assignment house adaptation:
/// 1) Iterates through each household member and applies matching MapPlan.houseAdaptation.memberRules.
/// 2) Assigns rooms/cells for members whose rules added furniture.
/// 3) Converts remaining unused spare bedrooms using MapPlan.houseAdaptation.spareRoomPresets.
/// </summary>
public static class HouseAdaptationUtility
{
    const string CleaningMarkerID = "furniture_marker_cleaning";

    /// <summary>Returns the HouseAdaptationSpec of home's MapPlan, or null if none is configured.</summary>
    public static HouseAdaptationSpec GetSpec(Manageable home)
    {
        if (home == null) return null;
        string planID = !string.IsNullOrEmpty(home.mapPlanID) ? home.mapPlanID : home.ID;
        if (string.IsNullOrEmpty(planID)) return null;
        var plan = scr_System_Serializer.current?.GetByNameOrID_MapPlan(planID);
        return plan?.houseAdaptation;
    }

    /// <summary>True when room currently holds at least one prisoner on a cell bed in home.</summary>
    public static bool RoomHasHeldPrisoner(Manageable home, Room_Instance room)
    {
        if (home == null || room == null || room.Furnitures == null) return false;
        for (int i = 0; i < room.Furnitures.Count; i++)
        {
            var job = room.Furnitures[i]?.JobGiver;
            if (job != null && home.IsCellBed(room.RefID, job.RefID)) return true;
        }
        return false;
    }

    /// <summary>
    /// Adapts home to its current household according to its MapPlan.houseAdaptation spec.
    /// </summary>
    public static void AdaptHouse(Manageable home)
    {
        var spec = GetSpec(home);
        if (spec == null) return;

        var claimedRoomRefs = ApplyMemberRules(home, spec);
        AdaptSpareRooms(home, spec, claimedRoomRefs);
    }

    static bool MatchesRule(HouseMemberFurnitureRule rule, string memberTypeID, List<string> actorTags)
    {
        if (rule == null || rule.furnitureIDs == null || rule.furnitureIDs.Count == 0) return false;
        if (rule.memberTypeIDs != null && rule.memberTypeIDs.Count > 0)
        {
            if (string.IsNullOrEmpty(memberTypeID) || !rule.memberTypeIDs.Contains(memberTypeID))
                return false;
        }
        if (rule.actorTags_any != null && rule.actorTags_any.Count > 0)
        {
            if (actorTags == null || !Utility.ListContainsLoose(actorTags, rule.actorTags_any))
                return false;
        }
        if (rule.actorTags_all != null && rule.actorTags_all.Count > 0)
        {
            if (actorTags == null || !Utility.ListContainsStrict(actorTags, rule.actorTags_all))
                return false;
        }
        if (rule.excludeActorTags != null && rule.excludeActorTags.Count > 0)
        {
            if (actorTags != null && Utility.ListContainsLoose(actorTags, rule.excludeActorTags))
                return false;
        }
        return true;
    }

    static Room_Instance FindRoomByID(Manageable home, string roomBaseID)
    {
        if (home == null || string.IsNullOrEmpty(roomBaseID)) return null;
        foreach (var room in home.ManagedRooms.Values)
            if (room != null && room.Base != null && room.Base.ID == roomBaseID) return room;
        return null;
    }

    static Room_Instance ResolveTargetRoom(Manageable home, HouseMemberFurnitureRule rule, HashSet<int> claimedRoomRefs, out bool pickedSpareRoom)
    {
        pickedSpareRoom = false;
        if (!string.IsNullOrEmpty(rule.roomID))
            return FindRoomByID(home, rule.roomID);

        // No explicit roomID: pick lowest-priority spare bedroom first
        var freeRooms = ResidenceUtility.OrderFreePrivateRooms(home);
        for (int i = freeRooms.Count - 1; i >= 0; i--)
        {
            var r = freeRooms[i];
            if (r == null || claimedRoomRefs.Contains(r.RefID)) continue;
            pickedSpareRoom = true;
            return r;
        }

        if (rule.fallbackRoomIDs != null)
        {
            for (int i = 0; i < rule.fallbackRoomIDs.Count; i++)
            {
                var r = FindRoomByID(home, rule.fallbackRoomIDs[i]);
                if (r != null) return r;
            }
        }
        return null;
    }

    static int CountRoomBedCapacity(Room_Instance room, string bedType)
    {
        if (room == null || room.Furnitures == null) return 0;
        int cap = 0;
        for (int i = 0; i < room.Furnitures.Count; i++)
        {
            var f = room.Furnitures[i];
            if (f?.FurnitureBase == null || f.FurnitureBase.BedTypeID != bedType) continue;
            if (f.JobGiver is Job_Furniture jf && jf.AssignsOwnership) cap += jf.Capacity > 0 ? jf.Capacity : 1;
            else cap += f.FurnitureBase.furnitureSize >= 1f ? Mathf.FloorToInt(f.FurnitureBase.furnitureSize) : 1;
        }
        return cap;
    }

    static bool HasEnoughCapacity(Manageable home, Room_Instance targetRoom, Character_Trainable member, List<Character_Trainable> allMembers)
    {
        string bedType = BedPreferenceUtility.GetEffectiveType(member, home);
        int currentCap = CountRoomBedCapacity(targetRoom, bedType);

        int needed = 0;
        if (targetRoom.isRoomPrivate && bedType == BedPreferenceUtility.HumanType)
        {
            var owners = home.RoomOwners(targetRoom.RefID);
            if (owners != null)
            {
                for (int i = 0; i < owners.Count; i++)
                {
                    var o = scr_System_CampaignManager.current?.FindInstanceByID(owners[i]);
                    if (o != null && BedPreferenceUtility.GetEffectiveType(o, home) == bedType)
                        needed++;
                }
            }
        }
        else
        {
            for (int i = 0; i < allMembers.Count; i++)
            {
                var m = allMembers[i];
                if (m != null && BedPreferenceUtility.GetEffectiveType(m, home) == bedType)
                    needed++;
            }
        }

        return currentCap >= needed;
    }

    static HashSet<int> ApplyMemberRules(Manageable home, HouseAdaptationSpec spec)
    {
        var claimedRoomRefs = new HashSet<int>();
        if (spec.memberRules == null || spec.memberRules.Count == 0) return claimedRoomRefs;

        var members = home.ManagedChara;
        if (members == null || members.Count == 0) return claimedRoomRefs;

        var pendingAssignments = new List<(Character_Trainable member, Room_Instance room, List<FurnitureInstance> added)>();
        var actorTags = new List<string>();

        for (int m = 0; m < members.Count; m++)
        {
            var c = members[m];
            if (c == null) continue;

            var mt = home.GetMemberType(c);
            string mtID = mt?.ID ?? "";
            bool isPrisoner = mt?.isPrisoner == true;
            actorTags.Clear();
            UtilityEX.GetActorTag(ref actorTags, c);

            for (int r = 0; r < spec.memberRules.Count; r++)
            {
                var rule = spec.memberRules[r];
                if (!MatchesRule(rule, mtID, actorTags)) continue;

                // Prisoners who already have an assigned cell don't need another spot
                if (isPrisoner && home.TryGetCell(c.RefID, out _)) continue;

                var targetRoom = ResolveTargetRoom(home, rule, claimedRoomRefs, out bool pickedSpare);
                if (targetRoom == null) continue;

                if (rule.onlyWhenFull && HasEnoughCapacity(home, targetRoom, c, members))
                    continue;

                if (pickedSpare)
                {
                    if (rule.clearSpareRoom) ClearRoomFurniture(targetRoom);
                    if (!string.IsNullOrEmpty(rule.spareRoomDisplayName))
                        targetRoom.SetDisplayNameOverwrite(rule.spareRoomDisplayName);
                }

                FurnitureInstance toRemove = null;
                if (!string.IsNullOrEmpty(rule.replaceFurnitureID) && targetRoom.Furnitures != null)
                {
                    for (int f = 0; f < targetRoom.Furnitures.Count; f++)
                    {
                        if (targetRoom.Furnitures[f]?.FurnitureBase?.ID == rule.replaceFurnitureID)
                        {
                            toRemove = targetRoom.Furnitures[f];
                            break;
                        }
                    }
                    if (toRemove == null) continue;
                }

                // Add replacement/new furniture before removing replaced furniture so room ownership stays intact
                var addedList = new List<FurnitureInstance>(rule.furnitureIDs.Count);
                for (int i = 0; i < rule.furnitureIDs.Count; i++)
                {
                    string fid = rule.furnitureIDs[i];
                    if (string.IsNullOrEmpty(fid)) continue;
                    var inst = targetRoom.AddFurniture(fid);
                    if (inst != null) addedList.Add(inst);
                }

                if (toRemove != null && addedList.Count > 0)
                    targetRoom.RemoveFurniture(toRemove);

                if (pickedSpare)
                    claimedRoomRefs.Add(targetRoom.RefID);

                pendingAssignments.Add((c, targetRoom, addedList));
            }
        }

        // Assign rooms/cells for members whose rules placed furniture
        for (int i = 0; i < pendingAssignments.Count; i++)
        {
            var (c, targetRoom, added) = pendingAssignments[i];
            if (home.GetMemberType(c)?.isPrisoner == true)
            {
                if (!home.TryGetCell(c.RefID, out _))
                {
                    for (int a = 0; a < added.Count; a++)
                    {
                        var job = added[a]?.JobGiver;
                        if (job != null && Manageable.IsPrisonBed(job) && home.AssignCell(c, job))
                            break;
                    }
                }
            }
            else if (targetRoom.isRoomPrivate)
            {
                var owners = home.RoomOwners(targetRoom.RefID);
                if (owners == null || !owners.Contains(c.RefID))
                    home.AddRoomOwnership(c.RefID, targetRoom.RefID);
            }

            MoveMemberIfUnplaced(home, c, targetRoom);
        }

        return claimedRoomRefs;
    }

    static void MoveMemberIfUnplaced(Manageable home, Character_Trainable c, Room_Instance targetRoom)
    {
        if (home == null || c == null || targetRoom == null) return;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return;
        var cur = campaign.Map.FindRoomByChara(c.RefID);
        if (cur == targetRoom) return;
        if (cur == null || cur == campaign.debugRoom || cur == home.MainExit || !home.ManagedRooms.ContainsKey(cur.RefID))
            campaign.MoveCharacterTo(c, targetRoom, true);
    }

    static void AdaptSpareRooms(Manageable home, HouseAdaptationSpec spec, HashSet<int> excludeRoomRefs)
    {
        if (spec.spareRoomPresets == null || spec.spareRoomPresets.Count == 0) return;
        var mapPlans = scr_System_Serializer.current?.MasterList?.MapPlans;
        if (mapPlans == null) return;

        // Process spare bedrooms in reverse priority order (lowest-priority bedrooms first, matching roomPriorityOrder)
        var orderedFree = ResidenceUtility.OrderFreePrivateRooms(home);
        var spareRooms = new List<Room_Instance>(orderedFree.Count);
        for (int i = orderedFree.Count - 1; i >= 0; i--)
        {
            var room = orderedFree[i];
            if (room == null) continue;
            if (excludeRoomRefs != null && excludeRoomRefs.Contains(room.RefID)) continue;
            spareRooms.Add(room);
        }
        if (spareRooms.Count == 0) return;

        var rolledCounts = new Dictionary<string, int>();
        var candidates = new List<(HouseRoomPreset preset, float weight)>();

        for (int r = 0; r < spareRooms.Count; r++)
        {
            var preset = PickSpareRoomPreset(spec.spareRoomPresets, mapPlans, rolledCounts, candidates, respectMax: true)
                ?? PickSpareRoomPreset(spec.spareRoomPresets, mapPlans, rolledCounts, candidates, respectMax: false);
            if (preset == null) break;

            ApplyRoomPreset(spareRooms[r], preset);
            rolledCounts.TryGetValue(preset.ID, out int cur);
            rolledCounts[preset.ID] = cur + 1;
        }
    }

    static HouseRoomPreset PickSpareRoomPreset(
        List<HouseSpareRoomEntry> entries,
        Index_MapPlan mapPlans,
        Dictionary<string, int> rolledCounts,
        List<(HouseRoomPreset preset, float weight)> candidates,
        bool respectMax)
    {
        candidates.Clear();
        float total = 0f;
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry == null || string.IsNullOrEmpty(entry.presetID) || entry.weight <= 0f) continue;
            var preset = mapPlans.GetByID_HouseRoomPreset(entry.presetID);
            if (preset == null) continue;
            if (respectMax && preset.maxPerHouse > 0
                && rolledCounts.TryGetValue(preset.ID, out int count) && count >= preset.maxPerHouse)
                continue;
            candidates.Add((preset, entry.weight));
            total += entry.weight;
        }
        if (candidates.Count == 0 || total <= 0f) return null;

        float roll = Random.Range(0f, total);
        for (int i = 0; i < candidates.Count; i++)
        {
            roll -= candidates[i].weight;
            if (roll < 0f) return candidates[i].preset;
        }
        return candidates[candidates.Count - 1].preset;
    }

    static void ClearRoomFurniture(Room_Instance room)
    {
        if (room == null || room.Furnitures == null) return;
        for (int i = room.Furnitures.Count - 1; i >= 0; i--)
        {
            var f = room.Furnitures[i];
            if (f == null || f.FurnitureBase?.ID == CleaningMarkerID) continue;
            room.RemoveFurniture(f);
        }
    }

    static void ApplyRoomPreset(Room_Instance room, HouseRoomPreset preset)
    {
        if (room == null || preset == null) return;
        if (preset.clearExistingFurniture)
            ClearRoomFurniture(room);

        if (!string.IsNullOrEmpty(preset.displayNameOverwrite))
            room.SetDisplayNameOverwrite(preset.displayNameOverwrite);
        if (!string.IsNullOrEmpty(preset.roomImageOverride))
            room.roomImageOverride = preset.roomImageOverride;

        if (preset.furnitureIDs != null)
        {
            for (int i = 0; i < preset.furnitureIDs.Count; i++)
            {
                string fid = preset.furnitureIDs[i];
                if (!string.IsNullOrEmpty(fid))
                    room.AddFurniture(fid);
            }
        }
    }
}
