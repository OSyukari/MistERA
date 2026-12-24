using System;
using System.Collections.Generic;
using CombatBoard;

namespace CombatWeb
{
    /// <summary>
    /// "check [seconds]": random fights played the way a player would, by pressing whatever buttons the screen offers. Every screen has to be drawable,
    /// every offered button has to work, and the battle has to stay consistent. Run it after changing the engine.
    /// </summary>
    static class Checks
    {
        public static int Run(GameData data, int seconds)
        {
            var random = new Random(1);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var problems = new Dictionary<string, int>();
            int fights = 0, rounds = 0, presses = 0, screens = 0;
            double slowest = 0;
            var results = new Dictionary<string, int>();
            var encounters = new List<string> { "goblin_patrol_1", "goblin_patrol_2", "goblin_raid_1", "village_encounter_villager_patrol_1", "village_encounter_villager_patrol_2", "bear_encounter_2" };
            void Problem(string what) { problems.TryGetValue(what, out int n); problems[what] = n + 1; }

            while (clock.Elapsed.TotalSeconds < seconds)
            {
                var s = new Settings
                {
                    language = fights % 2 == 0 ? "en-us" : "zh-cn", encounter = encounters[fights % encounters.Count], field = data.Fields[random.Next(data.Fields.Count)].ID, party = random.Next(3) == 0 ? "students" : "adventurers",
                    size = random.Next(1, 5), firearm = random.Next(4), melee = random.Next(3), speedA = random.Next(2) * 4, die = random.Next(4) > 0, groups = random.Next(2) == 0, freeStart = random.Next(4) > 0, seed = fights,
                    spare = random.Next(3) == 0 ? "firearm_rifle" : random.Next(2) == 0 ? "weapon_simple_cutlass" : "", armor = random.Next(4) == 0 ? "helm" : ""
                };
                string at = "";
                try
                {
                    var f = new WebFight(data, s);
                    var session = f.Session;
                    fights++;
                    for (int step = 0; step < 400; step++)
                    {
                        var before = clock.Elapsed.TotalMilliseconds;
                        var screen = session.View();
                        slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds - before);
                        screens++;
                        Look(screen, Problem);
                        Consistent(session.Battle, Problem);
                        if (screen.Go == null) { results.TryGetValue(screen.Result, out int n); results[screen.Result] = n + 1; break; }

                        var buttons = new List<UiButton>();
                        Collect(screen, buttons);
                        int roll = random.Next(100);
                        UiButton b = roll < 12 && screen.Planning ? screen.Auto.Enabled ? screen.Auto : screen.Go : roll < 26 || !screen.Planning ? screen.Go : buttons[random.Next(buttons.Count)];
                        if (!b.Enabled) { if (random.Next(10) == 0) session.Do(b.Command); continue; } // a disabled one must not break anything either
                        at = b.Command;
                        if (random.Next(3) == 0) { session.Hover(b.Command); Look(session.View(), Problem); screens++; if (random.Next(2) == 0) session.Hover(null); }
                        if (b == screen.Go && screen.Planning) rounds++;
                        presses++;
                        bool did = session.Do(b.Command);
                        if (!did && !b.Command.StartsWith("inspect")) Problem($"does nothing: {b.Command.Split(':')[0]} \"{b.Text}\"");
                    }
                }
                catch (Exception e) { Problem($"after [{at}] in {s.encounter}/{s.field} seed {s.seed}: {e.GetType().Name} {e.Message} {e.StackTrace?.Split('\n')[0].Trim()}"); fights++; }
            }
            Console.WriteLine($"{fights} fights, {rounds} rounds, {presses} buttons pressed, {screens} screens, slowest {slowest:0} ms; {string.Join(", ", results)}");
            foreach (var p in data.Problems) Problem("data: " + p);
            foreach (var p in problems) Console.WriteLine($"PROBLEM x{p.Value}: {p.Key}");
            Console.WriteLine(problems.Count == 0 ? "all fine" : $"{problems.Count} problems");
            return problems.Count == 0 ? 0 : 1;
        }

        static void Collect(BoardScreen s, List<UiButton> l)
        {
            void Add(UiButton b) { if (b != null) l.Add(b); }
            Add(s.Auto); Add(s.Copy); Add(s.Repeat); Add(s.Undo); Add(s.Resolve);
            foreach (var c in s.Columns) { if (c.Command != "") Add(new UiButton { Command = c.Command, Text = "column" }); foreach (var t in c.Tokens) if (t.Command != "") Add(new UiButton { Command = t.Command, Text = "token" }); }
            foreach (var a in s.Enemies) if (a.Command != "") Add(new UiButton { Command = a.Command, Text = a.Name });
            foreach (var block in s.Blocks) foreach (var r in block.Rows) if (r.Command != "") Add(new UiButton { Command = r.Command, Text = r.Text });
            foreach (var a in s.Allies)
            {
                Add(a.More); Add(a.Less);
                foreach (var x in a.Slots) { if (x.Command != "") Add(new UiButton { Command = x.Command, Text = x.Text, Enabled = x.Enabled }); Add(x.Earlier); Add(x.Later); }
                var m = a.Menu;
                if (m == null) continue;
                Add(m.Close); Add(m.Clear);
                var options = new List<UiOption>(m.Basic);
                options.AddRange(m.Moves);
                foreach (var w in m.Weapons) { options.AddRange(w.Options); foreach (var c in w.Controls) Add(c); }
                foreach (var o in options) if (o != null) { Add(o.Button); Add(o.Button); Add(o.Button); Add(o.Fill); Add(o.Earlier); Add(o.Later); }
                foreach (var b in m.FreeMoves) Add(b);
                foreach (var b in m.Parts) Add(b);
            }
        }

        /// <summary>Texts nobody filled in</summary>
        static void Look(BoardScreen s, Action<string> problem)
        {
            string all = Newtonsoft.Json.JsonConvert.SerializeObject(s);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(all, @"board_ui_\w+|\$[a-z]+\$|%%\w+")) problem("text: " + m.Value);
            foreach (var a in s.Enemies) if (a.Name == "") problem("no name");
            int open = 0;
            foreach (var a in s.Allies) if (a.Menu != null) open++;
            if (open > 1) problem("two menus open");
        }
        static void Consistent(BoardBattle b, Action<string> problem)
        {
            foreach (var a in b.Actors)
            {
                if (a.Rider >= 0) { if (a.Hp < 1) problem("rides a dead mount"); continue; } // not on the board, its posture is set when they part
                int cap = a.Mount >= 0 ? b.Actors[a.Mount].Hp : a.Hp;
                if (a.Hp < 0 || a.Hp > a.MaxHp || a.Posture < 0 || a.Posture > cap) problem("HP or posture out of bounds");
                if (!a.Escaped && (a.Pos < 0 || a.Pos >= b.Field.Columns)) problem("off the field");
                if (a.Hold >= 0 && (!a.CanAct || b.Actors[a.Hold].Pos != a.Pos)) problem("holds someone who is not there");
                int hands = 0;
                if (a.Hands != null) foreach (var w in a.Hands) hands += w.Hands == 0 ? 0 : 1;
                if (hands > 2) problem("three hands");
            }
        }
    }
}
