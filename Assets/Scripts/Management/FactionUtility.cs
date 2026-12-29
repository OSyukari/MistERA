using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using QuikGraph;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class PathingRoomFilter
{
    /// <summary>
    /// if true, will verify against blacklist and skip if match
    /// </summary>
    public bool checkBlacklist = true;

    /// <summary>
    /// if true, skip private rooms
    /// </summary>
    public bool skipPrivateRoom = false;

    public bool searchJobList = true;
    public bool searchNonJobList = true;

    public string matchCOMID = "";
    public string matchCOMTag = "";

    /// <summary>
    /// If true, furniture inside a prison room (Room_Instance.isRoomPrison) is excluded from this
    /// search, regardless of the searching character's own status. Default false - prison rooms are
    /// searched like any other room unless a node opts into excluding them. This replaces the old
    /// blanket c.isImprisoned/isRoomPrison check that used to live inside
    /// FactionUtility.TryFindValidNonJobInstances - that check confined every Prisoner-status character
    /// to prison-only furniture for every search, even ones that shouldn't be restricted at all.
    /// </summary>
    public bool excludePrisonRooms = false;

    /// <summary>
    /// If true, furniture inside a room whose GenderPreference is the opposite sex of the searching
    /// character (Room_Instance.IsOppositeSex) is excluded. Default false - opt-in per query
    /// (e.g. restroom / redress), so work searches like cleaning are unaffected.
    /// </summary>
    public bool respectRoomGender = false;

}

public enum PathfindHeuristic
{
    custom,
    closest,
    random,
    ownership_Strict,   // only allow in owned room
    ownership_Medium    // allow in unowned with preference to owned
}


public static class FactionUtility
{
    // -- well-known base MemberType IDs, matching Data/MemberDefs/memberTypes.json -- //
    public const string MemberTypeID_Manager = "membertype_manager";
    public const string MemberTypeID_Member = "membertype_member";
    public const string MemberTypeID_Hidden = "membertype_hidden";
    public const string MemberTypeID_Visitor = "membertype_visitor";
    public const string MemberTypeID_Prisoner = "membertype_prisoner";
    public const string MemberTypeID_None = "membertype_none";


    static Manageable.HourlySchedule _Job_PartyGathering = null;

    public static Manageable.HourlySchedule Job_PartyGathering
    {
        get
        {
            if (_Job_PartyGathering == null)
            {
                _Job_PartyGathering = new Manageable.HourlySchedule("job_party_gathering");
                _Job_PartyGathering.AllowOverride = false;
            }
            return _Job_PartyGathering;
        }
    }

    public static List<string> GetObligationReport(Manageable m, out bool obligationsError)
    {
        List<string> obligationReportBlocks = new List<string>();

        List<string> resolvedLines = new List<string>();
        foreach (PaymentCadence cadence in Enum.GetValues(typeof(PaymentCadence)))
        {
            resolvedLines.AddRange(m.TradeManager.GetResolvedSummary(cadence));
        }
        // Sales' own daily activity (PrintDailyActivity) isn't a cadence resolution - a product can sell
        // every day while its Obligation_Sales only resolves once a month - so it's queried directly here
        // instead of through GetResolvedSummary, which only ever reflects actual resolutions.
        foreach (var salesObligation in m.TradeManager.Obligations.OfType<Obligation_Sales>())
        {
            var line = salesObligation.PrintDailyActivity(m);
            if (!string.IsNullOrEmpty(line)) resolvedLines.Add(line);
        }
        if (resolvedLines.Count > 0) obligationReportBlocks.Add(LocalizeDictionary.QueryThenParse("obligation_report_header_resolved") + "\n" + String.Join("\n", resolvedLines));

        obligationsError = m.TradeManager.HasFailedResolvedObligations;

        foreach (PaymentCadence cadence in Enum.GetValues(typeof(PaymentCadence)))
        {
            // amount due/incoming is queried live (not read from the report above) so it stays accurate
            // between resolutions - e.g. a daily-cadence salary accrues every work hour, long before
            // ResolveDue actually charges it once a day, so a value baked in at the last resolution would
            // go stale the moment a new hour is worked. GetDueSummary covers what m itself owes others;
            // GetIncomingDueSummary covers what others (e.g. a work faction paying m's dispatched workers)
            // owe m, which lives on their TradeManager, not m's own Obligations.
            var dueLines = String.Join("\n", m.TradeManager.GetDueSummary(cadence).Concat(m.TradeManager.GetIncomingDueSummary(cadence)));

            // skip cadences with nothing due at all - otherwise joining below inserts a "\n\n" for every
            // empty cadence too, piling up as several blank lines between the sections that do have content.
            if (dueLines.Length == 0) continue;

            // Daily has no "days until" countdown (it's always due by EOD, today); every other cadence
            // gets a live countdown to its next actual resolution day (never 0 - see
            // PaymentCadenceUtility.DaysUntilNextResolution).
            string headerKey = "obligation_report_header_" + cadence.ToString().ToLowerInvariant();
            string header = LocalizeDictionary.QueryThenParse(headerKey);
            if (cadence != PaymentCadence.Daily)
            {
                int daysRemaining = PaymentCadenceUtility.DaysUntilNextResolution(cadence, scr_System_Time.current.getCurrentTime());
                header = header.Replace("$days$", daysRemaining.ToString());
            }

            obligationReportBlocks.Add(header + "\n" + dueLines);
        }
        return obligationReportBlocks;
    }



