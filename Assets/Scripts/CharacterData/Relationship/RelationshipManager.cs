using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public enum PrideLevel
{
    None,
    Low,
    Medium,
    High
}

[System.Serializable]
public class RelationshipManager
{
    [JsonProperty] protected string _personalityID = "personality_base";
    protected Character_Personality _personality = null;

    [JsonIgnore]
    public Character_Personality Personality
    {
        get
        {
            if (_personality == null && _personalityID != "")
            {
                _personality = scr_System_Serializer.current.MasterList.Character_Personalities.GetByID(_personalityID);
            }
            return _personality;
        }
    }

    [JsonProperty] Dictionary<string, int> behaviorCooldown = new Dictionary<string, int>();

    public const string DailyGreetingVarID = "dailyGreeting";
    public const string RoomGreetingCooldownID = "room_greeting";
    public const int RoomGreetingCooldownMinutes = 30;
    public const string HallwayMeetCooldownID = "hallway_meet";
    public const int HallwayMeetCooldownMinutes = 30;
    public const string AttitudeShiftBeatCooldownID = "attitude_shift_beat";
    public const int AttitudeShiftBeatCooldownMinutes = 15;
    public const string DeepTalkAtmosphereCooldownID = "deep_talk_atmosphere";
    public const int DeepTalkAtmosphereDefaultMinutes = 60;
    public const string IntimidatedPressureCooldownID = "intimidated_pressure";
    public const int IntimidatedPressureDefaultMinutes = 45;

    public void BehaviorCooldown(string cooldownID, int cooldownHours, int cooldownMinutes)
    {
        int totalMinutes = cooldownHours * 60 + cooldownMinutes;
        if (totalMinutes <= 0) return;
        if (string.IsNullOrEmpty(cooldownID)) return;
        behaviorCooldown[cooldownID] = totalMinutes;
        //Debug.Log($"{Owner.FirstName} BehaviorCooldown {cooldownID} {behaviorCooldown[cooldownID]}");
    }
    public bool BehaviorInCooldown(string cooldownID)
    {
        if (string.IsNullOrEmpty(cooldownID)) return false;
        if (behaviorCooldown.TryGetValue(cooldownID, out int value) && value > 0) return true;
        return false;
    }

    public static string RoomGreetingCooldownKey(Character_Trainable target)
    {
        return target == null ? "" : $"{RoomGreetingCooldownID}_{target.RefID}";
    }

    public bool IsRoomGreetingInCooldown(Character_Trainable other)
    {
        if (other == null) return false;
        return BehaviorInCooldown(RoomGreetingCooldownKey(other));
    }

    public void SetRoomGreetingCooldown(Character_Trainable other)
    {
        if (other == null) return;
        BehaviorCooldown(RoomGreetingCooldownKey(other), 0, RoomGreetingCooldownMinutes);
    }

    public static string DeepTalkAtmosphereCooldownKey(Character_Trainable target)
    {
        return target == null ? "" : $"{DeepTalkAtmosphereCooldownID}_{target.RefID}";
    }

    public bool HasDeepTalkAtmosphere(Character_Trainable other)
    {
        if (other == null) return false;
        return BehaviorInCooldown(DeepTalkAtmosphereCooldownKey(other));
    }

    public void SetDeepTalkAtmosphere(Character_Trainable other, int minutes = DeepTalkAtmosphereDefaultMinutes)
    {
        if (other == null || minutes <= 0) return;
        BehaviorCooldown(DeepTalkAtmosphereCooldownKey(other), minutes / 60, minutes % 60);
    }

    static readonly string PlayerIntimidatedPressureKey = $"{IntimidatedPressureCooldownID}_0";

    public static string IntimidatedPressureCooldownKey(Character_Trainable target)
    {
        if (target == null) return "";
        return target.RefID == 0 ? PlayerIntimidatedPressureKey : $"{IntimidatedPressureCooldownID}_{target.RefID}";
    }

    public bool HasIntimidatedPressure(Character_Trainable other)
    {
        if (other == null || behaviorCooldown.Count == 0) return false;
        return BehaviorInCooldown(IntimidatedPressureCooldownKey(other));
    }

    public void SetIntimidatedPressure(Character_Trainable other, int minutes = IntimidatedPressureDefaultMinutes)
    {
        if (other == null || minutes <= 0) return;
        BehaviorCooldown(IntimidatedPressureCooldownKey(other), minutes / 60, minutes % 60);
    }

    /// <summary>Extends an already-active intimidation timer by extraMinutes (e.g. while executing a command).</summary>
    public void ExtendIntimidatedPressure(Character_Trainable other, int extraMinutes)
    {
        if (other == null || extraMinutes <= 0 || behaviorCooldown.Count == 0) return;
        string key = IntimidatedPressureCooldownKey(other);
        if (behaviorCooldown.TryGetValue(key, out int remaining) && remaining > 0)
            behaviorCooldown[key] = remaining + extraMinutes;
    }

    public bool IsNegativeAttitude()
    {
        string id = GetCurrentAttitude()?.ID;
        return id == "character_attitude_angry"
            || id == "character_attitude_resentful"
            || id == "character_attitude_afraid"
            || id == "character_attitude_terrified"
            || id == "character_attitude_stressed";
    }

    public bool IsHostileAttitude()
    {
        string id = GetCurrentAttitude()?.ID;
        return id == "character_attitude_angry"
            || id == "character_attitude_resentful"
            || id == "character_attitude_afraid"
            || id == "character_attitude_terrified";
    }

    /// <summary>
    /// Marks Owner as having already greeted <paramref name="other"/> today so the first-greeting-of-the-day
    /// branch (<c>dailyGreeting</c> daily kojo variable) will not fire again until the midnight reset.
    /// </summary>
    public void MarkDailyGreeted(Character_Trainable other)
    {
        if (Owner == null || other == null || ReferenceEquals(Owner, other)) return;
        var rel = FindRelationshipWith(other);
        if (rel == null) return;
        var mgr = rel.Manager ?? this;
        if (mgr.GetKojoVariable(true, rel, DailyGreetingVarID) < 1)
            mgr.SetKojoVariable(true, rel, DailyGreetingVarID, 1);
    }

    /// <summary>
    /// True if Owner has already greeted <paramref name="other"/> today (<c>dailyGreeting &gt;= 1</c>).
    /// Uses <see cref="PeekRelationshipWith"/> so checking never lazily creates a relationship.
    /// </summary>
    public bool HasDailyGreeted(Character_Trainable other)
    {
        if (Owner == null || other == null || ReferenceEquals(Owner, other)) return false;
        var rel = PeekRelationshipWith(other);
        if (rel == null) return false;
        var mgr = rel.Manager ?? this;
        return mgr.GetKojoVariable(true, rel, DailyGreetingVarID) >= 1;
    }

    [JsonProperty] double pride = 100;
    public PrideLevel CurrentPride = PrideLevel.High;

    [JsonIgnore]
    public double CurrentPrideMod { get
        {
            switch (CurrentPride)
            {
                case PrideLevel.Medium: return 0.75;
                case PrideLevel.Low: return 0.5;
                case PrideLevel.None: return 0.25;
                default: return 1.0;
            }
        } }

    public void ModPride(int value)
    {
        pride += value;
    }

    public bool ReduceHighPrideToMedium()
    {
        if (CurrentPride != PrideLevel.High) return false;
        double max = scr_System_Serializer.current != null && Personality != null && Personality.maxPrideValue > 0
            ? Personality.maxPrideValue : 100.0;
        pride = Math.Min(pride, max * 0.74);
        CurrentPride = PrideLevel.Medium;
        return true;
    }
    public float CheckPrideChange(List<string> ownerTags, List<string> comTags, float amount, ExperienceLog m = null, bool ignoreOwnerStatus = false)
    {
        if (!ignoreOwnerStatus)
        {
            if (Owner.Stats.isConsciousnessUnconscious || Owner.isTimeStopped) return 0;
        }

        float modvalue = 0;

       // Debug.Log($"{Owner.FirstName} Checking pride change, increase entry {Personality.pride_increase.Count} decrease entry {Personality.pride_decrease.Count}");
        foreach(var inc in Personality.pride_increase)
        {
            if (CurrentPride <= inc.Key) modvalue += inc.Value.Match(ownerTags, comTags, inc.Key - CurrentPride + 1, amount);
            /*
            if (inc.Value.Match(ownerTags, comTags) && CurrentPride <= inc.Key)
            {
                if (inc.Key - CurrentPride + 1 == 0) Debug.LogError($"match pride inc {inc.Key}, amount {amount} * {inc.Key - CurrentPride + 1}");
                modvalue += amount * (inc.Key - CurrentPride + 1);
            }*/
        }

        foreach (var dec in Personality.pride_decrease)
        {
            if (CurrentPride >= dec.Key) modvalue += dec.Value.Match(ownerTags, comTags, dec.Key - CurrentPride - 1, amount);
            /*
            if (CurrentPride >= dec.Key && dec.Value.Match(ownerTags, comTags))
            {
                if (dec.Key - CurrentPride - 1 == 0) Debug.LogError($"match pride dec {dec.Key}, amount {amount} * {dec.Key - CurrentPride - 1}");
                modvalue += amount * (dec.Key - CurrentPride - 1);
            }*/
        }

        if (modvalue != 0)
        {
            modvalue *= 0.1f;
            //Debug.Log($"{Owner.FirstName} ModPride {modvalue}");
            pride += modvalue;
            if (m != null) m.AddStats(Owner.RefID, "personality_selfesteem", modvalue);
            double rate = pride / Personality.maxPrideValue;
            CurrentPride = rate >= 0.75 ? PrideLevel.High : rate >= 0.50 ? PrideLevel.Medium : rate >= 0.25 ? PrideLevel.Low : PrideLevel.None;
        }
        return (float)modvalue;
    }



