using System.Collections.Generic;
using Newtonsoft.Json;

[System.Serializable]
public class VibrationLevelDef
{
    public int level = 0;
    public string labelKey = "";
    public float strength = 0f;
    public int intervalMinutes = 0;
    public bool holdDecay = false;
}

public class ItemComponentTemplate_Vibrator : I_ItemComponentTemplate_Comp
{
    public int defaultLevel = 0;
    public string pulseEventID = "Equipment_VibrationPulse";
    public List<VibrationLevelDef> levels = new List<VibrationLevelDef>();

    public bool TryValidate(out string errorMsg)
    {
        errorMsg = "";
        if (levels == null || levels.Count < 1)
            errorMsg += "ItemComponentTemplate_Vibrator: missing levels data\n";
        return errorMsg == "";
    }

    public ItemComponent_Base Instantiate(Item_Base itemBase)
    {
        return new ItemComponent_Vibrator(itemBase);
    }
}

[System.Serializable]
public class ItemComponent_Vibrator : ItemComponent_Base
{
    [JsonIgnore] public override string CompType => "ItemComponent_Vibrator";
    [JsonIgnore] public override bool Stackable => false;

    [JsonProperty] public int vibrationLevel = 0;

    [JsonIgnore] string _tooltip = null;
    [JsonIgnore] public override string Tooltip
    {
        get
        {
            if (_tooltip == null)
            {
                var def = CurrentLevelDef;
                string label = def != null && !string.IsNullOrEmpty(def.labelKey)
                    ? LocalizeDictionary.QueryThenParse(def.labelKey)
                    : vibrationLevel.ToString();
                _tooltip = LocalizeDictionary.QueryThenParse("ItemComponent_Vibrator_tooltip")
                    .Replace("$level$", label);
            }
            return _tooltip;
        }
    }

    public ItemComponent_Vibrator() { }

    public ItemComponent_Vibrator(Item_Base itemBase)
    {
        this.parent = itemBase;
        this.parentID = itemBase.ID;
        var tpl = CompTemplate?.comp_Vibrator;
        if (tpl != null) vibrationLevel = tpl.defaultLevel;
    }

    public override bool canMergeWith(ItemComponent_Base other)
    {
        return other is ItemComponent_Vibrator v && v.vibrationLevel == vibrationLevel;
    }

    [JsonIgnore] public List<VibrationLevelDef> Levels => CompTemplate?.comp_Vibrator?.levels;
    [JsonIgnore] public string PulseEventID => CompTemplate?.comp_Vibrator?.pulseEventID ?? "";

    [JsonIgnore] public VibrationLevelDef CurrentLevelDef
    {
        get
        {
            var list = Levels;
            if (list == null || list.Count < 1) return null;
            for (int i = 0; i < list.Count; i++)
                if (list[i].level == vibrationLevel) return list[i];
            return list[0];
        }
    }

    [JsonIgnore] public bool IsActive
    {
        get
        {
            var def = CurrentLevelDef;
            return def != null && def.intervalMinutes > 0 && def.strength > 0f;
        }
    }

    [JsonIgnore] public bool HoldsDecay
    {
        get
        {
            var def = CurrentLevelDef;
            return def != null && def.holdDecay && def.intervalMinutes > 0 && def.strength > 0f;
        }
    }

    public bool SetLevel(int level)
    {
        var list = Levels;
        if (list == null || list.Count < 1) return false;
        bool found = false;
        for (int i = 0; i < list.Count; i++)
            if (list[i].level == level) { found = true; break; }
        if (!found) return false;
        if (vibrationLevel == level) return false;
        vibrationLevel = level;
        _tooltip = null;
        return true;
    }

    internal void RebindBase(string newBaseID)
    {
        parentID = newBaseID;
        parent = null;
        _tooltip = null;
    }
}
