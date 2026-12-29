using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class SocialReactionP1Tests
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

    static Character_Trainable CreateActor(int id)
    {
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        Seed(actor, "referenceID", id);
        Seed(actor, "_callName", "Actor" + id);
        actor.Stats.DebugForceConscious = true;
        Seed(actor.Stats, "owner", actor);
        Seed(actor, "resolvedRaceTemplates", new List<Humanoid_RaceTemplate>().AsReadOnly());
        var rels = new RelationshipManager();
        rels.ReEstablishParent(actor);
        actor.Relationships = rels;
        return actor;
    }

    static IDisposable StubLocalizationCache()
    {
        var cacheField = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var oldCache = cacheField.GetValue(null);
        var dict = new Dictionary<string, string>();
        foreach (var suffix in new[] { "autosuccess", "autofailure", "forcedsuccess", "forcedfailure", "success", "failure" })
            dict["ui_diceroll_" + suffix] = suffix;
        cacheField.SetValue(null, dict);
        return new RestoreAction(() => cacheField.SetValue(null, oldCache));
    }

    sealed class RestoreAction : IDisposable
    {
        readonly Action _restore;
        public RestoreAction(Action restore) => _restore = restore;
        public void Dispose() => _restore?.Invoke();
    }

    static readonly string[] NeutralSuccessCommands =
    {
        "com_interaction_talk",
        "com_furniture_watchVideo",
        "com_furniture_playVideoGames",
        "com_job_cleaning",
        "com_job_farm_cultivate_crop",
        "com_job_farm_maintain",
        "com_job_production_cooking"
    };

    static readonly HashSet<string> NonD20NeutralCommands = new HashSet<string>(StringComparer.Ordinal)
    {
        "com_job_farm_maintain"
    };

    [TestCase("personality_default")]
    [TestCase("personality_base")]
    public void P1_1_FixedKojoCommandsHaveNeutralSuccessTierAndValidKeys(string personalityId)
    {
        foreach (var cmd in NeutralSuccessCommands)
        {
            var path = Path.Combine(ProjectRoot, "Data/Personality", personalityId, "commands", cmd + ".json");
            Assert.IsTrue(File.Exists(path), $"Missing {path}");
            var root = JObject.Parse(File.ReadAllText(path));
            var zhDict = (JObject)root["Dictionary"]?["Entries"]?["zh-cn"];
            Assert.IsNotNull(zhDict, $"Missing zh-cn dictionary in {path}");

            var entry = ((JArray)root["Character_Personalities"]["looselist"]).OfType<JObject>()
                .Select(x => (JObject)x["Entry"])
                .FirstOrDefault(e => (string)e["ID"] == cmd);
            Assert.IsNotNull(entry, $"Entry {cmd} missing in {path}");

            bool isNonD20 = NonD20NeutralCommands.Contains(cmd);
            int successBlocksChecked = 0;
            int neutralBlocksChecked = 0;
            void Walk(JObject node)
            {
                if (node == null) return;
                if (node["responses"] is JArray resps)
                {
                    foreach (var r in resps)
                    {
                        var key = (string)r;
                        Assert.IsTrue(zhDict.ContainsKey(key), $"Dangling kojo key '{key}' in {personalityId}/{cmd}");
                    }
                }
                if ((string)node["requirement"]?["requireSelfAttitudeGTE"] == "Neutral")
                {
                    neutralBlocksChecked++;
                }
                if ((string)node["requirement"]?["requireEPSuccessGTE"] == "Success")
                {
                    Assert.IsFalse(isNonD20, $"Non-D20 command {personalityId}/{cmd} must not gate on unreachable requireEPSuccessGTE: Success");
                    if (node["variants"] is JArray sv)
                    {
                        successBlocksChecked++;
                        bool hasNeutral = sv.OfType<JObject>().Any(c => (string)c["requirement"]?["requireSelfAttitudeGTE"] == "Neutral");
                        Assert.IsTrue(hasNeutral, $"{personalityId}/{cmd} Success block missing Neutral tier");
                    }
                }
                if (node["variants"] is JArray children)
                {
                    foreach (var c in children.OfType<JObject>()) Walk(c);
                }
            }

            Walk(entry);
            if (isNonD20)
                Assert.Greater(neutralBlocksChecked, 0, $"Expected at least one direct Neutral tier in non-D20 {personalityId}/{cmd}");
            else
                Assert.Greater(successBlocksChecked, 0, $"Expected at least one Success block in {personalityId}/{cmd}");
        }
    }

    [Test]
    public void P1_1_TalkReceiverFallbackIsNotPositiveAgreement()
    {
        var path = Path.Combine(ProjectRoot, "Data/Personality/personality_default/commands/com_interaction_talk.json");
        var root = JObject.Parse(File.ReadAllText(path));
        var zhDict = (JObject)root["Dictionary"]["Entries"]["zh-cn"];
        var entry = ((JArray)root["Character_Personalities"]["looselist"]).OfType<JObject>()
            .Select(x => (JObject)x["Entry"])
            .First(e => (string)e["ID"] == "com_interaction_talk");
        var recv = ((JArray)entry["variants"]).OfType<JObject>()
            .First(v => (bool?)v["requireSelfReceiver"] == true);
        var fallbackKeys = ((JArray)recv["responses"]).Select(r => (string)r).ToList();
        Assert.IsNotEmpty(fallbackKeys);
        foreach (var k in fallbackKeys)
        {
            var text = (string)zhDict[k];
            StringAssert.DoesNotContain("挺有道理", text);
            StringAssert.DoesNotContain("原来是这么回事", text);
        }
    }

    [Test]
    public void P1_1_And_P1_2_ComDefsAndOnMealChatConfigured()
    {
        var daily = JObject.Parse(File.ReadAllText(Path.Combine(ProjectRoot, "Data/COM_Defs/COM_daily.json")));
        var dailyList = ((JArray)daily["COMs"]["list"]).OfType<JObject>().ToList();
        Assert.AreEqual(7, (int)dailyList.First(c => (string)c["ID"] == "com_interaction_talk")["DifficultyCheck"]["baseD20Check"]);
        Assert.AreEqual(7, (int)dailyList.First(c => (string)c["ID"] == "com_interaction_talk_topic")["DifficultyCheck"]["baseD20Check"]);

        var furniture = JObject.Parse(File.ReadAllText(Path.Combine(ProjectRoot, "Data/COM_Defs/COM_furniture.json")));
        var furnList = ((JArray)furniture["COMs"]["list"]).OfType<JObject>().ToList();
        Assert.AreEqual(0, (int)furnList.First(c => (string)c["ID"] == "com_furniture_takingBreak")["DifficultyCheck"]["baseD20Check"]);
        Assert.AreEqual(0, (int)furnList.First(c => (string)c["ID"] == "com_furniture_takingLongBreak")["DifficultyCheck"]["baseD20Check"]);

        var meal = JObject.Parse(File.ReadAllText(Path.Combine(ProjectRoot, "Data/Events/COM_Triggers/OnMealChat.json")));
        var ev = ((JArray)meal["Events"]["list"]).OfType<JObject>().First();
        var entries = ((JArray)ev["events"]).OfType<JObject>().ToList();
        var playerQ = entries.First(e => (string)e["label"] == "player_q");
        var chatOpt = ((JArray)playerQ["options"]).OfType<JObject>().First(o => (string)o["option"] == "meal_opt_chat_with");
        Assert.IsTrue((bool?)chatOpt["apPreviews"]?[0]?["forceAccept"] == true, "meal_opt_chat_with must set forceAccept: true");

        var approachLine = entries.First(e => (string)e["label"] == "approach_line");
        Assert.AreEqual("approach_kojo", (string)approachLine["nextEntryLabel"], "approach_line should play Meal_Chat_Approach before FlushMessageAll");
        var approachKojoLine = entries.First(e => (string)e["label"] == "approach_kojo_line");
        Assert.AreEqual("approach_done", (string)approachKojoLine["nextEntryLabel"], "approach_kojo_line should proceed to approach_done");
    }

    [Test]
    public void P1_1_BenignSocialBadwillOnlyWhenStartingAttitudeAlreadyBad()
    {
        Character_Trainable player = null, npc = null;
        var prevCtrl = scr_System_CentralControl.current;
        var host = new GameObject("P1_1_TestCtrl");
        host.SetActive(false);
        var prevIgnoreLogs = UnityEngine.TestTools.LogAssert.ignoreFailingMessages;
        using var loc = StubLocalizationCache();
        try
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            var prevSer = scr_System_Serializer.current;
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var ml = new MasterList();
            var raceDict = new System.Collections.Concurrent.ConcurrentDictionary<string, Humanoid_Race>();
            raceDict["humanRace_human"] = new Humanoid_Race();
            Seed(ml.humanoid_Races, "_List", raceDict);
            Seed(scr_System_Serializer.current, "MasterList", ml);
            player = CreateActor(0);
            npc = CreateActor(1);
            var ap = new ActionPackage_Talk();
            var ep = new EvaluationPackage();
            Seed(ep, "doerCache", player);
            Seed(ep, "receiverCache", npc);
            var socialTags = new List<string> { "interaction", "social" };
            var msg = new MessageCollect { exp = null };

            var checkMethod = typeof(ActionPackage).GetMethod("CheckRelationshipChange", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(checkMethod, "CheckRelationshipChange method not found");

            var relsDict = (Dictionary<int, Character_Relationship>)typeof(RelationshipManager)
                .GetField("relationships", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(npc.Relationships);
            var rel = new Character_Relationship();
            rel.Manager = npc.Relationships;
            Seed(rel, "targetRefID", player.RefID);
            Seed(rel, "_target", player);
            relsDict[player.RefID] = rel;
            float ReadBadwill() => ((float[])typeof(Character_Relationship)
                .GetField("relationshipScores", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(rel))[(int)RelationshipScoreType.Badwill];
            float badwillBefore = ReadBadwill();

            // Case 1: Starting Neutral, roll fails -> post-roll Dislike. Should NOT add Badwill.
            checkMethod.Invoke(ap, new object[]
            {
                ep, player, npc, Memory_Attitude.Dislike, Memory_Response.Failure,
                socialTags, msg, true, false, Memory_Attitude.Neutral
            });
            Assert.AreEqual(badwillBefore, ReadBadwill(), 0.001f, "Neutral starting attitude + failed social must not add Badwill");

            // Case 2: Starting Dislike, roll fails -> still Dislike. SHOULD add Badwill.
            checkMethod.Invoke(ap, new object[]
            {
                ep, player, npc, Memory_Attitude.Dislike, Memory_Response.Failure,
                socialTags, msg, true, false, Memory_Attitude.Dislike
            });
            Assert.Greater(ReadBadwill(), badwillBefore, "Dislike starting attitude + failed social must add Badwill");

            // Case 3: Starting Dislike, roll succeeds -> raised to Neutral. Should NOT add more Badwill.
            float badwillAfterFail = ReadBadwill();
            checkMethod.Invoke(ap, new object[]
            {
                ep, player, npc, Memory_Attitude.Neutral, Memory_Response.Success,
                socialTags, msg, true, false, Memory_Attitude.Dislike
            });
            Assert.AreEqual(badwillAfterFail, ReadBadwill(), 0.001f, "Dislike starting attitude + succeeded social (raised to Neutral) must not add Badwill");
        }
        finally
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = prevIgnoreLogs;
            scr_System_CentralControl.current = prevCtrl;
            scr_System_Serializer.current = null;
            UnityEngine.Object.DestroyImmediate(host);
            if (player != null) UnityEngine.Object.DestroyImmediate(player);
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
        }
    }

    [Test]
    public void P1_1_FailedSocialDeductsExtraEnergy()
    {
        Character_Trainable player = null, npc = null;
        var prevIgnoreLogs = UnityEngine.TestTools.LogAssert.ignoreFailingMessages;
        using var loc = StubLocalizationCache();
        try
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            player = CreateActor(1);
            npc = CreateActor(2);
            Stats_Derived_Extended_Instance MakeEnergy(Character_Trainable owner, float initial)
            {
                var st = new Stats_Derived_Extended_Instance();
                var def = new Stats_Derived_Extended();
                var baseDef = new Stats_Derived_Base();
                baseDef.valueBase = new Stats_Derived_Base.Stats_Derived_Base_ValueSetting { baseValue_value = 100f };
                var maxStat = new Stats_Derived_Instance(baseDef, owner.Stats);
                var cacheDict = (Dictionary<(string context, bool forbidStatus), float>)typeof(Stats_Derived_Instance)
                    .GetField("_cache_values", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(maxStat);
                cacheDict[("", false)] = 100f;
                Seed(maxStat, "_cacheVersion", owner.Stats.StatModsVersion);
                Seed(st, "owner", owner.Stats);
                Seed(st, "parent", def);
                Seed(st, "maxValueStat", maxStat);
                Seed(st, "value", initial);
                return st;
            }
            Seed(player.Stats, "_en", MakeEnergy(player, 50f));
            Seed(npc.Stats, "_en", MakeEnergy(npc, 50f));
            float pStart = player.Stats.Energy.Value;
            float nStart = npc.Stats.Energy.Value;

            var ep = new EvaluationPackage();
            Seed(ep, "doerCache", player);
            Seed(ep, "receiverCache", npc);
            Seed(ep, "_doerTargetTag", new List<string> { "interaction", "social" });
            Seed(ep, "_receiverTargetTag", new List<string> { "interaction", "social" });
            Seed(ep, "response", Memory_Response.Failure);

            var applyMethod = typeof(EvaluationPackage).GetMethod("ApplyFailedSocialEnergyCost", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(applyMethod, "ApplyFailedSocialEnergyCost method not found");

            applyMethod.Invoke(ep, new object[] { new MessageCollect() });
            Assert.AreEqual(pStart - 2f, player.Stats.Energy.Value, 0.001f, "Failure should deduct 2 extra Energy from doer");
            Assert.AreEqual(nStart - 2f, npc.Stats.Energy.Value, 0.001f, "Failure should deduct 2 extra Energy from receiver");

            Seed(ep, "response", Memory_Response.CriticalFailure);
            applyMethod.Invoke(ep, new object[] { new MessageCollect() });
            Assert.AreEqual(pStart - 5f, player.Stats.Energy.Value, 0.001f, "CriticalFailure should deduct 3 extra Energy from doer");
            Assert.AreEqual(nStart - 5f, npc.Stats.Energy.Value, 0.001f, "CriticalFailure should deduct 3 extra Energy from receiver");
        }
        finally
        {
            if (player != null) UnityEngine.Object.DestroyImmediate(player);
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
        }
    }

    [Test]
    public void P1_2_EffectiveRequestRateShortCircuitsForPlayerDoer()
    {
        Character_Trainable player = null, npc = null;
        var prevIgnoreLogs = UnityEngine.TestTools.LogAssert.ignoreFailingMessages;
        using var loc = StubLocalizationCache();
        try
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            player = CreateActor(0);
            npc = CreateActor(1);
            var ep = new EvaluationPackage();
            Seed(ep, "doerCache", player);
            Seed(ep, "receiverCache", npc);
            Seed(ep, "requestRate", 35);
            Assert.AreEqual(100, ep.EffectiveRequestRate, "Player Doer must not evaluate AI willingness in EffectiveRequestRate");
        }
        finally
        {
            if (player != null) UnityEngine.Object.DestroyImmediate(player);
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
        }
    }

    [Test]
    public void P1_3_VariantDeduplicatesResponsesAndSubHourCooldownWorks()
    {
        var pickMethod = typeof(ResponseEntry.Variant).GetMethod("PickResponseKey", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(pickMethod, "PickResponseKey method not found");
        var pool = new List<string> { "line_a", "line_b", "line_c" };
        var used = new HashSet<string>();
        var picked = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            picked.Add((string)pickMethod.Invoke(null, new object[] { pool, used }));
        }
        Assert.AreEqual(3, picked.Distinct().Count(), "Same-room dedup must pick 3 distinct keys from a 3-key pool");
        Assert.AreEqual(3, used.Count);

        Character_Trainable npc = null;
        try
        {
            npc = CreateActor(2);
            npc.Relationships.BehaviorCooldown("room_greeting_0", 0, 30);
            Assert.IsTrue(npc.Relationships.BehaviorInCooldown("room_greeting_0"), "Sub-hour 30-minute cooldown must be active");
        }
        finally
        {
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
        }
    }
}
