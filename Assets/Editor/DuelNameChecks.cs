using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;

public static class DuelNameChecks
{
    public static void Run()
    {
        string root = Path.Combine(Application.dataPath, "..", "Data", "Cards");
        var catalog = DeckCatalog.Load(root);
        var cards = catalog.FromJson(@"{""main"":[],""extra"":[]}").data;
        var ocgTranslation = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(
            Path.Combine(root, "OCG", "Localization", "duel_cards_loc.json"))).Dictionary;
        var eraTranslation = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(
            Path.Combine(root, "ERAOCG_nsfw", "Localization", "duel_cards_nsfw_loc.json"))).Dictionary;
        var translation = new Dictionary_Index();
        translation.MergeWith(ocgTranslation);
        translation.MergeWith(eraTranslation);
        ocgTranslation.cachedLang = "zh-cn";
        eraTranslation.cachedLang = "zh-cn";
        translation.cachedLang = "zh-cn";
        Assert.IsTrue(eraTranslation.HasKey("duel_card_100051"), "ERA token in ERA loc");
        Assert.IsFalse(ocgTranslation.HasKey("duel_card_100051"), "ERA token not in OCG loc");
        foreach (var card in cards)
        {
            string key = "duel_card_" + card.id.ToString(CultureInfo.InvariantCulture);
            bool isEra = card.tags?.Contains("E.R.A") == true;
            Assert.AreEqual(!isEra, ocgTranslation.HasKey(key), "OCG loc " + key);
            Assert.AreEqual(isEra, eraTranslation.HasKey(key), "ERA loc " + key);
        }
        string Description(int id)
        {
            string key = "duel_card_desc_" + id.ToString(CultureInfo.InvariantCulture);
            Assert.IsTrue(translation.HasKey(key), key);
            string value = translation.QueryThenParse(key);
            Assert.IsTrue(Regex.IsMatch(value, @"[\u3400-\u9fff]"), key);
            // Official names include the middle dot U+30FB.
            Assert.IsFalse(Regex.IsMatch(value, @"[\u3041-\u3096\u30a1-\u30fa]"), key);
            return value;
        }
        Description(100051);
        Assert.AreEqual("(1) a (2) b", DuelNames.Description(new CardsDB.CardInfo { desc = "① a ② b" }));
        int eraCount = 0, officialCount = 0;
        foreach (var card in cards)
        {
            if (card.tags?.Contains("E.R.A") != true)
            {
                if (card.id == 27204312)
                {
                    Assert.IsFalse(translation.HasKey("duel_card_desc_27204312"));
                    StringAssert.Contains(translation.QueryThenParse("duel_card_27204312"), Description(27204311));
                }
                else
                {
                    Description(card.id);
                    officialCount++;
                }
                continue;
            }
            eraCount++;
            string description = Description(card.id);
            if (card.type != "Token") StringAssert.Contains("①：", description, card.name);
        }
        Assert.AreEqual(113, eraCount);
        Assert.AreEqual(218, officialCount);
        Assert.AreEqual("公主•哥布林", translation.QueryThenParse("duel_card_59652"));
        Assert.AreEqual("淫教导的天使", translation.QueryThenParse("duel_card_39770"));
        Assert.AreEqual("淫教导之欲 衍生物", translation.QueryThenParse("duel_card_159773"));
        Assert.AreEqual("直播☆双子 姬丝基勒", translation.QueryThenParse("duel_card_36326160"));
        Assert.AreEqual("邪恶★双子 姬丝基勒", translation.QueryThenParse("duel_card_9205574"));
        Assert.AreEqual("阿不思的落胤", translation.QueryThenParse("duel_card_68468459"));
        StringAssert.Contains("灵摆效果", Description(70488851));
        StringAssert.Contains("卡组最上方", Description(59652));
        StringAssert.Contains("墓地", Description(59652));
        StringAssert.Contains("超量素材", Description(59655));
        StringAssert.Contains("不能作为素材", Description(39913));
        foreach (var language in new[] { "zh-cn", "en-us" })
        {
            translation.cachedLang = language;
            Assert.IsTrue(translation.HasKey("duel_card_100051"),"Generated token");
            var names = new Dictionary<string, string>();
            foreach (var card in cards)
            {
                string key = "duel_card_" + card.id.ToString(CultureInfo.InvariantCulture);
                Assert.IsTrue(translation.HasKey(key), language + " " + card.name);
                string name = translation.QueryThenParse(key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(name), key);
                if (language == "zh-cn")
                    Assert.IsTrue(Regex.IsMatch(name, @"[\u3400-\u9fff]"), name);
                if (names.TryGetValue(card.name, out string shared))
                    Assert.AreEqual(shared, name, card.name);
                names[card.name] = name;
            }
        }
        Assert.AreEqual("unlisted", DuelNames.Card(int.MaxValue, "unlisted"));
        Assert.AreEqual("duelist", DuelNames.Card(-1, "duelist"));
        Assert.AreEqual(string.Empty, DuelNames.Card(null));
    }
}
