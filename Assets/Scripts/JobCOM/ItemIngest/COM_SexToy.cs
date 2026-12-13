using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

/// <summary>
/// Dedicated handheld sex-toy command (dildo, vibrator used manually, onahole) under "Use [item]".
/// Inherits COM_Sex so penetration, lubrication, size/depth, expansion, first experience, and sex-scene repeat all run
/// through the standard sex pipeline using the unequipped item's ItemComponent_BodyInternal.
/// </summary>
[System.Serializable]
public class COM_SexToy : COM_Sex
{
    /// <summary>
    /// True when the toy acts as the penetrator on the doer side (dildo, vibrator);
    /// false when the toy acts as the penetrated receptacle on the receiver side (onahole).
    /// </summary>
    public bool toyActsAsDoer = true;

    Item_Base targetItem = null;
    [JsonIgnore] public Item_Base InnerItem => targetItem;

    public override void InitializeChildCOM(COM baseCOM, Item_Base item)
    {
        base.InitializeChildCOM(baseCOM, item);
        targetItem = item;
        ID = $"{ID}_{item.ID}";
        comTags.AddRange(item.Tags);
        comTags = comTags.Distinct().ToList();
    }

    static bool IsItemEquippedByOwner(Item_Instance item, Inventory inv, List<Character_Trainable> doers, List<Character_Trainable> receivers)
    {
        if (item == null) return true;
        if (inv is CharacterInventory ci && ci.FactionOwner?.Body != null && ci.FactionOwner.Body.IsEquipped(item.RefID))
            return true;
        if (doers != null)
            for (int i = 0; i < doers.Count; i++)
                if (doers[i]?.Body != null && doers[i].Body.IsEquipped(item.RefID)) return true;
        if (receivers != null)
            for (int i = 0; i < receivers.Count; i++)
                if (receivers[i]?.Body != null && receivers[i].Body.IsEquipped(item.RefID)) return true;
        return false;
    }

    static Item_Instance FindUnequippedInInventory(Inventory inv, string baseID, List<Character_Trainable> doers, List<Character_Trainable> receivers)
    {
        var item = FindUnequippedLocal(inv, baseID, doers, receivers);
        if (item != null) return item;
        var partners = ItemUseNoteUtility.Partners(inv);
        for (int i = 0; i < partners.Count; i++)
        {
            item = FindUnequippedLocal(partners[i].Inventory, baseID, doers, receivers);
            if (item != null) return item;
        }
        return null;
    }

    static Item_Instance FindUnequippedLocal(Inventory inv, string baseID, List<Character_Trainable> doers, List<Character_Trainable> receivers)
    {
        if (inv?.Contents == null || string.IsNullOrEmpty(baseID)) return null;
        var contents = inv.Contents;
        for (int i = 0; i < contents.Count; i++)
        {
            var item = contents[i];
            if (item == null || item.BaseID != baseID || item.Comp_BodyInternal == null) continue;
            if (!IsItemEquippedByOwner(item, inv, doers, receivers)) return item;
        }
        return null;
    }

    static bool ShouldUsePlayerToySelection(List<Character_Trainable> doers, Character_Trainable master, out scr_panel_COMmanager cm)
    {
        cm = scr_System_CampaignManager.current?.COMmanager;
        if (cm == null || !cm.HasToySelectionUI) return false;
        var player = scr_System_CampaignManager.current?.Player;
        if (player == null) return false;
        if (master == player) return true;
        if (doers == null || doers.Count == 0) return true;
        for (int i = 0; i < doers.Count; i++)
            if (doers[i] == player) return true;
        return false;
    }

    /// <summary>
    /// Finds an unequipped instance of this command's toy item in the doers'/receivers' personal inventories or any
    /// accessible faction inventory. When the player toy-selection UI is wired, requires and returns the exact
    /// toggled item for this BaseID (null if none is selected).
    /// </summary>
    internal Item_Instance FindUnequippedToy(Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers,
        Character_Trainable master = null, I_IsJobGiver jobFaction = null)
    {
        if (targetItem == null) return null;
        if (ShouldUsePlayerToySelection(doers, master, out var cm))
        {
            int selectedRef = cm.GetSelectedToyRef(targetItem.ID);
            if (selectedRef < 0) return null;
            return IsToyStillAvailable(selectedRef, job, doers, receivers, master)
                ? scr_System_CampaignManager.current?.FindItemInstanceByID(selectedRef)
                : null;
        }
        return FindAnyUnequippedToy(job, doers, receivers, master, jobFaction);
    }

    Item_Instance FindAnyUnequippedToy(Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers,
        Character_Trainable master = null, I_IsJobGiver jobFaction = null)
    {
        if (targetItem == null) return null;
        if (job is Job_Sex_Group sexJob)
        {
            var active = sexJob.FindActiveInHandToy(targetItem.ID);
            if (active != null) return active;
        }
        if (doers != null)
        {
            for (int i = 0; i < doers.Count; i++)
            {
                var found = FindUnequippedInInventory(doers[i]?.Inventory, targetItem.ID, doers, receivers);
                if (found != null) return found;
            }
        }
        if (master != null)
        {
            var found = FindUnequippedInInventory(master.Inventory, targetItem.ID, doers, receivers);
            if (found != null) return found;
        }
        if (job != null)
        {
            var factions = job.GetValidInventoryFactionsOf(doers, receivers, master);
            for (int i = 0; i < factions.Count; i++)
            {
                var found = FindUnequippedInInventory(factions[i]?.Inventory, targetItem.ID, doers, receivers);
                if (found != null) return found;
            }
        }
        var fallback = job?.ParentRoom?.FactionOwner ?? job?.FactionOwner ?? jobFaction;
        return FindUnequippedInInventory(fallback?.Inventory, targetItem.ID, doers, receivers);
    }

