using System;
using System.Collections.Generic;

/// <summary>
/// Sex scenes disturb sleepers (Docs/Heat/Plan_HeatApproach.md §10, user 2026-12-10). A sex scene starting
/// (scr_System_CampaignManager.Register) signals its location - the rooms sharing its room's FactionOwner - once: whoever
/// is awake hears it then (the player: a veiled notice; an awake animal needs nothing, its heat node finds her), a sleeper
/// it concerns - the player, or an animal attracted to someone in the scene - queues the scene
/// (Character_Trainable.PendingDisturbances). Each sleep tick checks for light sleep (浅眠, chara_status_sleeping variant 1);
/// once in it, while a queued scene still runs, the sleeper reacts: an animal queues a wake-up a random 10-40 min later
/// (DisturbWakeAt; its tree's heat node then sends it to her), the player is asked whether to get up (the same delayed
/// wake-up). Waking up for any reason ends the queue - the player is told if a queued scene is still going on.
/// </summary>
public static class SleepDisturbanceUtility
{
    public const string EventID_Disturbance = "OnSexDisturbance";
    public const int WakeDelayMinMinutes = 10;
    public const int WakeDelayMaxMinutes = 40;
    const int LightSleepVariant = 1;

    static bool IsAnimal(Character_Trainable c) => c?.Race != null && c.Race.RaceType.Contains("animal");

    /// <summary>
    /// 浅眠: the sleeping status' live severity falls in its variant 1 band. Computed from Severity, not SeverityIndex - the
    /// sine variation moves severity every tick without refreshing the cached index.
    /// </summary>
    public static bool IsLightSleep(Status_Instance sleeping)
    {
        var variants = sleeping?.BaseRef?.variants;
        if (variants == null || variants.Count <= LightSleepVariant) return false;
        double severity = Math.Round(sleeping.Severity, 1);
        return severity > variants[LightSleepVariant - 1].threshold && severity <= variants[LightSleepVariant].threshold;
    }

    static Job_Sex_Group RunningScene(int sceneRef)
    {
        var scene = scr_System_CampaignManager.current?.FindJobInstanceByID(sceneRef) as Job_Sex_Group;
        return scene == null || scene.IsEnded ? null : scene;
    }

    static bool AttractedToAnyone(Character_Trainable c, Job_Sex_Group scene)
    {
        var campaign = scr_System_CampaignManager.current;
        var refs = scene.actorRefID;
        for (int i = 0; i < refs.Count; i++)
        {
            var actor = campaign?.FindInstanceByID(refs[i]);
            if (actor != null && actor != c && Character_Relationship.IsSexuallyAttractedTo(c, actor)) return true;
        }
        return false;
    }

    /// <summary> c in scene's room and in sight of its scope - Map.UpdateRoom's encounter shows it to c </summary>
    static bool CanSeeScene(Character_Trainable c, Job_Sex_Group scene)
    {
        return c.CurrentRoom != null && c.CurrentRoom == scene.ParentRoom && MapUtility.CanSeeScope(c.ScopeRef, scene.ScopeRef);
    }

    // ---------------- the signal ---------------- //

    /// <summary>
    /// scr_System_CampaignManager.Register (main thread, new scenes only): everyone in the scene's location who is not in
    /// it receives the signal once. The player asleep: queued, wherever it is. Awake: the veiled notice now, unless it can
    /// see the scene (same room, CanSeeScene) - the encounter shows it then. An
    /// animal asleep and attracted to someone in it: queued.
    /// </summary>
    public static void Emit(Job_Sex_Group scene)
    {
        var sceneRoom = scene?.ParentRoom;
        var location = sceneRoom?.FactionOwner;
        var floors = location?.ManagedFloors;
        if (floors == null || scene.IsEnded) return;
        var player = scr_System_CampaignManager.current?.Player;
        for (int f = 0; f < floors.Count; f++)
        {
            var rooms = floors[f]?.rooms;
            if (rooms == null) continue;
            for (int r = 0; r < rooms.Count; r++)
            {
                var room = rooms[r];
                if (room == null || !ReferenceEquals(room.FactionOwner, location)) continue;
                var occupants = room.RoomChara;
                for (int i = 0; i < occupants.Count; i++)
                {
                    var c = occupants[i];
                    if (c?.Stats == null || c.IsDormant || scene.actorRefID.Contains(c.RefID)) continue;
                    if (c == player)
                    {
                        // asleep: queued wherever it is - beside the scene too, its light sleep still asks
                        if (c.isSleeping) Enqueue(c, scene);
                        // awake in its room and able to see it the player gets the encounter, no need to hear it - not
                        // from behind a stall door (Map.UpdateRoom's encounter needs MapUtility.CanSee)
                        else if (!CanSeeScene(c, scene)) StartPlayerEventLater(c, "notice_awake");
                    }
                    else if (c.isSleeping && IsAnimal(c) && AttractedToAnyone(c, scene)) Enqueue(c, scene);
                }
            }
        }
    }

    /// <summary> a new scene re-opens the player's question (React keeps DisturbReactQueued set after asking) </summary>
    static void Enqueue(Character_Trainable c, Job_Sex_Group scene)
    {
        if (c.PendingDisturbances.Contains(scene.RefID)) return;
        c.PendingDisturbances.Add(scene.RefID);
        if (c == scr_System_CampaignManager.current?.Player) c.DisturbReactQueued = false;
    }

    // ---------------- sleepers ---------------- //

