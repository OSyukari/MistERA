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
                    Assert.AreEqual(12, option.apPreviews.Single().repeat);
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
        CollectionAssert.AreEquivalent(((JObject)loc["zh-cn"]).Properties().Select(p => p.Name), used);
        var laser = events.Single(e => (string)e["ID"] == "EraDuel_39904_laser");
        var branches = laser.SelectTokens("$.events[*].options[*].apSegmentLines").ToArray();
        CollectionAssert.AreEqual(new[] { "", "ed_39904_laser_1", "ed_39904_laser_2" }, branches[1].Values<string>());
        Assert.AreEqual(4, branches[0].Count());
        Assert.AreEqual("ed_39904_laser_0", (string)laser["events"][0]["line"]);

        // Removing numeric deltas must not consume the climax announcement.
        // The segment releases the deltas after its queued dialogue.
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
            Assert.IsFalse(Eligible(0, "aphrodisiac_counter"));
            Assert.IsFalse(Eligible(39913, "avatar"));
            identity.SetValue(body, resident);
            Assert.IsTrue(Eligible(39904, "laser"));
            Assert.IsTrue(Eligible(0, "arousal_set"));
            identity.SetValue(machine, resident);
            Assert.IsTrue(Eligible(39913, "avatar"));
            identity.SetValue(body, null);
            Assert.IsFalse(Eligible(39905, "provoke"));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(body);
            UnityEngine.Object.DestroyImmediate(machine);
            UnityEngine.Object.DestroyImmediate(resident);
        }
    }

    [Test]
    public void ExtraDeckModulesCheckTheRepresentedParticipantsOnly()
    {
        var source = ScriptableObject.CreateInstance<Character_Trainable>();
        var target = ScriptableObject.CreateInstance<Character_Trainable>();
        var owner = ScriptableObject.CreateInstance<Character_Trainable>();
        var opponent = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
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
            Assert.IsTrue(Eligible(59565, "capture"));
            Assert.IsFalse(Eligible(59565, "poison"), "The source cannot qualify a solo action.");
            Assert.IsFalse(Eligible(59771, "transform"));
            scopes["duelTargets"][0] = source;
            Assert.IsFalse(Eligible(79875, "chain"), "A single resident cannot be both actors.");
            Assert.IsTrue(Eligible(59771, "transform"));
            Assert.IsTrue(Eligible(59869, "stride"));
        }
        finally
        {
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
        var comIds = Directory.GetFiles(Path.Combine(Application.dataPath, "..", "Data", "COM_Defs", "COM_sex"), "*.json")
            .SelectMany(f => JObject.Parse(File.ReadAllText(f)).SelectTokens("$.COMs.list[*].ID").Values<string>())
            .ToHashSet();
        int totalEvents = 0;
        foreach (var prefix in new[] { "EraDogmarra", "EraMindControl", "EraGoblin", "EraMachines",
            "EraAlive", "EraLiveWin", "EraCrysisters", "EraSexPatron", "EraIndecenturion", "EraShadDOLL", "EraDragonmaid", "EraArgostars", "EraWaterKin", "EraPinzhen", "EraEcM", "EraGeneric", "EraTentacle", "EraSealedToys", "EraSugarRush",
            "EraASkyStriker", "EraSlime", "EraMIA", "EraBranded", "EraCrossSupport", "EraMatEvents",
            "EraSlavelswarm", "EraRogue", "EraHolstein", "EraIllusionEyes", "EraKaikanju" })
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
                    || id == "EraDuel_59530_reset" || id == "EraDuel_59535_heal"
                    || id is "EraDuel_88005_shield" or "EraDuel_88005_awaken" or "EraDuel_188009_generate"
                    or "EraDuel_59865_converted" or "EraDuel_59869_converted" or "EraDuel_79875_converted"
                    or "EraDuel_99720_converted" or "EraDuel_59866_search" or "EraDuel_59866_suppress"
                    or "EraDuel_59867_destroy" or "EraDuel_59868_recover" or "EraDuel_59868_negate"
                    or "EraDuel_79875_relics" or "EraDuel_99721_master" or "EraDuel_99721_unit"
                    or "EraDuel_59771_intercept")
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
