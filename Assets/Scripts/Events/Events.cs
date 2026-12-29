using UnityEngine;
using System.Collections.Generic;
using Newtonsoft.Json;

[System.Serializable]
public class Masterlist_Event : MonoBehaviour
{
    public static Masterlist_Event Instance { get; private set; }
    public Index_Events Events = new Index_Events();

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
        DontDestroyOnLoad(gameObject);
    }
}

[System.Serializable]
public class Index_Events : I_IndexMergeable, I_IndexHasID, I_SerializationCallbackReceiver
{
    public List<Event> list = new List<Event>();
    public List<MissionTracker> quests = new List<MissionTracker>();
    public List<EventChain> chains = new List<EventChain>();

    public void MergeWith(I_IndexMergeable list)
    {
        var l = list as Index_Events;
        if (l == null) return;
        else
        {
            if (l.list != null) this.list.AddRange(l.list);
            if (l.quests != null) this.quests.AddRange(l.quests);
            if (l.chains != null) this.chains.AddRange(l.chains);
        }
    }

    Dictionary<string, Event> ID_Dictionary = new Dictionary<string, Event>();
    Dictionary<string, EventChain> Chain_ID_Dictionary = new Dictionary<string, EventChain>();
    Dictionary<string, MissionTracker> Quest_ID_Dictionary = new Dictionary<string, MissionTracker>();

    public void OnAfterDeserialize()
    {
        foreach (var i in list) i.OnAfterDeserialize();
    }

    public void RegisterAllID(List<string> s)
    {
        s.Add($"Index_Events : registering eventIDs with list length [{list.Count}]");
        foreach (var i in list)
        {
            if (string.IsNullOrEmpty(i.ID)) continue;
            if (!ID_Dictionary.TryAdd(i.ID, i)) Debug.Log($"failed to add Index_Events id [{i.ID}] due to duplicate");
        }

        // EventManager.Trigger buckets, in list order. Each entry stores the definition registered under its ID (what the
        // ID lookup used to return), so a duplicate ID still runs the registered definition.
        int maxTrigger = 0;
        foreach (EventTrigger t in System.Enum.GetValues(typeof(EventTrigger))) if ((int)t > maxTrigger) maxTrigger = (int)t;
        triggerBuckets = new List<Event>[maxTrigger + 1];
        foreach (var i in list)
        {
            if (i.trigger <= EventTrigger.None || string.IsNullOrEmpty(i.ID) || !ID_Dictionary.TryGetValue(i.ID, out var registered)) continue;
            int t = (int)i.trigger;
            if (t >= triggerBuckets.Length) continue;
            (triggerBuckets[t] ??= new List<Event>()).Add(registered);
        }
        BuildDuelIndex();

        s.Add($"Index_Events : registering questIDs with list length [{quests.Count}]");
        foreach (var q in quests)
        {
            if (string.IsNullOrEmpty(q.questID)) continue;
            if (!Quest_ID_Dictionary.TryAdd(q.questID, q)) Debug.Log($"failed to add Index_Events quest id [{q.questID}] due to duplicate");
        }
        BuildQuestWatchIndices();

        s.Add($"Index_Events : registering chainIDs with list length [{chains.Count}]");
        foreach (var c in chains)
        {
            if (string.IsNullOrEmpty(c.chainID)) continue;
            if (!Chain_ID_Dictionary.TryAdd(c.chainID, c)) Debug.Log($"failed to add Index_Events chain id [{c.chainID}] due to duplicate");
        }
    }

    public Event GetByID(string ID)
    { return ID_Dictionary.ContainsKey(ID) ? ID_Dictionary[ID] : null; }

    static readonly List<Event> NoEvents = new List<Event>();
    List<Event>[] triggerBuckets = new List<Event>[0];

    /// <summary>Events with this trigger in list order (built by RegisterAllID). Shared - do not modify.</summary>
    public List<Event> GetByTrigger(EventTrigger trigger)
    {
        int i = (int)trigger;
        return i >= 0 && i < triggerBuckets.Length && triggerBuckets[i] != null ? triggerBuckets[i] : NoEvents;
    }

    readonly Dictionary<(string card, string trigger), List<Event>> duelEvents = new();
    readonly List<Event> generalDuelEvents = new();

    // Only use mandatory, side-effect-free leading checks. Other mod definitions
    // must still compete in registration order, including for unknown keys.
    static string DuelKeyPart(Event_CharaCondition condition, string key)
    {
        if (condition == null || condition.requireKojoVariable != null || condition.requireFactionDebt != null ||
            condition.charaReq != null || condition.selfRelationshipRequirement != null) return null;
        var p = condition.parameters;
        return p != null && p.Count >= 3 && p[0] == "appendStringEquals" && p[1] == key ? p[2] : null;
    }

    void BuildDuelIndex()
    {
        duelEvents.Clear();
        generalDuelEvents.Clear();
        foreach (var def in GetByTrigger(EventTrigger.OnDuelEffect))
        {
            var checks = def.SelfValidator?.chara_conditions;
            if (checks != null && checks.Count >= 2 &&
                DuelKeyPart(checks[0], "duelCardId") is string card &&
                DuelKeyPart(checks[1], "duelTrigger") is string trigger)
            {
                var key = (card, trigger);
                if (!duelEvents.TryGetValue(key, out var bucket))
                    duelEvents.Add(key, bucket = new List<Event>(generalDuelEvents));
                bucket.Add(def);
                continue;
            }
            generalDuelEvents.Add(def);
            foreach (var bucket in duelEvents.Values) bucket.Add(def);
        }
    }

    public IReadOnlyList<Event> GetDuelCandidates(string card, string trigger) =>
        duelEvents.TryGetValue((card, trigger), out var bucket) ? bucket : generalDuelEvents;

    public EventChain GetChainByID(string ID)
    { return ID != null && Chain_ID_Dictionary.TryGetValue(ID, out var c) ? c : null; }

    [JsonIgnore] public Dictionary<string, MissionTracker> AllQuests
    {
        get { return Quest_ID_Dictionary; }
    }

    public MissionTracker GetQuestByID(string ID)
    { return Quest_ID_Dictionary.ContainsKey(ID) ? Quest_ID_Dictionary[ID] : null; }

    // Startup reverse indices for QuestOverrideService: only quests that define at least one chara_overrides
    // entry are indexed, so unrelated KojoVariable / debt mutations are O(1) dictionary misses.
    List<MissionTracker> questsWithOverrides = new List<MissionTracker>();
    Dictionary<string, List<MissionTracker>> questsByKojoVar = new Dictionary<string, List<MissionTracker>>();
    Dictionary<string, List<MissionTracker>> questsByDebt = new Dictionary<string, List<MissionTracker>>();
    List<MissionTracker> questsWithDailyVars = new List<MissionTracker>();

    [JsonIgnore] public List<MissionTracker> QuestsWithOverrides => questsWithOverrides;
    [JsonIgnore] public List<MissionTracker> QuestsWatchingDailyVars => questsWithDailyVars;

    public List<MissionTracker> GetQuestsWatchingKojoVar(string varID)
    {
        if (string.IsNullOrEmpty(varID)) return null;
        return questsByKojoVar.TryGetValue(varID, out var list) ? list : null;
    }

    public List<MissionTracker> GetQuestsWatchingDebt(string borrowerFactionID, string lenderFactionID)
    {
        if (string.IsNullOrEmpty(borrowerFactionID) || string.IsNullOrEmpty(lenderFactionID)) return null;
        return questsByDebt.TryGetValue(borrowerFactionID + "||" + lenderFactionID, out var list) ? list : null;
    }

    void BuildQuestWatchIndices()
    {
        questsWithOverrides.Clear();
        questsByKojoVar.Clear();
        questsByDebt.Clear();
        questsWithDailyVars.Clear();

        foreach (var q in Quest_ID_Dictionary.Values)
        {
            if (q == null || !QuestHasAnyOverrides(q)) continue;
            questsWithOverrides.Add(q);
            IndexQuestRequirements(q, q.prerequisiteRequirements);
            IndexQuestStages(q, q.stages);
        }
    }

    static bool QuestHasAnyOverrides(MissionTracker quest)
    {
        if (HasNonEmptyOverrides(quest.chara_overrides)) return true;
        return StagesHaveAnyOverrides(quest.stages);
    }

    static bool StagesHaveAnyOverrides(List<QuestStage> stages)
    {
        if (stages == null) return false;
        for (int i = 0; i < stages.Count; i++)
        {
            var stg = stages[i];
            if (stg == null) continue;
            if (HasNonEmptyOverrides(stg.chara_overrides)) return true;
            if (StagesHaveAnyOverrides(stg.stages)) return true;
        }
        return false;
    }

    static bool HasNonEmptyOverrides(Dictionary<string, QuestCharaOverride> dict)
    {
        if (dict == null || dict.Count == 0) return false;
        foreach (var kvp in dict)
        {
            if (kvp.Value != null && kvp.Value.OverrideMask != QuestOverrideType.None) return true;
        }
        return false;
    }

    void IndexQuestStages(MissionTracker quest, List<QuestStage> stages)
    {
        if (stages == null) return;
        for (int i = 0; i < stages.Count; i++)
        {
            var stg = stages[i];
            if (stg == null) continue;
            IndexQuestRequirements(quest, stg.chara_requirement);
            IndexQuestStages(quest, stg.stages);
        }
    }

    void IndexQuestRequirements(MissionTracker quest, Dictionary<string, List<QuestCharaRequirement>> reqMap)
    {
        if (reqMap == null) return;
        foreach (var kvp in reqMap)
        {
            var reqs = kvp.Value;
            if (reqs == null) continue;
            for (int i = 0; i < reqs.Count; i++)
            {
                var req = reqs[i];
                if (req == null) continue;

                if (req.requireKojoVariables != null)
                {
                    for (int j = 0; j < req.requireKojoVariables.Count; j++)
                    {
                        var kv = req.requireKojoVariables[j];
                        if (kv == null || string.IsNullOrEmpty(kv.variableID)) continue;
                        if (!questsByKojoVar.TryGetValue(kv.variableID, out var list))
                        {
                            list = new List<MissionTracker>();
                            questsByKojoVar[kv.variableID] = list;
                        }
                        if (!list.Contains(quest)) list.Add(quest);
                        if (kv.isDailyVariable && !questsWithDailyVars.Contains(quest))
                            questsWithDailyVars.Add(quest);
                    }
                }

                if (req.requireFactionDebts != null)
                {
                    for (int j = 0; j < req.requireFactionDebts.Count; j++)
                    {
                        var dr = req.requireFactionDebts[j];
                        if (dr == null || string.IsNullOrEmpty(dr.borrowerFactionID) || string.IsNullOrEmpty(dr.lenderFactionID)) continue;
                        var key = dr.borrowerFactionID + "||" + dr.lenderFactionID;
                        if (!questsByDebt.TryGetValue(key, out var list))
                        {
                            list = new List<MissionTracker>();
                            questsByDebt[key] = list;
                        }
                        if (!list.Contains(quest)) list.Add(quest);
                    }
                }
            }
        }
    }
}

/// <summary>
/// An event chain: started on one character by a low-frequency event (StartEventChain Result) with its first event and
/// timer; each chain event then decides what comes next (SetChainNext) or ends it (EndEventChain). One chain per
/// (chainID, self) at a time - see EventManager.ActiveEventChain. events lists the event IDs that belong to the chain
/// (only those can be scheduled in it); they should use trigger None so no regular trigger runs them.
/// </summary>
public class EventChain
{
    public string chainID = "";
    public List<string> events = new List<string>();
}

public enum APKojoMode { SuccessOnly, None, Always, MilestonesOnly }

public enum EventTrigger
{
    /// <summary>
    /// This event will not be run by trigger
    /// </summary>
    None,
    OnCampaignStart,
    OnEnterRoom,
    OnDialogue,
    OnDialogue_Options,
    OnDailyUpdate,
    /// <summary>
    /// Every in-game hour on every character, after its womb/labor tick (Character_Trainable.Observer_GlobalHour).
    /// Keep self conditions cheap - this is checked for every character each hour.
    /// </summary>
    OnHourlyUpdate,
    /// <summary>
    /// Every day change on the player, before any day update runs (scr_System_Time.UpdateSingleDay).
    /// </summary>
    OnDayChange,
    /// <summary>
    /// Player-picked permission event of the dialogue menu (tab_dialogue.Button_PermissionEvent). Every event of this
    /// trigger gets a button (text = event ID, tooltip = "eventID_tooltip"); invalid ones stay visible, disabled, with
    /// their failed conditions appended to the tooltip (EventUtility.Diagnose).
    /// </summary>
    OnDialogue_Permissions,
    /// <summary>
    /// Fired when a committed duel card effect emits a semantic trigger (EraDuelEvents.TryStartTrigger).
    /// Events match via SelfValidator (appendStringEquals on duelCardId / duelTrigger) and select participants
    /// strictly within duel-scoped TargetValidators (ScopeWithinRef on duelSource, duelTargets, duelOwner,
    /// duelOpponent, duelFieldFemales, duelFieldMales, duelAll).
    /// </summary>
    OnDuelEffect
}
/// <summary>
/// Ordered, 3 first are considered member of faction, and the rest is not (temp visitor / prisoner)
/// </summary>
public enum Manageable_GuestStatus
{
    Manager,
    Member,
    Hidden,
    Visitor,
    Prisoner,
    None
}

