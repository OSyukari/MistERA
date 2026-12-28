using System.Collections.Generic;

/// <summary>
/// P3-9 Bystander Banter &amp; Partner Jealousy:
/// Invoked from ActionPackage.LogMessage_AfterKojo for successful, non-temporary, player-related actions.
/// Scans awake, conscious, non-participant NPCs in the room who can see the action and emits at most one
/// bystander kojo reaction per action (partner jealousy prioritized over best-friend banter).
/// </summary>
public static class BystanderReactionUtility
{
    public const string JealousyKojoID = "Bystander_Partner_Jealousy";
    public const string BffBanterKojoID = "Bystander_BFF_Banter";
    public const string JealousyCooldownID = "bystander_jealousy_0";
    public const string BffCooldownID = "bystander_bff_0";
    public const int CooldownMinutes = 90;

    static readonly List<string> PartnerRelTypes = new List<string>()
    {
        "relationship_couple", "relationship_marriage"
    };

    static readonly List<string> BffRelTypes = new List<string>()
    {
        "relationship_bff"
    };

    public static void TryCollectAfterKojo(ActionPackage ap, MessageCollect m)
    {
        if (ap == null || m == null || ap.isTemporaryAP || !ap.executeSuccessful || !ap.isPlayerRelatedPackage) return;
        var room = ap.job?.ParentRoom;
        var com = ap.targetCOM;
        if (room == null || com == null) return;

        var roomChara = room.RoomChara;
        var actors = ap.actorRefs;
        // Zero-allocation fast-path when nobody in the room is outside the action.
        if (roomChara == null || actors == null || roomChara.Count <= actors.Count) return;

        if (scr_System_Time.current != null && scr_System_Time.current.TimeStop) return;

        var cm = scr_System_CampaignManager.current;
        var player = cm?.Player;
        if (player == null) return;

        if (HasTag(com.comTags, "coercion")) return;

        bool isFlirtOrAffection = com.ID == ActionPackage_Social.COM_Tease
            || com.ID == ActionPackage_Social.COM_Compliment
            || HasTag(com.comTags, "touch")
            || HasTag(com.comTags, "intimacy");

        bool isSocialOrRecOrFlirt = isFlirtOrAffection
            || HasTag(com.comTags, "social")
            || HasTag(com.comTags, "recreation")
            || HasTag(com.comTags, "tease")
            || HasTag(com.comTags, "compliment");

        if (!isFlirtOrAffection && !isSocialOrRecOrFlirt) return;

        Character_Trainable targetNpc = FindPrimaryOtherNpc(ap, actors, cm);
        if (targetNpc == null) return;

        // Require non-failed execution and non-negative target attitude before emitting warm banter or jealousy.
        if (HasFailedOrDislikedOutcome(ap, targetNpc.RefID)) return;

        Character_Trainable bffCandidate = null;

        for (int i = 0; i < roomChara.Count; i++)
        {
            var bystander = roomChara[i];
            if (bystander == null || bystander.RefID == 0) continue;
            if (bystander.isSleeping || bystander.Stats.isConsciousnessUnconscious || !bystander.canAct) continue;
            if (actors.Contains(bystander.RefID)) continue;
            if (bystander.Relationships == null || !RelationshipManager.CanQueryKojo(bystander)) continue;
            if (!MapUtility.CanSee(bystander, ap)) continue;

            if (isFlirtOrAffection && !bystander.Relationships.BehaviorInCooldown(JealousyCooldownID))
            {
                var relWithPlayer = bystander.Relationships.PeekRelationshipWith(player);
                if (relWithPlayer != null && relWithPlayer.HasRelationshipType(PartnerRelTypes))
                {
                    if (TryEmitReaction(ap, m, bystander, player, targetNpc, JealousyKojoID))
                    {
                        bystander.Relationships.BehaviorCooldown(JealousyCooldownID, 0, CooldownMinutes);
                        bystander.Relationships.IncreaseRelationshipWith(player.RefID, RelationshipScoreType.Badwill, 3f, m.exp);
                        return;
                    }
                }
            }

            if (bffCandidate == null && isSocialOrRecOrFlirt && !bystander.Relationships.BehaviorInCooldown(BffCooldownID))
            {
                var relWithTarget = bystander.Relationships.PeekRelationshipWith(targetNpc);
                if (relWithTarget != null && relWithTarget.HasRelationshipType(BffRelTypes))
                {
                    bffCandidate = bystander;
                }
            }
        }

        if (bffCandidate != null && TryEmitReaction(ap, m, bffCandidate, player, targetNpc, BffBanterKojoID))
        {
            bffCandidate.Relationships.BehaviorCooldown(BffCooldownID, 0, CooldownMinutes);
        }
    }

    static bool TryEmitReaction(ActionPackage ap, MessageCollect m, Character_Trainable bystander,
        Character_Trainable player, Character_Trainable targetNpc, string kojoID)
    {
        var personality = bystander.Relationships?.Personality;
        if (personality == null) return false;

        var kol = new KojoCollector(bystander, kojoID);
        kol.LoadRel(bystander.Relationships.FindRelationshipWith(player));
        var msg = personality.GetKOJOMessage(kol);
        if (msg == null) return false;
        kol.collect = msg;
        if (!kol.isValid) return false;

        kol.ReplaceString("$self$", bystander.FirstName);
        kol.ReplaceString("$target$", player.FirstName);
        kol.ReplaceString("$partner$", targetNpc.FirstName);

        ap.CollectAfterKojo(m, kol);
        var recRoom = ap.job?.ParentRoom;
        if (recRoom != null && recRoom.HasRecording)
            recRoom.NotifyKojoCollect(kol, MessageCollect_Type.kojo_after);
        return true;
    }

    static Character_Trainable FindPrimaryOtherNpc(ActionPackage ap, List<int> actors, scr_System_CampaignManager cm)
    {
        var receivers = ap.ReceiverRefs;
        if (receivers != null)
        {
            for (int i = 0; i < receivers.Count; i++)
            {
                if (receivers[i] > 0)
                {
                    var c = cm.FindInstanceByID(receivers[i]);
                    if (c != null) return c;
                }
            }
        }
        for (int i = 0; i < actors.Count; i++)
        {
            if (actors[i] > 0)
            {
                var c = cm.FindInstanceByID(actors[i]);
                if (c != null) return c;
            }
        }
        return null;
    }

    static bool HasFailedOrDislikedOutcome(ActionPackage ap, int targetNpcRef)
    {
        var eps = ap.ListEP;
        if (eps == null || eps.Count == 0) return false;
        for (int i = 0; i < eps.Count; i++)
        {
            var ep = eps[i];
            if (ep == null) continue;
            if (ep.Response == Memory_Response.Failure || ep.Response == Memory_Response.CriticalFailure)
                return true;
            var att = ep.GetActorAttitude(targetNpcRef);
            if (att != Memory_Attitude.None && att <= Memory_Attitude.Dislike)
                return true;
        }
        return false;
    }

    static bool HasTag(List<string> tags, string value)
    {
        if (tags == null) return false;
        for (int i = 0; i < tags.Count; i++)
        {
            if (tags[i] == value) return true;
        }
        return false;
    }
}
