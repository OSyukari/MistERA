using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Dispatches an equipment request. The event's equipmentCommit callback owns the mutation.</summary>
internal static class EquipmentEventUtility
{
    internal const string LegacyUnequipEventID = "Equipment_LegacyUnequip";
    internal const string SelectEquipSlotEventID = "Equipment_SelectEquipSlot";
    internal const string ConfigDeviceEventID = "Equipment_ConfigDevice";
    internal const string CommitCallback = "equipmentCommit";
    /// <summary>Unequip only, an item owned in the wearer's inventory: commit, then the item leaves it (DiscardToFloor).
    /// Absent otherwise (outfit pieces) - an event can branch on it with ExistCallbackID.</summary>
    internal const string DiscardCallback = "equipmentDiscard";
    /// <summary>Unequip only, an owned item when the wearer's current room has a faction owner: commit, then move the
    /// item into that faction's inventory (TransferToLocationFaction). Absent otherwise.</summary>
    internal const string TransferToLocationCallback = "equipmentTransferToLocation";
    /// <summary>Unequip only, when the item has a configurable component (e.g. ItemComponent_Vibrator): opens its config panel without removing it.</summary>
    internal const string ConfigCallback = "equipmentConfig";
    /// <summary>Trash item holding a discarded piece of equipment (ItemComponent_Contents); cleaning destroys both.</summary>
    internal const string DiscardedWrapperID = "equipment_discarded";
    internal const string CommittedOutcome = "equipmentCommitted";
    internal const string FailedOutcome = "equipmentFailed";
    internal const string StaleOutcome = "equipmentStale";
    static readonly Action NoOp = () => { };
    internal const string ItemParam = "equipmentItem";
    const string EquipParam = "equipmentEquip";
    internal const string VibrationLevelParam = "vibrationLevel";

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

    /// <summary>
    /// Moves an unequipped owned item out of the wearer's inventory into their current room's faction owner inventory
    /// (falling back to dropping on the room floor if the room has no faction inventory).
    /// </summary>
    internal static void TransferToLocationFaction(Character_Trainable owner, Item_Instance item)
    {
        if (owner == null || item == null) return;
        owner.Inventory.Remove(item);
        var factionInv = owner.CurrentRoom?.FactionOwner?.Inventory;
        if (factionInv != null && factionInv.AddItem(item)) return;
        SingleUseEquipUtility.DropOnFloor(owner, item);
    }