    /// <summary>
    /// No-op now that Character_Attitude lives on StatsManager, not per-relationship - kept since
    /// MemoryManager.ClearCache still calls it and other memory-cache-driven refresh hooks may land here.
    /// </summary>
    public void RefreshAttitudes()
    {
    }
    public void RefreshMinute5()
    {

    }
    public void RefreshMinute1()
    {
        RefreshMinutes(1);
    }
    /// <summary>Tick behavior cooldowns down by several minutes at once (see Character_Trainable.EndDormantState).</summary>
    public void RefreshMinutes(int minutes)
    {
        if (minutes <= 0) return;
        int value = 0;
        foreach (var key in behaviorCooldown.Keys.ToList())
        {
            if (behaviorCooldown.TryGetValue(key, out value) && value > 0)
            {
                behaviorCooldown[key] = Math.Max(0, value - minutes);
                //Debug.Log($"{Owner.FirstName} tick behaviorCooldown {key} {value} -> {behaviorCooldown[key]}");
            }
            // an expired cooldown reads as none (BehaviorInCooldown) - dropped, so per-instance keys (avoided spots,
            // Job_Furniture.AvoidSpotKey) don't pile up
            if (behaviorCooldown.TryGetValue(key, out value) && value <= 0) behaviorCooldown.Remove(key);
        }
    }

    public void HourlyRefresh()
    {
        // Cooldown end never triggers a natural relationship check by itself: checks come only from a relationship
        // score change (Character_Relationship.ModRelationValue non-silent, or an interaction - see
        // MarkRelationshipCheckPending), and are dropped while in cooldown.
        foreach(var i in this.relationships.Values)
        {
            if (i.RelationshipCooldown > 0) i.RelationshipCooldown--;
        }


    }
    public void DailyRefresh(List<Manageable.DailyReportHandler.MiscMessageEntry> messages)
    {
        bool hadDailyVars = this.kojoVariables_Daily.Count > 0;
        this.kojoVariables_Daily.Clear();
        if (hadDailyVars) QuestOverrideService.NotifyDailyVariablesCleared();
        float total = 0;
        List<string> tooltips = new List<string>();
        if (Owner.isImprisoned)
        {
            // send isimprisoned pride change
            var value = CheckPrideChange(new List<string>() { "imprisoned" }, new List<string>(), 10, null, true);
            if (value != 0)
            {
                tooltips.Add(LocalizeDictionary.QueryThenParse("faction_report_selfEsteem_imprisonment")
                    .Replace("$change$", value.ToString("+0.#;-0.#")));
                total += value;
            }
        }
        if (tooltips.Count > 0)
        {
            string title = LocalizeDictionary.QueryThenParse("faction_report_selfEsteem")
                .Replace("$name$", Owner.CallName)
                .Replace("$stat$", LocalizeDictionary.QueryThenParse("personality_selfesteem"))
                .Replace("$change$", total.ToString("+0.#;-0.#"));
            messages.Add(new Manageable.DailyReportHandler.MiscMessageEntry(title, tooltips));
        }
    }

    [JsonProperty] Dictionary<string, int> kojoVariables_Daily = new Dictionary<string, int>();
    [JsonProperty] Dictionary<string, int> kojoVariables_Permanent = new Dictionary<string, int>();
    public int GetKojoVariable(bool isDaily, Character_Relationship rel, string varID)
    {
        var targetList = isDaily ? kojoVariables_Daily : kojoVariables_Permanent;
        var key = rel.Target.RefID.ToString() + "||" + varID;
        if (targetList.ContainsKey(key)) return targetList[key];
        return 0;
    }

    public bool GetKojoVariableExist(bool isDaily, Character_Relationship rel, string varID)
    {
        var targetList = isDaily ? kojoVariables_Daily : kojoVariables_Permanent;
        var key = rel.Target.RefID.ToString() + "||" + varID;
        return targetList.ContainsKey(key);
    }
    public void SetKojoVariable(bool isDaily, Character_Relationship rel, string varID, int value)
    {
        var targetList = isDaily ? kojoVariables_Daily : kojoVariables_Permanent;
        var key = rel.Target.RefID.ToString() + "||" + varID;
        targetList[key] = value;
        QuestOverrideService.NotifyKojoVariableChanged(varID);
    }
    public bool RemoveKojoVariable(bool isDaily, Character_Relationship rel, string varID, out int value)
    {
        var targetList = isDaily ? kojoVariables_Daily : kojoVariables_Permanent;
        var key = rel.Target.RefID.ToString() + "||" + varID;
        if (targetList.Remove(key, out value))
        {
            QuestOverrideService.NotifyKojoVariableChanged(varID);
            return true;
        }
        return false;
    }
    public void ModKojoVariable(bool isDaily, Character_Relationship rel, string varID, int value)
    {
        var targetList = isDaily ? kojoVariables_Daily : kojoVariables_Permanent;
        var key = rel.Target.RefID.ToString() + "||" + varID;
        if (!targetList.ContainsKey(key)) targetList.Add(key, value);
        else targetList[key] += value;
        QuestOverrideService.NotifyKojoVariableChanged(varID);
    }

    [JsonProperty] protected Dictionary<string, Character_Relationship> relationships_generic = new Dictionary<string, Character_Relationship>();
    [JsonProperty] protected Dictionary<int, Character_Relationship> relationships = new Dictionary<int, Character_Relationship>();

    [JsonIgnore]
    public Dictionary<string, Character_Relationship> GenericRelationship
    {
        get
        {
            return relationships_generic;
        }
    }

    public void NotifyCharaUnregister(int unregisterID)
    {
        if (relationships.TryGetValue(unregisterID, out var relation))
        {
            relationships.Remove(unregisterID);

            if (relationships_generic.TryGetValue(relation.TargetBaseID, out var generic))
            {
                generic.MergeWith(relation);
            }
            else
            {
                relation.ConvertToGeneric();
                relationships_generic.Add(relation.TargetBaseID, relation);
            }
        }
    }

    public void NotifyFactionChange()
    {
        foreach (var i in this.relationships.Values) i.NotifyFactionChange();
    }

    /// <summary>
    /// The characters this one has a relationship with of one of typeIDs (Character_Relationship.HasRelationshipType;
    /// null/empty = any), unsorted - TargetScope.SelfRelationships.
    /// </summary>
    /// <summary>The targets of displayable relationships of one of typeIDs (empty = any type) that carry one of tags (Character_Relationship.HasRelationshipTag - empty = no tag needed).</summary>
    public List<Character_Trainable> GetRelationTargets(ICollection<string> typeIDs, ICollection<string> tags = null)
    {
        var result = new List<Character_Trainable>();
        foreach (var rel in relationships.Values)
        {
            if (rel == null || !rel.displayable || !rel.HasRelationshipType(typeIDs) || !rel.HasRelationshipTag(tags)) continue;
            var target = rel.Target;
            if (target != null) result.Add(target);
        }
        return result;
    }

    [JsonIgnore]
    public List<Character_Relationship> Relationships
    {
        get
        {
            var list = new List<Character_Relationship>( relationships.Count);
            foreach(var rel in relationships.Values) if (rel.displayable) list.Add(rel);
            list.Sort(SortRelationship);
            return list;
        }
    }

    [JsonIgnore]
    public List<Character_Relationship> SexRelationships
    {
        get
        {
            var list = new List<Character_Relationship>(relationships.Count);
            foreach (var rel in relationships.Values) if (rel.displayable) list.Add(rel);
            list.Sort(SortDesire);
            return list;
        }
    }

    protected static int SortDesire(Character_Relationship x, Character_Relationship y)
    {
        int totalX = (int)x.Desire_Raw;
        int totalY = (int)y.Desire_Raw;

        if (totalX > totalY) return -1;
        else if (totalX < totalY) return 1;
        else return 0;

    }

    protected static int SortRelationship(Character_Relationship x, Character_Relationship y)
    {
        int totalX = x == null ? 0 : (int)(x.Fear_Raw + x.Trust_Raw);
        int totalY = y == null ? 0 : (int)(y.Fear_Raw + y.Trust_Raw);

        if (totalX > totalY) return -1;
        else if (totalX < totalY) return 1;
        else return 0;

    }

    //public List<Character_Relationship> Relationships { get { return relationships; } }

    // ------------------------
    // Recent-interaction tracking. Cleared every PreUpdate tick (Character_Trainable.PreUpdateTime, same
    // cadence as Character_Body.ClearLastInteractedRefs) rather than per ActionPackage round - this is a
    // slightly longer-lived "who has this character actually been dealing with lately" pool, meant as a
    // fallback source for attitude selection when a given round itself carried no relationship signal.
    // RegisterInteraction is intentionally not called from anywhere yet - the call site(s) get wired in
    // once this scaffolding is verified.
    // ------------------------

    [JsonIgnore] List<Character_Relationship> lastInteractedRelationships = new List<Character_Relationship>();
    [JsonIgnore] public List<Character_Relationship> LastInteractedRelationships { get { return lastInteractedRelationships; } }

    public void RegisterInteraction(Character_Relationship rel)
    {
        if (rel == null) return;
        if (!lastInteractedRelationships.Contains(rel)) lastInteractedRelationships.Add(rel);
    }

    public void ClearLastInteractedRelationships()
    {
        lastInteractedRelationships.Clear();
    }

    // Relationships whose scores an interaction changed (ActionPackage.CheckRelationshipChange). Their natural
    // relationship check is queued once Owner has finished interacting - see FlushPendingRelationshipChecks.
    [JsonIgnore] List<Character_Relationship> pendingRelationshipChecks = new List<Character_Relationship>();

    public void MarkRelationshipCheckPending(Character_Relationship rel)
    {
        // A projected body can be released before the next campaign update.
        if (rel == null || rel.Manager.ownerRef == rel.TargetID) return;
        var pending = rel.Manager.pendingRelationshipChecks;
        if (!pending.Contains(rel)) pending.Add(rel);
    }

    /// <summary>
    /// Called from Owner's own PostUpdateTimeFinalize. Waits while Owner is still in an uninterruptible job (e.g. a
    /// sex scene), then queues the natural relationship check of every relationship an interaction changed.
    /// A relationship still in cooldown drops its check (QueueRelationshipCheck).
    /// </summary>
    public void FlushPendingRelationshipChecks()
    {
        if (pendingRelationshipChecks.Count == 0) return;
        var job = Owner.CurrentJob;
        if (job != null && !job.CanBeInterrupted) return;
        for (int i = 0; i < pendingRelationshipChecks.Count; i++) pendingRelationshipChecks[i].QueueRelationshipCheck();
        pendingRelationshipChecks.Clear();
    }

