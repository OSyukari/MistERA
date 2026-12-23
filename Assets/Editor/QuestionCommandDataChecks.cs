using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Branch = Event.EventEntry.EventEntry_Branch;
using Question = Event.EventEntry.EventEntry_QuestionCommands;
using Line = Event.EventEntry.EventEntry_Line;

/// <summary>Check the shipped definitions with the runtime event types and candidate matcher.</summary>
public class QuestionCommandDataChecks
{
    const string Shared = "SimplifiedSexEvent";
    const string Night = "NightAssaultSexEvent";
    static string Data => Path.Combine(Application.dataPath, "..", "Data");
    static JObject Read(string file) =>
        JObject.Parse(File.ReadAllText(Path.Combine(Data, "Events", "Sex", file + ".json")));

    static Dictionary<string, Event.EventEntry> Entries(string file)
    {
        var json = Read(file)["Events"]["list"][0];
        var ev = JsonConvert.DeserializeObject<Event>(json.ToString(), UtilityEX.SerializerSettings);
        return ev.events.ToDictionary(entry => entry.label);
    }

    // Only authored COMs are needed here. Resolve their upgrade links without generating item
    // commands or registering a master list in the running game.
    static Index_COM Commands()
    {
        var root = Path.Combine(Data, "COM_Defs");
        var index = new Index_COM();
        foreach (string file in Directory.GetFiles(Path.Combine(root, "COM_sex"), "?_com_sex_*.json")
            .Concat(Directory.GetFiles(Path.Combine(root, "COM_sex_touch"), "com_touch_*.json")))
        {
            var source = JObject.Parse(File.ReadAllText(file))["COMs"];
            if (source != null) index.MergeWith(source.ToObject<Index_COM>());
        }
        index.RegisterAllID(new List<string>());
        foreach (var com in index.LIST.Where(c => c.IsUpgrade))
            index.GetByID(com.upgradeFrom).upgrades.Add(com);
        return index;
    }

