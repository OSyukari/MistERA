using Newtonsoft.Json;
using System;
using System.Collections.Generic;

/// <summary>One permission an action needs that the granter has not given the holder (EvaluationPackage.MissingPermissions).</summary>
public sealed class MissingPermission
{
    public PermissionDefinition Definition { get; internal set; }
    public Character_Trainable Granter { get; internal set; }
    public Character_Trainable Holder { get; internal set; }
    /// <summary>Acceptance modifier applied (0 when the permission refused the check instead).</summary>
    public int Penalty { get; internal set; }
    /// <summary>This missing permission set the check to 0: a Hard gate (see PermissionMode). SoftEvent never refuses.</summary>
    public bool Refuses { get; internal set; }
    public PermissionQueryResult Query { get; internal set; }
    /// <summary>The granter has low consciousness: noticed only for its [id]_LowConsciousness kojo - no penalty, no
    /// refusal, no request and no demand.</summary>
    public bool Unaware { get; internal set; }
}

/// <summary>
/// Permission rules (PermissionDefinition.rules) applied to one willingness check, after the parent/child Modifiers
/// calculation so the leaf command, variant and actual pair are known. Read-only: never grants or requests.
/// </summary>
public partial class EvaluationPackage
{
    /// <summary>
    /// Adds context tags for one willingness check: ownerTags = the granter's side, comTags = the command's.
    /// Extend PermissionContextCollectors instead of hardcoding context into jobs.
    /// </summary>
    public delegate void PermissionContextCollector(EvaluationPackage ep, bool isDoer, Character_Trainable granter,
        HashSet<string> ownerTags, HashSet<string> comTags);

    public static readonly List<PermissionContextCollector> PermissionContextCollectors = new List<PermissionContextCollector>
    {
        CollectPermissionBaseTags,
        CollectPermissionBodyTags,
        CollectPermissionSceneTags,
        CollectPermissionProtectionTags,
        CollectPermissionPartnerTags
    };

    List<MissingPermission> missingPermissions = new List<MissingPermission>();
    /// <summary>Missing permissions found by the latest Evaluate (every willingness check of this EP, distinct per
    /// granter / holder / permission). Separate from the legacy hasPermission flag.</summary>
    [JsonIgnore] public IReadOnlyList<MissingPermission> MissingPermissions { get { return missingPermissions; } }

    /// <summary>Permissions the pair's requester (PairRequester) has not given yet: kept out of MissingPermissions - the
    /// requester is never penalized, asked or demanded for their own act - and granted when it runs (GrantRequesterPermissions).</summary>
    List<MissingPermission> requesterPermissions = new List<MissingPermission>();

    /// <summary>Warm-atmosphere and coerced auto-grants queued during RequestMissingPermissions and committed only if the
    /// act is accepted or forced (CommitPendingPermissionGrants), preventing grant kojo on a refused attempt.</summary>
    [JsonIgnore] List<MissingPermission> pendingWarmGrants = new List<MissingPermission>();
    [JsonIgnore] List<MissingPermission> pendingCoercedGrants = new List<MissingPermission>();

    bool IsPendingAutoGrant(PermissionDefinition definition, Character_Trainable granter, Character_Trainable holder)
    {
        for (int i = 0; i < pendingWarmGrants.Count; i++)
        {
            var m = pendingWarmGrants[i];
            if (m.Definition == definition && m.Granter == granter && m.Holder == holder) return true;
        }
        for (int i = 0; i < pendingCoercedGrants.Count; i++)
        {
            var m = pendingCoercedGrants[i];
            if (m.Definition == definition && m.Granter == granter && m.Holder == holder) return true;
        }
        return false;
    }

    /// <summary>Clears what the latest Evaluate found (Evaluate, before the willingness checks).</summary>
    void ResetPermissionResults()
    {
        missingPermissions.Clear();
        requesterPermissions.Clear();
    }

    /// <summary>
    /// Who asked for this pair's act: the doer without a master or as their own master; a master who is someone else
    /// only as this pair's receiver (A orders B to do X on A). A orders B to do X on C: nobody - B and C are both asked.
    /// </summary>
    Character_Trainable PairRequester
    {
        get
        {
            var master = Package?.Master;
            if (master == null || master == Doer) return Doer;
            return master == Receiver ? master : null;
        }
    }

