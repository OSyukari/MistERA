using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Shared execution helpers for ExpEvents / ExpResults used by both Expeditions (Job_Expedition)
/// and abstract-behavior Commands (ActionPackage.Execution).
/// </summary>
public static class ExpEventRunner
{
    public struct InlineResolution
    {
        public string outcomeText;
        public string checkTooltip;
        public List<Result_Character> extraCharaResults;
        public ExpResult_TalkTopic effectiveTalkTopic;
    }

    /// <summary>
    /// Evaluates an optional inline ExpResult_SkillCheck and resolves the effective outcome text,
    /// extra character results, and talk-topic config.
    /// </summary>
    public static InlineResolution EvaluateInline(ExpResults result, List<Character_Trainable> actors)
    {
        var res = new InlineResolution
        {
            outcomeText = "",
            checkTooltip = "",
            extraCharaResults = null,
            effectiveTalkTopic = result?.talkTopic
        };

        if (result == null || result.skillCheck == null || actors == null || actors.Count == 0)
            return res;

        var sc = result.skillCheck;
        int bestBonus = int.MinValue;
        Character_Trainable roller = actors[0];
        var modNotes = new List<string>();

        foreach (var actor in actors)
        {
            if (actor == null) continue;
            var actorNotes = new List<string>();
            int bonus = ComputeSkillBonus(actor, sc, actorNotes);
            if (bonus > bestBonus)
            {
                bestBonus = bonus;
                roller = actor;
                modNotes = actorNotes;
            }
        }
        if (bestBonus == int.MinValue) bestBonus = 0;

        int dice = Utility.Dice(1, 21);
        bool passed = dice == 20 || (dice != 1 && (dice + bestBonus) >= sc.baseD20Check);

        string statusLabel = passed ? "Success" : "Failure";
        string modSummary = modNotes.Count > 0 ? $" ({string.Join(", ", modNotes)})" : "";
        res.checkTooltip = $"{roller.CallName}: d20({dice}) + {bestBonus}{modSummary} vs DC {sc.baseD20Check} -> {statusLabel}";

        var branch = passed ? sc.onSuccess : sc.onFailure;
        if (branch != null)
        {
            if (!string.IsNullOrEmpty(branch.resultText))
                res.outcomeText = LocalizeDictionary.QueryThenParse(branch.resultText);
            if (branch.results_characters != null && branch.results_characters.Count > 0)
                res.extraCharaResults = branch.results_characters;
            if (branch.talkTopic != null && !string.IsNullOrEmpty(branch.talkTopic.topicID))
                res.effectiveTalkTopic = branch.talkTopic;
        }

        return res;
    }

    static int ComputeSkillBonus(Character_Trainable actor, ExpResult_SkillCheck sc, List<string> notes)
    {
        int bonus = 0;
        if (actor.Skills != null && sc.skillTags != null && sc.skillTags.Count > 0)
        {
            var dcMods = new EvaluationPackage.Modifiers();
            int rel = actor.Skills.GetRelevantSkills(null, sc.skillTags, dcMods, out _);
            if (rel != 0)
            {
                bonus += rel;
                notes.Add($"tags:+{rel}");
            }
        }
        if (sc.skillIDs != null)
        {
            foreach (var sid in sc.skillIDs)
            {
                if (string.IsNullOrEmpty(sid)) continue;
                var sk = actor.GetSkill(sid);
                if (sk == null) continue;
                int lv = sk.GetSkillLevel;
                if (lv <= 0) continue;
                bonus += lv;
                notes.Add($"{sk.DisplayName}:+{lv}");
            }
        }
        return bonus;
    }

    /// <summary>
    /// Builds a TalkTopicMemory for one actor from an ExpResult_TalkTopic config, rolling a single mood keyword
    /// from TalkTopicDef.moods unless moodOverride is specified.
    /// </summary>
    public static TalkTopicMemory BuildTalkTopicMemory(
        ExpResult_TalkTopic cfg,
        Character_Trainable owner,
        List<Character_Trainable> allActors,
        Dictionary<string, string> runtimeContext,
        out int durationOverride)
    {
        durationOverride = -1;
        if (cfg == null || string.IsNullOrEmpty(cfg.topicID) || owner == null) return null;

        var def = scr_System_Serializer.current?.MasterList?.TalkTopics?.GetByID(cfg.topicID);
        string rolledMood = def != null ? def.RollMood(cfg.moodOverride) : (cfg.moodOverride ?? "");
        if (def != null && def.durationOverride > 0) durationOverride = def.durationOverride;

        var mem = new TalkTopicMemory
        {
            topicID = cfg.topicID,
            moodKeyword = rolledMood
        };

        if (cfg.trackCoActors && allActors != null)
        {
            foreach (var a in allActors)
            {
                if (a != null && a.RefID != owner.RefID && !mem.relevantRefs.Contains(a.RefID))
                    mem.relevantRefs.Add(a.RefID);
            }
        }

        if (runtimeContext != null)
        {
            foreach (var kv in runtimeContext)
                mem.contextStrings[kv.Key] = kv.Value;
        }
        if (cfg.contextStrings != null)
        {
            foreach (var kv in cfg.contextStrings)
                mem.contextStrings[kv.Key] = kv.Value;
        }

        return mem;
    }

