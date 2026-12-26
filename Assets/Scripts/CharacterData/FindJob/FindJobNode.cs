using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class FindJobNode
{
    public string cooldownID = "";

    public double randomChance = 1.0;
    public string randomID = "";

    public string behaviorOverrideID = "";

    public List<string> Tags = new List<string>();
    public virtual bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction,  bool resetJob, int currentHour, List<string> s)
    {
        return false;
    }

    public PathfindHeuristic evaluationHeuristic = PathfindHeuristic.closest;

    public PathingRoomFilter filter = new PathingRoomFilter()
    {
        skipPrivateRoom = false,
        checkBlacklist = true,
        searchJobList = false,
        searchNonJobList = true
    };

    [JsonIgnore]
    public virtual Func<Job_Furniture, Character_Trainable, Dictionary<int, float>, float> Heuristic
    {
        get
        {
            return FactionUtility.GetHeuristic(evaluationHeuristic);
        }
    }
}

public class TryFindRestNode : TryFindNonJobByTagNode
{
    public TryFindRestNode()
    {
        this.tag = "rest";
    }
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!c.shouldRest) return false;
        return base.TryGetJob(c, currentJobFaction, currentLocaleFaction, resetJob, currentHour, s);
    }
}
public class TryFindRedressNode : TryFindJobByIDNode
{
    public TryFindRedressNode() : base("com_furniture_restroom_fix")
    {

    }
    /// <summary> undressed, or a trace on the head to wash off (Freshen Up also washes the face, OnFixClothesDeflate) </summary>
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!c.shouldRedress && !c.needsFaceClean) return false;
        return base.TryGetJob(c, currentJobFaction, currentLocaleFaction, resetJob, currentHour, s);
    }
}
/// <summary>
/// Restroom trip (Docs/Body/Plan_InternalFluidFlow.md §8): always when lower-body traces need a wipe (needsRestroom),
/// otherwise the old casual trip - idleChance, and only while idleCooldownID is not in cooldown (the command's result sets
/// it). Keep the node's own randomChance 1 / cooldownID "" in data: the root applies those before the node runs and would
/// block the need path.
/// </summary>
public class TryFindRestroomNode : TryFindJobByIDNode
{
    public double idleChance = 0.5;
    public string idleCooldownID = "com_furniture_restroom";

    public TryFindRestroomNode() : base("com_furniture_restroom")
    {
        behaviorOverrideID = "behavior_restroom";
        Tags.Add("nsfw");
    }

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!c.needsRestroom)
        {
            if (idleCooldownID != "" && c.Relationships.BehaviorInCooldown(idleCooldownID)) return false;
            if (idleChance < 1 && !Utility.RandomChance(idleChance)) return false;
        }
        return base.TryGetJob(c, currentJobFaction, currentLocaleFaction, resetJob, currentHour, s);
    }
}
/// <summary>
/// The schedule wants a different outfit (Character_Wardrobe.NeedsOutfitChange): go change at changing furniture of the
/// current locale. None reachable = no change.
/// </summary>
public class TryFindOutfitChangeNode : TryFindJobByIDNode
{
    public TryFindOutfitChangeNode() : base("com_furniture_changeOutfit")
    {

    }
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (c.Wardrobe == null || c.isSleeping || c.shouldSleep) return false;
        var factions = c.FactionManager;
        var booking = factions.GetEffectiveBooking(currentHour);
        if (!RecreationUtility.PrepareVisitOutfit(c, booking, currentJobFaction)) return false;
        int nextHour = (currentHour + 1) % 24;
        int daysAhead = (currentHour + 1) / 24;
        if (booking == null && factions.GetBookingAt(nextHour, daysAhead) != null
            && FactionUtility.ShouldTravelForNextHourSchedule(c, currentLocaleFaction, currentHour, out var destination, out _))
        {
            var nextBooking = factions.GetEffectiveBooking(nextHour, daysAhead);
            if (!RecreationUtility.PrepareVisitOutfit(c, nextBooking, destination)) return false;
        }
        if (!c.Wardrobe.NeedsOutfitChange) return false;
        return base.TryGetJob(c, currentJobFaction, currentLocaleFaction, resetJob, currentHour, s);
    }
}
public class TryFindSleepNode : TryFindJobByIDNode
{
    public TryFindSleepNode() : base("com_furniture_sleep")
    {

    }

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        //Debug.LogError($"{c.FirstName} should sleep? {c.shouldSleep}");
        if (!c.shouldSleep) return false;
       // else Debug.LogError(c.FirstName+ " should sleep!");
        return base.TryGetJob(c, currentJobFaction, currentLocaleFaction, resetJob, currentHour, s);
    }
}
public class TryFindShowerNode : TryFindJobByIDNode
{
    public TryFindShowerNode() : base("com_furniture_takeShower")
    {
        behaviorOverrideID = "behavior_shower";
        Tags.Add("nsfw");
    }

