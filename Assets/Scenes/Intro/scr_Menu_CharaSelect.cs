using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;

public class scr_Menu_CharaSelect : scr_Menu
{

    public RectTransform prefab_Canvas_CharacterEditor;
    protected scr_Canvas_CharacterEditor charEditor;


    Dictionary<Character_SerializableBase, scr_presetSingle> dictionary_presets = new Dictionary<Character_SerializableBase, scr_presetSingle>();

    bool canSelectPreset { get
        {
            if (responseCatcher != null && responseHandler != null) return true;
            else return false;
        } }

    public scr_MenuCanvas_NewGame responseCatcher;
    Action<Character_Trainable> responseHandler;

    public class CharaSelectFilter
    {
        public string filterByOrigin = "";
        public string requireAppearance = "";
        public string requireRaceID = "";
        public string requireRaceTemplate = "";
        public bool hideRaceIneligiblePresets = false;
        public List<string> extraPresetBaseIDs = null;
        public HashSet<string> excludedBaseIDs = null;
        public bool allowCreateCustom = true;
        public bool allowNPC = false;
        public List<string> includeTags_any = null;
        public List<string> includeTags_all = null;
        public List<string> excludeTags = null;
        public List<CampaignCharacterMatcher> extraCharacters = null;
    }

    public static bool MatchesRaceTemplateRequirement(Character_Trainable c, string requireRaceTemplate)
    {
        if (string.IsNullOrEmpty(requireRaceTemplate) || c == null) return true;
        if (string.Equals(requireRaceTemplate, "default", StringComparison.OrdinalIgnoreCase))
        {
            return c.RaceTemplates == null || !c.RaceTemplates.Any(t => t != null && t.ID != "humanRaceAddon_standard");
        }
        return c.RaceTemplates != null && c.RaceTemplates.Any(t => t != null && t.ID == requireRaceTemplate);
    }

    public static bool MatchesRaceRequirements(Character_Trainable character, string raceID, string raceTemplate)
    {
        return character != null && (string.IsNullOrEmpty(raceID) || character.Race?.ID == raceID)
            && MatchesRaceTemplateRequirement(character, raceTemplate);
    }

    string filterByOrigin = "";
    CharaSelectFilter activeFilter = null;

    public void InitializeWithArguments(scr_MenuCanvas_NewGame responseCatcher, Action<Character_Trainable> responseHandler, string filterByOrigin = "", CharaSelectFilter filter = null)
    {
        if (!initialized) Initialize();
        //Debug.Log("Initialize Menu CharaSelect with arguments");
        this.responseCatcher = responseCatcher;
        this.responseHandler = responseHandler;

        this.activeFilter = filter;
        this.filterByOrigin = !string.IsNullOrEmpty(filter?.filterByOrigin) ? filter.filterByOrigin : filterByOrigin;


        ValidateAll();
        // Initialize()
    }

    public override void ValidateAll()
    {
        RefreshPresets();

        base.ValidateAll();
    }

    protected void RefreshPresets()
    {
        if (!initialized) Initialize();

        // Debug.Log("RefreshPresets! Listing All Validators [" + String.Join("|", validatorsByID.Keys) + "]");

        var list = new List<Character_SerializableBase>(dictionary_presets.Keys.ToList());
        foreach(var ii in list)
        {
            UnloadButton(ii);
        }

        foreach(var preset in scr_System_Serializer.current.MasterList.Character_Bases.baseCharacters)
        {
            if (!ShouldIncludePreset(preset)) continue;
            if (activeFilter?.hideRaceIneligiblePresets == true
                && (!string.IsNullOrEmpty(activeFilter.requireRaceID) || !string.IsNullOrEmpty(activeFilter.requireRaceTemplate)))
            {
                var character = scr_System_Serializer.current.MasterList.Character_Bases.GetChara(preset.baseID);
                if (!MatchesRaceRequirements(character, activeFilter.requireRaceID, activeFilter.requireRaceTemplate)) continue;
            }
            BuildSinglePreset(preset);
        }

    }

