using System;
using System.Collections.Generic;

namespace CombatBoard
{
    /// <summary>What the player has planned for this round. Never changed in place: every operation of BoardPlanner returns a new one or the same if it did nothing</summary>
    public class PartyPlan
    {
        /// <summary>Slot number of the end-of-turn action</summary>
        public const int ExtraSlot = 99;

        /// <summary>By actor: planned actions, null = open slot</summary>
        public Dictionary<int, List<BoardOrder>> Slots = new Dictionary<int, List<BoardOrder>>();
        public Dictionary<int, BoardOrder> Extra = new Dictionary<int, BoardOrder>();
        /// <summary>Selected slot, owner -1 = none</summary>
        public int CursorOwner = -1, CursorSlot = 0;
        public int Selected = -1;
        /// <summary>Edited last, the source for Copy</summary>
        public int From = -1;
        public int Target = -1;
        public int Seq = 0;
        /// <summary>Repeat could not fit everything: too many actions for this round</summary>
        public bool Trimmed = false;

        public bool HasCursor { get { return CursorOwner >= 0; } }

        public PartyPlan Clone()
        {
            var p = (PartyPlan)MemberwiseClone();
            p.Slots = new Dictionary<int, List<BoardOrder>>();
            foreach (var s in Slots) p.Slots[s.Key] = new List<BoardOrder>(s.Value);
            p.Extra = new Dictionary<int, BoardOrder>(Extra);
            p.Trimmed = false;
            return p;
        }
        public BoardOrder Get(int owner, int slot)
        {
            if (slot == ExtraSlot) return Extra.TryGetValue(owner, out var x) ? x : null;
            return Slots.TryGetValue(owner, out var s) && slot < s.Count ? s[slot] : null;
        }
        internal void Set(int owner, int slot, BoardOrder o)
        {
            if (slot == ExtraSlot) { Extra[owner] = o; return; }
            if (o != null) o.Slot = slot;
            Slots[owner][slot] = o;
        }

        /// <summary>Everything planned, for Simulate</summary>
        public List<BoardOrder> Orders()
        {
            var l = new List<BoardOrder>();
            foreach (var s in Slots.Values) foreach (var o in s) if (o != null) l.Add(o);
            BoardEngine.SortStable(l, (x, y) => x.Seq - y.Seq);
            return l;
        }
        public List<BoardOrder> ExtraOrders()
        {
            var l = new List<BoardOrder>();
            foreach (var o in Extra.Values) if (o != null) l.Add(o);
            return l;
        }
    }

    /// <summary>Where a planned action can go within its slot</summary>
    public class DelaySteps
    {
        public int Current, Free;
        /// <summary>Delay that moves it one place, -1 = cannot</summary>
        public int Up = -1, Down = -1;
        /// <summary>Who would act right before it then, -1 = nobody</summary>
        public int UpAfter = -1, DownAfter = -1;
    }

    /// <summary>Port of makePlanner in Docs/Combat/combat_rules.js: everything the player can do to a plan, and the automatic one. Always plans for side A</summary>
    public class BoardPlanner
    {
        readonly BoardEngine E;
        readonly BoardRules R;
        public BoardPlanner(BoardEngine engine) { E = engine; R = engine.Rules; }

        /// <summary>Actions the busiest enemy has planned, as far as the player can see. Nobody may plan more than that</summary>
        public int EnemyMax(BoardBattle b)
        {
            int m = 2;
            foreach (var o in E.KnownPlan(b)) m = Math.Max(m, o.Slot + 1);
            return m;
        }
        public int Cap(BoardBattle b, int id) { return b.Actors[id].CanPush ? EnemyMax(b) : 2; }

        public PartyPlan Fresh(BoardBattle b, int target)
        {
            var p = new PartyPlan { Target = target };
            foreach (var a in b.Able(Side.A))
            {
                p.Slots[a.Index] = new List<BoardOrder> { null, null };
                p.Extra[a.Index] = null;
                if (p.Selected < 0) p.Selected = p.CursorOwner = a.Index;
            }
            return p;
        }

        /// <summary>What this plan leads to, with everything the player can know. record: keep every moment, for the screen</summary>
        public BoardRound Preview(BoardBattle b, PartyPlan p, bool record) { return E.Simulate(b, E.KnownPlan(b), p.Orders(), p.ExtraOrders(), true, record); }

