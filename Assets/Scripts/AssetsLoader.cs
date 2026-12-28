using UnityEngine;
using System.Collections;
using UnityEngine.Networking;
using System.IO;
using WebP;
using System;
using System.Threading.Tasks;
using System.Collections.Generic;
public class AssetsLoader
{
    // Update IO gate (Plans/GameAndModUpdater.md): the mod installer closes admission, then polls until every
    // in-flight content read (UnityWebRequest) and texture cache write (Task) has finished before replacing files.
    // The IO itself is tracked, not the coroutine that started it, so a coroutine stopped mid-load (its
    // MonoBehaviour destroyed on a scene change) can never hold the gate open. All callers run on the main thread.
    private static readonly object updateIOLock = new object();
    private static bool updateQuiescence;
    private static readonly List<UnityWebRequest> pendingContentReads = new List<UnityWebRequest>();
    private static readonly List<Task> pendingCacheWrites = new List<Task>();

    /// <summary>Closes admission immediately. Poll until true before replacing content files.
    /// The gate stays closed until EndUpdateQuiescence, including after a successful drain.</summary>
    public static bool BeginUpdateQuiescence()
    {
        lock (updateIOLock)
        {
            updateQuiescence = true;
            PrunePendingContentIO();
            return pendingContentReads.Count == 0 && pendingCacheWrites.Count == 0;
        }
    }

    /// <summary>Reopens content IO; only call when no update can still replace files.</summary>
    public static void EndUpdateQuiescence()
    {
        lock (updateIOLock) updateQuiescence = false;
    }

    /// <summary>False while an update holds the gate. Synchronous reads check it before touching content files.</summary>
    private static bool ContentIOOpen
    {
        get { lock (updateIOLock) return !updateQuiescence; }
    }

    /// <summary>Admits and tracks one content read; call right before SendWebRequest. False while an update holds the gate.</summary>
    private static bool TryTrackContentRead(UnityWebRequest request)
    {
        lock (updateIOLock)
        {
            if (updateQuiescence) return false;
            if (pendingContentReads.Count >= 32) PrunePendingContentIO();
            pendingContentReads.Add(request);
            return true;
        }
    }

    /// <summary>Tracks one background cache write, admitted by the caller through ContentIOOpen on the same frame.</summary>
    private static void TrackCacheWrite(Task write)
    {
        lock (updateIOLock)
        {
            if (pendingCacheWrites.Count >= 32) PrunePendingContentIO();
            pendingCacheWrites.Add(write);
        }
    }

    private static void PrunePendingContentIO()
    {
        for (int i = pendingContentReads.Count - 1; i >= 0; i--)
        {
            bool done;
            // a request already disposed by its finished coroutine throws here; either way it no longer reads
            try { done = pendingContentReads[i].isDone; }
            catch (Exception) { done = true; }
            if (done) pendingContentReads.RemoveAt(i);
        }
        for (int i = pendingCacheWrites.Count - 1; i >= 0; i--)
            if (pendingCacheWrites[i].IsCompleted) pendingCacheWrites.RemoveAt(i);
    }

