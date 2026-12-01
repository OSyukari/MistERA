using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using UnityEngine;


public class PortraitManager
{
    /// <summary>
    /// Portrait handlers by priority. If serializedData exists (template data, player-customized portraits, legacy saves) it is returned as-is.
    /// Otherwise lazily copied from the base character template portraitBaseIDOverride into _portraitCache, so un-customized characters don't save the full list.
    /// </summary>
    [JsonIgnore] public List<CharaPortrait> portraitPriorityList
    {
        get
        {
            if (serializedData != null) return serializedData;
            if (_portraitCache == null)
            {
                _portraitCache = new List<CharaPortrait>();
                var template = CacheTemplate;
                if (template != null && template.Portrait != null)
                {
                    foreach (var pp in template.Portrait.portraitPriorityList)
                    {
                        var copy = pp.Copy();
                        if (copy == null) continue;
                        copy.Owner = this;
                        copy.RebuildInternal();
                        _portraitCache.Add(copy);
                    }
                }
            }
            return _portraitCache;
        }
    }
    protected List<CharaPortrait> _portraitCache = null;
    [JsonProperty("portraitPriorityList")] protected List<CharaPortrait> serializedData = null;

    /// <summary>
    /// Banners are not customizable: resolved from the portraitBaseIDOverride template unless serializedBanner exists (template data, legacy saves).
    /// Null when the banner is a spine whose assets are not loaded (optional asset mod): drawn directly, there is no selection to fall back from.
    /// </summary>
    [JsonIgnore] public CharaPortrait CharaBanner
    {
        get
        {
            var banner = BannerHandler;
            if (banner is CharaPortrait_Spine spine && !spine.AssetsAvailable) return null;
            return banner;
        }
    }
    CharaPortrait BannerHandler
    {
        get
        {
            if (serializedBanner != null) return serializedBanner;
            if (!_bannerCacheInit)
            {
                _bannerCacheInit = true;
                var template = CacheTemplate;
                if (template != null && template.Portrait != null && template.Portrait.CharaBanner != null)
                {
                    _bannerCache = template.Portrait.CharaBanner.Copy();
                    if (_bannerCache != null)
                    {
                        _bannerCache.Owner = this;
                        _bannerCache.RebuildInternal();
                    }
                }
            }
            return _bannerCache;
        }
    }
    [JsonIgnore] public string CharaBannerBGColor
    {
        get
        {
            if (serializedBannerBGColor != null) return serializedBannerBGColor;
            var template = CacheTemplate;
            if (template != null && template.Portrait != null) return template.Portrait.CharaBannerBGColor;
            return "";
        }
    }
    protected CharaPortrait _bannerCache = null;
    protected bool _bannerCacheInit = false;
    [JsonProperty("CharaBanner")] protected CharaPortrait serializedBanner = null;
    [JsonProperty("CharaBannerBGColor")] protected string serializedBannerBGColor = null;

    /// <summary>
    /// Cache source - explicit portraitBaseIDOverride only, no BaseID fallback (does not depend on Owner)
    /// </summary>
    protected Character_SerializableBase CacheTemplate
    {
        get
        {
            if (string.IsNullOrEmpty(portraitBaseIDOverride)) return null;
            return scr_System_Serializer.current.MasterList.Character_Bases.GetByID(portraitBaseIDOverride);
        }
    }

    /// <summary>
    /// Switch to cache mode: wipe any serialized portrait/banner data and resolve from base character [baseID] instead
    /// </summary>
    public void InitFromTemplate(string baseID)
    {
        serializedData = null;
        serializedBanner = null;
        serializedBannerBGColor = null;
        _portraitCache = null;
        ResetGeneratedAssetHandlers();
        _bannerCache = null;
        _bannerCacheInit = false;
        colorInit = false;
        portraitBaseIDOverride = baseID;
    }

    /// <summary>
    /// Call before modifying portrait handlers - moves the cached handlers into serializedData so the modification is saved
    /// </summary>
    public void MarkCustomized()
    {
        if (serializedData != null) return;
        serializedData = portraitPriorityList;
    }

    Color _CharaBannerBG;
    bool colorInit = false;

    public void SetBGColor(UnityEngine.UI.Image image)
    {
        if (image == null) return;
        var bgColor = CharaBannerBGColor;
        if (string.IsNullOrEmpty(bgColor)) return;
        if (!colorInit)
        {
            _CharaBannerBG = UtilityEX.ColorFromHex(bgColor);
            colorInit = true;
        }
        image.color = _CharaBannerBG;
    }

    public string portraitBaseIDOverride = "";

    /// <summary>
    /// One source of generated handlers (GlobalPortraitTemplate): a character (variant) folder whose category folders hold the classified images
    /// </summary>
    public class GlobalHandlerEntry
    {
        /// <summary>
        /// The folder holding the category folders: its name (eg. "Aemeath") or a longer path ending in it (eg. "cinderella/cinderella_after",
        /// matched against the file's full path, so a same-named folder elsewhere is not picked up)
        /// </summary>
        public string path = "";
        /// <summary> added to RequireSelfContextKeys of every handler generated from this folder (eg. ["corrupted"]) </summary>
        public List<string> selfKeys = new List<string>();
        /// <summary>
        /// added to RequireTargetContextKeys of every handler generated from this folder. Target tags carry each interaction
        /// partner's portrait template ID (UtilityEX.AddPortraitTargetID), so ["Campaign1_Nikke_Cinderella_corrupted"] = a pair
        /// folder used while that character is (one of) the target(s)
        /// </summary>
        public List<string> targetKeys = new List<string>();
        /// <summary>
        /// optional second folder (same path rules) merged into this entry, one layer: per variant, this folder's images first, then the
        /// fallback's for the same variant, so a fitting fallback image beats a less specific own one. Gated by this entry's keys.
        /// eg. dress + fallback naked = dress U naked
        /// </summary>
        public string fallback = "";
    }

    /// <summary>
    /// Character template data only: global portrait template sources in priority order (all handlers of the first entry, then the next...).
    /// Instances read it from their portrait template and never store it.
    /// </summary>
    [JsonIgnore] public List<GlobalHandlerEntry> useGlobalHandler = null;

    /// <summary>
    /// Read-only JSON hook for useGlobalHandler: no getter, so it is never written (never in save files). Values that are not an array
    /// (eg. the legacy string an old save stored on an instance) are ignored; instances never use their own value anyway (GlobalHandlerEntries)
    /// </summary>
    [JsonProperty("useGlobalHandler")] protected Newtonsoft.Json.Linq.JToken UseGlobalHandlerJson
    {
        set { useGlobalHandler = value is Newtonsoft.Json.Linq.JArray a ? a.ToObject<List<GlobalHandlerEntry>>() : null; }
    }

    /// <summary>
    /// Character template data only, never saved: every useGlobalHandler path resolved to no image (set for future assets), so its
    /// handlers are not kept (scr_System_CentralControl.GetGlobalPortraitHandlers). Cleared when an image is added (OnGlobalPortraitImageAdded).
    /// </summary>
    [JsonIgnore, System.NonSerialized] public bool globalHandlerNoAssets = false;

    static readonly List<GlobalHandlerEntry> _noGlobalHandler = new List<GlobalHandlerEntry>();

    /// <summary>
    /// Template (no Owner): its own useGlobalHandler. Instance: always its portrait template's (portraitBaseIDOverride, else Owner's BaseID)
    /// </summary>
    [JsonIgnore] public List<GlobalHandlerEntry> GlobalHandlerEntries
    {
        get
        {
            if (Owner == null) return useGlobalHandler ?? _noGlobalHandler;
            var bases = scr_System_Serializer.current?.MasterList?.Character_Bases;
            if (bases == null) return _noGlobalHandler;
            Character_SerializableBase template = null;
            if (!string.IsNullOrEmpty(portraitBaseIDOverride)) template = bases.GetByID(portraitBaseIDOverride);
            if (template == null && Owner != null) template = bases.GetByID(Owner.BaseID);
            if (template == null || template.Portrait == null || template.Portrait.useGlobalHandler == null) return _noGlobalHandler;
            return template.Portrait.useGlobalHandler;
        }
    }

    /// <summary>
    /// Handlers generated from the global portrait template, matched before portraitPriorityList. Never saved:
    /// not part of serializedData / _portraitCache, so MarkCustomized and Prepend only ever see the original handlers.
    /// </summary>
    [JsonIgnore] public List<CharaPortrait> GeneratedHandlers
    {
        get
        {
            return scr_System_CentralControl.current.GetGlobalPortraitHandlers(PortraitTemplateID);
        }
    }

    [JsonIgnore] public string PortraitTemplateID => string.IsNullOrEmpty(portraitBaseIDOverride) ? Owner?.BaseID : portraitBaseIDOverride;

    /// <summary>Shared generated assets for this portrait template, independent of useGlobalHandler.</summary>
    [JsonIgnore] public List<CharaPortrait> GeneratedAssetHandlers
    {
        get
        {
            RefreshGeneratedAssetVersion();
            return scr_System_CentralControl.current.GetGlobalPortraitHandlers(PortraitTemplateID, true);
        }
    }
    protected int _generatedAssetVersion = 0;
    protected string _generatedAssetTemplateID = null;

    void RefreshGeneratedAssetVersion()
    {
        var templateID = PortraitTemplateID;
        var version = GlobalPortraitTemplate.Revision;
        if (_generatedAssetVersion == version && string.Equals(_generatedAssetTemplateID, templateID, StringComparison.OrdinalIgnoreCase)) return;
        InvalidateGeneratedAssetCache();
        _generatedAssetTemplateID = templateID;
        _generatedAssetVersion = version;
    }

    /// <summary>New assets invalidate both selection and its activity context; the next draw collects fresh paired tags.</summary>
    public void InvalidateGeneratedAssetCache()
    {
        ResetGeneratedAssetHandlers();
        // Message-driven tags can reference shared lists; replace rather than clearing them in place.
        tags_active = new List<string>();
        tags_active_target = new List<string>();
    }

    void ResetGeneratedAssetHandlers()
    {
        _generatedAssetVersion = 0;
        _generatedAssetTemplateID = null;
        _cache_NeutralPortrait = null;
        _cache_CombatPortrait = null;
        _cache_ActivityPortrait = null;
    }

    /// <summary>
    /// The original handler a draw without context keys picks: first enabled one with no Require*ContextKeys, else the last (GetValidPortrait's fallback)
    /// </summary>
    [JsonIgnore] public CharaPortrait NeutralHandler
    {
        get
        {
            var list = portraitPriorityList;
            if (list.Count < 1) return null;
            foreach (var i in list)
            {
                if (i == null || !i.isValid()) continue;
                if (i.RequireSelfContextKeys.Count > 0 || i.RequireTargetContextKeys.Count > 0) continue;
                return i;
            }
            return list[list.Count - 1];
        }
    }

    /// <summary>
    /// Any handler to draw at all - false is GetValidPortraitInner's Transparent fallback. The logs panel only holds a
    /// player image (scr_panel_logs.holdingPlayerImage) when there is one.
    /// </summary>
    [JsonIgnore] public bool HasAnyPortrait
    {
        get { return portraitPriorityList.Count > 0 || GeneratedHandlers.Count > 0 || GeneratedAssetHandlers.Count > 0; }
    }

    /// <summary> self context key every sex handler requires (portrait_global.roleBlocks, character sex handlers) </summary>
    public const string SexContextKey = "sex";

    /// <summary> a sex handler requires the sex self context key </summary>
    public static bool IsSexHandler(CharaPortrait handler)
    {
        return handler != null && handler.RequireSelfContextKeys != null && handler.RequireSelfContextKeys.Contains(SexContextKey);
    }

    static readonly List<string> _noTags = new List<string>();

    /// <summary>
    /// The handler a draw with these tags would pick (same selection, any box orientation - the log box is not known
    /// at log time). Nothing is drawn or cached.
    /// </summary>
    public CharaPortrait PeekHandler(List<string> selfTags, List<string> targetTags)
    {
        GetValidPortraitInner(selfTags ?? _noTags, targetTags ?? _noTags, out var handler, out _, out _, null, true);
        return handler;
    }

    /// <summary>
    /// Sex job log lines (AC / DC): c's image is shown only when a sex handler returns it for these tags, else the line
    /// carries no image of c. Fallback handlers (no matching sex image) count as not sex.
    /// </summary>
    public static bool HasSexImage(Character_Trainable c, List<string> selfTags, List<string> targetTags)
    {
        if (c == null || c.PortraitManager == null) return false;
        return IsSexHandler(c.PortraitManager.PeekHandler(selfTags, targetTags));
    }

    static string IconPathOf(CharaPortrait p)
    {
        switch (p)
        {
            case CharaPortrait_Image i: return i.icon_path;
            case CharaPortrait_Spine s: return s.icon_path;
            case CharaPortrait_LandscapeImage l: return l.icon_path;
            case CharaPortrait_ImageSprite sp: return sp.icon_path;
            default: return "";
        }
    }

    /// <summary>
    /// Matching order: configured global handlers, generated-asset handlers, then original handlers
    /// </summary>
    [JsonIgnore] public IEnumerable<CharaPortrait> ActivePortraits
    {
        get
        {
            foreach (var i in GeneratedHandlers) yield return i;
            foreach (var i in GeneratedAssetHandlers) yield return i;
            foreach (var i in portraitPriorityList) yield return i;
        }
    }

    public PortraitManager()
    {
        //Debug.Log("PortraitManager instantiate on null call");
    }
    public PortraitManager(Character_Trainable c)
    {
        this._owner = c;
    }
    protected Character_Trainable _owner = null;
    [JsonIgnore] public Character_Trainable Owner { get { return _owner; } }


    /// <summary>
    /// Rebuilds serialized handlers. Cached (template) handlers are dropped and lazily rebuilt on next access.
    /// </summary>
    public void RebuildInternal(Character_Trainable c)
    {
        _owner = c;
        ResetGeneratedAssetHandlers();
        if (serializedData != null)
        {
            foreach (var i in serializedData)
            {
                i.RebuildInternal();
                i.Owner = this;
            }
        }
        else _portraitCache = null;

        if (serializedBanner != null) serializedBanner.Owner = this;
        else
        {
            _bannerCache = null;
            _bannerCacheInit = false;
        }
    }
    public IEnumerator CacheInternal(Character_Trainable c)
    {
        _owner = c;
        // Generated image handlers have no preload work themselves, but building them is expensive (~250ms per useGlobalHandler entry,
        // cached for the session): build this template's global/generated handler lists now so the first draw doesn't pay it.
        scr_System_CentralControl.current?.GetGlobalPortraitHandlers(PortraitTemplateID);
        foreach (var i in portraitPriorityList)
        {
            i.Owner = this;
            var cache = i.CacheInternal();
            if (cache != null) yield return cache;
        }

        if (this.CharaBanner != null)
        {
            var cache = this.CharaBanner.CacheInternal();
            if (cache != null) yield return cache;
        }
    }

    public bool CanResetPortrait(out string tooltip)
    {
        var baseTemplate = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(this.Owner.BaseID);
        if (baseTemplate == null)
        {
            tooltip = $"cannot find Base Character with baseID {Owner.BaseID}";
            return false;
        }
        else if (baseTemplate.Portrait == null || baseTemplate.Portrait.portraitPriorityList.Count < 1)
        {
            tooltip = $"Base Character {Owner.BaseID} does not have Portrait manager";
            return false;
        }
        else
        {
            tooltip = $"found character template {baseTemplate.baseID}";
            return true;
        }
    }

    /// <summary>
    /// Call when destory
    /// </summary>
    public void ClearInternal()
    {
        // backing fields only - do not populate the cache just to destroy it
        var list = serializedData ?? _portraitCache;
        if (list != null) foreach (var i in list) i.Destroy();
        ResetGeneratedAssetHandlers();
    }

    [JsonIgnore]
    public Character_SerializableBase portraitTemplate
    {
        get
        {
            Character_SerializableBase returnvalue = null;
            if (this.portraitBaseIDOverride != "")
            {
                returnvalue = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(portraitBaseIDOverride);
                if (returnvalue != null) return returnvalue;
            }
            returnvalue = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(this.Owner.BaseID);
            return returnvalue;
        }
    }

