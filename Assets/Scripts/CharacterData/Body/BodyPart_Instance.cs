using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using Newtonsoft.Json;
using System.Linq;


public class BodyPart_Instance : I_CombatItem, I_TraceHolder
{
    [JsonProperty] protected string baseID = "";

    //---- traces (Docs/Body/Plan_BodyTraces.md) ----
    [JsonProperty] List<TraceInstance> traces = null;
    public bool ShouldSerializetraces() { return traces != null && traces.Count > 0; }
    [JsonIgnore] public List<TraceInstance> Traces { get { if (traces == null) traces = new List<TraceInstance>(); return traces; } }
    [JsonIgnore] public bool HasTraces { get { return traces != null && traces.Count > 0; } }
    static readonly List<BodyPartEquipSlot> noSlots = new List<BodyPartEquipSlot>();
    [JsonIgnore] public List<BodyPartEquipSlot> TraceSlots { get { return Base?.traceSlots ?? noSlots; } }
    [JsonIgnore] public bool AllowTraces { get { return TraceSlots.Count > 0; } }
    [JsonIgnore] public bool CanLeaveTraces { get { return Base != null && Base.canLeaveTraces; } }
    [JsonIgnore] public List<string> LeaveTraceIDs { get { return Base?.leaveTraceIDs; } }
    [JsonIgnore] public I_TraceHolder ParentHolder { get { return null; } }
    [JsonIgnore] public List<BodyPartEquipSlot> OwnSlots { get { return Base?.AvailableSlots ?? noSlots; } }
    [JsonIgnore] public List<BodyPartEquipSlot> UnderSlots { get { return noSlots; } }
    [JsonIgnore] public string TraceHolderID { get { return baseID; } }

    /// <summary> the slot's own coverage; a slot the part doesn't have (old trace) = visible while any slot is uncovered </summary>
    public bool IsSlotVisible(BodyPartEquipSlot slot)
    {
        if (Base == null) return false;
        if (availableSlots.Contains(slot)) return GetSlotRevealingScore(slot, BodyEquipLayer.None) < 2;
        if (availableSlots.Count < 1) return true;
        foreach (var s in availableSlots)
        {
            if (GetSlotRevealingScore(s, BodyEquipLayer.None) < 2) return true;
        }
        return false;
    }

    /// <summary> Base.exposedSlots (empty = every slot) carry no coverage at all; see-through counts as covered </summary>
    public bool IsFullyExposed()
    {
        if (Base == null) return false;
        var slots = Base.exposedSlots != null && Base.exposedSlots.Count > 0 ? Base.exposedSlots : availableSlots;
        for (int i = 0; i < slots.Count; i++)
        {
            if (!availableSlots.Contains(slots[i])) continue;
            if (GetSlotRevealingScore(slots[i], BodyEquipLayer.None) > 0) return false;
        }
        return true;
    }

    /// <summary> this part's traces and its organs' (a part's description asks its internals). visibleOnly: per slot coverage </summary>
    public void GetTraces(List<(I_TraceHolder holder, TraceInstance trace)> result, bool visibleOnly = false)
    {
        if (HasTraces)
        {
            foreach (var t in traces)
            {
                if (!visibleOnly || IsSlotVisible(t.slot)) result.Add((this, t));
            }
        }
        foreach (var organ in internals) organ.GetTraces(result, visibleOnly);
    }

    private BodyPart_Base basePointer = null;
    [JsonIgnore] public BodyPart_Base Base
    {
        get
        {
            if (basePointer == null) basePointer = scr_System_Serializer.current.GetByNameOrID_BodyPart_Base(baseID);
            return basePointer;
        }
    }

    public BodyPart_Instance()
    {

    }

    Dictionary<I_CombatItem, List<CombatAction>> _combatActions = null;

    [JsonIgnore]
    public Dictionary<I_CombatItem, List<CombatAction>> CombatActions { get
        {
            if (_combatActions == null)
            {
                _combatActions = new Dictionary<I_CombatItem, List<CombatAction>>();

                if (this.Comp_Weapon != null)
                {
                    if (!_combatActions.ContainsKey(this)) _combatActions.Add(this, new List<CombatAction>());
                    _combatActions[this].AddRange(scr_System_Serializer.current.GetCombatActions(this.Base));
                }
                if (this.equipLayers.Contains(BodyEquipLayer.Outer))
                {
                    foreach (var slot in this.availableSlots)
                    {
                        var refID = this.GetEquip(BodyEquipLayer.Outer, slot);
                        if (refID == -1) continue;
                        var item = ResolveEquip(refID);
                        if (item == null) continue;

                        if (!_combatActions.ContainsKey(item)) _combatActions.Add(item, new List<CombatAction>());
                        _combatActions[item].AddRange(scr_System_Serializer.current.GetCombatActions(this.Base));
                    }
                }
            }
            return _combatActions;
        } }


