using System;
using System.IO;
using System.Linq;
using MistEra.Duels;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class CardConflictChecks
{
    public static void Run(Action<CardsDB.CardInfo> checkDeleteUI = null)
    {
        var catalog = DuelCatalog.Current;
        var monsters = catalog.AllCards.Where(c => c.type == "Effect Monster" &&
            c.recipe == null && c.id != DeckCatalog.PlayerCardId).Take(2).ToArray();
        int first = monsters[0].id, other = monsters[1].id;
        string root = Path.Combine(Path.GetTempPath(), "MistEraCards-" + Guid.NewGuid().ToString("N"));
        string decks = Path.Combine(root, "Presets", "Decks");
        string custom = Path.Combine(decks, "Custom");
        string bundled = Path.Combine(decks, "Default");
        string cards = Path.Combine(root, "Presets", "Cards", "Custom");
        Directory.CreateDirectory(custom);
        Directory.CreateDirectory(bundled);
        try
        {
            var uuid = Guid.NewGuid();
            string a = Write(custom, "A", Entry(first, uuid, "LIGHT"));
            string b = Write(custom, "B", Entry(first, uuid, "light"), "side");
            string independent = Write(custom, "Separate", Entry(other, uuid, "DARK"));
            string invalid = Write(custom, "Unknown", Entry(int.MaxValue, Guid.NewGuid(), "LIGHT"));
            var race = Entry(first, Guid.NewGuid(), "LIGHT");
            race["overrides"]["race"] = "UnknownTestRace";
            string unknownRace = Write(custom, "Race", race);
            string player = Write(custom, "Player", Entry(DeckCatalog.PlayerCardId, Guid.NewGuid(), "LIGHT"));
            Scan();
            Assert.IsEmpty(CardConflicts.Groups);
            Assert.IsFalse(CardConflicts.IsBlocked(independent));
            Assert.IsTrue(CardConflicts.IsInvalid(invalid));
            Assert.IsTrue(CardConflicts.IsInvalid(unknownRace));
            Assert.IsTrue(CardConflicts.IsInvalid(player));
            Assert.AreEqual(2, Directory.GetFiles(cards, "*.json").Length);
            Scan();
            Assert.AreEqual(2, Directory.GetFiles(cards, "*.json").Length, "Idempotent import");

            string c = Write(custom, "C", Entry(first, uuid, "DARK"));
            string d = Write(custom, "D", Entry(first, uuid, "DARK"));
            string e = Write(bundled, "E", Entry(first, uuid, "WIND"));
            string original = File.ReadAllText(e);
            Scan();
            var conflict = CardConflicts.Groups.Single();
            Assert.AreEqual(3, conflict.Variants.Count);
            Assert.AreEqual(first, conflict.BaseCardId);
            Assert.AreEqual(uuid, conflict.Uuid);
            Assert.IsTrue(new[] { a, b, c, d, e }.All(CardConflicts.IsBlocked));
            Assert.IsFalse(CardConflicts.IsBlocked(independent));
            int choice = Winner(a);
            string saved = File.ReadAllText(c);
            File.AppendAllText(c, " ");
            Assert.Throws<IOException>(() => CardConflicts.Resolve(0, choice, true));
            Assert.AreEqual(saved + " ", File.ReadAllText(c));
            Assert.AreEqual(uuid, Key(d));
            Scan();
            CardConflicts.Resolve(0, Winner(a), true);
            Assert.IsEmpty(CardConflicts.Groups);
            Assert.IsFalse(CardConflicts.IsBlocked(a));
            Assert.AreEqual(uuid, Key(a));
            Assert.AreEqual(uuid, Key(b, "side"));
            Assert.AreEqual(Key(c), Key(d));
            Assert.AreNotEqual(uuid, Key(c));
            Assert.AreNotEqual(uuid, Key(e));
            Assert.AreNotEqual(Key(e), Key(c));
            Assert.AreEqual(original, File.ReadAllText(e), "Bundled source must stay untouched");
            Assert.AreEqual(4, Directory.GetFiles(cards, "*.json").Length);

            // Once the bundled source changes, its old local choice no longer applies.
            File.AppendAllText(e, " ");
            Scan();
            Assert.AreEqual(1, CardConflicts.Groups.Count);
            CardConflicts.Resolve(0, Winner(e), false);
            Assert.IsEmpty(CardConflicts.Groups);
            Assert.AreEqual("WIND", (string)Read(a)["overrides"]["attribute"]);
            Assert.AreEqual("WIND", (string)Read(b, "side")["overrides"]["attribute"]);
            Assert.AreEqual("DARK", (string)Read(independent)["overrides"]["attribute"]);
            Scan();
            Assert.IsEmpty(CardConflicts.Groups);
            Assert.AreEqual(4, Directory.GetFiles(cards, "*.json").Length);

            // Distinct variants can appear in the very same deck. Do not
            // accidentally collapse them by base ID before conflict detection.
            var duplicate = Guid.NewGuid();
            string both = Write(custom, "Both", Entry(first, duplicate, "WATER"));
            var deck = JObject.Parse(File.ReadAllText(both));
            ((JArray)deck["main"]).Add(Entry(first, duplicate, "EARTH"));
            var variants = catalog.FromJson(deck.ToString()).data.Where(c => c.copies > 0).ToArray();
            int water = variants.Single(c => c.attribute == CardAttribute.WATER).id;
            int earth = variants.Single(c => c.attribute == CardAttribute.EARTH).id;
            deck["signatures"] = new JArray(earth, water);
            deck["signatureCopies"] = new JArray(1, 1);
            deck["probability"] = new JObject
            {
                ["categories"] = new JArray(new JObject { ["name"] = "Earth", ["ids"] = new JArray(earth) })
            };
            deck["art"] = new JObject
            {
                ["main"] = new JObject
                {
                    [water.ToString()] = new JArray("first"), [earth.ToString()] = new JArray("second")
                }
            };
            File.WriteAllText(both, deck.ToString());
            Scan();
            Assert.IsTrue(CardConflicts.IsBlocked(both));
            Assert.AreEqual(2, CardConflicts.Groups.Single().Variants.Count);
            CardConflicts.Resolve(0, 0, false);
            Assert.IsFalse(CardConflicts.IsBlocked(both));
            var merged = catalog.Preview(File.ReadAllText(both));
            Assert.AreEqual(2, merged.Main);
            CollectionAssert.AreEqual(new[] { water, water }, merged.Signatures);
            Assert.AreEqual("second", merged.SignatureArt(0));
            Assert.AreEqual("first", merged.SignatureArt(1));
            Assert.AreEqual(water, merged.Categories.Single().CardIds.Single());
            Assert.AreEqual("first", merged.Art(water, 0, false));
            Assert.AreEqual("second", merged.Art(water, 1, false));

            // A copy is independent of the editor's mutable values. Two creations
            // from the same base receive distinct identities.
            int priorCount = Directory.GetFiles(cards, "*.json").Length;
            Assert.Throws<Newtonsoft.Json.JsonSerializationException>(() =>
                CardConflicts.CreateCopy(first, new CardOverrides { def = -1 }));
            Assert.AreEqual(priorCount, Directory.GetFiles(cards, "*.json").Length);
            var edits = new CardOverrides { atk = 9999, def = 0, level = 12, tuner = false };
            var copy = CardConflicts.CreateCopy(first, edits);
            Assert.IsTrue(catalog.AllCards.Any(card => card.id == copy.id));
            Assert.AreEqual((9999, 0, 12), (copy.atk, copy.def, copy.level));
            edits.atk = 100;
            var another = CardConflicts.CreateCopy(first, edits);
            Assert.AreNotEqual(copy.id, another.id);
            Assert.AreEqual(100, another.atk);
            Assert.AreEqual(9999, copy.atk);
            var savedCards = Directory.GetFiles(cards, "*.json").Select(path => JObject.Parse(File.ReadAllText(path)))
                .Where(row => row["overrides"]["atk"] != null).ToArray();
            Assert.AreEqual(2, savedCards.Length);
            Assert.IsTrue(savedCards.All(row => (int)row["baseCardId"] == first));
            Assert.AreNotEqual((string)savedCards[0]["uuid"], (string)savedCards[1]["uuid"]);
            var stored = savedCards.Single(row => (int)row["overrides"]["atk"] == 9999);
            var stats = (JObject)stored["overrides"];
            Assert.AreEqual(4, stats.Count);
            Assert.AreEqual(0, (int)stats["def"]);
            Assert.IsFalse((bool)stats["tuner"]);

            // Every field independently distinguishes a conflict even without a race or attribute edit.
            var statsId = Guid.Parse((string)stored["uuid"]);
            string StatsDeck(string name, string field = null, JToken value = null)
            {
                var row = Entry(first, statsId, "LIGHT");
                row["overrides"] = stats.DeepClone();
                if (field != null) row["overrides"][field] = value;
                return Write(custom, name, row);
            }
            string unchanged = StatsDeck("Stats");
            var exported = JObject.Parse(catalog.Preview(File.ReadAllText(unchanged)).Json());
            Assert.IsTrue(JToken.DeepEquals(stats, exported["main"][0]["overrides"]));
            // A previously unseen identity should be imported from the deck alone.
            var importedId = Guid.NewGuid();
            exported["main"][0]["uuid"] = importedId.ToString("D");
            string imported = Write(custom, "ImportedStats", (JObject)exported["main"][0]);
            Scan();
            Assert.IsFalse(CardConflicts.IsBlocked(imported));
            var installed = Directory.GetFiles(cards, "*.json").Select(path => JObject.Parse(File.ReadAllText(path)))
                .Single(row => (string)row["uuid"] == importedId.ToString("D"));
            Assert.IsTrue(JToken.DeepEquals(stats, installed["overrides"]));
            string attack = StatsDeck("Attack", "atk", 0);
            string defense = StatsDeck("Defense", "def", 1);
            string level = StatsDeck("Level", "level", 1);
            string tuner = StatsDeck("Tuner", "tuner", true);
            string invalidLevel = StatsDeck("BadLevel", "level", 13);
            Scan();
            Assert.IsTrue(CardConflicts.IsInvalid(invalidLevel));
            Assert.AreEqual(5, CardConflicts.Groups.Single().Variants.Count);
            Assert.IsTrue(new[] { unchanged, attack, defense, level, tuner }.All(CardConflicts.IsBlocked));
            CardConflicts.Resolve(0, Winner(tuner), false);
            Assert.IsEmpty(CardConflicts.Groups);
            Assert.IsTrue((bool)Read(unchanged)["overrides"]["tuner"]);
            Assert.AreEqual(9999, (int)Read(attack)["overrides"]["atk"]);
            Assert.AreEqual(0, (int)Read(defense)["overrides"]["def"]);
            Assert.AreEqual(12, (int)Read(level)["overrides"]["level"]);

            // Editing an existing variant updates every reference, keeping its UUID
            // and remapping runtime IDs in both saved and unsaved metadata.
            var second = savedCards.Single(row => (int)row["overrides"]["atk"] == 100);
            var secondId = Guid.Parse((string)second["uuid"]);
            var slot = Entry(first, secondId, "LIGHT");
            slot["overrides"] = second["overrides"].DeepClone();
            string active = Write(custom, "Editing", slot);
            string side = Write(custom, "Side", slot, "side");
            string stock = Write(bundled, "Bundled", slot);
            string stockRaw = File.ReadAllText(stock);
            var activeDeck = JObject.Parse(File.ReadAllText(active));
            activeDeck["signatures"] = new JArray(another.id);
            activeDeck["art"] = new JObject { ["main"] = new JObject { [another.id.ToString()] = new JArray("skin") } };
            activeDeck["probability"] = new JObject
            {
                ["categories"] = new JArray(new JObject { ["name"] = "Stats", ["ids"] = new JArray(another.id) })
            };
            activeDeck["goals"] = new JArray(new JObject
            {
                ["name"] = "Goal", ["requirements"] = new JArray(new JObject { ["zone"] = "Monster", ["cardId"] = another.id })
            });
            File.WriteAllText(active, activeDeck.ToString());
            string goalOnly = Write(custom, "Goal", new JObject { ["id"] = first, ["copies"] = 1 });
            var goalJson = JObject.Parse(File.ReadAllText(goalOnly));
            goalJson["goals"] = activeDeck["goals"].DeepClone();
            File.WriteAllText(goalOnly, goalJson.ToString());
            Scan();
            activeDeck["main"][0]["copies"] = 2;
            var draft = catalog.Preview(activeDeck.ToString());
            draft.Name = "Unsaved";
            var update = new CardOverrides { atk = 2345, level = 4, tuner = true };
            string priorSide = File.ReadAllText(side);
            foreach (int badAttack in new[] { 200, -1 })
            {
                var changed = JObject.Parse(priorSide);
                changed["side"][0]["overrides"]["atk"] = badAttack;
                File.WriteAllText(side, changed.ToString());
                Assert.Throws<IOException>(() => CardConflicts.UpdateCopy(another.id, update, draft, out _));
                Assert.AreEqual(100, (int)Read(active)["overrides"]["atk"]);
            }
            File.WriteAllText(side, priorSide);
            var result = CardConflicts.UpdateCopy(another.id, update, draft, out var pending);
            Assert.AreNotEqual(another.id, result.id);
            Assert.AreEqual("Unsaved", pending.Name);
            Assert.AreEqual(2, pending.Count(result.id));
            Assert.AreEqual(0, pending.Count(another.id));
            var committed = catalog.Preview(File.ReadAllText(active));
            Assert.AreEqual(1, committed.Count(result.id));
            foreach (var item in new[] { pending, committed })
            {
                Assert.AreEqual("skin", item.Art(result.id, 0, false));
                Assert.AreEqual(result.id, item.Signatures.Single());
                Assert.AreEqual(result.id, item.Categories.Single().CardIds.Single());
                Assert.AreEqual(result.id, item.Goals.Single().Requirements.Single().CardId);
            }
            Assert.AreEqual(result.id, catalog.Preview(File.ReadAllText(goalOnly)).Goals.Single().Requirements.Single().CardId);
            Assert.AreEqual(secondId, Key(active));
            Assert.AreEqual(secondId, Key(side, "side"));
            Assert.AreEqual(secondId, Key(stock));
            Assert.AreEqual(2345, (int)Read(side, "side")["overrides"]["atk"]);
            Assert.AreEqual(2345, (int)Read(stock)["overrides"]["atk"]);
            Assert.AreEqual(stockRaw, File.ReadAllText(stock));
            Assert.IsEmpty(CardConflicts.Groups);
            Assert.Throws<IOException>(() => CardConflicts.UpdateCopy(another.id, edits, draft, out _));
            var reset = CardConflicts.UpdateCopy(result.id, new CardOverrides(), pending, out var reverted);
            Assert.AreEqual(secondId, Key(active));
            Assert.AreEqual(monsters[0].atk, reset.atk);
            Assert.AreEqual(2, reverted.Count(reset.id));
            Assert.IsEmpty(CardConflicts.Groups);

            // Merge with printed copies in either order and keep per-copy art attached.
            var editing = JObject.Parse(File.ReadAllText(active));
            editing["name"] = "Same name";
            editing["main"][0]["copies"] = 2;
            ((JArray)editing["main"]).Add(new JObject { ["id"] = first, ["copies"] = 1 });
            editing["art"]["main"][first.ToString()] = new JArray("base");
            ((JArray)editing["signatures"]).Add(first);
            ((JArray)editing["probability"]["categories"][0]["ids"]).Add(first);
            File.WriteAllText(active, editing.ToString());
            var inSide = JObject.Parse(File.ReadAllText(side));
            inSide["name"] = "Same name";
            inSide["side"][0]["copies"] = 2;
            ((JArray)inSide["side"]).Insert(0, new JObject { ["id"] = first, ["copies"] = 1 });
            inSide["signatures"] = new JArray(first, reset.id, reset.id);
            inSide["signatureCopies"] = new JArray(-1, -2, -1);
            inSide["art"] = new JObject
            {
                ["side"] = new JObject { [first.ToString()] = new JArray("base"), [reset.id.ToString()] = new JArray("skin") }
            };
            File.WriteAllText(side, inSide.ToString());
            Scan();
            var usage = CardConflicts.GetUsage(reset.id);
            Assert.AreEqual(5, usage.Copies);
            Assert.AreEqual(4, usage.Decks.Count);
            Assert.AreEqual(2, usage.Decks.Single(d => d.name.Contains("Editing.json")).copies);
            Assert.AreEqual(2, usage.Decks.Single(d => d.name.Contains("Side.json")).copies);
            Assert.AreEqual(0, usage.Decks.Single(d => d.name == "Goal").copies);
            Assert.AreEqual(1, usage.Decks.Single(d => d.name == "Bundled").copies);
            int total = Directory.GetFiles(cards, "*.json").Length;
            string oldGoal = File.ReadAllText(goalOnly);
            File.AppendAllText(goalOnly, " ");
            Assert.Throws<IOException>(() => CardConflicts.DeleteCopy(usage, reverted, out _));
            Assert.AreEqual(secondId, Key(active));
            Assert.AreEqual(total, Directory.GetFiles(cards, "*.json").Length);
            File.WriteAllText(goalOnly, oldGoal);
            Scan();
            // An identical rescan must not invalidate the existing confirmation.
            checkDeleteUI?.Invoke(reset);
            var printed = CardConflicts.DeleteCopy(usage, reverted, out var restored);
            Assert.AreEqual(first, printed.id);
            Assert.AreEqual(2, restored.Count(first));
            Assert.AreEqual(0, restored.Count(reset.id));
            Assert.AreEqual("Unsaved", restored.Name);
            Assert.AreEqual(first, restored.Signatures.Single());
            Assert.AreEqual(first, restored.Categories.Single().CardIds.Single());
            Assert.AreEqual(first, restored.Goals.Single().Requirements.Single().CardId);
            Assert.AreEqual("skin", restored.Art(first, 0, false));
            var combined = catalog.Preview(File.ReadAllText(active));
            Assert.AreEqual(3, combined.Count(first));
            Assert.AreEqual("skin", combined.Art(first, 0, false));
            Assert.IsNull(combined.Art(first, 1, false));
            Assert.AreEqual("base", combined.Art(first, 2, false));
            Assert.AreEqual(first, combined.Signatures.Single());
            Assert.AreEqual(first, combined.Categories.Single().CardIds.Single());
            var combinedSide = catalog.Preview(File.ReadAllText(side));
            Assert.AreEqual(3, combinedSide.SideCount(first));
            Assert.AreEqual("base", combinedSide.Art(first, 0, true));
            Assert.AreEqual("skin", combinedSide.Art(first, 1, true));
            CollectionAssert.AreEqual(new[] { first, first, first }, combinedSide.Signatures);
            Assert.AreEqual("base", combinedSide.SignatureArt(0));
            Assert.IsTrue(combinedSide.MatchesSignature(1, first, 2, true));
            Assert.AreEqual("skin", combinedSide.SignatureArt(2));
            Assert.AreEqual(first, catalog.Preview(File.ReadAllText(goalOnly)).Goals.Single().Requirements.Single().CardId);
            Assert.AreEqual(stockRaw, File.ReadAllText(stock));
            Assert.IsNull(Read(stock)["uuid"]);
            Assert.IsNull(Read(active)["overrides"]);
            Scan();
            Assert.IsNull(CardConflicts.GetUsage(reset.id));
            Assert.IsFalse(catalog.AllCards.Any(card => card.id == reset.id));
            Assert.AreEqual(total - 1, Directory.GetFiles(cards, "*.json").Length);
            Assert.Throws<IOException>(() => CardConflicts.DeleteCopy(usage, restored, out _));
            Assert.IsEmpty(CardConflicts.Groups);
        }
        finally
        {
            Directory.Delete(root, true);
            Scan();
        }

        void Scan() => CardConflicts.ScanRoot(decks, catalog);
        int Winner(string path) => CardConflicts.Groups.Single().Variants.Select((v, i) =>
            (v, i)).Single(p => p.v.Sources.Contains(path)).i;
        Guid Key(string path, string section = "main") => Guid.Parse((string)Read(path, section)["uuid"]);
        JObject Read(string path, string section = "main") =>
            (JObject)JObject.Parse(CardConflicts.EffectiveSource(path, File.ReadAllText(path)))[section][0];
        JObject Entry(int id, Guid key, string attribute) => new JObject
        {
            ["id"] = id, ["uuid"] = key.ToString("D"), ["copies"] = 1,
            ["overrides"] = new JObject { ["attribute"] = attribute }
        };
        string Write(string directory, string name, JObject entry, string section = "main")
        {
            string path = Path.Combine(directory, name + ".json");
            var json = new JObject { ["main"] = new JArray(), ["extra"] = new JArray() };
            json[section] = new JArray(entry);
            File.WriteAllText(path, json.ToString());
            return path;
        }
    }
}
