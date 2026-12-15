using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class EraEventChecks
{
    static JObject Read(string file) => JObject.Parse(File.ReadAllText(
        Path.Combine(Application.dataPath, "..", "Data", file)));

    [Test]
    public void UnboundInteractionDoesNotStartOrSignalCompletion()
    {
        bool completed = false;
        Assert.IsFalse(EraDuelEvents.TryStart(null, null, "com_sex_oral_kiss", () => completed = true));
        Assert.IsFalse(completed);
    }

    sealed class TestEvent : EventInstance
    {
        public TestEvent(string id, EventTrigger trigger = EventTrigger.None) : base(null, id, "", immediateInit: false)
        {
            currentEvent = new global::Event { ID = id, trigger = trigger };
        }
    }

    [Test]
    public void RemotePairIsScopedToActiveDuelRequest()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var owner = typeof(ActionPackage).GetField("SourceEvent", flags);
        var resolve = typeof(ActionPackage).GetField("ResolveInEvent", flags);
        var projection = typeof(ActionPackage).GetProperty("DuelProjection", flags);
        var ap = new ActionPackage_Sex();
        bool Projected() => (bool)projection.GetValue(ap);
        Assert.IsFalse(Projected());
        owner.SetValue(ap, new TestEvent(EraDuelEvents.EventId));
        Assert.IsFalse(Projected());
        resolve.SetValue(ap, true);
        Assert.IsTrue(Projected());
        Assert.IsFalse(ap.ignoreActorRoom);
        owner.SetValue(ap, new TestEvent("OtherEvent"));
        Assert.IsFalse(Projected());
        owner.SetValue(ap, null);
        Assert.IsFalse(Projected());
    }

    [Test]
    public void EventHasOneValidatedRequestAndBothOutcomePaths()
    {
        var definition = Read("Events/Sex/EraDuel.json")["Events"]["list"].Single();
        Assert.AreEqual(EraDuelEvents.EventId, (string)definition["ID"]);
        var nodes = definition["events"].ToDictionary(node => (string)node["label"]);
        var commands = definition.SelectTokens("$..Results[*]").ToArray();
        var request = commands.Single(c => (string)c["Type"] == "ExecuteAPOnSingleChara");
        CollectionAssert.AreEqual(new[] { "doer", "receiver", "$duelCommand$", "1", "false", "false", "none", "full" },
            request["arguments"].Values<string>().ToArray());
        foreach (var jump in commands.Where(c => (string)c["Type"] == "JumpToLabel"))
            Assert.IsTrue(nodes.ContainsKey((string)jump["arguments"][1]));
        var branches = nodes["resolve"]["options"];
        Assert.AreEqual("completed", (string)branches[0]["Results"].Last["arguments"][1]);
        Assert.AreEqual("interrupted", (string)branches[1]["Results"].Last["arguments"][1]);
        foreach (var label in new[] { "completed", "interrupted" })
        {
            Assert.AreEqual("FlushMessageAll", (string)nodes[label]["Results"][0]["Type"]);
            var line = nodes[(string)nodes[label]["nextEntryLabel"]];
            Assert.IsTrue((bool)line["isLast"]);
        }
        var dictionaries = Read("Events/Sex/EraDuel_loc.json")["Dictionary"]["Entries"];
        foreach (var language in new[] { "en-us", "zh-cn" })
        {
            foreach (var label in new[] { "start", "fallback", "resume", "stop" })
                Assert.IsNotEmpty((string)dictionaries[language][(string)nodes[label]["line"]]);
            Assert.IsNotEmpty((string)dictionaries[language]["era_duel_target_reaction"]);
        }
        var kojo = Read("Personality/personality_default/commands/EraDuel_sex.json")
            ["Character_Personalities"]["looselist"].Single()["Entry"];
        var fetch = commands.Single(c => (string)c["Type"] == "GetKojoEntry");
        Assert.AreEqual("fallback", (string)nodes["reaction"]["options"][1]["Results"][0]["arguments"][1]);
        Assert.AreEqual("resolve", (string)nodes["fallback"]["nextEntryLabel"]);
        Assert.AreEqual("resolve", (string)nodes["speak"]["nextEntryLabel"]);
        Assert.AreEqual((string)kojo["ID"], (string)fetch["arguments"][2]);
        foreach (var language in new[] { "en-us", "zh-cn" })
            Assert.IsNotEmpty((string)dictionaries[language][(string)kojo["variants"][0]["responses"][0]]);

        // Verify all pure-JSON EventTrigger.OnDuelEffect event definitions & localizations under EraDuel_nsfw
        var comIds = Directory.GetFiles(Path.Combine(Application.dataPath, "..", "Data", "COM_Defs", "COM_sex"), "*.json")
            .SelectMany(f => JObject.Parse(File.ReadAllText(f)).SelectTokens("$.COMs.list[*].ID").Values<string>())
            .ToHashSet();
        int totalEvents = 0;
        foreach (var prefix in new[] { "EraDogmarra", "EraMindControl", "EraGoblin", "EraMachines",
            "EraAlive", "EraCrysisters", "EraSexPatron", "EraIndecenturion", "EraShadDOLL", "EraGeneric", "EraTentacle", "EraSealedToys", "EraSugarRush",
            "EraASkyStriker", "EraSlime", "EraMIA", "EraBranded" })
        {
            var evDoc = Read($"Events/Sex/EraDuel_nsfw/{prefix}_Events.json");
            var locDoc = Read($"Events/Sex/EraDuel_nsfw/{prefix}_Events_loc.json")["Dictionary"]["Entries"];
            var list = evDoc["Events"]["list"];
            Assert.IsNotEmpty(list, prefix);
            foreach (var ev in list)
            {
                totalEvents++;
                string id = (string)ev["ID"];
                Assert.AreEqual("OnDuelEffect", (string)ev["trigger"], id);
                var validators = ev["TargetValidators"];
                Assert.IsNotEmpty(validators, id);
                foreach (var tv in validators)
                    Assert.AreEqual("ScopeWithinRef", (string)tv["baseScope"], id);
                var evNodes = ev["events"].ToDictionary(n => (string)n["label"]);
                Assert.IsTrue(evNodes.ContainsKey("start"), id);
                int apCalls = 0;
                foreach (var node in ev["events"])
                {
                    string lineKey = (string)node["line"];
                    if (!string.IsNullOrEmpty(lineKey))
                    {
                        foreach (var lang in new[] { "zh-cn", "en-us" })
                            Assert.IsNotEmpty((string)locDoc[lang][lineKey], $"{id} {lang} {lineKey}");
                        string zhLine = (string)locDoc["zh-cn"][lineKey];
                        Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(zhLine, @"[\u3041-\u3096\u30a1-\u30fa]"), $"{id} kana in {lineKey}");
                    }
                    foreach (var res in node.SelectTokens("$..Results[*]"))
                    {
                        string t = (string)res["Type"];
                        if (t == "ExecuteAPOnSingleChara")
                        {
                            apCalls++;
                            string comId = (string)res["arguments"][2];
                            Assert.IsTrue(comIds.Contains(comId) || comId.StartsWith("com_eraduel_"), $"{id} unknown COM {comId}");
                        }
                        else if (t == "JumpToLabel")
                        {
                            string dst = (string)res["arguments"][1];
                            Assert.IsTrue(evNodes.ContainsKey(dst), $"{id} missing label {dst}");
                        }
                    }
                }
                Assert.GreaterOrEqual(apCalls, 1, $"{id} missing ExecuteAPOnSingleChara");
            }
        }
        Assert.GreaterOrEqual(totalEvents, 108);

        // Verify duel fallback writes contextual notice for unimplemented COMs on OnDuelEffect events
        var duelEv = new TestEvent("EraDuel_59645_place", EventTrigger.OnDuelEffect);
        duelEv.AppendStrings["duelCardId"] = new System.Collections.Generic.List<string> { "59645" };
        duelEv.AppendStrings["duelTrigger"] = new System.Collections.Generic.List<string> { "place" };
        string capturedLine = null;
        typeof(EventInstance).GetField("duelLine", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(duelEv, (System.Action<string>)(line => capturedLine = line));
        var exec = new global::Event.EventEntry.Executor
        {
            Type = global::Event.EventEntry.ExecutionType.ExecuteAPOnSingleChara,
            arguments = new System.Collections.Generic.List<string> { "receiver", "none", "com_eraduel_livestream_tease", "1", "false", "false", "none", "full" }
        };
        var execMethod = typeof(EventUtility).GetMethod("ExecuteAPOnSingleChara", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(execMethod);
        bool ok = (bool)execMethod.Invoke(null, new object[] { duelEv, exec, false, null, false, null, false, false, false });
        Assert.IsFalse(ok);
        Assert.IsNotNull(capturedLine);
        StringAssert.Contains("[Duel AP Fallback]", capturedLine);
        StringAssert.Contains("com_eraduel_livestream_tease", capturedLine);
        StringAssert.Contains("card=59645:place", capturedLine);
    }
}
