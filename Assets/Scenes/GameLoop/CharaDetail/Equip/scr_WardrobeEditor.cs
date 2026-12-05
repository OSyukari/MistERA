using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Controller for the supplied wardrobe canvas prefab. Load through LoadCanvasIntoScene, then InitializeWithArgument.
/// Layout, scrolling and controls are supplied by prefabs.
/// Fixed scr_SelectableText option IDs: 1 save, 3 random, 4 copy chooser, 5 clear pieces,
/// 10/11/12 replace skin/inner/outer, 13 limit to venue, 14 back to inventory, 15 take worn toys out (overrideInternal),
/// 9999 cancel.
/// Dynamic buttons use built-in prefab_text_linkbutton; row prefabs (prefab_option) use optionID -1.
/// </summary>
public class scr_WardrobeEditor : scr_Menu, IPointerClickHandler
{
    public const int SaveID = 1, RandomID = 3, CopyID = 4, ClearID = 5;
    public const int SkinID = 10, InnerID = 11, OuterID = 12, LocaleID = 13, InventoryID = 14, InternalID = 15, CancelID = 9999;

    [Header("Canvas references")]
    public scr_HoverableText title, inventorySource, status;
    public TMP_InputField nameInput;
    public GameObject inventoryPanel, copyPanel;
    public RectTransform inventoryList, outfitList, variantList, copyList;

    [Header("Available clothing filters")]
    public TMP_Dropdown layerFilterDropdown;
    public TMP_Dropdown slotFilterDropdown;
    public scr_SelectableText btn_clearFilters;
    /// <summary>Toggle: list only clothing the character's portrait handlers have a dedicated variant for (marked *).</summary>
    public scr_SelectableText btn_supportedOnly;

    [Header("Equipment preview (sideRect_equip style)")]
    public RectTransform previewList;
    public RectTransform prefab_BodyInstanceGear;
    public RectTransform prefab_previewRow;

    [Header("Row & group prefabs")]
    public scr_WardrobeGroupBlock prefab_groupBlock;
    public scr_WardrobeEditEntry prefab_option;

    sealed class PreviewCell
    {
        public int cellIndex;
        public BodyEquipLayer layer;
        public BodyPartEquipSlot slot;
        public scr_SelectableText button;
        public Button_Entry validator;
        public string baseText;
        public Color32 baseColor;
    }

    Character_Trainable character;
    OutfitSet draft;
    List<OutfitPiece> available;
    /// <summary> every wearable sex toy as a piece (Character_Wardrobe.AvailableToyPieces); unowned ones are listed disabled </summary>
    List<OutfitPiece> availableToys;
    /// <summary> a toy base the draft needs more of than the character owns: saving is blocked (Plan_OutfitSexToys.md D5) </summary>
    string toyShortage = "";
    OutfitEquipmentPreview currentPreview;

    readonly List<scr_WardrobeEditEntry> variantEntries = new List<scr_WardrobeEditEntry>();
    readonly List<scr_WardrobeEditEntry> copyEntries = new List<scr_WardrobeEditEntry>();
    readonly List<scr_SelectableText> previewButtons = new List<scr_SelectableText>();
    readonly List<GameObject> previewObjects = new List<GameObject>();
    readonly List<PreviewCell> previewCells = new List<PreviewCell>();
    readonly List<scr_SelectableText> outfitButtons = new List<scr_SelectableText>();
    readonly List<scr_SelectableText> inventoryButtons = new List<scr_SelectableText>();
    readonly List<GameObject> inventoryObjects = new List<GameObject>();

    readonly List<BodyEquipLayer> layerFilterOptions = new List<BodyEquipLayer>();
    readonly List<BodyPartEquipSlot> slotFilterOptions = new List<BodyPartEquipSlot>();
    BodyEquipLayer selectedLayerFilter = BodyEquipLayer.None; // None = All
    BodyPartEquipSlot selectedSlotFilter = BodyPartEquipSlot.None; // None = All
    bool supportedOnly;
    /// <summary>PortraitManager.CollectClothingSupport of the edited character: an item with any of these tags, or one some
    /// selector matches (slot / layer / tags), is supported.</summary>
    readonly HashSet<string> supportedTags = new HashSet<string>();
    readonly List<ImageSpriteEquipSelector> supportedSelectors = new List<ImageSpriteEquipSelector>();

    readonly HashSet<(int cellIndex, BodyEquipLayer layer, BodyPartEquipSlot slot)> hoverAddedSlots = new HashSet<(int, BodyEquipLayer, BodyPartEquipSlot)>();
    readonly HashSet<(int cellIndex, BodyEquipLayer layer, BodyPartEquipSlot slot)> hoverConflictSlots = new HashSet<(int, BodyEquipLayer, BodyPartEquipSlot)>();
    readonly HashSet<Item_Instance> hoverReplacedItems = new HashSet<Item_Instance>();

    int variantIndex = -1;
    bool showCopies, draftValid;
    string notice = "", validationReason = "";
    List<OutfitPiece> Pieces => variantIndex < 0 ? draft.pieces : draft.variants[variantIndex].pieces;
    bool Editable => draft != null && character?.Wardrobe?.CanEdit(draft.key) == true;

    /// <summary>The opening button checks these Inspector references before loading the canvas.</summary>
    public bool IsConfigured(out string reason)
    {
        bool valid = m_Canvas != null && title != null && inventorySource != null && status != null && nameInput != null
            && inventoryPanel != null && copyPanel != null && inventoryList != null && outfitList != null
            && variantList != null && copyList != null && prefab_option != null && prefab_option.IsConfigured
            && prefab_groupBlock != null && prefab_groupBlock.IsConfigured;
        reason = valid ? "" : "Assign the wardrobe editor's canvas, text fields, panels, list containers, group block and option prefabs.";
        return valid;
    }

    protected override void Awake()
    {
        base.Awake();
        if (m_Canvas != null) m_Canvas.overrideSorting = true;
    }

