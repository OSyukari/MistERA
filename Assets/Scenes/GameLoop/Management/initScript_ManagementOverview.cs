using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

public class initScript_ManagementOverview : MonoBehaviour
{

    public TMP_Text managerNames, floorNames, factionResource, factionPopulation, factionPopMaintenance;
    public TMP_Text dailyReport;
    public RectTransform linkedFactionGrid;
    public scr_HoverableText prefab_factionEntry;
    public TMP_Text mealHours;

    public scr_Canvas_Management parent;

    public TMP_InputField nameInputField;
    bool nameInputFieldStopUpdate = false;
    public void OnFactionNameChange(string value)
    {
        if (nameInputFieldStopUpdate) return;
        if (this.m != null && this.nameInputField.interactable && m.FactionDisplayName != value)
        {
            m.FactionDisplayName = value;
        }
    }


    string factionPop, factionRes, factionPopTooltip, currentlyOutside;
    private void Awake()
    {
        factionPop = LocalizeDictionary.QueryThenParse("ui_management_topbar_population");
        factionRes = LocalizeDictionary.QueryThenParse("ui_management_topbar_resources");
        factionPopTooltip = LocalizeDictionary.QueryThenParse("ui_management_line_populationMaintenance");
        currentlyOutside = LocalizeDictionary.QueryThenParse("ui_management_line_currentlyOutside");
    }

    public RectTransform messageRect;
    public scr_HoverableText report_managementResult, report_tradeResults, report_productionResults, report_currentlyOutsideFaction;
    public scr_HoverableText prefab_miscMessageButton;
    /// <summary>Rect_Activities: one entry per activity of the faction (RecreationUtility.GetFactionActivities - name + start, tooltip = venue and details).</summary>
    public RectTransform activitiesRect;
    public scr_HoverableText prefab_activityEntry;