    /// <summary>
    /// Selects a weighted-random ExpEvents from eventIDs that passes teamRequirement and has at least one rollable result.
    /// </summary>
    public static ExpEvents PickEventForCommand(List<string> eventIDs, List<Character_Trainable> actors)
    {
        if (eventIDs == null || eventIDs.Count == 0 || actors == null || actors.Count == 0) return null;
        var index = scr_System_Serializer.current?.MasterList?.ExplorationEvents;
        if (index == null) return null;

        int hour = scr_System_Time.current.getCurrentTime().Hour;
        var pool = new Dictionary<ExpEvents, int>();

        foreach (var id in eventIDs)
        {
            if (string.IsNullOrEmpty(id)) continue;
            var ev = index.GetByID(id);
            if (ev == null || pool.ContainsKey(ev)) continue;

            int weight = GetEventWeightForCommand(ev, actors, hour);
            if (weight >= 1) pool.Add(ev, weight);
        }

        return pool.Count > 0 ? Utility.WeightedRandInDict(pool) : null;
    }

    static int GetEventWeightForCommand(ExpEvents ev, List<Character_Trainable> actors, int hour)
    {
        if (ev == null || ev.possibleResults == null || ev.possibleResults.Count == 0) return -1;
        if (!ev.teamRequirement.Validate(actors, null, out _, out _, offTime: true)) return -1;

        int weight = ev.baseWeight;
        if (ev.weightMods != null)
        {
            foreach (var wm in ev.weightMods)
            {
                if (wm != null && wm.teamRequirement.Validate(actors, null, out _, out _, offTime: true))
                    weight += wm.modValue;
            }
        }
        weight = ev.ApplyTimeWeight(weight, hour);
        if (weight < 1) return -1;

        bool hasRollable = false;
        foreach (var r in ev.possibleResults)
        {
            if (GetResultWeightForCommand(r, actors, hour) >= 1)
            {
                hasRollable = true;
                break;
            }
        }
        return hasRollable ? weight : -1;
    }

    static int GetResultWeightForCommand(ExpResults r, List<Character_Trainable> actors, int hour)
    {
        if (r == null) return -1;
        if (!r.teamRequirement.Validate(actors, null, out _, out _, offTime: true)) return -1;

        int weight = r.baseWeight;
        if (r.weightMods != null)
        {
            foreach (var wm in r.weightMods)
            {
                if (wm != null && wm.teamRequirement.Validate(actors, null, out _, out _, offTime: true))
                    weight += wm.modValue;
            }
        }
        return ExpEvents.ApplyTimeWeight(r.timeWeightMods, weight, hour);
    }

    static ExpResults PickResultForCommand(ExpEvents ev, List<Character_Trainable> actors)
    {
        int hour = scr_System_Time.current.getCurrentTime().Hour;
        var dict = new Dictionary<ExpResults, int>();
        foreach (var r in ev.possibleResults)
        {
            int w = GetResultWeightForCommand(r, actors, hour);
            if (w >= 1) dict.Add(r, w);
        }
        return dict.Count > 0 ? Utility.WeightedRandInDict(dict) : null;
    }

