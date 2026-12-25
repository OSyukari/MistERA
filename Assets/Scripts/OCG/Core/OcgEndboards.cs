using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MistEra.Duels.Ocg
{
    // Endboards shared between decks: Presets/Endboards/*.json, each { "goals": [...] } in the deck file format.
    // An endboard belongs to every deck that holds all of its required cards. Hints and placements for cards a deck
    // does not run are simply never met, so close variants of a deck can use the same file.
    public static class OcgEndboards
    {
        public static List<OcgGoal> Load(IEnumerable<string> directories, Action<string, Exception> failed = null)
        {
            var goals = new List<OcgGoal>();
            foreach (string directory in directories)
            {
                if (!Directory.Exists(directory)) continue;
                var files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    try { goals.AddRange(OcgGoal.ParseGoals(JObject.Parse(File.ReadAllText(file))["goals"])); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
                    {
                        failed?.Invoke(file, ex);
                    }
                }
            }
            return goals;
        }

        // Adds copies of the shared endboards this deck can build.
        public static void AddFor(IReadOnlyList<OcgGoal> shared, uint[] main, uint[] extra, List<OcgGoal> into)
        {
            for (int i = 0; i < shared.Count; i++)
                if (Fits(shared[i], main, extra)) into.Add(shared[i].Copy());
        }

        static bool Fits(OcgGoal goal, uint[] main, uint[] extra)
        {
            bool any = false;
            foreach (var req in goal.Requirements)
            {
                if (req.Opponent || req.CardId <= 0) continue;
                any = true;
                if (Count(main, (uint)req.CardId) + Count(extra, (uint)req.CardId) < Math.Max(1, req.Count)) return false;
            }
            return any;
        }

        static int Count(uint[] cards, uint code)
        {
            int n = 0;
            if (cards != null) for (int i = 0; i < cards.Length; i++) if (cards[i] == code) n++;
            return n;
        }
    }
}