    /// <summary>
    /// The sleep tick (Character_StatsManager.UpdateTimeMinute, possibly the parallel pass): a sleeper with queued scenes
    /// that is in light sleep hands itself to the main thread (React) - once until React has run (DisturbReactQueued).
    /// </summary>
    public static void OnSleepTick(Character_Trainable c, Status_Instance sleeping)
    {
        if (c == null || c.PendingDisturbances.Count == 0 || c.DisturbReactQueued || c.DisturbWakeAt >= 0) return;
        if (!IsLightSleep(sleeping)) return;
        c.DisturbReactQueued = true;
        scr_UpdateHandler.current?.AddEventCallback(() => React(c));
    }

    /// <summary>
    /// main thread, c in light sleep with queued scenes: ended ones drop out. With one still running: the animal queues its
    /// wake-up (if still attracted to someone in it) and its queue ends; the player is asked and keeps the queue for the
    /// wake-up message (OnWokeUp) - DisturbReactQueued stays set, so the player is asked once until a new scene is queued.
    /// Nothing running: the queue ends.
    /// </summary>
    static void React(Character_Trainable c)
    {
        if (c == null) return;
        bool isPlayer = c == scr_System_CampaignManager.current?.Player;
        if (c.Stats == null || !c.isSleeping || c.DisturbWakeAt >= 0) { c.DisturbReactQueued = false; return; }
        Job_Sex_Group running = null;
        bool attracted = false;
        for (int i = c.PendingDisturbances.Count - 1; i >= 0; i--)
        {
            var scene = RunningScene(c.PendingDisturbances[i]);
            if (scene == null) { c.PendingDisturbances.RemoveAt(i); continue; }
            running ??= scene;
            if (!isPlayer && !attracted) attracted = AttractedToAnyone(c, scene);
        }
        if (running != null && isPlayer)
        {
            StartPlayerEvent(c, "light_q");
            return;
        }
        c.PendingDisturbances.Clear();
        c.DisturbReactQueued = false;
        if (attracted) QueueWake(c);
    }

    /// <summary> c wakes WakeDelayMin-MaxMinutes from now (DisturbWakeAt, checked by the sleep tick); nothing if it wakes sooner anyway </summary>
    static bool QueueWake(Character_Trainable c)
    {
        var sleeping = c?.Stats?.GetStatusByStringMatch(StatsUtility.Status_Sleeping);
        if (sleeping == null || sleeping.duration <= 0) return false;
        int delay = UnityEngine.Random.Range(WakeDelayMinMinutes, WakeDelayMaxMinutes + 1);
        if (delay >= sleeping.duration) return false;
        c.DisturbWakeAt = sleeping.duration - delay;
        return true;
    }

    /// <summary>
    /// The sleep tick reached DisturbWakeAt: an NPC's sleep is interrupted (DisruptSleep - its tree runs again, the heat
    /// node first); the player's goes through OnSexDisturbance (woke_branch) so the wake shows.
    /// </summary>
    public static void OnDisturbWake(Character_Trainable c)
    {
        var update = scr_UpdateHandler.current;
        if (c == null || update == null) return;
        update.AddEventCallback(() =>
        {
            if (!c.isSleeping) return;
            if (c != scr_System_CampaignManager.current?.Player) c.DisruptSleep();
            else StartPlayerEvent(c, "woke_branch");
        });
    }

    /// <summary>
    /// Character_Trainable.ApplyWakeup, any wake-up: the queue ends. The player is told if a queued scene still runs out of
    /// its sight - one it can see is the wake-up encounter's (deferred to the main thread - a natural wake-up comes from
    /// the stats tick).
    /// </summary>
    public static void OnWokeUp(Character_Trainable c)
    {
        if (c == null) return;
        c.DisturbWakeAt = -1;
        c.DisturbReactQueued = false;
        if (c.PendingDisturbances.Count == 0) return;
        var queued = new List<int>(c.PendingDisturbances);
        c.PendingDisturbances.Clear();
        if (c != scr_System_CampaignManager.current?.Player) return;
        scr_UpdateHandler.current?.AddEventCallback(() =>
        {
            for (int i = 0; i < queued.Count; i++)
            {
                var scene = RunningScene(queued[i]);
                // one it can see: the wake-up's encounter shows it (Map.MarkCharaWakeupDirty), not told twice
                if (scene == null || CanSeeScene(c, scene)) continue;
                StartPlayerEvent(c, "notice_woke");
                return;
            }
        });
    }

    // ---------------- the player's event ---------------- //

    static void StartPlayerEventLater(Character_Trainable player, string label)
    {
        scr_UpdateHandler.current?.AddEventCallback(() => StartPlayerEvent(player, label));
    }

    static void StartPlayerEvent(Character_Trainable player, string label)
    {
        var handler = scr_UpdateHandler.current?.EventHandler;
        if (handler == null) return;
        var ev = new EventInstance(player, EventID_Disturbance, "", immediateInit: false);
        ev.displayOverride = true;
        ev.LoadNext(EventID_Disturbance, label);
        if (ev.isValid) handler.StartEvent(ev, false);
    }

    /// <summary> SleepSexAction disturb_queue_wake: the player chose to get up - after a random delay (OnDisturbWake) </summary>
    public static bool PlayerQueueWake(EventInstance ev)
    {
        var player = ev?.Self;
        if (player == null || !player.isSleeping || player.DisturbWakeAt >= 0) return false;
        return QueueWake(player);
    }

    /// <summary>
    /// SleepSexAction disturb_wake: the player's queued wake-up point - the sleep is interrupted. It runs inside the update
    /// loop that was sized on the rest of the sleep (ExistPlayerPackage), so that loop stops after this minute instead of
    /// running time on to the sleep's original end.
    /// </summary>
    public static bool PlayerWake(EventInstance ev)
    {
        var player = ev?.Self;
        if (player == null || !player.isSleeping) return false;
        player.DisruptSleep(ev);
        scr_UpdateHandler.current?.NotifyPlayerPackageInterrupted();
        return true;
    }
}
