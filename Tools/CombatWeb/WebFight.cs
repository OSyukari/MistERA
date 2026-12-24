using System;
using System.Collections.Generic;
using CombatBoard;
using Newtonsoft.Json.Linq;

namespace CombatWeb
{
    /// <summary>What the toolbar of the page chooses</summary>
    public sealed class Settings
    {
        public string language = "en-us", encounter = "goblin_patrol_2", field = "";
        /// <summary>Changes to the field, null = as defined</summary>
        public int? columns, distance, sight;
        public bool? dark;
        public List<int> startA, startB;
        /// <summary>adventurers or students</summary>
        public string party = "adventurers";
        public int size = 3;
        public int firearm = 0, projectile = 0, melee = 0;
        /// <summary>Item every party member carries on top, empty = none</summary>
        public string spare = "";
        /// <summary>plate, helm or empty</summary>
        public string armor = "";
        public int speedA = 0, speedB = 0;
        public bool die = true, groups = false, lantern = true;
        /// <summary>First round: whatever is used first is already in hand. Off = everyone holds their main weapon</summary>
        public bool freeStart = true;
        public int? seed;
    }

    /// <summary>One fight in the page, the counterpart of BoardFight in the game</summary>
    public sealed class WebFight
    {
        static readonly string[] plate = { "clothing_outer_breastplate", "clothing_outer_gauntlet", "clothing_outer_waistplate", "clothing_outer_boots" };

        public readonly BoardSession Session;
        public readonly GameData Data;
        /// <summary>Picture of a fighter by index, path below Data/</summary>
        public readonly Dictionary<int, string> Faces = new Dictionary<int, string>();
        public string Language;
        readonly List<GameData.Fighter> fighters = new List<GameData.Fighter>();
        readonly Dictionary<int, int> numbers = new Dictionary<int, int>();

        public WebFight(GameData data, Settings s)
        {
            Data = data;
            Language = s.language;
            var dice = s.seed != null ? new Random(s.seed.Value) : new Random();
            Func<double> random = dice.NextDouble;
            if (!data.Encounters.TryGetValue(s.encounter, out var encounter)) throw new ArgumentException($"no encounter [{s.encounter}]");
            var def = FieldOf(data, s, GameData.Text(encounter, "field"));

            var extra = new List<string>();
            if (s.spare != "") extra.Add(s.spare);
            if (s.armor != "") extra.AddRange(plate);
            if (s.armor == "helm") extra.Add("clothing_outer_head_helmet");
            var front = new List<GameData.Fighter>();
            var support = new List<GameData.Fighter>();
            void Join(GameData.Fighter f, bool behind) { if (f != null) (behind ? support : front).Add(f); }
            int left = s.size;
            if (s.party == "students") foreach (var id in GameData.Strings(data.Party, "students")) { if (left-- > 0) Join(data.Character(id, extra, random), false); }
            else foreach (var c in GameData.Objects(data.Party, "adventurers")) if (left-- > 0) Join(data.Custom(c, extra), GameData.Get(c, "support")?.Value<bool>() == true);
            var party = new List<GameData.Fighter>(front);
            party.AddRange(support);
            if (party.Count == 0) throw new ArgumentException("nobody in the party");
            int frontA = front.Count;
            var lantern = def.dark && s.lantern ? new BoardWeapon { ID = "item_lantern", Tags = new List<string> { "combat_light" }, IsLight = true } : null;
            foreach (var f in party)
            {
                f.Actor.Speed += s.speedA;
                Raise(f.Actor, "firearm", s.firearm);
                Raise(f.Actor, "projectile", s.projectile);
                Raise(f.Actor, "melee", s.melee);
            }
            if (lantern != null) party[0].Actor.Weapons.Add(lantern);

            front = new List<GameData.Fighter>();
            support = new List<GameData.Fighter>();
            foreach (var id in GameData.Strings(encounter, "frontline")) Join(data.Character(id, null, random), false);
            if (s.groups) foreach (var id in GameData.Strings(GameData.Get(data.Party, "groups"), s.encounter))
                Join(GameData.Get(GameData.Get(data.Party, "extra"), id) is JObject c ? data.Custom(c, null) : data.Character(id, null, random), false);
            foreach (var id in GameData.Strings(encounter, "support")) Join(data.Character(id, null, random), true);
            var enemies = new List<GameData.Fighter>(front);
            enemies.AddRange(support);
            foreach (var f in enemies) f.Actor.Speed += s.speedB;

            fighters.AddRange(party);
            fighters.AddRange(enemies);
            var battle = BoardSetup.Battle(BoardSetup.Field(def, data.Terrain, random), def, Actors(party), frontA, Actors(enemies), front.Count, s.die ? data.Rules.SpeedDie : 0);
            if (!s.freeStart) foreach (var a in battle.Actors)
            {
                a.Hands = new List<BoardWeapon> { a.Weapons[0] };
                foreach (var w in a.Weapons) if (w.IsLight && a.Weapons[0].Hands < 2 && w != a.Weapons[0]) a.Hands.Add(w);
            }
            Number(battle);
            foreach (var a in battle.Actors)
            {
                string id = fighters[a.Index].Id;
                if (id.StartsWith("Campaign1_Char_")) { string name = id.Substring(15); Faces[a.Index] = $"FactionDefs/BA_Utnapishtim/{name}/{name}_Ark_Uniform_Icon.png"; }
                else if (id.StartsWith("village_huntsman")) Faces[a.Index] = "FactionDefs/BB_Village/village_huntsman.png";
            }

            var engine = new BoardEngine(data.Rules, random);
            Session = new BoardSession(engine, new BoardPlanner(engine), battle, new BoardWords { Query = key => data.Query(key, Language), ActorName = NameOf });
        }
        static void Raise(BoardActor a, string skill, int level) { if (a.Skill(skill) < level) a.Skills[skill] = level; }
        static List<BoardActor> Actors(List<GameData.Fighter> l)
        {
            var r = new List<BoardActor>();
            foreach (var f in l) r.Add(f.Actor);
            return r;
        }

