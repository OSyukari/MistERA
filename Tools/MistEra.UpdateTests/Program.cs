using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MistEra.Updates;

internal static class Program
{
    private static int passed;
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Reject(Action action)
    {
        try { action(); } catch (Exception e) when (e is IOException || e is InvalidDataException || e is Newtonsoft.Json.JsonException || e is ArgumentException) { return; }
        throw new Exception("Expected rejection");
    }
    private static void Test(string name, Action action) { action(); passed++; Console.WriteLine("PASS " + name); }
    private static void Put(string root, string path, string contents)
    {
        string full = Path.Combine(root, path); Directory.CreateDirectory(Path.GetDirectoryName(full)); File.WriteAllText(full, contents);
    }
    private static string Temp(string parent, string name) { string path = Path.Combine(parent, name); Directory.CreateDirectory(path); return path; }
    private static void Zip(string path, params string[] names)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (string name in names) using (var writer = new StreamWriter(zip.CreateEntry(name).Open())) writer.Write("payload");
    }

    private static ModPackage Package(string id, params string[] dependencies) => new ModPackage
    {
        id = id, kind = "mod", modId = "mist." + id, roots = new System.Collections.Generic.List<string> { id },
        dependencies = dependencies.ToList(), asset = id + ".zip", size = 1, sha256 = new string('a', 64)
    };

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "crash")
        {
            string install = args[1], stage = args[2];
            var previous = UpdateFiles.Inventory(install);
            FileTransaction.Install(install, stage, UpdateFiles.Inventory(stage), previous, phase =>
            {
                if (phase == args[3]) Environment.Exit(73);
            }, folders: args.Length > 4 ? new[] { args[4] } : null);
            return 2;
        }
        string temp = Path.Combine(Path.GetTempPath(), "MistEra.UpdateTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            Test("Windows traversal/device/ADS paths", () =>
            {
                foreach (string path in new[] { "../escape", "/absolute", "C:/file", "a\\b", "a//b", "a/./b", "a/../b", "NUL.txt", "COM1", "LPT².txt", "a.", "a ", "x:stream", "\\server\\share", "a/CONOUT$", "a\u0001b" }) Reject(() => UpdateValidation.RelativePath(path));
                Assert(UpdateValidation.RelativePath("Mods/Unicode-资料/file.json") != null, "Unicode rejected");
            });
            Test("strict JSON schema, duplicate, metadata, type, casing", () =>
            {
                foreach (string json in new[] { "{}", "{\"schema\":1}", "{schema:1,files:[]}", "{'schema':1,'files':[]}", "{\"schema\":1,\"files\":[],}", "{\"schema\":1,/*comment*/\"files\":[]}", "{\"schema\":1,\"schema\":1}", "{\"schema\":1,\"$type\":\"Exploit\"}", "{\"schema\":\"1\"}", "{\"schema\":1,\"unknown\":0}", "{\"Schema\":1}", "{\"schema\":1} {}", "{\"schema\":1,\"files\":null}" }) Reject(() => UpdateJson.Parse<FileInventory>(json));
                Assert(UpdateJson.Parse<FileInventory>("{\"schema\":1,\"files\":[]}").files.Count == 0, "valid JSON");
                foreach (string number in new[] { "01", "0x1", "1.0", "+1", "1e0" }) Reject(() => UpdateJson.Parse<FileInventory>("{\"schema\":" + number + ",\"files\":[]}"));
            });
            Test("dependency planning, missing/cycle/compatibility and duplicate identities", () =>
            {
                var a = Package("a", "mist.b"); var b = Package("b");
                var catalog = new ModCatalog { packages = new System.Collections.Generic.List<ModPackage> { a, b } };
                Assert(UpdatePlanning.Dependencies(catalog, new[] { "a" }, 1, "full").Select(p => p.id).SequenceEqual(new[] { "b", "a" }), "dependency ordering");
                Assert(UpdatePlanning.Dependencies(catalog, new[] { "a" }, 1, "full", new[] { "mist.b" }).Count == 1, "installed dependency");
                b.dependencies.Add("mist.a"); Reject(() => UpdatePlanning.Dependencies(catalog, new[] { "a" }, 1, "full")); b.dependencies.Clear();
                b.minimumBuild = 2; Reject(() => UpdatePlanning.Dependencies(catalog, new[] { "a" }, 1, "full")); b.minimumBuild = 0;
                catalog.packages.Remove(b); Reject(() => UpdatePlanning.Dependencies(catalog, new[] { "a" }, 1, "full"));
                catalog.packages.Add(Package("A")); Reject(() => UpdateValidation.ValidateCatalog(catalog));
            });
            Test("build/receipt roundtrip and shared-file consistency", () =>
            {
                var release = new GameRelease { buildId = "immutable", buildNumber = 1, version = "v1", executable = "MistEra.exe", releaseTag = "v1", asset = "game.7z", size = 1, sha256 = new string('a', 64), payloadRoot = "game" };
                string path = Path.Combine(temp, "release.json"); UpdateJson.Write(path, release);
                Assert(UpdateJson.Read<GameRelease>(path).buildId == "immutable", "release roundtrip");
                release.minimumUpdaterProtocol = 2; Reject(() => UpdateValidation.ValidateBuild(release));
                var a = Package("shared-a"); var b = Package("shared-b");
                a.sharedFiles.Add(new UpdateFile { path = "Assetpacks/group/About/About.json", size = 1, sha256 = new string('a', 64) });
                b.sharedFiles.Add(new UpdateFile { path = "Assetpacks/group/About/About.json", size = 1, sha256 = new string('a', 64) });
                var catalog = new ModCatalog { packages = new System.Collections.Generic.List<ModPackage> { a, b } };
                UpdateValidation.ValidateCatalog(catalog); b.sharedFiles[0].sha256 = new string('b', 64); Reject(() => UpdateValidation.ValidateCatalog(catalog));
                string receipt = Path.Combine(temp, "receipt.json"); UpdateJson.Write(receipt, new PackageReceipt { package = a });
                Assert(UpdateJson.Read<PackageReceipt>(receipt).package.id == a.id, "receipt roundtrip");
            });
            Test("stream hash and size verification", () =>
            {
                string file = Path.Combine(temp, "abc"); File.WriteAllText(file, "abc");
                Assert(UpdateFiles.Hash(file) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "SHA-256");
                UpdateFiles.Verify(file, 3, UpdateFiles.Hash(file)); Reject(() => UpdateFiles.Verify(file, 4, UpdateFiles.Hash(file)));
            });
            Test("atomic JSON roundtrip and lock exclusion", () =>
            {
                string root = Temp(temp, "atomic"); string path = Path.Combine(root, "inventory.json");
                UpdateJson.Write(path, new FileInventory()); UpdateJson.Write(path, new FileInventory());
                Assert(UpdateJson.Read<FileInventory>(path).schema == 1, "roundtrip");
                using (UpdateFiles.AcquireLock(root)) Reject(() => UpdateFiles.AcquireLock(root));
            });
            Test("filesystem junction/reparse ancestor rejected", () =>
            {
                string root = Temp(temp, "reparse"), outside = Temp(temp, "outside");
                string link = Path.Combine(root, "junction");
                if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
                {
                    using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + outside + "\"") { UseShellExecute = false, RedirectStandardOutput = true });
                    process.StandardOutput.ReadToEnd(); Assert(process.WaitForExit(10000) && process.ExitCode == 0, "junction creation failed");
                }
                else Directory.CreateSymbolicLink(link, outside);
                try
                {
                    Reject(() => UpdateValidation.Resolve(root, "junction/file"));
                    Reject(() => UpdateFiles.Inventory(root));
                    string transactions = Temp(root, ".updates/transactions");
                    string helper = Path.Combine(transactions, Guid.NewGuid().ToString("D"));
                    Directory.Move(link, helper); link = helper;
                    Reject(() => FileTransaction.Recover(root));
                }
                finally { Directory.Delete(link); }
            });
            Test("ZIP traversal/collision/disallowed/symlink rejected before extraction", () =>
            {
                int i = 0;
                foreach (string[] names in new[] { new[] { "../escape" }, new[] { "A/x", "a/y" }, new[] { "a", "a/x" }, new[] { "a", "a" }, new[] { "NUL" }, new[] { "a:stream" } })
                {
                    string zip = Path.Combine(temp, "bad" + i + ".zip"), destination = Path.Combine(temp, "badout" + i++);
                    Zip(zip, names); Reject(() => UpdateFiles.ExtractZip(zip, destination, _ => true)); Assert(!Directory.Exists(destination), "preflight created destination");
                }
                string link = Path.Combine(temp, "link.zip");
                using (var zip = ZipFile.Open(link, ZipArchiveMode.Create)) zip.CreateEntry("link").ExternalAttributes = unchecked((int)0xa1ff0000);
                Reject(() => UpdateFiles.ExtractZip(link, Path.Combine(temp, "linkout"), _ => true));
                string denied = Path.Combine(temp, "denied.zip"); Zip(denied, "unexpected");
                Reject(() => UpdateFiles.ExtractZip(denied, Path.Combine(temp, "deniedout"), _ => false));
            });
            Test("ZIP valid extraction and cancellation", () =>
            {
                string zip = Path.Combine(temp, "good.zip"); Zip(zip, "game/a", "game/b");
                string output = Path.Combine(temp, "goodout"); UpdateFiles.ExtractZip(zip, output, p => p.StartsWith("game/", StringComparison.Ordinal));
                Assert(UpdateFiles.Inventory(output).files.Count == 2, "extraction");
                Reject(() => UpdateFiles.ExtractZip(zip, Path.Combine(temp, "size-limit"), _ => true, maximumExpandedSize: 1));
                Reject(() => UpdateFiles.ExtractZip(zip, Path.Combine(temp, "count-limit"), _ => true, maximumFiles: 1));
                Reject(() => UpdateFiles.ExtractZip(zip, Path.Combine(temp, "file-limit"), _ => true, maximumFileSize: 1));
                try { UpdateFiles.ExtractZip(zip, Path.Combine(temp, "cancelout"), _ => true, new System.Threading.CancellationToken(true)); throw new Exception("Cancellation ignored"); } catch (OperationCanceledException) { }
            });
            Test("transaction success, obsolete owned removal, metadata, explicit rollback", () =>
            {
                string root = Temp(temp, "success"), stage = Temp(temp, "success-stage");
                Put(root, "old", "old"); Put(root, "replace", "before"); var previous = UpdateFiles.Inventory(root); Put(root, "unmanaged", "keep");
                Put(stage, "replace", "after"); Put(stage, "new", "new"); Put(stage, ".updates/packages/receipt.json", "receipt");
                string id = FileTransaction.Install(root, stage, UpdateFiles.Inventory(stage), previous);
                Assert(!File.Exists(Path.Combine(root, "old")) && File.ReadAllText(Path.Combine(root, "replace")) == "after" && File.Exists(Path.Combine(root, "unmanaged")), "commit");
                FileTransaction.Recover(root);
                FileTransaction.Rollback(root, id); FileTransaction.Recover(root);
                Assert(File.ReadAllText(Path.Combine(root, "replace")) == "before" && File.Exists(Path.Combine(root, "old")) && !File.Exists(Path.Combine(root, "new")), "rollback");
            });
            Test("edited owned file replaced and restored by rollback; unmanaged conflict preserves files", () =>
            {
                string root = Temp(temp, "conflict"), stage = Temp(temp, "conflict-stage");
                Put(root, "a", "before"); var previous = UpdateFiles.Inventory(root); Put(root, "a", "player edit"); Put(stage, "a", "after");
                var incoming = UpdateFiles.Inventory(stage);
                string id = FileTransaction.Install(root, stage, incoming, previous);
                Assert(File.ReadAllText(Path.Combine(root, "a")) == "after", "owned edit not replaced");
                FileTransaction.Rollback(root, id);
                Assert(File.ReadAllText(Path.Combine(root, "a")) == "player edit", "rollback lost edit");
                string unmanaged = Temp(temp, "unmanaged"), unmanagedStage = Temp(temp, "unmanaged-stage");
                Put(unmanaged, "a", "mine"); Put(unmanagedStage, "a", "after");
                Reject(() => FileTransaction.Install(unmanaged, unmanagedStage, UpdateFiles.Inventory(unmanagedStage), new FileInventory()));
                Assert(File.ReadAllText(Path.Combine(unmanaged, "a")) == "mine" && File.ReadAllText(Path.Combine(unmanagedStage, "a")) == "after", "conflict changed files");
            });
            Test("move install leaves staged batch reinstallable after failure", () =>
            {
                string root = Temp(temp, "move-retry"); string stage = Temp(root, ".updates/transactions/0123456789ab");
                Put(root, "Mods/m/a", "before"); var previous = UpdateFiles.Inventory(Path.Combine(root, "Mods"));
                foreach (var f in previous.files) f.path = "Mods/" + f.path;
                Put(stage, "Mods/m/a", "after"); Put(stage, "Mods/m/deep/b", "new");
                var incoming = UpdateFiles.Inventory(Path.Combine(stage, "Mods"));
                foreach (var f in incoming.files) f.path = "Mods/" + f.path;
                try { FileTransaction.Install(root, stage, incoming, previous, p => { if (p == "applied:1") throw new InvalidOperationException("injected"); }); throw new Exception("Injection missed"); } catch (InvalidOperationException) { }
                Assert(File.ReadAllText(Path.Combine(root, "Mods/m/a")) == "before" && !File.Exists(Path.Combine(root, "Mods/m/deep/b")), "rollback content");
                Assert(File.ReadAllText(Path.Combine(stage, "Mods/m/a")) == "after" && File.ReadAllText(Path.Combine(stage, "Mods/m/deep/b")) == "new", "staged batch not restored");
                FileTransaction.Install(root, stage, incoming, previous);
                Assert(File.ReadAllText(Path.Combine(root, "Mods/m/a")) == "after" && File.ReadAllText(Path.Combine(root, "Mods/m/deep/b")) == "new", "retry install");
            });
            Test("5000-file update timing", () =>
            {
                string root = Temp(temp, "bulk"); string stage = Temp(root, ".updates/transactions/ba7c0ba7c0ba");
                var bytes = new byte[20000];
                for (int i = 0; i < 5000; i++)
                {
                    string path = "Mods/pack/Images/Chara" + (i % 50) + "/Pose" + (i % 7) + "/img" + i + ".png";
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, path))); File.WriteAllBytes(Path.Combine(root, path), bytes);
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(stage, path))); File.WriteAllBytes(Path.Combine(stage, path), bytes);
                }
                var previous = UpdateFiles.Inventory(Path.Combine(root, "Mods")); foreach (var f in previous.files) { f.path = "Mods/" + f.path; f.sha256 = null; }
                var incoming = UpdateFiles.Inventory(Path.Combine(stage, "Mods")); foreach (var f in incoming.files) { f.path = "Mods/" + f.path; f.sha256 = null; }
                Put(root, "Mods/pack/Images/x.texcache", "generated");
                var watch = Stopwatch.StartNew(); long inspected = 0;
                string id = FileTransaction.Install(root, stage, incoming, previous, progress: p => { if (inspected == 0 && p >= 0.1f) inspected = watch.ElapsedMilliseconds; }, folders: new[] { "Mods/pack" });
                Console.WriteLine("  folder-swap install of 5000 replaced files: " + watch.ElapsedMilliseconds + " ms (inspection " + inspected + " ms)");
                Assert(!File.Exists(Path.Combine(root, "Mods/pack/Images/x.texcache")) && File.Exists(Path.Combine(root, "Mods/pack/Images/Chara0/Pose0/img0.png")), "folder not swapped");
                // the swapped-out folder sits at a path no longer than Mods/pack, and is retired into trash with its transaction
                string slot = FileTransaction.FolderSlot(root, id, 0);
                Assert(File.Exists(Path.Combine(slot, "Images/x.texcache")) && slot.Length - root.Length <= "/.updates/f/12345678-0".Length, "folder backup slot");
                string trash = Temp(root, ".updates/trash");
                Assert(FileTransaction.RetireFolderBackups(root, Path.Combine(root, ".updates", "transactions", id), trash) && !Directory.Exists(slot) &&
                    File.Exists(Path.Combine(trash, Path.GetFileName(slot), "Images/x.texcache")), "folder backup retirement");
                // the manual route on the same disk: delete the old folder, write the files fresh
                watch.Restart();
                Directory.Delete(Path.Combine(root, "Mods"), true);
                for (int i = 0; i < 5000; i++)
                {
                    string path = Path.Combine(root, "Mods/pack/Images/Chara" + (i % 50) + "/Pose" + (i % 7) + "/img" + i + ".png");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, bytes);
                }
                Console.WriteLine("  manual delete + write of the same files: " + watch.ElapsedMilliseconds + " ms");
                Assert(!File.Exists(Path.Combine(stage, "Mods/pack/Images/Chara0/Pose0/img0.png")), "staged file not moved");
            });
            Test("folder swap: install, failure rollback restores old folder and staged batch, strict staged contents", () =>
            {
                string root = Temp(temp, "swap"); string stage = Temp(root, ".updates/transactions/5a5a5a5a5a5a");
                Put(root, "Mods/m/a", "before"); Put(root, "Mods/m/old", "dropped"); Put(root, "Mods/m/player.txt", "unowned");
                Put(root, ".updates/packages/r.json", "old receipt");
                var previous = new FileInventory { files = { new UpdateFile { path = "Mods/m/a", size = 6 }, new UpdateFile { path = "Mods/m/old", size = 7 }, new UpdateFile { path = ".updates/packages/r.json", size = 11 } } };
                Put(stage, "Mods/m/a", "after"); Put(stage, "Mods/m/deep/b", "new"); Put(stage, ".updates/packages/r.json", "new receipt");
                var incoming = new FileInventory { files = { new UpdateFile { path = "Mods/m/a", size = 5 }, new UpdateFile { path = "Mods/m/deep/b", size = 3 }, new UpdateFile { path = ".updates/packages/r.json", size = 11 } } };
                var folders = new[] { "Mods/m" };
                foreach (string phase in new[] { "swapped:0", "applied:0" })
                {
                    try { FileTransaction.Install(root, stage, incoming, previous, p => { if (p == phase) throw new InvalidOperationException("injected"); }, folders: folders); throw new Exception("Injection missed"); } catch (InvalidOperationException) { }
                    Assert(File.ReadAllText(Path.Combine(root, "Mods/m/a")) == "before" && File.ReadAllText(Path.Combine(root, "Mods/m/player.txt")) == "unowned" && !Directory.Exists(Path.Combine(root, "Mods/m/deep")), "old folder not restored at " + phase);
                    Assert(File.ReadAllText(Path.Combine(root, ".updates/packages/r.json")) == "old receipt", "receipt not restored at " + phase);
                    Assert(File.ReadAllText(Path.Combine(stage, "Mods/m/deep/b")) == "new" && File.ReadAllText(Path.Combine(stage, ".updates/packages/r.json")) == "new receipt", "staged batch not restored at " + phase);
                }
                Put(stage, "Mods/m/extra", "x");
                Reject(() => FileTransaction.Install(root, stage, incoming, previous, folders: folders));
                File.Delete(Path.Combine(stage, "Mods/m/extra"));
                string id = FileTransaction.Install(root, stage, incoming, previous, folders: folders);
                Assert(File.ReadAllText(Path.Combine(root, "Mods/m/a")) == "after" && File.ReadAllText(Path.Combine(root, "Mods/m/deep/b")) == "new" &&
                    !File.Exists(Path.Combine(root, "Mods/m/old")) && !File.Exists(Path.Combine(root, "Mods/m/player.txt")) && !Directory.Exists(Path.Combine(stage, "Mods/m")), "swap install");
                FileTransaction.Rollback(root, id);
                Assert(File.ReadAllText(Path.Combine(root, "Mods/m/a")) == "before" && File.ReadAllText(Path.Combine(root, "Mods/m/player.txt")) == "unowned" && File.ReadAllText(Path.Combine(stage, "Mods/m/a")) == "after", "explicit rollback");
                // new install: no live folder
                string fresh = Temp(temp, "swap-new"); string freshStage = Temp(fresh, ".updates/transactions/6b6b6b6b6b6b");
                Put(freshStage, "Mods/n/a", "new");
                FileTransaction.Install(fresh, freshStage, new FileInventory { files = { new UpdateFile { path = "Mods/n/a", size = 3 } } }, new FileInventory(), folders: new[] { "Mods/n" });
                Assert(File.ReadAllText(Path.Combine(fresh, "Mods/n/a")) == "new", "new folder install");
            });
            Test("folder swap process interruption recovery", () =>
            {
                foreach (string phase in new[] { "prepared", "swapped:0", "committed" })
                {
                    string suffix = phase.Replace(':', '-'); string root = Temp(temp, "swapcrash-" + suffix), stage = Temp(temp, "swapcrash-stage-" + suffix);
                    Put(root, "m/a", "before"); Put(root, "m/gen.texcache", "cache"); Put(stage, "m/a", "after"); Put(stage, "m/b", "new");
                    var info = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false };
                    foreach (string arg in new[] { "crash", root, stage, phase, "m" }) info.ArgumentList.Add(arg);
                    using var child = Process.Start(info); Assert(child.WaitForExit(30000) && child.ExitCode == 73, "child did not interrupt");
                    FileTransaction.Recover(root); FileTransaction.Recover(root);
                    bool committed = phase == "committed";
                    Assert(File.ReadAllText(Path.Combine(root, "m/a")) == (committed ? "after" : "before") && File.Exists(Path.Combine(root, "m/b")) == committed &&
                        File.Exists(Path.Combine(root, "m/gen.texcache")) == !committed, "swap recovery at " + phase);
                }
            });
            Test("cancelled D-format build does not block recovery or mod install", () =>
            {
                string root = Temp(temp, "cancelled-build"), stage = Temp(temp, "cancelled-build-stage");
                string id = Guid.NewGuid().ToString("D");
                string helper = Temp(root, ".updates/transactions/" + id);
                Put(helper, "request.json", "cancelled build");
                string zip = Path.Combine(temp, "cancelled-build.zip"); Zip(zip, "game/a");
                try
                {
                    UpdateFiles.ExtractZip(zip, Path.Combine(helper, "payload"), _ => true, new System.Threading.CancellationToken(true));
                    throw new Exception("Cancellation ignored");
                }
                catch (OperationCanceledException) { }
                FileTransaction.Recover(root); FileTransaction.Recover(root);
                Put(stage, "mod", "installed");
                string modId = FileTransaction.Install(root, stage, UpdateFiles.Inventory(stage), new FileInventory());
                Assert(Guid.TryParseExact(modId, "N", out _) && File.ReadAllText(Path.Combine(root, "mod")) == "installed", "mod install blocked");
                FileTransaction.Rollback(root, modId);
                Assert(!File.Exists(Path.Combine(root, "mod")), "mod rollback blocked");
                Assert(File.ReadAllText(Path.Combine(helper, "request.json")) == "cancelled build", "helper was changed");
            });
            Test("D-format mod journal rejected without mutation", () =>
            {
                string root = Temp(temp, "d-mod-journal"), stage = Temp(temp, "d-mod-journal-stage");
                Put(root, "a", "before"); var previous = UpdateFiles.Inventory(root); Put(stage, "a", "after");
                string id = FileTransaction.Install(root, stage, UpdateFiles.Inventory(stage), previous);
                string transactions = Path.Combine(root, ".updates", "transactions");
                string helperId = Guid.ParseExact(id, "N").ToString("D"), helper = Path.Combine(transactions, helperId);
                Directory.Move(Path.Combine(transactions, id), helper);
                string path = Path.Combine(helper, "journal.json");
                var journal = UpdateJson.Read<TransactionJournal>(path);
                journal.id = helperId; journal.state = "prepared"; UpdateJson.Write(path, journal);
                string original = File.ReadAllText(path);
                Reject(() => FileTransaction.Recover(root));
                Reject(() => FileTransaction.Rollback(root, helperId));
                Reject(() => FileTransaction.Install(root, stage, UpdateFiles.Inventory(stage), previous));
                Assert(File.ReadAllText(Path.Combine(root, "a")) == "after" && File.ReadAllText(path) == original, "D journal mutated files");
            });
            Test("unknown transaction directory formats rejected without journals", () =>
            {
                int i = 0;
                foreach (string id in new[] { "not-a-guid", Guid.NewGuid().ToString("B"), Guid.NewGuid().ToString("P") })
                {
                    string root = Temp(temp, "invalid-transaction-" + i++);
                    Temp(root, ".updates/transactions/" + id);
                    Reject(() => FileTransaction.Recover(root));
                }
            });
            Test("exception rollback at prepared and each mutation", () =>
            {
                foreach (string phase in new[] { "prepared", "applied:0", "applied:1" })
                {
                    string suffix = phase.Replace(':', '-'); string root = Temp(temp, "fail-" + suffix), stage = Temp(temp, "fail-stage-" + suffix);
                    Put(root, "a", "before"); var previous = UpdateFiles.Inventory(root); Put(stage, "a", "after"); Put(stage, "b", "new");
                    try { FileTransaction.Install(root, stage, UpdateFiles.Inventory(stage), previous, p => { if (p == phase) throw new InvalidOperationException("injected"); }); throw new Exception("Injection missed"); } catch (InvalidOperationException) { }
                    Assert(File.ReadAllText(Path.Combine(root, "a")) == "before" && !File.Exists(Path.Combine(root, "b")), "partial rollback"); FileTransaction.Recover(root);
                }
            });
            Test("process interruption recovery at each durable checkpoint", () =>
            {
                foreach (string phase in new[] { "prepared", "applied:0", "applied:1", "committed" })
                {
                    string suffix = phase.Replace(':', '-'); string root = Temp(temp, "crash-" + suffix), stage = Temp(temp, "crash-stage-" + suffix);
                    Put(root, "a", "before"); Put(stage, "a", "after"); Put(stage, "b", "new");
                    var info = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false };
                    info.ArgumentList.Add("crash"); info.ArgumentList.Add(root); info.ArgumentList.Add(stage); info.ArgumentList.Add(phase);
                    using var child = Process.Start(info); Assert(child.WaitForExit(30000) && child.ExitCode == 73, "child did not interrupt");
                    string transactions = Path.Combine(root, ".updates", "transactions");
                    string mod = Directory.GetDirectories(transactions).Single();
                    Assert(Guid.TryParseExact(Path.GetFileName(mod), "N", out _), "mod ID format");
                    string build = Temp(transactions, "00000000-0000-0000-0000-000000000000");
                    string restart = Temp(transactions, "ffffffff-ffff-ffff-ffff-ffffffffffff");
                    string incompleteMod = Temp(transactions, Guid.NewGuid().ToString("N"));
                    Put(build, "request.json", "build"); Put(restart, "request.json", "restart");
                    FileTransaction.Recover(root); FileTransaction.Recover(root);
                    Assert(File.ReadAllText(Path.Combine(root, "a")) == (phase == "committed" ? "after" : "before"), "recovery content");
                    Assert(File.Exists(Path.Combine(root, "b")) == (phase == "committed"), "recovery new file");
                    Assert(File.ReadAllText(Path.Combine(build, "request.json")) == "build" && File.ReadAllText(Path.Combine(restart, "request.json")) == "restart", "helper directories changed");
                    Assert(Directory.Exists(incompleteMod) && !File.Exists(Path.Combine(incompleteMod, "journal.json")), "incomplete N preparation changed");
                }
            });
            Test("rollback refuses post-commit edits", () =>
            {
                string root = Temp(temp, "rollback-edit"), stage = Temp(temp, "rollback-edit-stage");
                Put(root, "a", "before"); var previous = UpdateFiles.Inventory(root); Put(stage, "a", "after");
                string id = FileTransaction.Install(root, stage, UpdateFiles.Inventory(stage), previous); Put(root, "a", "player edit");
                Reject(() => FileTransaction.Rollback(root, id)); Assert(File.ReadAllText(Path.Combine(root, "a")) == "player edit", "rollback destroyed edit");
            });
            Console.WriteLine("Passed " + passed + " test groups."); return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(temp, true); }
    }
}