    public void ReEstablishParent(Character_Trainable c)
    {
        this.owner = c;
        this.ownerRefID = c.RefID;

        foreach (var i in internals) i.ReEstablishParent(this);
        EnsureSlotIndexes();
        if (HasTraces) TraceUtility.FixSlots(this);
    }

    /// <summary>
    /// equip / cover index entry for every layer + slot of the base. Existing entries are kept, so a save made before
    /// a slot was added to the base (e.g. Shoulder, Thigh) gets the new empty slot on load.
    /// </summary>
    private void EnsureSlotIndexes()
    {
        if (Base == null) return;
        var seen = new HashSet<string>();
        foreach (BodyEquipLayer i in equipLayers)
        {
            foreach (BodyPartEquipSlot j in availableSlots)
            {
                var key = i.ToString() + "||" + j.ToString();
                if (!seen.Add(key))
                {
                    Debug.LogError($"{OwnerName} error in initializing bodypartInstance {baseID}, duplicate equipslot key {key} in {String.Join("|", equipLayers)} {String.Join("|", availableSlots)}");
                    continue;
                }
                if (!contentsIndex.ContainsKey(key)) contentsIndex.Add(key, -1);
                if (!coversIndex.ContainsKey(key)) coversIndex.Add(key, -1);
            }
        }
    }
    public void Initialize(string baseID, Character_Trainable c)
    {
        this.baseID = baseID;
        ReEstablishParent(c);

        //Debug.Log("BodyPart_Instance : baseID [" + baseID+"] refID ["+ownerRefID+"]");

        basePointer = scr_System_Serializer.current.GetByNameOrID_BodyPart_Base(baseID);
        BuildInternals(c);
    }

    internal void DetachDuelItems()
    {
        contentsIndex.Clear();
        coversIndex.Clear();
        foreach (var organ in internals) organ.DetachDuelItems();
    }

    // Inactive organs stay attached to this particular card, including their
    // physical state. Only active organs participate in AP queries and womb registration.
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    List<BodyInternal_Instance> inactiveDuelOrgans;

    internal void ReconcileDuelOrgans()
    {
        inactiveDuelOrgans ??= new List<BodyInternal_Instance>();
        inactiveDuelOrgans.AddRange(internals);
        internals.Clear();
        BuildInternals(Owner, inactiveDuelOrgans);
        if (inactiveDuelOrgans.Count == 0) inactiveDuelOrgans = null;
    }

    void BuildInternals(Character_Trainable c, List<BodyInternal_Instance> previous = null)
    {
        foreach (string s in Base.internalID)
        {
            if (s.Length < 1) continue;
            BodyInternal_Instance inter = new BodyInternal_Instance();
            if (!inter.Initialize(c, s, this)) continue;
            else if ((inter.hasTag("vagina") || inter.hasTag("womb") || inter.hasTag("urethra")) && !Owner.Body.HasFemaleParts) { }
            //else if (inter.hasTag("anus") && Owner.Body.Size_A.ID == "trait_Size_A_none") { }
            else if (inter.hasTag("penis") && !Owner.Body.HasMaleParts) { }
            else if (inter.hasTag("clit") && Owner.Body.HasMaleParts) { }
            else if (inter.hasTag("breast") && !Owner.Body.HasFemaleParts) { }
            else
            {
                if (previous != null)
                {
                    int index = 0;
                    while (index < previous.Count && previous[index].baseID != inter.baseID) index++;
                    if (index < previous.Count)
                    {
                        var retained = previous[index];
                        previous.RemoveAt(index);
                        internals.Add(retained);
                        retained.ReEstablishParent(this);
                        continue;
                    }
                }
                this.internals.Add(inter);

                if (inter.hasTag("womb") && Owner.Race != null)
                {
                    if (scr_System_Serializer.current.MasterList.humanoid_Races.GetReproduction(Owner.Race.ID, out var template))
                    {
                        switch (template.wombType)
                        {
                            case BodyInternal_Base_WombType.spontaneous:
                                inter.womb = new Womb_Spontaneous(inter, template);
                                break;

                            case BodyInternal_Base_WombType.induced:
                                inter.womb = new Womb_Induced(inter, template);
                                break;
                            case BodyInternal_Base_WombType.infertile:
                                inter.womb = new Womb_Infertile(inter, null);
                                break;
                            default:
                                Debug.LogError($"error unimplemented womb type {template.wombType}");
                                inter.womb = new Womb_Infertile(inter, null);
                                break;
                        }
                    }
                    // else, has womb but no cycle
                    else
                    {
                        inter.womb = new Womb_Infertile(inter, null);
                    }
                    inter.womb.ReEstablishParent(inter);
                    Owner.RegisterWomb(inter.womb);

                }
            }
        }
        // equip / cover indexes: created by ReEstablishParent above (EnsureSlotIndexes)
    }

