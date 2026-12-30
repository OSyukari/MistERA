using System.Collections.Generic;
using UnityEngine;
using QuikGraph;
using System;
using Newtonsoft.Json;
using System.Linq;

public class ActionPackage_TeleportTo : ActionPackage
{
    [JsonProperty] new protected bool toggleRepeat = false;
    [JsonIgnore] public override bool isTemporaryAP { get { return true; } }

    [JsonProperty] protected int targetRoomRef = -1;

    private Room_Instance targetRoom_cache = null;
    [JsonIgnore]
    public Room_Instance TargetRoom
    {
        get
        {
            if (targetRoom_cache == null && targetRoomRef > -1) targetRoom_cache = scr_System_CampaignManager.current.Map.GetRoomByRef(targetRoomRef);
            return targetRoom_cache;
        }
    }
    [JsonIgnore] public override int RoomKey { get { return scr_System_CampaignManager.current.Map.FindRoomByChara(this.Doer.RefID).RefID; } }
    [JsonIgnore] private int doerRef { get { return (DoerRefs != null && DoerRefs.Count > 0 ? DoerRefs[0] : -1); } }
    [JsonIgnore] private Character_Trainable doerCache = null;
    [JsonIgnore]
    public Character_Trainable Doer
    {
        get
        {
            if (doerCache == null && doerRef > -1) doerCache = scr_System_CampaignManager.current.FindInstanceByID(doerRef);
            return doerCache;
        }
    }


    public ActionPackage_TeleportTo() : base()
    {

    }
    public ActionPackage_TeleportTo(Job job, int doerRef, int targetRoomRef, int duration = 5) : base()
    {
        ReEstablishParent(job);

        this.doerRefs.Add(doerRef);

        this.targetRoomRef = targetRoomRef;

        this.duration = duration;

    }

    [JsonIgnore] public override string DisplayName { get { return LocalizeDictionary.QueryThenParse("chara_currentjob_pathing").Replace("$room$", TargetRoom.DisplayName); } }

    [JsonIgnore] public override List<int> actorRefs { get { return new List<int>() { doerRef }; } }

    protected override bool PreEvaluate()
    {
        isValid = true;

        if (doerRef < 1)
        {
            tooltip.Add("ActionPackage preEvaluation : no doer detected in package " + DisplayName);
            isValid = false;
        }

        if (job == null)
        {
            tooltip.Add("ActionPackage preEvaluation: job is null");
            isValid = false;
        }

        if (Doer != null && !FurnitureOccupancyUtility.CanLeaveDivider(Doer, out var reason))
        {
            tooltip.Add(reason);
            isValid = false;
        }

        //displayName = "";
        if (tooltip.Count > 0)
        {
            //displayName += String.Join("\n", tooltip);
            Debug.Log("actorPackage pathTo PreEvaluate: [" + String.Join("\n", tooltip) + "]");
        }

        return isValid;
    }
    //[JsonIgnore] public override string DisplayName { get { return targetCOM.DisplayName(COMVariantID); } }

    protected override ActionPackage CopyPackage()
    {
        return this;
    }

    protected override bool Evaluate()
    {
        //displayName += (displayName.Length > 0 ? "\n":"")+"Moving to " + scr_System_CampaignManager.current.Map.GetRoomByRef(targetRoomRef).DisplayName;
        return true;
    }

    /// <summary>
    /// Does not require EP, thus overwrite.
    /// </summary>
    /// <returns></returns>
    protected override bool Request(bool rebuildPackage = true, Memory_Response forceAccept = Memory_Response.None)
    {
        return isValid && Doer != null && FurnitureOccupancyUtility.CanLeaveDivider(Doer, out _);
    }

    /// <summary>
    /// move one step along the path. Does not have EvaluationPackage attached to it !!!!
    /// </summary>
    protected override void Execution(MessageCollect m = null, List<Action> eventCollector = null)
    {

        //Debug.Log("ActionPackage_PathTo Execute for ["+Doer.FirstName+"] toward ["+TargetRoom.DisplayName+"]!");
        if (scr_System_CampaignManager.current.Map.FindRoomByChara(Doer.RefID) == TargetRoom)
        {
            //
            return;
        }


        toggleRepeat = false;
        if (!FurnitureOccupancyUtility.TryLeaveDividerForTravel(Doer)) return;

        var prev = Doer.CurrentRoom;

        scr_System_CampaignManager.current.MoveCharacterTo(doerRef, targetRoomRef);

        // enter/leave lines (merged per room per minute, none for world transit rooms)
        MovementLog.Append(Doer, prev, Doer.CurrentRoom, true);

    }

    public override void DisablePackage(bool extraTick = false)
    {
        base.DisablePackage(extraTick);
    }

    /// <summary> still travelling: time left and not at the target room yet (PlayerMeetUtility) </summary>
    [JsonIgnore] public bool IsEnRoute { get { return Duration > 0 && TargetRoom != null && Doer != null && Doer.CurrentRoom != TargetRoom; } }

