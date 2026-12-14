using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class RemoteCommunicationTests
{
    static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    static readonly string[] AllRemoteGreetingIDs =
    {
        "RemoteGreeting_Sex_Raped",
        "RemoteGreeting_Sex_Group",
        "RemoteGreeting_Sex_Duo",
        "RemoteGreeting_Sex_Solo",
        "RemoteGreeting_Traveling",
        "RemoteGreeting_Job",
        "RemoteGreeting_Activity",
        "RemoteGreeting_Recreation",
        "RemoteGreeting_Idle"
    };

    [Test]
    public void DebugRoomStart_GrantsOneCellphoneOnlyInDebugRoom()
    {
        var oldCampaign = scr_System_CampaignManager.current;
        var oldControl = scr_System_CentralControl.current;
        var oldSerializer = scr_System_Serializer.current;
        var host = new GameObject("Debug room phone test");
        host.SetActive(false);
        var player = ScriptableObject.CreateInstance<Character_Trainable>();
        var companion = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            serializer.MasterList = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(
                File.ReadAllText(Path.Combine(ProjectRoot, "Data/ItemDefs/MiscellaneousDefs.json")));
            serializer.MasterList.Items.RegisterAllID(new List<string>());
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(scr_System_CampaignManager);
            var items = new Dictionary<int, Item_Instance>();
            type.GetField("Index_ItemReferenceID", flags).SetValue(campaign, items);
            type.GetField("deletedRefIDs", flags).SetValue(campaign, new List<int>());
            type.GetField("refIDCounter", flags).SetValue(campaign, 1000000);
            type.GetField("Index_referenceID", flags).SetValue(campaign,
                new Dictionary<int,Character_Trainable> { [0] = player, [1] = companion });
            void StartIn(string campaignID)
            {
                type.GetField("CurrentCampaignID", flags).SetValue(campaign, campaignID);
                type.GetMethod("GrantDebugRoomPhone", flags).Invoke(campaign, null);
            }
            StartIn("campaign_starfarers");
            StartIn("campaign_erav");
            Assert.IsEmpty(items);
            StartIn("campaign_debug_room");
            Assert.AreEqual(1, player.Inventory.GetLocalItemCount("item_cellphone"));
            Assert.IsTrue(RemoteCommunicationUtility.HasRemoteCommItem(player));
            Assert.IsEmpty(companion.Inventory.ContentRefs);
            StartIn("campaign_debug_room");
            Assert.AreEqual(1, player.Inventory.GetLocalItemCount("item_cellphone"));
            Assert.AreEqual(1, items.Count);
        }
        finally
        {
            scr_System_CampaignManager.current = oldCampaign;
            scr_System_CentralControl.current = oldControl;
            scr_System_Serializer.current = oldSerializer;
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(companion);
            Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void CellphoneItem_HasAllowRemoteCommunicationTagAndLocalization()
    {
        var path = Path.Combine(ProjectRoot, "Data/ItemDefs/MiscellaneousDefs.json");
        var root = JObject.Parse(File.ReadAllText(path));

        var items = (JArray)root["Items"]["list"];
        var cellphone = items.OfType<JObject>().FirstOrDefault(x => (string)x["id"] == "item_cellphone");
        Assert.IsNotNull(cellphone, "item_cellphone missing from MiscellaneousDefs.json");

        var tags = cellphone["Tags"].Select(t => (string)t).ToList();
        CollectionAssert.Contains(tags, RemoteCommunicationUtility.Tag_AllowRemoteComm);

        Assert.IsNotEmpty((string)root["Dictionary"]["Entries"]["zh-cn"]["item_cellphone"]);
        Assert.IsNotEmpty((string)root["Dictionary"]["Entries"]["en-us"]["item_cellphone"]);
    }

    [Test]
    public void RemoteCommunicationEvent_CoversAnswerCheckAndAllGreetingStates()
    {
        var path = Path.Combine(ProjectRoot, "Data/Events/RemoteCommunication.json");
        var root = JObject.Parse(File.ReadAllText(path));

        var ev = ((JArray)root["Events"]["list"]).OfType<JObject>()
            .FirstOrDefault(x => (string)x["ID"] == RemoteCommunicationUtility.EventID_RemoteCall);
        Assert.IsNotNull(ev, "RemoteCommunication event missing");

        var jsonText = ev.ToString();
        StringAssert.Contains("canAnswerRemoteComm", jsonText);
        StringAssert.Contains(RemoteCommunicationUtility.Callback_OpenRemoteDialogue, jsonText);
        foreach (var greetingID in AllRemoteGreetingIDs)
        {
            StringAssert.Contains(greetingID, jsonText, $"Event missing GetKojoEntry call for {greetingID}");
        }

        Assert.IsNotEmpty((string)root["Dictionary"]["Entries"]["zh-cn"]["event_RemoteCommunication_noAnswer"]);
        Assert.IsNotEmpty((string)root["Dictionary"]["Entries"]["en-us"]["event_RemoteCommunication_noAnswer"]);
    }

    [TestCase("personality_base")]
    [TestCase("personality_default")]
    public void RemoteGreetingKojo_CoversAllEntriesAndUsesResponseTemplate(string personalityID)
    {
        var found = new HashSet<string>();
        foreach (var fileName in new[] { "remote_greeting.json", "remote_greeting_nsfw.json" })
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

        foreach (var expected in AllRemoteGreetingIDs)
        {
            CollectionAssert.Contains(found, expected, $"{personalityID} missing {expected}");
        }
    }

    [Test]
    public void ResponseTemplate_BindsRemoteGreetingPrefix()
    {
        var path = Path.Combine(ProjectRoot, "Docs/TextAuthoring/Templates/kojo/response.json");
        var root = JObject.Parse(File.ReadAllText(path));
        var bind = root["bind"].Select(x => (string)x).ToList();
        CollectionAssert.Contains(bind, "RemoteGreeting_");
    }

    [Test]
    public void FactionGenItemDistribution_FiltersByActorTagsAndScopeKeys()
    {
        var dist = new FactionGenItemDistribution
        {
            actorTags_any = new List<string> { "human", "humanoid" },
            excludeActorTags = new List<string> { "animal" }
        };

        Assert.IsTrue(FactionGeneratorUtility.MatchesItemDistribution(dist, "husband", new List<string> { "human", "male" }));
        Assert.IsTrue(FactionGeneratorUtility.MatchesItemDistribution(dist, "wife", new List<string> { "humanoid", "female" }));
        Assert.IsFalse(FactionGeneratorUtility.MatchesItemDistribution(dist, "pet", new List<string> { "animal", "dog" }));
        Assert.IsFalse(FactionGeneratorUtility.MatchesItemDistribution(dist, "hybrid", new List<string> { "humanoid", "animal" }));

        dist.scopeKeys = new List<string> { "husband" };
        Assert.IsTrue(FactionGeneratorUtility.MatchesItemDistribution(dist, "husband", new List<string> { "human" }));
        Assert.IsFalse(FactionGeneratorUtility.MatchesItemDistribution(dist, "wife", new List<string> { "human" }));
    }

    [Test]
    public void HouseholdGenerators_DistributesCellphoneToHumanActors()
    {
        var path = Path.Combine(ProjectRoot, "Data/FactionDefs/JP_World/Residential/HouseholdGenerators.json");
        var root = JObject.Parse(File.ReadAllText(path));
        var gens = (JArray)root["MapPlans"]["factionGenerator"];
        var couple = gens.OfType<JObject>().FirstOrDefault(x => (string)x["ID"] == "household_jp_couple_generic");
        Assert.IsNotNull(couple);

        var dists = (JArray)couple["itemDistributions"];
        Assert.IsNotNull(dists);
        Assert.GreaterOrEqual(dists.Count, 1);
        StringAssert.Contains("item_cellphone", dists.ToString());
    }

    [Test]
    public void JPSandboxPlayerHomes_DistributeCellphoneToHumanActors()
    {
        var templatesPath = Path.Combine(ProjectRoot, "Data/FactionDefs/JP_World/Residential/HomeTemplates.json");
        var templatesRoot = JObject.Parse(File.ReadAllText(templatesPath));
        var templateFactions = ((JArray)templatesRoot["MapPlans"]["factionInit"]).OfType<JObject>().ToList();
        foreach (var id in new[] { "jp_home_tpl_apt_1ldk", "jp_home_tpl_apt_2ldk", "jp_home_tpl_apt_4ldk", "jp_home_tpl_house_4ldk" })
        {
            var plan = templateFactions.FirstOrDefault(x => (string)x["ID"] == id);
            Assert.IsNotNull(plan, $"Missing home template {id}");
            var dists = (JArray)plan["itemDistributions"];
            Assert.IsNotNull(dists, $"{id} missing itemDistributions");
            StringAssert.Contains("item_cellphone", dists.ToString());
        }

        var eravPath = Path.Combine(ProjectRoot, "Data/FactionDefs/JP_World/ErAV/campaign.json");
        var eravRoot = JObject.Parse(File.ReadAllText(eravPath));
        var miyama = ((JArray)eravRoot["MapPlans"]["factionInit"]).OfType<JObject>()
            .FirstOrDefault(x => (string)x["ID"] == "ErAV_miyama_Household");
        Assert.IsNotNull(miyama, "Missing ErAV_miyama_Household");
        var miyamaDists = (JArray)miyama["itemDistributions"];
        Assert.IsNotNull(miyamaDists, "ErAV_miyama_Household missing itemDistributions");
        StringAssert.Contains("item_cellphone", miyamaDists.ToString());
    }
}
