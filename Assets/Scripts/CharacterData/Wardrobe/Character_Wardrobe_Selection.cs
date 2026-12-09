using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

public partial class Character_Wardrobe
{
    public const string PoolPrefix = "@wardrobe:";
    // Legacy outfits remain untouched automatic/template outfits. Editing never destroys the supplied alternative.
    [JsonProperty] List<OutfitSet> playerOutfits = new List<OutfitSet>();
    /// <summary>Slot keys where the player explicitly toggled "use random outfit" ON.</summary>
    [JsonProperty] HashSet<string> randomOutfitKeys = new HashSet<string>();
    /// <summary>Sticky random pool selection per slot key (slotKey -> @wardrobe:... poolKey), cleared when replaced by another outfit.</summary>
    [JsonProperty] Dictionary<string, string> activeRandomSelections = new Dictionary<string, string>();
    [JsonIgnore] readonly Dictionary<string, RecreationActivity> preparationActivities = new Dictionary<string, RecreationActivity>();
    [JsonIgnore] readonly Dictionary<string, List<OutfitSet>> validRandomCache = new Dictionary<string, List<OutfitSet>>();
    [JsonIgnore] readonly Dictionary<string, OutfitSet> filteredFallbackCache = new Dictionary<string, OutfitSet>();
    [JsonIgnore] int validRandomCacheDay = -1;

    [JsonIgnore] public Manageable ResponsibleHome => owner?.FactionManager?.Faction_Home_Temporary ?? owner?.FactionManager?.Faction_Home;
    [JsonIgnore] public IReadOnlyList<OutfitSet> PlayerOutfits => playerOutfits;