    public override void Initialize()
    {
        if (initialized) return;
        base.Initialize();
        // OnEnable may run before the caller supplies arguments. Bind only prefab controls here.
        foreach (var button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            if (button == btn_clearFilters || button == btn_supportedOnly || button.optionID == -1) continue;
            if (buttonsByID.ContainsKey(button.optionID))
            {
                Debug.LogError("Wardrobe canvas has duplicate optionID " + button.optionID, this);
                continue;
            }
            button.Initialize(this, new Button_MenuAction(this, button.optionID));
            if ((button.optionID >= SkinID && button.optionID <= LocaleID) || button.optionID == InternalID) button.isButtonToggle = true;
            if (button.optionID == SkinID)
            {
                button.AttachOnHoverEnter(() => ApplyHoverLayerTogglePreview(BodyEquipLayer.Skin));
                button.AttachOnHoverExit(ClearHoverPreview);
            }
            else if (button.optionID == InnerID)
            {
                button.AttachOnHoverEnter(() => ApplyHoverLayerTogglePreview(BodyEquipLayer.Inner));
                button.AttachOnHoverExit(ClearHoverPreview);
            }
            else if (button.optionID == OuterID)
            {
                button.AttachOnHoverEnter(() => ApplyHoverLayerTogglePreview(BodyEquipLayer.Outer));
                button.AttachOnHoverExit(ClearHoverPreview);
            }
            buttonsByID.Add(button.optionID, button);
            validatorsByID.Add(button.optionID, button.Validator);
        }
        if (nameInput != null) nameInput.onValueChanged.AddListener(OnNameChanged);
        if (layerFilterDropdown != null) layerFilterDropdown.onValueChanged.AddListener(OnLayerFilterChanged);
        if (slotFilterDropdown != null) slotFilterDropdown.onValueChanged.AddListener(OnSlotFilterChanged);
        if (btn_clearFilters != null)
        {
            int id = AssertUniqueHash(btn_clearFilters.GetHashCode());
            btn_clearFilters.Initialize(this, new Button_Entry(this, ClearFilters,
                () => selectedLayerFilter != BodyEquipLayer.None || selectedSlotFilter != BodyPartEquipSlot.None || supportedOnly,
                LocalizeDictionary.QueryThenParse("ui_wardrobe_clearFilters_tooltip"),
                LocalizeDictionary.QueryThenParse("ui_wardrobe_clearFilters_disabled")));
            btn_clearFilters.optionID = id;
            buttonsByID.Add(id, btn_clearFilters);
            validatorsByID.Add(id, btn_clearFilters.Validator);
        }
        if (btn_supportedOnly != null)
        {
            int id = AssertUniqueHash(btn_supportedOnly.GetHashCode());
            btn_supportedOnly.Initialize(this, new Button_Entry(this, ToggleSupportedOnly,
                () => supportedOnly || HasSupport,
                LocalizeDictionary.QueryThenParse("ui_wardrobe_supportedOnly_tooltip"),
                LocalizeDictionary.QueryThenParse("ui_wardrobe_supportedOnly_disabled")));
            btn_supportedOnly.optionID = id;
            btn_supportedOnly.isButtonToggle = true;
            buttonsByID.Add(id, btn_supportedOnly);
            validatorsByID.Add(id, btn_supportedOnly.Validator);
        }
    }

    public void InitializeWithArgument(Character_Trainable c, string key, scr_Menu.Action onExit)
    {
        onSelfExit = onExit;
        if (!initialized) Initialize();
        if (!IsConfigured(out var reason))
        {
            Debug.LogError(reason, this);
            Close();
            return;
        }
        character = c;
        if (character?.Wardrobe == null) { Close(); return; }
        draft = character.Wardrobe.BeginEdit(key, out int removed);
        if (draft == null) { Close(); return; }
        available = character.Wardrobe.AvailablePieces(key);
        availableToys = character.Wardrobe.AvailableToyPieces();
        variantIndex = -1;
        showCopies = false;
        selectedLayerFilter = BodyEquipLayer.None;
        selectedSlotFilter = BodyPartEquipSlot.None;
        supportedOnly = false;
        supportedTags.Clear();
        supportedSelectors.Clear();
        character.PortraitManager?.CollectClothingSupport(supportedTags, supportedSelectors);
        notice = removed > 0 ? LocalizeDictionary.QueryThenParse("ui_wardrobe_notice_removedUnavailable").Replace("$count$", removed.ToString()) : "";
        nameInput.SetTextWithoutNotify(draft.name);
        title.SetText(LocalizeDictionary.QueryThenParse("ui_wardrobe_editorTitle").Replace("$name$", OutfitUtility.KeyDisplayName(key)));
        string factionName = character.Wardrobe.EditingFaction(key)?.FactionDisplayName ?? "";
        inventorySource.SetText(LocalizeDictionary.QueryThenParse("ui_wardrobe_availableClothing_header").Replace("$faction$", factionName));
        BuildFilterDropdowns();
        BuildCurrentPreview();
        BuildEquipPreviewGrid();
        Rebuild();
    }

    void BuildFilterDropdowns()
    {
        layerFilterOptions.Clear();
        layerFilterOptions.Add(BodyEquipLayer.None);
        bool safeMode = scr_System_CentralControl.current != null && scr_System_CentralControl.current.isSafeMode;
        if (!safeMode) layerFilterOptions.Add(BodyEquipLayer.Skin);
        layerFilterOptions.Add(BodyEquipLayer.Inner);
        layerFilterOptions.Add(BodyEquipLayer.Outer);

        if (layerFilterDropdown != null)
        {
            var labels = new List<string>(layerFilterOptions.Count);
            foreach (var layer in layerFilterOptions)
                labels.Add(layer == BodyEquipLayer.None ? LocalizeDictionary.QueryThenParse("ui_wardrobe_filter_allLayers") : LayerDisplayName(layer));
            layerFilterDropdown.ClearOptions();
            layerFilterDropdown.AddOptions(labels);
            layerFilterDropdown.SetValueWithoutNotify(0);
        }

        slotFilterOptions.Clear();
        slotFilterOptions.Add(BodyPartEquipSlot.None);
        var seenSlots = new HashSet<BodyPartEquipSlot>();
        if (character?.Body?.Body != null)
        {
            foreach (var part in character.Body.Body)
            {
                if (part?.availableSlots == null) continue;
                foreach (var slot in part.availableSlots)
                    if (slot != BodyPartEquipSlot.None && seenSlots.Add(slot)) slotFilterOptions.Add(slot);
                if (part.internals == null) continue;
                foreach (var organ in part.internals)
                {
                    if (organ?.availableSlots == null) continue;
                    foreach (var slot in organ.availableSlots)
                        if (slot != BodyPartEquipSlot.None && seenSlots.Add(slot)) slotFilterOptions.Add(slot);
                }
            }
        }
        foreach (var piece in available)
        {
            var comp = new Item_Instance(piece.baseID, piece.nameOverwrite).Comp_Equippable;
            if (comp?.equipSlot == null) continue;
            foreach (var slot in comp.equipSlot)
                if (slot != BodyPartEquipSlot.None && seenSlots.Add(slot)) slotFilterOptions.Add(slot);
        }

        if (slotFilterDropdown != null)
        {
            var labels = new List<string>(slotFilterOptions.Count);
            foreach (var slot in slotFilterOptions)
                labels.Add(slot == BodyPartEquipSlot.None ? LocalizeDictionary.QueryThenParse("ui_wardrobe_filter_allSlots") : SlotDisplayName(slot));
            slotFilterDropdown.ClearOptions();
            slotFilterDropdown.AddOptions(labels);
            slotFilterDropdown.SetValueWithoutNotify(0);
        }
    }

    void OnLayerFilterChanged(int index)
    {
        if (index < 0 || index >= layerFilterOptions.Count) return;
        selectedLayerFilter = layerFilterOptions[index];
        RebuildInventoryPanel();
    }

    void OnSlotFilterChanged(int index)
    {
        if (index < 0 || index >= slotFilterOptions.Count) return;
        selectedSlotFilter = slotFilterOptions[index];
        RebuildInventoryPanel();
    }

    void ClearFilters()
    {
        selectedLayerFilter = BodyEquipLayer.None;
        selectedSlotFilter = BodyPartEquipSlot.None;
        supportedOnly = false;
        if (layerFilterDropdown != null) layerFilterDropdown.SetValueWithoutNotify(0);
        if (slotFilterDropdown != null) slotFilterDropdown.SetValueWithoutNotify(0);
        RebuildInventoryPanel();
    }

