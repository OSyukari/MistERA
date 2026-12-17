using System;
using System.Collections.Generic;

/// <summary>Unity-only handoff for a committed duel interaction. No planner or replay calls this.</summary>
public static class EraDuelEvents
{
    public const string EventId = "EraDuel_Interaction";

    /// <summary>
    /// True means the event was accepted, including when the participants subsequently decline.
    /// Completion can occur inline. A rejected event never invokes the callback.
    /// </summary>
    public static bool TryStart(Character_Trainable actor, Character_Trainable target, string commandId,
        Action onCompleted = null, Action<string> onLine = null, Action<string> onDebug = null)
    {
        if (actor == null || target == null || actor == target || actor.RefID == target.RefID ||
            string.IsNullOrEmpty(commandId) || !commandId.StartsWith("com_sex_", StringComparison.Ordinal))
            return false;

        var control = scr_System_CentralControl.current;
        var campaign = scr_System_CampaignManager.current;
        var manager = scr_UpdateHandler.current?.EventHandler;
        var serializer = scr_System_Serializer.current;
        if (control == null || control.isSafeMode || campaign == null || manager == null ||
            serializer == null || serializer.MasterList == null ||
            campaign.FindInstanceByID(actor.RefID) != actor || campaign.FindInstanceByID(target.RefID) != target)
            return false;

        var definition = serializer.GetEventByID(EventId);
        var command = serializer.GetByNameOrID_COM(commandId);
        if (definition == null || command == null || command.ActionPackageClass != "ActionPackage_Sex" ||
            command.ExitJobOnExecution || command.comTags.Contains("initSex")) return false;

        var ev = new EventInstance(actor, EventId, "", immediateInit: false) { displayOverride = true };
        ev.duelLine = onLine;
        ev.duelDebug = onDebug;
        ev.Targets["doer"] = new List<Character_Trainable> { actor };
        ev.Targets["receiver"] = new List<Character_Trainable> { target };
        ev.AppendStrings["duelCommand"] = new List<string> { commandId };
        ev.LoadNext(definition, "start");
        if (!ev.isValid) return false;
        if (onCompleted != null) ev.OnCompleted(onCompleted);
        if (!manager.StartEvent(ev, false)) return false;
        campaign.ChangeCurrentViewMode(ViewMode.View_Logs);
        manager.Run();
        campaign.NotifyUpdate(false);
        return true;
    }

    /// <summary>
    /// Dispatches a JSON-defined EventTrigger.OnDuelEffect event for a committed duel trigger.
    /// All duel-scoped actor lists are provided uniformly in <paramref name="duelScopes"/> so each
    /// JSON event selects and randomly picks its own participants via TargetValidators (ScopeWithinRef).
    /// </summary>
    public static bool TryStartTrigger(Character_Trainable selfActor,
        Dictionary<string, List<Character_Trainable>> duelScopes,
        Dictionary<string, List<string>> appendStrings,
        Action onCompleted = null, Action<string> onLine = null, Action<string> onDebug = null,
        bool allowSafeMode = false)
    {
        if (selfActor == null || duelScopes == null || appendStrings == null) return false;

        var control = scr_System_CentralControl.current;
        var campaign = scr_System_CampaignManager.current;
        var manager = scr_UpdateHandler.current?.EventHandler;
        var serializer = scr_System_Serializer.current;
        if (control == null || (!allowSafeMode && control.isSafeMode) || campaign == null || manager == null ||
            serializer == null || serializer.MasterList == null ||
            campaign.FindInstanceByID(selfActor.RefID) != selfActor)
            return false;

        var candidates = serializer.MasterList.Events.GetByTrigger(EventTrigger.OnDuelEffect);
        if (candidates == null || candidates.Count == 0) return false;

        EventInstance best = null;
        int bestPriority = int.MinValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            var def = candidates[i];
            if (def == null) continue;
            if (best != null && def.priority < bestPriority) continue;

            var ev = new EventInstance(selfActor, def.ID, "", immediateInit: false) { displayOverride = true };
            ev.duelLine = onLine;
            ev.duelDebug = onDebug;
            foreach (var kv in duelScopes)
            {
                if (kv.Value != null && kv.Value.Count > 0)
                    ev.Targets[kv.Key] = new List<Character_Trainable>(kv.Value);
            }
            foreach (var kv in appendStrings)
            {
                if (kv.Value != null && kv.Value.Count > 0)
                    ev.AppendStrings[kv.Key] = new List<string>(kv.Value);
            }
            ev.LoadNext(def, "start");
            if (!ev.isValid) continue;
            if (best == null || def.priority > bestPriority)
            {
                best = ev;
                bestPriority = def.priority;
            }
        }

        if (best == null) return false;
        if (onCompleted != null) best.OnCompleted(onCompleted);
        if (!manager.StartEvent(best, false)) return false;
        campaign.ChangeCurrentViewMode(ViewMode.View_Logs);
        manager.Run();
        campaign.NotifyUpdate(false);
        return true;
    }
}
