using Newtonsoft.Json;
using NUnit.Framework;
using System.Collections.Generic;
using System.Reflection;

public class UpgradeReloadTests
{
    sealed class Scene : Job_Sex_Group
    {
        public ActionPackage Injected;
        public void StartPeer() => AddPackage_Previous(JsonConvert.DeserializeObject<ActionPackage_Sex>("{'Ticked':true,'duration':2}"));
        public override void InjectPackage(ActionPackage ap, bool skipExistingActors = false)
        {
            Assert.IsTrue(skipExistingActors);
            Assert.IsNull(Injected);
            Injected = ap;
        }

        public void Queue(ActionPackage upgrade, bool running)
        {
            jobRefID = 1003201;
            actorRefIDStorage.Add(1001356, null);
            actorRefIDStorage.Add(1001348, null);
            if (running) AddPackage_Previous(upgrade);
            else AddPackage_Current(upgrade);
        }
    }

    sealed class SuspendedAct : ActionPackage_Sex
    {
        public int Repeats { get; private set; }
        public bool Requested => requested;
        public SuspendedAct() { targetCOMCache = new COM(); }

        // Stop at the handoff to Repeat. Rebuilding live actors requires PlayMode.
        public override void Repeat()
        {
            Assert.IsNotNull(job);
            Assert.AreSame(this, ListEP[0].Package);
            Repeats++;
        }
    }

    [Test]
    public void ReloadRestoresSuspendedActBeforeEitherResumePath()
    {
        // EvaluationPackage reads localized roll labels before the Editor has a game scene.
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.Static | BindingFlags.NonPublic);
        var original = cache.GetValue(null);
        var labels = new Dictionary<string, string>();
        foreach (var suffix in new[] { "autosuccess", "autofailure", "forcedsuccess", "forcedfailure", "success", "failure" })
            labels.Add("ui_diceroll_" + suffix, suffix);
        try
        {
            cache.SetValue(null, labels);
            CheckResumePaths();
        }
        finally { cache.SetValue(null, original); }
    }

    static void CheckResumePaths()
    {
        foreach (bool accepted in new[] { false, true })
        {
            var scene = new Scene();
            var upgrade = new ActionPackage_Sex { requestAccepted = accepted };
            var parent = JsonConvert.DeserializeObject<SuspendedAct>(@"{
                'targetCOMID':'com_sex_oral_kiss', 'duration':-1,
                'doerRefs':[1001356], 'receiverRefs':[1001348],
                'requested':true, 'requestAccepted':true, 'packages':[{}]
            }");
            upgrade.upgradeResumeAct = parent;
            scene.Queue(upgrade, accepted);
            scene.OnAfterDeserialize();
            Assert.AreSame(scene, parent.job);
            Assert.AreSame(parent, parent.ListEP[0].Package);
            Assert.IsTrue(parent.Requested && parent.requestAccepted);
            Assert.AreEqual(-1, parent.Duration);

            scene.RemovePackage_Current(upgrade);
            if (!accepted) scene.StartPeer();
            scene.ResumeUpgradeParent(upgrade);
            scene.ResumeUpgradeParent(upgrade);
            Assert.IsNull(upgrade.upgradeResumeAct);
            Assert.AreEqual(1, parent.Repeats);
            Assert.IsTrue(parent.PackageRepeat);
            if (accepted)
            {
                Assert.IsNull(scene.Injected);
                CollectionAssert.AreEqual(new[] { parent }, scene.CurrentPackages);
            }
            else
            {
                Assert.AreSame(parent, scene.Injected);
                Assert.IsEmpty(scene.CurrentPackages);
            }
        }
    }
}
