using System.Collections.Generic;

/// <summary>
/// A free-roaming male animal goes after a reachable female in heat (Docs/Heat/Plan_HeatApproach.md §4.2,
/// HeatApproachUtility): his own lust ignored, the step chosen by her Lust (approach, crotch, initiateSex), awake or
/// asleep targets. Placed after the meal node in behavior_animal; behaviorOverrideID behavior_heat_animal, nsfw.
/// Nothing found = the rest of the tree runs.
/// </summary>
public class TryFindHeatTargetNode_Animal : FindJobNode
{
    public TryFindHeatTargetNode_Animal()
    {
        behaviorOverrideID = "behavior_heat_animal";
        Tags.Add("nsfw");
    }

    /// <summary> the rooms its targets may lie in (room RefIDs), or null for the search's own rule </summary>
    protected virtual List<int> PrisonerRooms(Character_Trainable c, I_IsJobGiver currentLocaleFaction) => null;

    public override bool TryGetJob(Character_Trainable c, I_IsJobGiver currentJobFaction, I_IsJobGiver currentLocaleFaction, bool resetJob, int currentHour, List<string> s)
    {
        if (!resetJob && HeatApproachUtility.ContinuesHeatApproach(c)) return true;
        if (!HeatApproachUtility.PassesGate(c)) return false;
        return HeatApproachUtility.TryApproach(c, currentLocaleFaction, s, PrisonerRooms(c, currentLocaleFaction));
    }
}

/// <summary> A prisoner animal's heat node: its targets inside the prison area only (PrisonerJobRestriction.GetAllowedRoomRefs). </summary>
public class TryFindHeatTargetNode_Animal_Prisoner : TryFindHeatTargetNode_Animal
{
    protected override List<int> PrisonerRooms(Character_Trainable c, I_IsJobGiver currentLocaleFaction)
        => PrisonerJobRestriction.GetAllowedRoomRefs(c, currentLocaleFaction);
}
