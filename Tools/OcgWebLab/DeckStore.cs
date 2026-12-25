using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MistEra.Duels.Ocg;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OcgWebLab
{
    public sealed class DeckCardCount
    {
        public uint Id;
        public int Copies;
    }

    public sealed class DeckRecord
    {
        public string Key = "";         // e.g. "OCG/EvilTwin", "ERAOCG/EraGoblin", "Custom/MyDeck"
        public string Category = "";    // "OCG", "ERAOCG", "Tournament", "Custom"
        public string Name = "";
        public string FilePath = "";
        public bool IsCustom;
        public string Ruleset = "MasterRule"; // "MasterRule" or "NoRules"
        public List<uint> Signatures = new List<uint>();
        public List<DeckCardCount> Main = new List<DeckCardCount>();
        public List<DeckCardCount> Extra = new List<DeckCardCount>();
        public List<DeckCardCount> Side = new List<DeckCardCount>();
        public List<OcgGoal> Goals = new List<OcgGoal>();
        public List<OcgGoal> SharedGoals = new List<OcgGoal>();     // from Presets/Endboards, never saved with the deck

        // What the bot plays with.
        public List<OcgGoal> BotGoals()
        {
            var all = new List<OcgGoal>(Goals);
            all.AddRange(SharedGoals);
            return all;
        }

        public int MainTotal => Main.Sum(c => c.Copies);
        public int ExtraTotal => Extra.Sum(c => c.Copies);
        public int SideTotal => Side.Sum(c => c.Copies);

        public uint[] ExpandMain() => Expand(Main);
        public uint[] ExpandExtra() => Expand(Extra);

        static uint[] Expand(List<DeckCardCount> list)
        {
            var result = new List<uint>();
            foreach (var entry in list)
                for (int i = 0; i < entry.Copies; i++) result.Add(entry.Id);
            return result.ToArray();
        }
    }

    public sealed class DeckStore
    {
        public string ProjectRoot { get; }
        public string CustomDir { get; }

        readonly Dictionary<string, DeckRecord> decks = new Dictionary<string, DeckRecord>(StringComparer.OrdinalIgnoreCase);

        public DeckStore(string projectRoot)
        {
            ProjectRoot = Path.GetFullPath(projectRoot);
            CustomDir = Path.Combine(ProjectRoot, "Presets", "Decks", "Custom");
            Reload();
        }

        public IReadOnlyCollection<DeckRecord> All => decks.Values;

        public DeckRecord Get(string key) =>
            !string.IsNullOrEmpty(key) && decks.TryGetValue(key, out var d) ? d : null;

        public void Reload()
        {
            decks.Clear();
            ScanRoot(Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Presets", "Decks"), "OCG", false);
            ScanRoot(Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "Presets", "Decks"), "ERAOCG", false);
            ScanRoot(Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Presets", "TournamentDecks"), "Tournament", false);
            ScanRoot(CustomDir, "Custom", true);
            // Shared endboards, like the game's bot gets them.
            var shared = OcgEndboards.Load(new[] { Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Presets", "Endboards"),
                Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "Presets", "Endboards") },
                (file, ex) => Console.Error.WriteLine($"[Endboards] Skipped {file}: {ex.Message}"));
            foreach (var deck in decks.Values) OcgEndboards.AddFor(shared, deck.ExpandMain(), deck.ExpandExtra(), deck.SharedGoals);
            Console.WriteLine($"[Decks] Loaded {decks.Count} decks.");
        }

        void ScanRoot(string root, string defaultCategory, bool isCustom)
        {
            if (!Directory.Exists(root)) return;
            foreach (string file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories))
            {
                try
                {
                    var rec = ReadDeckJson(file, root, defaultCategory, isCustom);
                    if (rec != null) decks[rec.Key] = rec;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[Decks] Skipped {file}: {ex.Message}");
                }
            }
            foreach (string file in Directory.EnumerateFiles(root, "*.ydk", SearchOption.AllDirectories))
            {
                try
                {
                    var rec = ReadYdk(file, root, defaultCategory, isCustom);
                    if (rec != null && !decks.ContainsKey(rec.Key)) decks[rec.Key] = rec;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[Decks] Skipped {file}: {ex.Message}");
                }
            }
        }

        static DeckRecord ReadDeckJson(string file, string root, string defaultCategory, bool isCustom)
        {
            var obj = JObject.Parse(File.ReadAllText(file));
            string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            string stem = rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? rel.Substring(0, rel.Length - 5) : rel;
            string key = isCustom ? "Custom/" + Path.GetFileNameWithoutExtension(file) : defaultCategory + "/" + stem;

            var rec = new DeckRecord
            {
                Key = key,
                Category = defaultCategory,
                Name = (string)obj["name"] ?? Path.GetFileNameWithoutExtension(file),
                FilePath = file,
                IsCustom = isCustom,
                Ruleset = (string)obj["ruleset"] ?? (defaultCategory == "ERAOCG" ? "NoRules" : "MasterRule"),
                Main = ParseCardList(obj["main"] as JArray),
                Extra = ParseCardList(obj["extra"] as JArray),
                Side = ParseCardList(obj["side"] as JArray),
                Goals = OcgGoal.ParseGoals(obj["goals"])
            };
            if (obj["signatures"] is JArray sigs)
                foreach (var s in sigs)
                    if (s.Type == JTokenType.Integer) rec.Signatures.Add((uint)(long)s);
            return rec;
        }

        static List<DeckCardCount> ParseCardList(JArray arr)
        {
            var list = new List<DeckCardCount>();
            if (arr == null) return list;
            foreach (var item in arr)
            {
                if (item is JObject o && o["id"] != null)
                {
                    uint id = (uint)(long)o["id"];
                    int copies = o["copies"]?.Type == JTokenType.Integer ? (int)o["copies"] : 1;
                    if (id > 0 && copies > 0) list.Add(new DeckCardCount { Id = id, Copies = copies });
                }
                else if (item.Type == JTokenType.Integer)
                {
                    uint id = (uint)(long)item;
                    if (id == 0) continue;
                    var existing = list.FirstOrDefault(x => x.Id == id);
                    if (existing != null) existing.Copies++;
                    else list.Add(new DeckCardCount { Id = id, Copies = 1 });
                }
            }
            return list;
        }

        static DeckRecord ReadYdk(string file, string root, string defaultCategory, bool isCustom)
        {
            string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            string stem = rel.EndsWith(".ydk", StringComparison.OrdinalIgnoreCase) ? rel.Substring(0, rel.Length - 4) : rel;
            string key = isCustom ? "Custom/" + Path.GetFileNameWithoutExtension(file) : defaultCategory + "/" + stem;
            var rec = ParseYdkText(File.ReadAllText(file), Path.GetFileNameWithoutExtension(file));
            rec.Key = key;
            rec.Category = defaultCategory;
            rec.FilePath = file;
            rec.IsCustom = isCustom;
            return rec;
        }

        public static DeckRecord ParseYdkText(string text, string name = "Imported")
        {
            var rec = new DeckRecord { Name = name, IsCustom = true, Category = "Custom" };
            List<DeckCardCount> current = rec.Main;
            foreach (string raw in (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.StartsWith("#main", StringComparison.OrdinalIgnoreCase)) { current = rec.Main; continue; }
                if (line.StartsWith("#extra", StringComparison.OrdinalIgnoreCase)) { current = rec.Extra; continue; }
                if (line.StartsWith("!side", StringComparison.OrdinalIgnoreCase)) { current = rec.Side; continue; }
                if (line.StartsWith("#") || line.StartsWith("!")) continue;
                if (uint.TryParse(line, out uint id) && id > 0)
                {
                    var existing = current.FirstOrDefault(x => x.Id == id);
                    if (existing != null) existing.Copies++;
                    else current.Add(new DeckCardCount { Id = id, Copies = 1 });
                }
            }
            return rec;
        }

        public static string ExportYdk(DeckRecord deck)
        {
            var sb = new StringBuilder();
            sb.AppendLine("#created by MistEra OcgWebLab");
            sb.AppendLine("#main");
            foreach (var c in deck.ExpandMain()) sb.AppendLine(c.ToString());
            sb.AppendLine("#extra");
            foreach (var c in deck.ExpandExtra()) sb.AppendLine(c.ToString());
            sb.AppendLine("!side");
            foreach (var entry in deck.Side)
                for (int i = 0; i < entry.Copies; i++) sb.AppendLine(entry.Id.ToString());
            return sb.ToString();
        }

        public DeckRecord Save(DeckRecord input, bool overwritePreset)
        {
            string path;
            string key;
            bool isCustom;
            string category;

            if (overwritePreset && !string.IsNullOrEmpty(input.Key) && decks.TryGetValue(input.Key, out var existing) &&
                !string.IsNullOrEmpty(existing.FilePath) && existing.FilePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                path = existing.FilePath;
                key = existing.Key;
                isCustom = existing.IsCustom;
                category = existing.Category;
            }
            else
            {
                Directory.CreateDirectory(CustomDir);
                string safeName = SanitizeFileName(string.IsNullOrWhiteSpace(input.Name) ? "CustomDeck" : input.Name);
                path = Path.Combine(CustomDir, safeName + ".json");
                key = "Custom/" + safeName;
                isCustom = true;
                category = "Custom";
            }

            // Preserve any extra fields on existing preset JSON
            JObject obj = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : new JObject();
            obj["name"] = string.IsNullOrWhiteSpace(input.Name) ? Path.GetFileNameWithoutExtension(path) : input.Name;
            if (!string.IsNullOrEmpty(input.Ruleset)) obj["ruleset"] = input.Ruleset;
            if (input.Signatures != null && input.Signatures.Count > 0)
                obj["signatures"] = new JArray(input.Signatures.Select(s => (long)s));
            obj["goals"] = OcgGoal.WriteGoals(input.Goals);
            obj["main"] = WriteCardList(input.Main);
            obj["extra"] = WriteCardList(input.Extra);
            if (input.Side != null && input.Side.Count > 0) obj["side"] = WriteCardList(input.Side);
            else obj.Remove("side");

            File.WriteAllText(path, obj.ToString(Formatting.Indented), Encoding.UTF8);

            var saved = ReadDeckJson(path, isCustom ? CustomDir : Path.GetDirectoryName(path), category, isCustom);
            saved.Key = key;
            saved.Category = category;
            saved.IsCustom = isCustom;
            decks[key] = saved;
            return saved;
        }

        static JArray WriteCardList(List<DeckCardCount> list)
        {
            var arr = new JArray();
            if (list == null) return arr;
            foreach (var c in list.OrderBy(x => x.Id))
            {
                if (c.Id == 0 || c.Copies <= 0) continue;
                arr.Add(new JObject { ["id"] = (long)c.Id, ["copies"] = c.Copies });
            }
            return arr;
        }

        static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            foreach (char ch in name.Trim())
                sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);
            string s = sb.ToString().Trim('.', ' ');
            return string.IsNullOrEmpty(s) ? "CustomDeck" : s;
        }
    }
}
