using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MistEra.Duels
{
    /// <summary>
    /// Safe, dependency-free in-game importer for locally supplied MDPro3, Master Duel, and eraOCG2 art.
    /// Read-only on user-selected source folders; writes strictly inside Mods/Assetpacks/_DuelArt or _EraOCGArt.
    /// Skips card IDs that already have artwork in the destination and never deletes unrelated files.
    /// </summary>
    public static class DuelArtImporter
    {
        public const string KindMdpro3 = "mdpro3";
        public const string KindMasterDuel = "masterduel";
        public const string KindEraOcg = "eraocg";

        public const string FolderMdpro3 = "_DuelArt";
        public const string FolderEraOcg = "_EraOCGArt";

        const int MasterDuelJpgQuality = 92;

        static readonly string[] ImageExtensions = { ".png", ".jpg", ".webp" };
        static readonly string[] MdproCardExtensions = { ".jpg", ".png" };
        static readonly string[] MasterDuelRegions = { "tcg", "ocg" };
        static readonly uint[] Crc32Table = BuildCrc32Table();

        static readonly KeyValuePair<string, string>[] FrameNames =
        {
            new KeyValuePair<string, string>("Normal", "card_frame00"),
            new KeyValuePair<string, string>("Effect", "card_frame01"),
            new KeyValuePair<string, string>("Ritual", "card_frame02"),
            new KeyValuePair<string, string>("Fusion", "card_frame03"),
            new KeyValuePair<string, string>("Spell", "card_frame07"),
            new KeyValuePair<string, string>("Trap", "card_frame08"),
            new KeyValuePair<string, string>("Token", "card_frame09"),
            new KeyValuePair<string, string>("Synchro", "card_frame10"),
            new KeyValuePair<string, string>("Xyz", "card_frame12"),
            new KeyValuePair<string, string>("Pendulum", "card_frame14"),
            new KeyValuePair<string, string>("Link", "card_frame18"),
            new KeyValuePair<string, string>("Back", "DefaultProtector"),
        };

        static readonly Regex EraDuelFileRegex = new Regex(
            @"^(?<id>\d+)(?<suffix>_DUEL.*)?\.(?<ext>png|jpg|webp)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex MdproNumericImageRegex = new Regex(
            @"^(?<id>\d+)\.(?<ext>jpg|png)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex MdproNumericVideoRegex = new Regex(
            @"^(?<id>\d+)\.mp4$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex DigitsRegex = new Regex(@"\d+", RegexOptions.Compiled);

        public sealed class ImportResult
        {
            public bool Success;
            public string Error;
            public string DestinationPath;
            public int ImportedCount;
            public int SkippedCount;
            public int TotalFilesInDestination;
        }

        public static bool IsSupportedKind(string kind)
        {
            return string.Equals(kind, KindMdpro3, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, KindMasterDuel, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, KindEraOcg, StringComparison.OrdinalIgnoreCase);
        }

        public static string TargetFolderName(string kind)
        {
            if (string.Equals(kind, KindMdpro3, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, KindMasterDuel, StringComparison.OrdinalIgnoreCase))
                return FolderMdpro3;
            if (string.Equals(kind, KindEraOcg, StringComparison.OrdinalIgnoreCase)) return FolderEraOcg;
            return null;
        }

        /// <summary>
        /// Collects all OCG card passcodes (and alternate prints) present in the currently loaded DuelCatalog.
        /// Returns null when the catalog is not loaded.
        /// </summary>
        public static HashSet<int> CollectCatalogOcgCardIds()
        {
            var catalog = DuelCatalog.Current;
            if (catalog == null || catalog.AllCards == null || catalog.AllCards.Count == 0) return null;
            var ids = new HashSet<int>();
            var cards = catalog.AllCards;
            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                if (card == null) continue;
                if (card.ocgId > 0) ids.Add(card.ocgId);
                if (card.id > 0 && card.eraocgId == 0) ids.Add(card.id);
                if (card.alternateArt != null)
                {
                    for (int j = 0; j < card.alternateArt.Length; j++)
                        if (card.alternateArt[j] > 0) ids.Add(card.alternateArt[j]);
                }
            }
            return ids.Count > 0 ? ids : null;
        }

        /// <summary>
        /// Scans a destination Cards/ directory once and returns the set of numeric card IDs that already have a
        /// non-empty .jpg or .png image (used for O(1) cross-extractor skipping).
        /// </summary>
        public static HashSet<int> CollectExistingCardIds(string cardsDir)
        {
            var existing = new HashSet<int>();
            if (string.IsNullOrEmpty(cardsDir) || !Directory.Exists(cardsDir) || IsReparsePoint(cardsDir))
                return existing;
            foreach (var file in new DirectoryInfo(cardsDir).EnumerateFiles())
            {
                if (!IsSafeNonEmptyFile(file)) continue;
                var m = MdproNumericImageRegex.Match(file.Name);
                if (!m.Success) continue;
                if (int.TryParse(m.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0)
                    existing.Add(id);
            }
            return existing;
        }

        static HashSet<int> CollectExistingVideoIds(string cardsDir)
        {
            var existing = new HashSet<int>();
            if (string.IsNullOrEmpty(cardsDir) || !Directory.Exists(cardsDir) || IsReparsePoint(cardsDir))
                return existing;
            foreach (var file in new DirectoryInfo(cardsDir).EnumerateFiles("*.mp4"))
            {
                if (!IsSafeNonEmptyFile(file)) continue;
                var m = MdproNumericVideoRegex.Match(file.Name);
                if (!m.Success) continue;
                if (int.TryParse(m.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0)
                    existing.Add(id);
            }
            return existing;
        }

        static bool HasExistingFrame(string framesDir, string frameKey)
        {
            if (string.IsNullOrEmpty(framesDir) || !Directory.Exists(framesDir) || IsReparsePoint(framesDir))
                return false;
            for (int i = 0; i < ImageExtensions.Length; i++)
            {
                if (IsSafeNonEmptyFile(Path.Combine(framesDir, frameKey + ImageExtensions[i])))
                    return true;
            }
            return false;
        }

        public static string TargetPath(string assetPacksRoot, string kind)
        {
            string name = TargetFolderName(kind);
            if (string.IsNullOrEmpty(assetPacksRoot) || string.IsNullOrEmpty(name)) return null;
            return Path.GetFullPath(Path.Combine(assetPacksRoot, name));
        }

        public static int CountImportedFiles(string targetDir)
        {
            if (string.IsNullOrEmpty(targetDir) || !Directory.Exists(targetDir) || IsReparsePoint(targetDir))
                return 0;
            int count = 0;
            try
            {
                foreach (var _ in Directory.EnumerateFiles(targetDir, "*", SearchOption.AllDirectories))
                    count++;
            }
            catch (Exception)
            {
                return count;
            }
            return count;
        }

        public static ImportResult ImportMdpro3(
            string sourceRoot,
            string assetPacksRoot,
            IEnumerable<int> catalogCardIds = null,
            Action<int, int> onProgress = null)
        {
            var result = new ImportResult();
            if (!TryValidateSource(sourceRoot, out string srcFull, out string err))
            {
                result.Error = err;
                return result;
            }

            string destRoot = TargetPath(assetPacksRoot, KindMdpro3);
            result.DestinationPath = destRoot;
            if (!TryValidateDestinationRoot(assetPacksRoot, destRoot, out err))
            {
                result.Error = err;
                return result;
            }

            string artDir = Path.Combine(srcFull, "Picture", "Art");
            if (!Directory.Exists(artDir)) artDir = srcFull;
            if (!Directory.Exists(artDir) || IsReparsePoint(artDir))
            {
                result.Error = "Selected folder does not contain Picture/Art or card images.";
                return result;
            }

            HashSet<int> filterIds = null;
            if (catalogCardIds != null)
            {
                filterIds = new HashSet<int>();
                foreach (int id in catalogCardIds)
                    if (id > 0) filterIds.Add(id);
                if (filterIds.Count == 0)
                {
                    result.Error = "No card catalog IDs available to match.";
                    return result;
                }
            }

            string cardsDir = Path.Combine(destRoot, "Cards");
            string framesDir = Path.Combine(cardsDir, "Frames");
            var existingCards = CollectExistingCardIds(cardsDir);
            var existingVideos = CollectExistingVideoIds(cardsDir);
            var copies = new List<KeyValuePair<string, string>>();
            int preSkipped = 0;

            // Card still images: strictly numeric <id>.jpg / <id>.png (.jpg preferred over .png per id).
            // Any card ID that already has an image in _DuelArt/Cards/ (from MDPro3 or Master Duel) is skipped in O(1).
            var cardImages = new Dictionary<int, KeyValuePair<string, string>>();
            var skippedCardIds = new HashSet<int>();
            foreach (var file in new DirectoryInfo(artDir).EnumerateFiles())
            {
                if (!IsSafeNonEmptyFile(file)) continue;
                var m = MdproNumericImageRegex.Match(file.Name);
                if (!m.Success) continue;
                if (!int.TryParse(m.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0) continue;
                if (filterIds != null && !filterIds.Contains(id)) continue;
                if (existingCards.Contains(id))
                {
                    if (skippedCardIds.Add(id)) preSkipped++;
                    continue;
                }
                string ext = "." + m.Groups["ext"].Value.ToLowerInvariant();
                if (cardImages.TryGetValue(id, out var existing) && existing.Value == ".jpg") continue;
                cardImages[id] = new KeyValuePair<string, string>(file.FullName, ext);
            }
            foreach (var kv in cardImages)
            {
                string key = kv.Key.ToString(CultureInfo.InvariantCulture);
                copies.Add(new KeyValuePair<string, string>(kv.Value.Key, Path.Combine(cardsDir, key + kv.Value.Value)));
            }

            // MDPro3 animated card videos: strictly numeric <id>.mp4.
            string videoDir = Path.Combine(srcFull, "Video", "Art");
            if (Directory.Exists(videoDir) && !IsReparsePoint(videoDir))
            {
                foreach (var file in new DirectoryInfo(videoDir).EnumerateFiles("*.mp4"))
                {
                    if (!IsSafeNonEmptyFile(file)) continue;
                    var m = MdproNumericVideoRegex.Match(file.Name);
                    if (!m.Success) continue;
                    if (!int.TryParse(m.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0) continue;
                    if (filterIds != null && !filterIds.Contains(id)) continue;
                    if (existingVideos.Contains(id))
                    {
                        preSkipped++;
                        continue;
                    }
                    copies.Add(new KeyValuePair<string, string>(
                        file.FullName,
                        Path.Combine(cardsDir, id.ToString(CultureInfo.InvariantCulture) + ".mp4")));
                }
            }

            // Loose frames & card back
            string[] frameSources =
            {
                Path.Combine(srcFull, "Frames"),
                Path.Combine(srcFull, "Picture", "Frames"),
                srcFull
            };
            foreach (var pair in FrameNames)
            {
                bool alreadyPresent = HasExistingFrame(framesDir, pair.Key);
                bool found = false;
                foreach (string folder in frameSources)
                {
                    if (!Directory.Exists(folder) || IsReparsePoint(folder)) continue;
                    string[] stems = { pair.Key, pair.Value };
                    foreach (string stem in stems)
                    {
                        foreach (string ext in ImageExtensions)
                        {
                            string candidate = Path.Combine(folder, stem + ext);
                            if (IsSafeNonEmptyFile(candidate))
                            {
                                if (alreadyPresent) preSkipped++;
                                else copies.Add(new KeyValuePair<string, string>(candidate, Path.Combine(framesDir, pair.Key + ext)));
                                found = true;
                                break;
                            }
                        }
                        if (found) break;
                    }
                    if (found) break;
                }
            }

            if (copies.Count == 0 && preSkipped == 0)
            {
                result.Error = "No matching MDPro3 card images, videos, or frames found in the selected folder.";
                return result;
            }

            int copied = 0;
            int skipped = preSkipped;
            if (copies.Count > 0)
            {
                ExecuteCopies(destRoot, copies, onProgress, out copied, out int execSkipped);
                skipped += execSkipped;
            }
            result.Success = true;
            result.ImportedCount = copied;
            result.SkippedCount = skipped;
            result.TotalFilesInDestination = CountImportedFiles(destRoot);
            return result;
        }

        /// <summary>
        /// Main-thread helper that extracts the 12 allowlisted card frame and card back textures from MDPro3's
        /// Unity 6 texture_assets_all.bundle into Mods/Assetpacks/_DuelArt/Cards/Frames/*.png.
        /// Skips any frame already present (loose or previously extracted). Safe no-op if the bundle is absent.
        /// </summary>
        public static void ImportMdpro3BundledFrames(string sourceRoot, string assetPacksRoot, out int imported, out int skipped)
        {
            imported = 0;
            skipped = 0;
            if (!TryValidateSource(sourceRoot, out string srcFull, out _)) return;
            string destRoot = TargetPath(assetPacksRoot, KindMdpro3);
            if (!TryValidateDestinationRoot(assetPacksRoot, destRoot, out _)) return;

            string bundlePath = Path.Combine(srcFull, "MDPro3_Data", "StandaloneWindows64", "MDPro3", "texture_assets_all.bundle");
            if (!IsSafeNonEmptyFile(bundlePath)) return;

            string framesDir = Path.Combine(destRoot, "Cards", "Frames");
            var needed = new List<KeyValuePair<string, string>>();
            foreach (var pair in FrameNames)
            {
                bool exists = false;
                foreach (string ext in ImageExtensions)
                {
                    if (IsSafeNonEmptyFile(Path.Combine(framesDir, pair.Key + ext))) { exists = true; break; }
                }
                if (exists) skipped++;
                else needed.Add(pair);
            }
            if (needed.Count == 0) return;

            AssetBundle bundle = null;
            try
            {
                bundle = AssetBundle.LoadFromFile(bundlePath);
                if (bundle == null) return;

                // Map base asset name -> full asset path inside the bundle for fast lookup.
                var assetByStem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string[] allNames = bundle.GetAllAssetNames();
                for (int i = 0; i < allNames.Length; i++)
                {
                    string stem = Path.GetFileNameWithoutExtension(allNames[i]);
                    if (!string.IsNullOrEmpty(stem) && !assetByStem.ContainsKey(stem))
                        assetByStem[stem] = allNames[i];
                }

                Directory.CreateDirectory(framesDir);
                if (IsReparsePoint(framesDir)) return;

                foreach (var pair in needed)
                {
                    string assetPath = assetByStem.TryGetValue(pair.Value, out string full) ? full : pair.Value;
                    Texture2D tex = bundle.LoadAsset<Texture2D>(assetPath);
                    if (tex == null) continue;
                    byte[] png = EncodeTextureToPng(tex);
                    if (png == null || png.Length == 0) continue;

                    string dst = Path.GetFullPath(Path.Combine(framesDir, pair.Key + ".png"));
                    if (!IsInsideRoot(destRoot, dst)) continue;
                    if (File.Exists(dst) && IsReparsePoint(dst)) continue;
                    File.WriteAllBytes(dst, png);
                    imported++;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"MDPro3 bundled frame import skipped: {e.Message}");
            }
            finally
            {
                if (bundle != null) bundle.Unload(true);
            }
        }

        static byte[] EncodeTextureToPng(Texture2D source) => EncodeTexture(source, asJpg: false, jpgQuality: 0);

        static byte[] EncodeTextureToJpg(Texture2D source, int quality) => EncodeTexture(source, asJpg: true, jpgQuality: quality);

        static byte[] EncodeTexture(Texture2D source, bool asJpg, int jpgQuality)
        {
            if (source == null || source.width <= 0 || source.height <= 0) return null;
            RenderTexture rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            Texture2D readable = null;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                readable = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, false);
                readable.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                readable.Apply(false, false);
                return asJpg ? readable.EncodeToJPG(jpgQuality) : readable.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                if (readable != null) UnityEngine.Object.DestroyImmediate(readable);
            }
        }

        public readonly struct MasterDuelBundleItem
        {
            public readonly int Passcode;
            public readonly int Cid;
            public readonly string BundlePath;
            public readonly string DestinationPath;

            public MasterDuelBundleItem(int passcode, int cid, string bundlePath, string destinationPath)
            {
                Passcode = passcode;
                Cid = cid;
                BundlePath = bundlePath;
                DestinationPath = destinationPath;
            }
        }

        public sealed class MasterDuelPlan
        {
            public bool Success;
            public string Error;
            public string DestinationPath;
            public int SkippedCount;
            public List<MasterDuelBundleItem> Items = new List<MasterDuelBundleItem>();
        }

        /// <summary>
        /// Step-able main-thread extractor for Master Duel AssetBundles.
        /// Call Step() once per frame from Update() so UI stays responsive while decoding textures.
        /// </summary>
        public sealed class MasterDuelImportSession
        {
            readonly string destRoot;
            readonly string cardsDir;
            readonly List<MasterDuelBundleItem> items;
            int index;

            public int Done => index;
            public int Total => items.Count;
            public int ImportedCount { get; private set; }
            public int SkippedCount { get; private set; }
            public bool IsComplete => index >= items.Count;

            internal MasterDuelImportSession(MasterDuelPlan plan)
            {
                destRoot = Path.GetFullPath(plan.DestinationPath);
                cardsDir = Path.Combine(destRoot, "Cards");
                items = plan.Items ?? new List<MasterDuelBundleItem>();
                SkippedCount = plan.SkippedCount;
                if (items.Count > 0)
                {
                    Directory.CreateDirectory(cardsDir);
                    if (IsReparsePoint(cardsDir))
                        throw new InvalidOperationException("Refusing to write through a linked folder: " + cardsDir);
                }
            }

            public void Step(int maxItemsPerStep = 6)
            {
                if (maxItemsPerStep < 1) maxItemsPerStep = 1;
                int limit = Math.Min(items.Count, index + maxItemsPerStep);
                while (index < limit)
                {
                    var item = items[index++];
                    if (ExtractSingleMasterDuelCard(destRoot, item))
                        ImportedCount++;
                    else
                        SkippedCount++;
                }
            }

            public ImportResult BuildResult()
            {
                var res = new ImportResult
                {
                    DestinationPath = destRoot,
                    ImportedCount = ImportedCount,
                    SkippedCount = SkippedCount,
                    TotalFilesInDestination = CountImportedFiles(destRoot)
                };
                if (ImportedCount > 0 || SkippedCount > 0)
                {
                    res.Success = true;
                }
                else
                {
                    res.Success = false;
                    res.Error = "No Master Duel card textures could be extracted from the selected folder.";
                }
                return res;
            }
        }

        public static string ComputeCrc32Hex(string text)
        {
            if (string.IsNullOrEmpty(text)) return "00000000";
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < bytes.Length; i++)
                crc = (crc >> 8) ^ Crc32Table[(crc ^ bytes[i]) & 0xFFu];
            crc ^= 0xFFFFFFFFu;
            return crc.ToString("x8", CultureInfo.InvariantCulture);
        }

        public static string MasterDuelIllustHash(string region, int cid)
        {
            return ComputeCrc32Hex("Card/Images/Illust/" + region + "/" + cid.ToString(CultureInfo.InvariantCulture));
        }

        public static Dictionary<int, int> LoadPasscodeToCidMap(string cidMapPath)
        {
            var map = new Dictionary<int, int>();
            if (string.IsNullOrEmpty(cidMapPath) || !File.Exists(cidMapPath) || IsReparsePoint(cidMapPath))
                return map;
            var root = JObject.Parse(File.ReadAllText(cidMapPath));
            var obj = root["passcodeToCid"] as JObject ?? root;
            foreach (var prop in obj.Properties())
            {
                if (int.TryParse(prop.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int passcode) &&
                    passcode > 0 &&
                    prop.Value.Type == JTokenType.Integer)
                {
                    int cid = (int)prop.Value;
                    if (cid > 0) map[passcode] = cid;
                }
            }
            return map;
        }

        public static List<string> FindMasterDuelBundleRoots(string sourceRoot)
        {
            var roots = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void TryAdd(string dir)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || IsReparsePoint(dir)) return;
                string full = Path.GetFullPath(dir);
                if (seen.Add(full)) roots.Add(full);
            }

            if (!TryValidateSource(sourceRoot, out string srcFull, out _)) return roots;

            // Standard Master Duel install root:
            //   LocalData/<account>/0000
            //   masterduel_Data/StreamingAssets/AssetBundle
            string localData = Path.Combine(srcFull, "LocalData");
            if (Directory.Exists(localData) && !IsReparsePoint(localData))
            {
                foreach (var accountDir in new DirectoryInfo(localData).EnumerateDirectories())
                {
                    if ((accountDir.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    TryAdd(Path.Combine(accountDir.FullName, "0000"));
                }
            }
            TryAdd(Path.Combine(srcFull, "masterduel_Data", "StreamingAssets", "AssetBundle"));

            // Also allow selecting LocalData, LocalData/<account>, 0000, or StreamingAssets/AssetBundle directly.
            TryAdd(Path.Combine(srcFull, "0000"));
            if (roots.Count == 0)
            {
                foreach (var sub in new DirectoryInfo(srcFull).EnumerateDirectories())
                {
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    string nested = Path.Combine(sub.FullName, "0000");
                    if (Directory.Exists(nested) && !IsReparsePoint(nested))
                        TryAdd(nested);
                }
            }
            if (roots.Count == 0 && LooksLikeHashedBundleRoot(srcFull))
                TryAdd(srcFull);

            return roots;
        }

        static bool LooksLikeHashedBundleRoot(string dir)
        {
            int hexDirs = 0;
            foreach (var sub in new DirectoryInfo(dir).EnumerateDirectories())
            {
                if (sub.Name.Length == 2 && IsHexByte(sub.Name))
                {
                    hexDirs++;
                    if (hexDirs >= 4) return true;
                }
            }
            return false;
        }

        static bool IsHexByte(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        /// <summary>
        /// Plans a Master Duel card art import on any thread without touching Unity APIs.
        /// Skips any catalog card ID already present in Mods/Assetpacks/_DuelArt/Cards/ in O(1).
        /// </summary>
        public static MasterDuelPlan PlanMasterDuelImport(
            string sourceRoot,
            string assetPacksRoot,
            IEnumerable<int> catalogCardIds,
            string cidMapPath)
        {
            var plan = new MasterDuelPlan();
            if (!TryValidateSource(sourceRoot, out string srcFull, out string err))
            {
                plan.Error = err;
                return plan;
            }

            string destRoot = TargetPath(assetPacksRoot, KindMasterDuel);
            plan.DestinationPath = destRoot;
            if (!TryValidateDestinationRoot(assetPacksRoot, destRoot, out err))
            {
                plan.Error = err;
                return plan;
            }

            var bundleRoots = FindMasterDuelBundleRoots(srcFull);
            if (bundleRoots.Count == 0)
            {
                plan.Error = "Selected folder does not contain Master Duel AssetBundles (LocalData/*/0000 or masterduel_Data/StreamingAssets/AssetBundle).";
                return plan;
            }

            var cidMap = LoadPasscodeToCidMap(cidMapPath);
            if (cidMap.Count == 0)
            {
                plan.Error = "Missing or empty Data/OcgCards/cid_map.json.";
                return plan;
            }

            var targetIds = new SortedSet<int>();
            if (catalogCardIds != null)
            {
                foreach (int id in catalogCardIds)
                    if (id > 0) targetIds.Add(id);
            }
            if (targetIds.Count == 0)
            {
                plan.Error = "No card catalog IDs available to match.";
                return plan;
            }

            string cardsDir = Path.Combine(destRoot, "Cards");
            var existingCards = CollectExistingCardIds(cardsDir);
            int skipped = 0;

            foreach (int passcode in targetIds)
            {
                if (existingCards.Contains(passcode))
                {
                    skipped++;
                    continue;
                }
                if (!cidMap.TryGetValue(passcode, out int cid) || cid <= 0) continue;

                string bundlePath = FindMasterDuelCardBundle(bundleRoots, cid);
                if (bundlePath == null) continue;

                string dst = Path.GetFullPath(Path.Combine(cardsDir, passcode.ToString(CultureInfo.InvariantCulture) + ".jpg"));
                if (!IsInsideRoot(destRoot, dst)) continue;
                plan.Items.Add(new MasterDuelBundleItem(passcode, cid, bundlePath, dst));
            }

            plan.SkippedCount = skipped;
            if (plan.Items.Count == 0 && skipped == 0)
            {
                plan.Error = "No matching Master Duel card bundles found in the selected folder.";
                return plan;
            }

            plan.Success = true;
            return plan;
        }

        public static MasterDuelImportSession StartMasterDuelSession(MasterDuelPlan plan)
        {
            if (plan == null || !plan.Success)
                throw new InvalidOperationException(plan?.Error ?? "Invalid Master Duel import plan.");
            return new MasterDuelImportSession(plan);
        }

        static string FindMasterDuelCardBundle(List<string> bundleRoots, int cid)
        {
            for (int r = 0; r < MasterDuelRegions.Length; r++)
            {
                string hash = MasterDuelIllustHash(MasterDuelRegions[r], cid);
                string prefix = hash.Substring(0, 2);
                for (int i = 0; i < bundleRoots.Count; i++)
                {
                    string candidate = Path.Combine(bundleRoots[i], prefix, hash);
                    if (IsSafeNonEmptyFile(candidate))
                        return candidate;
                }
            }
            return null;
        }

        static bool ExtractSingleMasterDuelCard(string destRoot, MasterDuelBundleItem item)
        {
            if (!IsInsideRoot(destRoot, item.DestinationPath)) return false;
            if (File.Exists(item.DestinationPath) && IsReparsePoint(item.DestinationPath)) return false;

            AssetBundle bundle = null;
            try
            {
                bundle = AssetBundle.LoadFromFile(item.BundlePath);
                if (bundle == null) return false;

                Texture2D tex = null;
                string[] names = bundle.GetAllAssetNames();
                for (int i = 0; i < names.Length; i++)
                {
                    tex = bundle.LoadAsset<Texture2D>(names[i]);
                    if (tex != null) break;
                }
                if (tex == null) return false;

                byte[] jpg = EncodeTextureToJpg(tex, MasterDuelJpgQuality);
                if (jpg == null || jpg.Length == 0) return false;

                File.WriteAllBytes(item.DestinationPath, jpg);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Master Duel card {item.Passcode} (CID {item.Cid}) import skipped: {e.Message}");
                return false;
            }
            finally
            {
                if (bundle != null) bundle.Unload(true);
            }
        }

        static uint[] BuildCrc32Table()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                    c = (c & 1u) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                table[i] = c;
            }
            return table;
        }

        public static ImportResult ImportEraOcg(
            string sourceRoot,
            string assetPacksRoot,
            string rulesJsonPath,
            Action<int, int> onProgress = null)
        {
            var result = new ImportResult();
            if (!TryValidateSource(sourceRoot, out string srcFull, out string err))
            {
                result.Error = err;
                return result;
            }

            string destRoot = TargetPath(assetPacksRoot, KindEraOcg);
            result.DestinationPath = destRoot;
            if (!TryValidateDestinationRoot(assetPacksRoot, destRoot, out err))
            {
                result.Error = err;
                return result;
            }

            string duelDir = Path.Combine(srcFull, "resources", "DUEL");
            if (!Directory.Exists(duelDir)) duelDir = srcFull;
            if (!Directory.Exists(duelDir) || IsReparsePoint(duelDir))
            {
                result.Error = "Selected folder does not contain resources/DUEL or eraOCG2 card images.";
                return result;
            }

            var copies = new List<KeyValuePair<string, string>>();
            var hashCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 1. Card art: <id>_DUEL*.{png,jpg,webp} -> EraCards/<id>[_<n>].<ext>
            var duelGroups = new SortedDictionary<int, List<EraDuelCandidate>>();
            foreach (var file in new DirectoryInfo(duelDir).EnumerateFiles())
            {
                if (!IsSafeNonEmptyFile(file)) continue;
                var m = EraDuelFileRegex.Match(file.Name);
                if (!m.Success) continue;
                if (!int.TryParse(m.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id)) continue;
                if (!duelGroups.TryGetValue(id, out var list))
                    duelGroups[id] = list = new List<EraDuelCandidate>();
                list.Add(new EraDuelCandidate
                {
                    FullPath = file.FullName,
                    FileName = file.Name,
                    Suffix = m.Groups["suffix"].Value,
                    Ext = m.Groups["ext"].Value.ToLowerInvariant()
                });
            }

            string eraCardsDir = Path.Combine(destRoot, "EraCards");
            foreach (var kv in duelGroups)
            {
                int number = kv.Key;
                var list = kv.Value;
                EraDuelCandidate main = null;
                for (int i = 0; i < list.Count; i++)
                    if (string.Equals(list[i].Suffix, "_DUEL", StringComparison.OrdinalIgnoreCase)) { main = list[i]; break; }
                if (main == null)
                {
                    for (int i = 0; i < list.Count; i++)
                        if (list[i].Suffix.Length == 0) { main = list[i]; break; }
                }

                var ordered = new List<EraDuelCandidate>(list.Count);
                if (main != null) ordered.Add(main);
                var others = new List<EraDuelCandidate>(list.Count);
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != main) others.Add(list[i]);
                others.Sort((a, b) =>
                {
                    int cmp = string.CompareOrdinal(NaturalSortKey(a.Suffix), NaturalSortKey(b.Suffix));
                    return cmp != 0 ? cmp : string.CompareOrdinal(a.FileName, b.FileName);
                });
                ordered.AddRange(others);

                if (ordered.Count > 1)
                {
                    var seenHashes = new HashSet<string>(StringComparer.Ordinal);
                    var unique = new List<EraDuelCandidate>(ordered.Count);
                    for (int i = 0; i < ordered.Count; i++)
                        if (seenHashes.Add(GetSha256(ordered[i].FullPath, hashCache)))
                            unique.Add(ordered[i]);
                    ordered = unique;
                }

                for (int i = 0; i < ordered.Count; i++)
                {
                    string stem = i == 0
                        ? number.ToString(CultureInfo.InvariantCulture)
                        : number.ToString(CultureInfo.InvariantCulture) + "_" + i.ToString(CultureInfo.InvariantCulture);
                    copies.Add(new KeyValuePair<string, string>(
                        ordered[i].FullPath,
                        Path.Combine(eraCardsDir, stem + "." + ordered[i].Ext)));
                }
            }

            // 2. Character art (driven by EraOCGArtRules.json)
            if (!string.IsNullOrEmpty(rulesJsonPath) && File.Exists(rulesJsonPath) && !IsReparsePoint(rulesJsonPath))
            {
                string resourcesDir = Path.Combine(srcFull, "resources");
                if (!Directory.Exists(resourcesDir)) resourcesDir = Directory.GetParent(duelDir)?.FullName;
                if (!string.IsNullOrEmpty(resourcesDir) && Directory.Exists(resourcesDir) && !IsReparsePoint(resourcesDir))
                    PlanEraCharacterArt(resourcesDir, destRoot, rulesJsonPath, duelGroups.Keys, hashCache, copies);
            }

            if (copies.Count == 0)
            {
                result.Error = "No matching eraOCG2 card or character images found in the selected folder.";
                return result;
            }

            ExecuteCopies(destRoot, copies, onProgress, out int copied, out int skipped);
            result.Success = true;
            result.ImportedCount = copied;
            result.SkippedCount = skipped;
            result.TotalFilesInDestination = CountImportedFiles(destRoot);
            return result;
        }

        static void PlanEraCharacterArt(
            string resourcesDir,
            string destRoot,
            string rulesJsonPath,
            IEnumerable<int> duelCardNumbers,
            Dictionary<string, string> hashCache,
            List<KeyValuePair<string, string>> copies)
        {
            var root = JObject.Parse(File.ReadAllText(rulesJsonPath));
            var aliasOf = new Dictionary<int, int>();
            if (root["aliases"] is JObject aliasObj)
            {
                foreach (var prop in aliasObj.Properties())
                {
                    if (int.TryParse(prop.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int from) &&
                        prop.Value.Type == JTokenType.Integer)
                        aliasOf[from] = (int)prop.Value;
                }
            }

            int GetCharacter(int num) => aliasOf.TryGetValue(num, out int mapped) ? mapped : num;

            var defaultFrom = ReadStringList(root["defaultFrom"]);
            var iconObj = root["icon"] as JObject;
            var iconFrom = iconObj != null ? ReadStringList(iconObj["from"]) : new List<string>();
            string iconCode = iconObj?["code"]?.ToString() ?? "";
            string iconTo = iconObj?["to"]?.ToString() ?? "";
            string unhandledTo = root["unhandledTo"]?.ToString() ?? "";

            const string suffixPattern = @"(?<suffix>(?:[ _]?\(?\d+\)?)?)\.(?<ext>webp|png|jpg)$";

            var rules = new List<EraRule>();
            if (root["rules"] is JArray rulesArr)
            {
                foreach (var item in rulesArr)
                {
                    if (!(item is JObject obj)) continue;
                    string code = obj["code"]?.ToString();
                    if (string.IsNullOrEmpty(code)) continue;
                    var targets = ReadStringList(obj["to"]);
                    if (targets.Count == 0) continue;
                    var from = obj["from"] != null ? ReadStringList(obj["from"]) : null;
                    rules.Add(new EraRule
                    {
                        Code = code,
                        From = from,
                        Targets = targets,
                        Regex = new Regex(@"^(?<num>\d+)_" + Regex.Escape(code) + suffixPattern, RegexOptions.IgnoreCase | RegexOptions.Compiled)
                    });
                }
            }

            // Pre-index aliases by target character so lookup is O(1) instead of scanning aliasOf per character.
            var aliasesForChar = new Dictionary<int, List<int>>();
            foreach (var kv in aliasOf)
            {
                if (!aliasesForChar.TryGetValue(kv.Value, out var list))
                    aliasesForChar[kv.Value] = list = new List<int>();
                list.Add(kv.Key);
            }

            var characters = new SortedSet<int>();
            foreach (int num in duelCardNumbers) characters.Add(GetCharacter(num));
            foreach (string pattern in defaultFrom)
            {
                string parentRel = Path.GetDirectoryName(pattern);
                if (string.IsNullOrEmpty(parentRel)) continue;
                string parentFull = Path.Combine(resourcesDir, parentRel);
                if (!Directory.Exists(parentFull) || IsReparsePoint(parentFull)) continue;
                foreach (var dir in new DirectoryInfo(parentFull).EnumerateDirectories())
                {
                    if (int.TryParse(dir.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                        characters.Add(GetCharacter(id));
                }
            }

            // Pre-index CHARA / FACE icon folders ONCE by character ID (avoids O(characters * files) disk re-scans).
            var facesByCharacter = new Dictionary<int, List<FileInfo>>();
            if (!string.IsNullOrEmpty(iconCode))
            {
                var iconScanRegex = new Regex(@"^(\d+)_" + Regex.Escape(iconCode), RegexOptions.IgnoreCase | RegexOptions.Compiled);
                foreach (string rel in iconFrom)
                {
                    foreach (var img in EnumerateSafeImages(Path.Combine(resourcesDir, rel), false))
                    {
                        var m = iconScanRegex.Match(img.Name);
                        if (!m.Success) continue;
                        if (!int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id)) continue;
                        int ch = GetCharacter(id);
                        characters.Add(ch);
                        if (!facesByCharacter.TryGetValue(ch, out var list))
                            facesByCharacter[ch] = list = new List<FileInfo>();
                        list.Add(img);
                    }
                }
            }

            foreach (int n in characters)
            {
                var sourceNumbers = new List<int> { n };
                if (aliasesForChar.TryGetValue(n, out var mappedAliases))
                    sourceNumbers.AddRange(mappedAliases);
                var sourceNumberSet = new HashSet<int>(sourceNumbers);

                var defaultDirs = new List<string>();
                var defaultFiles = new List<FileInfo>();
                foreach (int s in sourceNumbers)
                {
                    foreach (string pat in defaultFrom)
                    {
                        string dir = Path.Combine(resourcesDir, ExpandRulePath(pat, s));
                        defaultDirs.Add(dir);
                        defaultFiles.AddRange(EnumerateSafeImages(dir, true));
                    }
                }

                var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var groups = new Dictionary<string, List<EraCharCandidate>>(StringComparer.OrdinalIgnoreCase);
                var groupOrder = new List<string>();

                for (int r = 0; r < rules.Count; r++)
                {
                    var rule = rules[r];
                    var ruleFiles = defaultFiles;
                    if (rule.From != null)
                    {
                        ruleFiles = new List<FileInfo>();
                        var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string pat in rule.From)
                        {
                            foreach (int s in sourceNumbers)
                            {
                                string dir = Path.Combine(resourcesDir, ExpandRulePath(pat, s));
                                if (seenDirs.Add(dir)) ruleFiles.AddRange(EnumerateSafeImages(dir, false));
                            }
                        }
                    }

                    if (ruleFiles.Count == 0) continue;
                    var rx = rule.Regex;
                    foreach (var file in ruleFiles)
                    {
                        if (matched.Contains(file.FullName)) continue;
                        var m = rx.Match(file.Name);
                        if (!m.Success) continue;
                        if (!int.TryParse(m.Groups["num"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int srcNum)) continue;
                        if (!sourceNumberSet.Contains(srcNum)) continue;
                        matched.Add(file.FullName);
                        int srcIdx = sourceNumbers.IndexOf(srcNum);
                        string suffix = m.Groups["suffix"].Value;
                        string ext = m.Groups["ext"].Value.ToLowerInvariant();
                        foreach (string targetPat in rule.Targets)
                        {
                            string to = ExpandRulePath(targetPat, n);
                            if (!groups.TryGetValue(to, out var list))
                            {
                                groups[to] = list = new List<EraCharCandidate>();
                                groupOrder.Add(to);
                            }
                            list.Add(new EraCharCandidate
                            {
                                FullPath = file.FullName,
                                FileName = file.Name,
                                RuleIndex = r,
                                SourceIndex = srcIdx,
                                Suffix = suffix,
                                Ext = ext
                            });
                        }
                    }
                }

                foreach (string to in groupOrder)
                {
                    var list = groups[to];
                    list.Sort((a, b) =>
                    {
                        int c = a.RuleIndex.CompareTo(b.RuleIndex);
                        if (c != 0) return c;
                        c = a.SourceIndex.CompareTo(b.SourceIndex);
                        if (c != 0) return c;
                        c = string.CompareOrdinal(NaturalSortKey(a.Suffix), NaturalSortKey(b.Suffix));
                        return c != 0 ? c : string.CompareOrdinal(a.FileName, b.FileName);
                    });

                    if (list.Count > 1)
                    {
                        var seenHashes = new HashSet<string>(StringComparer.Ordinal);
                        var unique = new List<EraCharCandidate>(list.Count);
                        for (int i = 0; i < list.Count; i++)
                            if (seenHashes.Add(GetSha256(list[i].FullPath, hashCache)))
                                unique.Add(list[i]);
                        list = unique;
                    }

                    for (int k = 0; k < list.Count; k++)
                    {
                        string dst = Path.GetFullPath(Path.Combine(destRoot, $"{to}_{k + 1}.{list[k].Ext}"));
                        if (IsInsideRoot(destRoot, dst))
                            copies.Add(new KeyValuePair<string, string>(list[k].FullPath, dst));
                    }
                }

                // Icon: <n>_FACE (served from pre-indexed facesByCharacter)
                if (!string.IsNullOrEmpty(iconCode) && !string.IsNullOrEmpty(iconTo) &&
                    facesByCharacter.TryGetValue(n, out var faces) && faces.Count > 0)
                {
                    FileInfo mainFace = null;
                    foreach (int s in sourceNumbers)
                    {
                        string expectedStem = s.ToString(CultureInfo.InvariantCulture) + "_" + iconCode;
                        for (int i = 0; i < faces.Count; i++)
                        {
                            if (string.Equals(Path.GetFileNameWithoutExtension(faces[i].Name), expectedStem, StringComparison.OrdinalIgnoreCase))
                            {
                                mainFace = faces[i];
                                break;
                            }
                        }
                        if (mainFace != null) break;
                    }

                    if (mainFace != null)
                    {
                        string dst = Path.GetFullPath(Path.Combine(destRoot,
                            ExpandRulePath(iconTo, n) + mainFace.Extension.ToLowerInvariant()));
                        if (IsInsideRoot(destRoot, dst))
                            copies.Add(new KeyValuePair<string, string>(mainFace.FullName, dst));
                    }

                    if (!string.IsNullOrEmpty(unhandledTo))
                    {
                        string unhandledRoot = Path.Combine(destRoot, ExpandRulePath(unhandledTo, n));
                        foreach (var face in faces)
                        {
                            if (face == mainFace) continue;
                            string parentName = face.Directory?.Name ?? "";
                            string dst = Path.GetFullPath(Path.Combine(unhandledRoot, parentName, face.Name));
                            if (IsInsideRoot(destRoot, dst))
                                copies.Add(new KeyValuePair<string, string>(face.FullName, dst));
                        }
                    }
                }

                // Unhandled character images
                if (!string.IsNullOrEmpty(unhandledTo))
                {
                    string unhandledRoot = Path.Combine(destRoot, ExpandRulePath(unhandledTo, n));
                    foreach (var file in defaultFiles)
                    {
                        if (matched.Contains(file.FullName)) continue;
                        string rel = file.Name;
                        foreach (string baseDir in defaultDirs)
                        {
                            string baseFull = Path.GetFullPath(baseDir);
                            if (!baseFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                                baseFull += Path.DirectorySeparatorChar;
                            if (file.FullName.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase))
                            {
                                rel = file.FullName.Substring(baseFull.Length);
                                break;
                            }
                        }
                        string dst = Path.GetFullPath(Path.Combine(unhandledRoot, rel));
                        if (IsInsideRoot(destRoot, dst))
                            copies.Add(new KeyValuePair<string, string>(file.FullName, dst));
                    }
                }
            }
        }

        static void ExecuteCopies(string destRoot, List<KeyValuePair<string, string>> copies, Action<int, int> onProgress, out int copied, out int skipped)
        {
            copied = 0;
            skipped = 0;
            string rootFull = Path.GetFullPath(destRoot);
            Directory.CreateDirectory(rootFull);
            var createdDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { rootFull };
            int total = copies.Count;
            for (int i = 0; i < total; i++)
            {
                string src = copies[i].Key;
                string dst = Path.GetFullPath(copies[i].Value);
                if (!IsInsideRoot(rootFull, dst))
                    throw new InvalidOperationException("Refusing to write outside target asset pack folder: " + dst);
                string parent = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(parent) && createdDirs.Add(parent))
                {
                    Directory.CreateDirectory(parent);
                    if (IsReparsePoint(parent))
                        throw new InvalidOperationException("Refusing to write through a linked folder: " + parent);
                }
                var dstInfo = new FileInfo(dst);
                if (dstInfo.Exists)
                {
                    if ((dstInfo.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidOperationException("Refusing to overwrite a linked file: " + dst);
                    var srcInfo = new FileInfo(src);
                    if (srcInfo.Exists && dstInfo.Length == srcInfo.Length)
                    {
                        skipped++;
                        if (onProgress != null && (i == total - 1 || (i & 63) == 0))
                            onProgress(i + 1, total);
                        continue;
                    }
                }
                File.Copy(src, dst, overwrite: true);
                copied++;
                if (onProgress != null && (i == total - 1 || (i & 31) == 0))
                    onProgress(i + 1, total);
            }
        }

        static bool TryValidateSource(string sourceRoot, out string fullPath, out string error)
        {
            fullPath = null;
            error = null;
            if (string.IsNullOrWhiteSpace(sourceRoot))
            {
                error = "No source folder selected.";
                return false;
            }
            try { fullPath = Path.GetFullPath(sourceRoot); }
            catch (Exception e) { error = "Invalid source path: " + e.Message; return false; }
            if (!Directory.Exists(fullPath))
            {
                error = "Selected folder does not exist.";
                return false;
            }
            if (IsReparsePoint(fullPath))
            {
                error = "Refusing to read from a linked/reparse-point folder.";
                return false;
            }
            return true;
        }

        static bool TryValidateDestinationRoot(string assetPacksRoot, string destRoot, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(assetPacksRoot) || string.IsNullOrWhiteSpace(destRoot))
            {
                error = "Invalid destination folder.";
                return false;
            }
            string packsFull = Path.GetFullPath(assetPacksRoot);
            if (!IsInsideRoot(packsFull, destRoot))
            {
                error = "Destination escapes Mods/Assetpacks.";
                return false;
            }
            if (Directory.Exists(packsFull) && IsReparsePoint(packsFull))
            {
                error = "Refusing to write through a linked Mods/Assetpacks folder.";
                return false;
            }
            if (Directory.Exists(destRoot) && IsReparsePoint(destRoot))
            {
                error = "Refusing to write through a linked destination folder.";
                return false;
            }
            return true;
        }

        static bool IsInsideRoot(string rootFull, string candidateFull)
        {
            string normRoot = Path.GetFullPath(rootFull).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string normCand = Path.GetFullPath(candidateFull);
            return normCand.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase);
        }

        static bool IsReparsePoint(string path)
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path)) return false;
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception)
            {
                return true;
            }
        }

        static bool IsSafeNonEmptyFile(string path)
        {
            if (!File.Exists(path)) return false;
            return IsSafeNonEmptyFile(new FileInfo(path));
        }

        static bool IsSafeNonEmptyFile(FileInfo file)
        {
            return file.Exists && file.Length > 0 && (file.Attributes & FileAttributes.ReparsePoint) == 0;
        }

        static List<FileInfo> EnumerateSafeImages(string dir, bool recurse)
        {
            var list = new List<FileInfo>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || IsReparsePoint(dir)) return list;
            var option = recurse ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*", option))
            {
                if (!IsSafeNonEmptyFile(file)) continue;
                string ext = file.Extension;
                bool ok = false;
                for (int i = 0; i < ImageExtensions.Length; i++)
                    if (string.Equals(ext, ImageExtensions[i], StringComparison.OrdinalIgnoreCase)) { ok = true; break; }
                if (ok) list.Add(file);
            }
            return list;
        }

        static string GetSha256(string path, Dictionary<string, string> cache)
        {
            if (cache.TryGetValue(path, out string cached)) return cached;
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                string hex = BitConverter.ToString(hash).Replace("-", "");
                cache[path] = hex;
                return hex;
            }
        }

        static string NaturalSortKey(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return DigitsRegex.Replace(value.ToLowerInvariant(), m => m.Value.PadLeft(10, '0'));
        }

        static string ExpandRulePath(string path, int number)
        {
            return path.Replace("{n}", number.ToString(CultureInfo.InvariantCulture));
        }

        static List<string> ReadStringList(JToken token)
        {
            var list = new List<string>();
            if (token == null) return list;
            if (token.Type == JTokenType.String)
            {
                string s = token.ToString();
                if (!string.IsNullOrEmpty(s)) list.Add(s);
            }
            else if (token is JArray arr)
            {
                foreach (var item in arr)
                {
                    if (item.Type == JTokenType.String)
                    {
                        string s = item.ToString();
                        if (!string.IsNullOrEmpty(s)) list.Add(s);
                    }
                }
            }
            return list;
        }

        sealed class EraDuelCandidate
        {
            public string FullPath;
            public string FileName;
            public string Suffix;
            public string Ext;
        }

        sealed class EraCharCandidate
        {
            public string FullPath;
            public string FileName;
            public int RuleIndex;
            public int SourceIndex;
            public string Suffix;
            public string Ext;
        }

        sealed class EraRule
        {
            public string Code;
            public List<string> From;
            public List<string> Targets;
            public Regex Regex;
        }
    }
}
