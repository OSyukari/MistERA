using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;


/// <summary> Character_Body.GetClothingFit: nothing worn / only fit-tagged garments / anything else </summary>
public enum ClothingFitState { Bare, Fit, Unfit }

public class Character_Body
{
    public int Height = 162;
    public int Weight = 70;

    List<string> _cached_bodyDescriptions = new List<string>();
    List<string> _cached_internalTags = new List<string>();

    // null = rebuild on next read; cleared by EquipItem / UnequipItem / ClearBodyCaches
    List<string> _cached_exposedPortraitKeys = null;
    /// <summary>
    /// Portrait display only: exposedKeyword of every part whose exposed slots carry no coverage (BodyPart_Instance.IsFullyExposed)
    /// and of every organ whose cover slots carry none (organs exist only when the body has them, e.g. penis needs HasMaleParts).
    /// Shared cached list - callers copy (AddRange), never modify.
    /// </summary>
    [JsonIgnore] public List<string> ExposedPortraitKeys
    {
        get
        {
            if (_cached_exposedPortraitKeys == null)
            {
                var keys = new List<string>();
                foreach (var part in Body)
                {
                    var keyword = part.Base?.exposedKeyword;
                    if (!string.IsNullOrEmpty(keyword) && !keys.Contains(keyword) && part.IsFullyExposed()) keys.Add(keyword);
                    foreach (var organ in part.internals)
                    {
                        keyword = organ.Base?.exposedKeyword;
                        if (string.IsNullOrEmpty(keyword) || keys.Contains(keyword)) continue;
                        if (organ.GetRevealingScore(BodyEquipLayer.None) <= 0) keys.Add(keyword);
                    }
                }
                _cached_exposedPortraitKeys = keys;
            }
            return _cached_exposedPortraitKeys;
        }
    }

    // body descriptions are rebuilt on every read (they depend on skills, cycle, equipment, coverage too)
    public void NotifyInternalsContentChange()
    {
    }
    public void NotifyStimulated()
    {
        Stimulated = true;
    }

    /// <summary> one description line per described organ, as currently visible (CharacterDescriptionUtility.BuildBody). Shared list, rebuilt on read </summary>
    [JsonIgnore]
    public List<string> BodyDescription
    {
        get
        {
            GetBodyDescription();
            return _cached_bodyDescriptions;
        }
    }
    /// <summary> short labels of the exposed organs (exposedKojoID text). Shared list, rebuilt on read </summary>
    [JsonIgnore]
    public List<string> BodyRevealingDesriptors { get
        {
            GetBodyDescription();
            return _cached_internalTags;
        } }
    protected void GetBodyDescription()
    {
        _cached_bodyDescriptions.Clear();
        _cached_internalTags.Clear();
        CharacterDescriptionUtility.BuildBody(this, false, _cached_bodyDescriptions, _cached_internalTags);
    }


    List<CombatAction> _alwaysValidActions = null;
    [JsonIgnore]
    public List<CombatAction> AlwaysValidActions
    { get
        {
            if (_alwaysValidActions == null)
            {
                _alwaysValidActions = new List<CombatAction>();
                foreach (var entry in scr_System_Serializer.current.MasterList.CombatActions.AllActions)
                {
                    if (entry.itemRequirement != null && entry.itemRequirement.isActive) continue;
                    if (_alwaysValidActions.Contains(entry)) continue;
                    _alwaysValidActions.Add(entry);
                }
                //Debug.Log($"Initializing alwaysvalidactions, dict count {scr_System_Serializer.current.MasterList.CombatActions.AllActions.Count} self count {_alwaysValidActions.Count}");
            }
            return _alwaysValidActions;
        } }

    [JsonIgnore]
    public Dictionary<I_CombatItem, List<CombatAction>> CombatActions
    { get
        {
            var list = new Dictionary<I_CombatItem, List<CombatAction>>();
            foreach(var i in this.Body)
            {
                foreach(var kvp in i.CombatActions)
                {
                    if (list.ContainsKey(kvp.Key)) continue;
                    list.Add(kvp.Key, kvp.Value);
                }
            }
            return list;
        } }

    public void UpdateTimeMinute(TimeSpan t)
    {
       // _cached_internals_description = false;
        foreach (BodyInternal_Instance i in Internals) i.UpdateTimeMinute(t);
        TickTraces((int)t.TotalMinutes);
    }

    //---- traces (Docs/Body/Plan_BodyTraces.md) ----
    // number of traces on the body, -1 = unknown (recounted on the next tick). Lets trace-free bodies skip the walk.
    [JsonIgnore] int _traceCount = -1;
    public void NotifyTracesChanged() { _traceCount = -1; }

    int CountTraces()
    {
        int n = 0;
        foreach (var part in Body)
        {
            if (part.HasTraces) n += part.Traces.Count;
            foreach (var organ in part.internals) if (organ.HasTraces) n += organ.Traces.Count;
            if (part.artificialInternals != null)
                for (int a = 0; a < part.artificialInternals.Count; a++)
                    if (part.artificialInternals[a].HasTraces) n += part.artificialInternals[a].Traces.Count;
        }
        return n;
    }

    /// <summary> TotalMinutes, not Minutes: whole-hour spans (EndDormantState catch-up) must tick too </summary>
    void TickTraces(int minutes)
    {
        if (minutes <= 0) return;
        if (_traceCount < 0) _traceCount = CountTraces();
        if (_traceCount == 0) return;
        foreach (var part in Body)
        {
            if (part.HasTraces) TraceUtility.Tick(part, minutes);
            foreach (var organ in part.internals) if (organ.HasTraces) TraceUtility.Tick(organ, minutes);
            if (part.artificialInternals != null)
                for (int a = 0; a < part.artificialInternals.Count; a++)
                    if (part.artificialInternals[a].HasTraces) TraceUtility.Tick(part.artificialInternals[a], minutes);
        }
    }

    /// <summary>
    /// The parts next to part in the part tree (BodyPart_Base.childID): the parts listing it as a child and its child parts.
    /// Lower -> torso + both legs; torso -> head, lower, both arms.
    /// </summary>
    public List<BodyPart_Instance> GetConnectedParts(BodyPart_Instance part)
    {
        var result = new List<BodyPart_Instance>();
        if (part == null || part.Base == null) return result;
        foreach (var other in Body)
        {
            if (other == part || other.Base == null) continue;
            bool isChild = part.Base.childID != null && part.Base.childID.Contains(other.Base.ID);
            bool isParent = other.Base.childID != null && other.Base.childID.Contains(part.Base.ID);
            if (isChild || isParent) result.Add(other);
        }
        return result;
    }

    static readonly List<BodyPartEquipSlot> HandSlots = new List<BodyPartEquipSlot>() { BodyPartEquipSlot.Hand };
    /// <summary>True when this body has at least one part or organ exposing the Hand equip slot (humanoids/androids yes; quadrupeds/animals no).</summary>
    [JsonIgnore] public bool HasHand { get { return GetSlotHolders(null, HandSlots).Count > 0; } }

    /// <summary>
    /// CharaReq.requireSlots: the parts / organs carrying any of tags (empty = any) that have any of slots among their own
    /// equip slots (part AvailableSlots: Hand, Feet...; organ AvailableSlots: Mouth, Nipples...).
    /// </summary>
    public List<I_TraceHolder> GetSlotHolders(List<string> tags, List<BodyPartEquipSlot> slots)
    {
        var result = new List<I_TraceHolder>();
        if (slots == null || slots.Count < 1) return result;
        bool anyTag = tags == null || tags.Count < 1;
        foreach (var part in Body)
        {
            if (part.Base == null) continue;
            if ((anyTag || Utility.ListContainsLoose(part.Base.tags, tags)) && part.availableSlots.Exists(slots.Contains)) result.Add(part);
            foreach (var organ in part.internals)
            {
                if ((anyTag || organ.hasAnyTag(tags)) && organ.availableSlots.Exists(slots.Contains)) result.Add(organ);
            }
        }
        return result;
    }

    /// <summary>
    /// minRevealingScore with CharaReq.requireSlots: per tag, the most covered of its slot-matched parts / organs (part: the
    /// required slots' own coverage, organ: its coverage); a tag without a slot match keeps its whole-tag coverage
    /// (GetRevealingScoreByTag), so a multi-tag requirement still checks its other parts.
    /// </summary>
    public int GetMaxRevealingScoreBySlots(List<string> tags, List<BodyPartEquipSlot> slots, BodyEquipLayer layer = BodyEquipLayer.Skin)
    {
        int score = 0;
        var holders = GetSlotHolders(tags, slots);
        var checkTags = tags != null && tags.Count > 0 ? tags : new List<string>() { null };
        foreach (var tag in checkTags)
        {
            bool matched = false;
            foreach (var h in holders)
            {
                // a part's own tags only (BodyPart_Instance.hasTag also answers for its organs)
                if (tag != null && !(h is BodyPart_Instance p ? p.Base.tags.Contains(tag) : h.hasTag(tag))) continue;
                matched = true;
                if (h is BodyPart_Instance part)
                {
                    foreach (var slot in slots)
                    {
                        if (part.availableSlots.Contains(slot)) score = Math.Max(score, part.GetSlotRevealingScore(slot, layer));
                    }
                }
                else if (h is BodyInternal_Instance organ) score = Math.Max(score, organ.GetRevealingScore(layer));
            }
            if (!matched && tag != null) score = Math.Max(score, GetRevealingScoreByTag(tag, layer));
        }
        return score;
    }

    /// <summary> every trace on the body, the part tree's order (each part, then its organs) </summary>
    public List<(I_TraceHolder holder, TraceInstance trace)> GetTraces(bool visibleOnly = false)
    {
        var result = new List<(I_TraceHolder holder, TraceInstance trace)>();
        foreach (var part in Body) part.GetTraces(result, visibleOnly);
        return result;
    }

    /// <summary> any trace with this definition id or definition tag </summary>
    public bool HasTrace(string idOrTag, bool visibleOnly = false)
    {
        if (string.IsNullOrEmpty(idOrTag)) return false;
        foreach (var (holder, t) in GetTraces(visibleOnly))
        {
            if (t.traceID == idOrTag) return true;
            var def = t.Base;
            if (def != null && def.tags.Contains(idOrTag)) return true;
        }
        return false;
    }

    /// <summary> restroom wipe area: lower body + legs (thighs), with their organs </summary>
    public static readonly List<string> LowerBodyTags = new List<string>() { "lower", "leg" };
    /// <summary> Freshen Up wash area: head, with the mouth </summary>
    public static readonly List<string> HeadTags = new List<string>() { "head" };

    /// <summary> Freshen Up: solid traces off </summary>
    public bool BrushTraces(List<string> bodyTags = null, List<string> report = null) { return CleanTraces(TraceCleanAction.Brush, bodyTags, report); }
    /// <summary> restroom: liquids -> dried marks, solid off </summary>
    public bool WipeTraces(List<string> bodyTags = null, List<string> report = null) { return CleanTraces(TraceCleanAction.Wipe, bodyTags, report); }
    /// <summary> shower: every temporary trace off </summary>
    public bool WashTraces(List<string> bodyTags = null, List<string> report = null) { return CleanTraces(TraceCleanAction.Wash, bodyTags, report); }

    /// <summary> bodyTags filter: a part by its own tags; an organ by its own tags or its part's (lower -> penis / vagina / clit) </summary>
    static bool InArea(BodyPart_Instance part, List<string> bodyTags)
    {
        return part.Base != null && Utility.ListContainsLoose(part.Base.tags, bodyTags);
    }

    /// <summary> bodyTags: only holders in that area (InArea), null / empty = all. report: one line per removed / dried trace </summary>
    bool CleanTraces(TraceCleanAction action, List<string> bodyTags, List<string> report = null)
    {
        bool filter = bodyTags != null && bodyTags.Count > 0;
        bool changed = false;
        foreach (var part in Body)
        {
            bool partInArea = !filter || InArea(part, bodyTags);
            if (part.HasTraces && partInArea) changed = TraceUtility.Clean(part, action, report) || changed;
            foreach (var organ in part.internals)
            {
                if (organ.HasTraces && (partInArea || bodyTags.Exists(organ.hasTag))) changed = TraceUtility.Clean(organ, action, report) || changed;
            }
        }
        return changed;
    }

