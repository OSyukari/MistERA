using Newtonsoft.Json;

/// <summary>The app's inputs, kept between runs in %LocalAppData%/MistEra/ImageClassifier/settings.json.
/// Defaults match the Unity tool's ImageClassifierSettings and window.</summary>
sealed class Settings
{
    public const string DefaultModel = "wd-eva02-large-tagger-v3";

    /// <summary>Mods root (Mods/Assetpacks, Mods/&lt;mod&gt;/Assetpacks) or any folder walked like an Assetpacks folder.</summary>
    public string root = "";
    public string rulesPath = "";
    public string modelsFolder = "";
    public string model = DefaultModel;
    public float threshold = 0.2f;
    public float characterThreshold = 0.85f;
    public int batchSize = 16;
    public bool retag = false;
    /// <summary>Game dump with COMs.list for the character pairing view. Defaults to DebugDumps/MasterList.json above the exe.</summary>
    public string masterListPath = "";
    /// <summary>characterDBs.json: characters and the folders their portraits use.</summary>
    public string characterDbPath = "";
    /// <summary>Work folders (root-relative names) that are not ticked; every other folder is.</summary>
    public List<string> unselected = new();
    /// <summary>Move / Rename: 0 = per folder (low confidence from a step's 2nd pass on), 1 = confident only, 2 = include low confidence.</summary>
    public int lowConfidenceMode = 0;
    public bool deleteEmptyFolders = true;
    /// <summary>Analysis: the rules place images in category folders again (folderDecides off).</summary>
    public bool reclassifySorted = false;

    public static readonly string DataDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MistEra", "ImageClassifier");
    static string FilePath => Path.Combine(DataDirectory, "settings.json");

    public static Settings Load()
    {
        Settings settings = null;
        try
        {
            if (File.Exists(FilePath)) settings = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(FilePath));
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException) { }
        settings ??= new Settings();
        settings.unselected ??= new List<string>();
        if (string.IsNullOrWhiteSpace(settings.root)) settings.root = FindAbove(Directory.Exists, "Mods");
        if (string.IsNullOrWhiteSpace(settings.rulesPath)) settings.rulesPath = FindAbove(File.Exists, "Mods", "Assetpacks", "Image_Generation_Config.json");
        if (string.IsNullOrWhiteSpace(settings.masterListPath)) settings.masterListPath = FindAbove(File.Exists, "DebugDumps", "MasterList.json");
        if (string.IsNullOrWhiteSpace(settings.characterDbPath)) settings.characterDbPath = FindAbove(File.Exists, "Mods", "Assetpacks", "characterDBs.json");
        if (string.IsNullOrWhiteSpace(settings.modelsFolder)) settings.modelsFolder = Path.Combine(AppContext.BaseDirectory, "models");
        if (string.IsNullOrWhiteSpace(settings.model)) settings.model = DefaultModel;
        return settings;
    }

    public void Save()
    {
        Directory.CreateDirectory(DataDirectory);
        File.WriteAllText(FilePath, JsonConvert.SerializeObject(this, Formatting.Indented));
    }

    /// <summary>A game file or folder (eg. Mods/Assetpacks/Image_Generation_Config.json) beside or above the exe (Tools/ImageClassifier
    /// sits in the game folder); "" when there is none.</summary>
    static string FindAbove(Func<string, bool> exists, params string[] relative)
    {
        for (var parent = new DirectoryInfo(AppContext.BaseDirectory); parent != null; parent = parent.Parent)
        {
            string path = Path.Combine(parent.FullName, Path.Combine(relative));
            if (exists(path)) return path;
        }
        return "";
    }
}
