using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using Object = UnityEngine.Object;

namespace MistEra.Duels
{
    internal enum ArtSource { None, Ocg, Era }

    // Prefer enabled mods. Local OCG illustrations are optional and never enter deck data.
    // An art choice is "" (the card's default), "ocg:<print>" (static), "ocg:<print>:anim" (animated),
    // "era:<variant>" or "portrait". Deck copies store their own choice. Without one, a card uses its default choice.
    internal sealed class DuelArtwork : IDisposable
    {
        const int MaxCachedSprites = 320;
        const int TrimTargetSprites = 256;
        const int MaxEraVariants = 32;
        internal const string PortraitChoice = "portrait";
        const string OcgPrefix = "ocg:", EraPrefix = "era:", EraCharPrefix = "erachar:", AnimatedSuffix = ":anim";
        const string EraFolder = "EraCards";

        // Index counts OCG options or ERA variants. The path is always a still image, shown
        // under an animated illustration until its first frame is ready.
        internal readonly struct Resolved
        {
            public readonly ArtSource source;
            public readonly int index;
            public readonly string path;
            public readonly bool animated;

            public Resolved(ArtSource source, int index, string path, bool animated = false)
            {
                this.source = source;
                this.index = index;
                this.path = path;
                this.animated = animated;
            }
        }

        // A print with an MDPro3 video offers the animated illustration first, then the still one.
        readonly struct OcgOption
        {
            public readonly int print;
            public readonly bool animated;

            public OcgOption(int print, bool animated)
            {
                this.print = print;
                this.animated = animated;
            }
        }

        readonly Dictionary<int, int[]> ocgPrints = new Dictionary<int, int[]>();
        readonly Dictionary<int, OcgOption[]> ocgOptions = new Dictionary<int, OcgOption[]>();
        readonly Dictionary<int, string[]> eraFiles = new Dictionary<int, string[]>();
        readonly Dictionary<int, int[]> eraCharVariantIds = new Dictionary<int, int[]>();
        readonly Dictionary<int, string> defaults = new Dictionary<int, string>();
        static string Preference(int id) => "Duel.ArtChoice." + id;
        static string LegacyPreference(int id) => "Duel.Art." + id;

        internal static string ConfiguredRoot()
        {
            string root = DuelArtImporter.LinkedArtRoot;
#if UNITY_EDITOR
            root ??= Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3";
#endif
            return root;
        }

        // Canvas field initializers may run on Unity's loading thread. Read preferences on first use.
        readonly bool fixedRoot;
        int rootRevision = -1;
        string artRoot;

        public DuelArtwork() { }
        internal DuelArtwork(string root)
        {
            fixedRoot = true;
            artRoot = root;
        }

        void RefreshArtRoot()
        {
            if (fixedRoot || rootRevision == DuelArtImporter.LinkedArtRevision) return;
            artRoot = ConfiguredRoot();
            rootRevision = DuelArtImporter.LinkedArtRevision;
            localFolders.Clear();
            ocgPrints.Clear();
            ocgOptions.Clear();
        }

        static string CardPath(int id, bool local = true)
        {
            string key = id.ToString(CultureInfo.InvariantCulture);
            string mod = FindMod("Cards", key, scr_System_Serializer.current?.Mods, scr_System_Serializer.current?.AssetPacks, Extensions);
            if (mod != null || !local) return mod;
            string root = ConfiguredRoot();
            if (string.IsNullOrEmpty(root)) return null;
            try
            {
                var dir = ArtDirectory(root, Path.Combine("Picture", "Art"));
                if (dir == null) return null;
                var file = new FileInfo(Path.Combine(dir.FullName, key + ".jpg"));
                return IsArtFile(file) ? file.FullName : null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
        }

        // Probing every mod for every card costs hundreds of disk checks per card, and a filter change shows many
        // new cards at once. Each folder is listed once instead: file name without extension -> full path.
        // Top-level Mods/Assetpacks/<pack> loads first (lowest priority), then enabled mods in load order so later
        // mods replace earlier ones, and the first extension in the list wins within a folder.
        static readonly object sharedGate = new object();
        static scr_System_Serializer sharedSerializer;
        static Dictionary<string, Dictionary<string, string>> sharedModFolders;
        static Dictionary<int, int[]> sharedPrintList;
        static string sharedLocalRoot;
        static int sharedLocalRevision = -1;
        static Dictionary<string, HashSet<string>> sharedLocalFolders;

        readonly Dictionary<string, Dictionary<string, string>> modFolders =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        readonly Dictionary<string, HashSet<string>> localFolders = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        static string FolderCacheKey(string folder, string[] extensions) => folder + "|" + string.Join(",", extensions);

        static void ScanArtDirectory(DirectoryInfo dir, string[] extensions, ModInfo mod,
            Dictionary<string, string> files, Dictionary<string, int> ranks)
        {
            if (!dir.Exists) return;
            ranks.Clear();
            foreach (var file in dir.EnumerateFiles())
            {
                int rank = -1;
                for (int e = 0; e < extensions.Length; e++)
                    if (string.Equals(file.Extension, extensions[e], StringComparison.OrdinalIgnoreCase)) { rank = e; break; }
                if (rank < 0 || (mod != null && mod.IsExcluded(file))) continue;
                string stem = Path.GetFileNameWithoutExtension(file.Name);
                if (ranks.TryGetValue(stem, out int best) && best <= rank) continue;
                ranks[stem] = rank;
                files[stem] = file.FullName;
            }
        }

        // Single-pass scan of Cards/ for both still images and videos, avoiding enumerating 15,000+ files twice.
        static void ScanCardsDirectory(DirectoryInfo dir, ModInfo mod,
            Dictionary<string, string> images, Dictionary<string, int> imageRanks,
            Dictionary<string, string> videos, Dictionary<string, int> videoRanks)
        {
            if (!dir.Exists) return;
            imageRanks.Clear();
            videoRanks.Clear();
            foreach (var file in dir.EnumerateFiles())
            {
                string ext = file.Extension;
                int rank = -1;
                bool isVideo = false;
                for (int e = 0; e < Extensions.Length; e++)
                    if (string.Equals(ext, Extensions[e], StringComparison.OrdinalIgnoreCase)) { rank = e; break; }
                if (rank < 0)
                {
                    for (int e = 0; e < VideoExtensions.Length; e++)
                        if (string.Equals(ext, VideoExtensions[e], StringComparison.OrdinalIgnoreCase)) { rank = e; isVideo = true; break; }
                }
                if (rank < 0 || (mod != null && mod.IsExcluded(file))) continue;
                string stem = Path.GetFileNameWithoutExtension(file.Name);
                var targetRanks = isVideo ? videoRanks : imageRanks;
                var targetFiles = isVideo ? videos : images;
                if (targetRanks.TryGetValue(stem, out int best) && best <= rank) continue;
                targetRanks[stem] = rank;
                targetFiles[stem] = file.FullName;
            }
        }

        static Dictionary<string, Dictionary<string, string>> BuildAllModFolders(IList<AssetPackInfo> packs, IList<ModInfo> mods)
        {
            var cardImages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var cardImageRanks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var cardVideos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var cardVideoRanks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var eraImages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var eraImageRanks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; packs != null && i < packs.Count; i++)
            {
                var pack = packs[i];
                if (pack == null || !pack.enabled || string.IsNullOrEmpty(pack.folderPath)) continue;
                ScanCardsDirectory(new DirectoryInfo(Path.Combine(pack.folderPath, "Cards")), null,
                    cardImages, cardImageRanks, cardVideos, cardVideoRanks);
                ScanArtDirectory(new DirectoryInfo(Path.Combine(pack.folderPath, EraFolder)), Extensions, null,
                    eraImages, eraImageRanks);
            }
            for (int i = 0; mods != null && i < mods.Count; i++)
            {
                var mod = mods[i];
                if (!mod.enabled || string.IsNullOrEmpty(mod.assetPacksPath)) continue;
                ScanCardsDirectory(new DirectoryInfo(Path.Combine(mod.assetPacksPath, "Cards")), mod,
                    cardImages, cardImageRanks, cardVideos, cardVideoRanks);
                ScanArtDirectory(new DirectoryInfo(Path.Combine(mod.assetPacksPath, EraFolder)), Extensions, mod,
                    eraImages, eraImageRanks);
            }

            return new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
            {
                [FolderCacheKey("Cards", Extensions)] = cardImages,
                [FolderCacheKey("Cards", VideoExtensions)] = cardVideos,
                [FolderCacheKey(EraFolder, Extensions)] = eraImages,
            };
        }

