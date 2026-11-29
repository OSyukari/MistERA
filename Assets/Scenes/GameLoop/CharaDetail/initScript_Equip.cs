using System.Collections.Generic;
using UnityEngine;
using System;
using TMPro;
using System.Linq;

public class initScript_Equip: MonoBehaviour
{
    public RectTransform skinTitle, skinButton;

    public scr_HoverableText currentOutfit;
    public RectTransform rect_wardrobes, rect_wardrobes_outfits, rect_randomOutfits;
    public scr_equip_wardrobe prefab_outfit;
    public scr_WardrobeEditor canvas_WardrobeEdit;
    public scr_WardrobeAddKeyMenu canvas_WardrobeAddKey;
    public scr_SelectableText btn_AddOutfit;
    public scr_SelectableText btn_AddRandomOutfit;

    public scr_equip_wardrobe Outfit_Inventory, Outfit_Default, Outfit_Home, Outfit_Home_Temp, Outfit_Sleep, Outfit_Sleep_Temp;

    scr_Menu_CharaDetail parent;
    Character_Trainable lastCharacter;
    readonly HashSet<string> addedOptionalKeys = new HashSet<string>();

    public scr_HoverableText description;

    public void InitializeData(Character_Trainable c, scr_Menu_CharaDetail parent)
    {
        this.parent = parent;
        if (lastCharacter != c)
        {
            addedOptionalKeys.Clear();
            lastCharacter = c;
        }

        if (scr_System_CentralControl.current.isSafeMode)
        {
            skinTitle.gameObject.SetActive(false);
            skinButton.gameObject.SetActive(false);
        }

        var outfitName = c.Wardrobe.ActiveOutfit?.DisplayName ?? OutfitUtility.KeyDisplayName(OutfitUtility.Key_Inventory);
        currentOutfit.SetText(LocalizeDictionary.QueryThenParse("ui_wardrobe_currentOutfit").Replace("$outfit$", outfitName));

        foreach (var row in rect_wardrobes_outfits.GetComponentsInChildren<scr_equip_wardrobe>(true)) parent.UnregisterOutfit(row);
        if (rect_randomOutfits != null)
            foreach (var row in rect_randomOutfits.GetComponentsInChildren<scr_equip_wardrobe>(true)) parent.UnregisterOutfit(row);
        foreach (var row in new[] { Outfit_Inventory, Outfit_Default, Outfit_Home, Outfit_Home_Temp, Outfit_Sleep, Outfit_Sleep_Temp })
            if (row != null) parent.UnregisterOutfit(row);
        if (btn_AddOutfit != null) parent.UnregisterWardrobeButton(btn_AddOutfit);
        if (btn_AddRandomOutfit != null) parent.UnregisterWardrobeButton(btn_AddRandomOutfit);
        Utility.DestroyAllChildrenFrom(rect_wardrobes_outfits, 0);
        if (rect_randomOutfits != null) Utility.DestroyAllChildrenFrom(rect_randomOutfits, 0);

        if (Outfit_Home_Temp != null) Outfit_Home_Temp.gameObject.SetActive(false);
        if (Outfit_Sleep_Temp != null) Outfit_Sleep_Temp.gameObject.SetActive(false);

        var invBox = Outfit_Inventory;
        if (invBox != null)
        {
            invBox.gameObject.SetActive(true);
        }
        else
        {
            invBox = Instantiate(prefab_outfit);
            invBox.selfRect.SetParent(rect_wardrobes_outfits, false);
        }
        invBox.InitializeData(c, new WardrobeEntry(OutfitUtility.Key_Inventory, null));

        RecreationUtility.RegisterWardrobeOpportunities(c);
        var randomContainer = rect_randomOutfits != null ? rect_randomOutfits : rect_wardrobes_outfits;
        // Display reserved keys (except empty _temp), outfits that are already set, keys with dress code/outfit requirements,
        // and optional keys explicitly added via the Add Outfit picker. Random pool outfits go into rect_randomOutfits.
        foreach (var entry in c.Wardrobe.GetEntries())
        {
            if ((entry.key == OutfitUtility.Key_HomeTemp || entry.key == OutfitUtility.Key_SleepTemp) && !entry.HasOutfit)
                continue;

            bool isPool = Character_Wardrobe.IsPoolKey(entry.key);
            bool isOptionalDynamic = entry.kind == OutfitKeyKind.Activity || entry.kind == OutfitKeyKind.MemberType;
            bool manuallyAdded = addedOptionalKeys.Contains(entry.key);
            if (isOptionalDynamic && !entry.HasOutfit && !manuallyAdded && !c.Wardrobe.RequiresOutfit(entry.key))
                continue;

            var box = UsePresetOutfitRect(entry.key);
            if (box != null)
            {
                box.gameObject.SetActive(true);
            }
            else
            {
                box = Instantiate(prefab_outfit);
                box.selfRect.SetParent(isPool ? randomContainer : rect_wardrobes_outfits, false);
            }

            box.InitializeData(c, entry, allowDelete: manuallyAdded);
            if (!OutfitUtility.IsHardcodedNonEditableKey(entry.key))
                parent.RegisterOutfit(box);
        }
        if (btn_AddOutfit != null)
            parent.RegisterWardrobeButton(btn_AddOutfit, new ButtonValidator_AddOutfit(parent, btn_AddOutfit));
        if (btn_AddRandomOutfit != null)
            parent.RegisterWardrobeButton(btn_AddRandomOutfit, new ButtonValidator_AddRandomOutfit(parent, btn_AddRandomOutfit));
    }