        /* ---------- editing ---------- */

        static BoardOrder Make(PartyPlan p, int owner, BoardAction act, int target, int zone, BoardWeapon w, BoardWeapon take)
        {
            return new BoardOrder { Owner = owner, Action = act, Target = target >= 0 ? target : p.Target, Zone = zone, Weapon = w, Take = take, Part = BoardEngine.WeakSpot, Seq = p.Seq++ };
        }
        static bool Allowed(BoardActor a, BoardAction act, BoardWeapon w) { return act.Hand != HandMove.None ? w != null && a.Weapons.Contains(w) : BoardEngine.CanUse(a, act); }
        /// <summary>This one's own weapon of the same kind, null if they carry none</summary>
        static BoardWeapon Own(BoardActor a, BoardWeapon w)
        {
            if (w == null || a.Weapons.Contains(w)) return w;
            foreach (var x in a.Weapons) if (x.ID == w.ID) return x;
            return null;
        }

        /// <summary>Selects the next open slot of the same character, nothing when all are filled. Never moves on to someone else</summary>
        PartyPlan Advance(BoardBattle b, PartyPlan p, int id, int slot)
        {
            p.From = id;
            p.CursorOwner = -1;
            var s = p.Slots[id];
            int from = slot == PartyPlan.ExtraSlot ? 0 : slot;
            for (int k = 0; k < s.Count && p.CursorOwner < 0; k++)
            {
                int i = (from + k) % s.Count;
                if (s[i] == null) { p.CursorOwner = id; p.CursorSlot = i; }
            }
            if (p.CursorOwner < 0 && p.Extra[id] == null && Preview(b, p, false).ExtraAllowed[id]) { p.CursorOwner = id; p.CursorSlot = PartyPlan.ExtraSlot; }
            if (p.CursorOwner >= 0) p.Selected = p.CursorOwner;
            return p;
        }

        /// <summary>Put an action into the selected slot</summary>
        public PartyPlan Queue(BoardBattle b, PartyPlan plan, BoardAction act, int zone = 0, BoardWeapon w = null, BoardWeapon take = null)
        {
            if (!plan.HasCursor || !Allowed(b.Actors[plan.CursorOwner], act, w)) return plan;
            var p = plan.Clone();
            int id = p.CursorOwner, slot = p.CursorSlot;
            p.Set(id, slot, Make(p, id, act, -1, zone, w, take));
            return Advance(b, p, id, slot);
        }
        /// <summary>Put an action into the selected and every open slot of the character</summary>
        public PartyPlan Fill(BoardBattle b, PartyPlan plan, BoardAction act, BoardWeapon w = null, BoardWeapon take = null)
        {
            if (!plan.HasCursor || !Allowed(b.Actors[plan.CursorOwner], act, null)) return plan;
            if (plan.CursorSlot == PartyPlan.ExtraSlot) return Queue(b, plan, act, 0, w, take);
            var p = plan.Clone();
            int id = p.CursorOwner, slot = p.CursorSlot;
            var s = p.Slots[id];
            for (int i = 0; i < s.Count; i++) if (s[i] == null || i == slot) p.Set(id, i, Make(p, id, act, -1, 0, w, i == slot ? take : null));
            return Advance(b, p, id, slot);
        }
        public PartyPlan AddSlot(BoardBattle b, PartyPlan plan, int id)
        {
            if (plan.Slots[id].Count >= Cap(b, id)) return plan;
            var p = plan.Clone();
            p.Slots[id].Add(null);
            p.Selected = p.CursorOwner = id;
            p.CursorSlot = p.Slots[id].Count - 1;
            return p;
        }
        public PartyPlan RemoveSlot(BoardBattle b, PartyPlan plan, int id)
        {
            var p = plan.Clone();
            var s = p.Slots[id];
            if (s.Count > 2) s.RemoveAt(s.Count - 1);
            return Advance(b, p, id, 0);
        }
        /// <summary>Empty a slot and select it</summary>
        public PartyPlan Clear(PartyPlan plan, int id, int slot)
        {
            var p = plan.Clone();
            p.Set(id, slot, null);
            p.Selected = p.CursorOwner = id;
            p.CursorSlot = slot;
            return p;
        }
        public PartyPlan Select(PartyPlan plan, int id, int slot)
        {
            var p = plan.Clone();
            p.Selected = p.CursorOwner = id;
            p.CursorSlot = slot;
            return p;
        }
        public PartyPlan Deselect(PartyPlan plan)
        {
            var p = plan.Clone();
            p.CursorOwner = -1;
            return p;
        }
        /// <summary>Choose the target of whatever is planned next. A selected, already filled slot is retargeted too</summary>
        public PartyPlan SetTarget(PartyPlan plan, int target)
        {
            var p = plan.Clone();
            p.Target = target;
            var o = p.HasCursor ? p.Get(p.CursorOwner, p.CursorSlot) : null;
            if (o == null) return p;
            o = o.Clone();
            o.Target = target;
            p.Set(p.CursorOwner, p.CursorSlot, o);
            return p;
        }
        /// <summary>Body part (or MountSpot) a planned attack goes for in a grapple</summary>
        public PartyPlan SetPart(PartyPlan plan, int id, int slot, string part)
        {
            var o = plan.Get(id, slot);
            if (o == null) return plan;
            var p = plan.Clone();
            o = o.Clone();
            o.Part = part;
            p.Set(id, slot, o);
            return p;
        }

