using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Activity proposal & invitation tab inside scr_menu_changeRel (optionID 1003).
/// Reuses scr_Menu / RegisterBtn / UnregisterBtn / ButtonValidator / scr_SelectableText.
/// </summary>
public class tab_activity : MonoBehaviour
{
    public CanvasGroup SelfCanvasGroup;

    [Header("Category Lists")]
    public RectTransform rect_existingPlayer;
    public RectTransform rect_existingTarget;
    public RectTransform rect_timeSensitive;
    public RectTransform rect_factionWorld;
    public RectTransform rect_homePlayer;
    public RectTransform rect_homeTarget;
    /// <summary>Optional wrapper for Target Home section; hidden automatically when player and target share the same home.</summary>
    public GameObject section_homeTarget;

    [Header("Optional Section Headers (auto-localized if assigned)")]
    public scr_HoverableText header_existingPlayer;
    public scr_HoverableText header_existingTarget;

    [Header("Optional Empty Labels")]
    public scr_HoverableText empty_existingPlayer;
    public scr_HoverableText empty_existingTarget;
    public scr_HoverableText empty_timeSensitive;
    public scr_HoverableText empty_factionWorld;
    public scr_HoverableText empty_homePlayer;
    public scr_HoverableText empty_homeTarget;

    [Header("Detail / Timeslot Panel")]
    public GameObject detailPanel;
    public scr_HoverableText selectedActivityTitle;
    public scr_HoverableText selectedActivityInfo;

    public RectTransform rect_participants;
    public RectTransform rect_addCandidates;
    public TMP_Dropdown dropdown_duration;
    public RectTransform rect_timeslots;
    public scr_HoverableText empty_timeslots;
    public scr_SelectableText btn_confirm;

    [Header("Prefabs")]
    public scr_SelectableText prefab_activityButton;
    public scr_SelectableText prefab_slotButton;
    public scr_SelectableText prefab_participantButton;

    scr_menu_changeRel menu;
    bool initialized = false;

    readonly List<scr_SelectableText> activityButtons = new List<scr_SelectableText>();
    readonly List<scr_SelectableText> participantButtons = new List<scr_SelectableText>();
    readonly List<scr_SelectableText> candidateButtons = new List<scr_SelectableText>();
    readonly List<scr_SelectableText> timeslotButtons = new List<scr_SelectableText>();
    readonly List<int> availableDurations = new List<int>();

    internal PlayerActivityProposal selectedProposal = null;
    internal readonly List<Character_Trainable> extraTargets = new List<Character_Trainable>();
    internal int selectedDuration = 2;
    internal bool hasSelectedSlot = false;
    internal PlayerProposalSlot selectedSlot;

    public void ChangeTab(scr_menu_changeRel parentMenu)
    {
        menu = parentMenu;
        if (menu == null || menu.CurrentTarget == null) return;

        var player = scr_System_CampaignManager.current?.Player;
        if (player == null) return;

        menu.title.SetText(LocalizeDictionary.QueryThenParse("menu_activity_title")
            .Replace("$source$", player.FirstName)
            .Replace("$target$", menu.CurrentTarget.FullName));

        if (!initialized)
        {
            initialized = true;
            if (dropdown_duration != null)
            {
                dropdown_duration.onValueChanged.AddListener(OnDurationDropdownChanged);
            }
            if (btn_confirm != null)
            {
                menu.RegisterBtn(btn_confirm, new Button_ConfirmProposal(menu, this, btn_confirm));
                btn_confirm.SetText(LocalizeDictionary.QueryThenParse("menu_activity_confirm"));
            }
            RebuildActivityList();
            if (detailPanel != null) detailPanel.SetActive(false);
        }
    }

    void OnDestroy()
    {
        if (dropdown_duration != null)
            dropdown_duration.onValueChanged.RemoveListener(OnDurationDropdownChanged);
    }