public enum TargetScope
{
    None,
    BaseID_Unrestricted,
    /// <summary>
    /// Resolves scr_System_CampaignManager.current.CurrentTarget directly (the character the
    /// player is currently interacting with), independent of self's room. Ignores extraScopeArguments.
    /// </summary>
    CurrentTarget,
    AllCharaInSelfRoom,
    AllCharaInSelfRoom_ExcludeSelf,
    AllCharaInSelfRoom_AllowParty,
    ScopeWithinRef,
    ScopeInRoomExceptRef,
    /// <summary>
    /// Every member of faction extraScopeArguments[0] currently holding MemberType extraScopeArguments[1]
    /// in that faction (e.g. a hospital's current patients), filtered by chara_conditions.
    /// </summary>
    FactionMembersWithMemberType,
    /// <summary>
    /// Every member of a faction, filtered by chara_conditions (e.g. on-shift doctors by staff tag, across all their
    /// shift MemberTypes). extraScopeArguments[0] = factionID, or "@selfTempHome" (self's temporary home faction, e.g.
    /// the hospital a patient is admitted to) / "@selfActiveFaction" (self's currently active faction) /
    /// "@selfHomeFaction" (self's first home by priority - the temporary one if any) / "@selfHomeFactionStrict" (self's
    /// permanent home, never the temporary one) / "@selfWorkFaction" (self's first work faction).
    /// </summary>
    FactionMembers,
    /// <summary>
    /// The characters self has a relationship with whose relationship type (bio, social or personal, either direction)
    /// is one of extraScopeArguments (relationship type IDs, e.g. relationship_friend; none = any relationship),
    /// filtered by chara_conditions. Walks self's own relationship list only - pair with stopAtMaxTargetCount to stop
    /// early on a long list.
    /// </summary>
    SelfRelationships,
    /// <summary>
    /// The character whose RefID is stored in self's own permanent kojo variable extraScopeArguments[0] (written via
    /// SetSelfKojoVariable with a "$refkey.refID$" value - e.g. ErAV's erav_debt_last_victim), filtered by
    /// chara_conditions. Variable absent = nothing bound (normal). Variable present but no such character = nothing
    /// bound plus a warning, so the event's own fallback branch can handle the broken reference visibly.
    /// </summary>
    RefID_FromSelfKojoVariable,
    /// <summary>
    /// Members of the current (active or locked) party of the first character in Targets[extraScopeArguments[0]] - the
    /// characters of that key excluded - optionally only those holding MemberType extraScopeArguments[1] there (or a
    /// descendant of it), filtered by chara_conditions. E.g. ["party", "membertype_hidden"] = the hidden cast an intro
    /// put into an MIA party (AddToPartyHidden). Exploration results with an event checking such a scope are not rolled
    /// while it misses its minTargetCount (ExpeditionUtility.CheckCast).
    /// </summary>
    PartyMembersOfRef,
    /// <summary>Unique actor with the saved campaign role tag in extraScopeArguments[0], regardless of location.</summary>
    CampaignRole_Unrestricted
}

public class EventScope_Target
{
    public List<string> refKeys = new List<string>();
    public TargetScope baseScope = TargetScope.None;
    public List<string> extraScopeArguments = new List<string>();
    /// <summary>
    /// SelfRelationships only: a relationship counts only when one of its types (biological / personal / social, the
    /// acquaintance fallback included) carries one of these tags (RelationshipType.tags - e.g. "rel_positive"); with
    /// extraScopeArguments (type IDs) both must hold. Empty = no tag needed.
    /// </summary>
    public List<string> requireRelationshipTags = new List<string>();
    public List<Event_CharaCondition> chara_conditions = new List<Event_CharaCondition>();
    public int minTargetCount = -1;
    public int maxTargetCount = -1;
    /// <summary>
    /// Allow event and limit target selection to maxTargetCount even if scoped target count is higher
    /// </summary>
    public bool pickAmongValidTargets = false;
    /// <summary>
    /// With maxTargetCount set: the scope's candidates are walked in random order and the search stops as soon as
    /// maxTargetCount valid targets are found (the rest are never validated, and "too many" never fails) - for scopes
    /// over long lists (SelfRelationships, big factions).
    /// </summary>
    public bool stopAtMaxTargetCount = false;
    /// <summary>
    /// Order the scope's candidates are tried in ("" = as the scope lists them, random with stopAtMaxTargetCount):
    /// "friendliness" = self's Character_Relationship.Friendliness_Raw toward each, highest first (no relationship = 0;
    /// ties in random order). With stopAtMaxTargetCount the top valid ones are taken; with pickAmongValidTargets the top
    /// maxTargetCount instead of a random pick.
    /// </summary>
    public string orderBy = "";
    /// <summary>
    /// return true if pickAmongValidTargets and validtargetcount > maxTargetCount
    /// </summary>
    public bool mustHaveMoreValidTargets = false;
    /// <summary>
    /// Allow event to go on if minTargetCount is disrespected. No effect on other scopes
    /// </summary>
    public bool allowEventOnMinTargetCountMiss = false;
}
/// <summary>
/// Allowed chara_conditions parameters:<br/>
/// -> see EventUtility.isValid(Event.Event_CharaCondition r<br/><br/>
/// If baseScope is target generation, then check the following<br/>
/// -> see 
/// </summary>
/// <summary>
/// One action package for an option's tooltip. Options with apSuccessLabel also use this configuration to run the AP.
/// doer / receiver are target keys ("self" = event self); the option's bindTargetKey resolves to its bound character.
/// receiver_conditions: the preview is left out when the receiver fails one (e.g. wouldDeflate - the act won't run).
/// </summary>
public class EventAPPreview
{
    // Event-local COM chosen by an earlier question. Other AP settings belong to this stage.
    public string comKey = "";
    public EventAPPreview Copy() => (EventAPPreview)MemberwiseClone();
    public string doer = "";
    public string receiver = "";
    public string com = "";
    public List<Event_CharaCondition> receiver_conditions = new List<Event_CharaCondition>();
    /// <summary>The run passes forceAccept (ExecuteAPOnSingleChara): say so instead of letting the rate read as a refusal chance.</summary>
    public bool forceAccept = false;
    /// <summary>Executable options use ordinary AP costs unless this override is set.</summary>
    public bool ignoreStatCost = false;
    /// <summary>Optional minimum doer stamina fraction (0..1, e.g. 0.5 = 50%). Checked when validating/selecting this option AP.</summary>
    public float minDoerStaminaPercent = 0f;
    public int repeat = 1;
    // Optional event-local repeat count for actions sampled across several rounds.
    public string repeatKey;
    // Optional physical volume in ml and display name for volume-scaled actions such as pseudo-birth (<= 0 / empty falls back to active baby or racial foetus).
    public float volume = 0f;
    public string objectName = "";
    public string requiredClimax = "";
    /// <summary>"grant" grants missing permissions, "skip" elides the checks and "request" asks normally.
    /// Executable options default to normal requests. For preview-only options this describes the scripted executor.</summary>
    public string permissions = "none";
    /// <summary>An alternative to the previous preview. Executable options always use the first valid configuration.</summary>
    public bool orPrevious = false;
    /// <summary>Executable options: who requests the act (its master). "" = the event self (default), "none" = nobody
    /// (self-initiated), else a target key - e.g. the doer's key for an act between NPCs the event self does not order.</summary>
    public string requester = "";
    /// <summary>Allows sandbox-style sex auto-undress (AutoUndressUtility): covering/occupying non-locked clothing
    /// does not block validation and is removed automatically right before the act executes.</summary>
    public bool autoUndress = false;
    /// <summary>Allows upgrade COMs (e.g. com_sex_P_missionary_force) to run outside an ongoing base COM in Job_Sex_Group.</summary>
    public bool ignoreRequireExisting = false;
    /// <summary>When true, each iteration in ExecuteAPOnSingleChara randomly chooses between the base COM and any valid COM.upgrades (treating the base COM as existing).</summary>
    public bool allowUpgrade = false;
    /// <summary>Extra context tags injected onto the AP's doer/receiver/COM EPs (e.g. "raped", "rape", "forced", "hypnotised", "timestop").</summary>
    public List<string> doerTags;
    public List<string> receiverTags;
    public List<string> comTags;
    /// <summary>Override first-experience kojo base ID ("" = default "OnFirstExperience", "none" = suppress first-exp kojo while keeping mechanical loss).</summary>
    public string firstExpKojoID = "";
    /// <summary>When true, inhibits mechanical first-experience loss on this AP.</summary>
    public bool preventFirstExperience = false;
}

/// <summary>
/// A permission request an option makes, previewed on its tooltip (Options.permissionPreviews,
/// EventUtility.BuildAPPreviewTooltip): already held, or the request decision the dialogue menu shows
/// (PermissionService.RequestTooltip - pass/fail, unmet requirements, lifetime). granter / holder are target keys
/// ("self" = event self); the option's bindTargetKey resolves to its bound character. Tooltip only - the option's
/// Results make the request (acceptsPermissionRequest + GrantPermission ... Request).
/// </summary>
public class EventPermissionPreview
{
    public string granter = "";
    public string holder = "";
    public string permission = "";
}

public class Event_CharaCondition
{
    public List<string> parameters = new List<string>();
    /// <summary>
    /// If requireKojoVariable.appendStringKey is set, the currently-scoped variable's value is stored
    /// into the owning EventInstance.AppendStrings under that key (once a relationship is resolved,
    /// regardless of whether the requirement passes) — queryable via $key$ substitution in event text,
    /// the same way QuestUtility stores requireKojoVariables.appendStringKey values for quest text.
    /// </summary>
    public RequireKojoVariable requireKojoVariable = null;
    /// <summary>
    /// Which bound refKey (from EventInstance.Targets) to resolve the Character_Relationship against
    /// when validating requireKojoVariable. "self" resolves the character's own self-relationship.
    /// </summary>
    public string relationshipTargetKey = "self";

    /// <summary>
    /// Debt/loan comparator between two named factions - see RequireFactionDebt. Needs no
    /// relationshipTargetKey (unlike requireKojoVariable), since it isn't scoped to any character.
    /// </summary>
    public RequireFactionDebt requireFactionDebt = null;

    /// <summary>
    /// Optional character requirement checked with CharaReqUtility.Validate (no job context), e.g. requireStatusValue
    /// (status severity: sleep deprived, pain...), requireInflatedBodyTags / requireExtremeInflatedBodyTags,
    /// requireUnconscious. Checked before parameters; both must pass when both are set. Note CharaReq defaults
    /// requireConscious and requireAction to true - set them false to test a sleeping / unconscious character.
    /// </summary>
    public CharaReq charaReq = null;

    /// <summary>
    /// Optional requirement on event self's existing relationship toward the checked character. For invitation
    /// candidates, self is the inviter. Uses PeekRelationshipWith (no creation), fails if either endpoint or the
    /// stored relationship is missing, and combines with the other conditions. Does not imply current wakefulness.
    /// </summary>
    public RelationshipRequirement selfRelationshipRequirement = null;

    /// <summary>
    /// Optional trait allow-list: passes if null/empty OR actor Stats.HasTrait(t) for ANY t in requireTraits.
    /// </summary>
    public List<string> requireTraits = null;

    /// <summary>
    /// Optional trait deny-list: fails if actor Stats.HasTrait(t) for ANY t in excludeTraits.
    /// </summary>
    public List<string> excludeTraits = null;

    /// <summary>
    /// If true, requires actor Stats != null and Stats.HasSymptomaticPMS().
    /// </summary>
    public bool requireSymptomaticPMS = false;

    /// <summary>
    /// Optional localization key shown by EventUtility.Diagnose when this condition fails (e.g. on a disabled
    /// OnDialogue_Permissions button). Supports $name$ (the checked character). Empty = generic description.
    /// </summary>
    public string invalidTooltip = "";
}
public class Event : I_SerializationCallbackReceiver
{
    public string ID = "";
    /// <summary>
    /// Optional inline header template or localization key. Supports $eventID$, $currentTime$, $location$, $actorNames$,
    /// and event text variables such as $party.name$ and $party.room_name$.
    /// </summary>
    public string showEventHeader = "";
    public bool allowDuplicate = true;
    public int cooldownTime = 0;
    public bool cooldownRestrictSelf = false;
    public bool cooldownRestrictTarget = true;
    /// <summary>
    /// When true, an active cooldown only blocks a new attempt if it matches on all enabled
    /// restrictions (self AND target) rather than any one of them (self OR target).
    /// </summary>
    public bool cooldownRestrictAND = false;

    /// <summary>
    /// When true, EventManager.CheckConflict will NOT auto-register this event's cooldown the moment
    /// it starts - the cooldown still exists (cooldownTime/restrict fields still gate future attempts
    /// via hasCooldown), but something in this event's own Results must explicitly call the
    /// AddCooldown executor to actually register it. Use this when the cooldown should depend on how
    /// the event resolves (e.g. only apply on refusal) rather than always applying on start.
    /// </summary>
    public bool manualCooldown = false;

    /// <summary>
    /// Acceptance bonuses this event gives the commands it builds and injects itself (e.g. OnAPRefuse_Unprotected's
    /// "let them put the condom on" answers, ActionPackage.SendDemandEvent). Read by the code that builds the command;
    /// the bonus goes to the deciding side named there, with explanation as its tooltip reason.
    /// </summary>
    public List<CommandAcceptanceBonus> commandAcceptanceBonus = null;

    public class CommandAcceptanceBonus
    {
        /// <summary>Commands this bonus applies to.</summary>
        public List<string> comIDs = new List<string>();
        /// <summary>D20 points (+1 = +5%).</summary>
        public int value = 0;
        /// <summary>Localization key of the reason shown with the check's modifiers.</summary>
        public string explanation = "";
    }

