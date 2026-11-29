using System.Collections.Generic;
using System;
using UnityEngine;
using UnityEngine.UI;

public class scr_equip_wardrobe : MonoBehaviour
{
    /// <summary> the wardrobe key this box lists - set even when no outfit is (outfit null) </summary>
    public string key = "";
    /// <summary> the key's outfit, null = none set (the default clothes are worn for it) </summary>
    public OutfitSet outfit;
    public RectTransform selfRect;

    public scr_HoverableText keywords;
    public scr_HoverableText overrides;

    public scr_HoverableText prefab_equip;
    public RectTransform outfitsRect;
    public RectTransform equipRect;

    public RectTransform bodyHairstyleRect;
    public scr_HoverableText hairstyle;
    public scr_HoverableText body;

    public RectTransform variantRect;
    public scr_wardrobe_outfitvariant prefab_equipvariant;

    public scr_SelectableText btn_Edit;
    public scr_SelectableText btn_Delete;
    public scr_SelectableText btn_UseRandom;

    public Image bgimage;

    bool canEdit = false;

    public void InitializeData(Character_Trainable c, WardrobeEntry entry, bool allowDelete = false)
    {
        Utility.DestroyAllChildrenFrom(equipRect, 0);
        Utility.DestroyAllChildrenFrom(variantRect, 0);
        key = entry.key;
        outfit = entry.outfit;
        var wd = entry.outfit;

        bool hideEdit = OutfitUtility.IsHardcodedNonEditableKey(entry.key);
        bool isPool = Character_Wardrobe.IsPoolKey(entry.key);

        if (isPool)
            keywords.SetText(wd != null && !string.IsNullOrEmpty(wd.name) ? wd.name : entry.DisplayName);
        else
            keywords.SetText(wd != null && !string.IsNullOrEmpty(wd.name) ? $"{entry.DisplayName} —— {wd.name}" : entry.DisplayName);

        bgimage.color = scr_System_CentralControl.current.DisplaySetting.BackgroundColor_Transparent.Color;

        if (btn_Edit != null) btn_Edit.gameObject.SetActive(!hideEdit);

        bool canDelete = !hideEdit && c?.Wardrobe?.CanEdit(entry.key) == true
            && (allowDelete || c.Wardrobe.GetPlayerOutfit(entry.key) != null);
        if (btn_Delete != null) btn_Delete.gameObject.SetActive(canDelete);

        bool showUseRandom = !hideEdit && !isPool && c?.Wardrobe?.CanEdit(entry.key) == true
            && (entry.kind == OutfitKeyKind.Reserved || c.Wardrobe.GetPlayerOutfit(entry.key) != null);
        if (btn_UseRandom != null)
        {
            btn_UseRandom.gameObject.SetActive(showUseRandom);
            if (showUseRandom)
            {
                btn_UseRandom.isButtonToggle = true;
                btn_UseRandom.Toggle(true, c.Wardrobe.IsUseRandomToggled(entry.key));
            }
        }

        if (entry.key == OutfitUtility.Key_Inventory)
        {
            int invPieceCount = 0;
            if (c?.Inventory?.Contents != null)
            {
                foreach (var item in c.Inventory.Contents)
                {
                    if (item == null || item.Count <= 0 || item.markForDelete || item.RefID < 0) continue;
                    var comp = item.Comp_Equippable;
                    if (comp == null) continue;
                    if (comp.equipLayer != BodyEquipLayer.Skin && comp.equipLayer != BodyEquipLayer.Inner && comp.equipLayer != BodyEquipLayer.Outer) continue;
                    var box = Instantiate(prefab_equip);
                    box.SelfRect.SetParent(equipRect, false);
                    box.SetText(item.DisplayName);
                    invPieceCount++;
                }
            }
            overrides.SetText(LocalizeDictionary.QueryThenParse("ui_wardrobe_inventory_desc"));
            hairstyle.SetText("");
            body.SetText("");
            SetSectionActive(outfitsRect, invPieceCount > 0);
            SetSectionActive(bodyHairstyleRect, false);
            SetSectionActive(variantRect, false);
            return;
        }

        if (wd == null)
        {
            string randomSummary = FormatRandomUsageSummary(c, entry.key);
            string fallback = FormatEmptyFallback(c, entry.key);
            overrides.SetText(string.IsNullOrEmpty(randomSummary) ? fallback : randomSummary + "\n" + fallback);
            hairstyle.SetText("");
            body.SetText("");

            int fallbackPieceCount = 0;
            var filteredFallback = c?.Wardrobe?.GetFilteredFallbackOutfit(entry.key);
            if (filteredFallback?.pieces != null && filteredFallback.pieces.Count > 0)
            {
                var dimColor = scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color;
                string inheritedTip = LocalizeDictionary.QueryThenParse("ui_wardrobe_inherited_tooltip");
                foreach (var piece in filteredFallback.pieces)
                {
                    if (piece == null) continue;
                    var box = Instantiate(prefab_equip);
                    box.SelfRect.SetParent(equipRect, false);
                    box.SetText(Utility.WrapTextColor(piece.DisplayName, dimColor));
                    box.SetExternalTooltip(inheritedTip);
                    fallbackPieceCount++;
                }
            }

            SetSectionActive(outfitsRect, fallbackPieceCount > 0);
            SetSectionActive(bodyHairstyleRect, false);
            SetSectionActive(variantRect, false);
            return;
        }

        int pieceCount = 0;
        if (wd.pieces != null)
        {
            foreach (var i in wd.pieces)
            {
                if (i == null) continue;
                var box = Instantiate(prefab_equip);
                box.SelfRect.SetParent(equipRect, false);
                box.SetText(i.DisplayName);
                pieceCount++;
            }
        }

        // Also show inherited clothing pieces from non-overridden inventory layers (dimmed)
        if (c != null && (!wd.overrideSkin || !wd.overrideInner || !wd.overrideOuter))
        {
            var resolved = wd;
            if (wd.variants != null && wd.variants.Count > 0)
            {
                var tags = new List<string>();
                OutfitUtility.GetContextTags(c, tags);
                resolved = wd.Resolve(tags, out _);
            }
            var preview = new OutfitEquipmentPreview(c);
            preview.Apply(c, resolved, out _, explain: false);
            var inherited = preview.GetInheritedItems();
            var dimColor = scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color;
            string inheritedTip = LocalizeDictionary.QueryThenParse("ui_wardrobe_inherited_tooltip");
            foreach (var item in inherited)
            {
                var box = Instantiate(prefab_equip);
                box.SelfRect.SetParent(equipRect, false);
                box.SetText(Utility.WrapTextColor(item.DisplayName, dimColor));
                box.SetExternalTooltip(inheritedTip);
                pieceCount++;
            }
        }

        List<string> types = new List<string>();
        bool safeMode = scr_System_CentralControl.current != null && scr_System_CentralControl.current.isSafeMode;
        var replacedLayers = new List<string>();
        var keptLayers = new List<string>();
        foreach (var layer in OutfitUtility.AllLayers)
        {
            if (safeMode && layer == BodyEquipLayer.Skin) continue;
            string layerName = LocalizeDictionary.QueryThenParse("equip_layer_" + layer);
            if (wd.Overrides(layer)) replacedLayers.Add(layerName);
            else keptLayers.Add(layerName);
        }
        string listSep = LocalizeDictionary.QueryThenParse("ui_wardrobe_listSeparator");
        if (replacedLayers.Count > 0)
            types.Add(LocalizeDictionary.QueryThenParse("ui_wardrobe_flag_replaces").Replace("$layers$", String.Join(listSep, replacedLayers)));
        if (keptLayers.Count > 0)
            types.Add(LocalizeDictionary.QueryThenParse("ui_wardrobe_flag_keeps").Replace("$layers$", String.Join(listSep, keptLayers)));

        if (wd.limitToLocaleFaction)
            types.Add(LocalizeDictionary.QueryThenParse("ui_wardrobe_venueOnly"));
        if (wd.sleepKeepLayers.Count > 0)
        {
            var sleepNames = new List<string>();
            foreach (var l in wd.sleepKeepLayers) sleepNames.Add(LocalizeDictionary.QueryThenParse("equip_layer_" + l));
            types.Add(LocalizeDictionary.QueryThenParse("ui_wardrobe_flag_sleepKeep").Replace("$layers$", String.Join(listSep, sleepNames)));
        }
        if (wd.restKeepLayers.Count > 0)
        {
            var restNames = new List<string>();
            foreach (var l in wd.restKeepLayers) restNames.Add(LocalizeDictionary.QueryThenParse("equip_layer_" + l));
            types.Add(LocalizeDictionary.QueryThenParse("ui_wardrobe_flag_restKeep").Replace("$layers$", String.Join(listSep, restNames)));
        }

        if (wd.hairstyleOverride == null) hairstyle.SetText("");
        else hairstyle.SetText(LocalizeDictionary.QueryThenParse("ui_wardrobe_flag_hairstyleOverride"));

        if (wd.bodyTraitOverrides.Count > 0)
        {
            var traitNames = new List<string>();
            foreach (var t in wd.bodyTraitOverrides) traitNames.Add(LocalizeDictionary.QueryThenParse(t));
            body.SetText(LocalizeDictionary.QueryThenParse("ui_wardrobe_flag_bodyOverride").Replace("$traits$", String.Join(listSep, traitNames)));
        }
        else body.SetText("");


        string statusLine;
        if (wd.playerEdited)
        {
            bool valid = c.Wardrobe.ValidateDraft(wd, out var reason);
            statusLine = valid
                ? LocalizeDictionary.QueryThenParse("ui_wardrobe_status_valid")
                : LocalizeDictionary.QueryThenParse("ui_wardrobe_status_incomplete").Replace("$reason$", reason);
        }
        else statusLine = LocalizeDictionary.QueryThenParse("ui_wardrobe_status_supplied");

        string randomLine = isPool ? "" : FormatRandomUsageSummary(c, entry.key);
        string typeLine = String.Join(" | ", types);
        var summaryParts = new List<string>();
        if (!string.IsNullOrEmpty(randomLine)) summaryParts.Add(randomLine);
        if (!string.IsNullOrEmpty(statusLine)) summaryParts.Add(statusLine);
        if (!string.IsNullOrEmpty(typeLine)) summaryParts.Add(typeLine);
        overrides.SetText(String.Join("\n", summaryParts));

        foreach(var variant in wd.variants)
        {
            var box = Instantiate(prefab_equipvariant);
            box.selfRect.SetParent(variantRect, false);
            box.InitializeData(variant);
        }

        SetSectionActive(outfitsRect, pieceCount > 0);
        SetSectionActive(bodyHairstyleRect, wd.hairstyleOverride != null || (wd.bodyTraitOverrides != null && wd.bodyTraitOverrides.Count > 0));
        SetSectionActive(variantRect, wd.variants != null && wd.variants.Count > 0);
    }

