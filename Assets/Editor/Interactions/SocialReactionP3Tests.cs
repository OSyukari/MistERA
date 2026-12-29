using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class SocialReactionP3Tests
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
        var rels = new RelationshipManager();
        rels.ReEstablishParent(actor);
        actor.Relationships = rels;
        return actor;
    }

    [Test]
    public void P3_1_AllCharacterAttitudesHaveLocalizedNarrativeBeats()
    {
        var path = Path.Combine(ProjectRoot, "Data/RelationDefs/characterAttitudes.json");
        var root = JObject.Parse(File.ReadAllText(path));
        var attitudes = ((JArray)root["Character_Attitudes"]["list"]).OfType<JObject>().ToList();
        var zh = (JObject)root["Dictionary"]["Entries"]["zh-cn"];
        var en = (JObject)root["Dictionary"]["Entries"]["en-us"];
        Assert.GreaterOrEqual(attitudes.Count, 13);
        foreach (var att in attitudes)
        {
            var beatKey = (string)att["ID"] + "_beat";
            Assert.IsTrue(zh.ContainsKey(beatKey) && !string.IsNullOrWhiteSpace((string)zh[beatKey]), $"Missing zh-cn {beatKey}");
            Assert.IsTrue(en.ContainsKey(beatKey) && !string.IsNullOrWhiteSpace((string)en[beatKey]), $"Missing en-us {beatKey}");
        }
    }

    [Test]
    public void P3_2_ContextualSocialComsAndKojoValid()
    {
        var daily = JObject.Parse(File.ReadAllText(Path.Combine(ProjectRoot, "Data/COM_Defs/COM_daily.json")));
        var list = ((JArray)daily["COMs"]["list"]).OfType<JObject>().ToList();

        var talkTopic = list.First(c => (string)c["ID"] == "com_interaction_talk_topic");
        Assert.IsTrue((bool?)talkTopic["HideWhenInvalid"] == true, "com_interaction_talk_topic must have HideWhenInvalid: true");

        var expected = new (string id, int dc, bool highRisk)[]
        {
            ("com_interaction_apologize", 7, false),
            ("com_interaction_talk_hobby", 6, false),
            ("com_interaction_compliment", 6, false),
            ("com_interaction_tease", 10, true),
            ("com_interaction_demand_obey", 6, true)
        };

        foreach (var (id, dc, highRisk) in expected)
        {
            var com = list.FirstOrDefault(c => (string)c["ID"] == id);
            Assert.IsNotNull(com, $"Missing COM {id}");
            Assert.AreEqual("ActionPackage_Social", (string)com["ActionPackageClass"]);
            Assert.IsTrue((bool?)com["HideWhenInvalid"] == true, $"{id} must have HideWhenInvalid: true");
            Assert.AreEqual(dc, (int)com["DifficultyCheck"]["baseD20Check"]);
            var tags = ((JArray)com["comTags"]).Select(t => (string)t).ToList();
            if (highRisk) CollectionAssert.Contains(tags, "highrisk_social");

            foreach (var pers in new[] { "personality_default", "personality_base" })
            {
                var kp = Path.Combine(ProjectRoot, "Data/Personality", pers, "commands", id + ".json");
                Assert.IsTrue(File.Exists(kp), $"Missing kojo {kp}");
                var kr = JObject.Parse(File.ReadAllText(kp));
                var zhDict = (JObject)kr["Dictionary"]["Entries"]["zh-cn"];
                Assert.IsNotNull(zhDict);
                var entry = ((JArray)kr["Character_Personalities"]["looselist"]).OfType<JObject>()
                    .Select(x => (JObject)x["Entry"])
                    .FirstOrDefault(e => (string)e["ID"] == id);
                Assert.IsNotNull(entry, $"Entry {id} missing in {kp}");
            }
        }
    }

    [Test]
    public void P3_3_And_P3_4_DeepTalkAndThreatenEventsAndKojoValid()
    {
        var deepPath = Path.Combine(ProjectRoot, "Data/Events/OnDialogue_Options/Opt_DeepTalk.json");
        var threatPath = Path.Combine(ProjectRoot, "Data/Events/OnDialogue_Options/Opt_Threaten.json");
        Assert.IsTrue(File.Exists(deepPath), $"Missing {deepPath}");
        Assert.IsTrue(File.Exists(threatPath), $"Missing {threatPath}");

        var deepText = File.ReadAllText(deepPath);
        JObject.Parse(deepText);
        StringAssert.Contains("isQuietOneOnOne", deepText);
        StringAssert.Contains("SetDeepTalkAtmosphere", deepText);
        StringAssert.Contains("deep_talk_done", deepText);

        var threatText = File.ReadAllText(threatPath);
        JObject.Parse(threatText);
        StringAssert.Contains("SetIntimidatedPressure", threatText);
        StringAssert.Contains("ForceRefreshAttitude", threatText);
        StringAssert.Contains("hasCompromisingRecording", threatText);
        StringAssert.Contains("hasPhysicalAdvantage", threatText);
        StringAssert.Contains("hasAuthorityOver", threatText);
        StringAssert.Contains("hasDebtOrSecretLeverage", threatText);
        StringAssert.Contains("Threaten_Bluff_Fail", threatText);

        foreach (var pers in new[] { "personality_default", "personality_base" })
        {
            var kojoPath = Path.Combine(ProjectRoot, "Data/Personality", pers, "deep_talk_and_threaten.json");
            Assert.IsTrue(File.Exists(kojoPath), $"Missing {kojoPath}");
            var kText = File.ReadAllText(kojoPath);
            JObject.Parse(kText);
            StringAssert.Contains("Permission_WarmAtmosphere_Grant", kText);
            StringAssert.Contains("Permission_Coerced_Grant", kText);
            StringAssert.Contains("Threaten_Recording_Success", kText);
            StringAssert.Contains("Threaten_Physical_Success", kText);
            StringAssert.Contains("Threaten_Physical_Fail", kText);
            StringAssert.Contains("Threaten_Authority_Success", kText);
            StringAssert.Contains("Threaten_Bluff_Fail", kText);
            StringAssert.Contains("DeepTalk_Stress", kText);
        }

        var pfKojo = File.ReadAllText(Path.Combine(ProjectRoot, "Data/Personality/personality_default/party_follow_and_activity.json"));
        StringAssert.Contains("kojo_pf_bedroom_afraid_1", pfKojo);
    }

    [Test]
    public void P3_RuntimeAtmosphereCoercionHelpersAndEventEnums()
    {
        Character_Trainable player = null, npc = null;
        try
        {
            player = CreateActor(0);
            npc = CreateActor(1);

            Assert.IsFalse(npc.Relationships.HasDeepTalkAtmosphere(player));
            npc.Relationships.SetDeepTalkAtmosphere(player, 60);
            Assert.IsTrue(npc.Relationships.HasDeepTalkAtmosphere(player));

            Assert.IsFalse(npc.Relationships.HasIntimidatedPressure(player));
            npc.Relationships.SetIntimidatedPressure(player, 45);
            Assert.IsTrue(npc.Relationships.HasIntimidatedPressure(player));

            Assert.IsTrue(Enum.IsDefined(typeof(Event.EventEntry.ExecutionType), "SetDeepTalkAtmosphere"));
            Assert.IsTrue(Enum.IsDefined(typeof(Event.EventEntry.ExecutionType), "SetIntimidatedPressure"));
            Assert.IsTrue(Enum.IsDefined(typeof(Event.EventEntry.ExecutionType), "ForceRefreshAttitude"));
            Assert.IsTrue(Enum.IsDefined(typeof(Event.EventEntry.ExecutionType), "PopulateGiftOptions"));
            Assert.IsTrue(Enum.IsDefined(typeof(Event.EventEntry.ExecutionType), "GiveGiftItem"));
        }
        finally
        {
            if (player != null) UnityEngine.Object.DestroyImmediate(player);
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
        }
    }

    [Test]
    public void P3_7_BedroomKnockAndVisitAllowanceValid()
    {
        var evPath = Path.Combine(ProjectRoot, "Data/Events/BedroomKnock.json");
        Assert.IsTrue(File.Exists(evPath), $"Missing {evPath}");
        JObject.Parse(File.ReadAllText(evPath));

        foreach (var pers in new[] { "personality_default", "personality_base" })
        {
            var kojoPath = Path.Combine(ProjectRoot, "Data/Personality", pers, "bedroom_and_bystander.json");
            Assert.IsTrue(File.Exists(kojoPath), $"Missing {kojoPath}");
            var text = File.ReadAllText(kojoPath);
            JObject.Parse(text);
            foreach (var key in new[]
            {
                "Bedroom_Knock_Accept", "Bedroom_Knock_Decline", "Bedroom_Knock_Bathroom",
                "Bedroom_Knock_Sleeping", "Bedroom_Sneak_Caught",
                "Bystander_BFF_Banter", "Bystander_Partner_Jealousy", "Meal_Chat_CookedTogether"
            })
            {
                StringAssert.Contains(key, text, $"Missing {key} in {kojoPath}");
            }
        }

        Character_Trainable player = null, npc = null;
        try
        {
            player = CreateActor(0);
            npc = CreateActor(1);
            Assert.IsFalse(BedroomPrivacyUtility.HasVisitAllowance(npc, player));
            BedroomPrivacyUtility.GrantVisitAllowance(npc, player);
            Assert.IsTrue(BedroomPrivacyUtility.HasVisitAllowance(npc, player));
        }
        finally
        {
            if (player != null) UnityEngine.Object.DestroyImmediate(player);
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
        }
    }

    [Test]
    public void P3_8_CookingPreferencesGiftsAndBribeValid()
    {
        var mealMgr = new MealManager();
        mealMgr.RecordCoCooks(12, new List<int> { 0, 5 });
        Assert.IsTrue(mealMgr.CookedTogetherAtHour(12, 0, 5));
        Assert.IsTrue(mealMgr.CookedTogetherAtHour(13, 0, 5));
        Assert.IsFalse(mealMgr.CookedTogetherAtHour(12, 0, 9));
        mealMgr.ClearCookedByHour();
        Assert.IsFalse(mealMgr.CookedTogetherAtHour(12, 0, 5));

        var tpl = new CharaTrainableTemplate
        {
            likedTags = new List<string> { "music", "tea" },
            dislikedTags = new List<string> { "combat" },
            likedItemIDs = new List<string> { "item_special_guitar" }
        };
        Assert.Greater(tpl.GetTagPreferenceWeight(new[] { "music", "tea" }), 2.0f);
        Assert.Greater(tpl.GetTagPreferenceWeight(new[] { "music" }), 1.2f);
        Assert.Less(tpl.GetTagPreferenceWeight(new[] { "combat" }), 0.8f);
        Assert.AreEqual(1.0f, tpl.GetTagPreferenceWeight(new[] { "misc" }), 0.001f);

        var giftPath = Path.Combine(ProjectRoot, "Data/Events/OnDialogue_Options/Opt_GiveGift.json");
        Assert.IsTrue(File.Exists(giftPath), $"Missing {giftPath}");
        var giftText = File.ReadAllText(giftPath);
        JObject.Parse(giftText);
        StringAssert.Contains("PopulateGiftOptions", giftText);
        StringAssert.Contains("GiveGiftItem", giftText);
        StringAssert.DoesNotContain("owed_debt", giftText, "Opt_GiveGift must stay a clean gift menu without money coercion");

        var threatText = File.ReadAllText(Path.Combine(ProjectRoot, "Data/Events/OnDialogue_Options/Opt_Threaten.json"));
        StringAssert.Contains("Opt_Threaten_bribe", threatText);
        StringAssert.Contains("owed_debt", threatText);

        var mealChatText = File.ReadAllText(Path.Combine(ProjectRoot, "Data/Events/COM_Triggers/OnMealChat.json"));
        StringAssert.Contains("cookedMealTogether", mealChatText);
        StringAssert.Contains("Meal_Chat_CookedTogether", mealChatText);

        foreach (var pers in new[] { "personality_default", "personality_base" })
        {
            var gKojo = Path.Combine(ProjectRoot, "Data/Personality", pers, "gifts.json");
            Assert.IsTrue(File.Exists(gKojo), $"Missing {gKojo}");
            var text = File.ReadAllText(gKojo);
            JObject.Parse(text);
            StringAssert.Contains("Gift_Loved", text);
            StringAssert.Contains("Threaten_Bribe_Success", text);
        }
    }

    [Test]
    public void P3_9_And_P3_10_FriendHangoutAndTrustPacingValid()
    {
        var behaviorText = File.ReadAllText(Path.Combine(ProjectRoot, "Data/Personality/behavior.json"));
        JObject.Parse(behaviorText);
        int hangoutIdx = behaviorText.IndexOf("TryFindFriendHangoutNode", StringComparison.Ordinal);
        int recIdx = behaviorText.IndexOf("behavior_recreation", StringComparison.Ordinal);
        Assert.Greater(hangoutIdx, 0, "TryFindFriendHangoutNode must be present in behavior.json");
        Assert.Less(hangoutIdx, recIdx, "TryFindFriendHangoutNode must precede behavior_recreation");

        Assert.AreEqual(3f, Job_Activity.KeptPromiseTrust, 0.001f);
    }

    sealed class StubResultStorage : I_ResultStorage
    {
        public bool requestAccepted { get; set; } = true;
        public bool HasPermission { get; set; }
        public bool HasCoercedPermission { get; set; }
        public bool isForced { get; set; }
        public Memory_Response Response { get; set; } = Memory_Response.Accept;
        public Memory_Attitude Attitude { get; set; } = Memory_Attitude.Neutral;
        public Memory_Attitude GetActorAttitude(int refid) => Attitude;
        public int VariantID { get; set; } = 0;
        public AP_Status APStatus { get; set; } = AP_Status.none;
        public bool isRecording { get; set; } = false;
    }

    [Test]
    public void PT45_PermissionRequirementEnumAndCoercedRoutingValid()
    {
        // 1. Backward-compatible JSON deserialization (bool + enum string)
        var reqOmitted = Newtonsoft.Json.JsonConvert.DeserializeObject<ResponseEntry.Variant.Requirement>("{}");
        var reqFalse = Newtonsoft.Json.JsonConvert.DeserializeObject<ResponseEntry.Variant.Requirement>("{\"requirePermission\":false}");
        var reqTrue = Newtonsoft.Json.JsonConvert.DeserializeObject<ResponseEntry.Variant.Requirement>("{\"requirePermission\":true}");
        var reqNone = Newtonsoft.Json.JsonConvert.DeserializeObject<ResponseEntry.Variant.Requirement>("{\"requirePermission\":\"None\"}");
        var reqCoerced = Newtonsoft.Json.JsonConvert.DeserializeObject<ResponseEntry.Variant.Requirement>("{\"requirePermission\":\"Coerced\"}");
        var reqGranted = Newtonsoft.Json.JsonConvert.DeserializeObject<ResponseEntry.Variant.Requirement>("{\"requirePermission\":\"Granted\"}");
        var reqAny = Newtonsoft.Json.JsonConvert.DeserializeObject<ResponseEntry.Variant.Requirement>("{\"requirePermission\":\"Any\"}");

        Assert.AreEqual(ResponseEntry.PermissionRequirement.Unchecked, reqOmitted.requirePermission);
        Assert.AreEqual(ResponseEntry.PermissionRequirement.Unchecked, reqFalse.requirePermission);
        Assert.AreEqual(ResponseEntry.PermissionRequirement.Granted, reqTrue.requirePermission);
        Assert.AreEqual(ResponseEntry.PermissionRequirement.None, reqNone.requirePermission);
        Assert.AreEqual(ResponseEntry.PermissionRequirement.Coerced, reqCoerced.requirePermission);
        Assert.AreEqual(ResponseEntry.PermissionRequirement.Granted, reqGranted.requirePermission);
        Assert.AreEqual(ResponseEntry.PermissionRequirement.Any, reqAny.requirePermission);

        // 2. PermissionQueryResult coerced-only vs voluntary bitflags
        var sourcesProp = typeof(PermissionQueryResult).GetProperty("Sources");
        var coercedOnly = new PermissionQueryResult();
        sourcesProp.SetValue(coercedOnly, PermissionEffectiveSource.CoercedGrant);
        Assert.IsTrue(coercedOnly.HasPermission);
        Assert.IsTrue(coercedOnly.IsCoercedOnly);
        Assert.IsFalse(coercedOnly.HasVoluntaryPermission);

        var voluntary = new PermissionQueryResult();
        sourcesProp.SetValue(voluntary, PermissionEffectiveSource.TemporaryGrant);
        Assert.IsTrue(voluntary.HasPermission);
        Assert.IsFalse(voluntary.IsCoercedOnly);
        Assert.IsTrue(voluntary.HasVoluntaryPermission);

        // 3. ResolvePermissionState across None / Coerced / Granted
        var epNone = new StubResultStorage { HasPermission = false, HasCoercedPermission = false };
        var epCoerced = new StubResultStorage { HasPermission = true, HasCoercedPermission = true };
        var epForced = new StubResultStorage { HasPermission = true, isForced = true };
        var epGranted = new StubResultStorage { HasPermission = true, HasCoercedPermission = false };

        Assert.AreEqual(EPPermissionState.None, EvaluationPackage.ResolvePermissionState(epNone, null, null));
        Assert.AreEqual(EPPermissionState.Coerced, EvaluationPackage.ResolvePermissionState(epCoerced, null, null));
        Assert.AreEqual(EPPermissionState.Coerced, EvaluationPackage.ResolvePermissionState(epForced, null, null));
        Assert.AreEqual(EPPermissionState.Granted, EvaluationPackage.ResolvePermissionState(epGranted, null, null));

        // 4. Requirement.Validate matrix (disable action checks so null actors pass)
        bool Check(ResponseEntry.PermissionRequirement filter, I_ResultStorage ep)
        {
            var r = new ResponseEntry.Variant.Requirement
            {
                requirePermission = filter,
                requireSelfAction = false,
                requireTargetAction = false
            };
            return r.Validate(null, null, new List<string>(), new List<string>(), ep, null, out _);
        }

        // Unchecked matches all
        Assert.IsTrue(Check(ResponseEntry.PermissionRequirement.Unchecked, epNone));
        Assert.IsTrue(Check(ResponseEntry.PermissionRequirement.Unchecked, epCoerced));
        Assert.IsTrue(Check(ResponseEntry.PermissionRequirement.Unchecked, epGranted));

        // None matches only None
        Assert.IsTrue(Check(ResponseEntry.PermissionRequirement.None, epNone));
        Assert.IsFalse(Check(ResponseEntry.PermissionRequirement.None, epCoerced));
        Assert.IsFalse(Check(ResponseEntry.PermissionRequirement.None, epGranted));

        // Coerced matches only Coerced
        Assert.IsFalse(Check(ResponseEntry.PermissionRequirement.Coerced, epNone));
        Assert.IsTrue(Check(ResponseEntry.PermissionRequirement.Coerced, epCoerced));
        Assert.IsFalse(Check(ResponseEntry.PermissionRequirement.Coerced, epGranted));

        // Granted (legacy true) matches only Granted (never Coerced)
        Assert.IsFalse(Check(ResponseEntry.PermissionRequirement.Granted, epNone));
        Assert.IsFalse(Check(ResponseEntry.PermissionRequirement.Granted, epCoerced));
        Assert.IsTrue(Check(ResponseEntry.PermissionRequirement.Granted, epGranted));

        // Any matches Coerced or Granted (not None)
        Assert.IsFalse(Check(ResponseEntry.PermissionRequirement.Any, epNone));
        Assert.IsTrue(Check(ResponseEntry.PermissionRequirement.Any, epCoerced));
        Assert.IsTrue(Check(ResponseEntry.PermissionRequirement.Any, epGranted));

        // 5. Shower event uses hasVoluntaryPermission and neutral assisted wash narration
        var showerText = File.ReadAllText(Path.Combine(ProjectRoot, "Data/Events/COM_Triggers/OnShowerDeflate.json"));
        JObject.Parse(showerText);
        StringAssert.Contains("hasVoluntaryPermission", showerText);
        StringAssert.DoesNotContain("柔声说着让$doer.firstname$放松", showerText);
    }
}
