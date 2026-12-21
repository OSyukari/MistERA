using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>A live duel lends one physical monster to a player scene. Ownership stays with the roster.</summary>
[JsonObject(MemberSerialization.OptIn)]
public sealed class EraDuelTouch
{
    const string Summon = "EraDuelTouch_Summon", Dismiss = "EraDuelTouch_Dismiss";
    [JsonProperty] int guest = -1, source = -1, scene = -1;
    [JsonProperty] bool ended, returned;
    [JsonIgnore] Action resume;
    static Action resumeAfterLoad;

    public static bool Active => scr_System_CampaignManager.current?.DuelTouch != null;
    public static void BindReturn(Action onReturn) => resumeAfterLoad = onReturn;
    public static void UnbindReturn(Action callback)
    {
        if (resumeAfterLoad == callback) resumeAfterLoad = null;
    }

    internal static bool IsGuest(Character_Trainable actor) =>
        actor != null && actor.isTemporaryActor && InvolvesGuest(actor.RefID);

    internal static bool InvolvesGuest(int first, int second = -1)
    {
        var state = scr_System_CampaignManager.current?.DuelTouch;
        return state != null && state.guest >= 0 && (state.guest == first || state.guest == second);
    }

    // First-experience memories outlive the physical card and its recyclable campaign reference.
    internal static int MemoryPartner(int actor)
    {
        var state = scr_System_CampaignManager.current?.DuelTouch;
        return state != null && actor >= 0 && actor == state.guest ? state.source : actor;
    }

    static bool Live(scr_System_CampaignManager campaign) =>
        campaign.ActiveOcgDuelHost is { Transient: false, RestoreFailed: false, Finished: false }
        && campaign.ActiveOcgRoster != null;

    // Hover checks resolve the represented identity without creating a physical copy.
    public static bool CanStart(Character_Trainable candidate)
    {
        var campaign = scr_System_CampaignManager.current;
        var updater = scr_UpdateHandler.current;
        if (candidate == null || campaign == null || Active || !Live(campaign) ||
            scr_System_CentralControl.current == null || scr_System_CentralControl.current.isSafeMode ||
            updater == null || updater.Updating || updater.EventHandler.Active ||
            campaign.FindInstanceByID(candidate.RefID) != candidate) return false;
        var player = campaign.Player;
        var room = player?.CurrentRoom;
        if (room == null || player.CurrentJob is Job_Sex_Group ||
            !campaign.CanStartSexJob(room, player.ScopeRef, out _)) return false;
        // The incoming body needs a new place even if its represented identity already occupies one.
        return player.ScopeRef < 0 || player.FurnitureLocation != null &&
            FurnitureOccupancyUtility.HasRoomFor(player.FurnitureLocation, -1);
    }

    public static bool TryStart(Character_Trainable body, Action onReturn)
    {
        if (onReturn == null || !CanStart(body)) return false;
        var campaign = scr_System_CampaignManager.current;
        var player = campaign.Player;
        if (body == player || !body.isTemporaryActor || !campaign.ActiveOcgRoster.Owns(body.RefID) ||
            !body.DuelSourceRef.HasValue || body.DuelIdentity == null || body.DuelIdentity.RefID != body.DuelSourceRef ||
            body.CurrentRoom != campaign.TemporaryRoom || body.CurrentJob != null ||
            scr_System_Serializer.current?.GetEventByID(Summon) == null ||
            scr_System_Serializer.current.GetEventByID(Dismiss) == null) return false;

        var state = new EraDuelTouch { guest = body.RefID, source = body.DuelSourceRef.Value, resume = onReturn };
        campaign.DuelTouch = state;
        bool started = false;
        try
        {
            var room = player.CurrentRoom;
            campaign.MoveCharacterTo(body, room, true);
            if (player.ScopeRef >= 0 && !FurnitureOccupancyUtility.Enter(body, player.FurnitureLocation, OccupancyReason.Enter))
                return false;
            if (player.CurrentRoom != room || body.CurrentRoom != room || player.ScopeRef != body.ScopeRef ||
                !campaign.CanStartSexJob(room, player.ScopeRef, out _)) return false;
            var job = new Job_Sex_Group(new List<int> { player.RefID, body.RefID }, room)
            {
                initiatorRef = player.RefID, invitedActorRef = body.RefID,
                onJobEndEventID = Dismiss, onJobEndEventLabel = "start"
            };
            try { if (campaign.Register(job) < 0) return false; }
            finally { state.scene = job.RefID; }
            if (!state.Together(campaign, body) || !Narrate(player, body, Summon)) return false;
            campaign.ChangeCurrentTarget_Training(body.RefID);
            campaign.StartCoroutine(state.Watch(campaign));
            started = true;
            return true;
        }
        finally
        {
            if (!started && campaign.DuelTouch == state) Cancel();
        }
    }

    static bool Narrate(Character_Trainable player, Character_Trainable body, string id)
    {
        if (scr_System_Serializer.current?.GetEventByID(id) == null) return false;
        var manager = scr_UpdateHandler.current.EventHandler;
        var ev = new EventInstance(player, id, "start", immediateInit: false) { displayOverride = true };
        ev.Targets["guest"] = new List<Character_Trainable> { body };
        ev.LoadNext(id, "start");
        if (!ev.isValid || !manager.StartEvent(ev, false)) return false;
        // The pause minute drains the summon event, like an OnDialogue option.
        // Dismissal can also run outside an update.
        if (id == Dismiss) manager.Run();
        return true;
    }