    /// <summary>
    /// any trace in the area (CleanTraces filter) that this action would remove or dry. Changes nothing.
    /// restroomTrip: skip traces that never send anyone to the restroom (TraceDefinition.triggersRestroomTrip, e.g. sweat)
    /// </summary>
    public bool HasCleanableTraces(TraceCleanAction action, List<string> bodyTags, bool restroomTrip = false)
    {
        bool filter = bodyTags != null && bodyTags.Count > 0;
        foreach (var part in Body)
        {
            bool partInArea = !filter || InArea(part, bodyTags);
            if (part.HasTraces && partInArea && AnyCleanable(part, action, restroomTrip)) return true;
            foreach (var organ in part.internals)
            {
                if (organ.HasTraces && (partInArea || bodyTags.Exists(organ.hasTag)) && AnyCleanable(organ, action, restroomTrip)) return true;
            }
        }
        return false;
    }

    static bool AnyCleanable(I_TraceHolder holder, TraceCleanAction action, bool restroomTrip)
    {
        var list = holder.Traces;
        for (int i = 0; i < list.Count; i++)
        {
            var def = list[i].Base;
            if (def == null || (restroomTrip && !def.triggersRestroomTrip)) continue;
            if (def.OnClean(list[i], action) != TraceCleanResult.Keep) return true;
        }
        return false;
    }

    /// <summary>
    /// What is worn on slots, in layers, for a command's clothing check (COM.clothingFit): Bare = nothing; Fit = every
    /// garment carries one of fitTags; Unfit = anything else.
    /// </summary>
    public ClothingFitState GetClothingFit(List<BodyPartEquipSlot> slots, List<BodyEquipLayer> layers, List<string> fitTags)
    {
        bool any = false;
        if (slots == null || layers == null) return ClothingFitState.Bare;
        foreach (var part in Body)
        {
            if (part == null) continue;
            var own = part.OwnSlots;
            foreach (var slot in slots)
            {
                if (!own.Contains(slot)) continue;
                foreach (var layer in layers)
                {
                    if (part.TryGetEquip(out var item, layer, slot))
                    {
                        any = true;
                        if (!IsFitGarment(item, fitTags)) return ClothingFitState.Unfit;
                    }
                    if (part.TryGetCover(out var cover, layer, slot) && cover != item)
                    {
                        any = true;
                        if (!IsFitGarment(cover, fitTags)) return ClothingFitState.Unfit;
                    }
                }
            }
        }
        return any ? ClothingFitState.Fit : ClothingFitState.Bare;
    }

    static bool IsFitGarment(Item_Instance item, List<string> fitTags)
    {
        return fitTags != null && fitTags.Count > 0 && item.Tags != null && Utility.ListContainsLoose(item.Tags, fitTags);
    }

    /// <summary> summed TraceDefinition.GetDirtiness of every trace a wash would remove (Docs/Body/Plan_InternalFluidFlow.md §8.1) </summary>
    public float BodyDirtiness()
    {
        float sum = 0;
        foreach (var part in Body)
        {
            if (part.HasTraces) sum += Dirtiness(part);
            foreach (var organ in part.internals) if (organ.HasTraces) sum += Dirtiness(organ);
        }
        return sum;
    }

    static float Dirtiness(I_TraceHolder holder)
    {
        float sum = 0;
        var list = holder.Traces;
        for (int i = 0; i < list.Count; i++)
        {
            var def = list[i].Base;
            if (def != null && def.OnClean(list[i], TraceCleanAction.Wash) != TraceCleanResult.Keep) sum += def.GetDirtiness(list[i]);
        }
        return sum;
    }

    /// <summary>
    /// body dirtiness as a room cleaning status, seen by c (Room_Instance.RoomCleanliness's bands): dirtiness *
    /// stats_derived_cleanlinessSensitivity, &lt;= 0 Clean, &lt;= 3 Normal, &lt;= 6 Dirty, else Very_Dirty
    /// </summary>
    public Room_Instance.CleaningStatus BodyCleanliness(Character_Trainable c)
    {
        float sensitivity = c == null ? 1f : c.Stats.GetStatValue("stats_derived_cleanlinessSensitivity");
        // truncated like the room score
        int score = (int)(BodyDirtiness() * sensitivity);
        if (score <= 0) return Room_Instance.CleaningStatus.Clean;
        if (score <= 3) return Room_Instance.CleaningStatus.Normal;
        if (score <= 6) return Room_Instance.CleaningStatus.Dirty;
        return Room_Instance.CleaningStatus.Very_Dirty;
    }
    /// <summary> hourly cum flow between organs (BodyInternal_Instance.FlowCumHourly); runs before the owner's TickWomb </summary>
    public void UpdateTimeHour(TimeSpan t)
    {
        foreach (BodyInternal_Instance i in Internals) i.UpdateTimeHour();
    }
    public void UpdateTimeDay(TimeSpan t)
    {

    }
    //-------------------------
    protected int ownerRefID = -1;
    private Character_Trainable owner = null;
    [JsonIgnore] public Character_Trainable Owner
    {
        get
        {
            if (owner == null && ownerRefID > -1)
            {
                owner = scr_System_CampaignManager.current.FindInstanceByID(ownerRefID);
            }
            return owner;
        }
    }
    //----------------------
    [JsonProperty] private List<BodyPart_Instance> body = null;

    // Preview must not force generation of an uninitialized selection.
    internal bool CanInheritFirst(string id)
    {
        if (body == null || body.Count == 0) return true;
        foreach (var part in body)
            if (part?.internals != null)
                foreach (var organ in part.internals)
                    if (organ != null && organ.sourceItemRef < 0 && organ.baseID == id && organ.CanLoseVirginity)
                        return true;
        return false;
    }

    // Relationship creation can precede body initialization. Never trigger AddMissing here.
    internal void UpdateHistoricalLinks(Character_Trainable participant, bool removing)
    {
        if (body == null) return;
        foreach (var part in body)
        {
            if (part?.internals == null) continue;
            foreach (var organ in part.internals)
            {
                organ?.inheritedFirst?.UpdateLink(participant, removing);
                organ?.inheritedUnaware?.UpdateLink(participant, removing);
            }
        }
    }
    [JsonIgnore] public List<BodyPart_Instance> Body {
        get {
            if (body == null || body.Count < 1) AddMissing();
            return body;
        } }
    //--------------------------
    [JsonIgnore] private List<BodyInternal_Instance> internals = null;
    [JsonIgnore] public List<BodyInternal_Instance> Internals
    {
        get
        {
            if (internals == null || internals.Count < 1)
            {
                internals = new List<BodyInternal_Instance>();
                foreach (BodyPart_Instance b in Body)
                {
                    internals.AddRange(b.internals);
                    if (b.artificialInternals != null && b.artificialInternals.Count > 0)
                        internals.AddRange(b.artificialInternals);
                }
            }
            return internals;
        }
    }
    //----------------------------




    public Character_Body()
    {

    }
    public Character_Body(Character_Trainable c)
    {
        this.ReEstablishParent(c);
    }

    // Stored on the card's temporary body only. The dormant organs live on
    // their original parts so a later reversal preserves their state on load.
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    DuelAnatomy duelAnatomy;

    sealed class DuelAnatomy
    {
        public Humanoid_GenderAppearance appearance;
        public string original, current;
        public List<string> traits;
    }

    public static Character_Body CreateDuelCopy(Character_Trainable owner, Character_Body source)
    {
        if (owner == null || !owner.isTemporaryActor || source?.Owner == null || owner == source.Owner)
            throw new ArgumentException("A duel body requires a separate temporary actor and source body.");

        var settings = UtilityEX.SerializerSettings;
        var copy = JsonConvert.DeserializeObject<Character_Body>(JsonConvert.SerializeObject(source, settings), settings);
        owner.Body = copy;
        owner.wombs.Clear();
        owner.Appearance = source.Owner.Appearance;
        if (copy.body != null)
            foreach (var part in copy.body) part.DetachDuelItems();
        copy.ReEstablishParent(owner);
        var gender = MistEra.Duels.EraDuelRoster.ExactGender(source.Owner);
        copy.duelAnatomy = new DuelAnatomy
        {
            appearance = owner.Appearance, current = gender, original = gender,
            traits = new List<string>(copy.bodyTraits)
        };
        copy.ClearBodyCaches();
        owner.InvalidateActorTags();
        copy.RefreshOwnerTraitStats();
        return copy;
    }

    public void ApplyDuelGender(string gender)
    {
        var state = duelAnatomy;
        if (state == null || Owner == null || Owner.Body != this || !Owner.isTemporaryActor)
            throw new InvalidOperationException("Only a mounted duel body can change duel gender.");
        if (gender != "Male" && gender != "Female" && gender != "Futanari") gender = state.original;
        if (state.current == gender) return;
        state.current = gender;
        Owner.Appearance = DuelAppearance(state);
        bodyTraits.Clear();
        bodyTraits.AddRange(state.traits);
        ClearBodyTraitCache();
        if (gender != state.original && !scr_System_CentralControl.current.isSafeMode)
        {
            bool male = gender != "Female", female = gender != "Male";
            if (male != HasMaleParts)
                BodyTraitUtility.SetInList(bodyTraits, BodyTraitUtility.GetDefault(BodyTraitUtility.Group_Size_P,
                    male ? Humanoid_GenderAppearance.Male : Humanoid_GenderAppearance.Female));
            if (female != HasFemaleParts)
            {
                BodyTraitUtility.SetInList(bodyTraits, BodyTraitUtility.GetDefault(BodyTraitUtility.Group_Size_V, Owner.Appearance));
                BodyTraitUtility.SetInList(bodyTraits, BodyTraitUtility.GetDefault(BodyTraitUtility.Group_Size_B, Owner.Appearance));
            }
            ClearBodyTraitCache();
            FillMissingBodyTraits(Owner, Owner.Appearance);
        }
        if (!scr_System_CentralControl.current.isSafeMode)
        {
            Owner.wombs.Clear();
            foreach (var part in Body) part.ReconcileDuelOrgans();
            NotifyTracesChanged();
        }
        ClearBodyCaches();
        RefreshOwnerTraitStats();
    }

    static Humanoid_GenderAppearance DuelAppearance(DuelAnatomy state) =>
        state.current == state.original ? state.appearance :
        state.current == "Male" ? Humanoid_GenderAppearance.Male : Humanoid_GenderAppearance.Female;

    public void ReEstablishParent(Character_Trainable c)
    {
        this.owner = c;
        this.ownerRefID = c.RefID;
        if (duelAnatomy != null && c.isTemporaryActor) c.Appearance = DuelAppearance(duelAnatomy);

        if (this.body != null) foreach (var i in this.body) i.ReEstablishParent(c);

        // runs on creation and on load, before stats refresh their traits
        FillMissingBodyTraits(c, c.Appearance);
        EnsureHairstyle(c);
    }

    //---hairstyle----
    // per-character copy of the template's default hairstyle. the template is only seed data.
    [JsonProperty] private Hairstyle_Instance hairstyle = null;

    /// <summary> the character's own hairstyle (in-game changes go here) </summary>
    [JsonIgnore] public Hairstyle_Instance Hairstyle { get { return hairstyle; } }

    /// <summary> hairstyle as currently seen: the active outfit's hairstyle override, else the own hairstyle </summary>
    [JsonIgnore] public Hairstyle_Instance EffectiveHairstyle
    {
        get
        {
            var outfit = Owner?.Wardrobe?.ActiveOutfit;
            if (outfit != null && outfit.hairstyleOverride != null && outfit.hairstyleOverride.GetBase() != null) return outfit.hairstyleOverride;
            return hairstyle;
        }
    }

    /// <summary>
    /// Seed the hairstyle on creation / old saves: the template's default, else a random default hairstyle.
    /// An existing hairstyle is only repaired against the current definitions, never replaced.
    /// </summary>
    protected void EnsureHairstyle(Character_Trainable c)
    {
        if (hairstyle != null)
        {
            hairstyle.Revalidate();
            return;
        }
        var seed = c?.Template?.defaultHairstyle;
        if (seed != null && seed.GetBase() != null)
        {
            hairstyle = seed.Clone();
            hairstyle.Revalidate();
        }
        else
        {
            if (seed != null && !string.IsNullOrEmpty(seed.HairstyleID)) Debug.LogWarning($"{c?.FirstName}: template default hairstyle [{seed.HairstyleID}] not found, using a random default");
            hairstyle = HairstyleUtility.GenerateDefault();
        }
    }

    /// <summary> replace the own hairstyle (a copy is stored) </summary>
    public void SetHairstyle(Hairstyle_Instance h)
    {
        if (h == null || h.GetBase() == null) return;
        hairstyle = h.Clone();
    }

    /// <summary>
    /// Body trait as currently seen: the active outfit's trait override of that group (display only, traits_BODY groups),
    /// else the body's own trait. Stats and organs always use GetBodyTrait.
    /// </summary>
    public Traits GetEffectiveBodyTrait(string groupID)
    {
        var outfit = Owner?.Wardrobe?.ActiveOutfit;
        if (outfit != null && outfit.bodyTraitOverrides != null)
        {
            foreach (var id in outfit.bodyTraitOverrides)
            {
                var t = BodyTraitUtility.Resolve(id);
                if (t == null || t.Parent == null || t.Parent.ID != groupID) continue;
                if (t.Parent.Type != Trait_Type.Body) continue;
                if (Owner != null && !t.IsValidFor(Owner)) continue;
                return t;
            }
        }
        return GetBodyTrait(groupID);
    }

