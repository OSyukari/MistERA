using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class SleepSpotTests
{
    [Test]
    public void BedtimeSearchIncludesAwakeVisitorsInSameRoom()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var previousCampaign = scr_System_CampaignManager.current;
        var previousControl = scr_System_CentralControl.current;
        var host = new GameObject("Bedtime visitor search");
        host.SetActive(false);
        var characters = new Dictionary<int, Character_Trainable>();
        try
        {
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            var map = new Map_Instance();
            typeof(scr_System_CampaignManager).GetField("map", fields).SetValue(campaign, map);
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(campaign, characters);
            var rooms = (Dictionary<int, Room_Instance>)typeof(Map_Instance).GetField("Rooms", fields).GetValue(map);
            rooms.Add(10, new Room_Instance());
            rooms.Add(11, new Room_Instance());

            Character_Trainable Place(int id, int room = 10)
            {
                var c = ScriptableObject.CreateInstance<Character_Trainable>();
                characters.Add(id, c);
                typeof(Character_Trainable).GetField("referenceID", fields).SetValue(c, id);
                var job = new Job_CharaCOM(id);
                typeof(Character_Trainable).GetField("interactionJobPointer", fields).SetValue(c, job);
                typeof(Job).GetField("allusableCOMs_cache", fields).SetValue(job,
                    new List<COM> { new COM { comTags = new List<string> { "initSex" } } });
                map.charaRoomRef.Add(id, room);
                rooms[room].RoomCharaRefs.Add(id);
                return c;
            }

            var actor = Place(1);
            var player = Place(0);
            var visitor = Place(2);
            var member = Place(3);
            var away = Place(4, 11);
            var sleeper = Place(5);
            var statuses = (Dictionary<string, Status_Instance>)typeof(StatsManager)
                .GetField("_statusInstances", fields).GetValue(sleeper.Stats);
            statuses.Add(StatsUtility.Status_Sleeping, new Status_Instance());
            var unavailable = Place(6);
            unavailable.InteractionJob.allusableCOMs.Clear();

            var jobs = new List<Job_CharaCOM> { member.InteractionJob };
            var search = typeof(SleepSexUtility).GetMethod("AddAwakeRoomVisitors", BindingFlags.Static | BindingFlags.NonPublic);
            search.Invoke(null, new object[] { actor, campaign, jobs });
            CollectionAssert.AreEqual(new[] { member.InteractionJob, player.InteractionJob, visitor.InteractionJob }, jobs);
            CollectionAssert.DoesNotContain(jobs, away.InteractionJob);
        }
        finally
        {
            scr_System_CampaignManager.current = previousCampaign;
            scr_System_CentralControl.current = previousControl;
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var c in characters.Values) UnityEngine.Object.DestroyImmediate(c);
        }
    }

    sealed class Furniture : Job_Furniture
    {
        public int RoomChecks { get; private set; }
        public override Room_Instance ParentRoom
        {
            get { RoomChecks++; return null; }
        }

        public void Assign(int actor, string command)
        {
            actorRefIDStorage[actor] = new COM_Match(command);
        }

        public void Complete(int actor, ActionPackage package)
        {
            packages_completed.Add(package);
            actorJobComplete.Add(actor);
        }
    }

    sealed class Spot : ActionPackage_SleepSexSpot
    {
        public void Arrive(Job_Furniture furniture, Character_Trainable actor)
        {
            SetJob(furniture);
            doer_cache = new List<Character_Trainable> { actor };
            doerRefs.Add(actor.RefID);
            requested = true;
            targetCOMCache = new COM { ID = SleepSexUtility.COM_MasturbateSpot };
            Execution();
        }
    }

    [Test]
    public void CompletedSpotWaitsOnlyForItsOwnPendingCallback()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var previous = scr_UpdateHandler.current;
        var host = new GameObject("Spot callbacks");
        host.SetActive(false);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        var other = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var handler = scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            var callbacks = (List<Action>)typeof(scr_UpdateHandler).GetField("eventCallbacks", fields).GetValue(handler);
            var reference = typeof(Character_Trainable).GetField("referenceID", fields);
            reference.SetValue(actor, 1);
            reference.SetValue(other, 2);
            actor.FirstName = other.FirstName = "";
            var furniture = new Furniture();
            furniture.Assign(1, SleepSexUtility.COM_MasturbateSpot);
            furniture.Assign(2, FurnitureOccupancyUtility.COM_DividerLeave);
            var spot = new Spot();
            spot.Arrive(furniture, actor);
            furniture.Complete(1, spot);
            furniture.Complete(2, new ActionPackage_DividerMove());

            Assert.AreEqual(1, callbacks.Count);
            Assert.IsTrue(furniture.UpdateActorPackage(actor, out _));
            Assert.IsFalse(furniture.UpdateActorPackage(other, out _));
            Assert.IsEmpty(furniture.CurrentPackages);

            // Even reassignment to the same command invalidates the old callback.
            furniture.Assign(1, SleepSexUtility.COM_MasturbateSpot);
            Assert.IsFalse(furniture.UpdateActorPackage(actor, out _));
            callbacks[0]();
            Assert.AreEqual(0, furniture.RoomChecks, "A stale callback must not attempt scene setup");

            // An uninterrupted callback checks the room once. Even if that room
            // is gone, the completed job must be releasable on the next search.
            var next = new Spot();
            next.Arrive(furniture, actor);
            furniture.Complete(1, next);
            Assert.IsTrue(furniture.UpdateActorPackage(actor, out _));
            Assert.AreEqual(2, callbacks.Count);
            callbacks[1]();
            Assert.AreEqual(1, furniture.RoomChecks);
            Assert.IsFalse(furniture.UpdateActorPackage(actor, out _));
        }
        finally
        {
            scr_UpdateHandler.current = previous;
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(other);
        }
    }
}