    /// <summary>
    /// The act ran (accepted pair, ActionPackage execution): the requester's own missing permissions are granted to
    /// the partner (PermissionGrantSource.Initiated), silently. Normal for a sexual partner, else Temporary (ResolveGrantType).
    /// </summary>
    internal void GrantRequesterPermissions(MessageCollect logTarget = null)
    {
        if (requesterPermissions.Count == 0 || Response < Memory_Response.Accept || Package.MachineControlledDoer) return;
        foreach (var granted in requesterPermissions)
        {
            if (PermissionService.TryGrant(granted.Granter, granted.Holder, granted.Definition.ID, PermissionGrantSource.Initiated, out var changed)
                && changed && Package.ResolveInEvent)
                EventUtility.LogPermissionGrant(Package.SourceEvent, granted,
                    PermissionService.ResolveGrantType(granted.Query, PermissionGrantSource.Initiated),
                    logTarget ?? permissionKojoTarget, after: true);
        }
    }

    /// <summary>
    /// Matches every permission's rules against this check (granter = self) and, for each matched permission the holder
    /// does not have, adds its penalty or sets the check to 0, per PermissionMode. Each permission counts once per check.
    /// Unconscious / time-stopped granters are not checked. A low-consciousness granter's missing permissions are only
    /// noted (MissingPermission.Unaware) for its kojo - the check itself is untouched. A climaxing granter cannot refuse:
    /// a Hard permission counts as missing without setting the check to 0.
    /// </summary>
    void ApplyPermissionRules(Modifiers result, bool isDoer, Character_Trainable self, Character_Trainable checkTarget)
    {
        if (self == null || targetCOM == null || self.Stats.isConsciousnessUnconscious || self.isTimeStopped) return;
        // event package that skips permissions (ActionPackage.SkipPermissions): nothing missing, nothing penalized or granted
        if (Package != null && Package.SkipPermissions) return;
        bool unaware = self.Stats.isConsciousnessReduced;
        var index = scr_System_Serializer.current?.MasterList?.PermissionDefinitions;
        if (index?.list == null) return;
        var partner = isDoer ? Receiver : Doer;

        var requester = PairRequester;
        HashSet<string> ownerTags = null, comTags = null;
        foreach (var definition in index.list)
        {
            if (definition == null || definition.rules == null || definition.rules.Count == 0) continue;
            // only the registered definition (duplicates / invalid IDs are rejected by the index)
            if (!ReferenceEquals(index.GetByID(definition.ID), definition)) continue;

            var holder = definition.holderRole == PermissionHolderRole.CheckTarget ? checkTarget : partner;
            if (holder == null || holder.SocialIdentity == self.SocialIdentity) continue;
            // the permission does not concern this granter's body (charaReq, e.g. no vagina / no fertile womb)
            if (!PermissionService.IsApplicable(self, definition)) continue;
            if (PermissionService.BypassesActPermission(self, definition)) continue;

            if (ownerTags == null) BuildPermissionContext(isDoer, self, out ownerTags, out comTags);
            PermissionRule matched = null;
            foreach (var rule in definition.rules)
            {
                if (rule != null && rule.Matches(isDoer, ownerTags, comTags)) { matched = rule; break; }
            }
            if (matched == null) continue;

            // an unusable pair counts as missing, as the legacy HasPermission_* wrappers did
            var query = PermissionService.Query(self.SocialIdentity, holder.SocialIdentity, definition.ID);
            if (query.Error.Length == 0 && query.HasPermission)
            {
                if (query.IsCoercedOnly) result.hasCoercedPermission = true;
                definition.EvaluateActPermission(this, result, self, holder, query, true);
                continue;
            }

            // the requester asked for this act: never penalized, asked or demanded - granted when the act runs
            if (self == requester)
            {
                if (query.Error.Length == 0 && !requesterPermissions.Exists(x => x.Definition == definition && x.Holder == holder))
                    requesterPermissions.Add(new MissingPermission { Definition = definition, Granter = self, Holder = holder, Query = query });
                continue;
            }

            if (unaware)
            {
                if (!missingPermissions.Exists(x => x.Definition == definition && x.Granter == self && x.Holder == holder))
                    missingPermissions.Add(new MissingPermission { Definition = definition, Granter = self, Holder = holder, Query = query, Unaware = true });
                continue;
            }

            // Preview the same individual grants the action would receive, without storing them.
            if (query.Error.Length == 0)
            {
                bool previewEvent = Package?.PreviewPermissionGrants == PermissionGrantSource.Event;
                bool previewRequestVoluntary = Package?.PreviewPermissionGrants == PermissionGrantSource.Request
                    && PermissionService.AcceptsRequest(self, holder, query);
                bool previewRequestCoerced = !previewRequestVoluntary
                    && Package?.PreviewPermissionGrants == PermissionGrantSource.Request
                    && PermissionService.AcceptsCoercedRequest(self, holder, query);
                if (previewEvent || previewRequestVoluntary || previewRequestCoerced || IsPendingAutoGrant(definition, self, holder))
                {
                    if (previewRequestCoerced) result.hasCoercedPermission = true;
                    definition.EvaluateActPermission(this, result, self, holder, query, true);
                    continue;
                }
            }

            // Custom validator skipped this permission (e.g. co-owned assigned bed): skip penalty and auto-request.
            if (definition.EvaluateActPermission(this, result, self, holder, query, false)) continue;

            // label text only when collected (Modifiers.labels)
            string label = !result.labels ? "" : definition.missingTooltip != ""
                ? LocalizeDictionary.QueryThenParse(definition.missingTooltip)
                : LocalizeDictionary.QueryThenParse("ui_permission_missing").Replace("$permission$", LocalizeDictionary.QueryThenParse(definition.displayName));
            int penalty = 0;
            bool refuses;
            switch (definition.mode)
            {
                case PermissionMode.Hard:
                    // true gate: previews included, forcing cannot override it - only a climax can (cannot refuse)
                    refuses = !self.Climaxing;
                    break;
                case PermissionMode.SoftEvent:
                    // only the soft penalty, previews and real turns alike - the acceptance check decides. An act accepted
                    // while it is still missing is stopped before it begins and the granter's demand plays instead
                    // (ActionPackage.TryStopForDemand, demandEventID). A pushed ("forced") command, or any later act of a
                    // pair already pushed past in this scene, gets no demand - nor does a climaxing granter.
                    refuses = false;
                    bool pushedInScene = job is Job_Sex_Group scene && scene.HasPermissionPush(self.RefID, holder.RefID, definition.ID);
                    // preview: say on the tooltip line that the granter will make a demand
                    if (result.labels && !permissionRequestsAsked && !Package.isForced && !pushedInScene && !self.Climaxing)
                        label += LocalizeDictionary.QueryThenParse("ui_permission_missing_softEvent");
                    break;
                default:
                    refuses = false;
                    break;
            }
            if (refuses)
            {
                if (result.labels) result.AddModifier(self.RefID, $"[{label}]", 0);
                result.RateValue = 0;
            }
            else
            {
                penalty = matched.penalty ?? definition.missingPermissionPenalty ?? 0;
                if (result.labels) result.AddModifier(self.RefID, $"[{label}]", penalty);
                result.bonus += penalty;
            }
            if (definition.legacyConsent) result.hasPermission = false;

            if (!missingPermissions.Exists(x => x.Definition == definition && x.Granter == self && x.Holder == holder))
                missingPermissions.Add(new MissingPermission { Definition = definition, Granter = self, Holder = holder, Penalty = penalty, Query = query,
                    Refuses = refuses });
        }
    }