    //---body traits (traits_BODY / traits_BODY_SEX)----
    // per-character copy of the template's body traits, stored by trait id. the template is only seed data.
    [JsonProperty] private List<string> bodyTraits = new List<string>();
    [JsonIgnore] private List<Traits> _cached_bodyTraits = null;
    [JsonIgnore] private Dictionary<string, Traits> _cached_bodyTraitsByGroup = null;

    void ClearBodyTraitCache()
    {
        _cached_bodyTraits = null;
        _cached_bodyTraitsByGroup = null;
        Owner?.InvalidateActorTags();
    }

    /// <summary>
    /// Resolved body traits. Ids that can't be resolved (e.g. sexual traits in safe mode) are skipped but kept in storage.
    /// </summary>
    [JsonIgnore] public List<Traits> BodyTraits
    {
        get
        {
            if (_cached_bodyTraits == null)
            {
                _cached_bodyTraits = new List<Traits>();
                _cached_bodyTraitsByGroup = new Dictionary<string, Traits>();
                foreach (var id in bodyTraits)
                {
                    var t = BodyTraitUtility.Resolve(id);
                    if (t == null || t.Parent == null) continue;
                    _cached_bodyTraits.Add(t);
                    _cached_bodyTraitsByGroup.TryAdd(t.Parent.ID, t);
                }
            }
            return _cached_bodyTraits;
        }
    }

    public Traits GetBodyTrait(string groupID)
    {
        if (_cached_bodyTraitsByGroup == null) _ = BodyTraits;
        return _cached_bodyTraitsByGroup.TryGetValue(groupID, out var t) ? t : null;
    }
    public bool HasBodyTrait(string traitID) { return bodyTraits.Contains(traitID); }

    [JsonIgnore] public Traits Size_B { get { return GetBodyTrait(BodyTraitUtility.Group_Size_B); } }
    [JsonIgnore] public Traits Size_P { get { return GetBodyTrait(BodyTraitUtility.Group_Size_P); } }
    [JsonIgnore] public Traits Size_V { get { return GetBodyTrait(BodyTraitUtility.Group_Size_V); } }
    [JsonIgnore] public Traits Size_A { get { return GetBodyTrait(BodyTraitUtility.Group_Size_A); } }
    [JsonIgnore] public Traits Sensitivity_B { get { return GetBodyTrait(BodyTraitUtility.Group_Sensitivity_B); } }
    [JsonIgnore] public Traits Sensitivity_M { get { return GetBodyTrait(BodyTraitUtility.Group_Sensitivity_M); } }
    [JsonIgnore] public Traits Sensitivity_C { get { return GetBodyTrait(BodyTraitUtility.Group_Sensitivity_C); } }
    [JsonIgnore] public Traits Sensitivity_V { get { return GetBodyTrait(BodyTraitUtility.Group_Sensitivity_V); } }
    [JsonIgnore] public Traits Sensitivity_A { get { return GetBodyTrait(BodyTraitUtility.Group_Sensitivity_A); } }

    /// <summary>
    /// organ gating: female organs (vagina/womb/urethra/breast). safe mode has no part traits, keep gender appearance
    /// </summary>
    [JsonIgnore] public bool HasFemaleParts
    {
        get
        {
            if (scr_System_CentralControl.current.isSafeMode) return Owner != null && Owner.Template != null && Owner.Template.isFemale;
            var t = Size_V;
            return t != null && t.ID != "trait_Size_V_none";
        }
    }
    /// <summary>
    /// organ gating: male organs (penis). safe mode has no part traits, keep gender appearance
    /// </summary>
    [JsonIgnore] public bool HasMaleParts
    {
        get
        {
            if (scr_System_CentralControl.current.isSafeMode) return Owner != null && Owner.Template != null && Owner.Template.isMale;
            var t = Size_P;
            return t != null && t.ID != "trait_Size_P_none";
        }
    }

    /// <summary>
    /// Drop stored traits that fail their requirements (race keywords / appearance), then fill every body trait
    /// group the body has no entry for: valid template value first, then the valid group default.
    /// Valid existing entries (including in-game changes) are never overwritten. A fresh body also takes the
    /// template's singular body traits. Groups invalid for the character are not filled.
    /// </summary>
    protected void FillMissingBodyTraits(Character_Trainable c, Humanoid_GenderAppearance app)
    {
        if (c == null) return;
        var raceKeywords = new List<string>();
        Trait_Requirement.GetRaceKeywords(c, raceKeywords);

        var groups = new List<scr_Traits_Group>();
        BodyTraitUtility.GetAllBodyGroups(groups);

        // unresolvable ids of groups that aren't loaded (sexual traits in safe mode) are kept;
        // unresolvable ids of a loaded group were removed from the data, drop them so the group gets refilled
        int removed = bodyTraits.RemoveAll(id =>
        {
            var t = BodyTraitUtility.Resolve(id);
            if (t == null)
            {
                if (!groups.Exists(g => id.StartsWith(g.ID + "_"))) return false;
                Debug.Log($"Removing body trait [{id}] from {c.FirstName}: trait no longer exists");
                return true;
            }
            if (t.IsValidFor(raceKeywords, app)) return false;
            Debug.Log($"Removing body trait [{id}] from {c.FirstName}: requirements not met (appearance {app}, race keywords [{string.Join(",", raceKeywords)}])");
            return true;
        });
        bool changed = removed > 0;

        if (groups.Count > 0)
        {
            var seed = new List<Traits>();
            if (c.Template != null) c.Template.GetSeedBodyTraits(seed);
            seed.RemoveAll(t => !t.IsValidFor(raceKeywords, app));

            bool fresh = bodyTraits.Count < 1;
            foreach (var g in groups)
            {
                if (!g.IsValidFor(raceKeywords, app)) continue;
                if (!BodyTraitUtility.IsExclusiveGroup(g))
                {
                    if (!fresh) continue;
                    foreach (var t in seed)
                    {
                        if (t.Parent != g || bodyTraits.Contains(t.ID)) continue;
                        bodyTraits.Add(t.ID);
                        changed = true;
                    }
                    continue;
                }
                if (bodyTraits.Exists(x => BodyTraitUtility.IsInGroup(x, g.ID))) continue;

                var trait = seed.Find(x => x.Parent == g);
                if (trait == null) trait = BodyTraitUtility.GetDefaultValid(g, app, raceKeywords);
                if (trait == null) continue;
                bodyTraits.Add(trait.ID);
                changed = true;
            }
        }
        if (changed) ClearBodyTraitCache();
    }

    /// <summary>
    /// Re-check stored traits after the character's race / race template / appearance changed:
    /// invalid ones are removed and refilled, then stats are refreshed.
    /// </summary>
    public void RevalidateBodyTraits(bool refreshStats = true)
    {
        if (Owner == null) return;
        FillMissingBodyTraits(Owner, Owner.Appearance);
        if (refreshStats) RefreshOwnerTraitStats();
    }

    /// <summary>
    /// Discard the body's traits and copy them again from the template (character editor / debug).
    /// Caller refreshes stats afterwards.
    /// </summary>
    public void ResetBodyTraitsFromTemplate()
    {
        if (Owner == null) return;
        bodyTraits.Clear();
        ClearBodyTraitCache();
        FillMissingBodyTraits(Owner, Owner.Template != null ? Owner.Template.Appearance : Owner.Appearance);
    }

    /// <summary>
    /// Body regenerate (Docs/Body/Plan_BodyRegenerate.md), the body part only - Character_Trainable.RegenerateBody runs the
    /// rest (equipment, contents, pregnancy, stats) around it. Drops every part / organ (their traces go with them), re-reads
    /// height / weight and every body trait from the template, then builds the parts again (AddMissing registers new wombs).
    /// Returns the old organs so their records can be carried over.
    /// </summary>
    public List<BodyInternal_Instance> Regenerate()
    {
        var oldOrgans = new List<BodyInternal_Instance>();
        if (Owner == null) return oldOrgans;
        if (body != null) foreach (var part in body) oldOrgans.AddRange(part.internals);

        if (Owner.Template != null)
        {
            Height = Owner.Template.Height;
            Weight = Owner.Template.Weight;
        }
        ResetBodyTraitsFromTemplate();

        body = null;
        ClearBodyCaches();
        AddMissing();
        NotifyTracesChanged();
        ClimaxStartedThisRound = false;
        Climax = false;
        Cum = false;
        Stimulated = false;
        return oldOrgans;
    }

    /// <summary>
    /// The in-game mutation API for body traits (hair dye, breast growth, sensitivity training...).
    /// Replaces the same-group entry and refreshes the owner's stats. Returns false if the trait was refused
    /// (not a body trait, or requirements not met by the owner).
    /// </summary>
    public bool SetBodyTrait(Traits t, bool refreshStats = true)
    {
        if (t == null || t.Parent == null) return false;
        if (!t.Parent.isBodyTrait)
        {
            Debug.LogError($"SetBodyTrait [{t.ID}] on {Owner?.FirstName}: group [{t.Parent.ID}] is not a body trait group");
            return false;
        }
        if (Owner != null && !t.IsValidFor(Owner))
        {
            Debug.LogWarning($"SetBodyTrait [{t.ID}] on {Owner.FirstName}: requirements not met");
            return false;
        }
        var old = GetBodyTrait(t.Parent.ID);
        if (old == t) return true;
        // organs are only built in AddMissing, so a part appearing/disappearing doesn't add/remove organs yet
        if (t.Parent.ID.StartsWith("trait_Size_") && old != null && (old.ID.EndsWith("_none") != t.ID.EndsWith("_none")))
            Debug.LogWarning($"SetBodyTrait {Owner?.FirstName}: [{old.ID}] -> [{t.ID}] changes part presence, organs are not rebuilt");

        BodyTraitUtility.SetInList(bodyTraits, t);
        ClearBodyTraitCache();
        if (refreshStats) RefreshOwnerTraitStats();
        return true;
    }

    /// <summary>
    /// Remove a body trait. Only meant for singular groups; sorted/unsorted groups always hold one entry.
    /// </summary>
    public void RemoveBodyTrait(Traits t, bool refreshStats = true)
    {
        if (t == null) return;
        if (!bodyTraits.Remove(t.ID)) return;
        ClearBodyTraitCache();
        if (refreshStats) RefreshOwnerTraitStats();
    }

    void RefreshOwnerTraitStats()
    {
        if (Owner == null || Owner.Stats == null) return;
        Owner.Stats.RefreshTraits();
        Owner.Stats.RefreshAllStats(true);
    }

    public void ClearLastInteractedRefs()
    {
        // A frozen body retains stimulation and blockers, never the previous round's narration.
        ClimaxStartedThisRound = false;
        foreach (var organ in Internals) organ.ClearLastInteractedRefs();
        if (!Owner.isTimeStoppedLoose)
        {
            Climax = false;
            Cum = false;
            Stimulated = false;
        }
    }

    public void AddMissing()
    {
        // Debug.Log("Body_AddMissing : baseID [" + Owner.Race.bodyPartRoot + "] refID [" + Owner.RefID + "]");
        if (Owner == null)
        {
            Debug.Log("CHARACTER BODY ADDMISSING OWNER NULL");
            return;
        }
        if (body == null || body.Count < 1 || body.Find(x => x.Base.ID == Owner.Race.bodyPartRoot) == null)
        {

            body = new List<BodyPart_Instance>();
            var bRoot = new BodyPart_Instance();
            bRoot.Initialize(Owner.Race.bodyPartRoot, Owner);

            body.Add(bRoot);
        }
        //Debug.Log("Body_AddMissing : rootNode DisplayName [" + Body.Find(x => x.baseID == Owner.Race.bodyPartRoot).DisplayName + "]");


        List<string> current = new List<string>();
        foreach (BodyPart_Instance i in Body) current.Add(i.Base.ID);

        List<string> newbody = scr_System_Serializer.current.GetByNameOrID_BodyPart_Base(Owner.Race.bodyPartRoot).GetAllChildsID();
        foreach (string s in current) newbody.Remove(s);

        foreach (string s in newbody)
        {
            //if (body.Find(x => x.Base.ID == s) != null) continue;
           // Debug.LogError($"{Owner.FirstName} body addmissing on {s}");
            BodyPart_Instance b = new BodyPart_Instance();
            b.Initialize(s, Owner);
            /*
            if (this.Size_V.ID == "trait_Size_V_none" && b.hasTag("vagina")) { continue; }
            else if (this.Size_A.ID == "trait_Size_A_none" && b.hasTag("anus")) { continue; }
            else if (this.Size_P.ID == "trait_Size_P_none" && b.hasTag("penis")) { continue; }
            else if (this.Size_B.ID == "trait_Size_B_none" && b.hasTag("breast")) { continue; }
            else Body.Add(b);
            */
            body.Add(b);
        }

        body.Sort((x, y) => x.sortOrder.CompareTo(y.sortOrder));


        string sb = "Character " + Owner.FirstName + " Body_AddMissing\n";
        foreach (BodyPart_Instance i in Body)
        {
            sb += i.DisplayName + " || " + i.Tooltip + " [";
            foreach (BodyInternal_Instance j in i.internals)
            {
                sb += " " + j.DisplayName + " ";
            }
            sb += "]\n";
        }
        //Debug.Log(sb);

        foreach (var i in body) i.ReEstablishParent(Owner);
        ClearBodyCaches();
    }