    /// <summary>
    /// True if c is rostered in a party whose expedition is queued/gathering and whose fixed
    /// gathering hour is `hour`. Ignores daysLookahead - status stays queued and re-checks
    /// startHour every day until it fires, so any occurrence of that hour counts as committed.
    /// </summary>
    public static bool TryGetPartyGatheringOverride(Character_Trainable c, int hour, out Manageable.HourlySchedule schedule)
    {
        schedule = null;
        foreach (var partyref in c.FactionManager.TrackedPartyRef)
        {
            var job = scr_System_CampaignManager.current.FindJobInstanceByID(partyref) as Job_Expedition;
            if (job == null) continue;
            if (job.status != Job_Expedition.ExpeditionStatus.queued && job.status != Job_Expedition.ExpeditionStatus.gathering) continue;
            if (job.status == Job_Expedition.ExpeditionStatus.queued && job.startHour != hour) continue;
            schedule = Job_PartyGathering;
            return true;
        }
        return false;
    }

    /// <summary>
    /// True if hour falls within the planned [startHour, startHour + FinalDuration) window of any queued/gathering
    /// player expedition this character is rostered in. Used by Character_Factions.BuildFreeRun so PlaceSleep never
    /// places sleep inside a multi-hour expedition window (while leaving 24h+ overnight expeditions to camp sleep).
    /// </summary>
    public static bool IsHourBlockedByQueuedExpedition(Character_Trainable c, int hour)
    {
        var tracked = c?.FactionManager?.TrackedPartyRef;
        if (tracked == null || tracked.Count == 0) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;

        for (int i = 0; i < tracked.Count; i++)
        {
            var job = campaign.FindJobInstanceByID(tracked[i]) as Job_Expedition;
            if (job == null || job.Expedition == null) continue;
            if (job.status != Job_Expedition.ExpeditionStatus.queued && job.status != Job_Expedition.ExpeditionStatus.gathering) continue;
            var party = job.FactionOwner_Party;
            if (party == null || !party.isPlayerFaction) continue;
            int start = job.startHour >= 0 ? job.startHour : party.FinalStartHour;
            int dur = party.FinalDuration;
            if (dur <= 0 || dur >= 24) dur = 1;
            if (((hour - start) % 24 + 24) % 24 < dur) return true;
        }
        return false;
    }

    /// <summary>
    /// Static fallback MemberType accessors, for use when a specific faction hasn't defined its own
    /// version of a status (a faction's own MemberType list, once that exists, should be checked first).
    /// Not cached, mirrors the existing Relationship_* getter pattern on Manageable (e.g.
    /// Relationship_Prisoner) so a MasterList reload during play/editor use is always reflected.
    /// </summary>
    public static MemberType MemberType_Manager { get { return scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(MemberTypeID_Manager); } }
    public static MemberType MemberType_Member { get { return scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(MemberTypeID_Member); } }
    public static MemberType MemberType_Hidden { get { return scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(MemberTypeID_Hidden); } }
    public static MemberType MemberType_Visitor { get { return scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(MemberTypeID_Visitor); } }
    public static MemberType MemberType_Rescued { get { return scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(MemberTypeID_Visitor); } }
    public static MemberType MemberType_Prisoner { get { return scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(MemberTypeID_Prisoner); } }
    public static MemberType MemberType_None { get { return scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(MemberTypeID_None); } }

    public static bool TryGetMemberType(string id, out MemberType type)
    {
        type = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(id);
        return type != null;
    }
    public static MemberType GetMemberType(string id)
    {
        var type = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(id);
        return type != null ? type : MemberType_None;
    }


    public static void ParseMaintenanceCost(List<string> populate, Dictionary<string, List<int>> list)
    {
        foreach (KeyValuePair<string, List<int>> kvp in list)
        {
            string s = kvp.Key;
            string ss = LocalizeDictionary.QueryThenParse("tag_" + s);
            int initial = 0;
            int plus = 0;
            int total = 0;

            bool first = true;
            bool second = true;
            foreach (var i in kvp.Value)
            {
                if (first)
                {   // current count
                    first = false;
                    initial = i;
                }
                else if (second)
                {   // population maintenance cost
                    second = false;
                }
                else
                {   // others
                    plus += i;
                }
                total += i;
                //if (i != 0) val += i.ToString("+0;-#");
            }

            if (total < 0)
            {
                populate.Add(ss + " " + "<color=" + scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Hex + ">" + initial.ToString() + plus.ToString("+0;-#") + "</color>");
            }
            else
            {
                populate.Add(ss + " " + initial.ToString() + plus.ToString("+0;-#"));
            }

        }
    }


