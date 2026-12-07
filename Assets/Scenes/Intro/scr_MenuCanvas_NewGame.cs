using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using System;

public class scr_MenuCanvas_NewGame : scr_Menu
{
    public scr_newgame_charaselect player;
    public scr_newgame_option campaign;

    public scr_newgame_charaselect prefab_characterselect;
    public scr_newgame_option prefab_option;

    [Header("Modular Options")]
    [Tooltip("Dedicated RectTransform (e.g. ScrollRect Content) where dynamic option & character rows are spawned.")]
    public RectTransform container_subOptions;

    [Header("Combination Overview Tooltip")]
    [Tooltip("Overview ScrollView root GameObject. Shown by default; hidden while hovering a character select row.")]
    public GameObject tooltip_overviewObject;

    [Tooltip("ScrollView Content RectTransform where individual prefab_text_link boxes are spawned in order.")]
    public RectTransform tooltip_overviewRect;

    [Header("Character Hover Preview Tab")]
    [Tooltip("Character tab root GameObject. Shown ONLY while hovering a character select row.")]
    public GameObject tooltip_characterTab;

    [Tooltip("Foreground character description text inside the character tab.")]
    public TextMeshProUGUI tooltip_characterText;

    [Tooltip("RenderTexture image RectTransform showing the character portrait. Hidden when not needed or when no character is selected.")]
    public RectTransform tooltip_characterPortraitRect;

    private scr_CharPortraitBox ActivePortraitPreviewBox => scr_Menu_Intro.current?.portraitPreviewBox;

    [Header("Premade Row Hover Rects (optional override; defaults to campaign.selfRect / player.selfRect)")]
    public RectTransform rect_campaign;
    public RectTransform rect_playerSelect;

    public RectTransform prefab_menuCanvas_CharaSelect;
    protected scr_Menu_CharaSelect charaSelect;

    public Character_Trainable c = null;
    private Character_Trainable companion = null;
    private scr_SelectableText playerName;
    private scr_HoverableText playerNameButton;

    CampaignSettings currentCampaign;
    CampaignSettings_ExtraOptions currentCampaign_option;

    // Modular nested sub-option runtime state
    private readonly Dictionary<string, CampaignSettings_ExtraOptions> selectedSubChoices = new Dictionary<string, CampaignSettings_ExtraOptions>();
    private readonly Dictionary<string, Character_Trainable> selectedCharactersBySlot = new Dictionary<string, Character_Trainable>();
    private readonly List<GameObject> spawnedSubOptionRows = new List<GameObject>();
    private readonly List<int> spawnedSubOptionButtonIDs = new List<int>();
    private readonly Dictionary<string, CampaignCharacterSlotConfig> activeCharacterSlots = new Dictionary<string, CampaignCharacterSlotConfig>();
    private class CharacterHoverTarget
    {
        public Func<Character_Trainable> GetCharacter;
        public Func<string> GetDescription;
    }

    private readonly Dictionary<RectTransform, Func<string>> trackedHoverRects = new Dictionary<RectTransform, Func<string>>();
    private readonly Dictionary<RectTransform, CharacterHoverTarget> trackedCharacterHoverRects = new Dictionary<RectTransform, CharacterHoverTarget>();
    private readonly Dictionary<string, RectTransform> hoverRectByKey = new Dictionary<string, RectTransform>();
    private readonly Dictionary<RectTransform, string> hoverKeyByRect = new Dictionary<RectTransform, string>();
    private readonly List<GameObject> spawnedTooltipBoxes = new List<GameObject>();
    private RectTransform currentHoveredRect = null;
    private string currentHoveredKey = null;
    private Character_Trainable lastDisplayedPortraitChara = null;
    private bool suppressHoverEvents = false;
    private const string HoverKey_CampaignOption = "__campaign_option__";

    public override void Initialize()
    {
        base.Initialize();
        InitializeWithArgument();
    }

    protected override void Awake()
    {
        base.Awake();
        button_alwaysValid = new ButtonValidator_AlwaysTrue(this);

        if (player != null && player.option != null)
        {
            playerName = player.option;
            playerNameButton = player.option.GetComponent<scr_HoverableText>();
        }

        BindPremadeHoverRects();
    }

    public void SetPlayerChar(string cs)
    {
        var chara = scr_System_Serializer.current.MasterList.Character_Bases.GetChara(cs);
        SetPlayerChar(chara);
    }

    public void SetPlayerChar(Character_Trainable chara)
    {
        if (chara == null)
        {
            this.c = null;
            if (playerName != null)
            {
                string placeholder = playerNameButton != null && !string.IsNullOrEmpty(playerNameButton.replaceText)
                    ? LocalizeDictionary.QueryThenParse(playerNameButton.replaceText)
                    : " - ";
                playerName.SetText(placeholder);
            }
        }
        else
        {
            this.c = chara;
            if (playerName != null) playerName.SetText(chara.FullName);
        }

        if (companion != null && !IsCompanionSlotActive())
        {
            SetCharacterForSlot("companion", null);
        }
        if (GetButton_ConfirmCampaignStart != null) GetButton_ConfirmCampaignStart.Reset();
        lastDisplayedPortraitChara = null;
        RefreshTooltipPanel();
        ValidateAll();
    }

    public void SetCharacterForSlot(string slotKey, Character_Trainable chara)
    {
        if (string.IsNullOrEmpty(slotKey)) return;

        if (chara == null)
        {
            selectedCharactersBySlot.Remove(slotKey);
            if (slotKey == "companion") companion = null;
        }
        else
        {
            selectedCharactersBySlot[slotKey] = chara;
            if (slotKey == "companion") companion = chara;
        }

        ApplyPresetLocksForSlot(slotKey, chara);
        lastDisplayedPortraitChara = null;
        RefreshSubOptionUI();
        if (GetButton_ConfirmCampaignStart != null) GetButton_ConfirmCampaignStart.Reset();
        ValidateAll();
    }

    public void SetComanionChar(Character_Trainable chara)
    {
        SetCharacterForSlot("companion", chara);
    }

