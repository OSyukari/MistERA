using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Result of a single stage's evaluation, carrying a pointer back to the stage definition.
/// AppendStrings collects any requireKojoVariables.appendStringKey values scoped while validating
/// this stage (seeded with the quest's prerequisite-level collected values) — queryable via $key$
/// through QuestUtility.ParseQuestEntry, the same way Event.AppendStrings is queried in event text.
/// </summary>
public class QuestStageResult
{
    public string ID;
    public QuestStage stage;
    public bool isValid;
    public Dictionary<string, List<string>> AppendStrings = new Dictionary<string, List<string>>();
    public List<QuestStageResult> subStages = new List<QuestStageResult>();
}

/// <summary>
/// Full result of evaluating a quest: only produced when the quest's prerequisites are satisfied.
/// AppendStrings holds the prerequisite-phase collected values (also used to seed every stage's own
/// AppendStrings) — queryable via $key$ through QuestUtility.ParseQuestEntry, e.g. when displaying
/// the quest's own title.
/// </summary>
public class QuestEvaluationResult
{
    public MissionTracker quest;
    public Dictionary<string, List<Character_Trainable>> refKeys;
    public Dictionary<string, List<string>> AppendStrings;
    public List<QuestStageResult> stages;
}

/// <summary>
/// Stateless quest evaluator. Quests are never persisted, so every call recomputes prerequisite
/// scoping and stage validity from current game state — nothing here is cached across calls.
/// </summary>
public static class QuestUtility
{
    /// <summary>
    /// A quest evaluates itself in two phases: (1) resolve prerequisite scopes — target scoping only,
    /// binding refKeys; (2) run prerequisiteRequirements against those now-scoped refKeys. If either
    /// phase fails, returns null (quest should be hidden). Otherwise evaluates every stage against the
    /// resolved refKey bindings.
    /// </summary>
    public static QuestEvaluationResult Evaluate(MissionTracker quest, List<string> log = null)
    {
        if (!ResolvePrerequisiteScopes(quest, out var bindings))
        {
            if (log != null) log.Add($"fail to scope target");
            return null;
        }

        var prerequisiteAppendStrings = new Dictionary<string, List<string>>();
        SeedRefKeyNameAppendStrings(bindings, prerequisiteAppendStrings);
        if (!ValidateCharaRequirements(quest.prerequisiteRequirements, bindings, prerequisiteAppendStrings))
        {
            if (log != null) log.Add($"scoped target failed requirement");
            return null;
        }

        return new QuestEvaluationResult
        {
            quest = quest,
            refKeys = bindings,
            AppendStrings = prerequisiteAppendStrings,
            stages = EvaluateStages(quest.stages, bindings, prerequisiteAppendStrings)
        };
    }

    /// <summary>
    /// Seeds $refKey.name$ / $refKey.fullname$ / $refKey.firstname$ / $refKey.lastname$ tokens from the
    /// quest's bound actors into appendStrings (mirroring Event's ParseEventEntry syntax) so quest titles
    /// and stages can reference bound characters by their live names.
    /// </summary>
    static void SeedRefKeyNameAppendStrings(Dictionary<string, List<Character_Trainable>> bindings, Dictionary<string, List<string>> appendStrings)
    {
        if (bindings == null) return;
        foreach (var kvp in bindings)
        {
            if (string.IsNullOrEmpty(kvp.Key) || kvp.Value == null || kvp.Value.Count == 0) continue;

            var names = new List<string>(kvp.Value.Count);
            var fullNames = new List<string>(kvp.Value.Count);
            var firstNames = new List<string>(kvp.Value.Count);
            var lastNames = new List<string>(kvp.Value.Count);
            for (int i = 0; i < kvp.Value.Count; i++)
            {
                var c = kvp.Value[i];
                if (c == null) continue;
                names.Add(c.CallName);
                fullNames.Add(c.FullName);
                firstNames.Add(c.FirstName);
                lastNames.Add(c.LastName);
            }
            if (names.Count == 0) continue;

            appendStrings[$"{kvp.Key}.name"] = names;
            appendStrings[$"{kvp.Key}.fullname"] = fullNames;
            appendStrings[$"{kvp.Key}.firstname"] = firstNames;
            appendStrings[$"{kvp.Key}.lastname"] = lastNames;
        }
    }