    /// <summary>The bonus for comID, or null.</summary>
    public CommandAcceptanceBonus GetCommandAcceptanceBonus(string comID)
    {
        if (commandAcceptanceBonus == null) return null;
        foreach (var bonus in commandAcceptanceBonus)
            if (bonus != null && bonus.comIDs != null && bonus.comIDs.Contains(comID)) return bonus;
        return null;
    }

    /// <summary>
    /// Since there is jump involved, Event itself should not be managing the flow
    /// Event only responsible for query and nothing more
    /// </summary>
    /// 
    public List<EventEntry> events = new List<EventEntry>();


    [JsonProperty("UISpec")] public UISpec UISpec = UISpec.Template();

    /// <summary>
    /// trigger keyword will allow it to be called whenever something happens
    /// </summary>
    public EventTrigger trigger = EventTrigger.None;

    /// <summary>
    /// Only consulted when a trigger dispatch runs in exclusive/single-match mode (see
    /// EventManager.Trigger(chara, trigger, exclusive:true), currently used by OnDialogue).
    /// Highest priority among validated candidates wins. A generic fallback event should set
    /// this well below 0 (e.g. -1000) so any more specific event beats it.
    /// </summary>
    public int priority = 0;

    //
    public EventScope_Self SelfValidator = new EventScope_Self();

    public class EventScope_Self
    {
        public List<Event_CharaCondition> chara_conditions = new List<Event_CharaCondition>();
        public List<RoomCondition> room_conditions = new List<RoomCondition>();
    }

    public class RoomCondition
    {
        public List<string> parameters = new List<string>();
        /// <summary>Passes if room.isRoomPrivate and player (RefID 0) owns the room.</summary>
        public bool isPlayerPrivateRoom = false;
        /// <summary>Passes if self owns the room.</summary>
        public bool isSelfRoomOwner = false;
        /// <summary>Passes if self does not own the room.</summary>
        public bool notSelfRoomOwner = false;
        /// <summary>Passes if room is private or has at most 2 awake noticing occupants.</summary>
        public bool isQuietOneOnOne = false;
    }



    public class GenerationParameters
    {
        public string factionTemplate = "";
        public string mergeFactionKey = "";
        public List<GenEncounter> encounterTemplates = new List<GenEncounter>();



        public List<GenNPCs> charaTemplate = new List<GenNPCs>();
        /// <summary>
        /// Inventory will only be generated if factionTemplate successfully generated a party
        /// </summary>
        public List<ItemEntry> factionInventory = new List<ItemEntry>();

        public class GenNPCs
        {
            public string baseID = "";
            public List<string> refKeys = new List<string>();
            /// <summary>
            /// MemberType ID (e.g. "membertype_member", "membertype_prisoner"), resolved via
            /// MasterList.MapPlans.GetByID_MemberType. Was Manageable_GuestStatus.
            /// </summary>
            public string status = FactionUtility.MemberTypeID_Member;
        }

        public class GenEncounter
        {
            public Dictionary<string, int> encounterWeights = new Dictionary<string, int>();
            public List<string> frontlineKeys = new List<string>();
            public List<string> supportKeys = new List<string>();
            /// <summary>
            /// MemberType ID (e.g. "membertype_member", "membertype_prisoner"), resolved via
            /// MasterList.MapPlans.GetByID_MemberType. Was Manageable_GuestStatus.
            /// </summary>
            public string status = FactionUtility.MemberTypeID_Member;

            [JsonIgnore]
            public bool isValid
            { get { return this.encounterWeights.Count > 0; } }

            [JsonIgnore]
            public string GetRandEntry
            {
                get
                {
                    return Utility.WeightedRandInDict(this.encounterWeights);
                }
            }
        }

        public EventScope_Target scopeReplacer = new EventScope_Target();
        public bool allowScope = false;
    }

    


    public EventEntry GetEntryWithLabel(string label)
    {
        if (label == "") return this.events.Count > 0 ? this.events[0] : null;
        if (jumpLabels.ContainsKey(label)) return jumpLabels[label];
        else return null;
    }

    public EventEntry GetEntryAfter(EventEntry entry)
    {
        int index = entry == null || !this.events.Contains(entry) ? 0 : this.events.IndexOf(entry) + 1;
        if (index >= this.events.Count) return null;
        else if (index > 0 && entry.isLast) return null;
        return this.events[index];
    }

    Dictionary<string, EventEntry> jumpLabels = new Dictionary<string, EventEntry>();
    public void OnAfterDeserialize()
    {
        foreach (var ev in this.events) if (ev.label != "") jumpLabels.Add(ev.label, ev);
    }


    public List<GenerationParameters> TargetGeneration = new List<GenerationParameters>();
    public List<EventScope_Target> TargetValidators = new List<EventScope_Target>();


    public abstract class EventEntry : I_hasPortrait
    {
        [JsonIgnore] public virtual string Name { get { return label; } }

        public string label = "";
        public bool isLast = false;
        public string nextEventID = "";
        public string nextEntryLabel = "";
        /// <summary>Optional localized outcome summary for expedition logs; independent of the displayed scene line.</summary>
        public string expeditionSummary = "";

        [JsonProperty("UISpec")] public UISpec UISpec = UISpec.Template();

        [JsonIgnore] public List<string> SelfPortraitTag { get { return UISpec.SelfTags; } }
        [JsonIgnore] public List<string> TargetPortraitTag { get { return UISpec.TargetTags; } }


        //public List<Query> queries = new List<Query>();
        //public List<Condition> conditions = new List<Condition>();

        public bool isValid
        {
            get
            {
                // execute every query
                // check every condition
                //
                //foreach(var cond in conditions) if (!cond.isValid()) return false;
                return true;
            }
        }

        public class EventEntry_Line : EventEntry
        {
            public override string Name { get { return line; } }
            public string line = "";
            /// <summary>Optional hover tooltip for this line - same localization-key + $X.Y$ interpolation
            /// treatment as line itself (see scr_System_CampaignManager.AddLog_LineContent), propagated to
            /// the printed line's scr_HoverableText via SetExternalTooltip. Empty means no tooltip.</summary>
            public string tooltip = "";
            public List<Executor> Results = new List<Executor>();
        }

        public class EventEntry_QuestionCommands : EventEntry_Question
        {
            public List<QuestionCommandGroup> commandGroups = new List<QuestionCommandGroup>();
            public string storeKey = "sex";
            public string onSelected = "";
            public string onEmpty = "";
            public string commandLabelPrefix = "";
            public Dictionary<string, string> commandAliases = new Dictionary<string, string>();
            public Dictionary<string, List<string>> commandPortraitTags = new Dictionary<string, List<string>>();

            // Only the copy sent to the log owns choices. Never retain a participant on a definition.
            [JsonIgnore] public List<Options> resolvedOptions;
            public EventEntry_QuestionCommands ForDisplay(List<Options> choices)
            {
                var copy = (EventEntry_QuestionCommands)MemberwiseClone();
                copy.resolvedOptions = choices;
                return copy;
            }
        }

        public class EventEntry_Question : EventEntry
        {
            public override string Name { get { return question; } }
            public string question = "";
            /// <summary>
            /// Optional: key into EventInstance.StoredOptions (e.g. filled by the JoinActiveFaction Result). Those options are
            /// shown first, followed by this question's own options.
            /// </summary>
            public string loadOptionsKey = "";
            /// <summary>Optional: Results appended to every option loaded through loadOptionsKey (run after its onSelect),
            /// e.g. a JumpToLabel to the confirmation line.</summary>
            public List<Executor> loadOptionsResults = new List<Executor>();
            public List<Options> options = new List<Options>();
            /// <summary>
            /// When the event's self is not the player, this question is never shown - the NPC decides on its own
            /// (EventUtility.NpcDecide): a random isDefaultAccept option (loaded ones included), else the isDefaultCancel
            /// option, else the event is terminated with an error log.
            /// </summary>
            public bool npcDecides = false;

            [JsonIgnore]
            public Options Default
            {
                get
                {

                    foreach (var i in options) if (i.isDefaultCancel) return i;
                    return options.Count > 0 ? options[0] : null;
                }
            }
        }

        public class EventEntry_InputField : EventEntry
        {
            public override string Name { get { return question; } }
            public string question = "";
            public string defaultFieldValue = "";
            public List<Options> options = new List<Options>();

            [JsonIgnore]
            public Options Default
            {
                get
                {

                    foreach (var i in options) if (i.isDefaultCancel) return i;
                    return options.Count > 0 ? options[0] : null;
                }
            }
        }
        public class EventEntry_Branch : EventEntry
        {
            public List<Options> options = new List<Options>();

        }

        /// <summary>
        /// Option class must be a class that serialize from json
        /// text directly serialized, it will need to go through dictionary before display
        /// allow premade string replacers, but at what scope?
        /// anyway since json serialize, it cannot be a delegate
        /// check command validator
        /// self validator and executor will need to read local string data
        /// </summary>
        public class Options : I_hasPortrait
        {
            [JsonIgnore] public bool isCommand, commandReverse, commandPreparation, commandSelectionOnly;
            [JsonIgnore] public string commandFolder, commandName, commandStoreKey, commandDoer, commandReceiver;
            [JsonIgnore] public COM selectedCOM;
            [JsonIgnore] internal string commandAlias, commandRoute;
            [JsonIgnore] internal List<string> commandTags;
            public string option = "";
            /// <summary>
            /// if tooltip key exist as a key in AppendStrings, then take content from appendstring as tooltip
            /// </summary>
            public string tooltip = "";

            public string line = "";
            [JsonProperty("UISpec")] public UISpec UISpec = UISpec.Template();

            [JsonIgnore] public List<string> SelfPortraitTag { get { return UISpec.SelfTags; } }
            [JsonIgnore] public List<string> TargetPortraitTag { get { return UISpec.TargetTags; } }

            public List<Condition> conditions = new List<Condition>();
            public List<Event_CharaCondition> self_chara_conditions = new List<Event_CharaCondition>();
            public Dictionary<string, List<Event_CharaCondition>> target_chara_conditions = new Dictionary<string, List<Event_CharaCondition>>();
            public bool isDefaultCancel = false;
            public bool isDefaultAccept = false;

            /// <summary>
            /// If set, this option is shown once per character in the event's Targets[forEachTargetKey]
            /// instead of once (see EventUtility.ExpandOptions); "$name$" in the option text becomes that
            /// character's name. When picked, the character is bound as Targets[bindTargetKey] before the
            /// option's Results run, so results can refer to "whoever was picked".
            /// </summary>
            public string forEachTargetKey = "";
            public string bindTargetKey = "";
            /// <summary>Runtime only: the character this expanded copy stands for.</summary>
            [JsonIgnore] public Character_Trainable boundTarget = null;

            /// <summary>Runtime only: custom logic run when this option is picked, before its Results (e.g. set on options
            /// built by a MemberJoinHandler and loaded through EventEntry_Question.loadOptionsKey).</summary>
            [JsonIgnore] public System.Action<EventInstance> onSelect = null;
            /// <summary>Runtime only: when set, the option is invalid (drawn disabled) and this localization key is
            /// appended to its tooltip as the reason.</summary>
            [JsonIgnore] public string disabledReasonKey = "";
            /// <summary>Runtime only: pre-formatted disabled tooltip text (used in preference to disabledReasonKey).</summary>
            [JsonIgnore] public string disabledReasonText = "";
            /// <summary>Runtime only: whether this option is disabled by either disabledReasonKey or disabledReasonText.</summary>
            [JsonIgnore] public bool IsDisabled { get { return !string.IsNullOrEmpty(disabledReasonKey) || !string.IsNullOrEmpty(disabledReasonText); } }
            /// <summary>
            /// Optional localization key appended to the option's tooltip only while the option is invalid (its
            /// conditions fail - EventUtility.isValid) - the authored "why it's greyed out" for a fixed option.
            /// </summary>
            public string invalidTooltip = "";
            /// <summary>When true, ExpandOptions omits this option whenever EventUtility.isValid returns false.</summary>
            public bool hideIfInvalid = false;
            /// <summary>Optional AppendStrings key: when it holds non-empty text (e.g. SetJoinablePrivacyActionName's block reason),
            /// ExpandOptions shows this option disabled with that text as the reason (after hideIfInvalid - it stays visible).</summary>
            public string disabledReasonAppendKey = "";
            /// <summary>Action packages this option runs, previewed on its tooltip (acceptance, DC, permission consequence).</summary>
            public List<EventAPPreview> apPreviews = new List<EventAPPreview>();
            /// <summary>When set, the previews configure the AP itself. Results run once before the attempt.</summary>
            public string apSuccessLabel = "";
            public string apFailureLabel = "";
            // A successful segment re-enters this branch until its lines run out.
            // An empty first key uses the preceding line.
            public string[] apSegmentLines;
            // Null inherits the trigger's defaults. Each selected option is one reporting block.
            public bool? apLogOncePerBlock;
            /// <summary>Retain this option's AP output and participant portraits under the entry label.</summary>
            public bool apSilent;
            public APKojoMode? apKojoMode;
            internal bool LogOnce(EventTrigger trigger) => apLogOncePerBlock ?? (trigger == EventTrigger.OnDuelEffect);
            internal APKojoMode KojoMode(EventTrigger trigger) => apKojoMode ??
                (trigger == EventTrigger.OnDuelEffect ? APKojoMode.SuccessOnly : APKojoMode.Always);
            public string apSegmentCountKey;
            internal (int start, int count) SegmentRange(EventInstance owner)
            {
                if (apSegmentLines == null) return default;
                if (string.IsNullOrEmpty(apSegmentCountKey)) return (0, apSegmentLines.Length);
                return owner.AppendStrings.TryGetValue(apSegmentCountKey, out var values) && values.Count == 2
                    && int.TryParse(values[0], out int count) && int.TryParse(values[1], out int start)
                    && start >= 0 && count >= 0 && start <= apSegmentLines.Length - count ? (start, count) : default;
            }
            [JsonIgnore] public bool RunsAP => !string.IsNullOrEmpty(apSuccessLabel);
            /// <summary>Permission requests this option makes, previewed on its tooltip (held, or the request decision).</summary>
            public List<EventPermissionPreview> permissionPreviews = new List<EventPermissionPreview>();