    public void InitializeWithArgument()
    {
        if (!initialized) Initialize();

        // Bind premade campaign & player controls first so their optionIDs are registered
        if (campaign != null)
        {
            RegisterFixedButton(campaign.left, new ButtonValidator_selectCampaign(this, false));
            RegisterFixedButton(campaign.right, new ButtonValidator_selectCampaign(this, true));
            if (campaign.subRect != null) campaign.subRect.gameObject.SetActive(false);
        }
        if (player != null)
        {
            RegisterFixedButton(player.option, new ButtonValidator_selectPlayer(this));
            RegisterFixedButton(player.clearSelection, new ButtonValidator_clearPlayer(this));
            if (player.subRect != null) player.subRect.gameObject.SetActive(false);
        }

        foreach (scr_SelectableText button in GetComponentsInChildren<scr_SelectableText>(true))
        {
            if (button.optionID != -1 && buttonsByID.ContainsKey(button.optionID)) continue;

            switch (button.optionID)
            {
                case 101:   // campaign left
                    button.Initialize(this, new ButtonValidator_selectCampaign(this, false)); break;
                case 102:   // campaign right
                    button.Initialize(this, new ButtonValidator_selectCampaign(this, true)); break;
                case 111:   // c.option left
                    button.Initialize(this, new ButtonValidator_selectCampaignOption(this, false)); break;
                case 112:   // c.option right
                    button.Initialize(this, new ButtonValidator_selectCampaignOption(this, true)); break;
                case 200:   // select player
                    button.Initialize(this, new ButtonValidator_selectPlayer(this)); break;
                case 1000:  // confirm and start
                    button_confirmCampaignStart = new ButtonValidator_confirmCampaignStart(this, button.optionID);
                    button.Initialize(this, button_confirmCampaignStart);
                    break;
                case 9999:  // exit without saving
                    button.Initialize(this, button_alwaysValid); break;
                case -1:
                    break;
                default:
                    button.Initialize(this, button_alwaysValid); break;
            }

            if (button.optionID != -1 && !buttonsByID.ContainsKey(button.optionID))
            {
                buttonsByID.Add(button.optionID, button);
                validatorsByID.Add(button.optionID, button.Validator);
            }
        }

        this.SetCurrentCampaign(scr_System_Serializer.current.MasterList.CampaignSettings.GetByID("campaign_starfarers"));
        this.SetPlayerChar(c = null);
        ValidateAll();
    }

    private void RegisterFixedButton(scr_SelectableText btn, ButtonValidator validator)
    {
        if (btn == null) return;
        if (btn.optionID == -1 || buttonsByID.ContainsKey(btn.optionID))
        {
            int id = AssertUniqueHash(btn.GetHashCode());
            if (id == -1) id = AssertUniqueHash(id + 2);
            btn.optionID = id;
        }
        btn.Initialize(this, validator);
        buttonsByID.Add(btn.optionID, btn);
        validatorsByID.Add(btn.optionID, btn.Validator);
    }

    private void RegisterSpawnedButton(scr_SelectableText btn, ButtonValidator validator)
    {
        if (btn == null) return;
        int id = AssertUniqueHash(btn.GetHashCode());
        if (id == -1) id = AssertUniqueHash(id + 2);
        btn.optionID = id;
        btn.Initialize(this, validator);
        buttonsByID.Add(btn.optionID, btn);
        validatorsByID.Add(btn.optionID, btn.Validator);
        spawnedSubOptionButtonIDs.Add(btn.optionID);
        btn.Validate();
    }

    public override void Notify(int optionID)
    {
        if (GetButton_ConfirmCampaignStart != null) GetButton_ConfirmCampaignStart.Reset();

        if (!validatorsByID.TryGetValue(optionID, out ButtonValidator validator)) return;

        try
        {
            I_ButtonClickable button = validator as I_ButtonClickable;
            if (button != null)
            {
                button.OnClickButton();
            }
            else
            {
                switch (optionID)
                {
                    case 9999:
                        scr_System_SceneManager.current.UnloadLastCanvasFromScene();
                        break;
                    case 1000:
                        if (currentCampaign.ID == "campaign_chalicedivers")
                        {
                            companion = null;
                            selectedCharactersBySlot.Remove("companion");
                        }
                        var selection = BuildStartSelection();
                        scr_System_CampaignManager.current.StartNewGame(selection, c, companion);
                        break;
                    default:
                        break;
                }
            }

            ValidateAll();
        }
        finally
        {
            UnlockHoverEvents();
        }
    }

    // ── Hover Tooltip Relay ──────────────────────────────────────────────────────────────────────────────────────

    private class NewGameRowHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private scr_MenuCanvas_NewGame owner;
        private RectTransform rect;

