using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class DialogueGreetingTests
{
    static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    static readonly string[] AllDialogueGreetingIDs =
    {
        "DialogueGreeting_Sex_Raped",
        "DialogueGreeting_Sex_Group",
        "DialogueGreeting_Sex_Duo",
        "DialogueGreeting_Sex_Solo",
        "DialogueGreeting_Traveling",
        "DialogueGreeting_Job",
        "DialogueGreeting_Activity",
        "DialogueGreeting_Recreation",
        "DialogueGreeting_Idle"
    };

    static readonly string[] NonResponsiveDictionaryKeys =
    {
        "event_DialogueGreeting_timeStopped",
        "event_DialogueGreeting_unconscious",
        "event_DialogueGreeting_sleeping"
    };

    [Test]
    public void DialogueGreetingEvent_CoversResponsiveChecksAllGreetingStatesAndCallback()
    {
        var path = Path.Combine(ProjectRoot, "Data/Events/DialogueGreeting.json");
        Assert.IsTrue(File.Exists(path), $"Missing {path}");
        var root = JObject.Parse(File.ReadAllText(path));

        var ev = ((JArray)root["Events"]["list"]).OfType<JObject>()
            .FirstOrDefault(x => (string)x["ID"] == DialogueGreetingUtility.EventID_DialogueGreeting);
        Assert.IsNotNull(ev, "DialogueGreeting event missing");

        var jsonText = ev.ToString();
        StringAssert.Contains("isTimeStopped", jsonText);
        StringAssert.Contains("isUnconscious", jsonText);
        StringAssert.Contains("isSleeping", jsonText);
        StringAssert.Contains(DialogueGreetingUtility.Callback_OpenFaceToFaceDialogue, jsonText);
        foreach (var greetingID in AllDialogueGreetingIDs)
        {
            StringAssert.Contains(greetingID, jsonText, $"Event missing GetKojoEntry call for {greetingID}");
        }

        foreach (var dictKey in NonResponsiveDictionaryKeys)
        {
            StringAssert.Contains(dictKey, jsonText, $"Event missing status key {dictKey}");
            Assert.IsNotEmpty((string)root["Dictionary"]["Entries"]["zh-cn"][dictKey], $"Missing zh-cn entry for {dictKey}");
            Assert.IsNotEmpty((string)root["Dictionary"]["Entries"]["en-us"][dictKey], $"Missing en-us entry for {dictKey}");
        }
    }

    [TestCase("personality_base")]
    [TestCase("personality_default")]
    public void DialogueGreetingKojo_CoversAllEntriesAndUsesResponseTemplate(string personalityID)
    {
        var found = new HashSet<string>();
        foreach (var fileName in new[] { "dialogue_greeting.json", "dialogue_greeting_nsfw.json" })
        {
            var path = Path.Combine(ProjectRoot, "Data/Personality", personalityID, fileName);
            Assert.IsTrue(File.Exists(path), $"Missing {path}");
            var root = JObject.Parse(File.ReadAllText(path));
            var list = (JArray)root["Character_Personalities"]["looselist"];
            foreach (var item in list.OfType<JObject>())
            {
                Assert.AreEqual(personalityID, (string)item["ID"]);
                var entry = (JObject)item["Entry"];
                var id = (string)entry["ID"];
                Assert.AreEqual("response", (string)entry["template"], $"{personalityID}/{id} must use response template");

                var variants = (JArray)entry["variants"];
                Assert.IsNotNull(variants);
                Assert.GreaterOrEqual(variants.Count, 1, $"{personalityID}/{id} needs at least one fallback variant");
                var responses = (JArray)variants[0]["responses"];
                Assert.IsNotNull(responses);
                Assert.GreaterOrEqual(responses.Count, 1, $"{personalityID}/{id} needs non-empty responses");
                found.Add(id);
            }
        }

        foreach (var expected in AllDialogueGreetingIDs)
        {
            CollectionAssert.Contains(found, expected, $"{personalityID} missing {expected}");
        }
    }

    [Test]
    public void ResponseTemplate_BindsDialogueGreetingPrefix()
    {
        var path = Path.Combine(ProjectRoot, "Docs/TextAuthoring/Templates/kojo/response.json");
        var root = JObject.Parse(File.ReadAllText(path));
        var bind = root["bind"].Select(x => (string)x).ToList();
        CollectionAssert.Contains(bind, "DialogueGreeting_");
    }
}
