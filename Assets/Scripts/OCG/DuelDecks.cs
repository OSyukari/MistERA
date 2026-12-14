using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    // The catalog owns card definitions. Deck files store card IDs, counts and optional metadata.
    // An active match retains its own immutable JSON, independent of this library.
    public static class DuelDecks
    {
        public enum Ruleset { MasterRule, NoRules }
        public const string DefaultBanlist = "None";
        public const int MaxSignatures = 3;

        // Hook for future campaign setting / world-time default banlist assignment.
        public static string CampaignDefaultBanlist() => DefaultBanlist;

        public readonly struct Breakdown
        {
            public int Main { get; }
            public int Extra { get; }
            public int Monsters { get; }
            public int NormalMonsters { get; }
            public int EffectMonsters { get; }
            public int RitualMonsters { get; }
            public int PendulumMonsters { get; }
            public int Spells { get; }
            public int Traps { get; }
            public int Fusion { get; }
            public int Synchro { get; }
            public int Xyz { get; }
            public int Link { get; }
            public int OtherExtra { get; }

            internal Breakdown(int main, int extra, int monsters, int normalMonsters, int effectMonsters,
                int ritualMonsters, int pendulumMonsters, int spells, int traps,
                int fusion, int synchro, int xyz, int link, int otherExtra)
            {
                Main = main;
                Extra = extra;
                Monsters = monsters;
                NormalMonsters = normalMonsters;
                EffectMonsters = effectMonsters;
                RitualMonsters = ritualMonsters;
                PendulumMonsters = pendulumMonsters;
                Spells = spells;
                Traps = traps;
                Fusion = fusion;
                Synchro = synchro;
                Xyz = xyz;
                Link = link;
                OtherExtra = otherExtra;
            }
        }

        public sealed class Entry
        {
            public string key { get; }
            public string fileName { get; }
            public string name { get; }
            public string customName { get; }
            public string description { get; }
            public Ruleset ruleset { get; }
            public string banlist { get; }
            public IReadOnlyList<int> signatures { get; }
            public Breakdown details { get; }
            public bool custom { get; }
            public string json { get; }
            public bool legal { get; }
            public int main { get; }
            public int extra { get; }
            internal readonly string source;

            internal Entry(string stem, bool isCustom, string text, Draft deck, string relative = null)
            {
                custom = isCustom;
                fileName = stem;
                key = relative == null ? (custom ? "Custom/" : "Default/") + stem : "Preset/" + relative;
                customName = deck.Name ?? "";
                string labelKey = "phone_duel_" + stem;
                name = !string.IsNullOrWhiteSpace(customName) ? customName
                    : !custom && LocalizeDictionary.HasKey(labelKey)
                    ? LocalizeDictionary.QueryThenParse(labelKey) : stem;
                if (relative != null) name = relative;
                description = deck.Description ?? "";
                ruleset = deck.Ruleset;
                banlist = NormalizeBanlist(deck.Banlist);
                signatures = deck.Signatures.ToArray();
                details = deck.GetBreakdown();
                source = text;
                json = deck.Json();
                main = deck.Main;
                extra = deck.Extra;
                legal = deck.Legal;
            }
        }

        public static bool Deckable(Card card) =>
            card.type != "Token" && (card.id < 79840 || card.id > 79848);

        public static string NormalizeBanlist(string value) =>
            string.IsNullOrWhiteSpace(value) ? DefaultBanlist : value.Trim();

        public sealed class Draft
        {
            readonly Dictionary<int, (Card card, int count)> slots = new Dictionary<int, (Card, int)>();
            readonly List<int> signatures = new List<int>(MaxSignatures);
            public string Name { get; set; } = "";
            public string Description { get; set; } = "";
            public Ruleset Ruleset { get; set; } = Ruleset.MasterRule;
            public string Banlist { get; set; } = CampaignDefaultBanlist();
            public IReadOnlyList<int> Signatures => signatures;
            public int Main { get; private set; }
            public int Extra { get; private set; }
            public bool Legal => Ruleset == Ruleset.NoRules
                ? Main >= 1
                : Main >= 40 && Main <= 60 && Extra <= 15 && WithinCopyLimit();
            public int Count(int id) => slots.TryGetValue(id, out var slot) ? slot.count : 0;
            public bool IsSignature(int id) => signatures.Contains(id);

            public Draft() { }

            public Draft(CardsDB db) : this(db, null) { }

            static string OptionalString(JObject obj, string key)
            {
                var token = obj[key];
                if (token == null || token.Type == JTokenType.Null) return null;
                if (token.Type != JTokenType.String)
                    throw new JsonSerializationException("Expected string " + key);
                return (string)token;
            }

            public Draft(CardsDB db, string metadataJson)
            {
                JObject meta = null;
                if (!string.IsNullOrWhiteSpace(metadataJson))
                {
                    meta = JObject.Parse(metadataJson);
                    string rulesetStr = OptionalString(meta, "ruleset");
                    if (Enum.TryParse(rulesetStr, true, out Ruleset parsed)) Ruleset = parsed;
                    Name = (OptionalString(meta, "name") ?? "").Trim();
                    Description = (OptionalString(meta, "description") ?? "").Trim();
                    Banlist = NormalizeBanlist(OptionalString(meta, "banlist"));
                }
                foreach (var card in db.data)
                {
                    if (card.copies <= 0) continue;
                    if (!Deckable(card)) throw new JsonSerializationException("Invalid deck entry " + card.id);
                    slots[card.id] = (card, Count(card.id) + card.copies);
                    if (card.recipe == null) Main += card.copies;
                    else Extra += card.copies;
                }
                if (meta?["signatures"] is JArray sigs)
                {
                    foreach (var token in sigs)
                    {
                        if (signatures.Count >= MaxSignatures) break;
                        if (token.Type == JTokenType.Integer && int.TryParse(token.ToString(), out int id) &&
                            Count(id) > 0 && !signatures.Contains(id))
                            signatures.Add(id);
                    }
                }
            }

            public bool HasOverThreeCopies()
            {
                foreach (var item in slots.Values)
                    if (item.count > 3) return true;
                return false;
            }

            bool WithinCopyLimit()
            {
                foreach (var item in slots.Values)
                {
                    var card = item.card;
                    int count = 0;
                    int identity = card.alias > 0 ? card.alias : card.id;
                    foreach (var otherItem in slots.Values)
                    {
                        var other = otherItem.card;
                        if (other.name == card.name || (other.alias > 0 ? other.alias : other.id) == identity)
                            count += otherItem.count;
                    }
                    if (count > 3) return false;
                }
                return true;
            }

            public bool CanAdd(Card card)
            {
                if (!Deckable(card)) return false;
                if (Ruleset == Ruleset.NoRules) return true;
                if (card.recipe == null ? Main >= 60 : Extra >= 15) return false;
                int count = 0;
                int identity = card.alias > 0 ? card.alias : card.id;
                foreach (var item in slots.Values)
                {
                    var other = item.card;
                    if (other.name == card.name || (other.alias > 0 ? other.alias : other.id) == identity)
                        count += item.count;
                }
                return count < 3;
            }

            public bool Add(Card card)
            {
                if (!CanAdd(card)) return false;
                slots[card.id] = (card, Count(card.id) + 1);
                if (card.recipe == null) Main++;
                else Extra++;
                return true;
            }

            public bool Remove(int id)
            {
                if (!slots.TryGetValue(id, out var slot)) return false;
                if (slot.count == 1)
                {
                    slots.Remove(id);
                    signatures.Remove(id);
                }
                else slots[id] = (slot.card, slot.count - 1);
                if (slot.card.recipe == null) Main--;
                else Extra--;
                return true;
            }

            public bool ToggleSignature(int id)
            {
                if (signatures.Remove(id)) return true;
                if (signatures.Count >= MaxSignatures || Count(id) <= 0) return false;
                signatures.Add(id);
                return true;
            }

            public Breakdown GetBreakdown()
            {
                int monsters = 0, normalM = 0, effectM = 0, ritualM = 0, pendulumM = 0;
                int spells = 0, traps = 0;
                int fusion = 0, synchro = 0, xyz = 0, link = 0, otherExtra = 0;
                foreach (var item in slots.Values)
                {
                    var card = item.card;
                    int c = item.count;
                    if (card.recipe == null)
                    {
                        if (card.type == "Spell Card") spells += c;
                        else if (card.type == "Trap Card") traps += c;
                        else
                        {
                            monsters += c;
                            if (card.type == "Normal Monster") normalM += c;
                            else if (card.type == "Ritual Monster") ritualM += c;
                            else if (card.type != null && card.type.IndexOf("Pendulum", StringComparison.OrdinalIgnoreCase) >= 0) pendulumM += c;
                            else effectM += c;
                        }
                    }
                    else
                    {
                        if (card.type == "Fusion Monster") fusion += c;
                        else if (card.type == "Synchro Monster") synchro += c;
                        else if (card.type == "XYZ Monster") xyz += c;
                        else if (card.type == "Link Monster") link += c;
                        else otherExtra += c;
                    }
                }
                return new Breakdown(Main, Extra, monsters, normalM, effectM, ritualM, pendulumM,
                    spells, traps, fusion, synchro, xyz, link, otherExtra);
            }

            public string Json()
            {
                var entries = slots.Values.OrderBy(s => s.card.id).ToArray();
                var root = new JObject();
                string trimmedName = (Name ?? "").Trim();
                string trimmedDesc = (Description ?? "").Trim();
                string normalizedBanlist = NormalizeBanlist(Banlist);
                if (!string.IsNullOrEmpty(trimmedName)) root["name"] = trimmedName;
                if (!string.IsNullOrEmpty(trimmedDesc)) root["description"] = trimmedDesc;
                if (Ruleset != Ruleset.MasterRule) root["ruleset"] = Ruleset.ToString();
                if (!string.Equals(normalizedBanlist, DefaultBanlist, StringComparison.OrdinalIgnoreCase))
                    root["banlist"] = normalizedBanlist;
                if (signatures.Count > 0) root["signatures"] = new JArray(signatures);
                root["main"] = new JArray(entries.Where(s => s.card.recipe == null)
                    .Select(s => new JObject { ["id"] = s.card.id, ["copies"] = s.count }));
                root["extra"] = new JArray(entries.Where(s => s.card.recipe != null)
                    .Select(s => new JObject { ["id"] = s.card.id, ["copies"] = s.count }));
                return root.ToString(Formatting.Indented);
            }
        }

        // Read on demand when entering the deck library. A damaged file must not hide other decks.
        public static List<Entry> List()
        {
            var result = new List<Entry>();
            var catalog = DuelCatalog.Current;
            string root = DuelCatalog.PresetRoot;
            string customDir = Path.GetFullPath(Path.Combine(root, "Custom"));
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = DeckCatalog.PresetFiles(root, true,
                (dir, ex) => Debug.LogWarning($"Cannot read duel folder {dir}: {ex.Message}"));
            foreach (string file in files.OrderBy(path => DeckCatalog.PresetOrder(root, path))
                         .ThenBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                bool ydk = file.EndsWith(".ydk", StringComparison.OrdinalIgnoreCase);
                bool custom = !ydk && string.Equals(Path.GetDirectoryName(file), customDir, StringComparison.OrdinalIgnoreCase);
                string name = Path.GetFileNameWithoutExtension(file);
                if (custom && !ValidName(name)) continue;
                try
                {
                    RejectLink(file);
                    string source = File.ReadAllText(file);
                    var db = ydk ? catalog.FromYdk(source) : catalog.FromJson(source);
                    var deck = new Draft(db, ydk ? null : source);
                    // Existing saves and practice choices refer to Default/<stem>.
                    string relative = keys.Add((custom ? "Custom/" : "Default/") + name)
                        ? null : Path.GetRelativePath(root, file).Replace('\\', '/');
                    result.Add(new Entry(name, custom, source, deck, relative));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
                {
                    Debug.LogWarning($"Cannot read duel deck {file}: {ex.Message}");
                }
            }
            return result;
        }

        public static bool ValidName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.EndsWith(".", StringComparison.Ordinal)
                || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny("<>:\"/\\|?*".ToCharArray()) >= 0
                || name.Any(char.IsControl)) return false;
            string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (stem == "CON" || stem == "AUX" || stem == "PRN" || stem == "NUL") return false;
            return stem.Length != 4 || !(stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) || !char.IsDigit(stem[3]);
        }

        static void RejectLink(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked deck paths are not supported.");
        }

        static void CheckDirectory(string dir)
        {
            var root = DuelCatalog.PresetRoot;
            foreach (string path in new[] { Path.GetDirectoryName(root), root, dir })
                if (Directory.Exists(path)) RejectLink(path);
        }

        static string CustomPath(string name)
        {
            if (!ValidName(name)) throw new ArgumentException(nameof(name));
            string dir = Path.Combine(DuelCatalog.PresetRoot, "Custom");
            CheckDirectory(dir);
            return Path.Combine(dir, name + ".json");
        }

        public static string DeriveFileName(string displayName, IEnumerable<Entry> existingCustom = null)
        {
            var invalid = new HashSet<char>(Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*"));
            var clean = new string((displayName ?? "").Trim().Where(c => !invalid.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimEnd('.');
            if (!ValidName(clean)) clean = "Deck";
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (existingCustom != null)
                foreach (var e in existingCustom)
                    if (e.custom) taken.Add(e.fileName);
            string candidate = clean;
            int suffix = 2;
            while (taken.Contains(candidate)) candidate = clean + " " + suffix++;
            return candidate;
        }

        // An open editor is a snapshot. Do not overwrite an externally changed deck.
        static string Unchanged(Entry original)
        {
            if (original == null || !original.custom) throw new InvalidOperationException("Expected custom deck.");
            string path = CustomPath(original.fileName);
            RejectLink(path);
            if (File.ReadAllText(path) != original.source) throw new IOException("Deck changed on disk.");
            return path;
        }

        public static Entry Save(string fileName, Draft draft, Entry original = null)
        {
            if (original != null && !original.custom) throw new InvalidOperationException("Expected custom deck.");
            string stem = original != null ? original.fileName : fileName;
            if (original != null && !string.Equals(original.fileName, fileName, StringComparison.Ordinal))
                throw new ArgumentException(nameof(fileName));
            string path = CustomPath(stem);
            string text = draft.Json();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text);
                if (original == null) File.Move(temp, path);
                else File.Replace(temp, Unchanged(original), null);
                return new Entry(stem, true, text, draft);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        public static Entry Rename(Entry original, string newFileName)
        {
            string from = Unchanged(original);
            if (newFileName == original.fileName) return original;
            string to = CustomPath(newFileName);
            var next = new Entry(newFileName, true, original.source, new Draft(DuelCatalog.Current.FromJson(original.json), original.json));
            File.Move(from, to);
            return next;
        }

        public static void Delete(Entry original) => File.Delete(Unchanged(original));
    }
}
