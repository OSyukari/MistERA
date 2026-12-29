using Newtonsoft.Json;
using NUnit;
using QuikGraph;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using UnityEngine;

internal sealed class ActorTagContext
{
    [JsonIgnore] internal readonly List<string> Tags = new List<string>(16);
    [JsonIgnore] internal ulong Revision;
}

internal sealed class ActorTagContextCache
{
    [JsonIgnore] private readonly Dictionary<(MemberType, RecreationActivity), Entry> entries =
        new Dictionary<(MemberType, RecreationActivity), Entry>();

    internal ActorTagContext Get(MemberType memberType, RecreationActivity activity, string factionID,
        List<string> factionTags, List<string> localeTags)
    {
        var key = (memberType, activity);
        if (!entries.TryGetValue(key, out var entry))
        {
            // Keep hits stable even at the limit; only a new combination evicts old entries.
            if (entries.Count >= 64) entries.Clear();
            entry = new Entry();
            entries.Add(key, entry);
        }
        return entry.Get(factionID, factionTags, localeTags, memberType?.Tags, activity?.Tags);
    }

    internal void Clear()
    {
        entries.Clear();
    }

    private sealed class Entry
    {
        [JsonIgnore] private readonly ActorTagContext context = new ActorTagContext();
        [JsonIgnore] private int factionCount;
        [JsonIgnore] private int localeCount;
        [JsonIgnore] private int memberCount;
        [JsonIgnore] private int activityCount;

        internal ActorTagContext Get(string factionID, List<string> factionTags, List<string> localeTags,
            List<string> memberTags, List<string> activityTags)
        {
            int offset = 1;
            // The output doubles as an exact ordered snapshot, with source boundaries retained separately.
            if (context.Revision != 0 && context.Tags[0] == factionID
                && Matches(factionTags, factionCount, ref offset)
                && Matches(localeTags, localeCount, ref offset)
                && Matches(memberTags, memberCount, ref offset)
                && Matches(activityTags, activityCount, ref offset)) return context;

            context.Tags.Clear();
            context.Tags.Add(factionID);
            factionCount = Append(factionTags);
            localeCount = Append(localeTags);
            memberCount = Append(memberTags);
            activityCount = Append(activityTags);
            unchecked { context.Revision++; }
            return context;
        }

        private bool Matches(List<string> source, int count, ref int offset)
        {
            if ((source == null ? -1 : source.Count) != count) return false;
            for (int i = 0; i < count; i++)
                if (source[i] != context.Tags[offset + i]) return false;
            if (count > 0) offset += count;
            return true;
        }

        private int Append(List<string> source)
        {
            if (source == null) return -1;
            for (int i = 0; i < source.Count; i++) context.Tags.Add(source[i]);
            return source.Count;
        }
    }
}

public partial class Manageable : I_Disposable, I_IsJobGiver
{
    [JsonIgnore] public string FactionID { get { return this.ID; } }

    [JsonIgnore] private ActorTagContextCache actorTagContexts;

    internal ActorTagContext GetActorTagContext(MemberType memberType, RecreationActivity activity)
    {
        if (actorTagContexts == null) actorTagContexts = new ActorTagContextCache();
        return actorTagContexts.Get(memberType, activity, FactionID, factionTags, localeTags);
    }

    public bool hiddenOnWorldMap = false;
    public Dictionary<string, string> memberTypeOverride = new Dictionary<string, string>();

    /// <summary>Residential district: its generated homes (ResidenceUtility.CreateResidence), never reused.</summary>
    [JsonProperty] public List<ResidenceRecord> residences = new List<ResidenceRecord>();
    /// <summary>Residential district: last home number handed out (home IDs are "(district)_res_(n)").</summary>
    [JsonProperty] public int residenceCounter = 0;
    /// <summary>Generated home: the district it was built in, "" otherwise - all its rooms are locked (Room_Instance.CanBeAccessedBy).</summary>
    [JsonProperty] public string residentialDistrictID = "";
    /// <summary>Generated household home: the FactionGenerator ID that created it, "" otherwise.</summary>
    [JsonProperty] public string generatorID = "";
    /// <summary>Generated household home: generator scopeKey -> character RefID.</summary>
    [JsonProperty] public Dictionary<string, int> householdKeys = new Dictionary<string, int>();
    /// <summary>Explicit world ID recorded on generated homes (checked first by ResolveWorldID).</summary>
    public string worldID = "";

    /// <summary>MapPlan.showLockedFloors of this faction's template: its floor buttons are drawn even while hiddenOnWorldMap.</summary>
    [JsonIgnore] public bool ShowLockedFloors { get {
            var plan = string.IsNullOrEmpty(mapPlanID) ? null : scr_System_Serializer.current.GetByNameOrID_MapPlan(mapPlanID);
            return plan != null && plan.showLockedFloors;
        } }

    /// <summary>MapPlan.listConnectedFloors of this faction's template: its district hub's venue floors also get floor-list buttons.</summary>
    [JsonIgnore] public bool ListConnectedFloors { get {
            var plan = string.IsNullOrEmpty(mapPlanID) ? null : scr_System_Serializer.current.GetByNameOrID_MapPlan(mapPlanID);
            return plan != null && plan.listConnectedFloors;
        } }

    /// <summary>Current template's floor-panel visibility override; not persisted in faction save data.</summary>
    [JsonIgnore] public bool? OverrideMapFloorDisplay { get {
            var plan = string.IsNullOrEmpty(mapPlanID) ? null : scr_System_Serializer.current.GetByNameOrID_MapPlan(mapPlanID);
            return plan?.overrideMapFloorDisplay;
        } }

    [JsonIgnore] public virtual I_IsJobGiver getLocaleFaction { get { return this; } }

    [JsonIgnore] public Manageable Faction { get { return this; } }
    [JsonIgnore] public bool isPlayerFaction { get { return this.ManagerRefs.Contains(0); } }
    [JsonIgnore] public bool isPlayerManagedFaction { get { return this.ManagerRefs.Contains(0); } }

    string workerPoolID;
    [JsonIgnore] internal string WorkerPoolID => workerPoolID ?? (workerPoolID = ID + "_workerpool");

    public List<int> mealHours = new List<int>();

    /// <summary>
    /// Not persisted - re-read from this faction's MapPlan template (see Currency getter) rather than
    /// baked into the save, so template changes always take effect without a save migration.
    /// </summary>
    [JsonIgnore] protected string salesCurrency = "";
    [JsonIgnore] protected Item_Base _currency = null;

    public List<Ovum> managedChilds = new List<Ovum>();

    [JsonIgnore] public Item_Base Currency
    {
        get
        {
            if (_currency == null)
            {
                if (salesCurrency == "")
                {
                    var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
                    if (plan != null) salesCurrency = plan.salesCurrency;
                }
                if (salesCurrency != "") _currency = scr_System_Serializer.current.GetByNameOrID_Item_Base(salesCurrency);
            }
            return _currency;
        }
        set
        {
            this._currency = value;
            this.salesCurrency = value.ID;
        }
    }
    public string backgroundIMG = "";
    public void SetMainCurrency(string itemID)
    {
        var temp = scr_System_Serializer.current.GetByNameOrID_Item_Base(itemID);
        if (temp != null) Currency = temp;
    }

    /// <summary>Index 0 = Monday ... 6 = Sunday, matching MapPlan.WorkModuleInit.activeDays.</summary>
    static readonly string[] WeekdayNames = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

    /// <summary>Whether day i of the activeDays cycle is a work day - an empty activeDays means unrestricted (every day).</summary>
    static bool IsCycleDayActive(List<int> activeDays, int i) { return activeDays.Count < 1 || (i < activeDays.Count && activeDays[i] == 1); }

    /// <summary>
    /// Prints the weekdays in short form (Mon Tue ...), graying out days not in activeDays via
    /// TextColor_disabled - an empty activeDays means unrestricted (7/7), so every day prints active.
    /// A two-week cycle (MapPlan.WorkModuleInit.GetCycleLength = 14) prints one labelled line per week (A, B).
    /// </summary>
    public static string FormatActiveDays(List<int> activeDays)
    {
        return FormatCycleWeeks(activeDays, (name, active) => active ? name : Utility.WrapTextColor(name, scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color), "\n");
    }
    /// <summary>
    /// Prints only the active weekdays in short form (Mon Tue ...) - an empty activeDays means unrestricted (7/7).
    /// A two-week cycle prints each week labelled (A, B).
    /// </summary>
    public static string FormatActiveDaysSimple(List<int> activeDays)
    {
        return FormatCycleWeeks(activeDays, (name, active) => active ? name : null, ", ");
    }

    /// <summary>One week of the cycle per entry (formatDay returns null to skip a day); weeks are labelled only in a two-week cycle.</summary>
    static string FormatCycleWeeks(List<int> activeDays, Func<string, bool, string> formatDay, string weekSeparator)
    {
        int cycle = MapPlan.WorkModuleInit.GetCycleLength(activeDays);
        var weeks = new List<string>();
        for (int week = 0; week * WeekdayNames.Length < cycle; week++)
        {
            var names = new List<string>();
            for (int d = 0; d < WeekdayNames.Length; d++)
            {
                var name = LocalizeDictionary.QueryThenParse("ui_calendar_dayOfWeek_" + WeekdayNames[d] + "_short");
                var text = formatDay(name, IsCycleDayActive(activeDays, week * WeekdayNames.Length + d));
                if (text != null) names.Add(text);
            }
            string line = String.Join(" ", names);
            if (cycle > WeekdayNames.Length) line = LocalizeDictionary.QueryThenParse(week == 0 ? "ui_workdays_weekA" : "ui_workdays_weekB").Replace("$days$", line);
            weeks.Add(line);
        }
        return String.Join(weekSeparator, weeks);
    }

    /// <summary>Work days in one cycle (7 or 14 days) - an empty activeDays means unrestricted (7/7). See MapPlan.WorkModuleInit.activeDays.</summary>
    public static int CountActiveDays(List<int> activeDays)
    {
        return activeDays.Count < 1 ? WeekdayNames.Length : activeDays.Take(MapPlan.WorkModuleInit.GetCycleLength(activeDays)).Count(x => x == 1);
    }

    /// <summary>"Active N Days/Week", or "Active N Days / 2 Weeks" for a two-week cycle.</summary>
    public static string FormatActiveDayCount(List<int> activeDays)
    {
        bool twoWeeks = MapPlan.WorkModuleInit.GetCycleLength(activeDays) > WeekdayNames.Length;
        return LocalizeDictionary.QueryThenParse(twoWeeks ? "ui_workdays_countPerTwoWeeks" : "ui_workdays_countPerWeek")
            .Replace("$dayCount$", CountActiveDays(activeDays).ToString());
    }

    /// <summary>
    /// Groups activeHours into consecutive begin-end blocks (e.g. [10,11,...,17] -> "10AM-6PM"),
    /// printing separate non-consecutive blocks individually (e.g. [9,10,17,18] -> "9AM-11AM, 5PM-7PM").
    /// End of each block is printed exclusive (one past the last active hour) to read as a normal
    /// work-shift range rather than listing the last active hour itself. A night shift that crosses
    /// midnight (e.g. [22,23,0,...,5]) sorts into a block touching hour 0 and one touching hour 23 -
    /// those two get stitched back into a single wrapping range (e.g. "10PM-6AM"). A round-the-clock
    /// job (all 24 hours active) has no meaningful range to show, so it prints "".
    /// </summary>
    public static string FormatHourRanges(List<int> activeHours)
    {
        var sorted = new List<int>(new HashSet<int>(activeHours));
        if (sorted.Count < 1) return "";
        if (sorted.Count >= 24) return "";
        sorted.Sort();

        var ranges = new List<(int start, int end)>();
        int rangeStart = sorted[0];
        int prev = sorted[0];
        for (int i = 1; i <= sorted.Count; i++)
        {
            if (i < sorted.Count && sorted[i] == prev + 1)
            {
                prev = sorted[i];
                continue;
            }
            ranges.Add((rangeStart, prev));
            if (i < sorted.Count)
            {
                rangeStart = sorted[i];
                prev = sorted[i];
            }
        }

        if (ranges.Count > 1 && ranges[0].start == 0 && ranges[ranges.Count - 1].end == 23)
        {
            var wrapped = (start: ranges[ranges.Count - 1].start, end: ranges[0].end);
            ranges.RemoveAt(ranges.Count - 1);
            ranges[0] = wrapped;
            ranges.Sort((a, b) => a.start.CompareTo(b.start));
        }

        var strs = new List<string>();
        foreach (var r in ranges) strs.Add($"{FormatHour12(r.start)}-{FormatHour12((r.end + 1) % 24)}");
        return String.Join(", ", strs);
    }

    static string FormatHour12(int hour24)
    {
        int h = hour24 % 12;
        if (h == 0) h = 12;
        return $"{h}{(hour24 < 12 ? "AM" : "PM")}";
    }

    public string GetWorkDaysPerWeekString(Character_Trainable c, bool format = true)
    {
        var member = GetMemberType(c);
        var activeDays = member != null && member.workModule != null ? member.workModule.activeDays : new List<int>();
        if (format) return FormatActiveDays(activeDays);
        else return FormatActiveDaysSimple(activeDays);
    }

    public int GetWorkDayCountPerWeek(Character_Trainable c)
    {
        var member = GetMemberType(c);
        var activeDays = member != null && member.workModule != null ? member.workModule.activeDays : new List<int>();
        return CountActiveDays(activeDays);
    }

    /// <summary>FormatActiveDayCount of c's MemberType here: "Active N Days/Week" or "Active N Days / 2 Weeks".</summary>
    public string GetWorkDayCountString(Character_Trainable c)
    {
        var member = GetMemberType(c);
        var activeDays = member != null && member.workModule != null ? member.workModule.activeDays : new List<int>();
        return FormatActiveDayCount(activeDays);
    }

    public string GetWorkHoursPerDayString(Character_Trainable c)
    {
        var member = GetMemberType(c);
        string extratooltip2 = null;

        if (member != null && member.workModule != null && member.workModule.activeHours.Count > 0)
        {
            var module = member.workModule;
            extratooltip2 = LocalizeDictionary.QueryThenParse("ui_management_workfaction_activehours").Replace("$count$", $"{module.activeHours.Count}").Replace("$list$", FormatHourRanges(module.activeHours));

        }
        return extratooltip2;
    }


    [JsonProperty] protected int activeHoursStart = 0;
    [JsonProperty] protected int activeHoursEnd   = 0;

    [JsonIgnore] private List<int> _activeHoursCache = null;
    [JsonIgnore] private List<int> ActiveHoursCache
    {
        get
        {
            if (_activeHoursCache == null) RecomputeActiveHours();
            return _activeHoursCache;
        }
    }

    [JsonProperty]
    protected List<string> factionInventoryTracksTag = new List<string>();


    [JsonIgnore] 
    public List<int> ActiveHours { get { return ActiveHoursCache; } }

    private void RecomputeActiveHours()
    {
        _activeHoursCache = new List<int>();
        if (activeHoursEnd == activeHoursStart) return;

        int h = activeHoursStart;
        for (int guard = 0; guard <= 24; guard++)
        {
            _activeHoursCache.Add(h);
            if (h == activeHoursEnd) break;
            h = (h + 1) % 24;
        }
    }

    [JsonIgnore]
    public int ActiveHoursCount
    {
        get
        {
            if (IsAlwaysActive) return 24;
            return this.ActiveHoursCache.Count;
        }
    }
    public bool SetActiveHours(int begin, int end)
    {
        if (begin < 0 || begin > 23 || end < 0 || end > 23)
        {
            return false;
        }
        activeHoursStart = begin;
        activeHoursEnd = end;
        _ActivityStateString = string.Empty;
        NotifyActiveHoursChanged();
        return true;
    }

    public void NotifyActiveHoursChanged()
    {
        _activeHoursCache = null;
        List<string> debugmsg = new List<string>();
        foreach (var c in ManagedChara)
        {
            if (c == null) continue;
            c.FactionManager.UpdateSchedule(ref debugmsg);
        }
        //Debug.Log($"Faction {this.FactionDisplayName} active hours changed!\n{String.Join("\n", debugmsg)}");
    }

    [JsonIgnore] public bool IsAlwaysActive
    {
        get { return activeHoursStart < 0 || activeHoursEnd < 0 || activeHoursStart == activeHoursEnd; }
    }


    string _ActivityStateString = string.Empty;
    [JsonIgnore]
    public string ActivityStateString
    {
        get
        {
            if (_ActivityStateString == string.Empty)
            {
                _ActivityStateString = IsAlwaysActive ? LocalizeDictionary.QueryThenParse("faction_activityState_alwaysActive")
                    : LocalizeDictionary.QueryThenParse("faction_activityState_activeHours")
                    .Replace("$start$", $"{DayStartHour % 12}{(DayStartHour < 12 ? "AM" : "PM")}")
                    .Replace("$end$", $"{DayEndHour % 12}{(DayEndHour < 12 ? "AM" : "PM")}");
            }
            return _ActivityStateString;
        }
    }

    [JsonIgnore] public bool HasDayNight { get { return !IsAlwaysActive; } }

    public bool IsActiveHour(int hour) => IsAlwaysActive || ActiveHoursCache.Contains(hour);
    public bool IsActiveHour()
    {
        if (IsAlwaysActive) return true;
        return ActiveHoursCache.Contains(scr_System_Time.current.getCurrentTime().Hour);
    }

    [JsonIgnore] public bool isWorldDay
    {
        get
        {
            var hour = scr_System_Time.current.getCurrentTime().Hour;
            return hour >= 6 && hour < 19;
        }
    }


    [JsonIgnore] public int DayStartHour => HasDayNight ? activeHoursStart : 0;
    [JsonIgnore] public int DayEndHour => HasDayNight ? activeHoursEnd : 0;
    [JsonIgnore] public int NightStartHour => HasDayNight ? (activeHoursEnd + 1) % 24 : 0;
    [JsonIgnore] public int NightEndHour => HasDayNight ? (activeHoursStart - 1) % 24 : 0;


    [JsonProperty] protected MealManager meal = null;
    [JsonIgnore] public MealManager MealManager 
    { get
        {
            if (meal == null) meal = new MealManager(this);
            return meal;
        }
    }


    public virtual bool isMealHourAt(int hour)
    {
        return this.mealHours.Contains(hour);
    }

    /// <summary>
    /// All distinct Manageable factions sharing this faction's physical host floor (the host itself plus every
    /// subfaction owning a room on it via subfactionOwnerOverwrite, e.g. mall tenants sharing floor_jp_shopping_street).
    /// </summary>
    public List<Manageable> GetSharedFloorFactions()
    {
        var result = new List<Manageable>();
        var seen = new HashSet<Manageable>();

        Manageable host = this;
        var visited = new HashSet<Manageable> { host };
        while (host is Manageable_Subfaction sub && sub.Parent != null && visited.Add(sub.Parent))
            host = sub.Parent;

        if (seen.Add(host)) result.Add(host);
        if (host.managedRoomRefs != null)
        {
            foreach (var room in host.ManagedRooms.Values)
            {
                if (room?.FactionOwner is Manageable owner && seen.Add(owner))
                    result.Add(owner);
            }
        }
        return result;
    }

    /// <summary>
    /// This faction (or a sibling/host faction sharing its physical floor, e.g. a mall's food court) has a meal spot
    /// c could eat at: a "food_meal" command posted in its rooms (what TryFindMealNode searches - com_furniture_getmeal,
    /// one GenerateAP command making one ActionPackage_ItemConsume per meal item in stock) in a room c may enter
    /// (Room_Instance.CanBeAccessedBy), with any meal package for c that validates. The packages are checked ahead of
    /// time (ActionPackage.ignoreActorRoom - c need not be there) against the current state (stock, seats, c's stats);
    /// the meal hour itself is not checked here (ActionPackage.ignoreMealHour).
    /// </summary>
    public bool CanOfferMealTo(Character_Trainable c)
    {
        if (c == null) return false;
        if (CanOfferMealLocally(c)) return true;
        foreach (var sibling in GetSharedFloorFactions())
        {
            if (sibling != this && sibling.CanOfferMealLocally(c)) return true;
        }
        return false;
    }

    bool CanOfferMealLocally(Character_Trainable c)
    {
        foreach (var kvpair in nonjobPosts)
        {
            var com = kvpair.Key;
            if (!com.comTags.Contains("food_meal")) continue;
            foreach (var post in kvpair.Value)
            {
                if (post == null || post.ParentRoom == null) continue;
                if (!post.ParentRoom.CanBeAccessedBy(c)) continue;
                if (!com.HasGenerateAPItems(post)) continue;

                foreach (var package in com.MakePackages(post, new List<int>() { c.RefID }, new List<int>(), -1))
                {
                    if (package == null) continue;
                    package.ignoreActorRoom = true;
                    package.ignoreMealHour = true;
                    if (package.Validate()) return true;
                }
            }
        }
        return false;
    }

    public RelationshipType GetRelationshipBetween(int self, int target, out bool isA, bool silent = false)
    {
        isA = false;
        if (!isManagedChara(self) || !isManagedChara(target))
        {
            if (!silent && (self == 0 || target == 0)) Debug.Log($"GetRelationshipBetween {self} and {target}, one of them is unmanaged {isManagedChara(self)} {isManagedChara(target)}");
            if (this.ID == "AlwaysHostile")
            {
                return Relationship_Enemy;
            }
            else
            {

                return null;
            }
        }

        if (GetMemberType(self).GetRelationshipWithType(GetMemberType(target), out var dataDrivenRel, out isA)) return dataDrivenRel;
        isA = false;

        if (isPrisoner(self) && !isPrisoner(target))
        {
            if (!silent && (self == 0 || target == 0)) Debug.Log($"GetRelationshipBetween {self} and {target}, self is prisoner");
            return Relationship_Prisoner;
        }
        else if (isPrisoner(target) && !isPrisoner(self))
        {
            isA = true;
            if (!silent && (self == 0 || target == 0)) Debug.Log($"GetRelationshipBetween {self} and {target}, target is prisoner");
            return Relationship_Prisoner;
        }
        else if (ManagerRefs.Contains(self) && ManagerRefs.Contains(target)) return Relationship_Colleague;
        else if (!ManagerRefs.Contains(self) && !ManagerRefs.Contains(target)) return Relationship_Colleague;
        else
        {
            if (ManagerRefs.Contains(self)) isA = true;
            return Relationship_Subordinate;
        }
    }

    [JsonIgnore] protected Room_Instance mainExit_cache = null;
    [JsonIgnore] public virtual Room_Instance MainExit { get
    {
        // Only memoize a successful resolution - a faction with no floors of its own (a "virtual tenant"
        // whose rooms arrive later via Room_Base.factionOwnerOverwrite, e.g. a mall shop on a shared floor)
        // may have SetMainExit called before its room is actually attached. Caching a negative result here
        // would lock MainExit to null forever once the room does show up.
        if (mainExit_cache == null && mainExit != null && mainExit.roomID != "" && ManagedRooms != null)
        {
            foreach(var kvp in ManagedRooms)
            {
                if (kvp.Value == null) continue;
                if (kvp.Value.Base == null) continue;
                if (kvp.Value.Base.ID != mainExit.roomID) continue;
                mainExit_cache = kvp.Value;
                break;
            }
        }
        return mainExit_cache;
    } }

    /// <summary>
    /// Where this faction's rally job (Job_MoveLocation) takes a character to get them inside the faction - MainExit,
    /// except for a subfaction, whose MainExit is its parent's room (see Manageable_Subfaction.RallyRoom).
    /// </summary>
    [JsonIgnore] public virtual Room_Instance RallyRoom { get { return MainExit; } }
    [JsonIgnore] public virtual int MainExitCost { get { return mainExit == null ? 1 : mainExit.exitCost; } }
    [JsonProperty] protected Map_MainExit mainExit = null;
    public void SetMainExit(Map_MainExit exit)
    {
        mainExit = exit == null ? null : new Map_MainExit { roomID = exit.roomID, exitCost = exit.exitCost };
        mainExit_cache = null;
    }

    public void InvalidateMainExitCache() => mainExit_cache = null;

    public const string MainExitWaitMarkerID = "furniture_marker_wait";
    /// <summary>
    /// Gives the faction's data-defined MainExit room a furniture_marker_wait (generic wait commands,
    /// COM_Defs/com_furniture_wait.json) unless a furniture there already offers 'wait'-tagged commands
    /// (e.g. furniture_jp_hospital_waiting_bench). Idempotent - called on map instantiation and on load.
    /// A faction whose MainExit doesn't resolve yet (virtual tenant without its room) is skipped.
    /// </summary>
    public void EnsureMainExitWaitMarker()
    {
        if (IsLocationless || mainExit == null || string.IsNullOrEmpty(mainExit.roomID)) return;
        var room = MainExit;
        if (room == null) return;
        foreach (var furniture in room.Furnitures)
        {
            if (furniture.FurnitureBase == null) continue;
            foreach (var giver in furniture.FurnitureBase.givesJob) if (giver.comTags.Contains("wait")) return;
        }
        room.AddFurniture(MainExitWaitMarkerID);
    }

