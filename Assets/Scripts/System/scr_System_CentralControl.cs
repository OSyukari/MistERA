using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using MistEra.Updates;
using TMPro;
using UnityEngine;

[System.Serializable]
public class scr_System_CentralControl_Serializable
{
    public ContentSettings ContentSettings;
    public DisplaySettings DisplaySettings;
    public DebugLogSettings DebugLogPref;
    public ModSettings ModSettings;
    public UpdateSettings UpdateSettings = new UpdateSettings();
}

[System.Serializable]
public class ModSettings
{
    // key = asset pack folder name under Mods/Assetpacks, value = enabled. See AssetPackLoader.
    public Dictionary<string, bool> AssetPacks = new Dictionary<string, bool>();
    // data mods in load order (dependency-sorted at boot, written back). See ModLoader.Scan.
    public List<ModSettingEntry> ModList = new List<ModSettingEntry>();
}

[System.Serializable]
public class ModSettingEntry
{
    public string ModID;        // from Mods/<folder>/About/About.json
    public bool enabled = true;
    // chosen copy when several Mods/<folder> share this ModID (null/empty = default: receipted copy, else folder name order). See ModLoader.Scan
    public string folder;
    // About "AssetLoaderOptions" values by key ("true"/"false"), seeded with defaults at boot. See ModLoader.ResolveAssetLoaderOptions
    public Dictionary<string, string> assetLoaderOptions = new Dictionary<string, string>();
}

[System.Serializable]
public class DebugLogSettings
{
    public bool DLog_Jobs = false;
    public bool DLog_ExpGain = false;
    public bool DLog_Update = false;
    public bool DLog_CurrentRoomJob = false;
    public bool DLog_UnimplementedKojo = false;
    public bool DLog_KojoEvents = false;
    public bool DLog_KojoEvents_validations = false;
    public bool DLog_Portraits = false;
    public bool DLog_Portrait_Spine = false;
    public bool DLog_Pathing = false;
    public bool DLog_Equipping = false;
    public bool DLog_Events = false;
    public bool DLog_Events_Execute = false;
    public bool DLog_Production = false;
    public bool DLog_Inventory = false;
    public bool DLog_Memory = false;
    public bool DLog_LogsMenu = false;
    public bool DLog_JoinAP = false;
    public bool DLog_Relationships = false;
    public bool DLog_APConflict = false;
    public bool DLog_Status = false;
    public bool DLog_Training = false;
    public bool DLog_AP = false;
    public bool DLog_UIChange = false;
    public bool DLog_Interrupt = false;
    public bool DLog_Attitude = false;
    /// <summary>[Visibility] lines: log lines / kojo hidden by a room divider, mixed-scope packages (Docs/Furniture/Plan_DividerVisibility.md).</summary>
    public bool DLog_Visibility = false;
    /// <summary>[RecTrace] lines: why hosting / inviting / confirming a recreation session fails (RecreationUtility_HostTrace).</summary>
    public bool DLog_Recreation = false;
    /// <summary>DLog_Recreation only for this activity ID ("" = every activity - very noisy).</summary>
    public string DLog_Recreation_ActivityID = "";
}


[System.Serializable]
public class DebugLogSettings_NSFW
{
    public bool log_Cum = false;
}

public class scr_System_CentralControl : MonoBehaviour
{

    public SpineAnimator42 SpineAnim42;
    public SpineAnimator41 SpineAnim41;
    public SpineAnimator40 SpineAnim40;

    // Singleton
    public static scr_System_CentralControl current;
    [SerializeField] protected ContentSettings _content = null;
    [SerializeField] protected DebugLogSettings _logPrefs = null;


    [JsonIgnore]
    [SerializeField]
    public DebugLogSettings_NSFW DLOG_NSFW = new DebugLogSettings_NSFW();

    [JsonIgnore]
    protected bool _debug_refuse_salary_payment = false;

    [JsonIgnore]
    public bool debug_refuse_salary_payment
    {
        get { return _debug_refuse_salary_payment; }
        set { _debug_refuse_salary_payment = value; }
    }

    /// <summary>
    /// Debug override (console debug_force_joinFaction_Agree, not saved): every MemberJoinHandler treats the player and the
    /// player's party members as eligible, skipping its own checks (see MemberJoinHandler.DebugForceJoin).
    /// </summary>
    [JsonIgnore]
    public bool debug_force_joinFaction_Agree = false;

    LLM_Setting _llmSetting = null;
    public LLM_Setting LLMSetting
    {
        get
        {
            if (_llmSetting == null) LoadLLMSetting();
            return _llmSetting;
        }
    }
    LLMPresetTemplateData _llmPresetTemplate = null;
    bool deactivate_llmPresetTemplate = false;
    public LLMPresetTemplateData LLMPresetTemplate
    {
        get
        {
            if (_llmPresetTemplate == null && !deactivate_llmPresetTemplate)
            {
                string filePath = Application.dataPath + "/LLM/LLM_Preset.json";
                FileInfo file = new System.IO.FileInfo(filePath);
                if (File.Exists(filePath)) _llmPresetTemplate = JsonConvert.DeserializeObject<LLMPresetTemplateData>(File.ReadAllText(file.FullName), UtilityEX.SerializerSettings);
                else deactivate_llmPresetTemplate = true;
            }
            return _llmPresetTemplate;
        }
    }

    LLMRequestTemplateData _llmSlowModeConfig = null;
    bool deactivate_llmSlowModeConfig = false;
    public LLMRequestTemplateData LLMSlowModeConfig
    {
        get
        {
            if (_llmSlowModeConfig == null && !deactivate_llmSlowModeConfig)
            {
                string filePath = Application.dataPath + "/LLM/Request_Slow.json";
                FileInfo file = new System.IO.FileInfo(filePath);
                if (File.Exists(filePath)) _llmSlowModeConfig = JsonConvert.DeserializeObject<LLMRequestTemplateData>(File.ReadAllText(file.FullName), UtilityEX.SerializerSettings);
                else deactivate_llmSlowModeConfig = true;
            }
            return _llmSlowModeConfig;
        }
    }

    Dictionary<LLMOutcomeMode, LLMRequestTemplateData> _llmAgentSlowModeConfigs = new Dictionary<LLMOutcomeMode, LLMRequestTemplateData>();
    /// <summary>
    /// Agent-mode's own slow-mode overlay - same shape as LLMSlowModeConfig but with the task/rules
    /// replacements rewritten for the stepwise execute_actions-then-submit_response workflow, plus the
    /// agent-mode feedback strings under reserved replacement keys (agent_feedback_* / agent_nextStep_*),
    /// fetched at runtime by scr_UpdateHandler.AgentText so no orchestrator prompt text lives in code.
    /// One full file per LLMOutcomeMode (Request_Slow_Agent.json / _Modifier.json / _Verdict.json), for
    /// the live session's snapshotted mode (LLMOutcomeRules.CurrentMode). Null when absent - callers
    /// fall back to the regular LLMSlowModeConfig there.
    /// </summary>
    public LLMRequestTemplateData LLMAgentSlowModeConfig => GetLLMAgentSlowModeConfig(LLMOutcomeRules.CurrentMode);

    public LLMRequestTemplateData GetLLMAgentSlowModeConfig(LLMOutcomeMode mode)
    {
        if (_llmAgentSlowModeConfigs.TryGetValue(mode, out var cached)) return cached;

        string suffix = mode == LLMOutcomeMode.RoleplayModifier ? "_Modifier" : mode == LLMOutcomeMode.LLMVerdict ? "_Verdict" : "";
        string filePath = Application.dataPath + $"/LLM/Request_Slow_Agent{suffix}.json";
        LLMRequestTemplateData data = null;
        if (File.Exists(filePath)) data = JsonConvert.DeserializeObject<LLMRequestTemplateData>(File.ReadAllText(filePath), UtilityEX.SerializerSettings);
        else if (mode != LLMOutcomeMode.GameRolls)
        {
            // a missing mode file degrades to the base agent prompt; the tool schema still enforces the mode
            Debug.LogWarning($"LLM agent template for {mode} not found at {filePath} - falling back to Request_Slow_Agent.json");
            data = GetLLMAgentSlowModeConfig(LLMOutcomeMode.GameRolls);
        }
        _llmAgentSlowModeConfigs[mode] = data;
        return data;
    }

    public void ResetLLMRequestTemplate()
    {
        _llmPresetTemplate = null;
        _llmSlowModeConfig = null;
        _llmAgentSlowModeConfigs.Clear();
        _llmPresets = null;
        _llmPresetsByID = null;
    }

    /// <summary>
    /// One hardcoded default (LLM_Preset.json, keyed DefaultPresetID) plus every player-created
    /// preset dropped into persistentDataPath/LLMPresets/, keyed by filename. Same list+dictionary
    /// shape as LLMProviderProfiles, just sourced from the player-writable persistent path instead
    /// of the shipped Assets/LLM folder, and keyed by filename rather than an in-file id.
    /// </summary>
    public const string DefaultPresetID = "LLM_Preset";

    List<LLMPresetTemplateData> _llmPresets = null;
    Dictionary<string, LLMPresetTemplateData> _llmPresetsByID = null;
    public List<LLMPresetTemplateData> LLMPresets
    {
        get
        {
            if (_llmPresets == null)
            {
                _llmPresets = new List<LLMPresetTemplateData>();
                _llmPresetsByID = new Dictionary<string, LLMPresetTemplateData>();

                if (LLMPresetTemplate != null)
                {
                    _llmPresetsByID[DefaultPresetID] = LLMPresetTemplate;
                    _llmPresets.Add(LLMPresetTemplate);
                }

                string dirPath = Application.persistentDataPath + "/LLMPresets";
                Directory.CreateDirectory(dirPath); // no-op if it exists; keeps the folder discoverable
                foreach (var filePath in Directory.GetFiles(dirPath, "*.json"))
                {
                    string id = Path.GetFileNameWithoutExtension(filePath);
                    if (_llmPresetsByID.ContainsKey(id))
                    {
                        Debug.LogError($"Player LLM preset at {filePath} has id [{id}] which collides with an existing preset, skipping.");
                        continue;
                    }
                    LLMPresetTemplateData preset;
                    try { preset = JsonConvert.DeserializeObject<LLMPresetTemplateData>(File.ReadAllText(filePath), UtilityEX.SerializerSettings); }
                    catch (Exception e) { Debug.LogError($"Player LLM preset at {filePath} failed to parse: {e.Message}, skipping."); continue; }
                    if (preset == null) { Debug.LogError($"Player LLM preset at {filePath} failed to parse, skipping."); continue; }
                    _llmPresetsByID[id] = preset;
                    _llmPresets.Add(preset);
                }
            }
            return _llmPresets;
        }
    }

