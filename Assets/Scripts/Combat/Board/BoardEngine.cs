using System;
using System.Collections.Generic;

namespace CombatBoard
{
    /// <summary>
    /// The rules that only look at a battle: weapons, damage, grapples, the line, terrain, sight and light.<br/>
    /// BoardEngine.Resolve plays a round, BoardEngine.AI decides for enemies.
    /// </summary>
    public partial class BoardEngine
    {
        public const string WeakSpot = "weak";
        /// <summary>Instead of a body part: hit the mount, not its rider</summary>
        public const string MountSpot = "mount";

        public readonly BoardRules Rules;
        /// <summary>0 up to but not including 1</summary>
        readonly Func<double> random;

        public BoardEngine(BoardRules rules, Func<double> random)
        {
            Rules = rules;
            this.random = random;
        }

        /* ---------- small helpers ---------- */

        static double Round(double v) { return Math.Floor(v + 0.5); }
        static int Distance(BoardActor a, BoardActor b) { return Math.Abs(a.Pos - b.Pos); }
        static bool HasAll(List<string> have, List<string> need)
        {
            foreach (var t in need) if (!have.Contains(t)) return false;
            return true;
        }

        List<T> Shuffle<T>(List<T> source)
        {
            var l = new List<T>(source);
            for (int i = l.Count - 1; i > 0; i--)
            {
                int j = (int)Math.Floor(random() * (i + 1));
                (l[i], l[j]) = (l[j], l[i]);
            }
            return l;
        }

        /// <summary>List.Sort does not keep equal elements in order, this does. For the handful of fighters in a battle.</summary>
        internal static void SortStable<T>(List<T> l, Comparison<T> compare)
        {
            for (int i = 1; i < l.Count; i++)
            {
                var x = l[i];
                int j = i - 1;
                while (j >= 0 && compare(l[j], x) > 0) { l[j + 1] = l[j]; j--; }
                l[j + 1] = x;
            }
        }

        /* ---------- weapons and hands ---------- */

        public static bool Fits(BoardWeapon w, BoardAction act) { return HasAll(w.Tags, act.RequireTags); }
        public static bool CanUse(BoardActor a, BoardAction act)
        {
            foreach (var w in a.Weapons) if (Fits(w, act)) return true;
            return false;
        }
        /// <summary>The weapon an action is done with, null if it needs none or none fits</summary>
        public static BoardWeapon WeaponFor(BoardActor a, BoardAction act, BoardWeapon w)
        {
            if (act.Hand != HandMove.None) return w;
            if (act.RequireTags.Count == 0) return null;
            if (w != null && a.Weapons.Contains(w) && Fits(w, act)) return w;
            foreach (var x in a.Weapons) if (Fits(x, act)) return x;
            return null;
        }
        public static BoardWeapon WeaponWith(BoardActor a, string tag)
        {
            foreach (var w in a.Weapons) if (w.Has(tag)) return w;
            return null;
        }
        /// <summary>In hand, with the other hand free if it needs both. null = no weapon that could do it</summary>
        public static bool ReadyIn(List<BoardWeapon> hands, BoardWeapon w)
        {
            return w != null && (w.Hands == 0 || (hands.Contains(w) && (w.Hands == 1 || hands.Count == 1)));
        }
        /// <summary>What falls when both hands are full: a light (it keeps shining), else what is only held, else the weapon used last</summary>
        public static BoardWeapon DropOf(List<BoardWeapon> hands, BoardWeapon used)
        {
            foreach (var h in hands) if (h.IsLight) return h;
            foreach (var h in hands) if (!ReadyIn(hands, h)) return h;
            return hands.Contains(used) ? used : hands[0];
        }
        public static int AmmoOf(BoardActor a, BoardWeapon w) { return w == a.Weapon ? a.Ammo : a.Mags[w]; }
        static void Use(BoardActor a, BoardWeapon w)
        {
            if (w == null || w == a.Weapon) return;
            var mags = new Dictionary<BoardWeapon, int>(a.Mags);
            mags[a.Weapon] = a.Ammo;
            a.Mags = mags;
            a.Weapon = w;
            a.Ammo = mags[w];
        }
        static bool FinishReload(BoardActor a)
        {
            if (!a.Reloading) return false;
            a.Reloading = false;
            a.Ammo = a.Weapon.Magazine;
            return true;
        }
        static bool FreeHand(BoardActor a) { return a.Hands == null || a.Hands.Count < 2; }

