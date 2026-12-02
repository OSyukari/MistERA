using System;
using System.Collections.Generic;

/// <summary>Inventory commands for fitting a bandage and selecting a piercing on a chosen body part.</summary>
public class COM_UseBodyEquipment : COM_UseItemCOM
{
    public BodyPartEquipSlot targetSlot;
    public List<string> fittedItemIDs = new List<string>();
    public string fallbackFittedItemID = "";
    /// <summary>One unit of the used item (bandage) is used up by a successful fitting; false = reusable (piercing tool).</summary>
    public bool consumeInnerItem = false;
    /// <summary>True for carried wearable devices (plug, tail, vibrator): move one unit of the used item itself to the wearer and equip it.</summary>
    public bool moveInnerItem = false;
    string skinKey;
    string fallbackEquipEventID;
    List<string> fittingEvents;
    bool HasLowerRoute => targetSlot == BodyPartEquipSlot.Lower || !string.IsNullOrEmpty(fallbackFittedItemID);

    public override void InitializeChildCOM(COM baseCOM, Item_Base item)
    {
        base.InitializeChildCOM(baseCOM, item);
        skinKey = "Skin||" + targetSlot;
        if (moveInnerItem && fittedItemIDs.Count == 0 && item != null)
            fittedItemIDs.Add(item.ID);
        fittingEvents = new List<string>(fittedItemIDs.Count);
        foreach (var fittedID in fittedItemIDs)
        {
            var eventID = GetEquipEventID(fittedID);
            if (eventID != null && !fittingEvents.Contains(eventID)) fittingEvents.Add(eventID);
        }
        if (!string.IsNullOrEmpty(fallbackFittedItemID))
            fallbackEquipEventID = GetEquipEventID(fallbackFittedItemID);
    }

    static string GetEquipEventID(string itemID)
    {
        var definition = Masterlist_Items.GetByID(itemID);
        return definition?.itemComps_Template.Find(comp => comp.comp_Equippable != null)?.comp_Equippable.equipEventID;
    }

