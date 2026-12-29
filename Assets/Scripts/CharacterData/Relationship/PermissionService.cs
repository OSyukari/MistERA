using System;
using System.Collections.Generic;

[Flags]
public enum PermissionEffectiveSource
{
    None = 0,
    BiologicalRelationship = 1,
    PersonalRelationship = 2,
    SocialRelationship = 4,
    Pride = 8,
    NormalGrant = 16,
    TemporaryGrant = 32,
    VoluntaryService = 64,
    /// <summary>The granter's own body skill meets the definition's skillBypass (e.g. anal sensitivity 3+). A context
    /// source like pride: never stored as a grant, and it does not replace the act's own acceptance check.</summary>
    SkillBypass = 128,
    /// <summary>Today-only temporary grant obtained via coercion (PermissionGrantSource.Coerced).</summary>
    CoercedGrant = 256
}

public sealed class PermissionRelationshipSource
{
    public readonly RelationshipType relationship;
    public readonly bool isB;
    public readonly PermissionEffectiveSource kind;
    public readonly I_IsJobGiver context;

    public PermissionRelationshipSource(RelationshipType relationship, bool isB,
        PermissionEffectiveSource kind, I_IsJobGiver context = null)
    {
        this.relationship = relationship;
        this.isB = isB;
        this.kind = kind;
        this.context = context;
    }
}

public sealed class PermissionQueryResult
{
    public PermissionDefinition Definition { get; internal set; }
    public PermissionEffectiveSource Sources { get; internal set; }
    public string Error { get; internal set; } = "";
    public IReadOnlyList<string> MissingRelationshipTags { get; internal set; } = new string[0];
    public IReadOnlyList<string> MissingNormalGrantRelationshipTags { get; internal set; } = new string[0];
    public IReadOnlyList<PermissionRelationshipSource> Relationships { get; internal set; } = new PermissionRelationshipSource[0];
    public IReadOnlyList<PermissionGrant> Grants { get; internal set; } = new PermissionGrant[0];
    public bool HasPermission { get { return Sources != PermissionEffectiveSource.None; } }
    public bool IsCoercedOnly { get { return Sources == PermissionEffectiveSource.CoercedGrant; } }
    public bool HasVoluntaryPermission { get { return (Sources & ~PermissionEffectiveSource.CoercedGrant) != PermissionEffectiveSource.None; } }
    public bool MeetsRelationshipRequirements { get { return Error.Length == 0 && MissingRelationshipTags.Count == 0; } }
}

/// <summary>Directed granter-to-holder queries. Reading never creates relationships or edits grant records.</summary>
public static class PermissionService
{
    public const string ShareBedID = "permission_share_bed";

    const PermissionEffectiveSource PermanentSources = PermissionEffectiveSource.NormalGrant
        | PermissionEffectiveSource.BiologicalRelationship
        | PermissionEffectiveSource.PersonalRelationship
        | PermissionEffectiveSource.SocialRelationship;

    /// <summary>True when granter currently gives holder a lasting (non-temporary) grant of permissionID.</summary>
    public static bool HasPermanentPermission(Character_Trainable granter, Character_Trainable holder, string permissionID)
    {
        if (granter == null || holder == null || granter == holder) return false;
        var query = Query(granter, holder, permissionID);
        return query.Error.Length == 0 && (query.Sources & PermanentSources) != PermissionEffectiveSource.None;
    }

    public static bool HasPermanentShareBed(Character_Trainable granter, Character_Trainable holder)
    {
        return HasPermanentPermission(granter, holder, ShareBedID);
    }

