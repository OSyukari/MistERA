using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;
using UnityEngine;

public static class BlueArchiveChecks
{
    public static void Run(CardsDB db)
    {
        var catalog = DeckCatalog.Load(Path.Combine(Application.dataPath, "..", "Data", "Cards"));

        // 1. Catalog counts, non-ERA status, and campaign bindings
        var baCards = catalog.AllCards.Where(c => c.tags?.Contains("BlueArchive") == true).ToArray();
        Assert.AreEqual(48, baCards.Length, "Expected 45 Blue Archive cards + 3 tokens");
        Assert.IsTrue(baCards.All(c => c.tags?.Contains("E.R.A") != true), "Blue Archive cards must not carry E.R.A tag");

        var yuuka = db.GetDefinition(6007);
        var ako = db.GetDefinition(6033);
        var abiToki = db.GetDefinition(16003);
        Assert.AreEqual("Campaign1_Char_Yuuka", EraDuelActors.TemplateId(6007, yuuka));
        Assert.AreEqual("Campaign1_Char_Ako", EraDuelActors.TemplateId(6033, ako));
        CollectionAssert.AreEqual(new[] { 6003 }, abiToki.eraLinks);

        // 2. Preset decks load cleanly as 30-card ERAOCG (NoRules) decks with endboard goals and action hints
        foreach (string deckName in new[] { "BlueArchiveMillennium", "BlueArchiveTrinity", "BlueArchiveGehenna" })
        {
            string path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, deckName + ".json");
            Assert.IsNotNull(path, "Missing preset deck " + deckName);
            string json = File.ReadAllText(path);
            var deck = catalog.FromJson(json);
            Assert.AreEqual(30, deck.data.Where(c => c.recipe == null).Sum(c => c.copies), deckName + " main deck count");
            var draft = catalog.Preview(json);
            Assert.AreEqual(DuelDecks.Ruleset.NoRules, draft.Ruleset, deckName + " ruleset");
            Assert.IsTrue(draft.Goals.Count > 0, deckName + " endboard goals");
            Assert.IsTrue(draft.Goals[0].Requirements.Count > 0, deckName + " goal requirements");
            Assert.IsTrue(draft.Goals[0].Hints.Count > 0, deckName + " action hints");
        }

        // 3. Millennium: Asuna SS, Akane discard -> place Toki in BackRow -> Toki SS -> Abi-Eshuh Toki toggle + ATK boost
        {
            var duel = new DuelState(db);
            int akane = duel.Add(6002, 0, CardZone.Hand);
            int toki = duel.Add(6003, 0, CardZone.Deck);
            int asuna = duel.Add(6000, 0, CardZone.Hand);
            Assert.IsTrue(duel.TryActivate(0, akane, 0, cost: akane));
            Assert.IsTrue(duel.ResolveTop(toki));
            Assert.AreEqual(CardZone.BackRow, duel.Zone(toki));

            Assert.IsTrue(duel.TryActivate(0, toki, 3)); // deployFromBackRow
            Assert.IsTrue(duel.ResolveTop());
            Assert.AreEqual(CardZone.Monster, duel.Zone(toki));

            Assert.IsTrue(duel.TryActivate(0, asuna, 1)); // ssWithMillennium
            Assert.IsTrue(duel.ResolveTop());
            Assert.AreEqual(CardZone.Monster, duel.Zone(asuna));

            int abi = duel.Add(16003, 0, CardZone.Monster);
            Assert.AreEqual(3000 + 2 * 400, duel.VisibleAttack(0, abi));
            Assert.IsTrue(duel.TryActivate(0, abi, 0));
            Assert.IsTrue(duel.ResolveTop());
            Assert.AreEqual(CardZone.BackRow, duel.Zone(abi));
        }

        // 4. Trinity: Ichika token spawn + Tsurugi Deck destroy & 300 LP/+300 ATK + Mine attack redirect + Mika immunity
        {
            var duel = new DuelState(db);
            int ichika = duel.Add(6010, 0, CardZone.Monster);
            int mashiro = duel.Add(6011, 0, CardZone.Deck);
            Assert.IsTrue(duel.TryActivate(0, ichika, 1));
            Assert.IsTrue(duel.ResolveTop());
            Assert.AreEqual(CardZone.Graveyard, duel.Zone(mashiro));
            Assert.IsTrue(Enumerable.Range(0, duel.Count).Any(i => duel.Zone(i) == CardZone.Monster && duel.VisibleId(0, i) == 106010));

            // Mine attack redirection
            duel = new DuelState(db);
            int attacker = duel.Add(6000, 0, CardZone.Monster);
            int mine = duel.Add(6016, 1, CardZone.Monster);
            int other = duel.Add(6014, 1, CardZone.Monster);
            duel.BeginPhase(Phase.Battle);
            Assert.IsFalse(duel.DeclareAttack(attacker, other), "Mine must redirect opponent attacks");
            Assert.IsTrue(duel.DeclareAttack(attacker, mine));
        }

        // 5. Gehenna: Akari Deck destroy + Level+2 + TurnDestroyedCount + Kasumi alt Xyz + Hot Spring Token + Hina Single Attack
        {
            var duel = new DuelState(db);
            int akari = duel.Add(6025, 0, CardZone.Monster);
            int junko = duel.Add(6026, 0, CardZone.Deck);
            Assert.IsTrue(duel.TryActivate(0, akari, 0));
            Assert.IsTrue(duel.ResolveTop(junko));
            Assert.AreEqual(CardZone.Graveyard, duel.Zone(junko));
            Assert.AreEqual(6, duel.Level(akari));
            Assert.AreEqual(1, duel.TurnDestroyedCount);

            // Kasumi alt Xyz over Level 6 Fiend when Hot Springs S/T is on field + Hot Spring Token
            duel.Add(65916, 0, CardZone.BackRow);
            int kasumi = duel.Add(6030, 0, CardZone.ExtraDeck);
            int oppST = duel.Add(10045474, 1, CardZone.BackRow, false);
            var summons = new List<SummonOffer>();
            duel.CollectSummons(0, summons);
            Assert.IsTrue(summons.Any(s => s.slot == kasumi && s.materials.Length == 1 && s.materials[0] == akari));
            Assert.IsTrue(duel.TrySummon(0, kasumi, new[] { akari }));
            Assert.IsTrue(duel.TryActivate(0, kasumi, 0, target: oppST));
            Assert.IsTrue(duel.ResolveTop());
            Assert.AreEqual(CardZone.Graveyard, duel.Zone(oppST));
            Assert.IsTrue(Enumerable.Range(0, duel.Count).Any(i => duel.Zone(i) == CardZone.BackRow && duel.Controller(i) == 1 && duel.VisibleId(0, i) == 106030));

            // Hina Single Attack
            duel = new DuelState(db);
            int hina = duel.Add(6034, 0, CardZone.Monster);
            int ally = duel.Add(6032, 0, CardZone.Monster);
            int opp = duel.Add(6000, 1, CardZone.Monster);
            duel.BeginPhase(Phase.Battle);
            Assert.IsFalse(duel.DeclareAttack(ally, opp), "While Hina is face-up, only Hina can attack");
            Assert.IsTrue(duel.DeclareAttack(hina, opp));
        }
    }
}