    public void AddOptionalKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        addedOptionalKeys.Add(key);
    }

    public void RemoveOptionalKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        addedOptionalKeys.Remove(key);
    }

    public bool IsOptionalKeyAdded(string key) => !string.IsNullOrEmpty(key) && addedOptionalKeys.Contains(key);

    scr_equip_wardrobe UsePresetOutfitRect(string key)
    {
        if (key == OutfitUtility.Key_Inventory) return Outfit_Inventory;
        else if (key == OutfitUtility.Key_Default) return Outfit_Default;
        else if (key == OutfitUtility.Key_Home) return Outfit_Home;
        else if (key == OutfitUtility.Key_HomeTemp) return Outfit_Home_Temp;
        else if (key == OutfitUtility.Key_Sleep) return Outfit_Sleep;
        else if (key == OutfitUtility.Key_SleepTemp) return Outfit_Sleep_Temp;
        else return null;
    }


    public class ButtonValidator_CanEditOutfit : ButtonValidator, I_ButtonClickable
    {
        new scr_Menu_CharaDetail parent;
        scr_SelectableText text;
        /// <summary> the wardrobe key to edit - its outfit may not exist yet </summary>
        string key;
        public ButtonValidator_CanEditOutfit(scr_Menu_CharaDetail parent, scr_SelectableText text, string key) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.key = key ?? "";
        }

        public override bool IsButtonValid()
        {
            bool allowed = parent.chara?.Wardrobe?.CanEdit(key) == true;
            if (!allowed) { tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_notEditable"); return false; }
            var prefab = parent.initScript_Equip.canvas_WardrobeEdit;
            if (prefab == null) { tooltip = "Assign the wardrobe editor canvas prefab."; return false; }
            if (!prefab.IsConfigured(out tooltip)) return false;
            tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_edit_tooltip");
            return true;
        }

        public void OnClickButton()
        {
            if (!IsButtonValid()) return;
            var editor = scr_System_SceneManager.current.LoadCanvasIntoScene(parent, parent.initScript_Equip.canvas_WardrobeEdit)
                .GetComponent<scr_WardrobeEditor>();
            editor.InitializeWithArgument(parent.chara, key, () =>
            {
                parent.initScript_Equip.InitializeData(parent.chara, parent);
                parent.ValidateAll();
            });
        }
    }

    public class ButtonValidator_DeleteOutfit : ButtonValidator, I_ButtonClickable
    {
        new scr_Menu_CharaDetail parent;
        scr_SelectableText text;
        string key;
        public ButtonValidator_DeleteOutfit(scr_Menu_CharaDetail parent, scr_SelectableText text, string key) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.key = key ?? "";
        }

        public override bool IsButtonValid()
        {
            var wardrobe = parent.chara?.Wardrobe;
            bool allowed = wardrobe?.CanEdit(key) == true
                && (wardrobe.GetPlayerOutfit(key) != null || parent.initScript_Equip.IsOptionalKeyAdded(key));
            if (!allowed)
            {
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_notEditable");
                return false;
            }
            tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_delete_tooltip");
            return true;
        }

        public void OnClickButton()
        {
            if (!IsButtonValid()) return;
            parent.initScript_Equip.RemoveOptionalKey(key);
            parent.chara.Wardrobe.RemovePlayerOutfit(key);
            parent.initScript_Equip.InitializeData(parent.chara, parent);
            parent.ValidateAll();
        }
    }

    public class ButtonValidator_AddOutfit : ButtonValidator, I_ButtonClickable
    {
        new scr_Menu_CharaDetail parent;
        scr_SelectableText text;
        public ButtonValidator_AddOutfit(scr_Menu_CharaDetail parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            var prefab = parent.initScript_Equip.canvas_WardrobeAddKey;
            if (prefab == null) { tooltip = "Assign the wardrobe add-key canvas prefab."; return false; }
            if (!prefab.IsConfigured(out tooltip)) return false;
            tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_tooltip");
            return true;
        }

        public void OnClickButton()
        {
            if (!IsButtonValid()) return;
            var picker = scr_System_SceneManager.current.LoadCanvasIntoScene(parent, parent.initScript_Equip.canvas_WardrobeAddKey)
                .GetComponent<scr_WardrobeAddKeyMenu>();
            picker.InitializeWithArgument(
                parent.chara,
                parent.initScript_Equip.addedOptionalKeys,
                selectedKey => parent.initScript_Equip.AddOptionalKey(selectedKey),
                () =>
                {
                    parent.initScript_Equip.InitializeData(parent.chara, parent);
                    parent.ValidateAll();
                });
        }
    }

    public class ButtonValidator_AddRandomOutfit : ButtonValidator, I_ButtonClickable
    {
        new scr_Menu_CharaDetail parent;
        scr_SelectableText text;
        public ButtonValidator_AddRandomOutfit(scr_Menu_CharaDetail parent, scr_SelectableText text) : base(parent)
        {
            this.parent = parent;
            this.text = text;
        }

        public override bool IsButtonValid()
        {
            var wardrobe = parent.chara?.Wardrobe;
            bool allowed = wardrobe != null && wardrobe.CanEdit(Character_Wardrobe.PoolPrefix + "probe");
            if (!allowed)
            {
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_notEditable");
                return false;
            }
            var prefab = parent.initScript_Equip.canvas_WardrobeEdit;
            if (prefab == null) { tooltip = "Assign the wardrobe editor canvas prefab."; return false; }
            if (!prefab.IsConfigured(out tooltip)) return false;
            tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addRandom_tooltip");
            return true;
        }

        public void OnClickButton()
        {
            if (!IsButtonValid()) return;
            string newKey = parent.chara.Wardrobe.NewPoolKey();
            var editor = scr_System_SceneManager.current.LoadCanvasIntoScene(parent, parent.initScript_Equip.canvas_WardrobeEdit)
                .GetComponent<scr_WardrobeEditor>();
            editor.InitializeWithArgument(parent.chara, newKey, () =>
            {
                parent.initScript_Equip.InitializeData(parent.chara, parent);
                parent.ValidateAll();
            });
        }
    }

    public class ButtonValidator_ToggleUseRandom : ButtonValidator, I_ButtonClickable
    {
        new scr_Menu_CharaDetail parent;
        scr_SelectableText text;
        string key;
        public ButtonValidator_ToggleUseRandom(scr_Menu_CharaDetail parent, scr_SelectableText text, string key) : base(parent)
        {
            this.parent = parent;
            this.text = text;
            this.key = key ?? "";
        }

        public override bool IsButtonValid()
        {
            var wardrobe = parent.chara?.Wardrobe;
            bool allowed = wardrobe?.CanEdit(key) == true;
            if (!allowed)
            {
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_notEditable");
                return false;
            }
            tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_useRandom_tooltip");
            return true;
        }

        public void OnClickButton()
        {
            if (!IsButtonValid()) return;
            var wardrobe = parent.chara.Wardrobe;
            wardrobe.SetUseRandom(key, !wardrobe.IsUseRandomToggled(key));
            parent.initScript_Equip.InitializeData(parent.chara, parent);
            parent.ValidateAll();
        }
    }
}
