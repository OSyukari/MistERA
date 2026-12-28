using System;
using System.Collections.Generic;

/// <summary>
/// P3-7 Bedroom Privacy &amp; Knocking (Data/Events/BedroomKnock.json, no trigger):
/// Intercepts the player stepping into an occupied private bedroom they do not own and have no free-entry
/// exemption for, presenting [敲门] / [悄悄推门] / [算了] and pausing the current minute's NPC phase cleanly
/// via scr_UpdateHandler.NpcPhasePending (mirroring PlayerMeetUtility).
/// </summary>
public static class BedroomPrivacyUtility
{
    public const string EventID = "BedroomKnock";
    public const string OptionsKey = "bedroomKnockOptions";
    public const string VisitAllowancePrefix = "bedroom_visit_ok_";
    public const int VisitAllowanceHours = 2;

    static readonly List<string> FriendlyPartyStayRelTypes = new List<string>()
    {
        "relationship_friend", "relationship_bff", "relationship_couple", "relationship_marriage", "relationship_fwb"
    };

    static bool _pendingPrompt = false;

    public static string VisitAllowanceKey(int visitorRefID) => VisitAllowancePrefix + visitorRefID;

    public static bool HasVisitAllowance(Character_Trainable owner, Character_Trainable visitor)
    {
        if (owner == null || visitor == null || owner.Relationships == null) return false;
        return owner.Relationships.BehaviorInCooldown(VisitAllowanceKey(visitor.RefID));
    }

    public static void GrantVisitAllowance(Character_Trainable owner, Character_Trainable visitor)
    {
        if (owner == null || visitor == null || owner.Relationships == null) return;
        owner.Relationships.BehaviorCooldown(VisitAllowanceKey(visitor.RefID), VisitAllowanceHours, 0);
    }

    /// <summary>
    /// Consumed by scr_UpdateHandler.SingleUpdate right after the player AP phase so npcPhasePending pauses
    /// the NPC half of this minute until the BedroomKnock prompt is answered.
    /// </summary>
    public static bool ConsumePendingPrompt()
    {
        if (!_pendingPrompt) return false;
        _pendingPrompt = false;
        return true;
    }

    /// <summary>
    /// Called from ActionPackage_PathTo.Execution before MoveCharacterTo when Doer.RefID == 0.
    /// Returns true if the step was intercepted and deferred to BedroomKnock.
    /// </summary>
    public static bool TryInterceptEntry(Character_Trainable player, ActionPackage_PathTo pathAP, Room_Instance nextRoom)
    {
        if (player == null || player.RefID != 0 || nextRoom == null) return false;
        if (!nextRoom.isRoomPrivate) return false;

        var cnManager = scr_System_CampaignManager.current;
        if (cnManager == null || cnManager.DebugMode) return false;
        if (scr_System_Time.current != null && scr_System_Time.current.TimeStop) return false;

        var faction = nextRoom.FactionOwner as Manageable;
        if (faction == null || !faction.HasRoomOwners(nextRoom.RefID)) return false;
        if (faction.IsRoomOwner(nextRoom.RefID, player.RefID)) return false;

        // Free entry if the player is travelling with any owner of this room (in party or carried).
        var allOwnerRefs = faction.RoomOwners(nextRoom.RefID);
        for (int i = 0; i < allOwnerRefs.Count; i++)
        {
            if (cnManager.TravelsWithPlayer(allOwnerRefs[i])) return false;
        }

        // Collect owners currently inside nextRoom.
        var presentOwners = new List<Character_Trainable>();
        var roomChara = nextRoom.RoomChara;
        if (roomChara != null)
        {
            for (int i = 0; i < roomChara.Count; i++)
            {
                var c = roomChara[i];
                if (c == null || c.RefID == player.RefID) continue;
                if (faction.IsRoomOwner(nextRoom.RefID, c.RefID)) presentOwners.Add(c);
            }
        }
        if (presentOwners.Count == 0) return false;

        // Free entry if any present owner already granted visit allowance or has a friendly/close relationship.
        for (int i = 0; i < presentOwners.Count; i++)
        {
            var owner = presentOwners[i];
            if (HasVisitAllowance(owner, player)) return false;
            var rel = owner.Relationships?.PeekRelationshipWith(player);
            if (rel != null && rel.HasRelationshipType(FriendlyPartyStayRelTypes)) return false;
        }

        // Pick primary responder: awake in open room > awake in blocking divider > sleeping/unconscious.
        Character_Trainable primaryOwner = PickPrimaryOwner(presentOwners);

        var ev = new EventInstance(player, EventID, "");
        ev.Targets["evTarget"] = presentOwners;
        ev.AppendStrings["knockRoom"] = new List<string>() { nextRoom.DisplayNameShort };
        ev.AppendStrings["ownerNames"] = new List<string>() { JoinNames(presentOwners) };

        ev.FunctionCalls["stepBack"] = new List<Action>()
        {
            () => StopPlayerMovement(player)
        };

        var options = new List<Event.EventEntry.Options>
        {
            new Event.EventEntry.Options()
            {
                option = "BedroomKnock_knock",
                tooltip = "BedroomKnock_knockTooltip",
                onSelect = e => HandleKnock(player, nextRoom, presentOwners, primaryOwner),
            },
            new Event.EventEntry.Options()
            {
                option = "BedroomKnock_sneak",
                tooltip = "BedroomKnock_sneakTooltip",
                onSelect = e => HandleSneak(player, nextRoom, presentOwners, primaryOwner),
            }
        };
        ev.StoredOptions[OptionsKey] = options;

        bool started = scr_UpdateHandler.current != null
            && scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
        if (!started) return false;

        StopPlayerMovement(player);
        _pendingPrompt = true;
        return true;
    }