    /// <summary>Kojo the granter says when a request for permissionID is granted ([id]_Granted, e.g.
    /// permission_sex_anal_Granted) - the same entry the OnDialogue_Permissions events fetch. No shared fallback.</summary>
    public static string PermissionGrantedKojoID(string permissionID) { return $"{permissionID}_Granted"; }

    /// <summary>Set once this EP went through its request phase. Not serialized: a repeat round rebuilds its EPs and asks again.</summary>
    [JsonIgnore] bool permissionRequestsDone = false;
    /// <summary>The request phase actually asked (not skipped for forceAccept / event-run / LLM-injected commands): only
    /// then can a SoftEvent permission quasi-refuse - previews and skipped turns just take its penalty.</summary>
    [JsonIgnore] bool permissionRequestsAsked = false;

    /// <summary>
    /// Real-round permission requests, run before the EP's acceptance evaluation (ActionPackage.Request, and the repeat
    /// branch of Execute). Never called by Validate / Evaluate / tooltips / LLM export. Every missing requestable
    /// permission is requested from its granter (who must be able to answer: canAct - not unconscious, sleeping
    /// included, nor time-stopped), the player as granter included. The granter's relationship toward the holder
    /// decides, no roll (adjusted requestRequirements, shared with the dialogue menu): granted -> [id]_Granted kojo,
    /// a normal grant with normalGrantRelationshipTags and today's temporary one without; refused -> [id]_Refused kojo,
    /// once per scene for the pair and permission (later rounds ask again silently). Force-accepted requests (forceAccept), event-run commands (SourceEvent) and LLM-injected
    /// results never create a voluntary grant; "forced"-tagged commands (isForced) still request. Once per EP: Request(false) re-runs on the same EPs do not ask twice.<br/>
    /// A low-consciousness granter (MissingPermission.Unaware) is not asked: it says [id]_LowConsciousness_Climax while
    /// climaxing (else / missing: [id]_LowConsciousness). A climaxing granter that cannot be asked says [id]_Refused.
    /// Every kojo here except the granted one shares the once-per-scene record (TryRecordPermissionAnswer).
    /// </summary>
    /// <param name="kojoTarget">where the granted / refused kojo go (event "request" mode: the event's collector); null = job.m</param>
    internal void RequestMissingPermissions(Memory_Response forceAccept, MessageCollect kojoTarget = null)
    {
        if (permissionRequestsDone) return;
        permissionRequestsDone = true;
        permissionKojoTarget = kojoTarget;
        pendingWarmGrants.Clear();
        pendingCoercedGrants.Clear();
        if (Package == null || targetCOM == null || Doer == null) return;
        if (Receiver == null && (Package.Master == null || Package.Master == Doer)) return;
        if (Receiver != null && Doer == Receiver) return;
        // event-authored executions (ExecuteAPOnSingleChara...) are arranged, not voluntary - unless the event opts into
        // asking (permission mode "request", ActionPackage.RequestPermissions). A "forced" command still asks.
        if (forceAccept != Memory_Response.None || (Package.SourceEvent != null && !Package.RequestPermissions)) return;
        if (epjson != null && epjson.command_result != Memory_Response.None) return;

        permissionRequestsAsked = true;
        Evaluate(true);
        if (missingPermissions.Count == 0) return;
        foreach (var missing in missingPermissions.ToArray())
        {
            if (missing.Unaware)
            {
                // low consciousness: never asked, never granted - only the hazy kojo, once per scene
                if (missing.Granter.canAct && TryRecordPermissionAnswer(missing))
                {
                    var kojoID = PermissionLowConsciousnessKojoID(missing.Definition.ID);
                    if (!missing.Granter.Climaxing || !LogPermissionKojo(missing.Granter, missing.Holder, kojoID + "_Climax", PermissionGrantType.Normal))
                        LogPermissionKojo(missing.Granter, missing.Holder, kojoID, PermissionGrantType.Normal);
                }
                continue;
            }
            if (!PermissionService.CanRequest(missing.Granter, missing.Holder, missing.Query))
            {
                // a climaxing granter cannot refuse the act, but still says no to what it could not be asked for
                if (missing.Granter.Climaxing && missing.Granter.canAct && missing.Query != null && missing.Query.Error.Length == 0
                    && !ShouldSuppressRefusedPermissionKojo(missing) && TryRecordPermissionAnswer(missing))
                    LogPermissionKojo(missing.Granter, missing.Holder, PermissionRefusedKojoID(missing.Definition.ID), PermissionGrantType.Normal);
                continue;
            }
            if (!PermissionService.AcceptsRequest(missing.Granter, missing.Holder, missing.Query))
            {
                // P3-4: Coerced temporary permission under active intimidated pressure + afraid/terrified attitude.
                // Defer grant & kojo until TryRespond confirms acceptance/force so a refused act never grants or logs it.
                if (PermissionService.AcceptsCoercedRequest(missing.Granter, missing.Holder, missing.Query))
                {
                    pendingCoercedGrants.Add(missing);
                    continue;
                }

                // refusal kojo once per scene for the pair and permission; the next rounds ask again silently
                if (!ShouldSuppressRefusedPermissionKojo(missing) && TryRecordPermissionAnswer(missing))
                    LogPermissionKojo(missing.Granter, missing.Holder, PermissionRefusedKojoID(missing.Definition.ID), PermissionGrantType.Normal);
                continue;
            }
            // P3-3: Warm atmosphere framing grant — defer until TryRespond confirms acceptance/force to avoid refusal whiplash.
            if (missing.Granter.Relationships != null && missing.Granter.Relationships.HasDeepTalkAtmosphere(missing.Holder))
            {
                pendingWarmGrants.Add(missing);
                continue;
            }
            // Lifetime is independent of request eligibility (nonpartners receive today's grant).
            var grantType = PermissionService.ResolveGrantType(missing.Query, PermissionGrantSource.Request);
            if (!PermissionService.TryGrant(missing.Granter, missing.Holder, missing.Definition.ID, PermissionGrantSource.Request,
                out var changed) || !changed) continue;
            if (!LogPermissionKojo(missing.Granter, missing.Holder, PermissionGrantedKojoID(missing.Definition.ID), grantType)
                && Package.ResolveInEvent)
                EventUtility.LogPermissionGrant(Package.SourceEvent, missing, grantType, permissionKojoTarget);
        }
    }

