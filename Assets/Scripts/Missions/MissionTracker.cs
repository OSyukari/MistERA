using System;
using System.Collections.Generic;
using Newtonsoft.Json;

/// <summary>
/// Scope kinds a quest can search actors with. Deliberately its own enum (not Events.cs' TargetScope) —
/// only the scope kinds a quest actually needs get added here.
/// </summary>
public enum QuestTargetScope
{
    None,
    BaseID_Unrestricted,
    CampaignRole_Unrestricted
}

/// <summary>
/// Bitmask of personality-adjacent override categories currently active on a character from quests.
/// Stored runtime-only ([JsonIgnore]) on Character_Trainable so hot paths do a single flag check.
/// </summary>
[Flags]
public enum QuestOverrideType
{
    None = 0,
    AcceptanceMod = 1 << 0,
    KojoFetch = 1 << 1,
    DialogueEvent = 1 << 2
}

/// <summary>
/// Personality-adjacent overrides a quest (or quest stage) temporarily applies to characters bound to a refKey.
/// Read-only JSON template data — never serialized into the savefile; re-established post-load by QuestOverrideService.
/// </summary>
public class QuestCharaOverride
{
    public List<PersonalityAcceptanceMod> AcceptanceMods = new List<PersonalityAcceptanceMod>();
    public Dictionary<string, List<string>> dialogueEventOverrides = new Dictionary<string, List<string>>();

    [JsonIgnore] private QuestOverrideType? _cachedMask;

    [JsonIgnore]
    public QuestOverrideType OverrideMask
    {
        get
        {
            if (!_cachedMask.HasValue) _cachedMask = ComputeMask();
            return _cachedMask.Value;
        }
    }

    private QuestOverrideType ComputeMask()
    {
        QuestOverrideType mask = QuestOverrideType.None;
        if (AcceptanceMods != null && AcceptanceMods.Count > 0)
            AccumulateAcceptanceModMask(AcceptanceMods, ref mask);
        if (dialogueEventOverrides != null && dialogueEventOverrides.Count > 0)
            mask |= QuestOverrideType.DialogueEvent;
        return mask;
    }

    private static void AccumulateAcceptanceModMask(List<PersonalityAcceptanceMod> mods, ref QuestOverrideType mask)
    {
        if (mods == null) return;
        for (int i = 0; i < mods.Count; i++)
        {
            var node = mods[i];
            if (node == null) continue;
            if (node.Requirement_KojoFetch != null) mask |= QuestOverrideType.KojoFetch;
            else if (node.Result_ActionPackage != null || node.Result_EvaluationPackage != null) mask |= QuestOverrideType.AcceptanceMod;
            if (node.AcceptanceMods != null && node.AcceptanceMods.Count > 0)
                AccumulateAcceptanceModMask(node.AcceptanceMods, ref mask);
        }
    }
}

/// <summary>
/// Read-only, JSON-serialized quest definition. Definitions and overrides are never saved into the savefile —
/// only persisted target RefID bindings (QuestStateDatabase) are saved, and runtime overrides are re-established
/// post-load from current game state. See QuestUtility and QuestOverrideService.
/// </summary>
public class MissionTracker
{
    /// <summary>
    /// fetch displayname with this id
    /// </summary>
    public string questID = "";
    /// <summary>
    /// Phase 1: target scoping only. Searches for actors and binds them into refKeys. No requirement
    /// checking happens here — a scope entry only cares about finding/counting candidates.
    /// </summary>
    public List<QuestScope_Target> prerequisites = new List<QuestScope_Target>();
    /// <summary>
    /// Phase 2: run requirements using the refKeys scoped in phase 1. Same shape as QuestStage.chara_requirement.
    /// If any refKey's requirements aren't satisfied, the quest is hidden.
    /// </summary>
    public Dictionary<string, List<QuestCharaRequirement>> prerequisiteRequirements = new Dictionary<string, List<QuestCharaRequirement>>();
    /// <summary>
    /// Optional quest-wide character overrides (keyed by bound refKey), active whenever prerequisites pass.
    /// </summary>
    public Dictionary<string, QuestCharaOverride> chara_overrides = new Dictionary<string, QuestCharaOverride>();
    public List<QuestStage> stages = new List<QuestStage>();
}

/// <summary>
/// Searches for actor(s) matching baseScope/extraScopeArguments and binds survivors into every refKey
/// in refKeys. Pure target scoping — no requirement checking (see MissionTracker.prerequisiteRequirements
/// for that). Mirrors Event.EventScope_Target's search-and-bind role, without the EventInstance/persistence coupling.
/// </summary>
public class QuestScope_Target
{
    public List<string> refKeys = new List<string>();
    public QuestTargetScope baseScope = QuestTargetScope.None;
    public List<string> extraScopeArguments = new List<string>();
    public int minTargetCount = -1;
    public int maxTargetCount = -1;
    /// <summary>
    /// Allow the quest to stay visible even if this scope's minTargetCount isn't met (optional prerequisite).
    /// </summary>
    public bool allowEventOnMinTargetCountMiss = false;
    /// <summary>
    /// When true, once this scope resolves target(s) for its refKeys, persist their RefIDs into QuestStateDatabase
    /// so the binding survives save/load even for non-unique characters.
    /// </summary>
    public bool persistTargets = false;
}

/// <summary>
/// A single quest stage. Stages are evaluated concurrently: each stage independently checks its own
/// chara_requirement against the refKeys bound by the quest's prerequisites, and is displayed whenever
/// that requirement is satisfied. Nested stages are optional sub-objectives under their parent.
/// </summary>
public class QuestStage
{
    public string ID = "";
    /// <summary>
    /// Author-facing notes only; never evaluated at runtime.
    /// </summary>
    public string _comment = "";
    public Dictionary<string, List<QuestCharaRequirement>> chara_requirement = new Dictionary<string, List<QuestCharaRequirement>>();
    /// <summary>
    /// Character overrides (keyed by bound refKey) active while this stage is valid.
    /// </summary>
    public Dictionary<string, QuestCharaOverride> chara_overrides = new Dictionary<string, QuestCharaOverride>();
    public List<QuestStage> stages = new List<QuestStage>();
}

/// <summary>
/// In-stage/prerequisite character requirement. Works like an Event option's target_chara_conditions,
/// but built on the promoted RequireKojoVariable comparator (Assets/Scripts/Expeditions/CharaRequirement.cs)
/// instead of Event's flat parameter-list conditions.
/// </summary>
public class QuestCharaRequirement
{
    public List<RequireKojoVariable> requireKojoVariables = new List<RequireKojoVariable>();
    /// <summary>
    /// Which bound refKey to resolve the Character_Relationship against when validating requireKojoVariables.
    /// "self" resolves the character's own self-relationship (FindRelationshipWith(self)).
    /// </summary>
    public string relationshipTargetKey = "self";

    /// <summary>Debt/loan comparators between two named factions - see RequireFactionDebt. Needs no
    /// relationshipTargetKey (unlike requireKojoVariables), since it isn't scoped to any character.</summary>
    public List<RequireFactionDebt> requireFactionDebts = new List<RequireFactionDebt>();
}
