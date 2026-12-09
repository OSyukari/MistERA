using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// Exports MasterList.ExplorationEvents + MasterList.TalkTopics + reverse command links
/// into Docs/TextAuthoring/Store/expevents.json for store_viewer.html.
/// </summary>
public static class TA_ExpEventStore
{
    public static string StorePath { get { return Path.Combine(TA_Store.Root, "expevents.json"); } }

    public static void Export()
    {
        try
        {
            var ml = scr_System_Serializer.current?.MasterList;
            if (ml == null || ml.ExplorationEvents == null) return;

            Directory.CreateDirectory(TA_Store.Root);

            var sourceFiles = ScanExpEventSourceFiles();
            var attachedByEvent = BuildAttachedCommandMap(ml);

            var talkTopicsObj = new JObject();
            if (ml.TalkTopics != null && ml.TalkTopics.List != null)
            {
                foreach (var tt in ml.TalkTopics.List)
                {
                    if (tt == null || string.IsNullOrEmpty(tt.id)) continue;
                    var moodsArr = new JArray();
                    if (tt.moods != null)
                    {
                        foreach (var m in tt.moods)
                        {
                            if (m == null || string.IsNullOrEmpty(m.mood)) continue;
                            moodsArr.Add(new JObject { ["mood"] = m.mood, ["weight"] = m.weight });
                        }
                    }
                    talkTopicsObj[tt.id] = new JObject
                    {
                        ["id"] = tt.id,
                        ["displayNameKey"] = tt.displayName ?? "",
                        ["displayName"] = string.IsNullOrEmpty(tt.displayName) ? tt.id : LocalizeDictionary.QueryThenParse(tt.displayName),
                        ["subjectTags"] = new JArray(tt.subjectTags ?? new List<string>()),
                        ["moods"] = moodsArr,
                        ["durationOverride"] = tt.durationOverride
                    };
                }
            }

            var eventsArr = new JArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ev in ml.ExplorationEvents.list)
            {
                if (ev == null || string.IsNullOrEmpty(ev.eventID) || !seen.Add(ev.eventID)) continue;

                var evObj = new JObject
                {
                    ["eventID"] = ev.eventID,
                    ["eventName"] = ev.EventName ?? ev.eventID,
                    ["sourceFile"] = sourceFiles.TryGetValue(ev.eventID, out var sf) ? sf : "",
                    ["baseWeight"] = ev.baseWeight,
                    ["durationMinutes"] = ev.DurationMinutes,
                    ["cooldownHours"] = ev.cooldownHours,
                    ["tags"] = new JArray(ev.tags ?? new List<string>()),
                    ["attachedCommands"] = attachedByEvent.TryGetValue(ev.eventID, out var cmds) ? cmds : new JArray()
                };

                var outcomesArr = new JArray();
                if (ev.possibleResults != null)
                {
                    for (int i = 0; i < ev.possibleResults.Count; i++)
                    {
                        var r = ev.possibleResults[i];
                        if (r == null) continue;
                        outcomesArr.Add(SerializeOutcome(r, i));
                    }
                }
                evObj["outcomes"] = outcomesArr;
                eventsArr.Add(evObj);
            }

            var root = new JObject
            {
                ["savedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ["talkTopics"] = talkTopicsObj,
                ["events"] = eventsArr
            };

            File.WriteAllText(StorePath, root.ToString(Formatting.Indented), new UTF8Encoding(false));
        }
        catch (Exception e)
        {
            Debug.LogWarning("TA_ExpEventStore: export failed: " + e.Message);
        }
    }