    private static HashSet<string> CollectPresetTags(Character_SerializableBase preset)
    {
        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (preset == null) return tags;
        if (preset.tags != null) foreach (var t in preset.tags) if (!string.IsNullOrEmpty(t)) tags.Add(t);
        if (!string.IsNullOrEmpty(preset.race)) tags.Add(preset.race);
        if (!string.IsNullOrEmpty(preset.raceTemplate)) tags.Add(preset.raceTemplate);
        if (preset.raceTemplates != null) foreach (var rt in preset.raceTemplates) if (!string.IsNullOrEmpty(rt)) tags.Add(rt);

        // actor keywords from race / race templates (mirrors Character_Trainable.ActorKeywords; an explicit raceTemplates list takes precedence over raceTemplate)
        var master = scr_System_Serializer.current.MasterList;
        if (!string.IsNullOrEmpty(preset.race))
        {
            var race = master.humanoid_Races.GetByID(preset.race);
            if (race?.RaceType != null) foreach (var k in race.RaceType) if (!string.IsNullOrEmpty(k)) tags.Add(k);
        }
        if (preset.raceTemplates != null)
        {
            foreach (var rt in preset.raceTemplates) AddRaceTemplateKeywords(tags, rt);
        }
        else AddRaceTemplateKeywords(tags, preset.raceTemplate);

        CharaTemplate tpl = null;
        if (preset is Character_SerializableTrainable tr) tpl = tr.Template;
        else if (preset is Character_SerializableSafe sf) tpl = sf.Template;
        if (tpl != null)
        {
            if (tpl.actorKeyword != null) foreach (var k in tpl.actorKeyword) if (!string.IsNullOrEmpty(k)) tags.Add(k);
            if (tpl.traits != null) foreach (var t in tpl.traits) if (!string.IsNullOrEmpty(t)) tags.Add(t);
            if (tpl.traits_body != null) foreach (var t in tpl.traits_body) if (!string.IsNullOrEmpty(t)) tags.Add(t);
        }
        return tags;
    }

    private static void AddRaceTemplateKeywords(HashSet<string> tags, string raceTemplateID)
    {
        if (string.IsNullOrEmpty(raceTemplateID)) return;
        var rt = scr_System_Serializer.current.MasterList.humanoid_RaceTemplates.GetByID(raceTemplateID);
        if (rt?.actorKeyword == null) return;
        foreach (var k in rt.actorKeyword) if (!string.IsNullOrEmpty(k)) tags.Add(k);
    }

    /// <summary> any matcher passes: none of matchbytag_exclude, all of matchbytag_all present and (if set) one of matchbytag_any; a matcher with no all/any tags matches nothing </summary>
    private static bool MatchesExtraCharacters(List<CampaignCharacterMatcher> matchers, HashSet<string> presetTags)
    {
        if (matchers == null || presetTags == null) return false;
        foreach (var m in matchers)
        {
            if (m == null) continue;
            bool hasAll = m.matchbytag_all != null && m.matchbytag_all.Count > 0;
            bool hasAny = m.matchbytag_any != null && m.matchbytag_any.Count > 0;
            if (!hasAll && !hasAny) continue;

            bool ok = true;
            if (m.matchbytag_exclude != null)
            {
                foreach (var ex in m.matchbytag_exclude)
                {
                    if (!string.IsNullOrEmpty(ex) && presetTags.Contains(ex)) { ok = false; break; }
                }
            }
            if (ok && hasAll)
            {
                foreach (var req in m.matchbytag_all)
                {
                    if (!string.IsNullOrEmpty(req) && !presetTags.Contains(req)) { ok = false; break; }
                }
            }
            if (ok && hasAny)
            {
                bool matchedAny = false;
                foreach (var any in m.matchbytag_any)
                {
                    if (!string.IsNullOrEmpty(any) && presetTags.Contains(any)) { matchedAny = true; break; }
                }
                ok = matchedAny;
            }
            if (ok) return true;
        }
        return false;
    }