    /// <summary>
    /// Looks up ID as a localization key (same as Event's ParseEventEntry), then replaces any $key$
    /// token in the result with the corresponding entry from appendStrings, joined by separator.
    /// </summary>
    public static string ParseQuestEntry(string ID, Dictionary<string, List<string>> appendStrings, string separator = ",")
    {
        var newString = LocalizeDictionary.QueryThenParse(ID);
        foreach (var kvp in appendStrings)
        {
            if (kvp.Value.Count < 1) continue;
            newString = newString.Replace($"${kvp.Key}$", String.Join(separator, kvp.Value));
        }
        return newString;
    }

    /// <summary>
    /// Phase 1: pure target scoping. Seeds <paramref name="bindings"/> from persisted QuestStateDatabase
    /// targetRefs first, then runs every prerequisite scope's actor search for any unbound refKeys.
    /// Returns false (quest should be hidden) if any non-optional scope fails to find enough targets.
    /// </summary>
    static bool ResolvePrerequisiteScopes(MissionTracker quest, out Dictionary<string, List<Character_Trainable>> bindings)
    {
        bindings = new Dictionary<string, List<Character_Trainable>>();

        var campaign = scr_System_CampaignManager.current;
        var savedDB = campaign?.QuestStates;
        if (savedDB != null && savedDB.TryGetQuest(quest.questID, out var savedState) && savedState.targetRefs != null)
        {
            foreach (var kvp in savedState.targetRefs)
            {
                if (string.IsNullOrEmpty(kvp.Key) || kvp.Value == null) continue;
                var resolved = new List<Character_Trainable>();
                for (int i = 0; i < kvp.Value.Count; i++)
                {
                    var c = campaign.FindInstanceByID(kvp.Value[i]);
                    if (c != null && !resolved.Contains(c)) resolved.Add(c);
                }
                if (resolved.Count > 0) bindings[kvp.Key] = resolved;
            }
        }

        bool success = true;
        foreach (var scope in quest.prerequisites)
        {
            if (!FindQuestTargets(quest, scope, bindings)) success = false;
        }
        return success;
    }

    /// <summary>
    /// Searches scope.baseScope for candidates (or reuses already-persisted bindings for its refKeys),
    /// gates on min/maxTargetCount, then binds survivors into every refKey in scope.refKeys.
    /// If scope.persistTargets is true, newly resolved RefIDs are written into QuestStateDatabase.
    /// </summary>
    static bool FindQuestTargets(MissionTracker quest, QuestScope_Target scope, Dictionary<string, List<Character_Trainable>> bindings)
    {
        if (scope.refKeys.Count < 1) return false;

        // If every refKey in this scope was already seeded from persisted QuestStates, validate counts directly
        // without re-running baseScope search.
        bool allSeeded = true;
        for (int i = 0; i < scope.refKeys.Count; i++)
        {
            if (!bindings.TryGetValue(scope.refKeys[i], out var existing) || existing == null || existing.Count == 0)
            {
                allSeeded = false;
                break;
            }
        }
        if (allSeeded)
        {
            int count = bindings[scope.refKeys[0]].Count;
            if (scope.minTargetCount != -1 && count < scope.minTargetCount) return scope.allowEventOnMinTargetCountMiss;
            if (scope.maxTargetCount != -1 && count > scope.maxTargetCount) return scope.allowEventOnMinTargetCountMiss;
            return true;
        }

        var list = new List<Character_Trainable>();

        switch (scope.baseScope)
        {
            case QuestTargetScope.CampaignRole_Unrestricted:
                var role = EventUtility.FindCampaignRole(scope.extraScopeArguments);
                if (role != null) list.Add(role);
                break;
            case QuestTargetScope.BaseID_Unrestricted:
                if (scope.extraScopeArguments.Count >= 1)
                {
                    var candidate = scr_System_CampaignManager.current.HasInstanceCharaWithBaseID(scope.extraScopeArguments[0]);
                    if (candidate != null) list.Add(candidate);
                }
                break;
            default:
                break;
        }

        if (scope.minTargetCount != -1 && list.Count < scope.minTargetCount) return scope.allowEventOnMinTargetCountMiss;
        if (scope.maxTargetCount != -1 && list.Count > scope.maxTargetCount) return scope.allowEventOnMinTargetCountMiss;

        var savedDB = scope.persistTargets ? scr_System_CampaignManager.current?.QuestStates : null;
        foreach (var key in scope.refKeys)
        {
            if (!bindings.ContainsKey(key)) bindings.Add(key, new List<Character_Trainable>());
            bindings[key].AddRange(list);
            bindings[key] = bindings[key].Distinct().ToList();

            if (savedDB != null && bindings[key].Count > 0)
            {
                var ids = new List<int>(bindings[key].Count);
                for (int i = 0; i < bindings[key].Count; i++) ids.Add(bindings[key][i].RefID);
                savedDB.SetTargets(quest.questID, key, ids, append: false);
            }
        }
        return true;
    }