    static JObject SerializeOutcome(ExpResults r, int index)
    {
        var o = new JObject
        {
            ["index"] = index,
            ["baseWeight"] = r.baseWeight,
            ["resultTextKey"] = r.resultText ?? "",
            ["resultText"] = string.IsNullOrEmpty(r.resultText) ? "" : LocalizeDictionary.QueryThenParse(r.resultText),
            ["logCharaMemory"] = r.logCharaMemory,
            ["eventID"] = r.eventID ?? "",
            ["eventMode"] = r.EffectiveEventMode.ToString(),
            ["resultsCharacters"] = SummarizeCharaResults(r.results_characters),
            ["resultsFactionsCount"] = r.results_factions != null ? r.results_factions.Count : 0
        };

        if (r.talkTopic != null && !string.IsNullOrEmpty(r.talkTopic.topicID))
            o["talkTopic"] = SerializeTalkTopicRef(r.talkTopic);

        if (r.skillCheck != null)
        {
            var sc = r.skillCheck;
            var scObj = new JObject
            {
                ["baseD20Check"] = sc.baseD20Check,
                ["skillIDs"] = new JArray(sc.skillIDs ?? new List<string>()),
                ["skillTags"] = new JArray(sc.skillTags ?? new List<string>())
            };
            if (sc.onSuccess != null) scObj["onSuccess"] = SerializeSubOutcome(sc.onSuccess);
            if (sc.onFailure != null) scObj["onFailure"] = SerializeSubOutcome(sc.onFailure);
            o["skillCheck"] = scObj;
        }

        return o;
    }

    static JObject SerializeSubOutcome(ExpResult_Outcome sub)
    {
        var o = new JObject
        {
            ["resultTextKey"] = sub.resultText ?? "",
            ["resultText"] = string.IsNullOrEmpty(sub.resultText) ? "" : LocalizeDictionary.QueryThenParse(sub.resultText),
            ["resultsCharacters"] = SummarizeCharaResults(sub.results_characters)
        };
        if (sub.talkTopic != null && !string.IsNullOrEmpty(sub.talkTopic.topicID))
            o["talkTopic"] = SerializeTalkTopicRef(sub.talkTopic);
        return o;
    }

    static JObject SerializeTalkTopicRef(ExpResult_TalkTopic tt)
    {
        var o = new JObject
        {
            ["topicID"] = tt.topicID ?? "",
            ["moodOverride"] = tt.moodOverride ?? "",
            ["trackCoActors"] = tt.trackCoActors
        };
        if (tt.contextStrings != null && tt.contextStrings.Count > 0)
            o["contextStrings"] = JObject.FromObject(tt.contextStrings);
        return o;
    }

    static JArray SummarizeCharaResults(List<Result_Character> list)
    {
        var arr = new JArray();
        if (list == null) return arr;
        foreach (var rc in list)
        {
            if (rc?.entry_results == null) continue;
            var er = rc.entry_results;
            var obj = new JObject { ["type"] = er.type.ToString() };
            if (!string.IsNullOrEmpty(er.value)) obj["value"] = er.value;
            arr.Add(obj);
        }
        return arr;
    }

    static Dictionary<string, JArray> BuildAttachedCommandMap(MasterList ml)
    {
        var map = new Dictionary<string, JArray>(StringComparer.Ordinal);
        if (ml.COMs == null || ml.COMs.LIST == null) return map;

        void Register(COM com, COM.COM_ExpEventConfig cfg, int variantIndex)
        {
            if (com == null || cfg == null) return;
            string unit = TA_CommandDocBuilder.UnitName(TA_CommandDocBuilder.UnitID(com));
            string displayName = com.DisplayName();
            string itemID = com.generatorItemID ?? "";

            void AddPool(List<string> ids, string poolName)
            {
                if (ids == null) return;
                foreach (var id in ids)
                {
                    if (string.IsNullOrEmpty(id)) continue;
                    if (!map.TryGetValue(id, out var arr))
                    {
                        arr = new JArray();
                        map[id] = arr;
                    }
                    var rec = new JObject
                    {
                        ["commandID"] = com.ID,
                        ["unit"] = unit,
                        ["displayName"] = displayName,
                        ["triggerChance"] = cfg.triggerChance,
                        ["allowOnFailure"] = cfg.allowOnFailure,
                        ["pool"] = poolName
                    };
                    if (!string.IsNullOrEmpty(itemID)) rec["itemID"] = itemID;
                    if (variantIndex >= 0) rec["variant"] = variantIndex;
                    arr.Add(rec);
                }
            }

            AddPool(cfg.expEventIDs, "success");
            AddPool(cfg.expEventIDs_onFailure, "failure");
        }

        foreach (var com in ml.COMs.LIST)
        {
            if (com == null) continue;
            if (com.expEventConfig != null) Register(com, com.expEventConfig, -1);
            if (com.variants != null)
            {
                for (int i = 0; i < com.variants.Count; i++)
                {
                    if (com.variants[i]?.expEventConfig != null)
                        Register(com, com.variants[i].expEventConfig, i);
                }
            }
        }

        return map;
    }