    public static Func<Job_Furniture, Character_Trainable, Dictionary<int, float>, float> GetHeuristic(PathfindHeuristic heuristic)
    {
        switch (heuristic)
        {
            case PathfindHeuristic.closest: return Heuristic_Distance;
            case PathfindHeuristic.ownership_Strict: return Heuristic_Ownership_Strict;
            case PathfindHeuristic.ownership_Medium: return Heuristic_Ownership_Medium;
            default: return Heuristic_Random;
        }
    }


    public static PathingRoomFilter JobFilter_Sleep = new PathingRoomFilter()
    {
        skipPrivateRoom = false,
        matchCOMID = "com_furniture_sleep",
        checkBlacklist = false,
        searchJobList = false,
        searchNonJobList = true
    };
    /// <summary> c is an owner of the bed itself (room owner matched to it, or a prisoner held on it) </summary>
    public static bool IsOwnBed(Job_Furniture j, Character_Trainable c)
    {
        return j != null && j.AssignsOwnership && j.IsOwner(c.RefID);
    }

    public static float Heuristic_Ownership_Strict(Job_Furniture j, Character_Trainable c, Dictionary<int, float> cache)
    {
        if (cache.TryGetValue(j.RefID, out float cached))
            return cached;

        var room = j.ParentRoom;
        var owners = room.FactionOwner?.RoomOwners(room.RefID) ?? new List<int>();

        float d;
        // a prisoner owns their cell bed, not its room (Docs/Prison/Plan_PrisonRework.md §3)
        if (owners.Contains(c.RefID) || IsOwnBed(j, c)) d = 4f;
        else return 0f;

        float result = -d;
        cache[j.RefID] = result;
        return result;
    }

    public static float Heuristic_Ownership_Medium(Job_Furniture j, Character_Trainable c, Dictionary<int, float> cache)
    {
        if (cache.TryGetValue(j.RefID, out float cached))
            return cached;

        var room = j.ParentRoom;
        var owners = room.FactionOwner?.RoomOwners(room.RefID) ?? new List<int>();

        float d;
        if (owners.Contains(c.RefID) || IsOwnBed(j, c)) d = 4f;
        else if (owners.Count == 0) d = 2f;
        else return 0f;

        float result = -d;
        cache[j.RefID] = result;
        return result;
    }

    public static bool isFactionHostile(I_IsJobGiver a, I_IsJobGiver b)
    {
        Manageable finalA = a is Manageable ? a as Manageable : (a is Manageable_Party ? (a as Manageable_Party).OwnerFaction : null);
        Manageable finalB = b is Manageable ? b as Manageable : (b is Manageable_Party ? (b as Manageable_Party).OwnerFaction : null);

        if (finalA == null || finalB == null) return false;
        if (finalA.ID == finalB.ID) return false;
        if (finalA.ID == "AlwaysHostile" || finalB.ID == "AlwaysHostile") return true;
        return false;

    }
    public static bool isFactionFriendly(I_IsJobGiver a, I_IsJobGiver b)
    {
        Manageable finalA = a is Manageable ? a as Manageable : (a is Manageable_Party ? (a as Manageable_Party).OwnerFaction : null);
        Manageable finalB = b is Manageable ? b as Manageable : (b is Manageable_Party ? (b as Manageable_Party).OwnerFaction : null);

        if (finalA == null || finalB == null) return false;
        return finalA.ID == finalB.ID;
    }

    public static void SendImprisonEvent(Manageable faction, Character_Trainable c)
    {
        //Debug.Log($"{c.CallName} is being captured!");
        var ev = new EventInstance(c, "OnCharaImprison", "");
        ev.displayOverride = faction.FactionOwnerRoot.isPlayerFaction || c.DisplayCharaEvent;
        ev.AppendStrings.Add("factionName", new List<string>() { faction.FactionOwnerRoot.FactionDisplayName });
        // a new prisoner of the player's faction: the player picks what to do with them (Docs/Prison/Plan_PrisonRework.md §5.3a)
        if (faction.FactionOwnerRoot.isPlayerFaction) PrisonUtility.InsertCaptiveOptions(ev, faction, null, c);
        scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
    }
    public static void SendImprisonEvent(Manageable_Party faction, Character_Trainable c)
    {
        //Debug.Log($"{c.CallName} is being captured!");
        var ev = new EventInstance(c, "OnCharaImprison", "");
        ev.Targets.Add("party", new List<Character_Trainable>( faction.Job.Actors));
        ev.displayOverride = faction.FactionOwnerRoot.isPlayerFaction || c.DisplayCharaEvent;
        ev.AppendStrings.Add("partyName", new List<string>() { faction.FactionDisplayName });
        ev.AppendStrings.Add("factionName", new List<string>() { faction.FactionOwnerRoot.FactionDisplayName });
        // a capture is only a notification: the player chooses when the party hands the captive over to the faction
        // (Manageable_Party.ExpeditionEnd - Docs/Prison/Plan_PrisonRework.md §5.3a)
        scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
    }

