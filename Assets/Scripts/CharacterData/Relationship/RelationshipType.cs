using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

public class RelationshipType
{

    public bool hide_when_safe = false;

    public List<string> tags = new List<string>();
    public List<string> permissionIDs = new List<string>();
    public List<string> voluntaryServiceCheckSkipPermissions = new List<string>();

    [JsonProperty]
    protected List<string> canUpgradeInto = new List<string>();

    List<RelationshipType> _upgradableRelationships = null;

    [JsonProperty]
    protected RelationshipPermission permission = new RelationshipPermission();

    public NaturalChangeRequirement naturalChangeRequirement = null;

    public virtual bool AllowsNaturalReconsideration(Character_Relationship rel, bool validateB = false)
    {
        var policy = naturalChangeRequirement;
        if (policy == null) return true;
        if (policy.attitudeKeywords == null || policy.attitudeKeywords.Count == 0 ||
            !Enum.IsDefined(typeof(RelationshipScoreType), policy.dominantScore)) return false;
        if (rel?.Owner?.Relationships == null) return false;
        var attitude = rel.Owner.Relationships.GetCurrentAttitude();
        if (attitude?.tags == null || !policy.attitudeKeywords.Any(keyword =>
            !string.IsNullOrEmpty(keyword) && attitude.tags.Contains(keyword))) return false;
        if (policy.dominantScore != RelationshipScoreType.None && rel.DominantScoreType != policy.dominantScore) return false;
        return policy.requirements == null || policy.requirements.Validate(rel);
    }

    public virtual RelationshipType GetPermissionSide(bool isB) => this;

    public bool GrantsPermission(string permissionID, bool isB)
    {
        if (GetPermissionSide(isB)?.permissionIDs?.Contains(permissionID) == true) return true;

        switch (permissionID)
        {
            case "permission_follow": return HasPermission_Follow(isB);
            case "permission_intimacy_low": return HasPermission_Intimacy_Low(isB);
            case "permission_intimacy_medium": return HasPermission_Intimacy_Medium(isB);
            case "permission_intimacy_high": return HasPermission_Intimacy_High(isB);
            default: return false;
        }
    }

    public virtual bool HasPermission_Follow(bool isB)
    {
        return this.permission.lead_follow;
    }
    public virtual bool HasPermission_Intimacy_Low(bool isB)
    {
        return this.permission.intimacy_low;
    }
    public virtual bool HasPermission_Intimacy_Medium(bool isB)
    {
        return this.permission.intimacy_medium;
    }
    public virtual bool HasPermission_Intimacy_High(bool isB)
    {
        return this.permission.intimacy_high;
    }

    public bool CanUpgradeInto(Character_Relationship sourceRel, out RelationshipType rel, out bool isA)
    {
        rel = null;
        isA = false;
        if (_upgradableRelationships == null)
        {
            _upgradableRelationships = new List<RelationshipType>();
            if (canUpgradeInto != null)
                foreach (var i in canUpgradeInto)
                {
                    if (string.IsNullOrEmpty(i) || i == ID) continue;
                    var candidate = scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(i);
                    if (candidate != null) _upgradableRelationships.Add(candidate);
                }
        }
        foreach (var r in _upgradableRelationships)
        {
            if (CanUpgradeTo(sourceRel, r, true))
            {
                rel = r;
                isA = true;
                return true;
            }
            else if (CanUpgradeTo(sourceRel, r, false))
            {
                rel = r;
                isA = false;
                return true;
            }
            else continue;
        }
        return false;
    }

    // Revalidate this authored edge and side without reselecting a queued proposal's candidate.
    public bool CanUpgradeTo(Character_Relationship sourceRel, RelationshipType candidate, bool isA)
    {
        if (candidate == null || string.IsNullOrEmpty(candidate.ID) || candidate.ID == ID ||
            canUpgradeInto == null || !canUpgradeInto.Contains(candidate.ID)) return false;
        if (isA ? !(candidate.isEqualRelationship || candidate.requireTargetValidation(false)) : candidate.isEqualRelationship)
            return false;
        if (!candidate.canPropose(!isA) || !candidate.isValid(sourceRel, !isA)) return false;
        if (!sourceRel.SupportsPersonalRelationship(candidate, isA)) return false;
        var reverse = sourceRel.Target.Relationships.FindRelationshipWith(sourceRel.Owner);
        return candidate.CanMaintain(reverse, isA);
    }


