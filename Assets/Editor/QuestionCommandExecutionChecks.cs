using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Question = Event.EventEntry.EventEntry_QuestionCommands;
using Choice = Event.EventEntry.Options;

public class QuestionCommandExecutionChecks
{
    sealed class Run : EventInstance
    {
        public Run(Question query) : base(null, "", "", immediateInit: false)
        {
            currentEntry = query;
            currentEvent = new Event { ID = "simplified_sex", events = {
                query, new Event.EventEntry.EventEntry_Line { label = "next" }
            } };
            currentEvent.OnAfterDeserialize();
        }
        public string Next => nextEntry?.label;
    }

    [Test]
    public void SelectionBindsParticipantsAndContinuesWithoutRunningAP()
    {
        var first = ScriptableObject.CreateInstance<Character_Trainable>();
        var second = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var question = new Question { label = "choose", onSelected = "next" };
            var run = new Run(question);
            run.Targets["a"] = new List<Character_Trainable> { first };
            run.Targets["b"] = new List<Character_Trainable> { second };
            var option = new Choice {
                isCommand = true, commandSelectionOnly = true, commandReverse = true,
                selectedCOM = new COM { ID = "variant" }, commandStoreKey = "chosen",
                commandDoer = "b", commandReceiver = "a", commandName = "Variant",
                apSuccessLabel = question.onSelected,
                apPreviews = { new EventAPPreview { ignoreRequireExisting = true } }
            };
            // Drive the same continuation as a branch after validation. No live campaign or job exists.
            Assert.True(EventUtility.Execute(run, option));
            Assert.AreEqual("next", run.Next);
            Assert.AreSame(second, run.Targets["chosen_doer"][0]);
            Assert.AreSame(first, run.Targets["chosen_receiver"][0]);
            Assert.AreEqual("b", run.AppendStrings["chosen_doer"][0]);
            Assert.AreEqual("variant", run.AppendStrings["chosen_com_direct"][0]);
            var resolve = typeof(EventUtility).GetMethod("ResolveCommandID", BindingFlags.NonPublic | BindingFlags.Static);
            var stage = new EventAPPreview { comKey = "chosen_com" };
            Assert.AreEqual("variant", resolve.Invoke(null, new object[] { run, stage }));
            option.commandReceiver = "none";
            option.selectedCOM = new COM { ID = "base" };
            option.apPreviews[0].ignoreRequireExisting = false;
            Assert.True(EventUtility.Execute(run, option));
            Assert.False(run.Targets.ContainsKey("chosen_receiver"));
            Assert.False(run.AppendStrings.ContainsKey("chosen_com_direct"));
            Assert.AreEqual("base", resolve.Invoke(null, new object[] { run, stage }));
        }
        finally
        {
            Object.DestroyImmediate(first);
            Object.DestroyImmediate(second);
        }
    }

    [Test]
    public void RequiredEmptyQuestionUsesConfiguredDestinationWithoutInjectingButtons()
    {
        var query = new Question { label = "choose", onEmpty = "next",
            options = { new Choice { isDefaultCancel = true } } };
        var owner = new Run(query);
        owner.AppendStrings["sleep_required_player_choices"] = new List<string> { "true" };
        var choices = EventUtility.ExpandOptions(owner, query);
        Assert.IsEmpty(choices);
        Assert.AreEqual(1, query.options.Count);
        owner.silent = true; // Suppress dispatch after the fallback schedules the destination.
        typeof(EventUtility).GetMethod("ContinueEmptyQuestion", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { owner, query });
        Assert.AreEqual("next", owner.Next);
        var regular = new Run(query);
        var box = query.ForDisplay(EventUtility.ExpandOptions(regular, query));
        Assert.AreSame(query.options[0], box.resolvedOptions[0]);
        Assert.IsNull(query.resolvedOptions);
        Assert.AreSame(box.resolvedOptions, EventUtility.ExpandOptions(regular, box));
    }
}