    Job_Sex_Group Scene(scr_System_CampaignManager campaign)
    {
        var job = scene < 0 ? null : campaign.FindJobInstanceByID(scene, false) as Job_Sex_Group;
        return job?.onJobEndEventID == Dismiss && job.invitedActorRef == guest ? job : null;
    }

    Character_Trainable Guest(scr_System_CampaignManager campaign)
    {
        var actor = campaign.FindInstanceByID(guest);
        return actor != null && actor.isTemporaryActor && actor.DuelSourceRef == source ? actor : null;
    }

    bool Together(scr_System_CampaignManager campaign, Character_Trainable body)
    {
        var job = Scene(campaign);
        var player = campaign.Player;
        return job != null && !job.IsEnded && player != null && body != null &&
            player.CurrentJob == job && body.CurrentJob == job &&
            player.CurrentRoom == job.ParentRoom && body.CurrentRoom == job.ParentRoom &&
            player.ScopeRef == job.ScopeRef && body.ScopeRef == job.ScopeRef;
    }

    internal static bool SceneEnded(Job_Sex_Group job)
    {
        if (job.onJobEndEventID != Dismiss) return false;
        var state = scr_System_CampaignManager.current?.DuelTouch;
        if (state != null && state.scene == job.RefID && state.guest == job.invitedActorRef) state.ended = true;
        return true;
    }

    internal void Restore(scr_System_CampaignManager campaign)
    {
        // DuelIdentity is runtime-only. Never bind a practice copy to a campaign resident on reload.
        var body = Guest(campaign);
        var identity = campaign.FindInstanceByID(source);
        if (!Live(campaign) || body == null || identity == null || !campaign.ActiveOcgRoster.Owns(guest) ||
            (campaign.ActiveOcgRoster.Isolated && !campaign.ActiveOcgRoster.Owns(source)))
        {
            Cancel();
            return;
        }
        RebindBody(campaign.ActiveOcgRoster, body, identity);
        campaign.StartCoroutine(Watch(campaign, true));
    }

    static void RebindBody(MistEra.Duels.EraDuelRoster roster, Character_Trainable body, Character_Trainable identity)
    {
        body.DuelIdentity = identity;
        roster.SetOcgArousal(body, body.IsDuelAroused);
    }

    // The normal EndJob path may run during an update. Wait for the serial drain, including
    // each participant's end summary, before moving the guest or resuming the board.
    IEnumerator Watch(scr_System_CampaignManager campaign, bool restoreSelection = false)
    {
        while (true)
        {
            yield return null;
            if (campaign != scr_System_CampaignManager.current || campaign.DuelTouch != this) yield break;
            var updater = scr_UpdateHandler.current;
            if (campaign.ActivityLifecycleLoading || scr_System_LoadingScreen.IsLoading() ||
                updater == null || updater.Updating) continue;
            // A departure outside the minute loop queues its summary with StartEvent(false).
            // Run starts only idle entries and never answers a waiting choice.
            if (updater.EventHandler.Active)
            {
                if (ended && campaign.CurrentViewMode == ViewMode.View_Room)
                    campaign.ChangeCurrentViewMode(ViewMode.View_Logs);
                updater.EventHandler.Run();
                continue;
            }
            var body = Guest(campaign);
            if (!Live(campaign) || body == null || !campaign.ActiveOcgRoster.Owns(guest))
            {
                Cancel();
                yield break;
            }
            if (!ended && Together(campaign, body))
            {
                if (restoreSelection)
                {
                    // Campaign load resets the current target to the player before the room UI is ready.
                    campaign.ChangeCurrentTarget_Training(guest);
                    restoreSelection = false;
                }
                continue;
            }
            if (!returned)
            {
                var job = Scene(campaign);
                if (job != null && !job.IsEnded) { job.EndJob(); continue; }
                ended = true;
                ReturnBody(campaign, body);
                returned = true;
                // An out-of-update departure has no update to open the log. Keep the
                // dismissal visible until the normal return to the room, before resume.
                if (campaign.CurrentViewMode == ViewMode.View_Room)
                    campaign.ChangeCurrentViewMode(ViewMode.View_Logs);
                Narrate(campaign.Player, body, Dismiss);
                continue;
            }
            var callback = resume?.Target is UnityEngine.Object target && target == null
                ? resumeAfterLoad : resume ?? resumeAfterLoad;
            if (callback == null) continue;
            campaign.DuelTouch = null;
            callback();
            yield break;
        }
    }

    static void ReturnBody(scr_System_CampaignManager campaign, Character_Trainable body)
    {
        if (body == null) return;
        if (body.CurrentJob != null) body.ChangeCurrentJob(null);
        if (campaign.CurrentTargetRef == body.RefID) campaign.ChangeCurrentTarget();
        if (body.CurrentRoom != campaign.TemporaryRoom) campaign.MoveCharacterTo(body, campaign.TemporaryRoom, true);
    }

    public static void Cancel()
    {
        var campaign = scr_System_CampaignManager.current;
        var state = campaign?.DuelTouch;
        if (state == null) return;
        campaign.DuelTouch = null;
        var job = state.Scene(campaign);
        try
        {
            if (job != null && !job.IsEnded)
            {
                // A failed restore can immediately retire the body. Do not enqueue events on a retired actor.
                if (campaign.ActivityLifecycleLoading) job.suppressEndSummary = true;
                job.EndJob();
            }
        }
        finally { ReturnBody(campaign, state.Guest(campaign)); }
    }
}
