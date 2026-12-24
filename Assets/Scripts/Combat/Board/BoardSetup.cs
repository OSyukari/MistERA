using System;
using System.Collections.Generic;

namespace CombatBoard
{
    // Definitions from Data/Combat/board_*.json that need nothing from the game, and what is done with them before a battle starts.
    // Shared by the game (BoardLibrary, BoardBridge) and the web page (Tools/CombatWeb).

    /// <summary>What the new combat needs to know about an action on top of CombatAction ("board" in the def files). Today's combat ignores it</summary>
    [Serializable]
    public class BoardActionInfo
    {
        /// <summary>Not used in the new combat</summary>
        public bool exclude = false;
        /// <summary>Range in columns, below 0 = the action's own range</summary>
        public int range = -1;
        public MoveRef moveRef = MoveRef.Target;
        public HandMove hand = HandMove.None;
        public bool run = false, lunge = false, reload = false, grab = false, natural = false, windup = false, charge = false, headshot = false;

        public void Apply(BoardAction x)
        {
            if (range >= 0) x.Range = range;
            if (moveRef != MoveRef.Target) x.Ref = moveRef;
            x.Hand = hand;
            x.Run = run;
            x.Lunge = lunge;
            x.Reload = reload;
            x.Grab = grab;
            x.Natural = natural;
            x.Windup = windup;
            x.Charge = charge;
            x.Headshot = headshot;
        }
    }

    /// <summary>Collects definitions into BoardRules. Actions first, then everything that names them</summary>
    public class BoardRulesBuilder
    {
        readonly BoardRules rules;
        readonly Action<string> error;
        readonly Dictionary<string, BoardAction> actions = new Dictionary<string, BoardAction>();

        /// <summary>numbers: rules from the def files, null = defaults</summary>
        public BoardRulesBuilder(BoardRules numbers, Action<string> error)
        {
            rules = numbers ?? new BoardRules();
            rules.Actions = new List<BoardAction>();
            rules.Sets = new List<BoardSet>();
            rules.Executions = new List<BoardExecution>();
            this.error = error;
        }

        public void AddAction(BoardAction x)
        {
            if (actions.ContainsKey(x.ID)) { error($"duplicate action [{x.ID}]"); return; }
            if (x.Movement < 0 && x.Ref == MoveRef.Target) x.Ref = MoveRef.Away;
            actions[x.ID] = x;
            rules.Actions.Add(x);
        }
        /// <summary>Highest range and evasion it reacts to, below 0 = any</summary>
        public void AddCounter(string action, string counter, int maxRange, int maxEvasion)
        {
            if (!actions.TryGetValue(action, out var x) || !actions.TryGetValue(counter, out var c)) return;
            x.Counter = c;
            x.CounterMaxRange = maxRange < 0 ? int.MaxValue : maxRange;
            x.CounterMaxEvasion = maxEvasion < 0 ? int.MaxValue : maxEvasion;
        }
        /// <summary>A preset of today's combat. Left out if it uses something the new combat does not have, e.g. blocks</summary>
        public void AddPreset(string id, List<string> steps, bool favourite)
        {
            var set = new BoardSet { ID = id, Favourite = favourite };
            foreach (var step in steps)
            {
                if (!actions.TryGetValue(step, out var act)) return;
                set.Steps.Add(new BoardSetStep { Action = act });
            }
            if (set.Steps.Count > 0) rules.Sets.Add(set);
        }
        public void AddSet(BoardSetDef s)
        {
            var set = new BoardSet { ID = s.ID, Goal = s.goal, Listed = s.listed, Favourite = s.favourite, ChargerOnly = s.chargerOnly };
            foreach (var step in s.steps)
            {
                if (!actions.TryGetValue(step.action, out var act)) { error($"set [{s.ID}] skipped, there is no action [{step.action}]"); return; }
                set.Steps.Add(new BoardSetStep { Action = act, WeaponTag = step.weaponTag, TakeFirst = step.takeFirst, Hold = step.hold });
            }
            rules.Sets.Add(set);
        }
        public void AddExecution(BoardExecutionDef x)
        {
            if (!actions.TryGetValue(x.action, out var act)) { error($"execution [{x.damageType}] skipped, there is no action [{x.action}]"); return; }
            rules.Executions.Add(new BoardExecution { DamageType = x.damageType, Action = act, Parts = x.parts, GroundOnly = x.groundOnly });
        }
        public BoardRules Done()
        {
            rules.Prepare();
            return rules;
        }
    }

