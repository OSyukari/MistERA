using System;
using System.Collections.Generic;
using UnityEngine;

public enum PlayerProposalCategory
{
    ExistingPlayer,
    ExistingTarget,
    TimeSensitive,
    FactionOrWorld,
    HomePlayer,
    HomeTarget
}

public class PlayerActivityProposal
{
    public PlayerProposalCategory category;
    public string displayName = "";
    public string venueName = "";
    public string factionID = "";
    public string activityID = "";
    public string sourceKey = "";
    public RecreationBookingSource source = RecreationBookingSource.Membership;
    public string requiredMemberTypeID = "";

    public RecreationGroup existingSession = null;
    public RecreationBooking existingSoloBooking = null;
    /// <summary>True when this existing activity belongs to target (player is asking to join target's activity).</summary>
    public bool isTargetOwnedExisting = false;
    public RecreationOfferDef offerDef = null;
    public RecreationActivity activity = null;

    public bool isFixedTime = false;
    public int fixedDay = 0;
    public int fixedStartHour = 0;
    public int fixedHours = 2;

    public int minHours = 2;
    public int maxHours = 2;

    public bool isValid = true;
    public string invalidReason = "";
}

public struct PlayerProposalSlot
{
    public int day;
    public int startHour;
    public int hours;

    public int AbsStart { get { return RecreationBooking.AbsoluteHour(day, startHour); } }
    public int AbsEnd { get { return AbsStart + hours; } }
    public string Label { get { return RecreationUtility.DescribeTime(day, startHour, AbsEnd); } }
}

public struct PlayerProposalAcceptPreview
{
    public Character_Trainable chara;
    public bool accepted;
    public bool becauseOfOther;
    public Character_Trainable reasonChara;
}

public struct PlayerProposalCandidate
{
    public Character_Trainable chara;
    public bool valid;
    public string reason;
}

/// <summary>
/// Player-initiated activity proposals from scr_menu_changeRel (tab_activity):
/// collects proposals in 4 categories (Existing/Ongoing, Time-Sensitive, Activity Faction / World, Home),
/// validates faction MemberType requirements and 30-minute pathing deadlines, computes valid timeslots for
/// projected participant lists, precalculates NPC acceptance via Character_Trainable.AcceptSession with full
/// invited context, and builds/commits the dialogue proposal event chain.
/// </summary>
public static partial class RecreationUtility
{
    public const string Event_PlayerProposeActivity = "Recreation_PlayerProposeActivity";
    const int RequiredArrivalGraceMinutes = 30;

    // ---------------- Proposal Collection (4 Categories) ---------------- //

