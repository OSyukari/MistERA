using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

public class ActionPackage_Talk : ActionPackage
{
    public ActionPackage_Talk() : base()
    {
    }

    public ActionPackage_Talk(Job job, COM targetCOM, List<int> doer, List<int> receiver, int masterRef) : base(job, targetCOM, doer, receiver, masterRef)
    {
    }

    [JsonProperty] Knowledge_Instance selectedTopicInstance = null;
    [JsonProperty] TalkTopicMemory selectedMemoryTopic = null;
    [JsonProperty] string selectedTopic = string.Empty;
    [JsonProperty] string selectedMoodKeyword = string.Empty;
    [JsonProperty] int topicOwnerRef = -1;

    [JsonIgnore] public int TopicOwnerRef { get { return topicOwnerRef; } }
    [JsonIgnore] public string SelectedTopicID { get { return selectedTopic; } }
    [JsonIgnore] public string SelectedMoodKeyword { get { return selectedMoodKeyword; } }

    /// <summary>
    /// 3-tier kojo fallback keys for topic-driven chat:
    /// 1) baseEventID + "_" + topicID
    /// 2) baseEventID + "_" + moodKeyword
    /// 3) baseEventID (handled as normal fallback)
    /// </summary>
    public List<string> GetKojoFallbackKeys(string baseEventID)
    {
        if (string.IsNullOrEmpty(baseEventID) || string.IsNullOrEmpty(selectedTopic)) return null;
        var keys = new List<string>(2);
        keys.Add($"{baseEventID}_{selectedTopic}");
        if (!string.IsNullOrEmpty(selectedMoodKeyword))
            keys.Add($"{baseEventID}_{selectedMoodKeyword}");
        return keys;
    }

    string ResolveSelectedTopicText()
    {
        if (selectedMemoryTopic != null) return selectedMemoryTopic.ResolveDisplayText();
        if (!string.IsNullOrEmpty(selectedTopic)) return LocalizeDictionary.QueryThenParse(selectedTopic);
        return "";
    }

    [JsonIgnore]
    public override string DisplayName
    {
        get
        {
            if (nameOverwrite != "") return nameOverwrite;
            if (targetCOM != null && !string.IsNullOrEmpty(selectedTopic))
            {
                string baseid = COMVariantID >= 0 && COMVariantID < targetCOM.variants.Count ? targetCOM.variants[COMVariantID].displayName : targetCOM.displayName;
                nameOverwrite = LocalizeDictionary.QueryThenParse($"{baseid}_topic", LocalizeDictionary.QueryThenParse(baseid))
                    .Replace("$topic$", ResolveSelectedTopicText());
                return nameOverwrite;
            }
            else return base.DisplayName;
        }
    }

    [JsonIgnore]
    public override bool AllowJoining
    {
        get
        {
            return false;
        }
    }

    protected override bool PreEvaluate()
    {
        if (!base.PreEvaluate()) return false;
        if (targetCOM != null && targetCOM.ID == "com_interaction_talk_topic"
            && doer != null && doer.Count == 1
            && receiver != null && receiver.Count == 1
            && ActionPackage_Social.ShouldShowApologize(doer[0], receiver[0]))
        {
            isValid = false;
            return false;
        }
        return true;
    }

    public override int canJoinAP(Character_Trainable c, out List<int> doers, out List<int> receivers, out List<string> tooltips)
    {
        var tempPackage = this.Copy();

        base.canJoinAP(c, out doers, out receivers, out var ttps);

        tempPackage.ResetRequest(doers, receivers, this.masterRef);
        if (tempPackage.Validate())
        {
            tooltips = tempPackage.tooltip;
            return tempPackage.COMVariantID;
        }
        else
        {
            tooltips = tempPackage.tooltip;
            return -1;
        }
    }

    public override int canJoinAP(List<Character_Trainable> cs, out List<int> doers, out List<int> receivers, out List<string> tooltips)
    {
        var tempPackage = this.Copy();

        base.canJoinAP(cs, out doers, out receivers, out tooltips);

        tempPackage.ResetRequest(doers, receivers, this.masterRef);
        if (tempPackage.Validate()) return tempPackage.COMVariantID;
        else
        {
            tooltips = tempPackage.tooltip;
            return -1;
        }
    }

    protected override ActionPackage CopyPackage()
    {
        ActionPackage_Talk copy = new ActionPackage_Talk(job, targetCOM, DoerRefs, ReceiverRefs, masterRef);
        copy.SetVariantID(this.validVariant);
        copy.LoggedBegin = this.LoggedBegin;
        copy.duration = this.duration;
        copy.selectedTopic = this.selectedTopic;
        copy.selectedMoodKeyword = this.selectedMoodKeyword;
        copy.topicOwnerRef = this.topicOwnerRef;
        copy.selectedMemoryTopic = this.selectedMemoryTopic;
        copy.selectedTopicInstance = this.selectedTopicInstance;
        copy.CollectCopy(this);
        return copy;
    }

    class TopicCandidate
    {
        public Character_Trainable owner;
        public TalkTopicMemory memoryTopic;
        public Knowledge_Instance knowledge;
    }