    /// <summary>
    /// body traces past the character's cleanliness tolerance (needsShower), on free time only: no work post this hour,
    /// no booking (Docs/Body/Plan_InternalFluidFlow.md §8). Contents inside the body alone never send anyone.
    /// </summary>
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!IsFreeTime(c, currentHour) || !c.needsShower) return false;
        // lateness guard: no shower that would make c leave too late for next hour's schedule elsewhere
        var com = scr_System_Serializer.current.MasterList.COMs.GetByID(targetID);
        int showerMinutes = com == null ? 30 : com.TimeScale;
        if (FactionUtility.ShouldTravelForNextHourSchedule(c, currentLocaleFaction, currentHour, out _, out _, showerMinutes)) return false;
        return base.TryGetJob(c, currentJobFaction, currentLocaleFaction, resetJob, currentHour, s);
    }

    static bool IsFreeTime(Character_Trainable c, int currentHour)
    {
        var post = c.GetJobPost(currentHour);
        var com = post == null ? null : post.getRandCOM;
        if (com != null && com.ID != "com_furniture_sleep") return false;
        return c.FactionManager == null || c.FactionManager.GetEffectiveBooking(currentHour) == null;
    }
}
public class TryFindMealNode : TryFindNonJobByTagNode
{
    public TryFindMealNode() : base("food_meal")
    { }
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!c.canEat) return false;
        if (currentLocaleFaction == null) return false;
        if (!currentLocaleFaction.isMealHour) return false;
        if (base.TryGetJob(c, currentJobFaction, currentLocaleFaction, resetJob, currentHour, s)) return true;

        // Shared physical floor fallback (e.g. mall store clerks eating at the mall food court):
        // if neither currentLocaleFaction nor currentJobFaction has meal furniture locally, search
        // sibling/host factions sharing the same physical floor that are currently in a meal hour.
        if (currentLocaleFaction is Manageable localeManageable)
        {
            var possibleMeals = new List<Job_Furniture>();
            foreach (var sibling in localeManageable.GetSharedFloorFactions())
            {
                if (sibling == localeManageable || (I_IsJobGiver)sibling == currentJobFaction) continue;
                if (!sibling.isMealHour) continue;
                possibleMeals.AddRange(sibling.GetValidJobs_Heuristics(Heuristic, 1, c, currentHour, filter, tagoverride: tag, s: s));
            }
            if (possibleMeals.Count > 0)
            {
                Job job = Utility.GetRandomElement(possibleMeals);
                if (s != null) s.Add($"Changing job to shared-floor meal [{tag}] " + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]"));
                c.ChangeCurrentJob(job, "", tag);
                if (c.CurrentJob != job) Debug.LogError($"Error in changing job from {(c.CurrentJob == null ? "null" : c.CurrentJob.RefID)} to {(job == null ? "null" : job.RefID)}");
                return true;
            }
        }
        return false;
    }
}

public enum LocaleRouteMode
{
    /// <summary> every move (the old single node) </summary>
    All,
    /// <summary> only toward something claiming the hour - an active party, a booking, a work post, a home schedule - and the next-hour early departure </summary>
    Scheduled,
    /// <summary> only the free-time move (nothing claims the hour: toward the home faction) - placed after the shower node so a free character showers where they are first </summary>
    FreeTime,
}

public class TryChangeLocaleNode : FindJobNode
{
    public LocaleRouteMode mode = LocaleRouteMode.All;

    public TryChangeLocaleNode()
    {
    }

    /// <summary> something claims this hour (Character_Factions.CurrentJobScheduleFaction: booking, work, home schedule) or c is in an active party </summary>
    public static bool IsHourScheduled(Character_Trainable c, int currentHour)
    {
        var fm = c?.FactionManager;
        return fm != null && (fm.CurrentActiveParty != null || fm.CurrentJobScheduleFaction(currentHour) != null);
    }

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        var activity = c?.FactionManager?.GetEffectiveBooking(currentHour)?.Session?.ActivityJob as Job_Activity;
        if (activity != null && activity.OverridesLocaleRouting(c)) return false;
        bool scheduled = mode != LocaleRouteMode.All && IsHourScheduled(c, currentHour);
        bool moveToCurrent = mode == LocaleRouteMode.All || (mode == LocaleRouteMode.Scheduled) == scheduled;
        // Free-time move home: don't bounce an NPC who already arrived early at next hour's scheduled faction
        // (e.g. a gathering Job_Activity waiting for T, or within the last few minutes before the hour flip).
        if (moveToCurrent && !scheduled && currentLocaleFaction != null && c?.FactionManager != null)
        {
            int nextHour = (currentHour + 1) % 24;
            int daysAhead = (currentHour + 1) / 24;
            var nextFaction = c.FactionManager.CurrentJobScheduleFaction(nextHour, daysAhead);
            if (nextFaction != null && (I_IsJobGiver)nextFaction == currentLocaleFaction)
            {
                var upcoming = c.FactionManager.GetUpcomingBooking();
                var earlyJob = upcoming != null && (I_IsJobGiver)upcoming.Faction == currentLocaleFaction
                    ? TryFindScheduledJobNode.FindEarlyActivityJob(c.FactionManager, upcoming) : null;
                int minutesLeftInHour = 60 - scr_System_Time.current.getCurrentTime().Minute;
                if ((earlyJob != null && earlyJob.Phase == ActivityPhase.Gathering) || minutesLeftInHour <= 5)
                    moveToCurrent = false;
            }
        }
        // if working, currentjob is not home
        // if not working, currentjob is home
        // if currentjobfaction != currentlocalefaction && currentlocale is not home, go to currentjob -> specific job for rallying?
        if (moveToCurrent && currentJobFaction != null && currentJobFaction.MainExit != null && currentJobFaction.FactionRallyJob != null
            && currentJobFaction != currentLocaleFaction)// && !c.FactionManager.HomeFactions.Contains(currentLocaleFaction))
        {
            var charaRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID);
            if (charaRoom.FactionOwner != null
                && scr_System_CampaignManager.current.Map.isConnectedFaction(charaRoom.FactionOwner.FactionOwnerRoot, currentJobFaction.FactionOwnerRoot))
            {
                if (!RecreationUtility.PrepareVisitOutfit(c, c.FactionManager.GetEffectiveBooking(currentHour), currentJobFaction))
                    return false;
                c.ChangeCurrentJob(currentJobFaction.FactionRallyJob);
                if (s != null) s.Add($"|trying to move toward currentjobfaction {currentJobFaction.FactionDisplayName} |");
                return true;
            }
        }

        // Not yet due at currentJobFaction (or already there / nothing scheduled this hour) - peek at next
        // hour. If whatever's scheduled next hour is at another faction and it's time to start heading out,
        // rally there early so the NPC arrives on time instead of departing late. A schedule, so not the free-time node's.
        if (mode != LocaleRouteMode.FreeTime
            && FactionUtility.ShouldTravelForNextHourSchedule(c, currentLocaleFaction, currentHour, out var earlyNextFaction, out var travelMinutes)
            && earlyNextFaction.MainExit != null && earlyNextFaction.FactionRallyJob != null)
        {
            var charaRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID);
            if (charaRoom.FactionOwner != null
                && scr_System_CampaignManager.current.Map.isConnectedFaction(charaRoom.FactionOwner.FactionOwnerRoot, earlyNextFaction.FactionOwnerRoot))
            {
                var booking = c.FactionManager.GetEffectiveBooking((currentHour + 1) % 24, (currentHour + 1) / 24);
                if (!RecreationUtility.PrepareVisitOutfit(c, booking, earlyNextFaction)) return false;
                c.ChangeCurrentJob(earlyNextFaction.FactionRallyJob);
                if (s != null) s.Add($"|heading early toward next-hour schedule at {earlyNextFaction.FactionDisplayName}, ~{travelMinutes}min travel|");
                return true;
            }
        }

        return false;
    }
}
/// <summary>
/// Caged breeder (Docs/Heat/Plan_HeatApproach.md §4.1): an animal restrained in furniture (a breeding cage) breeds whoever
/// it can reach once rested. Restrained only and ranked below the rest node on purpose, so its cycle is rest until full,
/// breed, sleep, eat. Free-roaming animals use TryFindHeatTargetNode_Animal instead.
/// </summary>
public class TryFindCagedBreederNode : FindJobNode
{
    public TryFindCagedBreederNode()
    {
        Tags.Add("nsfw");
    }
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (scr_System_CentralControl.current.isSafeMode) return false;
        if (!c.isAnimal && !c.isCreature) return false;
        if (!c.isRestrained) return false;
        // try find interaction job (rape job)
        if (c.CurrentJob != null && !resetJob)
        {
            //Debug.LogError("Animal find job, current job is not null");
            if (c.CurrentJob.allusableCOMs.Find(x => x.comTags.Contains("sex")) != null)
            {
                if (s != null) s.Add("|already in sex job|");
                return true;
            }
            else if (c.CurrentJob.allusableCOMs.Find(x => x.comTags.Contains("initSex")) != null)
            {
                if (s != null) s.Add("|trying to initiate sex|");
                return true;
            }
        }
        if (c.Stats.Energy.ValuePercentile < 0.9 || c.Stats.Stamina.ValuePercentile < 0.9) return false;
        else if (currentJobFaction != null)
        {
            //Debug.LogError("Animal looking for new target");
            List<Job_CharaCOM> possibletargets = new List<Job_CharaCOM>();
            string ss = "";
            //foreach (Manageable faction in FactionManager.HomeFactions)
            possibletargets.AddRange(currentJobFaction.GetValidCharaCOMByTag(c, "initSex", ref ss));
            if (s != null) s.Add(ss);

            while (possibletargets.Count > 0)
            {
                Job_CharaCOM interactionJob = Utility.GetRandomElement(possibletargets);
                possibletargets.Remove(interactionJob);
                if (interactionJob == null || interactionJob.Owner == null) continue;

                const string initCOM = "com_interaction_initiateSex";
                var com = interactionJob.allusableCOMs.Find(x => x.ID == initCOM);
                if (com == null) continue;
                if (scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID)?.RefID != interactionJob.ParentRoom?.RefID)
                {
                    // Admission binds after arrival; keep the interaction job's existing path-to-target stage.
                    c.ChangeCurrentJob(interactionJob, initCOM);
                    if (s != null) s.Add($"|travelling to initiate/join on {interactionJob.Owner.CallName}|");
                    return c.CurrentJob == interactionJob;
                }
                ActionPackage candidate = new ActionPackage_Interaction(interactionJob, com,
                    new List<int>() { c.RefID }, new List<int>() { interactionJob.Owner.RefID }, -1);
                if (!candidate.Validate())
                {
                    if (s != null) s.Add($"|cannot initiate sex on {interactionJob.Owner.CallName}: {candidate.FailureReason} {String.Join("; ", candidate.tooltip)}|");
                    continue;
                }
                if (!candidate.PrepareSexSceneEntry(out var reason))
                {
                    if (s != null) s.Add($"|cannot initiate sex on {interactionJob.Owner.CallName}: {LocalizeDictionary.QueryThenParse(reason)}|");
                    continue;
                }

                // Only the requester changes jobs; scene membership changes at package commit.
                c.ChangeCurrentJob(interactionJob, initCOM);
                if (s != null) s.Add(candidate.JoinsExistingSexScene
                    ? $"|trying to join existing Sexjob on {interactionJob.Owner.CallName}|"
                    : $"|trying to initiate sex on {interactionJob.Owner.CallName} in room {interactionJob.ParentRoom.DisplayName}|");
                return c.CurrentJob == interactionJob;
            }
        }
        return false;
    }
}