            public Options CloneForTarget(Character_Trainable target)
            {
                var copy = (Options)MemberwiseClone();
                copy.boundTarget = target;
                return copy;
            }




            /// <summary>
            /// What should this do ?
            /// Validator should already be called before this point
            /// so if we reach this stage
            /// all validator already passed
            /// 
            /// results do need to be dirrerents as they could apply to different things
            /// so each have their scope
            /// also different type of executor may not coexist ?
            /// such as 2 jump execution should not..
            /// or at least, they are pased sequentially
            /// so if 2nd jump has its own conditons passed it will overwrite first?
            /// 
            /// 
            /// </summary>
            public List<Executor> Results = new List<Executor>();


           
        }

        public class Executor
        {   // handle a single result
            [JsonIgnore] internal bool stopAtFirstClimax;
            [JsonIgnore] internal bool allowLimitWithoutClimax;
            [JsonIgnore] internal float birthVolume;
            [JsonIgnore] internal string birthObjectName;
            [JsonIgnore] internal List<string> injectedDoerTags;
            [JsonIgnore] internal List<string> injectedReceiverTags;
            [JsonIgnore] internal List<string> injectedCOMTags;
            [JsonIgnore] internal string firstExpKojoID;
            [JsonIgnore] internal bool preventFirstExperience;
            public List<Condition> conditions = new List<Condition>();
            public ExecutionType Type = ExecutionType.None;
            public List<string> arguments = new List<string>();
            /// <summary>LaunchJob only: typed job ("$type") copied for every launch - must implement I_EventLaunchedJob.</summary>
            public Job jobTemplate = null;
            /// <summary>ApplyPartyOutfit only: the outfit (pieces by item baseID, variants allowed) set as the party outfit.</summary>
            public OutfitSet outfit = null;

            public bool isValid()
            {
                foreach (var condition in conditions) if (!condition.isValid()) return false;
                return true;
            }
        }

        public enum ExecutionType
        {
            None,

            /// <summary>
            /// [string eventID, string labelID]
            /// </summary>
            JumpToLabel,

            /// <summary>
            /// [string rel_self, string rel_target, string kojoID, string storeIntoAppendID,
            /// optional string storeMode ("replace" default | "append" | "keep")]
            /// </summary>
            GetKojoEntry,

            /// <summary>
            /// [string rel_self, string rel_target, string kojoID_fromAppendStrings, string storeIntoAppendID,
            /// optional string storeMode ("replace" default | "append" | "keep")]
            /// </summary>
            GetKojoEntryFromAppendStrings,

            /// <summary>
            /// [self/targetkey, isdaily, stringkey, value]
            /// </summary>
            SetSelfKojoVariable,
            /// <summary>
            /// [selfkey, targetKey, isdaily, stringkey, value]
            /// </summary>
            SetRelKojoVariable,
            /// <summary>
            /// [self/targetkey, isdaily, stringkey, value]
            /// </summary>
            ModSelfKojoVariable,
            /// <summary>
            /// [selfkey, targetKey, isdaily, stringkey, value]
            /// </summary>
            ModRelKojoVariable,
            /// <summary>
            /// [selfkey, isdaily, stringkey]
            /// </summary>
            RemoveSelfKojoVariable,
            /// <summary>
            /// [selfkey, targetkey, isdaily, stringkey]
            /// </summary>
            RemoveRelKojoVariable,

            /// <summary>
            /// Persists event actor RefID(s) into QuestStateDatabase for a quest refKey and immediately refreshes the quest.
            /// [questID, questRefKey, sourceEventKey ("self" or event target refKey), optional mode ("replace" default | "append")]
            /// </summary>
            BindQuestTarget,

            /// <summary>
            /// Clears persisted RefID(s) from QuestStateDatabase for a quest (or one refKey) and immediately refreshes the quest.
            /// [questID, optional questRefKey (empty = clear all saved targets for questID)]
            /// </summary>
            ClearQuestTarget,

            EventEnd,
            /// <summary>
            /// [self/targetkey, autoQuitJob?, typefilter]
            /// </summary>
            InterruptAP,
            /// <summary>
            /// [StatusID, value]
            /// </summary>
            ModStatusValue,
            ModStatEXValue,
            WakeUp,
            /// <summary>[scopeKey, BodyEquipLayer, Revealing, bool armor, optional bool requireChange=false].
            /// With requireChange, succeeds only if at least one equipped garment was actually removed.</summary>
            Undress,
            /// <summary>
            /// [string eventID, string selfLabel, string targetLabel, (int cooldownTime)] - registers a cooldown against
            /// eventID's own cooldownTime (unless overridden)/cooldownRestrictSelf/cooldownRestrictTarget/cooldownRestrictAND,
            /// using selfLabel/targetLabel (each "self" or an owner.Targets key) as the self/target pair.
            /// Meant for events with manualCooldown=true, where the cooldown should only be applied on
            /// a specific outcome (e.g. refusal) rather than automatically on start.
            /// </summary>
            AddCooldown,
            ExecuteCallback,
            /// <summary>
            /// same as ExecuteCallback, but will return true even if callback not found
            /// </summary>
            ExecuteCallbackPermissive,
            /// <summary>
            /// [callbackKey], if exist, branch true
            /// </summary>
            ExistCallbackID,
            FlushLogs,
            ExistAppendStrings,
            /// <summary>
            /// [string appendStringKey, bool visibletoAll]
            /// <br/>This will be recorded in owner.Self's room
            /// </summary>
            FlushAppendStrings,
            /// <summary>
            /// Flush raw event.message.exp and already-finalized event.message.messages_exp into screen, then clear both.
            /// <br/>Will save climax and message into event.self's room, if available<br/>
            /// [optional bool wipeCLIMAXMSG]
            /// </summary>
            FlushMessageExpAll,

            /// <summary>
            /// This should only be used by debug, as printing kojo message for AP is not supposed to happen (only printing exp and message is expected)
            /// </summary>
            FlushMessageAll,
            /// <summary>
            /// [] <br/>
            /// will also interrupt all existing Job and AP (that's a given)
            /// </summary>
            LeaveRoom,
            /// <summary>
            /// [Self/targetlabel, eventid, eventlabel, originalSelfLabel]
            /// </summary>
            StartEvent,
            /// <summary>
            /// [string targetKey, string comTag, Memory_Response forceResponse]
            /// <br/>Will first check if FindJoinableAP_Callback exist, and skip all internal validation and run that instead
            /// </summary>
            TryJoinTargetJob,
            /// <summary>
            /// [string targetKey, string comTag, Memory_Response forceResponse]
            /// <br/> will store query result into [callbacks FindJoinableAP_Callback]
            /// <br/> will skip validation if callback exists
            /// </summary>
            FindJoinableAP,
            /// <summary>
            /// require Targets containing scopeKeys: teamA_frontline, teamA_backline, teamB_frontline, teamB_backline
            /// </summary>
            StartCombat,
            /// <summary>
            /// [A Self/targetlabel, B targetlabel, allowChara, allowHostile, allowKill, allowTransfer ]<br/>
            /// Will search the appropriate (most active) faction among A and B and initiate exchange. <br/>
            /// If cannot find A and if self is player, will initiate trade using Player's homefaction
            /// </summary>
            FactionExchangeInventory,
            /// <summary>[targetKey, optional prepareForEvent=false] Restore stat bars. Opt-in preparation also
            /// disrupts sleep in the event output context and clears aftermath and transient climax blockers.
            /// Only the explicitly resolved targets are changed; ordinary recovery keeps statuses intact.</summary>
            FullRecovery,
            FullHPRecovery,
            /// <summary>
            /// [A victimlabel, MIA_faction, kidnapExplorationID, kidnapMessage, kidnapStatus] 
            /// </summary>
            PartyMIA,
            /// <summary>
            /// [A victimlabel, B hostilelabel, kidnapExplorationID, kidnapMessage, kidnapStatus] 
            /// </summary>
            PartyKidnap,
            /// <summary>
            /// [targetLabel]
            /// </summary>
            TerminateExpedition,
            ResetExpedition,
            /// <summary>
            /// [rapistLabel, nonrapistLabel, partyRoomFactionLabel, durationMinutes, restrictTags, timerEndEventID, timerEndEventLabel, expLogString] <br/>
            /// </summary>
            StartSexJobInParty,
            /// <summary>
            /// [string doersKey, string receiverKey, string COMID, optional int repeatCount = 1, optional bool ignoreStatCost = false,
            /// optional bool forceAccept = false, optional string permissionMode = "none", optional string outputMode = "full"] <br/>
            /// ignoreStatCost / forceAccept must be valid bool strings and permissionMode none / grant / skip / request ("" = none)
            /// when supplied; invalid values fail before movement.
            /// outputMode (EventUtility.OutputMode*): "full" ("" too) = result kojo + EXP; "kojoOnly" = result kojo only - EXP is
            /// still granted but not shown nor fed to an AP batch / the event's EXP summary (e.g. NPC pairs the player watches);
            /// "withCheck" = full plus the package's DC result line (ActionPackage.CheckResultText, bonus tooltip) ahead of the kojo.
            /// The last package's result kojo (ActionPackage.ResultKojo) goes into this call's collector and prints with its
            /// final flush, ahead of the EXP. Inside an EntryResultsSilent batch it is suppressed with the rest.
            /// forceAccept: every EP of the package is accepted instead of rolling acceptance (package-only, like ignoreStatCost);
            /// requirements and the execution-time pair DC still apply.
            /// permissionMode "grant": each round, after validation and before execution, every permission the package is missing
            /// is granted (PermissionGrantSource.Event) - Normal or today's Temporary as the pair's relationship allows
            /// (PermissionService.ResolveGrantType) - and printed. Low-consciousness granters are skipped. The act then runs with permission.
            /// permissionMode "skip": permission rules are not checked for this package (ActionPackage.SkipPermissions) - no missing
            /// permission, no acceptance penalty, no Hard gate, no trust loss, no demand, nothing granted (requester grants included).
            /// permissionMode "request": the in-act request phase a player command runs (RequestMissingPermissions), which event
            /// packages otherwise skip - each able granter is asked for each missing requestable permission, decided by the
            /// relationship (no roll); accepted = granted with [id]_Granted kojo, refused = [id]_Refused kojo and the act is
            /// judged without it. The kojo go into this executor's collector, in order with the event.
            /// True bypasses only this package's stat-cost affordability and debit (including interaction energy).
            /// Anatomy, clothing, readiness, other requirements, difficulty, resource/item costs, EXP, climax stamina
            /// and mechanical aftermath remain active. No stat restoration or aftermath clearing, including coma.
            /// Child/followup APs default to false unless explicitly opted in; shared COM definitions are unchanged.
            /// Each key must resolve to exactly one non-null character, distinct from the other side.
            /// Event-only restriction; player-facing group COMs are unchanged. Stops on invalid AP.
            /// Checks all participants for climax after each execution, but does not stop on climax or stagnation.
            /// Accumulates numeric EXP until a nonnumeric message triggers a flush; remaining output flushes on exit.
            /// Inside BeginAPExperienceBatch, numeric output waits for an explicit FlushMessageExpAll or batch end; narration still flushes.
            /// Stores each side's key_climaxed as "true" or "false", as with ExecuteSexAPOnSingleCharaTillClimax.
            /// True only when all requested executions completed. repeatCount must be positive.
            /// </summary>
            ExecuteAPOnSingleChara,
            /// <summary>
            /// [doers, receivers, locationKey]
            /// </summary>
            ExecuteAPOnFurniture,

            CheckRelationship,

            /// <summary>
            /// [refKeys...], e.g. ["self", "kanade", "kanon"] <br/>
            /// Resolves each refKey via owner.Self ("self") or owner.Targets[refKey], skipping any refKey
            /// that fails to resolve (or resolves to a null actor), then calls FindRelationshipWith in both
            /// directions between every pair of resolved actors - seeds/initializes relationships between
            /// event actors the same way Manageable.AddToFaction does for new faction members.
            /// </summary>
            InitializeRelationshipsBetween,

            /// <summary>
            /// [from, to, itemID, count, bool logIntoEventMessage]<br/>
            /// from/to are target scopeKeys (or "self"), resolved to the actor's active faction/party
            /// </summary>
            TransferItemByKey,

            /// <summary>
            /// [string fromFactionID, string toFactionID, string itemID, int count, bool logIntoEventMessage]
            /// </summary>
            TransferItemByFactionID,

            /// <summary>
            /// [string borrowerFactionID, string lenderFactionID, string debtClassID, string currencyItemID,
            /// int principal] - creates (or tops up, if one already exists - see TradeManager.AddDebt) a
            /// real Obligation_Debt on borrowerFactionID's own TradeManager, owed to lenderFactionID.
            /// Interest/cadence/payment events all come from debtClassID's DebtClassDef (Index_MapPlan.
            /// debtClasses/GetByID_DebtClassDef), authored once and reused across however many individual
            /// loans reference it, rather than repeated inline on every AddDebtObligation call. No
            /// auto-charged installment is set (principal repayment is manual-only, via a future
            /// RepayDebtExtra-driven action) - matches the "pay principal at your own pace" narration this
            /// was built for (ErAV's Kanon debt).
            /// </summary>
            AddDebtObligation,

