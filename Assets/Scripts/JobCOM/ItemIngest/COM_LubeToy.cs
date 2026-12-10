using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

/// <summary>
/// Applies lubricant (consumable_lube) to either:
/// - a worn external organ (biological penis or worn strap-on) as trace_lube (applyToWornOrgan = true, under Use [Lubricant]), or
/// - an unequipped handheld toy (onahole -> Ingest into contents; dildo/vibrator -> trace_lube on surface) (applyToWornOrgan = false, under Use [toy]).
/// </summary>
[System.Serializable]
public class COM_LubeToy : COM
{
    public const string LubeItemID = "consumable_lube";
    public const string LubeTraceID = "trace_lube";

    /// <summary>True = coat target's worn organ (organTag, e.g. "penis" / strap-on); false = lube unequipped InnerItem toy.</summary>
    public bool applyToWornOrgan = false;
    public string organTag = "penis";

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

    static Inventory FindInventoryWithItem(string baseID, Job job, List<Character_Trainable> doers, Character_Trainable master, I_IsJobGiver jobFaction, bool requireUnequipped = false, List<Character_Trainable> receivers = null)
    {
        if (string.IsNullOrEmpty(baseID)) return null;
        bool HasMatch(Inventory inv)
        {
            if (inv?.Contents == null) return false;
            var contents = inv.Contents;
            for (int i = 0; i < contents.Count; i++)
            {
                var it = contents[i];
                if (it == null || it.BaseID != baseID) continue;
                if (!requireUnequipped) return true;
                if (it.Comp_BodyInternal == null) continue;
                if (inv is CharacterInventory ci && ci.FactionOwner?.Body != null && ci.FactionOwner.Body.IsEquipped(it.RefID)) continue;
                bool worn = false;
                if (doers != null)
                    for (int d = 0; d < doers.Count && !worn; d++)
                        if (doers[d]?.Body != null && doers[d].Body.IsEquipped(it.RefID)) worn = true;
                if (receivers != null)
                    for (int r = 0; r < receivers.Count && !worn; r++)
                        if (receivers[r]?.Body != null && receivers[r].Body.IsEquipped(it.RefID)) worn = true;
                if (!worn) return true;
            }
            return false;
        }

        if (doers != null)
            for (int i = 0; i < doers.Count; i++)
                if (HasMatch(doers[i]?.Inventory)) return doers[i].Inventory;
        if (HasMatch(master?.Inventory)) return master.Inventory;

        if (job != null)
        {
            var factions = job.GetValidInventoryFactionsOf(doers, receivers, master);
            for (int i = 0; i < factions.Count; i++)
                if (HasMatch(factions[i]?.Inventory)) return factions[i].Inventory;
        }
        var fallback = job?.ParentRoom?.FactionOwner ?? job?.FactionOwner ?? jobFaction;
        return HasMatch(fallback?.Inventory) ? fallback.Inventory : null;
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

    static Item_Instance FindUnequippedToy(string baseID, Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers, Character_Trainable master, I_IsJobGiver jobFaction)
    {
        if (job is Job_Sex_Group sexJob)
        {
            var active = sexJob.FindActiveInHandToy(baseID);
            if (active != null) return active;
        }
        if (ShouldUsePlayerToySelection(doers, master, out var cm))
        {
            int selectedRef = cm.GetSelectedToyRef(baseID);
            if (selectedRef < 0) return null;
            var item = scr_System_CampaignManager.current?.FindItemInstanceByID(selectedRef);
            if (item == null || item.BaseID != baseID || item.Comp_BodyInternal == null) return null;
            // Verify still unequipped and in an accessible inventory
            if (doers != null)
                for (int d = 0; d < doers.Count; d++)
                    if (doers[d]?.Body != null && doers[d].Body.IsEquipped(selectedRef)) return null;
            if (receivers != null)
                for (int r = 0; r < receivers.Count; r++)
                    if (receivers[r]?.Body != null && receivers[r].Body.IsEquipped(selectedRef)) return null;
            if (doers != null)
                for (int d = 0; d < doers.Count; d++)
                    if (doers[d]?.Inventory != null && doers[d].Inventory.Contains(item)) return item;
            if (master?.Inventory != null && master.Inventory.Contains(item)) return item;
            if (job != null)
            {
                var factions = job.GetValidInventoryFactionsOf(doers, receivers, master);
                for (int i = 0; i < factions.Count; i++)
                    if (factions[i]?.Inventory != null && factions[i].Inventory.Contains(item)) return item;
            }
            var fallback = job?.ParentRoom?.FactionOwner ?? job?.FactionOwner ?? jobFaction;
            return fallback?.Inventory != null && fallback.Inventory.Contains(item) ? item : null;
        }
        var inv = FindInventoryWithItem(baseID, job, doers, master, jobFaction, requireUnequipped: true, receivers: receivers);
        if (inv?.Contents == null) return null;
        for (int i = 0; i < inv.Contents.Count; i++)
        {
            var it = inv.Contents[i];
            if (it == null || it.BaseID != baseID || it.Comp_BodyInternal == null) continue;
            if (inv is CharacterInventory ci && ci.FactionOwner?.Body != null && ci.FactionOwner.Body.IsEquipped(it.RefID)) continue;
            bool worn = false;
            if (doers != null)
                for (int d = 0; d < doers.Count && !worn; d++)
                    if (doers[d]?.Body != null && doers[d].Body.IsEquipped(it.RefID)) worn = true;
            if (receivers != null)
                for (int r = 0; r < receivers.Count && !worn; r++)
                    if (receivers[r]?.Body != null && receivers[r].Body.IsEquipped(it.RefID)) worn = true;
            if (!worn) return it;
        }
        return null;
    }

    internal bool HasRequiredItems(Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers, Character_Trainable master, I_IsJobGiver jobFaction = null)
    {
        string lubeID = applyToWornOrgan && targetItem != null ? targetItem.ID : LubeItemID;
        if (FindInventoryWithItem(lubeID, job, doers, master, jobFaction, receivers: receivers) == null) return false;
        if (!applyToWornOrgan && targetItem != null)
            return FindUnequippedToy(targetItem.ID, job, doers, receivers, master, jobFaction) != null;
        return true;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p))
            return false;
        if (!HasRequiredItems(p?.job, doers, receivers, p?.Master, jobFaction))
        {
            if (tooltip != null && !scr_UpdateHandler.current.Updating)
                tooltip.Add(LocalizeDictionary.QueryThenParse("ui_COM_toyUnavailable"));
            return false;
        }
        return true;
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p))
            return false;
        var single = doer != null ? new List<Character_Trainable>(1) { doer } : null;
        if (!HasRequiredItems(p?.job, single, null, p?.Master, jobFaction))
        {
            if (tooltip != null && !scr_UpdateHandler.current.Updating)
                tooltip.Add(LocalizeDictionary.QueryThenParse("ui_COM_toyUnavailable"));
            return false;
        }
        return true;
    }

    internal void Apply(Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers, Character_Trainable master, Character_Trainable actor, Character_Trainable target)
    {
        string lubeID = applyToWornOrgan && targetItem != null ? targetItem.ID : LubeItemID;
        var lubeInv = FindInventoryWithItem(lubeID, job, doers, master, null, receivers: receivers);
        if (lubeInv == null) return;

        if (applyToWornOrgan)
        {
            if (target?.Body == null) return;
            var organ = target.Body.GetRandomInternalWithTag(organTag);
            if (organ == null || !organ.AllowTraces) return;
            var taken = lubeInv.RemoveItem(lubeID, 1);
            if (taken == null || taken.Count == 0 || taken[0] == null) return;
            var lubeItem = taken[0];
            ItemUseNoteUtility.Note(lubeInv, actor, lubeID, 1, DisplayName());
            float amount = lubeItem.Comp_Ingestible != null && lubeItem.Comp_Ingestible.amount > 0f ? lubeItem.Comp_Ingestible.amount : 5f;
            TraceUtility.ApplyLiquidTrace(organ, LubeTraceID, amount, actor);
            scr_System_CampaignManager.current.Unregister(lubeItem);
            return;
        }

        if (targetItem == null) return;
        var toy = FindUnequippedToy(targetItem.ID, job, doers, receivers, master, null);
        var toyOrgan = toy?.Comp_BodyInternal?.GetOrCreateInternal(toy.RefID);
        if (toyOrgan == null) return;
        // first use in this scene of a toy from storage: noted in that faction's daily report
        if (job is Job_Sex_Group sg && sg.RegisterActiveSexToy(toy, -1))
            ItemUseNoteUtility.NoteInPlace(toy, job, doers, receivers, master, actor, DisplayName());

        var removed = lubeInv.RemoveItem(lubeID, 1);
        if (removed == null || removed.Count == 0 || removed[0] == null) return;
        var consumed = removed[0];
        if (toyOrgan.canContain)
        {
            if (!toyOrgan.Ingest(consumed)) lubeInv.AddItem(consumed);
            else ItemUseNoteUtility.Note(lubeInv, actor, lubeID, 1, DisplayName());
        }
        else if (toyOrgan.AllowTraces)
        {
            float amount = consumed.Comp_Ingestible != null && consumed.Comp_Ingestible.amount > 0f ? consumed.Comp_Ingestible.amount : 5f;
            TraceUtility.ApplyLiquidTrace(toyOrgan, LubeTraceID, amount, actor);
            scr_System_CampaignManager.current.Unregister(consumed);
            ItemUseNoteUtility.Note(lubeInv, actor, lubeID, 1, DisplayName());
        }
        else
        {
            lubeInv.AddItem(consumed);
        }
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

    public override string Replace(string s)
        => targetItem != null ? s.Replace("$name$", targetItem.DisplayName) : s;
}