    /// <summary>
    /// Phase 2 (shared by prerequisites and stages): for every (refKey -> List&lt;QuestCharaRequirement&gt;)
    /// pair, the refKey must be bound and non-empty, and every character bound to that refKey must satisfy
    /// every requirement listed for it. Any requireKojoVariables.appendStringKey values scoped along the way
    /// get written into <paramref name="appendStrings"/>.
    /// </summary>
    static bool ValidateCharaRequirements(Dictionary<string, List<QuestCharaRequirement>> requirements, Dictionary<string, List<Character_Trainable>> bindings, Dictionary<string, List<string>> appendStrings)
    {
        foreach (var kvp in requirements)
        {
            if (!bindings.TryGetValue(kvp.Key, out var charas) || charas.Count < 1)
            {
               // Debug.LogError($"ValidateCharaRequirements fail no chara in scope {kvp.Key}");
                return false;
            }
            foreach (var chara in charas)
            {
                foreach (var req in kvp.Value)
                {
                    if (!Validate(req, chara, bindings, appendStrings))
                    {
                        //Debug.LogError($"ValidateCharaRequirements fail on {chara.FirstName}");
                        return false;
                    }
                }
            }
        }
        return true;
    }

    /// <summary>
    /// A stage is valid when its chara_requirement (same shape/semantics as prerequisiteRequirements) is satisfied.
    /// </summary>
    static bool IsStageValid(QuestStage stage, Dictionary<string, List<Character_Trainable>> bindings, Dictionary<string, List<string>> appendStrings)
    {
        return ValidateCharaRequirements(stage.chara_requirement, bindings, appendStrings);
    }

    /// <summary>
    /// Recursively walks a stage list (and each stage's nested sub-stages), evaluating each against bindings.
    /// Each stage's AppendStrings is seeded with a copy of baseAppendStrings (the quest's prerequisite-level
    /// collected values), then gets its own chara_requirement's collected values added on top. Sub-stages are
    /// seeded from baseAppendStrings again (not their parent stage's own additions) — every stage independently
    /// declares whatever checks/values it needs, matching how chara_requirement entries are duplicated rather
    /// than inherited elsewhere in quest.json.
    /// </summary>
    static List<QuestStageResult> EvaluateStages(List<QuestStage> stages, Dictionary<string, List<Character_Trainable>> bindings, Dictionary<string, List<string>> baseAppendStrings)
    {
        var results = new List<QuestStageResult>();
        foreach (var stage in stages)
        {
            var appendStrings = CloneAppendStrings(baseAppendStrings);
            var result = new QuestStageResult
            {
                ID = stage.ID,
                stage = stage,
                isValid = IsStageValid(stage, bindings, appendStrings),
                AppendStrings = appendStrings,
                subStages = EvaluateStages(stage.stages, bindings, baseAppendStrings)
            };
            results.Add(result);
        }
        return results;
    }

    static Dictionary<string, List<string>> CloneAppendStrings(Dictionary<string, List<string>> source)
    {
        var clone = new Dictionary<string, List<string>>();
        foreach (var kvp in source) clone[kvp.Key] = new List<string>(kvp.Value);
        return clone;
    }

