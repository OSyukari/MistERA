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
            var current = this;
            for (int depth = 0; depth < 8 && current != null; depth++)
            {
                if (current.serializedBannerBGColor != null) return current.serializedBannerBGColor;
                var next = current.CacheTemplate?.Portrait;
                if (next == null || next == current || next == this) break;
                current = next;
            }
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
            var template = scr_System_Serializer.current?.MasterList?.Character_Bases?.GetByID(portraitBaseIDOverride);
            if (template != null && template.Portrait == this) return null;
            return template;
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
        /// <summary>All selectors must match currently equipped items when the portrait context is captured.</summary>
        public List<ImageSpriteEquipSelector> equip = null;
        /// <summary>Any matching outfit garment, including pieces temporarily taken off.</summary>
        public List<string> outfitTags = null;
        internal bool HasEquipmentCondition => equip?.Count > 0 || outfitTags?.Count > 0;
        /// <summary>
        /// optional second folder (same path rules) merged into this entry, one layer: per variant, this folder's images first, then the
        /// fallback's for the same variant, so a fitting fallback image beats a less specific own one. Gated by this entry's keys.
        /// eg. dress + fallback naked = dress U naked
        /// </summary>
        public string fallback = "";
        /// <summary> the entry is skipped (assets assigned, no matching condition yet, eg. an outfit folder whose garment tag does not exist) </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool disabled = false;

        internal string EquipmentKey(int index) => EquipmentKeyPrefix + path + ":" + index;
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
    /// Character template data only: the icon of every handler generated from useGlobalHandler, used when the character's own
    /// neutral handler has none (eg. an eraOCG face). Ignored until that image exists, so a missing import changes nothing.
    /// Instances read it from their portrait template and never store it.
    /// </summary>
    [JsonIgnore] public string globalHandlerIcon = null;

    /// <summary> Read-only JSON hook for globalHandlerIcon, never written (never in save files) </summary>
    [JsonProperty("globalHandlerIcon")] protected string GlobalHandlerIconJson
    {
        set { globalHandlerIcon = value; }
    }

    /// <summary>
    /// Instance: its portrait template (portraitBaseIDOverride, else Owner's BaseID, else baseTemplateID).
    /// An owner-less preview (InitFromTemplate) uses portraitBaseIDOverride. A template itself has none.
    /// </summary>
    PortraitManager TemplatePortrait()
    {
        var bases = scr_System_Serializer.current?.MasterList?.Character_Bases;
        if (bases == null) return null;
        Character_SerializableBase template = null;
        if (!string.IsNullOrEmpty(portraitBaseIDOverride)) template = bases.GetByID(portraitBaseIDOverride);
        if (template == null && Owner != null) template = bases.GetByID(Owner.BaseID);
        if (template == null && Owner != null && !string.IsNullOrEmpty(Owner.baseTemplateID)) template = bases.GetByID(Owner.baseTemplateID);
        var portrait = template?.Portrait;
        return portrait == this ? null : portrait;
    }

    /// <summary>
    /// Template (no Owner): its own useGlobalHandler. Instance: always its portrait template's (portraitBaseIDOverride, else Owner's BaseID)
    /// </summary>
    [JsonIgnore] public List<GlobalHandlerEntry> GlobalHandlerEntries
    {
        get
        {
            if (Owner == null) return useGlobalHandler ?? _noGlobalHandler;
            return TemplatePortrait()?.useGlobalHandler ?? _noGlobalHandler;
        }
    }

    /// <summary> The icon of a generated handler: the neutral handler's, else globalHandlerIcon when that image exists, else "" </summary>
    string GeneratedIcon()
    {
        string icon = IconPathOf(NeutralHandler);
        if (!string.IsNullOrEmpty(icon)) return icon;
        string shared = (TemplatePortrait() ?? this).globalHandlerIcon;
        return !string.IsNullOrEmpty(shared) && scr_System_Serializer.current?.ImageFileExists(shared) == true ? shared : "";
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

    [JsonIgnore] public string PortraitTemplateID
    {
        get
        {
            if (!string.IsNullOrEmpty(portraitBaseIDOverride)) return portraitBaseIDOverride;
            if (Owner == null) return "";
            var bases = scr_System_Serializer.current?.MasterList?.Character_Bases;
            if (bases != null && !string.IsNullOrEmpty(Owner.BaseID) && bases.GetByID(Owner.BaseID) != null) return Owner.BaseID;
            if (!string.IsNullOrEmpty(Owner.baseTemplateID)) return Owner.baseTemplateID;
            return Owner.BaseID;
        }
    }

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
        ClearSelections();
    }

    void ClearSelections()
    {
        _cache_NeutralPortrait = null;
        _cache_CombatPortrait = null;
        _cache_ActivityPortrait = null;
        _cache_CombatIcon = null;
        _cache_ActivityIcon = null;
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
    // Board previews can exist before any event has needed a physical actor.
    // Give each appearance its own handlers without editing the campaign portrait.
    [NonSerialized] string[] cardOutfit;
    [JsonIgnore] internal bool IsCardPreview => cardOutfit != null;
    [JsonIgnore] bool CardNaked => IsCardPreview && Array.IndexOf(cardOutfit, "naked") >= 0;
    internal PortraitManager CardPreview(string[] outfit)
    {
        var view = new PortraitManager(Owner) { cardOutfit = outfit ?? Array.Empty<string>() };
        view.InitFromTemplate(portraitBaseIDOverride);
        if (serializedData != null)
        {
            view.serializedData = new List<CharaPortrait>(serializedData.Count);
            foreach (var handler in serializedData)
            {
                var copy = handler?.Copy();
                if (copy == null) continue;
                copy.Owner = view;
                copy.RebuildInternal();
                view.serializedData.Add(copy);
            }
        }
        return view;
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
        var control = scr_System_CentralControl.current;
        if (control != null && control.NeedsGlobalPortraitCache(PortraitTemplateID))
            yield return control.CacheGlobalPortraitHandlers(PortraitTemplateID);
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
        if (baseTemplate == null && !string.IsNullOrEmpty(this.Owner.baseTemplateID))
        {
            baseTemplate = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(this.Owner.baseTemplateID);
        }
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
            if (returnvalue == null && !string.IsNullOrEmpty(this.Owner.baseTemplateID))
            {
                returnvalue = scr_System_Serializer.current.MasterList.Character_Bases.GetByID(this.Owner.baseTemplateID);
            }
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

    static bool IsLandscapeOnly(CharaPortrait handler)
    {
        return (handler is CharaPortrait_Image image && image.image_orientation == ImageOrientation.landscape)
            || (handler is CharaPortrait_ImageSprite sprite && sprite.image_orientation == ImageOrientation.landscape);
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
        GetValidPortraitInner(keywords, keywords_target, out handler, out portrait, out icon, box);
    }

    /// <param name="anyBox">PeekHandler: no box filter, images of any orientation count</param>
    /// <param name="forIcon">Exclude landscape-only handlers and return the handler that actually draws the icon.</param>
    protected void GetValidPortraitInner(List<string> keywords, List<string> keywords_target, out CharaPortrait handler, out string portrait, out string icon, scr_CharPortraitBox box = null, bool anyBox = false, bool forIcon = false)
    {
        GetValidPortraitCore(keywords, keywords_target, out handler, out portrait, out icon, out _, box, anyBox, forIcon);
    }

    /// <param name="isFallback">the pick is a fallback: an image handler's fallback path (CharaPortrait_Image.PortraitPath) or the last-handler fallback</param>
    protected void GetValidPortraitCore(List<string> keywords, List<string> keywords_target, out CharaPortrait handler, out string portrait, out string icon, out bool isFallback, scr_CharPortraitBox box = null, bool anyBox = false, bool forIcon = false)
    {
        keywords = GlobalPortraitTemplate.WithStateKeys(WithGlobalEquipmentTags(keywords));
        handler = null;
        portrait = "";
        icon = "";
        isFallback = false;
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
                if (forIcon && IsLandscapeOnly(i)) continue;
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
                bool pathIsFallback = false;
                if (i is CharaPortrait_Image image)
                {
                    portrait = image.PortraitPath(keywords, box, i.isGenerated ? Owner : image.Owner?.Owner, anyBox, out bool stopped, out pathIsFallback);
                    // stopRecursion: no further fallback in this global handler set (the next set, then the original handlers)
                    if (stopped && i.globalSet != null) { stoppedSet = i.globalSet; continue; }
                }
                else portrait = i.PortraitPath(keywords, box);
                var iconSource = i.isGenerated ? NeutralHandler : i;
                // Generated handlers borrow their icon from the original handler. If that handler is
                // landscape-only, continue the normal priority search for a usable icon instead.
                if (forIcon && IsLandscapeOnly(iconSource)) continue;
                icon = i.isGenerated ? GeneratedIcon() : i.IconPath(keywords);
                if (string.IsNullOrEmpty(icon))
                {
                    icon = portrait;
                    if (forIcon && i.isGenerated) iconSource = i;
                }

                if (portrait == "" || icon == "") continue;

                handler = forIcon ? iconSource : i;
                isFallback = pathIsFallback;
                break;
            }
            if (handler == null)
            {   // fallback: the last valid original handler (generated handlers are never the fallback)
                for (int n = portraitPriorityList.Count - 1; n >= 0; n--)
                {
                    var candidate = portraitPriorityList[n];
                    if (candidate == null || !candidate.isValid() || (forIcon && IsLandscapeOnly(candidate))) continue;
                    if (!anyBox && box != null && box.isDuelBox && !candidate.isValidForBox(box)) continue;
                    portrait = candidate.PortraitPath(keywords, box);
                    icon = candidate.IconPath(keywords);
                    if (string.IsNullOrEmpty(icon)) icon = portrait;
                    if (forIcon && string.IsNullOrEmpty(icon)) continue;
                    handler = candidate;
                    isFallback = true;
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
        GetValidPortraitWithHandler(keywords, target, in handler, out portrait, out icon, out _, box);
    }

    /// <param name="isFallback">image handlers: the path is a fallback path (CharaPortrait_Image.PortraitPath)</param>
    protected void GetValidPortraitWithHandler(List<string> keywords, List<string> target, in CharaPortrait handler, out string portrait, out string icon, out bool isFallback, scr_CharPortraitBox box = null)
    {
        isFallback = false;
        keywords = GlobalPortraitTemplate.WithStateKeys(WithGlobalEquipmentTags(keywords));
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

        portrait = handler is CharaPortrait_Image image
            ? image.PortraitPath(keywords, box, handler.isGenerated ? Owner : image.Owner?.Owner, false, out _, out isFallback)
            : handler.PortraitPath(keywords, box);
        icon = handler.isGenerated ? GeneratedIcon() : handler.IconPath(keywords);
        if (string.IsNullOrEmpty(icon)) icon = portrait;
    }

    public void ClearHandlerCache()
    {
        ClearSelections();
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

        if (_cache_ActivityPortrait != null && _cache_ActivityPortrait.isValidForBox(box))
        {
            handler = _cache_ActivityPortrait;
            path = _cache_ActivityPortrait_path;
        }
        else if (!box.isCurrentTargetBox && !box.isCurrentTargetEXBox)
        {
            // Standalone preview box (e.g. CharacterEditor): resolve for this box without mutating shared template caches
            var previewTags = GetOwnerActionTagsByPriority();
            var previewTargetTags = GetOwnerActionTargetTagsByPriority();
            GetValidPortrait(previewTags, previewTargetTags, out handler, out path, out _, box);
            if (Owner == null && path == "" && TryPickTemplateRandomPortrait(out var randHandler, out var randPath, out _))
            {
                handler = randHandler;
                path = randPath;
            }
        }
        else
        {
            if (_cache_NeutralPortrait == null || !_cache_NeutralPortrait.isValidForBox(box))
            {
                tags_neutral = GetOwnerActionTagsByPriority();
                tags_neutral_target = GetOwnerActionTargetTagsByPriority();
                GetValidPortrait(tags_neutral, tags_neutral_target, out _cache_NeutralPortrait, out _cache_NeutralPortrait_path, out _cache_NeutralPortrait_icon, box);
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
            // A duel preview must not replace the current room portrait.
            if (!box.isDuelBox) scr_System_CampaignManager.current.CurrentTargetEXPortrait = box.currentHandler;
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
        if (TryPickTemplateRandomPortrait(out var handler, out var path, out var icon))
        {
            _cache_NeutralPortrait = handler;
            _cache_NeutralPortrait_path = path;
            _cache_NeutralPortrait_icon = icon;
        }
    }

    /// <summary>
    /// One still image for the neutral portrait, without drawing: the neutral handler's image when it is a plain image
    /// handler (including generated ones), else an image from the last handler's random_portrait_folder (the still
    /// fallback of an animated or layered portrait). "" if there is none. For views that show many portraits at once.
    /// Each call may pick another random image, so callers cache the result.
    /// </summary>
    public string StillPortraitPath() => StillPortraitPath(out _);

    public string StillPortraitPath(out CharaPortrait_Image image)
    {
        var none = new List<string>();
        GetValidPortraitInner(none, none, out var handler, out var path, out _, null, true);
        if (!(handler is CharaPortrait_Image) || string.IsNullOrEmpty(path))
            if (!TryPickTemplateRandomPortrait(out handler, out path, out _)) path = "";
        image = handler as CharaPortrait_Image;
        return path;
    }

    bool TryPickTemplateRandomPortrait(out CharaPortrait handler, out string path, out string icon)
    {
        handler = null;
        path = "";
        icon = "";
        var list = portraitPriorityList;
        if (list.Count < 1) return false;
        var image = list[list.Count - 1] as CharaPortrait_Image;
        if (image == null || !image.isValid() || image.random_portrait_folder == "") return false;
        var paths = scr_System_Serializer.current.GetAllImageFilesInFolder(image.random_portrait_folder);
        if (paths.Count < 1) return false;
        handler = image;
        path = Utility.GetRandomElement(paths);
        icon = image.icon_path != "" ? image.icon_path : path;
        return true;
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

    /// <summary>
    /// What gives a worn item a dedicated portrait (wardrobe editor "supported" mark). tags: every valid handler's self context
    /// keys + legacy ImageSprite layer tags, an item with any of them is supported. selectors: ImageSprite tree item selectors,
    /// checked per item with ImageSpriteEquipSelector.MatchesItem (slot / layer / tags).
    /// </summary>
    public void CollectClothingSupport(HashSet<string> tags, List<ImageSpriteEquipSelector> selectors)
    {
        foreach (var portrait in this.ActivePortraits)
        {
            if (portrait == null || !portrait.isValid()) continue;
            var selfKeys = portrait.RequireSelfContextKeys;
            if (selfKeys != null)
                for (int i = 0; i < selfKeys.Count; i++)
                    if (!string.IsNullOrEmpty(selfKeys[i])) tags.Add(selfKeys[i]);
            if (portrait is CharaPortrait_ImageSprite spriteHandler) spriteHandler.CollectClothingSupport(tags, selectors);
        }
    }


    [JsonIgnore] public CharaPortrait _cache_CombatPortrait = null;
    protected string _cache_CombatPortrait_path = "";
    CharaPortrait _cache_CombatIcon;
    string _cache_CombatIcon_path = "";
    public void DrawCombatPortrait(I_StatsManager stats, scr_CharPortraitBox box, bool forceRefresh = false)
    {
        RefreshGeneratedAssetVersion();
        if (_cache_CombatPortrait == null || forceRefresh)
        {
            GetValidPortrait(new List<string>() { "combat" }, null, out _cache_CombatPortrait, out _cache_CombatPortrait_path, out _, box);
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
        if (_cache_CombatIcon == null || forceRefresh)
        {
            tags_combat = new List<string>() { "combat" };
            GetValidPortraitInner(tags_combat, null, out _cache_CombatIcon, out _, out _cache_CombatIcon_path, forIcon: true);
        }
        DrawCachedIcon(box, _cache_CombatIcon, _cache_CombatIcon_path);
    }

    void DrawCachedIcon(scr_CharIconBox box, CharaPortrait handler, string path)
    {
        if (box.currentHandler != handler || box.currentIcon != path)
        {
            box.currentHandler = handler;
            box.currentIcon = path;
            box.Draw(handler.DrawIcon(box, path));
        }
        else if (path != "" && !scr_System_CentralControl.current.GetSprite(path, out _))
        {
            // same icon as before, but its cached sprite lapsed while still on screen - reload it
            box.Draw(handler.DrawIcon(box, path));
        }
    }
    protected CharaPortrait _cache_ActivityPortrait = null;
    protected string _cache_ActivityPortrait_path = "";
    /// <summary> _cache_ActivityPortrait_path is a fallback pick (GetValidPortraitCore isFallback) </summary>
    bool _cache_ActivityPortrait_isFallback = false;
    CharaPortrait _cache_ActivityIcon;
    string _cache_ActivityIcon_path = "";
    bool activityUsesMessageEquipment;

    /// <summary>
    /// A fallback pick of the cached activity handler does not replace its non-fallback selection when the handler is
    /// keepSelectionOverFallback (eg. emotion handler: a kojo without emotion tag keeps the previous emotion image).
    /// A pick from another handler always replaces.
    /// </summary>
    bool KeepsActivitySelection(CharaPortrait newHandler, bool newIsFallback)
    {
        return newIsFallback && !_cache_ActivityPortrait_isFallback && newHandler != null && newHandler == _cache_ActivityPortrait
            && !string.IsNullOrEmpty(_cache_ActivityPortrait_path)
            && newHandler is CharaPortrait_Image image && image.keepSelectionOverFallback;
    }

    /// <summary>
    /// Draws the "current activity" portrait shown in the CurrentTarget box. Tag source depends on the call path:
    /// <br/>- handler != null (a dialogue/message line just fired, eg. from Log_TrySetChara): forces a refresh and adopts
    ///   that message's own SelfPortraitTag/TargetPortraitTag as the new tags_active/tags_active_target pair.
    /// <br/>- handler == null, forceRefresh and useCachedTags (image portrait click): pick again with the cached tags_active/tags_active_target pair.
    /// <br/>- handler == null and forceRefresh (live equipment refresh, tree / sprite click): collect fresh paired tags from the current activity.
    /// <br/>- handler == null, no forced refresh, and tags_active is already populated (left over from a previous handler-driven call, or a
    ///   previous fresh collect below): reuse tags_active/tags_active_target as-is. Does NOT re-collect and does NOT
    ///   wipe the paired target tags - they must survive together, since they describe the same moment.
    /// <br/>- handler == null and tags_active is empty (nothing cached yet, eg. first draw or cache was cleared):
    ///   collect fresh from Owner's currently active job/interaction - self tags via GetOwnerActionTagsByPriority,
    ///   partner tags via GetOwnerActionTargetTagsByPriority.
    /// <br/>An activity portrait refresh invalidates the icon selection so it can use the same context, but
    /// the icon and portrait select their handlers independently.
    /// <br/>KeepsActivitySelection: a same-handler fallback pick keeps the cached image and its tag pair.
    /// </summary>
    protected void DrawActivityPortrait(scr_CharPortraitBox box, I_hasPortrait handler = null, bool forceRefresh = false, bool lowPriority = false, bool useCachedTags = false)
    {
        RefreshGeneratedAssetVersion();
        //Debug.Log($"{Owner.CallName} DrawActivityPortrait");
        forceRefresh = forceRefresh || handler != null;
        if (_cache_ActivityPortrait == null || forceRefresh)
        {
            if (box != null) { box.spriteClickVariant = 0; box.spriteClickValues = null; }
            var prevTags = tags_active;
            var prevTargetTags = tags_active_target;
            bool prevUsesMessageEquipment = activityUsesMessageEquipment;
            if (handler != null)
            {
                tags_active = handler.SelfPortraitTag;
                tags_active_target = handler.TargetPortraitTag;
                activityUsesMessageEquipment = tags_active?.Contains(EquipmentSnapshotKey) == true;
            }
            else if ((forceRefresh && !useCachedTags) || tags_active.Count < 1)
            {
                tags_active = GetOwnerActionTagsByPriority();
                tags_active_target = GetOwnerActionTargetTagsByPriority();
                activityUsesMessageEquipment = false;
            }
            // else: reuse the already-cached tags_active/tags_active_target pair as-is

            GetValidPortraitCore(tags_active, tags_active_target, out var newHandler, out var newPath, out _, out bool newIsFallback, box);
            if (KeepsActivitySelection(newHandler, newIsFallback))
            {
                // keep the cached image with the tags it was picked with (a click picks again from them)
                if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"{Owner?.CallName} DrawActivityPortrait keeps selection [{_cache_ActivityPortrait_path}] over same-handler fallback [{newPath}], ignored tags [{String.Join(" ", tags_active)}]");
                tags_active = prevTags;
                tags_active_target = prevTargetTags;
                // live equipment refresh leaves it false, so it is not repeated on every draw
                if (handler != null) activityUsesMessageEquipment = prevUsesMessageEquipment;
            }
            else
            {
                _cache_ActivityPortrait = newHandler;
                _cache_ActivityPortrait_path = newPath;
                _cache_ActivityPortrait_isFallback = newIsFallback;
                _cache_ActivityIcon = null;
            }
        }
        if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits)
            Debug.Log($"Portrait selection actor={Owner?.RefID} messageEquipment={activityUsesMessageEquipment} handler={_cache_ActivityPortrait?.GetType().Name} selected=[{_cache_ActivityPortrait_path}] displayed=[{box.currentPortrait}]");
        if (box.currentHandler != _cache_ActivityPortrait || box.currentPortrait != _cache_ActivityPortrait_path)
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"{Owner?.CallName} DrawActivityPortrait Tags [{String.Join(" ", tags_active)}] with path {_cache_ActivityPortrait_path}, is same? {box.currentHandler == _cache_ActivityPortrait}");
            box.currentHandler = _cache_ActivityPortrait;
            // tree configs: the cached path may come from another box state (e.g. the box showed another character since);
            // resolve again with this box so its spriteDrawState (debug state panel) matches the draw
            if (_cache_ActivityPortrait is CharaPortrait_ImageSprite treeHandler && treeHandler.tree != null && tags_active != null)
            {
                GetValidPortraitWithHandler(tags_active, tags_active_target, in _cache_ActivityPortrait, out var treePath, out _, box);
                if (!string.IsNullOrEmpty(treePath)) _cache_ActivityPortrait_path = treePath;
            }
            //box.currentPortrait = _cache_ActivityPortrait_path;
            box.Draw(_cache_ActivityPortrait.DrawPortrait(box, _cache_ActivityPortrait_path, lowPriority));
            return;
        }
        else if (box.currentHandler != null && tags_active != null) 
        {
            GetValidPortraitWithHandler(tags_active, tags_active_target, in _cache_ActivityPortrait, out var ppath, out var ipath, out bool pathIsFallback, box);
            if (ppath != "" && ppath != _cache_ActivityPortrait_path && !KeepsActivitySelection(_cache_ActivityPortrait, pathIsFallback))
            {
                _cache_ActivityPortrait_isFallback = pathIsFallback;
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

    internal const string EquipmentSnapshotKey = "portrait_equipment_snapshot";
    const string EquipmentKeyPrefix = "portrait_equipment:";

    internal static bool IsEquipmentSnapshotTag(string tag)
        => tag == EquipmentSnapshotKey || (tag != null && (tag.StartsWith(EquipmentKeyPrefix, StringComparison.Ordinal)
            || tag.StartsWith("naked_", StringComparison.Ordinal)));

    internal void AddGlobalEquipmentTags(List<string> tags)
        => AddGlobalEquipmentTags(tags, GlobalHandlerEntries);

    List<string> WithGlobalEquipmentTags(List<string> tags)
    {
        if (Owner == null || tags?.Contains(EquipmentSnapshotKey) == true) return tags;
        var entries = GlobalHandlerEntries;
        if (!IsCardPreview && !Owner.HasDuelPresentation && !HasEquipmentSelectors(entries)) return tags;
        var result = tags == null ? new List<string>() : new List<string>(tags);
        AddGlobalEquipmentTags(result, entries);
        return result;
    }

    static bool HasEquipmentSelectors(List<GlobalHandlerEntry> entries) => entries.Exists(entry => entry?.HasEquipmentCondition == true);

    internal void InvalidateOutfitPortraits()
    {
        if (GlobalHandlerEntries.Exists(entry => entry?.outfitTags?.Count > 0))
            InvalidateEquipmentPortraits();
    }

    internal void InvalidateEquipmentPortraits()
    {
        var box = scr_System_CampaignManager.current?.CurrentTarget_Box;
        // Layered portraits read equipment directly, independently of global entry gates.
        // A wardrobe change can clear the manager caches before the displayed box refreshes.
        if (!HasEquipmentSelectors(GlobalHandlerEntries)
            && !(_cache_ActivityPortrait is CharaPortrait_ImageSprite)
            && !(_cache_NeutralPortrait is CharaPortrait_ImageSprite)
            && !(_cache_CombatPortrait is CharaPortrait_ImageSprite)
            && !(_cache_ActivityIcon is CharaPortrait_ImageSprite)
            && !(_cache_CombatIcon is CharaPortrait_ImageSprite)
            && !(box != null && box.Portrait == this && box.currentHandler is CharaPortrait_ImageSprite)) return;
        ClearSelections();
        // A multi-slot change can invalidate repeatedly. Detach populated message lists
        // without mutating the original line or allocating again for each slot.
        if (tags_active == null || tags_active.Count != 0) tags_active = new List<string>();
        if (tags_active_target == null || tags_active_target.Count != 0) tags_active_target = new List<string>();
        activityUsesMessageEquipment = false;
        box?.QueueEquipmentRefresh(this);
    }

    void AddGlobalEquipmentTags(List<string> tags, List<GlobalHandlerEntry> entries)
    {
        if (Owner == null || (!IsCardPreview && !Owner.HasDuelPresentation && !HasEquipmentSelectors(entries))) return;
        // A snapshot with no matches still records that equipment was evaluated.
        tags.Add(EquipmentSnapshotKey);
        bool neutral = IsCardPreview ? !CardNaked : ImageSpriteEquipSelector.AssumeNeutralClothing(Owner);
        if (IsCardPreview)
        {
            tags.Add(CardNaked ? "portrait_card_naked" : "portrait_card_clothed");
            tags.AddRange(cardOutfit);
        }
        else if (Owner.HasDuelPresentation) Owner.AppendDuelOutfitTags(tags);
        else if (Owner.Body == null || neutral) return;
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry == null || !entry.HasEquipmentCondition) continue;
            if (entry.equip?.Count > 0 && !entry.equip.All(selector => selector != null &&
                (neutral ? selector.MatchesNeutral() : !IsCardPreview && selector.Matches(Owner.Body)))) continue;
            if (entry.outfitTags?.Count > 0 && !(IsCardPreview
                ? Array.Exists(cardOutfit, entry.outfitTags.Contains)
                : Owner.MatchesPortraitOutfit(entry, entries))) continue;
            tags.Add(entry.EquipmentKey(i));
            if (scr_System_CentralControl.current.LogPrefs.DLog_Portraits)
                Debug.Log($"Portrait equipment match actor={Owner.RefID} folder=[{entry.path}]");
        }
    }

    public List<string> GetOwnerActionTagsByPriority()
    {
        var result = new List<string>();
        if (Owner == null) return result;

        UtilityEX.GetActorTag(ref result, Owner);
        if (IsCardPreview)
        {
            AddGlobalEquipmentTags(result);
            return result;
        }
        // portrait-only bare part keys (naked_torso, naked_lower) - skip when assuming neutral clothing (e.g. CharacterEditor)
        if (Owner.Body != null && !ImageSpriteEquipSelector.AssumeNeutralClothing(Owner))
            result.AddRange(Owner.Body.ExposedPortraitKeys);
        AddGlobalEquipmentTags(result);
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
        if (Owner == null || IsCardPreview) return result;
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
    /// Draws the character icon (world map / room list), using the current portrait context if available,
    /// otherwise collecting live activity tags without overwriting the portrait context.
    /// </summary>
    protected void drawActivityIcon(scr_CharIconBox box)
    {
        RefreshGeneratedAssetVersion();
        if (_cache_ActivityIcon == null)
        {
            var tags = _cache_ActivityPortrait != null ? tags_active : GetOwnerActionTagsByPriority();
            var targetTags = _cache_ActivityPortrait != null ? tags_active_target : GetOwnerActionTargetTagsByPriority();
            GetValidPortraitInner(tags, targetTags, out _cache_ActivityIcon, out _, out _cache_ActivityIcon_path, forIcon: true);
        }
        DrawCachedIcon(box, _cache_ActivityIcon, _cache_ActivityIcon_path);
    }
    public void ActivityClick(scr_CharPortraitBox box = null)
    {
        if (box != null && box.currentlyRunning == null)
        {
            Debug.Log("clicked!");
            if (box.currentHandler is CharaPortrait_ImageSprite treeHandler && treeHandler.tree != null)
            {
                // tree configs: states are picked in the debug state panel (scr_Panel_SexComTarget); a click only refreshes
            }
            else if (box.currentHandler is CharaPortrait_ImageSprite spriteHandler && _cache_ActivityPortrait == spriteHandler && tags_active != null)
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
            // image handlers pick again from the cached tags (another image of the same context); others collect live tags
            DrawActivityPortrait(box, null, true, true, box.currentHandler is CharaPortrait_Image);
           // _cache_ActivityPortrait.Click();
        }
    }

    /// <summary>
    /// Tree configs: redraw the activity portrait in box with its current spriteClickValues (debug state panel).
    /// False when box does not show this manager's tree activity portrait.
    /// </summary>
    public bool RedrawTreeState(scr_CharPortraitBox box)
    {
        if (box == null || !(box.currentHandler is CharaPortrait_ImageSprite treeHandler) || treeHandler.tree == null) return false;
        if (_cache_ActivityPortrait != treeHandler || tags_active == null) return false;
        GetValidPortraitWithHandler(tags_active, tags_active_target, in _cache_ActivityPortrait, out var treePath, out _, box);
        if (string.IsNullOrEmpty(treePath)) return false;
        if (treePath != _cache_ActivityPortrait_path)
        {
            _cache_ActivityPortrait_path = treePath;
            box.Draw(_cache_ActivityPortrait.DrawPortrait(box, _cache_ActivityPortrait_path, true));
        }
        return true;
    }

    public void DrawPortrait(scr_CharPortraitBox box, I_hasPortrait handler = null)
    {
        if (box.isCurrentTargetEXBox) DrawNeutralPortrait(box);
        else if (box.isCurrentTargetBox)
        {
            // A dialogue snapshot can describe an outfit the character has since changed out of.
            bool refreshLiveEquipment = activityUsesMessageEquipment && handler == null
                && scr_System_CampaignManager.current?.CurrentViewMode == ViewMode.View_Room;
            DrawActivityPortrait(box, handler, refreshLiveEquipment);
        }
        else
        {
            DrawNeutralPortrait(box);
        }
    }
    public void DrawIcon(scr_CharIconBox box)
    {
        drawActivityIcon(box);
    }

    /// <summary>
    /// path is the cached activity / combat icon. An ImageSprite icon without icon_crop shares its composite key with the
    /// default-state portrait, so a portrait box must not release it when its portrait moves on (debug state panel steps).
    /// </summary>
    public bool IsIconPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        return (_cache_ActivityIcon != null && path == _cache_ActivityIcon_path)
            || (_cache_CombatIcon != null && path == _cache_CombatIcon_path);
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

        public bool Validate(Character_Trainable c, List<string> portraitTags = null)
        {
            if (!Enable) return false;
            if (charaReq != null)
            {
                if (c == null) return false;
                List<string> tooltip = null;
                if (!CharaReqUtility.Validate(charaReq, ref tooltip, c, out bool hardlock)) return false;
            }
            if (Conditions == null || Conditions.Count < 1) return true;
            foreach(var i in Conditions) if (c == null || !i.Validate(c, portraitTags)) return false;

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
        public bool Validate(Character_Trainable c, List<string> portraitTags = null)
        {
            bool returnVal = true;
            if (requireNaked != "")
            {
                if (portraitTags?.Contains("portrait_card_clothed") == true) return false;
                if (portraitTags?.Contains("portrait_card_naked") != true)
                    returnVal = c.HasDuelPresentation ? c.IsDuelNaked :
                        c.Body.GetRevealingScoreByTag(requireNaked, BodyEquipLayer.None) <= 0;
            }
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
            portraitBox.HideSpine();
            if (portraitBox.picture_landscape_group != null) portraitBox.picture_landscape_group.alpha = 0;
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
        /// <summary>
        /// Activity draw: a fallback pick of this handler (variant without tagsMatch, or the default portrait_path / random_portrait_path)
        /// does not replace a non-fallback image of this handler already selected (PortraitManager.DrawActivityPortrait).
        /// Generated handlers: portrait_global.keepSelectionOverFallback.
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool keepSelectionOverFallback = false;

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
            newEntry.keepSelectionOverFallback = this.keepSelectionOverFallback;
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
        /// Forced landscape needs a landscape slot.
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
                foreach (var i in this.Variants) if (i.IconVariantData != "" && i.IconVariantData.Length > 0 && i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner, tags) ) return i.IconVariantData;
            }
            return icon_path;
        }

        internal override string PortraitPath(List<string> tags)
        {
            if (this.Variants != null)
            {
                if (tags.Count > 0 && scr_System_CentralControl.current.LogPrefs.DLog_Portraits) Debug.Log($"Validating variants with tags {String.Join("|", tags)}");
                // image count first: variants with no images are skipped before the (costlier) tag/chara validation
                foreach (var i in this.Variants) if (i.ImagePaths.Count > 0 && i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner, tags)) return Utility.GetRandomElement(i.ImagePaths);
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
            return PortraitPath(tags, box, character, anyOrientation, out stopped, out _);
        }

        /// <param name="isFallback">the path came from a variant without tagsMatch or the default portrait_path / random_portrait_path</param>
        internal string PortraitPath(List<string> tags, scr_CharPortraitBox box, Character_Trainable character, bool anyOrientation, out bool stopped, out bool isFallback)
        {
            stopped = false;
            isFallback = false;
            bool portraitOnly = !anyOrientation && image_orientation == ImageOrientation.auto && !BoxAcceptsLandscape(box);

            if (this.Variants != null)
            {
                int stopIndex = int.MinValue;
                foreach (var i in this.Variants)
                {
                    if (stopIndex != int.MinValue && i.templateIndex != stopIndex) { stopped = true; return ""; }
                    if (i.ImagePaths.Count == 0 && !i.stopRecursion) continue;
                    if (!i.Validate(tags) || !i.Validate(character, tags)) continue;
                    var paths = portraitOnly ? i.PortraitOnlyImagePaths : i.ImagePaths;
                    if (paths.Count > 0)
                    {
                        isFallback = i.tagsMatch == null || i.tagsMatch.Count < 1;
                        return Utility.GetRandomElement(paths);
                    }
                    if (i.stopRecursion) stopIndex = i.templateIndex;
                }
                if (stopIndex != int.MinValue) { stopped = true; return ""; }
            }
            isFallback = true;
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
                    portraitBox.HideSpine();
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
                    portraitBox.HideSpine();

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
        }

        public override bool isValid() { return !Disable && AssetsAvailable; }

        /// <summary>
        /// Spine uses a 3D SkeletonAnimation MeshRenderer which requires a spineLoader and cannot render inside a
        /// ScreenSpaceOverlay canvas. Return false so selection automatically falls back to the next handler (e.g. fallback image).
        /// </summary>
        public override bool isValidForBox(scr_CharPortraitBox box)
        {
            if (box == null) return true;
            if (box.spineLoader == null) return false;
            var canvas = box.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay) return false;
            return true;
        }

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
                foreach (var i in this.Variants) if (i.IconVariantData != "" && i.IconVariantData.Length > 0 && i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner, tags)) return i.IconVariantData;
            }
            return icon_path;
        }

        internal override string PortraitPath(List<string> tags)
        {
            if (this.Variants != null)
            {
                foreach (var i in this.Variants) if (i.Validate(tags) && i.Validate(Owner == null ? null : Owner.Owner, tags) && i.PortraitVariantData.Count > 0) return Utility.GetRandomElement(i.PortraitVariantData);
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
            /// <summary>Exclusive HP threshold on a 0-100 scale; omitted variants do not check HP.</summary>
            public float? hpBelowPercent = null;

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

            public bool Validate(Character_Trainable c, List<string> portraitTags = null)
            {
                if (!Enable) return false;
                if (hpBelowPercent.HasValue)
                {
                    var hp = c?.Stats?.HP;
                    if (hp == null || hp.ValuePercentile >= hpBelowPercent.Value / 100f) return false;
                }
                if (charaReq != null)
                {
                    if (c == null) return false;
                    List<string> tooltip = null;
                    if (!CharaReqUtility.Validate(charaReq, ref tooltip, c, out bool _)) return false;
                }
                if (Conditions == null || Conditions.Count < 1) return true;
                foreach (var cond in Conditions) if (c == null || !cond.Validate(c, portraitTags)) return false;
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
                    foreach (var cond in Conditions) if (c == null || !cond.Validate(c, tags)) return false;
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
            [JsonConverter(typeof(StringEnumConverter))] public ImageOrientation? image_orientation = null;
            [JsonConverter(typeof(StringEnumConverter))] public SpriteFilterMode? filter_mode = null;
            public Dictionary<string, SpritePiece> sprites = null;
            public List<SpriteLayer> layers = null;
            public ImageSpriteTreeNode tree = null;
            public List<ImageSpriteStateAxis> states = null;
            public List<ImageSpriteStateAxis> overlays = null;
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
        // Preserve the difference between an omitted override and an explicit "auto" when saving or copying.
        [JsonProperty("image_orientation", NullValueHandling = NullValueHandling.Ignore)]
        [JsonConverter(typeof(StringEnumConverter))] ImageOrientation? _imageOrientationOverride;
        [JsonIgnore] ImageOrientation? _externalImageOrientation;
        [JsonIgnore] public ImageOrientation image_orientation
        {
            get => _imageOrientationOverride ?? _externalImageOrientation ?? ImageOrientation.auto;
            set => _imageOrientationOverride = value;
        }
        [JsonConverter(typeof(StringEnumConverter))] public SpriteFilterMode filter_mode = SpriteFilterMode.bilinear;

        /// <summary>Optional reusable named sprite pieces (e.g. imported from an atlas sheet).</summary>
        public Dictionary<string, SpritePiece> sprites = new Dictionary<string, SpritePiece>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Ordered bottom-to-top layers assembled into the final portrait.</summary>
        public List<SpriteLayer> layers = new List<SpriteLayer>();
        /// <summary>Tree config (Docs/Portraits/Plan_ImageSpriteTree.md). When set, layers and click_variant_count are ignored.</summary>
        public ImageSpriteTreeNode tree = null;
        /// <summary>Tree configs: state axes in priority order. Null = one "pose" axis with only "normal".</summary>
        public List<ImageSpriteStateAxis> states = null;
        /// <summary>
        /// Tree configs: overlay axes (expression, face fx, bubble, insets …) independent of the state axes and of each other;
        /// a leaf keys at most one of them and no state axis with it (load warning otherwise).
        /// </summary>
        public List<ImageSpriteStateAxis> overlays = null;

        [JsonIgnore] bool _externalLoaded = false;
        [JsonIgnore] ImageSpriteTreeResolver _treeResolver = null;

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
                _externalImageOrientation = ext.image_orientation;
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
                if (tree == null && ext.tree != null) tree = ext.tree;
                if (states == null && ext.states != null) states = ext.states;
                if (overlays == null && ext.overlays != null) overlays = ext.overlays;
            }
            catch (Exception e)
            {
                Debug.LogError($"CharaPortrait_ImageSprite: failed to load config_path [{config_path}]: {e}");
            }
        }

        /// <summary>
        /// Every image address this config can draw (default_image, sprites table, layers, tree leaves and their states), for
        /// the boot-time source cache pass (AssetsLoader.BuildCompositeSourceCachesCoroutine).
        /// </summary>
        public void CollectSourceImages(HashSet<string> output)
        {
            EnsureExternalConfigLoaded();
            AddImage(default_image, output);
            if (sprites != null) foreach (var kv in sprites) AddPieceImage(kv.Value, output);
            if (layers != null)
            {
                for (int l = 0; l < layers.Count; l++)
                {
                    var variants = layers[l]?.variants;
                    if (variants == null) continue;
                    for (int v = 0; v < variants.Count; v++)
                    {
                        var variant = variants[v];
                        if (variant == null) continue;
                        AddImage(variant.image, output);
                        AddPieceImages(variant.pieces, output);
                    }
                }
            }
            AddTreeImages(tree, output);
        }

        /// <summary>
        /// What this config draws dedicated pieces for (PortraitManager.CollectClothingSupport). Tree configs: equip / equipAny
        /// selectors with itemTags (slot and layer kept, matched per item). Legacy layers configs: layer / layer variant
        /// tagsMatch as plain tags (sprite_* item tags pass through AppendClothingSummaryTags). Excludes are not variants.
        /// </summary>
        public void CollectClothingSupport(HashSet<string> tags, List<ImageSpriteEquipSelector> selectors)
        {
            EnsureExternalConfigLoaded();
            if (tree != null) AddTreeItemSelectors(tree, selectors);
            else if (layers != null)
            {
                for (int l = 0; l < layers.Count; l++)
                {
                    var layer = layers[l];
                    if (layer == null) continue;
                    AddTags(layer.tagsMatch, tags);
                    if (layer.variants == null) continue;
                    for (int v = 0; v < layer.variants.Count; v++)
                        if (layer.variants[v] != null) AddTags(layer.variants[v].tagsMatch, tags);
                }
            }
        }

        static void AddTreeItemSelectors(ImageSpriteTreeNode node, List<ImageSpriteEquipSelector> output)
        {
            if (node == null) return;
            AddItemSelectors(node.equip, output);
            AddItemSelectors(node.equipAny, output);
            if (node.children != null)
                for (int i = 0; i < node.children.Count; i++) AddTreeItemSelectors(node.children[i], output);
        }

        static void AddItemSelectors(List<ImageSpriteEquipSelector> selectors, List<ImageSpriteEquipSelector> output)
        {
            if (selectors == null) return;
            for (int i = 0; i < selectors.Count; i++)
            {
                var s = selectors[i];
                if (s != null && s.itemTags != null && s.itemTags.Count > 0 && !output.Contains(s)) output.Add(s);
            }
        }

        static void AddTags(List<string> tags, HashSet<string> output)
        {
            if (tags == null) return;
            for (int i = 0; i < tags.Count; i++)
                if (!string.IsNullOrEmpty(tags[i])) output.Add(tags[i]);
        }

        static void AddTreeImages(ImageSpriteTreeNode node, HashSet<string> output)
        {
            if (node == null) return;
            AddImage(node.image, output);
            AddPieceImages(node.pieces, output);
            if (node.states != null)
            {
                foreach (var kv in node.states)
                {
                    AddPieceImage(kv.Value, output);
                    AddPieceImages(kv.Value?.pieces, output);
                }
            }
            if (node.children != null)
                for (int i = 0; i < node.children.Count; i++) AddTreeImages(node.children[i], output);
        }

        static void AddPieceImages(List<SpritePiece> pieces, HashSet<string> output)
        {
            if (pieces == null) return;
            for (int i = 0; i < pieces.Count; i++) AddPieceImage(pieces[i], output);
        }

        static void AddPieceImage(SpritePiece piece, HashSet<string> output)
        {
            if (piece != null) AddImage(piece.image, output);
        }

        static void AddImage(string image, HashSet<string> output)
        {
            if (!string.IsNullOrEmpty(image)) output.Add(image);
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
            newEntry._imageOrientationOverride = this._imageOrientationOverride;
            newEntry._externalImageOrientation = this._externalImageOrientation;
            newEntry.filter_mode = this.filter_mode;
            newEntry.sprites = this.sprites;
            newEntry.layers = this.layers;
            newEntry.tree = this.tree;
            newEntry.states = this.states;
            newEntry.overlays = this.overlays;
            newEntry._externalLoaded = this._externalLoaded;
            newEntry._treeResolver = this._treeResolver;
            return newEntry;
        }

        public override bool isValid()
        {
            if (Disable) return false;

            EnsureExternalConfigLoaded();
            return tree != null || (layers != null && layers.Count > 0);
        }

        ImageSpriteTreeResolver GetTreeResolver()
        {
            if (_treeResolver != null || tree == null) return _treeResolver;
            var cc = scr_System_CentralControl.current;
            bool log = cc != null && cc.LogPrefs.DLog_Portraits;
            string label = !string.IsNullOrEmpty(config_path) ? config_path : (Owner?.Owner?.CallName ?? "");
            if (log && layers != null && layers.Count > 0)
                Debug.LogWarning($"CharaPortrait_ImageSprite [{label}]: both tree and layers are set; layers are ignored.");
            _treeResolver = ImageSpriteTreeResolver.Build(tree, states, overlays, label, log);
            return _treeResolver;
        }

        /// <summary>Tree configs: number of state + overlay axes (debug state panel rows); 0 = not a tree config.</summary>
        public int StateAxisCount
        {
            get
            {
                var resolver = tree != null ? GetTreeResolver() : null;
                return resolver != null ? resolver.AxisCount : 0;
            }
        }

        public string StateAxisName(int axis)
        {
            var resolver = GetTreeResolver();
            return resolver != null && axis >= 0 && axis < resolver.AxisCount ? resolver.AxisName(axis) : "";
        }

        /// <summary>Value of axis the box drew last; "" = not drawn by this tree yet.</summary>
        public string StateAxisValue(scr_CharPortraitBox box, int axis)
        {
            var resolver = GetTreeResolver();
            if (resolver == null || box == null) return "";
            int v = resolver.ValueOf(box.spriteDrawState, axis);
            return v >= 0 ? resolver.AxisValue(axis, v) : "";
        }

        /// <summary>
        /// Tree configs: the next (dir 1) or previous (dir -1) value of one axis that the box's last draw supported.
        /// apply = record it in box.spriteClickValues for that axis only (caller redraws). False = no other value.
        /// </summary>
        public bool StepStateAxis(scr_CharPortraitBox box, int axis, int dir, bool apply)
        {
            var resolver = GetTreeResolver();
            if (resolver == null || box == null) return false;
            int v = resolver.StepValue(box.spriteDrawState, axis, dir);
            if (v < 0) return false;
            if (apply)
            {
                if (box.spriteClickValues == null) box.spriteClickValues = new Dictionary<string, string>();
                box.spriteClickValues[resolver.AxisName(axis)] = resolver.AxisValue(axis, v);
            }
            return true;
        }

        public override bool isValidForBox(scr_CharPortraitBox box)
        {
            return image_orientation != ImageOrientation.landscape || CharaPortrait_Image.BoxAcceptsLandscape(box);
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

        static bool HasClothingInSlot(Character_Body body, BodyEquipLayer layer, BodyPartEquipSlot slot,
            string itemTag = null, bool ignorePasties = false)
        {
            if (body?.Body == null) return false;
            foreach (var part in body.Body)
            {
                if (part == null || !part.availableSlots.Contains(slot)) continue;
                if (part.TryGetEquip(out var equipped, layer, slot) &&
                    (itemTag == null || equipped.Tags.Contains(itemTag)) &&
                    (!ignorePasties || !HasAnyItemTag(equipped, PastyItemTags)))
                    return true;
                if (part.TryGetCover(out var covering, layer, slot) &&
                    (itemTag == null || covering.Tags.Contains(itemTag)) &&
                    (!ignorePasties || !HasAnyItemTag(covering, PastyItemTags)))
                    return true;
            }
            return false;
        }

        /// <summary>Item tags that mark any pasty-type equipment (reusable clothing pasties, single-use bandage pasties).</summary>
        static readonly string[] PastyItemTags = { "pasties", "body_equipment_pasty" };
        static readonly string[] PiercingItemTags = { "piercing" };

        /// <summary>
        /// Any item carrying one of itemTags worn in this slot at this layer: body part equip or cover, or an organ
        /// equip (Nipples / Clitoris live on organs, so HasClothingInSlot alone can't see them).
        /// </summary>
        static bool HasTaggedEquipInSlot(Character_Body body, BodyEquipLayer layer, BodyPartEquipSlot slot, string[] itemTags)
        {
            if (body?.Body == null) return false;
            foreach (var part in body.Body)
            {
                if (part == null) continue;
                if (part.availableSlots.Contains(slot))
                {
                    if (part.TryGetEquip(out var equipped, layer, slot) && HasAnyItemTag(equipped, itemTags)) return true;
                    if (part.TryGetCover(out var covering, layer, slot) && HasAnyItemTag(covering, itemTags)) return true;
                }
                if (part.internals == null) continue;
                foreach (var organ in part.internals)
                {
                    if (organ == null || !organ.availableSlots.Contains(slot)) continue;
                    if (organ.TryGetEquip(out var organEquip, layer, slot) && HasAnyItemTag(organEquip, itemTags)) return true;
                }
            }
            return false;
        }

        static bool HasAnyItemTag(Item_Instance item, string[] itemTags)
        {
            var itemTagsList = item?.Tags;
            if (itemTagsList == null) return false;
            for (int i = 0; i < itemTags.Length; i++)
                if (itemTagsList.Contains(itemTags[i])) return true;
            return false;
        }

        /// <summary>Legacy layers configs: clothing summary tags + body state tags.</summary>
        static void AppendSpriteStateTags(Character_Trainable c, List<string> tags)
        {
            AppendClothingSummaryTags(c, tags);
            AppendBodyStateTags(c, tags);
        }

        /// <summary>
        /// Legacy layers configs only: clothing summaries derived from equipment (sprite_*, pasties / piercing flags, outfit names).
        /// Tree configs select equipment directly (slot / layer / visibility / item tag) and never see these.
        /// </summary>
        static void AppendClothingSummaryTags(Character_Trainable c, List<string> tags)
        {
            if (tags.Contains("portrait_card_naked"))
            {
                tags.Add("sprite_naked");
                return;
            }
            if (tags.Contains("portrait_card_clothed") || ImageSpriteEquipSelector.AssumeNeutralClothing(c))
            {
                tags.Add("sprite_has_inner_torso_or_lower");
                tags.Add("portrait_clothes_intact");
                tags.Add("inner_casual");
                tags.Add("sprite_clothed");
                return;
            }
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
                bool hasBra = HasClothingInSlot(body, BodyEquipLayer.Skin, BodyPartEquipSlot.Torso);
                bool hasPanty = HasClothingInSlot(body, BodyEquipLayer.Skin, BodyPartEquipSlot.Lower, ignorePasties: true);
                bool hasInnerClothes = HasClothingInSlot(body, BodyEquipLayer.Inner, BodyPartEquipSlot.Torso) ||
                                       HasClothingInSlot(body, BodyEquipLayer.Inner, BodyPartEquipSlot.Lower);
                bool hasClothes = clothedTop || clothedBottom || hasInnerClothes;

                if (!anyTop) tags.Add("sprite_top_bare");
                if (!anyBottom)
                {
                    tags.Add("sprite_bottom_bare");
                    var hairTags = body.GetBodyTrait(BodyTraitUtility.Group_PubicHair)?.tags;
                    if (hairTags != null && (hairTags.Contains(BodyTraitUtility.Tag_PubesSparse) || hairTags.Contains(BodyTraitUtility.Tag_PubesDense)))
                        tags.Add("sprite_pubes_present");
                }
                if (hasBra) tags.Add("sprite_has_bra");
                if (hasPanty) tags.Add("sprite_has_panty");
                if (hasInnerClothes) tags.Add("sprite_has_inner_torso_or_lower");
                if (hasClothes)
                {
                    var hp = c.Stats?.HP;
                    tags.Add(hp != null && hp.ValuePercentile < 0.5f ? "portrait_clothes_torn" : "portrait_clothes_intact");
                }
                if (hasBra && HasClothingInSlot(body, BodyEquipLayer.Skin, BodyPartEquipSlot.Torso, "erotic"))
                    tags.Add("skin_erotic_top");
                if (hasPanty && HasClothingInSlot(body, BodyEquipLayer.Skin, BodyPartEquipSlot.Lower, "erotic", ignorePasties: true))
                    tags.Add("skin_erotic_bottom");
                // Pasties: shown whenever the relevant part is equipped with (any) pasty item
                // (clothing pasties "pasties" tag, or the bandage body equipment "body_equipment_pasty" tag).
                // Nipple pasties occupy the same Skin-layer Nipples slot as nipple piercings, so they replace each other.
                if (HasTaggedEquipInSlot(body, BodyEquipLayer.Skin, BodyPartEquipSlot.Nipples, PastyItemTags))
                    tags.Add("nipple_pasties_equipped");
                else if (HasTaggedEquipInSlot(body, BodyEquipLayer.Skin, BodyPartEquipSlot.Nipples, PiercingItemTags))
                {
                    tags.Add("nipple_piercing_equipped");
                    if (!hasBra && !hasClothes) tags.Add("nipple_piercing_visible");
                }
                if (HasTaggedEquipInSlot(body, BodyEquipLayer.Skin, BodyPartEquipSlot.Clitoris, PastyItemTags)
                    || HasTaggedEquipInSlot(body, BodyEquipLayer.Skin, BodyPartEquipSlot.Lower, PastyItemTags))
                    tags.Add("crotch_pasties_equipped");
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
                            || (itemTags != null && (itemTags.Contains("bunny") || itemTags.Contains("bunnygirl") || itemTags.Contains("reverse_bunny")));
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
                            if (itemTags.Contains("erotic"))
                            {
                                var layer = item.Comp_Equippable?.equipLayer;
                                if (layer == BodyEquipLayer.Inner) tags.Add("inner_erotic");
                                if (layer == BodyEquipLayer.Skin && !HasAnyItemTag(item, PastyItemTags))
                                    tags.Add("sprite_skin_erotic_clothing");
                            }

                            for (int ti = 0; ti < itemTags.Count; ti++)
                            {
                                string t = itemTags[ti];
                                if (t == "school_uniform" || t == "leather_shoes" || t == "glasses" || t == "gas_mask" ||
                                    t?.StartsWith("sprite_", StringComparison.Ordinal) == true)
                                    tags.Add(t);
                            }
                        }
                    }
                }

                if (hasInnerClothes && !tags.Contains("inner_erotic"))
                    tags.Add("inner_casual");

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
            }
        }

        /// <summary>Body state tags (traces, fill, toys, pregnancy, mood, climax, ...) used by both legacy and tree configs.</summary>
        static void AppendBodyStateTags(Character_Trainable c, List<string> tags)
        {
            if (c == null) return;

            var body = c.Body;
            if (body != null)
            {
                // Tattoos expose their region tags. Fresh and dried surface traces share the "cum" definition tag.
                foreach (var (holder, t) in body.GetTraces())
                {
                    var traceTags = t.Base?.tags;
                    if (traceTags == null) continue;
                    if (traceTags.Contains("cum"))
                    {
                        if (!tags.Contains("trace_cum")) tags.Add("trace_cum");
                        if (holder.IsSlotVisible(t.slot))
                        {
                            string regionTag = t.slot switch
                            {
                                BodyPartEquipSlot.Face => "trace_cum_face",
                                BodyPartEquipSlot.Torso or BodyPartEquipSlot.Breasts or BodyPartEquipSlot.Nipples => "trace_cum_torso",
                                BodyPartEquipSlot.Lower or BodyPartEquipSlot.Clitoris => "trace_cum_lower",
                                _ => null
                            };
                            if (regionTag != null && !tags.Contains(regionTag)) tags.Add(regionTag);
                        }
                    }
                    for (int ti = 0; ti < traceTags.Count; ti++)
                    {
                        string tt = traceTags[ti];
                        if (!string.IsNullOrEmpty(tt) && tt.StartsWith(TraceUtility.TattooTag, StringComparison.Ordinal) && !tags.Contains(tt))
                            tags.Add(tt);
                    }
                }

                // Futanari / male parts
                if (body.HasMaleParts) tags.Add("has_penis");

                // Internal semen fill, belly inflation, toys, lubrication
                float vFillPct = 0f;
                float aFillPct = 0f;
                bool bellyInflated = false;
                bool lowerBellyExpanded = false;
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

                        bool isWomb = organ.hasTag("womb");
                        bool isGuts = organ.hasTag("guts");
                        bool isVagOrWomb = isWomb || organ.hasTag("vagina");
                        bool isAnal = isGuts || organ.hasTag("anus");
                        bool isStomach = organ.hasTag("stomach");

                        if ((isVagOrWomb || isAnal || isStomach) && organ.isVisiblyExpanded)
                        {
                            bellyInflated = true;
                            if ((isWomb || isGuts) && organ.Parent?.Base?.tags?.Contains("lower") == true)
                                lowerBellyExpanded = true;
                        }

                        if (isVagOrWomb)
                        {
                            if (organ.ContainsCum)
                            {
                                float pct = Mathf.Max(organ.ExpandedCapacityPercentageLiquid, organ.CumVolume > 0f ? 0.25f : 0f);
                                if (pct > vFillPct) vFillPct = pct;
                            }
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
                            if (HasInsertedToy(organ)) aToy = true;
                        }
                        else if (isStomach && organ.ContainsCum)
                        {
                            stomachCum = true;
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
                if (lowerBellyExpanded) tags.Add("lower_belly_expanded");
                if (stomachCum) tags.Add("stomach_cum");
                if (vToy) tags.Add("v_toy");
                if (aToy) tags.Add("a_toy");
                var vaginalEquipment = body.GetEquippedItemOnOrgan("vagina", BodyPartEquipSlot.Vagina);
                if (vaginalEquipment?.Tags?.Contains("body_equipment_egg") == true) tags.Add("v_egg");
                var analEquipment = body.GetEquippedItemOnOrgan("anus", BodyPartEquipSlot.Anus);
                if (analEquipment?.Tags?.Contains("body_equipment_plug") == true) tags.Add("a_plug");
                if (wet) tags.Add("wet");
            }

            // ── Future / Stubbed sprite state tags ──────────────────────────────
            // Wire these up when the corresponding mechanics/clothing items exist:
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
            var stats = c.Debug_StoredStats;
            if (stats != null && stats.Owner != null)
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

        ResolvedOverlay MakeOverlay(List<ResolvedPiece> pieces, PortraitOverlayAnchor anchor, float offsetX, float offsetY, float scale)
        {
            var ovSb = new StringBuilder(pieces.Count * 48);
            ovSb.Append((int)filter_mode);
            AppendPiecesHashInput(ovSb, pieces);
            return new ResolvedOverlay
            {
                SpriteKey = OverlayKeyPrefix + ComputeFnv1a64Hex(ovSb.ToString()),
                Anchor = anchor,
                OffsetX = offsetX,
                OffsetY = offsetY,
                Scale = scale,
                FilterMode = UnityFilterMode,
                Pieces = pieces
            };
        }

        /// <summary>
        /// Tree configs: collect the matched leaves, decide each axis (box panel choices first), and append each leaf's piece
        /// in z order. The decision is written to the box for the debug state panel.
        /// </summary>
        void ResolveTreePieces(List<string> evalTags, Character_Trainable character, scr_CharPortraitBox box,
            List<ResolvedPiece> resolved, ref List<ResolvedOverlay> overlays)
        {
            var resolver = GetTreeResolver();
            if (resolver == null) return;

            var leaves = new List<ImageSpriteTreeNode>(16);
            ImageSpriteDrawState state;
            if (box != null)
            {
                if (box.spriteDrawState == null) box.spriteDrawState = new ImageSpriteDrawState();
                state = box.spriteDrawState;
            }
            else state = new ImageSpriteDrawState();
            resolver.Resolve(evalTags, character, box?.spriteClickValues, leaves, state);

            for (int i = 0; i < leaves.Count; i++)
            {
                var leaf = leaves[i];
                var piece = resolver.PieceFor(leaf, state);
                if (piece == null || piece.none) continue;

                bool isOverlay = leaf.overlay_anchor != PortraitOverlayAnchor.None;
                List<ResolvedPiece> targetList = isOverlay ? new List<ResolvedPiece>(2) : resolved;
                AppendTreePiece(piece, targetList);
                if (isOverlay && targetList.Count > 0)
                {
                    if (overlays == null) overlays = new List<ResolvedOverlay>(4);
                    overlays.Add(MakeOverlay(targetList, leaf.overlay_anchor, leaf.overlay_offset_x, leaf.overlay_offset_y, leaf.overlay_scale));
                }
            }
        }

        void AppendTreePiece(ImageSpriteTreePiece p, List<ResolvedPiece> output)
        {
            if (p.none) return;
            if (p.pieces != null && p.pieces.Count > 0)
            {
                for (int i = 0; i < p.pieces.Count; i++)
                {
                    if (TryResolvePiece(p.pieces[i], out var rp)) output.Add(rp);
                }
                return;
            }
            if (!string.IsNullOrEmpty(p.sprite) || !string.IsNullOrEmpty(p.image) || (p.src != null && p.src.Length >= 4))
            {
                if (TryResolvePiece(p, out var rp)) output.Add(rp);
            }
        }

        string ResolveCompositeKey(List<string> tags, int clickVariant = 0, scr_CharPortraitBox box = null)
        {
            if (!isValid()) return "";

            var character = Owner?.Owner;
            bool useTree = tree != null;
            List<string> evalTags = tags != null ? new List<string>(tags) : new List<string>();
            if (!useTree)
            {
                if (clickVariant > 0) evalTags.Add("portrait_alt");
                if (clickVariant > 1) evalTags.Add("portrait_alt_" + clickVariant);
            }
            if (character != null)
            {
                character.AppendActorTags(evalTags);
                // tree configs select equipment themselves: no clothing summary tags
                if (useTree) AppendBodyStateTags(character, evalTags);
                else AppendSpriteStateTags(character, evalTags);
                Utility.DistinctInPlace(evalTags);
            }
            else if (!useTree)
            {
                AppendClothingSummaryTags(null, evalTags);
            }
            var resolved = new List<ResolvedPiece>(layers != null ? layers.Count : 16);
            List<ResolvedOverlay> overlays = null;

            if (useTree)
            {
                ResolveTreePieces(evalTags, character, box, resolved, ref overlays);
            }
            else
            {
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
                        if (!variant.Validate(evalTags) || !variant.Validate(character, evalTags)) continue;

                        AppendVariantPieces(variant, targetList);
                        if (layer.mode == LayerMatchMode.first) break;
                    }

                    if (isOverlay && targetList.Count > 0)
                    {
                        if (overlays == null) overlays = new List<ResolvedOverlay>(4);
                        overlays.Add(MakeOverlay(targetList, layer.overlay_anchor, layer.overlay_offset_x, layer.overlay_offset_y, layer.overlay_scale));
                    }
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
            return ResolveCompositeKey(tags, box?.spriteClickVariant ?? 0, box);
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

            // Load every unique source image once (reusing CentralControl's texture cache). Missing ones all load at the same time;
            // each is cached on arrival, so the work is kept even when this draw is cancelled. A source may be cut to its visible
            // part (AssetsLoader.LoadCompositeSourceCoroutine): piece rects stay in original-image pixels and are mapped below.
            var loadedSources = new Dictionary<string, LoadedSource>(StringComparer.OrdinalIgnoreCase);
            int pending = 0;
            for (int i = 0; i < pieces.Count; i++)
            {
                string imgPath = pieces[i].Image;
                if (string.IsNullOrEmpty(imgPath) || loadedSources.ContainsKey(imgPath)) continue;

                string sourceKey = SourceKeyPrefix + imgPath;
                if (cc.GetTexture(sourceKey, out var cachedTex))
                {
                    if (!cc.TryGetTextureTrim(sourceKey, out var cachedTrim)) cachedTrim = AssetsLoader.CompositeSourceTrim.Untrimmed(cachedTex);
                    loadedSources[imgPath] = new LoadedSource { Texture = cachedTex, Trim = cachedTrim };
                    continue;
                }
                loadedSources[imgPath] = default;
                pending++;
                cc.StartCoroutine(LoadCompositeSource(imgPath, sourceKey, source =>
                {
                    loadedSources[imgPath] = source;
                    pending--;
                }));
            }
            while (pending > 0) yield return null;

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
                    if (!loadedSources.TryGetValue(p.Image, out var source) || source.Texture == null) continue;
                    float pw = p.Dst.width > 0f ? p.Dst.width : (p.Src.width > 0f ? p.Src.width : source.Trim.FullWidth);
                    float ph = p.Dst.height > 0f ? p.Dst.height : (p.Src.height > 0f ? p.Src.height : source.Trim.FullHeight);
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
                    if (!loadedSources.TryGetValue(p.Image, out var source) || source.Texture == null) continue;
                    float pw = p.Dst.width > 0f ? p.Dst.width : (p.Src.width > 0f ? p.Src.width : source.Trim.FullWidth);
                    float ph = p.Dst.height > 0f ? p.Dst.height : (p.Src.height > 0f ? p.Src.height : source.Trim.FullHeight);
                    float px = single ? 0f : (p.Dst.x - minX);
                    float py = single ? 0f : (p.Dst.y - minY);
                    AddSourceCommand(commands, source, p, new Rect(px, py, pw, ph));
                }
            }
            else
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    if (!loadedSources.TryGetValue(p.Image, out var source) || source.Texture == null) continue;

                    if (w <= 0) w = p.Src.width > 0f ? Mathf.RoundToInt(p.Src.width) : source.Trim.FullWidth;
                    if (h <= 0) h = p.Src.height > 0f ? Mathf.RoundToInt(p.Src.height) : source.Trim.FullHeight;

                    // the compositor's own defaults: dst at its x/y (0 when unset), sized like src (the whole image when unset)
                    float sw = p.Src.width > 0f ? p.Src.width : source.Trim.FullWidth;
                    float sh = p.Src.height > 0f ? p.Src.height : source.Trim.FullHeight;
                    var dst = new Rect(p.Dst.x, p.Dst.y, p.Dst.width > 0f ? p.Dst.width : sw, p.Dst.height > 0f ? p.Dst.height : sh);
                    AddSourceCommand(commands, source, p, dst);
                }
            }

            Texture2D compositeTex = PortraitSpriteCompositor.Composite(w, h, commands, filterMode);
            Sprite compositeSprite = compositeTex != null ? cc.MakeSprite(cacheKey, compositeTex, SpriteMeshType.FullRect) : SpriteAsset.transparent;
            onDone?.Invoke(compositeSprite);
        }

        /// <summary>Composite source textures are cached under their own keys: a cut texture must never reach a plain sprite lookup.</summary>
        const string SourceKeyPrefix = "imgsprite_src:";

        struct LoadedSource
        {
            public Texture2D Texture;
            public AssetsLoader.CompositeSourceTrim Trim;
        }

        /// <summary>One composite source: loaded without a sprite and cached by key. onDone always runs (null texture = not drawable).</summary>
        static IEnumerator LoadCompositeSource(string imgPath, string sourceKey, Action<LoadedSource> onDone)
        {
            var loaded = new LoadedSource();
            try
            {
                yield return AssetsLoader.LoadCompositeSourceCoroutine(imgPath, (tex, trim) => { loaded.Texture = tex; loaded.Trim = trim; });
                // the shared placeholder is drawn but never cached (cache eviction destroys what it holds)
                if (loaded.Texture != null && loaded.Texture != AssetsLoader.PlaceholderTexture)
                    loaded.Texture = scr_System_CentralControl.current.CacheTexture(sourceKey, loaded.Texture, ref loaded.Trim);
            }
            finally
            {
                onDone(loaded);
            }
        }

        /// <summary>
        /// Adds a piece's draw. dst = the piece's full destination as the compositor would place it. A cut source holds only part of its
        /// image: the source rect (original-image pixels) is clipped to that part and moved to texture pixels, and dst shrinks by the same
        /// amount (scaled and mirrored like the draw). A piece entirely outside the visible part drew nothing and is skipped.
        /// </summary>
        static void AddSourceCommand(List<PortraitSpriteCompositor.DrawCommand> commands, LoadedSource source, ResolvedPiece p, Rect dst)
        {
            var tex = source.Texture;
            var trim = source.Trim;
            Rect src = p.Src;
            bool whole = trim.OffsetX == 0 && trim.OffsetY == 0 && trim.FullWidth == tex.width && trim.FullHeight == tex.height;
            if (!whole)
            {
                float sx = p.Src.x, sy = p.Src.y;
                float sw = p.Src.width > 0f ? p.Src.width : trim.FullWidth;
                float sh = p.Src.height > 0f ? p.Src.height : trim.FullHeight;
                float x0 = Mathf.Max(sx, trim.OffsetX), y0 = Mathf.Max(sy, trim.OffsetY);
                float x1 = Mathf.Min(sx + sw, trim.OffsetX + tex.width), y1 = Mathf.Min(sy + sh, trim.OffsetY + tex.height);
                if (sw <= 0f || sh <= 0f || x1 <= x0 || y1 <= y0) return;
                float scaleX = dst.width / sw, scaleY = dst.height / sh;
                float dx = p.FlipX ? dst.x + (sx + sw - x1) * scaleX : dst.x + (x0 - sx) * scaleX;
                float dy = p.FlipY ? dst.y + (sy + sh - y1) * scaleY : dst.y + (y0 - sy) * scaleY;
                src = new Rect(x0 - trim.OffsetX, y0 - trim.OffsetY, x1 - x0, y1 - y0);
                dst = new Rect(dx, dy, (x1 - x0) * scaleX, (y1 - y0) * scaleY);
            }
            commands.Add(new PortraitSpriteCompositor.DrawCommand
            {
                Texture = tex,
                SrcPixels = src,
                DstPixels = dst,
                FlipX = p.FlipX,
                FlipY = p.FlipY,
                Opacity = p.Opacity
            });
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
                portraitBox.HideSpine();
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
                portraitBox.HideSpine();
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
                    sprite = croppedTex != null ? cc.MakeSprite(pathOverride, croppedTex, SpriteMeshType.FullRect) : baseSprite;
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