    private int ownerRefID = -1;
    private Character_Trainable owner = null;
    [JsonIgnore] public Character_Trainable Owner
    {
        get
        {
            if (ownerRefID > -1 && owner == null) owner = scr_System_CampaignManager.current.FindInstanceByID(ownerRefID);
            return owner;
        }
    }

    private string OwnerName
    {
        get
        {
            if (Owner != null) return Owner.FirstName;
            else return "";
        }
    }
    private string OwnerRace
    {
        get
        {
            if (Owner != null) return Owner.Race.DisplayName;
            else return "";
        }
    }

    [JsonIgnore] public string DisplayName { get { return Base.DisplayName; } }
    [JsonIgnore] public string Tooltip { get { return String.Format(Base.Tooltip, OwnerRace); } }

    public bool hasTag(string tag) => hasTag(tag, false);

    public bool hasTag(string tag, bool includeArtificial)
    {
        if (Base.tags.Contains(tag)) return true;
        for (int i = 0; i < internals.Count; i++)
            if (internals[i].hasTag(tag)) return true;
        if (includeArtificial && artificialInternals != null)
        {
            for (int i = 0; i < artificialInternals.Count; i++)
                if (artificialInternals[i].hasTag(tag)) return true;
        }
        return false;
    }
    [JsonIgnore] public int sortOrder { get { return Base.sortOrder; } }

    public List<BodyInternal_Instance> internals = new List<BodyInternal_Instance>();
    /// <summary>Runtime-only artificial organs provided by items worn on this part (strap-on, dildo, onahole). Never serialized here.</summary>
    [JsonIgnore] public List<BodyInternal_Instance> artificialInternals = new List<BodyInternal_Instance>();

    [JsonIgnore] public List<BodyPartEquipSlot> availableSlots { get { return Base.AvailableSlots; } }
    [JsonIgnore] public List<BodyEquipLayer> equipLayers { get { return Base.equipLayers; } }

    public BodyInternal_Instance GetInternalByEquipRef(int equipRef)
    {
        foreach (BodyInternal_Instance i in internals) if (i.IsEquipped(equipRef)) return i;
        // a condom on a worn strap-on
        if (artificialInternals != null)
            for (int i = 0; i < artificialInternals.Count; i++)
                if (artificialInternals[i] != null && artificialInternals[i].IsEquipped(equipRef)) return artificialInternals[i];
        return null;
    }
    public BodyInternal_Instance GetRandInternalWithTagsLoose(List<string> tags)
    {
        var matches = internals.FindAll(x => Utility.ListContainsLoose(x.Base.tags, tags));
        if (artificialInternals != null && artificialInternals.Count > 0)
        {
            for (int i = 0; i < artificialInternals.Count; i++)
            {
                var art = artificialInternals[i];
                if (art?.Base != null && Utility.ListContainsLoose(art.Base.tags, tags))
                    matches.Add(art);
            }
        }
        return Utility.GetRandomElement(matches);
    }

    List<int> _equippedRefIDs = null;

    [JsonIgnore] public List<int> EquippedRefIDs { get
        {
            if (_equippedRefIDs == null)
            {
                _equippedRefIDs = contentsIndex.Values.ToList();
                _equippedRefIDs.RemoveAll(x => x == -1);
                Utility.DistinctInPlace(_equippedRefIDs);

            }
            return _equippedRefIDs;
        } }

