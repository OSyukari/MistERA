using Newtonsoft.Json;
using UnityEngine;

public class ItemComponentTemplate_BodyInternal : I_ItemComponentTemplate_Comp
{
    /// <summary>BodyInternal_Base ID instantiated by this item (e.g. "strapon_penis_base", "onahole_vagina_base").</summary>
    public string internalBaseID = "";
    /// <summary>Optional fixed dimensions (> 0 overrides the BodyInternal_Base default).</summary>
    public float fixedSize = 0f;
    public float fixedDepth = 0f;
    public float fixedVolume = 0f;
    /// <summary>Optional fixed physical volume in ml (> 0 overrides geometric approximation from size/depth).</summary>
    public float fixedPhysicalVolume = 0f;
    /// <summary>When true (strap-on), attaches the artificial organ to the host body part while equipped, so the wearer counts as
    /// having that organ; false (default) for handheld / inserted toys (e.g. dildo or vibrator inserted in a cavity).</summary>
    public bool attachWhenEquipped = false;
    /// <summary>When true (double strap-on), penetrating a target also stimulates the wearer's organ occupied by this item.</summary>
    public bool stimulatesWearerOrgan = false;
    /// <summary>Strength multiplier for wearer-side stimulation (stimulatesWearerOrgan, and the cumOrganBaseID relay).</summary>
    public float wearerStimulationRatio = 1f;
    /// <summary>Worn item that ejaculates (strap-on only, attachWhenEquipped); empty (default) = it cannot cum. A
    /// BodyInternal_Base whose sensitivityClassString is the wearer's organ class the item's stimulation is relayed to and
    /// whose climax makes it cum (penis bases: C - the clit), and whose volumeRatio sizes the load from the wearer's
    /// height / weight, like a natural penis (e.g. "penis_humanoid_base", "penis_beast_base").</summary>
    public string cumOrganBaseID = "";
    /// <summary>With cumOrganBaseID: race of the semen (e.g. "creature_beastRace_horse"); empty = the wearer's own.</summary>
    public string cumRaceID = "";

    public bool TryValidate(out string errorMsg)
    {
        errorMsg = "";
        if (string.IsNullOrEmpty(internalBaseID))
            errorMsg += "ItemComponentTemplate_BodyInternal: missing internalBaseID\n";
        return errorMsg == "";
    }

    public ItemComponent_Base Instantiate(Item_Base itemBase)
    {
        return new ItemComponent_BodyInternal(itemBase);
    }
}

[System.Serializable]
public class ItemComponent_BodyInternal : ItemComponent_Base
{
    [JsonIgnore] public override string CompType => "ItemComponent_BodyInternal";
    [JsonIgnore] public override bool Stackable => false;

    /// <summary>
    /// Item-owned artificial organ instance (preserves lubrication, contents, traces even while unequipped).
    /// Attached to the host BodyPart_Instance's runtime organ list while the item is worn.
    /// </summary>
    [JsonProperty] public BodyInternal_Instance internalInstance = null;

    [JsonIgnore] string _tooltip = null;
    [JsonIgnore] public override string Tooltip
    {
        get
        {
            if (_tooltip == null)
            {
                var tpl = CompTemplate?.comp_BodyInternal;
                if (tpl != null)
                {
                    var organ = internalInstance;
                    float size = organ != null ? organ.Size : tpl.fixedSize;
                    float depth = organ != null ? organ.Depth : tpl.fixedDepth;
                    if (size <= 0f || depth <= 0f)
                    {
                        var baseDef = scr_System_Serializer.current?.GetByNameOrID_BodyInternal_Base(tpl.internalBaseID);
                        if (baseDef != null)
                        {
                            if (size <= 0f) size = baseDef.fixedSize;
                            if (depth <= 0f) depth = baseDef.fixedDepth;
                        }
                    }
                    string key = LocalizeDictionary.QueryThenParse("ItemComponent_BodyInternal_tooltip");
                    if (key != "ItemComponent_BodyInternal_tooltip" && (size > 0f || depth > 0f))
                        _tooltip = key.Replace("$size$", size.ToString("0.#")).Replace("$depth$", depth.ToString("0.#"));
                    else
                        _tooltip = "";
                }
                else _tooltip = "";
            }
            if (internalInstance == null) return _tooltip;
            string extra = BuildLiveStateTooltip(internalInstance);
            if (string.IsNullOrEmpty(extra)) return _tooltip;
            return string.IsNullOrEmpty(_tooltip) ? extra : _tooltip + "\n" + extra;
        }
    }

