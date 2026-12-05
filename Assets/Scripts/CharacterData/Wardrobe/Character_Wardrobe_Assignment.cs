using Newtonsoft.Json;

/// <summary>
/// Temporary outfit assignment (Docs/Wardrobe/Plan_FreshenUpChangeOutfit.md §6): the player picked an outfit for this
/// NPC while helping them change (com_furniture_changeOutfit). It wins over every scheduled outfit (party, visit,
/// membertype, home) until the schedule block it was picked in is over (ScheduleStamp changes) or the NPC goes to sleep.
/// Never written into a wardrobe entry - afterwards the original outfit is used again.
/// </summary>
public partial class Character_Wardrobe
{
    /// <summary> the assigned outfit's key (OutfitUtility.Key_Default = the default clothes); null = none </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] string assignedKey;
    /// <summary> ScheduleStamp of the block the assignment was made in </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] string assignedStamp;

    [JsonIgnore] public string AssignedKey { get { return assignedKey; } }

    /// <summary> wear key until the current schedule block is over (the NPC changes through the normal outfit node / ApplyWanted) </summary>
    public void AssignOutfit(string key)
    {
        if (owner == null || string.IsNullOrEmpty(key)) return;
        var f = owner.FactionManager;
        if (f == null) return;
        assignedKey = key;
        // the job faction as Character_Trainable.TryGetJob passes it to NoteScheduleContext
        assignedStamp = ScheduleStamp(f.CurrentActiveParty != null ? f.CurrentActiveParty : f.CurrentlyActiveFaction);
        InvalidateWanted();
    }

    public void ClearAssignment()
    {
        if (assignedKey == null && assignedStamp == null) return;
        assignedKey = null;
        assignedStamp = null;
        InvalidateWanted();
    }

    /// <summary> the outfit to wear right here, right now (assignment, else schedule; null = default clothes) </summary>
    [JsonIgnore] public OutfitSet WantedOutfit
    {
        get
        {
            RefreshWanted();
            return wantedOutfit;
        }
    }

    /// <summary> the outfit of a wardrobe key as it would be put on (Key_Default: the personal default outfit, may be null = plain default clothes) </summary>
    public OutfitSet OutfitForKey(string key)
    {
        return key == OutfitUtility.Key_Default ? PersonalOutfit(key) : ResolveOutfit(key);
    }

    /// <summary> NoteScheduleContext, after the context changed: a new schedule block ends the assignment (locale / day alone don't) </summary>
    void CheckAssignment(I_IsJobGiver jobFaction)
    {
        if (assignedKey == null) return;
        if (ScheduleStamp(jobFaction) != assignedStamp) ClearAssignment();
    }

    /// <summary>
    /// GetWantedOutfit: the assigned outfit, if any. outfit null with true = the plain default clothes. An assigned
    /// outfit that no longer exists ends the assignment.
    /// </summary>
    bool TryGetAssignedOutfit(out OutfitSet outfit)
    {
        outfit = null;
        if (assignedKey == null) return false;
        if (assignedKey == OutfitUtility.Key_Default)
        {
            outfit = PersonalOutfit(OutfitUtility.Key_Default);
            return true;
        }
        outfit = ResolveOutfit(assignedKey);
        if (outfit != null) return true;
        assignedKey = null;
        assignedStamp = null;
        return false;
    }

    /// <summary>
    /// The schedule block the character is in: job faction, membertype, activity, the active booking's start and the
    /// visit the wardrobe prepares for - read like NoteScheduleContext reads them. Locale and day are left out.
    /// </summary>
    string ScheduleStamp(I_IsJobGiver jobFaction)
    {
        var f = owner?.FactionManager;
        if (f == null) return "";
        var party = jobFaction as Manageable_Party;
        var booking = party == null ? f.GetEffectiveBooking() : null;
        bool activeBooking = booking != null && (I_IsJobGiver)booking.Faction == jobFaction;
        var memberType = (activeBooking ? booking.MemberType : null) ?? jobFaction?.GetMemberType(owner);
        var activity = activeBooking ? booking.GetActivity(f) : null;
        var visit = party == null ? VisitForWardrobe(booking) : null;
        return (jobFaction != null ? jobFaction.FactionID : "")
            + "|" + (memberType != null ? memberType.ID : "")
            + "|" + (activity != null ? activity.ID : "")
            + "|" + (activeBooking ? booking.AbsStart.ToString() : "")
            + "|" + (visit != null ? visit.AbsStart.ToString() : "");
    }
}
