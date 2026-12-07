using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Core logic for cellphone / remote communication:
/// - Item tag check ("allow_remote_communication") on character inventories
/// - Contact enumeration for the player's relationships (for the cellphone tab)
/// - Call answer eligibility (unconscious / sleeping / time-stopped cannot pick up)
/// - Target activity classification for RemoteGreeting_* kojo dispatch
/// - Launching the RemoteCommunication event and opening Canvas_ChangeRel in remote mode
/// </summary>
public static class RemoteCommunicationUtility
{
    public const string Tag_AllowRemoteComm = "allow_remote_communication";
    public const string EventID_RemoteCall = "RemoteCommunication";
    public const string Callback_OpenRemoteDialogue = "openRemoteDialogue";
    public const string AppendKey_RemoteGreeting = "remoteGreeting";

    public const string State_SexRaped = "sex_raped";
    public const string State_SexGroup = "sex_group";
    public const string State_SexDuo = "sex_duo";
    public const string State_SexSolo = "sex_solo";
    public const string State_Traveling = "traveling";
    public const string State_Job = "job";
    public const string State_Activity = "activity";
    public const string State_Recreation = "recreation";
    public const string State_Idle = "idle";

    /// <summary>
    /// Non-null while a remote-call Canvas_ChangeRel is open. TargetScope.CurrentTarget reads this
    /// first so remote OnDialogue_Options events resolve the called character without mutating
    /// CampaignManager.CurrentTarget (the in-room target).
    /// </summary>
    public static Character_Trainable ActiveRemoteTarget { get; set; }

    public struct RemoteContactEntry
    {
        public Character_Relationship relationship;
        public Character_Trainable target;
        public bool canCall;
    }

    /// <summary>True when the character has at least one non-deleted item carrying the allow_remote_communication tag.</summary>
    public static bool HasRemoteCommItem(Character_Trainable chara)
    {
        if (chara == null || chara.Inventory == null) return false;
        return chara.Inventory.GetItemCountByTag(Tag_AllowRemoteComm) > 0;
    }

    /// <summary>
    /// True when the character can initiate or receive remote communication:
    /// either carrying an item with tag "allow_remote_communication", or having the tag
    /// built in via race/template stat keywords (addStatsKeyword) or actor tags (RaceType / body traits).
    /// </summary>
    public static bool CanRemoteCommunicate(Character_Trainable chara)
    {
        if (chara == null) return false;
        if (HasRemoteCommItem(chara)) return true;
        if (chara.hasStatKeyword(Tag_AllowRemoteComm)) return true;
        if (chara.HasActorTag(Tag_AllowRemoteComm)) return true;
        return false;
    }

    /// <summary>
    /// True when the callee is able to pick up the phone: not dormant (parked fallback worker),
    /// conscious, awake, and not time-stopped (Character_Trainable.isTimeStopped already accounts for CanActInTimeStop).
    /// </summary>
    public static bool CanAnswerCall(Character_Trainable target)
    {
        if (target == null) return false;
        if (target.IsDormant) return false;
        if (target.Stats != null && target.Stats.isConsciousnessUnconscious) return false;
        if (target.isSleeping) return false;
        if (target.isTimeStopped) return false;
        return true;
    }

    /// <summary>
    /// Lists all relationships of caller (excluding self) with whether each target currently allows remote communication.
    /// Intended for the cellphone contacts tab UI.
    /// </summary>
    public static List<RemoteContactEntry> GetContacts(Character_Trainable caller)
    {
        var results = new List<RemoteContactEntry>();
        if (caller == null || caller.Relationships == null || caller.Relationships.Relationships == null)
            return results;

        var seen = new HashSet<int>();
        foreach (var rel in caller.Relationships.Relationships)
        {
            if (rel == null) continue;
            var target = rel.Target;
            if (target == null || target == caller) continue;
            if (!seen.Add(target.RefID)) continue;

            results.Add(new RemoteContactEntry
            {
                relationship = rel,
                target = target,
                canCall = CanRemoteCommunicate(target)
            });
        }

        return results;
    }