    /// <summary>
    /// Commits deferred warm-atmosphere and coerced auto-grants only when the act is accepted or forced;
    /// discards them silently when the NPC refuses so no grant or framing kojo fires on a rejected attempt.
    /// </summary>
    internal void CommitPendingPermissionGrants(Memory_Response forceAccept)
    {
        if (pendingWarmGrants.Count == 0 && pendingCoercedGrants.Count == 0) return;
        bool accepted = response >= Memory_Response.Accept || forceAccept >= Memory_Response.Accept;
        if (accepted)
        {
            bool grantedAny = false;
            List<(int granter, int holder)> loggedWarmPairs = null;
            for (int i = 0; i < pendingWarmGrants.Count; i++)
            {
                var missing = pendingWarmGrants[i];
                var grantType = PermissionService.ResolveGrantType(missing.Query, PermissionGrantSource.Request);
                if (!PermissionService.TryGrant(missing.Granter, missing.Holder, missing.Definition.ID, PermissionGrantSource.Request,
                    out var changed) || !changed) continue;
                grantedAny = true;
                missingPermissions.RemoveAll(x => x.Definition == missing.Definition && x.Granter == missing.Granter && x.Holder == missing.Holder);
                var pair = (missing.Granter.RefID, missing.Holder.RefID);
                loggedWarmPairs ??= new List<(int, int)>(2);
                if (!loggedWarmPairs.Contains(pair))
                {
                    loggedWarmPairs.Add(pair);
                    LogPermissionKojo(missing.Granter, missing.Holder, "Permission_WarmAtmosphere_Grant", grantType);
                }
                if (!LogPermissionKojo(missing.Granter, missing.Holder, PermissionGrantedKojoID(missing.Definition.ID), grantType)
                    && Package.ResolveInEvent)
                    EventUtility.LogPermissionGrant(Package.SourceEvent, missing, grantType, permissionKojoTarget);
            }
            List<(int granter, int holder)> loggedCoercedPairs = null;
            for (int i = 0; i < pendingCoercedGrants.Count; i++)
            {
                var missing = pendingCoercedGrants[i];
                if (!PermissionService.TryGrantCoerced(missing.Granter, missing.Holder, missing.Definition.ID, out var coercedChanged)
                    || !coercedChanged) continue;
                grantedAny = true;
                missingPermissions.RemoveAll(x => x.Definition == missing.Definition && x.Granter == missing.Granter && x.Holder == missing.Holder);
                if (missing.Granter == Doer) doerHasCoercedPermission = true;
                if (missing.Granter == Receiver) receiverHasCoercedPermission = true;
                hasCoercedPermission = true;
                var pair = (missing.Granter.RefID, missing.Holder.RefID);
                loggedCoercedPairs ??= new List<(int, int)>(2);
                if (loggedCoercedPairs.Contains(pair)) continue;
                loggedCoercedPairs.Add(pair);
                LogPermissionKojo(missing.Granter, missing.Holder, "Permission_Coerced_Grant", PermissionGrantType.Temporary);
                missing.Granter.Relationships?.IncreaseRelationshipWith(missing.Holder.RefID, RelationshipScoreType.Badwill, 8f, null, silent: false);
                if (missing.Granter.Memory != null)
                {
                    string desc = LocalizeDictionary.QueryThenParse("mem_coerced_permission_grant")
                        .Replace("$target$", missing.Holder.CallName)
                        .Replace("$permission$", LocalizeDictionary.QueryThenParse(missing.Definition.displayName));
                    var mem = new MemInstance(
                        new List<int> { missing.Holder.RefID },
                        new List<string> { "coerced" },
                        "", -1, missing.Holder.RefID, false,
                        Memory_Response.Refuse, Memory_Attitude.Neutral, desc);
                    mem.AddMoodletScore(-1f, -1f, 0f);
                    missing.Granter.Memory.AddEntry(mem, new List<string> { "forbidMerge", "coerced" });
                }
            }
            if (grantedAny)
            {
                if (!doerHasPermission && !missingPermissions.Exists(x => x.Definition != null && x.Definition.legacyConsent && x.Granter == Doer))
                    doerHasPermission = true;
                if (!receiverHasPermission && !missingPermissions.Exists(x => x.Definition != null && x.Definition.legacyConsent && x.Granter == Receiver))
                    receiverHasPermission = true;
                hasPermission = doerHasPermission && receiverHasPermission;
                hasCoercedPermission = hasCoercedPermission || doerHasCoercedPermission || receiverHasCoercedPermission;
            }
        }
        pendingWarmGrants.Clear();
        pendingCoercedGrants.Clear();
    }

