using System;
using System.IO;
using System.Linq;
using System.Text;
using MistEra.Duels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public static class DeckCatalogChecks
{
    private const int Ki = 36326160, Lil = 73810864, Frost = 54257392,
        Yama = 24269961, Requiem = 2463794, Token = 27204312;

    private static void CheckMasterList(DeckCatalog disk, string manifest)
    {
        string root = Path.Combine(Application.dataPath, "..", "Data", "Cards");
        var master = new MasterList();
        Assert.IsTrue(master.List.Contains(master.Cards));
        foreach (var file in Directory.GetFiles(root, "*.json", SearchOption.AllDirectories).OrderByDescending(path => path, StringComparer.Ordinal))
        {
            if (string.Equals(Path.GetFileName(Path.GetDirectoryName(file)), "Localization", StringComparison.OrdinalIgnoreCase)) continue;
            var module = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(file), UtilityEX.SerializerSettings);
            master.Cards.MergeWith(module.Cards);
        }
        master.Cards.RegisterAllID(new System.Collections.Generic.List<string>());
        var catalog = master.Cards.Catalog;
        Assert.IsNotNull(catalog);
        CollectionAssert.AreEqual(disk.AllCards.Select(c => c.id), catalog.AllCards.Select(c => c.id));
        CollectionAssert.AreEquivalent(disk.Fields.Keys, catalog.Fields.Keys);
        Assert.AreEqual(disk.FromJson(manifest).ToJson(), catalog.FromJson(manifest).ToJson());
        Assert.IsTrue(catalog.AllCards.All(c => c.copies == 0));
        var overlay = JsonConvert.DeserializeObject<MasterList>(
            @"{""Cards"":{""modules"":{""TestMod"":{""data"":[{""id"":2147483646,""name"":""Mod card"",""type"":""Spell Card"",
                ""references"":{""tags"":[""Branded"",""TestModField""]}}]}}}}",
            UtilityEX.SerializerSettings);
        master.Cards.MergeWith(overlay.Cards);
        master.Cards.RegisterAllID(new System.Collections.Generic.List<string>());
        Assert.AreEqual("TestMod", master.Cards.Catalog.Module(2147483646));
        Assert.IsFalse(catalog.Fields.Keys.Contains("TestModField"));
        Assert.IsTrue(master.Cards.Catalog.Fields.Keys.Contains("TestModField"));
        Assert.IsTrue(master.Cards.Catalog.Fields.Related(2147483646, 44362883));
        Assert.IsTrue(master.Cards.Catalog.FromJson(manifest).Fields.Matches(2147483646, "Branded", FieldMode.Reference));
        Assert.IsFalse(master.Cards is I_RemoveNSFW);
    }

    public static void Run(CardsDB baseline, DeckAnalysis graph, DeckAnalysis.ComboReport deep)
    {
        var catalog = DuelCatalog.Current;
        string manifest = File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EvilTwin.json"));
        CheckMasterList(catalog, manifest);
        var original = catalog.FromJson(manifest);
        string expected = original.ToJson();
        // Preserve the complete legacy snapshot (including its zero-copy tokens).
        // New modules must not introduce physical copies into the Evil Twin deck.
        var legacyIds = baseline.data.Select(c => c.id).ToHashSet();
        var snapshot = JObject.Parse(expected);
        foreach (var entry in snapshot["data"].Children<JObject>().ToArray())
            if (!legacyIds.Contains((int)entry["id"]))
            {
                Assert.AreEqual(0, (int)entry["copies"]);
                entry.Remove();
            }
        Assert.IsTrue(JToken.DeepEquals(JObject.Parse(baseline.ToJson()), snapshot),
            "Default definitions, order and copy counts");
        Assert.AreEqual(40, original.data.Where(c => c.recipe == null).Sum(c => c.copies));
        Assert.AreEqual(15, original.data.Where(c => c.recipe != null).Sum(c => c.copies));
        Assert.AreEqual(0, original.GetDefinition(Token).copies);

        var reordered = JObject.Parse(manifest);
        var ydk = new StringBuilder("\uFEFF#created by test\n");
        foreach (string zone in new[] { "main", "extra" })
        {
            var reverse = reordered[zone].Children().Reverse().ToArray();
            reordered[zone] = new JArray(reverse);
            ydk.Append('#').AppendLine(zone);
            foreach (var entry in reverse)
                for (int i = 0; i < (int)entry["copies"]; i++)
                    ydk.AppendLine(entry["id"].ToString());
        }
        ydk.AppendLine("!side").AppendLine("99999999");
        Assert.AreEqual(expected, catalog.FromJson(reordered.ToString()).ToJson());
        var imported = catalog.FromYdk(ydk.ToString());
        Assert.AreEqual(expected, imported.ToJson(), "Physical YDK copies fold back into stable slots");
        var ydkPreview = JObject.Parse(catalog.PreviewYdk(ydk.ToString()).Json());
        ydkPreview.Remove("art");
        Assert.IsTrue(JToken.DeepEquals(JObject.Parse(new DuelDecks.Draft(imported).Json()), ydkPreview));
        reordered["name"] = " Preview ";
        reordered["description"] = " Preview description ";
        reordered["banlist"] = "Example";
        reordered["signatures"] = new JArray(Ki, Lil);
        string previewText = reordered.ToString();
        var preview = catalog.Preview(previewText);
        var full = new DuelDecks.Draft(original, previewText);
        Assert.AreEqual(full.Json(), preview.Json());
        Assert.AreEqual(full.GetBreakdown(), preview.GetBreakdown());
        Assert.AreEqual(full.Legal, preview.Legal);
        Assert.IsTrue(preview.Remove(Ki));
        Assert.AreEqual(2, preview.Count(Ki));
        Assert.AreEqual(3, catalog.Preview(previewText).Count(Ki));
        Assert.AreEqual(3, original.GetDefinition(Ki).copies);
        Assert.IsTrue(catalog.AllCards.All(c => c.copies == 0));

        JObject Entry(JObject deck, string zone, int id) =>
            deck[zone].Children<JObject>().Single(c => (int)c["id"] == id);

        var changed = JObject.Parse(manifest);
        Entry(changed, "main", Ki)["copies"] = 2;
        Entry(changed, "main", Lil)["copies"] = 3;
        var edited = new DeckAnalysis(catalog.FromJson(changed.ToString()));
        Assert.AreEqual(55, edited.Opening(new[] { Ki, Ki, Lil, Lil, Lil }).Count);
        Assert.Throws<ArgumentException>(() => edited.Opening(new[] { Ki, Ki, Ki }));
        Assert.AreEqual(3, original.GetDefinition(Ki).copies, "Loading another list mutated an existing deck");
        Assert.AreEqual(expected, catalog.FromJson(manifest).ToJson());

        var missing = Assert.Throws<JsonSerializationException>(() =>
            catalog.FromYdk("#main\n99999998\n99999998\n#extra\n99999999\n!side\n"));
        StringAssert.Contains("99999998", missing.Message);
        StringAssert.Contains("99999999", missing.Message);
        foreach (string invalid in new[] {
            $"#main\n{Token}", $"#main\n{Requiem}", $"#main\n#extra\n{Ki}",
            $"#main\n{Ki}\n{Ki}\n{Ki}\n{Ki}", $"#main\n{Ki}\n#extra\n{Ki}"
        })
        {
            Assert.Throws<JsonSerializationException>(() => catalog.FromYdk(invalid), invalid);
            Assert.Throws<JsonSerializationException>(() => catalog.PreviewYdk(invalid), invalid);
        }
        foreach (var count in new JToken[] { 0, 1.5, "1" })
        {
            Entry(changed, "main", Ki)["copies"] = count;
            Assert.Throws<JsonSerializationException>(() => catalog.FromJson(changed.ToString()));
            Assert.Throws<JsonSerializationException>(() => catalog.Preview(changed.ToString()));
        }
        Entry(changed, "main", Ki)["copies"] = 4;
        Assert.Throws<JsonSerializationException>(() => catalog.FromJson(changed.ToString()));
        var overLimit = catalog.Preview(changed.ToString());
        Assert.AreEqual(4, overLimit.Count(Ki));
        Assert.AreEqual(DuelDecks.DeckIssue.Copies, overLimit.Issue);
        Assert.AreEqual(overLimit.Json(), catalog.Preview(overLimit.Json()).Json());
        var restoreSnapshot = typeof(DeckCatalog).GetMethod("FromMatchSnapshot",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Assert.IsNotNull(restoreSnapshot);
        CardsDB Restore() => (CardsDB)restoreSnapshot.Invoke(catalog, new object[] { changed.ToString() });
        Assert.IsInstanceOf<JsonSerializationException>(
            Assert.Throws<System.Reflection.TargetInvocationException>(() => Restore()).InnerException);
        changed["ruleset"] = "NoRules";
        Assert.AreEqual(4, Restore().GetDefinition(Ki).copies);
        Assert.AreEqual(4, catalog.Preview(changed.ToString()).Count(Ki));
        Assert.AreEqual(DuelDecks.DeckIssue.Copies, catalog.Preview(changed.ToString()).Issue);
        Assert.Throws<JsonSerializationException>(() => catalog.FromJson(changed.ToString()));
        Entry(changed, "main", Ki)["copies"] = 3;
        changed["side"] = new JArray(new JObject { ["id"] = Ki, ["copies"] = 1 });
        foreach (string ruleset in new[] { "MasterRule", "NoRules" })
        {
            changed["ruleset"] = ruleset;
            var split = catalog.Preview(changed.ToString());
            Assert.AreEqual(3, split.Count(Ki));
            Assert.AreEqual(1, split.SideCount(Ki));
            Assert.AreEqual(DuelDecks.DeckIssue.Copies, split.Issue);
            Assert.Throws<JsonSerializationException>(() => catalog.FromJson(changed.ToString()));
            Assert.IsTrue(split.RemoveSide(Ki));
            Assert.IsTrue(split.Legal);
            Assert.AreEqual(3, catalog.FromJson(split.Json()).GetDefinition(Ki).copies);
        }
        foreach (var invalid in new JToken[] { "invalid", new JArray(1),
                     new JArray(new JObject { ["id"] = Token, ["copies"] = 1 }),
                     new JArray(new JObject { ["id"] = Ki, ["copies"] = 0 }),
                     new JArray(new JObject { ["id"] = 99999998, ["copies"] = 1 }),
                     new JArray(new JObject { ["id"] = Ki, ["copies"] = 1 },
                         new JObject { ["id"] = Ki, ["copies"] = 2 }) })
        {
            changed["side"] = invalid;
            Assert.Throws<JsonSerializationException>(() => catalog.Preview(changed.ToString()));
            Assert.Throws<JsonSerializationException>(() => catalog.FromJson(changed.ToString()));
        }

        var learned = graph.CompileComponents(deep);
        var modules = learned.ExportModules(catalog.Module);
        Assert.AreNotEqual(catalog.Module(Ki), catalog.Module(Requiem));
        Assert.IsTrue(modules.ContainsKey(catalog.Module(Ki)));
        Assert.IsTrue(modules.ContainsKey(catalog.Module(Requiem)));
        var fresh = new DeckAnalysis(imported);
        var warm = fresh.ImportModules(modules.Values.Reverse());
        Assert.AreEqual(learned.Count, warm.Count);
        Assert.AreEqual(learned.Count, edited.ImportModules(modules.Values).Count,
            "Copy edits must preserve knowledge of the same definitions");
        var opening = fresh.Opening(new[] { Ki });
        var result = warm.Assemble(opening, s =>
        {
            s.Add(Lil, 1, CardZone.Monster);
            s.Add(Frost, 1, CardZone.Hand);
        }, s => s.TryActivate(1, s.Count - 1, 0));
        Assert.IsNotNull(result.best);
        Assert.IsFalse(result.budgetReached || result.best.board.incomplete);
        Assert.GreaterOrEqual(result.best.interruptions, 2);
        foreach (var move in result.best.plays)
            Assert.IsTrue(move.Replay(opening), $"Warm replay diverged at {move.cardId}");
        Assert.IsTrue(LongComboChecks.Matches(opening));

        var cut = JObject.Parse(manifest);
        Entry(cut, "extra", Yama).Remove();
        var reduced = new DeckAnalysis(catalog.FromJson(cut.ToString()));
        Assert.AreEqual(54, reduced.Opening(new[] { Ki }).Count);
        var partial = reduced.ImportModules(modules.Values);
        Assert.IsTrue(learned.Components.Any(c => c.sourceId == Yama));
        Assert.Less(partial.Count, learned.Count);
        Assert.IsTrue(partial.Components.Any(c => c.sourceId == Ki));
        foreach (var component in partial.Components)
        {
            Assert.AreNotEqual(Yama, component.sourceId);
            Assert.IsFalse(component.consumed.Any(row => row.id == Yama));
            Assert.IsFalse(component.products.Any(row => row.id == Yama));
        }

        // Keep the same card ID and deck counts but change its definition in memory.
        var revision = JObject.Parse(expected);
        Entry(revision, "data", Ki)["atk"] = baseline.GetDefinition(Ki).atk + 1;
        var revised = new DeckAnalysis(CardsDB.LoadJson(revision.ToString()));
        var compatible = revised.ImportModules(modules.Values);
        Assert.Less(compatible.Count, learned.Count);
        Assert.IsFalse(compatible.Components.Any(c => c.sourceId == Ki));
        Assert.IsTrue(compatible.Components.Any(c => c.sourceId == Yama));
        Debug.Log($"DECK_CATALOG modules={modules.Count} warm={warm.Count} " +
                  $"withoutYama={partial.Count} changedKi={compatible.Count}");
    }
}
