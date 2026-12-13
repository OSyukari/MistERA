using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// Per-character outfits, one per schedule key (faction membertype / recreation activity - see OutfitUtility).
/// <br/>Default clothes = every clothing item of the inventory. An outfit's pieces are virtual: unregistered
/// Item_Instance objects built from {baseID, nameOverwrite} with negative ids (-2, -3...), which the body slots
/// store like refIDs and Character_Body.ResolveEquip hands back. Nothing of an outfit ever enters the item registry
/// or an inventory, so outfits cost no item instances and can't be traded away.
/// <br/>NPCs change at changing furniture (com_furniture_changeOutfit, TryFindOutfitChangeNode) whenever
/// NeedsOutfitChange. The player is never auto-changed.
/// </summary>
public partial class Character_Wardrobe
{

    [JsonIgnore]
    public Hairstyle_Instance Hairstyle
    {
        get
        {
            return ActiveOutfit != null && ActiveOutfit.hairstyleOverride != null ? ActiveOutfit.hairstyleOverride : Owner.Body.Hairstyle;
        }
    }
    [JsonIgnore]
    public Traits EyeColor
    {
        get
        {
            var trait = ActiveOutfit != null ? ActiveOutfit.GetTraitWithParentID(OutfitUtility.trait_EyeColor) : null;
            if (trait != null) return trait;
            else return Owner.Stats.GetTraitByGroupID(OutfitUtility.trait_EyeColor);
        }
    }
    [JsonIgnore]
    public Traits HairColor
    {
        get
        {
            var trait = ActiveOutfit != null ? ActiveOutfit.GetTraitWithParentID(OutfitUtility.trait_HairColor) : null;
            if (trait != null) return trait;
            else return Owner.Stats.GetTraitByGroupID(OutfitUtility.trait_HairColor);
        }
    }
    [JsonIgnore]
    public Traits SkinColor
    {
        get
        {
            var trait = ActiveOutfit != null ? ActiveOutfit.GetTraitWithParentID(OutfitUtility.trait_SkinColor) : null;
            if (trait != null) return trait;
            else return Owner.Stats.GetTraitByGroupID(OutfitUtility.trait_SkinColor);
        }
    }
    [JsonIgnore]
    public Traits BodyType
    {
        get
        {
            var trait = ActiveOutfit != null ? ActiveOutfit.GetTraitWithParentID(OutfitUtility.trait_BodyType) : null;
            if (trait != null) return trait;
            else return Owner.Stats.GetTraitByGroupID(OutfitUtility.trait_BodyType);
        }
    }


    [JsonIgnore] Character_Trainable owner = null;
    [JsonIgnore] public Character_Trainable Owner { get { return owner; } }

    /// <summary> every schedule key the character has had (joined factions / booked activities), in order - for the wardrobe UI </summary>
    [JsonProperty] List<string> knownKeys = new List<string>();
    [JsonProperty] List<OutfitSet> outfits = new List<OutfitSet>();
    /// <summary> keys a data outfit (template preset / MemberType.outfit / RecreationActivity.outfit) was already offered for - never offered again, so a deleted outfit stays deleted </summary>
    [JsonProperty] List<string> seededKeys = new List<string>();

