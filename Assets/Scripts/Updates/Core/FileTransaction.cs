using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MistEra.Updates
{
    public sealed class TransactionEntry
    {
        public string path;
        public UpdateFile before, after;
    }

    public sealed class TransactionJournal
    {
        public int schema = 1;
        public string id, installRoot, state;
        // "move": files were renamed, not copied (backup slot i holds the live file it replaced; incoming files left the
        // staged root). null: older copy journals, restored from backup copies.
        public string mode, stagedRoot;
        public List<TransactionEntry> entries = new List<TransactionEntry>();
        // move journals only: whole folders swapped before the file entries (folder backup slot j holds the old folder)
        public List<TransactionFolder> folders;
    }

    public sealed class TransactionFolder
    {
        public string path;
        public int existed;     // 1: a live folder was there and moves to backup slot j
    }

    public static class FileTransaction
    {
        // Only raised during inspection, before the journal or any live change.
        internal sealed class InvalidStageException : IOException
        {
            public InvalidStageException(string message) : base(message) { }
        }

        private const string TemporaryFolder = ".updates/tmp";

        // All public operations own the installation lock. Callers must not hold it recursively.
        // checkpoint runs after durable preparation, each live change, and durable commit.
        /// <param name="folders">Optional exclusive folders replaced whole: the live folder with everything in it moves to the
        /// backup, the staged one (which must hold exactly the incoming files under it) moves in. Files under them are
        /// covered by the swap, not by per-file entries.</param>
        public static string Install(string installRoot, string stagedRoot, FileInventory incoming, FileInventory previous, Action<string> checkpoint = null, Action<float> progress = null, IList<string> folders = null)
        {
            using var gate = UpdateFiles.AcquireLock(installRoot);
            RecoverLocked(installRoot);
            UpdateValidation.Require(incoming != null && incoming.schema == 1 && previous != null && previous.schema == 1, "Invalid transaction inventories");
            UpdateValidation.ValidateFiles(incoming.files, true); UpdateValidation.ValidateFiles(previous.files, true);
            var old = previous.files.ToDictionary(f => f.path, StringComparer.OrdinalIgnoreCase);
            var next = incoming.files.ToDictionary(f => f.path, StringComparer.OrdinalIgnoreCase);
            var journal = new TransactionJournal
            {
                id = Guid.NewGuid().ToString("N"), installRoot = Path.GetFullPath(installRoot), state = "prepared",
                mode = MoveMode, stagedRoot = Path.GetFullPath(stagedRoot)
            };
            // one link walk per folder for the whole transaction instead of one per file and check
            var verified = UpdateValidation.LinkCache();
            progress?.Invoke(0f);
            if (folders != null && folders.Count > 0) journal.folders = InspectFolders(installRoot, stagedRoot, folders, old, next, verified);
            var targets = old.Keys.Union(next.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            var sources = new string[targets.Length];
            var paths = new string[targets.Length];
            // Stages: inspection 0-10%, application 10-95%; commit completes progress.
            for (int i = 0; i < targets.Length; i++)
            {
                string path = targets[i];
                CheckTarget(path);
                old.TryGetValue(path, out UpdateFile before); next.TryGetValue(path, out UpdateFile after);
                UpdateValidation.Require((before == null || before.path == path) && (after == null || after.path == path), "Case-only ownership changes are unsupported");
                string target = UpdateValidation.Resolve(installRoot, path, verified);
                UpdateValidation.Require(!Directory.Exists(target), "Target is a directory: " + path);
                // Owned files are always overwritten (or removed), edited or not: the backup keeps what was there. Only a
                // file no record owns blocks the install. Content was covered by the archive hash and 7z's checksums.
                var live = new FileInfo(target);
                if (live.Exists)
                {
                    UpdateValidation.Require(before != null, "Unmanaged file conflict: " + path);
                    // edited by the player: journal what is actually there, so backup and rollback restore the edit
                    if (live.Length != before.size) before = new UpdateFile { path = path, size = live.Length };
                }
                else
                {
                    // an owned file the player deleted: nothing to back up or remove
                    before = null;
                    if (after == null) continue;
                }
                string source = null;
                if (after != null)
                {
                    source = UpdateValidation.Resolve(stagedRoot, after.path, verified);
                    if (!SameSize(source, after)) throw new InvalidStageException("Staged file is missing or incomplete: " + path);
                }
                sources[journal.entries.Count] = source;
                paths[journal.entries.Count] = target;
                journal.entries.Add(new TransactionEntry { path = path, before = before, after = after });
                if ((i & 255) == 0) progress?.Invoke(0.1f * ((i + 1) / (float)targets.Length));
            }
            progress?.Invoke(0.1f);
            UpdateValidation.Require(journal.entries.Count <= UpdateValidation.MaximumFiles, "Too many transaction operations");
            string transaction = TransactionRoot(installRoot, journal.id);
            string backups = UpdateValidation.Resolve(transaction, "backup");
            Directory.CreateDirectory(backups);
            if (journal.folders != null)
            {
                Directory.CreateDirectory(UpdateValidation.Resolve(installRoot, FolderBackups));
                for (int j = 0; j < journal.folders.Count; j++)
                {
                    string slot = FolderSlot(installRoot, journal.id, j);
                    UpdateValidation.Require(!Directory.Exists(slot) && !File.Exists(slot), "Folder backup slot is occupied: " + slot);
                }
            }
            // The durable journal precedes every live change. Each change is a rename on the install volume, no bytes are
            // copied: a live folder or file moves into its backup slot, the staged one moves into place. Rollback renames
            // both back, so the staged batch stays installable after a failure.
            Save(transaction, journal);
            UpdateValidation.Require(new FileInfo(UpdateValidation.Resolve(transaction, "journal.json")).Length <= 31L * 1024 * 1024, "Transaction journal too large for recovery");
            try
            {
                checkpoint?.Invoke("prepared");
                int swaps = journal.folders?.Count ?? 0;
                for (int j = 0; j < swaps; j++)
                {
                    TransactionFolder swap = journal.folders[j];
                    string live = UpdateValidation.Resolve(installRoot, swap.path, verified);
                    if (swap.existed == 1)
                    {
                        UpdateValidation.Require(Directory.Exists(live), "Package folder changed during installation: " + swap.path);
                        MoveDirectory(live, FolderSlot(installRoot, journal.id, j));
                    }
                    else UpdateValidation.Require(!Directory.Exists(live) && !File.Exists(live), "New folder conflict: " + swap.path);
                    string staged = UpdateValidation.Resolve(stagedRoot, swap.path, verified);
                    if (Directory.Exists(staged))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(live));
                        MoveDirectory(staged, live);
                    }
                    checkpoint?.Invoke("swapped:" + j);
                    progress?.Invoke(0.1f + 0.85f * ((j + 1) / (float)(swaps + journal.entries.Count)));
                }
                var created = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < journal.entries.Count; i++)
                {
                    TransactionEntry entry = journal.entries[i];
                    string target = paths[i];
                    if (entry.before == null) UpdateValidation.Require(!File.Exists(target) && !Directory.Exists(target), "New file conflict: " + target);
                    else
                    {
                        UpdateValidation.Require(SameSize(target, entry.before), "Installed file changed during installation: " + entry.path);
                        File.Move(target, BackupSlot(backups, i));
                    }
                    if (entry.after != null)
                    {
                        string folder = Path.GetDirectoryName(target);
                        if (created.Add(folder)) Directory.CreateDirectory(folder);
                        File.Move(sources[i], target);
                    }
                    checkpoint?.Invoke("applied:" + i);
                    if ((i & 63) == 0) progress?.Invoke(0.1f + 0.85f * ((swaps + i + 1) / (float)(swaps + journal.entries.Count)));
                }
                progress?.Invoke(0.95f);
                journal.state = "committed"; Save(transaction, journal);
            }
            catch
            {
                Restore(installRoot, transaction, journal);
                throw;
            }
            // A failure after the durable commit is not an implicit rollback of a successful install.
            checkpoint?.Invoke("committed");
            progress?.Invoke(1f);
            return journal.id;
        }

        public static void Recover(string installRoot)
        {
            using var gate = UpdateFiles.AcquireLock(installRoot);
            RecoverLocked(installRoot);
        }

        public static void Rollback(string installRoot, string transactionId)
        {
            using var gate = UpdateFiles.AcquireLock(installRoot);
            string transaction = TransactionRoot(installRoot, transactionId);
            TransactionJournal journal = Load(installRoot, transaction, transactionId);
            if (journal.state != "rolledBack") Restore(installRoot, transaction, journal);
        }

        private static void RecoverLocked(string root)
        {
            // replacement copies left by an interrupted Replace (the lock is held: no Replace is running)
            string temporary = UpdateValidation.Resolve(root, TemporaryFolder);
            if (Directory.Exists(temporary))
            {
                UpdateValidation.NoLinks(temporary);
                foreach (string file in Directory.GetFiles(temporary)) File.Delete(file);
            }
            string directory = UpdateValidation.Resolve(root, ".updates/transactions");
            if (!Directory.Exists(directory)) return;
            foreach (string transaction in Directory.EnumerateDirectories(directory).OrderBy(p => p, StringComparer.Ordinal))
            {
                UpdateValidation.NoLinks(transaction);
                string id = Path.GetFileName(transaction);
                UpdateValidation.Require(UpdateValidation.TransactionId(id), "Invalid transaction ID");
                string journalPath = UpdateValidation.Resolve(transaction, "journal.json");
                // Helper build/restart directories use D IDs and mod staging uses short IDs; neither has a mod journal.
                if (!File.Exists(journalPath)) continue;
                TransactionRoot(root, id);
                TransactionJournal journal = Load(root, transaction, id);
                if (journal.state == "prepared" || journal.state == "rollingBack") Restore(root, transaction, journal);
            }
        }

        private static TransactionJournal Load(string root, string transaction, string id)
        {
            TransactionJournal journal = UpdateJson.Read<TransactionJournal>(UpdateValidation.Resolve(transaction, "journal.json"));
            UpdateValidation.Require(journal.schema == 1 && journal.id == id && string.Equals(journal.installRoot, Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase), "Foreign/moved transaction");
            UpdateValidation.Require(journal.state == "prepared" || journal.state == "committed" || journal.state == "rollingBack" || journal.state == "rolledBack", "Invalid transaction state");
            UpdateValidation.Require(journal.entries != null && journal.entries.Count <= UpdateValidation.MaximumFiles, "Invalid journal entries");
            UpdateValidation.Require(journal.mode == null ? journal.stagedRoot == null && journal.folders == null : journal.mode == MoveMode && journal.stagedRoot != null && Path.IsPathRooted(journal.stagedRoot), "Invalid journal mode");
            if (journal.folders != null)
            {
                UpdateValidation.Require(journal.folders.Count <= UpdateValidation.MaximumFiles, "Invalid journal folders");
                var folderPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (TransactionFolder folder in journal.folders)
                {
                    UpdateValidation.Require(folder != null && (folder.existed == 0 || folder.existed == 1), "Invalid journal folder");
                    CheckTarget(folder.path);
                    UpdateValidation.Require(folderPaths.Add(folder.path), "Duplicate journal folder");
                }
            }
            var before = new List<UpdateFile>(); var after = new List<UpdateFile>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (TransactionEntry entry in journal.entries)
            {
                UpdateValidation.Require(entry != null, "Null journal entry"); CheckTarget(entry.path);
                UpdateValidation.Require(paths.Add(entry.path) && (entry.before != null || entry.after != null), "Invalid journal entry");
                if (entry.before != null) { UpdateValidation.Require(entry.before.path == entry.path, "Journal path mismatch"); before.Add(entry.before); }
                if (entry.after != null) { UpdateValidation.Require(entry.after.path == entry.path, "Journal path mismatch"); after.Add(entry.after); }
            }
            UpdateValidation.ValidateFiles(before, true); UpdateValidation.ValidateFiles(after, true);
            return journal;
        }

        private static void Restore(string root, string transaction, TransactionJournal journal)
        {
            if (journal.mode == MoveMode) { RestoreMoved(root, transaction, journal); return; }
            // Preflight the entire rollback before restoring anything; preserve edits made after installation.
            for (int i = 0; i < journal.entries.Count; i++)
            {
                TransactionEntry entry = journal.entries[i];
                string target = UpdateValidation.Resolve(root, entry.path);
                UpdateValidation.Require(!Directory.Exists(target), "Rollback directory conflict");
                // size, plus the hash when the record has one (older records, shared files)
                if (File.Exists(target))
                    UpdateValidation.Require(UpdateFiles.Fits(target, entry.before) || UpdateFiles.Fits(target, entry.after), "Rollback blocked by local edit: " + entry.path);
                if (entry.before != null) UpdateValidation.Require(UpdateFiles.Fits(Slot(transaction, "backup", i), entry.before), "Rollback backup is missing or corrupt: " + entry.path);
            }
            journal.state = "rollingBack"; Save(transaction, journal);
            for (int i = journal.entries.Count - 1; i >= 0; i--)
            {
                TransactionEntry entry = journal.entries[i];
                string target = UpdateValidation.Resolve(root, entry.path);
                // a backup equal to the live file is already restored (sizes differ or hashes are compared when known)
                if (entry.before != null && UpdateFiles.Fits(target, entry.before) && (entry.before.sha256 != null || entry.after == null || !UpdateFiles.Fits(target, entry.after))) continue;
                if (entry.before == null) { if (File.Exists(target)) { UpdateValidation.Require(UpdateFiles.Fits(target, entry.after), "Rollback blocked by local edit: " + entry.path); File.Delete(target); } }
                else Replace(root, Slot(transaction, "backup", i), target, entry.before, true);
            }
            journal.state = "rolledBack"; Save(transaction, journal);
        }

        /// <summary>Rollback of a move journal, from any point of Install or a later Rollback (each step is a rename, so a
        /// rerun after a crash picks up where it stopped). Backup slot i present = entry i's live file was moved away, so
        /// whatever is at the target came from this transaction; it goes back to the staged batch when that lies inside
        /// the install root (the batch stays installable), otherwise it is deleted.</summary>
        private static void RestoreMoved(string root, string transaction, TransactionJournal journal)
        {
            var verified = UpdateValidation.LinkCache();
            string backups = UpdateValidation.Resolve(transaction, "backup");
            string canonical = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string staged = journal.stagedRoot.StartsWith(canonical, StringComparison.OrdinalIgnoreCase) && Directory.Exists(journal.stagedRoot) ? journal.stagedRoot : null;
            // Preflight the entire rollback before restoring anything; preserve edits made after installation.
            for (int i = 0; i < journal.entries.Count; i++)
            {
                TransactionEntry entry = journal.entries[i];
                string target = UpdateValidation.Resolve(root, entry.path, verified);
                UpdateValidation.Require(!Directory.Exists(target), "Rollback directory conflict");
                string backup = BackupSlot(backups, i);
                bool movedAway = entry.before != null && File.Exists(backup);
                if (movedAway) UpdateValidation.Require(UpdateFiles.Fits(backup, entry.before), "Rollback backup is corrupt: " + entry.path);
                if ((movedAway || entry.before == null) && File.Exists(target))
                    UpdateValidation.Require(entry.after != null && UpdateFiles.Fits(target, entry.after), "Rollback blocked by local edit: " + entry.path);
            }
            // swapped folders are package-exclusive: their contents are replaced whole, edits inside are not preserved
            int swaps = journal.folders?.Count ?? 0;
            for (int j = 0; j < swaps; j++)
                UpdateValidation.Require(!File.Exists(UpdateValidation.Resolve(root, journal.folders[j].path, verified)), "Rollback folder conflict: " + journal.folders[j].path);
            journal.state = "rollingBack"; Save(transaction, journal);
            for (int i = journal.entries.Count - 1; i >= 0; i--)
            {
                TransactionEntry entry = journal.entries[i];
                string target = UpdateValidation.Resolve(root, entry.path, verified);
                string backup = BackupSlot(backups, i);
                bool movedAway = entry.before != null && File.Exists(backup);
                if ((movedAway || entry.before == null) && File.Exists(target))
                {
                    string source = staged != null && entry.after != null ? UpdateValidation.Resolve(staged, entry.after.path, verified) : null;
                    if (source != null && !File.Exists(source))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(source));
                        File.Move(target, source);
                    }
                    else File.Delete(target);
                }
                if (movedAway)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Move(backup, target);
                }
            }
            for (int j = swaps - 1; j >= 0; j--)
            {
                TransactionFolder swap = journal.folders[j];
                string live = UpdateValidation.Resolve(root, swap.path, verified);
                string backup = FolderSlot(root, journal.id, j);
                bool movedAway = swap.existed == 1 && Directory.Exists(backup);
                if ((movedAway || swap.existed == 0) && Directory.Exists(live))
                {
                    string source = staged != null ? UpdateValidation.Resolve(staged, swap.path, verified) : null;
                    if (source != null && !Directory.Exists(source) && !File.Exists(source))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(source));
                        MoveDirectory(live, source);
                    }
                    else DeleteTree(live);
                }
                if (movedAway)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(live));
                    MoveDirectory(backup, live);
                }
            }
            journal.state = "rolledBack"; Save(transaction, journal);
        }

        /// <summary>Checks the swap folders and takes the files under them out of the per-file inventories. A staged folder
        /// must hold exactly the incoming files under it, at their sizes and without links: one directory listing, no
        /// per-file calls. The live folder is not inspected; everything in it moves to the backup.</summary>
        private static List<TransactionFolder> InspectFolders(string installRoot, string stagedRoot, IList<string> folders,
            Dictionary<string, UpdateFile> old, Dictionary<string, UpdateFile> next, HashSet<string> verified)
        {
            var result = new List<TransactionFolder>(folders.Count);
            for (int f = 0; f < folders.Count; f++)
            {
                string folder = folders[f];
                CheckTarget(folder);
                for (int other = 0; other < folders.Count; other++)
                    UpdateValidation.Require(other == f || !(Paths(folders[other], folder) || folder.StartsWith(folders[other] + "/", StringComparison.OrdinalIgnoreCase)), "Overlapping swap folders: " + folder);
                string prefix = folder + "/";
                var expected = new Dictionary<string, long>(StringComparer.Ordinal);
                var owned = new List<string>();
                foreach (var pair in next)
                    if (pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        UpdateValidation.Require(pair.Key.StartsWith(prefix, StringComparison.Ordinal), "Case-only folder change is unsupported: " + pair.Key);
                        expected.Add(pair.Key.Substring(prefix.Length), pair.Value.size);
                        owned.Add(pair.Key);
                    }
                for (int i = 0; i < owned.Count; i++) next.Remove(owned[i]);
                owned.Clear();
                foreach (string path in old.Keys) if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) owned.Add(path);
                for (int i = 0; i < owned.Count; i++) old.Remove(owned[i]);
                string live = UpdateValidation.Resolve(installRoot, folder, verified);
                UpdateValidation.Require(!File.Exists(live), "Package folder is occupied by a file: " + folder);
                string staged = UpdateValidation.Resolve(stagedRoot, folder, verified);
                bool hasStaged = Directory.Exists(staged);
                if (hasStaged)
                {
                    var directory = new DirectoryInfo(staged);
                    int matched = 0;
                    foreach (FileSystemInfo entry in directory.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                    {
                        UpdateValidation.Require((entry.Attributes & FileAttributes.ReparsePoint) == 0, "Links/reparse points are forbidden: " + entry.FullName);
                        if ((entry.Attributes & FileAttributes.Directory) != 0) continue;
                        string relative = entry.FullName.Substring(directory.FullName.Length + 1).Replace(Path.DirectorySeparatorChar, '/');
                        if (!expected.TryGetValue(relative, out long size)) throw new InvalidStageException("Unexpected staged file: " + prefix + relative);
                        if (((FileInfo)entry).Length != size) throw new InvalidStageException("Staged file is incomplete: " + prefix + relative);
                        matched++;
                    }
                    if (matched != expected.Count) throw new InvalidStageException("Staged folder is missing files: " + folder);
                }
                else if (expected.Count != 0) throw new InvalidStageException("Staged folder is missing: " + folder);
                bool existed = Directory.Exists(live);
                if (existed || hasStaged) result.Add(new TransactionFolder { path = folder, existed = existed ? 1 : 0 });
            }
            return result.Count > 0 ? result : null;
        }

        private static bool Paths(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Folder rename, retried briefly: a scanner (antivirus, indexer) holding a freshly extracted file blocks the
        /// rename of its folder for a moment.</summary>
        private static void MoveDirectory(string source, string target)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { Directory.Move(source, target); return; }
                catch (Exception ex) when ((ex is UnauthorizedAccessException || (ex is IOException && !(ex is DirectoryNotFoundException))) &&
                    attempt < 20 && Directory.Exists(source) && !Directory.Exists(target))
                {
                    System.Threading.Thread.Sleep(100);
                }
            }
        }

        /// <summary>Rollback fallback when an installed folder cannot go back to the staged batch. Never follows links.</summary>
        private static void DeleteTree(string directory)
        {
            foreach (string entry in Directory.GetFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.Directory) == 0) { File.SetAttributes(entry, FileAttributes.Normal); File.Delete(entry); }
                else if ((attributes & FileAttributes.ReparsePoint) != 0) Directory.Delete(entry, false);
                else DeleteTree(entry);
            }
            Directory.Delete(directory, false);
        }

        private const string MoveMode = "move";

        // Swapped-out package folders: a short path beside the install root's other control folders, so files inside are
        // no deeper than they were under Mods/<root> (the game's runtime cannot open paths over 260 characters).
        private const string FolderBackups = ".updates/f";

        /// <summary>Backup slot of a move journal's swap folder j: ".updates/f/" + the journal id's first 8 digits + "-" + j.
        /// Kept until the transaction is retired (RetireFolderBackups), then deleted with it.</summary>
        public static string FolderSlot(string installRoot, string journalId, int index) =>
            UpdateValidation.Resolve(installRoot, FolderBackups + "/" + journalId.Substring(0, 8) + "-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>Moves a retired move journal's folder backups into trash (same volume) for deletion. Call under the
        /// install lock for a committed or rolled-back journal; slots already gone are skipped. Returns false when a slot could
        /// not be moved yet (a trash entry of the same name still being deleted): keep the transaction for the next boot.</summary>
        public static bool RetireFolderBackups(string installRoot, string transaction, string trash)
        {
            string journalPath = UpdateValidation.Resolve(transaction, "journal.json");
            if (!File.Exists(journalPath)) return true;
            TransactionJournal journal = Load(installRoot, transaction, Path.GetFileName(transaction));
            UpdateValidation.Require(journal.state == "committed" || journal.state == "rolledBack", "Transaction is not finished");
            int swaps = journal.folders?.Count ?? 0;
            for (int j = 0; j < swaps; j++)
            {
                string slot = FolderSlot(installRoot, journal.id, j);
                if (!Directory.Exists(slot)) continue;
                string target = Path.Combine(trash, Path.GetFileName(slot));
                if (Directory.Exists(target)) return false;
                Directory.Move(slot, target);
            }
            return true;
        }
        private static string BackupSlot(string backups, int index) => Path.Combine(backups, index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        private static bool SameSize(string path, UpdateFile expected)
        {
            var info = new FileInfo(path);
            return expected != null && info.Exists && info.Length == expected.size;
        }

        private static void Replace(string root, string source, string target, UpdateFile expected, bool durable)
        {
            UpdateValidation.NoLinks(target);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            // in a short folder on the same volume, not beside the target: a suffix there pushes long mod paths over the
            // 260-character limit of the game's runtime
            string temporary = UpdateValidation.Resolve(root, TemporaryFolder + "/" + Guid.NewGuid().ToString("N"));
            try
            {
                UpdateFiles.CopyDurable(source, temporary, durable);
                UpdateValidation.Require(UpdateFiles.SameSize(temporary, expected), "Copy is incomplete: " + target);
                UpdateValidation.NoLinks(target);
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static void CheckTarget(string path)
        {
            UpdateValidation.RelativePath(path);
            UpdateValidation.Require(!path.Equals(".updates/install.lock", StringComparison.OrdinalIgnoreCase) && !path.Equals(".updates/transactions", StringComparison.OrdinalIgnoreCase) && !path.StartsWith(".updates/transactions/", StringComparison.OrdinalIgnoreCase) &&
                !path.Equals(FolderBackups, StringComparison.OrdinalIgnoreCase) && !path.StartsWith(FolderBackups + "/", StringComparison.OrdinalIgnoreCase), "Transaction cannot overwrite its control files");
        }

        private static string TransactionRoot(string root, string id)
        {
            UpdateValidation.Require(id != null && Guid.TryParseExact(id, "N", out _), "Invalid transaction ID");
            return UpdateValidation.Resolve(root, ".updates/transactions/" + id);
        }
        private static string Slot(string root, string kind, int index) => UpdateValidation.Resolve(root, kind + "/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        private static void Save(string root, TransactionJournal journal) => UpdateJson.Write(UpdateValidation.Resolve(root, "journal.json"), journal);
    }
}
