using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

internal sealed partial class Program
{
    private static readonly Lazy<Dictionary<int,string>> Descriptions = new(ReadDescriptions);

    // MDPro3's local, user-installed English data. Use Windows' SQLite reader
    // in read-only mode, with no dependency on the working directory.
    private static Dictionary<int,string> ReadDescriptions()
    {
        var descriptions = new Dictionary<int,string>();
        string path = Path.Combine(Environment.GetEnvironmentVariable("MDPRO3_HOME") ?? @"D:\Game\MDPro3",
            "Data", "locales", "en-US", "cards.cdb");
        if (!OperatingSystem.IsWindows() || !File.Exists(path)) return descriptions;
        IntPtr db = default, query = default;
        try
        {
            if (sqlite3_open_v2(path, out db, 1, IntPtr.Zero) != 0) return descriptions;
            string sql = "SELECT id, [desc] FROM texts WHERE id IN (" + string.Join(",", ArtIds.Value) + ")";
            if (sqlite3_prepare_v2(db, sql, -1, out query, IntPtr.Zero) != 0) return descriptions;
            while (sqlite3_step(query) == 100)
                descriptions[sqlite3_column_int(query, 0)] = Marshal.PtrToStringUTF8(sqlite3_column_text(query, 1)) ?? "";
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Console.Error.WriteLine("Card descriptions unavailable: " + ex.Message);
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