        /// <summary>Write actions into one character, trimmed to what the push rule allows. Delays are not copied: they only fit this round's order. True if something was cut</summary>
        bool Write(BoardBattle b, PartyPlan p, int id, List<BoardOrder> items, bool checkTargets)
        {
            var a = b.Actors[id];
            int n = Math.Min(items.Count, Cap(b, id));
            var s = p.Slots[id] = new List<BoardOrder>();
            for (int i = 0; i < Math.Max(2, n); i++)
            {
                s.Add(null);
                var o = i < n ? items[i] : null;
                if (o == null) continue;
                var w = Own(a, o.Weapon);
                if (!Allowed(a, o.Action, w)) continue;
                int target = checkTargets && (o.Target < 0 || !b.Actors[o.Target].CanAct) ? p.Target : o.Target;
                p.Set(id, i, Make(p, id, o.Action, target, o.Zone, w, Own(a, o.Take)));
            }
            return items.Count > n;
        }
        /// <summary>Whose plan Copy uses: the selected character if planned, else the one edited last. -1 = nobody</summary>
        public int CopySource(PartyPlan p) { return Planned(p, p.Selected) ? p.Selected : Planned(p, p.From) ? p.From : -1; }
        static bool Planned(PartyPlan p, int id)
        {
            if (id < 0 || !p.Slots.TryGetValue(id, out var s)) return false;
            foreach (var o in s) if (o != null) return true;
            return false;
        }
        /// <summary>Give everyone the plan of one character</summary>
        public PartyPlan Copy(BoardBattle b, PartyPlan plan)
        {
            int source = CopySource(plan);
            if (source < 0) return plan;
            var p = plan.Clone();
            foreach (int id in plan.Slots.Keys) if (id != source) Write(b, p, id, plan.Slots[source], false);
            return Advance(b, p, source, 0);
        }
        /// <summary>Do again what was planned last round</summary>
        public PartyPlan Repeat(BoardBattle b, PartyPlan plan, PartyPlan lastRound)
        {
            if (lastRound == null || plan.Slots.Count == 0) return plan;
            var p = plan.Clone();
            bool trimmed = false;
            foreach (int id in plan.Slots.Keys) if (lastRound.Slots.TryGetValue(id, out var items) && Write(b, p, id, items, true)) trimmed = true;
            var allowed = Preview(b, p, false).ExtraAllowed;
            foreach (int id in plan.Slots.Keys)
            {
                var x = lastRound.Get(id, PartyPlan.ExtraSlot);
                if (x != null && allowed[id]) p.Extra[id] = Make(p, id, x.Action, x.Target >= 0 && b.Actors[x.Target].CanAct ? x.Target : p.Target, x.Zone, x.Weapon, x.Take);
            }
            Advance(b, p, p.Selected, 0);
            p.Trimmed = trimmed;
            return p;
        }

        /* ---------- delay ---------- */

