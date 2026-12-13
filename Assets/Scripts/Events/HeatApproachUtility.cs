using System.Collections.Generic;

/// <summary>
/// A free-roaming male animal's response to a female in heat (Docs/Heat/Plan_HeatApproach.md): TryFindHeatTargetNode_Animal
/// finds a reachable female in heat (ReproCycle.isEstrus) and escalates by her Lust - approach (face / feet), crotch, then
/// com_interaction_initiateSex. His own lust is ignored (D1). She may refuse any step: no relationship penalty, her hidden
/// lust still rises (her body is getting ready), he leaves her alone until he next completes any action (the refusal
/// blacklist - typically a 15-minute break from the rest fallback) and tries again - never forcing, so she yields as her
/// lust rises (D4, Q2). He also goes for a female masturbating alone; there the node only walks him over and witnessing
/// her triggers the same participant-owned encounter as walking in by chance.
/// </summary>
public static class HeatApproachUtility
{
    /// <summary> commands the node may pick (COM_sex_touch/com_touch_mouth.json); their refusal in heat follows ResolveRefusal </summary>
    public const string Tag_HeatApproach = "heatApproach";
    const string Tag_StepApproach = "heat_step_approach";
    const string Tag_StepCrotch = "heat_step_crotch";
    const string COM_InitiateSex = "com_interaction_initiateSex";
    const string LustHiddenID = "chara_status_lust_hidden";

    /// <summary> her Lust severity at which the next step opens: crotch from Low, initiateSex from High (IsHighLust) </summary>
    const float CrotchStepLust = 1f;
    const float SexStepLust = 2f;

    /// <summary> per target: he pursues her (set when he goes for her; marks his initiateSex as part of the pursuit) </summary>
    const string Cooldown_PursuitPrefix = "heat_pursuit_";
    const int PursuitHours = 2;
    /// <summary> hidden lust a refused initiateSex still adds to her (the touch steps use their own COM.refusedLustGain) </summary>
    const float InitSexRefusedLustGain = 2f;

    static string PursuitKey(Character_Trainable target) => Cooldown_PursuitPrefix + target.RefID;

    public static bool IsInHeat(Character_Trainable c) => c?.ReproCycle != null && c.ReproCycle.isEstrus;

    /// <summary> c is masturbating alone: a running sex scene with c as its only actor </summary>
    public static bool IsMasturbatingAlone(Character_Trainable c, out Job_Sex_Group scene)
    {
        scene = c == null ? null : scr_System_CampaignManager.current?.FindSexJobForActor(c.RefID);
        return scene != null && !scene.IsEnded && scene.actorRefID.Count == 1 && scene.actorRefID[0] == c.RefID;
    }

    // ---------------- refusal blacklist (user 2026-12-10) ---------------- //

    /// <summary>
    /// animal RefID -> RefIDs of the females who refused it. The node skips them; cleared when the animal next completes
    /// any action (NotifyActionSucceeded - ActionPackage.Execution). Animals keep no memory (no "memory" stat keyword), so
    /// this stands in for the memory refusal blacklist. Runtime only: a reload lets it try again at once.
    /// </summary>
    static readonly Dictionary<int, HashSet<int>> refusedBy = new Dictionary<int, HashSet<int>>();

    internal static bool IsRefusedBy(Character_Trainable c, Character_Trainable target)
        => refusedBy.TryGetValue(c.RefID, out var set) && set.Contains(target.RefID);

    /// <summary> ActionPackage.Execution, accepted: every actor that just completed an action forgets its refusals </summary>
    public static void NotifyActionSucceeded(List<Character_Trainable> actors)
    {
        if (actors == null || refusedBy.Count == 0) return;
        for (int i = 0; i < actors.Count; i++)
            if (actors[i] != null) refusedBy.Remove(actors[i].RefID);
    }

    /// <summary> c is pursuing target in heat (TryApproach went for her in the last PursuitHours) </summary>
    public static bool IsPursuing(Character_Trainable c, Character_Trainable target)
    {
        return c?.Relationships != null && target != null && c.Relationships.BehaviorInCooldown(PursuitKey(target));
    }