    List<Item_Instance> _equippedItems = null;
    [JsonIgnore] 
    public List<Item_Instance> EquippedItems { get
        {
            if (_equippedItems == null)
            {
                _equippedItems = new List<Item_Instance>();
                foreach (var i in EquippedRefIDs)
                {
                    var item = ResolveEquip(i);
                    if (item != null) _equippedItems.Add(item);
                }
            }
            return _equippedItems;
        } }

    [JsonIgnore]
    public List<string> ItemTags
    {
        get
        {
            return this.Base.tags;
        }
    }

    ItemComponent_Weapon _weaponComp = null;
    ItemComponent_Defense _defenseComp = null;
    ItemComponentTemplate _template = null;
    protected ItemComponentTemplate template
    {
        get
        {
            if (_template == null) _template = new ItemComponentTemplate();
            return _template;
        }
    }
    [JsonIgnore]
    public ItemComponent_Weapon Comp_Weapon
    {
        get
        {
            if (this._weaponComp == null && Base.hasNaturalWeapon)
            {
                template.comp_Weapon = Base.NaturalWeapon;
                _weaponComp = new ItemComponent_Weapon();
                _weaponComp.CompTemplate = template;
            }
            return this._weaponComp;
        }
    }

    [JsonIgnore]
    public ItemComponent_Defense Comp_Defense
    {
        get
        {
            if (this._defenseComp == null && Base.hasNaturalDefense)
            {
                template.comp_Defense = Base.NaturalDefense;
                _defenseComp = new ItemComponent_Defense();
                _defenseComp.CompTemplate = template;
            }
            return this._defenseComp;
        }
    }

    DefenseStats _defense = null;
    [JsonIgnore]
    public DefenseStats Defense
    {
        get
        {
            if (this._defense == null && Comp_Defense != null)
            {
                this._defense = new DefenseStats();
                this._defense.Set(LocalizeDictionary.QueryThenParse("natural_armor_part").Replace("$part$", this.DisplayName), Comp_Defense);
            }
            return this._defense;
        }
    }

    //List<Item_Instance> equippedItems;
    [JsonProperty] Dictionary<string, int> coversIndex = new Dictionary<string, int>();
    [JsonProperty] Dictionary<string, int> contentsIndex = new Dictionary<string, int>();

    internal bool IsEquipped(int id) => id != -1 && contentsIndex != null && contentsIndex.ContainsValue(id);

    internal int GetLowerSkinEquipment()
        => contentsIndex != null && contentsIndex.TryGetValue("Skin||Lower", out int id) ? id : -1;

    /// <summary>Carries this "Layer||Slot" key as a main equip slot (slot an item is worn on, not covered).</summary>
    internal bool HasMainKey(string key) => contentsIndex != null && contentsIndex.ContainsKey(key);

    /// <summary>The item worn on this "Layer||Slot" main key, -1 when free.</summary>
    internal int GetMainRef(string key)
        => contentsIndex != null && contentsIndex.TryGetValue(key, out int id) ? id : -1;

    /// <summary>Wears the item on this "Layer||Slot" main key (cross-part main-slot equipping, Character_Body.EquipMainSlots).</summary>
    internal void SetMainRef(string key, int itemRefID)
    {
        if (contentsIndex == null || !contentsIndex.ContainsKey(key)) return;
        contentsIndex[key] = itemRefID;
        ClearEquipCache();
    }


    /// <summary>
    /// Return -1 fail, return 0 success return 1+ swapped gear
    /// </summary>
    /// <param name="itemRefID"></param>
    /// <param name="forceEquip"></param>
    /// <returns></returns>
    public bool EquipItem(Item_Instance item, ref List<BodyPartEquipSlot> slots, bool forceEquip = false, bool preserveProtected = false)
    {
        var comp = item.Comp_Equippable;
        bool equipped = false;
       // Debug.Log($"Equipping {String.Join(" ", slots)} + {comp.equipLayer} on {this.DisplayName}, allIndex [{String.Join(",", contentsIndex.Keys)}]");

        for (int i = slots.Count - 1; i >= 0; i--)
        {
            var slot = slots[i];
            string Tuple = comp.equipLayer.ToString() + "||" + slot.ToString();

            /// CODE START
            if (coversIndex.ContainsKey(Tuple))
            {
                //cannot equip same item into its main slot and cover slot -> both shoes equipped on same slot
                if (contentsIndex.ContainsKey(Tuple) && contentsIndex[Tuple] == item.RefID) continue;
                else if (coversIndex[Tuple] == -1)
                {
                    coversIndex[Tuple] = item.RefID;
                    // equip success
                    ClearEquipCache();
                    equipped = true;
                    slots.RemoveAt(i);
                }
                else if (coversIndex[Tuple] != -1 && coversIndex[Tuple] != item.RefID && forceEquip == true)
                {
                    var returnVal = coversIndex[Tuple];
                    if (preserveProtected && !Owner.Body.CanReplaceOutfitEquipment(returnVal)) continue;
                    Owner.UnequipItem(returnVal, -1, true);
                    if (coversIndex[Tuple] != -1) continue;
                    coversIndex[Tuple] = item.RefID;

                    ClearEquipCache();
                    // replace equipped
                    equipped = true;
                    slots.RemoveAt(i);
                }
            }
        }

        foreach (BodyInternal_Instance i in this.internals)
        {
            equipped = i.EquipItem(item, ref slots, forceEquip, preserveProtected) || equipped;
        }
        if (equipped) ClearEquipCache();
        return equipped;
    }

