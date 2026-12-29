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
    public void DialoguePersonalitiesInheritOnlyOmittedGameplaySettings()
    {
        var index = Newtonsoft.Json.JsonConvert.DeserializeObject<Character_Personality_Index>(@"{
            'list': [
                {'id':'speaker', 'fallbackID':'profile'},
                {'id':'empty', 'fallbackID':'speaker', 'maxPrideValue':100,
                    'pride_increase':{}, 'pride_decrease':{}, 'AcceptanceMods':[]},
                {'id':'profile', 'fallbackID':'base', 'pride_increase':{'Low':{}}},
                {'id':'base', 'maxPrideValue':140, 'pride_increase':{'High':{}},
                    'pride_decrease':{'Medium':{}},
                    'AcceptanceMods':[{'Requirement_KojoFetch':{'kojoIDs':['event']},
                        'Result_EvaluationPackage':{'overrideKojoEventID':'custom'}}]}
            ]}", UtilityEX.SerializerSettings);
        index.RegisterAllID(new List<string>());
        var speaker = index.GetByID("speaker");
        Assert.AreEqual(140, speaker.maxPrideValue);
        CollectionAssert.AreEquivalent(new[] { PrideLevel.Low }, speaker.pride_increase.Keys);
        CollectionAssert.AreEquivalent(new[] { PrideLevel.Medium }, speaker.pride_decrease.Keys);
        Assert.AreEqual("custom", speaker.FindKojoFetchOverride(null, null, "event"));
        var empty = index.GetByID("empty");
        Assert.AreEqual(100, empty.maxPrideValue);
        Assert.IsEmpty(empty.pride_increase);
        Assert.IsEmpty(empty.pride_decrease);
        Assert.IsEmpty(empty.AcceptanceMods);
        Assert.IsEmpty(empty.FindKojoFetchOverride(null, null, "event"));
        var serialized = JObject.FromObject(speaker);
        foreach (string key in new[] { "maxPrideValue", "pride_increase", "pride_decrease", "AcceptanceMods" })
        {
            Assert.IsNull(serialized[key], key);
            Assert.IsNotNull(JObject.FromObject(empty)[key], key);
        }
        speaker.RemoveNSFWEntry();
        Assert.AreEqual(1, index.GetByID("base").pride_decrease.Count);
        index.RemoveNSFW();
        Assert.IsEmpty(speaker.pride_decrease);
    }

    [Test]
    public void MissingOrCyclicPersonalityFallbackKeepsGameplayDefaults()
    {
        var index = JObject.Parse(@"{'list':[
            {'id':'a','fallbackID':'b'}, {'id':'b','fallbackID':'a'},
            {'id':'orphan','fallbackID':'missing'}, {'id':'root'}
        ]}").ToObject<Character_Personality_Index>();
        index.RemoveNSFW();
        index.RegisterAllID(new List<string>());
        foreach (var p in index.list)
        {
            Assert.AreEqual(100, p.maxPrideValue);
            Assert.IsEmpty(p.pride_increase);
            Assert.IsEmpty(p.pride_decrease);
            Assert.IsEmpty(p.AcceptanceMods);
        }
    }

    [Test]
    public void EraDuelKojoUsesPersonalThenGenericThenDefaultCommand()
    {
        var host = new GameObject("ERA dialogue fixture");
        host.SetActive(false);
        var previousTime = scr_System_Time.current;
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        var previousSerializer = scr_System_Serializer.current;
        var previousControl = scr_System_CentralControl.current;
        var random = UnityEngine.Random.state;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var original = cache.GetValue(null);
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList = new MasterList();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            var commands = (Dictionary<string, COM>)typeof(Index_COM).GetField("ID_Dictionary", InstanceFields).GetValue(master.COMs);
            foreach (var com in Read("COM_Defs/COM_sex/COM_MadMachine_nsfw.json")["COMs"]["list"])
                commands.Add((string)com["ID"], com.ToObject<COM_MadMachine>());
            var index = master.Character_Personalities;
            var keys = new Dictionary<string, string> { ["Jane"] = "Jane" };
            cache.SetValue(null, keys);
            var commandsByVoice = new HashSet<string>();
            var shared = Read("Events/Sex/EraDuel_loc.json")["Dictionary"]["Entries"];
            foreach (string file in new[] { "EraDuelProfiles", "personality_default/personality_default",
                "personality_default/commands/EraDuel_sex", "personality_default/commands/EraDuel_generic_nsfw",
                "personality_default/commands/EraDuel_1881_nsfw" })
            {
                var data = Read("Personality/" + file + ".json");
                index.MergeWith(data["Character_Personalities"].ToObject<Character_Personality_Index>());
                foreach (var entry in data.SelectTokens("Character_Personalities.looselist[*]"))
                {
                    Assert.IsTrue(commandsByVoice.Add(entry["ID"] + "/" + entry["Entry"]["ID"]), file);
                    foreach (string key in entry.SelectTokens("Entry.variants[*].responses[*]").Values<string>())
                    {
                        foreach (string language in new[] { "zh-cn", "en-us" })
                            Assert.IsNotEmpty((string)(data["Dictionary"]["Entries"][language][key] ?? shared[language][key]), key);
                        keys[key] = key;
                    }
                }
            }
            index.RegisterAllID(new List<string>());
            foreach (var voice in index.list) voice.CacheEntries();
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(actor, 42);
            actor.Body = new Character_Body();
            typeof(Character_Body).GetField("owner", InstanceFields).SetValue(actor.Body, actor);
            var collected = new MessageCollect(true);
            typeof(MessageCollect).GetField("PlayerDuel", InstanceFields).SetValue(collected, true);
            using var act = actor.Body.BeginEventAct(collected);
            string Speak(string voice, string command)
            {
                var query = new KojoCollector { selfRef = 42, doerRef = 42, eventID = "com_sex_madmachine_" + command };
                typeof(KojoCollector).GetField("_owner", InstanceFields).SetValue(query, actor);
                query.ActionTags.Add("duel");
                var output = new List<string>();
                index.GetByID("personality_era_" + voice).GetKOJOMessage(query)?.DumpMessage(output);
                return output.Single();
            }
            Assert.AreEqual("era_1881_999_c", Speak("1881", "03_Begin"));
            Assert.AreEqual("era_1881_999_v", Speak("1881", "01"));
            Assert.AreEqual("era_g8_999_v", Speak("generic_8", "01"));
            keys["era_g8_999_v"] = "{left|right}{1|2}";
            StringAssert.IsMatch("^(left|right)[12]$", Speak("generic_8", "01"));
            Assert.AreEqual("{left|right}{1|2}", LocalizeDictionary.QueryThenParse("era_g8_999_v"));
            Assert.AreEqual("era_g8_999_c", Speak("generic_8", "03_Begin"));
            StringAssert.StartsWith("pd_era_mm_01_", Speak("generic_9", "03"));
            StringAssert.StartsWith("pd_era_mm_04_", Speak("generic_10", "06"));
            Assert.AreSame(index.GetByID("personality_era_generic_4"), index.GetByID("personality_era_1881").FallbackPersonality);
            Assert.AreSame(index.GetByID("personality_default").pride_decrease, index.GetByID("personality_era_1881").pride_decrease);
        }
        finally
        {
            cache.SetValue(null, original);
            scr_System_Time.current = previousTime;
            UnityEngine.Random.state = random;
            scr_System_Serializer.current = previousSerializer;
            scr_System_CentralControl.current = previousControl;
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void NephilimMasterChoosesBetweenActionAndFight()
    {
        var nodes = LoadEventsByTriggerKey()["59532:torment"].Single()["events"].ToDictionary(n => (string)n["label"]);
        Assert.AreEqual("masterChoice", (string)nodes["L515"]["nextEntryLabel"]);
        var options = nodes["masterChoice"]["options"];
        Assert.AreEqual(2, options.Count());
        Assert.IsTrue((bool)options[0]["isDefaultCancel"]);
        Assert.AreEqual("L523", (string)options[0]["Results"][0]["arguments"][1]);
        Assert.AreEqual("resolve", (string)nodes["L556"]["nextEntryLabel"]);
        Assert.AreEqual("L569", (string)options[1]["Results"][0]["arguments"][1]);
        var outcome = nodes["L587"]["Results"].Single();
        Assert.AreEqual("SetAppendString", (string)outcome["Type"]);
        CollectionAssert.AreEqual(new[] { "nephilimChoice", "fight" }, outcome["arguments"].Values<string>());
        Assert.IsTrue((bool)nodes["L587"]["isLast"]);
    }

    [Test]
    public void LubellionUsesStartingSaintsOnceInSourceOrder()
    {
        var roster = new MistEra.Duels.EraDuelRoster();
        roster.Configure(MistEra.Duels.DuelCatalog.Current.AllCards);
        var method = roster.GetType().GetMethod("LubellionSlots", BindingFlags.NonPublic | BindingFlags.Instance);
        int[] Pick(params int[] codes) =>
            ((ValueTuple<int, int>[])method.Invoke(roster, new object[] { codes }))
                .Where(slot => slot.Item1 != 0).Select(slot => slot.Item1).ToArray();
        var saints = new[] { 60303688, 69680031, 95515789, 45883110, 48654323 };
        CollectionAssert.AreEqual(saints, Pick(saints.Reverse().Concat(saints).ToArray()));
        foreach (int omitted in saints)
        {
            var included = saints.Where(code => code != omitted).ToArray();
            CollectionAssert.AreEqual(included, Pick(included));
        }
        CollectionAssert.AreEqual(new[] { 39630, 24915933 }, Pick(24915933, 39630, 60303688, 95515789));
        Assert.IsEmpty(Pick(59740, 62962630));
        var events = LoadEventsByTriggerKey();
        Assert.IsFalse(events.ContainsKey("59740:revive"));
        Assert.AreEqual(1, events["59740:reaction"].Count);
    }

    static List<string> DispatchNarration(int card, string trigger, string language,
        Action<Func<int, string, string[], Character_Trainable>, Dictionary<string, List<Character_Trainable>>, Dictionary<string, List<string>>> configure,
        out Dictionary<string, string> loc, out bool started, out int completed, string module = "EraBranded")
    {
        var dir = EraDuelEventsDir();
        var data = JObject.Parse(File.ReadAllText(Path.Combine(dir, module + "_Events.json")));
        var ev = data["Events"]["list"].Single(e =>
            e.SelectTokens("$.SelfValidator.chara_conditions[*]").Any(c => (string)c["parameters"][1] == "duelCardId" && (string)c["parameters"][2] == card.ToString())
            && e.SelectTokens("$.SelfValidator.chara_conditions[*]").Any(c => (string)c["parameters"][1] == "duelTrigger" && (string)c["parameters"][2] == trigger));
        var nodes = ev["events"];
        var lineType = (string)nodes.First(n => n["line"] != null)["$type"];
        foreach (var branch in nodes.Where(n => n.SelectTokens("options[*].apPreviews").Any()).ToArray())
        {
            // The Orc definition has explicit fall-through routes that retain the
            // selected line count, including skipped stages. Exercise those routes.
            if (module == "EraOrc")
            {
                foreach (var option in branch["options"].Where(o => o["apPreviews"] != null).ToArray()) option.Remove();
                continue;
            }
            var previewOpt = branch["options"].First(o => o["apPreviews"] != null);
            string com = (string)previewOpt["apPreviews"][0]["com"];
            string target = (string)previewOpt["apSuccessLabel"];
            branch.Replace(new JObject {
                ["$type"] = lineType,
                ["label"] = (string)branch["label"],
                ["line"] = "",
                ["nextEntryLabel"] = target
            });
        }
        loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, module + "_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var oldCache = cache.GetValue(null);
        var dictionary = typeof(LocalizeDictionary).GetProperty(nameof(LocalizeDictionary.Instance));
        var oldDictionary = LocalizeDictionary.Instance;
        var campaign = scr_System_CampaignManager.current;
        var control = scr_System_CentralControl.current;
        var serializer = scr_System_Serializer.current;
        var time = scr_System_Time.current;
        var update = scr_UpdateHandler.current;
        var host = new GameObject(module + " narration dispatch");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        var tagCacheField = typeof(Character_Body).GetField("_bodyTagCache", InstanceFields);
        var internalsField = typeof(Character_Body).GetField("internals", InstanceFields);
        var partBaseField = typeof(BodyInternal_Instance).GetField("basePointer", InstanceFields);
        var extraNames = new Dictionary<string, string>(loc);
        Character_Trainable MakeActor(int id, string name, string[] tags)
        {
            var actor = actors[id] = ScriptableObject.CreateInstance<Character_Trainable>();
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(actor, id);
            actor.BaseID = $"era_duel_test_{id}";
            actor.FirstName = name;
            extraNames[name] = name;
            actor.Body = new Character_Body();
            tagCacheField.SetValue(actor.Body, new[] { "arm", "breast", "mouth", "penis", "vagina", "anus" }
                .ToDictionary(t => t, t => tags != null && tags.Contains(t)));
            if (tags != null && tags.Contains("organ"))
            {
                var organBase = new BodyInternal_Base { sensitivityClassString = "V" };
                typeof(BodyInternal_Base).GetField("id", InstanceFields).SetValue(organBase, "test_v");
                var organ = new BodyInternal_Instance();
                partBaseField.SetValue(organ, organBase);
                internalsField.SetValue(actor.Body, new List<BodyInternal_Instance> { organ });
            }
            return actor;
        }
        try
        {
            dictionary.SetValue(null, host.AddComponent<LocalizeDictionary>());
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, actors);
            typeof(scr_System_CampaignManager).GetField("map", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, new Map_Instance());
            var room = new Room_Instance();
            typeof(Room_Instance).GetField("refID", InstanceFields).SetValue(room, 1);
            scr_System_CampaignManager.current.Map.AddRoom(room);
            scr_System_CampaignManager.current.ChangeCurrentRoom(room);
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_UpdateHandler.current.Updating = true;
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            typeof(scr_System_Serializer).GetField("sensitivityClass_statusID_LookUp", InstanceFields)
                .SetValue(scr_System_Serializer.current, new Dictionary<string, string> { ["V"] = "chara_status_sex_V" });
            var master = scr_System_Serializer.current.MasterList =
                Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(data.ToString(), UtilityEX.SerializerSettings);
            master.Events.OnAfterDeserialize();
            master.Events.RegisterAllID(new List<string>());
            MakeActor(0, "Host", null);
            var scopes = new Dictionary<string, List<Character_Trainable>>();
            var values = new Dictionary<string, List<string>> {
                ["duelCardId"] = new List<string> { card.ToString() },
                ["duelTrigger"] = new List<string> { trigger }
            };
            configure(MakeActor, scopes, values);
            cache.SetValue(null, extraNames);
            var lines = new List<string>();
            int done = 0;
            var selfActor = scopes.TryGetValue("duelSource", out var src) && src.Count > 0 ? src[0] : actors[0];
            started = EraDuelEvents.TryStartTrigger(selfActor, scopes, values, () => done++, lines.Add);
            completed = done;
            return lines;
        }
        finally
        {
            scr_UpdateHandler.current = update;
            scr_System_CampaignManager.current = campaign;
            scr_System_Serializer.current = serializer;
            scr_System_CentralControl.current = control;
            scr_System_Time.current = time;
            dictionary.SetValue(null, oldDictionary);
            cache.SetValue(null, oldCache);
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void OrcNarrationDispatchResolvesGroupsAndKeepsEachPause(string language)
    {
        foreach (var (card, trigger, count) in new[] {
            (79896, "capture", 1), (79896, "endPhase", 2), (39923, "revive", 5), (39923, "equip", 1)
        })
        {
            var lines = DispatchNarration(card, trigger, language, (make, scopes, _) =>
            {
                if (card == 39923) scopes["duelSource"] = new List<Character_Trainable> { make(1, "Boss", new[] { "penis", "arm" }) };
                scopes["duelTargets"] = new List<Character_Trainable> { make(2, "Alice", new[] { "vagina", "anus", "mouth" }) };
            }, out var loc, out bool started, out int completed, "EraOrc");
            Assert.IsTrue(started, trigger);
            Assert.AreEqual(1, completed, trigger);
            Assert.AreEqual(count, lines.Count, trigger);
            foreach (var line in lines)
            {
                StringAssert.DoesNotContain("$", line);
                StringAssert.DoesNotContain("{", line);
                StringAssert.DoesNotContain("ed_orc_", line);
            }
            if (trigger == "capture") Assert.AreEqual(loc["era_orc_79896_205"].Replace("$target$", "Alice"), lines[0]);
            if (trigger == "revive") StringAssert.Contains("\n", lines[0]);
        }
    }

    [TestCase(79896, "capture")]
    [TestCase(79896, "endPhase")]
    [TestCase(39923, "revive")]
    [TestCase(39923, "equip")]
    [TestCase(39920, "destroy")]
    [TestCase(39921, "battle")]
    public void OrcGeneratedParticipantsSkipBeforeNarration(int card, string trigger)
    {
        var lines = DispatchNarration(card, trigger, "en-us", (make, scopes, _) =>
        {
            var target = make(2, "Generated", new[] { "vagina", "anus", "mouth" });
            target.isTemporaryActor = true;
            scopes["duelTargets"] = new List<Character_Trainable> { target };
            if (card == 79896) return;
            var source = make(1, "Orc", new[] { "penis", "arm" });
            source.isTemporaryActor = trigger != "revive";
            scopes["duelSource"] = new List<Character_Trainable> { source };
        }, out _, out bool started, out int completed, "EraOrc");
        Assert.IsFalse(started);
        Assert.IsEmpty(lines);
        Assert.AreEqual(0, completed);
    }

    [Test]
    public void OrcMarkBoundariesActionDrawsAndTranslationCoverage()
    {
        var method = typeof(EraDuelEvents).GetMethod("OrcNarration", BindingFlags.NonPublic | BindingFlags.Static);
        var flags = method.GetParameters()[3].ParameterType;
        var all = Enum.Parse(flags, "Solo, Vaginal, Anal, Oral, Full, Double");
        var used = new HashSet<string>();
        Dictionary<string,List<string>> Draw(int id, string trigger, int score, int choice)
        {
            var values = new Dictionary<string,List<string>>();
            Func<int,int> roll = n => choice % n;
            Func<string,string> line = key => { used.Add(key); return key; };
            Assert.IsTrue((bool)method.Invoke(null, new object[] { id, trigger, score, all, "Alice", values, roll, line }));
            return values;
        }
        var actions = new[] { "v", "full", "double", "a" };
        for (int choice = 0; choice < 10; choice++)
        {
            foreach (int score in new[] { 6, 7 })
            {
                var crush = Draw(39920, "destroy", score, choice);
                Assert.AreEqual(score == 7 && choice % 3 == 1 ? "oral" : "restrain", crush["orcAction1"][0]);
                Assert.AreEqual(score == 7 && choice % 3 == 2, crush.ContainsKey("orcAfter"));
                for (int card = 39920; card <= 39923; card++)
                {
                    var battle = Draw(card, "battle", score, choice);
                    Assert.AreEqual(score == 7 ? "expose" : "restrain", battle["orcAction1"][0]);
                    Assert.AreEqual("v", battle["orcAction2"][0]);
                    for (int i = 3; i <= 6; i++) Assert.AreEqual(actions[choice % 4], battle["orcAction" + i][0]);
                    Assert.AreEqual("expose", battle["orcAction7"][0]);
                }
            }
            Draw(39923, "revive", 0, choice);
            Draw(39923, "equip", 0, choice);
            Draw(79896, "capture", 0, choice);
            Draw(79896, "endPhase", 0, choice);
        }
        var dict = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraOrc_Events_loc.json")))["Dictionary"]["Entries"];
        foreach (var language in new[] { "en-us", "zh-cn" })
            foreach (var key in used)
            {
                string value = (string)dict[language][key];
                Assert.IsFalse(string.IsNullOrWhiteSpace(value), language + " " + key);
                StringAssert.DoesNotMatch(@"[ぁ-ヿ]", value, language + " " + key);
            }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void Branded39630EquipPrintsOpeningAndServiceLines(string language)
    {
        var lines = DispatchNarration(39630, "equip", language, (make, scopes, _) =>
        {
            scopes["duelSource"] = new List<Character_Trainable> { make(1, "Ecclesia", new[] { "mouth", "breast", "arm" }) };
            scopes["duelTargets"] = new List<Character_Trainable> { make(2, "Aluber", new[] { "penis" }) };
        }, out var loc, out bool started, out int completed);
        Assert.IsTrue(started);
        Assert.AreEqual(1, completed);
        CollectionAssert.AreEqual(new[] {
            loc["ed_39630_equip_L257"],
            loc["ed_39630_equip_L261"].Replace("$doer.firstname$", "Ecclesia").Replace("$receiver.firstname$", "Aluber")
        }, lines);
    }

    [TestCase(39633, "place", "ed_39633_place_L190", "zh-cn")]
    [TestCase(39633, "place", "ed_39633_place_L190", "en-us")]
    [TestCase(39634, "seed", "ed_39634_seed_L239", "zh-cn")]
    [TestCase(39634, "seed", "ed_39634_seed_L239", "en-us")]
    public void BrandedSeedbagGroupsPrintOpeningOnceAcrossMales(int card, string trigger, string key, string language)
    {
        // First male is ineligible (no penis); second and third are eligible. Opening must print once on the second.
        var lines = DispatchNarration(card, trigger, language, (make, scopes, _) =>
        {
            scopes["duelSource"] = new List<Character_Trainable> { make(1, "Seedbag", new[] { "vagina" }) };
            scopes["duelTargets"] = new List<Character_Trainable> {
                make(2, "Ineligible", Array.Empty<string>()),
                make(3, "MaleA", new[] { "penis" }),
                make(4, "MaleB", new[] { "penis" })
            };
        }, out var loc, out bool started, out int completed);
        Assert.IsTrue(started);
        Assert.AreEqual(1, completed);
        CollectionAssert.AreEqual(new[] { loc[key].Replace("$receiver.firstname$", "Seedbag") }, lines);
    }

    [TestCase(39633, "ed_39633_birth_L216", "ed_39633_birth_L228", "0", "zh-cn")]
    [TestCase(39633, "ed_39633_birth_L216", "ed_39633_birth_L228", "0", "en-us")]
    [TestCase(39633, "ed_39633_birth_L216", "ed_39633_birth_L228", "1", "zh-cn")]
    [TestCase(39634, "ed_39634_birth_L198", "ed_39634_birth_L210", "0", "zh-cn")]
    [TestCase(39634, "ed_39634_birth_L198", "ed_39634_birth_L210", "0", "en-us")]
    [TestCase(39634, "ed_39634_birth_L198", "ed_39634_birth_L210", "2", "en-us")]
    public void BrandedBirthFallbackAndExhaustionLine(int card, string openKey, string exhaustKey, string counters, string language)
    {
        var lines = DispatchNarration(card, "birth", language, (make, scopes, values) =>
        {
            scopes["duelTargets"] = new List<Character_Trainable> { make(1, "Host", new[] { "vagina" }) };
            values["duelCounters"] = new List<string> { counters };
        }, out var loc, out bool started, out int completed);
        Assert.IsTrue(started);
        Assert.AreEqual(1, completed);
        var expected = new List<string> { loc[openKey].Replace("$receiver.firstname$", "Host") };
        if (counters == "0") expected.Add(loc[exhaustKey].Replace("$receiver.firstname$", "Host"));
        CollectionAssert.AreEqual(expected, lines);
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void LubellionReactionPrintsOpeningOnceAcrossSaints(string language)
    {
        var lines = DispatchNarration(59740, "reaction", language, (make, scopes, _) =>
        {
            var aluber = make(1, "Aluber", new[] { "penis" });
            var saint1 = make(2, "Ecclesia", new[] { "organ" });
            var saint2 = make(3, "Fleurdelis", new[] { "organ" });
            // Put Aluber first as an ineligible self-pair so saint1 must be the one to consume the single opening.
            scopes["duelSource"] = new List<Character_Trainable> { aluber };
            scopes["duelTargets"] = new List<Character_Trainable> { aluber, saint1, saint2 };
        }, out var loc, out bool started, out int completed);
        Assert.IsTrue(started);
        Assert.AreEqual(1, completed);
        CollectionAssert.AreEqual(new[] { loc["ed_59740_revive_L267"] }, lines);
    }

    [TestCase("zh-cn", true)]
    [TestCase("en-us", true)]
    [TestCase("zh-cn", false)]
    public void Branded79779FeedChecksVaginaBeforeNarration(string language, bool hasVagina)
    {
        var lines = DispatchNarration(79779, "feed", language, (make, scopes, _) =>
        {
            scopes["duelTargets"] = new List<Character_Trainable> {
                make(1, "Ferrijit", hasVagina ? new[] { "vagina" } : Array.Empty<string>())
            };
        }, out var loc, out bool started, out int completed);
        Assert.AreEqual(hasVagina, started);
        Assert.AreEqual(hasVagina ? 1 : 0, completed);
        if (hasVagina)
            CollectionAssert.AreEqual(new[] { loc["ed_79779_feed_L153"].Replace("$receiver.firstname$", "Ferrijit") }, lines);
        else
            Assert.IsEmpty(lines);
    }

    [TestCase(PrideLevel.None, true)]
    [TestCase(PrideLevel.Low, true)]
    [TestCase(PrideLevel.Medium, false)]
    [TestCase(PrideLevel.High, false)]
    public void GoblinDialogueUsesTheRepresentedCharactersPride(PrideLevel pride, bool expected)
    {
        var check = typeof(EraDuelEvents).GetMethod("GoblinLowPride", BindingFlags.NonPublic | BindingFlags.Static);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        var copy = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            actor.Relationships = new RelationshipManager { CurrentPride = pride };
            copy.Relationships = new RelationshipManager { CurrentPride = expected ? PrideLevel.High : PrideLevel.None };
            typeof(Character_Trainable).GetField("DuelIdentity", InstanceFields).SetValue(copy, actor);
            Assert.AreEqual(expected, check.Invoke(null, new object[] { actor }));
            Assert.AreEqual(expected, check.Invoke(null, new object[] { copy }));
            actor.Relationships = null;
            Assert.AreEqual(false, check.Invoke(null, new object[] { copy }));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(copy);
            UnityEngine.Object.DestroyImmediate(actor);
        }
    }

    [TestCase("66676:summon", "pride", "L157,L158", "L155", "completed")]
    [TestCase("66676:synchro", "pride", "L183,L184", "L181", "completed")]
    [TestCase("79653:rope", "reins", "L182", "L180", "start_185")]
    [TestCase("79653:shield", "pride", "L216", "L214", "start_218")]
    [TestCase("79653:reaction", "pride", "L282", "L280", "start_284")]
    public void GoblinPrideBranchesRejoinBeforeTheSameAction(string key, string branch,
        string alternate, string original, string resume)
    {
        var nodes = LoadEventsByTriggerKey()[key].Single()["events"].ToDictionary(n => (string)n["label"]);
        var entries = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraGoblin_Events_loc.json")))["Dictionary"]["Entries"];
        bool silentPre = resume == "completed";
        if (silentPre)
        {
            var resolve = nodes["resolve"]["options"][0];
            Assert.IsTrue((bool)resolve["apSilent"], key);
            Assert.AreEqual(branch, (string)resolve["apSuccessLabel"], key);
            Assert.AreEqual(branch, (string)resolve["apFailureLabel"], key);
            Assert.IsTrue(nodes["completed"]["Results"].Any(r =>
                (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve"), key);
        }
        var options = nodes[branch]["options"];
        CollectionAssert.AreEqual(new[] { "appendStringEquals", "goblinLowPride", "1" },
            options[0]["self_chara_conditions"][0]["parameters"].Values<string>());
        Assert.IsNull(options[1]["self_chara_conditions"]);
        for (int i = 0; i < 2; i++)
        {
            string next = (string)options[i]["Results"][0]["arguments"][1];
            foreach (var label in (i == 0 ? alternate : original).Split(','))
            {
                Assert.AreEqual(label, next);
                string line = "ed_" + key.Replace(':', '_') + "_" + label;
                Assert.AreEqual(line, (string)nodes[next]["line"]);
                if (silentPre) Assert.AreEqual("resolve", (string)nodes[next]["UISpec"]["portraitFromAP"]);
                foreach (string language in new[] { "zh-cn", "en-us" })
                    Assert.IsNotEmpty((string)entries[language][line]);
                next = (string)nodes[next]["nextEntryLabel"];
            }
            Assert.AreEqual(resume, next);
        }
    }

    [TestCase(51961, 217, 232)]
    [TestCase(51962, 180, 197)]
    [TestCase(51963, 190, 212)]
    [TestCase(51964, 216, 238)]
    [TestCase(51965, 194, 218)]
    public void WaterKinKeepsEveryEquipTextLineInSourceOrder(int card, int first, int last)
    {
        var dir = EraDuelEventsDir();
        var entries = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraWaterKin_Events_loc.json")))["Dictionary"]["Entries"];
        var ev = LoadEventsByTriggerKey()[card + ":equip"].Single();
        var nodes = ev["events"].ToDictionary(n => (string)n["label"]);
        var next = "start";
        int expected = first, actions = 0;
        var seen = new HashSet<string>();
        while (next != "finish")
        {
            Assert.IsTrue(seen.Add(next), next);
            var node = nodes[next];
            if (node["options"] != null)
            {
                var action = node["options"][0];
                if ((string)node["label"] == "resolve")
                {
                    Assert.IsTrue((bool)action["apSilent"], $"{card} resolve apSilent");
                    Assert.AreEqual("ok", (string)action["apSuccessLabel"]);
                    Assert.AreEqual($"L{expected}", (string)action["apFailureLabel"]);
                    next = "ok";
                    actions++;
                    continue;
                }
                if ((string)node["label"] == "ok")
                {
                    next = (string)action["Results"].Last["arguments"][1];
                    continue;
                }
                Assert.AreEqual("after_sex", (string)node["label"]);
                Assert.AreEqual("completed", (string)action["Results"][0]["arguments"][1]);
                Assert.AreEqual("finish", (string)node["options"][1]["Results"][0]["arguments"][1]);
                next = "completed";
                continue;
            }
            string key = $"ed_{card}_equip_L{expected++}";
            Assert.AreEqual(key, (string)node["line"]);
            foreach (string language in new[] { "zh-cn", "en-us" })
                Assert.IsNotEmpty((string)entries[language][key], key);
            next = (string)node["nextEntryLabel"];
        }
        Assert.AreEqual(last + 1, expected);
        Assert.AreEqual(1, actions);
    }

    [Test]
    public void SexPatronKeepsTheTransformationAndServiceBlocks()
    {
        var events = LoadEventsByTriggerKey();
        foreach (int card in new[] { 42501, 42502, 42503, 42505, 42506, 42507 })
        {
            var light = events[card + ":light"].Single()["events"].ToArray();
            int action = Array.FindIndex(light, n => n["options"] != null);
            Assert.AreEqual(5, action, card.ToString());
            Assert.AreEqual(card == 42503 ? 7 : 6, light.Skip(action + 1).Count(n => !string.IsNullOrEmpty((string)n["line"])), card.ToString());
            var service = events[card + ":serve"].Single()["events"];
            int lines = card switch { 42501 or 42506 => 6, 42503 => 7, _ => 5 };
            Assert.AreEqual(lines, service.Count(n => !string.IsNullOrEmpty((string)n["line"])), card.ToString());
        }
    }

    [Test]
    public void DuelTimingSeparatesNestedWorkAndCountsAttemptedRounds()
    {
        var timing = typeof(EraDuelEvents).Assembly.GetType("EraDuelTiming", true);
        var runType = timing.GetNestedType("Run", BindingFlags.NonPublic);
        var scopeType = timing.GetNestedType("Scope", BindingFlags.NonPublic);
        var phaseType = timing.GetNestedType("Phase", BindingFlags.NonPublic);
        var run = (IDisposable)Activator.CreateInstance(runType, InstanceFields, null, new object[] { "sample" }, null);
        IDisposable Measure(string phase) => (IDisposable)Activator.CreateInstance(scopeType, InstanceFields,
            null, new object[] { run, Enum.Parse(phaseType, phase) }, null);
        // Empty scopes can measure zero on a coarse clock and have no peak round.
        void AdvanceClock()
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            Assert.IsTrue(System.Threading.SpinWait.SpinUntil(() => System.Diagnostics.Stopwatch.GetTimestamp() > start, 1000));
        }
        using (run)
        {
            using (Measure("Round"))
            using (Measure("Execute"))
            using (Measure("ResultCheck"))
            {
                AdvanceClock();
                using (Measure("Kojo")) AdvanceClock();
            }
            using (Measure("Round"))
            using (Measure("CommandExperience")) AdvanceClock();
        }
        long Read(string field) => (long)runType.GetField(field, InstanceFields).GetValue(run);
        var ticks = (long[])runType.GetField("ticks", InstanceFields).GetValue(run);
        Assert.AreEqual(Read("last") - Read("start"), ticks.Sum());
        var first = (long[])runType.GetField("firstTicks", InstanceFields).GetValue(run);
        var peak = (long[])runType.GetField("peakTicks", InstanceFields).GetValue(run);
        var peakRound = (int[])runType.GetField("peakRound", InstanceFields).GetValue(run);
        int PhaseIndex(string name) => (int)Enum.Parse(phaseType, name);
        int result = PhaseIndex("ResultCheck"), command = PhaseIndex("CommandExperience");
        Assert.AreEqual(ticks[result], first[result]);
        Assert.AreEqual(0, first[command]);
        Assert.AreEqual(ticks[command], peak[command]);
        Assert.AreEqual(1, peakRound[result]);
        Assert.AreEqual(2, peakRound[command]);
        var log = new System.Text.StringBuilder();
        runType.GetMethod("Append", InstanceFields).Invoke(run, new object[] { log, 2 });
        StringAssert.Contains("Run 2 sample", log.ToString());
        StringAssert.Contains("AP rounds attempted=2", log.ToString());
        StringAssert.Contains("Kojo ", log.ToString());
        StringAssert.Contains(" peak=", log.ToString());
        StringAssert.Contains(" round=2", log.ToString());
    }

    [Test]
    public void DuelCandidatesKeepVariantsAndGeneralModsInOrder()
    {
        var index = new Index_Events();
        void Add(string id, string card = null, string trigger = null)
        {
            var def = new global::Event { ID = id, trigger = EventTrigger.OnDuelEffect };
            if (card != null) def.SelfValidator.chara_conditions.Add(new Event_CharaCondition
                { parameters = new List<string> { "appendStringEquals", "duelCardId", card } });
            if (trigger != null) def.SelfValidator.chara_conditions.Add(new Event_CharaCondition
                { parameters = new List<string> { "appendStringEquals", "duelTrigger", trigger } });
            index.list.Add(def);
        }
        Add("general");
        Add("first", "1", "attack");
        Add("otherCard", "2", "attack");
        Add("partial", "1");
        Add("otherTrigger", "1", "Attack");
        Add("second", "1", "attack");
        index.RegisterAllID(new List<string>());
        CollectionAssert.AreEqual(new[] { "general", "first", "partial", "second" },
            index.GetDuelCandidates("1", "attack").Select(e => e.ID));
        CollectionAssert.AreEqual(new[] { "general", "partial" },
            index.GetDuelCandidates("3", "attack").Select(e => e.ID));
    }

    [Test]
    public void AllDuelEventPacksLoadAndRegister()
    {
        var files = Directory.GetFiles(EraDuelEventsDir(), "*_Events.json");
        Assert.IsNotEmpty(files);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            // The runtime skips the whole file if even one execution type is invalid.
            var json = File.ReadAllText(file);
            var expected = JObject.Parse(json)["Events"]["list"].Values<string>("ID").ToArray();
            Assert.IsNotEmpty(expected, file);
            Index_Events events = null;
            Assert.DoesNotThrow(() =>
            {
                events = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(json, UtilityEX.SerializerSettings).Events;
                events.OnAfterDeserialize();
                events.RegisterAllID(new List<string>());
            }, file);
            var registered = events.GetByTrigger(EventTrigger.OnDuelEffect);
            CollectionAssert.AreEquivalent(expected, registered.Select(e => e.ID), file);
            foreach (var group in registered.GroupBy(e => (
                card: e.SelfValidator.chara_conditions[0].parameters[2],
                trigger: e.SelfValidator.chara_conditions[1].parameters[2])))
                CollectionAssert.AreEqual(group, events.GetDuelCandidates(group.Key.card, group.Key.trigger), file);
            foreach (var ev in registered)
            {
                Assert.IsTrue(ids.Add(ev.ID), "Duplicate duel event " + ev.ID + " in " + file);
                Assert.IsNotNull(ev.GetEntryWithLabel("start"), ev.ID);
            }
        }
    }

    // Exercise dynamic keys with the same selector used by the dispatcher, including
    // both outcomes of nested RAND:2 draws under every RAND:3 arm.
    static HashSet<string> RestoreNarrationKeys()
    {
        var method = typeof(EraDuelEvents).GetMethod("MaidRestore", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        var keys = new HashSet<string>();
        string Record(string key)
        {
            if (key.StartsWith("ed_39907_restore_", StringComparison.Ordinal)) keys.Add(key);
            return key;
        }
        void Draw(int id, int score, int draw, int helpers, bool virgin, bool possession)
        {
            var values = new Dictionary<string, List<string>>();
            if (possession) values.Add("mmPossession", new List<string> { "yes" });
            method.Invoke(null, new object[] { id, score, virgin, "Jane", "John", values,
                (Func<int, int>)(count => draw % count), (Func<string, string>)Record });
            string Get(string name) => values["mmRestore" + name].Single();
            Assert.AreEqual(score >= 8 ? "3" : draw % 3 == 2 ? "8" : "6", Get("OpenCount"));
            Assert.AreEqual(helpers.ToString(), Get("HelperCount"), id.ToString());
            for (int i = 0; i < helpers; i++) Assert.IsNotEmpty(Get("Helper" + i));
            for (int i = 1; i <= 4; i++)
            {
                bool silent = score >= 8 && draw == 10;
                Assert.AreEqual(silent ? "1" : "0", Get("Silent" + i));
                Assert.AreEqual(silent, Get("Round" + i).Length == 0);
            }
            Assert.AreEqual(possession, values.ContainsKey("mmRestorePraise"));
            Assert.AreEqual(possession, values.ContainsKey("mmRestoreEnd"));
            if (draw == 11)
                StringAssert.Contains("_L" + (score < 8 ? virgin ? 341 : 343 : virgin ? 502 : 506), Get("Round1"));
        }
        foreach (bool virgin in new[] { true, false })
        {
            for (int draw = 0; draw < 24; draw++)
            foreach (int score in new[] { 7, 8 })
                Draw(0, score, draw, 0, virgin, virgin);
            for (int draw = 0; draw < 6; draw++)
            {
                foreach (int id in new[] { 1882, 1890, 2241, 1950, 1000, 1263, 1290, 1340, 1390,
                    1370, 1350, 1445, 2055, 2110, 2075, 2100, 1252, 1920 })
                    Draw(id, 7, draw, 1, virgin, false);
                Draw(1000, 8, draw, 5, virgin, true);
                Draw(2130, 8, draw, draw % 3 == 2 ? 6 : 5, virgin, true);
            }
        }
        foreach (int score in new[] { 7, 8 })
        {
            Draw(1260, score, 23, 0, false, false);
            Draw(1280, score, 23, 0, false, false);
        }
        Assert.AreEqual(95, keys.Count(k => k.StartsWith("ed_39907_restore_h", StringComparison.Ordinal)));
        return keys;
    }

    [Test]
    public void MachineRestoreKeepsHelperAndPossessionIndependentOfFourRounds()
    {
        var nodes = LoadEventsByTriggerKey()["39907:restore"].Single()["events"].ToDictionary(n => (string)n["label"]);
        var actions = nodes.Values.SelectMany(n => n.SelectTokens("options[*].apPreviews[*]")).ToArray();
        CollectionAssert.AreEqual(new[] { 15, 6, 3, 3, 3, 15 }, actions.Select(a => (int)a["repeat"]));
        Assert.IsTrue(actions.Take(5).All(a => (string)a["com"] == "com_sex_madmachine_09"));
        Assert.AreEqual("com_sex_P_cowgirl", (string)actions.Last()["com"]);
        Assert.AreEqual("start_s1", (string)nodes["extra"]["options"][0]["Results"][0]["arguments"][1]);
        var possession = nodes["start_s2"]["options"];
        CollectionAssert.AreEqual(new[] { "appendStringEquals", "mmPossession", "yes" },
            possession[0]["self_chara_conditions"][0]["parameters"].Values<string>());
        Assert.AreEqual("praise", (string)possession[0]["apSuccessLabel"]);
        Assert.AreEqual("summary", (string)possession[0]["apFailureLabel"]);
        Assert.AreEqual("summary", (string)possession[1]["Results"][0]["arguments"][1]);
        Assert.AreEqual("summary", (string)nodes["end"]["nextEntryLabel"]);
        foreach (string language in new[] { "en-us", "zh-cn" })
        {
            var lines = DispatchMachineOpening(39907, "restore", language, actor =>
            {
                actor.FirstName = "Jane";
                actor.baseTemplateID = "era_duel_1000";
            }, out var loc);
            CollectionAssert.Contains(new[] { 3, 6, 8 }, lines.Count);
            foreach (var voice in new[] { "r0", "r2", "r3", "r5", "r7", "f0", "f1", "f2", "f3", "f4", "f5", "f7" })
            {
                var pool = loc["ed_39907_restore_" + voice];
                for (int i = 0; i < 20; i++)
                {
                    string text = LocalizeDictionary.ExpandChoices(pool, n => { Assert.AreEqual(20, n); return i; });
                    StringAssert.DoesNotMatch(@"[{}|$ぁ-ヿ]", text);
                }
            }
            foreach (var line in lines) StringAssert.DoesNotMatch(@"[{}|$ぁ-ヿ]", line);
        }
    }

    [Test]
    public void MachineActionsAndRepeatBudgets()
    {
        var data = Read("COM_Defs/COM_sex/COM_MadMachine_nsfw.json");
        var toys = data["BodyPartBases"]["BodyInternal_Base"].Where(t => (bool)t["isArtificial"])
            .Select(t => (string)t["id"]).ToHashSet();
        var commands = data["COMs"]["list"].ToDictionary(t => (int)t["action"]);
        CollectionAssert.AreEquivalent(Enumerable.Range(1, 23).Except(new[] { 11, 18 }), commands.Keys);
        foreach (var pair in commands)
        {
            var c = pair.Value;
            var action = c.ToObject<COM_MadMachine>();
            Assert.AreEqual("com_sex_madmachine_" + pair.Key.ToString("00"), action.ID);
            Assert.IsTrue(action.hidden && action.injectOnly, action.ID);
            Assert.AreEqual(pair.Key == 13 || pair.Key == 14, action.Masturbation);
            Assert.AreEqual(pair.Key is >= 13 and <= 17 or 20, action.Hypnotized);
            var req = c["requirements"]["requirement"];
            Assert.AreEqual(0, (int)req["receiverCount"]);
            Assert.IsFalse((bool)req["req_Doers"]["requireAction"]);
            if (!string.IsNullOrEmpty(action.toy)) Assert.Contains(action.toy, toys.ToList());
            if (!string.IsNullOrEmpty(action.surfaceToy)) Assert.Contains(action.surfaceToy, toys.ToList());
            Assert.AreEqual(action.channels.Length, action.channels.Distinct().Count());
        }
        CollectionAssert.AreEquivalent("CVABM", (string)commands[10]["channels"]);
        Assert.IsEmpty((string)commands[10]["toy"]);
        int[] rounds = { 1, 1, 1, 1 };
        int[] Shares(int total) => Enumerable.Range(0, rounds.Length)
            .Select(i => EraDuelEvents.RoundShare(rounds, i, total)).ToArray();
        CollectionAssert.AreEqual(new[] { 4, 4, 4, 3 }, Shares(15));
        CollectionAssert.AreEqual(new[] { 2, 1, 1, 1 }, Shares(5));
        CollectionAssert.AreEqual(new[] { 1, 1, 0, 0 }, Shares(2));
        rounds = new[] { 0, 2, 0, 2 };
        Assert.AreEqual((0, 1), EraDuelEvents.SegmentRange(rounds, 0, 2));
        Assert.AreEqual((1, 1), EraDuelEvents.SegmentRange(rounds, 2, 2));
        Assert.AreEqual((2, 1), EraDuelEvents.SegmentRange(rounds, 3, 3));
        CollectionAssert.AreEqual(new[] { 5, 5, 4, 4 }, Shares(9));
        rounds = new[] { 1, 1, 1 };
        CollectionAssert.AreEqual(new[] { 3, 3, 3 }, Shares(9));
        rounds = new[] { 0, 2, 4 };
        Assert.AreEqual(3, EraDuelEvents.RoundShare(rounds, 1, 6, true));
        Assert.AreEqual(6, EraDuelEvents.RoundShare(rounds, 1, 6));
    }

    const BindingFlags InstanceFields = BindingFlags.NonPublic | BindingFlags.Instance;

    static void SetMarkTraining(Character_Trainable actor, PrideLevel pride, float pain, params int[] levels)
    {
        actor.Relationships = new RelationshipManager { CurrentPride = pride };
        actor.Relationships.ReEstablishParent(actor);
        var manager = new SkillManager();
        typeof(Character_Trainable).GetField("_Skills", InstanceFields).SetValue(actor, manager);
        manager.debug_experienceLogs["experience_pain"] = pain;
        var skills = (Dictionary<string, SkillInstance>)typeof(SkillManager).GetField("skills", InstanceFields).GetValue(manager);
        for (int i = 0; i < levels.Length; i++)
        {
            string id = "skill_sensitivity_" + "VACBWM"[i];
            var skill = new SkillInstance(new CharaSkill { ID = id });
            skill.ReEstablishParent(actor, id);
            typeof(SkillInstance).GetField("currentLevel", InstanceFields).SetValue(skill, levels[i]);
            skills.Add(id, skill);
        }
    }

    sealed class UnmetSkillRequirement : CharaSkill.Require
    {
        public override bool Validate(Character_Trainable c, List<string> tooltips = null) => false;
        public override void NotifyUpgrade(Character_Trainable c, List<string> messages = null) { }
    }

    [Test]
    public void CharacterSkillLookupUsesLiveSkillsWithoutCopyingTheList()
    {
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            SetMarkTraining(actor, PrideLevel.High, 0, 1, 3);
            const string id = "skill_sensitivity_A";
            var skills = (Dictionary<string, SkillInstance>)typeof(SkillManager)
                .GetField("skills", InstanceFields).GetValue(actor.Skills);
            var expected = skills[id];
            Assert.AreSame(expected, actor.GetSkill(id));
            Assert.AreEqual(3, actor.GetSkillLevel(id));
            Assert.IsNull(actor.GetSkill(null));
            Assert.AreEqual(0, actor.GetSkillLevel("missing"));

            // Warm lookups with no requirements isolate the lookup from validation costs.
            long before = GC.GetAllocatedBytesForCurrentThread();
            var found = actor.GetSkill(id);
            int level = actor.GetSkillLevel(id);
            var missing = actor.GetSkill("missing");
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated);
            Assert.AreSame(expected, found);
            Assert.AreEqual(3, level);
            Assert.IsNull(missing);

            expected.BaseRef.requirements = new UnmetSkillRequirement();
            Assert.AreSame(expected, actor.GetSkill(id));
            Assert.AreEqual(0, actor.GetSkillLevel(id));
            skills[id] = new SkillInstance();
            Assert.IsNull(actor.GetSkill(id));
            Assert.AreEqual(0, actor.GetSkillLevel(id));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(actor);
        }
    }

    [TestCase(4, 49.9f, PrideLevel.High, 0)]
    [TestCase(5, 50, PrideLevel.Medium, 1)]
    [TestCase(9, 299.9f, PrideLevel.Medium, 1)]
    [TestCase(10, 300, PrideLevel.Low, 2)]
    [TestCase(19, 999.9f, PrideLevel.Low, 2)]
    [TestCase(20, 1000, PrideLevel.None, 3)]
    public void EraMarksUseRepresentedTraining(int total, float pain, PrideLevel pride, int expected)
    {
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        var copy = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            int n = total / 5;
            SetMarkTraining(actor, pride, pain, n, n, n, n, total - 4 * n, 10);
            typeof(Character_Trainable).GetField("DuelIdentity", InstanceFields).SetValue(copy, actor);
            Assert.AreEqual(expected, copy.GetEraMark(EraMark.Pleasure));
            Assert.AreEqual(expected, copy.GetEraMark(EraMark.Pain));
            Assert.AreEqual(expected, copy.GetEraMark(EraMark.Submission));
            Assert.AreEqual(0, copy.GetEraMark(EraMark.Resistance));
            Assert.AreEqual(expected * 3, copy.GetEraMarkScore());
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(copy);
            UnityEngine.Object.DestroyImmediate(actor);
        }
    }

    [Test]
    public void EraMarksUseOnlyEffectiveDirectedScoresAndNeverPersistBonuses()
    {
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            SetMarkTraining(actor, PrideLevel.Low, 300, 10);
            var rel = new Character_Relationship { Manager = actor.Relationships };
            var scores = (float[])typeof(Character_Relationship).GetField("relationshipScores", InstanceFields).GetValue(rel);
            scores[(int)RelationshipScoreType.Trust] = 300;
            scores[(int)RelationshipScoreType.Fear] = 300;
            scores[(int)RelationshipScoreType.Desire] = 300;
            // Low pride halves trust. No lust or stress status means zero effective desire and fear.
            Assert.AreEqual(150, rel.Trust);
            Assert.AreEqual(3, actor.GetEraMark(EraMark.Submission, rel));
            Assert.AreEqual(2, actor.GetEraMark(EraMark.Pain, rel));
            Assert.AreEqual(2, actor.GetEraMark(EraMark.Pleasure, rel));
            foreach (int badwill in new[] { 0, 49, 50, 99, 100, 149, 150, 300 })
            {
                scores[(int)RelationshipScoreType.Badwill] = badwill * 2;
                Assert.AreEqual(badwill, rel.Badwill);
                int resistance = Math.Min(3, badwill / 50);
                Assert.AreEqual(resistance, actor.GetEraMark(EraMark.Resistance, rel));
                Assert.AreEqual(7 - resistance, actor.GetEraMarkScore(rel));
                Assert.AreEqual(6, actor.GetEraMarkScore());
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(actor); }
    }

    [TestCase(0)]
    [TestCase(1)]
    public void PlayerDuelShowsOtherMonstersAcrossDeferredLogSections(int seat)
    {
        var host = new GameObject("Duel log fixture");
        host.SetActive(false);
        var priorCampaign = scr_System_CampaignManager.current;
        var priorUpdate = scr_UpdateHandler.current;
        var priorTime = scr_System_Time.current;
        var player = ScriptableObject.CreateInstance<Character_Trainable>();
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            var update = scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            campaign.Observer_MessageLogs += (_, __) => { };
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(player, 0);
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(actor, 1);
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", InstanceFields)
                .SetValue(campaign, new Dictionary<int, Character_Trainable> { [0] = player, [1] = actor });
            var roster = new MistEra.Duels.EraDuelRoster();
            EventInstance Create() => (EventInstance)typeof(EraDuelEvents)
                .GetMethod("CreateDuelEvent", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { actor, "test", roster });
            var otherDuel = Create();
            roster.BindDuelist(seat, 0);
            var duel = Create();
            Assert.IsFalse(otherDuel.isPlayerRelated);
            Assert.IsTrue(duel.isPlayerRelated);
            duel.silent = true;
            Assert.IsFalse(duel.isVisible);
            duel.silent = false;

            var desc = new DescriptionCollector { message = "participant", message_excludeRelated = "bystander" };
            desc.relevantActors.Add(2);
            var reaction = new KojoCollector { selfRef = 2, collect = new MessageCollect_KojoEntry { message = "reaction" } };
            reaction.LoadRelevantActors(new List<int> { 2 });
            Assert.IsTrue(desc.RightAlign(actor));
            Assert.IsFalse(reaction.VisibleTo(actor));
            var remoteRoom = new Room_Instance();
            remoteRoom.RoomChara.Add(actor);
            using (MessageCollect.SuppressPresentation())
                duel.message.AddKojo(reaction, remoteRoom);
            Assert.AreEqual(0, duel.message.MessageCount);
            foreach (var ev in new[] { duel, otherDuel })
            {
                ev.message.AddMessage_Before(desc, false, null);
                ev.message.AddKojo(reaction, remoteRoom);
            }
            Assert.AreEqual(0, otherDuel.message.MessageCount);
            Assert.AreEqual(2, duel.message.MessageCount);
            // Body checks put the announcement in EXP and the reaction in the general after list.
            duel.message.exp.AppendClimaxMSG(2, "announcement");
            duel.message.AddMessage_After(reaction);
            typeof(EventInstance).GetMethod("FlushCollectLogsWithExperience", InstanceFields)
                .Invoke(duel, new object[] { duel.message, actor, null });
            Assert.IsEmpty(campaign.Logs);
            foreach (var callback in (List<Action>)typeof(scr_UpdateHandler)
                .GetField("eventCallbacks", InstanceFields).GetValue(update)) callback();
            CollectionAssert.AreEqual(new[] { "participant", "reaction", "announcement", "reaction" },
                campaign.Logs.Cast<Message_Text>().SelectMany(m => m.Messages).SelectMany(m => m.Iterate()));
            Assert.IsTrue(desc.RightAlign(actor));
            Assert.IsFalse(reaction.VisibleTo(actor));
        }
        finally
        {
            scr_System_CampaignManager.current = priorCampaign;
            scr_UpdateHandler.current = priorUpdate;
            scr_System_Time.current = priorTime;
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(player);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("", EventTrigger.OnDuelEffect, true, APKojoMode.SuccessOnly)]
    [TestCase("", EventTrigger.None, false, APKojoMode.Always)]
    [TestCase("\"apLogOncePerBlock\":false,\"apKojoMode\":\"None\"", EventTrigger.OnDuelEffect, false, APKojoMode.None)]
    [TestCase("\"apLogOncePerBlock\":true,\"apKojoMode\":\"Always\"", EventTrigger.None, true, APKojoMode.Always)]
    public void APLogDefaultsAndOverrides(string json, EventTrigger trigger, bool once, APKojoMode mode)
    {
        var option = JObject.Parse("{" + json + "}").ToObject<global::Event.EventEntry.Options>();
        Assert.AreEqual(once, option.GetType().GetMethod("LogOnce", InstanceFields).Invoke(option, new object[] { trigger }));
        Assert.AreEqual(mode, option.GetType().GetMethod("KojoMode", InstanceFields).Invoke(option, new object[] { trigger }));
    }

    [TestCase(APKojoMode.SuccessOnly, true, "pass", 1)]
    [TestCase(APKojoMode.SuccessOnly, true, "", 1)]
    [TestCase(APKojoMode.SuccessOnly, false, "last failure", -1)]
    [TestCase(APKojoMode.Always, true, "last failure", 2)]
    [TestCase(APKojoMode.None, true, "last failure", -1)]
    public void APBlockPairsOneCheckWithItsOwnDialogue(APKojoMode mode, bool pass, string expected, int speaker)
        => WithAPReportingFixture((_, _) => CheckAPBlock(mode, pass, expected, speaker));

    static void WithAPReportingFixture(Action<GameObject, Character_Trainable> check)
    {
        var host = new GameObject("AP reporting fixture");
        host.SetActive(false);
        var prior = scr_System_CampaignManager.current;
        var priorControl = scr_System_CentralControl.current;
        var player = ScriptableObject.CreateInstance<Character_Trainable>();
        var language = typeof(LocalizeDictionary).GetProperty("Instance");
        var previousLanguage = LocalizeDictionary.Instance;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var previousCache = cache.GetValue(null);
        try
        {
            cache.SetValue(null, new Dictionary<string, string>());
            language.SetValue(null, host.AddComponent<LocalizeDictionary>());
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            player.FirstName = "Tester";
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(player, 0);
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, new Dictionary<int, Character_Trainable> { [0] = player });
            check(host, player);
        }
        finally
        {
            scr_System_CampaignManager.current = prior;
            scr_System_CentralControl.current = priorControl;
            language.SetValue(null, previousLanguage);
            cache.SetValue(null, previousCache);
            UnityEngine.Object.DestroyImmediate(player);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void APSilentKeepsQueuedPortraitAndFlushesOnlyTheCurrentReportOnce()
    {
        WithAPReportingFixture((host, player) =>
        {
            var priorTime = scr_System_Time.current;
            var priorSerializer = scr_System_Serializer.current;
            var other = ScriptableObject.CreateInstance<Character_Trainable>();
            try
            {
                scr_System_Time.current = host.AddComponent<scr_System_Time>();
                scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
                scr_System_Serializer.current.MasterList = new MasterList();
                var races = scr_System_Serializer.current.MasterList.humanoid_Races;
                ((List<Humanoid_Race>)typeof(Humanoid_Race_Index).GetField("list", InstanceFields).GetValue(races))
                    .Add(new Humanoid_Race { ID = "humanRace_human" });
                races.RegisterAllID(new List<string>());
                typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(other, 42);
                foreach (var actor in new[] { player, other })
                {
                    actor.SetDuelPresentation(0, null);
                    actor.Body = new Character_Body();
                    typeof(Character_Body).GetField("owner", InstanceFields).SetValue(actor.Body, actor);
                    var part = new BodyPart_Instance();
                    typeof(BodyPart_Instance).GetField("basePointer", InstanceFields).SetValue(part, new BodyPart_Base());
                    typeof(Character_Body).GetField("body", InstanceFields).SetValue(actor.Body,
                        new List<BodyPart_Instance> { part });
                    typeof(Character_Trainable).GetField("_actorKeywords", InstanceFields)
                        .SetValue(actor, new List<string> { "actor_" + actor.RefID });
                }
                CheckSilentAP(player, other);
            }
            finally
            {
                scr_System_Time.current = priorTime;
                scr_System_Serializer.current = priorSerializer;
                UnityEngine.Object.DestroyImmediate(other);
            }
        });
    }

    static void CheckSilentAP(Character_Trainable player, Character_Trainable other)
    {
        var ev = new EventInstance(player, "", "", immediateInit: false)
            { silent = true, SilentSink = new ExpeditionSilentRunner.Sink() };
        ev.Targets["speaker"] = new List<Character_Trainable> { other };
        var option = JObject.Parse(@"{'apSilent':true,'apKojoMode':'SuccessOnly'}")
            .ToObject<global::Event.EventEntry.Options>();
        Assert.IsTrue(option.apSilent);
        Assert.IsFalse(new global::Event.EventEntry.Options().apSilent);
        var authored = JObject.Parse(@"{'portraitRefKey':'speaker','portraitFromAP':'executeA','selfTags':['smile']}")
            .ToObject<UISpec>();
        var flush = JObject.Parse(@"{'Type':'FlushAPReport','arguments':['executeA']}")
            .ToObject<global::Event.EventEntry.Executor>();
        var original = ev.message;
        var type = typeof(EventInstance);
        void Run(string pose, bool swap, bool interrupted = false)
        {
            type.GetMethod("BeginSilentAP", InstanceFields).Invoke(ev, new object[] { "executeA", 0 });
            option.apLogOncePerBlock = true;
            type.GetMethod("BeginAPReport", InstanceFields).Invoke(ev, new object[] { option, interrupted ? 2 : 0 });
            var command = new COM_Sex { comTags = { "sex" }, portraitTags = { pose } };
            var ap = new ActionPackage_Sex { requestAccepted = true, executeSuccessful = true };
            typeof(ActionPackage).GetField("targetCOMCache", InstanceFields).SetValue(ap, command);
            var ep = new EvaluationPackage(swap ? other : player, swap ? player : other, command, ap);
            typeof(EvaluationPackage).GetField("response", InstanceFields).SetValue(ep, Memory_Response.Success);
            ap.ListEP.Add(ep);
            ((List<KojoCollector>)typeof(ActionPackage).GetField("ResultKojo", InstanceFields).GetValue(ap))
                .Add(new KojoCollector { collect = new MessageCollect_KojoEntry { message = pose } });
            type.GetMethod("CaptureAPPortraits", InstanceFields).Invoke(ev, new object[] { ap });
            var report = type.GetField("apReport", InstanceFields).GetValue(ev);
            report.GetType().GetMethod("Record", InstanceFields).Invoke(report, new object[] { ap, new List<int>() });
            ev.message.exp.AddExperience(0, "experience_sex_C_climax", 3);
            if (interrupted) type.GetMethod("FlushAPSegment", InstanceFields).Invoke(ev, null);
            else type.GetMethod("FinishAPReport", InstanceFields).Invoke(ev, new object[] { false });
            type.GetMethod("EndSilentAP", InstanceFields).Invoke(ev, null);
            Assert.AreSame(original, ev.message);
            Assert.AreEqual(0, original.MessageCount);
            Assert.IsEmpty(ev.SilentSink.Tooltips);
        }
        UISpec QueueLine()
        {
            var spec = ev.CurrentUISpec.Overwrite(authored).Clone();
            EventLineSnapshot.Take(ev, "", "", spec);
            return spec;
        }

        CollectionAssert.AreEqual(new[] { "smile" }, QueueLine().SelfTags);
        Run("poseA", false);
        var first = QueueLine();
        Run("poseB", true);
        var second = QueueLine();
        CollectionAssert.IsSubsetOf(new[] { "sex", "receiver", "poseA", "smile" }, first.SelfTags);
        CollectionAssert.IsSubsetOf(new[] { "actor_0", "doer", "poseA" }, first.TargetTags);
        CollectionAssert.IsSubsetOf(new[] { "actor_0", "doer", "poseA" }, first.TargetTags);
        CollectionAssert.DoesNotContain(first.SelfTags, "poseB");
        CollectionAssert.IsSubsetOf(new[] { "sex", "doer", "poseB", "smile" }, second.SelfTags);
        CollectionAssert.DoesNotContain(second.SelfTags, "poseA");
        CollectionAssert.AreEqual(new[] { "smile" }, authored.SelfTags);
        Assert.IsTrue(EventUtility.Execute(ev, flush));
        Assert.IsTrue(EventUtility.Execute(ev, flush));
        typeof(ExpeditionSilentRunner.Sink).GetMethod("FlushExperience", InstanceFields).Invoke(ev.SilentSink, null);
        Assert.AreEqual(2, ev.SilentSink.Tooltips.Count);
        CollectionAssert.Contains(ev.SilentSink.Tooltips, "poseB");
        Assert.IsTrue(ev.SilentSink.Tooltips.Any(line => line.Contains("+3")));
        CollectionAssert.Contains(QueueLine().SelfTags, "poseB");

        ev.SilentSink.Tooltips.Clear();
        Run("first segment", false, interrupted: true);
        type.GetMethod("InterruptAPReport", InstanceFields).Invoke(ev, null);
        Assert.IsEmpty(ev.SilentSink.Tooltips);
        Assert.IsTrue(EventUtility.Execute(ev, flush));
        CollectionAssert.Contains(ev.SilentSink.Tooltips, "first segment");

        // Re-enter the same branch with no valid preview. The real option path must
        // replace the prior record even when it never obtains an executable AP.
        type.GetField("currentEvent", InstanceFields).SetValue(ev, new global::Event());
        type.GetField("currentEntry", InstanceFields).SetValue(ev,
            new global::Event.EventEntry.EventEntry_Branch { label = "executeA" });
        option.apSuccessLabel = "unused";
        Assert.IsFalse(EventUtility.Execute(ev, option));
        CollectionAssert.AreEqual(new[] { "smile" }, QueueLine().SelfTags);
        CollectionAssert.Contains(first.SelfTags, "poseA");
    }

    [Test]
    public void EventInjectedContextTagsAndCorruptedVariantWork()
    {
        // 1. EventAPPreview deserialization
        var preview = JObject.Parse(@"{'doer':'doer','receiver':'receiver','com':'com_sex_P_doggy','doerTags':['rape'],'receiverTags':['raped'],'comTags':['forced'],'firstExpKojoID':'none','preventFirstExperience':true}")
            .ToObject<EventAPPreview>();
        CollectionAssert.AreEqual(new[] { "rape" }, preview.doerTags);
        CollectionAssert.AreEqual(new[] { "raped" }, preview.receiverTags);
        CollectionAssert.AreEqual(new[] { "forced" }, preview.comTags);
        Assert.AreEqual("none", preview.firstExpKojoID);
        Assert.IsTrue(preview.preventFirstExperience);

        // 1b. Expanded OnFirstExperience_* branches have real ZH text (zero placeholders)
        var feDoc = Read(Path.Combine("Personality", "personality_default", "Events", "nsfw_OnFirstExperience.json"));
        var feZh = (JObject)feDoc["Dictionary"]["Entries"]["zh-cn"];
        foreach (var cls in new[] { "V", "A", "W", "M", "C" })
        {
            foreach (var suffix in new[] { "hypnotised_1", "nonconsentToy_1", "raped_1" })
            {
                var key = $"OnFirstExperience_{cls}_{suffix}";
                var val = (string)feZh[key];
                Assert.IsFalse(string.IsNullOrWhiteSpace(val), key);
                Assert.IsFalse(val.Contains("unimplemented"), key);
            }
        }

        // 2. Experiences.json rules: hypnotised excluded from raped/molested; ApplyToDoer enabled on hypnosis
        var expRoot = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "..", "Data", "ExperienceDefs", "SexperienceDefs", "Experiences.json")));
        var expList = (JArray)expRoot["Experiences"]["list"];
        JObject FindExp(string id) => expList.OfType<JObject>().First(e => (string)e["ExperienceID"] == id);
        foreach (var id in new[] { "experience_sex_raped", "experience_sex_raped_climax", "experience_sex_molested", "experience_sex_molested_climax" })
            CollectionAssert.Contains(FindExp(id)["ExcludeOwnerTags"].ToObject<List<string>>(), "hypnotised", id);
        foreach (var id in new[] { "experience_sex_hypnosis", "experience_sex_hypnosis_climax" })
            Assert.IsTrue((bool)FindExp(id)["ApplyToDoer"], id);

        // 3. EvaluationPackage injected tags, corrupted tag, IsAlteredMindstate, solo AddCoercionExperienceTags
        var host = new GameObject("Injected tags fixture");
        host.SetActive(false);
        var priorSerializer = scr_System_Serializer.current;
        var priorControl = scr_System_CentralControl.current;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var priorCache = cache.GetValue(null);
        var doer = ScriptableObject.CreateInstance<Character_Trainable>();
        var receiver = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            scr_System_Serializer.current.MasterList = new MasterList();
            cache.SetValue(null, new[] { "success", "failure", "autosuccess", "autofailure", "forcedsuccess", "forcedfailure" }
                .ToDictionary(label => "ui_diceroll_" + label, label => label));
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(doer, 101);
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(receiver, 202);
            typeof(Character_Trainable).GetField("Portrait", InstanceFields).SetValue(doer, new PortraitManager(doer));
            doer.SetDuelPresentation(0, null);
            var com = new COM_Sex { comTags = { "sex" } };
            var ap = new ActionPackage_Sex();
            var apType = typeof(ActionPackage);
            apType.GetField("targetCOMCache", InstanceFields).SetValue(ap, com);
            apType.GetField("EventInjectedDoerTags", InstanceFields).SetValue(ap, new List<string> { "rape" });
            apType.GetField("EventInjectedReceiverTags", InstanceFields).SetValue(ap, new List<string> { "hypnotised" });
            apType.GetField("EventInjectedCOMTags", InstanceFields).SetValue(ap, new List<string> { "forced" });
            apType.GetField("CorruptedDuelActorRefs", InstanceFields).SetValue(ap, new HashSet<int> { 101 });
            var ep = new EvaluationPackage(doer, receiver, com, ap);
            var epType = typeof(EvaluationPackage);
            epType.GetMethod("ApplyPackageInjectedTags", InstanceFields).Invoke(ep, null);
            epType.GetMethod("InvalidateTagCache", InstanceFields).Invoke(ep, null);
            CollectionAssert.Contains(ep.DoerSelfTag, "rape");
            CollectionAssert.Contains(ep.DoerSelfTag, "corrupted");
            CollectionAssert.DoesNotContain(ep.ReceiverSelfTag, "corrupted");
            CollectionAssert.Contains(ep.ReceiverSelfTag, "hypnotised");
            CollectionAssert.Contains(ep.ExtraCOMTags, "forced");
            var isAltered = epType.GetMethod("IsAlteredMindstate", InstanceFields);
            Assert.IsTrue((bool)isAltered.Invoke(ep, new object[] { receiver, false }));
            Assert.IsFalse((bool)isAltered.Invoke(ep, new object[] { doer, true }));

            // Solo COM_MadMachine with injected "raped" gets experience_raped_nonpenile
            var soloAp = new ActionPackage_Sex();
            apType.GetField("targetCOMCache", InstanceFields).SetValue(soloAp, com);
            apType.GetField("EventInjectedDoerTags", InstanceFields).SetValue(soloAp, new List<string> { "raped" });
            var soloEp = new EvaluationPackage(doer, null, com, soloAp);
            epType.GetMethod("ApplyPackageInjectedTags", InstanceFields).Invoke(soloEp, null);
            epType.GetMethod("InvalidateTagCache", InstanceFields).Invoke(soloEp, null);
            epType.GetMethod("AddCoercionExperienceTags", InstanceFields).Invoke(soloEp, null);
            CollectionAssert.Contains(soloEp.DoerSelfTag, "experience_raped_nonpenile");

            // Non-masturbation solo COM_MadMachine emits receiver portrait role + portraitTags; masturbation keeps solo role
            var assaultCom = new COM_MadMachine { action = 4, comTags = { "sex", "penetration" }, portraitTags = { "portrait_lower" } };
            var assaultAp = new ActionPackage_Sex();
            apType.GetField("targetCOMCache", InstanceFields).SetValue(assaultAp, assaultCom);
            var assaultEp = new EvaluationPackage(doer, null, assaultCom, assaultAp);
            var assaultPortraitTags = UtilityEX.GetEPPortraitActionTags(assaultEp, doer);
            CollectionAssert.Contains(assaultPortraitTags, "receiver");
            CollectionAssert.Contains(assaultPortraitTags, "portrait_lower");

            var mastCom = new COM_MadMachine { action = 13, comTags = { "sex" }, portraitTags = { "portrait_lower" } };
            var mastAp = new ActionPackage_Sex();
            apType.GetField("targetCOMCache", InstanceFields).SetValue(mastAp, mastCom);
            var mastEp = new EvaluationPackage(doer, null, mastCom, mastAp);
            var mastPortraitTags = UtilityEX.GetEPPortraitActionTags(mastEp, doer);
            CollectionAssert.DoesNotContain(mastPortraitTags, "receiver");
            CollectionAssert.Contains(mastPortraitTags, "portrait_lower");

            // Every non-status COM in COM_EraDuel_nsfw.json and COM_MadMachine_nsfw.json declares portraitTags
            foreach (var file in new[] { "COM_EraDuel_nsfw.json", "COM_MadMachine_nsfw.json" })
            {
                var doc = Read(Path.Combine("COM_Defs", "COM_sex", file));
                foreach (JObject c in (JArray)doc["COMs"]["list"])
                {
                    var id = (string)c["ID"];
                    if (id == "com_sex_madmachine_12") continue; // status-only aphrodisiac
                    bool hasPortrait = ((c["portraitTags"] as JArray)?.Count ?? 0) > 0
                        || ((c["portraitTags_Receiver"] as JArray)?.Count ?? 0) > 0
                        || ((c["portraitTags_Doer"] as JArray)?.Count ?? 0) > 0;
                    Assert.IsTrue(hasPortrait, $"{file}:{id} missing portraitTags");
                }
            }

            Assert.AreEqual(APKojoMode.MilestonesOnly, JObject.Parse(@"{'apKojoMode':'MilestonesOnly'}").ToObject<global::Event.EventEntry.Options>().apKojoMode);
            var milestoneCollector = new MessageCollect(true);
            milestoneCollector.AddKojo(new KojoCollector { collect = new MessageCollect_KojoEntry { message = "routine" } });
            milestoneCollector.AddKojoAfter(new KojoCollector { collect = new MessageCollect_KojoEntry { message = "climax" } });
            const BindingFlags anyInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var mcType = typeof(MessageCollect);
            var filterKojo = mcType.GetMethod("FilterAPKojo", anyInst);
            var kojoField = mcType.GetField("messages_kojo", anyInst);
            var kojoAfterField = mcType.GetField("messages_kojo_after", anyInst);
            filterKojo.Invoke(milestoneCollector, new object[] { false });
            Assert.AreEqual(0, ((System.Collections.ICollection)kojoField.GetValue(milestoneCollector)).Count);
            Assert.AreEqual(1, ((System.Collections.ICollection)kojoAfterField.GetValue(milestoneCollector)).Count);
            filterKojo.Invoke(milestoneCollector, new object[] { true });
            Assert.AreEqual(0, ((System.Collections.ICollection)kojoAfterField.GetValue(milestoneCollector)).Count);
        }
        finally
        {
            cache.SetValue(null, priorCache);
            scr_System_Serializer.current = priorSerializer;
            scr_System_CentralControl.current = priorControl;
            UnityEngine.Object.DestroyImmediate(doer);
            UnityEngine.Object.DestroyImmediate(receiver);
            UnityEngine.Object.DestroyImmediate(host);
        }

        // 4. OcgLibrary.IsCorruptedVariant
        OcgLibrary.AddCatalogCards(new[]
        {
            new OcgCatalogCard { id = 9999001, characterBaseId = "test_corrupt_char", tags = new List<string> { "Monster" } },
            new OcgCatalogCard { id = 9999002, characterBaseId = "test_corrupt_char", tags = new List<string> { "E.R.A" } },
            new OcgCatalogCard { id = 9999003, characterBaseId = "test_solo_era_char", tags = new List<string> { "E.R.A" } }
        });
        Assert.IsFalse(OcgLibrary.IsCorruptedVariant(9999001));
        Assert.IsTrue(OcgLibrary.IsCorruptedVariant(9999002));
        Assert.IsFalse(OcgLibrary.IsCorruptedVariant(9999003));
    }

    static void CheckAPBlock(APKojoMode mode, bool pass, string expected, int speaker)
    {
        var ev = new EventInstance(null, "", "", immediateInit: false)
            { silent = true, SilentSink = new ExpeditionSilentRunner.Sink() };
        var option = new global::Event.EventEntry.Options { apLogOncePerBlock = true, apKojoMode = mode };
        var type = typeof(EventInstance);
        var begin = type.GetMethod("BeginAPReport", InstanceFields);
        var active = type.GetField("apReport", InstanceFields);
        KojoCollector Line(string text) => new KojoCollector { collect = new MessageCollect_KojoEntry { message = text } };
        var lines = new[] { Line("dialogue 0"), Line("dialogue 1"), Line("dialogue 2") };
        object report = null;
        for (int i = 0; i < 3; i++)
        {
            begin.Invoke(ev, new object[] { option, 3 });
            if (i == 0) report = active.GetValue(ev);
            Assert.AreSame(report, active.GetValue(ev));
            var ap = new ActionPackage_Sex { requestAccepted = true, executeSuccessful = true };
            var ep = new EvaluationPackage();
            bool noDC = i == 1 && expected.Length == 0;
            typeof(EvaluationPackage).GetField("response", InstanceFields).SetValue(ep,
                noDC ? Memory_Response.Accept : i == 2 ? Memory_Response.CriticalFailure :
                    pass ? Memory_Response.Success : Memory_Response.Failure);
            ap.ListEP.Add(ep);
            typeof(ActionPackage).GetField("checkResults_result", InstanceFields).SetValue(ap,
                noDC ? "" : i == 2 ? "last failure" : i == 1 ? "pass" : "earlier");
            ((List<KojoCollector>)typeof(ActionPackage).GetField("ResultKojo", InstanceFields).GetValue(ap)).Add(lines[i]);
            typeof(ActionPackage).GetField("SourceEvent", InstanceFields).SetValue(ap, ev);
            typeof(ActionPackage).GetField("ResolveInEvent", InstanceFields).SetValue(ap, i == 0);
            typeof(ActionPackage).GetMethod("CollectAfterKojo", InstanceFields)
                .Invoke(ap, new object[] { ev.message, Line("after " + i) });
            report.GetType().GetMethod("Record", InstanceFields).Invoke(report, new object[] { ap, new List<int>() });
            ev.message.exp.AddExperience(0, "experience_sex_C_climax", 1);
            type.GetMethod("FlushAPSegment", InstanceFields).Invoke(ev, null);
            Assert.AreEqual(0, ev.message.MessageCount);
        }
        var batch = (ExperienceLog)type.GetField("APExperienceBatch", InstanceFields).GetValue(ev);
        var counts = (SortedDictionary<int, Dictionary<string, float>>)typeof(ExperienceLog)
            .GetField("ExpLog", InstanceFields).GetValue(batch);
        Assert.AreEqual(3f, counts[0]["experience_sex_C_climax"]);
        Assert.IsEmpty(ev.SilentSink.Tooltips);
        if (pass) type.GetMethod("FinishAPReport", InstanceFields).Invoke(ev, new object[] { true });
        else type.GetMethod("InterruptAPReport", InstanceFields).Invoke(ev, null);
        var shown = new List<string>();
        if (speaker >= 0) shown.Add("dialogue " + speaker);
        if (expected.Length > 0) shown.Add(expected);
        if (speaker >= 0) shown.Add("after " + speaker);
        CollectionAssert.AreEqual(shown, ev.SilentSink.Tooltips);
        Assert.IsNull(active.GetValue(ev));
        Assert.IsNull(ev.message.exp.numericSink);
        typeof(ExpeditionSilentRunner.Sink).GetMethod("FlushExperience", InstanceFields).Invoke(ev.SilentSink, null);
        Assert.AreEqual(1, ev.SilentSink.Tooltips.Count(line => line.Contains("+3")));
        begin.Invoke(ev, new object[] { option, 2 });
        Assert.AreNotSame(report, active.GetValue(ev));
        type.GetMethod("InterruptAPReport", InstanceFields).Invoke(ev, null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void APDialogueFilterPreservesMilestoneNotifications(bool suppress)
    {
        var log = new MessageCollect(true);
        log.AddKojo(new KojoCollector());
        log.AddKojoAfter(new KojoCollector());
        log.AddMessage_After(new KojoCollector(), null);
        log.AddMessage_After(new DescriptionCollector("notification"), null);
        log.exp.AddMessage(0, "first");
        log.exp.AppendClimaxMSG(0, "climax");
        typeof(MessageCollect).GetMethod("FilterAPKojo", InstanceFields).Invoke(log, new object[] { suppress });
        Assert.AreEqual(suppress ? 0 : 1, log.messages_kojo_after.Count);
        var after = (List<I_Records>)typeof(MessageCollect).GetField("messages_after", InstanceFields).GetValue(log);
        Assert.AreEqual(suppress ? 0 : 1, after.OfType<KojoCollector>().Count());
        Assert.AreEqual("notification", after.OfType<DescriptionCollector>().Single().message);
        Assert.AreEqual("climax", log.exp.PrintContent_Climax());
        StringAssert.Contains("first", log.exp.PrintContent_Messages());
    }

    [Test]
    public void MindControlReactionsUseThePrimaryActorsResult()
    {
        var byKey = LoadEventsByTriggerKey();
        foreach (int id in new[] { 79840, 79841, 79842, 79843, 79844, 79845, 79846, 79847, 79848, 79853, 79854, 79855, 79857 })
        {
            var entries = byKey[id + ":control"].Single()["events"].ToDictionary(t => (string)t["label"]);
            Assert.AreEqual("reaction", (string)entries["resolved"]["nextEntryLabel"]);
            Assert.AreEqual("mcRank", (string)entries["reaction"]["options"][0]["self_chara_conditions"][0]["parameters"][1]);
            if (id is >= 79843 and <= 79847)
            {
                foreach (var rank in new[] { "low", "three", "four", "five" })
                {
                    var route = entries[rank + "Result"]["options"];
                    CollectionAssert.AreEqual(new[] { "appendStringEquals", id == 79847 ? "doer_climaxed" : "receiver_climaxed", "true" },
                        route[0]["self_chara_conditions"][0]["parameters"].Values<string>());
                    Assert.AreEqual(rank + "Yes", (string)route[0]["Results"][0]["arguments"][1]);
                    Assert.AreEqual(rank == "five" ? "fiveNo" : "completed", (string)route[1]["Results"][0]["arguments"][1]);
                }
            }
        }
    }

    [TestCase(59530, 500, false, false, 250, 3)]
    [TestCase(59535, 500, true, false, 125, 2)]
    [TestCase(59530, 12000, true, false, 2500, 5)]
    [TestCase(59535, 12000, false, false, 5000, 5)]
    [TestCase(59532, 14999, false, false, 7499, 5)]
    [TestCase(59532, 15000, false, false, 5000, 5)]
    [TestCase(59532, 500, true, true, 500, 5)]
    [TestCase(59532, 15000, false, true, 15000, 5)]
    [TestCase(79530, 500, false, false, 250, 3)]
    [TestCase(59530, 3, true, false, 0, 0)]
    public void ShadowDamageBudget(int card, int damage, bool male, bool master, int expected, int segments)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var method = typeof(EraDuelEvents).GetMethod("ShadowIntensity", flags);
        var intensity = (int)method.Invoke(null, new object[] { card, damage, male, master, null, null });
        Assert.AreEqual(expected, intensity);
        var data = new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { damage.ToString() } };
        typeof(EraDuelEvents).GetMethod("SetActionRange", flags).Invoke(null, new object[] { data, "damageSegments", intensity });
        Assert.AreEqual(damage.ToString(), data["duelCounters"].Single());
        Assert.AreEqual(segments.ToString(), data["damageSegments"][0]);
        Assert.AreEqual((segments * 3).ToString(), data["damageSegmentsRepeat"].Single());
    }

    [Test]
    public void PulsateCaptiveIdentityAndCounterAreIndependent()
    {
        var opponent = ScriptableObject.CreateInstance<Character_Trainable>();
        var copy = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var values = new Dictionary<string, List<string>>();
            EraDuelEvents.PulsateCaptive(values, 0, copy, opponent);
            Assert.IsEmpty(values, "Unframed Meshachrer with no counter gain leaves values empty.");
            EraDuelEvents.PulsateCaptive(values, 2, copy, opponent);
            CollectionAssert.AreEquivalent(new[] { "pulsateGain" }, values.Keys, "Framed Meshachrer gain sets pulsateGain.");
            values.Clear();
            EraDuelEvents.PulsateCaptive(values, 3, copy, opponent);
            CollectionAssert.AreEquivalent(new[] { "pulsateCaptive", "pulsateGain" }, values.Keys);
            values.Clear();
            typeof(Character_Trainable).GetField("DuelIdentity", InstanceFields).SetValue(copy, opponent);
            EraDuelEvents.PulsateCaptive(values, 1, copy, opponent);
            CollectionAssert.AreEquivalent(new[] { "pulsateCaptive", "pulsateMirror" }, values.Keys);
            values.Clear();
            EraDuelEvents.PulsateCaptive(values, 3, copy, opponent);
            CollectionAssert.AreEquivalent(new[] { "pulsateCaptive", "pulsateMirror", "pulsateGain" }, values.Keys);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(copy);
            UnityEngine.Object.DestroyImmediate(opponent);
        }
    }

    [Test]
    public void PulsateRopeAndMirrorFollowSourceOrder()
    {
        var nodes = LoadEventsByTriggerKey()["79530:reaction"].Single()["events"].ToDictionary(n => (string)n["label"]);
        void Branch(string label, string key, string yes, string no)
        {
            var options = nodes[label]["options"];
            CollectionAssert.AreEqual(new[] { "appendStringEquals", key, "1" },
                options[0]["self_chara_conditions"][0]["parameters"].Values<string>().ToArray());
            Assert.AreEqual(yes, (string)options[0]["Results"][0]["arguments"][1]);
            Assert.AreEqual(no, (string)options[1]["Results"][0]["arguments"][1]);
        }
        void ActionAt(string label, string command, int segments, string next)
        {
            var options = nodes[label]["options"];
            var ap = options[0]["apPreviews"].Single();
            Assert.IsTrue((bool)options[0]["apSilent"], label);
            Assert.AreEqual("com_sex_eraduel_" + command, (string)ap["com"]);
            Assert.AreEqual("receiver", (string)ap["doer"]);
            Assert.AreEqual("none", (string)ap["receiver"]);
            Assert.AreEqual(segments, options[0]["apSegmentLines"].Count());
            Assert.AreEqual(segments * 3, (int)ap["repeat"]);
            Assert.AreEqual(next, (string)options[0]["apSuccessLabel"]);
            Assert.AreEqual(next, (string)options[0]["apFailureLabel"]);
            Assert.AreEqual(next, (string)options[1]["Results"][0]["arguments"][1]);
        }
        void AssertFlushes(string label, string apLabel) =>
            Assert.IsTrue(nodes[label]["Results"].Any(r =>
                (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == apLabel), label);
        Branch("start", "pulsateCaptive", "rope", "resolve");
        ActionAt("rope", "rope_bind", 1, "captive_start");
        Assert.AreEqual("rope", (string)nodes["captive_start"]["UISpec"]["portraitFromAP"]);
        AssertFlushes("captive_start", "rope");
        Assert.AreEqual("mirror", (string)nodes["captive_start"]["nextEntryLabel"]);
        Branch("mirror", "pulsateMirror", "display", "counter");
        ActionAt("display", "restraint_expose", 5, "L689");
        Assert.AreEqual("display", (string)nodes["L689"]["UISpec"]["portraitFromAP"]);
        Assert.AreEqual("L690", (string)nodes["L689"]["nextEntryLabel"]);
        Assert.AreEqual("display", (string)nodes["L690"]["UISpec"]["portraitFromAP"]);
        AssertFlushes("L690", "display");
        Assert.AreEqual("counter", (string)nodes["L690"]["nextEntryLabel"]);
        Branch("counter", "pulsateGain", "L703", "completed");
        Assert.AreEqual("L704", (string)nodes["L703"]["nextEntryLabel"]);
        ActionAt("resolve", "restraint_expose", 5, "meshachrer_start");
        Assert.AreEqual("meshachrerSegments", (string)nodes["resolve"]["options"][0]["apSegmentCountKey"]);
        Assert.AreEqual("resolve", (string)nodes["meshachrer_start"]["UISpec"]["portraitFromAP"]);
        Assert.AreEqual("meshachrer_open", (string)nodes["meshachrer_start"]["nextEntryLabel"]);
        Assert.AreEqual(4, nodes["meshachrer_open"]["options"].Count());
        Assert.AreEqual(13, nodes["meshachrer_after"]["options"].Count());
        foreach (var opt in nodes["meshachrer_after"]["options"])
            AssertFlushes((string)opt["Results"][0]["arguments"][1], "resolve");
        Branch("meshachrer_counter", "pulsateGain", "m_gain_L664", "completed");
        Assert.AreEqual("m_gain_L665", (string)nodes["m_gain_L664"]["nextEntryLabel"]);
        var rope = Read("COM_Defs/COM_sex/COM_EraDuel_nsfw.json")["COMs"]["list"]
            .Single(c => (string)c["ID"] == "com_sex_eraduel_rope_bind");
        Assert.AreEqual("BC", (string)rope["channels"]);
        Assert.AreEqual(4, (int)rope["strength"]);
        Assert.AreEqual(5, (int)rope["pain"]);
        CollectionAssert.DoesNotContain(rope["comTags"].Values<string>().ToArray(), "naked");
    }

    [Test]
    public void PulsateMinimumRequiresTheSameRepresentedDuelist()
    {
        var method = typeof(EraDuelEvents).GetMethod("ShadowIntensity", BindingFlags.NonPublic | BindingFlags.Static);
        var duelist = ScriptableObject.CreateInstance<Character_Trainable>();
        var attacker = ScriptableObject.CreateInstance<Character_Trainable>();
        int Intensity(int damage, bool male = false) =>
            (int)method.Invoke(null, new object[] { 79530, damage, male, false, attacker, duelist });
        try
        {
            Assert.AreEqual(250, Intensity(500));
            typeof(Character_Trainable).GetField("DuelIdentity", InstanceFields).SetValue(attacker, duelist);
            Assert.AreEqual(0, Intensity(0));
            Assert.AreEqual(2000, Intensity(500));
            Assert.AreEqual(1000, Intensity(500, true));
            Assert.AreEqual(2500, Intensity(5000));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(attacker);
            UnityEngine.Object.DestroyImmediate(duelist);
        }
    }

    [Test]
    public void ShadowDamageUsesSeparateTurnAndDuelFlags()
    {
        var history = new EraDuelEvents.ShadowHistory();
        var values = new Dictionary<string, List<string>>();
        string Scene(int card, int damage, int turn = 1, int owner = 0)
        {
            string key = card == 59530 ? "doll" : card == 59535 ? "flame" : "torment";
            return history.Prepare(card, key, owner, damage, turn, values) ? values["shadowScene"][0] : null;
        }
        Assert.IsNull(Scene(59530, 0));
        Assert.IsNull(Scene(59535, 8000, owner: 1));
        Assert.AreEqual("low", Scene(59530, 499));
        Assert.AreEqual("medium", Scene(59530, 500));
        Assert.AreEqual("high", Scene(59530, 2000));
        Assert.AreEqual("silent", Scene(59530, 7999));
        Assert.AreEqual("high", Scene(59535, 7999));
        Assert.AreEqual("extreme", Scene(59535, 8000));
        Assert.AreEqual("extreme", Scene(59530, 8000));
        Assert.AreEqual("master", Scene(59532, 6000, owner: 1));
        Assert.AreEqual("low", Scene(59532, 1999));
        Assert.AreEqual("medium", Scene(59532, 2000));
        Assert.AreEqual("high", Scene(59532, 6000));
        Assert.AreEqual("silent", Scene(59532, 14999));
        Assert.AreEqual("high", Scene(59532, 15000));
        Assert.AreEqual("high", Scene(59530, 2000, 2));
        Assert.AreEqual("silent", Scene(59530, 8000, 2));
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void PrimeraMilkPreservesBothWaitsAndEveryReachableDraw(string language)
    {
        var route = LoadEventsByTriggerKey()["59791:milk"].Single();
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraIndecenturion_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("PrimeraMilk", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var prior = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Primera");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            var seen = new HashSet<string>();
            for (int start = 0; start < 6; start++)
            for (int voice = 0; voice < 9; voice++)
            for (int end = 0; end < 4; end++)
            {
                var rolls = new Queue<(int size, int value)>();
                rolls.Enqueue((3, start < 4 ? 0 : start - 3));
                if (start < 4) rolls.Enqueue((4, start));
                rolls.Enqueue((9, voice));
                rolls.Enqueue((4, end));
                int Roll(int size)
                {
                    var draw = rolls.Dequeue();
                    Assert.AreEqual(draw.size, size);
                    return draw.value;
                }
                var ev = new EventInstance(null, "", "", immediateInit: false);
                select.Invoke(null, new object[] { "Alice", "Bob", end == 0 ? "" : "Chris", ev.AppendStrings,
                    (Func<int, int>)Roll, (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key)) });
                Assert.IsEmpty(rolls);
                var node = nodes["open"];
                string Print()
                {
                    string line = (string)node["line"];
                    Assert.AreEqual("doer", (string)node["UISpec"]["portraitRefKey"]);
                    Assert.AreEqual("start", (string)node["UISpec"]["portraitFromAP"]);
                    string actual = EventLineSnapshot.Take(ev, line, "", "doer").content;
                    Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, line));
                    StringAssert.DoesNotMatch(@"[${}|ぁ-ヿ]", actual);
                    node = nodes[(string)node["nextEntryLabel"]];
                    return actual;
                }
                string opening = Print();
                StringAssert.Contains("Alice", opening);
                StringAssert.Contains("Bob", opening);
                string master = end == 0 ? loc["ed_59791_milk_master"] : "Chris";
                if (start != 5) StringAssert.Contains(master, opening);
                string speech = Print();
                Assert.AreEqual((loc["ed_59791_milk_voice" + voice] + "\n" + loc["ed_59791_milk_end" + end])
                    .Replace("$master.firstname$", master), speech);
                Assert.IsTrue(seen.Add(opening + speech));
                Assert.AreSame(nodes["completed"], node);
            }
            var action = nodes["start"]["options"][0];
            var ap = action["apPreviews"].Single();
            Assert.IsTrue((bool)action["apSilent"]);
            Assert.AreEqual("com_sex_P_cowgirl", (string)ap["com"]);
            Assert.AreEqual(12, (int)ap["repeat"]);
            Assert.AreEqual("doer", (string)ap["doer"]);
            Assert.AreEqual("receiver", (string)ap["receiver"]);
            Assert.AreEqual("open", (string)action["apSuccessLabel"]);
            Assert.AreEqual("open", (string)action["apFailureLabel"]);
            Assert.IsTrue(nodes["completed"]["Results"].Any(r =>
                (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "start"));
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, prior);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void TrudeaEndPhaseFiltersBothPoolsBeforeNarration()
    {
        var choose = typeof(EraDuelEvents).GetMethod("IndecenturionBranch", BindingFlags.NonPublic | BindingFlags.Static);
        var scopes = new Dictionary<string, List<Character_Trainable>>();
        var values = new Dictionary<string, List<string>> { ["duelTargetCardId"] = new List<string> { "59791" } };
        var actors = new List<Character_Trainable>();
        Character_Trainable Add(string key, params string[] tags)
        {
            var actor = ScriptableObject.CreateInstance<Character_Trainable>();
            actors.Add(actor);
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(actor, actors.Count);
            actor.Body = new Character_Body();
            typeof(Character_Body).GetField("_bodyTagCache", InstanceFields)
                .SetValue(actor.Body, new[] { "arm", "vagina", "mouth", "penis" }.ToDictionary(t => t, t => tags.Contains(t)));
            scopes[key] = new List<Character_Trainable> { actor };
            return actor;
        }
        void Pool(params string[] expected)
        {
            for (int i = 0; i < expected.Length; i++)
            {
                int Roll(int size) { Assert.AreEqual(expected.Length, size); return i; }
                Assert.IsTrue((bool)choose.Invoke(null, new object[] { "endPhase", scopes, values, null, (Func<int,int>)Roll }));
                Assert.AreEqual(expected[i], values["indecenturionBranch"].Single());
            }
        }
        try
        {
            var source = Add("duelSource", "arm", "mouth", "vagina");
            Add("duelOwner", "penis", "mouth");
            Pool("masturbate", "kiss", "handjob", "oral");
            var primera = Add("duelTargets", "arm", "vagina");
            Pool("pairHand", "pairOral", "pairMutual");
            values["duelTargetCardId"][0] = "59792";
            Pool("masturbate", "kiss", "handjob", "oral");
            values["duelCardId"] = new List<string> { "59795" };
            values["duelTargetCardId"][0] = "59794";
            Pool("pairHand", "pairOral", "pairMutual");
            values["duelTargetCardId"][0] = "59791";
            Pool("masturbate", "kiss", "handjob", "oral");
            values["duelCardId"][0] = "59792";
            scopes["duelTargets"][0] = source;
            Pool("masturbate", "kiss", "handjob", "oral");
            scopes["duelTargets"][0] = primera;
            scopes.Remove("duelOwner");
            Pool("pairMutual");
            primera.isTemporaryActor = true;
            Pool("masturbate");
            Add("duelTargets", "vagina");
            Pool("masturbate");
            Add("duelSource", "mouth");
            Add("duelOwner", "mouth", "penis");
            Pool("kiss", "oral");
        }
        finally { foreach (var a in actors) UnityEngine.Object.DestroyImmediate(a); }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void IndecenturionNarrationPreservesDrawsWaitsAndRecipients(string language)
    {
        var path = Path.Combine(EraDuelEventsDir(), "EraIndecenturion_Events");
        var defs = JObject.Parse(File.ReadAllText(path + ".json"))["Events"]["list"];
        var loc = JObject.Parse(File.ReadAllText(path + "_loc.json"))["Dictionary"]["Entries"][language];
        Dictionary<string, JToken> Nodes(string id) => defs.Single(e => (string)e["ID"] == "EraDuel_" + id)
            ["events"].ToDictionary(n => (string)n["label"]);
        var nodes = Nodes("59792_summon");
        string Line(string label, string expected, string portrait, string next)
        {
            var n = nodes[label];
            Assert.AreEqual(expected, (string)n["line"]);
            Assert.AreEqual(portrait, (string)n["UISpec"]["portraitRefKey"]);
            Assert.AreEqual(next, (string)n["nextEntryLabel"]);
            Assert.IsNotEmpty((string)loc[expected]);
            return (string)loc[expected];
        }
        void Draws(string text, params int[] sizes)
        {
            var seen = new HashSet<string>();
            int count = sizes.Aggregate(1, (a, b) => a * b);
            for (int i = 0; i < count; i++)
            {
                int step = 0, draw = i;
                string result = LocalizeDictionary.ExpandChoices(text, size => {
                    Assert.AreEqual(sizes[step++], size);
                    int pick = draw % size;
                    draw /= size;
                    return pick;
                });
                Assert.AreEqual(sizes.Length, step);
                Assert.IsTrue(seen.Add(result), result);
                StringAssert.DoesNotMatch(@"[{}|ぁ-ヿ]", result);
            }
        }
        void Pulse(string label, int segments, string next)
        {
            var options = nodes[label]["options"];
            var ap = options[0]["apPreviews"].Single();
            Assert.IsTrue((bool)options[0]["apSilent"], label);
            Assert.AreEqual("com_sex_eraduel_lust_mark_pulse", (string)ap["com"]);
            Assert.AreEqual("receiver", (string)ap["doer"]);
            Assert.AreEqual("none", (string)ap["receiver"]);
            Assert.AreEqual(segments * 3, (int)ap["repeat"]);
            Assert.AreEqual(segments, options[0]["apSegmentLines"].Count());
            Assert.AreEqual(next, (string)options[0]["apSuccessLabel"]);
            Assert.AreEqual(next, (string)options[0]["apFailureLabel"]);
            Assert.AreEqual(next, (string)options[1]["Results"][0]["arguments"][1]);
        }
        foreach (int card in new[] { 59790, 59793 })
        {
            nodes = Nodes($"{card}_revive");
            Pulse("start", 2, "desc");
            Draws(Line("desc", $"ed_{card}_revive_0", "receiver", "completed"), 5, 7);
            Assert.AreEqual("start", (string)nodes["desc"]["UISpec"]["portraitFromAP"]);
            Assert.IsTrue(nodes["completed"]["Results"].Any(r =>
                (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "start"));
        }
        nodes = Nodes("59790_summon");
        Line("start", "ed_59790_summon_open0", "receiver", "open1");
        Line("open1", "ed_59790_summon_open1", "receiver", "pulse1");
        for (int i = 1; i <= 3; i++)
        {
            Pulse("pulse" + i, 2, "round" + i);
            Draws(Line("round" + i, "ed_59790_summon_round", "receiver", i == 3 ? "completed" : "pulse" + (i + 1)), 9, 7);
            Assert.AreEqual("pulse" + i, (string)nodes["round" + i]["UISpec"]["portraitFromAP"]);
            Assert.IsTrue(nodes["round" + i]["Results"].Any(r =>
                (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "pulse" + i));
        }
        nodes = Nodes("59795_summon");
        Line("start", "ed_59795_summon_open", "receiver", "crest");
        Line("crest", "ed_59795_summon_crest", "receiver", "pulse1");
        for (int i = 1; i <= 3; i++)
        {
            string nextPulse = i == 3 ? "completed" : "pulse" + (i + 1);
            Pulse("pulse" + i, 2, "round" + i);
            Draws(Line("round" + i, "ed_59795_summon_pulse", "receiver", "roll" + i), 10);
            Assert.AreEqual("pulse" + i, (string)nodes["round" + i]["UISpec"]["portraitFromAP"]);
            var options = nodes["roll" + i]["options"];
            Assert.AreEqual(10, options.Count());
            for (int n = 0; n < 10; n++)
            {
                string suffix = $"{i}v{n}";
                if (n < 9) CollectionAssert.AreEqual(new[] { "appendStringEquals", "chimereaVoice" + i, n.ToString() },
                    options[n]["self_chara_conditions"][0]["parameters"].Values<string>());
                Assert.AreEqual("voice" + suffix, (string)options[n]["Results"][0]["arguments"][1]);
                bool extra = n is 0 or 2 or 5 or 9;
                Line("voice" + suffix, "ed_59795_summon_voice" + n, "receiver", extra ? "tail" + suffix : nextPulse);
                if (extra) Line("tail" + suffix, "ed_59795_summon_tail" + n, "receiver", nextPulse);
                string endLabel = (extra ? "tail" : "voice") + suffix;
                Assert.IsTrue(nodes[endLabel]["Results"].Any(r =>
                    (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "pulse" + i));
            }
        }
        nodes = Nodes("59794_replace");
        Draws(Line("start", "ed_59794_replace_open", "receiver", "check"), 3);
        var check = nodes["check"]["options"];
        CollectionAssert.AreEqual(new[] { "appendStringEquals", "duelCounters", "0" },
            check[0]["self_chara_conditions"][0]["parameters"].Values<string>());
        Assert.AreEqual("completed", (string)check[0]["Results"][0]["arguments"][1]);
        Assert.AreEqual("pulse", (string)check[1]["Results"][0]["arguments"][1]);
        Pulse("pulse", 4, "voice");
        Draws(Line("voice", "ed_59794_replace_voice", "receiver", "check"), 9);
        Assert.AreEqual("pulse", (string)nodes["voice"]["UISpec"]["portraitFromAP"]);
        var decrement = nodes["voice"]["Results"].Single(r => (string)r["Type"] == "ModAppendNumber");
        CollectionAssert.AreEqual(new[] { "duelCounters", "-1" }, decrement["arguments"].Values<string>());
        Assert.IsTrue(nodes["voice"]["Results"].Any(r =>
            (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "pulse"));
        nodes = Nodes("59792_summon");
        Line("start", "ed_59792_summon_0", "receiver", "resolve");
        var summonResolve = nodes["resolve"]["options"][0];
        Assert.IsTrue((bool)summonResolve["apSilent"]);
        Assert.AreEqual(6, (int)summonResolve["apPreviews"][0]["repeat"]);
        Assert.AreEqual("offer1", (string)summonResolve["apSuccessLabel"]);
        Line("offer1", "ed_59792_summon_1", "receiver", "offer2");
        Line("offer2", "ed_59792_summon_2", "receiver", "completed");
        Assert.AreEqual("resolve", (string)nodes["offer1"]["UISpec"]["portraitFromAP"]);
        Assert.AreEqual("resolve", (string)nodes["offer2"]["UISpec"]["portraitFromAP"]);
        foreach (var (card, lead, partner, firstSuffix, replySuffix) in new[] {
            (59792, "trudea", "primera", "P", "T"), (59795, "chimerea", "atrii", "A", "C") })
        {
            nodes = Nodes($"{card}_ignite");
            Line("start", $"ed_{card}_ignite_0", "receiver", "resolve");
            var ignite = nodes["resolve"]["options"][0];
            CollectionAssert.AreEqual(new[] { "", $"ed_{card}_ignite_voice", $"ed_{card}_ignite_wish" }, ignite["apSegmentLines"].Values<string>());
            Assert.AreEqual(9, (int)ignite["apPreviews"][0]["repeat"]);
            Assert.AreEqual("birth", (string)ignite["apSuccessLabel"]);
            Assert.AreEqual("completed", (string)ignite["apFailureLabel"]);
            Line("birth", $"ed_{card}_ignite_birth", "receiver", "completed");
            Draws((string)loc[$"ed_{card}_ignite_voice"], 5);
            if (card == 59792) StringAssert.Contains(language == "zh-cn" ? "普莉梅拉" : "Primera", (string)loc["ed_59792_ignite_voice"]);
            else StringAssert.Contains(language == "zh-cn" ? "特露迪娅" : "Trudea", (string)loc["ed_59795_ignite_birth"]);
            nodes = Nodes($"{card}_endPhase");
            string Jump(string label, string branch) => (string)nodes[label]["options"].First(o =>
                o["self_chara_conditions"] == null || (string)o["self_chara_conditions"][0]["parameters"][2] == branch)
                ["Results"][0]["arguments"][1];
            foreach (var (branch, ap, desc) in new[] {
                ("pairHand","handjob_ap","handjob_desc"),
                ("pairOral","oral_ap","oral_desc"),
                ("pairMutual","mast_ap","mast_desc") })
            {
                Assert.AreEqual(branch, Jump("start", branch));
                string key = $"ed_{card}_ep_" + branch;
                Line(branch, key + "0", lead, partner + "_ap");
                Assert.AreEqual(branch + firstSuffix, Jump("p_desc", branch));
                Draws(Line(branch + firstSuffix, key + "1", partner, ap), 5);
                Assert.AreEqual(partner + "_ap", (string)nodes[branch + firstSuffix]["UISpec"]["portraitFromAP"]);
                Assert.AreEqual(branch + replySuffix, Jump(desc, branch));
                Draws(Line(branch + replySuffix, key + "2", lead, "completed"), 5);
                Assert.AreEqual(ap, (string)nodes[branch + replySuffix]["UISpec"]["portraitFromAP"]);
            }
            var first = nodes[partner + "_ap"]["options"][0];
            Assert.IsTrue((bool)first["apSilent"]);
            Assert.AreEqual(partner, (string)first["apPreviews"][0]["doer"]);
            Assert.AreEqual("none", (string)first["apPreviews"][0]["receiver"]);
            Assert.AreEqual(9, (int)first["apPreviews"][0]["repeat"]);
            Assert.AreEqual("p_desc", (string)first["apSuccessLabel"]);
            Assert.AreEqual("completed", (string)first["apFailureLabel"]);
            foreach (string branch in new[] { "kiss", "handjob", "oral", "masturbate" })
            {
                string key = $"ed_{card}_ep_" + branch[0];
                string ap = branch == "masturbate" ? "mast_ap" : branch + "_ap";
                Assert.AreEqual(ap, Jump("start", branch));
                var apOpt = nodes[ap]["options"][0];
                Assert.IsTrue((bool)apOpt["apSilent"]);
                string afterAp = (string)apOpt["apSuccessLabel"];
                Assert.AreEqual(branch, branch == "kiss" ? afterAp : Jump(afterAp, branch));
                Line(branch, key + "0", lead, branch + "_voice");
                Draws(Line(branch + "_voice", key + "1", lead, "completed"), 5);
                Assert.AreEqual(ap, (string)nodes[branch]["UISpec"]["portraitFromAP"]);
                Assert.AreEqual(ap, (string)nodes[branch + "_voice"]["UISpec"]["portraitFromAP"]);
                var preview = apOpt["apPreviews"][0];
                Assert.AreEqual(lead, (string)preview["doer"]);
                Assert.AreEqual(branch == "masturbate" ? "none" : "master", (string)preview["receiver"]);
                Assert.AreEqual(9, (int)preview["repeat"]);
            }
        }
        foreach (int knight in new[] { 59791, 59794 })
        {
            nodes = Nodes($"{knight}_endPhase");
            var startOpts = nodes["start"]["options"];
            Assert.AreEqual(2, startOpts.Count());
            CollectionAssert.AreEqual(new[] { "appendStringEquals", "knightEnding", "2" },
                startOpts[0]["self_chara_conditions"].Single()["parameters"].Values<string>());
            Assert.AreEqual("expose", (string)startOpts[0]["Results"].Single()["arguments"][1]);
            Assert.AreEqual("masturbate", (string)startOpts[1]["Results"].Single()["arguments"][1]);
            int[][] sizes = { new[] { 3 }, new[] { 3 }, new[] { 4, 3 }, new[] { 4, 4 } };
            for (int i = 0; i < 4; ++i)
            {
                string action = i == 2 ? "expose" : "masturbate";
                var option = nodes[action]["options"][0];
                var preview = option["apPreviews"].Single();
                Assert.IsTrue((bool)option["apSilent"]);
                Assert.AreEqual("receiver", (string)preview["doer"]);
                Assert.AreEqual("none", (string)preview["receiver"]);
                Assert.AreEqual("com_sex_eraduel_" + action, (string)preview["com"]);
                Assert.AreEqual(3, option["apSegmentLines"].Count());
                Assert.AreEqual(9, (int)preview["repeat"]);
                string expectedNext = i == 2 ? "ending2" : "desc_mast";
                Assert.AreEqual(expectedNext, (string)option["apFailureLabel"]);
                Assert.AreEqual(expectedNext, (string)option["apSuccessLabel"]);
                Draws(Line("ending" + i, "ed_beast_knight_end" + i, "receiver", "completed"), sizes[i]);
                Assert.AreEqual(action, (string)nodes["ending" + i]["UISpec"]["portraitFromAP"]);
            }
            var descMast = nodes["desc_mast"]["options"];
            Assert.AreEqual(3, descMast.Count());
            Assert.AreEqual("ending0", (string)descMast[0]["Results"].Single()["arguments"][1]);
            Assert.AreEqual("ending1", (string)descMast[1]["Results"].Single()["arguments"][1]);
            Assert.AreEqual("ending3", (string)descMast[2]["Results"].Single()["arguments"][1]);
        }
        nodes = Nodes("59794_frenzy");
        var frenzyOpt = nodes["start"]["options"][0];
        Assert.IsTrue((bool)frenzyOpt["apSilent"]);
        Assert.AreEqual(9, (int)frenzyOpt["apPreviews"][0]["repeat"]);
        Assert.AreEqual("desc", (string)frenzyOpt["apSuccessLabel"]);
        Draws(Line("desc", "ed_59794_frenzy_0", "receiver", "completed"), 3, 3);
        Assert.AreEqual("start", (string)nodes["desc"]["UISpec"]["portraitFromAP"]);
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void IndecenturionLinesResolveAndSurviveRedisplay(string language)
    {
        var path = Path.Combine(EraDuelEventsDir(), "EraIndecenturion_Events");
        var defs = JObject.Parse(File.ReadAllText(path + ".json"))["Events"]["list"];
        var loc = JObject.Parse(File.ReadAllText(path + "_loc.json"))["Dictionary"]["Entries"][language]
            .ToObject<Dictionary<string, string>>();
        var keys = defs.SelectTokens("$..line").Concat(defs.SelectTokens("$..apSegmentLines[*]"))
            .Values<string>().Where(k => !string.IsNullOrEmpty(k) && !k.StartsWith("ed_59791_milk")).Distinct().ToList();
        CollectionAssert.AreEquivalent(loc.Keys.Where(k => !k.StartsWith("ed_59791_milk") && !k.Contains("_reaction_")), keys);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var prior = cache.GetValue(null);
        var time = scr_System_Time.current;
        var random = UnityEngine.Random.state;
        var host = new GameObject("Indecenturion narration");
        host.SetActive(false);
        var ev = new EventInstance(null, "", "", immediateInit: false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            ev.AppendStrings["knightMaster"] = new List<string> { "Morgan" };
            foreach (string key in new[] { "receiver", "primera", "trudea", "master", "chimerea", "atrii" })
            {
                var actor = ScriptableObject.CreateInstance<Character_Trainable>();
                ev.Targets[key] = new List<Character_Trainable> { actor };
                actor.FirstName = key;
                loc[key] = key; // FirstName also queries the localization cache.
            }
            var reaction = typeof(EraDuelEvents).GetMethod("BeastKnightReaction", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (int card in new[] { 59791, 59794 })
            {
                int[] openings = card == 59791 ? new[] { 3, 3, 3 } : new[] { 4, 3, 4 };
                int[] voices = card == 59791 ? new[] { 3, 3, 1 } : new[] { 3, 3, 3 };
                var seen = new HashSet<string>();
                for (int a = 0; a < 3; a++)
                for (int b = 0; b < openings[a]; b++)
                for (int c = 0; c < 3; c++)
                for (int d = 0; d < voices[c]; d++)
                {
                    var draws = new Queue<(int size, int result)>();
                    draws.Enqueue((3, a));
                    draws.Enqueue((openings[a], b));
                    draws.Enqueue((3, c));
                    if (voices[c] > 1) draws.Enqueue((voices[c], d));
                    int Roll(int size)
                    {
                        var expected = draws.Dequeue();
                        Assert.AreEqual(expected.size, size);
                        return expected.result;
                    }
                    string text = (string)reaction.Invoke(null, new object[] { card, "Knight", "Morgan",
                        (Func<int,int>)Roll, (Func<string,string>)(k => loc[k]) });
                    Assert.IsEmpty(draws);
                    Assert.IsTrue(seen.Add(text));
                    StringAssert.Contains("Knight", text);
                    StringAssert.DoesNotMatch(@"[{}$|ぁ-ヿ]", text);
                    ev.AppendStrings["knightReaction"] = new List<string> { text };
                    Assert.AreEqual(text, UtilityEX.ParseEventEntry(ev, $"ed_{card}_reaction"));
                }
            }
            foreach (string key in keys)
            {
                string actual = EventLineSnapshot.Take(ev, key, "", "").content;
                Assert.IsNotEmpty(actual, key);
                StringAssert.DoesNotMatch(@"[{}$|ぁ-ヿ]", actual, key);
                Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, key), key);
            }
        }
        finally
        {
            foreach (var actor in ev.Targets.Values.SelectMany(a => a)) UnityEngine.Object.DestroyImmediate(actor);
            scr_System_Time.current = time;
            cache.SetValue(null, prior);
            UnityEngine.Random.state = random;
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void IndecenturionPulseUsesIndependentOrgansAndOneHiddenLustGain()
    {
        const string id = "com_sex_eraduel_lust_mark_pulse";
        const string lust = "chara_status_lust_hidden";
        var data = Read("COM_Defs/COM_sex/COM_EraDuel_nsfw.json");
        var command = data["COMs"]["list"].Single(c => (string)c["ID"] == id);
        var pulse = command.ToObject<COM_MadMachine>();
        Assert.AreEqual("VW", pulse.channels);
        Assert.AreEqual(2.5f, pulse.strength);
        Assert.AreEqual(1f, pulse.pain);
        Assert.AreEqual(1f, pulse.hiddenLustGain);
        CollectionAssert.IsSubsetOf(new[] { "sex", "naked", "no_masturbation" }, pulse.comTags);
        Assert.IsEmpty(pulse.insertions);
        Assert.IsEmpty(pulse.toy);
        Assert.IsFalse(pulse.Masturbation || pulse.Hypnotized);
        Assert.AreEqual("SoloOnly", (string)command["kojoParticipants"]);
        var voice = Read("Personality/personality_default/commands/EraDuel_sex.json");
        foreach (string language in new[] { "zh-cn", "en-us" })
        {
            Assert.IsNotEmpty((string)data["Dictionary"]["Entries"][language][id + "_name"]);
            foreach (string suffix in new[] { "", "_Climax" })
            {
                var entry = voice["Character_Personalities"]["looselist"].Select(n => n["Entry"])
                    .Single(n => (string)n["ID"] == id + suffix);
                foreach (string key in entry["variants"][0]["responses"].Values<string>())
                    Assert.IsNotEmpty((string)voice["Dictionary"]["Entries"][language][key], key);
            }
        }
        var previous = scr_System_Serializer.current;
        var previousControl = scr_System_CentralControl.current;
        var host = new GameObject("Pulse status fixture");
        host.SetActive(false);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var previousCache = cache.GetValue(null);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        var resident = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            typeof(scr_System_Serializer).GetField("sensitivityClass_statusID_LookUp", InstanceFields)
                .SetValue(serializer, new Dictionary<string, string> { ["V"] = "chara_status_sex_V", ["B"] = "chara_status_sex_B" });
            var master = serializer.MasterList = new MasterList();
            var parser = Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings
                { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Auto });
            master.Status = Read("PawnDefs/Chara_Status_Sex.json")["Status"].ToObject<Index_Status>(parser);
            master.Status.RegisterAllID(new List<string>());
            typeof(scr_System_Serializer).GetField("sensitivityClass_statusID_LookUp", InstanceFields)
                .SetValue(serializer, new Dictionary<string, string> { ["V"] = "chara_status_sex_V", ["W"] = "chara_status_sex_W" });
            var parts = new List<BodyInternal_Instance>();
            actor.Body = new Character_Body();
            typeof(Character_Body).GetField("internals", InstanceFields).SetValue(actor.Body, parts);
            var scopes = new Dictionary<string, List<Character_Trainable>> { ["duelTargets"] = new List<Character_Trainable> { actor } };
            var eligible = typeof(EraDuelEvents).GetMethod("Eligible", BindingFlags.Static | BindingFlags.NonPublic);
            var find = typeof(COM_MadMachine).GetMethod("FindOrgan", InstanceFields);
            void Check(bool v, bool w)
            {
                Assert.IsTrue(pulse.CanApply(actor), "Pain and exposure are independent of V/W");
                Assert.AreEqual(true, eligible.Invoke(null, new object[] { 79693, "brand", scopes, null }));
                Assert.AreEqual(v, find.Invoke(pulse, new object[] { actor, 'V' }) != null);
                Assert.AreEqual(w, find.Invoke(pulse, new object[] { actor, 'W' }) != null);
            }
            BodyInternal_Instance Part(string channel, bool artificial)
            {
                var organ = new BodyInternal_Instance();
                typeof(BodyInternal_Instance).GetField("basePointer", InstanceFields).SetValue(organ,
                    new BodyInternal_Base { sensitivityClassString = channel, isArtificial = artificial });
                return organ;
            }
            parts.Add(Part("B", false));
            Check(false, false);
            parts.Add(Part("W", true));
            Check(false, false);
            // EvaluationPackage initializes its six display labels on construction.
            SetMarkTraining(actor, PrideLevel.High, 0);
            typeof(SkillManager).GetField("owner", InstanceFields).SetValue(actor.Skills, actor);
            typeof(RelationshipManager).GetField("_personality", InstanceFields)
                .SetValue(actor.Relationships, new Character_Personality());
            cache.SetValue(null, new[] { "success", "failure", "autosuccess", "autofailure", "forcedsuccess", "forcedfailure" }
                .ToDictionary(label => "ui_diceroll_" + label, label => label));
            var package = new EvaluationPackage();
            typeof(EvaluationPackage).GetField("doerCache", InstanceFields).SetValue(package, actor);
            typeof(EvaluationPackage).GetMethod("ApplyMachineChannels", InstanceFields)
                .Invoke(package, new object[] { new MessageCollect(), pulse, null, null });
            Assert.AreEqual(1, actor.Stats.FindStatusByExactID("chara_status_pain_sex").Severity);
            foreach (string channel in new[] { "V", "W" })
                Assert.AreEqual(0f, actor.Stats.FindStatusByExactID("chara_status_sex_" + channel)?.Severity ?? 0f);
            parts.Add(Part("W", false));
            Check(false, true);
            parts.Clear();
            parts.Add(Part("V", false));
            Check(true, false);
            parts.Add(Part("W", false));
            Check(true, true);
            actor.Stats.SetStatusSeverity(lust, 20);
            resident.Stats.SetStatusSeverity(lust, 40);
            var apply = typeof(COM_MadMachine).GetMethod("ApplyHiddenLust", InstanceFields);
            apply.Invoke(pulse, new object[] { actor });
            Assert.AreEqual(21, actor.Stats.FindStatusByExactID(lust).Severity);
            typeof(Character_Trainable).GetField("DuelIdentity", InstanceFields).SetValue(actor, resident);
            apply.Invoke(pulse, new object[] { actor });
            Assert.AreEqual(22, actor.Stats.FindStatusByExactID(lust).Severity);
            Assert.AreEqual(41, resident.Stats.FindStatusByExactID(lust).Severity);
            apply.Invoke(new COM_MadMachine(), new object[] { actor });
            Assert.AreEqual(41, resident.Stats.FindStatusByExactID(lust).Severity);
        }
        finally
        {
            cache.SetValue(null, previousCache);
            scr_System_Serializer.current = previous;
            scr_System_CentralControl.current = previousControl;
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(resident);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void BrandRollsFourTimesAndSilentRollsStillReachTheAction()
    {
        var path = Path.Combine(EraDuelEventsDir(), "EraIndecenturion_Events.json");
        var brand = JObject.Parse(File.ReadAllText(path))["Events"]["list"].Single(e => (string)e["ID"] == "EraDuel_79693_brand");
        var nodes = brand["events"].ToDictionary(e => (string)e["label"]);
        for (int round = 1; round <= 4; round++)
        {
            string pulse = round == 1 ? "start" : "pulse" + round;
            string next = round == 4 ? "completed" : "pulse" + (round + 1);
            var action = nodes[pulse]["options"][0];
            Assert.IsTrue((bool)action["apSilent"], pulse);
            Assert.AreEqual("com_sex_eraduel_lust_mark_pulse", (string)action["apPreviews"][0]["com"]);
            Assert.AreEqual("receiver", (string)action["apPreviews"][0]["doer"]);
            Assert.AreEqual("none", (string)action["apPreviews"][0]["receiver"]);
            Assert.AreEqual(3, (int)action["apPreviews"][0]["repeat"]);
            string afterAction = round == 1 ? "L140" : "roll" + round;
            Assert.AreEqual(afterAction, (string)action["apSuccessLabel"]);
            Assert.AreEqual(afterAction, (string)action["apFailureLabel"]);
            Assert.AreEqual(afterAction, (string)nodes[pulse]["options"][1]["Results"][0]["arguments"][1]);
            Assert.IsFalse(nodes.ContainsKey(pulse + "_fallback"));
            var choices = nodes["roll" + round]["options"];
            Assert.AreEqual(6, choices.Count());
            for (int i = 0; i < 5; i++)
            {
                CollectionAssert.AreEqual(new[] { "appendStringEquals", "markReaction" + round, i.ToString() },
                    choices[i]["self_chara_conditions"][0]["parameters"].Values<string>());
                var line = nodes[(string)choices[i]["Results"][0]["arguments"][1]];
                Assert.AreEqual(pulse, (string)line["UISpec"]["portraitFromAP"]);
                Assert.IsTrue(line["Results"].Any(r =>
                    (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == pulse));
                Assert.AreEqual(next, (string)line["nextEntryLabel"]);
                StringAssert.EndsWith("_L" + (149 + i * 3), (string)line["line"]);
            }
            var silentResults = choices[5]["Results"];
            Assert.IsTrue(silentResults.Any(r =>
                (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == pulse));
            Assert.AreEqual(next, (string)silentResults.Single(r => (string)r["Type"] == "JumpToLabel")["arguments"][1]);
        }
    }

    [Test]
    public void TextChoicesDrawIndependentlyAndLeaveLiteralSyntaxAlone()
    {
        var sizes = new List<int>();
        int Pick(int count)
        {
            sizes.Add(count);
            return sizes.Count == 1 ? count - 1 : 0;
        }
        const string literal = "[X|Y] {0} {{a|b}} {no pipe} {unclosed|";
        Assert.AreSame(literal, LocalizeDictionary.ExpandChoices(literal, Pick));
        Assert.AreEqual("C甲!", LocalizeDictionary.ExpandChoices("{A|B|C}{甲|乙}{|optional}!", Pick));
        CollectionAssert.AreEqual(new[] { 3, 2, 2 }, sizes);
    }

    [Test]
    public void EventChoicesSurviveRedisplayAndRerollOnNextOccurrence()
    {
        var random = UnityEngine.Random.state;
        var host = new GameObject("Event text choices");
        host.SetActive(false);
        var time = scr_System_Time.current;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        try
        {
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            const string text = "{A|B}{1|2} $name$";
            cache.SetValue(null, new Dictionary<string, string> { ["choice"] = text, [text] = text });
            var ev = new EventInstance(null, "", "", immediateInit: false);
            ev.AppendStrings["name"] = new List<string> { "{player|name}" };
            UnityEngine.Random.InitState(42);
            var snapshot = EventLineSnapshot.Take(ev, "missing|choice", "", "");
            StringAssert.IsMatch(@"^[AB][12] \{player\|name\}$", snapshot.content);
            var afterFirst = UnityEngine.Random.state;
            Assert.AreEqual(snapshot.content, UtilityEX.ParseEventEntry(ev, "choice"));
            Assert.AreEqual(afterFirst, UnityEngine.Random.state);
            Assert.AreEqual(text, LocalizeDictionary.QueryThenParse("choice"));
            typeof(EventInstance).GetMethod("BeginEntryChoices", InstanceFields).Invoke(ev, null);
            StringAssert.IsMatch(@"^[AB][12] \{player\|name\}$", UtilityEX.ParseEventEntry(ev, "choice"));
            Assert.AreNotEqual(afterFirst, UnityEngine.Random.state);
            StringAssert.IsMatch(@"^[AB][12] \{player\|name\}$", UtilityEX.ParseEventEntry(ev, text));
        }
        finally
        {
            cache.SetValue(null, priorCache);
            scr_System_Time.current = time;
            UnityEngine.Random.state = random;
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase(PrideLevel.Low, 7)]
    [TestCase(PrideLevel.None, 8)]
    public void ChainsawReviveSamplesBothHelperCallsBeforeEachAction(PrideLevel pride, int score)
    {
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        var state = UnityEngine.Random.state;
        try
        {
            SetMarkTraining(actor, pride, 1000, 10);
            Assert.AreEqual(score, actor.GetEraMarkScore());
            var values = new Dictionary<string, List<string>>();
            for (int i = 1; i <= 4; i++) values["mmChoice" + i] = new List<string> { i <= 3 ? "0" : "1" };
            var sampled = new List<string>();
            Func<string, string> lookup = key => { sampled.Add(key); return "a{b|c}d{e|f}"; };
            typeof(EraDuelEvents).GetMethod("ChainsawRevive", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { actor, values, lookup });
            Assert.AreEqual(score == 8 ? "1" : "0", values["mmAdvanced"].Single());
            Assert.AreEqual(8, sampled.Count);
            var nodes = LoadEventsByTriggerKey()["39902:revive"].Single()["events"].ToDictionary(n => (string)n["label"]);
            Assert.AreEqual(37, nodes.Keys.Count(k => k.StartsWith("L", StringComparison.Ordinal)));
            for (int i = 1; i <= 4; i++)
            {
                int pick = i <= 3 ? 0 : 1;
                StringAssert.IsMatch($"^ed_39902_revive_saw{pick}_[0-9]$", sampled[2 * i - 2]);
                StringAssert.IsMatch($"^ed_39902_revive_saw{(score == 8 ? 4 + pick : 2)}_[0-9]$", sampled[2 * i - 1]);
                foreach (string prefix in new[] { "mmSaw", "mmReply" })
                    StringAssert.IsMatch("^a[bc]d[ef]$", values[prefix + i].Single());
                var options = nodes["act" + i]["options"];
                var active = options.Single(o => o["apPreviews"] != null &&
                    o["self_chara_conditions"].All(c => values[(string)c["parameters"][1]][0] == (string)c["parameters"][2]));
                string command = pick == 1 ? "03" : score == 8 ? "01" : "04";
                Assert.IsTrue((bool)active["apSilent"]);
                Assert.AreEqual("com_sex_madmachine_" + command, (string)active["apPreviews"][0]["com"]);
                Assert.AreEqual("mmRepeat" + i, (string)active["apSegmentCountKey"]);
                Assert.AreEqual("saw" + i, (string)active["apSuccessLabel"]);
                Assert.AreEqual("saw" + i, (string)active["apFailureLabel"]);
                Assert.AreEqual("saw" + i, (string)options.Last["Results"][0]["arguments"][1], "zero-share round");
                Assert.AreEqual("act" + i, (string)nodes["saw" + i]["UISpec"]["portraitFromAP"]);
                Assert.AreEqual("reply" + i, (string)nodes["saw" + i]["nextEntryLabel"]);
                Assert.AreEqual("act" + i, (string)nodes["reply" + i]["UISpec"]["portraitFromAP"]);
                Assert.AreEqual("flush_act" + i, (string)nodes["reply" + i]["nextEntryLabel"]);
                Assert.IsTrue(nodes["flush_act" + i]["Results"].Any(r =>
                    (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "act" + i));
                string next = i < 4 ? "act" + (i + 1) : "close";
                Assert.AreEqual(next, (string)nodes["flush_act" + i]["nextEntryLabel"]);
            }
        }
        finally
        {
            UnityEngine.Random.state = state;
            UnityEngine.Object.DestroyImmediate(actor);
        }
    }

    // Run the same dispatcher, validators, event manager and line callbacks as a committed
    // duel. End the in-memory definition at its first action so this fixture needs no UI or AP.
    static List<string> DispatchMachineOpening(int card, string trigger, string language,
        Action<Character_Trainable> configureIdentity, out Dictionary<string, string> loc)
    {
        var dir = EraDuelEventsDir();
        var data = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraMachines_Events.json")));
        var nodes = data["Events"]["list"].Single(e => (string)e["ID"] == $"EraDuel_{card}_{trigger}")["events"];
        // Laser and host_end have separate first actions for different branches.
        // Stop at whichever one the real dispatcher reaches, before executing any AP.
        var actions = nodes.Where(n => n.SelectTokens("options[*].apPreviews").Any()).ToArray();
        Assert.IsNotEmpty(actions);
        var lineType = (string)nodes.First(n => n["line"] != null)["$type"];
        foreach (var flush in nodes.Where(n => n.SelectTokens("Results[*].Type").Values<string>().Contains("FlushAPReport")).ToArray())
            flush.Replace(new JObject {
                ["$type"] = lineType, ["label"] = (string)flush["label"],
                ["line"] = "", ["isLast"] = true
            });
        foreach (var action in actions)
        {
            var firstAp = action["options"].First(o => o["apPreviews"] != null);
            if ((bool?)firstAp["apSilent"] == true)
                action.Replace(new JObject {
                    ["$type"] = lineType, ["label"] = (string)action["label"],
                    ["line"] = "", ["nextEntryLabel"] = (string)firstAp["apSuccessLabel"]
                });
            else
                action.Replace(new JObject {
                    ["$type"] = lineType, ["label"] = (string)action["label"],
                    ["line"] = "", ["isLast"] = true
                });
        }
        loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var oldCache = cache.GetValue(null);
        var dictionary = typeof(LocalizeDictionary).GetProperty(nameof(LocalizeDictionary.Instance));
        var oldDictionary = LocalizeDictionary.Instance;
        var random = UnityEngine.Random.state;
        var campaign = scr_System_CampaignManager.current;
        var control = scr_System_CentralControl.current;
        var serializer = scr_System_Serializer.current;
        var time = scr_System_Time.current;
        var update = scr_UpdateHandler.current;
        var host = new GameObject("Duel narration dispatch");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        Character_Trainable Actor(int id)
        {
            var actor = actors[id] = ScriptableObject.CreateInstance<Character_Trainable>();
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(actor, id);
            SetMarkTraining(actor, PrideLevel.High, 0, 0);
            return actor;
        }
        try
        {
            dictionary.SetValue(null, host.AddComponent<LocalizeDictionary>());
            UnityEngine.Random.InitState(39903);
            cache.SetValue(null, new Dictionary<string, string>(loc) { ["Jane"] = "Jane" });
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, actors);
            typeof(scr_System_CampaignManager).GetField("map", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, new Map_Instance());
            var room = new Room_Instance();
            typeof(Room_Instance).GetField("refID", InstanceFields).SetValue(room, 1);
            scr_System_CampaignManager.current.Map.AddRoom(room);
            scr_System_CampaignManager.current.ChangeCurrentRoom(room);
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_UpdateHandler.current.Updating = true; // queue UI callbacks without flushing them
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList =
                Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(data.ToString(), UtilityEX.SerializerSettings);
            master.Events.OnAfterDeserialize();
            master.Events.RegisterAllID(new List<string>());
            Actor(0);
            var source = Actor(1);
            var target = Actor(2);
            var identity = Actor(3);
            configureIdentity(identity);
            target.isTemporaryActor = true;
            target.baseTemplateID = identity.baseTemplateID;
            target.BaseID = "duel_copy";
            target.FirstName = identity.FirstName;
            typeof(Character_Trainable).GetField("DuelIdentity", InstanceFields).SetValue(target, identity);
            MistEra.Duels.EraDuelRoster roster = null;
            var scopes = new Dictionary<string, List<Character_Trainable>> {
                ["duelSource"] = new List<Character_Trainable> { source },
                ["duelTargets"] = new List<Character_Trainable> { target }
            };
            if (trigger == "legatia")
            {
                var trudea = Actor(4);
                trudea.isTemporaryActor = true;
                roster = new MistEra.Duels.EraDuelRoster();
                roster.Configure(new[] { new CardsDB.CardInfo { id = 42493140, eraCharacter = "era_duel_2131" } });
                roster.Bind(42493140, trudea.RefID);
            }
            var values = new Dictionary<string, List<string>> {
                ["duelCardId"] = new List<string> { card.ToString() },
                ["duelTrigger"] = new List<string> { trigger }
            };
            var lines = new List<string>();
            int completed = 0;
            Assert.IsTrue(EraDuelEvents.TryStartTrigger(source, scopes, values, () => completed++, lines.Add, roster: roster));
            if (roster != null) Assert.AreSame(actors[4], scopes["duelTrudea"].Single());
            Assert.AreEqual(1, completed);
            return lines;
        }
        finally
        {
            scr_UpdateHandler.current = update;
            scr_System_CampaignManager.current = campaign;
            scr_System_Serializer.current = serializer;
            scr_System_CentralControl.current = control;
            scr_System_Time.current = time;
            dictionary.SetValue(null, oldDictionary);
            cache.SetValue(null, oldCache);
            UnityEngine.Random.state = random;
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("era_duel_2130", PrideLevel.High, 0, 0, "p0")]
    [TestCase("era_duel_2130", PrideLevel.None, 0, 0, "p1")]
    [TestCase("era_duel_2130", PrideLevel.None, 1000, 0, "p2")]
    [TestCase("era_duel_2000", PrideLevel.Low, 1000, 10, "g0")]
    [TestCase("era_duel_2000", PrideLevel.None, 1000, 10, "g1")]
    public void PawnCounterDispatchUsesTargetIdentityAndTraining(string template, PrideLevel pride,
        int pain, int sensitivity, string tier)
    {
        var lines = DispatchMachineOpening(39903, "counter", "zh-cn", identity =>
        {
            identity.baseTemplateID = template;
            identity.FirstName = "Jane";
            SetMarkTraining(identity, pride, pain, sensitivity);
        }, out var loc);
        string prefix = $"ed_39903_counter_{tier}_";
        string Resolve(string key) => loc[key].Replace("$receiver.firstname$", "Jane");
        Assert.IsNotEmpty(lines);
        var opening = Enumerable.Range(0, 3).Select(i => prefix + i + "_")
            .SingleOrDefault(key => Resolve(key + 0) == lines[0]);
        Assert.IsNotNull(opening, lines[0]);
        int count = loc.ContainsKey(opening + 3) ? 4 : 3;
        Assert.AreEqual(count + 1, lines.Count);
        for (int i = 0; i < count; i++) Assert.AreEqual(Resolve(opening + i), lines[i]);
        var helper = lines[count].Split('\n');
        Assert.AreEqual(tier == "p2" ? 4 : 3, helper.Length);
        foreach (string line in helper) Assert.IsNotEmpty(line);
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void PawnCounterWeakPrintsBranchOpeningsHelpersAndClosings(string language)
    {
        var route = LoadEventsByTriggerKey()["39903:counter_weak"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("PawnCounterWeak", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Pawn counter weak");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            // Verify PRINTFORML + PRINTFORMW merged entries retain real line breaks.
            foreach (string multi in new[] { "g0_0_0", "g0_2_0", "g1_0_0", "g1_2_0", "c0_0", "c1_0" })
                StringAssert.Contains("\n", loc["ed_39903_counter_weak_" + multi], multi);

            const string receiverName = "Alice";
            var cases = new (int markScore, string masterInput)[]
            {
                (4, "Bob"),
                (5, "Bob"),
                (7, ""),
                (8, "Bob"),
                (8, ""),
            };

            foreach (var (markScore, masterInput) in cases)
            {
                bool advanced = markScore >= 8;
                int tier = advanced ? 1 : 0;
                int closeTier = markScore >= 5 ? 1 : 0;
                string expectedMaster = string.IsNullOrEmpty(masterInput)
                    ? loc["ed_39903_counter_weak_master"] : masterInput;

                for (int opening = 0; opening < 3; opening++)
                for (int voiceArm = 0; voiceArm < 3; voiceArm++)
                for (int step = 0; step < 20; step++)
                {
                    int pA = step % 10;
                    int pB = (step + 3) % 10;
                    int pC = step;
                    int[] expectedSizes = { 3, 3, 10, 10, 20 };
                    int[] rollResults = { opening, voiceArm, pA, pB, pC };
                    int calls = 0;
                    int Roll(int size)
                    {
                        Assert.AreEqual(expectedSizes[calls], size);
                        return rollResults[calls++];
                    }

                    var ev = new EventInstance(null, "", "", immediateInit: false);
                    select.Invoke(null, new object[]
                    {
                        markScore, receiverName, masterInput, ev.AppendStrings,
                        (Func<int, int>)Roll,
                        (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                    });
                    Assert.AreEqual(5, calls);

                    string Expand(string key) => loc[key]
                        .Replace("$receiver.firstname$", receiverName)
                        .Replace("$master.firstname$", expectedMaster);

                    var node = route["events"].First;
                    void PrintExpected(string expected)
                    {
                        string line = (string)node["line"];
                        Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                        string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                        Assert.AreEqual(expected, actual);
                        Assert.AreEqual(expected, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                        StringAssert.DoesNotContain("$", actual);
                        node = nodes[(string)node["nextEntryLabel"]];
                    }

                    int openCount = opening == 1 ? 3 : opening == 0 ? 2 : 1;
                    PrintExpected(Expand($"ed_39903_counter_weak_g{tier}_{opening}_0"));

                    Assert.AreEqual("open1_check", (string)node["label"]);
                    bool hasOpen1 = ev.AppendStrings["mmWeakHasOpen1"][0] == "1";
                    Assert.AreEqual(openCount >= 2, hasOpen1);
                    node = nodes[hasOpen1
                        ? (string)node["options"][0]["Results"][0]["arguments"][1]
                        : (string)node["options"][1]["Results"][0]["arguments"][1]];
                    if (hasOpen1)
                    {
                        PrintExpected(Expand($"ed_39903_counter_weak_g{tier}_{opening}_1"));
                        Assert.AreEqual("open2_check", (string)node["label"]);
                        bool hasOpen2 = ev.AppendStrings["mmWeakHasOpen2"][0] == "1";
                        Assert.AreEqual(openCount >= 3, hasOpen2);
                        node = nodes[hasOpen2
                            ? (string)node["options"][0]["Results"][0]["arguments"][1]
                            : (string)node["options"][1]["Results"][0]["arguments"][1]];
                        if (hasOpen2)
                            PrintExpected(Expand($"ed_39903_counter_weak_g{tier}_{opening}_2"));
                    }

                    // MM09 (intensity 50 -> 1 segment, repeat 3, silent before helper)
                    Assert.AreEqual("start_s1", (string)node["label"]);
                    var mm09Opts = node["options"];
                    var mm09 = mm09Opts.First;
                    var mm09Preview = mm09["apPreviews"].Single();
                    Assert.IsTrue((bool)mm09["apSilent"]);
                    Assert.AreEqual("com_sex_madmachine_09", (string)mm09Preview["com"]);
                    Assert.AreEqual("receiver", (string)mm09Preview["doer"]);
                    Assert.AreEqual("none", (string)mm09Preview["receiver"]);
                    Assert.AreEqual(3, (int)mm09Preview["repeat"]);
                    Assert.AreEqual("", (string)mm09["apSegmentLines"].Single());
                    string afterMm09 = (string)mm09["apSuccessLabel"];
                    Assert.AreEqual("helper", afterMm09);
                    Assert.AreEqual(afterMm09, (string)mm09["apFailureLabel"]);
                    Assert.AreEqual(afterMm09, (string)mm09Opts.Last["Results"][0]["arguments"][1]);
                    node = nodes[afterMm09];

                    Assert.AreEqual("helper", (string)node["label"]);
                    Assert.AreEqual("start_s1", (string)node["UISpec"]["portraitFromAP"]);
                    int txtFirst = advanced ? 6 : 4;
                    int fallPattern = advanced
                        ? (voiceArm == 0 ? 0 : voiceArm == 1 ? 4 : 5)
                        : (voiceArm == 0 ? 0 : voiceArm == 1 ? 1 : 4);
                    string expectedHelper = Expand($"ed_39903_counter_weak_txt_p{txtFirst}_{pA}") + "\n"
                        + Expand($"ed_39903_counter_weak_txt_p{txtFirst + 1}_{pB}") + "\n"
                        + Expand($"ed_39903_counter_weak_fall{fallPattern}_{pC}");
                    PrintExpected(expectedHelper);

                    Assert.AreEqual("flush_start_s1", (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];

                    // MM12 (intensity 300 -> repeat 1, no apSegmentLines)
                    var mm12Opts = node["options"];
                    var mm12 = mm12Opts.First;
                    var mm12Preview = mm12["apPreviews"].Single();
                    Assert.AreEqual("com_sex_madmachine_12", (string)mm12Preview["com"]);
                    Assert.AreEqual("receiver", (string)mm12Preview["doer"]);
                    Assert.AreEqual("none", (string)mm12Preview["receiver"]);
                    Assert.AreEqual(1, (int)mm12Preview["repeat"]);
                    Assert.IsNull(mm12["apSegmentLines"]);
                    string afterMm12 = (string)mm12["apSuccessLabel"];
                    Assert.AreEqual(afterMm12, (string)mm12["apFailureLabel"]);
                    Assert.AreEqual(afterMm12, (string)mm12Opts.Last["Results"][0]["arguments"][1]);
                    node = nodes[afterMm12];

                    Assert.AreEqual("close0", (string)node["label"]);
                    PrintExpected(Expand($"ed_39903_counter_weak_c{closeTier}_0"));
                    Assert.AreEqual("close1", (string)node["label"]);
                    PrintExpected(Expand($"ed_39903_counter_weak_c{closeTier}_1"));

                    Assert.IsTrue((bool)node["isLast"]);
                    Assert.AreEqual("", (string)node["line"]);
                    Assert.AreEqual("FlushMessageAll", (string)node["Results"].Single()["Type"]);
                }
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void PawnCounterPrintsBranchOpeningsAndHelperGroups(string language)
    {
        var route = LoadEventsByTriggerKey()["39903:counter"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("PawnCounter", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Pawn counter");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            // L433 PRINTFORML + L434 PRINTFORMW share one entry with a real line break.
            StringAssert.Contains("\n", loc["ed_39903_counter_p2_1_3"]);

            var cases = new (bool isPrimera, int markScore, int tier, int[] sizes, string[] prefixes)[]
            {
                (true, 2, 0, new[] { 3, 10, 10, 10 }, new[] { "ed_39903_counter_2130_p0_", "ed_39903_counter_2130_p1_", "ed_39903_counter_2130_p2_" }),
                (true, 3, 1, new[] { 3, 10, 10, 10 }, new[] { "ed_39903_counter_2130_p0_", "ed_39903_counter_2130_p1_", "ed_39903_counter_2130_p2_" }),
                (true, 5, 1, new[] { 3, 10, 10, 10 }, new[] { "ed_39903_counter_2130_p0_", "ed_39903_counter_2130_p1_", "ed_39903_counter_2130_p2_" }),
                (true, 6, 2, new[] { 3, 10, 10, 10, 10 }, new[] { "ed_39903_counter_2130_p3_", "ed_39903_counter_2130_p4_", "ed_39903_counter_2130_p5_", "ed_39903_counter_2130_p6_" }),
                (false, 7, 0, new[] { 3, 10, 10, 20 }, new[] { "ed_39903_counter_txt_p0_", "ed_39903_counter_txt_p1_", "helpervoice" }),
                (false, 8, 1, new[] { 3, 10, 10, 20 }, new[] { "ed_39903_counter_txt_p2_", "ed_39903_counter_txt_p3_", "ed_39903_counter_fall3_" }),
            };

            const string receiverName = "Alice";
            foreach (var (isPrimera, markScore, tier, sizes, prefixes) in cases)
            {
                int helperMax = sizes.Last();
                for (int opening = 0; opening < 3; opening++)
                for (int step = 0; step < helperMax; step++)
                {
                    int[] helperRolls = Enumerable.Range(0, prefixes.Length)
                        .Select(i => (step + i) % sizes[i + 1]).ToArray();
                    int calls = 0;
                    int Roll(int size)
                    {
                        Assert.AreEqual(sizes[calls], size);
                        int index = calls++;
                        return index == 0 ? opening : helperRolls[index - 1];
                    }

                    var ev = new EventInstance(null, "", "", immediateInit: false);
                    select.Invoke(null, new object[]
                    {
                        isPrimera, markScore, receiverName, ev.AppendStrings,
                        (Func<int, int>)Roll,
                        (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                    });
                    Assert.AreEqual(sizes.Length, calls);

                    int openCount = isPrimera && ((tier == 0 && opening == 2) || (tier == 2 && opening != 0)) ? 4 : 3;
                    string openPrefix = isPrimera ? $"ed_39903_counter_p{tier}_{opening}_" : $"ed_39903_counter_g{tier}_{opening}_";
                    var node = route["events"].First;
                    void PrintExpected(string expected)
                    {
                        string line = (string)node["line"];
                        Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                        string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                        Assert.AreEqual(expected, actual);
                        Assert.AreEqual(expected, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                        StringAssert.DoesNotContain("$", actual);
                        node = nodes[(string)node["nextEntryLabel"]];
                    }

                    for (int i = 0; i < 3; i++)
                        PrintExpected(loc[openPrefix + i].Replace("$receiver.firstname$", receiverName));

                    Assert.AreEqual("open3_check", (string)node["label"]);
                    bool hasOpen3 = ev.AppendStrings["mmCounterHasOpen3"][0] == "1";
                    Assert.AreEqual(openCount == 4, hasOpen3);
                    node = nodes[hasOpen3
                        ? (string)node["options"][0]["Results"][0]["arguments"][1]
                        : (string)node["options"][1]["Results"][0]["arguments"][1]];
                    if (hasOpen3)
                        PrintExpected(loc[openPrefix + 3].Replace("$receiver.firstname$", receiverName));

                    // MM09 (intensity 100 -> 2 segments, repeat 6, silent before helper)
                    Assert.AreEqual("start_s2", (string)node["label"]);
                    var mm09Opts = node["options"];
                    var mm09 = mm09Opts.First;
                    var mm09Preview = mm09["apPreviews"].Single();
                    Assert.IsTrue((bool)mm09["apSilent"]);
                    Assert.AreEqual("com_sex_madmachine_09", (string)mm09Preview["com"]);
                    Assert.AreEqual("receiver", (string)mm09Preview["doer"]);
                    Assert.AreEqual("none", (string)mm09Preview["receiver"]);
                    Assert.AreEqual(6, (int)mm09Preview["repeat"]);
                    Assert.AreEqual(2, mm09["apSegmentLines"].Count());
                    Assert.IsTrue(mm09["apSegmentLines"].Values<string>().All(string.IsNullOrEmpty));
                    string afterMm09 = (string)mm09["apSuccessLabel"];
                    Assert.AreEqual("helper", afterMm09);
                    Assert.AreEqual(afterMm09, (string)mm09["apFailureLabel"]);
                    Assert.AreEqual(afterMm09, (string)mm09Opts.Last["Results"][0]["arguments"][1]);
                    node = nodes[afterMm09];

                    Assert.AreEqual("helper", (string)node["label"]);
                    Assert.AreEqual("start_s2", (string)node["UISpec"]["portraitFromAP"]);
                    string expectedHelper = string.Join("\n", prefixes.Select((prefix, i) =>
                        prefix == "helpervoice"
                            ? loc[$"ed_39904_laser_L{69 + 2 * helperRolls[i]}_helpervoice"]
                            : loc[prefix + helperRolls[i]]));
                    PrintExpected(expectedHelper);

                    Assert.AreEqual("flush_start_s2", (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];

                    // MM12 (intensity 300 -> repeat 1, no apSegmentLines)
                    var mm12Opts = node["options"];
                    var mm12 = mm12Opts.First;
                    var mm12Preview = mm12["apPreviews"].Single();
                    Assert.AreEqual("com_sex_madmachine_12", (string)mm12Preview["com"]);
                    Assert.AreEqual("receiver", (string)mm12Preview["doer"]);
                    Assert.AreEqual("none", (string)mm12Preview["receiver"]);
                    Assert.AreEqual(1, (int)mm12Preview["repeat"]);
                    Assert.IsNull(mm12["apSegmentLines"]);
                    string afterMm12 = (string)mm12["apSuccessLabel"];
                    Assert.AreEqual(afterMm12, (string)mm12["apFailureLabel"]);
                    Assert.AreEqual(afterMm12, (string)mm12Opts.Last["Results"][0]["arguments"][1]);
                    node = nodes[afterMm12];

                    Assert.IsTrue((bool)node["isLast"]);
                    Assert.AreEqual("", (string)node["line"]);
                    Assert.AreEqual("FlushMessageAll", (string)node["Results"].Single()["Type"]);
                }
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void ChainsawGolemCallPrintsOpeningsThreeRoundsClosingAndEnd(string language)
    {
        var route = LoadEventsByTriggerKey()["39902:call"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("ChainsawGolemCall", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Chainsaw golem call");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            foreach (string master in new[] { "Bob", "" })
            for (int opening = 0; opening < 3; opening++)
            for (int closing = 0; closing < 10; closing++)
            {
                var ev = new EventInstance(null, "", "", immediateInit: false);
                for (int r = 1; r <= 3; r++)
                {
                    ev.AppendStrings["mmChoice" + r] = new List<string> { ((opening + closing + r) % 2).ToString() };
                    ev.AppendStrings["mmRepeat" + r] = new List<string> { "1", "0" };
                }
                int step = opening * 10 + closing;
                int calls = 0;
                int Roll(int size)
                {
                    int n = calls++;
                    if (n == 0) return opening;
                    if (size == 10 && n >= 12) return closing;
                    return (step + n) % size;
                }
                select.Invoke(null, new object[]
                {
                    "Alice", master, ev.AppendStrings,
                    (Func<int, int>)Roll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                });
                int expectedOpen = opening + 2;
                Assert.AreEqual(expectedOpen >= 3 ? "1" : "0", ev.AppendStrings["mmCallHasOpen2"][0]);
                Assert.AreEqual(expectedOpen >= 4 ? "1" : "0", ev.AppendStrings["mmCallHasOpen3"][0]);

                var node = route["events"].First;
                void PrintNode()
                {
                    string line = (string)node["line"];
                    Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                    string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                    Assert.IsNotEmpty(actual, line);
                    Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                    StringAssert.DoesNotContain("$", actual, line);
                    StringAssert.DoesNotContain("{", actual, line);
                    StringAssert.DoesNotContain("}", actual, line);
                    node = nodes[(string)node["nextEntryLabel"]];
                }

                PrintNode(); // open0
                PrintNode(); // open1
                Assert.AreEqual("open2_check", (string)node["label"]);
                if (expectedOpen >= 3)
                {
                    node = nodes["open2"];
                    PrintNode();
                    Assert.AreEqual("open3_check", (string)node["label"]);
                    if (expectedOpen >= 4)
                    {
                        node = nodes["open3"];
                        PrintNode();
                    }
                    else node = nodes["start_s1"];
                }
                else node = nodes["start_s1"];

                string[] actLabels = { "start_s1", "start_s2", "start_s3" };
                string[] washActLabels = { "start_s1_s1", "start_s2_s1", null };
                for (int r = 0; r < 3; r++)
                {
                    Assert.AreEqual(actLabels[r], (string)node["label"]);
                    var pick = ev.AppendStrings["mmChoice" + (r + 1)][0];
                    var opt = node["options"].Single(o => o["apPreviews"] != null &&
                        (string)o["self_chara_conditions"][0]["parameters"][2] == pick);
                    Assert.IsTrue((bool)opt["apSilent"]);
                    Assert.AreEqual(pick == "0" ? "com_sex_madmachine_04" : "com_sex_madmachine_07",
                        (string)opt["apPreviews"][0]["com"]);
                    Assert.AreEqual("mmRepeat" + (r + 1), (string)opt["apSegmentCountKey"]);
                    node = nodes[(string)opt["apSuccessLabel"]];
                    Assert.AreEqual("saw" + (r + 1), (string)node["label"]);
                    Assert.AreEqual(actLabels[r], (string)node["UISpec"]["portraitFromAP"]);
                    PrintNode();
                    Assert.AreEqual("flush_" + actLabels[r], (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];
                    if (washActLabels[r] != null)
                    {
                        Assert.AreEqual(washActLabels[r], (string)node["label"]);
                        Assert.IsTrue((bool)node["options"][0]["apSilent"]);
                        Assert.AreEqual("com_sex_madmachine_20", (string)node["options"][0]["apPreviews"][0]["com"]);
                        node = nodes[(string)node["options"][0]["apSuccessLabel"]];
                        Assert.AreEqual("wash" + (r + 1), (string)node["label"]);
                        Assert.AreEqual(washActLabels[r], (string)node["UISpec"]["portraitFromAP"]);
                        PrintNode();
                        Assert.AreEqual("flush_" + washActLabels[r], (string)node["label"]);
                        Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                        node = nodes[(string)node["nextEntryLabel"]];
                    }
                    else
                    {
                        Assert.AreEqual("wash" + (r + 1), (string)node["label"]);
                        PrintNode();
                    }
                }

                Assert.AreEqual("close_check", (string)node["label"]);
                if (ev.AppendStrings["mmCallHasClose"][0] == "1")
                {
                    node = nodes["close0"];
                    PrintNode();
                    PrintNode();
                    PrintNode();
                }
                else node = nodes["end0"];

                Assert.AreEqual("end0", (string)node["label"]);
                PrintNode();
                PrintNode();
                PrintNode();
                Assert.AreEqual("start_s5", (string)node["label"]);
                Assert.AreEqual("com_sex_madmachine_21", (string)node["options"][0]["apPreviews"][0]["com"]);
                node = nodes[(string)node["options"][0]["apSuccessLabel"]];
                Assert.IsTrue((bool)node["isLast"]);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void ChainsawGolemHostEndPrintsAllSixArmsAndActions(string language)
    {
        var route = LoadEventsByTriggerKey()["39902:host_end"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("ChainsawGolemHostEnd", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Chainsaw golem host end");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            const string receiverName = "Alice";
            string[] expectedComs = {
                "com_sex_madmachine_01", "com_sex_madmachine_02", "com_sex_madmachine_01",
                "com_sex_madmachine_10", "com_sex_madmachine_17", "com_sex_madmachine_12"
            };
            for (int arm = 0; arm < 6; arm++)
            for (int step = 0; step < 10; step++)
            {
                int calls = 0;
                int Roll(int size)
                {
                    int n = calls++;
                    return n == 0 ? arm : (step + n) % size;
                }
                var ev = new EventInstance(null, "", "", immediateInit: false);
                select.Invoke(null, new object[]
                {
                    receiverName, ev.AppendStrings,
                    (Func<int, int>)Roll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                });
                Assert.AreEqual(arm.ToString(), ev.AppendStrings["mmHostEndArm"][0]);

                var node = route["events"].First;
                void PrintNode(string expectedExact = null)
                {
                    string line = (string)node["line"];
                    Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                    string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                    if (expectedExact != null) Assert.AreEqual(expectedExact, actual);
                    else Assert.IsNotEmpty(actual, line);
                    Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                    StringAssert.DoesNotContain("$", actual, line);
                    StringAssert.DoesNotContain("{", actual, line);
                    StringAssert.DoesNotContain("}", actual, line);
                    node = nodes[(string)node["nextEntryLabel"]];
                }

                PrintNode(loc[$"ed_39902_host_end_open{arm / 2}"].Replace("$receiver.firstname$", receiverName));
                Assert.AreEqual("start_s1", (string)node["label"]);
                node = nodes[(string)node["options"][arm]["Results"][0]["arguments"][1]];
                if (arm < 5)
                {
                    string pickLabel = "start_s1_pick" + arm;
                    Assert.AreEqual(pickLabel, (string)node["label"]);
                    var ap = node["options"].First;
                    var preview = ap["apPreviews"].Single();
                    Assert.IsTrue((bool)ap["apSilent"]);
                    Assert.AreEqual(expectedComs[arm], (string)preview["com"]);
                    Assert.AreEqual(9, (int)preview["repeat"]);
                    Assert.AreEqual(3, ap["apSegmentLines"].Count());
                    node = nodes[(string)ap["apSuccessLabel"]];
                    Assert.AreEqual("helper_" + arm, (string)node["label"]);
                    Assert.AreEqual(pickLabel, (string)node["UISpec"]["portraitFromAP"]);
                    string helperContent = EventLineSnapshot.Take(ev, (string)node["line"], "", "receiver").content;
                    Assert.AreEqual(3, helperContent.Split('\n').Length);
                    PrintNode();
                    Assert.AreEqual("flush_" + pickLabel, (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];
                }
                else
                {
                    Assert.AreEqual("helper_5", (string)node["label"]);
                    string helperContent = EventLineSnapshot.Take(ev, (string)node["line"], "", "receiver").content;
                    Assert.AreEqual(3, helperContent.Split('\n').Length);
                    PrintNode();
                    var ap = node["options"].First;
                    var preview = ap["apPreviews"].Single();
                    Assert.AreEqual(expectedComs[arm], (string)preview["com"]);
                    Assert.AreEqual(1, (int)preview["repeat"]);
                    Assert.IsNull(ap["apSegmentLines"]);
                    node = nodes[(string)ap["apSuccessLabel"]];
                }

                Assert.IsTrue((bool)node["isLast"]);
                Assert.AreEqual("", (string)node["line"]);
                Assert.AreEqual("FlushMessageAll", (string)node["Results"].Single()["Type"]);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void LaserSoldierDefeatedPrintsOpeningsThreeRoundsAndClosings(string language)
    {
        var route = LoadEventsByTriggerKey()["39904:defeated"].Single();
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("LaserSoldierDefeated", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Laser soldier defeated");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            for (int step = 0; step < 10; step++)
            {
                int calls = 0;
                int Roll(int size) => (step + calls++) % size;
                var ev = new EventInstance(null, "", "", immediateInit: false);
                select.Invoke(null, new object[]
                {
                    "Alice", ev.AppendStrings,
                    (Func<int, int>)Roll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                });
                var node = route["events"].First;
                void PrintNode()
                {
                    string line = (string)node["line"];
                    string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                    Assert.IsNotEmpty(actual, line);
                    Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                    StringAssert.DoesNotContain("$", actual, line);
                    node = nodes[(string)node["nextEntryLabel"]];
                }
                PrintNode(); PrintNode(); PrintNode(); // open0..2
                for (int r = 1; r <= 3; r++)
                {
                    string apLabel = r == 1 ? "start_s1" : $"start_s1_s{r - 1}";
                    Assert.AreEqual(apLabel, (string)node["label"]);
                    Assert.IsTrue((bool)node["options"][0]["apSilent"]);
                    Assert.AreEqual("com_sex_madmachine_10", (string)node["options"][0]["apPreviews"][0]["com"]);
                    node = nodes[(string)node["options"][0]["apSuccessLabel"]];
                    Assert.AreEqual("r" + r, (string)node["label"]);
                    Assert.AreEqual(apLabel, (string)node["UISpec"]["portraitFromAP"]);
                    Assert.AreEqual(3, EventLineSnapshot.Take(ev, (string)node["line"], "", "receiver").content.Split('\n').Length);
                    PrintNode();
                    Assert.AreEqual("flush_" + apLabel, (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];
                }
                PrintNode(); PrintNode(); PrintNode(); // close0..2
                Assert.IsTrue((bool)node["isLast"]);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void WereDogDefeatedAndHostEndPrintAllRoutes(string language)
    {
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Were dog routes");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            var defRoute = LoadEventsByTriggerKey()["39906:defeated"].Single();
            var defNodes = defRoute["events"].ToDictionary(n => (string)n["label"]);
            var defSelect = typeof(EraDuelEvents).GetMethod("WereDogDefeated", BindingFlags.NonPublic | BindingFlags.Static);
            for (int step = 0; step < 20; step++)
            {
                int calls = 0;
                int Roll(int size) => (step + calls++) % size;
                var ev = new EventInstance(null, "", "", immediateInit: false);
                for (int r = 1; r <= 3; r++)
                {
                    ev.AppendStrings["mmChoice" + r] = new List<string> { ((step + r) % 2).ToString() };
                    ev.AppendStrings["mmRepeat" + r] = new List<string> { "1", "0" };
                }
                defSelect.Invoke(null, new object[]
                {
                    "Alice", ev.AppendStrings, (Func<int, int>)Roll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                });
                var node = defRoute["events"].First;
                void PrintNode()
                {
                    string line = (string)node["line"];
                    string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                    Assert.IsNotEmpty(actual, line);
                    Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                    StringAssert.DoesNotContain("$", actual, line);
                    node = defNodes[(string)node["nextEntryLabel"]];
                }
                PrintNode(); PrintNode(); PrintNode();
                for (int r = 1; r <= 3; r++)
                {
                    string apLabel = r == 1 ? "start_s1" : $"start_s1_s{r - 1}";
                    Assert.AreEqual(apLabel, (string)node["label"]);
                    string pick = ev.AppendStrings["mmChoice" + r][0];
                    var opt = node["options"].Single(o => o["apPreviews"] != null &&
                        (string)o["self_chara_conditions"][0]["parameters"][2] == pick);
                    Assert.IsTrue((bool)opt["apSilent"]);
                    Assert.AreEqual(pick == "0" ? "com_sex_madmachine_01" : "com_sex_madmachine_02",
                        (string)opt["apPreviews"][0]["com"]);
                    node = defNodes[(string)opt["apSuccessLabel"]];
                    Assert.AreEqual("r" + r, (string)node["label"]);
                    Assert.AreEqual(apLabel, (string)node["UISpec"]["portraitFromAP"]);
                    Assert.AreEqual(3, EventLineSnapshot.Take(ev, (string)node["line"], "", "receiver").content.Split('\n').Length);
                    PrintNode();
                    Assert.AreEqual("flush_" + apLabel, (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = defNodes[(string)node["nextEntryLabel"]];
                }
                PrintNode(); PrintNode(); PrintNode();
                Assert.IsTrue((bool)node["isLast"]);
            }

            var endRoute = LoadEventsByTriggerKey()["39906:host_end"].Single();
            var endNodes = endRoute["events"].ToDictionary(n => (string)n["label"]);
            var endSelect = typeof(EraDuelEvents).GetMethod("WereDogHostEnd", BindingFlags.NonPublic | BindingFlags.Static);
            string[] expectedComs = { "com_sex_madmachine_01", "com_sex_madmachine_02", "com_sex_madmachine_10" };
            for (int arm = 0; arm < 3; arm++)
            for (int step = 0; step < 10; step++)
            {
                int calls = 0;
                int Roll(int size) { int n = calls++; return n == 0 ? arm : (step + n) % size; }
                var ev = new EventInstance(null, "", "", immediateInit: false);
                endSelect.Invoke(null, new object[]
                {
                    ev.AppendStrings, (Func<int, int>)Roll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                });
                Assert.AreEqual(arm.ToString(), ev.AppendStrings["mmHostEndArm"][0]);
                var helper = EventLineSnapshot.Take(ev, "ed_39906_host_end_helper", "", "receiver").content;
                Assert.AreEqual(3, helper.Split('\n').Length);
                StringAssert.DoesNotContain("{", helper);
                StringAssert.DoesNotContain("}", helper);
                var pickNode = endNodes[(string)endNodes["start_s1"]["options"][arm]["Results"][0]["arguments"][1]];
                Assert.AreEqual(expectedComs[arm], (string)pickNode["options"][0]["apPreviews"][0]["com"]);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void MaidSwordAndEngineerRoutesPrintAllBranches(string language)
    {
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Maid sword engineer routes");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            Func<string, string> lookup = key => LocalizeDictionary.QueryThenParse(key);

            // 39907 guard
            var guardSel = typeof(EraDuelEvents).GetMethod("MaidGuard", BindingFlags.NonPublic | BindingFlags.Static);
            for (int step = 0; step < 6; step++)
            {
                int calls = 0;
                int Roll(int size) => (step + calls++) % size;
                var ev = new EventInstance(null, "", "", immediateInit: false);
                ev.AppendStrings["mmChoice1"] = new List<string> { step % 2 == 0 ? "0" : "2" };
                ev.AppendStrings["mmChoice2"] = new List<string> { step % 2 == 0 ? "2" : "0" };
                ev.AppendStrings["mmChoice3"] = new List<string> { (step % 4).ToString() };
                ev.AppendStrings["mmChoice4"] = new List<string> { ((step + 1) % 4).ToString() };
                guardSel.Invoke(null, new object[] { "Alice", step % 2 == 0 ? "Bob" : "", ev.AppendStrings, (Func<int, int>)Roll, lookup });
                foreach (string k in new[] { "ed_39907_guard_open0", "ed_39907_guard_mach1", "ed_39907_guard_mach2", "ed_mm_bw_start_slot", "ed_39907_guard_hyp1", "ed_39907_guard_hyp2", "ed_39907_guard_close0", "ed_39907_guard_salute_slot" })
                {
                    string s = EventLineSnapshot.Take(ev, k, "", "receiver").content;
                    Assert.IsNotEmpty(s, k);
                    StringAssert.DoesNotContain("$", s, k);
                    StringAssert.DoesNotContain("{", s, k);
                }
            }

            // 39907, 39909, 39911 conversion
            var convSel = typeof(EraDuelEvents).GetMethod("MachineConversion", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (int card in new[] { 39907, 39909, 39911 })
            for (int step = 0; step < 3; step++)
            {
                int calls = 0;
                int Roll(int size) => (step + calls++) % size;
                var ev = new EventInstance(null, "", "", immediateInit: false);
                for (int r = 1; r <= 4; r++) ev.AppendStrings["mmChoice" + r] = new List<string> { (r - 1).ToString() };
                convSel.Invoke(null, new object[] { card, "Alice", "Bob", ev.AppendStrings, (Func<int, int>)Roll, lookup });
                foreach (string k in new[] { "ed_mm_conv_open0", "ed_mm_bw_start_slot", "ed_mm_conv_r1", "ed_mm_conv_r4", "ed_mm_conv_close0", "ed_mm_conv_salute_slot" })
                {
                    string s = EventLineSnapshot.Take(ev, k, "", "receiver").content;
                    Assert.IsNotEmpty(s, $"{card} {k}");
                    StringAssert.DoesNotContain("$", s, k);
                    StringAssert.DoesNotContain("{", s, k);
                }
            }

            // 39907 host_end
            var maidEndSel = typeof(EraDuelEvents).GetMethod("MaidHostEnd", BindingFlags.NonPublic | BindingFlags.Static);
            for (int arm = 0; arm < 3; arm++)
            {
                int calls = 0;
                int Roll(int size) { int n = calls++; return n == 0 ? arm : n % size; }
                var ev = new EventInstance(null, "", "", immediateInit: false);
                maidEndSel.Invoke(null, new object[] { "Alice", "Bob", ev.AppendStrings, (Func<int, int>)Roll, lookup });
                Assert.AreEqual(arm.ToString(), ev.AppendStrings["mmHostEndArm"][0]);
                Assert.AreEqual(3, EventLineSnapshot.Take(ev, "ed_39907_host_end_helper", "", "receiver").content.Split('\n').Length);
                if (arm == 0) Assert.IsNotEmpty(EventLineSnapshot.Take(ev, "ed_39907_host_end_close", "", "receiver").content);
            }

            // 39908 conversion, defeated, host_end
            var swordConvSel = typeof(EraDuelEvents).GetMethod("SwordMaidConversion", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (string id in new[] { "era_duel_2000", "era_duel_2001", "era_duel_1000" })
            for (int opening = 0; opening < 3; opening++)
            {
                int calls = 0;
                int Roll(int size) { int n = calls++; return n == 0 ? opening : (opening + n) % size; }
                var ev = new EventInstance(null, "", "", immediateInit: false);
                for (int r = 1; r <= 4; r++) ev.AppendStrings["mmChoice" + r] = new List<string> { (r - 1).ToString() };
                swordConvSel.Invoke(null, new object[] { id, "Alice", "Bob", ev.AppendStrings, (Func<int, int>)Roll, lookup });
                Assert.AreEqual(id != "era_duel_1000" ? "1" : "0", ev.AppendStrings["mmConvHasOpen3"][0]);
                Assert.AreEqual(id != "era_duel_1000" && opening == 1 ? "1" : "0", ev.AppendStrings["mmConvHasOpen4"][0]);
                Assert.AreEqual(id != "era_duel_1000" ? "1" : "0", ev.AppendStrings["mmConvHasClose3"][0]);
                Assert.IsNotEmpty(EventLineSnapshot.Take(ev, "ed_mm_conv_salute_slot", "", "receiver").content);
            }
            var swordDefSel = typeof(EraDuelEvents).GetMethod("SwordMaidDefeated", BindingFlags.NonPublic | BindingFlags.Static);
            for (int step = 0; step < 3; step++)
            {
                int calls = 0;
                var ev = new EventInstance(null, "", "", immediateInit: false);
                swordDefSel.Invoke(null, new object[] { "Alice", "Bob", ev.AppendStrings, (Func<int, int>)(s => (step + calls++) % s), lookup });
                Assert.AreEqual(2, EventLineSnapshot.Take(ev, "ed_39908_defeated_a1", "", "receiver").content.Split('\n').Length);
                Assert.IsNotEmpty(EventLineSnapshot.Take(ev, "ed_39908_defeated_v1", "", "receiver").content);
            }
            var swordEndSel = typeof(EraDuelEvents).GetMethod("SwordMaidHostEnd", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (string id in new[] { "era_duel_2000", "era_duel_2001", "era_duel_1000" })
            {
                int calls = 0;
                var ev = new EventInstance(null, "", "", immediateInit: false);
                swordEndSel.Invoke(null, new object[] { id, "Alice", "Bob", ev.AppendStrings, (Func<int, int>)(s => calls++ % s), lookup });
                Assert.AreEqual(id != "era_duel_1000" ? "1" : "0", ev.AppendStrings["mmSwordHasOpen"][0]);
                Assert.AreEqual(2, EventLineSnapshot.Take(ev, "ed_39908_host_end_body", "", "receiver").content.Split('\n').Length);
                Assert.IsNotEmpty(EventLineSnapshot.Take(ev, "ed_39908_host_end_voice", "", "receiver").content);
            }

            // 39909 host_end
            var engEndSel = typeof(EraDuelEvents).GetMethod("EngineerHostEnd", BindingFlags.NonPublic | BindingFlags.Static);
            for (int arm = 0; arm < 5; arm++)
            {
                int calls = 0;
                var ev = new EventInstance(null, "", "", immediateInit: false);
                engEndSel.Invoke(null, new object[] { "Alice", ev.AppendStrings, (Func<int, int>)(s => calls++ == 0 ? arm : calls % s), lookup });
                Assert.AreEqual(arm.ToString(), ev.AppendStrings["mmHostEndArm"][0]);
                Assert.AreEqual(arm < 2 ? 2 : 3, EventLineSnapshot.Take(ev, "ed_39909_host_end_helper", "", "receiver").content.Split('\n').Length);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn", true)]
    [TestCase("zh-cn", false)]
    [TestCase("en-us", true)]
    [TestCase("en-us", false)]
    public void LaserDispatchUsesCopiedTargetTemplate(string language, bool primera)
    {
        var lines = DispatchMachineOpening(39904, "laser", language, identity =>
        {
            identity.baseTemplateID = primera ? "era_duel_2130" : "era_duel_2131";
            identity.FirstName = "Jane";
        }, out var loc);
        string Text(int line, string suffix = "") =>
            loc[$"ed_39904_laser_L{line}{suffix}"].Replace("$receiver.firstname$", "Jane");
        Assert.AreEqual(primera ? 4 : 6, lines.Count);
        int start = primera ? 195 : new[] { 205, 209, 213 }.Single(i => Text(i) == lines[0]);
        for (int i = 0; i < 3; i++) Assert.AreEqual(Text(start + i), lines[i]);
        if (primera)
        {
            CollectionAssert.Contains(Enumerable.Range(0, 20).Select(i => Text(69 + 2 * i, "_helpervoice")), lines[3]);
            return;
        }
        CollectionAssert.Contains(Enumerable.Range(0, 30).Select(i => Text(3367 + 2 * (i / 3), "_v" + i % 3)), lines[3]);
        CollectionAssert.Contains(Enumerable.Range(0, 10).Select(i => Text(3391 + 2 * i, "_helperlaserB")), lines[4]);
        CollectionAssert.Contains(Enumerable.Range(0, 10).Select(i => Text(3415 + 2 * i, "_helperlaserC")), lines[5]);
    }

    [Test]
    public void ChainsawGolemDispatchSmokeTest()
    {
        var callLines = DispatchMachineOpening(39902, "call", "zh-cn", id => { id.FirstName = "Jane"; }, out _);
        Assert.GreaterOrEqual(callLines.Count, 3);
        var hostLines = DispatchMachineOpening(39902, "host_end", "zh-cn", id => { id.FirstName = "Jane"; }, out _);
        Assert.AreEqual(2, hostLines.Count);
        Assert.AreEqual(3, hostLines[1].Split('\n').Length);
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void DrillGolemHostEndPrintsAllSixArmsAndActions(string language)
    {
        var route = LoadEventsByTriggerKey()["39901:host_end"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("DrillGolemHostEnd", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Drill golem host end");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            const string receiverName = "Alice";
            string[] expectedComs = {
                "com_sex_madmachine_01", "com_sex_madmachine_02", "com_sex_madmachine_01",
                "com_sex_madmachine_10", "com_sex_madmachine_17", "com_sex_madmachine_12"
            };
            for (int arm = 0; arm < 6; arm++)
            for (int step = 0; step < 10; step++)
            {
                int calls = 0;
                int Roll(int size)
                {
                    int n = calls++;
                    return n == 0 ? arm : (step + n) % size;
                }
                var ev = new EventInstance(null, "", "", immediateInit: false);
                select.Invoke(null, new object[]
                {
                    receiverName, ev.AppendStrings,
                    (Func<int, int>)Roll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                });
                Assert.AreEqual(arm.ToString(), ev.AppendStrings["mmHostEndArm"][0]);

                var node = route["events"].First;
                void PrintNode(string expectedExact = null)
                {
                    string line = (string)node["line"];
                    Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                    string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                    if (expectedExact != null) Assert.AreEqual(expectedExact, actual);
                    else Assert.IsNotEmpty(actual, line);
                    Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                    StringAssert.DoesNotContain("$", actual, line);
                    StringAssert.DoesNotContain("{", actual, line);
                    StringAssert.DoesNotContain("}", actual, line);
                    node = nodes[(string)node["nextEntryLabel"]];
                }

                PrintNode(loc[$"ed_39901_host_end_open{arm / 2}"].Replace("$receiver.firstname$", receiverName));
                Assert.AreEqual("start_s1", (string)node["label"]);
                node = nodes[(string)node["options"][arm]["Results"][0]["arguments"][1]];
                if (arm < 5)
                {
                    string pickLabel = "start_s1_pick" + arm;
                    Assert.AreEqual(pickLabel, (string)node["label"]);
                    var ap = node["options"].First;
                    var preview = ap["apPreviews"].Single();
                    Assert.IsTrue((bool)ap["apSilent"]);
                    Assert.AreEqual(expectedComs[arm], (string)preview["com"]);
                    Assert.AreEqual(9, (int)preview["repeat"]);
                    Assert.AreEqual(3, ap["apSegmentLines"].Count());
                    node = nodes[(string)ap["apSuccessLabel"]];
                    Assert.AreEqual("helper_" + arm, (string)node["label"]);
                    Assert.AreEqual(pickLabel, (string)node["UISpec"]["portraitFromAP"]);
                    string helperContent = EventLineSnapshot.Take(ev, (string)node["line"], "", "receiver").content;
                    Assert.AreEqual(3, helperContent.Split('\n').Length);
                    PrintNode();
                    Assert.AreEqual("flush_" + pickLabel, (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];
                }
                else
                {
                    Assert.AreEqual("helper_5", (string)node["label"]);
                    string helperContent = EventLineSnapshot.Take(ev, (string)node["line"], "", "receiver").content;
                    Assert.AreEqual(3, helperContent.Split('\n').Length);
                    PrintNode();
                    var ap = node["options"].First;
                    var preview = ap["apPreviews"].Single();
                    Assert.AreEqual(expectedComs[arm], (string)preview["com"]);
                    Assert.AreEqual(1, (int)preview["repeat"]);
                    Assert.IsNull(ap["apSegmentLines"]);
                    node = nodes[(string)ap["apSuccessLabel"]];
                }

                Assert.IsTrue((bool)node["isLast"]);
                Assert.AreEqual("", (string)node["line"]);
                Assert.AreEqual("FlushMessageAll", (string)node["Results"].Single()["Type"]);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void DrillGolemRevivePrintsMarkTiersRoundsAndCharacterHelpers(string language)
    {
        var route = LoadEventsByTriggerKey()["39901:revive"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("DrillGolemRevive", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Drill golem revive");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            const string receiverName = "Alice";
            var cases = new (string identity, string cardId, int mark, bool openMm09, bool endMm09, int[] openCounts, int[] endCounts)[]
            {
                ("era_duel_1881", "", 7, false, false, new[] { 0 }, new[] { 0 }),
                ("era_duel_1881", "", 8, false, false, new[] { 0 }, new[] { 0 }),
                ("era_duel_1000", "38033121", 7, false, false, new[] { 1 }, new[] { 1 }),
                ("era_duel_1000", "38033121", 8, false, false, new[] { 1 }, new[] { 1 }),
                ("era_duel_2000", "26077387", 7, false, true, new[] { 1 }, new[] { 1 }),
                ("era_duel_2000", "26077387", 8, false, false, new[] { 0 }, new[] { 0 }),
                ("era_duel_2130", "2130", 7, false, true, new[] { 1 }, new[] { 1 }),
                ("era_duel_2130", "59791", 7, false, false, new[] { 1 }, new[] { 1 }),
                ("era_duel_2130", "2130", 8, true, true, new[] { 1, 4 }, new[] { 3, 4 }),
                ("era_duel_2130", "59791", 8, true, true, new[] { 1, 4 }, new[] { 3, 4 }),
            };

            foreach (var (identity, cardId, mark, expOpenMm09, expEndMm09, expOpenCounts, expEndCounts) in cases)
            {
                var seenOpenCounts = new HashSet<int>();
                var seenEndCounts = new HashSet<int>();
                for (int run = 0; run < 12; run++)
                {
                    string masterInput = run % 2 == 0 ? "Bob" : "";
                    int callIndex = 0;
                    int DetRoll(int size)
                    {
                        int n = callIndex++;
                        return size == 2 ? (run + n / 2) % 2 : (run + n) % size;
                    }

                    var ev = new EventInstance(null, "", "", immediateInit: false);
                    for (int r = 1; r <= 4; r++)
                    {
                        ev.AppendStrings["mmChoice" + r] = new List<string> { ((run + r) % 2).ToString() };
                        ev.AppendStrings["mmRepeat" + r] = new List<string> { r <= 2 ? "3" : "0" };
                    }
                    select.Invoke(null, new object[]
                    {
                        identity, cardId, mark, receiverName, masterInput, ev.AppendStrings,
                        (Func<int, int>)DetRoll,
                        (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                    });

                    var node = route["events"].First;
                    void PrintNode()
                    {
                        string line = (string)node["line"];
                        Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                        string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                        Assert.IsNotEmpty(actual, line);
                        Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                        StringAssert.DoesNotContain("$", actual, line);
                        StringAssert.DoesNotContain("{", actual, line);
                        StringAssert.DoesNotContain("}", actual, line);
                        node = nodes[(string)node["nextEntryLabel"]];
                    }

                    PrintNode(); // start (open)

                    Assert.AreEqual("open_mm09_check", (string)node["label"]);
                    bool hasOpenMm09 = ev.AppendStrings["mmRevHasOpenMm09"][0] == "1";
                    Assert.AreEqual(expOpenMm09, hasOpenMm09);
                    node = nodes[hasOpenMm09
                        ? (string)node["options"][0]["Results"][0]["arguments"][1]
                        : (string)node["options"][1]["Results"][0]["arguments"][1]];
                    if (hasOpenMm09)
                    {
                        var ap = node["options"].First;
                        Assert.AreEqual("com_sex_madmachine_09", (string)ap["apPreviews"].Single()["com"]);
                        Assert.AreEqual(15, (int)ap["apPreviews"].Single()["repeat"]);
                        Assert.AreEqual(5, ap["apSegmentLines"].Count());
                        node = nodes[(string)ap["apSuccessLabel"]];
                    }

                    Assert.AreEqual("open_chara_check", (string)node["label"]);
                    int openChara = int.Parse(ev.AppendStrings["mmRevOpenCharaCount"][0]);
                    seenOpenCounts.Add(openChara);
                    CollectionAssert.Contains(expOpenCounts, openChara);
                    node = nodes[openChara == 1
                        ? (string)node["options"][0]["Results"][0]["arguments"][1]
                        : openChara == 4
                            ? (string)node["options"][1]["Results"][0]["arguments"][1]
                            : (string)node["options"][2]["Results"][0]["arguments"][1]];
                    for (int i = 0; i < openChara; i++) PrintNode();

                    for (int r = 1; r <= 4; r++)
                    {
                        string apLabel = r == 1 ? "start_s1" : $"start_s1_s{r - 1}";
                        Assert.AreEqual(apLabel, (string)node["label"]);
                        var opts = node["options"];
                        Assert.AreEqual(3, opts.Count());
                        Assert.IsTrue((bool)opts[0]["apSilent"]);
                        Assert.AreEqual("com_sex_madmachine_04", (string)opts[0]["apPreviews"].Single()["com"]);
                        Assert.AreEqual("com_sex_madmachine_05", (string)opts[1]["apPreviews"].Single()["com"]);
                        Assert.AreEqual($"mmRepeat{r}", (string)opts[0]["apSegmentCountKey"]);
                        node = nodes[(string)opts[0]["apSuccessLabel"]];
                        Assert.AreEqual($"r{r}", (string)node["label"]);
                        Assert.AreEqual(apLabel, (string)node["UISpec"]["portraitFromAP"]);
                        PrintNode();
                        Assert.AreEqual("flush_" + apLabel, (string)node["label"]);
                        Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                        node = nodes[(string)node["nextEntryLabel"]];
                    }

                    Assert.AreEqual("close", (string)node["label"]);
                    PrintNode();

                    Assert.AreEqual("end_mm09_check", (string)node["label"]);
                    bool hasEndMm09 = ev.AppendStrings["mmRevHasEndMm09"][0] == "1";
                    Assert.AreEqual(expEndMm09, hasEndMm09);
                    node = nodes[hasEndMm09
                        ? (string)node["options"][0]["Results"][0]["arguments"][1]
                        : (string)node["options"][1]["Results"][0]["arguments"][1]];
                    if (hasEndMm09)
                    {
                        var ap = node["options"].First;
                        Assert.AreEqual("com_sex_madmachine_09", (string)ap["apPreviews"].Single()["com"]);
                        Assert.AreEqual(15, (int)ap["apPreviews"].Single()["repeat"]);
                        Assert.AreEqual(5, ap["apSegmentLines"].Count());
                        node = nodes[(string)ap["apSuccessLabel"]];
                    }

                    Assert.AreEqual("end_chara_check", (string)node["label"]);
                    int endChara = int.Parse(ev.AppendStrings["mmRevEndCharaCount"][0]);
                    seenEndCounts.Add(endChara);
                    CollectionAssert.Contains(expEndCounts, endChara);
                    node = nodes[endChara == 1
                        ? (string)node["options"][0]["Results"][0]["arguments"][1]
                        : endChara == 3
                            ? (string)node["options"][1]["Results"][0]["arguments"][1]
                            : endChara == 4
                                ? (string)node["options"][2]["Results"][0]["arguments"][1]
                                : (string)node["options"][3]["Results"][0]["arguments"][1]];
                    for (int i = 0; i < endChara; i++) PrintNode();

                    Assert.IsTrue((bool)node["isLast"]);
                    Assert.AreEqual("", (string)node["line"]);
                    Assert.AreEqual("FlushMessageAll", (string)node["Results"].Single()["Type"]);
                }
                CollectionAssert.AreEquivalent(expOpenCounts, seenOpenCounts);
                CollectionAssert.AreEquivalent(expEndCounts, seenEndCounts);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void DrillGolemCallPrintsOpeningsThreeRoundsClosingAndEnd(string language)
    {
        var route = LoadEventsByTriggerKey()["39901:call"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("DrillGolemCall", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Drill golem call");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            const string receiverName = "Alice";
            bool sawClose = false, sawSilentClose = false;
            for (int run = 0; run < 20; run++)
            {
                int opening = run % 3;
                string masterInput = run % 2 == 0 ? "Bob" : "";
                int callIndex = 0;
                int DetRoll(int size)
                {
                    if (callIndex == 0) { Assert.AreEqual(3, size); callIndex++; return opening; }
                    return (run + callIndex++) % size;
                }

                var ev = new EventInstance(null, "", "", immediateInit: false);
                select.Invoke(null, new object[]
                {
                    receiverName, masterInput, ev.AppendStrings,
                    (Func<int, int>)DetRoll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key))
                });
                Assert.GreaterOrEqual(callIndex, 17);

                var node = route["events"].First;
                void PrintNode()
                {
                    string line = (string)node["line"];
                    Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                    string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                    Assert.IsNotEmpty(actual, line);
                    Assert.AreEqual(actual, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                    StringAssert.DoesNotContain("$", actual, line);
                    StringAssert.DoesNotContain("[", actual, line);
                    StringAssert.DoesNotContain("]", actual, line);
                    StringAssert.DoesNotContain("{", actual, line);
                    StringAssert.DoesNotContain("}", actual, line);
                    node = nodes[(string)node["nextEntryLabel"]];
                }

                PrintNode(); // start (open0)
                PrintNode(); // open1
                Assert.AreEqual("open2_check", (string)node["label"]);
                bool hasOpen2 = ev.AppendStrings["mmCallHasOpen2"][0] == "1";
                Assert.AreEqual(opening >= 1, hasOpen2);
                node = nodes[hasOpen2
                    ? (string)node["options"][0]["Results"][0]["arguments"][1]
                    : (string)node["options"][1]["Results"][0]["arguments"][1]];
                if (hasOpen2)
                {
                    PrintNode(); // open2
                    Assert.AreEqual("open3_check", (string)node["label"]);
                    bool hasOpen3 = ev.AppendStrings["mmCallHasOpen3"][0] == "1";
                    Assert.AreEqual(opening >= 2, hasOpen3);
                    node = nodes[hasOpen3
                        ? (string)node["options"][0]["Results"][0]["arguments"][1]
                        : (string)node["options"][1]["Results"][0]["arguments"][1]];
                    if (hasOpen3) PrintNode(); // open3
                }

                // Round 1 & 2: silent MM06(3) -> drill -> flush -> silent MM20(3) -> wash -> flush
                string[] drillApLabels = { "start_s2", "start_s2_s2" };
                string[] washApLabels = { "start_s2_s1", "start_s2_s3" };
                for (int r = 1; r <= 2; r++)
                {
                    string drillAp = drillApLabels[r - 1];
                    Assert.AreEqual(drillAp, (string)node["label"]);
                    var mm06 = node["options"].First;
                    Assert.IsTrue((bool)mm06["apSilent"]);
                    Assert.AreEqual("com_sex_madmachine_06", (string)mm06["apPreviews"].Single()["com"]);
                    Assert.AreEqual(3, (int)mm06["apPreviews"].Single()["repeat"]);
                    node = nodes[(string)mm06["apSuccessLabel"]];
                    Assert.AreEqual($"drill{r}", (string)node["label"]);
                    Assert.AreEqual(drillAp, (string)node["UISpec"]["portraitFromAP"]);
                    PrintNode();
                    Assert.AreEqual("flush_" + drillAp, (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];

                    string washAp = washApLabels[r - 1];
                    Assert.AreEqual(washAp, (string)node["label"]);
                    var mm20 = node["options"].First;
                    Assert.IsTrue((bool)mm20["apSilent"]);
                    Assert.AreEqual("com_sex_madmachine_20", (string)mm20["apPreviews"].Single()["com"]);
                    Assert.AreEqual(3, (int)mm20["apPreviews"].Single()["repeat"]);
                    node = nodes[(string)mm20["apSuccessLabel"]];
                    Assert.AreEqual($"wash{r}", (string)node["label"]);
                    Assert.AreEqual(washAp, (string)node["UISpec"]["portraitFromAP"]);
                    PrintNode();
                    Assert.AreEqual("flush_" + washAp, (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];
                }

                // Round 3: drill3 -> wash3 (zero mechanical share)
                Assert.AreEqual("drill3", (string)node["label"]);
                PrintNode();
                Assert.AreEqual("wash3", (string)node["label"]);
                PrintNode();

                Assert.AreEqual("close_check", (string)node["label"]);
                bool hasClose = ev.AppendStrings["mmCallHasClose"][0] == "1";
                if (hasClose) sawClose = true; else sawSilentClose = true;
                node = nodes[hasClose
                    ? (string)node["options"][0]["Results"][0]["arguments"][1]
                    : (string)node["options"][1]["Results"][0]["arguments"][1]];
                if (hasClose)
                {
                    Assert.AreEqual("close0", (string)node["label"]);
                    PrintNode();
                    PrintNode();
                    PrintNode();
                }

                Assert.AreEqual("end0", (string)node["label"]);
                PrintNode();
                PrintNode();
                PrintNode();

                var mm21 = node["options"].First;
                Assert.AreEqual("com_sex_madmachine_21", (string)mm21["apPreviews"].Single()["com"]);
                Assert.AreEqual(6, (int)mm21["apPreviews"].Single()["repeat"]);
                Assert.AreEqual(2, mm21["apSegmentLines"].Count());
                node = nodes[(string)mm21["apSuccessLabel"]];

                Assert.IsTrue((bool)node["isLast"]);
                Assert.AreEqual("", (string)node["line"]);
                Assert.AreEqual("FlushMessageAll", (string)node["Results"].Single()["Type"]);
            }
            Assert.IsTrue(sawClose && sawSilentClose, "Both closing and silent closing branches must be covered.");
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void TrudeaPulsePrintsOpeningOrSilenceAndTwoIndependentHelperGroups(string language)
    {
        var route = LoadEventsByTriggerKey()["39903:pulse"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("TrudeaPulse", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Trudea pulse");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            for (int opening = 0; opening < 4; opening++)
            for (int start = 0; start < 10; start++)
            {
                int[] rolls = Enumerable.Range(0, 6).Select(i => (start + (opening == 0 ? i % 3 : i)) % 10).ToArray();
                int calls = 0;
                int Roll(int size)
                {
                    Assert.AreEqual(calls == 0 ? 4 : 10, size);
                    int index = calls++;
                    return index == 0 ? opening : rolls[index - 1];
                }
                var ev = new EventInstance(null, "", "", immediateInit: false);
                select.Invoke(null, new object[] { ev.AppendStrings, (Func<int, int>)Roll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key)) });
                Assert.AreEqual(7, calls);

                var node = route["events"].First;
                Assert.AreEqual("start", (string)node["label"]);
                bool hasOpen = ev.AppendStrings["mmTrudeaHasOpen"][0] == "1";
                Assert.AreEqual(opening < 3, hasOpen);
                node = nodes[hasOpen
                    ? (string)node["options"][0]["Results"][0]["arguments"][1]
                    : (string)node["options"][1]["Results"][0]["arguments"][1]];

                void Print(params string[] keys)
                {
                    string line = (string)node["line"];
                    Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                    string expected = string.Join("\n", keys.Select(key => loc["ed_39903_pulse_" + key]));
                    string actual = EventLineSnapshot.Take(ev, line, "", "receiver").content;
                    Assert.AreEqual(expected, actual);
                    Assert.AreEqual(expected, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                    StringAssert.DoesNotContain("$", actual);
                    node = nodes[(string)node["nextEntryLabel"]];
                }

                if (hasOpen)
                {
                    for (int i = 0; i < 3; i++) Print($"open{opening}_{i}");
                }
                else
                {
                    Assert.AreEqual("start_s1", (string)node["label"]);
                }

                for (int round = 0; round < 2; round++)
                {
                    string apLabel = round == 0 ? "start_s1" : "start_s1_s1";
                    string roundLabel = "round" + (round + 1);
                    Assert.AreEqual(apLabel, (string)node["label"]);
                    var options = node["options"];
                    Assert.AreEqual(3, options.Count());
                    for (int arm = 0; arm < 2; arm++)
                    {
                        var ap = options[arm];
                        var preview = ap["apPreviews"].Single();
                        Assert.IsTrue((bool)ap["apSilent"]);
                        Assert.AreEqual(arm == 0 ? "com_sex_madmachine_01" : "com_sex_madmachine_02", (string)preview["com"]);
                        Assert.AreEqual("receiver", (string)preview["doer"]);
                        Assert.AreEqual("none", (string)preview["receiver"]);
                        Assert.AreEqual(6, (int)preview["repeat"]);
                        Assert.AreEqual(2, ap["apSegmentLines"].Count());
                        Assert.AreEqual($"mmRepeat{round + 1}", (string)ap["apSegmentCountKey"]);
                        Assert.AreEqual(roundLabel, (string)ap["apSuccessLabel"]);
                        Assert.AreEqual(roundLabel, (string)ap["apFailureLabel"]);
                    }
                    Assert.AreEqual(roundLabel, (string)options[2]["Results"][0]["arguments"][1]);
                    node = nodes[roundLabel];
                    Assert.AreEqual(apLabel, (string)node["UISpec"]["portraitFromAP"]);
                    Print(Enumerable.Range(0, 3).Select(p => $"p{p}_{rolls[3 * round + p]}").ToArray());
                    Assert.AreEqual("flush_" + apLabel, (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];
                }

                Assert.IsTrue((bool)node["isLast"]);
                Assert.AreEqual("", (string)node["line"]);
                Assert.AreEqual("FlushMessageAll", (string)node["Results"].Single()["Type"]);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void PrimeraPulsePrintsOneOpeningAndTwoIndependentHelperGroups(string language)
    {
        var route = LoadEventsByTriggerKey()["39903:pulse_v"].Single();
        Assert.AreEqual("duelTargets", (string)route["TargetValidators"][0]["extraScopeArguments"][0]);
        Assert.AreEqual("receiver", (string)route["TargetValidators"][0]["refKeys"][0]);
        var nodes = route["events"].ToDictionary(n => (string)n["label"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var select = typeof(EraDuelEvents).GetMethod("PrimeraPulse", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var priorCache = cache.GetValue(null);
        var time = scr_System_Time.current;
        var host = new GameObject("Primera pulse");
        host.SetActive(false);
        try
        {
            cache.SetValue(null, loc);
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            for (int opening = 0; opening < 3; opening++)
            for (int start = 0; start < 10; start++)
            {
                // Cover all ten cases at every occurrence, including identical draws across rounds.
                int[] rolls = Enumerable.Range(0, 6).Select(i => (start + (opening == 0 ? i % 3 : i)) % 10).ToArray();
                int calls = 0;
                int Roll(int size)
                {
                    Assert.AreEqual(calls == 0 ? 3 : 10, size);
                    int index = calls++;
                    return index == 0 ? opening : rolls[index - 1];
                }
                var ev = new EventInstance(null, "", "", immediateInit: false);
                select.Invoke(null, new object[] { ev.AppendStrings, (Func<int, int>)Roll,
                    (Func<string, string>)(key => LocalizeDictionary.QueryThenParse(key)) });
                var node = route["events"].First;
                void Print(params string[] keys)
                {
                    string line = (string)node["line"];
                    Assert.AreEqual("receiver", (string)node["UISpec"]["portraitRefKey"]);
                    string expected = string.Join("\n", keys.Select(key => loc["ed_39903_pulse_v_" + key]));
                    Assert.AreEqual(expected, EventLineSnapshot.Take(ev, line, "", "receiver").content);
                    Assert.AreEqual(expected, UtilityEX.ParseEventEntry(ev, line), "redisplay");
                    node = nodes[(string)node["nextEntryLabel"]];
                }
                for (int i = 0; i < 3; i++) Print($"open{opening}_{i}");
                for (int round = 0; round < 2; round++)
                {
                    string apLabel = "start_s" + (round + 1);
                    string roundLabel = "round" + (round + 1);
                    Assert.AreEqual(apLabel, (string)node["label"]);
                    var options = node["options"];
                    var ap = options.First;
                    var preview = ap["apPreviews"].Single();
                    Assert.IsTrue((bool)ap["apSilent"]);
                    Assert.AreEqual("com_sex_madmachine_01", (string)preview["com"]);
                    Assert.AreEqual("receiver", (string)preview["doer"]);
                    Assert.AreEqual("none", (string)preview["receiver"]);
                    Assert.AreEqual(3, (int)preview["repeat"]);
                    Assert.AreEqual("", (string)ap["apSegmentLines"].Single());
                    Assert.AreEqual(roundLabel, (string)ap["apSuccessLabel"]);
                    Assert.AreEqual(roundLabel, (string)ap["apFailureLabel"]);
                    Assert.AreEqual(roundLabel, (string)options.Last["Results"][0]["arguments"][1]);
                    node = nodes[roundLabel];
                    Assert.AreEqual(apLabel, (string)node["UISpec"]["portraitFromAP"]);
                    Print(Enumerable.Range(0, 3).Select(p => $"p{p}_{rolls[3 * round + p]}").ToArray());
                    Assert.AreEqual("flush_" + apLabel, (string)node["label"]);
                    Assert.AreEqual("FlushAPReport", (string)node["Results"].Single()["Type"]);
                    node = nodes[(string)node["nextEntryLabel"]];
                }
                Assert.AreEqual(7, calls);
                Assert.IsTrue((bool)node["isLast"]);
                Assert.AreEqual("", (string)node["line"]);
                Assert.AreEqual("FlushMessageAll", (string)node["Results"].Single()["Type"]);
            }
        }
        finally
        {
            scr_System_Time.current = time;
            cache.SetValue(null, priorCache);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn", 6)]
    [TestCase("zh-cn", 7)]
    [TestCase("en-us", 6)]
    [TestCase("en-us", 7)]
    public void PoisonBoxSpreadUsesSummonedIdentityAndKeepsHypnosisWithItsOpening(string language, int score)
    {
        var lines = DispatchMachineOpening(39912, "spread", language, actor =>
        {
            actor.FirstName = "Jane";
            SetMarkTraining(actor, PrideLevel.Low, score == 6 ? 300 : 1000, 10);
            Assert.AreEqual(score, actor.GetEraMarkScore());
        }, out var loc);
        var nodes = LoadEventsByTriggerKey()["39912:spread"].Single()["events"].ToDictionary(n => (string)n["label"]);
        bool high = score >= 7;
        var openings = new List<string>();
        for (int draw = 0; draw < 10; draw++)
        {
            int arm = EraDuelEvents.PoisonBoxSpreadArm(score, draw);
            var option = nodes["start"]["options"].Single(o =>
                o["self_chara_conditions"].Single()["parameters"].Values<string>()
                    .SequenceEqual(new[] { "appendStringEquals", "mmBoxArm", arm.ToString() }));
            string target = (string)option["Results"].Single()["arguments"][1];
            bool hypnosis = high && (draw == 2 || draw == 4 || draw == 5);
            JToken node;
            if (hypnosis)
            {
                string hypLabel = "hyp_" + arm;
                Assert.AreEqual(hypLabel, target);
                CheckBoxAction(nodes[hypLabel], 13, 6, "arm" + arm);
                Assert.IsTrue((bool)nodes[hypLabel]["options"][0]["apSilent"]);
                node = nodes["arm" + arm];
                Assert.AreEqual(hypLabel, (string)node["UISpec"]["portraitFromAP"]);
                Assert.AreEqual("reply3_" + arm, (string)node["nextEntryLabel"]);
                Assert.AreEqual(hypLabel, (string)nodes["reply3_" + arm]["UISpec"]["portraitFromAP"]);
                Assert.AreEqual("flush_" + hypLabel, (string)nodes["reply3_" + arm]["nextEntryLabel"]);
                Assert.AreEqual("FlushAPReport", (string)nodes["flush_" + hypLabel]["Results"].Single()["Type"]);
                Assert.AreEqual("start_s1", (string)nodes["flush_" + hypLabel]["nextEntryLabel"]);
            }
            else
            {
                node = nodes[target];
                Assert.AreEqual(high ? "reply3" : "reply2", (string)node["nextEntryLabel"]);
            }
            string key = "ed_39912_spread_" + (high ? "high" : "low") + draw;
            Assert.AreEqual(key, (string)node["line"]);
            string text = loc[key].Replace("$receiver.firstname$", "Jane");
            StringAssert.Contains("Jane", text);
            openings.Add(text);
        }
        int chosen = openings.IndexOf(lines.First());
        Assert.GreaterOrEqual(chosen, 0);
        Assert.AreEqual(2, lines.Count);
        var reply = nodes[high ? "reply3" : "reply2"];
        Assert.AreEqual("start_s1", (string)reply["nextEntryLabel"]);
        var samples = new List<string>();
        for (int draw = 0; draw < 10; draw++)
            samples.Add(LocalizeDictionary.ExpandChoices(loc[(string)reply["line"]], count =>
            {
                Assert.AreEqual(10, count);
                return draw;
            }));
        Assert.AreEqual(10, samples.Distinct().Count());
        CollectionAssert.Contains(samples, lines[1]);
        CheckBoxAction(nodes["start_s1"], 12, 1, "completed");
    }

    static void CheckBoxAction(JToken node, int command, int repeat, string next)
    {
        var option = node["options"].First;
        var preview = option["apPreviews"].Single();
        Assert.AreEqual($"com_sex_madmachine_{command:00}", (string)preview["com"]);
        Assert.AreEqual("receiver", (string)preview["doer"]);
        Assert.AreEqual("none", (string)preview["receiver"]);
        Assert.AreEqual(repeat, (int)preview["repeat"]);
        Assert.AreEqual(next, (string)option["apSuccessLabel"]);
        Assert.AreEqual(next, (string)option["apFailureLabel"]);
        Assert.AreEqual(next, (string)node["options"].Last["Results"].Single()["arguments"][1]);
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void PoisonBoxRefineUsesThreeSharesAndAllDisposalWaits(string language)
    {
        var lines = DispatchMachineOpening(39912, "refine", language, actor => actor.FirstName = "Jane", out var loc);
        var nodes = LoadEventsByTriggerKey()["39912:refine"].Single()["events"].ToDictionary(n => (string)n["label"]);
        Assert.AreEqual(2, lines.Single().Split('\n').Length);
        StringAssert.DoesNotMatch(@"[{}|$]", lines.Single());
        CheckBoxAction(nodes["start"], 10, 3, "round1");
        Assert.IsTrue((bool)nodes["start"]["options"][0]["apSilent"]);
        Assert.AreEqual("ed_39912_cycle_box", (string)nodes["round1"]["line"]);
        Assert.AreEqual("start", (string)nodes["round1"]["UISpec"]["portraitFromAP"]);
        Assert.AreEqual("flush_start", (string)nodes["round1"]["nextEntryLabel"]);
        Assert.AreEqual("laser2", (string)nodes["flush_start"]["nextEntryLabel"]);
        CheckBoxAction(nodes["laser2"], 10, 3, "round2");
        Assert.IsTrue((bool)nodes["laser2"]["options"][0]["apSilent"]);
        Assert.AreEqual("ed_39912_cycle_box", (string)nodes["round2"]["line"]);
        Assert.AreEqual("laser2", (string)nodes["round2"]["UISpec"]["portraitFromAP"]);
        Assert.AreEqual("flush_laser2", (string)nodes["round2"]["nextEntryLabel"]);
        Assert.AreEqual("exitRoll", (string)nodes["flush_laser2"]["nextEntryLabel"]);
        for (int arm = 0; arm < 3; arm++)
        {
            string label = (string)nodes["exitRoll"]["options"][arm]["Results"][0]["arguments"][1];
            int count = arm == 0 ? 2 : 3;
            for (int i = 0; i < count; i++)
            {
                string key = (string)nodes[label]["line"];
                Assert.AreEqual($"ed_39912_refine_exit{arm}{i}", key);
                if (i == count - 1)
                {
                    var endings = new HashSet<string>();
                    for (int j = 0; j < 3; j++)
                        endings.Add(LocalizeDictionary.ExpandChoices(loc[key], n => { Assert.AreEqual(3, n); return j; }));
                    Assert.AreEqual(3, endings.Count);
                }
                label = (string)nodes[label]["nextEntryLabel"];
            }
            Assert.AreEqual("laser3", label);
        }
        CheckBoxAction(nodes["laser3"], 10, 3, "draw");
        Assert.AreEqual("ed_39912_refine_draw", (string)nodes["draw"]["line"]);
        Assert.AreEqual("completed", (string)nodes["draw"]["nextEntryLabel"]);
    }

    [Test]
    public void TowUsesCommittedArmsAndIndependentReports()
    {
        var select = typeof(EraDuelEvents).GetMethod("TowNarration", BindingFlags.Static | BindingFlags.NonPublic);
        for (int arm = 0; arm < 6; arm++)
        for (int draw = 0; draw < 30; draw++)
        {
            var values = Enumerable.Range(1, 3).ToDictionary(i => "mmChoice" + i,
                i => new List<string> { ((arm + i - 1) % 6).ToString() });
            int calls = 0;
            int Roll(int count) { calls++; return draw % count; }
            string Text(string key) => key.Substring("ed_39910_tow_".Length);
            select.Invoke(null, new object[] { "Jane", "Alex", values, (Func<int, int>)Roll, (Func<string, string>)Text });
            Assert.AreEqual(19, calls);
            int opening = draw % 3;
            Assert.AreEqual(opening == 0 ? "0" : "1", values["mmTowHasOpen2"].Single());
            for (int i = 0; i < (opening == 0 ? 2 : 3); i++)
                Assert.AreEqual($"open{opening}_{i}", values["mmTowOpen" + i].Single());
            for (int i = 1; i <= 3; i++)
            {
                int c = (arm + i - 1) % 6;
                int pick = draw % 10;
                int size = new[] { 10, 6, 6, 4, 4, 4 }[c];
                Assert.AreEqual($"scene{c}_{draw % size}", values["mmTowScene" + i].Single());
                string voice = c == 5 ? $"gulp_{draw % 5}" : $"voice_{pick}";
                string reply = pick < 5 ? $"thought{c}_{pick}" : $"inner_{pick}";
                Assert.AreEqual(voice + "\n" + reply, values["mmTowReply" + i].Single());
                Assert.AreEqual($"remodel_{pick}", values["mmTowRemodel" + i].Single());
                string after = pick < 5 ? $"thought0_{pick}" : $"fixed_{pick}";
                Assert.AreEqual($"voice_{pick}\n{after}", values["mmTowAfter" + i].Single());
            }
        }
    }

    [TestCase(39902, "revive", 5, 6)]
    [TestCase(39904, "defeated", 4, 4)]
    [TestCase(39905, "provoke", 1, 1)]
    [TestCase(39905, "defeated", 4, 4)]
    [TestCase(39906, "defeated", 4, 4)]
    [TestCase(39906, "host_end", 2, 2)]
    [TestCase(39907, "guard", 4, 4)]
    [TestCase(39907, "conversion", 5, 5)]
    [TestCase(39903, "legatia", 5, 7)]
    [TestCase(39907, "host_end", 2, 2)]
    [TestCase(39908, "conversion", 5, 5)]
    [TestCase(39908, "defeated", 5, 5)]
    [TestCase(39908, "host_end", 2, 2)]
    [TestCase(39909, "conversion", 5, 5)]
    [TestCase(39909, "host_end", 2, 2)]
    [TestCase(39911, "cross", 1, 1)]
    [TestCase(39911, "conversion", 5, 5)]
    [TestCase(39910, "tow", 4, 5)]
    [TestCase(39910, "host_end", 2, 2)]
    [TestCase(39912, "infect", 4, 6)]
    [TestCase(39912, "cycle", 3, 4)]
    [TestCase(79891, "call", 2, 2)]
    [TestCase(79893, "attack", 4, 4)]
    [TestCase(79894, "call", 2, 2)]
    [TestCase(39913, "produce", 2, 2)]
    [TestCase(79892, "customize", 1, 1)]
    [TestCase(79892, "produce", 2, 2)]
    [TestCase(99665, "box", 1, 1)]
    [TestCase(99665, "shield", 1, 1)]
    [TestCase(99666, "produce", 2, 2)]
    [TestCase(99665, "mill", 1, 1)]
    [TestCase(99666, "trap", 1, 1)]
    [TestCase(99666, "donate", 1, 1)]
    public void MachineLaterOpeningsDispatch(int card, string trigger, int min, int max)
    {
        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            var lines = DispatchMachineOpening(card, trigger, lang, actor => actor.FirstName = "Jane", out var loc);
            Assert.That(lines.Count, Is.InRange(min, max), string.Join("\n", lines));
            foreach (string text in lines)
            {
                Assert.IsNotEmpty(text);
                StringAssert.DoesNotMatch(@"[{}|$ぁ-ヿ]", text);
            }
            if (card == 79891 || card == 79894)
            {
                CollectionAssert.Contains(Enumerable.Range(0, 4).Select(i =>
                    loc["ed_mm_power_open" + i].Replace("$receiver.firstname$", "Jane")), lines[0]);
                Assert.AreEqual(2, lines[1].Split('\n').Length);
            }
            if (card == 79893) Assert.AreEqual(5, lines.Last().Split('\n').Length);
        }
    }

    [Test]
    public void MachineLegatiaSharesEachDrawAcrossDistinctRecipients()
    {
        var selector = typeof(EraDuelEvents).GetMethod("LegatiaPulse", BindingFlags.NonPublic | BindingFlags.Static);
        int[][] counts = { new[] { 4,4,4 }, new[] { 4,4,5 }, new[] { 4,4,5 }, new[] { 6,5,6,6 } };
        string[] pools = { "0123", "0143", "0125", "6789" };
        for (int tier = 0; tier < 4; tier++)
        for (int arm = 0; arm < counts[tier].Length; arm++)
        {
            var values = new Dictionary<string, List<string>>();
            int draws = 0;
            int Roll(int max)
            {
                Assert.AreEqual(draws == 0 ? counts[tier].Length : 10, max);
                return draws++ == 0 ? arm : draws - 2;
            }
            selector.Invoke(null, new object[] { 5 + (tier & 1), 5 + (tier >> 1), values,
                (Func<int,int>)Roll, (Func<string,string>)(key => key) });
            Assert.AreEqual(9, draws);
            Assert.AreEqual(counts[tier][arm].ToString(), values["mmLegWaits"].Single());
            for (int i = 0; i < counts[tier][arm]; i++)
                Assert.AreEqual($"ed_39903_leg_open{tier}_{arm}_{i}", values["mmLegOpen" + i].Single());
            for (int i = 1; i <= 2; i++)
                CollectionAssert.AreEqual(pools[tier].Select((p,k) => $"ed_39903_leg_p{p}_{4*(i-1)+k}").ToArray(),
                    values["mmLegRound" + i].Single().Split('\n'));
        }
        var nodes = LoadEventsByTriggerKey()["39903:legatia"].Single()["events"].ToDictionary(n => (string)n["label"]);
        for (int i = 1; i <= 2; i++)
        foreach (string who in new[] { "primera", "trudea" })
        {
            string next = who == "primera" ? "round" + i : i == 1 ? "primera2" : "completed";
            var options = nodes[who + i]["options"];
            for (int choice = 0; choice < 2; choice++)
            {
                var option = options[choice];
                var ap = option["apPreviews"].Single();
                Assert.AreEqual(who == "primera", (bool?)option["apSilent"] == true);
                Assert.AreEqual(who == "primera" ? "receiver" : "trudea", (string)ap["doer"]);
                Assert.AreEqual("com_sex_madmachine_0" + (1 + choice), (string)ap["com"]);
                Assert.AreEqual("mmChoice" + i, (string)option["self_chara_conditions"][0]["parameters"][1]);
                Assert.AreEqual("mmRepeat" + i, (string)option["apSegmentCountKey"]);
                Assert.AreEqual(next, (string)option["apSuccessLabel"]);
                Assert.AreEqual(next, (string)option["apFailureLabel"]);
            }
            Assert.AreEqual(next, (string)options.Last["Results"][0]["arguments"][1]);
            if (who == "primera")
            {
                Assert.AreEqual("primera" + i, (string)nodes["round" + i]["UISpec"]["portraitFromAP"]);
                Assert.AreEqual("flush_primera" + i, (string)nodes["round" + i]["nextEntryLabel"]);
                Assert.AreEqual("trudea" + i, (string)nodes["flush_primera" + i]["nextEntryLabel"]);
            }
        }
    }

    [Test]
    public void MachineLaterReportsKeepActionBoundaries()
    {
        var routes = LoadEventsByTriggerKey();
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMachines_Events_loc.json")))
            ["Dictionary"]["Entries"];
        Dictionary<string, JToken> Nodes(string route) => routes[route].Single()["events"]
            .ToDictionary(node => (string)node["label"]);
        void ActionTo(JToken node, int command, int attempts, string next)
        {
            var action = node["options"].First;
            var preview = action["apPreviews"].Single();
            Assert.AreEqual($"com_sex_madmachine_{command:00}", (string)preview["com"]);
            Assert.AreEqual("receiver", (string)preview["doer"]);
            Assert.AreEqual("none", (string)preview["receiver"]);
            Assert.AreEqual(attempts, (int)preview["repeat"]);
            Assert.AreEqual(next, (string)action["apSuccessLabel"]);
            Assert.AreEqual(next, (string)action["apFailureLabel"]);
            Assert.AreEqual(next, (string)node["options"].Last["Results"][0]["arguments"][1]);
        }
        void Pools(string key, params int[] expected)
        {
            foreach (var lang in new[] { "zh-cn", "en-us" })
            for (int i = 0; i < expected.Max(); i++)
            {
                var sizes = new List<int>();
                string text = LocalizeDictionary.ExpandChoices((string)loc[lang]["ed_" + key],
                    n => { sizes.Add(n); return i % n; });
                CollectionAssert.AreEqual(expected, sizes, key);
                StringAssert.DoesNotMatch(@"[{}|]", text);
            }
        }
        Pools("mm_power_round", 20, 20);
        Pools("mm_power_plea", 20);
        foreach (int card in new[] { 79891, 79894 })
        {
            var nodes = Nodes(card + ":call");
            Assert.AreEqual(4, nodes["start"]["options"].Count());
            for (int i = 1; i <= 4; i++)
            {
                string apLabel = i == 1 ? "start_s1" : $"start_s1_s{i - 1}";
                ActionTo(nodes[apLabel], 9, i == 1 ? 6 : 3, "round" + i);
                Assert.IsTrue((bool)nodes[apLabel]["options"][0]["apSilent"]);
                var round = nodes["round" + i];
                Assert.AreEqual("ed_mm_power_round", (string)round["line"]);
                Assert.AreEqual(apLabel, (string)round["UISpec"]["portraitFromAP"]);
                Assert.AreEqual("flush_" + apLabel, (string)round["nextEntryLabel"]);
                Assert.AreEqual(i == 4 ? "plea" : $"start_s1_s{i}", (string)nodes["flush_" + apLabel]["nextEntryLabel"]);
            }
            Assert.AreEqual("ed_mm_power_plea", (string)nodes["plea"]["line"]);
            Assert.AreEqual("close", (string)nodes["plea"]["nextEntryLabel"]);
            Assert.AreEqual($"ed_{card}_call_close", (string)nodes["close"]["line"]);
        }
        // JP 79892 L258 prints after the action, L341 and both other production
        // scenes run silent AP before the narration and flush after it. Every exit still reaches four independent reports.
        foreach (var route in new[] { "79892:customize", "79892:produce", "39913:produce", "99666:produce" })
        {
            var nodes = Nodes(route);
            bool after = route == "79892:customize";
            int arms = after ? 6 : 4;
            Assert.AreEqual(arms, nodes["start"]["options"].Count());
            for (int i = 0; i < arms; i++)
            {
                string opening = (string)nodes["start"]["options"][i]["Results"][0]["arguments"][1];
                Assert.AreEqual("action1", (string)nodes[opening]["nextEntryLabel"]);
                foreach (var language in new[] { "zh-cn", "en-us" })
                    Assert.AreEqual(3, ((string)loc[language][(string)nodes[opening]["line"]]).Split('\n').Length);
            }
            for (int i = 1; i <= 4; i++)
            {
                string next = i == 4 ? "plea" : "action" + (i + 1);
                ActionTo(nodes["action" + i], 9, i == 1 ? 6 : 3, "round" + i);
                Assert.AreEqual("ed_mm_power_round", (string)nodes["round" + i]["line"]);
                if (after)
                {
                    Assert.AreEqual(next, (string)nodes["round" + i]["nextEntryLabel"]);
                }
                else
                {
                    Assert.IsTrue((bool)nodes["action" + i]["options"][0]["apSilent"]);
                    Assert.AreEqual("action" + i, (string)nodes["round" + i]["UISpec"]["portraitFromAP"]);
                    Assert.AreEqual("flush_action" + i, (string)nodes["round" + i]["nextEntryLabel"]);
                    Assert.AreEqual(next, (string)nodes["flush_action" + i]["nextEntryLabel"]);
                }
            }
            Assert.AreEqual(route == "39913:produce" ? "ed_39913_produce_dance" : "ed_mm_power_plea", (string)nodes["plea"]["line"]);
            Assert.AreEqual("close", (string)nodes["plea"]["nextEntryLabel"]);
            Assert.AreEqual("completed", (string)nodes["close"]["nextEntryLabel"]);
        }
        var boxRoute = Nodes("99665:box");
        ActionTo(boxRoute["start"], 9, 12, "body");
        Assert.IsTrue((bool)boxRoute["start"]["options"][0]["apSilent"]);
        Assert.AreEqual("completed", (string)boxRoute["body"]["nextEntryLabel"]);
        ActionTo(Nodes("99665:shield")["start_s1"], 12, 1, "completed");
        var tow = Nodes("39910:host_end");
        int[] commands = { 8, 21, 10, 4, 5, 16, 7 };
        for (int i = 0; i < commands.Length; i++)
        {
            Pools("39910_host_end_round" + i, 5, 5);
            string start = (string)tow["start"]["options"][i]["Results"][0]["arguments"][1];
            Assert.AreEqual("open" + i, start);
            string pick = "start_s1_pick" + i;
            Assert.AreEqual(pick, (string)tow[start]["nextEntryLabel"]);
            ActionTo(tow[pick], commands[i], 9, "round" + i);
            Assert.IsTrue((bool)tow[pick]["options"][0]["apSilent"]);
            Assert.AreEqual("flush_" + pick, (string)tow["round" + i]["nextEntryLabel"]);
            Assert.AreEqual("completed", (string)tow["flush_" + pick]["nextEntryLabel"]);
        }
        var box = Nodes("39912:infect");
        Assert.AreEqual(20, box["beg"]["options"].Count());
        ActionTo(box["start_s1"], 22, 9, "start_s2");
        for (int i = 0; i < 2; i++)
        {
            string p = i == 0 ? "v" : "a";
            string ap = "start_s2_pick" + i;
            Assert.AreEqual(6, box[p]["options"].Count());
            Assert.AreEqual(5 + i, box[p + "r"]["options"].Count());
            ActionTo(box[ap], 4 + i, 3, p);
            Assert.IsTrue((bool)box[ap]["options"][0]["apSilent"]);
            Assert.AreEqual("flush_pick" + i, (string)box[p + "voice"]["nextEntryLabel"]);
            Assert.AreEqual(ap + "_s1", (string)box["flush_pick" + i]["nextEntryLabel"]);
            ActionTo(box[ap + "_s1"], 4 + i, 3, p + "loop1");
            Assert.IsTrue((bool)box[ap + "_s1"]["options"][0]["apSilent"]);
        }
        Pools("39912_infect_vt", 10);
        Pools("39912_infect_voice", 20);
        Assert.AreEqual("flush_pick0_s1", (string)box["vloop2"]["nextEntryLabel"]);
        Assert.AreEqual("end", (string)box["flush_pick0_s1"]["nextEntryLabel"]);
        for (int i = 0; i < 10; i++)
            Assert.AreEqual("flush_pick1_s1", (string)box["at2" + i]["nextEntryLabel"]);
        Assert.AreEqual("end", (string)box["flush_pick1_s1"]["nextEntryLabel"]);
        var cycle = Nodes("39912:cycle");
        Pools("39912_cycle_voice", 20);
        Pools("39912_cycle_box", 10, 10);
        ActionTo(cycle["start_s1"], 10, 6, "voice");
        Assert.IsTrue((bool)cycle["start_s1"]["options"][0]["apSilent"]);
        Assert.AreEqual("flush_start_s1", (string)cycle["voice"]["nextEntryLabel"]);
        Assert.AreEqual("start_s2", (string)cycle["flush_start_s1"]["nextEntryLabel"]);
        ActionTo(cycle["start_s2"], 10, 3, "box");
        Assert.IsTrue((bool)cycle["start_s2"]["options"][0]["apSilent"]);
        Assert.AreEqual("flush_start_s2", (string)cycle["box"]["nextEntryLabel"]);
        Assert.AreEqual("end", (string)cycle["flush_start_s2"]["nextEntryLabel"]);
        var host = Nodes("39912:host_end");
        foreach (string route in new[] { "39907:host_end", "39912:host_end" })
        {
            var mark = Nodes(route)["start_s1_pick2"]["options"].Single(o => o["apPreviews"] != null);
            Assert.AreEqual("com_sex_eraduel_lust_mark_pulse", (string)mark["apPreviews"][0]["com"]);
            Assert.AreEqual("receiver", (string)mark["apPreviews"][0]["doer"]);
            Assert.AreEqual(3, mark["apSegmentLines"].Count());
            Assert.AreEqual(9, (int)mark["apPreviews"][0]["repeat"]);
        }
        ActionTo(host["start_s1_pick0"], 1, 9, "report0");
        for (int i = 1; i <= 2; i++)
        {
            string pick = "start_s1_pick" + i;
            Assert.IsTrue((bool)host[pick]["options"][0]["apSilent"]);
            Assert.AreEqual("report" + i, (string)host[pick]["options"][0]["apSuccessLabel"]);
            Assert.AreEqual("flush_" + pick, (string)host["report" + i]["nextEntryLabel"]);
            Assert.AreEqual("completed", (string)host["flush_" + pick]["nextEntryLabel"]);
        }
        ActionTo(Nodes("39913:avatar")["start_s1"], 12, 1, "completed");
        var attack = Nodes("79893:attack");
        for (int i = 0; i < 3; i++) Assert.AreEqual(10, attack["draw" + i]["options"].Count());
        Pools("79893_attack_voice1", 20);
        ActionTo(attack["start_s1"], 12, 1, "completed");
    }

    [Test]
    public void MachineSegmentsSeparateNarrationAndExperience()
    {
        var dir = EraDuelEventsDir();
        var events = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraMachines_Events.json")))["Events"]["list"];
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraMachines_Events_loc.json")))["Dictionary"]["Entries"];
        var used = new HashSet<string>();
        foreach (var ev in events)
        {
            var nodes = ev["events"].ToDictionary(n => (string)n["label"]);
            foreach (var node in nodes.Values)
            {
                if (!string.IsNullOrEmpty((string)node["line"])) used.Add((string)node["line"]);
                foreach (var op in node.SelectTokens("$.options[*]").Where(o => o["apPreviews"] != null))
                {
                    var preview = op["apPreviews"].Single();
                    if ((string)preview["com"] == "com_sex_madmachine_12")
                    {
                        Assert.AreEqual(1, (int)preview["repeat"]);
                        Assert.IsNull(op["apSegmentLines"]);
                        continue;
                    }
                    var option = op.ToObject<global::Event.EventEntry.Options>();
                    Assert.AreEqual(option.apSegmentLines.Length * 3, option.apPreviews.Single().repeat, (string)ev["ID"]);
                    Assert.IsTrue(option.RunsAP && nodes.ContainsKey(option.apSuccessLabel));
                    Assert.IsTrue(nodes.ContainsKey(option.apFailureLabel));
                    Assert.IsNotEmpty(option.apSegmentLines, (string)ev["ID"]);
                    foreach (var line in option.apSegmentLines)
                    {
                        if (string.IsNullOrEmpty(line)) continue;
                        used.Add(line);
                        foreach (var language in new[] { "en-us", "zh-cn" })
                            Assert.IsNotEmpty((string)loc[language][line], line);
                    }
                }
            }
        }
        // 39902 resolves the five helper patterns at commit, outside JSON line nodes.
        foreach (int pattern in new[] { 0, 1, 2, 4, 5 })
        for (int roll = 0; roll < 10; roll++)
        {
            string key = $"ed_39902_revive_saw{pattern}_{roll}";
            used.Add(key);
            foreach (string language in new[] { "en-us", "zh-cn" })
            {
                string text = (string)loc[language][key];
                Assert.IsNotEmpty(text, key);
                StringAssert.IsMatch(@"^(?:[^\[\]{}|]|\{[^{}|]*(?:\|[^{}|]*)+\})+$", text, key);
            }
        }
        // 39901 L453–496 host_end openings and MACHINESEXTOY_TXT patterns 0–4, 6–10.
        for (int open = 0; open < 3; open++) CheckCallText($"ed_39901_host_end_open{open}");
        foreach (int pattern in new[] { 0, 1, 2, 3, 4, 6, 7, 8, 9, 10 })
        for (int roll = 0; roll < 10; roll++)
            CheckCallText($"ed_39901_host_end_toy{pattern}_{roll}");
        // 39901 L324–420 revive openings, closings, DRILLVIBERAPE_TXT p0/1/4/5, and DRILLVIBE* chara helpers.
        for (int tier = 0; tier < 2; tier++)
        for (int pick = 0; pick < 3; pick++)
        {
            CheckCallText($"ed_39901_revive_open{tier}_{pick}");
            CheckCallText($"ed_39901_revive_close{tier}_{pick}");
        }
        foreach (int pattern in new[] { 0, 1, 4, 5 })
        for (int roll = 0; roll < 10; roll++)
            CheckCallText($"ed_39901_revive_dv{pattern}_{roll}");
        foreach (string tag in new[] { "1000", "2000", "2130", "59791" })
        for (int pick = 0; pick < 3; pick++)
        {
            CheckCallText($"ed_39901_revive_ch_{tag}_{pick}");
            CheckCallText($"ed_39901_revive_ec_{tag}_{pick}");
        }
        for (int pick = 0; pick < 2; pick++)
        {
            CheckCallText($"ed_39901_revive_fc_1000_{pick}");
            CheckCallText($"ed_39901_revive_ef_1000_{pick}");
        }
        CheckCallText("ed_39901_revive_fc_2130_0");
        for (int line = 0; line < 4; line++) CheckCallText($"ed_39901_revive_fc_2130_1_{line}");
        for (int line = 0; line < 3; line++) CheckCallText($"ed_39901_revive_ef_2130_0_{line}");
        for (int line = 0; line < 4; line++) CheckCallText($"ed_39901_revive_ef_2130_1_{line}");
        // 39901 L189–307 call openings, 3-round drill/wash narration & helpers, closings, and end lines.
        CheckPulseText("ed_39901_call_master");
        for (int opening = 0; opening < 3; opening++)
        for (int line = 0; line < opening + 2; line++)
            CheckCallText($"ed_39901_call_open{opening}_{line}");
        for (int roll = 0; roll < 10; roll++)
        {
            CheckCallText($"ed_39901_call_drill_{roll}");
            CheckCallText($"ed_39901_call_dv2_{roll}");
            CheckCallText($"ed_39901_call_dv3_{roll}");
            CheckCallText($"ed_39901_call_wash_{roll}");
            CheckCallText($"ed_39901_call_bw0_{roll}");
        }
        for (int close = 0; close < 3; close++)
        for (int line = 0; line < 3; line++)
            CheckCallText($"ed_39901_call_close{close}_{line}");
        for (int line = 0; line < 3; line++)
            CheckCallText($"ed_39901_call_end_{line}");
        void CheckCallText(string key)
        {
            used.Add(key);
            foreach (string language in new[] { "en-us", "zh-cn" })
            {
                string text = (string)loc[language][key];
                Assert.IsNotEmpty(text, key);
                StringAssert.DoesNotContain("$", text.Replace("$receiver.firstname$", "").Replace("$master.firstname$", ""), key);
                StringAssert.IsMatch(@"^(?:[^\[\]{}|]|\{[^{}|]*(?:\|[^{}|]*)+\})+$", text, key);
            }
        }
        // 39903 L380–551, 621 openings and helpers (_2130_TXT p0–6, _TXT p0–3, RAND_FALL_TXT p3).
        for (int tier = 0; tier < 3; tier++)
        for (int opening = 0; opening < 3; opening++)
        {
            int count = (tier == 0 && opening == 2) || (tier == 2 && opening != 0) ? 4 : 3;
            for (int line = 0; line < count; line++) CheckPulseText($"ed_39903_counter_p{tier}_{opening}_{line}");
        }
        for (int tier = 0; tier < 2; tier++)
        for (int opening = 0; opening < 3; opening++)
        for (int line = 0; line < 3; line++) CheckCounterGenericText($"ed_39903_counter_g{tier}_{opening}_{line}");
        for (int pattern = 0; pattern < 7; pattern++)
        for (int roll = 0; roll < 10; roll++) CheckPulseText($"ed_39903_counter_2130_p{pattern}_{roll}");
        for (int pattern = 0; pattern < 4; pattern++)
        for (int roll = 0; roll < 10; roll++) CheckPulseText($"ed_39903_counter_txt_p{pattern}_{roll}");
        for (int roll = 0; roll < 20; roll++) CheckPulseText($"ed_39903_counter_fall3_{roll}");
        void CheckCounterGenericText(string key)
        {
            used.Add(key);
            foreach (string language in new[] { "en-us", "zh-cn" })
            {
                string text = (string)loc[language][key];
                Assert.IsNotEmpty(text, key);
                StringAssert.DoesNotContain("$", text.Replace("$receiver.firstname$", ""), key);
            }
        }
        // 39903 L552–652 counter_weak openings, closings and helpers (_TXT p4–7, RAND_FALL_TXT p0/1/4/5).
        CheckPulseText("ed_39903_counter_weak_master");
        for (int tier = 0; tier < 2; tier++)
        {
            for (int opening = 0; opening < 3; opening++)
            {
                int count = opening == 1 ? 3 : opening == 0 ? 2 : 1;
                for (int line = 0; line < count; line++)
                    CheckCounterWeakText($"ed_39903_counter_weak_g{tier}_{opening}_{line}");
            }
            for (int line = 0; line < 2; line++)
                CheckCounterWeakText($"ed_39903_counter_weak_c{tier}_{line}");
        }
        for (int pattern = 4; pattern <= 7; pattern++)
        for (int roll = 0; roll < 10; roll++) CheckPulseText($"ed_39903_counter_weak_txt_p{pattern}_{roll}");
        foreach (int pattern in new[] { 0, 1, 4, 5 })
        for (int roll = 0; roll < 20; roll++) CheckPulseText($"ed_39903_counter_weak_fall{pattern}_{roll}");
        void CheckCounterWeakText(string key)
        {
            used.Add(key);
            foreach (string language in new[] { "en-us", "zh-cn" })
            {
                string text = (string)loc[language][key];
                Assert.IsNotEmpty(text, key);
                StringAssert.DoesNotContain("$", text.Replace("$receiver.firstname$", "").Replace("$master.firstname$", ""), key);
            }
        }
        int[][] legatia = { new[] { 4,4,4 }, new[] { 4,4,5 }, new[] { 4,4,5 }, new[] { 6,5,6,6 } };
        for (int tier = 0; tier < legatia.Length; tier++)
        for (int arm = 0; arm < legatia[tier].Length; arm++)
        for (int i = 0; i < legatia[tier][arm]; i++) CheckPulseText($"ed_39903_leg_open{tier}_{arm}_{i}");
        for (int p = 0; p < 10; p++)
        for (int i = 0; i < 10; i++) CheckPulseText($"ed_39903_leg_p{p}_{i}");
        // 39903 L348–378 (59792 Trudea) and _59792_TXT patterns 0–2.
        for (int pattern = 0; pattern < 3; pattern++)
        {
            for (int line = 0; line < 3; line++) CheckPulseText($"ed_39903_pulse_open{pattern}_{line}");
            for (int roll = 0; roll < 10; roll++) CheckPulseText($"ed_39903_pulse_p{pattern}_{roll}");
        }
        // 39903 L315–346 and _59791_TXT patterns 0–2. No silent draws in these pools.
        for (int pattern = 0; pattern < 3; pattern++)
        {
            for (int line = 0; line < 3; line++) CheckPulseText($"ed_39903_pulse_v_open{pattern}_{line}");
            for (int roll = 0; roll < 10; roll++) CheckPulseText($"ed_39903_pulse_v_p{pattern}_{roll}");
        }
        void CheckPulseText(string key)
        {
            used.Add(key);
            foreach (string language in new[] { "en-us", "zh-cn" })
            {
                string text = (string)loc[language][key];
                Assert.IsNotEmpty(text, key);
                StringAssert.DoesNotContain("$", text, key);
            }
        }
        // 39902 L197–319 call openings, saw/wash pools, closings, end_2 and L455–496 host_end openings.
        for (int opening = 0; opening < 3; opening++)
        for (int line = 0; line < opening + 2; line++) CheckCounterWeakText($"ed_39902_call_open{opening}_{line}");
        for (int roll = 0; roll < 10; roll++)
        {
            CheckCounterWeakText($"ed_39902_call_saw_{roll}");
            CheckCounterWeakText($"ed_39902_call_wash_{roll}");
        }
        for (int closing = 0; closing < 3; closing++)
        for (int line = 0; line < 3; line++) CheckCounterWeakText($"ed_39902_call_close{closing}_{line}");
        CheckCounterWeakText("ed_39902_call_end_2");
        for (int open = 0; open < 3; open++) CheckCounterWeakText($"ed_39902_host_end_open{open}");
        // 39904 L242–285 defeated openings, ORGASMLASER_TXT p3 and closings.
        for (int i = 0; i < 3; i++)
        for (int line = 0; line < 3; line++)
        {
            CheckCounterWeakText($"ed_39904_defeated_open{i}_{line}");
            CheckCounterWeakText($"ed_39904_defeated_close{i}_{line}");
        }
        for (int roll = 0; roll < 10; roll++) CheckPulseText($"ed_39904_defeated_p3_{roll}");
        // 39906 L282–361 defeated openings/rape/beg/closings and host_end FEMALEDOG_TXT pools.
        for (int i = 0; i < 3; i++)
        for (int line = 0; line < 3; line++)
        {
            CheckCounterWeakText($"ed_39906_defeated_open{i}_{line}");
            CheckCounterWeakText($"ed_39906_defeated_close{i}_{line}");
        }
        for (int p = 0; p < 3; p++)
        for (int roll = 0; roll < 10; roll++) CheckPulseText($"ed_39906_defeated_rape{p}_{roll}");
        for (int roll = 0; roll < 20; roll++) CheckPulseText($"ed_39906_defeated_beg_{roll}");
        for (int roll = 0; roll < 10; roll++)
        {
            CheckPulseText($"ed_39906_host_end_dog0_{roll}");
            CheckPulseText($"ed_39906_host_end_dog1_{roll}");
            CheckPulseText($"ed_39906_host_end_dog4_{roll}");
        }
        for (int roll = 3; roll < 10; roll++)
        {
            CheckPulseText($"ed_39906_host_end_dog2_{roll}");
            CheckPulseText($"ed_39906_host_end_dog3_{roll}");
        }
        foreach (string key in RestoreNarrationKeys()) CheckCounterWeakText(key);
        // 39907 (guard, conv, host_end), 39908 (conv, defeated, host_end), 39909 (conv, host_end), 39911 (conv) + shared bw/conv pools.
        CheckCounterWeakText("ed_mm_bw_start");
        for (int i = 0; i < 4; i++) CheckCounterWeakText($"ed_mm_bw_nar{i}");
        for (int p = 0; p < 5; p++)
        for (int r = 0; r < 10; r++) CheckCounterWeakText($"ed_mm_bw{p}_{r}");
        CheckCounterWeakText("ed_mm_conv_open0_1"); CheckCounterWeakText("ed_mm_conv_open0_2");
        for (int o = 1; o <= 2; o++)
        for (int l = 0; l < 3; l++) CheckCounterWeakText($"ed_mm_conv_open{o}_{l}");
        for (int o = 0; o < 3; o++)
        for (int l = 0; l < 3; l++)
        {
            CheckCounterWeakText($"ed_39907_guard_open{o}_{l}");
            CheckCounterWeakText($"ed_39907_guard_close{o}_{l}");
            CheckCounterWeakText($"ed_39907_conv_close{o}_{l}");
            CheckCounterWeakText($"ed_39909_conv_close{o}_{l}");
            CheckCounterWeakText($"ed_39908_conv_gen_close{o}_{l}");
            CheckCounterWeakText($"ed_39908_defeated_open{o}_{l}");
            CheckCounterWeakText($"ed_39908_defeated_close{o}_{l}");
        }
        for (int m = 0; m < 3; m++) CheckCounterWeakText($"ed_39907_guard_m{m}");
        foreach (string k in new[] { "ed_39907_guard_salute", "ed_39907_conv_open0_0", "ed_39907_conv_salute",
            "ed_39907_host_end_open0", "ed_39907_host_end_open1", "ed_39907_host_end_close0",
            "ed_39909_conv_open0_0", "ed_39909_conv_salute", "ed_39911_conv_open0_0", "ed_39911_conv_salute",
            "ed_39908_conv_gen_salute", "ed_39908_host_end_ss_open",
            "ed_39908_host_end_ss_a_0", "ed_39908_host_end_ss_a_5",
            "ed_39908_host_end_ss_b_0", "ed_39908_host_end_ss_b_1", "ed_39908_host_end_ss_b_6" })
            CheckCounterWeakText(k);
        for (int p = 0; p < 7; p++)
        for (int r = 0; r < 10; r++) CheckCounterWeakText($"ed_39907_host_end_maid{p}_{r}");
        for (int i = 0; i < 5; i++) CheckCounterWeakText($"ed_39909_host_end_open{i}");
        for (int p = 0; p < 5; p++)
        for (int r = 0; r < 10; r++) CheckCounterWeakText($"ed_39909_host_end_eng{p}_{r}");
        foreach (string ch in new[] { "2000", "2001" })
        {
            for (int o = 0; o < 3; o++)
            for (int l = 0; l < (o == 1 ? 5 : 4); l++) CheckCounterWeakText($"ed_39908_conv_{ch}_open{o}_{l}");
            for (int c = 0; c < 4; c++)
            for (int v = 0; v < 5; v++) CheckCounterWeakText($"ed_39908_conv_{ch}_v{c}_{v}");
            for (int v = 5; v <= 7; v++) CheckCounterWeakText($"ed_39908_conv_{ch}_vshared_{v}");
            for (int o = 0; o < 3; o++)
            for (int l = 0; l < 4; l++) CheckCounterWeakText($"ed_39908_conv_{ch}_close{o}_{l}");
            CheckCounterWeakText($"ed_39908_conv_{ch}_salute");
        }
        for (int r = 0; r < 10; r++)
        {
            CheckCounterWeakText($"ed_39908_defeated_a_{r}");
            CheckCounterWeakText($"ed_39908_defeated_b_{r}");
            CheckCounterWeakText($"ed_39908_defeated_v_{r}");
            CheckCounterWeakText($"ed_39908_host_end_gen_a_{r}");
            CheckCounterWeakText($"ed_39908_host_end_gen_b_{r}");
            CheckCounterWeakText($"ed_39908_host_end_v_2000_{r}");
            CheckCounterWeakText($"ed_39908_host_end_v_2001_{r}");
            CheckCounterWeakText($"ed_39908_host_end_v_gen_{r}");
        }
        // JP 39910. Only the selector sees the source pools behind these event entries.
        void TowPool(string name, int count, int first = 0)
        {
            for (int i = first; i < first + count; i++) CheckCounterWeakText($"ed_39910_tow_{name}_{i}");
        }
        for (int arm = 0; arm < 6; arm++)
        {
            if (arm < 3) TowPool("open" + arm, arm == 0 ? 2 : 3);
            TowPool("scene" + arm, arm == 0 ? 10 : arm <= 2 ? 6 : 4);
            TowPool("thought" + arm, 5);
        }
        TowPool("voice", 10);
        TowPool("gulp", 5);
        TowPool("inner", 5, 5);
        TowPool("remodel", 10);
        TowPool("fixed", 5, 5);
        CollectionAssert.AreEquivalent(((JObject)loc["zh-cn"]).Properties().Select(p => p.Name), used);
        var laser = events.Single(e => (string)e["ID"] == "EraDuel_39904_laser");
        var branches = laser.SelectTokens("$.events[*].options[*].apSegmentLines").ToArray();
        Assert.AreEqual(2, branches.Length);
        Assert.AreEqual(3, branches[1].Count());
        Assert.AreEqual(4, branches[0].Count());
        Assert.IsTrue(branches.All(b => b.Values<string>().All(string.IsNullOrEmpty)));
        var laserNodes = laser["events"].ToDictionary(t => (string)t["label"]);
        CollectionAssert.AreEqual(new[] { "appendStringEquals", "mmLaserPrimera", "1" },
            laserNodes["start_s1"]["options"][0]["self_chara_conditions"][0]["parameters"].Values<string>());
        Assert.AreEqual("ed_39904_laser_L195", (string)laserNodes["primera"]["line"]);
        Assert.IsTrue((bool)laserNodes["start_s1_pick0"]["options"][0]["apSilent"]);
        Assert.AreEqual("primera", (string)laserNodes["start_s1_pick0"]["options"][0]["apSuccessLabel"]);
        Assert.IsTrue((bool)laserNodes["start_s1_pick1"]["options"][0]["apSilent"]);
        Assert.AreEqual("laserRoll", (string)laserNodes["start_s1_pick1"]["options"][0]["apSuccessLabel"]);
        foreach (var (label, count, next) in new[] { ("voice", 20, "flush_pick0"), ("laserA", 30, "laserB"),
            ("laserB", 10, "laserC"), ("laserC", 10, "flush_pick1") })
        {
            Assert.AreEqual(count, laserNodes[label]["options"].Count());
            for (int i = 0; i < count; i++)
                Assert.AreEqual(next, (string)laserNodes[label + i]["nextEntryLabel"]);
        }
        Assert.AreEqual(3, laserNodes["laserRoll"]["options"].Count());

        // Removing numeric deltas must not consume the climax announcement.
        // The block releases the deltas after the last segment.
        var log = new ExperienceLog();
        var totals = new ExperienceLog();
        for (int i = 0; i < 3; i++)
        {
            log.AppendClimaxMSG(0, "C");
            log.AddExperience(0, "experience_sex_C_climax", 1);
            log.TransferNumericTo(totals);
            Assert.AreEqual("C", log.PrintContent_Climax());
            Assert.IsFalse(totals.HasNonNumericMessages);
            log.Clear();
        }
        var counts = (SortedDictionary<int, Dictionary<string, float>>)typeof(ExperienceLog)
            .GetField("ExpLog", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(totals);
        Assert.AreEqual(3f, counts[0]["experience_sex_C_climax"]);
    }

    [Test]
    public void MachineEffectsRespectStatusCapsAndExistingValues()
    {
        var previous = scr_System_Serializer.current;
        var random = UnityEngine.Random.state;
        var host = new GameObject("MadMachine status fixture");
        host.SetActive(false);
        try
        {
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList = new MasterList();
            var parser = Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings
                { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Auto });
            master.Status = Read("PawnDefs/Chara_Status_Sex.json")["Status"].ToObject<Index_Status>(parser);
            var data = Read("COM_Defs/COM_sex/COM_MadMachine_nsfw.json");
            master.BodyPartBases = data["BodyPartBases"].ToObject<Index_BodyPartBase>(parser);
            var messages = new List<string>();
            master.Status.RegisterAllID(messages);
            master.BodyPartBases.RegisterAllID(messages);
            foreach (var tool in data["BodyPartBases"]["BodyInternal_Base"])
            {
                var part = new BodyInternal_Instance();
                Assert.IsTrue(part.InitializeArtificial((string)tool["id"], -1));
                Assert.IsTrue(part.IsArtificial);
            }
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            var apply = typeof(COM_MadMachine).GetMethod("ApplyAphrodisiac", flags);
            const string drug = "chara_status_aphrodisiac";
            foreach (int initial in new[] { 0, 40, 100, 150 })
            {
                var stats = new StatsManager();
                if (initial > 0) stats.SetStatusSeverity(drug, initial);
                for (int i = 0; i < 15; i++) apply.Invoke(null, new object[] { stats });
                var status = stats.FindStatusByExactID(drug);
                Assert.AreEqual(Math.Max(100, initial), status.Severity);
                Assert.AreEqual(status.BaseRef.variants.Count - 1, status.SeverityIndex);
            }
            var gain = typeof(COM_MadMachine).GetMethod("LaserGain", flags);
            foreach (char channel in "CVABM")
            {
                var stats = new StatsManager();
                string key = "chara_status_sex_" + channel;
                float Gain() => (float)gain.Invoke(null, new object[] { stats, key });
                Assert.AreEqual(100f, Gain());
                stats.SetStatusSeverity(key, 37f);
                Assert.AreEqual(63f, Gain());
                stats.SetStatusSeverity(key, 100f);
                Assert.AreEqual(0f, Gain());
                stats.SetStatusSeverity(key, 35f);
                stats.SetStatusSeverity("chara_status_climaxing", 1f);
                Assert.AreEqual(0f, Gain());
            }
        }
        finally
        {
            scr_System_Serializer.current = previous;
            UnityEngine.Random.state = random;
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void GenericMaterialEligibilityRequiresDefinedParticipant()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var prior = scr_System_CampaignManager.current;
        var host = new GameObject("Material pair roster");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        try
        {
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(campaign, actors);
            Character_Trainable Actor(int id, bool temporary)
            {
                var actor = ScriptableObject.CreateInstance<Character_Trainable>();
                actors.Add(id, actor);
                typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, id);
                actor.isTemporaryActor = temporary;
                return actor;
            }
            var first = Actor(41, false);
            var second = Actor(42, false);
            var source = Actor(43, true);
            var target = Actor(44, true);
            var copy = Actor(45, true);
            var roster = new MistEra.Duels.EraDuelRoster();
            roster.BindDuelist(1, first.RefID);
            roster.IsolatePractice(_ => copy);
            var identity = typeof(Character_Trainable).GetField("DuelIdentity", fields);
            var gate = typeof(EraDuelEvents).GetMethod("Eligible", BindingFlags.NonPublic | BindingFlags.Static);
            bool MailfactorEligible(Character_Trainable wearer)
            {
                var scopes = new Dictionary<string, List<Character_Trainable>> {
                    ["duelSource"] = new List<Character_Trainable> { first },
                    ["duelTargets"] = new List<Character_Trainable> { wearer }
                };
                return (bool)gate.Invoke(null, new object[] { 39669, "hijack", scopes, roster });
            }
            Assert.IsFalse(MailfactorEligible(target), "The device cannot qualify a generated wearer.");
            Assert.IsTrue(MailfactorEligible(second));
            Assert.IsTrue(MailfactorEligible(copy));
            foreach (var trigger in new[] { "mat_generic_ff", "mat_generic_mf", "mat_generic_mm" })
            {
                bool Eligible(Character_Trainable from, Character_Trainable to)
                {
                    var scopes = new Dictionary<string, List<Character_Trainable>> {
                        ["duelSource"] = new List<Character_Trainable> { from },
                        ["duelTargets"] = new List<Character_Trainable> { to },
                        ["duelOwner"] = new List<Character_Trainable> { second }
                    };
                    return (bool)gate.Invoke(null, new object[] { 0, trigger, scopes, roster });
                }
                Assert.IsFalse(Eligible(source, target), trigger);
                Assert.IsTrue(Eligible(first, target), trigger);
                Assert.IsTrue(Eligible(source, second), trigger);
                Assert.IsTrue(Eligible(first, second), trigger);
                Assert.IsTrue(Eligible(copy, target), trigger);
                identity.SetValue(target, copy);
                Assert.IsTrue(Eligible(source, target), trigger);
                identity.SetValue(target, null);
            }
        }
        finally
        {
            scr_System_CampaignManager.current = prior;
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void AnusphereEligibilityUsesEachRepresentedParticipant()
    {
        var source = ScriptableObject.CreateInstance<Character_Trainable>();
        var wearer = ScriptableObject.CreateInstance<Character_Trainable>();
        var opponent = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            source.isTemporaryActor = wearer.isTemporaryActor = true;
            var scopes = new Dictionary<string, List<Character_Trainable>>
            {
                ["duelSource"] = new List<Character_Trainable> { source },
                ["duelTargets"] = new List<Character_Trainable> { wearer },
                ["duelOpponent"] = new List<Character_Trainable> { opponent }
            };
            var gate = typeof(EraDuelEvents).GetMethod("Eligible", BindingFlags.NonPublic | BindingFlags.Static);
            bool Can(int id, string trigger) => (bool)gate.Invoke(null, new object[] { id, trigger, scopes, null });
            Assert.IsFalse(Can(59554, "stage2"), "A bystander cannot qualify the pair.");
            Assert.IsTrue(Can(59554, "stage2_opponent"));
            Assert.IsFalse(Can(59554, "stage8_opponent"), "Defined participants still need the required anatomy.");
            scopes["duelSource"][0] = opponent;
            Assert.IsFalse(Can(59554, "stage8_opponent"), "Pilica cannot act on the same represented identity.");
            scopes["duelSource"][0] = source;
            Assert.IsTrue(Can(99550, "wind"));
            Assert.IsTrue(Can(79551, "battle_opponent"));
            Assert.IsFalse(Can(79551, "battle"));
            source.isTemporaryActor = false;
            Assert.IsTrue(Can(59554, "stage2"));
            Assert.IsFalse(Can(59554, "stage3"));
            Assert.IsFalse(Can(199551, "burst"));
            Assert.IsFalse(Can(39551, "tail_replace"));
            typeof(Character_Trainable).GetField("DuelIdentity", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(wearer, source);
            Assert.IsFalse(Can(59554, "stage2"), "A projected copy cannot pair with itself.");
            Assert.IsTrue(Can(39552, "tail_release"));
            Assert.IsTrue(Can(39553, "tail_level"));
            Assert.IsTrue(Can(199551, "attack_expand"));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(source);
            UnityEngine.Object.DestroyImmediate(wearer);
            UnityEngine.Object.DestroyImmediate(opponent);
        }
    }

    [Test]
    public void AnusphereTriggersAndBudgets()
    {
        var path = EraDuelEventsDir();
        var events = JObject.Parse(File.ReadAllText(Path.Combine(path, "EraAnusphere_Events.json")))["Events"]["list"]
            .ToDictionary(e => (string)e["ID"]);
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(path, "EraAnusphere_Events_loc.json")))["Dictionary"]["Entries"];
        var expected = new Dictionary<int, string[]> {
            [39551] = new[] { "tail_fit", "tail_release", "tail_replace" },
            [39552] = new[] { "tail_fit", "tail_release" },
            [39553] = new[] { "tail_fit", "tail_release", "tail_replace", "tail_level" },
            [59554] = Enumerable.Range(1, 10).Select(n => "stage" + n).Concat(new[] { "finish" })
                .SelectMany(s => new[] { s, s + "_opponent" }).ToArray(),
            [79551] = new[] { "battle", "battle_opponent", "battle_self" },
            [99550] = new[] { "wind", "rewrite", "rewrite_repeat" },
            [199551] = new[] { "expand", "burst", "attack_expand", "attack_burst" }
        };
        Assert.AreEqual(expected.Values.Sum(t => t.Length), events.Count);
        Assert.IsTrue(events.ContainsKey("EraDuel_59554_stage5"));
        Assert.IsTrue(events.ContainsKey("EraDuel_59554_stage5_opponent"));
        foreach (var pair in expected)
        foreach (string trigger in pair.Value)
        {
            string id = $"EraDuel_{pair.Key}_{trigger}";
            var ev = events[id];
            var scopes = MapEventRefScopes(ev);
            Assert.AreEqual(trigger.EndsWith("_opponent", StringComparison.Ordinal) || pair.Key == 99550
                ? "duelOpponent" : "duelTargets", scopes["receiver"], id);
            if (pair.Key == 59554 && trigger.Split('_')[0] is "stage2" or "stage6" or "stage8" or "stage9")
                Assert.AreEqual("duelSource", scopes["doer"], id);
            AssertDuelNotifyMatchesComPolarity($"duel:{pair.Key}:{trigger}", pair.Key, 59556, _ => 1);
            foreach (var op in ev.SelectTokens("$.events[*].options[*]").Where(o => o["apPreviews"] != null))
            {
                int expectedSegments = pair.Key == 199551 ? 5 : 4;
                Assert.AreEqual(expectedSegments * 3, (int)op["apPreviews"][0]["repeat"], id);
                Assert.AreEqual(expectedSegments, op["apSegmentLines"].Count(), id);
                foreach (string line in op["apSegmentLines"].Values<string>().Where(s => !string.IsNullOrEmpty(s)))
                foreach (string language in new[] { "en-us", "zh-cn" })
                    Assert.IsNotEmpty((string)loc[language][line], line);
            }
        }
        var method = typeof(EraDuelEvents).GetMethod("AnusphereSegments", BindingFlags.NonPublic | BindingFlags.Static);
        int Count(string action, int copies) => (int)method.Invoke(null, new object[] { action, copies });
        CollectionAssert.AreEqual(new[] { 0, 4, 5, 5 }, Enumerable.Range(0, 4).Select(n => Count("expand", n)));
        CollectionAssert.AreEqual(new[] { 0, 3, 4, 5 }, Enumerable.Range(0, 4).Select(n => Count("attack_burst", n)));
    }

    [Test]
    public void AnusphereWindProgression()
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var check = typeof(EraDuelEvents).GetMethod("WindRaisesRank", flags);
        var rounds = typeof(EraDuelEvents).GetMethod("WindExtraRounds", flags);
        bool Raise(int rank, int count, bool first = false) => (bool)check.Invoke(null, new object[] { rank, count, first });
        int Extra(int rank, int count) => (int)rounds.Invoke(null, new object[] { rank, count });
        int[] thresholds = { 0, 1, 2, 5, 7, 9 };
        for (int rank = 0; rank < thresholds.Length; rank++)
        {
            Assert.IsTrue(Raise(rank, thresholds[rank]));
            if (rank > 0) Assert.IsFalse(Raise(rank, thresholds[rank] - 1));
        }
        Assert.IsTrue(Raise(3, 0, true));
        Assert.IsFalse(Raise(6, 10));
        Assert.AreEqual(0, Extra(4, 2));
        Assert.AreEqual(3, Extra(5, 0));
        Assert.AreEqual(7, Extra(5, 2));
    }

    [Test]
    public void MachineEligibilityUsesRepresentedCharacterBeforeNarration()
    {
        var body = ScriptableObject.CreateInstance<Character_Trainable>();
        var resident = ScriptableObject.CreateInstance<Character_Trainable>();
        var machine = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            machine.isTemporaryActor = body.isTemporaryActor = true;
            var identity = typeof(Character_Trainable).GetField("DuelIdentity", BindingFlags.NonPublic | BindingFlags.Instance);
            var scopes = new Dictionary<string, List<Character_Trainable>> {
                ["duelTargets"] = new List<Character_Trainable> { body },
                ["duelSource"] = new List<Character_Trainable> { machine },
                ["duelOpponent"] = new List<Character_Trainable> { resident }
            };
            var gate = typeof(EraDuelEvents).GetMethod("Eligible", BindingFlags.NonPublic | BindingFlags.Static);
            bool Eligible(int id, string trigger) => (bool)gate.Invoke(null, new object[] { id, trigger, scopes, null });
            Assert.IsFalse(Eligible(39904, "laser"));
            Assert.IsFalse(Eligible(39901, "call"));
            Assert.IsFalse(Eligible(39901, "revive"));
            Assert.IsFalse(Eligible(39901, "host_end"));
            Assert.IsFalse(Eligible(39903, "counter"));
            Assert.IsFalse(Eligible(39903, "counter_weak"));
            Assert.IsFalse(Eligible(39903, "pulse"));
            Assert.IsFalse(Eligible(39903, "pulse_v"));
            Assert.IsFalse(Eligible(0, "aphrodisiac_counter"));
            Assert.IsFalse(Eligible(39913, "avatar"));
            identity.SetValue(body, resident);
            Assert.IsTrue(Eligible(39904, "laser"));
            Assert.IsTrue(Eligible(39901, "call"));
            Assert.IsTrue(Eligible(39901, "revive"));
            Assert.IsTrue(Eligible(39901, "host_end"));
            Assert.IsTrue(Eligible(39903, "counter"));
            Assert.IsTrue(Eligible(39903, "counter_weak"));
            Assert.IsTrue(Eligible(39903, "pulse"));
            Assert.IsTrue(Eligible(39903, "pulse_v"));
            Assert.IsTrue(Eligible(0, "arousal_set"));
            identity.SetValue(machine, resident);
            Assert.IsTrue(Eligible(39913, "avatar"));
            identity.SetValue(body, null);
            Assert.IsFalse(Eligible(39905, "provoke"));
            scopes.Remove("duelTargets");
            Assert.IsFalse(Eligible(39903, "pulse_v"));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(body);
            UnityEngine.Object.DestroyImmediate(machine);
            UnityEngine.Object.DestroyImmediate(resident);
        }
    }

    [Test]
    public void SlavelswarmUsesPairedCapturesAndIndependentMist()
    {
        var list = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(),
            "EraSlavelswarm_Events.json")))["Events"]["list"];
        Assert.AreEqual(12, list.Count());
        var commands = Read("COM_Defs/COM_sex/COM_EraDuel_nsfw.json")["COMs"]["list"];
        foreach (var ev in list)
        {
            string id = (string)ev["ID"];
            bool boss = id.EndsWith("_capture", StringComparison.Ordinal);
            var entries = ev["events"].ToDictionary(n => (string)n["label"]);
            foreach (var option in ev.SelectTokens("$.events[*].options[*]").Where(o => o["apPreviews"] != null))
            {
                Assert.AreEqual(boss ? 4 : 2, option["apSegmentLines"].Count(), id);
                Assert.IsTrue(option["apSegmentLines"].All(line => (string)line == ""), id);
                Assert.AreEqual(boss ? 12 : 6, (int)option["apPreviews"].Single()["repeat"], id);
            }
            Assert.IsTrue((bool)entries["finish"]["isLast"], id);
            if (!boss)
            {
                var startOpts = entries["start"]["options"];
                Assert.IsTrue((bool)startOpts[0]["apSilent"], id);
                Assert.AreEqual("desc", (string)startOpts[0]["apSuccessLabel"], id);
                Assert.AreEqual("desc_fail", (string)startOpts[0]["apFailureLabel"], id);
                Assert.AreEqual("desc_fail", (string)startOpts[1]["Results"][0]["arguments"][1], id);
                Assert.AreEqual("start", (string)entries["desc"]["UISpec"]["portraitFromAP"], id);
                Assert.AreEqual("completed", (string)entries["desc"]["nextEntryLabel"], id);
                Assert.AreEqual("finish", (string)entries["desc_fail"]["nextEntryLabel"], id);
                continue;
            }
            var options = entries["ap_capture"]["options"];
            foreach (var actionOption in options.Where(o => o["apPreviews"] != null))
            {
                Assert.IsTrue((bool)actionOption["apSilent"], id);
                Assert.AreEqual("opening", (string)actionOption["apSuccessLabel"], id);
                Assert.AreEqual("opening_failed", (string)actionOption["apFailureLabel"], id);
            }
            Assert.AreEqual("ap_capture", (string)entries["opening"]["UISpec"]["portraitFromAP"], id);
            Assert.AreEqual("ap_poison", (string)entries["opening"]["nextEntryLabel"], id);
            Assert.AreEqual("capture_failed", (string)entries["opening_failed"]["nextEntryLabel"], id);
            var failed = entries["capture_failed"]["options"];
            Assert.AreEqual("finish", (string)failed[0]["Results"][0]["arguments"][1], id);
            Assert.AreEqual("mist", (string)failed[1]["Results"][0]["arguments"][1], id);
            Assert.AreEqual("ap_poison", (string)failed[1]["Results"][1]["arguments"][1], id);
            var pair = options[0]["apPreviews"][0];
            Assert.AreEqual("partner", (string)pair["doer"], id);
            Assert.AreEqual("receiver", (string)pair["receiver"], id);
            Assert.AreEqual("duelSource", MapEventRefScopes(ev)["partner"], id);
            Assert.AreEqual("mist", (string)entries["start"]["options"][0]["self_chara_conditions"][0]["parameters"][2], id);
            var poison = entries["ap_poison"]["options"];
            Assert.AreEqual("pair", (string)poison[0]["self_chara_conditions"][0]["parameters"][2], id);
            Assert.AreEqual("finish", (string)poison[0]["Results"][0]["arguments"][1], id);
            Assert.AreEqual("com_sex_eraduel_aphrodisiac_mist", (string)poison[1]["apPreviews"][0]["com"], id);
            if (id == "EraDuel_59565_capture")
            {
                Assert.AreEqual("com_sex_oral_kiss_tongue", (string)pair["com"]);
                var preview = pair.ToObject<EventAPPreview>();
                Assert.IsTrue(preview.ignoreRequireExisting, "The first segment has no ongoing base kiss.");
                Assert.IsFalse(preview.allowUpgrade, "The ERB requests the exact action on every attempt.");
            }
            if (id == "EraDuel_59567_capture")
            {
                Assert.AreEqual("duelMaster", MapEventRefScopes(ev)["master"]);
                Assert.AreEqual("com_sex_eraduel_paired_vore_sacrifice", (string)pair["com"]);
                Assert.AreEqual("com_sex_eraduel_vore_sacrifice", (string)options[1]["apPreviews"][0]["com"]);
                Assert.AreEqual("both", (string)options[1]["self_chara_conditions"][0]["parameters"][2]);
            }
            if (id != "EraDuel_59566_capture" && id != "EraDuel_59568_capture") continue;
            bool caress = id == "EraDuel_59566_capture";
            string command = "com_sex_eraduel_paired_" + (caress ? "caress" : "living_part");
            Assert.AreEqual(command, (string)pair["com"]);
            var definition = commands.Single(c => (string)c["ID"] == command);
            Assert.AreEqual("COM_EraDuelPair, Assembly-CSharp", (string)definition["$type"]);
            var action = definition.ToObject<COM_EraDuelPair>();
            Assert.AreEqual("CVABM", action.channels);
            Assert.AreEqual(caress ? 0f : 6f, action.pain);
            Assert.AreEqual(2.5f, action.strength);
        }
    }

    [Test]
    public void ExtraDeckModulesCheckTheRepresentedParticipantsOnly()
    {
        var prior = scr_System_CentralControl.current;
        var priorSerializer = scr_System_Serializer.current;
        var host = new GameObject("Duel eligibility");
        host.SetActive(false);
        var source = ScriptableObject.CreateInstance<Character_Trainable>();
        var target = ScriptableObject.CreateInstance<Character_Trainable>();
        var owner = ScriptableObject.CreateInstance<Character_Trainable>();
        var opponent = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_CentralControl.current._SafeMode = true;
            target.Appearance = Humanoid_GenderAppearance.Female;
            source.isTemporaryActor = target.isTemporaryActor = true;
            var scopes = new Dictionary<string, List<Character_Trainable>>
            {
                ["duelSource"] = new List<Character_Trainable> { source },
                ["duelTargets"] = new List<Character_Trainable> { target },
                ["duelOwner"] = new List<Character_Trainable> { owner },
                ["duelOpponent"] = new List<Character_Trainable> { opponent }
            };
            var gate = typeof(EraDuelEvents).GetMethod("Eligible", BindingFlags.NonPublic | BindingFlags.Static);
            bool Eligible(int id, string trigger) => (bool)gate.Invoke(null, new object[] { id, trigger, scopes, null });
            Assert.IsFalse(Eligible(39960, "transform"));
            Assert.IsTrue(Eligible(179556, "milk"));
            Assert.IsFalse(Eligible(179556, "interrupt"));
            Assert.IsFalse(Eligible(99555, "size"));
            Assert.IsFalse(Eligible(88005, "absorb"));
            Assert.IsTrue(Eligible(88010, "reveal"));
            Assert.IsFalse(Eligible(39891, "capture"));
            Assert.IsFalse(Eligible(79875, "chain"));
            Assert.IsFalse(Eligible(59869, "stride"));
            Assert.IsTrue(Eligible(59865, "capture"));
            Assert.IsFalse(Eligible(99730, "flip"));
            Assert.IsFalse(Eligible(99730, "take_oral"), "The owner's body has no penis.");
            Assert.IsTrue(Eligible(88001, "end"), "The defined partner qualifies the pair.");
            source.isTemporaryActor = false;
            Assert.IsTrue(Eligible(39891, "capture"));
            Assert.IsTrue(Eligible(79875, "chain"));
            Assert.IsFalse(Eligible(59565, "capture"), "A kiss needs two mouths.");
            var tags = typeof(Character_Body).GetField("_bodyTagCache", BindingFlags.Instance | BindingFlags.NonPublic);
            source.Body = new Character_Body();
            target.Body = new Character_Body();
            tags.SetValue(source.Body, new Dictionary<string, bool> { ["mouth"] = true });
            tags.SetValue(target.Body, new Dictionary<string, bool> { ["mouth"] = true, ["vagina"] = false });
            Assert.IsTrue(Eligible(59565, "capture"));
            owner.Body = new Character_Body();
            tags.SetValue(owner.Body, new Dictionary<string, bool> { ["penis"] = true });
            Assert.IsTrue(Eligible(51961, "equip"));
            Assert.IsFalse(Eligible(51961, "wrong"));
            Assert.IsFalse(Eligible(51965, "equip"));
            Assert.IsTrue(Eligible(42501, "serve"));
            Assert.IsFalse(Eligible(42501, "light"));
            Assert.IsFalse(Eligible(39772, "purge"), "A defined source cannot qualify an autonomous action.");
            owner.Body = null;
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            typeof(scr_System_Serializer).GetField("sensitivityClass_statusID_LookUp", fields)
                .SetValue(serializer, new Dictionary<string, string> { ["B"] = "test_b" });
            var organ = new BodyInternal_Instance();
            typeof(BodyInternal_Instance).GetField("basePointer", fields)
                .SetValue(organ, new BodyInternal_Base { sensitivityClassString = "B" });
            typeof(Character_Body).GetField("internals", fields)
                .SetValue(target.Body, new List<BodyInternal_Instance> { organ });
            string Stages(int id)
            {
                var args = new object[] { id, "capture", scopes, null, null };
                typeof(EraDuelEvents).GetMethod("ResolveEligibility", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, args);
                return (string)args[4];
            }
            scopes["duelMaster"] = scopes["duelOpponent"];
            foreach (int boss in new[] { 59565, 59566, 59567, 59568 })
            {
                Assert.AreEqual("pair", Stages(boss), "A defined source cannot qualify a solo action.");
                target.isTemporaryActor = false;
                Assert.AreEqual("both", Stages(boss));
                scopes["duelSource"][0] = target;
                Assert.AreEqual("mist", Stages(boss), "No self-pair.");
                scopes["duelSource"][0] = source;
                target.isTemporaryActor = source.isTemporaryActor = true;
                Assert.IsNull(Stages(boss));
                source.isTemporaryActor = false;
            }
            Assert.IsFalse(Eligible(59565, "poison"), "No standalone poison event.");
            Assert.IsFalse(Eligible(59771, "transform"));
            scopes["duelTargets"][0] = source;
            Assert.IsFalse(Eligible(79875, "chain"), "A single resident cannot be both actors.");
            Assert.IsTrue(Eligible(59771, "transform"));
            Assert.IsTrue(Eligible(59869, "stride"));
        }
        finally
        {
            scr_System_Serializer.current = priorSerializer;
            scr_System_CentralControl.current = prior;
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(source);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(owner);
            UnityEngine.Object.DestroyImmediate(opponent);
        }
    }

    [Test]
    public void DuelStatusesAffectOnlyOneCopyAndClearWithoutAdvancingTime()
    {
        var prior = scr_System_Time.current;
        var host = new GameObject("Duel status clock");
        host.SetActive(false);
        var a = ScriptableObject.CreateInstance<Character_Trainable>();
        var b = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            var append = typeof(Character_Trainable).GetMethod("AppendStatusTags", BindingFlags.NonPublic | BindingFlags.Instance);
            List<string> Tags(Character_Trainable c)
            {
                var tags = new List<string>();
                append.Invoke(c, new object[] { tags });
                return tags;
            }
            a.SetDuelPresentation(1 | 2 | 4, null);
            b.SetDuelPresentation(0, null);
            var effects = new[] { "timestop", "timestopped", "doll", "empty", "restrained", "mindcontrolled" };
            CollectionAssert.IsSubsetOf(effects, Tags(a));
            Assert.IsTrue(a.isTimeStopped && a.isTimeStoppedLoose && a.isRestrained && a.cannotRefuse);
            Assert.IsFalse(Tags(b).Intersect(effects).Any());
            a.SetDuelPresentation(0, null);
            Assert.IsFalse(Tags(a).Intersect(effects).Any());
            Assert.IsFalse(a.isTimeStopped || a.isTimeStoppedLoose || a.isRestrained);
        }
        finally
        {
            scr_System_Time.current = prior;
            UnityEngine.Object.DestroyImmediate(a);
            UnityEngine.Object.DestroyImmediate(b);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void EmptyDuelInventoryDefaultsToClothedAndUsesCardOutfitUntilNaked()
    {
        var alpha = new CardsDB.CardInfo { eraEquippedCardTags = new[] { "restrained", "goblin_captive" } };
        var form = new CardsDB.CardInfo { eraOutfitTags = new[] { "erotic", "jiangshi" }, eraStoredTags = new[] { "machine" } };
        List<string> providers = null;
        MistEra.Duels.EraCardTags.Add(ref providers, alpha.eraEquippedCardTags);
        MistEra.Duels.EraCardTags.Add(ref providers, new[] { "restrained", "shibari" });
        CollectionAssert.AreEquivalent(new[] { "erotic", "jiangshi", "restrained", "goblin_captive", "shibari", "no_panties" },
            MistEra.Duels.EraCardTags.Resolve(form, 1024, providers));
        CollectionAssert.AreEquivalent(new[] { "erotic", "no_panties" }, MistEra.Duels.EraCardTags.Resolve(null, 1024));
        CollectionAssert.AreEquivalent(new[] { "naked", "machine", "aroused", "restrained", "goblin_captive", "shibari" },
            MistEra.Duels.EraCardTags.Resolve(form, 8 | 16 | 32 | 1024, providers));
        CollectionAssert.AreEqual(new[] { "erotic", "jiangshi" }, MistEra.Duels.EraCardTags.Resolve(form, 0));
        Assert.IsNull(MistEra.Duels.EraCardTags.Resolve(alpha, 0));
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var manager = new PortraitManager(actor);
            var entries = new List<PortraitManager.GlobalHandlerEntry>
            {
                new PortraitManager.GlobalHandlerEntry { path = "costume", outfitTags = new List<string> { "jiangshi" } },
                new PortraitManager.GlobalHandlerEntry { path = "bare", outfitTags = new List<string> { "naked" } }
            };
            var add = typeof(PortraitManager).GetMethod("AddGlobalEquipmentTags", BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(List<string>), entries.GetType() }, null);
            List<string> Snapshot(int status, params string[] outfit)
            {
                actor.SetDuelPresentation(status, outfit);
                var tags = new List<string>();
                add.Invoke(manager, new object[] { tags, entries });
                return tags;
            }
            var bare = new PortraitManager.PortraitValidators { requireNaked = "torso" };
            CollectionAssert.AreEqual(new[] { "portrait_equipment_snapshot" }, Snapshot(0));
            Assert.IsTrue(ImageSpriteEquipSelector.AssumeNeutralClothing(actor));
            Assert.IsFalse(bare.Validate(actor));
            var dressed = Snapshot(0, "jiangshi");
            CollectionAssert.Contains(dressed, "portrait_equipment:costume:0");
            var naked = Snapshot(8, "jiangshi");
            CollectionAssert.Contains(naked, "naked");
            CollectionAssert.Contains(naked, "portrait_equipment:bare:1");
            CollectionAssert.DoesNotContain(naked, "portrait_equipment:costume:0");
            Assert.IsFalse(ImageSpriteEquipSelector.AssumeNeutralClothing(actor));
            Assert.IsTrue(bare.Validate(actor));
            CollectionAssert.AreEqual(naked, Snapshot(0, "naked"));
            CollectionAssert.AreEqual(dressed, Snapshot(0, "jiangshi"));
            // A board tile can request a different outfit without changing its source.
            var preview = typeof(PortraitManager).GetMethod("CardPreview", BindingFlags.Instance | BindingFlags.NonPublic);
            var plain = preview.Invoke(manager, new object[] { null });
            var plainTags = new List<string>();
            add.Invoke(plain, new object[] { plainTags, entries });
            CollectionAssert.Contains(plainTags, "portrait_card_clothed");
            CollectionAssert.DoesNotContain(plainTags, "jiangshi");
            var exposed = preview.Invoke(manager, new object[] { new[] { "naked" } });
            var exposedTags = new List<string>();
            add.Invoke(exposed, new object[] { exposedTags, entries });
            CollectionAssert.Contains(exposedTags, "portrait_equipment:bare:1");
            Assert.IsTrue(bare.Validate(actor, exposedTags));
            Assert.IsFalse(bare.Validate(actor, plainTags));
            var originalTags = new List<string>();
            add.Invoke(manager, new object[] { originalTags, entries });
            CollectionAssert.AreEqual(dressed, originalTags);
        }
        finally { UnityEngine.Object.DestroyImmediate(actor); }
    }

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
    public void SoloLaserLogsHalfFearAgainstPlayerWithoutRepeatingPrideLoss()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var host = new GameObject("Solo laser");
        host.SetActive(false);
        var campaign = scr_System_CampaignManager.current;
        var control = scr_System_CentralControl.current;
        var time = scr_System_Time.current;
        var language = typeof(LocalizeDictionary).GetProperty("Instance");
        var previousLanguage = LocalizeDictionary.Instance;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var previousCache = cache.GetValue(null);
        var actors = new Dictionary<int, Character_Trainable>();
        Character_Trainable Actor(int id, Character_Trainable identity = null)
        {
            var actor = actors[id] = ScriptableObject.CreateInstance<Character_Trainable>();
            typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, id);
            actor.isTemporaryActor = identity != null;
            typeof(Character_Trainable).GetField("DuelIdentity", fields).SetValue(actor, identity);
            actor.Relationships = new RelationshipManager();
            actor.Relationships.ReEstablishParent(actor);
            return actor;
        }
        try
        {
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(scr_System_CampaignManager.current, actors);
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_CentralControl.current._SafeMode = true;
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            cache.SetValue(null, new Dictionary<string, string>());
            language.SetValue(null, host.AddComponent<LocalizeDictionary>());
            var playerBody = Actor(503, Actor(0));
            var npc = Actor(42);
            var affected = Actor(504, npc);
            affected.Stats.DebugForceConscious = true;
            typeof(RelationshipManager).GetField("_currentAttitude", fields).SetValue(affected.Relationships, new Character_Attitude());
            var relation = new Character_Relationship { Manager = npc.Relationships };
            typeof(Character_Relationship).GetField("targetRefID", fields).SetValue(relation, 0);
            typeof(RelationshipManager).GetField("relationships", fields).SetValue(npc.Relationships,
                new Dictionary<int, Character_Relationship> { [0] = relation });
            var pride = typeof(RelationshipManager).GetField("pride", fields);
            var originalPride = pride.GetValue(affected.Relationships);
            var log = new ExperienceLog();
            CheckSoloLaserReaction(affected, playerBody, log);
            Assert.AreEqual(0.5f, relation.Fear_Base);
            var scores = (SortedDictionary<int, SortedDictionary<int, Dictionary<RelationshipScoreType, double>>>)
                typeof(ExperienceLog).GetField("RelationLog", fields).GetValue(log);
            Assert.AreEqual(0.5d, scores[42][0][RelationshipScoreType.Fear]);
            Assert.AreEqual(originalPride, pride.GetValue(affected.Relationships));
        }
        finally
        {
            scr_System_CampaignManager.current = campaign;
            scr_System_CentralControl.current = control;
            scr_System_Time.current = time;
            language.SetValue(null, previousLanguage);
            cache.SetValue(null, previousCache);
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    static void CheckSoloLaserReaction(Character_Trainable affected, Character_Trainable activator,
        ExperienceLog log)
    {
        var laser = Read("COM_Defs/COM_sex/COM_MadMachine_nsfw.json")["COMs"]["list"]
            .Single(c => (string)c["ID"] == "com_sex_madmachine_10").ToObject<COM_MadMachine>();
        var card = new TestEvent("EraDuel_39904_laser", EventTrigger.OnDuelEffect);
        card.Targets["duelOwner"] = new List<Character_Trainable> { activator };
        var ap = new ActionPackage_Sex();
        ap.DoerRefs.Add(affected.RefID);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(ActionPackage).GetField("targetCOMCache", flags).SetValue(ap, laser);
        typeof(EventUtility).GetMethod("ConfigureEventRequest", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { card, ap, true });
        var ep = new EvaluationPackage(affected, null, laser, ap) { DoerAttitude = Memory_Attitude.Neutral };
        typeof(ActionPackage).GetMethod("CheckDuelActivatorReaction", flags)
            .Invoke(ap, new object[] { ep, new MessageCollect { exp = log } });
        CollectionAssert.AreEqual(new[] { affected.RefID }, ap.actorRefs);
    }

    [Test]
    public void DuelActivatorReceivesOnlyHalfOfEligibleReaction()
    {
        const BindingFlags hidden = BindingFlags.NonPublic;
        var configure = typeof(EventUtility).GetMethod("ConfigureEventRequest", hidden | BindingFlags.Static);
        var target = typeof(ActionPackage).GetMethod("DuelReactionTarget", hidden | BindingFlags.Instance);
        var willingness = typeof(ActionPackage).GetProperty("WillingnessMaster", hidden | BindingFlags.Instance);
        var amount = typeof(RelationshipManager).GetMethod("ReactionAmount", hidden | BindingFlags.Static);
        float Delta(float value, bool indirect) => (float)amount.Invoke(null, new object[] { value, 0.25f, indirect });
        Assert.AreEqual(1.25f, Delta(1, false));
        Assert.AreEqual(0.5f, Delta(1, true));
        Assert.AreEqual(-0.125f, Delta(-0.25f, true));
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        var receiver = ScriptableObject.CreateInstance<Character_Trainable>();
        var controller = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var card = new TestEvent("EraDuel_39775_knight", EventTrigger.OnDuelEffect);
            var ap = new ActionPackage_Sex();
            object Reaction() => target.Invoke(ap, new object[] { actor, receiver });
            configure.Invoke(null, new object[] { card, ap, false });
            Assert.IsNull(Reaction());
            card.Targets["duelOwner"] = new List<Character_Trainable> { controller };
            foreach (int id in new[] { 0, 42 })
            {
                typeof(Character_Trainable).GetField("referenceID", hidden | BindingFlags.Instance).SetValue(controller, id);
                configure.Invoke(null, new object[] { card, ap, false });
                Assert.AreEqual(id, ap.masterRef);
                Assert.AreSame(controller, ap.Master);
                Assert.IsNull(willingness.GetValue(ap), "An explicit none requester must stay absent from attitude rolls");
                Assert.AreSame(controller, Reaction());
            }
            var scripted = new ActionPackage_Sex();
            typeof(ActionPackage).GetField("master_cached", hidden | BindingFlags.Instance).SetValue(scripted, actor);
            configure.Invoke(null, new object[] { card, scripted, false });
            Assert.AreSame(actor, willingness.GetValue(scripted));
            Assert.AreSame(controller, scripted.Master);
            typeof(ActionPackage).GetMethod("ClearDuelMaster", hidden | BindingFlags.Instance).Invoke(scripted, null);
            Assert.IsNull(target.Invoke(scripted, new object[] { actor, receiver }));
            Assert.IsNull(target.Invoke(ap, new object[] { actor, null }));
            ap.DoerRefs.Add(actor.RefID);
            Assert.AreSame(controller, target.Invoke(ap, new object[] { actor, null }));
            ap.DoerRefs.Add(receiver.RefID);
            Assert.IsNull(target.Invoke(ap, new object[] { actor, null }), "Group actions are not solo actions");
            ap.DoerRefs.Clear();
            ap.DoerRefs.Add(controller.RefID);
            Assert.IsNull(target.Invoke(ap, new object[] { controller, null }));
            Assert.IsNull(target.Invoke(ap, new object[] { controller, receiver }));
            Assert.IsNull(target.Invoke(ap, new object[] { actor, controller }));
            typeof(Character_Trainable).GetField("DuelIdentity", hidden | BindingFlags.Instance).SetValue(receiver, controller);
            Assert.IsNull(Reaction());
            var ordinary = new TestEvent("OtherEvent");
            ordinary.Targets["duelOwner"] = card.Targets["duelOwner"];
            var other = new ActionPackage_Sex { masterRef = 7 };
            configure.Invoke(null, new object[] { ordinary, other, false });
            Assert.AreEqual(7, other.masterRef);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(receiver);
            UnityEngine.Object.DestroyImmediate(controller);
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

        var interaction = new ActionPackage_Interaction();
        var command = typeof(ActionPackage).GetField("targetCOMID", flags);
        command.SetValue(interaction, "com_sniff_crotch");
        owner.SetValue(interaction, new TestEvent("EraDuel_79848_control", EventTrigger.OnDuelEffect));
        Assert.IsTrue((bool)projection.GetValue(interaction));
        command.SetValue(interaction, "com_nuzzle_crotch");
        Assert.IsFalse((bool)projection.GetValue(interaction));
        command.SetValue(interaction, "com_sniff_crotch");
        owner.SetValue(interaction, new TestEvent("EraDuel_79848_control"));
        Assert.IsFalse((bool)projection.GetValue(interaction));
        owner.SetValue(interaction, new TestEvent("OtherEvent", EventTrigger.OnDuelEffect));
        Assert.IsFalse((bool)projection.GetValue(interaction));
        owner.SetValue(interaction, null);
        Assert.IsFalse((bool)projection.GetValue(interaction));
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
            ["Character_Personalities"]["looselist"].Select(item => item["Entry"])
            .Single(entry => (string)entry["ID"] == "EraDuel_Target");
        var fetch = commands.Single(c => (string)c["Type"] == "GetKojoEntry");
        Assert.AreEqual("fallback", (string)nodes["reaction"]["options"][1]["Results"][0]["arguments"][1]);
        Assert.AreEqual("resolve", (string)nodes["fallback"]["nextEntryLabel"]);
        Assert.AreEqual("resolve", (string)nodes["speak"]["nextEntryLabel"]);
        Assert.AreEqual((string)kojo["ID"], (string)fetch["arguments"][2]);
        foreach (var language in new[] { "en-us", "zh-cn" })
            Assert.IsNotEmpty((string)dictionaries[language][(string)kojo["variants"][0]["responses"][0]]);

        // Verify all pure-JSON EventTrigger.OnDuelEffect event definitions & localizations under EraDuel_nsfw
        var comIds = LoadSexComReqs().Keys;
        int totalEvents = 0;
        foreach (var prefix in new[] { "EraDogmarra", "EraMindControl", "EraMindControlSupport", "EraGoblin", "EraMachines",
            "EraAlive", "EraLiveWin", "EraCrysisters", "EraSexPatron", "EraIndecenturion", "EraShadDOLL", "EraDragonmaid", "EraArgostars", "EraWaterKin", "EraPinzhen", "EraEcM", "EraGeneric", "EraTentacle", "EraSealedToys", "EraSugarRush",
            "EraASkyStriker", "EraSlime", "EraMIA", "EraBranded", "EraCrossSupport", "EraAnusphere", "EraMatEvents",
            "EraSlavelswarm", "EraRogue", "EraHolstein", "EraIllusionEyes", "EraKaikanju", "EraAbyssActor", "EraHornytrick" })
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
                    || id is "EraDuel_79642_discard" or "EraDuel_79643_negate" or "EraDuel_79644_negate_attack" || id == "EraDuel_59530_reset" || id == "EraDuel_59535_heal"
                    || id is "EraDuel_88005_shield" or "EraDuel_88005_awaken" or "EraDuel_88009_generate" or "EraDuel_188005_banish_other" or "EraDuel_188005_shield" or "EraDuel_188009_generate"
                    or "EraDuel_59865_converted" or "EraDuel_59869_converted" or "EraDuel_79875_converted"
                    or "EraDuel_99720_converted" or "EraDuel_59866_search" or "EraDuel_59866_suppress"
                    or "EraDuel_59867_destroy" or "EraDuel_59868_recover" or "EraDuel_59868_negate"
                    or "EraDuel_79875_relics" or "EraDuel_99721_master" or "EraDuel_99721_unit"
                    or "EraDuel_59791_reaction" or "EraDuel_59794_reaction"
                    or "EraDuel_59781_attack" or "EraDuel_59782_attack"
                    or "EraDuel_59771_intercept" or "EraDuel_99550_wind"
                    or "EraDuel_79680_sugar_control" or "EraDuel_79682_sugar_defense"
                    or "EraDuel_99680_sugar_nomaterial" or "EraDuel_99682_sugar_noattack"
                    or "EraDuel_79530_pulsate" or "EraDuel_59650_summon"
                    or "EraDuel_79720_intro" or "EraDuel_79723_drink" or "EraDuel_79726_fansite" or "EraDuel_79727_call"
                    or "EraDuel_59645_tip" or "EraDuel_59646_tip" or "EraDuel_59647_summon"
                    or "EraDuel_59647_destroy_open" or "EraDuel_59647_destroy_close"
                    or "EraDuel_79695_fee" or "EraDuel_79696_price" or "EraDuel_99696_trojan"
                    or "EraDuel_99636_negate"
                    or "EraDuel_39610_hypnotize" or "EraDuel_39611_charm" or "EraDuel_39612_summon_duelist" or "EraDuel_39612_transform"
                    or "EraDuel_39613_reveal" or "EraDuel_39660_seduce" or "EraDuel_39670_revive_male"
                    or "EraDuel_59539_ransom" or "EraDuel_59539_end_phase" or "EraDuel_59880_place_room"
                    or "EraDuel_59890_steal" or "EraDuel_59891_revive" or "EraDuel_59892_capture" or "EraDuel_59920_brainwash"
                    or "EraDuel_79615_swap" or "EraDuel_79622_market" or "EraDuel_79623_hostage" or "EraDuel_79624_slot"
                    or "EraDuel_79637_honey_trap" or "EraDuel_79667_sell" or "EraDuel_79668_prep" or "EraDuel_79669_rule_event"
                    or "EraDuel_79671_generate" or "EraDuel_99586_violate" or "EraDuel_99600_strip" or "EraDuel_99601_hypno_force"
                    or "EraDuel_99602_timestop" or "EraDuel_99603_surgery" or "EraDuel_99606_karma"
                    or "EraDuel_0_obtain_card" or "EraDuel_0_arousal_set" or "EraDuel_0_aphrodisiac_counter")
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
        string dir = Path.Combine(Application.dataPath, "..", "Data", "COM_Defs");
        foreach (var file in new[] { "COM_sex", "COM_sex_touch" }.SelectMany(folder =>
                     Directory.GetFiles(Path.Combine(dir, folder), "*.json")))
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
    public void MindControlSizeBandsFollowBodyTraitsAndImportOrder()
    {
        var catalog = Read("PawnDefs/Traits_nsfw.json");
        var group = catalog["Traits_Groups"]["traits_BODY_SEX"].Single(g => (string)g["ID"] == "trait_Size_B");
        var traits = group["entries"].Select(t => t.ToObject<Traits>()).ToArray();
        string[] sizes = { "none", "AAA", "AA", "A", "B", "C", "D", "E", "F", "G", "H", "I", "J" };
        string[] bands = { null, "-2", "-2", "-1", "-1", "0", "0", "1", "1", "1", "2", "3", "4" };
        CollectionAssert.AreEqual(sizes.Select(s => "trait_Size_B_" + s), traits.Select(t => t.ID));
        Assert.AreEqual("trait_Size_B_B", (string)group["neutralID"]);
        foreach (var language in new[] { "zh-cn", "en-us" })
        {
            var text = Read(language == "zh-cn" ? "RaceDefs/BodyDescriptionDefs.json" : "RaceDefs/BodyDescriptionDefs_loc.json");
            foreach (var trait in traits.Skip(10))
            {
                CollectionAssert.Contains(trait.tags, "bust_huge");
                Assert.AreEqual(trait.ID.Substring("trait_Size_B_".Length), (string)catalog["Dictionary"]["Entries"][language][trait.ID]);
                StringAssert.Contains("$sensitivity$$arousal$$equip$", (string)text["Dictionary"]["Entries"][language][trait.ID + "_bodydesc"]);
            }
        }
        var body = new Character_Body();
        var lookup = new Dictionary<string, Traits>();
        typeof(Character_Body).GetField("_cached_bodyTraitsByGroup", InstanceFields).SetValue(body, lookup);
        var sample = typeof(EraDuelEvents).GetMethod("MindControlBust", BindingFlags.Static | BindingFlags.NonPublic);
        var random = UnityEngine.Random.state;
        try
        {
            for (int i = 0; i < traits.Length; i++)
            {
                lookup["trait_Size_B"] = traits[i];
                foreach (int card in new[] { 79841, 79843, 79857 })
                {
                    var values = new Dictionary<string, List<string>>();
                    sample.Invoke(null, new object[] { card, body, values });
                    Assert.AreEqual(bands[i], values.TryGetValue("mcBust", out var band) ? band.Single() : null, traits[i].ID);
                    Assert.AreEqual(sizes[i] == "I" && card != 79843, values.ContainsKey("mcBustSound"));
                }
            }
        }
        finally { UnityEngine.Random.state = random; }
    }

    [TestCase(79841, "bust121,bust121,dance,bust123,bust125,bustSound,bust129", "dance")]
    [TestCase(79843, "bust119,bust121,bust123,bust125,bust127,bust129,bust131", "flush_main")]
    [TestCase(79857, "bust119,bust119,bust129,bust121,bust123,bustSound,bust127", "flush_main")]
    public void MindControlSizeDialogueRejoinsTheCommand(int card, string expected, string resume)
    {
        var nodes = LoadEventsByTriggerKey()[card + ":control"].Single()["events"].ToDictionary(n => (string)n["label"]);
        var entries = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMindControl_Events_loc.json")))["Dictionary"]["Entries"];
        string Pick(string label, string key, string value)
        {
            var option = nodes[label]["options"].First(o => o["self_chara_conditions"] == null ||
                o["self_chara_conditions"][0]["parameters"].Values<string>().SequenceEqual(new[] { "appendStringEquals", key, value }));
            return (string)option["Results"][0]["arguments"][1];
        }
        var labels = expected.Split(',');
        for (int band = -2; band <= 4; band++)
        {
            var label = Pick("bust", "mcBust", band.ToString());
            Assert.AreEqual(labels[band + 2], label);
            if (label == resume) continue;
            foreach (string sound in new[] { "0", "1" })
            {
                var line = label == "bustSound" ? Pick(label, "mcBustSound", sound) : label;
                if (label == "bustSound") StringAssert.EndsWith("v" + sound, line);
                Assert.AreEqual(resume, (string)nodes[line]["nextEntryLabel"]);
                Assert.AreEqual("resolve_main", (string)nodes[line]["UISpec"]["portraitFromAP"]);
                foreach (string language in new[] { "zh-cn", "en-us" })
                    Assert.IsNotEmpty((string)entries[language][(string)nodes[line]["line"]]);
            }
        }
        if (resume == "flush_main")
            Assert.IsTrue(nodes["flush_main"]["Results"].Any(r =>
                (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve_main"));
        Assert.AreEqual(card == 79843 ? "entry" : labels[2], Pick("bust", "mcBust", null));
    }

    [Test]
    public void SkirtLiftChecksBothTraitsOnTheRepresentedDuelistOnlyBelowRankThree()
    {
        var previous = scr_System_CentralControl.current;
        var random = UnityEngine.Random.state;
        var host = new GameObject("Skirt Lift checks");
        host.SetActive(false);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        var copy = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_CentralControl.current._SafeMode = true;
            actor.Relationships = new RelationshipManager();
            copy.Relationships = new RelationshipManager { CurrentPride = PrideLevel.None };
            typeof(Character_Trainable).GetField("DuelIdentity", InstanceFields).SetValue(copy, actor);
            var traits = (List<string>)typeof(StatsManager).GetField("traits", InstanceFields).GetValue(actor.Stats);
            var sample = typeof(EraDuelEvents).GetMethod("CommandNarration", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (PrideLevel pride in Enum.GetValues(typeof(PrideLevel)))
            foreach (string esteem in new[] { "verylow", "low", "default", "high", "veryhigh", null })
            {
                actor.Relationships.CurrentPride = pride;
                traits.Clear();
                if (esteem != null) traits.Add("trait_SelfEsteem_" + esteem);
                bool angry = (pride is PrideLevel.Medium or PrideLevel.High) && (esteem is "high" or "veryhigh");
                for (int rank = 0; rank <= 6; rank++)
                {
                    var values = new Dictionary<string, List<string>>();
                    sample.Invoke(null, new object[] { 79840, copy, rank, values });
                    Assert.AreEqual(Math.Min(5, rank).ToString(), values["mcRank"].Single());
                    if (rank >= 3) Assert.IsFalse(values.ContainsKey("mcShame"));
                    else if (angry) Assert.AreEqual("angry", values["mcShame"].Single());
                    else CollectionAssert.Contains(new[] { "0", "1", "2", "3", "4", "5" }, values["mcShame"].Single());
                }
            }
        }
        finally
        {
            UnityEngine.Random.state = random;
            scr_System_CentralControl.current = previous;
            UnityEngine.Object.DestroyImmediate(copy);
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void SkirtLiftLowRankResponsesAreLocalizedAndRejoinTheSameEnding()
    {
        var nodes = LoadEventsByTriggerKey()["79840:control"].Single()["events"].ToDictionary(n => (string)n["label"]);
        var entries = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), "EraMindControl_Events_loc.json")))["Dictionary"]["Entries"];
        var options = nodes["low"]["options"];
        Assert.AreEqual(7, options.Count());
        foreach (string value in new[] { "angry", "0", "1", "2", "3", "4", "5" })
        {
            var option = options.First(o => o["self_chara_conditions"] == null ||
                o["self_chara_conditions"][0]["parameters"].Values<string>().SequenceEqual(new[] { "appendStringEquals", "mcShame", value }));
            var node = nodes[(string)option["Results"][0]["arguments"][1]];
            string key = "ed_79840_control_" + (value == "angry" ? "L143" : "L146_v" + value);
            Assert.AreEqual(key, (string)node["line"]);
            Assert.AreEqual("completed", (string)node["nextEntryLabel"]);
            foreach (string language in new[] { "en-us", "zh-cn" })
            {
                string line = (string)entries[language][key];
                StringAssert.Contains("$receiver.firstname$", line);
                StringAssert.Contains("$doer.firstname$", line);
            }
        }
    }

    [Test]
    public void MindControlChecksEachDuellistsAnatomyBeforeNarration()
    {
        var prior = scr_System_CentralControl.current;
        var host = new GameObject("MC participants");
        host.SetActive(false);
        var owner = ScriptableObject.CreateInstance<Character_Trainable>();
        var opponent = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_CentralControl.current._SafeMode = true;
            var tags = typeof(Character_Body).GetField("_bodyTagCache", BindingFlags.Instance | BindingFlags.NonPublic);
            var own = new Dictionary<string, bool> { ["head"] = true, ["mouth"] = true, ["anus"] = true, ["penis"] = false };
            var other = new Dictionary<string, bool> { ["lower"] = true, ["penis"] = true };
            owner.Body = new Character_Body();
            opponent.Body = new Character_Body();
            tags.SetValue(owner.Body, own);
            tags.SetValue(opponent.Body, other);
            owner.Appearance = Humanoid_GenderAppearance.Female;
            opponent.Appearance = Humanoid_GenderAppearance.Male;
            var scopes = new Dictionary<string, List<Character_Trainable>>
            {
                ["duelOwner"] = new List<Character_Trainable> { owner },
                ["duelOpponent"] = new List<Character_Trainable> { opponent }
            };
            var gate = typeof(EraDuelEvents).GetMethod("Eligible", BindingFlags.NonPublic | BindingFlags.Static);
            bool Eligible(int id) => (bool)gate.Invoke(null, new object[] { id, "control", scopes, null });
            Assert.IsTrue(Eligible(79848));
            own["head"] = false;
            Assert.IsFalse(Eligible(79848));
            own["head"] = true;
            other["lower"] = false;
            Assert.IsFalse(Eligible(79848));
            other["lower"] = true;
            other["penis"] = false;
            Assert.IsFalse(Eligible(79848));
            Assert.IsFalse(Eligible(79855));
            Assert.IsTrue(Eligible(79841), "The performance precedes the optional paired action.");
            other["penis"] = true;
            Assert.IsTrue(Eligible(79855));
            owner.Appearance = Humanoid_GenderAppearance.Male;
            Assert.IsFalse(Eligible(79855));
            Assert.IsTrue(Eligible(79846));
            Assert.IsTrue(Eligible(79847));
            owner.isTemporaryActor = true;
            Assert.IsFalse(Eligible(79847), "A defined bystander cannot qualify a solo action.");
        }
        finally
        {
            scr_System_CentralControl.current = prior;
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(owner);
            UnityEngine.Object.DestroyImmediate(opponent);
        }
    }

    [Test]
    public void MindControlPrimaryActionsUseTheCorrectDuelistOrMonster()
    {
        const string self = "duelOwner", other = "duelOpponent", monster = "duelTargets";
        var events = LoadEventsByTriggerKey();
        void Check(string key, string actor, string recipient = "none", string command = null)
        {
            Assert.IsTrue(events.TryGetValue(key, out var matches), key);
            var ev = matches.Single();
            var refs = MapEventRefScopes(ev);
            var action = EnumerateEventSexCalls(ev).First();
            Assert.AreEqual(actor, refs[action.doerRef], key);
            Assert.AreEqual(recipient, action.recvRef == "none" ? "none" : refs[action.recvRef], key);
            if (command != null) Assert.AreEqual(command, action.comId, key);
        }

        foreach (int id in Enumerable.Range(79840, 8)) Check(id + ":control", self);
        Check("79841:control", self, "none", "com_sex_eraduel_expose");
        Check("79847:control", self, "none", "com_sex_eraduel_ingest");
        Check("79848:control", self, other, "com_sniff_crotch");
        Check("79853:control", self, other, "com_sex_P_V_outside_cowgirl");
        Check("79854:control", self, other, "com_sex_finger_P");
        Check("79855:control", self, other, "com_sex_oral_P");
        Check("79857:control", self, other, "com_sex_breast_P");
        Check("59840:expose", other);
        Check("99737:expose", other);
        Check("79850:overload", other, self);
        Check("79885:massage", self, other);
        Check("79885:contaminate", self);
        Check("99730:flip", monster);
        foreach (string branch in new[] { "take_oral", "take_breast", "take_ride" })
            Check("99730:" + branch, monster, self);
        Check("79884:squat", other);
        Check("79884:room", other);
        var convertEv = events["99631:convert"].Single();
        var convertRefs = MapEventRefScopes(convertEv);
        var convertCalls = EnumerateEventSexCalls(convertEv).ToArray();
        Assert.AreEqual((self, monster, "com_sex_P_missionary"),
            (convertRefs[convertCalls[0].doerRef], convertRefs[convertCalls[0].recvRef], convertCalls[0].comId));
        Assert.AreEqual((monster, self, "com_sex_P_cowgirl"),
            (convertRefs[convertCalls[1].doerRef], convertRefs[convertCalls[1].recvRef], convertCalls[1].comId));
        Check("99631:convert_solo", monster);
        Check("179813:pulse", monster);
        foreach (string stage in new[] { "endPhase", "battle", "direct", "directRide" })
            Check("199631:" + stage, self, other);
        Check("199631:directSolo", self);
        var sniff = LoadSexComReqs()["com_sniff_crotch"];
        CollectionAssert.Contains(sniff.DoerTags, "head");
        CollectionAssert.Contains(sniff.RecvTags, "lower");
    }

    [TestCase(1, 1), TestCase(2, 2), TestCase(3, 2), TestCase(4, 3), TestCase(5, 3)]
    public void SealedToyEquipAndPulseScaleWithDistinctNames(int names, int expected)
    {
        var events = LoadEventsByTriggerKey();
        var set = typeof(EraDuelEvents).GetMethod("SetToyRange", BindingFlags.NonPublic | BindingFlags.Static);
        var read = typeof(global::Event.EventEntry.Options).GetMethod("SegmentRange", BindingFlags.NonPublic | BindingFlags.Instance);
        string[] triggers = { "gag", "milker", "clit_sucker", "vibrator", "anal_plug" };
        for (int i = 0; i < triggers.Length; i++)
        foreach (string suffix in new[] { "", "_pulse" })
        {
            var ev = events[(79640 + i) + ":" + triggers[i] + suffix].Single();
            var owner = new TestEvent((string)ev["ID"], EventTrigger.OnDuelEffect);
            owner.AppendStrings["duelCounters"] = new List<string> { names.ToString() };
            Assert.IsTrue((bool)set.Invoke(null, new object[] { owner.AppendStrings }));
            var option = ev.SelectTokens("$.events[*].options[0]").Single().ToObject<global::Event.EventEntry.Options>();
            Assert.AreEqual((0, expected), read.Invoke(option, new object[] { owner }));
            Assert.AreEqual((3 * expected).ToString(), owner.AppendStrings[option.apPreviews.Single().repeatKey].Single());
        }
    }

    [Test]
    public void SealedToyFinaleAttemptsEachDeviceInSourceOrder()
    {
        var nodes = LoadEventsByTriggerKey()["79640:break_duelist"].Single()["events"].ToDictionary(n => (string)n["label"]);
        string label = (string)nodes["L119"]["nextEntryLabel"];
        foreach (string action in new[] { "mouth_toy", "clit_toy", "vaginal_assault", "breast_toy", "anal_assault" })
        {
            var options = nodes[label]["options"];
            var ap = options[0]["apPreviews"].Single();
            Assert.AreEqual("com_sex_eraduel_" + action, (string)ap["com"]);
            Assert.AreEqual(15, (int)ap["repeat"]);
            Assert.AreEqual(5, options[0]["apSegmentLines"].Count());
            label = (string)options[0]["apSuccessLabel"];
            Assert.AreEqual(label, (string)options[0]["apFailureLabel"]);
            Assert.AreEqual(label, (string)options[1]["Results"][0]["arguments"][1]);
        }
        Assert.AreEqual("completed", label);
    }

    [TestCase(50, 1), TestCase(100, 2), TestCase(200, 3), TestCase(300, 4), TestCase(500, 5), TestCase(3000, 5)]
    public void MindControlSegmentsScaleWithSourceIntensity(int intensity, int expected)
    {
        var range = typeof(EraDuelEvents).GetMethod("SetActionRange", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(range);
        var ev = LoadEventsByTriggerKey()["79840:control"].Single();
        var options = ev.SelectTokens("$.events[*].options[*]")
            .Where(o => (string)o["apSegmentCountKey"] == "mcMain")
            .Select(o => o.ToObject<global::Event.EventEntry.Options>()).ToArray();
        Assert.AreEqual(2, options.Length, "Expected both silent resolve_main and resolve mcMain options.");
        var owner = new TestEvent((string)ev["ID"], EventTrigger.OnDuelEffect);
        range.Invoke(null, new object[] { owner.AppendStrings, "mcMain", intensity });
        Assert.AreEqual((expected * 3).ToString(), owner.AppendStrings["mcMainRepeat"].Single());
        var read = typeof(global::Event.EventEntry.Options).GetMethod("SegmentRange", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(read);
        foreach (var option in options)
        {
            Assert.AreEqual("mcMainRepeat", option.apPreviews.Single().repeatKey);
            var actual = ((int start, int count))read.Invoke(option, new object[] { owner });
            Assert.AreEqual(0, actual.start);
            Assert.AreEqual(expected, actual.count, "An empty range silently skips the entire MC action.");
        }
    }

    [TestCase(79854, 2, false, null), TestCase(79854, 3, false, "1")]
    [TestCase(79847, 4, false, "1"), TestCase(79847, 3, true, "2")]
    public void MindControlBonusIsAPreviewAfterThreeCopies(int card, int copies, bool climaxed, string expected)
    {
        var method = typeof(EraDuelEvents).GetMethod("MindControlBonusPreview", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(method);
        Assert.AreEqual(expected, method.Invoke(null, new object[] { card, copies, climaxed }));
        if (expected == null) return;
        var ev = LoadEventsByTriggerKey()[card + ":control"].Single();
        var choice = ev.SelectTokens("$.events[*].options[*]").Single(o =>
            (string)o["self_chara_conditions"]?[0]?["parameters"]?[1] == "mcBonusPreview" &&
            (string)o["self_chara_conditions"][0]["parameters"][2] == expected);
        var target = (string)choice["Results"][0]["arguments"][1];
        var line = ev["events"].Single(n => (string)n["label"] == target);
        StringAssert.StartsWith("ed_mc_rank_", (string)line["line"]);
        Assert.IsNull(line["Results"]);
        Assert.AreEqual("completed", (string)line["nextEntryLabel"]);
    }

    [TestCase(79841, 4, false, false, null), TestCase(79841, 5, false, false, "mcRide")]
    [TestCase(79842, 1, false, false, "mcSelf"), TestCase(79843, 4, true, false, null)]
    [TestCase(79843, 5, false, false, null), TestCase(79843, 5, true, false, "mcAgain")]
    [TestCase(79844, 5, false, false, null), TestCase(79844, 5, true, false, "mcAgain")]
    [TestCase(79845, 5, false, false, null), TestCase(79845, 5, true, false, "mcAgain")]
    [TestCase(79846, 5, false, false, null), TestCase(79846, 5, true, false, "mcAgain")]
    [TestCase(79847, 5, false, false, null), TestCase(79847, 5, true, false, "mcOral")]
    [TestCase(79848, 5, false, true, "mcRide"), TestCase(79853, 5, false, false, "mcSelf")]
    [TestCase(79854, 5, false, true, "mcDeep"), TestCase(79855, 5, false, false, "mcSelf")]
    public void MindControlFollowUpsRequireTheSourceConditions(int card, int rank, bool climaxed, bool lustful, string expected)
    {
        var method = typeof(EraDuelEvents).GetMethod("MindControlContinuation", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(method);
        Assert.AreEqual(expected, method.Invoke(null, new object[] { card, rank, climaxed, lustful }));
    }

    [TestCase(79840, 150, 2, 1500), TestCase(79842, 150, 2, 4500), TestCase(79842, 400, 7, 24000)]
    [TestCase(79885, 100, 0, 1000)]
    public void MindControlBroadcastFeesUseTheOriginalIntensity(int card, int intensity, int rank, int expected)
    {
        var method = typeof(EraDuelEvents).GetMethod("MindControlPayout", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(method);
        Assert.AreEqual(expected, method.Invoke(null, new object[] { card, intensity, rank }));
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

    [Test]
    public void PseudoBirthContractionThenDeliveryComsAndEvents()
    {
        var data = Read("COM_Defs/COM_sex/COM_EraDuel_nsfw.json");
        var toy = data["BodyPartBases"]["BodyInternal_Base"].Single(b => (string)b["id"] == "eraduel_toy_birth");
        Assert.IsTrue((bool)toy["isArtificial"]);
        Assert.AreEqual(22, (int)toy["fixedSize"]);
        CollectionAssert.Contains(toy["tags"].Values<string>().ToArray(), "penetration");

        var contractionJson = data["COMs"]["list"].Single(c => (string)c["ID"] == "com_sex_eraduel_pseudo_contraction");
        var birthJson = data["COMs"]["list"].Single(c => (string)c["ID"] == "com_sex_eraduel_pseudo_birth");
        var contraction = contractionJson.ToObject<COM_MadMachine>();
        var birth = birthJson.ToObject<COM_MadMachine>();
        Assert.AreEqual(25, contraction.action);
        Assert.AreEqual("V", contraction.channels);
        Assert.AreEqual(2.0f, contraction.strength);
        Assert.AreEqual(0f, contraction.pain);
        Assert.AreEqual("SoloOnly", (string)contractionJson["kojoParticipants"]);

        Assert.AreEqual(26, birth.action);
        Assert.AreEqual("V", birth.channels);
        Assert.AreEqual("V", birth.insertions);
        Assert.AreEqual("eraduel_toy_birth", birth.toy);
        Assert.AreEqual(3.5f, birth.strength);
        Assert.AreEqual(0f, birth.pain);
        Assert.AreEqual("SoloOnly", (string)birthJson["kojoParticipants"]);

        var voice = Read("Personality/personality_default/commands/EraDuel_sex.json");
        foreach (string id in new[] { "com_sex_eraduel_pseudo_contraction", "com_sex_eraduel_pseudo_birth" })
        foreach (string language in new[] { "zh-cn", "en-us" })
        {
            Assert.IsNotEmpty((string)data["Dictionary"]["Entries"][language][id + "_name"], id);
            foreach (string suffix in new[] { "", "_Climax" })
            {
                var entry = voice["Character_Personalities"]["looselist"].Select(n => n["Entry"])
                    .Single(n => (string)n["ID"] == id + suffix);
                foreach (string key in entry["variants"][0]["responses"].Values<string>())
                    Assert.IsNotEmpty((string)voice["Dictionary"]["Entries"][language][key], key);
            }
        }

        // Verify CanApply requires a biological penetrable V organ on both commands.
        var previous = scr_System_Serializer.current;
        var host = new GameObject("PseudoBirth fixture");
        host.SetActive(false);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            typeof(scr_System_Serializer).GetField("sensitivityClass_statusID_LookUp", InstanceFields)
                .SetValue(serializer, new Dictionary<string, string> { ["V"] = "chara_status_sex_V", ["B"] = "chara_status_sex_B" });
            var master = serializer.MasterList = new MasterList();
            var parser = Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings
                { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Auto });
            master.BodyPartBases = data["BodyPartBases"].ToObject<Index_BodyPartBase>(parser);
            master.BodyPartBases.RegisterAllID(new List<string>());

            var parts = new List<BodyInternal_Instance>();
            actor.Body = new Character_Body();
            typeof(Character_Body).GetField("internals", InstanceFields).SetValue(actor.Body, parts);
            var breastBase = new BodyInternal_Base { sensitivityClassString = "B" };
            var breast = new BodyInternal_Instance();
            typeof(BodyInternal_Instance).GetField("basePointer", InstanceFields).SetValue(breast, breastBase);
            parts.Add(breast);
            Assert.IsFalse(contraction.CanApply(actor), "contraction requires V organ");
            Assert.IsFalse(birth.CanApply(actor), "birth requires V organ");

            var vaginaBase = new BodyInternal_Base { sensitivityClassString = "V", tags = new List<string> { "vagina" } };
            typeof(BodyInternal_Base).GetField("id", InstanceFields).SetValue(vaginaBase, "test_vagina");
            var vagina = new BodyInternal_Instance();
            typeof(BodyInternal_Instance).GetField("basePointer", InstanceFields).SetValue(vagina, vaginaBase);
            parts.Add(vagina);
            Assert.IsTrue(contraction.CanApply(actor), "contraction accepts biological V organ");
            Assert.IsTrue(birth.CanApply(actor), "birth accepts biological V organ");

            // Verify volume -> ellipsoid dimensions round-trip back to ApproxVolume and customDisplayName override.
            COM_MadMachine.DimensionsFromVolume(3300f, out float circ, out float len, 0.67f);
            var sizedTool = new BodyInternal_Instance();
            Assert.IsTrue(sizedTool.InitializeArtificial("eraduel_toy_birth", -1, circ, len));
            Assert.AreEqual(3300f, sizedTool.ApproxVolume, 1f, "ApproxVolume matches injected birth volume");
            sizedTool.customDisplayName = "TestSpawn";
            Assert.AreEqual("TestSpawn", sizedTool.DisplayName);
        }
        finally
        {
            scr_System_Serializer.current = previous;
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }

        // Verify shared natural-birth delivery COM and Labor_Contraction hook.
        var naturalDeliveryJson = data["COMs"]["list"].Single(c => (string)c["ID"] == "com_sex_birth_delivery");
        var naturalDelivery = naturalDeliveryJson.ToObject<COM_MadMachine>();
        Assert.AreEqual(26, naturalDelivery.action);
        Assert.IsFalse(naturalDelivery.grantBirthExperience, "normal birth gets experience_birth from Womb.GiveBirthTo");
        var labor = Read("RaceDefs/nsfw_Labor_Events.json")["Events"]["list"].Single(e => (string)e["ID"] == "Labor_Contraction");
        var laborNodes = labor["events"].Where(e => e["label"] != null).ToDictionary(e => (string)e["label"]);
        var delOpt = laborNodes["deliver_penetration"]["options"][0];
        Assert.AreEqual("com_sex_birth_delivery", (string)delOpt["apPreviews"][0]["com"]);
        Assert.AreEqual("birth", (string)delOpt["apSuccessLabel"]);
        Assert.AreEqual("birth", (string)delOpt["apFailureLabel"]);

        // Verify all 4 birth events wire contractions -> single delivery (repeat: 1, volume > 0, objectName) with fallback.
        foreach (var (file, evId, segments, expectedVol, expectedObj) in new[] {
            ("EraASkyStriker_Events.json", "EraDuel_39714_roze_birth", 3, 3300, "ed_birth_obj_roze_clone"),
            ("EraBranded_Events.json", "EraDuel_39633_birth", 2, 3300, "ed_birth_obj_seedbag"),
            ("EraBranded_Events.json", "EraDuel_39634_birth", 2, 3300, "ed_birth_obj_seedbag"),
            ("EraGoblin_Events.json", "EraDuel_59652_birth", 5, 1300, "ed_birth_obj_goblin")
        })
        {
            var ev = JObject.Parse(File.ReadAllText(Path.Combine(EraDuelEventsDir(), file)))["Events"]["list"]
                .Single(e => (string)e["ID"] == evId);
            var nodes = ev["events"].ToDictionary(e => (string)e["label"]);
            var cOpt = nodes["resolve"]["options"][0];
            Assert.AreEqual("com_sex_eraduel_pseudo_contraction", (string)cOpt["apPreviews"][0]["com"], evId);
            Assert.AreEqual(segments, cOpt["apSegmentLines"].Count(), evId);
            Assert.AreEqual(segments * 3, (int)cOpt["apPreviews"][0]["repeat"], evId);
            Assert.AreEqual("deliver", (string)cOpt["apSuccessLabel"], evId);

            var dOpt = nodes["deliver"]["options"][0];
            Assert.AreEqual("com_sex_eraduel_pseudo_birth", (string)dOpt["apPreviews"][0]["com"], evId);
            Assert.AreEqual(1, dOpt["apSegmentLines"].Count(), evId);
            Assert.AreEqual(1, (int)dOpt["apPreviews"][0]["repeat"], evId);
            Assert.AreEqual(expectedVol, (int)dOpt["apPreviews"][0]["volume"], evId);
            Assert.AreEqual(expectedObj, (string)dOpt["apPreviews"][0]["objectName"], evId);
        }
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void ASkyStrikerRoutesDispatchExpectedNarrationAndFanOut(string language)
    {
        string dir = EraDuelEventsDir();
        var raw = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraASkyStriker_Events.json")));
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraASkyStriker_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        string lineType = "Event+EventEntry+EventEntry_Line, Assembly-CSharp";
        var dispatchedComs = new List<(string eventId, string com, string doerRef)>();
        List<string> Dispatch(int card, string trigger,
            Action<Func<int, string, string[], bool, Character_Trainable>, Dictionary<string, List<Character_Trainable>>, Dictionary<string, List<string>>> configure,
            out bool started, out int completed)
        {
            var data = (JObject)raw.DeepClone();
            foreach (var ev in data["Events"]["list"])
            {
                string evId = (string)ev["ID"];
                foreach (var branch in ev["events"].Where(e => e["options"] != null).ToList())
                {
                    var previewOpt = branch["options"].FirstOrDefault(o => o["apPreviews"] != null);
                    if (previewOpt == null) continue;
                    string com = (string)previewOpt["apPreviews"][0]["com"];
                    string doerRef = (string)previewOpt["apPreviews"][0]["doer"];
                    string target = (string)previewOpt["apSuccessLabel"];
                    branch.Replace(new JObject {
                        ["$type"] = lineType,
                        ["label"] = (string)branch["label"],
                        ["line"] = "",
                        ["nextEntryLabel"] = target
                    });
                    if (evId == $"EraDuel_{card}_{trigger}") dispatchedComs.Add((evId, com, doerRef));
                }
            }
            var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
            var oldCache = cache.GetValue(null);
            var dictionary = typeof(LocalizeDictionary).GetProperty(nameof(LocalizeDictionary.Instance));
            var oldDictionary = LocalizeDictionary.Instance;
            var campaign = scr_System_CampaignManager.current;
            var control = scr_System_CentralControl.current;
            var serializer = scr_System_Serializer.current;
            var time = scr_System_Time.current;
            var update = scr_UpdateHandler.current;
            var host = new GameObject("ASkyStriker narration dispatch");
            host.SetActive(false);
            var actors = new Dictionary<int, Character_Trainable>();
            var tagCacheField = typeof(Character_Body).GetField("_bodyTagCache", InstanceFields);
            var internalsField = typeof(Character_Body).GetField("internals", InstanceFields);
            var partBaseField = typeof(BodyInternal_Instance).GetField("basePointer", InstanceFields);
            var extraNames = new Dictionary<string, string>(loc);
            Character_Trainable MakeActor(int id, string name, string[] tags, bool temporary)
            {
                var actor = actors[id] = ScriptableObject.CreateInstance<Character_Trainable>();
                typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(actor, id);
                actor.BaseID = $"era_duel_ask_{id}";
                actor.FirstName = name;
                extraNames[name] = name;
                actor.isTemporaryActor = temporary;
                actor.Body = new Character_Body();
                tagCacheField.SetValue(actor.Body, new[] { "arm", "breast", "mouth", "penis", "vagina", "anus" }
                    .ToDictionary(t => t, t => tags != null && tags.Contains(t)));
                if (tags != null && tags.Contains("organ"))
                {
                    var organBase = new BodyInternal_Base { sensitivityClassString = "V" };
                    typeof(BodyInternal_Base).GetField("id", InstanceFields).SetValue(organBase, "test_v");
                    var organ = new BodyInternal_Instance();
                    partBaseField.SetValue(organ, organBase);
                    internalsField.SetValue(actor.Body, new List<BodyInternal_Instance> { organ });
                }
                return actor;
            }
            try
            {
                dictionary.SetValue(null, host.AddComponent<LocalizeDictionary>());
                scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
                scr_System_Time.current = host.AddComponent<scr_System_Time>();
                scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
                typeof(scr_System_CampaignManager).GetField("Index_referenceID", InstanceFields)
                    .SetValue(scr_System_CampaignManager.current, actors);
                typeof(scr_System_CampaignManager).GetField("map", InstanceFields)
                    .SetValue(scr_System_CampaignManager.current, new Map_Instance());
                var room = new Room_Instance();
                typeof(Room_Instance).GetField("refID", InstanceFields).SetValue(room, 1);
                scr_System_CampaignManager.current.Map.AddRoom(room);
                scr_System_CampaignManager.current.ChangeCurrentRoom(room);
                scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
                scr_UpdateHandler.current.Updating = true;
                scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
                typeof(scr_System_Serializer).GetField("sensitivityClass_statusID_LookUp", InstanceFields)
                    .SetValue(scr_System_Serializer.current, new Dictionary<string, string> { ["V"] = "chara_status_sex_V" });
                var master = scr_System_Serializer.current.MasterList =
                    Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(data.ToString(), UtilityEX.SerializerSettings);
                master.Events.OnAfterDeserialize();
                master.Events.RegisterAllID(new List<string>());
                MakeActor(0, "Host", null, false);
                var scopes = new Dictionary<string, List<Character_Trainable>>();
                var values = new Dictionary<string, List<string>> {
                    ["duelCardId"] = new List<string> { card.ToString() },
                    ["duelTrigger"] = new List<string> { trigger }
                };
                configure(MakeActor, scopes, values);
                cache.SetValue(null, extraNames);
                var lines = new List<string>();
                int done = 0;
                var selfActor = scopes.TryGetValue("duelSource", out var src) && src.Count > 0 ? src[0] : actors[0];
                started = EraDuelEvents.TryStartTrigger(selfActor, scopes, values, () => done++, lines.Add);
                completed = done;
                return lines;
            }
            finally
            {
                scr_UpdateHandler.current = update;
                scr_System_CampaignManager.current = campaign;
                scr_System_Serializer.current = serializer;
                scr_System_CentralControl.current = control;
                scr_System_Time.current = time;
                dictionary.SetValue(null, oldDictionary);
                cache.SetValue(null, oldCache);
                foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // 39710: 3 PRINTFORMW lines; requires arm + breast.
        var l39710 = Dispatch(39710, "breast_grope", (m, s, _) => {
            s["duelSource"] = new List<Character_Trainable> { m(1, "Azalea", new[] { "arm" }, false) };
            s["duelTargets"] = new List<Character_Trainable> { m(2, "Raye", new[] { "breast" }, false) };
        }, out bool ok39710, out int done39710);
        Assert.IsTrue(ok39710 && done39710 == 1);
        CollectionAssert.AreEqual(new[] {
            loc["ed_39710_breast_grope_L160"].Replace("$receiver.firstname$", "Raye"),
            loc["ed_39710_breast_grope_L161"].Replace("$receiver.firstname$", "Raye"),
            loc["ed_39710_breast_grope_L162"].Replace("$receiver.firstname$", "Raye")
        }, l39710);

        // 39711: group fan-out across 2 defined targets, skipping 1 temporary target; each prints L127+L128.
        var l39711 = Dispatch(39711, "expose", (m, s, _) => {
            s["duelTargets"] = new List<Character_Trainable> {
                m(1, "GenTemp", new[] { "breast" }, true),
                m(2, "Raye", new[] { "breast" }, false),
                m(3, "Roze", new[] { "breast" }, false)
            };
        }, out bool ok39711, out int done39711);
        Assert.IsTrue(ok39711 && done39711 == 1);
        CollectionAssert.AreEqual(new[] {
            loc["ed_39711_expose_L127"],
            loc["ed_39711_expose_L128"].Replace("$receiver.firstname$", "Raye"),
            loc["ed_39711_expose_L127"],
            loc["ed_39711_expose_L128"].Replace("$receiver.firstname$", "Roze")
        }, l39711);

        // 39713 raye_shield: solo without duelOpponent (Practice Mode safe).
        var l39713s = Dispatch(39713, "raye_shield", (m, s, _) => {
            s["duelTargets"] = new List<Character_Trainable> { m(1, "Raye", new[] { "breast" }, false) };
        }, out bool ok39713s, out int done39713s);
        Assert.IsTrue(ok39713s && done39713s == 1);
        CollectionAssert.AreEqual(new[] { loc["ed_39713_raye_shield_L174"] }, l39713s);

        // 39714 roze_birth: donor separated from Roze; branches on donor HasPenis (L162 vs L166).
        var l39714f = Dispatch(39714, "roze_birth", (m, s, _) => {
            s["duelSource"] = new List<Character_Trainable> { m(1, "Roze", new[] { "vagina" }, false) };
            s["duelTargets"] = new List<Character_Trainable> { m(2, "Raye", new[] { "vagina" }, false) };
        }, out bool ok39714f, out int done39714f);
        Assert.IsTrue(ok39714f && done39714f == 1);
        CollectionAssert.AreEqual(new[] {
            loc["ed_39714_roze_birth_L161"].Replace("$donor.firstname$", "Raye"),
            loc["ed_39714_roze_birth_L162"].Replace("$donor.firstname$", "Raye")
        }, l39714f);

        var l39714p = Dispatch(39714, "roze_birth", (m, s, _) => {
            s["duelSource"] = new List<Character_Trainable> { m(1, "Roze", new[] { "vagina" }, false) };
            s["duelTargets"] = new List<Character_Trainable> { m(2, "Goblin", new[] { "penis" }, false) };
        }, out bool ok39714p, out int done39714p);
        Assert.IsTrue(ok39714p && done39714p == 1);
        CollectionAssert.AreEqual(new[] {
            loc["ed_39714_roze_birth_L161"].Replace("$donor.firstname$", "Goblin"),
            loc["ed_39714_roze_birth_L166"].Replace("$donor.firstname$", "Goblin")
        }, l39714p);

        // 39716 living_parts: group fan-out across 3 equipped Females.
        var l39716 = Dispatch(39716, "living_parts", (m, s, _) => {
            s["duelTargets"] = new List<Character_Trainable> {
                m(1, "Kagari", null, false),
                m(2, "Shizuku", null, false),
                m(3, "Hayate", null, false)
            };
        }, out bool ok39716, out int done39716);
        Assert.IsTrue(ok39716 && done39716 == 1);
        CollectionAssert.AreEqual(new[] {
            loc["ed_39716_living_parts_L201"].Replace("$receiver.firstname$", "Kagari"),
            loc["ed_39716_living_parts_L201"].Replace("$receiver.firstname$", "Shizuku"),
            loc["ed_39716_living_parts_L201"].Replace("$receiver.firstname$", "Hayate")
        }, l39716);

        // 59500 zero_battle & zero_torture: single shared opening across Raye + Roze, solo without duelOpponent.
        var l59500b = Dispatch(59500, "zero_battle", (m, s, v) => {
            s["duelTargets"] = new List<Character_Trainable> { m(1, "Raye", null, false), m(2, "Roze", null, false) };
            v["duelCounters"] = new List<string> { "1500" };
        }, out bool ok59500b, out int done59500b);
        Assert.IsTrue(ok59500b && done59500b == 1);
        CollectionAssert.AreEqual(new[] { loc["ed_59500_zero_battle_L191"] }, l59500b);

        var l59500t = Dispatch(59500, "zero_torture", (m, s, _) => {
            s["duelTargets"] = new List<Character_Trainable> { m(1, "Raye", null, false), m(2, "Roze", null, false) };
        }, out bool ok59500t, out int done59500t);
        Assert.IsTrue(ok59500t && done59500t == 1);
        CollectionAssert.AreEqual(new[] { loc["ed_59500_zero_torture_L198"] }, l59500t);

        // 99811 & 99813 & 39823: solo routes without invented partners.
        var l99811 = Dispatch(99811, "orgasm_laser", (m, s, _) => {
            s["duelTargets"] = new List<Character_Trainable> { m(1, "Raye", null, false) };
        }, out bool ok99811, out int done99811);
        Assert.IsTrue(ok99811 && done99811 == 1);
        CollectionAssert.AreEqual(new[] {
            loc["ed_99811_orgasm_laser_L117"].Replace("$receiver.firstname$", "Raye"),
            loc["ed_99811_orgasm_laser_L118"].Replace("$receiver.firstname$", "Raye"),
            loc["ed_99811_orgasm_laser_L119"]
        }, l99811);

        var l99813 = Dispatch(99813, "shibari", (m, s, _) => {
            s["duelTargets"] = new List<Character_Trainable> { m(1, "Raye", null, false) };
        }, out bool ok99813, out int done99813);
        Assert.IsTrue(ok99813 && done99813 == 1);
        CollectionAssert.AreEqual(new[] {
            loc["ed_99813_shibari_L142"].Replace("$receiver.firstname$", "Raye"),
            loc["ed_99813_shibari_L143"].Replace("$receiver.firstname$", "Raye")
        }, l99813);

        var l39823 = Dispatch(39823, "zin_expose", (m, s, _) => {
            s["duelTargets"] = new List<Character_Trainable> { m(1, "Raye", null, false) };
        }, out bool ok39823, out int done39823);
        Assert.IsTrue(ok39823 && done39823 == 1);
        CollectionAssert.AreEqual(new[] {
            loc["ed_39823_zin_expose_L148"].Replace("$receiver.firstname$", "Raye"),
            loc["ed_39823_zin_expose_L149"]
        }, l39823);
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public void MiaRoutesDispatchExpectedNarrationAndFraming(string language)
    {
        string dir = EraDuelEventsDir();
        var data = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraMIA_Events.json")));
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraMIA_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        if (language == "zh-cn")
        {
            StringAssert.Contains("MIA·外星生物", loc["ed_59761_living_part_L209"]);
            StringAssert.DoesNotContain("异形", loc["ed_59761_living_part_L209"]);
        }

        // Replace each AP resolution branch with a direct jump to its apSuccessLabel so
        // pre-action narration, framing branches (skipOpening / skipClosing), and 99761's
        // repair closing execute end-to-end without running the combat/AP simulator.
        foreach (JObject ev in data["Events"]["list"])
        {
            var nodes = (JArray)ev["events"];
            var lineType = (string)nodes.First(n => n["line"] != null)["$type"];
            foreach (var action in nodes.Where(n => n.SelectTokens("options[*].apPreviews").Any()).ToArray())
            {
                string next = (string)action["options"][0]["apSuccessLabel"];
                action.Replace(new JObject {
                    ["$type"] = lineType,
                    ["label"] = (string)action["label"],
                    ["line"] = "",
                    ["nextEntryLabel"] = next
                });
            }
        }

        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var oldCache = cache.GetValue(null);
        var dictionary = typeof(LocalizeDictionary).GetProperty(nameof(LocalizeDictionary.Instance));
        var oldDictionary = LocalizeDictionary.Instance;
        var campaign = scr_System_CampaignManager.current;
        var control = scr_System_CentralControl.current;
        var serializer = scr_System_Serializer.current;
        var time = scr_System_Time.current;
        var update = scr_UpdateHandler.current;
        var host = new GameObject("MIA narration dispatch");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        Character_Trainable Actor(int id, string firstName, string templateId)
        {
            var actor = actors[id] = ScriptableObject.CreateInstance<Character_Trainable>();
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(actor, id);
            actor.FirstName = firstName;
            actor.baseTemplateID = templateId;
            return actor;
        }

        try
        {
            dictionary.SetValue(null, host.AddComponent<LocalizeDictionary>());
            cache.SetValue(null, new Dictionary<string, string>(loc) { ["Raye"] = "Raye", ["Ash"] = "Ash" });
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, actors);
            typeof(scr_System_CampaignManager).GetField("map", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, new Map_Instance());
            var room = new Room_Instance();
            typeof(Room_Instance).GetField("refID", InstanceFields).SetValue(room, 1);
            scr_System_CampaignManager.current.Map.AddRoom(room);
            scr_System_CampaignManager.current.ChangeCurrentRoom(room);
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_UpdateHandler.current.Updating = true;
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList =
                Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(data.ToString(), UtilityEX.SerializerSettings);
            master.Events.OnAfterDeserialize();
            master.Events.RegisterAllID(new List<string>());

            Actor(0, "Player", "player");
            var source = Actor(1, "MIA", "era_duel_generic");
            var raye = Actor(2, "Raye", "era_duel_2000");
            var ash = Actor(3, "Ash", "era_duel_2001");
            var unlinked = Actor(4, "Cell", "");
            unlinked.isTemporaryActor = true;

            string Resolve(string key, string name) => loc[key].Replace("$receiver.firstname$", name);
            List<string> Dispatch(int card, string trigger, Character_Trainable target, int frame = 0, bool expectStarted = true)
            {
                var scopes = new Dictionary<string, List<Character_Trainable>> {
                    ["duelSource"] = new List<Character_Trainable> { source },
                    ["duelTargets"] = new List<Character_Trainable> { target }
                };
                var values = new Dictionary<string, List<string>> {
                    ["duelCardId"] = new List<string> { card.ToString() },
                    ["duelTrigger"] = new List<string> { trigger }
                };
                if ((frame & 1) != 0) values["skipOpening"] = new List<string> { "1" };
                if ((frame & 2) != 0) values["skipClosing"] = new List<string> { "1" };
                var lines = new List<string>();
                int completed = 0;
                bool started = EraDuelEvents.TryStartTrigger(source, scopes, values, () => completed++, lines.Add);
                Assert.AreEqual(expectStarted, started, $"{card}:{trigger} frame={frame}");
                Assert.AreEqual(expectStarted ? 1 : 0, completed, $"{card}:{trigger} completed");
                return lines;
            }

            // Unlinked/non-defined temporary targets are skipped before narration.
            Assert.IsEmpty(Dispatch(39760, "living_part", unlinked, expectStarted: false));
            Assert.IsEmpty(Dispatch(99761, "living_part", unlinked, expectStarted: false));

            // Single-line routes: 39760, 79760, 79761, 99760.
            CollectionAssert.AreEqual(new[] { Resolve("ed_39760_living_part_L117", "Raye") }, Dispatch(39760, "living_part", raye));
            CollectionAssert.AreEqual(new[] { Resolve("ed_79760_torture_process_L131", "Raye") }, Dispatch(79760, "torture_process", raye));
            CollectionAssert.AreEqual(new[] { Resolve("ed_79761_torture_process_L146", "Raye") }, Dispatch(79761, "torture_process", raye));
            CollectionAssert.AreEqual(new[] { Resolve("ed_99760_torture_process_L156", "Raye") }, Dispatch(99760, "torture_process", raye));

            // 59760-59762: single cell shows intro+captive; two linked cells (frame=2, then frame=1) print intro once.
            foreach (var (card, introKey, captiveKey) in new[] {
                (59760, "ed_59760_living_part_L183", "ed_59760_living_part_L195"),
                (59761, "ed_59761_living_part_L209", "ed_59761_living_part_L221"),
                (59762, "ed_59762_living_part_L179", "ed_59762_living_part_L191")
            })
            {
                CollectionAssert.AreEqual(
                    new[] { Resolve(introKey, "Raye"), Resolve(captiveKey, "Raye") },
                    Dispatch(card, "living_part", raye, frame: 0));
                CollectionAssert.AreEqual(
                    new[] { Resolve(introKey, "Raye"), Resolve(captiveKey, "Raye") },
                    Dispatch(card, "living_part", raye, frame: 2));
                CollectionAssert.AreEqual(
                    new[] { Resolve(captiveKey, "Ash") },
                    Dispatch(card, "living_part", ash, frame: 1));
            }

            // 99761: single cell shows captive+repair; two linked cells (frame=2, then frame=1) print repair closing once at the end.
            CollectionAssert.AreEqual(
                new[] { Resolve("ed_99761_living_part_L163", "Raye"), Resolve("ed_99761_living_part_L168", "Raye") },
                Dispatch(99761, "living_part", raye, frame: 0));
            CollectionAssert.AreEqual(
                new[] { Resolve("ed_99761_living_part_L163", "Raye") },
                Dispatch(99761, "living_part", raye, frame: 2));
            CollectionAssert.AreEqual(
                new[] { Resolve("ed_99761_living_part_L163", "Ash"), Resolve("ed_99761_living_part_L168", "Ash") },
                Dispatch(99761, "living_part", ash, frame: 1));
        }
        finally
        {
            scr_UpdateHandler.current = update;
            scr_System_CampaignManager.current = campaign;
            scr_System_Serializer.current = serializer;
            scr_System_CentralControl.current = control;
            scr_System_Time.current = time;
            dictionary.SetValue(null, oldDictionary);
            cache.SetValue(null, oldCache);
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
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

    [Test]
    public void EraDuelEventLinesResolveTargetPlaceholders()
    {
        var bareToken = new System.Text.RegularExpressions.Regex(@"\$([a-zA-Z0-9_]+)\$");
        var dottedToken = new System.Text.RegularExpressions.Regex(@"\$([a-zA-Z0-9_]+)\.([a-zA-Z0-9_]+)\$");
        var validProps = new HashSet<string> { "firstname", "name", "refID", "room_name", "nameCount" };
        var errors = new List<string>();
        string dir = EraDuelEventsDir();
        int checkedPacks = 0;

        foreach (string evPath in Directory.GetFiles(dir, "*_Events.json"))
        {
            string locPath = evPath.Substring(0, evPath.Length - "_Events.json".Length) + "_Events_loc.json";
            if (!File.Exists(locPath)) continue;
            checkedPacks++;
            var evDoc = JObject.Parse(File.ReadAllText(evPath));
            var locEntries = JObject.Parse(File.ReadAllText(locPath))["Dictionary"]?["Entries"];
            if (locEntries == null) continue;

            foreach (var ev in evDoc["Events"]["list"])
            {
                string id = (string)ev["ID"];
                var refKeys = new HashSet<string>(
                    ev.SelectTokens("TargetValidators[*].refKeys[*]").Values<string>());
                var lineKeys = new HashSet<string>();
                foreach (var node in ev["events"])
                {
                    string lineKey = (string)node["line"];
                    if (!string.IsNullOrEmpty(lineKey)) lineKeys.Add(lineKey);
                    foreach (var seg in node.SelectTokens("options[*].apSegmentLines[*]").Values<string>())
                        if (!string.IsNullOrEmpty(seg)) lineKeys.Add(seg);
                }

                foreach (string lineKey in lineKeys)
                {
                    foreach (string lang in new[] { "zh-cn", "en-us" })
                    {
                        string text = (string)locEntries[lang]?[lineKey];
                        if (string.IsNullOrEmpty(text)) continue;

                        foreach (System.Text.RegularExpressions.Match m in bareToken.Matches(text))
                        {
                            string tok = m.Groups[1].Value;
                            if (refKeys.Contains(tok))
                                errors.Add($"{id} ({lang} {lineKey}): bare placeholder ${tok}$ matches TargetValidator refKey; use ${tok}.firstname$ or ${tok}.name$");
                        }

                        foreach (System.Text.RegularExpressions.Match m in dottedToken.Matches(text))
                        {
                            string refKey = m.Groups[1].Value;
                            string prop = m.Groups[2].Value;
                            if (refKey != "self" && !refKeys.Contains(refKey))
                                errors.Add($"{id} ({lang} {lineKey}): placeholder ${refKey}.{prop}$ references unknown refKey (bound: {string.Join(", ", refKeys)})");
                            if (!validProps.Contains(prop))
                                errors.Add($"{id} ({lang} {lineKey}): placeholder ${refKey}.{prop}$ uses unknown property '{prop}'");
                        }
                    }
                }
            }
        }

        Assert.Greater(checkedPacks, 0, "Expected EraDuel_nsfw packs to be scanned.");
        Assert.IsEmpty(errors, string.Join("\n", errors));

        // Runtime verification that ParseEventEntry resolves both alphabetic and digit-suffixed refKeys.
        var host = new GameObject("PlaceholderCheckHost");
        host.SetActive(false);
        var prevTime = scr_System_Time.current;
        var owner = ScriptableObject.CreateInstance<Character_Trainable>();
        var idol = ScriptableObject.CreateInstance<Character_Trainable>();
        var actress1 = ScriptableObject.CreateInstance<Character_Trainable>();
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var oldCache = cache.GetValue(null);
        try
        {
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            owner.FirstName = "Producer";
            idol.FirstName = "Cutia";
            actress1.FirstName = "Madonna";
            cache.SetValue(null, new Dictionary<string, string>
            {
                ["Producer"] = "Producer",
                ["Cutia"] = "Cutia",
                ["Madonna"] = "Madonna",
                ["test_sc_line"] = "$owner.firstname$ meets $idol.firstname$ and $actress1.firstname$"
            });
            var ev = new EventInstance(null, "", "", immediateInit: false);
            ev.Targets["owner"] = new List<Character_Trainable> { owner };
            ev.Targets["idol"] = new List<Character_Trainable> { idol };
            ev.Targets["actress1"] = new List<Character_Trainable> { actress1 };
            string parsed = UtilityEX.ParseEventEntry(ev, "test_sc_line");
            Assert.AreEqual("Producer meets Cutia and Madonna", parsed);
        }
        finally
        {
            cache.SetValue(null, oldCache);
            scr_System_Time.current = prevTime;
            UnityEngine.Object.DestroyImmediate(owner);
            UnityEngine.Object.DestroyImmediate(idol);
            UnityEngine.Object.DestroyImmediate(actress1);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }
}
