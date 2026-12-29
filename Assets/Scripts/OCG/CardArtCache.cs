using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace MistEra.Duels
{
    // Card art thumbnails for card faces drawn small (tiles): each image downscaled to fit ThumbSize, with its mip chain,
    // stored as raw RGBA32 in <game folder>/TexCache/Cards/<path hash>.texcache. Reading one skips the source
    // decode. Every image format goes through the same cache; only the decoder differs (libwebp on a worker for WebP,
    // UnityWebRequestTexture for everything else). Import refreshes OCG and ERA thumbnails, and a
    // draw that misses (such as a character still shown as card art) builds the same file. A thumbnail is rebuilt when its source's size or write time
    // changes. Nothing is ever written next to the sources (a linked MDPro3 install stays untouched). When the game folder
    // is not writable, nothing is cached and thumbnails are built in memory as they are drawn.
    internal static class CardArtCache
    {
        public const int ThumbSize = 256;
        const int Magic = 0x31424854; // "THB1"
        static bool initialized;
        static string gameRoot, legacyRoot;
        static string root; // null when the game folder is not writable
        static readonly object cleanupGate = new object();
        // A filesystem call cannot be interrupted safely. Keep on-demand thumbnails in memory
        // until an abandoned import pass has actually stopped touching the cache.
        static volatile Task draining;
        static bool DiskAvailable => root != null && draining?.IsCompleted != false;
        const int IdleSeconds = 30;

        sealed class Scan
        {
            public volatile bool stopped;
            public volatile string file;
            public volatile string phase = "Waiting for card art worker";
            public volatile int done;
            public volatile int total;
            public int revision;

            public void Begin(string name, string path, int count = 0)
            {
                phase = name;
                file = path;
                done = 0;
                total = count;
                System.Threading.Interlocked.Increment(ref revision);
            }

            public void Advance()
            {
                done++;
                System.Threading.Interlocked.Increment(ref revision);
            }
        }

        // Main thread (Application paths), before the first thumbnail is read or written.
        public static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            gameRoot = Directory.GetParent(Application.dataPath).FullName;
            legacyRoot = Path.Combine(Application.persistentDataPath, "TexCache", "Cards");
            string folder = Path.Combine(gameRoot, "TexCache", "Cards");
            try
            {
                Directory.CreateDirectory(folder);
                string probe = Path.Combine(folder, "write-test.tmp");
                File.WriteAllBytes(probe, Array.Empty<byte>());
                File.Delete(probe);
                root = folder;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Card art is not cached, {folder} is not writable: {ex.Message}");
            }
        }

        // Main thread: Cleanup on a worker, after the linked art folder changed.
        public static void CleanupInBackground()
        {
            Initialize();
            string linkedRoot = DuelArtwork.ConfiguredRoot();
            var pending = draining;
            if (pending?.IsCompleted == false)
                pending.ContinueWith(_ => Cleanup(linkedRoot), TaskScheduler.Default);
            else Task.Run(() => Cleanup(linkedRoot));
        }

        // Any thread, after Initialize: deletes every thumbnail whose source is gone, or is outside both this game folder
        // and the linked art folder (unlinked, or cached by another copy of the game). Also removes unfinished writes and
        // the cache earlier versions kept in persistentDataPath.
        static void Cleanup(string linkedRoot)
        {
            lock (cleanupGate)
            {
                DeleteLegacy();
                if (root == null) return;
                try
                {
                    string game = FolderPrefix(gameRoot);
                    string linked = string.IsNullOrEmpty(linkedRoot) ? null : FolderPrefix(linkedRoot);
                    int removed = 0;
                    foreach (var file in Directory.GetFiles(root))
                    {
                        bool temp = file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
                        if ((temp || (file.EndsWith(".texcache", StringComparison.OrdinalIgnoreCase) &&
                            !IsWanted(file, game, linked))) && TryDelete(file)) removed++;
                    }
                    if (removed > 0) Debug.Log($"Card art cache: {removed} unused thumbnails removed");
                }
                catch (Exception ex) { Debug.LogWarning($"Card art cache cleanup: {ex.Message}"); }
            }
        }

        static string FolderPrefix(string folder) =>
            Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        static bool IsWanted(string file, string game, string linked)
        {
            try
            {
                string source;
                using (var reader = new BinaryReader(File.OpenRead(file)))
                {
                    if (reader.ReadInt32() != Magic) return false;
                    reader.ReadInt64();
                    reader.ReadInt64();
                    source = reader.ReadString();
                }
                string full = Path.GetFullPath(source);
                if (!full.StartsWith(game, StringComparison.OrdinalIgnoreCase) &&
                    (linked == null || !full.StartsWith(linked, StringComparison.OrdinalIgnoreCase))) return false;
                return File.Exists(full);
            }
            // A truncated or corrupt header.
            catch (Exception ex) when (ex is EndOfStreamException || ex is FormatException || ex is ArgumentException ||
                ex is PathTooLongException || ex is NotSupportedException) { return false; }
            // In use or unreadable now: left for the next cleanup.
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return true; }
        }

        static bool TryDelete(string file)
        {
            try
            {
                File.Delete(file);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        static void DeleteLegacy()
        {
            try
            {
                if (string.IsNullOrEmpty(legacyRoot) || !Directory.Exists(legacyRoot)) return;
                if (root != null && string.Equals(Path.GetFullPath(legacyRoot), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)) return;
                foreach (var file in Directory.GetFiles(legacyRoot))
                {
                    if (file.EndsWith(".texcache", StringComparison.OrdinalIgnoreCase) ||
                        file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) TryDelete(file);
                }
                // Only empty folders are removed.
                if (Directory.GetFileSystemEntries(legacyRoot).Length > 0) return;
                Directory.Delete(legacyRoot);
                string parent = Path.GetDirectoryName(legacyRoot);
                if (Directory.GetFileSystemEntries(parent).Length == 0) Directory.Delete(parent);
            }
            catch (Exception ex) { Debug.LogWarning($"Card art legacy cache cleanup: {ex.Message}"); }
        }

        public static bool IsWebP(string source) => source.EndsWith(".webp", StringComparison.OrdinalIgnoreCase);

        static string CachePath(string source)
        {
            ulong hash = 14695981039346656037UL;
            foreach (char c in source.ToLowerInvariant())
            {
                hash ^= c;
                hash *= 1099511628211UL;
            }
            return Path.Combine(root, hash.ToString("x16") + ".texcache");
        }

        // Header: magic, source size, source write ticks, source path, width, height, data length, then the pixels.
        static bool ReadHeader(BinaryReader reader, string source, FileInfo info) =>
            reader.ReadInt32() == Magic && reader.ReadInt64() == info.Length &&
            reader.ReadInt64() == info.LastWriteTimeUtc.Ticks &&
            string.Equals(reader.ReadString(), source, StringComparison.OrdinalIgnoreCase);

        // Any thread: whether the thumbnail exists and matches its source.
        public static bool IsCurrent(string source)
        {
            if (root == null) return false;
            try
            {
                string path = CachePath(source);
                var info = new FileInfo(source);
                if (!info.Exists || !File.Exists(path)) return false;
                using var reader = new BinaryReader(File.OpenRead(path));
                return ReadHeader(reader, source, info);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        // Any thread: the thumbnail's pixels (level 0 bottom row first, then its mips) and size, or null when it is
        // missing or its source changed.
        public static byte[] Read(string source, out int width, out int height)
        {
            width = height = 0;
            if (!DiskAvailable) return null;
            try
            {
                string path = CachePath(source);
                var info = new FileInfo(source);
                if (!info.Exists || !File.Exists(path)) return null;
                using var reader = new BinaryReader(File.OpenRead(path));
                if (!ReadHeader(reader, source, info)) return null;
                width = reader.ReadInt32();
                height = reader.ReadInt32();
                int length = reader.ReadInt32();
                var data = reader.ReadBytes(length);
                return data.Length == length ? data : null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
        }

        // Any thread: the thumbnail of decoded RGBA32 pixels (bottom row first), with its mips, written to the cache.
        public static byte[] Build(string source, byte[] rgba, int width, int height, out int thumbWidth, out int thumbHeight)
        {
            var thumb = Downscale(rgba, width, height, out thumbWidth, out thumbHeight);
            var chain = WithMipmaps(thumb, thumbWidth, thumbHeight);
            Write(source, chain, thumbWidth, thumbHeight);
            return chain;
        }

        // Any thread: decodes a WebP source with libwebp and builds its thumbnail.
        public static byte[] BuildWebP(string source, out int width, out int height)
        {
            var bytes = File.ReadAllBytes(source);
            WebP.Texture2DExt.GetWebPDimensions(bytes, out int w, out int h);
            var pixels = WebP.Texture2DExt.LoadRGBAFromWebP(bytes, ref w, ref h, false, out var error);
            if (error != WebP.Error.Success) throw new InvalidDataException(error.ToString());
            return Build(source, pixels, w, h, out width, out height);
        }

        // An unresolved portrait key must not become a working-directory path or a network request.
        public static UnityWebRequest RequestTexture(string source, bool pixels, out string error)
        {
            if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || !uri.IsFile)
            {
                error = "Unresolved local image path";
                return null;
            }
            UnityWebRequest request = null;
            try
            {
                var parameters = DownloadedTextureParams.Default;
                parameters.readable = pixels;
                parameters.mipmapChain = !pixels;
                request = UnityWebRequestTexture.GetTexture(uri.AbsoluteUri, parameters);
                request.SendWebRequest();
                error = null;
                return request;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is InvalidOperationException)
            {
                request?.Dispose();
                error = ex.Message;
                return null;
            }
        }

        // Main thread: a finished readable request as RGBA32 pixels, bottom row first, or null. Disposes the request.
        public static byte[] TakePixels(UnityWebRequest request, string source, out int width, out int height, int cardId = 0)
        {
            width = height = 0;
            try
            {
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning($"Card art {source} (card {cardId}): {request.error}");
                    return null;
                }
                var texture = DownloadHandlerTexture.GetContent(request);
                if (texture == null) return null;
                width = texture.width;
                height = texture.height;
                var pixels = System.Runtime.InteropServices.MemoryMarshal.AsBytes(texture.GetPixels32().AsSpan()).ToArray();
                UnityEngine.Object.Destroy(texture);
                return pixels;
            }
            finally { request.Dispose(); }
        }

        static void Write(string source, byte[] chain, int width, int height)
        {
            if (!DiskAvailable) return;
            string path = CachePath(source);
            string temp = path + ".tmp";
            try
            {
                var info = new FileInfo(source);
                using (var writer = new BinaryWriter(File.Create(temp)))
                {
                    writer.Write(Magic);
                    writer.Write(info.Length);
                    writer.Write(info.LastWriteTimeUtc.Ticks);
                    writer.Write(source);
                    writer.Write(width);
                    writer.Write(height);
                    writer.Write(chain.Length);
                    writer.Write(chain);
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Card art cache write {source}: {ex.Message}");
            }
        }

        // Fits the image inside ThumbSize, each pixel the average of the source pixels it covers. Never enlarges.
        static byte[] Downscale(byte[] rgba, int width, int height, out int thumbWidth, out int thumbHeight)
        {
            float scale = Math.Min(1f, (float)ThumbSize / Math.Max(width, height));
            thumbWidth = Math.Max(1, (int)Math.Round(width * scale));
            thumbHeight = Math.Max(1, (int)Math.Round(height * scale));
            if (thumbWidth == width && thumbHeight == height) return rgba;
            var result = new byte[thumbWidth * thumbHeight * 4];
            for (int y = 0; y < thumbHeight; y++)
            {
                int y0 = y * height / thumbHeight, y1 = Math.Max(y0 + 1, (y + 1) * height / thumbHeight);
                for (int x = 0; x < thumbWidth; x++)
                {
                    int x0 = x * width / thumbWidth, x1 = Math.Max(x0 + 1, (x + 1) * width / thumbWidth);
                    int r = 0, g = 0, b = 0, a = 0;
                    for (int sy = y0; sy < y1; sy++)
                    {
                        int i = (sy * width + x0) * 4;
                        for (int sx = x0; sx < x1; sx++, i += 4)
                        {
                            r += rgba[i];
                            g += rgba[i + 1];
                            b += rgba[i + 2];
                            a += rgba[i + 3];
                        }
                    }
                    int n = (x1 - x0) * (y1 - y0), o = (y * thumbWidth + x) * 4;
                    result[o] = (byte)((r + n / 2) / n);
                    result[o + 1] = (byte)((g + n / 2) / n);
                    result[o + 2] = (byte)((b + n / 2) / n);
                    result[o + 3] = (byte)((a + n / 2) / n);
                }
            }
            return result;
        }

        // Any thread: the full mip chain Unity expects after level 0 (each level half the previous, at least 1 px),
        // each pixel the average of its 2x2 block in the level above.
        public static byte[] WithMipmaps(byte[] level0, int width, int height)
        {
            int total = 0;
            for (int w = width, h = height; ; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
            {
                total += w * h * 4;
                if (w == 1 && h == 1) break;
            }
            var chain = new byte[total];
            Buffer.BlockCopy(level0, 0, chain, 0, width * height * 4);
            int source = 0, pw = width, ph = height;
            int target = width * height * 4;
            while (pw > 1 || ph > 1)
            {
                int nw = Math.Max(1, pw / 2), nh = Math.Max(1, ph / 2);
                for (int y = 0; y < nh; y++)
                {
                    int y0 = Math.Min(y * 2, ph - 1), y1 = Math.Min(y * 2 + 1, ph - 1);
                    for (int x = 0; x < nw; x++)
                    {
                        int x0 = Math.Min(x * 2, pw - 1), x1 = Math.Min(x * 2 + 1, pw - 1);
                        int a = source + (y0 * pw + x0) * 4, b = source + (y0 * pw + x1) * 4;
                        int c = source + (y1 * pw + x0) * 4, d = source + (y1 * pw + x1) * 4;
                        int o = target + (y * nw + x) * 4;
                        for (int k = 0; k < 4; k++)
                            chain[o + k] = (byte)((chain[a + k] + chain[b + k] + chain[c + k] + chain[d + k] + 2) >> 2);
                    }
                }
                source = target;
                target += nw * nh * 4;
                pw = nw;
                ph = nh;
            }
            return chain;
        }

        public const string Checking = "Checking card art cache";

        static IEnumerator WaitForScan(Task<List<string>> check, Scan scan, Func<double> seconds,
            Action<string, int, int> report)
        {
            int last = -1;
            double deadline = 0;
            try
            {
                while (!check.IsCompleted)
                {
                    int revision = System.Threading.Volatile.Read(ref scan.revision);
                    double now = seconds();
                    if (revision != last)
                    {
                        last = revision;
                        deadline = now + IdleSeconds;
                        report?.Invoke(scan.phase, scan.done, scan.total);
                    }
                    else if (now >= deadline && !check.IsCompleted)
                    {
                        scan.stopped = true;
                        Debug.LogWarning($"Card art cache stalled for {IdleSeconds}s during {scan.phase} " +
                            $"({scan.done}/{scan.total}) at {scan.file}. Continuing with on-demand thumbnails.");
                        yield break;
                    }
                    yield return null;
                }
                if (check.IsFaulted || check.IsCanceled)
                    Debug.LogWarning($"Card art cache check failed during {scan.phase} at {scan.file}: " +
                        (check.Exception?.GetBaseException().Message ?? "cancelled"));
            }
            finally
            {
                if (check.Status != TaskStatus.RanToCompletion)
                {
                    scan.stopped = true;
                    draining = check;
                }
            }
        }

        public static IEnumerator RefreshCatalog(Action<int, int> progress)
        {
            var cards = DuelCatalog.Current?.AllCards;
            if (cards == null || cards.Count == 0) yield break;
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            float lastYield = Time.realtimeSinceStartup;
            using (var artwork = new DuelArtwork())
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    try { artwork.AddArtFiles(cards[i], files); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        Debug.LogWarning($"Card art discovery interrupted: {ex.Message}. Continuing with on-demand thumbnails.");
                        yield break;
                    }
                    if (Time.realtimeSinceStartup - lastYield < 0.05f) continue;
                    progress(i + 1, cards.Count);
                    yield return null;
                    lastYield = Time.realtimeSinceStartup;
                }
            }
            yield return BuildCoroutine(files, (_, done, total) => progress(done, total), progress);
        }

        // Import: makes sure every source has a current thumbnail. Current ones are only header-checked, on a worker.
        // WebP builds entirely on workers; other formats decode on Unity's worker, and only their pixel copy runs here.
        // Only inspect catalog sources here. Link changes trigger background cleanup of unused thumbnails.
        public static IEnumerator BuildCoroutine(ICollection<string> sources, Action<string, int, int> onCheck, Action<int, int> onProgress)
        {
            Initialize();
            if (draining?.IsCompleted == false) yield break;
            var all = new List<string>(sources);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var scan = new Scan();
            var check = Task.Run(() =>
            {
                var stale = new List<string>();
                if (root == null || scan.stopped) return stale;
                scan.Begin(Checking, root, all.Count);
                foreach (var source in all)
                {
                    if (scan.stopped) break;
                    scan.file = source;
                    if (File.Exists(source) && !IsCurrent(source)) stale.Add(source);
                    scan.Advance();
                }
                return stale;
            });
            yield return WaitForScan(check, scan, () => watch.Elapsed.TotalSeconds, onCheck);
            if (scan.stopped) yield break;
            var toBuild = check.Result;
            int total = toBuild.Count;
            Debug.Log($"Card art cache: {all.Count} thumbnails checked in {watch.ElapsedMilliseconds} ms, {total} to build");
            if (total == 0) yield break;
            watch.Restart();
            yield return BuildMissing(toBuild, onProgress, () => watch.Elapsed.TotalSeconds,
                (path, pixels, width, height) => Task.Run(() => BuildLogged(path, pixels, width, height)));
        }

        static IEnumerator BuildMissing(List<string> toBuild, Action<int, int> onProgress, Func<double> seconds,
            Func<string, byte[], int, int, Task> startBuild)
        {
            int total = toBuild.Count;
            int maxInFlight = Math.Max(2, Environment.ProcessorCount - 1);
            var tasks = new List<(string source, Task work)>(maxInFlight);
            var requests = new List<(string source, UnityWebRequest request)>();
            int next = 0, done = 0;
            double deadline = seconds() + IdleSeconds;
            try
            {
                while (done < total)
                {
                    int previous = done;
                    while (next < total && tasks.Count + requests.Count < maxInFlight)
                    {
                        string source = toBuild[next++];
                        if (IsWebP(source))
                        {
                            tasks.Add((source, startBuild(source, null, 0, 0)));
                        }
                        else
                        {
                            var load = RequestTexture(source, true, out var error);
                            if (load != null) requests.Add((source, load));
                            else
                            {
                                Debug.LogWarning($"Card art {source}: {error}");
                                done++;
                            }
                        }
                    }
                    yield return null;
                    for (int i = requests.Count - 1; i >= 0; i--)
                    {
                        var (source, request) = requests[i];
                        if (!request.isDone) continue;
                        requests.RemoveAt(i);
                        var pixels = TakePixels(request, source, out int width, out int height);
                        if (pixels == null) done++;
                        else
                        {
                            tasks.Add((source, startBuild(source, pixels, width, height)));
                            deadline = seconds() + IdleSeconds;
                        }
                    }
                    for (int i = tasks.Count - 1; i >= 0; i--)
                        if (tasks[i].work.IsCompleted)
                        {
                            tasks.RemoveAt(i);
                            done++;
                        }
                    onProgress?.Invoke(done, total);
                    if (done != previous) deadline = seconds() + IdleSeconds;
                    else if (seconds() >= deadline)
                    {
                        var pending = tasks.ConvertAll(t => t.source);
                        pending.AddRange(requests.ConvertAll(r => r.source));
                        Debug.LogWarning($"Card art cache build stalled for {IdleSeconds}s ({done}/{total}). Pending: {string.Join(", ", pending)}");
                        yield break;
                    }
                }
            }
            finally
            {
                if (tasks.Count > 0) draining = Task.WhenAll(tasks.ConvertAll(t => t.work));
                foreach (var entry in requests)
                {
                    entry.request.Abort();
                    entry.request.Dispose();
                }
            }
            Debug.Log($"Card art cache: {total} thumbnails built in {(long)(seconds() * 1000)} ms");
        }

        static void BuildLogged(string source, byte[] pixels, int width, int height)
        {
            try
            {
                if (pixels == null) BuildWebP(source, out _, out _);
                else Build(source, pixels, width, height, out _, out _);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Card art cache build {source}: {ex.Message}");
            }
        }
    }
}