    static void HandleKnock(Character_Trainable player, Room_Instance nextRoom, List<Character_Trainable> presentOwners, Character_Trainable owner)
    {
        StopPlayerMovement(player);
        if (player == null || owner == null || nextRoom == null) return;

        if (owner.IsInBlockingDivider)
        {
            QueueBedroomKojo(owner, player, "Bedroom_Knock_Bathroom", player.CurrentRoom);
            return;
        }

        if (IsAsleep(owner))
        {
            QueueBedroomKojo(owner, player, "Bedroom_Knock_Sleeping", player.CurrentRoom);
            return;
        }

        var rel = owner.Relationships?.PeekRelationshipWith(player);
        bool intimidated = rel != null && (rel.Fear >= 40f || rel.HasRelationshipType(VictimRelTypes));
        bool hostile = (owner.Relationships != null && owner.Relationships.IsHostileAttitude())
            || (rel != null && rel.Badwill >= 40f);
        bool accept = intimidated || (!hostile && (rel == null || rel.Goodwill >= 0f));

        if (accept)
        {
            for (int i = 0; i < presentOwners.Count; i++)
                GrantVisitAllowance(presentOwners[i], player);

            MovePlayerIntoRoom(player, nextRoom);
            QueueBedroomKojo(owner, player, intimidated ? "Bedroom_Knock_Accept_Fear" : "Bedroom_Knock_Accept", nextRoom);
        }
        else
        {
            QueueBedroomKojo(owner, player, "Bedroom_Knock_Decline", player.CurrentRoom);
        }
    }

    static void HandleSneak(Character_Trainable player, Room_Instance nextRoom, List<Character_Trainable> presentOwners, Character_Trainable primaryOwner)
    {
        StopPlayerMovement(player);
        if (player == null || nextRoom == null) return;

        MovePlayerIntoRoom(player, nextRoom);

        // Find an awake owner in the open room who catches the intrusion.
        Character_Trainable catcher = null;
        if (primaryOwner != null && !IsAsleep(primaryOwner) && !primaryOwner.IsInBlockingDivider)
        {
            catcher = primaryOwner;
        }
        else
        {
            for (int i = 0; i < presentOwners.Count; i++)
            {
                var c = presentOwners[i];
                if (c != null && !IsAsleep(c) && !c.IsInBlockingDivider) { catcher = c; break; }
            }
        }

        if (catcher == null) return; // Sleeping (or behind blocking divider) -> enters quietly.

        catcher.Relationships?.IncreaseRelationshipWith(player.RefID, RelationshipScoreType.Badwill, 8f, null, silent: false);
        if (catcher.Memory != null)
        {
            string desc = LocalizeDictionary.QueryThenParse("BedroomKnock_sneakCaughtMem")
                .Replace("$target$", player.CallName);
            var mem = new MemInstance(
                new List<int> { player.RefID },
                new List<string> { "privacy_violation" },
                "", -1, player.RefID, false,
                Memory_Response.Refuse, Memory_Attitude.Dislike, desc);
            mem.AddMoodletScore(-1f, -1f, 0f);
            catcher.Memory.AddEntry(mem, new List<string> { "forbidMerge", "privacy_violation" });
        }

        QueueBedroomKojo(catcher, player, "Bedroom_Sneak_Caught", nextRoom);
    }

