using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using MistEra.Duels;
using NUnit.Framework;

public static class DeckLearningChecks
{
    public static void Run()
    {
        LearningStorageChecks.Run();
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var deck = DuelCatalog.Current.FromJson(System.IO.File.ReadAllText(
            DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EvilTwin.json")));
        typeof(DeckAnalysis).GetNestedType("LearningEquivalence", BindingFlags.NonPublic)
            .GetMethod("Check", statics).Invoke(null, new object[] { deck });
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(EraDuelHost).GetNestedType("OpeningPlan", BindingFlags.NonPublic);
        var plan = Activator.CreateInstance(type, members, null, new object[] { new[] { 2, 1, 3, 1 }, 2 }, null);
        var next = type.GetMethod("Next", members);
        int[] Draw(CancellationToken token = default) => (int[])next.Invoke(plan, new object[] { token });
        var memoryType = typeof(EraDuelHost).Assembly.GetType("MistEra.Duels.OpeningMemory", true);
        var memory = Activator.CreateInstance(memoryType, members, null, new object[] { null }, null);
        var nodeType = memoryType.GetNestedType("Node", BindingFlags.NonPublic);
        var nodes = (IList)memoryType.GetField("nodes", members).GetValue(memory);
        void Add(string hand, int parent, bool done)
        {
            var node = Activator.CreateInstance(nodeType, true);
            nodeType.GetField("hand", members).SetValue(node, hand);
            nodeType.GetField("parent", members).SetValue(node, parent);
            nodeType.GetField("done", members).SetValue(node, done);
            nodes.Add(node);
        }
        ((HashSet<string>)memoryType.GetField("completedHands", members).GetValue(memory)).Add("1,2");
        Add("3", -1, true);
        Add("1,3", -1, true);
        Add(null, 1, false);
        Add(null, 1, false);
        Add("0,1", -1, false);
        Add("2,2", -1, false);
        Add("1", -1, false);
        type.GetMethod("Resume", members).Invoke(plan, new[] { memory });
        var resumed = Draw();
        CollectionAssert.AreEqual(new[] { 1, 3 }, resumed);
        type.GetMethod("Requeue", members).Invoke(plan, new object[] { resumed });
        var fresh = new List<string> { string.Join(",", Draw()) };
        CollectionAssert.AreEqual(resumed, Draw());
        fresh.Add(string.Join(",", Draw()));
        CollectionAssert.AreEquivalent(new[] { "1,1", "2,3" }, fresh);
        Assert.IsNull(Draw());
        var cancelled = Assert.Throws<TargetInvocationException>(() => Draw(new CancellationToken(true)));
        Assert.IsInstanceOf<OperationCanceledException>(cancelled.InnerException);
    }
}
