using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;

namespace OcgWebLab
{
    public sealed class CardMeta
    {
        public uint Id;
        public uint Alias;
        public string NameEn = "";
        public string NameZh = "";
        public string DescEn = "";
        public string DescZh = "";
        public uint Type;
        public string TypeLabel = "";
        public uint Attribute;
        public string AttributeLabel = "";
        public uint Race;
        public string RaceLabel = "";
        public int Level;
        public int Scale;
        public int Atk;
        public int Def;
        public int LinkRating;
        public uint LinkMarkers;
        public bool IsExtra;
        public bool IsEra;
        public bool IsToken;
        public bool Supported;
        public List<string> Tags = new List<string>();
        public string Gender = "";

        public string Name(string lang)
        {
            if (string.Equals(lang, "zh-cn", StringComparison.OrdinalIgnoreCase))
                return !string.IsNullOrEmpty(NameZh) ? NameZh : !string.IsNullOrEmpty(NameEn) ? NameEn : $"#{Id}";
            return !string.IsNullOrEmpty(NameEn) ? NameEn : !string.IsNullOrEmpty(NameZh) ? NameZh : $"#{Id}";
        }

        public string Desc(string lang)
        {
            if (string.Equals(lang, "zh-cn", StringComparison.OrdinalIgnoreCase))
                return !string.IsNullOrEmpty(DescZh) ? DescZh : DescEn;
            return !string.IsNullOrEmpty(DescEn) ? DescEn : DescZh;
        }
    }

    public sealed class CardCatalogService
    {
        public string ProjectRoot { get; }
        public string MdproHome { get; }
        public IReadOnlyDictionary<uint, CardMeta> Cards => cards;

        readonly Dictionary<uint, CardMeta> cards = new Dictionary<uint, CardMeta>();
        readonly Dictionary<string, Dictionary<uint, string>> systemStrings = new Dictionary<string, Dictionary<uint, string>>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Dictionary<uint, string[]>> cardStrings = new Dictionary<string, Dictionary<uint, string[]>>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> artDirs = new List<string>();

        public CardCatalogService(string projectRoot)
        {
            ProjectRoot = Path.GetFullPath(projectRoot);
            MdproHome = Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3";
            Initialize();
        }

        void Initialize()
        {
            string dataDir = Path.Combine(ProjectRoot, "Data");
            var scriptDirs = new List<string>();
            AddIfExists(scriptDirs, Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "OcgScriptsEra"));
            AddIfExists(scriptDirs, Path.Combine(dataDir, "OcgScriptsEra"));
            AddIfExists(scriptDirs, Path.Combine(ProjectRoot, "Mods", "OcgScripts", "OcgScripts"));
            AddIfExists(scriptDirs, Path.Combine(dataDir, "OcgCore", "script"));
            AddIfExists(scriptDirs, Path.Combine(dataDir, "OcgScripts"));

            OcgLibrary.InitializeDefault(dataDir, scriptDirs.Count > 0 ? scriptDirs.ToArray() : null);

            // Load catalog JSONs from Mods/OcgScripts/Cards and Mods/OcgScriptsEra/Cards
            var catalogCards = new List<OcgCatalogCard>();
            var jsonCardRoots = new[]
            {
                Path.Combine(ProjectRoot, "Mods", "OcgScripts", "Cards"),
                Path.Combine(ProjectRoot, "Mods", "OcgScriptsEra", "Cards"),
            };

