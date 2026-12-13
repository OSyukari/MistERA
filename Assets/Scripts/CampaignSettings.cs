using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;

[System.Serializable]
public class CampaignSettings
{
    public string ID = "";
    public List<string> playerRoleTags;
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

    internal CampaignSettings_ExtraOptions FindOption(string optionID)
    {
        if (string.IsNullOrEmpty(optionID)) return null;
        return CampaignSettings_ExtraOptions.Find(extraOptions, optionID)
            ?? CampaignSettings_ExtraOptions.FindInGroups(subOptions, optionID);
    }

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
    /// <summary>Additional player roles for this start option only.</summary>
    public List<string> playerRoleTags;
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

    /// <summary>If true, lifts inherited campaign race and race-template restrictions in character selectors.</summary>
    public bool liftRaceAndTemplateRestrictions = false;

    /// <summary>Bedroom count supplied by a starting home choice, or zero for other choices.</summary>
    public int startingHomeBedrooms = 0;

    /// <summary>Minimum bedroom count required by this starting option, or zero for no requirement.</summary>
    public int minimumStartingBedrooms = 0;

    /// <summary>Other options whose initializers and sub-options are applied with this choice.</summary>
    public List<string> includedOptionIDs = new List<string>();

    /// <summary>Allowed choice tags by group definition ID. Omitted groups are unrestricted.</summary>
    public Dictionary<string, List<string>> allowedChoiceTagsByGroup = new Dictionary<string, List<string>>();

    /// <summary>Prefer this default choice when the named character slot already has a selection.</summary>
    public string preferredWhenSlotOccupied = "";

    /// <summary>Only offer this choice when the named relationship is loaded.</summary>
    public string requiredRelationshipID = "";

    internal static CampaignSettings_ExtraOptions Find(List<CampaignSettings_ExtraOptions> options, string optionID)
    {
        if (options == null) return null;
        foreach (var option in options)
        {
            if (option == null) continue;
            if (option.ID == optionID) return option;
            var nested = FindInGroups(option.subOptions, optionID);
            if (nested != null) return nested;
        }
        return null;
    }

    internal static CampaignSettings_ExtraOptions FindInGroups(List<CampaignOptionGroup> groups, string optionID)
    {
        if (groups == null) return null;
        foreach (var group in groups)
        {
            var found = Find(group?.choices, optionID);
            if (found != null) return found;
        }
        return null;
    }

    internal CampaignSettings_ExtraOptions BindToCharacterSlot(CampaignCharacterSlotConfig slot, string sourceSlotKey)
    {
        var bound = (CampaignSettings_ExtraOptions)MemberwiseClone();
        bound.initializers = new List<CampaignSettings_Initializer>();
        if (initializers != null)
        {
            foreach (var initializer in initializers)
            {
                if (initializer == null) continue;
                var args = initializer.initArguments;
                // Slot settings bind the first initializer argument. Existing definitions name their source slot.
                if (args != null && args.Count > 0
                    && (args[0] == "$slot" || (!string.IsNullOrEmpty(sourceSlotKey) && args[0] == sourceSlotKey)))
                {
                    var boundArgs = new List<string>(args);
                    boundArgs[0] = slot.slotKey;
                    bound.initializers.Add(new CampaignSettings_Initializer
                    {
                        initClass = initializer.initClass,
                        initArguments = boundArgs
                    });
                }
                else bound.initializers.Add(initializer);
            }
        }
        bound.subOptions = new List<CampaignOptionGroup>();
        if (subOptions != null)
        {
            foreach (var group in subOptions)
            {
                if (group?.type == "choice") bound.subOptions.Add(group.BindToCharacterSlot(slot, sourceSlotKey));
            }
        }
        return bound;
    }
}

[System.Serializable]
public class CampaignOptionGroup
{
    public string ID = "";
    [JsonIgnore] public string DisplayName { get { return LocalizeDictionary.QueryThenParse(DefinitionID); } }
    [JsonIgnore] public string Tooltip { get { return LocalizeDictionary.QueryThenParse(DefinitionID + "_tooltip"); } }
    private string sourceGroupID;
    [JsonIgnore] internal string DefinitionID => sourceGroupID ?? ID;
    [JsonIgnore] internal CampaignCharacterSlotConfig BoundCharacterSlot { get; private set; }
    [JsonIgnore] internal string DefaultChoiceID { get; private set; }