    public void SetTemplate(Character_SerializableBase template)
    {
        if (template == null) this.portraitBaseIDOverride = "";
        else
        {
            this.portraitBaseIDOverride = template.baseID;
        }
        ResetPortraits();
    }

    /// <summary>
    /// Full reset of everything internal
    /// </summary>
    public void ResetPortraits()
    {

        ClearInternal();
        ClearHandlerCache();
        var baseTemplate = portraitTemplate;

        // back to cache mode: handlers are resolved from the template on next access, nothing saved until customized
        InitFromTemplate(baseTemplate != null ? baseTemplate.baseID : "");

       // Debug.Log($"Portrait reset, preReset count {i} target template count {baseTemplate.Portrait.portraitPriorityList.Count} final count {this.portraitPriorityList.Count}");
        RebuildInternal(this.Owner);

    }

    IEnumerator DrawHandlerIcon(CharaPortrait handler, scr_CharIconBox box, string path)
    {
        yield return (handler.isGenerated ? NeutralHandler ?? handler : handler).DrawIcon(box, path);
    }

    public void Prepend(CharaPortrait cm)
    {
        MarkCustomized();
        this.portraitPriorityList.Insert(0,cm);
        cm.Owner = this;
        ResetGeneratedAssetHandlers();

        //Debug.Log("new portrait, owner ["+Owner.FirstName+"] cmOwner["+cm.Owner.Owner.FirstName+"] isImage[" + (cm is PortraitManager.CharaPortrait_Image) + "] listCount["+portraitPriorityList.Count+"] variantsCount [" + cm.Variants.Count + "] isvalid[" + (cm.isValid()) + "] portraitPath[" + (cm as PortraitManager.CharaPortrait_Image).PortraitPath + "]");
    }

    protected CharaPortrait_Image _transparent = null;
    protected CharaPortrait_Image Transparent
    {
        get
        {
            if (_transparent == null) _transparent = new CharaPortrait_Image("", "");
            return _transparent;    
        }
    }
    List<string> newstr = new List<string>();
    protected void GetValidPortrait(List<string> keywords, List<string> keywords_target, out CharaPortrait handler, out string portrait, out string icon, scr_CharPortraitBox box = null)
    {
        // TEMP debug: handler selection timing
        float tempStart = Time.realtimeSinceStartup;
        GetValidPortraitInner(keywords, keywords_target, out handler, out portrait, out icon, box);
        if (scr_System_CentralControl.current.LogPrefs.DLog_Portrait_Spine) Debug.Log($"[SpineTEMP] GetValidPortrait owner [{Owner?.CallName}] took {(Time.realtimeSinceStartup - tempStart) * 1000f:F1}ms handler [{handler?.GetType().Name}] #{handler?.GetHashCode()} frame {Time.frameCount}");
    }

    /// <param name="anyBox">PeekHandler: no box filter, images of any orientation count</param>
    protected void GetValidPortraitInner(List<string> keywords, List<string> keywords_target, out CharaPortrait handler, out string portrait, out string icon, scr_CharPortraitBox box = null, bool anyBox = false)
    {
        keywords = GlobalPortraitTemplate.WithStateKeys(keywords);
        handler = null;
        portrait = "";
        icon = "";
        if (portraitPriorityList.Count < 1 && GeneratedHandlers.Count < 1 && GeneratedAssetHandlers.Count < 1)
        {
            handler = Transparent;
        }
        else
        {
            object stoppedSet = null;
            foreach (var i in ActivePortraits)
            {
                if (stoppedSet != null && i.globalSet == stoppedSet) continue;
                if (!i.isValid()) continue;
                if (!anyBox && !i.isValidForBox(box)) continue;
                if ((keywords == null || keywords.Count < 1) && i.RequireSelfContextKeys.Count > 0) continue;
                if ((keywords_target == null || keywords_target.Count < 1) && i.RequireTargetContextKeys.Count > 0) continue;
                if (i.charaReq != null)
                {
                    newstr.Clear();
                    if (Owner == null || Owner.RefID == -1 || Owner.Stats == null)
                    {
                        Debug.Log($"portrait validation fail [{Owner == null} {(Owner == null || Owner.RefID == -1)} {(Owner == null || Owner.RefID == -1 || Owner.Stats == null)}]");
                        continue;
                    }
                    else if (!CharaReqUtility.Validate(i.charaReq, ref newstr, Owner, out bool hardlock))
                    {
                        //Debug.Log($"portrait validation fail [{String.Join("|", newstr)}]");
                        continue;
                    }
                }
                if (!Utility.ListContainsStrict(keywords, i.RequireSelfContextKeys))
                {
                    //Debug.Log($"portrait prioriry missing [{String.Join(" ",i.RequireContextKeys)}] from [{String.Join(" ", keywords)}]");
                    continue;
                }
                if (!Utility.ListContainsStrict(keywords_target, i.RequireTargetContextKeys))
                {
                    //Debug.Log($"portrait prioriry missing [{String.Join(" ",i.RequireContextKeys)}] from [{String.Join(" ", keywords)}]");
                    continue;
                }
                if (i is CharaPortrait_Image image)
                {
                    portrait = image.PortraitPath(keywords, box, i.isGenerated ? Owner : image.Owner?.Owner, anyBox, out bool stopped);
                    // stopRecursion: no further fallback in this global handler set (the next set, then the original handlers)
                    if (stopped && i.globalSet != null) { stoppedSet = i.globalSet; continue; }
                }
                else portrait = i.PortraitPath(keywords, box);
                icon = i.isGenerated ? IconPathOf(NeutralHandler) : i.IconPath(keywords);
                if (string.IsNullOrEmpty(icon)) icon = portrait;

                if (portrait == "" || icon == "") continue;

                handler = i;
                break;
            }
            if (handler == null)
            {   // fallback: the last valid original handler (generated handlers are never the fallback)
                for (int n = portraitPriorityList.Count - 1; n >= 0; n--)
                {
                    if (portraitPriorityList[n] == null || !portraitPriorityList[n].isValid()) continue;
                    handler = portraitPriorityList[n];
                    portrait = handler.PortraitPath(keywords, box);
                    icon = handler.IconPath(keywords) != "" ? handler.IconPath(keywords) : portrait;
                    break;
                }
            }
            if (handler == null)
            {
                handler = Transparent;
                portrait = "";
                icon = "";
            }
        }
    }


    protected void GetValidPortraitWithHandler(List<string> keywords, List<string> target, in CharaPortrait handler, out string portrait, out string icon, scr_CharPortraitBox box = null)
    {
        keywords = GlobalPortraitTemplate.WithStateKeys(keywords);
        if (handler == null || handler == Transparent || !handler.isValid() || !handler.isValidForBox(box) 
            || (keywords.Count < 1 && handler.RequireSelfContextKeys.Count > 0)
            || !Utility.ListContainsStrict(keywords, handler.RequireSelfContextKeys)
            || (target.Count < 1 && handler.RequireTargetContextKeys.Count > 0)
            || !Utility.ListContainsStrict(target, handler.RequireTargetContextKeys))
        {
            portrait = "";
            icon = "";
            return;
        }

        portrait = handler is CharaPortrait_Image image && handler.isGenerated ? image.PortraitPath(keywords, box, Owner) : handler.PortraitPath(keywords, box);
        icon = handler.isGenerated ? IconPathOf(NeutralHandler) : handler.IconPath(keywords);
        if (string.IsNullOrEmpty(icon)) icon = portrait;
    }

