using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;
using System;
using System.Linq;
using QuikGraph;

public enum ExpeditionStatus
{
    Inactive,
    Queued,
    Gathering,
    Ongoing,
    Resting,
    Returning
}
public enum PartyStatus
{
    Unavailable,
    Inactive,
    Active
}

public enum PartyAvailability
{
    Unavailable,
    Inactive,
    Active
}


public class Manageable_Party : I_IsJobGiver
{
    [JsonIgnore] private ActorTagContextCache actorTagContexts;

    internal ActorTagContext GetActorTagContext(MemberType memberType, RecreationActivity activity)
    {
        if (actorTagContexts == null) actorTagContexts = new ActorTagContextCache();
        return actorTagContexts.Get(memberType, null, FactionID, OwnerFaction?.factionTags, localeTags);
    }

    [JsonIgnore]
    public string FactionID
    {
        get
        {
            return this.ID;
        }
    }

    [JsonIgnore] public virtual I_IsJobGiver getLocaleFaction { get { return this; } }

    [JsonIgnore]
    public List<string> factionTags
    {
        get { return this.OwnerFaction != null ? this.OwnerFaction.factionTags : new List<string>(); }
    }
    public List<string> localeTags { get; set; } = new List<string>();

    public List<Job_Furniture> GetValidJobs_Heuristics(
        Func<Job_Furniture, Character_Trainable, Dictionary<int, float>, float> heuristic,
        int maxCount,
        Character_Trainable chara,
        int currentHour,
        PathingRoomFilter filter,
        string comIDOverride = "",
        string tagoverride = "",
        List<string> s = null,
        List<int> restrictRoomList = null,
        string preferredBedType = null)
    {
        //Debug.Log("Begin getvalidRecreation");

        List<Job_Furniture> possibleJobs;
        string ss = " (" + ID + ")";
        if (tagoverride == "") tagoverride = filter.matchCOMTag;
        if (comIDOverride == "") comIDOverride = filter.matchCOMID;
        if (scr_System_CentralControl.current.isSafeMode && scr_System_Serializer.current.nsfwKeywords.Contains(tagoverride)) return new List<Job_Furniture>();
        // a prisoner's own searches stay in their prison area (Docs/Prison/Plan_PrisonRework.md §4)
        var prisonArea = PrisonerJobRestriction.GetArea(chara);

        if (!FactionUtility.TryFindValidNonJobInstances(nonjobPosts, managedRoomRefs, out possibleJobs, chara, comIDOverride, tagoverride, filter.checkBlacklist) || possibleJobs == null || possibleJobs.Count < 1)
        {
            ss += $" found no valid [{tagoverride}] instances offered by Furnitures from chara[{chara.FirstName}] currenthour[{currentHour}], checkBlacklist[{filter.checkBlacklist}]";
            if (s != null) s.Add(ss);
            return new List<Job_Furniture>();
        }


        var bedPriority = BedPreferenceUtility.GetEffectivePriority(chara);
        for (int i = possibleJobs.Count - 1; i >= 0; i--)
        {
            var j = possibleJobs[i];
            if (!BedPreferenceUtility.Allows(bedPriority, j)) { possibleJobs.RemoveAt(i); continue; }
            if (filter.skipPrivateRoom && j.ParentRoom.isRoomPrivate)
            {
                ss += $"\n{j.DisplayName} removed due to room private {j.ParentRoom.isRoomPrivate} and skipprivate {filter.skipPrivateRoom}";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (filter.respectRoomGender && j.ParentRoom.IsOppositeSex(chara))
            {
                ss += $"\n{j.DisplayName} removed due to room {j.ParentRoom.RefID} gender preference {j.ParentRoom.GenderPreference} and filter.respectRoomGender true";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (restrictRoomList != null && (j.ParentRoom == null || !restrictRoomList.Contains(j.ParentRoom.RefID)))
            {
                ss += $"\n{j.DisplayName} removed due to room {(j.ParentRoom == null ? "null" : j.ParentRoom.RefID)} match with restrictRoomList {String.Join(" ", restrictRoomList)}";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (prisonArea != null && !prisonArea.Allows(j))
            {
                ss += $"\n{j.DisplayName} removed: outside {chara.FirstName}'s prison area";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (!FactionUtility.TryValidateInstances(j, chara))
            {
                ss += $"\n{j.DisplayName} removed due to chara {(chara.FirstName)} not passing validation check";
                possibleJobs.RemoveAt(i);
                continue;
            }
            ss += $"\n{j.DisplayName} in {j.ParentRoom.DisplayNameShort} passed all validation, get to ValidPaths";
        }

        //bool result = FactionUtility.GetValidPaths(ref possibleJobs, chara, ref ss, !shortestPathOnly);

        if (preferredBedType == null)
            preferredBedType = FactionUtility.GetPreferredBedTypeForQuery(chara, comIDOverride, tagoverride);
        if (FactionUtility.GetValidPathsWithHeuristic(ref possibleJobs, chara, heuristic, maxCount, ref ss, preferredBedType))
        {
            if (s != null) s.Add(ss);
            return possibleJobs;
        }
        else
        {
            if (chara.isImprisoned) Debug.Log($"Prisoner {chara.CallName} no validpaths");
            //Debug.Log("GetValidPaths failed after " + (DateTime.Now - startTime).TotalNanoseconds + "ms");
            return new List<Job_Furniture>();
        }

    }

    [JsonProperty] protected int rallyJobID = -1;
    protected Job_MoveLocation _rallyJob = null;
    [JsonIgnore]
    public Job_MoveLocation FactionRallyJob
    {
        get
        {
            if (_rallyJob == null && this.MainExit != null)
            {
                if (rallyJobID == -1)
                {
                    _rallyJob = new Job_MoveLocation();
                    _rallyJob.FactionOwner = this;
                    rallyJobID = scr_System_CampaignManager.current.Register(_rallyJob);
                }
                else
                {
                    _rallyJob = scr_System_CampaignManager.current.FindJobInstanceByID(rallyJobID) as Job_MoveLocation;
                }
            }
            return _rallyJob;
        }
    }

    [JsonIgnore] public Manageable Faction { get { return null; } }
    [JsonIgnore]
    public string ExpeditionName
    {
        get
        {
            return this.Job.ExpeditionName;
        }
    }

    [JsonIgnore] public bool CanStartExpedition { get { return this.Job.Expedition != null && GetAvailability(out string tootlip) == PartyAvailability.Inactive; } }
    [JsonIgnore] public bool CanResolveExpedition { get { return this.Job.Expedition != null && this.Job.isActive; } }
    public void SetExpedition(ExpeditionInstance exp)
    {
        this.Job.SetExpedition(exp);
        this._recurringCooldown = 0;
        this._recurringTicked = false;
    }
    /// <summary>
    /// The expedition definition whose schedule (Expedition.followSchedule) this non-player (MIA) party keeps; null = a
    /// player party, or no schedule (members stay on the job until exhausted).
    /// </summary>
    [JsonIgnore] public Expedition ScheduleExpedition
    {
        get
        {
            if (this.isPlayerFaction) return null;
            var def = this.Job?.Expedition?.Base;
            return def != null && def.followSchedule ? def : null;
        }
    }

    [JsonIgnore]
    public bool isMealHour { get { return isMealHourAt(scr_System_Time.current.getCurrentTime().Hour); } }

    public bool isMealHourAt(int hour)
    {
        var def = ScheduleExpedition;
        if (def != null && def.HasMealHours) return def.mealHours.Contains(hour);
        return this.OwnerFaction.isMealHourAt(hour);
    }

    /// <summary> Active hour of the party's schedule: the scheduled expedition's ActiveHours when set, else the owner faction. </summary>
    public bool IsScheduleActiveHour(int hour)
    {
        var def = ScheduleExpedition;
        if (def != null && def.HasActiveHours) return def.ActiveHours.Contains(hour);
        return this.OwnerFaction.IsActiveHour(hour);
    }
    public bool AllowPassNight = true;
    public int RecurringCooldown = 0;
    public bool IsRecurring = false;
    public bool PrioritizeResting = true;
    public int StartHour = 8;
    [JsonIgnore] public int FinalStartHour
    {
        get
        {
            if (this.Job.Expedition == null || !this.Job.Expedition.Base.HasStartHour) return StartHour;
            return this.Job.Expedition.Base.ForceStartHour;
        }
    }

    bool _cachedSleepHours = false;
    List<int> _sleepHours = new List<int>();
    [JsonIgnore]
    public List<int> SleepHours
    { get
        {
            if (!_cachedSleepHours)
            {
                _sleepHours.Clear();
                _sleepHours = ComputeSleepHours_new();
                /*
                var maxSleepHour = 0;
                foreach (var i in this.ManagedChara) maxSleepHour = Math.Max(maxSleepHour, i.Stats.SleepHours);
                var home = this.OwnerFaction;
                var homeSleeHour = (home == null || !home.HasDayNight) ? 22 : home.NightStartHour;

                for (int j = 0; j < maxSleepHour; j++)
                {
                    _sleepHours.Add((homeSleeHour + j) % 24);
                }*/
            }
            return _sleepHours;
        } }

    private List<int> ComputeSleepHours_new()
    {
        var home = this.OwnerFaction;
        int wakeHour = (home != null && home.HasDayNight) ? home.DayStartHour : 6;
        // scheduled MIA expedition with its own day: wake at the start of its ActiveHours
        var def = ScheduleExpedition;
        if (def != null && def.ActiveStartHour() >= 0) wakeHour = def.ActiveStartHour();

        int maxSleepHours = 0;
        foreach (var c in ManagedChara) maxSleepHours = Math.Max(maxSleepHours, c.Stats.SleepHours);

        var result = new List<int>();

        // Fill backward from wakeHour: NPC wakes at wakeHour, sleeps the preceding maxSleepHours hours
        for (int i = 1; i <= maxSleepHours; i++) result.Add((wakeHour - i + 24) % 24);

        return result;
    }

    [JsonIgnore] public int FinalDuration
    { get
        {
            List<int> pauseHours = new List<int>();
            pauseHours.AddRange(this.OwnerFaction.mealHours);

            var baseDuration = BaseDuration;

            if (AllowPassNight || baseDuration >= 24) 
            {
                pauseHours.AddRange(SleepHours);

            }
            Utility.DistinctInPlace(pauseHours);
            var error = 0;

            if (pauseHours.Count > 22) error = 999;

            var finalCount = 0;
            var startHour = this.FinalStartHour;

            while (baseDuration > 0 && error < 24)
            {
                if (!pauseHours.Contains(startHour))
                {
                    baseDuration -= 1;
                    error = 0;
                }
                else
                {
                    error++;
                }
                finalCount++;
                startHour = (startHour + 1) % 24;
            }

            return error >= 24 ? 999 : finalCount;
        }
    }
    [JsonIgnore]
    public int BaseDuration
    {
        get
        {
            var baseDuration = this.Job.Expedition == null ? 0 : this.Job.Expedition.Base.DurationHour;
            return baseDuration;
        }
    }


    [JsonProperty] protected int _recurringCooldown = 0;
    // Keyed by ExpEvents.eventID; survives expedition changes and save/load.
    [JsonProperty] protected Dictionary<string, int> explorationEventCooldowns = new Dictionary<string, int>();

    public bool HasExplorationEventCooldown(string eventID)
    {
        return !string.IsNullOrEmpty(eventID)
            && explorationEventCooldowns.TryGetValue(eventID, out var hours) && hours > 0;
    }

    public void StartExplorationEventCooldown(string eventID, int hours)
    {
        if (string.IsNullOrEmpty(eventID) || hours <= 0) return;
        explorationEventCooldowns[eventID] = hours;
    }

    /// <summary>Called by the owning faction once per world-hour boundary, including while the party is inactive.</summary>
    public void OnHourUpdate()
    {
        foreach (var eventID in explorationEventCooldowns.Keys.ToList())
        {
            int hours = explorationEventCooldowns[eventID] - 1;
            if (hours <= 0) explorationEventCooldowns.Remove(eventID);
            else explorationEventCooldowns[eventID] = hours;
        }
    }

    [JsonProperty] protected bool _recurringTicked = false;
    public void ExpeditionEnd()
    {
        this._recurringCooldown = this.RecurringCooldown;
        // clear all prisoners
        var list = charaGuestStatus.Keys.ToList();
        foreach(var i in list)
        {
            if (charaGuestStatus.TryGetValue(i, out var status) && FactionUtility.TryGetMemberType(status, out var s2) && s2.isPurgedOnPartyCleanup)
            {
                var c = scr_System_CampaignManager.current.FindInstanceByID(i);
                RemoveFromFaction(c);
                // the captive is handed over to the faction (Docs/Prison/Plan_PrisonRework.md §5.3a): the player's faction
                // asks what to do with them (keep as prisoner with a free cell / no cell: release as member / ...); an NPC
                // faction just gives them a free cell
                if (s2.isPrisoner && c != null && PrisonUtility.IsPrisonerOf(c, OwnerFaction))
                {
                    if (OwnerFaction.FactionOwnerRoot.isPlayerFaction) FactionUtility.SendImprisonEvent(OwnerFaction, c);
                    else PrisonUtility.TryAutoAssignCell(OwnerFaction, c);
                }
            }
        }
        // clear all temporaryactors
        var list2 = new List<int>( scr_System_CampaignManager.current.Map.CharaInRoom(this.Room.RefID));
        //Debug.LogError($"ExpeditionEnd clearing room actor {String.Join("|", list2)}");
        foreach (int charaRef in list2)
        {
            var c = scr_System_CampaignManager.current.FindInstanceByID(charaRef);

            if (c.isTemporaryActor && (c.CurrentJob == null || c.CurrentJobRefID == -1) && !c.FactionManager.HasPlayerFaction)
            {
                Debug.LogError($"Detected chara {c.CallName} inside {this.FullFactionDisplayName}, unregistering");
                scr_System_CampaignManager.current.Unregister(c);
            }
            else
            {
                Debug.LogError($"ERROR character {c.CallName} stuck inside {this.FullFactionDisplayName}");
            }
        }
    }

    /// <summary>
    /// Use this on AI factions generated during events for MIA and kidnappings<br/>
    /// Remember to register actor before next update cycle, otherwise the job will set status to off due to no actor
    /// </summary>
    /// <returns></returns>
    public void ForceStartExpedition()
    {
        ForceStartExpedition(true);
    }

    internal void ForceStartExpedition(bool runBeginEvent, bool preserveResults = false)
    {
        if (!preserveResults) this.Job.ExpeditionResults.Clear();
        this._recurringTicked = true;
        Job.RemainingMinutes = Job.Expedition.Base.DurationHour > 0 ? Job.Expedition.Base.DurationHour * 60 : -1;
        Job.status = Job_Expedition.ExpeditionStatus.active;
        // MIA location extras (Expedition.campFurniture / provisions), removed again when the expedition is replaced or cleared
        Job.ApplyExpeditionAdditions();
        if (runBeginEvent) ExpeditionUtility.StartBeginEvent(Job);
    }

    internal static bool CanFightWhenAwake(Character_Trainable c)
    {
        if (c == null) return false;
        if (c.canFight) return true;
        return c.isSleeping && !c.isTimeStopped && (c.Stats?.HP == null || c.Stats.HP.Value > 0);
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="forceStart">Only use this on AI factions</param>
    /// <returns></returns>
    public bool TryStartExpedition()
    {
        if (_recurringCooldown <= 0 && !this._recurringTicked)
        {
            this.Job.ExpeditionResults.Clear();
            this._recurringTicked = true;

            var cannotFightNames = new List<string>();
            var cannotFightCharas = new List<Character_Trainable>();
            foreach (var c in this.ManagedChara)
            {
                if (this.charaPartyComposition.ContainsKey(c.RefID) && !CanFightWhenAwake(c))
                {
                    cannotFightNames.Add(c.FirstName);
                    cannotFightCharas.Add(c);
                }
            }
            if (cannotFightCharas.Count > 0)
            {
                string reason = LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_cannotFight");
                var details = new List<string>();
                foreach (var name in cannotFightNames)
                    details.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_member_blocked")
                        .Replace("$name$", name)
                        .Replace("$reason$", reason));
                string detailText = String.Join("、", details);
                this.Job.AddResult(
                    LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_cancel_cannotFight")
                        .Replace("$names$", String.Join("、", cannotFightNames)),
                    new List<string>(),
                    cannotFightCharas);
                this.Job.PostPlayerExpeditionLog(
                    LocalizeDictionary.QueryThenParse("ui_management_expedition_mainLog_musterFailed")
                        .Replace("$party$", this.FactionDisplayName)
                        .Replace("$expName$", this.Job.ExpeditionName)
                        .Replace("$details$", detailText));
                return false;
            }

            Job.RemainingMinutes = Job.Expedition.Base.DurationHour > 0 ? Job.Expedition.Base.DurationHour * 60 : -1;
            return true;
        }
        else if (!this._recurringTicked)
        {
            this._recurringCooldown -= 1;
            this._recurringTicked = true;
        }
        return false;
    }

    public void OnDayUpdate_0()
    {
        this._recurringTicked = false;
    }

    bool _cache_isplayerFaction_result = false;
    bool _cached_isplayerFaction = false;

    [JsonIgnore] public bool isPlayerFaction { get {
            return this.OwnerFaction.isPlayerFaction; } }

    [JsonIgnore] public bool isPlayerRelatedFaction
    {
        get
        {
            if (this.OwnerFaction.isPlayerFaction) return true;
            if (!_cached_isplayerFaction)
            {
                _cache_isplayerFaction_result = false;
                foreach (var i in this.charaGuestStatus.Keys)
                {
                    if (_cache_isplayerFaction_result) break;
                    var c = scr_System_CampaignManager.current.FindInstanceByID(i);
                    foreach (var m in c.FactionManager.Factions)
                    {
                        if (m.isPlayerFaction)
                        {
                            _cache_isplayerFaction_result = true;
                            break;
                        }
                    }
                }
            }
            return _cache_isplayerFaction_result;
        }
    }


    public MemberType GetMemberType(Character_Trainable c)
    {
        if (charaGuestStatus.TryGetValue(c.RefID, out var guestStatus)) return FactionUtility.GetMemberType(guestStatus);
        else return FactionUtility.MemberType_None;
    }



    // -- Can* stubs: compile-only for now, no logic and no callers wired up yet -- //
    public bool CanRescue(Character_Trainable c, MemberType prevStatus, out MemberType newstatus)
    {
        //return the status target character should have (the final status), not the temporary rescued status
        newstatus = GetMemberType(c);
        if (newstatus == FactionUtility.MemberType_None) newstatus = FactionUtility.MemberType_Member;
        return prevStatus.isPrisoner;
    }
    public bool CanTransfer(Character_Trainable c, MemberType prevStatus, out MemberType newstatus)
    {
        newstatus = GetMemberType(c);
        if (newstatus == FactionUtility.MemberType_None) newstatus = prevStatus;
        return prevStatus.canBeTransferred;
    }
    public bool CanCapture(Character_Trainable c, MemberType prevStatus, out MemberType newstatus)
    {
        newstatus = GetMemberType(c);
        if (newstatus == FactionUtility.MemberType_None)
        {
            newstatus = FactionUtility.MemberType_Prisoner;
            return true;
        }
        else return false;
    }
    public bool CanLiberate(Character_Trainable c, MemberType prevStatus, out MemberType newstatus)
    {
        newstatus = GetMemberType(c);
        if (newstatus == FactionUtility.MemberType_None) return prevStatus.isPrisoner;
        else return false;
    }
    public bool CanConvert(Character_Trainable c, MemberType prevStatus, out MemberType newstatus)
    {
        newstatus = GetMemberType(c);
        if (newstatus == FactionUtility.MemberType_None)
        {
            if (prevStatus.memberConvertTarget != "")
            {
                newstatus = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(prevStatus.memberConvertTarget);
                return newstatus != null;
            }
            else return false;
        }
        else return false;
    }

    public PartyAvailability GetAvailability(out string tooltip)
    {
        if (isActive)
        {
            tooltip = LocalizeDictionary.QueryThenParse("ui_management_partyAvailability_active");
            return PartyAvailability.Active;
        }

        tooltip = "";
        List<string> ttips = new List<string>();
        if (this.ManagedRefs.Count < 1)
        {
            tooltip = LocalizeDictionary.QueryThenParse("ui_management_partyAvailability_nomember");
            return PartyAvailability.Unavailable;
        }
        bool canAct = true;
        foreach(var i in this.ManagedChara)
        {
            if (i.Stats != null && i.Stats.isConsciousnessUnconscious && !i.isSleeping)
            {
                canAct = false;
                ttips.Add(LocalizeDictionary.QueryThenParse("ui_management_partyAvailability_cannotAct").Replace("$name$", i.FirstName));
            }
            else if (i.FactionManager.CurrentActiveParty != null && i.FactionManager.CurrentActiveParty != this)
            {
                canAct = false;
                ttips.Add(LocalizeDictionary.QueryThenParse("ui_management_partyAvailability_occupied").Replace("$name$", i.FirstName));
            }
        }
        if (!canAct)
        {
            tooltip = String.Join("\n", ttips);
            return PartyAvailability.Unavailable;
        }
        else
        {

            tooltip = LocalizeDictionary.QueryThenParse("ui_management_partyAvailability_inactive");
            return PartyAvailability.Inactive;
        }
    }

    /// <summary>
    /// Use GetAvailability for failure tooltip
    /// </summary>
    [JsonIgnore]
    public PartyAvailability Availability { get {
            return GetAvailability(out var s); 
        } }


    [JsonIgnore]
    public bool isActive { get
        {
            return Job != null && Job.isActive;
        } }
    [JsonIgnore]
    public bool hasExpeditionSet
    {
        get
        {
            return Job != null && Job.Expedition != null;
        }
    }

    public string ID;

    [JsonProperty]
    protected string ownerFactionID = "";
    Manageable _ownerFaction = null;

    [JsonIgnore]
    public Manageable OwnerFaction
    {
        get
        {
            if (_ownerFaction == null) _ownerFaction = scr_System_CampaignManager.current.FindFactionByID(ownerFactionID);
            return _ownerFaction;
        }
        set
        {
            _ownerFaction = value;
            ownerFactionID = _ownerFaction == null ? "" : _ownerFaction.ID;
        }
    }

    public enum PartyComposition
    {
        none,
        frontline,
        backline
    }

    public PartyComposition GetTeamComp(int refID)
    {
        if (this.charaPartyComposition.TryGetValue(refID, out var value)) return value;
        return PartyComposition.none;
    }
    public void SetTeamComp(int refID, PartyComposition value)
    {
        this.charaPartyComposition[refID] = value;
    }

    protected void InternalUpdate()
    {
        _managedChara = null;
        _cached_isplayerFaction = false;
        _cachedSleepHours = false;
    }



    /// <summary>
    /// Can also be used to change guest status
    /// </summary>
    /// <param name="c"></param>
    /// <param name="guestStatus"></param>
    public void AddToFaction(Character_Trainable c, MemberType guestStatus, bool sendEvent = true)
    {
        // a parent MemberType is never held: joining as it joins as its first child
        guestStatus = guestStatus?.ResolveJoinTarget();
        // a new imprisonment = entering a prisoner type from a non-prisoner one (Docs/Prison/Plan_PrisonRework.md §5.2)
        bool wasPrisoner = charaGuestStatus.TryGetValue(c.RefID, out var previousID) && FactionUtility.GetMemberType(previousID)?.isPrisoner == true;
        //c.AddToFaction(this);
        if (!charaGuestStatus.ContainsKey(c.RefID)) charaGuestStatus.Add(c.RefID, guestStatus.ID);
        else charaGuestStatus[c.RefID] = guestStatus.ID;

        if (!charaPartyComposition.ContainsKey(c.RefID)) charaPartyComposition.Add(c.RefID, PartyComposition.frontline);
        // no membertype wardrobe key here: in a party only the party's own wardrobe counts (memberOutfits)

        // set manager roles
        if (!OwnerFaction.ManagedChara.Contains(c)) OwnerFaction.AddToFaction(c, guestStatus, false);

        if (sendEvent && guestStatus.isPrisoner && !wasPrisoner)
        {
            FactionUtility.SendImprisonEvent(this, c);
            if (this.Job.isActive)
            {
                var sss = "$names$ captured $target$".Replace("$target$", c.FirstName);
                this.Job.AddResult(sss, new List<string>(), this.Job.Actors, true);
            }
        }

        c.FactionManager.AddPartyTracker(this);
        InternalUpdate();

        // Roster membership can newly put a fixed gathering hour in scope (or the party may
        // already be queued/gathering) - let c immediately re-plan around it rather than
        // waiting for the next hourly tick. See FactionUtility.TryGetPartyGatheringOverride.
        var scheduleRefreshMsg = new List<string>();
        c.FactionManager.UpdateSchedule(ref scheduleRefreshMsg);
        if (isPlayerFaction && Job != null && (Job.status == Job_Expedition.ExpeditionStatus.queued || Job.status == Job_Expedition.ExpeditionStatus.gathering))
            RecreationUtility.WakeForExpeditions(c);
    }

    // ---------------- party wardrobe ---------------- //
    // One outfit per member, worn while the character is in this party (Character_Wardrobe.WardrobeParty) - nothing else
    // of the character's wardrobe applies then. Lives and dies with the party (party IDs get reused after a party is
    // removed, so nothing of it is stored on the character but OutfitKey as the active key).

    [JsonProperty] protected Dictionary<int, OutfitSet> memberOutfits = new Dictionary<int, OutfitSet>();

    /// <summary> the wardrobe key of this party's outfits (party IDs are reused, the job's refID is unique while the party lives) </summary>
    [JsonIgnore] public string OutfitKey { get { return "@party:" + (Job != null ? Job.RefID : -1); } }

    /// <summary> c's outfit in this party, or null (c then wears the default clothes) </summary>
    public OutfitSet GetOutfit(Character_Trainable c)
    {
        if (c == null || memberOutfits == null) return null;
        return memberOutfits.TryGetValue(c.RefID, out var o) ? o : null;
    }

    /// <summary> set c's outfit in this party (a copy, keyed OutfitKey, worn anywhere). Applies at c's next change. </summary>
    public void SetOutfit(Character_Trainable c, OutfitSet outfit)
    {
        if (c == null || outfit == null) return;
        if (memberOutfits == null) memberOutfits = new Dictionary<int, OutfitSet>();
        var copy = outfit.Clone();
        copy.key = OutfitKey;
        copy.limitToLocaleFaction = false;
        memberOutfits[c.RefID] = copy;
        c.Wardrobe?.NotifyOutfitEdited(copy.key);
    }

    public void RemoveOutfit(Character_Trainable c)
    {
        if (c == null || memberOutfits == null) return;
        if (memberOutfits.Remove(c.RefID)) c.Wardrobe?.NotifyOutfitEdited(OutfitKey);
    }

    /// <summary> c's party outfit before the last SetOutfitKeepPrevious (event ApplyPartyOutfit); a null value = she had none </summary>
    [JsonProperty] protected Dictionary<int, OutfitSet> previousMemberOutfits = new Dictionary<int, OutfitSet>();

    /// <summary> SetOutfit, keeping the outfit it replaces (one level) for RevertOutfit </summary>
    public void SetOutfitKeepPrevious(Character_Trainable c, OutfitSet outfit)
    {
        if (c == null || outfit == null) return;
        if (previousMemberOutfits == null) previousMemberOutfits = new Dictionary<int, OutfitSet>();
        var current = GetOutfit(c);
        previousMemberOutfits[c.RefID] = current?.Clone();
        SetOutfit(c, outfit);
    }

    /// <summary> puts back the outfit kept by SetOutfitKeepPrevious (none kept = she had no party outfit). False if nothing was kept. </summary>
    public bool RevertOutfit(Character_Trainable c)
    {
        if (c == null || previousMemberOutfits == null || !previousMemberOutfits.TryGetValue(c.RefID, out var previous)) return false;
        previousMemberOutfits.Remove(c.RefID);
        if (previous != null) SetOutfit(c, previous);
        else RemoveOutfit(c);
        return true;
    }

    [JsonProperty] protected bool _remove_dirty = false;
    protected bool DeletingBlocker = false;
    /// <summary> CleanupDetection removed this party (room and inventory are gone) </summary>
    [JsonIgnore] public bool isDeleted { get { return DeletingBlocker; } }
    public void RemoveFromFaction(Character_Trainable c)
    {
        if (c == null) return;
        charaGuestStatus.Remove(c.RefID);
        memberOutfits?.Remove(c.RefID);
        previousMemberOutfits?.Remove(c.RefID);

        // c may still think this is their active party (e.g. UI-driven roster removal
        // does not route through Character_Factions.RemoveFromParty), which would let
        // CurrentActiveParty keep resolving to this party and re-draft c into it.
        //if (c.FactionManager.CurrentParty == this) c.FactionManager.CurrentParty = null;

        c.FactionManager.RemovePartyTracker(this);
        InternalUpdate();

        // Leaving the roster may release a gathering-hour commitment - re-plan immediately.
        var scheduleRefreshMsg = new List<string>();
        c.FactionManager.UpdateSchedule(ref scheduleRefreshMsg);

        if (DeletingBlocker) return;
        CleanupDetection();
    }

    bool returningHiddenPoolWorkers = false;

    [JsonProperty] List<int> retiringHiddenCast = new List<int>();
    [JsonProperty] bool hiddenCastRetirementPending = false;
    [JsonIgnore] public bool HasRetiringHiddenCast { get { return hiddenCastRetirementPending || retiringHiddenCast.Count > 0; } }

    internal List<PartyMemberSnapshot> SnapshotMembers()
    {
        return charaGuestStatus.Select(member => new PartyMemberSnapshot { charaRef = member.Key, memberTypeID = member.Value }).ToList();
    }

    internal void MarkPreviousHiddenCastForRetirement()
    {
        // An active intro may not have retained its borrowed workers yet. The barrier must survive that empty roster.
        hiddenCastRetirementPending = true;
        foreach (var c in ManagedChara)
            if (c != null && !string.IsNullOrEmpty(c.fallbackPoolID) && GetMemberType(c)?.isHidden == true
                && !retiringHiddenCast.Contains(c.RefID)) retiringHiddenCast.Add(c.RefID);
    }

    // Pending packages can scope hidden members only when they start. Keep the old roster intact until those
    // scenes finish, and delay the replacement intro rather than letting two stays' casts mix in that scope.
    internal bool HasSceneReferences()
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return true;
        var parties = campaign.Factions.SelectMany(f => f.SubFactions).Concat(new[] { this }).Distinct();
        foreach (var party in parties)
            foreach (var entries in party.Job.ExpeditionResults.Values)
                foreach (var entry in entries)
                    if ((entry.unresolved != null && !entry.unresolved.isResolved && (party == this || ExpeditionUtility.ReferencesParty(entry.unresolved, this, retiringHiddenCast)))
                        || (entry.pendingSilent != null && (party == this || ExpeditionUtility.ReferencesParty(entry.pendingSilent, this, retiringHiddenCast)))) return true;
        var events = scr_UpdateHandler.current?.EventHandler?.activeEvents;
        if (events != null && events.Any(ev => ExpeditionUtility.ReferencesParty(ev, this, retiringHiddenCast))) return true;
        return ExpeditionSilentRunner.IsUsingParty(this);
    }

    internal bool TryRetirePreviousHiddenCast()
    {
        if (!HasRetiringHiddenCast) return true;
        if (HasSceneReferences()) return false;
        var workers = retiringHiddenCast.Select(id => scr_System_CampaignManager.current.FindInstanceByID(id))
            .Where(c => c != null && GetMemberType(c)?.isHidden == true && !string.IsNullOrEmpty(c.fallbackPoolID)).ToList();
        if (workers.Any(c => c.CurrentJob != null || (c.InteractionJob != null && c.InteractionJob.isActive))) return false;
        ReturnHiddenPoolWorkers(workers);
        retiringHiddenCast.Clear();
        hiddenCastRetirementPending = false;
        return true;
    }

    public bool CleanupDetection()
    {
        if (isPlayerFaction) return false;
        if (returningHiddenPoolWorkers) return false;
        ReturnHiddenPoolWorkers();

        bool delete = true;
        foreach (var i in ManagedRefs)
        {
            var cc = scr_System_CampaignManager.current.FindInstanceByID(i);
            if (cc == null) continue;   // chara already deleted
            if (!cc.isTemporaryActor || cc.FactionManager.HasPlayerFaction || cc.CurrentJob != null)
            {
                delete = false;
                break;
            }
        }

        if (delete && HasSceneReferences()) return false;
        if (delete)
        {
            DeletingBlocker = true;
            actorTagContexts?.Clear();
            Debug.Log($"Cleanup: Removing Subfaction {this.FullFactionDisplayName}");
            for (int i = this.ManagedRefs.Count - 1; i >= 0; i--)
            {
                var cc = scr_System_CampaignManager.current.FindInstanceByID(this.ManagedRefs[i]);
                if (cc == null) continue;
                this.ManagedRefs.RemoveAt(i);
                scr_System_CampaignManager.current.Unregister(cc);
            }
            scr_System_CampaignManager.current.Unregister(Job);
            scr_System_CampaignManager.current.UnregisterRoom(MainExit.RefID);
            Inventory.Destroy();
            this.OwnerFaction.RemoveSubfaction(this);
            return true;
        }
        else return false;

    }

    /// <summary>
    /// A hidden pooled worker (an intro's cast - event AddToPartyHidden) is no temporary actor, so it would keep the party
    /// alive once the captives are gone (and a temporary one would be deleted with it). When everyone left is such a
    /// worker or a removable temporary actor, the workers leave the party - and the hidden membership of the owner faction
    /// the party gave them - and go back to their pool (FallbackWorkerManager.ReleaseToPool). Called by CleanupDetection.
    /// </summary>
    void ReturnHiddenPoolWorkers()
    {
        var pooled = new List<Character_Trainable>();
        foreach (var i in ManagedRefs)
        {
            var cc = scr_System_CampaignManager.current.FindInstanceByID(i);
            if (cc == null) continue;
            if (!string.IsNullOrEmpty(cc.fallbackPoolID) && GetMemberType(cc)?.isHidden == true)
            {
                pooled.Add(cc);
                continue;
            }
            // someone real is still here (same test as the deletion below)
            if (!cc.isTemporaryActor || cc.FactionManager.HasPlayerFaction || cc.CurrentJob != null) return;
        }
        if (pooled.Count == 0) return;
        if (HasSceneReferences()) return;
        if (pooled.Any(c => c.CurrentJob != null || (c.InteractionJob != null && c.InteractionJob.isActive))) return;

        ReturnHiddenPoolWorkers(pooled);
    }

    void ReturnHiddenPoolWorkers(List<Character_Trainable> pooled)
    {
        returningHiddenPoolWorkers = true;
        try
        {
            foreach (var w in pooled)
            {
                w.FactionManager.RemoveFromParty(this);
                RemoveFromFaction(w);
                if (OwnerFaction != null && OwnerFaction.isManagedChara(w.RefID) && OwnerFaction.GetMemberType(w)?.isHidden == true)
                    OwnerFaction.RemoveFromFaction(w);
            }
        }
        finally { returningHiddenPoolWorkers = false; }
        foreach (var w in pooled) FallbackWorkerManager.ReleaseToPool(w);
    }


    public List<Job_Furniture> GetValidJobs_Jobs(Character_Trainable chara, int currentHour, ref string s)
    {
        return new List<Job_Furniture>();
    }

    /// <param name="allDistances">keep every pathable target, not only those at the nearest distance (callers ranking by something else)</param>
    public List<Job_CharaCOM> GetValidCharaCOMByTag(Character_Trainable chara, string tag, ref string ss, bool restrainedOnly = true, bool allDistances = false)
    {
        List<Job_CharaCOM> possibleJobs = new List<Job_CharaCOM>();
        foreach (var i in ManagedChara)
        {
            if (i.RefID != chara.RefID &&
                !FurnitureOccupancyUtility.IsInCarry(i) &&   // carrying / being carried (携带): not sought out
                MapUtility.CanReachToInteract(chara, i) &&   // never across a divider: a mover goes in, one who can't move stays in scope
                (scr_System_CentralControl.current.CanInteractWith(chara.RefID, i.RefID)) &&
                (!restrainedOnly || i.isImprisoned || i.isRestrained) &&
                (i.InteractionJob.HasAvailableCOMwithCOMTags(new List<string>() { tag }))
                )
            {
                possibleJobs.Add(i.InteractionJob);
            }
        }

        // one who can't move only found targets in its own room and scope - nothing to path
        if (!chara.canMove) return possibleJobs;
        if (GetValidPaths(ref possibleJobs, chara, ref ss, false, allDistances))
        {
            return possibleJobs;
        }
        else return new List<Job_CharaCOM>();
    }

    protected bool GetValidPaths(ref List<Job_CharaCOM> possibleJobs, Character_Trainable chara, ref string s, bool randInsteadofShortest = false, bool allDistances = false)
    {
        string ss = "";
        List<int> rooms = new List<int>();
        foreach (var x in possibleJobs) rooms.Add(x.ParentRoom.RefID);
        SortedDictionary<int, Dictionary<int, IEnumerable<TaggedEdge<int, Door_Instance>>>> sortedList = scr_System_CampaignManager.current.Map.FilterValidPathsOptimized(chara, rooms, randInsteadofShortest);
        Dictionary<int, IEnumerable<TaggedEdge<int, Door_Instance>>> list;
        if (allDistances)
        {
            list = new Dictionary<int, IEnumerable<TaggedEdge<int, Door_Instance>>>();
            foreach (var bucket in sortedList.Values)
                foreach (var kv in bucket) list[kv.Key] = kv.Value;
        }
        else list = sortedList.Count > 0 ? sortedList.Last().Value : new Dictionary<int, IEnumerable<TaggedEdge<int, Door_Instance>>>();
        possibleJobs = possibleJobs.FindAll(x => list.ContainsKey(x.ParentRoom.RefID));

        for (var i = possibleJobs.Count - 1; i >= 0; i--)
        {

            // just in case thing is not pathable
            IEnumerable<TaggedEdge<int, Door_Instance>> path = list[possibleJobs[i].ParentRoom.RefID];
            if (path != null || scr_System_CampaignManager.current.Map.FindRoomByChara(chara.RefID).RefID == possibleJobs[i].ParentRoom.RefID)
            {
                // continue
            }
            else
            {
                possibleJobs.RemoveAt(i);

                var a = scr_System_CampaignManager.current.Map.FindRoomByChara(chara.RefID);
                var b = possibleJobs[0].ParentRoom;
                ss += " found no pathable job instances from [" + a.RefID + " " + a.DisplayName + "] to [" + b.RefID + " " + b.DisplayName + "]";
                if (s != null) s += ss;
            }
        }

        if (possibleJobs.Count > 0)
        {
            //s += " setting job instance to " + possibleJobs[0].RefID + " with coms [" + String.Join(",", possibleJobs[0].allusableCOMStrings) + "]in room " + possibleJobs[0].ParentRoom.DisplayName;
            //chara.ChangeCurrentJob(possibleJobs[0]);
            return true;
        }
        else
        {
            ss += " possibleJobs.Count <= 0";
            if (s != null) s += ss;
            return false;
        }
    }



    [JsonIgnore]
    public Dictionary<int, List<int>> ManagedRooms { get { return this.managedRoomRefs; } }
    [JsonIgnore] public Dictionary<COM, List<Job_Furniture>> NonjobPosts { get { return this.nonjobPosts; } }

    

    public void NotifyFurnitureChange(Room_Instance room)
    {
        RefreshRoomJobs();
    }

    public void RemoveJobPost(Job_Furniture job)
    {
        foreach (var com in job.allusableCOMs)
        {
            if (nonjobPosts.TryGetValue(com, out var nlist)) nlist.RemoveAll(x => x.RefID == job.RefID);
            if (jobPosts.TryGetValue(com, out var jlist)) jlist.RemoveAll(x => x.RefID == job.RefID);
        }
    }

    /// <summary>
    /// Remove C from job unresolved results, remove from job, and internalUpdate
    /// </summary>
    /// <param name="c"></param>
    /// <param name="kidnapLoc"></param>
    public void NotifyCharaKidnapped(Character_Trainable c, Manageable_Party kidnapLoc, bool messageLoggin = true)
    {
        if (kidnapLoc != this)
        {
            if (messageLoggin) this.Job.AddResult(LocalizeDictionary.QueryThenParse("ui_management_expedition_notifyCharaMIA").Replace("$location$", kidnapLoc.FactionDisplayName), new List<string>(), new List<Character_Trainable>() { c });
        }

        this.Job.MarkMemberMIA();
        this.Job.RemoveActor(c.RefID);
        InternalUpdate();
        //Debug.Log($"NotifyCharaKidnapped {c.CallName}, status {this.Job.status}, actors[{String.Join("|", this.Job.actorRefID)}], actorInRoom[{String.Join("|", scr_System_CampaignManager.current.CharaInRoom(MainExit.RefID))}] ");
        this.Job.UpdateStatus(-1, -1, false);
        foreach(var home in c.FactionManager.HomeFactions)
        {
            home.NotifyCharaKidnapped(c);
        }
    }

    public List<int> RoomOwners(int roomRef)
    {
        return this.ManagedRefs;
    }

    public bool skipTryGetJob(Character_Trainable c)
    {
        if (charaGuestStatus.TryGetValue(c.RefID, out var status) && FactionUtility.TryGetMemberType(status, out var status2))
        {
            return status2.isHidden;
        }
        else return false;
    }
    public bool isPrisoner(Character_Trainable c)
    {
        return isPrisoner(c.RefID);
    }
    public bool isPrisoner(int c)
    {
        if (charaGuestStatus.TryGetValue(c, out var status) && FactionUtility.TryGetMemberType(status, out var status2))
        {
            return status2.isPrisoner;
        }
        else return false;
    }

    public RelationshipType GetRelationshipBetween(int self, int target, out bool isA, bool silent = false)
    {
        isA = false;
        if (!ManagedRefs.Contains(self) || !ManagedRefs.Contains(target))
        {
            if (FactionOwnerRoot.ID == "AlwaysHostile")
            {
                return FactionOwnerRoot.Relationship_Enemy;
            }
            else
            {

                return null;
            }
        }

        if (charaGuestStatus.TryGetValue(self, out var selfStatus) && charaGuestStatus.TryGetValue(target, out var targetStatus)
            && FactionUtility.GetMemberType(selfStatus).GetRelationshipWithType(FactionUtility.GetMemberType(targetStatus), out var dataDrivenRel, out isA))
        {
            return dataDrivenRel;
        }
        isA = false;

        if (isPrisoner(self) && !isPrisoner(target))
        {
            return FactionOwnerRoot.Relationship_Prisoner;
        }
        else if (!isPrisoner(self) && isPrisoner(target))
        {
            isA = true;
            return FactionOwnerRoot.Relationship_Prisoner;
        }
        else return FactionOwnerRoot.GetRelationshipBetween(self, target, out isA, silent);
    }

    public bool isMember(Character_Trainable c)
    {
        return isMember(c.RefID);
    }
    public bool isMember(int refID)
    {
        if (charaGuestStatus.TryGetValue(refID, out var status) && FactionUtility.TryGetMemberType(status, out var status2))
        {
            return status2.isMember;
        }
        else return false;
    }

    [JsonProperty] protected Dictionary<int, PartyComposition> charaPartyComposition = new Dictionary<int, PartyComposition>();
    [JsonProperty] protected Dictionary<int, string> charaGuestStatus = new Dictionary<int, string>();
    [JsonIgnore] public List<int> ManagedRefs { get { return charaGuestStatus.Keys.ToList();}}
    List<Character_Trainable> _managedChara = null;
    [JsonIgnore]
    public List<Character_Trainable> ManagedChara
    {
        get
        {
            if (_managedChara == null)
            {
                _managedChara = new List<Character_Trainable>();
                foreach(var i in this.ManagedRefs) _managedChara.Add(scr_System_CampaignManager.current.FindInstanceByID(i));
            }
            return _managedChara;
        }
    }
    [JsonIgnore]
    public List<Character_Trainable> ManagedChara_Displayables
    {
        get
        {
            return ManagedChara.FindAll(x => !GetMemberType(x).isHidden);
        }
    }
    [JsonProperty] protected Dictionary<int, List<int>> managedRoomRefs = null;
    public Manageable_Party() { }
    public Manageable_Party(Manageable owner, string id)
    {
        OwnerFaction = owner;
        this.ID = id;
        int partyNum = (owner != null ? owner.SubFactions.Count : 0) + 1;
        string nameTemplate = LocalizeDictionary.QueryThenParse("ui_management_expeditions_defaultPartyName", "Expedition Team $num$");
        string candidate = nameTemplate.Replace("$num$", partyNum.ToString());
        if (owner != null)
        {
            while (owner.SubFactions.Exists(p => p != null && p.FactionDisplayName == candidate))
            {
                partyNum++;
                candidate = nameTemplate.Replace("$num$", partyNum.ToString());
            }
        }
        DisplayName = candidate;
        if (owner != null && owner.isPlayerFaction && scr_System_Time.current != null)
        {
            var now = scr_System_Time.current.getCurrentTime();
            StartHour = now.Minute < 30 ? now.Hour : (now.Hour + 1) % 24;
        }
        this._job = new Job_Expedition(this);
        this.innerJobRef = scr_System_CampaignManager.current.Register(this._job);


        _room = new Room_Instance(null, null);
        roomRef = scr_System_CampaignManager.current.Register(_room);

        managedRoomRefs = new Dictionary<int, List<int>>();
        managedRoomRefs.Add(Room.RefID, new List<int>());
        Room.AddFurniture("furniture_camping_site");
        Room.SetFaction(this);// = this;
        //RefreshRoomJobs();

        //if (room.isRoomPrivate) roomOwnerships.Add(room.RefID, new List<int>());

        InternalUpdate();
        RefreshRoomJobs();
    }

    protected void RefreshRoomJobs()
    {
        foreach (var j in Room.Jobs)
        {
            if (!(j is Job_Furniture)) continue;

            //if (!(kvp.Value as Job_Furniture).hasProductionJob) NonProductionJobs.Add(kvp.Value as Job_Furniture);
            foreach (var com in j.allusableCOMs) AddJobPost(com, j as Job_Furniture);
        }
    }

    public void ReEstablishParent(Manageable FactionOwner)
    {
        actorTagContexts?.Clear();
        this.OwnerFaction = FactionOwner;
        this.Inventory.ReEstablishParent(this);
        InternalUpdate();
        RefreshRoomJobs();
    }

    protected void AddJobPost(COM com, Job_Furniture job)
    {
        job.FactionOwner = this;
        //if (!com.requirements.requirement.req_Doers.allowNPC) return; // this one excludes cryosleep so no

        if (!com.comTags.Contains("job"))
        {
            if (!nonjobPosts.ContainsKey(com)) nonjobPosts.Add(com, new List<Job_Furniture>());
            if (nonjobPosts[com].Find(x => x.RefID == job.RefID) == null) nonjobPosts[com].Add(job);
        }
        else
        {
            if (!jobPosts.ContainsKey(com)) jobPosts.Add(com, new List<Job_Furniture>());
            if (jobPosts[com].Find(x => x.RefID == job.RefID) == null) jobPosts[com].Add(job);
        }
    }

    Dictionary<COM, List<Job_Furniture>> nonjobPosts = new Dictionary<COM, List<Job_Furniture>>();
    Dictionary<COM, List<Job_Furniture>> jobPosts = new Dictionary<COM, List<Job_Furniture>>();

    [JsonProperty] protected int roomRef = -1;
    Room_Instance _room = null;
    [JsonIgnore] public Room_Instance Room
    { get
        {
            if (_room == null) _room = scr_System_CampaignManager.current.Map.GetRoomByRef(roomRef);
            return _room;
        } }

    [JsonProperty] protected string DisplayName = "";

    /// <summary>
    /// progress is negative, losing progress is positive
    /// </summary>
    /// <param name="progress"></param>
    /// <param name="relevantActors"></param>
    public void NotifyExpeditionProgress(int progress, List<int> relevantActors = null)
    {
        if (this.Job.Expedition == null)
        {
            Debug.LogError("error job expedition null");
            return;
        }
        // if this notice source is a require-rescue expedition, then cannot rescue self
        Job.Expedition.ModProgress(progress, this.Job.Expedition.Base.CanBeRescued );
       // Debug.Log($"{this.FullFactionDisplayName} modprogress {progress} lock? {this.Job.Expedition.Base.CanBeRescued} expRate [{Job.Expedition.ExploreRate}]");
        var baseExp = this.Job.Expedition.Base;
        if (baseExp.CanRescue && baseExp.keywords.Count > 0 && relevantActors != null && relevantActors.Count > 0)
        {
            var kidnappers = OwnerFaction.KidnapFactions;
            foreach(var k in kidnappers)
            {
                if (k.Job.Expedition == null) continue;
                var kexp = k.Job.Expedition;
                if (!kexp.Base.CanBeRescued) continue;
                if (kexp == this.Job.Expedition) continue;
                if (!Utility.ListContainsLoose(kexp.Base.keywords, baseExp.keywords)) continue;
                if (kexp.ModProgress(progress))
                {
                    string rescueText = LocalizeDictionary.QueryThenParse("ui_management_expedition_rescueEventText");
                    List<string> victimNames = new List<string>();
                    foreach(var c in k.Job.actorRefID)
                    {
                        if (this.FactionOwnerRoot.isManagedChara(c)) victimNames.Add(scr_System_CampaignManager.current.FindInstanceByID(c).CallName);
                    }
                    // send rescue event
                    var r1 = this.Job.AddResult(rescueText.Replace("$victims$",String.Join(",", victimNames)), new List<string>(), relevantActors);
                    var r2 = k.Job.AddResult(LocalizeDictionary.QueryThenParse("ui_management_expedition_rescueReceiverText"), new List<string>(), relevantActors);

                    var package = new SerializableEventPackage();
                    package.eventID = kexp.Base.rescueEventID;
                    package.eventLabel = kexp.Base.rescueEventLabel;

                    package.rescueJobID = k.Job.RefID;
                    ExpeditionUtility.InjectFeatureKeywords(package.AppendStrings, kexp);

                    List<int> party = new List<int>(), frontline = new List<int>(), backline = new List<int>();
                    List<int> victims = new List<int>();
                    foreach (var i in relevantActors)
                    {
                        var actor = scr_System_CampaignManager.current.FindInstanceByID(i);
                        if (actor == null || GetMemberType(actor)?.isHidden == true) continue;
                        party.Add(i);
                        switch (GetTeamComp(i))
                        {
                            case PartyComposition.frontline:
                                frontline.Add(i);
                                break;
                            case PartyComposition.backline:
                                backline.Add(i);
                                break;
                            default: break;
                        }
                    }
                    package.Targets.Add("party", party);
                    package.Targets.Add("teamA_frontline", frontline);
                    package.Targets.Add("teamA_backline", backline);

                    foreach(var i in scr_System_CampaignManager.current.CharaRefsInRoom(k.Room.RefID))
                    {
                        var victim = scr_System_CampaignManager.current.FindInstanceByID(i);
                        if (victim != null && k.GetMemberType(victim)?.isHidden != true && this.FactionOwnerRoot.isMember(i)) victims.Add(i);
                    }

                    package.Targets.Add("victims", victims);
                    // scope target everybody as enemy

                    r1.unresolved = package;
                    // user pref: the rescuing team plays it now, as if its button was clicked (RetryEvent leaves it banked)
                    if (ExpeditionUtility.ImmediateRunEnabled) ExpeditionUtility.RunBankedEventNow(this.Job, r1);

                    // this must not be. on save load these 2 will not be the same thing
                   // r2.unresolved = package;

                }
            }
        }
    }


    [JsonIgnore]
    public string BackgroundImagePath
    {
        get
        {
            return this.Job == null || this.Job.Expedition == null ? "" : this.Job.Expedition.Base.backgroundImagePath;
        }
    }


    [JsonIgnore]
    public string FactionDisplayName
    {
        get
        {
            return DisplayName;
        }
        set
        {
            this.DisplayName = value;
        }
    }

    [JsonIgnore]
    public string FullFactionDisplayName
    {
        get
        {
            return $"{this.OwnerFaction.FactionDisplayName}_{this.FactionDisplayName}";
        }
    }

    [JsonProperty] FactionInventory _inventory = null;
    public FactionInventory Inventory { get {
            if (this._inventory == null) this._inventory = new FactionInventory(this);
            return _inventory; } }


    [JsonProperty] int innerJobRef = -1;

    Job_Expedition _job = null;
    [JsonIgnore]
    public Job_Expedition Job { get
        {
            if (_job == null)
            {
                _job = scr_System_CampaignManager.current.FindJobInstanceByID(innerJobRef) as Job_Expedition;
            }
            return _job;
        } }

    [JsonIgnore] public List<Floor_Instance> ManagedFloors { get { return new List<Floor_Instance>(); } }

    [JsonIgnore]
    public List<Manageable> ConnectedFactions
    {
        get { return new List<Manageable>(); } }

    [JsonIgnore] public Room_Instance MainExit { get { return this.Room; } }

    [JsonIgnore]
    public List<Character_Trainable> Managers{
        get
        {
            var v = new List<Character_Trainable>(OwnerFaction.Managers);
            foreach (var i in this.charaGuestStatus) if (FactionUtility.TryGetMemberType(i.Value, out var status) && status.isManager) v.Add(scr_System_CampaignManager.current.FindInstanceByID(i.Key));
            return v;
        }
    }

    public List<int> GetOwnedRooms(Character_Trainable c)
    {
        if (this.isMember(c) || this.isPrisoner(c)) return new List<int>() { Room.RefID };
        else return null;
    }

    [JsonIgnore] public Manageable FactionOwnerRoot
    {
        get
        {
            return this.OwnerFaction;
        }
    }

    /// <summary>
    /// This gets called every minute
    /// </summary>
    /// <param name="currentHour"></param>
    /// <param name="currentMinute"></param>
    public void Manage(int currentHour, int currentMinute)
    {
        bool allowLazyRefresh = currentMinute % 15 != 0;
        foreach (var kvpair in nonjobPosts)
        {
            foreach (var post in kvpair.Value)
            {
                post.RefreshValidCOMs(allowLazyRefresh);
            }
        }

        foreach (var kvpair in jobPosts)
        {
            foreach (var post in kvpair.Value)
            {
                post.RefreshValidCOMs(false);
            }
        }

        this.Job.UpdateStatus(currentHour, currentMinute);
       // string s = "Faction [" + ID + "] manage at hour [" + currentHour + "]";
       // s += "\n" + Inventory.PrintContent();// + " _ " + String.Join(" ", Inventory.PrintTracker());
    }

}

