using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Isolated runtime checks: no campaign registration, loaded definition changes, or file writes.</summary>
public static class ShowerRuntimeTests
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static void Set(object instance, string name, object value) => instance.GetType().GetField(name, Fields).SetValue(instance, value);
    static T Get<T>(object instance, string name) => (T)instance.GetType().GetField(name, Fields).GetValue(instance);
    static void Require(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }

    static Event.EventEntry.Executor Exec(Event.EventEntry.ExecutionType type, params string[] args) =>
        new Event.EventEntry.Executor { Type = type, arguments = new List<string>(args) };

    static void CheckBathroomUse(Character_Trainable first, Character_Trainable second)
    {
        var serializer = scr_System_Serializer.current;
        var room = new Room_Instance(null, null);
        Job_Furniture Facility(string id)
        {
            var furniture = new FurnitureInstance();
            Set(furniture, "furnitureBaseRef", serializer.GetByNameOrID_FurnitureBase(id));
            Require(furniture.FurnitureBase != null, "Missing bathroom fixture " + id);
            return new Job_Furniture(room, furniture);
        }

        var toilet = Facility("furniture_bathroom_set");
        var shower = Facility("furniture_shower");
        var tub = Facility("furniture_bathtub");
        var stall = Facility("furniture_toilet_shower_set");
        var wash = serializer.MasterList.COMs.GetByID("com_furniture_takeShower");
        var fix = serializer.MasterList.COMs.GetByID("com_furniture_restroom_fix");
        Require(wash != null && fix != null && stall.IsDivider, "Missing privacy commands or stall");
        var blocked = typeof(Job_Furniture).GetMethod("BathroomAssignmentBlocked", Fields);
        bool Blocked(Job_Furniture job) => (bool)blocked.Invoke(job, new object[] { second });
        toilet.AddActor(first.RefID, "com_furniture_restroom");
        shower.AddActor(second.RefID, wash.ID);
        tub.AddActor(second.RefID, "", "shower");
        Set(first, "currentJobPointer", toilet);
        Set(first, "currentJobRefID", 900003);
        try
        {
            Require(toilet.OccupancyAllowsSeeker(second, fix), "Travel alone reserved the restroom");
            Require(!Blocked(shower), "Travel blocked before first arrival");
            room.AddChara(first);
            Require(Blocked(shower) && Blocked(tub), "Occupied bathroom still accepted a travelling NPC");
            Require(toilet.OccupancyAllowsSeeker(first, fix), "First arrival blocked itself");
            Require(!toilet.OccupancyAllowsSeeker(second, fix), "Second arrival could use occupied restroom");
            Require(!shower.OccupancyAllowsSeeker(second, wash) && !tub.OccupancyAllowsSeeker(second, wash),
                "Shared room privacy ignored across standalone furniture");
            Require(stall.OccupancyAllowsSeeker(second, wash), "Independent stall blocked by room claim");
            Require(toilet.OccupancyAllowsSeeker(scr_System_CampaignManager.current.Player, fix),
                "Explicit player use was blocked");
            toilet.actorJobComplete.Add(first.RefID);
            Require(!Blocked(shower) && shower.OccupancyAllowsSeeker(second, wash), "Completed job still held the room");
        }
        finally
        {
            Set(first, "currentJobPointer", null);
            Set(first, "currentJobRefID", -1);
        }

        var leave = serializer.GetEventByID("CharaLeaveRoom");
        var request = new EventInstance(second, "", "", immediateInit: false);
        var guard = leave.SelfValidator.chara_conditions.Find(condition =>
            condition.parameters.Count == 2 && condition.parameters[0] == "canBeRequestedToLeave" &&
            condition.parameters[1] == "requestFrom");
        Require(guard != null && !EventUtility.isValid(guard, request, second), "Missing requester accepted");
        foreach (var actor in scr_System_CampaignManager.current.Player.CurrentRoom.RoomChara)
        {
            if (actor.RefID == 0 || !actor.canMove) continue;
            request.Targets["requestFrom"] = new List<Character_Trainable> { actor };
            Require(!EventUtility.isValid(guard, request, second), "Requester outside the target room accepted");
            break;
        }
    }

    [MenuItem("Tools/Interactions/Check Shower Runtime")]
    public static void Run()
    {
        var doer = ScriptableObject.CreateInstance<Character_Trainable>();
        var receiver = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            doer.hideFlags = receiver.hideFlags = HideFlags.HideAndDontSave;
            Set(doer, "referenceID", 900001);
            Set(receiver, "referenceID", 900002);
            CheckBathroomUse(doer, receiver);
            var part = new BodyPart_Instance();
            Set(part, "basePointer", new BodyPart_Base());
            receiver.Body = new Character_Body();
            Set(receiver.Body, "body", new List<BodyPart_Instance> { part });
            // Doer's absent body deliberately catches an accidental operation on event self.
            var owner = new EventInstance(doer, "", "", immediateInit: false) { silent = true };
            owner.Targets["bather"] = new List<Character_Trainable> { receiver };
            owner.Targets["empty"] = new List<Character_Trainable>();
            owner.Targets["null"] = new List<Character_Trainable> { null };
            owner.Targets["many"] = new List<Character_Trainable> { doer, receiver };

            foreach (var key in new[] { "missing", "empty", "null", "many" })
            {
                Require(!EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.DeflateInternal,
                    "", "true", "true", "", "", "", key)), "DeflateInternal accepted " + key);
                Require(!EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.WashTraces, key)), "WashTraces accepted " + key);
            }
            Require(!EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.DeflateInternal,
                "", "true", "true", "", "", "", "bather")), "Empty receiver unexpectedly deflated");
            var legacyOwner = new EventInstance(receiver, "", "", immediateInit: false) { silent = true };
            Require(!EventUtility.Execute(legacyOwner, Exec(Event.EventEntry.ExecutionType.DeflateInternal,
                "", "true", "true", "", "")), "Legacy five-argument deflation changed");
            Require(!EventUtility.Execute(legacyOwner, Exec(Event.EventEntry.ExecutionType.DeflateInternal,
                "", "true", "true", "", "", "memory")), "Legacy six-argument deflation changed");

            var temporary = new TraceInstance();
            Set(temporary, "_base", new TraceDefinition_Temporary { matter = TraceMatter.Dried });
            var permanent = new TraceInstance();
            Set(permanent, "_base", new TraceDefinition_Permanent());
            part.Traces.Add(temporary);
            part.Traces.Add(permanent);
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.WashTraces, "bather")), "Wash did not report removal");
            Require(part.Traces.Count == 1 && part.Traces[0] == permanent, "Wash removed a permanent trace or retained residue");
            Require(!EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.WashTraces, "bather")), "Second wash reported a change");

            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.Undress,
                "bather", "None", "Erotic", "false")), "Legacy Undress return changed");
            Require(!EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.Undress,
                "bather", "None", "Erotic", "false", "true")), "Naked Undress reported garment removal");

            receiver.Relationships = new RelationshipManager();
            var condition = new Event_CharaCondition
            {
                parameters = new List<string> { "hasRelationshipWith", "partner", "relationship_couple", "relationship_fwb", "relationship_marriage" }
            };
            owner.Targets["partner"] = new List<Character_Trainable> { doer };
            var relations = Get<Dictionary<int, Character_Relationship>>(receiver.Relationships, "relationships");
            Require(!EventUtility.isValid(condition, owner, receiver) && relations.Count == 0, "Condition created a missing relationship");
            var relation = new Character_Relationship();
            Set(relation, "_target", doer);
            Set(relation, "relationshipTypeID_Personal", "relationship_marriage");
            Set(relation, "_Relationship_Personal", JsonConvert.DeserializeObject<RelationshipType>("{\"ID\":\"relationship_marriage\"}"));
            relations.Add(doer.RefID, relation);
            Require(EventUtility.isValid(condition, owner, receiver), "Condition failed receiver -> doer marriage/any-ID match");
            doer.Relationships = new RelationshipManager();
            owner.Targets["partner"] = new List<Character_Trainable> { receiver };
            Require(!EventUtility.isValid(condition, owner, doer), "Condition treated a one-way relationship as reciprocal");
            owner.Targets["partner"] = new List<Character_Trainable> { receiver };
            Require(!EventUtility.isValid(condition, owner, receiver), "Condition accepted self-pair");
            owner.Targets["partner"] = new List<Character_Trainable> { doer, receiver };
            Require(!EventUtility.isValid(condition, owner, receiver), "Condition accepted a multi-target partner");

            var com = JsonConvert.DeserializeObject<COM>("{\"allowJoining\":false}");
            var ap = new ActionPackage_Interaction();
            Set(ap, "targetCOMCache", com);
            Require(new COM().allowJoining && !ap.AllowJoining, "COM joining default/opt-out failed");
            Require(ap.canJoinAP(doer, out _, out _, out _) < 0, "Single-character join was offered");
            Require(ap.canJoinAP(new List<Character_Trainable> { doer }, out _, out _, out _) < 0, "Group join was offered");
            Require(!ap.JoinAP(doer) && !ap.JoinAP(new List<Character_Trainable> { doer }), "Joining bypassed the COM opt-out");

            // Empty event ID stops Result_Event before engine dispatch, while testing its acceptance/once guard.
            com.results_immediate_EP.result_event = new Result_Event();
            var ep = new EvaluationPackage(doer, receiver, com, ap);
            var dispatch = typeof(COM).GetMethod("ApplyImmediateResultEvent", Fields);
            dispatch.Invoke(com, new object[] { ap, ep });
            Require(!Get<bool>(ep, "immediateResultEventApplied"), "Unasked EP dispatched an event");
            ap.requestAccepted = true;
            Set(ep, "response", Memory_Response.Refuse);
            dispatch.Invoke(com, new object[] { ap, ep });
            Require(!Get<bool>(ep, "immediateResultEventApplied"), "Refused EP dispatched an event");
            Set(ep, "response", Memory_Response.Accept);
            dispatch.Invoke(com, new object[] { ap, ep });
            Require(Get<bool>(ep, "immediateResultEventApplied"), "Accepted EP did not dispatch");
            Require(!(bool)typeof(EvaluationPackage).GetMethod("TryMarkImmediateResultEvent", Fields).Invoke(ep, null),
                "Same EP allowed duplicate immediate event dispatch");
            Require((int)Event.EventEntry.ExecutionType.WashTraces == (int)Event.EventEntry.ExecutionType.CheckOutHotelGuest + 1,
                "WashTraces must be appended without shifting existing enum values");

            // New shower flow helpers: SetAppendString, ModAppendNumber, FilterTargets, PopFirstTarget, hideIfInvalid
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.SetAppendString, "chatCount", "0")), "SetAppendString failed");
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.ModAppendNumber, "chatCount", "1")), "ModAppendNumber failed");
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.CompareAppendNumber, "chatCount", "eq", "1")), "CompareAppendNumber mismatch");
            owner.Targets["queue"] = new List<Character_Trainable> { doer, receiver };
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.FilterTargets, "queue", "filtered", "exclude", "bather")), "FilterTargets exclude failed");
            Require(owner.Targets["filtered"].Count == 1 && owner.Targets["filtered"][0] == doer, "FilterTargets exclude result mismatch");
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.PopFirstTarget, "queue", "popped")), "PopFirstTarget #1 failed");
            Require(owner.Targets["popped"].Count == 1 && owner.Targets["popped"][0] == doer && owner.Targets["queue"].Count == 1, "PopFirstTarget #1 state mismatch");
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.PopFirstTarget, "queue", "popped")), "PopFirstTarget #2 failed");
            Require(!EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.PopFirstTarget, "queue", "popped")), "PopFirstTarget on empty queue should fail");
            var hiddenOpt = new Event.EventEntry.Options
            {
                option = "hidden",
                hideIfInvalid = true,
                target_chara_conditions = new Dictionary<string, List<Event_CharaCondition>>
                {
                    ["missing_key"] = new List<Event_CharaCondition> { new Event_CharaCondition { parameters = new List<string> { "exists" } } }
                }
            };
            var visibleOpt = new Event.EventEntry.Options { option = "visible", hideIfInvalid = true };
            var expanded = EventUtility.ExpandOptions(owner, new List<Event.EventEntry.Options> { hiddenOpt, visibleOpt });
            Require(expanded.Count == 1 && expanded[0] == visibleOpt, "hideIfInvalid did not filter invalid option");

            // Questions and branches have no next entry until the AP option selects its outcome.
            foreach (var entry in new Event.EventEntry[]
            {
                new Event.EventEntry.EventEntry_Question { label = "wash_question" },
                new Event.EventEntry.EventEntry_Branch { label = "wash_branch" }
            })
            {
                var accepted = new Event.EventEntry.EventEntry_Line { label = "accepted" };
                var refused = new Event.EventEntry.EventEntry_Line { label = "refused" };
                var definition = new Event { events = new List<Event.EventEntry> { entry, accepted, refused } };
                definition.OnAfterDeserialize();
                var running = new EventInstance(doer, "", "", immediateInit: false) { silent = true };
                Set(running, "currentEvent", definition);
                Set(running, "currentEntry", entry);
                var apOption = new Event.EventEntry.Options
                {
                    apSuccessLabel = accepted.label,
                    apFailureLabel = refused.label,
                    Results = new List<Event.EventEntry.Executor>
                    {
                        Exec(Event.EventEntry.ExecutionType.ModAppendNumber, "washAttempts", "1")
                    }
                };
                Require(running.Active && !running.canRun, "Fixture must start with no continuation queued");
                Require(EventUtility.Execute(running, apOption), "AP option did not queue its outcome for " + entry.label);
                Require(running.canRun && Get<Event.EventEntry>(running, "nextEntry") == refused
                    && running.AppendStrings["washAttempts"][0] == "1",
                    "Unavailable AP should queue its failure line and count one attempt for " + entry.label);
            }

            // Hand-based pet vs humanoid shower partitioning
            var handPart = new BodyPart_Instance();
            var handBase = new BodyPart_Base();
            handBase.AvailableSlots.Add(BodyPartEquipSlot.Hand);
            Set(handPart, "basePointer", handBase);
            doer.Body = new Character_Body();
            Set(doer.Body, "body", new List<BodyPart_Instance> { handPart });
            Require(doer.Body.HasHand && !receiver.Body.HasHand, "HasHand check failed for humanoid vs handless body");
            var hasHandCond = new Event_CharaCondition { parameters = new List<string> { "hasHand" } };
            var noHandCond = new Event_CharaCondition { parameters = new List<string> { "hasHand", "false" } };
            Require(EventUtility.isValid(hasHandCond, owner, doer) && !EventUtility.isValid(hasHandCond, owner, receiver), "hasHand condition failed");
            Require(!EventUtility.isValid(noHandCond, owner, doer) && EventUtility.isValid(noHandCond, owner, receiver), "hasHand false condition failed");
            owner.Targets["mixed"] = new List<Character_Trainable> { doer, receiver };
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.FilterTargets, "mixed", "withHand", "hasHand")), "FilterTargets hasHand failed");
            Require(owner.Targets["withHand"].Count == 1 && owner.Targets["withHand"][0] == doer, "FilterTargets hasHand result mismatch");
            Require(EventUtility.Execute(owner, Exec(Event.EventEntry.ExecutionType.FilterTargets, "mixed", "withoutHand", "noHand")), "FilterTargets noHand failed");
            Require(owner.Targets["withoutHand"].Count == 1 && owner.Targets["withoutHand"][0] == receiver, "FilterTargets noHand result mismatch");

            Debug.Log("Shower runtime checks passed: scopes, receiver routing, trace cleanup, naked Undress, relationships, joining, acceptance, once-per-EP guard, multi-target shower helpers, and hand/pet filters.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(doer);
            UnityEngine.Object.DestroyImmediate(receiver);
        }
    }
}