    public LLMPresetTemplateData GetPreset(string id)
    {
        var list = LLMPresets; // ensure loaded
        if (list == null || string.IsNullOrEmpty(id)) return null;
        return _llmPresetsByID.TryGetValue(id, out var preset) ? preset : null;
    }

    /// <summary>
    /// Ids of every player-created prompt-template preset (persistentDataPath/LLMPresets/*.json),
    /// excluding the shipped default - used to build the preset-selector list in the editor UI.
    /// </summary>
    public IEnumerable<string> PlayerPromptPresetIDs
    {
        get
        {
            var list = LLMPresets; // ensure loaded
            if (list == null) yield break;
            foreach (var id in _llmPresetsByID.Keys)
            {
                if (id == DefaultPresetID) continue;
                yield return id;
            }
        }
    }

    /// <summary>
    /// Deep-copies a template via a JSON round-trip so the caller gets an independent draft to edit -
    /// reuses UtilityEX.SerializerSettings since the $type discriminator is required to correctly
    /// clone LLMMessage_All/LLMMessage_Select nodes.
    /// </summary>
    public LLMPresetTemplateData ClonePreset(LLMPresetTemplateData source)
    {
        if (source == null) return new LLMPresetTemplateData();
        string json = JsonConvert.SerializeObject(source, UtilityEX.SerializerSettings);
        return JsonConvert.DeserializeObject<LLMPresetTemplateData>(json, UtilityEX.SerializerSettings);
    }

    /// <summary>
    /// Writes a player prompt-template preset to persistentDataPath/LLMPresets/&lt;id&gt;.json (creating
    /// or overwriting), then invalidates the preset cache so LLMPresets/GetPreset re-read it from disk.
    /// </summary>
    public void SavePromptPreset(string id, LLMPresetTemplateData data)
    {
        if (string.IsNullOrEmpty(id) || id == DefaultPresetID) return;
        string dirPath = Application.persistentDataPath + "/LLMPresets";
        Directory.CreateDirectory(dirPath);
        string filePath = Path.Combine(dirPath, id + ".json");
        string json = JsonConvert.SerializeObject(data, Formatting.Indented, UtilityEX.SerializerSettings);
        File.WriteAllText(filePath, json);
        ResetLLMRequestTemplate();
    }

    /// <summary>
    /// Saves data under newId, then deletes the old file if the id actually changed - used when the
    /// player renames a preset via the "current preset name" field while saving.
    /// </summary>
    public void RenamePromptPreset(string oldId, string newId, LLMPresetTemplateData data)
    {
        SavePromptPreset(newId, data);
        if (!string.IsNullOrEmpty(oldId) && oldId != DefaultPresetID && oldId != newId)
        {
            string oldPath = Application.persistentDataPath + "/LLMPresets/" + oldId + ".json";
            if (File.Exists(oldPath)) File.Delete(oldPath);
            ResetLLMRequestTemplate();
        }
    }

    /// <summary>
    /// Deletes a player prompt-template preset file. Refuses to touch the shipped default. Clears
    /// currentPromptTemplateId (falling back to the default) if it pointed at the deleted preset.
    /// </summary>
    public void DeletePromptPreset(string id)
    {
        if (string.IsNullOrEmpty(id) || id == DefaultPresetID) return;
        string filePath = Application.persistentDataPath + "/LLMPresets/" + id + ".json";
        if (File.Exists(filePath)) File.Delete(filePath);
        ResetLLMRequestTemplate();
        if (LLMSetting.currentPromptTemplateId == id)
        {
            LLMSetting.currentPromptTemplateId = null;
            StoreLLMSetting();
        }
    }

    public LLMPresetTemplateData CurrentPreset
    {
        get
        {
            var preset = GetPreset(LLMSetting.currentPromptTemplateId);
            if (preset != null) return preset;
            return GetPreset(DefaultPresetID) ?? LLMPresetTemplate; // fall back to default, then to the raw loader as a last resort
        }
    }

    /// <summary>
    /// Provider profiles in list order (the order Directory.GetFiles returns them), each carrying
    /// its own "id" field declared in its JSON body - same id/list/dictionary shape as the
    /// COM/Job masterlists (see Index_COM.GetByID), just without the merge/tagging machinery those
    /// need. List order is what drives dropdown/enumeration order; there is no separate sort field.
    /// </summary>
    List<LLMProviderProfile> _llmProviderProfiles = null;
    Dictionary<string, LLMProviderProfile> _llmProviderProfilesByID = null;
    bool deactivate_llmProviderProfiles = false;
    public List<LLMProviderProfile> LLMProviderProfiles
    {
        get
        {
            if (_llmProviderProfiles == null && !deactivate_llmProviderProfiles)
            {
                string dirPath = Application.dataPath + "/LLM/Providers";
                if (Directory.Exists(dirPath))
                {
                    _llmProviderProfiles = new List<LLMProviderProfile>();
                    _llmProviderProfilesByID = new Dictionary<string, LLMProviderProfile>();
                    foreach (var filePath in Directory.GetFiles(dirPath, "*.json"))
                    {
                        var profile = JsonConvert.DeserializeObject<LLMProviderProfile>(File.ReadAllText(filePath), UtilityEX.SerializerSettings);
                        if (profile == null || string.IsNullOrEmpty(profile.id))
                        {
                            Debug.LogError($"LLM provider profile at {filePath} is missing its \"id\" field, skipping.");
                            continue;
                        }
                        if (!_llmProviderProfilesByID.TryAdd(profile.id, profile))
                        {
                            Debug.LogError($"LLM provider profile at {filePath} has duplicate id [{profile.id}], skipping.");
                            continue;
                        }
                        _llmProviderProfiles.Add(profile);
                    }
                }
                else deactivate_llmProviderProfiles = true;
            }
            return _llmProviderProfiles;
        }
    }

    public LLMProviderProfile GetProviderProfile(string id)
    {
        var list = LLMProviderProfiles; // ensure loaded
        if (list == null || string.IsNullOrEmpty(id)) return null;
        return _llmProviderProfilesByID.TryGetValue(id, out var profile) ? profile : null;
    }

    /// <summary>
    /// Resolves a saved/draft preset to its provider profile: direct lookup by providerId when it
    /// names a known non-custom profile, otherwise scans endpointHints/modelNameHints across all
    /// bundled profiles (so "custom" presets pointed at a GLM/DeepSeek-compatible proxy still pick
    /// up the right quirks), falling back to whichever resolved profile is flagged isCustomEntry.
    /// </summary>
    public LLMProviderProfile ResolveProviderProfile(LLM_Setting.ChatCompletion preset)
    {
        var list = LLMProviderProfiles;
        if (preset == null || list == null || list.Count == 0) return null;

        var direct = GetProviderProfile(preset.providerId);
        if (direct != null && !direct.isCustomEntry) return direct;

        foreach (var p in list)
        {
            if (p.isCustomEntry) continue;
            if (p.endpointHints != null && preset.endpoint != null && p.endpointHints.Any(h => preset.endpoint.Contains(h, StringComparison.OrdinalIgnoreCase))) return p;
            if (p.modelNameHints != null && preset.model != null && p.modelNameHints.Any(h => preset.model.Contains(h, StringComparison.OrdinalIgnoreCase))) return p;
        }

        return direct ?? list.FirstOrDefault(p => p.isCustomEntry);
    }

    public void StoreLLMSetting()
    {
        string llmpath = Application.persistentDataPath + "/llmSetting.json";
        FileInfo llmfile = new System.IO.FileInfo(llmpath);
        string s = JsonConvert.SerializeObject(_llmSetting, Formatting.Indented, UtilityEX.SerializerSettings);
        File.WriteAllText(llmfile.FullName, LLM_KeyProtector.EncryptToBase64(s));
    }


    public DebugLogSettings LogPrefs { get
        {
            if(_logPrefs == null) _logPrefs = new DebugLogSettings();
            return _logPrefs;
        } }

    private bool cachedSafeMode = false;
    public bool _SafeMode = false;
    [JsonIgnore]
    public bool isSafeMode { get
        {
#if UNITY_EDITOR

            return _SafeMode;
#else
            if (!cachedSafeMode)
            {
                cachedSafeMode = true;
                var numbers = Application.version.Split('-');
                _SafeMode = numbers[0].Contains(".s", StringComparison.InvariantCultureIgnoreCase);
            }
            return _SafeMode;
#endif
        }
    }
    public ContentSettings ContentSetting { get
        {
            if (isSafeMode) return null;
            if (_content == null && !isSafeMode) _content = new ContentSettings();
            return _content;
        } }

    protected ModSettings _mods = null;
    public UpdateSettings UpdateSetting = new UpdateSettings();
    public ModSettings ModSetting { get
        {
            if (_mods == null) _mods = new ModSettings();
            if (_mods.AssetPacks == null) _mods.AssetPacks = new Dictionary<string, bool>();
            if (_mods.ModList == null) _mods.ModList = new List<ModSettingEntry>();
            return _mods;
        } }

    [SerializeField] protected DisplaySettings _display = null;
    public DisplaySettings DisplaySetting { get
        {
            if (_display == null) _display = new DisplaySettings();
            return (_display);
        } }


    private void Awake()
    {
        if (current == null)
        {
            current = this;
            LLMToolRegistry.RegisterDefaults();
        }
        else
        {
            Destroy(gameObject);
        }
        DontDestroyOnLoad(gameObject);
        Application.targetFrameRate = 60;
    }

    public bool DisplayNSFW { get { return !isSafeMode && ContentSetting.SexMode > Sex_Mode.disabled && ContentSetting.SexPresenceMode > Sex_Presence_Mode.minimal; } }


