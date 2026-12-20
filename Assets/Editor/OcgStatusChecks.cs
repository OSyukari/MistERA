using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MistEra.Duels.Ocg;
using NUnit.Framework;
using UnityEngine;

public sealed class OcgStatusChecks
{
    [Test]
    public void InstanceClonesAndIndependentLimits()
    {
        var go = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab"));
        try
        {
            var board = go.GetComponent<scr_Menu_DuelBoard>();
            var first = typeof(scr_Menu_DuelCanvas).GetMethod("FirstLimit", BindingFlags.Instance | BindingFlags.NonPublic);
            bool Accept(uint key) => (bool)first.Invoke(board, new object[] {
                new OcgEffectInfo { Type = 0x88, Maximum = 1, CountCode = key }
            });
            Assert.IsTrue(Accept(1));
            Assert.IsFalse(Accept(1), "EFFECT_COUNT_CODE_SINGLE clones on the same card share one limit");
            Assert.IsTrue(Accept(0));
            Assert.IsTrue(Accept(0), "No count code means each registration has its own limit");
            Assert.IsTrue(Accept(24079759));
            Assert.IsTrue(Accept(24079760));
            Assert.IsFalse(Accept(24079760));
            Assert.IsNull(typeof(scr_Menu_DuelCanvas).GetMethod("StatusOrigin", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { new OcgEffectInfo { Source = 39904, Code = 0x2000e0e5 } }));
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    [Test]
    public void InspectDuel()
    {
        string data = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Data"));
        OcgLibrary.InitializeDefault(data);
        const uint engraver = 60764609, blue = 89631139;
        uint[] main = { engraver, engraver, 98567237, blue, blue, blue, blue, blue, blue, blue };
        var empty = Array.Empty<uint>();
        using var host = new OcgDuelHost(452, new[] { main, main }, new[] { empty, empty },
            0, false, false, startHand: 2, topCards: new[] { new[] { engraver, engraver }, new[] { blue, blue } });
        host.Step();
        var list = new List<OcgEffectInfo>();
        Assert.IsFalse(OcgInspection.Card(host, 1, OcgLocation.Hand, 0, list, 0));
        Assert.IsFalse(OcgInspection.Card(host, 0, OcgLocation.Deck, 0, list, 0));
        int index = host.Prompt.Activatable.FindIndex(a => a.Card.Code == engraver);
        Assert.GreaterOrEqual(index, 0);
        Assert.IsTrue(OcgInspection.Prompt(host, index, out var option, 0), "Check isolated inspection DLL");
        Assert.AreEqual(engraver, option.Script);
        Assert.AreEqual(engraver, option.CountCode);
        Assert.IsTrue(option.Shared);
        Assert.Zero(option.Used);
        Assert.IsTrue(OcgInspection.Card(host, 0, OcgLocation.Hand, host.Prompt.Activatable[index].Card.Sequence, list, 0));
        Assert.IsTrue(list.Exists(e => e.Id == option.Id && e.OperationLine == option.OperationLine));

        var go = new GameObject();
        var old = LocalizeDictionary.Instance;
        var instance = typeof(LocalizeDictionary).GetProperty("Instance");
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", flags);
        var previousCache = cache.GetValue(null);
        try
        {
            var language = go.AddComponent<LocalizeDictionary>();
            var source = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(
                Path.Combine(data, "Dictionary_UI", "dictionary_DuelBoard.json"))).Dictionary;
            instance.SetValue(null, language);
            cache.SetValue(null, new Dictionary<string, string>());
            var type = typeof(scr_Menu_DuelCanvas);
            foreach (var lang in new[] { "zh-cn", "en-us" })
            {
                foreach (var pair in source.Entries[lang]) language.Index.Entries[lang][pair.Key] = pair.Value;
                language.Index.cachedLang = lang;
                LocalizeDictionary.ClearCache();
                var result = ((string name, string tip))type.GetMethod("DescribeEffect", flags)
                    .Invoke(null, new object[] { option });
                StringAssert.Contains(lang == "zh-cn" ? "检索" : "Search", result.name);
                StringAssert.Contains("0/1", result.tip);
                StringAssert.DoesNotContain("Board status_", result.tip);
                string Counter(uint n) => (string)type.GetMethod("CounterLabel", flags).Invoke(null, new object[] { n });
                StringAssert.Contains(lang == "zh-cn" ? "媚药指示物 ×3" : "Aphrodisiac Counter ×3", Counter(0x31e02));
                StringAssert.Contains("0xFABC ×2", Counter(0x2fabc));
                var protection = ((string label, string color))type.GetMethod("Protection", flags).Invoke(null,
                    new object[] { new OcgEffectInfo { Code = 47, Maximum = 1, Used = 1 } });
                StringAssert.Contains("0/1", protection.label);
                Assert.IsNull(protection.color, "Exhausted protection must not appear on the artwork");
            }
        }
        finally
        {
            cache.SetValue(null, previousCache);
            instance.SetValue(null, old);
            UnityEngine.Object.DestroyImmediate(go);
        }
        host.Reply(host.Prompt.Activate(index));
        var link = host.Log.Find(entry => entry.Kind == OcgMsg.Chaining);
        Assert.AreEqual(engraver, link.Code);
        var snapshot = typeof(OcgLogEntry).GetField("Effect", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(snapshot.GetValue(link), "History should retain the exact activated effect");
        void CheckUsage(OcgDuelHost duel)
        {
            Assert.IsTrue(OcgInspection.Card(duel, 0, OcgLocation.Hand, 0, list, 0));
            Assert.IsTrue(list.Exists(e => e.CountCode == engraver && e.Used == 1));
            Assert.IsTrue(list.Exists(e => e.CountCode != engraver && e.Maximum == 1 && e.Used == 0));
        }
        CheckUsage(host);
        using var restored = OcgDuelHost.Restore(host.CreateSave());
        Assert.IsFalse(restored.RestoreFailed);
        CheckUsage(restored);
    }
}
