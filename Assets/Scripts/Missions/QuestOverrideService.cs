using System.Collections.Generic;

/// <summary>
/// Runtime-only coordinator that evaluates quests with chara_overrides and notifies bound characters
/// of their active overrides and QuestOverrideType bitmask flags.
///
/// Nothing here is persisted to the savefile: only target RefID bindings live in QuestStateDatabase,
/// and all runtime overrides are rebuilt post-load via RebuildAll() and updated immediately whenever
/// watched KojoVariables, faction debts, or quest target bindings change.
/// </summary>
public static class QuestOverrideService
{
    private static readonly Dictionary<string, List<Character_Trainable>> _notifiedByQuest = new Dictionary<string, List<Character_Trainable>>();

    private static bool IsCampaignReady()
    {
        var cm = scr_System_CampaignManager.current;
        if (cm == null || cm.ColdLoad || cm.ActivityLifecycleLoading) return false;
        return Masterlist_Event.Instance != null && Masterlist_Event.Instance.Events != null;
    }

    /// <summary>
    /// Clears all runtime tracking (called at the start of campaign load / new campaign before rebuild).
    /// </summary>
    public static void Reset()
    {
        foreach (var kvp in _notifiedByQuest)
        {
            var list = kvp.Value;
            if (list == null) continue;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null) list[i].RemoveQuestOverrides(kvp.Key);
            }
        }
        _notifiedByQuest.Clear();
    }

    /// <summary>
    /// Re-establishes all active quest overrides across every quest that defines chara_overrides.
    /// Called post-load (after characters/factions/QuestStates are restored) and at end of StartCampaign.
    /// </summary>
    public static void RebuildAll()
    {
        Reset();
        var events = Masterlist_Event.Instance?.Events;
        if (events == null || scr_System_CampaignManager.current == null) return;

        var quests = events.QuestsWithOverrides;
        for (int i = 0; i < quests.Count; i++)
        {
            RefreshQuestInternal(quests[i]);
        }
    }

    /// <summary>
    /// Immediately re-evaluates a single quest by ID and updates its notified characters.
    /// </summary>
    public static void RefreshQuest(string questID)
    {
        if (string.IsNullOrEmpty(questID) || !IsCampaignReady()) return;
        var quest = Masterlist_Event.Instance.Events.GetQuestByID(questID);
        if (quest == null) return;
        RefreshQuestInternal(quest);
    }

    /// <summary>
    /// Immediate hook called by RelationshipManager.SetKojoVariable / RemoveKojoVariable / ModKojoVariable.
    /// O(1) dictionary lookup — no-ops for variables not watched by any quest with overrides.
    /// </summary>
    public static void NotifyKojoVariableChanged(string varID)
    {
        if (string.IsNullOrEmpty(varID) || !IsCampaignReady()) return;
        var quests = Masterlist_Event.Instance.Events.GetQuestsWatchingKojoVar(varID);
        if (quests == null) return;
        for (int i = 0; i < quests.Count; i++)
        {
            RefreshQuestInternal(quests[i]);
        }
    }

    /// <summary>
    /// Immediate hook called by TradeManager / Obligation_Debt when a faction debt is added, repaid, or settled.
    /// O(1) dictionary lookup — no-ops for debt pairs not watched by any quest with overrides.
    /// </summary>
    public static void NotifyDebtChanged(string borrowerFactionID, string lenderFactionID)
    {
        if (string.IsNullOrEmpty(borrowerFactionID) || string.IsNullOrEmpty(lenderFactionID) || !IsCampaignReady()) return;
        var quests = Masterlist_Event.Instance.Events.GetQuestsWatchingDebt(borrowerFactionID, lenderFactionID);
        if (quests == null) return;
        for (int i = 0; i < quests.Count; i++)
        {
            RefreshQuestInternal(quests[i]);
        }
    }

    /// <summary>
    /// Immediate hook called when daily KojoVariables are cleared on day rollover.
    /// </summary>
    public static void NotifyDailyVariablesCleared()
    {
        if (!IsCampaignReady()) return;
        var quests = Masterlist_Event.Instance.Events.QuestsWatchingDailyVars;
        if (quests == null || quests.Count == 0) return;
        for (int i = 0; i < quests.Count; i++)
        {
            RefreshQuestInternal(quests[i]);
        }
    }

    /// <summary>
    /// Immediate hook called when an Event binds or clears persisted target RefIDs for a quest.
    /// </summary>
    public static void NotifyQuestTargetsChanged(string questID)
    {
        RefreshQuest(questID);
    }

    /// <summary>
    /// Called when a character is unregistered/deleted: clears their runtime overrides and refreshes affected quests.
    /// </summary>
    public static void NotifyCharacterUnregistered(Character_Trainable chara, List<string> affectedQuestIDs)
    {
        if (chara != null) chara.ClearAllQuestOverrides();
        if (affectedQuestIDs == null || affectedQuestIDs.Count == 0 || !IsCampaignReady()) return;
        for (int i = 0; i < affectedQuestIDs.Count; i++)
        {
            RefreshQuest(affectedQuestIDs[i]);
        }
    }

    private static void RefreshQuestInternal(MissionTracker quest)
    {
        if (quest == null || string.IsNullOrEmpty(quest.questID)) return;

        // 1. Revoke any previously applied overrides for this quest
        if (_notifiedByQuest.TryGetValue(quest.questID, out var prevChars) && prevChars != null)
        {
            for (int i = 0; i < prevChars.Count; i++)
            {
                if (prevChars[i] != null) prevChars[i].RemoveQuestOverrides(quest.questID);
            }
            prevChars.Clear();
        }

        // 2. Re-evaluate quest from live game state + persisted QuestStates bindings
        var result = QuestUtility.Evaluate(quest);
        if (result == null || result.refKeys == null) return;

        List<Character_Trainable> notified = prevChars;

        // 3. Apply quest-wide overrides (if any)
        ApplyOverridesDict(quest.questID, "", quest.chara_overrides, result.refKeys, ref notified);

        // 4. Apply overrides for every valid stage (and its valid nested sub-stages)
        ApplyStageOverridesRecursive(quest.questID, result.stages, result.refKeys, ref notified);

        if (notified != null && notified.Count > 0)
        {
            _notifiedByQuest[quest.questID] = notified;
        }
    }

    private static void ApplyStageOverridesRecursive(
        string questID,
        List<QuestStageResult> stages,
        Dictionary<string, List<Character_Trainable>> refKeys,
        ref List<Character_Trainable> notified)
    {
        if (stages == null) return;
        for (int i = 0; i < stages.Count; i++)
        {
            var stg = stages[i];
            if (stg == null || !stg.isValid || stg.stage == null) continue;

            ApplyOverridesDict(questID, stg.ID, stg.stage.chara_overrides, refKeys, ref notified);
            ApplyStageOverridesRecursive(questID, stg.subStages, refKeys, ref notified);
        }
    }

    private static void ApplyOverridesDict(
        string questID,
        string stageID,
        Dictionary<string, QuestCharaOverride> overrides,
        Dictionary<string, List<Character_Trainable>> refKeys,
        ref List<Character_Trainable> notified)
    {
        if (overrides == null || overrides.Count == 0) return;

        foreach (var kvp in overrides)
        {
            var data = kvp.Value;
            if (data == null || data.OverrideMask == QuestOverrideType.None) continue;
            if (!refKeys.TryGetValue(kvp.Key, out var charas) || charas == null || charas.Count == 0) continue;

            for (int i = 0; i < charas.Count; i++)
            {
                var c = charas[i];
                if (c == null) continue;
                c.AddQuestOverride(questID, stageID, data);
                if (notified == null) notified = new List<Character_Trainable>();
                if (!notified.Contains(c)) notified.Add(c);
            }
        }
    }
}