        // Pre-index OCG and ERAOCG art folders and prints.json during serializer loading so opening
        // duel/deck canvases never stalls enumerating 15,000+ files on the main thread.
        internal static void BuildSharedIndex(scr_System_Serializer serializer)
        {
            if (serializer == null) return;
            var folders = BuildAllModFolders(serializer.AssetPacks, serializer.Mods);
            var prints = BuildPrintList(serializer.AssetPacks, serializer.Mods);
            lock (sharedGate)
            {
                sharedSerializer = serializer;
                sharedModFolders = folders;
                sharedPrintList = prints;
            }
        }

        internal static void InvalidateSharedIndex()
        {
            lock (sharedGate)
            {
                sharedSerializer = null;
                sharedModFolders = null;
                sharedPrintList = null;
                sharedLocalFolders = null;
                sharedLocalRoot = null;
                sharedLocalRevision = -1;
            }
        }

        Dictionary<string, string> ModFiles(string folder, string[] extensions)
        {
            var serializer = scr_System_Serializer.current;
            string cacheKey = FolderCacheKey(folder, extensions);
            if (!fixedRoot && serializer != null)
            {
                lock (sharedGate)
                {
                    if (sharedSerializer == serializer && sharedModFolders != null &&
                        sharedModFolders.TryGetValue(cacheKey, out var cached))
                        return cached;
                }
                if (sharedSerializer != serializer || sharedModFolders == null)
                {
                    BuildSharedIndex(serializer);
                    lock (sharedGate)
                    {
                        if (sharedSerializer == serializer && sharedModFolders != null &&
                            sharedModFolders.TryGetValue(cacheKey, out var built))
                            return built;
                    }
                }
            }
            return IndexModFiles(folder, extensions, serializer?.AssetPacks, serializer?.Mods);
        }

        Dictionary<string, string> IndexModFiles(string folder, string[] extensions, IList<AssetPackInfo> packs, IList<ModInfo> mods)
        {
            string cacheKey = FolderCacheKey(folder, extensions);
            if (modFolders.TryGetValue(cacheKey, out var found)) return found;
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; packs != null && i < packs.Count; i++)
            {
                var pack = packs[i];
                if (pack == null || !pack.enabled || string.IsNullOrEmpty(pack.folderPath)) continue;
                ScanArtDirectory(new DirectoryInfo(Path.Combine(pack.folderPath, folder)), extensions, null, files, ranks);
            }
            for (int i = 0; mods != null && i < mods.Count; i++)
            {
                var mod = mods[i];
                if (!mod.enabled || string.IsNullOrEmpty(mod.assetPacksPath)) continue;
                ScanArtDirectory(new DirectoryInfo(Path.Combine(mod.assetPacksPath, folder)), extensions, mod, files, ranks);
            }
            return modFolders[cacheKey] = files;
        }