    static string BuildLiveStateTooltip(BodyInternal_Instance organ)
    {
        var lines = new System.Collections.Generic.List<string>(2);
        if (organ.canContain && organ.Contains != null && organ.Contains.Count > 0)
        {
            var parts = new System.Collections.Generic.List<string>(organ.Contains.Count);
            for (int i = 0; i < organ.Contains.Count; i++)
            {
                var c = organ.Contains[i];
                if (c == null) continue;
                float ml = c.Comp_Ingestible != null ? c.Comp_Ingestible.amount : 0f;
                parts.Add(ml > 0f ? $"{c.DisplayName} {ml:0.#}ml" : c.DisplayName);
            }
            if (parts.Count > 0)
            {
                string hdr = LocalizeDictionary.QueryThenParse("ItemComponent_BodyInternal_contents");
                lines.Add((hdr != "ItemComponent_BodyInternal_contents" ? hdr : "Contents: $list$").Replace("$list$", string.Join(", ", parts)));
            }
        }
        if (organ.HasTraces)
        {
            var parts = new System.Collections.Generic.List<string>(organ.Traces.Count);
            for (int i = 0; i < organ.Traces.Count; i++)
            {
                var t = organ.Traces[i];
                if (t == null || t.amount <= 0f) continue;
                string label = TraceUtility.GetDisplayName(t, organ);
                parts.Add($"{label} {t.amount:0.#}ml");
            }
            if (parts.Count > 0)
            {
                string hdr = LocalizeDictionary.QueryThenParse("ItemComponent_BodyInternal_traces");
                lines.Add((hdr != "ItemComponent_BodyInternal_traces" ? hdr : "Surface: $list$").Replace("$list$", string.Join(", ", parts)));
            }
        }
        return lines.Count > 0 ? string.Join("\n", lines) : "";
    }

    public ItemComponent_BodyInternal() { }

    public ItemComponent_BodyInternal(Item_Base itemBase)
    {
        this.parent = itemBase;
        this.parentID = itemBase.ID;
    }

    public override bool canMergeWith(ItemComponent_Base other) => false;

    [JsonIgnore] public string InternalBaseID => CompTemplate?.comp_BodyInternal?.internalBaseID ?? "";
    [JsonIgnore] public bool AttachWhenEquipped => CompTemplate?.comp_BodyInternal?.attachWhenEquipped ?? false;
    [JsonIgnore] public bool StimulatesWearerOrgan => CompTemplate?.comp_BodyInternal?.stimulatesWearerOrgan ?? false;
    [JsonIgnore] public float WearerStimulationRatio => CompTemplate?.comp_BodyInternal?.wearerStimulationRatio ?? 1f;
    [JsonIgnore] public string CumRaceID => CompTemplate?.comp_BodyInternal?.cumRaceID ?? "";
    /// <summary>The organ base this worn item ejaculates as (cumOrganBaseID), null when it cannot cum.</summary>
    [JsonIgnore] public BodyInternal_Base CumOrganBase
    {
        get
        {
            var tpl = CompTemplate?.comp_BodyInternal;
            if (tpl == null || !tpl.attachWhenEquipped || string.IsNullOrEmpty(tpl.cumOrganBaseID)) return null;
            return scr_System_Serializer.current?.GetByNameOrID_BodyInternal_Base(tpl.cumOrganBaseID);
        }
    }

    /// <summary>Approximated physical volume (ml / cm^3) without forcing lazy instantiation of internalInstance.</summary>
    [JsonIgnore]
    public float ApproxVolume
    {
        get
        {
            var tpl = CompTemplate?.comp_BodyInternal;
            if (tpl != null && tpl.fixedPhysicalVolume > 0f) return tpl.fixedPhysicalVolume;
            if (internalInstance != null) return internalInstance.ApproxVolume;
            if (tpl == null) return 0f;
            var baseDef = scr_System_Serializer.current?.GetByNameOrID_BodyInternal_Base(tpl.internalBaseID);
            if (baseDef != null && baseDef.fixedPhysicalVolume > 0f) return baseDef.fixedPhysicalVolume;
            float c = tpl.fixedSize > 0f ? tpl.fixedSize : (baseDef?.fixedSize ?? 0f);
            float l = tpl.fixedDepth > 0f ? tpl.fixedDepth : (baseDef?.fixedDepth ?? 0f);
            if (c <= 0f || l <= 0f) return 0f;
            float shape = baseDef != null && baseDef.volumeShapeFactor > 0f ? baseDef.volumeShapeFactor : 0.85f;
            return (c * c / (4f * Mathf.PI)) * l * shape;
        }
    }

    /// <summary>
    /// Lazily initializes and returns the item-owned artificial BodyInternal_Instance.
    /// </summary>
    public BodyInternal_Instance GetOrCreateInternal(int ownerItemRefID)
    {
        var tpl = CompTemplate?.comp_BodyInternal;
        if (tpl == null || string.IsNullOrEmpty(tpl.internalBaseID)) return null;
        if (internalInstance == null)
        {
            var inst = new BodyInternal_Instance();
            if (!inst.InitializeArtificial(tpl.internalBaseID, ownerItemRefID, tpl.fixedSize, tpl.fixedDepth, tpl.fixedVolume))
            {
                Debug.LogError($"ItemComponent_BodyInternal: unknown BodyInternal_Base [{tpl.internalBaseID}] on [{parentID}]");
                return null;
            }
            internalInstance = inst;
            _tooltip = null;
        }
        else if (ownerItemRefID >= 0)
        {
            internalInstance.sourceItemRef = ownerItemRefID;
        }
        return internalInstance;
    }
}
