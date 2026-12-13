using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime support for the Sleep Event Extension (Plans/SleepEventExtension.md):
/// - Privacy & partner checks for bedtime masturbation (2.1) and partner invitation (2.1.2)
/// - Starting solo masturbation / bedtime sex / sleep sex jobs with end-event hooks
/// - Handling ongoing-sex join choices ([Join], [Join and skip], [Cancel]) & NPC ST/EN threshold
/// - Post-sex no-show Desire penalty, sleep-need reduction buff, and returning to sleep
/// - NPC sleep sex behavior nodes (Docs/SleepSex/Plan_SleepSexBehaviorNodes.md): engage / night assault, masturbation spots
/// </summary>
public static class SleepSexUtility
{
    public const string Cooldown_SleepFallback = "sleep_sex_fallback_cd";
    public const string Cooldown_SleepMasturbate = "sleep_sex_masturbate_cd";
    public const string Status_SleepSatisfied = "chara_status_sex_sleep_satisfied";
    public const string EventID_SleepSexEnd = "OnSleepSexEnd";
    public const string EventID_JoinOngoingSex = "OnJoinOngoingSex";
    public const string EventID_InvitePlayer = "OnSleepSexInvitePlayer";
    public const string EventID_EnterInvited = "OnEnterRoom_SleepSexInvited";
    public const string EventID_SexEncounter = "OnEnterRoom_SexEncounter";
    public const int MasturbationMaxMinutes = 60;
    const int AnimalJoinMaxMinutes = 150;
    public const int FallbackCooldownHours = 8;
    public const int MasturbateCooldownHours = 20;
    /// <summary> once a night (Docs/SleepSex/Plan_NightAssaultEvent.md D5): set when a night assault starts, whatever its
    /// outcome; blocks partner-seeking (TryEngageForSleepSex) even on the restless retry - masturbation stays open </summary>
    public const string Cooldown_NightAssault = "night_assault_cd";
    public const int NightAssaultCooldownHours = 12;
    public const int SleepSatisfiedDurationMinutes = 14 * 60;
    public const float NoShowDesirePenalty = -15f;
    public const float JoinMinStaminaPercent = 0.5f;
    public const float JoinMinEnergyPercent = 0.5f;

    enum Morality { Instinct, Low, Medium, High }
    const string RequiredPlayerChoices = "sleep_required_player_choices";

    /// <summary>
    /// Dispatches SleepSexAction event executions. Returns true on success so EventEntry_Branch can branch on it.
    /// </summary>
    public static bool Execute(EventInstance ev, List<string> args)
    {
        if (ev == null || args == null || args.Count == 0) return false;
        var self = ev.Self;
        string op = args[0];
        switch (op)
        {
            case "check_solo_private":
                return CheckSoloPrivate(ev, self);
            case "check_shared_partner_away":
                return CheckSharedPartnerAway(ev, self);
            case "npc_witness_leave":
                return BindNPCWitnessLeave(ev, self);
            case "start_masturbate":
            {
                string inviteKey = args.Count > 1 ? args[1] : "";
                return StartMasturbate(ev, self, inviteKey);
            }
            case "start_bedtime_sex":
            {
                string partnerKey = args.Count > 1 ? args[1] : "";
                bool isSleepSex = args.Count > 2 && args[2].Equals("true", StringComparison.OrdinalIgnoreCase);
                return StartBedtimeSex(ev, self, partnerKey, isSleepSex);
            }
            case "wake_sleeper_bad_mood":
            {
                string targetKey = args.Count > 1 ? args[1] : "";
                return WakeSleeperBadMood(ev, targetKey);
            }
            case "handle_sex_end":
                return HandleSexEnd(ev);
            case "apply_skip_sex_aftermath":
            {
                string partnerKey = args.Count > 1 ? args[1] : "";
                return ApplySkipSexAftermath(ev, partnerKey);
            }
            case "start_player_request_sex":
                return StartPlayerRequestSex(ev);
            case "try_force_player":
                return TryForcePlayerAfterRefusal(ev);
            case "disturb_queue_wake":
                return SleepDisturbanceUtility.PlayerQueueWake(ev);
            case "disturb_wake":
                return SleepDisturbanceUtility.PlayerWake(ev);
            case "heat_allow_player":
                return HeatApproachUtility.AllowPlayer(ev);
            case "heat_push_away_player":
                return HeatApproachUtility.PushAwayPlayer(ev);
            case "restless_wake":
                return RestlessWake(ev);
            case "proposal_fetch_kojo":
                return ResolveProposalScene(ev)?.FetchProposalKojo(ev, args.Count > 1 ? args[1] : "proposalKojo") ?? false;
            case "proposal_accept":
            {
                var scene = ResolveProposalScene(ev);
                if (scene == null) return false;
                scene.AcceptProposal();
                return true;
            }
            case "proposal_has_demand":
                return ResolveProposalScene(ev)?.PendingHasDemand ?? false;
            case "proposal_force":
                return ResolveProposalScene(ev)?.TryForceProposal() ?? false;
            case "proposal_refuse":
            {
                var scene = ResolveProposalScene(ev);
                if (scene == null) return false;
                scene.RefuseProposal();
                return true;
            }
            case "bind_enter_invited_sex":
                return BindEnterInvitedSex(ev, self);
            case "bind_enter_uninvited_sex":
                return BindEnterUninvitedSex(ev, self);
            case "fetch_join_kojo":
            {
                var speaker = args.Count > 1 ? ResolveSingleTarget(ev, args[1]) : null;
                var target = args.Count > 2 ? ResolveSingleTarget(ev, args[2]) : self;
                string outKey = args.Count > 3 ? args[3] : "joinSexKojo";
                return FetchInitSexKojo(ev, speaker, target, outKey);
            }
            case "set_fallback_cooldown":
                if (self?.Relationships != null) self.Relationships.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
                return true;
            case "needs_lube_for_act":
                return NeedsLubeForAct(ev);
            case "needs_lube":
            {
                var target = args.Count > 1 ? ResolveSingleTarget(ev, args[1]) : null;
                string orificeTag = args.Count > 2 ? args[2] : "vagina";
                return NeedsLubrication(target, orificeTag);
            }
            case "apply_lube_item":
            {
                var doer = args.Count > 1 ? ResolveSingleTarget(ev, args[1]) : self;
                var receiver = args.Count > 2 ? ResolveSingleTarget(ev, args[2]) : null;
                string orificeTag = args.Count > 3 ? args[3] : "vagina";
                return ApplyLubeItem(ev, doer, receiver, orificeTag);
            }
            case "end_active_sex_for_skip":
            {
                if (self != null)
                {
                    var active = scr_System_CampaignManager.current?.FindSexJobForActor(self.RefID);
                    if (active != null && !active.IsEnded)
                    {
                        active.suppressEndEvent = true;
                        active.suppressEndSummary = true;
                        active.EndJob();
                    }
                }
                return true;
            }
            case "queue_sleep_end":
            {
                var handler = scr_UpdateHandler.current?.EventHandler;
                if (handler == null || self == null) return false;
                var tail = new EventInstance(self, "SleepSexEndTail", "start", immediateInit: false);
                foreach (var key in new[] { "awake_player", "picked", "doer" })
                    if (ev.Targets.TryGetValue(key, out var list) && list != null)
                        tail.Targets[key] = new List<Character_Trainable>(list);
                foreach (var key in new[] { "sex_completed", "sex_receiver_climaxed", "skip_return_mode", "sex_passive" })
                    if (ev.AppendStrings.TryGetValue(key, out var vals) && vals != null)
                        tail.AppendStrings[key] = new List<string>(vals);
                tail.LoadNext("SleepSexEndTail", "start");
                if (!tail.isValid) return false;
                if (!handler.StartEvent(tail, false)) return false;
                ev.TransferCompletionTo(tail);
                return true;
            }
            default:
                Debug.LogWarning($"SleepSexUtility: unknown op '{op}'");
                return false;
        }
    }

    /// <summary> the scene an NPC proposal question (OnNPCSexProposal) is about: appendStrings proposal_scene (Job_Sex_Group.StartProposalQuestion) </summary>
    static Job_Sex_Group ResolveProposalScene(EventInstance ev)
    {
        if (ev == null || !ev.AppendStrings.TryGetValue("proposal_scene", out var vals) || vals == null || vals.Count == 0) return null;
        if (!int.TryParse(vals[0], out int refID)) return null;
        return scr_System_CampaignManager.current?.FindJobInstanceByID(refID, false) as Job_Sex_Group;
    }

    static int ScopeOf(Character_Trainable c)
    {
        if (c == null) return -1;
        return c.FurnitureLocation is Job_Furniture jf && jf.IsDivider ? jf.RefID : -1;
    }

    static bool HasAwakeThirdPartyInScope(Room_Instance room, int scopeRef, Character_Trainable excludeA, Character_Trainable excludeB = null)
    {
        if (room == null) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;
        var refs = room.RoomCharaRefs;
        for (int i = 0; i < refs.Count; i++)
        {
            var other = campaign.FindInstanceByID(refs[i]);
            if (other == null || other == excludeA || other == excludeB) continue;
            if (other.Stats != null && other.Stats.isConsciousnessUnconscious) continue;
            if (ScopeOf(other) == scopeRef) return true;
        }
        return false;
    }

    public static bool RoomHasPrivacyFurniture(Room_Instance room)
    {
        if (room == null) return false;
        int fCount = room.FurnitureCount;
        for (int k = 0; k < fCount; k++)
        {
            var fb = room.GetFurniture(k)?.FurnitureBase;
            if (fb?.Tags != null && fb.Tags.Contains(RequestLeaveUtility.AllowPrivacyFurnitureTag)) return true;
        }
        return false;
    }

    static int ParseBedJobRef(EventInstance ev)
    {
        if (ev?.AppendStrings != null && ev.AppendStrings.TryGetValue("sleepBedJobRef", out var list) && list != null && list.Count > 0)
            if (int.TryParse(list[0], out int id)) return id;
        return -1;
    }

    static void InvokeCallback(EventInstance ev, string key)
    {
        if (ev?.FunctionCalls == null || !ev.FunctionCalls.TryGetValue(key, out var list) || list == null) return;
        for (int i = 0; i < list.Count; i++) list[i]?.Invoke();
    }

    static Character_Trainable ResolveSingleTarget(EventInstance ev, string key)
    {
        if (ev == null || string.IsNullOrEmpty(key)) return null;
        if (key == "self") return ev.Self;
        if (ev.Targets.TryGetValue(key, out var list) && list != null && list.Count > 0) return list[0];
        return null;
    }

    static Morality GetMorality(Character_Trainable actor)
    {
        switch (actor.Stats?.GetTraitByGroupID("trait_Morality")?.ID)
        {
            case "trait_Morality_instinct": return Morality.Instinct;
            case "trait_Morality_low": return Morality.Low;
            case "trait_Morality_high": return Morality.High;
            case "trait_Morality_medium": return Morality.Medium;
            default: return actor.Race?.RaceType.Contains("animal") == true ? Morality.Instinct : Morality.Medium;
        }
    }

    /// <summary> anyone below High morality goes for a sleeper it is attracted to (user 2026-12-09) - a sleeper's roll always accepts, so this is the only gate </summary>
    static bool CanTargetSleeper(Character_Trainable actor, Character_Trainable target, Morality morality)
    {
        return morality != Morality.High && target != null && target != actor && !target.IsDormant
            && target.Stats?.isSleeping == true && Character_Relationship.IsSexuallyAttractedTo(actor, target)
            && HasAssaultDesire(actor, target, morality);
    }

    static float GetDesire(Character_Trainable actor, Character_Trainable target) =>
        actor.Relationships?.PeekRelationshipWith(target)?.Desire ?? 0f;

