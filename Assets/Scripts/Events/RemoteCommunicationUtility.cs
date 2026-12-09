using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Core logic for cellphone / remote communication:
/// - Item tag check ("allow_remote_communication") on character inventories
/// - Remote contacts (Character_Relationship.hasRemoteContact): grant rules and the contact enumeration for the cellphone tab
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
    /// <summary>RelationshipType tag: setting this personal relationship grants both sides each other's remote contact.</summary>
    public const string Tag_GrantsRemoteContact = "grants_remote_contact";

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

    // ---------------- Remote contacts ---------------- //
    // Character_Relationship.hasRemoteContact is the only thing readers check. It is granted on events, never revoked:
    // - relationship created (RelationshipManager.MakeRelationshipWith) when QualifiesForRemoteContact
    // - runtime preset applied (RelationshipManager.ApplyRuntimePreset - households, experience plugs, generators)
    // - personal relationship set to a type tagged grants_remote_contact (SetPersonalRelationship / ChangePersonalRelationship)
    // - faction membership / MemberType change (Manageable.AddToFaction -> GrantFactionContacts), per PairsInFaction:
    //   built in, a manager has every member's contact and a permanent-home member is every member's contact; beyond
    //   that the faction's MapPlan.gainContact pairs its MemberTypes (undefined = none). Kept narrow on purpose: reaching
    //   a faction's members on its behalf is a separate, faction-held contact system (planned), not personal contacts
    // - saves from before the field: one pass on load (RelationshipManager.InitializeRemoteContactsFromRules)

    /// <summary>owner has target's remote contact. Never creates a relationship.</summary>
    public static bool HasRemoteContact(Character_Trainable owner, Character_Trainable target)
    {
        if (owner == null || target == null || owner == target || owner.Relationships == null) return false;
        var rel = owner.Relationships.PeekRelationshipWith(target);
        return rel != null && rel.hasRemoteContact;
    }

    /// <summary>a and b get each other's remote contact (both relationships, created if missing).</summary>
    public static void GrantRemoteContact(Character_Trainable a, Character_Trainable b)
    {
        if (a == null || b == null || a == b || a.RefID < 0 || b.RefID < 0 || a.Relationships == null || b.Relationships == null) return;
        var ab = a.Relationships.FindRelationshipWith(b);
        var ba = b.Relationships.FindRelationshipWith(a);
        if (ab != null) ab.hasRemoteContact = true;
        if (ba != null) ba.hasRemoteContact = true;
    }

    /// <summary>
    /// The pair-state grant rules, checked when a relationship is created: either side's Template.initialRelationship
    /// names the other, or they share a contact faction (SharesContactFaction). Symmetric.
    /// </summary>
    public static bool QualifiesForRemoteContact(Character_Trainable a, Character_Trainable b)
    {
        if (a == null || b == null || a == b || a.Relationships == null || b.Relationships == null) return false;
        if (a.Relationships.HasOwnPreset(b) || b.Relationships.HasOwnPreset(a)) return true;
        return SharesContactFaction(a, b);
    }

    /// <summary>a and b are both members of a faction (any kind: home, temporary home, work, recreation) that pairs them (PairsInFaction).</summary>
    public static bool SharesContactFaction(Character_Trainable a, Character_Trainable b)
    {
        var factions = a?.FactionManager?.Factions;
        if (factions == null || b == null) return false;
        for (int i = 0; i < factions.Count; i++)
        {
            var f = factions[i];
            if (f != null && f.isManagedChara(a.RefID) && f.isManagedChara(b.RefID) && PairsInFaction(f, a, b)) return true;
        }
        return false;
    }

    /// <summary>
    /// Two members of faction get each other's contact: built in - either is a manager there (a manager has everyone's),
    /// or either lives there (HomeGrantsContact - a resident is everyone's contact there) - else the faction's
    /// gainContact pairs their MemberTypes (FactionGrantsContact).
    /// </summary>
    public static bool PairsInFaction(Manageable faction, Character_Trainable x, Character_Trainable y)
    {
        if (faction == null || x == null || y == null) return false;
        if (faction.isCharaManager(x) || faction.isCharaManager(y)) return true;
        if (HomeGrantsContact(faction, x) || HomeGrantsContact(faction, y)) return true;
        return FactionGrantsContact(faction, faction.GetMemberType(x), faction.GetMemberType(y));
    }

    /// <summary>
    /// c has faction as permanent home (Faction_Home) and the MemberType held there (lock override included) has
    /// homeGrantsContact - off in data for e.g. prisoners and hotel guests, whose home can be the prison / hotel itself.
    /// </summary>
    static bool HomeGrantsContact(Manageable faction, Character_Trainable c)
    {
        if (c.FactionManager?.Faction_Home != faction) return false;
        var type = faction.GetMemberType(c);
        return type == null || type.homeGrantsContact;
    }

    /// <summary>
    /// The faction's MapPlan.gainContact pairs members holding x and y: some rule has one of them in groupA and the
    /// other in groupB. No rules = membership grants no contact (kept narrow - e.g. managers <-> workers only).
    /// </summary>
    public static bool FactionGrantsContact(Manageable faction, MemberType x, MemberType y)
    {
        var rules = faction?.GainContactRules;
        if (rules == null) return false;
        for (int i = 0; i < rules.Count; i++)
            if (rules[i] != null && rules[i].Pairs(x, y)) return true;
        return false;
    }

    /// <summary>
    /// Manageable.AddToFaction (join or MemberType change): c gets the contact of every member this faction pairs them
    /// with (PairsInFaction).
    /// </summary>
    public static void GrantFactionContacts(Manageable faction, Character_Trainable c)
    {
        if (faction == null || c == null || c.RefID < 0 || c.Relationships == null) return;
        var members = faction.ManagedChara;
        for (int i = 0; i < members.Count; i++)
        {
            var other = members[i];
            if (other == null || other == c || HasRemoteContact(c, other)) continue;
            if (!PairsInFaction(faction, c, other)) continue;
            GrantRemoteContact(c, other);
        }
    }

    /// <summary>
    /// Lists caller's relationships (excluding self) that hold a remote contact, with whether each target currently
    /// allows remote communication. Intended for the cellphone contacts tab UI.
    /// </summary>
    public static List<RemoteContactEntry> GetContacts(Character_Trainable caller)
    {
        var results = new List<RemoteContactEntry>();
        if (caller == null || caller.Relationships == null || caller.Relationships.Relationships == null)
            return results;

        var seen = new HashSet<int>();
        foreach (var rel in caller.Relationships.Relationships)
        {
            if (rel == null || !rel.hasRemoteContact) continue;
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
    /// Returns false if caller lacks target's remote contact (unless bypassContactCheck), either side cannot communicate
    /// remotely (unless bypassItemCheck), or the event could not be built.
    /// </summary>
    public static bool TryStartCall(Character_Trainable caller, Character_Trainable target, bool bypassItemCheck = false, bool bypassContactCheck = false)
    {
        if (caller == null || target == null || caller == target) return false;
        if (!bypassContactCheck && !HasRemoteContact(caller, target)) return false;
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