    /// <param name="itemRefID">the item the request is for; int.MinValue when it does not exist yet (tool fitting)</param>
    /// <param name="discard">unequip of an owned item: run by the equipmentDiscard callback after a successful commit</param>
    /// <param name="transferToLocation">unequip of an owned item: run by equipmentTransferToLocation after a successful commit</param>
    internal static bool Request(Character_Trainable wearer, string eventID, bool equipping,
        string itemName, Func<bool> stillValid, Func<bool> commit, Action<bool> finished = null,
        Character_Trainable initiator = null, int itemRefID = int.MinValue, Action discard = null,
        Action transferToLocation = null, string locationFactionName = "", Action openConfig = null)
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
        if (!string.IsNullOrEmpty(locationFactionName))
            instance.AppendStrings["locationFaction"] = new List<string> { locationFactionName };
        instance.Targets["equipmentInitiator"] = new List<Character_Trainable> { initiator ?? wearer };
        void Run(Action postCommit)
        {
            if (attempted) return;
            attempted = true;
            string outcome;
            if (wearer.Deleted || !stillValid()) outcome = StaleOutcome;
            else
            {
                committed = commit();
                if (committed) postCommit?.Invoke();
                outcome = committed ? CommittedOutcome : FailedOutcome;
            }
            instance.FunctionCalls[outcome] = new List<Action> { NoOp };
        }
        instance.FunctionCalls[CommitCallback] = new List<Action> { () => Run(null) };
        if (!equipping && discard != null) instance.FunctionCalls[DiscardCallback] = new List<Action> { () => Run(discard) };
        if (!equipping && transferToLocation != null) instance.FunctionCalls[TransferToLocationCallback] = new List<Action> { () => Run(transferToLocation) };
        if (!equipping && openConfig != null) instance.FunctionCalls[ConfigCallback] = new List<Action>
        {
            () =>
            {
                if (attempted) return;
                attempted = true;
                openConfig();
            }
        };
        instance.OnCompleted(() => finished?.Invoke(committed));
        instance.LoadNext(definition, "");
        if (instance.isValid && manager.StartEvent(instance, false)) return true;
        if (!instance.isValid) instance.CompleteCallbacks();
        return false;
    }

    /// <summary>
    /// Silently converts a real inventory preconfigured variant (e.g. body_equipment_vibrator_vagina) into its
    /// configurable base (body_equipment_vibrator) while keeping its RefID and bound slot.
    /// </summary>
    internal static ItemComponent_Equippable NormalizeConfigurableItem(Item_Instance item)
    {
        var comp = item?.Comp_Equippable;
        if (comp == null || item.RefID < 0 || string.IsNullOrEmpty(comp.ConvertToBaseID)) return comp;
        var slot = item.boundEquipSlot != BodyPartEquipSlot.None
            ? item.boundEquipSlot
            : (comp.equipSlot.Count > 0 ? comp.equipSlot[0] : BodyPartEquipSlot.None);
        if (item.ConvertToConfigurable(comp.ConvertToBaseID, slot)) return item.Comp_Equippable;
        return comp;
    }

    /// <summary>
    /// Opens the slot-selection event for an unconfigured multi-part device (vibrator, egg). Canceling leaves the
    /// item unconfigured; choosing an organ binds boundEquipSlot and invokes onChosen.
    /// </summary>
    internal static bool RequestSlotConfiguration(Character_Trainable wearer, Character_Trainable initiator,
        Item_Instance item, Action<BodyPartEquipSlot, BodyInternal_Instance> onChosen)
    {
        var comp = item?.Comp_Equippable;
        if (wearer?.Body == null || initiator == null || comp == null || !comp.NeedsSlotConfig) return false;
        if (initiator != scr_System_CampaignManager.current.Player) return false;
        if (!string.IsNullOrEmpty(comp.EquipEventID) && IsCoolingDown(wearer, comp.EquipEventID)) return false;
        if (item.RefID >= 0 && IsPending(wearer, item.RefID, true)) return false;

        var allowed = comp.SelectableEquipSlots;
        if (allowed == null || allowed.Count == 0) return false;

        var options = new List<Event.EventEntry.Options>();
        var internals = wearer.Body.Internals;
        for (int s = 0; s < allowed.Count; s++)
        {
            var slot = allowed[s];
            string skinKey = comp.equipLayer + "||" + slot;
            for (int i = 0; i < internals.Count; i++)
            {
                var organ = internals[i];
                if (!organ.availableSlots.Contains(slot)) continue;
                int occupant = organ.GetSkinEquipment(skinKey);
                string disabled = occupant != -1 ? LocalizeDictionary.QueryThenParse("Equipment_SlotOccupied") : "";
                var chosenSlot = slot;
                var chosenOrgan = organ;
                options.Add(new Event.EventEntry.Options
                {
                    option = organ.DisplayNameFull,
                    disabledReasonText = disabled,
                    onSelect = _ =>
                    {
                        if (wearer.Deleted || !wearer.Body.Internals.Contains(chosenOrgan)) return;
                        if (item.RefID >= 0 && !wearer.Inventory.Contains(item)) return;
                        item.SetBoundEquipSlot(chosenSlot);
                        onChosen?.Invoke(chosenSlot, chosenOrgan);
                    }
                });
            }
        }
        if (options.Count == 0) return false;

        var instance = new EventInstance(initiator, SelectEquipSlotEventID, "");
        instance.AppendStrings["item"] = new List<string> { item.DisplayName };
        instance.StoredOptions["equipmentOptions"] = options;
        return instance.isValid && scr_UpdateHandler.current.EventHandler.StartEvent(instance, false);
    }

    /// <summary>
    /// Opens the configuration panel event for a worn or carried vibrating device (e.g. 4th button in Equipment_RemoveDevice).
    /// </summary>
    internal static bool RequestDeviceConfig(Character_Trainable wearer, Character_Trainable initiator, Item_Instance item)
    {
        var vib = item?.Comp_Vibrator;
        var levels = vib?.Levels;
        if (wearer == null || initiator == null || vib == null || levels == null || levels.Count < 1) return false;
        var options = new List<Event.EventEntry.Options>(levels.Count);
        for (int i = 0; i < levels.Count; i++)
        {
            var lvl = levels[i];
            if (lvl == null) continue;
            string label = !string.IsNullOrEmpty(lvl.labelKey)
                ? LocalizeDictionary.QueryThenParse(lvl.labelKey)
                : lvl.level.ToString();
            bool isCurrent = lvl.level == vib.vibrationLevel;
            if (isCurrent) label += LocalizeDictionary.QueryThenParse("Equipment_ConfigCurrentMark");
            int targetLevel = lvl.level;
            options.Add(new Event.EventEntry.Options
            {
                option = label,
                disabledReasonText = isCurrent ? LocalizeDictionary.QueryThenParse("Equipment_ConfigAlreadySelected") : "",
                onSelect = _ =>
                {
                    if (wearer.Deleted || item.Comp_Vibrator == null) return;
                    if (!item.Comp_Vibrator.SetLevel(targetLevel)) return;
                    wearer.Stats?.RefreshDeviceHolds();
                    scr_UpdateHandler.current?.EventHandler?.SyncDeviceSchedule(wearer, item, resetTimer: true);
                }
            });
        }
        var instance = new EventInstance(initiator, ConfigDeviceEventID, "");
        instance.AppendStrings["item"] = new List<string> { item.DisplayName };
        instance.Parameters[ItemParam] = item.RefID;
        instance.StoredOptions["equipmentOptions"] = options;
        return instance.isValid && scr_UpdateHandler.current.EventHandler.StartEvent(instance, false);
    }

    /// <summary>Grabs the exact equipped Item_Instance associated with an equipment or vibration pulse EventInstance.</summary>
    public static Item_Instance GetEventEquipmentItem(EventInstance ev)
    {
        if (ev?.Self?.Body == null) return null;
        if (!ev.Parameters.TryGetValue(ItemParam, out double raw)) return null;
        return ev.Self.Body.ResolveEquip((int)raw);
    }

    /// <summary>Grabs the exact fitted BodyInternal_Instance associated with an equipment or vibration pulse EventInstance.</summary>
    public static BodyInternal_Instance GetEventEquipmentOrgan(EventInstance ev)
    {
        if (ev?.Self?.Body == null) return null;
        if (!ev.Parameters.TryGetValue(ItemParam, out double raw)) return null;
        return ev.Self.Body.GetInternalByEquipRef((int)raw);
    }
}