    void RebuildActivityList()
    {
        ClearDynamicButtons(activityButtons);
        var player = scr_System_CampaignManager.current?.Player;
        var target = menu?.CurrentTarget;
        if (player == null || target == null || prefab_activityButton == null) return;

        var proposals = RecreationUtility.CollectPlayerProposals(player, target);
        int countExistingPlayer = 0, countExistingTarget = 0, countTimeSensitive = 0, countFactionWorld = 0, countHomePlayer = 0, countHomeTarget = 0;

        if (header_existingPlayer != null)
            header_existingPlayer.SetText(LocalizeDictionary.QueryThenParse("menu_activity_cat_existingPlayer").Replace("$source$", player.FirstName));
        if (header_existingTarget != null)
            header_existingTarget.SetText(LocalizeDictionary.QueryThenParse("menu_activity_cat_existingTarget").Replace("$target$", target.FirstName));

        bool showTargetHome = RecreationUtility.TargetHasDistinctHome(player, target);
        if (section_homeTarget != null) section_homeTarget.SetActive(showTargetHome);
        else if (rect_homeTarget != null) rect_homeTarget.gameObject.SetActive(showTargetHome);

        for (int i = 0; i < proposals.Count; i++)
        {
            var p = proposals[i];
            RectTransform container = null;
            switch (p.category)
            {
                case PlayerProposalCategory.ExistingPlayer:
                    container = rect_existingPlayer;
                    countExistingPlayer++;
                    break;
                case PlayerProposalCategory.ExistingTarget:
                    container = rect_existingTarget;
                    countExistingTarget++;
                    break;
                case PlayerProposalCategory.TimeSensitive:
                    container = rect_timeSensitive;
                    countTimeSensitive++;
                    break;
                case PlayerProposalCategory.FactionOrWorld:
                    container = rect_factionWorld;
                    countFactionWorld++;
                    break;
                case PlayerProposalCategory.HomePlayer:
                    container = rect_homePlayer;
                    countHomePlayer++;
                    break;
                case PlayerProposalCategory.HomeTarget:
                    if (!showTargetHome) continue;
                    container = rect_homeTarget;
                    countHomeTarget++;
                    break;
            }
            if (container == null) continue;

            var btn = Instantiate(prefab_activityButton);
            btn.SelfRect.SetParent(container, false);
            menu.RegisterBtn(btn, new Button_ActivityOption(menu, this, btn, p));
            string label = p.isFixedTime
                ? $"{p.displayName} ({p.venueName})"
                : $"{p.displayName} - {p.venueName}";
            btn.SetText(label);
            activityButtons.Add(btn);
        }

        if (empty_existingPlayer != null) empty_existingPlayer.gameObject.SetActive(countExistingPlayer == 0);
        if (empty_existingTarget != null) empty_existingTarget.gameObject.SetActive(countExistingTarget == 0);
        if (empty_timeSensitive != null) empty_timeSensitive.gameObject.SetActive(countTimeSensitive == 0);
        if (empty_factionWorld != null) empty_factionWorld.gameObject.SetActive(countFactionWorld == 0);
        if (empty_homePlayer != null) empty_homePlayer.gameObject.SetActive(countHomePlayer == 0);
        if (empty_homeTarget != null) empty_homeTarget.gameObject.SetActive(showTargetHome && countHomeTarget == 0);
    }

    internal void SelectProposal(PlayerActivityProposal proposal)
    {
        selectedProposal = proposal;
        extraTargets.Clear();
        hasSelectedSlot = false;

        if (detailPanel != null) detailPanel.SetActive(proposal != null);
        if (proposal == null) return;

        if (selectedActivityTitle != null)
            selectedActivityTitle.SetText($"{proposal.displayName} @ {proposal.venueName}");

        var durations = RecreationUtility.GetAvailableDurations(proposal);
        selectedDuration = durations.Count > 0 ? durations[0] : proposal.minHours;

        RebuildDurations(durations);
        RebuildTimeslotsAndParticipants();
    }

    internal void SelectDuration(int hours)
    {
        selectedDuration = hours;
        hasSelectedSlot = false;
        RebuildTimeslotsAndParticipants();
    }

