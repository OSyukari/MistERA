using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class CampaignInheritanceTests
{
    const string Player = "campaign_erav_player";
    const string Companion = "campaign_erav_companion";

    [Test]
    public void PendingInheritance_SurvivesReloadAndConsumesOnce()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        const string ashleyID = "TCoAaL_Char_Ashley", andrewID = "TCoAaL_Char_Andrew";
        var oldControl = scr_System_CentralControl.current;
        var oldSerializer = scr_System_Serializer.current;
        var host = new GameObject("Inheritance fixture");
        host.SetActive(false);
        var created = new List<Character_Trainable>();
        var actors = new Dictionary<int, Character_Trainable>();
        var file = Path.GetTempFileName();

        Character_Trainable Spawn(int reference, string id)
        {
            var actor = ScriptableObject.CreateInstance<Character_Trainable>();
            created.Add(actor);
            actor.BaseID = id;
            typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, reference);
            actor.Relationships = new RelationshipManager();
            actor.Relationships.ReEstablishParent(actor);
            actors.Add(reference, actor);
            return actor;
        }

        void SetCap(Character_Relationship relation, int cap)
        {
            typeof(Character_Relationship).GetField("_trustCap", fields).SetValue(relation, cap);
            typeof(Character_Relationship).GetField("_trustCap_cached", fields).SetValue(relation, true);
        }

        // Seed empty destination slots so ImportScores needs no scene, localization or template lookups.
        Character_Relationship Slot(Character_Trainable owner, Character_Trainable other)
        {
            var slots = (Dictionary<int, Character_Relationship>)typeof(RelationshipManager)
                .GetField("relationships", fields).GetValue(owner.Relationships);
            var relation = new Character_Relationship();
            SetCap(relation, 25);
            slots.Add(other.RefID, relation);
            return relation;
        }

        PendingInheritance Inherit(JObject campaign)
        {
            var save = new JObject {
                ["SafeMode"] = scr_System_CentralControl.current.isSafeMode,
                ["Time"] = new JObject { ["startDate"] = "1980-08-01", ["currentDate"] = "1980-09-01" },
                ["Campaign"] = campaign
            };
            File.WriteAllText(file, save.ToString());
            var donor = CampaignInheritance.Read(file);
            donor.Inventory = donor.Sexual = false;
            donor.General = true;
            donor.Relationships = true;
            var args = new object[] { actors, null };
            typeof(CampaignInheritance).GetMethod("Apply", fields).Invoke(donor, args);
            return (PendingInheritance)args[1];
        }

        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            scr_System_Serializer.current.MasterList = new MasterList();
            var xp = scr_System_Serializer.current.index_Experiences;
            xp.List.Add(new ExperienceClass { ExperienceID = "test_general" });
            xp.List.Add(new ExperienceClass { ExperienceID = "test_disabled", tags = new List<string> { "nsfw" } });
            xp.RegisterAllID(new List<string>());
            var player = Spawn(0, "new_player");
            var pending = Inherit(JObject.Parse(@"{'Characters':{
                '0':{'baseID':'old_player','Relationships':{'relationships':{'41':{'relationshipScores':[0,15,0,0,0]}}}},
                '41':{'baseID':'TCoAaL_Char_Ashley','Relationships':{'relationships':{'42':{'relationshipScores':[400,21,0,0,0]}}}},
                '42':{'baseID':'TCoAaL_Char_Andrew','Relationships':{'relationships':{'41':{'relationshipScores':[85.5,34,0,0,0]}}},
                      '_Skills':{'experienceLogs':{'test_general':12.5,'test_disabled':7}}},
                '43':{'baseID':'ambiguous','_Skills':{'experienceLogs':{'test_general':1}}},
                '44':{'baseID':'ambiguous','_Skills':{'experienceLogs':{'test_general':2}}}
            }}"));
            Assert.AreEqual(2, pending.Count);
            var worker = Spawn(41, ashleyID);
            worker.fallbackPoolID = "temporary";
            Assert.IsFalse(pending.TryConsume(worker, actors));
            actors.Remove(worker.RefID);
            var ashley = Spawn(42, ashleyID); // This ID belonged to Andrew in the donor.
            var fromPlayer = Slot(player, ashley);
            Assert.IsTrue(pending.TryConsume(ashley, actors));
            Assert.AreEqual(15f, fromPlayer.Goodwill_Base);
            Assert.AreEqual(1, pending.Count);
            fromPlayer.ModRelationValue(RelationshipScoreType.Goodwill, 2);
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(
                new scr_System_CampaignManager_Serializable { PendingInheritance = pending }, UtilityEX.SerializerSettings);
            var saved = JObject.Parse(json);
            Assert.IsFalse(json.Contains("test_disabled"));
            pending = Newtonsoft.Json.JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(
                json, UtilityEX.SerializerSettings).PendingInheritance;
            Assert.IsFalse(pending.TryConsume(ashley, actors));
            var andrew = Spawn(73, andrewID);
            var duplicate = Spawn(74, andrewID);
            Assert.IsFalse(pending.TryConsume(andrew, actors));
            actors.Remove(duplicate.RefID);
            var forward = Slot(ashley, andrew);
            var reverse = Slot(andrew, ashley);
            Assert.IsTrue(pending.TryConsume(andrew, actors));
            Assert.AreEqual(12.5f, andrew.Skills.GetExperience("test_general"));
            Assert.AreEqual(0f, andrew.Skills.GetExperience("test_disabled"));
            Assert.AreEqual(21f, forward.Goodwill_Base);
            Assert.AreEqual(400f, forward.Trust_Base);
            Assert.AreEqual(85.5f, reverse.Trust_Base);
            Assert.AreEqual(34f, reverse.Goodwill_Base);
            Assert.AreEqual(17f, fromPlayer.Goodwill_Base);
            Assert.AreEqual(0, pending.Count);
            Assert.IsFalse(pending.TryConsume(andrew, actors));

            // Inherit the midway save again, this time with Andrew present first.
            saved["Characters"] = JObject.Parse(@"{'0':{'baseID':'new_player'},'42':{'baseID':'TCoAaL_Char_Ashley'}}");
            actors.Remove(ashley.RefID);
            actors.Remove(andrew.RefID);
            andrew = Spawn(75, andrewID);
            pending = Inherit(saved);
            Assert.AreEqual(12.5f, andrew.Skills.GetExperience("test_general"));
            Assert.AreEqual(1, pending.Count);
            var laterAshley = Spawn(83, ashleyID);
            var laterForward = Slot(laterAshley, andrew);
            var laterReverse = Slot(andrew, laterAshley);
            Assert.IsTrue(pending.TryConsume(laterAshley, actors));
            Assert.AreEqual(21f, laterForward.Goodwill_Base);
            Assert.AreEqual(34f, laterReverse.Goodwill_Base);
            Assert.AreEqual(400f, laterForward.Trust_Base);
            Assert.AreEqual(85.5f, laterReverse.Trust_Base);
            Assert.AreEqual(0, pending.Count);

            // Both participants present at campaign start. Replace existing Trust even above cap.
            var immediate = Slot(player, andrew);
            const RelationshipScoreType trust = RelationshipScoreType.Trust;
            immediate.ModRelationValue(trust, 30);
            Assert.AreEqual(25f, immediate.Trust_Base);
            Inherit(JObject.Parse(@"{'Characters':{
                '0':{'baseID':'old_player','Relationships':{'relationships':{'42':{'relationshipScores':[400,300,0,0,0]}}}},
                '42':{'baseID':'TCoAaL_Char_Andrew'}
            }}"));
            Assert.AreEqual(400f, immediate.Trust_Base);
            Assert.AreEqual(300f, immediate.Goodwill_Base);
            var restored = Newtonsoft.Json.JsonConvert.DeserializeObject<Character_Relationship>(
                Newtonsoft.Json.JsonConvert.SerializeObject(immediate, UtilityEX.SerializerSettings), UtilityEX.SerializerSettings);
            SetCap(restored, 25);
            Assert.AreEqual(400f, restored.Trust_Base);
            restored.ModRelationValue(trust, 5);
            Assert.AreEqual(400f, restored.Trust_Base);
            restored.ModRelationValue(trust, -10);
            Assert.AreEqual(390f, restored.Trust_Base);
            SetCap(restored, 150);
            restored.ModRelationValue(trust, 5);
            Assert.AreEqual(390f, restored.Trust_Base);
            SetCap(restored, 525);
            restored.ModRelationValue(trust, 5);
            Assert.AreEqual(395f, restored.Trust_Base);
            SetCap(restored, 25);
            restored.ModRelationValue(trust, -380);
            Assert.AreEqual(15f, restored.Trust_Base);
            restored.ModRelationValue(trust, 20);
            Assert.AreEqual(25f, restored.Trust_Base);

            Inherit(JObject.Parse(@"{'Characters':{
                '0':{'baseID':'old_player','Relationships':{'relationships':{'42':{'relationshipScores':[-4,-3,-2,-1,-5]}}}},
                '42':{'baseID':'TCoAaL_Char_Andrew'}
            }}"));
            AssertScores(immediate, 0);
            var legacy = Newtonsoft.Json.JsonConvert.DeserializeObject<Character_Relationship>(
                @"{'relationshipScores':[-4,-3,-2,-1,-5]}", UtilityEX.SerializerSettings);
            AssertScores(legacy, 0);
            SetCap(legacy, 25);
            for (int i = 0; i < 5; i++)
            {
                legacy.ModRelationValue((RelationshipScoreType)i, 3);
                legacy.ModRelationValue((RelationshipScoreType)i, -10);
            }
            AssertScores(legacy, 0);
            for (int i = 0; i < 5; i++) legacy.ModRelationValue((RelationshipScoreType)i, 1.5f);
            AssertScores(legacy, 1.5f);

            var penalty = new RelationshipType();
            typeof(RelationshipType).GetField("RelationshipMod", fields).SetValue(penalty, new[] {-2,-2,-2,-2,-2});
            typeof(Character_Relationship).GetField("_target", fields).SetValue(legacy, andrew);
            typeof(Character_Relationship).GetField("relationshipTypeID_Personal", fields).SetValue(legacy, "penalty");
            typeof(Character_Relationship).GetField("_Relationship_Personal", fields).SetValue(legacy, penalty);
            legacy.Manager = player.Relationships;
            Assert.AreEqual(-2f, legacy.Trust_Bonus);
            Assert.AreEqual(0f, legacy.Trust);
            Assert.AreEqual(0f, legacy.Trust_Raw);
            Assert.AreEqual(0f, legacy.Goodwill_Raw);
            Assert.AreEqual(0f, legacy.Desire_Raw);
            Assert.AreEqual(0f, legacy.Badwill_Raw);
            Assert.AreEqual(0f, legacy.Fear_Raw);
            AssertScores(legacy, 1.5f);
            legacy.ModRelationValue(RelationshipScoreType.Fear, 1);
            Assert.AreEqual(-0.5f, legacy.Positivity_Raw);
            Assert.AreEqual(-0.5f, legacy.Friendliness_Raw);
        }
        finally
        {
            scr_System_CentralControl.current = oldControl;
            scr_System_Serializer.current = oldSerializer;
            foreach (var actor in created) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
            File.Delete(file);
        }
    }

    static void AssertScores(Character_Relationship relation, float expected)
    {
        Assert.AreEqual(expected, relation.Trust_Base);
        Assert.AreEqual(expected, relation.Goodwill_Base);
        Assert.AreEqual(expected, relation.Desire_Base);
        Assert.AreEqual(expected, relation.Badwill_Base);
        Assert.AreEqual(expected, relation.Fear_Base);
    }

    [Test]
    public void Eligibility_RequiresThirtyFullDays()
    {
        var start = new DateTime(2024, 2, 1, 7, 30, 0);
        var threshold = start.AddDays(30);
        Assert.IsFalse(CampaignInheritance.Eligible(start, start.AddDays(-1)));
        Assert.IsFalse(CampaignInheritance.Eligible(start, threshold.AddTicks(-1)));
        Assert.IsTrue(CampaignInheritance.Eligible(start, threshold));
        Assert.IsTrue(CampaignInheritance.Eligible(start, start.AddDays(120)));
    }

    [Test]
    public void Identity_UsesOriginalTemplateWhenLegacyRoleReplacedBaseID()
    {
        var actor = new JObject { ["baseID"] = "ErAV_Companion", ["referenceID"] = 123 };
        Assert.AreEqual("ErAV_Companion", CampaignInheritance.Identity(actor));
        actor["baseTemplateID"] = "";
        Assert.AreEqual("ErAV_Companion", CampaignInheritance.Identity(actor));
        actor["baseTemplateID"] = "ErAV_Kanade";
        Assert.AreEqual("ErAV_Kanade", CampaignInheritance.Identity(actor));
        actor["baseID"] = "worker_A";
        actor["baseTemplateID"] = "shared_generator";
        Assert.AreEqual("worker_A", CampaignInheritance.Identity(actor));
        actor["baseID"] = "worker_B";
        Assert.AreEqual("worker_B", CampaignInheritance.Identity(actor));
    }

    static JObject Read(string file)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "Data/FactionDefs/JP_World/ErAV", file + ".json");
        return JObject.Parse(File.ReadAllText(path));
    }

    [Test]
    public void Projection_PreservesFirstPartnerAndFractionalProgressWithoutLoadingOldTypes()
    {
        var read = typeof(CampaignInheritance).GetMethod("Project",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(read);
        var file = Path.GetTempFileName();
        try
        {
            var source = JObject.Parse(@"{
                'Version':'old', 'SafeMode':false,
                'Time':{'startDate':'1980-08-01T07:00:00','currentDate':'1980-09-01T07:00:00'},
                'Campaign':{'Map':{'$type':'DeletedWorld, DeletedAssembly'}, 'Characters':{
                    '0':{'referenceID':0,'baseID':'old_player',
                        'Body':{'body':[{'internals':[{'baseID':'part','firstExperience':123}]}]},
                        'Memory':{'entries':{'123':{'interactions':[{'targets':[42]}]},'456':{'irrelevant':true}}},
                        'Relationships':{'relationships':{'42':{'relationshipScores':[10,11,12,13,14]}}},
                        '_Skills':{'experienceLogs':{'test':1.5}}},
                    '42':{'baseID':'companion'}}},
                'EventChains':[{'$type':'RemovedChain, MissingMod'}]}");
            File.WriteAllText(file, source.ToString());
            JObject Project(bool header) => (JObject)read.Invoke(null, new object[] { file, header });
            Assert.IsNull(Project(true)["Campaign"]);
            var data = Project(false);
            var player = (JObject)data["Campaign"]["Characters"]["0"];
            Assert.IsNull(data["Campaign"]["Map"]);
            Assert.IsNull(data["EventChains"]);
            Assert.IsTrue(InheritedHistory.HasRecords(player));
            Assert.AreEqual(42, (int)player["Memory"]["entries"]["123"]["interactions"][0]["targets"][0]);
            Assert.IsNull(player["Memory"]["entries"]["456"]);
            Assert.AreEqual(1.5f, (float)player["_Skills"]["experienceLogs"]["test"]);
            Assert.AreEqual(14, (int)player["relationships"]["42"]["relationshipScores"][4]);
            File.WriteAllText(file, source.ToString().TrimEnd('}'));
            var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => Project(false));
            Assert.IsInstanceOf<InvalidDataException>(error.InnerException);
        }
        finally { File.Delete(file); }
    }

    [TestCase("campaign_jp_sandbox_free", "jp_companion_with", false)]
    [TestCase("campaign_jp_sandbox_erav", "erav_companion_kanade", true)]
    [TestCase("campaign_jp_sandbox_erav", "erav_companion_custom", true)]
    public void SelectedRoles_KeepIdentityAndIsolateDebtStart(string start, string choice, bool debt)
    {
        var config = Read("campaign")["CampaignSettings"]["list"].Single(x => (string)x["ID"] == "campaign_erav");
        var root = (JObject)config["extraOptions"].Single(x => (string)x["ID"] == start);
        var selected = root.Descendants().OfType<JObject>().Single(x => (string)x["ID"] == choice);
        var selection = new CampaignStartSelection
        {
            campaign = config.ToObject<CampaignSettings>(),
            rootOption = root.ToObject<CampaignSettings_ExtraOptions>(),
            selectedOptions = { selected.ToObject<CampaignSettings_ExtraOptions>() }
        };
        var playerInit = root["initializers"].Single(x => (string)x["initClass"] == "campaign_init_playerNameIDs");
        var companionInit = selected["initializers"].Single(x => (string)x["initClass"] == "campaign_init_companion");
        Assert.AreEqual("", (string)playerInit["initArguments"][0]);
        Assert.AreEqual("", (string)companionInit["initArguments"][1]);

        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            actor.BaseID = "chosen_template";
            CampaignRoles.Assign(actor, selection, "player");
            Assert.IsTrue(CampaignRoles.Has(actor, "campaign_player"));
            Assert.AreEqual(debt, CampaignRoles.Has(actor, Player));
            Assert.IsFalse(CampaignRoles.Has(actor, Companion));

            // A change in the selected slot's data must reach the actor without any code changes.
            selection.selectedOptions.Single().subOptions.Single(g => g.characterSlot != null)
                .characterSlot.roleTags.Add("custom_role");
            CampaignRoles.Assign(actor, selection, "companion");
            Assert.IsTrue(CampaignRoles.Has(actor, "custom_role"));
            Assert.IsTrue(CampaignRoles.Has(actor, "campaign_companion"));
            Assert.AreEqual(debt, CampaignRoles.Has(actor, Companion));
            Assert.IsFalse(CampaignRoles.Has(actor, Player));
            Assert.AreEqual("chosen_template", actor.BaseID);
        }
        finally { UnityEngine.Object.DestroyImmediate(actor); }
    }

    static JToken Binding(JToken validators, string key)
        => validators.Single(v => (v["refKeys"] ?? v["refkeys"]).Values<string>().Contains(key));

    static void AssertScope(JToken validator, string role)
    {
        Assert.AreEqual("CampaignRole_Unrestricted", (string)validator["baseScope"]);
        Assert.AreEqual(role, validator["extraScopeArguments"].Values<string>().Single());
    }

    static void AssertRole(JToken validator, string role)
    {
        Assert.IsTrue(validator["chara_conditions"].Any(c => c["parameters"] is JArray args &&
            args.Values<string>().SequenceEqual(new[] { "hasCampaignRole", role })), role);
    }

    static JToken Event(string id, string trigger, string folder = "")
    {
        var ev = Read("Events/" + folder + id)["Events"]["list"].Single(e => (string)e["ID"] == id);
        Assert.AreEqual(trigger, (string)ev["trigger"]);
        AssertRole(ev["SelfValidator"], Player);
        return ev;
    }

    [Test]
    public void OpeningAndDialogue_SelectCompanionWithCorrectPresenceRules()
    {
        var opening = Event("Opening_ErAV", "OnCampaignStart");
        AssertScope(Binding(opening["TargetValidators"], "kanade"), Companion);
        var dialogue = Event("Kanon_Dialogue", "OnDialogue");
        var present = Binding(dialogue["TargetValidators"], "kanade");
        AssertRole(present, Companion);
        Assert.AreEqual("AllCharaInSelfRoom", (string)present["baseScope"]);
        Assert.IsTrue((bool)present["allowEventOnMinTargetCountMiss"]);
        var discuss = Event("Kanade_DiscussAV", "OnDialogue_Options");
        AssertRole(Binding(discuss["TargetValidators"], "kanade"), Companion);
    }

    [Test]
    public void DebtQuest_BindsPersistentCompanionAndRestrictsInviteToEravPlayer()
    {
        var quest = (JObject)Read("Events/quest")["Events"]["quests"].Single(q => (string)q["questID"] == "erav_debt_tracker");
        AssertScope(Binding(quest["prerequisites"], "hero"), Player);
        var companion = Binding(quest["prerequisites"], "kanade");
        AssertScope(companion, Companion);
        Assert.IsTrue((bool)companion["persistTargets"]);
        var stage = quest.Descendants().OfType<JObject>().Single(s => (string)s["ID"] == "erav_debt_tracker_01_01_kanade");
        var invite = stage["chara_overrides"]["kanade"]["AcceptanceMods"].Single(m =>
            (string)m["Requirement_ActionPackage"]["targetComID"] == "com_interaction_partyInvite");
        Assert.AreEqual(Player, invite["TargetReq"]["requireActorTags"].Values<string>().Single());
    }

    [TestCase("Kanon_Opt_AcceptOffer", "eq", 0)]
    [TestCase("Kanon_Opt_ExplainDebt", null, 0)]
    [TestCase("Kanon_Opt_ExplainService", "gte", 2)]
    [TestCase("Kanon_Opt_RentFilmstudio", "gte", 2)]
    [TestCase("Kanon_IntroduceActress", "eq", 2)]
    [TestCase("Kanon_EvaluateActress", "eq", 2)]
    [TestCase("Kanon_EvaluateStudio", "eq", 2)]
    public void KanonOptions_KeepPlayerAndQuestConditions(string id, string operand, int value)
    {
        var option = Event(id, "OnDialogue_Options", "OnDialogue_Options/");
        var conditions = option["SelfValidator"]["chara_conditions"];
        if (operand == null)
            Assert.IsTrue(conditions.Any(c => c["requireFactionDebt"] != null));
        else
        {
            var offer = conditions.Select(c => c["requireKojoVariable"])
                .Single(v => (string)v?["variableID"] == "erav_kanon_offer");
            Assert.AreEqual(operand, (string)offer["operand"]);
            Assert.AreEqual(value, (int)offer["value"]);
        }
        if (id == "Kanon_IntroduceActress")
            AssertScope(Binding(option["TargetValidators"], "kanade"), Companion);
    }
}
