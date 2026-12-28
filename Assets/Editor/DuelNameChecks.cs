using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MistEra.Duels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public static class DuelNameChecks
{
    static void CheckHeaders(IEnumerable<CardsDB.CardInfo> cards, Dictionary_Index translation)
    {
        var header = new Regex(@"<style=""(Pendulum|Monster|Hyperdimension)"">([^<>\r\n]+)</style>");
        foreach (var card in cards)
        {
            string key = "duel_card_desc_" + card.id.ToString(CultureInfo.InvariantCulture);
            translation.Entries["zh-cn"].TryGetValue(key, out string zh);
            translation.Entries["en-us"].TryGetValue(key, out string en);
            bool Has(string type) => card.type?.Contains(type) == true || card.typeline?.Contains(type) == true;
            // Some Fusion/Xyz imports only identify their Pendulum section in the localized text.
            bool PendulumSection(string text) => text != null &&
                (text.Contains("<style=\"Pendulum\">") || text.Contains("【灵摆】") ||
                 text.Contains("【ERA灵摆效果】") || text.Contains("Pendulum Scale =") ||
                 text.Contains("[ Pendulum Effect ]") || text.Contains("【ERA Pendulum Effect】"));
            bool pendulum = Has("Pendulum") || PendulumSection(zh) || PendulumSection(en);
            bool hyper = Has("Hyperdimension") || card.recipe?.kind == MaterialKind.Hyperdimension;
            if (!pendulum && !hyper) continue;

            Check(zh, "zh-cn");
            // Vidolium has no bundled English description. Validate it as soon as one is supplied.
            if (card.id != 70488851 || en != null) Check(en, "en-us");

            void Check(string raw, string lang)
            {
                string context = lang + " " + key;
                Assert.IsFalse(string.IsNullOrWhiteSpace(raw), context);
                var matches = header.Matches(raw).Cast<Match>().ToArray();
                CollectionAssert.AreEqual(pendulum ? new[] { "Pendulum", "Monster" } : new[] { "Hyperdimension" },
                    matches.Select(m => m.Groups[1].Value).ToArray(), context);
                foreach (var match in matches)
                    Assert.IsFalse(string.IsNullOrWhiteSpace(match.Groups[2].Value), context);
                if (pendulum && card.tags?.Contains("E.R.A") == true)
                {
                    string scale = card.scale.ToString(CultureInfo.InvariantCulture);
                    string title = lang == "zh-cn" ? "ERA灵摆" : "ERA Pendulum";
                    Assert.AreEqual($"←{scale} {title} {scale}→", matches[0].Groups[2].Value, context);
                }
                string plain = DuelNames.FormatHeaders(raw, plain: true);
                StringAssert.DoesNotContain("<style", plain, context);
                StringAssert.DoesNotContain("</style>", plain, context);
                StringAssert.DoesNotContain("----------------------------------------", plain, context);
            }
        }

        foreach (string path in new[] { "Assets/Scenes/GameLoop/Duel/Board/CardText.prefab",
                     "Assets/Scenes/Assets_Loose/Text Popup.prefab" })
            CheckHeaderMesh(path);
    }

    static void CheckHeaderMesh(string path)
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var canvas = new GameObject("Card header test", typeof(Canvas));
        try
        {
            var obj = Object.Instantiate(prefab, canvas.transform, false);
            var label = obj.GetComponentInChildren<TMPro.TextMeshProUGUI>();
            label.OnPreRenderText += DuelCardDetails.DrawHeaderRules;
            foreach (string name in new[] { "Pendulum", "Monster", "Hyperdimension" })
            {
                string raw = $"Body<style=\"{name}\">{name} Effect</style>Body";
                Assert.AreEqual($"Body\n{name} Effect\nBody", DuelNames.FormatHeaders(raw, plain: true));
                label.text = DuelNames.FormatHeaders(raw);
                foreach (int width in new[] { 320, 640, 130 })
                {
                    label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                    label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 400);
                    label.ForceMeshUpdate(true);
                    var info = label.textInfo;
                    Assert.GreaterOrEqual(info.lineCount, 3, name);
                    if (width >= 320) Assert.AreEqual(3, info.lineCount, name);
                    var line = info.lineInfo[1];
                    Assert.Greater(line.visibleCharacterCount, 1, $"{path} {name} {width} isolated leading rule");
                    Assert.Greater(info.lineInfo[info.lineCount - 2].visibleCharacterCount, 1,
                        $"{path} {name} {width} isolated trailing rule");
                    Assert.AreEqual(TMPro.HorizontalAlignmentOptions.Center, line.alignment);
                    var left = info.characterInfo[line.firstVisibleCharacterIndex];
                    var right = info.characterInfo[info.lineInfo[info.lineCount - 2].lastVisibleCharacterIndex];
                    Assert.AreEqual('-', left.character, name);
                    Assert.AreEqual('-', right.character, name);
                    Assert.AreEqual(info.characterInfo[0].color, info.characterInfo[line.firstVisibleCharacterIndex + 2].color);
                    Assert.AreNotEqual(left.color, info.characterInfo[0].color);
                    var mesh = info.meshInfo[left.materialReferenceIndex];
                    Assert.AreEqual(label.rectTransform.rect.xMin + label.margin.x, mesh.vertices[left.vertexIndex].x, .01f);
                    Assert.AreEqual(label.rectTransform.rect.xMax - label.margin.z, mesh.vertices[right.vertexIndex + 2].x, .01f);
                    Assert.AreEqual(0, mesh.colors32[left.vertexIndex].a);
                    Assert.Greater(mesh.colors32[left.vertexIndex + 2].a, 0);
                }
            }
        }
        finally { Object.DestroyImmediate(canvas); }
    }

    public static void Run()
    {
        string projectRoot = Path.Combine(Application.dataPath, "..");
        string root = Path.Combine(projectRoot, "Data", "Cards");
        string ocgRoot = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards"))
            ? Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards") : root;
        string eraRoot = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards"))
            ? Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards") : root;
        var catalog = DeckCatalog.Load(root);
        var cards = catalog.FromJson(@"{""main"":[],""extra"":[]}").data;
        var ocgTranslation = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(
            Path.Combine(ocgRoot, "OCG", "Localization", "duel_cards_loc.json"))).Dictionary;
        var eraTranslation = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(
            Path.Combine(eraRoot, "ERAOCG_nsfw", "Localization", "duel_cards_nsfw_loc.json"))).Dictionary;
        var originalTranslation = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(
            Path.Combine(eraRoot, "ERAOCG_original", "Localization", "duel_cards_original_loc.json"))).Dictionary;
        var translation = new Dictionary_Index();
        translation.MergeWith(ocgTranslation);
        translation.MergeWith(eraTranslation);
        translation.MergeWith(originalTranslation);
        CheckHeaders(cards, translation);
        ocgTranslation.cachedLang = "zh-cn";
        eraTranslation.cachedLang = "zh-cn";
        originalTranslation.cachedLang = "zh-cn";
        translation.cachedLang = "zh-cn";
        Assert.IsTrue(eraTranslation.HasKey("duel_card_100051"), "ERA token in ERA loc");
        Assert.IsFalse(ocgTranslation.HasKey("duel_card_100051"), "ERA token not in OCG loc");
        foreach (var card in cards)
        {
            string key = "duel_card_" + card.id.ToString(CultureInfo.InvariantCulture);
            bool isEra = card.tags?.Contains("E.R.A") == true;
            bool isOriginal = catalog.Module(card.id).StartsWith("BlueArchive") ||
                catalog.Module(card.id).StartsWith("EraOriginal");
            Assert.AreEqual(!isEra && !isOriginal, ocgTranslation.HasKey(key), "OCG loc " + key);
            Assert.AreEqual(isEra, eraTranslation.HasKey(key), "ERA loc " + key);
            Assert.AreEqual(isOriginal, originalTranslation.HasKey(key), "Original loc " + key);
        }
        // Every archetype shown on a card and every searchable field must have a Simplified Chinese label.
        // Labels may live in any merged dictionary file, so collect them the way the runtime does.
        var labels = new HashSet<string>();
        // One field has one key (Docs/OCG/DuelFieldRegistry.md). Two deck_value_ keys with the same
        // label usually mean a second spelling of an existing field was added.
        var fieldOwners = new Dictionary<string, Dictionary<string, string>>
        {
            ["zh-cn"] = new Dictionary<string, string>(),
            ["en-us"] = new Dictionary<string, string>()
        };
        string data = Path.Combine(Application.dataPath, "..", "Data");
        var dictFiles = Directory.GetFiles(Path.Combine(data, "Dictionary_UI"), "*.json")
            .Concat(Directory.GetFiles(data, "*.json", SearchOption.AllDirectories))
            .Concat(new[]
            {
                Path.Combine(ocgRoot, "OCG", "Localization", "duel_cards_loc.json"),
                Path.Combine(eraRoot, "ERAOCG_nsfw", "Localization", "duel_cards_nsfw_loc.json"),
                Path.Combine(eraRoot, "ERAOCG_original", "Localization", "duel_cards_original_loc.json")
            }.Where(File.Exists))
            .Distinct();
        foreach (string file in dictFiles)
        {
            var languages = JObject.Parse(File.ReadAllText(file))?["Dictionary"]?["Entries"] as JObject;
            if (languages == null) continue;
            foreach (var owners in fieldOwners)
            {
                if (!(languages[owners.Key] is JObject entries)) continue;
                foreach (var property in entries.Properties())
                {
                    if (!(property.Value.Type == JTokenType.String && (string)property.Value is string text) ||
                        string.IsNullOrWhiteSpace(text)) continue;
                    if (owners.Key == "zh-cn") labels.Add(property.Name);
                    if (!property.Name.StartsWith("deck_value_")) continue;
                    if (owners.Value.TryGetValue(text, out string other) && other != property.Name)
                        Assert.Fail($"{owners.Key} label \"{text}\" is used by both {other} and {property.Name}; merge them into one field key.");
                    owners.Value[text] = property.Name;
                }
            }
        }
        foreach (string value in catalog.AllCards.Select(card => card.archetype)
                     .Concat(catalog.Fields.Keys).Where(key => !string.IsNullOrEmpty(key) && key[0] != '#').Distinct())
            Assert.IsTrue(labels.Contains("deck_value_" + value), "deck_value_" + value);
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
        int eraCount = 0, officialCount = 0, originalCount = 0;
        foreach (var card in cards)
        {
            if (catalog.Module(card.id).StartsWith("BlueArchive") || catalog.Module(card.id).StartsWith("EraOriginal"))
            {
                originalCount++;
                string description = Description(card.id);
                if (card.type != "Token") StringAssert.Contains("①：", description, card.name);
                continue;
            }
            if (card.tags?.Contains("E.R.A") != true)
            {
                officialCount++;
                if (card.id == 27204312)
                {
                    Assert.IsFalse(translation.HasKey("duel_card_desc_27204312"));
                    StringAssert.Contains(translation.QueryThenParse("duel_card_27204312"), Description(27204311));
                }
                else
                {
                    Description(card.id);
                }
                continue;
            }
            eraCount++;
            string eraDesc = Description(card.id);
            if (catalog.Module(card.id) == "EraMindControl")
            {
                StringAssert.DoesNotContain("\u4e3b\u89d2", eraDesc, card.name);
                StringAssert.DoesNotContain("protagonist", card.desc.ToLowerInvariant(), card.name);
            }
            if (card.type != "Token" && card.type != "Normal Monster") StringAssert.Contains("①：", eraDesc, card.name);
        }
        Assert.AreEqual(833, eraCount);
        Assert.AreEqual(1693, officialCount);
        Assert.AreEqual(63, originalCount);
        Assert.AreEqual("公主•哥布林", translation.QueryThenParse("duel_card_59652"));
        Assert.AreEqual("淫教导的天使", translation.QueryThenParse("duel_card_39770"));
        Assert.AreEqual("淫教导之欲 ERA衍生物", translation.QueryThenParse("duel_card_159773"));
        Assert.AreEqual("淫教导之欲 ERA衍生物", translation.QueryThenParse("duel_card_179776"));
        StringAssert.Contains("淫教导之欲 ERA衍生物", translation.QueryThenParse("duel_card_desc_79776"));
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
        CheckOcgCard(2511, "Labrynth Cooclock", "白银之城的狂时钟");
        CheckOcgCard(1225009, "Arianna the Labrynth Servant", "白银之城的召使 阿里安娜");
        CheckOcgCard(2347656, "Lovely Labrynth of the Silver Castle", "白银之城的拉比林斯");
        CheckOcgCard(5380979, "Welcome Labrynth", "拉比林斯迷宫欢迎");
        CheckOcgCard(33407125, "Labrynth Labyrinth", "白银之迷宫城");
        CheckOcgCard(68779682, "Labrynth Barrage", "拉比林斯迷宫连环阵");
        CheckOcgCard(73602965, "Arias the Labrynth Butler", "白银之城的执事 阿里亚斯");
        CheckOcgCard(81497285, "Lady Labrynth of the Silver Castle", "迷宫城的白银姬");
        CheckOcgCard(92714517, "Big Welcome Labrynth", "拉比林斯迷宫欢迎欢迎大欢迎");
        CheckOcgCard(87074380, "Machina Citadel", "机甲上校");
        CheckOcgCard(45674286, "Machina Unclaspare", "机甲未分类备用兵");
        CheckOcgCard(84797028, "Clockwork Night", "机械驱动之夜");
        CheckOcgCard(41739381, "Clockwork Knight", "机械驱动的骑士");
        CheckOcgCard(52340444, "Sky Striker Mecha - Hornet Drones", "闪刀机-大黄蜂浮游单元");
        CheckOcgCard(52340445, "Sky Striker Ace Token", "闪刀姬衍生物");
        CheckOcgCard(73580471, "Black Rose Dragon", "黑蔷薇龙");
        CheckOcgCard(65475294, "The Unfriendly Amazon", "杀戮同伴的女骑士");
        CheckOcgCard(72656408, "Bystial Baldrake", "深渊之兽 巴尔德鸟龙兽");
        CheckOcgCard(70369116, "Predaplant Verte Anaconda", "捕食植物 食虫粉衣凤梨森蚺");
        CheckOcgCard(46986414, "Dark Magician", "黑魔术师");
        CheckOcgCard(74677422, "Red-Eyes Black Dragon", "真红眼黑龙");
        CheckOcgCard(59400890, "Dark Magician of Destruction", "毁灭之黑魔术师");
        CheckOcgCard(22283204, "The Gaze of Timaeus", "蒂迈欧之眼光");
        CheckOcgCard(37818794, "Red-Eyes Dark Dragoon", "超魔导龙骑士-真红眼龙骑士");
        CheckOcgCard(52947044, "Fusion Destiny", "融合命运");
        CheckOcgCard(60461804, "Destiny HERO - Destroyer Phoenix Enforcer", "命运英雄 毁灭凤凰人");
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