    public void ClearHandlerCache()
    {
        _cache_NeutralPortrait = null;
        _cache_CombatPortrait = null;
        _cache_ActivityPortrait = null;
        //tags_active.Clear();
        if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits && Owner != null && Owner.CurrentRoom == scr_System_CampaignManager.current.CurrentRoom) Debug.Log($"ClearHandlerCache on {Owner.FirstName}");
    }


    [JsonIgnore] public CharaPortrait _cache_NeutralPortrait = null;
    protected string _cache_NeutralPortrait_path = "";
    protected string _cache_NeutralPortrait_icon = "";

    public void DrawBanner(scr_CharPortraitBox box)
    {
        if (this.CharaBanner != null)
        {
            box.Draw(this.CharaBanner.DrawPortrait(box, this.CharaBanner.PortraitPath(new List<string>(), box)));
        }
        else
        {

        }
    }
    protected void DrawNeutralPortrait(scr_CharPortraitBox box)
    {
        RefreshGeneratedAssetVersion();
        CharaPortrait handler;
        string path;

        if (_cache_ActivityPortrait != null)
        {
            handler = _cache_ActivityPortrait;
            path = _cache_ActivityPortrait_path;
        }
        else
        {
            if (_cache_NeutralPortrait == null)
            {
                tags_neutral = GetOwnerActionTagsByPriority();
                tags_neutral_target = GetOwnerActionTargetTagsByPriority();
                GetValidPortrait(tags_neutral, tags_neutral_target, out _cache_NeutralPortrait, out _cache_NeutralPortrait_path, out _cache_NeutralPortrait_icon);
                if (Owner == null && _cache_NeutralPortrait_path == "") PickTemplateRandomPortrait();

            }
            handler = _cache_NeutralPortrait;
            path = _cache_NeutralPortrait_path;

            if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"{Owner?.CallName} DrawNeutralPortrait Tags [{String.Join(" ", tags_neutral)}] with path {_cache_NeutralPortrait_path}, is same? {box.currentHandler == _cache_NeutralPortrait}");
        }

        if (box.currentHandler != handler || box.currentPortrait != path)
        {
            box.currentHandler = handler;
           // box.currentPortrait = path;
            scr_System_CampaignManager.current.CurrentTargetEXPortrait = box.currentHandler;
            box.Draw(handler.DrawPortrait(box, path));
        }
        else if (path != "" && !(handler is CharaPortrait_Spine) && !box.IsShowingWebp(path) && !scr_System_CentralControl.current.GetSprite(path, out _))
        {
            // same portrait as before, but its cached sprite lapsed while still on screen - reload it
            // (spine handlers and playing animated webp don't route their main portrait through the sprite cache, so they're excluded)
            box.Draw(handler.DrawPortrait(box, path));
        }
    }

    /// <summary>
    /// Template (no Owner) neutral draw found no image: template handlers are never rebuilt, so the last handler's
    /// random_portrait_folder is unresolved. Only the last handler is used: pick one image from its folder (no full rebuild)
    /// as the cached neutral portrait. The handler's own random_portrait_path is left untouched, Copy() hands it to characters.
    /// </summary>
    void PickTemplateRandomPortrait()
    {
        var list = portraitPriorityList;
        if (list.Count < 1) return;
        var image = list[list.Count - 1] as CharaPortrait_Image;
        if (image == null || !image.isValid() || image.random_portrait_folder == "") return;
        var paths = scr_System_Serializer.current.GetAllImageFilesInFolder(image.random_portrait_folder);
        if (paths.Count < 1) return;
        _cache_NeutralPortrait = image;
        _cache_NeutralPortrait_path = Utility.GetRandomElement(paths);
        _cache_NeutralPortrait_icon = image.icon_path != "" ? image.icon_path : _cache_NeutralPortrait_path;
    }

    public void CollectAllTags(List<string> s, List<string> s2)
    {
        foreach(var portrait in this.ActivePortraits)
        {
            s.AddRange(portrait.RequireSelfContextKeys);
            s2.AddRange(portrait.RequireTargetContextKeys);
            foreach(var variant in portrait.Variants)
            {
                s.AddRange(variant.tagsMatch);
                // s2.AddRange(variant.tagsMatch);
            }
            if (portrait is CharaPortrait_ImageSprite spriteHandler && spriteHandler.layers != null)
            {
                foreach (var layer in spriteHandler.layers)
                {
                    if (layer == null) continue;
                    if (layer.tagsMatch != null) s.AddRange(layer.tagsMatch);
                    if (layer.variants == null) continue;
                    foreach (var v in layer.variants)
                    {
                        if (v != null && v.tagsMatch != null) s.AddRange(v.tagsMatch);
                    }
                }
            }
        }
        Utility.DistinctInPlace(s);
        Utility.DistinctInPlace(s2);
    }


    [JsonIgnore] public CharaPortrait _cache_CombatPortrait = null;
    protected string _cache_CombatPortrait_path = "";
    protected string _cache_CombatPortrait_icon = "";
    public void DrawCombatPortrait(I_StatsManager stats, scr_CharPortraitBox box, bool forceRefresh = false)
    {
        RefreshGeneratedAssetVersion();
        if (_cache_CombatPortrait == null || forceRefresh)
        {
            GetValidPortrait(new List<string>() { "combat" }, null, out _cache_CombatPortrait, out _cache_CombatPortrait_path, out _cache_CombatPortrait_icon, box);
            tags_combat = new List<string>() { "combat" };
        }
        if (box.currentHandler != _cache_CombatPortrait || box.currentPortrait != _cache_CombatPortrait_path)
        {
            box.currentHandler = _cache_CombatPortrait;
            //box.currentPortrait = _cache_CombatPortrait_path;
            box.Draw( _cache_CombatPortrait.DrawPortrait(box, _cache_CombatPortrait_path));
        }
        else if (_cache_CombatPortrait_path != "" && !(_cache_CombatPortrait is CharaPortrait_Spine) && !box.IsShowingWebp(_cache_CombatPortrait_path) && !scr_System_CentralControl.current.GetSprite(_cache_CombatPortrait_path, out _))
        {
            // same portrait as before, but its cached sprite lapsed while still on screen - reload it
            // (spine handlers and playing animated webp don't route their main portrait through the sprite cache, so they're excluded)
            box.Draw(_cache_CombatPortrait.DrawPortrait(box, _cache_CombatPortrait_path));
        }
    }
    public void DrawCombatIcon(I_StatsManager stats, scr_CharIconBox box, bool forceRefresh = false)
    {
        RefreshGeneratedAssetVersion();
        if (_cache_CombatPortrait == null || forceRefresh)
        {
            GetValidPortrait(new List<string>() { "combat" }, null, out _cache_CombatPortrait, out _cache_CombatPortrait_path, out _cache_CombatPortrait_icon);
            tags_combat = new List<string>() { "combat" };
        }
        if (box.currentHandler != _cache_CombatPortrait || box.currentIcon != _cache_CombatPortrait_icon)
        {
            box.currentHandler = _cache_CombatPortrait;
            box.currentIcon = _cache_CombatPortrait_icon;
            box.Draw(DrawHandlerIcon(_cache_CombatPortrait, box, _cache_CombatPortrait_icon));
        }
        else if (_cache_CombatPortrait_icon != "" && !scr_System_CentralControl.current.GetSprite(_cache_CombatPortrait_icon, out _))
        {
            // same icon as before, but its cached sprite lapsed while still on screen - reload it
            box.Draw(DrawHandlerIcon(_cache_CombatPortrait, box, _cache_CombatPortrait_icon));
        }
    }
    protected CharaPortrait _cache_ActivityPortrait = null;
    protected string _cache_ActivityPortrait_path = "";
    protected string _cache_ActivityPortrait_icon = "";
    /// <summary>
    /// Draws the "current activity" portrait shown in the CurrentTarget box. Tag source depends on the call path:
    /// <br/>- handler != null (a dialogue/message line just fired, eg. from Log_TrySetChara): forces a refresh and adopts
    ///   that message's own SelfPortraitTag/TargetPortraitTag as the new tags_active/tags_active_target pair.
    /// <br/>- handler == null and forceRefresh (portrait click): collect fresh paired tags from the current activity.
    /// <br/>- handler == null, no forced refresh, and tags_active is already populated (left over from a previous handler-driven call, or a
    ///   previous fresh collect below): reuse tags_active/tags_active_target as-is. Does NOT re-collect and does NOT
    ///   wipe the paired target tags - they must survive together, since they describe the same moment.
    /// <br/>- handler == null and tags_active is empty (nothing cached yet, eg. first draw or cache was cleared):
    ///   collect fresh from Owner's currently active job/interaction - self tags via GetOwnerActionTagsByPriority,
    ///   partner tags via GetOwnerActionTargetTagsByPriority.
    /// <br/>Note: tags_active/tags_active_target and the _cache_ActivityPortrait* fields are shared with drawActivityIcon
    /// (same Owner, same "current activity"), so either code path can populate or invalidate them for the other.
    /// </summary>
    protected void DrawActivityPortrait(scr_CharPortraitBox box, I_hasPortrait handler = null, bool forceRefresh = false, bool lowPriority = false)
    {
        RefreshGeneratedAssetVersion();
        //Debug.Log($"{Owner.CallName} DrawActivityPortrait");
        forceRefresh = forceRefresh || handler != null;
        if (_cache_ActivityPortrait == null || forceRefresh)
        {
            if (box != null) box.spriteClickVariant = 0;
            if (handler != null)
            {
                tags_active = handler.SelfPortraitTag;
                tags_active_target = handler.TargetPortraitTag;
            }
            else if (forceRefresh || tags_active.Count < 1)
            {
                tags_active = GetOwnerActionTagsByPriority();
                tags_active_target = GetOwnerActionTargetTagsByPriority();
            }
            // else: reuse the already-cached tags_active/tags_active_target pair as-is

            GetValidPortrait(tags_active, tags_active_target, out _cache_ActivityPortrait, out _cache_ActivityPortrait_path, out _cache_ActivityPortrait_icon, box);
        }
        if (box.currentHandler != _cache_ActivityPortrait || box.currentPortrait != _cache_ActivityPortrait_path)
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"{Owner?.CallName} DrawActivityPortrait Tags [{String.Join(" ", tags_active)}] with path {_cache_ActivityPortrait_path}, is same? {box.currentHandler == _cache_ActivityPortrait}");
            box.currentHandler = _cache_ActivityPortrait;
            //box.currentPortrait = _cache_ActivityPortrait_path;
            box.Draw(_cache_ActivityPortrait.DrawPortrait(box, _cache_ActivityPortrait_path, lowPriority));
            return;
        }
        else if (box.currentHandler != null && tags_active != null) 
        {
            GetValidPortraitWithHandler(tags_active, tags_active_target, in _cache_ActivityPortrait, out var ppath, out var ipath, box);
            if (ppath != "" && ppath != _cache_ActivityPortrait_path)
            {
                _cache_ActivityPortrait_path = ppath;
                box.Draw(_cache_ActivityPortrait.DrawPortrait(box, _cache_ActivityPortrait_path, lowPriority));
            }
            else if (_cache_ActivityPortrait_path != "" && !(_cache_ActivityPortrait is CharaPortrait_Spine) && !box.IsShowingWebp(_cache_ActivityPortrait_path) && !scr_System_CentralControl.current.GetSprite(_cache_ActivityPortrait_path, out _))
            {
                // same portrait as before, but its cached sprite lapsed while still on screen - reload it
                // (spine handlers and playing animated webp don't route their main portrait through the sprite cache, so they're excluded)
                box.Draw(_cache_ActivityPortrait.DrawPortrait(box, _cache_ActivityPortrait_path, lowPriority));
            }
            else
            {
                if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"{Owner?.CallName} DrawActivityPortrait ABORT 2: selection unchanged, handler [{_cache_ActivityPortrait?.GetType().Name}], path [{_cache_ActivityPortrait_path}], self tags [{String.Join(" ", tags_active)}], target tags [{String.Join(" ", tags_active_target)}]");

            }
        }
        else
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"{Owner?.CallName} DrawActivityPortrait ABORT 1 due to cannot find distinct portrait for Tags [{String.Join(" ", tags_active)}]");
        }

    }

    public List<string> GetOwnerActionTagsByPriority()
    {
        var result = new List<string>();
        if (Owner == null) return result;

        UtilityEX.GetActorTag(ref result, Owner);
        // portrait-only bare part keys (naked_torso, naked_lower)
        if (Owner.Body != null) result.AddRange(Owner.Body.ExposedPortraitKeys);
        var packages = new List<ActionPackage>();
        if (Owner.InteractionJob != null && Owner.InteractionJob.isActive)
        {
            Owner.InteractionJob.GetActorAPTags(Owner.RefID, result, packages);
            //if (result.Count > 0) return result;
        }
        if (Owner.CurrentJob != null)
        {
            var tag = Owner.CurrentJob.JobTypeTag(Owner);
            if (tag != null) result.AddRange(tag);
            Owner.CurrentJob.GetActorAPTags(Owner.RefID, result, packages);
        }
        // portrait role (global portrait role blocks require doer/receiver): receiver in any EP wins, solo acts have no role
        // + COM portrait-only pose keywords of the EPs Owner acts in
        bool isReceiver = false, isDoer = false;
        foreach (var ap in packages)
        {
            foreach (var ep in ap.ListEP)
            {
                if (ep.Doer != Owner && ep.Receiver != Owner) continue;
                string role = "";
                if (ep.Receiver == Owner && ep.Doer != Owner) { isReceiver = true; role = "receiver"; }
                else if (ep.Doer == Owner && ep.Receiver != null && ep.Receiver != Owner) { isDoer = true; role = "doer"; }
                if (ep.targetCOM != null) ep.targetCOM.AddPortraitTags(result, role);
            }
        }
        if (isReceiver) result.Add("receiver");
        else if (isDoer) result.Add("doer");
        UtilityEX.AddPortraitDisplayTags(result);
        result = result.Distinct().ToList();
        return result;
    }

    /// <summary>
    /// Same as GetOwnerActionTagsByPriority, but for Owner's current interaction partner(s) instead of Owner itself.
    /// Feeds the targetTags side of portrait matching for the active-job (non-dialogue) draw path.
    /// </summary>
    public List<string> GetOwnerActionTargetTagsByPriority()
    {
        var result = new List<string>();
        if (Owner == null) return result;
        var packages = new List<ActionPackage>();
        if (Owner.InteractionJob != null && Owner.InteractionJob.isActive)
        {
            Owner.InteractionJob.GetActorAPTargetTags(Owner.RefID, result, packages);
        }
        if (Owner.CurrentJob != null)
        {
            Owner.CurrentJob.GetActorAPTargetTags(Owner.RefID, result, packages);
        }
        // Category requirements describe the partner, not just the partner's action in an EP.
        var partners = new HashSet<Character_Trainable>();
        foreach (var ap in packages.Distinct())
        {
            if (ap?.ListEP == null) continue;
            foreach (var ep in ap.ListEP)
            {
                if (ep == null) continue;
                var partner = ep.Doer == Owner ? ep.Receiver : ep.Receiver == Owner ? ep.Doer : null;
                if (partner != null && partner != Owner && partners.Add(partner))
                {
                    UtilityEX.GetActorTag(ref result, partner);
                    UtilityEX.AddPortraitTargetID(result, partner);
                }
            }
        }
        result = result.Distinct().ToList();
        return result;
    }

    [JsonIgnore] public List<string> tags_neutral = new List<string>(), tags_neutral_target = new List<string>(), tags_active = new List<string>(), tags_active_target = new List<string>(), tags_combat = new List<string>(), tags_combat_target = new List<string>();
    /// <summary>
    /// Draws the character icon (world map / room list, no dialogue involvement - there is no "handler" input here).
    /// Unlike DrawActivityPortrait, this always collects fresh self/target tags from Owner's currently active job
    /// whenever _cache_ActivityPortrait is null - it never reuses a stale tags_active from a previous call, since an
    /// icon box has no message-driven tags to prefer over the live job state. Note _cache_ActivityPortrait and
    /// tags_active/tags_active_target are shared with DrawActivityPortrait: whichever draw call runs first after a
    /// cache invalidation repopulates these fields for both.
    /// </summary>
    protected void drawActivityIcon(scr_CharIconBox box)
    {
        RefreshGeneratedAssetVersion();
        //Debug.Log($"{Owner.CallName} drawActivityIcon");
        if (_cache_ActivityPortrait == null)
        {
            var tags = GetOwnerActionTagsByPriority();
            var targetTags = GetOwnerActionTargetTagsByPriority();
            GetValidPortrait(tags, targetTags, out _cache_ActivityPortrait, out _cache_ActivityPortrait_path, out _cache_ActivityPortrait_icon);
            tags_active = tags;
            tags_active_target = targetTags;
        }
        if (box.currentHandler != _cache_ActivityPortrait || box.currentIcon != _cache_ActivityPortrait_icon)
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"{Owner?.CallName} drawActivityIcon Tags [{String.Join(" ", tags_active)}] with path {_cache_ActivityPortrait_icon}");
            box.currentHandler = _cache_ActivityPortrait;
            box.currentIcon = _cache_ActivityPortrait_icon;
            box.Draw(DrawHandlerIcon(_cache_ActivityPortrait, box, _cache_ActivityPortrait_icon));
        }
        else if (_cache_ActivityPortrait_icon != "" && !scr_System_CentralControl.current.GetSprite(_cache_ActivityPortrait_icon, out _))
        {
            // same icon as before, but its cached sprite lapsed while still on screen - reload it
            box.Draw(DrawHandlerIcon(_cache_ActivityPortrait, box, _cache_ActivityPortrait_icon));
        }

    }
    public void ActivityClick(scr_CharPortraitBox box = null)
    {
        if (box != null && box.currentlyRunning == null)
        {
            Debug.Log("clicked!");
            if (box.currentHandler is CharaPortrait_ImageSprite spriteHandler && _cache_ActivityPortrait == spriteHandler && tags_active != null)
            {
                int variantCount = Mathf.Max(2, spriteHandler.click_variant_count);
                box.spriteClickVariant = (box.spriteClickVariant + 1) % variantCount;
                GetValidPortraitWithHandler(tags_active, tags_active_target, in _cache_ActivityPortrait, out var ppath, out _, box);
                if (!string.IsNullOrEmpty(ppath) && ppath != _cache_ActivityPortrait_path)
                {
                    _cache_ActivityPortrait_path = ppath;
                    box.Draw(_cache_ActivityPortrait.DrawPortrait(box, _cache_ActivityPortrait_path, true));
                    return;
                }
                if (!string.IsNullOrEmpty(ppath) && variantCount > 2) return;
            }
            DrawActivityPortrait(box, null, true, true);
           // _cache_ActivityPortrait.Click();
        }
    }

    public void DrawPortrait(scr_CharPortraitBox box, I_hasPortrait handler = null)
    {
        if (box.isCurrentTargetEXBox) DrawNeutralPortrait(box);
        else if (box.isCurrentTargetEXBox || box.isCurrentTargetBox) DrawActivityPortrait(box, handler);
        else
        {
            DrawNeutralPortrait(box);
        }
    }
    public void DrawIcon(scr_CharIconBox box)
    {
        drawActivityIcon(box);
    }

    public class PortraitVariant
    {
        public List<PortraitValidators> Conditions = new List<PortraitValidators>();
        public List<string> PortraitVariantData = new List<string>();
        public string IconVariantData = "";
        public bool Enable = true;
        public List<string> tagsMatch = new List<string>();
        public List<string> tagsExclude = new List<string>();
        public CharaReq charaReq = null;
        /// <summary> global portrait template only: position in its template handler, aligns the same variant of two folders (GlobalPortraitTemplate.GetMergedHandlers) </summary>
        [JsonIgnore] public int templateIndex = -1;
        /// <summary> global portrait template only: the portrait_global.SexPortraitVariantConfig entry id this variant was built from (label, no effect) </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string templateId = null;
        /// <summary> global portrait template only: the entry's asset prefixes as written (assetPrefix + assetPrefix_perform), for the editor report </summary>
        [JsonIgnore] public List<string> templateSources = null;
        /// <summary>
        /// global portrait template only (SexPortraitVariantConfig row stopRecursion): matched with no image = the handler returns none and
        /// the rest of its global handler set is skipped (CharaPortrait_Image.PortraitPath stopped, GetValidPortraitInner). Kept by PruneEmpty.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool stopRecursion = false;

        /// <summary>
        /// Image handlers only (Image / LandscapeImage): PortraitVariantData resolved into image paths.
        /// Each entry is resolved in order: an existing image address (kept as is), else a folder (every image under it),
        /// else a regex fully matched against image addresses. Image paths that do not exist are dropped.
        /// Variants are shared by reference between copied handlers: the result depends only on this variant's data,
        /// so it is identical for every sharer, and a rebuild swaps in a new list instead of editing the old one in place.
        /// Read only - do not modify the returned list.
        /// </summary>
        [JsonIgnore] public List<string> ImagePaths
        {
            get
            {
                if (_imagePaths == null) RebuildImagePaths();
                return _imagePaths;
            }
        }
        [JsonIgnore] protected List<string> _imagePaths = null;

        static readonly List<string> _emptyPaths = new List<string>();

        public void RebuildImagePaths()
        {
            if (PortraitVariantData == null || PortraitVariantData.Count == 0)
            {   // no entries: share one empty list, no per-variant allocation
                _imagePaths = _emptyPaths;
                _portraitOnlyImagePaths = _emptyPaths;
                return;
            }
            var result = new List<string>();
            if (PortraitVariantData != null)
            {
                foreach (var entry in PortraitVariantData)
                {
                    if (string.IsNullOrEmpty(entry)) continue;
                    var serializer = scr_System_Serializer.current;
                    // 1. exact image address - added only if the file exists
                    if (serializer.ImageFileExists(entry)) { result.Add(entry); continue; }
                    // 2. folder - every image under it
                    var folderImages = serializer.GetAllImageFilesInFolder(entry.TrimEnd('/'));
                    if (folderImages.Count > 0) { result.AddRange(folderImages); continue; }
                    // 3. regex over image addresses, e.g. "Aemeath\/happy[_0-9]*\.(png|jpeg|webp|jpg)"
                    var regexImages = serializer.GetAllImageFilesByRegex(entry);
                    if (regexImages.Count > 0) { result.AddRange(regexImages); continue; }
                    if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.LogWarning($"PortraitVariant entry [{entry}] matched no image file, folder or regex");
                }
            }
            Utility.DistinctInPlace(result);
            _imagePaths = result;
            _portraitOnlyImagePaths = null;
        }

        /// <summary>
        /// ImagePaths resolved elsewhere (GlobalPortraitTemplate resolves its regexes against one character folder's keys only).
        /// Swapped in as a new list like RebuildImagePaths.
        /// </summary>
        public void SetImagePaths(List<string> paths)
        {
            _imagePaths = paths ?? _emptyPaths;
            _portraitOnlyImagePaths = null;
        }

        public void AddImagePath(string path)
        {
            if (_imagePaths == null || ReferenceEquals(_imagePaths, _emptyPaths)) _imagePaths = new List<string>();
            if (!_imagePaths.Contains(path)) _imagePaths.Add(path);
            if (_portraitOnlyImagePaths != null && !ReferenceEquals(_portraitOnlyImagePaths, _emptyPaths))
            {
                if (!PortraitImageInfo.IsLandscape(path) && !_portraitOnlyImagePaths.Contains(path)) _portraitOnlyImagePaths.Add(path);
            }
            else _portraitOnlyImagePaths = null;
        }

        /// <summary>
        /// ImagePaths without landscape images (by file header), for boxes that cannot show landscape.
        /// Built on first use and swapped in as a new list like ImagePaths. Read only.
        /// </summary>
        [JsonIgnore] public List<string> PortraitOnlyImagePaths
        {
            get
            {
                if (_portraitOnlyImagePaths == null) _portraitOnlyImagePaths = ImagePaths.Where(p => !PortraitImageInfo.IsLandscape(p)).ToList();
                return _portraitOnlyImagePaths;
            }
        }
        [JsonIgnore] protected List<string> _portraitOnlyImagePaths = null;

        public bool Validate(Character_Trainable c)
        {
            if (!Enable) return false;
            if (charaReq != null)
            {
                if (c == null) return false;
                List<string> tooltip = null;
                if (!CharaReqUtility.Validate(charaReq, ref tooltip, c, out bool hardlock)) return false;
            }
            if (Conditions == null || Conditions.Count < 1) return true;
            foreach(var i in Conditions) if (c == null || !i.Validate(c)) return false;

            return true;
        }
        public bool Validate(List<string> tags)
        {
            if (!Enable) return false;
            if (tagsExclude != null && tags != null && tagsExclude.Any(tags.Contains)) return false;
            if (tagsMatch.Count < 1) return true;
            if (Utility.ListContainsStrict(tags, tagsMatch)) return true;
            return false;
        }
    }

    public class PortraitValidators
    {
        public string requireNaked = "";
        public bool requireUnconscious = false;
        public bool Validate(Character_Trainable c)
        {
            bool returnVal = true;
            returnVal = (requireNaked == "" || c.Body.GetRevealingScoreByTag(requireNaked, BodyEquipLayer.None) <= 0) && returnVal;
            //if (requireUnconscious) Debug.Log($"RequireUnconscious, result {(requireUnconscious)} {c.Stats.isConsciousnessUnconscious} {c.Stats.Consciousness.SeverityDisplayName}");
            returnVal = (!requireUnconscious || c.Stats.isConsciousnessUnconscious ) && returnVal;
            return returnVal;
        }
    }

    public class CharaPortrait
    {
        /// <summary>
        /// Destroy cached spine assets
        /// </summary>
        public virtual void Destroy()
        {

        }

        [JsonIgnore] public PortraitManager Owner;

        /// <summary>
        /// Built from the global portrait template (PortraitManager.GeneratedHandlers): never saved, offsets never overridden
        /// </summary>
        [JsonIgnore] public bool isGenerated = false;
        /// <summary> global portrait template only: position in the template, aligns the same handler of two folders (GlobalPortraitTemplate.GetMergedHandlers) </summary>
        [JsonIgnore] public int templateIndex = -1;
        /// <summary> global portrait handlers only: token shared by the handlers of one set (an entry's state / ordinary root, a generated root); a stopRecursion stop skips the rest of it </summary>
        [JsonIgnore] public object globalSet = null;

        public float portrait_offset_x;
        public float portrait_offset_y;
        public float portrait_offset_size;

        public float icon_offset_x;
        public float icon_offset_y;
        public float icon_offset_size;

        public bool AllowXAxisFlip = false;
        public bool Disable = false;

        public List<PortraitVariant> Variants = new List<PortraitVariant>();

        public virtual void RebuildInternal()
        {

        }
        public virtual IEnumerator CacheInternal()
        {
            return null;
        }

        internal virtual string IconPath(List<string> tags)
        {
            return "";
        }

        internal virtual string PortraitPath(List<string> tags)
        {
            return "";
        }

        /// <summary>
        /// Box-aware path pick. box may be null (neutral / icon draws). Default ignores the box.
        /// </summary>
        internal virtual string PortraitPath(List<string> tags, scr_CharPortraitBox box)
        {
            return PortraitPath(tags);
        }

        public CharaReq charaReq = null;

        public List<string> RequireSelfContextKeys = new List<string>();
        public List<string> RequireTargetContextKeys = new List<string>();
        public virtual bool isValid() { return false; }
        public virtual bool isValidForBox(scr_CharPortraitBox box) { return true; }
        public virtual IEnumerator DrawIcon(scr_CharIconBox iconBox, string pathOverride)
        {
            iconBox.picture.sprite = SpriteAsset.transparent;
            yield break;
        }
        /// <summary>
        /// Base variant always draw transparent regardless of path
        /// </summary>
        /// <param name="portraitBox"></param>
        /// <param name="pathOverride"></param>
        /// <returns></returns>
        public virtual IEnumerator DrawPortrait(scr_CharPortraitBox portraitBox, string pathOverride, bool lowPriority = false)
        {
            Debug.Log($"null drawportrait [{pathOverride}]");
            portraitBox.HideWebp();
            portraitBox.picture.gameObject.SetActive(true);
            if (portraitBox.spineRect != null) portraitBox.spineRect.gameObject.SetActive(false);
            if (portraitBox.picture_landscape_group != null) portraitBox.picture_landscape_group.alpha = 0;
            //portraitBox.spineLoader.gameObject.SetActive(false);
            portraitBox.picture.sprite = SpriteAsset.transparent;
            portraitBox.currentPortrait = pathOverride;
            portraitBox.NotifyEndDraw();
            yield break;
        }

        public virtual void SetPortraitOffsets(float offsetX, float offsetY, float offsetSize)
        {
            //Debug.LogError("Base Portrait setoffset called");
        }

        public virtual void Click()
        {
            Debug.Log("Portrait Clicked on "+Owner?.Owner?.FirstName);
        }

        // More internal condition validation with shared portrait position data

        public virtual CharaPortrait Copy()
        {
            Debug.Log("Portrait Copy on " + Owner?.Owner?.FirstName);
            return null;
        }
    }

    /// <summary>
    /// CharaPortrait_Image draw target: portrait = picture rect (with offsets), landscape = picture_landscape rect (fixed, no offsets),
    /// auto = decided per image from its native size (landscape only when width > height).
    /// </summary>
    public enum ImageOrientation { auto, portrait, landscape }

    public class CharaPortrait_Image : CharaPortrait
    {   // do not allow multiple transparent image layering -> should use spine instead.
        public string portrait_path = "";
        public List<string> random_portrait_path = new List<string>();
        public string random_portrait_folder = "";
        public string icon_path="";
        [JsonConverter(typeof(StringEnumConverter))] public ImageOrientation image_orientation = ImageOrientation.auto;

        public override void RebuildInternal()
        {
            if (isGenerated) return;    // variants already resolved by GlobalPortraitTemplate, PortraitVariantData holds unresolved regexes
            if (this.random_portrait_folder != "")
            {
                this.random_portrait_path = scr_System_Serializer.current.GetAllImageFilesInFolder(this.random_portrait_folder);
            }
            if (this.Variants != null) foreach (var i in this.Variants) i.RebuildImagePaths();
        }
        public override CharaPortrait Copy()
        {
            var newEntry = new CharaPortrait_Image();
            newEntry.portrait_offset_size = this.portrait_offset_size;
            newEntry.portrait_offset_x  = this.portrait_offset_x;
            newEntry.portrait_offset_y  = this.portrait_offset_y;
            newEntry.portrait_path = this.portrait_path;
            newEntry.random_portrait_folder = this.random_portrait_folder;
            newEntry.random_portrait_path = this.random_portrait_path;
            newEntry.icon_offset_size = this.icon_offset_size;
            newEntry.icon_offset_x = this.icon_offset_x;
            newEntry.icon_offset_y = this.icon_offset_y;
            newEntry.AllowXAxisFlip = this.AllowXAxisFlip;
            newEntry.Disable = this.Disable;
            newEntry.icon_path = this.icon_path;
            newEntry.image_orientation = this.image_orientation;
            newEntry.Variants = this.Variants;
            newEntry.RequireSelfContextKeys = this.RequireSelfContextKeys;
            newEntry.RequireTargetContextKeys = this.RequireTargetContextKeys;
            newEntry.charaReq = this.charaReq;

            return newEntry;
        }
        public CharaPortrait_Image()
        {

        }
        public CharaPortrait_Image(string portrait_path, string icon_path)
        {
            this.portrait_path = portrait_path;
            this.icon_path = icon_path;

            portrait_offset_x = 0;
            portrait_offset_y = 0;
            portrait_offset_size = 1;

            icon_offset_x = 0;
            icon_offset_y = 0;
            icon_offset_size = 1;
        }

        public override bool isValid() { return !Disable; }

        /// <summary>
        /// Forced landscape needs a landscape slot (same as CharaPortrait_LandscapeImage).
        /// Auto can't know the orientation before the image is picked, so it stays valid and falls back to portrait at draw time.
        /// </summary>
        public override bool isValidForBox(scr_CharPortraitBox box)
        {
            if (image_orientation == ImageOrientation.landscape) return box != null && box.picture_landscape_group != null;
            return true;
        }
        public override IEnumerator DrawIcon(scr_CharIconBox iconBox, string pathOverride)
        {

            if (pathOverride == "") yield return base.DrawIcon(iconBox, pathOverride);  // no fallback, draw transparent
            else
            {
                if (scr_System_CentralControl.current.GetSprite(pathOverride, out var sprite))
                {
                    iconBox.picture.sprite = sprite;
                }
                else
                {
                    Texture2D loaded = null;
                    yield return AssetsLoader.LoadTextureCoroutine(pathOverride, texture => loaded = texture);
                    iconBox.picture.sprite = scr_System_CentralControl.current.MakeSprite(pathOverride, loaded);
                }

                iconBox.picture.SetNativeSize();
                iconBox.picture.rectTransform.anchoredPosition = new Vector2(icon_offset_x, icon_offset_y);
                iconBox.picture.rectTransform.localScale = new Vector3(icon_offset_size, icon_offset_size, icon_offset_size);
            }
        }

        internal override string IconPath(List<string> tags)
        {
            if (this.Variants != null)
            {
                foreach (var i in this.Variants) if (i.IconVariantData != "" && i.IconVariantData.Length > 0 && i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner) ) return i.IconVariantData;
            }
            return icon_path;
        }

        internal override string PortraitPath(List<string> tags)
        {
            if (this.Variants != null)
            {
                if (tags.Count > 0 && scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"Validating variants with tags {String.Join("|", tags)}");
                // image count first: variants with no images are skipped before the (costlier) tag/chara validation
                foreach (var i in this.Variants) if (i.ImagePaths.Count > 0 && i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner)) return Utility.GetRandomElement(i.ImagePaths);
            }
            if (this.random_portrait_path.Count > 0) return Utility.GetRandomElement(this.random_portrait_path);
            else return portrait_path;
        }

        /// <summary>
        /// Auto orientation on a box without a landscape slot (or no box): pick from portrait-only images,
        /// same variant -> random folder -> portrait_path order. portrait_path is an explicit pick and is returned as is.
        /// </summary>
        internal override string PortraitPath(List<string> tags, scr_CharPortraitBox box)
        {
            return PortraitPath(tags, box, Owner?.Owner);
        }

        /// <param name="anyOrientation">PortraitManager.PeekHandler: no box known, landscape images count too</param>
        internal string PortraitPath(List<string> tags, scr_CharPortraitBox box, Character_Trainable character, bool anyOrientation = false)
        {
            return PortraitPath(tags, box, character, anyOrientation, out _);
        }

        /// <param name="stopped">a matching stopRecursion variant had no image: "" is returned and the caller skips the rest of this
        /// handler's globalSet. The stop waits for the variants sharing its templateIndex (merged fallback folder copies) first.</param>
        internal string PortraitPath(List<string> tags, scr_CharPortraitBox box, Character_Trainable character, bool anyOrientation, out bool stopped)
        {
            stopped = false;
            bool portraitOnly = !anyOrientation && image_orientation == ImageOrientation.auto && !BoxAcceptsLandscape(box);

            if (this.Variants != null)
            {
                int stopIndex = int.MinValue;
                foreach (var i in this.Variants)
                {
                    if (stopIndex != int.MinValue && i.templateIndex != stopIndex) { stopped = true; return ""; }
                    if (i.ImagePaths.Count == 0 && !i.stopRecursion) continue;
                    if (!i.Validate(tags) || !i.Validate(character)) continue;
                    var paths = portraitOnly ? i.PortraitOnlyImagePaths : i.ImagePaths;
                    if (paths.Count > 0) return Utility.GetRandomElement(paths);
                    if (i.stopRecursion) stopIndex = i.templateIndex;
                }
                if (stopIndex != int.MinValue) { stopped = true; return ""; }
            }
            var portraitOnlyRandom = portraitOnly ? PortraitOnlyRandomPaths : random_portrait_path;
            if (portraitOnlyRandom.Count > 0) return Utility.GetRandomElement(portraitOnlyRandom);
            else return portrait_path;
        }

        /// <summary>
        /// random_portrait_path without landscape images, rebuilt whenever random_portrait_path is replaced. Read only.
        /// </summary>
        [JsonIgnore] protected List<string> PortraitOnlyRandomPaths
        {
            get
            {
                if (_portraitOnlyRandomPaths == null || _portraitOnlyRandomSource != random_portrait_path)
                {
                    _portraitOnlyRandomSource = random_portrait_path;
                    _portraitOnlyRandomPaths = random_portrait_path == null ? new List<string>() : random_portrait_path.Where(p => !PortraitImageInfo.IsLandscape(p)).ToList();
                }
                return _portraitOnlyRandomPaths;
            }
        }
        [JsonIgnore] protected List<string> _portraitOnlyRandomPaths = null;
        [JsonIgnore] protected List<string> _portraitOnlyRandomSource = null;

        public static bool BoxAcceptsLandscape(scr_CharPortraitBox box)
        {
            return box != null && box.picture_landscape_group != null && box.picture_landscape != null;
        }

        public override IEnumerator DrawPortrait(scr_CharPortraitBox portraitBox, string pathOverride, bool lowPriority = false)
        {
            if ( pathOverride == "")
            {
                yield return base.DrawPortrait(portraitBox, pathOverride);
            }
            else
            {
               // Debug.Log($"image drawportrait [{pathOverride}]");

                // animated webp: played in the portrait or landscape webp slot (orientation from the file header);
                // no player for that slot, or a failed load, falls through to a still draw of its first frame
                if (PortraitImageInfo.IsAnimatedWebp(pathOverride))
                {
                    bool landscape = UseLandscape(portraitBox, PortraitImageInfo.IsLandscape(pathOverride));
                    if (portraitBox.CanPlayAnimatedWebp(pathOverride, landscape))
                    {
                        yield return portraitBox.DrawAnimatedWebp(pathOverride, landscape);
                        if (portraitBox.IsShowingWebp(pathOverride))
                        {
                            portraitBox.currentPortrait = pathOverride;
                            if (!landscape) portraitBox.UpdateAnchor(this);  // landscape is fixed
                            portraitBox.NotifyEndDraw();
                            yield break;
                        }
                    }
                }

                if (!scr_System_CentralControl.current.GetSprite(pathOverride, out var sprite))
                {
                    Texture2D loaded = null;
                    yield return AssetsLoader.LoadTextureCoroutine(pathOverride, texture => loaded = texture);
                    sprite = scr_System_CentralControl.current.MakeSprite(pathOverride, loaded);
                }

                if (UseLandscape(portraitBox, sprite))
                {
                    // landscape images are fixed: no UpdateAnchor, offsets are not applied
                    portraitBox.HideWebp();
                    portraitBox.picture_landscape.sprite = sprite;
                    if (portraitBox.spineRect != null) portraitBox.spineRect.gameObject.SetActive(false);
                    portraitBox.picture.gameObject.SetActive(false);
                    portraitBox.picture_landscape_group.alpha = 1;
                    portraitBox.currentPortrait = pathOverride;
                }
                else
                {
                    portraitBox.HideWebp();
                    portraitBox.picture.sprite = sprite;
                    portraitBox.picture.gameObject.SetActive(true);
                    if (portraitBox.picture_landscape_group != null) portraitBox.picture_landscape_group.alpha = 0;
                    if (portraitBox.spineRect != null) portraitBox.spineRect.gameObject.SetActive(false);

                    portraitBox.currentPortrait = pathOverride;

                    portraitBox.UpdateAnchor(this);
                }
                portraitBox.NotifyEndDraw();
                //portraitBox.UpdateAnchor(this, portrait_offset_x, portrait_offset_y, portrait_offset_size);
            }
        }

        /// <summary>
        /// Landscape when forced, or in auto when the image is wider than tall (square counts as portrait).
        /// Boxes without a landscape slot always draw as portrait.
        /// </summary>
        protected bool UseLandscape(scr_CharPortraitBox portraitBox, Sprite sprite)
        {
            return UseLandscape(portraitBox, sprite != null && sprite.rect.width > sprite.rect.height);
        }

        /// <summary>Same rule, with the auto decision given directly (eg. from the file header for animated webp).</summary>
        protected bool UseLandscape(scr_CharPortraitBox portraitBox, bool isWide)
        {
            if (!BoxAcceptsLandscape(portraitBox)) return false;
            switch (image_orientation)
            {
                case ImageOrientation.landscape: return true;
                case ImageOrientation.portrait: return false;
                default: return isWide;
            }
        }

        public override void SetPortraitOffsets(float offsetX, float offsetY, float offsetSize)
        {
            if (image_orientation == ImageOrientation.landscape) return;    // landscape images are fixed
            if (isGenerated) return;    // generated handlers are never overridden (and never saved)
            Owner?.MarkCustomized();
            this.portrait_offset_x = offsetX;
            this.portrait_offset_y = offsetY;
            this.portrait_offset_size = offsetSize;
        }
    }

    public class CharaPortrait_Spine : CharaPortrait
    {   // do not allow multiple transparent image layering -> should use spine instead.
        public List<string> materialTexturePaths = new List<string>();
        public string atlasJSON_path = "";
        public string skeletonJSON_path = "";
        //public float skeletonScale;
        public string idleAnimName = "";
        public string addonAnimName = "";

        public string icon_path = "";
        public bool straightAlpha = false;
        public CharaPortrait_Spine()
        {

        }
        public override CharaPortrait Copy()
        {
            var newEntry = new CharaPortrait_Spine();
            newEntry.portrait_offset_size = this.portrait_offset_size;
            newEntry.portrait_offset_x = this.portrait_offset_x;
            newEntry.portrait_offset_y = this.portrait_offset_y;

            newEntry.materialTexturePaths = this.materialTexturePaths;
            newEntry.atlasJSON_path = this.atlasJSON_path;
            newEntry.skeletonJSON_path = this.skeletonJSON_path;
            newEntry.idleAnimName = this.idleAnimName;
            newEntry.addonAnimName = this.addonAnimName;
            newEntry.straightAlpha = this.straightAlpha;

            newEntry.icon_offset_size = this.icon_offset_size;
            newEntry.icon_offset_x = this.icon_offset_x;
            newEntry.icon_offset_y = this.icon_offset_y;
            newEntry.AllowXAxisFlip = this.AllowXAxisFlip;
            newEntry.Disable = this.Disable;
            newEntry.icon_path = this.icon_path;
            newEntry.Variants = this.Variants;
            newEntry.RequireSelfContextKeys = this.RequireSelfContextKeys;
            newEntry.RequireTargetContextKeys = this.RequireTargetContextKeys;
            newEntry.charaReq = this.charaReq;

            return newEntry;
        }
        /*
        public CharaPortrait_Spine(string icon_path, List<string> materialTexturePath, string atlasJSON_path, string skeletonJSON_path, float skeletonScale, string idleAnimName)
        {
            this.materialTexturePaths = materialTexturePath;
            this.atlasJSON_path = atlasJSON_path;
            this.skeletonJSON_path = skeletonJSON_path;
            //this.skeletonScale = skeletonScale;
            this.idleAnimName = idleAnimName;


            portrait_offset_x = 0;
            portrait_offset_y = 0;
            portrait_offset_size = 1;

            icon_offset_x = 0;
            icon_offset_y = 0;
            icon_offset_size = 1;
        }*/

        public override void Destroy()
        {
            dataHolder = null; // owned by CentralControl spine cache; do not clear here
        }

        public override void RebuildInternal()
        {
            if (skeletonJSON_path == "" || atlasJSON_path == "") return;
            if (scr_System_CentralControl.current == null) return;
        }

        public override IEnumerator CacheInternal()
        {
            return PreCacheCoroutine();
        }

        private IEnumerator PreCacheCoroutine()
        {
            if (!AssetsAvailable) yield break;
            if (scr_System_CentralControl.current != null &&
                scr_System_CentralControl.current.TryGetSpineCache(skeletonJSON_path, out var cached))
            {
                dataHolder = cached;
                yield break;
            }

            string version = "";
            if (dataHolder?.skeletonTA != null)
            {
                var text = Encoding.UTF8.GetString(dataHolder.skeletonTA,0,100);
                if (text.Contains("4.0.")) version = "4.0";
                else if (text.Contains("4.1.")) version = "4.1";
                else if (text.Contains("4.2.")) version = "4.2";
            }
            else
            {
                byte[] ta = null;
                yield return AssetsLoader.LoadSkelCoroutine(skeletonJSON_path, text => ta = text);
                if (ta == null) yield break;
                var text = Encoding.UTF8.GetString(ta, 0, 100);
                if (text.Contains("4.0."))
                {
                    this.dataHolder = new SpineDataTiny_40();
                    version = "4.0";
                }
                else if (text.Contains("4.1."))
                {
                    this.dataHolder = new SpineDataTiny_41();
                    version = "4.1";
                }
                else if (text.Contains("4.2."))
                {
                    this.dataHolder = new SpineDataTiny_42();
                    version = "4.2";
                }
                else
                {
                    yield break;
                }
                this.dataHolder.skeletonTA = ta;
                this.dataHolder.skeletonPath = skeletonJSON_path;

            }

            var animator = scr_System_CentralControl.current?.GetSpineAnimator(version);
            if (animator == null) yield break;
            yield return animator.PreCacheData(this, materialTexturePaths, atlasJSON_path, skeletonJSON_path, straightAlpha);

            if (dataHolder != null && dataHolder.initialized)
                scr_System_CentralControl.current?.RegisterSpineCache(skeletonJSON_path, dataHolder);
            // TEMP debug: precache outcome per handler
            if (scr_System_CentralControl.current.LogPrefs.DLog_Portrait_Spine) Debug.Log($"[SpineTEMP] PreCache {version} {(dataHolder != null && dataHolder.initialized ? "REGISTERED" : "FAILED (not initialized)")} skel [{skeletonJSON_path}] owner [{Owner?.Owner?.CallName}] handler #{GetHashCode()} data #{dataHolder?.GetHashCode()} frame {Time.frameCount}");
        }

        public override bool isValid() { return !Disable && AssetsAvailable; }

        bool _assetsChecked = false;
        bool _assetsAvailable = false;
        /// <summary>
        /// Skeleton, atlas and every texture are registered short addresses (Data, mods or asset packs). Spine files can ship in an
        /// optional asset pack: without them the handler is invalid, so selection moves on to the handlers after it. Cached per handler.
        /// </summary>
        [JsonIgnore] public bool AssetsAvailable
        {
            get
            {
                if (_assetsChecked) return _assetsAvailable;
                var serializer = scr_System_Serializer.current;
                if (serializer == null) return true;
                _assetsChecked = true;
                _assetsAvailable = serializer.ShortFileAddress.ContainsKey(skeletonJSON_path) && serializer.ShortFileAddress.ContainsKey(atlasJSON_path);
                if (_assetsAvailable && materialTexturePaths != null)
                {
                    foreach (var i in materialTexturePaths)
                    {
                        if (serializer.ShortFileAddress.ContainsKey(i)) continue;
                        _assetsAvailable = false;
                        break;
                    }
                }
                if (!_assetsAvailable && scr_System_CentralControl.current != null && scr_System_CentralControl.current.LogPrefs.DLog_Portrait_Spine) Debug.Log($"[Spine] assets missing, handler disabled. skel [{skeletonJSON_path}] owner [{Owner?.Owner?.CallName}]");
                return _assetsAvailable;
            }
        }

        public override IEnumerator DrawIcon(scr_CharIconBox iconBox, string pathOverride )
        {
            if (pathOverride == "") yield return base.DrawIcon(iconBox, pathOverride);
            else
            {
                if (scr_System_CentralControl.current.GetSprite(pathOverride, out var sprite))
                {
                    iconBox.picture.sprite = sprite;
                }
                else
                {
                    Texture2D loaded = null;
                    yield return AssetsLoader.LoadTextureCoroutine(pathOverride, texture => loaded = texture);
                    iconBox.picture.sprite = scr_System_CentralControl.current.MakeSprite(pathOverride, loaded);
                }

                iconBox.picture.SetNativeSize();
                iconBox.picture.rectTransform.anchoredPosition = new Vector2(icon_offset_x, icon_offset_y);
                iconBox.picture.rectTransform.localScale = new Vector3(icon_offset_size, icon_offset_size, icon_offset_size);
            }
        }

        [JsonIgnore] public SpineDataTiny dataHolder = null;

        internal override string IconPath(List<string> tags)
        {
            if (this.Variants != null)
            {
                foreach (var i in this.Variants) if (i.IconVariantData != "" && i.IconVariantData.Length > 0 && i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner)) return i.IconVariantData;
            }
            return icon_path;
        }

        internal override string PortraitPath(List<string> tags)
        {
            if (this.Variants != null)
            {
                foreach (var i in this.Variants) if (i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner) && i.PortraitVariantData.Count > 0) return Utility.GetRandomElement(i.PortraitVariantData);
            }
            return this.addonAnimName;
        }

        /// <summary>
        /// Spine variant
        /// </summary>
        /// <param name="portraitBox"></param>
        /// <param name="pathOverride">pathOverride is its animation variant name</param>
        /// <returns></returns>
        public override IEnumerator DrawPortrait(scr_CharPortraitBox portraitBox, string pathOverride, bool lowPriority = false)
        {
            if (idleAnimName == "" && pathOverride == "")
            {
                //portraitBox.spineLoader.gameObject.SetActive(false);
                yield return base.DrawPortrait(portraitBox, pathOverride, lowPriority);

            }
            else
            {
                if (idleAnimName == "")
                {
                    yield return portraitBox.spineLoader.SetBase(this, materialTexturePaths, atlasJSON_path, skeletonJSON_path, straightAlpha, pathOverride, "", lowPriority);
                }
                else
                {
                    yield return portraitBox.spineLoader.SetBase(this, materialTexturePaths, atlasJSON_path, skeletonJSON_path, straightAlpha, idleAnimName, pathOverride, lowPriority);
                }
                // Debug.Log($"spine drawportrait [{pathOverride}]");
                //Debug.LogError($"PortraitAnimation name {PortraitAnimName}");
                if (portraitBox == null || portraitBox.spineRect == null || !portraitBox.spineRect.gameObject.activeInHierarchy) yield break;
                portraitBox.HideWebp();
                portraitBox.spineRect.gameObject.SetActive(true);
                if (portraitBox.picture_landscape_group != null) portraitBox.picture_landscape_group.alpha = 0;
                portraitBox.picture.gameObject.SetActive(false);
                portraitBox.currentPortrait = pathOverride;
                portraitBox.spineRect.SetParent(portraitBox.spineLoader.transform, false);
                portraitBox.UpdateAnchor(this);
                portraitBox.NotifyEndDraw();
            }
        }

        public override void SetPortraitOffsets(float offsetX, float offsetY, float offsetSize)
        {
            //Debug.Log("SetPortraitOffsets [" + offsetX + "] ["+offsetY+"] ["+offsetSize+"]");
            Owner?.MarkCustomized();
            this.portrait_offset_x = offsetX;
            this.portrait_offset_y = offsetY;
            this.portrait_offset_size = offsetSize;
        }
    }

    public class CharaPortrait_LandscapeImage : CharaPortrait
    {
        public string portrait_path = "";
        public List<string> random_portrait_path = new List<string>();
        public string random_portrait_folder = "";
        public string icon_path = "";

        public override void RebuildInternal()
        {
            if (this.random_portrait_folder != "")
            {
                this.random_portrait_path = scr_System_Serializer.current.GetAllImageFilesInFolder(this.random_portrait_folder);
            }
            if (this.Variants != null) foreach (var i in this.Variants) i.RebuildImagePaths();
        }

        public override CharaPortrait Copy()
        {
            var newEntry = new CharaPortrait_LandscapeImage();
            newEntry.portrait_path = this.portrait_path;
            newEntry.random_portrait_folder = this.random_portrait_folder;
            newEntry.random_portrait_path = this.random_portrait_path;
            newEntry.icon_offset_size = this.icon_offset_size;
            newEntry.icon_offset_x = this.icon_offset_x;
            newEntry.icon_offset_y = this.icon_offset_y;
            newEntry.AllowXAxisFlip = this.AllowXAxisFlip;
            newEntry.Disable = this.Disable;
            newEntry.Variants = this.Variants;
            newEntry.RequireSelfContextKeys = this.RequireSelfContextKeys;
            newEntry.RequireTargetContextKeys = this.RequireTargetContextKeys;
            newEntry.icon_path = this.icon_path;
            newEntry.charaReq = this.charaReq;
            return newEntry;
        }

        public override bool isValid() { return !Disable; }

        public override bool isValidForBox(scr_CharPortraitBox box)
        {
            return box != null && box.picture_landscape_group != null;
        }

        internal override string PortraitPath(List<string> tags)
        {
            if (this.Variants != null)
            {
                foreach (var i in this.Variants) if (i.ImagePaths.Count > 0 && i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner)) return Utility.GetRandomElement(i.ImagePaths);
            }
            if (this.random_portrait_path.Count > 0) return Utility.GetRandomElement(this.random_portrait_path);
            else return portrait_path;
        }

        internal override string IconPath(List<string> tags)
        {
            return icon_path;
        }
        public override IEnumerator DrawIcon(scr_CharIconBox iconBox, string pathOverride)
        {

            if (pathOverride == "") yield return base.DrawIcon(iconBox, pathOverride);  // no fallback, draw transparent
            else
            {
                if (scr_System_CentralControl.current.GetSprite(pathOverride, out var sprite))
                {
                    iconBox.picture.sprite = sprite;
                }
                else
                {
                    Texture2D loaded = null;
                    yield return AssetsLoader.LoadTextureCoroutine(pathOverride, texture => loaded = texture);
                    iconBox.picture.sprite = scr_System_CentralControl.current.MakeSprite(pathOverride, loaded);
                }

                iconBox.picture.SetNativeSize();
                iconBox.picture.rectTransform.anchoredPosition = new Vector2(icon_offset_x, icon_offset_y);
                iconBox.picture.rectTransform.localScale = new Vector3(icon_offset_size, icon_offset_size, icon_offset_size);
            }
        }

        public override IEnumerator DrawPortrait(scr_CharPortraitBox portraitBox, string pathOverride, bool lowPriority = false)
        {
            if (pathOverride == "")
            {
                yield return base.DrawPortrait(portraitBox, pathOverride);
            }
            else
            {
                // animated webp in the landscape webp slot; no player or a failed load falls through to a still draw of its first frame
                if (portraitBox.CanPlayAnimatedWebp(pathOverride, true))
                {
                    yield return portraitBox.DrawAnimatedWebp(pathOverride, true);
                    if (portraitBox.IsShowingWebp(pathOverride))
                    {
                        portraitBox.currentPortrait = pathOverride;
                        portraitBox.NotifyEndDraw();
                        yield break;
                    }
                }

                if (scr_System_CentralControl.current.GetSprite(pathOverride, out var sprite))
                {
                    portraitBox.picture_landscape.sprite = sprite;
                }
                else
                {
                    Texture2D loaded = null;
                    yield return AssetsLoader.LoadTextureCoroutine(pathOverride, texture => loaded = texture);
                    portraitBox.picture_landscape.sprite = scr_System_CentralControl.current.MakeSprite(pathOverride, loaded);
                }

                //portraitBox.picture_landscape.SetNativeSize();
                portraitBox.HideWebp();
                if (portraitBox.spineRect != null) portraitBox.spineRect.gameObject.SetActive(false);
                portraitBox.picture.gameObject.SetActive(false);
                if (portraitBox.picture_landscape_group != null) portraitBox.picture_landscape_group.alpha = 1;
                portraitBox.currentPortrait = pathOverride;
                portraitBox.NotifyEndDraw();
            }
        }
    }

    /// <summary>
    /// JSON-defined layered sprite portrait handler. Resolves ordered layers (base body, clothing, expression, effects, etc.)
    /// against character state and portrait tags, then composites them on the GPU via PortraitSpriteCompositor into a cached Sprite.
    /// Supports both full-canvas PNG stacks (e.g. RPG Maker busts) and atlas sprite sheets with pixel src/dst rects (e.g. EraTW EagloV).
    /// </summary>
    public class CharaPortrait_ImageSprite : CharaPortrait
    {
        public enum LayerMatchMode { first, all }
        public enum SpriteFilterMode { bilinear, point }

        /// <summary>
        /// One drawable image piece (in the reusable sprites table or inline inside a layer variant).
        /// All coordinates use top-left (0, 0) pixel origin.
        /// </summary>
        public class SpritePiece
        {
            /// <summary>Optional key into CharaPortrait_ImageSprite.sprites; inline fields override the referenced sprite.</summary>
            public string sprite = "";
            /// <summary>Image asset address (falls back to referenced sprite's image, then handler default_image).</summary>
            public string image = "";
            /// <summary>Source rect [x, y, w, h] in top-left pixels; null/empty = full texture.</summary>
            public int[] src = null;
            /// <summary>Destination [x, y] or [x, y, w, h] in top-left canvas pixels; null = [0, 0] at src size.</summary>
            public int[] dst = null;
            public bool flipX = false;
            public bool flipY = false;
            public float opacity = 1f;
            /// <summary>Animated .webp image only: playback speed multiplier (null = referenced sprite's, else 1).</summary>
            public float? speed = null;
            /// <summary>Animated .webp image only: true = loop forever, false = play once (null = referenced sprite's, else true).</summary>
            public bool? loop = null;
        }

        public class SpriteLayerVariant
        {
            public bool Enable = true;
            public List<string> tagsMatch = new List<string>();
            public List<string> tagsExclude = new List<string>();
            public CharaReq charaReq = null;
            public List<PortraitValidators> Conditions = new List<PortraitValidators>();

            /// <summary>When true, matching this variant intentionally draws nothing (stops fallback in "first" mode).</summary>
            public bool none = false;

            // Inline single-piece fields (convenience so simple configs don't need a nested pieces array)
            public string sprite = "";
            public string image = "";
            public int[] src = null;
            public int[] dst = null;
            public bool flipX = false;
            public bool flipY = false;
            public float opacity = 1f;
            public float? speed = null;
            public bool? loop = null;

            /// <summary>Optional multi-piece output (drawn in order when this variant matches).</summary>
            public List<SpritePiece> pieces = null;

            public bool Validate(List<string> tags)
            {
                if (!Enable) return false;
                if (tagsExclude != null && tags != null && tagsExclude.Any(tags.Contains)) return false;
                if (tagsMatch == null || tagsMatch.Count < 1) return true;
                return tags != null && Utility.ListContainsStrict(tags, tagsMatch);
            }

            public bool Validate(Character_Trainable c)
            {
                if (!Enable) return false;
                if (charaReq != null)
                {
                    if (c == null) return false;
                    List<string> tooltip = null;
                    if (!CharaReqUtility.Validate(charaReq, ref tooltip, c, out bool _)) return false;
                }
                if (Conditions == null || Conditions.Count < 1) return true;
                foreach (var cond in Conditions) if (c == null || !cond.Validate(c)) return false;
                return true;
            }
        }

        public class SpriteLayer
        {
            public string id = "";
            public bool Enable = true;
            [JsonConverter(typeof(StringEnumConverter))] public LayerMatchMode mode = LayerMatchMode.first;

            /// <summary>
            /// When None (default), this layer is composited onto the character canvas and follows portrait_offset_x/y/size.
            /// When set to a box anchor (e.g. BottomLeft, BottomRight, TopRight, Center), this layer renders as an
            /// independent UI overlay on the portrait box with its own scale and x/y offset.
            /// </summary>
            [JsonConverter(typeof(StringEnumConverter))] public PortraitOverlayAnchor overlay_anchor = PortraitOverlayAnchor.None;
            public float overlay_offset_x = 0f;
            public float overlay_offset_y = 0f;
            public float overlay_scale = 1f;

            // Optional layer-level gating (skips the whole layer if not matched)
            public List<string> tagsMatch = new List<string>();
            public List<string> tagsExclude = new List<string>();
            public CharaReq charaReq = null;
            public List<PortraitValidators> Conditions = new List<PortraitValidators>();

            public List<SpriteLayerVariant> variants = new List<SpriteLayerVariant>();

            public bool Validate(List<string> tags, Character_Trainable c)
            {
                if (!Enable) return false;
                if (tagsExclude != null && tags != null && tagsExclude.Any(tags.Contains)) return false;
                if (tagsMatch != null && tagsMatch.Count > 0 && (tags == null || !Utility.ListContainsStrict(tags, tagsMatch))) return false;
                if (charaReq != null)
                {
                    if (c == null) return false;
                    List<string> tooltip = null;
                    if (!CharaReqUtility.Validate(charaReq, ref tooltip, c, out bool _)) return false;
                }
                if (Conditions != null && Conditions.Count > 0)
                {
                    foreach (var cond in Conditions) if (c == null || !cond.Validate(c)) return false;
                }
                return true;
            }
        }

        /// <summary>Optional external JSON config container when config_path is used for large definitions.</summary>
        public class ExternalSpriteConfig
        {
            public int canvas_width = 0;
            public int canvas_height = 0;
            public int click_variant_count = 0;
            public string default_image = "";
            public string icon_path = "";
            public int[] icon_crop = null;
            [JsonConverter(typeof(StringEnumConverter))] public SpriteFilterMode? filter_mode = null;
            public Dictionary<string, SpritePiece> sprites = null;
            public List<SpriteLayer> layers = null;
        }

        /// <summary>Canvas width in pixels. 0 = auto-inferred from the first drawn layer piece.</summary>
        public int canvas_width = 0;
        /// <summary>Canvas height in pixels. 0 = auto-inferred from the first drawn layer piece.</summary>
        public int canvas_height = 0;
        /// <summary>Number of click states including the default. Zero preserves the two-state toggle.</summary>
        public int click_variant_count = 0;
        /// <summary>Default atlas/image address used when a piece omits "image".</summary>
        public string default_image = "";
        /// <summary>Static icon fallback path when icon_crop is not set.</summary>
        public string icon_path = "";
        /// <summary>Optional [x, y, w, h] top-left crop rect on the assembled canvas for generating the character icon.</summary>
        public int[] icon_crop = null;
        /// <summary>Optional external JSON asset address (short path) to load sprites/layers from when the config is large.</summary>
        public string config_path = "";
        [JsonConverter(typeof(StringEnumConverter))] public ImageOrientation image_orientation = ImageOrientation.auto;
        [JsonConverter(typeof(StringEnumConverter))] public SpriteFilterMode filter_mode = SpriteFilterMode.bilinear;

        /// <summary>Optional reusable named sprite pieces (e.g. imported from an atlas sheet).</summary>
        public Dictionary<string, SpritePiece> sprites = new Dictionary<string, SpritePiece>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Ordered bottom-to-top layers assembled into the final portrait.</summary>
        public List<SpriteLayer> layers = new List<SpriteLayer>();

        [JsonIgnore] bool _externalLoaded = false;

        // Runtime recipe cache mapping deterministic composite keys -> draw instructions
        struct ResolvedPiece
        {
            public string Image;
            public Rect Src;
            public Rect Dst;
            public bool FlipX;
            public bool FlipY;
            public float Opacity;
            public float Speed;
            public bool? Loop;
        }

        class ResolvedOverlay
        {
            public string SpriteKey;
            public PortraitOverlayAnchor Anchor;
            public float OffsetX;
            public float OffsetY;
            public float Scale;
            public FilterMode FilterMode;
            public List<ResolvedPiece> Pieces;
        }

        class CompositeRecipe
        {
            public string BaseKey;
            public int CanvasWidth;
            public int CanvasHeight;
            public FilterMode FilterMode;
            public List<ResolvedPiece> Pieces;
            public List<ResolvedOverlay> Overlays;
            /// <summary>A piece is an animated .webp: drawn through the box's webp slot as an animated composite when it has one.</summary>
            public bool Animated;
        }

        const string CompositeKeyPrefix = "imgsprite:";
        const string StaticRunKeyPrefix = "imgsprite_run:";
        const string OverlayKeyPrefix = "imgsprite_ov:";
        const string IconCropSuffix = "#icon";
        const int MaxRecipeCacheEntries = 1024;
        static readonly Dictionary<string, CompositeRecipe> _recipeCache = new Dictionary<string, CompositeRecipe>();

        [JsonIgnore] string _lastCompositeKey = null;
        [JsonIgnore] CompositeRecipe _lastRecipe = null;

        public CharaPortrait_ImageSprite() { }

        bool HasIconCrop => icon_crop != null && icon_crop.Length >= 4 && icon_crop[2] > 0 && icon_crop[3] > 0;
        FilterMode UnityFilterMode => filter_mode == SpriteFilterMode.point ? FilterMode.Point : FilterMode.Bilinear;

        public override void RebuildInternal()
        {
            EnsureExternalConfigLoaded();
        }

        void EnsureExternalConfigLoaded()
        {
            if (_externalLoaded || string.IsNullOrEmpty(config_path)) return;
            _externalLoaded = true;

            var serializer = scr_System_Serializer.current;
            if (serializer == null) return;
            string fullPath = serializer.GetFullPath(config_path);
            if (string.IsNullOrEmpty(fullPath) || !System.IO.File.Exists(fullPath))
            {
                if (scr_System_CentralControl.current != null && scr_System_CentralControl.current.LogPrefs.DLog_Portraits)
                    Debug.LogWarning($"CharaPortrait_ImageSprite: config_path [{config_path}] not found.");
                return;
            }
            try
            {
                var ext = JsonConvert.DeserializeObject<ExternalSpriteConfig>(System.IO.File.ReadAllText(fullPath), UtilityEX.SerializerSettings);
                if (ext == null) return;
                if (canvas_width <= 0 && ext.canvas_width > 0) canvas_width = ext.canvas_width;
                if (canvas_height <= 0 && ext.canvas_height > 0) canvas_height = ext.canvas_height;
                if (click_variant_count <= 0) click_variant_count = ext.click_variant_count;
                if (string.IsNullOrEmpty(default_image) && !string.IsNullOrEmpty(ext.default_image)) default_image = ext.default_image;
                if (string.IsNullOrEmpty(icon_path) && !string.IsNullOrEmpty(ext.icon_path)) icon_path = ext.icon_path;
                if (!HasIconCrop && ext.icon_crop != null) icon_crop = ext.icon_crop;
                if (ext.filter_mode.HasValue) filter_mode = ext.filter_mode.Value;
                if (ext.sprites != null)
                {
                    if (sprites == null) sprites = new Dictionary<string, SpritePiece>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in ext.sprites)
                    {
                        if (!sprites.ContainsKey(kv.Key)) sprites[kv.Key] = kv.Value;
                    }
                }
                if ((layers == null || layers.Count == 0) && ext.layers != null)
                {
                    layers = ext.layers;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"CharaPortrait_ImageSprite: failed to load config_path [{config_path}]: {e}");
            }
        }

        public override CharaPortrait Copy()
        {
            var newEntry = new CharaPortrait_ImageSprite();
            newEntry.portrait_offset_size = this.portrait_offset_size;
            newEntry.portrait_offset_x = this.portrait_offset_x;
            newEntry.portrait_offset_y = this.portrait_offset_y;
            newEntry.icon_offset_size = this.icon_offset_size;
            newEntry.icon_offset_x = this.icon_offset_x;
            newEntry.icon_offset_y = this.icon_offset_y;
            newEntry.AllowXAxisFlip = this.AllowXAxisFlip;
            newEntry.Disable = this.Disable;
            newEntry.Variants = this.Variants;
            newEntry.RequireSelfContextKeys = this.RequireSelfContextKeys;
            newEntry.RequireTargetContextKeys = this.RequireTargetContextKeys;
            newEntry.charaReq = this.charaReq;

            newEntry.canvas_width = this.canvas_width;
            newEntry.canvas_height = this.canvas_height;
            newEntry.click_variant_count = this.click_variant_count;
            newEntry.default_image = this.default_image;
            newEntry.icon_path = this.icon_path;
            newEntry.icon_crop = this.icon_crop;
            newEntry.config_path = this.config_path;
            newEntry.image_orientation = this.image_orientation;
            newEntry.filter_mode = this.filter_mode;
            newEntry.sprites = this.sprites;
            newEntry.layers = this.layers;
            newEntry._externalLoaded = this._externalLoaded;
            return newEntry;
        }

        public override bool isValid()
        {
            if (Disable) return false;
            EnsureExternalConfigLoaded();
            return layers != null && layers.Count > 0;
        }

        public override bool isValidForBox(scr_CharPortraitBox box)
        {
            if (image_orientation == ImageOrientation.landscape) return box != null && box.picture_landscape_group != null;
            return true;
        }

        bool TryResolvePiece(SpritePiece piece, out ResolvedPiece resolved)
        {
            resolved = default;
            if (piece == null) return false;

            SpritePiece basePiece = null;
            if (!string.IsNullOrEmpty(piece.sprite) && sprites != null)
            {
                sprites.TryGetValue(piece.sprite, out basePiece);
            }

            string img = !string.IsNullOrEmpty(piece.image) ? piece.image
                : (basePiece != null && !string.IsNullOrEmpty(basePiece.image) ? basePiece.image : default_image);
            if (string.IsNullOrEmpty(img)) return false;

            int[] srcArr = (piece.src != null && piece.src.Length >= 4) ? piece.src : basePiece?.src;
            int[] dstArr = (piece.dst != null && piece.dst.Length >= 2) ? piece.dst : basePiece?.dst;

            Rect srcRect = (srcArr != null && srcArr.Length >= 4)
                ? new Rect(srcArr[0], srcArr[1], srcArr[2], srcArr[3])
                : Rect.zero;

            Rect dstRect;
            if (dstArr != null && dstArr.Length >= 4)
                dstRect = new Rect(dstArr[0], dstArr[1], dstArr[2], dstArr[3]);
            else if (dstArr != null && dstArr.Length >= 2)
                dstRect = new Rect(dstArr[0], dstArr[1], 0f, 0f);
            else
                dstRect = Rect.zero;

            bool fx = piece.flipX || (basePiece != null && basePiece.flipX);
            bool fy = piece.flipY || (basePiece != null && basePiece.flipY);
            float op = piece.opacity * (basePiece != null ? basePiece.opacity : 1f);
            if (op <= 0f) return false;

            resolved = new ResolvedPiece
            {
                Image = img,
                Src = srcRect,
                Dst = dstRect,
                FlipX = fx,
                FlipY = fy,
                Opacity = Mathf.Clamp01(op),
                Speed = Mathf.Max(0f, piece.speed ?? basePiece?.speed ?? 1f),
                Loop = piece.loop ?? basePiece?.loop
            };
            return true;
        }

        void AppendVariantPieces(SpriteLayerVariant v, List<ResolvedPiece> output)
        {
            if (v.none) return;
            if (v.pieces != null && v.pieces.Count > 0)
            {
                for (int i = 0; i < v.pieces.Count; i++)
                {
                    if (TryResolvePiece(v.pieces[i], out var rp)) output.Add(rp);
                }
                return;
            }
            if (!string.IsNullOrEmpty(v.sprite) || !string.IsNullOrEmpty(v.image) || (v.src != null && v.src.Length >= 4))
            {
                var inline = new SpritePiece
                {
                    sprite = v.sprite,
                    image = v.image,
                    src = v.src,
                    dst = v.dst,
                    flipX = v.flipX,
                    flipY = v.flipY,
                    opacity = v.opacity,
                    speed = v.speed,
                    loop = v.loop
                };
                if (TryResolvePiece(inline, out var rp)) output.Add(rp);
            }
        }

        static readonly List<string> _braCheckTags = new List<string> { "breast", "torso" };
        static readonly List<string> _pantyCheckTags = new List<string> { "vagina", "lower" };

        static bool HasExactLayerEquip(Character_Body body, List<string> partTags, BodyEquipLayer targetLayer)
        {
            if (body?.Body == null) return false;
            foreach (var part in body.Body)
            {
                if (part == null) continue;
                bool matched = false;
                for (int i = 0; i < partTags.Count; i++)
                {
                    if (part.hasTag(partTags[i])) { matched = true; break; }
                }
                if (!matched) continue;
                foreach (var slot in part.availableSlots)
                {
                    if (part.TryGetEquip(out _, targetLayer, slot) || part.TryGetCover(out _, targetLayer, slot))
                        return true;
                }
            }
            return false;
        }

        static void AppendSpriteStateTags(Character_Trainable c, List<string> tags)
        {
            if (c == null) return;

            var body = c.Body;
            if (body != null)
            {
                // Clothing state (matches EagloV NUDITYCHECK: 服 / 内衣 / 胸罩 / 胖次 / 裸 + 半脱)
                // GetRevealingScoreByTag(tag, layer) sums layers strictly above `layer`:
                //   BodyEquipLayer.Skin -> Inner + Outer (shirts, skirts, dresses, coats)
                //   BodyEquipLayer.None -> Skin + Inner + Outer (underwear + regular clothes + outerwear)
                bool clothedTop = body.GetRevealingScoreByTag("torso", BodyEquipLayer.Skin) > 0;
                bool clothedBottom = body.GetRevealingScoreByTag("lower", BodyEquipLayer.Skin) > 0;
                bool anyTop = body.GetRevealingScoreByTag("breast", BodyEquipLayer.None) > 0 || body.GetRevealingScoreByTag("torso", BodyEquipLayer.None) > 0;
                bool anyBottom = body.GetRevealingScoreByTag("vagina", BodyEquipLayer.None) > 0 || body.GetRevealingScoreByTag("lower", BodyEquipLayer.None) > 0;
                bool hasBra = HasExactLayerEquip(body, _braCheckTags, BodyEquipLayer.Skin);
                bool hasPanty = HasExactLayerEquip(body, _pantyCheckTags, BodyEquipLayer.Skin);

                if (!anyTop) tags.Add("sprite_top_bare");
                if (!anyBottom) tags.Add("sprite_bottom_bare");
                if (hasBra) tags.Add("sprite_has_bra");
                if (hasPanty) tags.Add("sprite_has_panty");
                if (clothedTop != clothedBottom) tags.Add("sprite_half_dressed");

                // Special outfit tags from equipped clothing items (ID / Tags)
                var equippedRefs = body.EquippedItemRefs;
                if (equippedRefs != null && equippedRefs.Count > 0)
                {
                    for (int i = 0; i < equippedRefs.Count; i++)
                    {
                        var item = body.ResolveEquip(equippedRefs[i]);
                        if (item == null) continue;

                        string baseId = item.BaseID ?? "";
                        var itemTags = item.Tags;

                        bool isBunny = baseId.IndexOf("bunny", StringComparison.OrdinalIgnoreCase) >= 0
                            || (itemTags != null && (itemTags.Contains("bunny") || itemTags.Contains("reverse_bunny")));
                        if (isBunny) tags.Add("bunny");

                        bool isOpenShirt = baseId.IndexOf("open_shirt", StringComparison.OrdinalIgnoreCase) >= 0
                            || (itemTags != null && (itemTags.Contains("open_shirt") || itemTags.Contains("front_open_shirt")));
                        if (isOpenShirt) tags.Add("open_shirt");

                        bool isHospitalPatient = baseId.IndexOf("hospital_patient", StringComparison.OrdinalIgnoreCase) >= 0
                            || baseId.IndexOf("patient_gown", StringComparison.OrdinalIgnoreCase) >= 0
                            || (itemTags != null && (itemTags.Contains("hospital_patient") || itemTags.Contains("patient_gown")));
                        if (isHospitalPatient) tags.Add("hospital_patient");

                        if (itemTags != null)
                        {
                            for (int ti = 0; ti < itemTags.Count; ti++)
                            {
                                string t = itemTags[ti];
                                if (!string.IsNullOrEmpty(t) && t.StartsWith("sprite_", StringComparison.Ordinal))
                                    tags.Add(t);
                            }
                        }
                    }
                }

                if (clothedTop || clothedBottom)
                {
                    tags.Add("sprite_clothed");
                }
                else if (anyTop && anyBottom)
                {
                    tags.Add("sprite_underwear");
                }
                else if (anyTop)
                {
                    tags.Add("sprite_bra_only");
                }
                else if (anyBottom)
                {
                    tags.Add("sprite_panty_only");
                }
                else
                {
                    tags.Add("sprite_naked");
                }

                // Breast size tiers (绝壁 / 贫乳 / 普乳 / 巨乳 / 爆乳)
                string sizeB = body.Size_B?.ID ?? "";
                switch (sizeB)
                {
                    case "trait_Size_B_none":
                    case "trait_Size_B_AAA":
                        tags.Add("bust_flat");
                        break;
                    case "trait_Size_B_AA":
                    case "trait_Size_B_A":
                        tags.Add("bust_small");
                        break;
                    case "trait_Size_B_B":
                    case "trait_Size_B_C":
                        tags.Add("bust_medium");
                        break;
                    case "trait_Size_B_D":
                    case "trait_Size_B_E":
                        tags.Add("bust_large");
                        break;
                    case "trait_Size_B_F":
                    case "trait_Size_B_G":
                    case "trait_Size_B_H":
                        tags.Add("bust_huge");
                        break;
                    default:
                        tags.Add("bust_medium");
                        break;
                }

                // Futanari / male parts
                if (body.HasMaleParts) tags.Add("has_penis");

                // Internal semen fill, belly inflation, toys, lubrication
                float vFillPct = 0f;
                float aFillPct = 0f;
                bool bellyInflated = false;
                bool stomachCum = false;
                bool vToy = false;
                bool aToy = false;
                bool wet = false;

                var internals = body.Internals;
                if (internals != null)
                {
                    for (int i = 0; i < internals.Count; i++)
                    {
                        var organ = internals[i];
                        if (organ == null) continue;

                        bool isVagOrWomb = organ.hasTag("vagina") || organ.hasTag("womb");
                        bool isAnal = organ.hasTag("anus") || organ.hasTag("guts");
                        bool isStomach = organ.hasTag("stomach");

                        if (isVagOrWomb)
                        {
                            if (organ.ContainsCum)
                            {
                                float pct = Mathf.Max(organ.ExpandedCapacityPercentageLiquid, organ.CumVolume > 0f ? 0.25f : 0f);
                                if (pct > vFillPct) vFillPct = pct;
                            }
                            if (organ.isVisiblyExpanded) bellyInflated = true;
                            if (organ.hasTag("vagina") && organ.EffectiveLubrication >= 2f) wet = true;
                            if (HasInsertedToy(organ)) vToy = true;
                        }
                        else if (isAnal)
                        {
                            if (organ.ContainsCum)
                            {
                                float pct = Mathf.Max(organ.ExpandedCapacityPercentageLiquid, organ.CumVolume > 0f ? 0.3f : 0f);
                                if (pct > aFillPct) aFillPct = pct;
                            }
                            if (organ.isVisiblyExpanded) bellyInflated = true;
                            if (HasInsertedToy(organ)) aToy = true;
                        }
                        else if (isStomach)
                        {
                            if (organ.ContainsCum) stomachCum = true;
                            if (organ.isVisiblyExpanded) bellyInflated = true;
                        }
                    }
                }

                if (vFillPct >= 0.20f) tags.Add("v_cum_20");
                if (vFillPct >= 0.40f) tags.Add("v_cum_40");
                if (vFillPct >= 0.60f) tags.Add("v_cum_60");
                if (vFillPct >= 0.95f) tags.Add("v_cum_100");
                if (aFillPct >= 0.30f) tags.Add("a_cum_30");
                if (aFillPct >= 0.80f) tags.Add("a_cum_80");
                if (vFillPct >= 0.50f || aFillPct >= 0.50f) bellyInflated = true;
                if (bellyInflated) tags.Add("belly_inflated");
                if (stomachCum) tags.Add("stomach_cum");
                if (vToy) tags.Add("v_toy");
                if (aToy) tags.Add("a_toy");
                if (wet) tags.Add("wet");
            }

            // ── Future / Stubbed sprite state tags ──────────────────────────────
            // Wire these up when the corresponding mechanics/clothing items exist:
            // - "v_toy" / "a_toy": rotor (跳蛋) / vibrator (振动棒) inserted in vagina/anus (currently checks item tags "toy"/"vibrator"/"dildo"/"plug")
            // - "urination": active urination act/status (放尿 / 湿穴放尿 / 溢精放尿)
            // - "bunny" / "sheer_shirt" / "naked_shirt": special outfit tags (Eirin 兔女郎 / 半透衫 / 裸衬衫)
            // - "bandaid" / "sports_underwear" / "swimsuit": special underwear tags (創口貼 / 运动 / 连体内衣)
            // - "zun": Satori's special ZUN-face expression (EagloV表情_zun颜_49)
            // - "deep": deep uterus penetration (突入子宫)

            // Pregnancy & fertilization stages (mirrors Womb.ovumImage / OvumState)
            bool hasPregLate = c.isVisiblyPregnant;
            bool hasPregEarly = false;
            bool hasFertilized = false;
            if (c.wombs != null)
            {
                for (int i = 0; i < c.wombs.Count; i++)
                {
                    var w = c.wombs[i];
                    if (w == null) continue;
                    if (w.eggs != null)
                    {
                        for (int ei = 0; ei < w.eggs.Count; ei++)
                        {
                            var egg = w.eggs[ei];
                            if (egg == null || egg.State == OvumState.Aborted) continue;
                            if (egg.State >= OvumState.Second_trimester) hasPregLate = true;
                            else if (egg.State >= OvumState.Implanted) hasPregEarly = true;
                            else if (egg.State == OvumState.Fertilized) hasFertilized = true;
                        }
                    }
                    if (w.FertilizedEggs > 0) hasFertilized = true;
                }
            }
            if (hasPregLate)
            {
                tags.Add("preg_late");
                tags.Add("belly_inflated");
            }
            else if (hasPregEarly)
            {
                tags.Add("preg_early");
            }
            else if (hasFertilized)
            {
                tags.Add("preg_fertilized");
            }

            // Status-driven emotion / arousal / alcohol / climax / pain
            var stats = c.Stats;
            if (stats != null)
            {
                var mood = stats.Mood;
                if (mood != null)
                {
                    if (mood.Severity <= -3.0f) { tags.Add("furious"); tags.Add("bad_mood"); }
                    else if (mood.Severity <= -1.0f) { tags.Add("bad_mood"); }
                    else if (mood.Severity >= 2.0f) { tags.Add("good_mood"); }
                }

                var alcohol = stats.FindStatusByExactID("chara_status_alcohol");
                if (alcohol != null)
                {
                    // Chara_Status.json: index 0 = 0, index 1 = Sober (<=19), index 2 = Slightly Drunk (<=39), index 3 = Drunk (<=59)
                    if (alcohol.SeverityIndex >= 3) { tags.Add("drunk_heavy"); tags.Add("drunk"); }
                    else if (alcohol.SeverityIndex >= 2) { tags.Add("drunk"); }
                }

                var lust = stats.Lust;
                if (lust != null)
                {
                    // Chara_Status_Sex.json: <=0.9 satisfied, <=1.9 low, <=2.9 high, >2.9 very high
                    if (lust.Severity >= 3.0f) { tags.Add("estrus"); tags.Add("aroused_high"); tags.Add("aroused"); }
                    else if (lust.Severity >= 2.0f) { tags.Add("aroused_high"); tags.Add("aroused"); }
                    else if (lust.Severity >= 1.0f) { tags.Add("aroused"); }
                }

                var aphrodisiac = stats.FindStatusByExactID("chara_status_aphrodisiac");
                if (aphrodisiac != null && aphrodisiac.Severity > 0f)
                {
                    tags.Add("estrus");
                    tags.Add("aroused_high");
                    tags.Add("aroused");
                }

                var climaxing = stats.Climaxing;
                var afterClimax = stats.AfterClimax;
                bool isClimax = (climaxing != null && climaxing.Severity > 0f) || (afterClimax != null && afterClimax.Severity > 0f);
                if (isClimax)
                {
                    tags.Add("climax");
                    if (stats.ConsecutiveClimaxCount >= 3 || (climaxing != null && climaxing.SeverityIndex >= 2))
                        tags.Add("climax_strong");
                }

                var pain = stats.FindStatusEXByExactID("chara_status_pain");
                if (pain != null && pain.SeverityIndex >= 4)
                {
                    tags.Add("pain");
                }
            }
        }

        static bool HasInsertedToy(BodyInternal_Instance organ)
        {
            var contents = organ.Contains;
            if (contents == null || contents.Count == 0) return false;
            for (int i = 0; i < contents.Count; i++)
            {
                var item = contents[i];
                if (item == null || item is Item_Instance_Cum) continue;
                var itemTags = item.Tags;
                if (itemTags == null) continue;
                if (itemTags.Contains("toy") || itemTags.Contains("vibrator") || itemTags.Contains("dildo") || itemTags.Contains("plug")) return true;
            }
            return false;
        }

        string ResolveCompositeKey(List<string> tags, int clickVariant = 0)
        {
            EnsureExternalConfigLoaded();
            if (layers == null || layers.Count == 0) return "";

            var character = Owner?.Owner;
            List<string> evalTags = tags != null ? new List<string>(tags) : new List<string>();
            if (clickVariant > 0) evalTags.Add("portrait_alt");
            if (clickVariant > 1) evalTags.Add("portrait_alt_" + clickVariant);
            if (character != null)
            {
                AppendSpriteStateTags(character, evalTags);
                Utility.DistinctInPlace(evalTags);
            }
            var resolved = new List<ResolvedPiece>(layers.Count);
            List<ResolvedOverlay> overlays = null;

            for (int l = 0; l < layers.Count; l++)
            {
                var layer = layers[l];
                if (layer == null || layer.variants == null || layer.variants.Count == 0) continue;
                if (!layer.Validate(evalTags, character)) continue;

                bool isOverlay = layer.overlay_anchor != PortraitOverlayAnchor.None;
                List<ResolvedPiece> targetList = isOverlay ? new List<ResolvedPiece>(2) : resolved;

                for (int vi = 0; vi < layer.variants.Count; vi++)
                {
                    var variant = layer.variants[vi];
                    if (variant == null) continue;
                    if (!variant.Validate(evalTags) || !variant.Validate(character)) continue;

                    AppendVariantPieces(variant, targetList);
                    if (layer.mode == LayerMatchMode.first) break;
                }

                if (isOverlay && targetList.Count > 0)
                {
                    if (overlays == null) overlays = new List<ResolvedOverlay>(4);
                    var ovSb = new StringBuilder(targetList.Count * 48);
                    ovSb.Append((int)filter_mode);
                    AppendPiecesHashInput(ovSb, targetList);
                    overlays.Add(new ResolvedOverlay
                    {
                        SpriteKey = OverlayKeyPrefix + ComputeFnv1a64Hex(ovSb.ToString()),
                        Anchor = layer.overlay_anchor,
                        OffsetX = layer.overlay_offset_x,
                        OffsetY = layer.overlay_offset_y,
                        Scale = layer.overlay_scale,
                        FilterMode = UnityFilterMode,
                        Pieces = targetList
                    });
                }
            }

            if (resolved.Count == 0 && (overlays == null || overlays.Count == 0)) return "";

            // Base character composite key (excludes independent overlays so base texture & icon crop are reused cleanly)
            var baseSb = new StringBuilder(resolved.Count * 48);
            baseSb.Append(canvas_width).Append('x').Append(canvas_height).Append(':').Append((int)filter_mode);
            AppendPiecesHashInput(baseSb, resolved);
            string baseKey = CompositeKeyPrefix + ComputeFnv1a64Hex(baseSb.ToString());

            string key = baseKey;
            if (overlays != null && overlays.Count > 0)
            {
                var fullSb = new StringBuilder(baseKey.Length + overlays.Count * 48);
                fullSb.Append(baseKey);
                for (int i = 0; i < overlays.Count; i++)
                {
                    var ov = overlays[i];
                    fullSb.Append('#').Append(ov.SpriteKey)
                          .Append('@').Append((int)ov.Anchor)
                          .Append(',').Append(Mathf.RoundToInt(ov.OffsetX * 100f))
                          .Append(',').Append(Mathf.RoundToInt(ov.OffsetY * 100f))
                          .Append(',').Append(Mathf.RoundToInt(ov.Scale * 1000f));
                }
                key = CompositeKeyPrefix + ComputeFnv1a64Hex(fullSb.ToString());
            }

            if (!_recipeCache.TryGetValue(key, out var recipe))
            {
                if (_recipeCache.Count >= MaxRecipeCacheEntries) _recipeCache.Clear();
                recipe = new CompositeRecipe
                {
                    BaseKey = baseKey,
                    CanvasWidth = canvas_width,
                    CanvasHeight = canvas_height,
                    FilterMode = UnityFilterMode,
                    Pieces = resolved,
                    Overlays = overlays,
                    Animated = HasAnimatedPiece(resolved)
                };
                _recipeCache[key] = recipe;
            }
            if (baseKey != key && !_recipeCache.ContainsKey(baseKey))
            {
                _recipeCache[baseKey] = new CompositeRecipe
                {
                    BaseKey = baseKey,
                    CanvasWidth = canvas_width,
                    CanvasHeight = canvas_height,
                    FilterMode = UnityFilterMode,
                    Pieces = resolved,
                    Overlays = null,
                    Animated = recipe.Animated
                };
            }
            _lastCompositeKey = key;
            _lastRecipe = recipe;
            return key;
        }

        static void AppendPiecesHashInput(StringBuilder sb, List<ResolvedPiece> pieces)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                sb.Append('|').Append(p.Image)
                  .Append('@').Append((int)p.Src.x).Append(',').Append((int)p.Src.y).Append(',').Append((int)p.Src.width).Append(',').Append((int)p.Src.height)
                  .Append('>').Append((int)p.Dst.x).Append(',').Append((int)p.Dst.y).Append(',').Append((int)p.Dst.width).Append(',').Append((int)p.Dst.height)
                  .Append(',').Append(p.FlipX ? '1' : '0').Append(p.FlipY ? '1' : '0')
                  .Append(',').Append(Mathf.RoundToInt(p.Opacity * 1000f));
                // playback settings only when set, so keys of existing configs stay the same
                if (!Mathf.Approximately(p.Speed, 1f)) sb.Append(",s").Append(Mathf.RoundToInt(p.Speed * 1000f));
                if (p.Loop.HasValue) sb.Append(p.Loop.Value ? ",L" : ",O");
            }
        }

        static bool HasAnimatedPiece(List<ResolvedPiece> pieces)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                if (PortraitImageInfo.IsAnimatedWebp(pieces[i].Image)) return true;
            }
            return false;
        }

        static string ComputeFnv1a64Hex(string input)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < input.Length; i++)
            {
                hash ^= input[i];
                hash *= 1099511628211UL;
            }
            return hash.ToString("x16");
        }

        internal override string PortraitPath(List<string> tags)
        {
            return ResolveCompositeKey(tags);
        }

        internal override string PortraitPath(List<string> tags, scr_CharPortraitBox box)
        {
            return ResolveCompositeKey(tags, box?.spriteClickVariant ?? 0);
        }

        internal override string IconPath(List<string> tags)
        {
            if (HasIconCrop || string.IsNullOrEmpty(icon_path))
            {
                string compositeKey = ResolveCompositeKey(tags);
                if (!string.IsNullOrEmpty(compositeKey))
                {
                    string baseKey = (_recipeCache.TryGetValue(compositeKey, out var r) && !string.IsNullOrEmpty(r.BaseKey))
                        ? r.BaseKey
                        : compositeKey;
                    return HasIconCrop ? (baseKey + IconCropSuffix) : baseKey;
                }
            }
            return icon_path;
        }

        CompositeRecipe GetRecipe(string compositeKey)
        {
            if (_recipeCache.TryGetValue(compositeKey, out var recipe)) return recipe;
            if (compositeKey == _lastCompositeKey && _lastRecipe != null) return _lastRecipe;
            return null;
        }

        IEnumerator EnsureCompositeSpriteCoroutine(string compositeKey, Action<Sprite> onDone)
        {
            var recipe = GetRecipe(compositeKey);
            string baseKey = (recipe != null && !string.IsNullOrEmpty(recipe.BaseKey)) ? recipe.BaseKey : compositeKey;

            var cc = scr_System_CentralControl.current;
            if (cc.GetSprite(baseKey, out var cached))
            {
                onDone?.Invoke(cached);
                yield break;
            }
            if (recipe == null || recipe.Pieces == null || recipe.Pieces.Count == 0)
            {
                onDone?.Invoke(SpriteAsset.transparent);
                yield break;
            }

            yield return EnsurePiecesSpriteCoroutine(baseKey, recipe.CanvasWidth, recipe.CanvasHeight, false, recipe.FilterMode, recipe.Pieces, onDone);
        }

        IEnumerator EnsurePiecesSpriteCoroutine(string cacheKey, int canvasW, int canvasH, bool tightFit, FilterMode filterMode, List<ResolvedPiece> pieces, Action<Sprite> onDone)
        {
            var cc = scr_System_CentralControl.current;
            if (cc.GetSprite(cacheKey, out var cached))
            {
                onDone?.Invoke(cached);
                yield break;
            }
            if (pieces == null || pieces.Count == 0)
            {
                onDone?.Invoke(SpriteAsset.transparent);
                yield break;
            }

            // Load every unique source image once (reusing CentralControl's sprite/texture cache)
            var loadedTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pieces.Count; i++)
            {
                string imgPath = pieces[i].Image;
                if (string.IsNullOrEmpty(imgPath) || loadedTextures.ContainsKey(imgPath)) continue;

                if (cc.GetSprite(imgPath, out var srcSprite) && srcSprite != null && srcSprite.texture != null)
                {
                    loadedTextures[imgPath] = srcSprite.texture;
                }
                else
                {
                    Texture2D loaded = null;
                    yield return AssetsLoader.LoadTextureCoroutine(imgPath, tex => loaded = tex);
                    if (loaded != null)
                    {
                        var made = cc.MakeSprite(imgPath, loaded);
                        loadedTextures[imgPath] = made != null ? made.texture : loaded;
                    }
                    else
                    {
                        loadedTextures[imgPath] = null;
                    }
                }
            }

            var commands = new List<PortraitSpriteCompositor.DrawCommand>(pieces.Count);
            int w = canvasW;
            int h = canvasH;

            if (tightFit)
            {
                // Pack overlay pieces tightly to their own bounding box (0,0 origin) so SetNativeSize matches actual overlay dimensions
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                bool single = pieces.Count == 1;
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    if (!loadedTextures.TryGetValue(p.Image, out var tex) || tex == null) continue;
                    float pw = p.Dst.width > 0f ? p.Dst.width : (p.Src.width > 0f ? p.Src.width : tex.width);
                    float ph = p.Dst.height > 0f ? p.Dst.height : (p.Src.height > 0f ? p.Src.height : tex.height);
                    float px = single ? 0f : p.Dst.x;
                    float py = single ? 0f : p.Dst.y;
                    if (px < minX) minX = px;
                    if (py < minY) minY = py;
                    if (px + pw > maxX) maxX = px + pw;
                    if (py + ph > maxY) maxY = py + ph;
                }
                if (minX == float.MaxValue)
                {
                    onDone?.Invoke(SpriteAsset.transparent);
                    yield break;
                }
                w = Mathf.Max(1, Mathf.RoundToInt(maxX - minX));
                h = Mathf.Max(1, Mathf.RoundToInt(maxY - minY));

                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    if (!loadedTextures.TryGetValue(p.Image, out var tex) || tex == null) continue;
                    float pw = p.Dst.width > 0f ? p.Dst.width : (p.Src.width > 0f ? p.Src.width : tex.width);
                    float ph = p.Dst.height > 0f ? p.Dst.height : (p.Src.height > 0f ? p.Src.height : tex.height);
                    float px = single ? 0f : (p.Dst.x - minX);
                    float py = single ? 0f : (p.Dst.y - minY);
                    commands.Add(new PortraitSpriteCompositor.DrawCommand
                    {
                        Texture = tex,
                        SrcPixels = p.Src,
                        DstPixels = new Rect(px, py, pw, ph),
                        FlipX = p.FlipX,
                        FlipY = p.FlipY,
                        Opacity = p.Opacity
                    });
                }
            }
            else
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    if (!loadedTextures.TryGetValue(p.Image, out var tex) || tex == null) continue;

                    if (w <= 0) w = p.Src.width > 0f ? Mathf.RoundToInt(p.Src.width) : tex.width;
                    if (h <= 0) h = p.Src.height > 0f ? Mathf.RoundToInt(p.Src.height) : tex.height;

                    commands.Add(new PortraitSpriteCompositor.DrawCommand
                    {
                        Texture = tex,
                        SrcPixels = p.Src,
                        DstPixels = p.Dst,
                        FlipX = p.FlipX,
                        FlipY = p.FlipY,
                        Opacity = p.Opacity
                    });
                }
            }

            Texture2D compositeTex = PortraitSpriteCompositor.Composite(w, h, commands, filterMode);
            Sprite compositeSprite = compositeTex != null ? cc.MakeSprite(cacheKey, compositeTex) : SpriteAsset.transparent;
            onDone?.Invoke(compositeSprite);
        }

        /// <summary>
        /// Splits the recipe into layers for scr_WebpPlayer.PlayComposite: each animated .webp piece is its own layer, consecutive static
        /// pieces between them are composited once into a canvas-size sprite (cached under StaticRunKeyPrefix) and drawn as one layer.
        /// </summary>
        IEnumerator BuildAnimatedRecipeCoroutine(string compositeKey, CompositeRecipe recipe, int canvasW, int canvasH, Action<AnimatedCompositeRecipe> onDone)
        {
            var anim = new AnimatedCompositeRecipe { Key = compositeKey, CanvasWidth = canvasW, CanvasHeight = canvasH, FilterMode = recipe.FilterMode };
            var run = new List<ResolvedPiece>();
            for (int i = 0; i <= recipe.Pieces.Count; i++)
            {
                bool end = i == recipe.Pieces.Count;
                if (!end && !PortraitImageInfo.IsAnimatedWebp(recipe.Pieces[i].Image))
                {
                    run.Add(recipe.Pieces[i]);
                    continue;
                }

                if (run.Count > 0)
                {
                    var sb = new StringBuilder(run.Count * 48);
                    sb.Append(canvasW).Append('x').Append(canvasH).Append(':').Append((int)recipe.FilterMode);
                    AppendPiecesHashInput(sb, run);
                    Sprite runSprite = null;
                    yield return EnsurePiecesSpriteCoroutine(StaticRunKeyPrefix + ComputeFnv1a64Hex(sb.ToString()), canvasW, canvasH, false, recipe.FilterMode,
                        new List<ResolvedPiece>(run), s => runSprite = s);
                    if (runSprite != null && runSprite != SpriteAsset.transparent && runSprite.texture != null)
                        anim.Layers.Add(new AnimatedCompositeLayer { StaticTexture = runSprite.texture });
                    run.Clear();
                }
                if (end) break;

                var p = recipe.Pieces[i];
                anim.Layers.Add(new AnimatedCompositeLayer
                {
                    WebpPath = p.Image,
                    Src = p.Src,
                    Dst = p.Dst,
                    FlipX = p.FlipX,
                    FlipY = p.FlipY,
                    Opacity = p.Opacity,
                    Speed = p.Speed,
                    Loop = p.Loop
                });
            }
            onDone?.Invoke(anim);
        }

        public override IEnumerator DrawPortrait(scr_CharPortraitBox portraitBox, string pathOverride, bool lowPriority = false)
        {
            if (string.IsNullOrEmpty(pathOverride))
            {
                yield return base.DrawPortrait(portraitBox, pathOverride, lowPriority);
                yield break;
            }

            Sprite sprite = null;
            yield return EnsureCompositeSpriteCoroutine(pathOverride, s => sprite = s);

            var recipe = GetRecipe(pathOverride);
            List<PortraitOverlayDraw> overlayDraws = null;
            if (recipe != null && recipe.Overlays != null && recipe.Overlays.Count > 0)
            {
                overlayDraws = new List<PortraitOverlayDraw>(recipe.Overlays.Count);
                for (int i = 0; i < recipe.Overlays.Count; i++)
                {
                    var ov = recipe.Overlays[i];
                    Sprite ovSprite = null;
                    yield return EnsurePiecesSpriteCoroutine(ov.SpriteKey, 0, 0, true, ov.FilterMode, ov.Pieces, s => ovSprite = s);
                    if (ovSprite != null && ovSprite != SpriteAsset.transparent)
                    {
                        overlayDraws.Add(new PortraitOverlayDraw
                        {
                            Sprite = ovSprite,
                            Anchor = ov.Anchor,
                            OffsetX = ov.OffsetX,
                            OffsetY = ov.OffsetY,
                            Scale = ov.Scale
                        });
                    }
                }
            }

            // animated .webp layers: the stack plays in the box's webp slot (the still composite above gives the canvas size and orientation);
            // no slot for it, or a layer that fails to load, falls through to the still draw of the first frames
            if (recipe != null && recipe.Animated && sprite != null && sprite != SpriteAsset.transparent)
            {
                bool landscape = UseLandscape(portraitBox, sprite);
                if (portraitBox.CanPlayAnimatedComposite(landscape))
                {
                    AnimatedCompositeRecipe anim = null;
                    yield return BuildAnimatedRecipeCoroutine(pathOverride, recipe, Mathf.RoundToInt(sprite.rect.width), Mathf.RoundToInt(sprite.rect.height), a => anim = a);
                    if (anim != null)
                    {
                        yield return portraitBox.DrawAnimatedComposite(anim, landscape);
                        if (portraitBox.IsShowingWebp(pathOverride))
                        {
                            portraitBox.currentPortrait = pathOverride;
                            if (!landscape)
                            {
                                portraitBox.UpdateAnchor(this);
                                portraitBox.SetSpriteOverlays(overlayDraws);
                            }
                            portraitBox.NotifyEndDraw();
                            yield break;
                        }
                    }
                }
            }

            if (UseLandscape(portraitBox, sprite))
            {
                portraitBox.HideWebp();
                portraitBox.picture_landscape.sprite = sprite;
                if (portraitBox.spineRect != null) portraitBox.spineRect.gameObject.SetActive(false);
                portraitBox.picture.gameObject.SetActive(false);
                portraitBox.picture_landscape_group.alpha = 1;
                portraitBox.currentPortrait = pathOverride;
            }
            else
            {
                portraitBox.HideWebp();
                portraitBox.picture.sprite = sprite;
                portraitBox.picture.gameObject.SetActive(true);
                if (portraitBox.picture_landscape_group != null) portraitBox.picture_landscape_group.alpha = 0;
                if (portraitBox.spineRect != null) portraitBox.spineRect.gameObject.SetActive(false);
                portraitBox.currentPortrait = pathOverride;
                portraitBox.UpdateAnchor(this);
                portraitBox.SetSpriteOverlays(overlayDraws);
            }
            portraitBox.NotifyEndDraw();
        }

        public override IEnumerator DrawIcon(scr_CharIconBox iconBox, string pathOverride)
        {
            if (string.IsNullOrEmpty(pathOverride))
            {
                yield return base.DrawIcon(iconBox, pathOverride);
                yield break;
            }

            var cc = scr_System_CentralControl.current;
            Sprite sprite = null;

            if (cc.GetSprite(pathOverride, out var cached))
            {
                sprite = cached;
            }
            else if (pathOverride.EndsWith(IconCropSuffix, StringComparison.Ordinal) && pathOverride.StartsWith(CompositeKeyPrefix, StringComparison.Ordinal))
            {
                string baseKey = pathOverride.Substring(0, pathOverride.Length - IconCropSuffix.Length);
                Sprite baseSprite = null;
                yield return EnsureCompositeSpriteCoroutine(baseKey, s => baseSprite = s);

                if (baseSprite != null && baseSprite.texture != null && HasIconCrop)
                {
                    var cropRect = new Rect(icon_crop[0], icon_crop[1], icon_crop[2], icon_crop[3]);
                    var croppedTex = PortraitSpriteCompositor.CropTexture(baseSprite.texture, cropRect, UnityFilterMode);
                    sprite = croppedTex != null ? cc.MakeSprite(pathOverride, croppedTex) : baseSprite;
                }
                else
                {
                    sprite = baseSprite ?? SpriteAsset.transparent;
                }
            }
            else if (pathOverride.StartsWith(CompositeKeyPrefix, StringComparison.Ordinal))
            {
                yield return EnsureCompositeSpriteCoroutine(pathOverride, s => sprite = s);
            }
            else
            {
                Texture2D loaded = null;
                yield return AssetsLoader.LoadTextureCoroutine(pathOverride, tex => loaded = tex);
                sprite = cc.MakeSprite(pathOverride, loaded);
            }

            iconBox.picture.sprite = sprite ?? SpriteAsset.transparent;
            iconBox.picture.SetNativeSize();
            iconBox.picture.rectTransform.anchoredPosition = new Vector2(icon_offset_x, icon_offset_y);
            iconBox.picture.rectTransform.localScale = new Vector3(icon_offset_size, icon_offset_size, icon_offset_size);
        }

        protected bool UseLandscape(scr_CharPortraitBox portraitBox, Sprite sprite)
        {
            if (!CharaPortrait_Image.BoxAcceptsLandscape(portraitBox)) return false;
            switch (image_orientation)
            {
                case ImageOrientation.landscape: return true;
                case ImageOrientation.portrait: return false;
                default: return sprite != null && sprite.rect.width > sprite.rect.height;
            }
        }

        public override void SetPortraitOffsets(float offsetX, float offsetY, float offsetSize)
        {
            if (image_orientation == ImageOrientation.landscape) return;
            if (isGenerated) return;
            Owner?.MarkCustomized();
            this.portrait_offset_x = offsetX;
            this.portrait_offset_y = offsetY;
            this.portrait_offset_size = offsetSize;
        }
    }
}

