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
        StringAssert.Contains("「相剑」怪兽或「阿不思的落胤」", Description(55273560));
        StringAssert.Contains("这个回合有融合怪兽被送去自己墓地", Description(55273560));
        StringAssert.Contains("「教导的圣女 艾克莉西娅」以外", Description(60303688));
        StringAssert.Contains("自己不能从额外卡组把怪兽特殊召唤", Description(60303688));
        StringAssert.Contains("对方从那之中随机选1只", Description(27699122));
        StringAssert.Contains("卡组最下面", Description(26847978));
        StringAssert.Contains("连接素材", Description(56196385));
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
        Assert.AreEqual(276, eraCount);
        Assert.AreEqual(301, officialCount);
        Assert.AreEqual("公主•哥布林", translation.QueryThenParse("duel_card_59652"));
        Assert.AreEqual("淫教导的天使", translation.QueryThenParse("duel_card_39770"));
        Assert.AreEqual("淫教导之欲 衍生物", translation.QueryThenParse("duel_card_159773"));
        Assert.AreEqual("淫教导的性徒•艾克莉西娅", translation.QueryThenParse("duel_card_39774"));
        Assert.AreEqual("淫教导的性骑士•弗勒德莉丝", translation.QueryThenParse("duel_card_39775"));
        Assert.AreEqual("淫教导的饲龙•阿不思", translation.QueryThenParse("duel_card_39776"));
        Assert.AreEqual("淫教导的性歌队", translation.QueryThenParse("duel_card_59774"));
        Assert.AreEqual("饲主与饲龙", translation.QueryThenParse("duel_card_59775"));
        Assert.AreEqual("寻欢洞•淫教导", translation.QueryThenParse("duel_card_alt_99770"));
        Assert.IsFalse(translation.HasKey("duel_card_alt_39770"));
        Assert.AreEqual("直播☆双子 姬丝基勒", translation.QueryThenParse("duel_card_36326160"));
        Assert.AreEqual("邪恶★双子 姬丝基勒", translation.QueryThenParse("duel_card_9205574"));
        Assert.AreEqual("阿不思的落胤", translation.QueryThenParse("duel_card_68468459"));
        void CheckOcgCard(int id, string english, string chinese)
        {
            Assert.IsTrue(System.Linq.Enumerable.Any(cards, card => card.id == id && card.name == english), english);
            string key = "duel_card_" + id.ToString(CultureInfo.InvariantCulture);
            Assert.AreEqual(chinese, translation.QueryThenParse(key));
            translation.cachedLang = "en-us";
            Assert.AreEqual(english, translation.QueryThenParse(key));
            translation.cachedLang = "zh-cn";
        }
        CheckOcgCard(73819701, "Fallen of the White Dragon", "白龙之落胤");
        CheckOcgCard(81767889, "Iceblade Token", "冰剑衍生物");
        CheckOcgCard(90179822, "Despian Comedy", "喜剧之死狱乡演员");
        CheckOcgCard(48654323, "White Relic of Dogmatika", "凶导的白圣骸");
        CheckOcgCard(31002402, "Dogmatikalamity", "凶导的福音");
        CheckOcgCard(60921537, "Dogmatikamacabre", "凶导的葬列");
        CheckOcgCard(95679145, "Dogmatika Maximus", "教导的大神祇官");
        CheckOcgCard(51522296, "Dogmatika Alba Zoa", "凶导的白天底");
        CheckOcgCard(35569555, "Dogmatikamatrix", "凶导的圣告");
        CheckOcgCard(99456344, "Dramaturge of Despia", "死狱乡的大导剧神");
        CheckOcgCard(81555617, "Ad Libitum of Despia", "死狱乡的凶剧");
        CheckOcgCard(99543666, "Despia, Theater of the Branded", "烙印剧城 绝望死狱乡");
        CheckOcgCard(18666161, "Despian Proskenion", "死狱乡演员·镜框舞台龙");
        CheckOcgCard(56196385, "Tri-Brigade Kitt", "铁兽战线 姬特");
        CheckOcgCard(42125140, "Dracotail Shaulas", "星辰铗龙 天蝎金牛龙魔");
        CheckOcgCard(91500017, "Toon Bookmark", "卡通书签");
        CheckOcgCard(27699122, "Toon Page-Flip", "卡通翻阅");
        CheckOcgCard(33453260, "Comic Hand", "漫画之手");
        CheckOcgCard(5832914, "Toon Briefcase", "卡通手提箱");
        CheckOcgCard(53094821, "Toon Terror", "卡通恐怖");
        CheckOcgCard(64116319, "Toon Harpie Lady", "卡通鹰身女郎");
        CheckOcgCard(31733941, "Red-Eyes Toon Dragon", "真红眼卡通龙");
        CheckOcgCard(42386471, "Toon Gemini Elf", "卡通双生精灵");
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
