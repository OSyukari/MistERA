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
    /// <summary>When true, borrowing this item from a non-wearer inventory (room/faction/partner) is only allowed during sex; items owned in the wearer's own inventory remain usable anytime.</summary>
    public bool sexOnlyWhenBorrowed = false;
    /// <summary>When true and the item was borrowed during sex (not owned by the wearer), it is not added to the wearer's inventory and is auto-unequipped &amp; returned when sex ends.</summary>
    public bool autoRemoveOnSexEnd = false;
    string skinKey;
    string fallbackEquipEventID;
    List<string> fittingEvents;
    bool insertIntoInternal = false;
    bool HasLowerRoute => targetSlot == BodyPartEquipSlot.Lower || !string.IsNullOrEmpty(fallbackFittedItemID);

    public override void InitializeChildCOM(COM baseCOM, Item_Base item)
    {
        base.InitializeChildCOM(baseCOM, item);
        skinKey = "Skin||" + targetSlot;
        insertIntoInternal = item?.itemComps_Template?.Find(c => c.comp_Equippable != null)?.comp_Equippable?.insertIntoInternal == true;
        if (moveInnerItem && fittedItemIDs.Count == 0 && item != null)
            fittedItemIDs.Add(item.ID);
        if (moveInnerItem && requirements?.requireInventory != null)
            requirements.requireInventory.allowCharacterInventory = true;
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

    Item_Instance FindOwnedUnequipped(Character_Trainable wearer)
    {
        if (wearer?.Inventory?.Contents == null || InnerItem == null) return null;
        var contents = wearer.Inventory.Contents;
        for (int i = 0; i < contents.Count; i++)
        {
            var it = contents[i];
            if (it == null || it.BaseID != InnerItem.ID) continue;
            if (wearer.Body != null && wearer.Body.IsEquipped(it.RefID)) continue;
            return it;
        }
        return null;
    }

    internal bool IsOwnedByWearer(Character_Trainable wearer) => FindOwnedUnequipped(wearer) != null;

    internal bool IsOwnedByAnyWearer(List<Character_Trainable> doers, List<Character_Trainable> receivers)
    {
        var wearers = selfOnly || receivers == null || receivers.Count == 0 ? doers : receivers;
        if (wearers == null) return false;
        for (int i = 0; i < wearers.Count; i++)
            if (IsOwnedByWearer(wearers[i])) return true;
        return false;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p))
            return false;
        if (variant == null) return true;
        bool inSex = p?.job is Job_Sex_Group || scr_System_CampaignManager.current?.displaySex == true;
        var wearers = selfOnly || receivers == null || receivers.Count == 0 ? doers : receivers;
        foreach (var wearer in wearers)
        {
            if (sexOnlyWhenBorrowed && !inSex && !IsOwnedByWearer(wearer)) return false;
            if (!CanApply(wearer, p)) return false;
        }
        return true;
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p))
            return false;
        if (variant == null) return true;
        bool inSex = p?.job is Job_Sex_Group || scr_System_CampaignManager.current?.displaySex == true;
        if (sexOnlyWhenBorrowed && !inSex && !IsOwnedByWearer(doer)) return false;
        return CanApply(doer, p);
    }

    static bool CanAutoUndressLowerSkin(Character_Trainable wearer, int itemRefID, ActionPackage p)
    {
        if (itemRefID == -1 || p == null || !p.AutoUndressPass || !AutoUndressUtility.Allows(p)) return false;
        var item = wearer?.Body?.ResolveEquip(itemRefID);
        var comp = item?.Comp_Equippable;
        if (comp == null) return false;
        // Covering clothing (panties/briefs) or underwear (crotchless panties) on Skin||Lower can come off in sex;
        // another worn device (strap-on, bandage) is not auto-undressed.
        if ((int)comp.revealing <= 0 && (item.Tags == null || !item.Tags.Contains("underwear"))) return false;
        return AutoUndressUtility.IsRemovable(wearer, itemRefID, p);
    }

    static bool CanEquipWithAutoUndress(Character_Trainable wearer, Item_Instance probe, int clearLowerSkin)
    {
        if (clearLowerSkin == -1) return wearer.Body.CanEquipWithoutReplacing(probe);
        var previous = BodyPart_Instance.SimulatedOff;
        var off = previous != null ? new HashSet<int>(previous) : new HashSet<int>();
        off.Add(clearLowerSkin);
        BodyPart_Instance.SimulatedOff = off;
        try
        {
            return wearer.Body.CanEquipWithoutReplacing(probe);
        }
        finally
        {
            BodyPart_Instance.SimulatedOff = previous;
        }
    }

    bool CanApply(Character_Trainable wearer, ActionPackage p = null)
    {
        if (wearer?.Body == null || string.IsNullOrEmpty(skinKey)) return false;
        if (targetSlot == BodyPartEquipSlot.Lower)
        {
            if (FindLowerSlot(wearer, p, out int clearLowerSkin) == null) return false;
            if (fittedItemIDs.Count > 0)
            {
                if (fittingEvents != null)
                {
                    int i = 0;
                    while (i < fittingEvents.Count && EquipmentEventUtility.IsCoolingDown(wearer, fittingEvents[i])) i++;
                    if (i >= fittingEvents.Count) return false;
                }
                var probe = new Item_Instance(fittedItemIDs[0], "");
                if (probe.Comp_Equippable != null && !CanEquipWithAutoUndress(wearer, probe, clearLowerSkin)) return false;
            }
            if (clearLowerSkin != -1 && p?.AutoUndressCollector != null)
                AutoUndressUtility.AddPiece(p.AutoUndressCollector, wearer.RefID, clearLowerSkin);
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
        if (HasLowerRoute && !hasPrimarySlot && FindLowerSlot(wearer, p, out int fallbackLowerSkin) != null)
        {
            if (fallbackLowerSkin != -1 && p?.AutoUndressCollector != null)
                AutoUndressUtility.AddPiece(p.AutoUndressCollector, wearer.RefID, fallbackLowerSkin);
            return true;
        }
        return false;
    }

    BodyPart_Instance FindLowerSlot(Character_Trainable wearer, ActionPackage p = null) => FindLowerSlot(wearer, p, out _);

    BodyPart_Instance FindLowerSlot(Character_Trainable wearer, ActionPackage p, out int clearLowerSkin)
    {
        clearLowerSkin = -1;
        if (EquipmentEventUtility.IsCoolingDown(wearer, fallbackEquipEventID)) return null;
        foreach (var part in wearer.Body.Body)
        {
            if (!part.availableSlots.Contains(BodyPartEquipSlot.Lower)) continue;
            int lowerSkin = part.GetLowerSkinEquipment();
            if (lowerSkin == -1) return part;
            if (CanAutoUndressLowerSkin(wearer, lowerSkin, p))
            {
                clearLowerSkin = lowerSkin;
                return part;
            }
        }
        return null;
    }

    internal void Apply(Inventory source, Character_Trainable actor, Character_Trainable wearer, Job job = null)
    {
        if (actor == null || wearer == null || fittedItemIDs.Count == 0) return;
        var room = actor.CurrentRoom;
        bool StillHere() => room != null && !actor.Deleted && !wearer.Deleted
            && actor.CurrentRoom == room && wearer.CurrentRoom == room;
        bool ownedByWearer = moveInnerItem && IsOwnedByWearer(wearer);
        var activeInHand = moveInnerItem && !ownedByWearer && job is Job_Sex_Group activeSexJob
            ? activeSexJob.FindActiveInHandToy(InnerItem.ID) : null;
        if (ownedByWearer) source = wearer.Inventory;
        else if (activeInHand == null && (source == null || source.GetItem(InnerItem.ID) == null))
        {
            if (actor.Inventory?.GetItem(InnerItem.ID) != null) source = actor.Inventory;
        }
        if (sexOnlyWhenBorrowed && !ownedByWearer && !(job is Job_Sex_Group)) return;
        if (!StillHere() || !CanApply(wearer) || (activeInHand == null && source?.GetItem(InnerItem.ID) == null)) return;

        if (targetSlot == BodyPartEquipSlot.Lower)
        {
            ApplyLower(source, actor, wearer, job, ownedByWearer, StillHere);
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
                options.Add(TargetOption(first, source, actor, wearer, job, ownedByWearer, StillHere));
            }
            options.Add(TargetOption(organ, source, actor, wearer, job, ownedByWearer, StillHere));
        }
        if (options != null) StartChoice(actor, "Equipment_BodyTarget", options);
        else if (first != null) ApplyToSlot(source, actor, wearer, first, job, ownedByWearer, StillHere);
        else if (HasLowerRoute && !hasPrimarySlot) ApplyLower(source, actor, wearer, job, ownedByWearer, StillHere);
    }

    void ApplyLower(Inventory source, Character_Trainable actor, Character_Trainable wearer, Job job, bool ownedByWearer, Func<bool> stillHere)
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
            targetSlot == BodyPartEquipSlot.Lower ? fittedItemIDs[0] : fallbackFittedItemID, job, ownedByWearer, StillValid);
    }

    Event.EventEntry.Options TargetOption(BodyInternal_Instance organ, Inventory source,
        Character_Trainable actor, Character_Trainable wearer, Job job, bool ownedByWearer, Func<bool> stillHere)
    {
        string organLabel = OrganLabel(organ, wearer);
        return new Event.EventEntry.Options
        {
            option = organLabel,
            onSelect = ev =>
            {
                EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse("Equipment_BodyTarget_done")
                    .Replace("$actor$", actor.FirstName)
                    .Replace("$part$", organLabel));
                ApplyToSlot(source, actor, wearer, organ, job, ownedByWearer, stillHere);
            }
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

    bool IsSlotEmpty(BodyInternal_Instance organ) => (insertIntoInternal && organ.canContain) || organ.GetSkinEquipment(skinKey) == -1;

    void ApplyToSlot(Inventory source, Character_Trainable actor, Character_Trainable wearer,
        BodyInternal_Instance organ, Job job, bool ownedByWearer, Func<bool> stillHere)
    {
        bool StillValid() => stillHere() && wearer.Body.Internals.Contains(organ) && IsSlotEmpty(organ);
        if (!StillValid()) return;

        // NPC: the first shape that fits, no choice
        if (!IsPlayer(actor))
        {
            foreach (var id in fittedItemIDs)
            {
                if (ShapeBlockReason(id, wearer, organ) != "") continue;
                RequestFitting(source, actor, wearer, organ, id, job, ownedByWearer, StillValid);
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
            string shapeName = shape.DisplayName;
            var option = new Event.EventEntry.Options
            {
                option = shapeName,
                // the piercing's own item tooltip (effects included) on hover
                tooltip = new Item_Instance(id, "").Tooltip,
                disabledReasonText = blocked,
                onSelect = ev =>
                {
                    bool inHand = moveInnerItem && !ownedByWearer && job is Job_Sex_Group sgHand
                        && sgHand.FindActiveInHandToy(InnerItem.ID) != null;
                    if (!StillValid() || (!inHand && source?.GetItem(InnerItem.ID) == null))
                    {
                        EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse("Equipment_ActionStale"));
                        return;
                    }
                    string key = actor == wearer ? "Equipment_PiercingShape_self_done" : "Equipment_PiercingShape_done";
                    EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse(key)
                        .Replace("$actor$", actor.FirstName)
                        .Replace("$wearer$", wearer.FirstName)
                        .Replace("$part$", organ.DisplayName)
                        .Replace("$item$", shapeName));
                    RequestFitting(source, actor, wearer, organ, id, job, ownedByWearer, StillValid);
                }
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

    void RequestFitting(Inventory source, Character_Trainable actor, Character_Trainable wearer, BodyInternal_Instance target,
        string itemID, Job job, bool ownedByWearer, Func<bool> stillValid)
    {
        var definition = scr_System_Serializer.current.GetByNameOrID_Item_Base(itemID);
        bool hasActiveInHand = moveInnerItem && !ownedByWearer && job is Job_Sex_Group sgCheck && sgCheck.FindActiveInHandToy(InnerItem.ID) != null;
        if (definition == null || !stillValid() || (!hasActiveInHand && source?.GetItem(InnerItem.ID) == null)) return;
        var probe = new Item_Instance(itemID, "");
        var comp = probe.Comp_Equippable;
        if (comp == null || EquipmentEventUtility.IsCoolingDown(wearer, comp.EquipEventID)) return;
        if (comp.RequiresSlotConfig && targetSlot != BodyPartEquipSlot.None)
            probe.SetBoundEquipSlot(targetSlot);
        // the request still matches the world: same people here, target free, the item still in the source
        bool StillValid() => stillValid()
            && ((moveInnerItem && !ownedByWearer && job is Job_Sex_Group sg2 && sg2.FindActiveInHandToy(InnerItem.ID) != null) || source?.GetItem(InnerItem.ID) != null)
            && (target != null || wearer.Body.CanEquipWithoutReplacing(probe));
        int committedItemRef = int.MinValue;
        void NoteItemUse(Inventory provider)
        {
            string purpose = DisplayName().Replace("$target$", wearer.FirstName).Replace("$targetname$", wearer.FirstName);
            ItemUseNoteUtility.NoteTaken(source, provider, actor, InnerItem.ID, purpose);
        }

        bool Commit()
        {
            if (moveInnerItem)
            {
                if (ownedByWearer)
                {
                    var owned = FindOwnedUnequipped(wearer);
                    if (owned == null) return false;
                    var prevSlot = owned.boundEquipSlot;
                    var ownedComp = EquipmentEventUtility.NormalizeConfigurableItem(owned);
                    if (ownedComp != null && ownedComp.RequiresSlotConfig && targetSlot != BodyPartEquipSlot.None)
                        owned.SetBoundEquipSlot(targetSlot);
                    if (wearer.CommitEquipItem(owned.RefID, target: target))
                    {
                        committedItemRef = owned.RefID;
                        return true;
                    }
                    owned.SetBoundEquipSlot(prevSlot);
                    return false;
                }
                var reusedActive = job is Job_Sex_Group sgReuse ? sgReuse.FindActiveInHandToy(InnerItem.ID) : null;
                if (reusedActive != null && job is Job_Sex_Group sgEquip)
                {
                    bool alreadyBorrowed = sgEquip.IsActiveBorrowedToy(reusedActive.RefID);
                    bool ownedByParticipant = sgEquip.IsParticipantOwnedToy(reusedActive.RefID);
                    var loanSource = alreadyBorrowed || ownedByParticipant ? null : source;
                    if (ItemUseNoteUtility.Partners(loanSource).Count > 0)
                    {
                        loanSource = ItemUseNoteUtility.PhysicalSource(loanSource, reusedActive);
                        if (loanSource == null) return false;
                    }
                    var prevReusedSlot = reusedActive.boundEquipSlot;
                    var reusedComp = EquipmentEventUtility.NormalizeConfigurableItem(reusedActive);
                    if (reusedComp != null && reusedComp.RequiresSlotConfig && targetSlot != BodyPartEquipSlot.None)
                        reusedActive.SetBoundEquipSlot(targetSlot);
                    // Register before CommitEquipItem so RefreshEquips triggered by equip already knows this is a temp/borrowed toy
                    sgEquip.RegisterActiveSexToy(reusedActive, wearer.RefID, loanSource, prevReusedSlot, borrowed: alreadyBorrowed || loanSource != null);
                    if (wearer.CommitEquipItem(reusedActive.RefID, target: target))
                    {
                        if (loanSource != null && loanSource.Contains(reusedActive))
                        {
                            loanSource.Remove(reusedActive);
                            if (source != loanSource) NoteItemUse(loanSource);
                        }
                        committedItemRef = reusedActive.RefID;
                        return true;
                    }
                    sgEquip.ClearWearerIfFailed(reusedActive.RefID, removeIfNew: false);
                    reusedActive.SetBoundEquipSlot(prevReusedSlot);
                    return false;
                }
                var device = ItemUseNoteUtility.TakeOne(source, InnerItem.ID, wearer, out var deviceSource);
                if (device == null) return false;
                var prevDeviceSlot = device.boundEquipSlot;
                var deviceComp = EquipmentEventUtility.NormalizeConfigurableItem(device);
                if (deviceComp != null && deviceComp.RequiresSlotConfig && targetSlot != BodyPartEquipSlot.None)
                    device.SetBoundEquipSlot(targetSlot);
                bool isTempSexLoan = autoRemoveOnSexEnd && job is Job_Sex_Group;
                if (isTempSexLoan)
                    ((Job_Sex_Group)job).RegisterTempSexEquip(wearer, device, deviceSource, prevDeviceSlot);
                if (wearer.CommitEquipItem(device.RefID, target: target))
                {
                    if (isTempSexLoan)
                    {
                        committedItemRef = device.RefID;
                        NoteItemUse(deviceSource);
                        return true;
                    }
                    if (wearer.Inventory.AddItem(device))
                    {
                        committedItemRef = device.RefID;
                        NoteItemUse(deviceSource);
                        return true;
                    }
                    wearer.Body.UnequipItem(device.RefID);
                }
                if (isTempSexLoan) ((Job_Sex_Group)job).ClearWearerIfFailed(device.RefID, removeIfNew: true);
                device.SetBoundEquipSlot(prevDeviceSlot);
                deviceSource.AddItem(device);
                return false;
            }
            Item_Instance consumed = null;
            Inventory consumedSource = source;
            if (consumeInnerItem)
            {
                consumed = ItemUseNoteUtility.TakeOne(source, InnerItem.ID, wearer, out consumedSource);
                if (consumed == null) return false;
            }
            var fitted = WorldManager.Instantiate(itemID);
            if (fitted != null && wearer.CommitEquipItem(fitted.RefID, target: target))
            {
                if (wearer.Inventory.AddItem(fitted))
                {
                    committedItemRef = fitted.RefID;
                    if (consumed != null)
                    {
                        scr_System_CampaignManager.current.Unregister(consumed);
                        NoteItemUse(consumedSource);
                    }
                    return true;
                }
                wearer.Body.UnequipItem(fitted.RefID);
            }
            if (fitted != null) scr_System_CampaignManager.current.Unregister(fitted);
            if (consumed != null) consumedSource.AddItem(consumed);
            return false;
        }
        if (string.IsNullOrEmpty(comp.EquipEventID))
        {
            if (StillValid()) Commit();
        }
        else EquipmentEventUtility.Request(wearer, comp.EquipEventID, true, definition.DisplayName, StillValid, Commit,
            initiator: actor, getCommittedItemRef: () => committedItemRef);
    }

    static void StartChoice(Character_Trainable actor, string eventID, List<Event.EventEntry.Options> options)
    {
        var instance = new EventInstance(actor, eventID, "");
        instance.StoredOptions["equipmentOptions"] = options;
        if (instance.isValid) scr_UpdateHandler.current.EventHandler.StartEvent(instance, false);
    }
}