    static readonly List<string> VictimRelTypes = new List<string>()
    {
        "relationship_bully:B", "relationship_prisoner:B", "relationship_slave:B"
    };

    static void MovePlayerIntoRoom(Character_Trainable player, Room_Instance nextRoom)
    {
        var prev = player.CurrentRoom;
        scr_System_CampaignManager.current.MoveCharacterTo(player, nextRoom);
        MovementLog.Append(player, prev, player.CurrentRoom, false);
    }

    static void QueueBedroomKojo(Character_Trainable owner, Character_Trainable player, string kojoID, Room_Instance displayRoom)
    {
        if (owner == null || player == null || scr_UpdateHandler.current == null) return;
        scr_UpdateHandler.current.AddEventCallback(() => EmitBedroomKojo(owner, player, kojoID, displayRoom ?? player.CurrentRoom));
    }

    static void EmitBedroomKojo(Character_Trainable owner, Character_Trainable player, string kojoID, Room_Instance displayRoom)
    {
        if (owner == null || player == null || !RelationshipManager.CanQueryKojo(owner)) return;
        var personality = owner.Relationships?.Personality;
        if (personality == null) return;

        var kol = new KojoCollector(owner, kojoID);
        kol.LoadRel(owner.Relationships.FindRelationshipWith(player));
        var msg = personality.GetKOJOMessage(kol);
        if (msg == null) return;
        kol.collect = msg;
        if (!kol.isValid) return;

        kol.ReplaceString("$self$", owner.FirstName);
        kol.ReplaceString("$target$", player.FirstName);
        scr_UpdateHandler.current.AppendKojoMessage(kol, displayRoom ?? player.CurrentRoom);
    }

    static Character_Trainable PickPrimaryOwner(List<Character_Trainable> owners)
    {
        Character_Trainable awakeInDivider = null;
        for (int i = 0; i < owners.Count; i++)
        {
            var c = owners[i];
            if (c == null) continue;
            if (!IsAsleep(c))
            {
                if (!c.IsInBlockingDivider) return c;
                if (awakeInDivider == null) awakeInDivider = c;
            }
        }
        return awakeInDivider ?? owners[0];
    }

    static bool IsAsleep(Character_Trainable c)
    {
        return c.isSleeping || c.Stats.isConsciousnessUnconscious;
    }

    static void StopPlayerMovement(Character_Trainable player)
    {
        if (player == null) return;
        var jobs = new List<Job>();
        foreach (var p in scr_System_CampaignManager.current.GetExistingPackages(player, true, false, false))
        {
            if (!p.actorRefs.Contains(player.RefID)) continue;
            if (!(p is ActionPackage_PathTo) && !(p is ActionPackage_TeleportTo)) continue;
            p.DisablePackage();
            if (p.job != null && !jobs.Contains(p.job)) jobs.Add(p.job);
        }
        foreach (var j in jobs)
        {
            if (player.CurrentJob != j || !j.CanBeInterrupted) continue;
            if (j.GetExistingPackages(player, true, false, true, false).Count > 0) continue;
            player.ChangeCurrentJob(null);
        }
    }

    static string JoinNames(List<Character_Trainable> charas)
    {
        var names = new List<string>(charas.Count);
        for (int i = 0; i < charas.Count; i++) names.Add(charas[i].FirstName);
        return string.Join(", ", names);
    }
}
