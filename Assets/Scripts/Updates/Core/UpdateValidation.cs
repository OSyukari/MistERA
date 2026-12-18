using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MistEra.Updates
{
    public static class UpdateValidation
    {
        public const long MaximumFileSize = 16L * 1024 * 1024 * 1024;
        public const long MaximumExpandedSize = 64L * 1024 * 1024 * 1024;
        public const int MaximumFiles = 200000;

        internal static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        internal static void Text(string value, string field, int limit = 512)
        {
            Require(!string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl), "Invalid " + field);
        }

        internal static void Digest(string hash)
        {
            Require(hash != null && Regex.IsMatch(hash, "\\A[0-9a-fA-F]{64}\\z"), "Invalid SHA-256");
        }

        public static string RelativePath(string relative)
        {
            Require(!string.IsNullOrEmpty(relative) && relative.Length <= 240, "Invalid relative path length");
            Require(!relative.Contains('\\') && !relative.StartsWith("/", StringComparison.Ordinal), "Noncanonical path");
            foreach (string part in relative.Split('/'))
            {
                Require(part.Length > 0 && part != "." && part != ".." && !part.EndsWith(".", StringComparison.Ordinal) && !part.EndsWith(" ", StringComparison.Ordinal), "Unsafe path component");
                Require(!part.Any(c => char.IsControl(c) || "<>:\"|?*".Contains(c)), "Invalid Windows path character");
                string stem = part.Split('.')[0].TrimEnd(' ');
                Require(!Regex.IsMatch(stem, "\\A(CON|PRN|AUX|NUL|CLOCK\\$|CONIN\\$|CONOUT\\$|COM[1-9¹²³]|LPT[1-9¹²³])\\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "Reserved Windows device path");
            }
            return relative;
        }

        // Check every existing ancestor, including ancestors above the supplied root.
        internal static void NoLinks(string path) => NoLinks(path, null);

        /// <param name="verified">Optional per-operation cache of directories already checked (with all their ancestors):
        /// the walk stops at the first one, so a batch of files in the same folders costs one attribute read per file.</param>
        internal static void NoLinks(string path, HashSet<string> verified)
        {
            string current = Path.GetFullPath(path);
            List<string> checkedDirectories = null;
            while (!string.IsNullOrEmpty(current) && (verified == null || !verified.Contains(current)))
            {
                try
                {
                    FileAttributes attributes = File.GetAttributes(current);
                    Require((attributes & FileAttributes.ReparsePoint) == 0, "Links/reparse points are forbidden: " + current);
                    if (verified != null && (attributes & FileAttributes.Directory) != 0) (checkedDirectories ??= new List<string>()).Add(current);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                current = Path.GetDirectoryName(current);
            }
            // cached only once the whole chain passed
            if (checkedDirectories != null) for (int i = 0; i < checkedDirectories.Count; i++) verified.Add(checkedDirectories[i]);
        }

        public static HashSet<string> LinkCache() => new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Folder name under .updates/transactions: a GUID ("N"/"D" form), or the 12-hex-digit id of a mod batch
        /// (short to keep staged mod paths under Windows' 260-character limit).</summary>
        public static bool TransactionId(string id)
        {
            return id != null && (Guid.TryParseExact(id, "N", out _) || Guid.TryParseExact(id, "D", out _) || Regex.IsMatch(id, "\\A[0-9a-f]{12}\\z"));
        }

        public static string Resolve(string root, string relative) => Resolve(root, relative, null);

        /// <param name="verified">Optional link-check cache (LinkCache) shared by one operation's many resolves.</param>
        public static string Resolve(string root, string relative, HashSet<string> verified)
        {
            RelativePath(relative);
            string canonical = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string result = Path.GetFullPath(Path.Combine(canonical, relative.Replace('/', Path.DirectorySeparatorChar)));
            Require(result.StartsWith(canonical, StringComparison.OrdinalIgnoreCase), "Path escapes root");
            NoLinks(result, verified);
            return result;
        }

        private static void Asset(string asset, long size, string hash, string format, string expectedFormat, string legacyFormat = null)
        {
            RelativePath(asset);
            Require(!asset.Contains('/') && (format == expectedFormat || (legacyFormat != null && format == legacyFormat)) && size > 0 && size <= MaximumExpandedSize, "Invalid archive metadata");
            Digest(hash);
        }

        public static void ValidateBuild(GameRelease build)
        {
            ValidateBuildInfo(build);
            Text(build.releaseTag, "releaseTag");
            Asset(build.asset, build.size, build.sha256, build.archiveFormat, "7z");
            Require(build.payloadRoot != null && !build.payloadRoot.Contains('/'), "Unsupported game payload root");
            RelativePath(build.payloadRoot);
        }

        public static void ValidateBuildInfo(BuildInfo build)
        {
            Require(build != null && build.schema == 1 && build.buildNumber > 0 && build.minimumUpdaterProtocol == 1, "Unsupported build metadata/protocol");
            Text(build.buildId, "buildId"); Text(build.version, "version");
            Require(build.platform == "windows-x64" && (build.channel == "full" || build.channel == "safe"), "Unsupported platform/channel");
            RelativePath(build.executable);
            Require(build.executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), "Invalid executable");
        }

        public static void ValidatePackage(ModPackage package)
        {
            Require(package != null, "Missing package");
            Text(package.id, "id"); RelativePath(package.id);
            Require(!package.id.Contains('/'), "Invalid package id");
            Require(package.kind == "mod" || package.kind == "assetpack", "Unsupported package kind");
            if (package.kind == "mod") Text(package.modId, "modId");
            else Text(package.group, "group");
            // "zip": receipts of packages installed before packages moved to 7z (7z.exe extracts either format)
            Asset(package.asset, package.size, package.sha256, package.archiveFormat, "7z", "zip");
            Require(package.minimumBuild >= 0 && package.maximumBuild >= 0 && (package.maximumBuild == 0 || package.maximumBuild >= package.minimumBuild), "Invalid build bounds");
            Require(string.IsNullOrEmpty(package.channel) || package.channel == "full" || package.channel == "safe", "Invalid channel");
            Require(package.roots != null && package.roots.Count > 0 && package.roots.Count <= 1000, "Missing/excessive roots");
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in package.roots)
            {
                RelativePath(root);
                Require(roots.Add(root) && !roots.Any(other => other != root && (other.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase) || root.StartsWith(other + "/", StringComparison.OrdinalIgnoreCase))), "Overlapping roots");
            }
            Require(package.dependencies != null && package.dependencies.Count <= 1000, "Invalid dependencies");
            var dependencies = new HashSet<string>(StringComparer.Ordinal);
            foreach (string dependency in package.dependencies) { Text(dependency, "dependency"); Require(dependencies.Add(dependency) && dependency != package.modId, "Duplicate/self dependency"); }
            ValidateFiles(package.sharedFiles);
        }

        public static void ValidateCatalog(ModCatalog catalog)
        {
            Require(catalog != null && catalog.schema == 2 && catalog.packages != null && catalog.packages.Count <= 10000, "Invalid catalog");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var mods = new HashSet<string>(StringComparer.Ordinal);
            var shared = new Dictionary<string, UpdateFile>(StringComparer.OrdinalIgnoreCase);
            var roots = new List<string>();
            foreach (ModPackage package in catalog.packages)
            {
                ValidatePackage(package);
                Require(ids.Add(package.id), "Duplicate package id");
                if (package.kind == "mod") Require(mods.Add(package.modId), "Duplicate ModID");
                foreach (string root in package.roots)
                {
                    Require(!roots.Any(other => other.Equals(root, StringComparison.OrdinalIgnoreCase) || other.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase) || root.StartsWith(other + "/", StringComparison.OrdinalIgnoreCase)), "Overlapping package roots");
                    roots.Add(root);
                }
                foreach (UpdateFile file in package.sharedFiles)
                {
                    if (shared.TryGetValue(file.path, out UpdateFile previous)) Require(previous.path == file.path && previous.size == file.size && previous.sha256.Equals(file.sha256, StringComparison.OrdinalIgnoreCase), "Conflicting shared file");
                    else shared.Add(file.path, file);
                }
            }
            ValidateFiles(shared.Values.ToList());
        }

        public static void ValidateCatalogText(ModCatalogText text)
        {
            Require(text != null && text.schema == 1 && text.packages != null && text.packages.Count <= 10000, "Invalid catalog text");
            foreach (var pair in text.packages)
            {
                Text(pair.Key, "package id");
                Require(pair.Value != null && pair.Value.name != null && pair.Value.description != null &&
                    pair.Value.name.Count <= 32 && pair.Value.description.Count <= 32 &&
                    (pair.Value.updateNote == null || pair.Value.updateNote.Count <= 32), "Invalid package text: " + pair.Key);
                foreach (var name in pair.Value.name) { Text(name.Key, "language", 32); Text(name.Value, "name"); }
                foreach (var description in pair.Value.description)
                {
                    Text(description.Key, "language", 32);
                    Require(!string.IsNullOrWhiteSpace(description.Value) && description.Value.Length <= 8000 &&
                        !description.Value.Any(c => char.IsControl(c) && c != '\n' && c != '\r' && c != '\t'), "Invalid description: " + pair.Key);
                }
                if (pair.Value.updateNote != null)
                {
                    foreach (var note in pair.Value.updateNote)
                    {
                        Text(note.Key, "language", 32);
                        Require(!string.IsNullOrWhiteSpace(note.Value) && note.Value.Length <= 8000 &&
                            !note.Value.Any(c => char.IsControl(c) && c != '\n' && c != '\r' && c != '\t'), "Invalid updateNote: " + pair.Key);
                    }
                }
            }
        }

        /// <param name="hashOptional">Mod install records and transactions: files are tracked by path and size, a hash
        /// only where one is known (shared About files from the catalog, records written by older builds).</param>
        public static void ValidateFiles(List<UpdateFile> files, bool hashOptional = false)
        {
            Require(files != null && files.Count <= MaximumFiles, "Invalid file inventory");
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var spellings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (UpdateFile file in files)
            {
                Require(file != null, "Null inventory file"); RelativePath(file.path);
                if (!hashOptional || file.sha256 != null) Digest(file.sha256);
                Require(file.size >= 0 && file.size <= MaximumFileSize && paths.Add(file.path), "Invalid/duplicate inventory file");
                string prefix = "";
                foreach (string part in file.path.Split('/'))
                {
                    prefix = prefix.Length == 0 ? part : prefix + "/" + part;
                    if (spellings.TryGetValue(prefix, out string spelling)) Require(spelling == prefix, "Inventory case collision");
                    else spellings.Add(prefix, prefix);
                }
                total = checked(total + file.size); Require(total <= MaximumExpandedSize, "Inventory too large");
            }
            foreach (string path in paths)
            {
                int slash = path.IndexOf('/');
                while (slash >= 0) { Require(!paths.Contains(path.Substring(0, slash)), "File/directory collision"); slash = path.IndexOf('/', slash + 1); }
            }
        }
    }
}