    public static bool TryFindValidNonJobInstances(Dictionary<COM, List<Job_Furniture>> jobs, Dictionary<int, List<int>> managedRoomRefs, out List<Job_Furniture> list, Character_Trainable c, string comID = "", string comTag = "", bool checkBlacklist = true)
    {
        list = new List<Job_Furniture>();

        foreach (var key in jobs.Keys)
        {
            //Debug.Log("TryFindValidNonJobInstances checking nonjobpost [" + key.ID + "] with [" + nonjobPosts[key].Count +"] entries");
            if (comID != "" && key.ID != comID) continue;
            if (comTag != "" && !key.comTags.Contains(comTag)) continue;

            foreach (var post in jobs[key])
            {
                if (post.ParentRoom.Base?.requireHomeMembership == true && !post.ParentRoom.CanBeAccessedBy(c)) continue;
                if (post.ParentRoom.ActivityState != RoomActivityState.AlwaysActive && post.ParentRoom.FactionOwner is Manageable)
                {
                    var faction = post.ParentRoom.FactionOwner as Manageable;
                    var hour = scr_System_Time.current.getCurrentTime().Hour;
                    var isactive = faction != null && faction.IsActiveHour(hour) ? true : false;
                    if (faction == null) { }
                    else if (post.ParentRoom.ActivityState == RoomActivityState.DayOnly && isactive)
                    {

                    }
                    else if (post.ParentRoom.ActivityState == RoomActivityState.NightOnly && !isactive) { }
                    else
                    {
                       // if (scr_System_CentralControl.current.LogPrefs.DLog_Update) Debug.Log($"{c.FirstName}: find com {comID}, job {post.DisplayName} in room {post.ParentRoom.DisplayName} skipped due to activehours setting mismatch");
                        continue;
                    }
                }
                if (checkBlacklist && c.Memory.MatchBlacklist(post.ParentRoom.RefID, post.allusableCOMs))
                {
                   // if (post.ParentRoom.RefID == prisonRefID) Debug.LogError("Error jail job blacklisted");
                    //if (scr_System_CentralControl.current.LogPrefs.DLog_Update) Debug.Log($"{c.FirstName}: find com {comID}, job {post.DisplayName} in room {post.ParentRoom.DisplayName} skipped due to blacklist match");
                    continue;
                }
                else if (!post.ValidateActor(c, key))
                {
                   // if (post.ParentRoom.RefID == prisonRefID) Debug.LogError($"Error {c.CallName} jail job ValidateActor Fail on {post.DisplayName} {String.Join("|", post.allusableCOMStrings)}");
                    continue;
                }
                else if (!AllowsPrivateRoom(post.ParentRoom, c)) continue;
                else if (c.isRestrained && c.Jail.ownerJob != post)
                {
                    //if (post.ParentRoom.RefID == prisonRefID) Debug.LogError("Error jail job prisonRefID != post.ParentRoom.RefID Fail");
                    continue;
                }

                list.Add(post);
            
            }
        }

        //list = jobPosts[targetCOM];
        //Debug.Log("FindValidJobInstances for comID[" + comID + "] has COM[" + comID + "] existProductionOrder [" + ExistsProductionOrderWith(targetCOM) + "] with [" + jobPosts[targetCOM].Count+ "] instances ");
        return list.Count > 0;
    }