    // ------------------------
    // Per-character Attitude (Character_Attitude) - replaces the old per-relationship RelationshipAttitude.
    // Lives here (moved from StatsManager) since it's fundamentally about this character's relationships,
    // not their body/stat state - RelationshipManager already owns every Character_Relationship this
    // needs to read.
    // ------------------------

    [JsonProperty] protected string currentAttitudeID = "";
    [JsonProperty] protected int intensityScore = 0;

    [JsonIgnore] Character_Attitude _currentAttitude = null;

    // Round-scoped signal buffer. Not serialized - losing one round's signal across a save/load is an
    // acceptable, rare edge case (the buffer is read at the end of the minute it's built in, then
    // unconditionally discarded - see FinalizeAttitudeRound/_attitudeRoundPending).
    [JsonIgnore] RelationshipScoreType? _roundDominantKey = null;
    [JsonIgnore] Character_Relationship _roundDominantTargetRel = null;
    [JsonIgnore] float _roundDominantMagnitude = 0f;
    [JsonIgnore] int _roundDominantSign = 0;

    // Set by NotifyAttitudeRoundPending (called from ActionPackage completion, once per involved actor) and
    // consumed by FinalizeAttitudeRound (called from this actor's own PostUpdateTimeFinalize). Lets several APs
    // that resolve for this actor within the same tick all accumulate into one shared round buffer via
    // RegisterAttitudeDelta and get evaluated together in a single pass at the end of that tick, instead
    // of each AP synchronously triggering its own immediate, fragmented evaluation.
    [JsonIgnore] bool _attitudeRoundPending = false;

    public Character_Attitude GetCurrentAttitude()
    {
        if (_currentAttitude == null)
        {
            if (currentAttitudeID != "") _currentAttitude = scr_System_Serializer.current.MasterList.Character_Attitudes.GetByID(currentAttitudeID);
            if (_currentAttitude == null) SelectAttitude(true); // never set, or a stale/removed ID - resolve fresh
        }
        return _currentAttitude;
    }

    /// <summary>
    /// Called from IncreaseRelationshipWith right after its mood/stress/lust amount-adjustment
    /// finalizes, with the post-adjustment (and post-amplification) amount. Keeps only the single
    /// largest-magnitude delta seen so far this round.
    /// </summary>
    public void RegisterAttitudeDelta(RelationshipScoreType relID, Character_Relationship targetRel, float amount)
    {
        float mag = Math.Abs(amount);
        if (mag <= _roundDominantMagnitude) return;
        _roundDominantMagnitude = mag;
        _roundDominantKey = relID;
        _roundDominantTargetRel = targetRel;
        _roundDominantSign = amount > 0 ? 1 : amount < 0 ? -1 : 0;
    }

    /// <summary>
    /// Flags that an ActionPackage involving this actor has completed since the last finalize, without
    /// evaluating anything here. Called from ActionPackage.NotifyAttitudeRoundPending. Idempotent - safe to
    /// call multiple times per tick if several APs resolve for this actor before the next finalize.
    /// </summary>
    public void NotifyAttitudeRoundPending()
    {
        _attitudeRoundPending = true;
    }

    /// <summary>
    /// Called once per actor from that actor's own Character_Trainable.PostUpdateTimeFinalize, at the end of
    /// the minute the APs resolved in - before the player sees the next command list, so the AC preview uses
    /// the attitude the next roll will (NOT by whichever ActionPackage happens to touch them - ownership of
    /// when to evaluate belongs to the actor). PreUpdateTime also calls it as a safety net for APs resolved
    /// outside any update; with nothing pending that call only clears the buffer. Skips
    /// entirely unless an AP notified this actor since the last call (see _attitudeRoundPending) - but
    /// either way, the round buffer is unconditionally discarded before returning, so nothing carries over
    /// past one tick. When it does run: applies mismatch-gated decay, rechecks at 0 intensity.
    /// </summary>
    public void FinalizeAttitudeRound()
    {
        bool pending = _attitudeRoundPending;
        _attitudeRoundPending = false;
        if (!pending) { ClearAttitudeRoundBuffer(); return; }

        var current = GetCurrentAttitude();
        if (current == null) { SelectAttitude(true); ClearAttitudeRoundBuffer(); return; }

        bool matches = current.MatchesRound(_roundDominantKey, _roundDominantSign);

        if (!matches)
        {
            intensityScore = Math.Max(0, intensityScore - 1);
            if (scr_System_CentralControl.current.LogPrefs.DLog_Attitude) Debug.Log($"{Owner.CallName} attitude {current.ID} intensity {intensityScore + 1}->{intensityScore} (roundKey={_roundDominantKey}, matched=false)");
            if (intensityScore <= 0) SelectAttitude(false);
        }
        else
        {
            if (!current.isStillValid(Owner.Stats)) SelectAttitude(false); // safety valve: EmotionKeys-less attitudes never decay above, so re-validate their own Requirements directly
        }

        ClearAttitudeRoundBuffer();
    }

    void ClearAttitudeRoundBuffer()
    {
        _roundDominantKey = null;
        _roundDominantTargetRel = null;
        _roundDominantMagnitude = 0f;
        _roundDominantSign = 0;
    }

    /// <summary>
    /// Full priority-sorted re-evaluation, unrestricted by any stale-key filter. First entry whose
    /// EmotionKeys (if any) match the dominant relationship's current DominantScoreType and whose
    /// Requirements validate wins.
    ///
    /// Deliberately NOT gated by _roundDominantKey (this round's biggest single delta) - a round's
    /// dominant delta can be a minor/incidental blip (e.g. a trusted friend's -1 Badwill tease) that
    /// doesn't reflect how the character actually feels about that relationship overall. Reading the
    /// target's live scores instead means selection reflects the relationship's real standing (which
    /// already factors in Mood/Stress/Lust via the score properties themselves), not just whichever
    /// score happened to move most this round. _roundDominantKey/_roundDominantSign remain in play
    /// separately for FinalizeAttitudeRound's decay check - that's still round-activity-based, since
    /// intensity is meant to fade when nothing keeps reinforcing the current attitude.
    ///
    /// _roundDominantTargetRel requires an actual nonzero score delta this round (RegisterAttitudeDelta),
    /// which a relationship-neutral interaction never produces. When it's null, fall back to a random
    /// member of lastInteractedRelationships (populated on every real interaction regardless of whether
    /// any score moved - see ActionPackage's EP loop) so a quiet/neutral interaction with someone doesn't
    /// blank out an otherwise clearly-dominant standing relationship just because nothing changed this round.
    /// </summary>
    public void SelectAttitude(bool silent)
    {
        Character_Relationship dominantRel = _roundDominantTargetRel;
        if (dominantRel == null && lastInteractedRelationships.Count > 0) dominantRel = lastInteractedRelationships[UnityEngine.Random.Range(0, lastInteractedRelationships.Count)];

        RelationshipScoreType dominantScoreType = dominantRel != null ? dominantRel.DominantScoreType : RelationshipScoreType.None;

        foreach (var candidate in scr_System_Serializer.current.MasterList.Character_Attitudes.list) // pre-sorted by priority desc
        {
            if (candidate.EmotionKeys.Count > 0)
            {
                if (dominantScoreType == RelationshipScoreType.None || !candidate.EmotionKeys.Contains(dominantScoreType)) continue;
            }
            if (!candidate.Requirements_Validate(this.Owner, dominantRel)) continue;

            SetCurrentAttitude(candidate, silent);
            return;
        }
        // character_attitude_neutral (empty EmotionKeys, no Requirements) is the guaranteed catch-all -
        // reaching here means the content list itself is missing a true universal fallback.
        Debug.LogError($"RelationshipManager.SelectAttitude: no attitude matched for {(Owner == null ? "?" : Owner.CallName)} - Character_Attitudes list is missing a Requirements-less, EmotionKeys-less catch-all entry.");
    }

    public void SetCurrentAttitude(Character_Attitude value, bool silent)
    {
        if (_currentAttitude == value) return;
        if (value == null) return;

        if (scr_System_CentralControl.current.LogPrefs.DLog_Attitude) Debug.Log($"{Owner.CallName} attitude {(_currentAttitude == null ? "none" : _currentAttitude.ID)} -> {value.ID} (roundKey={_roundDominantKey}, intensity reset to {value.startingIntensity})");

        bool isTrivialChurn = _currentAttitude != null &&
            ((_currentAttitude.ID == "character_attitude_neutral" && value.ID == "character_attitude_relaxed") ||
             (_currentAttitude.ID == "character_attitude_relaxed" && value.ID == "character_attitude_neutral"));

        if (!silent && Owner.RefID != 0 && _currentAttitude != null && !isTrivialChurn && !BehaviorInCooldown(AttitudeShiftBeatCooldownID))
        {
            bool visible = scr_System_CampaignManager.current.isCharaVisibleToPlayer(Owner.RefID);
            bool recording = Owner.CurrentRoom != null && Owner.CurrentRoom.HasRecording;
            if (visible || recording)
            {
                string beatKey = $"{value.ID}_beat";
                string locKey = LocalizeDictionary.HasKey(beatKey) ? beatKey : "event_AttitudeChange_character_string";
                var s = LocalizeDictionary.QueryThenParse(locKey)
                    .Replace("$self.name$", Owner.CallName)
                    .Replace("$originalAttitude$", _currentAttitude.DisplayName)
                    .Replace("$newAttitude$", value.DisplayName);

                var desc = new DescriptionCollector(s, new List<int>() { Owner.RefID });
                desc.message_excludeRelated = s;
                scr_UpdateHandler.current.AppendMessageAfter(desc, Owner.CurrentRoom, true);
                BehaviorCooldown(AttitudeShiftBeatCooldownID, 0, AttitudeShiftBeatCooldownMinutes);
            }
        }

        _currentAttitude = value;
        currentAttitudeID = value.ID;
        intensityScore = value.startingIntensity;
    }

