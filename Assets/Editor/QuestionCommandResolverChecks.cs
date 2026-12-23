using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using Question = Event.EventEntry.EventEntry_QuestionCommands;

public class QuestionCommandResolverChecks
{
    sealed class Command : COM
    {
        public Command(string id)
        {
            ID = id;
            comTags.Add("sex");
            ActionPackageClass = "ActionPackage_Sex";
        }

        public override string DisplayName(int index = -1) => ID;
    }

    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    static Index_COM Index(params COM[] commands)
    {
        var index = new Index_COM();
        typeof(Index_COM).GetField("list", Private).SetValue(index, new List<COM>(commands));
        index.RegisterAllID(new List<string>());
        return index;
    }

    // The shipped menus combine overlapping filters inside one group. Separate groups
    // have different continuation or preparation rules and must bind disjoint entries.
    public static void AssertDistinctGroups(Question query, Index_COM index)
    {
        var seen = new HashSet<(string, string, string)>();
        foreach (var group in query.commandGroups)
        {
            void Check(string id, string from, string to)
            {
                Assert.IsTrue(seen.Add((id, from, to)), $"{query.label} has competing groups for {id} ({from} -> {to})");
            }
            foreach (var com in QuestionCommandResolver.Candidates(group, index))
            {
                Check(com.ID, group.doer, group.receiver);
                if (group.allowReverse) Check(com.ID, group.receiver, group.doer);
            }
        }
    }

    [Test]
    public void StagesAndQuestionsUseTheSameTagsIncludingSoloFallback()
    {
        const string json = @"{'self':true,'comTagsAll':['sex','service'],'comTagsAny':['other','service'],
            'comTagsNot':['blocked'],'doerBodyTagsAny':['hand'],'receiverBodyTagsAny':['hand'],
            'receiverBodyTagsNot':['unavailable']}";
        var stage = JsonConvert.DeserializeObject<SexBehaviorStage>(json);
        var matcher = JsonConvert.DeserializeObject<COMTagMatcher>(json);
        var command = new Command("solo") { doerActTags = { "hand" } };
        Assert.IsFalse(stage.Matches(command));
        command.comTags.Add("service");
        Assert.IsTrue(stage.Matches(command));
        Assert.IsTrue(matcher.Matches(command, true));
        Assert.IsFalse(matcher.Matches(command));
        command.requirements.requirement.req_Receivers.BodyTags.Add("hand");
        Assert.IsTrue(matcher.Matches(command));
        command.receiverActTags.Add("unavailable");
        Assert.IsFalse(stage.Matches(command));
        command.receiverActTags.Clear();
        command.comTags.Add("blocked");
        Assert.IsFalse(stage.Matches(command));
    }

    [Test]
    public void MatcherUnionExcludesHiddenItemsAndSpecialCommandsButAllowsNamedPreparation()
    {
        var first = new Command("first") { comTags = { "a", "b" } };
        var second = new Command("second") { comTags = { "b" } };
        var custom = new COM { ID = "touch", ActionPackageClass = "ActionPackage_Interaction" };
        var index = Index(first, second, custom,
            new Command("hidden") { hidden = true, comTags = { "a" } },
            new Command("excluded") { comTags = { "b" } },
            new Command("toy") { comTags = { "a", "toy" } },
            new Command("upgrade") { upgradeFrom = first.ID, comTags = { "a" } },
            new Command("scripted") { comTags = { "a", "eraduel" } },
            new Command("unrelated") { comTags = { "b" }, ActionPackageClass = "ActionPackage_ItemSex" },
            new COM_Folder { ID = "folder", comTags = { "sex", "a" } });
        var group = new QuestionCommandGroup
        {
            matchByTag = { new COMTagMatcher { comTagsAll = { "a" } }, new COMTagMatcher { comTagsAll = { "b" } } },
            includeCOMs = { "first", "touch", "excluded", "missing", "folder" },
            excludeCOMs = { "excluded" }
        };
        CollectionAssert.AreEqual(new COM[] { first, second, custom }, QuestionCommandResolver.Candidates(group, index));
    }

    [Test]
    public void ReopeningRebindsActorsWithoutMutatingTemplatesAndKeepsUpgradePolicyPerGroup()
    {
        var previous = scr_System_Serializer.current;
        var host = new GameObject("Question resolver fixture");
        host.SetActive(false);
        var a = ScriptableObject.CreateInstance<Character_Trainable>();
        var b = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var field = typeof(Character_Trainable).GetField("referenceID", Private);
            field.SetValue(a, 101);
            field.SetValue(b, 102);
            var owner = new EventInstance(a, "", "", immediateInit: false);
            owner.Targets["doer"] = new List<Character_Trainable> { a };
            owner.Targets["partner"] = new List<Character_Trainable> { b };
            var basis = new Command("basis");
            var upgrade = new Command("variant") { upgradeFrom = basis.ID };
            var excluded = new Command("excluded") { upgradeFrom = basis.ID };
            basis.NotifyUpgrade(upgrade);
            basis.NotifyUpgrade(excluded);
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            serializer.MasterList = new MasterList { COMs = Index(basis, upgrade, excluded) };
            var group = new QuestionCommandGroup
            {
                allowReverse = true, allowUpgrades = true, directUpgrades = true,
                includeCOMs = { basis.ID }, excludeCOMs = { excluded.ID }
            };
            var original = new EventAPPreview { autoUndress = true };
            group.template.apPreviews.Add(original);
            var solo = new QuestionCommandGroup { receiver = "none", includeCOMs = { basis.ID }, preparation = true };
            var query = new Question { commandGroups = { group, group, solo }, onSelected = "next" };
            var choices = QuestionCommandResolver.Resolve(owner, query);
            Assert.AreEqual(5, choices.Count);
            Assert.AreEqual(2, choices.FindAll(o => o.commandReverse).Count);
            foreach (var option in choices)
            {
                Assert.IsTrue(option.isCommand && option.commandSelectionOnly);
                Assert.AreEqual("next", option.apSuccessLabel);
                Assert.AreEqual(option.selectedCOM.ID, option.apPreviews[0].com);
                Assert.AreEqual(option.selectedCOM.IsUpgrade, option.apPreviews[0].ignoreRequireExisting);
                Assert.AreEqual(option.commandReverse ? "partner" : "doer", option.commandDoer);
                if (option.commandPreparation)
                {
                    Assert.AreEqual("none", option.commandReceiver);
                    Assert.AreEqual("", option.commandFolder);
                    continue;
                }
                Assert.AreEqual("basis", option.commandFolder);
                Assert.IsTrue(option.apPreviews[0].autoUndress);
                Assert.AreNotSame(original, option.apPreviews[0]);
                Assert.AreEqual(option.commandReverse ? "doer" : "partner", option.commandReceiver);
            }
            Assert.AreEqual("", original.com);
            Assert.AreEqual("", group.template.apSuccessLabel);
            owner.Targets.Remove("partner");
            Assert.AreEqual(1, QuestionCommandResolver.Resolve(owner, query).Count);
            owner.Targets["partner"] = new List<Character_Trainable> { b };
            group.directUpgrades = false;
            Assert.IsFalse(QuestionCommandResolver.Resolve(owner, query).Exists(o => o.apPreviews[0].ignoreRequireExisting));
            serializer.MasterList = new MasterList { COMs = Index(new Command("replacement")) };
            Assert.IsEmpty(QuestionCommandResolver.Resolve(owner, query));
        }
        finally
        {
            scr_System_Serializer.current = previous;
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
            Object.DestroyImmediate(host);
        }
    }
}
