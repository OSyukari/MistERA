using System;
using System.IO;
using Newtonsoft.Json;

public static class PromptPresetStore
{
    public static LLMPresetTemplateData Read(string path)
    {
        try
        {
            var preset = JsonConvert.DeserializeObject<LLMPresetTemplateData>(File.ReadAllText(path), UtilityEX.SerializerSettings);
            if (preset == null) UnityEngine.Debug.LogWarning($"Skipping empty prompt preset at {path}.");
            return preset;
        }
        catch (Exception ex) when (PlayerFileName.IsFileError(ex) || ex is JsonException)
        {
            UnityEngine.Debug.LogWarning($"Skipping unreadable prompt preset at {path}: {ex.Message}");
            return null;
        }
    }

    public static bool ValidId(string id) =>
        PlayerFileName.ValidJsonStem(id) && id == id.Trim() && !id.EndsWith(".", StringComparison.Ordinal) &&
        !string.Equals(id, scr_System_CentralControl.DefaultPresetID, StringComparison.OrdinalIgnoreCase);

    static string PresetPath(string directory, string id)
    {
        if (!ValidId(id)) throw new ArgumentException("Invalid prompt preset name.");
        if (id.Length > PlayerFileName.MaxStemLength(directory)) throw new PathTooLongException();
        return Path.Combine(directory, id + ".json");
    }

    // Only the exact file loaded into the editor may be replaced or removed.
    static void CheckFiles(string directory, string original, string destination)
    {
        string oldName = Path.GetFileName(original);
        string newName = Path.GetFileName(destination);
        bool found = original == null;
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            string name = Path.GetFileName(file);
            if (name == oldName)
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked prompt presets cannot be edited.");
                found = true;
            }
            else if (string.Equals(name, newName, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Another prompt preset already uses this name.");
        }
        if (!found) throw new FileNotFoundException("The selected prompt preset no longer exists.");
    }

    public static void Save(string directory, string oldId, string id, LLMPresetTemplateData data)
    {
        string path = PresetPath(directory, id);
        string original = oldId == null ? null : PresetPath(directory, oldId);
        string json = JsonConvert.SerializeObject(data, Formatting.Indented, UtilityEX.SerializerSettings);
        Directory.CreateDirectory(directory);
        CheckFiles(directory, original, path);
        string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temp, json);
            if (oldId == id) File.Replace(temp, path, null);
            else if (string.Equals(oldId, id, StringComparison.OrdinalIgnoreCase))
            {
                // On Windows both spellings point at the same file. Never delete the old spelling
                // after publishing the new one. Keep the old content until the move succeeds.
                string backup = temp + ".bak";
                File.Move(original, backup);
                try { File.Move(temp, path); }
                catch
                {
                    File.Move(backup, original);
                    throw;
                }
                // The new file is already committed. A cleanup error must not leave the UI
                // targeting the previous spelling or invite a second rename.
                try { File.Delete(backup); }
                catch (Exception ex) when (PlayerFileName.IsFileError(ex))
                {
                    UnityEngine.Debug.LogWarning("Could not remove prompt preset backup: " + ex.Message);
                }
            }
            else
            {
                File.Move(temp, path);
                if (original != null)
                {
                    try { File.Delete(original); }
                    catch
                    {
                        File.Delete(path);
                        throw;
                    }
                }
            }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static void Delete(string directory, string id)
    {
        string path = PresetPath(directory, id);
        CheckFiles(directory, path, null);
        File.Delete(path);
    }
}