    /// <summary> key of the outfit currently put on ("" = default clothes) </summary>
    [JsonProperty] string activeKey = "";
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] bool? activePlayerEdited;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] OutfitSet activeVisitOutfit;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] int? activeVisitStart;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] string activeVisitFaction;
    /// <summary> the active outfit was edited after it was put on: change again to apply the edit </summary>
    [JsonProperty] bool activeOutdated = false;
    /// <summary> virtual slot id -> piece, copied when the outfit was put on (stable even if the outfit is edited) </summary>
    [JsonProperty] Dictionary<int, OutfitPiece> activePieces = new Dictionary<int, OutfitPiece>();
    /// <summary> which variants of the active outfit were put on (OutfitSet.Resolve signature) - a different result now = change again </summary>
    [JsonProperty] string activeVariantSignature = "";
    /// <summary> override layers of the active outfit as put on (variants included); null = saves from before variants: read the outfit's own </summary>
    [JsonProperty] List<BodyEquipLayer> activeOverrideLayers = null;

    [JsonIgnore] Dictionary<int, Item_Instance> virtualItems = new Dictionary<int, Item_Instance>();

    /// <summary> a sex toy piece of the active outfit and the inventory item worn for it (Plan_OutfitSexToys.md) </summary>
    public class ActiveToyPiece
    {
        public OutfitPiece piece;
        /// <summary> the owner's inventory item fitted (or being fitted) for the piece; -1 = none yet (none owned, retried on Redress) </summary>
        public int itemRef = -1;
        [JsonIgnore] Item_Instance probe;
        /// <summary> unregistered stand-in carrying the piece's slot (OutfitUtility.CreatePiece), for slot checks; built once </summary>
        [JsonIgnore] internal Item_Instance Probe => probe ??= OutfitUtility.CreatePiece(piece, out _);
    }
    /// <summary> toy pieces of the active outfit: never virtual items - fetched from the owner's inventory (FitToyPieces) </summary>
    [JsonProperty] List<ActiveToyPiece> activeToyPieces = new List<ActiveToyPiece>();
    /// <summary>
    /// The faction whose inventory the active outfit's toy pieces may borrow from when the owner has none: the active key's
    /// EditingFaction (the home for personal / activity outfits, the employer for uniforms), read live - never cached, so
    /// an outfit put on before (or a home that changed since) still borrows from the right place.
    /// </summary>
    Manageable ToySourceFaction => string.IsNullOrEmpty(activeKey) ? null : EditingFaction(activeKey);

    /// <summary> a toy borrowed from a faction inventory for a toy piece: returned there once it is off and no piece wants it </summary>
    public class BorrowedToy
    {
        public int itemRef = -1;
        public string factionID = "";
    }
    [JsonProperty] List<BorrowedToy> borrowedToys = new List<BorrowedToy>();
    [JsonProperty] Dictionary<int, bool> equipmentEventPieces;
    [JsonIgnore] HashSet<int> pendingEquipmentEvents;

    internal bool ManagesEquipmentEvent(int id) => equipmentEventPieces?.ContainsKey(id) == true;
    internal bool IsOutgoingPiece(int id) => equipmentEventPieces != null && equipmentEventPieces.TryGetValue(id, out bool wanted) && !wanted;

    bool HasConflictingRemoval(int id, ItemComponent_Equippable equip)
    {
        if (equipmentEventPieces == null || equip == null) return false;
        var incoming = activePieces[id];
        foreach (var change in equipmentEventPieces)
        {
            if (change.Value || !virtualItems.TryGetValue(change.Key, out var item)) continue;
            var outgoing = item.Comp_Equippable;
            if (outgoing == null || outgoing.equipLayer != equip.equipLayer
                || !owner.Body.IsEquipped(change.Key)) continue;
            var oldPiece = activePieces[change.Key];
            if (!string.IsNullOrEmpty(incoming.organID) && !string.IsNullOrEmpty(oldPiece.organID)
                && (incoming.organID != oldPiece.organID || incoming.organIndex != oldPiece.organIndex)) continue;
            foreach (var slot in equip.equipSlot)
                if (outgoing.equipSlot.Contains(slot)) return true;
        }
        return false;
    }

    /// <summary>
    /// The piece could be worn by the owner at all: its organ selector resolves, the wearer qualifies and the body has
    /// the slot (occupied or not). False = no retry can succeed; the piece is dropped like an ordinary one.
    /// </summary>
    bool CanEverWear(int id, Item_Instance item)
    {
        var comp = item?.Comp_Equippable;
        if (comp == null || !activePieces.TryGetValue(id, out var piece)) return false;
        if (!comp.CanBeWornBy(owner, out _, explain: false)) return false;
        if (!string.IsNullOrEmpty(piece.organID))
        {
            var organ = piece.GetOrgan(owner.Body);
            return organ != null && organ.PreviewEquip(item, out _);
        }
        return owner.Body.WouldFit(item);
    }

    bool HasReadyEquipmentChange()
    {
        if (equipmentEventPieces == null) return false;
        foreach (var change in equipmentEventPieces)
        {
            if (pendingEquipmentEvents?.Contains(change.Key) == true) continue;
            if (!virtualItems.TryGetValue(change.Key, out var item)) continue;
            var comp = item.Comp_Equippable;
            if (change.Value && comp != null && IsLayerStowed(comp.equipLayer)) continue;
            if (change.Value && !owner.Body.IsEquipped(change.Key) && !CanEverWear(change.Key, item)) continue;
            if (comp == null || EquipmentEventUtility.IsCoolingDown(owner,
                change.Value ? comp.EquipEventID : comp.UnequipEventID)) continue;
            if (owner.Body.IsEquipped(change.Key) != change.Value
                && (!change.Value || !HasConflictingRemoval(change.Key, comp))) return true;
        }
        return false;
    }

    void RequestEquipmentChange(int id, bool equip)
    {
        var item = GetVirtualItem(id);
        var comp = item?.Comp_Equippable;
        if (comp == null || EquipmentEventUtility.IsCoolingDown(owner, equip ? comp.EquipEventID : comp.UnequipEventID)
            || (equip && HasConflictingRemoval(id, comp))) return;
        pendingEquipmentEvents ??= new HashSet<int>();
        if (!pendingEquipmentEvents.Add(id)) return;
        var piece = activePieces[id];
        var target = equip ? piece.GetOrgan(owner.Body) : null;
        bool StillWanted() => equipmentEventPieces.TryGetValue(id, out bool desired) && desired == equip
            && (!equip || target != null || string.IsNullOrEmpty(piece.organID));
        void Complete(bool _)
        {
            pendingEquipmentEvents.Remove(id);
            if (equipmentEventPieces.TryGetValue(id, out bool desired)
                && !desired && !owner.Body.IsEquipped(id))
            {
                equipmentEventPieces.Remove(id);
                activePieces.Remove(id);
                virtualItems.Remove(id);
                owner.ClearRedressCache();
                owner.Redress();
            }
        }

        string eventID = equip ? comp.EquipEventID : comp.UnequipEventID;
        bool accepted = equip
            ? owner.RequestEquipItem(id, true, target: target, stillWanted: StillWanted, finished: Complete)
            : owner.RequestUnequipItem(id, unequipArmor: true, stillWanted: StillWanted, finished: Complete);
        if (string.IsNullOrEmpty(eventID) || !accepted) Complete(accepted);
    }

    public Character_Wardrobe() { }

    /// <summary> creation and load: link the owner, seed the template's preset outfits for keys not present yet </summary>
    public void ReEstablishParent(Character_Trainable c)
    {
        owner = c;
        if (knownKeys == null) knownKeys = new List<string>();
        if (outfits == null) outfits = new List<OutfitSet>();
        if (activePieces == null) activePieces = new Dictionary<int, OutfitPiece>();
        if (activeToyPieces == null) activeToyPieces = new List<ActiveToyPiece>();
        activeToyPieces.RemoveAll(x => x == null || x.piece == null);
        if (borrowedToys == null) borrowedToys = new List<BorrowedToy>();
        borrowedToys.RemoveAll(x => x == null);
        if (equipmentEventPieces != null)
        {
            // every event piece is an active piece; a save that lost one (edited / older build) would throw on lookup
            List<int> orphaned = null;
            foreach (var id in equipmentEventPieces.Keys)
                if (!activePieces.ContainsKey(id)) (orphaned ??= new List<int>()).Add(id);
            if (orphaned != null) foreach (var id in orphaned) equipmentEventPieces.Remove(id);
            foreach (var id in equipmentEventPieces.Keys) GetVirtualItem(id);
        }
        if (seededKeys == null) seededKeys = new List<string>();
        if (playerOutfits == null) playerOutfits = new List<OutfitSet>();
        if (randomOutfitKeys == null) randomOutfitKeys = new HashSet<string>();
        if (activeRandomSelections == null) activeRandomSelections = new Dictionary<string, string>();
        playerOutfits.RemoveAll(x => x == null || string.IsNullOrEmpty(x.key));
        foreach (var edited in playerOutfits)
        {
            edited.playerEdited = true;
            RegisterKey(edited.key);
        }
        outfits.RemoveAll(x => x == null || string.IsNullOrEmpty(x.key));

        var seed = c?.Template?.outfits;
        if (seed == null) return;
        foreach (var o in seed)
        {
            if (o == null) continue;
            SeedOutfit(o.key, o);
        }
    }

    /// <summary>
    /// Offer a data outfit for key (template preset, MemberType.outfit, RecreationActivity.outfit): copied in once per
    /// key, unless the wardrobe already has an outfit for it (a character's own preset beats a membertype's).
    /// </summary>
    void SeedOutfit(string key, OutfitSet source)
    {
        if (string.IsNullOrEmpty(key) || source == null) return;
        RegisterKey(key);
        if (seededKeys.Contains(key)) return;
        seededKeys.Add(key);
        if (GetAutomaticOutfit(key) != null) return;
        var copy = source.Clone();
        copy.key = key;
        outfits.Add(copy);
        InvalidateWanted();
    }

    // ---------------- keys / outfits ---------------- //

    [JsonIgnore] public IReadOnlyList<string> KnownKeys { get { return knownKeys; } }
    [JsonIgnore] public IReadOnlyList<OutfitSet> Outfits { get { return outfits; } }

    public void RegisterKey(string key)
    {
        if (string.IsNullOrEmpty(key) || knownKeys.Contains(key)) return;
        knownKeys.Add(key);
    }

    /// <summary>
    /// The character holds memberType in jobGiver (Manageable.AddToFaction, a booking acting under it, and lazily while
    /// resolving the scheduled outfit): register its key and copy in the type's outfit (MemberType.outfit) once. A
    /// recreation membership (MemberType.recreation) registers every one of its activities too. Returns the key.
    /// </summary>
    public string RegisterMemberType(I_IsJobGiver jobGiver, MemberType memberType)
    {
        if (jobGiver == null || memberType == null) return "";
        var key = OutfitUtility.MemberTypeKey(jobGiver.FactionID, memberType);
        RegisterKey(key);
        var source = memberType.OutfitKeyType?.ResolveOutfitFor(owner);
        if (source != null) SeedOutfit(key, source);
        var activities = memberType.recreation?.activities;
        if (activities != null) foreach (var a in activities) if (a != null) RegisterActivity(jobGiver.FactionID, a);
        return key;
    }

    /// <summary>
    /// After loading (Character_Trainable.PostReloadUpdate): register the keys of every faction membership and booking the
    /// character has now - saves from before the keys were tracked only knew the outfits' keys.
    /// </summary>
    public void RegisterCurrentKeys()
    {
        var f = owner?.FactionManager;
        if (f == null) return;
        foreach (var faction in f.Factions)
        {
            if (faction != null) RegisterMemberType(faction, faction.GetMemberType(owner));
        }
        foreach (var b in f.RecreationBookings)
        {
            if (b == null || b.Faction == null) continue;
            if (b.MemberType != null) RegisterMemberType(b.Faction, b.MemberType);
            RegisterActivity(b.Faction.FactionID, RecreationUtility.ResolveActivity(f, b));
        }
    }

    /// <summary> the character books / visits activity at factionID: register its key and copy in its outfit once. Returns the key. </summary>
    public string RegisterActivity(string factionID, RecreationActivity activity)
    {
        var key = OutfitUtility.ActivityKey(factionID, activity);
        RegisterKey(key);
        var source = activity?.ResolveOutfitFor(owner);
        if (source != null) SeedOutfit(key, source);
        return key;
    }

    /// <summary>
    /// Every outfit slot to list (wardrobe UI), outfit or not: the reserved keys (always), then the known membertype /
    /// activity keys still in effect (IsCurrentKey), available preparation activities, and the unclassified pool.
    /// Keys no longer in effect (a faction left, an old post) stay stored -
    /// rejoining lists them again with their outfit; generic membertype keys and party keys are not listed.
    /// </summary>
    public List<WardrobeEntry> GetEntries()
    {
        var result = new List<WardrobeEntry>();
        foreach (var key in OutfitUtility.ReservedKeys) result.Add(new WardrobeEntry(key, GetOutfit(key)));
        foreach (var key in knownKeys)
        {
            if (key.StartsWith(PoolPrefix))
            {
                result.Add(new WardrobeEntry(key, GetPlayerOutfit(key)));
                continue;
            }
            var kind = OutfitUtility.ParseKey(key, out _, out _);
            if (kind != OutfitKeyKind.MemberType && kind != OutfitKeyKind.Activity) continue;
            if (!IsCurrentKey(key) && !preparationActivities.ContainsKey(key)) continue;
            result.Add(new WardrobeEntry(key, GetOutfit(key)));
        }
        return result;
    }

    /// <summary>
    /// The key belongs to what the character has now: a reserved key; a membertype key of a faction the character holds
    /// that type in (or a booking acts under); an activity key of a held recreation membership's activities, or of a
    /// booking's activity. Generic and party keys: false.
    /// </summary>
    public bool IsCurrentKey(string key)
    {
        var kind = OutfitUtility.ParseKey(key, out var factionID, out _);
        if (kind == OutfitKeyKind.Reserved) return true;
        if (kind != OutfitKeyKind.MemberType && kind != OutfitKeyKind.Activity) return false;
        var f = owner?.FactionManager;
        if (f == null) return false;

        foreach (var faction in f.Factions)
        {
            if (faction == null || faction.FactionID != factionID) continue;
            var memberType = faction.GetMemberType(owner);
            if (memberType == null) continue;
            if (kind == OutfitKeyKind.MemberType && OutfitUtility.MemberTypeKey(factionID, memberType) == key) return true;
            var activities = memberType.recreation?.activities;
            if (kind == OutfitKeyKind.Activity && activities != null && activities.Exists(a => a != null && OutfitUtility.ActivityKey(factionID, a) == key)) return true;
        }
        foreach (var b in f.RecreationBookings)
        {
            if (b == null || b.Faction == null || b.Faction.FactionID != factionID) continue;
            if (kind == OutfitKeyKind.MemberType && b.MemberType != null && OutfitUtility.MemberTypeKey(factionID, b.MemberType) == key) return true;
            if (kind == OutfitKeyKind.Activity && OutfitUtility.ActivityKey(factionID, RecreationUtility.ResolveActivity(f, b)) == key) return true;
        }
        return false;
    }

    public OutfitSet GetOutfit(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        return GetPlayerOutfit(key) ?? outfits.Find(x => x.key == key);
    }

    /// <summary> add or replace the outfit of outfit.key (a copy is stored). Editing the worn outfit applies at the next change. </summary>
    public void SetOutfit(OutfitSet outfit)
    {
        if (outfit == null || string.IsNullOrEmpty(outfit.key)) return;
        outfits.RemoveAll(x => x.key == outfit.key);
        outfits.Add(outfit.Clone());
        RegisterKey(outfit.key);
        if (activeVisitOutfit == null && outfit.key == activeKey) activeOutdated = true;
        InvalidateWanted();
    }

    /// <summary> an outfit held elsewhere (a party's) was edited: if it is the worn one, change again to apply the edit </summary>
    public void NotifyOutfitEdited(string key)
    {
        if (activeVisitOutfit == null && !string.IsNullOrEmpty(key) && key == activeKey) activeOutdated = true;
        // a party outfit's variants may have changed too
        InvalidateWanted();
    }

    public void RemoveOutfit(string key)
    {
        if (playerOutfits.RemoveAll(x => x.key == key) + outfits.RemoveAll(x => x.key == key) > 0)
        {
            if (activeVisitOutfit == null && key == activeKey) activeOutdated = true;
            InvalidateWanted();
        }
    }

    // ---------------- active outfit ---------------- //

    [JsonIgnore] public string ActiveKey { get { return activeKey; } }
    [JsonIgnore] internal bool HasActiveVisitOutfit => activeVisitOutfit != null;

    /// <summary> the outfit of key is put on, as it currently is (not edited since) </summary>
    public bool IsWearing(string key) { return !string.IsNullOrEmpty(key) && key == activeKey && !activeOutdated; }

    /// <summary> the outfit currently worn (null = default clothes, or the worn outfit was removed from the wardrobe) </summary>
    [JsonIgnore] public OutfitSet ActiveOutfit
    {
        get
        {
            if (activeVisitOutfit != null) return activeVisitOutfit;
            if (string.IsNullOrEmpty(activeKey) || activeKey.StartsWith("@party:", System.StringComparison.Ordinal)
                || activePlayerEdited == null) return ResolveOutfit(activeKey);
            return (activePlayerEdited.Value ? GetPlayerOutfit(activeKey) : GetAutomaticOutfit(activeKey))
                ?? GetFilteredFallbackOutfit(activeKey);
        }
    }

    /// <summary> outfit of any key: a party key (Manageable_Party.OutfitKey) resolves through the character's current party, others through the wardrobe </summary>
    OutfitSet ResolveOutfit(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (key.StartsWith("@party:"))
        {
            var party = WardrobeParty;
            return party != null && party.OutfitKey == key ? party.GetOutfit(owner) : null;
        }
        return GetOutfit(key) ?? GetFilteredFallbackOutfit(key);
    }

    /// <summary>
    /// The party whose wardrobe the character wears now: the locked party, else the current party while it is active
    /// (resting included), not the player's, or the character stands in its room (gathering failed / expedition just
    /// over - same rule as Character_Trainable.isScheduleSleep). Null = not in a party.
    /// </summary>
    [JsonIgnore] public Manageable_Party WardrobeParty
    {
        get
        {
            var f = owner?.FactionManager;
            if (f == null) return null;
            if (f.CurrentLockedParty != null) return f.CurrentLockedParty;
            var p = f.CurrentParty;
            if (p == null) return null;
            if (p.isActive || !p.isPlayerFaction) return p;
            if (p.Room != null && p.Room.RoomChara.Contains(owner)) return p;
            return null;
        }
    }

    /// <summary>
    /// The layer is put away for now: the worn party outfit's party is resting and the outfit doesn't keep the layer
    /// (restKeepLayers). Redress leaves such layers off until the rest is over.
    /// </summary>
    public bool IsLayerStowed(BodyEquipLayer layer)
    {
        var party = WardrobeParty;
        if (party == null || party.Job == null || !party.Job.isResting || activeKey != party.OutfitKey) return false;
        var outfit = party.GetOutfit(owner);
        if (outfit == null || outfit.restKeepLayers == null || outfit.restKeepLayers.Count == 0) return false;
        return !outfit.restKeepLayers.Contains(layer);
    }

    /// <summary> the character's party started resting (Job_Expedition): take off the layers the party outfit doesn't keep for rest </summary>
    public void OnPartyRestStart()
    {
        if (owner == null || IsPlayer || scr_System_CentralControl.current.isSafeMode) return;
        foreach (var layer in OutfitUtility.AllLayers)
        {
            if (IsLayerStowed(layer)) owner.Undress(layer, Revealing.Erotic, true, false);
        }
    }

    /// <summary> the active outfit replaces the default clothes of this layer (Redress leaves inventory clothes of it off) </summary>
    public bool OverridesLayer(BodyEquipLayer layer)
    {
        var outfit = ActiveOutfit;
        if (outfit == null) return false;
        if (activeOverrideLayers != null) return activeOverrideLayers.Contains(layer);
        return outfit.Overrides(layer);
    }

    // ---------------- variants (season / holiday) ---------------- //

    List<string> ContextTags()
    {
        var tags = new List<string>();
        OutfitUtility.GetContextTags(owner, tags);
        return tags;
    }

    /// <summary> the key an outfit counts as when worn now: a #default resolving to nothing is the plain default clothes ("") </summary>
    string EffectiveKey(OutfitSet outfit, List<string> tags)
    {
        if (outfit == null) return "";
        if (outfit.key == OutfitUtility.Key_Default && outfit.Resolve(tags, out _).IsEmpty) return "";
        return outfit.key;
    }

    /// <summary> the outfit would resolve to other variants now than when it was put on (the season / holiday changed) </summary>
    bool VariantsChanged(OutfitSet outfit)
    {
        if (outfit == null) return false;
        outfit.Resolve(ContextTags(), out var signature);
        return signature != (activeVariantSignature ?? "");
    }

    public bool IsActivePiece(int id) { return id <= -2 && activePieces.ContainsKey(id); }

    /// <summary> the virtual item of an active piece id (built lazily, also after loading); null if not an active piece </summary>
    public Item_Instance GetVirtualItem(int id)
    {
        if (virtualItems.TryGetValue(id, out var item)) return item;
        if (!activePieces.TryGetValue(id, out var piece)) return null;
        item = OutfitUtility.BuildVirtualItem(piece, id);
        if (item != null) virtualItems[id] = item;
        return item;
    }

    /// <summary> virtual items of every active piece (worn or taken off) </summary>
    [JsonIgnore] public List<Item_Instance> ActivePieceItems
    {
        get
        {
            var list = new List<Item_Instance>(activePieces.Count);
            GetActivePieceItems(list);
            return list;
        }
    }

    /// <summary> ActivePieceItems into a caller's list (appended, not cleared) - no allocation </summary>
    public void GetActivePieceItems(List<Item_Instance> into)
    {
        foreach (var id in activePieces.Keys)
        {
            var item = GetVirtualItem(id);
            if (item != null) into.Add(item);
        }
    }

    // ---------------- schedule ---------------- //

    /// <summary>
    /// The outfit the current schedule asks for, with the job giver it belongs to, by priority:
    /// <br/>1. the active recreation activity's valid assignment, unclassified fallback, or permitted supplied outfit;
    /// <br/>2. the active membertype's (faction-specific key, then the generic key);
    /// <br/>3. at home (the active job giver is the priority home and the character is in its rooms): the own home outfit
    /// (#home, or #home_temp when the priority home is the temporary home - no fallback between them);
    /// <br/>else null = default clothes. Keys met here are registered and get their data outfit copied in (old saves).
    /// </summary>
    public OutfitSet GetScheduledOutfit(out I_IsJobGiver jobGiver)
        => GetScheduledOutfit(out jobGiver, out _);

    OutfitSet GetScheduledOutfit(out I_IsJobGiver jobGiver, out int? visitStart)
    {
        jobGiver = null;
        visitStart = null;
        if (owner == null || owner.FactionManager == null) return null;
        var f = owner.FactionManager;
        // in a party only the party's wardrobe counts: its outfit for the character, else the default clothes
        var party = WardrobeParty;
        if (party != null)
        {
            var partyOutfit = party.GetOutfit(owner);
            if (partyOutfit != null) jobGiver = party;
            return partyOutfit;
        }

        var currentBooking = f.GetEffectiveBooking();
        var booking = VisitForWardrobe(currentBooking);
        if (booking?.visitOutfit != null)
        {
            visitStart = booking.AbsStart;
            jobGiver = booking.Faction;
            return booking.visitOutfit;
        }
        var walkInOutfit = GetWalkInOutfit(out var walkInVenue, out int walkInStart);
        if (walkInOutfit != null)
        {
            visitStart = walkInStart;
            jobGiver = walkInVenue;
            return walkInOutfit;
        }

        var giver = f.CurrentActiveJobGiver;
        if (giver == null) return null;
        bool isVisit = currentBooking != null && (I_IsJobGiver)currentBooking.Faction == giver;
        if (isVisit && !currentBooking.wardrobePrepared && currentBooking.GetActivity(f) != null) return null;

        var memberType = (isVisit ? currentBooking.MemberType : null) ?? giver.GetMemberType(owner);
        if (memberType != null)
        {
            var outfit = SelectMemberOutfit(giver, memberType, isVisit && currentBooking.GetActivity(f) != null, Today);
            if (outfit != null)
            {
                jobGiver = giver;
                return outfit;
            }
        }

        var home = PriorityHome(out bool isTemp);
        if (home != null && giver == (I_IsJobGiver)home && OutfitUtility.IsInLocaleOf(owner, home))
        {
            var homeOutfit = PersonalOutfit(isTemp ? OutfitUtility.Key_HomeTemp : OutfitUtility.Key_Home);
            if (homeOutfit != null)
            {
                jobGiver = home;
                return homeOutfit;
            }
        }
        return null;
    }

    /// <summary> the priority home (HomeFactions[0]); isTemp = it is the temporary home </summary>
    Manageable PriorityHome(out bool isTemp)
    {
        isTemp = false;
        var f = owner?.FactionManager;
        if (f == null || f.HomeFactions.Count < 1) return null;
        var home = f.HomeFactions[0];
        isTemp = home != null && home == f.Faction_Home_Temporary;
        return home;
    }

    /// <summary>
    /// The outfit to wear right here, right now: the scheduled outfit (none scheduled = #default, the default clothes),
    /// unless it is limitToLocaleFaction and the character is outside its job giver's rooms - then the default clothes
    /// (change back before leaving, change into it on arrival). keepCurrent = the scheduled outfit is already worn
    /// (stepping out during the shift changes nothing). Null = the plain default clothes.
    /// </summary>
    bool MatchesActive(OutfitSet outfit, int? visitStart, string visitFaction)
    {
        return outfit != null && outfit.key == activeKey
            && (activePlayerEdited == null || activePlayerEdited == outfit.playerEdited)
            && activeVisitStart == visitStart && activeVisitFaction == visitFaction;
    }

    /// <param name="canPutOnHere"> the wanted outfit may be put on where the character stands (limitToLocaleFaction) </param>
    OutfitSet GetWantedOutfit(out bool keepCurrent, out bool canPutOnHere, out int? visitStart, out string visitFaction)
    {
        keepCurrent = false;
        // the player picked this for the current schedule block (Character_Wardrobe_Assignment): wins over the schedule, put on anywhere
        if (TryGetAssignedOutfit(out var assigned))
        {
            visitStart = null;
            visitFaction = null;
            canPutOnHere = true;
            keepCurrent = MatchesActive(assigned, null, null) && !activeOutdated;
            return assigned;
        }
        var scheduled = GetScheduledOutfit(out var giver, out visitStart);
        visitFaction = visitStart.HasValue ? giver?.FactionID : null;
        if (scheduled == null)
        {
            scheduled = PersonalOutfit(OutfitUtility.Key_Default);
            giver = null;   // the default clothes belong nowhere: worn anywhere
        }
        canPutOnHere = scheduled == null || !scheduled.limitToLocaleFaction || giver == null || OutfitUtility.IsInLocaleOf(owner, giver);
        if (MatchesActive(scheduled, visitStart, visitFaction) && !activeOutdated)
        {
            keepCurrent = true;
            return scheduled;
        }
        if (!canPutOnHere)
        {
            visitStart = null;
            visitFaction = null;
            return PersonalOutfit(OutfitUtility.Key_Default);
        }
        return scheduled;
    }

    [JsonIgnore] bool IsPlayer { get { return owner != null && scr_System_CampaignManager.current != null && scr_System_CampaignManager.current.Player == owner; } }

    /// <summary> the schedule asks for different clothes than worn (NPCs only - the player is never auto-changed) </summary>
    [JsonIgnore] public bool NeedsOutfitChange
    {
        get
        {
            if (owner == null || IsPlayer) return false;
            // sleeping / about to sleep: the sleep clothes are put on at the bed (PrepareForSleep), changed out of after waking
            if (owner.isSleeping || owner.shouldSleep) return false;
            // a player party changes clothes only once under way (Job_Expedition lets members go change at the camp):
            // before departure - queued, gathering, gathering failed but still at the camp - keep what is worn
            var party = WardrobeParty;
            if (party != null && party.isPlayerFaction && party.Job != null && party.Job.status < Job_Expedition.ExpeditionStatus.active) return false;
            RefreshWanted();
            // the right outfit, but the worn clothes drifted from it (e.g. changed by hand), or the season / holiday
            // calls for other variants: put it on again - where it may be put on
            if (wantedKeepCurrent) return wantedCanPutOnHere && (HasReadyEquipmentChange()
                || IsActiveOutfitDisturbed() || wantedSignature != (activeVariantSignature ?? ""));
            if (wantedEffectiveKey != activeKey) return true;
            return activeOutdated || HasReadyEquipmentChange()
                || (wantedEffectiveKey.Length != 0 && !MatchesActive(wantedOutfit, wantedVisitStart, wantedVisitFaction));
        }
    }

    /// <summary> com_furniture_changeOutfit result: put on what the schedule wants now (no-op if already worn) </summary>
    public void ApplyWanted()
    {
        if (owner == null) return;
        // also called by results / events right after a context change, before the next job search notes it
        InvalidateWanted();
        RefreshWanted();
        if (wantedKeepCurrent && (!wantedCanPutOnHere || (!HasReadyEquipmentChange()
            && !IsActiveOutfitDisturbed() && wantedSignature == (activeVariantSignature ?? ""))))
        {
            owner.Redress();
            return;
        }
        if (wantedEffectiveKey == activeKey && !activeOutdated && HasReadyEquipmentChange()
            && !IsActiveOutfitDisturbed() && (wantedEffectiveKey.Length == 0
                || MatchesActive(wantedOutfit, wantedVisitStart, wantedVisitFaction)))
        {
            ApplyEquipmentChanges();
            return;
        }
        ApplyOutfit(wantedOutfit, wantedVisitStart, wantedVisitFaction);
    }

    // ---------------- wanted outfit cache ---------------- //

    // The schedule and equipment mutation hooks invalidate the cache. A chosen visit outfit is fixed on the booking.
    [JsonIgnore] bool wantedValid = false;
    [JsonIgnore] Manageable wantedHome = null;
    [JsonIgnore] bool wantedHomeManaged = false;
    [JsonIgnore] I_IsJobGiver wantedGiver = null;
    [JsonIgnore] bool wantedGiverManaged = false;
    [JsonIgnore] OutfitSet wantedOutfit = null;
    [JsonIgnore] int? wantedVisitStart;
    [JsonIgnore] string wantedVisitFaction;
    [JsonIgnore] bool wantedKeepCurrent = false;
    [JsonIgnore] bool wantedCanPutOnHere = false;
    /// <summary> OutfitSet.Resolve signature of wantedOutfit for today's context tags </summary>
    [JsonIgnore] string wantedSignature = "";
    /// <summary> EffectiveKey of wantedOutfit </summary>
    [JsonIgnore] string wantedEffectiveKey = "";

    // the schedule context the cache was built for
    [JsonIgnore] I_IsJobGiver lastJobFaction = null;
    [JsonIgnore] I_IsJobGiver lastLocaleFaction = null;
    [JsonIgnore] MemberType lastMemberType = null;
    [JsonIgnore] RecreationActivity lastActivity = null;
    [JsonIgnore] RecreationBooking lastVisit;
    [JsonIgnore] OutfitSet lastWalkInOutfit;
    [JsonIgnore] int lastDay = -1;

    public void InvalidateWanted()
    {
        wantedValid = false;
        refusedVisit = null;
        InvalidateRandomCache();
    }

    /// <summary>
    /// Character_Trainable.TryGetJob, every job search: drops the wanted outfit when what it is chosen from changed -
    /// the job / locale faction, the active membertype or activity, or the day (season / holiday variants).
    /// </summary>
    public void NoteScheduleContext(I_IsJobGiver jobFaction, I_IsJobGiver localeFaction)
    {
        var f = owner?.FactionManager;
        if (f == null) return;
        // same as CurrentActiveMemberType / CurrentActiveActivity, from the job faction already resolved by the caller
        var party = jobFaction as Manageable_Party;
        var booking = party == null ? f.GetEffectiveBooking() : null;
        bool activeBooking = booking != null && (I_IsJobGiver)booking.Faction == jobFaction;
        var memberType = (activeBooking ? booking.MemberType : null) ?? jobFaction?.GetMemberType(owner);
        var activity = activeBooking ? booking.GetActivity(f) : null;
        var visit = party == null ? VisitForWardrobe(booking) : null;
        var walkInOutfit = party == null ? GetWalkInOutfit(out _, out _) : null;
        int day = scr_System_Time.current != null ? scr_System_Time.current.getAbsoluteDay() : -1;
        if (jobFaction == lastJobFaction && localeFaction == lastLocaleFaction && memberType == lastMemberType
            && activity == lastActivity && visit == lastVisit && walkInOutfit == lastWalkInOutfit && day == lastDay) return;
        lastJobFaction = jobFaction;
        lastLocaleFaction = localeFaction;
        lastMemberType = memberType;
        lastActivity = activity;
        lastVisit = visit;
        lastWalkInOutfit = walkInOutfit;
        lastDay = day;
        CheckAssignment(jobFaction);
        InvalidateWanted();
    }

    void RefreshWanted()
    {
        var home = ResponsibleHome;
        var giver = owner?.FactionManager?.CurrentActiveJobGiver;
        bool homeManaged = home?.isPlayerFaction == true;
        bool giverManaged = giver?.isPlayerFaction == true;
        if (wantedValid && wantedHome == home && wantedHomeManaged == homeManaged
            && wantedGiver == giver && wantedGiverManaged == giverManaged) return;
        wantedHome = home; wantedHomeManaged = homeManaged;
        wantedGiver = giver; wantedGiverManaged = giverManaged;
        wantedOutfit = GetWantedOutfit(out wantedKeepCurrent, out wantedCanPutOnHere, out wantedVisitStart, out wantedVisitFaction);
        wantedSignature = "";
        wantedEffectiveKey = "";
        if (wantedOutfit != null)
        {
            // one resolve for both the variant signature and EffectiveKey
            var resolved = wantedOutfit;
            if (!wantedVisitStart.HasValue && wantedOutfit.variants?.Count > 0)
                resolved = wantedOutfit.Resolve(ContextTags(), out wantedSignature);
            wantedEffectiveKey = wantedOutfit.key == OutfitUtility.Key_Default && resolved.IsEmpty ? "" : wantedOutfit.key;
        }
        wantedValid = true;
    }

    /// <summary>
    /// The active outfit is worn, but not as it should be: one of its pieces is kept off by another item in its slot
    /// (Redress only fills empty slots, so it can't fix that), or own clothes are worn again on a layer the outfit
    /// overrides. Event-handled outfit pieces have their own reconciliation and retry checks.
    /// </summary>
    bool IsActiveOutfitDisturbed()
    {
        var outfit = ActiveOutfit;
        if (outfit == null || owner == null || owner.Body == null) return false;
        var body = owner.Body;

        foreach (var id in activePieces.Keys)
        {
            if (ManagesEquipmentEvent(id)) continue;
            if (body.IsEquipped(id)) continue;
            var piece = GetVirtualItem(id);
            if (piece != null && !HasConflictingRemoval(id, piece.Comp_Equippable)
                && body.IsBlockedByOtherItem(piece, preserveProtected: HasActiveVisitOutfit)) return true;
        }

        foreach (var layer in OutfitUtility.AllLayers)
        {
            if (!OverridesLayer(layer)) continue;
            // same slots ApplyOutfit's Character_Trainable.Undress(layer) goes through
            foreach (BodyPart_Instance part in body.Body)
            {
                foreach (BodyPartEquipSlot slot in part.availableSlots)
                {
                    if (!part.TryGetEquip(out var worn, layer, slot) || worn.RefID <= -2) continue;
                    var comp = worn.Comp_Equippable;
                    if (comp != null && !EquipmentEventUtility.IsCoolingDown(owner, comp.UnequipEventID)) return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Going to sleep (Character_Trainable.Sleep, at the bed, before the consciousness snapshot so waking up doesn't
    /// read it as clothes removed while asleep). NPCs only.
    /// <br/>- The worn outfit keeps layers for sleep (sleepKeepLayers): take off only the other layers.
    /// <br/>- Else, outside a party: change into the own sleep outfit (#sleep, or #sleep_temp at the temporary home - no
    /// fallback between them).
    /// <br/>- Else strip the inner and outer layers.
    /// <br/>Taken-off clothes come back through Redress after waking. Safe mode never strips.
    /// </summary>
    public void PrepareForSleep()
    {
        if (owner == null || owner.Body == null || IsPlayer) return;
        // going to bed ends a player-picked outfit: next time the original one is worn
        ClearAssignment();
        var active = ActiveOutfit;
        if (active != null && active.sleepKeepLayers != null && active.sleepKeepLayers.Count > 0)
        {
            if (scr_System_CentralControl.current.isSafeMode) return;
            foreach (var layer in new[] { BodyEquipLayer.Outer, BodyEquipLayer.Inner, BodyEquipLayer.Skin })
            {
                // toys follow the toy rules (overrideInternal on an outfit change), never a layer strip
                if (!active.sleepKeepLayers.Contains(layer)) owner.Undress(layer, Revealing.Erotic, true, false, keepTags: OutfitUtility.ToyTags);
            }
            return;
        }

        // in a party only the party's wardrobe counts: no own sleep clothes there
        if (WardrobeParty == null)
        {
            PriorityHome(out bool isTemp);
            string sleepKey = isTemp ? OutfitUtility.Key_SleepTemp : OutfitUtility.Key_Sleep;
            var sleepOutfit = PersonalOutfit(sleepKey);
            if (sleepOutfit == null && !scr_System_CentralControl.current.isSafeMode)
                sleepOutfit = GetFilteredFallbackOutfit(sleepKey);
            if (sleepOutfit != null)
            {
                if (sleepOutfit.key != activeKey || activeOutdated || VariantsChanged(sleepOutfit)) ApplyOutfit(sleepOutfit);
            }
            return;
        }
        if (scr_System_CentralControl.current.isSafeMode) return;
        owner.Undress(BodyEquipLayer.Outer, Revealing.Erotic, true, false);
        owner.Undress(BodyEquipLayer.Inner, Revealing.Erotic, true, false);
    }

    /// <summary>
    /// Change into target (null = default clothes): take the current outfit's pieces off, resolve target for today's
    /// context tags (variants - OutfitSet.Resolve), take off the worn items of every layer it overrides (armor too,
    /// equipment events can defer changes), wear its pieces, then Redress fills empty slots from the inventory - for null
    /// that is the whole default outfit. A #default resolving to nothing counts as null.
    /// </summary>
    public void ApplyOutfit(OutfitSet target) => ApplyOutfit(target, null, null);

    void ApplyOutfit(OutfitSet target, int? visitStart, string visitFaction)
    {
        if (owner == null || owner.Body == null) return;
        var body = owner.Body;
        string previousActiveKey = activeKey;
        OutfitSet worn = null;
        string signature = "";
        if (target != null)
        {
            worn = visitStart.HasValue || !(target.variants?.Count > 0) ? target : target.Resolve(ContextTags(), out signature);
            if (target.key == OutfitUtility.Key_Default && worn.IsEmpty) worn = null;
        }

        foreach (var id in activePieces.Keys.ToList())
        {
            var comp = GetVirtualItem(id)?.Comp_Equippable;
            if (ManagesEquipmentEvent(id) || (comp != null
                && (!string.IsNullOrEmpty(comp.EquipEventID) || !string.IsNullOrEmpty(comp.UnequipEventID))))
            {
                equipmentEventPieces ??= new Dictionary<int, bool>();
                equipmentEventPieces[id] = false;
                continue;
            }
            if (body.IsEquipped(id)) owner.UnequipItem(id, -1, true);
            activePieces.Remove(id);
            virtualItems.Remove(id);
        }
        activeKey = "";
        activePlayerEdited = null;
        activeVisitOutfit = null;
        activeVisitStart = null;
        activeVisitFaction = null;
        activeOutdated = false;
        activeVariantSignature = "";
        activeOverrideLayers = null;
        // Keep removal history for equipment still owned by the wardrobe or inventory.
        owner.PruneTakenOff();

        string newActiveKey = worn != null ? target.key : "";
        if (!string.IsNullOrEmpty(previousActiveKey) && previousActiveKey != newActiveKey)
            ClearRandomSelectionForPoolKey(previousActiveKey);

        var toyPieces = new List<OutfitPiece>();

        if (worn != null)
        {
            activeOverrideLayers = new List<BodyEquipLayer>();
            foreach (var layer in new[] { BodyEquipLayer.Outer, BodyEquipLayer.Inner, BodyEquipLayer.Skin })
            {
                if (!worn.Overrides(layer)) continue;
                activeOverrideLayers.Add(layer);
                // toys are never taken off by a layer override: overrideInternal decides (ReconcileToyPieces)
                owner.Undress(layer, Revealing.Erotic, true, false, keepTags: OutfitUtility.ToyTags, skipWardrobeEventPieces: true);
            }

            activeKey = target.key;
            activePlayerEdited = target.playerEdited;
            activeVisitOutfit = visitStart.HasValue ? worn : null;
            activeVisitStart = visitStart;
            activeVisitFaction = visitFaction;
            activeVariantSignature = signature;
            if (worn.pieces != null)
            {
                for (int i = 0; i < worn.pieces.Count; i++)
                {
                    var piece = worn.pieces[i];
                    if (piece == null) continue;
                    if (OutfitUtility.IsToyPiece(piece))
                    {
                        toyPieces.Add(piece);
                        continue;
                    }
                    int existingID = -1;
                    if (equipmentEventPieces != null)
                    {
                        foreach (var existing in equipmentEventPieces)
                        {
                            if (existing.Value || !activePieces[existing.Key].Matches(piece)) continue;
                            existingID = existing.Key;
                            break;
                        }
                    }
                    if (existingID != -1)
                    {
                        equipmentEventPieces[existingID] = true;
                        continue;
                    }
                    int id = -2 - i;
                    while (activePieces.ContainsKey(id)) id--;
                    activePieces[id] = piece.Clone();
                    var item = GetVirtualItem(id);
                    if (item == null)
                    {
                        activePieces.Remove(id);
                        continue;
                    }
                    var comp = item.Comp_Equippable;
                    if (!string.IsNullOrEmpty(comp.EquipEventID) || !string.IsNullOrEmpty(comp.UnequipEventID))
                    {
                        equipmentEventPieces ??= new Dictionary<int, bool>();
                        equipmentEventPieces[id] = true;
                    }
                    else if (!HasConflictingRemoval(id, comp)) owner.EquipItem(id, true);
                }
            }

            // Keep a visit's temporarily blocked pieces available to redress once their slots are clear.
            // Legacy outfits still drop pieces that didn't stay on.
            foreach (var id in activePieces.Keys.ToList())
            {
                if (ManagesEquipmentEvent(id) || visitStart.HasValue || body.IsEquipped(id)
                    || HasConflictingRemoval(id, GetVirtualItem(id)?.Comp_Equippable)) continue;
                Debug.LogWarning($"Character_Wardrobe {owner.FirstName}: outfit [{activeKey}] piece [{activePieces[id].baseID}] could not stay on, dropped (another piece of the outfit uses its slot?)");
                activePieces.Remove(id);
                virtualItems.Remove(id);
            }
        }

        // the default clothes (no outfit) take toys out like #inventory does
        ReconcileToyPieces(toyPieces, worn == null || worn.OverridesInternal);

        ApplyEquipmentChanges();

        // active pieces / override layers changed - not all of it goes through an equip
        owner.ClearRedressCache();
        owner.PortraitManager?.InvalidateOutfitPortraits();
        // activeKey / activeOutdated changed: keepCurrent
        InvalidateWanted();
        owner.Redress();
        owner.PortraitManager.ClearHandlerCache();
    }

    void ApplyEquipmentChanges()
    {
        var body = owner.Body;
        if (equipmentEventPieces != null)
        {
            foreach (var change in equipmentEventPieces.ToArray())
            {
                if (change.Value) continue;
                if (body.IsEquipped(change.Key)) RequestEquipmentChange(change.Key, false);
                else if (pendingEquipmentEvents?.Contains(change.Key) != true)
                {
                    equipmentEventPieces.Remove(change.Key);
                    activePieces.Remove(change.Key);
                    virtualItems.Remove(change.Key);
                }
            }
            foreach (var change in equipmentEventPieces.ToArray())
            {
                if (!change.Value || body.IsEquipped(change.Key)) continue;
                var item = GetVirtualItem(change.Key);
                if (pendingEquipmentEvents?.Contains(change.Key) != true && !CanEverWear(change.Key, item))
                {
                    // like an ordinary piece that can't stay on: retrying could never fit it
                    Debug.LogWarning($"Character_Wardrobe {owner.FirstName}: outfit [{activeKey}] piece [{(activePieces.TryGetValue(change.Key, out var dropped) ? dropped.baseID : change.Key.ToString())}] can't be worn, dropped (missing organ or slot, or wearer requirements)");
                    equipmentEventPieces.Remove(change.Key);
                    activePieces.Remove(change.Key);
                    virtualItems.Remove(change.Key);
                    continue;
                }
                var comp = item?.Comp_Equippable;
                if (comp != null && !IsLayerStowed(comp.equipLayer)) RequestEquipmentChange(change.Key, true);
            }
        }

    }

    // ---------------- sex toy pieces (Docs/Wardrobe/Plan_OutfitSexToys.md) ---------------- //

    bool IsToyClaimed(int itemRef, ActiveToyPiece except)
    {
        for (int i = 0; i < activeToyPieces.Count; i++)
            if (activeToyPieces[i] != except && activeToyPieces[i].itemRef == itemRef) return true;
        return false;
    }

    /// <summary>
    /// Outfit change (ApplyOutfit): the new outfit's toy pieces replace the old ones. Every worn toy the owner owns: one
    /// matching a new piece is kept for it (no refit); one in a slot a new piece wants - or any when overrideInternal - is
    /// taken off through its unequip event (the event decides: a locked / event-owned device may stay on). The rest stay on
    /// as ordinary inventory items. Pieces without a toy are fitted by FitToyPieces (Redress).
    /// </summary>
    void ReconcileToyPieces(List<OutfitPiece> pieces, bool overrideInternal)
    {
        activeToyPieces.Clear();
        for (int i = 0; i < pieces.Count; i++) activeToyPieces.Add(new ActiveToyPiece { piece = pieces[i].Clone() });
        var body = owner.Body;
        var inventory = owner.Inventory;
        if (body == null || inventory == null) return;

        var refs = new List<int>(body.EquippedItemRefs);
        var seen = new HashSet<int>();
        List<Item_Instance> leftover = null;
        for (int r = 0; r < refs.Count; r++)
        {
            if (refs[r] < 0 || !seen.Add(refs[r])) continue;
            var item = scr_System_CampaignManager.current.FindItemInstanceByID(refs[r]);
            if (item == null || !OutfitUtility.IsSexToy(item) || !inventory.Contains(item)) continue;
            ActiveToyPiece keeper = null;
            for (int p = 0; p < activeToyPieces.Count; p++)
            {
                var state = activeToyPieces[p];
                if (state.itemRef < 0 && OutfitUtility.ToyMatchesPiece(item, state.piece, worn: true)) { keeper = state; break; }
            }
            if (keeper != null) keeper.itemRef = item.RefID;
            else (leftover ??= new List<Item_Instance>()).Add(item);
        }
        if (leftover != null)
        {
            for (int i = 0; i < leftover.Count; i++)
            {
                var item = leftover[i];
                // a borrowed toy goes back to its faction once it is off (the event may take its time)
                if (overrideInternal || OccupiesWantedToySlot(item))
                    owner.RequestUnequipItem(item.RefID, unequipArmor: true, finished: _ => ReturnBorrowedToys());
            }
        }
        ReturnBorrowedToys();
    }

    /// <summary>
    /// Borrowed toys (BorrowedToy) that are off and wanted by no toy piece go back to their faction's inventory - kept by
    /// the owner if that faction is gone. Lost ones (no longer in the owner's inventory) are forgotten. Not during a sex
    /// scene (the scene moves its toys itself).
    /// </summary>
    void ReturnBorrowedToys()
    {
        if (borrowedToys == null || borrowedToys.Count == 0 || owner?.Body == null || owner.Inventory == null) return;
        if (owner.CurrentJob is Job_Sex_Group) return;
        var campaign = scr_System_CampaignManager.current;
        for (int i = borrowedToys.Count - 1; i >= 0; i--)
        {
            var record = borrowedToys[i];
            var item = campaign.FindItemInstanceByID(record.itemRef);
            if (item == null || !owner.Inventory.Contains(item)) { borrowedToys.RemoveAt(i); continue; }
            if (owner.Body.IsEquipped(item.RefID) || IsToyClaimed(item.RefID, null)
                || EquipmentEventUtility.IsPending(owner, item.RefID, true)) continue;
            borrowedToys.RemoveAt(i);
            var faction = campaign.FindFactionByID(record.factionID);
            if (faction?.Inventory == null) continue;
            owner.Inventory.Remove(item);
            faction.Inventory.AddItem(item);
        }
    }

    /// <summary> the worn toy sits in a slot a toy piece still without its toy wants </summary>
    bool OccupiesWantedToySlot(Item_Instance item)
    {
        var slots = item.Comp_Equippable?.equipSlot;
        if (slots == null || slots.Count == 0) return false;
        for (int p = 0; p < activeToyPieces.Count; p++)
        {
            var state = activeToyPieces[p];
            if (state.itemRef >= 0) continue;
            var wanted = state.Probe?.Comp_Equippable?.equipSlot;
            if (wanted == null) continue;
            for (int s = 0; s < slots.Count; s++)
                if (wanted.Contains(slots[s])) return true;
        }
        return false;
    }

    /// <summary>
    /// Redress (Character_Trainable.Redress): return borrowed toys no longer used, then fit the active outfit's toy pieces
    /// that have no toy on. A piece whose toy is gone (sold, lost) or came off is without a toy again, silently. The toy
    /// comes from the owner's own inventory, else is borrowed from the outfit's faction inventory (ToySourceFaction) -
    /// one split off a stack - and is fitted through its equip event. None found: retried at the next Redress.
    /// Not during a sex scene (the scene handles its toys); no fitting in safe mode.
    /// </summary>
    internal void FitToyPieces()
    {
        if (owner?.Body == null || owner.Inventory == null || owner.CurrentJob is Job_Sex_Group) return;
        ReturnBorrowedToys();
        if (activeToyPieces == null || activeToyPieces.Count == 0 || scr_System_CentralControl.current.isSafeMode) return;
        for (int p = 0; p < activeToyPieces.Count; p++)
        {
            var state = activeToyPieces[p];
            if (HasToy(state)) continue;
            state.itemRef = -1;
            var toy = FindToyFor(state, out var source);
            if (toy != null) FitToy(state, toy, source);
        }
    }

    /// <summary> the piece's toy is still the owner's and worn, or its fitting is under way </summary>
    bool HasToy(ActiveToyPiece state)
    {
        if (state.itemRef < 0) return false;
        var current = scr_System_CampaignManager.current.FindItemInstanceByID(state.itemRef);
        return current != null && owner.Inventory.Contains(current)
            && (owner.Body.IsEquipped(current.RefID) || EquipmentEventUtility.IsPending(owner, current.RefID, true));
    }

    /// <summary>
    /// Character_Trainable.CanRedress(None): a toy piece without its toy could get one now - a toy is available (own or the
    /// outfit faction's), its fit event isn't cooling down and the slot is free. Makes NPCs take the redress job, whose
    /// Redress runs FitToyPieces; without it a piece left empty at the outfit change (slot still busy, no toy yet) would
    /// wait for an unrelated Redress.
    /// </summary>
    internal bool HasFittableToyPiece()
    {
        if (owner?.Body == null || owner.Inventory == null || activeToyPieces == null || activeToyPieces.Count == 0) return false;
        if (scr_System_CentralControl.current.isSafeMode || owner.CurrentJob is Job_Sex_Group) return false;
        for (int p = 0; p < activeToyPieces.Count; p++)
        {
            var state = activeToyPieces[p];
            if (HasToy(state)) continue;
            var toy = FindToyFor(state, out _);
            if (toy == null) continue;
            // worn where the piece wants it (fitted by hand): Redress only records it
            if (owner.Body.IsEquipped(toy.RefID)) return true;
            var probe = state.Probe;
            var comp = toy.Comp_Equippable;
            if (probe == null || comp == null || EquipmentEventUtility.IsCoolingDown(owner, comp.EquipEventID)) continue;
            if (CanFitToy(probe, ToyTargetOrgan(probe))) return true;
        }
        return false;
    }

    /// <summary>
    /// The organ a one-slot toy goes into (dildo / egg / plug in Vagina / Anus...), picked the way the player's slot choice
    /// picks it (EquipmentEventUtility.RequestSlotConfiguration): the first own organ offering the slot, preferring a free
    /// one. The fit event finds the organ through it (EquipmentEventUtility.GetEventEquipmentOrgan) and runs the insertion
    /// act into it. Null: a multi-slot toy (double strap-on) or no organ offers the slot - EquipItem places it.
    /// </summary>
    BodyInternal_Instance ToyTargetOrgan(Item_Instance item)
    {
        var comp = item?.Comp_Equippable;
        if (comp == null || comp.equipSlot.Count != 1) return null;
        var slot = comp.equipSlot[0];
        string skinKey = comp.equipLayer + "||" + slot;
        BodyInternal_Instance occupied = null;
        var internals = owner.Body.Internals;
        for (int i = 0; i < internals.Count; i++)
        {
            var organ = internals[i];
            if (organ.IsArtificial || !organ.availableSlots.Contains(slot)) continue;
            if ((comp.InsertIntoInternal && organ.canContain) || organ.GetSkinEquipment(skinKey) == -1) return organ;
            if (occupied == null) occupied = organ;
        }
        return occupied;
    }

    /// <summary> the toy goes on without displacing anything: into organ when it has one, else wherever EquipItem puts it </summary>
    bool CanFitToy(Item_Instance item, BodyInternal_Instance organ)
    {
        if (organ == null) return owner.Body.CanEquipWithoutReplacing(item);
        return item.Comp_Equippable.CanBeWornBy(owner, out _, explain: false) && organ.PreviewEquip(item, out bool replaces) && !replaces;
    }

    /// <summary>
    /// A toy for the piece: from the owner's inventory - one already worn where it wants (fitted by hand) first, then a
    /// single one, then a stack - else from the outfit's faction inventory (source = the inventory it is in).
    /// </summary>
    Item_Instance FindToyFor(ActiveToyPiece state, out Inventory source)
    {
        source = owner.Inventory;
        var own = FindToyIn(owner.Inventory, state, checkWorn: true);
        if (own != null) return own;
        source = ToySourceFaction?.Inventory;
        return source != null ? FindToyIn(source, state, checkWorn: false) : null;
    }

    Item_Instance FindToyIn(Inventory inventory, ActiveToyPiece state, bool checkWorn)
    {
        var body = owner.Body;
        Item_Instance single = null, stack = null;
        var contents = inventory.Contents;
        for (int i = 0; i < contents.Count; i++)
        {
            var item = contents[i];
            if (item == null || item.Count <= 0 || item.markForDelete || item.RefID < 0) continue;
            bool worn = checkWorn && body.IsEquipped(item.RefID);
            if (!OutfitUtility.ToyMatchesPiece(item, state.piece, worn) || IsToyClaimed(item.RefID, state)) continue;
            if (worn) return item;
            if (item.Count == 1) { if (single == null) single = item; }
            else if (stack == null) stack = item;
        }
        return single ?? stack;
    }

    /// <param name="source"> the inventory the toy is in: the owner's, or a faction's (borrowed - moved to the owner until returned) </param>
    void FitToy(ActiveToyPiece state, Item_Instance item, Inventory source)
    {
        var body = owner.Body;
        if (body.IsEquipped(item.RefID)) { state.itemRef = item.RefID; return; }
        // a preconfigured variant (_vagina / _anus) becomes its configurable base first, so it can take the piece's slot
        var comp = EquipmentEventUtility.NormalizeConfigurableItem(item);
        if (comp == null) return;
        bool setSlot = comp.RequiresSlotConfig && state.piece.slot != BodyPartEquipSlot.None;
        var previousSlot = item.boundEquipSlot;
        if (setSlot) item.SetBoundEquipSlot(state.piece.slot);
        // into the organ explicitly, like the player's fitting: the fit event's insertion act needs to find it there
        var organ = ToyTargetOrgan(item);
        bool fits = CanFitToy(item, organ);
        if (setSlot) item.SetBoundEquipSlot(previousSlot);
        if (!fits) return;

        // one toy per piece: a stack gives one away (toys never merge back - ItemComponent_BodyInternal.canMergeWith)
        bool borrowed = source != owner.Inventory;
        if (item.Count > 1)
        {
            var one = source.Split(item, 1);
            if (one == null) return;
            owner.Inventory.AddItem(one);
            item = one;
            previousSlot = BodyPartEquipSlot.None;
        }
        else if (borrowed)
        {
            source.Remove(item);
            owner.Inventory.AddItem(item);
        }
        // the equip event needs it in the owner's inventory; ReturnBorrowedToys gives it back once it is off and unwanted
        if (borrowed)
        {
            borrowedToys.Add(new BorrowedToy { itemRef = item.RefID, factionID = ToySourceFaction?.FactionID ?? "" });
            ItemUseNoteUtility.Note(source, owner, item.BaseID, 1, LocalizeDictionary.QueryThenParse("faction_report_itemUse_outfit"));
        }
        if (setSlot) item.SetBoundEquipSlot(state.piece.slot);

        int refID = item.RefID;
        var fitted = item;
        var restoreSlot = previousSlot;
        state.itemRef = refID;
        bool StillWanted() => activeToyPieces.Contains(state) && state.itemRef == refID;
        void Finished(bool committed)
        {
            if (committed || body.IsEquipped(refID)) return;
            if (state.itemRef == refID) state.itemRef = -1;
            if (setSlot) fitted.SetBoundEquipSlot(restoreSlot);
        }
        // prep: the toy's own fit event may lick / deepthroat it first (its data, Plan_OutfitSexToys.md)
        if (!owner.RequestEquipItem(refID, true, target: organ, stillWanted: StillWanted, finished: Finished, prep: true)) Finished(false);
    }
}