    /// <summary>
    /// a human assaults (a sleeper, or by force) only someone it desires enough for its morality (user 2026-12-10): Desire
    /// above 200 High, 100 Medium, 30 Low; Instinct - and any animal - by attraction alone
    /// </summary>
    static bool HasAssaultDesire(Character_Trainable actor, Character_Trainable target, Morality morality)
    {
        if (actor.Race != null && actor.Race.RaceType.Contains("animal")) return true;
        float min;
        switch (morality)
        {
            case Morality.High: min = AssaultMinDesire_High; break;
            case Morality.Medium: min = AssaultMinDesire_Medium; break;
            case Morality.Low: min = AssaultMinDesire_Low; break;
            default: return true;
        }
        return GetDesire(actor, target) > min;
    }
    const float AssaultMinDesire_High = 200f;
    const float AssaultMinDesire_Medium = 100f;
    const float AssaultMinDesire_Low = 30f;

    // ---------------- behavior-node sleep sex (Docs/SleepSex/Plan_SleepSexBehaviorNodes.md) ---------------- //

    const string COM_InitiateSex = "com_interaction_initiateSex";

    /// <summary>
    /// Plan §5.2: horny at sleep time, awake, not in the fallback cooldown. The player never runs a node; safe mode none.
    /// </summary>
    public const float SleepSexMinStaminaPercent = 0.5f;
    public const float SleepSexMinEnergyPercent = 0.5f;

    /// <summary>
    /// Body condition for starting any sleep sex (engage, invite, masturbate - user 2026-12-09): ST and EN at least half.
    /// Keeps a character just worn out by a scene from heading straight for another. The place to add further conditions.
    /// Seeking a partner also needs IsHighRestingLust (TryEngageForSleepSex, the spot invitation); masturbating doesn't.
    /// </summary>
    public static bool MeetsSleepSexCondition(Character_Trainable c)
    {
        if (c?.Stats == null) return false;
        if (c.Stats.Stamina != null && c.Stats.Stamina.ValuePercentile < SleepSexMinStaminaPercent) return false;
        if (c.Stats.Energy != null && c.Stats.Energy.ValuePercentile < SleepSexMinEnergyPercent) return false;
        return true;
    }

    public static bool PassesSleepSexGate(Character_Trainable c)
    {
        var campaign = scr_System_CampaignManager.current;
        if (c?.Stats == null || campaign == null || c == campaign.Player || scr_System_CentralControl.current.isSafeMode) return false;
        if (!c.shouldSleep || !c.IsHighLust || c.Stats.isConsciousnessUnconscious) return false;
        if (!MeetsSleepSexCondition(c)) return false;
        var rel = c.Relationships;
        if (rel == null) return true;
        bool retry = rel.BehaviorInCooldown(Cooldown_RestlessRetry);
        if (!rel.BehaviorInCooldown(Cooldown_SleepFallback))
        {
            // no bedtime cooldown held it back (e.g. ST/EN too low at bedtime): this pass is the restless wake's one try -
            // used up too, or the cooldown its engagement sets lets the retry below run it a second time
            if (retry) rel.BehaviorCooldown(Cooldown_RestlessUsed, RestlessCooldownHours, 0);
            return true;
        }
        // D3: woken restless (QueueRestlessWake), one retry past the bedtime fallback cooldown - used up here
        if (!retry || rel.BehaviorInCooldown(Cooldown_RestlessUsed)) return false;
        rel.BehaviorCooldown(Cooldown_RestlessUsed, RestlessCooldownHours, 0);
        return true;
    }

    // ---------------- restless wake-up (Plan §6) ---------------- //

    public const string Cooldown_Restless = "sleep_sex_restless_cd";
    const string Cooldown_RestlessRetry = "sleep_sex_restless_retry";
    const string Cooldown_RestlessUsed = "sleep_sex_restless_used";
    public const int RestlessMinMinutes = 60;
    public const int RestlessMaxMinutes = 120;
    public const int RestlessCooldownHours = 12;
    /// <summary> the retry window from waking restless: time to act before the fallback cooldown holds again </summary>
    const int RestlessRetryHours = 1;

    public const string EventID_Restless = "OnSleepRestless";

    /// <summary>
    /// D3 (user 2026-12-09): someone falling asleep horny (ActionPackage.SnapshotSleepTransition - an NPC whose sleep-sex
    /// node found nothing, or the player) is woken restless 60-120 min in, once a night (sleep_sex_restless_cd). Only the
    /// point is set here (Character_Trainable.RestlessWakeAt) - the sleep itself is untouched; Character_StatsManager's
    /// sleep tick reaching it calls OnRestless. Not for a sleep chosen to last until rested.
    /// </summary>
    public static void QueueRestlessWake(Character_Trainable c)
    {
        var rel = c?.Relationships;
        if (c?.Stats == null || rel == null || scr_System_CentralControl.current.isSafeMode) return;
        // animals: their sleep-sex node is off (Docs/Heat/Plan_HeatApproach.md §10) - a sex scene's signal wakes them instead
        if (c.Race != null && c.Race.RaceType.Contains("animal")) return;
        if (!c.IsHighLust || c.SleepUntilRested || rel.BehaviorInCooldown(Cooldown_Restless)) return;
        var sleeping = c.Stats.GetStatusByStringMatch(StatsUtility.Status_Sleeping);
        if (sleeping == null || sleeping.duration < 0) return;
        int delay = UnityEngine.Random.Range(RestlessMinMinutes, RestlessMaxMinutes + 1);
        if (delay >= sleeping.duration) return;
        c.RestlessWakeAt = sleeping.duration - delay;
        rel.BehaviorCooldown(Cooldown_Restless, RestlessCooldownHours, 0);
    }

    /// <summary>
    /// The restless point of c's sleep: the OnSleepRestless question - wake up and do something (an NPC's default accept) or
    /// keep sleeping. Started in the update's callback drain (the stats tick may run in the parallel pass). Nothing if c is
    /// no longer asleep or has cooled down.
    /// </summary>
    public static void OnRestless(Character_Trainable c)
    {
        var update = scr_UpdateHandler.current;
        if (c == null || update?.EventHandler == null) return;
        update.AddEventCallback(() =>
        {
            if (!c.isSleeping || !c.IsHighLust || scr_System_CentralControl.current.isSafeMode) return;
            // too worn out to act on it: keeps sleeping (the same condition the sleep-sex nodes check)
            if (!MeetsSleepSexCondition(c)) return;
            var ev = new EventInstance(c, EventID_Restless, "", immediateInit: false);
            ev.LoadNext(EventID_Restless, "restless_q");
            if (ev.isValid) update.EventHandler.StartEvent(ev, false);
        });
    }

    /// <summary>
    /// "Wake up" in OnSleepRestless: the sleep is interrupted (Character_Trainable.DisruptSleep - the rest of it becomes sleep
    /// debt, so shouldSleep keeps holding); an NPC gets its one retry past the fallback cooldown (PassesSleepSexGate) - its
    /// tree runs the sleep-sex node again, then the sleep node puts it back to bed. The player decides from here.
    /// </summary>
    static bool RestlessWake(EventInstance ev)
    {
        var c = ev?.Self;
        if (c == null || !c.isSleeping) return false;
        c.Relationships?.BehaviorCooldown(Cooldown_RestlessRetry, RestlessRetryHours, 0);
        c.DisruptSleep(ev);
        return true;
    }

    /// <summary> c is still walking to / doing the initiateSex a sleep-sex node gave it, or is in the scene it led to </summary>
    public static bool ContinuesSleepSex(Character_Trainable c)
    {
        var job = c?.CurrentJob;
        if (job == null) return false;
        if (job is Job_Sex_Group scene) return !scene.IsEnded && scene.actorRefID.Contains(c.RefID);
        return job is Job_CharaCOM && (job.hasActivePackge(c.RefID, COM_InitiateSex)
            || job.allusableCOM_Contains(COM_InitiateSex) && job.hasActivePathing(c.RefID));
    }

    /// <summary>
    /// D2 (user 2026-12-09): which rooms a sleep-sex target may be sought out in. For now every room the search reaches,
    /// another's private bedroom included - the one place to narrow it later.
    /// </summary>
    static bool AllowsSleepSexTargetRoom(Character_Trainable actor, Room_Instance room)
    {
        return room != null;
    }

    /// <summary>
    /// Whether actor's morality lets it take target by force once refused (user 2026-12-09): Instinct anyone it is attracted
    /// to, Low a sex_vulnerable target it is attracted to, Medium / High never. A sex_vulnerable actor can't overpower a target
    /// who isn't, unless that target can't move (user 2026-12-10). A human also needs Desire toward them (HasAssaultDesire).
    /// </summary>
    static bool CanForceSex(Character_Trainable actor, Character_Trainable target, Morality morality)
    {
        if (actor == null || target == null || !Character_Relationship.IsSexuallyAttractedTo(actor, target)) return false;
        if (!HasAssaultDesire(actor, target, morality)) return false;
        if (actor.HasActorTag(Tag_SexVulnerable) && !target.HasActorTag(Tag_SexVulnerable) && target.canMove) return false;
        return morality == Morality.Instinct || (morality == Morality.Low && target.HasActorTag(Tag_SexVulnerable));
    }
    const string Tag_SexVulnerable = "sex_vulnerable";

    /// <summary> CanForceSex with actor's own morality - a refused NPC proposal in the player's scene (Job_Sex_Group.TryForceProposal) </summary>
    public static bool CanForce(Character_Trainable actor, Character_Trainable target) =>
        actor != null && CanForceSex(actor, target, GetMorality(actor));

    /// <summary>
    /// Plan §5.3 steps 1-2 / §5.4: c horny without counting stimulation (Character_Trainable.IsHighRestingLust); the highest-Desire target c can reach (pathable, into stalls - GetValidCharaCOMByTag,
    /// which also refuses a target room c may not enter; confinedRooms - a prisoner's prison area, see TryFindSleepSexNode):
    /// asleep anywhere (CanTargetSleeper, nobody awake beside them - night
    /// assault), or awake in c's own room (either may be inside a divider) and either one its morality could force (CanForceSex) or -
    /// allowRequest - a WantSexWith partner (an awake partner elsewhere is the invitation's, step 3). c takes
    /// com_interaction_initiateSex on them: always a request first - the interaction job walks c there and its acceptance
    /// roll decides, a refusal then goes by morality (TryResolveRefusedSexEntry); the player instead gets their own event on
    /// c's arrival (TryHandOffToPlayer). Sets the fallback cooldown on success.
    /// </summary>
    public static bool TryEngageForSleepSex(Character_Trainable c, I_IsJobGiver locale, bool allowRequest, List<string> s, List<int> confinedRooms = null)
    {
        var campaign = scr_System_CampaignManager.current;
        if (c == null || locale == null || campaign == null) return false;
        // one night assault a night, whatever came of it (Plan_NightAssaultEvent D5) - masturbation still may
        if (c.Relationships != null && c.Relationships.BehaviorInCooldown(Cooldown_NightAssault))
        {
            if (s != null) s.Add("|sleep sex: night assault cooldown, not seeking a partner|");
            return false;
        }
        // seeking a partner takes real drive, not a scene's leftover arousal (user 2026-12-10) - masturbation still may
        if (!c.IsHighRestingLust)
        {
            if (s != null) s.Add("|sleep sex: only aroused by stimulation, not seeking a partner|");
            return false;
        }
        var morality = GetMorality(c);
        if (morality == Morality.High && !allowRequest) return false;
        confinedRooms ??= PrisonerJobRestriction.GetArea(c)?.Rooms;
        string ss = "";
        var jobs = locale.GetValidCharaCOMByTag(c, "initSex", ref ss, false, true);
        int rosterCount = jobs.Count;
        if (allowRequest) AddAwakeRoomVisitors(c, campaign, jobs);
        if (s != null && ss.Length > 0) s.Add(ss);

        Job_CharaCOM best = null;
        float bestDesire = float.MinValue;
        for (int i = 0; i < jobs.Count; i++)
        {
            var t = jobs[i].Owner;
            if (t?.Stats == null || t == c || t.IsDormant) continue;
            var room = t.CurrentRoom;
            if (!AllowsSleepSexTargetRoom(c, room) || !WithinConfinement(confinedRooms, room)) continue;
            bool valid;
            // Appended guests were already checked for sleep and consciousness.
            if (i < rosterCount && t.Stats.isSleeping)
                valid = CanTargetSleeper(c, t, morality) && !HasAwakeThirdPartyInScope(room, ScopeOf(t), c, t);
            // awake: in c's room - whatever divider either is in, the interaction job takes c out of its own / into theirs
            else if (i < rosterCount && (t.Stats.isConsciousnessUnconscious || room != c.CurrentRoom)) valid = false;
            else valid = CanForceSex(c, t, morality) || (allowRequest && c.WantSexWith(t));
            if (!valid) continue;
            float desire = GetDesire(c, t);
            if (best != null && desire <= bestDesire) continue;
            best = jobs[i];
            bestDesire = desire;
        }
        if (best == null)
        {
            if (s != null) s.Add("|sleep sex: no reachable target|");
            return false;
        }

        c.ChangeCurrentJob(best, COM_InitiateSex);
        if (c.CurrentJob != best) return false;
        c.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        if (best.Owner.Stats.isSleeping) c.Relationships?.BehaviorCooldown(Cooldown_NightAssault, NightAssaultCooldownHours, 0);
        if (s != null) s.Add($"|sleep sex: going to {best.Owner.CallName} in [{best.ParentRoom?.DisplayName}]|");
        return true;
    }