    internal void SelectSlot(PlayerProposalSlot slot)
    {
        selectedSlot = slot;
        hasSelectedSlot = true;
        RefreshCoreParticipantLabels();
        UpdateDetailInfo();
    }

    internal void ToggleExtraTarget(Character_Trainable chara)
    {
        if (chara == null) return;
        if (extraTargets.Contains(chara)) extraTargets.Remove(chara);
        else extraTargets.Add(chara);
        RebuildTimeslots();
        RefreshCoreParticipantLabels();
        UpdateDetailInfo();
    }

    internal List<Character_Trainable> GetProjectedParticipants()
    {
        var list = new List<Character_Trainable>();
        var player = scr_System_CampaignManager.current?.Player;
        if (player != null) list.Add(player);
        if (menu?.CurrentTarget != null) list.Add(menu.CurrentTarget);
        for (int i = 0; i < extraTargets.Count; i++)
            if (extraTargets[i] != null && !list.Contains(extraTargets[i])) list.Add(extraTargets[i]);
        return list;
    }

    void OnDurationDropdownChanged(int index)
    {
        if (index < 0 || index >= availableDurations.Count) return;
        SelectDuration(availableDurations[index]);
        menu?.ValidateAll();
    }

    void RebuildDurations(List<int> durations)
    {
        availableDurations.Clear();
        if (durations != null) availableDurations.AddRange(durations);
        if (dropdown_duration == null) return;

        var options = new List<string>(availableDurations.Count);
        for (int i = 0; i < availableDurations.Count; i++)
            options.Add(LocalizeDictionary.QueryThenParse("menu_activity_durationHours").Replace("$hours$", availableDurations[i].ToString()));

        dropdown_duration.ClearOptions();
        dropdown_duration.AddOptions(options);
        dropdown_duration.SetValueWithoutNotify(0);
        dropdown_duration.RefreshShownValue();
        dropdown_duration.interactable = availableDurations.Count > 1;
    }

    void RebuildTimeslotsAndParticipants()
    {
        RebuildTimeslots();
        RebuildParticipantsAndCandidates();
        UpdateDetailInfo();
    }