    private bool ShouldIncludePreset(Character_SerializableBase preset)
    {
        if (preset == null) return false;
        if (activeFilter == null) return preset.playable;

        bool isExtraPreset = activeFilter.extraPresetBaseIDs != null && activeFilter.extraPresetBaseIDs.Contains(preset.baseID);
        bool hasTagFilters = (activeFilter.includeTags_any != null && activeFilter.includeTags_any.Count > 0)
            || (activeFilter.includeTags_all != null && activeFilter.includeTags_all.Count > 0);
        bool hasExcludeTags = activeFilter.excludeTags != null && activeFilter.excludeTags.Count > 0;
        bool hasExtraCharacters = activeFilter.extraCharacters != null && activeFilter.extraCharacters.Count > 0;

        HashSet<string> presetTags = (hasTagFilters || hasExcludeTags || hasExtraCharacters) ? CollectPresetTags(preset) : null;
        if (!isExtraPreset && hasExtraCharacters) isExtraPreset = MatchesExtraCharacters(activeFilter.extraCharacters, presetTags);
        if (hasExcludeTags && presetTags != null)
        {
            foreach (var ex in activeFilter.excludeTags)
            {
                if (!string.IsNullOrEmpty(ex) && presetTags.Contains(ex)) return false;
            }
        }

        if (isExtraPreset) return true;
        if (preset.playable && activeFilter.allowCreateCustom) return true;

        if (activeFilter.allowNPC || hasTagFilters)
        {
            if (activeFilter.includeTags_all != null && activeFilter.includeTags_all.Count > 0)
            {
                foreach (var req in activeFilter.includeTags_all)
                {
                    if (!string.IsNullOrEmpty(req) && (presetTags == null || !presetTags.Contains(req))) return false;
                }
            }
            if (activeFilter.includeTags_any != null && activeFilter.includeTags_any.Count > 0)
            {
                bool matchedAny = false;
                foreach (var any in activeFilter.includeTags_any)
                {
                    if (!string.IsNullOrEmpty(any) && presetTags != null && presetTags.Contains(any))
                    {
                        matchedAny = true;
                        break;
                    }
                }
                if (!matchedAny) return false;
            }
            return true;
        }

        return false;
    }

    protected override void Awake()
    {
        base.Awake();
        button_alwaysValid = new ButtonValidator_AlwaysTrue(this);

    }

    public override void Initialize()
    {
        base.Initialize();

        // 

        foreach (scr_SelectableText button in GetComponentsInChildren<scr_SelectableText>(true))
        {

            switch (button.optionID)
            {
                case 99:
                    button.Initialize(this, button_alwaysValid);
                    break;
                case 100:   // new char button
                    if (scr_System_CentralControl.current.isSafeMode)
                    {
                        button.linkText = "wip_disabled";
                        button.Initialize(this, new ButtonValidator_AlwaysFalse(this));
                    }
                    else
                    {
                        button.Initialize(this, new ButtonValidator_newChar(this));
                    }
                    break;
                default:
                    break;
            }
            if (button.optionID != -1)
            {
                buttonsByID.Add(button.optionID, button);
                validatorsByID.Add(button.optionID, button.Validator);
            }

        }

    }

    public RectTransform panel_EditPreset;