    /// <summary>
    /// Counts how many applicable permissions granter currently gives holder (including temporary grants, normal grants,
    /// relationship grants, pride, voluntary service, and skill bypasses).
    /// </summary>
    public static int CountGrantedPermissions(Character_Trainable granter, Character_Trainable holder)
    {
        if (!IsLivePair(granter, holder)) return 0;
        var list = scr_System_Serializer.current?.MasterList?.PermissionDefinitions?.list;
        if (list == null || list.Count == 0) return 0;
        var rel = granter.Relationships?.ReadPermissionRelationship(holder);
        if (rel == null) return 0;
        int count = 0;
        for (int i = 0; i < list.Count; i++)
        {
            var def = list[i];
            if (def == null || !IsApplicable(granter, def)) continue;
            if (Query(rel, holder, def).HasPermission) count++;
        }
        return count;
    }

    /// <summary>
    /// Mind-alteration helper: removes negative mood and stress deductions from target's active memories,
    /// then reduces target's Badwill toward activator by a non-negative amount (guarded so Badwill never becomes negative).
    /// </summary>
    public static bool ApplyMindAlteration(Character_Trainable target, Character_Trainable activator, float badwillReduction)
    {
        if (target == null) return false;
        bool changed = target.Memory != null && target.Memory.ClearActiveNegativeMoodAndStress();
        float reduce = Math.Abs(badwillReduction);
        if (activator != null && activator != target && reduce > 0f && target.Relationships != null)
        {
            var rel = target.Relationships.FindRelationshipWith(activator);
            if (rel != null)
            {
                float before = rel.Badwill_Base;
                if (before > 0f)
                {
                    rel.ModRelationValue(RelationshipScoreType.Badwill, -reduce, silent: false);
                    changed = true;
                }
            }
        }
        return changed;
    }

    /// <summary>Restores target's Stamina and Energy bars to their maximum values.</summary>
    public static bool FullRecoverStaminaAndEnergy(Character_Trainable target)
    {
        if (target?.Stats == null) return false;
        bool changed = false;
        if (target.Stats.Stamina != null)
        {
            float max = target.Stats.Stamina.MaxValue;
            if (max > 0f) { target.Stats.Stamina.ModValue(max); changed = true; }
        }
        if (target.Stats.Energy != null)
        {
            float max = target.Stats.Energy.MaxValue;
            if (max > 0f) { target.Stats.Energy.ModValue(max); changed = true; }
        }
        return changed;
    }

    public static PermissionQueryResult Query(Character_Trainable granter, Character_Trainable holder, string permissionID)
    {
        var definition = scr_System_Serializer.current?.MasterList?.PermissionDefinitions?.GetByID(permissionID);
        if (definition == null) return new PermissionQueryResult { Error = "unknown_permission" };
        if (!IsLivePair(granter, holder))
            return new PermissionQueryResult { Definition = definition, Error = "invalid_pair" };
        return Query(granter.Relationships.ReadPermissionRelationship(holder), holder, definition);
    }

    internal static bool HasPermission(Character_Relationship relationship, string permissionID)
    {
        var granter = relationship?.Manager?.Owner;
        if (granter == null) return false;
        var definitions = scr_System_Serializer.current?.MasterList?.PermissionDefinitions;
        var definition = definitions?.GetByID(permissionID);
        if (definition == null) return false;
        if (permissionID.StartsWith("permission_intimacy_", StringComparison.Ordinal))
        {
            // Legacy contact checks (e.g. willingness and failed-action consequences) use the animal's single grant.
            var animalContact = definitions.GetByID("permission_animal_body_contact");
            if (IsApplicable(granter, animalContact))
            {
                definition = animalContact;
                permissionID = animalContact.ID;
            }
        }
        var holder = scr_System_CampaignManager.current?.FindInstanceByID(relationship.TargetID);
        if (IsLivePair(granter, holder))
            return BypassesActPermission(granter, definition) || Query(relationship, holder, definition).HasPermission;
        if (relationship.TargetID >= 0 && !ReferenceEquals(granter, holder)) return false;

        // Generic and self relationships existed before explicit grants; retain their legacy sources only.
        foreach (var source in relationship.ReadPermissionSources())
            if (source.relationship.GrantsPermission(permissionID, source.isB)) return true;
        return HasPridePermission(granter.Relationships.CurrentPride, permissionID);
    }

