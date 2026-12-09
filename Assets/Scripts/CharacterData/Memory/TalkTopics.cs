using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using UnityEngine;

[Serializable]
public class Index_TalkTopics : I_IndexMergeable, I_IndexHasID
{
    [JsonProperty] protected List<TalkTopicDef> list = new List<TalkTopicDef>();
    protected ConcurrentDictionary<string, TalkTopicDef> _dict = new ConcurrentDictionary<string, TalkTopicDef>();
    [JsonIgnore] public List<TalkTopicDef> List { get { return list; } }

    public void MergeWith(I_IndexMergeable other)
    {
        var l = other as Index_TalkTopics;
        if (l == null || l.list == null) return;
        this.list.AddRange(l.list);
    }

    public void RegisterAllID(List<string> messages)
    {
        messages.Add("Registering TalkTopics with count " + list.Count);
        var ids = new Dictionary<string, TalkTopicDef>();
        foreach (var item in list)
        {
            if (item == null || string.IsNullOrEmpty(item.id)) continue;
            if (!ids.TryAdd(item.id, item))
            {
                // Later definitions (e.g. mods/patches) override earlier ones.
                ids[item.id] = item;
            }
        }
        _dict = new ConcurrentDictionary<string, TalkTopicDef>(ids);
    }

    public TalkTopicDef GetByID(string id)
    {
        if (string.IsNullOrEmpty(id) || _dict == null) return null;
        if (_dict.TryGetValue(id, out var result)) return result;
        return null;
    }
}

[Serializable]
public class TalkTopicDef
{
    public string id = "";

    /// <summary>Localization key for the topic phrase injected into $topic$ (supports $target$, $item$, etc.).</summary>
    public string displayName = "";

    /// <summary>Domain/subject tags shared with Knowledge_Base.tags &amp; RecreationActivity tags for future interest matching.</summary>
    public List<string> subjectTags = new List<string>();

    /// <summary>Full range of possible mood keywords for this topic; one is rolled (weighted random) when stored in memory.</summary>
    public List<MoodWeight> moods = new List<MoodWeight>();

    /// <summary>Optional TTL override in game minutes. &lt;= 0 uses owner's default MemoryLength.</summary>
    public int durationOverride = 0;

    [Serializable]
    public class MoodWeight
    {
        public string mood = "";
        public int weight = 10;
    }

    /// <summary>Returns moodOverride if set; otherwise weighted-random rolls a mood keyword from moods.</summary>
    public string RollMood(string moodOverride = "")
    {
        if (!string.IsNullOrEmpty(moodOverride)) return moodOverride;
        if (moods == null || moods.Count == 0) return "";

        var weights = new Dictionary<string, int>();
        foreach (var m in moods)
        {
            if (m == null || string.IsNullOrEmpty(m.mood) || m.weight < 1) continue;
            if (weights.ContainsKey(m.mood)) weights[m.mood] += m.weight;
            else weights.Add(m.mood, m.weight);
        }
        if (weights.Count == 0) return "";
        return Utility.WeightedRandInDict(weights) ?? "";
    }
}

/// <summary>
/// Lightweight runtime talk-topic reference stored on a Memory_Entry.
/// Keeps only the topic ID, a single rolled mood keyword, relevant party/context trackers, and discussed listeners.
/// </summary>
[Serializable]
public class TalkTopicMemory
{
    public string topicID = "";
    public string moodKeyword = "";
    public List<int> relevantRefs = new List<int>();
    public Dictionary<string, string> contextStrings = new Dictionary<string, string>();
    public HashSet<int> discussedWithRefs = new HashSet<int>();

    [JsonIgnore]
    public TalkTopicDef Definition
    {
        get
        {
            if (string.IsNullOrEmpty(topicID) || scr_System_Serializer.current?.MasterList?.TalkTopics == null) return null;
            return scr_System_Serializer.current.MasterList.TalkTopics.GetByID(topicID);
        }
    }

    public bool HasUndiscussedListener(List<int> otherRefs)
    {
        if (otherRefs == null || otherRefs.Count == 0) return true;
        if (discussedWithRefs == null || discussedWithRefs.Count == 0) return true;
        foreach (var r in otherRefs)
        {
            if (!discussedWithRefs.Contains(r)) return true;
        }
        return false;
    }

    public void MarkDiscussedWith(IEnumerable<int> otherRefs)
    {
        if (otherRefs == null) return;
        if (discussedWithRefs == null) discussedWithRefs = new HashSet<int>();
        foreach (var r in otherRefs)
        {
            discussedWithRefs.Add(r);
        }
    }

    public string ResolveDisplayText()
    {
        var def = Definition;
        string key = def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : topicID;
        string text = LocalizeDictionary.QueryThenParse(key);

        if (contextStrings != null)
        {
            foreach (var kv in contextStrings)
            {
                if (string.IsNullOrEmpty(kv.Key)) continue;
                text = text.Replace(kv.Key, LocalizeDictionary.QueryThenParse(kv.Value ?? ""));
            }
        }

        if (relevantRefs != null && relevantRefs.Count > 0 && scr_System_CampaignManager.current != null)
        {
            var first = scr_System_CampaignManager.current.FindInstanceByID(relevantRefs[0]);
            if (first != null) text = text.Replace("$target$", first.CallName);
            for (int i = 0; i < relevantRefs.Count; i++)
            {
                var c = scr_System_CampaignManager.current.FindInstanceByID(relevantRefs[i]);
                if (c != null) text = text.Replace($"$target{i}$", c.CallName);
            }
        }

        return text;
    }
}
