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

    public static void Run(CardsDB baseline, DeckAnalysis graph, DeckAnalysis.ComboReport deep)
    {
        string scripts = Path.Combine(Application.dataPath, "Scripts");
        var catalog = DeckCatalog.Load(Path.Combine(scripts, "Cards"));
        string manifest = File.ReadAllText(Path.Combine(scripts, "Decks", "EvilTwin.json"));
        var original = catalog.FromJson(manifest);
        string expected = baseline.ToJson();
        Assert.AreEqual(expected, original.ToJson(), "Default definitions, order and copy counts");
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
        }) Assert.Throws<JsonSerializationException>(() => catalog.FromYdk(invalid), invalid);
        foreach (var count in new JToken[] { 0, 4, 1.5, "1" })
        {
            Entry(changed, "main", Ki)["copies"] = count;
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