    string _tooltip = "";
    [JsonIgnore]
    public virtual string Tooltip
    {
        get
        {
            if (_tooltip == "")
            {
                _tooltip = LocalizeDictionary.QueryThenParse("rel_tooltip_baseString")
                    .Replace("$name$", LocalizeDictionary.QueryThenParse(this.displayName))
                    // .Replace("$tag$", LocalizeDictionary.QueryThenParse(("relationship_" + this.MainEmotionKey).ToLower()))
                    .Replace("$isequal$", this.isEqualRelationship ? LocalizeDictionary.QueryThenParse("rel_tooltip_isequal") : LocalizeDictionary.QueryThenParse("rel_tooltip_inequal"))
                    .Replace("$allownatural$", this.allowNaturalProposition ? LocalizeDictionary.QueryThenParse("rel_tooltip_allownatural") : LocalizeDictionary.QueryThenParse("rel_tooltip_disallownatural"))
                    .Replace("$allowplayer$", this.allowPlayerProposition ? " " : LocalizeDictionary.QueryThenParse("rel_tooltip_disallowPlayer"))
                    .Replace("$reqvalidation$", this.requireTargetValidation(false) ? LocalizeDictionary.QueryThenParse("rel_tooltip_reqvalidation") : LocalizeDictionary.QueryThenParse("rel_tooltip_novalidation"))
                    .Replace("$bonus$", relScoreBonus)
                    .Replace("$req$", this.Requirements == null ? LocalizeDictionary.QueryThenParse("rel_tooltip_req_none") : this.Requirements.Tooltip)
                    .Replace("$maintenance$", this.MaintenanceRequirements == null ? LocalizeDictionary.QueryThenParse("rel_tooltip_maintenance_none") : this.MaintenanceRequirements.Tooltip);
            }
            return _tooltip;
        }
    }
    string _tooltipShort = "";
    [JsonIgnore]
    public virtual string TooltipShort
    {
        get
        {
            if (_tooltipShort == "")
            {
                _tooltipShort = LocalizeDictionary.QueryThenParse("rel_tooltip_short_baseString")
                    .Replace("$name$", LocalizeDictionary.QueryThenParse(this.displayName))
                    .Replace("$isequal$", this.isEqualRelationship ? LocalizeDictionary.QueryThenParse("rel_tooltip_isequal") : LocalizeDictionary.QueryThenParse("rel_tooltip_inequal"))
                    .Replace("$bonus$", relScoreBonus);
            }
            return _tooltipShort;
        }
    }
    public virtual int GetTrustCapIncrease(bool isB)
    {
        return this.trustCapIncrease;
    }

    protected string relScoreBonus
    {
        get
        {
            List<string> s = new List<string>();
            for (int i = 0; i < 5; i++)
            {
                if (this.RelationshipMod[i] != 0) s.Add(LocalizeDictionary.QueryThenParse(("relationship_" + (RelationshipScoreType)i).ToLower()) + this.RelationshipMod[i].ToString("+0;-#"));
            }
            return String.Join(" ", s);
        }
    }

    public virtual bool requireTargetValidation(bool validateB = false)
    {
        return this.Requirements != null && this.Requirements.isActive;
    }

    [JsonIgnore]
    public virtual bool isEqualRelationship { get { return true; } }

    public string ID = "";
    [JsonProperty]protected string displayName = "";
    [JsonIgnore] public string DisplayName { get { return LocalizeDictionary.QueryThenParse(displayName); } }
    public bool hasGenderVariant = false;
    public bool allowNaturalProposition = true;
    public bool allowPlayerProposition = true;

    [JsonProperty] protected RelationshipRequirement Requirements = null;
    [JsonProperty] protected RelationshipRequirement MaintenanceRequirements = null;
    public string MainEmotionKey = "";
    [JsonProperty] protected int trustCapIncrease = 0;

    [JsonProperty] protected int[] RelationshipMod = new int[7];

    [JsonProperty] protected int[] PersonalityMod = new int[7];

    /// <summary>Optional same-room presence Stress/Mood moodlet modifiers granted by this relationship side.</summary>
    public int presenceStressMod = 0;
    public int presenceMoodMod = 0;

    public virtual int GetPresenceStressMod(bool isA) => presenceStressMod;
    public virtual int GetPresenceMoodMod(bool isA) => presenceMoodMod;

    public virtual bool CanMaintain(Character_Relationship rel, bool validateB = false)
    {
        if (rel.Owner.RefID == 0) return true;
        // Attitude is no longer relationship-quality-scoped (see Character_Attitude), so it no longer
        // makes sense to gate relationship-type maintenance on it - the old attitude-based check here
        // was already dead code (only use was the commented-out lines below).
        if (MaintenanceRequirements != null && !MaintenanceRequirements.Validate(rel)) return false;
        return true;
    }
    public virtual bool isValid(Character_Relationship rel, bool validateB = false)
    {
        if (Requirements != null && !Requirements.Validate(rel)) return false;
        return true;
    }