        static DirectoryInfo ArtDirectory(string root, string folder)
        {
            var dir = new DirectoryInfo(Path.Combine(root, folder));
            if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                (dir.Parent.Attributes & FileAttributes.ReparsePoint) != 0 ||
                (dir.Parent.Parent.Attributes & FileAttributes.ReparsePoint) != 0) return null;
            return dir;
        }

        static bool IsArtFile(FileInfo file) =>
            file.Exists && file.Length > 0 && (file.Attributes & FileAttributes.ReparsePoint) == 0;

        // Linked MDPro3/4 files by name, listed once (shared across canvas opens when using the global art root).
        HashSet<string> LocalFiles(string folder, string extension)
        {
            string cacheKey = folder + "|" + extension;
            if (!fixedRoot)
            {
                lock (sharedGate)
                {
                    if (sharedLocalRevision == rootRevision &&
                        string.Equals(sharedLocalRoot, artRoot, StringComparison.OrdinalIgnoreCase) &&
                        sharedLocalFolders != null && sharedLocalFolders.TryGetValue(cacheKey, out var shared))
                        return shared;
                }
            }
            if (localFolders.TryGetValue(cacheKey, out var found)) return found;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var dir = ArtDirectory(artRoot, folder);
                if (dir != null)
                    foreach (var file in dir.EnumerateFiles("*" + extension))
                        if (IsArtFile(file)) names.Add(Path.GetFileNameWithoutExtension(file.Name));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Card art folder {folder}: {ex.Message}");
            }
            if (!fixedRoot)
            {
                lock (sharedGate)
                {
                    if (sharedLocalRevision != rootRevision ||
                        !string.Equals(sharedLocalRoot, artRoot, StringComparison.OrdinalIgnoreCase) ||
                        sharedLocalFolders == null)
                    {
                        sharedLocalRoot = artRoot;
                        sharedLocalRevision = rootRevision;
                        sharedLocalFolders = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                    }
                    sharedLocalFolders[cacheKey] = names;
                }
            }
            return localFolders[cacheKey] = names;
        }

        string LinkedFile(string key, string category, string extension)
        {
            RefreshArtRoot();
            if (string.IsNullOrEmpty(artRoot)) return null;
            string folder = Path.Combine(category, "Art");
            if (!LocalFiles(folder, extension).Contains(key)) return null;
            string path = Path.Combine(artRoot, folder, key + extension);
            return File.Exists(path) ? path : null;
        }

        string PrintImage(int print)
        {
            string key = print.ToString(CultureInfo.InvariantCulture);
            if (ModFiles("Cards", Extensions).TryGetValue(key, out var path)) return path;
            return LinkedFile(key, "Picture", ".jpg");
        }

        // A linked animation must not cover a custom or imported still for the same print.
        string PrintVideo(int print)
        {
            string key = print.ToString(CultureInfo.InvariantCulture);
            if (ModFiles("Cards", VideoExtensions).TryGetValue(key, out var path)) return path;
            if (ModFiles("Cards", Extensions).ContainsKey(key)) return null;
            return LinkedFile(key, "Video", ".mp4");
        }

        static bool IsEra(CardsDB.CardInfo card) => card.tags?.Contains("E.R.A") == true;

        // Every artwork of a card, by password, from Cards/prints.json in the enabled mods.
        // The importer writes it from MDPro3's cards.cdb, which knows prints the catalog does not name.
        Dictionary<int, int[]> printList;

        static void MergePrintListFile(FileInfo file, Dictionary<int, int[]> target)
        {
            try
            {
                var root = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file.FullName));
                foreach (var property in root.Properties())
                {
                    if (!int.TryParse(property.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ||
                        !(property.Value is Newtonsoft.Json.Linq.JArray values)) continue;
                    var prints = new List<int>(values.Count);
                    foreach (var value in values)
                        if (value.Type == Newtonsoft.Json.Linq.JTokenType.Integer && (int)value > 0) prints.Add((int)value);
                    target[id] = prints.ToArray();
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is Newtonsoft.Json.JsonException)
            {
                Debug.LogWarning($"Card print list {file.FullName}: {ex.Message}");
            }
        }

        Dictionary<int, int[]> PrintList()
        {
            var serializer = scr_System_Serializer.current;
            if (!fixedRoot && serializer != null)
            {
                lock (sharedGate)
                {
                    if (sharedSerializer == serializer && sharedPrintList != null)
                        return sharedPrintList;
                }
                BuildSharedIndex(serializer);
                lock (sharedGate)
                {
                    if (sharedSerializer == serializer && sharedPrintList != null)
                        return sharedPrintList;
                }
            }
            return IndexPrints(serializer?.AssetPacks, serializer?.Mods);
        }

        static Dictionary<int, int[]> BuildPrintList(IList<AssetPackInfo> packs, IList<ModInfo> mods)
        {
            var result = new Dictionary<int, int[]>();
            for (int i = 0; packs != null && i < packs.Count; i++)
            {
                var pack = packs[i];
                if (pack == null || !pack.enabled || string.IsNullOrEmpty(pack.folderPath)) continue;
                var file = new FileInfo(Path.Combine(pack.folderPath, "Cards", "prints.json"));
                if (file.Exists) MergePrintListFile(file, result);
            }
            if (mods == null) return result;
            // Later mods take precedence, as with the images themselves.
            for (int i = 0; i < mods.Count; i++)
            {
                var mod = mods[i];
                if (!mod.enabled || string.IsNullOrEmpty(mod.assetPacksPath)) continue;
                var file = new FileInfo(Path.Combine(mod.assetPacksPath, "Cards", "prints.json"));
                if (!file.Exists || mod.IsExcluded(file)) continue;
                MergePrintListFile(file, result);
            }
            return result;
        }

        Dictionary<int, int[]> IndexPrints(IList<AssetPackInfo> packs, IList<ModInfo> mods)
        {
            if (printList != null) return printList;
            return printList = BuildPrintList(packs, mods);
        }

        // Printed OCG illustrations: the card's own password, its alternate prints from the catalog
        // and the print list, or its alias. An ERA card has no OCG print of its own.
        int[] OcgPrints(CardsDB.CardInfo card)
        {
            RefreshArtRoot();
            if (ocgPrints.TryGetValue(card.id, out var found)) return found;
            var prints = new List<int>();
            if (!IsEra(card))
            {
                int printed = CustomCards.BaseId(card.id);
                if (PrintImage(printed) != null) prints.Add(printed);
                if (card.alternateArt != null)
                    foreach (int print in card.alternateArt)
                        if (print > 0 && !prints.Contains(print) && PrintImage(print) != null) prints.Add(print);
                if (PrintList().TryGetValue(printed, out var listed))
                    foreach (int print in listed)
                        if (!prints.Contains(print) && PrintImage(print) != null) prints.Add(print);
            }
            if (prints.Count == 0 && card.alias > 0 && PrintImage(card.alias) != null) prints.Add(card.alias);
            return ocgPrints[card.id] = prints.ToArray();
        }

        // ERAOCG illustrations: EraCards/<id>, then EraCards/<id>_1, <id>_2 and so on. A card without its own files uses
        // its eraOCG counterpart's (eraocgId: EraCards holds every eraOCG number's art, OCG cards need no copy).
        // Before a reimport, ERA card art may still be in the shared Cards folder.
        string[] EraFiles(CardsDB.CardInfo card)
        {
            if (eraFiles.TryGetValue(card.id, out var found)) return found;
            var files = new List<string>();
            var era = ModFiles(EraFolder, Extensions);
            AddEraFiles(era, CustomCards.BaseId(card.id), files);
            if (files.Count == 0 && card.eraocgId > 0 && card.eraocgId != card.id) AddEraFiles(era, card.eraocgId, files);
            string key = card.id.ToString(CultureInfo.InvariantCulture);
            if (files.Count == 0 && IsEra(card) && ModFiles("Cards", Extensions).TryGetValue(key, out var legacy))
                files.Add(legacy);
            return eraFiles[card.id] = files.ToArray();
        }

        static void AddEraFiles(Dictionary<string, string> era, int id, List<string> files)
        {
            string key = id.ToString(CultureInfo.InvariantCulture);
            if (era.TryGetValue(key, out var first)) files.Add(first);
            for (int n = 1; n <= MaxEraVariants; n++)
            {
                if (!era.TryGetValue(key + "_" + n.ToString(CultureInfo.InvariantCulture), out var variant)) break;
                files.Add(variant);
            }
        }

        OcgOption[] OcgOptions(CardsDB.CardInfo card)
        {
            RefreshArtRoot();
            if (ocgOptions.TryGetValue(card.id, out var found)) return found;
            var options = new List<OcgOption>();
            foreach (int print in OcgPrints(card))
            {
                if (PrintVideo(print) != null) options.Add(new OcgOption(print, true));
                options.Add(new OcgOption(print, false));
            }
            return ocgOptions[card.id] = options.ToArray();
        }

        public int OcgCount(CardsDB.CardInfo card) => card == null ? 0 : OcgOptions(card).Length;
        public int EraCount(CardsDB.CardInfo card) => card == null ? 0 : EraFiles(card).Length;

        static bool Parse(string choice, out ArtSource source, out int value, out bool animated)
        {
            source = ArtSource.None;
            value = -1;
            animated = false;
            if (string.IsNullOrEmpty(choice)) return false;
            string number;
            if (choice.StartsWith(OcgPrefix, StringComparison.Ordinal))
            {
                source = ArtSource.Ocg;
                number = choice.Substring(OcgPrefix.Length);
                animated = number.EndsWith(AnimatedSuffix, StringComparison.Ordinal);
                if (animated) number = number.Substring(0, number.Length - AnimatedSuffix.Length);
            }
            else if (choice.StartsWith(EraPrefix, StringComparison.Ordinal))
            {
                source = ArtSource.Era;
                number = choice.Substring(EraPrefix.Length);
            }
            else return false;
            if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out value)) value = -1;
            return true;
        }

        internal static string OcgChoice(int print, bool animated = false) =>
            OcgPrefix + print.ToString(CultureInfo.InvariantCulture) + (animated ? AnimatedSuffix : "");
        internal static string EraChoice(int variant) => EraPrefix + variant.ToString(CultureInfo.InvariantCulture);

        // The default choice applies to every copy without its own choice, and to cards outside a deck.
        public string DefaultChoice(CardsDB.CardInfo card)
        {
            if (card == null || card.id <= 0) return null;
            if (defaults.TryGetValue(card.id, out var choice)) return choice;
            choice = PlayerPrefs.GetString(Preference(card.id), null);
            if (string.IsNullOrEmpty(choice))
            {
                int legacy = PlayerPrefs.GetInt(LegacyPreference(card.id), 0);
                choice = legacy > 0 ? OcgChoice(legacy) : null;
            }
            return defaults[card.id] = choice;
        }

        public void SetDefaultChoice(CardsDB.CardInfo card, string choice)
        {
            if (card == null || card.id <= 0) return;
            if (string.IsNullOrEmpty(choice)) choice = null;
            defaults[card.id] = choice;
            if (choice == null) PlayerPrefs.DeleteKey(Preference(card.id));
            else PlayerPrefs.SetString(Preference(card.id), choice);
            PlayerPrefs.DeleteKey(LegacyPreference(card.id));
        }

        // A copy's own choice wins over the card's default choice.
        public string EffectiveChoice(CardsDB.CardInfo card, string copyChoice) =>
            string.IsNullOrEmpty(copyChoice) ? DefaultChoice(card) : copyChoice;

        public bool WantsPortrait(CardsDB.CardInfo card, string copyChoice) =>
            EffectiveChoice(card, copyChoice) == PortraitChoice;

        // A copy that chose an illustration overrides an inherited actor portrait.
        internal static bool IsIllustration(string choice) =>
            Parse(choice, out _, out _, out _) ||
            (!string.IsNullOrEmpty(choice) && choice.StartsWith(EraCharPrefix, StringComparison.Ordinal));

        // Sorted character base IDs that have character-bound ERA variant art (EraCards/<hostId>_char_<charId>.*).
        public int[] CharacterVariantIds(CardsDB.CardInfo card)
        {
            if (card == null) return Array.Empty<int>();
            int hostId = card.eraVariantArtHost > 0 ? card.eraVariantArtHost : card.id;
            if (hostId <= 0) return Array.Empty<int>();
            if (eraCharVariantIds.TryGetValue(hostId, out var cached)) return cached;
            var era = ModFiles(EraFolder, Extensions);
            if (era.Count == 0) return eraCharVariantIds[hostId] = Array.Empty<int>();
            string prefix = hostId.ToString(CultureInfo.InvariantCulture) + "_char_";
            var ids = new List<int>();
            foreach (var key in era.Keys)
            {
                if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string suffix = key.Substring(prefix.Length);
                if (int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int charId) && charId > 0)
                    ids.Add(charId);
            }
            ids.Sort();
            return eraCharVariantIds[hostId] = ids.Count > 0 ? ids.ToArray() : Array.Empty<int>();
        }

        // Resolve the illustration on this physical copy. Other copies can hold different actors.
        public string CharacterVariantChoice(CardsDB.CardInfo hostCard, CardsDB.CardInfo storedCard, int artHost = 0) =>
            FindCharacterVariant(hostCard, storedCard, artHost, ModFiles(EraFolder, Extensions));

        internal static string FindCharacterVariant(CardsDB.CardInfo card, CardsDB.CardInfo stored,
            int artHost, Dictionary<string, string> era)
        {
            if (card == null || stored == null || era.Count == 0) return null;
            int printed = CustomCards.BaseId(card.id);
            int host = artHost > 0 ? artHost : card.eraVariantArtHost > 0 ? card.eraVariantArtHost : printed;
            int assigned = stored.AssignedEraId();
            var source = stored.CompatibleSourceLinks();
            int linked = stored.eraArtCharacterId;
            if (linked <= 0) linked = assigned;
            if (linked <= 0 && stored.eraLinks != null && stored.eraLinks.Length > 0) linked = stored.eraLinks[0];
            if (linked <= 0 && source != null) linked = source[0];
            if (linked <= 0) linked = stored.eraocgId;
            // The JP unit helper uses unit-specific artwork for this one character.
            if (host == 59866 && linked == 2810 && (printed == 59867 || printed == 59868)) host = printed;

            string Lookup(int group, int key)
            {
                if (key <= 0) return null;
                string prefix = group.ToString(CultureInfo.InvariantCulture);
                string suffix = key.ToString(CultureInfo.InvariantCulture);
                return era.ContainsKey(prefix + "_char_" + suffix) ? EraCharPrefix + prefix + ":" + suffix : null;
            }

            string Match(int group)
            {
                // Holstein and Enko Mate allow card-specific overrides of character art.
                bool byCard = group >= 79556 && group <= 79559 || group == 79720;
                string result = byCard ? Lookup(group, stored.eraocgId) : null;
                result ??= Lookup(group, stored.eraArtCharacterId);
                result ??= Lookup(group, assigned);
                if (result == null && stored.eraLinks != null)
                    foreach (int link in stored.eraLinks)
                        if ((result = Lookup(group, link)) != null) break;
                if (result == null && source != null)
                    foreach (int link in source)
                        if ((result = Lookup(group, link)) != null) break;
                if (result == null && !byCard) result = Lookup(group, stored.eraocgId);
                return result ?? Lookup(group, CustomCards.BaseId(stored.id));
            }

            return Match(host) ?? (host >= 79557 && host <= 79559 ? Match(79556) : null);
        }

        Resolved OcgResolved(CardsDB.CardInfo card, int index)
        {
            var option = OcgOptions(card)[index];
            return new Resolved(ArtSource.Ocg, index, PrintImage(option.print), option.animated);
        }

        // An animated choice whose video is gone shows the still image of the same print.
        bool TryResolve(CardsDB.CardInfo card, string choice, out Resolved resolved)
        {
            resolved = default;
            if (!string.IsNullOrEmpty(choice) && choice.StartsWith(EraCharPrefix, StringComparison.Ordinal))
            {
                string rest = choice.Substring(EraCharPrefix.Length);
                int sep = rest.IndexOf(':');
                if (sep > 0 && sep < rest.Length - 1)
                {
                    string key = rest.Substring(0, sep) + "_char_" + rest.Substring(sep + 1);
                    if (ModFiles(EraFolder, Extensions).TryGetValue(key, out var charPath))
                    {
                        resolved = new Resolved(ArtSource.Era, 0, charPath);
                        return true;
                    }
                }
                return false;
            }
            if (!Parse(choice, out var source, out int value, out bool animated)) return false;
            if (source == ArtSource.Ocg)
            {
                var options = OcgOptions(card);
                if (options.Length == 0) return false;
                int index = value > 0 ? -1 : 0;
                for (int i = 0; i < options.Length && index < 0; i++)
                    if (options[i].print == value && options[i].animated == animated) index = i;
                for (int i = 0; i < options.Length && index < 0; i++)
                    if (options[i].print == value && !options[i].animated) index = i;
                if (index < 0) return false;
                resolved = OcgResolved(card, index);
                return resolved.path != null;
            }
            var files = EraFiles(card);
            if (files.Length == 0) return false;
            int variant = value < 0 ? 0 : value;
            if (variant >= files.Length) return false;
            resolved = new Resolved(ArtSource.Era, variant, files[variant]);
            return true;
        }

        // Unavailable choices, such as a print from a disabled mod, fall back to the default.
        public Resolved Resolve(CardsDB.CardInfo card, string copyChoice)
        {
            if (card == null || card.id <= 0) return default;
            if (TryResolve(card, copyChoice, out var resolved)) return resolved;
            if (TryResolve(card, DefaultChoice(card), out resolved)) return resolved;
            var files = EraFiles(card);
            if (IsEra(card) && files.Length > 0) return new Resolved(ArtSource.Era, 0, files[0]);
            // A linked folder can disappear after its prints have been indexed.
            var options = OcgOptions(card);
            for (int i = 0; i < options.Length; i++)
            {
                resolved = OcgResolved(card, i);
                if (resolved.path != null) return resolved;
            }
            if (files.Length > 0) return new Resolved(ArtSource.Era, 0, files[0]);
            return default;
        }

        // Fixed art for cards outside a deck: ERA art for an ERA card, else the first OCG option, else ERA art.
        // Ignores the card's default choice. Null when the card has no art.
        public string FixedChoice(CardsDB.CardInfo card)
        {
            if (card == null || card.id <= 0) return null;
            var files = EraFiles(card);
            if (IsEra(card) && files.Length > 0) return EraChoice(0);
            if (OcgOptions(card).Length > 0) return OcgOptionChoice(card, 0);
            return files.Length > 0 ? EraChoice(0) : null;
        }

        string OcgOptionChoice(CardsDB.CardInfo card, int index)
        {
            var option = OcgOptions(card)[index];
            return OcgChoice(option.print, option.animated);
        }

        // The illustration showing now, as an explicit choice.
        public string IllustrationChoice(CardsDB.CardInfo card, string copyChoice)
        {
            var current = Resolve(card, copyChoice);
            return current.source == ArtSource.Ocg ? OcgOptionChoice(card, current.index)
                : current.source == ArtSource.Era ? EraChoice(current.index) : null;
        }

        // The next OCG option, animated or still, or the first one when another source is showing.
        // Null when none is available.
        public string NextOcg(CardsDB.CardInfo card, string copyChoice)
        {
            int count = OcgOptions(card).Length;
            if (count == 0) return null;
            var current = Resolve(card, copyChoice);
            return OcgOptionChoice(card, current.source == ArtSource.Ocg ? (current.index + 1) % count : 0);
        }

        public string NextEra(CardsDB.CardInfo card, string copyChoice)
        {
            int count = EraFiles(card).Length;
            if (count == 0) return null;
            var current = Resolve(card, copyChoice);
            return EraChoice(current.source == ArtSource.Era ? (current.index + 1) % count : 0);
        }

        // The OCG print showing now has an animated illustration, whether or not it is playing.
        public bool HasOcgVideo(CardsDB.CardInfo card, string copyChoice)
        {
            var current = Resolve(card, copyChoice);
            return current.source == ArtSource.Ocg && PrintVideo(OcgOptions(card)[current.index].print) != null;
        }

        public string Video(CardsDB.CardInfo card, string copyChoice)
        {
            var current = Resolve(card, copyChoice);
            return current.source == ArtSource.Ocg && current.animated
                ? PrintVideo(OcgOptions(card)[current.index].print) : null;
        }

        readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, long> lastUsed = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Sprite> frames = new Dictionary<string, Sprite>();
        static readonly string[] Extensions = { ".png", ".jpg", ".webp" };
        static readonly string[] VideoExtensions = { ".mp4" };
        readonly HashSet<string> showing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> setupCards = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> expired = new List<string>();
        readonly Dictionary<string, List<(int id, Action<int, Sprite> callback)>> pending =
            new Dictionary<string, List<(int, Action<int, Sprite>)>>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> inFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly ConcurrentQueue<LoadedBytes> readyQueue = new ConcurrentQueue<LoadedBytes>();
        Sprite starFace, heartFace;
        long useTick;
        int generation;

        // File bytes, or RGBA32 pixels already decoded on the worker thread (width > 0).
        readonly struct LoadedBytes
        {
            public readonly int generation;
            public readonly string path;
            public readonly byte[] bytes;
            public readonly string error;
            public readonly int width, height;

            public LoadedBytes(int generation, string path, byte[] bytes, string error, int width = 0, int height = 0)
            {
                this.generation = generation;
                this.path = path;
                this.bytes = bytes;
                this.error = error;
                this.width = width;
                this.height = height;
            }
        }

        public void BeginPage()
        {
            showing.Clear();
            setupCards.Clear();
        }

        // The setup decks stay visible behind the picker as its preview changes.
        public void KeepSetupCards() => setupCards.UnionWith(showing);

        public void BeginPickerPreview() => showing.Clear();

        public void Trim()
        {
            if (sprites.Count <= MaxCachedSprites) return;
            expired.Clear();
            foreach (var path in sprites.Keys) if (!showing.Contains(path) && !setupCards.Contains(path)) expired.Add(path);
            expired.Sort((a, b) =>
            {
                lastUsed.TryGetValue(a, out long ta);
                lastUsed.TryGetValue(b, out long tb);
                return ta.CompareTo(tb);
            });
            int removeCount = Math.Min(expired.Count, sprites.Count - TrimTargetSprites);
            for (int i = 0; i < removeCount; i++)
            {
                string path = expired[i];
                Release(sprites[path]);
                sprites.Remove(path);
                lastUsed.Remove(path);
            }
        }

        internal static string FrameName(CardsDB.CardInfo card) =>
            FrameName(card?.type, card?.type == "Hyperdimension Monster" && card.typeline?.Contains("Ritual") == true);

        internal static string FrameName(string cardType, bool ritual = false) => cardType switch
        {
            "Normal Monster" => "Normal",
            "Effect Monster" or "Flip Effect Monster" => "Effect",
            "Hyperdimension Monster" => ritual ? "Ritual" : "Hyperdimension",
            "Ritual Monster" => "Ritual",
            "Fusion Monster" or "Pendulum Effect Fusion Monster" => "Fusion",
            "Synchro Monster" or "Synchro Pendulum Effect Monster" => "Synchro",
            "XYZ Monster" or "XYZ Pendulum Effect Monster" => "Xyz",
            "Link Monster" => "Link",
            "Pendulum Effect Monster" or "Pendulum Normal Monster" => "Pendulum",
            "Token" => "Token",
            "Spell Card" => "Spell",
            "Trap Card" => "Trap",
            _ => null
        };

        public Sprite Attribute(CardsDB.CardInfo card) =>
            card == null ? null : Attribute(card.type, card.attribute);

        public Sprite Attribute(string cardType, CardAttribute attr)
        {
            if (cardType == "Spell Card" || cardType == "Trap Card" || attr == CardAttribute.None) return null;
            return FrameSprite(Path.Combine("Attributes", attr.ToString()));
        }

        public Sprite Back() => FrameSprite(Path.Combine("Frames", "Back"));

        internal void TakeLoadingBack(DuelArtwork overlay)
        {
            var key = Path.Combine("Frames", "Back");
            if (overlay.frames.TryGetValue(key, out var back) && frames.TryAdd(key, back))
                overlay.frames.Remove(key);
        }

        // The first visible hand otherwise enumerates the entire art library and parses prints.json
        // during its first draw. Snapshot on the main thread, including independent exclusion counters.
        internal System.Collections.IEnumerator WarmBoardFrames()
        {
            var serializer = scr_System_Serializer.current;
            if (serializer == null) yield break;
            int gen = generation;
            var packs = new List<AssetPackInfo>();
            foreach (var pack in serializer.AssetPacks)
                if (pack != null && pack.enabled)
                    packs.Add(new AssetPackInfo { enabled = true, folderPath = pack.folderPath });
            var mods = new List<ModInfo>();
            foreach (var mod in serializer.Mods)
            {
                if (!mod.enabled) continue;
                var copy = new ModInfo { enabled = true, assetPacksPath = mod.assetPacksPath };
                foreach (var pattern in mod.excludes)
                    copy.excludes.Add(ModPathPattern.Parse(pattern.source, pattern.optionKey));
                mods.Add(copy);
            }
            var names = new List<string> { Path.Combine("Frames", "Back") };
            foreach (CardAttribute attr in Enum.GetValues(typeof(CardAttribute)))
                if (attr != CardAttribute.None) names.Add(Path.Combine("Attributes", attr.ToString()));

            // Snapshot the linked installation before starting the worker.
            RefreshArtRoot();
            string root = artRoot;
            int revision = rootRevision;
            bool hasSharedModIndex;
            lock (sharedGate)
                hasSharedModIndex = !fixedRoot && sharedSerializer == serializer && sharedModFolders != null && sharedPrintList != null;
            // No Unity objects are created by this worker. A cancelled load can discard the result.
            var scan = Task.Run(() =>
            {
                var index = new DuelArtwork(root);
                if (!hasSharedModIndex)
                {
                    foreach (var pair in BuildAllModFolders(packs, mods)) index.modFolders[pair.Key] = pair.Value;
                    index.IndexPrints(packs, mods);
                }
                if (!string.IsNullOrEmpty(root))
                {
                    index.LocalFiles(Path.Combine("Picture", "Art"), ".jpg");
                    index.LocalFiles(Path.Combine("Video", "Art"), ".mp4");
                }
                var paths = new Dictionary<string, string>();
                foreach (var name in names) paths[name] = FindMod("Cards", name, mods, packs, Extensions);
                return (index, paths);
            });
            while (!scan.IsCompleted) yield return null;
            var result = scan.GetAwaiter().GetResult();
            using var staging = result.index;
            if (gen != generation || serializer != scr_System_Serializer.current) yield break;
            foreach (var pair in staging.modFolders) modFolders.TryAdd(pair.Key, pair.Value);
            if (fixedRoot || revision == DuelArtImporter.LinkedArtRevision)
                foreach (var pair in staging.localFolders) localFolders.TryAdd(pair.Key, pair.Value);
            printList ??= staging.printList;

            // Reuse the normal background decoders. Only transfer ownership of completed sprites.
            foreach (var pair in result.paths)
            {
                if (frames.ContainsKey(pair.Key)) continue;
                if (pair.Value == null) frames.Add(pair.Key, null);
                else staging.RequestFile(pair.Value, 0, (_, sprite) =>
                {
                    if (frames.TryAdd(pair.Key, sprite)) staging.sprites.Remove(pair.Value);
                });
            }
            while (staging.inFlight.Count != 0 && gen == generation)
            {
                staging.PumpAsync(out _, 2);
                if (staging.inFlight.Count != 0) yield return null;
            }
        }

        // Attribute emblems and sleeves are shared across all pooled tiles.
        Sprite FrameSprite(string name)
        {
            if (name == null) return null;
            if (frames.TryGetValue(name, out var sprite)) return sprite;
            string path = FindMod("Cards", name, scr_System_Serializer.current?.Mods, scr_System_Serializer.current?.AssetPacks, Extensions);
            return frames[name] = path == null ? null : LoadFromPath(name, path);
        }

        static string FindMod(string folder, string key, IList<ModInfo> mods, IList<AssetPackInfo> packs, string[] extensions)
        {
            if (mods != null)
            {
                for (int i = mods.Count - 1; i >= 0; i--)
                {
                    var mod = mods[i];
                    if (!mod.enabled || string.IsNullOrEmpty(mod.assetPacksPath)) continue;
                    foreach (var extension in extensions)
                    {
                        var file = new FileInfo(Path.Combine(mod.assetPacksPath, folder, key + extension));
                        if (file.Exists && !mod.IsExcluded(file)) return file.FullName;
                    }
                }
            }
            if (packs != null)
            {
                for (int i = packs.Count - 1; i >= 0; i--)
                {
                    var pack = packs[i];
                    if (pack == null || !pack.enabled || string.IsNullOrEmpty(pack.folderPath)) continue;
                    foreach (var extension in extensions)
                    {
                        var file = new FileInfo(Path.Combine(pack.folderPath, folder, key + extension));
                        if (file.Exists) return file.FullName;
                    }
                }
            }
            return null;
        }

        Texture2D heartTexture, starTexture;

        internal void SetPlaceholders(Texture2D heart, Texture2D star)
        {
            if (heart != null) heartTexture = heart;
            if (star != null) starTexture = star;
        }

        internal bool IsPlaceholder(Sprite sprite) => sprite == starFace || sprite == heartFace;

        // Shared textures belong to Unity. Only the sprite wrappers are ours.
        public Sprite Face(CardsDB.CardInfo card, Sprite loaded)
        {
            if (loaded != null || card == null) return loaded;
            return IsEra(card)
                ? Placeholder(ref heartFace, heartTexture, "Duel/HeartFace")
                : Placeholder(ref starFace, starTexture, "Duel/StarFace");
        }

        static Sprite Placeholder(ref Sprite sprite, Texture2D direct, string fallbackPath)
        {
            if (sprite != null) return sprite;
            var texture = direct != null ? direct : Resources.Load<Texture2D>(fallbackPath);
            if (texture != null)
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f);
            return sprite;
        }

        // A thumbnail (CardArtCache) is a separate entry from its full-size image. Small card faces use thumbnails;
        // the large preview uses the full image.
        static string Key(string path, bool thumb) => thumb ? path + "|thumb" : path;

        // A card without any art file completes at once with a null sprite.
        public bool TryGetCached(CardsDB.CardInfo card, string copyChoice, out Sprite sprite, bool thumb = false)
        {
            sprite = null;
            string path = Resolve(card, copyChoice).path;
            if (path == null) return true;
            return TryGetCachedFile(path, out sprite, thumb);
        }

        // The first OCG print, or the alias art, as used before choices existed.
        internal static string ResolveCardPath(CardsDB.CardInfo card, int print = 0)
        {
            if (card == null) return null;
            string path = CardPath(print > 0 ? print : card.id, !IsEra(card));
            if (path == null && card.alias > 0) path = CardPath(card.alias, local: true);
            return path;
        }

        public Sprite Get(CardsDB.CardInfo card, string copyChoice)
        {
            if (TryGetCached(card, copyChoice, out var sprite)) return sprite;
            string path = Resolve(card, copyChoice).path;
            sprite = LoadFromPath(card.id.ToString(CultureInfo.InvariantCulture), path);
            sprites[path] = sprite;
            lastUsed[path] = ++useTick;
            return sprite;
        }

        public void RequestAsync(CardsDB.CardInfo card, string copyChoice, Action<int, Sprite> onReady, bool thumb = false)
        {
            int id = card.id;
            if (id <= 0)
            {
                onReady?.Invoke(id, null);
                return;
            }
            if (TryGetCached(card, copyChoice, out var cached, thumb))
            {
                onReady?.Invoke(id, cached);
                return;
            }
            RequestFile(Resolve(card, copyChoice).path, id, onReady, thumb);
        }

        // Any image file shown on a card face, such as a character's still portrait. Shares the card art cache.
        public bool TryGetCachedFile(string path, out Sprite sprite, bool thumb = false)
        {
            sprite = null;
            if (string.IsNullOrEmpty(path)) return true;
            string key = Key(path, thumb);
            showing.Add(key);
            if (!sprites.TryGetValue(key, out sprite)) return false;
            lastUsed[key] = ++useTick;
            return true;
        }

        public void RequestFile(string path, int id, Action<int, Sprite> onReady, bool thumb = false)
        {
            if (TryGetCachedFile(path, out var cached, thumb))
            {
                onReady?.Invoke(id, cached);
                return;
            }
            string key = Key(path, thumb);
            if (!pending.TryGetValue(key, out var callbacks))
                pending[key] = callbacks = new List<(int, Action<int, Sprite>)>(2);
            if (onReady != null) callbacks.Add((id, onReady));
            if (!inFlight.Add(key)) return;

            if (thumb)
            {
                RequestThumbnail(path, key);
                return;
            }
            // JPG and PNG decode on Unity's worker thread. WebP decodes to pixels on this task's thread, and the main
            // thread only uploads them.
            if (!CardArtCache.IsWebP(path))
            {
                var request = CardArtCache.RequestTexture(path, false, out var error);
                if (request != null) textureLoads.Add((path, request));
                else readyQueue.Enqueue(new LoadedBytes(generation, key, null, error));
                return;
            }
            int gen = generation;
            Task.Run(() =>
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    WebP.Texture2DExt.GetWebPDimensions(bytes, out int width, out int height);
                    var pixels = WebP.Texture2DExt.LoadRGBAFromWebP(bytes, ref width, ref height, false, out var error);
                    if (error != WebP.Error.Success) throw new InvalidDataException(error.ToString());
                    readyQueue.Enqueue(new LoadedBytes(gen, path, CardArtCache.WithMipmaps(pixels, width, height), null, width, height));
                }
                catch (Exception ex)
                {
                    readyQueue.Enqueue(new LoadedBytes(gen, path, null, ex.Message));
                }
            });
        }

        // A thumbnail is read from CardArtCache on a worker. A miss builds it: a WebP on the same worker, any other
        // format through pixelLoads (Unity's worker decode, then a pixel copy here, then the build on a worker).
        void RequestThumbnail(string path, string key)
        {
            CardArtCache.Initialize();
            int gen = generation;
            Task.Run(() =>
            {
                try
                {
                    var chain = CardArtCache.Read(path, out int width, out int height);
                    if (chain == null && CardArtCache.IsWebP(path)) chain = CardArtCache.BuildWebP(path, out width, out height);
                    if (chain != null) readyQueue.Enqueue(new LoadedBytes(gen, key, chain, null, width, height));
                    else pixelRequests.Enqueue((gen, key, path));
                }
                catch (Exception ex)
                {
                    readyQueue.Enqueue(new LoadedBytes(gen, key, null, ex.Message));
                }
            });
        }

        // Builds a thumbnail from decoded pixels on a worker, then hands it to the ready queue.
        void BuildThumbnail(int gen, string key, string path, byte[] pixels, int width, int height)
        {
            Task.Run(() =>
            {
                try
                {
                    var chain = CardArtCache.Build(path, pixels, width, height, out int thumbWidth, out int thumbHeight);
                    readyQueue.Enqueue(new LoadedBytes(gen, key, chain, null, thumbWidth, thumbHeight));
                }
                catch (Exception ex)
                {
                    readyQueue.Enqueue(new LoadedBytes(gen, key, null, ex.Message));
                }
            });
        }

        public void CancelPending()
        {
            pending.Clear();
        }

        // In-flight worker-thread texture loads, in request order.
        readonly List<(string path, UnityWebRequest request)> textureLoads = new List<(string, UnityWebRequest)>();
        // Thumbnail misses of formats only Unity decodes: queued by workers, then decoded readable for their pixels.
        readonly ConcurrentQueue<(int gen, string key, string path)> pixelRequests = new ConcurrentQueue<(int, string, string)>();
        readonly List<(string key, string path, UnityWebRequest request)> pixelLoads =
            new List<(string, string, UnityWebRequest)>();

        // No visible card shows it, or nobody waits for it any more: a later request reads it again.
        bool Unwanted(string path) =>
            !sprites.ContainsKey(path) &&
            (!pending.TryGetValue(path, out var waiting) || waiting.Count == 0 ||
             (!showing.Contains(path) && !setupCards.Contains(path)));

        void Drop(string path)
        {
            inFlight.Remove(path);
            pending.Remove(path);
        }

        // Returns how many finished loads were applied this frame. An unwanted load is dropped, and an unwanted
        // texture load is aborted while in flight.
        public int PumpAsync(out int skipped, int maxPerFrame = 4)
        {
            int processed = 0;
            skipped = 0;
            while (pixelRequests.TryDequeue(out var miss))
            {
                if (miss.gen != generation) continue;
                if (Unwanted(miss.key))
                {
                    Drop(miss.key);
                    skipped++;
                    continue;
                }
                var request = CardArtCache.RequestTexture(miss.path, true, out var error);
                if (request != null) pixelLoads.Add((miss.key, miss.path, request));
                else readyQueue.Enqueue(new LoadedBytes(generation, miss.key, null, error));
            }
            for (int i = 0; i < pixelLoads.Count; i++)
            {
                var (key, path, request) = pixelLoads[i];
                bool unwanted = Unwanted(key);
                if (!unwanted && (!request.isDone || processed >= maxPerFrame)) continue;
                pixelLoads.RemoveAt(i--);
                if (unwanted)
                {
                    request.Abort();
                    request.Dispose();
                    Drop(key);
                    skipped++;
                    continue;
                }
                processed++;
                var pixels = CardArtCache.TakePixels(request, path, out int width, out int height, CardId(key));
                if (pixels != null)
                {
                    BuildThumbnail(generation, key, path, pixels, width, height);
                    continue;
                }
                inFlight.Remove(key);
                sprites[key] = null;
                lastUsed[key] = ++useTick;
                FlushCallbacks(key, null);
            }
            for (int i = 0; i < textureLoads.Count; i++)
            {
                var (path, request) = textureLoads[i];
                bool unwanted = Unwanted(path);
                if (!unwanted && (!request.isDone || processed >= maxPerFrame)) continue;
                textureLoads.RemoveAt(i--);
                if (unwanted)
                {
                    request.Abort();
                    request.Dispose();
                    Drop(path);
                    skipped++;
                    continue;
                }
                processed++;
                inFlight.Remove(path);
                Sprite sprite = null;
                if (!sprites.TryGetValue(path, out sprite))
                {
                    if (request.result == UnityWebRequest.Result.Success)
                    {
                        var texture = DownloadHandlerTexture.GetContent(request);
                        if (texture != null)
                            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f);
                    }
                    else WarnLoad(path, request.error);
                    sprites[path] = sprite;
                }
                request.Dispose();
                lastUsed[path] = ++useTick;
                FlushCallbacks(path, sprite);
            }
            while (processed < maxPerFrame && readyQueue.TryDequeue(out var item))
            {
                if (item.generation != generation) continue;
                inFlight.Remove(item.path);
                if (Unwanted(item.path))
                {
                    pending.Remove(item.path);
                    skipped++;
                    continue;
                }
                processed++;
                Sprite sprite;
                if (sprites.TryGetValue(item.path, out var existing))
                {
                    sprite = existing;
                }
                else if (item.error != null || item.bytes == null)
                {
                    if (item.error != null) WarnLoad(item.path, item.error);
                    sprite = null;
                    sprites[item.path] = null;
                }
                else
                {
                    sprite = item.width > 0 ? UploadSprite(item.width, item.height, item.bytes)
                        : DecodeSprite(Path.GetFileName(item.path), item.path, item.bytes);
                    sprites[item.path] = sprite;
                }
                lastUsed[item.path] = ++useTick;
                FlushCallbacks(item.path, sprite);
            }
            return processed;
        }

        int CardId(string key) => pending.TryGetValue(key, out var callbacks) && callbacks.Count > 0 ? callbacks[0].id : 0;

        void WarnLoad(string key, string error) => Debug.LogWarning($"Card art {key} (card {CardId(key)}): {error}");

        void FlushCallbacks(string path, Sprite sprite)
        {
            if (!pending.TryGetValue(path, out var callbacks)) return;
            pending.Remove(path);
            for (int i = 0; i < callbacks.Count; i++)
                callbacks[i].callback?.Invoke(callbacks[i].id, sprite);
        }

        static Sprite LoadFromPath(string label, string path)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                return DecodeSprite(label, path, bytes);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Card art {label}: {ex.Message}");
                return null;
            }
        }

        // RGBA32 pixels decoded on a worker thread, bottom row first, as WebP.Texture2DExt writes them, followed by
        // their mip levels (CardArtCache.WithMipmaps). Card art is drawn far smaller than its files; without mips it aliases.
        static Sprite UploadSprite(int width, int height, byte[] pixels)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true);
            texture.LoadRawTextureData(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * .5f);
        }

        // The image files a card can show on a face: its OCG prints and ERA variants. For the import thumbnail pass
        // (CardArtCache.BuildCoroutine). Character stills are not included; their thumbnails are built on first draw.
        public void AddArtFiles(CardsDB.CardInfo card, HashSet<string> files)
        {
            if (card == null || card.id <= 0) return;
            foreach (int print in OcgPrints(card))
            {
                string image = PrintImage(print);
                if (image != null) files.Add(image);
            }
            foreach (var image in EraFiles(card)) files.Add(image);
        }

        static Sprite DecodeSprite(string label, string path, byte[] bytes)
        {
            Texture2D texture = null;
            try
            {
                if (path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                {
                    texture = WebP.Texture2DExt.CreateTexture2DFromWebP(bytes, false, false, out var error);
                    if (error != WebP.Error.Success) throw new InvalidDataException(error.ToString());
                }
                else
                {
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!texture.LoadImage(bytes, true)) throw new InvalidDataException(path);
                }
                return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    Vector2.one * .5f);
            }
            catch (Exception ex)
            {
                if (texture != null) Object.Destroy(texture);
                Debug.LogWarning($"Card art {label}: {ex.Message}");
                return null;
            }
        }

        static void Release(Sprite sprite)
        {
            if (sprite == null) return;
            Object.Destroy(sprite.texture);
            Object.Destroy(sprite);
        }

        public void Dispose()
        {
            generation++;
            pending.Clear();
            inFlight.Clear();
            foreach (var load in textureLoads)
            {
                load.request.Abort();
                load.request.Dispose();
            }
            textureLoads.Clear();
            foreach (var load in pixelLoads)
            {
                load.request.Abort();
                load.request.Dispose();
            }
            pixelLoads.Clear();
            while (pixelRequests.TryDequeue(out _)) { }
            while (readyQueue.TryDequeue(out _)) { }
            foreach (var sprite in sprites.Values) Release(sprite);
            foreach (var frame in frames.Values) Release(frame);
            if (starFace != null) Object.Destroy(starFace);
            if (heartFace != null) Object.Destroy(heartFace);
            starFace = heartFace = null;
            frames.Clear();
            ocgPrints.Clear();
            ocgOptions.Clear();
            modFolders.Clear();
            localFolders.Clear();
            printList = null;
            eraFiles.Clear();
            sprites.Clear();
            lastUsed.Clear();
            showing.Clear();
        }
    }
}
