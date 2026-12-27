using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

public enum RelationshipScoreType
{
    None = -1,
    Trust,
    Goodwill,
    Desire,
    Badwill,
    Fear
}
public enum RelationshipObedienceType
{
    Rebellious,
    Disobedient,
    Normal,
    Obedient,
    Submissive,
    Total
}

public enum RelationshipAttitudeType
{
    Aversion,
    Dislike,
    Neutral,
    Like,
    Love,
    Favorite
}

public enum PersonalityScoreType
{

}

public class Character_Relationship
{
    /// <summary>
    /// read relationshipscores from math abs
    /// </summary>
    /// <param name="rel"></param>
    public void MergeWith(Character_Relationship rel)
    {
        for (int i = 0; i < relationshipScores.Length; i++)
        {
            if (Math.Abs(relationshipScores[i]) < Math.Abs(rel.relationshipScores[i]))
            {
                relationshipScores[i] = rel.relationshipScores[i];
            }
        }
    }


    Stat_Modifier stressMod = null, moodMod = null;//, lustMod = null;
    bool initialized_moodlet = false;

    public List<Stat_Modifier> GetMoodletModifiers()
    {
        List<Stat_Modifier> results = new List<Stat_Modifier>(3);
        GetMoodletModifiers(results);
        return results;
    }
    /// <summary>
    /// Net same-room presence Stress moodlet delta for Owner when sharing a room with Target:
    /// active relationship presenceStressMod values plus the capped Trust_Raw - Fear_Raw fallback.
    /// </summary>
    public int GetPresenceStressDelta()
    {
        int stressValue = 0;
        if (Relationship_Personal != null) stressValue += Relationship_Personal.GetPresenceStressMod(this.isA_Personal);
        if (Relationship_Bio != null) stressValue += Relationship_Bio.GetPresenceStressMod(this.isA_Bio);
        foreach (var key in Relationship_Social_Keys)
        {
            if (tryGetSocialFaction(key, out var rel, out var isa) && rel != null)
            {
                stressValue += rel.GetPresenceStressMod(isa);
            }
        }

        var tf = Trust_Raw - Fear_Raw;
        if (tf >= 25) stressValue += 1;
        else if (tf <= -100) stressValue -= 2;
        else if (tf <= -25) stressValue -= 1;
        return stressValue;
    }

    /// <summary>
    /// Appends this relationship's moodlet modifiers into <paramref name="results"/>. Caller owns and clears the list.
    /// </summary>
    public void GetMoodletModifiers(List<Stat_Modifier> results)
    {
        if (!initialized_moodlet)
        {
            stressMod = new Stat_Modifier();
            stressMod.ModString = Target.FirstName;
            stressMod.type = Stat_Modifier.StatMod_Type.addBase;
            stressMod.statID = "chara_status_stress";

            moodMod = new Stat_Modifier();
            moodMod.ModString = Target.FirstName;
            moodMod.type = Stat_Modifier.StatMod_Type.addBase;
            moodMod.statID = "chara_status_mood";

            // lustMod = new Stat_Modifier();
            // lustMod.ModString = Owner.FirstName;
            // lustMod.statID = "chara_status_lust";

            initialized_moodlet = true;
        }
        int stressValue = GetPresenceStressDelta();
        if (stressValue != 0)
        {
            stressMod.SetNumber(stressValue);
            results.Add(stressMod);
        }

        int relMoodMod = 0;
        if (Relationship_Personal != null) relMoodMod += Relationship_Personal.GetPresenceMoodMod(this.isA_Personal);
        if (Relationship_Bio != null) relMoodMod += Relationship_Bio.GetPresenceMoodMod(this.isA_Bio);
        foreach (var key in Relationship_Social_Keys)
        {
            if (tryGetSocialFaction(key, out var rel, out var isa) && rel != null)
            {
                relMoodMod += rel.GetPresenceMoodMod(isa);
            }
        }

        var gb = Goodwill_Raw - Badwill_Raw;
        int moodValue = relMoodMod;
        if (gb >= 25) moodValue += 1;
        else if (gb <= -25) moodValue -= 1;

        if (moodValue != 0)
        {
            moodMod.SetNumber(moodValue);
            results.Add(moodMod);
        }
    }

    /// <summary>
    /// Wipe cache
    /// </summary>
    public void ConvertToGeneric()
    {
        this.targetRefID = -1;
        this._target = null;
        this.relationshipTypeID_Bio = "";
        _Relationship_Bio = null;
        _Relationship_Personal = null;
        Relationship_Social_Keys.Clear();
        this.relationshipTypeID_Personal = "";
        isA_Bio = false;
        isA_Personal = false;
        //isA_Social = false;
    }

    [JsonProperty] int targetRefID = -1;
    [JsonProperty] string targetBaseID = "";
    [JsonProperty] string targetRaceID = "";
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    [DefaultValue("")]
    public string displayName = "";
    [JsonIgnore] public bool displayable { get { return targetRefID != -1 && this.Owner.RefID != targetRefID; } }

    /// <summary>
    /// Owner can reach Target remotely (cellphone contacts, remote activity invitations). Granted on events only, both
    /// directions at once, never revoked - see RemoteCommunicationUtility.GrantRemoteContact for the rules.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool hasRemoteContact = false;

    /// <summary>
    /// Debug relationship-score breakdown (Goodwill/Badwill/Fear/Trust/Desire raw|mult|final, Pride).
    /// Genuinely relationship-scoped (unlike the old per-relationship attitude this used to be named
    /// after), kept for the UI's obedience/score debug tooltip - see StatsManager/Character_Attitude
    /// for the per-character attitude system this class no longer owns.
    /// </summary>
    List<string> _debugScoreTooltip = new List<string>();
    [JsonIgnore] public List<string> CurrentAttitudeTooltip
    { get
        {
            if (scr_System_CampaignManager.current.DebugMode && _debugScoreTooltip.Count < 1)
            {
                var tooltip = _debugScoreTooltip;
                tooltip.Clear();
                int pos = (int)(Goodwill / 50);
                int neg = (int)(Badwill / 50);
                int des = (int)(Desire / 50);
                //  float trustDiv = Math.Abs(Owner.Stats.Mood.Severity < 0 ? Owner.Stats.Mood.Severity : 0);
                int trustLevel = (int)(Trust / 50);
                int fearLevel = (int)(Fear / 50);
                int baseline = (int)Owner.Stats.GetStatValue("stats_derived_baselineObedience");

                if (scr_System_CampaignManager.current.DebugMode)
                {
                    tooltip.Add("neutral[" + (int)RelationshipAttitudeType.Neutral + "] + goodwill[" + pos + "] + badwill[" + neg + "] + desire[" + des + "]");
                    tooltip.Add("Goodwill:" + Goodwill_Raw.ToString("N1") + "|" + Goodwill_Mult.ToString("N1") + "|" + Goodwill.ToString("N1"));
                    tooltip.Add("Badwill:" + Badwill_Raw.ToString("N1") + "|" + Badwill_Mult.ToString("N1") + "|" + Badwill.ToString("N1"));
                    tooltip.Add("Fear:" + Fear_Raw.ToString("N1") + "|" + Fear_Mult.ToString("N1") + "|" + Fear.ToString("N1"));
                    if (!scr_System_CentralControl.current.isSafeMode)
                    {
                        tooltip.Add("Desire:" + Desire_Raw.ToString("N1") + "|" + Desire_Div.ToString("N1") + "|" + Desire_Mult.ToString("N1") + "|" + Desire.ToString("N1"));
                        tooltip.Add("Corruption:" + Manager.Corruption);
                    }

                    tooltip.Add("neutral[" + (int)RelationshipObedienceType.Normal + "] + trust[" + trustLevel + "] + fear[" + fearLevel + $"] + pride [{Manager.CurrentPride}]");
                    tooltip.Add("Trust:" + Trust_Raw.ToString("N1") + "|" + Trust.ToString("N1"));
                    tooltip.Add("Fear:" + Fear_Raw.ToString("N1") + "|" + Fear_Mult.ToString("N1") + "|" + Fear.ToString("N1"));
                    tooltip.Add($"Pride: {Manager.CurrentPride} mult {Manager.CurrentPrideMod}");
                    tooltip.Add("Baseline:" + baseline.ToString("N1"));
                }
            }else if (!scr_System_CampaignManager.current.DebugMode)
            {
                _debugScoreTooltip.Clear();
            }
            return _debugScoreTooltip;
        } }