    void RebuildTimeslots()
    {
        ClearDynamicButtons(timeslotButtons);
        if (selectedProposal == null || rect_timeslots == null || prefab_slotButton == null) return;

        var player = scr_System_CampaignManager.current?.Player;
        var participants = GetProjectedParticipants();
        var slots = RecreationUtility.ComputeValidTimeslots(player, selectedProposal, participants, selectedDuration);

        bool keptPrevious = false;
        if (hasSelectedSlot)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].AbsStart == selectedSlot.AbsStart && slots[i].hours == selectedSlot.hours)
                {
                    selectedSlot = slots[i];
                    keptPrevious = true;
                    break;
                }
            }
        }
        if (!keptPrevious)
        {
            if (slots.Count > 0)
            {
                selectedSlot = slots[0];
                hasSelectedSlot = true;
            }
            else
            {
                hasSelectedSlot = false;
            }
        }

        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            var btn = Instantiate(prefab_slotButton);
            btn.SelfRect.SetParent(rect_timeslots, false);
            menu.RegisterBtn(btn, new Button_TimeslotOption(menu, this, btn, slot));
            string label = selectedProposal.isFixedTime
                ? LocalizeDictionary.QueryThenParse("menu_activity_fixedSlot").Replace("$time$", slot.Label)
                : slot.Label;
            btn.SetText(label);
            timeslotButtons.Add(btn);
        }

        if (empty_timeslots != null) empty_timeslots.gameObject.SetActive(slots.Count == 0);
    }

    void RebuildParticipantsAndCandidates()
    {
        ClearDynamicButtons(participantButtons);
        ClearDynamicButtons(candidateButtons);
        if (selectedProposal == null) return;

        var player = scr_System_CampaignManager.current?.Player;
        var target = menu?.CurrentTarget;
        if (player == null || target == null) return;

        var pPrefab = prefab_participantButton != null ? prefab_participantButton : prefab_slotButton;

        // Core participants (Player & Target) stay fixed in rect_participants
        if (rect_participants != null && pPrefab != null)
        {
            var core = new List<Character_Trainable>() { player, target };
            for (int i = 0; i < core.Count; i++)
            {
                var c = core[i];
                var btn = Instantiate(pPrefab);
                btn.SelfRect.SetParent(rect_participants, false);
                menu.RegisterBtn(btn, new Button_ParticipantChip(menu, this, btn, c));
                btn.SetText(c.FirstName);
                participantButtons.Add(btn);
            }
        }

        // Extra candidates stay in-place in rect_addCandidates and toggle on/off without moving rects
        if (rect_addCandidates != null && pPrefab != null)
        {
            var candidates = RecreationUtility.GetAddableCandidates(player, target, selectedProposal, GetProjectedParticipants());
            for (int i = 0; i < candidates.Count; i++)
            {
                var cand = candidates[i];
                var btn = Instantiate(pPrefab);
                btn.SelfRect.SetParent(rect_addCandidates, false);
                menu.RegisterBtn(btn, new Button_ToggleCandidate(menu, this, btn, cand));
                btn.SetText(cand.chara.FirstName);
                candidateButtons.Add(btn);
            }
        }

        RefreshCoreParticipantLabels();
    }

    void RefreshCoreParticipantLabels()
    {
        // Triggered on slot/extra-target change; Button_ParticipantChip / Button_ToggleCandidate also refresh during ValidateAll
        var player = scr_System_CampaignManager.current?.Player;
        var target = menu?.CurrentTarget;
        if (player == null || target == null || selectedProposal == null) return;

        var participants = GetProjectedParticipants();
        if (participantButtons.Count >= 2 && hasSelectedSlot)
        {
            var preview = RecreationUtility.EvaluateAcceptance(target, player, selectedProposal, selectedSlot, participants);
            string tag = LocalizeDictionary.QueryThenParse(preview.accepted ? "menu_activity_accept_yes" : "menu_activity_accept_no");
            participantButtons[1].SetText($"{target.FirstName} {tag}");
        }
        else if (participantButtons.Count >= 2)
        {
            participantButtons[1].SetText(target.FirstName);
        }
    }

    void UpdateDetailInfo()
    {
        if (selectedActivityInfo == null || selectedProposal == null) return;
        string timeStr = hasSelectedSlot
            ? selectedSlot.Label
            : LocalizeDictionary.QueryThenParse("menu_activity_noTimeslots");
        selectedActivityInfo.SetText($"{selectedProposal.venueName} | {timeStr}");
    }

    void ClearDynamicButtons(List<scr_SelectableText> list)
    {
        if (menu == null) { list.Clear(); return; }
        for (int i = 0; i < list.Count; i++)
            menu.UnregisterBtn(list[i]);
        list.Clear();
    }

    // ---------------- Button Validators ---------------- //

    class Button_ActivityOption : ButtonValidator, I_ButtonClickable
    {
        tab_activity tab;
        scr_SelectableText button;
        PlayerActivityProposal proposal;
        Color32 alert;

        public Button_ActivityOption(scr_menu_changeRel parent, tab_activity tab, scr_SelectableText button, PlayerActivityProposal proposal) : base(parent)
        {
            this.tab = tab;
            this.button = button;
            this.proposal = proposal;
            this.alert = scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color;
        }

        public override bool IsButtonValid()
        {
            I_ActivityBooking existingBooking = (I_ActivityBooking)proposal.existingSession ?? proposal.existingSoloBooking;
            if (existingBooking != null)
            {
                tooltip = $"{proposal.displayName}\n"
                    + LocalizeDictionary.QueryThenParse("ui_management_overview_activity_venue").Replace("$venue$", proposal.venueName)
                    + "\n" + existingBooking.Tooltip;
            }
            else
            {
                tooltip = $"{proposal.displayName}\n{proposal.venueName}";
                if (proposal.isFixedTime)
                    tooltip += $"\n{RecreationUtility.DescribeTime(proposal.fixedDay, proposal.fixedStartHour, proposal.fixedDay * 24 + proposal.fixedStartHour + proposal.fixedHours)}";
            }

            if (!proposal.isValid)
            {
                if (!string.IsNullOrEmpty(proposal.invalidReason))
                    tooltip += $"\n\n{Utility.WrapTextColor(proposal.invalidReason, alert)}";
                button.Toggle(false, false);
                return false;
            }

            bool isSelected = tab.selectedProposal == proposal;
            button.Toggle(true, isSelected);
            return true;
        }

        public void OnClickButton()
        {
            if (!proposal.isValid) return;
            tab.SelectProposal(proposal);
        }
    }

    class Button_TimeslotOption : ButtonValidator, I_ButtonClickable
    {
        tab_activity tab;
        scr_SelectableText button;
        PlayerProposalSlot slot;

        public Button_TimeslotOption(scr_menu_changeRel parent, tab_activity tab, scr_SelectableText button, PlayerProposalSlot slot) : base(parent)
        {
            this.tab = tab;
            this.button = button;
            this.slot = slot;
        }

        public override bool IsButtonValid()
        {
            bool isSelected = tab.hasSelectedSlot && tab.selectedSlot.AbsStart == slot.AbsStart && tab.selectedSlot.hours == slot.hours;
            button.Toggle(true, isSelected);
            return true;
        }

        public void OnClickButton()
        {
            tab.SelectSlot(slot);
        }
    }

    class Button_ParticipantChip : ButtonValidator, I_ButtonClickable
    {
        tab_activity tab;
        scr_SelectableText button;
        Character_Trainable chara;

        public Button_ParticipantChip(scr_menu_changeRel parent, tab_activity tab, scr_SelectableText button, Character_Trainable chara) : base(parent)
        {
            this.tab = tab;
            this.button = button;
            this.chara = chara;
        }

        public override bool IsButtonValid()
        {
            var player = scr_System_CampaignManager.current?.Player;
            tooltip = chara != null ? chara.FullName : "";
            if (chara != null && chara != player && tab.selectedProposal != null && tab.hasSelectedSlot)
            {
                var preview = RecreationUtility.EvaluateAcceptance(chara, player, tab.selectedProposal, tab.selectedSlot, tab.GetProjectedParticipants());
                tooltip += "\n" + LocalizeDictionary.QueryThenParse(preview.accepted ? "menu_activity_accept_yes" : "menu_activity_accept_no");
                if (preview.accepted && preview.becauseOfOther && preview.reasonChara != null)
                {
                    tooltip += "\n" + LocalizeDictionary.QueryThenParse("menu_activity_accept_reasonOther")
                        .Replace("$reason$", preview.reasonChara.FirstName);
                }
            }
            button.Toggle(true, true);
            return true;
        }

        public void OnClickButton() { }
    }

    class Button_ToggleCandidate : ButtonValidator, I_ButtonClickable
    {
        tab_activity tab;
        scr_SelectableText button;
        PlayerProposalCandidate candidate;
        Color32 alert;

        public Button_ToggleCandidate(scr_menu_changeRel parent, tab_activity tab, scr_SelectableText button, PlayerProposalCandidate candidate) : base(parent)
        {
            this.tab = tab;
            this.button = button;
            this.candidate = candidate;
            this.alert = scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color;
        }

        public override bool IsButtonValid()
        {
            var c = candidate.chara;
            bool isSelected = c != null && tab.extraTargets.Contains(c);
            tooltip = c != null ? c.FullName : "";

            if (!candidate.valid && !isSelected)
            {
                if (!string.IsNullOrEmpty(candidate.reason))
                    tooltip += $"\n\n{Utility.WrapTextColor(candidate.reason, alert)}";
                button.Toggle(false, false);
                return false;
            }

            // Re-check capacity when adding another participant
            if (!isSelected && tab.selectedProposal?.activity != null && tab.selectedProposal.activity.reserveCapacity > 0)
            {
                var participants = tab.GetProjectedParticipants();
                int count = participants.Count;
                if (tab.selectedProposal.existingSession != null)
                    count = System.Math.Max(count, tab.selectedProposal.existingSession.AttendingCount() + participants.Count - 1);
                if (count >= tab.selectedProposal.activity.reserveCapacity)
                {
                    tooltip += $"\n\n{Utility.WrapTextColor(LocalizeDictionary.QueryThenParse("menu_activity_invalid_full"), alert)}";
                    button.Toggle(false, false);
                    return false;
                }
            }

            if (isSelected && c != null && tab.selectedProposal != null && tab.hasSelectedSlot)
            {
                var player = scr_System_CampaignManager.current?.Player;
                var preview = RecreationUtility.EvaluateAcceptance(c, player, tab.selectedProposal, tab.selectedSlot, tab.GetProjectedParticipants());
                string tag = LocalizeDictionary.QueryThenParse(preview.accepted ? "menu_activity_accept_yes" : "menu_activity_accept_no");
                button.SetText($"{c.FirstName} {tag}");
                tooltip += "\n" + tag;
                if (preview.accepted && preview.becauseOfOther && preview.reasonChara != null)
                {
                    tooltip += "\n" + LocalizeDictionary.QueryThenParse("menu_activity_accept_reasonOther")
                        .Replace("$reason$", preview.reasonChara.FirstName);
                }
            }
            else if (c != null)
            {
                button.SetText(c.FirstName);
            }

            button.Toggle(true, isSelected);
            return true;
        }

        public void OnClickButton()
        {
            if (candidate.chara == null) return;
            bool isSelected = tab.extraTargets.Contains(candidate.chara);
            if (!isSelected && !candidate.valid) return;
            tab.ToggleExtraTarget(candidate.chara);
        }
    }

    class Button_ConfirmProposal : ButtonValidator, I_ButtonClickable
    {
        new scr_menu_changeRel parent;
        tab_activity tab;
        scr_SelectableText button;

        public Button_ConfirmProposal(scr_menu_changeRel parent, tab_activity tab, scr_SelectableText button) : base(parent)
        {
            this.parent = parent;
            this.tab = tab;
            this.button = button;
            this.noValidate = true;
        }

        public override bool IsButtonValid()
        {
            bool valid = tab.selectedProposal != null && tab.selectedProposal.isValid && tab.hasSelectedSlot && parent.CurrentTarget != null;
            if (!valid)
            {
                tooltip = LocalizeDictionary.QueryThenParse("menu_activity_noTimeslots");
                button.Toggle(false, false);
                return false;
            }

            var player = scr_System_CampaignManager.current?.Player;
            var participants = tab.GetProjectedParticipants();
            var mainPreview = RecreationUtility.EvaluateAcceptance(parent.CurrentTarget, player, tab.selectedProposal, tab.selectedSlot, participants);
            string status = LocalizeDictionary.QueryThenParse(mainPreview.accepted ? "menu_activity_accept_yes" : "menu_activity_accept_no");
            tooltip = $"{tab.selectedProposal.displayName} @ {tab.selectedProposal.venueName}\n{tab.selectedSlot.Label}\n{parent.CurrentTarget.FirstName}: {status}";
            button.Toggle(true, false);
            return true;
        }

        public void OnClickButton()
        {
            if (tab.selectedProposal == null || !tab.selectedProposal.isValid || !tab.hasSelectedSlot || parent.CurrentTarget == null)
                return;

            var player = scr_System_CampaignManager.current?.Player;
            if (player == null) return;

            var ev = RecreationUtility.BuildPlayerProposalEvent(player, parent.CurrentTarget, tab.extraTargets, tab.selectedProposal, tab.selectedSlot);
            if (ev == null) return;

            tab_dialogue.LaunchDialogueEvent(parent, ev, RecreationUtility.Event_PlayerProposeActivity, button.Text.text, "tab_activity");
        }
    }
}
