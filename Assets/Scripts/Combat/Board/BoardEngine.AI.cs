using System;
using System.Collections.Generic;

namespace CombatBoard
{
    // See Docs/Combat/Plan_EnemyAI.md. Enemies pick whole sets, never single actions, and only sets that would work if nobody reacted.
    public partial class BoardEngine
    {
        /* ---------- sets ---------- */

        static bool Knows(BoardActor e, BoardSet s)
        {
            if (s.ChargerOnly) return e.Charger;
            return e.Moveset != null ? e.Moveset.Contains(s.ID) : !s.Listed;
        }
        /// <summary>Sets this enemy knows and its weapons allow</summary>
        List<BoardSet> SetsOf(BoardActor e)
        {
            var l = new List<BoardSet>();
            foreach (var s in Rules.Sets)
            {
                if (!Knows(e, s)) continue;
                bool able = true;
                foreach (var step in s.Steps) if (!CanUse(e, step.Action) || (step.WeaponTag != "" && WeaponWith(e, step.WeaponTag) == null)) { able = false; break; }
                if (able) l.Add(s);
            }
            return l;
        }
        static bool PushAllows(BoardActor e, BoardSet s) { return e.CanPush || s.Steps.Count <= 2; }

        /// <summary>decide: roll for optional delays. A dry run leaves them out</summary>
        List<BoardOrder> OrdersOf(BoardActor e, BoardSet set, int target, bool decide)
        {
            var l = new List<BoardOrder>();
            for (int slot = 0; slot < set.Steps.Count; slot++)
            {
                var step = set.Steps[slot];
                var o = new BoardOrder { Owner = e.Index, Target = target, Slot = slot, Action = step.Action, Part = e.Clever ? WeakSpot : "", Delay = HoldBack(e, step.Hold, decide) };
                if (step.WeaponTag != "")
                {
                    var w = WeaponWith(e, step.WeaponTag);
                    if (step.TakeFirst) o.Take = w; else o.Weapon = w;
                }
                l.Add(o);
            }
            return l;
        }
        int HoldBack(BoardActor e, BoardHold h, bool decide)
        {
            if (h == null || ((h.IfFree || h.Chance >= 0) && !decide)) return 0;
            int by = h.Max ? e.FreeDelay : h.By;
            if (h.IfFree && by > e.FreeDelay) return 0;
            return h.Chance >= 0 && random() >= h.Chance ? 0 : by;
        }

        struct DryResult
        {
            public int Hits, Start, End;
            public bool SawStart, SawEnd, Wasted, Loads, Arms;
            /// <summary>Hit the target after breaking through someone in front of it</summary>
            public bool Through;
        }
        /// <summary>Only this enemy acts, nobody reacts. Same resolver as everything else, so every rule is covered</summary>
        DryResult DryRun(BoardBattle b, BoardActor e, BoardSet set, BoardActor target)
        {
            var copy = b.Copy();
            copy.Actors[e.Index].PostureState = PostureState.Neutral; // with broken posture it plans as usual and loses the first action
            var round = new Resolver(this, copy, true, false).Run(OrdersOf(e, set, target.Index, false), null, null);
            var me = copy.Actors[e.Index];
            var r = new DryResult { Start = Distance(e, target), End = Math.Abs(me.Pos - target.Pos), SawStart = CanSee(b, e, target.Pos), SawEnd = CanSee(copy, me, target.Pos), Loads = me.Reloading };
            foreach (var w in round.Steps)
            {
                if (w.Owner == e.Index && w.Compare != null && w.Result == StepResult.Hit) r.Hits++;
                if (w.Why != null && IsWaste(w.Why.Key)) r.Wasted = true;
                if (w.Owner != e.Index || w.Move == null) continue;
                // someone else in the way: only a charge gets anywhere from there
                if (w.Move.Blocker >= 0 && !set.ChargerOnly && (w.Action.Movement < 0 || target.Pos != w.Move.From)) r.Wasted = true;
                if (w.Breaks != null && w.Target == target.Index && w.Result == StepResult.Hit)
                    foreach (int id in w.Breaks) if (Distance(e, b.Actors[id]) < r.Start) r.Through = true;
            }
            if (e.Hands != null) foreach (var w in me.Hands) if (ReadyIn(me.Hands, w) && !ReadyIn(e.Hands, w)) r.Arms = true;
            return r;
        }
        static readonly string[] waste = { "weapon_", "hand_", "grapple_", "terrain_", "sight_", "path_", "charge_" };
        static bool IsWaste(string key)
        {
            foreach (var p in waste) if (key.StartsWith(p, StringComparison.Ordinal)) return true;
            return false;
        }
        bool Reaches(BoardBattle b, BoardActor e, BoardSet set, BoardActor target)
        {
            var r = DryRun(b, e, set, target);
            if (r.Wasted) return false; // a weapon that is not ready, nothing to take or stow, no way through...
            switch (set.Goal)
            {
                case BoardSet.Arm: return r.Arms;
                case BoardSet.Load: return r.Loads;
                case BoardSet.Hit: return r.Hits >= 1;
                case BoardSet.Close: return r.End < r.Start;
                case BoardSet.Away: return r.End > r.Start;
                default:
                    int best = BestRange(b, e), closest = RangedOf(e).Closest;
                    return !(r.Start <= best && r.Start >= closest && r.SawStart) && r.End <= best && r.End >= closest && r.SawEnd;
            }
        }
        BoardSet FirstThatReaches(BoardBattle b, BoardActor e, BoardActor target, BoardSet s1, BoardSet s2, BoardSet s3 = null)
        {
            if (Reaches(b, e, s1, target)) return s1;
            if (Reaches(b, e, s2, target)) return s2;
            return s3 != null && Reaches(b, e, s3, target) ? s3 : null;
        }