        /// <summary>round = the current preview. null if there is nothing to move</summary>
        public DelaySteps DelaysOf(BoardBattle b, BoardRound round, int id, int slot)
        {
            BoardStep w = null;
            foreach (var x in round.Steps) if (Plain(x, slot) && x.Owner == id) { w = x; break; }
            if (w == null || w.LostTo > 0 || w.Hidden) return null;
            var others = new List<BoardStep>();
            foreach (var o in round.Steps) if (o != w && Plain(o, slot) && o.LostTo == 0 && !o.Hidden) others.Add(o);

            double own = w.Speed + w.Delay;
            var tries = new List<int> { 0 };
            foreach (var o in others) for (int k = 0; k < 2; k++)
            {
                int d = (int)(own - o.Speed) + k;
                if (d > 0) tries.Add(d);
            }
            tries.Sort();

            var s = new DelaySteps { Current = w.Delay, Free = b.Actors[id].FreeDelay };
            int at = Before(others, w, own, s.Current, out _);
            foreach (int d in tries) if (d > s.Current && Before(others, w, own, d, out _) > at) { s.Down = d; break; }
            int best = -1;
            foreach (int d in tries)
            {
                int n = Before(others, w, own, d, out _);
                if (d < s.Current && n < at && n > best) { best = n; s.Up = d; }
            }
            if (s.Up < 0 && s.Current > 0) s.Up = 0; // already first of those it can pass: just drop the delay
            if (s.Up >= 0) Before(others, w, own, s.Up, out s.UpAfter);
            if (s.Down >= 0) Before(others, w, own, s.Down, out s.DownAfter);
            return s;
        }
        static bool Plain(BoardStep x, int slot) { return !x.IsExtra && !x.IsCounter && x.Slot == slot; }
        /// <summary>How many act before this action if it is delayed by this much, and who is the last of them. Same order as Replaces in the rules</summary>
        static int Before(List<BoardStep> others, BoardStep w, double own, int delay, out int after)
        {
            int n = 0, number = -1;
            after = -1;
            foreach (var o in others)
            {
                bool first = o.Speed > own - delay || (o.Speed == own - delay && (o.Delay < delay || (o.Delay == delay && o.Index < w.Index)));
                if (!first) continue;
                n++;
                if (o.Number > number) { number = o.Number; after = o.Owner; }
            }
            return n;
        }
        /// <summary>Move a planned action one place later or earlier in its slot. Unchanged if it cannot</summary>
        public PartyPlan Delay(BoardBattle b, PartyPlan plan, int id, int slot, bool later)
        {
            var o = plan.Get(id, slot);
            var s = o == null ? null : DelaysOf(b, Preview(b, plan, false), id, slot);
            int to = s == null ? -1 : later ? s.Down : s.Up;
            return to < 0 ? plan : SetDelay(plan, id, slot, to);
        }
        public PartyPlan SetDelay(PartyPlan plan, int id, int slot, int delay)
        {
            var o = plan.Get(id, slot);
            if (o == null || o.Delay == delay) return plan;
            var p = plan.Clone();
            o = o.Clone();
            o.Delay = delay;
            p.Set(id, slot, o);
            return p;
        }

        /* ---------- automatic plan ---------- */

        /// <summary>Average damage of an attack that landed in a preview: cover, armor and close combat skill included</summary>
        public double Expected(BoardBattle b, BoardStep w)
        {
            var c = w.Compare;
            if (c == null || w.Result != StepResult.Hit) return 0;
            var t = b.Actors[w.Target];
            var act = w.Action;
            string type = act.Natural || act.Charge ? "Blunt" : (w.Weapon ?? b.Actors[w.Owner].Weapon).Damage.TryGetValue(act.MoveType, out var d) ? d.Type : "";
            double sum = ExpectedHit(t, c, c.Cover != null ? c.Cover.To : c.Damage, type);
            if (c.Extra != null) foreach (var x in c.Extra) sum += ExpectedHit(t, c, x.Damage, x.Type);
            return sum;
        }
        double ExpectedHit(BoardActor t, StepCompare c, double damage, string type)
        {
            if (damage == 0) return 0;
            double left;
            if (c.Spot != null) { left = E.SpotOf(t, c.Spot.Value.Part, damage, type).Damage * c.Tough; return left >= 1 ? left : 0; }
            double sum = 0;
            foreach (var part in R.Parts) { left = E.SpotOf(t, part, damage, type).Damage * c.Tough; if (left >= 1) sum += left / R.Parts.Count; }
            return sum;
        }