    Manageable m;
    public void Initialize(Manageable m)
    {

        this.m = m;
        List<string> managers = new List<string>();
        foreach (var i in m.Managers) managers.Add(i.FullName);
        managerNames.text = String.Join(", ", managers);

        nameInputFieldStopUpdate = true;
        nameInputField.text = m.FactionDisplayName;
        nameInputField.interactable = m.isManager(scr_System_CampaignManager.current.Player.RefID);
        nameInputFieldStopUpdate = false;


        // -----------------print daily report
        var report = m.DailyReport;
        if (!report.initialized) report.Initialize();

        var liveShortages = new List<string>();
        foreach (KeyValuePair<string, int> kvp in m.GetAvailableMaintenanceCost())
        {
            if (kvp.Value >= 0) continue;
            int required = -kvp.Value;
            int available = m.Inventory != null ? m.Inventory.GetItemCountByTag(kvp.Key) : 0;
            if (available < required)
            {
                string resName = LocalizeDictionary.QueryThenParse("tag_" + kvp.Key, LocalizeDictionary.QueryThenParse(kvp.Key));
                liveShortages.Add(LocalizeDictionary.QueryThenParse("msg_manageLiveShortage_entry")
                    .Replace("$resource$", resName)
                    .Replace("$stock$", available.ToString())
                    .Replace("$need$", required.ToString()));
            }
        }

        if (report.manageError)
        {
            report_managementResult.SetText(report.msg_manageFailure);
        }
        else if (liveShortages.Count > 0)
        {
            string shortageText = LocalizeDictionary.QueryThenParse("msg_manageLiveShortage")
                .Replace("$details$", String.Join(" | ", liveShortages));
            report_managementResult.SetText(Utility.WrapTextColor(shortageText, scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color));
        }
        else
        {
            report_managementResult.SetText(report.msg_manageSuccess);
        }

        string manageTooltip = String.Join("\n", report.manageLogs);
        if (liveShortages.Count > 0)
        {
            string liveLine = Utility.WrapTextColor(
                LocalizeDictionary.QueryThenParse("msg_manageLiveShortage").Replace("$details$", String.Join(" | ", liveShortages)),
                scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color);
            manageTooltip = string.IsNullOrEmpty(manageTooltip) ? liveLine : liveLine + "\n" + manageTooltip;
        }
        report_managementResult.SetExternalTooltip(manageTooltip);

        if (report.tradeError) report_tradeResults.SetText(report.msg_tradeFailure);
        else report_tradeResults.SetText(report.msg_tradeSuccess);
        report_tradeResults.SetExternalTooltip(String.Join("\n", report.tradeLogs) + report.InventoryLinkSummary()
            + (report.tradeWarnings.Count > 0 ? "\n" + Utility.WrapTextColor(String.Join("\n", report.tradeWarnings), scr_System_CentralControl.current.DisplaySetting.TextColor_conflict.Color) : ""));

        // -----------------print obligations (System 2 - salary/rent/fee/debt) report
        // Two kinds of content, kept in separate sections instead of interleaved per cadence: what actually
        // resolved (past tense, from every obligation's own last-resolution outcome - see
        // TradeManager.GetResolvedSummary/RecurringObligation.PrintOutcome) goes in one combined "收支变动"
        // section up front; what's still upcoming (live GetDueSummary/GetIncomingDueSummary preview) is
        // grouped per cadence below that, under a header with a days-until-next-resolution countdown.
        var obligationReportBlocks = FactionUtility.GetObligationReport(m, out var obligationsError);

        if (obligationsError) report_obligations.SetText(report.msg_paymentFailure);
        else report_obligations.SetText(report.msg_paymentSuccess);
        report_obligations.SetExternalTooltip(String.Join("\n\n", obligationReportBlocks));

        Utility.DestroyAllChildrenFrom(messageRect, 1);

        foreach (var misc in report.miscMessages)
        {
            var msg = Instantiate(prefab_miscMessageButton);
            msg.SetText(misc.messageTitle);
            msg.SetExternalTooltip(String.Join("\n", misc.tooltips));
            msg.SelfRect.SetParent(messageRect, false);
        }

       // others.text = String.Join("\n", report.miscMessages);
        // -----------------end

        // -----------------activities: queried live (the members' and today's world activities), not collected messages
        if (activitiesRect != null && prefab_activityEntry != null)
        {
            Utility.DestroyAllChildrenFrom(activitiesRect);
            var activities = RecreationUtility.GetFactionActivities(m);
            for (int i = 0; i < activities.Count; i++)
            {
                var entry = Instantiate(prefab_activityEntry);
                RecreationUtility.PrintFactionActivity(entry, activities[i]);
                entry.SelfRect.SetParent(activitiesRect, false);
            }
        }


        List<string> floors = new List<string>();
        //int prCount = 0, usedPRcount = 0;
        foreach (var i in m.ManagedRooms) 
        {
            var fl = i.Value.parentFloor;
            if (!floors.Contains(i.Value.parentFloor.displayName)) floors.Add(i.Value.parentFloor.displayName);

            /*
            if (i.Value.isRoomPrivate)
            {
                prCount++;
                if (m.RoomOwners(i.Key).Count > 0) usedPRcount++;
            }*/
        }
        floorNames.text = String.Join(", ",floors);

        factionPopulation.text = factionPop.Replace("$population$", m.ManagedChara.Count.ToString());


        List<string> s_chara = new List<string>();
        foreach (KeyValuePair<string, int> kvp in m.GetAvailableMaintenanceCost())
        {
            s_chara.Add(LocalizeDictionary.QueryThenParse("tag_" + kvp.Key) + " " + kvp.Value.ToString("+0;-#"));
        }
        if (s_chara.Count < 1) s_chara.Add(LocalizeDictionary.QueryThenParse("none"));
        string linkedLabel = m.InventoryPartners.Count > 0 ? LocalizeDictionary.QueryThenParse("faction_inventory_link_shared") + " · " : "";
        factionPopMaintenance.text = linkedLabel + factionPopTooltip.Replace("$costs$", String.Join(" | ", s_chara));


        List<string> values = new List<string>();
        FactionUtility.ParseMaintenanceCost(values, m.GetMaintenanceCost_Total);

        Utility.DestroyAllChildrenFrom( linkedFactionGrid);
        // commercial pact links only - decoupled from world/manual pathfinding connectivity
        if (m.CommercialPactFactions.Count < 1)
        {
            var c_name = Instantiate(prefab_factionEntry);
            c_name.SetText(LocalizeDictionary.QueryThenParse("none"));
            c_name.SelfRect.SetParent(this.linkedFactionGrid, false);
        }
        else
        {
            foreach (var connect in m.CommercialPactFactions)
            {
                var c_name = Instantiate(prefab_factionEntry);
                c_name.SetText(connect.FactionDisplayName);
                c_name.SelfRect.SetParent(this.linkedFactionGrid, false);
                c_name.SetExternalTooltip(LocalizeDictionary.QueryThenParse("ui_management_linkStatus_faction_tooltip").Replace("$mealhours$", connect.mealHours.Count < 1 ? "" : $"[ {String.Join(" ", connect.mealHours)} ]"));
            }
        }

        var popCount = 0;
        List<string> popCountTooltip = new List<string>();
        foreach(var c in m.ManagedChara_Members)
        {
            var room = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID);
            if (room != null && !m.ManagedRooms.ContainsKey(room.RefID))
            {
                string ownerName = room.FactionOwner?.FactionDisplayName ?? LocalizeDictionary.QueryThenParse("ui_management_overview_noOwner");
                popCountTooltip.Add(LocalizeDictionary.QueryThenParse("ui_management_overview_external")
                    .Replace("$name$",c.FirstName)
                    .Replace("$location$", $"{room.DisplayName} ({ownerName})"));
                popCount += 1;
            }
        }
        report_currentlyOutsideFaction.SetText(currentlyOutside.Replace("$count$", popCount.ToString()));
        report_currentlyOutsideFaction.SetExternalTooltip(String.Join("\n", popCountTooltip));