public class TryStayInJailNode : FindJobNode
{
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (c.Jail != null && c.Jail.ownerJob != null)
        {
            c.ChangeCurrentJob(c.Jail.ownerJob, "", "rest");
            return true;
        }
        else return false;
    }
}

public class TryFindJobByIDNode : FindJobNode
{
    public string targetID = "";
    public bool FindInJobFaction = false;
    public TryFindJobByIDNode() { }
    public TryFindJobByIDNode(string targetID)
    {
        this.targetID = targetID;
    }
    
    protected bool initialized = false;
    protected bool internalShutdown = false;
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!initialized)
        {
            if (targetID == "") targetID = filter.matchCOMID;
            internalShutdown = scr_System_Serializer.current.MasterList.COMs.GetByID(targetID) == null;
            initialized = true;
        }
        if (internalShutdown) return false;
        if (c.CurrentJob != null && !resetJob && (c.CurrentJob.hasActivePackge(c.RefID, targetID) || c.CurrentJob.allusableCOM_Contains(targetID) && c.CurrentJob.hasActivePathing(c.RefID)))
        {
            return true;
        }
        var faction = FindInJobFaction ? currentJobFaction : currentLocaleFaction;
        return TryAssignFromFaction(c, faction, currentHour, s);
    }

    /// <summary>Search faction for the best targetID furniture job and switch the character to it.</summary>
    protected bool TryAssignFromFaction(Character_Trainable c, I_IsJobGiver faction, int currentHour, List<string> s)
    {
        if (faction == null) return false;
        List<Job_Furniture> possibleJobs = faction.GetValidJobs_Heuristics(
            Heuristic,
            1,
            c,
            currentHour, filter, comIDOverride: targetID, s: s);

        if (possibleJobs != null && possibleJobs.Count > 0)
        {
            Job job = possibleJobs[0];
            if (s != null) s.Add($"Changing job to {targetID} " + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]"));
            c.ChangeCurrentJob(job, targetID);
            return true;
        }
        return false;
    }
}