    /// <summary>
    /// If equip midway fail will unequip self
    /// </summary>
    /// <param name="item"></param>
    /// <param name="forceEquip"></param>
    /// <returns></returns>
    public bool EquipItem(Item_Instance item, bool forceEquip = false, bool preserveProtected = false)
    {
        var comp = item.Comp_Equippable;
        bool equipped = false;
        bool unequip = false;
        // Debug.Log($"Equipping {String.Join(" ", slots)} + {comp.equipLayer} on {this.DisplayName}, allIndex [{String.Join(",", contentsIndex.Keys)}]");

        // prevalidate
        if (!preserveProtected || Owner.Body.CanFitOutfitMainSlots(item, contentsIndex)) foreach (var slot in comp.equipSlot)
        {
            string Tuple = comp.equipLayer.ToString() + "||" + slot.ToString();

            /// CODE START
            if (contentsIndex.ContainsKey(Tuple))
            {
                if (contentsIndex[Tuple] == -1)
                {
                    contentsIndex[Tuple] = item.RefID;
                    // equip success
                    ClearEquipCache();
                    equipped = true;
                }
                else if (contentsIndex[Tuple] == item.RefID)
                {
                    // do nothing
                }
                else
                {
                    var returnVal = contentsIndex[Tuple];
                    Owner.UnequipItem(returnVal, -1, true);
                    if (contentsIndex[Tuple] != -1)
                    {
                        if (equipped) unequip = true;
                        equipped = false;
                        continue;
                    }
                    contentsIndex[Tuple] = item.RefID;

                    ClearEquipCache();
                    // replace equipped
                    equipped = true;
                }
            }
            else
            {
                if (equipped) unequip = true;
                equipped = false;
            }
        }
        
        if (unequip)
        {
            UnequipItem(item.RefID);
            equipped = false;
        }

        if (!equipped)
        {
            foreach (BodyInternal_Instance i in this.internals)
            {
                equipped = i.EquipItem(item, forceEquip, preserveProtected);
                if (equipped) break;
            }
        }


        if (equipped) ClearEquipCache();
        return equipped;
    }

    /// <summary>
    /// Mirrors EquipItem(item) without changing anything: true if this part (or one of its organs) would take the item;
    /// replaces = that would displace another item. False when the part lacks any of the item's equip slots:
    /// a part never takes an item partially (multi-part items equip through Character_Body.EquipMainSlots).
    /// </summary>
    public bool PreviewEquip(Item_Instance item, out bool replaces, bool preserveProtected = false)
    {
        replaces = false;
        var comp = item.Comp_Equippable;
        if (comp == null) return false;
        bool equipped = false, displaces = false;
        if (!preserveProtected || Owner.Body.CanFitOutfitMainSlots(item, contentsIndex)) foreach (var slot in comp.equipSlot)
        {
            string Tuple = comp.equipLayer.ToString() + "||" + slot.ToString();
            if (!contentsIndex.TryGetValue(Tuple, out var current))
            {
                equipped = false;
                displaces = false;
                break;
            }
            if (current == -1) equipped = true;
            else if (current != item.RefID)
            {
                equipped = true;
                displaces = true;
            }
        }
        if (equipped)
        {
            replaces = displaces;
            return true;
        }
        foreach (BodyInternal_Instance i in this.internals)
        {
            if (i.PreviewEquip(item, out replaces, preserveProtected)) return true;
        }
        replaces = false;
        return false;
    }

