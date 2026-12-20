using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class ArchetypeDeckChecks
{
    public static void CheckPresets()
    {
        string presets = DuelCatalog.PresetRoot;
        var catalog = DuelCatalog.Current;

        foreach (string name in new[] { "Witchcrafter.json", "Dracotail.json", "Maliss.json", "WhiteForestAzamina.json", "Branded.json" })
        {
            var db = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(presets, name)));
            Assert.Greater(db.data.Where(c => c.recipe == null).Sum(c => c.copies), 0, name + " main deck");
            Assert.Greater(db.data.Where(c => c.recipe != null).Sum(c => c.copies), 0, name + " extra deck");
        }

    }

    public static void Run()
    {
        CheckPresets();
        string presets = DuelCatalog.PresetRoot;
        var catalog = DuelCatalog.Current;
        CheckWitchcrafter(catalog, presets);
        CheckDracotail(catalog, presets);
        CheckMaliss(catalog, presets);
        CheckWhiteForestAzamina(catalog, presets);
        CheckBranded(catalog, presets);
    }

    private static void CheckWitchcrafter(DeckCatalog catalog, string presets)
    {
        var db = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(presets, "Witchcrafter.json")));
        var game = new DuelState(db);
        int schmietta = game.Add(21744288, 0, CardZone.Monster);
        int creation = game.Add(57916305, 0, CardZone.Hand);
        int verre = game.Add(21522601, 0, CardZone.Deck);
        int foe = game.Add(84523092, 1, CardZone.Monster);
        int foeSpell = game.Add(57916305, 1, CardZone.Hand);
        int spareSpell = game.Add(83301414, 0, CardZone.Hand);

        // Schmietta tributes self + discards Creation -> Special Summon Madame Verre from Deck.
        Assert.IsTrue(game.TryActivate(0, schmietta, 0, cost: creation));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(schmietta));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(creation));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.PendingChoice);
        Assert.IsTrue(game.ResolveTop(verre));
        Assert.AreEqual(CardZone.Monster, game.Zone(verre));

        // Madame Verre discards spareSpell to silence all opponent face-up monsters.
        Assert.IsTrue(game.TryActivate(0, verre, 0, cost: spareSpell));
        Assert.IsTrue(game.ResolveTop());
        // Silenced foe Haine resolves negated without destroying Madame Verre.
        Assert.IsTrue(game.TryActivate(1, foe, 0, cost: foeSpell, target: verre));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Monster, game.Zone(verre));

        // End Phase: Creation in GY recycles itself to hand while controlling a Witchcrafter.
        game.BeginPhase(Phase.End);
        Assert.IsTrue(game.TryActivate(0, creation, 1));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Hand, game.Zone(creation));
    }

    private static void CheckDracotail(DeckCatalog catalog, string presets)
    {
        var db = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(presets, "Dracotail.json")));
        var game = new DuelState(db);
        int rahu = game.Add(32548318, 0, CardZone.Hand);
        int lukias = game.Add(75003700, 0, CardZone.Deck);
        int urgula = game.Add(70871153, 0, CardZone.Deck);
        int flame = game.Add(5431722, 0, CardZone.Deck);
        int gulamel = game.Add(79755671, 0, CardZone.ExtraDeck);

        // Rahu Dracotail fuses from Deck -> sends Lukias + Urgula as Fusion Material.
        Assert.IsTrue(game.TryActivate(0, rahu, 0));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.PendingChoice);
        Assert.IsTrue(game.ResolveTop(gulamel, materials: new[] { lukias, urgula }));
        Assert.AreEqual(CardZone.Monster, game.Zone(gulamel));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(lukias));

        // Lukias triggers because it was sent to GY as Fusion Material -> Sets Dracotail Flame from Deck.
        Assert.IsTrue(game.TryActivate(0, lukias, 1));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.ResolveTop(flame));
        Assert.AreEqual(CardZone.BackRow, game.Zone(flame));
    }

    private static void CheckMaliss(DeckCatalog catalog, string presets)
    {
        var db = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(presets, "Maliss.json")));
        var game = new DuelState(db);
        int rabbit = game.Add(69272449, 0, CardZone.Hand);
        int dormouse = game.Add(32061192, 0, CardZone.Graveyard);
        int gwc = game.Add(20726052, 0, CardZone.Deck);

        // Normal Summon White Rabbit -> Sets GWC-06 from Deck.
        Assert.IsTrue(game.TryNormalSummon(0, rabbit));
        Assert.IsTrue(game.TryActivate(0, rabbit, 0));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.ResolveTop(gwc));
        Assert.AreEqual(CardZone.BackRow, game.Zone(gwc));

        // GWC-06 activates the same turn it was Set by banishing White Rabbit (ability index 1).
        Assert.IsFalse(game.TryActivate(0, gwc, 0));
        Assert.IsTrue(game.TryActivate(0, gwc, 1, cost: rabbit));
        Assert.AreEqual(CardZone.Banished, game.Zone(rabbit));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.ResolveTop(dormouse));
        Assert.AreEqual(CardZone.Monster, game.Zone(dormouse));

        // White Rabbit triggers in Banished, pays 300 LP and Special Summons itself.
        Assert.IsTrue(game.TryActivate(0, rabbit, 1));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Monster, game.Zone(rabbit));
        Assert.AreEqual(7700, game.Life(0));
    }

    private static void CheckWhiteForestAzamina(DeckCatalog catalog, string presets)
    {
        var db = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(presets, "WhiteForestAzamina.json")));
        var game = new DuelState(db);
        int hallowed = game.Add(94845588, 0, CardZone.Hand);
        int deception = game.Add(66328392, 0, CardZone.Hand);
        int silvia = game.Add(46396218, 0, CardZone.ExtraDeck);

        // The Hallowed Azamina sends a Sinful Spoils card to summon Ilia Silvia from Extra Deck.
        Assert.IsTrue(game.TryActivate(0, hallowed, 0));
        Assert.AreEqual(CardZone.Hand, game.Zone(deception));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.ResolveTop(silvia, materials: new[] { deception }));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(deception));
        Assert.AreEqual(CardZone.Monster, game.Zone(silvia));
    }

    private static void CheckBranded(DeckCatalog catalog, string presets)
    {
        var db = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(presets, "Branded.json")));
        var game = new DuelState(db);
        int brandedFusion = game.Add(44362883, 0, CardZone.Hand);
        int albaz = game.Add(68468459, 0, CardZone.Deck);
        int cartesia = game.Add(95515789, 0, CardZone.Deck);
        int albion = game.Add(87746184, 0, CardZone.ExtraDeck);
        int mirrorjade = game.Add(44146295, 0, CardZone.ExtraDeck);

        // Branded Fusion fuses from Deck into Albion the Branded Dragon.
        Assert.IsTrue(game.TryActivate(0, brandedFusion, 0));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.ResolveTop(albion, materials: new[] { albaz, cartesia }));
        Assert.AreEqual(CardZone.Monster, game.Zone(albion));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(albaz));

        // Albion triggers on Fusion Summon -> banishes Albaz (GY) + Albion (Monster) to summon Mirrorjade!
        Assert.IsTrue(game.TryActivate(0, albion, 0));
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.ResolveTop(mirrorjade, materials: new[] { albaz, albion }));
        Assert.AreEqual(CardZone.Monster, game.Zone(mirrorjade));
        Assert.AreEqual(CardZone.Banished, game.Zone(albaz));
        Assert.AreEqual(CardZone.Banished, game.Zone(albion));
    }
}