    /// <summary>Kojo the granter says when a request for permissionID is refused ([id]_Refused) - shared with the
    /// OnDialogue_Permissions events. No shared fallback.</summary>
    public static string PermissionRefusedKojoID(string permissionID) { return $"{permissionID}_Refused"; }

    /// <summary>Kojo a low-consciousness granter says instead of being asked ([id]_LowConsciousness; while climaxing
    /// [id]_LowConsciousness_Climax is tried first).</summary>
    public static string PermissionLowConsciousnessKojoID(string permissionID) { return $"{permissionID}_LowConsciousness"; }

    /// <summary>Once per sex scene for the pair and permission (outside a scene: always true). Shared by the refused and
    /// low-consciousness kojo so an answered permission does not repeat its line every round.</summary>
    bool TryRecordPermissionAnswer(MissingPermission missing)
    {
        return !(job is Job_Sex_Group scene) || scene.TryRecordPermissionAnswer(missing.Granter.RefID, missing.Holder.RefID, missing.Definition.ID);
    }

    /// <summary>
    /// True when the granter cannot refuse the act (cannotRefuse, isRestrained, or the DebugMode imprisoned override)
    /// and the missing permission is not an interactive SoftEvent demand: hides its [id]_Refused kojo without
    /// consuming TryRecordPermissionAnswer. Auto-grants still display [id]_Granted, and interactive SoftEvent demand
    /// permissions (mode == SoftEvent with demandEventID) keep both their log-side refusal and demand event.
    /// </summary>
    static bool ShouldSuppressRefusedPermissionKojo(MissingPermission missing)
    {
        if (missing?.Granter == null || missing.Definition == null) return false;
        if (missing.Definition.mode == PermissionMode.SoftEvent && !string.IsNullOrEmpty(missing.Definition.demandEventID))
            return false;
        var g = missing.Granter;
        return g.cannotRefuse || g.isRestrained
            || (scr_System_CampaignManager.current != null && scr_System_CampaignManager.current.DebugMode && g.isImprisoned);
    }