    public void OpenCharacterEditor(Character_Trainable c = null)
    {
        //Debug.LogError("OPENCHARAEDITOR WITH dATA REMOVED");
        if (c == null) c = new Character_Trainable();// ScriptableObject.CreateInstance(typeof(Character_Trainable)) as Character_Trainable;
        charEditor = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_Canvas_CharacterEditor, this.GetComponent<RectTransform>()).GetComponent<scr_Canvas_CharacterEditor>();
        charEditor.InitializeWithArgument(c);
    }

    public scr_presetSingle prefab_presetSingle;

    private void BuildSinglePreset(Character_SerializableBase file)
    {
       // Debug.Log("BuildSinglePreset fileinfo [" + file + "]");

        if (buttonsByID == null || validatorsByID == null)
        {
            Debug.LogError("one of the lists are null");
        }

        if (dictionary_presets.ContainsKey(file)) return;

        var fab = Instantiate(prefab_presetSingle);
        dictionary_presets.Add(file, fab);

        fab.SelfRect.SetParent(panel_EditPreset, false);

        fab.name.optionID = AssertUniqueHash(fab.name.GetHashCode());
        fab.name.Initialize(this, new ButtonValidator_selectPreset(this, file));
        // baseID dictionary entry when defined (e.g. corrupted variants), else the actor's full name; nameless presets keep the baseID
        string label = file.baseID;
        if (!LocalizeDictionary.HasKey(file.baseID) && (!string.IsNullOrEmpty(file.firstName) || !string.IsNullOrEmpty(file.title))) label = file.FullName;
        fab.name.SetText(label);
        buttonsByID.Add(fab.name.optionID, fab.name);
        validatorsByID.Add(fab.name.optionID, fab.name.Validator);


        fab.edit.optionID = AssertUniqueHash(fab.edit.GetHashCode());
        fab.edit.Initialize(this, new ButtonValidator_editPreset(this, file, fab.edit));
        fab.edit.SetText(LocalizeDictionary.QueryThenParse("ui_intro_charaSelect_edit"));
        buttonsByID.Add(fab.edit.optionID, fab.edit);
        validatorsByID.Add(fab.edit.optionID, fab.edit.Validator);

        fab.delete.optionID = AssertUniqueHash(fab.delete.GetHashCode());
        fab.delete.Initialize(this, new ButtonValidator_deletePreset(this, file, fab.delete));
        fab.delete.SetText(LocalizeDictionary.QueryThenParse("ui_intro_charaSelect_delete"));
        buttonsByID.Add(fab.delete.optionID, fab.delete);
        validatorsByID.Add(fab.delete.optionID, fab.delete.Validator);
    }

    //ContentSizeFitter fitter;
    //Vector3 worldPointInRectangle;

    public void DeleteChara(Character_SerializableBase baseID)
    {
        if (!dictionary_presets.ContainsKey(baseID)) return;

        UnloadButton(baseID);

        scr_System_Serializer.current.MasterList.Character_Bases.DeleteChara(baseID);

        File.Delete($"{scr_System_Serializer.PresetPath}/{baseID.baseID}");
    }

    void UnloadButton(Character_SerializableBase baseID)
    {
        var target = dictionary_presets[baseID];
        dictionary_presets.Remove(baseID);

        buttonsByID.Remove(target.name.optionID);
        validatorsByID.Remove(target.name.optionID);

        buttonsByID.Remove(target.edit.optionID);
        validatorsByID.Remove(target.edit.optionID);

        buttonsByID.Remove(target.delete.optionID);
        validatorsByID.Remove(target.delete.optionID);

        target.gameObject.SetActive(false);
        Destroy(target.gameObject);
    }


    public override void Notify(int optionID)
    {

        //Debug.Log("Parent Notified ! [" + optionID + "]\nListing All Validators ["+String.Join("|",validatorsByID.Keys)+"]");
        ButtonValidator validator = validatorsByID[optionID];
        I_ButtonClickable button = validator as I_ButtonClickable;
        if (button != null)
        {
            button.OnClickButton();
        }
        else
        {
            //Debug.LogError("button is not clickable");
            switch (optionID)
            {
                case 99:    //cancel
                    scr_System_SceneManager.current.UnloadLastCanvasFromScene();
                    break;
                case 100:   // new char
                    OpenCharacterEditor();
                    break;
                default:
                    //button.OnClickButton();
                    break;

            }
        }

    }

    public class ButtonValidator_selectPreset : ButtonValidator, I_ButtonClickable
    {
        new scr_Menu_CharaSelect parent;
        Character_SerializableBase filename;
        public ButtonValidator_selectPreset(scr_Menu parent, Character_SerializableBase filename) : base(parent)
        {
            this.parent = parent as scr_Menu_CharaSelect;
            this.filename = filename;
        }

       // public override bool Clickable { get { return true; } }

        public override bool IsButtonValid()
        {
            // check filter condition
            var c = scr_System_Serializer.current.MasterList.Character_Bases.GetChara(filename.baseID);
            if (c == null) return false;


            if (!parent.canSelectPreset) return false;
            
            bool returnVal = true;

            if (parent.filterByOrigin != "" && (c.Origin == null || c.Origin.ID != parent.filterByOrigin)) returnVal = false;
            if (returnVal && parent.activeFilter != null && !string.IsNullOrEmpty(parent.activeFilter.requireAppearance))
            {
                var appearance = c.Template != null ? c.Template.Appearance : c.Appearance;
                if (!string.Equals(appearance.ToString(), parent.activeFilter.requireAppearance, StringComparison.OrdinalIgnoreCase))
                {
                    tooltip = $"Requires {parent.activeFilter.requireAppearance}";
                    returnVal = false;
                }
            }
            if (returnVal && parent.activeFilter != null && !string.IsNullOrEmpty(parent.activeFilter.requireRaceID))
            {
                if (c.Race == null || c.Race.ID != parent.activeFilter.requireRaceID)
                {
                    var reqRace = scr_System_Serializer.current.MasterList.humanoid_Races.GetByID(parent.activeFilter.requireRaceID);
                    tooltip = $"Requires race: {(reqRace != null ? reqRace.DisplayName : parent.activeFilter.requireRaceID)}";
                    returnVal = false;
                }
            }
            if (returnVal && parent.activeFilter != null && !string.IsNullOrEmpty(parent.activeFilter.requireRaceTemplate))
            {
                if (!MatchesRaceTemplateRequirement(c, parent.activeFilter.requireRaceTemplate))
                {
                    if (string.Equals(parent.activeFilter.requireRaceTemplate, "default", StringComparison.OrdinalIgnoreCase))
                    {
                        tooltip = "Requires standard character with no race template";
                    }
                    else
                    {
                        var reqTpl = scr_System_Serializer.current.MasterList.humanoid_RaceTemplates.GetByID(parent.activeFilter.requireRaceTemplate);
                        tooltip = $"Requires race template: {(reqTpl != null ? reqTpl.DisplayName : parent.activeFilter.requireRaceTemplate)}";
                    }
                    returnVal = false;
                }
            }
            if (returnVal && parent.activeFilter != null && parent.activeFilter.excludedBaseIDs != null && parent.activeFilter.excludedBaseIDs.Count > 0)
            {
                if (parent.activeFilter.excludedBaseIDs.Contains(filename.baseID)
                    || (!string.IsNullOrEmpty(c.BaseID) && parent.activeFilter.excludedBaseIDs.Contains(c.BaseID))
                    || (!string.IsNullOrEmpty(c.baseTemplateID) && parent.activeFilter.excludedBaseIDs.Contains(c.baseTemplateID)))
                {
                    tooltip = "Character already selected in another slot";
                    returnVal = false;
                }
            }
                
            return returnVal;

        }

        public void OnClickButton()
        {
            //Debug.Log("character selected : [" + filename + "] character ["+c.FirstName+"] parent fallback ");

            var c = scr_System_Serializer.current.MasterList.Character_Bases.GetChara(filename.baseID);
            if (c == null) return;

            var ra = parent.responseCatcher as scr_MenuCanvas_NewGame;
            if (ra != null) parent.responseHandler(c);
            else
            {
                Debug.LogError("PARENT RESPONSECATCHER FAILED");
            }
            scr_System_SceneManager.current.UnloadLastCanvasFromScene();
        }
    }


    public class ButtonValidator_editPreset : ButtonValidator, I_ButtonClickable
    {
        //public override bool Clickable { get { return true; } }
        new scr_Menu_CharaSelect parent;
        Character_SerializableBase filename;

        bool turnoff = false;

        public ButtonValidator_editPreset(scr_Menu parent, Character_SerializableBase filename, scr_SelectableText btn) : base(parent)
        {
            this.parent = parent as scr_Menu_CharaSelect;
            this.filename = filename;
            this.turnoff = scr_System_CentralControl.current.isSafeMode;
            if (turnoff) btn.linkText = "wip_disabled";
        }

        public override bool IsButtonValid()
        {
            if (turnoff) return false;
            var c = scr_System_Serializer.current.MasterList.Character_Bases.GetChara(filename.baseID);
            return c != null;
        }

        public void OnClickButton()
        {
            //Debug.Log("Attempt deserealize JSON [" + filename + "]");
            // Character_Trainable c = scr_System_Serializer.current.LoadPresetJSON(filename);
            var c = scr_System_Serializer.current.MasterList.Character_Bases.GetChara(filename.baseID);
            if (c == null) return;
            parent.OpenCharacterEditor(c);
        }
    }

    public class ButtonValidator_newChar : ButtonValidator
    {
        new scr_Menu_CharaSelect parent;
        public ButtonValidator_newChar(scr_Menu parent) : base(parent)
        {
            this.parent = parent as scr_Menu_CharaSelect;
        }

        public override bool IsButtonValid()
        {
            return parent.activeFilter == null || parent.activeFilter.allowCreateCustom;
        }
    }

    public class ButtonValidator_deletePreset : ButtonValidator, I_ButtonClickable
    {
        // public override bool Clickable { get { return true; } }
        Character_SerializableBase filename;
        new scr_Menu_CharaSelect parent;

        bool turnoff = false;
        public ButtonValidator_deletePreset(scr_Menu parent, Character_SerializableBase filename, scr_SelectableText btn) : base(parent)
        {
            this.parent = parent as scr_Menu_CharaSelect;
            this.filename = filename;
            this.turnoff = scr_System_CentralControl.current.isSafeMode;
            if (turnoff) btn.linkText = "wip_disabled";
        }

        public override bool IsButtonValid()
        {
            if (turnoff) return false;
            if (!File.Exists($"{scr_System_Serializer.PresetPath}/{filename.baseID}")) return false;
            if (filename.baseID == "Default Chara.json") return false;
            return true;
        }

        public void OnClickButton()
        {
            parent.DeleteChara(filename);
        }
    }

}