    /// <summary>
    /// Classifies what target is currently doing for RemoteGreeting_* kojo dispatch.
    /// Priority: Having Sex (raped > group > duo > solo) > Traveling (movement AP) > Current Command (job / activity / recreation) > Idle.
    /// </summary>
    public static string GetRemoteGreetingState(Character_Trainable target)
    {
        if (target == null) return State_Idle;

        var currentJob = target.CurrentJob;

        // 1. Having sex
        if (currentJob is Job_Sex_Group sexJob && !sexJob.IsEnded)
        {
            if (sexJob.isActorGettingRaped(target.RefID)) return State_SexRaped;
            int actorCount = sexJob.actorRefID != null ? sexJob.actorRefID.Count : 0;
            if (actorCount >= 3) return State_SexGroup;
            if (actorCount == 2) return State_SexDuo;
            return State_SexSolo;
        }

        // 2. Traveling (in middle of movement AP: ActionPackage_PathTo and subclasses)
        if (currentJob != null && currentJob.hasActivePathing(target.RefID))
        {
            return State_Traveling;
        }
        if (target.InteractionJob != null && target.InteractionJob.isActive && target.InteractionJob.hasActivePathing(target.RefID))
        {
            return State_Traveling;
        }

        // 3. Current command (branch on type: job, activity, recreation)
        ActionPackage activeAP = FindActivePackageForActor(target.InteractionJob, target.RefID)
            ?? FindActivePackageForActor(currentJob, target.RefID);

        if (activeAP != null && activeAP.targetCOM != null)
        {
            var com = activeAP.targetCOM;
            if (com.isJobCOM) return State_Job;
            if (com.comTags != null && com.comTags.Contains("activity")) return State_Activity;
            if (currentJob is Job_Activity || currentJob is I_ActivityChildJob) return State_Activity;
            if (com.isRecreationCOM || (com.comTags != null && com.comTags.Contains("recreation"))) return State_Recreation;
        }
        else if (currentJob is Job_Activity || currentJob is I_ActivityChildJob)
        {
            return State_Activity;
        }

        return State_Idle;
    }

    static ActionPackage FindActivePackageForActor(Job job, int actorRef)
    {
        if (job == null) return null;
        var active = job.ActivePackages;
        if (active == null) return null;
        for (int i = 0; i < active.Count; i++)
        {
            var ap = active[i];
            if (ap == null) continue;
            if (ap.actorRefs != null && ap.actorRefs.Contains(actorRef)) return ap;
        }
        return null;
    }

    /// <summary>
    /// Initiates a phone call from caller to target by launching the RemoteCommunication event.
    /// Returns false if either side cannot communicate remotely or the event could not be built.
    /// </summary>
    public static bool TryStartCall(Character_Trainable caller, Character_Trainable target, bool bypassItemCheck = false)
    {
        if (caller == null || target == null || caller == target) return false;
        if (!bypassItemCheck && (!CanRemoteCommunicate(caller) || !CanRemoteCommunicate(target))) return false;

        var ev = new EventInstance(caller, EventID_RemoteCall, "", forbidGeneration: true);
        if (!ev.isValid)
        {
            Debug.LogError($"RemoteCommunicationUtility.TryStartCall: failed to construct event '{EventID_RemoteCall}'");
            return false;
        }

        ev.Targets["callee"] = new List<Character_Trainable> { target };
        ev.FunctionCalls[Callback_OpenRemoteDialogue] = new List<Action>
        {
            () =>
            {
                string greeting = "";
                if (ev.AppendStrings != null && ev.AppendStrings.TryGetValue(AppendKey_RemoteGreeting, out var lines) && lines != null && lines.Count > 0)
                {
                    greeting = string.Join("\n", lines);
                }
                OpenRemoteDialogueCanvas(target, greeting);
            }
        };

        var handler = scr_UpdateHandler.current?.EventHandler;
        if (handler == null) return false;

        if (!handler.StartEvent(ev, false))
        {
            Debug.LogWarning($"RemoteCommunicationUtility.TryStartCall: event '{EventID_RemoteCall}' rejected on start");
            return false;
        }

        if (!CanAnswerCall(target))
        {
            scr_System_CampaignManager.current?.ChangeCurrentViewMode(ViewMode.View_Logs);
        }

        handler.Run();
        scr_System_CampaignManager.current?.NotifyUpdate(false);
        return true;
    }

    /// <summary>
    /// Opens Canvas_ChangeRel (scr_menu_changeRel) in remote mode with the greeting line injected into greetingMSG.
    /// </summary>
    public static bool OpenRemoteDialogueCanvas(Character_Trainable target, string greetingLine)
    {
        var cm = scr_System_CampaignManager.current;
        var sm = scr_System_SceneManager.current;
        if (cm == null || sm == null || target == null) return false;

        scr_menu_changeRel prefab = cm.COMmanager != null ? cm.COMmanager.prefab_ChangeRel : null;
        if (prefab == null)
        {
            Debug.LogError("RemoteCommunicationUtility.OpenRemoteDialogueCanvas: prefab_ChangeRel not found (CampaignManager.COMmanager is null or unassigned)");
            return false;
        }

        RectTransform parentAnchor = cm.CanvasAnchor != null ? cm.CanvasAnchor.PanelAnchor_AlwaysEnable : null;
        var rect = sm.LoadCanvasIntoScene(prefab.GetComponent<RectTransform>(), parentAnchor);
        if (rect == null) return false;

        var detail = rect.GetComponent<scr_menu_changeRel>();
        if (detail == null) return false;

        detail.InitializeRemoteCall(target, cm.Player, greetingLine ?? "");
        return true;
    }
}