        /* ---------- damage and armor ---------- */

        /// <summary>Damage before armor. A charge is worked out from weight instead, see Impact</summary>
        public double RawDamage(BoardActor me, BoardAction act)
        {
            if (act.Natural) return Rules.FistDamage + Rules.FistPerLevel * me.CloseCombat;
            return me.Weapon.Damage.TryGetValue(act.MoveType, out var d) ? act.Strength * d.Ratio : 0;
        }
        public static string DamageType(BoardActor me, BoardAction act)
        {
            if (act.Natural || act.Charge) return "Blunt";
            return me.Weapon.Damage.TryGetValue(act.MoveType, out var d) ? d.Type : "";
        }
        /// <summary>Posture damage of a grapple, from size and strength. Armor does not reduce it</summary>
        public int GripOf(BoardActor me, BoardActor t)
        {
            return Math.Max(1, (int)Round(Rules.Grip * me.Weight / t.Weight) + (int)Math.Floor((me.Str - 10) / 2.0));
        }
        public double Impact(BoardActor me, BoardActor t) { return Math.Min(Rules.ChargeMax, Round(Rules.ChargePower * GripOf(me, t))); }
        /// <summary>What is left of a melee hit on someone trained</summary>
        public double Toughness(BoardActor t) { return Math.Max(0, 1 - Rules.ToughPerLevel * t.CloseCombat); }
        /// <summary>Share of the posture damage of a hit that a heavy body takes</summary>
        public double Steady(BoardActor t) { return Math.Min(1, Math.Sqrt(Rules.SteadyWeight / t.Weight)); }

        internal static BoardArmor ArmorAt(BoardActor a, string part)
        {
            foreach (var i in a.Worn) if (i.Parts.Contains(part)) return i;
            return null;
        }
        static BoardSpot ThroughArmor(string part, BoardArmor armor, double damage, string type)
        {
            var spot = new BoardSpot { Part = part, Armor = armor, Damage = damage };
            if (armor == null) return spot;
            if (damage >= armor.Integrity || !armor.Layers.TryGetValue(type, out var cut)) { spot.How = "pierce"; return spot; }
            double left = Math.Max(0, damage - cut);
            spot.How = left >= 1 ? "reduce" : "block";
            spot.Damage = left >= 1 ? left : 0;
            return spot;
        }
        /// <summary>Gaps in the rigid armor someone wears. Only reachable in a grapple</summary>
        public void GapsOf(BoardActor t, List<string> results)
        {
            foreach (var g in Rules.Gaps)
            {
                var i = ArmorAt(t, g.Part);
                if (i != null && i.Rigid) results.Add(g.Name);
            }
        }
        /// <summary>What a hit on this body part does. WeakSpot = the part where most of it gets through.<br/>
        /// In a gap only softer armor underneath counts, but nothing blunt fits in: that meets the plate next to it</summary>
        public BoardSpot SpotOf(BoardActor t, string part, double damage, string type)
        {
            if (part == WeakSpot)
            {
                var parts = new List<string>(Rules.PartNames);
                GapsOf(t, parts);
                return BestSpot(t, parts, damage, type);
            }
            var gap = Rules.Gap(part);
            BoardArmor armor = null;
            if (gap != null && Rules.GapTypes.Contains(type))
            {
                foreach (var i in t.Worn) if (!i.Rigid && i.Parts.Contains(gap.Part)) { armor = i; break; }
            }
            else armor = ArmorAt(t, gap != null ? gap.Part : part);
            return ThroughArmor(part, armor, damage, type);
        }
        BoardSpot BestSpot(BoardActor t, List<string> parts, double damage, string type)
        {
            var best = SpotOf(t, parts[0], damage, type);
            for (int i = 1; i < parts.Count; i++)
            {
                var s = SpotOf(t, parts[i], damage, type);
                if (s.Damage > best.Damage) best = s;
            }
            return best;
        }

        /* ---------- grapples ---------- */