    /// <summary>
    /// only for player initiated rel change, check if current stat satisfy maintenance req
    /// </summary>
    /// <param name="rel"></param>
    /// <param name="validateB"></param>
    /// <returns></returns>
    public virtual bool isValidLoose(Character_Relationship rel, bool validateB = false)
    {
        if (MaintenanceRequirements != null && !MaintenanceRequirements.Validate(rel)) return false;
        return true;
    }

    public virtual bool canPropose(bool validateB)
    {
        return  this.allowNaturalProposition;
    }

    /// <summary>
    /// Whether personality authors the kojo this relationship needs on the side isA (the owner's side, as in
    /// SetPersonalRelationship): {ID}_set, plus {ID}_propose when that side can propose naturally - a missing
    /// propose line ends the RequestRelationshipChange event before its question (GetKojoEntryFromAppendStrings).
    /// Inequal types use the _A/_B suffix of the owner's side. Lazily cached per personality and side (kojo data
    /// is fixed once loaded).
    /// </summary>
    public bool IsSupportedBy(Character_Personality personality, bool isA)
    {
        if (personality == null) return false;
        if (_supportCache == null) _supportCache = new Dictionary<Character_Personality, byte>();
        _supportCache.TryGetValue(personality, out var bits);
        byte computed = isA ? SupportBit_A_Computed : SupportBit_B_Computed;
        byte supported = isA ? SupportBit_A_Supported : SupportBit_B_Supported;
        if ((bits & computed) != 0) return (bits & supported) != 0;

        var suffix = isEqualRelationship ? "" : isA ? "_A" : "_B";
        bool result = personality.HasKojoEntry($"{ID}_set{suffix}")
            && (!canPropose(!isA) || personality.HasKojoEntry($"{ID}_propose{suffix}"));
        bits |= computed;
        if (result) bits |= supported;
        _supportCache[personality] = bits;
        return result;
    }
    const byte SupportBit_A_Computed = 1, SupportBit_A_Supported = 2, SupportBit_B_Computed = 4, SupportBit_B_Supported = 8;
    [JsonIgnore] Dictionary<Character_Personality, byte> _supportCache = null;

    /// <summary>
    /// Raises stored (indexed by RelationshipScoreType) so stored+bonus meets both Requirements (entry) and
    /// MaintenanceRequirements, solved together since either can be the stricter one per score - see
    /// Character_Relationship.InitializeScoresFromTypes. isA follows GetRelModForStat (isA = A_to_B side).
    /// </summary>
    public virtual void RaiseInitialScores(float[] stored, float[] bonus, bool isA)
    {
        RelationshipRequirement.RaiseToSatisfy(stored, bonus, Requirements, MaintenanceRequirements);
    }

    public virtual int GetRelModForStat(bool isA, RelationshipScoreType type)
    {
        int score = (RelationshipMod == null || RelationshipMod.Length < (int)type) ? 0 : RelationshipMod[(int)type];
        return score;
    }

    public virtual string GetDisplayName(Character_Trainable c, bool isB)
    {
        return parseDisplayName(c, displayName);
    }

    protected string parseDisplayName(Character_Trainable c, string s)
    {
        if (hasGenderVariant) return LocalizeDictionary.QueryThenParse(s + "_" + scr_System_CentralControl.current.GetGenderSimple(c).ToString(), s + "_" + scr_System_CentralControl.current.GetGenderSimple(c).ToString());
        else return LocalizeDictionary.QueryThenParse(s);
    }

}


public class RelationshipType_Inequal : RelationshipType
{
    public override RelationshipType GetPermissionSide(bool isB)
        => (isB ? relationship_B_to_A : relationship_A_to_B)?.GetPermissionSide(isB);

    public override bool HasPermission_Follow(bool isB)
    {
        if (isB && relationship_B_to_A != null) return relationship_B_to_A.HasPermission_Follow(isB);
        else if (!isB && relationship_A_to_B != null) return relationship_A_to_B.HasPermission_Follow(isB);
        return false;
    }
    public override bool HasPermission_Intimacy_Low(bool isB)
    {
        if (isB && relationship_B_to_A != null) return relationship_B_to_A.HasPermission_Intimacy_Low(isB);
        else if (!isB && relationship_A_to_B != null) return relationship_A_to_B.HasPermission_Intimacy_Low(isB);
        return false;
    }