        public static BoardFieldDef FieldOf(GameData data, Settings s, string ofEncounter)
        {
            BoardFieldDef Find(string id) { return data.Fields.Find(f => f.ID == id); }
            var f = Find(s.field) ?? Find(ofEncounter) ?? Find("open") ?? new BoardFieldDef();
            int columns = Math.Min(24, Math.Max(2, s.columns ?? f.columns));
            List<int> Inside(List<int> l) { return l?.ConvertAll(n => Math.Min(columns, Math.Max(1, n))); }
            return new BoardFieldDef
            {
                ID = f.ID, columns = columns, distance = Math.Min(9, Math.Max(1, s.distance ?? f.distance)), sight = s.sight ?? f.sight, dark = s.dark ?? f.dark,
                startA = Inside(s.startA != null && s.startA.Count > 0 ? s.startA : f.startA), startB = Inside(s.startB != null && s.startB.Count > 0 ? s.startB : f.startB), roll = f.roll, terrain = f.terrain
            };
        }

        /* ---------- names ---------- */

        string Plain(int index)
        {
            var f = fighters[index];
            return f.Names != null ? GameData.Text(f.Names, Language) : Data.Query(f.NameKey, Language);
        }
        /// <summary>Numbers for enemies that share a name, whatever the language</summary>
        void Number(BoardBattle b)
        {
            var seen = new Dictionary<string, List<int>>();
            foreach (var a in b.Actors)
            {
                if (a.Side != Side.B) continue;
                string name = Plain(a.Index);
                if (!seen.TryGetValue(name, out var l)) seen[name] = l = new List<int>();
                l.Add(a.Index);
            }
            foreach (var l in seen.Values) if (l.Count > 1) for (int i = 0; i < l.Count; i++) numbers[l[i]] = i + 1;
        }
        string NameOf(int index) { return numbers.TryGetValue(index, out int n) ? $"{Plain(index)} {n}" : Plain(index); }
    }
}
