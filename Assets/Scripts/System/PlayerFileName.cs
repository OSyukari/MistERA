using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// Shared by Unity and the standalone deck calculator. Callers supply the stem without ".json".
public static class PlayerFileName
{
    static readonly Regex Device = new Regex(
        @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³]) *(?:\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool InvalidCharacter(char c) => char.IsControl(c) || "<>:\"/\\|?*".IndexOf(c) >= 0;

    // Unity's Windows file streams cannot reliably reopen paths over MAX_PATH, even
    // when a move to the same destination succeeds. Reserve the separator and ".json".
    public static int MaxStemLength(string directory) =>
        Path.DirectorySeparatorChar == '\\' ? Math.Min(250, 259 - directory.Length - 6) : 250;

    public static bool ValidJsonStem(string stem)
    {
        if (string.IsNullOrEmpty(stem) || stem.Length > 250 || Device.IsMatch(stem)) return false;
        foreach (char c in stem)
            if (InvalidCharacter(c)) return false;
        return Path.DirectorySeparatorChar == '\\' || Encoding.UTF8.GetByteCount(stem) <= 250;
    }

    public static bool IsFileError(Exception ex) =>
        ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
        ex is NotSupportedException || ex is System.Security.SecurityException;
}
