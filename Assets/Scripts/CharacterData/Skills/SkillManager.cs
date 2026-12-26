
using JetBrains.Annotations;
using Newtonsoft.Json;
using QuikGraph;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static scr_panel_COMmanager;

public class SkillManager
{

    // float so fractional gains (eg. per-organ pain amounts) accumulate instead of being truncated per grant; old int saves load as-is
    [JsonProperty] protected Dictionary<string, float> experienceLogs = new Dictionary<string, float>();
    protected Dictionary<string, float> experienceLogs_currentRound = new Dictionary<string, float>();
    public List<string> ExperiencesToString(bool nsfw = false)
    {
        var newDict = experienceLogs.Concat(debug_experienceLogs).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => (g.Count() > 1 ? g.First().Value + g.Last().Value : g.Last().Value));
        var list = new List<string>();
        foreach (var i in newDict)
        {
            var expbase = scr_System_Serializer.current.index_Experiences.GetByID(i.Key);
            if (expbase == null) continue;
            if (expbase.tags.Contains("nsfw") != nsfw) continue;
            //var baseSkill = null;// scr_System_Serializer.current.GetByNameOrID_ExperienceBase(i.Key);
            // string append = baseSkill == null ? "" : baseSkill.DisplayAmountString;

            list.Add(LocalizeDictionary.QueryThenParse(i.Key) + ": " + i.Value.ToString("0.#"));// + append);
        }
        return list;
    }

    public void ResetExperienceByID(string id)
    {
        if (experienceLogs_currentRound.Count > 0) FinalizeExperience();
        if (experienceLogs.ContainsKey(id)) experienceLogs[id] = 0;
    }

    // Campaign creation only. Inherited XP can be fractional, and carries no round/debug grants.
    internal void ImportExperience(string id, float value, bool replaceRemainder)
    {
        if (replaceRemainder || !experienceLogs.TryGetValue(id, out float previous) || value > previous)
            experienceLogs[id] = value;
    }

    internal void RefreshInheritedSkills() => RefreshSkillsList();

    public void ModExperienceByID(string id, int value)
    {
        if (experienceLogs_currentRound.Count > 0) FinalizeExperience();
        if (experienceLogs.ContainsKey(id)) experienceLogs[id] = Math.Max(0, experienceLogs[id] + value);
    }

    // Unlike ModExperienceByID, this creates the entry if it does not yet exist.
    // Used by ExperienceInitializer at character generation time, when experienceLogs is empty.
    public void AddExperienceByID(string id, int amount)
    {
        if (scr_System_Serializer.current.index_Experiences.GetByID(id) == null) return;
        if (experienceLogs_currentRound.Count > 0) FinalizeExperience();
        if (!experienceLogs.ContainsKey(id)) experienceLogs.Add(id, 0);
        experienceLogs[id] = Math.Max(0, experienceLogs[id] + amount);
    }

    /// <summary>
    /// Called by Character_trainable postupdatetime3
    /// </summary>
    public void FinalizeExperience()
    {
        foreach (var kvp in experienceLogs_currentRound)
        {
            experienceLogs.TryGetValue(kvp.Key, out var existing);
            experienceLogs[kvp.Key] = existing + kvp.Value;
        }
        experienceLogs_currentRound.Clear();
    }

    [JsonIgnore] public Dictionary<string, float> debug_experienceLogs = new Dictionary<string, float>();

    /// <summary> Whole experience (truncated) - what conditions, skill requirements and events compare against. </summary>
    public int GetExperienceLevel(string expID)
    {
        return (int)GetExperience(expID);
    }

    /// <summary> Exact accumulated experience, including fractional gains. </summary>
    public float GetExperience(string expID)
    {
        this.experienceLogs.TryGetValue(expID, out var value);
        return value + (debug_experienceLogs.ContainsKey(expID) ? debug_experienceLogs[expID] : 0);
    }

    public void CheckExperienceGain(List<string> ownerTags, List<string> comTags, float amount, bool isDoer, ExperienceLog m = null, ISet<string> forbiddenExperienceIDs = null)
    {
        ownerTags = Utility.Distinct(ownerTags);
        comTags = Utility.Distinct(comTags);
        if (scr_System_CentralControl.current.LogPrefs.DLog_ExpGain) Debug.Log("CheckExperienceGain owner[" + String.Join("|", ownerTags) + "] com[" + String.Join("|", comTags) + "] amount[" + amount + "] isdoer[" + isDoer + "] m[" + (m == null ? "null" : "exist") + "]");
        foreach (var i in scr_System_Serializer.current.index_Experiences.List)
        {
            if (i.ExcludeCOMTags != null && i.ExcludeCOMTags.Count > 0)
            {
                if (comTags != null && comTags.Count > 0 && Utility.ListContainsLoose(i.ExcludeCOMTags, comTags)) continue;
            }
            if (i.ExcludeOwnerTags != null && i.ExcludeOwnerTags.Count > 0)
            {
                if (ownerTags != null && ownerTags.Count > 0 && Utility.ListContainsLoose(i.ExcludeOwnerTags, ownerTags)) continue;
            }
            if ((ownerTags == null || ownerTags.Count < 1) && i.RequiredOwnerTags != null && i.RequiredOwnerTags.Count > 0)
            {
                //Debug.Log("Checking " + i.ExperienceID + ", missing requiredOwnerTags");
                continue;
            }
            if ((comTags == null || comTags.Count < 1) && i.RequiredCOMTags != null && i.RequiredCOMTags.Count > 0)
            {
                //Debug.Log("Checking " + i.ExperienceID + ", missing RequiredCOMTags");
                continue;
            }
            if (isDoer && !i.ApplyToDoer)
            {
                // Debug.Log("Checking " + i.ExperienceID + ", not applying to doer");
                continue;
            }
            if (!isDoer && !i.ApplyToReceiver)
            {
                // Debug.Log("Checking " + i.ExperienceID + ", not applying to receiver");
                continue;
            }
            if (!Utility.ListContainsStrict(ownerTags, i.RequiredOwnerTags))
            {
                // Debug.Log("Checking " + i.ExperienceID + ", failed containstrict RequiredOwnerTags");
                continue;
            }
            if (!Utility.ListContainsStrict(comTags, i.RequiredCOMTags))
            {
                // Debug.Log("Checking " + i.ExperienceID + ", failed containstrict RequiredCOMTags");
                continue;
            }
            if (i.RequiredAnyCOMTags != null && i.RequiredAnyCOMTags.Count > 0)
            {
                if (comTags == null || comTags.Count < 1 || !Utility.ListContainsLoose(i.RequiredAnyCOMTags, comTags)) continue;
            }

            AddExperience(i, amount, m, forbiddenExperienceIDs);
        }
        Owner.Relationships.CheckPrideChange(ownerTags, comTags, amount, m);
    }

    protected void AddExperience(ExperienceClass i, float amount, ExperienceLog m = null, ISet<string> forbiddenExperienceIDs = null)
    {
        if (forbiddenExperienceIDs != null && !forbiddenExperienceIDs.Add(i.ExperienceID)) return;
        //Debug.Log("AddExperience " + i.ExperienceID);
        if (!experienceLogs_currentRound.ContainsKey(i.ExperienceID)) experienceLogs_currentRound.Add(i.ExperienceID, 0);
        if (i.CountTotal)
        {
            experienceLogs_currentRound[i.ExperienceID] += amount;
            if (m != null) m.AddExperience(Owner.RefID, i.ExperienceID, amount);
            //return (int)amount;
           // else Owner.InteractionJob.m.exp.AddExperience(Owner.RefID, i.ExperienceID, (int)amount);
            //scr_UpdateHandler.current.AddExperience(Owner.RefID, i.ExperienceID, (int)amount);
        }
        else
        {
            experienceLogs_currentRound[i.ExperienceID] += 1;
            if (m != null) m.AddExperience(Owner.RefID, i.ExperienceID, 1);
            //return 1;
           // else Owner.InteractionJob.m.exp.AddExperience(Owner.RefID, i.ExperienceID, 1);
            //scr_UpdateHandler.current.AddExperience(Owner.RefID, i.ExperienceID, 1);
        }
    }

    public void CheckExperienceGain(List<string> ownerTags, float amount, ExperienceLog m = null, ISet<string> forbiddenExperienceIDs = null)
    {   // for anything that ignores 
        Debug.Log($"CheckExperienceGain {Owner.FirstName}, {String.Join(" ", ownerTags)}");
        foreach (var i in scr_System_Serializer.current.index_Experiences.List)
        {
            if (i.ExcludeOwnerTags != null && i.ExcludeOwnerTags.Count > 0 && ownerTags != null && ownerTags.Count > 0
                && Utility.ListContainsLoose(i.ExcludeOwnerTags, ownerTags)) continue;
            if ((ownerTags == null || ownerTags.Count < 1) && i.RequiredOwnerTags != null && i.RequiredOwnerTags.Count > 0) continue;
            if (i.RequiredCOMTags != null && i.RequiredCOMTags.Count > 0) continue;
            if (i.RequiredAnyCOMTags != null && i.RequiredAnyCOMTags.Count > 0) continue;

            if (!Utility.ListContainsStrict(ownerTags, i.RequiredOwnerTags)) continue;

            AddExperience(i, amount, m, forbiddenExperienceIDs);
        }
        Owner.Relationships.CheckPrideChange(ownerTags, null, amount, m);
    }


    protected int ownerRefID = -1;
    private Character_Trainable owner = null;
    [JsonIgnore]
    public Character_Trainable Owner
    {
        get
        {
            if (owner == null && ownerRefID > -1)
            {
                owner = scr_System_CampaignManager.current.FindInstanceByID(ownerRefID);
            }
            return owner;
        }
    }

    public void ReEstablishParent(Character_Trainable owner)
    {
        this.owner = owner;
        this.ownerRefID = owner.RefID;
        RefreshSkillsList();
        RefreshKnowledgeInternal();
    }

    [JsonProperty] Dictionary<string, SkillInstance> skills = new Dictionary<string, SkillInstance>();

    internal SkillInstance GetSkill(string id)
    {
        if (id == null || skills == null || !skills.TryGetValue(id, out var skill)) return null;
        return skill?.BaseRef?.ID == id ? skill : null;
    }

    internal int LevelById(string id) => GetSkill(id)?.GetSkillLevel ?? 0;

    [JsonIgnore]
    public List<SkillInstance> Skills
    {
        get
        {
            if (skills == null) return new List<SkillInstance>();
            return skills.Values.ToList();
        }
    }
    public List<SkillInstance> GetSkills(bool nsfw = false)
    {
        var list = new List<SkillInstance>();
        foreach(var i in skills)
        {
            if (i.Value.BaseRef.tags.Contains("nsfw") != nsfw) continue;
            list.Add(i.Value);
        }
        return list;
    }

    public SkillManager() { }
    public SkillManager(Character_Trainable c)
    {
        this.ReEstablishParent(c);
    }

    public void UpdateAllSkills(List<Manageable.DailyReportHandler.MiscMessageEntry> messages)
    {
        List<string> msg1 = new List<string>();
        bool updated = false;
        foreach (var i in Skills)
        {
            msg1.Clear();
            int initialLevel = i.GetSkillLevel;
            int currentLevel = initialLevel;
            while (i.Upgrade(msg1))
            {
                currentLevel = i.GetSkillLevel;
            }
            if (initialLevel != currentLevel)
            {
                if (messages != null){
                    var s = LocalizeDictionary.QueryThenParse("ui_management_overview_daily_skill")
                        .Replace("$name$", Owner.CallName)
                        .Replace("$skill$", i.DisplayName)
                        .Replace("$prev$", $"{initialLevel}")
                        .Replace("$now$", $"{currentLevel}");
                    messages.Add(new Manageable.DailyReportHandler.MiscMessageEntry(s, msg1));
                }
                updated = true;
            }
        }
        if (updated) RefreshSkillsList();
    }

    /// <summary>
    /// Raises skillID to at least minLevel on Owner: first tops up missing gte/gt experience requirements across
    /// levels 1..minLevel and runs UpdateAllSkills(null); if still below minLevel, directly sets the level via
    /// SkillInstance.ForceLevel. Returns whether Owner's GetSkillLevel(skillID) now meets minLevel.
    /// </summary>
    public bool ForceSatisfySkillLevel(string skillID, int minLevel)
    {
        if (Owner == null || string.IsNullOrEmpty(skillID) || minLevel <= 0) return true;
        if (Owner.GetSkillLevel(skillID) >= minLevel) return true;

        if (!skills.TryGetValue(skillID, out var inst) || inst == null || inst.BaseRef == null)
        {
            RefreshSkillsList();
            if (!skills.TryGetValue(skillID, out inst) || inst == null || inst.BaseRef == null) return false;
        }

        var levels = inst.BaseRef.Levels;
        if (levels == null || levels.Count == 0) return false;
        int maxIdx = minLevel < levels.Count ? minLevel : levels.Count - 1;

        for (int lv = 1; lv <= maxIdx; lv++)
        {
            var req = levels[lv]?.requirements;
            if (req == null || req.entries == null || req.entries.Count == 0) continue;
            if (req is CharaSkill.RequireAll)
            {
                for (int i = 0; i < req.entries.Count; i++)
                    TopUpRequirementEntryExperiences(req.entries[i]);
            }
            else if (req is CharaSkill.RequireOne)
            {
                // Pick the first entry whose non-experience requirements aren't already broken if possible, else index 0
                int chosen = 0;
                for (int i = 0; i < req.entries.Count; i++)
                {
                    var e = req.entries[i];
                    if (e != null && e.requireGender == InteractionGenderType.none
                        && (e.requireBodyTag == null || e.requireBodyTag.Count == 0)
                        && (e.requireStatKeyword == null || e.requireStatKeyword.Count == 0))
                    {
                        chosen = i;
                        break;
                    }
                }
                TopUpRequirementEntryExperiences(req.entries[chosen]);
            }
        }

        UpdateAllSkills(null);
        if (Owner.GetSkillLevel(skillID) < minLevel)
            inst.ForceLevel(minLevel);

        return Owner.GetSkillLevel(skillID) >= minLevel;
    }

    void TopUpRequirementEntryExperiences(CharaSkill.RequirementEntry entry)
    {
        if (entry == null) return;
        if (entry.requireExperiences != null)
        {
            for (int i = 0; i < entry.requireExperiences.Count; i++)
            {
                var re = entry.requireExperiences[i];
                if (re == null || !re.isValid) continue;
                int target;
                if (re.operand == LogicalOperand.gte) target = re.value;
                else if (re.operand == LogicalOperand.gt) target = re.value + 1;
                else continue;

                int current = GetExperienceLevel(re.experienceID);
                if (current < target) AddExperienceByID(re.experienceID, target - current);
            }
        }
        if (entry.requireSumExperiences != null && entry.requireSumExperiences.isValid
            && entry.requireSumExperiences.experienceIDs != null && entry.requireSumExperiences.experienceIDs.Count > 0)
        {
            var rse = entry.requireSumExperiences;
            int target;
            if (rse.operand == LogicalOperand.gte) target = rse.value;
            else if (rse.operand == LogicalOperand.gt) target = rse.value + 1;
            else return;

            int sum = 0;
            for (int i = 0; i < rse.experienceIDs.Count; i++)
                sum += GetExperienceLevel(rse.experienceIDs[i]);
            if (sum < target)
                AddExperienceByID(rse.experienceIDs[0], target - sum);
        }
    }

    protected void RefreshSkillsList()
    {
        foreach (var sk in scr_System_Serializer.current.index_Skills.list)
        {
            if (!sk.ValidateChara(Owner)) { }// Debug.LogError("Refresh skill entry " + sk.ID + " failed validation on " + Owner.FirstName); 
            else if (!this.skills.ContainsKey(sk.ID)) this.skills.Add(sk.ID, sk.Instantiate());
        }


        foreach (var sk in this.skills) sk.Value.ReEstablishParent(Owner, sk.Key);

        var keys = this.skills.Keys.ToList();
        foreach (var i in keys)
        {
            if (skills.TryGetValue(i, out var sk) && sk.BaseRef == null)
            {
                skills.Remove(i);
                Debug.Log($"removing skill {sk.ID}");
            }
        }

        _availableSkillChecks = null;
    }

    public void RefreshAvailableSkillChecks()
    {
        _availableSkillChecks = null;
    }

    Dictionary<string, List<SkillInstance>> _availableSkillChecks = null;
    Dictionary<string, List<SkillInstance>> availableSkillChecks
    { 
        get
        {
            if (_availableSkillChecks == null)
            {
                _availableSkillChecks = new Dictionary<string, List<SkillInstance>>();
                foreach (var sk in this.skills)
                {
                    var uses = sk.Value.PossibleUses;
                    foreach (var u in uses)
                    {
                        if (u.skillUseTags == "") continue;
                        if (u.requirePermanentTags.Count > 0 && !Utility.ListContainsStrict(Owner.Stats.PermanentTags, u.requirePermanentTags)) continue;
                        if (!_availableSkillChecks.ContainsKey(u.skillUseTags)) _availableSkillChecks.Add(u.skillUseTags, new List<SkillInstance>());
                        _availableSkillChecks[u.skillUseTags].Add(sk.Value);
                    }
                }
            }
            return _availableSkillChecks;
        } }

    public int GetRelevantSkills(List<string> selftags, List<string> actiontags, EvaluationPackage.Modifiers mods, bool forAcceptance = false)
    {
        return GetRelevantSkills(selftags, actiontags, mods, out _, forAcceptance);
    }

    /// <summary>
    /// Same scan as the 3-arg overload (DC-check bonus, ActionPackage.CollectMods, when forAcceptance is false;
    /// Acceptance-Check bonus, EvaluationPackage.CalculateWillingness, when forAcceptance is true - each validUse
    /// entry opts into one, both, or neither via its allowDC/allowAC flags) but also reports whether any winning
    /// skill's matched validUse entry for this tag context allows a failed-attitude rescue (ActionPackage.TryRescueAttitude,
    /// DC-check only in practice). No separate re-scan of skills - this is the one query both paths share.
    /// </summary>
    public int GetRelevantSkills(List<string> selftags, List<string> actiontags, EvaluationPackage.Modifiers mods, out bool canRescue, bool forAcceptance = false)
    {
        int finalmod = 0, mod = 0;
        string skillName = "";
        List<string> extratags = null;
        List<SkillInstance> pastskills = new List<SkillInstance>();
        canRescue = false;
        if (actiontags.Count < 1) return finalmod;
        //Debug.Log($"checking skills tags {Owner.CallName} selftags {(selftags == null ? "NULL" : String.Join("|", selftags))} targettags {(actiontags == null ? "NULL" : String.Join("|", actiontags))}");
        foreach(var check in availableSkillChecks)
        {
            skillName = "";
            mod = 0;
            bool skCanRescue = false;
            if (!actiontags.Contains(check.Key)) continue;
            if (check.Value.Count < 1) continue;
           // Debug.Log($"checking skills tags {Owner.CallName} has {String.Join("|", actiontags)}, found valid {check.Key} with use {check.Value.Count}");
            foreach (var sk in check.Value)
            {
                if (sk.Check(selftags, actiontags, ref mod, ref skillName, ref extratags, pastskills, out bool thisCanRescue, forAcceptance))
                {
                    skCanRescue = thisCanRescue;
                 //   Debug.Log($"{Owner.CallName} skillcheck {skillName} success, {finalmod} {String.Join("|", extratags)} ");

                    // extra tags not used... and probably not containing desired extratags.
                }
                else
                {

             //       Debug.Log($"{Owner.CallName} skillcheck {sk.DisplayName} failed, {finalmod} {String.Join("|", extratags)} ");
                }
            }
            if (mod != 0)
            {
                mods.AddModifier(Owner.RefID, skillName, mod);
                finalmod += mod;
                if (skCanRescue) canRescue = true;
            }
        }
        return finalmod;
    }

    // KNOWLEDGE

    [JsonProperty] protected Dictionary<string, double> knowledges = new Dictionary<string, double>();

    protected Dictionary<string, Knowledge_Instance> KnowledgeInstances = new Dictionary<string, Knowledge_Instance>();

    public bool HasAnyKnowledge()
    {
        return knowledges != null && knowledges.Count > 0;
    }

    public double GetKnowledgeScore(string id)
    {
        if (KnowledgeInstances.TryGetValue(id, out var entry)) return entry.Score;
        else if (knowledges.TryGetValue(id, out var value)) return value;
        return 0f;
    }


    // knowledge about a specific person? 
    // add knowledge (list characters)

    // foreach knowledge, add a baseID tracker.
    // when new relationship added, if baseID match, then transfer that knowledge to target
    // on rel remove, do the reverse

    // secret should be treated differently.

    /*
    knowledge dont care who is knowledge holder 
    knowledge dont be restricted to single relationship since its related to world knowledge

    what about character specific knowledge? is this necessary though?
    character related knowledge should be in their social tab and character sheet
    why make redundant info?
    if its not a secret, then everything is open to public anyway

    knowledge are shared among a lot of ppl so structure would be good
    since it is standardized, do not allow customization
     */

    /*
    Secrets are relative, and important only to the secret holder
    only secret holder can be threatened with

    secret has special handling

     */

    // secret do care, as only the original holder is 


    // generic knowledge?

    Knowledge_Instance GetOrAddKnowledge(string id)
    {
        if (KnowledgeInstances.TryGetValue(id, out var entry)) return entry;

        var basekn = scr_System_Serializer.current.MasterList.Knowledges.GetByID(id);
        if (basekn == null) return null;
        var knentry = new Knowledge_Instance(basekn, this);

        if (knowledges.TryGetValue(id, out var value))
        {
            knentry.Score = value;
        }
        else
        {
            //knowledges.Add(id, 0);
        }
        this.KnowledgeInstances.Add(id, knentry);
        return knentry;
    }

    public string PrintKnowledges()
    {
        var str = new List<string>();
        foreach(var i in KnowledgeInstances)
        {
            str.Add($"{i.Key} {i.Value.Score}");
        }
        return String.Join("\n", str);
    }

    bool init_knowledge = false;
    void RefreshKnowledgeInternal()
    {
        if (init_knowledge) return;
        init_knowledge = true;
        if (knowledges == null) knowledges = new Dictionary<string, double>();
        foreach (var i in this.knowledges.Keys.ToList())
        {
            GetOrAddKnowledge(i);
        }
    }

    /// <summary>
    /// Each topic clamped at 10%
    /// </summary>
    /// <returns></returns>
    public Knowledge_Instance RandomTopicInstance(bool guaranteeTopic = false)
    {
        RefreshKnowledgeInternal();
        var count = KnowledgeInstances.Count;
        if (count < 1) return null;
        if (!guaranteeTopic && count < 10 && Utility.Dice(1, 10) > count) return null;
        else
        {
            var kn = Utility.GetRandomElement(KnowledgeInstances);
            return kn.Value;
        }
    }

    public bool AddKnowledgeScore(string id, double score = 1, MessageCollect m = null)
    {
        var kn = GetOrAddKnowledge(id);
        if (kn.AddScore(score))
        {
            if (m != null) m.exp.AddStats(Owner.RefID, id, score);
            return true;
        }
        else return false;
    }

    /// <summary>
    /// Do not recursion
    /// </summary>
    /// <param name="id"></param>
    /// <param name="score"></param>
    public void SetKnowledgeScore(string id, double score)
    {
        knowledges[id] = score;
    }
}