    private static PermissionQueryResult Query(Character_Relationship relationship, Character_Trainable holder,
        PermissionDefinition definition)
    {
        var result = new PermissionQueryResult { Definition = definition };
        var granter = relationship.Owner;
        var tags = new HashSet<string>(StringComparer.Ordinal);
        var relationships = new List<PermissionRelationshipSource>();
        foreach (var source in relationship.ReadPermissionSources())
        {
            var side = source.relationship.GetPermissionSide(source.isB);
            if (side?.tags != null) tags.UnionWith(side.tags);
            if (!source.relationship.GrantsPermission(definition.ID, source.isB)) continue;
            result.Sources |= source.kind;
            relationships.Add(source);
        }

        var missing = new List<string>();
        if (definition.requiredRelationshipTags != null)
            foreach (var tag in definition.requiredRelationshipTags)
                if (!tags.Contains(tag) && !missing.Contains(tag)) missing.Add(tag);
        result.MissingRelationshipTags = missing;
        var missingNormal = new List<string>();
        if (definition.normalGrantRelationshipTags != null)
            foreach (var tag in definition.normalGrantRelationshipTags)
                if (!tags.Contains(tag) && !missingNormal.Contains(tag)) missingNormal.Add(tag);
        result.MissingNormalGrantRelationshipTags = missingNormal;

        if (HasPridePermission(granter.Relationships.CurrentPride, definition.ID))
            result.Sources |= PermissionEffectiveSource.Pride;
        if (definition.skillBypass != null && definition.skillBypass.IsMetBy(granter))
            result.Sources |= PermissionEffectiveSource.SkillBypass;

        var clock = scr_System_Time.current;
        if (clock != null)
        {
            var now = clock.getCurrentTime();
            result.Grants = scr_System_CampaignManager.current.PermissionGrants.GetForPair(granter.RefID, holder.RefID, definition.ID);
            foreach (var grant in result.Grants)
            {
                if (!grant.IsWithinLifetime(now)) continue;
                if (grant.type == PermissionGrantType.Normal && missing.Count == 0)
                    result.Sources |= PermissionEffectiveSource.NormalGrant;
                else if (grant.type == PermissionGrantType.Temporary)
                    result.Sources |= grant.source == PermissionGrantSource.Coerced
                        ? PermissionEffectiveSource.CoercedGrant
                        : PermissionEffectiveSource.TemporaryGrant;
            }
        }

        AddMemberServiceSources(granter, holder, definition.ID, result, relationships);
        result.Relationships = relationships;
        return result;
    }

    /// <summary>Returns operation validity separately from whether storage changed. No request roll or messages.</summary>
    public static bool TryGrant(Character_Trainable granter, Character_Trainable holder, string permissionID,
        PermissionGrantSource source, out bool changed, PermissionGrantType? grantType = null)
    {
        changed = false;
        if (!Enum.IsDefined(typeof(PermissionGrantSource), source) || scr_System_Time.current == null) return false;
        var query = Query(granter, holder, permissionID);
        if (query.Error.Length != 0) return false;
        if (source == PermissionGrantSource.Request && !AcceptsRequest(granter, holder, query)) return false;

        var type = ResolveGrantType(query, source, grantType);
        if (!Enum.IsDefined(typeof(PermissionGrantType), type)) return false;
        var now = scr_System_Time.current.getCurrentTime();
        if (now == default(DateTime)) return false;
        if (!scr_System_CampaignManager.current.PermissionGrants.TryStore(query.Definition,
            granter.RefID, holder.RefID, type, source, now, () => IsLivePair(granter, holder), out changed)) return false;
        if (changed)
        {
            InvalidatePair(granter, holder);
            if (string.Equals(permissionID, ShareBedID, StringComparison.Ordinal)) ReassignSharedRoomsForPair(granter, holder);
        }
        return true;
    }

