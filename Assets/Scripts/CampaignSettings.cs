using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;

[System.Serializable]
public class CampaignSettings
{
    public string ID = "";
    [JsonIgnore] public string DisplayName{get{ return LocalizeDictionary.QueryThenParse(ID);}}
    [JsonIgnore] public string Tooltip { get { return LocalizeDictionary.QueryThenParse(ID+"_tooltip"); } }
    public bool isAvailable = true;
    public string requireOriginID = "";
    public string requirePlayerRaceID = "";
    /// <summary>Optional player race-template restriction: "" = none, "default" = standard/no template only, or a specific template ID.</summary>
    public string requireRaceTemplate = "";
    public Dictionary<string, string> Lorebooks = new Dictionary<string, string>();

    public List<CampaignSettings_ExtraOptions> extraOptions = new List<CampaignSettings_ExtraOptions>();
    /// <summary>Optional campaign-level sub-options shared across all extraOptions of this campaign.</summary>
    public List<CampaignOptionGroup> subOptions = new List<CampaignOptionGroup>();
    public List<string> tags = new List<string>();

    public string forbidPCSelect = "";

    public CampaignSettings_ExtraOptions GetPreviousOption(CampaignSettings_ExtraOptions ex)
    {
        if (extraOptions.Contains(ex))
        {
            int index = extraOptions.IndexOf(ex);
            if (index - 1 < 0) return extraOptions[extraOptions.Count - 1];
            else return extraOptions[index - 1];
        }
        else
        {
            return ex;
        }
    }

    public CampaignSettings_ExtraOptions GetNextOption(CampaignSettings_ExtraOptions ex)
    {
        if (extraOptions.Contains(ex))
        {
            int index = extraOptions.IndexOf(ex);
            if (index + 1 >= extraOptions.Count) return extraOptions[0];
            else return extraOptions[index + 1];
        }
        else
        {
            return ex;
        }
    }

}

[System.Serializable]
public class CampaignSettings_ExtraOptions
{
    public string ID = "";
    public List<string> tags = new List<string> ();
    [JsonIgnore] public string DisplayName { get { return LocalizeDictionary.QueryThenParse(ID); } }
    [JsonIgnore] public string Tooltip { get { return LocalizeDictionary.QueryThenParse(ID + "_tooltip"); } }
    public List<CampaignSettings_Initializer> initializers = new List<CampaignSettings_Initializer>();

    public string forbidPCSelect = "";

    /// <summary>Optional nested sub-options shown dynamically when this option is active.</summary>
    public List<CampaignOptionGroup> subOptions = new List<CampaignOptionGroup>();

    /// <summary>If true, starting with this option requires the player character to have a non-empty LastName (unless an active option sets providesDefaultPlayerFamilyName).</summary>
    public bool requirePlayerFamilyName = false;

    /// <summary>If true, an initializer in this option supplies a fallback player LastName when empty (satisfies requirePlayerFamilyName).</summary>
    public bool providesDefaultPlayerFamilyName = false;

    /// <summary>If true, lifts campaign race and race-template restrictions for all character selectors.</summary>
    public bool liftRaceAndTemplateRestrictions = false;
}

[System.Serializable]
public class CampaignOptionGroup
{
    public string ID = "";
    [JsonIgnore] public string DisplayName { get { return LocalizeDictionary.QueryThenParse(ID); } }
    [JsonIgnore] public string Tooltip { get { return LocalizeDictionary.QueryThenParse(ID + "_tooltip"); } }

    /// <summary>"choice" (left/right cycler of nested options) or "character" (character selection slot).</summary>
    public string type = "choice";

    /// <summary>For "choice": nested options the player can cycle through.</summary>
    public List<CampaignSettings_ExtraOptions> choices = new List<CampaignSettings_ExtraOptions>();

    /// <summary>For "character": character selection configuration and presets.</summary>
    public CampaignCharacterSlotConfig characterSlot = null;

    /// <summary>If set, when the referenced character slot holds a preset defining fixedSubOptions[ID], this choice group auto-selects and locks to that choice ID.</summary>
    public string lockedByCharacterSlotKey = "";

    public CampaignSettings_ExtraOptions GetPreviousChoice(CampaignSettings_ExtraOptions current)
    {
        if (choices == null || choices.Count == 0) return null;
        int index = choices.IndexOf(current);
        if (index < 0) return choices[0];
        return index - 1 < 0 ? choices[choices.Count - 1] : choices[index - 1];
    }

    public CampaignSettings_ExtraOptions GetNextChoice(CampaignSettings_ExtraOptions current)
    {
        if (choices == null || choices.Count == 0) return null;
        int index = choices.IndexOf(current);
        if (index < 0) return choices[0];
        return index + 1 >= choices.Count ? choices[0] : choices[index + 1];
    }
}

