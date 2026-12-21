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
        CollectionAssert.AreEquivalent(new[] { 39551, 39552, 39553, 41816, 59554, 59555, 59556, 59557,
            59558, 59559, 79550, 79551, 99550, 99551, 199551 }, cards.Select(c => c.id));
        foreach (var card in cards)
        {
            Assert.AreEqual(card.id, card.eraocgId);
            Assert.AreEqual(card.id != 199551, DuelDecks.Deckable(card), card.name);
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
        EraCatalogChecks.CheckMainDeck(main.Length, "EraAnusphere");
        Assert.AreEqual(15, extra.Length);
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