    /// <summary>
    /// The grant type TryGrant stores: grantType, else the definition's requestGrantType for a request, else Normal - but
    /// always Temporary outside either the explicit prerequisites or the independent normal-grant tags.
    /// This only selects new records; old Normal records are not reinterpreted by the new lifetime policy.
    /// </summary>
    public static PermissionGrantType ResolveGrantType(PermissionQueryResult query, PermissionGrantSource source, PermissionGrantType? grantType = null)
    {
        var type = grantType ?? (source == PermissionGrantSource.Request && query?.Definition != null
            ? query.Definition.requestGrantType : PermissionGrantType.Normal);
        if (query == null || !query.MeetsRelationshipRequirements || query.MissingNormalGrantRelationshipTags.Count > 0)
            type = PermissionGrantType.Temporary;
        return type;
    }

    /// <summary>The permission concerns granter's body at all (definition.charaReq, cached per character - see
    /// Character_Body.IsPermissionApplicable). Not applicable = never matched, never requestable, box hidden.</summary>
    public static bool IsApplicable(Character_Trainable granter, PermissionDefinition definition)
    {
        if (definition == null) return false;
        if (definition.charaReq == null) return true;
        return granter?.Body != null && granter.Body.IsPermissionApplicable(definition);
    }

    internal static bool BypassesActPermission(Character_Trainable granter, PermissionDefinition definition) =>
        definition.bypassAtLust is float threshold && granter?.Stats?.Lust?.Severity is float lust && lust >= threshold;

    public static bool CanRequest(Character_Trainable granter, Character_Trainable holder, PermissionQueryResult query)
    {
        return query != null && query.Error.Length == 0 && query.Definition != null && query.Definition.requestable
            && query.MeetsRelationshipRequirements && IsLivePair(granter, holder)
            && granter.Stats != null && granter.canAct && IsApplicable(granter, query.Definition);
    }

    /// <summary>The permission is in effect only through a temporary grant (no lasting source) and a request would now
    /// store a Normal grant - the dialogue request upgrades it. Requestability itself is still CanRequest.</summary>
    public static bool CanUpgradeToPermanent(PermissionQueryResult query)
    {
        return query != null && query.Error.Length == 0 && query.Definition != null
            && (query.Sources & PermissionEffectiveSource.TemporaryGrant) != PermissionEffectiveSource.None
            && (query.Sources & PermanentSources) == PermissionEffectiveSource.None
            && ResolveGrantType(query, PermissionGrantSource.Request) == PermissionGrantType.Normal;
    }

    public static bool AcceptsRequest(Character_Trainable granter, Character_Trainable holder, PermissionQueryResult query)
    {
        return CanRequest(granter, holder, query)
            && query.Definition.MeetsRequestRequirements(granter.Relationships.ReadPermissionRelationship(holder));
    }

    static float GetCoercedFearThreshold(string permissionID)
    {
        switch (permissionID)
        {
            case "permission_follow":
            case "permission_animal_body_contact":
            case "permission_intimacy_low":
                return 25f;
            case "permission_share_bed":
            case "permission_intimacy_medium":
                return 40f;
            default:
                return 60f;
        }
    }

    /// <summary>
    /// True when granter can be requested, is under active intimidated pressure from holder, holds an afraid/terrified
    /// attitude, and Fear toward holder meets the permission's coerced threshold.
    /// </summary>
    public static bool AcceptsCoercedRequest(Character_Trainable granter, Character_Trainable holder, PermissionQueryResult query)
    {
        if (!CanRequest(granter, holder, query)) return false;
        if (granter.Relationships == null || !granter.Relationships.HasIntimidatedPressure(holder)) return false;
        string attID = granter.Relationships.GetCurrentAttitude()?.ID;
        if (attID != "character_attitude_afraid" && attID != "character_attitude_terrified") return false;
        var rel = granter.Relationships.ReadPermissionRelationship(holder);
        if (rel == null) return false;
        return rel.Fear >= GetCoercedFearThreshold(query.Definition.ID);
    }

