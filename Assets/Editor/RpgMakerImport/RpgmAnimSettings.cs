using UnityEditor;

/// <summary>How "Extract all" plays numbered picture sequences that no event command references.</summary>
public enum RpgmDiskOnlyMode { ForwardLoop, PingPongLoop, ForwardOnce }

/// <summary>
/// RPG Maker animation import settings (Docs/Assets/Plan_RpgMakerAnimConvert.md), stored per machine in EditorPrefs.
/// Tool paths are relative to the project root or absolute.
/// </summary>
public static class RpgmAnimSettings
{
    const string Prefix = "MistEra.RpgmAnim.";
    public const string DefaultImg2WebpPath = "Tools/libwebp/img2webp.exe";
    public const string DefaultCwebpPath = "Tools/libwebp/cwebp.exe";

    public static string GameFolder
    {
        get => EditorPrefs.GetString(Prefix + "GameFolder", "");
        set => EditorPrefs.SetString(Prefix + "GameFolder", value);
    }

    public static string OutputFolder
    {
        get => EditorPrefs.GetString(Prefix + "OutputFolder", "");
        set => EditorPrefs.SetString(Prefix + "OutputFolder", value);
    }

    public static string Img2WebpPath
    {
        get => EditorPrefs.GetString(Prefix + "Img2WebpPath", DefaultImg2WebpPath);
        set => EditorPrefs.SetString(Prefix + "Img2WebpPath", value);
    }

    public static string CwebpPath
    {
        get => EditorPrefs.GetString(Prefix + "CwebpPath", DefaultCwebpPath);
        set => EditorPrefs.SetString(Prefix + "CwebpPath", value);
    }

    /// <summary>Lossy WebP quality 0-100.</summary>
    public static float Quality
    {
        get => EditorPrefs.GetFloat(Prefix + "Quality", 90f);
        set => EditorPrefs.SetFloat(Prefix + "Quality", value);
    }

    /// <summary>libwebp compression method 0 (fast) - 6 (slowest).</summary>
    public static int Method
    {
        get => EditorPrefs.GetInt(Prefix + "Method", 4);
        set => EditorPrefs.SetInt(Prefix + "Method", value);
    }

    /// <summary>Frames at 60 fps per cell for sequences without timing data.</summary>
    public static int DiskOnlyTicks
    {
        get => EditorPrefs.GetInt(Prefix + "DiskOnlyTicks", 2);
        set => EditorPrefs.SetInt(Prefix + "DiskOnlyTicks", value);
    }

    public static RpgmDiskOnlyMode DiskOnlyMode
    {
        get => (RpgmDiskOnlyMode)EditorPrefs.GetInt(Prefix + "DiskOnlyMode", (int)RpgmDiskOnlyMode.ForwardLoop);
        set => EditorPrefs.SetInt(Prefix + "DiskOnlyMode", (int)value);
    }

    public static bool Overwrite
    {
        get => EditorPrefs.GetBool(Prefix + "Overwrite", false);
        set => EditorPrefs.SetBool(Prefix + "Overwrite", value);
    }

    /// <summary>Off: Extract all exports only animations referenced by events/plugins. On: also exports unreferenced numbered disk groups.</summary>
    public static bool IncludeDiskOnly
    {
        get => EditorPrefs.GetBool(Prefix + "IncludeDiskOnly", false);
        set => EditorPrefs.SetBool(Prefix + "IncludeDiskOnly", value);
    }

    /// <summary>On: writes exported files, report and manifest into &lt;GameFolder&gt;/_animation/ instead of OutputFolder.</summary>
    public static bool UseAnimationSubfolder
    {
        get => EditorPrefs.GetBool(Prefix + "UseAnimationSubfolder", false);
        set => EditorPrefs.SetBool(Prefix + "UseAnimationSubfolder", value);
    }

    /// <summary>Off: preserve original subfolders under output. On: place all exported WebPs in a flat list.</summary>
    public static bool FlattenOutput
    {
        get => EditorPrefs.GetBool(Prefix + "FlattenOutput", false);
        set => EditorPrefs.SetBool(Prefix + "FlattenOutput", value);
    }

    /// <summary>On: also list standalone 1-frame pictures in the scan report so they can be batch-extracted as PNG.</summary>
    public static bool IncludeStills
    {
        get => EditorPrefs.GetBool(Prefix + "IncludeStills", false);
        set => EditorPrefs.SetBool(Prefix + "IncludeStills", value);
    }

    /// <summary>0 = Extract Images, 1 = Assemble WebP.</summary>
    public static int ActiveMode
    {
        get => EditorPrefs.GetInt(Prefix + "ActiveMode", 0);
        set => EditorPrefs.SetInt(Prefix + "ActiveMode", value);
    }

    /// <summary>0 = Folder (2nd pass), 1 = RPG Maker Auto-Scan.</summary>
    public static int AssembleSource
    {
        get => EditorPrefs.GetInt(Prefix + "AssembleSource", 0);
        set => EditorPrefs.SetInt(Prefix + "AssembleSource", value);
    }

    /// <summary>Source folder of extracted PNGs for manual 2nd-pass WebP assembly.</summary>
    public static string AssembleInputFolder
    {
        get => EditorPrefs.GetString(Prefix + "AssembleInputFolder", "");
        set => EditorPrefs.SetString(Prefix + "AssembleInputFolder", value);
    }

    /// <summary>0 = BySubfolder, 1 = ByFilenamePrefix.</summary>
    public static int FolderGroupMode
    {
        get => EditorPrefs.GetInt(Prefix + "FolderGroupMode", 0);
        set => EditorPrefs.SetInt(Prefix + "FolderGroupMode", value);
    }

    /// <summary>Newline-separated custom fixed prefixes for Folder scan (format: "prefix" or "SetName = prefix").</summary>
    public static string FolderCustomPrefixes
    {
        get => EditorPrefs.GetString(Prefix + "FolderCustomPrefixes", "");
        set => EditorPrefs.SetString(Prefix + "FolderCustomPrefixes", value);
    }
}