    protected int ownerRef = -1;
    protected Character_Trainable owner = null;
    [JsonIgnore]
    public Character_Trainable Owner
    {
        get
        {
            if (this.owner == null && ownerRef > -1) this.owner = scr_System_CampaignManager.current.FindInstanceByID(ownerRef);
            return this.owner;
        }
    }

    public int RelationshipDesireRank(Character_Relationship rel)
    {
        return this.SexRelationships.IndexOf(rel);
    }

    public RelationshipManager()
    {

    }

    public int _Corruption = 0;
    [JsonIgnore] public int Corruption { get { return _Corruption; } }
    //public int _Pride = 100;
    public RelationshipManager(Character_Trainable c) : this()
    {
        ReEstablishParent(c);
        this._personalityID = c.Template.personalityID;
        remoteContactsInitialized = true;
    }

    /*
    public void ModSelfEsteem(int i, ExperienceLog exp = null)
    {
        int newValue;
        if (i >= 0) newValue = Math.Min(100, _Pride + i);
        else newValue = Math.Max(0, _Pride + i);

        if (exp != null && newValue - _Pride != 0) exp.AddStats(this.Owner.RefID, "personality_selfesteem", newValue - _Pride);
    }*/


    /// <summary>
    /// Reserved for map Interrupt calls
    /// </summary>
    /// <param name="c"></param>
    /// <param name="selfEPs"></param>
    /// <param name="targetEPs"></param>
    /// <param name="triggerEventID"></param>
    /// <returns></returns>
    public bool NotifyMeeting(Character_Trainable c, List<EvaluationPackage> selfEPs, List<EvaluationPackage> targetEPs, string triggerEventID = "", HashSet<string> excludeResponseKeys = null)
    {
        bool debug = scr_System_CentralControl.current.LogPrefs.DLog_Interrupt && Owner != null && c != null && (Owner.RefID == 0 || c.RefID == 0);
        if (triggerEventID == "") return false;
        if (Owner == null || c == null) return false;
        if (Owner.RefID == 0)
        {
            //Debug.LogError("Player NotifyMeeting break!");
            return false;
        }
        // No greeting across a visibility-blocking room divider (e.g. bathroom stall).
        if (Owner.CurrentRoom != null && ReferenceEquals(Owner.CurrentRoom, c.CurrentRoom) && !MapUtility.CanSee(Owner, c))
            return false;

        string s = "selfEPs: ";
        foreach (var i in selfEPs) s += i.targetCOM.ID + "_";
        s += "\nTargetEPs";
        foreach (var i in targetEPs) s += i.targetCOM.ID + "_";
        if (debug) Debug.Log("NotifyMeeting between " + Owner.FirstName + " and " + c.FirstName+"\n"+s);

        var rel = FindRelationshipWith(c);
        bool isDailyGreeting = triggerEventID == "DailyGreeting";
        bool isFirstToday = isDailyGreeting && GetKojoVariable(true, rel, DailyGreetingVarID) == 0;

        //Utility.GetEventTagsFrom(Owner, c, out List<string> selfTags, out List<string> targetTags ,out List<EvaluationPackage> selfEPs);
        //Utility.GetEPsFrom(owner, c, out List<EvaluationPackage> selfEPs, out List<EvaluationPackage> targetEPs);

        var kol = new KojoCollector(Owner, triggerEventID);
        kol.LoadRel(rel);
        var prevExclude = ResponseEntry.Variant.ActiveExcludeResponseKeys;
        if (excludeResponseKeys != null) ResponseEntry.Variant.ActiveExcludeResponseKeys = excludeResponseKeys;
        try
        {
            kol = GetKojoMessage_anyEP(kol, c, selfEPs, targetEPs);
        }
        finally
        {
            ResponseEntry.Variant.ActiveExcludeResponseKeys = prevExclude;
        }
        //var msg = this.Personality.GetKOJOMessage(triggerEventID, selfEPs, targetEPs, rel);
        if (kol != null && kol.collect != null)
        {
            if (debug) Debug.Log($"[{Owner.FirstName} -> {c.FirstName}] NotifyMeeting [{kol.eventID}{kol.suffix}] result [{kol.collect.message}]\n{Owner.FirstName} = {kol.Owner.FirstName} tags: {String.Join(" ", kol.SelfTags)}\n{c.FirstName} = {kol.Target.FirstName} tags: {String.Join(" ", kol.TargetTags)}");
            kol.ReplaceString("$self$", Owner.FirstName);
            kol.ReplaceString("$target$", c.FirstName);//.message = msg.message.Replace().Replace();

            if (isDailyGreeting)
            {
                // Privacy blocker or trespass/leave-request situation keeps the meeting silent (no greeting logged).
                if (kol.SelfTags != null && kol.SelfTags.Contains("privacy")) return false;
                if (RequestLeaveUtility.CanRequestLeave(Owner, c, out _)) return false;

                bool visible = c.RefID == 0 || Owner.RefID == 0
                    || (Owner.CurrentRoom != null && Owner.CurrentRoom.HasRecording);
                if (visible)
                {
                    int presenceStress = rel != null ? rel.GetPresenceStressDelta() : 0;
                    string stressTier = presenceStress <= -3 ? "severe" : presenceStress <= -1 ? "moderate" : "normal";
                    string speech = kol.collect.message != null ? kol.collect.message.Trim() : "";

                    var ev = new EventInstance(Owner, "DailyGreetingEvent", "", immediateInit: false);
                    ev.Targets["target"] = new List<Character_Trainable> { c };
                    ev.AppendStrings["greetingStressTier"] = new List<string> { stressTier };
                    ev.AppendStrings["greetingFirstToday"] = new List<string> { isFirstToday ? "true" : "false" };
                    ev.AppendStrings["greetingHasSpeech"] = new List<string> { !string.IsNullOrEmpty(speech) ? "true" : "false" };
                    if (!string.IsNullOrEmpty(speech)) ev.AppendStrings["greetingSpeech"] = new List<string> { speech };
                    ev.LoadNext("DailyGreetingEvent", "");
                    if (ev.isValid) scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
                    else if (!string.IsNullOrEmpty(speech)) scr_UpdateHandler.current.AppendKojoMessage(kol, Owner.CurrentRoom);
                }
                MarkDailyGreeted(c);
                return true;
            }

            scr_UpdateHandler.current.AppendKojoMessage(kol, Owner.CurrentRoom);
            return true;
        }
        return false;

    }


    KojoCollector GetKojoMessage_anyAP(KojoCollector kol, Character_Trainable target, List<ActionPackage> selfEPs, List<ActionPackage> targetEPs)
    {
        List<EvaluationPackage> allself = new List<EvaluationPackage>(), alltarget = new List<EvaluationPackage>();

        foreach(var ap in selfEPs) foreach (var ep in ap.ListEP) if (ep.ActorRefs.Contains(kol.selfRef)) allself.Add(ep);
        foreach (var ap in targetEPs) foreach (var ep in ap.ListEP) if (ep.ActorRefs.Contains(target.RefID)) alltarget.Add(ep);
        return GetKojoMessage_anyEP(kol, target, allself, alltarget);
    }


    KojoCollector GetKojoMessage_anyEP(KojoCollector kol, Character_Trainable target, List<EvaluationPackage> selfEPs, List<EvaluationPackage> targetEPs)
    {
        // kol have initialized all stuff
        KojoCollector kol2 = null;
        foreach(var ep in selfEPs)
        {
            kol2 = kol.Copy();
            kol2.LoadEP(ep, target);
            var response = this.Personality.GetKOJOMessage(kol2);
            if (response != null) 
            {
                kol.LoadEP(ep, target);
                kol.collect = response;
                return kol;
            }
        }
        foreach (var ep in targetEPs)
        {
            kol2 = kol.Copy();
            kol2.LoadEP(ep, target);
            var response = this.Personality.GetKOJOMessage(kol2);
            if (response != null)
            {
                kol.LoadEP(ep, target);
                kol.collect = response;
                return kol;
            }
        }
        var response2 = this.Personality.GetKOJOMessage(kol);
        if (response2 != null)
        {
            kol.collect = response2;
            return kol;
        }
        // no ep
        return null;
    }


    public void ClearEPCache()
    {
        foreach (var rel in relationships) rel.Value.ClearEPCache();
        foreach (var rel in GenericRelationship) rel.Value.ClearEPCache();
    }

    public KojoCollector GetKojoMessage_APRecord(KojoCollector kol, ActionPackageRecords rec)
    {
        // kol have initialized all stuff
        KojoCollector kol2 = null;

        // kol should load the whole ap
        MessageCollect_KojoEntry response = null;
        kol.apStatus = rec.internalState;
        foreach (var ep in rec.ListEPs)
        {
            kol2 = kol.Copy();
            if (response == null && ep.Doer != null)
            {
                kol2.LoadEPRecord(ep, ep.Doer);
                response = this.Personality.GetKOJOMessage(kol2);
                if (response != null)
                {
                    response.ReplaceString("$epDescription$", ep.Description_Ongoing);
                    if (kol.collect == null) kol.collect = response;
                    else kol.collect.nexts.Add(response);
                    break;
                }
            }
            if (response == null && ep.Receiver != null)
            {
                kol2.LoadEPRecord(ep, ep.Receiver);
                response = this.Personality.GetKOJOMessage(kol2);
                if (response != null)
                {
                    response.ReplaceString("$epDescription$", ep.Description_Ongoing);
                    if (kol.collect == null) kol.collect = response;
                    else kol.collect.nexts.Add(response);
                    break;
                }
            }
        }
        if (response != null) return kol;
        else return null;
    }

    public KojoCollector GetKojoMessage_AP(KojoCollector kol, ActionPackage AP)
    {
        // kol have initialized all stuff
        KojoCollector kol2 = null;

        // kol should load the whole ap
        MessageCollect_KojoEntry response = null;

        foreach (var ep in AP.ListEP)
        {
            kol2 = kol.Copy();
            if (response == null && ep.Doer != null)
            {
                kol2.LoadEP(ep, ep.Doer);
                response = this.Personality.GetKOJOMessage(kol2);
                if (response != null)
                {
                    response.ReplaceString("$epDescription$", ep.Description_Ongoing);
                    if (kol.collect == null) kol.collect = response;
                    else kol.collect.nexts.Add(response);
                    break;
                }
            }
            if (response == null && ep.Receiver != null)
            {
                kol2.LoadEP(ep, ep.Receiver);
                response = this.Personality.GetKOJOMessage(kol2);
                if (response != null)
                {
                    response.ReplaceString("$epDescription$", ep.Description_Ongoing);
                    if (kol.collect == null) kol.collect = response;
                    else kol.collect.nexts.Add(response);
                    break;
                }
            }
        }
        if (response != null) return kol;
        else return null;
    }

