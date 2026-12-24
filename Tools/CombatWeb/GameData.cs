using System;
using System.Collections.Generic;
using System.IO;
using CombatBoard;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CombatWeb
{
    /// <summary>
    /// The game's own def files, read without the game: the counterpart of BoardLibrary and BoardBridge in Assets/Scripts/Combat.<br/>
    /// A property added there has to be read here as well.
    /// </summary>
    public sealed class GameData
    {
        // where combat, items, races and the characters of the simulation are defined. Text files elsewhere are not needed and would take long
        static readonly string[] folders = { "Combat", "ItemDefs", "RaceDefs", "FactionDefs/BB_Village", "FactionDefs/Expeditions/Cave", "FactionDefs/Others_nsfw/EraFL", "FactionDefs/BA_Utnapishtim" };

        public readonly BoardRules Rules;
        public readonly List<BoardFieldDef> Fields = new List<BoardFieldDef>();
        public readonly List<BoardFighterDef> Fighters = new List<BoardFighterDef>();
        public readonly Dictionary<string, JObject> Encounters = new Dictionary<string, JObject>(), Generators = new Dictionary<string, JObject>(), Characters = new Dictionary<string, JObject>();
        public readonly List<string> Problems = new List<string>();
        readonly Dictionary<string, BoardTerrain> terrain = new Dictionary<string, BoardTerrain>();
        readonly Dictionary<string, JObject> items = new Dictionary<string, JObject>(), races = new Dictionary<string, JObject>(), parts = new Dictionary<string, JObject>();
        readonly Dictionary<string, Dictionary<string, string>> texts = new Dictionary<string, Dictionary<string, string>>();
        public readonly JObject Party;

        /// <summary>Changes when any file does</summary>
        public static string Stamp(string root, string toolDir)
        {
            long newest = File.GetLastWriteTimeUtc(Path.Combine(toolDir, "party.json")).Ticks;
            int n = 0;
            foreach (var f in Files(root)) { n++; newest = Math.Max(newest, File.GetLastWriteTimeUtc(f).Ticks); }
            return n + "." + newest;
        }
        static IEnumerable<string> Files(string root)
        {
            foreach (var folder in folders)
            {
                var dir = Path.Combine(root, "Data", folder);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories)) if (!f.Contains("forbidCopy")) yield return f;
            }
        }

        public GameData(string root, string toolDir)
        {
            var actions = new List<JObject>();
            var presets = new List<JObject>();
            var sets = new List<BoardSetDef>();
            var executions = new List<BoardExecutionDef>();
            BoardRules numbers = null;

            foreach (var file in Files(root))
            {
                JObject o;
                try { o = JToken.Parse(File.ReadAllText(file)) as JObject; }
                catch (JsonException e) { Problems.Add($"{Path.GetFileName(file)}: {e.Message}"); continue; }
                if (o == null) continue;
                if (Text(o, "baseID") != "") Characters[Text(o, "baseID")] = o;
                foreach (var x in Objects(o, "Items", "list")) items.TryAdd(Text(x, "id"), x);
                foreach (var x in Objects(o, "CombatActions", "list")) actions.Add(x);
                foreach (var x in Objects(o, "CombatActionPresets", "list")) presets.Add(x);
                foreach (var x in Objects(o, "Encounters", "list")) Encounters.TryAdd(Text(x, "ID"), x);
                foreach (var x in Objects(o, "Character_Bases", "generators")) Generators.TryAdd(Text(x, "ID"), x);
                foreach (var x in Objects(o, "humanoid_Races", "list")) races.TryAdd(Text(x, "ID"), x);
                foreach (var x in Objects(o, "BodyPartBases", "BodyPart_Base")) parts.TryAdd(Text(x, "id"), x);
                if (Get(Get(o, "Dictionary"), "Entries") is JObject languages) foreach (var l in languages.Properties())
                {
                    if (!texts.TryGetValue(l.Name, out var t)) texts[l.Name] = t = new Dictionary<string, string>();
                    if (l.Value is JObject entries) foreach (var e in entries.Properties()) t.TryAdd(e.Name, e.Value.ToString());
                }
                if (Get(o, "BoardCombat") is JObject board)
                {
                    foreach (var x in Objects(board, "actions")) actions.Add(x);
                    foreach (var x in Objects(board, "sets")) sets.Add(x.ToObject<BoardSetDef>());
                    foreach (var x in Objects(board, "executions")) executions.Add(x.ToObject<BoardExecutionDef>());
                    foreach (var x in Objects(board, "terrain")) terrain.TryAdd(Text(x, "ID"), x.ToObject<BoardTerrain>());
                    foreach (var x in Objects(board, "fields")) Fields.Add(x.ToObject<BoardFieldDef>());
                    foreach (var x in Objects(board, "fighters")) Fighters.Add(x.ToObject<BoardFighterDef>());
                    if (Get(board, "rules") is JObject n) numbers = n.ToObject<BoardRules>();
                }
            }

            var builder = new BoardRulesBuilder(numbers, Problems.Add);
            foreach (var a in actions) if (Get(Get(a, "board"), "exclude")?.Value<bool>() != true) builder.AddAction(Action(a));
            foreach (var a in actions)
            {
                var counters = Strings(Get(a, "Reaction"), "CounterMoves");
                var when = Get(Get(a, "Reaction"), "TriggerConditions");
                if (counters.Count > 0) builder.AddCounter(Text(a, "ID"), counters[0], Int(when, "MaxRange", -1), Int(when, "MaxEvasion", -1));
            }
            foreach (var p in presets) if (Get(p, "forbidUseInRandom")?.Value<bool>() != true) builder.AddPreset(Text(p, "ID"), Strings(p, "actions"), Get(p, "favourite")?.Value<bool>() == true);
            foreach (var s in sets) builder.AddSet(s);
            foreach (var x in executions) builder.AddExecution(x);
            Rules = builder.Done();
            Party = JObject.Parse(File.ReadAllText(Path.Combine(toolDir, "party.json")));
        }

        /* ---------- json, names ignore case like in the game ---------- */

        public static JToken Get(JToken o, string key) { return (o as JObject)?.GetValue(key, StringComparison.OrdinalIgnoreCase) is JToken t && t.Type != JTokenType.Null ? t : null; }
        public static string Text(JToken o, string key) { return Get(o, key)?.ToString() ?? ""; }
        public static int Int(JToken o, string key, int otherwise = 0) { return Get(o, key)?.Value<int>() ?? otherwise; }
        static double Number(JToken o, string key, double otherwise = 0) { return Get(o, key) is JToken t ? Math.Round(t.Value<double>(), 4) : otherwise; }
        public static List<string> Strings(JToken o, string key)
        {
            var l = new List<string>();
            if (Get(o, key) is JArray a) foreach (var x in a) l.Add(x.ToString());
            return l;
        }
        public static List<JObject> Objects(JToken o, params string[] path)
        {
            foreach (var key in path) o = Get(o, key);
            var l = new List<JObject>();
            if (o is JArray a) foreach (var x in a) if (x is JObject y) l.Add(y);
            return l;
        }

        /* ---------- texts ---------- */

        /// <summary>Same as LocalizeDictionary.QueryThenParse: %%key%% inside a text is replaced by that text</summary>
        public string Query(string key, string language)
        {
            if (!texts.TryGetValue(language, out var t) || !t.TryGetValue(key, out var s))
                if (!texts.TryGetValue("zh-cn", out t) || !t.TryGetValue(key, out s)) return key;
            for (int depth = 0; depth < 4 && s.Contains("%%"); depth++)
            {
                int a = s.IndexOf("%%"), b = s.IndexOf("%%", a + 2);
                if (b < 0) break;
                string inner = s.Substring(a + 2, b - a - 2);
                s = s.Substring(0, a) + (inner == key ? "" : Query(inner, language)) + s.Substring(b + 2);
            }
            // links to tooltips of the game's own text
            int from;
            while ((from = s.IndexOf("<link")) >= 0) { int to = s.IndexOf('>', from); if (to < 0) break; s = s.Remove(from, to - from + 1).Replace("</link>", ""); }
            return s;
        }
        public BoardTerrain Terrain(string id)
        {
            if (terrain.TryGetValue(id, out var t)) return t;
            Problems.Add($"unknown terrain [{id}]");
            return null;
        }

        /* ---------- actions and items, see BoardLibrary ---------- */

        static BoardAction Action(JObject a)
        {
            var x = new BoardAction
            {
                ID = Text(a, "ID"), Tags = Strings(a, "tags"), RequireTags = Strings(Get(a, "itemRequirement"), "requireTags"),
                Movement = Int(a, "Movement"), Evasion = Int(a, "Evasion"), PostureMod = Int(a, "PostureMod"), SpeedMod = Int(a, "speedMod"), HideInSelect = Get(a, "HideInSelect")?.Value<bool>() == true
            };
            if ((x.Movement != 0 || x.Evasion != 0) && !x.Tags.Contains("movement")) x.Tags.Add("movement");
            if (Text(a, "$type").StartsWith("CombatAction_Attack"))
            {
                x.IsAttack = true;
                x.Tracking = Number(a, "tracking");
                x.Strength = Number(a, "strength");
                x.Range = Int(a, "range");
                x.MoveType = Get(a, "moveType")?.ToString() ?? "None";
            }
            if (Get(Get(a, "extraMods"), "mods") is JObject mods) foreach (var stat in mods.Properties()) foreach (var m in stat.Value)
                x.Mods.Add(new BoardMod { Stat = stat.Name, RequireTags = Strings(m, "requireTags"), Value = Number(m, "Value") });
            (Get(a, "board") as JObject)?.ToObject<BoardActionInfo>().Apply(x);
            return x;
        }

        static JToken Component(JObject item, string type)
        {
            foreach (var c in Objects(item, "itemComps_Template")) if (Text(c, "compType") == "ItemComponent_" + type) return Get(c, "comp_" + type);
            return null;
        }
        static BoardWeapon Weapon(string id, List<string> tags, JToken w, bool partOfBody)
        {
            var x = new BoardWeapon
            {
                ID = id, Tags = tags, Hands = partOfBody ? 0 : Int(w, "hands", 1), Balance = Int(w, "Balance"), Magazine = Int(w, "magazine"), ShotRange = Int(w, "shotRange"), Closest = Int(w, "closest"),
                Skill = Text(w, "skill"), SkillLevel = Int(w, "skillLevel"), SkillPenalty = Number(w, "skillPenalty")
            };
            if (Get(w, "DamageTypes") is JObject types) foreach (var d in types.Properties())
            {
                var to = Strings(d.Value, "targetDamageTypes");
                x.Damage[d.Name] = new BoardDamage { Ratio = Number(d.Value, "convertRatio", 1), Type = to.Count > 0 ? to[0] : "" };
            }
            return x;
        }
        static BoardArmor Armor(string id, JToken d, JToken worn)
        {
            var layers = Objects(d, "armorLayers");
            if (layers.Count == 0) return null;
            int integrity = Int(d, "integrity", -1);
            var x = new BoardArmor { ID = id, Rigid = Get(d, "rigid")?.Value<bool>() == true, Integrity = integrity > -1 ? integrity : double.MaxValue };
            foreach (var layer in layers) foreach (var type in Strings(layer, "applyToDamageTypes"))
            {
                x.Layers.TryGetValue(type, out var had);
                x.Layers[type] = had + Int(layer, "damageReductionValue");
            }
            var slots = Strings(d, "protects");
            if (slots.Count == 0) { slots = Strings(worn, "equipSlot"); slots.AddRange(Strings(worn, "coverSlot")); }
            foreach (var slot in slots)
            {
                string part = BoardSetup.PartOf(slot);
                if (part != null && !x.Parts.Contains(part)) x.Parts.Add(part);
            }
            return x.Parts.Count > 0 ? x : null;
        }

        /* ---------- fighters, see BoardBridge ---------- */

        /// <summary>A fighter before it is on the board, and the key of its name</summary>
        public sealed class Fighter { public BoardActor Actor; public string NameKey = ""; public JObject Names = null; public string Id = ""; }

        /// <summary>From a generator of the game, e.g. creature_goblin_club, or from a character's own file</summary>
        public Fighter Character(string id, List<string> extraItems, Func<double> random)
        {
            Generators.TryGetValue(id, out var g);
            var bases = Strings(g, "targetBaseIDs");
            if (!Characters.TryGetValue(bases.Count > 0 ? bases[0] : id, out var c)) { Problems.Add($"unknown character [{id}]"); return null; }
            var t = Get(c, "Template");
            var carried = new List<string>();
            foreach (var i in Objects(t, "initialInventory")) carried.Add(Text(i, "ID"));
            foreach (var i in Objects(g, "inventoryOverride")) carried.Add(Text(i, "ID"));
            if (extraItems != null) carried.AddRange(extraItems);
            int Vary(string stat, string variation, int otherwise) { int v = Int(g, variation); return Int(t, stat, otherwise) + (v > 0 ? (int)Math.Floor(random() * (2 * v + 1)) - v : 0); }
            var f = Make(Text(c, "race"), Strings(t, "actorKeyword"), Vary("stat_STR", "str_var", 10), Vary("stat_CON", "con_var", 10), Vary("Weight", "weightVariation", 70), carried);
            f.Id = id;
            f.NameKey = Text(g, "title") != "" ? Text(g, "title") : Text(c, "firstName") != "" ? Text(c, "firstName") : Text(c, "title");
            return f;
        }
        /// <summary>From party.json, for fighters the game does not have</summary>
        public Fighter Custom(JObject c, List<string> extraItems)
        {
            var carried = Strings(c, "items");
            if (extraItems != null) carried.AddRange(extraItems);
            var f = Make(Text(c, "race"), Strings(c, "tags"), Int(c, "STR", 10), Int(c, "CON", 10), Int(c, "weight", 70), carried);
            f.Names = Get(c, "name") as JObject;
            if (Get(c, "skills") is JObject skills) foreach (var s in skills.Properties()) f.Actor.Skills[s.Name] = s.Value.Value<int>();
            return f;
        }

        Fighter Make(string raceID, List<string> tags, int str, int con, int weight, List<string> carried)
        {
            if (!races.TryGetValue(raceID, out var race)) Problems.Add($"unknown race [{raceID}]");
            var a = new BoardActor { Kind = raceID, Str = str, Weight = Math.Max(1, weight), MaxHp = Math.Max(1, 10 + con / 2 - 5) }; // as stats_derived_extended_hp
            a.Hp = a.Posture = a.SyncedHp = a.MaxHp;
            tags.AddRange(Strings(race, "RaceType"));

            var worn = new List<(int layer, BoardArmor armor)>();
            BoardWeapon light = null;
            foreach (var id in carried)
            {
                if (!items.TryGetValue(id, out var item)) { Problems.Add($"unknown item [{id}]"); continue; }
                var itemTags = Strings(item, "Tags");
                var equip = Component(item, "Equippable");
                if (Component(item, "Weapon") is JToken w) a.Weapons.Add(Weapon(id, itemTags, w, false));
                else if (itemTags.Contains("combat_light")) { light = Weapon(id, itemTags, null, false); light.IsLight = true; }
                else if (equip != null && Component(item, "Defense") is JToken d && Armor(id, d, equip) is BoardArmor armor) worn.Add((Text(equip, "equipLayer") == "Outer" ? 0 : Text(equip, "equipLayer") == "Inner" ? 1 : 2, armor));
            }
            for (int layer = 0; layer < 3; layer++) foreach (var x in worn) if (x.layer == layer) a.Worn.Add(x.armor);

            var known = new HashSet<string>();
            void Body(string id)
            {
                if (!parts.TryGetValue(id, out var p) || !known.Add(id)) return;
                if ((Get(Get(p, "NaturalWeapon"), "DamageTypes") as JObject)?.Count > 0) a.Weapons.Add(Weapon(id, Strings(p, "tags"), Get(p, "NaturalWeapon"), true));
                foreach (var child in Strings(p, "childID")) Body(child);
            }
            Body(Text(race, "bodyPartRoot"));
            if (a.Weapons.Count == 0) a.Weapons.Add(new BoardWeapon { ID = BoardSetup.BareHands, Hands = 0 });
            if (light != null) a.Weapons.Add(light);

            foreach (var def in Fighters) if (def.Matches(tags, a.Weapons)) def.Apply(a);
            return new Fighter { Actor = a };
        }
    }
}