    /// <summary>
    /// Grants a today-only Temporary permission when AcceptsCoercedRequest passes (never permanent), invalidating EP caches.
    /// </summary>
    public static bool TryGrantCoerced(Character_Trainable granter, Character_Trainable holder, string permissionID, out bool changed)
    {
        changed = false;
        if (scr_System_Time.current == null) return false;
        var query = Query(granter, holder, permissionID);
        if (query.Error.Length != 0) return false;
        if (!AcceptsCoercedRequest(granter, holder, query)) return false;
        var now = scr_System_Time.current.getCurrentTime();
        if (now == default(DateTime)) return false;
        if (!scr_System_CampaignManager.current.PermissionGrants.TryStore(query.Definition,
            granter.RefID, holder.RefID, PermissionGrantType.Temporary, PermissionGrantSource.Coerced, now,
            () => IsLivePair(granter, holder), out changed)) return false;
        if (changed)
        {
            InvalidatePair(granter, holder);
            if (string.Equals(permissionID, ShareBedID, StringComparison.Ordinal)) ReassignSharedRoomsForPair(granter, holder);
        }
        return true;
    }

    /// <summary>Shared read-only explanation for dialogue and action previews, even when every requirement passes.</summary>
    public static string RequestTooltip(Character_Trainable granter, Character_Trainable holder, PermissionQueryResult query)
    {
        if (query?.Definition == null || query.Error.Length != 0) return LocalizeDictionary.QueryThenParse("ui_permissionBox_invalidPair");
        var lines = new List<string>();
        if (!query.Definition.requestable) return LocalizeDictionary.QueryThenParse("ui_permissionBox_notRequestable");
        if (query.MissingRelationshipTags.Count > 0)
            lines.Add(LocalizeDictionary.QueryThenParse("ui_permissionBox_missingTags")
                .Replace("$tags$", EventUtility.DescribeRelationshipTags(query.MissingRelationshipTags)));
        if (granter?.Stats == null || !granter.canAct) lines.Add(LocalizeDictionary.QueryThenParse("ui_permission_requestUnavailable"));
        var rel = IsLivePair(granter, holder) ? granter.Relationships.ReadPermissionRelationship(holder) : null;
        bool accepted = AcceptsRequest(granter, holder, query) || AcceptsCoercedRequest(granter, holder, query);
        lines.Add(LocalizeDictionary.QueryThenParse(accepted
            ? "ui_permission_requestPass" : "ui_permission_requestFail"));
        lines.Add(query.Definition.RequestRequirementsTooltip(rel));
        lines.Add(LocalizeDictionary.QueryThenParse("ui_permission_requestLifetime")
            .Replace("$lifetime$", GrantTypeLabel(ResolveGrantType(query, PermissionGrantSource.Request))));
        if (query.Definition.normalGrantRelationshipTags?.Count > 0)
            lines.Add(LocalizeDictionary.QueryThenParse("ui_permission_requestNormalTags")
                .Replace("$tags$", EventUtility.DescribeRelationshipTags(query.Definition.normalGrantRelationshipTags)));
        return string.Join("\n", lines);
    }

    /// <summary>Localized "（长期）" / "（临时）" for the $permission_grant_type$ token of the [id]_consent lines.</summary>
    public static string GrantTypeLabel(PermissionGrantType type)
    {
        return LocalizeDictionary.QueryThenParse(type == PermissionGrantType.Temporary ? "ui_permission_grantType_temporary" : "ui_permission_grantType_normal");
    }

    public static bool TryRevoke(Character_Trainable granter, Character_Trainable holder, string permissionID, out bool changed)
    {
        changed = false;
        var query = Query(granter, holder, permissionID);
        if (query.Error.Length != 0) return false;
        if (!scr_System_CampaignManager.current.PermissionGrants.Revoke(granter.RefID, holder.RefID, permissionID,
            () => IsLivePair(granter, holder), out changed)) return false;
        if (changed)
        {
            InvalidatePair(granter, holder);
            if (string.Equals(permissionID, ShareBedID, StringComparison.Ordinal)) ReassignSharedRoomsForPair(granter, holder);
        }
        return true;
    }

