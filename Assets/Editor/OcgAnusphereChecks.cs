using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgAnusphereChecks
{
    [Test]
    public static void CatalogAndEventBindings()
    {
        var catalog = DuelCatalog.Current;
        var cards = catalog.AllCards.Where(c => catalog.Module(c.id) == "EraAnusphere").ToList();
        CollectionAssert.AreEquivalent(new[] { 39547, 39551, 39552, 39553, 41816, 59554, 59555, 59556, 59557,
            59558, 59559, 79550, 79551, 99550, 99551, 139547, 139548, 139549, 199551 }, cards.Select(c => c.id));
        foreach (var card in cards)
        {
            Assert.AreEqual(card.id, card.eraocgId);
            Assert.AreEqual(card.type != "Token", DuelDecks.Deckable(card), card.name);
            Assert.IsEmpty(card.abilities);
        }
        DuelNameChecks.Run();
        var events = new EraEventChecks();
        events.EventHasOneValidatedRequestAndBothOutcomePaths();
        events.DuelEventSexComBodyPartScopesAreValid();
    }

    [Test]
    public static void WindBodySurvivesSaveButNotReleaseOrRecycledIds()
    {
        var roster = Newtonsoft.Json.JsonConvert.DeserializeObject<EraDuelRoster>(@"{""windBodies"":[42,43]}");
        var saved = Newtonsoft.Json.Linq.JObject.FromObject(roster);
        CollectionAssert.AreEquivalent(new[] { 42, 43 }, saved["windBodies"].ToObject<int[]>());
        roster = saved.ToObject<EraDuelRoster>();
        roster.Forget(42);
        saved = Newtonsoft.Json.Linq.JObject.FromObject(roster);
        CollectionAssert.AreEqual(new[] { 43 }, saved["windBodies"].ToObject<int[]>());
        roster.Release(_ => Assert.Fail("No owned actors in this fixture"));
        Assert.IsNull(Newtonsoft.Json.Linq.JObject.FromObject(roster)["windBodies"]?.ToObject<int[]>());
    }

    [Test]
    public static void AnusphereNarrationRewriteAndStubFallbacks()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string dir = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var events = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraAnusphere_Events.json")))["Events"]["list"]
            .ToDictionary(e => (string)e["ID"]);
        var loc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraAnusphere_Events_loc.json")))["Dictionary"]["Entries"];
        Assert.AreEqual(41, events.Count);
        foreach (var pair in events)
        {
            Assert.IsNotEmpty((string)pair.Value["_comment_eraocg"], pair.Key);
            Assert.IsNotEmpty((string)pair.Value["_comment"], pair.Key);
            foreach (var r in pair.Value.SelectTokens("$.events[*].options[*].Results[*]"))
                Assert.AreNotEqual("ExecuteAPOnSingleChara", (string)r["Type"], pair.Key);
        }
        // Stubs on 59554 stages 1, 2, 9 must use apPreviews + Option 1 fallback COM.
        foreach (var (trigger, stub, fallback, nextLabel) in new[] {
            ("stage1", "com_eraduel_panty_expose", "com_sex_eraduel_expose", "react"),
            ("stage1_opponent", "com_eraduel_panty_expose", "com_sex_eraduel_expose", "react"),
            ("stage2", "com_eraduel_spank", "com_sex_eraduel_restraint_expose", "react"),
            ("stage2_opponent", "com_eraduel_spank", "com_sex_eraduel_restraint_expose", "react"),
            ("stage9", "com_eraduel_anal_plug", "com_sex_eraduel_anal_loosen", "react_0"),
            ("stage9_opponent", "com_eraduel_anal_plug", "com_sex_eraduel_anal_loosen", "react_0")
        })
        {
            var opts = events["EraDuel_59554_" + trigger]["events"].Single(n => (string)n["label"] == "resolve")["options"];
            Assert.AreEqual(3, opts.Count(), trigger);
            Assert.AreEqual(stub, (string)opts[0]["apPreviews"][0]["com"], trigger);
            Assert.AreEqual(nextLabel, (string)opts[0]["apSuccessLabel"], trigger);
            Assert.AreEqual(fallback, (string)opts[1]["apPreviews"][0]["com"], trigger);
            Assert.AreEqual(12, (int)opts[1]["apPreviews"][0]["repeat"], trigger);
        }
        // 39551/39553 tail_replace preserve 50/50 resist vs obey branches.
        foreach (string id in new[] { "EraDuel_39551_tail_replace", "EraDuel_39553_tail_replace" })
        {
            var roll = events[id]["events"].Single(n => (string)n["label"] == "branch_roll")["options"];
            CollectionAssert.AreEqual(new[] { "randomChance", "0.5" },
                roll[0]["self_chara_conditions"][0]["parameters"].Values<string>().ToArray(), id);
        }
        // 199551 expand and attack_expand branch on duelCounters and use anusphereSegmentsRepeat.
        Assert.AreEqual("copy_1", (string)events["EraDuel_199551_expand"]["events"].Single(n => (string)n["label"] == "branch_copy")["options"][0]["Results"][0]["arguments"][1]);
        Assert.AreEqual("one_0", (string)events["EraDuel_199551_attack_expand"]["events"].Single(n => (string)n["label"] == "branch_copy")["options"][0]["Results"][0]["arguments"][1]);
        foreach (string trig in new[] { "expand", "burst", "attack_expand", "attack_burst" })
        {
            var ap = events["EraDuel_199551_" + trig]["events"].Single(n => (string)n["label"] == "resolve")["options"][0]["apPreviews"][0];
            Assert.AreEqual("anusphereSegmentsRepeat", (string)ap["repeatKey"], trig);
        }
        // 39553_tail_level, 59554 stage10_opponent and finish_opponent restore post-AP closing lines.
        Assert.AreEqual("ed_39553_tail_level_4", (string)events["EraDuel_39553_tail_level"]["events"].Last()["line"]);
        Assert.AreEqual("ed_59554_s10_end_1", (string)events["EraDuel_59554_stage10_opponent"]["events"].Last()["line"]);
        Assert.AreEqual("ed_59554_fin_end_1", (string)events["EraDuel_59554_finish_opponent"]["events"].Last()["line"]);
        // Localization parity and zero Japanese kana.
        var zh = ((Newtonsoft.Json.Linq.JObject)loc["zh-cn"]).Properties().Select(p => p.Name).ToHashSet();
        var en = ((Newtonsoft.Json.Linq.JObject)loc["en-us"]).Properties().Select(p => p.Name).ToHashSet();
        CollectionAssert.AreEquivalent(zh, en);
        foreach (var key in zh)
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch((string)loc["zh-cn"][key], @"[\u3040-\u309F\u30A0-\u30FF]"), key);
    }

    [Test]
    public static void PresetDuel()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        foreach (string module in new[] { "EraAnusphere", "EraCrossSupport", "EraMindControl", "EraGeneric" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
                "Cards", "ERAOCG_nsfw", module + ".json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScripts",
            "Cards", "OCG", "Gusto.json")));
        var catalog = DuelCatalog.Current;
        var deck = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraAnusphere.json")));
        uint[] Cards(bool extra) => deck.data.Where(c => c.copies > 0 && (c.recipe != null) == extra)
            .SelectMany(c => Enumerable.Repeat((uint)c.id, c.copies)).ToArray();
        var main = Cards(false);
        var extra = Cards(true);
        EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraAnusphere");
        CollectionAssert.DoesNotContain(main, 199551u);
        CollectionAssert.Contains(catalog.Fields.GeneratedCards(99551), 199551);
        CollectionAssert.Contains(catalog.Fields.GeneratedCards(199551), 79846);
        Assert.IsTrue(OcgLibrary.TryGetCard(199551, out var spell));
        Assert.AreEqual(OcgEraCards.TypeSpell | OcgEraCards.TypeEquip, spell.type);
        var genders = OcgDuelHost.GenderTable(main.Concat(extra), null);
        Assert.AreEqual(OcgEraCards.GenderFemale, genders[54455435]);
        var errors = new List<string>();
        void Error(IntPtr _, string message) => errors.Add(message);
        OcgLibrary.ScriptError += Error;
        try
        {
            using var host = new OcgDuelHost(424242, new[] { main, main }, new[] { extra, extra },
                0, true, true, genders: genders, duelistCodes: new[] { 54455435, OcgDuelHost.DuelistAvatarSeat1 },
                duelistRows: new[] { new OcgLibrary.CardRow(), new OcgLibrary.CardRow {
                    code = OcgDuelHost.DuelistAvatarSeat1, type = OcgEraCards.TypeMonster | OcgEraCards.TypeNormal,
                    level = 1, race = 1, attribute = 8 } });
            Assert.AreEqual(8u, host.DuelistAttribute(0), "Winda uses the registered card attribute");
            Assert.AreEqual(8u, host.DuelistAttribute(1), "Use the duel-local avatar attribute before the EARTH template");
            for (int i = 0; i < 2000 && !host.Finished; i++) host.Step();
            Assert.IsEmpty(errors, string.Join("\n", errors));
            Assert.IsTrue(host.Finished, "The preset mirror duel did not finish within 2000 prompts.");
        }
        finally { OcgLibrary.ScriptError -= Error; }
    }
}