    /// <summary>"choice" (left/right cycler of nested options) or "character" (character selection slot).</summary>
    public string type = "choice";

    /// <summary>For "choice": nested options the player can cycle through.</summary>
    public List<CampaignSettings_ExtraOptions> choices = new List<CampaignSettings_ExtraOptions>();

    /// <summary>For "character": character selection configuration and presets.</summary>
    public CampaignCharacterSlotConfig characterSlot = null;

    /// <summary>If set, when the referenced character slot holds a preset defining fixedSubOptions[ID], this choice group auto-selects and locks to that choice ID.</summary>
    public string lockedByCharacterSlotKey = "";

    /// <summary>Root-level choice group whose selected option may restrict this group's choices by tag.</summary>
    public string choiceFilterSource = "";

    /// <summary>Hide this group from the menu while keeping its definitions available for reuse.</summary>
    public bool slotSettingTemplate = false;

    internal CampaignOptionGroup BindToCharacterSlot(CampaignCharacterSlotConfig slot, string sourceSlotKey, CampaignCharacterSlotSetting setting = null)
    {
        var bound = (CampaignOptionGroup)MemberwiseClone();
        bound.sourceGroupID = ID;
        bound.ID = slot.slotKey + "/" + ID;
        bound.slotSettingTemplate = false;
        bound.BoundCharacterSlot = slot;
        bound.DefaultChoiceID = setting?.defaultChoiceID;
        bound.choices = new List<CampaignSettings_ExtraOptions>();
        if (choices != null)
        {
            foreach (var choice in choices)
            {
                if (choice == null) continue;
                if (setting?.choiceIDs?.Count > 0 && !setting.choiceIDs.Contains(choice.ID)) continue;
                bound.choices.Add(choice.BindToCharacterSlot(slot, sourceSlotKey));
            }
        }
        return bound;
    }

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
    public List<string> roleTags;
    public bool required = false;
    /// <summary>When set, this slot always contains the named character definition.</summary>
    public string fixedBaseID = "";
    /// <summary>Optional: "Female" or "Male" (matches Humanoid_GenderAppearance). Empty = any gender.</summary>
    public string requireAppearance = "";
    public string requireOriginID = "";
    /// <summary>Apply the campaign's default race restrictions to this selectable slot.</summary>
    public bool inheritCampaignRaceRestrictions = true;
    /// <summary>Slot-specific race requirement that also applies when campaign restrictions are lifted.</summary>
    public string requireRaceID = "";
    /// <summary>Slot-specific template requirement. Empty uses the campaign default when applicable.</summary>
    public string requireRaceTemplate = "";
    public bool allowCustom = true;
    /// <summary>Allow selecting non-playable NPC characters (filtered by includeTags_any / includeTags_all / excludeTags if set).</summary>
    public bool allowNPC = false;
    /// <summary>Additional NPC baseIDs allowed in this slot (without requiring fixedSubOptions preset entries).</summary>
    public List<string> extraBaseIDs = new List<string>();
    /// <summary>Additional characters allowed in this slot by tag match (any entry matching includes the character).</summary>
    public List<CampaignCharacterMatcher> extraCharacters = new List<CampaignCharacterMatcher>();
    /// <summary>Include non-playable NPC characters carrying at least one of these tags (checked against Character_SerializableBase.tags, actorKeyword, traits, race).</summary>
    public List<string> includeTags_any = new List<string>();
    /// <summary>Require non-playable NPC characters to carry all of these tags.</summary>
    public List<string> includeTags_all = new List<string>();
    /// <summary>Exclude any character carrying any of these tags.</summary>
    public List<string> excludeTags = new List<string>();
    /// <summary>Campaign-specific preset characters shown in CharaSelect even if not globally playable.</summary>
    public List<CampaignCharacterPreset> presets = new List<CampaignCharacterPreset>();
    /// <summary>Reusable options displayed under the selected character.</summary>
    public List<CampaignCharacterSlotSetting> settings = new List<CampaignCharacterSlotSetting>();
}