[System.Serializable]
public class CampaignCharacterSlotConfig
{
    public string slotKey = "companion";
    public bool required = false;
    /// <summary>Optional: "Female" or "Male" (matches Humanoid_GenderAppearance). Empty = any gender.</summary>
    public string requireAppearance = "";
    public string requireOriginID = "";
    public string requireRaceID = "";
    /// <summary>Optional race-template restriction: "" = none, "default" = standard/no template only, or a specific template ID.</summary>
    public string requireRaceTemplate = "";
    public bool allowCustom = true;
    /// <summary>Allow selecting non-playable NPC characters (filtered by includeTags_any / includeTags_all / excludeTags if set).</summary>
    public bool allowNPC = false;
    /// <summary>Additional NPC baseIDs allowed in this slot (without requiring fixedSubOptions preset entries).</summary>
    public List<string> extraBaseIDs = new List<string>();
    /// <summary>Include non-playable NPC characters carrying at least one of these tags (checked against Character_SerializableBase.tags, actorKeyword, traits, race).</summary>
    public List<string> includeTags_any = new List<string>();
    /// <summary>Require non-playable NPC characters to carry all of these tags.</summary>
    public List<string> includeTags_all = new List<string>();
    /// <summary>Exclude any character carrying any of these tags.</summary>
    public List<string> excludeTags = new List<string>();
    /// <summary>Campaign-specific preset characters shown in CharaSelect even if not globally playable.</summary>
    public List<CampaignCharacterPreset> presets = new List<CampaignCharacterPreset>();
}

[System.Serializable]
public class CampaignCharacterPreset
{
    public string baseID = "";
    /// <summary>Optional map of sub-option group ID -> choice ID to auto-select &amp; lock when this preset is picked.</summary>
    public Dictionary<string, string> fixedSubOptions = new Dictionary<string, string>();
}

public class CampaignStartSelection
{
    public CampaignSettings campaign;
    public CampaignSettings_ExtraOptions rootOption;
    public List<CampaignSettings_ExtraOptions> selectedOptions = new List<CampaignSettings_ExtraOptions>();
    public Dictionary<string, Character_Trainable> selectedCharacters = new Dictionary<string, Character_Trainable>();
    public Dictionary<string, string> selectedChoiceIDs = new Dictionary<string, string>();
}



[System.Serializable]
public class Index_CampaignSetting: I_IndexHasID, I_IndexMergeable, I_RemoveElemByTag
{
    [JsonProperty] protected List<CampaignSettings> list = new List<CampaignSettings>();
    protected System.Collections.Concurrent.ConcurrentDictionary<string, CampaignSettings> _List;
    [JsonIgnore] public List<CampaignSettings> List { get { return list; } }

    public void MergeWith(I_IndexMergeable list){
        var l = list as Index_CampaignSetting;
        if (l == null) return;
        else if (l.list == null) return;
        else
        {
            this.list.AddRange(l.list);
        }
        this.list.RemoveAll(x => !x.isAvailable);
    }


    protected CampaignSettings getItemBefore(CampaignSettings o)
    {
        int index = list.IndexOf(o);
        if (index < 0) return null;

        if (index - 1 < 0) return list[list.Count - 1];
        else return list[index - 1];
    }
    public CampaignSettings GetItemBefore(CampaignSettings r)
    {
        int loopCounter = 0;
        CampaignSettings cs = getItemBefore(r) as CampaignSettings;
        while (cs != r && cs != null && loopCounter < 50)
        {
            if (cs.isAvailable) return cs;
            else cs = getItemBefore(cs) as CampaignSettings;
            loopCounter++;
        }
        return r;
    }
    protected CampaignSettings getItemAfter(CampaignSettings o)
    {
        int index = list.IndexOf(o);
        if (index < 0) return null;

        if (index + 1 >= list.Count) return list[0];
        else return list[index + 1];
    }

    public CampaignSettings GetItemAfter(CampaignSettings r)
    {
        int loopCounter = 0;
        CampaignSettings cs = getItemAfter(r);
        while (cs != r && cs != null && loopCounter < 50)
        {
            if (cs.isAvailable) return cs;
            else cs = getItemAfter(cs);
            loopCounter++;
        }
        return r;
    }

    //Dictionary<string, CampaignSettings> ID_Dictionary = new Dictionary<string, CampaignSettings>();
    public void RegisterAllID(List<string> s)
    {
        s.Add("Index_CampaignSetting : registering ID with list length [" + list.Count + "]");

        var ids = new Dictionary<string, CampaignSettings>();
        foreach (var i in list)
        {
            if (string.IsNullOrEmpty(i.ID)) continue;
            if (!ids.TryAdd(i.ID, i)) Debug.Log($"failed to add Index_CampaignSetting id [{i.ID}] due to duplicate");
        }
        _List = new System.Collections.Concurrent.ConcurrentDictionary<string, CampaignSettings>(ids);
    }

    public CampaignSettings GetByID(string id)
    {
        if (_List.TryGetValue(id, out CampaignSettings result)) return result;
        return null;
    }

    public void RemoveElemByTag(string tag)
    {
        list.RemoveAll(x=>x.tags.Contains(tag));
        foreach (var camp in list) camp.extraOptions.RemoveAll(x => x.tags.Contains(tag));
    }
}

