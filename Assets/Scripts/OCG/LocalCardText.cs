using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace MistEra.Duels
{
internal static class LocalCardText
{
    private static Dictionary<int,string> descriptions;

    // Optional read-only lookup for standard cards without a local description.
    public static string Get(int id)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        var locale = LocalizeDictionary.Instance?.Index?.cachedLang;
        if (locale == null || locale == "zh-cn") return string.Empty;
        return GetEnglish(id);
#else
        return string.Empty;
#endif
    }

    // Read-only English description lookup independent of the active UI language (used by card search).
    public static string GetEnglish(int id)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        descriptions ??= ReadDescriptions();
        if (descriptions.TryGetValue(id, out string value)) return value;
#endif
        return string.Empty;
    }

    private static Dictionary<int,string> ReadDescriptions()
    {
        var descriptions = new Dictionary<int,string>();
        string path = Path.Combine(Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3",
            "Data", "locales", "en-US", "cards.cdb");
        if (!File.Exists(path) || DuelCatalog.Current == null) return descriptions;
        var ids = new List<int>();
        foreach (var card in DuelCatalog.Current.AllCards)
            if (string.IsNullOrEmpty(card.desc) && card.id > 0) ids.Add(card.id);
        if (ids.Count == 0) return descriptions;
        IntPtr db = default, query = default;
        try
        {
            if (sqlite3_open_v2(path, out db, 1, IntPtr.Zero) != 0) return descriptions;
            string sql = "SELECT id, [desc] FROM texts WHERE id IN (" + string.Join(",", ids) + ")";
            if (sqlite3_prepare_v2(db, sql, -1, out query, IntPtr.Zero) != 0) return descriptions;
            while (sqlite3_step(query) == 100)
                descriptions[sqlite3_column_int(query, 0)] = Marshal.PtrToStringUTF8(sqlite3_column_text(query, 1)) ?? "";
        }
        catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
        {
            UnityEngine.Debug.LogWarning("Card descriptions unavailable: " + ex.Message);
        }
        finally
        {
            if (query != IntPtr.Zero) sqlite3_finalize(query);
            if (db != IntPtr.Zero) sqlite3_close(db);
        }
        return descriptions;
    }

    [DllImport("winsqlite3")] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3")] private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out IntPtr statement, IntPtr tail);
    [DllImport("winsqlite3")] private static extern int sqlite3_step(IntPtr statement);
    [DllImport("winsqlite3")] private static extern int sqlite3_column_int(IntPtr statement, int column);
    [DllImport("winsqlite3")] private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
    [DllImport("winsqlite3")] private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport("winsqlite3")] private static extern int sqlite3_close(IntPtr db);
}
}
