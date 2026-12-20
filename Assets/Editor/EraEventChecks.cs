using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MistEra.Duels.Ocg;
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
    public void DuelSexRequestsIgnoreCoverageAndForceAcceptance()
    {
        var configure = typeof(EventUtility).GetMethod("ConfigureEventRequest", BindingFlags.Static | BindingFlags.NonPublic);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var force = typeof(ActionPackage).GetField("ForceAccept", flags);
        var coverage = typeof(ActionPackage).GetField("IgnoreCoverage", flags);
        var resolve = typeof(ActionPackage).GetField("ResolveInEvent", flags);
        void Check(TestEvent owner, ActionPackage ap, bool firstRound, bool requested, bool accepted, bool bypass)
        {
            resolve.SetValue(ap, firstRound);
            configure.Invoke(null, new object[] { owner, ap, requested });
            Assert.AreEqual(accepted, force.GetValue(ap));
            Assert.AreEqual(bypass, coverage.GetValue(ap));
            Assert.IsFalse(ap.ignoreActorRoom);
        }

        var card = new TestEvent("EraDuel_39775_knight", EventTrigger.OnDuelEffect);
        foreach (var duel in new[] { new TestEvent(EraDuelEvents.EventId), card })
        {
            Check(duel, new ActionPackage_Sex(), true, false, true, true);
            Check(duel, new ActionPackage_Sex(), false, true, true, true);
            Check(duel, new ActionPackage_Talk(), true, false, false, false);
        }
        var ordinary = new TestEvent("OtherEvent");
        Check(ordinary, new ActionPackage_Sex(), true, false, false, false);
        Check(ordinary, new ActionPackage_Sex(), true, true, true, false);
    }

    [Test]
    public void RemotePairIsScopedToActiveDuelRequest()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var owner = typeof(ActionPackage).GetField("SourceEvent", flags);
        var projection = typeof(ActionPackage).GetProperty("DuelProjection", flags);
        var ap = new ActionPackage_Sex();
        bool Projected() => (bool)projection.GetValue(ap);
        Assert.IsFalse(Projected());
        // every repeat round of the duel event's request (ResolveInEvent is only set on the first)
        owner.SetValue(ap, new TestEvent(EraDuelEvents.EventId));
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
            "EraAlive", "EraLiveWin", "EraCrysisters", "EraSexPatron", "EraIndecenturion", "EraShadDOLL", "EraDragonmaid", "EraArgostars", "EraWaterKin", "EraPinzhen", "EraGeneric", "EraTentacle", "EraSealedToys", "EraSugarRush",
            "EraASkyStriker", "EraSlime", "EraMIA", "EraBranded", "EraMatEvents" })
        {
            var evDoc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), $"{prefix}_Events.json")));
            var locDoc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), $"{prefix}_Events_loc.json")))["Dictionary"]["Entries"];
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
                    foreach (var opt in node.SelectTokens("$.options[*]"))
                    {
                        foreach (var preview in opt.SelectTokens("$.apPreviews[*]"))
                        {
                            apCalls++;
                            string comId = (string)preview["com"];
                            Assert.IsTrue(comIds.Contains(comId) || comId.StartsWith("com_eraduel_"), $"{id} unknown COM {comId}");
                        }
                        foreach (var labelField in new[] { "apSuccessLabel", "apFailureLabel" })
                        {
                            string dst = (string)opt[labelField];
                            if (!string.IsNullOrEmpty(dst))
                                Assert.IsTrue(evNodes.ContainsKey(dst), $"{id} missing label {dst}");
                        }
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
                // Narration-only events (99693_tempt, SFW material dialogues) and utility-effect events (59530_reset, 59535_heal) have no sex AP.
                if (id == "EraDuel_99693_tempt" || id.StartsWith("EraMat_Sfw_")
                    || id == "EraDuel_59530_reset" || id == "EraDuel_59535_heal")
                    Assert.AreEqual(0, apCalls, id);
                else Assert.GreaterOrEqual(apCalls, 1, $"{id} missing ExecuteAPOnSingleChara");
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

    sealed class SexComReq
    {
        public HashSet<string> DoerTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> RecvTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool PairDistinct;
    }

    static Dictionary<string, SexComReq> cachedSexComReqs;

    static Dictionary<string, SexComReq> LoadSexComReqs()
    {
        if (cachedSexComReqs != null) return cachedSexComReqs;
        var map = new Dictionary<string, SexComReq>(StringComparer.Ordinal);
        string dir = Path.Combine(Application.dataPath, "..", "Data", "COM_Defs", "COM_sex");
        foreach (var file in Directory.GetFiles(dir, "*.json"))
        {
            var root = JObject.Parse(File.ReadAllText(file));
            if (!(root["COMs"]?["list"] is JArray list)) continue;
            foreach (var c in list)
            {
                string id = (string)c["ID"];
                if (string.IsNullOrEmpty(id)) continue;
                var req = new SexComReq
                {
                    PairDistinct = string.Equals((string)c["kojoParticipants"], "PairDistinct", StringComparison.Ordinal)
                };
                var r = c["requirements"]?["requirement"];
                if (r?["req_Doers"]?["BodyTags"] is JArray dt)
                    foreach (var t in dt) req.DoerTags.Add((string)t);
                if (r?["req_Receivers"]?["BodyTags"] is JArray rt)
                    foreach (var t in rt) req.RecvTags.Add((string)t);
                map[id] = req;
            }
        }
        cachedSexComReqs = map;
        return map;
    }

    static IEnumerable<(string doerRef, string recvRef, string comId)> EnumerateEventSexCalls(JToken ev)
    {
        if (!(ev["events"] is JArray nodes)) yield break;
        foreach (var node in nodes)
        {
            foreach (var opt in node.SelectTokens("$.options[*]"))
            {
                foreach (var preview in opt.SelectTokens("$.apPreviews[*]"))
                {
                    string com = (string)preview["com"];
                    if (!string.IsNullOrEmpty(com))
                        yield return ((string)preview["doer"], (string)preview["receiver"], com);
                }
            }
            foreach (var res in node.SelectTokens("$..Results[*]"))
            {
                if ((string)res["Type"] == "ExecuteAPOnSingleChara" && res["arguments"] is JArray args && args.Count >= 3)
                    yield return ((string)args[0], (string)args[1], (string)args[2]);
            }
        }
    }

    static Dictionary<string, string> MapEventRefScopes(JToken ev)
    {
        var scopes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!(ev["TargetValidators"] is JArray tvs)) return scopes;
        foreach (var tv in tvs)
        {
            string scope = tv["extraScopeArguments"] is JArray arr && arr.Count > 0 ? (string)arr[0] : "";
            if (tv["refKeys"] is JArray rks)
                foreach (var rk in rks) scopes[(string)rk] = scope;
        }
        return scopes;
    }

    static string GenderBodyViolation(int gender, HashSet<string> reqTags)
    {
        if (gender == OcgEraCards.GenderFemale && reqTags.Contains("penis")) return "Female lacks [penis]";
        if (gender == OcgEraCards.GenderMale)
        {
            if (reqTags.Contains("vagina")) return "Male lacks [vagina]";
            if (reqTags.Contains("breast")) return "Male lacks [breast]";
        }
        return null;
    }

    [Test]
    public void DuelEventSexComBodyPartScopesAreValid()
    {
        var coms = LoadSexComReqs();
        var errors = new List<string>();
        string dir = EraDuelEventsDir();
        foreach (var file in Directory.GetFiles(dir, "*_Events.json"))
        {
            var doc = JObject.Parse(File.ReadAllText(file));
            if (!(doc["Events"]?["list"] is JArray list)) continue;
            foreach (var ev in list)
            {
                string id = (string)ev["ID"];
                var scopes = MapEventRefScopes(ev);
                foreach (var (dRef, rRef, comId) in EnumerateEventSexCalls(ev))
                {
                    if (!coms.TryGetValue(comId, out var req)) continue;
                    if (req.PairDistinct && string.Equals(dRef, rRef, StringComparison.Ordinal))
                        errors.Add($"{id} ({comId}): PairDistinct COM uses identical refKey '{dRef}' for doer and receiver");
                    scopes.TryGetValue(dRef ?? "", out string dScope);
                    scopes.TryGetValue(rRef ?? "", out string rScope);
                    if (dScope == "duelFieldFemales" && req.DoerTags.Contains("penis"))
                        errors.Add($"{id} ({comId}): doer '{dRef}' is duelFieldFemales but requires [penis]");
                    if (dScope == "duelFieldMales" && (req.DoerTags.Contains("vagina") || req.DoerTags.Contains("breast")))
                        errors.Add($"{id} ({comId}): doer '{dRef}' is duelFieldMales but requires [vagina/breast]");
                    if (rScope == "duelFieldFemales" && req.RecvTags.Contains("penis"))
                        errors.Add($"{id} ({comId}): receiver '{rRef}' is duelFieldFemales but requires [penis]");
                    if (rScope == "duelFieldMales" && (req.RecvTags.Contains("vagina") || req.RecvTags.Contains("breast")))
                        errors.Add($"{id} ({comId}): receiver '{rRef}' is duelFieldMales but requires [vagina/breast]");
                }
            }
        }
        Assert.IsEmpty(errors, string.Join("\n", errors));
    }

    static string EraDuelEventsDir()
    {
        string modDir = Path.Combine(Application.dataPath, "..", "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        return Directory.Exists(modDir) ? modDir : Path.Combine(Application.dataPath, "..", "Data", "Events", "Sex", "EraDuel_nsfw");
    }

    static Dictionary<string, List<JToken>> cachedEventsByTriggerKey;

    static Dictionary<string, List<JToken>> LoadEventsByTriggerKey()
    {
        if (cachedEventsByTriggerKey != null) return cachedEventsByTriggerKey;
        var map = new Dictionary<string, List<JToken>>(StringComparer.Ordinal);
        string dir = EraDuelEventsDir();
        foreach (var file in Directory.GetFiles(dir, "*_Events.json"))
        {
            var doc = JObject.Parse(File.ReadAllText(file));
            if (!(doc["Events"]?["list"] is JArray list)) continue;
            foreach (var ev in list)
            {
                string cardId = null, trig = null;
                foreach (var cond in ev.SelectTokens("$.SelfValidator.chara_conditions[*]"))
                {
                    var p = cond["parameters"] as JArray;
                    if (p == null || p.Count < 3) continue;
                    if ((string)p[1] == "duelCardId") cardId = (string)p[2];
                    else if ((string)p[1] == "duelTrigger") trig = (string)p[2];
                }
                if (cardId == null || trig == null) continue;
                string key = cardId + ":" + trig;
                if (!map.TryGetValue(key, out var bucket)) { bucket = new List<JToken>(); map[key] = bucket; }
                bucket.Add(ev);
            }
        }
        cachedEventsByTriggerKey = map;
        return map;
    }

    public static void AssertDuelNotifyMatchesComPolarity(string notifyId, int doerCode, int receiverCode,
        Func<int, int> genderLookup = null)
    {
        if (string.IsNullOrEmpty(notifyId) || !notifyId.StartsWith("duel:", StringComparison.Ordinal)) return;
        int sep = notifyId.IndexOf(':', 5);
        if (sep <= 5 || sep >= notifyId.Length - 1) return;
        if (!int.TryParse(notifyId.Substring(5, sep - 5), out int cardId)) return;
        AssertTriggerMatchesComPolarity(cardId, notifyId.Substring(sep + 1), doerCode, receiverCode, genderLookup);
    }

    /// <summary>
    /// Validates that a live Lua Stage.Notify("duel:&lt;cardId&gt;:&lt;trigger&gt;") payload (doerCode, receiverCode)
    /// matches the required body parts and PairDistinct constraint of every com_sex_* executed by its JSON event(s).
    /// </summary>
    public static void AssertTriggerMatchesComPolarity(int cardId, string trigger, int doerCode, int receiverCode,
        Func<int, int> genderLookup = null)
    {
        var byKey = LoadEventsByTriggerKey();
        string key = cardId + ":" + trigger;
        if (!byKey.TryGetValue(key, out var events)) return;
        var coms = LoadSexComReqs();
        Func<int, int> getGender = genderLookup ?? OcgLibrary.CatalogGender;
        var errors = new List<string>();
        foreach (var ev in events)
        {
            string id = (string)ev["ID"];
            var scopes = MapEventRefScopes(ev);
            foreach (var (dRef, rRef, comId) in EnumerateEventSexCalls(ev))
            {
                if (!coms.TryGetValue(comId, out var req)) continue;
                scopes.TryGetValue(dRef ?? "", out string dScope);
                scopes.TryGetValue(rRef ?? "", out string rScope);
                int dCard = dScope == "duelSource" ? doerCode : dScope == "duelTargets" ? receiverCode : 0;
                int rCard = rScope == "duelSource" ? doerCode : rScope == "duelTargets" ? receiverCode : 0;
                if (req.PairDistinct && dCard > 0 && rCard > 0 && dCard == rCard)
                    errors.Add($"{id} ({key} -> {comId}): PairDistinct self-pairing on card {dCard}");
                if (dCard > 0)
                {
                    int dg = getGender(dCard);
                    string v = GenderBodyViolation(dg, req.DoerTags);
                    if (v != null) errors.Add($"{id} ({key} -> {comId}): doer card {dCard} ({dScope}) {v}");
                }
                if (rCard > 0)
                {
                    int rg = getGender(rCard);
                    string v = GenderBodyViolation(rg, req.RecvTags);
                    if (v != null) errors.Add($"{id} ({key} -> {comId}): receiver card {rCard} ({rScope}) {v}");
                }
            }
        }
        Assert.IsEmpty(errors, string.Join("\n", errors));
    }
}
