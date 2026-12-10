using System.Collections.Generic;

/// <summary>
/// Human sleep sex (Docs/SleepSex/Plan_SleepSexBehaviorNodes.md §5.3): horny at sleep time, in order - engage or ask
/// someone (asleep anywhere reachable, awake beside them), else go masturbate at a private spot (injected
/// com_furniture_masturbate), inviting an awake partner once there. Placed right before the sleep node in behavior_default; behaviorOverrideID
/// behavior_sleep_sex, nsfw. Nothing found = the fallback cooldown, and the sleep node runs next.
/// A member type narrows it with an override (TryFindSleepSexNode_Prisoner): PrisonerRooms are the only rooms its targets
/// and spots lie in; null = no narrowing (a prisoner is confined by the search itself).
/// </summary>
public class TryFindSleepSexNode : FindJobNode
{
    public TryFindSleepSexNode()
    {
        behaviorOverrideID = "behavior_sleep_sex";
        Tags.Add("nsfw");
    }

    /// <summary> the rooms this node's targets and spots may lie in (room RefIDs), or null for the search's own rule </summary>
    protected virtual List<int> PrisonerRooms(Character_Trainable c, I_IsJobGiver currentLocaleFaction) => null;

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!resetJob && SleepSexUtility.ContinuesSleepSex(c)) return true;
        if (!SleepSexUtility.PassesSleepSexGate(c)) return false;
        var rooms = PrisonerRooms(c, currentLocaleFaction);
        if (SleepSexUtility.TryEngageForSleepSex(c, currentLocaleFaction, true, s, rooms)) return true;
        if (SleepSexUtility.TryGoMasturbateForSleepSex(c, currentLocaleFaction, s, rooms)) return true;
        c.Relationships?.BehaviorCooldown(SleepSexUtility.Cooldown_SleepFallback, SleepSexUtility.FallbackCooldownHours, 0);
        if (s != null) s.Add("|sleep sex: nothing found, sleeping|");
        return false;
    }
}

/// <summary>
/// The prisoner member type's behavior_sleep_sex (Data/MemberDefs/memberTypes.json): the human node, its targets and spots
/// inside the prison area only (PrisonerJobRestriction.GetAllowedRoomRefs). Same for a human or an animal held as a prisoner.
/// </summary>
public class TryFindSleepSexNode_Prisoner : TryFindSleepSexNode
{
    protected override List<int> PrisonerRooms(Character_Trainable c, I_IsJobGiver currentLocaleFaction)
        => PrisonerJobRestriction.GetAllowedRoomRefs(c, currentLocaleFaction);
}

/// <summary>
/// Animal sleep sex (Docs/SleepSex/Plan_SleepSexBehaviorNodes.md §5.4): horny at sleep time, an animal engages the
/// best reachable target, awake or asleep - never asks, invites or masturbates. Placed right before the sleep node in
/// behavior_animal; behaviorOverrideID behavior_sleep_sex_animal (its own: a member type may confine it without turning
/// the animal into the human node), nsfw. Nothing found = the sleep node runs next.
/// </summary>
public class TryFindSleepSexNode_Animal : FindJobNode
{
    public TryFindSleepSexNode_Animal()
    {
        behaviorOverrideID = "behavior_sleep_sex_animal";
        Tags.Add("nsfw");
    }

    /// <summary> the rooms its targets may lie in (room RefIDs), or null for the search's own rule </summary>
    protected virtual List<int> PrisonerRooms(Character_Trainable c, I_IsJobGiver currentLocaleFaction) => null;

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!resetJob && SleepSexUtility.ContinuesSleepSex(c)) return true;
        if (!SleepSexUtility.PassesSleepSexGate(c)) return false;
        if (SleepSexUtility.TryEngageForSleepSex(c, currentLocaleFaction, false, s, PrisonerRooms(c, currentLocaleFaction))) return true;
        c.Relationships?.BehaviorCooldown(SleepSexUtility.Cooldown_SleepFallback, SleepSexUtility.FallbackCooldownHours, 0);
        if (s != null) s.Add("|sleep sex: nothing found, sleeping|");
        return false;
    }
}

/// <summary>
/// The prisoner member type's behavior_sleep_sex_animal (Data/MemberDefs/memberTypes.json): the animal node, its targets
/// inside the prison area only (PrisonerJobRestriction.GetAllowedRoomRefs) - still engage only.
/// </summary>
public class TryFindSleepSexNode_Animal_Prisoner : TryFindSleepSexNode_Animal
{
    protected override List<int> PrisonerRooms(Character_Trainable c, I_IsJobGiver currentLocaleFaction)
        => PrisonerJobRestriction.GetAllowedRoomRefs(c, currentLocaleFaction);
}