/// <summary>
/// Sends a character who requireBedRest (labor, post-birth / post-op recovery) to com_furniture_rest_required.
/// Search order: priority home faction (temp home if set, e.g. hospital patients) if connected to the current
/// locale, then the current locale faction. Scored by ReproductionUtility.Heuristic_LaborCandidate
/// (own bed > unowned > private room, beds with sleep preferred).
/// Sits at the top of the behavior tree (beats locale changes / work) but yields while shouldSleep so the sleep path still runs.
/// Nothing found -> character keeps normal behavior; natural birth waits until she is resting (ReproductionUtility.CanBirthNow).
/// </summary>
public class TryFindBedRestNode : TryFindJobByIDNode
{
    public TryFindBedRestNode() : base("com_furniture_rest_required")
    {

    }

    [JsonIgnore]
    public override Func<Job_Furniture, Character_Trainable, Dictionary<int, float>, float> Heuristic
    {
        get { return ReproductionUtility.Heuristic_LaborCandidate; }
    }

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!c.requireBedRest) return false;
        if (c.shouldSleep) return false;
        if (!initialized)
        {
            internalShutdown = scr_System_Serializer.current.MasterList.COMs.GetByID(targetID) == null;
            initialized = true;
        }
        if (internalShutdown) return false;
        if (c.CurrentJob != null && !resetJob && (c.CurrentJob.hasActivePackge(c.RefID, targetID) || c.CurrentJob.allusableCOM_Contains(targetID) && c.CurrentJob.hasActivePathing(c.RefID)))
        {
            return true;
        }

        var map = scr_System_CampaignManager.current.Map;
        var currentRoom = map.FindRoomByChara(c.RefID);
        var home = c.FactionManager.HomeFactions.Count > 0 ? c.FactionManager.HomeFactions[0] : null;
        if (home != null && home != currentLocaleFaction && currentRoom != null && currentRoom.FactionOwner != null
            && map.isConnectedFaction(currentRoom.FactionOwner.FactionOwnerRoot, home.FactionOwnerRoot))
        {
            if (TryAssignFromFaction(c, home, currentHour, s)) return true;
        }

        if (TryAssignFromFaction(c, currentLocaleFaction, currentHour, s)) return true;
        if (s != null) s.Add($"TryFindBedRestNode: {c.FirstName} requires bed rest but found no {targetID}");
        return false;
    }
}

public class TryFindPrivateRoomCleaning : FindJobNode
{

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        // find cleaning job in current room and in self owned rooms
        if (c.CurrentJob != null && !resetJob && c.CurrentJob.allusableCOMs.Find(x => x.ID == filter.matchCOMID) != null)
        {
            return true;
        }
        else if (currentLocaleFaction != null)
        {
            List<Job_Furniture> possibleCleaning = new List<Job_Furniture>();
            List<int> restrictList = new List<int>();
            var currRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID);
            var threshold = c.Stats.GetStatValue("stats_derived_cleaningThreshold");
            if (currRoom != null)
            {
                var clean = currRoom.RoomCleanliness(c);
                if (clean > Room_Instance.CleaningStatus.Clean && threshold >= 2 && (int)clean >= threshold)
                {
                    restrictList.Add(currRoom.RefID);
                }
            }
            var owned = currentLocaleFaction.GetOwnedRooms(c);
            if (owned != null && owned.Count > 0)
            {
                foreach(var refid in owned)
                {
                    var room = scr_System_CampaignManager.current.Map.GetRoomByRef(refid);
                    var clean = room.RoomCleanliness(c);
                    if (clean > Room_Instance.CleaningStatus.Clean && threshold >= 2 && (int)clean >= threshold)
                    {
                        restrictList.Add(refid);
                    }
                }
            }

            var result = currentLocaleFaction.GetValidJobs_Heuristics(
                FactionUtility.GetHeuristic(PathfindHeuristic.closest), 1,
                c, currentHour, filter, restrictRoomList: restrictList, s: s);
                
               // currentLocaleFaction.GetValidJobsByCOMID(c, comID, s, true, true, restrictList);
            if (result != null && result.Count > 0) possibleCleaning.AddRange(result);

            if (possibleCleaning.Count < 1)
            {
                if (s != null) s.Add($"TryFindPrivateRoomCleaning: No cleaning job found in {(currRoom == null ? "null" : currRoom.DisplayNameShort)}");
                return false;
            }

            Job job = Utility.GetRandomElement(possibleCleaning);
            if (s != null) s.Add($"TryFindPrivateRoomCleaning: Changing job to tag [{filter.matchCOMTag}] " + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]"));

            c.ChangeCurrentJob(job, "", filter.matchCOMTag);
            if (c.CurrentJob != job) Debug.LogError($"Error in changing job from {(c.CurrentJob == null ? "null" : c.CurrentJob.RefID)} to {(job == null ? "null" : job.RefID)}");

            return true;
        }
        return false;
    }
}

public class TryFindNonJobByTagNode : FindJobNode
{
    public string tag = "";
    public TryFindNonJobByTagNode() { }
    public TryFindNonJobByTagNode(string tag)
    {
        this.tag = tag;
    }

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (tag == "")
        {
            tag = filter.matchCOMTag;
            if (filter.matchCOMTag == "") return false;
        }
        if (c.CurrentJob != null && !resetJob && c.CurrentJob.allusableCOMs.Find(x => x.comTags.Contains(tag)) != null)
        {
            return true;
        }
        else if (currentLocaleFaction != null)
        {
            List<Job_Furniture> possibleRecreations = new List<Job_Furniture>();
            possibleRecreations.AddRange(currentLocaleFaction.GetValidJobs_Heuristics(Heuristic, 1, c, currentHour, filter, tagoverride: tag, s: s));

            if (possibleRecreations.Count < 1 && currentLocaleFaction != currentJobFaction)
            {
                possibleRecreations.AddRange(currentJobFaction.GetValidJobs_Heuristics(Heuristic, 1, c, currentHour, filter, tagoverride: tag, s: s));
            }

            if (possibleRecreations.Count < 1) return false;

            Job job = Utility.GetRandomElement(possibleRecreations);
            if (s != null) s.Add( $"Changing job to tag [{tag}] " + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]"));

            c.ChangeCurrentJob(job, "", tag);
            if (c.CurrentJob != job) Debug.LogError($"Error in changing job from {(c.CurrentJob == null ? "null" : c.CurrentJob.RefID)} to {(job == null ? "null" : job.RefID)}");

            return true;

        }
        return false;
    }
}