   // public Material spineSkel_40, spineSkel_41, spineSkel_42;

    public string Language { 

        get { return DisplaySetting.Language; }
        set
        {
            if (LocalizeDictionary.Instance.Index.Entries.ContainsKey(value))
            {
                bool languageChanged = DisplaySetting.Language != value;
                DisplaySetting.Language = value;
                LocalizeDictionary.Instance.Index.cachedLang = value;
                LocalizeDictionary.ClearCache();

                if (languageChanged)
                {
                    // Switching language must never silently trigger an unannounced font
                    // (re)build for whatever was previously selected for it (LoadFontAsset would
                    // do a synchronous bake with no progress UI). Reset to that language's
                    // fallback font instead - the player can re-pick and Refresh Fonts from
                    // Settings if they want a custom font for this language again.
                    // SetFontSelection also saves the user pref.
                    SetFontSelection(value, "");
                }
                else
                {
                    scr_System_CentralControl.current.SaveUserPref();
                }
            }
            else
            {
                Debug.LogError($"Error dictionary does not contain target language key {value}");
            }
        }
    }
    public void SaveUserPref()
    {
        string filePath = Application.persistentDataPath + "/UserPrefs.json";
        FileInfo file = new System.IO.FileInfo(filePath);
        var prefFile = GetSerializable();
        string s = JsonConvert.SerializeObject(prefFile, Formatting.Indented, UtilityEX.SerializerSettings);
        file.Directory.Create();
        File.WriteAllText(file.FullName, s);
    }

    public System.Random random = new();


    protected void LoadSerializable(scr_System_CentralControl_Serializable obj)
    {
#if UNITY_EDITOR
// NOTHING HAPPENS
#else
        this._logPrefs = obj.DebugLogPref;
#endif
        this._content = obj.ContentSettings;
        this._display = obj.DisplaySettings;
        this._mods = obj.ModSettings;
        this.UpdateSetting = obj.UpdateSettings ?? new UpdateSettings();
    }

    public Job CurrentInspectJob = null;

    protected scr_System_CentralControl_Serializable GetSerializable()
    {
        var obj = new scr_System_CentralControl_Serializable();
        obj.ContentSettings = isSafeMode ? null : ContentSetting;
        obj.DisplaySettings = DisplaySetting;
        obj.DebugLogPref = LogPrefs;
        obj.ModSettings = ModSetting;
        obj.UpdateSettings = UpdateSetting ?? new UpdateSettings();
        return obj;
    }

    public SpineAnimatorBase GetSpineAnimator(string version)
    {
        switch (version)
        {
            case "4.0": return SpineAnim40;
            case "4.1": return SpineAnim41;
            case "4.2": return SpineAnim42;
            default: return null;
        }
    }

    protected void Start()
    {
        scr_System_Time.current.Observer_globalTime_Hours += OnHourUpdate;
        scr_System_Time.current.Observer_globalTime_Day += OnDayUpdate;



        string filePath = Application.persistentDataPath + "/UserPrefs.json";
        FileInfo file = new System.IO.FileInfo(filePath);
        if (!File.Exists(filePath))
        {
            var prefFile = GetSerializable();
            string s = JsonConvert.SerializeObject(prefFile, Formatting.Indented, UtilityEX.SerializerSettings);
            file.Directory.Create();
            File.WriteAllText(file.FullName, s);
        }
        else
        {
            scr_System_CentralControl_Serializable s = JsonConvert.DeserializeObject<scr_System_CentralControl_Serializable>(File.ReadAllText(file.FullName), UtilityEX.SerializerSettings);
            LoadSerializable(s);
        }

        LoadLLMSetting();
    }

    private void LoadLLMSetting()
    {
        string llmpath = Application.persistentDataPath + "/llmSetting.json";
        FileInfo llmfile = new System.IO.FileInfo(llmpath);
        if (!File.Exists(llmpath))
        {
            this._llmSetting = new LLM_Setting();
            llmfile.Directory.Create();
            StoreLLMSetting();
        }
        else
        {
            try
            {
                string json = LLM_KeyProtector.DecryptFromBase64(File.ReadAllText(llmfile.FullName));
                this._llmSetting = JsonConvert.DeserializeObject<LLM_Setting>(json, UtilityEX.SerializerSettings);
            }
            catch
            {
                // old plaintext file, wrong Windows user, or corrupted data - reset rather than migrate
                Debug.LogWarning($"Failed to decrypt {llmpath}, resetting LLM settings.");
                this._llmSetting = new LLM_Setting();
                StoreLLMSetting();
            }
        }

        MigrateLegacyAPIType();
    }

    static readonly string[] legacyAPITypeToProviderId = { "LLM_Provider_custom", "LLM_Provider_google", "LLM_Provider_anthropic", "LLM_Provider_openai", "LLM_Provider_zai", "LLM_Provider_deepseek" };
    void MigrateLegacyAPIType()
    {
#pragma warning disable CS0618 // APIType is [Obsolete], read here only for one-time migration
        foreach (var c in _llmSetting.chatCompletionModels)
        {
            if (!string.IsNullOrEmpty(c.providerId)) continue;
            c.providerId = (c.APIType >= 0 && c.APIType < legacyAPITypeToProviderId.Length) ? legacyAPITypeToProviderId[c.APIType] : "LLM_Provider_custom";
        }
#pragma warning restore CS0618
    }

    // Called by Serializer
    public void NotifyLoadComplete()
    {
        LocalizeDictionary.Instance.Index.cachedLang = DisplaySetting.Language;
        scr_System_SceneManager.current.Initialize();   // load menu_intro
    }

    private void OnDayUpdate(int dt)
    {
        // if loaded texture count less than 30 then dont do 100
        var order = new List<string>(textureUseCounter.Keys);

        // remove extra texture 
        foreach (var key in order)
        {
            if (textureUseCounter[key] <= 0) UnloadTextureCacheDefinitive(key);
        }
             
    }



    private void OnHourUpdate(TimeSpan t)
    {
        var keys = textureUseCounter.Keys.ToList();
        for (int i = keys.Count - 1; i >= 0; i--)
        {
            textureUseCounter[keys[i]] -= 1;
           // if (textureUseCounter[keys[i]] <= 0) UnloadTextureCache(keys[i]);
        }
    }

    public int PortraitCacheHour = 48;


    public bool GetSprite(string path, out Sprite sprite)
    {
        if (this.texSprites.TryGetValue(path, out sprite))
        {
            this.textureUseCounter[path] = PortraitCacheHour;
            return true;
        }
        else return false;
    }

    /// <summary>
    /// Caches tex under path and returns its sprite. meshType: FullRect skips the alpha outline scan of Tight (slow on large textures);
    /// UI Images draw a quad either way unless useSpriteMesh is set.
    /// </summary>
    public Sprite MakeSprite(string path, Texture2D tex, SpriteMeshType meshType = SpriteMeshType.Tight)
    {
        if (tex == null) return SpriteAsset.transparent;

        if (this.textureUseCounter.Count > 40)
        {
            OnDayUpdate(1);
            Debug.Log($"Clearing Sprite cache, new size {textureUseCounter.Count}");
        }
        if (!this.textures.ContainsKey(path)) this.textures.Add(path, tex);
        else if (this.textures[path] != tex)
        {
            Destroy(tex);
            tex = this.textures[path];
        }


        if (!this.texSprites.ContainsKey(path)) this.texSprites.Add(path, Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100.0f, 0, meshType));