        /* ---------- picking targets ---------- */

        static int BusyWith(BoardBattle b, BoardActor t)
        {
            var owners = new HashSet<int>();
            foreach (var p in b.EnemyPlan) if (p.Target == t.Index) owners.Add(p.Owner);
            return owners.Count;
        }
        /// <summary>Nearest first. Among equally near ones, whoever fewer teammates go for this round, so they do not all pile onto one</summary>
        List<BoardActor> ByDistance(BoardBattle b, BoardActor e, List<BoardActor> l)
        {
            var order = Shuffle(l);
            SortStable(order, (x, y) => Distance(e, x) != Distance(e, y) ? Distance(e, x) - Distance(e, y) : BusyWith(b, x) - BusyWith(b, y));
            return order;
        }
        static int SumDistance(List<BoardActor> pack, BoardActor t)
        {
            int n = 0;
            foreach (var e in pack) n += Distance(e, t);
            return n;
        }
        /// <summary>Someone with no friend in the same or a neighbouring column: the one the pack can reach soonest. -1 = nobody</summary>
        public int PreyOf(BoardBattle b)
        {
            var pack = new List<BoardActor>();
            foreach (var e in b.Actors) if (e.Side == Side.B && e.CanAct && e.Flee == 0 && e.Swarm) pack.Add(e);
            if (pack.Count == 0) return -1;
            var living = b.Able(Side.A);
            BoardActor prey = null;
            foreach (var a in living)
            {
                bool alone = true;
                foreach (var x in living) if (x != a && Distance(x, a) <= 1) alone = false;
                if (alone && (prey == null || SumDistance(pack, a) < SumDistance(pack, prey))) prey = a;
            }
            return prey == null ? -1 : prey.Index;
        }

        /* ---------- what they decide ---------- */

        /// <summary>Would this attack with the weapon in hand become an execution on someone pinned?</summary>
        bool Finishes(BoardActor e, BoardAction act)
        {
            var x = Rules.Execution(DamageType(e, act));
            return x != null && Fits(e.Weapon, act) && Fits(e.Weapon, x.Action) && (e.Hands == null || ReadyIn(e.Hands, e.Weapon));
        }
        /// <summary>A second grapple would only subdue once the first one pins, so follow up with the weapon if it can execute</summary>
        BoardSet GrabSet(BoardActor e)
        {
            var grabHit = Rules.Set("set_grab_hit");
            return !CanWrestle(e) || Finishes(e, grabHit.Steps[1].Action) ? grabHit : Rules.Set("set_grapple");
        }
        /// <summary>Average posture damage of a weapon hit, armor included. Tells a holder whether hitting or wrestling breaks this target sooner</summary>
        double HitPosture(BoardActor me, BoardActor t, BoardAction act)
        {
            double sum = 0;
            if (me.Clever)
            {
                sum = PostureOf(t, WeakSpot, RawDamage(me, act), DamageType(me, act));
                foreach (var x in me.NaturalHits) sum += PostureOf(t, WeakSpot, x.Damage, x.Type);
                return sum;
            }
            foreach (var part in Rules.Parts)
            {
                sum += PostureOf(t, part, RawDamage(me, act), DamageType(me, act));
                foreach (var x in me.NaturalHits) sum += PostureOf(t, part, x.Damage, x.Type);
            }
            return sum / Rules.Parts.Count;
        }
        double PostureOf(BoardActor t, string part, double raw, string type)
        {
            double damage = SpotOf(t, part, raw, type).Damage * Toughness(t);
            return damage >= 1 ? Math.Ceiling(damage * 3 / 4) : 0;
        }

