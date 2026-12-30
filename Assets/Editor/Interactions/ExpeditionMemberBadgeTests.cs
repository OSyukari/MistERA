using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class ExpeditionMemberBadgeTests
{
    private const BindingFlags NonPublicInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags AllInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private sealed class TestHarness : IDisposable
    {
        private readonly scr_System_CampaignManager previousCampaign;
        private readonly scr_System_CentralControl previousControl;
        private readonly scr_System_Time previousTime;
        private readonly scr_System_Serializer previousSerializer;
        private readonly scr_UpdateHandler previousUpdateHandler;
        private readonly LocalizeDictionary previousLanguage;
        private readonly PropertyInfo languageProp;
        private readonly FieldInfo cacheField;
        private readonly object previousCache;
        private readonly GameObject host;
        private readonly List<Character_Trainable> createdCharas = new List<Character_Trainable>();

        public readonly scr_System_CampaignManager Campaign;
        public readonly Manageable PlayerFaction;
        public readonly Dictionary<int, Job> Jobs;
        public readonly Dictionary<int, Character_Trainable> CharaIndex;
        public readonly Map_Instance Map;
        public readonly Room_Instance CampRoom;
        public readonly Room_Instance BaseExitRoom;

        public TestHarness()
        {
            previousCampaign = scr_System_CampaignManager.current;
            previousControl = scr_System_CentralControl.current;
            previousTime = scr_System_Time.current;
            previousSerializer = scr_System_Serializer.current;
            previousUpdateHandler = scr_UpdateHandler.current;
            languageProp = typeof(LocalizeDictionary).GetProperty("Instance");
            previousLanguage = LocalizeDictionary.Instance;
            cacheField = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
            previousCache = cacheField.GetValue(null);

            host = new GameObject("ExpeditionMemberBadgeTests");
            host.SetActive(false);

            Campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            serializer.MasterList = new MasterList();
            var raceDict = new System.Collections.Concurrent.ConcurrentDictionary<string, Humanoid_Race>();
            raceDict["humanRace_human"] = new Humanoid_Race { ID = "humanRace_human" };
            typeof(Humanoid_Race_Index).GetField("_List", NonPublicInstance).SetValue(serializer.MasterList.humanoid_Races, raceDict);

            Map = new Map_Instance();
            typeof(scr_System_CampaignManager).GetField("map", NonPublicInstance).SetValue(Campaign, Map);
            Jobs = new Dictionary<int, Job>();
            typeof(scr_System_CampaignManager).GetField("Index_JobReferenceID", NonPublicInstance).SetValue(Campaign, Jobs);
            CharaIndex = new Dictionary<int, Character_Trainable>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", NonPublicInstance).SetValue(Campaign, CharaIndex);
            typeof(scr_System_CampaignManager).GetField("registeredPackagesByRoom", NonPublicInstance)
                ?.SetValue(Campaign, new Dictionary<int, List<ActionPackage>>());
            typeof(scr_System_CampaignManager).GetField("deletedRefIDs", NonPublicInstance)
                ?.SetValue(Campaign, new List<int>());

            CampRoom = new Room_Instance();
            typeof(Room_Instance).GetField("refID", AllInstance)?.SetValue(CampRoom, 100);
            BaseExitRoom = new Room_Instance();
            typeof(Room_Instance).GetField("refID", AllInstance)?.SetValue(BaseExitRoom, 101);
            typeof(Room_Instance).GetField("nameOverride", AllInstance)?.SetValue(BaseExitRoom, "基地出口");
            var rooms = (Dictionary<int, Room_Instance>)typeof(Map_Instance).GetField("Rooms", NonPublicInstance).GetValue(Map);
            rooms[100] = CampRoom;
            rooms[101] = BaseExitRoom;

            var dictionary = host.AddComponent<LocalizeDictionary>();
            dictionary.Index.cachedLang = "zh-cn";
            languageProp.SetValue(null, dictionary);
            cacheField.SetValue(null, new Dictionary<string, string>
            {
                ["ui_management_expedition_member_blocked"] = "$name$（$reason$）",
                ["ui_management_expedition_readiness_ready"] = "远征状态：可响应召集",
                ["ui_management_expedition_readiness_blocked"] = "远征状态：暂无法响应召集（$reason$）",
                ["ui_management_expedition_readiness_stats"] = "HP $hp$/$maxHp$ | 体力 $st$% | 精力 $en$%",
                ["ui_management_expedition_readiness_otherParties"] = "已编入其他远征队：$parties$",
                ["ui_management_expedition_reason_mia"] = "失踪中",
                ["ui_management_expedition_reason_activeParty"] = "行动中：$party$",
                ["ui_management_expedition_reason_assignedParty"] = "已编入：$parties$",
                ["ui_management_expedition_partyList_sep"] = "、",
                ["ui_management_expedition_reason_occupied"] = "正在其他远征队",
                ["ui_management_expedition_reason_sleeping"] = "正在睡眠",
                ["ui_management_expedition_reason_notAtCamp"] = "未到达集合点",
                ["chara_currentjob_returning"] = "返回$room$",
                ["exp_event_returning"] = "$names$正在返回",
                ["ui_management_expeditionJob_end"] = "探索结束",
                ["ui_management_expedition_mainLog_returned_empty"] = "【远征归来 - $party$】$expName$探索结束。",
                ["ui_entry_memory_sleep_end"] = "醒来了",
            });

            PlayerFaction = new Manageable();
            PlayerFaction.ID = "player_home";
            PlayerFaction.ManagerRefs.Add(0);
            typeof(Manageable).GetField("mainExit_cache", NonPublicInstance)?.SetValue(PlayerFaction, BaseExitRoom);

            // Minimal player character so ApplyWakeup / PostPlayerExpeditionLog have a valid Player reference.
            var player = CreateCharacter(0, "John");
            Map.charaRoomRef[0] = 101;
            CampRoom.RoomCharaRefs.Remove(0);
            BaseExitRoom.RoomCharaRefs.Add(0);
        }

        public Character_Trainable CreateCharacter(int refId, string firstName, bool sleeping = false, bool unconscious = false)
        {
            var c = ScriptableObject.CreateInstance<Character_Trainable>();
            createdCharas.Add(c);
            typeof(Character_Trainable).GetField("referenceID", NonPublicInstance).SetValue(c, refId);
            c.FirstName = firstName;
            typeof(Character_Trainable).GetField("resolvedRaceTemplates", NonPublicInstance)
                .SetValue(c, new List<Humanoid_RaceTemplate>().AsReadOnly());
            typeof(StatsManager).GetField("owner", NonPublicInstance).SetValue(c.Stats, c);
            c.Memory = new MemoryManager(c);
            c.Relationships = new RelationshipManager(c);
            typeof(RelationshipManager).GetField("_personality", NonPublicInstance)?.SetValue(c.Relationships, new Character_Personality());
            typeof(Character_Trainable).GetField("interactionJobPointer", NonPublicInstance)?.SetValue(c, new Job_CharaCOM());

            var statuses = (Dictionary<string, Status_Instance>)typeof(StatsManager)
                .GetField("_statusInstances", NonPublicInstance).GetValue(c.Stats);

            if (sleeping)
            {
                var sleepBase = new Status_Base();
                sleepBase.statusID = StatsUtility.Status_Sleeping;
                sleepBase.variants.Add(new Status_Base.Variant());
                var sleepStatus = new Status_Instance();
                typeof(Status_Instance).GetField("baseRef", NonPublicInstance).SetValue(sleepStatus, sleepBase);
                typeof(Status_Instance).GetField("severity", NonPublicInstance).SetValue(sleepStatus, 1f);
                sleepStatus.ReEstablishParent(c.Stats);
                statuses[StatsUtility.Status_Sleeping] = sleepStatus;
            }

            if (unconscious)
            {
                var statusesEx = (Dictionary<string, StatusEx_Instance>)typeof(StatsManager)
                    .GetField("_statusInstancesEx", NonPublicInstance).GetValue(c.Stats);
                var ucBase = new StatusEx_Base();
                ucBase.statusID = "test_unconscious";
                ucBase.variationMode = new StatusEx_Base.Variations();
                var ucVariant = new StatusEx_Base.Variant();
                ucVariant.tags.Add(StatsUtility.Stat_Tag_Unconscious);
                ucBase.variants.Add(ucVariant);
                var ucStatus = new StatusEx_Instance();
                typeof(StatusEx_Instance).GetField("baseRef", NonPublicInstance).SetValue(ucStatus, ucBase);
                ucStatus.ReEstablishParent(c.Stats);
                statusesEx["test_unconscious"] = ucStatus;
                typeof(StatsManager).GetField("_list_statusInstacesEX", NonPublicInstance)?.SetValue(c.Stats, null);
            }

            CharaIndex[refId] = c;
            Map.charaRoomRef[refId] = 100;
            CampRoom.RoomCharaRefs.Add(refId);
            return c;
        }

        public Manageable_Party CreateParty(int jobRefId, string id, string displayName, Manageable owner, Job_Expedition.ExpeditionStatus status, bool hasExpedition = true)
        {
            var party = new Manageable_Party();
            party.ID = id;
            party.FactionDisplayName = displayName;
            party.OwnerFaction = owner;
            typeof(Manageable_Party).GetField("_room", NonPublicInstance)?.SetValue(party, CampRoom);

            var job = new Job_Expedition();
            typeof(Job).GetField("jobRefID", NonPublicInstance).SetValue(job, jobRefId);
            job.FactionOwner = party;
            typeof(Job).GetField("factionOwner", NonPublicInstance).SetValue(job, party);
            job.status = status;
            if (status != Job_Expedition.ExpeditionStatus.inactive)
            {
                typeof(Job_Expedition).GetField("_expeditionActive", NonPublicInstance)?.SetValue(job, true);
            }
            if (hasExpedition)
            {
                typeof(Job_Expedition).GetField("_exp", NonPublicInstance).SetValue(job, new ExpeditionInstance());
            }

            typeof(Manageable_Party).GetField("innerJobRef", NonPublicInstance).SetValue(party, jobRefId);
            typeof(Manageable_Party).GetField("_job", NonPublicInstance).SetValue(party, job);
            Jobs[jobRefId] = job;
            return party;
        }

        public void RosterMember(Manageable_Party party, Character_Trainable c)
        {
            var guestStatus = (Dictionary<int, string>)typeof(Manageable_Party)
                .GetField("charaGuestStatus", NonPublicInstance).GetValue(party);
            guestStatus[c.RefID] = "member";
            typeof(Manageable_Party).GetField("_managedChara", NonPublicInstance)?.SetValue(party, null);
            party.SetTeamComp(c.RefID, Manageable_Party.PartyComposition.frontline);
            if (party.OwnerFaction != null)
            {
                var ownerGuest = (Dictionary<int, string>)typeof(Manageable)
                    .GetField("charaGuestStatus", NonPublicInstance).GetValue(party.OwnerFaction);
                if (ownerGuest != null && !ownerGuest.ContainsKey(c.RefID)) ownerGuest[c.RefID] = "member";
            }
            c.FactionManager.AddPartyTracker(party);
        }

        public void Dispose()
        {
            scr_System_CampaignManager.current = previousCampaign;
            scr_System_CentralControl.current = previousControl;
            scr_System_Time.current = previousTime;
            scr_System_Serializer.current = previousSerializer;
            scr_UpdateHandler.current = previousUpdateHandler;
            languageProp.SetValue(null, previousLanguage);
            cacheField.SetValue(null, previousCache);
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var c in createdCharas)
            {
                if (c != null) UnityEngine.Object.DestroyImmediate(c);
            }
        }
    }

    [Test]
    public void SleepingMemberInQueuedPartyShowsCombinedBadgeInOtherParty()
    {
        using (var h = new TestHarness())
        {
            var hanako = h.CreateCharacter(10, "花子", sleeping: true);
            var party2 = h.CreateParty(201, "party_2", "远征队 2", h.PlayerFaction, Job_Expedition.ExpeditionStatus.queued);
            var party3 = h.CreateParty(202, "party_3", "远征队 3", h.PlayerFaction, Job_Expedition.ExpeditionStatus.inactive);
            h.RosterMember(party2, hanako);

            Assert.AreEqual("花子（已编入：远征队 2 · 正在睡眠）", party3.Job.GetMemberSelectLabel(hanako));
            Assert.AreEqual("花子（正在睡眠）", party2.Job.GetMemberSelectLabel(hanako));

            string tooltip = party3.Job.GetMemberReadinessTooltip(hanako);
            StringAssert.Contains("远征状态：暂无法响应召集（正在睡眠）", tooltip);
            StringAssert.Contains("已编入其他远征队：远征队 2", tooltip);
        }
    }

    [Test]
    public void AwakeMemberInMultipleNonActivePartiesListsAllWithoutBlockingMuster()
    {
        using (var h = new TestHarness())
        {
            var hanako = h.CreateCharacter(11, "花子", sleeping: false);
            var party2 = h.CreateParty(203, "party_2", "远征队 2", h.PlayerFaction, Job_Expedition.ExpeditionStatus.queued);
            var party4 = h.CreateParty(204, "party_4", "远征队 4", h.PlayerFaction, Job_Expedition.ExpeditionStatus.inactive, hasExpedition: false);
            var party3 = h.CreateParty(205, "party_3", "远征队 3", h.PlayerFaction, Job_Expedition.ExpeditionStatus.inactive);
            h.RosterMember(party2, hanako);
            h.RosterMember(party4, hanako);

            Assert.AreEqual("花子（已编入：远征队 2、远征队 4）", party3.Job.GetMemberSelectLabel(hanako));
            Assert.AreEqual("", party3.Job.GetMusterBlockerReason(hanako, checkCampRoom: true));

            string tooltip = party3.Job.GetMemberReadinessTooltip(hanako);
            StringAssert.Contains("远征状态：可响应召集", tooltip);
            StringAssert.Contains("已编入其他远征队：远征队 2、远征队 4", tooltip);
        }
    }

    [Test]
    public void ActivePartyMemberShowsActiveTagAndCombinesPersonalBlocker()
    {
        using (var h = new TestHarness())
        {
            var ako = h.CreateCharacter(12, "亚子", sleeping: false);
            var momoka = h.CreateCharacter(13, "桃香", sleeping: true);
            var party1 = h.CreateParty(206, "party_1", "远征队 1", h.PlayerFaction, Job_Expedition.ExpeditionStatus.gathering);
            var party3 = h.CreateParty(207, "party_3", "远征队 3", h.PlayerFaction, Job_Expedition.ExpeditionStatus.inactive);

            h.RosterMember(party1, ako);
            ako.FactionManager.CurrentParty = party1;
            h.RosterMember(party1, momoka);
            momoka.FactionManager.CurrentParty = party1;

            Assert.AreEqual("亚子（行动中：远征队 1）", party3.Job.GetMemberSelectLabel(ako));
            Assert.AreEqual("桃香（行动中：远征队 1 · 正在睡眠）", party3.Job.GetMemberSelectLabel(momoka));
            Assert.AreEqual("正在其他远征队", party3.Job.GetMusterBlockerReason(ako, checkCampRoom: true));
        }
    }

    [Test]
    public void MiaMemberShowsMiaInEditPanelTooltipAndMusterBlocker()
    {
        using (var h = new TestHarness())
        {
            var ako = h.CreateCharacter(14, "亚子", sleeping: true);
            var aiOwner = new Manageable { ID = "wreck_faction" };
            var miaParty = h.CreateParty(208, "mia_1", "战舰残骸", aiOwner, Job_Expedition.ExpeditionStatus.active);
            var party1 = h.CreateParty(209, "party_1", "远征队 1", h.PlayerFaction, Job_Expedition.ExpeditionStatus.gathering);

            ako.FactionManager.CurrentLockedParty = miaParty;

            Assert.AreEqual("亚子（失踪中）", party1.Job.GetMemberSelectLabel(ako));
            Assert.AreEqual("失踪中", party1.Job.GetMusterBlockerReason(ako, checkCampRoom: false));
            Assert.AreEqual("失踪中", party1.Job.GetMusterBlockerReason(ako, checkCampRoom: true));
            StringAssert.Contains("远征状态：暂无法响应召集（失踪中）", party1.Job.GetMemberReadinessTooltip(ako));
        }
    }

    [Test]
    public void DictionaryUIContainsAllExpeditionBadgeKeysInZhAndEn()
    {
        string path = Path.Combine(Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_UI.json");
        var root = JObject.Parse(File.ReadAllText(path));
        string[] requiredKeys =
        {
            "ui_management_expedition_readiness_otherParties",
            "ui_management_expedition_reason_mia",
            "ui_management_expedition_reason_activeParty",
            "ui_management_expedition_reason_assignedParty",
            "ui_management_expedition_partyList_sep",
        };

        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            var entries = (JObject)root["Dictionary"]?["Entries"]?[lang];
            Assert.IsNotNull(entries, $"Missing language section '{lang}' in dictionary_UI.json");
            foreach (string key in requiredKeys)
            {
                string val = entries[key]?.ToString();
                Assert.IsFalse(string.IsNullOrEmpty(val), $"Missing or empty key '{key}' in '{lang}'");
            }
        }
    }

    [Test]
    public void ReturningExpeditionWakesSleepersJoinsGroupTeleportAndCarriesUnconsciousHome()
    {
        using (var h = new TestHarness())
        {
            var ayane = h.CreateCharacter(20, "绫音", sleeping: false);
            var ako = h.CreateCharacter(21, "亚子", sleeping: true);
            var himari = h.CreateCharacter(22, "日鞠", unconscious: true);
            var temp = h.CreateCharacter(23, "临时敌方", sleeping: false);
            temp.isTemporaryActor = true;

            var party = h.CreateParty(301, "party_return", "远征队 1", h.PlayerFaction, Job_Expedition.ExpeditionStatus.returning);
            h.RosterMember(party, ayane);
            h.RosterMember(party, ako);
            h.RosterMember(party, himari);
            ayane.FactionManager.CurrentParty = party;
            ako.FactionManager.CurrentParty = party;
            himari.FactionManager.CurrentParty = party;

            // UpdateStatus wakes sleepers and recalls conscious camp members onto Job_Expedition.
            LogAssert.Expect(LogType.Error, "亚子 error no consciousness memory");
            party.Job.UpdateStatus(16, 30, tickPackage: false);

            Assert.IsFalse(ako.isSleeping, "Sleeping camp member should be woken before returning");
            Assert.AreEqual(party.Job, ayane.CurrentJob, "Awake resting member should be recalled to Job_Expedition");
            Assert.AreEqual(party.Job, ako.CurrentJob, "Woken member should be recalled to Job_Expedition");
            Assert.IsNull(himari.CurrentJob, "Unconscious member should not be recalled to drive the return AP");

            // Both conscious members create/join a single ActionPackage_ExpeditionReturn.
            Assert.IsTrue(party.Job.UpdateActorPackage(ayane, out _));
            Assert.IsTrue(party.Job.UpdateActorPackage(ako, out _));

            var activePackages = party.Job.ActivePackages;
            var returnPackages = activePackages.FindAll(p => p is ActionPackage_ExpeditionReturn);
            Assert.AreEqual(1, returnPackages.Count, "All conscious returning members should share one return AP");
            var ret = (ActionPackage_ExpeditionReturn)returnPackages[0];
            Assert.AreEqual($"返回{h.BaseExitRoom.DisplayName}", ret.DisplayName);
            CollectionAssert.AreEquivalent(new[] { ayane.RefID, ako.RefID }, ret.actorRefs);

            // Executing the shared return AP moves all non-temporary/non-hidden participants (including unconscious Himari) to base and concludes.
            LogAssert.Expect(LogType.Error, "Detected chara 临时敌方 inside player_home_远征队 1, unregistering");
            typeof(ActionPackage_ExpeditionReturn)
                .GetMethod("Execution", NonPublicInstance)
                .Invoke(ret, new object[] { null, null });

            Assert.AreEqual(h.BaseExitRoom.RefID, h.Map.charaRoomRef[ayane.RefID]);
            Assert.AreEqual(h.BaseExitRoom.RefID, h.Map.charaRoomRef[ako.RefID]);
            Assert.AreEqual(h.BaseExitRoom.RefID, h.Map.charaRoomRef[himari.RefID], "Unconscious teammate must be carried back to base");
            Assert.IsFalse(h.Map.charaRoomRef.ContainsKey(temp.RefID), "Temporary actor must not be moved to base (unregistered by ExpeditionEnd)");
            Assert.AreEqual(Job_Expedition.ExpeditionStatus.inactive, party.Job.status);
            Assert.IsNull(ayane.FactionManager.CurrentParty);
            Assert.IsNull(ako.FactionManager.CurrentParty);
            Assert.IsNull(himari.FactionManager.CurrentParty);
        }
    }

    [Test]
    public void ReturningExpeditionWaitsWhenAllMembersUnconscious()
    {
        using (var h = new TestHarness())
        {
            var himari = h.CreateCharacter(24, "日鞠", unconscious: true);
            var party = h.CreateParty(302, "party_ko", "远征队 KO", h.PlayerFaction, Job_Expedition.ExpeditionStatus.returning);
            h.RosterMember(party, himari);
            himari.FactionManager.CurrentParty = party;

            party.Job.UpdateStatus(16, 30, tickPackage: false);

            Assert.AreEqual(Job_Expedition.ExpeditionStatus.returning, party.Job.status, "Should wait when no member is conscious");
            Assert.IsNull(himari.CurrentJob);
            Assert.AreEqual(h.CampRoom.RefID, h.Map.charaRoomRef[himari.RefID]);
        }
    }

    [Test]
    public void BankedEventRecallIncludesAwakeCampMembersAndExcludesSleepers()
    {
        using (var h = new TestHarness())
        {
            var sleeper = h.CreateCharacter(25, "花子", sleeping: true);
            var awake = h.CreateCharacter(26, "桃香", sleeping: false);
            var party = h.CreateParty(303, "party_ev", "远征队 EV", h.PlayerFaction, Job_Expedition.ExpeditionStatus.resting);
            h.RosterMember(party, sleeper);

            var entry = new ExpeditionMessageEntry
            {
                unresolved = new SerializableEventPackage
                {
                    eventID = "test_exp_event",
                    isResolved = false,
                    isSelfRelease = false,
                    keepTargetsOffJob = false,
                }
            };
            party.Job.ExpeditionResults[new DateTime(1980, 8, 4, 12, 0, 0)] = new List<ExpeditionMessageEntry> { entry };

            Assert.IsFalse(party.Job.HasAwakeCampMembersForResolve(entry), "Only sleeping member at camp should not unlock resolve");

            h.RosterMember(party, awake);
            Assert.IsTrue(party.Job.HasAwakeCampMembersForResolve(entry), "Awake resting member at camp should unlock resolve");

            party.Job.RecallAwakeCampMembersForResolve(entry);

            Assert.AreEqual(party.Job, awake.CurrentJob, "Awake member should be recalled to Job_Expedition");
            Assert.IsNull(sleeper.CurrentJob, "Sleeping member should remain off Job_Expedition");
            CollectionAssert.Contains(entry.Characters, awake.RefID);
            CollectionAssert.DoesNotContain(entry.Characters, sleeper.RefID);
            CollectionAssert.Contains(entry.unresolved.Targets["party"], awake.RefID);
            CollectionAssert.Contains(entry.unresolved.Targets["teamA_frontline"], awake.RefID);
        }
    }

    [Test]
    public void DictionaryCharactersContainsReturningKeyInZhAndEn()
    {
        string path = Path.Combine(Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_Characters.json");
        var root = JObject.Parse(File.ReadAllText(path));
        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            var entries = (JObject)root["Dictionary"]?["Entries"]?[lang];
            Assert.IsNotNull(entries, $"Missing language section '{lang}' in dictionary_Characters.json");
            string val = entries["chara_currentjob_returning"]?.ToString();
            Assert.IsFalse(string.IsNullOrEmpty(val), $"Missing or empty key 'chara_currentjob_returning' in '{lang}'");
            StringAssert.Contains("$room$", val);
        }
    }

    [Test]
    public void RescueConditionTextListsMatchingExplorableLocationNamesInsteadOfRawKeywords()
    {
        using (var h = new TestHarness())
        {
            var dict = (Dictionary<string, string>)typeof(LocalizeDictionary)
                .GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic)
                .GetValue(null);
            dict["ui_management_expedition_rescueCondition_expRate"] = "通过派遣其他小队探索以下地点，积累足够的探索进度后即可触发救援事件：\n$locations$";
            dict["ui_management_expedition_rescueCondition_noLocations"] = "当前暂无可派遣救援的探索地点";
            dict["expedition_Utnapishtim_cargo"] = "生命守护者 货运区";
            dict["expedition_Utnapishtim_engines"] = "生命守护者 引擎室";
            dict["expedition_Utnapishtim_wreck"] = "生命守护者 战舰残骸";
            dict["expedition_no_rescue"] = "禁止救援地点";
            dict["expedition_other_faction"] = "外部地点";

            h.PlayerFaction.explorationKeywords = new List<string> { "Utnapishtim" };

            var missing = new Expedition
            {
                ExpeditionID = "expedition_Utnapishtim_wreck",
                MaxExplorationRate = 1200,
                isUnique = true,
                canExplore = false,
                keywords = new List<string> { "Utnapishtim" }
            };
            var catalog = new List<Expedition>
            {
                missing,
                new Expedition { ExpeditionID = "expedition_Utnapishtim_engines", isUnique = true, canExplore = true, keywords = new List<string> { "Utnapishtim" } },
                new Expedition { ExpeditionID = "expedition_Utnapishtim_cargo", isUnique = true, canExplore = true, keywords = new List<string> { "Utnapishtim" } },
                new Expedition { ExpeditionID = "expedition_no_rescue", isUnique = true, canExplore = false, keywords = new List<string> { "Utnapishtim" } },
                new Expedition { ExpeditionID = "expedition_other_faction", isUnique = true, canExplore = true, keywords = new List<string> { "OtherRegion" } }
            };

            string text = missing.GetRescueConditionText(h.PlayerFaction, catalog);

            StringAssert.Contains("生命守护者 引擎室", text);
            StringAssert.Contains("生命守护者 货运区", text);
            StringAssert.DoesNotContain("Utnapishtim", text);
            StringAssert.DoesNotContain("生命守护者 战舰残骸", text);
            StringAssert.DoesNotContain("禁止救援地点", text);
            StringAssert.DoesNotContain("外部地点", text);
        }
    }

    [Test]
    public void RescueConditionTextFallsBackWhenNoMatchingRescueLocationsExist()
    {
        using (var h = new TestHarness())
        {
            var dict = (Dictionary<string, string>)typeof(LocalizeDictionary)
                .GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic)
                .GetValue(null);
            dict["ui_management_expedition_rescueCondition_expRate"] = "探索：\n$locations$";
            dict["ui_management_expedition_rescueCondition_noLocations"] = "当前暂无可派遣救援的探索地点";

            var missing = new Expedition
            {
                ExpeditionID = "expedition_Utnapishtim_wreck",
                MaxExplorationRate = 1200,
                keywords = new List<string> { "Utnapishtim" }
            };

            string text = missing.GetRescueConditionText(h.PlayerFaction, new List<Expedition>());
            Assert.AreEqual("当前暂无可派遣救援的探索地点", text);
        }
    }

    [Test]
    public void DictionaryUIContainsRescueConditionLocationKeysInZhAndEn()
    {
        string path = Path.Combine(Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_UI.json");
        var root = JObject.Parse(File.ReadAllText(path));
        foreach (string lang in new[] { "zh-cn", "en-us" })
        {
            var entries = (JObject)root["Dictionary"]?["Entries"]?[lang];
            Assert.IsNotNull(entries, $"Missing language section '{lang}' in dictionary_UI.json");
            string expRate = entries["ui_management_expedition_rescueCondition_expRate"]?.ToString();
            string noLoc = entries["ui_management_expedition_rescueCondition_noLocations"]?.ToString();
            Assert.IsFalse(string.IsNullOrEmpty(expRate), $"Missing ui_management_expedition_rescueCondition_expRate in '{lang}'");
            Assert.IsFalse(string.IsNullOrEmpty(noLoc), $"Missing ui_management_expedition_rescueCondition_noLocations in '{lang}'");
            StringAssert.Contains("$locations$", expRate);
            StringAssert.DoesNotContain("$keyword$", expRate);
        }
    }

    private static void SetupSameHourExpeditionEnv(TestHarness h, Manageable_Party party)
    {
        var dict = (Dictionary<string, string>)typeof(LocalizeDictionary)
            .GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic)
            .GetValue(null);
        dict["ui_management_expedition_reason_cannotFight"] = "无法战斗";
        dict["ui_management_expeditionJob_start"] = "准备出发";
        dict["ui_management_expeditionJob_cancel_cannotFight"] = "$names$无法战斗";
        dict["ui_management_expedition_mainLog_musterFailed"] = "【远征延后 - $party$】$expName$（$details$）";

        scr_System_Time.current.LoadSerializable(new scr_System_Time_Serializable
        {
            startDate = new DateTime(1980, 8, 1, 7, 0, 0),
            currentDate = new DateTime(1980, 8, 4, 7, 0, 0),
        });

        var mapPlans = scr_System_Serializer.current.MasterList.MapPlans;
        var memberTypes = (Dictionary<string, MemberType>)mapPlans.GetType()
            .GetField("ID_Dictionary_MemberType", AllInstance)
            .GetValue(mapPlans);
        memberTypes[FactionUtility.MemberTypeID_Member] = new MemberType { ID = FactionUtility.MemberTypeID_Member };
        memberTypes[FactionUtility.MemberTypeID_None] = new MemberType { ID = FactionUtility.MemberTypeID_None };

        var expBase = new Expedition { ExpeditionID = "test_exp", DurationHour = 4 };
        typeof(ExpeditionInstance).GetField("_base", NonPublicInstance).SetValue(party.Job.Expedition, expBase);
        party.StartHour = 7;
    }

    private static void RosterMemberInOwnerFaction(TestHarness h, Manageable_Party party, Character_Trainable c)
    {
        h.RosterMember(party, c);
        var schedulesField = typeof(Manageable).GetField("charaSchedules", AllInstance);
        var schedules = schedulesField?.GetValue(party.OwnerFaction) as Dictionary<int, Manageable.Job_Schedule>;
        if (schedules == null)
        {
            schedules = new Dictionary<int, Manageable.Job_Schedule>();
            schedulesField?.SetValue(party.OwnerFaction, schedules);
        }
        if (!schedules.ContainsKey(c.RefID)) schedules[c.RefID] = new Manageable.Job_Schedule();
        typeof(Manageable).GetField("managedChara", NonPublicInstance)?.SetValue(party.OwnerFaction, null);
    }

    [Test]
    public void SameHourArmingWhileMemberAsleepEntersGatheringAndTrimsSleep()
    {
        using (var h = new TestHarness())
        {
            // Starts in CampRoom (which is party.MainExit) to also verify gathering waits while she is asleep.
            var hanako = h.CreateCharacter(1, "花子", sleeping: true, unconscious: true);
            var sleepStatus = hanako.Stats.GetStatusByStringMatch(StatsUtility.Status_Sleeping);
            sleepStatus.duration = 120;

            var party = h.CreateParty(201, "party_2", "远征队 2", h.PlayerFaction, Job_Expedition.ExpeditionStatus.inactive);
            SetupSameHourExpeditionEnv(h, party);
            RosterMemberInOwnerFaction(h, party, hanako);

            party.Job.ExpeditionActive = true;
            party.Job.UpdateStatus(-1, -1, false);

            Assert.AreEqual(Job_Expedition.ExpeditionStatus.gathering, party.Job.status,
                "Same-hour arming with a healthy sleeping member should enter gathering instead of failing on cannotFight");
            Assert.AreEqual(1, sleepStatus.duration,
                "WakeForExpeditions should trim active sleep duration to 1 minute so the member wakes on the next tick");
            Assert.AreEqual(119, hanako.ScheduledSleepMissingMinutes);
        }
    }

    [Test]
    public void SameHourArmingRespectsSleepUntilRestedAndReportsSleepingBlocker()
    {
        using (var h = new TestHarness())
        {
            var momoka = h.CreateCharacter(2, "桃香", sleeping: true, unconscious: true);
            var sleepStatus = momoka.Stats.GetStatusByStringMatch(StatsUtility.Status_Sleeping);
            sleepStatus.duration = 120;
            momoka.SleepUntilRested = true;

            var party = h.CreateParty(202, "party_2", "远征队 2", h.PlayerFaction, Job_Expedition.ExpeditionStatus.inactive);
            SetupSameHourExpeditionEnv(h, party);
            RosterMemberInOwnerFaction(h, party, momoka);

            party.Job.ExpeditionActive = true;
            party.Job.UpdateStatus(-1, -1, false);

            Assert.AreEqual(Job_Expedition.ExpeditionStatus.gathering, party.Job.status);
            Assert.AreEqual(120, sleepStatus.duration, "SleepUntilRested must not be trimmed");
            Assert.AreEqual("正在睡眠", party.Job.GetMusterBlockerReason(momoka, true),
                "Sleeping member should report 正在睡眠 rather than 无法战斗");
        }
    }

    [Test]
    public void NonSleepUnconsciousMemberStillFailsTryStartExpeditionAsCannotFight()
    {
        using (var h = new TestHarness())
        {
            var ako = h.CreateCharacter(3, "亚子", sleeping: false, unconscious: true);
            var party = h.CreateParty(203, "party_1", "远征队 1", h.PlayerFaction, Job_Expedition.ExpeditionStatus.inactive);
            SetupSameHourExpeditionEnv(h, party);
            RosterMemberInOwnerFaction(h, party, ako);

            party.Job.ExpeditionActive = true;
            party.Job.UpdateStatus(-1, -1, false);

            Assert.AreEqual(Job_Expedition.ExpeditionStatus.queued, party.Job.status,
                "Non-sleep unconscious member must still fail TryStartExpedition");
            Assert.AreEqual("无法战斗", party.Job.GetMusterBlockerReason(ako, true));
        }
    }

    [Test]
    public void SameHourArmingDuringTimestopStaysQueuedUntilTimeResumes()
    {
        using (var h = new TestHarness())
        {
            var hanako = h.CreateCharacter(4, "花子", sleeping: true, unconscious: true);
            var sleepStatus = hanako.Stats.GetStatusByStringMatch(StatsUtility.Status_Sleeping);
            sleepStatus.duration = 120;
            var ayane = h.CreateCharacter(5, "绫音", sleeping: false, unconscious: false);

            var party = h.CreateParty(204, "party_2", "远征队 2", h.PlayerFaction, Job_Expedition.ExpeditionStatus.inactive);
            SetupSameHourExpeditionEnv(h, party);
            RosterMemberInOwnerFaction(h, party, hanako);
            RosterMemberInOwnerFaction(h, party, ayane);

            scr_System_Time.current.timeStop = TimestopState.timestop;

            Assert.AreEqual(PartyAvailability.Inactive, party.Availability,
                "Both awake and sleeping members should remain queueable during timestop");

            party.Job.ExpeditionActive = true;
            party.Job.UpdateStatus(-1, -1, false);

            Assert.AreEqual(Job_Expedition.ExpeditionStatus.queued, party.Job.status,
                "Arming during timestop must stay queued without firing TryStartExpedition");
            Assert.AreEqual(120, sleepStatus.duration,
                "Sleep duration must not be trimmed while time is stopped");

            scr_System_Time.current.timeStop = TimestopState.normal;
            party.Job.UpdateStatus(-1, -1, false);

            Assert.AreEqual(Job_Expedition.ExpeditionStatus.gathering, party.Job.status,
                "Resuming time should immediately transition the queued same-hour party into gathering");
            Assert.AreEqual(1, sleepStatus.duration,
                "Resuming time should trim sleeping duration to 1 minute for gathering");
        }
    }
}
