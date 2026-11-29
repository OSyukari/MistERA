using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Raw (unpatched) text of every def json file, packed into one file so a cold boot reads it sequentially instead of
/// seeking to each small file (slow on HDDs). An entry is reused only while the file's size and last write time match.
/// Mod patches are applied after reading (ModLoader.ReadPatched), so the cache never holds patched text.
/// Begin before reading, End after: End rewrites the pack when anything was read from disk or a cached file was not
/// read this boot (deleted, or its mod disabled), then releases the texts.
/// </summary>
public static class DefTextCache
{
    const int FormatVersion = 1;
    const string Magic = "MEDC";

    struct Entry
    {
        public long length;
        public long lastWriteTicks;
        public string text;
    }

    static Dictionary<string, Entry> cached;
    static Dictionary<string, Entry> used;
    static bool dirty;
    static int hits;
    static int misses;

    // editor: per project, next to the import cache; player: per user, the install folder may be read-only
    static string CachePath
    {
        get
        {
#if UNITY_EDITOR
            return Directory.GetParent(Application.dataPath).FullName + "/Library/DefTextCache.bin";
#else
            return Application.persistentDataPath + "/DefTextCache.bin";
#endif
        }
    }

    public static void Begin()
    {
        cached = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        used = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        dirty = false;
        hits = 0;
        misses = 0;

        string path = CachePath;
        if (!File.Exists(path)) return;
        try
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            using (var reader = new BinaryReader(stream, Encoding.UTF8))
            {
                if (reader.ReadString() != Magic || reader.ReadInt32() != FormatVersion) return;
                int count = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    string file = reader.ReadString();
                    var entry = new Entry
                    {
                        length = reader.ReadInt64(),
                        lastWriteTicks = reader.ReadInt64(),
                        text = reader.ReadString(),
                    };
                    cached[file] = entry;
                }
            }
        }
        catch (Exception e)
        {
            // corrupt or truncated: start over, End writes a fresh pack
            Debug.LogWarning($"DefTextCache: cannot read [{path}], rebuilding: {e.Message}");
            cached.Clear();
        }
    }

    /// <summary>File.ReadAllText, served from the pack when the file is unchanged. Without Begin, reads the file.</summary>
    public static string ReadAllText(FileInfo file)
    {
        if (used == null) return File.ReadAllText(file.FullName);

        string key = file.FullName;
        long length = file.Length;
        long ticks = file.LastWriteTimeUtc.Ticks;
        if (cached.TryGetValue(key, out var entry) && entry.length == length && entry.lastWriteTicks == ticks)
        {
            hits++;
        }
        else
        {
            entry = new Entry { length = length, lastWriteTicks = ticks, text = File.ReadAllText(key) };
            dirty = true;
            misses++;
        }
        used[key] = entry;
        return entry.text;
    }

    public static void End()
    {
        if (used == null) return;
        // a cached file not read this boot is gone (or its mod disabled): drop it
        if (!dirty)
        {
            foreach (var key in cached.Keys)
            {
                if (!used.ContainsKey(key)) { dirty = true; break; }
            }
        }
        if (dirty) Save();
        Debug.Log($"DefTextCache: {hits} files from cache, {misses} read from disk{(dirty ? ", cache rewritten" : "")}");
        cached = null;
        used = null;
    }

    static void Save()
    {
        string path = CachePath;
        string temp = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write(Magic);
                writer.Write(FormatVersion);
                writer.Write(used.Count);
                foreach (var pair in used)
                {
                    writer.Write(pair.Key);
                    writer.Write(pair.Value.length);
                    writer.Write(pair.Value.lastWriteTicks);
                    writer.Write(pair.Value.text);
                }
            }
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        catch (Exception e)
        {
            // only costs the next boot its speed
            Debug.LogWarning($"DefTextCache: cannot write [{path}]: {e.Message}");
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }
}