/// <summary>
/// behavior_job override for hospital nurses (see membertype_jp_hospital_nurse_* in JP_World/Hospital/faction.json).
/// Replaces the schedule's random workCommand with, in order:
/// <br/>1. any valid cleaningCOMID job anywhere in the work faction (not just the current / owned rooms);
/// <br/>2. any valid job-tagged command carrying `tag`, skipping private rooms nobody is assigned to (empty patient rooms).
/// <br/>Both search the work faction's job posts directly (Manageable.GetValidJobPosts_Heuristics), so the
/// commands don't need to be in the workModule's workCommands.
/// </summary>
public class TryFindNurseJobNode : FindJobNode
{
    public string tag = "";
    public string cleaningCOMID = "com_job_cleaning";
    public PathfindHeuristic cleaningHeuristic = PathfindHeuristic.closest;
    public bool excludeUnassignedPrivateRooms = true;

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (tag == "") tag = filter.matchCOMTag;
        if (tag == "" && cleaningCOMID == "") return false;

        if (c.CurrentJob != null && !resetJob)
        {
            // still doing (or walking to) one of this node's commands - the job may offer other COMs too, so match per COM
            bool pathing = c.CurrentJob.hasActivePathing(c.RefID);
            foreach (var com in c.CurrentJob.allusableCOMs)
            {
                if (!((cleaningCOMID != "" && com.ID == cleaningCOMID) || (tag != "" && com.comTags.Contains(tag)))) continue;
                if (pathing || c.CurrentJob.hasActivePackge(c.RefID, com.ID)) return true;
            }
        }

        var faction = currentJobFaction as Manageable;
        if (faction == null) return false;

        if (!c.CanWorkFor(faction, out var reason))
        {
            if (s != null) s.Add($"|TryFindNurseJobNode: cannot benefit from {faction.FactionDisplayName} - {reason}|");
            return false;
        }
        if (!c.ShouldWorkFor(faction, out var reason2))
        {
            if (s != null) s.Add($"|TryFindNurseJobNode: on strike against {faction.FactionDisplayName} - {reason2}|");
            return false;
        }

        if (cleaningCOMID != "")
        {
            var cleaning = faction.GetValidJobPosts_Heuristics(FactionUtility.GetHeuristic(cleaningHeuristic), 1, c, filter, comID: cleaningCOMID, s: s);
            if (cleaning.Count > 0)
            {
                var job = cleaning[0];
                if (s != null) s.Add($"TryFindNurseJobNode: Changing job to [{cleaningCOMID}] |{job.RefID}| in room [{job.ParentRoom.DisplayName}]");
                c.ChangeCurrentJob(job, cleaningCOMID);
                return true;
            }
        }

        if (tag != "")
        {
            var duties = faction.GetValidJobPosts_Heuristics(Heuristic, 1, c, filter, comTag: tag, postFilter: IsAllowedDutyRoom, s: s);
            if (duties.Count > 0)
            {
                var job = duties[0];
                if (s != null) s.Add($"TryFindNurseJobNode: Changing job to tag [{tag}] " + String.Join(",", job.allusableCOMStrings) + $"|{job.RefID}| in room [{job.ParentRoom.DisplayName}]");
                c.ChangeCurrentJob(job, "", tag);
                return true;
            }
        }

        if (s != null) s.Add($"TryFindNurseJobNode: {c.FirstName} found no cleaning or [{tag}] job at {faction.FactionDisplayName}");
        return false;
    }

    bool IsAllowedDutyRoom(Job_Furniture post, COM com)
    {
        if (!excludeUnassignedPrivateRooms || !post.ParentRoom.isRoomPrivate) return true;
        var roomFaction = post.ParentRoom.FactionOwner as Manageable;
        return roomFaction != null && roomFaction.RoomOwners(post.ParentRoom.RefID).Count > 0;
    }
}

/// <summary>
/// Sandboxes a booked recreation visit by its activity's work module the way TryFindScheduledJobNode sandboxes a shift -
/// while c is busy with one of the current schedule's workCommands it keeps at it; otherwise it draws a random
/// workCommand (then the others, if that one has no free furniture) and goes to the furniture in the scheduled faction
/// offering it. Unlike a shift it searches the NON-job postings: recreation commands are not work. Fails (next node)
/// when nothing is scheduled. TryFindScheduledJobNode already runs this for every booked visit (RunVisit), so it is only
/// needed as an override with a filter / heuristic of its own.
/// </summary>
public class TryFindScheduledActivityNode : FindJobNode
{
    /// <summary>The search a booked visit runs with when no override gives one (TryFindScheduledJobNode): any public or private non-job posting, at random.</summary>
    public static readonly PathingRoomFilter VisitFilter = new PathingRoomFilter()
    {
        checkBlacklist = true,
        skipPrivateRoom = false,
        searchJobList = false,
        searchNonJobList = true,
        excludePrisonRooms = true
    };

    /// <summary>VisitFilter, also skipping rooms whose gender marker is the opposite sex of the visitor's (respectRoomGender).</summary>
    public static readonly PathingRoomFilter VisitFilterRespectGender = new PathingRoomFilter()
    {
        checkBlacklist = true,
        skipPrivateRoom = false,
        searchJobList = false,
        searchNonJobList = true,
        excludePrisonRooms = true,
        respectRoomGender = true
    };