            /// <summary>
            /// [string factionInitID] - instantiates the given factionInit (MapPlan) if not already present in the
            /// campaign's faction registry, then rebuilds map pathing. No-op if the faction already exists.
            /// </summary>
            InitializeFaction,

            /// <summary>
            /// [target, basestringID]
            /// </summary>
            LogMemoryEntry,

            /// <summary>
            /// [string refkey, string description, string appendkey, bool mergeWithAll] <br/>
            /// Builds one Memory_Entry per resolved target directly from description (unlike LogMemoryEntry,
            /// which fabricates an empty description and relies on the fallback single-MemInstance print) and
            /// a MemInstance joining every string under owner.AppendStrings[appendkey]. If mergeWithAll, the
            /// entry bypasses the normal merge checks so it can fold into an existing mergeable entry (e.g. the
            /// one already logged for the command in progress); otherwise it merges only by the usual rules,
            /// or stands alone with the given description as fallback.
            /// </summary>
            LogMemoryEntryWithAppend,

            /// <summary>
            /// [string scopeKey, string factionID, string memberTypeID, bool setAsTemp, bool overwriteExisting] <br/>
            /// Resolves scopeKey to a list of characters (via owner.Targets, or "self" for owner.Self) and sets
            /// their home faction (or temporary home faction if setAsTemp) to factionID with the given member type.
            /// overwriteExisting is optional (default false): if false, a character already managed by the target
            /// faction is left untouched.
            /// </summary>
            SetHomeFaction,

            /// <summary>
            /// [string scopeKey, string factionID, string memberTypeID, bool highPriority, bool overwriteExisting] <br/>
            /// Resolves scopeKey to a list of characters and adds factionID to their work factions with the given
            /// member type. If highPriority, the faction (new or existing) is moved to the front of the character's
            /// work faction list; otherwise a new entry is appended and an existing one keeps its position.
            /// overwriteExisting is optional (default false): if false, a character already managed by the target
            /// faction keeps their current member type (only the ordering, per highPriority, is still applied).
            /// scopeKey may also be "selfAndFollowers": owner.Self plus everyone following them (the player's party
            /// members, when owner.Self is the player).
            /// </summary>
            SetWorkFaction,


            /// <summary>
            /// [string targetID, bool logmessage] <br/>
            /// find target faction instance and flag it as hiddenOnWorldMap = false
            /// logmessage is optional. if present and true, then add a message "$faction_name$ can now be explored"
            /// </summary>
            RevealFaction,

            /// <summary>
            /// [optional string imagePath] - sets/clears the currently active event background image; empty or omitted argument clears it
            /// </summary>
            SetBGImage,

            /// <summary>
            /// [string tagFilter, bool deleteObject, bool fullDeflate, string deflateStringkey, string kojoStringKey, optional string memoryStringKey, optional string scopeKey="self"] <br/>
            /// Calls the scope's single non-null character's DeflateInternal; true if any deflation happened.
            /// memoryStringKey is the same as deflateStringkey's messages but without $name$, meant to be fed into
            /// LogMemoryEntryWithAppend's appendkey to log the deflation into the owner's own memory.
            /// </summary>
            DeflateInternal,

            /// <summary>
            /// [string refkey, string bodyTag, bool fullDeflate, optional string appendKey] <br/>
            /// resolves refkey against owner.Self ("self") or owner.Targets[refkey] (e.g. "doer"/"receiver"), then calls
            /// each resolved character's SwallowInternal(fullDeflate, bodyTag, owner.message.exp) — moving swallowable
            /// contents from that body part into the deeper organ its tag_directionIn leads to (e.g. mouth -> stomach),
            /// logging any experience gained from a successful swallow into owner.message.exp. fullDeflate mirrors
            /// DeflateInternal's own argument: true drains everything swallowable (gated by canFullyDeflate), false
            /// only swallows down to the visibly-expanded threshold (gated by canDeflate). Returns true if anyone
            /// swallowed anything. A FlushMessageExpAll (or FlushMessageAll) step is needed afterward in the same
            /// event to actually finalize and display whatever this logged into owner.message.exp.
            /// If appendKey is given, the item tags of everything actually swallowed are added (no duplicates) to
            /// AppendStrings[appendKey] - existing entries are kept, the key is not created when nothing was swallowed.
            /// Branch on them with AppendStringContains (e.g. [appendKey, "cum"]).
            /// </summary>
            SwallowInternal,

            /// <summary>
            /// Always returns false. Used inside a branch option to force it to "fail" after running its earlier
            /// (side-effecting) Results, so the branch always falls through to its next option regardless of
            /// whether those earlier Results actually succeeded.
            /// </summary>
            AlwaysFalse,

            /// <summary>
            /// [string sourceScopeKey, string targetScopeKey, string factionID, optional string requiredSourceMemberTypeID] <br/>
            /// Links every resolved source character to the (first) resolved target character inside factionID
            /// (Manageable.SetMemberLink) - e.g. visitor -> the patient they visit. Both must be members of the
            /// faction; if requiredSourceMemberTypeID is given, sources holding any other MemberType there are
            /// skipped. Each link is typed with the source's current MemberType there. Scope keys resolve like SetWorkFaction ("self", "selfAndFollowers" or an owner.Targets key).
            /// </summary>
            SetMemberLink,

            /// <summary>
            /// [string scopeKey, string factionID, optional string requiredMemberTypeID] <br/>
            /// Removes every resolved character from factionID through their own Character_Factions (work faction
            /// or temporary home; a permanent home faction is never removed by this). If requiredMemberTypeID is
            /// given, characters holding any other MemberType there are left untouched. Removing a character also
            /// drops everyone linked to them in that faction (see Manageable.RemoveFromFaction).
            /// factionID may be "@tempHome": each character's own temporary home faction.
            /// </summary>
            RemoveFromFaction,

            /// <summary>
            /// [string scopeKey, string statusID, float severity, int minDurationMinutes, int maxDurationMinutes, optional string onRemoveEventID] <br/>
            /// Adds (or adds onto) statusID on every resolved character with the given severity and a duration rolled
            /// in [min, max] minutes (-1/-1 = no duration). If onRemoveEventID is given, that event is started on the
            /// character when the status is later removed (see Status_Instance.onRemoveEventID).
            /// </summary>
            AddStatus,

            /// <summary>
            /// [string traderKey, string sellerKeyOrJobOwner] <br/>
            /// Opens the retail trade menu (scr_System_CampaignManager.StartRetailExchange) for the first resolved trader
            /// (keys resolve via EventUtility.TryResolveExecTargets). When sellerKeyOrJobOwner is "jobOwner", buys from the
            /// faction owning the job that launched the event (Result_Event's sourceJobRef, else trader.CurrentJob);
            /// otherwise buys from the first resolved seller's CurrentlyActiveFaction.
            /// Default paying faction is the trader's HomeFactions[0].
            /// </summary>
            StartRetailTrade,

            /// <summary>
            /// [string traderKey, string sellerKeyOrJobOwner] <br/>
            /// Same as StartRetailTrade, but the menu opening is queued via scr_UpdateHandler.AddEventCallback instead of
            /// run immediately, so it happens after the owning entry's line (itself queued the same way) is displayed.
            /// Trader, seller faction and payer are still resolved at execution time.
            /// </summary>
            StartRetailTradeCallback,

            /// <summary>
            /// [string storeKey, string candidatesKey, string factionRefKey, string memberTypeID, optional string errorStringKey] <br/>
            /// Asks memberTypeID's MemberJoinHandler (Manageable.BuildJoinOptions) for the options of joining the active root
            /// faction of the first character resolved from factionRefKey (e.g. the staff member being talked to), offered to
            /// the characters resolved from candidatesKey (TryResolveExecTargets: "self", "selfAndFollowers" or a target key).
            /// The ready-made options are stored in EventInstance.StoredOptions[storeKey] (loaded by a question's
            /// loadOptionsKey). If none are returned and the handler gave a reason, its localized text is stored in
            /// AppendStrings[errorStringKey] (shown via $errorStringKey$). "$memberType$" in an option's text becomes
            /// memberTypeID's display name. Always returns true.
            /// </summary>
            JoinActiveFaction,

            /// <summary>
            /// [string storeKey] - true if EventInstance.StoredOptions[storeKey] holds at least one option (branch check).
            /// </summary>
            ExistStoredOptions,

            /// <summary>
            /// Same arguments and storage as JoinActiveFaction, but asks memberTypeID's MemberLeaveHandler
            /// (Manageable.BuildLeaveOptions) for the options of leaving that faction.
            /// </summary>
            LeaveActiveFaction,

            /// <summary>
            /// [string scopeKey, string mode, optional string followupEventID] <br/>
            /// Delivers babies of every resolved character (Character_Trainable.GiveBirth) - mode "intense": the baby in
            /// intense labor (natural birth, e.g. from Labor_Contraction); mode "all": every baby in any labor stage
            /// (C-section). followupEventID (default PregnancyEnd_Birth) is run on the mother. A following sibling then
            /// gets a short intense stage. True if anyone was delivered.
            /// </summary>
            GiveBirth,

            /// <summary>
            /// [string scopeKey] <br/>
            /// Runs Character_Trainable.TickLabor() on every resolved character (e.g. from Labor_OnRestBegin when a
            /// resting command starts, so ready early labor enters intense labor immediately instead of waiting for
            /// the hourly tick). Always true when scopeKey resolves.
            /// </summary>
            TickLabor,

            /// <summary>
            /// [string chainID, string eventID, int delayMinMinutes, int delayMaxMinutes] <br/>
            /// Starts event chain chainID (Index_Events.chains) on owner.Self: eventID (one of the chain's events) runs
            /// after a delay rolled in [min, max]. False if the chain/event is unknown or the chain is already active on self.
            /// </summary>
            StartEventChain,

            /// <summary>
            /// [string chainID] - ends event chain chainID on owner.Self. Always true.
            /// </summary>
            EndEventChain,

            /// <summary>
            /// [string chainID, string eventID, int delayMinMinutes, int delayMaxMinutes] <br/>
            /// From an event run by chain chainID only: schedules the chain's next event (one of its events) after a delay
            /// rolled in [min, max]. A chain event that finishes without SetChainNext or EndEventChain ends the chain.
            /// Always true (a refused request is only logged), so it never makes a branch option fall through.
            /// </summary>
            SetChainNext,

            /// <summary>
            /// [string role=scopeKey, ...] + jobTemplate <br/>
            /// Copies the executor's jobTemplate, binds each role to the characters resolved from its scope key
            /// (TryResolveExecTargets: "self", "selfAndFollowers" or a target key; e.g. "patient=self", "doctor=doctor")
            /// through I_EventLaunchedJob.BindRoles, then registers the job. A key that does not resolve (e.g. an optional
            /// target nobody matched) gives an empty role. False if the template is missing or the job refuses the binding.
            /// </summary>
            LaunchJob,

            /// <summary>
            /// [string scopeKey, optional string jobTypeName] <br/>
            /// Terminates every job that opts in (I_EventTerminableJob) and involves a resolved character - their current
            /// job, or a specially tracked job matching them (I_RequireSpecialTracker, e.g. a patient who is not an actor).
            /// jobTypeName (class name, e.g. "Job_CSection") limits it to that job type. True if any job was terminated.
            /// </summary>
            TerminateJob,

            /// <summary>
            /// [string targetKey, string rankTrackID, string marketFactionID, string adviceAppendKey, string rankNameAppendKey,
            /// optional string studioFactionID] <br/>
            /// Rank evaluation of the first character in targetKey (RankUtility.TryPromote): promotes her to the next level
            /// of rankTrackID if its requirements are met. Release / earnings requirements read marketFactionID's release
            /// registry (the clientele provider - every seller counts); studio conditions read studioFactionID.
            /// AppendStrings[rankNameAppendKey] = her rank name afterwards; AppendStrings[adviceAppendKey] = one line per
            /// requirement (unmet ones highlighted) when not promoted. True only if promoted - branch on it.
            /// Faction arguments accept a faction ID, "@selfHome" or "@selfActiveFaction" (EventUtility.ResolveFactionArg).
            /// </summary>
            EvaluateRank,

            /// <summary>
            /// [string studioFactionID, string rankTrackID, string adviceAppendKey, string rankNameAppendKey] <br/>
            /// Same as EvaluateRank, for the selling faction's own rank (RankUtility.TryPromoteStudio).
            /// </summary>
            EvaluateStudioRank,

            /// <summary>
            /// [string factionID, float delta] <br/>
            /// Permanently adds (or removes) sales renown of that faction (SalesManager.AddRenown, capped by its rank).
            /// </summary>
            ModStudioRenown,

            /// <summary>
            /// [string factionID, string clienteleID (empty = all), float delta] <br/>
            /// Temporary market share bump (SalesManager.BumpMarketShare) - fades back toward the renown target daily.
            /// </summary>
            ModMarketShare,

            /// <summary>
            /// [string sellerFaction, string providerFactionID, string clienteleID, optional float commission (0..1),
            /// optional float startingShare, optional PaymentCadence cadence, optional bool isPublic (default true)] <br/>
            /// isPublic false = sells privately: no renown, no renown-driven market share, no studio rank from this clientele.<br/>
            /// Lets sellerFaction sell into one clientele of providerFactionID (SalesManager.GrantAccess); granting again
            /// updates the link (e.g. a new commission). Sales are recorded in the provider's release registry and the
            /// provider receives the commission. sellerFaction accepts "@selfHome" / "@selfActiveFaction".
            /// </summary>
            GrantClienteleAccess,

