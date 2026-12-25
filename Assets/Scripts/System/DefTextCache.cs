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
    static string readStatus;
    static int newPaths, sizeOnly, timestampOnly, bothChanged;

    // editor: per project, next to the import cache; player: in the game folder, one per game copy (entries are keyed by
    // full path, so copies sharing one file would drop each other's). A read-only game folder only means no cache.
    static string CachePath
    {
        get
        {
#if UNITY_EDITOR
            return Directory.GetParent(Application.dataPath).FullName + "/Library/DefTextCache.bin";
#else
            return Directory.GetParent(Application.dataPath).FullName + "/DefTextCache.bin";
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
        newPaths = sizeOnly = timestampOnly = bothChanged = 0;

        string path = CachePath;
        try
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            using (var reader = new BinaryReader(stream, Encoding.UTF8))
            {
                if (reader.ReadString() != Magic) { readStatus = "invalid magic"; return; }
                int version = reader.ReadInt32();
                if (version != FormatVersion) { readStatus = $"version {version}, expected {FormatVersion}"; return; }
                int count = reader.ReadInt32();
                if (count < 0) { readStatus = "invalid entry count"; return; }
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
                readStatus = "loaded";
            }
        }
        catch (FileNotFoundException) { readStatus = "missing file"; }
        catch (DirectoryNotFoundException) { readStatus = "missing directory"; }
        catch (Exception e)
        {
            readStatus = $"read failed ({e.GetType().Name})";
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
        bool found = cached.TryGetValue(key, out var entry);
        if (found && entry.length == length && entry.lastWriteTicks == ticks)
        {
            hits++;
        }
        else
        {
            if (readStatus == "loaded")
            {
                if (!found) newPaths++;
                else if (entry.length == length) timestampOnly++;
                else if (entry.lastWriteTicks == ticks) sizeOnly++;
                else bothChanged++;
            }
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
        string writeStatus = !dirty ? "unchanged" : Save() ? "rewritten" : "write failed";
        string reasons = readStatus == "loaded"
            ? $"unknown path={newPaths}, size only={sizeOnly}, timestamp only={timestampOnly}, both={bothChanged}"
            : $"cache unavailable={misses}";
        Debug.Log($"DefTextCache: {hits} files from cache, {misses} read from disk | read={readStatus}, " +
            $"entries={cached.Count}, used={used.Count} | misses: {reasons} | write={writeStatus} | path={CachePath}");
        cached = null;
        used = null;
    }

    static bool Save()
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
            return true;
        }
        catch (Exception e)
        {
            // only costs the next boot its speed
            Debug.LogWarning($"DefTextCache: cannot write [{path}]: {e.Message}");
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            return false;
        }
    }
}