        /// <summary>How good a whole round looks for the party: damage dealt against damage taken, as far as the preview can tell</summary>
        double Rate(BoardBattle b, PartyPlan p, List<int> dark)
        {
            var r = Preview(b, p, false);
            var got = new Dictionary<int, double>();
            double v = 0;
            foreach (var w in r.Steps)
            {
                bool mine = b.Actors[w.Owner].Side == Side.A;
                if (mine && dark.Contains(w.Target)) // cannot tell what it would do to them
                {
                    v += w.Result == StepResult.Unknown ? 1.5 : w.Result == StepResult.Hit ? 3 : w.Result == StepResult.Failure ? -4 : 0;
                    continue;
                }
                double d = Expected(b, w) + (w.GripFrom >= 0 ? w.GripFrom - w.GripTo : 0);
                if (d != 0 && b.Actors[w.Target].Side != b.Actors[w.Owner].Side) { got.TryGetValue(w.Target, out var had); got[w.Target] = had + d; }
                if (mine && !w.Hidden) v -= w.Result == StepResult.Failure ? 4 : w.Result == StepResult.Miss ? 1 : 0;
                int down = w.Subdues >= 0 ? w.Subdues : w.Pins;
                if (down >= 0) v += b.Actors[down].Side == Side.A ? -8 : 8;
            }
            foreach (var g in got) // more than it takes to put someone down is worth nothing
            {
                var a = b.Actors[g.Key];
                double need = a.Hp + a.Posture / E.Steady(a), x = Math.Min(g.Value, need) + (g.Value >= need ? 8 : 0);
                v += a.Side == Side.A ? -1.2 * x : a.Flee != 0 ? x / 4 : x;
            }

            // where it leaves everybody
            var after = b.Copy();
            for (int i = 0; i < after.Actors.Length; i++)
            {
                var a = after.Actors[i];
                var f = r.Final[i];
                a.Pos = f.Pos; a.Escaped = f.Escaped; a.Hands = f.Hands; a.Dropped = f.Dropped;
            }
            var foes = after.Able(Side.B);
            foreach (var a in after.Able(Side.A))
            {
                var f = r.Final[a.Index];
                int magazine = f.Weapon.Magazine, best = E.BestRange(b, a);
                if (magazine > 0 && !f.Reloading) v -= f.Ammo < 1 ? 2 : (magazine - f.Ammo) / (double)magazine / 2;
                int gap = int.MaxValue;
                foreach (var x in foes) gap = Math.Min(gap, Math.Max(Math.Abs(x.Pos - a.Pos) - best, E.CanSee(after, a, x.Pos) ? 0 : 1));
                if (foes.Count > 0 && gap > 0) v -= 1.5 * gap; // nobody to shoot at from there
            }
            foreach (int id in dark) after.Actors[id].Escaped = true; // the party does not know about them
            return E.PreyOf(after) >= 0 ? v - 4 : v; // left someone alone with a pack around
        }