    /// <summary>The booked-visit search for activity: VisitFilterRespectGender unless it opts out (RecreationActivity.respectRoomGender false); no activity = gendered.</summary>
    public static PathingRoomFilter VisitFilterFor(RecreationActivity activity)
    {
        return activity == null || activity.respectRoomGender ? VisitFilterRespectGender : VisitFilter;
    }

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        var booking = c.FactionManager?.GetEffectiveBooking(currentHour);
        if (!RecreationUtility.PrepareVisitOutfit(c, booking, currentJobFaction)) return false;
        return RunVisit(c, currentJobFaction, resetJob, currentHour, Heuristic, filter, s,
            booking == null ? null : RecreationUtility.SandboxRoomRefs(booking.Faction, booking.GetActivity(c.FactionManager)));
    }

    /// <summary>
    /// The sandbox described on the class, with heuristic / filter - shared with TryFindScheduledJobNode's booked-visit
    /// branch. restrictRoomList (optional): only furniture in these rooms (Job_Activity's facility room -
    /// RecreationFacility.dispatchInRoom); null = anywhere at the venue.
    /// </summary>
    public static bool RunVisit(Character_Trainable c, I_IsJobGiver currentJobFaction, bool resetJob, int currentHour,
        Func<Job_Furniture, Character_Trainable, Dictionary<int, float>, float> heuristic, PathingRoomFilter filter, List<string> s,
        List<int> restrictRoomList = null)
    {
        var jobpost = c.GetJobPost(currentHour);
        if (jobpost == null || jobpost.comIDs == null || jobpost.comIDs.Count == 0 || currentJobFaction == null) return false;
        var commands = jobpost.comIDs.Where(id => id != "com_furniture_sleep").ToList();
        if (commands.Count == 0) return false;

        // already doing (or heading to) one of the schedule's commands - keep at it
        if (c.CurrentJob != null && !resetJob && commands.Exists(id => c.CurrentJob.hasActivePackge(c.RefID, id)
            || (c.CurrentJob.allusableCOMStrings.Contains(id) && c.CurrentJob.hasActivePathing(c.RefID))))
            return true;

        var first = jobpost.getRandCOM;
        var order = new List<string>();
        if (first != null && commands.Contains(first.ID)) order.Add(first.ID);
        foreach (var id in commands.OrderBy(x => UnityEngine.Random.value)) if (!order.Contains(id)) order.Add(id);

        foreach (var comID in order)
        {
            var possible = currentJobFaction.GetValidJobs_Heuristics(heuristic, 1, c, currentHour, filter, comIDOverride: comID, s: s, restrictRoomList: restrictRoomList);
            if (possible == null || possible.Count == 0) continue;

            Job job = possible[0];
            if (s != null) s.Add($"Changing job to scheduled activity [{comID}] in room [" + job.ParentRoom.DisplayName + "]");
            c.ChangeCurrentJob(job, comID);
            return true;
        }
        return false;
    }
}

public class TryFindScheduledJobNode : FindJobNode
{
    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        // a booked recreation visit at the scheduled faction, with commands of its own: coordinated by a Job_Activity
        // (TryActivityJob - gathering, launch, dispatch); a visit whose commands are real job commands (or a booking
        // without any, running on the faction's own schedule) falls through to the shift search
        var booking = currentJobFaction == null ? null : c.FactionManager?.GetEffectiveBooking(currentHour);
        if (!RecreationUtility.PrepareVisitOutfit(c, booking, currentJobFaction)) return false;
        if (booking != null && (I_IsJobGiver)booking.Faction == currentJobFaction
            && booking.workModule?.workCommands != null && booking.workModule.workCommands.Count > 0
            && TryActivityJob(c, currentJobFaction, resetJob, currentHour, booking, s))
            return true;
        // early arrival: a free hour, and a visit starting next hour, whose job its venue has made, where c is
        if (booking == null && TryEarlyActivityJob(c, currentLocaleFaction, currentHour, s))
            return true;

        var jobpost = c.GetJobPost(currentHour);
        COM currentScheduleCOM = jobpost == null ? null : jobpost.getRandCOM;