public class PrivacyJoinLabelTests
{
    const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static void Set(object instance, string name, object value) =>
        instance.GetType().GetField(name, AnyInstance).SetValue(instance, value);

    static Character_Trainable MakeActor(int refId, string firstName)
    {
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        actor.hideFlags = HideFlags.HideAndDontSave;
        Set(actor, "referenceID", refId);
        actor.FirstName = firstName;
        return actor;
    }

    static ActionPackage_Interaction MakeJoinedPackage(COM com, int variantId, Character_Trainable doer, Character_Trainable receiver)
    {
        var ap = new ActionPackage_Interaction();
        Set(ap, "targetCOMCache", com);
        Set(ap, "validVariant", variantId);
        Set(ap, "doerRefs", new List<int> { doer.RefID });
        Set(ap, "receiverRefs", new List<int> { receiver.RefID });
        Set(ap, "doer_cache", new List<Character_Trainable> { doer });
        Set(ap, "receiver_cache", new List<Character_Trainable> { receiver });
        return ap;
    }

    static (JObject furnitureRoot, JObject locRoot) LoadFurnitureJson()
    {
        string baseDir = Path.Combine(Application.dataPath, "../Data/COM_Defs");
        var furnitureRoot = JObject.Parse(File.ReadAllText(Path.Combine(baseDir, "COM_furniture.json")));
        var locRoot = JObject.Parse(File.ReadAllText(Path.Combine(baseDir, "COM_furniture_loc.json")));
        return (furnitureRoot, locRoot);
    }