    public class ModifiersPackage
    {
        EvaluationPackage.Modifiers isdoer_isthreat = null;
        EvaluationPackage.Modifiers notdoer_isthreat = null;
        EvaluationPackage.Modifiers isdoer_notthreat = null;
        EvaluationPackage.Modifiers notdoer_notthreat = null;

        public void Clear()
        {
            if (isdoer_isthreat != null) isdoer_isthreat.Reset();
            if (notdoer_isthreat != null) notdoer_isthreat.Reset();
            if (isdoer_notthreat != null) isdoer_notthreat.Reset();
            if (notdoer_notthreat != null) notdoer_notthreat.Reset();
        }

        public EvaluationPackage.Modifiers GetModifier(COM com, bool isdoer, bool isthreat)
        {
            if (isdoer)
            {
                if (isthreat)
                {
                    if (isdoer_isthreat == null) isdoer_isthreat = new EvaluationPackage.Modifiers(com, true, true);
                    return isdoer_isthreat;
                }
                else
                {
                    if (isdoer_notthreat == null) isdoer_notthreat = new EvaluationPackage.Modifiers(com, true, false);
                    return isdoer_notthreat;
                }
            }
            else
            {
                if (isthreat)
                {
                    if (notdoer_isthreat == null) notdoer_isthreat = new EvaluationPackage.Modifiers(com, false, true);
                    return notdoer_isthreat;
                }
                else
                {
                    if (notdoer_notthreat == null) notdoer_notthreat = new EvaluationPackage.Modifiers(com, false,false);
                    return notdoer_notthreat;
                }
            }
        }
    }


    Dictionary<COM, ModifiersPackage> cachedPackages = new Dictionary<COM, ModifiersPackage>();

    public EvaluationPackage.Modifiers GetEPWillingness(COM com, bool isdoer, bool isthreat)
    {
        if (!cachedPackages.ContainsKey(com))
        {
            cachedPackages.Add(com, new ModifiersPackage());
        }
        return cachedPackages[com].GetModifier(com, isdoer, isthreat);        
    }

    public void ClearEPCache()
    {
        foreach(var package in cachedPackages)
        {
            package.Value.Clear();
        }
        this.cachedPackages.Clear();
    }

    public int RelationshipCooldown = 0;

    [JsonIgnore] bool relationshipCheckQueued = false;
    [JsonIgnore] int personalRelationshipVersion = 0;

    bool CanCheckNaturalRelationship()
    {
        var campaign = scr_System_CampaignManager.current;
        var owner = Manager?.Owner;
        if (campaign == null || owner == null || owner.RefID <= 0 || owner.Stats == null) return false;
        var target = Target;
        return target != null && target != owner && !owner.Stats.isConsciousnessUnconscious
            && campaign.FindInstanceByID(owner.RefID) == owner && campaign.FindInstanceByID(target.RefID) == target;
    }

    /// <summary>Coalesce score/hourly triggers into the existing deferred event queue, never a recursive retry.</summary>
    public void QueueRelationshipCheck()
    {
        if (relationshipCheckQueued || RelationshipCooldown > 0 || !CanCheckNaturalRelationship()
            || scr_UpdateHandler.current == null) return;
        relationshipCheckQueued = true;
        scr_UpdateHandler.current.AddEventCallback(() =>
        {
            relationshipCheckQueued = false;
            CheckMaintainRelationship();
        });
    }

    Action _callback = null;
    bool _callbackExecute = false;
    /// <summary>
    /// This is used to store relationship update callback. Eventcalls do nothing (since event conflict resolve is much more complicated)
    /// </summary>
    public void PostUpdateCallback()
    {
        if (scr_System_CentralControl.current.LogPrefs.DLog_Relationships) Debug.Log($"{Owner.CallName} Relationship PostUpdateCallback, existCallback? {_callback != null}");
        if (!_callbackExecute && _callback != null)
        {
            _callbackExecute = true;
            _callback.Invoke();
            _callback = null;
            _callbackExecute = false;
        }
        ClearEPCache();
    }

    protected void CheckMaintainRelationship()
    {
        using var duelTiming = EraDuelTiming.Measure(EraDuelTiming.Phase.MaintainRelationship);
        if (RelationshipCooldown > 0 || !CanCheckNaturalRelationship()) return;
        if (this.Relationship_Personal != null && this.Relationship_Personal.CanMaintain(this, !isA_Personal))
        {
            if (this.Relationship_Personal.CanUpgradeInto(this, out var relation, out var isA))
            {
                TryChangeRelationship(relation, isA, true);
                
            }
            return;
        }
        else
        {
            // A failed numeric maintenance check is risk, not permission to replace or erase a relationship.
            if (Relationship_Personal != null && !Relationship_Personal.AllowsNaturalReconsideration(this, !isA_Personal)) return;
            if (this.relationshipTypeID_Personal != "") Debug.Log($"{Owner.CallName} Relationship CANNOT MAINTAIN RELATIONSHIP ID {this.relationshipTypeID_Personal}");
            bool isA = false;
            RelationshipType relation = null;
            var reverse = Target.Relationships.FindRelationshipWith(Owner);
            foreach (var rel in scr_System_Serializer.current.MasterList.RelationshipTypes.ProposableRelationships)
            {
                if (rel == this.Relationship_Personal) continue;
                // Inequal types (e.g. bully) are checked isA=false first: that side carries the real
                // Requirements gate (e.g. Fear-based), while the isA=true side may have no Requirements
                // of its own and would otherwise trivially match first regardless of which party
                // actually qualifies, reversing which side becomes which role.
                // SupportsPersonalRelationship: a proposal without the kojo it needs would end before its question
                if (!rel.isEqualRelationship && rel.isValid(this, true) && rel.CanMaintain(reverse, false)
                    && SupportsPersonalRelationship(rel, false))
                {
                    relation = rel;
                    isA = false;
                    break;
                }
                // For an Inequal type, isA=true (the A_to_B side) only gets to independently trigger
                // formation if A_to_B actually defines its own Requirements. Otherwise its only real
                // check left is CanMaintain(reverse,...) - a MaintenanceRequirements bar meant to keep an
                // already-formed relationship alive, not gate entry - which is loose enough that it can
                // wrongly win over the isA=false branch above whenever that branch's stricter Requirements
                // (e.g. mood/stress) momentarily aren't all satisfied. isA=true should only ever be reached
                // via propagation from the other party's isA=false formation in that case.
                else if ((rel.isEqualRelationship || rel.requireTargetValidation(false)) && rel.isValid(this, false) && rel.CanMaintain(reverse, true)
                    && SupportsPersonalRelationship(rel, true))
                {
                    // whether this goes through the ask-permission event or sets directly is decided in TryChangeRelationship
                    relation = rel;
                    isA = true;
                    break;
                }
            }

            TryChangeRelationship(relation, isA);
        }
    }

    /// <summary>
    /// Whether both characters' personalities author the kojo relation needs (RelationshipType.IsSupportedBy):
    /// Owner on side isA, Target on side !isA. The player never speaks relationship kojo, so the player side passes.
    /// </summary>
    public bool SupportsPersonalRelationship(RelationshipType relation, bool isA)
    {
        if (relation == null) return false;
        if (Owner.RefID != 0 && !relation.IsSupportedBy(Owner.Relationships.Personality, isA)) return false;
        var target = Target;
        return target == null || target.RefID == 0 || relation.IsSupportedBy(target.Relationships.Personality, !isA);
    }