    [Serializable]
    public class BoardSetStepDef
    {
        public string action = "";
        /// <summary>Use this action on the carried weapon with this tag, empty = no particular one</summary>
        public string weaponTag = "";
        /// <summary>Draw that weapon on the way instead, right after a move</summary>
        public bool takeFirst = false;
        public BoardHold hold = null;
    }

    /// <summary>A sequence enemies can pick, besides CombatActionPresets. See BoardSet</summary>
    [Serializable]
    public class BoardSetDef
    {
        public string ID = "";
        public string goal = BoardSet.Hit;
        public bool listed = false, favourite = false, chargerOnly = false;
        public List<BoardSetStepDef> steps = new List<BoardSetStepDef>();
    }

    [Serializable]
    public class BoardExecutionDef
    {
        /// <summary>Slash, Pierce, Blunt</summary>
        public string damageType = "";
        public string action = "";
        public List<string> parts = new List<string>();
        public bool groundOnly = false;
    }

    [Serializable]
    public class BoardFieldDef
    {
        public string ID = "";
        public int columns = 5;
        /// <summary>Movement needed to leave a column</summary>
        public int distance = 2;
        /// <summary>How many columns far anyone can see, -1 = no limit</summary>
        public int sight = -1;
        public bool dark = false;
        /// <summary>Start columns counted from 1. Several = members take them in turn. Support starts one column further out</summary>
        public List<int> startA = null, startB = null;
        /// <summary>Terrain by chance (0 to 1), rolled for every column when a fight starts</summary>
        public Dictionary<string, float> roll = new Dictionary<string, float>();
        /// <summary>Terrain that is always there, by column counted from 1</summary>
        public Dictionary<int, List<string>> terrain = new Dictionary<int, List<string>>();
    }

    public enum BoardTrait { Animal, Swarm, Coward, Elite, Clever, Grabber, Wrestler, Gunner, NightEyes, Charger, Mount }

    /// <summary>How a kind of character fights. Every entry that matches is applied in order</summary>
    [Serializable]
    public class BoardFighterDef
    {
        /// <summary>Tags of race and template</summary>
        public List<string> requireTags = new List<string>();
        public List<string> excludeTags = new List<string>();
        /// <summary>One carried weapon has all of these</summary>
        public List<string> requireWeaponTags = new List<string>();

        /// <summary>See BoardActor. Mount: carries whoever is listed before it in the encounter</summary>
        public List<BoardTrait> traits = new List<BoardTrait>();
        public int speed = 0;
        /// <summary>Lowest level of a combat skill: firearm, projectile, melee. The character's own skill counts if it is higher</summary>
        public Dictionary<string, int> skills = new Dictionary<string, int>();
        public List<BoardNaturalHit> naturalHits = null, mountedHits = null;
        /// <summary>IDs of the sets and presets it knows, null = everything its weapons allow that is not listed</summary>
        public List<string> moveset = null;
        /// <summary>Goals repeated in order</summary>
        public List<string> rhythm = null;

        public bool Matches(List<string> tags, List<BoardWeapon> weapons)
        {
            foreach (var t in requireTags) if (!tags.Contains(t)) return false;
            foreach (var t in excludeTags) if (tags.Contains(t)) return false;
            if (requireWeaponTags.Count == 0) return true;
            foreach (var w in weapons)
            {
                bool all = true;
                foreach (var t in requireWeaponTags) if (!w.Has(t)) { all = false; break; }
                if (all) return true;
            }
            return false;
        }
        public void Apply(BoardActor a)
        {
            foreach (var t in traits) switch (t)
            {
                case BoardTrait.Animal: a.Animal = true; break;
                case BoardTrait.Swarm: a.Swarm = true; break;
                case BoardTrait.Coward: a.Coward = true; break;
                case BoardTrait.Elite: a.Elite = true; break;
                case BoardTrait.Clever: a.Clever = true; break;
                case BoardTrait.Grabber: a.Grabber = true; break;
                case BoardTrait.Wrestler: a.Wrestler = true; break;
                case BoardTrait.Gunner: a.Gunner = true; break;
                case BoardTrait.NightEyes: a.NightEyes = true; break;
                case BoardTrait.Charger: a.Charger = true; break;
                case BoardTrait.Mount: a.CanCarry = true; break;
            }
            a.Speed += speed;
            foreach (var s in skills) if (a.Skill(s.Key) < s.Value) a.Skills[s.Key] = s.Value;
            if (naturalHits != null) a.NaturalHits = naturalHits;
            if (mountedHits != null) a.MountedHits = mountedHits;
            if (moveset != null) a.Moveset = new HashSet<string>(moveset);
            if (rhythm != null) a.Rhythm = rhythm;
        }
    }