    void ToggleSupportedOnly()
    {
        supportedOnly = !supportedOnly;
        RebuildInventoryPanel();
    }

    bool HasSupport => supportedTags.Count > 0 || supportedSelectors.Count > 0;

    /// <summary>Some portrait handler of the character has a dedicated variant for this item.</summary>
    bool IsSupported(Item_Instance item)
    {
        var tags = item?.Tags;
        if (tags == null) return false;
        if (supportedTags.Count > 0)
            for (int i = 0; i < tags.Count; i++)
                if (supportedTags.Contains(tags[i])) return true;
        for (int i = 0; i < supportedSelectors.Count; i++)
            if (supportedSelectors[i].MatchesItem(item)) return true;
        return false;
    }

    string PieceLabel(OutfitPiece piece, Item_Instance probe) => IsSupported(probe) ? piece.DisplayName + " *" : piece.DisplayName;

    string SupportedTooltipLine(Item_Instance probe) =>
        IsSupported(probe) ? "\n" + LocalizeDictionary.QueryThenParse("ui_wardrobe_supported_tooltip") : "";

    void SetFiltersFromPreview(BodyEquipLayer layer, BodyPartEquipSlot slot)
    {
        showCopies = false;
        int layerIdx = layerFilterOptions.IndexOf(layer);
        selectedLayerFilter = layerIdx >= 0 ? layer : BodyEquipLayer.None;
        if (layerFilterDropdown != null) layerFilterDropdown.SetValueWithoutNotify(Math.Max(0, layerIdx));

        int slotIdx = slotFilterOptions.IndexOf(slot);
        selectedSlotFilter = slotIdx >= 0 ? slot : BodyPartEquipSlot.None;
        if (slotFilterDropdown != null) slotFilterDropdown.SetValueWithoutNotify(Math.Max(0, slotIdx));

        RebuildInventoryPanel();
    }

    void OnNameChanged(string value)
    {
        if (!Editable) return;
        draft.name = value;
        ValidateAll();
    }