    [TestCase(Shared)]
    [TestCase(Night)]
    public void CommandMenusRetainAuthoredChoicesAndNarration(string file)
    {
        var entries = Entries(file);
        var commands = Commands();
        var localization = Read(file + "_loc")["Dictionary"]["Entries"];
        var zh = file == Night ? Read(file)["Dictionary"]["Entries"]["zh-cn"] : localization["zh-cn"];
        var main = (Question)entries["act_select"];
        Assert.AreEqual("return_to_caller", main.onEmpty);
        Assert.AreEqual(file == Night ? 8 : 7, main.commandAliases.Count);
        Assert.IsInstanceOf<Question>(entries["foreplay_q"]);
        Assert.IsInstanceOf<Question>(entries[file == Night ? "lube_q" : "foreplay_sleep_q"]);
        foreach (var q in entries.Values.OfType<Question>())
        {
            QuestionCommandResolverChecks.AssertDistinctGroups(q, commands);
            Assert.IsTrue(entries.ContainsKey(q.onEmpty));
            Assert.IsTrue(q.npcDecides);
            Assert.AreEqual(1, q.options.Count(o => o.isDefaultCancel));
            var candidates = q.commandGroups.SelectMany(g => QuestionCommandResolver.Candidates(g, commands))
                .Select(c => c.ID).ToList();
            CollectionAssert.IsSubsetOf(q.commandAliases.Keys, candidates, q.label);
            if (file == Night && q.label == "foreplay_q")
            {
                CollectionAssert.Contains(candidates, "com_sex_oral_P");
                CollectionAssert.DoesNotContain(candidates, "com_sex_breast_oral_P");
            }
            foreach (var group in q.commandGroups)
            {
                var option = group.template;
                Assert.IsFalse(option.isDefaultAccept, "Automatic NPC choice changed");
                Assert.IsTrue(entries.ContainsKey(option.RunsAP ? option.apSuccessLabel : q.onSelected));
                if (option.RunsAP) Assert.IsTrue(entries.ContainsKey(option.apFailureLabel));
                if (q == main && !group.preparation)
                {
                    Assert.AreEqual(file == Shared, group.allowReverse);
                    Assert.AreEqual(0.5f, option.apPreviews.Single().minDoerStaminaPercent);
                    Assert.AreEqual(file == Night, option.apPreviews.Single().forceAccept);
                }
            }
            var bind = typeof(QuestionCommandResolver).GetMethod("Bind",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            foreach (var group in q.commandGroups.Where(g => !string.IsNullOrEmpty(g.commandRoute)))
            foreach (var com in QuestionCommandResolver.Candidates(group, commands))
            {
                var option = (Event.EventEntry.Options)bind.Invoke(null,
                    new object[] { q, group, com, group.doer, group.receiver, false });
                Assert.AreEqual(com.ID, option.apPreviews.Single().com);
                var root = com.IsUpgrade ? com.upgradeFrom : com.ID;
                if (!q.commandAliases.TryGetValue(root, out var alias)) alias = "generic";
                Assert.AreEqual(alias, QuestionCommandResolver.NarrationAlias(q, com));
                if (!group.template.RunsAP)
                {
                    Assert.AreEqual("lube_gate", option.apSuccessLabel);
                    var route = typeof(Event.EventEntry.Options).GetField("commandRoute",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    Assert.AreEqual(alias + "_go", route.GetValue(option), com.ID);
                    var go = (Branch)entries[alias + "_go"];
                    Assert.AreEqual((alias == "generic" ? "act" : alias) + "_s1", go.options[0].apSuccessLabel);
                }
                else if (alias != "generic")
                    Assert.AreEqual(q == main ? alias + "_s1" : alias, option.apSuccessLabel, com.ID);
            }
        }
        foreach (var line in entries.Values.OfType<Line>().Where(l => !string.IsNullOrEmpty(l.line)))
        {
            var key = line.line.Split('|').Last();
            Assert.IsNotNull(zh[key], key);
            Assert.IsNotNull(localization["en-us"][key], key);
        }
    }

    [TestCase(Shared, "sex_com", "sex_receiver")]
    [TestCase(Night, "assault_act_com", "doer")]
    public void StagesUseTheSelectedCommandAndOriginalCompletionRule(string file, string key, string finish)
    {
        var entries = Entries(file);
        EventAPPreview Stage(string label) => ((Branch)entries[label]).options.First().apPreviews.Single();
        var index = Commands();
        var main = (Question)entries["act_select"];
        foreach (var stem in main.commandAliases.Values.Append("act"))
        {
            var stages = new[] { Stage(stem + "_s2_ap"), Stage(stem + "_s3_ap"), Stage(stem + "_climax_ap") };
            CollectionAssert.AreEqual(new[] { 2, 3, 60 }, stages.Select(p => p.repeat));
            Assert.IsTrue(stages.All(p => p.forceAccept && p.autoUndress && p.comKey == key && string.IsNullOrEmpty(p.com)));
            Assert.AreEqual(finish, stages.Last().requiredClimax);
            Assert.IsTrue(stages.Last().allowUpgrade);
            foreach (var suffix in new[] { "_s1", "_s2", "_s3", "_climax" })
            {
                var line = (Line)entries[stem + suffix];
                if (stem == "act") Assert.IsEmpty(line.line);
                else StringAssert.EndsWith("_" + stem + suffix, line.line);
            }
        }
        QuestionCommandGroup For(string id) => main.commandGroups.Single(g =>
            QuestionCommandResolver.Candidates(g, index).Any(com => com.ID == id));
        if (file == Shared)
        {
            var bed = For("com_sex_P_missionary");
            Assert.AreSame(bed, For("com_sex_P_cowgirl"));
            Assert.IsTrue(bed.template.hideIfInvalid);
            CollectionAssert.AreEqual(new[] { "appendStringEquals", "sex_allow_bed_positions", "true" },
                bed.template.self_chara_conditions.Single().parameters);
            Assert.IsEmpty(For("com_sex_P_doggy").template.self_chara_conditions);
            Assert.IsTrue(For("com_sex_P_doggy_force").directUpgrades);
            var followup = (Event.EventEntry.EventEntry_Question)entries["act_no_enjoy_q"];
            var continuation = followup.options.First().apPreviews.Single();
            Assert.AreEqual(key, continuation.comKey);
            Assert.AreEqual("sex_doer", continuation.requiredClimax);
        }
        else
        {
            Assert.AreEqual("lube_gate", main.onSelected);
            Assert.AreNotEqual(main.storeKey, ((Question)entries["lube_q"]).storeKey);
            Assert.AreEqual(key, Stage("generic_go").comKey);
            string Kind(string id) => For(id).template.Results.Single(r => r.arguments[0] == "assault_lube_kind").arguments[1];
            Assert.AreEqual("own_V", Kind("com_sex_P_cowgirl"));
            Assert.AreEqual("own_A", Kind("com_sex_P_cowgirl_A"));
            Assert.AreEqual("their_V", Kind("com_sex_P_missionary"));
            Assert.AreEqual("their_A", Kind("com_sex_P_doggy_A"));
            Assert.AreEqual("act_s1", For("com_sex_tribadism").template.apSuccessLabel);
        }
    }
}