    /// <summary>
    /// Display text for a requireKojoVariables appendStringKey: the variable as a character name
    /// (appendAsCharaName - the value is a RefID), as an item Print (appendAsItemID - the value is a bare
    /// count), or the bare number. An unresolvable RefID shows a visible fallback and logs instead of
    /// hiding the stage, so a broken reference gets noticed.
    /// </summary>
    static string FormatKojoAppend(RequireKojoVariable req, int value)
    {
        if (req.appendAsCharaName)
        {
            var c = scr_System_CampaignManager.current.FindInstanceByID(value);
            if (c != null) return c.CallName;
            Debug.LogWarning($"Quest appendAsCharaName: kojo variable {req.variableID} holds RefID {value}, no such character");
            return LocalizeDictionary.QueryThenParse("quest_append_chara_unresolved").Replace("$refID$", value.ToString());
        }
        return FormatAsItem(req.appendAsItemID, value);
    }

    static string FormatAsItem(string itemID, int value)
    {
        if (string.IsNullOrEmpty(itemID)) return value.ToString();
        return new ItemEntry(itemID, "", value, false).Print;
    }

    /// <summary>
    /// Resolves req.relationshipTargetKey ("self" or another bound refKey) against chara, then validates
    /// every requireKojoVariables entry against the resulting Character_Relationship. Any entry with
    /// appendStringKey set has its currently-scoped value stored into appendStrings regardless of whether
    /// that entry passes, since the point is to surface the live value for display.
    /// </summary>
    static bool Validate(QuestCharaRequirement req, Character_Trainable chara, Dictionary<string, List<Character_Trainable>> bindings, Dictionary<string, List<string>> appendStrings)
    {
        if (chara == null) return false;

        if (req.requireKojoVariables.Count > 0)
        {
            Character_Trainable relationTarget = chara;
            if (req.relationshipTargetKey != "" && req.relationshipTargetKey != "self")
            {
                if (!bindings.TryGetValue(req.relationshipTargetKey, out var targets) || targets.Count < 1) return false;
                relationTarget = targets[0];
            }

            var rel = chara.Relationships.FindRelationshipWith(relationTarget);
            if (rel == null)
            {
                //Debug.LogError("null relationship early exit");
                return false;
            }
            else
            {
                //Debug.LogError($"relationship found {rel.Owner.FirstName} -> {rel.TargetName}");
            }

            bool valid = true;
            foreach (var kojoReq in req.requireKojoVariables)
            {
                if (!kojoReq.isValid) continue;

                // An absent reference is not RefID 0; only format names for stored variables.
                if (kojoReq.appendStringKey != "" && (!kojoReq.appendAsCharaName ||
                    chara.Relationships.GetKojoVariableExist(kojoReq.isDailyVariable, rel, kojoReq.variableID)))
                {
                    var value = chara.Relationships.GetKojoVariable(kojoReq.isDailyVariable, rel, kojoReq.variableID);
                    if (!appendStrings.ContainsKey(kojoReq.appendStringKey)) appendStrings.Add(kojoReq.appendStringKey, new List<string>());
                    appendStrings[kojoReq.appendStringKey].Add(FormatKojoAppend(kojoReq, value));
                }

                if (!kojoReq.Validate(rel)) valid = false;
            }
            if (!valid) return false;
        }

        if (req.requireFactionDebts.Count > 0)
        {
            bool valid = true;
            foreach (var debtReq in req.requireFactionDebts)
            {
                if (!debtReq.isValid) continue;

                if (debtReq.appendStringKey != "")
                {
                    if (!appendStrings.ContainsKey(debtReq.appendStringKey)) appendStrings.Add(debtReq.appendStringKey, new List<string>());
                    appendStrings[debtReq.appendStringKey].Add(FormatAsItem(debtReq.appendAsItemID, debtReq.CurrentAmount));
                }

                if (!debtReq.Validate()) valid = false;
            }
            if (!valid) return false;
        }

        return true;
    }
}