    public override void ValidateAll()
    {
        if (draft != null && status != null)
        {
            draftValid = character.Wardrobe.ValidateDraft(draft, out validationReason);
            toyShortage = character.Wardrobe.ToyShortageReason(draft);
            string statusLine = draftValid
                ? LocalizeDictionary.QueryThenParse("ui_wardrobe_status_valid")
                : LocalizeDictionary.QueryThenParse("ui_wardrobe_status_incomplete").Replace("$reason$", validationReason);
            var lines = new List<string> { statusLine };
            // toy pieces come from the character's inventory: one line per toy, red when not enough are owned
            foreach (var requirement in character.Wardrobe.ToyRequirements(draft))
            {
                string line = LocalizeDictionary.QueryThenParse("ui_wardrobe_toyRequirement")
                    .Replace("$item$", LocalizeDictionary.QueryThenParse(requirement.toyBaseID))
                    .Replace("$required$", requirement.required.ToString())
                    .Replace("$owned$", requirement.owned.ToString())
                    .Replace("$stock$", requirement.stock.ToString());
                lines.Add(requirement.required > requirement.owned + requirement.stock
                    ? Utility.WrapTextColor(line, scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color) : line);
            }
            if (!string.IsNullOrEmpty(notice)) lines.Add(notice);
            if (!Editable) lines.Add(LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_notEditable"));
            if (!draftValid) lines.Add(LocalizeDictionary.QueryThenParse("ui_wardrobe_save_incomplete_tooltip"));
            status.SetText(string.Join("\n", lines));
            if (nameInput != null) nameInput.interactable = Editable;
            ToggleControl(SkinID, draft.overrideSkin);
            ToggleControl(InnerID, draft.overrideInner);
            ToggleControl(OuterID, draft.overrideOuter);
            ToggleControl(LocaleID, draft.limitToLocaleFaction);
            ToggleControl(InternalID, draft.OverridesInternal);
            if (btn_supportedOnly != null) btn_supportedOnly.Toggle(true, supportedOnly);
        }
        base.ValidateAll();
    }

    void ToggleControl(int id, bool selected)
    {
        if (buttonsByID.TryGetValue(id, out var button)) button.Toggle(true, selected);
    }

    void BuildCurrentPreview()
    {
        currentPreview = new OutfitEquipmentPreview(character);
        var resolved = ResolveDraftForPreview();
        currentPreview.Apply(character, resolved, out _, explain: false);
    }

    OutfitSet ResolveDraftForPreview() => ResolveOutfitForPreview(draft);

    OutfitSet ResolveOutfitForPreview(OutfitSet source)
    {
        if (variantIndex >= 0 && variantIndex < source.variants.Count)
        {
            var copy = source.Clone();
            var v = source.variants[variantIndex];
            if (v?.pieces != null) foreach (var p in v.pieces) if (p != null) copy.pieces.Add(p.Clone());
            if (v != null)
            {
                copy.overrideSkin |= v.overrideSkin;
                copy.overrideInner |= v.overrideInner;
                copy.overrideOuter |= v.overrideOuter;
            }
            copy.variants.Clear();
            return copy;
        }
        if (source.variants != null && source.variants.Count > 0)
        {
            var tags = new List<string>();
            OutfitUtility.GetContextTags(character, tags);
            return source.Resolve(tags, out _);
        }
        return source;
    }

    void Rebuild()
    {
        ClearEntries(variantEntries);
        ClearButtons(outfitButtons);
        BuildCurrentPreview();

        // Variants selector
        MakeOptionEntry(prefab_option, variantList, variantEntries, LocalizeDictionary.QueryThenParse("ui_wardrobe_baseOutfit"), "", "ui_wardrobe_edit", () => { variantIndex = -1; Rebuild(); }, selected: variantIndex < 0);
        for (int i = 0; i < draft.variants.Count; i++)
        {
            int index = i;
            var variant = draft.variants[i];
            string details = string.Join(", ", variant.requireTags_all.Concat(variant.requireTags_any));
            string label = LocalizeDictionary.QueryThenParse("ui_wardrobe_variantLabel").Replace("$index$", (i + 1).ToString())
                + (string.IsNullOrEmpty(variant.group) ? "" : " " + variant.group);
            MakeOptionEntry(prefab_option, variantList, variantEntries, label, details, "ui_wardrobe_edit",
                () => { variantIndex = index; Rebuild(); }, selected: variantIndex == index);
        }

        // Update equipment preview grid in place (no destroy/instantiate!)
        RefreshEquipPreviewGrid();

        // Currently equipped list (Added pieces + Inherited pieces)
        BuildEquippedList();

        // Available clothing or Copy panel
        RebuildInventoryPanel();
    }

    void RebuildInventoryPanel()
    {
        ClearEntries(copyEntries);
        ClearButtons(inventoryButtons);
        ClearObjects(inventoryObjects);

        inventoryPanel.SetActive(!showCopies);
        copyPanel.SetActive(showCopies);

        if (showCopies) PopulateCopies();
        else BuildAvailableClothingGroups();

        ValidateAll();
    }

    void BuildEquipPreviewGrid()
    {
        ClearButtons(previewButtons);
        ClearObjects(previewObjects);
        previewCells.Clear();

        var rowPrefab = prefab_previewRow != null ? prefab_previewRow : prefab_box_horizontal;
        if (previewList == null || prefab_BodyInstanceGear == null || rowPrefab == null || character?.Body?.Body == null) return;
        bool safeMode = scr_System_CentralControl.current != null && scr_System_CentralControl.current.isSafeMode;
        Color32 neutralColor = scr_System_CentralControl.current.DisplaySetting.TextColor_neutral.Color;
        string clickSlotTip = LocalizeDictionary.QueryThenParse("ui_wardrobe_preview_clickSlot");

        // cellIndex follows OutfitEquipmentPreview holders: part, its organs, next part... (every one counted)
        int cellIndex = 0;
        foreach (var part in character.Body.Body)
        {
            int partCell = cellIndex++;
            int firstOrganCell = cellIndex;
            cellIndex += part?.internals?.Count ?? 0;
            if (part == null) continue;

            bool partHasSlots = part.availableSlots != null && part.availableSlots.Count > 0;
            bool organHasSlots = false;
            // organ slots (Nipples, Mouth...) like sideRect_equip: hidden in safeMode
            if (!safeMode && part.internals != null)
                foreach (var organ in part.internals)
                    if (organ?.availableSlots != null && organ.availableSlots.Count > 0) { organHasSlots = true; break; }
            if (!partHasSlots && !organHasSlots) continue;

            var gearRect = Instantiate(prefab_BodyInstanceGear);
            gearRect.SetParent(previewList, false);
            previewObjects.Add(gearRect.gameObject);
            var childRect = gearRect.GetComponent<scr_BodyInstanceGears>().Instantiate(part.DisplayName);

            if (partHasSlots)
                foreach (var slot in part.availableSlots)
                    SpawnPreviewRow(childRect, rowPrefab, partCell, slot, null, safeMode, neutralColor, clickSlotTip);

            if (!organHasSlots) continue;
            for (int i = 0; i < part.internals.Count; i++)
            {
                var organ = part.internals[i];
                if (organ?.availableSlots == null) continue;
                foreach (var slot in organ.availableSlots)
                    SpawnPreviewRow(childRect, rowPrefab, firstOrganCell + i, slot, organ.equipLayers, safeMode, neutralColor, clickSlotTip);
            }
        }
    }

    void SpawnPreviewRow(RectTransform childRect, RectTransform rowPrefab, int cellIndex, BodyPartEquipSlot slot,
        List<BodyEquipLayer> holderLayers, bool safeMode, Color32 neutralColor, string clickSlotTip)
    {
        if (slot == BodyPartEquipSlot.None) return;
        var rowRect = Instantiate(rowPrefab);
        rowRect.SetParent(childRect, false);

        // Column 0: clickable slot name -> filters to (All layers, slot)
        var capturedSlot = slot;
        var slotBtn = SpawnLinkButton(rowRect, previewButtons, SlotDisplayName(slot), () => SetFiltersFromPreview(BodyEquipLayer.None, capturedSlot),
            showBrackets: false, tooltip: clickSlotTip);
        slotBtn.Text.color = neutralColor;

        // Layer columns: Skin (if not safeMode), Inner, Outer; a layer the holder lacks keeps its column blank
        foreach (var layer in OutfitUtility.AllLayers)
        {
            if (safeMode && layer == BodyEquipLayer.Skin) continue;
            if (holderLayers != null && !holderLayers.Contains(layer))
            {
                SpawnLinkButton(rowRect, previewButtons, " ", null, enabled: () => false, showBrackets: false);
                continue;
            }
            var capturedLayer = layer;
            var cellBtn = SpawnLinkButton(rowRect, previewButtons, " - ", () => SetFiltersFromPreview(capturedLayer, capturedSlot),
                showBrackets: false, tooltip: clickSlotTip);

            previewCells.Add(new PreviewCell
            {
                cellIndex = cellIndex,
                layer = layer,
                slot = slot,
                button = cellBtn,
                validator = cellBtn.Validator as Button_Entry,
                baseText = " - ",
                baseColor = neutralColor
            });
        }
    }

    void RefreshEquipPreviewGrid()
    {
        if (currentPreview == null || previewCells.Count == 0) return;
        var display = scr_System_CentralControl.current.DisplaySetting;
        Color32 neutralColor = display.TextColor_neutral.Color;
        Color32 dimColor = display.TextColor_disabled.Color;
        string clickSlotTip = LocalizeDictionary.QueryThenParse("ui_wardrobe_preview_clickSlot");

        for (int i = 0; i < previewCells.Count; i++)
        {
            var cell = previewCells[i];
            if (cell.button == null) continue;
            bool layerOverridden = draft.Overrides(cell.layer);
            bool hasItem = currentPreview.TryGetProjectedSlot(cell.cellIndex, cell.layer, cell.slot, out var item, out bool isCover, out bool isOutfitPiece);
            string cellText = hasItem ? item.DisplayName : " - ";
            Color32 cellColor = (!layerOverridden || !hasItem || isCover || !isOutfitPiece) ? dimColor : neutralColor;
            string cellTooltip = hasItem
                ? BuildItemTooltip(item, true, null, isInherited: !isOutfitPiece) + "\n" + clickSlotTip
                : clickSlotTip;

            cell.baseText = cellText;
            cell.baseColor = cellColor;
            cell.button.baseColor = cellColor;
            cell.button.Text.text = cellText;
            cell.button.Text.color = cellColor;
            cell.validator?.SetTooltips(cellTooltip, cellTooltip);
        }
    }

    void BuildEquippedList()
    {
        // Newly added pieces in this draft/variant go directly into outfitList (hover -> red removal preview, click -> remove)
        var projectedOutfit = currentPreview?.ProjectedOutfitItems;
        for (int i = 0; i < Pieces.Count; i++)
        {
            int index = i;
            var piece = Pieces[i];
            // a toy piece's probe carries its slot
            var probe = OutfitUtility.CreatePiece(piece, out _) ?? new Item_Instance(piece.baseID, piece.nameOverwrite);
            Item_Instance matchedProjected = null;
            if (projectedOutfit != null)
            {
                for (int j = 0; j < projectedOutfit.Count; j++)
                    if (projectedOutfit[j].BaseID == piece.baseID && projectedOutfit[j].nameOverwrite == piece.nameOverwrite
                        && (piece.slot == BodyPartEquipSlot.None || projectedOutfit[j].boundEquipSlot == piece.slot))
                    { matchedProjected = projectedOutfit[j]; break; }
            }
            string tooltip = BuildItemTooltip(probe, true, null, isInherited: false) + SupportedTooltipLine(probe)
                + "\n" + LocalizeDictionary.QueryThenParse("ui_wardrobe_clickToRemove");
            var btn = SpawnLinkButton(outfitList, outfitButtons, PieceLabel(piece, probe), () =>
            {
                Pieces.RemoveAt(index);
                Rebuild();
            }, tooltip: tooltip);
            if (matchedProjected != null)
            {
                var targetItem = matchedProjected;
                btn.AttachOnHoverEnter(() => ApplyHoverRemovePreview(targetItem));
                btn.AttachOnHoverExit(ClearHoverPreview);
            }
        }
    }

    void BuildAvailableClothingGroups()
    {
        bool safeMode = scr_System_CentralControl.current != null && scr_System_CentralControl.current.isSafeMode;
        var groups = new Dictionary<(BodyEquipLayer layer, BodyPartEquipSlot slot), List<(OutfitPiece piece, Item_Instance probe)>>();

        foreach (var piece in available)
        {
            var probe = new Item_Instance(piece.baseID, piece.nameOverwrite);
            var comp = probe.Comp_Equippable;
            if (comp == null || comp.equipSlot == null || comp.equipSlot.Count == 0) continue;
            if (safeMode && comp.equipLayer == BodyEquipLayer.Skin) continue;
            if (selectedLayerFilter != BodyEquipLayer.None && comp.equipLayer != selectedLayerFilter) continue;
            if (supportedOnly && !IsSupported(probe)) continue;

            foreach (var slot in comp.equipSlot)
            {
                if (slot == BodyPartEquipSlot.None) continue;
                if (selectedSlotFilter != BodyPartEquipSlot.None && slot != selectedSlotFilter) continue;
                var gk = (comp.equipLayer, slot);
                if (!groups.TryGetValue(gk, out var list))
                {
                    list = new List<(OutfitPiece, Item_Instance)>();
                    groups[gk] = list;
                }
                list.Add((piece, probe));
            }
        }

        var orderedKeys = groups.Keys
            .OrderBy(k => LayerSortOrder(k.layer))
            .ThenBy(k => (int)k.slot)
            .ToList();

        var projectedOutfit = currentPreview?.ProjectedOutfitItems;
        foreach (var gk in orderedKeys)
        {
            var block = SpawnGroupBlock(inventoryList, inventoryObjects, $"{LayerDisplayName(gk.layer)} - {SlotDisplayName(gk.slot)}");
            bool layerEnabled = draft.Overrides(gk.layer);
            foreach (var entry in groups[gk])
            {
                var candidate = entry.piece;
                var probe = entry.probe;
                string restrictReason = null;
                bool canWear = probe.Comp_Equippable == null || probe.Comp_Equippable.CanBeWornBy(character, out restrictReason);
                bool alreadyInDraft = Pieces.Any(p => p.baseID == candidate.baseID && p.nameOverwrite == candidate.nameOverwrite);
                bool canToggle = layerEnabled && canWear;

                string baseTooltip = BuildItemTooltip(probe, canWear, restrictReason, isInherited: false) + SupportedTooltipLine(probe);
                string tooltip = alreadyInDraft
                    ? baseTooltip + "\n" + LocalizeDictionary.QueryThenParse("ui_wardrobe_clickToRemove")
                    : baseTooltip;
                string disabledTooltip = !layerEnabled
                    ? baseTooltip + "\n" + LocalizeDictionary.QueryThenParse("ui_wardrobe_layerDisabled_tooltip")
                    : baseTooltip;

                var btn = SpawnLinkButton(block.itemsContainer, inventoryButtons, PieceLabel(candidate, probe),
                    () =>
                    {
                        if (alreadyInDraft)
                        {
                            Pieces.RemoveAll(p => p != null && p.baseID == candidate.baseID && p.nameOverwrite == candidate.nameOverwrite);
                            Rebuild();
                        }
                        else
                        {
                            AddOrReplacePiece(candidate, probe);
                        }
                    },
                    enabled: () => canToggle,
                    isToggle: true,
                    selected: alreadyInDraft,
                    tooltip: tooltip,
                    disabledTooltip: disabledTooltip);

                if (canToggle)
                {
                    if (alreadyInDraft)
                    {
                        Item_Instance matchedProjected = null;
                        if (projectedOutfit != null)
                        {
                            for (int j = 0; j < projectedOutfit.Count; j++)
                                if (projectedOutfit[j].BaseID == candidate.baseID && projectedOutfit[j].nameOverwrite == candidate.nameOverwrite)
                                { matchedProjected = projectedOutfit[j]; break; }
                        }
                        if (matchedProjected != null)
                        {
                            var targetItem = matchedProjected;
                            btn.AttachOnHoverEnter(() => ApplyHoverRemovePreview(targetItem));
                            btn.AttachOnHoverExit(ClearHoverPreview);
                        }
                    }
                    else
                    {
                        var capturedProbe = probe;
                        btn.AttachOnHoverEnter(() => ApplyHoverAddPreview(capturedProbe));
                        btn.AttachOnHoverExit(ClearHoverPreview);
                    }
                }
            }
        }

        BuildToyGroups();
    }

    /// <summary>
    /// Sex toys, one group per slot, independent of the layer overrides: worn from the character's own inventory, else
    /// borrowed from the outfit's faction inventory, when the outfit is put on (Plan_OutfitSexToys.md). Toys available from
    /// neither are listed disabled; choosing more pieces of one toy than available is allowed but blocks saving
    /// (ToyShortageReason).
    /// </summary>
    void BuildToyGroups()
    {
        if (availableToys == null || availableToys.Count == 0) return;
        if (selectedLayerFilter != BodyEquipLayer.None && selectedLayerFilter != BodyEquipLayer.Skin) return;
        var groups = new Dictionary<BodyPartEquipSlot, List<(OutfitPiece piece, Item_Instance probe)>>();
        foreach (var piece in availableToys)
        {
            var probe = OutfitUtility.CreatePiece(piece, out _);
            var comp = probe?.Comp_Equippable;
            if (comp == null || comp.equipSlot.Count == 0) continue;
            if (supportedOnly && !IsSupported(probe)) continue;
            // grouped under its first slot (the double strap-on: Lower)
            var slot = comp.equipSlot[0];
            if (selectedSlotFilter != BodyPartEquipSlot.None && !comp.equipSlot.Contains(selectedSlotFilter)) continue;
            if (!groups.TryGetValue(slot, out var list)) groups[slot] = list = new List<(OutfitPiece, Item_Instance)>();
            list.Add((piece, probe));
        }

        var orderedSlots = new List<BodyPartEquipSlot>(groups.Keys);
        orderedSlots.Sort((a, b) => ((int)a).CompareTo((int)b));
        foreach (var slot in orderedSlots)
        {
            var block = SpawnGroupBlock(inventoryList, inventoryObjects,
                LocalizeDictionary.QueryThenParse("ui_wardrobe_toyGroup_header").Replace("$slot$", SlotDisplayName(slot)));
            foreach (var entry in groups[slot])
            {
                var candidate = entry.piece;
                var probe = entry.probe;
                string restrictReason = null;
                bool canWear = probe.Comp_Equippable.CanBeWornBy(character, out restrictReason);
                // the character's own plus what the outfit's faction can lend
                int owned = character.Wardrobe.AvailableToyCount(draft.key, OutfitUtility.ToyBaseID(candidate.baseID));
                bool alreadyInDraft = Pieces.Any(p => p != null && p.Matches(candidate));
                // an unowned toy can still be taken out of the draft
                bool canToggle = canWear && (owned > 0 || alreadyInDraft);

                string baseTooltip = BuildItemTooltip(probe, canWear, restrictReason, isInherited: false) + SupportedTooltipLine(probe)
                    + "\n" + LocalizeDictionary.QueryThenParse("ui_wardrobe_toyOwned").Replace("$owned$", owned.ToString());
                string tooltip = alreadyInDraft ? baseTooltip + "\n" + LocalizeDictionary.QueryThenParse("ui_wardrobe_clickToRemove") : baseTooltip;
                string disabledTooltip = owned <= 0
                    ? baseTooltip + "\n" + LocalizeDictionary.QueryThenParse("ui_wardrobe_toyNotOwned_tooltip")
                    : baseTooltip;

                var btn = SpawnLinkButton(block.itemsContainer, inventoryButtons, PieceLabel(candidate, probe),
                    () =>
                    {
                        if (alreadyInDraft) Pieces.RemoveAll(p => p != null && p.Matches(candidate));
                        else AddToyPiece(candidate, probe);
                        Rebuild();
                    },
                    enabled: () => canToggle,
                    isToggle: true,
                    selected: alreadyInDraft,
                    tooltip: tooltip,
                    disabledTooltip: disabledTooltip);

                if (canToggle && !alreadyInDraft)
                {
                    var capturedProbe = probe;
                    btn.AttachOnHoverEnter(() => ApplyHoverAddPreview(capturedProbe));
                    btn.AttachOnHoverExit(ClearHoverPreview);
                }
            }
        }
    }

    /// <summary> add a toy piece, replacing the draft's toy pieces using any of its slots (one toy per slot) </summary>
    void AddToyPiece(OutfitPiece candidate, Item_Instance probe)
    {
        var slots = probe.Comp_Equippable.equipSlot;
        Pieces.RemoveAll(p =>
        {
            if (p == null || !OutfitUtility.IsToyPiece(p)) return false;
            var other = OutfitUtility.CreatePiece(p, out _)?.Comp_Equippable?.equipSlot;
            return other != null && other.Any(slots.Contains);
        });
        Pieces.Add(candidate.Clone());
    }

    void AddOrReplacePiece(OutfitPiece candidate, Item_Instance probe)
    {
        if (currentPreview != null)
        {
            currentPreview.SimulateHoverAdd(probe, hoverAddedSlots, hoverConflictSlots, hoverReplacedItems);
            if (hoverReplacedItems.Count > 0)
            {
                Pieces.RemoveAll(p => p != null && hoverReplacedItems.Any(r => r.BaseID == p.baseID && r.nameOverwrite == p.nameOverwrite));
            }
        }
        Pieces.Add(candidate.Clone());
        Rebuild();
    }

    void ApplyHoverAddPreview(Item_Instance candidate)
    {
        if (currentPreview == null || previewCells.Count == 0) return;
        ClearHoverPreview();
        currentPreview.SimulateHoverAdd(candidate, hoverAddedSlots, hoverConflictSlots, hoverReplacedItems);

        var display = scr_System_CentralControl.current.DisplaySetting;
        Color32 highlightColor = display.TextColor_hover.Color;
        Color32 conflictColor = display.TextColor_conflict.Color;
        string highlightHex = ColorUtility.ToHtmlStringRGB(highlightColor);
        string conflictHex = ColorUtility.ToHtmlStringRGB(conflictColor);

        for (int i = 0; i < previewCells.Count; i++)
        {
            var cell = previewCells[i];
            if (cell.button == null) continue;
            var key = (cell.cellIndex, cell.layer, cell.slot);
            bool isAdded = hoverAddedSlots.Contains(key);
            bool isConflict = hoverConflictSlots.Contains(key);

            if (isAdded && isConflict)
            {
                cell.button.Text.text = $"<color=#{conflictHex}>{cell.baseText}</color> -> <color=#{highlightHex}>{candidate.DisplayName}</color>";
            }
            else if (isAdded)
            {
                cell.button.Text.text = candidate.DisplayName;
                cell.button.Text.color = highlightColor;
            }
            else if (isConflict)
            {
                cell.button.Text.color = conflictColor;
            }
        }
    }

    void ApplyHoverRemovePreview(Item_Instance existing)
    {
        if (currentPreview == null || previewCells.Count == 0) return;
        ClearHoverPreview();
        currentPreview.SimulateHoverRemove(existing, hoverConflictSlots);
        Color32 conflictColor = scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color;

        for (int i = 0; i < previewCells.Count; i++)
        {
            var cell = previewCells[i];
            if (cell.button == null) continue;
            if (hoverConflictSlots.Contains((cell.cellIndex, cell.layer, cell.slot)))
                cell.button.Text.color = conflictColor;
        }
    }

    void ApplyHoverLayerTogglePreview(BodyEquipLayer layer)
    {
        if (draft == null || currentPreview == null || previewCells.Count == 0) return;
        ClearHoverPreview();

        var simulated = draft.Clone();
        bool nextOverride = !simulated.Overrides(layer);
        if (layer == BodyEquipLayer.Skin) simulated.overrideSkin = nextOverride;
        else if (layer == BodyEquipLayer.Inner) simulated.overrideInner = nextOverride;
        else if (layer == BodyEquipLayer.Outer) simulated.overrideOuter = nextOverride;

        if (!nextOverride)
        {
            var simPieces = variantIndex < 0 ? simulated.pieces : simulated.variants[variantIndex].pieces;
            simPieces.RemoveAll(p =>
            {
                if (p == null) return true;
                var comp = new Item_Instance(p.baseID, p.nameOverwrite).Comp_Equippable;
                return comp != null && comp.equipLayer == layer;
            });
        }

        var nextPreview = new OutfitEquipmentPreview(character);
        nextPreview.Apply(character, ResolveOutfitForPreview(simulated), out _, explain: false);

        var display = scr_System_CentralControl.current.DisplaySetting;
        Color32 removeColor = display.TextColor_conflict.Color;
        Color32 addColor = display.TextColor_toggle.Color;
        string removeHex = ColorUtility.ToHtmlStringRGB(removeColor);
        string addHex = ColorUtility.ToHtmlStringRGB(addColor);

        for (int i = 0; i < previewCells.Count; i++)
        {
            var cell = previewCells[i];
            if (cell.button == null || cell.layer != layer) continue;

            bool hadItem = currentPreview.TryGetProjectedSlot(cell.cellIndex, cell.layer, cell.slot, out var oldItem, out _, out _);
            bool hasItem = nextPreview.TryGetProjectedSlot(cell.cellIndex, cell.layer, cell.slot, out var newItem, out _, out _);
            bool same = hadItem == hasItem && (!hadItem || (oldItem.BaseID == newItem.BaseID && oldItem.nameOverwrite == newItem.nameOverwrite));
            if (same) continue;

            if (hadItem && hasItem)
            {
                cell.button.Text.text = $"<color=#{removeHex}>{oldItem.DisplayName}</color> -> <color=#{addHex}>{newItem.DisplayName}</color>";
            }
            else if (hadItem)
            {
                cell.button.Text.color = removeColor;
            }
            else if (hasItem)
            {
                cell.button.Text.text = newItem.DisplayName;
                cell.button.Text.color = addColor;
            }
        }
    }

    void ClearHoverPreview()
    {
        for (int i = 0; i < previewCells.Count; i++)
        {
            var cell = previewCells[i];
            if (cell.button == null) continue;
            cell.button.Text.text = cell.baseText;
            cell.button.Text.color = cell.baseColor;
        }
    }

    scr_WardrobeGroupBlock SpawnGroupBlock(RectTransform parent, List<GameObject> objectTracker, string headerText)
    {
        var block = Instantiate(prefab_groupBlock);
        block.transform.SetParent(parent, false);
        block.InitializeData(headerText);
        objectTracker.Add(block.gameObject);
        return block;
    }

    scr_SelectableText SpawnLinkButton(RectTransform container, List<scr_SelectableText> buttonTracker, string label, System.Action action,
        Func<bool> enabled = null, bool isToggle = false, bool selected = false, bool showBrackets = true,
        string tooltip = null, string disabledTooltip = null)
    {
        var rect = Instantiate(prefab_text_linkbutton);
        rect.SetParent(container, false);
        var btn = rect.GetComponent<scr_SelectableText>();
        btn.showBrackets = showBrackets;
        int id = AssertUniqueHash(btn.GetHashCode());
        btn.Initialize(this, new Button_Entry(this, action ?? (() => { }), enabled, tooltip, disabledTooltip));
        btn.optionID = id;
        if (isToggle || selected)
        {
            btn.isButtonToggle = true;
            btn.Toggle(true, selected);
        }
        btn.SetText(label);
        buttonsByID.Add(id, btn);
        validatorsByID.Add(id, btn.Validator);
        buttonTracker.Add(btn);
        return btn;
    }

    static string BuildItemTooltip(Item_Instance item, bool canWear, string restrictReason, bool isInherited)
    {
        if (item == null) return "";
        var lines = new List<string> { item.DisplayName };
        var comp = item.Comp_Equippable;
        if (comp != null && !string.IsNullOrEmpty(comp.Tooltip))
            lines.Add(comp.Tooltip);
        if (isInherited)
            lines.Add(LocalizeDictionary.QueryThenParse("ui_wardrobe_inherited_tooltip"));
        if (!canWear && !string.IsNullOrEmpty(restrictReason))
            lines.Add(Utility.WrapTextColor(restrictReason, scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color));
        return string.Join("\n", lines);
    }

    static int LayerSortOrder(BodyEquipLayer layer)
    {
        switch (layer)
        {
            case BodyEquipLayer.Skin: return 0;
            case BodyEquipLayer.Inner: return 1;
            case BodyEquipLayer.Outer: return 2;
            default: return 3;
        }
    }

    static string LayerDisplayName(BodyEquipLayer layer) => LocalizeDictionary.QueryThenParse("equip_layer_" + layer);
    static string SlotDisplayName(BodyPartEquipSlot slot) => LocalizeDictionary.QueryThenParse("equip_slot_" + Utility.GetEnumString(typeof(BodyPartEquipSlot), slot));

    void PopulateCopies()
    {
        var sources = new List<Character_Trainable> { character };
        var editingFaction = character.Wardrobe.EditingFaction(draft.key);
        if (editingFaction?.ManagedChara != null)
        {
            foreach (var other in editingFaction.ManagedChara)
                if (other?.Wardrobe != null && !sources.Contains(other)) sources.Add(other);
        }
        foreach (var sourceCharacter in sources)
        foreach (var outfit in sourceCharacter.Wardrobe.PlayerOutfits)
        {
            if (outfit == null || !Character_Wardrobe.IsPoolKey(outfit.key)) continue;
            if (sourceCharacter == character && outfit.key == draft.key) continue;
            var source = outfit;
            MakeOptionEntry(prefab_option, copyList, copyEntries, sourceCharacter.FirstName + ": " + source.DisplayName,
                LocalizeDictionary.QueryThenParse("ui_wardrobe_copy_unavailableNote"), "ui_wardrobe_copy", () =>
                {
                    string key = draft.key;
                    draft = source.Clone(); draft.key = key; draft.playerEdited = true;
                    var stock = new HashSet<string>(available.Select(p => p.baseID));
                    // toy pieces come from this character's own inventory (a shortage shows and blocks saving)
                    draft.pieces.RemoveAll(p => p == null || (!OutfitUtility.IsToyPiece(p) && !stock.Contains(p.baseID)));
                    foreach (var variant in draft.variants) variant.pieces.RemoveAll(p => p == null || (!OutfitUtility.IsToyPiece(p) && !stock.Contains(p.baseID)));
                    nameInput.SetTextWithoutNotify(draft.name);
                    variantIndex = -1; showCopies = false;
                    Rebuild();
                });
        }
    }

    void MakeOptionEntry(scr_WardrobeEditEntry prefab, RectTransform container, List<scr_WardrobeEditEntry> entryTracker, string label, string details, string actionLabel,
        System.Action action, Func<bool> enabled = null, bool selected = false, string disabledTooltip = null)
    {
        var row = Instantiate(prefab);
        row.transform.SetParent(container, false);
        int id = AssertUniqueHash(row.GetHashCode());
        row.button.Initialize(this, new Button_Entry(this, action, enabled, null, disabledTooltip));
        row.button.optionID = id;
        row.button.isButtonToggle = true;
        row.button.Toggle(true, selected);
        row.InitializeData(label, details, actionLabel);
        buttonsByID.Add(id, row.button);
        validatorsByID.Add(id, row.button.Validator);
        entryTracker.Add(row);
    }

    void ClearEntries(List<scr_WardrobeEditEntry> list)
    {
        foreach (var row in list)
        {
            if (row == null) continue;
            int id = row.button.optionID;
            buttonsByID.Remove(id);
            if (validatorsByID.TryGetValue(id, out var validator)) validator.Destroy();
            validatorsByID.Remove(id);
            row.gameObject.SetActive(false);
            Destroy(row.gameObject);
        }
        list.Clear();
    }

    void ClearButtons(List<scr_SelectableText> list)
    {
        foreach (var btn in list)
        {
            if (btn == null) continue;
            int id = btn.optionID;
            buttonsByID.Remove(id);
            if (validatorsByID.TryGetValue(id, out var validator)) validator.Destroy();
            validatorsByID.Remove(id);
            btn.gameObject.SetActive(false);
            Destroy(btn.gameObject);
        }
        list.Clear();
    }

    static void ClearObjects(List<GameObject> list)
    {
        foreach (var obj in list)
        {
            if (obj == null) continue;
            obj.SetActive(false);
            Destroy(obj);
        }
        list.Clear();
    }

    public override void Notify(int optionID)
    {
        if (!validatorsByID.TryGetValue(optionID, out var validator)) return;
        if (!validator.IsButtonValid()) { ValidateAll(); return; }
        if (validator is I_ButtonClickable clickable) clickable.OnClickButton();
        if (this != null) ValidateAll();
    }

    void HandleAction(int id)
    {
        switch (id)
        {
            case CancelID: Close(); return;
            case SaveID: if (Commit()) Close(); return;
            case RandomID: Randomize(); return;
            case CopyID: showCopies = true; RebuildInventoryPanel(); return;
            case InventoryID: showCopies = false; RebuildInventoryPanel(); return;
            case ClearID: Pieces.Clear(); Rebuild(); return;
            case SkinID:
                draft.overrideSkin = !draft.overrideSkin;
                if (!draft.overrideSkin) RemovePiecesOnLayer(BodyEquipLayer.Skin);
                Rebuild();
                return;
            case InnerID:
                draft.overrideInner = !draft.overrideInner;
                if (!draft.overrideInner) RemovePiecesOnLayer(BodyEquipLayer.Inner);
                Rebuild();
                return;
            case OuterID:
                draft.overrideOuter = !draft.overrideOuter;
                if (!draft.overrideOuter) RemovePiecesOnLayer(BodyEquipLayer.Outer);
                Rebuild();
                return;
            case LocaleID: draft.limitToLocaleFaction = !draft.limitToLocaleFaction; break;
            case InternalID: draft.overrideInternal = !draft.OverridesInternal; Rebuild(); return;
        }
    }

    void RemovePiecesOnLayer(BodyEquipLayer layer)
    {
        Pieces.RemoveAll(p =>
        {
            if (p == null) return true;
            // toy pieces don't belong to the layer overrides (overrideInternal decides)
            if (OutfitUtility.IsToyPiece(p)) return false;
            var comp = new Item_Instance(p.baseID, p.nameOverwrite).Comp_Equippable;
            return comp != null && comp.equipLayer == layer;
        });
    }

    bool Commit() => character.Wardrobe.SavePlayerOutfit(draft, out notice);

    void Randomize()
    {
        var original = draft.Clone();
        // Obey current layer override toggles and equipment intendedFor preference (e.g. no female-only items on a male character).
        var eligible = new List<(OutfitPiece piece, ItemComponent_Equippable comp)>();
        foreach (var piece in available)
        {
            var comp = new Item_Instance(piece.baseID, piece.nameOverwrite).Comp_Equippable;
            if (comp == null) continue;
            if (!draft.Overrides(comp.equipLayer)) continue;
            if (!comp.CanBeWornBy(character, out _, explain: false)) continue;
            if (!comp.IsIntendedFor(character)) continue;
            eligible.Add((piece, comp));
        }

        for (int attempt = 0; attempt < 40; attempt++)
        {
            draft.pieces.Clear();
            variantIndex = -1;
            var used = new HashSet<(BodyEquipLayer, BodyPartEquipSlot)>();
            foreach (var entry in eligible.OrderBy(_ => UnityEngine.Random.value))
            {
                var comp = entry.comp;
                if (comp.equipSlot.Any(s => used.Contains((comp.equipLayer, s))) || UnityEngine.Random.value < .3f) continue;
                draft.pieces.Add(entry.piece.Clone());
                foreach (var slot in comp.equipSlot) used.Add((comp.equipLayer, slot));
            }
            if (!character.Wardrobe.ValidateDraft(draft, out _)) continue;
            notice = LocalizeDictionary.QueryThenParse("ui_wardrobe_notice_randomCreated");
            Rebuild();
            return;
        }
        draft = original;
        notice = LocalizeDictionary.QueryThenParse("ui_wardrobe_notice_randomFailed");
        Rebuild();
    }

    void Close() => scr_System_SceneManager.current.UnloadLastCanvasFromScene(typeof(scr_WardrobeEditor));

    public void OnPointerClick(PointerEventData eventData)
    {
        if ((eventData.button == PointerEventData.InputButton.Right && UtilityEX.isClickBelowDragThreshold(eventData))
            || (eventData.rawPointerPress != null && eventData.rawPointerPress.GetComponent<scr_Menu_CharaDetail>() != null)) Close();
    }

    protected override void OnDestroy()
    {
        if (nameInput != null) nameInput.onValueChanged.RemoveListener(OnNameChanged);
        if (layerFilterDropdown != null) layerFilterDropdown.onValueChanged.RemoveListener(OnLayerFilterChanged);
        if (slotFilterDropdown != null) slotFilterDropdown.onValueChanged.RemoveListener(OnSlotFilterChanged);
        base.OnDestroy(); // The scene manager owns normal-close callbacks; destruction/shutdown never commits a draft.
    }

    class Button_MenuAction : ButtonValidator, I_ButtonClickable
    {
        readonly scr_WardrobeEditor menu;
        readonly int id;
        public Button_MenuAction(scr_WardrobeEditor menu, int id) : base(menu) { this.menu = menu; this.id = id; }
        public override bool IsButtonValid()
        {
            state = ButtonValidator_States.Valid; tooltip = "";
            if (id == CancelID) return true;
            if (!menu.Editable) { state = ButtonValidator_States.Invalid; tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_notEditable"); return false; }
            if (id == SaveID)
            {
                string saveNote = LocalizeDictionary.QueryThenParse("ui_wardrobe_save_tooltip");
                // not enough toys owned for the toy pieces: can't be saved (Plan_OutfitSexToys.md D5)
                if (!string.IsNullOrEmpty(menu.toyShortage))
                {
                    state = ButtonValidator_States.Invalid;
                    tooltip = menu.toyShortage;
                    return false;
                }
                if (!menu.draftValid)
                {
                    state = ButtonValidator_States.Conflict;
                    tooltip = menu.validationReason + "\n" + LocalizeDictionary.QueryThenParse("ui_wardrobe_save_incomplete_tooltip") + "\n" + saveNote;
                }
                else
                {
                    tooltip = saveNote;
                }
                return true;
            }
            if (id == InventoryID) return menu.showCopies;
            if (id == CopyID)
            {
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_chooseCopy_tooltip");
                return !menu.showCopies;
            }
            if (id == LocaleID)
            {
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_venueOnly_tooltip");
                return true;
            }
            if (id == InternalID)
            {
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_overrideInternal_tooltip");
                return true;
            }
            if (id == SkinID || id == InnerID || id == OuterID)
            {
                BodyEquipLayer layer = id == SkinID ? BodyEquipLayer.Skin : id == InnerID ? BodyEquipLayer.Inner : BodyEquipLayer.Outer;
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_replaceLayer_tooltip")
                    .Replace("$layer$", LayerDisplayName(layer));
                return true;
            }
            return (id >= RandomID && id <= ClearID);
        }
        public void OnClickButton() => menu.HandleAction(id);
    }

    class Button_Entry : ButtonValidator, I_ButtonClickable
    {
        readonly scr_WardrobeEditor menu;
        readonly System.Action action;
        readonly Func<bool> enabled;
        string enabledTooltip;
        string disabledTooltip;
        public Button_Entry(scr_WardrobeEditor menu, System.Action action, Func<bool> enabled,
            string enabledTooltip = null, string disabledTooltip = null) : base(menu)
        {
            this.menu = menu;
            this.action = action;
            this.enabled = enabled;
            this.enabledTooltip = enabledTooltip;
            this.disabledTooltip = disabledTooltip;
        }
        public void SetTooltips(string enabledTip, string disabledTip)
        {
            enabledTooltip = enabledTip;
            disabledTooltip = disabledTip;
        }
        public override bool IsButtonValid()
        {
            bool valid = menu.Editable && (enabled == null || enabled());
            state = valid ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            tooltip = valid ? (enabledTooltip ?? "")
                : !menu.Editable ? "The responsible faction must be player managed."
                : !string.IsNullOrEmpty(disabledTooltip) ? disabledTooltip : "This piece is already included.";
            return valid;
        }
        public void OnClickButton() => action();
    }
}