    // The locale searches its roster. A guest (including the player) can share the
    // bedroom without being on that roster. Keep roster order for equal Desire.
    static void AddAwakeRoomVisitors(Character_Trainable actor, scr_System_CampaignManager campaign, List<Job_CharaCOM> jobs)
    {
        var room = actor.CurrentRoom;
        if (room == null) return;
        var occupants = room.RoomCharaRefs;
        for (int i = 0; i < occupants.Count; i++)
        {
            if (occupants[i] == actor.RefID) continue;
            var guest = campaign.FindInstanceByID(occupants[i]);
            if (guest == null || guest.IsDormant || guest.CurrentRoom != room) continue;
            var job = guest.InteractionJob;
            if (job == null || jobs.Contains(job) || guest.Stats.isSleeping || guest.Stats.isConsciousnessUnconscious) continue;
            // Same interaction gates as GetValidCharaCOMByTag. There is no room-to-room path.
            if (FurnitureOccupancyUtility.IsInCarry(guest) || !MapUtility.CanReachToInteract(actor, guest)
                || !scr_System_CentralControl.current.CanInteractWith(actor.RefID, guest.RefID)
                || !job.HasAvailableCOMwithCOMTags("initSex")) continue;
            jobs.Add(job);
        }
    }

    public const string EventID_ApproachPlayer = "OnNPCSexApproachPlayer";

    /// <summary>
    /// Plan §5.6 (user 2026-12-09): an NPC's com_interaction_initiateSex reaching the player (Job_CharaCOM, on arrival in the
    /// player's scope) never creates the scene itself - the player's event does. Awake: a request -> question box (accept =
    /// consensual sandbox scene; refuse = the same morality rule as an NPC's refusal: CanForceSex -> forced simplified_sex,
    /// else the request ends). Asleep: accepted like any sleeper -> passive simplified_sex. False = not handed off.
    /// </summary>
    public static bool TryHandOffToPlayer(Character_Trainable npc, Character_Trainable player)
    {
        var campaign = scr_System_CampaignManager.current;
        var update = scr_UpdateHandler.current;
        if (npc?.Stats == null || player?.Stats == null || campaign == null || update?.EventHandler == null) return false;
        if (player != campaign.Player || npc == player) return false;
        // the player already in a scene (their own masturbation they invited npc to): npc joins it the normal way
        var ongoing = campaign.FindSexJobForActor(player.RefID);
        if (ongoing != null && !ongoing.IsEnded) return false;

        bool sleeping = player.Stats.isSleeping;
        if (sleeping) npc.Relationships?.BehaviorCooldown(Cooldown_NightAssault, NightAssaultCooldownHours, 0);
        var ev = new EventInstance(npc, EventID_ApproachPlayer, "", immediateInit: false);
        ev.displayOverride = true;
        ev.Targets["doer"] = new List<Character_Trainable> { npc };
        ev.Targets["picked"] = new List<Character_Trainable> { player };
        ev.Targets["partner"] = new List<Character_Trainable> { player };
        if (sleeping) PrepareForcedPlayerSex(ev, true);
        string label = sleeping ? "sleeping_intro" : "request_q";
        update.AddEventCallback(() =>
        {
            ev.LoadNext(EventID_ApproachPlayer, label);
            if (ev.isValid) update.EventHandler.StartEvent(ev, false);
        });
        return true;
    }

    public const string EventID_NightAssaultSex = "night_assault_sex";

    /// <summary>
    /// night_assault_sex (Docs/SleepSex/Plan_NightAssaultEvent.md) with the player choosing every act (RequiredPlayerChoices:
    /// no cancel, no NPC decisions); asleep or forced awake - the line style follows sex_loc_prefix
    /// </summary>
    static void PrepareForcedPlayerSex(EventInstance ev, bool sleeping)
    {
        ev.AppendStrings[RequiredPlayerChoices] = new List<string> { "true" };
        ev.AppendStrings["sex_return_event"] = new List<string> { "SleepSexEvents" };
        ev.AppendStrings["sex_return_label"] = new List<string> { "skip_sex_after" };
        ev.AppendStrings["sex_loc_prefix"] = new List<string> { sleeping ? "night_assault_sleep" : "night_assault_awake" };
        if (sleeping) ev.AppendStrings["sex_passive"] = new List<string> { "true" };
    }

    /// <summary> the player refused the NPC's request (OnNPCSexApproachPlayer): forced simplified_sex when its morality allows </summary>
    static bool TryForcePlayerAfterRefusal(EventInstance ev)
    {
        var npc = ResolveSingleTarget(ev, "doer");
        var player = ResolveSingleTarget(ev, "picked");
        // refusing a pursuer while in heat: never forced, he retries later (Docs/Heat/Plan_HeatApproach.md Q2)
        if (HeatApproachUtility.ResolvePlayerSexRefusal(npc, player)) return false;
        if (npc == null || player == null || !CanForceSex(npc, player, GetMorality(npc))) return false;
        if (npc.CurrentRoom != player.CurrentRoom || ScopeOf(npc) != ScopeOf(player)) return false;
        PrepareForcedPlayerSex(ev, false);
        // forcing at its bedtime is a night assault too (a daytime force isn't)
        if (npc.shouldSleep) npc.Relationships?.BehaviorCooldown(Cooldown_NightAssault, NightAssaultCooldownHours, 0);
        return true;
    }

