using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Question = Event.EventEntry.EventEntry_QuestionCommands;
using Choice = Event.EventEntry.Options;

public class QuestionCommandExecutionChecks
{
    sealed class Interaction : Job_CharaCOM
    {
        public void Register(ActionPackage ap) => AddPackage_Previous(ap);
    }

    [Test]
    public void DescriptionHistoryRequiresAnEarlierSuccessfulCommandForTheSamePair()
    {
        var job = new Interaction();
        var prior = new ReportingCommand();
        var current = new ReportingCommand();
        prior.DoerRefs.Add(1);
        prior.ReceiverRefs.Add(2);
        prior.Ticked = true;
        job.Register(prior);
        Assert.False(job.HasPreviousCommandForDescription(prior, "test", 1, 2));
        job.Register(current);
        Assert.False(job.HasPreviousCommandForDescription(current, "test", 2, 1));
        Assert.False(job.HasPreviousCommandForDescription(current, "other", 1, 2));
        prior.executeSuccessful = false;
        Assert.False(job.HasPreviousCommandForDescription(current, "test", 1, 2));
        prior.executeSuccessful = true;
        Assert.True(job.HasPreviousCommandForDescription(current, "test", 1, 2));
    }

    sealed class CommandOutput : MessageCollect
    {
        public List<string> ReadLines(Character_Trainable perspective)
        {
            var lines = new List<string>();
            foreach (var message in messages_before) RecordText(message, perspective, lines);
            foreach (var message in messages_kojo) RecordText(message, perspective, lines);
            foreach (var message in messages_kojo_after) RecordText(message, perspective, lines);
            foreach (var message in messages_after) RecordText(message, perspective, lines);
            return lines;
        }
    }

    sealed class ReportingCommand : ActionPackage_Sex
    {
        public ReportingCommand() { targetCOMCache = new COM { ID = "test" }; }

        public override void LogMessage_After(MessageCollect m = null)
        {
            m.AddMessage_After(new DescriptionCollector("closing description") { message_excludeRelated = "closing description" });
        }

        public override void LogMessage_Begin(MessageCollect m = null, Character_Trainable injectChara = null)
        {
            var description = new DescriptionCollector("command description", new List<int> { 121 });
            description.Load(new MessageCollect_KojoEntry { message = "begin kojo" });
            description.message_excludeRelated = description.message;
            m.AddMessage_Before(description, true, null);
        }
    }

    [TestCase("SimplifiedSexEvent", "simplified_sex")]
    [TestCase("NightAssaultSexEvent", "night_assault_sex")]
    public void AcceptedCommandNarrationSurvivesEventFlushes(string file, string id)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var begin = typeof(EventUtility).GetMethod("LogCommandBegin", flags);
        var end = typeof(EventUtility).GetMethod("LogCommandEnd", flags);
        var parse = typeof(EventUtility).GetMethod("ParseMessageCollectSections", flags);
        var data = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "..", "Data", "Events", "Sex", file + ".json")));
        var definition = data["Events"]["list"][0];
        Assert.AreEqual(id, (string)definition["ID"]);
        var flushes = definition["events"].SelectMany(e => e["Results"] ?? new JArray())
            .Where(r => (string)r["Type"] == "FlushMessageAll").ToList();
        Assert.IsNotEmpty(flushes);
        var ap = new ReportingCommand();
        var output = new CommandOutput();
        ap.executeSuccessful = false;
        end.Invoke(null, new object[] { ap, output, true, false });
        ap.executeSuccessful = true;
        end.Invoke(null, new object[] { ap, output, false, false });
        Assert.Zero(output.MessageCount);
        begin.Invoke(null, new object[] { id, ap, output });
        Assert.Zero(output.MessageCount, "A refused command must not start.");
        ap.requestAccepted = true;
        begin.Invoke(null, new object[] { "unrelated_event", ap, output });
        Assert.Zero(output.MessageCount);
        var observer = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            foreach (var flush in flushes)
            {
                begin.Invoke(null, new object[] { id, ap, output });
                output.AddKojo(new KojoCollector { collect = new MessageCollect_KojoEntry { message = "result kojo" } });
                output.AddKojoAfter(new KojoCollector { collect = new MessageCollect_KojoEntry { message = "after kojo" } });
                end.Invoke(null, new object[] { ap, output, file == "SimplifiedSexEvent", file == "NightAssaultSexEvent" });
                var args = flush["arguments"].ToObject<List<string>>();
                output.FilterSections((MessageCollectSections)parse.Invoke(null, new object[] { args }));
                var expected = new[] { "command description\nbegin kojo", "result kojo", "after kojo", "closing description" };
                CollectionAssert.AreEqual(expected, output.ReadLines(null));
                CollectionAssert.AreEqual(expected, output.ReadLines(observer));
                output.Clear();
            }
        }
        finally { Object.DestroyImmediate(observer); }
    }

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
            typeof(Choice).GetField("commandRoute", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(option, "parent_go");
            Assert.True(EventUtility.Execute(run, option));
            Assert.AreEqual("parent_go", run.AppendStrings["chosen_label"].Single());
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