            /// <summary>
            /// [string sellerFaction, string providerFactionID, string clienteleID] <br/>
            /// Removes a runtime-granted access link (template links stay).
            /// </summary>
            RevokeClienteleAccess,

            /// <summary>
            /// [string storeKey, string candidateKey, string memberTypeTag] <br/>
            /// Join-by-tag counterpart of JoinActiveFaction: for the first character resolved from candidateKey
            /// (TryResolveExecTargets), asks every revealed, reachable faction that lists a MemberType carrying memberTypeTag
            /// (MemberType.Tags) in its joinableMemberTypes for the options of joining as it
            /// (FactionJoinUtility.BuildReachableJoinOptionsByTag), disabled ones included (tooltip = reason; a faction that
            /// offers nothing but gives a reason, e.g. full, appears as one disabled option). Stored in
            /// EventInstance.StoredOptions[storeKey] (loaded by a question's loadOptionsKey). Always returns true.
            /// </summary>
            JoinReachableFactionsByTag,

            /// <summary>
            /// [string storeKey, string candidateKey, string memberTypeTag, optional string heldAppendKey] <br/>
            /// Leave counterpart of JoinReachableFactionsByTag: for the first character resolved from candidateKey, the leave
            /// options (the MemberType's leaveHandler) of every faction where they hold a MemberType carrying memberTypeTag
            /// (FactionJoinUtility.BuildHeldLeaveOptionsByTag), stored in EventInstance.StoredOptions[storeKey]. If
            /// heldAppendKey is given, AppendStrings[heldAppendKey] = the held memberships as text ("(MemberType) at (faction)").
            /// Branch on ExistStoredOptions. Always returns true.
            /// </summary>
            LeaveHeldFactionsByTag,

            /// <summary>
            /// [string offerDefID, int dayOffset, optional int startHour (-1 = the def's), optional int hours (-1 = the def's),
            /// optional string answer ("now" | "dayUpdate" - default)] <br/>
            /// Posts a recreation offer (RecreationOfferDef - WorldPlan.AllRecreationOffers) on today + dayOffset, optionally at
            /// another start/length than the def's (RecreationUtility.PostOffer). answer "now": every NPC who sees it answers in
            /// their next late pass (RecreationUtility.AnswerImmediatePosts); "dayUpdate": at the next day update, like any
            /// post (NPCs book new activities only then). Saved (RecreationBoard.eventOffers); after a load it waits for the
            /// day update. False if the def is unknown.
            /// </summary>
            AddRecreationOffer,

            /// <summary>
            /// [string scopeKey, string factionID, int dayOffset, int startHour (-1 = this hour, "next" = the next full hour,
            /// "param:&lt;key&gt;" = the absolute start hour in Parameters[key] - dayOffset ignored), int hours,
            /// optional string templateID, optional string flags, optional string onCancelledEventID, optional string inviteKey] <br/>
            /// inviteKey: its first character is invited into the first session role they qualify for, instead of that
            /// role's search (e.g. the doctor the player booked with). "host" flag: the player hosts the session too.
            /// Books a recreation visit for every resolved character (RecreationUtility.SetEventBooking): locked (never
            /// moved by the planner, only cancelled). templateID = an offer def ID or a MemberType ID, giving the visit's
            /// commands and the MemberType the character acts under there. flags: "|"-separated "wakeForIt" (a sleeping
            /// character's sleep is cut to end at the start) / "overrideWork" (takes even work hours) / "forbidCancel" (the
            /// player can't ask them to cancel it - also set when the template's own forbidCancel is) / "solo" (invites
            /// nobody - otherwise the booked NPC invites others along per the template's invite spec, like a planned
            /// visit; the player never invites). The booking remembers this event's ID as who arranged it. Planned bookings in
            /// the way are moved or cancelled. factionID "@home" = each character's priority home; their own home/work
            /// factions may be booked. True if anyone was booked.
            /// </summary>
            SetRecreationBooking,

            /// <summary>
            /// [string scopeKey, optional string factionID ("" = any), optional string when ("now" | "today" | "all", default "all")] <br/>
            /// Cancels recreation bookings of every resolved character (RecreationUtility.CancelBookings): the one under
            /// way, those under way or starting today, or every one not ended. Each fires its onCancelledEventID.
            /// True if anything was cancelled.
            /// </summary>
            CancelRecreationBooking,

            /// <summary>
            /// [string storeKey, string candidateKey, string selectedParamKey] <br/>
            /// For the first character resolved from candidateKey: one option per recreation booking not ended yet
            /// (RecreationUtility.BuildCancelOptions - tooltip = who arranged it; forbidCancel ones disabled), stored in
            /// EventInstance.StoredOptions[storeKey]. Picking one sets Parameters[selectedParamKey] = the booking's absolute
            /// start hour (read by AcceptBookingCancelRequest / CancelSelectedBooking). Branch on ExistStoredOptions. Always true.
            /// </summary>
            ListCancellableBookings,

            /// <summary>
            /// [string candidateKey, string askerKey, string selectedParamKey] <br/>
            /// Whether the first character of candidateKey agrees to cancel the booking picked through ListCancellableBookings
            /// when the first character of askerKey asks (Character_Relationship.AcceptBookingCancelRequest, candidate's
            /// relationship toward the asker). False if either character or the booking is missing - branch on it.
            /// </summary>
            AcceptBookingCancelRequest,

            /// <summary>
            /// [string candidateKey, string selectedParamKey, optional string resultAppendKey] <br/>
            /// Cancels the booking picked through ListCancellableBookings at the player's request
            /// (RecreationUtility.CancelByRequest - quiet: daily report only, no booking-change notice event; refused for a
            /// forbidCancel booking). AppendStrings[resultAppendKey] = the cancelled booking's line. True if cancelled.
            /// </summary>
            CancelSelectedBooking,

            /// <summary>
            /// [string storeKey, string bookerKey, string providerKey, string factionID, string templateID, int hours, string selectedParamKey] <br/>
            /// For the first characters of bookerKey / providerKey: one option per start hour from the next full hour to the
            /// end of tomorrow at which booker can book templateID ("house:&lt;activityID&gt;") at factionID ("@home") for
            /// `hours` hours with the provider free too (RecreationUtility.BuildAppointmentSlotOptions - only free slots),
            /// stored in EventInstance.StoredOptions[storeKey]. Picking one sets Parameters[selectedParamKey] = its absolute
            /// start hour - book it with SetRecreationBooking start "param:&lt;selectedParamKey&gt;". Branch on
            /// ExistStoredOptions. Always true.
            /// </summary>
            ListAppointmentSlots,

            /// <summary>
            /// [string sourceKey, string destKey, optional string mode ("replace" default | "add")] <br/>
            /// Copies the characters of sourceKey (TryResolveExecTargets: "self", "selfAndFollowers" or a target key) into
            /// owner.Targets[destKey] of the same event - e.g. ["self", "victim"] so that self can also be addressed by a
            /// target key. "add" appends to an existing destKey, skipping characters already in it. Results run after the
            /// owning entry's text is interpolated, so call it in an entry before the one using destKey. False if sourceKey
            /// resolves to nobody (destKey is then left untouched).
            /// </summary>
            CopyTargets,

            /// <summary>
            /// [A victimlabel, MIA_faction, kidnapExplorationID, kidnapMessage, kidnapStatus] <br/>
            /// PartyMIA for a character that may not be in any party (e.g. taken from home): a victim in an active or locked
            /// party goes exactly the PartyMIA way (incl. MIA -> MIA transfer); otherwise a new party of MIA_faction is created
            /// and the victims are kidnapped into it without a source party (EventUtility.Kidnap with victimsFaction null,
            /// which records the kidnap time on the victims' home factions directly).
            /// </summary>
            CharaMIA,

            /// <summary>
            /// [string scopeKey, optional string factionID] <br/>
            /// Teleports every resolved character to the main exit of factionID (faction ID, or empty = the character's
            /// priority home - FactionManager.HomeFactions[0], the temporary home if any). Interrupts the current job. Only moves the character, party membership is untouched: to bring
            /// back an MIA captive, call it BEFORE ReleaseFromMIA (releasing the last captive deletes the MIA party's room).
            /// True if anyone was moved.
            /// </summary>
            TeleportToFaction,

            /// <summary>
            /// [string scopeKey] <br/>
            /// Releases every resolved character from their locked (MIA) party: completes the party's expedition when the last
            /// non-temporary captive leaves (removeOnComplete), unlocks and removes them from the party (an empty non-player party
            /// deletes itself, see Manageable_Party.CleanupDetection), clears their kidnap time and resets their job. Does not
            /// move them - TeleportToFaction first. True if anyone was released.
            /// </summary>
            ReleaseFromMIA,

            /// <summary>
            /// [string storeKey, string id1, float weight1, string id2, float weight2, ...] <br/>
            /// Rolls one id by weight and stores it as AppendStrings[storeKey] = [id] (replacing any value; also usable in
            /// text as $storeKey$). Entries with a weight &lt;= 0 or an unreadable weight are skipped. False if nothing valid
            /// was given. Branch on the result with AppendStringEquals.
            /// </summary>
            RollWeighted,

            /// <summary>
            /// [string storeKey, string value] - true if AppendStrings[storeKey] contains value. Put it first in a branch
            /// option's Results so a mismatch falls through to the next option (e.g. after RollWeighted).
            /// NOTE: an option runs ALL its Results even after one fails (the option only counts as failed), so never put an
            /// action with side effects after it in the same option - jump to a label that does the action instead.
            /// </summary>
            AppendStringEquals,

            /// <summary>
            /// [string key, string content] - true if the list in AppendStrings[key] contains content (a membership check
            /// over a multi-entry list, e.g. the item tags SwallowInternal collects). Same branching rules as
            /// AppendStringEquals: put it first in a line-less option, then JumpToLabel.
            /// </summary>
            AppendStringContains,

            /// <summary>
            /// [string storeKey, string establishmentFactionID, string memberTypeID, string templateID,
            /// optional int count (default 1), optional bool allowReuse (default true)] <br/>
            /// Borrows count fallback workers holding memberTypeID (a valid, non-parent MemberType) at the establishment
            /// (FallbackWorkerManager.RequestOnDemand). If the establishment's pool doesn't supply that MemberType yet, it is
            /// added as an event-requested role. allowReuse: free workers of the role are lent first, whatever template made
            /// them, and new ones are generated from templateID only when none is free; false = always new ones. No cap.
            /// Adds them to Targets[storeKey] (appending to an existing key). They are woken but stay in the pool room - move
            /// them with MoveToTargetRoom. Every path that requested workers must end with ReleaseFallbackWorker. False if
            /// fewer than count could be lent (the ones lent are still stored - release them on the error path).
            /// </summary>
            RequestFallbackWorker,

            /// <summary>
            /// [string scopeKey] <br/>
            /// Sends every pooled fallback worker resolved from scopeKey straight back to their pool room and parks them
            /// (FallbackWorkerManager.ReleaseToPool); anyone else is left alone. True if anyone was released.
            /// </summary>
            ReleaseFallbackWorker,

            /// <summary>
            /// [string moversKey, string anchorKey] <br/>
            /// Moves every character resolved from moversKey into the room the first character of anchorKey is in
            /// (TryResolveExecTargets for both - "self" works). Interrupts their current job and wakes dormant movers.
            /// True if anyone was moved.
            /// </summary>
            MoveToTargetRoom,

            /// <summary>
            /// [string scopeKey, optional bool discardOutput=false] <br/>
            /// Wakes every sleeping character resolved from scopeKey (TryResolveExecTargets - "self" works) the way a
            /// disturbed sleep ends: the sleep still owed becomes chara_status_sleep_deprived, so afterwards the sleep node
            /// puts them back to bed while it is still their sleep time (Character_Trainable.DisruptSleep). Unlike WakeUp
            /// (self only, no sleep debt). discardOutput isolates and discards only this wake's presentation, not mechanics.
            /// True if every resolved character is awake afterwards.
            /// </summary>
            DisruptSleep,

            /// <summary>
            /// [string scopeKey, optional string layer = "None" (all)] <br/>
            /// Character_Trainable.Redress for everyone resolved from scopeKey: their own unworn clothes (inventory, taken-off
            /// items first) go into EMPTY slots; nothing worn is replaced. After ReleaseFromMIA this puts back what she wore
            /// when taken (the MIA outfit was virtual and is gone), keeping items an event put on her. True if anyone resolved.
            /// </summary>
            Redress,

            /// <summary>
            /// [string scopeKey, string experienceID, string appendKey] <br/>
            /// Writes how much experienceID the first character of scopeKey gained since her MIA snapshot (current count -
            /// count at kidnap, Character_Trainable.MIASnapshot) into AppendStrings[appendKey] for $appendKey$ in text.
            /// False if she has no snapshot.
            /// </summary>
            StoreMIAExperienceGain,

            /// <summary>
            /// [string storeKey, string targetRefKey, string memberTypeID, string templateID,
            /// optional int count (default 1), optional bool allowReuse (default true)] <br/>
            /// Like RequestFallbackWorker, but chooses a random non-null character from targetRefKey ("self" works)
            /// and requests from the world resolved from that character's current room. False if no local world resolves.
            /// Workers stay in their pool until MoveToTargetRoom; release them with ReleaseFallbackWorker on every exit.
            /// </summary>
            RequestFallbackWorkerFromLocalWorld,