        static int HolderCount(BoardActor[] set, int id)
        {
            int n = 0;
            foreach (var x in set) if (x.Hold == id && x.CanAct) n++;
            return n;
        }
        static BoardActor FirstHolder(BoardActor[] set, int id)
        {
            foreach (var x in set) if (x.Hold == id && x.CanAct) return x;
            return null;
        }
        public static bool InGrapple(BoardActor[] set, BoardActor a) { return a.Hold >= 0 || HolderCount(set, a.Index) > 0; }
        /// <summary>Everyone in the same grapple, without the character itself</summary>
        public static List<int> Grapplers(BoardActor[] set, int id)
        {
            var seen = new List<int> { id };
            for (int i = 0; i < seen.Count; i++)
            {
                foreach (var x in set) if (x.Hold == seen[i] && x.CanAct && !seen.Contains(x.Index)) seen.Add(x.Index);
                int held = set[seen[i]].Hold;
                if (held >= 0 && !seen.Contains(held)) seen.Add(held);
            }
            seen.RemoveAt(0);
            return seen;
        }
        /// <summary>What someone in a grapple can still do</summary>
        public static bool GrappleAllows(BoardAction act, BoardWeapon w)
        {
            return act.Movement == 0 && act.Evasion == 0 && !act.Reload && act.Hand == HandMove.None && !act.Charge && !act.Aiming && !(w != null && w.Hands == 2);
        }
        /// <summary>Can keep wrestling, not just grab: by skill or by nature</summary>
        public bool CanWrestle(BoardActor a) { return a.CloseCombat >= Rules.WrestleLevel || a.Wrestler; }
        public bool CanGrab(BoardActor a) { return CanWrestle(a) || a.Grabber; }

        /* ---------- range ---------- */

        public static int RangeOf(BoardAction act, BoardWeapon w) { return act.IsShot && w != null && w.ShotRange > 0 ? w.ShotRange : act.Range; }
        /// <summary>Tracking from handling skill</summary>
        public double ShotSkill(BoardActor me, BoardAction act, BoardWeapon w)
        {
            if (!act.IsShot || w.Skill == "") return 0;
            int diff = me.Skill(w.Skill) - w.SkillLevel;
            return diff < 0 ? -diff * w.SkillPenalty : diff * Rules.Mastery;
        }
        /// <summary>Skilled enough for this shot? Always true for anything but a headshot</summary>
        public bool CanHeadshot(BoardActor me, BoardAction act, bool aimed, BoardWeapon w)
        {
            if (!act.Headshot) return true;
            int lv = w.Skill == "" ? 0 : me.Skill(w.Skill);
            return lv >= Rules.HeadshotSnap || (aimed && lv >= Rules.HeadshotAim);
        }
        internal static int ClosestOf(BoardAction act, BoardWeapon w) { return act.IsShot ? w.Closest : 0; }
        internal int MoveOf(BoardAction act) { return act.Movement == 0 ? 0 : Rules.Move; }
        /// <summary>Evasion an action adds. Moving counts as movement instead</summary>
        static int EvasionOf(BoardAction act) { return act.Movement == 0 ? act.Evasion : 0; }
        /// <summary>The ranged weapon carried, else the one in use</summary>
        public static BoardWeapon RangedOf(BoardActor a) { return WeaponWith(a, "ranged") ?? a.Weapon; }
        /// <summary>How far this one can strike, no further than it can see</summary>
        public int BestRange(BoardBattle b, BoardActor a)
        {
            var w = RangedOf(a);
            int best = 0;
            foreach (var x in Rules.Actions)
            {
                if (!x.IsAttack || x.HideInSelect || !Fits(w, x)) continue;
                int r = RangeOf(x, w);
                if (x.IsShot && b.Field.Sight >= 0) r = Math.Min(r, b.Field.Sight);
                best = Math.Max(best, r);
            }
            return best;
        }

        /* ---------- terrain ---------- */

        static readonly List<BoardTerrain> bare = new List<BoardTerrain>();
        public static List<BoardTerrain> TerrainAt(BoardBattle b, int pos)
        {
            var t = b.Field.Terrain;
            return t == null || pos < 0 || pos >= t.Count || t[pos] == null ? bare : t[pos];
        }
        /// <summary>Difficult terrain: one move is never enough to leave</summary>
        public static bool SlowAt(BoardBattle b, int pos)
        {
            foreach (var t in TerrainAt(b, pos)) if (t.Slow) return true;
            return false;
        }
        /// <summary>Movement needed to leave a column</summary>
        public int NeedOf(BoardBattle b, int pos) { return SlowAt(b, pos) ? Math.Max(b.Field.Distance, 2 * Rules.Move) : b.Field.Distance; }
        /// <summary>Best cover in a column, null if there is none</summary>
        public static BoardTerrain CoverAt(BoardBattle b, int pos)
        {
            BoardTerrain best = null;
            foreach (var t in TerrainAt(b, pos)) if (t.Integrity > 0 && (best == null || t.Integrity > best.Integrity)) best = t;
            return best;
        }