    public override bool HasPermission_Intimacy_Medium(bool isB)
    {
        if (isB && relationship_B_to_A != null) return relationship_B_to_A.HasPermission_Intimacy_Medium(isB);
        else if (!isB && relationship_A_to_B != null) return relationship_A_to_B.HasPermission_Intimacy_Medium(isB);
        return false;
    }
    public override bool HasPermission_Intimacy_High(bool isB)
    {
        if (isB && relationship_B_to_A != null) return relationship_B_to_A.HasPermission_Intimacy_High(isB);
        else if (!isB && relationship_A_to_B != null) return relationship_A_to_B.HasPermission_Intimacy_High(isB);
        return false;
    }
    public override int GetTrustCapIncrease(bool isB)
    {
        if (isB && relationship_B_to_A != null) return relationship_B_to_A.GetTrustCapIncrease(isB);
        else if (!isB && relationship_A_to_B != null) return relationship_A_to_B.GetTrustCapIncrease(isB);
        return 0;
    }

    string _tooltip = "";
    [JsonIgnore]
    public override string Tooltip
    {
        get
        {
            if (_tooltip == "")
            {
                _tooltip = LocalizeDictionary.QueryThenParse("rel_tooltip_inequal_baseString")
                    .Replace("$name$", LocalizeDictionary.QueryThenParse(this.displayName))
                    .Replace("$isequal$", this.isEqualRelationship ? LocalizeDictionary.QueryThenParse("rel_tooltip_isequal") : LocalizeDictionary.QueryThenParse("rel_tooltip_inequal"))
                    .Replace("$tooltip_a$", this.relationship_A_to_B == null ? " - " : this.relationship_A_to_B.Tooltip)
                    .Replace("$tooltip_b$", this.relationship_B_to_A == null ? " - " : this.relationship_B_to_A.Tooltip);
            }
            return _tooltip;
        }
    }
    string _tooltipShort = "";
    [JsonIgnore]
    public override string TooltipShort
    {
        get
        {
            if (_tooltipShort == "")
            {
                _tooltipShort = LocalizeDictionary.QueryThenParse("rel_tooltip_inequal_baseString")
                    .Replace("$name$", LocalizeDictionary.QueryThenParse(this.displayName))
                    .Replace("$isequal$", this.isEqualRelationship ? LocalizeDictionary.QueryThenParse("rel_tooltip_isequal") : LocalizeDictionary.QueryThenParse("rel_tooltip_inequal"))
                    .Replace("$tooltip_a$", this.relationship_A_to_B == null ? " - " : this.relationship_A_to_B.TooltipShort)
                    .Replace("$tooltip_b$", this.relationship_B_to_A == null ? " - " : this.relationship_B_to_A.TooltipShort);
            }
            return _tooltipShort;
        }
    }
    public override bool requireTargetValidation(bool validateB = false)
    {
        if (validateB && relationship_B_to_A != null) return relationship_B_to_A.requireTargetValidation(validateB);
        else if (!validateB && relationship_A_to_B != null) return relationship_A_to_B.requireTargetValidation(validateB);
        return false;
    }

    public override bool canPropose(bool validateB)
    {
        if (validateB && relationship_B_to_A != null) return relationship_B_to_A.canPropose(validateB);
        else if (!validateB && relationship_A_to_B != null) return relationship_A_to_B.canPropose(validateB);
        return false;
    }
    [JsonIgnore]
    public override bool isEqualRelationship { get { return false; } }

    [JsonProperty] protected RelationshipType relationship_A_to_B = null;
    [JsonProperty] protected RelationshipType relationship_B_to_A = null;

    public override bool CanMaintain(Character_Relationship rel, bool validateB = false)
    {
        if (validateB && relationship_B_to_A != null) return relationship_B_to_A.CanMaintain(rel, validateB);
        else if (!validateB && relationship_A_to_B != null) return relationship_A_to_B.CanMaintain(rel, validateB);
        return true;
    }
    public override bool AllowsNaturalReconsideration(Character_Relationship rel, bool validateB = false)
    {
        if (validateB && relationship_B_to_A != null) return relationship_B_to_A.AllowsNaturalReconsideration(rel, validateB);
        else if (!validateB && relationship_A_to_B != null) return relationship_A_to_B.AllowsNaturalReconsideration(rel, validateB);
        return base.AllowsNaturalReconsideration(rel, validateB);
    }
    public override string GetDisplayName(Character_Trainable c, bool isB)
    {
        if (isB && relationship_B_to_A != null) return relationship_B_to_A.GetDisplayName(c, isB);
        else if (!isB && relationship_A_to_B != null) return relationship_A_to_B.GetDisplayName(c, isB);
        return "";
    }

