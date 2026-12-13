using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class CommandNarrationTests
{
    static void Seed(object target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    static Character_Trainable Actor(int id)
    {
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        Seed(actor, "referenceID", id);
        Seed(actor, "_callName", "Actor" + id);
        actor.Body = new Character_Body();
        Seed(actor.Body, "owner", actor);
        Seed(actor.Body, "body", new List<BodyPart_Instance> { new BodyPart_Instance() });
        actor.Stats.DebugForceConscious = true;
        return actor;
    }

    static void SeedEvent(Character_Trainable actor, bool cum)
    {
        Seed(actor.Body, "Climax", true);
        Seed(actor.Body, "Cum", cum);
        typeof(Character_Body).GetProperty(nameof(Character_Body.ClimaxStartedThisRound)).SetValue(actor.Body, true);
    }

    // Exercise the production selector with localization keys in place of the campaign dictionary.
    static COM_Descriptions Selector(JToken command, string field)
    {
        var selector = command.SelectTokens("$.." + field).First().ToObject<COM_Descriptions>();
        foreach (var entry in selector.Entries)
            Seed(entry, "_texts", entry.texts.Select((key, index) => (key, index)).ToDictionary(x => x.index, x => x.key));
        return selector;
    }

    [Test]
    public void FrozenReceiverDoesNotReplayClimax()
    {
        var commands = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
            "../Data/COM_Defs/COM_sex/6_com_sex_P_cowgirl.json")))["COMs"]["list"];
        var after = Selector(commands.Single(c => (string)c["ID"] == "com_sex_P_cowgirl"), "description_after");
        var begin = Selector(commands.Single(c => (string)c["ID"] == "com_sex_P_cowgirl_force"), "description_begin");
        var previous = scr_System_Time.current;
        var campaign = scr_System_CampaignManager.current;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var oldCache = cache.GetValue(null);
        var host = new GameObject("Narration test clock");
        host.SetActive(false);
        Character_Trainable player = null, npc = null, other = null;
        try
        {
            var clock = scr_System_Time.current = host.AddComponent<scr_System_Time>();
            var dictionary = new Dictionary<string, string> {
                ["body_equipment_strapon_magic"] = "Magic", ["body_equipment_strapon_horse"] = "Horse",
                ["bodyPart_internal_penis"] = "Natural"
            };
            foreach (var suffix in new[] { "autosuccess", "autofailure", "forcedsuccess", "forcedfailure", "success", "failure" })
                dictionary.Add("ui_diceroll_" + suffix, suffix);
            cache.SetValue(null, dictionary);
            player = Actor(0);
            npc = Actor(1);
            var ep = new EvaluationPackage();
            Seed(ep, "doerCache", player);
            Seed(ep, "receiverCache", npc);
            SeedEvent(npc, true);
            Assert.IsTrue(npc.CompareStatValue("isCumReady", LogicalOperand.eq, "true"));
            Assert.AreEqual(1, after.GetText(ref ep).Split('\n').Length);

            clock.timeStop = TimestopState.timestop;
            npc.Body.NotifyStimulated();
            Assert.IsFalse(npc.ClimaxedThisRound);
            for (int round = 0; round < 2; round++)
            {
                npc.Body.ClearLastInteractedRefs();
                Assert.IsTrue(npc.Body.isClimaxing(true), "Preserve frozen mechanical state");
                Assert.IsFalse(npc.Body.CheckClimax(null, out var occurred));
                Assert.IsFalse(occurred);
                Assert.AreEqual(0, npc.Body.ClimaxOccurrenceCount);
                Assert.IsEmpty(ep.LogMessage_Climax(new MessageCollect()));
                StringAssert.IsMatch(@"^com_sex_P_cowgirl_force_description_begin_[456]$", begin.GetText(ref ep));
                StringAssert.IsMatch(@"^com_sex_P_cowgirl_description_after_2_[123]$", after.GetText(ref ep));
            }
            SeedEvent(player, false);
            StringAssert.IsMatch(@"^com_sex_P_cowgirl_description_after_[456]$", after.GetText(ref ep));
            other = Actor(2);
            var quietPair = new EvaluationPackage();
            Seed(quietPair, "doerCache", other);
            Seed(quietPair, "receiverCache", npc);
            var group = new ActionPackage_Sex();
            group.ListEP.Add(quietPair);
            group.ListEP.Add(ep);
            StringAssert.IsMatch(@"^com_sex_P_cowgirl_description_after_[456]$", after.GetText(group));
            // Give the two item instances distinct display names despite sharing one organ base.
            var items = new Dictionary<int, Item_Instance>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            Seed(scr_System_CampaignManager.current, "Index_ItemReferenceID", items);
            var organ = new BodyInternal_Instance();
            Seed(organ, "basePointer", new BodyInternal_Base { tags = new List<string> { "penis" } });
            ep.receiverInternal = organ;
            var playerResult = after.Entries.Single(e => e.texts.Contains("com_sex_P_cowgirl_description_after_4"));
            Seed(playerResult, "_texts", Enumerable.Range(0, playerResult.texts.Count)
                .ToDictionary(i => i, i => "$doer.firstname$ $receiver.p$"));
            foreach (var name in new[] { "Magic", "Horse" })
            {
                int id = items.Count + 1;
                items.Add(id, new Item_Instance { nameOverwrite = "body_equipment_strapon_" + name.ToLowerInvariant() });
                organ.AttachToOwner(npc, id);
                Assert.AreEqual("Actor0 " + name, after.GetText(group));
            }
            ep.receiverInternal = null;
            Assert.AreEqual("Actor0 Natural", after.GetText(group));
            // A nested condition cannot borrow a count from a different, quiet participant.
            var nested = new COM_Descriptions.Description_Entry {
                conditions = playerResult.conditions,
                Entries = { new COM_Descriptions.Description_Entry {
                    conditions = { new COM_Descriptions.Description_Entry.COMDesc_Conditions {
                        validateChara = new COM_Descriptions.Description_Entry.COMDesc_Conditions.Validator_Chara {
                            target = "doer", statID = "currentClimaxCount", operand = LogicalOperand.gte, value = "5"
                        }
                    } },
                    texts = { "nested" }
                } }
            };
            dictionary.Add("nested", "$doer.firstname$");
            Seed(other.Stats, "consecutiveClimaxCount", 5);
            var lines = new List<string>();
            nested.GetValidText(lines, group);
            Assert.IsEmpty(lines);
            Seed(player.Stats, "consecutiveClimaxCount", 5);
            nested.GetValidText(lines, group);
            CollectionAssert.AreEqual(new[] { "Actor0" }, lines);
            clock.timeStop = TimestopState.resuming_preupdate;
            Assert.IsFalse(npc.ClimaxedThisRound, "Resume must not replay the retained flags");
            SeedEvent(npc, true);
            Assert.AreEqual(2, after.GetText(ref ep).Split('\n').Length, "One result per participant");
            clock.timeStop = TimestopState.normal;
            npc.Body.ClearLastInteractedRefs();
            Assert.IsFalse(npc.Body.isClimaxing());
            Assert.IsFalse(npc.ClimaxedThisRound);
        }
        finally
        {
            scr_System_Time.current = previous;
            scr_System_CampaignManager.current = campaign;
            cache.SetValue(null, oldCache);
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(npc);
            Object.DestroyImmediate(other);
        }
    }
}
