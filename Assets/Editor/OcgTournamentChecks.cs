using System;
using System.Collections.Generic;
using System.IO;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgTournamentChecks
{
    static string ProjectRoot => Directory.GetParent(UnityEngine.Application.dataPath).FullName;

    static void InitLibrary()
    {
        string data = Path.Combine(ProjectRoot, "Data");
        string[] scriptDirs =
        {
            Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "OcgScriptsEra"),
            Path.Combine(ProjectRoot, "Mods", "OcgScripts", "OcgScripts")
        };
        OcgLibrary.InitializeDefault(data, scriptDirs);
        var catalog = DeckCatalog.Load(Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Cards"));
        var rows = new List<OcgCatalogCard>(catalog.AllCards.Count);
        for (int i = 0; i < catalog.AllCards.Count; i++)
        {
            var c = catalog.AllCards[i];
            if (c == null || c.id <= 0) continue;
            rows.Add(new OcgCatalogCard
            {
                id = c.id,
                type = c.type,
                race = c.race,
                attribute = c.attribute == CardAttribute.None ? null : c.attribute.ToString().ToUpperInvariant(),
                gender = c.eraGender,
                typeline = c.typeline,
                tags = c.tags,
                level = c.level,
                atk = c.atk,
                def = c.def,
                linkRating = c.linkRating,
                linkMarkers = c.linkMarkers,
                tuner = c.tuner
            });
        }
        OcgLibrary.AddCatalogCards(rows);
    }

    [Test]
    public static void ExportedTournamentDecksAreAllSupported()
    {
        InitLibrary();
        string dir = Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Presets", "TournamentDecks");
        Assert.IsTrue(Directory.Exists(dir), "TournamentDecks directory missing: " + dir);
        var decks = TournamentDecks.LoadFromDirectory(dir);
        Assert.Greater(decks.Count, 0, "Expected at least one exported tournament deck.");

        var unsupported = new List<string>();
        foreach (var d in decks)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(d.name), "Deck missing name: " + d.file);
            Assert.IsFalse(string.IsNullOrWhiteSpace(d.DisplayName), "Deck missing DisplayName: " + d.file);
            if (!d.IsPlayable(OcgDuelHost.Supports))
                unsupported.Add($"{d.file} ({d.name})");
        }
        Assert.IsEmpty(unsupported, "Unsupported tournament decks: " + string.Join(", ", unsupported));
    }

    [Test]
    public static void TournamentOpponentNamePersistsAcrossSaveRestore()
    {
        InitLibrary();
        string dir = Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Presets", "TournamentDecks");
        var decks = TournamentDecks.LoadFromDirectory(dir);
        var picked = TournamentDecks.PickRandomFrom(decks, new Random(12345), OcgDuelHost.Supports);
        Assert.IsNotNull(picked, "Expected PickRandomFrom to return a playable tournament deck.");

        using (var host = new OcgDuelHost(9001,
            new[] { picked.main, picked.main },
            new[] { picked.extra, picked.extra },
            0, false, true)
        {
            Practice = false,
            OpponentRefId = -1,
            OpponentName = picked.DisplayName
        })
        {
            host.Step();
            var save = host.CreateSave();
            Assert.AreEqual(picked.DisplayName, save.opponentName);
            using (var restored = OcgDuelHost.Restore(save))
            {
                Assert.IsFalse(restored.RestoreFailed, "Restore failed for tournament deck duel.");
                Assert.AreEqual(picked.DisplayName, restored.OpponentName);
            }
        }
    }
}