    public static List<PlayerActivityProposal> CollectPlayerProposals(Character_Trainable player, Character_Trainable target)
    {
        var result = new List<PlayerActivityProposal>();
        if (player == null || target == null || player == target || scr_System_CampaignManager.current == null)
            return result;

        var campaign = scr_System_CampaignManager.current;
        campaign.RecreationBoard?.PostCalendar();
        int nowAbs = NowAbs();
        var worlds = GetPlayerWorlds(player);
        var playerAttendingSessions = new HashSet<RecreationGroup>();
        var targetAttendingSessions = new HashSet<RecreationGroup>();

        // 1A. Existing or ongoing activities that player is part of (invite target to join)
        var allSessions = Sessions.All;
        for (int i = 0; i < allSessions.Count; i++)
        {
            var g = allSessions[i];
            if (g == null || !g.IsOpen || g.concluded || g.AbsEnd <= nowAbs) continue;
            var pm = g.FindMember(player.RefID);
            if (pm == null || !pm.IsAttending) continue;

            playerAttendingSessions.Add(g);
            var venue = campaign.FindFactionByID(g.factionID);
            var act = ResolveActivity(g);
            var proposal = new PlayerActivityProposal()
            {
                category = PlayerProposalCategory.ExistingPlayer,
                displayName = g.DisplayName,
                venueName = venue != null ? venue.FactionDisplayName : g.factionID,
                factionID = g.factionID,
                activityID = g.activityID,
                sourceKey = g.sourceKey,
                source = g.source,
                existingSession = g,
                isTargetOwnedExisting = false,
                activity = act,
                isFixedTime = true,
                fixedDay = g.day,
                fixedStartHour = g.startHour,
                fixedHours = g.hours,
                minHours = g.hours,
                maxHours = g.hours,
            };
            ValidateExistingSessionTarget(player, target, g, venue, act, out proposal.isValid, out proposal.invalidReason);
            result.Add(proposal);
        }

        var pf = player.FactionManager;
        if (pf != null)
        {
            var bookings = pf.RecreationBookings;
            for (int i = 0; i < bookings.Count; i++)
            {
                var b = bookings[i];
                if (b == null || b.isSessionBooking || b.Session != null || b.AbsEnd <= nowAbs) continue;
                var spec = ResolveSpec(SpecRefFor(pf, b));
                var vis = EffectiveVisibility(spec, b);
                if (spec.solo || vis == RecreationVisibility.None) continue;

                var venue = b.Faction;
                var act = b.GetActivity(pf);
                var proposal = new PlayerActivityProposal()
                {
                    category = PlayerProposalCategory.ExistingPlayer,
                    displayName = b.DisplayName,
                    venueName = venue != null ? venue.FactionDisplayName : b.factionID,
                    factionID = b.factionID,
                    activityID = b.activityID,
                    sourceKey = b.sourceKey,
                    source = b.source,
                    existingSoloBooking = b,
                    isTargetOwnedExisting = false,
                    activity = act,
                    isFixedTime = true,
                    fixedDay = b.day,
                    fixedStartHour = b.startHour,
                    fixedHours = b.hours,
                    minHours = b.hours,
                    maxHours = b.hours,
                };
                ValidateExistingSoloTarget(player, target, b, spec, vis, venue, act, out proposal.isValid, out proposal.invalidReason);
                result.Add(proposal);
            }
        }

        // 1B. Existing or ongoing activities that target is part of (player asks to join target's activity)
        for (int i = 0; i < allSessions.Count; i++)
        {
            var g = allSessions[i];
            if (g == null || !g.IsOpen || g.concluded || g.AbsEnd <= nowAbs) continue;
            var tm = g.FindMember(target.RefID);
            if (tm == null || !tm.IsAttending) continue;

            targetAttendingSessions.Add(g);
            // Already listed under ExistingPlayer when player is also attending (cannot reinvite)
            if (playerAttendingSessions.Contains(g)) continue;

            var venue = campaign.FindFactionByID(g.factionID);
            var act = ResolveActivity(g);
            var proposal = new PlayerActivityProposal()
            {
                category = PlayerProposalCategory.ExistingTarget,
                displayName = g.DisplayName,
                venueName = venue != null ? venue.FactionDisplayName : g.factionID,
                factionID = g.factionID,
                activityID = g.activityID,
                sourceKey = g.sourceKey,
                source = g.source,
                existingSession = g,
                isTargetOwnedExisting = true,
                activity = act,
                isFixedTime = true,
                fixedDay = g.day,
                fixedStartHour = g.startHour,
                fixedHours = g.hours,
                minHours = g.hours,
                maxHours = g.hours,
            };
            ValidateExistingTargetSessionForPlayer(player, target, g, venue, act, out proposal.isValid, out proposal.invalidReason);
            result.Add(proposal);
        }

        var tf = target.FactionManager;
        if (tf != null)
        {
            var bookings = tf.RecreationBookings;
            for (int i = 0; i < bookings.Count; i++)
            {
                var b = bookings[i];
                if (b == null || b.isSessionBooking || b.Session != null || b.AbsEnd <= nowAbs) continue;
                var spec = ResolveSpec(SpecRefFor(tf, b));
                var vis = EffectiveVisibility(spec, b);
                if (spec.solo || vis == RecreationVisibility.None) continue;

                var venue = b.Faction;
                var act = b.GetActivity(tf);
                var proposal = new PlayerActivityProposal()
                {
                    category = PlayerProposalCategory.ExistingTarget,
                    displayName = b.DisplayName,
                    venueName = venue != null ? venue.FactionDisplayName : b.factionID,
                    factionID = b.factionID,
                    activityID = b.activityID,
                    sourceKey = b.sourceKey,
                    source = b.source,
                    existingSoloBooking = b,
                    isTargetOwnedExisting = true,
                    activity = act,
                    isFixedTime = true,
                    fixedDay = b.day,
                    fixedStartHour = b.startHour,
                    fixedHours = b.hours,
                    minHours = b.hours,
                    maxHours = b.hours,
                };
                ValidateExistingTargetSoloForPlayer(player, target, b, spec, vis, venue, act, out proposal.isValid, out proposal.invalidReason);
                result.Add(proposal);
            }
        }

        // 2. Time-sensitive activities (posted fixed offers & public organization audience shows in player's world)
        for (int i = 0; i < allSessions.Count; i++)
        {
            var g = allSessions[i];
            if (g == null || !g.IsOpen || g.concluded || g.AbsEnd <= nowAbs) continue;
            if (!g.IsPostedOffer && !g.isOrganizationAudience) continue;
            if (playerAttendingSessions.Contains(g) || targetAttendingSessions.Contains(g)) continue;

            var venue = campaign.FindFactionByID(g.factionID);
            if (!FactionInWorlds(venue, worlds)) continue;

            var act = ResolveActivity(g);
            var offerDef = g.source == RecreationBookingSource.Offer ? RecreationBoard.FindDef(g.sourceKey) : null;
            var proposal = new PlayerActivityProposal()
            {
                category = PlayerProposalCategory.TimeSensitive,
                displayName = g.DisplayName,
                venueName = venue != null ? venue.FactionDisplayName : g.factionID,
                factionID = g.factionID,
                activityID = g.activityID,
                sourceKey = g.sourceKey,
                source = g.source,
                existingSession = g,
                offerDef = offerDef,
                activity = act,
                isFixedTime = true,
                fixedDay = g.day,
                fixedStartHour = g.startHour,
                fixedHours = g.hours,
                minHours = g.hours,
                maxHours = g.hours,
            };
            ValidateTimeSensitivePair(player, target, g, venue, act, out proposal.isValid, out proposal.invalidReason);
            result.Add(proposal);
        }

        // 3. Activities from all activity factions and flexible world activities in player's world
        var seenFactionActivities = new HashSet<string>();
        var seenOfferIDs = new HashSet<string>();
        var candidateFactions = CollectWorldFactions(player, worlds);

        for (int fIdx = 0; fIdx < candidateFactions.Count; fIdx++)
        {
            var faction = candidateFactions[fIdx];
            if (faction == null) continue;
            var offeredTypes = faction.GetOfferedRecreationTypes();
            for (int tIdx = 0; tIdx < offeredTypes.Count; tIdx++)
            {
                var mType = offeredTypes[tIdx];
                if (mType?.recreation?.activities == null) continue;
                var acts = mType.recreation.activities;
                for (int aIdx = 0; aIdx < acts.Count; aIdx++)
                {
                    var act = acts[aIdx];
                    if (act == null || string.IsNullOrEmpty(act.ID)) continue;
                    if (act.invite != null && act.invite.solo) continue;
                    string dedup = faction.ID + ":" + act.ID;
                    if (!seenFactionActivities.Add(dedup)) continue;

                    var proposal = new PlayerActivityProposal()
                    {
                        category = PlayerProposalCategory.FactionOrWorld,
                        displayName = ActivityDisplayName(act.workModule),
                        venueName = faction.FactionDisplayName,
                        factionID = faction.ID,
                        activityID = act.ID,
                        sourceKey = ActivitySourceKey(faction, act),
                        source = RecreationBookingSource.Membership,
                        requiredMemberTypeID = mType.ID,
                        activity = act,
                        isFixedTime = false,
                        minHours = Mathf.Clamp(act.minHours, 1, 4),
                        maxHours = Mathf.Clamp(Math.Max(act.minHours, act.maxHours), 1, 4),
                    };
                    ValidateMembershipActivityPair(player, target, faction, mType, act, out proposal.isValid, out proposal.invalidReason);
                    if (proposal.isValid) ValidateHasAnyValidTimeslot(player, target, proposal);
                    result.Add(proposal);
                }
            }
        }

        for (int wIdx = 0; wIdx < worlds.Count; wIdx++)
        {
            var world = worlds[wIdx];
            if (world?.AllRecreationOffers == null) continue;
            foreach (var rawDef in world.AllRecreationOffers)
            {
                if (rawDef == null || string.IsNullOrEmpty(rawDef.ID)) continue;
                if (!seenOfferIDs.Add(rawDef.ID)) continue;
                var def = RecreationBoard.FindDef(rawDef.ID);
                if (def == null || def.mode != RecreationOfferMode.Flexible) continue;
                if (!string.IsNullOrEmpty(def.overnightGuestMemberTypeID)) continue;
                if (def.invite != null && def.invite.solo) continue;

                var venue = campaign.FindFactionByID(def.factionID);
                if (venue == null) continue;
                var act = def.AsActivity;
                var proposal = new PlayerActivityProposal()
                {
                    category = PlayerProposalCategory.FactionOrWorld,
                    displayName = def.DisplayName,
                    venueName = venue.FactionDisplayName,
                    factionID = def.factionID,
                    activityID = def.ID,
                    sourceKey = def.ID,
                    source = RecreationBookingSource.Offer,
                    requiredMemberTypeID = def.memberTypeID ?? "",
                    offerDef = def,
                    activity = act,
                    isFixedTime = false,
                    minHours = Mathf.Clamp(def.minHours, 1, 4),
                    maxHours = Mathf.Clamp(Math.Max(def.minHours, def.maxHours), 1, 4),
                };
                ValidateFlexibleOfferPair(player, target, venue, def, out proposal.isValid, out proposal.invalidReason);
                if (proposal.isValid) ValidateHasAnyValidTimeslot(player, target, proposal);
                result.Add(proposal);
            }
        }

        // 4A. Player home activities
        var playerHomeIDs = new HashSet<string>();
        if (pf != null)
        {
            var seenHome = new HashSet<string>();
            var homes = pf.HomeFactions;
            for (int hIdx = 0; hIdx < homes.Count; hIdx++)
            {
                var home = homes[hIdx];
                if (home == null) continue;
                playerHomeIDs.Add(home.ID);
                CollectHomeSpecProposals(player, target, home, home.HouseActivities, PlayerProposalCategory.HomePlayer, seenHome, result);
                CollectHomeSpecProposals(player, target, home, ProvidedActivitiesAt(home), PlayerProposalCategory.HomePlayer, seenHome, result);
            }
        }

        // 4B. Target home activities (skipped for any home shared with player)
        if (tf != null)
        {
            var seenTargetHome = new HashSet<string>();
            var targetHomes = tf.HomeFactions;
            for (int hIdx = 0; hIdx < targetHomes.Count; hIdx++)
            {
                var home = targetHomes[hIdx];
                if (home == null || playerHomeIDs.Contains(home.ID)) continue;
                CollectHomeSpecProposals(player, target, home, home.HouseActivities, PlayerProposalCategory.HomeTarget, seenTargetHome, result);
                CollectHomeSpecProposals(player, target, home, ProvidedActivitiesAt(home), PlayerProposalCategory.HomeTarget, seenTargetHome, result);
            }
        }

        return result;
    }

    /// <summary>True when target has at least one home faction that is not also one of player's home factions.</summary>
    public static bool TargetHasDistinctHome(Character_Trainable player, Character_Trainable target)
    {
        var pf = player?.FactionManager;
        var tf = target?.FactionManager;
        if (tf == null || tf.HomeFactions == null || tf.HomeFactions.Count == 0) return false;
        for (int i = 0; i < tf.HomeFactions.Count; i++)
        {
            var h = tf.HomeFactions[i];
            if (h != null && (pf == null || !pf.HomeFactions.Contains(h))) return true;
        }
        return false;
    }

    static void CollectHomeSpecProposals(Character_Trainable player, Character_Trainable target, Manageable home,
        RecreationSpec spec, PlayerProposalCategory category, HashSet<string> seen, List<PlayerActivityProposal> result)
    {
        if (spec?.activities == null) return;
        for (int i = 0; i < spec.activities.Count; i++)
        {
            var act = spec.activities[i];
            if (act == null || string.IsNullOrEmpty(act.ID)) continue;
            if (act.invite != null && act.invite.solo) continue;
            if (act.petWalk != null) continue; // pet walks are initiated by pets/dedicated flow
            string key = home.ID + ":" + act.ID;
            if (!seen.Add(key)) continue;

            int minH = Mathf.Clamp(act.minHours, 1, 4);
            int maxH = Mathf.Clamp(Math.Max(act.minHours, act.maxHours), 1, 4);
            if (act.requireMedia != null)
            {
                string media = PickMedia(home, act);
                if (!string.IsNullOrEmpty(media)) minH = maxH = MediaHours(media);
            }

            var proposal = new PlayerActivityProposal()
            {
                category = category,
                displayName = ActivityDisplayName(act.workModule),
                venueName = home.FactionDisplayName,
                factionID = home.ID,
                activityID = act.ID,
                sourceKey = ActivitySourceKey(home, act),
                source = RecreationBookingSource.Membership,
                activity = act,
                isFixedTime = false,
                minHours = minH,
                maxHours = maxH,
            };
            ValidateHomeActivityPair(player, target, home, act, out proposal.isValid, out proposal.invalidReason);
            if (proposal.isValid) ValidateHasAnyValidTimeslot(player, target, proposal);
            result.Add(proposal);
        }
    }