        /* ---------- sight and light ---------- */

        /// <summary>Is there a free view from one column to another?</summary>
        public static bool Sees(BoardBattle b, int from, int to)
        {
            if (b.Field.Sight >= 0 && Math.Abs(to - from) > b.Field.Sight) return false;
            for (int i = Math.Min(from, to) + 1; i < Math.Max(from, to); i++)
                foreach (var t in TerrainAt(b, i)) if (t.Blocks) return false;
            return true;
        }
        internal static BoardWeapon LightOf(BoardActor a)
        {
            foreach (var w in a.Weapons) if (w.IsLight) return w;
            return null;
        }
        bool LightsUp(BoardActor a, int pos)
        {
            var light = LightOf(a);
            // hands null = the fight has not started: a light someone brought is in hand from the start
            if (light != null && !a.Escaped && (a.Hands == null || a.Hands.Contains(light)) && Math.Abs(a.Pos - pos) <= Rules.LightRadius) return true;
            foreach (var d in a.Dropped) if (d.Weapon.IsLight && Math.Abs(d.Pos - pos) <= Rules.LightRadius) return true;
            return false;
        }
        public bool LitAt(BoardBattle b, int pos)
        {
            if (!b.Field.Dark) return true;
            for (int i = pos - Rules.LightRadius; i <= pos + Rules.LightRadius; i++)
                foreach (var t in TerrainAt(b, i)) if (t.Light) return true;
            foreach (var a in b.Actors) if (LightsUp(a, pos)) return true;
            return false;
        }
        /// <summary>Can this character make out who is in a column? Needs a free view, and light unless it is their own column</summary>
        public bool CanSee(BoardBattle b, BoardActor me, int pos) { return Sees(b, me.Pos, pos) && (me.Pos == pos || me.NightEyes || LitAt(b, pos)); }
        /// <summary>Enemies nobody in the party can make out. The player knows something is there, not what, how many or what it plans</summary>
        public List<int> InDark(BoardBattle b)
        {
            var l = new List<int>();
            if (!b.Field.Dark) return l;
            foreach (var e in b.Actors)
            {
                if (e.Side != Side.B || !e.CanAct || LitAt(b, e.Pos)) continue;
                bool touched = false;
                foreach (var a in b.Actors) if (a.Side == Side.A && a.CanAct && a.Pos == e.Pos) touched = true;
                if (!touched) l.Add(e.Index);
            }
            return l;
        }
        /// <summary>Enemy plans as the player knows them: without those of enemies in the dark. Every preview has to use this</summary>
        public List<BoardOrder> KnownPlan(BoardBattle b)
        {
            var dark = InDark(b);
            if (dark.Count == 0) return b.EnemyPlan;
            var l = new List<BoardOrder>();
            foreach (var i in b.EnemyPlan) if (!dark.Contains(i.Owner)) l.Add(i);
            return l;
        }

        /* ---------- moving and the line ---------- */