    /// <summary> arrives minutes later - the doer stays in its room that much longer (PlayerMeetUtility, say hello) </summary>
    public void DelayStep(int minutes)
    {
        if (duration > 0 && minutes > 0) duration += minutes;
    }
}

/// <summary>
/// Shared group-return teleport AP for a returning player expedition. Awake members join the single AP; on completion
/// it moves every applicable participant in the camp room (including unconscious teammates and carried prisoners,
/// excluding temporary and hidden actors) back to base and concludes the expedition.
/// </summary>
public class ActionPackage_ExpeditionReturn : ActionPackage_TeleportTo
{
    public ActionPackage_ExpeditionReturn() : base() { }

    public ActionPackage_ExpeditionReturn(Job_Expedition job, int firstDoerRef, int targetRoomRef, int duration = 5)
        : base(job, firstDoerRef, targetRoomRef, duration) { }

    [JsonIgnore]
    public override string DisplayName
    {
        get
        {
            string roomName = TargetRoom != null ? TargetRoom.DisplayName : "";
            return LocalizeDictionary.QueryThenParse("chara_currentjob_returning").Replace("$room$", roomName);
        }
    }

    [JsonIgnore]
    public override List<int> actorRefs { get { return new List<int>(doerRefs); } }

    [JsonIgnore]
    public override int RoomKey
    {
        get
        {
            var first = Doer;
            if (first != null)
            {
                var room = scr_System_CampaignManager.current?.Map?.FindRoomByChara(first.RefID);
                if (room != null) return room.RefID;
            }
            return job?.ParentRoom != null ? job.ParentRoom.RefID : -1;
        }
    }

    public bool JoinReturn(Character_Trainable c)
    {
        if (c == null || doerRefs.Contains(c.RefID)) return false;
        doerRefs.Add(c.RefID);
        return true;
    }

    protected override bool PreEvaluate()
    {
        isValid = doerRefs.Count > 0 && job is Job_Expedition && TargetRoom != null;
        return isValid;
    }

    protected override bool Request(bool rebuildPackage = true, Memory_Response forceAccept = Memory_Response.None)
    {
        return isValid && doerRefs.Count > 0 && TargetRoom != null;
    }

    protected override void Execution(MessageCollect m = null, List<Action> eventCollector = null)
    {
        toggleRepeat = false;
        var expJob = job as Job_Expedition;
        var party = expJob?.FactionOwner_Party;
        var targetRoom = TargetRoom;
        var campaign = scr_System_CampaignManager.current;
        if (expJob == null || party == null || targetRoom == null || campaign == null) return;

        var candidates = new List<Character_Trainable>();
        var seen = new HashSet<int>();
        if (party.Room != null)
        {
            foreach (var c in new List<Character_Trainable>(party.Room.RoomChara))
            {
                if (c != null && seen.Add(c.RefID)) candidates.Add(c);
            }
        }
        foreach (var id in new List<int>(doerRefs))
        {
            if (!seen.Add(id)) continue;
            var c = campaign.FindInstanceByID(id);
            if (c != null) candidates.Add(c);
        }

        var toMove = new List<Character_Trainable>();
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (c == null || c.isTemporaryActor) continue;
            if (party.GetMemberType(c)?.isHidden == true) continue;
            if (c.FactionManager != null && c.FactionManager.isPartyLocked && c.FactionManager.CurrentLockedParty != party) continue;
            toMove.Add(c);
        }

        string expLoc = expJob.Expedition?.Base != null ? expJob.Expedition.Base.DisplayName : "";
        for (int i = 0; i < toMove.Count; i++)
        {
            var c = toMove[i];
            if (c.CurrentJob != null && c.CurrentJob != expJob) c.ChangeCurrentJob(null);
            FurnitureOccupancyUtility.TryLeaveDividerForTravel(c);

            var prev = c.CurrentRoom;
            if (prev != targetRoom)
            {
                campaign.MoveCharacterTo(c.RefID, targetRoom.RefID);
                MovementLog.Append(c, prev, c.CurrentRoom, true);
            }

            if (!string.IsNullOrEmpty(expLoc) && c.Memory != null && !party.isPrisoner(c))
            {
                var memStr = LocalizeDictionary.QueryThenParse("exp_event_return_memory").Replace("$loc$", expLoc);
                var newMem = new MemInstance(new List<int>(), new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Neutral, memStr);
                var entry = c.Memory.AddEntry(newMem, new List<string>() { "expeditionEnd" });
                if (entry != null) entry.disableRoomName = true;
            }
        }

        for (int i = 0; i < toMove.Count; i++)
        {
            var c = toMove[i];
            c.FactionManager?.RemoveFromParty(party);
            if (c.CurrentJob == expJob) c.ChangeCurrentJob(null);
        }

        expJob.ConcludeReturningExpedition();
    }
}