    /// <summary> the item behind a slot id - through the owner's body (registered items and virtual outfit pieces) </summary>
    Item_Instance ResolveEquip(int id)
    {
        if (id == -1) return null;
        if (Owner != null && Owner.Body != null) return Owner.Body.ResolveEquip(id);
        return id >= 0 ? scr_System_CampaignManager.current.FindItemInstanceByID(id) : null;
    }

    protected internal void ClearEquipCache()
    {
        _equippedItems = null;
        _equippedRefIDs = null;
        _combatActions = null;
        this.Owner.Body.ClearEquipCaches();
    }

    public bool UnequipItem(int itemRefID)
    {
        bool returnVal = false;
        /// CODE START
        if (contentsIndex.ContainsValue(itemRefID))
        {
            var list = contentsIndex.Keys.ToList();
            foreach (var key in list)
            {
                if (contentsIndex[key] == itemRefID)
                {
                    returnVal = true;
                    contentsIndex[key] = -1;
                }
            }
        }

        if (coversIndex.ContainsValue(itemRefID))
        {
            var list = coversIndex.Keys.ToList();
            foreach (var key in list)
            {
                if (coversIndex[key] == itemRefID)
                {
                    returnVal = true;
                    coversIndex[key] = -1;
                }
            }
        }

        // an organ item can also cover this part (crotch pasty: Clitoris + cover Lower) - clear the organ slots too
        foreach (BodyInternal_Instance i in this.internals) returnVal = i.UnequipItem(itemRefID) || returnVal;
        // a condom on a worn strap-on
        if (artificialInternals != null)
            for (int i = 0; i < artificialInternals.Count; i++)
                if (artificialInternals[i] != null) returnVal = artificialInternals[i].UnequipItem(itemRefID) || returnVal;
        if (returnVal) ClearEquipCache();
        return returnVal;
    }

    public void UnequipByLayer(BodyEquipLayer filter, Revealing revealingScoreFilter = Revealing.Erotic)
    {
        foreach(var layer in this.equipLayers)
        {
            if (layer < filter) continue;
            {
                foreach (BodyPartEquipSlot slot in this.availableSlots)
                {
                    var equip = this.GetEquip(layer, slot);
                    var comp = ResolveEquip(equip)?.Comp_Equippable;
                    if (comp != null && comp.revealing >= revealingScoreFilter)
                    {
                        Owner.UnequipItem(equip);
                    }
                }
                foreach (var organ in this.internals) organ.UnequipByLayer(layer, revealingScoreFilter);
            }
        }
    }

    public bool HasEquipByFilter(BodyEquipLayer layerFilter, int revealingScoreFilter = -1)
    {
        foreach(var layer in this.equipLayers)
        {
            if (layer <= layerFilter && layerFilter != BodyEquipLayer.None) continue;
            foreach (BodyPartEquipSlot slot in this.availableSlots)
            {
                var comp = ResolveEquip(this.GetEquip(layer, slot))?.Comp_Equippable;
                if (comp != null && (int)comp.revealing >= revealingScoreFilter) return true;
            }
        }
        return false;
    }

    public bool TryGetEquip(out Item_Instance value, BodyEquipLayer i, BodyPartEquipSlot j)
    {
        value = null;
        var v = GetEquip(i, j);
        if (v != -1) value = ResolveEquip(v);
        return value != null;
    }
    public bool TryGetCover(out Item_Instance value, BodyEquipLayer i, BodyPartEquipSlot j)
    {
        value = null;
        var v = GetCover(i, j);
        if (v != -1) value = ResolveEquip(v);
        return value != null;
    }
    protected int GetCover(BodyEquipLayer i, BodyPartEquipSlot j)
    {
        string Tuple = i.ToString() + "||" + j.ToString();
        if (coversIndex.ContainsKey(Tuple)) return coversIndex[Tuple];
        else return -1;
    }
    protected int GetEquip(BodyEquipLayer i, BodyPartEquipSlot j)
    {

        string Tuple = i.ToString() + "||" + j.ToString();
        if (contentsIndex.ContainsKey(Tuple)) return contentsIndex[Tuple];
        else return -1;
    }

    public Item_Instance GetRandArmor(BodyPartEquipSlot slot)
    {
        Item_Instance item;
        if (TryGetEquip(out item, BodyEquipLayer.Outer, slot) && item.Comp_Defense != null) return item;
        if (TryGetCover(out item, BodyEquipLayer.Outer, slot) && item.Comp_Defense != null) return item;
        if (TryGetEquip(out item, BodyEquipLayer.Inner, slot) && item.Comp_Defense != null) return item;
        if (TryGetCover(out item, BodyEquipLayer.Inner, slot) && item.Comp_Defense != null) return item;
        return null;
    }

