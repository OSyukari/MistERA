using System;
using System.Collections.Generic;
using Newtonsoft.Json;

/// <summary>
/// A personality's NPC act sequence in a sex scene (Docs/Sex/Plan_SexActSelection.md): stages run in order, each picking
/// its acts from a tag pool for a rolled number of rounds; a sustain stage keeps its act running (the act the scene builds
/// up to) and alongside stages add a parallel act while it runs. Referenced by Character_Personality.sexBehaviorID.
/// </summary>
[Serializable]
public class SexBehaviorRoot
{
    public string ID = "";
    public List<SexBehaviorStage> stages = new List<SexBehaviorStage>();

    public int IndexOf(string stageID)
    {
        for (int i = 0; i < stages.Count; i++) if (stages[i].ID == stageID) return i;
        return -1;
    }
}

[Serializable]
public class SexBehaviorStage
{
    public string ID = "";
    // ---- pool: command tags and the act's organs (doer / receiver body tags), never command IDs ----
    /// <summary> the command carries any of these (empty = no check) </summary>
    public List<string> comTagsAny = new List<string>();
    /// <summary> the command carries all of these </summary>
    public List<string> comTagsAll = new List<string>();
    /// <summary> the command carries none of these </summary>
    public List<string> comTagsNot = new List<string>();
    /// <summary> the doer's act organ has any of these body tags (empty = no check) </summary>
    public List<string> doerBodyTagsAny = new List<string>();
    /// <summary> the receiver's act organ has any of these body tags (empty = no check) </summary>
    public List<string> receiverBodyTagsAny = new List<string>();
    /// <summary> the receiver's act organ has none of these body tags </summary>
    public List<string> receiverBodyTagsNot = new List<string>();

    /// <summary> rounds of this stage before moving on, rolled once per actor and stage within [min, max] </summary>
    public int minRounds = 1, maxRounds = 1;
    /// <summary> its act keeps running (repeats) and the sequence stays here: the act the scene builds up to </summary>
    public bool sustain = false;
    /// <summary> runs only while the named stage's act is running, as a parallel act - never as a stage of its own </summary>
    public string alongside = "";
    /// <summary> alongside: chance per round to add the parallel act </summary>
    public double chance = 1;
    /// <summary> lubricate the penetrated orifice first (actors who use items only - Job_Sex_Group.TryNPCLube) </summary>
    public bool lubeFirst = false;
    /// <summary> null = anyone; true = only a rapist of the scene; false = only a non-rapist </summary>
    public bool? rapist = null;

    [JsonIgnore] public bool IsAlongside { get { return !string.IsNullOrEmpty(alongside); } }

    public bool Matches(COM com)
    {
        if (com == null) return false;
        var tags = com.comTags;
        if (comTagsAny.Count > 0 && !Utility.ListContainsLoose(tags, comTagsAny)) return false;
        for (int i = 0; i < comTagsAll.Count; i++) if (!tags.Contains(comTagsAll[i])) return false;
        for (int i = 0; i < comTagsNot.Count; i++) if (tags.Contains(comTagsNot[i])) return false;
        if (doerBodyTagsAny.Count > 0 && !AnyOf(com.GetDoerActTags(), com.requirements.requirement.req_Doers.BodyTags, doerBodyTagsAny)) return false;
        if (receiverBodyTagsAny.Count > 0 && !AnyOf(com.GetReceiverActTags(false), com.requirements.requirement.req_Receivers.BodyTags, receiverBodyTagsAny)) return false;
        if (receiverBodyTagsNot.Count > 0 && AnyOf(com.GetReceiverActTags(false), com.requirements.requirement.req_Receivers.BodyTags, receiverBodyTagsNot)) return false;
        return true;
    }

    static bool AnyOf(List<string> a, List<string> b, List<string> wanted)
    {
        for (int i = 0; i < wanted.Count; i++)
        {
            if (a != null && a.Contains(wanted[i])) return true;
            if (b != null && b.Contains(wanted[i])) return true;
        }
        return false;
    }

    public int RollRounds()
    {
        int lo = Math.Max(1, minRounds), hi = Math.Max(lo, maxRounds);
        return Utility.Random.Next(lo, hi + 1);
    }
}

/// <summary> one actor's place in its sex behavior within a scene (Job_Sex_Group), saved with the scene </summary>
[Serializable]
public class SexBehaviorProgress
{
    public int stage = 0;
    public int rounds = 0;
    /// <summary> rounds this stage runs (rolled on entering it) </summary>
    public int goal = 1;
    /// <summary> the partner this sequence is with - a new partner starts over </summary>
    public int target = -1;
    /// <summary> consecutive tries in this stage that found nothing valid - skipped after a few </summary>
    public int stalls = 0;
}

[Serializable]
public class Index_SexBehaviors : I_IndexMergeable, I_IndexHasID
{
    public List<SexBehaviorRoot> list = new List<SexBehaviorRoot>();
    Dictionary<string, SexBehaviorRoot> ID_Dictionary = new Dictionary<string, SexBehaviorRoot>();

    public void MergeWith(I_IndexMergeable other)
    {
        var l = other as Index_SexBehaviors;
        if (l == null || l.list == null) return;
        list.AddRange(l.list);
    }

    public void RegisterAllID(List<string> messages)
    {
        messages.Add("Registering SexBehaviors with count " + list.Count);
        ID_Dictionary.Clear();
        foreach (var root in list)
        {
            if (root == null || string.IsNullOrEmpty(root.ID)) continue;
            // later definitions (mods / patches) override earlier ones
            ID_Dictionary[root.ID] = root;
        }
    }

    public SexBehaviorRoot GetByID(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return ID_Dictionary.TryGetValue(id, out var r) ? r : null;
    }
}
