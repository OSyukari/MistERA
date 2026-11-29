using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Picker canvas for 【添加衣装】: lists all wardrobe keys (MemberType / Activity) as scr_SelectableText buttons,
/// graying out keys that are already shown/assigned, with a toggle to hide already-set keys (default ON)
/// and a search input matching raw keys or localized display names.
/// Fixed scr_SelectableText option IDs on the prefab: 1 hide-existing toggle, 9999 cancel.
/// </summary>
public class scr_WardrobeAddKeyMenu : scr_Menu, IPointerClickHandler
{
    public const int HideExistingToggleID = 1;
    public const int CancelID = 9999;

    [Header("Canvas references")]
    public TMP_InputField searchInput;
    public RectTransform listContainer;

    struct KeyItem
    {
        public string key;
        public string displayName;
        public string buttonText;
        public bool isExisting;
        public bool canEdit;
    }

    Character_Trainable character;
    readonly List<KeyItem> allKeys = new List<KeyItem>();
    readonly List<scr_SelectableText> spawnedButtons = new List<scr_SelectableText>();
    System.Action<string> onSelectKey;
    bool hideExisting = true;
    string searchQuery = "";

    public bool IsConfigured(out string reason)
    {
        bool valid = m_Canvas != null && listContainer != null && searchInput != null;
        reason = valid ? "" : "Assign the add-outfit menu's canvas, search input, and list container.";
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
        foreach (var button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            if (button.optionID == -1) continue;
            if (buttonsByID.ContainsKey(button.optionID))
            {
                Debug.LogError("WardrobeAddKeyMenu canvas has duplicate optionID " + button.optionID, this);
                continue;
            }
            button.Initialize(this, new Button_MenuAction(this, button.optionID));
            if (button.optionID == HideExistingToggleID) button.isButtonToggle = true;
            buttonsByID.Add(button.optionID, button);
            validatorsByID.Add(button.optionID, button.Validator);
        }
        if (searchInput != null) searchInput.onValueChanged.AddListener(OnSearchChanged);
    }

    public void InitializeWithArgument(Character_Trainable c, HashSet<string> manuallyAddedKeys,
        System.Action<string> onSelectKey, scr_Menu.Action onExit)
    {
        onSelfExit = onExit;
        this.onSelectKey = onSelectKey;
        if (!initialized) Initialize();
        if (!IsConfigured(out var reason))
        {
            Debug.LogError(reason, this);
            Close();
            return;
        }
        character = c;
        if (character?.Wardrobe == null) { Close(); return; }

        hideExisting = true;
        searchQuery = "";
        if (searchInput != null) searchInput.SetTextWithoutNotify("");

        allKeys.Clear();
        RecreationUtility.RegisterWardrobeOpportunities(character);
        foreach (var entry in character.Wardrobe.GetEntries())
        {
            if (entry == null || string.IsNullOrEmpty(entry.key)) continue;
            if (entry.kind != OutfitKeyKind.Activity && entry.kind != OutfitKeyKind.MemberType) continue;
            if (OutfitUtility.IsHardcodedNonEditableKey(entry.key)) continue;

            bool isExisting = entry.HasOutfit
                || character.Wardrobe.RequiresOutfit(entry.key)
                || (manuallyAddedKeys != null && manuallyAddedKeys.Contains(entry.key));

            allKeys.Add(new KeyItem
            {
                key = entry.key,
                displayName = entry.DisplayName,
                buttonText = entry.DisplayName + FormatStatusSuffix(character, entry),
                isExisting = isExisting,
                canEdit = character.Wardrobe.CanEdit(entry.key)
            });
        }
        allKeys.Sort((a, b) => string.Compare(a.displayName, b.displayName, StringComparison.CurrentCultureIgnoreCase));

        Rebuild();
    }

    static string FormatStatusSuffix(Character_Trainable c, WardrobeEntry entry)
    {
        var wardrobe = c?.Wardrobe;
        if (wardrobe == null) return "";
        if (entry.HasOutfit && !wardrobe.UsesRandomOutfit(entry.key))
            return LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_suffix_assigned")
                .Replace("$outfit$", entry.outfit.DisplayName);

        var validRandom = wardrobe.GetValidRandomOutfits(entry.key);
        if (validRandom.Count > 0)
            return LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_suffix_random")
                .Replace("$count$", validRandom.Count.ToString());

        if (entry.HasOutfit)
            return LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_suffix_assigned")
                .Replace("$outfit$", entry.outfit.DisplayName);

        string fallbackKey = OutfitUtility.Key_Inventory;
        var defaultOutfit = wardrobe.GetOutfit(OutfitUtility.Key_Default);
        if (defaultOutfit != null && !defaultOutfit.IsEmpty)
            fallbackKey = OutfitUtility.Key_Default;
        return LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_suffix_fallback")
            .Replace("$fallback$", OutfitUtility.KeyDisplayName(fallbackKey));
    }