    public void ReEstablishParent(Character_Trainable c)
    {
        this.ownerRef = c.RefID;
        this.owner = c;

        foreach (var i in relationships) i.Value.ReEstablishParent(this);
        foreach (var i in relationships_generic) i.Value.ReEstablishParent(this);
    }
    public void PostReloadUpdate()
    {
        foreach (var i in relationships) i.Value.PostReloadUpdate();
        if (!remoteContactsInitialized) InitializeRemoteContactsFromRules();
    }

    /// <summary>
    /// Saves from before Character_Relationship.hasRemoteContact: false (field absent) runs the grant rules once on
    /// load. New managers start true - their contacts are granted on events only.
    /// </summary>
    [JsonProperty] bool remoteContactsInitialized = false;

    /// <summary>
    /// One-time pass for saves without remote contacts: every relationship the grant rules qualify (preset, personal
    /// type tag, shared faction) gets its contact. Own side only - the rules are symmetric, so the other side's own pass
    /// sets theirs, and no relationship is created mid-load.
    /// </summary>
    void InitializeRemoteContactsFromRules()
    {
        remoteContactsInitialized = true;
        if (Owner == null) return;
        foreach (var rel in relationships.Values)
        {
            if (rel == null || rel.hasRemoteContact) continue;
            var target = rel.Target;
            if (target == null || target == Owner) continue;
            if (rel.PersonalGrantsRemoteContact || RemoteCommunicationUtility.QualifiesForRemoteContact(Owner, target))
                rel.hasRemoteContact = true;
        }
    }

    internal static float ReactionAmount(float modified, float partnerBonus, bool towardActivator) =>
        towardActivator ? modified * 0.5f : modified + partnerBonus;

    public void IncreaseRelationshipWith(int targetRef, RelationshipScoreType relID, float amount, ExperienceLog exp = null, bool silent= true, bool ignoreOwnerStatus = false, float additiveUnscaledAmount = 0f, bool towardActivator = false)
    {
        if (targetRef == ownerRef) return;
        if (!ignoreOwnerStatus)
        {
            if (Owner.Stats.isConsciousnessUnconscious || Owner.isTimeStopped) return;
        }
        Character_Relationship targetRel = FindRelationshipWith(targetRef);
        if (targetRel == null)
        {
            Debug.LogError("IncreaseRelationshipWith NULL TARGET REL from " + ownerRef + " to " + targetRef);
            return;
        }
        // The relationship already resolves both social identities. Different physical bodies
        // can represent the same character. Keep the acting body's status modifiers below.
        int sourceIdentityRef = targetRel.Manager.ownerRef;
        if (sourceIdentityRef == targetRel.TargetID) return;
        if (scr_System_CentralControl.current.LogPrefs.DLog_Relationships) Debug.Log($"{Owner.FirstName} relationship increase {relID}{amount} with {targetRel.Target.FirstName}");

        var mood = Owner.Stats.Mood == null ? 0 : Owner.Stats.Mood.Severity;
        var stress = Owner.Stats.Stress == null ? 0 : Owner.Stats.Stress.Severity;
        var lust = Owner.Stats.Lust == null ? 0 : Owner.Stats.Lust.Severity;

        switch (relID)
        {
            case RelationshipScoreType.Trust:
                if ((amount > 0 && stress > 0) || (amount < 0 && stress < 0)) amount += stress;
                break;
            case RelationshipScoreType.Fear:
                if ((amount > 0 && stress < 0) || (amount < 0 && stress > 0)) amount -= stress;
                break;
            case RelationshipScoreType.Goodwill:
                if ((amount > 0 && mood > 0) || (amount < 0 && mood < 0)) amount += mood;
                break;
            case RelationshipScoreType.Badwill:
                if ((amount > 0 && mood < 0) || (amount < 0 && mood > 0)) amount -= mood;
                break;
            case RelationshipScoreType.Desire:
                if ((amount > 0 && lust > 0) || (amount < 0 && lust < 0)) amount += lust;
                break;
            default:
                break;
        }

        // Character_Attitude score-gain amplification (symmetric, capped both directions) - e.g. an
        // Angry character's Badwill gains hit harder, a Happy character's Goodwill gains hit harder.
        if (amount != 0)
        {
            var currentAttitude = GetCurrentAttitude();
            if (currentAttitude != null) amount = currentAttitude.ApplyAmplification(relID, amount);
        }
        // Resolve the legacy delta against the old state first; the small interaction bonus is never scaled.
        amount = ReactionAmount(amount, additiveUnscaledAmount, towardActivator);
        if (amount == 0) return;

        float StoredValue() => relID switch
        {
            RelationshipScoreType.Trust => targetRel.Trust_Base,
            RelationshipScoreType.Fear => targetRel.Fear_Base,
            RelationshipScoreType.Goodwill => targetRel.Goodwill_Base,
            RelationshipScoreType.Badwill => targetRel.Badwill_Base,
            RelationshipScoreType.Desire => targetRel.Desire_Base,
            _ => 0f
        };
        float before = StoredValue();
        targetRel.ModRelationValue(relID, amount, silent);

        float applied = StoredValue() - before;
        if (exp != null && applied != 0) exp.AddRelations(sourceIdentityRef, targetRel.TargetID, relID, applied);

        RegisterAttitudeDelta(relID, targetRel, amount);
    }
    public List<Stat_Modifier> moodlets = new List<Stat_Modifier>();

    /// <summary>
    /// A relationship score / type of this owner changed: refresh moodlets at the owner's own PostUpdateTimeFinalize,
    /// whatever its room did. Starts true so every character refreshes once after load. Cleared by any RefreshMoodlets
    /// (a room-driven refresh earlier in the same update covers it).
    /// </summary>
    [JsonIgnore] bool _moodletsDirty = true;
    public void MarkMoodletsDirty() { _moodletsDirty = true; }
    public void RefreshMoodletsIfDirty()
    {
        if (!_moodletsDirty) return;
        _moodletsDirty = false;
        var map = scr_System_CampaignManager.current.Map;
        var room = map.FindRoomByChara(Owner.RefID);
        if (room == null || !map.IsActiveRoom(room.RefID)) return;   // orphan rooms stay frozen
        MapUtility.RefreshMoodletsVisible(Owner, room.RoomChara);
    }

    // previous refresh's moodlets: the Stat_Modifiers are reused and mutated in place, so their values are kept separately
    [JsonIgnore] readonly List<Stat_Modifier> _moodletsPrevious = new List<Stat_Modifier>();
    [JsonIgnore] readonly List<float> _moodletValuesPrevious = new List<float>();

    public void RefreshMoodlets(List<Character_Trainable> cs)
    {
        _moodletsDirty = false;
        _moodletsPrevious.Clear();
        _moodletValuesPrevious.Clear();
        for (int i = 0; i < moodlets.Count; i++)
        {
            _moodletsPrevious.Add(moodlets[i]);
            _moodletValuesPrevious.Add(moodlets[i].ValueFloat);
        }

        moodlets.Clear();
        // Room-wide Trust/Fear/Goodwill/Badwill moodlets from every character sharing the room turned out to
        // be too noisy - a character locked into an uninterruptible job (e.g. mid-scene) should only pick up
        // moodlets from the other participants of that same job, not everyone else who happens to be in the
        // room. Interruptible jobs (or no job at all) keep the original room-wide behavior.
        bool sameJobOnly = Owner.CurrentJob != null && !Owner.CurrentJob.CanBeInterrupted;
        foreach(var c in cs)
        {
            if (c == Owner) continue;
            if (sameJobOnly && (c.CurrentJob == null || c.CurrentJobRefID != Owner.CurrentJobRefID)) continue;
            var rel = FindRelationshipWith(c);
            if (rel.Target == null) continue;
            rel.GetMoodletModifiers(moodlets);
        }
        var room = scr_System_CampaignManager.current.Map.FindRoomByChara(Owner.RefID);
        if (room != null)
        {
            var modd = room.GetCleanlinessMod(Owner);
            if (modd != null) moodlets.Add(modd);
        }

        // Stress / Mood pull moodlets in their own recompute (StatusEx_Instance.ClearCache), which no stat notification
        // tracks - so they are marked dirty here (with their readers; recomputed on next read), and only when the result changed
        bool changed = moodlets.Count != _moodletsPrevious.Count;
        for (int i = 0; i < moodlets.Count && !changed; i++)
            changed = !ReferenceEquals(moodlets[i], _moodletsPrevious[i]) || moodlets[i].ValueFloat != _moodletValuesPrevious[i];
        if (!changed) return;
        Owner.Stats.MarkStatDirty(MemoryManager.MemoryStat_Stress);
        Owner.Stats.MarkStatDirty(MemoryManager.MemoryStat_Mood);
    }

    public List<Stat_Modifier> GetMoodlet(string statID)
    {
        var list = new List<Stat_Modifier>(moodlets.Count);
        GetMoodlet(statID, list);
        return list;
    }
    /// <summary>
    /// Appends matching moodlet modifiers into <paramref name="results"/>. Caller owns and clears the list.
    /// </summary>
    public void GetMoodlet(string statID, List<Stat_Modifier> results)
    {
        foreach (var i in moodlets) if (i.statID == statID) results.Add(i);
    }


    internal static bool CanQueryKojo(Character_Trainable speaker, bool allowPlayer = false)
    {
        if (!allowPlayer && speaker.RefID == 0) return false;
        if (!speaker.isTemporaryActor) return true;

        // Generated duel partners may be targets, but only defined identities speak.
        var roster = scr_System_CampaignManager.current?.ActiveOcgRoster;
        return roster == null || !roster.Owns(speaker.RefID) || roster.HasDefinedActor(speaker);
    }