        /// <summary>Which way an action pushes: -1 left, 1 right, 0 not at all. t may be null</summary>
        public int Heading(BoardBattle b, BoardActor me, BoardAction act, BoardActor t, int zone)
        {
            var what = act.Movement < 0 ? MoveRef.Away : act.Ref;
            switch (what)
            {
                case MoveRef.Zone: return Math.Sign(zone - me.Pos);
                case MoveRef.Edge: return me.Flee; // may lead off the field
                case MoveRef.Away: return AwayFrom(b, me, t);
            }
            if (t == null) return 0;
            if (what == MoveRef.Target && t.Pos == me.Pos) // face to face: lean into whoever blocks the way
            {
                int past = Math.Sign(t.Lane - me.Lane);
                return InWay(b, me, t, past) && me.Pos + past >= 0 && me.Pos + past < b.Field.Columns ? past : 0;
            }
            if (what == MoveRef.Target || !CanSee(b, me, t.Pos)) return Math.Sign(t.Pos - me.Pos); // keeping range: first get to see them
            int gap = Distance(me, t) - BestRange(b, me);
            return gap > 0 ? Math.Sign(t.Pos - me.Pos) : gap < 0 ? AwayFrom(b, me, t) : 0;
        }
        static int AwayFrom(BoardBattle b, BoardActor me, BoardActor t)
        {
            int dir = t == null ? 0 : Math.Sign(me.Pos - t.Pos);
            if (dir == 0) dir = Math.Sign(me.Home - me.Pos); // same column or no target: back where you came from
            if (dir == 0) dir = me.Side == Side.A ? -1 : 1;
            return me.Pos + dir < 0 || me.Pos + dir > b.Field.Columns - 1 ? 0 : dir;
        }
        static bool HoldsLine(BoardBattle b, BoardActor x) { return x.CanAct && !x.Pinned && !x.Prone && x.Flee == 0 && !InGrapple(b.Actors, x); }
        static bool InWay(BoardBattle b, BoardActor me, BoardActor x, int dir)
        {
            return x.Side != me.Side && x.Pos == me.Pos && Math.Sign(x.Lane - me.Lane) == dir && HoldsLine(b, x);
        }
        /// <summary>The heaviest opponent in the same column who stands in the way of leaving it in this direction, null if it is free</summary>
        public static BoardActor WallOf(BoardBattle b, BoardActor me, int dir)
        {
            BoardActor wall = null;
            if (dir != 0) foreach (var x in b.Actors) if (InWay(b, me, x, dir) && (wall == null || x.Weight > wall.Weight)) wall = x;
            return wall;
        }
        /// <summary>Just entered this column going in this direction: everyone already here is further along</summary>
        static void Arrive(BoardBattle b, BoardActor me, int dir)
        {
            int edge = 0;
            bool any = false;
            foreach (var x in b.Actors)
            {
                if (x.Index == me.Index || x.Rider >= 0 || x.Pos != me.Pos) continue;
                edge = !any ? x.Lane : dir > 0 ? Math.Min(edge, x.Lane) : Math.Max(edge, x.Lane);
                any = true;
            }
            if (any) me.Lane = dir > 0 ? edge - 1 : edge + 1;
        }
        static void Stop(BoardActor me) { me.Move = 0; me.Dir = 0; me.RushTarget = -1; }
        /// <summary>A move that reaches the field's distance becomes a column change. With an opponent in the way it stays built up and waits</summary>
        public bool Settle(BoardBattle b, BoardActor me)
        {
            if (me.Dir == 0 || me.Move < NeedOf(b, me.Pos)) return false;
            if (me.Flee != 0 && (me.Pos + me.Dir < 0 || me.Pos + me.Dir >= b.Field.Columns)) { Stop(me); me.Escaped = true; return true; } // ran off the field
            if (WallOf(b, me, me.Dir) != null) return false;
            int dir = me.Dir;
            me.Pos = Math.Min(b.Field.Columns - 1, Math.Max(0, me.Pos + dir));
            Arrive(b, me, dir);
            Stop(me);
            me.Cover = CoverAt(b, me.Pos) != null;
            return true;
        }
        /// <summary>Do a move action. Returns its direction, 0 = went nowhere</summary>
        int DoMove(BoardBattle b, BoardActor me, BoardAction act, BoardActor t, int zone)
        {
            int dir = Heading(b, me, act, t, zone);
            if (dir == 0) return 0; // no move, so nothing that dodges either
            if (dir != me.Dir) Stop(me);
            me.Still = false;
            bool again = me.Move > 0;
            me.Move += MoveOf(act);
            me.GotMove += MoveOf(act);
            me.Dir = dir;
            if (again) me.Move = Math.Max(me.Move, NeedOf(b, me.Pos)); // two moves the same way always get out, whatever the ground is like
            if (WallOf(b, me, dir) != null) me.Move = Math.Min(me.Move, Math.Max(NeedOf(b, me.Pos), Rules.Move)); // waiting: full is full
            me.RushTarget = -1; // set again if it turns out to be part of an attack
            return dir;
        }
        /// <summary>A full move that could not leave: someone is in the way</summary>
        public bool Waits(BoardBattle b, BoardActor me) { return me.Dir != 0 && me.Move >= NeedOf(b, me.Pos); }
        /// <summary>Direction this one can charge in: of the move right before, or of one that still waits. 0 = cannot</summary>
        public int MomentumOf(BoardBattle b, BoardActor me) { return Waits(b, me) ? me.Dir : me.Moved ? me.MovedDir : 0; }
        /// <summary>Is this one ahead in that direction, in the same column or further away?</summary>
        public static bool Ahead(BoardActor me, BoardActor t, int dir) { return dir != 0 && Math.Sign(t.Pos != me.Pos ? t.Pos - me.Pos : t.Lane - me.Lane) == dir; }
        int ReachOf(BoardBattle b, BoardActor me, BoardAction act, BoardActor t)
        {
            if (!act.Lunge) return RangeOf(act, me.Weapon);
            return (me.Move > 0 && Math.Sign(t.Pos - me.Pos) == me.Dir) || Rules.Move >= NeedOf(b, me.Pos) ? 1 : 0;
        }

