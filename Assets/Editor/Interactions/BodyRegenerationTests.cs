using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class BodyRegenerationTests
{
    sealed class Act : ActionPackage_Sex
    {
        public override string DisplayName => "test act";
        public Act(int minutes, bool started)
        {
            duration = minutes;
            Ticked = started;
        }
    }

    sealed class Interaction : Job_CharaCOM
    {
        public void Queue(ActionPackage act) => AddPackage_Current(act);
        public void Execute(ActionPackage act) => AddPackage_Previous(act);
        public void Complete(ActionPackage act) => packages_completed.Add(act);
    }

    static void Seed(object target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    [Test]
    public void RegenerationIgnoresFinishedActsAndProtectsLiveWork()
    {
        var original = scr_System_CampaignManager.current;
        var host = new GameObject("Regeneration test");
        host.SetActive(false);
        var actor = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            Seed(actor, "referenceID", 42);
            var interaction = new Interaction();
            Seed(actor, "interactionJobPointer", interaction);
            Assert.IsTrue(actor.CanRegenerateBody(out _));

            // ForceExecute2 leaves the instant pulse in the executing list until job cleanup.
            var pulse = new Act(0, true);
            pulse.DoerRefs.Add(actor.RefID);
            interaction.Execute(pulse);
            Assert.IsTrue(actor.CanRegenerateBody(out _), "instant pulse");
            var past = new Act(0, true);
            past.ReceiverRefs.Add(actor.RefID);
            interaction.Complete(past);
            Assert.IsTrue(actor.CanRegenerateBody(out _), "completed event");

            foreach (bool started in new[] { false, true })
            {
                var job = new Interaction();
                Seed(actor, "interactionJobPointer", job);
                var act = new Act(1, started);
                act.ReceiverRefs.Add(actor.RefID);
                if (started) job.Execute(act);
                else job.Queue(act);
                Assert.IsFalse(actor.CanRegenerateBody(out var reason));
                Assert.AreEqual("in sex act test act", reason);
            }

            Seed(actor, "interactionJobPointer", interaction);
            Seed(actor, "currentJobRefID", 7);
            Seed(actor, "currentJobPointer", new Job_Sex_Group());
            Assert.IsFalse(actor.CanRegenerateBody(out var groupReason));
            StringAssert.StartsWith("in sex job", groupReason);
            Seed(actor, "currentJobRefID", -1);
            Seed(actor, "currentJobPointer", null);

            var jobs = new Dictionary<int, Job>();
            Seed(campaign, "Index_JobReferenceID", jobs);
            campaign.specialUpdateJobs.Add(8);
            foreach (var job in new Job[] { new Job_GiveBirth(), new Job_CSection() })
            {
                Seed(job, job is Job_CSection ? "patientRef" : "laborerRefID", actor.RefID);
                jobs[8] = job;
                Assert.IsFalse(actor.CanRegenerateBody(out var reason));
                Assert.AreEqual("a birth job is running", reason);
            }
        }
        finally
        {
            Object.DestroyImmediate(actor);
            Object.DestroyImmediate(host);
            scr_System_CampaignManager.current = original;
        }
    }
}