        this.textureUseCounter[path] = PortraitCacheHour;
        return this.texSprites[path];
    }

    /// <summary>Cached texture (with or without a sprite) for path; refreshes its use counter like GetSprite.</summary>
    public bool GetTexture(string path, out Texture2D tex)
    {
        if (this.textures.TryGetValue(path, out tex) && tex != null)
        {
            this.textureUseCounter[path] = PortraitCacheHour;
            return true;
        }
        tex = null;
        return false;
    }

    /// <summary>
    /// Caches a composite source texture and its trim under key, without creating a sprite (the compositor only needs the texture).
    /// Same lifetime as MakeSprite. Returns the cached texture and trim (tex is destroyed when another one is already cached).
    /// Trimmed textures must use their own keys: a plain sprite lookup of the image path would show the cut texture misplaced.
    /// </summary>
    public Texture2D CacheTexture(string key, Texture2D tex, ref AssetsLoader.CompositeSourceTrim trim)
    {
        if (tex == null) return null;
        if (this.textureUseCounter.Count > 40) OnDayUpdate(1);
        if (this.textures.TryGetValue(key, out var existing) && existing != null)
        {
            if (existing != tex) Destroy(tex);
            tex = existing;
            if (this.textureTrims.TryGetValue(key, out var existingTrim)) trim = existingTrim;
        }
        else
        {
            this.textures[key] = tex;
            this.textureTrims[key] = trim;
        }
        this.textureUseCounter[key] = PortraitCacheHour;
        return tex;
    }

    /// <summary>Trim stored by CacheTexture for key; false = none (the texture is the whole image).</summary>
    public bool TryGetTextureTrim(string key, out AssetsLoader.CompositeSourceTrim trim)
    {
        return this.textureTrims.TryGetValue(key, out trim);
    }
    protected void UnloadTextureCacheDefinitive(string key)
    {
        textureUseCounter.Remove(key);
        if (texSprites.TryGetValue(key, out var sprite))
        {
            Destroy(sprite);
            texSprites.Remove(key);
        }
        if (textures.TryGetValue(key, out var texture2D))
        {
            Destroy(texture2D);
            textures.Remove(key);
        }
        textureTrims.Remove(key);
    }
    public void UnloadTextureCache(string path)
    {
       //Debug.LogError($"UnloadTextureCache [{path}]");
        textureUseCounter[path] = 0;
    }

    Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    Dictionary<string, int> textureUseCounter = new Dictionary<string, int>();
    Dictionary<string, Sprite> texSprites = new Dictionary<string, Sprite>();
    /// <summary>Composite source textures cached by CacheTexture: where each sits on its original image.</summary>
    Dictionary<string, AssetsLoader.CompositeSourceTrim> textureTrims = new Dictionary<string, AssetsLoader.CompositeSourceTrim>();

    readonly Dictionary<string, List<PortraitManager.CharaPortrait>[]> globalPortraitHandlers =
        new Dictionary<string, List<PortraitManager.CharaPortrait>[]>(StringComparer.OrdinalIgnoreCase);
    readonly List<PortraitManager.CharaPortrait> emptyGlobalPortraitHandlers = new List<PortraitManager.CharaPortrait>();

    /// <summary>
    /// Pre-game portrait previews (new game menu): GetGlobalPortraitHandlers returns nothing and builds/caches nothing.
    /// Set only around a synchronous draw; the game launch's loading screen builds the handlers (PortraitManager.CacheInternal).
    /// </summary>
    [NonSerialized] public bool skipGlobalPortraitHandlers = false;

    bool CanLoadGlobalPortraits(string templateID) =>
        !string.IsNullOrEmpty(templateID) && !isSafeMode && !skipGlobalPortraitHandlers &&
        !string.IsNullOrEmpty(scr_System_Serializer.current?.GlobalPortraitTemplateJson);

    internal bool NeedsGlobalPortraitCache(string templateID) =>
        CanLoadGlobalPortraits(templateID) && !globalPortraitHandlers.ContainsKey(templateID);

    internal IEnumerator CacheGlobalPortraitHandlers(string templateID)
    {
        while (this == current && NeedsGlobalPortraitCache(templateID))
        {
            int revision = GlobalPortraitTemplate.Revision;
            var entries = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(templateID)?.Portrait?.useGlobalHandler;
            // Snapshot the roots before yielding. State lists and generated assets can change between frames.
            var folders = new List<(string path, bool prune)>();
            if (entries != null)
                foreach (var entry in entries)
                {
                    if (entry == null || entry.disabled || string.IsNullOrEmpty(entry.path)) continue;
                    foreach (var root in GlobalPortraitTemplate.GetStateSets(entry.path)) folders.Add((root.Key, true));
                    foreach (var root in GlobalPortraitTemplate.GetStateSets(entry.fallback)) folders.Add((root.Key, true));
                }
            if (GeneratedPortraitRegistry.TryGetVersion(templateID, out _))
                foreach (var root in GeneratedPortraitRegistry.GetRoots(templateID)) folders.Add((root.Key, false));

            foreach (var folder in folders)
            {
                yield return GlobalPortraitTemplate.WarmFolder(folder.path, folder.prune);
                if (this != current || !NeedsGlobalPortraitCache(templateID)) yield break;
                if (revision != GlobalPortraitTemplate.Revision) break;
            }
            if (revision != GlobalPortraitTemplate.Revision) continue;
            // Reuse the normal merge, key gating and per-template copy logic on the main thread.
            GetGlobalPortraitHandlers(templateID);
            yield break;
        }
    }

    public List<PortraitManager.CharaPortrait> GetGlobalPortraitHandlers(string templateID, bool generatedAssets = false)
    {
        if (!CanLoadGlobalPortraits(templateID)) return emptyGlobalPortraitHandlers;
        if (!globalPortraitHandlers.TryGetValue(templateID, out var lists))
        {
            lists = new[] { new List<PortraitManager.CharaPortrait>(), new List<PortraitManager.CharaPortrait>() };
            var template = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(templateID)?.Portrait;
            FillGlobalPortraitHandlers(template, lists[0]);
            // Variants are shared with the folder cache, which receives new image paths in place.
            if (GeneratedPortraitRegistry.TryGetVersion(templateID, out _))
                FillGeneratedPortraitHandlers(templateID, lists[1]);
            globalPortraitHandlers.Add(templateID, lists);
        }
        return generatedAssets ? (GeneratedPortraitRegistry.Enabled ? lists[1] : emptyGlobalPortraitHandlers) : lists[0];
    }

    /// <summary>
    /// Copies of every useGlobalHandler entry's handlers, in entry order. No image resolved on any path: nothing is kept and
    /// template.globalHandlerNoAssets is set until an image is added (OnGlobalPortraitImageAdded).
    /// </summary>
    void FillGlobalPortraitHandlers(PortraitManager template, List<PortraitManager.CharaPortrait> list)
    {
        var entries = template?.useGlobalHandler;
        if (entries == null) return;
        for (int index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (entry == null || entry.disabled || string.IsNullOrEmpty(entry.path)) continue;
            // set.Key = the entry's handlers for one state (merged with entry.fallback when given), set.Value = the state gate
            foreach (var set in GlobalPortraitTemplate.GetEntrySets(entry.path, entry.fallback))
            {
                // one stopRecursion scope per set (PortraitManager.GetValidPortraitInner)
                var token = new object();
                foreach (var handler in set.Key)
                {
                    var copy = handler.Copy();
                    if (copy == null) continue;
                    copy.isGenerated = true;
                    copy.globalSet = token;
                    if (entry.selfKeys != null && entry.selfKeys.Count > 0)
                        copy.RequireSelfContextKeys = copy.RequireSelfContextKeys.Concat(entry.selfKeys).Distinct().ToList();
                    if (entry.HasEquipmentCondition)
                        copy.RequireSelfContextKeys = copy.RequireSelfContextKeys.Concat(new[] { entry.EquipmentKey(index) }).ToList();
                    if (entry.targetKeys != null && entry.targetKeys.Count > 0)
                        copy.RequireTargetContextKeys = copy.RequireTargetContextKeys.Concat(entry.targetKeys).Distinct().ToList();
                    if (!string.IsNullOrEmpty(set.Value))
                        copy.RequireSelfContextKeys = copy.RequireSelfContextKeys.Concat(new[] { set.Value }).Distinct().ToList();
                    list.Add(copy);
                }
            }
        }

        // GetHandlers(pruneEmpty) keeps only handlers with images: any left = assets
        template.globalHandlerNoAssets = list.Count == 0;
    }

    /// <summary>
    /// Asset-added notification (GeneratedPortraitRegistry.Add, after GlobalPortraitTemplate.AddImage): refill, in place, the lists of
    /// templates flagged globalHandlerNoAssets (folder cache hit, no rebuild of the template). Unflagged templates already got the image.
    /// </summary>
    public void OnGlobalPortraitImageAdded()
    {
        var bases = scr_System_Serializer.current?.MasterList?.Character_Bases;
        if (bases == null) return;
        foreach (var pair in globalPortraitHandlers)
        {
            var template = bases.GetByID(pair.Key)?.Portrait;
            if (template == null || !template.globalHandlerNoAssets) continue;
            pair.Value[0].Clear();
            FillGlobalPortraitHandlers(template, pair.Value[0]);
        }
    }

    public void AddGeneratedPortraitHandlers(string templateID)
    {
        // A newly published root can populate an empty list or precede an existing base set, in place.
        if (!globalPortraitHandlers.TryGetValue(templateID, out var lists)) return;
        lists[1].Clear();
        FillGeneratedPortraitHandlers(templateID, lists[1]);
    }

    void FillGeneratedPortraitHandlers(string templateID, List<PortraitManager.CharaPortrait> list)
    {
        foreach (var root in GeneratedPortraitRegistry.GetRoots(templateID))
        {
            // one stopRecursion scope per generated root (PortraitManager.GetValidPortraitInner)
            var token = new object();
            foreach (var handler in GlobalPortraitTemplate.GetHandlers(root.Key))
            {
                var copy = handler.Copy();
                if (copy == null) continue;
                copy.isGenerated = true;
                copy.globalSet = token;
                if (!string.IsNullOrEmpty(root.Value))
                    copy.RequireSelfContextKeys = copy.RequireSelfContextKeys.Concat(new[] { root.Value }).Distinct().ToList();
                list.Add(copy);
            }
        }
    }

    public void ClearGlobalPortraitHandlers() => globalPortraitHandlers.Clear();

    // ── Spine data cache ──────────────────────────────────────────────────
    private Dictionary<string, SpineDataTiny> _spineDataCache = new();

    public bool TryGetSpineCache(string skeletonPath, out SpineDataTiny data)
        => _spineDataCache.TryGetValue(skeletonPath, out data) && data.initialized;

    public void RegisterSpineCache(string skeletonPath, SpineDataTiny data)
    {
        if (_spineDataCache.TryGetValue(skeletonPath, out var existing)) existing.Clear();
        _spineDataCache[skeletonPath] = data;
    }

    public void ClearSpineCache()
    {
        foreach (var entry in _spineDataCache.Values) entry.Clear();
        _spineDataCache.Clear();
    }

    private void Initialize()
    {
        

    }


    public Color32 Color_neutral { get { return DisplaySetting.TextColor_neutral.Color; } }
    public Color32 Color_hover { get { return DisplaySetting.TextColor_hover.Color; } }

    public bool adult
    {
        get
        {
            if (!isSafeMode && ContentSetting.adultContent) return true;
            else return false;
        }
    }

    public bool gay
    {
        get
        {
            if (!isSafeMode && ContentSetting.adultContent) return true;
            else return false;
        }
    }

    public TMP_FontAsset DefaultFallbackFont;
    public List<LanguageFontFallback> LanguageFallbackFonts = new List<LanguageFontFallback>();

    string _resolvedFontLanguage = null;
    TMP_FontAsset _resolvedFont = null;

    public TMP_FontAsset Font
    {
        get
        {
            string lang = Language;
            if (_resolvedFont == null || _resolvedFontLanguage != lang) ResolveFont(lang);
            return _resolvedFont;
        }
    }

    void ResolveFont(string lang)
    {
        _resolvedFontLanguage = lang;
        _resolvedFont = null;

        if (DisplaySetting.FontSelection.TryGetValue(lang, out var assetName) && !string.IsNullOrEmpty(assetName))
        {
            _resolvedFont = scr_System_FontManager.LoadFontAsset(lang, assetName);
        }

        if (_resolvedFont == null) _resolvedFont = GetFallbackFont(lang);
    }

    /// <summary>
    /// The font this language would use with no saved FontSelection override - i.e. what "default
    /// font" resolves to. Used by the display settings preview so it reflects the actual fallback
    /// even while a different font is currently active.
    /// </summary>
    public TMP_FontAsset GetFallbackFont(string lang)
    {
        var fallback = LanguageFallbackFonts.Find(f => f.Language == lang);
        return fallback != null ? fallback.Font : DefaultFallbackFont;
    }

    public void SetFontSelection(string language, string assetName)
    {
        DisplaySetting.FontSelection[language] = assetName ?? "";
        SaveUserPref();
        _resolvedFontLanguage = null;
    }

    public XRay_Mode xray_mode
    {
        get
        {
            if (isSafeMode || !ContentSetting.adultContent) return XRay_Mode.disabled;
            else return ContentSetting.adultContent_xray;
        }
    }

    public IEnumerator Wait(float i)
    {
        yield return new WaitForSeconds(i);
    }



    public bool isMale(Character_Trainable c)
    {
        if (isSafeMode) return c.Appearance == Humanoid_GenderAppearance.Male;
        if (c.Body == null) return false;

        bool hasP = c.Body.HasBodyTag("penis");
        bool hasV = c.Body.HasBodyTag("vagina");

        bool cond1 = (ContentSetting.Male_Appearance == Gender_App_Condition.male_only && c.Appearance == Humanoid_GenderAppearance.Male)
    || (ContentSetting.Male_Appearance == Gender_App_Condition.male_or_ambi && c.Appearance != Humanoid_GenderAppearance.Female)
    || (ContentSetting.Male_Appearance == Gender_App_Condition.dont_care);
        bool cond2 = (ContentSetting.Male_Penis == Gender_Condition.require && hasP)
            || (ContentSetting.Male_Penis == Gender_Condition.forbid && !hasP)
            || (ContentSetting.Male_Penis == Gender_Condition.dont_care);
        bool cond3 = (ContentSetting.Male_Vagina == Gender_Condition.require && hasV)
            || (ContentSetting.Male_Vagina == Gender_Condition.forbid && !hasV)
            || (ContentSetting.Male_Vagina == Gender_Condition.dont_care);
        return cond1 && cond2 & cond3;
    }

    public bool isMale(CharaTemplate c)
    {
        if (isSafeMode) return false;

        bool cond1 = (ContentSetting.Male_Appearance == Gender_App_Condition.male_only && c.Appearance == Humanoid_GenderAppearance.Male)
    || (ContentSetting.Male_Appearance == Gender_App_Condition.male_or_ambi && c.Appearance != Humanoid_GenderAppearance.Female)
    || (ContentSetting.Male_Appearance == Gender_App_Condition.dont_care);
        bool cond2 = (ContentSetting.Male_Penis == Gender_Condition.require && c.isMale)
            || (ContentSetting.Male_Penis == Gender_Condition.forbid && !c.isMale)
            || (ContentSetting.Male_Penis == Gender_Condition.dont_care);
        bool cond3 = (ContentSetting.Male_Vagina == Gender_Condition.require && c.isFemale)
            || (ContentSetting.Male_Vagina == Gender_Condition.forbid && !c.isFemale)
            || (ContentSetting.Male_Vagina == Gender_Condition.dont_care);
        return cond1 && cond2 & cond3;
    }

    public bool isFemale(Character_Trainable c)
    {
        if (isSafeMode) return c.Appearance == Humanoid_GenderAppearance.Female;

        if (c.Body == null) return false;
        bool hasP = c.Body.HasBodyTag("penis");
        bool hasV = c.Body.HasBodyTag("vagina");

        bool cond1 = (ContentSetting.Female_Appearance == Gender_App_Condition.female_only && c.Appearance == Humanoid_GenderAppearance.Female)
    || (ContentSetting.Female_Appearance == Gender_App_Condition.female_or_ambi && c.Appearance != Humanoid_GenderAppearance.Male)
    || (ContentSetting.Female_Appearance == Gender_App_Condition.dont_care);
        bool cond2 = (ContentSetting.Female_Penis == Gender_Condition.require && hasP)
            || (ContentSetting.Female_Penis == Gender_Condition.forbid && !hasP)
            || (ContentSetting.Female_Penis == Gender_Condition.dont_care);
        bool cond3 = (ContentSetting.Female_Vagina == Gender_Condition.require && hasV)
            || (ContentSetting.Female_Vagina == Gender_Condition.forbid && !hasV)
            || (ContentSetting.Female_Vagina == Gender_Condition.dont_care);
        return cond1 && cond2 & cond3;
    }


    public bool isFemale(CharaTemplate c)
    {
        if (isSafeMode || ContentSetting == null) return false;
        // template calls should never be executed when safemode -> this whole menu shouldnt show at all
        Debug.Log($"{c}");
        bool cond1 = (ContentSetting.Female_Appearance == Gender_App_Condition.female_only && c.Appearance == Humanoid_GenderAppearance.Female)
    || (ContentSetting.Female_Appearance == Gender_App_Condition.female_or_ambi && c.Appearance != Humanoid_GenderAppearance.Male)
    || (ContentSetting.Female_Appearance == Gender_App_Condition.dont_care);
        bool cond2 = (ContentSetting.Female_Penis == Gender_Condition.require && c.isMale)
            || (ContentSetting.Female_Penis == Gender_Condition.forbid && !c.isMale)
            || (ContentSetting.Female_Penis == Gender_Condition.dont_care);
        bool cond3 = (ContentSetting.Female_Vagina == Gender_Condition.require && c.isFemale)
            || (ContentSetting.Female_Vagina == Gender_Condition.forbid && !c.isFemale)
            || (ContentSetting.Female_Vagina == Gender_Condition.dont_care);
        return cond1 && cond2 & cond3;
    }

    public List<InteractionGenderType> GetGender(int refID)
    {
        Character_Trainable c = scr_System_CampaignManager.current.FindInstanceByID(refID);
        if (c == null) return null;
        return GetGender(c);
    }


    public List<string> allusedConsoleCommands = new List<string>();
    [NonSerialized][JsonIgnore] public string storedConsoleCommand = "";
    public InteractionGenderType GetGenderSimple(Character_Trainable c)
    {
        if (scr_System_CentralControl.current.isSafeMode)
        {
            return c.Appearance == Humanoid_GenderAppearance.Male ? InteractionGenderType.male : c.Appearance == Humanoid_GenderAppearance.Female ? InteractionGenderType.female : InteractionGenderType.none;
        }

        List<InteractionGenderType> complexResult = GetGender(c);
        if (complexResult.Contains(InteractionGenderType.male)) return InteractionGenderType.male;
        else if (complexResult.Contains(InteractionGenderType.female)) return InteractionGenderType.female;
        else return InteractionGenderType.ambi;
    }

    public List<InteractionGenderType> GetGender(Character_Trainable c)
    {
        if (scr_System_CentralControl.current.isSafeMode)
        {
            var res = new List<InteractionGenderType>();
            if (c.Appearance == Humanoid_GenderAppearance.Male) res.Add(InteractionGenderType.male);
            else if (c.Appearance == Humanoid_GenderAppearance.Female) res.Add(InteractionGenderType.female);

            return res;
        }

        var result = new List<InteractionGenderType>();

        if (scr_System_CentralControl.current.ContentSetting.GenderPriority == Gender_Priority.female_first)
        {
            if (isFemale(c)) result.Add( InteractionGenderType.female);
            else if (isMale(c)) result.Add(InteractionGenderType.male);
            else result.Add(InteractionGenderType.ambi);
        }
        else
        {
            if (isMale(c)) result.Add(InteractionGenderType.male);
            else if (isFemale(c)) result.Add(InteractionGenderType.female);
            else result.Add(InteractionGenderType.ambi);
        }

        if (c.isHumanoid) result.Add(InteractionGenderType.human);
        else if (c.isAnimal) result.Add(InteractionGenderType.animal);
        else if (c.isCreature) result.Add(InteractionGenderType.creature);

        if (c.isDead) result.Add(InteractionGenderType.corpse);

        return result;
    }

    public InteractionGenderType GetGenderSimple(CharaTemplate c)
    {
        if (scr_System_CentralControl.current.isSafeMode) return InteractionGenderType.none;

        if (scr_System_CentralControl.current.ContentSetting.GenderPriority == Gender_Priority.female_first)
        {
            if (isFemale(c)) return InteractionGenderType.female;
            else if (isMale(c)) return InteractionGenderType.male;
            else return InteractionGenderType.ambi;
        }
        else
        {
            if (isMale(c)) return InteractionGenderType.male;
            else if (isFemale(c)) return InteractionGenderType.female;
            else return InteractionGenderType.ambi;
        }
    }

    public string GetGenderSymbol(int refID)
    {
        var s = GetGender(refID);
        if ( s.Contains(InteractionGenderType.female)) return "\u2640";
        else if (s.Contains(InteractionGenderType.male)) return "\u2642";
        else if (s.Contains(InteractionGenderType.ambi)) return "\u2642\u2640";
        else return "";
        
    }



    public bool CanHaveSex(List<Character_Trainable> doers, List<Character_Trainable> receivers, out string tooltip)
    {
        List<InteractionGenderType> doersG = new List<InteractionGenderType>();
        List<InteractionGenderType> receiversG = new List<InteractionGenderType>();

        foreach(var i in doers) doersG.AddRange(GetGender(i));
        foreach(var i in receivers) receiversG.AddRange(GetGender(i));

        doersG = doersG.Distinct().ToList();
        receiversG = receiversG.Distinct().ToList();

        foreach (var i in doersG)
        {
            foreach (var j in receiversG)
            {
                if (!CanHaveSex(i, j))
                {
                    tooltip = LocalizeDictionary.QueryThenParse("ui_GetValidVariant_InteractionGenderType")
                        .Replace("$doer$", $"{i}")
                        .Replace("$receiver$", $"{j}");
                    return false;
                }
            }
        }
        tooltip = "";
        return true;

    }

    protected bool CanHaveSex(InteractionGenderType doerGender, InteractionGenderType receiverGender)
    {

        bool value = true;

        if (doerGender == InteractionGenderType.animal)
        {
            if (receiverGender == InteractionGenderType.male) value = scr_System_CentralControl.current.ContentSetting.creature_on_male.value;
            else if (receiverGender == InteractionGenderType.female) value = scr_System_CentralControl.current.ContentSetting.creature_on_female.value;
            else if (receiverGender == InteractionGenderType.ambi) value = scr_System_CentralControl.current.ContentSetting.creature_on_ambi.value;
            else if (receiverGender == InteractionGenderType.animal) value = scr_System_CentralControl.current.ContentSetting.creature_on_creature.value;
            else if (receiverGender == InteractionGenderType.corpse) value = scr_System_CentralControl.current.ContentSetting.creature_on_necro.value;
        }
        else if (doerGender == InteractionGenderType.male)
        {
            if (receiverGender == InteractionGenderType.male) value = scr_System_CentralControl.current.ContentSetting.male_on_male.value;
            else if (receiverGender == InteractionGenderType.female) value = scr_System_CentralControl.current.ContentSetting.male_on_female.value;
            else if (receiverGender == InteractionGenderType.ambi) value = scr_System_CentralControl.current.ContentSetting.male_on_ambi.value;
            else if (receiverGender == InteractionGenderType.animal) value = scr_System_CentralControl.current.ContentSetting.male_on_creature.value;
            else if (receiverGender == InteractionGenderType.corpse) value = scr_System_CentralControl.current.ContentSetting.male_on_necro.value;
        }
        else if (doerGender == InteractionGenderType.female)
        {
            if (receiverGender == InteractionGenderType.male) value = scr_System_CentralControl.current.ContentSetting.female_on_male.value;
            else if (receiverGender == InteractionGenderType.female)  value = scr_System_CentralControl.current.ContentSetting.female_on_female.value;
            else if (receiverGender == InteractionGenderType.ambi) value = scr_System_CentralControl.current.ContentSetting.female_on_ambi.value;
            else if (receiverGender == InteractionGenderType.animal) value = scr_System_CentralControl.current.ContentSetting.female_on_creature.value;
            else if (receiverGender == InteractionGenderType.corpse) value = scr_System_CentralControl.current.ContentSetting.female_on_necro.value;
        }
        else if (doerGender == InteractionGenderType.ambi)
        {
            if (receiverGender == InteractionGenderType.male)  value = scr_System_CentralControl.current.ContentSetting.ambi_on_male.value;
            else if (receiverGender == InteractionGenderType.female) value = scr_System_CentralControl.current.ContentSetting.ambi_on_female.value;
            else if (receiverGender == InteractionGenderType.ambi) value = scr_System_CentralControl.current.ContentSetting.ambi_on_ambi.value;
            else if (receiverGender == InteractionGenderType.animal) value = scr_System_CentralControl.current.ContentSetting.ambi_on_creature.value;
            else if (receiverGender == InteractionGenderType.corpse) value = scr_System_CentralControl.current.ContentSetting.ambi_on_necro.value;
        }

        return value;
    }

    protected bool CanHaveSex(List<InteractionGenderType> doer, List<InteractionGenderType> receiver)
    {
        foreach(var i in doer) foreach(var j in receiver) if (!CanHaveSex(i,j)) return false;
        return true;
    }

    public bool CanHaveSex(int doerRefID, int receiverRefID)
    {
        Character_Trainable doer = scr_System_CampaignManager.current.FindInstanceByID(doerRefID);
        Character_Trainable receiver = scr_System_CampaignManager.current.FindInstanceByID(receiverRefID);

        return CanHaveSex(GetGender(doer), GetGender(receiver));
    }

    public bool CanInteractWith(int doerRefID, int receiverRefID)
    {
        Character_Trainable c = scr_System_CampaignManager.current.FindInstanceByID(doerRefID);
        if ((!c.isImprisoned || scr_System_CampaignManager.current.Map.IsBothCharaInSameRoom(doerRefID, receiverRefID)) &&
            (!c.isRestrained || (c.Jail != null && c.Jail.hasContent(receiverRefID)))) return true;
        return false;
    }

    public void AutoSave()
    {
        if (scr_UpdateHandler.current.Lock) return;
        if (scr_System_CampaignManager.current.Player.CurrentJob is Job_Sex_Group) return;

        scr_UpdateHandler.current.NotifySL(true);
        WriteSaveTo(scr_System_Serializer.AutosavePath);
        scr_UpdateHandler.current.NotifySL(false);
    }

    public void QuickSave()
    {
        scr_UpdateHandler.current.NotifySL(true);

        var time = DateTime.Now;
        var fileName = time.Year+"-"+time.Month.ToString("D2")+"-"+time.Day.ToString("D2") + " "+time.Hour.ToString("D2") + "H "+time.Minute.ToString("D2") +"M " + time.Second.ToString("D2") + "S";
        var path = $"{scr_System_Serializer.SavePath}/{fileName}.json";
        WriteSaveTo(path);
        scr_System_CampaignManager.current.QuickSaveFilePath = path;

        scr_UpdateHandler.current.NotifySL(false);
        Debug.Log("Saving Complete!");
    }

    /// <summary>
    /// Plain player-facing save write: serializes the full current game state to an arbitrary path.
    /// No overlay/guards of its own - AutoSave/QuickSave wrap this with NotifySL and their validity
    /// checks. This is deliberately NOT a "silent save": background saving with no UI side effects
    /// is LLM-checkpoint-exclusive and lives in LLMCheckpointStore.WriteCheckpoint.
    /// </summary>
    void WriteSaveTo(string path)
    {
        var save = new SaveFile(true);
        string s = JsonConvert.SerializeObject(save, Formatting.Indented, UtilityEX.SerializerSettings);

        var file = new System.IO.FileInfo(path);
        file.Directory.Create();
        File.WriteAllText(file.FullName, s);
    }

    public void QuickLoad()
    {
        var path = scr_System_CampaignManager.current.QuickSaveFilePath;
        if (path == null || path.Length < 1)
        {
            Debug.LogError("QuickLoad path invalid");
            return;
        }

        SaveFile save = SaveFile.Read(path);

        // no load browser here: a missing mod refuses the load (hard fail, before anything is wiped),
        // other mod list differences are only logged
        var modMissing = ModLoader.DescribeMissingMods(save.Mods);
        if (modMissing != null)
        {
            Debug.LogError($"QuickLoad {path} refused: {modMissing}");
            return;
        }
        var modMismatch = ModLoader.DescribeModListMismatch(save.Mods);
        if (modMismatch != null) Debug.LogWarning($"QuickLoad {path}: {modMismatch}");

        // Regular-load wipe (user decision 2.2): QuickLoad bypasses scr_UpdateHandler.LoadSaveFile,
        // so the LLM comparison chain's wipe has to happen here explicitly - loading a save must
        // never resurrect a stale comparison chain.
        LLMSessionStore.Clear();

        save.LoadSave();

        Debug.Log("Loading Complete!");
    }


}


