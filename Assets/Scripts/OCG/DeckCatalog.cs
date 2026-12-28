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
        // Enumerate regular files only. Never follow a linked directory out of the deck tree.
        // Scans root (including Custom/ when requested) plus enabled mods' Presets/Decks folders.
        public static IEnumerable<string> PresetFiles(string root, bool includeCustom = false,
            Action<string, Exception> failed = null)
        {
            foreach (var file in EnumeratePresetTree(root, includeCustom, failed))
                yield return file;
            foreach (var modRoot in ModPresetRoots(root))
                foreach (var file in EnumeratePresetTree(modRoot, false, failed))
                    yield return file;
        }

        internal static List<string> ModPresetRoots(string coreRoot)
        {
            var roots = new List<string>();
#if !DUEL_BRIDGE && !DUEL_DIAGNOSTICS
            var mods = scr_System_Serializer.current?.Mods;
            if (mods != null)
            {
                for (int i = 0; i < mods.Count; i++)
                {
                    var mod = mods[i];
                    if (mod == null || !mod.enabled || string.IsNullOrEmpty(mod.presetsPath)) continue;
                    string decks = Path.Combine(mod.presetsPath, "Decks");
                    if (Directory.Exists(decks)) roots.Add(decks);
                }
                return roots;
            }
#endif
            if (!string.IsNullOrEmpty(coreRoot))
            {
                string full = Path.GetFullPath(coreRoot);
                string parent = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(parent) &&
                    string.Equals(Path.GetFileName(full), "Decks", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileName(parent), "Presets", StringComparison.OrdinalIgnoreCase))
                {
                    string projectRoot = Path.GetDirectoryName(parent);
                    if (!string.IsNullOrEmpty(projectRoot))
                    {
                        string ocg = Path.Combine(projectRoot, "Mods", "OcgScripts", "Presets", "Decks");
                        string era = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Presets", "Decks");
                        if (Directory.Exists(ocg)) roots.Add(ocg);
                        if (Directory.Exists(era)) roots.Add(era);
                    }
                }
            }
            return roots;
        }

        internal static string RelativePresetPath(string coreRoot, string file)
        {
            string fullFile = Path.GetFullPath(file);
            foreach (var modRoot in ModPresetRoots(coreRoot))
            {
                string norm = Path.GetFullPath(modRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                if (fullFile.StartsWith(norm, StringComparison.OrdinalIgnoreCase))
                    return Path.GetRelativePath(modRoot, fullFile).Replace('\\', '/');
            }
            return Path.GetRelativePath(coreRoot, fullFile).Replace('\\', '/');
        }

        internal static IEnumerable<string> EnumeratePresetTree(string root, bool includeCustom,
            Action<string, Exception> failed)
        {
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count != 0)
            {
                string dir = pending.Pop();
                FileSystemInfo[] entries;
                try
                {
                    var info = new DirectoryInfo(dir);
                    if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                        (dir == root && info.Parent != null && (info.Parent.Attributes & FileAttributes.ReparsePoint) != 0))
                        continue;
                    entries = info.GetFileSystemInfos();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    failed?.Invoke(dir, ex);
                    continue;
                }
                foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                {
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (entry is DirectoryInfo)
                    {
                        if (includeCustom || dir != root || !entry.Name.Equals("Custom", StringComparison.OrdinalIgnoreCase))
                            pending.Push(entry.FullName);
                    }
                    else if (entry.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase) ||
                        entry.Extension.Equals(".ydk", StringComparison.OrdinalIgnoreCase))
                        yield return entry.FullName;
                }
            }
        }

        // Keep the legacy Default location first when resolving a built-in filename.
        public static string FindPreset(string root, string fileName) =>
            PresetFiles(root).Where(file => string.Equals(Path.GetFileName(file), fileName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(file => PresetOrder(root, file)).ThenBy(file => file, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

        internal static int PresetOrder(string root, string file) =>
            string.Equals(Path.GetDirectoryName(file), Path.GetFullPath(Path.Combine(root, "Default")),
                StringComparison.OrdinalIgnoreCase) ? 0 : 1;

        private readonly string definitions;
        private readonly Dictionary<int, string> modules;
        private readonly CardsDB catalog;
        public const int PlayerCardId = 9990;
        private readonly CardsDB.CardInfo playerView;

        public IReadOnlyList<CardsDB.CardInfo> AllCards { get; private set; }
        readonly IReadOnlyList<CardsDB.CardInfo> installed;
        public FieldRegistry Fields { get; }

        private DeckCatalog(string definitions, Dictionary<int, string> modules)
        {
            this.definitions = definitions;
            this.modules = modules;
            catalog = CardsDB.LoadJson(definitions);
            // Keep the simulation's definition order intact for seeded shuffles.
            var template = catalog.data.FirstOrDefault(c => c.id == PlayerCardId);
            playerView = template?.CreateView();
            AllCards = Array.AsReadOnly(catalog.data.Select(c => c.id == PlayerCardId ? playerView : c).OrderBy(DuelDecks.IsEraCard)
                .ThenBy(card => card.type == "Spell Card" ? 1 : card.type == "Trap Card" ? 2 : 0)
                .ThenBy(CollectionSubtype)
                .ThenByDescending(card => card.linkRating > 0 ? card.linkRating : card.level)
                .ThenByDescending(card => card.atk)
                .ThenBy(card => Array.IndexOf(AttributeOrder, card.attribute))
                .ThenBy(card => Array.IndexOf(RaceOrder, card.race))
                .ThenBy(card => card.category)
                .ThenBy(card => card.id).ToArray());
            installed = AllCards;
            Fields = catalog.Fields;
            EraDuelActors.Configure(AllCards);
        }

        // MDPro3 ByType uses numeric flags, not localized names or MistERA enum ordinals.
        private static readonly CardAttribute[] AttributeOrder =
        {
            CardAttribute.EARTH, CardAttribute.WATER, CardAttribute.FIRE, CardAttribute.WIND,
            CardAttribute.LIGHT, CardAttribute.DARK, CardAttribute.DIVINE
        };

        private static readonly string[] RaceOrder =
        {
            "Warrior", "Spellcaster", "Fairy", "Fiend", "Zombie", "Machine", "Aqua", "Pyro", "Rock",
            "Winged Beast", "Plant", "Insect", "Thunder", "Dragon", "Beast", "Beast-Warrior",
            "Dinosaur", "Fish", "Sea Serpent", "Reptile", "Psychic", "Divine-Beast", "Creator-God",
            "Wyrm", "Cyberse", "Illusion", CardFilter.ScaledBeast
        };

        private static int CollectionSubtype(CardsDB.CardInfo card) => card.type switch
        {
            "Normal Monster" or "Token" => 0x10,
            "Effect Monster" => 0x20,
            "Fusion Monster" => 0x60,
            "Ritual Monster" => 0xA0,
            "Synchro Monster" => 0x2020,
            "Hyperdimension Monster" => 0x8000020,
            "XYZ Monster" => 0x800020,
            "Pendulum Effect Monster" => 0x1000020,
            "Link Monster" => 0x4000020,
            "Spell Card" when card.ritualSpell => 0x80,
            _ => 0
        };

        public string Module(int id) => modules.TryGetValue(id, out var module) ? module : modules[catalog.ResolveBaseId(PrintedId(id))];

        static int PrintedId(int id)
        {
#if UNITY_5_3_OR_NEWER
            return CustomCards.BaseId(id);
#else
            return id;
#endif
        }

#if UNITY_5_3_OR_NEWER
        readonly System.Collections.Concurrent.ConcurrentDictionary<int, CardsDB.CardInfo> views = new();

        internal CardsDB.CardInfo Variant(CardInstance instance)
        {
            int id = instance.baseCardId;
            if (!modules.ContainsKey(id) || id == PlayerCardId)
                throw new JsonSerializationException("Unavailable custom card base " + id);
            var original = catalog.GetDefinition(id);
            if (!DuelDecks.Deckable(original) || !original.type.EndsWith("Monster", StringComparison.Ordinal))
                throw new JsonSerializationException("Custom edits require a deckable monster.");
            if (instance.overrides.def.HasValue && !CardOverrides.HasDefense(original) ||
                (instance.overrides.level.HasValue || instance.overrides.tuner.HasValue) && !CardOverrides.HasLevel(original))
                throw new JsonSerializationException("The base monster does not have that stat.");
            var view = original.CreateView();
            if (instance.merge != null)
            {
                int donor = instance.merge.secondaryId;
                if (!modules.ContainsKey(donor)) throw new JsonSerializationException("Unavailable merge parent " + donor);
                MonsterMerge.Apply(instance, original, catalog.GetDefinition(donor), view);
            }
            int code = CustomCards.Register(instance);
            if (modules.ContainsKey(code)) throw new JsonSerializationException("Reserved card code " + code);
            if (views.TryGetValue(code, out var existing)) return existing;
            view.id = code;
            if (instance.merge != null)
                MergeParents.Track(view, original, catalog.GetDefinition(instance.merge.secondaryId));
            if (instance.overrides.race != null) view.race = instance.overrides.race;
            if (instance.overrides.attribute != null) view.attribute = Enum.Parse<CardAttribute>(instance.overrides.attribute);
            instance.overrides.ApplyStats(view);
            return views.GetOrAdd(code, view);
        }

        internal void PublishVariants(IEnumerable<CardInstance> definitions)
        {
            var next = definitions.Select(Variant).Distinct().OrderBy(c => c.id).ToArray();
            if (AllCards.Count == installed.Count + next.Length && AllCards.Skip(installed.Count).SequenceEqual(next)) return;
            AllCards = next.Length == 0 ? installed : Array.AsReadOnly(installed.Concat(next).ToArray());
        }

        internal void RestoreVariants(Dictionary<int, CardInstance> snapshot)
        {
            if (snapshot == null) return;
            CustomCards.Restore(snapshot);
            foreach (var item in snapshot.Values) Variant(item);
        }

        // Translate the portable references once, before the ordinary deck parser
        // validates counts, zones, side slots, signatures and art.
        void PrepareVariants(JObject root)
        {
            ConvertSection(root["main"] as JArray);
            ConvertSection(root["extra"] as JArray);
            ConvertSection(root["side"] as JArray);

            void ConvertSection(JArray entries)
            {
                if (entries == null) return;
                Dictionary<int, JObject> seen = null;
                for (int i = 0; i < entries.Count; ++i)
                {
                    if (!(entries[i] is JObject item)) continue;
                    if (item["uuid"] == null)
                    {
                        if (item["id"]?.Type == JTokenType.Integer && Number(item["id"], "id") >= 1 << 30)
                            throw new JsonSerializationException("Expected a portable card definition.");
                        continue;
                    }
                    if (item.Count != 4 || item["id"] == null)
                        throw new JsonSerializationException("Invalid custom deck entry.");
                    int copies = Number(item["copies"], "copies");
                    if (copies < 1) throw new JsonSerializationException("Invalid custom card count.");
                    int code = Variant(CardInstance.Parse(item)).id;
                    seen ??= new Dictionary<int, JObject>();
                    if (seen.TryGetValue(code, out var previous))
                    {
                        int count = (int)previous["copies"];
                        if (copies > int.MaxValue - count) throw new JsonSerializationException("Too many copies.");
                        previous["copies"] = count + copies;
                        entries.RemoveAt(i--);
                        continue;
                    }
                    item.Remove("uuid");
                    item.Remove("overrides");
                    item.Remove("merge");
                    item["id"] = code;
                    seen.Add(code, item);
                }
            }
        }
#endif
        public int ResolveBaseId(int id) => catalog.ResolveBaseId(id);
#if UNITY_5_3_OR_NEWER
        internal int PlayablePackCard(int id)
        {
            int code = catalog.ResolveBaseId(id);
            if (code == PlayerCardId || !modules.ContainsKey(code) || catalog.GetDefinition(code).type == "Token")
                return 0;
            return Ocg.OcgDuelHost.Supports((uint)code) ? code : 0;
        }
#endif
        public bool TryResolveAlternateArt(int id, out int baseId) => catalog.TryResolveAlternateArt(id, out baseId);

        internal static string OcgArtChoice(int print) => "ocg:" + print.ToString(CultureInfo.InvariantCulture);

        internal static void RecordImplicitArt(ref Dictionary<int, List<string>> art, int baseId, int rawId,
            int startCopy, int copies)
        {
            if (rawId == baseId || copies <= 0) return;
            if (art == null) art = new Dictionary<int, List<string>>();
            if (!art.TryGetValue(baseId, out var list))
                art[baseId] = list = new List<string>();
            while (list.Count < startCopy) list.Add(null);
            string choice = OcgArtChoice(rawId);
            for (int i = 0; i < copies; i++) list.Add(choice);
        }

        public static DeckCatalog Load(string cardsDirectory)
        {
            var roots = new List<string>();
            if (Directory.Exists(cardsDirectory))
            {
                roots.Add(cardsDirectory);
            }
            else
            {
                string full = Path.GetFullPath(cardsDirectory);
                string parent = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(parent) &&
                    string.Equals(Path.GetFileName(full), "Cards", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileName(parent), "Data", StringComparison.OrdinalIgnoreCase))
                {
                    string projectRoot = Path.GetDirectoryName(parent);
                    if (!string.IsNullOrEmpty(projectRoot))
                    {
                        string ocg = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards");
                        string era = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards");
                        if (Directory.Exists(ocg)) roots.Add(ocg);
                        if (Directory.Exists(era)) roots.Add(era);
                    }
                }
            }
            if (roots.Count == 0)
                throw new DirectoryNotFoundException("Card directory not found: " + cardsDirectory);

            var modules = new Dictionary<string, JObject>(StringComparer.Ordinal);
            foreach (var rootDir in roots)
            {
                foreach (var path in Directory.GetFiles(rootDir, "*.json", SearchOption.AllDirectories))
                {
                    if (IsLocalizationPath(rootDir, path)) continue;
                    var root = Parse(File.ReadAllText(path));
                    if (!(root["Cards"]?["modules"] is JObject entries))
                        throw new JsonSerializationException("Expected Cards.modules in " + path);
                    foreach (var entry in entries.Properties())
                    {
                        if (!(entry.Value is JObject body) || modules.ContainsKey(entry.Name))
                            throw new JsonSerializationException("Invalid or duplicate module " + entry.Name);
                        modules.Add(entry.Name, body);
                    }
                }
            }
            return FromModules(modules);
        }

        private static bool IsLocalizationPath(string rootDirectory, string filePath)
        {
            string relative = Path.GetRelativePath(rootDirectory, filePath);
            string dir = Path.GetDirectoryName(relative);
            if (string.IsNullOrEmpty(dir)) return false;
            foreach (var segment in dir.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries))
                if (string.Equals(segment, "Localization", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        internal static DeckCatalog FromModules(IReadOnlyDictionary<string, JObject> source)
        {
            var modules = new Dictionary<int, string>();
            var cards = new List<JObject>();
            var files = source.Select(entry =>
            {
                var root = entry.Value;
                if (root == null || !(root["data"] is JArray data) || root.Properties().Any(p => p.Name != "data" && p.Name != "order"))
                    throw new JsonSerializationException("Invalid card module " + entry.Key);
                int order = root["order"] == null ? 0 : Number(root["order"], "order");
                return (name: entry.Key, order, data);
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
            return new DeckCatalog(definitions, modules);
        }

        private static readonly HashSet<string> DeckKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "main", "extra", "side", "name", "description", "ruleset", "banlist", "signatures", "signatureCopies",
            "probability", "goals", "art"
        };

        public CardsDB FromJson(string deckJson) => Build(ReadPlayableJson(deckJson));

        // Native matches use the validated deck entries directly. Only callers of
        // FromJson need a private mutable copy of every installed card definition.
        internal Dictionary<int, (bool extra, int copies)> ReadPlayableJson(string deckJson)
        {
            var root = Parse(deckJson);
            var counts = ReadJsonCounts(root, false);
            CheckCopyLimit(counts, root);
            return counts;
        }

        private void CheckCopyLimit(Dictionary<int, (bool extra, int copies)> counts, JObject metadata)
        {
            // Side cards count towards the limit but stay out of the playable CardsDB.
            if (new DuelDecks.Draft(this, counts, metadata).ExceedsCopyLimit())
                throw new JsonSerializationException("Card copy limit exceeded across deck sections.");
        }

        // A duel started under the old ERAOCG rules must replay with its original card counts.
        internal CardsDB FromMatchSnapshot(string deckJson)
        {
            var root = Parse(deckJson);
            bool legacyEra = string.Equals((string)root["ruleset"], "NoRules", StringComparison.OrdinalIgnoreCase);
            var counts = ReadJsonCounts(root, legacyEra);
            if (root["side"] != null) ReadSide(root["side"], Definition);
            return Build(counts);
        }

        // Opening analysis receives a snapshot of an editable draft, including over-limit decks.
        internal CardsDB FromDraftJson(string json) => Build(ReadJsonCounts(Parse(json), true));

        internal Dictionary<int, (bool extra, int copies)> ReadJsonCounts(JObject root, bool editing) =>
            ReadJsonCounts(root, editing, out _);

        internal Dictionary<int, (bool extra, int copies)> ReadJsonCounts(JObject root, bool editing,
            out Dictionary<int, List<string>> implicitArt)
        {
            implicitArt = null;
#if UNITY_5_3_OR_NEWER
            PrepareVariants(root);
#endif
            if (!(root["main"] is JArray main) || !(root["extra"] is JArray extra) ||
                root.Properties().Any(p => !DeckKeys.Contains(p.Name)))
                throw new JsonSerializationException("Expected main and extra arrays.");
            var rulesetToken = root["ruleset"];
            if (rulesetToken != null && rulesetToken.Type != JTokenType.Null && rulesetToken.Type != JTokenType.String)
                throw new JsonSerializationException("Expected string ruleset");
            var counts = new Dictionary<int, (bool extra, int copies)>();
            var rawIds = new HashSet<int>();
            Dictionary<int, List<string>> art = null;
            Read(main, false);
            Read(extra, true);
            Validate(counts, editing);
            implicitArt = art;
            return counts;

            void Read(JArray entries, bool isExtra)
            {
                foreach (var token in entries)
                {
                    if (!(token is JObject entry) || entry.Count != 2)
                        throw new JsonSerializationException("Expected id and copies at " + token.Path);
                    int rawId = Number(entry["id"], "id");
                    if (!rawIds.Add(rawId)) throw new JsonSerializationException("Duplicate deck id " + rawId);
                    int copies = Number(entry["copies"], "copies");
                    int id = catalog.ResolveBaseId(rawId);
                    if (counts.TryGetValue(id, out var prior))
                    {
                        if (prior.extra != isExtra)
                            throw new JsonSerializationException("Duplicate deck id " + id);
                        if (copies < 1 || prior.copies < 1 || copies > int.MaxValue - prior.copies)
                            throw new JsonSerializationException("Expected 1 to 3 copies of " + id);
                        RecordImplicitArt(ref art, id, rawId, prior.copies, copies);
                        counts[id] = (isExtra, prior.copies + copies);
                    }
                    else
                    {
                        RecordImplicitArt(ref art, id, rawId, 0, copies);
                        counts.Add(id, (isExtra, copies));
                    }
                }
            }
        }

        internal static Dictionary<int, (CardsDB.CardInfo card, int count)> ReadSide(JToken token,
            Func<int, CardsDB.CardInfo> definition) => ReadSide(token, definition, out _);

        internal static Dictionary<int, (CardsDB.CardInfo card, int count)> ReadSide(JToken token,
            Func<int, CardsDB.CardInfo> definition, out Dictionary<int, List<string>> implicitArt)
        {
            implicitArt = null;
            if (!(token is JArray entries)) throw new JsonSerializationException("Expected side array.");
            var result = new Dictionary<int, (CardsDB.CardInfo card, int count)>();
            var rawIds = new HashSet<int>();
            foreach (var item in entries)
            {
                if (!(item is JObject entry) || entry.Count != 2)
                    throw new JsonSerializationException("Expected id and copies at " + item.Path);
                int rawId = Number(entry["id"], "id");
                int copies = Number(entry["copies"], "copies");
                CardsDB.CardInfo card;
                try { card = definition(rawId); }
                catch (KeyNotFoundException ex) { throw new JsonSerializationException("Unknown side card " + rawId, ex); }
                if (copies < 1 || card.type == "Token" || !rawIds.Add(rawId))
                    throw new JsonSerializationException("Invalid side deck entry " + rawId);
                if (result.TryGetValue(card.id, out var prior))
                {
                    if (copies > int.MaxValue - prior.count)
                        throw new JsonSerializationException("Invalid side deck entry " + card.id);
                    RecordImplicitArt(ref implicitArt, card.id, rawId, prior.count, copies);
                    result[card.id] = (card, prior.count + copies);
                }
                else
                {
                    RecordImplicitArt(ref implicitArt, card.id, rawId, 0, copies);
                    result.Add(card.id, (card, copies));
                }
            }
            return result;
        }

        public CardsDB FromYdk(string ydkText)
        {
            var counts = ReadYdkCounts(ydkText);
            CheckCopyLimit(counts, null);
            return Build(counts);
        }

        internal Dictionary<int, (bool extra, int copies)> ReadYdkCounts(string ydkText) =>
            ReadYdkCounts(ydkText, out _);

        internal Dictionary<int, (bool extra, int copies)> ReadYdkCounts(string ydkText,
            out Dictionary<int, List<string>> implicitArt)
        {
            implicitArt = null;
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
                if (!main || !int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out int rawId))
                    throw new JsonSerializationException("Unexpected YDK entry " + line);
                int id = catalog.ResolveBaseId(rawId);
                if (counts.TryGetValue(id, out var prior) && prior.extra != extra)
                    throw new JsonSerializationException("Card in both main and extra decks " + id);
                RecordImplicitArt(ref implicitArt, id, rawId, prior.copies, 1);
                counts[id] = (extra, prior.copies + 1);
            }
            if (!main) throw new JsonSerializationException("Missing #main section.");
            Validate(counts, false);
            return counts;
        }

        private void Validate(Dictionary<int, (bool extra, int copies)> counts, bool unlimitedCopies)
        {
            var unknown = counts.Keys.Where(id => !modules.ContainsKey(PrintedId(id))).OrderBy(id => id).ToArray();
            if (unknown.Length != 0)
                throw new JsonSerializationException("Unknown card IDs " + string.Join(", ", unknown));

            foreach (var pair in counts)
            {
                var card = Definition(pair.Key);
                var entry = pair.Value;
                if (entry.copies < 1 || (!unlimitedCopies && entry.copies > 3))
                    throw new JsonSerializationException("Expected 1 to 3 copies of " + pair.Key);
                if (card.type == "Token" || entry.extra != (card.recipe != null))
                    throw new JsonSerializationException("Invalid deck zone for " + pair.Key);
            }
        }

#if !DUEL_BRIDGE && !DUEL_DIAGNOSTICS
        internal void RefreshPlayer(Character_Trainable player)
        {
            if (playerView != null) DuelistCardStats.Apply(playerView, player);
        }
#endif

        internal CardsDB.CardInfo Definition(int id)
        {
#if UNITY_5_3_OR_NEWER
            if (id >= 1 << 30 && views.TryGetValue(id, out var variant)) return variant;
#endif
            return id == PlayerCardId && playerView != null ? playerView : catalog.GetDefinition(id);
        }

        private CardsDB Build(Dictionary<int, (bool extra, int copies)> counts)
        {
            // Each playable deck owns its prepared definitions and mutable state.
            var db = CardsDB.LoadJson(definitions);
            if (playerView != null)
            {
                var player = db.GetDefinition(PlayerCardId);
                player.name = playerView.name;
                player.attribute = playerView.attribute;
                player.race = playerView.race;
                player.level = playerView.level;
                player.atk = playerView.atk;
                player.def = playerView.def;
                player.tuner = playerView.tuner;
                player.eraGender = playerView.eraGender;
            }
            foreach (var pair in counts)
            {
                if (PrintedId(pair.Key) != pair.Key)
                {
                    var original = Definition(pair.Key);
                    var copy = original.CreateView();
#if UNITY_5_3_OR_NEWER
                    if (MergeParents.TryGet(original, out var parents))
                        MergeParents.Track(copy, parents.first, parents.second);
#endif
                    db.AddVariant(copy);
                }
                db.GetDefinition(pair.Key).copies = pair.Value.copies;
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

        internal static JObject Parse(string json)
        {
            using var input = new StringReader(json);
            using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 48 };
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new JsonSerializationException("Trailing JSON data.");
            return root;
        }
    }
}