    /// <summary>The granter's [id]_Granted / _Refused kojo into the job's messages, ahead of this round's acceptance
    /// result. Fetched from the personality directly: RelationshipManager's kojo getters skip the player, who answers
    /// here too. grantType fills the $permission_grant_type$ token of the granted kojo's consent line. False when the
    /// personality has no valid entry.</summary>
    /// <summary>RequestMissingPermissions' kojoTarget for this EP's request phase (not serialized, like the request flags).</summary>
    [JsonIgnore] MessageCollect permissionKojoTarget = null;

    bool LogPermissionKojo(Character_Trainable granter, Character_Trainable holder, string kojoID, PermissionGrantType grantType)
    {
        if (!RelationshipManager.CanQueryKojo(granter, allowPlayer: true)) return false;
        var m = permissionKojoTarget ?? job?.m;
        var personality = granter.Relationships?.Personality;
        if (m == null || personality == null) return false;

        var kol = new KojoCollector(granter, kojoID);
        kol.LoadRel(granter.Relationships.FindRelationshipWith(holder));
        var message = personality.GetKOJOMessage(kol);
        if (message == null) return false;
        kol.collect = message;
        if (!kol.isValid) return false;
        // the [id]_Granted kojo itself carries the 【从$self$那获得了「…」的合意$permission_grant_type$】 line
        kol.ReplaceString("$self$", granter.FirstName);
        kol.ReplaceString("$target$", holder.FirstName);
        kol.ReplaceString("$permission_grant_type$", PermissionService.GrantTypeLabel(grantType));
        m.AddKojo(kol);
        return true;
    }

    // BuildPermissionContext per side, for the current Evaluate: the request check builds it twice (doer -> master, doer ->
    // receiver) and the response check twice, from identical inputs. Dropped with the tag cache (InvalidateTagCache).
    [JsonIgnore] HashSet<string> contextOwnerTags_doer, contextComTags_doer, contextOwnerTags_receiver, contextComTags_receiver;
    [JsonIgnore] Character_Trainable contextGranter_doer, contextGranter_receiver;

    void ClearPermissionContextCache()
    {
        contextGranter_doer = null;
        contextGranter_receiver = null;
    }

    void BuildPermissionContext(bool isDoer, Character_Trainable granter, out HashSet<string> ownerTags, out HashSet<string> comTags)
    {
        if (isDoer)
        {
            if (contextOwnerTags_doer == null)
            {
                contextOwnerTags_doer = new HashSet<string>(StringComparer.Ordinal);
                contextComTags_doer = new HashSet<string>(StringComparer.Ordinal);
            }
            ownerTags = contextOwnerTags_doer;
            comTags = contextComTags_doer;
            if (ReferenceEquals(contextGranter_doer, granter)) return;
            contextGranter_doer = null;
        }
        else
        {
            if (contextOwnerTags_receiver == null)
            {
                contextOwnerTags_receiver = new HashSet<string>(StringComparer.Ordinal);
                contextComTags_receiver = new HashSet<string>(StringComparer.Ordinal);
            }
            ownerTags = contextOwnerTags_receiver;
            comTags = contextComTags_receiver;
            if (ReferenceEquals(contextGranter_receiver, granter)) return;
            contextGranter_receiver = null;
        }
        ownerTags.Clear();
        comTags.Clear();
        foreach (var collector in PermissionContextCollectors) collector(this, isDoer, granter, ownerTags, comTags);
        // marked built only once complete
        if (isDoer) contextGranter_doer = granter;
        else contextGranter_receiver = granter;
    }