        // meal hours
        var mealnames = new List<string>();
        if (m.isPlayerFaction)
        {
            var chefnames = new List<string>();
            for (int i = 0; i < 24; i++)
            {
                chefnames.Clear();
                foreach (var c in m.ManagedChara)
                {
                    var setting = m.GetSchedule(c, i);
                    if (setting == null) continue;
                    if (chefnames.Contains(c.FirstName)) continue;
                    else if (setting.comIDs.Contains("com_furniture_mealPrep")) chefnames.Add(c.FirstName);
                }

                if (chefnames.Count > 0) mealnames.Add($"{i%12}{(i< 12 ? "AM" : "PM")} {String.Join(" ", chefnames)}");
            }
        }
        else
        {
            foreach (var hh in m.mealHours) mealnames.Add($"{hh%12}{(hh < 12? "AM":"PM")}");
        }

        mealHours.SetText(String.Join("     ", mealnames));

        report_productionResults.SetText(LocalizeDictionary.QueryThenParse("ui_management_overview_dailyProduction")
            .Replace("$count$", $"{m.DailyReport.productionLogs.Count}"));
        report_productionResults.SetExternalTooltip(String.Join("\n", m.DailyReport.productionLogs));


        //foreach (KeyValuePair<string, int> kvp in targetFaction.GetMaintenanceCost_Total) values.Add(kvp.Key + kvp.Value.ToString("+0;-#"));
        factionResource.text = factionRes.Replace("$resources$", String.Join(" | ", values));  // targetFaction.GetMaintenanceCost_Total

        activeHoursBegin.self_inputfield.text = $"{m.DayStartHour}";
        activeHoursEnd.self_inputfield.text = $"{m.DayEndHour}";

        _activeHours_init = true;

        RefreshActiveHours();

        activeHoursChange.SetText("");

        if (m.managedChilds.Count < 1) managedBabyRect.gameObject.SetActive(false);
        else
        {
            managedBabyRect.gameObject.SetActive(true);
            managedBabyList.SetText($"{m.managedChilds.Count}");

            var names = new List<string>();
            foreach (var i in m.managedChilds) names.Add(i.OvumName);

            managedBabyList.SetExternalTooltip(String.Join("\n", names));
        }
    }

    bool _activeHours_init = false;
    public scr_inputFieldLink activeHoursBegin, activeHoursEnd;
    public scr_HoverableText activeHoursCurrent, activeHoursChange;

    void OnEnable()
    {
        activeHoursChange.SetText("");
    }

    public void OnActiveHoursChanged()
    {
        if (!_activeHours_init) return;
        if (m == null) return;
        if (int.TryParse(activeHoursBegin.self_inputfield.text, out var begin) && int.TryParse(activeHoursEnd.self_inputfield.text, out var end))
        {
            if (m.SetActiveHours(begin, end))
            {
                activeHoursChange.SetText(LocalizeDictionary.QueryThenParse("management_faction_activeHours_updatenotice_new"));
            }
            else
            {
                activeHoursChange.SetText(LocalizeDictionary.QueryThenParse("management_faction_activeHours_updatenotice_invalidnumber"));
            }
        }
        else
        {
            activeHoursChange.SetText(LocalizeDictionary.QueryThenParse("management_faction_activeHours_updatenotice_invalidinput"));
        }
        RefreshActiveHours();
    }

    protected void RefreshActiveHours()
    {
        activeHoursCurrent.SetText(m.ActivityStateString);
    }

    public RectTransform managedBabyRect;
    public scr_HoverableText managedBabyList;

    public scr_HoverableText report_obligations;

}
