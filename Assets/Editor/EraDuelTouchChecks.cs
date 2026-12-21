using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class EraDuelTouchChecks
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags Methods = BindingFlags.Static | BindingFlags.NonPublic;
    static EraDuelTouch SavedScene() => JsonConvert.DeserializeObject<EraDuelTouch>(
        "{\"guest\":41,\"source\":0,\"scene\":92}");

    [Test]
    public void TouchNarrationUsesTheBorrowedBodyInBothLanguages()
    {
        var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "..",
            "Data", "Events", "Sex", "EraDuelTouch_nsfw.json")));
        var definitions = doc["Events"]["list"].ToDictionary(d => (string)d["ID"]);
        foreach (var id in new[] { "EraDuelTouch_Summon", "EraDuelTouch_Dismiss" })
        {
            var ev = definitions[id];
            Assert.IsTrue((bool)ev["allowDuplicate"]);
            var line = ev["events"].Single();
            Assert.AreEqual("start", (string)line["label"]);
            Assert.IsTrue((bool)line["isLast"]);
            Assert.AreEqual("guest", (string)line["UISpec"]["portraitRefKey"]);
            foreach (string lang in new[] { "zh-cn", "en-us" })
                StringAssert.Contains("$guest.firstname$",
                    (string)doc["Dictionary"]["Entries"][lang][(string)line["line"]]);
        }
    }

    [Test]
    public void TouchSaveRetainsTheBodyAndSceneButNeverThePhoneCallback()
    {
        var state = SavedScene();
        typeof(EraDuelTouch).GetField("resume", Fields).SetValue(state, (Action)(() => Assert.Fail("Stale callback.")));
        var serialized = JsonConvert.SerializeObject(new scr_System_CampaignManager_Serializable { DuelTouch = state });
        var data = JObject.Parse(serialized)["DuelTouch"];
        Assert.AreEqual(41, (int)data["guest"]);
        Assert.AreEqual(0, (int)data["source"], "The player's own projected card is a valid source.");
        Assert.AreEqual(92, (int)data["scene"]);
        Assert.IsNull(data["resume"]);
        var restored = JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(serialized);
        Assert.IsNull(typeof(EraDuelTouch).GetField("resume", Fields).GetValue(restored.DuelTouch));
        Assert.IsNull(JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>("{}").DuelTouch);
    }

    [Test]
    public void BoardTransitionQueuesOneStartedPlayerMinuteInsideTheScene()
    {
        var previousClock = scr_System_Time.current;
        var previousSerializer = scr_System_Serializer.current;
        var host = new GameObject("Board transition clock");
        host.SetActive(false);
        try
        {
            var clock = scr_System_Time.current = host.AddComponent<scr_System_Time>();
            typeof(scr_System_Time).GetField("currentDate", Fields).SetValue(clock, new DateTime(2026, 1, 1, 12, 0, 0));
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            serializer.MasterList = new MasterList();
            var talk = new COM { ID = ActionPackage_DialogueEvent.TalkCOMID };
            var commands = (Dictionary<string, COM>)typeof(Index_COM).GetField("ID_Dictionary", Fields)
                .GetValue(serializer.MasterList.COMs);
            commands.Add(talk.ID, talk);
            var scene = new Job_Sex_Group();
            var pause = new ActionPackage_DuelTransition(scene, talk, "Step away");
            pause.ReEstablishParent(scene);
            scene.AddPackage(new List<ActionPackage> { pause }, true);
            var queued = scene.CurrentPackages.Single();
            Assert.IsInstanceOf<ActionPackage_DuelTransition>(queued);
            Assert.AreEqual(1, queued.Duration);
            Assert.IsTrue(queued.Ticked && queued.isTemporaryAP);
            Assert.AreEqual(clock.getCurrentTime(), queued.StartTime);
            CollectionAssert.AreEqual(new[] { 0 }, queued.DoerRefs);
            Assert.IsEmpty(queued.ReceiverRefs);
            Assert.AreSame(talk, queued.targetCOM);
            var minutes = typeof(scr_System_CampaignManager).GetMethod("PendingPlayerMinutes", Methods);
            int Duration(params ActionPackage[] actions) =>
                (int)minutes.Invoke(null, new object[] { actions.ToList() });
            var ongoing = new ActionPackage_Wait(scene, 0, 8);
            Assert.AreEqual(1, Duration(ongoing, queued));
            Assert.AreEqual(1, Duration(queued, ongoing));
            Assert.AreEqual(8, Duration(ongoing));
            Assert.AreEqual(0, Duration());
            var dialogue = new ActionPackage_DialogueEvent(scene, talk, 41, "Talk");
            CollectionAssert.AreEqual(new[] { 41 }, dialogue.ReceiverRefs);
        }
        finally
        {
            scr_System_Time.current = previousClock;
            scr_System_Serializer.current = previousSerializer;
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void TspFreezesOnlyTheGuestAndCombinesWithWorldTime()
    {
        var old = scr_System_Time.current;
        var host = new GameObject("Touch clock");
        host.SetActive(false);
        var guest = ScriptableObject.CreateInstance<Character_Trainable>();
        var player = ScriptableObject.CreateInstance<Character_Trainable>();
        var original = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var clock = scr_System_Time.current = host.AddComponent<scr_System_Time>();
            var reference = typeof(Character_Trainable).GetField("referenceID", Fields);
            reference.SetValue(guest, 41);
            reference.SetValue(original, 3);
            reference.SetValue(player, 0);
            guest.SetDuelPresentation(1 | 8, null);
            var action = new ActionPackage_Interaction();
            var actors = new List<Character_Trainable> { guest };
            typeof(ActionPackage).GetField("doer_cache", Fields).SetValue(action, actors);
            Assert.IsTrue(guest.isTimeStopped && guest.isTimeStoppedLoose);
            Assert.IsFalse(guest.canActInResume);
            Assert.IsTrue(action.isTimeStopped);
            Assert.IsFalse(original.isTimeStopped || player.isTimeStopped || clock.TimeStop);
            actors.Add(player);
            Assert.IsFalse(action.isTimeStopped, "A frozen guest cannot stop the player's actions.");
            clock.timeStop = TimestopState.timestop;
            guest.SetDuelPresentation(8, null);
            Assert.IsTrue(guest.isTimeStopped && original.isTimeStopped);
            Assert.IsFalse(player.isTimeStopped);
            clock.timeStop = TimestopState.resuming_preupdate;
            Assert.IsFalse(guest.isTimeStopped);
            Assert.IsTrue(guest.isTimeStoppedLoose);
            guest.SetDuelPresentation(1, null);
            Assert.IsTrue(guest.isTimeStopped);
            clock.timeStop = TimestopState.normal;
            guest.SetDuelPresentation(0, null);
            Assert.IsFalse(guest.isTimeStopped || guest.isTimeStoppedLoose);
        }
        finally
        {
            scr_System_Time.current = old;
            UnityEngine.Object.DestroyImmediate(guest);
            UnityEngine.Object.DestroyImmediate(original);
            UnityEngine.Object.DestroyImmediate(player);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void TouchReloadRestoresTheGuestArousalWithoutChangingTheOriginal()
    {
        var original = ScriptableObject.CreateInstance<Character_Trainable>();
        var guest = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var roster = new MistEra.Duels.EraDuelRoster();
            var rebind = typeof(EraDuelTouch).GetMethod("RebindBody", Methods);
            var status = typeof(Character_Trainable).GetField("duelStatus", Fields);
            var effect = typeof(StatsManager).GetField("duelArousal", Fields);
            var isAroused = roster.GetType().GetMethod("IsOcgAroused", Fields);
            status.SetValue(guest, 16 | 8);
            rebind.Invoke(null, new object[] { roster, guest, original });
            Assert.AreSame(original, typeof(Character_Trainable).GetField("DuelIdentity", Fields).GetValue(guest));
            Assert.IsTrue((bool)isAroused.Invoke(roster, new object[] { guest }));
            var modifier = (Stat_Modifier)effect.GetValue(guest.Stats);
            Assert.AreEqual("chara_status_lust", modifier.statID);
            Assert.AreEqual(3f, modifier.ValueFloat);
            Assert.IsNull(effect.GetValue(original.Stats));
            status.SetValue(guest, 8);
            rebind.Invoke(null, new object[] { roster, guest, original });
            Assert.IsFalse((bool)isAroused.Invoke(roster, new object[] { guest }));
            Assert.IsNull(effect.GetValue(guest.Stats));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(guest);
            UnityEngine.Object.DestroyImmediate(original);
        }
    }

    [Test]
    public void TouchDetectsDepartureAndRejectsRecycledBodiesAndUnrelatedSceneEnds()
    {
        var old = scr_System_CampaignManager.current;
        var host = new GameObject("Duel touch scene checks");
        host.SetActive(false);
        var player = ScriptableObject.CreateInstance<Character_Trainable>();
        var guest = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            var room = new Room_Instance();
            var state = SavedScene();
            typeof(scr_System_CampaignManager).GetField("DuelTouch", Fields).SetValue(campaign, state);
            var actors = new Dictionary<int, Character_Trainable> { [0] = player, [41] = guest };
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", Fields).SetValue(campaign, actors);
            foreach (var actor in actors)
            {
                typeof(Character_Trainable).GetField("referenceID", Fields).SetValue(actor.Value, actor.Key);
                typeof(Character_Trainable).GetField("currentJobRefID", Fields).SetValue(actor.Value, 92);
                actor.Value.NotifyMoveToRoom(room);
            }
            var job = new Job_Sex_Group { invitedActorRef = 41 };
            typeof(Job).GetField("jobRefID", Fields).SetValue(job, 92);
            typeof(Job_Sex_Group).GetField("parentRoomRef", Fields).SetValue(job, room);
            var jobs = new Dictionary<int, Job> { [92] = job };
            typeof(scr_System_CampaignManager).GetField("Index_JobReferenceID", Fields).SetValue(campaign, jobs);
            var resolve = typeof(EraDuelTouch).GetMethod("Guest", Fields);
            var together = typeof(EraDuelTouch).GetMethod("Together", Fields);
            var end = typeof(EraDuelTouch).GetMethod("SceneEnded", Methods);
            var source = typeof(Character_Trainable).GetField("DuelSourceRef", Fields);
            object Resolve() => resolve.Invoke(state, new object[] { campaign });
            bool Together() => (bool)together.Invoke(state, new object[] { campaign, guest });
            Assert.IsTrue(EraDuelTouch.Active);
            Assert.IsNull(Resolve());
            guest.isTemporaryActor = true;
            source.SetValue(guest, 3);
            Assert.IsNull(Resolve());
            source.SetValue(guest, 0);
            Assert.AreSame(guest, Resolve());
            var partner = typeof(EraDuelTouch).GetMethod("MemoryPartner", Methods);
            var involved = typeof(EraDuelTouch).GetMethod("InvolvesGuest", Methods);
            int MemoryPartner(int id) => (int)partner.Invoke(null, new object[] { id });
            bool Involves(int a, int b) => (bool)involved.Invoke(null, new object[] { a, b });
            Assert.AreEqual(0, MemoryPartner(41), "Retain the source, not its temporary physical ID.");
            Assert.AreEqual(44, MemoryPartner(44));
            Assert.IsTrue(Involves(0, 41));
            Assert.IsTrue(Involves(41, 0));
            Assert.IsFalse(Involves(0, 44));
            Assert.IsFalse((bool)end.Invoke(null, new object[] { job }));
            Assert.IsFalse(Together(), "An unrelated job with the same reference must be left alone.");
            job.onJobEndEventID = "EraDuelTouch_Dismiss";
            Assert.IsTrue(Together());
            guest.NotifyMoveToRoom(new Room_Instance());
            Assert.IsFalse(Together());
            Assert.IsTrue((bool)end.Invoke(null, new object[] { job }));
            Assert.IsTrue((bool)JObject.FromObject(state)["ended"]);
            // A new resident has inherited this reference. Cancellation must leave it in place.
            jobs.Clear();
            guest.isTemporaryActor = false;
            EraDuelTouch.Cancel();
            EraDuelTouch.Cancel();
            Assert.IsFalse(EraDuelTouch.Active);
            Assert.AreEqual(41, MemoryPartner(41));
            Assert.IsFalse(Involves(0, 41));
            Assert.AreSame(guest, campaign.FindInstanceByID(41));
            Assert.AreSame(room, player.CurrentRoom);
        }
        finally
        {
            scr_System_CampaignManager.current = old;
            UnityEngine.Object.DestroyImmediate(player);
            UnityEngine.Object.DestroyImmediate(guest);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }
}