/// <summary>
/// One enabled data mod as recorded in a save (see ModLoader.CurrentModList / DescribeModListMismatch).
/// </summary>
public class SaveModEntry
{
    public string ModID;
    public string name;
    public string version;
}

public class SaveFileHolder
{
    public string Version;
    public string SaveDescription;
    public string Language;
    public bool SafeMode;
    public List<SaveModEntry> Mods;     // null = save made before mods were recorded (treated as no mods)

    public string FilePath = "";

    [JsonIgnore] public SaveFile InnerFile{get{
        return SaveFile.Read(FilePath);
    }}

    /// <summary>
    /// True only when a path is set AND the file actually exists on disk - InnerFile deserializes
    /// synchronously from that path, so a missing file must be caught here (graceful degradation
    /// at the validity check) instead of throwing FileNotFoundException at the load site. The
    /// existence probe only runs on explicit validity checks (load attempts, save-browser
    /// selection), never per-frame.
    /// </summary>
    [JsonIgnore] public bool isValid{get{ return FilePath != "" && File.Exists(FilePath); }}

}


public class SaveFile
{
    // Includes saves made on the day the shop item IDs were renamed.
    const int ShopItemIDsRenamedUpToBuild = 20261202;
    const string GenericJPClothingPrefix = "clothing_jp_";
    static readonly Dictionary<string, string> RenamedVibratingDildoIDs = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["body_equipment_vibrator"] = "body_equipment_vibrating_dildo",
        ["body_equipment_vibrator_small"] = "body_equipment_vibrating_dildo_small",
        ["body_equipment_vibrator_large"] = "body_equipment_vibrating_dildo_large",
        ["body_equipment_vibrator_vagina"] = "body_equipment_vibrating_dildo_vagina",
        ["body_equipment_vibrator_anus"] = "body_equipment_vibrating_dildo_anus",
        ["vibrator_penis_base"] = "vibrating_dildo_penis_base"
    };
    static readonly Dictionary<string, HashSet<string>> RenamedShopItems = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        [GenericJPClothingPrefix + "dkn_"] = new HashSet<string>(StringComparer.Ordinal)
        {
            "sports_bra", "sports_panties", "racerback_tank", "running_shorts", "yoga_leggings", "jersey_top",
            "compression_shirt", "training_pants", "running_shoes", "sweat_headband", "wrist_bands",
            "swimsuit_onepiece", "bikini_top", "bikini_bottom", "swim_trunks", "rash_guard", "bathtowel_wrap", "bathtowel_waist"
        },
        [GenericJPClothingPrefix + "aoy_"] = new HashSet<string>(StringComparer.Ordinal)
        {
            "dress_shirt", "polo_shirt", "slim_suit", "chino_pants", "denim_jeans", "bomber_jacket",
            "boxer_briefs", "leather_belt", "silk_necktie", "casual_sneakers"
        },
        [GenericJPClothingPrefix + "gu_"] = new HashSet<string>(StringComparer.Ordinal)
        {
            "offshoulder_onepiece", "floral_longdress", "chiffon_blouse", "highwaist_skirt", "pleated_miniskirt",
            "skinny_jeans", "cardigan", "ribbon_headband", "ballet_flats", "lace_ankle_socks"
        },
        [GenericJPClothingPrefix + "popo_"] = new HashSet<string>(StringComparer.Ordinal)
        {
            "lace_babydoll", "crotchless_panty", "garter_belt", "fishnet_stockings", "bunny_leotard",
            "nurse_costume", "cutout_bodysuit", "opencup_bra", "bell_collar", "thighhigh_heelboots"
        }
    };

    public string Version;
    public string Language;
    public string SaveDescription;
    public bool SafeMode;
    // enabled data mods at save time. Must stay declared before Time: UtilityEX.ReadSaveHolder only reads the
    // header fields and stops at "Time"
    public List<SaveModEntry> Mods;
    public scr_System_Time_Serializable Time;
    public scr_System_CampaignManager_Serializable Campaign;
    public Dictionary<string, EventManager.EventCooldown> EventCooldowns;
    public List<EventManager.ActiveEventChain> EventChains;
    public List<EventManager.ActiveDeviceChain> DeviceVibrationChains;

    public SaveFile() { }
    public SaveFile(bool createNew)
    {
        var playerRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(0);
        var playerFloor = scr_System_CampaignManager.current.Map.GetFloorByRoomRefID(playerRoom.RefID);

        this.Time = scr_System_Time.current.GetSerializable();
        this.Campaign = scr_System_CampaignManager.current.GetSerializable();
        this.EventCooldowns = scr_UpdateHandler.current.EventHandler.eventCooldowns;
        this.EventChains = scr_UpdateHandler.current.EventHandler.activeChains;
        this.DeviceVibrationChains = scr_UpdateHandler.current.EventHandler.activeDeviceChains;
        this.Version = Application.version;
        this.Language = LocalizeDictionary.Instance.Index.cachedLang;
        this.SaveDescription = LocalizeDictionary.QueryThenParse("ui_load_fileDescription")
                .Replace("$days$", Time.ElapesedTime.Days.ToString())
                .Replace("$hours$", Time.currentDate.TimeOfDay.Hours.ToString("D2"))
                .Replace("$minutes$", Time.currentDate.TimeOfDay.Minutes.ToString("D2"))
                .Replace("$playerName$", scr_System_CampaignManager.current.Player.FullName)
                .Replace("$floor$", playerFloor == null? "unknown" : playerFloor.displayName)
                .Replace("$room$", playerRoom.DisplayName)
                .Replace("$scenarioName$", LocalizeDictionary.QueryThenParse(this.Campaign.campaignSettingID));
        this.SafeMode = scr_System_CentralControl.current.isSafeMode;
        this.Mods = ModLoader.CurrentModList();
    }
    /// <summary>Version of the save being loaded, set only for the duration of LoadSave (null otherwise) - for save migrations.</summary>
    public static string LoadingVersion = null;

    /// <summary>
    /// True while loading a save whose build number (the part after the last '-', e.g. v0.2-20261113) is at or below
    /// <paramref name="build"/>. A missing or unparseable version counts as older. False outside a save load.
    /// </summary>
    public static bool LoadingSaveAtOrBefore(int build)
    {
        return LoadingVersion != null && AtOrBeforeBuild(LoadingVersion, build);
    }

    static bool AtOrBeforeBuild(string version, int build)
    {
        int dash = version.LastIndexOf('-');
        return dash < 0 || !int.TryParse(version.Substring(dash + 1), out int saveBuild) || saveBuild <= build;
    }

    internal static SaveFile Read(string path)
    {
        string json = File.ReadAllText(path);
        bool hasLegacyShopItems = RenamedShopItems.Keys.Any(prefix => json.IndexOf(prefix, StringComparison.Ordinal) >= 0);
        bool hasLegacyVibratingDildoIDs = RenamedVibratingDildoIDs.Keys.Any(id => json.IndexOf("\"" + id + "\"", StringComparison.Ordinal) >= 0);
        if (hasLegacyShopItems || hasLegacyVibratingDildoIDs)
        {
            using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
            {
                var save = JObject.Load(reader);
                bool migrateShopItems = hasLegacyShopItems
                    && AtOrBeforeBuild((string)save.GetValue(nameof(Version), StringComparison.OrdinalIgnoreCase) ?? "", ShopItemIDsRenamedUpToBuild);
                if ((migrateShopItems || hasLegacyVibratingDildoIDs)
                    && save.GetValue(nameof(Campaign), StringComparison.OrdinalIgnoreCase) is JObject campaign)
                {
                    FixItemIDs(campaign, migrateShopItems);
                    return save.ToObject<SaveFile>(JsonSerializer.Create(UtilityEX.SerializerSettings));
                }
            }
        }
        return JsonConvert.DeserializeObject<SaveFile>(json, UtilityEX.SerializerSettings);
    }

    internal static void MigrateInheritedItems(JObject items, string version)
    {
        if (items != null) FixItemIDs(items, AtOrBeforeBuild(version ?? "", ShopItemIDsRenamedUpToBuild));
    }

    // Migrate persisted item and component IDs, wardrobe pieces, and retail references before they can be resolved.
    static void FixItemIDs(JObject campaign, bool migrateShopItems)
    {
        string Replacement(string id)
        {
            if (id != null && RenamedVibratingDildoIDs.TryGetValue(id, out string replacement))
                return replacement;
            return migrateShopItems ? ShopItemReplacement(id) : null;
        }

        var renamedRetailKeys = new List<JProperty>();
        foreach (var property in campaign.Descendants().OfType<JProperty>())
        {
            switch (property.Name)
            {
                case "parentID":
                case "baseID":
                case "matchByID":
                case "retailID":
                    if (property.Value is JValue value && value.Type == JTokenType.String
                        && Replacement((string)value) is string replacement)
                        value.Value = replacement;
                    break;
                case "lineages":
                case "soldByLineage":
                case "editions":
                    if (property.Value is JObject records)
                        renamedRetailKeys.AddRange(records.Properties().Where(key => Replacement(key.Name) != null));
                    break;
            }
        }

        // Rename editions before their enclosing lineage, whose replacement copies the record.
        renamedRetailKeys.Reverse();
        foreach (var key in renamedRetailKeys)
        {
            string replacement = Replacement(key.Name);
            var records = (JObject)key.Parent;
            // Preserve both records if a mod or manually edited save already used the new ID.
            if (records.Property(replacement) == null) key.Replace(new JProperty(replacement, key.Value));
        }
    }

    static string ShopItemReplacement(string id)
    {
        if (id == null || !id.StartsWith(GenericJPClothingPrefix, StringComparison.Ordinal)) return null;
        foreach (var shop in RenamedShopItems)
        {
            if (!id.StartsWith(shop.Key, StringComparison.Ordinal)) continue;
            string suffix = id.Substring(shop.Key.Length);
            return shop.Value.Contains(suffix) ? GenericJPClothingPrefix + suffix : null;
        }
        return null;
    }

    public void LoadSave()
    {   // external call to updatehandler notifySL
        LoadingVersion = Version ?? "";
        try
        {
            scr_System_Time.current.LoadSerializable(Time);
            scr_System_CampaignManager.current.LoadSerializable(Campaign);
            scr_UpdateHandler.current.EventHandler.eventCooldowns =
                EventCooldowns ?? new Dictionary<string, EventManager.EventCooldown>();
            scr_UpdateHandler.current.EventHandler.activeChains =
                EventChains ?? new List<EventManager.ActiveEventChain>();
            scr_UpdateHandler.current.EventHandler.activeDeviceChains =
                DeviceVibrationChains ?? new List<EventManager.ActiveDeviceChain>();
            scr_UpdateHandler.current.EventHandler.ReconcileDeviceSchedules();
        }
        finally { LoadingVersion = null; }
    }

}

