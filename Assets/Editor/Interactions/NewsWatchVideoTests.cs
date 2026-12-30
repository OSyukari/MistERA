using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public class NewsWatchVideoTests
{
    static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    static readonly string[] ForbiddenMovieTerms =
    {
        "桥段",
        "反转",
        "片尾字幕",
        "剧情",
        "好剧",
        "全集",
        "plot twist",
        "ending credits"
    };

    [Test]
    public void NewsItem_DefinesNewsExpEventConfig_AndEventsExistInDailyPool()
    {
        var itemPath = Path.Combine(ProjectRoot, "Data/ItemDefs/MiscellaneousDefs.json");
        var itemRoot = JObject.Parse(File.ReadAllText(itemPath));
        var newsItemToken = ((JArray)itemRoot["Items"]["list"]).OfType<JObject>()
            .FirstOrDefault(x => (string)x["id"] == "item_videocd_news");
        Assert.IsNotNull(newsItemToken, "item_videocd_news missing from MiscellaneousDefs.json");

        var itemBase = JsonConvert.DeserializeObject<Item_Base>(newsItemToken.ToString(), UtilityEX.SerializerSettings);
        Assert.IsNotNull(itemBase, "Failed to deserialize item_videocd_news");
        Assert.IsNotNull(itemBase.expEventConfig, "item_videocd_news must define its own expEventConfig");
        CollectionAssert.AreEqual(new[] { "exp_event_watch_news" }, itemBase.expEventConfig.expEventIDs);
        CollectionAssert.AreEqual(new[] { "exp_event_watch_news_fail" }, itemBase.expEventConfig.expEventIDs_onFailure);
        Assert.IsFalse(itemBase.expEventConfig.allowOnFailure);

        var expPath = Path.Combine(ProjectRoot, "Data/Events/CommandExpEvents/expEvent_command_daily.json");
        var expRoot = JObject.Parse(File.ReadAllText(expPath));
        var events = ((JArray)expRoot["ExplorationEvents"]["list"]).OfType<JObject>().ToList();
        var topics = ((JArray)expRoot["TalkTopics"]["list"]).OfType<JObject>().ToList();
        var zh = (JObject)expRoot["Dictionary"]["Entries"]["zh-cn"];
        var en = (JObject)expRoot["Dictionary"]["Entries"]["en-us"];

        var passEv = events.FirstOrDefault(e => (string)e["eventID"] == "exp_event_watch_news");
        var failEv = events.FirstOrDefault(e => (string)e["eventID"] == "exp_event_watch_news_fail");
        Assert.IsNotNull(passEv, "exp_event_watch_news missing");
        Assert.IsNotNull(failEv, "exp_event_watch_news_fail missing");

        var topicId = (string)passEv["possibleResults"]?[0]?["talkTopic"]?["topicID"];
        Assert.AreEqual("topic_news_notable_report", topicId);
        Assert.IsTrue(topics.Any(t => (string)t["id"] == topicId), $"Missing talk topic {topicId}");

        foreach (var key in new[]
        {
            "exp_event_watch_news",
            "topic_news_notable_report_text",
            "exp_event_watch_news_result",
            "exp_event_watch_news_fail_result"
        })
        {
            AssertNonEmptyAndNewsAppropriate(zh, key, "zh-cn");
            AssertNonEmptyAndNewsAppropriate(en, key, "en-us");
        }
    }

    [Test]
    public void NewsWatchVideoKojo_HasValidLocalizedResponses_NoCollisions_AndNoMoviePhrasing()
    {
        var newsKojoPath = Path.Combine(
            ProjectRoot,
            "Data/Personality/personality_default/commands/com_furniture_watchVideo_item_videocd_news.json");
        var parentKojoPath = Path.Combine(
            ProjectRoot,
            "Data/Personality/personality_default/commands/com_furniture_watchVideo.json");

        Assert.IsTrue(File.Exists(newsKojoPath), $"Missing {newsKojoPath}");
        var newsRoot = JObject.Parse(File.ReadAllText(newsKojoPath));
        var parentRoot = JObject.Parse(File.ReadAllText(parentKojoPath));

        var entry = ((JArray)newsRoot["Character_Personalities"]["looselist"]).OfType<JObject>()
            .Select(x => (JObject)x["Entry"])
            .FirstOrDefault(e => (string)e["ID"] == "com_furniture_watchVideo_item_videocd_news");
        Assert.IsNotNull(entry, "Entry com_furniture_watchVideo_item_videocd_news missing");

        var zh = (JObject)newsRoot["Dictionary"]["Entries"]["zh-cn"];
        var en = (JObject)newsRoot["Dictionary"]["Entries"]["en-us"];
        var parentZh = (JObject)parentRoot["Dictionary"]["Entries"]["zh-cn"];
        var parentEn = (JObject)parentRoot["Dictionary"]["Entries"]["en-us"];
        Assert.IsNotNull(zh);
        Assert.IsNotNull(en);

        foreach (var prop in zh.Properties())
            Assert.IsNull(parentZh[prop.Name], $"zh-cn dictionary collision on {prop.Name}");
        foreach (var prop in en.Properties())
            Assert.IsNull(parentEn[prop.Name], $"en-us dictionary collision on {prop.Name}");

        var referencedKeys = new HashSet<string>(StringComparer.Ordinal);
        void Walk(JObject node)
        {
            if (node == null) return;
            if (node["responses"] is JArray resps)
            {
                foreach (var r in resps)
                {
                    var key = (string)r;
                    Assert.IsFalse(string.IsNullOrWhiteSpace(key));
                    referencedKeys.Add(key);
                    AssertNonEmptyAndNewsAppropriate(zh, key, "zh-cn");
                    AssertNonEmptyAndNewsAppropriate(en, key, "en-us");
                }
            }
            if (node["variants"] is JArray vars)
                foreach (var v in vars.OfType<JObject>()) Walk(v);
        }
        Walk(entry);
        Assert.GreaterOrEqual(referencedKeys.Count, 18, "Expected full set of news result responses across all tiers");
    }

    [Test]
    public void GeneratedNewsWatchVideoCOM_PrioritizesOwnKojoKey_BeforeGenericWatchVideo()
    {
        var parent = new COM { ID = "com_furniture_watchVideo", useOwnKojo = true };
        var child = new COM_UseItemCOM
        {
            ID = "com_furniture_watchVideo",
            useOwnKojo = true
        };
        var newsItem = JsonConvert.DeserializeObject<Item_Base>(
            "{\"id\":\"item_videocd_news\",\"Tags\":[\"furniture_watchVideo\",\"noFactionReq\"]}",
            UtilityEX.SerializerSettings);

        child.InitializeChildCOM(parent, newsItem);
        child.SetGeneratedFrom(parent, ownText: true, ownKojo: true);
        typeof(COM).GetField("_kojoSource", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(child, parent);

        var keys = new List<string>();
        child.GetKojoKeys(keys);

        Assert.AreEqual("com_furniture_watchVideo_item_videocd_news", child.ID);
        CollectionAssert.AreEqual(
            new[] { "com_furniture_watchVideo_item_videocd_news", "com_furniture_watchVideo" },
            keys);
    }

    static void AssertNonEmptyAndNewsAppropriate(JObject dict, string key, string lang)
    {
        var val = (string)dict[key];
        Assert.IsFalse(string.IsNullOrWhiteSpace(val), $"Missing or empty {lang} key '{key}'");
        foreach (var bad in ForbiddenMovieTerms)
        {
            Assert.IsFalse(
                val.IndexOf(bad, StringComparison.OrdinalIgnoreCase) >= 0,
                $"{lang} key '{key}' contains movie/thriller term '{bad}': {val}");
        }
    }
}
