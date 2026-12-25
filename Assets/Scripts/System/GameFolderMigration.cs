using System;
using System.IO;
using UnityEngine;

// Folders earlier versions kept in persistentDataPath (on the system drive) and that now sit in the game folder.
public static class GameFolderMigration
{
    static readonly string[] Folders = { "ComboKnowledge", "DuelLogs" };

    // Main thread, at boot, before anything reads these folders.
    public static void Run()
    {
        string gameRoot = Directory.GetParent(Application.dataPath).FullName;
        for (int i = 0; i < Folders.Length; i++)
        {
            string source = Path.Combine(Application.persistentDataPath, Folders[i]);
            try { MoveFolder(source, Path.Combine(gameRoot, Folders[i])); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not move {source} to the game folder: {ex.Message}");
            }
        }
        // A cache the game rebuilds (DefTextCache): deleted, not moved.
        string oldTextCache = Path.Combine(Application.persistentDataPath, "DefTextCache.bin");
        try { File.Delete(oldTextCache); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Debug.LogWarning($"Could not delete {oldTextCache}: {ex.Message}");
        }
    }

    // Moves file by file: the folders may be on different drives. A file the game folder already has is never
    // overwritten, and the old one stays where it is. Only emptied folders are removed.
    static void MoveFolder(string source, string target)
    {
        if (!Directory.Exists(source)) return;
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            string destination = Path.Combine(target, Path.GetFileName(file));
            if (!File.Exists(destination)) File.Move(file, destination);
        }
        foreach (var folder in Directory.GetDirectories(source))
            MoveFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
        if (Directory.GetFileSystemEntries(source).Length == 0) Directory.Delete(source);
    }
}