    /// <summary>
    /// The item behind a body slot id: -1 = empty, >= 0 = a registered item (owned by the inventory),
    /// &lt;= -2 = a virtual outfit piece of the owner's wardrobe (unregistered, see Character_Wardrobe).
    /// Every reader of slot ids goes through this, never the global item registry directly.
    /// </summary>
    public Item_Instance ResolveEquip(int id)
    {
        if (id == -1) return null;
        if (id >= 0) return scr_System_CampaignManager.current.FindItemInstanceByID(id);
        return Owner?.Wardrobe?.GetVirtualItem(id);
    }

    public bool IsEquipped(int id)
    {
        if (id == -1) return false;
        foreach (BodyPart_Instance part in Body)
        {
            if (part.IsEquipped(id) || part.GetInternalByEquipRef(id) != null) return true;
        }
        return false;
    }

    /// <summary>
    /// True if EquipItem would put the item on without displacing anything (mirrors EquipItem's slot choice).
    /// Redress only fills such slots, so duplicate clothes never fight over one slot.
    /// </summary>
    public bool CanEquipWithoutReplacing(Item_Instance item)
    {
        if (item == null || item.Comp_Equippable == null) return false;
        if (!item.Comp_Equippable.CanBeWornBy(Owner, out _, explain: false)) return false;
        if (PreviewEquipMain(item, out bool resolvable, out bool replaces))
            return !replaces;
        if (!resolvable)
            foreach (BodyPart_Instance part in Body)
                if (part.PreviewEquip(item, out bool partReplaces)) return !partReplaces;
        return false;
    }

    /// <summary>
    /// True if EquipItem would put the item on but only by displacing another item (its slot is taken).
    /// False when it fits an empty slot, and when the body has no slot for it at all.
    /// </summary>
    public bool IsBlockedByOtherItem(Item_Instance item, bool preserveProtected = false)
    {
        if (item == null || item.Comp_Equippable == null) return false;
        if (!item.Comp_Equippable.CanBeWornBy(Owner, out _, explain: false)) return false;
        if (PreviewEquipMain(item, out bool resolvable, out bool replaces, preserveProtected))
            return replaces;
        if (!resolvable)
            foreach (BodyPart_Instance part in Body)
                if (part.PreviewEquip(item, out bool partReplaces, preserveProtected)) return partReplaces;
        return false;
    }

    /// <summary>EquipItem has a main slot to put this item on (body part or organ), displacement allowed.</summary>
    public bool WouldFit(Item_Instance item)
    {
        if (item == null || item.Comp_Equippable == null) return false;
        if (PreviewEquipMain(item, out bool resolvable, out _))
            return true;
        if (!resolvable)
            foreach (BodyPart_Instance part in Body)
                if (part.PreviewEquip(item, out _)) return true;
        return false;
    }

    internal bool CanReplaceOutfitEquipment(int id)
    {
        if (id <= -2) return false;
        return CanReplaceOutfitEquipment(ResolveEquip(id));
    }

    internal static bool CanReplaceOutfitEquipment(Item_Instance item)
        => item == null || (item.RefID >= 0 && Character_Trainable.CanUnequip(item.Comp_Equippable)
            && string.IsNullOrEmpty(item.Comp_Equippable.UnequipEventID));

    internal bool CanFitOutfitMainSlots(Item_Instance item, Dictionary<string, int> slots)
    {
        var comp = item.Comp_Equippable;
        if (slots == null || comp.equipSlot.Count == 0) return false;
        foreach (var slot in comp.equipSlot)
        {
            string key = comp.equipLayer.ToString() + "||" + slot.ToString();
            if (!slots.TryGetValue(key, out int id) || (id != item.RefID && !CanReplaceOutfitEquipment(id))) return false;
        }
        return true;
    }

    readonly struct MainSlotCarrier
    {
        public readonly BodyPart_Instance Part;
        public readonly BodyInternal_Instance Organ;
        public MainSlotCarrier(BodyPart_Instance part) { Part = part; Organ = null; }
        public MainSlotCarrier(BodyInternal_Instance organ) { Part = null; Organ = organ; }
        public int GetRef(string key) => Part != null ? Part.GetMainRef(key) : Organ.GetMainRef(key);
        public void SetRef(string key, int itemRefID, ItemComponent_Equippable comp)
        {
            if (Part != null) Part.SetMainRef(key, itemRefID);
            else Organ.SetMainRef(key, itemRefID, comp);
        }
    }

    /// <summary>
    /// The body parts, else biological organs, carrying this "Layer||Slot" main key. catchesLoad (the item has
    /// ItemComponent_Contents - a condom): a worn strap-on that ejaculates carries it too when nothing else does.
    /// </summary>
    List<MainSlotCarrier> CollectMainSlotCarriers(string key, bool catchesLoad, BodyInternal_Instance targetOrgan = null)
    {
        var carriers = new List<MainSlotCarrier>();
        foreach (BodyPart_Instance part in Body)
            if (part.HasMainKey(key)) carriers.Add(new MainSlotCarrier(part));
        if (carriers.Count == 0)
        {
            if (targetOrgan != null && !targetOrgan.IsArtificial && targetOrgan.HasMainKey(key))
                carriers.Add(new MainSlotCarrier(targetOrgan));
            else
            {
                foreach (BodyPart_Instance part in Body)
                    for (int o = 0; o < part.internals.Count; o++)
                        if (part.internals[o].HasMainKey(key)) carriers.Add(new MainSlotCarrier(part.internals[o]));
            }
        }
        if (carriers.Count == 0 && catchesLoad)
        {
            foreach (BodyPart_Instance part in Body)
            {
                if (part.artificialInternals == null) continue;
                for (int o = 0; o < part.artificialInternals.Count; o++)
                {
                    var organ = part.artificialInternals[o];
                    if (organ != null && organ.CumVolume > 0 && organ.HasMainKey(key)) carriers.Add(new MainSlotCarrier(organ));
                }
            }
        }
        return carriers;
    }

    /// <summary>
    /// Some body part / organ carries every main slot of this item (as equipping it would resolve them, ignoring what is
    /// worn there now): e.g. a condom needs a penis - natural, or a worn strap-on that ejaculates.
    /// </summary>
    public bool HasMainSlotsFor(Item_Base itemBase)
    {
        var eq = itemBase?.GetCompTemplateByID("ItemComponent_Equippable")?.comp_Equippable;
        if (eq == null || eq.equipSlot == null || eq.equipSlot.Count == 0) return false;
        bool catchesLoad = itemBase.GetCompTemplateByID("ItemComponent_Contents")?.comp_Contents != null;
        foreach (var slot in eq.equipSlot)
            if (CollectMainSlotCarriers(eq.equipLayer.ToString() + "||" + slot.ToString(), catchesLoad).Count == 0) return false;
        return true;
    }

    /// <summary>
    /// Every equipSlot key of the item with the body parts or biological organs carrying it, first part first (left-first,
    /// like the legacy per-part loop for Hand / Thigh pairs). Supports items spanning body parts and organs (e.g. double
    /// strap-on: Lower on Pelvis + Vagina on Vagina). keys[i] is claimed on candidates[i]; duplicate slots resolve once.
    /// </summary>
    bool TryResolveMainSlots(Item_Instance item, out List<string> keys, out List<List<MainSlotCarrier>> candidates,
        BodyInternal_Instance targetOrgan = null)
    {
        keys = null;
        candidates = null;
        var comp = item.Comp_Equippable;
        if (comp == null || comp.equipSlot == null || comp.equipSlot.Count == 0) return false;
        var seen = new HashSet<string>();
        keys = new List<string>(comp.equipSlot.Count);
        candidates = new List<List<MainSlotCarrier>>(comp.equipSlot.Count);
        foreach (var slot in comp.equipSlot)
        {
            string key = comp.equipLayer.ToString() + "||" + slot.ToString();
            if (!seen.Add(key)) continue;
            var carriers = CollectMainSlotCarriers(key, item.Comp_Contents != null, targetOrgan);
            if (carriers.Count == 0) return false;
            keys.Add(key);
            candidates.Add(carriers);
        }
        return keys.Count > 0;
    }

    /// <summary>
    /// Mirrors EquipMainSlots without changing anything: every main slot is free, already the item's, or holds an item
    /// that could come off. resolvable = every slot lives on a body part or organ; replaces = at least one slot would
    /// displace another item.
    /// </summary>
    bool PreviewEquipMain(Item_Instance item, out bool resolvable, out bool replaces, bool preserveProtected = false)
    {
        replaces = false;
        var eqComp = item?.Comp_Equippable;
        if (eqComp != null && eqComp.InsertIntoInternal && eqComp.equipSlot.Count == 1)
        {
            var slot = eqComp.equipSlot[0];
            foreach (var organ in Internals)
            {
                if (organ.canContain && organ.availableSlots.Contains(slot))
                {
                    resolvable = true;
                    return true;
                }
            }
        }
        resolvable = TryResolveMainSlots(item, out var keys, out var candidates);
        if (!resolvable) return false;
        bool fits = false;
        for (int i = 0; i < keys.Count; i++)
        {
            bool keyFits = false;
            for (int c = 0; c < candidates[i].Count; c++)
            {
                int occupant = candidates[i][c].GetRef(keys[i]);
                if (occupant == -1 || occupant == item.RefID || (BodyPart_Instance.SimulatedOff != null && BodyPart_Instance.SimulatedOff.Contains(occupant))) { keyFits = true; break; }
                if (preserveProtected && !CanReplaceOutfitEquipment(occupant)) continue;
                keyFits = true;
                replaces = true;
                break;
            }
            if (!keyFits) return false;
            fits = true;
        }
        return fits;
    }

    /// <summary>
    /// Equips the item into its main slots on the resolved body parts / organs (a leotard spans Torso + Lower; a double
    /// strap-on spans Lower on Pelvis + Vagina on the vagina organ). Multi-slot items are all-or-nothing: a slot that
    /// can't be claimed rolls the whole item back off. Displaced items are unequipped first.
    /// </summary>
    bool EquipMainSlots(Item_Instance item, List<string> keys, List<List<MainSlotCarrier>> candidates, bool preserveProtected)
    {
        // no-mutation pass: every key needs a slot that is free, ours, or allowed to come off
        for (int i = 0; i < keys.Count; i++)
            if (!HasViableMainSlot(item, keys[i], candidates[i], preserveProtected)) return false;

        var comp = item.Comp_Equippable;
        bool equipped = false;
        for (int i = 0; i < keys.Count; i++)
        {
            for (int c = 0; c < candidates[i].Count; c++)
            {
                var carrier = candidates[i][c];
                int occupant = carrier.GetRef(keys[i]);
                if (occupant == item.RefID) { equipped = true; break; }
                if (occupant != -1)
                {
                    if (preserveProtected && !CanReplaceOutfitEquipment(occupant)) continue;
                    Owner.UnequipItem(occupant, -1, true);
                    occupant = carrier.GetRef(keys[i]);
                    if (occupant != -1) continue;
                }
                carrier.SetRef(keys[i], item.RefID, comp);
                equipped = true;
                break;
            }
        }
        if (!equipped) return false;
        // all-or-nothing: an item that only got some of its slots is rolled back whole
        for (int i = 0; i < keys.Count; i++)
            if (!candidates[i].Exists(carrier => carrier.GetRef(keys[i]) == item.RefID))
            {
                UnequipItem(item.RefID);
                return false;
            }
        return true;
    }

    /// <summary>A main slot that is free, the item's own, or held by an item allowed to come off.</summary>
    bool HasViableMainSlot(Item_Instance item, string key, List<MainSlotCarrier> candidates, bool preserveProtected)
    {
        for (int c = 0; c < candidates.Count; c++)
        {
            int occupant = candidates[c].GetRef(key);
            if (occupant == -1 || occupant == item.RefID) return true;
            if (!preserveProtected || CanReplaceOutfitEquipment(occupant)) return true;
        }
        return false;
    }