            foreach (string root in jsonCardRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories))
                {
                    if (file.EndsWith("_loc.json", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        foreach (var cc in OcgEraCards.ReadCatalogJson(file))
                            catalogCards.Add(cc);
                        LoadCatalogNamesAndTags(file, root.Contains("OcgScriptsEra", StringComparison.OrdinalIgnoreCase));
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"[Catalog] Skipped {file}: {ex.Message}");
                    }
                }
            }

            if (catalogCards.Count > 0)
                OcgLibrary.AddCatalogCards(catalogCards);

            // Load official OCG card stats from Data/OcgCards/cards.json
            string officialJson = Path.Combine(dataDir, "OcgCards", "cards.json");
            if (File.Exists(officialJson))
            {
                try
                {
                    using var sr = new StreamReader(officialJson);
                    using var jr = new Newtonsoft.Json.JsonTextReader(sr);
                    while (jr.Read())
                        if (jr.TokenType == Newtonsoft.Json.JsonToken.PropertyName && (string)jr.Value == "cards")
                            break;
                    jr.Read(); // StartArray
                    var row = new long[9];
                    while (jr.Read() && jr.TokenType == Newtonsoft.Json.JsonToken.StartArray)
                    {
                        int i = 0;
                        while (jr.Read() && jr.TokenType != Newtonsoft.Json.JsonToken.EndArray)
                            if (i < row.Length) row[i++] = Convert.ToInt64(jr.Value);
                        uint code = (uint)row[0];
                        if (!cards.TryGetValue(code, out var meta))
                            cards[code] = meta = new CardMeta { Id = code };
                        ApplyRow(meta, new OcgLibrary.CardRow
                        {
                            code = code, alias = (uint)row[1], setcode = unchecked((ulong)row[2]), type = (uint)row[3],
                            level = (uint)row[4], attribute = (uint)row[5], race = (uint)row[6], atk = (int)row[7], def = (int)row[8]
                        });
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[Catalog] Failed reading cards.json: {ex.Message}");
                }
            }

            // Ensure all ERA catalog cards have their computed CardRow applied
            foreach (var cc in catalogCards)
            {
                uint id = (uint)cc.id;
                if (!cards.TryGetValue(id, out var meta))
                    cards[id] = meta = new CardMeta { Id = id };
                if (OcgLibrary.TryGetCard(id, out var row))
                    ApplyRow(meta, row);
                if (cc.tags != null)
                {
                    foreach (var t in cc.tags)
                    {
                        if (!meta.Tags.Contains(t)) meta.Tags.Add(t);
                        if (string.Equals(t, "E.R.A", StringComparison.OrdinalIgnoreCase)) meta.IsEra = true;
                    }
                }
                if (!string.IsNullOrEmpty(cc.gender)) meta.Gender = cc.gender;
            }

            // Load localized strings (*_loc.json)
            foreach (string root in jsonCardRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string file in Directory.EnumerateFiles(root, "*_loc.json", SearchOption.AllDirectories))
                {
                    try { LoadLocalizationFile(file); }
                    catch (Exception ex) { Console.Error.WriteLine($"[Catalog] Skipped loc {file}: {ex.Message}"); }
                }
            }

            // Optional MDPro3 cards.cdb names/descriptions for full 15k OCG card pool
            LoadMdproTexts("en-US", isZh: false);
            LoadMdproTexts("zh-CN", isZh: true);

            // Finalize support flags
            foreach (var meta in cards.Values)
            {
                meta.Supported = OcgDuelHost.Supports(meta.Id);
                meta.IsToken = (meta.Type & OcgEraCards.TypeToken) != 0;
                meta.IsExtra = (meta.Type & (OcgEraCards.TypeFusion | OcgEraCards.TypeSynchro |
                    OcgEraCards.TypeXyz | OcgEraCards.TypeLink | OcgEraCards.TypeHyperdimension)) != 0;
                if (string.IsNullOrEmpty(meta.TypeLabel))
                    meta.TypeLabel = DescribeType(meta.Type);
                if (string.IsNullOrEmpty(meta.AttributeLabel))
                    meta.AttributeLabel = OcgEraCards.PrimaryAttributeName(meta.Attribute) ?? "";
                if (string.IsNullOrEmpty(meta.RaceLabel))
                    meta.RaceLabel = string.Join(" / ", OcgEraCards.RaceNames(meta.Race));
            }

            // Art search roots (optional; missing art falls back to text-on-blank-card)
            AddIfExists(artDirs, Path.Combine(MdproHome, "Picture", "Art"));
            AddIfExists(artDirs, Path.Combine(ProjectRoot, "Mods", "Assetpacks", "_DuelArt", "Cards"));
            AddIfExists(artDirs, Path.Combine(ProjectRoot, "Mods", "Assetpacks", "_EraOCGArt", "EraCards"));

            Console.WriteLine($"[Catalog] Loaded {cards.Count} cards ({cards.Values.Count(c => c.Supported)} playable on ocgcore, {cards.Values.Count(c => c.IsEra)} E.R.A).");
        }

        void LoadCatalogNamesAndTags(string file, bool defaultEra)
        {
            var root = JObject.Parse(File.ReadAllText(file));
            if (!(root["Cards"]?["modules"] is JObject modules)) return;
            foreach (var mod in modules.Properties())
            {
                if (!(mod.Value["data"] is JArray data)) continue;
                foreach (var t in data)
                {
                    if (t["id"] == null) continue;
                    uint id = (uint)(int)t["id"];
                    if (!cards.TryGetValue(id, out var meta))
                        cards[id] = meta = new CardMeta { Id = id };
                    string name = (string)t["name"];
                    string desc = (string)t["desc"];
                    if (!string.IsNullOrEmpty(name) && string.IsNullOrEmpty(meta.NameEn)) meta.NameEn = name;
                    if (!string.IsNullOrEmpty(desc) && string.IsNullOrEmpty(meta.DescEn)) meta.DescEn = desc;
                    if (defaultEra) meta.IsEra = true;
                }
            }
        }

        void LoadLocalizationFile(string file)
        {
            var root = JObject.Parse(File.ReadAllText(file));
            if (!(root["Dictionary"]?["Entries"] is JObject entries)) return;
            foreach (var langProp in entries.Properties())
            {
                bool isZh = langProp.Name.Equals("zh-cn", StringComparison.OrdinalIgnoreCase);
                bool isEn = langProp.Name.Equals("en-us", StringComparison.OrdinalIgnoreCase);
                if (!isZh && !isEn) continue;
                if (!(langProp.Value is JObject map)) continue;
                foreach (var kv in map.Properties())
                {
                    string k = kv.Name;
                    string val = (string)kv.Value ?? "";
                    if (k.StartsWith("duel_card_desc_", StringComparison.Ordinal))
                    {
                        if (uint.TryParse(k.Substring(15), out uint id) && cards.TryGetValue(id, out var meta))
                        {
                            if (isZh) meta.DescZh = val; else meta.DescEn = val;
                        }
                    }
                    else if (k.StartsWith("duel_card_", StringComparison.Ordinal))
                    {
                        if (uint.TryParse(k.Substring(10), out uint id) && cards.TryGetValue(id, out var meta))
                        {
                            if (isZh) meta.NameZh = val; else meta.NameEn = val;
                        }
                    }
                }
            }
        }

        static void ApplyRow(CardMeta meta, OcgLibrary.CardRow row)
        {
            meta.Alias = row.alias;
            meta.Type = row.type;
            meta.Attribute = row.attribute;
            meta.Race = row.race;
            meta.Atk = row.atk;
            meta.Def = row.def;
            meta.Level = (int)(row.level & 0xff);
            meta.Scale = (int)((row.level >> 24) & 0xff);
            if ((row.type & OcgEraCards.TypeLink) != 0)
            {
                meta.LinkRating = meta.Level;
                meta.LinkMarkers = (uint)row.def;
            }
        }

        static string DescribeType(uint type)
        {
            if ((type & OcgEraCards.TypeSpell) != 0)
            {
                if ((type & OcgEraCards.TypeQuickPlay) != 0) return "Quick-Play Spell";
                if ((type & OcgEraCards.TypeContinuous) != 0) return "Continuous Spell";
                if ((type & OcgEraCards.TypeEquip) != 0) return "Equip Spell";
                if ((type & OcgEraCards.TypeField) != 0) return "Field Spell";
                if ((type & OcgEraCards.TypeRitual) != 0) return "Ritual Spell";
                return "Normal Spell";
            }
            if ((type & OcgEraCards.TypeTrap) != 0)
            {
                if ((type & OcgEraCards.TypeContinuous) != 0) return "Continuous Trap";
                if ((type & OcgEraCards.TypeCounter) != 0) return "Counter Trap";
                return "Normal Trap";
            }
            if ((type & OcgEraCards.TypeToken) != 0) return "Token";
            if ((type & OcgEraCards.TypeLink) != 0) return "Link Monster";
            if ((type & OcgEraCards.TypeXyz) != 0) return "Xyz Monster";
            if ((type & OcgEraCards.TypeSynchro) != 0) return "Synchro Monster";
            if ((type & OcgEraCards.TypeFusion) != 0) return "Fusion Monster";
            if ((type & OcgEraCards.TypeRitual) != 0) return "Ritual Monster";
            if ((type & OcgEraCards.TypePendulum) != 0) return "Pendulum Monster";
            if ((type & OcgEraCards.TypeNormal) != 0) return "Normal Monster";
            if ((type & OcgEraCards.TypeMonster) != 0) return "Effect Monster";
            return "Card";
        }

        public CardMeta Get(uint code) => cards.TryGetValue(code, out var m) ? m : null;

        public string CardName(uint code, string lang) =>
            cards.TryGetValue(code, out var m) ? m.Name(lang) : $"#{code}";

        public string FindArtPath(uint code)
        {
            foreach (string dir in artDirs)
            {
                string jpg = Path.Combine(dir, code + ".jpg");
                if (File.Exists(jpg)) return jpg;
                string png = Path.Combine(dir, code + ".png");
                if (File.Exists(png)) return png;
            }
            return null;
        }

        public string ResolveHintDescription(uint desc, string lang)
        {
            if (desc == 0) return "";
            string locale = string.Equals(lang, "zh-cn", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en-US";
            var sys = GetSystemStrings(locale);
            if (sys.TryGetValue(desc, out string sysText) && !string.IsNullOrEmpty(sysText))
                return sysText;
            if (desc >= 16)
            {
                uint code = desc >> 4;
                int idx = (int)(desc & 0xf);
                var strs = GetCardStrings(locale, code);
                if (strs != null && idx < strs.Length && !string.IsNullOrEmpty(strs[idx]))
                    return strs[idx];
            }
            return "";
        }

        public IEnumerable<CardMeta> Search(string query, string lang, string filterType, bool? eraOnly, bool playableOnly, int limit = 120)
        {
            string q = (query ?? "").Trim();
            bool hasQ = q.Length > 0;
            uint qId = 0;
            bool isId = hasQ && uint.TryParse(q, out qId);
            int count = 0;

            foreach (var c in cards.Values)
            {
                if (playableOnly && !c.Supported) continue;
                if (c.IsToken) continue;
                if (eraOnly.HasValue && c.IsEra != eraOnly.Value) continue;
                if (!string.IsNullOrEmpty(filterType))
                {
                    if (filterType == "monster" && (c.Type & OcgEraCards.TypeMonster) == 0) continue;
                    if (filterType == "spell" && (c.Type & OcgEraCards.TypeSpell) == 0) continue;
                    if (filterType == "trap" && (c.Type & OcgEraCards.TypeTrap) == 0) continue;
                    if (filterType == "extra" && !c.IsExtra) continue;
                    if (filterType == "main" && c.IsExtra) continue;
                }
                if (hasQ)
                {
                    bool hit = (isId && c.Id == qId)
                        || c.NameZh.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                        || c.NameEn.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                        || c.DescZh.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                        || c.DescEn.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                        || c.Tags.Any(t => t.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!hit) continue;
                }
                yield return c;
                if (++count >= limit) yield break;
            }
        }

        void LoadMdproTexts(string locale, bool isZh)
        {
            if (!OperatingSystem.IsWindows()) return;
            string path = Path.Combine(MdproHome, "Data", "locales", locale, "cards.cdb");
            if (!File.Exists(path)) return;
            IntPtr db = IntPtr.Zero, query = IntPtr.Zero;
            try
            {
                if (sqlite3_open_v2(path, out db, 1, IntPtr.Zero) != 0) return;
                if (sqlite3_prepare_v2(db, "SELECT id, name, [desc] FROM texts", -1, out query, IntPtr.Zero) != 0) return;
                while (sqlite3_step(query) == 100)
                {
                    uint id = (uint)sqlite3_column_int(query, 0);
                    if (!cards.TryGetValue(id, out var meta)) continue;
                    string name = Marshal.PtrToStringUTF8(sqlite3_column_text(query, 1)) ?? "";
                    string desc = Marshal.PtrToStringUTF8(sqlite3_column_text(query, 2)) ?? "";
                    if (isZh)
                    {
                        if (string.IsNullOrEmpty(meta.NameZh)) meta.NameZh = name;
                        if (string.IsNullOrEmpty(meta.DescZh)) meta.DescZh = desc;
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(meta.NameEn)) meta.NameEn = name;
                        if (string.IsNullOrEmpty(meta.DescEn)) meta.DescEn = desc;
                    }
                }
            }
            catch { }
            finally
            {
                if (query != IntPtr.Zero) sqlite3_finalize(query);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }

        Dictionary<uint, string> GetSystemStrings(string locale)
        {
            if (systemStrings.TryGetValue(locale, out var map)) return map;
            map = new Dictionary<uint, string>();
            systemStrings[locale] = map;
            string path = Path.Combine(MdproHome, "Data", "locales", locale, "strings.conf");
            if (!File.Exists(path)) return map;
            try
            {
                foreach (string raw in File.ReadLines(path))
                {
                    if (!raw.StartsWith("!system ", StringComparison.Ordinal)) continue;
                    int sp = raw.IndexOf(' ', 8);
                    if (sp <= 8) continue;
                    if (!uint.TryParse(raw.Substring(8, sp - 8), out uint id)) continue;
                    string text = raw.Substring(sp + 1).Trim();
                    if (!string.IsNullOrEmpty(text)) map[id] = text;
                }
            }
            catch { }
            return map;
        }

        string[] GetCardStrings(string locale, uint code)
        {
            if (!cardStrings.TryGetValue(locale, out var cache))
                cardStrings[locale] = cache = new Dictionary<uint, string[]>();
            if (cache.TryGetValue(code, out var existing)) return existing;
            string path = Path.Combine(MdproHome, "Data", "locales", locale, "cards.cdb");
            if (!OperatingSystem.IsWindows() || !File.Exists(path)) { cache[code] = null; return null; }
            string[] result = null;
            IntPtr db = IntPtr.Zero, query = IntPtr.Zero;
            try
            {
                if (sqlite3_open_v2(path, out db, 1, IntPtr.Zero) == 0)
                {
                    string sql = "SELECT str1,str2,str3,str4,str5,str6,str7,str8,str9,str10,str11,str12,str13,str14,str15,str16 FROM texts WHERE id=" + code;
                    if (sqlite3_prepare_v2(db, sql, -1, out query, IntPtr.Zero) == 0 && sqlite3_step(query) == 100)
                    {
                        result = new string[16];
                        for (int i = 0; i < 16; i++)
                            result[i] = Marshal.PtrToStringUTF8(sqlite3_column_text(query, i)) ?? "";
                    }
                }
            }
            catch { }
            finally
            {
                if (query != IntPtr.Zero) sqlite3_finalize(query);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
            cache[code] = result;
            return result;
        }

        static void AddIfExists(List<string> list, string path)
        {
            if (Directory.Exists(path)) list.Add(path);
        }

        [DllImport("winsqlite3")] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3")] static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out IntPtr statement, IntPtr tail);
        [DllImport("winsqlite3")] static extern int sqlite3_step(IntPtr statement);
        [DllImport("winsqlite3")] static extern int sqlite3_column_int(IntPtr statement, int column);
        [DllImport("winsqlite3")] static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
        [DllImport("winsqlite3")] static extern int sqlite3_finalize(IntPtr statement);
        [DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db);
    }
}
