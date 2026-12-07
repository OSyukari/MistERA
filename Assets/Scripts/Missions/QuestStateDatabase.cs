using System;
using System.Collections.Generic;

/// <summary>
/// Per-quest saved runtime bindings (character RefIDs keyed by quest refKey).
/// Only target RefID bindings are persisted; quest definitions and character overrides are read from JSON
/// and re-established post-load by QuestOverrideService.
/// </summary>
[Serializable]
public class QuestSavedState
{
    public Dictionary<string, List<int>> targetRefs = new Dictionary<string, List<int>>();
}

/// <summary>
/// Campaign-level save container for persisted quest target bindings (mirrored after PermissionGrantDatabase).
/// Serialized on scr_System_CampaignManager_Serializable.
/// </summary>
[Serializable]
public class QuestStateDatabase
{
    public Dictionary<string, QuestSavedState> quests = new Dictionary<string, QuestSavedState>();

    public bool TryGetQuest(string questID, out QuestSavedState state)
    {
        state = null;
        if (string.IsNullOrEmpty(questID) || quests == null) return false;
        return quests.TryGetValue(questID, out state) && state != null;
    }

    public List<int> GetTargetRefs(string questID, string refKey)
    {
        if (!TryGetQuest(questID, out var state) || string.IsNullOrEmpty(refKey) || state.targetRefs == null)
            return null;
        return state.targetRefs.TryGetValue(refKey, out var list) ? list : null;
    }

    public void SetTargets(string questID, string refKey, IEnumerable<int> refIDs, bool append = false)
    {
        if (string.IsNullOrEmpty(questID) || string.IsNullOrEmpty(refKey)) return;
        if (quests == null) quests = new Dictionary<string, QuestSavedState>();
        if (!quests.TryGetValue(questID, out var state) || state == null)
        {
            state = new QuestSavedState();
            quests[questID] = state;
        }
        if (state.targetRefs == null) state.targetRefs = new Dictionary<string, List<int>>();

        if (!append || !state.targetRefs.TryGetValue(refKey, out var list) || list == null)
        {
            list = new List<int>();
            state.targetRefs[refKey] = list;
        }

        if (refIDs == null) return;
        foreach (var id in refIDs)
        {
            if (!list.Contains(id)) list.Add(id);
        }
    }

    public bool ClearTargets(string questID, string refKey = null)
    {
        if (!TryGetQuest(questID, out var state)) return false;
        if (string.IsNullOrEmpty(refKey))
        {
            return quests.Remove(questID);
        }
        if (state.targetRefs == null) return false;
        bool removed = state.targetRefs.Remove(refKey);
        if (state.targetRefs.Count == 0) quests.Remove(questID);
        return removed;
    }

    /// <summary>
    /// Removes a deleted/unregistered character RefID from every quest binding.
    /// Returns the list of affected questIDs so QuestOverrideService can refresh them.
    /// </summary>
    public List<string> RemoveCharacter(int refID)
    {
        var affected = new List<string>();
        if (quests == null || quests.Count == 0) return affected;

        var emptyQuests = new List<string>();
        foreach (var qKvp in quests)
        {
            var state = qKvp.Value;
            if (state?.targetRefs == null) continue;

            bool touched = false;
            var emptyKeys = new List<string>();
            foreach (var rKvp in state.targetRefs)
            {
                if (rKvp.Value != null && rKvp.Value.RemoveAll(id => id == refID) > 0)
                {
                    touched = true;
                    if (rKvp.Value.Count == 0) emptyKeys.Add(rKvp.Key);
                }
            }
            for (int i = 0; i < emptyKeys.Count; i++) state.targetRefs.Remove(emptyKeys[i]);
            if (touched) affected.Add(qKvp.Key);
            if (state.targetRefs.Count == 0) emptyQuests.Add(qKvp.Key);
        }
        for (int i = 0; i < emptyQuests.Count; i++) quests.Remove(emptyQuests[i]);
        return affected;
    }

    /// <summary>
    /// Load-time scrub (called before ProcessNPCInit so recycled RefIDs never collide with stale saved IDs).
    /// </summary>
    public int RemoveMissingCharacters(HashSet<int> validRefIDs)
    {
        if (quests == null || quests.Count == 0) return 0;
        int removedCount = 0;

        var emptyQuests = new List<string>();
        foreach (var qKvp in quests)
        {
            var state = qKvp.Value;
            if (state?.targetRefs == null)
            {
                emptyQuests.Add(qKvp.Key);
                continue;
            }

            var emptyKeys = new List<string>();
            foreach (var rKvp in state.targetRefs)
            {
                if (rKvp.Value == null)
                {
                    emptyKeys.Add(rKvp.Key);
                    continue;
                }
                int removed = rKvp.Value.RemoveAll(id => validRefIDs == null || !validRefIDs.Contains(id));
                removedCount += removed;
                if (rKvp.Value.Count == 0) emptyKeys.Add(rKvp.Key);
            }
            for (int i = 0; i < emptyKeys.Count; i++) state.targetRefs.Remove(emptyKeys[i]);
            if (state.targetRefs.Count == 0) emptyQuests.Add(qKvp.Key);
        }
        for (int i = 0; i < emptyQuests.Count; i++) quests.Remove(emptyQuests[i]);
        return removedCount;
    }

    public QuestStateDatabase CreateSnapshot()
    {
        var copy = new QuestStateDatabase();
        if (quests == null) return copy;
        foreach (var qKvp in quests)
        {
            if (string.IsNullOrEmpty(qKvp.Key) || qKvp.Value == null) continue;
            var stateCopy = new QuestSavedState();
            if (qKvp.Value.targetRefs != null)
            {
                foreach (var rKvp in qKvp.Value.targetRefs)
                {
                    if (string.IsNullOrEmpty(rKvp.Key) || rKvp.Value == null || rKvp.Value.Count == 0) continue;
                    stateCopy.targetRefs[rKvp.Key] = new List<int>(rKvp.Value);
                }
            }
            if (stateCopy.targetRefs.Count > 0)
                copy.quests[qKvp.Key] = stateCopy;
        }
        return copy;
    }
}