    public bool EquipItem(int itemRefID, int count = 1, bool forceEquip = false, bool preserveProtected = false,
        BodyInternal_Instance target = null)
    {
        Item_Instance item = ResolveEquip(itemRefID);
        if (item == null) return false;

        var comp = item.Comp_Equippable;
        if (comp == null) return false;
        if (!comp.CanBeWornBy(Owner, out _, explain: false)) return false;
        preserveProtected |= itemRefID <= -2 && Owner.Wardrobe?.HasActiveVisitOutfit == true;
        
        //Debug.Log($"Equipping {item.DisplayName} on {Owner.FirstName} with slots [{String.Join("|", comp.equipSlot)}]");
        bool equipped = false;
        if (target == null && comp.InsertIntoInternal && comp.equipSlot.Count == 1)
        {
            var slot = comp.equipSlot[0];
            foreach (var organ in Internals)
            {
                if (!organ.IsArtificial && organ.canContain && organ.availableSlots.Contains(slot))
                {
                    target = organ;
                    break;
                }
            }
        }
        if (target != null && comp.equipSlot.Count <= 1)
        {
            if (!Internals.Contains(target) || target.IsArtificial || !target.PreviewEquip(item, out bool replaces) || replaces) return false;
            equipped = target.EquipItem(item);
            // the part path clears these after its organs; the direct organ path has to do it itself
            if (equipped)
            {
                foreach (BodyPart_Instance part in Body)
                {
                    if (!part.internals.Contains(target)) continue;
                    part.ClearEquipCache();
                    break;
                }
            }
        }
        else if (TryResolveMainSlots(item, out var keys, out var candidates, target))
            // main slots span body parts and/or organs (leotard: Torso + Lower; double strap-on: Lower + Vagina): all-or-nothing transaction
            equipped = EquipMainSlots(item, keys, candidates, preserveProtected);
        else foreach (BodyPart_Instance part in Body)
        {
            if (part.EquipItem(item, forceEquip, preserveProtected))
            {
                equipped = true;
                break;
            }
        }

        if (equipped)
        {
            var slots = new List<BodyPartEquipSlot>(comp.coverSlot);
            if (slots.Count > 0)
            {
                foreach (var part in Body)
                {
                    if (part.EquipItem(item, ref slots, forceEquip, preserveProtected) && slots.Count < 1) break;
                }
            }
            _cached_exposedPortraitKeys = null;
            ReconcileArtificialInternals();
            return true;
        }
        else
        {
            return false;
        }
        
    }



    [JsonProperty] protected bool Climax = false;
    [JsonProperty] protected bool Cum = false;
    [JsonProperty] protected bool Stimulated = false;

    public bool isClimaxing(bool maleOnly = false, bool femaleOnly = false)
    {
        if (maleOnly) return Cum;
        else if (femaleOnly) return Climax;
        else return Cum || Climax;
    }
    public void ClearEquipCaches()
    {
        _equippedItemRefs = null;
        Owner?.ClearRedressCache();
        Owner?.PortraitManager?.InvalidateEquipmentPortraits();
    }
    List<int> _equippedItemRefs = null;
    [JsonIgnore] public List<int> EquippedItemRefs
    {
        get
        {
            if (_equippedItemRefs == null)
            {
                // built locally: the first Body access can run AddMissing -> ClearBodyCaches, which nulls the field mid-build
                var refs = new List<int>();
                foreach (BodyPart_Instance i in this.Body)
                {
                    foreach (int id in i.EquippedRefIDs)
                        if (!refs.Contains(id)) refs.Add(id);
                }
                //Debug.LogError("EQUIPPEDREFS after BODY");
                foreach (BodyInternal_Instance i in this.Internals)
                {
                    foreach (int id in i.EquippedRefIDs)
                        if (!refs.Contains(id)) refs.Add(id);
                }
                _equippedItemRefs = refs;
            }
            return _equippedItemRefs;
        }
    }

    /// <summary>
    /// if bodyTag is not specified, default first ingestmethod bodytag
    /// </summary>
    /// <param name="i"></param>
    /// <param name="bodyTag"></param>
    /// <summary>Read-only check before removing a consumable item from inventory (respects liquid seals).</summary>
    public bool CanConsumeIngestible(Item_Base itemBase, string bodyTag = "")
    {
        if (itemBase == null) return false;
        var ingestTemplate = itemBase.GetCompTemplateByID("ItemComponent_Ingestible")?.comp_Ingestible;
        if (ingestTemplate == null) return false;
        if (scr_System_CentralControl.current.isSafeMode) return true;
        if (string.IsNullOrEmpty(bodyTag) && ingestTemplate.ingestMethod.Count > 0) bodyTag = ingestTemplate.ingestMethod[0].bodyTags;
        if (string.IsNullOrEmpty(bodyTag)) return false;
        bool isLiquid = ingestTemplate.isLiquid;
        for (int idx = 0; idx < Internals.Count; idx++)
        {
            var organ = Internals[idx];
            if (!organ.canContain || !organ.hasTag(bodyTag)) continue;
            if (!isLiquid || !organ.IsLiquidSealed) return true;
        }
        return false;
    }

    public bool ConsumeIngestible(Item_Instance i, string bodyTag = "", bool forcefill = false)
    {
        ItemComponent_Ingestible ingest = i.Comp_Ingestible;
        if (ingest == null) {
            Debug.LogError("ConsumeIngestible instance [" + i.DisplayName + "] has null ingest comp");
            return false;
        }

        if (scr_System_CentralControl.current.isSafeMode)
        { // no organ can ingest, automatically do
            IngestInternal(i);
            if (i.Tags.Contains("food_meal")) Owner.NotifyFoodConsume(i);
            return true;
        }

        if (bodyTag == "" && ingest.ingestMethod.Count > 0) bodyTag = ingest.ingestMethod[0].bodyTags;

        if (bodyTag != "")
        {
            bool isLiquid = BodyInternal_Instance.IsLiquidItem(i);
            var internals = Internals.FindAll(x => x.canContain && x.hasTag(bodyTag) && (!isLiquid || !x.IsLiquidSealed));
            if (internals.Count < 1)
            {
                if (!isLiquid || !Internals.Exists(x => x.canContain && x.hasTag(bodyTag)))
                    Debug.LogError("ConsumeIngestible instance [" + i.DisplayName + "] ingestmethod [" + bodyTag + "] has null internal on " + Owner.FirstName);
                return false;
            }
            else
            {
                var randInternal = Utility.GetRandomElement(internals);
                if (randInternal == null) return false;
                if (!randInternal.Ingest(i, null, forcefill)) return false;
                if (i.Tags.Contains("food_meal")) Owner.NotifyFoodConsume(i);
                return true;
            }
        }
        else
        {
            return false;
        }
        
    }

    protected void IngestInternal(Item_Instance i, ExperienceLog m = null)
    {
        var comp = i.Comp_Ingestible;
        if (comp != null)
        {
            string key = comp.isLiquid ? "ui_entry_memory_description_swallow" : "ui_entry_memory_description_eat";
            if (key != "")
            {
                string memstring = LocalizeDictionary.QueryThenParse(key);
                memstring = memstring.Replace("$itemname$", i.DisplayName).Replace("$amount$", comp.isLiquid ? comp.amount.ToString("F1") : i.Count.ToString());

                var memInst2 = new MemInstance(new List<int>() { Owner.RefID }, new List<string>(), "", -1, -1, false, Memory_Response.Accept, Memory_Attitude.None, memstring);
                Owner.Memory.AddEntry(memInst2, null, -1, true);
            }
        }
        UtilityEX.ApplyOnConsume(this, comp.OnUseEffects);
        scr_System_CampaignManager.current.Unregister(i);
        return;
    }

