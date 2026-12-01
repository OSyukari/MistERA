using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Dispatches an equipment request. The event's equipmentCommit callback owns the mutation.</summary>
internal static class EquipmentEventUtility
{
    internal const string LegacyUnequipEventID = "Equipment_LegacyUnequip";
    internal const string CommitCallback = "equipmentCommit";
    /// <summary>Unequip only, an item owned in the wearer's inventory: commit, then the item leaves it (DiscardToFloor).
    /// Absent otherwise (outfit pieces) - an event can branch on it with ExistCallbackID.</summary>
    internal const string DiscardCallback = "equipmentDiscard";
    /// <summary>Trash item holding a discarded piece of equipment (ItemComponent_Contents); cleaning destroys both.</summary>
    internal const string DiscardedWrapperID = "equipment_discarded";
    internal const string CommittedOutcome = "equipmentCommitted";
    internal const string FailedOutcome = "equipmentFailed";
    internal const string StaleOutcome = "equipmentStale";
    static readonly Action NoOp = () => { };
    const string ItemParam = "equipmentItem";
    const string EquipParam = "equipmentEquip";

    internal static bool IsCoolingDown(Character_Trainable wearer, string eventID)
    {
        return !string.IsNullOrEmpty(eventID)
            && scr_UpdateHandler.current?.EventHandler?.HasCooldownForSelf(eventID, wearer.RefID) == true;
    }

    /// <summary>A queued or running request of this operation on this item of the wearer - no allocation.</summary>
    internal static bool IsPending(Character_Trainable wearer, int itemRefID, bool equipping)
    {
        var events = scr_UpdateHandler.current?.EventHandler?.activeEvents;
        if (events == null || wearer == null) return false;
        for (int i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.Self != wearer) continue;
            var parameters = ev.Parameters;
            if (parameters.TryGetValue(ItemParam, out double item) && (int)item == itemRefID
                && parameters.TryGetValue(EquipParam, out double equip) && (equip != 0) == equipping) return true;
        }
        return false;
    }

    /// <summary>A worn item whose removal is decided by an event: it can't be traded away (trade would strip it
    /// without running the event).</summary>
    internal static bool IsWornWithUnequipEvent(Character_Trainable owner, Item_Instance item)
    {
        return owner?.Body != null && item != null && !string.IsNullOrEmpty(item.Comp_Equippable?.UnequipEventID)
            && owner.Body.IsEquipped(item.RefID);
    }

    /// <summary>
    /// Starts eventID on the wearer. Its equipmentCommit callback re-checks stillValid, then runs commit, and leaves
    /// one outcome callback for the event to branch on (ExistCallbackID): equipmentCommitted, equipmentFailed (the
    /// commit itself failed - the event's own failure branch decides any cooldown) or equipmentStale (the request
    /// no longer matched the world: superseded, target gone - not the wearer's failure).
    /// </summary>
    /// <summary>
    /// The item leaves its owner's inventory into a trash wrapper (DiscardedWrapperID) dropped on the room floor; the
    /// wrapper's cleanup destroys it with its contents. Call after the item came off.
    /// </summary>
    internal static void DiscardToFloor(Character_Trainable owner, Item_Instance item)
    {
        if (owner == null || item == null) return;
        owner.Inventory.Remove(item);
        var wrapper = WorldManager.Instantiate(DiscardedWrapperID);
        var holder = wrapper?.Comp_Contents;
        if (holder == null)
        {
            Debug.LogError($"EquipmentEventUtility: [{DiscardedWrapperID}] missing or without ItemComponent_Contents, [{item.DisplayName}] destroyed");
            if (wrapper != null) scr_System_CampaignManager.current.Unregister(wrapper);
            scr_System_CampaignManager.current.Unregister(item);
            return;
        }
        holder.Add(item);
        SingleUseEquipUtility.DropOnFloor(owner, wrapper);
    }

    /// <param name="itemRefID">the item the request is for; int.MinValue when it does not exist yet (tool fitting)</param>
    /// <param name="discard">unequip of an owned item: run by the equipmentDiscard callback after a successful commit</param>
    internal static bool Request(Character_Trainable wearer, string eventID, bool equipping,
        string itemName, Func<bool> stillValid, Func<bool> commit, Action<bool> finished = null,
        Character_Trainable initiator = null, int itemRefID = int.MinValue, Action discard = null)
    {
        var manager = scr_UpdateHandler.current?.EventHandler;
        if (manager == null || IsCoolingDown(wearer, eventID)) return false;
        if (itemRefID != int.MinValue && IsPending(wearer, itemRefID, equipping)) return false;
        var definition = scr_System_Serializer.current.GetEventByID(eventID);
        if (definition == null)
        {
            Debug.LogError($"Unknown equipment event [{eventID}]");
            return false;
        }
        if (manager.BlockedWithoutTargets(definition, wearer)) return false;

        bool committed = false;
        bool attempted = false;
        var instance = new EventInstance(wearer, eventID, "", immediateInit: false);
        if (!equipping && initiator != null && initiator == scr_System_CampaignManager.current.Player)
            instance.displayOverride = true;
        if (itemRefID != int.MinValue)
        {
            instance.Parameters[ItemParam] = itemRefID;
            instance.Parameters[EquipParam] = equipping ? 1 : 0;
        }
        instance.AppendStrings["item"] = new List<string> { itemName };
        instance.Targets["equipmentInitiator"] = new List<Character_Trainable> { initiator ?? wearer };
        void Run(bool discarding)
        {
            if (attempted) return;
            attempted = true;
            string outcome;
            if (wearer.Deleted || !stillValid()) outcome = StaleOutcome;
            else
            {
                committed = commit();
                if (committed && discarding) discard();
                outcome = committed ? CommittedOutcome : FailedOutcome;
            }
            instance.FunctionCalls[outcome] = new List<Action> { NoOp };
        }
        instance.FunctionCalls[CommitCallback] = new List<Action> { () => Run(false) };
        if (!equipping && discard != null) instance.FunctionCalls[DiscardCallback] = new List<Action> { () => Run(true) };
        instance.OnCompleted(() => finished?.Invoke(committed));
        instance.LoadNext(definition, "");
        if (instance.isValid && manager.StartEvent(instance, false)) return true;
        if (!instance.isValid) instance.CompleteCallbacks();
        return false;
    }
}
