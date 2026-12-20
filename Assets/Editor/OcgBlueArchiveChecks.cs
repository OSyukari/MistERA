using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public static class OcgBlueArchiveChecks
{
    static readonly string[] Names = { "Millennium", "Trinity", "Gehenna" };

    internal static uint[] Expand(JToken cards)
    {
        return cards.SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
    }

    [Test]
    public static void MasterRuleDecks()
    {
        BlueArchiveChecks.CheckPresets(DeckCatalog.Load(Path.Combine(Application.dataPath, "..", "Data", "Cards")));
    }

    [Test]
    public static void PresetDuels()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        string mod = Path.Combine(root, "Mods", "OcgScriptsEra");
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(
            Path.Combine(mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json")));
        var main = new uint[Names.Length][];
        var extra = new uint[Names.Length][];
        var ids = new HashSet<int>();
        for (int i = 0; i < Names.Length; i++)
        {
            string file = "BlueArchive" + Names[i] + ".json";
            var cards = OcgEraCards.ReadCatalogJson(Path.Combine(mod, "Cards", "ERAOCG_original", file)).ToArray();
            OcgLibrary.AddCatalogCards(cards);
            foreach (var c in cards)
            {
                Assert.IsTrue(ids.Add(c.id), "Duplicate " + c.id);
                Assert.IsTrue(OcgDuelHost.Supports((uint)c.id), "Missing script or stats " + c.id);
                Assert.IsFalse(OcgLibrary.IsEraCard(c.id), "Unexpected E.R.A tag " + c.id);
                Assert.AreEqual(c.tags.Count, OcgEraCards.ExtraSetCodes(c.tags, false).Length, "Missing set " + c.id);
                if (c.id == 106030)
                    Assert.AreEqual(OcgEraCards.TypeSpell | OcgEraCards.TypeToken | OcgEraCards.TypeContinuous,
                        OcgEraCards.ToRow(c).type);
            }
            var preset = JObject.Parse(File.ReadAllText(Path.Combine(mod, "Presets", "Decks", "Original", file)));
            main[i] = Expand(preset["main"]);
            extra[i] = Expand(preset["extra"]);
            Assert.AreEqual(40, main[i].Length);
            Assert.AreEqual(15, extra[i].Length);
            foreach (uint code in main[i].Concat(extra[i]))
                Assert.IsTrue(OcgDuelHost.Supports(code), "Unsupported preset card " + code);
        }
        Assert.AreEqual(48, ids.Count);
        var errors = new List<string>();
        void Capture(IntPtr duel, string message) => errors.Add(message);
        OcgLibrary.ScriptError += Capture;
        try
        {
            for (int i = 0; i < Names.Length; i++)
            {
                int j = (i + 1) % Names.Length;
                string match = Names[i] + " vs " + Names[j];
                var decks = new[] { main[i], main[j] };
                var extras = new[] { extra[i], extra[j] };
                var genders = OcgDuelHost.GenderTable(decks.Concat(extras).SelectMany(d => d).ToList(), null);
                using (var host = new OcgDuelHost((uint)(6000 + i), decks, extras, 0, true, true, genders: genders))
                {
                    host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
                    for (int step = 0; step < 2000 && !host.Finished; step++) host.Step();
                    Assert.IsEmpty(errors, match + "\n" + string.Join("\n", errors));
                    Assert.IsNull(host.Error, match + " " + host.Error);
                    Assert.IsTrue(host.Finished && host.Winner >= 0, match + " did not finish");
                }
            }
        }
        finally { OcgLibrary.ScriptError -= Capture; }
    }
}