    /// <summary>
    /// Coverage of the whole part: the most covered slot. Coverage is per slot (a hat on Hair does not cover Face),
    /// so callers asking about one slot / organ / part tag should use the slot-aware overloads instead.
    /// </summary>
    public int GetRevealingScore(BodyEquipLayer layer)
    {
        return GetRevealingScore(layer, this.availableSlots);
    }

    /// <summary> most covered of the given slots (slots this part doesn't have are ignored); 0 if none </summary>
    public int GetRevealingScore(BodyEquipLayer layer, IEnumerable<BodyPartEquipSlot> slots)
    {
        int score = 0;
        bool any = false;
        foreach (var slot in slots)
        {
            if (!this.availableSlots.Contains(slot)) continue;
            int s = GetSlotRevealingScore(slot, layer);
            if (!any || s > score) score = s;
            any = true;
        }
        return score;
    }

    /// <summary>
    /// Coverage of one slot by the layers above layer (None counts Skin+Inner+Outer, Skin counts Inner+Outer, ...),
    /// equipped and cover entries both. Below 2 = visible.
    /// </summary>
    public int GetSlotRevealingScore(BodyPartEquipSlot slot, BodyEquipLayer layer)
    {
        int score = 0;
        switch (layer)
        {
            case BodyEquipLayer.None:
                score += SlotRevealingBy(slot, BodyEquipLayer.Skin);
                goto case BodyEquipLayer.Skin;
            case BodyEquipLayer.Skin:
                score += SlotRevealingBy(slot, BodyEquipLayer.Inner);
                goto case BodyEquipLayer.Inner;
            case BodyEquipLayer.Inner:
                score += SlotRevealingBy(slot, BodyEquipLayer.Outer);
                goto case BodyEquipLayer.Outer;
            case BodyEquipLayer.Outer:
            /*    score += SlotRevealingBy(slot, BodyEquipLayer.Shell);
                goto case BodyEquipLayer.Shell;
            case BodyEquipLayer.Shell:*/
                break;
        }
        return score;
    }

    /// <summary>
    /// Item refs every coverage score on this thread treats as already taken off - the sex auto-undress plan simulating its
    /// removals (AutoUndressUtility, Docs/Interactions/Plan_SexAutoUndress.md). Null = none.
    /// </summary>
    [ThreadStatic] internal static HashSet<int> SimulatedOff;

    private int SlotRevealingBy(BodyPartEquipSlot slot, BodyEquipLayer layer)
    {
        string Tuple = layer.ToString() + "||" + slot.ToString();
        var off = SimulatedOff;
        var item = contentsIndex.TryGetValue(Tuple, out var content) && (off == null || !off.Contains(content)) ? ResolveEquip(content) : null;
        var cover = coversIndex.TryGetValue(Tuple, out var covering) && (off == null || !off.Contains(covering)) ? ResolveEquip(covering) : null;
        return SlotRevealingScore(item, cover);
    }

    internal static int SlotRevealingScore(Item_Instance item, Item_Instance cover)
        => (int)(item?.Comp_Equippable?.revealing ?? 0) + (int)(cover?.Comp_Equippable?.revealing ?? 0);

    /// <summary>
    /// Coverage of whatever on this part carries the tag: the part's own tag uses the slots from Base.tagCoverSlots
    /// (all slots if not listed), an organ's tag uses that organ's cover slots. Most covered match, -1 if nothing matches.
    /// </summary>
    public int GetRevealingScoreByTag(string tag, BodyEquipLayer layer)
    {
        int score = -1;
        if (Base.tags.Contains(tag)) score = Math.Max(score, GetRevealingScore(layer, Base.GetTagCoverSlots(tag)));
        foreach (BodyInternal_Instance i in internals)
        {
            if (i.hasTag(tag)) score = Math.Max(score, i.GetRevealingScore(layer));
        }
        if (artificialInternals != null)
        {
            for (int a = 0; a < artificialInternals.Count; a++)
            {
                var art = artificialInternals[a];
                if (art != null && art.hasTag(tag)) score = Math.Max(score, art.GetRevealingScore(layer));
            }
        }
        return score;
    }
}
