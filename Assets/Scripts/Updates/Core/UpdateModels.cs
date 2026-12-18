using System.Collections.Generic;

namespace MistEra.Updates
{
    [System.Serializable]
    public class BuildInfo
    {
        public int schema = 1;
        public string buildId;
        public long buildNumber;
        public string version;
        public string platform = "windows-x64";
        public string channel = "full";
        public int minimumUpdaterProtocol = 1;
        public string executable;
    }

    [System.Serializable]
    public class GameRelease : BuildInfo
    {
        public string releaseTag;
        public string asset;
        public long size;
        public string sha256;
        // the release's password-protected 7z; payloadRoot is the build folder name at the archive root
        public string archiveFormat = "7z";
        public string payloadRoot;
    }

    [System.Serializable]
    public class ModCatalog
    {
        public int schema = 2;
        public List<ModPackage> packages = new List<ModPackage>();
    }

    /// <summary>catalog-text.json: each package's About name/description resolved through its About Dictionary, per
    /// language (the game has no dictionary of mods that are not installed). A separate file because released builds read
    /// catalog-v2.json with a strict schema; display text only.</summary>
    [System.Serializable]
    public class ModCatalogText
    {
        public int schema = 1;
        // package id -> text
        public Dictionary<string, ModPackageText> packages = new Dictionary<string, ModPackageText>();
    }

    [System.Serializable]
    public class ModPackageText
    {
        // language ("zh-cn", "en-us", "default") -> text
        public Dictionary<string, string> name = new Dictionary<string, string>();
        public Dictionary<string, string> description = new Dictionary<string, string>();
        // optional per-version update note resolved from About Dictionary key "<ModID>.<version>"
        public Dictionary<string, string> updateNote = new Dictionary<string, string>();
    }

    [System.Serializable]
    public class ModPackage
    {
        public string id, kind, group, modId, name, description, author, version;
        public List<string> dependencies = new List<string>();
        public List<string> roots = new List<string>();
        public List<UpdateFile> sharedFiles = new List<UpdateFile>();
        public string asset;
        public long size;
        public string sha256;
        // the package's unencrypted 7z, rooted at Mods/ ("zip" only in receipts installed before 7z packages)
        public string archiveFormat = "7z";
        public long minimumBuild, maximumBuild;
        public string channel;
    }

    [System.Serializable]
    public class UpdateFile
    {
        public string path, sha256;
        public long size;
    }

    [System.Serializable]
    public class FileInventory
    {
        public int schema = 1;
        public List<UpdateFile> files = new List<UpdateFile>();
    }

    [System.Serializable]
    public class PackageReceipt
    {
        public ModPackage package;
        public List<UpdateFile> files = new List<UpdateFile>();
    }
}