    static void ValidateHasAnyValidTimeslot(Character_Trainable player, Character_Trainable target, PlayerActivityProposal proposal)
    {
        if (proposal == null || !proposal.isValid || proposal.isFixedTime) return;
        var pair = new List<Character_Trainable>() { player, target };
        var durations = GetAvailableDurations(proposal);
        for (int i = 0; i < durations.Count; i++)
        {
            if (ComputeValidTimeslots(player, proposal, pair, durations[i]).Count > 0) return;
        }
        proposal.isValid = false;
        proposal.invalidReason = LocalizeDictionary.QueryThenParse("menu_activity_noTimeslots");
    }

    // ---------------- Validation Helpers ---------------- //

    static void ValidateExistingSessionTarget(Character_Trainable player, Character_Trainable target, RecreationGroup g,
        Manageable venue, RecreationActivity act, out bool valid, out string reason)
    {
        valid = false;
        reason = "";

        var existing = g.MemberOf(target.RefID);
        if (existing != null)
        {
            if (existing.IsAttending)
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_alreadyAttending")
                    .Replace("$target$", target.FirstName);
                return;
            }
            if (existing.state == RecreationMemberState.Refused && !UsesGroupInvites(g))
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_refused")
                    .Replace("$target$", target.FirstName);
                return;
            }
        }

        if (!CanTakeBookings(target))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", target.FirstName);
            return;
        }

        // Check MemberType / booking rules for target
        if (!ValidateTargetMemberTypeForSession(target, g, venue, out reason)) return;

        if (!BookingCheck.For(g).Passes(target, out _))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", target.FirstName);
            return;
        }

        var spec = ResolveSpec(g.specRef);
        string roleID = ResolveTargetRoleForSession(g, spec, player, target, out bool isRequired);
        if (string.IsNullOrEmpty(roleID))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", target.FirstName);
            return;
        }

        var roleDef = spec.GetRole(roleID);
        if (roleDef != null)
        {
            int cap = RoleCap(g, roleDef);
            if (cap >= 0 && g.ActiveCount(roleID) >= cap)
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_full");
                return;
            }
        }
        if (act != null && act.reserveCapacity > 0 && g.AttendingCount() >= act.reserveCapacity)
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_full");
            return;
        }

        if (!ValidateArrivalInTime(target, venue, act, g, g.AbsStart, g.AbsEnd, isRequired, out reason))
            return;

        if (!ValidateNpcFreeForExistingSlot(target, g, null, out reason))
            return;

        valid = true;
    }

    static void ValidateExistingSoloTarget(Character_Trainable player, Character_Trainable target, RecreationBooking b,
        RecreationInviteSpec spec, RecreationVisibility vis, Manageable venue, RecreationActivity act, out bool valid, out string reason)
    {
        valid = false;
        reason = "";

        if (!CanTakeBookings(target) || !BookingCheck.For(b).Passes(target, out _))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", target.FirstName);
            return;
        }

        string roleID = SoloJoinRole(spec, vis, player, target);
        if (string.IsNullOrEmpty(roleID))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", target.FirstName);
            return;
        }

        bool isRequired = spec.GetRole(roleID)?.required == true;
        if (act != null && act.reserveCapacity > 0 && 1 >= act.reserveCapacity)
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_full");
            return;
        }

        if (!ValidateArrivalInTime(target, venue, act, b, b.AbsStart, b.AbsEnd, isRequired, out reason))
            return;

        if (!ValidateNpcFreeForExistingSlot(target, null, b, out reason))
            return;

        valid = true;
    }

    /// <summary>
    /// Validates upfront that target can actually commit the fixed timeslot of an existing session/booking
    /// (no work/school shift, no undisplaceable booking conflict, respects daily cap &amp; reservation rules).
    /// </summary>
    static bool ValidateNpcFreeForExistingSlot(Character_Trainable target, RecreationGroup g, RecreationBooking solo, out string reason)
    {
        reason = "";
        var f = target?.FactionManager;
        if (f == null) return false;

        RecreationBooking preview;
        if (g != null)
        {
            preview = PreviewBooking(g);
        }
        else if (solo != null)
        {
            preview = RecreationBooking.Create(solo.day, solo.startHour, solo.hours, solo.factionID, solo.workModule,
                solo.source, solo.sourceKey, solo.memberTypeID, activityID: solo.activityID, forbidCancel: solo.forbidCancel);
            if (preview != null) preview.mediaItemID = solo.mediaItemID;
        }
        else return true;

        if (preview == null) return false;

        playerProposalAdvanceWaiver++;
        try
        {
            var conflicts = FindBookingConflicts(f, preview);
            if (!CanCommitActivityBooking(f, preview, forced: false, ignoreSleep: true, conflicts))
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_noTimeslots");
                return false;
            }
            return true;
        }
        finally
        {
            playerProposalAdvanceWaiver--;
        }
    }

    static void ValidateExistingTargetSessionForPlayer(Character_Trainable player, Character_Trainable target, RecreationGroup g,
        Manageable venue, RecreationActivity act, out bool valid, out string reason)
    {
        valid = false;
        reason = "";

        var pm = g.MemberOf(player.RefID);
        if (pm != null && pm.IsAttending)
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_alreadyAttending")
                .Replace("$target$", player.FirstName);
            return;
        }

        if (!ValidateTargetMemberTypeForSession(player, g, venue, out reason)) return;

        string joinRefusal = PlayerJoinRefusal(g, player, out _, out string roleID);
        if (!string.IsNullOrEmpty(joinRefusal))
        {
            reason = LocalizeDictionary.QueryThenParse(joinRefusal);
            return;
        }

        var spec = ResolveSpec(g.specRef);
        bool isRequired = g.requiredParticipantRefs.Contains(player.RefID)
            || (!string.IsNullOrEmpty(roleID) && spec.GetRole(roleID)?.required == true);

        if (!ValidateArrivalInTime(player, venue, act, g, g.AbsStart, g.AbsEnd, isRequired, out reason))
            return;

        valid = true;
    }

    static void ValidateExistingTargetSoloForPlayer(Character_Trainable player, Character_Trainable target, RecreationBooking b,
        RecreationInviteSpec spec, RecreationVisibility vis, Manageable venue, RecreationActivity act, out bool valid, out string reason)
    {
        valid = false;
        reason = "";

        string refusal = PlayerJoinSoloRefusal(target, b, player, out _, out bool applicable);
        if (!applicable || !string.IsNullOrEmpty(refusal))
        {
            reason = !string.IsNullOrEmpty(refusal)
                ? LocalizeDictionary.QueryThenParse(refusal)
                : LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible").Replace("$target$", player.FirstName);
            return;
        }

        string roleID = SoloJoinRole(spec, vis, target, player);
        bool isRequired = !string.IsNullOrEmpty(roleID) && spec.GetRole(roleID)?.required == true;

        if (!ValidateArrivalInTime(player, venue, act, b, b.AbsStart, b.AbsEnd, isRequired, out reason))
            return;

        valid = true;
    }

    static void ValidateTimeSensitivePair(Character_Trainable player, Character_Trainable target, RecreationGroup g,
        Manageable venue, RecreationActivity act, out bool valid, out string reason)
    {
        valid = false;
        reason = "";

        // Check player eligibility
        string playerReason = PlayerEligibility(g, player, out _);
        if (!string.IsNullOrEmpty(playerReason))
        {
            reason = LocalizeDictionary.QueryThenParse(playerReason);
            return;
        }

        // Check target eligibility & arrival
        ValidateExistingSessionTarget(player, target, g, venue, act, out valid, out reason);
    }

    static void ValidateMembershipActivityPair(Character_Trainable player, Character_Trainable target,
        Manageable faction, MemberType requiredType, RecreationActivity act, out bool valid, out string reason)
    {
        valid = false;
        reason = "";

        if (!SatisfiesFactionMemberType(player, faction, requiredType))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_memberType_player")
                .Replace("$faction$", faction.FactionDisplayName)
                .Replace("$memberType$", requiredType.DisplayName);
            return;
        }
        if (!SatisfiesFactionMemberType(target, faction, requiredType))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_memberType_target")
                .Replace("$target$", target.FirstName)
                .Replace("$faction$", faction.FactionDisplayName)
                .Replace("$memberType$", requiredType.DisplayName);
            return;
        }
        if (!FacilityAvailable(faction, act))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_noFacility");
            return;
        }
        if (!IsEligible(player, act))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", player.FirstName);
            return;
        }
        if (!CanTakeBookings(target) || !IsEligible(target, act))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", target.FirstName);
            return;
        }
        valid = true;
    }

    static void ValidateFlexibleOfferPair(Character_Trainable player, Character_Trainable target,
        Manageable venue, RecreationOfferDef def, out bool valid, out string reason)
    {
        valid = false;
        reason = "";
        var act = def.AsActivity;

        if (!string.IsNullOrEmpty(def.memberTypeID) && FactionUtility.TryGetMemberType(def.memberTypeID, out var reqType) && reqType != null)
        {
            if (!SatisfiesFactionMemberType(player, venue, reqType))
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_memberType_player")
                    .Replace("$faction$", venue.FactionDisplayName)
                    .Replace("$memberType$", reqType.DisplayName);
                return;
            }
            if (!SatisfiesFactionMemberType(target, venue, reqType))
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_memberType_target")
                    .Replace("$target$", target.FirstName)
                    .Replace("$faction$", venue.FactionDisplayName)
                    .Replace("$memberType$", reqType.DisplayName);
                return;
            }
        }
        if (!FacilityAvailable(venue, act))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_noFacility");
            return;
        }
        if (HasUnpaidActivityFee(player.FactionManager, venue))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_unpaidFee");
            return;
        }
        if (!IsEligible(player, act) || !def.IsEligible(player))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", player.FirstName);
            return;
        }
        if (!CanTakeBookings(target) || !IsEligible(target, act) || !def.IsEligible(target))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", target.FirstName);
            return;
        }
        valid = true;
    }

    static void ValidateHomeActivityPair(Character_Trainable player, Character_Trainable target,
        Manageable home, RecreationActivity act, out bool valid, out string reason)
    {
        valid = false;
        reason = "";

        if (!FacilityAvailable(home, act))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_noFacility");
            return;
        }
        if (act.requireMedia != null && string.IsNullOrEmpty(PickMedia(home, act)))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_noMedia");
            return;
        }
        if (!IsEligible(player, act))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", player.FirstName);
            return;
        }
        if (!CanTakeBookings(target) || !IsEligible(target, act))
        {
            reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible")
                .Replace("$target$", target.FirstName);
            return;
        }
        valid = true;
    }

    static bool ValidateTargetMemberTypeForSession(Character_Trainable target, RecreationGroup g, Manageable venue, out string reason)
    {
        reason = "";
        if (g.source != RecreationBookingSource.Membership || venue == null) return true;
        if (venue.HouseActivities?.GetActivity(g.activityID) != null || ProvidedActivitiesAt(venue)?.GetActivity(g.activityID) != null)
            return true; // home activities allow outside guests

        if (!string.IsNullOrEmpty(g.memberTypeID) && FactionUtility.TryGetMemberType(g.memberTypeID, out var reqType) && reqType != null)
        {
            if (!SatisfiesFactionMemberType(target, venue, reqType))
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_memberType_target")
                    .Replace("$target$", target.FirstName)
                    .Replace("$faction$", venue.FactionDisplayName)
                    .Replace("$memberType$", reqType.DisplayName);
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// True if c satisfies requiredType at faction: holds a matching MemberType there (same ID or inherits/same spec)
    /// or belongs to faction as home/work while faction offers requiredType, and can work for it with no unpaid fee.
    /// </summary>
    static bool SatisfiesFactionMemberType(Character_Trainable c, Manageable faction, MemberType requiredType)
    {
        if (c == null || faction == null || requiredType == null) return false;
        var f = c.FactionManager;
        if (f == null || !c.CanWorkFor(faction) || HasUnpaidActivityFee(f, faction)) return false;

        var held = faction.GetMemberType(c);
        if (held != null && (held.ID == requiredType.ID || held.ResolveJoinTarget()?.ID == requiredType.ID))
            return true;

        // Home/work members of a venue can use its offered recreation types without joining separately
        if ((f.HomeFactions.Contains(faction) || f.WorkFactions.Contains(faction)) && OwnFactionOffers(f, faction, requiredType.ID))
            return true;

        return false;
    }

    /// <summary>
    /// Pathing check for existing/fixed activities: computes real travel minutes from target's current room
    /// to the activity's gather room via Map.Findpath (summing Door_Instance.Cost).
    /// Required participants must arrive within 30 minutes of activity start (AbsStart*60 + 30).
    /// Optional participants must arrive before the activity ends.
    /// </summary>
    public static bool ValidateArrivalInTime(Character_Trainable target, Manageable venue, RecreationActivity activity,
        I_ActivityBooking bookingOrSession, int absStart, int absEnd, bool isRequired, out string reason)
    {
        reason = "";
        if (target == null || venue == null) return true;

        var map = scr_System_CampaignManager.current?.Map;
        if (map == null) return true;

        var gatherRoom = bookingOrSession != null ? GetPlannedActivityRoom(bookingOrSession) : null;
        if (gatherRoom == null) gatherRoom = Job_Activity.ResolveGatherRoom(venue, activity);
        if (gatherRoom == null) gatherRoom = venue.MainExit;
        if (gatherRoom == null) return true;

        var currentRoom = map.FindRoomByChara(target.RefID);
        float travelMinutes = 0f;
        if (currentRoom != null && currentRoom != gatherRoom)
        {
            var path = map.Findpath(target.RefID, gatherRoom.RefID);
            if (path == null)
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_unreachable")
                    .Replace("$target$", target.FirstName);
                return false;
            }
            foreach (var edge in path)
            {
                if (edge?.Tag != null) travelMinutes += edge.Tag.Cost;
            }
        }

        int nowMin = NowAbs() * 60 + scr_System_Time.current.getCurrentTime().Minute;
        int arrivalMin = nowMin + Mathf.CeilToInt(travelMinutes);
        int startMin = absStart * 60;
        int endMin = absEnd * 60;

        if (isRequired)
        {
            int deadlineMin = startMin + RequiredArrivalGraceMinutes;
            if (arrivalMin > deadlineMin)
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_tooFarRequired")
                    .Replace("$target$", target.FirstName)
                    .Replace("$minutes$", Mathf.CeilToInt(travelMinutes).ToString());
                return false;
            }
        }
        else
        {
            if (arrivalMin >= endMin)
            {
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_tooFarEnd")
                    .Replace("$target$", target.FirstName)
                    .Replace("$minutes$", Mathf.CeilToInt(travelMinutes).ToString());
                return false;
            }
        }
        return true;
    }

    static string ResolveTargetRoleForSession(RecreationGroup g, RecreationInviteSpec spec, Character_Trainable inviter,
        Character_Trainable target, out bool isRequired)
    {
        isRequired = g.requiredParticipantRefs.Contains(target.RefID);
        if (spec == null) return GuestRoleID;

        if (g.visibility == RecreationVisibility.Private || g.visibility == RecreationVisibility.Friends)
        {
            var ev = ConditionContext(inviter);
            var roles = spec.InviteValidators;
            for (int i = 0; i < roles.Count; i++)
            {
                if (PassesRole(roles[i], ev, target))
                {
                    if (roles[i].required) isRequired = true;
                    return roles[i].RoleID;
                }
            }
            return GuestRoleID;
        }
        string role = PickScopeRole(g, spec, target);
        if (!string.IsNullOrEmpty(role) && spec.GetRole(role)?.required == true) isRequired = true;
        return string.IsNullOrEmpty(role) ? GuestRoleID : role;
    }

    // ---------------- Additional Target Candidates ---------------- //

    public static List<PlayerProposalCandidate> GetAddableCandidates(Character_Trainable player, Character_Trainable mainTarget,
        PlayerActivityProposal proposal, List<Character_Trainable> currentParticipants)
    {
        var result = new List<PlayerProposalCandidate>();
        if (player == null || mainTarget == null || proposal == null) return result;

        var seen = new HashSet<int>() { player.RefID, mainTarget.RefID };
        var pool = new List<Character_Trainable>();
        CollectRelTargets(player, seen, pool);
        CollectRelTargets(mainTarget, seen, pool);

        var selectedSet = new HashSet<int>();
        if (currentParticipants != null)
            for (int i = 0; i < currentParticipants.Count; i++)
                if (currentParticipants[i] != null) selectedSet.Add(currentParticipants[i].RefID);

        var venue = scr_System_CampaignManager.current.FindFactionByID(proposal.factionID);
        int currentCount = currentParticipants != null ? currentParticipants.Count : 2;
        if (proposal.existingSession != null)
            currentCount = Math.Max(currentCount, proposal.existingSession.AttendingCount() + (currentParticipants != null ? currentParticipants.Count - 1 : 1));

        for (int i = 0; i < pool.Count; i++)
        {
            var c = pool[i];
            bool alreadySelected = selectedSet.Contains(c.RefID);
            bool ok = true;
            string reason = "";

            if (!alreadySelected && proposal.activity != null && proposal.activity.reserveCapacity > 0 && currentCount >= proposal.activity.reserveCapacity)
            {
                ok = false;
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_full");
            }
            else if (proposal.existingSession != null)
            {
                ValidateExistingSessionTarget(player, c, proposal.existingSession, venue, proposal.activity, out ok, out reason);
            }
            else if (proposal.existingSoloBooking != null)
            {
                var hostChara = proposal.isTargetOwnedExisting ? mainTarget : player;
                var spec = ResolveSpec(SpecRefFor(hostChara.FactionManager, proposal.existingSoloBooking));
                var vis = EffectiveVisibility(spec, proposal.existingSoloBooking);
                ValidateExistingSoloTarget(hostChara, c, proposal.existingSoloBooking, spec, vis, venue, proposal.activity, out ok, out reason);
            }
            else if (proposal.offerDef != null)
            {
                ValidateFlexibleOfferPair(player, c, venue, proposal.offerDef, out ok, out reason);
            }
            else if (proposal.category == PlayerProposalCategory.HomePlayer || proposal.category == PlayerProposalCategory.HomeTarget)
            {
                ValidateHomeActivityPair(player, c, venue, proposal.activity, out ok, out reason);
            }
            else if (!string.IsNullOrEmpty(proposal.requiredMemberTypeID) && FactionUtility.TryGetMemberType(proposal.requiredMemberTypeID, out var reqType) && reqType != null)
            {
                ValidateMembershipActivityPair(player, c, venue, reqType, proposal.activity, out ok, out reason);
            }
            else if (!CanTakeBookings(c) || !IsEligible(c, proposal.activity))
            {
                ok = false;
                reason = LocalizeDictionary.QueryThenParse("menu_activity_invalid_ineligible").Replace("$target$", c.FirstName);
            }

            result.Add(new PlayerProposalCandidate() { chara = c, valid = ok, reason = reason });
        }
        return result;
    }

    static void CollectRelTargets(Character_Trainable owner, HashSet<int> seen, List<Character_Trainable> pool)
    {
        var rels = owner?.Relationships?.Relationships;
        if (rels == null) return;
        for (int i = 0; i < rels.Count; i++)
        {
            // an extra participant is reached remotely: only owner's remote contacts
            if (rels[i] == null || !rels[i].hasRemoteContact) continue;
            var t = rels[i].Target;
            if (t == null || seen.Contains(t.RefID)) continue;
            if (t.Stats == null || t.Stats.isConsciousnessUnconscious || !CanTakeBookings(t)) continue;
            seen.Add(t.RefID);
            pool.Add(t);
        }
    }

    // ---------------- Duration & Timeslot Calculation ---------------- //

    public static List<int> GetAvailableDurations(PlayerActivityProposal proposal)
    {
        var list = new List<int>();
        if (proposal == null) return list;
        if (proposal.isFixedTime)
        {
            list.Add(Math.Max(1, proposal.fixedHours));
            return list;
        }
        int minH = Math.Max(1, proposal.minHours);
        int maxH = Math.Max(minH, proposal.maxHours);
        for (int h = minH; h <= maxH; h++) list.Add(h);
        return list;
    }

    public static List<PlayerProposalSlot> ComputeValidTimeslots(Character_Trainable player, PlayerActivityProposal proposal,
        List<Character_Trainable> participants, int durationHours)
    {
        return ComputeValidTimeslots(player, proposal, participants, durationHours, out _);
    }

    static List<PlayerProposalSlot> ComputeValidTimeslots(Character_Trainable player, PlayerActivityProposal proposal,
        List<Character_Trainable> participants, int durationHours, out string diag)
    {
        diag = "";
        var result = new List<PlayerProposalSlot>();
        if (player == null || proposal == null) { diag = "null player/proposal"; return result; }

        if (proposal.isFixedTime)
        {
            result.Add(new PlayerProposalSlot()
            {
                day = proposal.fixedDay,
                startHour = proposal.fixedStartHour,
                hours = proposal.fixedHours,
            });
            return result;
        }

        var activity = proposal.activity;
        var venue = scr_System_CampaignManager.current.FindFactionByID(proposal.factionID);
        if (activity == null || venue == null) { diag = $"null activity({activity == null})/venue({venue == null})"; return result; }

        int hours = Mathf.Clamp(durationHours, proposal.minHours, proposal.maxHours);
        int today = scr_System_Time.current.getAbsoluteDay();
        // Allow scheduling up to 2x the activity's preset advance days (minimum 2 days when daysInAdvance == 0)
        int lookahead = Math.Min(MaxAdvanceDays, Math.Max(2, activity.PlanningAdvanceDays * 2));
        int nowAbs = NowAbs();
        int lastEnd = (today + lookahead + 1) * 24;
        string media = activity.requireMedia != null ? PickMedia(venue, activity) : "";
        if (activity.requireMedia != null && string.IsNullOrEmpty(media)) { diag = "no media"; return result; }

        var activeHours = activity.workModule?.activeHours;
        var pf = player.FactionManager;
        var emptyChain = new List<Span>();
        var npcDayContexts = new Dictionary<(int charaRef, int day), DayContext>();

        int tried = 0, failDay = 0, failActiveHour = 0, failVenueOpen = 0, failResSpace = 0, failRoom = 0, failResRefusal = 0;
        int failPlayerConflict = 0, failNpcConflict = 0, failNpcCanPlace = 0;

        playerProposalAdvanceWaiver++;
        try
        {
        for (int start = nowAbs + 1; start + hours <= lastEnd; start++)
        {
            tried++;
            int day = start / 24;
            int startHour = start % 24;
            int ahead = day - today;
            if (!activity.AllowsDay(ahead, venue)) { failDay++; continue; }

            bool activeHourOk = true, venueOpenOk = true;
            for (int h = start; h < start + hours; h++)
            {
                int hod = h % 24;
                if (activeHours != null && activeHours.Count > 0 && !activeHours.Contains(hod)) { activeHourOk = false; break; }
                if (!venue.IsActiveHour(hod)) { venueOpenOk = false; break; }
            }
            if (!activeHourOk) { failActiveHour++; continue; }
            if (!venueOpenOk) { failVenueOpen++; continue; }

            var previewBooking = RecreationBooking.Create(day, startHour, hours, proposal.factionID, activity.workModule,
                proposal.source, proposal.sourceKey, proposal.requiredMemberTypeID, activityID: proposal.activityID);
            if (previewBooking == null) continue;
            previewBooking.mediaItemID = media;

            if (!HasReservationSpace(venue, activity, start, start + hours)) { failResSpace++; continue; }
            if (!TrySelectActivityRoom(activity, venue, start, start + hours, player, null, previewBooking, media, out _)) { failRoom++; continue; }
            if (ReservationRefusal(pf, previewBooking) != "") { failResRefusal++; continue; }

            int pFail = CheckParticipantsFreeForSlot(player, participants, proposal, activity, previewBooking, nowAbs, emptyChain, npcDayContexts);
            if (pFail == 1) { failPlayerConflict++; continue; }
            if (pFail == 2) { failNpcConflict++; continue; }
            if (pFail == 3) { failNpcCanPlace++; continue; }

            result.Add(new PlayerProposalSlot() { day = day, startHour = startHour, hours = hours });
        }
        }
        finally
        {
            playerProposalAdvanceWaiver--;
        }

        if (result.Count == 0)
            diag = $"lookahead={lookahead}d h={hours} tried={tried} day={failDay} actHr={failActiveHour} venueOpen={failVenueOpen} resSpace={failResSpace} room={failRoom} resRef={failResRefusal} pConf={failPlayerConflict} npcConf={failNpcConflict} npcCanPlace={failNpcCanPlace}";

        return result;
    }

    /// <summary>0 = ok, 1 = player non-movable conflict, 2 = npc non-movable conflict, 3 = npc DayContext.CanPlace failed.</summary>
    static int CheckParticipantsFreeForSlot(Character_Trainable player, List<Character_Trainable> participants,
        PlayerActivityProposal proposal, RecreationActivity activity, RecreationBooking previewBooking, int nowAbs,
        List<Span> emptyChain, Dictionary<(int charaRef, int day), DayContext> npcDayContexts)
    {
        if (participants == null) return 0;
        for (int i = 0; i < participants.Count; i++)
        {
            var c = participants[i];
            var f = c?.FactionManager;
            if (f == null) return 3;

            var conflicts = FindBookingConflicts(f, previewBooking);
            foreach (var b in conflicts)
                if (!IsMovableVisit(b, nowAbs) || IsProtectedBooking(b, nowAbs)) return c == player ? 1 : 2;

            if (c != player)
            {
                foreach (var hosted in ConflictingHostedClaims(f, previewBooking))
                    if (IsProtectedBooking(PreviewBooking(hosted), nowAbs)) return 2;

                if (previewBooking.source != RecreationBookingSource.Event)
                {
                    bool mainTypeAllowed = f.WithoutRecreationBookings(conflicts, () =>
                        DailyMainTypeAllows(f, previewBooking.day, activity, previewBooking.Session, previewBooking, previewBooking));
                    if (!mainTypeAllowed) return 3;
                }

                var key = (c.RefID, previewBooking.day);
                if (!npcDayContexts.TryGetValue(key, out var ctx))
                {
                    ctx = new DayContext(f, previewBooking.day, b => !IsMovableVisit(b, nowAbs), ignoreSleep: true);
                    npcDayContexts[key] = ctx;
                }
                // sharedVisit: true so home meal hours do not block shared activities (e.g. foodcourt, arcade),
                // matching PickSessionTime and TryConfirm for session bookings.
                if (!ctx.CanPlace(previewBooking.AbsStart, previewBooking.AbsEnd, activity, emptyChain,
                    proposal.factionID, checkPlacement: false, sharedVisit: true))
                    return 3;
            }
        }
        return 0;
    }

    // ---------------- Acceptance Precalculation (Full Invited Context) ---------------- //

    public static PlayerProposalAcceptPreview EvaluateAcceptance(Character_Trainable npc, Character_Trainable player,
        PlayerActivityProposal proposal, PlayerProposalSlot slot, List<Character_Trainable> allParticipants)
    {
        var preview = new PlayerProposalAcceptPreview()
        {
            chara = npc,
            accepted = false,
            becauseOfOther = false,
            reasonChara = player,
        };
        if (npc == null || player == null || proposal == null) return preview;

        var session = proposal.existingSession ?? BuildPreviewSession(player, proposal, slot);
        var ctx = BuildInviteContextForProposal(session, player, npc, allParticipants);
        preview.accepted = npc.AcceptSession(session, ctx);
        DetermineAcceptanceReason(npc, player, allParticipants, out preview.becauseOfOther, out preview.reasonChara);
        return preview;
    }

    static RecreationGroup BuildPreviewSession(Character_Trainable player, PlayerActivityProposal proposal, PlayerProposalSlot slot)
    {
        return new RecreationGroup()
        {
            hostRef = player.RefID,
            day = slot.day,
            startHour = slot.startHour,
            hours = slot.hours,
            factionID = proposal.factionID,
            source = proposal.source,
            sourceKey = proposal.sourceKey,
            activityID = proposal.activityID,
            memberTypeID = proposal.requiredMemberTypeID ?? "",
            workModule = proposal.activity?.workModule,
            visibility = RecreationVisibility.Private,
        };
    }

    static RecreationInviteContext BuildInviteContextForProposal(RecreationGroup session, Character_Trainable player,
        Character_Trainable targetNpc, List<Character_Trainable> allParticipants)
    {
        var ctx = new RecreationInviteContext()
        {
            session = session,
            inviter = player,
            roleID = GuestRoleID,
            origin = RecreationMemberOrigin.Scope,
        };

        var seenAttending = new HashSet<int>();
        if (session != null && session.members.Count > 0)
        {
            foreach (var c in session.AttendingCharas(targetNpc.RefID))
            {
                if (c != null && seenAttending.Add(c.RefID)) ctx.attending.Add(c);
            }
        }
        if (seenAttending.Add(player.RefID)) ctx.attending.Add(player);

        if (allParticipants != null)
        {
            for (int i = 0; i < allParticipants.Count; i++)
            {
                var c = allParticipants[i];
                if (c == null || c == targetNpc || seenAttending.Contains(c.RefID)) continue;
                if (!ctx.invited.Contains(c)) ctx.invited.Add(c);
            }
        }
        return ctx;
    }

    /// <summary>
    /// Decides whether npc's acceptance narration/kojo is driven by their relationship with player
    /// or with another invitee/attendee (highest positive Friendliness_Raw above player's).
    /// </summary>
    static void DetermineAcceptanceReason(Character_Trainable npc, Character_Trainable player,
        List<Character_Trainable> allParticipants, out bool becauseOfOther, out Character_Trainable reasonChara)
    {
        becauseOfOther = false;
        reasonChara = player;
        if (npc?.Relationships == null || player == null || allParticipants == null) return;

        var playerRel = npc.Relationships.FindRelationshipWith(player);
        float playerScore = playerRel != null ? playerRel.Friendliness_Raw : 0f;

        Character_Trainable bestOther = null;
        float bestOtherScore = playerScore;

        for (int i = 0; i < allParticipants.Count; i++)
        {
            var other = allParticipants[i];
            if (other == null || other == player || other == npc) continue;
            var rel = npc.Relationships.FindRelationshipWith(other);
            if (rel == null || rel.Friendliness_Raw <= 0f) continue;
            if (rel.Friendliness_Raw > bestOtherScore)
            {
                bestOtherScore = rel.Friendliness_Raw;
                bestOther = other;
            }
        }

        if (bestOther != null)
        {
            becauseOfOther = true;
            reasonChara = bestOther;
        }
    }

    // ---------------- Proposal Event Chain & Commit ---------------- //

    class ProposalExecutionState
    {
        public Character_Trainable player;
        public Character_Trainable mainTarget;
        public List<Character_Trainable> allParticipants;
        public List<Character_Trainable> extraTargets;
        public PlayerActivityProposal proposal;
        public PlayerProposalSlot slot;
        public RecreationGroup session;
        public bool wasAlreadyResolved;
        public int remainingExtraEvents;
        public bool finalized;
    }

    /// <summary>
    /// Builds the main proposal EventInstance for mainTarget, with all extraTargets' EventInstances
    /// preconstructed and captured in the main accept callback so they queue immediately when mainTarget accepts.
    /// </summary>
    public static EventInstance BuildPlayerProposalEvent(Character_Trainable player, Character_Trainable mainTarget,
        List<Character_Trainable> extraTargets, PlayerActivityProposal proposal, PlayerProposalSlot slot)
    {
        var allParticipants = new List<Character_Trainable>() { player, mainTarget };
        var extras = new List<Character_Trainable>();
        if (extraTargets != null)
        {
            for (int i = 0; i < extraTargets.Count; i++)
            {
                var c = extraTargets[i];
                if (c != null && c != player && c != mainTarget && !extras.Contains(c))
                {
                    extras.Add(c);
                    allParticipants.Add(c);
                }
            }
        }

        var state = new ProposalExecutionState()
        {
            player = player,
            mainTarget = mainTarget,
            allParticipants = allParticipants,
            extraTargets = extras,
            proposal = proposal,
            slot = slot,
            remainingExtraEvents = extras.Count,
        };

        // Preconstruct extra invitee events before launching the main event
        var preconstructedExtraEvents = new List<EventInstance>(extras.Count);
        for (int i = 0; i < extras.Count; i++)
        {
            var extraEv = CreateSingleProposeEvent(state, extras[i], isExtra: true, extraEventsToQueue: null);
            if (extraEv != null) preconstructedExtraEvents.Add(extraEv);
        }
        state.remainingExtraEvents = preconstructedExtraEvents.Count;

        return CreateSingleProposeEvent(state, mainTarget, isExtra: false, extraEventsToQueue: preconstructedExtraEvents);
    }

    static EventInstance CreateSingleProposeEvent(ProposalExecutionState state, Character_Trainable npc,
        bool isExtra, List<EventInstance> extraEventsToQueue)
    {
        var ev = new EventInstance(state.player, Event_PlayerProposeActivity, "", forbidGeneration: true);
        if (!ev.isValid)
        {
            Debug.LogError($"RecreationUtility_PlayerPropose: event [{Event_PlayerProposeActivity}] invalid or missing");
            return null;
        }

        ev.Targets["target"] = new List<Character_Trainable>() { npc };
        ev.displayOverride = true;

        ev.AppendStrings["activityName"] = new List<string>() { state.proposal.displayName };
        ev.AppendStrings["venueName"] = new List<string>() { state.proposal.venueName };
        ev.AppendStrings["timeText"] = new List<string>() { state.slot.Label };

        if (isExtra) ev.AppendStrings["isExtraInvitee"] = new List<string>() { "1" };

        // List of other invited people (excluding player and npc) for narration
        var othersNames = new List<string>();
        for (int i = 0; i < state.allParticipants.Count; i++)
        {
            var c = state.allParticipants[i];
            if (c != null && c != state.player && c != npc) othersNames.Add(c.FirstName);
        }
        if (othersNames.Count > 0)
        {
            string sep = LocalizeDictionary.QueryThenParse("event_heldMembership_separator");
            ev.AppendStrings["hasExtraInvitees"] = new List<string>() { "1" };
            ev.AppendStrings["extraNames"] = new List<string>() { string.Join(sep, othersNames) };
        }

        string actID = string.IsNullOrEmpty(state.proposal.activityID) ? state.proposal.sourceKey : state.proposal.activityID;

        ev.FunctionCalls["checkAccept"] = new List<Action>()
        {
            () =>
            {
                var sessionForCheck = state.session ?? state.proposal.existingSession ?? BuildPreviewSession(state.player, state.proposal, state.slot);
                var ctx = BuildInviteContextForProposal(sessionForCheck, state.player, npc, state.allParticipants);
                bool accepted = npc.AcceptSession(sessionForCheck, ctx);

                DetermineAcceptanceReason(npc, state.player, state.allParticipants, out bool becauseOfOther, out var reasonChara);
                if (reasonChara != null) ev.Targets["reasonTarget"] = new List<Character_Trainable>() { reasonChara };

                if (accepted)
                {
                    ev.AppendStrings["accepted"] = new List<string>() { "1" };
                    if (becauseOfOther)
                    {
                        ev.AppendStrings["acceptReason_other"] = new List<string>() { "1" };
                        ev.AppendStrings["kojoSpecificKey"] = new List<string>() { $"PlayerActivityInvite_AcceptOther_{actID}" };
                        ev.AppendStrings["kojoGenericKey"] = new List<string>() { "PlayerActivityInvite_AcceptOther" };
                    }
                    else
                    {
                        ev.AppendStrings["acceptReason_player"] = new List<string>() { "1" };
                        ev.AppendStrings["kojoSpecificKey"] = new List<string>() { $"PlayerActivityInvite_Accept_{actID}" };
                        ev.AppendStrings["kojoGenericKey"] = new List<string>() { "PlayerActivityInvite_Accept" };
                    }
                }
                else
                {
                    ev.AppendStrings["refused"] = new List<string>() { "1" };
                    ev.AppendStrings["kojoSpecificKey"] = new List<string>() { $"PlayerActivityInvite_Refuse_{actID}" };
                    ev.AppendStrings["kojoGenericKey"] = new List<string>() { "PlayerActivityInvite_Refuse" };
                }
            }
        };

        ev.FunctionCalls["commitAccept"] = new List<Action>()
        {
            () =>
            {
                if (!isExtra)
                {
                    CommitMainTargetAccept(state);
                    // Queue preconstructed extra invitee events immediately
                    if (extraEventsToQueue != null && extraEventsToQueue.Count > 0 && scr_UpdateHandler.current != null)
                    {
                        for (int i = 0; i < extraEventsToQueue.Count; i++)
                        {
                            if (!scr_UpdateHandler.current.EventHandler.StartEvent(extraEventsToQueue[i], false))
                            {
                                state.remainingExtraEvents--;
                            }
                        }
                    }
                    if (state.remainingExtraEvents <= 0) FinalizeProposal(state);
                }
                else
                {
                    CommitExtraTargetAnswer(state, npc, accepted: true);
                    state.remainingExtraEvents--;
                    if (state.remainingExtraEvents <= 0) FinalizeProposal(state);
                }
            }
        };

        ev.FunctionCalls["commitRefuse"] = new List<Action>()
        {
            () =>
            {
                if (!isExtra)
                {
                    state.player.FactionManager?.AddInviteRefusal(npc.RefID);
                }
                else
                {
                    CommitExtraTargetAnswer(state, npc, accepted: false);
                    state.remainingExtraEvents--;
                    if (state.remainingExtraEvents <= 0) FinalizeProposal(state);
                }
            }
        };

        return ev;
    }

    static void CommitMainTargetAccept(ProposalExecutionState state)
    {
        var player = state.player;
        var target = state.mainTarget;
        var proposal = state.proposal;
        var slot = state.slot;
        var pf = player.FactionManager;
        if (pf == null) return;

        RecreationGroup g = null;

        if (proposal.existingSession != null)
        {
            g = proposal.existingSession;
            state.wasAlreadyResolved = g.resolved;
            // Ensure player is attending (for Category 2 Time-Sensitive offers where player wasn't attending yet)
            var pm = g.FindMember(player.RefID);
            if (pm == null || !pm.IsAttending)
            {
                if (UsesGroupInvites(g)) EnsurePlayerInviteGroup(g, player, state.allParticipants);
                PlayerJoinSession(g);
            }
            else if (UsesGroupInvites(g))
            {
                EnsurePlayerInviteGroup(g, player, state.allParticipants);
            }
        }
        else if (proposal.existingSoloBooking != null)
        {
            var b = proposal.existingSoloBooking;
            if (proposal.isTargetOwnedExisting)
            {
                // Target owns this solo booking: promote it into a session hosted by target with player joining
                PlayerJoinSolo(target, b);
                g = b.Session;
                state.wasAlreadyResolved = g != null && g.resolved;
            }
            else
            {
                var spec = ResolveSpec(SpecRefFor(pf, b));
                var vis = EffectiveVisibility(spec, b);
                if (TryHostSession(pf, b, spec, vis, true, target) && b.Session != null)
                {
                    g = b.Session;
                    state.wasAlreadyResolved = false;
                }
            }
        }
        else
        {
            g = CreatePlayerHostedSession(player, proposal, slot);
            state.wasAlreadyResolved = false;
        }

        if (g == null)
        {
            Debug.LogWarning($"RecreationUtility_PlayerPropose: failed to create/resolve session for {proposal.displayName}");
            return;
        }

        state.session = g;

        // Add extra targets as Invited now so live context reflects everyone invited
        for (int i = 0; i < state.extraTargets.Count; i++)
        {
            var extra = state.extraTargets[i];
            if (extra != null && g.FindMember(extra.RefID) == null)
                InviteMember(g, extra, ResolveRoleID(g, player, extra), RecreationMemberOrigin.Scope, player.RefID);
        }

        // Confirm main target onto the session
        ConfirmNpcOntoSession(g, player, target);
    }

    static RecreationGroup CreatePlayerHostedSession(Character_Trainable player, PlayerActivityProposal proposal, PlayerProposalSlot slot)
    {
        var pf = player.FactionManager;
        var act = proposal.activity;
        var venue = scr_System_CampaignManager.current.FindFactionByID(proposal.factionID);
        if (pf == null || act == null || venue == null) return null;

        string media = act.requireMedia != null ? PickMedia(venue, act) : "";
        string actingMemberType = (proposal.category == PlayerProposalCategory.HomePlayer || proposal.category == PlayerProposalCategory.HomeTarget)
            ? "" : (proposal.requiredMemberTypeID ?? "");

        var booking = RecreationBooking.Create(slot.day, slot.startHour, slot.hours, proposal.factionID, act.workModule,
            proposal.source, proposal.sourceKey, actingMemberType, locked: false, activityID: proposal.activityID,
            forbidCancel: act.forbidCancel);
        if (booking == null) return null;
        booking.mediaItemID = media;

        if (!TrySelectActivityRoom(act, venue, booking.AbsStart, booking.AbsEnd, player, null, booking, media, out var plannedRoom))
            return null;

        // Displace any movable bookings on player (only same-day/time/cooldown conflicts, not future-day repeats)
        List<RecreationBooking> conflicts;
        playerProposalAdvanceWaiver++;
        try { conflicts = FindBookingConflicts(pf, booking); }
        finally { playerProposalAdvanceWaiver--; }
        if (conflicts.Count == 0 ? !pf.AddBooking(booking, false) : !pf.TryReplaceRecreationBookings(booking, conflicts, null))
            return null;
        foreach (var c in conflicts) TryReschedule(pf, c, CancelReason.Displaced);

        var spec = act.invite ?? RecreationInviteSpec.Default;
        var g = new RecreationGroup()
        {
            hostRef = player.RefID,
            day = slot.day,
            startHour = slot.startHour,
            hours = slot.hours,
            factionID = proposal.factionID,
            source = proposal.source,
            sourceKey = proposal.sourceKey,
            activityID = proposal.activityID,
            memberTypeID = actingMemberType,
            workModule = booking.workModule,
            forbidCancel = booking.forbidCancel,
            specRef = SpecRefFor(pf, booking),
            minParticipants = Math.Max(1, spec.minParticipants),
            visibility = RecreationVisibility.Private,
            mediaItemID = media,
        };

        g.setupDepth++;
        Sessions.Add(g);
        g.members.Add(new RecreationGroupMember()
        {
            charaRef = player.RefID,
            roleID = HostRoleID,
            origin = RecreationMemberOrigin.Host,
            considered = true,
            state = RecreationMemberState.Attending,
        });
        booking.isSessionBooking = true;
        booking.Session = g;
        booking.roleID = HostRoleID;
        pf.PushSession(g);
        g.setupDepth--;

        RememberActivityRoom(g, plannedRoom);
        pf.RefreshSchedule();
        return g;
    }

    static void CommitExtraTargetAnswer(ProposalExecutionState state, Character_Trainable npc, bool accepted)
    {
        var g = state.session;
        if (g == null || npc == null) return;
        if (accepted)
        {
            ConfirmNpcOntoSession(g, state.player, npc);
        }
        else
        {
            var m = g.FindMember(npc.RefID);
            if (m != null)
            {
                m.considered = true;
                m.state = RecreationMemberState.Refused;
                m.reason = "refused";
            }
            npc.FactionManager?.DropSession(g);
            state.player.FactionManager?.AddInviteRefusal(npc.RefID);
        }
    }

    static void ConfirmNpcOntoSession(RecreationGroup g, Character_Trainable inviter, Character_Trainable npc)
    {
        var f = npc?.FactionManager;
        if (g == null || f == null) return;

        var m = g.FindMember(npc.RefID);
        if (m == null)
        {
            string roleID = ResolveRoleID(g, inviter, npc);
            InviteMember(g, npc, roleID, RecreationMemberOrigin.Scope, inviter.RefID);
            m = g.FindMember(npc.RefID);
        }
        if (m == null || m.IsAttending) return;

        m.considered = true;
        if (m.state == RecreationMemberState.Blocked || m.state == RecreationMemberState.Declined || m.state == RecreationMemberState.Refused)
        {
            m.state = RecreationMemberState.Invited;
            m.reason = "";
            m.failedCheck = "";
        }

        playerProposalAdvanceWaiver++;
        try
        {
            if (TryConfirm(f, g, m, int.MaxValue, forced: true))
            {
                f.RefreshSchedule();
            }
            else
            {
                Debug.LogWarning($"RecreationUtility_PlayerPropose: ConfirmNpcOntoSession failed for {npc.FirstName} on {g.Label} (state={m.state}, reason={m.reason})");
            }
        }
        finally
        {
            playerProposalAdvanceWaiver--;
        }
    }

    static void FinalizeProposal(ProposalExecutionState state)
    {
        if (state.finalized || state.session == null) return;
        state.finalized = true;
        var g = state.session;

        BeginAnnounceScope(displayOverride: true);
        try
        {
            if (!g.resolved)
            {
                ResolveSession(g);
            }
            else
            {
                // Already-resolved session (existing / posted offer): explicitly print updated activity config
                RefreshValidity(g);
                var participants = g.AttendingCharas();
                AnnounceSession(g, ActivityNoticeKind.Confirmed, CancelReason.None, participants, householdForced: true);
                NotifyActivityChanged(g);
            }
        }
        finally
        {
            EndAnnounceScope(displayOverride: true);
        }
    }

    static void EnsurePlayerInviteGroup(RecreationGroup g, Character_Trainable player, List<Character_Trainable> allParticipants)
    {
        if (g == null || player == null) return;
        string key = "player_invite:" + player.RefID;
        var group = g.FindInviteGroup(key);
        if (group == null)
        {
            group = new RecreationInviteGroup() { id = g.nextInviteGroupId++, key = key };
            g.inviteGroups.Add(group);
        }
        AddOnce(group.inviterRefs, player.RefID);
        AddOnce(group.memberRefs, player.RefID);
        if (allParticipants != null)
        {
            for (int i = 0; i < allParticipants.Count; i++)
                if (allParticipants[i] != null) AddOnce(group.memberRefs, allParticipants[i].RefID);
        }
    }

    static string ResolveRoleID(RecreationGroup g, Character_Trainable inviter, Character_Trainable target)
    {
        var spec = ResolveSpec(g.specRef);
        return ResolveTargetRoleForSession(g, spec, inviter, target, out _);
    }

    // ---------------- World / Faction Helpers ---------------- //

    static List<WorldPlan> GetPlayerWorlds(Character_Trainable player)
    {
        var campaign = scr_System_CampaignManager.current;
        var worlds = new List<WorldPlan>();
        if (campaign == null) return worlds;

        var room = campaign.Map?.FindRoomByChara(player.RefID);
        var currentFaction = room?.FactionOwner?.FactionOwnerRoot;
        if (currentFaction != null)
        {
            var found = campaign.FindWorldsContainingFaction(currentFaction.ID);
            if (found != null) worlds.AddRange(found);
        }
        if (worlds.Count == 0 && player.FactionManager?.Faction_Home != null)
        {
            var found = campaign.FindWorldsContainingFaction(player.FactionManager.Faction_Home.ID);
            if (found != null) worlds.AddRange(found);
        }
        if (worlds.Count == 0)
        {
            foreach (var w in campaign.GetLoadedWorldPlans())
                if (w != null && !worlds.Contains(w)) worlds.Add(w);
        }
        return worlds;
    }

    static bool FactionInWorlds(Manageable faction, List<WorldPlan> worlds)
    {
        if (faction == null || worlds == null || worlds.Count == 0) return true;
        string rootID = faction.FactionOwnerRoot != null ? faction.FactionOwnerRoot.ID : faction.ID;
        for (int i = 0; i < worlds.Count; i++)
        {
            var w = worlds[i];
            if (w?.initializeFactions != null && (w.initializeFactions.ContainsKey(faction.ID) || w.initializeFactions.ContainsKey(rootID)))
                return true;
        }
        return false;
    }

    static List<Manageable> CollectWorldFactions(Character_Trainable player, List<WorldPlan> worlds)
    {
        var result = new List<Manageable>();
        var seen = new HashSet<string>();
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return result;

        for (int i = 0; i < worlds.Count; i++)
        {
            var w = worlds[i];
            if (w?.initializeFactions == null) continue;
            foreach (var factionID in w.initializeFactions.Keys)
            {
                if (!seen.Add(factionID)) continue;
                var f = campaign.FindFactionByID(factionID);
                if (f != null) result.Add(f);
            }
        }

        // Also include player's own recreation/work factions in case any aren't listed on initializeFactions
        var pf = player.FactionManager;
        if (pf != null)
        {
            foreach (var f in pf.RecreationFactions) if (f != null && seen.Add(f.ID)) result.Add(f);
            foreach (var f in pf.WorkFactions) if (f != null && seen.Add(f.ID)) result.Add(f);
        }
        return result;
    }
}
