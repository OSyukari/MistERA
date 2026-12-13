using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using System;

public partial class scr_MenuCanvas_NewGame : scr_Menu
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
    private scr_SelectableText playerName;
    private scr_HoverableText playerNameButton;

    CampaignSettings currentCampaign;
    CampaignSettings_ExtraOptions currentCampaign_option;

    // Modular nested sub-option runtime state
    private readonly Dictionary<string, CampaignSettings_ExtraOptions> selectedSubChoices = new Dictionary<string, CampaignSettings_ExtraOptions>();
    private readonly Dictionary<string, Character_Trainable> selectedCharactersBySlot = new Dictionary<string, Character_Trainable>();
    private readonly Dictionary<string, Character_Trainable> fixedCharactersByBaseID = new Dictionary<string, Character_Trainable>();
    private readonly Dictionary<CampaignCharacterSlotConfig, List<CampaignOptionGroup>> settingsByCharacterSlot = new Dictionary<CampaignCharacterSlotConfig, List<CampaignOptionGroup>>();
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

        if (GetButton_ConfirmCampaignStart != null) GetButton_ConfirmCampaignStart.Reset();
        lastDisplayedPortraitChara = null;
        RefreshInheritance();
        RefreshTooltipPanel();
        ValidateAll();
    }

    public void SetCharacterForSlot(string slotKey, Character_Trainable chara)
    {
        if (string.IsNullOrEmpty(slotKey)) return;
        if (activeCharacterSlots.TryGetValue(slotKey, out var slot) && !string.IsNullOrEmpty(slot.fixedBaseID)) return;

        if (chara == null)
        {
            selectedCharactersBySlot.Remove(slotKey);
        }
        else
        {
            selectedCharactersBySlot[slotKey] = chara;
        }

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

        InitializeInheritance();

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
        if (inheritancePanel != null) return;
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
                    case 1001:
                        OpenInheritance();
                        break;
                    case 1000:
                        var selection = BuildStartSelection();
                        if (!CheckInheritanceBeforeStart(selection)) break;
                        scr_System_CampaignManager.current.StartNewGame(selection, c);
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
        RegisterCharacterHoverRect(playerRect, () => c, () => GetCharacterHoverTooltip(c, InheritText("Select Player Character", "请选择玩家角色")));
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

    // Character selection happens in a child canvas, so the pointer never re-enters the row; focus it explicitly
    public void DrawTooltipForPlayer()
    {
        currentHoveredRect = rect_playerSelect != null ? rect_playerSelect : (player != null ? player.selfRect : null);
        currentHoveredKey = null;
        RefreshTooltipPanel();
    }

    public void DrawTooltipForCharacterSlot(string hoverKey)
    {
        if (string.IsNullOrEmpty(hoverKey) || !hoverRectByKey.TryGetValue(hoverKey, out var rect)) return;
        currentHoveredRect = rect;
        currentHoveredKey = hoverKey;
        RefreshTooltipPanel();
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
            if (group.BoundCharacterSlot != null)
            {
                var character = GetCharacterForSlot(group.BoundCharacterSlot);
                if (character != null) subTip = $"{character.FullName}\n{subTip}";
            }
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
                // Pre-game preview: skip global portrait handlers (building them is expensive, ~250ms per useGlobalHandler entry);
                // the game launch caches them behind its loading screen.
                var central = scr_System_CentralControl.current;
                bool prevSkip = central != null && central.skipGlobalPortraitHandlers;
                if (central != null) central.skipGlobalPortraitHandlers = true;
                try
                {
                    chara.PortraitManager.RebuildInternal(chara);
                    box.currentHandler = null;
                    box.currentPortrait = "";
                    box.InitializeWithArgument(chara);
                }
                finally
                {
                    if (central != null) central.skipGlobalPortraitHandlers = prevSkip;
                    // Selection caches were filled without global handlers; drop them so in-game draws reselect with them.
                    chara.PortraitManager.InvalidateGeneratedAssetCache();
                }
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
        var chosen = GetSelectedSubChoice(group);
        string title = !string.IsNullOrEmpty(group.DisplayName) ? group.DisplayName : group.ID;
        string val = chosen != null ? chosen.DisplayName : "-";
        string body = "";
        string groupTip = group.Tooltip;
        if (!string.IsNullOrEmpty(groupTip) && groupTip != group.DefinitionID + "_tooltip") body += groupTip + "\n";
        if (chosen != null)
        {
            string choiceTip = chosen.Tooltip;
            if (!string.IsNullOrEmpty(choiceTip) && choiceTip != chosen.ID + "_tooltip") body += choiceTip;
        }
        if (GetPresetChoice(group) != null)
        {
            body += (string.IsNullOrEmpty(body) ? "" : "\n") + InheritText("(Locked by selected preset character)", "（已由所选预设角色锁定）");
        }
        else if (group.BoundCharacterSlot != null && GetAvailableChoices(group).Count == 1)
        {
            body += (string.IsNullOrEmpty(body) ? "" : "\n") + LocalizeDictionary.QueryThenParse("jp_slot_setting_fixed");
        }
        return $"<b>{title}: {val}</b>" + (string.IsNullOrEmpty(body) ? "" : "\n" + body);
    }

    private string GetCharacterSlotHoverTooltip(CampaignOptionGroup group, CampaignCharacterSlotConfig cfg)
    {
        if (cfg == null) return "";
        var chara = GetCharacterForSlot(cfg);
        if (chara != null)
        {
            var detail = GetCharacterHoverTooltip(chara, group != null ? group.DisplayName : cfg.slotKey);
            var settings = new List<CampaignOptionGroup>();
            CollectActiveSubGroupsFromList(GetSlotSettings(cfg), settings, new HashSet<string>());
            foreach (var setting in settings)
            {
                var choice = GetSelectedSubChoice(setting);
                if (choice != null) detail += $"\n{setting.DisplayName}: {choice.DisplayName}";
            }
            return detail;
        }

        string title = group != null && !string.IsNullOrEmpty(group.DisplayName) && group.DisplayName != group.ID
            ? group.DisplayName
            : InheritText("Companion", "同伴");
        if (!string.IsNullOrEmpty(cfg.fixedBaseID))
            return $"<b>{title}</b>\n" + InheritText($"Character unavailable ({cfg.fixedBaseID}).", $"角色不可用（{cfg.fixedBaseID}）。");
        string req = cfg.required ? InheritText("Required", "必选") : InheritText("Optional", "可选");
        string gender = !string.IsNullOrEmpty(cfg.requireAppearance)
            ? InheritText($", {cfg.requireAppearance} only", $"，仅限{AppearanceLabel(cfg.requireAppearance)}外观") : "";
        return $"<b>{title} ({req}{gender})</b>\n" + InheritText("Click to select a character.", "点击选择角色。");
    }

    private static string AppearanceLabel(string value)
    {
        if (!Enum.TryParse<Humanoid_GenderAppearance>(value, true, out var appearance)) return value;
        return LocalizeDictionary.QueryThenParse("GenderAppearance_" + appearance);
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
        lines.Add(InheritText("Appearance: ", "外观：") + AppearanceLabel(GetCharaAppearance(chara).ToString()));
        if (chara.Race != null && !string.IsNullOrEmpty(chara.Race.DisplayName))
            lines.Add(InheritText("Race: ", "种族：") + chara.Race.DisplayName);
        var tpl = chara.Template;
        if (tpl != null)
        {
            lines.Add(InheritText($"STR {tpl.stat_STR} | CON {tpl.stat_CON} | PSY {tpl.stat_PSY} | WIL {tpl.stat_WIL}",
                $"力量 {tpl.stat_STR} | 体质 {tpl.stat_CON} | 心灵 {tpl.stat_PSY} | 意志 {tpl.stat_WIL}"));
            if (tpl.Height > 0 || tpl.Weight > 0)
                lines.Add(InheritText($"Height: {tpl.Height}cm | Weight: {tpl.Weight}kg",
                    $"身高：{tpl.Height} 厘米 | 体重：{tpl.Weight} 千克"));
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

    private void CollectActiveSubGroupsFromList(List<CampaignOptionGroup> groups, List<CampaignOptionGroup> result, HashSet<string> visited,
        List<CampaignSettings_ExtraOptions> selectedOptions = null)
    {
        if (groups == null) return;
        foreach (var group in groups)
        {
            if (group == null || group.slotSettingTemplate || string.IsNullOrEmpty(group.ID) || !visited.Add(group.ID)) continue;
            result.Add(group);

            if (group.type == "choice" && group.choices != null && group.choices.Count > 0)
            {
                CollectActiveSubGroups(GetSelectedSubChoice(group), result, visited, selectedOptions);
            }
            else if (group.type == "character" && group.characterSlot != null && GetCharacterForSlot(group.characterSlot) != null)
            {
                CollectActiveSubGroupsFromList(GetSlotSettings(group.characterSlot), result, visited, selectedOptions);
            }
        }
    }

    private List<CampaignSettings_ExtraOptions> GetOptionsWithIncludes(CampaignSettings_ExtraOptions option)
    {
        var options = new List<CampaignSettings_ExtraOptions>();
        if (option == null) return options;
        options.Add(option);
        for (int index = 0; index < options.Count; index++)
        {
            var includes = options[index].includedOptionIDs;
            if (includes == null) continue;
            foreach (var optionID in includes)
            {
                var included = currentCampaign?.FindOption(optionID);
                if (included != null && !options.Contains(included)) options.Add(included);
            }
        }
        return options;
    }

    private List<CampaignOptionGroup> GetOptionSubGroups(CampaignSettings_ExtraOptions option)
    {
        if (option?.includedOptionIDs == null || option.includedOptionIDs.Count == 0) return option?.subOptions;
        var groups = new List<CampaignOptionGroup>();
        foreach (var included in GetOptionsWithIncludes(option))
        {
            if (included.subOptions != null) groups.AddRange(included.subOptions);
        }
        return groups;
    }

    private void CollectActiveSubGroups(CampaignSettings_ExtraOptions option, List<CampaignOptionGroup> result, HashSet<string> visited,
        List<CampaignSettings_ExtraOptions> selectedOptions)
    {
        if (selectedOptions != null)
        {
            foreach (var included in GetOptionsWithIncludes(option))
            {
                if (!selectedOptions.Contains(included)) selectedOptions.Add(included);
            }
        }
        CollectActiveSubGroupsFromList(GetOptionSubGroups(option), result, visited, selectedOptions);
    }

    private void CollectActiveCampaignSubGroups(List<CampaignOptionGroup> result, HashSet<string> visited,
        List<CampaignSettings_ExtraOptions> selectedOptions = null)
    {
        CollectActiveSubGroups(currentCampaign_option, result, visited, selectedOptions);
        if (currentCampaign != null && currentCampaign.subOptions != null)
        {
            CollectActiveSubGroupsFromList(currentCampaign.subOptions, result, visited, selectedOptions);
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

    private Character_Trainable GetCharacterForSlot(CampaignCharacterSlotConfig slot)
    {
        if (string.IsNullOrEmpty(slot.fixedBaseID))
        {
            if (string.IsNullOrEmpty(slot.slotKey)) return null;
            selectedCharactersBySlot.TryGetValue(slot.slotKey, out var selected);
            return selected;
        }

        if (!fixedCharactersByBaseID.TryGetValue(slot.fixedBaseID, out var fixedCharacter))
        {
            fixedCharacter = scr_System_Serializer.current.index_Characters_Bases.GetChara(slot.fixedBaseID);
            fixedCharactersByBaseID[slot.fixedBaseID] = fixedCharacter;
        }
        return fixedCharacter;
    }

    private List<CampaignOptionGroup> GetSlotSettings(CampaignCharacterSlotConfig slot)
    {
        if (slot.settings == null || slot.settings.Count == 0) return null;
        if (settingsByCharacterSlot.TryGetValue(slot, out var groups)) return groups;

        groups = new List<CampaignOptionGroup>();
        foreach (var setting in slot.settings)
        {
            if (setting == null) continue;
            var source = currentCampaign?.FindOption(setting.sourceOptionID);
            var group = source?.subOptions?.Find(candidate => candidate != null && candidate.ID == setting.groupID && candidate.type == "choice");
            if (group == null)
            {
                Debug.LogWarning($"Campaign slot [{slot.slotKey}] cannot find option group [{setting.groupID}] in [{setting.sourceOptionID}].");
                continue;
            }
            groups.Add(group.BindToCharacterSlot(slot, group.lockedByCharacterSlotKey, setting));
        }
        settingsByCharacterSlot[slot] = groups;
        return groups;
    }

    private List<CampaignSettings_ExtraOptions> GetAvailableChoices(CampaignOptionGroup group)
    {
        if (group.choices == null) return new List<CampaignSettings_ExtraOptions>();
        List<string> allowedTags = null;
        if (!string.IsNullOrEmpty(group.choiceFilterSource))
        {
            var source = currentCampaign_option?.subOptions?.Find(candidate => candidate?.ID == group.choiceFilterSource);
            if (source?.choices != null && source.choices.Count > 0)
            {
                if (!selectedSubChoices.TryGetValue(source.ID, out var selected) || !source.choices.Contains(selected))
                    selected = source.choices[0];
                selected?.allowedChoiceTagsByGroup?.TryGetValue(group.DefinitionID, out allowedTags);
            }
        }
        return group.choices.FindAll(choice => choice != null
            && (allowedTags == null || (choice.tags != null && choice.tags.Exists(allowedTags.Contains)))
            && (string.IsNullOrEmpty(choice.requiredRelationshipID)
                || scr_System_Serializer.current.MasterList.RelationshipTypes.GetByID(choice.requiredRelationshipID) != null));
    }

    private CampaignSettings_ExtraOptions GetPresetChoice(CampaignOptionGroup group, List<CampaignSettings_ExtraOptions> choices = null)
    {
        var slot = group.BoundCharacterSlot;
        if (slot == null && (string.IsNullOrEmpty(group.lockedByCharacterSlotKey)
            || !activeCharacterSlots.TryGetValue(group.lockedByCharacterSlotKey, out slot))) return null;
        var preset = FindMatchingPreset(slot, GetCharacterForSlot(slot));
        if (preset?.fixedSubOptions == null || !preset.fixedSubOptions.TryGetValue(group.DefinitionID, out var choiceID)) return null;
        return (choices ?? GetAvailableChoices(group)).Find(choice => choice.ID == choiceID);
    }

    private CampaignSettings_ExtraOptions GetSelectedSubChoice(CampaignOptionGroup group, List<CampaignSettings_ExtraOptions> choices = null)
    {
        choices ??= GetAvailableChoices(group);
        selectedSubChoices.TryGetValue(group.ID, out var selected);
        if (selected != null && !choices.Contains(selected))
        {
            selectedSubChoices.Remove(group.ID);
            selected = null;
        }
        if (choices.Count == 0) return null;
        selected = GetPresetChoice(group, choices) ?? selected;
        if (selected != null) return selected;
        var defaultChoice = choices.Find(choice => choice.ID == group.DefaultChoiceID) ?? choices[0];
        if (!choices.Exists(choice => !string.IsNullOrEmpty(choice.preferredWhenSlotOccupied))) return defaultChoice;
        selected = choices.Find(choice => !string.IsNullOrEmpty(choice.preferredWhenSlotOccupied)
            && selectedCharactersBySlot.ContainsKey(choice.preferredWhenSlotOccupied)) ?? defaultChoice;
        selectedSubChoices[group.ID] = selected;
        return selected;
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
        var activeGroupIDs = new HashSet<string>();
        CollectActiveCampaignSubGroups(activeGroups, activeGroupIDs);
        foreach (string key in new List<string>(selectedSubChoices.Keys))
        {
            if (!activeGroupIDs.Contains(key)) selectedSubChoices.Remove(key);
        }

        foreach (var g in activeGroups)
        {
            if (g.type == "character" && g.characterSlot != null && !string.IsNullOrEmpty(g.characterSlot.slotKey))
            {
                activeCharacterSlots[g.characterSlot.slotKey] = g.characterSlot;
            }
        }

        // Recheck existing selections when the home, slot configuration or starting trait changes.
        bool lifted = IsRaceAndTemplateRestrictionLifted();
        var staleSlots = new List<string>();
        foreach (var kv in selectedCharactersBySlot)
        {
            if (!activeCharacterSlots.TryGetValue(kv.Key, out var slotCfg) || !string.IsNullOrEmpty(slotCfg.fixedBaseID))
            {
                staleSlots.Add(kv.Key);
            }
            else if (kv.Value != null)
            {
                var (raceID, raceTemplate) = GetRaceRequirements(lifted, slotCfg);
                if (!scr_Menu_CharaSelect.MatchesRaceRequirements(kv.Value, raceID, raceTemplate)
                    || (!string.IsNullOrEmpty(slotCfg.requireAppearance)
                        && !string.Equals(GetCharaAppearance(kv.Value).ToString(), slotCfg.requireAppearance, StringComparison.OrdinalIgnoreCase)))
                {
                    staleSlots.Add(kv.Key);
                }
            }
        }
        foreach (string key in staleSlots)
        {
            selectedCharactersBySlot.Remove(key);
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
                var subGroups = GetOptionSubGroups(currentCampaign_option);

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

                    bool hasChildren = subGroups != null && subGroups.Count > 0;
                    if (rootRow.subRect != null)
                    {
                        rootRow.subRect.gameObject.SetActive(hasChildren);
                        if (hasChildren) childHost = rootRow.subRect;
                    }
                }

                SpawnSubOptionsRecursive(subGroups, childHost, spawnedVisited, rootHost);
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

        RefreshInheritance();
        RebuildOverviewTooltip();
        RefreshTooltipPanel();
    }

    private void SpawnSubOptionsRecursive(List<CampaignOptionGroup> groups, RectTransform parentContainer, HashSet<string> visited, RectTransform topLevelHost = null)
    {
        if (groups == null || parentContainer == null) return;

        foreach (var group in groups)
        {
            if (group == null || group.slotSettingTemplate || string.IsNullOrEmpty(group.ID) || !visited.Add(group.ID)) continue;

            if (group.type == "choice" && group.choices != null && group.choices.Count > 0 && prefab_option != null)
            {
                var chosen = GetSelectedSubChoice(group);
                if (chosen == null) continue;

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

                var subGroups = GetOptionSubGroups(chosen);
                bool hasChildren = subGroups != null && subGroups.Count > 0;
                if (optRow.subRect != null)
                {
                    optRow.subRect.gameObject.SetActive(hasChildren);
                    if (hasChildren)
                    {
                        SpawnSubOptionsRecursive(subGroups, optRow.subRect, visited, topLevelHost);
                    }
                }
                else if (hasChildren)
                {
                    RectTransform fallbackHost = container_subOptions != null ? container_subOptions : parentContainer;
                    SpawnSubOptionsRecursive(subGroups, fallbackHost, visited, topLevelHost);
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

                var chosenChar = GetCharacterForSlot(cfg);
                if (charRow.option != null)
                {
                    string display = chosenChar != null ? chosenChar.FullName : " - ";
                    RegisterSpawnedButton(charRow.option, new ButtonValidator_selectCharacterSlot(this, cfg, group.ID));
                    charRow.option.SetText(display);
                    charRow.option.Validate();
                }
                if (charRow.clearSelection != null)
                {
                    RegisterSpawnedButton(charRow.clearSelection, new ButtonValidator_clearCharacterSlot(this, cfg));
                }

                var settings = chosenChar != null ? GetSlotSettings(cfg) : null;
                bool hasSettings = settings != null && settings.Count > 0;
                if (charRow.subRect != null) charRow.subRect.gameObject.SetActive(hasSettings);
                if (hasSettings) SpawnSubOptionsRecursive(settings, charRow.subRect != null ? charRow.subRect : parentContainer, visited, topLevelHost);

                var capturedGroup = group;
                var capturedCfg = cfg;
                RegisterCharacterHoverRect(
                    charRow.selfRect != null ? charRow.selfRect : charRow.GetComponent<RectTransform>(),
                    () => GetCharacterForSlot(capturedCfg),
                    () => GetCharacterSlotHoverTooltip(capturedGroup, capturedCfg),
                    group.ID);
            }
        }
    }

    public void SelectSubOptionChoice(CampaignOptionGroup group, CampaignSettings_ExtraOptions choice)
    {
        if (group == null || choice == null) return;
        var choices = GetAvailableChoices(group);
        if (!choices.Contains(choice) || GetPresetChoice(group, choices) != null) return;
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
            inheritance = inheritance,
            rootOption = currentCampaign_option
        };
        var activeGroups = new List<CampaignOptionGroup>();
        CollectActiveCampaignSubGroups(activeGroups, new HashSet<string>(), sel.selectedOptions);
        foreach (var g in activeGroups)
        {
            if (g.type == "choice")
            {
                var chosen = GetSelectedSubChoice(g);
                if (chosen == null) continue;
                sel.selectedChoiceIDs[g.ID] = chosen.ID;
            }
            else if (g.type == "character" && g.characterSlot != null && !string.IsNullOrEmpty(g.characterSlot.slotKey))
            {
                var character = GetCharacterForSlot(g.characterSlot);
                if (character != null) sel.selectedCharacters[g.characterSlot.slotKey] = character;
            }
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

    private (string raceID, string raceTemplate) GetRaceRequirements(bool lifted, CampaignCharacterSlotConfig slot = null)
    {
        bool inherit = !lifted && (slot == null || slot.inheritCampaignRaceRestrictions);
        string raceID = slot?.requireRaceID;
        string raceTemplate = slot?.requireRaceTemplate;
        if (inherit && string.IsNullOrEmpty(raceID)) raceID = currentCampaign?.requirePlayerRaceID;
        if (inherit && string.IsNullOrEmpty(raceTemplate)) raceTemplate = currentCampaign?.requireRaceTemplate;
        return (raceID ?? "", raceTemplate ?? "");
    }

    private HashSet<string> BuildExcludedBaseIDs(string excludeSlotKey = null, bool excludePlayer = true)
    {
        var excluded = new HashSet<string>();
        if (excludePlayer && c != null)
        {
            if (!string.IsNullOrEmpty(c.BaseID)) excluded.Add(c.BaseID);
            if (!string.IsNullOrEmpty(c.baseTemplateID)) excluded.Add(c.baseTemplateID);
        }
        foreach (var kv in activeCharacterSlots)
        {
            if (kv.Key == excludeSlotKey) continue;
            var character = GetCharacterForSlot(kv.Value);
            if (character == null) continue;
            if (!string.IsNullOrEmpty(character.BaseID)) excluded.Add(character.BaseID);
            if (!string.IsNullOrEmpty(character.baseTemplateID)) excluded.Add(character.baseTemplateID);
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
                tooltip = InheritText("character choice restricted by campaign", "当前战役限制了角色选择。");
                return false;
            }
            return true;
        }

        public void OnClickButton()
        {
            var (raceID, raceTemplate) = parent.GetRaceRequirements(parent.IsRaceAndTemplateRestrictionLifted());
            var filter = new scr_Menu_CharaSelect.CharaSelectFilter
            {
                filterByOrigin = parent.currentCampaign != null ? parent.currentCampaign.requireOriginID : "",
                requireRaceID = raceID,
                requireRaceTemplate = raceTemplate,
                excludedBaseIDs = parent.BuildExcludedBaseIDs(excludeSlotKey: null, excludePlayer: false)
            };
            Action<Character_Trainable> act = delegate (Character_Trainable s)
            {
                parent.SetPlayerChar(s);
                parent.DrawTooltipForPlayer();
            };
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
            if (group == null) return false;
            var choices = parent.GetAvailableChoices(group);
            if (choices.Count <= 1) return false;
            if (parent.GetPresetChoice(group, choices) != null)
            {
                tooltip = InheritText("Locked by selected preset character", "已由所选预设角色锁定");
                return false;
            }
            return true;
        }

        public void OnClickButton()
        {
            if (!IsButtonValid()) return;
            parent.LockHoverEvents();
            var choices = parent.GetAvailableChoices(group);
            int index = choices.IndexOf(parent.GetSelectedSubChoice(group, choices));
            int offset = right ? 1 : choices.Count - 1;
            parent.SelectSubOptionChoice(group, choices[(index + offset) % choices.Count]);
            parent.DrawTooltipForSubOption(group);
        }
    }

    class ButtonValidator_selectCharacterSlot : ButtonValidator, I_ButtonClickable
    {
        protected new scr_MenuCanvas_NewGame parent;
        CampaignCharacterSlotConfig slotConfig;
        string hoverKey;
        public ButtonValidator_selectCharacterSlot(scr_Menu parent, CampaignCharacterSlotConfig slotConfig, string hoverKey = null) : base(parent)
        {
            this.parent = parent as scr_MenuCanvas_NewGame;
            this.slotConfig = slotConfig;
            this.hoverKey = hoverKey;
        }

        public override bool IsButtonValid()
        {
            return slotConfig != null && string.IsNullOrEmpty(slotConfig.fixedBaseID);
        }

        public void OnClickButton()
        {
            if (!IsButtonValid()) return;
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
            var (raceID, raceTemplate) = parent.GetRaceRequirements(parent.IsRaceAndTemplateRestrictionLifted(), slotConfig);
            var filter = new scr_Menu_CharaSelect.CharaSelectFilter
            {
                filterByOrigin = !string.IsNullOrEmpty(slotConfig.requireOriginID)
                    ? slotConfig.requireOriginID
                    : (parent.currentCampaign != null ? parent.currentCampaign.requireOriginID : ""),
                requireAppearance = slotConfig.requireAppearance,
                requireRaceID = raceID,
                requireRaceTemplate = raceTemplate,
                hideRaceIneligiblePresets = true,
                allowCreateCustom = slotConfig.allowCustom,
                allowNPC = slotConfig.allowNPC,
                extraPresetBaseIDs = extraIDs.Count > 0 ? extraIDs : null,
                includeTags_any = slotConfig.includeTags_any,
                includeTags_all = slotConfig.includeTags_all,
                excludeTags = slotConfig.excludeTags,
                extraCharacters = slotConfig.extraCharacters,
                excludedBaseIDs = parent.BuildExcludedBaseIDs(excludeSlotKey: slotConfig.slotKey, excludePlayer: true)
            };
            Action<Character_Trainable> act = delegate (Character_Trainable s)
            {
                parent.SetCharacterForSlot(slotConfig.slotKey, s);
                parent.DrawTooltipForCharacterSlot(hoverKey);
            };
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
            if (slotConfig == null || !string.IsNullOrEmpty(slotConfig.fixedBaseID)) return false;
            return parent.selectedCharactersBySlot.TryGetValue(slotConfig.slotKey, out var chosen) && chosen != null;
        }

        public void OnClickButton()
        {
            if (!IsButtonValid()) return;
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
                AddTooltip(InheritText("No Player Character Selection\n", "尚未选择玩家角色。\n"));
                this.state = ButtonValidator_States.Invalid;
                return false;
            }
            bool lifted = parent.IsRaceAndTemplateRestrictionLifted();
            var (playerRaceID, playerRaceTemplate) = parent.GetRaceRequirements(lifted);
            if (!scr_Menu_CharaSelect.MatchesRaceRequirements(parent.c, playerRaceID, playerRaceTemplate))
            {
                AddTooltip(InheritText("Player character must be a standard human with no race template (or select 外界来客)",
                    "玩家角色必须是未使用种族模板的普通人类，也可以选择「外界来客」。"));
                this.state = ButtonValidator_States.Invalid;
                return false;
            }

            var usedSlots = new HashSet<string>();
            var usedCharacterIDs = new HashSet<string> { parent.c.BaseID, parent.c.baseTemplateID };
            var activeGroups = new List<CampaignOptionGroup>();
            parent.CollectActiveCampaignSubGroups(activeGroups, new HashSet<string>());
            foreach (var group in activeGroups)
            {
                var cfg = group.characterSlot;
                if (group.type != "character" || cfg == null) continue;
                string title = group.DisplayName == group.ID ? cfg.slotKey : group.DisplayName;
                if (string.IsNullOrEmpty(cfg.slotKey) || !usedSlots.Add(cfg.slotKey))
                {
                    AddTooltip(InheritText($"Invalid or duplicate starting character slot ({title}).", $"初始角色栏位无效或重复（{title}）。"));
                    this.state = ButtonValidator_States.Invalid;
                    return false;
                }
                var chosen = parent.GetCharacterForSlot(cfg);
                if (chosen == null)
                {
                    if (!cfg.required && string.IsNullOrEmpty(cfg.fixedBaseID)) continue;
                    AddTooltip(string.IsNullOrEmpty(cfg.fixedBaseID)
                        ? InheritText($"Select a character for {title}.", $"请为「{title}」选择角色。")
                        : InheritText($"Starting character is unavailable ({cfg.fixedBaseID}).", $"初始角色不可用（{cfg.fixedBaseID}）。"));
                    this.state = ButtonValidator_States.Invalid;
                    return false;
                }
                if (string.IsNullOrEmpty(cfg.fixedBaseID))
                {
                    var (raceID, raceTemplate) = parent.GetRaceRequirements(lifted, cfg);
                    if (!scr_Menu_CharaSelect.MatchesRaceRequirements(chosen, raceID, raceTemplate))
                    {
                        AddTooltip(InheritText($"{chosen.FullName} doesn't meet the race requirements for {title}.",
                            $"{chosen.FullName} 不符合「{title}」的种族要求。"));
                        this.state = ButtonValidator_States.Invalid;
                        return false;
                    }
                }
                if (!string.IsNullOrEmpty(cfg.requireAppearance)
                    && !string.Equals(GetCharaAppearance(chosen).ToString(), cfg.requireAppearance, StringComparison.OrdinalIgnoreCase))
                {
                    AddTooltip(InheritText($"{title} requires {cfg.requireAppearance} appearance.",
                        $"「{title}」要求角色外观为{AppearanceLabel(cfg.requireAppearance)}。"));
                    this.state = ButtonValidator_States.Invalid;
                    return false;
                }
                if ((!string.IsNullOrEmpty(chosen.BaseID) && usedCharacterIDs.Contains(chosen.BaseID))
                    || (!string.IsNullOrEmpty(chosen.baseTemplateID) && usedCharacterIDs.Contains(chosen.baseTemplateID)))
                {
                    AddTooltip(InheritText($"{chosen.FullName} is already assigned to another starting role.",
                        $"{chosen.FullName} 已分配至其他初始角色栏位。"));
                    this.state = ButtonValidator_States.Invalid;
                    return false;
                }
                usedCharacterIDs.Add(chosen.BaseID);
                usedCharacterIDs.Add(chosen.baseTemplateID);
            }

            var sel = parent.BuildStartSelection();
            bool requiresFamilyName = false;
            bool hasDefaultFamilyName = false;
            int homeBedrooms = 0;
            int minimumBedrooms = 0;
            foreach (var opt in sel.selectedOptions)
            {
                if (opt == null) continue;
                if (opt.requirePlayerFamilyName) requiresFamilyName = true;
                if (opt.providesDefaultPlayerFamilyName) hasDefaultFamilyName = true;
                homeBedrooms = Math.Max(homeBedrooms, opt.startingHomeBedrooms);
                minimumBedrooms = Math.Max(minimumBedrooms, opt.minimumStartingBedrooms);
            }
            if (homeBedrooms < minimumBedrooms)
            {
                AddTooltip(LocalizeDictionary.QueryThenParse("jp_start_minimum_bedrooms").Replace("$count$", minimumBedrooms.ToString()));
                this.state = ButtonValidator_States.Invalid;
                return false;
            }
            if (requiresFamilyName && !hasDefaultFamilyName && string.IsNullOrWhiteSpace(parent.c.LastName))
            {
                AddTooltip(InheritText("Selected family relationship requires a family name on the player character",
                    "所选亲属关系要求玩家角色有姓氏。"));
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