        if (currentScheduleCOM != null && currentScheduleCOM.ID != "com_furniture_sleep")
        {   // if current schedule has available job (exclude sleep)

            // first get command by ID, if command 
            // first check if chara is already doing related job == currentjob exist
            if (c.CurrentJob != null && !resetJob 
                && (c.CurrentJob.hasActivePackge(c.RefID, currentScheduleCOM.ID) || (c.CurrentJob.allusableCOMs.Contains(currentScheduleCOM) && c.CurrentJob.hasActivePathing(c.RefID))))
            {   // if current is of same type as schedule, dont do anything. 
                return true;
            }
            else if (currentJobFaction != null)
            {   // current job is null, or current job is not schedule


                if (!c.CanWorkFor(currentJobFaction, out var reason))
                {
                    if (s != null) s.Add($"|cannot benefit from {currentJobFaction.FactionDisplayName} - {reason}|");
                    return false;
                }

                // strike: currentJobFaction is a work faction of c and still owes c unpaid salary
                // (suspended Obligation_Salary backlog - see Character_Trainable.ShouldWorkFor) - refuse
                // to take any scheduled job there until the missed wage is paid off.
                if (!c.ShouldWorkFor(currentJobFaction, out var reason2))
                {
                    if (s != null) s.Add($"|on strike against {currentJobFaction.FactionDisplayName} - {reason2}| ");
                    return false;
                }

                // at this point we know the previous job can be break
                //foreach (Manageable faction in FactionManager.Factions)
                //{   // get closest schedule job
                string ss = "";
                List<Job_Furniture> possibleJobs = currentJobFaction.GetValidJobs_Jobs(c, currentHour, ref ss);
                if (possibleJobs != null && possibleJobs.Count > 0)
                {
                    Job job = possibleJobs[0];
                    var targetID = ((job == null || currentScheduleCOM == null) ? "" : currentScheduleCOM.ID);
                    if (s != null) s.Add(ss);
                    if (s != null) s.Add( "Changing job to faction " + currentJobFaction.FactionDisplayName + "" + (job == null ? "NULL" : String.Join(",", job.allusableCOMStrings) + $"|{(job == null ? "null" : job.RefID)}| in room [" + job.ParentRoom.DisplayName + "]"));
                    c.ChangeCurrentJob(job, targetID);

                    return true;
                }
                else if (currentJobFaction == null)
                {
                   if (s != null) s.Add($"TryFindScheduledJobNode {currentJobFaction.FactionDisplayName} {(currentJobFaction is Manageable)}: failed to get possiblejobs: \n{ss}");
                }
                // }
            }
        }
        return false;
    }

    /// <summary>
    /// Early arrival (user 2026-10-31): in a free hour (no visit in effect, no schedule commands), c's visit starting at
    /// the next full hour at the faction c is at (Character_Factions.GetUpcomingBooking) is gone to as soon as its venue
    /// has made the Job_Activity (T-60 - FindEarlyActivityJob, never created here): c joins its gathering - before T it
    /// only gathers. Not for reservation / overnight visits. False = the normal tree.
    /// </summary>
    static bool TryEarlyActivityJob(Character_Trainable c, I_IsJobGiver currentLocaleFaction, int currentHour, List<string> s)
    {
        var f = c.FactionManager;
        if (f == null || currentLocaleFaction == null) return false;
        // a schedule of its own this hour (work, sleep): never left early
        var jobpost = c.GetJobPost(currentHour);
        if (jobpost != null && jobpost.comIDs != null && jobpost.comIDs.Count > 0) return false;

        var upcoming = f.GetUpcomingBooking();
        if (upcoming == null || (I_IsJobGiver)upcoming.Faction != currentLocaleFaction) return false;
        var job = FindEarlyActivityJob(f, upcoming);
        if (job == null || job.Phase != ActivityPhase.Gathering) return false;
        if (!RecreationUtility.PrepareVisitOutfit(c, upcoming, currentLocaleFaction)) return false;
        if (c.CurrentJob != job)
        {
            if (s != null) s.Add($"early for activity {job.DisplayName} - gathering in [{job.ParentRoom?.DisplayName}]");
            c.ChangeCurrentJob(job);
        }
        return true;
    }

    /// <summary>
    /// The existing Job_Activity of f's upcoming visit (Character_Factions.GetUpcomingBooking - it starts next hour),
    /// made by its venue at T-60. Lookup only - never created here. Null for a
    /// reservation / overnight visit (their admission does not support early attendance), or when there is none.
    /// </summary>
    public static Job_Activity FindEarlyActivityJob(Character_Factions f, RecreationBooking upcoming)
    {
        if (f == null || upcoming == null) return null;
        var activity = upcoming.GetActivity(f);
        // a reservation (hotel) visit is admitted at T, an overnight stay checks in on its own
        if (activity == null || !string.IsNullOrEmpty(activity.reserveFurnitureTag) || RecreationUtility.IsOvernight(activity)) return null;
        var job = Job_Activity.FindFor(RecreationUtility.ActivityKeyFor(f, upcoming));
        // setup deferred to T: its gather room is not settled, so nobody goes early
        return job == null || job.SetupPending ? null : job;
    }

    /// <summary>
    /// The booked-visit branch (Plan_ActivityJobs): every visit whose booking carries its own commands is coordinated
    /// by a Job_Activity. Resolves the visit's instance (its session, else the booking itself - a session booking with
    /// no linked session has no instance): the job is the venue's (made at T-60) - none (yet) means a fee-free sandbox
    /// until it exists, never one created here; gathering -> join it (the job paths the participant to the gather room and waits; a released participant - a
    /// restroom trip - comes back the same way). With an outcome (launched / failed - the job lives until the visit is
    /// over): a latecomer joins the job, which walks them to the gather room - arriving there is their late arrival
    /// (Job_Activity.ArriveLate); someone who took part in a launched activity is Dispatched without joining the job -
    /// a failed Dispatch falls through to the normal behavior tree (dispatched again on a later think); someone the
    /// activity is done with (released by a failure, turned away, no longer attending) sandboxes the venue alone while
    /// the booking lasts - never pulled in again, no fee. No instance at all means the plain RunVisit sandbox - never a job.
    /// </summary>
    static bool TryActivityJob(Character_Trainable c, I_IsJobGiver currentJobFaction, bool resetJob, int currentHour, RecreationBooking booking, List<string> s)
    {
        var key = RecreationUtility.ActivityKeyFor(c.FactionManager, booking);
        if (key == null)
        {
            if (s != null) s.Add($"scheduled activity: no instance - plain sandbox");
            return PlainSandbox(c, currentJobFaction, resetJob, currentHour, booking, s);
        }
        // coordinated visit: only the venue creates the job (from T-60) - never made here
        var job = Job_Activity.FindFor(key);
        if (job == null)
        {
            // no coordinator (not ready / not made): sandbox the venue without the fee - the coordinator charges it
            if (s != null) s.Add($"scheduled activity: no coordinator yet - plain sandbox, no fee");
            return PlainSandbox(c, currentJobFaction, resetJob, currentHour, booking, s, chargeFee: false);
        }

        // already this job's actor (gathering, or waiting to be dispatched) - keep at it
        if (c.CurrentJob == job) return true;

        if (job.Phase == ActivityPhase.Gathering)
        {
            if (s != null) s.Add($"Changing job to gathering activity {job.DisplayName} in room [{job.ParentRoom?.DisplayName}]");
            c.ChangeCurrentJob(job);
            return true;
        }

        if (job.HasOutcome)
        {
            if (job.AwaitsLateArrival(c))
            {
                // late: the job walks them to the gather room; arriving there joins / turns them away (ArriveLate)
                if (s != null) s.Add($"late for activity {job.DisplayName} - heading to the gather room [{job.ParentRoom?.DisplayName}]");
                c.ChangeCurrentJob(job);
                return true;
            }
            if (job.Phase == ActivityPhase.Launched && job.TookPart(c))
            {
                if (job.Dispatch(c))
                {
                    if (s != null) s.Add($"dispatched to launched activity {job.DisplayName}");
                    return true;
                }
                // nothing to dispatch to right now: the normal behavior tree takes over (restroom, meals...); the next
                // think dispatches again - never park them on the job
                if (s != null) s.Add($"launched activity {job.DisplayName} has nothing to dispatch to - behavior tree");
                return false;
            }
            // done with this activity (released by its failure, turned away, no longer attending): sandbox the venue
            // alone while the booking lasts - no fee (the activity did not take place for them)
            if (s != null) s.Add($"done with activity {job.DisplayName} - plain sandbox");
            return PlainSandbox(c, currentJobFaction, resetJob, currentHour, booking, s, chargeFee: false);
        }

        // ended (only between its instance ending and the job unregistering): the plain sandbox, never a new job
        if (s != null) s.Add($"scheduled activity ended - plain sandbox");
        return PlainSandbox(c, currentJobFaction, resetJob, currentHour, booking, s);
    }

    /// <summary>
    /// A visit with no coordinating job to take part in (no instance, the job ended, done with its activity): the plain
    /// workModule sandbox (RunVisit). With chargeFee, the visit still costs its entrance fee - charged once the visitor
    /// is at the venue (RecreationUtility.ChargeEntranceFee; the booking's guard keeps it to once); not for someone whose
    /// activity failed / turned them away.
    /// </summary>
    static bool PlainSandbox(Character_Trainable c, I_IsJobGiver currentJobFaction, bool resetJob, int currentHour, RecreationBooking booking, List<string> s, bool chargeFee = true)
    {
        var venue = booking.Faction;
        if (chargeFee && !booking.entranceFeeCharged && venue != null && (I_IsJobGiver)venue == c.FactionManager.CurrentLocaleFaction)
            RecreationUtility.ChargeEntranceFee(c, venue, booking.GetActivity(c.FactionManager), booking);
        var activity = booking.GetActivity(c.FactionManager);
        return TryFindScheduledActivityNode.RunVisit(c, currentJobFaction, resetJob, currentHour,
            FactionUtility.GetHeuristic(PathfindHeuristic.random), TryFindScheduledActivityNode.VisitFilterFor(activity), s,
            RecreationUtility.SandboxRoomRefs(venue, activity));
    }
}