    protected override void PackageBegin(MessageCollect m = null)
    {
        // Unified topic selection: recent non-expired memory talk topics (higher weight) + knowledge topics.
        var weights = new Dictionary<TopicCandidate, int>();
        bool debug = scr_System_CampaignManager.current.DebugMode;

        foreach (var i in Actors)
        {
            if (i == null) continue;
            var otherRefs = Actors.Where(a => a != null && a.RefID != i.RefID).Select(a => a.RefID).ToList();

            // 1. Non-expired memory talk topics not yet discussed with at least one listener.
            if (i.Memory != null)
            {
                var memEntries = i.Memory.GetValidTalkTopics(otherRefs);
                for (int idx = 0; idx < memEntries.Count; idx++)
                {
                    var memTopic = memEntries[idx].talkTopic;
                    if (memTopic == null || string.IsNullOrEmpty(memTopic.topicID)) continue;
                    // Recency bias: newest memory topics weigh highest, always above knowledge topics.
                    int memWeight = idx == 0 ? 12 : 9;
                    weights.Add(new TopicCandidate { owner = i, memoryTopic = memTopic }, memWeight);
                }
            }

            // 2. Existing Knowledge_Instance topics.
            if (i.Skills != null)
            {
                var topic = i.Skills.RandomTopicInstance(debug);
                if (topic != null)
                {
                    int interest = Math.Max(2, Math.Min(4, 1 + otherRefs.Count));
                    weights.Add(new TopicCandidate { owner = i, knowledge = topic }, interest);
                }
            }
        }

        var chosen = weights.Count > 0 ? Utility.WeightedRandInDict(weights) : null;
        selectedMemoryTopic = chosen?.memoryTopic;
        selectedTopicInstance = chosen?.knowledge;
        topicOwnerRef = chosen?.owner != null ? chosen.owner.RefID : -1;

        if (selectedMemoryTopic != null)
        {
            selectedTopic = selectedMemoryTopic.topicID;
            selectedMoodKeyword = selectedMemoryTopic.moodKeyword ?? "";
        }
        else if (selectedTopicInstance != null)
        {
            selectedTopic = selectedTopicInstance.baseKnowledge.baseID;
            selectedMoodKeyword = "";
        }
        else
        {
            selectedTopic = "";
            selectedMoodKeyword = "";
        }

        if (string.IsNullOrEmpty(selectedTopic) && targetCOM.fallbackCOMID != "")
        {
            this.targetCOMID = targetCOM.fallbackCOMID;
            this.targetCOMCache = null;
        }
        else
        {
            string topicText = ResolveSelectedTopicText();
            keyReplaceDictionary["$topic$"] = string.IsNullOrEmpty(topicText) ? "null" : topicText;
            if (chosen?.owner != null) keyReplaceDictionary["$topicOwner$"] = chosen.owner.CallName;
            if (!string.IsNullOrEmpty(selectedMoodKeyword)) keyReplaceDictionary["$topicMood$"] = selectedMoodKeyword;
        }

        base.PackageBegin(m);
    }

    protected override void Execution(MessageCollect m = null, List<Action> eventCollector = null)
    {
        base.Execution(m, eventCollector);

        // Mark memory topic as discussed with all other participating listeners (even on DC failure,
        // so the character does not immediately repeat the same story to the same listener).
        if (selectedMemoryTopic != null)
        {
            var listenerRefs = Actors.Where(a => a != null && a.RefID != topicOwnerRef).Select(a => a.RefID);
            selectedMemoryTopic.MarkDiscussedWith(listenerRefs);
        }

        if (executeSuccessful && !string.IsNullOrEmpty(selectedTopic) && selectedTopicInstance != null)
        {
            var expname = scr_System_Serializer.current.MasterList.Knowledges.GetByID(selectedTopic);
            if (expname != null)
            {
                foreach (var i in Actors)
                {
                    if (i.Skills == selectedTopicInstance.Owner) continue;
                    // base learning is 0.1;
                    i.Skills.AddKnowledgeScore(selectedTopic, 0.1);
                    if (m != null) m.exp.AddStats(i.RefID, expname.baseID, 0.1);
                }
            }
        }

        // Subtle PMS hint during player-involved talk: once per day per NPC when symptomatic,
        // flag daily kojo variable "pms_hint_noticed" = 1 (unlocking Opt_PMSCare) and append hint kojo.
        var player = scr_System_CampaignManager.current?.Player;
        if (player != null && Actors != null && Actors.Contains(player))
        {
            var targetCollector = m ?? this.job?.m;
            for (int idx = 0; idx < Actors.Count; idx++)
            {
                var npc = Actors[idx];
                if (npc == null || npc == player || npc.Stats == null || npc.Relationships == null) continue;
                if (npc.Stats.isConsciousnessUnconscious || npc.Stats.isSleeping) continue;
                if (!npc.Stats.HasSymptomaticPMS()) continue;

                var rel = npc.Relationships.FindRelationshipWith(player);
                if (rel == null) continue;
                if (npc.Relationships.GetKojoVariable(true, rel, "pms_hint_noticed") != 0) continue;

                npc.Relationships.SetKojoVariable(true, rel, "pms_hint_noticed", 1);

                var kol = new KojoCollector(npc, "PMS_Talk_Hint");
                kol.LoadRel(rel);
                kol = npc.Relationships.GetKOJOMessage_Suffix(kol, null);
                if (kol != null && targetCollector != null)
                {
                    targetCollector.AddKojo(kol);
                }
            }
        }
    }
}