    static COM ParseCom(JObject furnitureRoot, string comId)
    {
        var token = furnitureRoot["COMs"]["list"].Single(c => (string)c["ID"] == comId);
        return token.ToObject<COM>();
    }

    static Dictionary<string, string> ReadLocEntries(JObject root, string lang)
    {
        var result = new Dictionary<string, string>();
        var entries = root["Dictionary"]?["Entries"]?[lang] as JObject;
        if (entries == null) return result;
        foreach (var prop in entries.Properties()) result[prop.Name] = (string)prop.Value;
        return result;
    }

    sealed class LocScope : IDisposable
    {
        readonly PropertyInfo instanceProp = typeof(LocalizeDictionary).GetProperty("Instance");
        readonly FieldInfo cacheField = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        readonly LocalizeDictionary previousInstance;
        readonly object previousCache;
        readonly GameObject host;

        public LocScope(Dictionary<string, string> entries, string lang)
        {
            previousInstance = LocalizeDictionary.Instance;
            previousCache = cacheField.GetValue(null);
            host = new GameObject("PrivacyJoinLabelTests_Loc");
            host.SetActive(false);
            var dictionary = host.AddComponent<LocalizeDictionary>();
            dictionary.Index.cachedLang = lang;
            instanceProp.SetValue(null, dictionary);
            cacheField.SetValue(null, entries);
        }