        /// <summary>Where a charge hits</summary>
        struct ChargePath
        {
            public int To, Dir, Left;
            /// <summary>Who takes it, null if out of reach</summary>
            public BoardActor Hit;
            public List<int> Through;
            public bool Stopped;
        }
        /// <summary>Do the defenders of this column together weigh enough to stop this one?</summary>
        static bool Holds(BoardBattle b, BoardActor me, int dir)
        {
            double mass = 0;
            foreach (var o in b.Actors) if (InWay(b, me, o, dir)) mass += o.Weight;
            return mass > 0 && mass >= me.Weight;
        }
        /// <summary>The way to the target. A charge adds a move of its own to what is already built up, and as the second one in that direction it always gets out of the column</summary>
        ChargePath ChargeRun(BoardBattle b, BoardActor me, BoardActor t, int dir)
        {
            var run = new ChargePath { Dir = dir, Through = new List<int>(), To = me.Pos };
            var x = me.Clone();
            int need = NeedOf(b, me.Pos);
            run.Left = Rules.Move + Math.Min(me.Move, need); // more than needed is lost, as in any move
            if (me.Move > 0) run.Left = Math.Max(run.Left, need);
            while (x.Pos != t.Pos)
            {
                if (Holds(b, x, dir)) { run.Hit = WallOf(b, x, dir); run.Stopped = true; return run; }
                need = NeedOf(b, x.Pos);
                if (run.Left < need) return run;
                foreach (var o in b.Actors) if (InWay(b, x, o, dir)) run.Through.Add(o.Index);
                run.Left -= need;
                run.To = x.Pos += dir;
                Arrive(b, x, dir);
            }
            run.Hit = t;
            return run;
        }

        /* ---------- morale ---------- */

        /// <summary>Cowards still fighting, no elite with them, and no more of them than of their opponents: one more loss and they run</summary>
        static bool Wavers(BoardBattle b)
        {
            int foes = 0;
            bool coward = false;
            foreach (var e in b.Actors)
            {
                if (e.Side != Side.B || !e.CanAct || e.Flee != 0) continue;
                foes++;
                if (e.Elite) return false;
                if (e.Coward) coward = true;
            }
            return coward && foes <= b.Count(Side.A);
        }
        /// <summary>Way off the field for someone fleeing. The nearer edge, unless opponents stand on that side</summary>
        static int WayOut(BoardBattle b, BoardActor e) { return WayCost(b, e, -1) < WayCost(b, e, 1) ? -1 : 1; }
        static int WayCost(BoardBattle b, BoardActor e, int dir)
        {
            int cost = dir < 0 ? e.Pos : b.Field.Columns - 1 - e.Pos;
            bool barred = WallOf(b, e, dir) != null;
            foreach (var a in b.Actors) if (a.Side == Side.A && a.CanAct && Math.Sign(a.Pos - e.Pos) == dir) barred = true;
            return barred ? cost + b.Field.Columns : cost;
        }
        /// <summary>Every enemy still standing is fleeing: the player may end it here</summary>
        public static bool CanResolve(BoardBattle b)
        {
            if (b.Result != BoardResult.Ongoing) return false;
            bool any = false;
            foreach (var e in b.Actors)
            {
                if (e.Side != Side.B || !e.CanAct) continue;
                if (e.Flee == 0) return false;
                any = true;
            }
            return any;
        }
        /// <summary>End the fight and let them go. Whoever is pinned cannot run and stays behind as subdued</summary>
        public static bool LetFlee(BoardBattle b)
        {
            if (!CanResolve(b)) return false;
            foreach (var e in b.Actors)
            {
                if (e.Side == Side.B && e.CanAct) { if (e.Pinned) e.Subdued = true; else e.Escaped = true; e.Pinned = false; }
                e.Hold = -1;
            }
            b.Result = BoardResult.Victory;
            return true;
        }
    }
}