[System.Serializable]
public class DisplaySettings
{

    public string Language = "zh-cn";
    public ColorSetting BackgroundColor_Opaque = new ColorSetting(49, 77, 121, 255);
    public ColorSetting BackgroundColor_Transparent = new ColorSetting(0, 0, 0, 174);

    public ColorSetting TextColor_neutral = new ColorSetting(255, 255, 255, 255);
    public ColorSetting TextColor_hover = new ColorSetting(255, 235, 4, 255);
    public ColorSetting TextColor_toggle = new ColorSetting(0, 255, 255, 255);
    public ColorSetting TextColor_disabled = new ColorSetting(128, 128, 128, 255);
    public ColorSetting TextColor_conflict = new ColorSetting(255, 0, 0, 255);
    public ColorSetting TextColor_maxed = new ColorSetting(120, 0, 128, 255);

    [NonSerialized][JsonIgnore] public Color32 TextColor_transparent = new Color32(0, 0, 0, 0);

    public int MaxLogCount = 50;
    public int ClickDragForgiveness = 100;

    public BoolSetting clearLogs = new BoolSetting(true, "clearLogs");

    public BoolSetting displayPlayerPortraitInLogs = new BoolSetting(true, "displayPlayerPortraitInLogs");

    /// <summary> autoAnimate log lines (lines not about the player: ambient kojo, ongoing, ...) can't take over the portrait.
    /// true: they print without drawing a portrait. false: one that would draw a portrait waits for a click. </summary>
    public BoolSetting inhibitNonTargetInterrupt = new BoolSetting(true, "inhibitNonTargetInterrupt");

