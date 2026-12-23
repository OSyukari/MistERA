using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AOT
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class MonoPInvokeCallbackAttribute : Attribute
    {
        public MonoPInvokeCallbackAttribute(Type type) { }
    }
}

namespace OcgWebLab
{
    internal static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            string toolDir = FindToolDir();
            string projectRoot = Path.GetFullPath(Path.Combine(toolDir, "..", ".."));
            string webRoot = Path.Combine(toolDir, "Web");

            string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "serve";
            if (cmd == "test")
            {
                var catalog = new CardCatalogService(projectRoot);
                var decks = new DeckStore(projectRoot);
                var sessions = new DuelSessionManager(catalog, decks);
                return SelfTests.RunAll(catalog, decks, sessions);
            }
            if (cmd == "bench")
            {
                var catalog = new CardCatalogService(projectRoot);
                var decks = new DeckStore(projectRoot);
                string deck0 = args.Length > 1 ? args[1] : "Tournament/T_749820_Ars_Magna_Elfnote";
                string deck1 = args.Length > 2 ? args[2] : "Tournament/T_749916_Exosister";
                int count = args.Length > 3 && int.TryParse(args[3], out int n) ? n : 6;
                uint baseSeed = args.Length > 4 && uint.TryParse(args[4], out uint s) ? s : 5000u;
                return SelfTests.RunBench(catalog, decks, deck0, deck1, count, baseSeed);
            }
            if (cmd == "goal-bench")
            {
                var catalog = new CardCatalogService(projectRoot);
                var decks = new DeckStore(projectRoot);
                string deckKey = args.Length > 1 ? args[1] : "Tournament/T_749820_Ars_Magna_Elfnote";
                int count = args.Length > 2 && int.TryParse(args[2], out int n) ? n : 10;
                uint baseSeed = args.Length > 3 && uint.TryParse(args[3], out uint s) ? s : 8000u;
                return SelfTests.RunGoalBench(catalog, decks, deckKey, count, baseSeed);
            }

            int port = 5189;
            bool openBrowser = false;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--open") openBrowser = true;
                else if (int.TryParse(args[i], out int p)) port = p;
            }

            var cat = new CardCatalogService(projectRoot);
            var store = new DeckStore(projectRoot);
            var mgr = new DuelSessionManager(cat, store);
            var server = new WebServer(cat, store, mgr, webRoot, port);

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

            if (openBrowser)
            {
                try { Process.Start(new ProcessStartInfo($"http://127.0.0.1:{port}/") { UseShellExecute = true }); }
                catch { }
            }

            await server.RunAsync(cts.Token);
            return 0;
        }

        static string FindToolDir()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 6; i++)
            {
                if (File.Exists(Path.Combine(dir, "OcgWebLab.csproj"))) return dir;
                string candidate = Path.Combine(dir, "Tools", "OcgWebLab");
                if (File.Exists(Path.Combine(candidate, "OcgWebLab.csproj"))) return candidate;
                var parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }
            return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
        }
    }
}