    /// <summary>
    /// This call will auto log collected message into m
    /// </summary>
    /// <param name="isDoer"></param>
    /// <param name="ep"></param>
    /// <param name="m"></param>
    /// <returns></returns>
    public KojoCollector GetKOJOMessage(bool isDoer, EvaluationPackage ep, MessageCollect m, Character_Trainable injectRel = null,
        ResponseEntry.RefusalContext refusalContext = ResponseEntry.RefusalContext.None)
    {
        if (!CanQueryKojo(Owner)) return null;

        if (injectRel == null)
        {
            if (isDoer) injectRel = ep.Receiver != null ? ep.Receiver : ep.Doer;
            else injectRel = ep.Doer;
        }

        var overrideEventID = ep.GetForcedKojoEventID(isDoer);
        var eventID = string.IsNullOrEmpty(overrideEventID) ? ep.targetCOM.ID : overrideEventID;

        // a refusal speaks from <COM>_Refuse first (the whole key chain: own, kojo source, folder parent, fallback
        // personality), then from <COM> as before (Docs/TextAuthoring/Plan_KojoTemplates.md §7.13 W1). Own collector:
        // the lookup may move kol.eventID to the folder parent.
        if (ep.Response == Memory_Response.Refuse)
        {
            var refuse = new KojoCollector(Owner, eventID, "_Refuse");
            refuse.LoadEP(ep, injectRel);
            refuse.refusalContext = refusalContext;
            refuse.collect = Personality.GetKOJOMessage(refuse);
            if (refuse.isValid)
            {
                if (ep.targetCOM != null) refuse.collect.message = ep.targetCOM.Replace(refuse.collect.message);
                if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"Kojo Message logged: [{refuse.collect.message} | {String.Join(" ", refuse.collect.selfPortraitTag)} | {String.Join(" ", refuse.collect.targetPortraitTag)}");
                return refuse;
            }
        }

        // the command ID: Character_Personality.GetKOJOMessage_Command builds its kojo keys (own, kojo source, folder parent)
        KojoCollector kol = new KojoCollector(Owner, eventID);
        kol.LoadEP(ep, injectRel);

