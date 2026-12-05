using System.Collections.Generic;
using Newtonsoft.Json;

/// <summary>
/// In-place interaction command for an already-equipped sex device (vibrating dildo, anal plug, anal tail, anal beads).
/// Spawns one ActionPackage_ItemSex per matching equipped Item_Instance on the wearer (e.g. separate buttons for a
/// vaginal and an anal vibrating dildo worn simultaneously), operating on the occupied organ without unequipping it.
/// When useEventID is set, executing the command starts that event with the item/organ/initiator bound so all stateful
/// logic (e.g. anal beads push/pull depth stored in a character kojo variable) lives purely in Event JSON.
/// </summary>
[System.Serializable]
public class COM_EquippedToy : COM_Sex
{
    /// <summary>Item tags that qualify an equipped item for this command (at least one must match).</summary>
    public List<string> equippedItemTags = new List<string>();
    /// <summary>Optional organ tags (e.g. ["vagina", "anus"]). Empty = any organ the item is fitted to.</summary>
    public List<string> targetOrganTags = new List<string>();
    /// <summary>Optional Event ID to start on accepted execution instead of running penetration directly (e.g. Equipment_AnalBeads_Push / Pull).</summary>
    public string useEventID = "";
    /// <summary>True for a folder parent COM (e.g. "Use $targetname$'s $item$" for anal beads) that opens its child commands.</summary>
    public bool isEquippedFolder = false;

    [JsonIgnore] public override bool isHiddenParent => !isEquippedFolder && base.isHiddenParent;

    internal Character_Trainable ResolveWearer(List<Character_Trainable> doers, List<Character_Trainable> receivers)
    {
        if (selfOnly || receivers == null || receivers.Count == 0)
            return doers != null && doers.Count > 0 ? doers[0] : null;
        return receivers[0];
    }

    internal List<(Item_Instance item, BodyInternal_Instance organ)> FindMatchingEquipped(Character_Trainable wearer)
    {
        var results = new List<(Item_Instance, BodyInternal_Instance)>();
        if (wearer?.Body == null || equippedItemTags == null || equippedItemTags.Count == 0) return results;
        var refs = wearer.Body.EquippedItemRefs;
        if (refs == null || refs.Count == 0) return results;
        var seen = new HashSet<int>();
        for (int i = 0; i < refs.Count; i++)
        {
            int refID = refs[i];
            if (!seen.Add(refID)) continue;
            var item = wearer.Body.ResolveEquip(refID);
            if (item == null || item.Comp_BodyInternal == null || item.Tags == null) continue;
            bool tagMatch = false;
            for (int t = 0; t < equippedItemTags.Count; t++)
            {
                if (item.Tags.Contains(equippedItemTags[t])) { tagMatch = true; break; }
            }
            if (!tagMatch) continue;
            var organ = wearer.Body.GetInternalByEquipRef(refID);
            if (organ == null) continue;
            if (targetOrganTags != null && targetOrganTags.Count > 0 && !organ.hasAnyTag(targetOrganTags)) continue;
            results.Add((item, organ));
        }
        return results;
    }

    internal List<ActionPackage> MakeEquippedPackages(Job job, List<int> doers, List<int> receivers, int masterRef)
    {
        var list = new List<ActionPackage>();
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return list;
        int wearerRef = (selfOnly || receivers == null || receivers.Count == 0)
            ? (doers != null && doers.Count > 0 ? doers[0] : -1)
            : receivers[0];
        var wearer = wearerRef >= 0 ? campaign.FindInstanceByID(wearerRef) : null;
        if (wearer == null) return list;

        var matches = FindMatchingEquipped(wearer);
        for (int i = 0; i < matches.Count; i++)
        {
            var (item, organ) = matches[i];
            var ap = new ActionPackage_ItemSex(job, this, new List<int>(doers), new List<int>(receivers), masterRef);
            ap.itemSexSourceRef = item.RefID;
            ap.itemSexSourceItem = item;
            ap.itemSexTargetOrgan = organ;
            ap.allowSelfOccupiedOrgan = true;
            ap.requireSourceEquipped = true;
            ap.RefreshDisplayKeys();
            list.Add(ap);
        }
        return list;
    }

    internal ActionPackage BindFolderPackage(ActionPackage ap, List<int> doers, List<int> receivers)
    {
        if (ap is ActionPackage_ItemSex itemSex)
        {
            var campaign = scr_System_CampaignManager.current;
            int wearerRef = (selfOnly || receivers == null || receivers.Count == 0)
                ? (doers != null && doers.Count > 0 ? doers[0] : -1)
                : receivers[0];
            var wearer = wearerRef >= 0 ? campaign?.FindInstanceByID(wearerRef) : null;
            var matches = FindMatchingEquipped(wearer);
            if (matches.Count > 0)
            {
                itemSex.itemSexSourceRef = matches[0].item.RefID;
                itemSex.itemSexSourceItem = matches[0].item;
                itemSex.itemSexTargetOrgan = matches[0].organ;
                itemSex.allowSelfOccupiedOrgan = true;
                itemSex.requireSourceEquipped = true;
                itemSex.RefreshDisplayKeys();
            }
        }
        return ap;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p))
            return false;
        var wearer = ResolveWearer(doers, receivers);
        if (wearer == null) return false;
        if (p is ActionPackage_ItemSex itemSex && itemSex.itemSexSourceRef != -1)
        {
            if (!itemSex.requireSourceEquipped) return itemSex.ResolveSourceItem() != null;
            return wearer.Body != null && wearer.Body.IsEquipped(itemSex.itemSexSourceRef);
        }
        return FindMatchingEquipped(wearer).Count > 0;
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p))
            return false;
        if (p is ActionPackage_ItemSex itemSex && itemSex.itemSexSourceRef != -1)
        {
            if (!itemSex.requireSourceEquipped) return itemSex.ResolveSourceItem() != null;
            return doer?.Body != null && doer.Body.IsEquipped(itemSex.itemSexSourceRef);
        }
        return FindMatchingEquipped(doer).Count > 0;
    }
}