    static bool IsPlayer(Character_Trainable actor) => actor == scr_System_CampaignManager.current.Player;

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p))
            return false;
        if (variant == null) return true;
        var wearers = selfOnly || receivers == null || receivers.Count == 0 ? doers : receivers;
        foreach (var wearer in wearers)
            if (!CanApply(wearer)) return false;
        return true;
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        return base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p)
            && (variant == null || !selfOnly || CanApply(doer));
    }

    bool CanApply(Character_Trainable wearer)
    {
        if (wearer?.Body == null || string.IsNullOrEmpty(skinKey)) return false;
        if (targetSlot == BodyPartEquipSlot.Lower)
        {
            if (FindLowerSlot(wearer) == null) return false;
            if (fittedItemIDs.Count > 0)
            {
                if (fittingEvents != null)
                {
                    int i = 0;
                    while (i < fittingEvents.Count && EquipmentEventUtility.IsCoolingDown(wearer, fittingEvents[i])) i++;
                    if (i >= fittingEvents.Count) return false;
                }
                var probe = new Item_Instance(fittedItemIDs[0], "");
                if (probe.Comp_Equippable != null && !wearer.Body.CanEquipWithoutReplacing(probe)) return false;
            }
            return true;
        }
        bool primaryAvailable = true;
        if (fittingEvents != null)
        {
            int i = 0;
            while (i < fittingEvents.Count && EquipmentEventUtility.IsCoolingDown(wearer, fittingEvents[i])) i++;
            primaryAvailable = i < fittingEvents.Count;
        }
        bool hasPrimarySlot = false;
        foreach (var part in wearer.Body.Body)
        {
            foreach (var organ in part.internals)
            {
                if (!organ.availableSlots.Contains(targetSlot)) continue;
                hasPrimarySlot = true;
                if (primaryAvailable && IsSlotEmpty(organ)) return true;
            }
        }
        return HasLowerRoute && !hasPrimarySlot && FindLowerSlot(wearer) != null;
    }

    BodyPart_Instance FindLowerSlot(Character_Trainable wearer)
    {
        if (EquipmentEventUtility.IsCoolingDown(wearer, fallbackEquipEventID)) return null;
        foreach (var part in wearer.Body.Body)
        {
            if (part.availableSlots.Contains(BodyPartEquipSlot.Lower) && part.GetLowerSkinEquipment() == -1)
                return part;
        }
        return null;
    }

    internal void Apply(FactionInventory source, Character_Trainable actor, Character_Trainable wearer)
    {
        if (actor == null || wearer == null || fittedItemIDs.Count == 0) return;
        var room = actor.CurrentRoom;
        bool StillHere() => room != null && !actor.Deleted && !wearer.Deleted
            && actor.CurrentRoom == room && wearer.CurrentRoom == room;
        if (!StillHere() || !CanApply(wearer) || source?.GetItem(InnerItem.ID) == null) return;

        if (targetSlot == BodyPartEquipSlot.Lower)
        {
            ApplyLower(source, actor, wearer, StillHere);
            return;
        }
        bool hasPrimarySlot = false;
        BodyInternal_Instance first = null;
        List<Event.EventEntry.Options> options = null;
        foreach (var organ in wearer.Body.Internals)
        {
            if (!organ.availableSlots.Contains(targetSlot)) continue;
            hasPrimarySlot = true;
            if (!IsSlotEmpty(organ)) continue;
            if (first == null)
            {
                first = organ;
                continue;
            }
            if (!IsPlayer(actor)) break;
            if (options == null)
            {
                options = new List<Event.EventEntry.Options>();
                options.Add(TargetOption(first, source, actor, wearer, StillHere));
            }
            options.Add(TargetOption(organ, source, actor, wearer, StillHere));
        }
        if (options != null) StartChoice(actor, "Equipment_BodyTarget", options);
        else if (first != null) ApplyToSlot(source, actor, wearer, first, StillHere);
        else if (HasLowerRoute && !hasPrimarySlot) ApplyLower(source, actor, wearer, StillHere);
    }

    void ApplyLower(FactionInventory source, Character_Trainable actor, Character_Trainable wearer, Func<bool> stillHere)
    {
        var part = FindLowerSlot(wearer);
        if (part == null) return;
        bool StillValid()
        {
            if (!stillHere() || !wearer.Body.Body.Contains(part) || part.GetLowerSkinEquipment() != -1) return false;
            if (targetSlot == BodyPartEquipSlot.Lower) return true;
            foreach (var organ in wearer.Body.Internals)
                if (organ.availableSlots.Contains(targetSlot)) return false;
            return true;
        }
        RequestFitting(source, actor, wearer, null,
            targetSlot == BodyPartEquipSlot.Lower ? fittedItemIDs[0] : fallbackFittedItemID, StillValid);
    }

    Event.EventEntry.Options TargetOption(BodyInternal_Instance organ, FactionInventory source,
        Character_Trainable actor, Character_Trainable wearer, Func<bool> stillHere)
    {
        return new Event.EventEntry.Options
        {
            option = OrganLabel(organ, wearer),
            onSelect = _ => ApplyToSlot(source, actor, wearer, organ, stillHere)
        };
    }

    /// <summary>"Alice's breasts"; numbered among the wearer's organs of the same name with this slot only when there
    /// are several.</summary>
    string OrganLabel(BodyInternal_Instance organ, Character_Trainable wearer)
    {
        int count = 0, ordinal = 0;
        foreach (var other in wearer.Body.Internals)
        {
            if (!other.availableSlots.Contains(targetSlot) || other.DisplayName != organ.DisplayName) continue;
            count++;
            if (other == organ) ordinal = count;
        }
        return count > 1 ? $"{organ.DisplayNameFull} {ordinal}" : organ.DisplayNameFull;
    }

    bool IsSlotEmpty(BodyInternal_Instance organ) => organ.GetSkinEquipment(skinKey) == -1;

    void ApplyToSlot(FactionInventory source, Character_Trainable actor, Character_Trainable wearer,
        BodyInternal_Instance organ, Func<bool> stillHere)
    {
        bool StillValid() => stillHere() && wearer.Body.Internals.Contains(organ) && IsSlotEmpty(organ);
        if (!StillValid()) return;

        // NPC: the first shape that fits, no choice
        if (!IsPlayer(actor))
        {
            foreach (var id in fittedItemIDs)
            {
                if (ShapeBlockReason(id, wearer, organ) != "") continue;
                RequestFitting(source, actor, wearer, organ, id, StillValid);
                return;
            }
            return;
        }

        // player: every shape listed, the ones this wearer / organ can't take disabled with the reason
        var options = new List<Event.EventEntry.Options>();
        Event.EventEntry.Options only = null;
        int fitting = 0;
        foreach (var id in fittedItemIDs)
        {
            var shape = scr_System_Serializer.current.GetByNameOrID_Item_Base(id);
            if (shape == null) continue;
            string blocked = ShapeBlockReason(id, wearer, organ);
            var option = new Event.EventEntry.Options
            {
                option = shape.DisplayName,
                // the piercing's own item tooltip (effects included) on hover
                tooltip = new Item_Instance(id, "").Tooltip,
                disabledReasonText = blocked,
                onSelect = _ => RequestFitting(source, actor, wearer, organ, id, StillValid)
            };
            options.Add(option);
            if (blocked == "")
            {
                fitting++;
                only = option;
            }
        }
        // one shape that fits and nothing to explain: no question needed
        if (options.Count == 1 && fitting == 1)
        {
            only.onSelect(null);
            return;
        }
        if (options.Count > 0) StartChoice(actor, "Equipment_PiercingShape", options);
    }

    /// <summary>Why this shape can't go on the organ: the wearer's restrictions (CanBeWornBy), or the organ has no such
    /// slot. "" = it fits (occupancy is checked when fitting).</summary>
    string ShapeBlockReason(string itemID, Character_Trainable wearer, BodyInternal_Instance organ)
    {
        if (scr_System_Serializer.current.GetByNameOrID_Item_Base(itemID) == null)
            return LocalizeDictionary.QueryThenParse("Equipment_ShapeNoSlot");
        var probe = new Item_Instance(itemID, "");
        var comp = probe.Comp_Equippable;
        if (comp == null)
            return LocalizeDictionary.QueryThenParse("Equipment_ShapeNoSlot");
        if (comp.RequiresSlotConfig && targetSlot != BodyPartEquipSlot.None)
            probe.SetBoundEquipSlot(targetSlot);
        if (!organ.PreviewEquip(probe, out _))
            return LocalizeDictionary.QueryThenParse("Equipment_ShapeNoSlot");
        if (comp.CanBeWornBy(wearer, out string reason)) return "";
        return reason.Length > 0 ? reason : LocalizeDictionary.QueryThenParse("Equipment_ShapeNoSlot");
    }

    void RequestFitting(FactionInventory source, Character_Trainable actor, Character_Trainable wearer, BodyInternal_Instance target,
        string itemID, Func<bool> stillValid)
    {
        var definition = scr_System_Serializer.current.GetByNameOrID_Item_Base(itemID);
        if (definition == null || !stillValid() || source.GetItem(InnerItem.ID) == null) return;
        var probe = new Item_Instance(itemID, "");
        var comp = probe.Comp_Equippable;
        if (comp == null || EquipmentEventUtility.IsCoolingDown(wearer, comp.EquipEventID)) return;
        if (comp.RequiresSlotConfig && targetSlot != BodyPartEquipSlot.None)
            probe.SetBoundEquipSlot(targetSlot);
        // the request still matches the world: same people here, target free, the item still in the source
        bool StillValid() => stillValid() && source.GetItem(InnerItem.ID) != null
            && (target != null || wearer.Body.CanEquipWithoutReplacing(probe));
        bool Commit()
        {
            if (moveInnerItem)
            {
                var device = source.RemoveItem(InnerItem.ID, wearer);
                if (device == null) return false;
                var prevSlot = device.boundEquipSlot;
                var deviceComp = EquipmentEventUtility.NormalizeConfigurableItem(device);
                if (deviceComp != null && deviceComp.RequiresSlotConfig && targetSlot != BodyPartEquipSlot.None)
                    device.SetBoundEquipSlot(targetSlot);
                if (wearer.CommitEquipItem(device.RefID, target: target))
                {
                    if (wearer.Inventory.AddItem(device)) return true;
                    wearer.Body.UnequipItem(device.RefID);
                }
                device.SetBoundEquipSlot(prevSlot);
                source.AddItem(device);
                return false;
            }
            Item_Instance consumed = null;
            if (consumeInnerItem)
            {
                consumed = source.RemoveItem(InnerItem.ID, wearer);
                if (consumed == null) return false;
            }
            var fitted = WorldManager.Instantiate(itemID);
            if (fitted != null && wearer.CommitEquipItem(fitted.RefID, target: target))
            {
                if (wearer.Inventory.AddItem(fitted))
                {
                    if (consumed != null) scr_System_CampaignManager.current.Unregister(consumed);
                    return true;
                }
                wearer.Body.UnequipItem(fitted.RefID);
            }
            if (fitted != null) scr_System_CampaignManager.current.Unregister(fitted);
            if (consumed != null) source.AddItem(consumed);
            return false;
        }
        if (string.IsNullOrEmpty(comp.EquipEventID))
        {
            if (StillValid()) Commit();
        }
        else EquipmentEventUtility.Request(wearer, comp.EquipEventID, true, definition.DisplayName, StillValid, Commit,
            initiator: actor);
    }

    static void StartChoice(Character_Trainable actor, string eventID, List<Event.EventEntry.Options> options)
    {
        var instance = new EventInstance(actor, eventID, "");
        instance.StoredOptions["equipmentOptions"] = options;
        if (instance.isValid) scr_UpdateHandler.current.EventHandler.StartEvent(instance, false);
    }
}