        public void Bind(scr_MenuCanvas_NewGame owner, RectTransform rect)
        {
            this.owner = owner;
            this.rect = rect;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            owner?.OnHoverRowEnter(rect);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            owner?.OnHoverRowExit(rect);
        }
    }

    private void RegisterHoverRect(RectTransform rect, Func<string> tooltipProvider, string hoverKey = null)
    {
        if (rect == null) return;
        trackedHoverRects[rect] = tooltipProvider;
        if (!string.IsNullOrEmpty(hoverKey))
        {
            hoverRectByKey[hoverKey] = rect;
            hoverKeyByRect[rect] = hoverKey;
        }

        // Ensure the whole horizontal rect catches pointer enter/exit without blocking ScrollRect wheel events
        if (rect.GetComponent<Graphic>() == null)
        {
            var img = rect.gameObject.AddComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0f);
            img.raycastTarget = true;
        }

        var relay = rect.GetComponent<NewGameRowHoverRelay>();
        if (relay == null) relay = rect.gameObject.AddComponent<NewGameRowHoverRelay>();
        relay.Bind(this, rect);
    }

    private void RegisterCharacterHoverRect(RectTransform rect, Func<Character_Trainable> characterProvider, Func<string> tooltipProvider, string hoverKey = null)
    {
        if (rect == null) return;
        RegisterHoverRect(rect, tooltipProvider, hoverKey);
        trackedCharacterHoverRects[rect] = new CharacterHoverTarget
        {
            GetCharacter = characterProvider,
            GetDescription = tooltipProvider
        };
    }

    private void UnregisterHoverRect(RectTransform rect, bool refreshTooltip = true)
    {
        if (rect == null) return;
        trackedHoverRects.Remove(rect);
        trackedCharacterHoverRects.Remove(rect);
        if (hoverKeyByRect.TryGetValue(rect, out var key))
        {
            hoverKeyByRect.Remove(rect);
            if (hoverRectByKey.TryGetValue(key, out var mapped) && mapped == rect) hoverRectByKey.Remove(key);
        }
        if (currentHoveredRect == rect)
        {
            currentHoveredRect = null;
            currentHoveredKey = null;
            if (refreshTooltip) RefreshTooltipPanel();
        }
    }

    private void BindPremadeHoverRects()
    {
        RectTransform campRect = rect_campaign != null ? rect_campaign : (campaign != null ? campaign.selfRect : null);
        RectTransform playerRect = rect_playerSelect != null ? rect_playerSelect : (player != null ? player.selfRect : null);

        RegisterHoverRect(campRect, GetCampaignHoverTooltip);
        RegisterCharacterHoverRect(playerRect, () => c, () => GetCharacterHoverTooltip(c, "Select Player Character"));
    }

    public void LockHoverEvents()
    {
        suppressHoverEvents = true;
    }

    public void UnlockHoverEvents()
    {
        suppressHoverEvents = false;
    }

    public void DrawTooltipForCampaign()
    {
        currentHoveredRect = rect_campaign != null ? rect_campaign : (campaign != null ? campaign.selfRect : null);
        currentHoveredKey = null;
        RebuildOverviewTooltip();
        ShowOverviewTooltip();
    }

    public void DrawTooltipForCampaignOption()
    {
        currentHoveredKey = HoverKey_CampaignOption;
        hoverRectByKey.TryGetValue(HoverKey_CampaignOption, out currentHoveredRect);
        RebuildOverviewTooltip();
        ShowOverviewTooltip();
    }

    public void DrawTooltipForSubOption(CampaignOptionGroup group)
    {
        if (group == null) return;
        currentHoveredKey = group.ID;
        hoverRectByKey.TryGetValue(group.ID, out currentHoveredRect);
        RebuildOverviewTooltip();
        ShowOverviewTooltip();
    }

    private void OnHoverRowEnter(RectTransform rect)
    {
        if (suppressHoverEvents) return;
        currentHoveredRect = rect;
        hoverKeyByRect.TryGetValue(rect, out currentHoveredKey);
        RefreshTooltipPanel();
    }

    private void OnHoverRowExit(RectTransform rect)
    {
        if (suppressHoverEvents) return;
        if (currentHoveredRect == rect)
        {
            currentHoveredRect = null;
            currentHoveredKey = null;
            RefreshTooltipPanel();
        }
    }

    private void ClearOverviewTooltipBoxes()
    {
        foreach (var go in spawnedTooltipBoxes)
        {
            if (go != null)
            {
                go.SetActive(false);
                Destroy(go);
            }
        }
        spawnedTooltipBoxes.Clear();
    }

    private void RebuildOverviewTooltip()
    {
        ClearOverviewTooltipBoxes();

        var sections = new List<string>();
        string campTip = GetCampaignHoverTooltip();
        if (!string.IsNullOrEmpty(campTip)) sections.Add(campTip);

        if (currentCampaign_option != null)
        {
            string optTip = GetCampaignOptionHoverTooltip();
            if (!string.IsNullOrEmpty(optTip)) sections.Add(optTip);
        }

        var activeGroups = new List<CampaignOptionGroup>();
        CollectActiveCampaignSubGroups(activeGroups, new HashSet<string>());
        foreach (var group in activeGroups)
        {
            if (group == null || group.type == "character") continue;
            string subTip = GetSubOptionHoverTooltip(group);
            if (!string.IsNullOrEmpty(subTip)) sections.Add(subTip);
        }

        if (tooltip_overviewRect != null && prefab_text_link != null)
        {
            for (int i = 0; i < sections.Count; i++)
            {
                RectTransform boxRect = Instantiate(prefab_text_link, tooltip_overviewRect);
                boxRect.gameObject.SetActive(true);
                boxRect.name = $"TooltipSection_{i}";
                var hoverText = boxRect.GetComponent<scr_HoverableText>();
                if (hoverText != null)
                {
                    hoverText.SetText(sections[i]);
                }
                else
                {
                    var tmp = boxRect.GetComponent<TextMeshProUGUI>();
                    if (tmp != null) tmp.text = sections[i];
                }
                spawnedTooltipBoxes.Add(boxRect.gameObject);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(tooltip_overviewRect);
        }
    }

    private void ShowOverviewTooltip()
    {
        if (tooltip_characterTab != null) tooltip_characterTab.SetActive(false);
        else
        {
            if (tooltip_characterText != null) tooltip_characterText.gameObject.SetActive(false);
        }
        if (tooltip_characterPortraitRect != null) tooltip_characterPortraitRect.gameObject.SetActive(false);
        lastDisplayedPortraitChara = null;

        if (tooltip_overviewObject != null) tooltip_overviewObject.SetActive(true);
        if (tooltip_overviewRect != null && prefab_text_link != null && spawnedTooltipBoxes.Count == 0)
        {
            RebuildOverviewTooltip();
        }
    }

    private void ShowCharacterTooltip(CharacterHoverTarget target)
    {
        if (tooltip_overviewObject != null) tooltip_overviewObject.SetActive(false);

        if (tooltip_characterTab != null) tooltip_characterTab.SetActive(true);
        else
        {
            if (tooltip_characterText != null) tooltip_characterText.gameObject.SetActive(true);
        }

        string desc = target.GetDescription != null ? target.GetDescription() : "";
        if (tooltip_characterText != null) tooltip_characterText.text = desc ?? "";

        var box = ActivePortraitPreviewBox;
        Character_Trainable chara = target.GetCharacter != null ? target.GetCharacter() : null;
        if (box != null && chara != null && chara.PortraitManager != null)
        {
            if (tooltip_characterPortraitRect != null) tooltip_characterPortraitRect.gameObject.SetActive(true);
            if (lastDisplayedPortraitChara != chara)
            {
                chara.PortraitManager.RebuildInternal(chara);
                box.currentHandler = null;
                box.currentPortrait = "";
                box.InitializeWithArgument(chara);
                lastDisplayedPortraitChara = chara;
            }
        }
        else
        {
            if (tooltip_characterPortraitRect != null) tooltip_characterPortraitRect.gameObject.SetActive(false);
            lastDisplayedPortraitChara = null;
        }
    }

    private void RefreshTooltipPanel()
    {
        if (currentHoveredRect != null && trackedCharacterHoverRects.TryGetValue(currentHoveredRect, out var charTarget))
        {
            ShowCharacterTooltip(charTarget);
            return;
        }

        ShowOverviewTooltip();
    }

    private string GetCampaignHoverTooltip()
    {
        if (currentCampaign == null) return "";
        return $"<b>{currentCampaign.DisplayName}</b>\n{currentCampaign.Tooltip}";
    }

    private string GetCampaignOptionHoverTooltip()
    {
        if (currentCampaign_option == null) return GetCampaignHoverTooltip();
        return $"<b>{currentCampaign_option.DisplayName}</b>\n{currentCampaign_option.Tooltip}";
    }

    private string GetSubOptionHoverTooltip(CampaignOptionGroup group)
    {
        if (group == null) return "";
        selectedSubChoices.TryGetValue(group.ID, out var chosen);
        string title = !string.IsNullOrEmpty(group.DisplayName) ? group.DisplayName : group.ID;
        string val = chosen != null ? chosen.DisplayName : "-";
        string body = "";
        string groupTip = group.Tooltip;
        if (!string.IsNullOrEmpty(groupTip) && groupTip != group.ID + "_tooltip") body += groupTip + "\n";
        if (chosen != null)
        {
            string choiceTip = chosen.Tooltip;
            if (!string.IsNullOrEmpty(choiceTip) && choiceTip != chosen.ID + "_tooltip") body += choiceTip;
        }
        if (IsSubOptionGroupLocked(group))
        {
            body += (string.IsNullOrEmpty(body) ? "" : "\n") + "(Locked by selected preset character)";
        }
        return $"<b>{title}: {val}</b>" + (string.IsNullOrEmpty(body) ? "" : "\n" + body);
    }

    private string GetCharacterSlotHoverTooltip(CampaignOptionGroup group, CampaignCharacterSlotConfig cfg)
    {
        if (cfg == null) return "";
        selectedCharactersBySlot.TryGetValue(cfg.slotKey, out var chara);
        if (chara != null) return GetCharacterHoverTooltip(chara, group != null ? group.DisplayName : cfg.slotKey);

        string title = group != null && !string.IsNullOrEmpty(group.DisplayName) && group.DisplayName != group.ID
            ? group.DisplayName
            : "Companion";
        string req = cfg.required ? "Required" : "Optional";
        string gender = !string.IsNullOrEmpty(cfg.requireAppearance) ? $", {cfg.requireAppearance} only" : "";
        return $"<b>{title} ({req}{gender})</b>\nClick to select a character.";
    }

    private static Humanoid_GenderAppearance GetCharaAppearance(Character_Trainable chara)
    {
        if (chara == null) return Humanoid_GenderAppearance.Male;
        return chara.Template != null ? chara.Template.Appearance : chara.Appearance;
    }

    private string GetCharacterHoverTooltip(Character_Trainable chara, string emptyPrompt)
    {
        if (chara == null) return emptyPrompt;
        string header = $"<b>{chara.FullName}</b>";
        var lines = new List<string>();
        lines.Add($"Appearance: {GetCharaAppearance(chara)}");
        if (chara.Race != null && !string.IsNullOrEmpty(chara.Race.DisplayName)) lines.Add($"Race: {chara.Race.DisplayName}");
        var tpl = chara.Template;
        if (tpl != null)
        {
            lines.Add($"STR {tpl.stat_STR} | CON {tpl.stat_CON} | PSY {tpl.stat_PSY} | WIL {tpl.stat_WIL}");
            if (tpl.Height > 0 || tpl.Weight > 0) lines.Add($"Height: {tpl.Height}cm | Weight: {tpl.Weight}kg");
            if (!string.IsNullOrEmpty(tpl.characterComment))
            {
                string comment = LocalizeDictionary.QueryThenParse(tpl.characterComment);
                if (!string.IsNullOrEmpty(comment)) lines.Add("\n" + comment);
            }
        }
        return header + "\n" + string.Join("\n", lines);
    }

    // ── Campaign & Dynamic Sub-Option Tree ───────────────────────────────────────────────────────────────────────

    protected void SetCurrentCampaign(CampaignSettings camp)
    {
        if (camp == null) return;
        var prev = currentCampaign;
        currentCampaign = camp;
        if (campaign != null && campaign.description != null)
        {
            campaign.description.SetText(camp.DisplayName);
        }

        if (currentCampaign.extraOptions != null && currentCampaign.extraOptions.Count > 0 && currentCampaign.extraOptions[0].ID != "")
        {
            SetCurrentCampaignOption(currentCampaign.extraOptions[0], focusOptionTooltip: false);
        }
        else
        {
            this.currentCampaign_option = null;
            selectedSubChoices.Clear();
            selectedCharactersBySlot.Clear();
            companion = null;
            RefreshSubOptionUI();

            if (prev != null && prev.forbidPCSelect != currentCampaign.forbidPCSelect) SetPlayerChar(currentCampaign.forbidPCSelect);
        }
    }

    protected void SetCurrentCampaignOption(CampaignSettings_ExtraOptions ex, bool focusOptionTooltip = true)
    {
        var prev = currentCampaign_option;
        this.currentCampaign_option = ex;

        selectedSubChoices.Clear();
        selectedCharactersBySlot.Clear();
        companion = null;

        RefreshSubOptionUI(focusOptionTooltip ? HoverKey_CampaignOption : null);

        if (prev != null && currentCampaign_option != null && prev.forbidPCSelect != currentCampaign_option.forbidPCSelect)
        {
            SetPlayerChar(currentCampaign_option.forbidPCSelect);
        }
    }

    private void ClearSpawnedSubOptionRows()
    {
        foreach (int id in spawnedSubOptionButtonIDs)
        {
            buttonsByID.Remove(id);
            validatorsByID.Remove(id);
        }
        spawnedSubOptionButtonIDs.Clear();

        foreach (var go in spawnedSubOptionRows)
        {
            if (go != null)
            {
                foreach (var rt in go.GetComponentsInChildren<RectTransform>(true))
                {
                    UnregisterHoverRect(rt, refreshTooltip: false);
                }
                go.SetActive(false);
                Destroy(go);
            }
        }
        spawnedSubOptionRows.Clear();
    }

    private void CollectActiveSubGroupsFromList(List<CampaignOptionGroup> groups, List<CampaignOptionGroup> result, HashSet<string> visited)
    {
        if (groups == null) return;
        foreach (var group in groups)
        {
            if (group == null || string.IsNullOrEmpty(group.ID) || !visited.Add(group.ID)) continue;
            result.Add(group);

            if (group.type == "choice" && group.choices != null && group.choices.Count > 0)
            {
                if (!selectedSubChoices.TryGetValue(group.ID, out var chosen) || !group.choices.Contains(chosen))
                {
                    chosen = group.choices[0];
                    selectedSubChoices[group.ID] = chosen;
                }
                CollectActiveSubGroups(chosen, result, visited);
            }
        }
    }

    private void CollectActiveSubGroups(CampaignSettings_ExtraOptions option, List<CampaignOptionGroup> result, HashSet<string> visited)
    {
        if (option == null || option.subOptions == null) return;
        CollectActiveSubGroupsFromList(option.subOptions, result, visited);
    }

    private void CollectActiveCampaignSubGroups(List<CampaignOptionGroup> result, HashSet<string> visited)
    {
        CollectActiveSubGroups(currentCampaign_option, result, visited);
        if (currentCampaign != null && currentCampaign.subOptions != null)
        {
            CollectActiveSubGroupsFromList(currentCampaign.subOptions, result, visited);
        }
    }

    private CampaignCharacterPreset FindMatchingPreset(CampaignCharacterSlotConfig slotCfg, Character_Trainable chara)
    {
        if (slotCfg == null || slotCfg.presets == null || chara == null) return null;
        foreach (var p in slotCfg.presets)
        {
            if (p != null && (p.baseID == chara.BaseID || (!string.IsNullOrEmpty(chara.baseTemplateID) && p.baseID == chara.baseTemplateID)))
                return p;
        }
        return null;
    }

    private void ApplyPresetLocksForSlot(string slotKey, Character_Trainable chara)
    {
        if (string.IsNullOrEmpty(slotKey) || chara == null) return;
        if (!activeCharacterSlots.TryGetValue(slotKey, out var slotCfg)) return;
        var preset = FindMatchingPreset(slotCfg, chara);
        if (preset == null || preset.fixedSubOptions == null) return;

        var activeGroups = new List<CampaignOptionGroup>();
        CollectActiveCampaignSubGroups(activeGroups, new HashSet<string>());
        foreach (var g in activeGroups)
        {
            if (g.type == "choice" && preset.fixedSubOptions.TryGetValue(g.ID, out string forcedChoiceID))
            {
                var found = g.choices.Find(x => x.ID == forcedChoiceID);
                if (found != null) selectedSubChoices[g.ID] = found;
            }
        }
    }

    private bool IsSubOptionGroupLocked(CampaignOptionGroup group)
    {
        if (group == null || string.IsNullOrEmpty(group.lockedByCharacterSlotKey)) return false;
        if (!activeCharacterSlots.TryGetValue(group.lockedByCharacterSlotKey, out var slotCfg)) return false;
        if (!selectedCharactersBySlot.TryGetValue(group.lockedByCharacterSlotKey, out var chara) || chara == null) return false;
        var preset = FindMatchingPreset(slotCfg, chara);
        return preset != null && preset.fixedSubOptions != null && preset.fixedSubOptions.ContainsKey(group.ID);
    }

    public bool IsCompanionSlotActive()
    {
        return activeCharacterSlots.ContainsKey("companion");
    }

    public CampaignCharacterSlotConfig GetCompanionSlotConfig()
    {
        activeCharacterSlots.TryGetValue("companion", out var cfg);
        return cfg;
    }

    protected void RefreshSubOptionUI(string focusHoverKey = null)
    {
        string restoreKey = !string.IsNullOrEmpty(focusHoverKey) ? focusHoverKey : currentHoveredKey;
        ClearSpawnedSubOptionRows();
        activeCharacterSlots.Clear();

        var activeGroups = new List<CampaignOptionGroup>();
        CollectActiveCampaignSubGroups(activeGroups, new HashSet<string>());

        foreach (var g in activeGroups)
        {
            if (g.type == "character" && g.characterSlot != null)
            {
                activeCharacterSlots[g.characterSlot.slotKey] = g.characterSlot;
            }
        }

        // Prune characters for slots that are no longer active or no longer satisfy gender constraints
        var staleSlots = new List<string>();
        foreach (var kv in selectedCharactersBySlot)
        {
            if (!activeCharacterSlots.TryGetValue(kv.Key, out var slotCfg))
            {
                staleSlots.Add(kv.Key);
            }
            else if (kv.Value != null && !string.IsNullOrEmpty(slotCfg.requireAppearance)
                && !string.Equals(GetCharaAppearance(kv.Value).ToString(), slotCfg.requireAppearance, StringComparison.OrdinalIgnoreCase))
            {
                staleSlots.Add(kv.Key);
            }
        }
        foreach (string key in staleSlots)
        {
            selectedCharactersBySlot.Remove(key);
            if (key == "companion") companion = null;
        }
        foreach (var kv in selectedCharactersBySlot)
        {
            if (kv.Value != null) ApplyPresetLocksForSlot(kv.Key, kv.Value);
        }

        // Spawn root campaign option + nested sub-options:
        // If a row's subRect is null (e.g. campaign/player have null subRect), spawn into container_subOptions.
        RectTransform rootHost = (campaign != null && campaign.subRect != null) ? campaign.subRect : container_subOptions;
        if (rootHost != null)
        {
            var spawnedVisited = new HashSet<string>();
            if (currentCampaign_option != null)
            {
                RectTransform childHost = container_subOptions != null ? container_subOptions : rootHost;

                if (prefab_option != null)
                {
                    var rootRow = Instantiate(prefab_option, rootHost);
                    rootRow.gameObject.SetActive(true);
                    rootRow.name = $"OptionRoot_{currentCampaign_option.ID}";
                    spawnedSubOptionRows.Add(rootRow.gameObject);

                    if (rootRow.title != null) rootRow.title.SetText(LocalizeDictionary.QueryThenParse("ui_newgame_starting_option"));
                    if (rootRow.description != null) rootRow.description.SetText(currentCampaign_option.DisplayName);

                    RegisterSpawnedButton(rootRow.left, new ButtonValidator_selectCampaignOption(this, false));
                    RegisterSpawnedButton(rootRow.right, new ButtonValidator_selectCampaignOption(this, true));
                    RegisterHoverRect(rootRow.selfRect != null ? rootRow.selfRect : rootRow.GetComponent<RectTransform>(), GetCampaignOptionHoverTooltip, HoverKey_CampaignOption);

                    bool hasChildren = currentCampaign_option.subOptions != null && currentCampaign_option.subOptions.Count > 0;
                    if (rootRow.subRect != null)
                    {
                        rootRow.subRect.gameObject.SetActive(hasChildren);
                        if (hasChildren) childHost = rootRow.subRect;
                    }
                }

                SpawnSubOptionsRecursive(currentCampaign_option.subOptions, childHost, spawnedVisited, rootHost);
            }

            if (currentCampaign != null && currentCampaign.subOptions != null && currentCampaign.subOptions.Count > 0)
            {
                SpawnSubOptionsRecursive(currentCampaign.subOptions, rootHost, spawnedVisited, rootHost);
            }

            if (container_subOptions != null) LayoutRebuilder.ForceRebuildLayoutImmediate(container_subOptions);
        }

        if (!string.IsNullOrEmpty(restoreKey) && hoverRectByKey.TryGetValue(restoreKey, out var restoredRect))
        {
            currentHoveredRect = restoredRect;
            currentHoveredKey = restoreKey;
        }

        RebuildOverviewTooltip();
        RefreshTooltipPanel();
    }

    private void SpawnSubOptionsRecursive(List<CampaignOptionGroup> groups, RectTransform parentContainer, HashSet<string> visited, RectTransform topLevelHost = null)
    {
        if (groups == null || parentContainer == null) return;

        foreach (var group in groups)
        {
            if (group == null || string.IsNullOrEmpty(group.ID) || !visited.Add(group.ID)) continue;

            if (group.type == "choice" && group.choices != null && group.choices.Count > 0 && prefab_option != null)
            {
                if (!selectedSubChoices.TryGetValue(group.ID, out var chosen) || !group.choices.Contains(chosen))
                {
                    chosen = group.choices[0];
                    selectedSubChoices[group.ID] = chosen;
                }

                var optRow = Instantiate(prefab_option, parentContainer);
                optRow.gameObject.SetActive(true);
                optRow.name = $"SubOption_{group.ID}";
                // Top-level rows go into spawnedSubOptionRows; nested rows under subRect are destroyed with their parent
                if (parentContainer == container_subOptions || parentContainer == topLevelHost) spawnedSubOptionRows.Add(optRow.gameObject);

                string titleText = !string.IsNullOrEmpty(group.DisplayName) ? group.DisplayName : group.ID;
                if (optRow.title != null) optRow.title.SetText(titleText);
                if (optRow.description != null) optRow.description.SetText(chosen.DisplayName);

                RegisterSpawnedButton(optRow.left, new ButtonValidator_selectSubOption(this, group, false));
                RegisterSpawnedButton(optRow.right, new ButtonValidator_selectSubOption(this, group, true));

                var capturedGroup = group;
                RegisterHoverRect(optRow.selfRect != null ? optRow.selfRect : optRow.GetComponent<RectTransform>(), () => GetSubOptionHoverTooltip(capturedGroup), group.ID);

                bool hasChildren = chosen.subOptions != null && chosen.subOptions.Count > 0;
                if (optRow.subRect != null)
                {
                    optRow.subRect.gameObject.SetActive(hasChildren);
                    if (hasChildren)
                    {
                        SpawnSubOptionsRecursive(chosen.subOptions, optRow.subRect, visited, topLevelHost);
                    }
                }
                else if (hasChildren)
                {
                    RectTransform fallbackHost = container_subOptions != null ? container_subOptions : parentContainer;
                    SpawnSubOptionsRecursive(chosen.subOptions, fallbackHost, visited, topLevelHost);
                }
            }
            else if (group.type == "character" && group.characterSlot != null && prefab_characterselect != null)
            {
                var cfg = group.characterSlot;
                var charRow = Instantiate(prefab_characterselect, parentContainer);
                charRow.gameObject.SetActive(true);
                charRow.name = $"SubChar_{group.ID}";
                if (parentContainer == container_subOptions || parentContainer == topLevelHost) spawnedSubOptionRows.Add(charRow.gameObject);

                string titleText = !string.IsNullOrEmpty(group.DisplayName) && group.DisplayName != group.ID
                    ? group.DisplayName
                    : LocalizeDictionary.QueryThenParse("ui_newgame_companion");
                if (charRow.title != null) charRow.title.SetText(titleText);

                selectedCharactersBySlot.TryGetValue(cfg.slotKey, out var chosenChar);
                if (charRow.option != null)
                {
                    string display = chosenChar != null ? chosenChar.FullName : " - ";
                    RegisterSpawnedButton(charRow.option, new ButtonValidator_selectCharacterSlot(this, cfg));
                    charRow.option.SetText(display);
                    charRow.option.Validate();
                }
                if (charRow.clearSelection != null)
                {
                    RegisterSpawnedButton(charRow.clearSelection, new ButtonValidator_clearCharacterSlot(this, cfg));
                }

                if (charRow.subRect != null) charRow.subRect.gameObject.SetActive(false);

                var capturedGroup = group;
                var capturedCfg = cfg;
                RegisterCharacterHoverRect(
                    charRow.selfRect != null ? charRow.selfRect : charRow.GetComponent<RectTransform>(),
                    () =>
                    {
                        selectedCharactersBySlot.TryGetValue(capturedCfg.slotKey, out var ch);
                        return ch;
                    },
                    () => GetCharacterSlotHoverTooltip(capturedGroup, capturedCfg),
                    group.ID);
            }
        }
    }

    public void SelectSubOptionChoice(CampaignOptionGroup group, CampaignSettings_ExtraOptions choice)
    {
        if (group == null || choice == null) return;
        selectedSubChoices[group.ID] = choice;
        RefreshSubOptionUI(group.ID);
        if (GetButton_ConfirmCampaignStart != null) GetButton_ConfirmCampaignStart.Reset();
        ValidateAll();
    }

    public CampaignStartSelection BuildStartSelection()
    {
        var sel = new CampaignStartSelection
        {
            campaign = currentCampaign,
            rootOption = currentCampaign_option
        };
        if (currentCampaign_option != null) sel.selectedOptions.Add(currentCampaign_option);

        var activeGroups = new List<CampaignOptionGroup>();
        CollectActiveCampaignSubGroups(activeGroups, new HashSet<string>());
        foreach (var g in activeGroups)
        {
            if (g.type == "choice" && selectedSubChoices.TryGetValue(g.ID, out var chosen) && chosen != null)
            {
                sel.selectedOptions.Add(chosen);
                sel.selectedChoiceIDs[g.ID] = chosen.ID;
            }
        }
        foreach (var kv in selectedCharactersBySlot)
        {
            if (kv.Value != null) sel.selectedCharacters[kv.Key] = kv.Value;
        }
        if (companion != null && !sel.selectedCharacters.ContainsKey("companion"))
        {
            sel.selectedCharacters["companion"] = companion;
        }
        return sel;
    }

    private bool IsRaceAndTemplateRestrictionLifted()
    {
        var sel = BuildStartSelection();
        if (sel == null || sel.selectedOptions == null) return false;
        foreach (var opt in sel.selectedOptions)
        {
            if (opt != null && opt.liftRaceAndTemplateRestrictions) return true;
        }
        return false;
    }

    private bool MatchesPlayerRaceRestriction(Character_Trainable chara)
    {
        if (chara == null || currentCampaign == null) return true;
        if (IsRaceAndTemplateRestrictionLifted()) return true;

        if (!string.IsNullOrEmpty(currentCampaign.requirePlayerRaceID))
        {
            if (chara.Race == null || chara.Race.ID != currentCampaign.requirePlayerRaceID) return false;
        }
        if (!scr_Menu_CharaSelect.MatchesRaceTemplateRequirement(chara, currentCampaign.requireRaceTemplate))
        {
            return false;
        }
        return true;
    }

    private HashSet<string> BuildExcludedBaseIDs(string excludeSlotKey = null, bool excludePlayer = true)
    {
        var excluded = new HashSet<string>();
        if (excludePlayer && c != null)
        {
            if (!string.IsNullOrEmpty(c.BaseID)) excluded.Add(c.BaseID);
            if (!string.IsNullOrEmpty(c.baseTemplateID)) excluded.Add(c.baseTemplateID);
        }
        foreach (var kv in selectedCharactersBySlot)
        {
            if (kv.Key == excludeSlotKey || kv.Value == null) continue;
            if (!string.IsNullOrEmpty(kv.Value.BaseID)) excluded.Add(kv.Value.BaseID);
            if (!string.IsNullOrEmpty(kv.Value.baseTemplateID)) excluded.Add(kv.Value.baseTemplateID);
        }
        return excluded;
    }

    public void OpenCharaSelect(Action<Character_Trainable> a, string filterByOrigin = "", scr_Menu_CharaSelect.CharaSelectFilter filter = null)
    {
        charaSelect = scr_System_SceneManager.current.LoadCanvasIntoScene(prefab_menuCanvas_CharaSelect, this.GetComponent<RectTransform>()).GetComponent<scr_Menu_CharaSelect>();
        charaSelect.InitializeWithArguments(this, a, filterByOrigin, filter);
    }

    // ── Button Validators ────────────────────────────────────────────────────────────────────────────────────────

    class ButtonValidator_selectCampaign : ButtonValidator, I_ButtonClickable
    {
        protected new scr_MenuCanvas_NewGame parent;
        bool right = true;
        public ButtonValidator_selectCampaign(scr_Menu parent, bool right = true) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
            this.right = right;
        }

        public override bool IsButtonValid()
        {
            if (parent.currentCampaign == null) return false;
            if (right) return scr_System_Serializer.current.MasterList.CampaignSettings.GetItemAfter(parent.currentCampaign) != parent.currentCampaign;
            else return scr_System_Serializer.current.MasterList.CampaignSettings.GetItemBefore(parent.currentCampaign) != parent.currentCampaign;
        }

        public void OnClickButton()
        {
            parent.LockHoverEvents();
            if (right)
                parent.SetCurrentCampaign(scr_System_Serializer.current.MasterList.CampaignSettings.GetItemAfter(parent.currentCampaign));
            else
                parent.SetCurrentCampaign(scr_System_Serializer.current.MasterList.CampaignSettings.GetItemBefore(parent.currentCampaign));
            parent.DrawTooltipForCampaign();
        }
    }

    class ButtonValidator_selectCampaignOption : ButtonValidator, I_ButtonClickable
    {
        protected new scr_MenuCanvas_NewGame parent;
        bool right = true;
        public ButtonValidator_selectCampaignOption(scr_Menu parent, bool right = true) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
            this.right = right;
        }

        public override bool IsButtonValid()
        {
            if (parent.currentCampaign_option == null || parent.currentCampaign == null) return false;
            if (right) return parent.currentCampaign.GetNextOption(parent.currentCampaign_option) != parent.currentCampaign_option;
            else return parent.currentCampaign.GetPreviousOption(parent.currentCampaign_option) != parent.currentCampaign_option;
        }

        public void OnClickButton()
        {
            parent.LockHoverEvents();
            if (right)
                parent.SetCurrentCampaignOption(parent.currentCampaign.GetNextOption(parent.currentCampaign_option));
            else
                parent.SetCurrentCampaignOption(parent.currentCampaign.GetPreviousOption(parent.currentCampaign_option));
            parent.DrawTooltipForCampaignOption();
        }
    }

    class ButtonValidator_selectPlayer : ButtonValidator, I_ButtonClickable
    {
        protected new scr_MenuCanvas_NewGame parent;
        public ButtonValidator_selectPlayer(scr_Menu parent) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
        }

        public override bool IsButtonValid()
        {
            if (!string.IsNullOrEmpty(parent.currentCampaign?.forbidPCSelect)
                || !string.IsNullOrEmpty(parent.currentCampaign_option?.forbidPCSelect))
            {
                tooltip = "character choice restricted by campaign";
                return false;
            }
            return true;
        }

        public void OnClickButton()
        {
            bool lifted = parent.IsRaceAndTemplateRestrictionLifted();
            var filter = new scr_Menu_CharaSelect.CharaSelectFilter
            {
                filterByOrigin = parent.currentCampaign != null ? parent.currentCampaign.requireOriginID : "",
                requireRaceID = (!lifted && parent.currentCampaign != null) ? parent.currentCampaign.requirePlayerRaceID : "",
                requireRaceTemplate = (!lifted && parent.currentCampaign != null) ? parent.currentCampaign.requireRaceTemplate : "",
                excludedBaseIDs = parent.BuildExcludedBaseIDs(excludeSlotKey: null, excludePlayer: false)
            };
            Action<Character_Trainable> act = delegate (Character_Trainable s) { parent.SetPlayerChar(s); };
            parent.OpenCharaSelect(act, filter.filterByOrigin, filter);
        }
    }

    class ButtonValidator_clearPlayer : ButtonValidator, I_ButtonClickable
    {
        protected new scr_MenuCanvas_NewGame parent;
        public ButtonValidator_clearPlayer(scr_Menu parent) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
        }

        public override bool IsButtonValid()
        {
            if (parent.c == null) return false;
            if (!string.IsNullOrEmpty(parent.currentCampaign?.forbidPCSelect)
                || !string.IsNullOrEmpty(parent.currentCampaign_option?.forbidPCSelect))
            {
                return false;
            }
            return true;
        }

        public void OnClickButton()
        {
            parent.SetPlayerChar((Character_Trainable)null);
        }
    }

    class ButtonValidator_selectSubOption : ButtonValidator, I_ButtonClickable
    {
        protected new scr_MenuCanvas_NewGame parent;
        CampaignOptionGroup group;
        bool right = true;
        public ButtonValidator_selectSubOption(scr_Menu parent, CampaignOptionGroup group, bool right = true) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
            this.group = group;
            this.right = right;
        }

        public override bool IsButtonValid()
        {
            if (group == null || group.choices == null || group.choices.Count <= 1) return false;
            if (parent.IsSubOptionGroupLocked(group))
            {
                tooltip = "Locked by selected preset character";
                return false;
            }
            return true;
        }

        public void OnClickButton()
        {
            if (group == null || group.choices == null || group.choices.Count == 0) return;
            parent.LockHoverEvents();
            parent.selectedSubChoices.TryGetValue(group.ID, out var current);
            var next = right ? group.GetNextChoice(current) : group.GetPreviousChoice(current);
            parent.SelectSubOptionChoice(group, next);
            parent.DrawTooltipForSubOption(group);
        }
    }

    class ButtonValidator_selectCharacterSlot : ButtonValidator, I_ButtonClickable
    {
        protected new scr_MenuCanvas_NewGame parent;
        CampaignCharacterSlotConfig slotConfig;
        public ButtonValidator_selectCharacterSlot(scr_Menu parent, CampaignCharacterSlotConfig slotConfig) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
            this.slotConfig = slotConfig;
        }

        public override bool IsButtonValid()
        {
            if (parent.currentCampaign != null && parent.currentCampaign.ID == "campaign_chalicedivers") return false;
            return slotConfig != null;
        }

        public void OnClickButton()
        {
            if (slotConfig == null) return;
            var extraIDs = new List<string>();
            if (slotConfig.presets != null)
            {
                foreach (var p in slotConfig.presets)
                    if (p != null && !string.IsNullOrEmpty(p.baseID) && !extraIDs.Contains(p.baseID)) extraIDs.Add(p.baseID);
            }
            if (slotConfig.extraBaseIDs != null)
            {
                foreach (var id in slotConfig.extraBaseIDs)
                    if (!string.IsNullOrEmpty(id) && !extraIDs.Contains(id)) extraIDs.Add(id);
            }
            bool lifted = parent.IsRaceAndTemplateRestrictionLifted();
            var filter = new scr_Menu_CharaSelect.CharaSelectFilter
            {
                filterByOrigin = !string.IsNullOrEmpty(slotConfig.requireOriginID)
                    ? slotConfig.requireOriginID
                    : (parent.currentCampaign != null ? parent.currentCampaign.requireOriginID : ""),
                requireAppearance = slotConfig.requireAppearance,
                requireRaceID = lifted ? "" : slotConfig.requireRaceID,
                requireRaceTemplate = lifted ? "" : slotConfig.requireRaceTemplate,
                allowCreateCustom = slotConfig.allowCustom,
                allowNPC = slotConfig.allowNPC,
                extraPresetBaseIDs = extraIDs.Count > 0 ? extraIDs : null,
                includeTags_any = slotConfig.includeTags_any,
                includeTags_all = slotConfig.includeTags_all,
                excludeTags = slotConfig.excludeTags,
                excludedBaseIDs = parent.BuildExcludedBaseIDs(excludeSlotKey: slotConfig.slotKey, excludePlayer: true)
            };
            Action<Character_Trainable> act = delegate (Character_Trainable s) { parent.SetCharacterForSlot(slotConfig.slotKey, s); };
            parent.OpenCharaSelect(act, filter.filterByOrigin, filter);
        }
    }

    class ButtonValidator_clearCharacterSlot : ButtonValidator, I_ButtonClickable
    {
        protected new scr_MenuCanvas_NewGame parent;
        CampaignCharacterSlotConfig slotConfig;
        public ButtonValidator_clearCharacterSlot(scr_Menu parent, CampaignCharacterSlotConfig slotConfig) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
            this.slotConfig = slotConfig;
        }

        public override bool IsButtonValid()
        {
            if (slotConfig == null) return false;
            if (parent.currentCampaign != null && parent.currentCampaign.ID == "campaign_chalicedivers") return false;
            return parent.selectedCharactersBySlot.TryGetValue(slotConfig.slotKey, out var chosen) && chosen != null;
        }

        public void OnClickButton()
        {
            if (slotConfig == null) return;
            parent.SetCharacterForSlot(slotConfig.slotKey, null);
        }
    }

    ButtonValidator_confirmCampaignStart GetButton_ConfirmCampaignStart { get { return button_confirmCampaignStart; } }
    ButtonValidator_confirmCampaignStart button_confirmCampaignStart;

    class ButtonValidator_confirmCampaignStart : ButtonValidator, I_ConflictCatcher
    {
        protected new scr_MenuCanvas_NewGame parent;
        private int id;
        public ButtonValidator_confirmCampaignStart(scr_Menu parent, int id) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
            this.id = id;
        }

        public override bool IsButtonValid()
        {
            if (parent.c == null)
            {
                AddTooltip("No Player Character Selection\n");
                this.state = ButtonValidator_States.Invalid;
                return false;
            }
            if (!parent.MatchesPlayerRaceRestriction(parent.c))
            {
                AddTooltip("Player character must be a standard human with no race template (or select 外界来客)");
                this.state = ButtonValidator_States.Invalid;
                return false;
            }

            foreach (var kv in parent.activeCharacterSlots)
            {
                var cfg = kv.Value;
                if (cfg != null && cfg.required)
                {
                    if (!parent.selectedCharactersBySlot.TryGetValue(kv.Key, out var chosen) || chosen == null)
                    {
                        string genderNote = !string.IsNullOrEmpty(cfg.requireAppearance) ? $" ({cfg.requireAppearance})" : "";
                        AddTooltip($"Companion selection required{genderNote}");
                        this.state = ButtonValidator_States.Invalid;
                        return false;
                    }
                    if (!string.IsNullOrEmpty(cfg.requireAppearance)
                        && !string.Equals(GetCharaAppearance(chosen).ToString(), cfg.requireAppearance, StringComparison.OrdinalIgnoreCase))
                    {
                        AddTooltip($"Companion must be {cfg.requireAppearance}");
                        this.state = ButtonValidator_States.Invalid;
                        return false;
                    }
                }
            }

            var sel = parent.BuildStartSelection();
            bool requiresFamilyName = false;
            bool hasDefaultFamilyName = false;
            foreach (var opt in sel.selectedOptions)
            {
                if (opt == null) continue;
                if (opt.requirePlayerFamilyName) requiresFamilyName = true;
                if (opt.providesDefaultPlayerFamilyName) hasDefaultFamilyName = true;
            }
            if (requiresFamilyName && !hasDefaultFamilyName && string.IsNullOrWhiteSpace(parent.c.LastName))
            {
                AddTooltip("Selected family relationship requires a family name on the player character");
                this.state = ButtonValidator_States.Invalid;
                return false;
            }

            if (this.tooltip == "" || this.tooltip.Length < 1)
            {
                this.state = ButtonValidator_States.Valid;
                return true;
            }
            else
            {
                this.state = ButtonValidator_States.Invalid;
                return false;
            }
        }

        private void AddTooltip(string tooltip)
        {
            if (!this.tooltip.Contains(tooltip))
            {
                if (this.tooltip == "") this.tooltip += tooltip;
                else this.tooltip += "\n" + tooltip;
            }
        }

        public void NotifyConflict(string tooltip)
        {
            if (!this.tooltip.Contains(tooltip))
            {
                if (this.tooltip == "") this.tooltip += tooltip;
                else this.tooltip += "\n" + tooltip;
                parent.GetButtonByID(id).Validate();
            }
        }

        public void Reset()
        {
            this.state = ButtonValidator_States.Valid;
            tooltip = "";
        }
    }
}