        static BoardPlan Plan(BoardActor target, BoardSet set, string goal) { return new BoardPlan { Target = target.Index, Set = set, Goal = goal }; }

        BoardPlan ChoosePlan(BoardBattle b, BoardActor e, List<BoardActor> living)
        {
            if (InGrapple(b.Actors, e)) return GrapplePlan(b, e);
            var lead = ChargeThrough(b, e, living) ?? ShotPlan(b, e, living) ?? b.Pack[e.Index];
            if (lead != null) return lead;
            if (b.Prey >= 0 && e.Swarm)
            {
                var prey = b.Actors[b.Prey];
                var set = (CanGrab(e) ? FirstThatReaches(b, e, prey, GrabSet(e), Rules.Set("set_advance_grapple"))
                    : FirstThatReaches(b, e, prey, Rules.Set("set_gore"), Rules.Set("set_advance_gore"))) // no hands: tusks
                    ?? FirstThatReaches(b, e, prey, Rules.Set("set_advance_evading"), Rules.Set("set_advance"));
                if (set != null) return Plan(prey, set, "swarm");
            }

            bool noGun = e.Role == BoardRole.Front && HasMate(b, e, BoardRole.Back); // the shooting is left to those behind
            var sets = SetsOf(e);
            for (int i = sets.Count - 1; i >= 0; i--) if (!PushAllows(e, sets[i]) || (noGun && sets[i].UsesGun)) sets.RemoveAt(i);
            var order = ByDistance(b, e, living);
            string want = e.Rhythm == null ? null : e.Rhythm[e.Beat % e.Rhythm.Count];
            if (want != null && want != BoardSet.Hit) { var p = PlanFor(b, e, want, want, sets, order); if (p != null) return p; }
            foreach (var goal in usualGoals) { var p = PlanFor(b, e, goal, want, sets, order); if (p != null) return p; }

            if (Distance(e, order[0]) == 0) // too close for its weapon: get away, or hit back
            {
                var set = FirstThatReaches(b, e, order[0], Rules.Set("set_back_off_evading"), Rules.Set("set_fists"));
                if (set != null) return Plan(order[0], set, set.Goal);
            }
            return null;
        }
        /// <summary>Attacks first, then getting into range, then drawing a weapon, then closing in</summary>
        static readonly string[] usualGoals = { BoardSet.Hit, BoardSet.Range, BoardSet.Arm, BoardSet.Close };

        BoardPlan PlanFor(BoardBattle b, BoardActor e, string goal, string want, List<BoardSet> sets, List<BoardActor> order)
        {
            foreach (var target in order)
            {
                var good = new List<BoardSet>();
                foreach (var s in sets) if (s.Goal == goal && Reaches(b, e, s, target)) good.Add(s);
                if (good.Count == 0) continue;
                if (goal == want) e.Beat++;
                else if (want != null && want != BoardSet.Hit && goal == BoardSet.Hit) e.Beat += 2; // could not do that beat: attacks on, rhythm continues
                bool fresh = false;
                foreach (var s in good) if (!b.UsedSets.Contains(s.ID)) fresh = true;
                var pool = new List<BoardSet>();
                foreach (var s in good)
                {
                    if (fresh && b.UsedSets.Contains(s.ID)) continue;
                    pool.Add(s);
                    if (s.Favourite) { pool.Add(s); pool.Add(s); }
                }
                return Plan(target, Shuffle(pool)[0], goal);
            }
            return null;
        }