    /// <summary>
    /// The private-room rule of the autonomous furniture searches: someone else's private room (owned, c not among
    /// the owners) is no place for c to use furniture in - unless c is in that room right now, or is a guest of the
    /// room visit held there (RecreationUtility.IsActivityGuestIn - user-approved exception). Unowned rooms,
    /// c's own rooms and non-private rooms always pass.
    /// </summary>
    public static bool AllowsPrivateRoom(Room_Instance room, Character_Trainable c)
    {
        if (room == null || c == null) return false;
        if (!room.isRoomPrivate) return true;
        var owners = room.FactionOwner?.RoomOwners(room.RefID);
        if (owners == null || owners.Count == 0 || owners.Contains(c.RefID)) return true;
        return scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID) == room || RecreationUtility.IsActivityGuestIn(c, room);
    }

    /// <summary>
    /// Room ActivityState check for a furniture post (DayOnly rooms only during their faction's active hours,
    /// NightOnly only outside them) - same rule TryFindValidJobInstances/TryFindValidNonJobInstances apply inline.
    /// </summary>
    public static bool IsPostRoomActiveNow(Job_Furniture post)
    {
        var room = post.ParentRoom;
        if (room == null || room.ActivityState == RoomActivityState.AlwaysActive) return true;
        var faction = room.FactionOwner as Manageable;
        if (faction == null) return true;
        bool isactive = faction.IsActiveHour(scr_System_Time.current.getCurrentTime().Hour);
        if (room.ActivityState == RoomActivityState.DayOnly) return isactive;
        if (room.ActivityState == RoomActivityState.NightOnly) return !isactive;
        return false;
    }

    public static PathingRoomFilter JobFilter = new PathingRoomFilter()
    {
        checkBlacklist = true,
        searchJobList = true,
        searchNonJobList = false

    };

    public static bool TryFindValidJobInstances(Dictionary<COM, List<Job_Furniture>> jobs, out List<Job_Furniture> list, Dictionary<int, List<int>> managedRoomRefs, Character_Trainable c, Manageable.HourlySchedule schedule, bool checkBlacklist)
    {
        var rnd = schedule.getRandCOM;
        if (rnd == null)
        {
            list = new List<Job_Furniture>();
            return false;
        }
        else return TryFindValidJobInstances(jobs, out list, managedRoomRefs, c, rnd.ID, checkBlacklist);
    }
    public static bool TryFindValidJobInstances(Dictionary<COM, List<Job_Furniture>> jobs, out List<Job_Furniture> list, Dictionary<int, List<int>> managedRoomRefs, Character_Trainable c, string comID, bool checkBlacklist)
    {
        COM targetCOM = null;
        list = new List<Job_Furniture>();
        var list2 = new List<Job_Furniture>();
        if (comID == "") return false;
        foreach (COM com in jobs.Keys)
        { 
            if (com.ID == comID) 
            {
                targetCOM = com;
                break;
            }
        }

        if (targetCOM == null) return false;
        //if (!ExistsProductionOrderWith(targetCOM)) return false;
        bool skipPrivate = false;
        var currentRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID);

        foreach (var post in jobs[targetCOM])
        {
            if (post.ParentRoom.Base?.requireHomeMembership == true && !post.ParentRoom.CanBeAccessedBy(c)) continue;
            if (post.ParentRoom.ActivityState != RoomActivityState.AlwaysActive && post.ParentRoom.FactionOwner is Manageable)
            {
                var faction = post.ParentRoom.FactionOwner as Manageable;
                var hour = scr_System_Time.current.getCurrentTime().Hour;
                var isactive = faction != null && faction.IsActiveHour(hour) ? true : false;
                if (faction == null) { }
                else if (post.ParentRoom.ActivityState == RoomActivityState.DayOnly && isactive)
                {

                }
                else if (post.ParentRoom.ActivityState == RoomActivityState.NightOnly && !isactive) { }
                else
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_Update) Debug.Log($"{c.FirstName}: find com {comID}, job {post.DisplayName} in room {post.ParentRoom.DisplayName} skipped due to activehours setting mismatch");
                    continue;
                }
            }

            if (!skipPrivate && !post.ParentRoom.isRoomPrivate) skipPrivate = true;
            //post.RefreshValidJobCOMs();
            if (checkBlacklist && c.Memory.MatchBlacklist(post.ParentRoom.RefID, post.allusableCOMs))
            {
                if (scr_System_CentralControl.current.LogPrefs.DLog_Update) Debug.Log($"{c.FirstName}: find com {comID}, job {post.DisplayName} in room {post.ParentRoom.DisplayName} skipped due to blacklist match");
                continue;
            }
            //else if (!targetCOM.allowInPrivateRoom && post.ParentRoom.isRoomPrivate) continue;
            //else if (post.ParentRoom.isRoomPrivate && managedRoomRefs != null && !managedRoomRefs[post.ParentRoom.RefID].Contains(c.RefID)) continue;
            else if (post.ValidateActor(c, targetCOM) && (!c.isRestrained || c.Jail.ownerJob == post)) 
            {
                if (!post.ParentRoom.isRoomPrivate || targetCOM.allowInPrivateRoom) list.Add(post);
                else if (!targetCOM.requiresPrivacy && post.ParentRoom == currentRoom) list.Add(post);
                else if (managedRoomRefs != null && !managedRoomRefs[post.ParentRoom.RefID].Contains(c.RefID)) list2.Add(post);
                else continue;
            }
        }
        if (list.Count < 1 && list2.Count > 0 && !skipPrivate) list = list2;
        //list = jobPosts[targetCOM];
        //Debug.Log("FindValidJobInstances for comID[" + comID + "] has COM[" + targetCOM.displayName + "] existProductionOrder [" + ExistsProductionOrderWith(targetCOM) + "] with [" + jobPosts[targetCOM].Count+ "] instances ");
        return list.Count > 0;
    }

    public static bool TryValidateAllInstances(ref List<Job_Furniture> list, Character_Trainable doer)
    {
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (!list[i].ValidateActor(doer)) list.RemoveAt(i);
        }
        return list.Count > 0;
    }

    public static bool TryValidateInstances(Job_Furniture list, Character_Trainable doer)
    {
        return list.ValidateActor(doer);
    }

    public static bool GetValidPaths(ref List<Job_Furniture> possibleJobs, Character_Trainable chara, ref string s, bool randInsteadofShortest = false)
    {
        string ss = "";

        List<int> rooms = new List<int>();
        foreach (var x in possibleJobs) rooms.Add(x.ParentRoom.RefID);
        SortedDictionary<int, Dictionary<int, IEnumerable<TaggedEdge<int, Door_Instance>>>> sortedList = scr_System_CampaignManager.current.Map.FilterValidPathsOptimized(chara, rooms, randInsteadofShortest);

        Dictionary<int, IEnumerable<TaggedEdge<int, Door_Instance>>> list = null;

        if (sortedList.Count < 1)
        {
            possibleJobs = new List<Job_Furniture>();
        }
        else if (!randInsteadofShortest)
        {
            list = sortedList.First().Value;
            possibleJobs = possibleJobs.FindAll(x => list.ContainsKey(x.ParentRoom.RefID));
        }
        else
        {
            var randIndex = Utility.GetRandomElement(sortedList.Keys.ToList());
            list = sortedList[randIndex];
            possibleJobs = possibleJobs.FindAll(x => list.ContainsKey(x.ParentRoom.RefID));
        }


        if (possibleJobs.Count > 0)
        {
            // just in case thing is not pathable
            var randJob = Utility.GetRandomElement(possibleJobs);
            IEnumerable<TaggedEdge<int, Door_Instance>> path = list[randJob.ParentRoom.RefID];
            if (path != null || scr_System_CampaignManager.current.Map.FindRoomByChara(chara.RefID).RefID == randJob.ParentRoom.RefID)
            {
                return true;
            }
            else
            {
                var a = scr_System_CampaignManager.current.Map.FindRoomByChara(chara.RefID);
                var b = randJob.ParentRoom;
                ss += " found no pathable job instances from [" + a.RefID + " " + a.DisplayName + "] to [" + b.RefID + " " + b.DisplayName + "]";
                if (s != null) s += ss;
                return false;
            }
        }
        else
        {
            ss += " possibleJobs.Count <= 0";
            if (s != null) s += ss;
            return false;
        }
    }

    /// <summary>Only the requested command/tag opts in, never a candidate's other capabilities.</summary>
    public static string GetPreferredBedTypeForQuery(Character_Trainable c, string comID, string tag = "")
    {
        if (!string.IsNullOrEmpty(comID))
        {
            if (comID == "com_furniture_sleep" || comID == "com_furniture_rest_required")
                return BedPreferenceUtility.GetEffectiveType(c);
            var com = scr_System_Serializer.current.MasterList.COMs.GetByID(comID);
            return com != null && com.comTags.Contains("rest") ? BedPreferenceUtility.GetEffectiveType(c) : null;
        }
        return tag == "rest" ? BedPreferenceUtility.GetEffectiveType(c) : null;
    }

    private struct HeuristicScore
    {
        public Job_Furniture Job;
        public int BedTier;
        public float Score;
        public int OriginalIndex;
    }

    private static readonly Stack<List<HeuristicScore>> heuristicScoresPool = new Stack<List<HeuristicScore>>();
    private static readonly Stack<Dictionary<int, float>> heuristicCachePool = new Stack<Dictionary<int, float>>();
    private static readonly IComparer<HeuristicScore> heuristicScoreComparer = Comparer<HeuristicScore>.Create(CompareHeuristicScores);

    private static int CompareHeuristicScores(HeuristicScore a, HeuristicScore b)
    {
        int comparison = a.BedTier.CompareTo(b.BedTier);
        if (comparison != 0) return comparison;
        comparison = a.Score.CompareTo(b.Score);
        return comparison != 0 ? comparison : a.OriginalIndex.CompareTo(b.OriginalIndex);
    }

    public static bool GetValidPathsWithHeuristic(ref List<Job_Furniture> possibleJobs, Character_Trainable chara, Func<Job_Furniture, Character_Trainable, Dictionary<int, float>, float> heuristic, int returnCount, ref string s, string preferredBedType = null)
    {
        if (possibleJobs.Count == 0)
        {
            if (s != null) s += " possibleJobs.Count <= 0";
            return false;
        }

        if (returnCount <= 0)
        {
            possibleJobs.Clear();
            if (s != null) s += " no jobs selected by heuristic";
            return false;
        }

        // Main-thread scratch is checked out until finally, keeping nested queries independent.
        var scores = heuristicScoresPool.Count > 0 ? heuristicScoresPool.Pop() : new List<HeuristicScore>();
        var cachedResult = heuristicCachePool.Count > 0 ? heuristicCachePool.Pop() : new Dictionary<int, float>();
        try
        {
            for (int i = 0; i < possibleJobs.Count; i++)
            {
                var job = possibleJobs[i];
                int bedTier = 0;
                if (preferredBedType != null)
                {
                    var bedType = job.ParentInstance?.FurnitureBase?.BedTypeID;
                    if (string.IsNullOrEmpty(bedType)) bedTier = 8;
                    else
                    {
                        // IsOwner performs the existing lazy ownership initialization before the local gate.
                        bool owned = job.IsOwner(chara.RefID);
                        if (!job.CanAutonomouslyUseBed(chara)) continue;
                        bool joinPartner = job.HasPermittedSleepPartner(chara);
                        bool occupiedUnowned = !owned && job.OccupantRefs.Count > 0 && !job.OccupantRefs.Contains(chara.RefID);
                        int rank = joinPartner ? 0 : (owned ? 1 : (occupiedUnowned ? 3 : 2));
                        bedTier = bedType == preferredBedType ? rank : rank + 4;
                    }
                }
                float value = heuristic(job, chara, cachedResult);
                // Distance already reports unreachable candidates with this sentinel; do not let a preferred tier hide reachable fallbacks.
                if (preferredBedType != null && (value == float.MaxValue || float.IsPositiveInfinity(value))) continue;
                var score = new HeuristicScore
                {
                    Job = job,
                    BedTier = bedTier,
                    Score = value,
                    OriginalIndex = i
                };
                // Nearly every behavior asks for one score tier. Retain its ties in one pass instead of sorting all candidates.
                if (returnCount == 1 && scores.Count > 0)
                {
                    int comparison = score.BedTier.CompareTo(scores[0].BedTier);
                    if (comparison == 0) comparison = score.Score.CompareTo(scores[0].Score);
                    if (comparison > 0) continue;
                    if (comparison < 0) scores.Clear();
                }
                scores.Add(score);
            }

            if (returnCount > 1) scores.Sort(heuristicScoreComparer);
            possibleJobs.Clear();
            int groups = 0;
            for (int i = 0; i < scores.Count; i++)
            {
                var score = scores[i];
                if (i == 0 || score.BedTier != scores[i - 1].BedTier || !score.Score.Equals(scores[i - 1].Score))
                {
                    if (groups >= returnCount) break;
                    groups++;
                }
                possibleJobs.Add(score.Job);
            }

            if (possibleJobs.Count > 0) return true;
            if (s != null) s += " no jobs selected by heuristic";
            return false;
        }
        finally
        {
            scores.Clear();
            cachedResult.Clear();
            if (heuristicScoresPool.Count < 4)
            {
                heuristicScoresPool.Push(scores);
                heuristicCachePool.Push(cachedResult);
            }
        }
    }

    public static float Heuristic_Random(Job_Furniture j, Character_Trainable c, Dictionary<int, float> cache)
    {
        return Utility.NextFloat();
    }

    public static float Heuristic_Distance(Job_Furniture j, Character_Trainable c, Dictionary<int, float> cache)
    {
        return GetTravelMinutesToRoom(c, j.ParentRoom, cache);
    }

    /// <summary>
    /// Travel time (in minutes/path-cost units) from the character's current room to the given room,
    /// via the in-map floor/door graph. Used by Heuristic_Distance to rank job-furniture candidates.
    /// </summary>
    public static float GetTravelMinutesToRoom(Character_Trainable c, Room_Instance room, Dictionary<int, float> cache = null)
    {
        int roomId = room.RefID;
        if (cache != null && cache.TryGetValue(roomId, out float cached))
            return cached;

        var map = scr_System_CampaignManager.current.Map;

        if (map.FindRoomByChara(c.RefID)?.RefID == roomId)
        {
            if (cache != null) cache[roomId] = 0f;
            return 0f;
        }

        var paths = map.FilterValidPathsOptimized(c, new List<int> { roomId }, false);
        float distance = float.MaxValue;
        foreach (var entry in paths) { distance = entry.Key; break; }
        if (cache != null) cache[roomId] = distance;
        return distance;
    }

    /// <summary>
    /// The player, characters managed by the player (home or temporary home is a player faction) and the player's family
    /// (same permanent home faction) - whose status notices are forced on screen wherever the player is (ovulation -
    /// ReproductionUtility.IsReproStatusVisibleToPlayer; new recreation bookings - RecreationUtility.DailyPlan).
    /// </summary>
    public static bool IsPlayerHousehold(Character_Trainable c)
    {
        if (c == null) return false;
        var player = scr_System_CampaignManager.current.Player;
        if (player == null) return false;
        if (c.RefID == player.RefID) return true;
        foreach (var f in c.FactionManager.HomeFactions) if (f != null && f.isPlayerFaction) return true;
        var playerHome = player.FactionManager.Faction_Home;
        return playerHome != null && c.FactionManager.Faction_Home == playerHome;
    }

    /// <summary>
    /// Travel-time buffer (minutes) added on top of the raw world-map travel time. Kept at 0 for now -
    /// a positive buffer caused NPCs to physically arrive a minute or more before the hour flips over,
    /// while currentJobFaction/currentHour (still the old hour) treats being at the destination as being
    /// at the "wrong" locale and rallies them back home, causing a back-and-forth. Revisit alongside a
    /// fix to that arrival-locale check before increasing this again.
    /// </summary>
    public const int NextHourTravelBuffer = 0;

    /// <summary>
    /// Decides whether it's time for a character to start heading toward next hour's scheduled
    /// activity - whatever it is, not just work - based on: next hour actually having something
    /// scheduled, that slot differing from the current hour's slot, the character not already being
    /// at that faction's locale, and the remaining minutes in the hour being within the travel time
    /// (world-map travel via Map.TryGetWorldMapTravelMinutes, or same-map / same-district path cost
    /// via Map.Findpath within the final SameMapEarlyDepartureCeiling minutes of the hour).
    /// Callers are responsible for the "don't interrupt if the current action is itself job-tagged (or
    /// otherwise non-interruptible)" half of the rule - this only answers "is next hour's destination
    /// worth leaving early for", not "is now a safe time to leave".
    /// <br/>The destination is next hour's schedule FACTION, not its commands: a command-less schedule (hospital
    /// visitor, board duty, a recreation booking driven by a behavior_job override) is still somewhere to be.
    /// </summary>
    /// <param name="extraLeadMinutes">something c would do first (e.g. a shower, TryFindShowerNode): true already when
    /// the minutes left this hour don't cover it plus the travel</param>
    public static bool ShouldTravelForNextHourSchedule(Character_Trainable c, I_IsJobGiver currentLocaleFaction, int currentHour, out Manageable nextFaction, out float travelMinutes, int extraLeadMinutes = 0)
    {
        nextFaction = null;
        travelMinutes = 0f;

        // held in a locked (MIA) party: her own schedule never takes her out - she sandboxes the party room
        if (c.FactionManager.isPartyLocked) return false;

        int nextHour = (currentHour + 1) % 24;
        int daysLookahead = (currentHour + 1) / 24;
        nextFaction = c.FactionManager.CurrentJobScheduleFaction(nextHour, daysLookahead);
        if (nextFaction == null || (I_IsJobGiver)nextFaction == currentLocaleFaction) return false;

        // same schedule carries into next hour - nothing to travel for. Same faction required too: every command-less
        // schedule looks alike (empty commands, empty jobID), so two of them at different factions are not "the same"
        var nextSchedule = c.GetJobPost(nextHour, daysLookahead);
        var currentSchedule = c.GetJobPost(currentHour);
        if (nextSchedule != null && currentSchedule != null
            && c.FactionManager.CurrentJobScheduleFaction(currentHour) == nextFaction
            && currentSchedule.jobID == nextSchedule.jobID
            && Utility.ListContainsLoose(currentSchedule.comIDs, nextSchedule.comIDs)
            && Utility.ListContainsLoose(nextSchedule.comIDs, currentSchedule.comIDs))
        {
            return false;
        }

        int minutesLeftInHour = 60 - scr_System_Time.current.getCurrentTime().Minute;
        var map = scr_System_CampaignManager.current.Map;
        var charaRoom = map.FindRoomByChara(c.RefID);
        var fromRoot = charaRoom == null || charaRoom.FactionOwner == null ? null : charaRoom.FactionOwner.FactionOwnerRoot;
        var toRoot = nextFaction.FactionOwnerRoot;
        if (fromRoot == null || toRoot == null) return false;
        if (!map.TryGetWorldMapTravelMinutes(fromRoot, toRoot, out travelMinutes, out var worldID))
        {
            // Same-map / same-district hop (shared world door, e.g. two houses in the same residential district
            // or two venues on the same street): still takes real walking minutes. Gate the pathfind on a short
            // lead ceiling so we don't pathfind early in the hour, then measure the actual path cost to the
            // upcoming Job_Activity gather room (when one exists) or nextFaction.MainExit.
            const int SameMapEarlyDepartureCeiling = 15;
            if (minutesLeftInHour > SameMapEarlyDepartureCeiling + NextHourTravelBuffer + extraLeadMinutes) return false;
            var upcoming = c.FactionManager.GetUpcomingBooking();
            var earlyJob = upcoming != null && upcoming.Faction == nextFaction
                ? TryFindScheduledJobNode.FindEarlyActivityJob(c.FactionManager, upcoming) : null;
            var targetRoom = earlyJob?.ParentRoom ?? nextFaction.MainExit;
            if (targetRoom == null) return false;
            var path = map.Findpath(c.RefID, targetRoom.RefID);
            if (path == null) return false;
            float pathCost = 0f;
            foreach (var edge in path) pathCost += edge.Tag.Cost;
            if (pathCost <= 0f) return false;
            travelMinutes = pathCost;
        }

        return minutesLeftInHour <= travelMinutes + NextHourTravelBuffer + extraLeadMinutes;
    }
}