    static void ReassignSharedRoomsForPair(Character_Trainable granter, Character_Trainable holder)
    {
        var map = scr_System_CampaignManager.current?.Map;
        var factions = granter?.FactionManager?.Factions;
        if (map == null || factions == null || holder == null) return;
        for (int i = 0; i < factions.Count; i++)
        {
            var faction = factions[i];
            if (faction == null) continue;
            var rooms = faction.GetOwnedRooms(granter);
            if (rooms == null) continue;
            for (int r = 0; r < rooms.Count; r++)
            {
                int roomRef = rooms[r];
                var owners = faction.RoomOwners(roomRef);
                if (owners != null && owners.Contains(holder.RefID))
                    map.GetRoomByRef(roomRef)?.ReassignFurnitureOwnership();
            }
        }
    }

    [ThreadStatic] static List<int> removedHoldersBuffer;

    /// <summary>
    /// Granter's day update: removes the temporary grants it gave, except to a holder in the same running sex scene
    /// (those are removed when the scene ends, ClearTemporaryForPair). A grant to a holder who shares an ongoing command
    /// with the granter (SharesOngoingCommand, e.g. a shower that started before midnight) is renewed for the new day
    /// instead: it stays through that command and its result event, and expires at the next day update.
    /// </summary>
    public static void ClearTemporaryOnDayUpdate(Character_Trainable granter)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign?.PermissionGrants == null || granter == null || granter.RefID < 0) return;
        var scene = RunningSexScene(granter);
        var removed = removedHoldersBuffer ?? (removedHoldersBuffer = new List<int>());
        removed.Clear();
        var now = scr_System_Time.current != null ? scr_System_Time.current.getCurrentTime() : default(DateTime);
        campaign.PermissionGrants.RemoveTemporaryByGranter(granter.RefID,
            scene == null ? (Func<int, bool>)null : holderRef => ReferenceEquals(RunningSexScene(campaign.FindInstanceByID(holderRef)), scene),
            removed,
            holderRef => SharesOngoingCommand(granter, campaign.FindInstanceByID(holderRef)), now);
        for (int i = 0; i < removed.Count; i++)
        {
            var holder = campaign.FindInstanceByID(removed[i]);
            if (holder != null && holder != granter && granter.Relationships != null && holder.Relationships != null)
                InvalidatePair(granter, holder);
        }
        removed.Clear();
    }

    /// <summary>Sex scene end for the pair: removes the temporary grants between them, both directions.</summary>
    public static void ClearTemporaryForPair(Character_Trainable a, Character_Trainable b)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign?.PermissionGrants == null || a == null || b == null || a == b || a.RefID < 0 || b.RefID < 0) return;
        if (campaign.PermissionGrants.RemoveTemporaryForPair(a.RefID, b.RefID)
            && a.Relationships != null && b.Relationships != null)
            InvalidatePair(a, b);
    }

    /// <summary>Load cleanup: drops temporary grants from earlier days unless the pair shares a running sex scene.</summary>
    public static int RemoveStaleTemporaryOnLoad(DateTime gameTime)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign?.PermissionGrants == null) return 0;
        // During load: look the job up without CurrentJob, whose cached pointer would outlive later load reconciliation.
        return campaign.PermissionGrants.RemoveStaleTemporary(gameTime, (granterRef, holderRef) =>
        {
            var granter = campaign.FindInstanceByID(granterRef);
            var holder = campaign.FindInstanceByID(holderRef);
            if (granter == null || holder == null || granter.CurrentJobRefID < 0 || granter.CurrentJobRefID != holder.CurrentJobRefID) return false;
            return campaign.FindJobInstanceByID(granter.CurrentJobRefID) is Job_Sex_Group scene && !scene.IsEnded;
        });
    }

    /// <summary>
    /// granter and holder are both actors (doer or receiver) of one active package (Job.ActivePackages) of either one's
    /// current job - a command still running between them, whose permissions should not lapse mid-way.
    /// </summary>
    static bool SharesOngoingCommand(Character_Trainable granter, Character_Trainable holder)
    {
        if (granter == null || holder == null || granter == holder) return false;
        return JobHasPairPackage(granter.CurrentJob, granter.RefID, holder.RefID)
            || (holder.CurrentJob != granter.CurrentJob && JobHasPairPackage(holder.CurrentJob, granter.RefID, holder.RefID));
    }

    static bool JobHasPairPackage(Job job, int refA, int refB)
    {
        if (job == null) return false;
        var packages = job.ActivePackages;
        for (int i = 0; i < packages.Count; i++)
        {
            var ap = packages[i];
            if (ap == null) continue;
            bool hasA = ap.DoerRefs.Contains(refA) || ap.ReceiverRefs.Contains(refA);
            bool hasB = ap.DoerRefs.Contains(refB) || ap.ReceiverRefs.Contains(refB);
            if (hasA && hasB) return true;
        }
        return false;
    }

    static Job_Sex_Group RunningSexScene(Character_Trainable c)
    {
        return c?.CurrentJob is Job_Sex_Group scene && !scene.IsEnded ? scene : null;
    }

    private static void InvalidatePair(Character_Trainable granter, Character_Trainable holder)
    {
        granter.Relationships.PeekRelationshipWith(holder)?.ClearEPCache();
        holder.Relationships.PeekRelationshipWith(granter)?.ClearEPCache();
    }

    private static bool IsLivePair(Character_Trainable granter, Character_Trainable holder)
    {
        var campaign = scr_System_CampaignManager.current;
        return campaign != null && granter != null && holder != null && granter != holder
            && granter.RefID >= 0 && holder.RefID >= 0 && granter.Relationships != null && holder.Relationships != null
            && ReferenceEquals(campaign.FindInstanceByID(granter.RefID), granter)
            && ReferenceEquals(campaign.FindInstanceByID(holder.RefID), holder);
    }

    private static bool HasPridePermission(PrideLevel pride, string permissionID)
    {
        switch (permissionID)
        {
            case "permission_follow": return pride < PrideLevel.High;
            default: return false;
        }
    }

    private static void AddMemberServiceSources(Character_Trainable granter, Character_Trainable holder,
        string permissionID, PermissionQueryResult result, List<PermissionRelationshipSource> relationships)
    {
        var granterGivers = granter.FactionManager.AllJobGivers;
        var holderGivers = holder.FactionManager.AllJobGivers;
        if (granter.isImprisoned || holder.isImprisoned
            || HasPrisonerMembership(granter, granterGivers) || HasPrisonerMembership(holder, holderGivers)) return;

        foreach (var giver in granterGivers)
        {
            if (!IsManagedBy(giver, granter) || !IsManagedBy(giver, holder)) continue;
            var granterType = giver.GetMemberType(granter);
            var holderType = giver.GetMemberType(holder);
            if (granterType == null || holderType == null
                || !granterType.GetRelationshipWithType(holderType, out var relationship, out var isA)) continue;
            var side = relationship.GetPermissionSide(!isA);
            if (side?.voluntaryServiceCheckSkipPermissions?.Contains(permissionID) != true) continue;
            result.Sources |= PermissionEffectiveSource.VoluntaryService;
            relationships.Add(new PermissionRelationshipSource(relationship, !isA,
                PermissionEffectiveSource.VoluntaryService, giver));
        }
    }

    private static bool HasPrisonerMembership(Character_Trainable character, List<I_IsJobGiver> givers)
    {
        foreach (var giver in givers)
            if (IsManagedBy(giver, character) && giver.GetMemberType(character)?.isPrisoner == true) return true;
        return false;
    }

    private static bool IsManagedBy(I_IsJobGiver giver, Character_Trainable character)
    {
        if (giver is Manageable faction) return faction.isManagedChara(character.RefID);
        if (giver is Manageable_Party party) return party.ManagedRefs.Contains(character.RefID);
        return false;
    }
}