    static Dictionary<string, string> ScanExpEventSourceFiles()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        string dataRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data"));
        if (!Directory.Exists(dataRoot)) return map;

        foreach (var file in Directory.GetFiles(dataRoot, "*.json", SearchOption.AllDirectories))
        {
            if (file.EndsWith("_loc.json", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                string text = File.ReadAllText(file);
                if (text.IndexOf("ExplorationEvents", StringComparison.Ordinal) < 0) continue;
                var jo = JObject.Parse(text);
                var list = jo["ExplorationEvents"]?["list"] as JArray;
                if (list == null) continue;
                string rel = "Data/" + file.Substring(dataRoot.Length + 1).Replace('\\', '/');
                foreach (var item in list)
                {
                    var id = (string)item["eventID"];
                    if (!string.IsNullOrEmpty(id)) map[id] = rel;
                }
            }
            catch { }
        }
        return map;
    }

    /// <summary>Serializes a COM's expEventConfig (including variants and generated item members) for Command snapshots.</summary>
    public static JObject BuildCommandExpEventMetadata(COM com)
    {
        if (com == null) return null;
        var root = new JObject();
        bool any = false;

        if (com.expEventConfig != null && HasAnyIDs(com.expEventConfig))
        {
            root["expEventIDs"] = new JArray(com.expEventConfig.expEventIDs ?? new List<string>());
            root["expEventIDs_onFailure"] = new JArray(com.expEventConfig.expEventIDs_onFailure ?? new List<string>());
            root["triggerChance"] = com.expEventConfig.triggerChance;
            root["allowOnFailure"] = com.expEventConfig.allowOnFailure;
            any = true;
        }

        if (com.variants != null)
        {
            var varsArr = new JArray();
            for (int i = 0; i < com.variants.Count; i++)
            {
                var vc = com.variants[i]?.expEventConfig;
                if (vc == null || !HasAnyIDs(vc)) continue;
                varsArr.Add(new JObject
                {
                    ["variant"] = i,
                    ["expEventIDs"] = new JArray(vc.expEventIDs ?? new List<string>()),
                    ["expEventIDs_onFailure"] = new JArray(vc.expEventIDs_onFailure ?? new List<string>()),
                    ["triggerChance"] = vc.triggerChance,
                    ["allowOnFailure"] = vc.allowOnFailure
                });
            }
            if (varsArr.Count > 0) { root["variants"] = varsArr; any = true; }
        }

        if (com.childCOMs != null && com.childCOMs.Count > 0)
        {
            var membersArr = new JArray();
            foreach (var child in com.childCOMs)
            {
                if (child?.expEventConfig == null || !HasAnyIDs(child.expEventConfig)) continue;
                membersArr.Add(new JObject
                {
                    ["commandID"] = child.ID,
                    ["itemID"] = child.generatorItemID ?? "",
                    ["displayName"] = child.DisplayName(),
                    ["expEventIDs"] = new JArray(child.expEventConfig.expEventIDs ?? new List<string>()),
                    ["expEventIDs_onFailure"] = new JArray(child.expEventConfig.expEventIDs_onFailure ?? new List<string>()),
                    ["triggerChance"] = child.expEventConfig.triggerChance,
                    ["allowOnFailure"] = child.expEventConfig.allowOnFailure
                });
            }
            if (membersArr.Count > 0) { root["itemMembers"] = membersArr; any = true; }
        }

        return any ? root : null;
    }

    static bool HasAnyIDs(COM.COM_ExpEventConfig cfg)
    {
        return (cfg.expEventIDs != null && cfg.expEventIDs.Count > 0)
            || (cfg.expEventIDs_onFailure != null && cfg.expEventIDs_onFailure.Count > 0);
    }
}