    public override int GetRelModForStat(bool isA, RelationshipScoreType type)
    {
        if (isA && relationship_A_to_B != null) return relationship_A_to_B.GetRelModForStat(isA, type);
        else if (!isA && relationship_B_to_A != null) return relationship_B_to_A.GetRelModForStat(isA, type);
        else return 0;
    }
    public override int GetPresenceStressMod(bool isA)
    {
        if (isA && relationship_A_to_B != null) return relationship_A_to_B.GetPresenceStressMod(isA);
        else if (!isA && relationship_B_to_A != null) return relationship_B_to_A.GetPresenceStressMod(isA);
        else return presenceStressMod;
    }
    public override int GetPresenceMoodMod(bool isA)
    {
        if (isA && relationship_A_to_B != null) return relationship_A_to_B.GetPresenceMoodMod(isA);
        else if (!isA && relationship_B_to_A != null) return relationship_B_to_A.GetPresenceMoodMod(isA);
        else return presenceMoodMod;
    }
    public override void RaiseInitialScores(float[] stored, float[] bonus, bool isA)
    {
        if (isA && relationship_A_to_B != null) relationship_A_to_B.RaiseInitialScores(stored, bonus, isA);
        else if (!isA && relationship_B_to_A != null) relationship_B_to_A.RaiseInitialScores(stored, bonus, isA);
    }
    public override bool isValid(Character_Relationship rel, bool validateB = false)
    {
        if (validateB && relationship_B_to_A != null) return relationship_B_to_A.isValid(rel, validateB);
        else if (!validateB && relationship_A_to_B != null) return relationship_A_to_B.isValid(rel, validateB);
        return true;
    }

    public override bool isValidLoose(Character_Relationship rel, bool validateB = false)
    {
        if (validateB && relationship_B_to_A != null) return relationship_B_to_A.isValidLoose(rel, validateB);
        else if (!validateB && relationship_A_to_B != null) return relationship_A_to_B.isValidLoose(rel, validateB);
        return true;
    }
}

public class NaturalChangeRequirement
{
    public List<string> attitudeKeywords = new List<string>();
    public RelationshipScoreType dominantScore = RelationshipScoreType.None;
    public RelationshipRequirement requirements = null;
}

public class Index_RelationshipTypes : I_IndexHasID, I_IndexMergeable
{
    public List<RelationshipType> list_biological = new List<RelationshipType>();
    public List<RelationshipType> list_social = new List<RelationshipType>();
    public List<RelationshipType> list_personal = new List<RelationshipType>();
    protected System.Collections.Concurrent.ConcurrentDictionary<string, RelationshipType> _List;
    [JsonIgnore]
    public List<RelationshipType> List
    {
        get
        {
            var v = new List<RelationshipType>();
            v.AddRange(list_biological);
            v.AddRange(list_social);
            v.AddRange(list_personal);
            return v;
        }
    }
    public void MergeWith(I_IndexMergeable list)
    {
        var l = list as Index_RelationshipTypes;
        if (l == null) return;
        else
        {
            if (l.list_biological != null) this.list_biological.AddRange(l.list_biological);
            if (l.list_social != null) this.list_social.AddRange(l.list_social);
            if (l.list_personal != null) this.list_personal.AddRange(l.list_personal);
        }
    }

    [JsonIgnore]
    public List<RelationshipType> ProposableRelationships
    {
        get
        {
            return new List<RelationshipType>( list_personal.FindAll(x => x.allowNaturalProposition));
        }
    }

    public void RegisterAllID(List<string> s)
    {
        s.Add("Index_Status : registering ID with list length bio[" + list_biological.Count + "] personal[" + list_personal.Count + "] social[" + list_social.Count + "]");

        var ids = new Dictionary<string, RelationshipType>();
        foreach (var i in List)
        {
            if (string.IsNullOrEmpty(i.ID)) continue;
            if (!ids.TryAdd(i.ID, i)) Debug.Log($"failed to add Index_RelationshipTypes id [{i.ID}] due to duplicate");
        }
        _List = new System.Collections.Concurrent.ConcurrentDictionary<string, RelationshipType>(ids);
    }

    public RelationshipType GetByID(string id)
    {
        if (_List.TryGetValue(id, out RelationshipType result)) return result;
        return null;
    }
}