        class Idea
        {
            public BoardAction Action;
            public BoardWeapon Weapon, Take;
            public bool Same(Idea o) { return Action == o.Action && Weapon == o.Weapon && Take == o.Take; }
        }
        /// <summary>Pairs worth trying for one ally</summary>
        List<Idea[]> Ideas(BoardActor a)
        {
            var l = new List<Idea[]>();
            void Add(Idea x, Idea y) { if (x != null && y != null) l.Add(new[] { x, y }); }
            Idea Plain(string id) { var act = R.Action(id); return act != null && BoardEngine.CanUse(a, act) ? new Idea { Action = act } : null; }

            Idea evade = Plain("base_evade"), forward = Plain("move_base_forward"), back = Plain("move_base_backward"), run = Plain("move_run");
            var reloadAction = R.Action("weapon_reload");
            foreach (var w in a.Weapons)
            {
                bool ready = a.Hands == null || BoardEngine.ReadyIn(a.Hands, w);
                var acts = new List<BoardAction>();
                Idea aim = null;
                foreach (var x in R.Actions)
                {
                    if (x.HideInSelect || !x.UsesWeapon || !BoardEngine.Fits(w, x) || (x.Reload && w.Magazine == 0)) continue;
                    acts.Add(x);
                    if (aim == null && x.Aiming) aim = new Idea { Action = x, Weapon = w };
                }
                var reload = reloadAction != null && w.Magazine > 0 && BoardEngine.CanUse(a, reloadAction) ? new Idea { Action = reloadAction, Weapon = w } : null;
                if (ready) foreach (var x in acts)
                {
                    if (!x.IsShot || !E.CanHeadshot(a, x, true, w)) continue;
                    var s = new Idea { Action = x, Weapon = w };
                    Add(s, s); Add(aim, s); Add(reload, s); Add(forward, s); Add(run, s); Add(back, s); Add(evade, s);
                    Add(s, back); Add(s, evade); Add(s, reload); Add(s, forward); Add(reload, evade); Add(reload, back);
                }
                foreach (var x in acts)
                {
                    if (!x.IsAttack || x.IsShot || x.Grab) continue;
                    var s = new Idea { Action = x, Weapon = w };
                    if (ready) { Add(s, s); Add(forward, s); Add(run, s); Add(s, back); }
                    else Add(forward, new Idea { Action = x, Weapon = w, Take = w });
                }
            }
            Idea charge = Plain("charge_attack"), fist = Plain("fist_strike"), grab = Plain("grapple");
            Add(Plain("charge_prepare"), charge);
            if (a.Windup >= 0) { Add(charge, evade); Add(charge, charge); }
            Add(fist, fist);
            if (E.CanGrab(a) || a.Hold >= 0) { Add(grab, grab); Add(grab, fist); Add(forward, grab); }
            Add(evade, evade); Add(evade, back); Add(back, back); Add(back, evade); Add(forward, forward); Add(run, run); Add(forward, evade);
            return l;
        }

        /// <summary>Fill every open slot of the party, keep what is already chosen. Tries short plans against what the enemies are about to do, knowing no more than the preview shows</summary>
        public PartyPlan Auto(BoardBattle b, PartyPlan plan)
        {
            var foes = b.Able(Side.B);
            if (foes.Count == 0) return plan;
            var p = plan.Clone();
            var allies = b.Able(Side.A);
            var dark = E.InDark(b);
            BoardActor weakest = null;
            foreach (var f in foes) if (!dark.Contains(f.Index) && (weakest == null || f.Hp + f.Posture < weakest.Hp + weakest.Posture)) weakest = f;

            foreach (var a in allies)
            {
                if (!p.Slots.ContainsKey(a.Index)) continue;
                var near = new List<BoardActor>(foes);
                BoardEngine.SortStable(near, (x, y) => Math.Abs(x.Pos - a.Pos) - Math.Abs(y.Pos - a.Pos));
                var targets = near.GetRange(0, Math.Min(near.Count, foes.Count > 1 && allies.Count > 5 ? 1 : 2));
                if (weakest != null && !targets.Contains(weakest)) targets.Add(weakest);

                var pairs = Ideas(a);
                List<Idea[]> singles = null;
                while (true)
                {
                    var slots = p.Slots[a.Index];
                    int open = slots.IndexOf(null);
                    if (open < 0) break;
                    var tries = pairs;
                    if (open + 1 >= slots.Count || slots[open + 1] != null) // only one slot free here
                    {
                        if (singles == null) { singles = new List<Idea[]>(); foreach (var pair in pairs) foreach (var x in pair) singles.Add(new[] { x }); }
                        tries = singles;
                    }
                    PartyPlan best = null;
                    double top = double.NegativeInfinity;
                    foreach (var t in targets) for (int i = 0; i < tries.Count; i++)
                    {
                        if (Repeated(tries, i)) continue;
                        var q = p.Clone();
                        for (int k = 0; k < tries[i].Length; k++) q.Set(a.Index, open + k, Make(q, a.Index, tries[i][k].Action, t.Index, 0, tries[i][k].Weapon, tries[i][k].Take));
                        double v = Rate(b, q, dark);
                        if (v > top + 1e-9) { top = v; best = q; }
                    }
                    if (best == null) break;
                    p = best;
                }
            }
            return p;
        }
        static bool Repeated(List<Idea[]> l, int index)
        {
            for (int i = 0; i < index; i++)
            {
                bool same = true;
                for (int k = 0; k < l[i].Length && same; k++) same = l[i][k].Same(l[index][k]);
                if (same) return true;
            }
            return false;
        }
    }
}