        /// <summary>Fight whoever is in the same grapple, the one held first</summary>
        BoardPlan GrapplePlan(BoardBattle b, BoardActor e)
        {
            var near = new List<BoardActor>();
            foreach (int id in Grapplers(b.Actors, e.Index)) if (b.Actors[id].Side != e.Side) near.Add(b.Actors[id]);
            SortStable(near, (x, y) => (y.Index == e.Hold ? 1 : 0) - (x.Index == e.Hold ? 1 : 0));
            var hit = Rules.Set("set_hold_hit");
            var bare = Rules.Set(!e.Animal ? "set_fists" : CanUse(e, Rules.Action("animal_gore")) ? "set_gore" : "set_bite");
            var swing = hit.Steps[0].Action;
            foreach (var target in near)
            {
                var sets = new List<BoardSet>();
                if (!e.Animal && target.Pinned && Finishes(e, swing)) sets.Add(hit); // on the ground: execute
                else if (!e.Animal && target.Pinned && e.Hold == target.Index) sets.Add(Rules.Set("set_grapple")); // no weapon for that: subdue
                else if (e.Swarm && !e.Animal) sets.Add(CanWrestle(e) && GripOf(e, target) >= HitPosture(e, target, swing) * Steady(target) ? GrabSet(e) : hit);
                else
                {
                    foreach (var s in SetsOf(e)) if (s.Goal == BoardSet.Hit) sets.Add(s);
                    sets.Add(bare);
                }
                for (int i = sets.Count - 1; i >= 0; i--) if (!PushAllows(e, sets[i]) || !Reaches(b, e, sets[i], target)) sets.RemoveAt(i);
                if (sets.Count > 0) return Plan(target, Shuffle(sets)[0], "grapple");
            }
            return near.Count > 0 ? Plan(near[0], bare, "grapple") : null;
        }

        /// <summary>An exception to "nearest first": who can charge sometimes goes through the line for someone behind it</summary>
        BoardPlan ChargeThrough(BoardBattle b, BoardActor e, List<BoardActor> living)
        {
            var rush = Rules.Set("set_charge");
            if (!e.Charger || b.UsedSets.Contains(rush.ID) || random() >= Rules.ChargeChance) return null;
            foreach (var t in ByDistance(b, e, living))
            {
                if (t.Pos == e.Pos) continue;
                var r = DryRun(b, e, rush, t);
                if (r.Through && !r.Wasted) return Plan(t, rush, BoardSet.Hit);
            }
            return null;
        }

        /* ---------- front and back ---------- */

        static bool HasMate(BoardBattle b, BoardActor e, BoardRole role)
        {
            foreach (var x in b.Actors) if (x != e && x.Side == e.Side && x.Fighting && x.Role == role) return true;
            return false;
        }
        static bool CaughtByAnimal(BoardBattle b, BoardActor t)
        {
            foreach (var x in b.Actors) if (x.Hold == t.Index && x.CanAct && x.Side != t.Side && x.Animal) return true;
            return false;
        }
        static bool AboutToBeBitten(BoardBattle b, BoardActor t)
        {
            foreach (var p in b.EnemyPlan) if (p.Target == t.Index && p.Action.Grab && b.Actors[p.Owner].Animal) return true;
            return false;
        }
        bool Works(BoardBattle b, BoardActor e, BoardSet s, BoardActor t)
        {
            var r = DryRun(b, e, s, t);
            return !r.Wasted && (s.Goal != BoardSet.Hit || r.Hits > 0);
        }
        /// <summary>What someone with a gun does with it this round, null if they should fight some other way</summary>
        BoardPlan ShotPlan(BoardBattle b, BoardActor e, List<BoardActor> living)
        {
            var gun = e.Gunner ? WeaponWith(e, "firearm") : null;
            if (gun == null) return null;
            foreach (var d in e.Dropped) if (d.Weapon == gun) return null;
            foreach (var t in living) if (t.Pos == e.Pos) return null; // someone is in their face
            bool ready = e.Hands == null || ReadyIn(e.Hands, gun), loaded = AmmoOf(e, gun) > 0;
            var shoot = Rules.Set("set_shoot_reload");
            var aim = Rules.Set("set_aim_shoot");

            // whoever the dog holds cannot dodge. Next, whoever it is about to go for (animals plan first): shoot once it is on them
            var first = new List<BoardActor>();
            foreach (var t in living) if (CaughtByAnimal(b, t)) first.Add(t);
            foreach (var t in living) if (!first.Contains(t) && AboutToBeBitten(b, t)) first.Add(t);
            if (ready && loaded) foreach (var t in first)
            {
                if (Works(b, e, shoot, t)) return Plan(t, shoot, "dogshot");
                if (Works(b, e, aim, t)) return Plan(t, aim, "dogshot");
            }
            if (e.Role != BoardRole.Back || !HasMate(b, e, BoardRole.Front)) return null;

            var order = new List<BoardActor>(first); // also when reloading: the next aim goes to the dog's victim
            foreach (var t in ByDistance(b, e, living)) if (!first.Contains(t)) order.Add(t);
            var sets = new List<BoardSet>();
            if (!ready) sets.Add(Rules.Set("set_draw_gun"));
            else if (!loaded) sets.Add(Rules.Set("set_reload_aim"));
            else { sets.Add(shoot); sets.Add(aim); sets.Add(Rules.Set("set_gun_position")); }
            foreach (var s in sets) foreach (var t in order) if (Works(b, e, s, t)) return Plan(t, s, ready && first.Contains(t) ? "dogshot" : "gun");

            // nobody to shoot at from here: follow the front, but not past it
            int line = int.MaxValue, near = Distance(e, order[0]) - 1;
            foreach (var x in b.Actors) if (x != e && x.Side == e.Side && x.Fighting && x.Role == BoardRole.Front) line = Math.Min(line, Distance(x, order[0]));
            return Plan(order[0], Rules.Set(near >= line && near > 0 ? "set_advance_evading" : "set_wait"), "gun");
        }

