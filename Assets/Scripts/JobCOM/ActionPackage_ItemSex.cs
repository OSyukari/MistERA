using System;
using System.Collections.Generic;
using System.ComponentModel;
using Newtonsoft.Json;

/// <summary>
/// Generic item-backed sex/penetration ActionPackage (ActionPackageClass: "ActionPackage_ItemSex").
/// Used by both:
/// 1) Event-driven item insertions (equipping dildos/plugs/tails/double strap-ons/bottles, administering enemas,
///    or event-driven equipped toy interactions such as anal beads push/pull).
/// 2) Direct in-place equipped-device commands (COM_EquippedToy without useEventID: vibrating dildos, anal plugs).
/// </summary>
public class ActionPackage_ItemSex : ActionPackage_Sex
{
    /// <summary>Exact Item_Instance RefID supplying the artificial penetrator organ (-1 if unset). Serialized when >= 0 so ongoing sex acts survive save/load.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    [DefaultValue(-1)]
    internal int itemSexSourceRef = -1;
    /// <summary>Direct Item_Instance fallback (e.g. virtual wardrobe items with negative RefID).</summary>
    [JsonIgnore] internal Item_Instance itemSexSourceItem = null;
    /// <summary>Pinned target cavity organ on the receiver (or doer for solo acts).</summary>
    [JsonIgnore] internal BodyInternal_Instance itemSexTargetOrgan = null;
    /// <summary>
    /// True when the inserting/active item occupies itemSexTargetOrgan: exempts that exact organ from
    /// IsOccupiedByEquipment guards and allows surface lube transfer from the item onto it.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    [DefaultValue(false)]
    internal bool allowSelfOccupiedOrgan = false;
    /// <summary>True when created by COM_EquippedToy for an in-place equipped device: revalidates equipped state each round.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    [DefaultValue(false)]
    internal bool requireSourceEquipped = false;

    public ActionPackage_ItemSex() : base() { }

    public ActionPackage_ItemSex(Job job, COM targetCOM, List<int> doer, List<int> receiver, int masterRef, bool isforced = false)
        : base(job, targetCOM, doer, receiver, masterRef, isforced)
    {
        toggleRepeat = job is Job_Sex_Group && (targetCOM == null || !targetCOM.comTags.Contains("norepeat"));
    }

    public override void ReInitializeCOM(Job job, COM targetCOM, List<int> doer, List<int> receiver, int masterRef = -1, bool resetDuration = true)
    {
        base.ReInitializeCOM(job, targetCOM, doer, receiver, masterRef, resetDuration);
        toggleRepeat = job is Job_Sex_Group && (targetCOM == null || !targetCOM.comTags.Contains("norepeat"));
    }

    internal Character_Trainable Wearer
    {
        get
        {
            if (targetCOM is COM_EquippedToy eq && eq.selfOnly)
                return DoerRefs.Count > 0 ? scr_System_CampaignManager.current?.FindInstanceByID(DoerRefs[0]) : null;
            if (ReceiverRefs.Count > 0) return scr_System_CampaignManager.current?.FindInstanceByID(ReceiverRefs[0]);
            if (DoerRefs.Count > 0) return scr_System_CampaignManager.current?.FindInstanceByID(DoerRefs[0]);
            return null;
        }
    }

    internal void EnsureEquippedBinding()
    {
        if (targetCOM is not COM_EquippedToy eq) return;
        var wearer = Wearer;
        if (wearer?.Body == null) return;
        if (itemSexSourceRef != -1 && wearer.Body.IsEquipped(itemSexSourceRef))
        {
            if (itemSexSourceItem == null) itemSexSourceItem = wearer.Body.ResolveEquip(itemSexSourceRef);
            if (itemSexTargetOrgan == null) itemSexTargetOrgan = wearer.Body.GetInternalByEquipRef(itemSexSourceRef);
            allowSelfOccupiedOrgan = true;
            requireSourceEquipped = true;
            return;
        }
        var matches = eq.FindMatchingEquipped(wearer);
        if (matches.Count > 0)
        {
            itemSexSourceRef = matches[0].item.RefID;
            itemSexSourceItem = matches[0].item;
            itemSexTargetOrgan = matches[0].organ;
            allowSelfOccupiedOrgan = true;
            requireSourceEquipped = true;
        }
        else
        {
            itemSexSourceRef = -1;
            itemSexSourceItem = null;
            itemSexTargetOrgan = null;
        }
    }

    internal Item_Instance ResolveSourceItem()
    {
        EnsureEquippedBinding();
        if (itemSexSourceItem != null) return itemSexSourceItem;
        if (itemSexSourceRef != -1)
        {
            var wearer = Wearer;
            var resolved = wearer?.Body?.ResolveEquip(itemSexSourceRef);
            if (resolved != null) return resolved;
            if (itemSexSourceRef >= 0) return scr_System_CampaignManager.current?.FindItemInstanceByID(itemSexSourceRef);
        }
        return null;
    }

    internal BodyInternal_Instance ResolveTargetOrgan()
    {
        EnsureEquippedBinding();
        if (itemSexTargetOrgan != null) return itemSexTargetOrgan;
        if (itemSexSourceRef != -1)
        {
            var organ = Wearer?.Body?.GetInternalByEquipRef(itemSexSourceRef);
            if (organ != null) { itemSexTargetOrgan = organ; return organ; }
        }
        return null;
    }

    internal bool ExemptsOccupiedOrgan(BodyInternal_Instance organ)
        => allowSelfOccupiedOrgan && organ != null && organ == ResolveTargetOrgan();