            /// <summary>
            /// [string doersKey, string receiverKey, string COMID, int maxIterations, string requiredClimaxKey, optional bool ignoreStatCost = false,
            /// optional bool forceAccept = false, optional string permissionMode = "none"] <br/>
            /// ignoreStatCost, forceAccept and permissionMode have the same semantics as ExecuteAPOnSingleChara;
            /// malformed bools fail before movement. It does not restore stats, clear coma/aftermath, bypass readiness,
            /// waive resource/item costs, suppress climax stamina effects, or propagate to child/followup APs.
            /// Both actor keys must be distinct non-null singletons (unlike player-facing group COMs).
            /// Repeats a sex AP until every required participant newly climaxes, the limit is reached,
            /// validation fails, or no unfinished target gains stimulation across five iterations. Required targets may
            /// contain multiple participants. Checks climax on all participants after each execution. Numeric EXP is
            /// accumulated; a nonnumeric message flushes it with the messages, and remaining output flushes on exit.
            /// BeginAPExperienceBatch defers numeric output across APs without suppressing those messages or kojo.
            /// Stores AppendStrings[doersKey + "_climaxed"] and [receiverKey + "_climaxed"] as "true" when any actor
            /// in that scope newly climaxed during this call, otherwise "false". Reset even when validation fails.
            /// True only when every required participant climaxed during this call.
            /// </summary>
            ExecuteSexAPOnSingleCharaTillClimax,

            /// <summary>
            /// [string targetRefKey, string titleID, string descriptionTextID, bool showRoomName,
            /// optional bool createIfMissing = false, optional bool replaceDescription = false,
            /// optional string descriptionSource = argument] <br/>
            /// Updates each target's stored memory whose EndTime exactly matches the current game time, including
            /// merged entries with older storage keys. Localizes/parses the title and supplemental description,
            /// preserves existing interactions, tags and numerical modifiers, and refreshes display caches.
            /// Four arguments append supplemental description and do not create missing memories, as before.
            /// createIfMissing uses AddEntryMSG with the localized/parsed argument description and forbidMerge;
            /// normal merge rules still apply, including unconditional same-EndTime merging.
            /// replaceDescription sets a serialized presentation-only override, not the stored interaction prose: it
            /// replaces an earlier override, and is shown in front of the entry's other description lines (added, never
            /// hiding them - e.g. the expedition log lines mirrored into the memory).
            /// descriptionSource accepts only argument or silentLines (case-sensitive); silentLines snapshots
            /// owner.SilentSink.Lines already captured, excluding the executing Line, falling back to the argument
            /// when absent/blank. Invalid optional bools/sources fail before side effects. Existing target
            /// overrides survive cache refreshes and later merges without appending the merged display narrative.
            /// True if at least one matching entry was updated.
            /// </summary>
            SetMemoryNameOverride,

            /// <summary>
            /// [victimlabel, MIA_faction, expeditionID, message, memberTypeID, featureKeyword... , progressBudget=INTEGER]
            /// CharaMIA with base features plus the trailing literal keywords (distinct). Requires a non-unique def.
            /// Optional progressBudget is a nonnegative integer, allowed once among trailing args, not a feature keyword.
            /// </summary>
            CharaMIAWithFeatures,
            /// <summary>Same arguments as CharaMIAWithFeatures; replaces base features. No trailing keywords = empty features.</summary>
            CharaMIAWithReplacedFeatures,
            /// <summary>PartyMIA with the CharaMIAWithFeatures argument contract and additive instance features.</summary>
            PartyMIAWithFeatures,
            /// <summary>PartyMIA with the CharaMIAWithReplacedFeatures argument contract and replaced instance features.</summary>
            PartyMIAWithReplacedFeatures,

            /// <summary>
            /// [string scopeKey, string partyRefKey] <br/>
            /// Puts every resolved character into the current (MIA) party of the first character of partyRefKey as a hidden
            /// member (MemberType membertype_hidden): moved into the party room, no job dispatch, not counted as an exploring
            /// actor. Used by an intro to keep the clients it requested as the stay's cast - later events scope them with
            /// TargetScope.PartyMembersOfRef. ReleaseFallbackWorker refuses them while they are in the party; pooled ones go
            /// back to their pool when only hidden pool workers are left in the party (Manageable_Party.CleanupDetection).
            /// True if anyone was added.
            /// </summary>
            AddToPartyHidden,

            /// <summary>
            /// [string scopeKey, string classID, float amount, optional string world, optional "key=value"...] <br/>
            /// World reputation (ReputationUtility.Mod): adds amount (may be negative) to the line of ReputationModClass
            /// classID of every resolved character, capped by the class, in world (worldID, "" = resolved from the event:
            /// expedition party's owner, else self's / the first target's location). key=value pairs fill $key$ in the
            /// class description; values and amount may be $tokens$ (ParseEventEntry). True if anything changed.
            /// </summary>
            ModReputation,

            /// <summary>
            /// [int amount] - the event's expedition (its party job) advances amount progress (negative = loses progress),
            /// the same as Result_Faction ExpeditionProgressMod. False without an expedition.
            /// </summary>
            ModExpeditionProgress,

            /// <summary>
            /// [string scopeKey, string itemID, optional int count (default 1), optional string bodyTag] <br/>
            /// Creates count of itemID and has every resolved character consume it at once (Character_Body.ConsumeIngestible
            /// into bodyTag) - e.g. drinks forced on her or on a client. False if the item is not ingestible.
            /// </summary>
            IngestItem,

            /// <summary>
            /// [string scopeKey] + outfit <br/>
            /// Sets the executor's outfit as the party outfit (Manageable_Party.SetOutfit) of every resolved character in
            /// their current party and puts it on right away. Only that party's outfit changes - the character's own
            /// wardrobe is untouched and it ends with the party. The previous party outfit is kept for RevertPartyOutfit.
            /// </summary>
            ApplyPartyOutfit,

            /// <summary>
            /// [string scopeKey] - puts back the party outfit every resolved character had before the last ApplyPartyOutfit
            /// (one level) and wears it. False if there was none.
            /// </summary>
            RevertPartyOutfit,

            /// <summary>
            /// [hour or "from-to" range, ...] - true if the current world hour is listed (a range may wrap past midnight,
            /// e.g. "22-2"). Branch check - put it first in an option, effects in the destination entry.
            /// </summary>
            HourIn,

            /// <summary>
            /// [string scopeKey, string dayKey, string affiliationKey, "label=memberTypeID|memberTypeID", ...] <br/>
            /// For the first resolved character: walks her work memberships; the first whose MemberType matches a group
            /// (MemberType.Matches - parents work) sets AppendStrings[affiliationKey] = that label, and its work module
            /// decides the day: "holiday" (a day off in the faction's world calendar - WorkModuleInit.IsDayOff), else
            /// "offday" (not one of its activeDays), else "workday". No matching membership: affiliation "none", day from
            /// her world's calendar ("holiday") or Saturday/Sunday ("offday"), else "workday". AppendStrings[dayKey] = the
            /// day. Branch with AppendStringEquals. Always true when the character resolves.
            /// </summary>
            ClassifyDay,

            /// <summary>[] Begin a shared, nested result-output batch. Pair with EndEntryResultsSilent before completion.</summary>
            BeginEntryResultsSilent,
            /// <summary>
            /// [eventID (empty = current event), nonempty entryLabel, optional branch option ID (the option field)].
            /// Reuses only Line Results or an explicitly identified Branch option's Results, never its presentation,
            /// selection conditions, callbacks, or control flow. Nested empty IDs refer to the referenced event.
            /// Validates the complete reference tree before effects; ignores JumpToLabel. Maximum depth 32 / 10000 nodes.
            /// Standalone calls create/end an implicit batch; explicit batches share one final attributed EXP summary.
            /// All results run in order and failures accumulate as in option execution. Failure closes the batch.
            /// </summary>
            ExecuteEntryResultsSilent,
            /// <summary>[] End one batch level; outermost end emits the single numeric EXP summary, with no grants.</summary>
            EndEntryResultsSilent,

            /// <summary>[] Begin a nested numeric-only AP output batch; narration and immediate grants are unchanged.
            /// FlushMessageExpAll drains accumulated numeric output without ending the batch. Batch end, AP failure,
            /// exception, termination or event transition flush any remainder.
            /// False branch comparisons do not close the batch.</summary>
            BeginAPExperienceBatch,
            /// <summary>[] End one level; outermost end shows accumulated numeric deltas once, without granting again.</summary>
            EndAPExperienceBatch,

            /// <summary>
            /// [string fromKey, string toKey, RelationshipScoreType score, float amount] (exactly four arguments).<br/>
            /// Resolves keys with TryResolveExecTargets (including "self"). Both lists must be non-null, nonempty,
            /// and contain no null characters; keys must be nonempty, score defined and not None, and amount finite
            /// and parsed with InvariantCulture. Invalid input returns false before any relationship mutation.
            /// Applies from's score toward to once per distinct directed RefID pair in the cross product, skipping
            /// self-pairs. Identical group keys therefore apply every distinct nonself directed pair once.
            /// Uses IncreaseRelationshipWith: amount is a base delta, scaled by each source's normal status and
            /// attitude rules, with normal caps, owner-status gates and maintenance callbacks (silent=false).
            /// Logs into the event's pending message.exp; use the ordinary event EXP flush to display it.
            /// Returns true for valid input even if no nonself pair exists or normal gates prevent a change.
            /// No implicit reverse update: mutual effects require two authored calls with reversed keys.
            /// </summary>
            IncreaseRelationship,

            /// <summary>
            /// [string key, string operator, string value] (exactly three arguments).<br/>
            /// Read-only comparison of the single string in AppendStrings[key] against value, both parsed as
            /// finite doubles with InvariantCulture. Operators: eq, ne, gt, gte, lt, lte (case-sensitive).
            /// Missing keys, null/non-scalar lists, invalid numbers or unsupported operators return false.
            /// Use a guard Branch with a jump to a separate effect node: Results do not short-circuit.
            /// </summary>
            CompareAppendNumber,

            /// <summary>
            /// [string granterKey, string holderKey, string permissionID, optional string grantType ("Normal" | "Temporary")]<br/>
            /// Keys resolve with TryResolveExecTargets ("self" included); applies granter → holder for every distinct
            /// non-self directed pair of the cross product (PermissionService.TryGrant, source Event). Every pair is
            /// checked before any write. Without the relationship prerequisites the grant becomes today's Temporary one.
            /// True when every pair's grant was valid (already granted counts as valid).
            /// </summary>
            GrantPermission,
            /// <summary>
            /// [string granterKey, string holderKey, string permissionID]<br/>
            /// Removes the explicit granter → holder grant record of every distinct non-self directed pair
            /// (PermissionService.TryRevoke). Relationship / pride / service sources are untouched. Every pair is
            /// checked before any write. True when every pair's revoke was valid (nothing to remove counts as valid).
            /// </summary>
            RevokePermission,

            /// <summary>
            /// [string targetKey, string districtID, string leaderMemberTypeID, string memberMemberTypeID, optional string templateID, optional string outKey]<br/>
            /// Builds a new home in a residential district (ResidenceUtility.AssignResidence) for the existing characters
            /// of targetKey (TryResolveExecTargets; first = leader): home faction, one private room each (leader: double
            /// bed first), relationships seeded, new faction ID stored under AppendStrings[outKey]. Generates nobody.
            /// False with nothing created when the district is full or no (given) template has a bedroom per character.
            /// </summary>
            AssignResidence,

            /// <summary>
            /// [string targetKey, string factionID or "$appendKey", string memberTypeID]<br/>
            /// Adds the characters to an existing generated home (ID literal or read from AppendStrings[appendKey]) with a
            /// free private room each. False with nothing changed when there aren't enough free private rooms.
            /// </summary>
            AssignResidenceExisting,

            /// <summary>
            /// [string targetKey, string factionID or "$appendKey", optional int hours]<br/>
            /// Visit pass: the characters may enter the faction's member-only rooms for hours (omitted / below 1 =
            /// permanent) - Character_Factions.GrantVisitPass.
            /// </summary>
            GrantVisitAccess,

            /// <summary>
            /// [string targetKey, string hotelFactionID, string memberTypeID, optional string roomIDPrefix]<br/>
            /// Checks characters into a hotel like its front desk (ResidenceUtility.CheckIntoHotel): temporary home if they
            /// have a home, else permanent home, plus a free private room. Already-guests and characters held by another
            /// temporary home are skipped. False when nobody got a room.
            /// </summary>
            AssignHotelGuest,

            /// <summary>
            /// [string targetKey, string hotelFactionID]<br/>
            /// Checks the characters out of the hotel (ResidenceUtility.CheckOutHotelGuest): a temporary-home guest's stay
            /// ends (room released, back to their own home). A permanent resident is left there - only a new home moves
            /// them. E.g. the guest post's membershipFee.onFailedEventID, with the guest under "target".
            /// </summary>
            CheckOutHotelGuest,

            /// <summary>
            /// [scopeKey, optional reportKey, optional bodyTag...]. Washes the single non-null character's body traces (every
            /// temporary trace off); true only when traces were removed. bodyTags: only that area (a part by its own tags, an
            /// organ by its own or its part's: "head" = face + mouth), none = whole body. reportKey: AppendStrings[reportKey]
            /// gets one string listing what came off ("脸上的X的唾液、…", trace_clean_*), not created when nothing changed.
            /// </summary>
            WashTraces,

            /// <summary>[scopeKey, optional changedKey]. Conscious actors only; wardrobe sleep policy for NPCs,
            /// outer/inner undressing for the player. Returns true only when equipment changed.
            /// changedKey, when supplied, receives only the actors whose equipment changed.</summary>
            PrepareForSleep,

            /// <summary>[op, args...] — Sleep Event Extension runtime actions (SleepSexUtility.Execute).</summary>
            SleepSexAction,

