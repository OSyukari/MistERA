using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class ExperienceLog
{
    public static string FormatBarChange(double delta)
    {
        // Fractional caps can leave less than a hundredth. Never show a signed zero.
        if (delta == 0) return "";
        if (Math.Abs(delta) < 0.01) return (delta > 0 ? "+" : "") + delta.ToString("G2");
        return delta.ToString("+0.##;-0.##");
    }

    [JsonIgnore]
    public bool isPlayerLog
    {
        get
        {
            return RightAlign.ContainsKey(0)
                || StatLog.ContainsKey(0) || ExpLog.ContainsKey(0) ||
                //RelationLog.ContainsKey(0) || 
                MessageLog.ContainsKey(0) || climaxMessage.ContainsKey(0);
        }
    }
    [JsonIgnore] public bool leftAlignOverride = false;

    public bool finalized = false;

    public List<int> relevantActorRefs = new List<int>();

    [JsonIgnore] public ExperienceLog numericSink;
    // Called after narration is rendered, but before numeric output and clearing.
    [JsonIgnore] internal Action<ExperienceLog, DescriptionCollector> presentationObserver;

    internal void CopyNumericTo(ExperienceLog destination)
    {
        destination.AddRelevantChara(relevantActorRefs);
        foreach (var actor in ExpLog)
            foreach (var entry in actor.Value) destination.AddExperience(actor.Key, entry.Key, entry.Value);
        foreach (var actor in StatLog)
            foreach (var entry in actor.Value) destination.AddStats(actor.Key, entry.Key, entry.Value);
        foreach (var source in RelationLog)
            foreach (var target in source.Value)
                foreach (var entry in target.Value) destination.AddRelations(source.Key, target.Key, entry.Key, (float)entry.Value);
    }

    /// <summary>Moves presentation deltas only; grants have already happened at their original call sites.</summary>
    public void TransferNumericTo(ExperienceLog destination)
    {
        if (destination == null || destination == this) return;
        destination.leftAlignOverride |= leftAlignOverride;
        destination.AddRelevantChara(relevantActorRefs);
        foreach (var actor in RightAlign) destination.RightAlign[actor.Key] = actor.Value;
        foreach (var actor in ExpLog)
            foreach (var entry in actor.Value) destination.AddExperience(actor.Key, entry.Key, entry.Value);
        foreach (var actor in StatLog)
            foreach (var entry in actor.Value) destination.AddStats(actor.Key, entry.Key, entry.Value);
        foreach (var source in RelationLog)
            foreach (var target in source.Value)
                foreach (var entry in target.Value) destination.AddRelations(source.Key, target.Key, entry.Key, (float)entry.Value);
        ExpLog.Clear();
        StatLog.Clear();
        RelationLog.Clear();
    }

    public void Finalize(out DescriptionCollector desc, bool printMessage = true, bool printClimax = true, bool printStats = true)
    {
        using var duelTiming = EraDuelTiming.Measure(EraDuelTiming.Phase.Experience);
        TransferNumericTo(numericSink);
        desc = new DescriptionCollector();

        if (printMessage)
        {
            var msg = PrintContent_Messages();
            if (msg.Length > 0)
            {
                desc.message += $"{(desc.message.Length > 0 ? "\n" : "")}{msg}";
            }
        }
        if (printClimax)
        {
            var climax = PrintContent_Climax();
            if (climax.Length > 0)
            {
                desc.message += $"{(desc.message.Length > 0 ? "\n" : "")}{climax}";
            }
        }
        presentationObserver?.Invoke(this, desc);
        if (printStats)
        {
            var stats = PrintContent_Stats();
            if (stats.Length > 0) desc.message += $"{(desc.message.Length > 0 ? "\n" : "")}{stats}";
            var npcRelTooltip = PrintContent_NpcRelationsTooltip();
            if (npcRelTooltip.Length > 0)
                desc.tooltip = string.IsNullOrEmpty(desc.tooltip) ? npcRelTooltip : $"{desc.tooltip}\n{npcRelTooltip}";
        }

        desc.message_excludeRelated = desc.message;

        desc.LoadActors(this.relevantActorRefs);
        Clear();

        if (desc.message.Length < 1) desc = null;
        return;
    }

    public void AddRelevantChara(List<int> list)
    {
        foreach (var i in list) if (!relevantActorRefs.Contains(i)) relevantActorRefs.Add(i);
    }

    public bool VisibleTo(Character_Trainable c)
    {
        if (c == null) return true;
        return relevantActorRefs.Contains(c.RefID);
    }

    protected SortedDictionary<int, bool> RightAlign = new SortedDictionary<int, bool>();
    protected SortedDictionary<int, Dictionary<string, double>> StatLog = new SortedDictionary<int, Dictionary<string, double>>();
    protected SortedDictionary<int, Dictionary<string, float>> ExpLog = new SortedDictionary<int, Dictionary<string, float>>();
    protected SortedDictionary<int, SortedDictionary<int, Dictionary<RelationshipScoreType, double>>> RelationLog = new SortedDictionary<int, SortedDictionary<int, Dictionary<RelationshipScoreType, double>>>();
    protected SortedDictionary<int, List<string>> MessageLog = new SortedDictionary<int, List<string>>();
    protected SortedDictionary<int, string> climaxMessage = new SortedDictionary<int, string>();

    [JsonIgnore]
    public bool HasNonNumericMessages => MessageLog.Values.Any(messages => messages.Any(message => !string.IsNullOrEmpty(message)))
        || climaxMessage.Values.Any(message => !string.IsNullOrEmpty(message));

    /// <summary>Copies raw deltas and messages without finalizing or sharing mutable collections.</summary>
    public void Accumulate(ExperienceLog source)
    {
        if (source == this) return;
        leftAlignOverride |= source.leftAlignOverride;
        AddRelevantChara(source.relevantActorRefs);
        foreach (var actor in source.RightAlign) RightAlign[actor.Key] = source.leftAlignOverride ? false : actor.Value;
        foreach (var actor in source.ExpLog)
            foreach (var entry in actor.Value) AddExperience(actor.Key, entry.Key, entry.Value);
        foreach (var actor in source.StatLog)
            foreach (var entry in actor.Value) AddStats(actor.Key, entry.Key, entry.Value);
        foreach (var actor in source.RelationLog)
            foreach (var target in actor.Value)
                foreach (var entry in target.Value) AddRelations(actor.Key, target.Key, entry.Key, (float)entry.Value);
        foreach (var actor in source.MessageLog)
            foreach (var message in actor.Value) AddMessage(actor.Key, message);
        foreach (var actor in source.climaxMessage) AppendClimaxMSG(actor.Key, actor.Value);
    }

    public ExperienceLog()
    {

    }

    public void ClearClimaxMessage()
    {
        climaxMessage.Clear();
        MessageLog.Clear();
    }

    public void AppendClimaxMSG(int chararef, string msg)
    {
        AddChara(chararef);
        if (!climaxMessage.ContainsKey(chararef)) climaxMessage[chararef] = msg;
        else climaxMessage[chararef] += msg;
    }

    public void PrependClimaxMSG(int chararef, string msg)
    {
        AddChara(chararef);
        if (!climaxMessage.ContainsKey(chararef)) climaxMessage[chararef] = msg.Replace("/$append$", "");
        else climaxMessage[chararef] = msg.Replace("$append$", climaxMessage[chararef]);
    }

    public bool GetRightAlign(int chararef)
    {
        if (this.RightAlign.TryGetValue(chararef, out bool result)) return result;
        return true;
    }
    public void AddChara(int charaRef)
    {
        if (!this.relevantActorRefs.Contains(charaRef)) this.relevantActorRefs.Add(charaRef);
        if (!this.RightAlign.ContainsKey(charaRef)) this.RightAlign.Add(charaRef, charaRef == 0 ? false : true);
    }

    public void AddExperience(int charaRef, string expID, float count)
    {
        AddChara(charaRef);
        // Debug.Log("EVP Explog, adding experiences "+expID);
        if (!this.ExpLog.ContainsKey(charaRef)) ExpLog.Add(charaRef, new Dictionary<string, float>());

        if (ExpLog[charaRef].ContainsKey(expID)) ExpLog[charaRef][expID] += count;
        else ExpLog[charaRef].Add(expID, count);
    }

    /// <summary>
    /// Logs relation change from an NPC toward any target character (PC or NPC), keyed by target so each
    /// relationship change is displayed with its target name.
    /// </summary>
    public void AddRelations(int sourceCharaRef, int targetCharaRef, RelationshipScoreType relID, float count)
    {
        AddChara(sourceCharaRef);
        AddChara(targetCharaRef);
        if (sourceCharaRef == targetCharaRef) return;
        int playerRef = scr_System_CampaignManager.current.Player.RefID;
        if (sourceCharaRef == playerRef) return;

        if (!this.RelationLog.TryGetValue(sourceCharaRef, out var byTarget))
        {
            byTarget = new SortedDictionary<int, Dictionary<RelationshipScoreType, double>>();
            this.RelationLog.Add(sourceCharaRef, byTarget);
        }
        if (!byTarget.TryGetValue(targetCharaRef, out var scores))
        {
            scores = new Dictionary<RelationshipScoreType, double>();
            byTarget.Add(targetCharaRef, scores);
        }
        if (scores.ContainsKey(relID)) scores[relID] += count;
        else scores.Add(relID, count);
    }

    public void AddMessage(int charaRef, string message)
    {
        AddChara(charaRef);
        if (!this.MessageLog.ContainsKey(charaRef)) MessageLog.Add(charaRef, new List<string>() { message });
        else this.MessageLog[charaRef].Add(message);
    }

    public void AddStats(int charaRef, string statID, double count)
    {
        AddChara(charaRef);
        //Debug.Log("EVP Explog, adding stat");
        if (!this.StatLog.ContainsKey(charaRef)) StatLog.Add(charaRef, new Dictionary<string, double>());

        if (StatLog[charaRef].ContainsKey(statID)) StatLog[charaRef][statID] += count;
        else StatLog[charaRef].Add(statID, count);
    }

    public void MergeWith(ExperienceLog log, bool shorten)
    {
        Debug.LogError("DO NOT USE THIS");
        /*
         EXP PRINT ITSELF, THEN THECK LOG VISIBILITY, TREAT AS DESCCOLLECTOR         
         */

        leftAlignOverride = leftAlignOverride || log.leftAlignOverride;

        this.AddRelevantChara(log.relevantActorRefs);

        foreach (KeyValuePair<int, bool> kvp in log.RightAlign)
        {
            this.RightAlign[kvp.Key] = log.leftAlignOverride ? false : kvp.Value;
        }

        if (!shorten)
        {
            foreach (KeyValuePair<int, Dictionary<string, float>> kvp in log.ExpLog)
            {
                if (!this.ExpLog.ContainsKey(kvp.Key)) ExpLog.Add(kvp.Key, kvp.Value);
                else
                {

                    foreach (KeyValuePair<string, float> kkvp in kvp.Value)
                    {
                        if (!this.ExpLog[kvp.Key].ContainsKey(kkvp.Key)) this.ExpLog[kvp.Key].Add(kkvp.Key, kkvp.Value);
                        else this.ExpLog[kvp.Key][kkvp.Key] += kkvp.Value;
                    }
                }
            }

            /*
            foreach (KeyValuePair<int, Dictionary<int, int>> kvp in log.RelationLog)
            {
                if (!this.RelationLog.ContainsKey(kvp.Key)) RelationLog.Add(kvp.Key, kvp.Value);
                else
                {

                    foreach (KeyValuePair<int, int> kkvp in kvp.Value)
                    {
                        if (!this.RelationLog[kvp.Key].ContainsKey(kkvp.Key)) this.RelationLog[kvp.Key].Add(kkvp.Key, kkvp.Value);
                        else this.RelationLog[kvp.Key][kkvp.Key] += kkvp.Value;
                    }
                }
            }*/

            foreach (KeyValuePair<int, Dictionary<string, double>> kvp in log.StatLog)
            {
                if (!this.StatLog.ContainsKey(kvp.Key)) StatLog.Add(kvp.Key, kvp.Value);
                else
                {
                    foreach (KeyValuePair<string, double> kkvp in kvp.Value)
                    {
                        if (!this.StatLog[kvp.Key].ContainsKey(kkvp.Key)) this.StatLog[kvp.Key].Add(kkvp.Key, kkvp.Value);
                        else this.StatLog[kvp.Key][kkvp.Key] += kkvp.Value;
                    }
                }
            }
        }

        foreach (KeyValuePair<int, List<string>> kvp in log.MessageLog)
        {
            if (!this.MessageLog.ContainsKey(kvp.Key)) MessageLog.Add(kvp.Key, kvp.Value);
            else MessageLog[kvp.Key].AddRange(kvp.Value);
            MessageLog[kvp.Key].RemoveAll(x => x.Length < 1);
        }
        foreach (KeyValuePair<int, string> kvp in log.climaxMessage)
        {
            if (kvp.Value.Length < 1) continue;
            climaxMessage[kvp.Key] = kvp.Value;
        }
    }

    public void Clear()
    {
        leftAlignOverride = false;
        RightAlign.Clear();
        //bool clearedBeforePrint = false;
        //foreach (KeyValuePair<int, Dictionary<string, int>> kvp in ExpLog) kvp.Value.Clear();
        ExpLog.Clear();

        //if(clearedBeforePrint) Debug.LogError("EVP Explog cleared before print ? ");

        RelationLog.Clear();
        climaxMessage.Clear();
        StatLog.Clear();

        MessageLog.Clear();

        relevantActorRefs.Clear();
        finalized = false;
    }

    public string PrintContent_Stats()
    {

        // Debug.Log("EVP Explog, print");
        int playerRef = scr_System_CampaignManager.current.Player.RefID;
        List<string> lines = new List<string>();
        List<int> keys = new List<int>();
        keys.AddRange(StatLog.Keys);
        keys.AddRange(RelationLog.Keys);
        keys.AddRange(ExpLog.Keys);
        Utility.DistinctInPlace(keys);

        foreach (var key in keys)
        {
            string s = scr_System_CampaignManager.current.FindInstanceByID(key).FirstName + ": ";
            bool hasvalue = false;
            if (StatLog.TryGetValue(key, out var kvp_refID) && kvp_refID.Values.Count > 0)
            {
                foreach (var kvp in kvp_refID)
                {
                    if (kvp.Value != 0)
                    {
                        hasvalue = true;
                        bool bar = kvp.Key == "stats_derived_extended_hp" || kvp.Key == "stats_derived_extended_mp" ||
                                   kvp.Key == "stats_derived_extended_energy" || kvp.Key == "stats_derived_extended_stamina";
                        var format = (kvp.Key.StartsWith("relationship_", StringComparison.Ordinal) || kvp.Key.StartsWith("stats_base_", StringComparison.Ordinal)) ? "+0.##;-0.##" : "+0.#;-0.#";
                        s += LocalizeDictionary.QueryThenParse(kvp.Key) + (bar ? FormatBarChange(kvp.Value) : kvp.Value.ToString(format)) + " ";
                    }
                }
            }
            if (RelationLog.TryGetValue(key, out var relByTarget) && relByTarget.TryGetValue(playerRef, out var playerScores))
            {
                foreach (var scoreKvp in playerScores)
                {
                    if (scoreKvp.Value == 0) continue;
                    hasvalue = true;
                    var relIDStr = $"relationship_{scoreKvp.Key.ToString().ToLower()}";
                    s += LocalizeDictionary.QueryThenParse(relIDStr) + scoreKvp.Value.ToString("+0.##;-0.##") + " ";
                }
            }
            if (ExpLog.TryGetValue(key, out var kvp_refID2) && kvp_refID2.Values.Count > 0)
            {
                foreach (var kvp in kvp_refID2)
                {
                    if (kvp.Value != 0)
                    {
                        hasvalue = true;
                        s += "" + LocalizeDictionary.QueryThenParse(kvp.Key) + "" + kvp.Value.ToString("+0.#;-0.#") + " ";
                    }
                }
            }
            if (!hasvalue) continue;
            s = Utility.WrapTextColor(s, scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color);
            lines.Add(s);
        }
        if (lines.Count < 1) return "";
        return $"{String.Join('\n', lines.ToArray())}";
    }

    public string PrintContent_NpcRelationsTooltip()
    {
        if (RelationLog.Count == 0) return "";
        int playerRef = scr_System_CampaignManager.current.Player.RefID;
        List<string> lines = new List<string>();
        foreach (var sourceKvp in RelationLog)
        {
            var sourceChara = scr_System_CampaignManager.current.FindInstanceByID(sourceKvp.Key);
            string sourceName = sourceChara != null ? sourceChara.FirstName : $"#{sourceKvp.Key}";
            string s = sourceName + ": ";
            bool hasValue = false;
            foreach (var targetKvp in sourceKvp.Value)
            {
                if (targetKvp.Key == playerRef) continue;
                var targetChara = scr_System_CampaignManager.current.FindInstanceByID(targetKvp.Key);
                string targetName = targetChara != null ? targetChara.FirstName : $"#{targetKvp.Key}";
                string targetEntry = "";
                foreach (var scoreKvp in targetKvp.Value)
                {
                    if (scoreKvp.Value == 0) continue;
                    var relIDStr = $"relationship_{scoreKvp.Key.ToString().ToLower()}";
                    targetEntry += LocalizeDictionary.QueryThenParse(relIDStr) + scoreKvp.Value.ToString("+0.##;-0.##") + " ";
                }
                if (targetEntry.Length > 0)
                {
                    hasValue = true;
                    s += $"{targetName} {targetEntry}";
                }
            }
            if (hasValue) lines.Add(s.TrimEnd());
        }
        return String.Join("\n", lines);
    }
    /*
    public string PrintContent_Relations()
    {
        // Debug.Log("EVP Explog, print");
        List<string> lines = new List<string>();
        // Only player character related relationship increase is logged
        foreach (var kvp_refID in RelationLog)
        {
            if (kvp_refID.Value.Count > 0)
            {
                string s = scr_System_CampaignManager.current.FindInstanceByID(kvp_refID.Key).FirstName + ": ";
                foreach (var kvp in kvp_refID.Value) if (kvp.Value != 0 || kvp_refID.Value.Count < 2) s += "" + LocalizeDictionary.QueryThenParse("relationship_" + ((RelationshipScoreType)kvp.Key).ToString().ToLower()) + "" + kvp.Value.ToString("+0;-#") + " ";
                if (s.Length < 1) continue;

                s = Utility.WrapTextColor(s, scr_System_CentralControl.current.DisplaySetting.TextColor_disabled.Color);
                lines.Add(RightAlign[kvp_refID.Key] ? $"<align=\"right\">{s}</align>" : s);
            }
        }
        return String.Join('\n', lines.ToArray());
    }*/
    public string PrintContent_Messages()
    {
        // Debug.Log("EVP Explog, print");
        List<string> lines = new List<string>();
        List<int> keys = MessageLog.Keys.ToList();
        foreach (var key in keys)
        {
            if (MessageLog.TryGetValue(key, out var kvp_refID) && kvp_refID.Count > 0)
            {
                //string s = !leftAlignOverride && RightAlign[key] ? $"<align=\"right\">{String.Join("</align>\n<align=\"right\">", kvp_refID)}</align>" : String.Join("\n", kvp_refID);
                string s =  String.Join("\n", kvp_refID);
                if (s.Length < 1) continue;
                lines.Add(s);
            }
            //Debug.Log($"FlushLogMessage {kvp_refID.Key} {RightAlign[kvp_refID.Key]} {String.Join("||", kvp_refID.Value)}");

        }
        return String.Join('\n', lines.ToArray());
    }
    public string PrintContent_Climax()
    {
        // Debug.Log("EVP Explog, print");
        List<string> lines = new List<string>();
        List<int> keys = climaxMessage.Keys.ToList();
        foreach (var key in keys)
        {
            if (climaxMessage.TryGetValue(key, out var kvp_refID) && kvp_refID.Length > 0)
            {
                string s = String.Join("\n", kvp_refID);
                if (s.Length < 1) continue;
                lines.Add(s);
            }
            //Debug.Log($"FlushLogMessage {kvp_refID.Key} {RightAlign[kvp_refID.Key]} {String.Join("||", kvp_refID.Value)}");

        }
        return String.Join('\n', lines.ToArray());
    }

}