    /// <summary> 简化口上: multi-actor commands print one random participant's kojo instead of everyone's </summary>
    public BoolSetting shortenLogsPrint = new BoolSetting(true, "shortenLogsPrint");

    public BoolSetting asciiRenderEnabled = new BoolSetting(false, "asciiRenderEnabled");

    /// <summary> banked expedition events (exploration results, rescue events, MIA self release) run as soon as they are
    /// created instead of waiting for the player's click (ExpeditionUtility.RunBankedEventNow). Not retroactive. </summary>
    public BoolSetting immediateRunExpeditionEvent = new BoolSetting(true, "immediateRunExpeditionEvent");

    public Dictionary<string, string> FontSelection = new Dictionary<string, string>();
}

[System.Serializable]
public class LanguageFontFallback
{
    public string Language;
    public TMP_FontAsset Font;
}

[System.Serializable]
public class ContentSettings
{

    public EnumSetting sex_mode = new EnumSetting((int)Sex_Mode.enabled, typeof(Sex_Mode));
    [JsonIgnore] public Sex_Mode SexMode { get { return (Sex_Mode)sex_mode.enumValue; } }

    [JsonIgnore] public bool adultContent { get { return SexMode != Sex_Mode.disabled; } }

    public EnumSetting sex_presence_mode = new EnumSetting((int)Sex_Presence_Mode.all, typeof(Sex_Presence_Mode));
    [JsonIgnore] public Sex_Presence_Mode SexPresenceMode{ get { return (Sex_Presence_Mode)sex_presence_mode.enumValue; } }