    protected void TryChangeRelationship(RelationshipType relation, bool isA, bool isUpgrade = false)
    {
        if (relation != null)
        {
            var reverse = Target.Relationships.FindRelationshipWith(Owner);
            var original = Relationship_Personal;
            int version = personalRelationshipVersion;
            int reverseVersion = reverse.personalRelationshipVersion;
            bool resolved = false;

            bool StillValid()
            {
                if (resolved || !CanCheckNaturalRelationship() || personalRelationshipVersion != version
                    || reverse.personalRelationshipVersion != reverseVersion
                    || Target.Relationships.PeekRelationshipWith(Owner) != reverse
                    || Owner.Relationships.PeekRelationshipWith(Target) != this
                    || scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(relation.ID) != relation) return false;
                if (relation.requireTargetValidation(!isA) && Target.Stats.isConsciousnessUnconscious) return false;
                if (isUpgrade)
                    return original != null && original.CanMaintain(this, !isA_Personal)
                        && original.CanUpgradeTo(this, relation, isA);
                if (original != null && (original.CanMaintain(this, !isA_Personal)
                    || !original.AllowsNaturalReconsideration(this, !isA_Personal))) return false;
                if (!scr_System_Serializer.current.MasterList.RelationshipTypes.ProposableRelationships.Contains(relation)) return false;
                return isA
                    ? (relation.isEqualRelationship || relation.requireTargetValidation(false))
                        && relation.isValid(this, false) && relation.CanMaintain(reverse, true)
                    : !relation.isEqualRelationship && relation.isValid(this, true) && relation.CanMaintain(reverse, false);
            }

            if (!StillValid()) return;
            // Throttle both directions so refusal cannot immediately turn into a reverse-side proposal.
            RelationshipCooldown = reverse.RelationshipCooldown = 6;
            if (relation.canPropose(!isA) && relation.requireTargetValidation(!isA))
            {
                Debug.Log($"{Owner.CallName} new Relationship {relation.DisplayName} require validation, setting up event");
                // first log kojo for asking relation
                var eventID = $"{relation.ID}_propose{(relation.isEqualRelationship ? "" : isA ? "_A" : "_B")}";
                //

                // send event to ask permission
                var evinst = new EventInstance(Owner, "RequestRelationshipChange", "");
                evinst.AppendStrings.Add("targetRel", new List<string>() { eventID });
                //LogKojoMessage(eventID,"", evinst.message);
                evinst.Targets.Add("target", new List<Character_Trainable>() { Target });

                var npcCallback = new List<Action>();
                npcCallback.Add(() =>
                {
                    if (!StillValid()) { resolved = true; return; }
                    resolved = true;
                    reverse.TryAcceptRelationship(relation, !isA);
                });
                evinst.FunctionCalls.Add("acceptanceCheck", npcCallback);

                var acceptCallback = new List<Action>();
                acceptCallback.Add(() =>
                {
                    if (!StillValid()) { resolved = true; return; }
                    resolved = true;
                    SetPersonalRelationship(relation, isA, true, true);
                });
                evinst.FunctionCalls.Add("accept", acceptCallback);

                var refuseCallback = new List<Action>();
                refuseCallback.Add(() =>
                {
                    if (!StillValid()) { resolved = true; return; }
                    resolved = true;
                    reverse.NotifyRefuse(relation, !isA);
                });
                evinst.FunctionCalls.Add("refuse", refuseCallback);

                evinst.AppendStrings.Add("original", new List<string>() { this.Relationship_Personal == null ? "-" : Relationship_Personal.GetDisplayName(Owner, !this.isA_Personal) });
                evinst.AppendStrings.Add("new", new List<string>() { relation.GetDisplayName(Owner, !isA) });

                scr_UpdateHandler.current.EventHandler.StartEventAuto(evinst);
            }
            else
            {
                Debug.Log($"{Owner.CallName} new Relationship {relation.DisplayName} does not require validation, changing");
                resolved = true;
                SetPersonalRelationship(relation, isA, true);
            }
        }
        else
        {
            if (Relationship_Personal == null)
            {   // no change
                RelationshipCooldown = 0;
            }
            else
            {   // break
                RelationshipCooldown = 6;
                //Debug.LogError("Wiping existing relationships ?!");
                SetPersonalRelationship(null, isA, true);
            }
        }
    }


    public void TryAcceptRelationship(RelationshipType relation, bool isA)
    {
        if (relation.isValid(this, !isA))
        {
            SetPersonalRelationship(relation, isA, true, true);
        }
        else
        {
            NotifyRefuse(relation, isA);
        }
    }

    protected void NotifyRefuse(RelationshipType relation, bool isA)
    {
        RelationshipCooldown = Target.Relationships.FindRelationshipWith(Owner).RelationshipCooldown = 6;
        var refuseID = $"{relation.ID}_refuse{(relation.isEqualRelationship ? "" : isA ? "_A" : "_B")}";
        LogKojoMessage(refuseID);
        Target.Relationships.FindRelationshipWith(Owner).NotifyRefused(relation, !isA);
        var v = Owner.Memory.AddEntryMSG(LocalizeDictionary.QueryThenParse("ui_memory_relationship_refuse")
            .Replace("$target$", Target.FirstName)
            .Replace("$relationship$", relation.GetDisplayName(Owner, !isA)), new List<string>() { "forbidMerge", "important" });
        v.disableRoomName = true;
    }
    protected void NotifyRefused(RelationshipType relation, bool isA)
    {
        var refuseID = $"{relation.ID}_refused{(relation.isEqualRelationship ? "" : isA ? "_A" : "_B")}";
        LogKojoMessage(refuseID);
        var v = Owner.Memory.AddEntryMSG(LocalizeDictionary.QueryThenParse("ui_memory_relationship_refused")
            .Replace("$target$",Target.FirstName)
            .Replace("$relationship$", relation.GetDisplayName(Owner, !isA)), new List<string>() { "forbidMerge", "important" });
        v.disableRoomName = true;
    }

    protected void LogKojoMessage(string s, string suffix = "", MessageCollect m = null)
    {
        if (s == "") return;
        if (Owner.RefID == 0) return;
        var kol = new KojoCollector(Owner, s, "");
        kol.LoadRel(this);
        kol = Owner.Relationships.GetKOJOMessage_Suffix(kol, m);
        //var kojo = Owner.Relationships.Personality.GetKOJOMessage(s, this, new List<string>(), new List<string>());
        if (kol != null)
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"[{Owner.FirstName}] -> [{Target.FirstName}] get kojomsg for event [{s}]");
            kol.ReplaceString("$self$", Owner.FirstName);
            kol.ReplaceString("$target$", Target.FirstName);
            //kol.message = kojo.message.Replace("$self$", Owner.FirstName).Replace();
           // bool recording = Owner.CurrentRoom != null && Owner.CurrentRoom.HasRecording;
            //bool visible = Owner.RefID == 0 || Target.RefID == 0;