[System.Serializable]
public class CampaignCharacterMatcher
{
    /// <summary>Match when the character carries at least one of these tags (CharaSelect preset tags: tags, race, race templates, actor keywords, traits).</summary>
    public List<string> matchbytag_any = new List<string>();
    /// <summary>Match only when the character carries all of these tags.</summary>
    public List<string> matchbytag_all = new List<string>();
    /// <summary>Never match a character carrying any of these tags.</summary>
    public List<string> matchbytag_exclude = new List<string>();
}

[System.Serializable]
public class CampaignCharacterSlotSetting
{
    /// <summary>Starting option that defines the reusable choice group in its subOptions.</summary>
    public string sourceOptionID = "";
    public string groupID = "";
    /// <summary>Choices this slot allows. One entry displays a fixed value. Empty allows all choices.</summary>
    public List<string> choiceIDs = new List<string>();
    public string defaultChoiceID = "";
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
    public CampaignInheritance inheritance;
    internal string inheritanceSummary;
    public CampaignSettings campaign;
    public CampaignSettings_ExtraOptions rootOption;
    public List<CampaignSettings_ExtraOptions> selectedOptions = new List<CampaignSettings_ExtraOptions>();
    public Dictionary<string, Character_Trainable> selectedCharacters = new Dictionary<string, Character_Trainable>();
    public Dictionary<string, string> selectedChoiceIDs = new Dictionary<string, string>();
}

/// <summary>Campaign roles belong to an instance. They never replace the chosen character's identity.</summary>
public static class CampaignRoles
{
    public static bool Has(Character_Trainable actor, string roleTag)
        => !string.IsNullOrEmpty(roleTag) && actor?.campaignRoleTags?.Contains(roleTag) == true;

    public static void Assign(Character_Trainable actor, CampaignStartSelection selection, string slotKey)
    {
        if (actor == null) return;
        actor.campaignRoleTags = null;
        actor.InvalidateActorTags();
        if (slotKey == "player")
        {
            AddTags(actor, selection?.campaign?.playerRoleTags);
            AddTags(actor, selection?.rootOption?.playerRoleTags);
            if (selection?.selectedOptions != null)
                foreach (var option in selection.selectedOptions)
                    if (option != selection.rootOption) AddTags(actor, option?.playerRoleTags);
            return;
        }

        // Only selected options participate. Several mutually exclusive choices reuse "companion".
        AddSlotTags(actor, selection?.campaign?.subOptions, slotKey);
        AddSlotTags(actor, selection?.rootOption?.subOptions, slotKey);
        if (selection?.selectedOptions == null) return;
        foreach (var option in selection.selectedOptions)
            if (option != selection.rootOption) AddSlotTags(actor, option?.subOptions, slotKey);
    }

    static void AddSlotTags(Character_Trainable actor, List<CampaignOptionGroup> groups, string slotKey)
    {
        if (groups == null) return;
        foreach (var group in groups)
            if (group?.characterSlot != null && group.characterSlot.slotKey == slotKey)
                AddTags(actor, group.characterSlot.roleTags);
    }

    static void AddTags(Character_Trainable actor, List<string> tags)
    {
        if (tags == null) return;
        foreach (var tag in tags) Add(actor, tag);
    }

    static void Add(Character_Trainable actor, string tag)
    {
        if (string.IsNullOrWhiteSpace(tag) || Has(actor, tag)) return;
        (actor.campaignRoleTags ??= new List<string>()).Add(tag);
        actor.InvalidateActorTags();
    }

    // Old saves still use their original role IDs in persisted references. Leave those IDs intact.
    public static void Migrate(Character_Trainable actor)
    {
        if (actor?.campaignRoleTags != null) return;
        switch (actor?.BaseID)
        {
            case "JP_Sandbox_Player": Add(actor, "campaign_player"); break;
            case "JP_Sandbox_Companion": Add(actor, "campaign_companion"); break;
            case "ErAV_Player":
                Add(actor, "campaign_player");
                Add(actor, "campaign_erav_player");
                break;
            case "ErAV_Companion":
                Add(actor, "campaign_companion");
                Add(actor, "campaign_erav_companion");
                break;
        }
    }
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