    // First check female, if false then check male, if false again ambi
    public EnumSetting gender_priority = new EnumSetting((int)Gender_Priority.female_first, typeof(Gender_Priority));
    [JsonIgnore] public Gender_Priority GenderPriority { get { return (Gender_Priority)gender_priority.enumValue; } }

    // Male check
    public EnumSetting male_appearance = new EnumSetting((int)Gender_App_Condition.male_only, typeof(Gender_App_Condition));
    public EnumSetting male_penis = new EnumSetting((int)Gender_Condition.require, typeof(Gender_Condition));
    public EnumSetting male_vagina = new EnumSetting((int)Gender_Condition.dont_care, typeof(Gender_Condition));
    [JsonIgnore] public Gender_App_Condition Male_Appearance { get { return (Gender_App_Condition)male_appearance.enumValue; } }
    [JsonIgnore] public Gender_Condition Male_Penis { get { return (Gender_Condition)male_penis.enumValue; } }
    [JsonIgnore] public Gender_Condition Male_Vagina { get { return (Gender_Condition)male_vagina.enumValue; } }

    // Female check
    public EnumSetting female_appearance = new EnumSetting((int)Gender_App_Condition.female_only, typeof(Gender_App_Condition));
    public EnumSetting female_penis = new EnumSetting((int)Gender_Condition.dont_care, typeof(Gender_Condition));
    public EnumSetting female_vagina = new EnumSetting((int)Gender_Condition.require, typeof(Gender_Condition));
    [JsonIgnore] public Gender_App_Condition Female_Appearance { get { return (Gender_App_Condition)female_appearance.enumValue; } }
    [JsonIgnore] public Gender_Condition Female_Penis { get { return (Gender_Condition)female_penis.enumValue; } }
    [JsonIgnore] public Gender_Condition Female_Vagina { get { return (Gender_Condition)female_vagina.enumValue; } }

    // Sex filter Male
    public BoolSetting male_on_female = new BoolSetting(true, "male_on_female");
    public BoolSetting male_on_male = new BoolSetting(false, "male_on_male");
    public BoolSetting male_on_ambi = new BoolSetting(true, "male_on_ambi");

    // Sex filter Female
    public BoolSetting female_on_female = new BoolSetting(true, "female_on_female");
    public BoolSetting female_on_male = new BoolSetting(true, "female_on_male");
    public BoolSetting female_on_ambi = new BoolSetting(true, "female_on_ambi");

    // Sex filter Ambi
    public BoolSetting ambi_on_female = new BoolSetting(true, "ambi_on_female");
    public BoolSetting ambi_on_male = new BoolSetting(false, "ambi_on_male");
    public BoolSetting ambi_on_ambi = new BoolSetting(true, "ambi_on_ambi");

    [JsonIgnore] public EnumSetting _creature_mode = new EnumSetting((int)Creature_Mode.all_male, typeof(Creature_Mode));
    [JsonIgnore] public Creature_Mode CreatureMode { get { return (Creature_Mode)_creature_mode.enumValue; } }

    // Sex filter creature
    [JsonIgnore] public BoolSetting creature_on_female = new BoolSetting(true, "creature_on_female");
    [JsonIgnore] public BoolSetting creature_on_male = new BoolSetting(false, "creature_on_male");
    [JsonIgnore] public BoolSetting creature_on_ambi = new BoolSetting(true, "creature_on_ambi");
    [JsonIgnore] public BoolSetting creature_on_creature = new BoolSetting(false, "creature_on_creature");

    [JsonIgnore] public BoolSetting male_on_creature = new BoolSetting(false, "male_on_creature");
    [JsonIgnore] public BoolSetting female_on_creature = new BoolSetting(true, "female_on_creature");
    [JsonIgnore] public BoolSetting ambi_on_creature = new BoolSetting(true, "ambi_on_creature");

    [JsonIgnore] public EnumSetting _necro_mode = new EnumSetting((int)Necro_Mode.nonhuman, typeof(Necro_Mode));
    [JsonIgnore] public Necro_Mode NecroMode { get { return (Necro_Mode)_necro_mode.enumValue; } }

    [JsonIgnore] public BoolSetting male_on_necro =  new BoolSetting( true, "male_on_necro");
    [JsonIgnore] public BoolSetting female_on_necro =   new BoolSetting( false, "female_on_necro");
    [JsonIgnore] public BoolSetting ambi_on_necro =   new BoolSetting( true, "ambi_on_necro");
    [JsonIgnore] public BoolSetting creature_on_necro =  new BoolSetting( true, "creature_on_necro");

    [JsonIgnore] public EnumSetting _dismember_mode = new EnumSetting((int)Dismember_Mode.corpse_only, typeof(Dismember_Mode));
    [JsonIgnore] public EnumSetting _cannibal_mode = new EnumSetting((int)Cannibal_Mode.non_humanoid_only, typeof(Cannibal_Mode));

    [JsonIgnore] public Dismember_Mode DismemberMode { get { return (Dismember_Mode)_dismember_mode.enumValue; } }
    [JsonIgnore] public Cannibal_Mode CannibalMode { get { return (Cannibal_Mode)_cannibal_mode.enumValue; } }


    public EnumSetting _adultContent_xray = new EnumSetting((int)XRay_Mode.widget_first, typeof(XRay_Mode));
    [JsonIgnore] public XRay_Mode adultContent_xray { get { return (XRay_Mode)_adultContent_xray.enumValue; } }

}


[System.Serializable]
public class ColorSetting
{
    public byte r, g, b, a;
    public ColorSetting(byte r, byte g, byte b, byte a)
    {
        this.r = r;
        this.g = g;
        this.b = b;
        this.a = a;
    }

    public void SetColor(float r, float g, float b, float a)
    {
        this.r = Convert.ToByte((int)r);
        this.g = Convert.ToByte((int)g);
        this.b = Convert.ToByte((int)b);
        this.a = Convert.ToByte((int)a);
        initialized = false;
    }

    bool initialized = false;
    Color32 _cache = new Color32();
    [JsonIgnore] public Color32 Color { get
        {
            if (!initialized)
            {
                initialized = true;
                _cache = new Color32(r, g, b, a);
            }
            return _cache;
        }
        set
        {
            this.r = value.r;
            this.g = value.g;
            this.b = value.b;
            this.a = value.a;
            initialized = false;
        }
    }

    [JsonIgnore] public string Hex { get
        {
            return $"#{r:X2}{g:X2}{b:X2}{a:X2}";
} }
}



[System.Serializable]
public class BoolSetting
{
    public bool value;
    public string name;
    public BoolSetting(bool value, string name)
    {
        this.value = value;
        this.name = name;
    }

    public void Toggle()
    {
        this.value = !this.value;
    }
    public string DisplayName()
    {
        return name;
    }
}


public class EnumSetting
{
    public int enumValue;
    public Type enumType;
    public EnumSetting(int initialValue, Type type) 
    { 
        this.enumValue = initialValue; 
        this.enumType = type;
    }
    public bool HasPrev()
    {
        var Arr = Enum.GetValues(enumType);
        return (enumValue - 1 >= 0);
    }
    public bool HasNext()
    {
        var Arr = Enum.GetValues(enumType);
        return (enumValue + 1 < Arr.Length);
    }

    public void Prev()
    {
        var Arr = Enum.GetValues(enumType);
        this.enumValue = (enumValue - 1 >= 0 ? enumValue - 1 : Arr.Length - 1);
    }
    public void Next()
    {
        var Arr = Enum.GetValues(enumType);
        this.enumValue = (enumValue + 1 < Arr.Length ? enumValue + 1 : 0);
    }

    public string DisplayName()
    {
        var Arr = Enum.GetValues(enumType);
        return enumType.ToString()+"."+Arr.GetValue(enumValue).ToString();
    }
}

public enum InteractionGenderType
{
    none,
    male,
    female,
    ambi,
    human,
    animal,
    creature,
    corpse,
    insect
}

public enum ViewMode
{
    View_Logs,
    View_Room,
    View_Combat,
    View_Duel
    //View_Map
}

public enum Gender_Priority
{
    male_first,
    female_first
}

public enum Creature_Mode
{
    disabled,
    all_male,
    all_female,
    use_both
}

public enum Necro_Mode 
{
    disabled,
    nonhuman,
    allowall
}

public enum Sex_Presence_Mode 
{
    minimal, 
    indirect,
    all
}

public enum Gender_App_Condition
{
    female_only,
    female_or_ambi,
    dont_care,
    male_or_ambi,
    male_only
}



/*
static class UserPref_EnumMethods
{
    public static Creature_Mode Next(this Creature_Mode e)
    {
        int index = (int)e;
        if (Enum.IsDefined(typeof(Creature_Mode), index + 1)) return (Creature_Mode)Enum.ToObject(typeof(Creature_Mode), index + 1);
        else return (Creature_Mode)Enum.ToObject(typeof(Creature_Mode), 0);
    }

    public static object Next(this System.Enum e)
    {
        return null;
    }
}
*/

public enum Gender_Condition
{
    forbid,
    dont_care,
    require
}


public enum Cannibal_Mode
{
    disabled,
    non_humanoid_only,
    no_restriction
}

public enum Dismember_Mode
{
    disabled,
    corpse_only,
    dead_and_living
}

public enum Sex_Mode
{
    disabled,
    enabled,
    hardcore
}

public enum XRay_Mode
{
    disabled,
    widget_only,
    widget_first,
    internal_first,
    internal_only
}

public static class GlobalValues { 
    public static string IntroScene = "Assets/Scenes/Intro/Menu_Intro.unity";
    public static string GameScene = "Assets/Scenes/GameLoop/Menu_Game.unity";
}

public static class DataPath
{
    public static string iconAA_default = "Images/iconAA_default.txt";
    public static string icon_default = "";
    public static string portrait_default = "";
    public static string Character_Origin_Index = "/Data/Defs/" + "/PawnDefs/Character_Origin";

    
}

public static class SpriteAsset
{
    static Texture2D _transparentTexture = MakeTransparentTexture();
    static Texture2D MakeTransparentTexture()
    {
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, new Color(0, 0, 0, 0));
        tex.Apply();
        return tex;
    }
    public static Sprite transparent = Sprite.Create(_transparentTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));
}
