using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime support for the Sleep Event Extension (Plans/SleepEventExtension.md):
/// - Privacy & partner checks for bedtime masturbation (2.1) and partner invitation (2.1.2)
/// - Starting solo masturbation / bedtime sex / sleep sex jobs with end-event hooks
/// - Handling ongoing-sex join choices ([Join], [Join and skip], [Cancel]) & NPC ST/EN threshold
/// - Post-sex no-show Desire penalty, sleep-need reduction buff, and returning to sleep
/// - Night assault (3.1.1, with private-room & 1-person bed bypass) and privacy-seeking masturbation (3.2)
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
    public const int FallbackCooldownHours = 8;
    public const int MasturbateCooldownHours = 20;
    public const int SleepSatisfiedDurationMinutes = 14 * 60;
    public const float NoShowDesirePenalty = -15f;
    public const float JoinMinStaminaPercent = 0.5f;
    public const float JoinMinEnergyPercent = 0.5f;

    // Runtime-only bypass table: charaRef -> targetBedJobRef for active 3.1.1 night assault.
    static readonly Dictionary<int, int> nightAssaultBypass = new Dictionary<int, int>();

    public static void SetNightAssaultBypass(int charaRef, int bedJobRef)
    {
        if (charaRef < 0 || bedJobRef < 0) return;
        nightAssaultBypass[charaRef] = bedJobRef;
    }

    public static bool HasNightAssaultBypass(int charaRef, int bedJobRef)
    {
        return nightAssaultBypass.TryGetValue(charaRef, out int allowed) && allowed == bedJobRef;
    }

    public static void ClearNightAssaultBypass(int charaRef)
    {
        nightAssaultBypass.Remove(charaRef);
    }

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
            case "try_night_assault":
                return TryNightAssault(ev, self);
            case "try_private_masturbate":
                return TryPrivateMasturbate(ev, self);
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
            case "clear_night_assault_bypass":
                if (self != null) ClearNightAssaultBypass(self.RefID);
                return true;
            case "set_fallback_cooldown":
                if (self?.Relationships != null) self.Relationships.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
                return true;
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

    static bool HasAnyOtherOccupantInScope(Room_Instance room, int scopeRef, Character_Trainable exclude)
    {
        if (room == null) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;
        var refs = room.RoomCharaRefs;
        for (int i = 0; i < refs.Count; i++)
        {
            var other = campaign.FindInstanceByID(refs[i]);
            if (other == null || other == exclude) continue;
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

    static bool BedroomHasNonSexOwner(Room_Instance room, Character_Trainable self)
    {
        if (room == null || self == null) return false;
        var owners = room.FactionOwner?.RoomOwners(room.RefID);
        if (owners == null || owners.Count == 0) return false;
        var campaign = scr_System_CampaignManager.current;
        for (int i = 0; i < owners.Count; i++)
        {
            if (owners[i] == self.RefID) continue;
            var owner = campaign?.FindInstanceByID(owners[i]);
            if (owner == null || !self.WantSexWith(owner)) return true;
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

        Character_Trainable partner = null;
        if (owners.Count == 2)
        {
            int partnerRef = owners[0] == self.RefID ? owners[1] : owners[0];
            var coOwner = campaign.FindInstanceByID(partnerRef);
            if (coOwner != null && self.WantSexWith(coOwner)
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
                        if (cand == null || cand == self || cand.IsDormant || cand.Stats == null || cand.Stats.isConsciousnessUnconscious) continue;
                        if (!self.WantSexWith(cand)) continue;
                        float desire = self.Relationships?.PeekRelationshipWith(cand)?.Desire ?? 0f;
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

        if (CanNPCAcceptInvite(invitee, inviter) && inviter.InteractionJob != null)
        {
            if (sexJob.ScopeRef >= 0 && campaign.FindJobInstanceByID(sexJob.ScopeRef, false) is Job_Furniture div && div.IsDivider)
            {
                if (invitee.CurrentRoom != sexJob.ParentRoom && sexJob.ParentRoom != null)
                    campaign.MoveCharacterTo(invitee, sexJob.ParentRoom);
                FurnitureOccupancyUtility.Enter(invitee, div, OccupancyReason.Enter);
            }
            invitee.ChangeCurrentJob(inviter.InteractionJob, "com_interaction_initiateSex");
        }
    }

    static bool StartMasturbate(EventInstance ev, Character_Trainable self, string inviteKey)
    {
        if (self == null || self.CurrentRoom == null) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;

        self.Relationships?.BehaviorCooldown(Cooldown_SleepMasturbate, MasturbateCooldownHours, 0);
        InvokeCallback(ev, "divertSleepSelf");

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
        var partner = ResolveSingleTarget(ev, partnerKey);
        if (self == null || partner == null || self == partner || self.CurrentRoom == null) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return false;

        self.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        if (!partner.Stats.isConsciousnessUnconscious)
            partner.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);

        ClearNightAssaultBypass(self.RefID);
        InvokeCallback(ev, isSleepSex ? "divertSleepSelf" : "divertSleep");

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
                return true;
            }
            return false;
        }

        var actors = new List<int> { self.RefID, partner.RefID };
        var job = new Job_Sex_Group(actors, self.CurrentRoom, !isSleepSex);
        job.initiatorRef = self.RefID;
        job.returnToSleepOnEnd = true;
        job.returnBedJobRef = ParseBedJobRef(ev);
        job.onJobEndEventID = EventID_SleepSexEnd;
        if (campaign.Register(job) < 0) return false;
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
        if (!isPassive && ev.Self != null && partner != null && ev.Self != partner)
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

    /// <summary>3.1.1: Night assault — find a sleeping WantSexWith partner in same locale faction and join their bed (bypassing capacity/privacy).</summary>
    static bool TryNightAssault(EventInstance ev, Character_Trainable self)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || self == null || self == campaign.Player) return false;
        if (!self.IsHighLust || self.Stats.isConsciousnessUnconscious) return false;
        if (self.Relationships != null && self.Relationships.BehaviorInCooldown(Cooldown_SleepFallback)) return false;

        var locale = self.FactionManager?.CurrentLocaleFaction;
        if (locale == null || locale.ManagedFloors == null) return false;

        Character_Trainable bestTarget = null;
        Job_Furniture bestBed = null;
        float bestDesire = float.MinValue;

        var floors = locale.ManagedFloors;
        for (int fi = 0; fi < floors.Count; fi++)
        {
            var rooms = floors[fi]?.rooms;
            if (rooms == null) continue;
            for (int ri = 0; ri < rooms.Count; ri++)
            {
                var room = rooms[ri];
                if (room == null) continue;
                var refs = room.RoomCharaRefs;
                for (int ci = 0; ci < refs.Count; ci++)
                {
                    var cand = campaign.FindInstanceByID(refs[ci]);
                    if (cand == null || cand == self) continue;
                    if (!cand.Stats.isSleeping) continue;
                    if (!self.WantSexWith(cand)) continue;
                    if (!(cand.FurnitureLocation is Job_Furniture bed) || !bed.HoldsUnconscious || bed.ParentRoom == null) continue;
                    if (HasAwakeThirdPartyInScope(room, ScopeOf(cand), self, cand)) continue;

                    float desire = self.Relationships?.PeekRelationshipWith(cand)?.Desire ?? 0f;
                    if (bestTarget == null || desire > bestDesire)
                    {
                        bestTarget = cand;
                        bestBed = bed;
                        bestDesire = desire;
                    }
                }
            }
        }

        if (bestTarget == null || bestBed == null) return false;

        self.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        InvokeCallback(ev, "divertSleepSelf");
        SetNightAssaultBypass(self.RefID, bestBed.RefID);
        self.ChangeCurrentJob(bestBed, "com_furniture_sleep");
        return true;
    }

    /// <summary>3.2: Find an unoccupied private room or privacy-offering divider in same locale faction, masturbate there, and invite an awake partner if available.</summary>
    static bool TryPrivateMasturbate(EventInstance ev, Character_Trainable self)
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || self == null || self == campaign.Player) return false;
        if (!self.IsHighLust || self.Stats.isConsciousnessUnconscious) return false;
        if (self.Relationships != null && (self.Relationships.BehaviorInCooldown(Cooldown_SleepFallback) || self.Relationships.BehaviorInCooldown(Cooldown_SleepMasturbate))) return false;

        var locale = self.FactionManager?.CurrentLocaleFaction;
        if (locale == null || locale.ManagedFloors == null)
        {
            self.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
            return false;
        }

        Room_Instance privateRoom = null;
        Room_Instance privacyFacilityRoom = null;
        Job_Furniture privateDivider = null;
        Room_Instance dividerRoom = null;
        Room_Instance sneakyRoom = null;
        Character_Trainable awakePartner = null;
        float bestPartnerDesire = float.MinValue;

        var floors = locale.ManagedFloors;
        for (int fi = 0; fi < floors.Count; fi++)
        {
            var rooms = floors[fi]?.rooms;
            if (rooms == null) continue;
            for (int ri = 0; ri < rooms.Count; ri++)
            {
                var room = rooms[ri];
                if (room == null || room.isRoomPrison) continue;

                // Also scan for an awake WantSexWith partner in the same locale faction to invite.
                var refs = room.RoomCharaRefs;
                for (int ci = 0; ci < refs.Count; ci++)
                {
                    var cand = campaign.FindInstanceByID(refs[ci]);
                    if (cand == null || cand == self || cand.IsDormant || cand.Stats.isConsciousnessUnconscious) continue;
                    if (!self.WantSexWith(cand)) continue;
                    float desire = self.Relationships?.PeekRelationshipWith(cand)?.Desire ?? 0f;
                    if (awakePartner == null || desire > bestPartnerDesire)
                    {
                        awakePartner = cand;
                        bestPartnerDesire = desire;
                    }
                }

                bool noOpenSex = campaign.FindSexJobInScope(room, -1) == null;
                bool emptyOpen = !HasAnyOtherOccupantInScope(room, -1, self);

                // Priority 1: unoccupied private bedroom not shared with a non-sex third party
                if (privateRoom == null && room.isRoomPrivate && emptyOpen
                    && !BedroomHasNonSexOwner(room, self) && noOpenSex)
                {
                    privateRoom = room;
                }

                // Priority 2: unoccupied standalone privacy room (e.g. shower/bathroom with allowPrivacy furniture)
                if (privacyFacilityRoom == null && !room.isRoomPrivate && emptyOpen
                    && RoomHasPrivacyFurniture(room)
                    && (room.GenderPreference == RoomGenderPreference.DontCare || !room.IsOppositeSex(self))
                    && noOpenSex)
                {
                    privacyFacilityRoom = room;
                }

                // Priority 3: unoccupied room divider allowing sex and blocking visibility
                if (privateDivider == null)
                {
                    int fCount = room.FurnitureCount;
                    for (int k = 0; k < fCount; k++)
                    {
                        var fiInst = room.GetFurniture(k);
                        if (!(fiInst?.JobGiver is Job_Furniture jf)) continue;
                        if (!jf.IsDivider || !jf.BlocksVisibility || !jf.AllowsSexJob) continue;
                        FurnitureOccupancyUtility.PruneStale(jf);
                        if (jf.OccupantRefs.Count > 0) continue;
                        if (campaign.FindSexJobInScope(room, jf.RefID) != null) continue;
                        privateDivider = jf;
                        dividerRoom = room;
                        break;
                    }
                }

                // Priority 4 (last resort): sneaky masturbation in a private room with only sleeping occupants
                if (room.isRoomPrivate && !HasAwakeThirdPartyInScope(room, -1, self) && noOpenSex)
                {
                    if (sneakyRoom == null || room == self.CurrentRoom)
                        sneakyRoom = room;
                }
            }
        }

        bool useDivider = privateRoom == null && privacyFacilityRoom == null && privateDivider != null;
        Room_Instance destRoom = privateRoom ?? privacyFacilityRoom ?? (useDivider ? dividerRoom : sneakyRoom);
        if (destRoom == null)
        {
            // Decision #2: no spot found -> cooldown and fall asleep normally.
            self.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
            return false;
        }

        self.Relationships?.BehaviorCooldown(Cooldown_SleepFallback, FallbackCooldownHours, 0);
        self.Relationships?.BehaviorCooldown(Cooldown_SleepMasturbate, MasturbateCooldownHours, 0);
        InvokeCallback(ev, "divertSleepSelf");

        if (self.CurrentRoom != destRoom) campaign.MoveCharacterTo(self, destRoom);
        if (useDivider)
            FurnitureOccupancyUtility.Enter(self, privateDivider, OccupancyReason.Enter);

        var job = new Job_Sex_Group(new List<int> { self.RefID }, destRoom, true);
        job.restrictDuration = MasturbationMaxMinutes;
        job.initiatorRef = self.RefID;
        job.returnToSleepOnEnd = true;
        job.returnBedJobRef = ParseBedJobRef(ev);
        job.onJobEndEventID = EventID_SleepSexEnd;
        if (campaign.Register(job) < 0) return false;
        job.UpdateActorPackage(self, out _);

        if (awakePartner != null)
        {
            bool canRemote = RemoteCommunicationUtility.CanRemoteCommunicate(self)
                && RemoteCommunicationUtility.CanRemoteCommunicate(awakePartner)
                && RemoteCommunicationUtility.HasRemoteContact(self, awakePartner);
            DispatchInvitation(self, awakePartner, job, canRemote);
        }
        return true;
    }

    /// <summary>
    /// Unified interrupt-pass hook (Map.UpdateRoom): when the conscious player witnesses an ongoing Job_Sex_Group
    /// (room entry, divider entry, waking up in place, time-stop resume, or NPC starting sex in the same room),
    /// launches OnEnterRoom_SleepSexInvited or OnEnterRoom_SexEncounter and returns true so normal interrupt skips it.
    /// </summary>
    public static bool TryHandleSexInterrupt(Character_Trainable witness, ActionPackage ap)
    {
        if (witness == null || witness.RefID != 0 || witness.Stats == null || witness.Stats.isConsciousnessUnconscious) return false;
        if (ap == null || !(ap.job is Job_Sex_Group scene) || scene.IsEnded) return false;
        if (scene.actorRefID.Contains(witness.RefID)) return false;

        var handler = scr_UpdateHandler.current?.EventHandler;
        if (handler == null) return false;

        bool isInvited = scene.Rapist.Count == 0 && scene.invitedActorRef == witness.RefID;
        string eventID = isInvited ? EventID_EnterInvited : EventID_SexEncounter;
        var ev = new EventInstance(witness, eventID, "", immediateInit: false);
        ev.LoadNext(eventID, "");
        if (!ev.isValid) return false;
        return handler.StartEvent(ev, false);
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
                if (scene.ScopeRef >= 0 && campaign.FindJobInstanceByID(scene.ScopeRef, false) is Job_Furniture div && div.IsDivider)
                    FurnitureOccupancyUtility.Enter(player, div, OccupancyReason.Enter);
                if (scene.invitedActorRef == player.RefID) scene.invitedWasJoined = true;
                scene.TryJoinActors(new List<int> { player.RefID }, out _);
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