        MessageCollect_KojoEntry message = Personality.GetKOJOMessage(kol);
        /*
        Character_Relationship rel = null;
        if (injectRel != null) rel = injectRel;
        else if (isDoer && ep.Receiver != null) rel = FindRelationshipWith(ep.ReceiverRef);
        else if (!isDoer && ep.Doer != null) rel = FindRelationshipWith(ep.DoerRef);

        string cleanedID = ep.targetCOM.tooltipID;
        if (cleanedID.Contains("_noSex")) cleanedID = cleanedID.Substring(0, cleanedID.Length - 6);

        var message = rel == null ? this.Personality.GetKOJOMessage(cleanedID, Owner, ep.DoerTargetTag, new List<EvaluationPackage>() { ep })
            : this.Personality.GetKOJOMessage(isDoer, ep, rel);
        */
        kol.collect = message;
        if (!kol.isValid && ep.targetCOM?.fallbackCOMID != "")
        {
            var fallbackCOM = scr_System_Serializer.current.GetByNameOrID_COM(ep.targetCOM.fallbackCOMID);
            if (fallbackCOM != null)
            {
                kol.eventID = fallbackCOM.ID;
                message = Personality.GetKOJOMessage(kol);
                kol.collect = message;
            }
        }
        if (kol.isValid)
        {
            if (ep.targetCOM != null) message.message = ep.targetCOM.Replace(message.message);
            if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"Kojo Message logged: [{message.message} | {String.Join(" ", message.selfPortraitTag)} | {String.Join(" ", message.targetPortraitTag)}");
            return kol;
            //m.AddKojo(kol);
        }
        else return null;
    }

    public KojoCollector GetKOJOMessage(string eventID, Character_Relationship rel)
    {
        if (!CanQueryKojo(Owner)) return null;
        KojoCollector kol = new KojoCollector(Owner, eventID);
        kol.LoadRel(rel);
        MessageCollect_KojoEntry message = Personality.GetKOJOMessage(kol);
        if (message != null)
        {
            kol.collect = message;
            return kol;
        }
        return null;
    }

    public KojoCollector GetKOJOMessage_Suffix(KojoCollector kol, MessageCollect m = null, HashSet<string> excludeResponseKeys = null)
    {
        if (!CanQueryKojo(Owner)) return null;

        MessageCollect_KojoEntry message;
        var prevExclude = ResponseEntry.Variant.ActiveExcludeResponseKeys;
        if (excludeResponseKeys != null) ResponseEntry.Variant.ActiveExcludeResponseKeys = excludeResponseKeys;
        try
        {
            message = Personality.GetKOJOMessage(kol);
        }
        finally
        {
            ResponseEntry.Variant.ActiveExcludeResponseKeys = prevExclude;
        }
        /*
        string cleanedID = ep.targetCOM.tooltipID;
        if (cleanedID.Contains("_noSex")) cleanedID = cleanedID.Substring(0, cleanedID.Length - 6);

        MessageCollect_KojoEntry message = injectRel == null ? this.Personality.GetKOJOMessage($"{cleanedID}{suffix}", Owner, ep.DoerTargetTag, new List<EvaluationPackage>() { ep })
            : this.Personality.GetKOJOMessage_Suffix(suffix, ep.isDoer(Owner), ep.isReceiver(Owner), ep, injectRel);
        */
        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"RelationshipManager GetKOJOMessage_Suffix evID[{kol.eventID}{kol.suffix}] [{(kol.Owner.FirstName)}{(kol.Target == null ? "" : $" -> {kol.Target.FirstName}")}]\nSelftags: {String.Join(" ", kol.SelfTags)}\nTargetTags: {String.Join(" ", kol.TargetTags)}\nFinalMSG: {(message == null ? "null" : message.message)}");

        kol.collect = message;
        if (kol.isValid)
        {
            if (kol.targetCOM != null) message.message = kol.targetCOM.Replace(message.message);
            // if (ep.targetCOM != null) message.message = ep.targetCOM.Replace(message.message);
            return kol;
            //m.messages_before.Add(rightAlign ? $"<align=\"right\">{message.message}</align>" : message.message);
            if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"Kojo Message logged: [{message.message} | {String.Join(" ", message.selfPortraitTag)} | {String.Join(" ", message.targetPortraitTag)}");
            //return true;
        }
        else return null;
    }
    public KojoCollector GetKOJOMessage_Suffix(string suffix, EvaluationPackage ep, Character_Trainable injectRel)
    {
        if (!CanQueryKojo(Owner)) return null;

        KojoCollector kol = new KojoCollector(Owner, ep.targetCOM.ID, suffix);
        kol.LoadEP(ep, injectRel);

        MessageCollect_KojoEntry message = Personality.GetKOJOMessage(kol);
        /*
        string cleanedID = ep.targetCOM.tooltipID;
        if (cleanedID.Contains("_noSex")) cleanedID = cleanedID.Substring(0, cleanedID.Length - 6);

        MessageCollect_KojoEntry message = injectRel == null ? this.Personality.GetKOJOMessage($"{cleanedID}{suffix}", Owner, ep.DoerTargetTag, new List<EvaluationPackage>() { ep })
            : this.Personality.GetKOJOMessage_Suffix(suffix, ep.isDoer(Owner), ep.isReceiver(Owner), ep, injectRel);
        */
        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"RelationshipManager GetKOJOMessage_Suffix evID[{kol.eventID}{kol.suffix}] [{(kol.Owner.FirstName)}{(kol.Target == null ? "" : $" -> {kol.Target.FirstName}")}]\nSelftags: {String.Join(" ", kol.SelfTags)}\nTargetTags: {String.Join(" ", kol.TargetTags)}\nFinalMSG: {(message == null ? "null" : message.message)}");

        kol.collect = message;
        if (kol.isValid)
        {
            if (ep.targetCOM != null) message.message = ep.targetCOM.Replace(message.message);
            //m.messages_before.Add(rightAlign ? $"<align=\"right\">{message.message}</align>" : message.message);
            //if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"Kojo Message logged: [{message.message} | {String.Join(" ", message.portraitTags)}");
            return kol;
        }
        else return null;
    }
    /// <summary>
    /// Only check if relation exist, does not generate
    /// </summary>
    /// <param name="charaRef"></param>
    /// <returns></returns>
    public bool ExistRelationship(int charaRef)
    {
        return relationships.ContainsKey(charaRef);
    }
    public Character_Relationship FindRelationshipWith(string baseID)
    {
        if (baseID.Length < 1) return null;
        // first check if exist in baseIDlist
        foreach(var rel in relationships)
        {
            if (rel.Value.TargetBaseID == baseID)
            {
                return rel.Value;
            }
        }
        return null;
    }

    /// <summary>The relationship with c if one exists, else null - unlike FindRelationshipWith, never creates one (e.g. for ranking many candidates).</summary>
    public Character_Relationship PeekRelationshipWith(Character_Trainable c)
    {
        if (c == null || c.RefID < 0) return null;
        if (owner?.DuelIdentity is Character_Trainable identity) return identity.Relationships.PeekRelationshipWith(c.SocialIdentity);
        c = c.SocialIdentity;
        return relationships.TryGetValue(c.RefID, out var rel) ? rel : null;
    }

    // A missing pair is projected locally, without registration, name changes or reverse preset propagation.
    internal Character_Relationship ReadPermissionRelationship(Character_Trainable target)
    {
        var existing = PeekRelationshipWith(target);
        if (existing != null) return existing;
        var template = FindPreset(target);
        var projected = new Character_Relationship(this, target, template);
        if (relationships_generic.TryGetValue(projected.TargetBaseID, out var generic)) projected.MergeWith(generic);
        else if (!string.IsNullOrEmpty(projected.TargetRaceID))
            foreach (var candidate in relationships_generic.Values)
                if (candidate.TargetRaceID == projected.TargetRaceID)
                {
                    projected.MergeWith(candidate);
                    break;
                }
        if (template != null) projected.InitializeScoresFromTypes(silent: true);
        return projected;
    }

    public Character_Relationship FindRelationshipWith(int charaRef)
    {
        if (charaRef < 0) return null;
        if (owner?.DuelIdentity is Character_Trainable identity) return identity.Relationships.FindRelationshipWith(charaRef);
        if (relationships.TryGetValue(charaRef, out var rel)) return rel;
        return FindRelationshipWith(scr_System_CampaignManager.current.FindInstanceByID(charaRef));
    }
    public Character_Relationship FindRelationshipWith(Character_Trainable c)
    {
        if (c == null || c.RefID < 0) return null;
        if (owner?.DuelIdentity is Character_Trainable identity) return identity.Relationships.FindRelationshipWith(c.SocialIdentity);
        c = c.SocialIdentity;
        if (relationships.TryGetValue(c.RefID, out var rel)) return rel;
        else return MakeRelationshipWith(c);
    }
    /// <summary>
    /// Meets every already-spawned character named in Owner's Template.initialRelationship that Owner has no
    /// relationship with yet, so preset pairs (e.g. a couple living in different factions) start the campaign
    /// knowing each other instead of waiting for the lazy meet-in-room path. FindRelationshipWith applies the
    /// preset and propagates it to the other side. "PLAYER" resolves to the campaign player. byBaseID is the
    /// baseID index built once by WorldManager.MeetPresetRelationships; null (single spawn) falls back to
    /// FindRefIDByBaseID per preset.
    /// </summary>
    public void MeetPresetTargets(Dictionary<string, List<Character_Trainable>> byBaseID = null)
    {
        var presets = Owner.Template?.initialRelationship;
        if (presets == null || presets.Count == 0) return;
        var campaign = scr_System_CampaignManager.current;
        for (int i = 0; i < presets.Count; i++)
        {
            var baseID = presets[i]?.baseID;
            var role = presets[i]?.campaignRoleTag;
            if (!string.IsNullOrEmpty(role))
            {
                foreach (var target in campaign.AllCharacters)
                    if (CampaignRoles.Has(target, role)) MeetPresetTarget(target);
                continue;
            }
            if (string.IsNullOrEmpty(baseID)) continue;
            if (baseID == "PLAYER")
            {
                MeetPresetTarget(campaign.Player);
                continue;
            }
            if (byBaseID != null)
            {
                if (!byBaseID.TryGetValue(baseID, out var targets)) continue;
                for (int j = 0; j < targets.Count; j++) MeetPresetTarget(targets[j]);
            }
            else
            {
                var refs = campaign.FindRefIDByBaseID(baseID);
                if (refs == null) continue;
                for (int j = 0; j < refs.Count; j++) MeetPresetTarget(campaign.FindInstanceByID(refs[j]));
            }
        }
    }

    void MeetPresetTarget(Character_Trainable target)
    {
        if (target == null || target.RefID < 0 || target.RefID == Owner.RefID || relationships.ContainsKey(target.RefID)) return;
        FindRelationshipWith(target);
    }

    /// <summary>
    /// Applies a runtime bio and/or personal relationship preset between Owner and other (silently, with flipped isA on
    /// other's side), then initializes scores from the resulting types on both sides. Empty ID leaves that slot unchanged.
    /// </summary>
    public void ApplyRuntimePreset(Character_Trainable other, string bioID, bool bioIsA, string personalID, bool personalIsA)
    {
        if (other == null || Owner == null || other == Owner) return;
        if (string.IsNullOrEmpty(bioID) && string.IsNullOrEmpty(personalID)) return;

        var ab = FindRelationshipWith(other);
        var ba = other.Relationships?.FindRelationshipWith(Owner);
        if (ab != null)
        {
            ab.SetRuntimePresetSlots(bioID, bioIsA, personalID, personalIsA);
            ab.InitializeScoresFromTypes(silent: true);
        }
        if (ba != null)
        {
            ba.SetRuntimePresetSlots(bioID, !bioIsA, personalID, !personalIsA);
            ba.InitializeScoresFromTypes(silent: true);
        }
        // a runtime preset (household / experience plug / generator relationship) counts as a template preset
        RemoteCommunicationUtility.GrantRemoteContact(Owner, other);
    }

    /// <summary>Returns true if this character holds any of the listed personal relationship type IDs with anyone.</summary>
    public bool HasAnyPersonalRelationship(List<string> personalTypeIDs)
    {
        if (personalTypeIDs == null || personalTypeIDs.Count == 0 || relationships == null) return false;
        foreach (var rel in relationships.Values)
        {
            if (rel == null || rel.Relationship_Personal == null) continue;
            string id = rel.Relationship_Personal.ID;
            for (int i = 0; i < personalTypeIDs.Count; i++)
                if (id == personalTypeIDs[i]) return true;
        }
        return false;
    }

    /// <summary>Silently adds [Trust, Goodwill, Desire, Badwill, Fear] score deltas toward other (used by experience plugs).</summary>
    public void ApplyRuntimeScoreMod(Character_Trainable other, float[] scoreMod)
    {
        if (other == null || Owner == null || other == Owner || scoreMod == null || scoreMod.Length == 0) return;
        var ab = FindRelationshipWith(other);
        if (ab == null) return;
        int len = scoreMod.Length < 5 ? scoreMod.Length : 5;
        for (int i = 0; i < len; i++)
        {
            if (scoreMod[i] != 0f)
                ab.ModRelationValue((RelationshipScoreType)i, scoreMod[i], silent: true);
        }
    }

    /// <summary>Restore one direction's stored scores without replaying gains or copying relationship types.</summary>
    public bool ImportScores(Character_Trainable other, float[] scores)
    {
        if (Owner == null || other == null || other == Owner || other.RefID < 0 || scores == null || scores.Length != 5)
            return false;
        for (int i = 0; i < scores.Length; i++)
            if (float.IsNaN(scores[i]) || float.IsInfinity(scores[i])) return false;

        if (!relationships.TryGetValue(other.RefID, out var rel))
        {
            // Apply destination defaults without a meeting's name changes or contact grants.
            rel = ReadPermissionRelationship(other);
            relationships.Add(other.RefID, rel);
            InheritedHistory.Resolve(Owner, other);
        }
        rel.RestoreInheritedTrust(scores[(int)RelationshipScoreType.Trust]);
        rel.ModRelationValue(RelationshipScoreType.Goodwill, scores[1] - rel.Goodwill_Base);
        rel.ModRelationValue(RelationshipScoreType.Desire, scores[2] - rel.Desire_Base);
        rel.ModRelationValue(RelationshipScoreType.Badwill, scores[3] - rel.Badwill_Base);
        rel.ModRelationValue(RelationshipScoreType.Fear, scores[4] - rel.Fear_Base);
        rel.InitializeScoresFromTypes(silent: true);
        return true;
    }

    presetRelationship FindPreset(Character_Trainable target)
    {
        var presets = Owner.Template?.initialRelationship;
        if (presets == null || target == null) return null;
        foreach (var preset in presets)
        {
            if (preset == null) continue;
            if (!string.IsNullOrEmpty(preset.campaignRoleTag))
            {
                if (CampaignRoles.Has(target, preset.campaignRoleTag)) return preset;
            }
            else if (!string.IsNullOrEmpty(preset.baseID) &&
                (preset.baseID == target.BaseID || (target.RefID == 0 && preset.baseID == "PLAYER")))
                return preset;
        }
        return null;
    }

    protected Character_Relationship MakeRelationshipWith(Character_Trainable chara)
    {
        if (chara == null) return null;
        if (chara.RefID < 0) return null;

        bool targetIsPlayer = chara.RefID == scr_System_CampaignManager.current.Player.RefID;
        if (targetIsPlayer) Owner.CallName = "";

        var template = FindPreset(chara);
        relationships.Add(chara.RefID, new Character_Relationship(this, chara, template));

        var returnValue = relationships[chara.RefID];

        if (relationships_generic.TryGetValue(returnValue.TargetBaseID, out var generic))
        {
            returnValue.MergeWith(generic);
        }
        else if (returnValue.TargetRaceID != "")
        {
            foreach (var g in relationships_generic.Values)
            {
                if (g.TargetRaceID == returnValue.TargetRaceID)
                {
                    returnValue.MergeWith(g);
                    break;
                }
            }
        }

        // after the generic merge, so preset scores are solved against whatever it merged in
        if (template != null) returnValue.InitializeScoresFromTypes();

        // Communicate a genuine preset to the other party's own RelationshipManager too, so both sides
        // agree without needing the pairing separately authored on each character's own
        // Template.initialRelationship (previously: if only one side defined it, that side alone
        // "knew" about the relationship). Only fires when Owner actually had a real preset for chara
        // (not the bare/default case) - see ReceivePropagatedPreset for how the other side only
        // accepts this if it doesn't already define its own explicit preset for Owner.
        if (template != null && chara != Owner) chara.Relationships.ReceivePropagatedPreset(Owner, template);

        // creation is one of the remote-contact grant events (preset / personal type / shared faction)
        if (!returnValue.hasRemoteContact && RemoteCommunicationUtility.QualifiesForRemoteContact(Owner, chara))
            RemoteCommunicationUtility.GrantRemoteContact(Owner, chara);

        InheritedHistory.Resolve(Owner, chara);
        return returnValue;
    }

    /// <summary>
    /// True if Owner's own Template explicitly defines a preset relationship with other - used by
    /// ReceivePropagatedPreset to decide whether an incoming propagated preset should be allowed to
    /// fill in a relationship, or whether Owner's own explicit authoring takes priority instead.
    /// </summary>
    internal bool HasOwnPreset(Character_Trainable other)
    {
        return FindPreset(other) != null;
    }

    /// <summary>
    /// Called by the other party's RelationshipManager right after IT applies a genuine preset (from
    /// its own Template.initialRelationship) for its relationship with Owner - lets both sides agree on
    /// a directional relationship (e.g. sibling) without requiring it to be authored twice, once on
    /// each character's Template. presetFromOther describes the relationship from the OTHER party's
    /// perspective, so isA is flipped for Owner's side of an inequal relationship.
    /// Skipped if Owner's own Template already defines an explicit preset for other (that always takes
    /// priority over an incoming propagation) - this only fills a genuine authoring gap. If Owner
    /// already has a relationship object for other (e.g. created earlier as an empty/default
    /// placeholder because other's real preset hadn't been discovered yet), only its still-unset
    /// Bio/Personal slots are filled in - never overwrites an already-set relationship type, and never
    /// touches accumulated relationship stats (Trust/Fear/etc.) on that existing object.
    /// </summary>
    public void ReceivePropagatedPreset(Character_Trainable other, presetRelationship presetFromOther)
    {
        if (other == null || other.RefID < 0 || presetFromOther == null) return;
        if (HasOwnPreset(other)) return;

        var flipped = new presetRelationship
        {
            baseID = other.BaseID,
            initialBiologicalRelationship = presetFromOther.initialBiologicalRelationship,
            initialBiologicalRelationship_isA = !presetFromOther.initialBiologicalRelationship_isA,
            initialPersonalRelationship = presetFromOther.initialPersonalRelationship,
            initialPersonalRelationship_isA = !presetFromOther.initialPersonalRelationship_isA
        };

        if (relationships.TryGetValue(other.RefID, out var existing))
        {
            if (existing.ApplyPresetIfUnset(flipped)) existing.InitializeScoresFromTypes();
        }
        else
        {
            relationships.Add(other.RefID, new Character_Relationship(this, other, flipped));
            var created = relationships[other.RefID];
            if (relationships_generic.TryGetValue(created.TargetBaseID, out var generic)) created.MergeWith(generic);
            created.InitializeScoresFromTypes();
            InheritedHistory.Resolve(Owner, other);
        }
    }



    public class presetRelationship
    {
        public string baseID = "";
        public string campaignRoleTag;
        public string initialBiologicalRelationship = "";
        public bool initialBiologicalRelationship_isA;
        //public string initialSocialRelationship="";
        //public bool initialBiologicalRelationshipType_isA;
        public string initialPersonalRelationship = "";
        public bool initialPersonalRelationship_isA;
    }

    public static void Draw_Attitude(Character_Trainable chara, Character_Relationship rel, scr_HoverableText box)
    {
        var attitude = chara.GetCurrentAttitude();
        box.SetText(LocalizeDictionary.QueryThenParse("relationship_attitude_uiEntry").Replace("$content$", attitude == null ? " - " : attitude.DisplayName)  , false, "relationship_attitude_tooltip");

        // Per-attitude explanation ("<ID>_tooltip", see characterAttitudes.json) - dynamic per current
        // attitude, shown via SetExternalTooltip alongside the generic relationship_attitude_tooltip
        // link (kept as-is) and the obedience/score-breakdown lines below.
        string attitudeTooltip = attitude == null ? "" : LocalizeDictionary.QueryThenParse($"{attitude.ID}_tooltip");
        string obedienceLine = rel == null ? "currentObedience —, maxObedience —" : $"currentObedience {(attitude == null ? 0 : attitude.GetObedienceMod(rel))}, maxObedience {(attitude == null ? 0 : attitude.obedienceMod_Max)}";
        box.SetExternalTooltip($"{(attitudeTooltip.Length > 0 ? attitudeTooltip + "\n" : "")}{obedienceLine}{(rel == null ? "" : $"\n{String.Join("\n", rel.CurrentAttitudeTooltip)}")}");
    }

    public string GetAttitudeString()
    {
        var attitude = Owner.GetCurrentAttitude();
        return LocalizeDictionary.QueryThenParse("relationship_attitude_uiEntry").Replace("$content$", attitude == null ? " - " : attitude.DisplayName);
    }

    public static void GetRelTooltip(Character_Relationship rel, ref string output, List<string> relName, List<string> relTooltip)
    {
        relName.Clear();
        relTooltip.Clear();

        relTooltip.Add(rel.TrustCap_Tooltip);
        if (!scr_System_CentralControl.current.isSafeMode)
        {
            relTooltip.Add(LocalizeDictionary.QueryThenParse(rel.CanBeAttractedTo
                ? "relationship_attraction_eligible"
                : "relationship_attraction_ineligible").Replace("$target$", rel.TargetName));
        }


        if (rel.Relationship_Bio != null)
        {
            var name = rel.Relationship_Bio.GetDisplayName(rel.Owner, !rel.isA_Bio);
            if (name.Length > 0)
            {
                relName.Add(name);
                relTooltip.Add($"{LocalizeDictionary.QueryThenParse("rel_tooltip_biological")}: {rel.Relationship_Bio.TooltipShort}");
            }
        }
        foreach (var key in rel.Relationship_Social_Keys)
        {
            if (rel.tryGetSocialFaction(key, out var rel2, out var isA))
            {
                var name = rel2.GetDisplayName(rel.Owner, !isA);
                if (name.Length > 0)
                {
                    relName.Add(name);
                    relTooltip.Add($"{LocalizeDictionary.QueryThenParse("rel_tooltip_social")}: {rel2.TooltipShort}");
                }
            }
        }
        if (rel.Relationship_Personal != null)
        {
            var name = rel.Relationship_Personal.GetDisplayName(rel.Owner, !rel.isA_Personal);
            if (name.Length > 0)
            {
                relName.Add(name);
                relTooltip.Add($"{LocalizeDictionary.QueryThenParse("rel_tooltip_personal")}: {rel.Relationship_Personal.Tooltip}");
            }
        }

        output += "\n\n" + rel.relationText.Replace("$name$", $"{rel.TargetName}" + (rel.Target.isTemporaryActor && rel.Target.Title.Length > 0 ? $"({rel.Target.Title})" : "")).Replace("$relation$", relName.Count > 0 ? String.Join(",", relName) : "no relation");
        output += "\n\n" + String.Join("\n\n", relTooltip);
    }

    public static void Draw(Character_Relationship rel, scr_box_relationship box, bool reverseScore = false)
    {
        List<string> relName = new List<string>();
        List<string> relTooltip = new List<string>();

        relTooltip.Add(rel.TrustCap_Tooltip);
        if (!scr_System_CentralControl.current.isSafeMode)
        {
            relTooltip.Add(LocalizeDictionary.QueryThenParse(rel.CanBeAttractedTo
                ? "relationship_attraction_eligible"
                : "relationship_attraction_ineligible").Replace("$target$", rel.TargetName));
        }


        if (rel.Relationship_Bio != null)
        {
            var name = rel.Relationship_Bio.GetDisplayName(rel.Owner, !rel.isA_Bio);
            if (name.Length > 0)
            {
                relName.Add(name);
                relTooltip.Add($"{LocalizeDictionary.QueryThenParse("rel_tooltip_biological")}: {rel.Relationship_Bio.TooltipShort}");
            }
        }
        foreach(var key in rel.Relationship_Social_Keys)
        {
            if (rel.tryGetSocialFaction(key, out var rel2, out var isA))
            {
                var name = rel2.GetDisplayName(rel.Owner, !isA);
                if (name.Length > 0)
                {
                    relName.Add(name);
                    relTooltip.Add($"{LocalizeDictionary.QueryThenParse("rel_tooltip_social")}: {rel2.TooltipShort}");
                }
            }
        }
        if (rel.Relationship_Personal != null)
        {
            var name = rel.Relationship_Personal.GetDisplayName(rel.Owner, !rel.isA_Personal);
            if (name.Length > 0)
            {
                relName.Add(name);
                relTooltip.Add($"{LocalizeDictionary.QueryThenParse("rel_tooltip_personal")}: {rel.Relationship_Personal.Tooltip}");
            }
        }

        box.targetName.SetText(rel.relationText.Replace("$name$", $"{rel.TargetName}" + (rel.Target.isTemporaryActor && rel.Target.Title.Length > 0 ? $"({rel.Target.Title})" : "")).Replace("$relation$", relName.Count > 0 ? String.Join(",", relName) : "no relation"));
        box.targetName.SetExternalTooltip(String.Join( "\n\n", relTooltip));

        if (reverseScore)
        {
            rel = rel.Target.Relationships.FindRelationshipWith(rel.Owner);
        }

        box.trustBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_trust")}: {rel.Trust_Base.ToString("0.##")}{rel.Trust_Bonus.ToString("+0;-#")}", false, "relationship_trust_tooltip");
        box.fearBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_fear")}: {rel.Fear_Base.ToString("N0")}{rel.Fear_Bonus.ToString("+0;-#")}", false, "relationship_fear_tooltip");
        box.goodwillBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_goodwill")}: {rel.Goodwill_Base.ToString("N0")}{rel.Goodwill_Bonus.ToString("+0;-#")}", false, "relationship_goodwill_tooltip");
        box.badwillBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_badwill")}: {rel.Badwill_Base.ToString("N0")}{rel.Badwill_Bonus.ToString("+0;-#")}", false, "relationship_badwill_tooltip");

        if (scr_System_CentralControl.current.isSafeMode) box.desireBox.gameObject.SetActive(false);
        else
        {
            box.desireBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_desire")}: {rel.Desire_Base.ToString("0.##")}{rel.Desire_Bonus.ToString("+0;-#")}", false, "relationship_desire_tooltip");
            box.desireBox.SetExternalTooltip(rel.DesireProgressTooltip);
        }

        //RelationshipManager.Draw_Obedience(rel, box.obedienceBox);
        //if (box.attitudeBox != null) RelationshipManager.Draw_Attitude(rel.Owner, rel, box.attitudeBox);
    }
    public static void DrawFinal(Character_Relationship rel, scr_box_relationship box)
    {
        box.trustBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_trust_final")}: {rel.Trust.ToString("0.##")}", false, "relationship_trust_tooltip");
        box.fearBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_fear_final")}: {rel.Fear.ToString("N0")}", false, "relationship_fear_tooltip");
        box.goodwillBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_goodwill_final")}: {rel.Goodwill.ToString("N0")}", false, "relationship_goodwill_tooltip");
        box.badwillBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_badwill_final")}: {rel.Badwill.ToString("N0")}", false, "relationship_badwill_tooltip");
        if (scr_System_CentralControl.current.isSafeMode) box.desireBox.gameObject.SetActive(false);
        else
        {
            box.desireBox.SetText($"{LocalizeDictionary.QueryThenParse("relationship_desire_final")}: {rel.Desire.ToString("0.##")}", false, "relationship_desire_tooltip");
            box.desireBox.SetExternalTooltip(rel.DesireProgressTooltip);
        }

    }
}
