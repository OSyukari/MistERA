using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace MistEra.Duels
{
internal static class LocalCardText
{
    private static Dictionary<int,string> descriptions;
    private static readonly Dictionary<string, Dictionary<uint, string>> systemStrings =
        new Dictionary<string, Dictionary<uint, string>>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Dictionary<uint, string[]>> cardStrings =
        new Dictionary<string, Dictionary<uint, string[]>>(StringComparer.OrdinalIgnoreCase);

    private static string ActiveMdproLocale()
    {
        var locale = LocalizeDictionary.Instance?.Index?.cachedLang;
        return string.Equals(locale, "zh-cn", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en-US";
    }

    // Resolves an ocgcore description id (system string from strings.conf, or aux.Stringid(code, idx) from cards.cdb).
    public static string GetHintDescription(uint desc)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        if (desc == 0) return string.Empty;
        string locale = ActiveMdproLocale();
        var sys = GetSystemStrings(locale);
        if (sys.TryGetValue(desc, out string sysText) && !string.IsNullOrEmpty(sysText))
            return sysText;
        if (desc >= 16)
        {
            uint code = desc >> 4;
            int idx = (int)(desc & 0xf);
            string[] strs = GetCardStrings(locale, code);
            if (strs != null && idx < strs.Length && !string.IsNullOrEmpty(strs[idx]))
                return strs[idx];
        }
#endif
        return string.Empty;
    }

    private static Dictionary<uint, string> GetSystemStrings(string locale)
    {
        if (systemStrings.TryGetValue(locale, out var map)) return map;
        map = new Dictionary<uint, string>();
        systemStrings[locale] = map;
        string home = Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3";
        string path = Path.Combine(home, "Data", "locales", locale, "strings.conf");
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
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            UnityEngine.Debug.LogWarning("Card system strings unavailable: " + ex.Message);
        }
        return map;
    }

    private static string[] GetCardStrings(string locale, uint code)
    {
        if (!cardStrings.TryGetValue(locale, out var cache))
            cardStrings[locale] = cache = new Dictionary<uint, string[]>();
        if (cache.TryGetValue(code, out var existing)) return existing;
        string home = Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3";
        string path = Path.Combine(home, "Data", "locales", locale, "cards.cdb");
        if (!File.Exists(path)) { cache[code] = null; return null; }
        string[] result = null;
        IntPtr db = default, query = default;
        try
        {
            if (sqlite3_open_v2(path, out db, 1, IntPtr.Zero) == 0)
            {
                string sql = "SELECT str1,str2,str3,str4,str5,str6,str7,str8,str9,str10,str11,str12,str13,str14,str15,str16 FROM texts WHERE id=" + code;
                if (sqlite3_prepare_v2(db, sql, -1, out query, IntPtr.Zero) == 0 && sqlite3_step(query) == 100)
                {
                    result = new string[16];
                    for (int i = 0; i < 16; i++)
                        result[i] = Marshal.PtrToStringUTF8(sqlite3_column_text(query, i)) ?? string.Empty;
                }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
        {
            UnityEngine.Debug.LogWarning("Card hint strings unavailable: " + ex.Message);
        }
        finally
        {
            if (query != IntPtr.Zero) sqlite3_finalize(query);
            if (db != IntPtr.Zero) sqlite3_close(db);
        }
        cache[code] = result;
        return result;
    }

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