    /// <summary>daysLookahead: the day hour belongs to (0 = today, -1 = yesterday - e.g. paying 23:00 at midnight).</summary>
    public MapPlan.WorkModuleInit GetActiveWorkModule(Character_Trainable c, int hour, int daysLookahead = 0)
    {
        var type = GetMemberType(c);
        if (type == null) return null;
        if (type.workModule == null) return null;
        if (HasCustomOverride(c)) return null;
        // check customoverride if true then false
        if (c.FactionManager.IsWorkPaused(this)) return null;

        if (!type.workModule.IsActiveAt(hour, daysLookahead, HolidayCalendarFor(c))) return null;
        return type.workModule;
    }

    /// <summary>
    /// The faction whose world's days off apply to c's workModule here (WorkModuleInit.IsActiveAt / PayoutMultiplierAt):
    /// this one, or null (days off ignored) when this is one of c's home factions - a household's schedule ignores holidays.
    /// </summary>
    public Manageable HolidayCalendarFor(Character_Trainable c)
    {
        return c != null && c.FactionManager.HomeFactions.Contains(this) ? null : this;
    }

    /// <summary> the MemberType held here - a lock override (Manageable_Prison) first </summary>
    public MemberType GetMemberType(Character_Trainable c)
    {
        return GetMemberType(c.RefID);
    }
    public MemberType GetMemberType(int c)
    {
        if (lockOverrides != null && TryGetLockOverrideType(c, out var locked)) return locked;
        if (charaGuestStatus.TryGetValue(c, out var guestStatus)) return FactionUtility.GetMemberType(guestStatus);
        else return FactionUtility.MemberType_None;
    }
    /// <summary> the MemberType stored here, ignoring a lock override </summary>
    public MemberType GetOwnMemberType(int c)
    {
        if (charaGuestStatus.TryGetValue(c, out var guestStatus)) return FactionUtility.GetMemberType(guestStatus);
        else return FactionUtility.MemberType_None;
    }

    [JsonProperty] Dictionary<int, string> preferredBedTypeOverrides;

    /// <summary>Null means inherit the MemberType preference held here.</summary>
    public string GetPreferredBedTypeOverride(int charaRef)
    {
        return preferredBedTypeOverrides != null && preferredBedTypeOverrides.TryGetValue(charaRef, out var type)
            && !string.IsNullOrEmpty(type) ? type : null;
    }

    public string GetPreferredBedType(int charaRef)
    {
        string type = GetPreferredBedTypeOverride(charaRef);
        if (type != null) return type;
        if (charaGuestStatus.TryGetValue(charaRef, out var status))
            type = FactionUtility.GetMemberType(EffectiveGuestStatusID(charaRef, status))?.preferredBedTypeID;
        return string.IsNullOrEmpty(type) ? BedPreferenceUtility.HumanType : type;
    }

    public bool SetPreferredBedTypeOverride(int charaRef, string typeID, Character_Trainable manager)
    {
        if (manager == null || !isCharaManager(manager) || !isManagedChara(charaRef)) return false;
        var target = scr_System_CampaignManager.current.FindInstanceByID(charaRef);
        var homes = target?.FactionManager?.HomeFactions;
        if (homes == null || !homes.Contains(this)) return false;
        if (string.IsNullOrEmpty(typeID)) typeID = null;
        else if (!BedPreferenceUtility.IsKnownType(typeID)) return false;
        if (GetPreferredBedTypeOverride(charaRef) == typeID) return true;

        if (typeID == null) preferredBedTypeOverrides?.Remove(charaRef);
        else
        {
            if (preferredBedTypeOverrides == null) preferredBedTypeOverrides = new Dictionary<int, string>();
            preferredBedTypeOverrides[charaRef] = typeID;
        }
        NotifyBedPreferenceChanged(charaRef);
        return true;
    }