    /// <summary>
    /// The node's gate: an awake, conscious, free-moving animal (race keyword animal) with ST / EN at least half
    /// (SleepSexUtility.MeetsSleepSexCondition). Restrained animals are the caged breeder's (TryFindCagedBreederNode).
    /// </summary>
    public static bool PassesGate(Character_Trainable c)
    {
        var campaign = scr_System_CampaignManager.current;
        if (c?.Stats == null || campaign == null || c == campaign.Player || scr_System_CentralControl.current.isSafeMode) return false;
        if (c.Race == null || !c.Race.RaceType.Contains("animal")) return false;
        if (!c.canMove || c.isRestrained || c.isSleeping || c.Stats.isConsciousnessUnconscious) return false;
        return SleepSexUtility.MeetsSleepSexCondition(c);
    }

    /// <summary> c is still walking to / doing a step the node gave it, or is in the scene it led to </summary>
    public static bool ContinuesHeatApproach(Character_Trainable c)
    {
        if (SleepSexUtility.ContinuesSleepSex(c)) return true;
        if (!(c?.CurrentJob is Job_CharaCOM job) || job.Owner == null) return false;
        if (job.hasActivePackgeWithTag(c.RefID, Tag_HeatApproach)) return true;
        return job.hasActivePathing(c.RefID) && IsPursuing(c, job.Owner);
    }

    /// <summary>
    /// The nearest reachable female c is attracted to and not blacklisted by (GetValidCharaCOMByTag: pathable, room access,
    /// into stalls; confinedRooms - a prisoner's area): in heat, awake or asleep (Q3), or masturbating alone.
    /// In heat the step comes from her Lust (D2): below Low an approach command, below High a crotch command, else
    /// initiateSex. Masturbating: initiateSex only to walk him there - the participant decides on arrival.
    /// Starts the pursuit marker.
    /// </summary>
    public static bool TryApproach(Character_Trainable c, I_IsJobGiver locale, List<string> s, List<int> confinedRooms = null)
    {
        var campaign = scr_System_CampaignManager.current;
        if (c == null || locale == null || campaign == null) return false;
        confinedRooms ??= PrisonerJobRestriction.GetArea(c)?.Rooms;
        string ss = "";
        var jobs = locale.GetValidCharaCOMByTag(c, "initSex", ref ss, false, true);
        if (s != null && ss.Length > 0) s.Add(ss);

        var rel = c.Relationships;
        var here = c.CurrentRoom;
        Job_CharaCOM best = null;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < jobs.Count; i++)
        {
            var t = jobs[i].Owner;
            if (t?.Stats == null || t == c || t.IsDormant || t.Stats.Lust == null) continue;
            bool masturbating = IsMasturbatingAlone(t, out _);
            if ((!masturbating && !IsInHeat(t)) || !Character_Relationship.IsSexuallyAttractedTo(c, t)) continue;
            if (IsRefusedBy(c, t)) continue;
            var room = t.CurrentRoom;
            if (room == null || (confinedRooms != null && !confinedRooms.Contains(room.RefID))) continue;
            // nearest first: same room, then any other reachable room
            int distance = room == here ? 0 : 1;
            if (best != null && distance >= bestDistance) continue;
            best = jobs[i];
            bestDistance = distance;
        }
        if (best == null)
        {
            if (s != null) s.Add("|heat: no reachable female in heat or masturbating|");
            return false;
        }