    [JsonIgnore] RecreationBooking earlyVisit;
    [JsonIgnore] RecreationBooking refusedVisit;
    [JsonIgnore] Manageable refusedVisitHome;
    [JsonIgnore] bool refusedVisitPlayerHome;
    [JsonIgnore] bool refusedVisitPlayerVenue;
    [JsonIgnore] MemberType refusedVisitType;
    [JsonIgnore] Character_Personality refusedVisitPersonality;
    [JsonIgnore] DressCode refusedVisitDressCode;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] int? walkInActivityRef;

    [JsonIgnore] DressCode _cachedDressCode;
    [JsonIgnore] bool _dressCodeCached;
    [JsonIgnore] Character_Personality _cachedDressCodePersonality;
    [JsonIgnore] Humanoid_GenderAppearance _cachedDressCodeAppearance;

    /// <summary>
    /// Lazy-cached base dress code for this character: uses the personality's explicit dressCodeID (walking Fallback)
    /// if valid, otherwise resolves through Character_Personalities.defaultDressCodes using static actor/appearance/gender tags.
    /// </summary>
    [JsonIgnore]
    public DressCode DressCode
    {
        get
        {
            var personality = owner?.Relationships?.Personality;
            var appearance = owner != null ? owner.Appearance : default;
            if (_dressCodeCached && _cachedDressCodePersonality == personality && _cachedDressCodeAppearance == appearance)
                return _cachedDressCode;
            _cachedDressCodePersonality = personality;
            _cachedDressCodeAppearance = appearance;
            _cachedDressCode = ResolveBaseDressCode(personality);
            _dressCodeCached = true;
            return _cachedDressCode;
        }
    }

    public void InvalidateDressCode()
    {
        _dressCodeCached = false;
        _cachedDressCode = null;
        InvalidateWanted();
    }

    DressCode ResolveBaseDressCode(Character_Personality personality)
    {
        if (scr_System_CentralControl.current != null && scr_System_CentralControl.current.isSafeMode)
            return DressCode.Empty;
        var explicitCode = personality?.ExplicitDressCode;
        if (explicitCode != null) return explicitCode;
        var index = scr_System_Serializer.current?.MasterList?.Character_Personalities;
        if (index == null) return DressCode.Empty;
        return index.ResolveDefaultDressCode(GetDressCodeTagList());
    }

    List<string> GetDressCodeTagList()
    {
        var tags = new List<string>();
        OutfitUtility.GetDressCodeTags(owner, tags);
        return tags;
    }

    internal void NoteWalkInOutfit(int activityRef)
    {
        walkInActivityRef = activityRef;
        InvalidateWanted();
    }

    OutfitSet GetWalkInOutfit(out Manageable venue, out int start)
    {
        venue = null;
        start = 0;
        if (!walkInActivityRef.HasValue) return null;
        var job = scr_System_CampaignManager.current?.FindJobInstanceByID(walkInActivityRef.Value, false) as Job_Activity;
        if (job != null && job.Phase != ActivityPhase.Ended) return job.GetWalkInOutfit(owner, out venue, out start);
        walkInActivityRef = null;
        return null;
    }

    internal bool PrepareVisitOutfit(RecreationBooking booking)
    {
        if (!booking.wardrobePrepared)
        {
            var venue = booking.Faction;
            var activity = booking.GetActivity(owner.FactionManager);
            var type = booking.MemberType ?? venue.GetMemberType(owner);
            var home = ResponsibleHome;
            bool playerHome = home?.isPlayerFaction == true;
            bool playerVenue = venue.isPlayerFaction;
            var personality = owner.Relationships?.Personality;
            var dressCode = DressCode;
            if (refusedVisit == booking && refusedVisitHome == home && refusedVisitPlayerHome == playerHome
                && refusedVisitPlayerVenue == playerVenue && refusedVisitType == type && refusedVisitPersonality == personality
                && refusedVisitDressCode == dressCode)
                return false;

            if (!TryActivityOutfit(venue, activity, type, booking.day, out var outfit, out _, visitStart: booking.AbsStart))
            {
                refusedVisit = booking;
                refusedVisitHome = home;
                refusedVisitPlayerHome = playerHome;
                refusedVisitPlayerVenue = playerVenue;
                refusedVisitType = type;
                refusedVisitPersonality = personality;
                refusedVisitDressCode = dressCode;
                return false;
            }
            booking.visitOutfit = outfit;
            booking.wardrobePrepared = true;
            InvalidateWanted();
        }
        if (booking.AbsStart == RecreationBooking.AbsoluteHour(Today, scr_System_Time.current.getCurrentTime().Hour + 1)
            && earlyVisit != booking)
        {
            earlyVisit = booking;
            InvalidateWanted();
        }
        return true;
    }

    RecreationBooking VisitForWardrobe(RecreationBooking current)
    {
        if (earlyVisit == null) return current;
        int nextHour = scr_System_Time.current.getCurrentTime().Hour + 1;
        if (earlyVisit.AbsStart != RecreationBooking.AbsoluteHour(Today, nextHour)
            || owner.FactionManager.GetEffectiveBooking(nextHour % 24, nextHour / 24) != earlyVisit)
        {
            earlyVisit = null;
            return current;
        }
        return earlyVisit;
    }

    public OutfitSet GetPlayerOutfit(string key) => playerOutfits?.Find(o => o != null && o.key == key);
    public OutfitSet GetAutomaticOutfit(string key) => outfits.Find(o => o.key == key);

    public Manageable EditingFaction(string key)
    {
        var kind = OutfitUtility.ParseKey(key, out var factionID, out _);
        // Activity and personal clothing belong to the responsible home, uniforms to their assigning faction.
        if (kind == OutfitKeyKind.MemberType)
            return scr_System_CampaignManager.current.FindFactionByID(factionID);
        if (key == OutfitUtility.Key_Home || key == OutfitUtility.Key_Sleep) return owner?.FactionManager?.Faction_Home;
        if (key == OutfitUtility.Key_HomeTemp || key == OutfitUtility.Key_SleepTemp) return owner?.FactionManager?.Faction_Home_Temporary;
        return ResponsibleHome;
    }

    public bool CanEdit(string key) => !OutfitUtility.IsHardcodedNonEditableKey(key) && EditingFaction(key)?.isPlayerFaction == true;

    public List<OutfitPiece> AvailablePieces(string key)
    {
        var result = new List<OutfitPiece>();
        var inventory = EditingFaction(key)?.Inventory;
        if (inventory == null) return result;
        foreach (var item in inventory.Contents)
        {
            if (item == null || item.Count <= 0 || item.markForDelete || item.RefID < 0 || result.Any(p => p.baseID == item.BaseID)) continue;
            // sex toys are never faction-stock pieces: the editor lists them from the owner's inventory (AvailableToyPieces)
            if (OutfitUtility.IsSexToy(item)) continue;
            var piece = OutfitPiece.FromItem(item);
            if (piece != null) result.Add(piece);
        }
        if (scr_System_CentralControl.current?.isSafeMode != true)
        {
            foreach (var item in Masterlist_Items.Instance.Index.List)
            {
                if (!item.Tags.Contains("wardrobe_only") || result.Any(p => p.baseID == item.ID) || OutfitUtility.IsSexToy(item)) continue;
                var piece = new OutfitPiece(item.ID);
                if (OutfitUtility.CanBePiece(piece, out _)) result.Add(piece);
            }
        }
        return result.OrderBy(p => p.DisplayName).ToList();
    }

    /// <summary>
    /// Every wearable sex toy as an outfit piece, owned or not (the editor disables the unowned ones): one piece per
    /// selectable slot for a slot-selectable toy, one for a fixed-slot toy. Preconfigured hidden variants (convertToBaseID)
    /// are left out - their configurable base covers them. Empty in safe mode.
    /// </summary>
    public List<OutfitPiece> AvailableToyPieces()
    {
        var result = new List<OutfitPiece>();
        if (scr_System_CentralControl.current?.isSafeMode == true) return result;
        foreach (var item in Masterlist_Items.Instance.Index.List)
        {
            if (!OutfitUtility.IsSexToy(item) || OutfitUtility.ToyBaseID(item.ID) != item.ID) continue;
            ItemComponentTemplate_Equippable equip = null;
            for (int i = 0; i < item.itemComps_Template.Count && equip == null; i++) equip = item.itemComps_Template[i]?.comp_Equippable;
            if (equip == null) continue;
            if (equip.requiresSlotConfig)
            {
                if (equip.selectableEquipSlots == null) continue;
                foreach (var slot in equip.selectableEquipSlots)
                {
                    var piece = new OutfitPiece(item.ID) { slot = slot };
                    if (OutfitUtility.CanBePiece(piece, out _)) result.Add(piece);
                }
            }
            else
            {
                var piece = new OutfitPiece(item.ID);
                if (OutfitUtility.CanBePiece(piece, out _)) result.Add(piece);
            }
        }
        return result;
    }

    /// <summary>A detached draft. Missing stock is removed only from this draft; cancel never changes the saved outfit.</summary>
    public OutfitSet BeginEdit(string key, out int removed)
    {
        removed = 0;
        if (!CanEdit(key)) return null;
        var draft = GetOutfit(key)?.Clone() ?? new OutfitSet { key = key, overrideSkin = false, overrideInner = true, overrideOuter = true };
        draft.playerEdited = true;
        var available = new HashSet<string>(AvailablePieces(key).Select(p => p.baseID));
        // toy pieces come from the owner's inventory, not the faction stock: kept (a shortage shows in the editor, ToyRequirements)
        removed += draft.pieces.RemoveAll(p => p == null || (!OutfitUtility.IsToyPiece(p) && !available.Contains(p.baseID)));
        foreach (var v in draft.variants)
            if (v?.pieces != null) removed += v.pieces.RemoveAll(p => p == null || (!OutfitUtility.IsToyPiece(p) && !available.Contains(p.baseID)));
        return draft;
    }

    /// <summary> one toy base an outfit asks for: how many of its toy pieces use it, how many the owner has, how many its faction lends </summary>
    public struct ToyRequirement
    {
        public string toyBaseID;
        public int required;
        public int owned;
        /// <summary> in the outfit key's faction inventory (EditingFaction): borrowed when the owner has none </summary>
        public int stock;
    }

    /// <summary>
    /// The outfit's sex toy pieces (base and every variant) counted per toy base (OutfitUtility.ToyBaseID), with the
    /// number the owner has in their own inventory (worn ones included) and the number in the outfit key's faction
    /// inventory. Plan_OutfitSexToys.md D5: required above owned + stock blocks saving.
    /// </summary>
    public List<ToyRequirement> ToyRequirements(OutfitSet outfit)
    {
        var result = new List<ToyRequirement>();
        if (outfit == null) return result;
        var factionInventory = EditingFaction(outfit.key)?.Inventory;
        void CountPieces(List<OutfitPiece> pieces)
        {
            if (pieces == null) return;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (!OutfitUtility.IsToyPiece(pieces[i])) continue;
                string toyBase = OutfitUtility.ToyBaseID(pieces[i].baseID);
                int index = result.FindIndex(r => r.toyBaseID == toyBase);
                if (index < 0) result.Add(new ToyRequirement { toyBaseID = toyBase, required = 1,
                    owned = ToyCountIn(owner?.Inventory, toyBase), stock = ToyCountIn(factionInventory, toyBase) });
                else
                {
                    var entry = result[index];
                    entry.required++;
                    result[index] = entry;
                }
            }
        }
        CountPieces(outfit.pieces);
        if (outfit.variants != null)
            for (int v = 0; v < outfit.variants.Count; v++) CountPieces(outfit.variants[v]?.pieces);
        return result;
    }

    /// <summary> toys of this (configurable) base the owner has, and that the outfit key's faction can lend </summary>
    public int AvailableToyCount(string key, string toyBaseID)
        => ToyCountIn(owner?.Inventory, toyBaseID) + ToyCountIn(EditingFaction(key)?.Inventory, toyBaseID);

    /// <summary> toys of this (configurable) base in an inventory, stacks counted in full </summary>
    static int ToyCountIn(Inventory inventory, string toyBaseID)
    {
        int count = 0;
        var contents = inventory?.Contents;
        if (contents == null) return 0;
        for (int i = 0; i < contents.Count; i++)
        {
            var item = contents[i];
            if (item == null || item.markForDelete || item.Count <= 0) continue;
            if (OutfitUtility.IsSexToy(item) && OutfitUtility.ToyBaseID(item.BaseID) == toyBaseID) count += item.Count;
        }
        return count;
    }

    /// <summary> the first toy base the outfit needs more of than the owner has, as a reason line; "" when none </summary>
    public string ToyShortageReason(OutfitSet outfit)
    {
        var requirements = ToyRequirements(outfit);
        for (int i = 0; i < requirements.Count; i++)
        {
            var r = requirements[i];
            if (r.required <= r.owned + r.stock) continue;
            return LocalizeDictionary.QueryThenParse("ui_wardrobe_toyShortage")
                .Replace("$item$", LocalizeDictionary.QueryThenParse(r.toyBaseID))
                .Replace("$required$", r.required.ToString())
                .Replace("$owned$", r.owned.ToString())
                .Replace("$stock$", r.stock.ToString());
        }
        return "";
    }

    public bool SavePlayerOutfit(OutfitSet draft, out string reason)
    {
        reason = "This faction is not player managed.";
        if (draft == null || string.IsNullOrEmpty(draft.key) || !CanEdit(draft.key)) return false;
        var available = new HashSet<string>(AvailablePieces(draft.key).Select(p => p.baseID));
        var pieces = (draft.pieces ?? new List<OutfitPiece>()).Concat((draft.variants ?? new List<OutfitVariant>())
            .Where(v => v != null).SelectMany(v => v.pieces ?? new List<OutfitPiece>()));
        foreach (var piece in pieces)
        {
            if (!OutfitUtility.CanBePiece(piece, out reason)) return false;
            // toy pieces: fetched from the owner's inventory, counted below
            if (OutfitUtility.IsToyPiece(piece)) continue;
            if (!available.Contains(piece.baseID)) { reason = piece.DisplayName + " is no longer in the faction inventory. Reopen the editor to remove unavailable pieces."; return false; }
        }
        reason = ToyShortageReason(draft);
        if (reason != "") return false;
        var copy = draft.Clone();
        copy.playerEdited = true;
        playerOutfits.RemoveAll(o => o.key == copy.key);
        playerOutfits.Add(copy);
        RegisterKey(copy.key);
        NotifyOutfitEdited(copy.key);
        reason = "";
        return true;
    }

    public string NewPoolKey() => PoolPrefix + Guid.NewGuid().ToString("N");

    public void RegisterPreparationActivity(string factionID, RecreationActivity activity)
    {
        var key = RegisterActivity(factionID, activity);
        if (!string.IsNullOrEmpty(key)) preparationActivities[key] = activity;
    }

    public void ClearPreparationActivities() => preparationActivities.Clear();

    public void RemovePlayerOutfit(string key)
    {
        if (!CanEdit(key)) return;
        playerOutfits.RemoveAll(o => o.key == key);
        if (key.StartsWith(PoolPrefix, StringComparison.Ordinal))
        {
            knownKeys.Remove(key);
            ClearRandomSelectionForPoolKey(key);
        }
        else
        {
            activeRandomSelections?.Remove(key);
        }
        NotifyOutfitEdited(key);
    }

    // ---------------- random outfit pool & opt-in/opt-out ---------------- //

    public static bool IsPoolKey(string key) => !string.IsNullOrEmpty(key) && key.StartsWith(PoolPrefix, StringComparison.Ordinal);

    public bool IsUseRandomToggled(string key) => !string.IsNullOrEmpty(key) && randomOutfitKeys != null && randomOutfitKeys.Contains(key);

    public void SetUseRandom(string key, bool enabled)
    {
        if (string.IsNullOrEmpty(key) || IsPoolKey(key) || OutfitUtility.IsHardcodedNonEditableKey(key)) return;
        if (randomOutfitKeys == null) randomOutfitKeys = new HashSet<string>();
        bool changed = enabled ? randomOutfitKeys.Add(key) : randomOutfitKeys.Remove(key);
        if (!changed) return;
        activeRandomSelections?.Remove(key);
        InvalidateWanted();
    }

    /// <summary>
    /// Whether this slot currently draws from the random outfit pool:
    /// - Fixed slots (#default, #home, #sleep): opt-in (only when toggled ON).
    /// - Activities and MemberTypes: opt-out (ON by default when no player outfit is set, or when explicitly toggled ON).
    /// </summary>
    public bool UsesRandomOutfit(string key)
    {
        if (string.IsNullOrEmpty(key) || IsPoolKey(key) || OutfitUtility.IsHardcodedNonEditableKey(key)) return false;
        var kind = OutfitUtility.ParseKey(key, out _, out _);
        if (kind == OutfitKeyKind.Reserved) return IsUseRandomToggled(key);
        if (kind == OutfitKeyKind.Activity || kind == OutfitKeyKind.MemberType)
            return IsUseRandomToggled(key) || GetPlayerOutfit(key) == null;
        return false;
    }

    public void InvalidateRandomCache()
    {
        validRandomCache.Clear();
        filteredFallbackCache.Clear();
        validRandomCacheDay = -1;
    }

    /// <summary>
    /// Shared fallback builder for any slot key: takes the character's fallback outfit (#default if set, else inventory),
    /// projects its worn clothing, filters items by the slot's OutfitRequirements tag filters (anyTags_perItem / excludeTags),
    /// and lazily caches the resulting OutfitSet. Invalidated whenever #default, wardrobe, dress code, or day changes.
    /// </summary>
    public OutfitSet GetFilteredFallbackOutfit(string slotKey)
    {
        if (owner == null || string.IsNullOrEmpty(slotKey) || IsPoolKey(slotKey) || slotKey == OutfitUtility.Key_Inventory)
            return null;
        int today = Today;
        if (validRandomCacheDay != today)
        {
            validRandomCache.Clear();
            filteredFallbackCache.Clear();
            validRandomCacheDay = today;
        }
        if (filteredFallbackCache.TryGetValue(slotKey, out var cached)) return cached;

        var requirements = RequirementsForKey(slotKey);
        if (requirements == null || !requirements.HasItemTagFilters)
        {
            filteredFallbackCache[slotKey] = null;
            return null;
        }

        var preview = new OutfitEquipmentPreview(owner);
        var defaultOutfit = slotKey != OutfitUtility.Key_Default ? PersonalOutfit(OutfitUtility.Key_Default) : null;
        if (defaultOutfit != null)
        {
            List<string> tags = null;
            var resolvedDefault = ResolveForValidation(defaultOutfit, ResponsibleHome, today, ref tags);
            preview.Apply(owner, resolvedDefault, out _, explain: false);
        }
        else
        {
            preview.Apply(owner, new OutfitSet(), out _, explain: false);
        }

        var result = new OutfitSet
        {
            key = slotKey,
            overrideSkin = true,
            overrideInner = true,
            overrideOuter = true,
            limitToLocaleFaction = false,
            playerEdited = false
        };
        var seen = new HashSet<string>();
        bool filteredAny = false;
        foreach (var item in preview.Items)
        {
            var comp = item?.Comp_Equippable;
            if (comp == null) continue;
            if (comp.equipLayer != BodyEquipLayer.Skin && comp.equipLayer != BodyEquipLayer.Inner && comp.equipLayer != BodyEquipLayer.Outer)
                continue;
            if (!requirements.IsItemAllowed(item))
            {
                filteredAny = true;
                continue;
            }
            var piece = OutfitPiece.FromItem(item);
            if (piece == null) continue;
            string dedup = piece.baseID + "|" + piece.nameOverwrite;
            if (seen.Add(dedup)) result.pieces.Add(piece);
        }
        // If nothing was filtered out, the result is identical to the fallback outfit — no separate filtered outfit needed.
        if (!filteredAny)
        {
            filteredFallbackCache[slotKey] = null;
            return null;
        }
        filteredFallbackCache[slotKey] = result;
        return result;
    }

    void ClearRandomSelectionForPoolKey(string poolKey)
    {
        if (string.IsNullOrEmpty(poolKey) || activeRandomSelections == null || activeRandomSelections.Count == 0) return;
        List<string> toRemove = null;
        foreach (var kv in activeRandomSelections)
        {
            if (kv.Value == poolKey)
            {
                if (toRemove == null) toRemove = new List<string>();
                toRemove.Add(kv.Key);
            }
        }
        if (toRemove != null)
            foreach (var k in toRemove) activeRandomSelections.Remove(k);
    }

    /// <summary>
    /// Lazily validates and caches all random pool outfits (@wardrobe:*) that satisfy this slot key's
    /// dress code requirements and the character's base decency rules.
    /// </summary>
    public IReadOnlyList<OutfitSet> GetValidRandomOutfits(string slotKey)
    {
        if (string.IsNullOrEmpty(slotKey) || IsPoolKey(slotKey) || OutfitUtility.IsHardcodedNonEditableKey(slotKey))
            return Array.Empty<OutfitSet>();
        int today = Today;
        if (validRandomCacheDay != today)
        {
            validRandomCache.Clear();
            validRandomCacheDay = today;
        }
        if (validRandomCache.TryGetValue(slotKey, out var cached)) return cached;

        var valid = new List<OutfitSet>();
        var requirements = RequirementsForKey(slotKey);
        var kind = OutfitUtility.ParseKey(slotKey, out var factionID, out _);
        var venue = kind == OutfitKeyKind.Activity || kind == OutfitKeyKind.MemberType
            ? scr_System_CampaignManager.current?.FindFactionByID(factionID) : EditingFaction(slotKey);
        OutfitRequirements memberRequirements = null;
        if (kind == OutfitKeyKind.Activity && venue != null)
            memberRequirements = venue.GetMemberType(owner)?.wardrobeRequirements;

        List<string> tags = null;
        OutfitEquipmentPreview preview = null;
        if (playerOutfits != null)
        {
            foreach (var outfit in playerOutfits)
            {
                if (outfit == null || !IsPoolKey(outfit.key)) continue;
                if (ValidateOutfit(outfit, requirements, memberRequirements, venue, today, ref tags, ref preview,
                    out _, out _, explain: false))
                    valid.Add(outfit);
            }
        }
        validRandomCache[slotKey] = valid;
        return valid;
    }

    /// <summary>
    /// Sticky random outfit selection for a non-visit slot (#default, #home, #sleep, MemberType):
    /// keeps the pinned pool outfit until it is replaced by another outfit (ClearRandomSelectionForPoolKey)
    /// or becomes invalid, then picks a fresh valid one.
    /// </summary>
    OutfitSet SelectStickyRandomOutfit(string slotKey)
    {
        var valid = GetValidRandomOutfits(slotKey);
        if (valid.Count == 0)
        {
            activeRandomSelections?.Remove(slotKey);
            return null;
        }
        if (activeRandomSelections == null) activeRandomSelections = new Dictionary<string, string>();
        if (activeRandomSelections.TryGetValue(slotKey, out var pinnedKey))
        {
            for (int i = 0; i < valid.Count; i++)
                if (valid[i].key == pinnedKey) return valid[i];
        }
        int pick = UnityEngine.Random.Range(0, valid.Count);
        var chosen = valid[pick];
        activeRandomSelections[slotKey] = chosen.key;
        return chosen;
    }

    bool ValidateOutfit(OutfitSet outfit, OutfitRequirements requirements, Manageable venue, int day, out string reason, bool trustSupplied = true)
    {
        List<string> tags = null;
        OutfitEquipmentPreview preview = null;
        return ValidateOutfit(outfit, requirements, null, venue, day, ref tags, ref preview, out _, out reason, trustSupplied);
    }

    OutfitSet ResolveForValidation(OutfitSet outfit, Manageable venue, int day, ref List<string> tags)
    {
        if (!(outfit.variants?.Count > 0)) return outfit;
        if (tags == null)
        {
            tags = new List<string>();
            OutfitUtility.GetContextTags(owner, tags, venue, day);
        }
        return outfit.Resolve(tags, out _);
    }

    bool ValidateOutfit(OutfitSet outfit, OutfitRequirements requirements, OutfitRequirements memberRequirements,
        Manageable venue, int day, ref List<string> tags, ref OutfitEquipmentPreview preview,
        out OutfitSet resolved, out string reason, bool trustSupplied = true, bool explain = true)
    {
        resolved = outfit;
        reason = "No outfit is assigned.";
        if (outfit == null) return false;
        // Supplied/template outfits are trusted for their assigned context, as before player editing existed.
        if (!outfit.playerEdited && trustSupplied) { reason = ""; return true; }
        resolved = ResolveForValidation(outfit, venue, day, ref tags);
        if (preview == null) preview = new OutfitEquipmentPreview(owner);
        else preview.Reset();
        if (!preview.Apply(owner, resolved, out reason, explain)) return false;

        List<string> actorTags = null;
        bool reqReplacesBase = false, memberReplacesBase = false;
        OutfitRequirements effectiveReq = requirements;
        if (requirements != null && (requirements.replaceBaseDressCode || requirements.conditionalRules?.Count > 0))
        {
            actorTags = GetDressCodeTagList();
            effectiveReq = requirements.ResolveForCharacter(actorTags, out reqReplacesBase);
        }
        OutfitRequirements effectiveMemberReq = memberRequirements;
        if (memberRequirements != null && memberRequirements != requirements
            && (memberRequirements.replaceBaseDressCode || memberRequirements.conditionalRules?.Count > 0))
        {
            if (actorTags == null) actorTags = GetDressCodeTagList();
            effectiveMemberReq = memberRequirements.ResolveForCharacter(actorTags, out memberReplacesBase);
        }
        else if (memberRequirements == requirements)
        {
            effectiveMemberReq = effectiveReq;
            memberReplacesBase = reqReplacesBase;
        }

        var baseDressCode = DressCode;
        var baseCoverage = baseDressCode?.coverage;
        bool replaceBase = reqReplacesBase || memberReplacesBase;
        if (outfit.playerEdited && !replaceBase && baseDressCode != null
            && !baseDressCode.Check(preview, out reason, baseCoverage, explain))
            return false;

        return (effectiveReq == null || effectiveReq.Check(preview, out reason, baseCoverage, explain))
            && (effectiveMemberReq == null || effectiveMemberReq == effectiveReq
                || effectiveMemberReq.Check(preview, out reason, baseCoverage, explain));
    }

    public bool ValidateDraft(OutfitSet draft, out string reason)
    {
        if (draft == null) { reason = "No outfit is assigned."; return false; }
        // Random pool outfits are validated per-slot for dress code & decency; on creation only check item applicability & slot fit.
        if (IsPoolKey(draft.key))
        {
            List<string> tags = null;
            var resolved = ResolveForValidation(draft, ResponsibleHome, Today, ref tags);
            var preview = new OutfitEquipmentPreview(owner);
            return preview.Apply(owner, resolved, out reason, explain: true);
        }
        var requirements = RequirementsForKey(draft.key);
        var kind = OutfitUtility.ParseKey(draft.key, out var factionID, out _);
        var venue = kind == OutfitKeyKind.Activity || kind == OutfitKeyKind.MemberType
            ? scr_System_CampaignManager.current.FindFactionByID(factionID) : EditingFaction(draft.key);
        return ValidateOutfit(draft, requirements, venue, Today, out reason);
    }

    static int Today => scr_System_Time.current != null ? scr_System_Time.current.getAbsoluteDay() : 0;

    static readonly OutfitRequirements SleepRequirements = new OutfitRequirements
    {
        anyTags_perItem = new List<string> { "sleepwear", "underwear" }
    };

    public OutfitRequirements RequirementsForKey(string key)
    {
        if (key == OutfitUtility.Key_Sleep || key == OutfitUtility.Key_SleepTemp)
            return SleepRequirements;
        var kind = OutfitUtility.ParseKey(key, out var factionID, out var id);
        var faction = scr_System_CampaignManager.current.FindFactionByID(factionID);
        if (kind == OutfitKeyKind.MemberType)
        {
            var current = faction?.GetMemberType(owner);
            if (current != null && OutfitUtility.MemberTypeKey(factionID, current) == key) return current.wardrobeRequirements;
            foreach (var booking in owner.FactionManager.RecreationBookings)
                if (booking?.factionID == factionID && booking.MemberType != null && OutfitUtility.MemberTypeKey(factionID, booking.MemberType) == key)
                    return booking.MemberType.wardrobeRequirements;
            return FactionUtility.TryGetMemberType(id, out var type) ? type.wardrobeRequirements : null;
        }
        if (kind != OutfitKeyKind.Activity) return null;
        if (preparationActivities.TryGetValue(key, out var prepared)) return prepared.wardrobeRequirements;
        var own = faction?.GetMemberType(owner)?.recreation?.GetActivity(id);
        if (own != null) return own.wardrobeRequirements;
        foreach (var b in owner.FactionManager.RecreationBookings)
            if (b?.factionID == factionID && RecreationUtility.ResolveActivity(owner.FactionManager, b) is RecreationActivity a && a.ID == id) return a.wardrobeRequirements;
        return RecreationBoard.FindDef(id)?.AsActivity.wardrobeRequirements;
    }

    /// <summary>
    /// True if this activity or memberType key has a dress code requirement or a supplied outfit definition
    /// (meaning it should always be shown in the wardrobe UI even when no outfit is assigned yet).
    /// </summary>
    public bool RequiresOutfit(string key)
    {
        var kind = OutfitUtility.ParseKey(key, out var factionID, out var id);
        var faction = scr_System_CampaignManager.current?.FindFactionByID(factionID);
        if (kind == OutfitKeyKind.MemberType)
        {
            var current = faction?.GetMemberType(owner);
            if (current != null && OutfitUtility.MemberTypeKey(factionID, current) == key)
                return current.wardrobeRequirements != null || current.OutfitDefiner != null;
            if (owner?.FactionManager?.RecreationBookings != null)
            {
                foreach (var booking in owner.FactionManager.RecreationBookings)
                    if (booking?.factionID == factionID && booking.MemberType != null && OutfitUtility.MemberTypeKey(factionID, booking.MemberType) == key)
                        return booking.MemberType.wardrobeRequirements != null || booking.MemberType.OutfitDefiner != null;
            }
            return FactionUtility.TryGetMemberType(id, out var type) && (type.wardrobeRequirements != null || type.OutfitDefiner != null);
        }
        if (kind == OutfitKeyKind.Activity)
        {
            if (preparationActivities.TryGetValue(key, out var prepared))
                return prepared.wardrobeRequirements != null || prepared.HasOutfitDefinition;
            var own = faction?.GetMemberType(owner)?.recreation?.GetActivity(id);
            if (own != null) return own.wardrobeRequirements != null || own.HasOutfitDefinition;
            if (owner?.FactionManager?.RecreationBookings != null)
            {
                foreach (var b in owner.FactionManager.RecreationBookings)
                    if (b?.factionID == factionID && RecreationUtility.ResolveActivity(owner.FactionManager, b) is RecreationActivity a && a.ID == id)
                        return a.wardrobeRequirements != null || a.HasOutfitDefinition;
            }
            var def = RecreationBoard.FindDef(id)?.AsActivity;
            return def != null && (def.wardrobeRequirements != null || def.HasOutfitDefinition);
        }
        return false;
    }

    OutfitSet SelectPool(string context, OutfitRequirements requirements, OutfitRequirements memberRequirements,
        Manageable venue, int day, int selectionSeed, ref List<string> tags, ref OutfitEquipmentPreview preview)
    {
        OutfitSet selected = null;
        uint best = 0;
        foreach (var outfit in playerOutfits)
        {
            if (!outfit.key.StartsWith(PoolPrefix, StringComparison.Ordinal)) continue;
            uint rank = 2166136261;
            unchecked
            {
                rank = (rank ^ (uint)owner.RefID) * 16777619;
                rank = (rank ^ (uint)selectionSeed) * 16777619;
                foreach (char c in context) rank = (rank ^ c) * 16777619;
                foreach (char c in outfit.key) rank = (rank ^ c) * 16777619;
            }
            // Only candidates that could win need validation. Break hash ties consistently.
            if (selected != null && (rank < best || (rank == best && string.CompareOrdinal(outfit.key, selected.key) >= 0))) continue;
            if (!ValidateOutfit(outfit, requirements, memberRequirements, venue, day, ref tags, ref preview,
                out var resolved, out _, explain: false)) continue;
            selected = resolved;
            best = rank;
        }
        return selected;
    }

    OutfitSet SelectMemberOutfit(I_IsJobGiver giver, MemberType type, bool activityContext, int day)
    {
        if (giver == null || type == null) return null;
        var key = RegisterMemberType(giver, type);
        var playerAssigned = GetPlayerOutfit(key);
        bool preferRandom = UsesRandomOutfit(key);
        if (preferRandom)
        {
            var randomOutfit = SelectStickyRandomOutfit(key);
            if (randomOutfit != null) return randomOutfit;
        }
        if (ValidateOutfit(playerAssigned, type.wardrobeRequirements, giver.Faction, day, out _)) return playerAssigned;
        if (!preferRandom)
        {
            var randomFallback = SelectStickyRandomOutfit(key);
            if (randomFallback != null) return randomFallback;
        }
        var candidate = GetAutomaticOutfit(key) ?? GetAutomaticOutfit(OutfitUtility.GenericMemberTypeKey(type)) ?? type.OutfitKeyType?.ResolveOutfitFor(owner);
        if (candidate != null && !ConditionalOutfit.CanWearOutfit(owner, candidate)) return null;
        return ValidateOutfit(candidate, type.wardrobeRequirements, giver.Faction, day, out _) ? candidate : null;
    }

    /// <summary>Prospective activity selection, independent of the active schedule. Null may mean ordinary clothes when no outfit/dress code is requested.</summary>
    public bool TryActivityOutfit(Manageable venue, RecreationActivity activity, MemberType type, int day,
        out OutfitSet selected, out string reason, int? visitStart = null)
    {
        selected = null;
        reason = "";
        if (activity == null || venue == null) return true;
        var key = OutfitUtility.ActivityKey(venue.ID, activity);
        var requirements = activity.wardrobeRequirements;
        var memberRequirements = type?.wardrobeRequirements;
        var memberKey = type == null ? null : OutfitUtility.MemberTypeKey(venue.ID, type);
        var assigned = GetPlayerOutfit(key) ?? (memberKey == null ? null : GetPlayerOutfit(memberKey));
        bool requiresAny = requirements != null || memberRequirements != null || activity.HasOutfitDefinition;
        bool preferRandom = UsesRandomOutfit(key);
        List<string> tags = null;
        OutfitEquipmentPreview preview = null;

        if (preferRandom)
        {
            selected = SelectPool(key, requirements, memberRequirements, venue, day, visitStart ?? day, ref tags, ref preview);
            if (selected == null && ValidateOutfit(assigned, requirements, memberRequirements, venue, day, ref tags, ref preview,
                out var directFallback, out _, explain: false))
                selected = directFallback;
        }
        else
        {
            if (ValidateOutfit(assigned, requirements, memberRequirements, venue, day, ref tags, ref preview,
                out var direct, out _, explain: false))
                selected = direct;
            if (selected == null) selected = SelectPool(key, requirements, memberRequirements, venue, day,
                visitStart ?? day, ref tags, ref preview);
        }

        var supplied = GetAutomaticOutfit(key);
        // A character-supplied activity outfit is optional even when the venue has no dress code.
        if (selected == null && !requiresAny && assigned == null && supplied == null) return true;

        if (selected == null)
        {
            var automatic = supplied;
            if (automatic == null || !ConditionalOutfit.CanWearOutfit(owner, automatic))
                automatic = activity.ResolveOutfitFor(owner);
            if (automatic != null && ValidateOutfit(automatic, requirements, memberRequirements, venue, day, ref tags, ref preview,
                out var resolved, out _, explain: false))
                selected = SnapshotForVisit(resolved, key, venue, day, ref tags);
            else if (type != null)
            {
                automatic = GetAutomaticOutfit(memberKey);
                if (automatic == null || !ConditionalOutfit.CanWearOutfit(owner, automatic))
                    automatic = type.OutfitKeyType?.ResolveOutfitFor(owner);
                if (automatic != null && ValidateOutfit(automatic, requirements, memberRequirements, venue, day, ref tags, ref preview, out resolved, out _,
                    trustSupplied: requirements == null && memberRequirements == null, explain: false))
                    selected = SnapshotForVisit(resolved, memberKey, venue, day, ref tags);
            }
        }
        else selected = selected.Clone();
        if (selected == null)
        {
            if (!requiresAny) return true;
            reason = "No valid activity outfit. Assign one or add a suitable outfit to the random wardrobe.";
            return false;
        }
        reason = "";
        return true;
    }

    OutfitSet SnapshotForVisit(OutfitSet outfit, string key, Manageable venue, int day, ref List<string> tags)
    {
        var snapshot = ResolveForValidation(outfit, venue, day, ref tags);
        if (snapshot == outfit) snapshot = outfit.Clone();
        snapshot.key = key;
        return snapshot;
    }

    OutfitSet PersonalOutfit(string key)
    {
        if (UsesRandomOutfit(key))
        {
            var randomOutfit = SelectStickyRandomOutfit(key);
            if (randomOutfit != null) return randomOutfit;
        }
        var edited = GetPlayerOutfit(key);
        if (ValidateOutfit(edited, RequirementsForKey(key), ResponsibleHome, Today, out _)) return edited;
        return GetAutomaticOutfit(key);
    }
}