            if (m == null)
            {
                scr_UpdateHandler.current.AppendKojoMessage(kol, Owner.CurrentRoom );
                //scr_UpdateHandler.current.AppendKojoMessage(kojo, visible, recording ? Owner.CurrentRoom : null);
               // if (visible) scr_UpdateHandler.current.FlushCollectedLogs_PreEvents();
            }
            else
            {
                // if m exist, then it means its a event message request
                // in such cases, do not log recording
                m.AddKojo(kol, null);
            }
            
        }
    }
    public bool HasPermission_Follow()
    {
        return PermissionService.HasPermission(this, "permission_follow");
    }
    public bool HasPermission_Intimacy_Low()
    {
        return PermissionService.HasPermission(this, "permission_intimacy_low");
    }
    public bool HasPermission_Intimacy_Medium()
    {
        return PermissionService.HasPermission(this, "permission_intimacy_medium");
    }
    public bool HasPermission_Intimacy_High()
    {
        return PermissionService.HasPermission(this, "permission_intimacy_high");
    }
    // Family permission retired: its creampie consequences are PermissionDefinition.consequences of
    // permission_sex_unprotected / permission_sex_anal / permission_sex_dangerday_creampie (PermissionConsequences).

    internal IEnumerable<PermissionRelationshipSource> ReadPermissionSources()
    {
        var campaign = scr_System_CampaignManager.current;
        var target = campaign?.FindInstanceByID(targetRefID);
        if (target == null) yield break;
        var types = scr_System_Serializer.current.MasterList.RelationshipTypes;
        var bio = string.IsNullOrEmpty(relationshipTypeID_Bio) ? null : types.GetByID(relationshipTypeID_Bio);
        if (bio != null) yield return new PermissionRelationshipSource(bio, !isA_Bio, PermissionEffectiveSource.BiologicalRelationship);
        var personal = string.IsNullOrEmpty(relationshipTypeID_Personal) ? null : types.GetByID(relationshipTypeID_Personal);
        if (personal != null) yield return new PermissionRelationshipSource(personal, !isA_Personal, PermissionEffectiveSource.PersonalRelationship);

        // Preserve legacy social sources, but resolve current membership instead of the lazy pair cache.
        var party = Owner.FactionManager.CurrentActiveParty;
        if (party != null && party.ManagedRefs.Contains(Owner.RefID) && party.ManagedRefs.Contains(targetRefID)
            && (party.isPrisoner(Owner) || party.isPrisoner(target)))
        {
            var relation = party.GetRelationshipBetween(Owner.RefID, targetRefID, out var isA, silent: true);
            if (relation != null) yield return new PermissionRelationshipSource(relation, !isA, PermissionEffectiveSource.SocialRelationship, party);
        }

        bool added = false;
        foreach (var faction in Owner.FactionManager.Factions)
        {
            if (faction == null || !faction.isManagedChara(Owner.RefID) || !faction.isManagedChara(targetRefID)) continue;
            var relation = faction.GetRelationshipBetween(Owner.RefID, targetRefID, out var isA, silent: true);
            if (relation == null) continue;
            added = true;
            yield return new PermissionRelationshipSource(relation, !isA, PermissionEffectiveSource.SocialRelationship, faction);
        }
        if (!added && Owner.FactionManager.HomeFactions.Count > 0)
        {
            var home = Owner.FactionManager.HomeFactions[0];
            var relation = relationshipScoresSum >= 100 ? home.Relationship_Acquaintance : home.Relationship_Stranger;
            if (relation != null) yield return new PermissionRelationshipSource(relation, true, PermissionEffectiveSource.SocialRelationship, home);
        }
    }

    /// <summary>
    /// Whether Owner agrees when Target asks them to cancel their recreation booking (Opt_CancelBooking, the
    /// AcceptBookingCancelRequest Result). Always yes for now - the hook for a relationship-based rule.
    /// </summary>
    public bool AcceptBookingCancelRequest(RecreationBooking booking)
    {
        return true;
    }

    /// <summary>
    /// Whether one of this relationship's types - bio, personal, or social (per shared faction) - is one of typeIDs
    /// (null/empty = any). A plain ID matches whichever side Owner is on (TargetScope.SelfRelationships); "&lt;ID&gt;:A" /
    /// "&lt;ID&gt;:B" match only when Owner is on that side of an inequal type (Owner on side A when isA, as
    /// SupportsPersonalRelationship) - e.g. relationship_parent:A = Owner is the parent.
    /// </summary>
    public bool HasRelationshipType(ICollection<string> typeIDs)
    {
        if (typeIDs == null || typeIDs.Count == 0) return true;
        if (Relationship_Bio != null && MatchesType(typeIDs, Relationship_Bio.ID, isA_Bio)) return true;
        if (Relationship_Personal != null && MatchesType(typeIDs, Relationship_Personal.ID, isA_Personal)) return true;
        foreach (var key in Relationship_Social_Keys)
            if (tryGetSocialFaction(key, out var rel, out bool isA) && rel != null && MatchesType(typeIDs, rel.ID, isA)) return true;
        return false;
    }

    /// <summary>typeIDs names typeID, plainly or with Owner's side suffix (":A" when ownerIsA, ":B" otherwise).</summary>
    static bool MatchesType(ICollection<string> typeIDs, string typeID, bool ownerIsA)
    {
        foreach (var id in typeIDs)
        {
            if (id == null || !id.StartsWith(typeID, StringComparison.Ordinal)) continue;
            if (id.Length == typeID.Length) return true;
            if (id.Length == typeID.Length + 2 && id[typeID.Length] == ':')
            {
                char side = id[typeID.Length + 1];
                if (side == (ownerIsA ? 'A' : 'B')) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether one of this relationship's types - biological, personal, or a social one (the acquaintance / stranger
    /// fallback included) - carries one of tags (RelationshipType.tags, of Owner's side for an unequal type). Empty = any.
    /// </summary>
    public bool HasRelationshipTag(ICollection<string> tags)
    {
        if (tags == null || tags.Count == 0) return true;
        if (TypeHasTag(Relationship_Bio, !isA_Bio, tags)) return true;
        if (TypeHasTag(Relationship_Personal, !isA_Personal, tags)) return true;
        foreach (var key in Relationship_Social_Keys)
            if (tryGetSocialFaction(key, out var rel, out bool isA) && TypeHasTag(rel, !isA, tags)) return true;
        return false;
    }

    static readonly string[] RemoteContactTags = { RemoteCommunicationUtility.Tag_GrantsRemoteContact };
    /// <summary>The current personal relationship type (Owner's side) carries grants_remote_contact.</summary>
    [JsonIgnore] public bool PersonalGrantsRemoteContact { get { return TypeHasTag(Relationship_Personal, !isA_Personal, RemoteContactTags); } }
    [JsonIgnore] public bool IsBullyVictim => Relationship_Personal != null && Relationship_Personal.ID == "relationship_bully" && !isA_Personal;

    static bool TypeHasTag(RelationshipType type, bool isB, ICollection<string> tags)
    {
        if (type == null) return false;
        if (type.tags != null)
            for (int i = 0; i < type.tags.Count; i++) if (tags.Contains(type.tags[i])) return true;
        var side = type.GetPermissionSide(isB);
        if (side != null && side != type && side.tags != null)
            for (int i = 0; i < side.tags.Count; i++) if (tags.Contains(side.tags[i])) return true;
        return false;
    }

    /// <summary>
    /// Whether Owner can feel sexual attraction toward Target, per Owner's trait_GenderPreference trait
    /// and both characters' resolved InteractionGenderType. Always false in safe mode. Recomputed so
    /// live trait, gender and CentralControl preference changes take effect immediately.
    /// </summary>
    [JsonIgnore]
    public bool CanBeAttractedTo => IsSexuallyAttractedTo(Owner, Target);

    internal static bool IsSexuallyAttractedTo(Character_Trainable owner, Character_Trainable target)
    {
        var control = scr_System_CentralControl.current;
        if (control == null || control.isSafeMode || owner?.Stats == null || target == null
            || owner.Stats.HasTrait("trait_GenderPreference_none")) return false;
        bool heterosexual = owner.Stats.HasTrait("trait_GenderPreference_hetero");
        if (!heterosexual && !owner.Stats.HasTrait("trait_GenderPreference_homo")) return true;

        var ownerGender = control.GetGenderSimple(owner);
        var targetGender = control.GetGenderSimple(target);
        if (ownerGender == InteractionGenderType.ambi || ownerGender == InteractionGenderType.none
            || targetGender == InteractionGenderType.ambi || targetGender == InteractionGenderType.none) return false;
        return heterosexual ? ownerGender != targetGender : ownerGender == targetGender;
    }

    public void SetPersonalRelationship(RelationshipType a, bool isA, bool sendKojo, bool propagate = true)
    {
        var memString = a != null ? LocalizeDictionary.QueryThenParse("ui_memory_relationship_change") : LocalizeDictionary.QueryThenParse("ui_memory_relationship_end");

        memString = memString.Replace("$target$", Target.FirstName);
        memString = a != null ? memString.Replace("$relationship$", a.GetDisplayName(Owner, !isA))
            : memString.Replace("$relationship$", _Relationship_Personal.GetDisplayName(Owner, !isA_Personal));

        if (sendKojo && Owner.RefID != 0)
        {
            //Debug.Log($"{a == null} {relationshipTypeID_Personal == ""}");
            var eventID = a != null ? $"{a.ID}_set{(a.isEqualRelationship ? "" : isA ? "_A" : "_B")}"
                : this.relationshipTypeID_Personal != "" ? $"{this.relationshipTypeID_Personal}_break{(_Relationship_Personal.isEqualRelationship ? "" : isA ? "_A" : "_B")}" : "";

            LogKojoMessage(eventID);
        }

        var desc = new DescriptionCollector($"[{memString}]");
        // do not load rel, cuz it will consider target actor as relevantActor. we dont want that.
        desc.relevantActors.Add(Owner.RefID);
        scr_UpdateHandler.current.AppendMessageAfter(desc, Owner.CurrentRoom, true);

        RelationshipCooldown = 6;

        var v = Owner.Memory.AddEntryMSG(memString, new List<string>() { "forbidMerge","important" });
        v.disableRoomName = true;

        personalRelationshipVersion++;
        this._Relationship_Personal = a;
        this.relationshipTypeID_Personal = a == null ? "" : a.ID;
        this.isA_Personal = isA;

        OnRelationshioChange();
        if (a != null && !hasRemoteContact && PersonalGrantsRemoteContact) RemoteCommunicationUtility.GrantRemoteContact(Owner, Target);
        if (propagate) this.Target.Relationships.FindRelationshipWith(this.Owner).SetPersonalRelationship(a, !isA, sendKojo, false);
    }

    public void NotifyFactionChange()
    {
        UpdateSocialFactions();
        OnRelationshioChange();
        ClearEPCache();
    }

    protected void OnRelationshioChange()
    {
        _trustCap_cached = false;
        ClearEPCache();
        Manager?.MarkMoodletsDirty();   // relationship types add score bonuses (Trust_Bonus etc.)
    }


    [JsonIgnore] public RelationshipManager Manager = null;// { get { return _manager; } }
    [JsonIgnore] public Character_Trainable Owner { get { return this.Manager.Owner; } }

    public void ChangePersonalRelationship(string newID, bool isA = false)
    {
        personalRelationshipVersion++;
        relationshipTypeID_Personal = newID;
        _Relationship_Personal = null;
        this.isA_Personal = isA;
        OnRelationshioChange();
        if (!hasRemoteContact && PersonalGrantsRemoteContact) RemoteCommunicationUtility.GrantRemoteContact(Owner, Target);
    }

    public void ChangeBiologicalRelationship(string newID, bool isA = false)
    {
        relationshipTypeID_Bio = newID;
        _Relationship_Bio = null;
        this.isA_Bio = isA;
        OnRelationshioChange();
    }
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    [DefaultValue("")]
    string relationshipTypeID_Bio = "";
    protected RelationshipType _Relationship_Bio = null;
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool isA_Bio = false;
    [JsonIgnore]
    public RelationshipType Relationship_Bio
    {
        get
        {
            if (Target == null) return null;
            if (relationshipTypeID_Bio == "") return null;
            if (_Relationship_Bio == null) _Relationship_Bio = scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(relationshipTypeID_Bio);
            return _Relationship_Bio;
        }
    }

    //protected RelationshipType _Relationship_Social = null;
    //[JsonIgnore] public bool isA_Social = false;

    List<I_IsJobGiver> _relationship_Social_Keys = null;

    [JsonIgnore]
    public
    List<I_IsJobGiver> Relationship_Social_Keys
    {
        get
        {
            if (_relationship_Social_Keys == null)
            {
                UpdateSocialFactions();
            }
            return _relationship_Social_Keys;
        }
    }
    Dictionary<I_IsJobGiver, RelationshipType> rel_per_faction = null;
    Dictionary<I_IsJobGiver, bool> rel_per_faction_isa = null;

    void UpdateSocialFactions()
    {
        _relationship_Social_Keys = new List<I_IsJobGiver>();
        rel_per_faction = new Dictionary<I_IsJobGiver, RelationshipType>();
        rel_per_faction_isa = new Dictionary<I_IsJobGiver, bool>();
        if (targetRefID == -1) return;
        if (Owner.FactionManager.CurrentActiveParty != null)
        {
            var party = Owner.FactionManager.CurrentActiveParty;
            if (party.ManagedChara.Contains(Target) && (party.isPrisoner(Owner) || party.isPrisoner(Target)))
            {
                var relation = party.GetRelationshipBetween(Owner.RefID, Target.RefID, out var social);
                if (relation != null)
                {
                    _relationship_Social_Keys.Add(party);
                    rel_per_faction.Add(party, relation);
                    rel_per_faction_isa.Add(party, social);
                }
            }
        }

        bool added = false;
        foreach(var faction in Owner.FactionManager.Factions)
        {
            if (!faction.isManagedChara(targetRefID)) continue;
            var rel = faction.GetRelationshipBetween(Owner.RefID, targetRefID, out var isa);
            if (rel != null)
            {
                _relationship_Social_Keys.Add(faction);
                rel_per_faction.Add(faction, rel);
                rel_per_faction_isa.Add(faction, isa);
                added = true;
            }
        }

        if (!added && Owner.FactionManager.HomeFactions.Count > 0)
        {
            var home = Owner.FactionManager.HomeFactions[0];
            var rel = relationshipScoresSum >= 100 ? home.Relationship_Acquaintance : home.Relationship_Stranger;
            _relationship_Social_Keys.Add(home);
            rel_per_faction.Add(home, rel);
            rel_per_faction_isa.Add(home, false);
        }
    }
    public bool tryGetSocialFaction(I_IsJobGiver faction, out RelationshipType rel, out bool isA)
    {
        if (rel_per_faction.TryGetValue(faction, out rel))
        {
            if (rel_per_faction_isa.TryGetValue(faction, out isA)) return true;
            isA = false;
            return true;
        }
        else
        {
            isA = false;
            return false;
        }
    }

    [JsonIgnore]
    public int TrustCap { get
        {
            if (!_trustCap_cached)
            {
                UpdateTrustCap();
            }
            return _trustCap;
        } }
    bool _trustCap_cached = false;
    int _trustCap = 0;
    [JsonIgnore]
    public string TrustCap_Tooltip { get
        {
            if (!_trustCap_cached)
            {
                UpdateTrustCap();
            }
            return _trustCap_tooltip;
        } }
    string _trustCap_tooltip = "";
    const int TrustCap_Base = 25;
    protected void UpdateTrustCap()
    {
        _trustCap = TrustCap_Base;
        _trustCap_tooltip = LocalizeDictionary.QueryThenParse("relationship_trust_cap_uiDisplay").Replace("$value$", $"{_trustCap}");

        if (Relationship_Bio != null)
        {
            var i = Relationship_Bio.GetTrustCapIncrease(!isA_Bio);
            if (i != 0)
            {
                _trustCap += i;
                _trustCap_tooltip += $"{i.ToString("+0;-#")}{Relationship_Bio.GetDisplayName(Owner, !isA_Bio)}";
            }
        }
        foreach(var key in Relationship_Social_Keys)
        {
            if (tryGetSocialFaction(key, out var rel, out var isa) && rel != null)
            {
                var i = rel.GetTrustCapIncrease(!isa);
                if (i != 0)
                {
                    _trustCap += i;
                    _trustCap_tooltip += $"{i.ToString("+0;-#")}{rel.GetDisplayName(Owner, !isa)}";
                }

            }
        }
        if (Relationship_Personal != null)
        {
            var i = Relationship_Personal.GetTrustCapIncrease(!isA_Personal);
            if (i != 0)
            {
                _trustCap += i;
                _trustCap_tooltip += $"{i.ToString("+0;-#")}{Relationship_Personal.GetDisplayName(Owner, !isA_Personal)}";
            }
        }
        _trustCap_cached = true;
    }


    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    [DefaultValue("")]
    string relationshipTypeID_Personal = "";
    protected RelationshipType _Relationship_Personal = null;
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool isA_Personal = false;
    [JsonIgnore]
    public RelationshipType Relationship_Personal
    {
        get
        {
            if (Target == null) return null;
            if (relationshipTypeID_Personal == "") return null;
            if (_Relationship_Personal == null) _Relationship_Personal = scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(relationshipTypeID_Personal);
            return _Relationship_Personal;
        }
    }

    [JsonIgnore] public int TargetID { get { return targetRefID; } }
    protected Character_Trainable _target = null;
    [JsonIgnore]
    public Character_Trainable Target
    {
        get
        {
            if (_target == null && targetRefID >= 0) _target = scr_System_CampaignManager.current.FindInstanceByID(targetRefID);
            return _target;
        }
    }

    [JsonIgnore] public string TargetBaseID { get { return targetBaseID; } }
    [JsonIgnore] public string TargetRaceID { get { return targetRaceID; } }
    [JsonProperty] float[] relationshipScores = new float[5] { 0f, 0f, 0f, 0f, 0f };

    [System.Runtime.Serialization.OnDeserialized]
    void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
    {
        FloorScores(relationshipScores);
    }

    internal static void FloorScores(float[] scores)
    {
        if (scores == null) return;
        for (int i = 0; i < scores.Length; i++)
            if (scores[i] < 0 && !float.IsInfinity(scores[i])) scores[i] = 0;
    }

    [JsonIgnore]
    protected int relationshipScoresSum { get
        {
            float sum = 0f;
            foreach (var i in relationshipScores) sum += i;
            return (int)sum;
        } }

    [JsonIgnore]
    public string Debug_RelationshipScores
    {
        get
        {
            return $"| {RelationshipScoreType.Trust} {relationshipScores[(int)RelationshipScoreType.Trust]} | " +
                $"{RelationshipScoreType.Fear} {relationshipScores[(int)RelationshipScoreType.Fear]} |" +
                $"{RelationshipScoreType.Goodwill} {relationshipScores[(int)RelationshipScoreType.Goodwill]} |" +
                $"{RelationshipScoreType.Badwill} {relationshipScores[(int)RelationshipScoreType.Badwill]} |" +
                $"{RelationshipScoreType.Desire} {relationshipScores[(int)RelationshipScoreType.Desire]} |";
        }
    }


    [JsonIgnore]
    public float Trust_Base
    {
        get
        {
            return relationshipScores[(int)RelationshipScoreType.Trust];
        }
    }
    [JsonIgnore]
    public float Trust_Bonus
    {
        get
        {
            var score = 0f
               + (Relationship_Personal == null ? 0 : Relationship_Personal.GetRelModForStat(this.isA_Personal, RelationshipScoreType.Trust))
               + (Relationship_Bio == null ? 0 : Relationship_Bio.GetRelModForStat(this.isA_Bio, RelationshipScoreType.Trust));

            foreach (var key in Relationship_Social_Keys)
            {
                if (tryGetSocialFaction(key, out var rel, out var isa) && rel != null)
                {
                    score += rel.GetRelModForStat(isa, RelationshipScoreType.Trust);
                }
            }

            return score;
        }
    }
    [JsonIgnore]
    public float Trust_Raw
    {
        get
        {
            return Math.Max(0f, Trust_Base + Trust_Bonus);
        }
    }
    [JsonIgnore]
    public float Trust_Mult
    {
        get
        {
            return (float)Manager.CurrentPrideMod;
        }
    }
    [JsonIgnore]
    public float Trust
    {
        get
        {
            return Trust_Raw * Trust_Mult;
        }
    }


    [JsonIgnore]
    public float Fear_Base
    {
        get
        {
            return relationshipScores[(int)RelationshipScoreType.Fear];
        }
    }
    [JsonIgnore]
    public float Fear_Bonus
    {
        get
        {
            var score = 0f
                + (Relationship_Personal == null ? 0 : Relationship_Personal.GetRelModForStat(this.isA_Personal, RelationshipScoreType.Fear))

                + (Relationship_Bio == null ? 0 : Relationship_Bio.GetRelModForStat(this.isA_Bio, RelationshipScoreType.Fear));

            foreach (var key in Relationship_Social_Keys)
            {
                if (tryGetSocialFaction(key, out var rel, out var isa) && rel != null)
                {
                    score += rel.GetRelModForStat(isa, RelationshipScoreType.Fear);
                }
            }

            return score;
        }
    }

    [JsonIgnore]
    public float Fear_Raw
    {
        get
        {
            return Math.Max(0f, Fear_Base + Fear_Bonus);
        }
    }
    protected float Fear_Mult
    {
        get
        {
            if (Owner.Stats.Stress == null) return 0;
            float fearDiv = (1 - (Owner.Stats.Mood != null && Owner.Stats.Mood.Severity >= 1 ? 1 : 0) - (Owner.Stats.Stress.Severity)) / 2;
            //Math.Max(1, 1 + Math.Abs(Owner.Stats.Mood.Severity >= 1 ? Owner.Stats.Mood.Severity : 0) + Math.Abs(Owner.Stats.Stress.Severity > -1 ? Owner.Stats.Mood.Severity + 1 : 0));
            return fearDiv > 0 ? fearDiv : 0;
        }
    }
    [JsonIgnore]
    public float Fear
    {
        get
        {
            return Fear_Raw * Fear_Mult;
        }
    }

    [JsonIgnore]
    public float Badwill_Base
    {
        get
        {
            return relationshipScores[(int)RelationshipScoreType.Badwill];
        }
    }
    [JsonIgnore]
    public float Badwill_Bonus
    {
        get
        {
            var score = 0f
                + (Relationship_Personal == null ? 0 : Relationship_Personal.GetRelModForStat(this.isA_Personal, RelationshipScoreType.Badwill))
                + (Relationship_Bio == null ? 0 : Relationship_Bio.GetRelModForStat(this.isA_Bio, RelationshipScoreType.Badwill));

            foreach (var key in Relationship_Social_Keys)
            {
                if (tryGetSocialFaction(key, out var rel, out var isa) && rel != null)
                {
                    score += rel.GetRelModForStat(isa, RelationshipScoreType.Badwill);
                }
            }

            return score;
        }
    }
    [JsonIgnore]
    public float Badwill_Raw
    {
        get
        {
            return Math.Max(0f, Badwill_Base + Badwill_Bonus);
        }
    }

    /// <summary>
    /// Goodwill/Badwill_Mult's Mood contribution, stepped to match Mood's own displayed tiers
    /// (Owner.Stats.Mood.SeverityIndex) instead of a continuous ramp whose zero-point used to fall
    /// mid-tier, invisible to the player. Nothing here is hardcoded to Mood's current tier count/labels:
    /// the neutral tier and tier count are both read from the live chara_status_mood definition and
    /// cached on first use, and the per-step increment is *derived* from however many tiers exist on
    /// each side of neutral - so the worst tier always reads 10% and the best tier always reads 90%,
    /// regardless of how many tiers Mood has, and even if the tier layout isn't symmetric around
    /// neutral (steps are sized independently per side). Badwill is the mirror image of Goodwill
    /// (1 - GoodwillTierValue) around the same 50% neutral baseline.
    /// </summary>
    const float MoodTierMult_Extreme = 0.90f; // best tier's Goodwill value; worst tier is its mirror (1 - this)
    const float MoodTierMult_Neutral = 0.50f;
    static int _moodMidTierIndex = -1;
    static int _moodTierCountCached = -1;

    static void EnsureMoodTierCacheInit(StatusEx_Base moodBase)
    {
        if (_moodTierCountCached == moodBase.variants.Count) return; // already cached; also re-caches if the definition's tier count changed
        _moodTierCountCached = moodBase.variants.Count;
        _moodMidTierIndex = moodBase.variants.Count - 1; // fallback mirrors StatusEx_Instance.UpdateIndex()'s own fallback
        for (int i = 0; i < moodBase.variants.Count; i++)
        {
            if (0f <= moodBase.variants[i].threshold) { _moodMidTierIndex = i; break; }
        }
    }

    /// <summary>Goodwill's own tier value in [0,1], neutral=0.5, worst tier=0.1, best tier=0.9.</summary>
    static float GoodwillMoodTierValue(StatusEx_Instance mood)
    {
        EnsureMoodTierCacheInit(mood.BaseRef);
        int diff = mood.SeverityIndex - _moodMidTierIndex; // >0 better than neutral, <0 worse

        if (diff == 0) return MoodTierMult_Neutral;

        if (diff > 0)
        {
            int distToBestTier = (_moodTierCountCached - 1) - _moodMidTierIndex;
            float step = distToBestTier > 0 ? (MoodTierMult_Extreme - MoodTierMult_Neutral) / distToBestTier : 0f;
            return MoodTierMult_Neutral + diff * step;
        }
        else
        {
            int distToWorstTier = _moodMidTierIndex;
            float step = distToWorstTier > 0 ? (MoodTierMult_Neutral - (1f - MoodTierMult_Extreme)) / distToWorstTier : 0f;
            return MoodTierMult_Neutral + diff * step; // diff negative, so this subtracts
        }
    }

    static float MoodTierMult(StatusEx_Instance mood, bool positive)
    {
        float goodwillValue = Math.Clamp(GoodwillMoodTierValue(mood), 0f, 1f);
        return positive ? goodwillValue : 1f - goodwillValue;
    }

    protected float Badwill_Mult
    {
        get
        {
            float moodTerm = Owner.Stats.Mood == null ? 0.5f : MoodTierMult(Owner.Stats.Mood, positive: false);
            float stressTerm = (Owner.Stats.Stress != null && Owner.Stats.Stress.Severity <= -1 ? -Owner.Stats.Stress.Severity : 0) / 4;
            return moodTerm + stressTerm;
        }
    }
    [JsonIgnore]
    public float Badwill
    {
        get
        {
            var result = Badwill_Raw * Badwill_Mult;
            return result > Fear ? result : 0;
        }
    }
    [JsonIgnore]
    public float Goodwill_Base
    {
        get
        {
            return relationshipScores[(int)RelationshipScoreType.Goodwill];
        }
    }
    [JsonIgnore]
    public float Goodwill_Bonus
    {
        get
        {
            var score = 0f
                + (Relationship_Personal == null ? 0 : Relationship_Personal.GetRelModForStat(this.isA_Personal, RelationshipScoreType.Goodwill))
                + (Relationship_Bio == null ? 0 : Relationship_Bio.GetRelModForStat(this.isA_Bio, RelationshipScoreType.Goodwill));

            foreach (var key in Relationship_Social_Keys)
            {
                if (tryGetSocialFaction(key, out var rel, out var isa) && rel != null)
                {
                    score += rel.GetRelModForStat(isa, RelationshipScoreType.Goodwill);
                }
            }
            return score;
        }
    }
    [JsonIgnore]
    public float Goodwill_Raw
    {
        get
        {
            return Math.Max(0f, Goodwill_Base + Goodwill_Bonus);
        }
    }

    protected float Goodwill_Mult
    {
        get
        {
            float moodTerm = Owner.Stats.Mood == null ? 0.5f : MoodTierMult(Owner.Stats.Mood, positive: true);
            float stressTerm = (Owner.Stats.Stress != null && Owner.Stats.Stress.Severity <= -1 ? -Owner.Stats.Stress.Severity : 0) / 4;
            return moodTerm + stressTerm;
        }
    }
    [JsonIgnore]
    public float Goodwill
    {
        get
        {
            var result = Goodwill_Raw * Goodwill_Mult;
            return result > Fear ? result : 0;
        }
    }
    [JsonIgnore]
    public float Desire_Base
    {
        get
        {
            return relationshipScores[(int)RelationshipScoreType.Desire];
        }
    }
    [JsonIgnore]
    public float Desire_Bonus
    {
        get
        {
            var score = 0f
                + (Relationship_Personal == null ? 0 : Relationship_Personal.GetRelModForStat(this.isA_Personal, RelationshipScoreType.Desire))
                + (Relationship_Bio == null ? 0 : Relationship_Bio.GetRelModForStat(this.isA_Bio, RelationshipScoreType.Desire));


            foreach (var key in Relationship_Social_Keys)
            {
                if (tryGetSocialFaction(key, out var rel, out var isa) && rel != null)
                {
                    score += rel.GetRelModForStat(isa, RelationshipScoreType.Desire);
                }
            }
            return score;
        }
    }

    [JsonIgnore]
    public float Desire_Raw
    {
        get
        {
            return Math.Max(0f, Desire_Base + Desire_Bonus);
        }
    }

    /// <summary>
    /// How friendly Owner is toward Target, from the raw scores: Trust - Fear + Goodwill - Badwill + Desire. Orders
    /// event targets (EventScope_Target.orderBy "friendliness").
    /// </summary>
    [JsonIgnore] public float Friendliness_Raw { get { return Trust_Raw - Fear_Raw + Goodwill_Raw - Badwill_Raw + Desire_Raw; } }

    /// <summary>
    /// Whether Owner's relationship toward Target is positive overall: Goodwill + Trust - Badwill - Fear (Desire left out).
    /// RelationshipRequirement score ID "Positivity" (e.g. recreation invitation companions).
    /// </summary>
    [JsonIgnore] public float Positivity_Raw { get { return Goodwill_Raw + Trust_Raw - Badwill_Raw - Fear_Raw; } }
    [JsonIgnore] public float Positivity { get { return Goodwill + Trust - Badwill - Fear; } }

    protected float Desire_Div
    {
        get
        {
            var desireDiv = Math.Max(1, 1 + Manager.RelationshipDesireRank(this));
            return desireDiv;
        }
    }
    protected float Desire_Mult
    {
        get
        {
            if (Owner.Stats.Lust == null) return 0;
            var desireDiv = (Math.Max(0, Owner.Stats.Lust.Severity) + 1) / 2;
            return desireDiv;
        }
    }

    [JsonIgnore] public float Desire { get { return Desire_Raw / Desire_Div * Desire_Mult; } }

    [JsonIgnore]
    public string DesireProgressTooltip => LocalizeDictionary.QueryThenParse("relationship_desire_progress")
        .Replace("$stored$", Desire_Base.ToString("0.##"))
        .Replace("$bonus$", Desire_Bonus.ToString("+0.##;-0.##;0"))
        .Replace("$raw$", Desire_Raw.ToString("0.##"))
        .Replace("$rank$", Desire_Div.ToString("0"))
        .Replace("$lust$", (Owner.Stats.Lust?.Severity ?? 0).ToString("0.##"))
        .Replace("$mult$", Desire_Mult.ToString("0.##"))
        .Replace("$effective$", Desire.ToString("0.##"));

    [JsonIgnore] public string TargetName { get { return this.displayName != "" ? LocalizeDictionary.QueryThenParse(this.displayName) : Target != null ? Target.FirstName : "missing"; } }

    /// <summary>
    /// Which RelationshipScoreType currently has the largest magnitude on this relationship, reading the
    /// final (Mood/Stress/Lust-adjusted) score properties rather than raw or round-delta values. Used by
    /// RelationshipManager.SelectAttitude to flavor-gate EmotionKeys-tagged attitudes off this relationship's
    /// actual current standing instead of off whichever score merely changed most in the triggering round.
    /// None if every score is exactly 0 (e.g. a never-interacted-with target).
    /// </summary>
    [JsonIgnore]
    public RelationshipScoreType DominantScoreType
    {
        get
        {
            RelationshipScoreType best = RelationshipScoreType.None;
            float bestMag = 0f;

            void Consider(RelationshipScoreType type, float value)
            {
                float mag = Math.Abs(value);
                if (mag > bestMag)
                {
                    bestMag = mag;
                    best = type;
                }
            }

            Consider(RelationshipScoreType.Trust, Trust);
            Consider(RelationshipScoreType.Goodwill, Goodwill);
            Consider(RelationshipScoreType.Desire, Desire);
            Consider(RelationshipScoreType.Badwill, Badwill);
            Consider(RelationshipScoreType.Fear, Fear);

            return best;
        }
    }


    public Character_Relationship()
    {

    }

    [JsonIgnore] public string relationText = "";
    public void ReEstablishParent(RelationshipManager manager)
    {
        this.Manager = manager;
        relationText = LocalizeDictionary.QueryThenParse("UI_chara_relationship_text");
    }

    public bool HasRelationship(I_IsJobGiver sourceFaction, RelationshipType rel, bool isA)
    {
        if (this.Relationship_Bio == rel && this.isA_Bio == isA) return true;
        else if (this.Relationship_Personal == rel && this.isA_Personal == isA) return true;
        else if (sourceFaction != null && tryGetSocialFaction(sourceFaction, out var oldrel, out var oldA) && oldrel == rel && oldA == isA) return true;
        else return false;
    }
    /// <summary>
    /// No-op now that Character_Attitude lives on StatsManager (resolved lazily, no per-relationship
    /// resync needed on reload). Kept as a hook since RelationshipManager.PostReloadUpdate calls it per
    /// relationship and other reload-time relationship fixups may still land here in the future.
    /// </summary>
    public void PostReloadUpdate()
    {
    }

    public Character_Relationship(RelationshipManager manager, Character_Trainable target, RelationshipManager.presetRelationship template, string overrideCallName = "", string forceBaseID = "")
    {
        ReEstablishParent(manager);

        this.targetRefID = target.RefID;
        this.targetBaseID = forceBaseID != "" ? forceBaseID : Target.BaseID;
        this.targetRaceID = target.Race != null ? target.Race.ID : "";
        this.displayName = overrideCallName != "" ? overrideCallName : "";

        if (template != null)
        {
            if (template.initialBiologicalRelationship != "")
            {
                this.relationshipTypeID_Bio = template.initialBiologicalRelationship;
                this.isA_Bio = template.initialBiologicalRelationship_isA;
            }

            if (template.initialPersonalRelationship != "")
            {
                this.relationshipTypeID_Personal = template.initialPersonalRelationship;
                this.isA_Personal = template.initialPersonalRelationship_isA;
            }
        }
    }

    /// <summary>
    /// Fills in this relationship's Bio/Personal relationship type + isA from template, but only for
    /// slots not already set (relationshipTypeID_Bio/_Personal == "") - used by
    /// RelationshipManager.ReceivePropagatedPreset to apply an incoming propagated preset onto an
    /// already-existing (e.g. empty placeholder) relationship object without clobbering an
    /// already-set relationship type or touching accumulated relationshipScores/attitude state.
    /// </summary>
    /// <returns>true if any slot was filled in</returns>
    public bool ApplyPresetIfUnset(RelationshipManager.presetRelationship template)
    {
        if (template == null) return false;
        bool applied = false;
        if (relationshipTypeID_Bio == "" && template.initialBiologicalRelationship != "")
        {
            relationshipTypeID_Bio = template.initialBiologicalRelationship;
            isA_Bio = template.initialBiologicalRelationship_isA;
            _Relationship_Bio = null;
            applied = true;
        }
        if (relationshipTypeID_Personal == "" && template.initialPersonalRelationship != "")
        {
            relationshipTypeID_Personal = template.initialPersonalRelationship;
            isA_Personal = template.initialPersonalRelationship_isA;
            _Relationship_Personal = null;
            applied = true;
        }
        if (applied) OnRelationshioChange();
        return applied;
    }

    /// <summary>
    /// Silently overwrites the bio and/or personal relationship slots for a runtime-generated preset (household
    /// relationships or experience plugs) without logging room messages, setting cooldown, or writing a memory entry.
    /// Empty ID leaves that slot unchanged.
    /// </summary>
    public void SetRuntimePresetSlots(string bioID, bool bioIsA, string personalID, bool personalIsA)
    {
        bool changed = false;
        if (!string.IsNullOrEmpty(bioID))
        {
            relationshipTypeID_Bio = bioID;
            isA_Bio = bioIsA;
            _Relationship_Bio = null;
            changed = true;
        }
        if (!string.IsNullOrEmpty(personalID))
        {
            personalRelationshipVersion++;
            relationshipTypeID_Personal = personalID;
            isA_Personal = personalIsA;
            _Relationship_Personal = null;
            changed = true;
        }
        if (changed) OnRelationshioChange();
    }

    /// <summary>
    /// Raises the stored scores so this relationship's preset Bio/Personal types actually qualify, as if the
    /// relationship had formed naturally - otherwise e.g. a preset BFF starting at 0 fails its
    /// MaintenanceRequirements on the first interaction and breaks. Thresholds are read from the types'
    /// own Requirements + MaintenanceRequirements, so relations.json changes apply without data edits.
    /// A type's own RelationshipMod doesn't count toward qualifying for it (natural formation qualifies
    /// before that bonus applies), so BFF starts at stored 75/75 rather than 40/55; Bio's bonus does count
    /// toward the Personal type. Social-faction bonuses are left out - factions may not be assigned yet
    /// at creation, and reading Relationship_Social_Keys here would cache them early. Only ever raises.
    /// </summary>
    public void InitializeScoresFromTypes(bool silent = false)
    {
        var types = scr_System_Serializer.current.MasterList.RelationshipTypes;
        var bio = relationshipTypeID_Bio == "" ? null : types.GetByID(relationshipTypeID_Bio);
        var personal = relationshipTypeID_Personal == "" ? null : types.GetByID(relationshipTypeID_Personal);
        if (bio == null && personal == null) return;

        var scores = (float[])relationshipScores.Clone();
        var bonus = new float[scores.Length];
        if (bio != null)
        {
            bio.RaiseInitialScores(scores, bonus, isA_Bio);
            for (int i = 0; i < bonus.Length; i++) bonus[i] = bio.GetRelModForStat(isA_Bio, (RelationshipScoreType)i);
        }
        if (personal != null) personal.RaiseInitialScores(scores, bonus, isA_Personal);

        // Cap only the preset increase. Keep any higher Trust already inherited or earned.
        int trustCap = TrustCap_Base
            + (bio == null ? 0 : bio.GetTrustCapIncrease(!isA_Bio))
            + (personal == null ? 0 : personal.GetTrustCapIncrease(!isA_Personal));
        int t = (int)RelationshipScoreType.Trust;
        if (scores[t] > trustCap)
        {
            scores[t] = Math.Max(relationshipScores[t], trustCap);

            // Solving left the Personal type's own bonus out, but the real checks count it (e.g. servant's
            // uncapped +50 Trust) - only warn if the clamped Trust still fails once that bonus is included.
            var fullBonus = (float[])bonus.Clone();
            if (personal != null) for (int i = 0; i < fullBonus.Length; i++) fullBonus[i] += personal.GetRelModForStat(isA_Personal, (RelationshipScoreType)i);
            var check = (float[])scores.Clone();
            if (bio != null) bio.RaiseInitialScores(check, fullBonus, isA_Bio);
            if (personal != null) personal.RaiseInitialScores(check, fullBonus, isA_Personal);
            if (!silent && check[t] > scores[t]) Debug.LogWarning($"{Owner.FirstName} -> {targetBaseID} preset relationship needs stored Trust {check[t]} but trust cap is {trustCap}, it will fail its requirements");
        }

        relationshipScores = scores;
        _debugScoreTooltip.Clear();
        if (!silent && scr_System_CentralControl.current.LogPrefs.DLog_Relationships) Debug.Log($"{Owner.FirstName} -> {targetBaseID} preset relationship scores initialized {Debug_RelationshipScores}");
    }

    internal void RestoreInheritedTrust(float trust)
    {
        relationshipScores[(int)RelationshipScoreType.Trust] = Math.Max(0f, trust);
        _debugScoreTooltip.Clear();
        Manager?.MarkMoodletsDirty();
    }

    public void ModRelationValue(RelationshipScoreType type, float value, bool silent = true)
    {
        float current = relationshipScores[(int)type];
        float next = current + value;
        if (type == RelationshipScoreType.Trust && value > 0)
        {
            // Inheritance or a relationship downgrade can leave Trust above the current cap.
            next = Math.Min(next, Math.Max(current, TrustCap));
        }
        relationshipScores[(int)type] = Math.Max(0f, next);

        _debugScoreTooltip.Clear();
        Manager?.MarkMoodletsDirty();   // Trust/Fear, Goodwill/Badwill bands drive this owner's moodlets
        if (!silent) QueueRelationshipCheck();
    }

}