    private static Texture2D _placeholderTexture = null;
    internal static bool IsPlaceholder(Texture2D texture) => texture == _placeholderTexture;
    /// <summary>
    /// Solid-color placeholder returned whenever a texture fails to load (null/empty path, failed web request,
    /// or an undecodable image format), instead of null.
    /// </summary>
    public static Texture2D PlaceholderTexture
    {
        get
        {
            if (_placeholderTexture == null)
            {
                _placeholderTexture = new Texture2D(4, 4);
                var pixels = new Color32[_placeholderTexture.width * _placeholderTexture.height];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 0, 255, 255); // classic "missing texture" magenta
                _placeholderTexture.SetPixels32(pixels);
                _placeholderTexture.Apply();
                _placeholderTexture.name = "AssetsLoader_PlaceholderTexture";
            }
            return _placeholderTexture;
        }
    }

    private static TextAsset _placeholderTextAsset = null;
    /// <summary>
    /// Empty placeholder returned whenever a text asset fails to load, instead of null.
    /// </summary>
    public static TextAsset PlaceholderTextAsset
    {
        get
        {
            if (_placeholderTextAsset == null) _placeholderTextAsset = new TextAsset("");
            return _placeholderTextAsset;
        }
    }

    private static byte[] _placeholderSkelBytes = null;
    /// <summary>
    /// Placeholder returned whenever raw byte data (skeleton binary / atlas text / texture bytes, all loaded
    /// through LoadSkelCoroutine) fails to load, instead of null. Callers such as scr_SpineLoader read the first
    /// 100 bytes to sniff a Spine version string, so this must be at least that long; all-zero content
    /// deliberately won't match any known version signature, so callers fall back to their own default handling
    /// instead of misparsing garbage as a specific Spine version.
    /// </summary>
    public static byte[] PlaceholderSkelBytes
    {
        get
        {
            if (_placeholderSkelBytes == null) _placeholderSkelBytes = new byte[128];
            return _placeholderSkelBytes;
        }
    }

    public static IEnumerator LoadTextureCoroutine(string path, System.Action<Texture2D> onComplete)
    {
        if (string.IsNullOrEmpty(path))
        {
            onComplete?.Invoke(PlaceholderTexture);
            yield break;
        }

        // 1. Try loading from Resources asynchronously
        ResourceRequest resourceRequest = Resources.LoadAsync<Texture2D>(path);
        yield return resourceRequest;

        if (resourceRequest.asset is Texture2D resourceTex)
        {
            onComplete?.Invoke(resourceTex);
            yield break;
        }else MonoBehaviour.Destroy(resourceRequest.asset);

        // here we will perform some fixes
        var getfullpath = scr_System_Serializer.current.GetFullPath(path);
        string fullPath = "";

        // if getfullpath == path, then that asset probably does not exist
        // in case the asset got fixed or changed due to path renaming, we will attempt to fix it here
        if (getfullpath == path)
        {
            var pathsplit = path.Split('/');    // we should have maximum 3 segment
            bool found = false;
            // make recombination of pathsplit[1]/pathsplit[0]
            if (!found && pathsplit.Length >= 3)
            {
                var segm2 = $"{pathsplit[^2]}/{pathsplit[^1]}";
                var segm2full = scr_System_Serializer.current.GetFullPath(segm2);
                if  (segm2full != segm2)
                {
                    fullPath = $"file://{segm2full}";
                    Debug.Log($"cannot find image asset {getfullpath}, using fallback {segm2}");
                    found = true;
                }
            }
            if (!found && pathsplit.Length >= 2)
            {
                var segm1 = $"{pathsplit[^1]}";
                var segm1full = scr_System_Serializer.current.GetFullPath(segm1);
                if (segm1full != segm1)
                {
                    fullPath = $"file://{segm1full}";
                    Debug.Log($"cannot find image asset {getfullpath}, using fallback {segm1}");
                    found = true;
                }
            }
            if (!found)
            {
                Debug.Log($"cannot find image asset {getfullpath}, using transparent fallback");
                onComplete?.Invoke(null);
                yield break;
            }

        }
        else
        {
            fullPath = $"file://{getfullpath}";
        }


        string extension = Path.GetExtension(path).ToLower();

       // Debug.Log($"loadtex path {path} FULLPATH {fullPath}");

        using (UnityWebRequest uwr = UnityWebRequest.Get(fullPath))
        {
            // an update is replacing content files: treat as a failed load
            if (!TryTrackContentRead(uwr))
            {
                onComplete?.Invoke(PlaceholderTexture);
                yield break;
            }
            yield return uwr.SendWebRequest();

            if (uwr.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"Error loading texture: [{uwr.error}] on [{fullPath}]");
                onComplete?.Invoke(PlaceholderTexture);
                yield break;
            }

            byte[] bytes = uwr.downloadHandler.data;
            Texture2D tex = new Texture2D(2, 2);

            if (tex.LoadImage(bytes))
            {
                // Native Unity support
                //
            }
            else
            {
                // Use NativeWebP if available
                // it throws (instead of returning an error) on undecodable input such as animated webp
                Texture2D newTex = null;
                Error webpError = Error.InvalidHeader;
                try { newTex = Texture2DExt.CreateTexture2DFromWebP(bytes, true, false, out webpError); }
                catch (Exception e) { Debug.Log($"AssetsLoader still webp decode failed on [{fullPath}]: {e.Message}"); }
                if (webpError == Error.Success)
                {
                    tex = newTex;
                }
                else if (TryDecodeFirstAnimatedWebpFrame(bytes, out var firstFrame))
                {
                    // animated webp drawn as a still (WebPDecode rejects animations)
                    tex = firstFrame;
                }
                else
                {
                    Debug.LogError($"AssetsLoader LoadTextureCoroutine Error, unhandled format [{extension}]");
                    onComplete?.Invoke(PlaceholderTexture);
                    yield break;
                }
            }

            onComplete?.Invoke(tex);
        }
    }

    /// <summary>
    /// Where a composite source texture sits on its original image (top-left pixels). A trimmed texture holds only the visible part:
    /// original pixel (x, y) is texture pixel (x - OffsetX, y - OffsetY). Untrimmed: offset 0, full size = texture size.
    /// </summary>
    public struct CompositeSourceTrim
    {
        public int OffsetX, OffsetY, FullWidth, FullHeight;

        public static CompositeSourceTrim Untrimmed(Texture2D tex)
        {
            return new CompositeSourceTrim { FullWidth = tex != null ? tex.width : 0, FullHeight = tex != null ? tex.height : 0 };
        }
    }

    /// <summary>
    /// Source image for GPU compositing (CharaPortrait_ImageSprite): no mipmaps, no CPU copy, and no Resources lookup (a path with a
    /// file extension never matches a Resources asset). PNG / JPG files on disk only; anything else goes through LoadTextureCoroutine
    /// untrimmed.
    /// First load: decode, cut to the visible (alpha > 0) bounds plus 1 transparent pixel, and keep the cut raw pixels with their offset
    /// in the "&lt;path&gt;.texcache" sidecar. Later loads read only the cut pixels (no decode). The sidecar is rebuilt when the source
    /// file's size or last-write-time changes.
    /// </summary>
    public static IEnumerator LoadCompositeSourceCoroutine(string path, System.Action<Texture2D, CompositeSourceTrim> onComplete)
    {
        string extension = string.IsNullOrEmpty(path) ? "" : Path.GetExtension(path).ToLowerInvariant();
        bool decodable = extension == ".png" || extension == ".jpg" || extension == ".jpeg";
        string fullPath = decodable ? scr_System_Serializer.current.GetFullPath(path) : path;
        if (!decodable || fullPath == path || !File.Exists(fullPath))
        {
            yield return LoadUntrimmedSourceCoroutine(path, onComplete);
            yield break;
        }

        string cachePath = fullPath + ".texcache";
        if (File.Exists(cachePath))
        {
            byte[] cacheBytes = null;
            yield return ReadContentFileCoroutine(cachePath, b => cacheBytes = b);
            if (cacheBytes != null && TryCreateFromTrimCache(fullPath, cacheBytes, out Texture2D cachedTex, out CompositeSourceTrim cachedTrim))
            {
                onComplete?.Invoke(cachedTex, cachedTrim);
                yield break;
            }
        }

        byte[] bytes = null;
        yield return ReadContentFileCoroutine(fullPath, b => bytes = b);
        if (bytes == null)
        {
            onComplete?.Invoke(PlaceholderTexture, CompositeSourceTrim.Untrimmed(PlaceholderTexture));
            yield break;
        }

        var decoded = DecodeForCut(bytes, out RawSource raw, out Texture2D full);
        if (decoded == DecodeResult.Failed)
        {
            // wrong extension for its content: the full loader sniffs the format
            yield return LoadUntrimmedSourceCoroutine(path, onComplete);
            yield break;
        }
        if (decoded == DecodeResult.Uncuttable)
        {
            full.Apply(false, true);
            onComplete?.Invoke(full, CompositeSourceTrim.Untrimmed(full));
            yield break;
        }

        // bounds scan and cut off the main thread (raw rows are bottom-up)
        TextureFormat format = raw.Format;
        var cut = Task.Run(() => CutToVisible(raw.Data, raw.Width, raw.Height, raw.BytesPerPixel, raw.AlphaOffset));
        while (!cut.IsCompleted) yield return null;
        if (cut.IsFaulted || cut.Result == null)
        {
            Debug.LogWarning($"AssetsLoader composite source cut failed for [{fullPath}]: {cut.Exception?.GetBaseException().Message}");
            onComplete?.Invoke(PlaceholderTexture, CompositeSourceTrim.Untrimmed(PlaceholderTexture));
            yield break;
        }
        var result = cut.Result;

        var tex = new Texture2D(result.Width, result.Height, format, false);
        tex.name = Path.GetFileNameWithoutExtension(path);
        tex.LoadRawTextureData(result.Data);
        tex.Apply(false, true);

        // admission and tracking happen on this frame, so an update can never start replacing files between them
        if (ContentIOOpen)
        {
            var srcInfo = new FileInfo(fullPath);
            long srcSize = srcInfo.Length;
            long srcWriteTicks = srcInfo.LastWriteTimeUtc.Ticks;
            TrackCacheWrite(Task.Run(() => WriteTrimCache(cachePath, srcSize, srcWriteTicks, result, format)));
        }
        onComplete?.Invoke(tex, result.Trim);
    }

    static IEnumerator LoadUntrimmedSourceCoroutine(string path, System.Action<Texture2D, CompositeSourceTrim> onComplete)
    {
        Texture2D tex = null;
        yield return LoadTextureCoroutine(path, t => tex = t);
        onComplete?.Invoke(tex, CompositeSourceTrim.Untrimmed(tex));
    }

    enum DecodeResult { Failed, Uncuttable, Ok }

    /// <summary>Decoded pixels ready for CutToVisible: tightly packed bottom-up rows.</summary>
    struct RawSource
    {
        public byte[] Data;
        public int Width, Height, BytesPerPixel, AlphaOffset;
        public TextureFormat Format;
    }

    /// <summary>
    /// Main thread PNG / JPG decode. Ok = raw holds the pixels (the texture is already destroyed). Uncuttable = decoded into a
    /// format without a known pixel layout: full is the readable texture, for an untrimmed draw. Failed = not decodable.
    /// </summary>
    static DecodeResult DecodeForCut(byte[] bytes, out RawSource raw, out Texture2D full)
    {
        raw = default;
        full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!full.LoadImage(bytes, false))
        {
            UnityEngine.Object.Destroy(full);
            full = null;
            return DecodeResult.Failed;
        }

        switch (full.format)
        {
            case TextureFormat.RGBA32: raw.BytesPerPixel = 4; raw.AlphaOffset = 3; break;
            case TextureFormat.ARGB32: raw.BytesPerPixel = 4; raw.AlphaOffset = 0; break;
            case TextureFormat.RGB24: raw.BytesPerPixel = 3; raw.AlphaOffset = -1; break; // no alpha: kept whole, still cached raw
            default: return DecodeResult.Uncuttable;
        }
        raw.Data = full.GetRawTextureData();
        raw.Width = full.width;
        raw.Height = full.height;
        raw.Format = full.format;
        UnityEngine.Object.Destroy(full);
        full = null;
        return DecodeResult.Ok;
    }

    /// <summary>
    /// Boot pass (scr_System_Serializer.BootSequence): makes sure every PNG / JPG composite source has a current .texcache, so no
    /// draw decodes one. Current sidecars are checked by header only, off the main thread; missing or stale ones are decoded
    /// here (main thread) and cut + written on worker threads while the next one decodes. Same output as a draw-time cache miss.
    /// onProgress(done, total) counts the sources that needed building.
    /// </summary>
    public static IEnumerator BuildCompositeSourceCachesCoroutine(IEnumerable<string> paths, System.Action<int, int> onProgress)
    {
        var fullPaths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            string extension = string.IsNullOrEmpty(path) ? "" : Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".png" && extension != ".jpg" && extension != ".jpeg") continue;
            string fullPath = scr_System_Serializer.current.GetFullPath(path);
            // unresolved address: the draw falls back to the uncut loader, nothing to cache
            if (fullPath == path || !seen.Add(fullPath)) continue;
            fullPaths.Add(fullPath);
        }
        if (fullPaths.Count == 0 || !ContentIOOpen) yield break;

        // header check reads every sidecar: tracked like a cache write so an update waits for it
        var check = Task.Run(() =>
        {
            var stale = new List<string>();
            for (int i = 0; i < fullPaths.Count; i++)
                if (File.Exists(fullPaths[i]) && !IsTrimCacheCurrent(fullPaths[i])) stale.Add(fullPaths[i]);
            return stale;
        });
        TrackCacheWrite(check);
        while (!check.IsCompleted) yield return null;
        if (check.IsFaulted)
        {
            Debug.LogWarning($"AssetsLoader composite source cache check failed: {check.Exception?.GetBaseException().Message}");
            yield break;
        }
        var toBuild = check.Result;
        int total = toBuild.Count;
        if (total == 0) yield break;
        Debug.Log($"AssetsLoader building {total}/{fullPaths.Count} composite source caches");

        int maxInFlight = Math.Max(2, Environment.ProcessorCount - 1);
        var inFlight = new List<Task>(maxInFlight);
        Task<SourceRead> next = StartSourceRead(toBuild[0]);
        float lastYield = Time.realtimeSinceStartup;
        for (int i = 0; i < total; i++)
        {
            onProgress?.Invoke(i, total);
            if (next == null) break; // an update holds the gate: the rest are built on their first draw
            while (!next.IsCompleted) yield return null;
            var read = next.IsFaulted ? null : next.Result;
            // read the following file while this one decodes
            next = i + 1 < total ? StartSourceRead(toBuild[i + 1]) : null;
            if (read == null || read.Bytes == null) continue;

            var decoded = DecodeForCut(read.Bytes, out RawSource raw, out Texture2D full);
            if (decoded != DecodeResult.Ok)
            {
                if (full != null) UnityEngine.Object.Destroy(full);
                continue;
            }

            for (int t = inFlight.Count - 1; t >= 0; t--) if (inFlight[t].IsCompleted) inFlight.RemoveAt(t);
            while (inFlight.Count >= maxInFlight)
            {
                yield return null;
                for (int t = inFlight.Count - 1; t >= 0; t--) if (inFlight[t].IsCompleted) inFlight.RemoveAt(t);
            }
            if (!ContentIOOpen) break;
            string cachePath = read.FullPath + ".texcache";
            var write = Task.Run(() =>
            {
                var cut = CutToVisible(raw.Data, raw.Width, raw.Height, raw.BytesPerPixel, raw.AlphaOffset);
                WriteTrimCache(cachePath, read.Size, read.WriteTicks, cut, raw.Format);
            });
            TrackCacheWrite(write);
            inFlight.Add(write);

            if (Time.realtimeSinceStartup - lastYield >= 0.016f)
            {
                yield return null;
                lastYield = Time.realtimeSinceStartup;
            }
        }
        while (inFlight.Count > 0)
        {
            yield return null;
            for (int t = inFlight.Count - 1; t >= 0; t--)
            {
                if (!inFlight[t].IsCompleted) continue;
                if (inFlight[t].IsFaulted) Debug.LogWarning($"AssetsLoader composite source cache build failed: {inFlight[t].Exception?.GetBaseException().Message}");
                inFlight.RemoveAt(t);
            }
        }
        onProgress?.Invoke(total, total);
    }

    sealed class SourceRead
    {
        public string FullPath;
        public byte[] Bytes;
        public long Size, WriteTicks;
    }

    /// <summary>Source file read on a worker thread (with the size / write time its sidecar records); null while an update holds the gate.</summary>
    static Task<SourceRead> StartSourceRead(string fullPath)
    {
        if (!ContentIOOpen) return null;
        var read = Task.Run(() =>
        {
            var result = new SourceRead { FullPath = fullPath };
            try
            {
                var info = new FileInfo(fullPath);
                result.Size = info.Length;
                result.WriteTicks = info.LastWriteTimeUtc.Ticks;
                result.Bytes = File.ReadAllBytes(fullPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"AssetsLoader composite source read failed for [{fullPath}]: {e.Message}");
                result.Bytes = null;
            }
            return result;
        });
        TrackCacheWrite(read);
        return read;
    }

    /// <summary>The sidecar is a complete TRM1 cache of the source's current size and write time (header and length only; thread safe).</summary>
    static bool IsTrimCacheCurrent(string fullPath)
    {
        string cachePath = fullPath + ".texcache";
        try
        {
            if (!File.Exists(cachePath)) return false;
            var header = new byte[TrimCacheHeaderSize];
            long cacheLength;
            using (var fs = new FileStream(cachePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                cacheLength = fs.Length;
                if (cacheLength < TrimCacheHeaderSize) return false;
                int got = 0;
                while (got < header.Length)
                {
                    int n = fs.Read(header, got, header.Length - got);
                    if (n <= 0) return false;
                    got += n;
                }
            }
            if (BitConverter.ToInt32(header, 0) != TrimCacheMagic) return false;
            var srcInfo = new FileInfo(fullPath);
            if (BitConverter.ToInt64(header, 4) != srcInfo.Length || BitConverter.ToInt64(header, 12) != srcInfo.LastWriteTimeUtc.Ticks) return false;
            return cacheLength - TrimCacheHeaderSize == BitConverter.ToInt32(header, 48);
        }
        catch (Exception)
        {
            return false;
        }
    }

    sealed class CutResult
    {
        public byte[] Data;
        public int Width, Height;
        public CompositeSourceTrim Trim;
    }

    /// <summary>
    /// Copies the visible bounds (alpha != 0, padded by 1 pixel so edge sampling matches the whole image) out of tightly packed
    /// bottom-up raw rows. alphaOffset &lt; 0 = no alpha channel, whole image. A fully transparent image keeps one transparent pixel.
    /// </summary>
    static CutResult CutToVisible(byte[] raw, int fullW, int fullH, int bytesPerPixel, int alphaOffset)
    {
        int stride = fullW * bytesPerPixel;
        int minX = 0, maxX = fullW - 1, minRow = 0, maxRow = fullH - 1;
        if (alphaOffset >= 0)
        {
            minX = fullW; maxX = -1; minRow = fullH; maxRow = -1;
            for (int row = 0; row < fullH; row++)
            {
                int rowStart = row * stride + alphaOffset;
                int first = -1;
                for (int x = 0; x < fullW; x++)
                {
                    if (raw[rowStart + x * bytesPerPixel] != 0) { first = x; break; }
                }
                if (first < 0) continue;
                int last = first;
                for (int x = fullW - 1; x > first; x--)
                {
                    if (raw[rowStart + x * bytesPerPixel] != 0) { last = x; break; }
                }
                if (first < minX) minX = first;
                if (last > maxX) maxX = last;
                if (row < minRow) minRow = row;
                maxRow = row;
            }
            if (maxX < 0)
            {
                minX = maxX = 0;
                minRow = maxRow = 0;
            }
            else
            {
                minX = Math.Max(0, minX - 1);
                maxX = Math.Min(fullW - 1, maxX + 1);
                minRow = Math.Max(0, minRow - 1);
                maxRow = Math.Min(fullH - 1, maxRow + 1);
            }
        }

        int w = maxX - minX + 1;
        int h = maxRow - minRow + 1;
        int rowBytes = w * bytesPerPixel;
        var data = new byte[rowBytes * h];
        for (int r = 0; r < h; r++)
            Buffer.BlockCopy(raw, (minRow + r) * stride + minX * bytesPerPixel, data, r * rowBytes, rowBytes);

        return new CutResult
        {
            Data = data,
            Width = w,
            Height = h,
            // top row of the cut, counted from the image top
            Trim = new CompositeSourceTrim { OffsetX = minX, OffsetY = fullH - 1 - maxRow, FullWidth = fullW, FullHeight = fullH }
        };
    }

    private const int TrimCacheMagic = 0x314D5254; // "TRM1"
    /// <summary>magic, source size, source write ticks, full width, full height, offset x, offset y, width, height, format, data length</summary>
    private const int TrimCacheHeaderSize = 4 + 8 + 8 + 4 * 8;

    static void WriteTrimCache(string cachePath, long srcSize, long srcWriteTicks, CutResult cut, TextureFormat format)
    {
        try
        {
            using var fs = new FileStream(cachePath, FileMode.Create, FileAccess.Write);
            using var bw = new BinaryWriter(fs);
            bw.Write(TrimCacheMagic);
            bw.Write(srcSize);
            bw.Write(srcWriteTicks);
            bw.Write(cut.Trim.FullWidth);
            bw.Write(cut.Trim.FullHeight);
            bw.Write(cut.Trim.OffsetX);
            bw.Write(cut.Trim.OffsetY);
            bw.Write(cut.Width);
            bw.Write(cut.Height);
            bw.Write((int)format);
            bw.Write(cut.Data.Length);
            bw.Write(cut.Data);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"AssetsLoader composite texture cache write failed for [{cachePath}]: {e.Message}");
        }
    }

    /// <summary>Whole file through a tracked UnityWebRequest (off the main thread); null when unreadable or an update holds the gate.</summary>
    private static IEnumerator ReadContentFileCoroutine(string fullPath, System.Action<byte[]> onComplete)
    {
        using (UnityWebRequest uwr = UnityWebRequest.Get($"file://{fullPath}"))
        {
            // an update is replacing content files: treat as a failed load
            if (!TryTrackContentRead(uwr))
            {
                onComplete?.Invoke(null);
                yield break;
            }
            yield return uwr.SendWebRequest();

            if (uwr.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"Error loading file: [{uwr.error}] on [{fullPath}]");
                onComplete?.Invoke(null);
                yield break;
            }
            onComplete?.Invoke(uwr.downloadHandler.data);
        }
    }

    /// <summary>
    /// Non-readable cut texture and its trim from a whole TRM1 .texcache file already in memory. False when the sidecar is stale,
    /// malformed, or another kind (e.g. an older uncut cache, or a spine atlas cache): the caller rebuilds it.
    /// </summary>
    private static bool TryCreateFromTrimCache(string fullPath, byte[] cache, out Texture2D tex, out CompositeSourceTrim trim)
    {
        tex = null;
        trim = default;
        try
        {
            if (cache.Length < TrimCacheHeaderSize || BitConverter.ToInt32(cache, 0) != TrimCacheMagic) return false;
            var srcInfo = new FileInfo(fullPath);
            if (BitConverter.ToInt64(cache, 4) != srcInfo.Length || BitConverter.ToInt64(cache, 12) != srcInfo.LastWriteTimeUtc.Ticks) return false;
            trim.FullWidth = BitConverter.ToInt32(cache, 20);
            trim.FullHeight = BitConverter.ToInt32(cache, 24);
            trim.OffsetX = BitConverter.ToInt32(cache, 28);
            trim.OffsetY = BitConverter.ToInt32(cache, 32);
            int width = BitConverter.ToInt32(cache, 36);
            int height = BitConverter.ToInt32(cache, 40);
            var format = (TextureFormat)BitConverter.ToInt32(cache, 44);
            int dataLen = BitConverter.ToInt32(cache, 48);
            if (width <= 0 || height <= 0 || dataLen <= 0 || cache.Length - TrimCacheHeaderSize != dataLen) return false;

            tex = new Texture2D(width, height, format, false);
            tex.name = Path.GetFileNameWithoutExtension(fullPath);
            tex.SetPixelData(cache, 0, TrimCacheHeaderSize);
            tex.Apply(false, true);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"AssetsLoader composite texture cache read failed for [{fullPath}.texcache]: {e.Message}");
            if (tex != null) UnityEngine.Object.Destroy(tex);
            tex = null;
            trim = default;
            return false;
        }
    }

    /// <summary>First frame of an animated webp as a bottom-up RGBA32 texture (no longer readable). False if not decodable.</summary>
    private static bool TryDecodeFirstAnimatedWebpFrame(byte[] bytes, out Texture2D tex)
    {
        tex = null;
        try
        {
            using (var session = new MistEra.Webp.WebpAnimSession(bytes))
            {
                if (!session.DecodeNext(out var frame)) return false;

                // libwebp rows are top-down, Unity textures bottom-up
                int stride = session.Width * 4;
                var flipped = new byte[session.ByteSize];
                for (int y = 0; y < session.Height; y++)
                    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(frame.Pixels, y * stride), flipped, (session.Height - 1 - y) * stride, stride);

                tex = new Texture2D(session.Width, session.Height, TextureFormat.RGBA32, false);
                tex.LoadRawTextureData(flipped);
                tex.Apply(false, true);
                return true;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"AssetsLoader animated webp first frame decode failed: {e.Message}");
            return false;
        }
    }

    public static string FileName(string path)
    {
        FileInfo f = new FileInfo(scr_System_Serializer.current.GetFullPath(path));
        return f.Name;
    }

    public static IEnumerator LoadTextCoroutine(string path, System.Action<TextAsset> onComplete)
    {
        if (string.IsNullOrEmpty(path))
        {
            onComplete?.Invoke(PlaceholderTextAsset);
            yield break;
        }

        // 1. Try loading from Resources asynchronously
        ResourceRequest resourceRequest = Resources.LoadAsync<TextAsset>(path);
        yield return resourceRequest;

        if (resourceRequest.asset is TextAsset resourceTex)
        {
            onComplete?.Invoke(resourceTex);
            yield break;
        }
        else MonoBehaviour.Destroy(resourceRequest.asset);

        var fullPath = $"file://{scr_System_Serializer.current.GetFullPath(path)}";

        using (UnityWebRequest uwr = UnityWebRequest.Get(fullPath))
        {
            // an update is replacing content files: treat as a failed load
            if (!TryTrackContentRead(uwr))
            {
                onComplete?.Invoke(PlaceholderTextAsset);
                yield break;
            }
            yield return uwr.SendWebRequest();

            if (uwr.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("Error loading text: " + uwr.error);
                onComplete?.Invoke(PlaceholderTextAsset);
            }
            else
            {
                TextAsset text = new TextAsset( uwr.downloadHandler.text);
                onComplete?.Invoke(text);
            }
        }
    }

    public static IEnumerator LoadSkelCoroutine(string path, System.Action<byte[]> onComplete)
    {
        if (string.IsNullOrEmpty(path))
        {
            onComplete?.Invoke(PlaceholderSkelBytes);
            yield break;
        }

        // 1. Try loading from Resources asynchronously
        var fullPath = $"file://{scr_System_Serializer.current.GetFullPath(path)}";

        using (UnityWebRequest uwr = UnityWebRequest.Get(fullPath))
        {
            uwr.downloadHandler = new DownloadHandlerBuffer();
            // an update is replacing content files: treat as a failed load
            if (!TryTrackContentRead(uwr))
            {
                onComplete?.Invoke(PlaceholderSkelBytes);
                yield break;
            }
            yield return uwr.SendWebRequest();

            if (uwr.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("Error loading text: " + uwr.error);
                onComplete?.Invoke(PlaceholderSkelBytes);
            }
            else
            {
                byte[] bytes = uwr.downloadHandler.data;
                onComplete?.Invoke(bytes);
            }
        }
    }

    private const int SpineTexCacheMagic = 0x31584554; // "TEX1"

    /// <summary>
    /// Loads a spine atlas page texture, transparently caching the decoded (and where possible,
    /// GPU-compressed) pixel data as a "&lt;path&gt;.texcache" sidecar file next to the source image.
    /// On a cache hit this skips PNG decoding entirely (a ~80-600ms cost per atlas page depending on
    /// resolution) in favor of a raw memcpy + GPU upload. The cache is invalidated automatically
    /// whenever the source file's size or last-write-time changes.
    /// </summary>
    public static IEnumerator LoadCachedAtlasTextureCoroutine(string path, System.Action<Texture2D> onComplete)
    {
        if (string.IsNullOrEmpty(path))
        {
            onComplete?.Invoke(PlaceholderTexture);
            yield break;
        }

        // an update is replacing content files: treat as a failed load (the synchronous cache read below is
        // admitted here; the source read is tracked by LoadSkelCoroutine)
        if (!ContentIOOpen)
        {
            onComplete?.Invoke(PlaceholderTexture);
            yield break;
        }

        string fullPath = scr_System_Serializer.current.GetFullPath(path);
        string cachePath = fullPath + ".texcache";

        if (TryReadTextureCache(fullPath, cachePath, out Texture2D cached))
        {
            onComplete?.Invoke(cached);
            yield break;
        }

        byte[] bytes = null;
        yield return LoadSkelCoroutine(path, b => bytes = b);

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.name = Path.GetFileNameWithoutExtension(path);
        if (bytes == null || !tex.LoadImage(bytes))
        {
            onComplete?.Invoke(PlaceholderTexture);
            yield break;
        }

        try { tex.Compress(true); } // best-effort: falls back to leaving it as RGBA32 if the source dimensions don't support block compression
        catch (Exception e) { Debug.LogWarning($"AssetsLoader texture compress failed for [{fullPath}]: {e.Message}"); }

        onComplete?.Invoke(tex);

        WriteTextureCacheAsync(fullPath, cachePath, tex);
    }

    private static bool TryReadTextureCache(string fullPath, string cachePath, out Texture2D tex)
    {
        tex = null;
        try
        {
            if (!File.Exists(cachePath) || !File.Exists(fullPath)) return false;

            var srcInfo = new FileInfo(fullPath);
            using var fs = new FileStream(cachePath, FileMode.Open, FileAccess.Read);
            using var br = new BinaryReader(fs);

            if (br.ReadInt32() != SpineTexCacheMagic) return false;
            long srcSize = br.ReadInt64();
            long srcWriteTicks = br.ReadInt64();
            if (srcSize != srcInfo.Length || srcWriteTicks != srcInfo.LastWriteTimeUtc.Ticks) return false;

            int width = br.ReadInt32();
            int height = br.ReadInt32();
            var format = (TextureFormat)br.ReadInt32();
            int dataLen = br.ReadInt32();
            byte[] data = br.ReadBytes(dataLen);
            if (data.Length != dataLen) return false;

            tex = new Texture2D(width, height, format, false);
            tex.name = Path.GetFileNameWithoutExtension(fullPath);
            tex.LoadRawTextureData(data);
            tex.Apply(false, false);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"AssetsLoader texture cache read failed for [{cachePath}]: {e.Message}");
            tex = null;
            return false;
        }
    }

    private static void WriteTextureCacheAsync(string fullPath, string cachePath, Texture2D tex)
    {
        // admission and tracking happen on this frame, so an update can never start replacing files between them
        if (!ContentIOOpen) return;

        FileInfo srcInfo;
        byte[] data;
        try
        {
            srcInfo = new FileInfo(fullPath);
            data = tex.GetRawTextureData();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"AssetsLoader texture cache prepare failed for [{cachePath}]: {e.Message}");
            return;
        }

        long srcSize = srcInfo.Length;
        long srcWriteTicks = srcInfo.LastWriteTimeUtc.Ticks;
        int width = tex.width;
        int height = tex.height;
        int format = (int)tex.format;

        TrackCacheWrite(Task.Run(() =>
        {
            try
            {
                using var fs = new FileStream(cachePath, FileMode.Create, FileAccess.Write);
                using var bw = new BinaryWriter(fs);
                bw.Write(SpineTexCacheMagic);
                bw.Write(srcSize);
                bw.Write(srcWriteTicks);
                bw.Write(width);
                bw.Write(height);
                bw.Write(format);
                bw.Write(data.Length);
                bw.Write(data);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"AssetsLoader texture cache write failed for [{cachePath}]: {e.Message}");
            }
        }));
    }
}