    static string FormatRandomUsageSummary(Character_Trainable c, string key)
    {
        if (c?.Wardrobe == null || !c.Wardrobe.UsesRandomOutfit(key)) return "";
        var valid = c.Wardrobe.GetValidRandomOutfits(key);
        if (valid.Count == 0)
            return LocalizeDictionary.QueryThenParse("ui_wardrobe_random_none");
        var names = new List<string>(valid.Count);
        for (int i = 0; i < valid.Count; i++) names.Add(valid[i].DisplayName);
        return LocalizeDictionary.QueryThenParse("ui_wardrobe_random_available")
            .Replace("$count$", valid.Count.ToString())
            .Replace("$list$", String.Join(", ", names));
    }

    static void SetSectionActive(RectTransform rect, bool active)
    {
        if (rect != null) rect.gameObject.SetActive(active);
    }

    static string FormatEmptyFallback(Character_Trainable c, string key)
    {
        if (key == OutfitUtility.Key_Sleep || key == OutfitUtility.Key_SleepTemp)
            return LocalizeDictionary.QueryThenParse("ui_wardrobe_noOutfit_usingExisting");

        string fallbackKey = OutfitUtility.Key_Inventory;
        if (key != OutfitUtility.Key_Default)
        {
            var defaultOutfit = c?.Wardrobe?.GetOutfit(OutfitUtility.Key_Default);
            if (defaultOutfit != null && !defaultOutfit.IsEmpty)
                fallbackKey = OutfitUtility.Key_Default;
        }
        return LocalizeDictionary.QueryThenParse("ui_wardrobe_noOutfit_usingFallback")
            .Replace("$fallback$", OutfitUtility.KeyDisplayName(fallbackKey));
    }

}
