using System;
using System.Collections.Generic;
using System.Reflection;
using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

public sealed class EraRosterChecks
{
    [Test]
    public void SharedBindingsSurviveReload() => Run();

    public static void Run()
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var previousCampaign = scr_System_CampaignManager.current;
        var previousControl = scr_System_CentralControl.current;
        var host = new GameObject("Duel roster checks");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        try
        {
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_CentralControl.current._SafeMode = true;
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(campaign, actors);
            Character_Trainable Create(int id, Humanoid_GenderAppearance appearance)
            {
                var actor = ScriptableObject.CreateInstance<Character_Trainable>();
                actors.Add(id, actor);
                typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, id);
                actor.Appearance = appearance;
                return actor;
            }

            var first = Create(0, Humanoid_GenderAppearance.Male);
            var second = Create(42, Humanoid_GenderAppearance.Female);
            var definitions = new[]
            {
                new CardsDB.CardInfo { id = 39774, eraLinks = new[] { 1880 } },
                new CardsDB.CardInfo { id = 39776, eraLinks = new[] { 1884 } },
                new CardsDB.CardInfo { id = 59775, eraLinks = new[] { 1880, 1884 } },
                new CardsDB.CardInfo { id = 159773, eraLinks = new[] { 1880, 1881, 1888 } },
                new CardsDB.CardInfo { id = 39650 }
            };
            var roster = new EraDuelRoster();
            roster.Configure(definitions);
            Assert.IsNull(roster.ResolveDuelist(0));
            Assert.IsNull(roster.Resolve(39650));
            Assert.IsTrue(roster.IsFemale(39650, true));
            Assert.IsFalse(roster.IsFemale(39650, false));
            Assert.AreEqual(3, roster.Count(159773));
            Assert.Throws<ArgumentOutOfRangeException>(() => roster.Bind(39650, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => roster.BindDuelist(2, 42));
            roster.Bind(39774, 0);
            roster.Bind(59775, 42, 1);
            roster.Bind(39650, 42);
            roster.BindDuelist(0, 0);
            roster.BindDuelist(1, 42);

            var saved = JsonConvert.SerializeObject(roster);
            var loaded = JsonConvert.DeserializeObject<EraDuelRoster>(saved);
            loaded.Configure(definitions);
            Assert.AreSame(first, loaded.ResolveDuelist(0));
            Assert.AreSame(second, loaded.ResolveDuelist(1));
            Assert.AreSame(first, loaded.Resolve(59775));
            Assert.AreSame(first, loaded.Resolve(159773));
            Assert.AreSame(second, loaded.Resolve(39776));
            Assert.AreSame(second, loaded.Resolve(39650));
            Assert.IsTrue(loaded.IsFemale(59775, false, 1));
            var snapshot = loaded.SnapshotGenders();
            Assert.IsFalse(snapshot[59775]);
            loaded.Bind(39774, -1);
            Assert.IsNull(loaded.Resolve(59775));
            Assert.IsTrue(loaded.SnapshotGenders()[59775]);
            Assert.IsFalse(snapshot[59775]);
            loaded.Bind(39776, 999);
            Assert.IsNull(loaded.Resolve(59775, 1));
            Assert.IsFalse(loaded.SnapshotGenders().ContainsKey(59775));
            Assert.AreSame(second, loaded.Resolve(39650));

            var temporary = Create(43, Humanoid_GenderAppearance.Female);
            temporary.isTemporaryActor = true;
            var deck = new[] {
                new CardsDB.CardInfo { id = 39774, type = "Effect Monster", eraLinks = new[] { 1880 } },
                new CardsDB.CardInfo { id = 59775, type = "Fusion Monster", eraLinks = new[] { 1880, 1884 } },
                new CardsDB.CardInfo { id = 39650, type = "Effect Monster", eraGender = "Male" },
                new CardsDB.CardInfo { id = 39771, type = "Ritual Monster" }
            };
            loaded.Configure(deck);
            int generated = 0;
            loaded.Prepare(deck, key => key == 1884 ? first : null, (key, card) => {
                Assert.AreEqual(1880, key);
                generated++;
                return temporary;
            });
            Assert.AreEqual(1, generated);
            var campaignSave = new scr_System_CampaignManager_Serializable {
                ActiveDuel = new EraDuelSave { roster = loaded }
            };
            var restored = JsonConvert.DeserializeObject<scr_System_CampaignManager_Serializable>(
                JsonConvert.SerializeObject(campaignSave)).ActiveDuel.roster;
            restored.Configure(deck);
            Assert.IsTrue(restored.Owns(43));
            Assert.IsFalse(restored.Owns(0));
            Assert.IsFalse(restored.Owns(42));
            Assert.AreSame(temporary, restored.Resolve(39774));
            Assert.AreSame(temporary, restored.Resolve(59775));
            Assert.AreSame(first, restored.Resolve(59775, 1));
            Assert.AreSame(second, restored.Resolve(39650));
            Assert.IsNull(restored.Resolve(39771));
            var removed = new List<Character_Trainable>();
            loaded.Forget(43);
            loaded.Forget(42);
            Assert.IsFalse(loaded.Owns(43));
            Assert.IsNull(loaded.Resolve(39774));
            Assert.IsNull(loaded.Resolve(39650));
            Assert.IsNull(loaded.ResolveDuelist(1));
            restored.Release(actor => { restored.Forget(actor.RefID); removed.Add(actor); });
            restored.Release(removed.Add);
            CollectionAssert.AreEqual(new[] { temporary }, removed);
            Assert.IsNull(restored.Resolve(39774));
            Assert.AreSame(second, restored.Resolve(39650));
            Assert.AreSame(first, restored.ResolveDuelist(0));

            var tokens = new[] {
                new CardsDB.CardInfo { id = 179776, name = "Kama", type = "Token", eraGender = "Female" },
                new CardsDB.CardInfo { id = 159773, name = "Kama", type = "Token", eraLinks = new[] {1880,1881,1888} }
            };
            var practice = new EraDuelRoster();
            practice.Configure(tokens);
            practice.Bind(179776,42);
            practice.BindDuelist(0,42);
            Assert.AreSame(second,practice.Resolve(159773));
            Assert.AreEqual(3,practice.Count(159773));
            practice.IsolatePractice(source => {
                Assert.AreSame(second,source);
                return temporary;
            });
            var copy = JsonConvert.DeserializeObject<EraDuelRoster>(JsonConvert.SerializeObject(practice));
            copy.Configure(tokens);
            Assert.AreSame(temporary,copy.ResolveDuelist(0));
            Assert.AreSame(temporary,copy.Resolve(179776));
            Assert.AreSame(temporary,copy.Resolve(159773));
            Assert.IsFalse(copy.Owns(42));
            campaign.ActiveDuel = new EraDuelSave { roster = copy, practice = true };
            second.BaseID = temporary.BaseID = "practice_source";
            CollectionAssert.AreEqual(new[] {42},campaign.FindRefIDByBaseID("practice_source"));
            copy.Release(actor => Assert.AreSame(temporary,actor));
            Assert.AreSame(second,copy.Resolve(159773));

            // The campaign validates the journal before any phone exists. A
            // newly opened phone must attach to that exact host without replay.
            var testDeck = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
            var original = new EraDuelHost(testDeck, testDeck, practice, "Fixture", "Fixture", true, false);
            string journal = JsonConvert.SerializeObject(original.Save);
            var restore = typeof(scr_System_CampaignManager).GetMethod("RestoreActiveDuel", fields);
            var cache = typeof(scr_System_CampaignManager).GetProperty("ActiveDuelHost", fields);
            removed.Clear();
            void Restore() => restore.Invoke(campaign, new object[] { (Action<Character_Trainable>)removed.Add });
            campaign.ActiveDuel = JsonConvert.DeserializeObject<EraDuelSave>(journal);
            Restore();
            var validated = (EraDuelHost)cache.GetValue(campaign);
            Assert.IsNotNull(validated);
            Assert.AreSame(campaign.ActiveDuel, validated.Save);
            Assert.IsEmpty(removed);
            var phone = host.AddComponent<scr_panel_Cellphone>();
            typeof(scr_panel_Cellphone).GetMethod("LoadDuelSession", fields).Invoke(phone, new object[] { first });
            Assert.AreSame(validated, typeof(scr_panel_Cellphone).GetField("duelHost", fields).GetValue(phone));
            typeof(scr_panel_Cellphone).GetMethod("DetachDuel", fields).Invoke(phone, null);

            // An illegal move discards the new session and its own temporary,
            // leaving the projection, unrelated actor and earlier save intact.
            var unrelated = Create(44, Humanoid_GenderAppearance.Male);
            unrelated.isTemporaryActor = true;
            campaign.ActiveDuel = JsonConvert.DeserializeObject<EraDuelSave>(journal);
            campaign.ActiveDuel.moves.Add(new EraDuelSave.Move(EraDuelSave.Kind.Invalid));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error,
                new System.Text.RegularExpressions.Regex("^Discarded invalid duel during campaign load"));
            Restore();
            Assert.IsNull(campaign.ActiveDuel);
            Assert.IsNull(cache.GetValue(campaign));
            CollectionAssert.AreEqual(new[] { temporary }, removed);
            Assert.IsTrue(validated.Save.roster.Owns(temporary.RefID));
            Assert.AreSame(second, actors[42]);
            Assert.AreSame(unrelated, actors[44]);
        }
        finally
        {
            scr_System_CampaignManager.current = previousCampaign;
            scr_System_CentralControl.current = previousControl;
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
        }
    }
}