        var target = best.Owner;
        // masturbating: only the walk - the encounter handles the response
        string comID = IsMasturbatingAlone(target, out _)
            ? (best.allusableCOM_Contains(COM_InitiateSex) ? COM_InitiateSex : null)
            : PickStep(c, best, target);
        if (comID == null)
        {
            if (s != null) s.Add($"|heat: no step command available on {target.CallName}|");
            return false;
        }
        c.ChangeCurrentJob(best, comID);
        if (c.CurrentJob != best) return false;
        rel?.BehaviorCooldown(PursuitKey(target), PursuitHours, 0);
        if (s != null) s.Add($"|heat: going to {target.CallName} ({comID}) in [{best.ParentRoom?.DisplayName}]|");
        return true;
    }

    readonly static List<COM> stepScratch = new List<COM>();

    /// <summary>
    /// The step for target's current Lust: initiateSex once high, else a random command of the step's tag that job offers.
    /// In the same room a command is checked against the pair (body tags, clothing); from elsewhere it is checked on
    /// arrival (Job_CharaCOM releases him if it fails, and the node picks again).
    /// </summary>
    static string PickStep(Character_Trainable c, Job_CharaCOM job, Character_Trainable target)
    {
        float lust = target.Stats.Lust.Severity;
        if (lust >= SexStepLust) return job.allusableCOM_Contains(COM_InitiateSex) ? COM_InitiateSex : null;
        string stepTag = lust >= CrotchStepLust ? Tag_StepCrotch : Tag_StepApproach;

        var options = stepScratch;
        options.Clear();
        var coms = job.allusableCOMs;
        for (int i = 0; i < coms.Count; i++)
            if (coms[i] != null && coms[i].comTags.Contains(stepTag)) options.Add(coms[i]);

        bool sameRoom = c.CurrentRoom != null && c.CurrentRoom == target.CurrentRoom;
        while (options.Count > 0)
        {
            var com = Utility.GetRandomElement(options);
            options.Remove(com);
            if (!sameRoom) return com.ID;
            var package = new ActionPackage_Interaction(job, com, new List<int>() { c.RefID }, new List<int>() { target.RefID }, -1);
            if (package.Validate()) return com.ID;
        }
        return null;
    }

    /// <summary>
    /// ActionPackage refused branch (not forced): a heat step (Tag_HeatApproach), or the pursuer's initiateSex, refused by a
    /// receiver in heat. Her hidden lust still rises (COM.refusedLustGain / InitSexRefusedLustGain), he blacklists her
    /// until his next completed action. True = handled: the caller skips the refusal's relationship penalty, the refuse
    /// event and forcing (TryResolveRefusedSexEntry). Solo encounters handle refusal separately.
    /// </summary>
    public static bool ResolveRefusal(ActionPackage ap)
    {
        if (ap?.targetCOM == null || ap.isForced || ap.doer.Count != 1 || ap.receiver.Count != 1) return false;
        var doer = ap.doer[0];
        var target = ap.receiver[0];
        if (doer == null || target?.Stats == null || doer == target || !IsInHeat(target)) return false;
        if (IsMasturbatingAlone(target, out _)) return false;

        float gain;
        if (ap.targetCOM.comTags.Contains(Tag_HeatApproach)) gain = ap.targetCOM.refusedLustGain;
        else if (ap.targetCOM.ID == COM_InitiateSex && IsPursuing(doer, target)) gain = InitSexRefusedLustGain;
        else return false;

        ApplyRefusal(doer, target, gain);
        return true;
    }

    /// <summary> a refusal in heat: her hidden lust still rises, he blacklists her until his next completed action </summary>
    static void ApplyRefusal(Character_Trainable doer, Character_Trainable target, float gain)
    {
        if (gain != 0 && IsInHeat(target)) target.Stats.AddOrModStatus(LustHiddenID, gain);
        RecordRefusal(doer, target);
    }

    internal static void RecordRefusal(Character_Trainable doer, Character_Trainable target)
    {
        if (!refusedBy.TryGetValue(doer.RefID, out var set))
        {
            set = new HashSet<int>();
            refusedBy[doer.RefID] = set;
        }
        set.Add(target.RefID);
    }

    /// <summary>
    /// The player in heat refused the pursuer's initiateSex (SleepSexUtility.TryForcePlayerAfterRefusal): the same as an
    /// NPC's refusal - no forcing (Q2). True = handled.
    /// </summary>
    public static bool ResolvePlayerSexRefusal(Character_Trainable npc, Character_Trainable player)
    {
        if (npc == null || player?.Stats == null || !IsInHeat(player) || !IsPursuing(npc, player)) return false;
        ApplyRefusal(npc, player, InitSexRefusedLustGain);
        return true;
    }

    // ---------------- the player as target (Plan §7) ---------------- //

    public const string EventID_ApproachPlayer = "OnNPCHeatApproachPlayer";
    const string Append_ComID = "heat_com_id";
    const string Append_ComName = "heat_com";

    /// <summary> npc RefID -> the player allowed its next heat step (consumed on its arrival, Job_CharaCOM). Runtime only. </summary>
    static readonly HashSet<int> allowedByPlayer = new HashSet<int>();

    /// <summary>
    /// A heat step (Tag_HeatApproach) reaching the awake player (Job_CharaCOM arrival): the player decides in
    /// OnNPCHeatApproachPlayer - let it happen (AllowPlayer) or push it away (PushAwayPlayer). A sleeping player, or a step
    /// the player already allowed, runs normally. True = handed to the event (Job_CharaCOM releases npc).
    /// </summary>
    public static bool TryHandOffToPlayer(Character_Trainable npc, Character_Trainable player, COM com)
    {
        var campaign = scr_System_CampaignManager.current;
        var update = scr_UpdateHandler.current;
        if (npc?.Stats == null || player?.Stats == null || com == null || campaign == null || update?.EventHandler == null) return false;
        if (player != campaign.Player || npc == player || player.Stats.isSleeping) return false;
        if (allowedByPlayer.Contains(npc.RefID)) return false;

        var ev = new EventInstance(npc, EventID_ApproachPlayer, "", immediateInit: false);
        ev.displayOverride = true;
        ev.Targets["doer"] = new List<Character_Trainable> { npc };
        ev.Targets["picked"] = new List<Character_Trainable> { player };
        ev.AppendStrings[Append_ComID] = new List<string> { com.ID };
        ev.AppendStrings[Append_ComName] = new List<string> { com.DisplayName() };
        update.AddEventCallback(() =>
        {
            ev.LoadNext(EventID_ApproachPlayer, "heat_q");
            if (ev.isValid) update.EventHandler.StartEvent(ev, false);
        });
        return true;
    }

    /// <summary>
    /// Job_CharaCOM arrival, after TryHandOffToPlayer let it through: the player allowed this step - consumed here, the
    /// caller makes its package accepted without a roll (ActionPackage.acceptOnNextRequest).
    /// </summary>
    public static bool ConsumePlayerAllowed(Character_Trainable npc) => npc != null && allowedByPlayer.Remove(npc.RefID);

    /// <summary> SleepSexAction heat_allow_player: npc comes back for the step, accepted on arrival (ConsumePlayerAllowed) </summary>
    public static bool AllowPlayer(EventInstance ev)
    {
        if (!TryResolve(ev, out var npc, out var player, out var comID)) return false;
        var job = player.InteractionJob;
        if (job == null) return false;
        allowedByPlayer.Add(npc.RefID);
        npc.ChangeCurrentJob(job, comID);
        if (npc.CurrentJob == job) return true;
        allowedByPlayer.Remove(npc.RefID);
        return false;
    }

    /// <summary> SleepSexAction heat_push_away_player: the same as an NPC's refusal (ApplyRefusal) </summary>
    public static bool PushAwayPlayer(EventInstance ev)
    {
        if (!TryResolve(ev, out var npc, out var player, out var comID)) return false;
        var com = scr_System_Serializer.current?.MasterList?.COMs?.GetByID(comID);
        ApplyRefusal(npc, player, com != null ? com.refusedLustGain : 0f);
        return true;
    }

    static bool TryResolve(EventInstance ev, out Character_Trainable npc, out Character_Trainable player, out string comID)
    {
        npc = null; player = null; comID = "";
        if (ev == null) return false;
        if (ev.Targets.TryGetValue("doer", out var doers) && doers != null && doers.Count > 0) npc = doers[0];
        if (ev.Targets.TryGetValue("picked", out var picked) && picked != null && picked.Count > 0) player = picked[0];
        if (ev.AppendStrings.TryGetValue(Append_ComID, out var ids) && ids != null && ids.Count > 0) comID = ids[0];
        return npc?.Stats != null && player?.Stats != null && comID.Length > 0;
    }
}