/// <summary>
/// Casual NPC-to-NPC friend hangouts during free time: scans conscious, unrestrained friends (relationship_friend /
/// relationship_bff) in accessible non-private, non-prison rooms of currentLocaleFaction and either joins their
/// mutual unbound Job_Furniture recreation package or starts a casual topic chat via Job_CharaCOM.
/// Skips whenever c has an effective booking for the current hour so it never conflicts with formal Job_Activity visits.
/// </summary>
public class TryFindFriendHangoutNode : FindJobNode
{
    static readonly string[] FriendRelTypes = { "relationship_friend", "relationship_bff" };
    const string TalkTopicCOMID = "com_interaction_talk_topic";

    public int cooldownHours = 1;
    public int cooldownMinutes = 0;

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (c == null || c.RefID == 0 || currentLocaleFaction == null) return false;
        if (c.FactionManager?.GetEffectiveBooking(currentHour) != null) return false;

        if (!resetJob && c.CurrentJob is Job_CharaCOM activeTalk
            && (activeTalk.hasActivePackge(c.RefID, TalkTopicCOMID) || activeTalk.hasActivePathing(c.RefID)))
            return true;

        var campaign = scr_System_CampaignManager.current;
        var relMgr = c.Relationships;
        var floors = currentLocaleFaction.ManagedFloors;
        if (campaign == null || relMgr == null || floors == null || floors.Count == 0) return false;

        var charaRoom = c.CurrentRoom;
        if (charaRoom != null && charaRoom.FactionOwner != null && currentLocaleFaction.FactionOwnerRoot != null
            && !campaign.Map.isConnectedFaction(charaRoom.FactionOwner.FactionOwnerRoot, currentLocaleFaction.FactionOwnerRoot))
            return false;

        int floorCount = floors.Count;
        int floorStart = floorCount > 1 ? UnityEngine.Random.Range(0, floorCount) : 0;
        for (int fi = 0; fi < floorCount; fi++)
        {
            var rooms = floors[(floorStart + fi) % floorCount]?.rooms;
            if (rooms == null || rooms.Count == 0) continue;

            int roomCount = rooms.Count;
            int roomStart = roomCount > 1 ? UnityEngine.Random.Range(0, roomCount) : 0;
            for (int ri = 0; ri < roomCount; ri++)
            {
                var room = rooms[(roomStart + ri) % roomCount];
                if (room == null || room.isRoomPrivate || room.isRoomPrison) continue;
                if (!room.CanBeAccessedBy(c)) continue;
                if (room.GenderPreference != RoomGenderPreference.DontCare && room.IsOppositeSex(c)) continue;

                var charaRefs = room.RoomCharaRefs;
                if (charaRefs == null || charaRefs.Count == 0) continue;

                int charaCount = charaRefs.Count;
                int charaStart = charaCount > 1 ? UnityEngine.Random.Range(0, charaCount) : 0;
                for (int ci = 0; ci < charaCount; ci++)
                {
                    int friendRef = charaRefs[(charaStart + ci) % charaCount];
                    if (friendRef == 0 || friendRef == c.RefID) continue;

                    var friend = campaign.FindInstanceByID(friendRef);
                    if (friend == null || friend.Stats == null || friend.IsDormant) continue;
                    if (friend.Stats.isConsciousnessUnconscious || friend.Stats.isSleeping || friend.isRestrained || friend.IsInBlockingDivider) continue;
                    if (friend.CurrentJob is Job_Activity || friend.CurrentJob is Job_Sex_Group) continue;

                    var rel = relMgr.PeekRelationshipWith(friend);
                    if (rel == null || !rel.HasRelationshipType(FriendRelTypes)) continue;

                    // Option 1: join friend's ongoing mutual unbound recreation on Job_Furniture
                    if (friend.CurrentJob is Job_Furniture jf)
                    {
                        var joinable = jf.MakePackagesJoinable(c, mutualOnly: true);
                        if (joinable != null)
                        {
                            for (int pi = 0; pi < joinable.Count; pi++)
                            {
                                var ap = joinable[pi];
                                if (ap == null || ap.targetCOM == null || ap.ActivityExecutionRef >= 0) continue;
                                if (ap.actorRefs == null || !ap.actorRefs.Contains(friend.RefID)) continue;

                                c.ChangeCurrentJob(jf, ap.targetCOM.ID);
                                ApplyCooldown(c);
                                if (s != null) s.Add($"TryFindFriendHangoutNode: joining friend {friend.CallName} on [{ap.targetCOM.ID}] in room [{room.DisplayName}]");
                                return true;
                            }
                        }
                    }

                    // Option 2: initiate a casual topic chat with friend
                    if (friend.InteractionJob != null && !friend.InteractionJob.isActive
                        && (friend.CurrentJob == null || friend.CurrentJob.CanBeInterrupted))
                    {
                        c.ChangeCurrentJob(friend.InteractionJob, TalkTopicCOMID);
                        ApplyCooldown(c);
                        if (s != null) s.Add($"TryFindFriendHangoutNode: chatting with friend {friend.CallName} in room [{room.DisplayName}]");
                        return true;
                    }
                }
            }
        }

        return false;
    }

    void ApplyCooldown(Character_Trainable c)
    {
        if (!string.IsNullOrEmpty(cooldownID) && (cooldownHours > 0 || cooldownMinutes > 0))
            c.Relationships?.BehaviorCooldown(cooldownID, cooldownHours, cooldownMinutes);
    }
}