        /* ---------- the pack ---------- */

        /// <summary>How this one would hit this target this round, null if it cannot</summary>
        BoardSet StrikeSet(BoardBattle b, BoardActor e, BoardActor t)
        {
            var charge = Rules.Set("set_charge");
            if (e.Charger && random() < Rules.ChargeChance && Reaches(b, e, charge, t)) return charge;
            var grab = FirstThatReaches(b, e, t, GrabSet(e), Rules.Set("set_advance_grapple"));
            if (grab != null) return grab;
            var hits = new List<BoardSet>();
            foreach (var s in SetsOf(e)) if (s.Goal == BoardSet.Hit && s != charge && PushAllows(e, s)) hits.Add(s);
            foreach (var s in Shuffle(hits)) if (Reaches(b, e, s, t)) return s;
            return null;
        }
        static List<BoardActor> At(List<BoardActor> l, int pos)
        {
            var r = new List<BoardActor>();
            foreach (var x in l) if (x.Pos == pos) r.Add(x);
            return r;
        }
        /// <summary>One plan for the whole pack, by actor. Whoever has none decides alone.<br/>
        /// Strike one place with more of them than there are defenders, otherwise close ranks and step forward together</summary>
        BoardPlan[] PackPlans(BoardBattle b)
        {
            var plans = new BoardPlan[b.Actors.Length];
            var pack = new List<BoardActor>();
            foreach (var e in b.Actors) if (e.Side == Side.B && e.Fighting && e.Swarm && !InGrapple(b.Actors, e)) pack.Add(e);
            var living = b.Able(Side.A);
            if (pack.Count < 2 || living.Count == 0) { b.Waited = 0; return plans; }

            var targets = Shuffle(living);
            SortStable(targets, (x, y) =>
            {
                int prey = (y.Index == b.Prey ? 1 : 0) - (x.Index == b.Prey ? 1 : 0);
                return prey != 0 ? prey : SumDistance(pack, x) - SumDistance(pack, y);
            });

            BoardActor victim = null;
            BoardSet[] how = null;
            bool sure = false;
            foreach (var t in targets)
            {
                var sets = new BoardSet[pack.Count];
                int n = 0;
                for (int i = 0; i < pack.Count; i++) { sets[i] = StrikeSet(b, pack[i], t); if (sets[i] != null) n++; }
                if (n == 0) continue;
                bool enough = n == pack.Count || (n > 1 && n > At(living, t.Pos).Count); // everybody, or more than there are defenders
                if (victim == null || enough) { victim = t; how = sets; }
                if (enough) { sure = true; break; }
            }
            if (!sure && victim != null && b.Waited < Rules.PackPatience) // too few: only go if they waited long enough, or if one of them is already in contact
            {
                bool contact = false;
                foreach (var e in pack) if (At(living, e.Pos).Count > 0) contact = true;
                if (!contact) victim = null;
            }
            if (victim != null) Strike(b, pack, living, victim, how, plans);
            else Gather(b, pack, targets[0], plans);
            return plans;
        }
        void Strike(BoardBattle b, List<BoardActor> pack, List<BoardActor> living, BoardActor victim, BoardSet[] how, BoardPlan[] plans)
        {
            b.Waited = 0;
            var count = new int[b.Actors.Length];
            var victims = new List<BoardActor> { victim };
            foreach (var x in At(living, victim.Pos)) if (x != victim) victims.Add(x);
            for (int i = 0; i < pack.Count; i++)
            {
                var e = pack[i];
                BoardActor t = null;
                BoardSet set = null;
                foreach (var x in victims)
                {
                    if (count[x.Index] >= Rules.PackPerTarget) continue;
                    set = x == victim ? how[i] : StrikeSet(b, e, x);
                    if (set != null) { t = x; break; }
                }
                if (set != null) count[t.Index]++;
                else
                {
                    t = victim;
                    set = how[i] ?? FirstThatReaches(b, e, t, Rules.Set("set_advance_evading"), Rules.Set("set_advance"));
                    if (set == null) continue;
                }
                plans[e.Index] = Plan(t, set, "pack");
            }
        }
        void Gather(BoardBattle b, List<BoardActor> pack, BoardActor t, BoardPlan[] plans)
        {
            b.Waited++;
            int first = int.MaxValue;
            bool together = true;
            foreach (var e in pack) first = Math.Min(first, Distance(e, t));
            foreach (var e in pack) if (Distance(e, t) != first) together = false;
            int pos = pack[0].Pos, ahead = pos + Math.Sign(t.Pos - pos);
            bool lurk = together && b.Field.Dark && !LitAt(b, pos) && LitAt(b, ahead); // the next column is lit: let them come
            foreach (var e in pack)
            {
                var set = lurk || (!together && Distance(e, t) == first) ? Rules.Set("set_wait")
                    : FirstThatReaches(b, e, t, Rules.Set("set_advance_evading"), Rules.Set("set_advance"));
                if (set != null) plans[e.Index] = Plan(t, set, lurk ? "lurk" : "gather");
            }
        }

