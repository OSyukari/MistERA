using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class SocialReactionP2Tests
{
    static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    static void Seed(object target, string field, object value)
    {
        var type = target.GetType();
        FieldInfo fi = null;
        while (type != null && fi == null)
        {
            fi = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            type = type.BaseType;
        }
        Assert.IsNotNull(fi, $"Field {field} not found on {target.GetType().Name}");
        fi.SetValue(target, value);
    }

    [Test]
    public void P2_1_TalkTopicsEventsAndMoodKojoValid()
    {
        var dailyPath = Path.Combine(ProjectRoot, "Data/Events/CommandExpEvents/expEvent_command_daily.json");
        Assert.IsTrue(File.Exists(dailyPath), $"Missing {dailyPath}");
        var dailyRoot = JObject.Parse(File.ReadAllText(dailyPath));
        var topics = ((JArray)dailyRoot["TalkTopics"]?["list"])?.OfType<JObject>().ToList();
        var events = ((JArray)dailyRoot["ExplorationEvents"]?["list"])?.OfType<JObject>().ToList();
        Assert.IsNotNull(topics);
        Assert.IsNotNull(events);
        Assert.GreaterOrEqual(topics.Count, 12, "Expected at least 12 new TalkTopics");
        Assert.GreaterOrEqual(events.Count, 9, "Expected at least 9 new ExplorationEvents");

        foreach (var mood in new[] { "complaining", "excited", "amused", "tired", "proud" })
        {
            var kojoPath = Path.Combine(ProjectRoot, "Data/Personality/personality_default/commands", $"com_interaction_talk_topic_{mood}.json");
            Assert.IsTrue(File.Exists(kojoPath), $"Missing mood kojo {kojoPath}");
            var text = File.ReadAllText(kojoPath);
            var root = JObject.Parse(text);
            StringAssert.Contains("topic_owner", text, $"{mood} kojo missing topic_owner");
            StringAssert.Contains("topic_listener", text, $"{mood} kojo missing topic_listener");
            var zhDict = (JObject)root["Dictionary"]?["Entries"]?["zh-cn"];
            Assert.IsNotNull(zhDict, $"Missing zh-cn dictionary in {kojoPath}");
        }
    }

    [Test]
    public void P2_1_ActionPackageTalkSerializesActiveTopicFields()
    {
        var talkType = typeof(ActionPackage_Talk);
        foreach (var fieldName in new[] { "selectedTopicInstance", "selectedMemoryTopic", "selectedTopic", "selectedMoodKeyword", "topicOwnerRef" })
        {
            var fi = talkType.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(fi, $"Field {fieldName} missing on ActionPackage_Talk");
            Assert.IsNotNull(fi.GetCustomAttribute<JsonPropertyAttribute>(), $"Field {fieldName} must have [JsonProperty] for save/load safety");
        }
    }

    [Test]
    public void P2_2_PmsCareTraitsStatusAndKojoValid()
    {
        var traitsRoot = JObject.Parse(File.ReadAllText(Path.Combine(ProjectRoot, "Data/PawnDefs/Traits.json")));
        var groups = ((JObject)traitsRoot["Traits_Groups"]).Properties()
            .SelectMany(p => (JArray)p.Value)
            .OfType<JObject>()
            .ToList();
        foreach (var gid in new[] { "trait_SocialEncounter", "trait_Expressiveness" })
        {
            var g = groups.FirstOrDefault(x => (string)x["ID"] == gid);
            Assert.IsNotNull(g, $"Trait group {gid} missing");
            var tags = (g["tags"] as JArray)?.Select(t => (string)t).ToList() ?? new List<string>();
            CollectionAssert.DoesNotContain(tags, "do_not_use", $"{gid} must be enabled (do_not_use removed)");
        }

        var statusText = File.ReadAllText(Path.Combine(ProjectRoot, "Data/PawnDefs/Chara_Status.json"));
        StringAssert.Contains("chara_status_pms_soothed", statusText);

        var optPath = Path.Combine(ProjectRoot, "Data/Events/OnDialogue_Options/Opt_PMSCare.json");
        Assert.IsTrue(File.Exists(optPath), $"Missing {optPath}");
        var optText = File.ReadAllText(optPath);
        var optRoot = JObject.Parse(optText);
        StringAssert.Contains("requireSymptomaticPMS", optText);
        StringAssert.Contains("pms_hint_noticed", optText);
        StringAssert.Contains("pms_care_stay_count", optText);
        var zhEntries = (JObject)optRoot["Dictionary"]?["Entries"]?["zh-cn"];
        Assert.IsNotNull(zhEntries);
        Assert.IsTrue(zhEntries.Properties().Any(p => (string)p.Value == "照料"), "Opt_PMSCare must use exact label '照料'");

        foreach (var pers in new[] { "personality_default", "personality_base" })
        {
            var pmsKojo = Path.Combine(ProjectRoot, "Data/Personality", pers, "pms_care.json");
            Assert.IsTrue(File.Exists(pmsKojo), $"Missing {pmsKojo}");
            var kText = File.ReadAllText(pmsKojo);
            StringAssert.Contains("PMS_Talk_Hint", kText);
        }
    }

    [Test]
    public void P2_3_ActivityWrapUpAndPartyFollowEventsValid()
    {
        var actText = File.ReadAllText(Path.Combine(ProjectRoot, "Data/Events/Recreation/recreation_activity_events.json"));
        StringAssert.Contains("Activity_End_WrapUp", actText);

        var pfPath = Path.Combine(ProjectRoot, "Data/Events/PartyFollowEvents.json");
        Assert.IsTrue(File.Exists(pfPath), $"Missing {pfPath}");
        var pfText = File.ReadAllText(pfPath);
        JObject.Parse(pfText);
        StringAssert.Contains("PartyFollow_EnterPlayerBedroom", pfText);
        StringAssert.Contains("isPlayerPrivateRoom", pfText);
        StringAssert.Contains("notSelfRoomOwner", pfText);
        StringAssert.Contains("PartyFollow_PoliteLeave", pfText);
        StringAssert.Contains("RemoveFromPlayerParty", pfText);
        StringAssert.Contains("SetPartyLeaveSnooze", pfText);

        foreach (var pers in new[] { "personality_default", "personality_base" })
        {
            var kojoPath = Path.Combine(ProjectRoot, "Data/Personality", pers, "party_follow_and_activity.json");
            Assert.IsTrue(File.Exists(kojoPath), $"Missing {kojoPath}");
            var kText = File.ReadAllText(kojoPath);
            StringAssert.Contains("Activity_End_WrapUp", kText);
            StringAssert.Contains("PartyFollow_EnterPlayerBedroom", kText);
        }
    }

    [Test]
    public void P2_2_And_P2_3_RuntimeSymptomaticPmsAndEventConditionFields()
    {
        Character_Trainable actor = null;
        try
        {
            actor = ScriptableObject.CreateInstance<Character_Trainable>();
            Seed(actor, "referenceID", 1);
            Assert.IsFalse(actor.Stats.HasSymptomaticPMS(), "Fresh actor without PMS statuses must not report symptomatic PMS");

            Assert.IsTrue(Enum.IsDefined(typeof(Event.EventEntry.ExecutionType), "RemoveFromPlayerParty"));
            Assert.IsTrue(Enum.IsDefined(typeof(Event.EventEntry.ExecutionType), "SetPartyLeaveSnooze"));
        }
        finally
        {
            if (actor != null) UnityEngine.Object.DestroyImmediate(actor);
        }
    }
}