    internal void RefreshDisplayKeys()
    {
        var item = ResolveSourceItem();
        var wearer = Wearer;
        var organ = ResolveTargetOrgan();
        if (keyReplaceDictionary == null) keyReplaceDictionary = new Dictionary<string, string>();
        if (item != null) keyReplaceDictionary["$item$"] = item.DisplayName;
        // item commands named "使用$name$" (com_useItem) - same item
        if (item != null && !keyReplaceDictionary.ContainsKey("$name$")) keyReplaceDictionary["$name$"] = item.DisplayName;
        if (wearer != null) keyReplaceDictionary["$targetname$"] = wearer.FirstName;
        if (organ != null) keyReplaceDictionary["$organ$"] = organ.DisplayName;
        if (item != null && item.boundEquipSlot != BodyPartEquipSlot.None)
            keyReplaceDictionary["$slot$"] = LocalizeDictionary.QueryThenParse("equip_slot_" + item.boundEquipSlot, item.boundEquipSlot.ToString());
    }

    [JsonIgnore]
    public override string DisplayName
    {
        get
        {
            RefreshDisplayKeys();
            string s = base.DisplayName;
            if (keyReplaceDictionary != null)
            {
                foreach (var kv in keyReplaceDictionary)
                    if (!string.IsNullOrEmpty(kv.Key)) s = s.Replace(kv.Key, kv.Value ?? "");
            }
            return s;
        }
    }

    public override string GetTooltips(string s)
    {
        RefreshDisplayKeys();
        s = base.GetTooltips(s);
        if (keyReplaceDictionary != null)
        {
            foreach (var kv in keyReplaceDictionary)
                if (!string.IsNullOrEmpty(kv.Key)) s = s.Replace(kv.Key, kv.Value ?? "");
        }
        return s;
    }

    static readonly string[] OrganConflictTags = { "vagina", "anus", "mouth", "nipple", "clit", "penis" };

    [JsonIgnore]
    public override List<string> receiverBodyTags
    {
        get
        {
            var baseTags = base.receiverBodyTags;
            if (baseTags != null && baseTags.Count > 0) return baseTags;
            var organ = ResolveTargetOrgan();
            if (organ != null)
            {
                var matched = new List<string>(1);
                for (int i = 0; i < OrganConflictTags.Length; i++)
                    if (organ.hasTag(OrganConflictTags[i])) matched.Add(OrganConflictTags[i]);
                if (matched.Count > 0) return matched;
            }
            return baseTags;
        }
    }

    protected override string DescriptionText(bool isDoer, int charaRef, bool withRoomName = false)
    {
        RefreshDisplayKeys();
        return base.DescriptionText(isDoer, charaRef, withRoomName);
    }

    protected override bool PreEvaluate()
    {
        EnsureEquippedBinding();
        RefreshDisplayKeys();
        if (requireSourceEquipped)
        {
            var wearer = Wearer;
            var item = ResolveSourceItem();
            if (wearer?.Body == null || item == null || !wearer.Body.IsEquipped(item.RefID))
            {
                tooltip.Add(LocalizeDictionary.QueryThenParse("ui_COM_deviceRemoved"));
                isValid = false;
                return false;
            }
            itemSexTargetOrgan = wearer.Body.GetInternalByEquipRef(item.RefID);
        }
        return base.PreEvaluate();
    }

    protected override void Execution(MessageCollect m = null, List<Action> eventCollector = null)
    {
        if (targetCOM is COM_EquippedToy eq && !string.IsNullOrEmpty(eq.useEventID))
        {
            // Event-driven equipped item interaction (e.g. vibrator config, anal beads push/pull): let the event own AP execution and state.
            executeSuccessful = true;
            PackageRepeat = false;
            var wearer = Wearer;
            var item = ResolveSourceItem();
            var initiator = DoerRefs.Count > 0 ? scr_System_CampaignManager.current?.FindInstanceByID(DoerRefs[0]) : wearer;
            if (eq.useEventID == EquipmentEventUtility.ConfigDeviceEventID)
            {
                if (wearer != null && initiator != null && item != null)
                    EquipmentEventUtility.RequestDeviceConfig(wearer, initiator, item);
                return;
            }
            var organ = ResolveTargetOrgan();
            var manager = scr_UpdateHandler.current?.EventHandler;
            var def = scr_System_Serializer.current?.GetEventByID(eq.useEventID);
            if (wearer != null && item != null && organ != null && manager != null && def != null && !manager.BlockedWithoutTargets(def, wearer))
            {
                var ev = new EventInstance(wearer, eq.useEventID, "", immediateInit: false);
                if (initiator != null && initiator == scr_System_CampaignManager.current?.Player)
                    ev.displayOverride = true;
                EquipmentEventUtility.BindItemSexContext(ev, item, organ, wearer, initiator);
                ev.AppendStrings["item"] = new List<string> { item.DisplayName };
                ev.AppendStrings["organ"] = new List<string> { organ.DisplayNameFull };
                ev.LoadNext(def, "");
                if (ev.isValid) manager.StartEvent(ev, false);
            }
            return;
        }
        base.Execution(m, eventCollector);
    }

    protected override ActionPackage CopyPackage()
    {
        var copy = new ActionPackage_ItemSex(job, targetCOM, DoerRefs, ReceiverRefs, masterRef, is_Forced);
        copy.SetVariantID(this.validVariant);
        copy.duration = this.duration;
        copy.itemSexSourceRef = this.itemSexSourceRef;
        copy.itemSexSourceItem = this.itemSexSourceItem;
        copy.itemSexTargetOrgan = this.itemSexTargetOrgan;
        copy.allowSelfOccupiedOrgan = this.allowSelfOccupiedOrgan;
        copy.requireSourceEquipped = this.requireSourceEquipped;
        copy.RefreshDisplayKeys();
        return copy;
    }
}