            /// <summary>
            /// [scopeKey, optional reportKey, optional bodyTag...]. Same as WashTraces, but wipes: solid traces off, liquids
            /// dry into their dried mark (no dried mark = off), dried marks stay. Restroom: ["self", key, "lower", "leg"].
            /// </summary>
            WipeTraces,

            /// <summary>
            /// [scopeKey] - applies a prison command's saved choice to every resolved character (PrisonCommand.Resolve,
            /// Docs/Prison/Plan_PrisonRework.md §6), read from the event's AppendStrings: prison_action (imprison / release /
            /// lock / unlock), prison_faction (faction ID), prison_memberType, prison_release (IntoType / SendHome /
            /// Recruit), prison_furniture (furniture job RefID). Run by the package a prison command saves (onResolve).
            /// </summary>
            PrisonResolve,

            /// <summary>
            /// [string targetKey]<br/>
            /// Registers each resolved plug-active character in ExpPlugRegistry and rolls worldChance for each unbound
            /// experience plug to bind against open plugs in the character's world (re-rendering untouched texts on both sides).
            /// </summary>
            BindExpPlugs,

            /// <summary>
            /// [string generatorID, string mode ("own"|"district"|"existing"), string loc1, string loc2, optional string worldID, optional string outKey]<br/>
            /// Generates a household from a registered FactionGenerator template. own: loc1=attachFactionID (or $key), loc2=attachRoomID;
            /// district: loc1=districtID (or $key) or "auto", loc2=optional homeTemplateID; existing: loc1=factionID (or $key), loc2=memberTypeID.
            /// Stores each character under Targets[scopeKey] and the home faction ID under AppendStrings[outKey]. False with nothing created on failure.
            /// </summary>
            GenerateFaction,

            /// <summary>
            /// [string targetKey, string mode ("own"|"district"|"existing"), string loc1, string loc2, optional string worldID, optional string outKey]<br/>
            /// Backward-generates a matching household around the first character of targetKey (matched by baseTemplateID or BaseID
            /// against generatorID / equivalentGeneratorIDs). Moves target into the new home while preserving its work/activity memberships,
            /// binds its unbound experience plugs, and generates the rest of the household around it. Refuses player, fallback/temporary actors,
            /// or characters already in a generated household.
            /// </summary>
            GenerateHouseholdFor,

            /// <summary>[string factionIDOr$AppendKey, string itemID, int count] True when faction.Inventory has at least count of itemID.</summary>
            FactionHasItem,
            /// <summary>[string labelKey, optional bool isDefaultAccept] Appends a no-exchange approve option to StoredOptions[approvalOptionsKey].</summary>
            AddApprovalOption,
            /// <summary>[string storeKey, string labelKey, string payItemID, int payCount, string grantItemID, int grantCount, optional bool isDefaultAccept]
            /// Appends an exchange-only option to StoredOptions[storeKey] (load it with a question's loadOptionsKey): the payer
            /// faction (AppendStrings payerFactionID) pays payItemID x payCount to the venue (venueFactionID) and gains grantItemID x grantCount;
            /// AppendStrings "exchangeResultText" = the localized result (ui_event_exchange_done). Disabled with the reason when the payer can't pay.
/// A non-player payer (no money reserve; never charged - ChargeEntranceFee's rule) gets the grant without paying (ui_event_exchange_granted).</summary>
            AddExchangeOption,
            /// <summary>[string eventAppendKey, optional string labelOr$AppendKey$] Jumps to the event ID stored in AppendStrings[eventAppendKey]; if label is $key$, reads the label from AppendStrings[key].</summary>
            JumpToAppendEvent,
            /// <summary>
            /// [string sourceKey, string destKey, string mode, ...args] <br/>
            /// Filters sourceKey (TryResolveExecTargets) into owner.Targets[destKey] (replaces destKey, even if empty).
            /// Modes: "canAct" (conscious &amp; not timestopped), "passive" (!canAct: timestopped or unconscious/sleeping),
            /// "hasPermission" [permissionID, holderKey], "wouldDeflate" (shower-expellable internal contents),
            /// "exclude" [excludeKey], "player" / "nonPlayer" (is / is not the player). True iff at least one character matched.
            /// </summary>
            FilterTargets,
            /// <summary>
            /// [string queueKey, string destKey] <br/>
            /// Removes the first non-null character from owner.Targets[queueKey] and binds it as singleton owner.Targets[destKey].
            /// False (and clears destKey) when queueKey is missing or empty.
            /// </summary>
            PopFirstTarget,
            /// <summary>[string key, string value] Sets AppendStrings[key] = [value]. Always true.</summary>
            SetAppendString,
            /// <summary>[string key, string delta] Adds finite double delta to AppendStrings[key] (default 0) and stores it with InvariantCulture.</summary>
            ModAppendNumber,
            /// <summary>
            /// [string key, ...] Removes each AppendStrings[key] (missing keys are skipped), so a later ExistAppendStrings
            /// on it is false again. Always true. Use it to reset a key that accumulates (e.g. DeflateInternal's
            /// memoryStringKey) before the same flow runs again in one event.
            /// </summary>
            RemoveAppendStrings,
            /// <summary>
            /// [string ownerKey] <br/>
            /// Self tries to join the privacy action of the first chara in ownerKey (RequestLeaveUtility.TryGetJoinablePrivacyAction -
            /// the exact AP a leave request is about, interaction job or current job). No forced response: the AP's request is rolled
            /// again with self added (both sides' acceptance, permission requests, grants when it runs). Stores the joined command's
            /// kojo_tryjoin / kojo_joined / kojo_join_refused into AppendStrings (always set, empty when missing). True iff self joined.
            /// </summary>
            TryJoinPrivacyAction,
            /// <summary>
            /// [string ownerKey, string appendKey, optional string tooltipKey, optional string blockKey] <br/>
            /// Sets AppendStrings[appendKey] to the display name of the command variant self would join (the privacy action of the
            /// first chara in ownerKey with self added - RequestLeaveUtility.TryGetJoinablePrivacyAction), e.g. as a join option's
            /// text, AppendStrings[tooltipKey] to that joined package's hover tooltip (EventUtility.BuildJoinPreviewTooltip - for an
            /// option's "tooltip") and AppendStrings[blockKey] to why the join is sure to be refused under deterministic rolls, ""
            /// otherwise (for an option's disabledReasonAppendKey). False (keys untouched) when self cannot join it.
            /// </summary>
            SetJoinablePrivacyActionName,
            /// <summary>
            /// [string actorKey, string comID, string storeKey] <br/>
            /// Rolls comID's DifficultyCheck (baseD20Check - usually flagged noAutoRoll, so the package itself never rolled it)
            /// for the first character of actorKey (TryResolveExecTargets, "self" included), with the same skill bonus a solo
            /// package's own roll gets (ActionPackage.CollectPairMods: validUse skills on the command's tags + the command's
            /// DifficultyCheck.SkillBonus_Doer). Natural 20 = CriticalSuccess, natural 1 = CriticalFailure. Stores the Memory_Response name in
            /// AppendStrings[storeKey] (branch with AppendStringEquals: CriticalFailure / Failure / Success / CriticalSuccess),
            /// the check line in [storeKey + "_text"] and the bonus lines in [storeKey + "_tooltip"]. No experience here: the
            /// command's own execution already granted it. False when the actor or the command (with a DC) is missing.
            /// </summary>
            RollCommandDC,
            /// <summary>[string actorKey, string comID, string prefix] Crane machine: fill the 3x3 grid from the owner's prize pool (CraneMachineUtility.Setup). False when empty.</summary>
            CraneSetup,
            /// <summary>[string prefix] Crane machine: sets [prefix]_cell_name; true when the picked cell holds a prize (CraneMachineUtility.CellHasPrize).</summary>
            CraneCellHasPrize,
            /// <summary>[string actorKey, string prefix, "one" | "all"] Crane machine: give one random / every prize of the picked cell to the actor's home faction (CraneMachineUtility.Grab).</summary>
            CraneGrab,
            /// <summary>
            /// [string queueKey, string destKey] <br/>
            /// Like PopFirstTarget, but removes a random non-null character from owner.Targets[queueKey] and binds it as
            /// singleton owner.Targets[destKey] (random 1:1 pairing: pop twice). False (and clears destKey) when empty.
            /// </summary>
            PopRandomTarget,
            /// <summary>
            /// [string storeKey, string targetKey, string selectedKey] <br/>
            /// Change Outfit (Docs/Wardrobe/Plan_FreshenUpChangeOutfit.md §5): for the first character of targetKey, one option
            /// per outfit in their wardrobe (Character_Wardrobe.GetEntries with an outfit, plus the default clothes), stored in
            /// EventInstance.StoredOptions[storeKey] (load with a question's loadOptionsKey). The outfit the schedule wants
            /// now comes first and is the isDefaultAccept (npcDecides picks it); the worn one is marked; an outfit with a piece
            /// the character can't wear is disabled. Picking one sets AppendStrings[selectedKey] = its key. Always true;
            /// branch on ExistStoredOptions.
            /// </summary>
            ListWardrobeOutfits,
            /// <summary>
            /// [string targetKey, string selectedKey, optional string chooserKey] <br/>
            /// Puts the outfit picked through ListWardrobeOutfits (AppendStrings[selectedKey]) on the first character of
            /// targetKey. The wanted option ("#wanted"): Character_Wardrobe.ApplyWanted (an existing assignment stays). The
            /// player: ApplyOutfit (never auto-changed, so nothing to hold it). An NPC with the player among chooserKey:
            /// AssignOutfit (held until the schedule block ends) then ApplyWanted. True only when the worn clothes changed.
            /// </summary>
            ApplySelectedOutfit,
            /// <summary>
            /// [string duelist1Key, string duelist2Key] <br/>
            /// Opens the phone's duel setup (scr_panel_Cellphone.RequestDuel) with the first resolved character of each key as
            /// duelist 1 and 2. Duelist 1 must be the player (the duel menu's seat 1 is always the player). Like
            /// StartRetailTradeCallback, opening is deferred: the request is consumed once the game is back in the room view.
            /// False when either side is missing or the duel system is unavailable.
            /// </summary>
            StartDuel,
            /// <summary>
            /// [string targetKey, string activatorKey, float badwillReduction] <br/>
            /// Calls PermissionService.ApplyMindAlteration for each target toward the first activator:
            /// removes negative mood/stress deductions from active memories and reduces Badwill (clamped >= 0).
            /// </summary>
            MindAlterCalmAndReduceBadwill,
            /// <summary>
            /// [string targetKey, ...] <br/>
            /// Calls PermissionService.FullRecoverStaminaAndEnergy for every resolved character across all argument keys.
            /// </summary>
            RecoverStaminaAndEnergy,

            /// <summary>[entry label] Publish a silent AP's output once, keeping its portrait context.</summary>
            FlushAPReport,

            /// <summary>
            /// [optional string targetKey = "self"] - removes self (or resolved targets) from the player party
            /// via scr_System_CampaignManager.current.party.RemoveFromParty.
            /// </summary>
            RemoveFromPlayerParty,

            /// <summary>
            /// [optional string targetKey = "self", optional int minutes = 45] - sets a party-follow leave snooze
            /// cooldown ("party_leave_snooze") on self (or resolved targets) so they don't immediately ask to leave again.
            /// </summary>
            SetPartyLeaveSnooze,

            /// <summary>
            /// [string targetKey = "target", optional string otherKey = "self", optional int minutes = 60] - marks target
            /// as sharing a warm deep-talk atmosphere with other (RelationshipManager.SetDeepTalkAtmosphere).
            /// </summary>
            SetDeepTalkAtmosphere,

            /// <summary>
            /// [string targetKey = "target", optional string otherKey = "self", optional int minutes = 45] - marks target
            /// as under active intimidated pressure from other (RelationshipManager.SetIntimidatedPressure).
            /// </summary>
            SetIntimidatedPressure,

            /// <summary>
            /// [optional string targetKey = "target"] - forces immediate attitude re-evaluation
            /// (RelationshipManager.SelectAttitude(false)) so any attitude-shift beat fires right away.
            /// </summary>
            ForceRefreshAttitude,

            /// <summary>
            /// [string targetKey, string otherKey, float moodDelta, float stressDelta, string descLocKey] - records a
            /// mood/stress memory entry on target referencing other.
            /// </summary>
            AddMoodletMemory,

            /// <summary>
            /// [string storeKey, optional string selectedItemKey = "giftItemID", optional int maxCount = 6] - populates
            /// up to maxCount giftable non-currency, non-quest items from player's active party / home inventory into
            /// EventInstance.StoredOptions[storeKey]. Always returns true; branch on ExistStoredOptions.
            /// </summary>
            PopulateGiftOptions,

            /// <summary>
            /// [optional string giverKey = "self", optional string targetKey = "target", optional string selectedItemKey = "giftItemID"] -
            /// consumes 1 of the chosen item from player inventory, evaluates target.Template.EvaluateItemPreference(item),
            /// sets AppendStrings["giftReactionKey"] to Gift_Loved/Gift_Liked/Gift_Neutral/Gift_Disliked, applies scaled
            /// Goodwill/Trust/Badwill/Moodlet, and sets daily gift_given_today = 1.
            /// </summary>
            GiveGiftItem,

            /// <summary>[buyer, seller] Open the pack counter after the dialogue has finished.</summary>
            StartCardShopCallback

        }
    }

    public class Condition
    {
        public float randChance = 1;

        public bool isValid()
        {
            return randChance == 1 || Utility.Dice(1, 100) < randChance*100;
        }
    }

}