    void OnSearchChanged(string value)
    {
        searchQuery = value ?? "";
        Rebuild();
    }

    public override void ValidateAll()
    {
        if (buttonsByID.TryGetValue(HideExistingToggleID, out var toggleBtn))
            toggleBtn.Toggle(true, hideExisting);
        base.ValidateAll();
    }

    void Rebuild()
    {
        ClearSpawnedButtons();
        string query = searchQuery.Trim();
        bool hasQuery = !string.IsNullOrEmpty(query);

        for (int i = 0; i < allKeys.Count; i++)
        {
            var item = allKeys[i];
            if (hideExisting && item.isExisting) continue;
            if (hasQuery && !MatchesSearch(item, query)) continue;

            var rect = Instantiate(prefab_text_linkbutton);
            rect.SetParent(listContainer, false);
            var btn = rect.GetComponent<scr_SelectableText>();
            int id = AssertUniqueHash(btn.GetHashCode());
            btn.Initialize(this, new Button_SelectKey(this, item));
            btn.optionID = id;
            btn.SetText(item.buttonText);
            buttonsByID.Add(id, btn);
            validatorsByID.Add(id, btn.Validator);
            spawnedButtons.Add(btn);
        }

        ValidateAll();
    }

    static bool MatchesSearch(KeyItem item, string query)
    {
        if (!string.IsNullOrEmpty(item.key) && item.key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        if (!string.IsNullOrEmpty(item.displayName) && item.displayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        return false;
    }

    void ClearSpawnedButtons()
    {
        foreach (var btn in spawnedButtons)
        {
            if (btn == null) continue;
            int id = btn.optionID;
            buttonsByID.Remove(id);
            if (validatorsByID.TryGetValue(id, out var validator)) validator.Destroy();
            validatorsByID.Remove(id);
            btn.gameObject.SetActive(false);
            Destroy(btn.gameObject);
        }
        spawnedButtons.Clear();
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
            case CancelID:
                Close();
                return;
            case HideExistingToggleID:
                hideExisting = !hideExisting;
                Rebuild();
                return;
        }
    }

    void SelectKey(string key)
    {
        onSelectKey?.Invoke(key);
        Close();
    }

    void Close() => scr_System_SceneManager.current.UnloadLastCanvasFromScene(typeof(scr_WardrobeAddKeyMenu));

    public void OnPointerClick(PointerEventData eventData)
    {
        if ((eventData.button == PointerEventData.InputButton.Right && UtilityEX.isClickBelowDragThreshold(eventData))
            || (eventData.rawPointerPress != null && eventData.rawPointerPress.GetComponent<scr_Menu_CharaDetail>() != null))
            Close();
    }

    protected override void OnDestroy()
    {
        if (searchInput != null) searchInput.onValueChanged.RemoveListener(OnSearchChanged);
        base.OnDestroy();
    }

    class Button_MenuAction : ButtonValidator, I_ButtonClickable
    {
        readonly scr_WardrobeAddKeyMenu menu;
        readonly int id;
        public Button_MenuAction(scr_WardrobeAddKeyMenu menu, int id) : base(menu)
        {
            this.menu = menu;
            this.id = id;
        }
        public override bool IsButtonValid()
        {
            state = ButtonValidator_States.Valid;
            tooltip = "";
            return id == CancelID || id == HideExistingToggleID;
        }
        public void OnClickButton() => menu.HandleAction(id);
    }

    class Button_SelectKey : ButtonValidator, I_ButtonClickable
    {
        readonly scr_WardrobeAddKeyMenu menu;
        readonly KeyItem item;
        public Button_SelectKey(scr_WardrobeAddKeyMenu menu, KeyItem item) : base(menu)
        {
            this.menu = menu;
            this.item = item;
        }
        public override bool IsButtonValid()
        {
            if (item.isExisting)
            {
                state = ButtonValidator_States.Invalid;
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_alreadyExists");
                return false;
            }
            if (!item.canEdit)
            {
                state = ButtonValidator_States.Invalid;
                tooltip = LocalizeDictionary.QueryThenParse("ui_wardrobe_addKey_notEditable");
                return false;
            }
            state = ButtonValidator_States.Valid;
            tooltip = item.key;
            return true;
        }
        public void OnClickButton() => menu.SelectKey(item.key);
    }
}