    /// <summary>
    /// Granter's own EP tags plus its position; COM tags = the leaf command's and its parent's comTags only - not the
    /// EP's extra tags (GetCOMTags turns initSex into "sex", and the legacy checks never saw those).
    /// </summary>
    static void CollectPermissionBaseTags(EvaluationPackage ep, bool isDoer, Character_Trainable granter,
        HashSet<string> ownerTags, HashSet<string> comTags)
    {
        ownerTags.UnionWith(isDoer ? ep.DoerSelfTag : ep.ReceiverSelfTag);
        ownerTags.Add(isDoer ? "doer" : "receiver");
        if (ep.targetCOM.isSleepCOM && ep.Package != null && ep.Package.actorRefs.Count > 1
            && (ep.Receiver != null || (ep.Package.Master != null && ep.Package.actorRefs.Contains(ep.Package.Master.RefID))))
            ownerTags.Add("sleep_together");
        comTags.UnionWith(ep.targetCOM.comTags);
        if (ep.targetCOM.ParentCOM != null) comTags.UnionWith(ep.targetCOM.ParentCOM.comTags);
        AddDoerRacePermissionTags(ep, comTags);
    }

    static readonly List<string> doerRaceKeywordsScratch = new List<string>();

    /// <summary>
    /// COM.permissionTagsByDoerRace: comTags the permission rules see for this doer's race (e.g. licking by a non-animal
    /// asks for permission_intimacy_high - Docs/Heat/Plan_HeatApproach.md §8b).
    /// </summary>
    static void AddDoerRacePermissionTags(EvaluationPackage ep, HashSet<string> comTags)
    {
        var entries = ep.targetCOM.permissionTagsByDoerRace;
        if (entries == null || entries.Count == 0 || ep.Doer == null) return;
        var keywords = doerRaceKeywordsScratch;
        keywords.Clear();
        Trait_Requirement.GetRaceKeywords(ep.Doer, keywords);
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry == null || entry.comTags == null) continue;
            if (entry.requireRaceKeywords != null && entry.requireRaceKeywords.Count > 0 && !ContainsAny(keywords, entry.requireRaceKeywords)) continue;
            if (entry.forbidRaceKeywords != null && ContainsAny(keywords, entry.forbidRaceKeywords)) continue;
            comTags.UnionWith(entry.comTags);
        }
    }

    static bool ContainsAny(List<string> keywords, List<string> wanted)
    {
        for (int i = 0; i < wanted.Count; i++)
            if (keywords.Contains(wanted[i])) return true;
        return false;
    }

    /// <summary>body_[tag] for the granter's body parts the command uses, partner_body_[tag] for the partner's: the
    /// command's and its variant's requirement body tags, plus an ingest command's ingestBodyTag on the receiver side.</summary>
    static void CollectPermissionBodyTags(EvaluationPackage ep, bool isDoer, Character_Trainable granter,
        HashSet<string> ownerTags, HashSet<string> comTags)
    {
        var com = ep.targetCOM;
        var doerParts = new HashSet<string>(StringComparer.Ordinal);
        var receiverParts = new HashSet<string>(StringComparer.Ordinal);

        var baseReq = com.requirements?.requirement;
        if (baseReq != null)
        {
            doerParts.UnionWith(baseReq.doerBodyTags);
            receiverParts.UnionWith(baseReq.receiverBodyTags);
        }
        int variantID = ep.VariantID;
        if (variantID >= 0 && variantID < com.variants.Count)
        {
            var variantReq = com.variants[variantID].requirements?.requirement;
            if (variantReq != null)
            {
                doerParts.UnionWith(variantReq.doerBodyTags);
                receiverParts.UnionWith(variantReq.receiverBodyTags);
            }
        }
        if (com is COM_IngestItem ingest && !string.IsNullOrEmpty(ingest.ingestBodyTag)) receiverParts.Add(ingest.ingestBodyTag);

        var partner = isDoer ? ep.Receiver : ep.Doer;
        var ownChosen = isDoer ? ep.doerInternal : ep.receiverInternal;
        var partnerChosen = isDoer ? ep.receiverInternal : ep.doerInternal;
        // An artificial penis that cannot ejaculate (strap-on, dildo) is non-penile for unprotected-penis / danger-day-creampie
        // permission checks; one that can (comp_BodyInternal.cumOrganBaseID - Character_Body.FindWornEjaculator) counts as a penis.
        bool ownPenisArtificial = (ownChosen != null && ownChosen.IsArtificial && ownChosen.hasTag("penis") && ownChosen.CumVolume <= 0)
            || (ownChosen == null && granter?.Body != null && !granter.Body.HasBodyTag("penis", includeArtificial: false) && granter.Body.FindWornEjaculator() == null);
        bool partnerPenisArtificial = (partnerChosen != null && partnerChosen.IsArtificial && partnerChosen.hasTag("penis") && partnerChosen.CumVolume <= 0)
            || (partnerChosen == null && partner?.Body != null && !partner.Body.HasBodyTag("penis", includeArtificial: false) && partner.Body.FindWornEjaculator() == null);

        foreach (var part in isDoer ? doerParts : receiverParts)
        {
            if (part == "penis" && ownPenisArtificial) continue;
            ownerTags.Add("body_" + part);
        }
        foreach (var part in isDoer ? receiverParts : doerParts)
        {
            if (part == "penis" && partnerPenisArtificial) continue;
            ownerTags.Add("partner_body_" + part);
        }
    }

    /// <summary>
    /// condom: the granter's organ in this act wears an empty condom; partner_condom: the partner's does
    /// (EvaluationPackage.IsActOrganProtected - the organ chosen, or the one the pick will prefer). A filled condom is
    /// not protection.
    /// </summary>
    static void CollectPermissionProtectionTags(EvaluationPackage ep, bool isDoer, Character_Trainable granter,
        HashSet<string> ownerTags, HashSet<string> comTags)
    {
        if (ep.IsActOrganProtected(isDoer)) ownerTags.Add("condom");
        if (ep.Receiver != null && ep.Receiver != ep.Doer && ep.IsActOrganProtected(!isDoer)) ownerTags.Add("partner_condom");
    }

    /// <summary>
    /// partner_dangerDay: the act partner can conceive right now - a danger day (ReproductionUtility.IsDangerDay) with a
    /// fertile womb (e.g. permission_sex_dangerday_creampie_penis, the penis owner's side).
    /// </summary>
    static void CollectPermissionPartnerTags(EvaluationPackage ep, bool isDoer, Character_Trainable granter,
        HashSet<string> ownerTags, HashSet<string> comTags)
    {
        var partner = isDoer ? ep.Receiver : ep.Doer;
        if (partner == null || partner == granter) return;
        if (ReproductionUtility.IsDangerDay(partner) && ReproductionUtility.HasFertileWomb(partner)) ownerTags.Add("partner_dangerDay");
    }

    /// <summary>
    /// scene_group: the sex job has more than 2 actors. scene_observed: someone awake and conscious who is not taking
    /// part (sex job actors, or this command's actors outside a sex job) is in the room.
    /// </summary>
    static void CollectPermissionSceneTags(EvaluationPackage ep, bool isDoer, Character_Trainable granter,
        HashSet<string> ownerTags, HashSet<string> comTags)
    {
        // comTags is filled by CollectPermissionBaseTags, which runs first: no rule reading a scene tag can match this
        // command (e.g. a non-sex one) -> the scene tags change nothing, skip the room scan
        var index = scr_System_Serializer.current?.MasterList?.PermissionDefinitions;
        if (index == null || !index.SceneTagsMatter(isDoer, comTags)) return;

        var participants = sceneParticipantsScratch;
        participants.Clear();
        var job = ep.job;
        if (job is Job_Sex_Group)
        {
            foreach (var actor in job.Actors) if (actor != null) participants.Add(actor.RefID);
            if (participants.Count > 2) ownerTags.Add("scene_group");
        }
        else if (ep.Package != null) participants.UnionWith(ep.Package.actorRefs);

        var room = job?.ParentRoom ?? granter.CurrentRoom;
        if (room == null) return;
        var occupants = room.RoomChara;
        for (int i = 0; i < occupants.Count; i++)
        {
            var c = occupants[i];
            if (c == null || participants.Contains(c.RefID) || c == granter) continue;
            // awake and conscious: cached by the room per occupant (Room_Instance.OccupantCanNotice)
            if (c.isTimeStopped || !room.OccupantCanNotice(i)) continue;
            // a stall's door hides the scene (room dividers blocking visibility)
            if (!(ep.Package != null ? MapUtility.CanSee(c, ep.Package) : MapUtility.CanSee(c, granter))) continue;
            ownerTags.Add("scene_observed");
            break;
        }
    }

    // CollectPermissionSceneTags' participant set, reused (main thread only)
    static readonly HashSet<int> sceneParticipantsScratch = new HashSet<int>();
}
