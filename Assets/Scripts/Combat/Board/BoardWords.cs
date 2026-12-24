using System;
using System.Collections.Generic;
using System.Globalization;

namespace CombatBoard
{
    /// <summary>Texts for the board. Where they come from is given from outside: the game's dictionary, names and items, or the web tool's</summary>
    public class BoardWords
    {
        /// <summary>Text of a key in the current language</summary>
        public Func<string, string> Query = k => k;
        /// <summary>Name of a fighter by index</summary>
        public Func<int, string> ActorName = i => i.ToString();
        public Func<BoardWeapon, string> WeaponName = null;
        public Func<BoardArmor, string> ArmorName = null;

        /// <summary>Fighters nobody in the party can make out: their names never appear</summary>
        public List<int> Hidden = new List<int>();

        /// <summary>Interface text, see Data/Combat/board_ui.json. Then pairs of placeholder and value</summary>
        public string Ui(string key, params object[] values) { return Fill(Query("board_ui_" + key), values); }
        public string Text(string key, params object[] values) { return Fill(Query(key), values); }
        static string Fill(string text, object[] values)
        {
            for (int i = 0; i + 1 < values.Length; i += 2) text = text.Replace("$" + values[i] + "$", values[i + 1] is double d ? Number(d) : values[i + 1]?.ToString() ?? "");
            return text;
        }

        public static string Number(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }
        public static string Signed(double v) { return v.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture); }

        public string Name(int index) { return index < 0 ? " - " : Hidden.Contains(index) ? Ui("darkOne") : ActorName(index); }
        public string Names(List<int> l)
        {
            var names = new List<string>();
            foreach (int i in l) names.Add(Name(i));
            return string.Join(", ", names);
        }
        public string Weapon(BoardWeapon w) { return w == null ? " - " : WeaponName != null ? WeaponName(w) : Query(w.ID); }
        public string Armor(BoardArmor a) { return a == null ? " - " : ArmorName != null ? ArmorName(a) : Query(a.ID); }
        public string Column(int column) { return Text("board_column", "n", column + 1); }
        public string Part(string part) { return Query("part_" + part); }
        public string Result(StepResult r) { return Query("ActionResultString_" + r); }
        /// <summary>1st, 2nd...</summary>
        public string Nth(int n) { return Ui(n <= 3 ? "nth" + n : "nthN", "n", n); }

        public string Message(BoardMessage m)
        {
            // both numbers of a check that failed are in Have and Need, the texts name them after what was checked
            return Text(m.Key,
                "self", Name(m.Self), "name", Name(m.Name), "weapon", Weapon(m.Weapon), "item", Armor(m.Armor),
                "part", string.IsNullOrEmpty(m.Part) ? "" : Part(m.Part), "cover", string.IsNullOrEmpty(m.Terrain) ? "" : Query("cover_" + m.Terrain),
                "exec", string.IsNullOrEmpty(m.Action) ? "" : Query(m.Action), "loc", Column(m.Column),
                "have", m.Have, "reach", m.Have, "tracking", m.Have, "distance", m.Need, "evasion", m.Need,
                "amount", Signed(m.Amount), "posturedmg", Signed(m.Amount), "hpdmg", Signed(m.HpDamage));
        }

        /// <summary>One played action in one line, for logs</summary>
        public string Line(BoardStep w)
        {
            string s = $"{Name(w.Owner)}: {Query(w.Action.ID)}";
            if (w.Action.NeedsTarget && w.Target >= 0) s += $" -> {Name(w.Target)}";
            s += $" [{Result(w.Result)}]";
            if (w.Messages != null) foreach (var m in w.Messages) s += " | " + Message(m);
            return s;
        }
    }
}