    /// <summary>
    /// Checks that a specific locked toy instance (by RefID) is still accessible and not currently equipped/inserted.
    /// </summary>
    internal bool IsToyStillAvailable(int itemRefID, Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers,
        Character_Trainable master = null)
    {
        if (itemRefID < 0) return false;
        var item = scr_System_CampaignManager.current?.FindItemInstanceByID(itemRefID);
        if (item == null || item.Comp_BodyInternal == null) return false;
        if (IsItemEquippedByOwner(item, null, doers, receivers)) return false;
        if (job is Job_Sex_Group sexJob && sexJob.HasActiveInHandToy(itemRefID)) return true;

        if (doers != null)
            for (int i = 0; i < doers.Count; i++)
                if (doers[i]?.Inventory != null && doers[i].Inventory.Contains(item)) return true;
        if (master?.Inventory != null && master.Inventory.Contains(item)) return true;

        if (job != null)
        {
            var factions = job.GetValidInventoryFactionsOf(doers, receivers, master);
            for (int i = 0; i < factions.Count; i++)
                if (ItemUseNoteUtility.PhysicalSource(factions[i]?.Inventory, item) != null) return true;
        }
        var fallback = job?.ParentRoom?.FactionOwner ?? job?.FactionOwner;
        return ItemUseNoteUtility.PhysicalSource(fallback?.Inventory, item) != null;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p))
            return false;
        if (targetItem == null) return true;
        if (FindUnequippedToy(p?.job, doers, receivers, p?.Master, jobFaction) == null)
        {
            if (tooltip != null && !scr_UpdateHandler.current.Updating)
            {
                bool hasAny = FindAnyUnequippedToy(p?.job, doers, receivers, p?.Master, jobFaction) != null;
                tooltip.Add(hasAny
                    ? LocalizeDictionary.QueryThenParse("ui_COM_selectToyFirst").Replace("$name$", targetItem.DisplayName)
                    : LocalizeDictionary.QueryThenParse("ui_COM_toyUnavailable"));
            }
            return false;
        }
        return true;
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p))
            return false;
        if (targetItem == null) return true;
        var single = doer != null ? new List<Character_Trainable>(1) { doer } : null;
        if (FindUnequippedToy(p?.job, single, null, p?.Master, jobFaction) == null)
        {
            if (tooltip != null && !scr_UpdateHandler.current.Updating)
            {
                bool hasAny = FindAnyUnequippedToy(p?.job, single, null, p?.Master, jobFaction) != null;
                tooltip.Add(hasAny
                    ? LocalizeDictionary.QueryThenParse("ui_COM_selectToyFirst").Replace("$name$", targetItem.DisplayName)
                    : LocalizeDictionary.QueryThenParse("ui_COM_toyUnavailable"));
            }
            return false;
        }
        return true;
    }

    public override string GetVariantDescription(int variantID, bool isDoer, int charaRef, string roomName,
        List<int> DoerRefs, List<int> ReceiverRefs, int masterRef)
    {
        var s = variants[variantID].GetVariantDescription(false, isDoer, charaRef, roomName, DoerRefs, ReceiverRefs, masterRef);
        return targetItem != null ? s.Replace("$name$", targetItem.DisplayName) : s;
    }

    public override string DisplayName(Job sourceJob, List<Character_Trainable> doerRefIDs,
        List<Character_Trainable> receiverRefIDs = null, bool excludeRequireExisting = false, int actorCountMult = 1)
    {
        var s = base.DisplayName(sourceJob, doerRefIDs, receiverRefIDs, excludeRequireExisting, actorCountMult);
        return targetItem != null ? s.Replace("$name$", targetItem.DisplayName) : s;
    }

    public override string DisplayName(int index = -1)
    {
        var s = base.DisplayName(index);
        return targetItem != null ? s.Replace("$name$", targetItem.DisplayName) : s;
    }

    public override string GetDescription_Begin(EvaluationPackage evp, int variantID)
        => Replace(base.GetDescription_Begin(evp, variantID));

    public override string GetDescription_Remove(EvaluationPackage evp, int variantID)
        => Replace(base.GetDescription_Remove(evp, variantID));

    public override string GetDescription_Ongoing(EvaluationPackage evp, int variantID)
        => Replace(base.GetDescription_Ongoing(evp, variantID));

    public override string GetDescription_OnComplete(EvaluationPackage evp, int variantID)
        => Replace(base.GetDescription_OnComplete(evp, variantID));

    public override string Replace(string s)
        => targetItem != null ? s.Replace("$name$", targetItem.DisplayName) : s;
}