        public void Dispose()
        {
            cacheField.SetValue(null, previousCache);
            instanceProp.SetValue(null, previousInstance);
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void PrivacyJoinLabel_UsesJoinDisplayNameAndInterpolatesDoer_ZhCn()
    {
        var (furnitureRoot, _) = LoadFurnitureJson();
        Character_Trainable npc = null, player = null;
        using (new LocScope(ReadLocEntries(furnitureRoot, "zh-cn"), "zh-cn"))
        try
        {
            npc = MakeActor(1000345, "花子");
            player = MakeActor(0, "John");

            var fix = ParseCom(furnitureRoot, "com_furniture_restroom_fix");
            var fixJoined = MakeJoinedPackage(fix, 1, npc, player);
            string fixLabel = EventUtility.FormatJoinablePrivacyActionName(fixJoined, player, npc);
            Assert.AreEqual("帮花子整理仪容", fixLabel);
            Assert.IsFalse(fixLabel.Contains("$target$"));

            var change = ParseCom(furnitureRoot, "com_furniture_changeOutfit");
            var changeJoined = MakeJoinedPackage(change, 1, npc, player);
            string changeLabel = EventUtility.FormatJoinablePrivacyActionName(changeJoined, player, npc);
            Assert.AreEqual("帮花子更换服装", changeLabel);
            Assert.IsFalse(changeLabel.Contains("$target$"));

            var shower = ParseCom(furnitureRoot, "com_furniture_takeShower");
            var showerJoined = MakeJoinedPackage(shower, 1, npc, player);
            string showerLabel = EventUtility.FormatJoinablePrivacyActionName(showerJoined, player, npc);
            Assert.AreEqual("一起洗澡", showerLabel);
        }
        finally
        {
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
            if (player != null) UnityEngine.Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void PrivacyJoinLabel_UsesJoinDisplayNameAndInterpolatesDoer_EnUs()
    {
        var (furnitureRoot, locRoot) = LoadFurnitureJson();
        Character_Trainable npc = null, player = null;
        using (new LocScope(ReadLocEntries(locRoot, "en-us"), "en-us"))
        try
        {
            npc = MakeActor(1000345, "Hanako");
            player = MakeActor(0, "John");

            var fix = ParseCom(furnitureRoot, "com_furniture_restroom_fix");
            var fixJoined = MakeJoinedPackage(fix, 1, npc, player);
            Assert.AreEqual("Help Hanako freshen up", EventUtility.FormatJoinablePrivacyActionName(fixJoined, player, npc));

            var change = ParseCom(furnitureRoot, "com_furniture_changeOutfit");
            var changeJoined = MakeJoinedPackage(change, 1, npc, player);
            Assert.AreEqual("Help Hanako change outfit", EventUtility.FormatJoinablePrivacyActionName(changeJoined, player, npc));
        }
        finally
        {
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
            if (player != null) UnityEngine.Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void PrivacyJoinLabel_FallbackDisplayNameStillInterpolatesTarget()
    {
        Character_Trainable npc = null, player = null;
        using (new LocScope(new Dictionary<string, string>
        {
            ["test_privacy_join_fallback"] = "Join $target$ now"
        }, "en-us"))
        try
        {
            npc = MakeActor(1000345, "花子");
            player = MakeActor(0, "John");

            var com = JsonConvert.DeserializeObject<COM>(
                "{\"ID\":\"test_privacy_join\",\"variants\":[{\"displayName\":\"test_privacy_join_fallback\"}]}");

            // Joining as receiver: $target$ must resolve to the doer (花子), not the joiner (John).
            var asReceiver = MakeJoinedPackage(com, 0, npc, player);
            Assert.AreEqual("Join 花子 now", EventUtility.FormatJoinablePrivacyActionName(asReceiver, player, npc));

            // Joining as doer: $target$ resolves to the receiver (花子).
            var asDoer = MakeJoinedPackage(com, 0, player, npc);
            Assert.AreEqual("Join 花子 now", EventUtility.FormatJoinablePrivacyActionName(asDoer, player, npc));
        }
        finally
        {
            if (npc != null) UnityEngine.Object.DestroyImmediate(npc);
            if (player != null) UnityEngine.Object.DestroyImmediate(player);
        }
    }
}
