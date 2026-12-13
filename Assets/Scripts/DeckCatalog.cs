using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MistEra.Duels
{
    public sealed class DeckCatalog
    {
        private readonly string definitions;
        private readonly Dictionary<int, string> modules;

        private DeckCatalog(string definitions, Dictionary<int, string> modules)
        {
            this.definitions = definitions;
            this.modules = modules;
        }

        public string Module(int id) => modules[id];

        public static DeckCatalog Load(string cardsDirectory)
        {
            var modules = new Dictionary<int, string>();
            var cards = new List<JObject>();
            var files = Directory.GetFiles(cardsDirectory, "*.json").Select(path =>
            {
                var root = Parse(File.ReadAllText(path));
                if (!(root["data"] is JArray data) || root.Properties().Any(p => p.Name != "data" && p.Name != "order"))
                    throw new JsonSerializationException("Invalid card module " + path);
                int order = root["order"] == null ? 0 : Number(root["order"], "order");
                return (name: Path.GetFileNameWithoutExtension(path), order, data);
            });
            foreach (var file in files.OrderBy(f => f.order).ThenBy(f => f.name, StringComparer.Ordinal))
            {
                foreach (var token in file.data)
                {
                    if (!(token is JObject card))
                        throw new JsonSerializationException("Invalid definition in " + file.name);
                    int id = Number(card["id"], "id");
                    if (card.GetValue("copies", StringComparison.OrdinalIgnoreCase) != null)
                        throw new JsonSerializationException("Move copies to the deck list for " + id);
                    if (modules.ContainsKey(id))
                        throw new JsonSerializationException("Duplicate card id " + id);
                    modules.Add(id, file.name);
                    cards.Add(card);
                }
            }
            if (cards.Count == 0) throw new JsonSerializationException("No card definitions.");

            // Stable order keeps shuffle seeds independent of directory and deck-list order.
            // Resolve filters and cross-module references only once all definitions are present.
            var sorted = cards.OrderBy(c => (string)c["type"] == "Token" ? 2 :
                c["recipe"] is JObject ? 1 : 0);
            var definitions = new JObject { ["data"] = new JArray(sorted) }.ToString(Formatting.None);
            CardsDB.LoadJson(definitions);
            return new DeckCatalog(definitions, modules);
        }

        public CardsDB FromJson(string deckJson)
        {
            var root = Parse(deckJson);
            if (!(root["main"] is JArray main) || !(root["extra"] is JArray extra) || root.Count != 2)
                throw new JsonSerializationException("Expected main and extra arrays.");
            var counts = new Dictionary<int, (bool extra, int copies)>();
            Read(main, false);
            Read(extra, true);
            return Build(counts);

            void Read(JArray entries, bool isExtra)
            {
                foreach (var token in entries)
                {
                    if (!(token is JObject entry) || entry.Count != 2)
                        throw new JsonSerializationException("Expected id and copies at " + token.Path);
                    int id = Number(entry["id"], "id");
                    if (counts.ContainsKey(id)) throw new JsonSerializationException("Duplicate deck id " + id);
                    counts.Add(id, (isExtra, Number(entry["copies"], "copies")));
                }
            }
        }

        public CardsDB FromYdk(string ydkText)
        {
            var counts = new Dictionary<int, (bool extra, int copies)>();
            bool main = false, extra = false;
            using var input = new StringReader(ydkText);
            while (input.ReadLine() is string line)
            {
                line = line.TrimStart('\uFEFF').Trim();
                if (line.Length == 0) continue;
                if (line.Equals("!side", StringComparison.OrdinalIgnoreCase)) break;
                if (line.Equals("#main", StringComparison.OrdinalIgnoreCase))
                {
                    if (main) throw new JsonSerializationException("Duplicate #main section.");
                    main = true;
                    continue;
                }
                if (line.Equals("#extra", StringComparison.OrdinalIgnoreCase))
                {
                    if (!main || extra) throw new JsonSerializationException("Unexpected #extra section.");
                    extra = true;
                    continue;
                }
                if (line[0] == '#') continue;
                if (!main || !int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                    throw new JsonSerializationException("Unexpected YDK entry " + line);
                if (counts.TryGetValue(id, out var prior) && prior.extra != extra)
                    throw new JsonSerializationException("Card in both main and extra decks " + id);
                counts[id] = (extra, prior.copies + 1);
            }
            if (!main) throw new JsonSerializationException("Missing #main section.");
            return Build(counts);
        }

        private CardsDB Build(Dictionary<int, (bool extra, int copies)> counts)
        {
            var unknown = counts.Keys.Where(id => !modules.ContainsKey(id)).OrderBy(id => id).ToArray();
            if (unknown.Length != 0)
                throw new JsonSerializationException("Unknown card IDs " + string.Join(", ", unknown));

            // Each deck owns its prepared definitions. No mutable counts or cached
            // target references are shared with other decks loaded from this catalog.
            var db = CardsDB.LoadJson(definitions);
            foreach (var pair in counts)
            {
                var card = db.GetDefinition(pair.Key);
                var entry = pair.Value;
                if (entry.copies < 1 || entry.copies > 3)
                    throw new JsonSerializationException("Expected 1 to 3 copies of " + pair.Key);
                if (card.type == "Token" || entry.extra != (card.recipe != null))
                    throw new JsonSerializationException("Invalid deck zone for " + pair.Key);
                card.copies = entry.copies;
            }
            return db;
        }

        private static int Number(JToken token, string field)
        {
            if (token?.Type != JTokenType.Integer ||
                !int.TryParse(token.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                throw new JsonSerializationException("Expected integer " + field);
            return value;
        }

        private static JObject Parse(string json)
        {
            using var input = new StringReader(json);
            using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 48 };
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new JsonSerializationException("Trailing JSON data.");
            return root;
        }
    }
}