    internal void NotifyBedPreferenceChanged(int charaRef)
    {
        if (!OwnedRoomByChara.TryGetValue(charaRef, out var rooms)) return;
        var map = scr_System_CampaignManager.current.Map;
        for (int i = 0; i < rooms.Count; i++)
        {
            bool seen = false;
            for (int j = 0; j < i; j++) if (rooms[j] == rooms[i]) { seen = true; break; }
            if (!seen) map.GetRoomByRef(rooms[i])?.ReassignFurnitureOwnership();
        }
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

    public bool isManager(int charaRef)
    {
        var member = GetMemberType(charaRef);
        if (member == FactionUtility.MemberType_None) return false;
        return member.isManager;
    }
    public bool isMember(int charaRef)
    {
        var member = GetMemberType(charaRef);
        if (member == FactionUtility.MemberType_None) return false;
        return member.isMember;
    }
    public bool isManagedChara(int chararef)
    {
        return charaGuestStatus.ContainsKey(chararef);
    }

    /// <summary>
    /// Asks type's MemberJoinHandler for the options of joining this faction as type, offered to candidates (each option
    /// ready-made, with its own onSelect join callback - see MemberJoinHandler). Empty when type has no joinHandler or
    /// nothing can be offered; errorKey is then the handler's reason key. Not enforced by AddToFaction - callers that
    /// offer joining (e.g. the JoinActiveFaction event Result) ask first.
    /// </summary>
    public List<Event.EventEntry.Options> BuildJoinOptions(MemberType type, List<Character_Trainable> candidates, out string errorKey)
    {
        errorKey = "";
        if (type == null || candidates == null) return new List<Event.EventEntry.Options>();
        // a parent spreading its holders (targetHolders): each candidate is asked through the post picked for them
        if (type.SpreadsHolders)
        {
            var spread = new List<Event.EventEntry.Options>();
            foreach (var c in candidates)
            {
                if (c == null) continue;
                var built = BuildJoinOptionsAs(PickSpreadPost(type, c), new List<Character_Trainable>() { c }, out var key);
                if (built == null) continue;
                if (built.Count == 0 && errorKey == "") errorKey = key ?? "";
                spread.AddRange(built);
            }
            return spread;
        }
        // a parent is joined as its first child - that child's handler answers
        return BuildJoinOptionsAs(type.ResolveJoinTarget(), candidates, out errorKey);
    }

    /// <summary>BuildJoinOptions for the post actually held (type is a leaf).</summary>
    List<Event.EventEntry.Options> BuildJoinOptionsAs(MemberType type, List<Character_Trainable> candidates, out string errorKey)
    {
        errorKey = "";
        if (type == null || type.joinHandler == null || candidates == null) return new List<Event.EventEntry.Options>();
        var options = type.joinHandler.BuildOptions(this, type, candidates, out errorKey);
        if (type.assignRequirements != null && options != null)
        {
            for (int i = 0; i < options.Count; i++)
            {
                var op = options[i];
                if (op == null || op.IsDisabled || op.boundTarget == null) continue;
                if (!type.assignRequirements.Check(op.boundTarget, this, type, out var reqTooltip))
                {
                    op.onSelect = null;
                    op.disabledReasonText = reqTooltip;
                }
            }
        }
        return options;
    }

    /// <summary>
    /// Leave counterpart of BuildJoinOptions, through type's MemberLeaveHandler (LeaveActiveFaction event Result). For a
    /// parent type, each candidate holding one of its descendants here is asked through the type they actually hold.
    /// </summary>
    public List<Event.EventEntry.Options> BuildLeaveOptions(MemberType type, List<Character_Trainable> candidates, out string errorKey)
    {
        errorKey = "";
        if (type == null || candidates == null) return new List<Event.EventEntry.Options>();
        if (type.Children.Count == 0)
        {
            if (type.leaveHandler == null) return new List<Event.EventEntry.Options>();
            return type.leaveHandler.BuildOptions(this, type, candidates, out errorKey);
        }

        var options = new List<Event.EventEntry.Options>();
        var byHeld = new Dictionary<MemberType, List<Character_Trainable>>();
        foreach (var c in candidates)
        {
            if (c == null || !isManagedChara(c.RefID)) continue;
            var held = GetMemberType(c);
            if (held == null || held == type || !held.IsOrDescendsFrom(type.ID)) continue;
            if (!byHeld.TryGetValue(held, out var group)) byHeld[held] = group = new List<Character_Trainable>();
            group.Add(c);
        }
        foreach (var kvp in byHeld)
        {
            var built = BuildLeaveOptions(kvp.Key, kvp.Value, out var heldErrorKey);
            options.AddRange(built);
            if (string.IsNullOrEmpty(errorKey)) errorKey = heldErrorKey;
        }
        if (options.Count > 0) errorKey = "";
        return options;
    }

    /// <summary>First managed room whose Base ID starts with roomIDPrefix (empty = any) and that has no owner, or null.</summary>
    public Room_Instance FindUnownedRoom(string roomIDPrefix)
    {
        if (ManagedRooms == null) return null;
        foreach (var kvp in ManagedRooms)
        {
            var room = kvp.Value;
            if (room == null) continue;
            if (!string.IsNullOrEmpty(roomIDPrefix) && (room.Base == null || !room.Base.ID.StartsWith(roomIDPrefix))) continue;
            if (RoomOwners(room.RefID).Count == 0) return room;
        }
        return null;
    }

    /// <summary>First managed room matching roomFilter (e.g. Room_Instance.isRoomHospital) that has no owner, or null.</summary>
    public Room_Instance FindUnownedRoom(Func<Room_Instance, bool> roomFilter)
    {
        if (ManagedRooms == null) return null;
        foreach (var kvp in ManagedRooms)
        {
            var room = kvp.Value;
            if (room == null || !roomFilter(room)) continue;
            if (RoomOwners(room.RefID).Count == 0) return room;
        }
        return null;
    }


    public void RemoveManagedRoom(int roomRefID)
    {
        if (!managedRoomRefs.ContainsKey(roomRefID)) return;
        var room = scr_System_CampaignManager.current.Map.GetRoomByRef(roomRefID);
        if (room != null)
            foreach (var job in room.Jobs)
                if (job is Job_Furniture furnitureJob) RemoveJobPost(furnitureJob);
        managedRoomRefs.Remove(roomRefID);
        DropRoomCells(roomRefID);
        InvalidateJailBlocks();
        roomRefsCache = null;
        managedRoomOwnersRefs = null;
        mainExit_cache = null;
        if (room?.parentFloor != null && !ManagedFloors.Contains(room.parentFloor))
        {
            TradeManager.rentedFloors.Remove(room.parentFloor.refID);
            TradeManager.unmaintainedFloorRefs.Remove(room.parentFloor.refID);
        }
    }

    /// <summary>Reconcile only an explicit tenant on this physical host, without replaying faction initialization.</summary>
    public void ReconcileRoomTenant(Room_Instance room)
    {
        var tenantID = room.Base?.subfactionOwnerOverwrite;
        if (string.IsNullOrEmpty(tenantID)) return;
        var campaign = scr_System_CampaignManager.current;
        var target = campaign.FindFactionByID(tenantID);
        if (target == null)
        {
            var template = scr_System_Serializer.current.GetByNameOrID_MapPlan(tenantID);
            if (template == null || template.floors.Count != 0)
            {
                Debug.LogWarning($"Room [{room.RefID}] tenant [{tenantID}] cannot be reconciled: missing template or independent floors; ownership unchanged.");
                return;
            }
            target = campaign.FindorAddSubfactionByID(tenantID, this);
        }
        if (target == null) return;

        var retained = new HashSet<Manageable>();
        for (Manageable host = this; host != null && retained.Add(host); host = (host as Manageable_Subfaction)?.Parent) { }
        retained.Add(target);
        // Preserve host/ancestor management, but remove the former tenant's exclusive refs and posts.
        var visited = new HashSet<Manageable>();
        for (var previous = room.FactionOwner as Manageable; previous != null && visited.Add(previous); previous = (previous as Manageable_Subfaction)?.Parent)
            if (!retained.Contains(previous)) previous.RemoveManagedRoom(room.RefID);
        foreach (var faction in retained)
        {
            if (!faction.managedRoomRefs.ContainsKey(room.RefID)) faction.managedRoomRefs.Add(room.RefID, new List<int>());
            faction.roomRefsCache = null;
            faction.managedRoomOwnersRefs = null;
            faction.mainExit_cache = null;
        }
        if (room.FactionOwner == target)
        {
            room.SetFaction(target);
            target.RefreshRoomJobs(room);
            return;
        }
        target.AddToFaction(room, isRenting: target.GetTemplateIsRentingFloor(), landlordFactionID: target.GetTemplateLandlordFactionID());
    }

    public bool isVisitor(int charaRef)
    {
        var member = GetMemberType(charaRef);
        if (member == FactionUtility.MemberType_None) return true;
        return !member.isMember && !member.isManager && !member.isPrisoner && !scr_System_CampaignManager.current.FindInstanceByID(charaRef).isImprisoned;
    }

    public bool isPrisoner(int charaRef)
    {
        var member = GetMemberType(charaRef);
        if (member == FactionUtility.MemberType_None) return false;
        else return member.isPrisoner;
    }

    /// <summary>
    /// Rewritten to use MemberType.SocialStandingLabel instead of the old isManager/isMember/isPrisoner/
    /// isVisitor priority chain. A character with no status in this faction resolves to MemberType_None,
    /// whose SocialStandingLabel is "" by data convention - so the empty-string check below reproduces
    /// the old "not managed by this faction" fallback without needing a separate isManagedChara check.
    /// </summary>
    public string GetCharaSocialStandingName(int charaRef)
    {
        var c = scr_System_CampaignManager.current.FindInstanceByID(charaRef);
        return GetCharaSocialStandingName(c);
    }
    public string GetCharaSocialStandingName(Character_Trainable c)
    {
        if (c == null) return "";
        var memberType = GetMemberType(c);
        if (memberType == null || string.IsNullOrEmpty(memberType.SocialStandingLabel)) return "";
        return socialStatus_baseString.Replace("$factionname$", FactionDisplayName).Replace("$status$", memberType.SocialStandingLabel);
    }
    public string GetCharaSocialStandingTooltip(Character_Trainable c)
    {
        if (c == null) return "";
        var memberType = GetMemberType(c);
        if (memberType == null || memberType.ID == "") return "";
        return LocalizeDictionary.QueryThenParse($"{memberType.ID}_tooltip", " ");
    }
    public string GetCharaSocialStandingTooltip(int charaRef)
    {
        var c = scr_System_CampaignManager.current.FindInstanceByID(charaRef);
        return GetCharaSocialStandingTooltip(c);
    }

    [JsonProperty] string RelatioshipTypeID_stranger = "relationship_stranger";
    [JsonIgnore]
    public RelationshipType Relationship_Stranger
    {
        get
        {
            return scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(RelatioshipTypeID_stranger);
        }
    }

    [JsonProperty] string RelatioshipTypeID_acquaintance = "relationship_acquaintance";
    [JsonIgnore]
    public RelationshipType Relationship_Acquaintance
    {
        get
        {
            return scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(RelatioshipTypeID_acquaintance);
        }
    }
    [JsonProperty] string RelatioshipTypeID_subordinate = "relationship_subordinate";
    [JsonIgnore] public RelationshipType Relationship_Subordinate { get
        {
            return scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(RelatioshipTypeID_subordinate);
        } }
    [JsonProperty] string RelatioshipTypeID_colleague = "relationship_colleague";
    [JsonIgnore]
    public RelationshipType Relationship_Colleague
    {
        get
        {
            return scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(RelatioshipTypeID_colleague);
        }
    }
    [JsonIgnore]
    public RelationshipType Relationship_Prisoner
    {
        get
        {
            return scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID("relationship_prisoner");
        }
    }
    [JsonIgnore]
    public RelationshipType Relationship_Enemy
    {
        get
        {
            return scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID("relationship_enemy");
        }
    }

    string _cachedDisplayName = string.Empty;
    [JsonIgnore] public virtual string FactionDisplayName { get
        {
            if (displayNameOverride != "") return displayNameOverride;
            else if (_cachedDisplayName == string.Empty)
            {
                _cachedDisplayName = LocalizeDictionary.QueryThenParse(ID);
            }
            return _cachedDisplayName;
        }
        set {
            displayNameOverride = value;
        }
    }
    [JsonProperty] string displayNameOverride = "";


    [NonSerialized] protected List<Character_Trainable> managedChara = null;
    [JsonIgnore] public List<Character_Trainable> ManagedChara { get {
            if (managedChara == null)
            {
                //Debug.LogError("Faction ManagedChara refresh");
                managedChara = new List<Character_Trainable>();
                foreach (var i in ManagedRefs)
                {
                    managedChara.Add(scr_System_CampaignManager.current.FindInstanceByID(i));
                }
            }
            return managedChara; } }
    [JsonIgnore]  public List<Character_Trainable> ManagedChara_Members
    {
        get
        {
            var v = ManagedChara.Where(x => isMember(x.RefID)).ToList();
            return v;
        }
    }
    [JsonIgnore]
    public List<Character_Trainable> ManagedChara_Visitors
    {
        get
        {
            var v = ManagedChara.Where(x => isVisitor(x.RefID)).ToList();
            return v;
        }
    }

    [JsonIgnore]
    public List<Character_Trainable> ManagedChara_Prisoners
    {
        get
        {
            var v = ManagedChara.Where(x => isPrisoner(x.RefID)).ToList();
            return v;
        }
    }


    [JsonProperty] public string ID;

    /// <summary>
    /// <chara, schedule> 
    /// 24 hours schedule. when managing, ask if chara accept this job (with preconfigured time)
    /// if accept, then write job package into charaSchedule
    /// </summary>
    [JsonProperty] protected Dictionary<int, Job_Schedule> charaSchedules;
    [JsonProperty] protected Dictionary<int, string> charaGuestStatus = new Dictionary<int, string>();

    /// <summary>
    /// Members this faction currently forbids from working at their work factions - only consulted
    /// while this faction is the member's priority home faction (see AllowWorkFaction and
    /// Character_Factions.CurrentJobScheduleFaction). Seeded from MemberType.initiallyForbidWork in
    /// AddToFaction, mutable afterwards via SetAllowWork, cleared on RemoveFromFaction.
    /// </summary>
    [JsonProperty] protected HashSet<int> forbidWorkRefs = new HashSet<int>();

    /// <summary>
    /// Legacy save data (single untyped link per member), only read: moved into memberLinkSets on first access
    /// (MemberLinkSets), typed with the member's MemberType at that time.
    /// </summary>
    [JsonProperty] protected Dictionary<int, int> memberLinks = null;
    /// <summary>
    /// member RefID -> their links in this faction, each to one target and typed with the MemberType the member holds
    /// the link as (e.g. visitor -> every patient they visit, as membertype_jp_hospital_visitor). Set by SetMemberLink.
    /// When a target leaves, only the links to that target are dropped; a member then leaves too only if they hold no
    /// other link of that MemberType AND still hold that MemberType here (see RemoveFromFaction).
    /// </summary>
    [JsonProperty] protected Dictionary<int, List<MemberLink>> memberLinkSets = new Dictionary<int, List<MemberLink>>();
    public class MemberLink
    {
        public int targetRef = -1;
        public string memberTypeID = "";
    }
    [JsonIgnore] Dictionary<int, List<MemberLink>> MemberLinkSets
    {
        get
        {
            if (memberLinkSets == null) memberLinkSets = new Dictionary<int, List<MemberLink>>();
            if (memberLinks != null)
            {
                var legacy = memberLinks;
                memberLinks = null;
                foreach (var kvp in legacy)
                {
                    var type = GetMemberType(kvp.Key);
                    if (type == null || type == FactionUtility.MemberType_None) continue;
                    AddMemberLink(kvp.Key, kvp.Value, type.ID);
                }
            }
            return memberLinkSets;
        }
    }

    void AddMemberLink(int memberRef, int targetRef, string memberTypeID)
    {
        if (!memberLinkSets.TryGetValue(memberRef, out var links)) memberLinkSets[memberRef] = links = new List<MemberLink>();
        if (!links.Exists(x => x.targetRef == targetRef && x.memberTypeID == memberTypeID))
            links.Add(new MemberLink() { targetRef = targetRef, memberTypeID = memberTypeID });
    }

    /// <summary>Links member to target as linkType (a member may hold several links). Both must be members; member must hold linkType.</summary>
    public void SetMemberLink(Character_Trainable member, Character_Trainable target, MemberType linkType)
    {
        if (member == null || target == null || linkType == null || member == target) return;
        if (!isManagedChara(member.RefID) || !isManagedChara(target.RefID) || GetMemberType(member) != linkType) return;
        _ = MemberLinkSets;     // migrates legacy links first
        AddMemberLink(member.RefID, target.RefID, linkType.ID);
    }

    /// <summary>Whether member is linked to target (as memberTypeID, or as anything when it is empty).</summary>
    public bool IsMemberLinked(Character_Trainable member, Character_Trainable target, string memberTypeID = "")
    {
        if (member == null || target == null || !MemberLinkSets.TryGetValue(member.RefID, out var links)) return false;
        for (int i = 0; i < links.Count; i++)
        {
            var link = links[i];
            if (link.targetRef == target.RefID && (memberTypeID == "" || link.memberTypeID == memberTypeID)) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether subject's member status here allows asking target's to leave a room (MemberType.cannotRequestLeaveMemberTypes).
    /// Asked by RequestLeaveUtility.CanRequestLeave for every faction managing both.
    /// </summary>
    public bool CanMemberRequestLeave(Character_Trainable subject, Character_Trainable target)
    {
        var subjectType = GetMemberType(subject);
        var targetType = GetMemberType(target);
        if (subjectType == null || targetType == null) return true;
        var blocked = subjectType.cannotRequestLeaveMemberTypes;
        if (blocked == null) return true;
        for (int i = 0; i < blocked.Count; i++)
        {
            if (targetType.IsOrDescendsFrom(blocked[i])) return false;
        }
        return true;
    }

    /// <summary>Every member of this faction linked to target (as memberTypeID, or as anything when it is empty), e.g. a patient's visitors.</summary>
    public List<Character_Trainable> GetLinkedMembers(Character_Trainable target, string memberTypeID = "")
    {
        var result = new List<Character_Trainable>();
        if (target == null) return result;
        foreach (var kvp in MemberLinkSets)
        {
            if (!kvp.Value.Exists(x => x.targetRef == target.RefID && (memberTypeID == "" || x.memberTypeID == memberTypeID))) continue;
            var c = scr_System_CampaignManager.current.FindInstanceByID(kvp.Key);
            if (c != null) result.Add(c);
        }
        return result;
    }

    /// <summary>
    /// Whether c may work at their work factions while this faction is their priority home faction.
    /// True unless c is in forbidWorkRefs.
    /// </summary>
    public bool AllowWorkFaction(Character_Trainable c)
    {
        if (c == null || forbidWorkRefs == null) return true;
        return !forbidWorkRefs.Contains(c.RefID);
    }

    /// <summary>
    /// Lifts (allow = true) or restores (allow = false) c's forbid-work entry, then recomputes c's
    /// schedule so the change takes effect immediately. Only applies to current members.
    /// </summary>
    public void SetAllowWork(Character_Trainable c, bool allow)
    {
        if (c == null || !charaGuestStatus.ContainsKey(c.RefID)) return;
        if (forbidWorkRefs == null) forbidWorkRefs = new HashSet<int>();

        bool changed = allow ? forbidWorkRefs.Remove(c.RefID) : forbidWorkRefs.Add(c.RefID);
        if (!changed) return;

        // forbidding work cancels c's recreation bookings (WorkForbidden)
        RecreationUtility.RevalidateBookings(c.FactionManager);
        var s = new List<string>();
        c.FactionManager.UpdateSchedule(ref s);
    }

    /// <summary>
    /// Called on c's permanent home faction (Faction_Home) whenever c's temporary home is set or cleared
    /// (Character_Factions.SetTempHomeFaction) - e.g. a fallback worker pool hands c over to the temp home.
    /// Default: nothing (see Manageable_WorkerPool).
    /// </summary>
    public virtual void OnMemberTempHomeChanged(Character_Trainable c) { }

    /// <summary>
    /// A work post a member held here before another MemberType replaced it (staff or visitor admitted as a patient -
    /// JoinHandler_HospitalPatient), with the links they held as it. Restored by the replacing MemberType's leave
    /// handler (LeaveHandler_HospitalPatient). Not membership: RemoveFromFaction leaves it alone.
    /// </summary>
    public class SuspendedPost
    {
        public string memberTypeID = "";
        public List<MemberLink> links = new List<MemberLink>();
        /// <summary>
        /// The faction that dispatched the member into this post (Character_Factions.GetWorkFactionSourceOrDefault - who
        /// its salary/fees belong to), given back with the post. "" = none (older saves): the default applies again.
        /// </summary>
        public string sourceFactionID = "";
    }

    /// <summary>member RefID -> the work post they held here before it was suspended (see SuspendedPost).</summary>
    [JsonProperty] protected Dictionary<int, SuspendedPost> suspendedPosts = new Dictionary<int, SuspendedPost>();

    public void SetSuspendedPost(Character_Trainable c, SuspendedPost post)
    {
        if (c == null || post == null) return;
        if (suspendedPosts == null) suspendedPosts = new Dictionary<int, SuspendedPost>();
        suspendedPosts[c.RefID] = post;
    }

    /// <summary>Removes and returns c's suspended post here, or null if none.</summary>
    public SuspendedPost TakeSuspendedPost(Character_Trainable c)
    {
        if (c == null || suspendedPosts == null || !suspendedPosts.TryGetValue(c.RefID, out var post)) return null;
        suspendedPosts.Remove(c.RefID);
        return post;
    }

    /// <summary>Copies of every link member holds in this faction (see SetMemberLink).</summary>
    public List<MemberLink> GetMemberLinks(Character_Trainable member)
    {
        var result = new List<MemberLink>();
        if (member == null || !MemberLinkSets.TryGetValue(member.RefID, out var links)) return result;
        foreach (var l in links) result.Add(new MemberLink() { targetRef = l.targetRef, memberTypeID = l.memberTypeID });
        return result;
    }


    [JsonIgnore] public List<int> ManagedRefs{get{ if (charaSchedules == null) return new List<int>();
    return charaSchedules.Keys.ToList();}}
    //protected List<Job> availableJobs;


    /// <summary>
    /// MapPlan.hourlyEvents: starts each listed event on every member holding its MemberType (all members if none given).
    /// </summary>
    void StartHourlyEvents()
    {
        if (string.IsNullOrEmpty(mapPlanID)) return;
        var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        if (plan == null || plan.hourlyEvents == null || plan.hourlyEvents.Count == 0) return;
        foreach (var entry in plan.hourlyEvents)
        {
            foreach (var c in ManagedChara.ToList())
            {
                if (c == null) continue;
                if (entry.memberTypeID != "" && !MemberType.Matches(GetMemberType(c), entry.memberTypeID)) continue;
                var ev = new EventInstance(c, entry.eventID, "");
                if (!ev.isValid) continue;
                scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
            }
        }
    }

    protected void OnTimeUpdate5(TimeSpan t)
    {
        
        Inventory.UpdateTimeMinute(t);
        MealManager.OnTimeUpdate(t);

    }
    
    protected void OnHourUpdate(TimeSpan t)
    {
        foreach (var party in SubFactions) party.OnHourUpdate();

        int currentHour = (scr_System_Time.current.getCurrentTime().Hour + 24 - 1) % 24;
        // the hour being paid is the one that just ended - yesterday's 23:00 at midnight
        int paidDayOffset = scr_System_Time.current.getCurrentTime().Hour == 0 ? -1 : 0;
        foreach(var c in ManagedChara)
        {
            if (c == null) continue;
            // first check if chara is in faction
            if (!isCharaInManagedSpace(c.RefID)) continue;
            // a member billed by the hour (membershipFee.hourlyFee, e.g. a salon customer) owes this hour stayed
            AccrueHourlyUsage(c);
            // only hours c's schedule actually gave to a shift here are paid (not a booking, strike, forbid-work... hour)
            if (!IsOnShift(c, currentHour, paidDayOffset)) continue;

            List<ItemEntry> payout = null;
            float payoutMultiplier = 1f;
            PaymentCadence cadence = PaymentCadence.Biweekly;
            string payoutSourceName = null;
            string paidEventID = "";
            string failedEventID = "";

            var workModule = GetActiveWorkModule(c, currentHour, paidDayOffset);
            if (workModule != null && workModule.hourlyPayout != null)
            {
                payout = workModule.hourlyPayout;
                // holiday premium of the day the paid hour's shift started (WorkModuleInit.holidayPayoutMultiplier)
                payoutMultiplier = workModule.PayoutMultiplierAt(currentHour, paidDayOffset, HolidayCalendarFor(c));
                cadence = workModule.paymentCadence;
                payoutSourceName = GetMemberType(c)?.DisplayName;
                paidEventID = workModule.onPaidEventID;
                failedEventID = workModule.onFailedEventID;
            }
            else if (charaSchedules.TryGetValue(c.RefID, out var schedule ) && schedule.Get(currentHour).isActive)
            {
                // pay wage whenever the previous hour was active - a specific command, or just Sandboxed
                var jobID = schedule.Get(currentHour).jobID;

                var preset = jobID != "" ? this.JobPostsPresets.Find(x => x.jobPostID == jobID) : null;
                payout = preset?.hourlyPayout;
                if (preset != null)
                {
                    cadence = preset.paymentCadence;
                    payoutSourceName = preset.Name;
                    paidEventID = preset.onPaidEventID;
                    failedEventID = preset.onFailedEventID;
                }
            }

            if (payout == null) continue;

            // prefer the faction that actually dispatched c into this job (see
            // Character_Factions.GetWorkFactionSourceOrDefault / AddWorkFaction's sourceFaction param),
            // falling back to home faction for untracked/legacy assignments.
            var targetFaction = c.FactionManager.GetWorkFactionSourceOrDefault(this.ID);
            if(targetFaction == null) continue;

            // self owes wage to targetFaction - accrued into a System 2 Obligation_Salary (accumulates
            // hours worked until its own PaymentCadence resolves) rather than System 1's immediately-
            // daily-resolved TradeOrder. See TradeManager.GetOrCreateSalaryObligation/Obligation_Salary.
            // One obligation per payee (c.RefID), not shared across everyone holding the same job post -
            // see GetOrCreateSalaryObligation's doc comment.
            var salaryObligation = this.TradeManager.GetOrCreateSalaryObligation(targetFaction, cadence, payoutSourceName, c.RefID);
            foreach (var pay in payout)
            {
                salaryObligation.AccrueHour(ScalePayout(pay, payoutMultiplier), paidEventID, failedEventID);
            }
        }

        // Staffing toggles and events must not rewrite eligibility for the hour just accrued.
        FallbackWorkerManager.UpdateStaffing(this);
        StartHourlyEvents();
    }

    /// <summary>pay scaled by multiplier (rounded) as a copy - pay itself when the multiplier is 1 or pay is null.</summary>
    public static ItemEntry ScalePayout(ItemEntry pay, float multiplier)
    {
        if (pay == null || multiplier == 1f) return pay;
        return new ItemEntry(pay) { itemCount = Mathf.RoundToInt(pay.itemCount * multiplier) };
    }

    /// <summary>
    /// Pay-per-hour-stayed: if c's MemberType here bills by the hour (MembershipFeeInit.hourlyFee), adds one hour to the
    /// Obligation_MembershipFee c's payer (Character_Factions.GetWorkFactionSourceOrDefault - the priority home for a
    /// recreation membership) owes this faction, billed at the fee's cadence. Only player payers are tracked, like flat
    /// membership fees (NPC-to-NPC charges always succeed - TradeManager.TryChargeObligation).
    /// </summary>
    void AccrueHourlyUsage(Character_Trainable c)
    {
        var fee = GetMemberType(c)?.membershipFee;
        var hourly = fee?.hourlyFee;
        if (hourly == null || string.IsNullOrEmpty(hourly.itemID) || hourly.itemCount <= 0) return;
        var payer = c.FactionManager.GetWorkFactionSourceOrDefault(this.ID);
        if (payer == null || payer == this || !payer.isPlayerFaction || payer.TradeManager == null) return;
        payer.TradeManager.GetOrCreateMembershipFeeObligation(this, fee.cadence).AccrueUsage(hourly);
    }

    protected void OnHourPreUpdate()
    {
        if (!scr_UpdateHandler.current.EventHandler.Active)
        {
            var newlist = new List<Manageable_Party>(this.SubFactions);
            foreach (var i in newlist) i.CleanupDetection();
        }
    }

    protected void OnTimeUpdate(TimeSpan t, TimeSpan t_real)
    {
        RecreationUtility.UpdateVenueActivities(this);
        // check daily reset
        DateTime currentTime = scr_System_Time.current.getCurrentTime();
        int currentHour = currentTime.Hour;
        int currentMinute = currentTime.Minute;

        Manage(currentHour, currentMinute);
    }

    public void NotifyFactionMemberChange()
    {
        if (inventoryLink && !isPlayerManagedFaction) SetInventoryLinked(false);
        this.charaMaintenanceCostCache = null;
        this.Inventory?.InvalidateTracker();
    }


    protected void OnDayUpdate_0(int updateOrder)
    {
        if (updateOrder != 0) return;
        DailyReport.Clear();
        dailyNeedFailures.Clear();
        if (isPlayerFaction) mealHours.Clear();
        meal?.ClearCookedByHour();
        foreach (var i in this.SubFactions) i.OnDayUpdate_0();
    }

    protected void OnDayUpdate_1(int updateOrder)
    {
        if (updateOrder != 1) return;
        // TradeOrders/Obligations already fully settled by now - see OnDayUpdate_PaymentResolve, which runs
        // (across every faction, over several retry passes) between Observer_globalTime_Day(0) and (1).
        this.SalesManager.DailyUpdate();
        CheckDailyResourceConsumption();
        // character log their daily consumption at updateOrder 2

        // Re-add (daily, after OnDayUpdate_0's DailyReport.Clear wiped yesterday's - see OnDayUpdate_0) a
        // conflict-colored warning per floor whose rent/maintenance last failed to resolve - see
        // TradeManager.unmaintainedFloorRefs. Only floors still currently held are reported, so a vacated
        // floor's stale entry never surfaces.
        foreach (var floor in this.ManagedFloors)
        {
            if (floor == null || !this.TradeManager.unmaintainedFloorRefs.Contains(floor.refID)) continue;
            DailyReport.AddManageReport(LocalizeDictionary.QueryThenParse("obligation_rent_unmaintained_warning").Replace("$floor$", floor.displayName), true);
        }
    }

    /// <summary>
    /// Whether the floor job takes place on is currently maintained (its rent/maintenance charge paid at
    /// the last resolution - see TradeManager.unmaintainedFloorRefs / Obligation_Rent.HandlePaymentEvent).
    /// Intended as the gate future job types check before running on a location. Jobs with no resolvable
    /// room/floor (rally points, world-map moves, etc.) are always considered maintained - unmaintenance
    /// is a floor-level state that must never hard-block floor-less jobs. Floors carrying no
    /// rent/maintenance cost at all are ALSO always considered maintained (nothing to fail paying - and
    /// no payment event ever fires for them, see Obligation_Rent.HandlePaymentEvent's per-floor skip);
    /// a stale unmaintained entry left behind by a later cost removal self-heals here.
    /// </summary>
    public bool IsFloorMaintained(Job job)
    {
        var floor = job == null || job.ParentRoom == null ? null : job.ParentRoom.parentFloor;
        if (floor == null) return true;
        if (!TradeManager.unmaintainedFloorRefs.Contains(floor.refID)) return true;

        if (!FloorHasAnyRentCost(floor))
        {
            TradeManager.unmaintainedFloorRefs.Remove(floor.refID);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Whether floor carries any rent/maintenance cost under THIS faction at all - same whole-vs-unit
    /// template resolution as Obligation_Rent.GetRelevantFloors (which faction's own MapPlan instantiated
    /// the floor decides which cost table applies), with a null/zero fee counting as no cost.
    /// </summary>
    bool FloorHasAnyRentCost(Floor_Instance floor)
    {
        var floorBase = floor.FloorBase;
        var mapTemplate = floor.MapTemplate;
        if (floorBase == null || mapTemplate == null) return false;

        var rentCost = mapTemplate.ID == this.mapPlanID ? floorBase.wholeBuildingRent : floorBase.unitRent;
        return rentCost != null
            && ((rentCost.maintenanceFee != null && rentCost.maintenanceFee.itemCount > 0)
                || (rentCost.rentFee != null && rentCost.rentFee.itemCount > 0));
    }

    public void AddPayment(Manageable targetFaction, ItemEntry entry, ItemEntry cost, int count, ProductionOrderType orderType = ProductionOrderType.craftCount)
    {
        this.TradeOrders.Add(new TradeOrder(this, targetFaction, entry, cost, count, orderType));
    }

    /// <summary>
    /// Live registry (JsonIgnore) of this faction's own TradeOrders still awaiting resolution today -
    /// populated fresh each day on pass 0, drained as each one's ProcessOrder call succeeds. See
    /// OnDayUpdate_PaymentResolve.
    /// </summary>
    [JsonIgnore] List<TradeOrder> pendingTradeOrdersToday = new List<TradeOrder>();

    /// <summary>
    /// Multi-pass daily settlement for both payment systems - replaces the old single-shot
    /// ProcessAllTransactions/TradeManager.ResolveDue, called once per Observer_globalTime_PaymentResolve
    /// pass (between Observer_globalTime_Day(0) and (1); see that event's doc comment). Pass 0 snapshots
    /// every TradeOrder actually needing resolution today; every pass retries each still-pending one
    /// (TradeOrder.ProcessOrder already re-checks live inventory on every call, so it's naturally safe to
    /// retry), and the final pass reports whatever's still unresolved as a real failure instead of retrying
    /// forever - fixing the case where e.g. a cost of 20 fails against a current balance of 10, even though
    /// a different order due the same day would have brought in 100 first. TradeManager.ResolveDuePass gets
    /// the exact same pass/totalPasses so Obligations (salary/rent/debt/sales) settle on the same schedule,
    /// including cross-faction dependencies (every faction gets a chance to receive pass-N income before
    /// pass-N+1 starts for anyone).
    /// </summary>
    protected void OnDayUpdate_PaymentResolve(int pass, int totalPasses)
    {
        if (pass == 0)
        {
            pendingTradeOrdersToday.Clear();
            foreach (var t in TradeOrders) if (t.Count >= 1) pendingTradeOrdersToday.Add(t);
        }

        bool isFinalPass = pass == totalPasses - 1;
        for (int i = pendingTradeOrdersToday.Count - 1; i >= 0; i--)
        {
            var trade = pendingTradeOrdersToday[i];
            if (trade.Count < 1) { pendingTradeOrdersToday.RemoveAt(i); continue; }

            if (trade.ProcessOrder(out string text))
            {
                pendingTradeOrdersToday.RemoveAt(i);
            }
            else if (isFinalPass)
            {
                DailyReport.AddTradeWarning(text);
                trade.TargetFaction?.DailyReport.AddTradeWarning(LocalizeDictionary.QueryThenParse("msg_trade_counterpartyFailure")
                    .Replace("$faction$", FactionDisplayName).Replace("$details$", text));
                pendingTradeOrdersToday.RemoveAt(i);
            }
        }

        // Settled single-buy-in (craftCount) orders are kept around after completion so the player can see
        // them as fulfilled in the trade UI - see CHANGELOG 09/12. That's only meaningful for a
        // player-viewed faction though; NPC factions have no UI to show it off in, so leaving this disabled
        // for them just accumulates dead TradeOrder objects forever. See also the load-time sweep in
        // OnAfterDeserialize, which purges any such backlog NPC factions already picked up on 09/12-09/14 saves.
        if (isFinalPass && !isPlayerFaction) RemoveSettledSingleBuyInOrders();

        this.TradeManager.ResolveDuePass(scr_System_Time.current.getCurrentTime(), pass, totalPasses);
    }

    void RemoveSettledSingleBuyInOrders()
    {
        for (int i = TradeOrders.Count - 1; i >= 0; i--)
        {
            if (TradeOrders[i].Count < 1 && TradeOrders[i].orderType == ProductionOrderType.craftCount) TradeOrders.RemoveAt(i);
        }
    }

    [JsonProperty] protected int rallyJobID = -1;
    protected Job_MoveLocation _rallyJob = null;
    [JsonIgnore] 
    public Job_MoveLocation FactionRallyJob
    {
        get
        {
            if (IsLocationless) return null;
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

    protected void OnDayUpdate_3(int updateOrder)
    {   // character log their daily consumption at updateOrder 2, refresh report at update3
        if (updateOrder != 3) return;
        FireDailyNeedFailureEvent();
        this.DailyReport.FinalizeReport();
        RefreshSalesInventory();
    }

    // Only membership persists. Physical inventories and their owners never change.
    [JsonProperty("faction_inventory_link", DefaultValueHandling = DefaultValueHandling.Ignore)]
    bool inventoryLink;
    [JsonIgnore] public bool InventoryLinked => inventoryLink && isPlayerManagedFaction;
    [JsonIgnore] Manageable[] inventoryPartners = Array.Empty<Manageable>();
    [JsonIgnore] public IReadOnlyList<Manageable> InventoryPartners => inventoryPartners;
    public bool SharesInventoryWith(Manageable other) =>
        other != null && Array.IndexOf(inventoryPartners, other) >= 0;

    public void SetInventoryLinked(bool enabled)
    {
        if (enabled && !isPlayerManagedFaction || enabled == inventoryLink) return;
        inventoryLink = enabled;
        inventoryPartners = Array.Empty<Manageable>();
        RebuildInventoryLinks(scr_System_CampaignManager.current.ActivityFactions);
    }

    public static void RebuildInventoryLinks(IEnumerable<Manageable> factions)
    {
        var group = new List<Manageable>();
        foreach (var faction in factions)
        {
            faction.inventoryPartners = Array.Empty<Manageable>();
            if (!faction.inventoryLink) continue;
            if (faction.isPlayerManagedFaction) group.Add(faction);
            else faction.inventoryLink = false;
        }
        group.Sort((a, b) => string.CompareOrdinal(a.ID, b.ID));
        foreach (var member in group)
            member.inventoryPartners = group.FindAll(f => f != member).ToArray();
    }

    [JsonProperty] protected FactionInventory _inventory;
    [JsonIgnore] public FactionInventory Inventory { get { return _inventory; } }
    public List<ProductionOrder> ProductionOrders = new List<ProductionOrder>();

    /// <summary>
    /// Legacy save-format storage for TradeOrder ("System 1") - old save files serialize this list
    /// directly under Manageable as "TradeOrders", so this field is kept (under that same JSON name, via
    /// the explicit JsonProperty name below) purely so existing saves still deserialize their data instead
    /// of silently losing it. Actual ownership now lives on TradeManager.TradeOrders; OnAfterDeserialize
    /// migrates any entries found here into it exactly once, then this list is left empty going forward -
    /// use the TradeOrders property below, never this field, for anything but that migration.
    /// </summary>
    [JsonProperty("TradeOrders")] protected List<TradeOrder> legacyTradeOrders = new List<TradeOrder>();

    /// <summary>
    /// Storage for TradeOrder ("System 1" - player-authored, daily-resolved trades) lives on TradeManager
    /// (which also owns "System 2" - salary/rent/fee/debt RecurringObligations, resolved on their own
    /// PaymentCadence). This property is a pass-through so every existing caller (AddTradeOrder,
    /// OnDayUpdate_PaymentResolve, and the UI trade panels that mutate this list directly) keeps working
    /// unchanged - the two systems' storage is shared, but their resolution logic stays separate: both are
    /// driven by the same Observer_globalTime_PaymentResolve passes (OnDayUpdate_PaymentResolve /
    /// TradeManager.ResolveDuePass), but each resolves its own list independently.
    /// </summary>
    [JsonIgnore] public List<TradeOrder> TradeOrders { get { return TradeManager.TradeOrders; } }

    public SalesManager SalesManager = null;
    public TradeManager TradeManager = null;

    public Manageable()
    {

    }

    /// <summary>
    /// USED FOR SERIALIZER ONLY DO NOT MANUALLY CALL
    /// </summary>
    public Manageable(string id){
        InitScript();
        this.ID = id;
        this.managedRoomRefs = new Dictionary<int, List<int>>();
        charaSchedules = new Dictionary<int, Job_Schedule>();
        charaGuestStatus.Clear();
        this._inventory = new FactionInventory(this);
        this.SalesManager = new SalesManager(this);
        this.TradeManager = new TradeManager(this);
    }

    string socialStatus_manager, socialStatus_member, socialStatus_visitor, socialStatus_prisoner, socialStatus_baseString;


    [JsonProperty] public List<Manageable_Party> SubFactions = new List<Manageable_Party>();

    [JsonIgnore]
    public List<Manageable_Party> KidnapFactions
    { get
        {
            var kidnaps = new List<Manageable_Party>();
            foreach(var cref in kidnappedTime.Keys)
            {
                if (!this.charaGuestStatus.TryGetValue(cref, out var value)) continue;
                var c = scr_System_CampaignManager.current.FindInstanceByID(cref);
                var kk = c.FactionManager.CurrentLockedParty;
                if (kk != null && !kidnaps.Contains(kk)) kidnaps.Add(kk);

            }
            return kidnaps;
        } }
    public Manageable_Party CreateParty()
    {
        var v = new Manageable_Party(this, $"{this.ID}_subfaction_{this.SubFactions.Count}");
        SubFactions.Add(v);
        return v;
    }

    public Manageable_Party GetParty(string id)
    {
        return this.SubFactions.Find(x => x.ID == id);
    }
    /// <summary>


    public Dictionary<int, DateTime> kidnappedTime = new Dictionary<int, DateTime>();

    public double GetKidnappedDays(Character_Trainable c)
    {
        if (c == null) return -1;
        if (!this.isPlayerFaction) return -1;
        if (kidnappedTime.TryGetValue(c.RefID, out var initialTime))
        {
            return (scr_System_Time.current.getCurrentTime() - initialTime).TotalDays;
        }
        else return -1;
    }

    /// </summary>
    /// <param name="c"></param>
    public void NotifyCharaKidnapped(Character_Trainable c)
    {
        if (!this.isPlayerFaction) return;
        if (c == null) return;
        if (kidnappedTime.ContainsKey(c.RefID)) return;
        kidnappedTime[c.RefID] = scr_System_Time.current.getCurrentTime();
    }
    public void NotifyCharaRescued(Character_Trainable c)
    {
        if (c == null) return;
        kidnappedTime.Remove(c.RefID);
    }


    protected void InitScript()
    {
        actorTagContexts?.Clear();
        jobInfo = LocalizeDictionary.QueryThenParse("ui_management_production_jobPostDesc");
        jobAssigned = LocalizeDictionary.QueryThenParse("ui_management_production_jobAssigned");
        jobReqByOrder = LocalizeDictionary.QueryThenParse("ui_management_production_jobReqByOrder");
        jobReqByMaintenance = LocalizeDictionary.QueryThenParse("ui_management_production_jobReqByMaintenance");
        jobAlert = LocalizeDictionary.QueryThenParse("ui_management_production_jobAlert");
        
        scr_System_Time.current.Observer_globalTime += OnTimeUpdate;
        scr_System_Time.current.Observer_globalTime_Day += OnDayUpdate_0;
        scr_System_Time.current.Observer_globalTime_Day += OnDayUpdate_1;
        scr_System_Time.current.Observer_globalTime_Day += OnDayUpdate_3;
        scr_System_Time.current.Observer_globalTime_PaymentResolve += OnDayUpdate_PaymentResolve;

        scr_System_Time.current.Observer_globalTime_5min += OnTimeUpdate5;
        scr_System_Time.current.Observer_globalTime_Hours += OnHourUpdate;
        scr_UpdateHandler.current.Observer_PreUpdateTime_Hourly += OnHourPreUpdate;

        socialStatus_manager = LocalizeDictionary.QueryThenParse("management_faction_socialStatus_manager");
        socialStatus_member = LocalizeDictionary.QueryThenParse("management_faction_socialStatus_member");
        socialStatus_visitor = LocalizeDictionary.QueryThenParse("management_faction_socialStatus_visitor");
        socialStatus_prisoner = LocalizeDictionary.QueryThenParse("management_faction_socialStatus_prisoner");

        socialStatus_baseString = LocalizeDictionary.QueryThenParse("management_faction_socialStatus_baseString");
    }


    /// <summary>
    /// c's recreation booking here that actually drives hour (Character_Factions.GetEffectiveBooking) - its schedule stands
    /// in for c's schedule at this faction for those hours. At c's own workplace a shift hour wins over a booking (unless
    /// the booking is overrideWork); at c's home the booking wins over the home schedule.
    /// </summary>
    HourlySchedule GetBookingSchedule(Character_Trainable c, int hour, int daysLookahead)
    {
        var booking = c.FactionManager.GetEffectiveBooking(hour, daysLookahead);
        return booking != null && booking.Faction == this ? booking.Schedule : null;
    }

    /// <summary>
    /// Whether this faction's OWN schedule for c claims hour: the party gathering override, c's MemberType shift, or
    /// c's assigned hours here. Recreation bookings never count - Character_Factions.CurrentJobScheduleFaction weighs
    /// those itself, and sleep placement / the recreation planner must not see them as schedules.
    /// </summary>
    public bool HasScheduleFor(Character_Trainable c, int hour, int daysLookahead = 0)
    {
        if (FactionUtility.TryGetPartyGatheringOverride(c, hour, out _)) return true;
        return HasOwnShift(c, hour, daysLookahead);
    }

    /// <summary>c's MemberType shift (unless custom-overridden) or c's active assigned hours here cover hour.</summary>
    bool HasOwnShift(Character_Trainable c, int hour, int daysLookahead)
    {
        if (!HasCustomOverride(c) && GetMemberTypeSchedule(c, hour, daysLookahead) != null) return true;
        if (charaSchedules.TryGetValue(c.RefID, out var schedule))
        {
            return schedule.Get(hour).isActive;
        }
        else return false;
    }

    /// <summary>
    /// Whether c actually works a shift here at hour (daysLookahead days from today; -1 = yesterday): this faction has a
    /// shift for c then (MemberType shift or assigned hours - HasOwnShift) AND c's schedule really resolves to it - c's
    /// CurrentJobScheduleFaction is this faction, with no party gathering and no recreation booking in effect. So hours
    /// c's schedule did not give to this work (forbid-work home, unpaid fee, salary strike, a party, an overriding
    /// booking) are not shift hours. What salary and staffing counts read.
    /// </summary>
    public bool IsOnShift(Character_Trainable c, int hour, int daysLookahead = 0)
    {
        if (c == null || !HasOwnShift(c, hour, daysLookahead)) return false;
        if (FactionUtility.TryGetPartyGatheringOverride(c, hour, out _)) return false;
        if (c.FactionManager.GetEffectiveBooking(hour, daysLookahead) != null) return false;
        return c.FactionManager.CurrentJobScheduleFaction(hour, daysLookahead) == this;
    }

    public HourlySchedule GetHourlySchedule(Character_Trainable c, int hour, int daysLookahead = 0)
    {
        if (FactionUtility.TryGetPartyGatheringOverride(c, hour, out var schedule)) return schedule;
        var booked = GetBookingSchedule(c, hour, daysLookahead);
        if (booked != null) return booked;
        var types = GetMemberTypeSchedule(c, hour, daysLookahead);
        if (!HasCustomOverride(c) && types != null) return types;
        if (charaSchedules.TryGetValue(c.RefID, out var schedulec) && schedulec.Get(hour).isActive) return schedulec.Get(hour);
        return null;
    }
    public Job_Schedule GetSchedule(Character_Trainable c)
    {
        if (ManagedRefs.Contains(c.RefID)) return charaSchedules[c.RefID];
        else return null;
    }

    /// <summary>
    /// True once c's current member type allows customOverride AND the player has explicitly turned
    /// on Job_Schedule.UseCustomOverride for this faction. While false, GetMemberTypeSchedule keeps
    /// driving every hour as normal (whatever the player has staged in charaSchedules is preserved but
    /// inactive); once true, the shared workModule schedule is discarded entirely in favor of
    /// charaSchedules - see GetSchedule/HasScheduleFor.
    /// </summary>
    bool HasCustomOverride(Character_Trainable c)
    {
        if (!GetMemberType(c).allowCustomOverride) return false;
        return GetUseCustomOverride(c);
    }

    /// <summary>
    /// Raw accessor for Job_Schedule.UseCustomOverride, without the allowCustomOverride permission
    /// check that HasCustomOverride applies to the actual scheduling read-path - used by the Schedule
    /// UI to reflect/toggle the player's explicit choice directly.
    /// </summary>
    public bool GetUseCustomOverride(Character_Trainable c)
    {
        return charaSchedules.TryGetValue(c.RefID, out var setting) && setting != null && setting.UseCustomOverride ;
    }

    public void SetUseCustomOverride(Character_Trainable c, bool value)
    {
        if (!charaSchedules.ContainsKey(c.RefID)) return;
        charaSchedules[c.RefID].UseCustomOverride = value;
    }

    /// <summary>
    /// If c's current member type in this faction carries a workModule covering this hour, builds a
    /// read-only HourlySchedule from it, or null if there's no such override for this hour. These
    /// hours are fixed by the status itself (not editable through the Schedule UI) and take priority
    /// over any loose/manually-assigned hour - see GetSchedule/HasScheduleFor. Superseded entirely
    /// (for every hour, not just this one) once HasCustomOverride(c) is true.
    /// <br/> daysLookahead: 0 = today (default), 1 = tomorrow, etc. - pass a nonzero value when hour
    /// belongs to a future day, e.g. a sleep lookahead that crosses midnight.
    /// <br/> Null for every hour while c's shift here is paused (Character_Factions.IsWorkPaused).
    /// </summary>
    HourlySchedule GetMemberTypeSchedule(Character_Trainable c, int hour, int daysLookahead = 0)
    {
        if (c.FactionManager.IsWorkPaused(this)) return null;
        var module = GetMemberType(c).workModule;
        if (module == null || !module.IsActiveAt(hour, daysLookahead, HolidayCalendarFor(c))) return null;
        return module.CachedSchedule;
    }

    public HourlySchedule GetSchedule(Character_Trainable c, int hour, int daysLookahead = 0)
    {
        if (FactionUtility.TryGetPartyGatheringOverride(c, hour, out var sc)) return sc;
        var booked = GetBookingSchedule(c, hour, daysLookahead);
        if (booked != null) return booked;
        if (!HasCustomOverride(c))
        {
            var memberTypeSchedule = GetMemberTypeSchedule(c, hour, daysLookahead);
            if (memberTypeSchedule != null) return memberTypeSchedule;
        }

        if (charaSchedules.TryGetValue(c.RefID, out var setting) && setting != null) return setting.Get(hour);
        else return null;
    }


    public bool GetProductionOrder(in Job_Furniture sourceJob, out COM com, out ProductionOrder order)
    {
        com = null;
        order = null;
        if (sourceJob == null) return false;
        foreach (var jbPost in jobPosts) {

            if (jbPost.Value.Contains(sourceJob))
            {
                com = jbPost.Key;

                foreach (var pOrder in ProductionOrders)
                {
                    if (pOrder.Count <= 0) continue;
                    if (com.comTags.Contains(pOrder.Recipe.jobKeyword))
                    {
                        order = pOrder;
                        return true;
                    }
                }
            }
        }
        com = null;
        return false;
    }

    public ProductionOrder GetProductionOrdersByUID (string UID)
    {
        return ProductionOrders.Find(x=>x.Recipe.RecipeUID == UID);
    }


    public void AddTradeOrder_ImmediateResolve(Dictionary<ItemEntry, TradeOrder> trs)
    {

        foreach(var kvp in trs)
        {
            var trade = kvp.Value;
            var count = trade.Count;
            if (count < 1) continue;
            if (!trade.ProcessOrder(out string text))
            {
                DailyReport.AddTradeWarning(text);
                trade.TargetFaction?.DailyReport.AddTradeWarning(LocalizeDictionary.QueryThenParse("msg_trade_counterpartyFailure")
                    .Replace("$faction$", FactionDisplayName).Replace("$details$", text));
            }
            else if (kvp.Key.innerStock > 0)
            {
                kvp.Key.innerStock = Math.Max(0, kvp.Key.innerStock - count);
            }
        }
    }

    public void AddTradeOrder(ItemEntry entry, ItemEntry costs, Manageable target, int count, ProductionOrderType orderType = ProductionOrderType.craftCount, bool allowDuplicate = true, bool reversed = false)
    {
        this.TradeOrders.Add(new TradeOrder(this, target, entry, costs, count, orderType, reversed));
    }

    public void AddProductionOrder(ItemComponentTemplate_Craftable_Recipe recipe, int count, ProductionOrderType orderType = ProductionOrderType.craftCount, bool allowDuplicate = true)
    {
        //Debug.Log("adding PO " + recipe.RecipeUID + " with count " + count + " and type " + orderType.ToString());
        if (!allowDuplicate && GetProductionOrdersByUID(recipe.RecipeUID) != null) return; 
        ProductionOrders.Add(new ProductionOrder(this, ref recipe, ref this._inventory, count, orderType));
    }

    public void RemoveProductionOrder(ProductionOrder order)
    {
        if (ProductionOrders.Contains(order)) ProductionOrders.Remove(order);
    }

    public bool HasProductionOrder(ProductionOrder order)
    {
        return ProductionOrders.Contains(order);
    }

    public void RemoveTradeOrder(TradeOrder order)
    {
        if (this.TradeOrders.Contains(order)) TradeOrders.Remove(order);
    }

    public bool HasTradeOrder(TradeOrder entry)
    {
        return TradeOrders.Contains(entry);
    }

    public void RemoveSalesOrder(SalesManager.ItemMatch order)
    {
        if (this.SalesManager.salesOrder.Contains(order)) this.SalesManager.salesOrder.Remove(order);
    }

    public bool HasSalesOrder(SalesManager.ItemMatch order)
    {
        return this.SalesManager.salesOrder.Contains(order);
    }

    protected void Manage(int currentHour, int currentMinute)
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

        // copy: a party can delete itself while managed (an immediately run MIA self release -> ReleaseFromMIA ->
        // CleanupDetection -> RemoveSubfaction), same as OnHourPreUpdate
        foreach(var i in new List<Manageable_Party>(this.SubFactions))
        {
            i.Manage(currentHour, currentMinute);
        }
        //foreach (var p in this.SubFactions) p.Manage(currentHour, currentMinute);
       // string s = "Faction [" + ID + "] manage at hour [" + currentHour + "]";
       // s += "\n" + Inventory.PrintContent();// + " _ " + String.Join(" ", Inventory.PrintTracker());
    }

    public enum ProductionOrderType
    {
        craftCount,
        craftUntilCount
    }

    /// <param name="allDistances">keep every pathable target, not only those at the nearest distance (callers ranking by something else)</param>
    public List<Job_CharaCOM> GetValidCharaCOMByTag(Character_Trainable chara, string tag,  ref string ss, bool restrainedOnly = true, bool allDistances = false)
    {
        List<Job_CharaCOM> possibleJobs = new List<Job_CharaCOM>();
        foreach (var i in ManagedChara)
        {
            if (i.RefID != chara.RefID &&
                !FurnitureOccupancyUtility.IsInCarry(i) &&   // carrying / being carried (携带): not sought out
                MapUtility.CanReachToInteract(chara, i) &&   // never across a divider: a mover goes in, one who can't move stays in scope
                ( scr_System_CentralControl.current.CanInteractWith(chara.RefID, i.RefID) ) &&
                (!restrainedOnly || i.isRestrained) &&
                (i.InteractionJob.HasAvailableCOMwithCOMTags (new List<string>() { tag  }))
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

    public List<int> GetOwnedRooms(Character_Trainable c)
    {
        if (this.OwnedRoomByChara.TryGetValue(c.RefID, out var list)) return list;
        return null;
    }

    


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

        List<Job_Furniture> possibleJobs = new List<Job_Furniture>();
        string ss = " (" + ID + ")";
        if (tagoverride == "") tagoverride = filter.matchCOMTag;
        if (comIDOverride == "") comIDOverride = filter.matchCOMID;
        if (scr_System_CentralControl.current.isSafeMode && scr_System_Serializer.current.nsfwKeywords.Contains(tagoverride)) return new List<Job_Furniture>();
        // a prisoner's own searches stay in their prison area; scheduled work (searchJobList) is not confined
        var prisonArea = filter.searchJobList ? null : PrisonerJobRestriction.GetArea(chara);

        // Draw the schedule command once, both for validation and query-specific rest preference.
        var scheduleCOM = filter.searchJobList ? GetSchedule(chara, currentHour).getRandCOM : null;
        if (filter.searchJobList && !FactionUtility.TryFindValidJobInstances(jobPosts, out possibleJobs, this.managedRoomRefs, chara, scheduleCOM == null ? "" : scheduleCOM.ID, filter.checkBlacklist))
        {
            ss += $" found no valid [{tagoverride}] Job offered by Furnitures from chara[{chara.FirstName}] currenthour[{currentHour}], checkBlacklist[{filter.checkBlacklist}]";
            if (s != null) s.Add(ss);
            return new List<Job_Furniture>();
        }
        if (filter.searchNonJobList && !FactionUtility.TryFindValidNonJobInstances(nonjobPosts, managedRoomRefs, out possibleJobs, chara, comIDOverride, tagoverride, filter.checkBlacklist))
        {
            ss += $" found no valid [{tagoverride}] nonJob offered by Furnitures from chara[{chara.FirstName}] currenthour[{currentHour}], checkBlacklist[{filter.checkBlacklist}]";
            if (s != null) s.Add(ss);
            return new List<Job_Furniture>();
        }

        bool detailog = false;
        var bedPriority = BedPreferenceUtility.GetEffectivePriority(chara);

        for (int i = possibleJobs.Count - 1; i >= 0; i--)
        {
            var j = possibleJobs[i];
            if (!BedPreferenceUtility.Allows(bedPriority, j)) { possibleJobs.RemoveAt(i); continue; }
            if (filter.skipPrivateRoom && j.ParentRoom.isRoomPrivate)
            {
                if (detailog)  ss += $"\n{j.DisplayName} removed due to room private {j.ParentRoom.isRoomPrivate} and skipprivate {filter.skipPrivateRoom}";
                possibleJobs.RemoveAt(i);
                continue;
            }
            // a prisoner's area replaces the exclusion: their jail block is theirs to use
            if (filter.excludePrisonRooms && prisonArea == null && j.ParentRoom.isRoomPrison)
            {
                if (detailog) ss += $"\n{j.DisplayName} removed due to room {j.ParentRoom.RefID} being a prison room and filter.excludePrisonRooms true";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (filter.respectRoomGender && j.ParentRoom.IsOppositeSex(chara))
            {
                if (detailog) ss += $"\n{j.DisplayName} removed due to room {j.ParentRoom.RefID} gender preference {j.ParentRoom.GenderPreference} and filter.respectRoomGender true";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (restrictRoomList != null && (j.ParentRoom == null || !restrictRoomList.Contains(j.ParentRoom.RefID)))
            {
                if (detailog) ss += $"\n{j.DisplayName} removed due to room {(j.ParentRoom == null ? "null" : j.ParentRoom.RefID)} match with restrictRoomList {String.Join(" ", restrictRoomList)}";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (prisonArea != null && !prisonArea.Allows(j))
            {
                if (detailog) ss += $"\n{j.DisplayName} removed: outside {chara.FirstName}'s prison area";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (!FactionUtility.TryValidateInstances(j, chara))
            {
                if (detailog) ss += $"\n{j.DisplayName} removed due to chara {(chara.FirstName)} not passing validation check";
                possibleJobs.RemoveAt(i);
                continue;
            }
            if (detailog) ss += $"\n{j.DisplayName} in {j.ParentRoom.DisplayNameShort} passed all validation, get to ValidPaths";
        }

        //bool result = FactionUtility.GetValidPaths(ref possibleJobs, chara, ref ss, !shortestPathOnly);

        if (preferredBedType == null)
        {
            var queryID = filter.searchNonJobList ? comIDOverride : scheduleCOM?.ID;
            var queryTag = filter.searchNonJobList ? tagoverride : "";
            preferredBedType = FactionUtility.GetPreferredBedTypeForQuery(chara, queryID, queryTag);
        }
        if (FactionUtility.GetValidPathsWithHeuristic(ref possibleJobs, chara, heuristic, maxCount, ref ss, preferredBedType))
        {
            if (s != null) s.Add(ss);
            return possibleJobs;
        }
        else
        {
            if (chara.isImprisoned && s != null) s.Add($"Prisoner {chara.CallName} no validpaths");
            
            //Debug.Log("GetValidPaths failed after " + (DateTime.Now - startTime).TotalNanoseconds + "ms");
            return new List<Job_Furniture>();
        }

    }
    /// <summary>
    /// Search the job-tagged furniture posts (jobPosts) by COM ID and/or tag, independent of chara's schedule.
    /// GetValidJobs_Heuristics only reaches jobPosts through the schedule's random COM, so behavior nodes that
    /// pick job commands themselves (e.g. TryFindNurseJobNode) use this instead. No implicit private-room rule:
    /// filter.skipPrivateRoom applies as usual, and postFilter (job, matched COM) can reject anything else.
    /// </summary>
    public List<Job_Furniture> GetValidJobPosts_Heuristics(
        Func<Job_Furniture, Character_Trainable, Dictionary<int, float>, float> heuristic,
        int maxCount,
        Character_Trainable chara,
        PathingRoomFilter filter,
        string comID = "",
        string comTag = "",
        Func<Job_Furniture, COM, bool> postFilter = null,
        List<string> s = null)
    {
        var possibleJobs = new List<Job_Furniture>();
        string ss = $" ({ID}) jobPosts search id[{comID}] tag[{comTag}]";
        if (comID == "" && comTag == "") return possibleJobs;
        if (scr_System_CentralControl.current.isSafeMode && scr_System_Serializer.current.nsfwKeywords.Contains(comTag)) return possibleJobs;
        var bedPriority = BedPreferenceUtility.GetEffectivePriority(chara);

        foreach (var kvp in jobPosts)
        {
            var com = kvp.Key;
            if (comID != "" && com.ID != comID) continue;
            if (comTag != "" && !com.comTags.Contains(comTag)) continue;

            foreach (var post in kvp.Value)
            {
                if (post == null || post.ParentRoom == null || possibleJobs.Contains(post)) continue;
                if (!BedPreferenceUtility.Allows(bedPriority, post)) continue;
                if (!FactionUtility.IsPostRoomActiveNow(post)) continue;
                if (filter.skipPrivateRoom && post.ParentRoom.isRoomPrivate) continue;
                if (post.ParentRoom.Base?.requireHomeMembership == true && !post.ParentRoom.CanBeAccessedBy(chara)) continue;
                if (filter.excludePrisonRooms && post.ParentRoom.isRoomPrison) continue;
                if (filter.respectRoomGender && post.ParentRoom.IsOppositeSex(chara)) continue;
                if (filter.checkBlacklist && chara.Memory.MatchBlacklist(post.ParentRoom.RefID, post.allusableCOMs)) continue;
                if (chara.isRestrained && chara.Jail.ownerJob != post) continue;
                if (!post.ValidateActor(chara, com)) continue;
                if (postFilter != null && !postFilter(post, com)) continue;
                possibleJobs.Add(post);
            }
        }

        if (possibleJobs.Count == 0)
        {
            if (s != null) s.Add(ss + $" found no valid post for chara[{chara.FirstName}]");
            return possibleJobs;
        }

        if (FactionUtility.GetValidPathsWithHeuristic(ref possibleJobs, chara, heuristic, maxCount, ref ss))
        {
            if (s != null) s.Add(ss);
            return possibleJobs;
        }
        if (s != null) s.Add(ss);
        return new List<Job_Furniture>();
    }

    [JsonIgnore]
    public bool isMealHour { get { return isMealHourAt(scr_System_Time.current.getCurrentTime().Hour); } }

    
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
        else list = sortedList.Count > 0 ? sortedList.First().Value : new Dictionary<int, IEnumerable<TaggedEdge<int, Door_Instance>>>() ;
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


    public List<Job_Furniture> GetValidJobs_Jobs(Character_Trainable chara, int currentHour, ref string s)
    {
        string ss = " (" + ID + ")";
        var currentschedule = GetSchedule(chara, currentHour);
        if (currentschedule == null || currentschedule.comIDs.Count < 1)
        {
            ss += "no scheduled job";

            if (chara.CurrentJob != null)
            {
                ss += ", last job still ongoing " + " descriptions: " + chara.GetJobDescription();
            }
            if (s != null) s += ss;
            return null;
        }
        /*
        if (!isCharaInManagedSpace(chara))
        {
            s += "not inside managed space";
            continue;
        }*/

        var comid = currentschedule.getRandCOM;
        if (comid == null) return null;
        List<string> sss = new List<string>();
        var returnval = GetValidJobs_Heuristics(FactionUtility.Heuristic_Random, 1, chara, currentHour, FactionUtility.JobFilter, comIDOverride: comid.ID, s: sss);
        s += String.Join("\n", sss);
        return returnval;
    }



    protected bool ExistsProductionOrderWith(COM com)
    {
        return false;
    }

    protected bool isCharaInManagedSpace(int refID)
    {
        return isCharaInManagedSpace(scr_System_CampaignManager.current.FindInstanceByID(refID));
    }
    protected bool isCharaInManagedSpace(Character_Trainable c)
    {
        if (c == null) return false;
        var room = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID);
        if (room != null && managedRoomRefs.Keys.Contains(room.RefID)) return true;
        if (c.CurrentRoom.FactionOwner == this) return true;
        return false;
    }

    public bool isCharaManager(Character_Trainable c)
    {
        if (ManagerRefs == null || ManagerRefs.Count < 1) return false;
        return isCharaManager(c.RefID);
    }

    public bool isCharaManager(int charaRef)
    {
        return (ManagerRefs.Contains(charaRef));
    }

    protected List<int> _managerRefs = null;
    [JsonIgnore] public List<int> ManagerRefs { get { 
            if (_managerRefs == null)
            {
                _managerRefs = new List<int>();
                foreach (var i in charaGuestStatus)
                {
                    if (FactionUtility.TryGetMemberType(EffectiveGuestStatusID(i.Key, i.Value), out var status) && status.isManager)
                    {
                        _managerRefs.Add(i.Key);
                    }
                }
            }
            return _managerRefs; } }
    [JsonIgnore] public List<Character_Trainable> Managers { get { return ManagedChara.FindAll(x => ManagerRefs.Contains(x.RefID)); } }

    public List<int> RoomOwners(int roomRef) {
        if (managedRoomRefs.ContainsKey(roomRef)) return managedRoomRefs[roomRef];
        return new List<int>(); }
    /// <summary>RoomOwners(roomRef).Contains(charaRef) without the empty-list allocation for an unmanaged room.</summary>
    public bool IsRoomOwner(int roomRef, int charaRef)
    {
        return managedRoomRefs.TryGetValue(roomRef, out var owners) && owners.Contains(charaRef);
    }
    internal bool HasRoomOwners(int roomRef)
    {
        return managedRoomRefs.TryGetValue(roomRef, out var owners) && owners.Count > 0;
    }

    /// <summary>True when this faction has another unowned private room with an assignable bed (not prison).</summary>
    public bool HasEmptyAssignableRoom(int excludeRoomRef = -1)
    {
        foreach (var room in ManagedRooms.Values)
        {
            if (room == null || room.RefID == excludeRoomRef) continue;
            if (room.isRoomPrison || !room.isRoomPrivate || !room.CanAssignBedOwnership) continue;
            if (!HasRoomOwners(room.RefID)) return true;
        }
        return false;
    }

    public void AddToFaction(Floor_Instance floor, bool addAllCharaToFaction = false, bool setRoomOwnership = false, bool isRenting = true, string landlordFactionID = "")
    {
        foreach (Room_Instance ri in floor.rooms)
        {
            if (managedRoomRefs.ContainsKey(ri.RefID)) continue;
            AddToFaction(ri, addAllCharaToFaction, setRoomOwnership, isRenting, landlordFactionID);

        }
    }

    public void AddToFaction(Room_Instance room, bool addAllCharaToFaction = false, bool setRoomOwnership = false, bool isRenting = true, string landlordFactionID = "")
    {
        if (!this.managedRoomRefs.ContainsKey(room.RefID)) this.managedRoomRefs.Add(room.RefID, new List<int>());
        InvalidateJailBlocks();
        this.roomRefsCache = null;
        this.mainExit_cache = null;

        string overwriteID = room.Base != null ? room.Base.subfactionOwnerOverwrite : "";
        if (!string.IsNullOrEmpty(overwriteID) && overwriteID != this.ID)
        {
            var overwriteOrg = scr_System_CampaignManager.current.FindorAddSubfactionByID(overwriteID, this);
            if (overwriteOrg != null)
            {
                // the subfaction's own owning/renting status (and landlord, if any) comes from its own
                // MapPlan template, not from the host's - the host's occupancy status has no bearing on
                // whether the subfaction occupying this one unit is itself renting it, or from whom.
                overwriteOrg.AddToFaction(room, addAllCharaToFaction, setRoomOwnership, overwriteOrg.GetTemplateIsRentingFloor(), overwriteOrg.GetTemplateLandlordFactionID());
                Debug.Log($"add room {room.DisplayNameShort} to override faction {overwriteID}");
                return;
            }
        }


        room.SetFaction(this);
        // rentedFloors absent = owned; present (landlordFactionID may be empty = unspecified landlord,
        // charged to the Recycler) = renting - see TradeManager.rentedFloors / Obligation_Rent.GetCycleAccrual.
        // GetOrCreateRentObligationFor does NOT resolve/check that the landlord faction actually exists
        // yet (it may not, depending on faction init order) - it only stores the ID; resolution happens
        // lazily whenever it's actually needed.
        if (isRenting && !room.isStandalone && room.parentFloor != null)
        {
            this.TradeManager.rentedFloors[room.parentFloor.refID] = landlordFactionID ?? "";
            if (!string.IsNullOrEmpty(landlordFactionID)) this.TradeManager.GetOrCreateRentObligationFor(landlordFactionID);
        }
        //if (room.isRoomPrivate) roomOwnerships.Add(room.RefID, new List<int>());

        if (addAllCharaToFaction)
        {
            foreach (var c in scr_System_CampaignManager.current.CharaInRoom(room.RefID))
            {
                if (c != null)
                {
                    c.InitializeFaction(this, false);
                }

                if (setRoomOwnership && managedRoomRefs.ContainsKey(room.RefID))
                {
                    managedRoomRefs[room.RefID].Add(c.RefID);
                    room.NotifyOwnershipChange(managedRoomRefs[room.RefID]);
                }
            }
        }
        managedRoomOwnersRefs = null;
        RefreshRoomJobs(room);
    }

    /// <summary>
    /// A character may only own one room per faction - granting ownership of a new room first
    /// revokes ownership of any other room they currently hold in this faction.
    /// </summary>
    public void AddRoomOwnership(int charaRefID, int roomRefID)
    {
        if (!managedRoomRefs.ContainsKey(roomRefID)) return;

        if (OwnedRoomByChara.TryGetValue(charaRefID, out var owned))
        {
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                int otherRoomRefID = owned[i];
                if (otherRoomRefID != roomRefID) RemoveRoomOwnership(charaRefID, otherRoomRefID);
            }
        }

        if (!managedRoomRefs[roomRefID].Contains(charaRefID)) managedRoomRefs[roomRefID].Add(charaRefID);
        managedRoomOwnersRefs = null;
        scr_System_CampaignManager.current.Map.GetRoomByRef(roomRefID).NotifyOwnershipChange(managedRoomRefs[roomRefID]);
    }

    public void RemoveRoomOwnership(int charaRefID, int roomRefID)
    {
        if (!managedRoomRefs.ContainsKey(roomRefID)) return;
        managedRoomRefs[roomRefID].Remove(charaRefID);
        managedRoomOwnersRefs = null;
        scr_System_CampaignManager.current.Map.GetRoomByRef(roomRefID).NotifyOwnershipChange(managedRoomRefs[roomRefID]);
    }

    /// <summary>
    /// Wipes all owner assignments for a room without unregistering it from the faction -
    /// called when a room no longer has a private-bedroom or typed-bed ownership purpose.
    /// </summary>
    public void ClearRoomOwnership(int roomRefID)
    {
        if (!managedRoomRefs.TryGetValue(roomRefID, out var owners) || owners.Count == 0) return;
        owners.Clear();
        managedRoomOwnersRefs = null;
        scr_System_CampaignManager.current.Map.GetRoomByRef(roomRefID)?.NotifyOwnershipChange(owners);
    }

    public void InitWorkHours(MapPlan.WorkHoursInit init)
    {
        if (scr_System_Serializer.current.GetByNameOrID_COM(init.comID) == null) return;
        List<Character_Trainable> clist = this.ManagedChara.FindAll(x => x.BaseID == init.charaBaseID);
        if (clist == null || clist.Count < 1) return;

        foreach (Character_Trainable c in clist)
        {
            if (!ManagedRefs.Contains(c.RefID)) continue;

            for (int i = init.startHour; i <= init.endHour; i++)
            {
                charaSchedules[c.RefID].Get(i).Set(init.comID);
            }

            List<string> s = new List<string>();
            c.FactionManager.UpdateSchedule(ref s);
            //c.FactionManager.ValidateSchedule(ref s);
        }
    }

    /// <summary>
    /// This method should only be called by Character.FactionManager.SetSchedule
    /// </summary>
    /// <param name="c"></param>
    /// <param name="hour"></param>
    /// <param name="targetCOM"></param>
    public void SetWorkHour(Character_Trainable c, int hour, COM targetCOM = null)
    {
        if (!charaSchedules.ContainsKey(c.RefID)) return; // Debug.LogError($"Setting work for {c.FirstName} but target not registerd");
        else charaSchedules[c.RefID].Get(hour).Set(targetCOM == null ? "" : targetCOM.ID);
    }

    /// <summary>
    /// Toggles the customOverride "Sandbox" flag for a single hour - see HourlySchedule.Sandbox and
    /// Manageable.HasCustomOverride. This method should only be called by Character_Factions.SetScheduleSandbox.
    /// </summary>
    public void SetWorkHourSandbox(Character_Trainable c, int hour, bool sandbox)
    {
        if (!charaSchedules.ContainsKey(c.RefID)) return;
        charaSchedules[c.RefID].Get(hour).Sandbox = sandbox;
    }
    /// <summary>
    /// This method should only be called by Character.FactionManager.SetSchedule
    /// </summary>
    /// <param name="c"></param>
    /// <param name="hour"></param>
    /// <param name="jobPostID"></param>
    /// <param name="commands"></param>
    public void SetWorkHour(Character_Trainable c, int hour, string jobPostID, List<string> commands)
    {
        if (!charaSchedules.ContainsKey(c.RefID)) Debug.LogError($"Setting work for {c.FirstName} but target not registerd");
        else if (this.JobPostsPresets.Find(x => x.jobPostID == jobPostID) == null) Debug.LogError($"faction {this.ID} does not contain job preset {jobPostID}");
        else charaSchedules[c.RefID].Get(hour).Set(jobPostID, commands);
    }


    /// <summary>
    /// Can also be used to change guest status
    /// </summary>
    /// <param name="c"></param>
    /// <param name="guestStatus"></param>
    public void AddToFaction(Character_Trainable c, MemberType guestStatus, bool sendEvent = true)
    {
        // a parent MemberType is never held: joining as it joins as its first child, or spreads over its posts (targetHolders)
        guestStatus = PickSpreadPost(guestStatus, c);
        // once the player has a foothold in a faction, its world-map door should no longer stay hidden
        if (c.RefID == 0) hiddenOnWorldMap = false;

        bool isNewMember = !charaGuestStatus.ContainsKey(c.RefID);
        bool wasForbidWorkType = !isNewMember && FactionUtility.GetMemberType(charaGuestStatus[c.RefID])?.initiallyForbidWork == true;
        bool statusChanged = isNewMember || charaGuestStatus[c.RefID] != guestStatus.ID;
        // a new imprisonment = entering a prisoner type from a non-prisoner one (Docs/Prison/Plan_PrisonRework.md §5.2)
        bool wasPrisoner = !isNewMember && FactionUtility.GetMemberType(charaGuestStatus[c.RefID])?.isPrisoner == true;

        //c.AddToFaction(this);
        if (!charaGuestStatus.ContainsKey(c.RefID)) charaGuestStatus.Add(c.RefID, guestStatus.ID);
        else charaGuestStatus[c.RefID] = guestStatus.ID;

        // seed on entering a forbid-work status, clear on leaving it; re-adding with the same kind of
        // status leaves any SetAllowWork change untouched
        if (forbidWorkRefs == null) forbidWorkRefs = new HashSet<int>();
        if (guestStatus.initiallyForbidWork && !wasForbidWorkType) forbidWorkRefs.Add(c.RefID);
        else if (!guestStatus.initiallyForbidWork) forbidWorkRefs.Remove(c.RefID);

        if (!ManagedRefs.Contains(c.RefID)) charaSchedules.Add(c.RefID, new Job_Schedule());
        managedChara = null;
        _managerRefs = null;

        if (statusChanged) NotifyBedPreferenceChanged(c.RefID);
        if (isNewMember) InitializeRelationshipsWithFaction(c);
        // the membertype becomes a wardrobe key an outfit can be set for
        c.Wardrobe?.RegisterMemberType(this, guestStatus);

        if (sendEvent && guestStatus.isPrisoner && !wasPrisoner) FactionUtility.SendImprisonEvent(this, c);
        // only prisoners hold cells; a real status now replaces one the lock added (Manageable_Prison)
        if (!guestStatus.isPrisoner) ReleaseCell(c.RefID);
        KeepLockAddedMember(c.RefID);
        // set manager roles
        NotifyFactionMemberChange();
        // joining / a new MemberType (e.g. promoted to manager): the remote contacts this faction gives
        if (statusChanged) RemoteCommunicationUtility.GrantFactionContacts(this, c);
        // a member / MemberType change: the visits held here re-validate (an offered type or house activity may be gone)
        RecreationUtility.RevalidateVenueActivities(this);
        RecreationUtility.RevalidateOrganizationActivities(this);
    }

    /// <summary>
    /// Seeds relationships between a newly-joined faction member and every other current member, so
    /// factionmates already know of each other instead of waiting for the lazy meet-in-room path
    /// (RelationshipManager.FindRelationshipWith) to create the relationship the first time they happen
    /// to share a room. Called from both sides of each pair because MakeRelationshipWith only
    /// auto-propagates to the other party when an authored Template.initialRelationship preset matches;
    /// without one, only the caller's own side gets an entry.
    /// </summary>
    void InitializeRelationshipsWithFaction(Character_Trainable c)
    {
        if (c == null || c.RefID < 0 || c.Relationships == null) return;
        foreach (var other in ManagedChara)
        {
            if (other == null || other.RefID == c.RefID || other.Relationships == null) continue;
            c.Relationships.FindRelationshipWith(other);
            other.Relationships.FindRelationshipWith(c);
        }
    }

    public void RemoveFromFaction(Character_Trainable c)
    {
        if (c == null)
        {
            Debug.LogError("Error RemoveFromFaction null");
            return;
        }
        // read before anything is removed: the leaving MemberType's leaveHandler is told afterwards (OnMemberLeft)
        var leftType = GetMemberType(c);
        var leaveHandler = leftType?.leaveHandler;
        string leftStanding = leaveHandler != null ? GetCharaSocialStandingName(c) : "";
        var departedLinked = new List<KeyValuePair<Character_Trainable, string>>();

        if (charaSchedules != null) charaSchedules.Remove(c.RefID);
        else Debug.LogError($"charaSchedules null when RemoveFromFaction {c.FirstName}");
        if (charaGuestStatus != null) charaGuestStatus.Remove(c.RefID);
        else Debug.LogError($"charaGuestStatus null when RemoveFromFaction {c.FirstName}");
        forbidWorkRefs?.Remove(c.RefID);
        preferredBedTypeOverrides?.Remove(c.RefID);
        ReleaseCell(c.RefID);
        lockOverrides?.Remove(c.RefID);

        // drop c's own links (c is leaving), and the links other members hold to c. A member whose link to c was held as
        // MemberType T leaves too only if they hold no other link as T AND still hold T here (e.g. a discharged patient's
        // visitor who visits nobody else - but not one who has since become a patient). They leave through their own
        // Character_Factions so their home/work lists stay consistent; links are updated first so the resulting
        // RemoveFromFaction calls find nothing linked to c
        var linkSets = MemberLinkSets;
        linkSets.Remove(c.RefID);
        var unlinkedRefs = new List<int>();
        foreach (var kvp in linkSets)
        {
            var droppedTypes = kvp.Value.FindAll(x => x.targetRef == c.RefID).ConvertAll(x => x.memberTypeID);
            if (droppedTypes.Count == 0) continue;
            kvp.Value.RemoveAll(x => x.targetRef == c.RefID);
            var currentType = GetMemberType(kvp.Key)?.ID;
            if (droppedTypes.Contains(currentType) && !kvp.Value.Exists(x => x.memberTypeID == currentType)) unlinkedRefs.Add(kvp.Key);
        }
        var emptyLinks = new List<int>();
        foreach (var entry in linkSets) if (entry.Value.Count == 0) emptyLinks.Add(entry.Key);
        for (int i = 0; i < emptyLinks.Count; i++) linkSets.Remove(emptyLinks[i]);
        foreach (var linkedRef in unlinkedRefs)
        {
            var linked = scr_System_CampaignManager.current.FindInstanceByID(linkedRef);
            if (linked == null) continue;
            string linkedStanding = leaveHandler != null ? GetCharaSocialStandingName(linked) : "";
            if (linked.FactionManager.WorkFactions.Contains(this)) linked.FactionManager.RemoveWorkFaction(this.ID);
            else if (linked.FactionManager.Faction_Home_Temporary == this) linked.FactionManager.SetTempHomeFaction("", null);
            else if (linked.FactionManager.RecreationFactions.Contains(this)) linked.FactionManager.RemoveRecreationFaction(this.ID);
            if (!isManagedChara(linked.RefID)) departedLinked.Add(new KeyValuePair<Character_Trainable, string>(linked, linkedStanding));
        }
        managedChara = null;
        _managerRefs = null;

        foreach (var i in managedRoomRefs)
        {
            bool removed = false;
            for (int j = i.Value.Count - 1; j >= 0; j--)
                if (i.Value[j] == c.RefID) { i.Value.RemoveAt(j); removed = true; }
            if (!removed) continue;
            managedRoomOwnersRefs = null;
            scr_System_CampaignManager.current.Map.GetRoomByRef(i.Key)?.NotifyOwnershipChange(i.Value);
        }
        managedRoomOwnersRefs = null;
        var newlist = new List<Manageable_Party>(SubFactions);
        foreach (var i in newlist)
        {
            i.RemoveFromFaction(c);

        }

        NotifyFactionMemberChange();
        leaveHandler?.OnMemberLeft(this, c, leftStanding, departedLinked);
        // a member left: the visits held here re-validate (an offered type or house activity may be gone)
        RecreationUtility.RevalidateVenueActivities(this);
        RecreationUtility.RevalidateOrganizationActivities(this);
    }

    public void RemoveSubfaction(Manageable_Party p)
    {
        this.SubFactions.Remove(p);
        Debug.Log($"Destroy {this.FactionDisplayName} subfaction {p.FactionDisplayName}");
    }

    // one manageable instance have one manager
    // one manageable instance have multiple managed chara
    // multiple managed preset
    // one manageable instance have multiple guests

    // what can a manager do.
    // manage listed rooms (room content, room users)
    // have a list of character that manager can set schedule ?
    // house manager decide eat(when/what), sleep(when/what), recreation (when/what)
    // house manager job : cleaning, maintenance, food, finance and resources balance sheet
    // workplace manager decide work (when/what), rest (when, what decided by , what work, can ask ppl to follow
    // workplace manager job: same as house manager.

    ///// CHARACTER
    // chara only have one schedule.
    // different schedule has different manager handling job dispatch
    // at home and at home hour, home job manager takes over
    // work hour at workplace, work manager takes over

    // make a simplified version for now
    // one manager manages everything (player)
    // list availablejobs, and assign to chara for any amount of hours

    // assign preset jobpost to chara (preset work hour length)

    // how do i solve work hours conflict ?
    // if it's outside job, then outside have hardcoded job hours, let player fit in free schedule.
    // if it's player custom job, when applying for job, ask for chara to agree or not. if agree, then adjust chara schedule.

    // how to decide if chara agree ?
    // relationship + threat + 
    // player sensei always agree ?


    ///// ROOMS 
    // a room has a owner. owner can change decoration
    // a room has multiple key holders (users), and multiple guests (registered by the user)
    // if guest is in party with a user when he enters, or if he knocks and agreed, then he is added to guests. he is no longer guest when he leaves.
    // if the room has owner, then : 
    // users and guests can legally use anything in the room for the owner
    // any non user and non guest usinga nything is illegal for the owner
    // if no owner then no one cares

    ///// House
    // a house (floor) has multiple rooms, they all have same owner. individual rooms might have different users.
    // 

    ///// Organization



    public List<string> printDebugInfo_RoomOwners()
    {
        List<string> list = new List<string>();

        foreach (Room_Instance ri in ManagedRooms.Values)
        {
            if (!ri.isRoomPrivate) continue;

            string s = "Room: " + ri.DisplayName + "\nisPrivate[" + ri.isRoomPrivate + "]";

            if (ri.isRoomPrivate)
            {
                List<string> ownerNames = new List<string>();
                if (managedRoomRefs.ContainsKey(ri.RefID))
                {
                    foreach (var refID in managedRoomRefs[ri.RefID]) ownerNames.Add(scr_System_CampaignManager.current.FindInstanceByID(refID).FirstName);
                }

                // print owner
                s += " owners[" + String.Join(",", ownerNames) + "]";
            }

            list.Add(s);
        }

        return list;
    }


    //[JsonProperty] protected Dictionary<int, List<int>> roomOwnerships;

    /// <summary>
    /// 1st key roomRefID, 2nd key charaRefID;
    /// </summary>
    [JsonProperty] protected Dictionary<int, List<int>> managedRoomRefs = null;
    protected Dictionary<int, List<int>> managedRoomOwnersRefs = null;
    private Dictionary<int, Room_Instance> roomRefsCache = null;

    [JsonIgnore] public Dictionary<int, List<int>> OwnedRoomByChara
    {
        get
        {
            if (managedRoomOwnersRefs == null)
            {
                managedRoomOwnersRefs = new Dictionary<int, List<int>>();
                foreach(var entry in managedRoomRefs)
                {
                    foreach(var refid in entry.Value)
                    {
                        if (!managedRoomOwnersRefs.ContainsKey(refid)) managedRoomOwnersRefs.Add(refid, new List<int>());
                        managedRoomOwnersRefs[refid].Add(entry.Key);
                    }
                }
            }
            return managedRoomOwnersRefs;
        }
    }

    [JsonIgnore] public Dictionary<int, Room_Instance> ManagedRooms
    {
        get
        {
            if (roomRefsCache == null)
            {
                roomRefsCache = new Dictionary<int, Room_Instance>();
                foreach (var i in managedRoomRefs.Keys) roomRefsCache.Add(i, scr_System_CampaignManager.current.Map.GetRoomByRef(i));
            }
            return roomRefsCache;
        }
    }

    [JsonIgnore] public List<Floor_Instance> ManagedFloors
    {
        get
        {
            var list = new List<Floor_Instance>();
            // floorless standalone rooms (e.g. Manageable_WorkerPool's pool room) have no parentFloor - skip them
            foreach(var room in ManagedRooms.Values)
            {
                if (room == null || room.isStandalone || room.parentFloor == null)
                {
                    //Debug.LogError("ManagedFloors: faction [" + ID + "] manages " + (room == null ? "a null room" : "room [" + room.RefID + "] with no parentFloor") + ", skipping");
                    continue;
                }
                if (!list.Contains(room.parentFloor)) list.Add(room.parentFloor);
            }
            return list;
        }
    }

    /// <summary>
    /// This faction's own MapPlan template's isRentingFloor default - used when a subfaction (created via
    /// a room's subfactionOwnerOverwrite redirect, see AddToFaction(Room_Instance,...)) needs to determine
    /// its own owning/renting status independently of whatever the host faction that redirected to it was
    /// instantiated with.
    /// </summary>
    protected bool GetTemplateIsRentingFloor()
    {
        if (string.IsNullOrEmpty(mapPlanID)) return false;
        var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        return plan != null && plan.isRentingFloor;
    }

    /// <summary>This faction's own MapPlan template's landlordFactionID - see GetTemplateIsRentingFloor
    /// for why this reads the occupying faction's own template rather than any caller-passed value.</summary>
    protected string GetTemplateLandlordFactionID()
    {
        if (string.IsNullOrEmpty(mapPlanID)) return "";
        var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        return plan != null ? plan.landlordFactionID : "";
    }

    /// <summary>
    /// This faction's own MapPlan template's rent payment-outcome event override, for when THIS faction is
    /// acting as a concrete landlord (called on the landlord's Manageable, not the tenant's) - see
    /// Obligation_Rent.HandlePaymentEvent. Public (unlike GetTemplateIsRentingFloor/
    /// GetTemplateLandlordFactionID) since it's read cross-faction, from the tenant's obligation.
    /// </summary>
    public string GetTemplateRentEventID(bool success)
    {
        if (string.IsNullOrEmpty(mapPlanID)) return "";
        var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        if (plan == null) return "";
        return success ? plan.onRentPaidEventID : plan.onRentFailedEventID;
    }

    /// <summary>
    /// World-level fallback rent payment-outcome event for THIS faction (called on the tenant's
    /// Manageable) - resolves which world this faction is actually in via ResolveWorldID (the same
    /// room->floor->faction->world tracing canvas_RoomDisplay uses for world-map navigation), then walks
    /// that world's own parentWorldID chain looking for the first non-empty value, so e.g. an ErAV-
    /// specific world left unset can fall back to a broader shared parent world (JP World). Queried on
    /// demand rather than baked into WorldPlan's own inheritance-merge cache
    /// (Index_MapPlan.ResolveWorldPlanInheritance), since this is a narrow, single-consumer need rather
    /// than something every WorldPlan consumer needs merged in.
    /// </summary>
    public string GetWorldFallbackRentEventID(bool success)
    {
        var currentID = ResolveWorldID(this, null);
        var visited = new HashSet<string>();
        while (!string.IsNullOrEmpty(currentID) && visited.Add(currentID))
        {
            var world = scr_System_Serializer.current.MasterList.MapPlans.GetByID_WorldPlan(currentID);
            if (world == null) break;
            string eventID = success ? world.onRentPaidEventID : world.onRentFailedEventID;
            if (!string.IsNullOrEmpty(eventID)) return eventID;
            currentID = world.parentWorldID;
        }
        return "";
    }

    /// <summary>
    /// This will also check if PO is internally valid (recipe item requirement exist)
    /// </summary>
    /// <param name="jobKeyword"></param>
    /// <returns></returns>
    public bool ExistOngoingProductionOrder(string jobKeyword)
    {
        // cleaning is always valid
        if (jobKeyword == "production_cleaning") return true;
        foreach (var order in ProductionOrders) if (order.Recipe.jobKeyword.Contains(jobKeyword) && order.Count > 0 && order.isRequirementValid) return true;

        return false;
    }

    protected void RefreshRoomJobs(Room_Instance ri)
    {
        //        if (ri.isRoomPrivate) return;
        foreach (var j in ri.Jobs)
        {
            if (!(j is Job_Furniture)) continue;

            //if (!(kvp.Value as Job_Furniture).hasProductionJob) NonProductionJobs.Add(kvp.Value as Job_Furniture);
            foreach (var com in j.allusableCOMs) AddJobPost(com, j as Job_Furniture);
        }
    }



    public void NotifyFurnitureChange(Room_Instance room)
    {
        DropStaleCells(room);
        RefreshRoomJobs(room);
        facilitySerial++;
        RecreationUtility.NotifyVenueActivitiesChanged(this);
    }

    /// <summary>
    /// Bumped on every furniture change in this faction's rooms (NotifyFurnitureChange - added, packed, moved). The visits
    /// planned here re-validate right after (RecreationUtility.RevalidateVenueActivities - a solo one compares it, FacilityLostFor).
    /// </summary>
    [JsonProperty] public int facilitySerial = 0;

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

    public void RemoveJobPost(Job_Furniture job)
    {
        foreach (var com in job.allusableCOMs)
        {
            if (nonjobPosts.TryGetValue(com, out var nlist)) nlist.RemoveAll(x => x.RefID == job.RefID);
            if (jobPosts.TryGetValue(com, out var jlist)) jlist.RemoveAll(x => x.RefID == job.RefID);
        }
    }

    //List<Job_Furniture> NonProductionJobs;
    Dictionary<COM, List<Job_Furniture>> nonjobPosts = new Dictionary<COM, List<Job_Furniture>>();
    Dictionary<COM, List<Job_Furniture>> jobPosts = new Dictionary<COM, List<Job_Furniture>>();



    [JsonIgnore] public List<COM> JobPosts { get { return jobPosts.Keys.ToList(); } }
    [JsonIgnore] public List<COM> NonJobPosts { get { return nonjobPosts.Keys.ToList(); } }
    public string printDebugInfo_Jobs()
    {
        List<string> s = new List<string>();

        if (jobPosts == null)
        {
            Debug.LogError("jobposts null");
        }
        foreach (var jobCOM in jobPosts.Keys)
        {
            /*
            string s2 = "";
            // com is main
            int assignedWorkLoad = 0;
            int requiredWorkLoad = 0;
            int ordersWorkLoad = 0;
            int maintenanceWorkLoad = 0;
            foreach (var schedule in this.charaSchedules.Values) assignedWorkLoad += schedule.GetWorkHoursWithCOM(jobCOM.ID);

            foreach (var order in ProductionOrdersDaily) if (jobCOM.comTags.Contains(order.Recipe.jobKeyword)) requiredWorkLoad += (int)(Math.Ceiling(((float)order.ExpectedWorkload) / jobCOM.TimeScale) * jobCOM.TimeScale);
            foreach (var order in ProductionOrders) if (jobCOM.comTags.Contains(order.Recipe.jobKeyword)) ordersWorkLoad += order.ExpectedWorkload;
            if (jobCOM.ID.Contains("_maintain")) foreach (var job in jobPosts[jobCOM]) if (job.isCOMValid(jobCOM)) maintenanceWorkLoad += jobCOM.TimeScale;

            s2 += "[" + jobCOM.displayName + "]";
            s2 += " [" + jobPosts[jobCOM].Count + "] instances";
            s2 += "\nassigned hours[" + (int)Math.Ceiling(assignedWorkLoad / 60f) + "]";

            if (requiredWorkLoad > 0) s2 += "\ndaily order requires[" + (int)Math.Ceiling(requiredWorkLoad / 60f) + "]hours";
            if (ordersWorkLoad > 0) s2 += "\nproduction orders requires[" + (int)Math.Ceiling(ordersWorkLoad / 60f) + "]hours";
            if (maintenanceWorkLoad > 0) s2 += "\ndaily maintenance requires max [" + (int)Math.Ceiling(maintenanceWorkLoad / 60f) + "]hours";
            if (assignedWorkLoad < requiredWorkLoad) s2 += "\nAlert!!! assigned hours insufficient for daily orders!";
            */
            string s2 = "";
            s2 += jobInfo.Replace("$comName$", jobCOM.DisplayName()).Replace("$count$", jobPosts[jobCOM].Count.ToString());
            s2 += "\n" + GetJobCOMAlertInfo(jobCOM);
            s.Add(s2);
        }

        return String.Join("\n\n", s);
    }


    public string printDebugInfo_Orders()
    {
        /*
          if (!resourceSheet.ContainsKey(itm)) resourceSheet.Add(itm, 0);
                resourceSheet[itm] += order.Recipe.outputAmount * order.Count;
         
         */

        Dictionary<string, int> resourceSheet = new Dictionary<string, int>();

        //foreach (var jobCOM in jobPosts.Keys)
        //{

        foreach (var order in ProductionOrders)
        {
            if (!resourceSheet.ContainsKey(order.Recipe.outputItemBaseID)) resourceSheet.Add(order.Recipe.outputItemBaseID, 0);
            resourceSheet[order.Recipe.outputItemBaseID] += order.Recipe.outputAmount * order.Count;
        }
        //}

        List<string> s = new List<string>();
        foreach (KeyValuePair<string, int> kvp in resourceSheet) s.Add(scr_System_Serializer.current.GetByNameOrID_Item_Base(kvp.Key).DisplayName + kvp.Value.ToString("+0;-#"));

        return String.Join("\n", s);
    }



    [JsonIgnore] public Dictionary<string, int> productionWarnings = new Dictionary<string, int>();
    [JsonIgnore] public Dictionary<string, int> resourceWarnings = new Dictionary<string, int>();

    public List<ExpeditionInstance> GetAllValidExpeditions()
    {
        var list = new List<ExpeditionInstance>();
        bool matchKeyword = this.explorationKeywords.Count > 0;
        foreach(var exp in Expeditions.ExpeditionEntry.list)
        {
            if (!exp.isUnique) continue;
            if (!exp.canExplore) continue;
#if UNITY_EDITOR
            // always valid
#else


            if (matchKeyword)
            {
                if (exp.keywords.Count < 1) continue;

                if (!Utility.ListContainsStrict(this.explorationKeywords, exp.keywords)) continue;

            }
            else continue;
#endif
            var expinstance = scr_System_CampaignManager.current.CreateExpedition(exp.ExpeditionID);
            if (expinstance != null) list.Add(expinstance);
        }
        return list;
    }

    /// <summary>
    /// This refresh internal warning messages. Only required when message is required...
    /// </summary>
    public void RefreshProductionAlertMSG()
    {
        productionWarnings.Clear();
        resourceWarnings.Clear();

        AddJobCOMAlertInfo(ref productionWarnings);
        AddResourceProjection(resourceWarnings);
        foreach (var partner in inventoryPartners) partner.AddResourceProjection(resourceWarnings);
    }

    void AddResourceProjection(Dictionary<string, int> resourceWarnings)
    {
        Inventory.AddContentToDict(ref resourceWarnings);

        foreach (var order in ProductionOrders)
        {   // all resource input output for production orders
            var outputID = order.Recipe.outputItemBaseID;
            if (!resourceWarnings.ContainsKey(outputID)) resourceWarnings.Add(outputID, 0);
            resourceWarnings[outputID] += order.Recipe.outputAmount * order.Count;

            foreach(var req in order.Recipe.itemRequirements)
            {
                if (!resourceWarnings.ContainsKey(req.itemID)) resourceWarnings.Add(req.itemID, 0);
                resourceWarnings[req.itemID] -= req.itemCount * order.Count;
            }
        }

        foreach(var order in TradeOrders)
        {
            if (inventoryPartners.Length == 0 || !SharesInventoryWith(order.TargetFaction)) order.AddDictionaryRecords(ref resourceWarnings);
        }
    }


    string jobInfo, jobAssigned, jobReqByOrder, jobReqByMaintenance, jobAlert;

    public void GetResourceAlertInfo()
    {

    }

    public void AddJobCOMAlertInfo(ref Dictionary<string, int> dict)
    {
        // com is main
       // int assignedWorkLoad = 0;
        //int requiredWorkLoad = 0;
       // int ordersWorkLoad = 0;
       // int maintenanceWorkLoad = 0;

        foreach (var schedule in this.charaSchedules.Values) schedule.AddDictionary(ref dict);// assignedWorkLoad += schedule.GetWorkHoursWithCOM(jobCOM.ID);
        //assignedWorkLoad = (int)Math.Ceiling(assignedWorkLoad / 60f);

        foreach (var order in ProductionOrders)
        {
            if (!dict.ContainsKey(order.Recipe.jobKeyword)) dict.Add(order.Recipe.jobKeyword, 0);
            dict[order.Recipe.jobKeyword] -= order.ExpectedWorkload;
        }


        //if (jobCOM.ID.Contains("_maintain")) foreach (var job in jobPosts[jobCOM]) if (job.isCOMValid(jobCOM)) maintenanceWorkLoad += jobCOM.TimeScale;
        foreach(var kvp in jobPosts)
        {
            var jobCOM = kvp.Key;
            if (jobCOM.ID.Contains("_maintain")) continue;
            foreach(var job in kvp.Value) 
            {    
                if (job.isCOMValid(jobCOM))
                {
                    foreach(var tag in jobCOM.comTags)
                    {
                        if (!dict.ContainsKey(tag)) dict.Add(tag, 0);
                        dict[tag] -= jobCOM.TimeScale;
                    }
                    
                } }
        }

        //maintenanceWorkLoad = (int)Math.Ceiling(maintenanceWorkLoad / 60f);

        //if (requiredWorkLoad > 0) s2.Add(jobReqByOrder.Replace("$hours$", ((int)Math.Ceiling(requiredWorkLoad / 60f)).ToString()));
        //if (ordersWorkLoad > 0) s2.Add(jobReqByOrder.Replace("$hours$", ((int)Math.Ceiling(ordersWorkLoad / 60f)).ToString()));
        //if (maintenanceWorkLoad > 0) s2.Add(jobReqByMaintenance.Replace("$hours$", ((int)Math.Ceiling(maintenanceWorkLoad / 60f)).ToString()));
        //if (assignedWorkLoad < requiredWorkLoad) s2.Add(jobAlert + separator);
    }

    public string GetJobCOMAlertInfo(COM jobCOM, bool fullInfo = false, string separator = "\n")
    {
        List<string> s2 = new List<string>();
        // com is main
        int assignedWorkLoad = 0;
        int requiredWorkLoad = 0;
        int ordersWorkLoad = 0;
        int maintenanceWorkLoad = 0;
        foreach (var assignment in this.charaSchedules)
        {
            var chara = scr_System_CampaignManager.current.FindInstanceByID(assignment.Key);
            for(int i = 0; i < 24; i++)
            {
                if (!IsOnShift(chara, i)) continue;
                if (assignment.Value.HasWorkHoursWithCOM(i, jobCOM.ID)) assignedWorkLoad += 60;
            }
        }

        foreach (var order in ProductionOrders) if (jobCOM.comTags.Contains(order.Recipe.jobKeyword)) ordersWorkLoad += order.ExpectedWorkload;

        if (jobCOM.ID.Contains("_maintain")) foreach (var job in jobPosts[jobCOM]) if (job.isCOMValid(jobCOM)) maintenanceWorkLoad += jobCOM.TimeScale;

        if (fullInfo)
        {
            s2.Add(jobAssigned.Replace("$hours$", ((int)Math.Ceiling(assignedWorkLoad / 60f)).ToString()));
        }

        if (requiredWorkLoad > 0) s2.Add(jobReqByOrder.Replace("$hours$", ((int)Math.Ceiling(requiredWorkLoad / 60f)).ToString())) ;
        if (ordersWorkLoad > 0) s2.Add( jobReqByOrder.Replace("$hours$", ((int)Math.Ceiling(ordersWorkLoad / 60f)).ToString()) );
        if (maintenanceWorkLoad > 0) s2.Add( jobReqByMaintenance.Replace("$hours$", ((int)Math.Ceiling(maintenanceWorkLoad / 60f)).ToString()) );
        if (assignedWorkLoad < requiredWorkLoad) s2 .Add(jobAlert + separator);

        return String.Join(separator, s2);
    }


    public void InitializeJobSchedule(Character_Trainable c, int startHour, int endHour, string jobCOM)
    {
        foreach (KeyValuePair<int, Job_Schedule> kvp in charaSchedules)
        {
            if (c.RefID == kvp.Key)
            {
                for (int i = startHour; i <= endHour; i++)
                {
                    kvp.Value.Get(i).Set(jobCOM);
                }
            }
        }
    }
    [JsonIgnore]
    public virtual Manageable FactionOwnerRoot
    {
        get
        {
            return this;
        }
    }
    [JsonIgnore] public virtual List<Manageable> ConnectedFactions
    {
        get
        {
            return scr_System_CampaignManager.current.Map.GetConnectedFactions(this.ID);
        }
    }

    /// <summary>
    /// Commercial pact links (management UI: bulk trading relationships only). Populated independently of
    /// ConnectedFactions and does NOT grant connectivity on its own - see Map_Instance.commercialPactGraphs.
    /// </summary>
    [JsonIgnore] public List<Manageable> CommercialPactFactions
    {
        get
        {
            return scr_System_CampaignManager.current.Map.GetCommercialPactFactions(this.ID);
        }
    }

    /// <summary>
    /// Factions eligible for external job posting: commercial pact AND physically/world reachable -
    /// see Map_Instance.GetExternalJobFactions.
    /// </summary>
    [JsonIgnore] public List<Manageable> ExternalJobFactions
    {
        get
        {
            return scr_System_CampaignManager.current.Map.GetExternalJobFactions(this.ID);
        }
    }

    /// <summary>
    /// Factions eligible as trade partners: commercial pact OR physically/world reachable -
    /// see Map_Instance.GetTradePartnerFactions.
    /// </summary>
    [JsonIgnore] public List<Manageable> TradePartnerFactions
    {
        get
        {
            return scr_System_CampaignManager.current.Map.GetTradePartnerFactions(this.ID);
        }
    }

    /// <summary>
    /// WorldPlan.worldID values this faction is a member of (i.e. appears in that world's initializeFactions).
    /// Rebuilt from scratch in Map_Instance.BuildPath() - not persisted, not mutated directly.
    /// </summary>
    [JsonIgnore] public List<string> worldConnection = new List<string>();

    /// <summary>
    /// Other factions this one is directly door-connected to (Map_Instance.factionFloorDoorConnections),
    /// tracked on both sides. Used by the floor-list UI to merge a door-connected companion's floors into an
    /// already-drawn faction's block instead of giving it a separate one, and to resolve a world for factions
    /// (like an on-demand-instantiated annex) with no worldConnection of their own. Rebuilt from scratch in
    /// Map_Instance.BuildPath() - not persisted, not mutated directly.
    /// </summary>
    [JsonIgnore] public List<Manageable> factionConnection = new List<Manageable>();

    /// <summary>
    /// Resolves the WorldPlan a faction belongs to via its cached worldConnection, falling back to
    /// whichever world a door-connected faction belongs to (searched recursively through
    /// factionConnection) for a faction with no world membership of its own - e.g. an on-demand-
    /// instantiated annex faction like ErAV_KiryuGumi_Filmstudio, door-connected to
    /// ErAV_KiryuGumi_Office but never listed in any WorldPlan.initializeFactions. Promoted here from
    /// canvas_RoomDisplay (world-map navigation), which now delegates to this instead of keeping its own
    /// copy - Obligation_Rent.HandlePaymentEvent needs the exact same "which world is this faction
    /// actually in" resolution for its world-level rent event fallback.
    /// </summary>
    public static string ResolveWorldID(Manageable faction, HashSet<Manageable> visited = null)
    {
        if (faction == null) return "";
        if (!string.IsNullOrEmpty(faction.worldID)) return faction.worldID;
        if (faction.worldConnection.Count > 0) return faction.worldConnection[0];
        visited = visited ?? new HashSet<Manageable>();
        if (visited.Contains(faction)) return "";
        visited.Add(faction);
        foreach (var connected in faction.factionConnection)
        {
            var found = ResolveWorldID(connected, visited);
            if (!string.IsNullOrEmpty(found)) return found;
        }
        return "";
    }


    public class Job_Schedule
    {
        [JsonProperty]
        protected HourlySchedule[] schedule = new HourlySchedule[24];

        /// <summary>
        /// Explicit per-character-per-faction switch for whether this character's own charaSchedules
        /// entries (as opposed to the shared workModule) should drive their schedule here - see
        /// Manageable.HasCustomOverride/GetUseCustomOverride/SetUseCustomOverride. Toggling this off
        /// and back on preserves whatever the player already set per hour; it only changes which
        /// source is currently being read, not the underlying data.
        /// </summary>
        public bool UseCustomOverride = false;

        public HourlySchedule Get(int hour)
        {
            if (hour < 0 || hour > 23)
            {
                Debug.LogError("error manageable getschedule out of bound, clamping");
                hour = Math.Clamp(hour, 0, 23);
            }
            if(schedule[hour] == null) schedule[hour] = new HourlySchedule();
            return schedule[hour];
        }

        public Job_Schedule(COM initializeJob = null, List<int> jobHours = null)
        {
            for (int i = 0; i < 24; i++) if (schedule[i] == null) schedule[i] = new HourlySchedule();

            if (initializeJob != null && jobHours != null && jobHours.Count > 0)
            {
                foreach (int hour in jobHours) schedule[hour].Set(initializeJob);
            }

        }

        public void CopyFrom(Job_Schedule target, int hour)
        {
            this.Get(hour).CopyFrom(target.Get(hour));
        }

        public bool HasWorkHoursWithCOM(int hour, string comID)
        {
        
            if (schedule[hour].comIDs.Contains(comID)) return true;
            else return false;
        }

        public bool HasWorkHoursWithCOM(string comID)
        {
            for (int i = 0; i < 24; i++) if (HasWorkHoursWithCOM(i, comID)) return true;
            return false;
        }

        public void Clear()
        {
            for (int i = 0; i < schedule.Length; i++)
            {
                schedule[i].Set("");
            }
        }

        public void AddDictionary(ref Dictionary<string, int> dict)
        {
            foreach(var i in schedule) {
                if (i.COMs != null && i.COMs.Count == 1) {
                    foreach(var tag in i.COMs[0].comTags)
                    {
                        if (!dict.ContainsKey(tag)) dict.Add(tag, 0);
                        dict[tag] += 60;
                    }
                        
            } }
        }
    }

    public class HourlySchedule
    {
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        [DefaultValue(true)]
        public bool AllowOverride = true;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        [DefaultValue("")]
        public string jobID = "";
        public List<string> comIDs = new List<string>();

        /// <summary>
        /// For MemberType.allowCustomOverride statuses: marks this hour as "sandboxed" (present at
        /// this faction) even without a specific command assigned. See TryFindScheduledJobNode_CustomOverride
        /// for how this combines with comIDs to decide whether to run a command or fall back to the
        /// status's own original behavior.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool Sandbox = false;

        public bool Equals(COM com)
        {
            if (this.jobID != "") return false;
            if (com == null && comIDs.Count > 0) return false;
            if (comIDs.Count != 1) return false;
            return comIDs.Contains(com.ID);
        }

        public HourlySchedule(){ }
        public HourlySchedule(string debugid) {
            this.jobID = debugid;
        }

        public void CopyFrom(HourlySchedule target)
        {
            this.jobID = target.jobID;
            this.comIDs.Clear();
            this.comIDs.AddRange(target.comIDs);
            this.Sandbox = target.Sandbox;
            cache_name = "";
            cache_com = null;
        }

        public void Set(COM com)
        {
            if (com == null)
            {
                this.comIDs = new List<string>();
                this.jobID = "";
            }
            else
            {
                this.comIDs = new List<string>() { com.ID };
                this.jobID = "";
            }
            this.cache_com = null;
            cache_name = "";
        }

        public void Set(string jobID, List<string> coms)
        {
            /*  this is executed on jobpost template creation
            coms.RemoveAll(x=>x.Length < 1);
            */
            if (coms.Count > 0)
            {
                this.comIDs = new List<string>(coms);
                this.jobID = jobID;
            }
            else
            {
                Set("");
            }
            this.cache_com = null;
            cache_name = "";
        }

        public void Set(string com)
        {
            if (com.Length < 1)
            {
                this.comIDs = new List<string>();
                this.jobID = "";
            }
            else
            {
                this.comIDs = new List<string>() { com };
                this.jobID = "";
            }
            this.cache_com = null;
            cache_name = "";
        }

        protected List<COM> cache_com = null;

        [JsonIgnore] public List<COM> COMs { get {
                if (cache_com == null)
                {
                    cache_com = new List<COM>();
                    foreach(var i in comIDs)
                    {
                        var v = scr_System_Serializer.current.GetByNameOrID_COM(i);
                        if (v != null && !cache_com.Contains(v)) cache_com.Add(v);
                    }
                }
                return cache_com; } }

        protected string cache_name = "";

        [JsonIgnore]
        public string Name { get
            {
                if(cache_name == "")
                {
                    if (this.jobID.Length > 0) cache_name = LocalizeDictionary.QueryThenParse(this.jobID);
                    else if (this.COMs.Count > 0)
                    {
                        var temp = new List<string>();
                        foreach (var i in COMs) temp.Add(i.DisplayName(0));
                        cache_name = String.Join(",", temp);
                    }
                }
                return cache_name;
            } }

        [JsonIgnore] public bool isActive { get { return this.comIDs.Count > 0 || this.Sandbox; } }

        [JsonIgnore]
        public COM getRandCOM
        {
            get
            {
                if (!isActive) return null;
                return Utility.GetRandomElement(COMs);//
            }
        }

    }

    public class TradeOrder
    {
        public ItemEntry Entry = null;
        public ItemEntry Cost = null;
        
        // a reversed order flips who pays Cost and who pays Entry: FactionOwner sends Entry to
        // TargetFaction (and receives Cost from it) instead of the normal receive-Entry/pay-Cost direction.
        public bool reversed = false;

        // Add Transfer creates a reversed, no-cost order. Paid purchases
        // between managed factions still use normal affordability checks.
        [JsonIgnore] public bool IsInternalTransfer => reversed && string.IsNullOrEmpty(Cost?.itemID)
            && FactionOwner != null && FactionOwner.SharesInventoryWith(TargetFaction);

        [JsonIgnore]
        public int Count
        {
            get
            {
                if (Entry == null) return count;
                if (orderType == ProductionOrderType.craftUntilCount)
                {
                    var stockHolder = reversed ? TargetFaction.Inventory : FactionOwner.Inventory;
                    var currentOwnCount = IsInternalTransfer ? stockHolder.GetLocalItemCount(Entry.itemID) : stockHolder.GetItemCount(Entry.itemID);

                    return Math.Max(0, (int)Math.Ceiling((decimal)(this.count - currentOwnCount) / Entry.itemCount));
                }
                else
                {
                    return count;
                }
            }
        }

        [JsonIgnore] public string Display
        {
            get
            {
                //var s = new Dictionary<string, int>();
                //AddDictionaryRecords(ref s);
                //var s2 = new List<string>();
                //foreach(var i in s) s2.Add(i.Key + i.Value.ToString("+0;-#"));
                return (reversed ? LocalizeDictionary.QueryThenParse("ui_management_production_Trade_Display_reverse") :
                    LocalizeDictionary.QueryThenParse("ui_management_production_Trade_Display_straight"))
                        .Replace("$name$", Entry.Print);
                //    Entry.Print + " -> " + Cost.Print : Cost.Print + " -> " + Entry.Print;
            }
        }

        ItemEntry _totalCostCache = null;
        int _totalCostCacheCount = -1;

        /// <summary>
        /// Same formatting as Cost.Print/Entry.Print, but scaled by CountABS - those cache a per-unit
        /// string that never reflects quantity (see ItemEntry.Print), so the order-total display needs
        /// its own getter that picks up count changes as the player adjusts the order via +/-. reversed
        /// flips which side pays which (see ProcessOrder), so the "cost" the player pays out of pocket
        /// is Entry when reversed, Cost otherwise. The backing ItemEntry is only rebuilt when CountABS
        /// actually changes (not on every read, since this is polled every button-validation pass) to
        /// avoid churning allocations.
        /// </summary>
        [JsonIgnore] public string PrintTotalCost
        {
            get
            {
                var source = reversed ? Entry : Cost;
                if (source == null || source.itemID == "" || CountABS == 0) return " - ";
                if (_totalCostCache == null || _totalCostCacheCount != CountABS)
                {
                    _totalCostCache = new ItemEntry(source.itemID, source.itemNameOverwrite, source.itemCount * CountABS, source.itemCountOverride);
                    _totalCostCacheCount = CountABS;
                }
                return _totalCostCache.Print;
            }
        }

        public void AddDictionaryRecords(ref Dictionary<string, int> s)
        {
            int sign = reversed ? -1 : 1;
            if (Entry.itemID != "")
            {
                if (!s.ContainsKey(Entry.itemID)) s.Add(Entry.itemID, 0);
                s[Entry.itemID] += sign * Entry.itemCount * count;
            }

            if (Cost.itemID != "")
            {
                if (!s.ContainsKey(Cost.itemID)) s.Add(Cost.itemID, 0);
                s[Cost.itemID] -= sign * Cost.itemCount * count;
            }
        }
        
        [JsonIgnore] public int CountABS { get { return count; } }
        [JsonProperty] protected int count;

        protected Manageable factionOwnerCache;
        [JsonIgnore] Manageable FactionOwner { 
            get { return factionOwnerCache; }
            set { this.factionOwnerCache = value; }
        }

        [JsonProperty] protected string targetFactionID = "";
        [JsonIgnore] public string TargetFactionID { get { return targetFactionID; } }
        protected Manageable targetFactionCache = null;
        [JsonIgnore] public Manageable TargetFaction
        {
            get
            {
                if (targetFactionCache == null) targetFactionCache = scr_System_CampaignManager.current.FindFactionByID(targetFactionID);
                return targetFactionCache;
            }
            set
            {
                this.targetFactionCache = value;
                this.targetFactionID = value.ID;
            }
        }


        [JsonIgnore] public Inventory targetInventory { get { return FactionOwner.Inventory; } }

        public void AddCount(int i, int? clampCeiling = null)
        {
            //this.count += i;
            if (clampCeiling != null && clampCeiling.Value > 0)
            {
                this.count = Math.Clamp(count + i, 0, clampCeiling.Value);
            }
            else
            {
                this.count = Math.Max(count + i, 0);
            }
        }

        public void SetCount(int i)
        {
            //this.count = i;
            this.count = Math.Max(i, 0);
        }
        public TradeOrder()
        {

        }

        public ProductionOrderType orderType = ProductionOrderType.craftCount;
        public TradeOrder(Manageable factionOwner, Manageable targetFaction, ItemEntry entries, ItemEntry costs, int count, ProductionOrderType orderType, bool reversed = false)
        {
            this.Entry = entries == null ? new ItemEntry() : entries;
            this.Cost = costs == null ? new ItemEntry() : costs;
            this.count = count;
            this.FactionOwner = factionOwner;
            this.TargetFaction = targetFaction;
            this.orderType = orderType;
            this.reversed = reversed;
        }

        public void ReEstablishParent(Manageable m)
        {
            this.FactionOwner = m;
        }

        public bool ProcessOrder(out string warning)
        {
            warning = "";
            if (TargetFaction == null) return false;

            if (FactionOwner == TargetFaction)
            {
                // Legacy data bug: some trade orders (e.g. ones added via the pre-fix "item ingest" flow
                // in scr_Menu_AddTrade.cs) had their targetFactionID wrongly registered as their own owner
                // faction. Such an order can never resolve correctly - falling through would just destroy
                // Cost into the Recycler and manufacture Entry from nothing, silently, forever - so flag
                // it as a failure instead so the player notices and deletes it. New trade orders can no
                // longer be created this way; this only guards against already-corrupted save data.
                warning = Utility.WrapTextColor(LocalizeDictionary.QueryThenParse("msg_trade_selfTargetError")
                    .Replace("$source$", FactionOwner.FactionDisplayName)
                    .Replace("$target$", TargetFaction.FactionDisplayName)
                    .Replace("$content$", Display), scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
                return false;
            }

            FactionInventory recycler = scr_System_CampaignManager.current.Recycler;
            FactionInventory ownerInv = FactionOwner.isPlayerFaction ? FactionOwner.Inventory : recycler;
            FactionInventory targetInv = TargetFaction.isPlayerFaction && TargetFaction != FactionOwner ? TargetFaction.Inventory : recycler;

            // "self" pays Cost and receives Entry; "target" receives Cost and pays Entry.
            // reversed swaps which faction plays which role.
            FactionInventory self = reversed ? targetInv : ownerInv;
            FactionInventory target = reversed ? ownerInv : targetInv;
            Manageable selfFaction = reversed ? TargetFaction : FactionOwner;
            Manageable otherFaction = reversed ? FactionOwner : TargetFaction;

            //if (self == target) return true;
            var cc = Count;
            bool local = IsInternalTransfer;
            if ((self == recycler || self.HasRequiredItems(Cost, cc, local)) && (target == recycler || target.HasRequiredItems(Entry, cc, local)))
            {
                if (Cost.itemID != "")
                {
                    var cost_count = Cost.itemCount * cc;
                    if (self == recycler) target.AddItem(WorldManager.Instantiate(Cost.itemID, Cost.itemCountOverride ? "" : Cost.itemNameOverwrite, cost_count));
                    else target.AddItem(local ? self.RemoveLocal(Cost.itemID, cost_count) : self.RemoveItem(Cost.itemID, cost_count));
                    if (self != recycler) selfFaction.DailyReport.AddTradeRecord(Cost.itemID, -cost_count);
                    if (target != recycler && target != self) otherFaction.DailyReport.AddTradeRecord(Cost.itemID, cost_count);
                }


                if (Entry.itemID != "")
                {
                    var entry_count = Entry.itemCount * cc;
                    if (target == recycler) self.AddItem(WorldManager.Instantiate(Entry.itemID, Entry.itemCountOverride ? "" : Entry.itemNameOverwrite, entry_count));
                    else self.AddItem(local ? target.RemoveLocal(Entry.itemID, entry_count) : target.RemoveItem(Entry.itemID, entry_count));
                    if (self != recycler) selfFaction.DailyReport.AddTradeRecord(Entry.itemID, entry_count);
                    if (target != recycler && target != self) otherFaction.DailyReport.AddTradeRecord(Entry.itemID, -entry_count);
                }

                if (this.orderType == ProductionOrderType.craftCount) this.AddCount(-cc);

                return true;
            }
            else
            {
                warning = Utility.WrapTextColor(LocalizeDictionary.QueryThenParse("msg_trade_orderFailure")
                    .Replace("$source$", FactionOwner.FactionDisplayName)
                    .Replace("$target$", TargetFaction.FactionDisplayName)
                    .Replace("$content$", Display), scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
                return false;
            }
        }

        [JsonIgnore] public string Tooltip
        { get
            {
                return this.Entry == null ? "" : this.Entry.Tooltip;
            } }
    }

    protected List<int> charaRegisteredForResourceConsumption = new List<int>();
    public void RegisterForResourceConsumption(int i)
    {
        if (!this.isPlayerFaction) return;
        if (!charaRegisteredForResourceConsumption.Contains(i))  charaRegisteredForResourceConsumption.Add(i);
    }

    public class ProductionOrder
    {
        [JsonIgnore] public ItemComponentTemplate_Craftable_Recipe Recipe { get {
                if (recipe_cache == null) recipe_cache = Masterlist_Items.Instance.GetRecipeByID(this.recipeID);         
            return recipe_cache; } }
        protected ItemComponentTemplate_Craftable_Recipe recipe_cache = null;
        [JsonProperty] protected string recipeID = "";

        [JsonIgnore]
        public int Count
        {
            get
            {
                if (orderType == ProductionOrderType.craftUntilCount)
                {
                    var currentOwnCount = FactionOwner.Inventory.GetItemCount(Recipe.outputItemBaseID);
                    return Math.Max(0, this.count - currentOwnCount);
                }
                else
                {
                    return count;
                }
            }
        }
        [JsonIgnore] public int CountABS { get { return count; } }
        [JsonProperty] protected int count;
        public int CurrentProgress = 0;

        [JsonIgnore] public bool isRequirementValid
        {
            get
            {
                if (Recipe == null || Recipe.itemRequirements == null) return true;
                else
                {
                    foreach(var req in Recipe.itemRequirements)
                    {
                        if (FactionOwner.Inventory.GetItemCount(req.itemID) < req.itemCount) return false;
                    }
                }
                return true;
            }
        }

        protected Manageable factionOwnerCache;
        [JsonIgnore] Manageable FactionOwner{get{
            return factionOwnerCache;
        }}
        [JsonIgnore] public Inventory targetInventory{get{return FactionOwner.Inventory;}}

        public void AddCount(int i)
        {
            this.count = Math.Max(count + i, 0);
            //this.count += i;
        }

        public void SetCount(int i)
        {
            //this.count = i;
            this.count = Math.Max(i, 0);
        }
        public ProductionOrder(){

        }

        public ProductionOrderType orderType = ProductionOrderType.craftCount;
        public ProductionOrder(Manageable factionOwner, ref ItemComponentTemplate_Craftable_Recipe recipe, ref FactionInventory inv, int count, ProductionOrderType orderType, int CurrentProgress = 0)
        {
            this.recipeID = recipe.RecipeUID;
            this.recipe_cache = recipe;
            this.count = count;
            this.factionOwnerCache = factionOwner;
            this.CurrentProgress = CurrentProgress;
            this.orderType = orderType;
        }

        /// <summary>
        /// return a list of itemBaseID string as item that gets crafted
        /// </summary>
        /// <param name="i"></param>
        /// <returns></returns>
        public void AddProgress(int i)
        {
            
            CurrentProgress += i;
            while (Count > 0 && CurrentProgress >= Recipe.workAmount)
            {
                if (!isRequirementValid) break;
                var deleteItems = new List<Item_Instance>();
                foreach (var req in Recipe.itemRequirements)
                {
                    deleteItems.AddRange(FactionOwner.Inventory.RemoveItem(req.itemID, req.itemCount));
                }
                scr_System_CampaignManager.current.Recycler.AddItem(deleteItems);

                if (orderType != ProductionOrderType.craftUntilCount) count--;
   
                CurrentProgress -= Recipe.workAmount;
                //Debug.LogError("ProductionOrder recipeNull["+(recipe == null)+"] targetInventoryNull["+(targetInventory == null)+"]");

                //Debug.Log("before instantiate");
                Item_Instance item = WorldManager.Instantiate(Recipe.outputItemBaseID,"", Recipe.outputAmount);
                //Debug.Log("before add");
                targetInventory.AddItem(item);

                if (item != null && FactionOwner != null && FactionOwner.isPlayerFaction)
                {
                    FactionOwner.DailyReport.AddCraftRecord(item.DisplayName, item.Count);
                    foreach(var del in deleteItems)
                    {
                        FactionOwner.DailyReport.AddCraftRecord(del.DisplayName, -del.Count);
                    }
                }
            }
        }

        [JsonIgnore] public Item_Base RecipeItem { get { return scr_System_Serializer.current.GetByNameOrID_Item_Base(Recipe.outputItemBaseID); } }

        [JsonIgnore] public int ExpectedWorkload
        {
            get
            {
                return (this.Recipe.workAmount * Count - CurrentProgress);
            }
        }

        public void ReEstablishParent(Manageable m)
        {
            this.factionOwnerCache = m;
        }

        //foreach(var e in scr_System_Serializer.current.CraftingRecipe) if (e.jobKeyword != "" && kvp.Key.comTags.Contains(e.jobKeyword)) recipes.Add(e.outputItemBaseID);
    }

    Dictionary<string, int> charaMaintenanceCostCache = null;



    public Dictionary<string, int> GetMaintenanceCost_Chara(bool registeredOnly = false)
    {
  
        if (charaMaintenanceCostCache == null || registeredOnly)
        {
            charaMaintenanceCostCache = new Dictionary<string, int>();

            foreach (var chara in ManagedChara)
            {
                if (registeredOnly && !charaRegisteredForResourceConsumption.Contains( chara.RefID))
                {
                    // only the home faction needs to explain an absence - a work faction with no active
                    // party for this chara never expected to register them, so silence is expected there
                    bool isHomeFaction = chara.FactionManager != null && chara.FactionManager.HomeFactions.Count > 0 && chara.FactionManager.HomeFactions[0].ID == this.ID;
                    if (isHomeFaction)
                    {
                        DailyReport.AddManageReport(LocalizeDictionary.QueryThenParse("ui_management_overview_daily_absent").Replace("$name$", chara.FirstName));
                    }
                    continue;
                }
                // verify that said chara is indeed using this faction as maintenance target
                if (chara.FactionManager == null)
                {
                    Debug.Log(chara.FirstName + " HAS EMPTY FactionManager ON GetMaintenanceCost_Chara");
                    continue;
                }
                else if (chara.FactionManager.DailyNeedResponsibleFaction?.ID != this.ID)
                {
                    // chara's daily need is not this faction's responsibility (wrong home / on another faction's party / party-locked)
                    continue;
                }
                if (registeredOnly) dailyNeedCoveredCharaIDs.Add(chara.RefID);

                var needs = chara.Stats.Needs;
                if (needs.Count < 1) continue;

                foreach (var n in needs)
                {
                    if (!charaMaintenanceCostCache.ContainsKey(n.consumeItemByTag)) charaMaintenanceCostCache.Add(n.consumeItemByTag, 0);
                    charaMaintenanceCostCache[n.consumeItemByTag] -= 1;

                }
            }
        }
        return charaMaintenanceCostCache;
        
    }

    public Dictionary<string, int> GetAvailableMaintenanceCost()
    {
        var own = GetMaintenanceCost_Chara();
        if (inventoryPartners.Length == 0) return own;
        var combined = new Dictionary<string, int>(own);
        foreach (var partner in inventoryPartners)
            foreach (var pair in partner.GetMaintenanceCost_Chara())
                combined[pair.Key] = (combined.TryGetValue(pair.Key, out var count) ? count : 0) + pair.Value;
        return combined;
    }

    [JsonIgnore] public Dictionary<string, List<int>> GetMaintenanceCost_Total
    {
        get
        {
            Dictionary<string, List<int>> total = new Dictionary<string, List<int>>();
            var costChara = GetAvailableMaintenanceCost();
            var costOrder = GetMaintenanceCost_Orders;
            var stock = Inventory.tracker;
            if (inventoryPartners.Length > 0)
            {
                var tags = new HashSet<string>(stock.Keys);
                tags.UnionWith(costChara.Keys);
                foreach (var partner in inventoryPartners)
                {
                    tags.UnionWith(partner.Inventory.tracker.Keys);
                    foreach (var pair in partner.GetMaintenanceCost_Orders)
                        costOrder[pair.Key] = (costOrder.TryGetValue(pair.Key, out var count) ? count : 0) + pair.Value;
                }
                stock = new Dictionary<string, int>();
                foreach (var tag in tags) stock[tag] = Inventory.GetItemCountByTag(tag);
            }
            foreach (KeyValuePair<string, int> kvp in stock)
            {
                var list = new List<int>();
                total.Add(kvp.Key, list);
                list.Add(kvp.Value);
                if (costChara.ContainsKey(kvp.Key)) list.Add(costChara[kvp.Key]);
                else list.Add(0);
                foreach (var key in costOrder.Keys) if (key.Tags.Contains(kvp.Key)) list.Add(costOrder[key]);
            }
            return total;
        }
    }



    List<Tuple<string, int>> DailyCharaMaintenance = new List<Tuple<string, int>>();
    /// <summary>
    /// RefIDs of the characters whose needs today's CheckDailyResourceConsumption actually consumed for
    /// (registered AND this faction's responsibility - filled by GetMaintenanceCost_Chara(true)). See
    /// WasDailyNeedCovered.
    /// </summary>
    HashSet<int> dailyNeedCoveredCharaIDs = new HashSet<int>();
    /// <summary>
    /// Only consumes token item for now
    /// </summary>
    /// <param name="debug"></param>
    /// <returns></returns>
    protected bool CheckDailyResourceConsumption(List<string> debug = null)
    {
        bool returnValue = true;
        Dictionary<string, int> consumedTokens = new Dictionary<string, int>();
        List<string> consumeMessage = new List<string>();
        DailyCharaMaintenance.Clear();
        dailyNeedCoveredCharaIDs.Clear();
        foreach (KeyValuePair<string, int> kvp in GetMaintenanceCost_Chara(true))
        {
            List<Item_Instance> extraConsume = new List<Item_Instance>();

            var itemConsume = Inventory.ConsumeDaily(kvp.Key, kvp.Value, consumedTokens, extraConsume, consumeMessage);
            DailyCharaMaintenance.Add(new Tuple<string, int>(kvp.Key, itemConsume));
            //GetMaintenanceCost_Chara[kvp.Key] = Inventory.TickTokenItem(kvp.Key, kvp.Value);

            if (itemConsume < 0)
            {
                returnValue = false;
                DailyReport.AddManageReport(LocalizeDictionary.QueryThenParse("ui_management_overview_daily_failure")
                        .Replace("$name$", LocalizeDictionary.QueryThenParse("tag_" + kvp.Key, LocalizeDictionary.QueryThenParse(kvp.Key))) ,true);
               // if (debug != null) debug.Add("insufficient resource " + kvp.Key);
            }
            if (extraConsume.Count > 0) scr_System_CampaignManager.current.Recycler.AddItem(extraConsume);

        }

        foreach (var i in consumedTokens)
        {
            consumeMessage.Add($"{i.Key} x{i.Value}");
        }

        string finalstr = LocalizeDictionary.QueryThenParse("ui_management_overview_dailyconsume")
            .Replace("$daily$", String.Join("\n", consumeMessage))
            .Replace("$production$", "none");

        if (consumeMessage.Count > 0) DailyReport.AddManageReport(finalstr);

        if (this.isPlayerManagedFaction && scr_System_CampaignManager.current != null)
        {
            List<string> shortParts = new List<string>();
            if (consumeMessage.Count > 0)
            {
                shortParts.Add(LocalizeDictionary.QueryThenParse("ui_management_daily_log_consumed")
                    .Replace("$items$", String.Join("、", consumeMessage)));
            }
            List<string> failedNeeds = new List<string>();
            for (int i = 0; i < DailyCharaMaintenance.Count; i++)
            {
                if (DailyCharaMaintenance[i].Item2 < 0)
                {
                    string needTag = DailyCharaMaintenance[i].Item1;
                    failedNeeds.Add(LocalizeDictionary.QueryThenParse("tag_" + needTag, LocalizeDictionary.QueryThenParse(needTag)));
                }
            }
            if (failedNeeds.Count > 0)
            {
                shortParts.Add(LocalizeDictionary.QueryThenParse("ui_management_daily_log_shortage")
                    .Replace("$needs$", String.Join("、", failedNeeds)));
            }
            if (shortParts.Count > 0)
            {
                string logLine = LocalizeDictionary.QueryThenParse("ui_management_daily_log_summary")
                    .Replace("$faction$", this.FactionDisplayName)
                    .Replace("$details$", String.Join(" | ", shortParts));
                var desc = new DescriptionCollector(logLine, VisibilityLevel.Global);
                scr_System_CampaignManager.current.AddLog(desc, scr_System_CampaignManager.current.Player, false);
            }
        }

        consumedTokens.Clear();

        charaRegisteredForResourceConsumption.Clear();

        DailyReport.AddManageReport($"");
        return returnValue;
    }

    /// <summary>
    /// Whether today's CheckDailyResourceConsumption consumed for this chara. False when e.g. its
    /// responsible faction changed between day update 0 registration and the update 2 check, or it was
    /// absent - DailyNeedConsumption skips such charas entirely (no debuff, no trust change).
    /// </summary>
    public bool WasDailyNeedCovered(int charaRefID)
    {
        return dailyNeedCoveredCharaIDs.Contains(charaRefID);
    }

    /// <summary>
    /// Used by individuals to see if current faction satisfied their need
    /// </summary>
    /// <param name="queryTag"></param>
    /// <returns></returns>
    public bool QueryDailyCharaMaintenanceResult(string queryTag)
    {
        var v = DailyCharaMaintenance.Find(x=>x.Item1 == queryTag);
        if (v == null) return false;
        return v.Item2 >= 0;
    }

    /// <summary>
    /// Today's unmet-need reports, pushed by each affected character from their own
    /// Character_Factions.DailyNeedConsumption (day update 2) and drained into one combined
    /// OnDailyNeedsFailed event at day update 3 - see FireDailyNeedFailureEvent. Cleared in OnDayUpdate_0.
    /// </summary>
    [JsonIgnore] List<DailyNeedFailure> dailyNeedFailures = new List<DailyNeedFailure>();
    class DailyNeedFailure
    {
        public Character_Trainable chara;
        public List<string> failedTags;
        public List<Character_Trainable> trustManagers;
        public int trustChange;
    }

    /// <summary>
    /// Called by a character whose daily needs this faction failed to cover today. trustManagers are the
    /// managers whose trust from chara was already changed by trustChange (applied by the caller).
    /// </summary>
    public void RecordDailyNeedFailure(Character_Trainable chara, List<string> failedTags, List<Character_Trainable> trustManagers, int trustChange)
    {
        if (chara == null || failedTags == null || failedTags.Count < 1) return;
        dailyNeedFailures.Add(new DailyNeedFailure { chara = chara, failedTags = failedTags, trustManagers = trustManagers, trustChange = trustChange });
    }

    /// <summary>
    /// Fires one combined OnDailyNeedsFailed event for every member whose needs went unmet today - same
    /// EventInstance shape as TradeManager.FireObligationEvent: $factionName$, $needs$ (the localized
    /// failed need tags, deduplicated), target key "affected" ($affected.name$), and - only when trust
    /// actually changed - target key "managers" plus a signed $trustChange$ gating the event's check_trust
    /// branch. Characters only report here for player factions (see DailyNeedConsumption), so this is
    /// always a player-facing alert.
    /// </summary>
    void FireDailyNeedFailureEvent()
    {
        if (dailyNeedFailures.Count < 1) return;

        Character_Trainable actingChara = isPlayerFaction ? scr_System_CampaignManager.current.Player : Managers.FirstOrDefault();
        if (actingChara == null) { dailyNeedFailures.Clear(); return; }

        var affected = new List<Character_Trainable>();
        var needs = new List<string>();
        var managers = new List<Character_Trainable>();
        int trustChange = 0;
        foreach (var f in dailyNeedFailures)
        {
            if (!affected.Contains(f.chara)) affected.Add(f.chara);
            foreach (var tag in f.failedTags)
            {
                var needName = LocalizeDictionary.QueryThenParse("tag_" + tag, LocalizeDictionary.QueryThenParse(tag));
                if (!needs.Contains(needName)) needs.Add(needName);
            }
            if (f.trustManagers != null && f.trustChange != 0)
            {
                trustChange = f.trustChange;
                foreach (var m in f.trustManagers) if (!managers.Contains(m)) managers.Add(m);
            }
        }
        dailyNeedFailures.Clear();

        var ev = new EventInstance(actingChara, "OnDailyNeedsFailed", "");
        ev.displayOverride = isPlayerFaction;
        ev.AppendStrings["factionName"] = new List<string> { FactionDisplayName };
        ev.AppendStrings["needs"] = needs;
        ev.Targets["affected"] = affected;
        if (managers.Count > 0 && trustChange != 0)
        {
            ev.Targets["managers"] = managers;
            ev.AppendStrings["trustChange"] = new List<string> { trustChange.ToString("+0;-#") };
        }
        scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
    }

    public void OnBeforeSerialize()
    {

    }

    /// <summary>
    /// Save migration: a member stored under a MemberType ID no longer in the data (a removed/renamed post) but named in
    /// some type's legacyIDs is moved to that type, keeping their membership, schedule and work lists as they were.
    /// Unknown IDs without an alias are left alone (they still read as MemberType_None).
    /// </summary>
    void MigrateLegacyMemberTypes()
    {
        if (charaGuestStatus == null) return;
        var index = scr_System_Serializer.current.MasterList.MapPlans;
        foreach (var kvp in new List<KeyValuePair<int, string>>(charaGuestStatus))
        {
            if (index.GetByID_MemberType(kvp.Value) != null) continue;
            var replacement = index.GetByLegacyID_MemberType(kvp.Value);
            if (replacement == null) continue;
            charaGuestStatus[kvp.Key] = replacement.ID;
            Debug.LogWarning($"Manageable [{ID}]: member [{kvp.Key}] MemberType [{kvp.Value}] no longer exists, migrated to [{replacement.ID}]");
        }
    }

    public void OnAfterDeserialize()
    {
        MigrateLegacyMemberTypes();   // stored IDs only - before InitScript reads any member's type
        InitScript();   // include wiping nonjobpost and jobpost so run this first before anything else

        if (this.TradeManager == null)
        {
            this.TradeManager = new TradeManager(this);
        }
        else
        {
            this.TradeManager.ReEstablishParent(this);
        }

        // one-time migration: old saves stored TradeOrder entries directly on Manageable (see
        // legacyTradeOrders) - move any such entries into TradeManager.TradeOrders, the new storage
        // location, so pre-existing trade orders aren't silently dropped on load.
        if (legacyTradeOrders != null && legacyTradeOrders.Count > 0)
        {
            foreach (var order in legacyTradeOrders)
            {
                order.ReEstablishParent(this);
                TradeManager.TradeOrders.Add(order);
            }
            legacyTradeOrders.Clear();
        }

        // one-time cleanup: 09/12-09/14 saves disabled settled-order removal for every faction, not just
        // player-managed ones (see OnDayUpdate_PaymentResolve/RemoveSettledSingleBuyInOrders), so NPC factions
        // loaded from those saves may be carrying a backlog of no-longer-relevant, already-fulfilled
        // TradeOrders. Sweep it once here rather than waiting for the next daily payment-resolve pass.
        if (!isPlayerFaction) RemoveSettledSingleBuyInOrders();

        foreach (var p in ProductionOrders) p.ReEstablishParent(this);
        if (this.managedRoomRefs != null)
        {
            // drop refs to rooms that no longer exist (e.g. saves where a removed template room was only taken off
            // its subfaction owner, leaving the host's ref dangling - see Floor.ApplyPendingRoomChanges)
            foreach (var r in new List<KeyValuePair<int, Room_Instance>>(ManagedRooms))
            {
                if (r.Value != null) continue;
                Debug.LogWarning($"Manageable [{ID}] managed room [{r.Key}] no longer exists, removing");
                RemoveManagedRoom(r.Key);
            }
            foreach (var r in ManagedRooms) RefreshRoomJobs(r.Value);
        }
        if (this.Inventory != null) this.Inventory.ReEstablishParent(this);
        if (this.MealManager != null) MealManager.ReEstablishParent(this);

        foreach (var p in this.SubFactions) p.ReEstablishParent(this);

        if (this.SalesManager == null)
        {
            this.SalesManager = new SalesManager(this);
        }
        else
        {
            this.SalesManager.ReEstablishParent(this);
        }
    }

    [JsonIgnore]
    public bool isPlayerRelatedFaction
    {
        get
        {
            return isPlayerFaction;
        }
    }

    /// <summary>A faction dropped on load (FactionLoadCleanup): forget the trade orders and obligations held toward it.</summary>
    public void RemoveTradesWith(string factionID)
    {
        if (string.IsNullOrEmpty(factionID) || TradeManager == null) return;
        TradeOrders.RemoveAll(t => t != null && t.TargetFactionID == factionID);
        TradeManager.Obligations.RemoveAll(o => o != null && o.targetFactionID == factionID);
    }

    /// <summary>
    /// This faction is dropped on load (FactionLoadCleanup - its template no longer exists; members, rooms and links are
    /// already gone): unregister its rally job, destroy its inventory and unhook its time observers.
    /// </summary>
    public void ReleaseOnDrop()
    {
        if (rallyJobID != -1)
        {
            var job = scr_System_CampaignManager.current.FindJobInstanceByID(rallyJobID, false);
            if (job != null) scr_System_CampaignManager.current.Unregister(job);
            rallyJobID = -1;
            _rallyJob = null;
        }
        if (inventoryLink) SetInventoryLinked(false);
        _inventory?.Destroy();
        DisposeInternal();
    }

    public void DisposeInternal()
    {
        actorTagContexts?.Clear();
        scr_System_Time.current.Observer_globalTime -= OnTimeUpdate;
        scr_System_Time.current.Observer_globalTime_Day -= OnDayUpdate_0;
        scr_System_Time.current.Observer_globalTime_Day -= OnDayUpdate_1;
        scr_System_Time.current.Observer_globalTime_Day -= OnDayUpdate_3;
        scr_System_Time.current.Observer_globalTime_PaymentResolve -= OnDayUpdate_PaymentResolve;

        scr_System_Time.current.Observer_globalTime_5min -= OnTimeUpdate5;
        scr_System_Time.current.Observer_globalTime_Hours -= OnHourUpdate;
        scr_UpdateHandler.current.Observer_PreUpdateTime_Hourly -= OnHourPreUpdate;
    }

    [JsonIgnore] public Dictionary<Item_Base, int> GetMaintenanceCost_Orders
    {
        get
        {
            Dictionary<Item_Base, int> resourceSheet = new Dictionary<Item_Base, int>();

            foreach (var order in ProductionOrders)
            {
                Item_Base itm = scr_System_Serializer.current.GetByNameOrID_Item_Base(order.Recipe.outputItemBaseID);
                if (!resourceSheet.ContainsKey(itm)) resourceSheet.Add(itm, 0);
                resourceSheet[itm] += order.Recipe.outputAmount * order.Count;
            }

            return resourceSheet;
        }

    }

    [JsonIgnore] public Dictionary<Item_Base, int> GetMaintenanceCost_Orders_Current
    {
        get
        {
            Dictionary<Item_Base, int> resourceSheet = new Dictionary<Item_Base, int>();

            foreach (var order in ProductionOrders)
            {
                Item_Base itm = scr_System_Serializer.current.GetByNameOrID_Item_Base(order.Recipe.outputItemBaseID);
                if (!resourceSheet.ContainsKey(itm)) resourceSheet.Add(itm, 0);
                resourceSheet[itm] += order.Recipe.outputAmount * order.Count;
            }

            return resourceSheet;
        }

    }
    public List<string> explorationKeywords = new List<string>();
    public List<string> factionTags { get; set; } = new List<string>();
    public List<string> localeTags { get; set; } = new List<string>();
    public List<JobPostPreset> JobPostsPresets = new List<JobPostPreset>();
    public void AddJobPost(MapPlan.WorkModuleInit module)
    {
        this.JobPostsPresets.Add(new JobPostPreset(module));
    }

    protected void AddSalesInventory(MapPlan.SalesInventoryInit inventory)
    {
        this.salesInventory.AddEntry(inventory);
    }

    public string mapPlanID = "";

    /// <summary>
    /// This faction's own player-assignable statuses (see MapPlan.assignableMemberTypes) - paid shift posts and
    /// household roles alike (e.g. a family doctor): what the Management UI's job-post tab lists. Whether a character
    /// may be moved to one is that tab's swap rule (MemberType.SwapRefusal) and the type's assignRequirements.
    /// </summary>
    [JsonIgnore]
    public List<MemberType> AssignableMemberTypes
    {
        get
        {
            var list = new List<MemberType>();
            var plans = scr_System_Serializer.current.MasterList.MapPlans;
            var plan = plans.GetByID_MapPlan(mapPlanID);
            if (plan != null) AddAssignable(list, plan.assignableMemberTypes);
            // the types every faction offers (the family doctor) - not a subfaction's / worker pool's
            if (OffersSharedHouseContent) AddAssignable(list, plans.sharedAssignableMemberTypes);
            return list;
        }
    }

    static void AddAssignable(List<MemberType> list, List<string> ids)
    {
        if (ids == null) return;
        foreach (var id in ids)
        {
            if (!FactionUtility.TryGetMemberType(id, out var listed)) continue;
            // a parent ID stands for every post under it (the shifts), in authored order
            foreach (var type in listed.GetLeafDescendants())
            {
                // every listed type (user 2026-10-30 - not only paid shifts): who may move to which is the tab's swap
                // rule (MemberType.SwapRefusal) and the type's assignRequirements
                if (!list.Contains(type)) list.Add(type);
            }
        }
    }

    /// <summary>
    /// Whether this faction gets the content every faction shares (Index_MapPlan.sharedHouseActivities /
    /// sharedAssignableMemberTypes): any faction but a subfaction or a worker pool (user 2026-11-01).
    /// </summary>
    [JsonIgnore] public bool OffersSharedHouseContent
    {
        get { return !(this is Manageable_Subfaction) && !(this is Manageable_WorkerPool); }
    }

    /// <summary>
    /// Whether this faction lists memberTypeID - or one of its parents - in its MapPlan.joinableMemberTypes (read from the
    /// template by mapPlanID, not saved) - the gate of the reachable-faction join searches (FactionJoinUtility).
    /// </summary>
    public bool CanBeJoinedAs(string memberTypeID)
    {
        var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        if (plan == null || !FactionUtility.TryGetMemberType(memberTypeID, out var type)) return false;
        return plan.joinableMemberTypes.Exists(id => type.IsOrDescendsFrom(id));
    }

    /// <summary>
    /// Leaf MemberTypes offered by this faction for the requested PostKind, collected from joinableMemberTypes,
    /// AssignableMemberTypes, and fallbackWorkers[].memberTypeID (deduplicated).
    /// </summary>
    public List<MemberType> OfferedPosts(PostKind kind)
    {
        var all = new List<MemberType>();
        var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        if (plan != null)
        {
            AddLeafPosts(all, plan.joinableMemberTypes);
            if (plan.fallbackWorkers != null)
            {
                for (int i = 0; i < plan.fallbackWorkers.Count; i++)
                {
                    var fw = plan.fallbackWorkers[i];
                    if (fw == null || string.IsNullOrEmpty(fw.memberTypeID)) continue;
                    AddLeafPostByID(all, fw.memberTypeID);
                }
            }
        }
        var assignable = AssignableMemberTypes;
        if (assignable != null)
        {
            for (int i = 0; i < assignable.Count; i++)
            {
                var t = assignable[i];
                if (t != null && !all.Contains(t)) all.Add(t);
            }
        }

        var result = new List<MemberType>();
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            if (MatchesPostKind(t, kind)) result.Add(t);
        }
        return result;
    }

    static void AddLeafPosts(List<MemberType> target, List<string> ids)
    {
        if (ids == null) return;
        for (int i = 0; i < ids.Count; i++) AddLeafPostByID(target, ids[i]);
    }

    static void AddLeafPostByID(List<MemberType> target, string id)
    {
        if (string.IsNullOrEmpty(id) || !FactionUtility.TryGetMemberType(id, out var listed) || listed == null) return;
        var leaves = listed.GetLeafDescendants();
        for (int i = 0; i < leaves.Count; i++)
        {
            var leaf = leaves[i];
            if (leaf != null && !target.Contains(leaf)) target.Add(leaf);
        }
    }

    /// <summary>
    /// The post to hold when joining as group here. Without children: group itself. When no post under group has a
    /// targetHolders (MemberType), its first child as before (ResolveJoinTarget). Otherwise the leaf post passing filter
    /// (null = any) with the lowest holders / targetHolders (exclude not counted - e.g. the character joining; a post
    /// without a target counts as target 1), ties random: posts below their target fill first, then overflow spreads
    /// evenly - a target, never a cap. Null only when filter rejects every post.
    /// </summary>
    public MemberType PickSpreadPost(MemberType group, Character_Trainable exclude, Predicate<MemberType> filter = null)
    {
        if (group == null || group.Children.Count == 0) return group;
        if (!group.SpreadsHolders) return group.ResolveJoinTarget();

        var leaves = group.GetLeafDescendants();
        MemberType best = null;
        float bestScore = float.MaxValue;
        int ties = 0;
        for (int i = 0; i < leaves.Count; i++)
        {
            var leaf = leaves[i];
            if (filter != null && !filter(leaf)) continue;
            int holders = 0;
            foreach (var kvp in charaGuestStatus)
            {
                if (exclude != null && kvp.Key == exclude.RefID) continue;
                if (kvp.Value == leaf.ID) holders++;
            }
            float score = (float)holders / Mathf.Max(1, leaf.targetHolders);
            if (score < bestScore)
            {
                best = leaf;
                bestScore = score;
                ties = 1;
            }
            else if (score == bestScore && UnityEngine.Random.Range(0, ++ties) == 0) best = leaf;
        }
        return best;
    }

    static bool MatchesPostKind(MemberType type, PostKind kind)
    {
        if (type == null) return false;
        switch (kind)
        {
            case PostKind.Work:
                return type.workModule != null;
            case PostKind.TempHome:
                return type.joinHandler is JoinHandler_HospitalPatient
                    || type.joinHandler is JoinHandler_TempHomeWithRoom
                    || type.joinHandler is JoinHandler_HotelGuest;
            case PostKind.Activity:
                return type.recreation != null && type.joinHandler is JoinHandler_Recreation;
            default:
                return false;
        }
    }

    /// <summary>
    /// The recreation memberships this faction offers: its MapPlan.joinableMemberTypes resolved to the type actually
    /// joined (ResolveJoinTarget), kept when it has a recreation spec and both a join and a leave handler. Its own home
    /// and work members may book these visits here without joining (RecreationUtility) - what they may then do there is
    /// up to the commands' own requirements (bookable commands gate only with requireJobFaction).
    /// </summary>
    public List<MemberType> GetOfferedRecreationTypes()
    {
        var result = new List<MemberType>();
        var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        if (plan == null) return result;
        foreach (var id in plan.joinableMemberTypes)
        {
            if (!FactionUtility.TryGetMemberType(id, out var listed) || listed == null) continue;
            var type = listed.ResolveJoinTarget();
            if (type.recreation == null || type.joinHandler == null || type.leaveHandler == null || result.Contains(type)) continue;
            result.Add(type);
        }
        return result;
    }

    internal bool OffersRecreationActivity(RecreationActivity activity)
    {
        if (activity == null) return false;
        var plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        if (plan == null) return false;
        for (int i = 0; i < plan.joinableMemberTypes.Count; i++)
        {
            if (!FactionUtility.TryGetMemberType(plan.joinableMemberTypes[i], out var listed) || listed == null) continue;
            var type = listed.ResolveJoinTarget();
            if (type.recreation != null && type.joinHandler != null && type.leaveHandler != null
                && ReferenceEquals(type.recreation.GetActivity(activity.ID), activity)) return true;
        }
        return false;
    }

    /// <summary>
    /// The activities this faction offers its own home members, or null: the shared house activities
    /// (Index_MapPlan.sharedHouseActivities - not for a subfaction / worker pool) merged with its own template's
    /// MapPlan.houseActivities (cached per template - Index_MapPlan.GetHouseActivities). Which of them a home can hold
    /// is up to its furniture (each activity's facility - RecreationUtility.FacilityAvailable).
    /// </summary>
    [JsonIgnore] public RecreationSpec HouseActivities
    {
        get
        {
            var plans = scr_System_Serializer.current.MasterList.MapPlans;
            var plan = string.IsNullOrEmpty(mapPlanID) ? null : plans.GetByID_MapPlan(mapPlanID);
            if (!OffersSharedHouseContent) return plan?.houseActivities;
            return plans.GetHouseActivities(plan);
        }
    }

    [JsonIgnore] public bool IsLocationless
    {
        get
        {
            var serializer = scr_System_Serializer.current;
            var plan = serializer == null || string.IsNullOrEmpty(mapPlanID) ? null : serializer.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
            return plan?.isLocationless == true;
        }
    }

    [JsonIgnore] public ActivityOrganizationSpec ActivityOrganization
    {
        get
        {
            var plan = string.IsNullOrEmpty(mapPlanID) ? null
                : scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
            return plan?.activityOrganization;
        }
    }

    /// <summary>This faction's template MapPlan.gainContact. Null = every member gets every other member's remote contact.</summary>
    [JsonIgnore] public List<FactionContactRule> GainContactRules
    {
        get
        {
            var plan = string.IsNullOrEmpty(mapPlanID) ? null
                : scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
            return plan?.gainContact;
        }
    }

    [JsonIgnore] public IReadOnlyList<VenueRentalOfferDef> VenueRentalOffers
    {
        get
        {
            var plan = string.IsNullOrEmpty(mapPlanID) ? null
                : scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
            if (plan?.venueRentalOffers != null) return plan.venueRentalOffers;
            return Array.Empty<VenueRentalOfferDef>();
        }
    }

    [JsonProperty] private Dictionary<string, List<int>> organizationActivityAttendance = new Dictionary<string, List<int>>();

    /// <summary>Records each absolute day once; retains history for arbitrary activity cooldowns.</summary>
    public void RecordOrganizationActivityAttendance(string key, int day)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (organizationActivityAttendance == null) organizationActivityAttendance = new Dictionary<string, List<int>>();
        if (!organizationActivityAttendance.TryGetValue(key, out var days) || days == null)
            organizationActivityAttendance[key] = days = new List<int>();
        if (!days.Contains(day)) days.Add(day);
    }

    public IReadOnlyList<int> GetOrganizationActivityAttendedDays(string key)
    {
        if (!string.IsNullOrEmpty(key) && organizationActivityAttendance != null
            && organizationActivityAttendance.TryGetValue(key, out var days) && days != null)
            return days.AsReadOnly();
        return Array.Empty<int>();
    }

    public void RefreshSalesInventory(MapPlan plan = null)
    {
        if (plan == null) plan = scr_System_Serializer.current.MasterList.MapPlans.GetByID_MapPlan(mapPlanID);
        this.SalesManager.RefreshClienteleTemplate(plan);

        if (plan != null)
        {
            salesInventory.Clear();

            if (plan.salesCurrency != "")
            {
                SetMainCurrency(plan.salesCurrency);
                foreach (var itemInit in plan.salesInventory) AddSalesInventory(itemInit);
            }

            priceMult = plan.priceMult;

        }
    }

    public SalesInventory salesInventory = new SalesInventory();

    public int GetPrice(ItemEntry entry, bool isExport)
    {
        if (entry.BaseItem == null || Currency == null) return 0;
        return (int)Math.Round( (decimal)((entry.BaseItem.value * entry.itemCount / Currency.value) * (isExport? 2.5 : 1) * priceMult));
    }
    public double priceMult = 1;
    string pricelabel = "";
    public string GetPricingLabel(ItemEntry entry, bool isExport)
    {
        if (pricelabel == "") pricelabel = LocalizeDictionary.QueryThenParse("management_jobpost_payout_currency");
        var value = GetPrice(entry, isExport);
        if (value == 0) return "-";
        else return pricelabel.Replace("$count$", value.ToString()).Replace("$item$", Currency.DisplayName);
    }

    public int GetPrice(Item_Instance item, bool isSell, bool perItem)
    {
        if (item == null || Currency == null) return 0;
        float total = item.ValuePerItem * (perItem ? 1 : item.Count);
        return (int)Math.Round((decimal)((total / Currency.value) * priceMult));
    }

    public string GetPricingLabel(Item_Instance item, bool isSell, bool perItem)
    {
        if (pricelabel == "") pricelabel = LocalizeDictionary.QueryThenParse("management_jobpost_payout_currency");
        var value = GetPrice(item, isSell, perItem);
        if (Currency == null) return "null currency";
        else if (value == 0) return "-";
        else return pricelabel.Replace("$count$", value.ToString()).Replace("$item$", Currency.DisplayName);
    }

    public string GetPricingLabel(float value, bool isSell)
    {
        if (pricelabel == "") pricelabel = LocalizeDictionary.QueryThenParse("management_jobpost_payout_currency");
        if (Currency == null) return "null currency";
        else if (value == 0) return "-";
        else return pricelabel.Replace("$count$", value.ToString()).Replace("$item$", Currency.DisplayName);
    }

    public class SalesInventory
    {
        public List<MapPlan.SalesInventoryInit> entries = new List<MapPlan.SalesInventoryInit>();

        public SalesInventory()
        {

        }

        public void AddEntry(MapPlan.SalesInventoryInit inventory)
        {
            entries.Add(inventory);
            _cache = null;
        }

        public void Clear()
        {
            entries.Clear();
            _cache = null;
        }

        protected Dictionary<string, ItemEntry> _cache = null;
        [JsonIgnore] public Dictionary<string, ItemEntry> Inventory
        {
            get
            {
                if(_cache == null)
                {
                    _cache = new Dictionary<string, ItemEntry>();
                    foreach(var entry in entries)
                    {
                        foreach(var content in MapUtility.GetContent(entry))
                        {
                            var key = content.itemID + "|" + content.itemNameOverwrite + "|" + content.itemCount;
                            content.innerStock = Utility.Dice(1, 5);
                            if (!_cache.ContainsKey(key)) _cache.Add(key, content);
                        }
                    }
                }
                return _cache;
            }
        }
    }

    public class JobPostPreset
    {
        public JobPostPreset()
        {

        }
        public JobPostPreset(MapPlan.WorkModuleInit module)
        {
            this.jobPostID = module.jobPostID;


            this.workCommands = new List<string>();
            this.workCommands.AddRange(module.workCommands);
            Utility.DistinctInPlace(this.workCommands);
            this.workCommands.RemoveAll(x => x.Length < 1);

            //Debug.LogError($"new module {module.jobPostID} jobs |{String.Join(",", module.workCommands)}| selfcommands |{String.Join(",", this.workCommands)}|");

            this.activeHours = new List<int>(module.activeHours);
            Utility.DistinctInPlace(this.activeHours);
            this.activeHours.RemoveAll(x => x < 0 || x > 23);

            this.activeDays = new List<int>(module.activeDays);

            foreach (var item in module.hourlyPayout)
            {
                if (item != null) this.hourlyPayout.Add(new ItemEntry(item));
            }

            foreach(var item in module.hourlyCost)
            {
                if (item != null) this.hourlyCost.Add(new ItemEntry(item));
            }

            this.paymentCadence = module.paymentCadence;
            this.onPaidEventID = module.onPaidEventID;
            this.onFailedEventID = module.onFailedEventID;
        }

        /// <summary>Copied from MapPlan.WorkModuleInit at construction - see that field's doc comment.</summary>
        public string onPaidEventID = "";
        public string onFailedEventID = "";

        [JsonIgnore] public string Name { get
            {
                return LocalizeDictionary.QueryThenParse(jobPostID);
            } }
        public string jobPostID = "";
        public List<string> workCommands = new List<string>();
        public List<int> activeHours = new List<int>();
        /// <summary>Per-weekday toggle, index 0 = Monday ... 6 = Sunday - see MapPlan.WorkModuleInit.activeDays.</summary>
        public List<int> activeDays = new List<int>();
        public List<ItemEntry> hourlyPayout = new List<ItemEntry>();
        public List<ItemEntry> hourlyCost = new List<ItemEntry>();
        public PaymentCadence paymentCadence = PaymentCadence.Biweekly;
        
        [JsonIgnore] 
        public bool isActive { get { return this.workCommands.Count > 0 && this.activeHours.Count > 0; } }

        // Resolve Item payout as long as current hour has registered work

        [JsonIgnore]
        public string PrintPayout
        {
            get
            {
                if (hourlyPayout.Count < 1) return "none";
                else if (hourlyPayout.Count < 2) return hourlyPayout[0].Print;
                else return hourlyPayout[0].Print + "(...)";
            }
        }

        [JsonIgnore]
        public string PrintActiveDays { get { return FormatActiveDays(activeDays); } }

        [JsonIgnore]
        public int ActiveDayCount { get { return CountActiveDays(activeDays); } }

        [JsonIgnore]
        public string ActiveDayCountText { get { return FormatActiveDayCount(activeDays); } }

        [JsonIgnore]
        public string PrintHourRanges { get { return FormatHourRanges(activeHours); } }


    }

    public DailyReportHandler DailyReport = new DailyReportHandler();

    public class DailyReportHandler
    {
        public DailyReportHandler()
        {

        }

        public void Clear()
        {
            tradeError = false;
            tradeLogs.Clear();
            manageError = false;
            manageLogs.Clear();
            tradeRegistry.Clear();
            inventoryLinkRecords?.Clear();
            tradeWarnings.Clear();
            miscMessages.Clear();
            itemUseNotes.Clear();
        }

        class ItemUseNote
        {
            public MiscMessageEntry entry;
            public int count;
        }
        /// <summary> Today's item-use notes by time|user|item|purpose: repeats within the same minute share a line
        /// (not saved - after a load a repeat starts a new line) </summary>
        [JsonIgnore] readonly Dictionary<string, ItemUseNote> itemUseNotes = new Dictionary<string, ItemUseNote>();

        /// <summary> Adds a timestamped item-use note to the misc messages. </summary>
        public void AddItemUseRecord(Character_Trainable user, string itemID, int count, string purpose)
        {
            if (user == null || string.IsNullOrEmpty(itemID) || count <= 0) return;
            if (purpose == null) purpose = "";
            string time = scr_System_Time.current.getCurrentTime().ToString("HH:mm");
            string key = time + "|" + user.RefID + "|" + itemID + "|" + purpose;
            if (!itemUseNotes.TryGetValue(key, out var note) || !miscMessages.Contains(note.entry))
            {
                note = new ItemUseNote { entry = new MiscMessageEntry("", new List<string>()) };
                itemUseNotes[key] = note;
                miscMessages.Add(note.entry);
            }
            note.count += count;
            var item = Masterlist_Items.GetByID(itemID);
            note.entry.messageTitle = LocalizeDictionary.QueryThenParse(purpose.Length > 0 ? "faction_report_itemUse" : "faction_report_itemUse_noPurpose")
                .Replace("$time$", time)
                .Replace("$name$", user.FirstName)
                .Replace("$item$", item == null ? itemID : item.DisplayName)
                .Replace("$count$", note.count.ToString())
                .Replace("$purpose$", purpose);
        }

        Dictionary<string, int> tradeRegistry = new Dictionary<string, int>();
        public void AddTradeRecord(string itemID, int itemCount)
        {
            if (this.tradeRegistry.ContainsKey(itemID)) this.tradeRegistry[itemID] += itemCount;
            else this.tradeRegistry.Add(itemID, itemCount);
        }

        // Keep both directions even if the same item moves back later. Internal transfers
        // are notes only, never part of the faction's external trade balance.
        sealed class InventoryLinkRecord
        {
            public string partnerName;
            public Dictionary<string, long> received;
            public Dictionary<string, long> provided;
        }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        Dictionary<string, InventoryLinkRecord> inventoryLinkRecords;

        public void AddInventoryLinkRecord(Manageable other, string itemID, int signedCount)
        {
            if (signedCount == 0 || string.IsNullOrEmpty(itemID) || string.IsNullOrEmpty(other?.ID)) return;
            inventoryLinkRecords ??= new Dictionary<string, InventoryLinkRecord>();
            if (!inventoryLinkRecords.TryGetValue(other.ID, out var record))
            {
                record = new InventoryLinkRecord { partnerName = other.FactionDisplayName };
                inventoryLinkRecords.Add(other.ID, record);
            }
            var items = signedCount > 0
                ? (record.received ??= new Dictionary<string, long>())
                : (record.provided ??= new Dictionary<string, long>());
            items.TryGetValue(itemID, out long previous);
            items[itemID] = previous + Math.Abs((long)signedCount);
        }

        // Format on demand so withdrawals after FinalizeReport also appear immediately.
        public string InventoryLinkSummary()
        {
            if (inventoryLinkRecords == null || inventoryLinkRecords.Count == 0) return "";
            var text = new System.Text.StringBuilder();
            if (tradeLogs.Count > 0) text.Append('\n');
            text.Append(LocalizeDictionary.QueryThenParse("faction_inventory_link_report"));
            foreach (var record in inventoryLinkRecords.Values)
            {
                AppendItems(record.received, "faction_inventory_link_received", record.partnerName);
                AppendItems(record.provided, "faction_inventory_link_provided", record.partnerName);
            }
            return text.ToString();

            void AppendItems(Dictionary<string, long> items, string key, string name)
            {
                if (items == null || items.Count == 0) return;
                text.Append('\n').Append(LocalizeDictionary.QueryThenParse(key).Replace("$name$", name));
                foreach (var pair in items)
                {
                    var item = Masterlist_Items.GetByID(pair.Key);
                    text.Append("\n  ").Append(item == null ? pair.Key : item.DisplayName).Append(" ×").Append(pair.Value);
                }
            }
        }

        public void AddTradeWarning(string message)
        {
            this.tradeWarnings.Add(message);
            this.tradeError = true;
        }

        public bool tradeError = false;
        public List<string> tradeLogs = new List<string>();
        public List<string> tradeWarnings = new List<string>();

        public bool manageError = false;
        public List<string> manageLogs = new List<string>();
        public List<string> productionLogs = new List<string>();

        public List<MiscMessageEntry> miscMessages = new List<MiscMessageEntry>();
        public class MiscMessageEntry
        {
            public string messageTitle = "";
            public List<string> tooltips = new List<string>();
            public MiscMessageEntry(string messageTitle, List<string> tooltips)
            {
                this.messageTitle = messageTitle;
                this.tooltips = new List<string>(tooltips);
            }
        }
        public void AddMiscRecord(string s, List<string> tooltips)
        {
            this.miscMessages.Add(new MiscMessageEntry( s, tooltips));
        }
        public void AddMiscRecord(MiscMessageEntry m)
        {
            this.miscMessages.Add(m);
        }

        public Dictionary<string, int> craftRegistry = new Dictionary<string, int>();

        public void AddCraftRecord(string itemID, int count)
        {
            if (craftRegistry.ContainsKey(itemID)) craftRegistry[itemID] += count;
            else craftRegistry.Add(itemID, count);
        }

        public void AddManageReport(string s, bool isError = false)
        {
            this.manageLogs.Add(isError? Utility.WrapTextColor( s, scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color): s );
            this.manageError = isError || manageError;
        }

        public void FinalizeReport()
        {
            foreach(var entry in tradeRegistry) if(entry.Value != 0) tradeLogs.Add($"{LocalizeDictionary.QueryThenParse(entry.Key)} {entry.Value.ToString("+0;-#")}");

            foreach(var entry in craftRegistry) if (entry.Value != 0) productionLogs.Add($"{LocalizeDictionary.QueryThenParse(entry.Key)} {entry.Value.ToString("+0;-#")}");
            craftRegistry.Clear();
        }

        [JsonIgnore] public string msg_manageSuccess = "";
        [JsonIgnore] public string msg_manageFailure = "";

        [JsonIgnore] public string msg_tradeFailure = "";
        [JsonIgnore] public string msg_tradeSuccess = "";

        [JsonIgnore] public string msg_paymentFailure = "";
        [JsonIgnore] public string msg_paymentSuccess = "";

        [JsonIgnore] public bool initialized = false;

        public void Initialize()
        {
            initialized = true;
            msg_manageSuccess = LocalizeDictionary.QueryThenParse("msg_manageSuccess");
            msg_manageFailure = Utility.WrapTextColor(LocalizeDictionary.QueryThenParse("msg_manageFailure"), scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
            msg_tradeFailure = Utility.WrapTextColor(LocalizeDictionary.QueryThenParse("msg_tradeFailure"), scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
            msg_tradeSuccess = LocalizeDictionary.QueryThenParse("msg_tradeSuccess");
            msg_paymentFailure = Utility.WrapTextColor(LocalizeDictionary.QueryThenParse("msg_paymentFailure"), scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
            msg_paymentSuccess = LocalizeDictionary.QueryThenParse("msg_paymentSuccess");
        }
    }
}