    /// <summary>
    /// ActionPackage's refusal step for an NPC's sex initiation (user 2026-12-09, every NPC initiateSex): instead of the
    /// generic insist event (SendRefuseEvent), the doer's morality decides - CanForceSex -> the scene is taken by force (a
    /// rapist scene, Job_Sex_Group(rapist, nonRapist)); otherwise the request simply failed. True = handled here (no
    /// SendRefuseEvent); false = not an NPC's one-on-one sex initiation. The force is mechanics, not UI: scheduled on the
    /// update's callback drain, never the caller's event collector (a silent wake-up revalidation drops that).
    /// </summary>
    /// <summary>
    /// Waking up in a scene and refusing what was being done (Character_Trainable wake-up revalidation): the same morality
    /// rule as a refused initiation (user 2026-12-09) - the first NPC of doers still in the scene who CanForceSex on woken
    /// takes it by force: the scene's roles become doer = rapist, woken = its victim (Job_Sex_Group.AddAuthoredParticipants -
    /// both are members already, nothing joins), and woken stays instead of leaving. Already its rapist's victim: stays too.
    /// Not with the player on either side. False = no one forces: woken leaves as before.
    /// </summary>
    public static bool TryForceOnWake(Job_Sex_Group scene, Character_Trainable woken, List<Character_Trainable> doers, out Character_Trainable forcer)
    {
        forcer = null;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || scene == null || scene.IsEnded || woken == null || doers == null) return false;
        if (woken == campaign.Player || !scene.actorRefID.Contains(woken.RefID)) return false;
        for (int i = 0; i < doers.Count; i++)
        {
            var doer = doers[i];
            if (doer?.Stats == null || doer == woken || doer == campaign.Player || !scene.actorRefID.Contains(doer.RefID)) continue;
            if (doer.Stats.isConsciousnessUnconscious || !CanForceSex(doer, woken, GetMorality(doer))) continue;
            if (scene.isRapist(doer) && scene.isActorGettingRaped(woken.RefID))
            {
                forcer = doer;
                return true;
            }
            try
            {
                scene.AddAuthoredParticipants(new List<int> { doer.RefID }, new List<int> { woken.RefID });
                forcer = doer;
                return true;
            }
            catch (InvalidOperationException e)
            {
                Debug.LogWarning($"SleepSexUtility.TryForceOnWake: {doer.FirstName} could not force {woken.FirstName}: {e.Message}");
            }
        }
        return false;
    }

    public enum WakeAnswer { None, Accepted, Refused, Forced, Reversed }

    /// <summary>
    /// An NPC waking up in a sex scene decides by its own morality and lust instead of re-rolling the acts done to it (user
    /// 2026-12-10). other: the initiator (scene.initiatorRef, else the first other conscious member - the player included).
    /// - Does woken want other? High: only with a sexual relationship (SexualRelationshipTypeIDs). Otherwise attracted
    ///   and lust >= 2 (full Lust: what was done to it while asleep counts).
    /// - Wants: Accepted (a willing member, acts on its own), or Reversed when its morality would force other (CanForceSex:
    ///   Low on a sex_vulnerable other, Instinct on anyone) - woken becomes the rapist and other its victim. Never on the
    ///   player: an awake player's agency is never taken, so with the player it is Accepted.
    /// - Doesn't want: other's morality decides (TryForceOnWake) - Forced, else Refused (woken leaves).
    /// Already other's victim (forced earlier): Forced, waking changes nothing. None = no one to answer: leaves quietly.
    /// </summary>
    public static WakeAnswer DecideOnWake(Job_Sex_Group scene, Character_Trainable woken, out Character_Trainable other)
    {
        other = null;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || scene == null || scene.IsEnded || woken?.Stats == null || woken == campaign.Player
            || !scene.actorRefID.Contains(woken.RefID)) return WakeAnswer.None;

        var refs = scene.actorRefID;
        var initiator = scene.initiatorRef >= 0 && refs.Contains(scene.initiatorRef) ? campaign.FindInstanceByID(scene.initiatorRef) : null;
        if (IsWakeOther(initiator, woken)) other = initiator;
        for (int i = 0; other == null && i < refs.Count; i++)
        {
            var c = campaign.FindInstanceByID(refs[i]);
            if (IsWakeOther(c, woken)) other = c;
        }
        if (other == null) return WakeAnswer.None;
        if (scene.isRapist(other) && scene.isActorGettingRaped(woken.RefID)) return WakeAnswer.Forced;

        var morality = GetMorality(woken);
        if (WantsOnWake(woken, other, morality))
        {
            if (other != campaign.Player && CanForceSex(woken, other, morality) && TryReverseOnWake(scene, woken, other))
                return WakeAnswer.Reversed;
            return WakeAnswer.Accepted;
        }
        if (TryForceOnWake(scene, woken, new List<Character_Trainable> { other }, out var forcer))
        {
            other = forcer;
            return WakeAnswer.Forced;
        }
        return WakeAnswer.Refused;
    }

    static bool IsWakeOther(Character_Trainable c, Character_Trainable woken)
    {
        return c?.Stats != null && c != woken && !c.Stats.isConsciousnessUnconscious;
    }

    static bool WantsOnWake(Character_Trainable woken, Character_Trainable other, Morality morality)
    {
        if (morality == Morality.High)
            return woken.Relationships?.PeekRelationshipWith(other)?.HasRelationshipType(Character_Trainable.SexualRelationshipTypeIDs) == true;
        return woken.IsHighLust && Character_Relationship.IsSexuallyAttractedTo(woken, other);
    }

    /// <summary> woken takes over: its rapist, other its victim (Job_Sex_Group.AddAuthoredParticipants - both are members, the
    /// rest keep their roles). False when other stays a rapist (a rapist is never demoted): woken simply takes part. </summary>
    static bool TryReverseOnWake(Job_Sex_Group scene, Character_Trainable woken, Character_Trainable other)
    {
        try
        {
            scene.AddAuthoredParticipants(new List<int> { woken.RefID }, new List<int> { other.RefID });
        }
        catch (InvalidOperationException e)
        {
            Debug.LogWarning($"SleepSexUtility.TryReverseOnWake: {woken.FirstName} could not take over from {other.FirstName}: {e.Message}");
            return false;
        }
        return scene.isActorGettingRaped(other.RefID);
    }

    public static bool TryResolveRefusedSexEntry(ActionPackage ap)
    {
        var campaign = scr_System_CampaignManager.current;
        if (ap == null || campaign == null || !ap.IsSexSceneEntry) return false;
        if (ap.doer.Count != 1 || ap.receiver.Count != 1) return false;
        var npc = ap.doer[0];
        var target = ap.receiver[0];
        if (npc == null || target == null || npc == campaign.Player || target == campaign.Player || npc == target) return false;
        if (!CanForceSex(npc, target, GetMorality(npc))) return true;
        // forcing at its bedtime is a night assault (Plan_NightAssaultEvent D5), a daytime force isn't
        if (npc.shouldSleep) npc.Relationships?.BehaviorCooldown(Cooldown_NightAssault, NightAssaultCooldownHours, 0);

        scr_UpdateHandler.current?.AddEventCallback(() =>
        {
            if (npc.CurrentRoom == null || npc.CurrentRoom != target.CurrentRoom || ScopeOf(npc) != ScopeOf(target)) return;
            if (campaign.FindSexJobForActor(npc.RefID) != null) return;
            var targetScene = campaign.FindSexJobForActor(target.RefID);
            if (targetScene != null && !targetScene.IsEnded)
            {
                // target already in a scene (an inviter mid-masturbation): npc joins it as rapist with target as its
                // victim - everyone else keeps their role (AddAuthoredParticipants). Not into a scene with the player.
                if (targetScene.actorRefID.Contains(0) || targetScene.ParentRoom != npc.CurrentRoom || targetScene.ScopeRef != ScopeOf(npc)) return;
                try { targetScene.AddAuthoredParticipants(new List<int> { npc.RefID }, new List<int> { target.RefID }); }
                catch (InvalidOperationException e) { Debug.LogWarning($"SleepSexUtility: forced join failed - {e.Message}"); }
                return;
            }
            var open = campaign.FindSexJobInScope(npc.CurrentRoom, ScopeOf(npc));
            if (open != null && !open.IsEnded) return;
            var scene = new Job_Sex_Group(new List<Character_Trainable> { npc }, new List<Character_Trainable> { target }, npc.CurrentRoom);
            scene.initiatorRef = npc.RefID;
            campaign.Register(scene);
        });
        return true;
    }

    /// <summary> the player accepted the NPC's request (OnNPCSexApproachPlayer): a consensual scene, the player in control </summary>
    static bool StartPlayerRequestSex(EventInstance ev)
    {
        var campaign = scr_System_CampaignManager.current;
        var npc = ResolveSingleTarget(ev, "doer");
        var player = ResolveSingleTarget(ev, "picked");
        if (campaign == null || npc?.Stats == null || player == null || player != campaign.Player) return false;
        var room = player.CurrentRoom;
        if (room == null || npc.CurrentRoom != room || ScopeOf(npc) != ScopeOf(player)
            || npc.Stats.isConsciousnessUnconscious || player.Stats.isConsciousnessUnconscious) return false;
        var existing = campaign.FindSexJobInScope(room, ScopeOf(player));
        if (existing != null && !existing.IsEnded) return false;
        if (npc.CurrentJob is Job_Sex_Group || player.CurrentJob is Job_Sex_Group) return false;

        var scene = new Job_Sex_Group(new List<int> { npc.RefID, player.RefID }, room, true);
        scene.initiatorRef = npc.RefID;
        scene.onJobEndEventID = EventID_SleepSexEnd;
        if (campaign.Register(scene) < 0) return false;
        npc.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        return true;
    }

    public const string COM_MasturbateSpot = "com_furniture_masturbate";

    /// <summary>
    /// Plan §5.3 steps 3-4 / §5.7: c picks a masturbation spot it can reach and requests the injected com_furniture_masturbate
    /// there (Job_Furniture walks it in - into the divider when it is one - and ActionPackage_SleepSexSpot starts the scene,
    /// StartSpotScene). Tiers: its own (or an unowned) private bedroom, then a standalone privacy room (allowPrivacy
    /// furniture, gender-compatible), then a visibility-blocking divider, then - last resort - its own bed in the room it is
    /// in, when nobody conscious there can see it (HasVisibleConscious; user 2026-12-10); nearest within a tier. It follows
    /// the job search's rules (user 2026-12-10): nobody else's private room (FactionUtility.AllowsPrivateRoom), no furniture
    /// assigned to someone else, a prisoner only inside the prison area. Pathing (GetTravelMinutesToRoom) refuses a target
    /// room c may not enter; the route itself is not examined (user 2026-12-10).
    /// It does not know who is there (user 2026-12-09) - only what it sees in its own room; whoever it walks in on is the
    /// encounter's (TryJoinOnEncounter), and a spot it gave up on is avoided (Job_Furniture.AvoidSpotKey). No cooldown
    /// here - set when the scene starts, so a spot that fails sends c to the next one.
    /// confinedRooms: a prisoner's prison area as room RefIDs (its node's override passes them); null = looked up here, once.
    /// </summary>
    public static bool TryGoMasturbateForSleepSex(Character_Trainable c, I_IsJobGiver locale, List<string> s, List<int> confinedRooms = null)
    {
        var campaign = scr_System_CampaignManager.current;
        if (c?.Stats == null || campaign == null || !c.canMove) return false;
        if (c.Relationships != null && c.Relationships.BehaviorInCooldown(Cooldown_SleepMasturbate)) return false;
        var com = scr_System_Serializer.current?.MasterList?.COMs?.GetByID(COM_MasturbateSpot);
        if (com == null || !com.injectOnly || !(locale is Manageable m) || m.ManagedFloors == null) return false;

        var prisonArea = PrisonerJobRestriction.GetArea(c);
        confinedRooms ??= prisonArea?.Rooms;
        Job_Furniture best = null;
        int bestTier = int.MaxValue;
        float bestMinutes = float.MaxValue;
        var travel = new Dictionary<int, float>();
        var floors = m.ManagedFloors;
        for (int fi = 0; fi < floors.Count; fi++)
        {
            var rooms = floors[fi]?.rooms;
            if (rooms == null) continue;
            for (int ri = 0; ri < rooms.Count; ri++)
            {
                var room = rooms[ri];
                if (room == null || !WithinConfinement(confinedRooms, room) || !FactionUtility.AllowsPrivateRoom(room, c)) continue;
                if (room.GenderPreference != RoomGenderPreference.DontCare && room.IsOppositeSex(c)) continue;
                bool privateBedroom = room.isRoomPrivate;
                bool privacyRoom = !room.isRoomPrivate && RoomHasPrivacyFurniture(room);
                // the only room it can see into: its own open area with someone awake beside it is no spot
                bool ownRoom = room == c.CurrentRoom;
                bool seenTaken = ownRoom && HasAwakeThirdPartyInScope(room, -1, c);
                bool seenByAnyone = ownRoom && HasVisibleConscious(room, c);
                int fCount = room.FurnitureCount;
                for (int k = 0; k < fCount; k++)
                {
                    var jf = room.GetFurniture(k)?.JobGiver as Job_Furniture;
                    if (jf == null || !jf.AcceptsInjected(com)) continue;
                    bool stall = jf.IsDivider && jf.BlocksVisibility;
                    bool ownBed = ownRoom && jf.AssignsOwnership && jf.IsOwner(c.RefID);
                    int tier = stall ? 3 : privateBedroom ? 1 : privacyRoom ? 2 : ownBed ? 4 : 0;
                    if (tier == 0 || tier > bestTier || (!stall && seenTaken) || (tier == 4 && seenByAnyone)) continue;
                    if (c.Relationships != null && c.Relationships.BehaviorInCooldown(Job_Furniture.AvoidSpotKey(com, jf.RefID))) continue;
                    // a prisoner uses only what their prison area allows (their cell, their block's furniture)
                    if (prisonArea != null && !prisonArea.Allows(jf)) continue;
                    // assigned furniture (a bed, an owned stall) is its owners' alone
                    if (jf.AssignsOwnership && jf.HasOwners && !jf.IsOwner(c.RefID)) continue;
                    if (jf.IsReservedAgainst(c) || !jf.OccupancyAllowsSeeker(c, com)) continue;
                    if (!travel.TryGetValue(room.RefID, out float minutes))
                    {
                        minutes = ownRoom ? 0f : FactionUtility.GetTravelMinutesToRoom(c, room);
                        travel[room.RefID] = minutes;
                    }
                    if (minutes == float.MaxValue) continue;
                    if (tier == bestTier && minutes >= bestMinutes) continue;
                    best = jf;
                    bestTier = tier;
                    bestMinutes = minutes;
                }
            }
        }
        if (best == null)
        {
            if (s != null) s.Add("|sleep sex: no masturbation spot|");
            return false;
        }
        c.ChangeCurrentJob(best, com.ID);
        if (c.CurrentJob != best) return false;
        if (s != null) s.Add($"|sleep sex: heading to masturbate at {best.DisplayName} in [{best.ParentRoom?.DisplayName}]|");
        return true;
    }

    /// <summary>
    /// ActionPackage_SleepSexSpot's completion: c at its spot starts the solo scene (60 min) and invites the best awake partner
    /// who can come; sets the masturbation + fallback cooldowns. Someone conscious there who can see c (stall doors hide
    /// both ways - the search's own-bed rule, HasVisibleConscious) or a scene already in its scope (it
    /// arrived after the encounter check) -> the spot is avoided and c released for the next one.
    /// </summary>
    public static void StartSpotScene(Character_Trainable c, Job_Furniture spot, COM com)
    {
        var campaign = scr_System_CampaignManager.current;
        var room = spot?.ParentRoom;
        if (campaign == null || c?.Stats == null || room == null || c.CurrentRoom != room || c.Stats.isConsciousnessUnconscious) return;
        if (c.CurrentJob != spot || campaign.FindSexJobForActor(c.RefID) != null) return;
        int scope = ScopeOf(c);
        var open = campaign.FindSexJobInScope(room, scope);
        if ((open != null && !open.IsEnded) || HasVisibleConscious(room, c))
        {
            spot.AvoidSpot(c, com);
            c.ChangeCurrentJob(null);
            return;
        }

        Character_Trainable partner = null;
        float bestDesire = float.MinValue;
        // inviting is seeking a partner: not on a scene's leftover arousal alone (IsHighRestingLust, as engaging)
        if (c.IsHighRestingLust && c.FactionManager?.CurrentLocaleFaction is Manageable m && m.ManagedFloors != null)
        {
            var floors = m.ManagedFloors;
            for (int fi = 0; fi < floors.Count; fi++)
            {
                var rooms = floors[fi]?.rooms;
                if (rooms == null) continue;
                for (int ri = 0; ri < rooms.Count; ri++)
                {
                    var r = rooms[ri];
                    if (r == null || r == room) continue;
                    var refs = r.RoomCharaRefs;
                    for (int ci = 0; ci < refs.Count; ci++)
                    {
                        var cand = campaign.FindInstanceByID(refs[ci]);
                        if (!IsInvitable(c, cand, room)) continue;
                        float desire = GetDesire(c, cand);
                        if (partner != null && desire <= bestDesire) continue;
                        partner = cand;
                        bestDesire = desire;
                    }
                }
            }
        }

        var job = new Job_Sex_Group(new List<int> { c.RefID }, room, true);
        job.restrictDuration = MasturbationMaxMinutes;
        job.initiatorRef = c.RefID;
        job.onJobEndEventID = EventID_SleepSexEnd;
        if (campaign.Register(job) < 0) return;
        c.Relationships?.BehaviorCooldown(Cooldown_SleepMasturbate, MasturbateCooldownHours, 0);
        c.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        job.UpdateActorPackage(c, out _);
        if (partner == null) return;
        bool remote = RemoteCommunicationUtility.CanRemoteCommunicate(c)
            && RemoteCommunicationUtility.CanRemoteCommunicate(partner)
            && RemoteCommunicationUtility.HasRemoteContact(c, partner);
        DispatchInvitation(c, partner, job, remote);
    }

    /// <summary>
    /// Every NPC walking in on sex (TryHandleSexInterrupt; user 2026-12-09): it asks to join the participant it is most
    /// drawn to, by the engagement rule (WantSexWith, or one its morality could force - CanForceSex) - initiateSex on them:
    /// the acceptance roll, a refusal then by morality (TryResolveRefusedSexEntry: force its way in or give up). Only if it
    /// could stop what it is doing, has the ST/EN to join, and no player is in the scene. False = no one to join (the encounter
    /// event runs as before). A spot seeker that walked in here avoids this spot either way.
    /// </summary>
    static bool TryJoinOnEncounter(Character_Trainable witness, Job_Sex_Group scene)
    {
        var campaign = scr_System_CampaignManager.current;
        // Handle the animal's own approach before ContinuesSleepSex suppresses it.
        if (scene.actorRefID.Count == 1 && witness.Race?.RaceType.Contains("animal") == true)
        {
            var solo = campaign?.FindInstanceByID(scene.actorRefID[0]);
            if (solo != null && TryAnimalEncounter(witness, solo, scene)) return true;
            // Do not fall through to a second, generic initiation on this participant.
            return ContinuesSleepSex(witness);
        }
        // already on its way into a scene (an earlier encounter, an invitation): no event over it
        if (ContinuesSleepSex(witness)) return true;
        AvoidSeekerSpot(witness, scene.ParentRoom);
        if (campaign == null || scene.actorRefID.Contains(0) || witness.IsDormant || !witness.canAct) return false;
        if (witness.CurrentJob != null && !witness.CurrentJob.CanBeInterrupted) return false;
        if (!NPCMeetsJoinThreshold(witness)) return false;

        var morality = GetMorality(witness);
        Character_Trainable best = null;
        float bestDesire = float.MinValue;
        var refs = scene.actorRefID;
        for (int i = 0; i < refs.Count; i++)
        {
            var p = campaign.FindInstanceByID(refs[i]);
            if (p?.Stats == null || p == witness || p.InteractionJob == null) continue;
            if (!witness.WantSexWith(p) && !CanForceSex(witness, p, morality)) continue;
            float desire = GetDesire(witness, p);
            if (best != null && desire <= bestDesire) continue;
            best = p;
            bestDesire = desire;
        }
        if (best == null) return false;

        var room = witness.CurrentRoom;
        var target = best;
        // moving / re-jobbing a witness waits until the room's interrupt pass has finished
        scr_UpdateHandler.current?.AddEventCallback(() =>
        {
            if (scene.IsEnded || witness.CurrentRoom != room || !scene.actorRefID.Contains(target.RefID)) return;
            witness.ChangeCurrentJob(target.InteractionJob, COM_InitiateSex);
        });
        return true;
    }

    const string AnimalEncounter = "OnAnimalSoloEncounter";
    // Room interrupts and interaction arrivals can both fire before deferred callbacks run.
    static readonly HashSet<Job_Sex_Group> pendingAnimalEncounters = new HashSet<Job_Sex_Group>();

    internal static bool TryAnimalArrival(Character_Trainable animal, Character_Trainable target)
    {
        if (animal == scr_System_CampaignManager.current.Player || animal?.Race?.RaceType.Contains("animal") != true
            || !HeatApproachUtility.IsMasturbatingAlone(target, out var scene)
            || scene.invitedActorRef == animal.RefID) return false;
        TryAnimalEncounter(animal, target, scene);
        return true;
    }

    static bool EligibleAnimalEncounter(Character_Trainable animal, Character_Trainable target, Job_Sex_Group scene)
    {
        if (scene.IsEnded || scene.actorRefID.Count != 1 || scene.actorRefID[0] != target.RefID
            || scene.Rapist.Count != 0 || scene.invitedActorRef == animal.RefID || target == animal
            || target.Stats == null || animal.Stats == null || animal.Stats.isConsciousnessUnconscious
            || animal.IsDormant || !animal.canAct || !animal.canMove || !NPCMeetsJoinThreshold(animal)) return false;
        if (animal.CurrentJob != null && animal.CurrentJob != target.InteractionJob && !animal.CurrentJob.CanBeInterrupted) return false;
        var room = animal.CurrentRoom;
        if (room == null || scene.ParentRoom != room || target.CurrentRoom != room
            || scene.ScopeRef != ScopeOf(animal) || scene.ScopeRef != ScopeOf(target)) return false;
        var campaign = scr_System_CampaignManager.current;
        return campaign != null && !scr_System_CentralControl.current.isSafeMode
            && !HeatApproachUtility.IsRefusedBy(animal, target)
            && campaign.FindSexJobForActor(animal.RefID) == null
            && campaign.FindSexJobForActor(target.RefID) == scene
            && Character_Relationship.IsSexuallyAttractedTo(animal, target);
    }

    static bool TryAnimalEncounter(Character_Trainable animal, Character_Trainable target, Job_Sex_Group scene)
    {
        var update = scr_UpdateHandler.current;
        if (update?.EventHandler == null || !EligibleAnimalEncounter(animal, target, scene)) return false;
        if (pendingAnimalEncounters.Add(scene)) QueueAnimalEncounter(animal, target, scene, update);
        return true;
    }

    // Keep callback captures off the unsuccessful interrupt path.
    static void QueueAnimalEncounter(Character_Trainable animal, Character_Trainable target, Job_Sex_Group scene, scr_UpdateHandler update)
    {
        update.AddEventCallback(() =>
        {
            if (!EligibleAnimalEncounter(animal, target, scene))
            {
                pendingAnimalEncounters.Remove(scene);
                return;
            }

            bool player = target == scr_System_CampaignManager.current.Player;
            bool accept = !player && target.WantSexWith(animal);
            bool forced = CanForce(animal, target);
            var ev = new EventInstance(target, AnimalEncounter, "", immediateInit: false);
            ev.displayOverride = player;
            ev.Targets["doer"] = new List<Character_Trainable> { animal };
            ev.StoredOptions[AnimalEncounter] = new List<Event.EventEntry.Options>(2)
            {
                new Event.EventEntry.Options
                {
                    option = "animal_solo_accept", isDefaultAccept = accept,
                    onSelect = owner => ResolveAnimalEncounter(owner, animal, scene, true, false)
                },
                new Event.EventEntry.Options
                {
                    option = forced ? "animal_solo_fail" : "animal_solo_refuse",
                    isDefaultAccept = !player && !accept, isDefaultCancel = player && !forced,
                    onSelect = owner => ResolveAnimalEncounter(owner, animal, scene, false, forced)
                }
            };
            ev.OnCompleted(() => pendingAnimalEncounters.Remove(scene));
            ev.LoadNext(AnimalEncounter, "request");
            if (!ev.isValid || !update.EventHandler.StartEvent(ev, false)) pendingAnimalEncounters.Remove(scene);
        });
    }

    static void ResolveAnimalEncounter(EventInstance ev, Character_Trainable animal, Job_Sex_Group scene, bool accepted, bool forced)
    {
        var target = ev.Self;
        var campaign = scr_System_CampaignManager.current;
        bool player = target == campaign.Player;
        // If the scene changed while the prompt was open, don't narrate a join that never happened.
        ev.LoadNext(label: player ? "interrupted" : "done");
        if (!EligibleAnimalEncounter(animal, target, scene)) return;
        if (accepted)
        {
            if (!scene.TryJoinActors(new List<int> { animal.RefID }, out _) || !scene.actorRefID.Contains(animal.RefID)) return;
            scene.restrictDuration = AnimalJoinMaxMinutes;
            if (player)
            {
                campaign.ChangeCurrentTarget(animal.RefID);
                ev.LoadNext(label: "accepted");
            }
            return;
        }

        bool canForce = forced && CanForce(animal, target);
        if (animal.CurrentJob != null && animal.CurrentJob == target.InteractionJob) animal.ChangeCurrentJob(null);
        if (!canForce)
        {
            HeatApproachUtility.RecordRefusal(animal, target);
            if (player) ev.LoadNext(label: "refused");
            return;
        }
        if (player)
        {
            ev.Targets["picked"] = new List<Character_Trainable> { target };
            ev.Targets["partner"] = new List<Character_Trainable> { target };
            PrepareForcedPlayerSex(ev, false);
            scene.suppressEndEvent = true;
            scene.suppressEndSummary = true;
            scene.EndJob();
            ev.LoadNext(label: "forced_intro");
            return;
        }
        try
        {
            scene.AddAuthoredParticipants(new List<int> { animal.RefID }, new List<int> { target.RefID });
            if (scene.actorRefID.Contains(animal.RefID)) scene.restrictDuration = AnimalJoinMaxMinutes;
        }
        catch (InvalidOperationException e) { Debug.LogWarning($"SleepSexUtility: animal join failed - {e.Message}"); }
    }

    /// <summary>
    /// a seeker of an injected spot in this room walked in on someone: that spot is avoided (Job_Furniture.AvoidSpot) and the
    /// seeker released (after the interrupt pass), so it doesn't walk back to it - the node picks the next spot
    /// </summary>
    static void AvoidSeekerSpot(Character_Trainable c, Room_Instance room)
    {
        if (!(c?.CurrentJob is Job_Furniture spot) || spot.ParentRoom != room) return;
        var com = spot.InjectedCOMFor(c.RefID);
        if (com == null) return;
        spot.AvoidSpot(c, com);
        scr_UpdateHandler.current?.AddEventCallback(() => { if (c.CurrentJob == spot) c.ChangeCurrentJob(null); });
    }

    /// <summary> an awake WantSexWith partner who could come to room: the player always (they decide), an NPC if it can walk there </summary>
    static bool IsInvitable(Character_Trainable c, Character_Trainable cand, Room_Instance room)
    {
        if (cand?.Stats == null || cand == c || cand.IsDormant || cand.Stats.isConsciousnessUnconscious) return false;
        if (!c.WantSexWith(cand)) return false;
        return cand == scr_System_CampaignManager.current.Player || CanWalkTo(cand, room);
    }

    internal static bool IsRequiredPlayerSkip(EventInstance ev) => ev.AppendStrings.ContainsKey(RequiredPlayerChoices);

    internal static bool RequiresPlayerChoice(EventInstance ev) => (ev.CurrentEventID == "simplified_sex"
        || ev.CurrentEventID == EventID_NightAssaultSex) && IsRequiredPlayerSkip(ev);

    /// <summary>2.1: Alone in bed, private room owned only by self, no awake third party in scope.</summary>
    static bool CheckSoloPrivate(EventInstance ev, Character_Trainable self)
    {
        if (self == null || !self.IsHighLust || self.Stats.isConsciousnessUnconscious) return false;
        if (self.Relationships != null && self.Relationships.BehaviorInCooldown(Cooldown_SleepMasturbate)) return false;
        if (ev.Targets.TryGetValue("bedtime_companions", out var comps) && comps != null && comps.Count > 0) return false;
        var room = self.CurrentRoom;
        if (room == null || !room.isRoomPrivate) return false;
        var owners = room.FactionOwner?.RoomOwners(room.RefID);
        if (owners == null || owners.Count != 1 || owners[0] != self.RefID) return false;
        if (HasAwakeThirdPartyInScope(room, ScopeOf(self), self)) return false;
        return true;
    }

    /// <summary>
    /// 2.1.2: Alone in bed in a private bedroom owned by self (either shared with 1 partner who is away,
    /// or owned solely by self with an awake WantSexWith sex partner in the same locale faction).
    /// </summary>
    static bool CheckSharedPartnerAway(EventInstance ev, Character_Trainable self)
    {
        if (self == null || !self.IsHighLust || self.Stats.isConsciousnessUnconscious) return false;
        if (self.Relationships != null && self.Relationships.BehaviorInCooldown(Cooldown_SleepMasturbate)) return false;
        if (ev.Targets.TryGetValue("bedtime_companions", out var comps) && comps != null && comps.Count > 0) return false;
        var room = self.CurrentRoom;
        if (room == null || !room.isRoomPrivate) return false;
        var owners = room.FactionOwner?.RoomOwners(room.RefID);
        if (owners == null || !owners.Contains(self.RefID)) return false;

        var campaign = scr_System_CampaignManager.current;
        var locale = self.FactionManager?.CurrentLocaleFaction;
        if (campaign == null || locale == null) return false;

        var previousTarget = ResolveSingleTarget(ev, "picked");
        Character_Trainable partner = null;
        if (owners.Count == 2)
        {
            int partnerRef = owners[0] == self.RefID ? owners[1] : owners[0];
            var coOwner = campaign.FindInstanceByID(partnerRef);
            if (coOwner != null && coOwner != previousTarget && self.WantSexWith(coOwner)
                && !coOwner.IsDormant && coOwner.Stats != null && !coOwner.Stats.isConsciousnessUnconscious
                && coOwner.FactionManager?.CurrentLocaleFaction == locale)
            {
                partner = coOwner;
            }
        }
        else if (owners.Count == 1 && locale.ManagedFloors != null)
        {
            float bestDesire = float.MinValue;
            var floors = locale.ManagedFloors;
            for (int fi = 0; fi < floors.Count; fi++)
            {
                var rooms = floors[fi]?.rooms;
                if (rooms == null) continue;
                for (int ri = 0; ri < rooms.Count; ri++)
                {
                    var r = rooms[ri];
                    if (r == null || r.isRoomPrison) continue;
                    var refs = r.RoomCharaRefs;
                    for (int ci = 0; ci < refs.Count; ci++)
                    {
                        var cand = campaign.FindInstanceByID(refs[ci]);
                        if (cand == null || cand == self || cand == previousTarget || cand.IsDormant
                            || cand.Stats == null || cand.Stats.isConsciousnessUnconscious) continue;
                        if (!self.WantSexWith(cand)) continue;
                        float desire = GetDesire(self, cand);
                        if (partner == null || desire > bestDesire)
                        {
                            partner = cand;
                            bestDesire = desire;
                        }
                    }
                }
            }
        }
        else
        {
            return false;
        }

        if (partner == null) return false;
        if (HasAwakeThirdPartyInScope(room, ScopeOf(self), self, partner)) return false;

        ev.Targets["sleep_invite_target"] = new List<Character_Trainable> { partner };
        bool canRemote = RemoteCommunicationUtility.CanRemoteCommunicate(self)
            && RemoteCommunicationUtility.CanRemoteCommunicate(partner)
            && RemoteCommunicationUtility.HasRemoteContact(self, partner);
        ev.AppendStrings["sleep_invite_mode"] = new List<string> { canRemote ? "remote" : "face" };
        return true;
    }

    static bool IsUninterruptibleForInvite(Character_Trainable c)
    {
        if (c == null || c.IsDormant || c.Stats == null || c.Stats.isConsciousnessUnconscious) return true;
        if (c.Jail != null && c.Jail.ownerJob != null) return true;
        if (c.CurrentJob is Job_Sex_Group) return true;
        if (c.CurrentJob != null && c.CurrentJob.GetType().Name.Contains("Combat")) return true;
        if (c.CurrentJob != null && c.CurrentJob.GetType().Name.Contains("Medical")) return true;
        return false;
    }

    static bool CanNPCAcceptInvite(Character_Trainable invitee, Character_Trainable inviter)
    {
        if (invitee == null || inviter == null || invitee == inviter) return false;
        if (IsUninterruptibleForInvite(invitee)) return false;
        if (invitee.Stats.Stamina == null || invitee.Stats.Stamina.ValuePercentile <= JoinMinStaminaPercent) return false;
        if (invitee.Stats.Energy == null || invitee.Stats.Energy.ValuePercentile <= JoinMinEnergyPercent) return false;
        if (invitee.WantSexWith(inviter)) return true;

        var initCOM = scr_System_Serializer.current?.MasterList?.COMs?.GetByID("com_interaction_initiateSex");
        if (initCOM == null || inviter.InteractionJob == null) return false;
        var pkg = new ActionPackage_Interaction(inviter.InteractionJob, initCOM,
            new List<int> { invitee.RefID }, new List<int> { inviter.RefID }, -1);
        return pkg.Validate();
    }

    static bool CanInterruptPlayerAP(Character_Trainable player)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || player == null) return false;
        if (player.CurrentJob != null && !player.CurrentJob.CanBeInterrupted) return false;
        var pkgs = campaign.GetExistingPackages(player, true, true, true);
        if (pkgs == null || pkgs.Count == 0) return false;
        for (int i = 0; i < pkgs.Count; i++)
        {
            var p = pkgs[i];
            if (p != null && p.Duration > 0 && (p.job == null || p.job.CanBeInterrupted)) return true;
        }
        return false;
    }

    static void DispatchInvitation(Character_Trainable inviter, Character_Trainable invitee, Job_Sex_Group sexJob, bool remoteMode)
    {
        if (inviter == null || invitee == null || sexJob == null) return;
        sexJob.invitedActorRef = invitee.RefID;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return;

        if (invitee == campaign.Player)
        {
            string roomName = sexJob.ParentRoom?.DisplayName ?? "";
            string mode = remoteMode ? "remote" : "face";
            scr_UpdateHandler.current.AddEventCallback(() =>
            {
                var ev = new EventInstance(invitee, EventID_InvitePlayer, "", immediateInit: false);
                ev.displayOverride = true;
                ev.Targets["inviter"] = new List<Character_Trainable> { inviter };
                ev.AppendStrings["invite_room"] = new List<string> { roomName };
                ev.AppendStrings["invite_mode"] = new List<string> { mode };
                ev.AppendStrings["can_interrupt_ap"] = new List<string> { CanInterruptPlayerAP(invitee) ? "true" : "false" };
                ev.FunctionCalls["interruptCurrentAP"] = new List<Action>
                {
                    () =>
                    {
                        if (!CanInterruptPlayerAP(invitee)) return;
                        var pkgs = campaign.GetExistingPackages(invitee, true, true, true);
                        bool interrupted = false;
                        for (int i = 0; i < pkgs.Count; i++)
                        {
                            var p = pkgs[i];
                            if (p == null || p.Duration <= 0) continue;
                            if (p.job != null && !p.job.CanBeInterrupted) continue;
                            p.PackageRepeat = false;
                            p.DisablePackage();
                            interrupted = true;
                        }
                        if (invitee.CurrentJob != null && invitee.CurrentJob.CanBeInterrupted)
                            invitee.ChangeCurrentJob(null);
                        if (interrupted)
                            scr_UpdateHandler.current?.NotifyPlayerPackageInterrupted();
                    }
                };
                ev.LoadNext(EventID_InvitePlayer, "");
                if (ev.isValid) scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
            });
            return;
        }

        // walks there (Job_CharaCOM: the room, then into the inviter's divider) - never teleported
        if (CanNPCAcceptInvite(invitee, inviter) && inviter.InteractionJob != null && CanWalkTo(invitee, sexJob.ParentRoom))
            invitee.ChangeCurrentJob(inviter.InteractionJob, "com_interaction_initiateSex");
    }

    /// <summary>
    /// c can go to room on its own feet: able to move, inside its prison area when a prisoner (pathing alone doesn't confine
    /// them), and a path exists - pathing itself refuses a target room c may not enter (CanBeAccessedBy, membership
    /// included). Its own room counts.
    /// </summary>
    static bool CanWalkTo(Character_Trainable c, Room_Instance room)
    {
        if (c == null || room == null) return false;
        if (c.CurrentRoom == room) return true;
        if (!c.canMove || !WithinConfinement(c, room)) return false;
        return FactionUtility.GetTravelMinutesToRoom(c, room) < float.MaxValue;
    }

    /// <summary> a prisoner only goes where their prison area reaches (PrisonerJobRestriction); anyone else anywhere </summary>
    static bool WithinConfinement(Character_Trainable c, Room_Instance room)
    {
        return WithinConfinement(PrisonerJobRestriction.GetArea(c)?.Rooms, room);
    }

    /// <summary>
    /// room lies in confinedRooms (room RefIDs; null = nobody confined c). A search that checks many rooms resolves the
    /// list once - PrisonerJobRestriction.GetArea builds a new PrisonArea per call.
    /// </summary>
    static bool WithinConfinement(List<int> confinedRooms, Room_Instance room)
    {
        return room != null && (confinedRooms == null || confinedRooms.Contains(room.RefID));
    }

    /// <summary>
    /// someone conscious in room that c can see (MapUtility.CanSee - a stall's door hides both ways; user 2026-12-10).
    /// Sleepers and the unconscious don't count.
    /// </summary>
    static bool HasVisibleConscious(Room_Instance room, Character_Trainable c)
    {
        if (room == null || c == null) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;
        var refs = room.RoomCharaRefs;
        for (int i = 0; i < refs.Count; i++)
        {
            var other = campaign.FindInstanceByID(refs[i]);
            if (other == null || other == c || other.Stats == null || other.Stats.isConsciousnessUnconscious) continue;
            if (MapUtility.CanSee(c, other)) return true;
        }
        return false;
    }

    static bool StartMasturbate(EventInstance ev, Character_Trainable self, string inviteKey)
    {
        if (self == null || self.CurrentRoom == null) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;

        int scope = ScopeOf(self);
        var existing = campaign.FindSexJobInScope(self.CurrentRoom, scope);
        if (existing != null && !existing.IsEnded)
        {
            if (existing.actorRefID.Contains(self.RefID))
            {
                existing.initiatorRef = self.RefID;
                existing.returnToSleepOnEnd = true;
                existing.returnBedJobRef = ParseBedJobRef(ev);
                existing.onJobEndEventID = EventID_SleepSexEnd;
                self.Relationships?.BehaviorCooldown(Cooldown_SleepMasturbate, MasturbateCooldownHours, 0);
                InvokeCallback(ev, "divertSleepSelf");
                return true;
            }
            return false;
        }

        var job = new Job_Sex_Group(new List<int> { self.RefID }, self.CurrentRoom, true);
        job.restrictDuration = MasturbationMaxMinutes;
        job.initiatorRef = self.RefID;
        job.returnToSleepOnEnd = true;
        job.returnBedJobRef = ParseBedJobRef(ev);
        job.onJobEndEventID = EventID_SleepSexEnd;
        if (campaign.Register(job) < 0) return false;
        self.Relationships?.BehaviorCooldown(Cooldown_SleepMasturbate, MasturbateCooldownHours, 0);
        InvokeCallback(ev, "divertSleepSelf");
        job.UpdateActorPackage(self, out _);

        var invitee = ResolveSingleTarget(ev, inviteKey);
        if (invitee != null && invitee != self)
        {
            bool remoteMode = ev.AppendStrings.TryGetValue("sleep_invite_mode", out var m) && m != null && m.Count > 0 && m[0] == "remote";
            DispatchInvitation(self, invitee, job, remoteMode);
        }
        return true;
    }

    static bool StartBedtimeSex(EventInstance ev, Character_Trainable self, string partnerKey, bool isSleepSex)
    {
        var campaign = scr_System_CampaignManager.current;
        if (self == null || self.CurrentRoom == null || campaign == null || IsRequiredPlayerSkip(ev)) return false;

        var partner = ResolveSingleTarget(ev, partnerKey);
        if (partner?.Stats == null || self == partner) return false;
        if (self != campaign.Player && partner == campaign.Player && isSleepSex) return false;

        int scope = ScopeOf(self);
        var existing = campaign.FindSexJobInScope(self.CurrentRoom, scope);
        bool create = existing == null || existing.IsEnded;
        if (create) existing = new Job_Sex_Group(new List<int> { self.RefID, partner.RefID }, self.CurrentRoom, !isSleepSex);
        else if (!existing.actorRefID.Contains(self.RefID) || !existing.actorRefID.Contains(partner.RefID)) return false;

        existing.initiatorRef = self.RefID;
        existing.returnToSleepOnEnd = true;
        existing.returnBedJobRef = ParseBedJobRef(ev);
        existing.onJobEndEventID = EventID_SleepSexEnd;
        if (create && campaign.Register(existing) < 0) return false;
        self.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        if (!partner.Stats.isConsciousnessUnconscious)
            partner.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        InvokeCallback(ev, isSleepSex ? "divertSleepSelf" : self == campaign.Player ? "divertSleep" : "divertSleepPair");
        return true;
    }

    static bool WakeSleeperBadMood(EventInstance ev, string targetKey)
    {
        var target = ResolveSingleTarget(ev, targetKey);
        if (target == null) return false;
        target.DisruptSleep(ev);
        var mem = new MemInstance(
            new List<int> { ev.Self != null ? ev.Self.RefID : -1 },
            new List<string> { "sleep_disrupted" },
            "com_furniture_sleep", -1, -1, false,
            Memory_Response.Refuse, Memory_Attitude.Dislike,
            LocalizeDictionary.QueryThenParse("sleep_sex_woken_bad_mood_mem"));
        mem.AddMoodletScore(-15f, 5f, 0f);
        target.Memory?.AddEntry(mem, new List<string> { "forbidMerge" });
        return true;
    }

    static bool HandleSexEnd(EventInstance ev)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;

        var initiator = ResolveSingleTarget(ev, "sex_initiator") ?? ev.Self;
        var invited = ResolveSingleTarget(ev, "sex_invited");
        bool invitedJoined = ev.AppendStrings.TryGetValue("sex_invitedJoined", out var jList)
            && jList != null && jList.Count > 0 && jList[0] == "true";

        // No-show penalty: invited partner never joined before masturbation ended.
        if (initiator != null && invited != null && invited != initiator && !invitedJoined)
        {
            var rel = initiator.Relationships?.FindRelationshipWith(invited);
            if (rel != null) rel.ModRelationValue(RelationshipScoreType.Desire, NoShowDesirePenalty, false);
        }

        // Satisfied NPCs gain sleep-need reduction buff.
        if (ev.Targets.TryGetValue("sex_satisfied", out var satisfied) && satisfied != null)
        {
            for (int i = 0; i < satisfied.Count; i++)
            {
                var c = satisfied[i];
                if (c == null || c == campaign.Player) continue;
                c.Stats?.AddOrModStatus(Status_SleepSatisfied, 1, SleepSatisfiedDurationMinutes);
            }
        }

        // Return conscious NPC participants to sleep if needed.
        bool returnToSleep = ev.AppendStrings.TryGetValue("sex_returnToSleep", out var rList)
            && rList != null && rList.Count > 0 && rList[0] == "true";
        int returnBedRef = -1;
        if (ev.AppendStrings.TryGetValue("sex_returnBedJobRef", out var bList) && bList != null && bList.Count > 0)
            int.TryParse(bList[0], out returnBedRef);
        var returnBed = returnBedRef >= 0 ? campaign.FindJobInstanceByID(returnBedRef, false) as Job_Furniture : null;

        if (ev.Targets.TryGetValue("sex_participants", out var parts) && parts != null)
        {
            if (returnToSleep && parts.Count >= 2)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    var a = parts[i];
                    if (a == null || a.Stats == null || a.Stats.isConsciousnessUnconscious || a.Stats.isSleeping) continue;
                    for (int j = 0; j < parts.Count; j++)
                    {
                        var b = parts[j];
                        if (b == null || b == a || b.Stats == null || b.Stats.isConsciousnessUnconscious || b.Stats.isSleeping) continue;
                        a.Memory?.RecordBedtimeSexPartner(b.RefID);
                    }
                }
            }
            for (int i = 0; i < parts.Count; i++)
            {
                var c = parts[i];
                if (c == null || c == campaign.Player || c.Stats == null || c.Stats.isConsciousnessUnconscious) continue;
                c.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
                if ((returnToSleep || c.shouldSleep) && c.hasSleepNeed && !c.Stats.isSleeping)
                {
                    if (c.FurnitureLocation is Job_Furniture div && div.IsDivider)
                        FurnitureOccupancyUtility.Leave(c, OccupancyReason.LeaveCommand);
                    if (returnBed != null && returnBed.ParentRoom != null && returnBed.OccupancyAllowsSeeker(c, scr_System_Serializer.current?.MasterList?.COMs?.GetByID("com_furniture_sleep")))
                        c.ChangeCurrentJob(returnBed, "com_furniture_sleep");
                }
            }
        }
        return true;
    }

    static bool ApplySkipSexAftermath(EventInstance ev, string partnerKey)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;
        var partner = ResolveSingleTarget(ev, partnerKey);
        bool isPassive = ev.AppendStrings.TryGetValue("sex_passive", out var pList)
            && pList != null && pList.Count > 0 && pList[0] == "true";
        if (!isPassive && !IsRequiredPlayerSkip(ev) && ev.Self != null && partner != null && ev.Self != partner)
        {
            ev.Self.Memory?.RecordBedtimeSexPartner(partner.RefID);
            partner.Memory?.RecordBedtimeSexPartner(ev.Self.RefID);
        }
        if (partner != null && partner != campaign.Player)
        {
            partner.Stats?.AddOrModStatus(Status_SleepSatisfied, 1, SleepSatisfiedDurationMinutes);
            partner.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        }
        if (ev.Self != null && ev.Self != campaign.Player)
        {
            ev.Self.Stats?.AddOrModStatus(Status_SleepSatisfied, 1, SleepSatisfiedDurationMinutes);
            ev.Self.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        }
        return true;
    }


    /// <summary>
    /// Unified interrupt-pass hook (Map.UpdateRoom): when a conscious character witnesses an ongoing Job_Sex_Group
    /// (room entry, divider entry, waking up in place, time-stop resume, or NPC starting sex in the same room),
    /// launches OnEnterRoom_SleepSexInvited or OnEnterRoom_SexEncounter and returns true so normal interrupt skips it.
    /// </summary>
    public static bool TryHandleSexInterrupt(Character_Trainable witness, ActionPackage ap)
    {
        if (witness?.Stats == null || witness.Stats.isConsciousnessUnconscious) return false;
        if (ap == null || !(ap.job is Job_Sex_Group scene) || scene.IsEnded) return false;
        if (scene.actorRefID.Contains(witness.RefID)) return false;
        bool playerWitness = witness == scr_System_CampaignManager.current.Player;
        bool isInvited = scene.Rapist.Count == 0 && scene.invitedActorRef == witness.RefID;
        if (!playerWitness && isInvited) return false;
        // an NPC walking in on sex: asks to join someone it wants (force by morality on refusal) - else the event as before
        if (!playerWitness && TryJoinOnEncounter(witness, scene)) return true;

        var update = scr_UpdateHandler.current;
        var handler = update?.EventHandler;
        if (handler == null) return false;

        string eventID = isInvited ? EventID_EnterInvited : EventID_SexEncounter;
        var ev = new EventInstance(witness, eventID, "", immediateInit: false);
        ev.LoadNext(eventID, "");
        if (!ev.isValid) return false;
        if (playerWitness) return handler.StartEvent(ev, false);
        if (!handler.CanStart(ev, out _)) return false;

        // Moving a witness must wait until the room's interrupt pass has finished.
        var room = witness.CurrentRoom;
        update.AddEventCallback(() =>
        {
            if (witness.CurrentRoom == room && FindUninvitedSexSceneInRoom(witness) == scene)
                handler.StartEvent(ev, false);
        });
        return true;
    }

    static bool BindNPCWitnessLeave(EventInstance ev, Character_Trainable witness)
    {
        var scene = FindUninvitedSexSceneInRoom(witness);
        if (scene == null) return false;
        ev.Targets["requestFrom"] = CollectSceneActors(scene, witness);
        return true;
    }

    /// <summary>
    /// Finds an active consensual Job_Sex_Group in c's current room where c is the invited target and hasn't joined yet.
    /// </summary>
    public static Job_Sex_Group FindInvitedSexSceneInRoom(Character_Trainable c)
    {
        if (c == null || c.CurrentRoom == null) return null;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return null;
        var room = c.CurrentRoom;
        var refs = room.RoomCharaRefs;
        for (int i = 0; i < refs.Count; i++)
        {
            var other = campaign.FindInstanceByID(refs[i]);
            if (other == null || other == c) continue;
            if (other.CurrentJob is Job_Sex_Group scene && !scene.IsEnded
                && scene.ParentRoom == room
                && scene.Rapist.Count == 0
                && scene.invitedActorRef == c.RefID
                && !scene.actorRefID.Contains(c.RefID))
            {
                return scene;
            }
        }
        return null;
    }

    /// <summary>
    /// Finds an active Job_Sex_Group in c's current room and scope where c is not a participant and either
    /// the scene is forced (rape) or c is not the invited target (uninvited / someone else was invited).
    /// </summary>
    public static Job_Sex_Group FindUninvitedSexSceneInRoom(Character_Trainable c)
    {
        if (c == null || c.CurrentRoom == null) return null;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return null;
        var room = c.CurrentRoom;
        int scope = ScopeOf(c);
        var refs = room.RoomCharaRefs;
        for (int i = 0; i < refs.Count; i++)
        {
            var other = campaign.FindInstanceByID(refs[i]);
            if (other == null || other == c) continue;
            if (other.CurrentJob is Job_Sex_Group scene && !scene.IsEnded
                && scene.ParentRoom == room
                && scene.ScopeRef == scope
                && !scene.actorRefID.Contains(c.RefID)
                && (scene.Rapist.Count > 0 || scene.invitedActorRef != c.RefID))
            {
                return scene;
            }
        }
        return null;
    }

    static List<Character_Trainable> CollectSceneActors(Job_Sex_Group scene, Character_Trainable exclude)
    {
        var list = new List<Character_Trainable>();
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || scene == null) return list;
        for (int i = 0; i < scene.actorRefID.Count; i++)
        {
            int id = scene.actorRefID[i];
            if (exclude != null && id == exclude.RefID) continue;
            var ch = campaign.FindInstanceByID(id);
            if (ch != null && !list.Contains(ch)) list.Add(ch);
        }
        return list;
    }

    static void BindJoinSexCallbacks(EventInstance ev, Character_Trainable player, Character_Trainable partner, Job_Sex_Group scene)
    {
        var campaign = scr_System_CampaignManager.current;
        ev.Targets["sex_partner"] = new List<Character_Trainable> { partner };
        ev.Targets["sex_actors"] = CollectSceneActors(scene, player);
        ev.Targets["doer"] = new List<Character_Trainable> { player };
        ev.Targets["picked"] = new List<Character_Trainable> { partner };

        ev.FunctionCalls["joinSandbox"] = new List<Action>
        {
            () =>
            {
                if (scene.IsEnded) return;
                if (scene.ScopeRef >= 0)
                {
                    var div = campaign.FindJobInstanceByID(scene.ScopeRef, false) as Job_Furniture;
                    if (div == null || !div.IsDivider || !FurnitureOccupancyUtility.Enter(player, div, OccupancyReason.Enter)) return;
                }
                if (!scene.TryJoinActors(new List<int> { player.RefID }, out _)) return;
                if (scene.invitedActorRef == player.RefID) scene.invitedWasJoined = true;
                if (partner != null && partner.RefID != 0) campaign.ChangeCurrentTarget(partner.RefID);
            }
        };
        ev.FunctionCalls["joinAndSkip"] = new List<Action>
        {
            () =>
            {
                if (scene.IsEnded) return;
                if (scene.invitedActorRef == player.RefID) scene.invitedWasJoined = true;
                scene.suppressEndEvent = true;
                scene.EndJob();
            }
        };
        ev.FunctionCalls["interruptScene"] = new List<Action>
        {
            () =>
            {
                if (!scene.IsEnded) scene.EndJob();
            }
        };
    }

    static bool BindEnterInvitedSex(EventInstance ev, Character_Trainable self)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || self == null || self != campaign.Player) return false;
        var scene = FindInvitedSexSceneInRoom(self);
        if (scene == null) return false;

        Character_Trainable partner = null;
        if (scene.initiatorRef >= 0) partner = campaign.FindInstanceByID(scene.initiatorRef);
        if (partner == null || partner == self)
        {
            foreach (var id in scene.actorRefID)
            {
                if (id == self.RefID) continue;
                partner = campaign.FindInstanceByID(id);
                if (partner != null) break;
            }
        }
        if (partner == null || partner.Stats == null || partner.Stats.isConsciousnessUnconscious) return false;

        BindJoinSexCallbacks(ev, self, partner, scene);
        ev.AppendStrings["sex_invited_mode"] = new List<string> { scene.actorRefID.Count <= 1 ? "masturbate" : "sex" };
        return true;
    }

    static bool FetchInitSexKojo(EventInstance ev, Character_Trainable speaker, Character_Trainable target, string outKey)
    {
        if (ev == null || speaker == null || target == null || string.IsNullOrEmpty(outKey)) return false;
        if (speaker.Stats == null || speaker.Stats.isConsciousnessUnconscious) return false;
        var rel = speaker.Relationships?.FindRelationshipWith(target);
        var kol = new KojoCollector(speaker, "com_interaction_initiateSex");
        kol.LoadRel(rel);
        kol.doerRef = target.RefID;
        kol.receiverRef = speaker.RefID;
        kol.isRequestAccepted = true;
        kol.hasPermission = speaker.WantSexWith(target) || (rel != null && rel.HasPermission_Intimacy_High());
        kol = speaker.Relationships?.GetKOJOMessage_Suffix(kol, null);
        if (kol == null) return false;
        kol.ReplaceString("$self$", speaker.FirstName);
        kol.ReplaceString("$target$", target.FirstName);
        var texts = new List<string>();
        kol.DumpMessage(texts);
        if (texts.Count == 0) return false;
        ev.AppendStrings[outKey] = new List<string> { string.Join("\n", texts) };
        return true;
    }

    static bool BindEnterUninvitedSex(EventInstance ev, Character_Trainable self)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || self == null || self != campaign.Player) return false;
        var scene = FindUninvitedSexSceneInRoom(self);
        if (scene == null) return false;

        bool isRape = scene.Rapist.Count > 0;
        Character_Trainable partner = null;
        if (isRape)
        {
            // Prefer highlighting a victim for portrait/narration, falling back to first non-self actor.
            var rapists = scene.Rapist;
            foreach (var id in scene.actorRefID)
            {
                if (id == self.RefID || rapists.Contains(id)) continue;
                partner = campaign.FindInstanceByID(id);
                if (partner != null) break;
            }
        }
        if (partner == null && scene.initiatorRef >= 0) partner = campaign.FindInstanceByID(scene.initiatorRef);
        if (partner == null || partner == self)
        {
            foreach (var id in scene.actorRefID)
            {
                if (id == self.RefID) continue;
                partner = campaign.FindInstanceByID(id);
                if (partner != null) break;
            }
        }
        if (partner == null) return false;

        BindJoinSexCallbacks(ev, self, partner, scene);
        string mode = isRape ? "rape" : (scene.actorRefID.Count <= 1 ? "masturbate" : "sex");
        ev.AppendStrings["sex_encounter_mode"] = new List<string> { mode };
        return true;
    }

    /// <summary>
    /// Called by ActionPackage when a player executes a joinsExistingSexScene command.
    /// Offers [Join] (live sandbox), [Join and skip] (fast-forward summary), and [Cancel].
    /// </summary>
    public static bool LaunchJoinOngoingSex(Character_Trainable player, Job_Sex_Group scene)
    {
        if (player == null || scene == null || scene.IsEnded) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;

        Character_Trainable partner = null;
        if (scene.initiatorRef >= 0) partner = campaign.FindInstanceByID(scene.initiatorRef);
        if (partner == null || partner == player)
        {
            foreach (var id in scene.actorRefID)
            {
                if (id == player.RefID) continue;
                partner = campaign.FindInstanceByID(id);
                if (partner != null) break;
            }
        }
        if (partner == null) return false;

        var ev = new EventInstance(player, EventID_JoinOngoingSex, "", immediateInit: false);
        ev.displayOverride = true;
        BindJoinSexCallbacks(ev, player, partner, scene);

        ev.LoadNext(EventID_JoinOngoingSex, "");
        if (!ev.isValid) return false;
        return scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
    }

    /// <summary>NPC join threshold check: ST > 50% and EN > 50%.</summary>
    public static bool NPCMeetsJoinThreshold(Character_Trainable npc)
    {
        if (npc == null || npc.Stats == null) return false;
        if (npc.Stats.Stamina != null && npc.Stats.Stamina.ValuePercentile <= JoinMinStaminaPercent) return false;
        if (npc.Stats.Energy != null && npc.Stats.Energy.ValuePercentile <= JoinMinEnergyPercent) return false;
        return true;
    }

    /// <summary>True when target has organs matching orificeTag that are not sufficiently lubricated (and not liquid-sealed).</summary>
    public static bool NeedsLubrication(Character_Trainable target, string orificeTag)
    {
        if (target?.Body == null || string.IsNullOrEmpty(orificeTag)) return false;
        var organs = target.Body.GetInternalsWithTags(new List<string> { orificeTag });
        if (organs == null || organs.Count < 1) return false;
        return !organs.TrueForAll(x => x.IsSufficientlyLubricated || x.IsLiquidSealed);
    }

    /// <summary>
    /// The night-assault lube gate (Docs/SleepSex/Plan_NightAssaultEvent.md §5.4): the act the player picked - AppendStrings
    /// assault_act_com (command), assault_act_doer / assault_act_receiver (target keys) - would penetrate an orifice not
    /// lubricated enough (ActionPackage.CollectLubricationPreview: DC modifier below 0, the penetrator's surface liquid
    /// counted, as the pair DC roll counts it). False when it penetrates nothing or can't be built.
    /// </summary>
    static bool NeedsLubeForAct(EventInstance ev)
    {
        if (ev?.AppendStrings == null) return false;
        string comID = FirstAppend(ev, "assault_act_com");
        var doer = ResolveSingleTarget(ev, FirstAppend(ev, "assault_act_doer"));
        var receiver = ResolveSingleTarget(ev, FirstAppend(ev, "assault_act_receiver"));
        var com = string.IsNullOrEmpty(comID) ? null : scr_System_Serializer.current?.MasterList?.COMs?.GetByID(comID);
        var job = receiver?.InteractionJob;
        if (com == null || doer == null || receiver == null || doer == receiver || job == null || job.ParentRoom == null) return false;
        var ap = com.MakePackage(job, new List<int> { doer.RefID }, new List<int> { receiver.RefID }, -1);
        if (ap == null) return false;
        ap.IgnoreStatCost = true;
        ap.AllowAutoUndress = true;
        var found = new List<(BodyInternal_Instance organ, int dc)>();
        ap.CollectLubricationPreview(found);
        for (int i = 0; i < found.Count; i++)
            if (found[i].dc < 0) return true;
        return false;
    }

    static string FirstAppend(EventInstance ev, string key)
    {
        return ev.AppendStrings.TryGetValue(key, out var vals) && vals != null && vals.Count > 0 ? vals[0] : "";
    }

    static ActionPackage FindValidLubePackage(Character_Trainable doer, Character_Trainable receiver, string orificeTag)
    {
        if (doer == null || receiver == null || string.IsNullOrEmpty(orificeTag)) return null;
        var job = receiver.InteractionJob;
        if (job == null || job.ParentRoom == null) return null;
        var coms = scr_System_Serializer.current?.index_COM?.LIST;
        if (coms == null) return null;
        var receivers = receiver == doer ? new List<int>() : new List<int> { receiver.RefID };
        for (int i = 0; i < coms.Count; i++)
        {
            var com = coms[i];
            if (!(com is COM_IngestItem ingest) || ingest.ingestBodyTag != orificeTag || !com.comTags.Contains("lubricant")) continue;
            if (com.selfOnly && receiver != doer) continue;
            var ap = com.MakePackage(job, new List<int> { doer.RefID }, receivers, doer.RefID);
            if (ap == null) continue;
            ap.IgnoreStatCost = true;
            if (ap.Validate()) return ap;
        }
        return null;
    }

    /// <summary>True when doer can apply a lubricant consumable item to receiver's orificeTag.</summary>
    public static bool HasLubeItem(Character_Trainable doer, Character_Trainable receiver, string orificeTag)
    {
        return FindValidLubePackage(doer, receiver, orificeTag) != null;
    }

    /// <summary>Applies a valid lubricant consumable item from doer to receiver's orificeTag.</summary>
    public static bool ApplyLubeItem(EventInstance ev, Character_Trainable doer, Character_Trainable receiver, string orificeTag)
    {
        var ap = FindValidLubePackage(doer, receiver, orificeTag);
        if (ap == null || receiver?.InteractionJob == null) return false;
        ap.ForceAccept = true;
        ap.RequestPermissions = true;
        ap.SourceEvent = ev;
        return receiver.InteractionJob.InjectPackageAndExecute(ap, ev?.message ?? new MessageCollect(true));
    }
}