    public static class BoardSetup
    {
        /// <summary>Someone without any weapon</summary>
        public const string BareHands = "natural_fists";
        /// <summary>0.7f is 0.69999999 as a double, enough to round damage the wrong way. This gives the number as written in the file</summary>
        public static double Exact(float value) { return Math.Round((double)value, 4); }

        /// <summary>terrain: finds a definition by ID, null if it does not exist</summary>
        public static BoardField Field(BoardFieldDef def, Func<string, BoardTerrain> terrain, Func<double> random)
        {
            var f = new BoardField { ID = def.ID, Columns = def.columns, Distance = def.distance, Sight = def.sight, Dark = def.dark, Terrain = new List<List<BoardTerrain>>() };
            for (int i = 1; i <= def.columns; i++)
            {
                var column = new List<BoardTerrain>();
                void Add(string id) { var t = terrain(id); if (t != null && !column.Contains(t)) column.Add(t); }
                if (def.terrain.TryGetValue(i, out var ids)) foreach (var id in ids) Add(id);
                foreach (var r in def.roll) if (random() < r.Value) Add(r.Key);
                f.Terrain.Add(column);
            }
            return f;
        }

        /// <summary>Body part of the board an equipment slot belongs to, null if none. The neck is a gap, protected by whatever covers the torso</summary>
        public static string PartOf(string slot)
        {
            switch (slot)
            {
                case "Hair": case "Face": case "Eyes": return "Head";
                case "Torso": case "Shoulder": case "Arm": case "Hand": case "Lower": case "Thigh": case "Leg": case "Feet": return slot;
                default: return null;
            }
        }

        /// <summary>
        /// Give everyone a role and a place. The lists are in team order, front row first, frontA and frontB = how many of them stand in it.<br/>
        /// A mount on side B carries whoever is listed right before it: the order of the player's party means nothing
        /// </summary>
        public static BoardBattle Battle(BoardField field, BoardFieldDef def, List<BoardActor> teamA, int frontA, List<BoardActor> teamB, int frontB, int die)
        {
            Place(def, Side.A, teamA, frontA, null);
            var ridden = new List<BoardActor>();
            for (int i = 1; i < teamB.Count; i++) if (teamB[i].CanCarry && !teamB[i - 1].Animal) ridden.Add(teamB[i]);
            Place(def, Side.B, teamB, frontB, ridden);

            var actors = new List<BoardActor>(teamA);
            actors.AddRange(teamB);
            var b = new BoardBattle(field, actors) { Die = die };
            foreach (var m in ridden) b.Ride(actors[m.Index - 1], m);
            return b;
        }
        static void Place(BoardFieldDef def, Side side, List<BoardActor> team, int front, List<BoardActor> ridden)
        {
            if (side == Side.B) // people with a gun: half of the group stays behind and shoots, the last ones first since support comes last
            {
                int guns = 0, people = team.Count - ridden.Count;
                foreach (var a in team) if (a.Gunner) guns++;
                int back = Math.Min(guns, people / 2);
                if (guns > 0) for (int i = team.Count - 1; i >= 0; i--)
                {
                    if (ridden.Contains(team[i])) continue;
                    bool behind = team[i].Gunner && back > 0;
                    team[i].Role = behind ? BoardRole.Back : BoardRole.Front;
                    if (behind) back--;
                }
            }
            int n = 0;
            for (int i = 0; i < team.Count; i++)
            {
                var a = team[i];
                a.Side = side;
                if (ridden != null && ridden.Contains(a)) a.Ready(team[i - 1].Pos);
                else a.Ready(StartColumn(def, side, n++, i >= front || a.Role == BoardRole.Back));
            }
        }

        static readonly List<int> defaultA = new List<int> { 2 }, defaultB = new List<int> { 4 };
        /// <summary>Counted from 0. Support starts one column further away from the other side</summary>
        static int StartColumn(BoardFieldDef def, Side side, int index, bool support)
        {
            var a = def.startA != null && def.startA.Count > 0 ? def.startA : defaultA;
            var b = def.startB != null && def.startB.Count > 0 ? def.startB : defaultB;
            var own = side == Side.A ? a : b;
            var other = side == Side.A ? b : a;
            int column = own[index % own.Count], outward = Math.Sign(column - other[0]);
            if (outward == 0) outward = side == Side.A ? -1 : 1;
            return Math.Min(def.columns, Math.Max(1, column + (support ? outward : 0))) - 1;
        }
    }
}