    /// <summary>
    /// Runs an ExpEvents entry on behalf of a completing Command (ActionPackage):
    /// rolls an ExpResults, resolves optional inline skillCheck, applies results_characters,
    /// emits narration into MessageCollect, and stores a forbidMerge Memory_Entry with TalkTopicMemory when applicable.
    /// </summary>
    public static ExpResults RunForCommand(ActionPackage ap, ExpEvents ev, MessageCollect m, Dictionary<string, string> runtimeContext = null, Room_Instance recordingRoom = null)
    {
        if (ap == null || ev == null) return null;
        var actors = ap.Actors?.Where(c => c != null).Distinct().ToList();
        if (actors == null || actors.Count == 0) return null;

        var result = PickResultForCommand(ev, actors);
        if (result == null) return null;

        var inline = EvaluateInline(result, actors);

        string names = string.Join(", ", actors.Select(a => a.CallName));
        string baseText = string.IsNullOrEmpty(result.resultText) ? "" : LocalizeDictionary.QueryThenParse(result.resultText);
        string combinedText = CombineTexts(baseText, inline.outcomeText);
        combinedText = combinedText.Replace("$names$", names);
        if (runtimeContext != null)
        {
            foreach (var kv in runtimeContext)
            {
                if (!string.IsNullOrEmpty(kv.Key))
                    combinedText = combinedText.Replace(kv.Key, LocalizeDictionary.QueryThenParse(kv.Value ?? ""));
            }
        }

        var tooltips = new List<string>();
        if (!string.IsNullOrEmpty(inline.checkTooltip)) tooltips.Add(inline.checkTooltip);

        foreach (var actor in actors)
        {
            ev.teamRequirement.ApplyCost(actor, tooltips);

            if (result.results_characters != null)
            {
                foreach (var rc in result.results_characters)
                    ResultCharaUtility.Apply(rc, null, actor, tooltips);
            }
            if (inline.extraCharaResults != null)
            {
                foreach (var rc in inline.extraCharaResults)
                    ResultCharaUtility.Apply(rc, null, actor, tooltips);
            }
        }

        if (result.results_factions != null && result.results_factions.Count > 0)
        {
            Debug.LogWarning($"ExpEventRunner: ExpEvent [{ev.eventID}] invoked from Command [{ap.targetCOM?.ID}] has results_factions, which are skipped outside expeditions.");
        }

        // Emit narration into MessageCollect right after the command's own completion/DC result.
        if (!string.IsNullOrEmpty(combinedText))
        {
            bool logging = m != null;
            var targetM = m ?? ap.mcol;
            if (targetM != null)
            {
                var desc = new DescriptionCollector();
                desc.message = combinedText;
                desc.message_excludeRelated = combinedText;
                if (tooltips.Count > 0) desc.tooltip = string.Join("\n", tooltips);
                desc.LoadActors(ap.actorRefs);
                if (ap.job != null) desc.LoadActors(ap.job.GetLogRelevantActors(ap));
                targetM.AddMessage_Results(desc, logging ? recordingRoom : null);
            }
        }

        // Log a dedicated forbidMerge Memory_Entry if logCharaMemory is enabled or a talkTopic was generated.
        bool hasTopic = inline.effectiveTalkTopic != null && !string.IsNullOrEmpty(inline.effectiveTalkTopic.topicID);
        if (result.logCharaMemory || hasTopic)
        {
            foreach (var actor in actors)
            {
                if (actor.Memory == null) continue;
                TalkTopicMemory topicMem = hasTopic
                    ? BuildTalkTopicMemory(inline.effectiveTalkTopic, actor, actors, runtimeContext, out int durOverride)
                    : null;
                int duration = hasTopic ? (topicMem?.Definition != null && topicMem.Definition.durationOverride > 0 ? topicMem.Definition.durationOverride : -1) : -1;

                var otherRefs = actors.Where(a => a.RefID != actor.RefID).Select(a => a.RefID).ToList();
                var memInst = new MemInstance(otherRefs, new List<string>(), ap.targetCOM?.ID ?? "", ap.COMVariantID, ap.masterRef, true, Memory_Response.Accept, Memory_Attitude.Neutral, combinedText);
                var entry = actor.Memory.AddEntry(memInst, new List<string>() { "forbidMerge" }, duration);
                if (entry != null)
                {
                    if (!string.IsNullOrEmpty(combinedText) && string.IsNullOrEmpty(entry.entryDescription))
                        entry.entryDescription = combinedText;
                    if (tooltips.Count > 0)
                    {
                        foreach (var tt in tooltips)
                            if (!string.IsNullOrWhiteSpace(tt)) entry.memInstanceDescription.Add(tt);
                    }
                    if (topicMem != null) entry.talkTopic = topicMem;
                    entry.RefreshCache();
                }
            }
        }

        return result;
    }

    public static string CombineTexts(string baseText, string extraText)
    {
        if (string.IsNullOrEmpty(baseText)) return extraText ?? "";
        if (string.IsNullOrEmpty(extraText)) return baseText;
        return $"{baseText}\n{extraText}";
    }
}
