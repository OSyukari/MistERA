using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MistEra.Duels
{
    /// <summary>
    /// Loads exported tournament decks (with player name and classification metadata)
    /// from enabled mods' Presets/TournamentDecks folders for random online BOT opponents.
    /// </summary>
    public static class TournamentDecks
    {
        public sealed class Entry
        {
            public int deckNum;
            public string file;
            public string name;
            public string playerName;
            public string tournament;
            public string eventDate;
            public string placement;
            public string format;
            public string banlist;
            public string archetype;
            public string sourceUrl;
            public uint[] main = Array.Empty<uint>();
            public uint[] extra = Array.Empty<uint>();
            public uint[] side = Array.Empty<uint>();
            public string goalsJson;        // { "goals": [...] } when the file has endboards of its own

            public string DisplayName =>
                !string.IsNullOrWhiteSpace(playerName) ? playerName.Trim()
                : !string.IsNullOrWhiteSpace(name) ? name.Trim()
                : "BOT";

            public bool IsPlayable(Func<uint, bool> isSupported)
            {
                if (main == null || main.Length < 40 || main.Length > 60) return false;
                if (extra != null && extra.Length > 15) return false;
                if (isSupported == null) return true;
                for (int i = 0; i < main.Length; i++)
                    if (main[i] == 0 || !isSupported(main[i])) return false;
                if (extra != null)
                {
                    for (int i = 0; i < extra.Length; i++)
                        if (extra[i] == 0 || !isSupported(extra[i])) return false;
                }
                return true;
            }
        }

        private static List<Entry> cached;

        public static void Invalidate() => cached = null;

        public static IReadOnlyList<Entry> All()
        {
            if (cached != null) return cached;
            var list = new List<Entry>();
            var seen = new HashSet<int>();
            foreach (var dir in ResolveDirectories("TournamentDecks"))
                LoadDirectoryInto(dir, list, seen);
            cached = list;
            return cached;
        }

        public static List<Entry> LoadFromDirectory(string directory)
        {
            var list = new List<Entry>();
            LoadDirectoryInto(directory, list, new HashSet<int>());
            return list;
        }

        public static int PlayableCount(Func<uint, bool> isSupported = null)
        {
            var all = All();
            int count = 0;
            for (int i = 0; i < all.Count; i++)
                if (all[i].IsPlayable(isSupported)) count++;
            return count;
        }

        public static Entry PickRandom(Random rng = null, Func<uint, bool> isSupported = null,
            string formatFilter = null, string banlistFilter = null)
        {
            return PickRandomFrom(All(), rng, isSupported, formatFilter, banlistFilter);
        }

        public static Entry PickRandomFrom(IReadOnlyList<Entry> pool, Random rng = null,
            Func<uint, bool> isSupported = null, string formatFilter = null, string banlistFilter = null)
        {
            if (pool == null || pool.Count == 0) return null;
            var eligible = new List<Entry>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                var e = pool[i];
                if (e == null || !e.IsPlayable(isSupported)) continue;
                if (!string.IsNullOrEmpty(formatFilter) &&
                    !string.Equals(e.format, formatFilter, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(banlistFilter) &&
                    !string.Equals(e.banlist, banlistFilter, StringComparison.OrdinalIgnoreCase)) continue;
                eligible.Add(e);
            }
            if (eligible.Count == 0) return null;
            rng ??= new Random();
            return eligible[rng.Next(eligible.Count)];
        }

        // Presets/<folder> of every enabled mod.
        internal static List<string> ResolveDirectories(string folder)
        {
            var dirs = new List<string>();
#if !DUEL_BRIDGE && !DUEL_DIAGNOSTICS
            var mods = scr_System_Serializer.current?.Mods;
            if (mods != null)
            {
                for (int i = 0; i < mods.Count; i++)
                {
                    var mod = mods[i];
                    if (mod == null || !mod.enabled || string.IsNullOrEmpty(mod.presetsPath)) continue;
                    string td = Path.Combine(mod.presetsPath, folder);
                    if (Directory.Exists(td)) dirs.Add(td);
                }
                if (dirs.Count > 0) return dirs;
            }
#endif
            // Fallback for Editor / tests when serializer mod list is not initialized.
            string fallback = Path.GetFullPath(Path.Combine("Mods", "OcgScripts", "Presets", folder));
            if (Directory.Exists(fallback)) dirs.Add(fallback);
            return dirs;
        }

        private static void LoadDirectoryInto(string directory, List<Entry> list, HashSet<int> seenDeckNums)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;
            string[] files;
            try
            {
                files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return;
            }

            for (int i = 0; i < files.Length; i++)
            {
                string path = files[i];
                string fileName = Path.GetFileName(path);
                if (string.Equals(fileName, "manifest.json", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var obj = JObject.Parse(File.ReadAllText(path));
                    var entry = ParseEntry(obj, fileName);
                    if (entry == null) continue;
                    if (entry.deckNum > 0 && !seenDeckNums.Add(entry.deckNum)) continue;
                    list.Add(entry);
                }
                catch
                {
                    // Skip unreadable files rather than failing the whole pool.
                }
            }
        }

        private static Entry ParseEntry(JObject obj, string fileName)
        {
            if (obj == null) return null;
            var main = ParseUintArray(obj["main"]);
            if (main.Length == 0) return null;
            return new Entry
            {
                deckNum = obj.Value<int?>("deckNum") ?? 0,
                file = fileName,
                name = obj.Value<string>("name") ?? Path.GetFileNameWithoutExtension(fileName),
                playerName = obj.Value<string>("playerName") ?? "",
                tournament = obj.Value<string>("tournament") ?? "",
                eventDate = obj.Value<string>("eventDate") ?? "",
                placement = obj.Value<string>("placement") ?? "",
                format = obj.Value<string>("format") ?? "",
                banlist = obj.Value<string>("banlist") ?? "",
                archetype = obj.Value<string>("archetype") ?? "",
                sourceUrl = obj.Value<string>("sourceUrl") ?? "",
                main = main,
                extra = ParseUintArray(obj["extra"]),
                side = ParseUintArray(obj["side"]),
                goalsJson = obj["goals"] is JArray goals ? new JObject { ["goals"] = goals.DeepClone() }.ToString(Formatting.None) : null
            };
        }

        private static uint[] ParseUintArray(JToken token)
        {
            if (!(token is JArray arr) || arr.Count == 0) return Array.Empty<uint>();
            var list = new List<uint>(arr.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                long v = arr[i].Type == JTokenType.Integer ? arr[i].Value<long>() : 0;
                if (v > 0 && v <= uint.MaxValue) list.Add((uint)v);
            }
            return list.ToArray();
        }
    }
}
