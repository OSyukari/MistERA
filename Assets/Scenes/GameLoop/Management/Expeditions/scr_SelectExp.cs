using UnityEngine;
using System;
using System.Collections.Generic;

public class scr_SelectExp : MonoBehaviour
{
    public scr_HoverableText expName, expDuration, expFeatures, expDescription;

    string duration, force, feature;
    DateTime time;
    void Start()
    {
        duration = LocalizeDictionary.QueryThenParse("ui_management_expeditionView_duration_base");
        force = LocalizeDictionary.QueryThenParse("ui_management_expeditionView_duration_force");
        feature = LocalizeDictionary.QueryThenParse("ui_management_expeditionView_features");
        time = new DateTime(1990, 01, 01);

        LoadExp(null);
    }

    public void LoadExp(ExpeditionInstance exp)
    {
        if (exp == null)
        {
            expName.SetText(" - ");
            expDescription.gameObject.SetActive(false);
            expDuration.gameObject.SetActive(false);
            expFeatures.gameObject.SetActive(false);
            return;
        }

        expName.SetText(exp.Base.DisplayName);

        expDescription.gameObject.SetActive(true);
        expDescription.SetText(exp.Base.DisplayCustomDescription);

        expDuration.gameObject.SetActive(true);
        expDuration.SetText(duration.Replace("$time$",$"{exp.Base.DurationHour}")+(exp.Base.HasStartHour ? $"\n{force.Replace("$time$", time.AddHours(exp.Base.ForceStartHour).ToShortTimeString())}" : ""));
        string formattedFeatures = ExpeditionUtility.FormatFeatureKeywords(exp.FeatureKeywords);
        bool showFeatures = !string.IsNullOrEmpty(formattedFeatures) || scr_System_CampaignManager.current.DebugMode;
        expFeatures.gameObject.SetActive(showFeatures);
        if (showFeatures)
        {
            expFeatures.SetText(string.IsNullOrEmpty(formattedFeatures)
                ? feature.Replace("$list$", LocalizeDictionary.QueryThenParse("none"))
                : feature.Replace("$list$", formattedFeatures));
        }

        if (scr_System_CampaignManager.current.DebugMode)
        {
            var allEvents = new List<string>();
            foreach(var ev in exp.AllEvents) allEvents.Add(ev.EventName);
            expFeatures.SetExternalTooltip(String.Join("\n", allEvents));
        }
    }


}