    public bool HasBodyTag(List<string> list, bool includeArtificial = false)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (!HasBodyTag(list[i], includeArtificial)) return false;
        }
        return true;
    }

    /// <summary>
    /// HasBodyTag results per tag. Biological tags only come from the parts' / biological internals' Base data;
    /// _bodyTagWithArtificialCache also reflects attached artificial organs (strap-on, dildo, onahole). Not saved.
    /// </summary>
    [NonSerialized][JsonIgnore] Dictionary<string, bool> _bodyTagCache = null;
    [NonSerialized][JsonIgnore] Dictionary<string, bool> _bodyTagWithArtificialCache = null;

    /// <summary>Wipe the caches derived from the part list (Internals, HasBodyTag). Call after anything adds / removes /
    /// replaces body parts or their internals.</summary>
    public void ClearBodyCaches()
    {
        internals = null;
        _bodyTagCache?.Clear();
        _bodyTagWithArtificialCache?.Clear();
        _cached_exposedPortraitKeys = null;
        ClearEquipCaches();
        ClearPermissionApplicability();
    }

    /// <summary>
    /// Per permission (PermissionDefinition.Index): 0 = not checked yet, 1 = its charaReq is met, 2 = not met. Its charaReq is
    /// structural only, so a result holds until the body's parts change (ClearBodyCaches) or a womb registers
    /// (Character_Trainable.RegisterWomb). Not saved.
    /// </summary>
    [NonSerialized][JsonIgnore] byte[] _permissionApplicable = null;

    public void ClearPermissionApplicability()
    {
        if (_permissionApplicable != null) Array.Clear(_permissionApplicable, 0, _permissionApplicable.Length);
    }

    /// <summary>The owner meets definition.charaReq (the permission concerns this body at all). Lazily cached.</summary>
    public bool IsPermissionApplicable(PermissionDefinition definition)
    {
        if (definition == null) return false;
        if (definition.charaReq == null) return true;
        if (Owner == null) return false;
        int index = definition.Index;
        int count = scr_System_Serializer.current?.MasterList?.PermissionDefinitions?.list?.Count ?? 0;
        if (index < 0 || index >= count)
        {
            List<string> none = null;
            return CharaReqUtility.Validate(definition.charaReq, ref none, Owner, out _);
        }
        if (_permissionApplicable == null || _permissionApplicable.Length != count) _permissionApplicable = new byte[count];
        if (_permissionApplicable[index] == 0)
        {
            List<string> none = null;
            _permissionApplicable[index] = CharaReqUtility.Validate(definition.charaReq, ref none, Owner, out _) ? (byte)1 : (byte)2;
        }
        return _permissionApplicable[index] == 1;
    }


    public bool HasBodyTag(string s, bool includeArtificial = false)
    {
        if (s == null) return false;
        var cache = includeArtificial
            ? (_bodyTagWithArtificialCache ?? (_bodyTagWithArtificialCache = new Dictionary<string, bool>()))
            : (_bodyTagCache ?? (_bodyTagCache = new Dictionary<string, bool>()));
        if (cache.TryGetValue(s, out bool cached)) return cached;

        bool has = false;
        var parts = Body;
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].hasTag(s, includeArtificial)) { has = true; break; }
        }
        cache[s] = has;
        return has;
    }

    public void UndressAllBy(List<string> tags, BodyEquipLayer layer = BodyEquipLayer.Skin)
    {
        foreach(var tag in tags)
        {
            foreach (BodyPart_Instance b in Body)
            {
                if (b.hasTag(tag))
                {
                    b.UnequipByLayer(layer);
                }
            }
        }
    }

    /// <summary>
    /// Highest coverage score of one slot across all body parts carrying it (BodyEquipLayer.None includes Skin).
    /// Zero allocation.
    /// </summary>
    public int GetMaxSlotRevealingScore(BodyPartEquipSlot slot, BodyEquipLayer layer)
    {
        int score = 0;
        if (Body == null) return score;
        for (int i = 0; i < Body.Count; i++)
        {
            var part = Body[i];
            if (part != null && part.availableSlots.Contains(slot))
                score = Math.Max(score, part.GetSlotRevealingScore(slot, layer));
        }
        return score;
    }

    /// <summary>
    /// Shared visibility decision for equipment worn on an organ (UI, prompt tags, descriptions).
    /// Respects JSON-configured alwaysVisible and concealWhenSlots (all thresholds evaluated from BodyEquipLayer.None,
    /// which includes Skin); falls back to the organ's ordinary coverage score when neither is configured.
    /// </summary>
    public bool IsOrganEquipmentVisible(Item_Instance item, BodyInternal_Instance organ, bool xray = false)
    {
        if (item == null) return false;
        if (xray) return true;
        var comp = item.Comp_Equippable;
        if (comp != null)
        {
            if (comp.AlwaysVisible) return true;
            var concealRules = comp.ConcealWhenSlots;
            if (concealRules != null && concealRules.Count > 0)
            {
                for (int i = 0; i < concealRules.Count; i++)
                {
                    var rule = concealRules[i];
                    if (rule == null || rule.slot == BodyPartEquipSlot.None) continue;
                    if (GetMaxSlotRevealingScore(rule.slot, BodyEquipLayer.None) < rule.minScore) return true;
                }
                return false;
            }
        }
        return organ == null || organ.GetRevealingScore(BodyEquipLayer.None) <= 1;
    }

    /// <summary>Returns the exact Item_Instance equipped on (layer, slot) across organs and body parts, or null.</summary>
    public Item_Instance GetEquippedItemOnSlot(BodyPartEquipSlot slot, BodyEquipLayer layer = BodyEquipLayer.Skin)
    {
        if (Body == null || slot == BodyPartEquipSlot.None) return null;
        for (int i = 0; i < Internals.Count; i++)
        {
            if (Internals[i].TryGetEquip(out var item, layer, slot)) return item;
        }
        for (int i = 0; i < Body.Count; i++)
        {
            if (Body[i].TryGetEquip(out var item, layer, slot)) return item;
        }
        return null;
    }

    /// <summary>Returns the exact Item_Instance equipped on an organ matching organTag (optionally filtered by slot), or null.</summary>
    public Item_Instance GetEquippedItemOnOrgan(string organTag, BodyPartEquipSlot slot = BodyPartEquipSlot.None, BodyEquipLayer layer = BodyEquipLayer.Skin)
    {
        if (string.IsNullOrEmpty(organTag)) return null;
        for (int i = 0; i < Internals.Count; i++)
        {
            var organ = Internals[i];
            if (!organ.hasTag(organTag)) continue;
            if (slot != BodyPartEquipSlot.None)
            {
                if (organ.TryGetEquip(out var item, layer, slot)) return item;
            }
            else
            {
                var slots = organ.availableSlots;
                for (int s = 0; s < slots.Count; s++)
                    if (organ.TryGetEquip(out var item, layer, slots[s])) return item;
            }
        }
        return null;
    }

    public int GetRevealingScoreByTag(string tag, BodyEquipLayer layer = BodyEquipLayer.Skin)
    {
        var i = -1;
        foreach (BodyPart_Instance b in Body)
        {
            i = Math.Max(i, b.GetRevealingScoreByTag(tag, layer));
        }
        return i;
    }

    public int GetMaxRevealingScoreByTags(List<string> tags, BodyEquipLayer layer = BodyEquipLayer.Skin)
    {
        int i = 0;
        foreach (string s in tags)  i = Math.Max(i, GetRevealingScoreByTag(s, layer));
        return i;
    }

    public bool HasEquipByFilter(BodyEquipLayer layer, int revealingScoreFilter = -1)
    {
        foreach (BodyPart_Instance b in Body)
        {
            if (b.HasEquipByFilter(layer, revealingScoreFilter)) return true;
        }
        return false;
    }

    public bool HasEquipByFilter(List<string> tags, BodyEquipLayer layer, int revealingScoreFilter = -1)
    {
        foreach (BodyPart_Instance b in Body)
        {
            foreach (var tag in tags)
            {
                if (b.hasTag(tag) && b.HasEquipByFilter(layer, revealingScoreFilter)) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Slot-based cavity conflict (Plan_SexAutoUndress.md): the occupiesCavity items worn in any of slots, on any organ of
    /// this body - once each.
    /// </summary>
    internal void CollectOccupyingItemsInSlots(List<BodyPartEquipSlot> slots, List<int> result)
    {
        if (slots == null || slots.Count < 1) return;
        var organs = Internals;
        for (int i = 0; i < organs.Count; i++) organs[i].CollectOccupyingItemsInSlots(slots, result);
    }

    /// <summary> the organ slots an item is worn in on this body (e.g. a double strap-on: Vagina), once each </summary>
    internal void CollectOrganSlotsOf(int itemRefID, List<BodyPartEquipSlot> result)
    {
        var organs = Internals;
        for (int i = 0; i < organs.Count; i++) organs[i].CollectSlotsOf(itemRefID, result);
    }

    /// <summary>The organ this item is equipped on (an organ slot such as Penis), or null.</summary>
    public BodyInternal_Instance GetInternalByEquipRef(int itemRefID)
    {
        foreach (BodyPart_Instance part in Body)
        {
            var organ = part.GetInternalByEquipRef(itemRefID);
            if (organ != null) return organ;
        }
        return null;
    }

    public bool UnequipItem(int itemRefID)
    {
        bool returnVal = false;
        foreach (BodyPart_Instance i in Body)
        {
            returnVal = i.UnequipItem(itemRefID) || returnVal;
            //if (returnVal) break;
        }
        _cached_exposedPortraitKeys = null;
        if (returnVal) ReconcileArtificialInternals();
        return returnVal;

    }

    /// <summary>
    /// Validates every worn multi-slot item (e.g. double strap-on: Lower + Vagina) on load; if any required main slot
    /// is missing, unequips the item cleanly so no half-fitted equipment survives load.
    /// </summary>
    public void ReconcileMultiSlotEquipment()
    {
        var refs = new List<int>(EquippedItemRefs);
        for (int i = 0; i < refs.Count; i++)
        {
            int refID = refs[i];
            var item = ResolveEquip(refID);
            var comp = item?.Comp_Equippable;
            if (comp == null || comp.equipSlot == null || comp.equipSlot.Count <= 1) continue;
            bool complete = true;
            for (int s = 0; s < comp.equipSlot.Count; s++)
            {
                string key = comp.equipLayer.ToString() + "||" + comp.equipSlot[s].ToString();
                bool found = false;
                for (int p = 0; p < Body.Count && !found; p++)
                {
                    var part = Body[p];
                    if (part.GetMainRef(key) == refID) { found = true; break; }
                    for (int o = 0; o < part.internals.Count; o++)
                        if (part.internals[o].GetMainRef(key) == refID) { found = true; break; }
                }
                if (!found) { complete = false; break; }
            }
            if (!complete) UnequipItem(refID);
        }
    }

    /// <summary>
    /// Syncs runtime artificialInternals on each BodyPart_Instance from currently equipped items carrying
    /// ItemComponent_BodyInternal. Called on equip, unequip, and load; zero save footprint on BodyPart_Instance.
    /// </summary>
    public void ReconcileArtificialInternals()
    {
        var parts = Body;
        List<BodyInternal_Instance> previouslyAttached = null;
        for (int p = 0; p < parts.Count; p++)
        {
            var artList = parts[p].artificialInternals;
            if (artList != null && artList.Count > 0)
            {
                for (int a = 0; a < artList.Count; a++)
                {
                    if (artList[a] == null) continue;
                    artList[a].DetachFromPart();
                    (previouslyAttached ??= new List<BodyInternal_Instance>()).Add(artList[a]);
                }
                artList.Clear();
            }
        }

        ClearEquipCaches();
        var refs = EquippedItemRefs;
        for (int i = 0; i < refs.Count; i++)
        {
            int refID = refs[i];
            var item = ResolveEquip(refID);
            var bodyComp = item?.Comp_BodyInternal;
            if (bodyComp == null || !bodyComp.AttachWhenEquipped) continue;

            BodyPart_Instance hostPart = null;
            for (int p = 0; p < parts.Count && hostPart == null; p++)
            {
                if (parts[p].EquippedRefIDs.Contains(refID)) hostPart = parts[p];
            }
            if (hostPart == null)
            {
                for (int p = 0; p < parts.Count && hostPart == null; p++)
                    if (parts[p].GetInternalByEquipRef(refID) != null) hostPart = parts[p];
            }
            if (hostPart == null) continue;

            var organ = bodyComp.GetOrCreateInternal(refID);
            if (organ == null) continue;
            organ.AttachToPart(hostPart, refID);
            if (hostPart.artificialInternals == null) hostPart.artificialInternals = new List<BodyInternal_Instance>();
            if (!hostPart.artificialInternals.Contains(organ)) hostPart.artificialInternals.Add(organ);
            previouslyAttached?.Remove(organ);
        }

        // strap-ons that really came off (any path): their partner contacts end with this wearing, or an ejaculating
        // one would shoot into them later; anything still worn on them (a condom not taken off through
        // Character_Trainable.CommitUnequipItem) is cleared from the item-owned organ so it does not come back worn
        if (previouslyAttached != null)
        {
            for (int i = 0; i < previouslyAttached.Count; i++)
            {
                var removed = previouslyAttached[i];
                removed.ClearLastInteractedRefs();
                var leftOn = removed.EquippedRefIDs;
                for (int r = 0; r < leftOn.Count; r++) removed.UnequipItem(leftOn[r]);
            }
        }

        internals = null;
        _bodyTagWithArtificialCache?.Clear();
        _cached_exposedPortraitKeys = null;
    }

    public List<BodyInternal_Instance> GetInternalsWithTags(List<string> tags)
    {
        return Internals.FindAll(x => x.hasAnyTag(tags));
    }

    public BodyInternal_Instance GetRandomInternalWithTag(string tag)
    {
        List<BodyInternal_Instance> l = Internals.FindAll(x => x.hasTag(tag));
        if (l.Count == 0) return null;
        return Utility.GetRandomElement(l);
    }

    public BodyInternal_Instance GetRandomInternalWithBaseID(string baseID)
    {
        List<BodyInternal_Instance> l = Internals.FindAll(x => x.baseID == baseID);
        if (l.Count == 0) return null;
        return Utility.GetRandomElement(l);
    }
    public BodyPart_Instance GetRandomPartWithBaseID(string baseID)
    {
        return Utility.GetRandomElement(Body.FindAll(x => x.Base.ID == baseID));
    }

    protected void ConcatenateClimax(ref string originalString, string sensitivityString)
    {
        int count = 1;
        string key = sensitivityString == "" ? "" : sensitivityString.Substring(sensitivityString.Length - 1);

        if (originalString != null && originalString.Length > 0) 
        {
            var disassemble = originalString.Split("||");
            count += int.Parse(disassemble[2]);
            key += disassemble[1];
        }
        originalString = "experience_sex_strong_climax" + "||" + key + "||" + count;
    }

    [JsonIgnore] public long ClimaxOccurrenceCount { get; private set; }
    [JsonIgnore] public float LastClimaxIntensity { get; private set; }
    [JsonIgnore] public int LastClimaxPartCount { get; private set; }
    [JsonIgnore] public bool ClimaxStartedThisRound { get; private set; }
    [JsonIgnore] MessageCollect eventActCollector;
    [JsonIgnore] internal bool InPlayerDuelAct => eventActCollector?.PlayerDuel == true;
    [JsonIgnore] COM_MadMachine eventMachine;

    /// <summary>Event AP boundary only. Does not touch stimulation, aftermath, or normal recovery.</summary>
    public IDisposable BeginEventAct(MessageCollect collector, COM_MadMachine machine = null)
    {
        return new EventActScope(this, collector, machine);
    }

    sealed class EventActScope : IDisposable
    {
        Character_Body body;
        readonly MessageCollect previous;
        readonly COM_MadMachine previousMachine;

        public EventActScope(Character_Body body, MessageCollect collector, COM_MadMachine machine)
        {
            this.body = body;
            previousMachine = body.eventMachine;
            body.eventMachine = machine;
            previous = body.eventActCollector;
            body.eventActCollector = collector;
            body.ResetEventClimaxBlocker();
        }

        public void Dispose()
        {
            if (body == null) return;
            body.ResetEventClimaxBlocker();
            body.eventActCollector = previous;
            body.eventMachine = previousMachine;
            body = null;
        }
    }

    internal void ResetEventClimaxBlocker()
    {
        ClimaxStartedThisRound = false;
        Climax = false;
        Cum = false;
        Stimulated = false;
        Owner.Stats.Climaxing?.SeveritySet(0);
    }

    public bool CheckClimax(MessageCollect message)
    {
        return CheckClimax(message, out _);
    }

    public bool CheckClimax(MessageCollect message, out bool climaxOccurred)
    {
        // Internal checks may supply the interaction job's collector rather than the event's.
        message = eventActCollector ?? message;
        var exp = new ExperienceLog();
        try { return CheckClimaxCore(message, out climaxOccurred, exp); }
        finally
        {
            // Mechanical grants can precede a failing memory/kojo/ejaculation effect. Keep those
            // already-earned deltas in the event's partial summary, without replaying any grants.
            if (eventActCollector != null) message.exp.Accumulate(exp);
        }
    }

    /// <summary>
    /// part just ejaculated: every ongoing act of the owner's job using it (an EP whose chosen doer / receiver organ it
    /// is) stops repeating - its current round ends normally, then it is removed. Player acts included; replaying one
    /// from the recent commands registers it as a new act (Job_Sex_Group.AddPackage). Other acts of the owner go on.
    /// </summary>
    void EndActsUsingOrgan(BodyInternal_Instance part)
    {
        var job = Owner?.CurrentJob;
        if (job == null) return;
        foreach (var ap in job.OngoingPackages)
        {
            if (ap == null || !ap.PackageRepeat || ap.ListEP == null) continue;
            foreach (var ep in ap.ListEP)
            {
                if (ep == null || (ep.doerInternal != part && ep.receiverInternal != part)) continue;
                ap.PackageRepeat = false;
                break;
            }
        }
    }

    /// <summary>
    /// A worn strap-on that ejaculates (ItemComponentTemplate_BodyInternal.cumOrganBaseID) when the owner's organ of this
    /// sensitivity class climaxes; null sensitivityClass = any class. Null when none is worn.
    /// </summary>
    public BodyInternal_Instance FindWornEjaculator(string sensitivityClass = null)
    {
        var organs = Internals;
        for (int i = 0; i < organs.Count; i++)
        {
            var organ = organs[i];
            if (organ == null || !organ.IsArtificial) continue;
            string cls = organ.CumSensitivityClass;
            if (cls == "" || (sensitivityClass != null && cls != sensitivityClass)) continue;
            if (organ.CumVolume > 0) return organ;
        }
        return null;
    }

    /// <summary>
    /// Semen shot into a condom worn on part: kept inside the condom (it stays on), never reaching the partner - no
    /// container ingest, no partner experience or PermissionConsequences. Climax line "(避孕套 Xml)"; both sides remember
    /// it as protected (the partner = an organ part last touched, if any).
    /// </summary>
    void DeliverIntoWornContainer(BodyInternal_Instance part, Item_Instance wornCondom, Item_Instance cum, float cumAmount, List<string> selfTag, ExperienceLog exp)
    {
        wornCondom?.Comp_Contents?.Add(cum);

        exp.AppendClimaxMSG(Owner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_single")
            .Replace("$partname$", wornCondom.DisplayName)
            .Replace("$amount$", cumAmount.ToString("N0")));
        exp.PrependClimaxMSG(Owner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_prepend"));

        var partnerOrgans = part.LastInteactedRefs.FindAll(x => x != null && x.Owner != null && x.Owner != part.Owner);
        var partnerOrgan = Utility.GetRandomElement(partnerOrgans);
        if (partnerOrgan == null)
        {
            var desc = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_cum_condom").Replace("$amount$", cumAmount.ToString("N0"));
            var memSelf = new MemInstance(new List<int>() { part.Owner.RefID }, new List<string>() { "" }, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc);
            part.Owner.Memory.AddEntry(memSelf, selfTag, -1, true);
            return;
        }

        var partner = partnerOrgan.Owner;
        List<string> partnerTags = new List<string>(partnerOrgan.Base.tags) { "condom" };
        UtilityEX.GetActorTag(ref partnerTags, partner);

        // ADDLOG PROTECTED CUM FOR PARTNER
        var descPartner = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_creampie_condom")
            .Replace("$target$", part.Owner.FirstName)
            .Replace("$amount$", cumAmount.ToString("N0"));
        var memPartner = new MemInstance(new List<int>() { part.Owner.RefID }, selfTag, "", -1, -1, false, Memory_Response.Accept, Memory_Attitude.Like, descPartner);
        partner.Memory.AddEntry(memPartner, partnerTags, -1, true);

        // ADDLOG PROTECTED CUM FOR SHOOTER
        var descShooter = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_cumOnto_condom")
            .Replace("$target$", partner.FirstName)
            .Replace("$amount$", cumAmount.ToString("N0"));
        var memShooter = new MemInstance(new List<int>() { partner.RefID }, partnerTags, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, descShooter);
        part.Owner.Memory.AddEntry(memShooter, selfTag, -1, true);
    }

    bool CheckClimaxCore(MessageCollect message, out bool climaxOccurred, ExperienceLog exp)
    {
        climaxOccurred = false;
        // Strict stop excludes the resume phase, when deferred stimulation can resolve.
        if (!Stimulated || Owner.isTimeStopped) return false;
        string climaxKeywords = "";
        string cumKeywords = "";

        if (scr_System_CentralControl.current.DLOG_NSFW.log_Cum && Owner.Stats.Climaxing != null && Stimulated) Debug.Log($"CheckClimax [{Owner.FirstName}] stimulated={Stimulated} climaxing={isClimaxing()} sexStim={Owner.Stats.SexStimulation.Severity} threshold={Owner.Stats.CumThreshold}");

        //if (scr_UpdateHandler.current.skipCurrentRoundClimaxCheck) return;
        if (Owner.Stats.Climaxing == null) return false;
        if (isClimaxing()) return true;
        if (Owner.Stats.SexStimulation.Severity >= Owner.Stats.CumThreshold) 
        {
            if (Owner.Stats.Climaxing.Severity > 0) return true; // block repeat climax if still lingering

            var intensity = Owner.Stats.SexStimulation.Severity;
            List<string> climaxTags = new List<string>();
            UtilityEX.GetActorTag(ref climaxTags, Owner);

            int climaxDebuff = 0;
            // Accumulated across every climaxing part below, and the pride/partner tags further down, so all
            // of Owner's climax-experience grants (C/B/M/V/W/A_climax, raped_climax, masturbate_climax,
            // animal_climax) come from a single CheckExperienceGainNoStimulate call at the end of this method
            // instead of one call per part/per experience - each experience's own RequiredOwnerTags/
            // RequiredCOMTags decides which (if any) actually grant from the merged pool.
            List<string> allClimaxOwnerTags = new List<string>();
            List<string> allClimaxComTags = new List<string>();
            if (eventMachine != null)
            {
                // A duel uses an interaction job, so its solo AP isn't in the
                // sex-scene partner list collected below.
                allClimaxOwnerTags.AddRange(eventMachine.comTags);
                if (eventMachine.Masturbation) allClimaxOwnerTags.Add("masturbate");
            }
            // induced ovulation is triggered by vaginal stimulation only (Womb_Induced.NotifyClimax)
            bool vClimax = false;
            int climaxParts = 0;
            foreach (var part in this.Internals)
            {

                if (part.Sensitivity != "" && (int)Owner.Stats.GetStatusSeverityByStringMatch(part.Sensitivity) >= Owner.Stats.CumThreshold)
                {
                    climaxParts++;
                    if (part.Base.sensitivityClassString == "V") vClimax = true;

                    ConcatenateClimax(ref climaxKeywords, part.Sensitivity);// climaxKeywords.Add("Strong Climax "+ part.Sensitivity);
                    Item_Instance cum = null;
                    // if penis then cum, if not then just climax

                    List<string> selfTag = new List<string>(part.Base.tags) { };
                    selfTag.AddRange(climaxTags);
                    selfTag.Add(part.Sensitivity);
                    selfTag.Add("climax");

                    if (!Climax)
                    {
                        ClimaxOccurrenceCount++;
                        ClimaxStartedThisRound = true;
                        if (Owner.CurrentJob is Job_Sex_Group scene) scene.RecordSummaryClimax(Owner.RefID);
                    }
                    this.Climax = true;
                    // ADDLOG CLIMAX
                    float cumAmount = 0;
                    cumKeywords = "yes";
                    // the organ that shoots: the part itself, or a worn strap-on that ejaculates on this class's climax (C: the clit)
                    var shooter = part.CumVolume > 0 ? part : FindWornEjaculator(part.Base.sensitivityClassString);
                    if (shooter != null)
                    {
                        cumAmount = shooter.CumVolume * (scr_System_CampaignManager.current.DebugMode ? 5 : 1);
                        cum = shooter.Cum(cumAmount, exp);
                    }
                    else
                    {
                        //Debug.Log($"{Owner.FirstName} cannot cum, {part.DisplayName} volume {part.CumVolume}");
                        cum = null;
                    }

                    if (cum != null)
                    {
                        this.Cum = true;
                        // ejaculating ends the acts using this penis after their current round
                        EndActsUsingOrgan(shooter);

                        // find valid container for cum

                        if (scr_System_CentralControl.current.DLOG_NSFW.log_Cum) Debug.Log($"[CumDebug] {Owner.FirstName} part={shooter.DisplayName} canFuck={shooter.canFuck} lastInteractedCount={shooter.LastInteactedRefs.Count} refs=[{string.Join(",", shooter.LastInteactedRefs.ConvertAll(x => x == null ? "NULL" : $"{x.Owner?.FirstName}.{x.baseID}"))}]");

                        List<BodyInternal_Instance> possiblecontainers = shooter.LastInteactedRefs.FindAll(x => x.canContain);
                        List<BodyInternal_Instance> possibleEmptyContainers = possiblecontainers.FindAll(x => !x.containsOverCapacity);

                        BodyInternal_Instance container = (possibleEmptyContainers.Count > 0 ? Utility.GetRandomElement(possibleEmptyContainers)
                                        : (possiblecontainers.Count > 0 ? Utility.GetRandomElement(possiblecontainers) : null));

                        if (scr_System_CentralControl.current.DLOG_NSFW.log_Cum) Debug.Log($"[CumDebug] {Owner.FirstName} containers={possiblecontainers.Count} emptyContainers={possibleEmptyContainers.Count} selectedContainer={container?.Owner?.FirstName}.{container?.baseID ?? "NONE (cum on ground)"}");


                        // source snapshot before the load can merge into other contents (Plan_BodyTraces.md 5.3)
                        var cumTraceSource = TraceSource.FromCum(cum as Item_Instance_Cum);

                        // a condom worn on this penis catches it (ItemComponent_Contents) and stays on
                        var wornCondom = SingleUseEquipUtility.GetWornContainer(shooter);
                        if (wornCondom != null)
                        {
                            DeliverIntoWornContainer(shooter, wornCondom, cum, cumAmount, selfTag, exp);
                            // some stays on the penis (surface residue, the load itself is not reduced)
                            if (shooter.Base.wornContainerCumTraceRatio > 0)
                                TraceUtility.Land(shooter, null, TraceUtility.CumTraceID, cumAmount * shooter.Base.wornContainerCumTraceRatio, cumTraceSource);
                        }
                        else if (container != null)
                        {   // if valid bodyinternal container exist : Fucker != null && Fucker.canContain
                            // shot into a vagina / anus: a bit stays on the penis (surface residue, the load itself is not reduced)
                            if (container.Base.penetratorCumTraceRatio > 0)
                                TraceUtility.Land(shooter, null, TraceUtility.CumTraceID, cumAmount * container.Base.penetratorCumTraceRatio, cumTraceSource);
                            // Share only across this ingest and its follow-up grant, never across actors or loads.
                            var forbiddenIngestExperienceIDs = new HashSet<string>();
                            if (!container.Ingest(cum, exp, true, forbiddenExperienceIDs: forbiddenIngestExperienceIDs))
                            {
                                scr_System_CampaignManager.current.Map.FindRoomByChara(ownerRefID).AddItem(cum);
                                // cum on ground, write message
                                exp.AppendClimaxMSG(Owner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_none")
                                    .Replace("$amount$", $"{cum.Comp_Ingestible.amount.ToString("N0")}"));
                            }

                            exp.PrependClimaxMSG(Owner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_prepend"));

                            // handheld toys (onahole) have no Parent part, only an acting owner
                            container.Owner?.Body?.NotifyInternalsContentChange();
                            string key = "ui_entry_memory_description_cum_";
                            // ADDLOG CUM FOR RECEIVER
                            List<string> containerTags = new List<string>(container.Base.tags) { };
                            containerTags.Add("cum");
                            UtilityEX.GetActorTag(ref containerTags, container.Owner);
                            if (container.Sensitivity != "") containerTags.Add(container.Sensitivity);

                            UtilityEX.CheckExperienceGainNoStimulate(container.Owner, cumAmount, false, containerTags, new List<string>(), exp, forbiddenIngestExperienceIDs);

                            // relationship cost of what the receiver gained here without permission (PermissionDefinition.consequences:
                            // experience_sex_V_cum_total -> permission_sex_unprotected / _dangerday_creampie, _A_cum_total -> _sex_anal).
                            // forbiddenIngestExperienceIDs holds every experience this ingest + gain just credited.
                            bool withoutPermission = PermissionConsequences.Apply(container.Owner, part.Owner, forbiddenIngestExperienceIDs, cumAmount, containerTags, exp);

                            var desc = LocalizeDictionary.QueryThenParse(withoutPermission ? "ui_entry_memory_description_creampie_nopermission" : "ui_entry_memory_description_creampie");
                            desc = desc.Replace("$target$", part.Owner.FirstName)
                                        .Replace("$cum_verb$", LocalizeDictionary.QueryThenParse(key + container.Base.ID))
                                        .Replace("$amount$", cumAmount.ToString("N0"));

                            // ADDLOG CUM FOR SHOOTER
                            var desc2 = LocalizeDictionary.QueryThenParse( "ui_entry_memory_description_cumOnto");
                            desc2 = desc2.Replace("$target$", container.Owner.FirstName)
                                        .Replace("$cum_verb$", LocalizeDictionary.QueryThenParse(key + container.Base.ID))
                                        .Replace("$amount$", cumAmount.ToString("N0"));

                            var memInst2 = new MemInstance(new List<int>() { part.Owner.RefID }, selfTag, "", -1, -1, false, Memory_Response.Accept, withoutPermission ? Memory_Attitude.Hate : Memory_Attitude.Like, desc);
                            container.Owner.Memory.AddEntry(memInst2, containerTags, -1, true);

                            var memInst3 = new MemInstance(new List<int>() { container.Owner.RefID }, containerTags, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc2);
                            part.Owner.Memory.AddEntry(memInst3, selfTag, -1, true);
                        }
                        else
                        {   // cum on ground
                            var groundRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(ownerRefID);
                            groundRoom.AddItem(cum);
                            // always say how much and where it went (no insertion = the floor)
                            exp.AppendClimaxMSG(Owner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_ground")
                                .Replace("$room$", groundRoom.DisplayNameShort)
                                .Replace("$amount$", cumAmount.ToString("N0")));
                            exp.PrependClimaxMSG(Owner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_prepend"));

                            // ADDLOG CUM FOR SHOOTER
                            var desc = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_cum");
                            desc = desc.Replace("$amount$", cumAmount.ToString("N0"));


                            var memInst4 = new MemInstance(new List<int>() { part.Owner.RefID }, new List<string>() { "" }, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc);
                            part.Owner.Memory.AddEntry(memInst4, selfTag, -1, true);
                        }
                        climaxDebuff -= 200;
                        part.TryModOwnerStimulationStatus(-200);


                        var desc1 = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_climax_keyworded").Replace("$part$", part.DisplayName);


                        var memInst5 = new MemInstance(new List<int>() { part.Owner.RefID }, new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc1);
                        part.Owner.Memory.AddEntry(memInst5, selfTag, -1, true);

                        allClimaxOwnerTags.AddRange(selfTag);

                    }
                    else
                    {
                        climaxDebuff -= 50;
                        part.TryModOwnerStimulationStatus(-40);

                        var desc1 = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_climax_keyworded").Replace("$part$", part.DisplayName);

                        var memInst6 = new MemInstance(new List<int>() { part.Owner.RefID }, new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc1);
                        part.Owner.Memory.AddEntry(memInst6, selfTag, -1, true);

                        allClimaxOwnerTags.AddRange(selfTag);
                    }
                }
            }

            if (climaxParts > 0)
            {
                LastClimaxIntensity = intensity;
                LastClimaxPartCount = climaxParts;
            }

            if (Climax) Owner.Stats.Climaxing.SeverityAdd(Cum ? 2 : 7);

            if (climaxDebuff != 0 && climaxKeywords.Length > 0)
            {
                //if (!Cum) climaxDebuff = Math.Clamp(climaxDebuff, -200, 0);
                if (scr_System_CentralControl.current.LogPrefs.DLog_Status) Debug.Log($"Adding climax status on {Owner.FirstName} debuffstrength {climaxDebuff}");

                //Owner.Stats.AddOrModStatus("chara_status_lust_hidden", climaxDebuff/10);

                Owner.Stats.AddOrModStatus("chara_status_sexual_climax_after", climaxDebuff);
                float satisfiedBonus = 0;
                if (Owner.Stats.Lust_Hidden != null)
                {
                    satisfiedBonus += Math.Min(climaxDebuff * 0.5f, Owner.Stats.Lust_Hidden.Severity);
                    Owner.Stats.AddOrModStatus(Owner.Stats.Lust_Hidden.ID, climaxDebuff * 0.5f);
                }

                var disassemble = climaxKeywords.Split("||");
                climaxKeywords = LocalizeDictionary.QueryThenParse(disassemble[0])
                    .Replace("$sensitivity$", disassemble[1])
                    .Replace("$count$", LocalizeDictionary.QueryThenParse(disassemble[0] + "_" + disassemble[2]));

                if (cumKeywords.Length > 0)
                {
                    exp.PrependClimaxMSG(Owner.RefID, $"{Owner.FirstName}: {climaxKeywords}/$append$");
                }
                else
                {
                    exp.PrependClimaxMSG(Owner.RefID, $"{Owner.FirstName}: {climaxKeywords}");
                }
                //string s = Owner.FirstName + ":" + climaxKeywords + (cumKeywords.Length > 0 ? "/" + cumKeywords : "");

                //Debug.LogError("Merge Climax Message");

                UtilityEX.GetAPsFrom(this.owner, out var listAP);
                var listEP = new List<EvaluationPackage>();
                foreach (var ap in listAP) listEP.AddRange(ap.ListEP);

                bool logged = false;

                if (Owner.CurrentJob != null && Owner.CurrentJob is Job_Sex_Group sexJob)
                {
                    List<int> relevantActorRefs = Owner.CurrentJob.GetLastInteractedActorRefs(Owner.RefID);
                    Utility.ShuffleList(relevantActorRefs);

                    // consent check for the trust bonus below: scene has no designated non-consenting party,
                    // and most of Owner's currently active interactions actually carried permission
                    bool sceneHasConsent = sexJob.Rapist.Count == 0;
                    int consideredEP = 0, permittedEP = 0;
                    foreach (var epc in listEP)
                    {
                        if (epc.Doer != Owner && epc.Receiver != Owner) continue;
                        consideredEP++;
                        if (epc.HasPermission) permittedEP++;
                    }
                    bool mostHadPermission = consideredEP == 0 || permittedEP * 2 >= consideredEP;
                    float trustGain = sceneHasConsent && mostHadPermission ? intensity * 0.01f : 0f;

                    // pride penalty for a non-consensual climax, routed through the standard personality-driven
                    // CheckPrideChange pathway (same "raped"/"forced" tags CheckRelationshipChange's Fear bump
                    // already reads) rather than a direct mod, so tier/mult curves apply same as every other
                    // pride event. amount = intensity * 0.1 lands on the documented "100 intensity -> -1 pride"
                    // at the same tier-distance=-1/mult=1 baseline the existing imprisoned/restrained entries assume.
                    var prideTags = new List<string>();
                    foreach (var epc in listEP)
                    {
                        if (epc.Doer == Owner || epc.Receiver == Owner) prideTags.AddRange(epc.GetActorEPTags(Owner.RefID));
                    }
                    Utility.DistinctInPlace(prideTags);
                    if (prideTags.Contains("raped") || prideTags.Contains("forced"))
                    {
                        Owner.Relationships.CheckPrideChange(prideTags, prideTags, intensity * 0.001f, exp);
                    }

                    // partner-side tags (counterpart's own ActorKeywords + the COM's own comTags, e.g. "animal"/
                    // "unsafe") - mirrors prideTags above but via GetActorEPTargetTags instead of GetActorEPTags,
                    // since this needs to describe who Owner was WITH, not Owner's own state. Feeds
                    // experience_sex_animal_climax's RequiredCOMTags via the merged call below.
                    var partnerTags = new List<string>();
                    foreach (var epc in listEP)
                    {
                        if (epc.Doer == Owner || epc.Receiver == Owner) partnerTags.AddRange(epc.GetActorEPTargetTags(Owner.RefID));
                    }
                    Utility.DistinctInPlace(partnerTags);

                    allClimaxOwnerTags.AddRange(prideTags);
                    allClimaxComTags.AddRange(partnerTags);

                    foreach (var c in relevantActorRefs)
                    {
                        var target = scr_System_CampaignManager.current.FindInstanceByID(c);
                        if (target != null && target != Owner && target.SocialIdentity == Owner.SocialIdentity) continue;
                        var rel = target == null ? null : Owner.Relationships.FindRelationshipWith(target);
                        if (rel != null)
                        {
                            if (!logged)
                            {
                                var kol = new KojoCollector(Owner, "OnClimax_target");
                                kol.LoadRel(rel);
                                kol = Owner.Relationships.GetKOJOMessage_Suffix(kol, null);
                                if (kol != null)
                                {
                                    kol.SetVisibleToAll();
                                    message.AddMessage_After(kol, Owner.CurrentRoom);//.Add();
                                    logged = true;
                                }
                            }
                            float value = Mathf.Abs(climaxDebuff * 0.1f) + Mathf.Abs(satisfiedBonus);
                            rel.ModRelationValue(RelationshipScoreType.Goodwill, value, false);
                            rel.ModRelationValue(RelationshipScoreType.Desire, value, false);
                            exp.AddRelations(rel.Owner.RefID, rel.TargetID, RelationshipScoreType.Goodwill, (int)value);
                            exp.AddRelations(rel.Owner.RefID, rel.TargetID, RelationshipScoreType.Desire, (int)value);
                            if (satisfiedBonus > 0) exp.AddMessage(rel.Owner.RefID, $"{Owner.FirstName}'s desire is getting satisfied ({(satisfiedBonus).ToString("+0;-#")})");

                            if (trustGain != 0)
                            {
                                rel.ModRelationValue(RelationshipScoreType.Trust, trustGain, false);
                                exp.AddRelations(rel.Owner.RefID, rel.TargetID, RelationshipScoreType.Trust, (int)trustGain);
                            }
                        }

                    }
                }

                // The role + insertion markers were correlated within each executed EP, before merging tags.
                // Award one climax category per role; penile assault takes precedence over non-penile assault.
                if (allClimaxOwnerTags.Contains("experience_raped_penile"))
                    allClimaxOwnerTags.RemoveAll(tag => tag == "experience_raped_nonpenile");
                if (allClimaxOwnerTags.Contains("experience_rape_penile"))
                    allClimaxOwnerTags.RemoveAll(tag => tag == "experience_rape_nonpenile");

                // single grant covering every climax-experience for Owner (C/B/M/V/W/A_climax from the per-part
                // loop above, coercion/masturbate/animal_climax from prideTags/partnerTags above, if
                // Owner was in a Job_Sex_Group) - RequiredOwnerTags/RequiredCOMTags on each experience decides
                // which of them actually grant from this one merged pool.
                UtilityEX.CheckExperienceGainNoStimulate(Owner, 1, false, Utility.Distinct(allClimaxOwnerTags), Utility.Distinct(allClimaxComTags), exp);

                List<string> wbmessages = new List<string>();
                if (vClimax)
                {
                    foreach (var wb in this.Owner.wombs)
                    {
                        wb.NotifyClimax(intensity, Owner.ReproCycle, wbmessages);
                    }
                }
                if (wbmessages.Count > 0)
                {
                    foreach (var m in wbmessages)
                    {
                        message.AddMessage_After(new DescriptionCollector(m.Replace("$name$", Owner.FirstName)), Owner.CurrentRoom);
                    }
                }

                //scr_UpdateHandler.current.NotifyClimax(Owner.RefID, s, exp);
                //exp.AddClimaxMSG(Owner.RefID, s);
                //message.exp.MergeWith(exp, false);
                List<int> actors = new List<int>();
                if (Owner.CurrentJob != null) actors.AddRange(Owner.CurrentJob.actorRefID);
                actors.AddRange(Owner.InteractionJob.actorRefID);
                Utility.DistinctInPlace(actors);

                if (message.accumulateExperience)
                {
                    message.exp.Accumulate(exp);
                    message.exp.AddRelevantChara(actors);
                    exp.Clear();
                }
                else
                {
                    exp.Finalize(out var desc);
                    if (desc != null)
                    {
                        desc.relevantActors = actors;
                        message.messages_exp.Add(desc);
                        if (Owner.CurrentRoom != null) Owner.CurrentRoom.NotifyDescCollect(desc, MessageCollect_Type.exp);
                    }
                }

                if (!logged)
                {
                    //exp.AddMessage(Owner.RefID, "kojo message here");
                    var kol = new KojoCollector(Owner, "OnClimax_single");
                    kol.LoadSelfTags(Owner, null);
                    kol = Owner.Relationships.GetKOJOMessage_Suffix(kol, null);
                    if (kol != null)
                    {
                        kol.SetVisibleToAll();
                        message.AddMessage_After(kol, Owner.CurrentRoom);//.Add();
                                                                         // logged = true;
                    }

                    //message.messages_kojo_after.Add(Owner.Relationships.Personality.GetKOJOMessage("OnClimax_single", this.Owner, tags, listEP));
                }

                climaxOccurred = true;
                return true;

            }
            else return false;

        }
        else return false;
    }

}