        /* ---------- start of a round ---------- */

        /// <summary>Recover postures, roll speed dice and let every enemy decide</summary>
        public void StartRound(BoardBattle b)
        {
            b.Started = true;
            b.StartMessages = new List<BoardMessage>();
            foreach (var a in b.Actors)
            {
                bool open = a.PostureState == PostureState.Broken && b.Round - a.BrokeAt < 2; // has not lost an action to it yet: still open to an execution
                if (a.CanAct && a.CanPush && a.Broken && !a.Pinned && !open)
                {
                    a.Posture = a.Hp;
                    a.PostureState = PostureState.Neutral;
                    a.Prone = false;
                    b.StartMessages.Add(new BoardMessage { Key = "ActionResult_tooltip_postureRecover", Self = a.Index });
                }
                if (b.Die > 0) a.Roll = 1 + (int)Math.Floor(random() * b.Die); // before anyone plans, so both sides know it
            }
            b.EnemyPlan = new List<BoardOrder>();
            b.Goals = new string[b.Actors.Length];
            b.UsedSets = new List<string>();
            b.Prey = PreyOf(b);
            b.Wavering = Wavers(b);
            b.Pack = PackPlans(b);
            foreach (var e in b.Actors) if (e.Side == Side.B && e.Animal) Decide(b, e); // animals first: people with guns look at whom they go for
            foreach (var e in b.Actors) if (e.Side == Side.B && !e.Animal) Decide(b, e);
        }
        void Decide(BoardBattle b, BoardActor e)
        {
            if (!e.CanAct || e.Pinned) return;
            var living = b.Able(Side.A);
            if (living.Count == 0) return;
            if (e.Flee != 0 && !InGrapple(b.Actors, e))
            {
                b.Goals[e.Index] = "flee";
                for (int slot = 0; slot < 2; slot++) b.EnemyPlan.Add(new BoardOrder { Owner = e.Index, Action = Rules.Action("flee_move"), Slot = slot });
                return;
            }
            var plan = ChoosePlan(b, e, living);
            b.Goals[e.Index] = plan != null ? plan.Goal : "none";
            if (plan == null) return;
            b.UsedSets.Add(plan.Set.ID);
            b.EnemyPlan.AddRange(OrdersOf(e, plan.Set, plan.Target, true));
        }
    }
}
