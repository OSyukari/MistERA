using System;
using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public static class DuelDeckChecks
{
    // The aggregate editor suite is read-only. Never mutate player presets here.
    public static void Run()
    {
        var catalog = DuelCatalog.Current;
        var library = DuelDecks.List();
        var bundled = DeckCatalog.PresetFiles(DuelCatalog.PresetRoot).ToArray();
        CollectionAssert.IsSubsetOf(new[] { "EraGoblin.json", "SkyStriker.ydk", "EvilTwin.json" },
            bundled.Select(path => Path.GetFileName(path)).ToArray());
        Assert.AreEqual(library.Count, library.Select(entry => entry.key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.IsNull(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "../EraGoblin.json"));
        foreach (string key in new[] { "Default/EraGoblin", "Default/EraDogmarra", "Default/EraMachines" })
        {
            var entry = library.Single(e => e.key == key);
            Assert.IsFalse(entry.custom);
            Assert.IsTrue(entry.legal);
            Assert.AreEqual(40, entry.main);
            Assert.AreEqual(15, entry.extra);
            var db = catalog.FromJson(entry.json);
            var deck = new DuelDecks.Draft(db);
            Assert.AreEqual(entry.json, deck.Json());
            Assert.IsTrue(deck.Remove(db.data.First(c => c.recipe == null && c.copies > 0).id));
            Assert.AreEqual(39, deck.Main);
            Assert.IsFalse(deck.Legal);
            Assert.AreEqual(40, entry.main);
            Assert.Throws<InvalidOperationException>(() => DuelDecks.Delete(entry));
            Assert.Throws<InvalidOperationException>(() => DuelDecks.Rename(entry, "Renamed"));
        }
        var partial = library.Single(e => e.key == "Default/Dracotail");
        Assert.IsFalse(partial.legal);
        var ydk = library.Single(e => e.key == "Default/SkyStriker");
        Assert.AreEqual(ydk.json, new DuelDecks.Draft(catalog.FromJson(ydk.json)).Json());
        var draft = new DuelDecks.Draft();
        Assert.IsFalse(draft.Add(catalog.AllCards.First(c => c.type == "Token")));
        Assert.IsFalse(draft.Add(catalog.AllCards.Single(c => c.id == 79840)));
        var sample = catalog.AllCards.Single(c => c.id == 39650);
        for (int i = 0; i < 3; i++) Assert.IsTrue(draft.Add(sample));
        Assert.IsFalse(draft.Add(sample));
        Assert.IsFalse(draft.Add(new CardsDB.CardInfo { id = 1234, name = sample.name }));
        Assert.IsFalse(draft.Add(new CardsDB.CardInfo { id = 2345, alias = sample.id, name = "alternate" }));
        Assert.IsFalse(draft.Remove(1234));
        Assert.AreEqual(3, draft.Count(sample.id));
        Assert.AreEqual(0, sample.copies, "Deck edits must never mutate shared definitions.");
        foreach (var card in catalog.AllCards)
            for (int i = 0; i < 3; i++) draft.Add(card);
        Assert.AreEqual(60, draft.Main);
        Assert.AreEqual(15, draft.Extra);
        Assert.IsTrue(draft.Legal);
        Assert.AreEqual(draft.Json(), new DuelDecks.Draft(catalog.FromJson(draft.Json())).Json());
        foreach (string name in new[] { "", "..", "A.", @"A\B", "../Default", "NUL.json", "COM2", "a:b", "<tag>" })
            Assert.IsFalse(DuelDecks.ValidName(name), name);
        Assert.IsTrue(DuelDecks.ValidName("练习 1"));
        Assert.IsTrue(DuelDecks.ValidName(DuelDecks.DeriveFileName("My: <Custom>/Deck?")));

        // Metadata, ruleset, banlist, signatures and breakdown round-trip.
        var meta = new DuelDecks.Draft
        {
            Name = "Custom: Free Deck",
            Description = "Unrestricted test build",
            Ruleset = DuelDecks.Ruleset.NoRules,
            Banlist = "Era-2026"
        };
        for (int i = 0; i < 4; i++) Assert.IsTrue(meta.Add(sample));
        Assert.IsTrue(meta.Legal);
        Assert.IsTrue(meta.ToggleSignature(sample.id));
        Assert.IsTrue(meta.IsSignature(sample.id));
        Assert.IsFalse(meta.ToggleSignature(99999999));
        var otherCards = catalog.AllCards.Where(c => DuelDecks.Deckable(c) && c.id != sample.id).Take(3).ToArray();
        foreach (var c in otherCards) Assert.IsTrue(meta.Add(c));
        Assert.IsTrue(meta.ToggleSignature(otherCards[0].id));
        Assert.IsTrue(meta.ToggleSignature(otherCards[1].id));
        Assert.IsFalse(meta.ToggleSignature(otherCards[2].id), "Max 3 signature cards");
        string metaJson = meta.Json();
        var reloaded = new DuelDecks.Draft(catalog.FromJson(metaJson), metaJson);
        Assert.AreEqual(meta.Name, reloaded.Name);
        Assert.AreEqual(meta.Description, reloaded.Description);
        Assert.AreEqual(DuelDecks.Ruleset.NoRules, reloaded.Ruleset);
        Assert.AreEqual("Era-2026", reloaded.Banlist);
        CollectionAssert.AreEqual(meta.Signatures, reloaded.Signatures);
        Assert.AreEqual(4, reloaded.Count(sample.id));
        reloaded.Ruleset = DuelDecks.Ruleset.MasterRule;
        Assert.IsFalse(reloaded.Legal, "4 copies must be illegal under MasterRule");
        Assert.IsTrue(reloaded.Remove(otherCards[0].id));
        Assert.IsFalse(reloaded.IsSignature(otherCards[0].id), "Removing last copy clears signature");
        var bd = reloaded.GetBreakdown();
        Assert.AreEqual(reloaded.Main, bd.Monsters + bd.Spells + bd.Traps);
        Assert.AreEqual(reloaded.Extra, bd.Fusion + bd.Synchro + bd.Xyz + bd.Link + bd.OtherExtra);

        var labels = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "..", "Data",
            "Dictionary_UI", "dictionary_DuelBuilder.json")))["Dictionary"]["Entries"];
        CollectionAssert.AreEquivalent(((JObject)labels["en-us"]).Properties().Select(p => p.Name),
            ((JObject)labels["zh-cn"]).Properties().Select(p => p.Name));
    }
}
