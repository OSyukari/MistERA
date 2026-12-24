using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public static class DuelDeckChecks
{
    internal static IEnumerable<CardsDB.CardInfo> DistinctMain(DeckCatalog catalog, CardsDB.CardInfo first)
    {
        var names = new HashSet<string> { first.name };
        var identities = new HashSet<int> { first.alias > 0 ? first.alias : first.id };
        yield return first;
        foreach (var card in catalog.AllCards)
            if (DuelDecks.Deckable(card) && card.recipe == null && card.tags?.Contains("E.R.A") != true &&
                names.Add(card.name) && identities.Add(card.alias > 0 ? card.alias : card.id))
                yield return card;
    }

    static void CheckCardSearch(DeckCatalog catalog)
    {
        // Representative MDPro3 ByType order, including ties on stats, category and ID.
        var expected = new[] {
            81767889, 22073844, 27204311, 99456344, 71074418, 73355772, 69680031, 60145298, 23151193,
            18666161, 51522296, 15982593, 90448279, 70488851, 93672138,
            56787189, 32548318, 44362883, 31002402, 60921537, 93595154
        };
        CollectionAssert.AreEqual(expected, catalog.AllCards.Select(c => c.id).Where(id => expected.Contains(id)));
        CollectionAssert.IsOrdered(catalog.AllCards.Select(c => c.tags?.Contains("E.R.A") == true ? 1 : 0).ToArray());
        var search = typeof(scr_Menu_DuelCanvas).GetMethod("FilteredCatalog",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.IsNotNull(search);
        var conditionType = search.GetParameters()[3].ParameterType;
        var conditions = (System.Collections.IDictionary)Activator.CreateInstance(conditionType);
        int[] Results(Func<CardsDB.CardInfo, bool> matches)
        {
            var cards = (IEnumerable<CardsDB.CardInfo>)search.Invoke(null, new object[] { catalog, matches, null, conditions });
            var ids = cards.Select(c => c.id).ToArray();
            CollectionAssert.AllItemsAreUnique(ids);
            var found = new HashSet<int>(ids);
            CollectionAssert.AreEqual(catalog.AllCards.Select(c => c.id).Where(found.Contains), ids);
            return ids;
        }

        var fields = catalog.Fields;
        var albaz = catalog.AllCards.Single(c => c.id == 68468459);
        CollectionAssert.AreEquivalent(new[] { 68468460, 68468461 }, albaz.alternateArt);
        Assert.IsFalse(catalog.AllCards.Any(c => albaz.alternateArt.Contains(c.id)));
        var prints = catalog.AllCards.SelectMany(c => c.alternateArt ?? Array.Empty<int>()).ToList();
        CollectionAssert.AllItemsAreUnique(prints);
        CollectionAssert.DoesNotContain(prints, 27204312, "The adjacent token is a separate definition.");
        CollectionAssert.DoesNotContain(prints, 73819701, "Always treated as a name is not a print alias.");
        foreach (var card in catalog.AllCards)
        {
            var children = fields.ChildCards(card.id);
            var parents = fields.ParentCards(card.id);
            if (!DuelDecks.Deckable(card))
                Assert.IsNotEmpty(parents, "Missing direct navigation for card " + card.id);
            CollectionAssert.AllItemsAreUnique(children);
            CollectionAssert.AllItemsAreUnique(parents);
            foreach (int id in children) CollectionAssert.Contains(fields.ParentCards(id), card.id);
            foreach (int id in parents) CollectionAssert.Contains(fields.ChildCards(id), card.id);
        }
        // A search hit on a child that cannot enter a deck resolves to every direct parent.
        var vineParents = new[] { 59705, 79771, 99700, 99703 };
        CollectionAssert.AreEquivalent(vineParents, fields.ParentCards(199700));
        CollectionAssert.AreEquivalent(vineParents, Results(c => c.id == 199700));
        CollectionAssert.AreEquivalent(new[] { 27204312 }, fields.ChildCards(27204311));
        CollectionAssert.AreEquivalent(new[] { 27204311 }, Results(c => c.id == 27204312));
        CollectionAssert.AreEquivalent(new[] { 35552986 }, fields.ChildCards(35552985));
        CollectionAssert.AreEquivalent(new[] { 35552985 }, Results(c => c.id == 35552986));

        // Collectible commands keep their generator links but appear directly in search.
        var generators = new[] { 59539, 99665, 99666, 188009, 39870, 39871, 39872, 79849, 79852, 79859, 99731, 99734, 99735, 99736, 99550, 99631, 99715, 179717, 179718 };
        CollectionAssert.AreEquivalent(new[] { 99631 }, fields.ParentCards(199631));
        CollectionAssert.AreEquivalent(new[] { 99631 }, Results(c => c.id == 199631));
        CollectionAssert.AreEquivalent(new[] { 99631, 79813 }, fields.ParentCards(179813));
        CollectionAssert.AreEquivalent(new[] { 99631, 79813 }, Results(c => c.id == 179813));
        var allGenerators = generators.Append(99737).ToArray();
        foreach (int id in Enumerable.Range(79840, 9))
        {
            var parents = id >= 79843 && id <= 79847 ? allGenerators : generators;
            CollectionAssert.AreEquivalent(id == 79846 ? parents.Append(199551) : parents, fields.ParentCards(id));
        }
        CollectionAssert.AreEquivalent(new[] { 99551 }, Results(c => c.id == 199551));
        CollectionAssert.AreEquivalent(Enumerable.Range(79840, 9).Append(59539),
            Results(c => c.id == 59539 || c.id >= 79840 && c.id <= 79848));
        CollectionAssert.AreEquivalent(new[] { 99631, 79813 }, Results(c => c.id == 99631 || c.id == 179813 || c.id == 199631));

        // Being generated does not, by itself, prevent a card from appearing in a deck.
        CollectionAssert.AreEquivalent(new[] { 79760, 79761, 99760 }, fields.ParentCards(39760));
        CollectionAssert.AreEquivalent(new[] { 39760, 39761 }, fields.ChildCards(99760));
        CollectionAssert.AreEquivalent(new[] { 79760, 79761, 99760 }, Results(c => c.id == 39760));
        CollectionAssert.AreEquivalent(new[] { 39761 }, Results(c => c.id == 39761));
        CollectionAssert.DoesNotContain(fields.ChildCards(44362883), 68468459, "A named reference is not a generated card");
        CollectionAssert.AreEqual(catalog.AllCards.Where(DuelDecks.Deckable).Select(c => c.id), Results(_ => true));
        Assert.IsEmpty(Results(_ => false));

        var types = new HashSet<string> { "Spell Card", "Trap Card" };
        conditions.Add(Enum.Parse(conditionType.GetGenericArguments()[0], "Type"), types);
        CollectionAssert.AreEqual(catalog.AllCards.Where(c => DuelDecks.Deckable(c) && types.Contains(c.type))
            .Select(c => c.id), Results(_ => true));
    }

    static void CheckProbability(DeckCatalog catalog)
    {
        var first = catalog.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe == null);
        var cards = DistinctMain(catalog, first).Take(14).ToArray();
        var extra = catalog.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe != null && !cards.Any(m => m.name == c.name));
        var deck = new DuelDecks.Draft { Ruleset = DuelDecks.Ruleset.NoRules };
        Assert.IsNull(JObject.Parse(deck.Json())["probability"]);
        Assert.AreEqual(5, deck.HandSize);
        for (int i = 0; i < 40; i++) Assert.IsTrue(deck.Add(cards[i / 3]));
        Assert.IsTrue(deck.Add(extra));
        var starter = new DeckProbability.Category { Name = "Starter", CardIds = { cards[0].id } };
        deck.Categories.Add(starter);
        var saved = new DeckProbability.Snapshot(deck);
        Assert.IsTrue(deck.Remove(cards[0].id));
        Assert.Contains(cards[0].id, starter.CardIds);
        Assert.AreEqual(1d - 435897d / 658008d, saved.Calculate().Joint, 1e-12);
        Assert.AreEqual(1d - 34d * 33 / (39 * 38), new DeckProbability.Snapshot(deck).Calculate().Joint, 1e-12);
        Assert.Throws<OperationCanceledException>(() => saved.Calculate(new System.Threading.CancellationToken(true)));
        Assert.IsTrue(deck.Remove(cards[0].id));
        Assert.IsTrue(deck.Remove(cards[0].id));
        Assert.IsEmpty(starter.CardIds);
        Assert.AreEqual(0, new DeckProbability.Snapshot(deck).Calculate().Joint);

        // Exhaust every physical hand and every legal assignment, independently of the
        // grouped probability solver. Copies of A may satisfy different categories.
        deck = new DuelDecks.Draft { Ruleset = DuelDecks.Ruleset.NoRules };
        int[] physical = { 0, 0, 1, 2, 3, 4 };
        foreach (int index in physical) Assert.IsTrue(deck.Add(cards[index]));
        Assert.IsEmpty(new DeckProbability.Snapshot(deck).Calculate().Rates);
        deck.HandSize = 2;
        for (int i = 0; i < 2; i++)
            deck.Categories.Add(new DeckProbability.Category { CardIds = { cards[0].id } });
        Assert.AreEqual(1d / 15, new DeckProbability.Snapshot(deck).Calculate().Joint, 1e-12);
        deck.Categories.Clear();
        deck.Categories.Add(new DeckProbability.Category
            { Name = "Starter", Max = 1, CardIds = { cards[0].id, cards[1].id } });
        deck.Categories.Add(new DeckProbability.Category
            { Name = "Other", Max = 2, CardIds = { cards[0].id, cards[2].id } });
        deck.Categories.Add(new DeckProbability.Category
            { Name = "Avoid", Min = 0, Max = 0, CardIds = { cards[3].id } });
        for (int size = 0; size <= physical.Length + 1; size++)
        {
            deck.HandSize = size;
            var result = new DeckProbability.Snapshot(deck).Calculate();
            int total = 0, successes = 0;
            var individual = new int[deck.Categories.Count];
            for (int mask = 0; mask < (1 << physical.Length); mask++)
            {
                var hand = physical.Where((_, i) => (mask & (1 << i)) != 0).Select(i => cards[i].id).ToArray();
                if (hand.Length != Math.Min(size, physical.Length)) continue;
                total++;
                var assigned = new int[deck.Categories.Count];
                for (int i = 0; i < individual.Length; i++)
                {
                    var category = deck.Categories[i];
                    int count = hand.Count(category.CardIds.Contains);
                    if (count >= category.Min && count <= category.Max) individual[i]++;
                }
                if (Assign(0)) successes++;
                bool Assign(int position)
                {
                    if (position == hand.Length)
                        return assigned.Select((n, i) => n >= deck.Categories[i].Min).All(ok => ok);
                    bool matched = false;
                    for (int i = 0; i < assigned.Length; i++)
                    {
                        var category = deck.Categories[i];
                        if (!category.CardIds.Contains(hand[position])) continue;
                        matched = true;
                        if (assigned[i] >= category.Max) continue;
                        assigned[i]++;
                        if (Assign(position + 1)) return true;
                        assigned[i]--;
                    }
                    return !matched && Assign(position + 1);
                }
            }
            Assert.AreEqual((double)successes / total, result.Joint, 1e-12, "Draw " + size);
            for (int i = 0; i < individual.Length; i++)
                Assert.AreEqual((double)individual[i] / total, result.Rates[i], 1e-12, "Category " + i);
        }
        deck.Categories[1].Max = int.MaxValue;
        string json = deck.Json();
        var loaded = catalog.Preview(json);
        Assert.AreEqual(physical.Length + 1, loaded.HandSize);
        Assert.AreEqual("Other", loaded.Categories[1].Name);
        Assert.AreEqual(int.MaxValue, loaded.Categories[1].Max);
        Assert.AreEqual(0, loaded.Categories[2].Max);
        Assert.AreEqual(json, loaded.Json());
        Assert.AreEqual(json, new DuelDecks.Draft(catalog.FromJson(json), json).Json());
    }

    static void CheckCardBanlists()
    {
        var master = Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(
            @"{""Cards"":{""modules"":{""Limits"":{""data"":[
                {""id"":101,""type"":""Effect Monster"",""name"":""Original"",
                 ""banlist_info"":{""ban_ocg"":""Limited"",""ban_tcg"":""Semi-Limited"",""Test"":""Forbidden""}},
                {""id"":102,""type"":""Effect Monster"",""name"":""Alternate"",""alias"":101},
                {""id"":103,""type"":""Effect Monster"",""name"":""Original""}
            ]}}}}", UtilityEX.SerializerSettings);
        master.Cards.RegisterAllID(new List<string>());
        var catalog = master.Cards.Catalog;
        var original = catalog.AllCards.Single(c => c.id == 101);
        var alternate = catalog.AllCards.Single(c => c.id == 102);
        var sameName = catalog.AllCards.Single(c => c.id == 103);
        var deck = new DuelDecks.Draft { Banlist = "Test" };
        Assert.IsFalse(deck.Add(alternate));
        Assert.IsFalse(deck.AddSide(sameName));
        deck.Banlist = "ocg";
        Assert.IsTrue(deck.AddSide(alternate));
        Assert.AreEqual(1, deck.TotalCopies(sameName));
        Assert.IsFalse(deck.Add(original));
        deck.Banlist = "TCG";
        Assert.IsTrue(deck.Add(original));
        Assert.AreEqual(2, deck.TotalCopies(alternate));
        Assert.IsFalse(deck.AddSide(alternate));
        Assert.DoesNotThrow(() => catalog.FromJson(deck.Json()));
        deck.Banlist = "OCG";
        Assert.IsTrue(catalog.Preview(deck.Json()).ExceedsCopyLimit());
        Assert.Throws<Newtonsoft.Json.JsonSerializationException>(() => catalog.FromJson(deck.Json()));
        deck.Banlist = DuelDecks.DefaultBanlist;
        Assert.IsTrue(deck.Add(alternate));
        Assert.IsFalse(deck.Add(original));
    }

    internal static void CheckAceCopies(DeckCatalog catalog)
    {
        var card = catalog.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe == null);
        int id = card.id;
        var draft = new DuelDecks.Draft();
        for (int i = 0; i < 3; i++)
        {
            Assert.IsTrue(draft.Add(card));
            draft.SetArt(id, i, false, "ocg:" + (i + 1));
            Assert.IsTrue(draft.ToggleSignature(id, 2 - i, i, false));
        }
        Assert.AreEqual(3, draft.SignatureCount);
        Assert.AreEqual("ocg:3", draft.SignatureArt(0));
        draft.SetArt(id, 1, false, "portrait");
        Assert.AreEqual("portrait", draft.SignatureArt(1));
        Assert.AreEqual("ocg:1", draft.SignatureArt(2));
        string original = draft.Json();
        Assert.IsTrue(draft.Move(card, true, 1));
        draft = catalog.Preview(draft.Json());
        Assert.IsTrue(draft.MatchesSignature(1, id, 0, true));
        Assert.AreEqual("portrait", draft.SignatureArt(1));
        Assert.IsTrue(draft.MatchesSignature(0, id, 1, false));
        Assert.IsTrue(draft.Move(card, false, 0, 1));
        Assert.AreEqual(original, draft.Json());
        Assert.IsTrue(draft.Remove(id, 1));
        CollectionAssert.AreEqual(new[] { id, 0, id }, draft.Signatures);
        Assert.AreEqual("ocg:3", draft.SignatureArt(0));
        Assert.IsTrue(draft.ToggleSignature(id, 1, 1, false));
        CollectionAssert.AreEqual(new[] { 0, id, id }, draft.Signatures);
        draft.ClearSignatureSlot(1);
        Assert.IsTrue(draft.Move(card, true, 0));
        Assert.IsTrue(draft.MatchesSignature(2, id, 0, true));
        Assert.IsTrue(draft.RemoveSide(id, 0));
        Assert.IsEmpty(draft.Signatures);
        var legacy = JObject.Parse(original);
        legacy.Remove("signatureCopies");
        legacy["signatures"] = new JArray(0, id);
        Assert.IsTrue(catalog.Preview(legacy.ToString()).MatchesSignature(1, id, 0, false));
    }

    // Each copy keeps its own art through removal, moves, undo and a save round trip.
    static void CheckCopyArt(DeckCatalog catalog)
    {
        var card = catalog.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe == null);
        var draft = new DuelDecks.Draft();
        for (int i = 0; i < 3; i++) Assert.IsTrue(draft.Add(card));
        draft.SetArt(card.id, 0, false, "ocg:1");
        draft.SetArt(card.id, 2, false, "portrait");
        draft.SetArt(card.id, 3, false, "era:0");
        Assert.IsNull(draft.Art(card.id, 3, false), "No art for a copy that does not exist");
        Assert.IsNull(draft.Art(card.id, 1, false));

        var json = draft.Json();
        var copies = (JArray)JObject.Parse(json)["art"]["main"][card.id.ToString()];
        CollectionAssert.AreEqual(new[] { "ocg:1", "", "portrait" }, copies.Values<string>());
        var reloaded = catalog.Preview(json);
        Assert.AreEqual(json, reloaded.Json());
        Assert.AreEqual(json, new DuelDecks.Draft(catalog.FromJson(json), json).Json());

        Assert.IsTrue(reloaded.Remove(card.id, 0));
        Assert.AreEqual(null, reloaded.Art(card.id, 0, false));
        Assert.AreEqual("portrait", reloaded.Art(card.id, 1, false));
        Assert.IsTrue(reloaded.Move(card, true, 1));
        Assert.AreEqual("portrait", reloaded.Art(card.id, 0, true), "A moved copy keeps its art");
        Assert.IsNull(reloaded.Art(card.id, 0, false));
        Assert.IsTrue(reloaded.RemoveSide(card.id));
        Assert.IsNull(JObject.Parse(reloaded.Json())["art"]);
        Assert.IsTrue(reloaded.AddSide(card));
        Assert.IsNull(reloaded.Art(card.id, 0, true), "A new copy uses the default art");
        reloaded.SetArt(card.id, 0, true, "era:1");
        Assert.AreEqual("era:1", reloaded.Art(card.id, 0, true));

        // Art is cosmetic: an unreadable entry falls back to the default instead of rejecting the deck.
        var broken = JObject.Parse(json);
        broken["art"]["main"][card.id.ToString()] = new JArray(5, "ocg:1");
        broken["art"]["side"] = "x";
        var lenient = catalog.Preview(broken.ToString());
        Assert.IsNull(lenient.Art(card.id, 0, false));
        Assert.AreEqual("ocg:1", lenient.Art(card.id, 1, false));
    }

    internal static void CheckAlternatePrintResolution(DeckCatalog catalog)
    {
        var baseCard = catalog.AllCards.FirstOrDefault(c =>
            DuelDecks.Deckable(c) && c.recipe == null && c.alternateArt != null && c.alternateArt.Length > 0);
        Assert.IsNotNull(baseCard, "Expected at least one deckable main-deck card with alternateArt.");
        int baseId = baseCard.id;
        int altId = baseCard.alternateArt[0];
        int altId2 = baseCard.alternateArt.Length > 1 ? baseCard.alternateArt[1] : altId;

        Assert.AreEqual(baseId, catalog.ResolveBaseId(altId));
        Assert.IsTrue(catalog.TryResolveAlternateArt(altId, out int resolved));
        Assert.AreEqual(baseId, resolved);
        Assert.AreEqual(baseId, catalog.ResolveBaseId(baseId));
        Assert.IsFalse(catalog.TryResolveAlternateArt(baseId, out _));
        Assert.AreEqual(99999998, catalog.ResolveBaseId(99999998));

        // JSON deck referencing an alt print resolves to base ID and saves in canonical art format.
        string altOnlyJson = $@"{{""main"":[{{""id"":{altId},""copies"":3}}],""extra"":[]}}";
        var playable = catalog.FromJson(altOnlyJson);
        Assert.AreEqual(3, playable.GetDefinition(baseId).copies);
        Assert.AreSame(playable.GetDefinition(baseId), playable.GetDefinition(altId));
        var draft = catalog.Preview(altOnlyJson);
        Assert.AreEqual(3, draft.Count(baseId));
        for (int i = 0; i < 3; i++) Assert.AreEqual("ocg:" + altId, draft.Art(baseId, i, false));

        string saved = draft.Json();
        var savedObj = JObject.Parse(saved);
        Assert.AreEqual(baseId, (int)savedObj["main"][0]["id"]);
        Assert.AreEqual(3, (int)savedObj["main"][0]["copies"]);
        CollectionAssert.AreEqual(new[] { "ocg:" + altId, "ocg:" + altId, "ocg:" + altId },
            ((JArray)savedObj["art"]["main"][baseId.ToString()]).Values<string>());
        Assert.AreEqual(saved, catalog.Preview(saved).Json());
        Assert.AreEqual(saved, new DuelDecks.Draft(playable, altOnlyJson).Json());

        // Switching individual copies to era / portrait art persists cleanly through save & reload.
        draft.SetArt(baseId, 1, false, "era:0");
        draft.SetArt(baseId, 2, false, "portrait");
        string editedSaved = draft.Json();
        var editedReload = catalog.Preview(editedSaved);
        Assert.AreEqual("ocg:" + altId, editedReload.Art(baseId, 0, false));
        Assert.AreEqual("era:0", editedReload.Art(baseId, 1, false));
        Assert.AreEqual("portrait", editedReload.Art(baseId, 2, false));

        // Mixing base + alt print folds copies, records per-copy art, and allows explicit art override.
        string mixedJson = $@"{{
            ""main"":[{{""id"":{baseId},""copies"":1}},{{""id"":{altId},""copies"":2}}],
            ""extra"":[],
            ""side"":[{{""id"":{altId},""copies"":1}}],
            ""signatures"":[{altId}],
            ""probability"":{{""handSize"":5,""categories"":[{{""name"":""Handtrap"",""min"":1,""ids"":[{altId}]}}]}}
        }}";
        var mixed = catalog.Preview(mixedJson);
        Assert.AreEqual(3, mixed.Count(baseId));
        Assert.AreEqual(1, mixed.SideCount(baseId));
        Assert.IsNull(mixed.Art(baseId, 0, false));
        Assert.AreEqual("ocg:" + altId, mixed.Art(baseId, 1, false));
        Assert.AreEqual("ocg:" + altId, mixed.Art(baseId, 2, false));
        Assert.AreEqual("ocg:" + altId, mixed.Art(baseId, 0, true));
        CollectionAssert.AreEqual(new[] { baseId }, mixed.Signatures);
        CollectionAssert.AreEqual(new[] { baseId }, mixed.Categories[0].CardIds);

        var overridden = JObject.Parse(mixedJson);
        overridden["art"] = new JObject
        {
            ["main"] = new JObject { [altId.ToString()] = new JArray("era:0", "", "portrait") }
        };
        var withExplicit = catalog.Preview(overridden.ToString());
        Assert.AreEqual("era:0", withExplicit.Art(baseId, 0, false));
        Assert.IsNull(withExplicit.Art(baseId, 1, false));
        Assert.AreEqual("portrait", withExplicit.Art(baseId, 2, false));

        // YDK with base + alt prints folds copies and preserves per-copy art.
        string ydk = $"#main\n{baseId}\n{altId}\n{altId2}\n#extra\n";
        var ydkDraft = catalog.PreviewYdk(ydk);
        Assert.AreEqual(3, ydkDraft.Count(baseId));
        Assert.IsNull(ydkDraft.Art(baseId, 0, false));
        Assert.AreEqual("ocg:" + altId, ydkDraft.Art(baseId, 1, false));
        Assert.AreEqual("ocg:" + altId2, ydkDraft.Art(baseId, 2, false));
        Assert.AreEqual(3, catalog.FromYdk(ydk).GetDefinition(baseId).copies);

        // Duplicate identical raw alt print ID and genuinely unknown IDs are still rejected.
        Assert.Throws<Newtonsoft.Json.JsonSerializationException>(() =>
            catalog.Preview($@"{{""main"":[{{""id"":{altId},""copies"":1}},{{""id"":{altId},""copies"":1}}],""extra"":[]}}"));
        Assert.Throws<Newtonsoft.Json.JsonSerializationException>(() =>
            catalog.Preview(@"{""main"":[{""id"":99999998,""copies"":1}],""extra"":[]}"));
    }

    static void CheckDraftLimits(DeckCatalog catalog, CardsDB.CardInfo sample)
    {
        var draft = new DuelDecks.Draft();
        var token = catalog.AllCards.First(c => c.type == "Token");
        Assert.IsFalse(draft.Add(token));
        Assert.IsFalse(draft.AddSide(token));
        var commands = new DuelDecks.Draft();
        foreach (int id in Enumerable.Range(79840, 9))
        {
            var command = catalog.AllCards.Single(c => c.id == id);
            Assert.IsTrue(commands.Add(command), command.name);
            Assert.IsTrue(commands.Add(command), command.name);
            Assert.IsTrue(commands.AddSide(command), command.name);
            Assert.IsFalse(commands.Add(command), command.name);
            Assert.IsFalse(commands.AddSide(command), command.name);
        }
        var restored = catalog.Preview(commands.Json());
        foreach (int id in Enumerable.Range(79840, 9))
        {
            Assert.AreEqual(2, restored.Count(id));
            Assert.AreEqual(1, restored.SideCount(id));
        }
        foreach (int id in new[] { 179851, 199631, 179813 })
        {
            var generated = catalog.AllCards.Single(c => c.id == id);
            Assert.IsFalse(commands.Add(generated));
            Assert.IsFalse(commands.AddSide(generated));
        }
        Assert.AreEqual(DuelDecks.DeckIssue.Main, draft.Issue);
        for (int i = 0; i < 3; i++) Assert.IsTrue(draft.Add(sample));

        var names = new HashSet<string> { sample.name };
        var identities = new HashSet<int> { sample.alias > 0 ? sample.alias : sample.id };
        var unique = catalog.AllCards.Where(c => DuelDecks.Deckable(c) && c.tags?.Contains("E.R.A") != true && names.Add(c.name) &&
            identities.Add(c.alias > 0 ? c.alias : c.id)).ToArray();
        var main = unique.Where(c => c.recipe == null).Take(74).ToArray();
        var extra = unique.Where(c => c.recipe != null).Take(16).ToArray();
        foreach (var card in main.Take(57).Concat(extra.Take(15))) Assert.IsTrue(draft.Add(card));
        Assert.AreEqual(60, draft.Main);
        Assert.AreEqual(15, draft.Extra);
        Assert.IsTrue(draft.Legal);
        Assert.AreEqual(draft.Json(), new DuelDecks.Draft(catalog.FromJson(draft.Json())).Json());
        Assert.IsTrue(draft.Add(main[57]));
        Assert.AreEqual(DuelDecks.DeckIssue.Main, catalog.Preview(draft.Json()).Issue);
        Assert.IsTrue(draft.Remove(main[57].id));
        Assert.IsTrue(draft.Add(extra[15]));
        Assert.AreEqual(DuelDecks.DeckIssue.Extra, catalog.Preview(draft.Json()).Issue);
        Assert.IsTrue(draft.Remove(extra[15].id));

        foreach (var rule in new[] { DuelDecks.Ruleset.MasterRule, DuelDecks.Ruleset.NoRules })
        {
            draft.Ruleset = rule;
            var before = draft.Json();
            foreach (var card in new[] { sample, new CardsDB.CardInfo { id = 1234, name = sample.name },
                         new CardsDB.CardInfo { id = 2345, alias = sample.alias > 0 ? sample.alias : sample.id, name = "alternate" } })
            {
                Assert.IsFalse(draft.CanAdd(card));
                Assert.IsFalse(draft.Add(card));
                Assert.IsFalse(draft.AddSide(card));
                Assert.IsFalse(draft.RemoveSide(card.id));
            }
            Assert.AreEqual(before, draft.Json());
            Assert.IsTrue(draft.Move(sample, true));
            Assert.IsFalse(draft.Add(sample));
            Assert.IsFalse(draft.AddSide(sample));
            Assert.IsTrue(draft.Move(sample, false));
            Assert.AreEqual(before, draft.Json());
            Assert.IsTrue(draft.AddSide(extra[0]));
            Assert.IsTrue(draft.Add(extra[0]));
            Assert.IsFalse(draft.AddSide(extra[0]));
            Assert.IsFalse(draft.Add(extra[0]));
            Assert.IsTrue(draft.RemoveSide(extra[0].id));
            Assert.IsTrue(draft.Remove(extra[0].id));
            Assert.AreEqual(before, draft.Json());
        }
        draft.Ruleset = DuelDecks.Ruleset.MasterRule;
        Assert.IsFalse(draft.Move(sample, false));
        Assert.IsTrue(draft.Move(sample, true));
        Assert.IsTrue(draft.Move(extra[0], true));
        Assert.AreEqual(2, draft.Count(sample.id));
        Assert.AreEqual(1, draft.SideCount(sample.id));
        Assert.AreEqual(0, draft.Count(extra[0].id));
        Assert.IsTrue(draft.ToggleSignature(extra[0].id));
        Assert.IsTrue(draft.IsSignature(extra[0].id));
        Assert.IsTrue(draft.Legal);
        var json = draft.Json();
        var active = catalog.FromJson(json);
        Assert.AreEqual(2, active.GetDefinition(sample.id).copies);
        Assert.AreEqual(0, active.GetDefinition(extra[0].id).copies);
        Assert.AreEqual(json, new DuelDecks.Draft(active, json).Json());
        draft = catalog.Preview(json);
        Assert.AreEqual(json, draft.Json());
        Assert.IsTrue(draft.IsSignature(extra[0].id), "Side-only signature survives JSON round-trip");
        var side = draft.GetSideBreakdown();
        Assert.AreEqual(1, side.Main);
        Assert.AreEqual(1, side.Monsters);
        Assert.AreEqual(1, side.Extra);
        Assert.AreEqual(1, side.Fusion + side.Synchro + side.Xyz + side.Link + side.OtherExtra);
        Assert.IsTrue(draft.Move(sample, false));
        Assert.IsTrue(draft.Move(extra[0], false));
        Assert.IsTrue(draft.IsSignature(extra[0].id), "Moving Side to Active preserves signature");
        Assert.IsTrue(draft.Move(extra[0], true));
        Assert.IsTrue(draft.IsSignature(extra[0].id), "Moving Active to Side preserves signature");
        Assert.IsTrue(draft.RemoveSide(extra[0].id));
        Assert.IsFalse(draft.IsSignature(extra[0].id), "Removing last Side copy clears signature");
        Assert.IsTrue(draft.Add(extra[0]));
        Assert.AreEqual(default(DuelDecks.Breakdown), draft.GetSideBreakdown());
        Assert.AreEqual(60, draft.Main);
        Assert.AreEqual(15, draft.Extra);
        Assert.IsNull(JObject.Parse(draft.Json())["side"]);
        foreach (var card in main.Skip(57).Take(15)) Assert.IsTrue(draft.AddSide(card));
        Assert.AreEqual(15, draft.Side);
        Assert.IsTrue(draft.Legal);
        Assert.IsTrue(draft.AddSide(main[72]));
        Assert.AreEqual(DuelDecks.DeckIssue.Side, catalog.Preview(draft.Json()).Issue);
        draft.Ruleset = DuelDecks.Ruleset.NoRules;
        Assert.IsFalse(draft.Add(sample));
        Assert.IsTrue(draft.Add(main[73]));
        Assert.IsTrue(draft.Add(extra[15]));
        Assert.IsTrue(catalog.Preview(draft.Json()).Legal);
        draft.Ruleset = DuelDecks.Ruleset.MasterRule;
        var analysis = typeof(DeckCatalog).GetMethod("FromDraftJson",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Assert.IsNotNull(analysis);
        var legacy = JObject.Parse(draft.Json());
        legacy["main"].Single(c => (int)c["id"] == sample.id)["copies"] = 4;
        var opening = (CardsDB)analysis.Invoke(catalog, new object[] { legacy.ToString() });
        Assert.AreEqual(4, opening.GetDefinition(sample.id).copies);
        Assert.AreEqual(0, opening.GetDefinition(main[72].id).copies);
        Assert.AreEqual(0, sample.copies, "Deck edits must never mutate shared definitions.");
        var empty = new DuelDecks.Draft { Ruleset = DuelDecks.Ruleset.NoRules };
        Assert.IsTrue(empty.AddSide(sample));
        Assert.AreEqual(DuelDecks.DeckIssue.Empty, catalog.Preview(empty.Json()).Issue);
    }

    static void CheckPickerErrors(DeckCatalog catalog, string playable)
    {
        // An unreadable default must not claim the key needed by the first readable deck.
        string PathFor(string folder, string file) => Path.Combine(DuelCatalog.PresetRoot, folder, file);
        var invalid = PathFor("Default", "Replay.json");
        var denied = PathFor("Custom", "Denied.json");
        var brokenYdk = PathFor("Default", "Unknown.ydk");
        var paths = new[] { PathFor("Z", "Replay.json"), denied, brokenYdk, PathFor("A", "Replay.json"), invalid };
        string Read(string path)
        {
            if (path == invalid) return "{";
            if (path == denied) throw new UnauthorizedAccessException("Access denied");
            if (path == brokenYdk) return "#main\ninvalid";
            return playable;
        }
        var readEntries = typeof(DuelDecks).GetMethod("ReadEntries",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.IsNotNull(readEntries);
        List<DuelDecks.Entry> Load(bool picker, string first = null, string second = null) =>
            (List<DuelDecks.Entry>)readEntries.Invoke(null,
                new object[] { catalog, paths, (Func<string, string>)Read, first, second, picker, null });
        var rows = Load(true);
        CollectionAssert.AreEqual(new[] { "Unreadable/Default/Replay.json", "Unreadable/Default/Unknown.ydk",
            "Default/Replay", "Unreadable/Custom/Denied.json", "Preset/Z/Replay.json" }, rows.Select(row => row.key));
        var errors = rows.Where(row => row.loadError != null).ToArray();
        CollectionAssert.AreEqual(new[] { "Replay.json", "Unknown.ydk", "Denied.json" }, errors.Select(row => row.name));
        Assert.IsTrue(errors.All(row => !row.legal && row.json == null && row.loadError.Length > 0));
        Assert.AreEqual("Denied.json", errors.Single(row => row.custom).name);
        var keys = new[] { "Default/Replay", "Preset/Z/Replay.json" };
        CollectionAssert.AreEqual(keys, rows.Where(row => row.legal).Select(row => row.key));
        CollectionAssert.AreEqual(keys, Load(false).Select(row => row.key));
        var selected = Load(false, keys[0], keys[1]);
        CollectionAssert.AreEqual(keys, selected.Select(row => row.key));
        foreach (var row in selected)
            Assert.AreEqual(row.main + row.extra, catalog.FromJson(row.json).data.Sum(card => card.copies));
    }

    // The aggregate editor suite is read-only. Never mutate player presets here.
    public static void Run()
    {
        var catalog = DuelCatalog.Current;
        CheckCardSearch(catalog);
        CheckProbability(catalog);
        CheckAceCopies(catalog);
        CheckCopyArt(catalog);
        CheckAlternatePrintResolution(catalog);
        EndboardChecks.Run(catalog);
        var library = DuelDecks.List();
        CheckPickerErrors(catalog, library.Single(entry => entry.key == "Default/EraGoblin").json);
        foreach (var entry in library)
        {
            if (!entry.custom && entry.ruleset == DuelDecks.Ruleset.NoRules)
                EraCatalogChecks.CheckPresetSize(entry.main, entry.extra, entry.key);
            var counts = entry.sideDetails;
            Assert.AreEqual(entry.side, counts.Main + counts.Extra, entry.key);
            Assert.AreEqual(counts.Main, counts.Monsters + counts.Spells + counts.Traps, entry.key);
            Assert.AreEqual(counts.Extra, counts.Fusion + counts.Synchro + counts.Hyperdimension +
                counts.Xyz + counts.Link + counts.OtherExtra, entry.key);
        }
        var bundled = DeckCatalog.PresetFiles(DuelCatalog.PresetRoot).ToArray();
        CollectionAssert.IsSubsetOf(new[] { "EraGoblin.json", "SkyStriker.json", "EvilTwin.json" },
            bundled.Select(path => Path.GetFileName(path)).ToArray());
        Assert.AreEqual(library.Count, library.Select(entry => entry.key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.IsNull(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "../EraGoblin.json"));
        foreach (string key in new[] { "Default/EraGoblin", "Default/EraDogmarra", "Default/EraMachines" })
        {
            var entry = library.Single(e => e.key == key);
            Assert.IsFalse(entry.custom);
            Assert.AreEqual(DuelDecks.Ruleset.NoRules, entry.ruleset, key);
            Assert.IsTrue(entry.legal, key);
            var preset = JObject.Parse(File.ReadAllText(DeckCatalog.FindPreset(
                DuelCatalog.PresetRoot, Path.GetFileName(key) + ".json")));
            int main = preset["main"].Sum(slot => (int)slot["copies"]);
            Assert.AreEqual(main, entry.main, key);
            Assert.AreEqual(preset["extra"].Sum(slot => (int)slot["copies"]), entry.extra, key);
            var db = catalog.FromJson(entry.json);
            var deck = new DuelDecks.Draft(db, entry.json);
            Assert.AreEqual(entry.json, deck.Json());
            // Trim only the draft to exercise the NoRules minimum regardless of preset size.
            Assert.GreaterOrEqual(main, 30, key);
            for (int size = main; size >= 30; size--)
            {
                Assert.IsTrue(deck.Legal, key);
                Assert.IsTrue(deck.Remove(db.data.First(c => c.recipe == null && deck.Count(c.id) > 0).id));
                Assert.AreEqual(size - 1, deck.Main, key);
            }
            Assert.IsFalse(deck.Legal);
            Assert.AreEqual(DuelDecks.DeckIssue.EraMain, deck.Issue, key);
            Assert.AreEqual(main, entry.main, key);
            Assert.Throws<InvalidOperationException>(() => DuelDecks.Delete(entry));
            Assert.Throws<InvalidOperationException>(() => DuelDecks.Rename(entry, "Renamed"));
        }
        var partial = library.Single(e => e.key == "Default/Dracotail");
        Assert.IsFalse(partial.legal);
        var skyStriker = library.Single(e => e.key == "Default/SkyStriker");
        Assert.AreEqual(skyStriker.json, new DuelDecks.Draft(catalog.FromJson(skyStriker.json), skyStriker.json).Json());
        // The size and copy-limit fixtures must also be valid under Master Rule.
        var sample = catalog.AllCards.Single(c => c.id == 62962630);
        CheckDraftLimits(catalog, sample);
        CheckCardBanlists();
        var albaz = catalog.AllCards.Single(c => c.id == 68468459);
        var variant = catalog.AllCards.First(c => c.alias == albaz.id);
        var mixed = new DuelDecks.Draft();
        Assert.IsTrue(mixed.Add(albaz) && mixed.AddSide(variant) && mixed.Add(variant));
        Assert.AreEqual(3, mixed.TotalCopies(albaz));
        Assert.IsFalse(mixed.CanAdd(variant));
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
        for (int i = 0; i < 3; i++) Assert.IsTrue(meta.Add(sample));
        Assert.IsFalse(meta.Add(sample));
        Assert.AreEqual(DuelDecks.DeckIssue.EraMain, meta.Issue);
        var filler = DistinctMain(catalog, sample).Skip(1).Take(40).ToArray();
        foreach (var card in filler.Take(26)) Assert.IsTrue(meta.Add(card));
        Assert.AreEqual(29, meta.Main);
        Assert.AreEqual(DuelDecks.DeckIssue.EraMain, catalog.Preview(meta.Json()).Issue);
        Assert.IsTrue(meta.Add(filler[26]));
        Assert.AreEqual(30, meta.Main);
        Assert.IsTrue(catalog.Preview(meta.Json()).Legal);
        foreach (var card in filler.Skip(27).Take(10)) Assert.IsTrue(meta.Add(card));
        Assert.IsTrue(meta.Legal);
        Assert.IsTrue(meta.ToggleSignature(sample.id));
        Assert.IsTrue(meta.IsSignature(sample.id));
        Assert.IsFalse(meta.ToggleSignature(99999999));
        var otherCards = filler.Skip(37).ToArray();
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
        Assert.AreEqual(3, reloaded.Count(sample.id));
        var oldDeck = JObject.Parse(metaJson);
        oldDeck["main"].Single(c => (int)c["id"] == sample.id)["copies"] = 4;
        var editable = catalog.Preview(oldDeck.ToString());
        Assert.AreEqual(4, editable.Count(sample.id));
        Assert.AreEqual(DuelDecks.DeckIssue.Copies, editable.Issue);
        editable.Ruleset = DuelDecks.Ruleset.MasterRule;
        Assert.AreEqual(DuelDecks.DeckIssue.Copies, editable.Issue);
        Assert.IsTrue(editable.Remove(sample.id));
        Assert.IsTrue(editable.Legal);
        editable.Ruleset = DuelDecks.Ruleset.NoRules;
        Assert.AreEqual(metaJson, editable.Json());
        reloaded.Ruleset = DuelDecks.Ruleset.MasterRule;
        Assert.IsTrue(reloaded.Legal);
        var eraCard = catalog.AllCards.Single(c => c.id == 39650);
        Assert.IsTrue(reloaded.Add(eraCard));
        Assert.AreEqual(DuelDecks.DeckIssue.EraCards, reloaded.Issue);
        Assert.IsTrue(reloaded.Remove(eraCard.id));
        Assert.IsTrue(reloaded.Legal);
        Assert.IsTrue(reloaded.Remove(otherCards[0].id));
        Assert.IsFalse(reloaded.IsSignature(otherCards[0].id), "Removing last copy clears signature");
        int right = otherCards[1].id;
        CollectionAssert.AreEqual(new[] { sample.id, 0, right }, reloaded.Signatures);
        Assert.AreEqual(2, reloaded.SignatureCount);
        Assert.IsFalse(reloaded.IsSignature(0));
        Assert.IsFalse(reloaded.ToggleSignature(0, 1));
        Assert.IsFalse(reloaded.ToggleSignature(otherCards[0].id, 0));
        Assert.IsFalse(reloaded.ToggleSignature(sample.id, -1));
        Assert.IsFalse(reloaded.ToggleSignature(sample.id, 3));
        CollectionAssert.AreEqual(new[] { sample.id, 0, right }, reloaded.Signatures);
        Assert.IsTrue(reloaded.ToggleSignature(sample.id, 0));
        reloaded.Ruleset = DuelDecks.Ruleset.NoRules;
        string rightOnly = reloaded.Json();
        CollectionAssert.AreEqual(new[] { 0, 0, right }, JObject.Parse(rightOnly)["signatures"].Values<int>());
        var positioned = new DuelDecks.Draft(catalog.FromJson(rightOnly), rightOnly);
        CollectionAssert.AreEqual(new[] { 0, 0, right }, positioned.Signatures);
        Assert.AreEqual(1, positioned.SignatureCount);
        Assert.IsTrue(positioned.ToggleSignature(otherCards[2].id));
        CollectionAssert.AreEqual(new[] { otherCards[2].id, 0, right }, positioned.Signatures);
        Assert.IsTrue(positioned.ToggleSignature(right, 1));
        CollectionAssert.AreEqual(new[] { otherCards[2].id, right }, positioned.Signatures);
        Assert.IsTrue(positioned.ToggleSignature(sample.id, 1));
        Assert.IsFalse(positioned.IsSignature(right));
        Assert.IsTrue(positioned.ToggleSignature(sample.id, 0));
        CollectionAssert.AreEqual(new[] { sample.id }, positioned.Signatures);
        Assert.IsTrue(positioned.Remove(sample.id));
        Assert.IsTrue(positioned.IsSignature(sample.id), "Remaining copies retain the signature");
        Assert.IsTrue(positioned.ToggleSignature(sample.id));
        Assert.AreEqual(0, positioned.SignatureCount);
        Assert.IsNull(JObject.Parse(positioned.Json())["signatures"]);
        var bd = reloaded.GetBreakdown();
        Assert.AreEqual(reloaded.Main, bd.Monsters + bd.Spells + bd.Traps);
        Assert.AreEqual(reloaded.Extra, bd.Fusion + bd.Synchro + bd.Xyz + bd.Link + bd.OtherExtra);

        var labels = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "..", "Data",
            "Dictionary_UI", "dictionary_DuelBuilder.json")))["Dictionary"]["Entries"];
        CollectionAssert.AreEquivalent(((JObject)labels["en-us"]).Properties().Select(p => p.Name),
            ((JObject)labels["zh-cn"]).Properties().Select(p => p.Name));
        foreach (string language in new[] { "en-us", "zh-cn" })
        {
            Assert.AreEqual("ERAOCG", (string)labels[language]["deck_builder_ruleset_NoRules"]);
            StringAssert.Contains("30", (string)labels[language]["deck_builder_issue_EraMain"]);
            void CheckSymbol(string key, string symbol, string color)
            {
                var text = (string)labels[language]["deck_builder_gender_" + key];
                StringAssert.Contains(color, text);
                Assert.AreEqual(symbol, System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", ""));
            }
            CheckSymbol("Female", "♀", "#FFCCFF");
            CheckSymbol("Male", "♂", "#66BFFF");
            CheckSymbol("Futanari", "♀♂", "#C070C0");
        }
    }
}
